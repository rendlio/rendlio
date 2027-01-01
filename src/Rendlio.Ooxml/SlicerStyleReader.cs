using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// The part of the style read that belongs to slicers and timelines (FS-01 §6.10): the styles of the workbook, and
/// beside them the ones that come with Excel, which a workbook only names.
/// </summary>
/// <remarks>
/// Both are read by the same code. <c>spec/slicer-styles/built-in.xml</c> holds Excel's own as a style part, the way
/// Excel writes them once they are copied into a workbook, so there is no second grammar for them.
/// </remarks>
public static partial class StyleTableReader
{
    /// <summary>The embedded copy of <c>spec/slicer-styles/built-in.xml</c>.</summary>
    internal const string BuiltInSlicerStylesResource = "Rendlio.Ooxml.built-in-slicer-styles.xml";

    private const string ExtensionListElement = "extLst";

    private const string TimelineNamespace = "http://schemas.microsoft.com/office/spreadsheetml/2010/11/main";

    /// <summary>Whether the workbook has a slicer or a timeline, so that a page can ask for one of these styles.</summary>
    private static bool HasSlicers(OpcPartGraph graph) =>
        graph.OfRole(PartRole.Slicer).Any() || graph.OfRole(PartRole.Timeline).Any();

    /// <summary>
    /// The styles that come with Excel, in the colours of a workbook's theme.
    /// </summary>
    /// <remarks>
    /// The pass writes to a report of its own: what it could say about this file would say nothing about the workbook.
    /// </remarks>
    private static SlicerStyles BuiltInSlicerStyles(ResourceGovernor governor, ResolvedTheme? theme)
    {
        Stream stream = typeof(StyleTableReader).Assembly.GetManifestResourceStream(BuiltInSlicerStylesResource)
            ?? throw new InvalidOperationException(BuiltInSlicerStylesResource + " is not embedded.");
        using XmlReader reader = GuardedXml.CreateReader(stream, governor, BuiltInSlicerStylesResource);
        return new StylesPass(
            new ReportBuilder(IntakeMessages.Messages), governor, BuiltInSlicerStylesResource, theme, hasTables: false, slicers: true, CellCheckBoxes.None)
            .Run(reader)
            .Complete(regional: null)
            .SlicerStyles;
    }

    /// <summary>A workbook's own styles with Excel's beside them. A name that both have is the workbook's.</summary>
    private static SlicerStyles Beside(SlicerStyles own, SlicerStyles excel)
    {
        var slicers = new Dictionary<string, SlicerStyle>(excel.Slicers, StringComparer.OrdinalIgnoreCase);
        foreach ((string name, SlicerStyle style) in own.Slicers)
        {
            slicers[name] = style;
        }

        var timelines = new Dictionary<string, TimelineStyle>(excel.Timelines, StringComparer.OrdinalIgnoreCase);
        foreach ((string name, TimelineStyle style) in own.Timelines)
        {
            timelines[name] = style;
        }

        return own with { Slicers = slicers, Timelines = timelines };
    }

    private sealed partial class StylesPass
    {
        /// <summary>The <c>dxf</c> indices of the two parts a <c>tableStyle</c> holds for a slicer, by its name.</summary>
        private readonly Dictionary<string, (int? Whole, int? Header)> _frames = new(StringComparer.OrdinalIgnoreCase);

        private readonly StyleExtension _slicers = new("slicerStyle", SlicerStyles.FirstSlicerStyle, "x14:dxfs");
        private readonly StyleExtension _timelines = new("timelineStyle", SlicerStyles.FirstTimelineStyle, "x15:dxfs");

        /// <summary>What a slicer style takes from the <c>tableStyle</c> of its name.</summary>
        private void AddSlicerFrame(TableStyleDraft style)
        {
            _ = _frames.TryAdd(XStringEscapes.Decode(style.Name), (Of(TableStylePart.WholeTable), Of(TableStylePart.HeaderRow)));

            int? Of(TableStylePart part) =>
                style.Parts.TryGetValue(part, out (int Dxf, int Size) element) ? element.Dxf : null;
        }

        /// <summary>
        /// The <c>extLst</c> of the part, left on its end tag: <c>x14:dxfs</c> and <c>x14:slicerStyles</c> for the
        /// slicers, <c>x15:dxfs</c> and <c>x15:timelineStyles</c> for the timelines.
        /// </summary>
        private void ReadExtensions(XmlReader reader) =>
            XmlSubtree.Children(reader, () =>
            {
                XmlSubtree.Children(reader, () =>
                {
                    StyleExtension? extension = reader.NamespaceURI switch
                    {
                        OoxmlNamespaces.SpreadsheetMlX14 => _slicers,
                        TimelineNamespace => _timelines,
                        _ => null,
                    };

                    if (extension is not null && string.Equals(reader.LocalName, DifferentialFormatsElement, StringComparison.Ordinal))
                    {
                        ReadExtensionFormats(reader, extension);
                        return true;
                    }

                    if (extension is not null && string.Equals(reader.LocalName, extension.Element + "s", StringComparison.Ordinal))
                    {
                        ReadExtensionStyles(reader, extension);
                        return true;
                    }

                    return false;
                });
                return true;
            });

