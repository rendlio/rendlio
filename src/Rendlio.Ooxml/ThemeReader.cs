using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Gives the workbook its <see cref="ResolvedTheme"/>, out of <c>xl/theme/theme1.xml</c> or out of Excel's own
/// (FS-01 §6.7.3): the twelve <c>a:clrScheme</c> slots, the <c>a:fontScheme</c> major/minor latin typefaces and
/// the <c>a:fmtScheme</c> style matrix (§6.7.2, §6.4; FS-19 §4).
/// </summary>
/// <remarks>
/// <para>The theme part is <b>optional</b> (§2.1), and a workbook always has a theme (§6.7.3): the one Excel
/// keeps for its <c>defaultThemeVersion</c>, also where the package holds a part; else the part's; else the one
/// Excel gives to a workbook without. An absent part is not a finding. One that is malformed is <b>W1005</b>, by
/// <see cref="PartReader"/>'s optional path, and counts as absent.</para>
/// <para>Only what §6.7.2, §6.4 and FS-19 §4 name is read. A slot is one <c>a:srgbClr/@val</c> or
/// one <c>a:sysClr</c>; a slot holding any other DrawingML colour form — <c>a:scrgbClr</c>,
/// <c>a:hslClr</c>, <c>a:prstClr</c>, <c>a:schemeClr</c> — is left unset, and a DrawingML child
/// transform nested inside a slot's colour (<c>a:tint</c>, <c>a:lumMod</c>) is not applied, because
/// §6.7.2 gives the slot as the colour's <c>@val</c> and nothing else. Both readings are recorded
/// as FS-01 <b>OPEN-21</b>. <c>a:fmtScheme</c> is read — since RE-1162 phase 2, because FS-19 §4
/// resolves an <c>xdr:style</c> reference into its four style lists — and
/// <c>a:objectDefaults</c> and <c>a:extraClrSchemeLst</c> are still skipped whole. The
/// depth-relative walk is what keeps an <c>a:srgbClr</c> buried in a fill style or a spare colour
/// scheme from being mistaken for a slot.</para>
/// </remarks>
public static class ThemeReader
{
    private const string ThemeElementsElement = "themeElements";
    private const string ColorSchemeElement = "clrScheme";
    private const string FontSchemeElement = "fontScheme";
    private const string FormatSchemeElement = "fmtScheme";
    private const string MajorFontElement = "majorFont";
    private const string MinorFontElement = "minorFont";
    private const string LatinElement = "latin";
    private const string SrgbColorElement = "srgbClr";
    private const string SystemColorElement = "sysClr";

    /// <summary>
    /// Reads the workbook's theme.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005 and W2002 land here.</param>
    /// <param name="defaultThemeVersion">
    /// <see cref="WorkbookParts.DefaultThemeVersion"/>, or <see langword="null"/> when the workbook states none.
    /// </param>
    /// <returns>The theme.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than the version is null.</exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    public static ResolvedTheme Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        int? defaultThemeVersion)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        OpcPart? found = FindTheme(graph);
        if (OfficeThemes.OfVersion(defaultThemeVersion) is ResolvedTheme own)
        {
            // Excel does not look into the part of such a workbook, so nothing in it is a finding. That the
            // workbook has a theme still is, under the part's name as below.
            if (found is not null)
            {
                report.Add(
                    Features.F_STY_ColorsTheme,
                    FeatureStatus.Rendered,
                    ReportLocation.ForObject(null, found.Name));
            }

            return own;
        }

        if (found is not OpcPart part)
        {
            return OfficeThemes.Default;
        }

        ThemeContent? content = PartReader.Read(
            package,
            governor,
            report,
            part,
            PartRequirement.Optional,
            reader => ParseTheme(reader, report, part.Name));

        if (content is null)
        {
            return OfficeThemes.Default;
        }

        // The theme parsed, so §6.7.2's slot table and §6.4's scheme typefaces are available.
        // `unsupported` is not the status even when a sysClr fell back: the slot still resolves to
        // a colour and renders — inexactly, which §7's status policy calls `approximated`. The
        // detail is ColorReader's shared wording, because that type records the same feature for a
        // colour element that failed to resolve and ReportBuilder keeps only the first non-null
        // detail per (id, status) — two wordings would make which one survives depend on read
        // order. objectId carries the part name for the reason FS-01 OPEN-12 sets out.
        report.Add(
            Features.F_STY_ColorsTheme,
            content.UnknownSystemColors > 0 ? FeatureStatus.Approximated : FeatureStatus.Rendered,
            ReportLocation.ForObject(null, part.Name),
            content.UnknownSystemColors > 0 ? ColorReader.ThemeColorSubstituted : null);

        return content.Theme;
    }

    /// <summary>Reads one of Excel's own themes, which is written like a part and is in no package.</summary>
    /// <param name="xml">The theme, from <see cref="OfficeThemes"/>.</param>
    /// <returns>It.</returns>
    internal static ResolvedTheme ReadOwn(string xml)
    {
        using XmlReader reader = GuardedXml.CreateOwnReader(xml);
        ThemeContent content = ParseTheme(reader, new ReportBuilder(IntakeMessages.Messages), ThemeElementsElement)
            ?? throw new InvalidOperationException("One of Excel's own themes holds no scheme.");
        return content.Theme;
    }

    /// <summary>
    /// The theme part the <em>workbook</em> points at. A chart part may carry a theme override of
    /// its own; §6.7.2's scheme is the workbook's, so the relationship's source decides rather than
    /// the role alone.
    /// </summary>
    private static OpcPart? FindTheme(OpcPartGraph graph)
    {
        if (graph.Workbook?.Part is not OpcPart workbook)
        {
            return null;
        }

        return graph.OfRole(PartRole.Theme)
            .FirstOrDefault(theme => string.Equals(theme.Source, workbook.Name, StringComparison.Ordinal))
            ?.Part;
    }

    /// <summary>
    /// One forward pass. Unlike the flat name-matching loops elsewhere in this project, this walk is
    /// depth-relative: <c>a:srgbClr</c> occurs all over a theme part — in <c>a:fmtScheme</c>'s fill
    /// and line styles, and again in every <c>a:extraClrSchemeLst</c> entry — so matching the name
    /// alone would read a gradient stop as a colour-scheme slot.
    /// </summary>
    private static ThemeContent? ParseTheme(XmlReader reader, ReportBuilder report, string partName)
    {
        var slots = new Rgba?[ResolvedTheme.SlotCount];
        string? majorLatin = null;
        string? minorLatin = null;
        FormatScheme? formatScheme = null;
        int unknownSystemColors = 0;
        int themeElementsDepth = -1;
        bool colorSchemeTaken = false;
        bool fontSchemeTaken = false;
        bool formatSchemeTaken = false;

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || !IsDrawingMl(reader))
            {
                continue;
            }

            if (themeElementsDepth < 0)
            {
                if (string.Equals(reader.LocalName, ThemeElementsElement, StringComparison.Ordinal))
                {
                    themeElementsDepth = reader.Depth;
                }

                continue;
            }

            if (reader.Depth != themeElementsDepth + 1)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case ColorSchemeElement when !colorSchemeTaken:
                    colorSchemeTaken = true;
                    unknownSystemColors = ReadColorScheme(reader, slots, report, partName);
                    break;

                case FontSchemeElement when !fontSchemeTaken:
                    fontSchemeTaken = true;
                    (majorLatin, minorLatin) = ReadFontScheme(reader);
                    break;

                case FormatSchemeElement when !formatSchemeTaken:
                    // FS-19 §4's style matrix. Read here rather than skipped, and read AFTER the
                    // colour scheme: a:clrScheme precedes a:fmtScheme in a:themeElements, so the
                    // slot table below is already filled and a style whose colour is an ordinary
                    // a:schemeClr (rather than the phClr placeholder) resolves against it.
                    formatSchemeTaken = true;
                    formatScheme = DrawingMlReader
                        .ForTheme(report, ReportLocation.ForObject(null, partName), slot => Slot(slots, slot))
                        .ReadFormatScheme(reader);
                    break;

                default:
                    break;
            }
        }

        // A part without an a:themeElements holds no scheme: it is no theme, and saying nothing would
        // leave every theme colour of the workbook changed without a word.
        if (themeElementsDepth < 0)
        {
            return null;
        }

        return new ThemeContent(
            new ResolvedTheme(slots, majorLatin, minorLatin, formatScheme),
            unknownSystemColors);
    }

    /// <summary>One slot of the scheme being filled in, for the <c>a:fmtScheme</c> walk.</summary>
    private static Rgba? Slot(Rgba?[] slots, ThemeColorSlot slot)
    {
        int index = (int)slot;
        return index >= 0 && index < slots.Length ? slots[index] : null;
    }

    /// <summary>
    /// Fills the slot table from one <c>a:clrScheme</c>, leaving the reader on its end element.
    /// </summary>
    /// <returns>How many slots fell back because their <c>a:sysClr/@val</c> is not in §6.7.2's table.</returns>
    private static int ReadColorScheme(XmlReader reader, Rgba?[] slots, ReportBuilder report, string partName)
    {
        int unknownSystemColors = 0;
        if (reader.IsEmptyElement)
        {
            return unknownSystemColors;
        }

        int schemeDepth = reader.Depth;
        ThemeColorSlot? slot = null;
        string slotName = string.Empty;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == schemeDepth)
            {
                return unknownSystemColors;
            }

            if (reader.NodeType != XmlNodeType.Element || !IsDrawingMl(reader))
            {
                continue;
            }

            if (reader.Depth == schemeDepth + 1)
            {
                slotName = reader.LocalName;
                slot = SlotFor(slotName);
                continue;
            }

            if (reader.Depth != schemeDepth + 2 || slot is not ThemeColorSlot target)
            {
                continue;
            }

            // CT_Color holds exactly one colour child. Clearing the slot after the first one makes
            // "first child wins" the implemented rule rather than "last child wins" by accident.
            string element = FormattableString.Invariant($"clrScheme/{slotName}/{reader.LocalName}");
            slot = null;

            switch (reader.LocalName)
            {
                case SrgbColorElement:
                    if (Rgba.TryParseRgb(reader.GetAttribute("val") ?? string.Empty, out Rgba literal))
                    {
                        slots[(int)target] = literal;
                    }
                    else
                    {
                        // Not six hex digits, so the slot states no colour. Left unset rather than
                        // guessed at, and reported: FS-01 OPEN-21.
                        InvalidColor(report, partName, element);
                    }

                    break;

                case SystemColorElement:
                    // @val decides; @lastClr is ignored even when present and disagreeing
                    // (§6.7.2, FS-01 OPEN-6 resolved). An unknown name is black + W2002, and the
                    // slot still resolves — the workbook renders with the substitution reported.
                    if (!ThemeColors.TryGetSystemColor(reader.GetAttribute("val") ?? string.Empty, out Rgba system))
                    {
                        unknownSystemColors++;
                        InvalidColor(report, partName, element);
                    }

                    slots[(int)target] = system;
                    break;

                default:
                    break;
            }
        }

        return unknownSystemColors;
    }

    /// <summary>
    /// Takes the major and minor <b>latin</b> typefaces from one <c>a:fontScheme</c> (§6.4). The
    /// east-asian and complex-script faces are selected by the text module at shaping time (M5), so
    /// they are not read here.
    /// </summary>
    private static (string? Major, string? Minor) ReadFontScheme(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return (null, null);
        }

        int schemeDepth = reader.Depth;
        string? major = null;
        string? minor = null;
        bool inMajor = false;
        bool inMinor = false;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == schemeDepth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || !IsDrawingMl(reader))
            {
                continue;
            }

            if (reader.Depth == schemeDepth + 1)
            {
                inMajor = string.Equals(reader.LocalName, MajorFontElement, StringComparison.Ordinal);
                inMinor = string.Equals(reader.LocalName, MinorFontElement, StringComparison.Ordinal);
                continue;
            }

            if (reader.Depth != schemeDepth + 2
                || !string.Equals(reader.LocalName, LatinElement, StringComparison.Ordinal))
            {
                continue;
            }

            // typeface="" is how a theme spells "no face here"; it is not a font name.
            string? typeface = reader.GetAttribute("typeface") is { Length: > 0 } name ? name : null;
            if (inMajor)
            {
                major ??= typeface;
            }
            else if (inMinor)
            {
                minor ??= typeface;
            }
        }

        return (major, minor);
    }

    private static void InvalidColor(ReportBuilder report, string partName, string element) => report.Warn(
        ParseWarnings.InvalidColour,
        WarningSeverity.Warn,
        [element],
        ReportLocation.ForObject(null, partName));

    private static bool IsDrawingMl(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.DrawingMl, StringComparison.Ordinal);

    // The a:clrScheme element names, mapped to FS-01 §6.7.2's slots. Matched by NAME rather than by
    // position: CT_ColorScheme declares twelve named children, so a producer that omits one shifts
    // nothing.
    private static ThemeColorSlot? SlotFor(string localName) => localName switch
    {
        "dk1" => ThemeColorSlot.Dark1,
        "lt1" => ThemeColorSlot.Light1,
        "dk2" => ThemeColorSlot.Dark2,
        "lt2" => ThemeColorSlot.Light2,
        "accent1" => ThemeColorSlot.Accent1,
        "accent2" => ThemeColorSlot.Accent2,
        "accent3" => ThemeColorSlot.Accent3,
        "accent4" => ThemeColorSlot.Accent4,
        "accent5" => ThemeColorSlot.Accent5,
        "accent6" => ThemeColorSlot.Accent6,
        "hlink" => ThemeColorSlot.Hyperlink,
        "folHlink" => ThemeColorSlot.FollowedHyperlink,
        _ => null,
    };

    /// <summary>
    /// What one pass over the part produced. The fallback count is carried out separately from the
    /// theme because it decides the feature <em>status</em>, which is a property of the read rather
    /// than of the model the read produced.
    /// </summary>
    private sealed record ThemeContent(ResolvedTheme Theme, int UnknownSystemColors);
}