        private void ReadExtensionFormats(XmlReader reader, StyleExtension into)
        {
            foreach (string child in Children(reader))
            {
                if (string.Equals(child, DifferentialFormatElement, StringComparison.Ordinal))
                {
                    Admit(into.Formats.Count / DifferentialFormatsPerStyle);
                    into.Formats.Add(ReadDifferentialFormat(reader));
                }
            }
        }

        private void ReadExtensionStyles(XmlReader reader, StyleExtension into)
        {
            string attribute = "default" + char.ToUpperInvariant(into.Element[0]) + into.Element[1..];
            into.Default = reader.GetAttribute(attribute) is { Length: > 0 } stated ? XStringEscapes.Decode(stated) : into.Default;
            XmlSubtree.Children(reader, () =>
            {
                if (!string.Equals(reader.LocalName, into.Element, StringComparison.Ordinal))
                {
                    return false;
                }

                Admit(into.Styles.Count);
                string name = TableReader.StyleName(reader) ?? string.Empty;
                Dictionary<string, int> parts = new(StringComparer.Ordinal);
                XmlSubtree.Children(reader, () =>
                {
                    // slicerStyleElements, and in it one slicerStyleElement for each part.
                    XmlSubtree.Children(reader, () =>
                    {
                        if (reader.GetAttribute("type") is { } type && FormatIndex(reader) is int format)
                        {
                            _ = parts.TryAdd(type, format);
                        }

                        return false;
                    });
                    return true;
                });

                _ = into.Styles.TryAdd(name, parts);
                _entries.Advance();
                return true;
            });
        }

        private int? FormatIndex(XmlReader reader) => XmlAttributes.ReadIndex(
            reader.GetAttribute("dxfId"), reader.LocalName + "/@dxfId", report, _location);

        /// <summary>The styles with their formats looked up. A <c>dxfId</c> without a format is W2006, once for each id.</summary>
        private SlicerStyles ResolveSlicerStyles(IndexedPalette palette, List<DxfRecord> differentialFormats)
        {
            var missing = new SortedSet<int>();
            Dictionary<string, SlicerStyle> slicers = new(StringComparer.OrdinalIgnoreCase);
            List<DxfRecord> formats = ResolveDifferentialFormats(palette, _slicers.Formats, _slicers.FormatsPath);
            foreach ((string name, Dictionary<string, int> parts) in _slicers.Styles)
            {
                (int? whole, int? header) = _frames.GetValueOrDefault(name);
                slicers.Add(name, new SlicerStyle(
                    Frame(whole),
                    Frame(header),
                    Part("selectedItemWithData"),
                    Part("selectedItemWithNoData"),
                    Part("unselectedItemWithData"),
                    Part("unselectedItemWithNoData")));

                DxfRecord? Part(string type) => Of(formats, parts.TryGetValue(type, out int index) ? index : null);
            }

            Dictionary<string, TimelineStyle> timelines = new(StringComparer.OrdinalIgnoreCase);
            formats = ResolveDifferentialFormats(palette, _timelines.Formats, _timelines.FormatsPath);
            foreach ((string name, Dictionary<string, int> parts) in _timelines.Styles)
            {
                (int? whole, int? header) = _frames.GetValueOrDefault(name);
                timelines.Add(name, new TimelineStyle(
                    Frame(whole),
                    Frame(header),
                    Part("selectionLabel"),
                    Part("timeLevel"),
                    Part("periodLabel1"),
                    Part("periodLabel2"),
                    Part("selectedTimeBlock"),
                    Part("unselectedTimeBlock"),
                    Part("selectedTimeBlockSpace")));

                DxfRecord? Part(string type) => Of(formats, parts.TryGetValue(type, out int index) ? index : null);
            }

            foreach (int index in missing)
            {
                report.Warn(ParseWarnings.DxfIndexOutOfRange, WarningSeverity.Warn, [index], _location);
            }

            return new SlicerStyles(slicers, timelines, _slicers.Default, _timelines.Default);

            // One without a format is reported with the table styles.
            DxfRecord? Frame(int? index) =>
                index is int stated && stated < differentialFormats.Count ? differentialFormats[stated] : null;

            DxfRecord? Of(List<DxfRecord> from, int? index)
            {
                if (index is not int stated)
                {
                    return null;
                }

                if (stated < from.Count)
                {
                    return from[stated];
                }

                _ = missing.Add(stated);
                return null;
            }
        }

        /// <summary>What the part's <c>extLst</c> holds of one of the two kinds of style.</summary>
        private sealed class StyleExtension(string element, string first, string formatsPath)
        {
            /// <summary>The element of one style.</summary>
            internal string Element { get; } = element;

            /// <summary>The path of its formats, for the report.</summary>
            internal string FormatsPath { get; } = formatsPath;

            /// <summary>The style of one that names none.</summary>
            internal string Default { get; set; } = first;

            /// <summary>Its differential formats, which are a table of their own.</summary>
            internal List<DxfDraft> Formats { get; } = [];

            /// <summary>The parts of each style: the format of each, by the part's name in the file.</summary>
            internal Dictionary<string, Dictionary<string, int>> Styles { get; } = new(StringComparer.OrdinalIgnoreCase);
        }
    }
}
