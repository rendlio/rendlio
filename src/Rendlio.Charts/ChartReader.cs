using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 <b>§1–§2</b> — one ChartML part read into the <see cref="ChartSpace"/> model the families
/// of §3 will render from.
/// </summary>
/// <remarks>
/// <para><b>What it reads.</b> §1's "structure consumed" list in full —
/// <c>c:chartSpace/c:chart</c> → <c>c:title</c>, <c>c:autoTitleDeleted</c>, <c>c:plotArea</c> with
/// its chart-type children and its <c>c:catAx</c>/<c>c:valAx</c>/<c>c:dateAx</c>, <c>c:legend</c>,
/// <c>c:dispBlanksAs</c>, <c>c:spPr</c>, <c>c:txPr</c> — plus §2's series extraction: the name,
/// the categories, the values, the sparse cached points and their format codes. <c>c:f</c> is
/// kept and not followed: the host does that (FS-11 §3.6).</para>
/// <para><b>What it does not do: apply a default, or write a report entry.</b> Every FS-05 default
/// — §3.1's <c>gapWidth</c> 150, §4.3's legend position <c>r</c>, §6's <c>dispBlanksAs</c>
/// <c>gap</c>, §7's fonts and colours — belongs to the renderer, because that is the section that
/// states it and because a model that applied them could not tell a file that said 150 from one
/// that said nothing — and §3.1's defaults for that second case are measured: an absent
/// <c>c:gapWidth</c> is 150 and an absent <c>c:overlap</c> is 0, ECMA's rather than the −27 Excel
/// writes (the unpublished oracle-probe record FS-05-open-1-13 §4). And nothing here reports:
/// the constructs a chart part carries are §12's sentence, raised by
/// <see cref="ChartDetectionLedger.Report"/>, and a second entry from this read would say the same thing
/// twice.</para>
/// <para><b>Why the part is read twice, and why that is not a factoring mistake.</b> §12's pass
/// dispatches on every ChartML element <em>wherever it sits</em> and reads element names only, but
/// for a <c>c:dLbls</c>, which <see cref="ReadDataLabels"/> reads for both;
/// this read consumes the subtrees it does not model and descends into the DrawingML §12 ignores.
/// Folding them into one traversal would change what §12 reports on markup that nests a ChartML
/// element inside a DrawingML one, and §12's output is pinned end to end by
/// <c>ChartFixtureTests</c>. The cost is real and is stated rather than hidden: a chart part is
/// decompressed twice, so its own bytes are charged twice against FS-12 §5's total-uncompressed
/// counter. Chart parts are small — the eight in <c>CHT/detect-families</c> are 1.2–2.7 KB — and
/// the per-entry and ratio guards are unaffected, because each open is one entry read once.</para>
/// <para><b>And why the two passes are separately scheduled.</b> They do not run together: §12's
/// pass runs <em>before</em> FS-01 §3.1's read and this one <em>after</em> it, because this one
/// needs the theme and that one must not wait for it — the intake throws on a malformed required
/// part, and a detection that ran behind it would leave a workbook whose sheets do not parse with
/// no chart sentence in the report FS-12 §10.4 publishes regardless. FS-05 <b>Open 14</b> records
/// the ordering; <c>Rendlio.Engine.WorkbookLoading</c> is where both calls sit, and
/// <c>WorkbookLoadingTests</c> holds each half. What keeps the two from drifting into different
/// ideas of what a chart is, now that neither calls the other, is
/// <see cref="ChartParts.ChartTypeElements"/>: one closed list, dispatched on by both, pinned by
/// <c>ChartReaderTests.Every_element_the_model_calls_a_plot_is_one_section_12_names</c>.</para>
/// <para><b>A part that is not well-formed yields no model.</b> The parse catches
/// <see cref="XmlException"/> itself and returns <see langword="null"/>, which keeps two things
/// true: FS-05's <b>W4020</b> stays the sentence a malformed chart part gets (raised by §12's
/// pass, which reads the same bytes), and FS-01 §1.4's <b>W1005</b> is <em>not</em> raised for it
/// — routing the failure through <see cref="PartReader"/>'s optional arm would put a second,
/// differently-worded warning in the report for one broken part. Everything else travels
/// unchanged: a <see cref="ContainerGuardException"/> from the guards beneath carries its own code
/// and exit code (a DOCTYPE is FS-12's W8009), and an unhonoured encoding is fatal at
/// <see cref="PartReader"/> whatever this module wants.</para>
/// <para><b>Determinism.</b> Two reads of one part produce equal models (FS-00 §3 R4): every list
/// is built in document order, no set or dictionary decides an order, and nothing here reads a
/// clock, the network or a random source (RENDLIO001/002).</para>
/// </remarks>
public static class ChartReader
{
    /// <summary>
    /// The relationship types FS-01 §2.4 lists as declared by a <b>chart</b> part and hands to
    /// this module — the chart style part and the chart colour-style part. FS-05 §1 ignores both
    /// at M1S and reports W4018; <c>themeOverride</c>, the third type a chart declares, is
    /// deliberately not here, because it is not a style part and W4018 does not describe it.
    /// </summary>
    private static readonly string[] StyleRelationshipTypes =
    [
        RelationshipRegistry.MicrosoftOfficePrefix + "2011/relationships/chartStyle",
        RelationshipRegistry.MicrosoftOfficePrefix + "2011/relationships/chartColorStyle",
    ];

    /// <summary>
    /// Reads every chart part the graph found into a model, and reports nothing.
    /// </summary>
    /// <remarks>
    /// FS-05 §12's sentences for the same parts are <see cref="ChartDetectionLedger"/>'s, read
    /// earlier in the run — see this type's remarks for why the two are scheduled apart. A caller
    /// that runs this one alone gets the models and a report with no chart entry in it.
    /// </remarks>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">
    /// The run accumulator. No FS-05 entry is recorded into it here; it is carried for the readers
    /// beneath, which do record — FS-01 §2.3's <c>mc:AlternateContent</c> resolution adds an
    /// <c>F-PARSE-mc-compat</c> occurrence for content it skipped.
    /// </param>
    /// <param name="theme">
    /// The workbook's resolved theme (FS-01 §6.7.2), or <see langword="null"/> when the caller
    /// has none. Required rather than optional: an <c>a:schemeClr</c> that cannot reach it
    /// resolves to nothing, so a caller that read the theme and did not pass it would silently
    /// lose every themed chart colour. It is why FS-01 §3.1's read runs <em>before</em> this
    /// stage in <c>Rendlio.Engine.WorkbookLoading</c>.
    /// </param>
    /// <returns>
    /// One model per well-formed ChartML part, keyed by OPC part name — the key
    /// <see cref="DrawingFrame.ChartPartName"/> carries. A part that is malformed, or whose root is
    /// not <c>c:chartSpace</c>, has no entry.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument other than <paramref name="theme"/> is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// A chart part declares an encoding FS-01 §1.4 does not honour: W1004, <c>invalid-input</c>,
    /// exit 3. §1.4 states that arm unconditionally, so it is fatal for an optional part too.
    /// </exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public static IReadOnlyDictionary<string, ChartSpace> Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        ResolvedTheme? theme)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        bool? excel2007 = null;
        var images = new Lazy<ILookup<string, GraphPart>>(() => graph.Parts
            .Where(static part => part is { Role: PartRole.Image, Part: not null })
            .ToLookup(static part => part.Source, OpcPartName.Comparer));
        var models = new Dictionary<string, ChartSpace>(OpcPartName.Comparer);
        var seen = new HashSet<string>(OpcPartName.Comparer);

        foreach (GraphPart part in graph.OfRole(PartRole.Chart))
        {
            // A missing or external target has no bytes to read, and a part two graphic frames
            // embed is one chart — the same two guards §12's own pass applies, for the same
            // reasons.
            if (part.Part is not { } entry || !seen.Add(entry.Name))
            {
                continue;
            }

            bool styled = HasStylePart(graph, entry.Name);
            Func<string, string?> resolve = Pictures(images, entry.Name);

            // Wrapped, because PartReader's type parameter is constrained to a reference type and
            // its own null means "the optional arm fired" — a different outcome from "the part
            // parsed to no model", which is what a malformed or non-ChartML root gives. Collapsing
            // the two would make W1005's absence unprovable from this call site.
            ChartSpace? space = PartReader.Read(
                package,
                governor,
                report,
                entry,
                PartRequirement.Optional,
                reader => new ChartPartRead(Parse(reader, entry.Name, theme, governor, styled, resolve)))
                ?.Space;

            if (space is not null)
            {
                models[entry.Name] = space with
                {
                    LastEditedByExcel2007 = excel2007 ??= LastEditedByExcel2007(package, graph, governor, report),
                    StatesStyle2010 = space.Style is not null && StatesStyle2010(package, governor, report, entry),
                };
            }
        }

        return models;
    }

    /// <summary>
    /// Reads one chart part.
    /// </summary>
    /// <param name="reader">
    /// A reader positioned before the part's content, already hardened (FS-12 §4) and already
    /// resolving <c>mc:AlternateContent</c> (FS-01 §2.3).
    /// </param>
    /// <param name="partName">The OPC part name, which the model carries.</param>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <param name="governor">
    /// The run's governor. A checkpoint is taken on the cached-point cadence, so a part whose
    /// caches are millions of points cannot run to the deadline without observing cancellation —
    /// FS-12 §5 states no cap on chart cache points (FS-05 <b>Open 15</b>), which makes the
    /// checkpoint the only thing between a hostile cache and the timeout.
    /// </param>
    /// <param name="hasStylePart">
    /// Whether the part's own relationships reach a chart style part — a fact about the graph
    /// rather than about the markup, so the caller supplies it.
    /// </param>
    /// <param name="resolve">
    /// The image part that a relationship id of this part names, or nothing where it names none. A picture
    /// fill has no picture without it.
    /// </param>
    /// <returns>
    /// The model, or <see langword="null"/> when the part is not well-formed or its root is not
    /// <c>c:chartSpace</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="reader"/>, <paramref name="partName"/> or <paramref name="governor"/> is null.
    /// </exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public static ChartSpace? Parse(
        XmlReader reader,
        string partName,
        ResolvedTheme? theme,
        ResourceGovernor governor,
        bool hasStylePart = false,
        Func<string, string?>? resolve = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentNullException.ThrowIfNull(governor);

        try
        {
            return new Pass(partName, theme, governor, hasStylePart, resolve).Run(reader);
        }
        catch (XmlException)
        {
            // The position is W4020's detail and §12's pass is what publishes it; a second report
            // entry from here would say the same thing in different words. What this arm owes is
            // the absence of a half-built model, because a model built from a truncated part would
            // be a chart the file does not contain.
            return null;
        }
    }

    /// <summary>
    /// What one part's read produced, so that <see cref="PartReader"/>'s own null can still be
    /// told from a part that parsed to no model.
    /// </summary>
    /// <param name="Space">The model, or <see langword="null"/> when the part states no chart.</param>
    private sealed record ChartPartRead(ChartSpace? Space);

    /// <summary>The namespace of <c>c14:style</c>, which stands in the <c>mc:Choice</c> FS-01 §2.3 passes over.</summary>
    private const string Chart2010Namespace = "http://schemas.microsoft.com/office/drawing/2007/8/2/chart";

    /// <summary>The namespace Excel 2013 writes what it added to charts in.</summary>
    private const string Chart2012Namespace = "http://schemas.microsoft.com/office/drawing/2012/chart";

    /// <summary>The namespace of what the Excel of Microsoft 365 added to them.</summary>
    private const string Chart2017Namespace = "http://schemas.microsoft.com/office/drawing/2017/03/chart";

    /// <summary>A number format with nothing to print in any of its sections.</summary>
    private const string HidesNumbers = ";;;";

    /// <summary>Whether the workbook's <c>fileVersion/@lastEdited</c> is Excel 2007's <c>4</c> (FS-05 §4.9).</summary>
    internal static bool LastEditedByExcel2007(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        if (graph.OfRole(PartRole.Workbook).FirstOrDefault()?.Part is not { } workbook)
        {
            return false;
        }

        // fileVersion is the workbook's first child: nothing after it is read.
        return PartReader.Read(package, governor, report, workbook, PartRequirement.Optional, static reader =>
        {
            try
            {
                while (reader.Read())
                {
                    if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1)
                    {
                        return string.Equals(reader.LocalName, "fileVersion", StringComparison.Ordinal)
                            ? reader.GetAttribute("lastEdited") ?? string.Empty
                            : string.Empty;
                    }
                }
            }
            catch (Exception fault) when (fault is XmlException or ContainerGuardException)
            {
                // §12's pass asks before the workbook part is read for itself. That read says what is wrong
                // with it, and the charts keep their rows in the report (Open 14).
            }

            return string.Empty;
        }) == "4";
    }

    /// <summary>
    /// One <c>c:dLbls</c> by itself, for §12's pass, which asks it whether labels are wanted (§4.8).
    /// </summary>
    /// <param name="reader">A reader positioned on the element, and left on its end tag.</param>
    /// <param name="governor">The run's governor.</param>
    /// <returns>What the element states, without a theme to resolve a colour against.</returns>
    internal static DataLabels ReadDataLabels(XmlReader reader, ResourceGovernor governor) =>
        new Pass(string.Empty, theme: null, governor, hasStylePart: false, resolve: null).ReadDataLabels(reader);

    /// <summary>Whether a chart part states a <c>c14:style</c>, read past FS-01 §2.3's filter.</summary>
    private static bool StatesStyle2010(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        OpcPart part)
    {
        // It stands before c:chart: nothing from there on is read.
        return PartReader.Read(
            package,
            governor,
            report,
            part,
            PartRequirement.Optional,
            static reader =>
            {
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }

                    if (reader.Depth == 1 && string.Equals(reader.LocalName, "chart", StringComparison.Ordinal))
                    {
                        return "no";
                    }

                    if (string.Equals(reader.LocalName, "style", StringComparison.Ordinal)
                        && string.Equals(reader.NamespaceURI, Chart2010Namespace, StringComparison.Ordinal))
                    {
                        return "yes";
                    }
                }

                return "no";
            },
            applyMarkupCompatibility: false) == "yes";
    }

    /// <summary>What the relationship ids of one chart part name, among the images of the package.</summary>
    /// <remarks>Worked out at the first picture fill, which few charts have.</remarks>
    private static Func<string, string?> Pictures(Lazy<ILookup<string, GraphPart>> images, string chartPart)
    {
        Dictionary<string, string>? names = null;
        return id =>
        {
            if (names is null)
            {
                names = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (GraphPart image in images.Value[chartPart])
                {
                    names.TryAdd(image.RelationshipId, image.Part!.Name);
                }
            }

            return names.GetValueOrDefault(id);
        };
    }

    /// <summary>
    /// Whether the chart part declares a relationship to one of FS-01 §2.4's chart style parts.
    /// </summary>
    private static bool HasStylePart(OpcPartGraph graph, string chartPart)
    {
        foreach (GraphPart part in graph.Parts)
        {
            if (OpcPartName.Comparer.Equals(part.Source, chartPart)
                && Array.Exists(
                    StyleRelationshipTypes,
                    type => string.Equals(part.Type, type, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// One forward pass over a chart part. A class rather than a pile of parameters because the
    /// theme, the checkpoint counter and the part name are threaded through every level of the
    /// walk and none of them changes within one part.
    /// </summary>
    private sealed class Pass(
        string partName,
        ResolvedTheme? theme,
        ResourceGovernor governor,
        bool hasStylePart,
        Func<string, string?>? resolve)
    {
        /// <summary>
        /// FS-12 §6 names no cadence for a chart part, so the entry cadence is used for the reason
        /// <c>MergedCellsReader</c> and <c>DrawingReader</c> both give: a cached point is an entry
        /// of exactly that kind, and §5 caps neither their count nor their total.
        /// </summary>
        private readonly CheckpointCounter _checkpoints =
            CheckpointCounter.PerEntry(governor, PipelineStage.Parse);

        internal ChartSpace? Run(XmlReader reader)
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                // §1 names c:chartSpace as the part's root. A root outside ChartML is the chartEx
                // or later-dialect case §12 reports as F-CHT-other, and a ChartML root that is not
                // a chart space states no chart either — both leave the model absent rather than
                // half-invented, and §12's pass is what says so in the report.
                return IsChart(reader) && Is(reader, "chartSpace") ? ReadChartSpace(reader) : null;
            }

            return null;
        }

        private bool _effects;

        /// <summary>Whether an element that Excel gives a whole look has not (<see cref="ChartSpace.StatesEveryLook"/>).</summary>
        private bool _bare;

        private double? _rotationY;
        private readonly List<string> _pictures = [];
        private readonly HashSet<string> _named = new(OpcPartName.Comparer);

        /// <summary>
        /// One <c>c:spPr</c>, remembering whether any of them states an effect, and whether any leaves one of the three out
        /// that Excel writes (§7.2, measured): the line, the effects, and the fill of what is not itself a line.
        /// </summary>
        private (FillStyle? Fill, LineStyle? Line) Shape(XmlReader reader, bool isLine = false, bool isDrawn = true, Action? onEffectList = null)
        {
            bool whole = false;
            (FillStyle? fill, LineStyle? line) = ChartStyleReader.ReadShapeProperties(reader, theme, any =>
            {
                whole = true;
                _effects |= any;
            }, isDrawn ? PictureOf : null, onEffectList);
            _bare |= !whole || line is null || (fill is null && !isLine);
            return (fill, line);
        }

        /// <summary>
        /// What is recorded by name alone and drawn by nothing here, a trendline, error bars:
        /// a shape in it that is not whole counts for the chart as any other does (§7.2, measured), and an effect of it is
        /// none that the chart owes, nor a picture one that it asks for.
        /// </summary>
        private void Look(XmlReader reader, bool isLine)
        {
            bool effects = _effects;
            _ = Shape(reader, isLine, isDrawn: false);
            _effects = effects;
        }

        private void Looks(XmlReader reader, bool isLine = true) => ChartXml.Children(reader, () =>
        {
            switch (IsChart(reader) ? reader.LocalName : null)
            {
                case "spPr":
                    Look(reader, isLine);
                    return true;

                case "trendlineLbl":
                    Looks(reader, isLine: false);
                    return true;

                default:
                    return false;
            }
        });

        /// <summary>
        /// Reads what §7.2's charts did not answer for — leader lines, the extensions of a series and of its labels: a shape
        /// there that is not whole does not count for the chart.
        /// </summary>
        private T Aside<T>(Func<T> read)
        {
            bool bare = _bare;
            T found = read();
            _bare = bare;
            return found;
        }

        private string? PictureOf(string relationship)
        {
            string? part = resolve?.Invoke(relationship);
            if (part is not null && _named.Add(part))
            {
                _pictures.Add(part);
            }

            return part;
        }

        /// <summary>A picture fill together with the <c>c:pictureOptions</c> beside it.</summary>
        private static FillStyle? WithOptions(FillStyle? fill, (string? Format, double? StackUnit) options) =>
            fill is { Picture: { } picture }
                ? fill with { Picture = picture with { Format = options.Format, StackUnit = options.StackUnit } }
                : fill;

        /// <summary>One <c>c:pictureOptions</c>: how a picture fills a bar.</summary>
        private static (string? Format, double? StackUnit) ReadPictureOptions(XmlReader reader)
        {
            string? format = null;
            double? unit = null;
            ChartXml.Children(reader, () =>
            {
                if (IsChart(reader))
                {
                    switch (reader.LocalName)
                    {
                        case "pictureFormat":
                            format = reader.GetAttribute("val");
                            break;

                        case "pictureStackUnit":
                            unit = ChartXml.Number(reader.GetAttribute("val"));
                            break;
                    }
                }

                return false;
            });

            return (format, unit);
        }

        private static bool IsChart(XmlReader reader) =>
            string.Equals(reader.NamespaceURI, ChartParts.ChartNamespace, StringComparison.Ordinal);

        private static bool Is(XmlReader reader, string localName) =>
            string.Equals(reader.LocalName, localName, StringComparison.Ordinal);

        private ChartSpace ReadChartSpace(XmlReader reader)
        {
            FillStyle? fill = null;
            LineStyle? line = null;
            TextProps? txPr = null;
            ChartTitle? title = null;
            bool? autoTitleDeleted = null;
            PlotArea plotArea = new(null, [], [], null, null);
            ChartLegend? legend = null;
            DisplayBlanks? blanks = null;
            bool? rounded = null;
            bool statesRounded = false;
            int? style = null;
            bool userShapes = false;
            string? pivotTable = null;
            PivotChart? pivot = null;
            bool look = false;
            bool visibleOnly = true;
            bool ofPivotTable = false;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "chart":
                        (title, autoTitleDeleted, plotArea, legend, blanks, visibleOnly) = ReadChart(reader);
                        return true;

                    case "spPr":
                        (fill, line) = Shape(reader);
                        look = true;
                        return true;

                    case "txPr":
                        txPr = ChartStyleReader.ReadTextProperties(reader, theme);
                        return true;

                    case "roundedCorners":
                        rounded = ChartXml.Flag(reader);
                        statesRounded = true;
                        return false;

                    case "style":
                        style = ChartXml.Integer(reader) is { } number and >= 1 and <= 48 ? number : null;
                        return false;

                    case "userShapes":
                        userShapes = true;
                        return false;

                    case "pivotSource":
                        ofPivotTable = true;
                        ChartXml.Children(reader, () =>
                        {
                            if (!IsChart(reader) || !Is(reader, "name"))
                            {
                                return false;
                            }

                            pivotTable = ChartXml.Text(reader);
                            return true;
                        });

                        return true;

                    case "extLst":
                        ChartXml.Children(reader, () =>
                        {
                            ChartXml.Children(reader, () =>
                            {
                                if (!Is(reader, "pivotOptions")
                                    || !string.Equals(reader.NamespaceURI, Chart2010Namespace, StringComparison.Ordinal))
                                {
                                    return false;
                                }

                                pivot = PivotOptions(reader);
                                return true;
                            });

                            return true;
                        });

                        return true;

                    default:
                        return false;
                }
            });

            return new ChartSpace(
                partName,
                fill,
                line,
                txPr,
                title,
                autoTitleDeleted ?? false,
                plotArea,
                legend,
                blanks,
                hasStylePart,
                rounded ?? false)
            {
                RoundedCornersUnstated = !statesRounded,
                AutoTitleUnstated = autoTitleDeleted is null,
                Style = style,
                StatesEveryLook = look && !_bare,
                StatesEffects = _effects,
                PictureParts = _pictures,
                StatesUserShapes = userShapes,
                Pivot = pivotTable is null ? null : (pivot ?? NoButtons) with { Table = pivotTable },
                RotationY = _rotationY,
                LabelsOverMax = _labelsOverMax,
                NotAvailableAsBlank = _notAvailableAsBlank,
                PlotsVisibleOnly = visibleOnly,
                IsOfPivotTable = ofPivotTable,
            };
        }

        /// <summary>Whether a value outside a stated scale keeps its data label (<c>c:showDLblsOverMax</c>).</summary>
        private bool _labelsOverMax = true;

        /// <summary>Whether <c>#N/A</c> is an empty cell (<c>c16r3:dispNaAsBlank</c>).</summary>
        private bool _notAvailableAsBlank;

        private static PivotChart NoButtons { get; } =
            new(string.Empty, Filters: false, Categories: false, Values: false, Series: false, Visible: false);

        /// <summary><c>c14:pivotOptions</c>: which field buttons a pivot chart shows; what is not stated is not shown.</summary>
        private static PivotChart PivotOptions(XmlReader reader)
        {
            PivotChart options = NoButtons;
            ChartXml.Children(reader, () =>
            {
                bool on = ChartXml.Flag(reader) ?? true;
                options = reader.LocalName switch
                {
                    "dropZoneFilter" => options with { Filters = on },
                    "dropZoneCategories" => options with { Categories = on },
                    "dropZoneData" => options with { Values = on },
                    "dropZoneSeries" => options with { Series = on },
                    "dropZonesVisible" => options with { Visible = on },
                    _ => options,
                };
                return false;
            });

            return options;
        }

        private (ChartTitle? Title, bool? AutoTitleDeleted, PlotArea Plot, ChartLegend? Legend, DisplayBlanks? Blanks,
            bool VisibleOnly) ReadChart(XmlReader reader)
        {
            bool visibleOnly = true;
            ChartTitle? title = null;
            bool? autoTitleDeleted = null;
            PlotArea plot = new(null, [], [], null, null);
            ChartLegend? legend = null;
            DisplayBlanks? blanks = null;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "title":
                        title ??= ReadTitle(reader);
                        return true;

                    case "view3D":
                        ChartXml.Children(reader, () =>
                        {
                            if (IsChart(reader) && Is(reader, "rotY"))
                            {
                                _rotationY = ChartXml.Number(reader);
                            }

                            return false;
                        });

                        return true;

                    case "autoTitleDeleted":
                        autoTitleDeleted = ChartXml.Flag(reader) ?? false;
                        return false;

                    case "plotArea":
                        plot = ReadPlotArea(reader);
                        return true;

                    case "legend":
                        legend ??= ReadLegend(reader);
                        return true;

                    case "dispBlanksAs":
                        blanks = Blanks(reader.GetAttribute("val"));
                        return false;

                    case "showDLblsOverMax":
                        _labelsOverMax = ChartXml.Flag(reader) ?? true;
                        return false;

                    case "plotVisOnly":
                        visibleOnly = ChartXml.Flag(reader) ?? true;
                        return false;

                    case "extLst":
                        ChartXml.Children(reader, () =>
                        {
                            ChartXml.Children(reader, () =>
                            {
                                if (!Is2017(reader, "dataDisplayOptions16"))
                                {
                                    return false;
                                }

                                ChartXml.Children(reader, () =>
                                {
                                    _notAvailableAsBlank |= Is2017(reader, "dispNaAsBlank") && ChartXml.Flag(reader) == true;
                                    return false;
                                });

                                return true;
                            });

                            return true;
                        });

                        return true;

                    default:
                        return false;
                }
            });

            return (title, autoTitleDeleted, plot, legend, blanks, visibleOnly);
        }

        private PlotArea ReadPlotArea(XmlReader reader)
        {
            ManualLayout? layout = null;
            List<ChartPlot> plots = [];
            List<ChartAxis> axes = [];
            FillStyle? fill = null;
            LineStyle? line = null;
            bool dataTable = false;
            bool look = false;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                string name = reader.LocalName;

                if (ChartParts.ChartTypeElements.Contains(name))
                {
                    plots.Add(ReadPlot(reader, name));
                    return true;
                }

                switch (name)
                {
                    case "layout":
                        layout ??= ReadLayout(reader);
                        return true;

                    case "catAx":
                        axes.Add(ReadAxis(reader, AxisKind.Category));
                        return true;

                    case "valAx":
                        axes.Add(ReadAxis(reader, AxisKind.Value));
                        return true;

                    case "dateAx":
                        axes.Add(ReadAxis(reader, AxisKind.Date));
                        return true;

                    case "dTable":
                        dataTable = true;
                        return false;

                    case "spPr":
                        (fill, line) = Shape(reader);
                        look = true;
                        return true;

                    default:
                        return false;
                }
            });

            _bare |= !look;
            return new PlotArea(layout, plots, axes, fill, line) { StatesDataTable = dataTable };
        }

        private ChartPlot ReadPlot(XmlReader reader, string element)
        {
            bool isSliced = element is "pieChart" or "doughnutChart";
            bool isLine = element is "lineChart" or "scatterChart" or "stockChart" or "radarChart";
            BarDirection? barDirection = null;
            Grouping? grouping = null;
            bool? varyColors = null;
            int? gapWidth = null;
            int? overlap = null;
            ScatterStyle? scatter = null;
            int? firstSliceAngle = null;
            bool? showMarker = null;
            bool? smooth = null;
            DataLabels? labels = null;
            List<ChartSeries> series = [];
            List<uint> axisIds = [];
            List<string> decorations = [];
            LineStyle? seriesLine = null;
            LineStyle? dropLine = null;
            LineStyle? highLowLine = null;
            UpDownBars? upDownBars = null;
            int? holeSize = null;
            RadarStyle? radar = null;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "serLines":
                        decorations.Add(reader.LocalName);
                        seriesLine = ReadLine(reader);
                        return true;

                    case "dropLines":
                        decorations.Add(reader.LocalName);
                        dropLine = ReadLine(reader);
                        return true;

                    case "hiLowLines":
                        decorations.Add(reader.LocalName);
                        highLowLine = ReadLine(reader);
                        return true;

                    case "upDownBars":
                        decorations.Add(reader.LocalName);
                        upDownBars = ReadUpDownBars(reader);
                        return true;

                    case "holeSize":
                        holeSize = ChartXml.Integer(reader);
                        return false;

                    case "radarStyle":
                        radar = Radar(reader.GetAttribute("val"));
                        return false;

                    case "barDir":
                        barDirection = Direction(reader.GetAttribute("val"));
                        return false;

                    case "grouping":
                        grouping = Group(reader.GetAttribute("val"));
                        return false;

                    case "varyColors":
                        varyColors = ChartXml.Flag(reader);
                        return false;

                    case "gapWidth":
                        gapWidth = ChartXml.Integer(reader);
                        return false;

                    case "overlap":
                        overlap = ChartXml.Integer(reader);
                        return false;

                    case "scatterStyle":
                        scatter = Scatter(reader.GetAttribute("val"));
                        return false;

                    case "firstSliceAng":
                        firstSliceAngle = ChartXml.Integer(reader);
                        return false;

                    case "marker":
                        // At plot level c:marker is a show-markers FLAG, and at series level it is
                        // a marker spec — two different content models under one name, and the
                        // distinction §12's F-CHT-markers row keys its second arm on: a c:marker
                        // whose parent is c:ser and which has no c:symbol child
                        // (the unpublished oracle-probe record FS-05-open-1-13 §5). The parent decides,
                        // and here the parent is the plot.
                        showMarker = ChartXml.Flag(reader);
                        return false;

                    case "smooth":
                        // CT_LineChart's own c:smooth, beside the flag above — a series carries
                        // another (ReadSeries), and the two are kept apart for the same reason.
                        smooth = ChartXml.Flag(reader);
                        return false;

                    case "dLbls":
                        labels ??= ReadDataLabels(reader);
                        return true;

                    case "ser":
                        _checkpoints.Advance();
                        series.Add(ReadSeries(
                            reader,
                            isByPoint: isSliced || varyColors == true,
                            isLine,
                            hasMarkers: isLine && element is not "radarChart"));
                        return true;

                    case "axId":
                        if (ChartXml.Unsigned(reader) is { } id)
                        {
                            axisIds.Add(id);
                        }

                        return false;

                    default:
                        return false;
                }
            });

            // Several series of slices count only when each of them has labels as well (§7.2, measured).
            _bare |= isSliced && series.Count > 1 && series.Any(static one => one.Labels is null);
            return new ChartPlot(
                element,
                barDirection,
                grouping,
                varyColors,
                gapWidth,
                overlap,
                scatter,
                firstSliceAngle,
                showMarker,
                labels,
                series,
                axisIds,
                decorations,
                smooth)
            {
                SeriesLine = seriesLine,
                DropLine = dropLine,
                HighLowLine = highLowLine,
                UpDownBars = upDownBars,
                HoleSize = holeSize,
                RadarStyle = radar,
            };
        }

        /// <summary>One <c>c:upDownBars</c>: how far apart its bars stand and what the two kinds are painted with.</summary>
        private UpDownBars ReadUpDownBars(XmlReader reader)
        {
            UpDownBars bars = new(null, null, null, null, null);
            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "gapWidth":
                        bars = bars with { GapWidth = ChartXml.Integer(reader) };
                        return false;

                    case "upBars":
                        bool upList = false;
                        (FillStyle? upFill, LineStyle? upLine) = OwnShape(reader, () => upList = true);
                        bars = bars with { UpFill = upFill, UpLine = upLine, UpStatesEffectList = upList };
                        return true;

                    case "downBars":
                        bool downList = false;
                        (FillStyle? downFill, LineStyle? downLine) = OwnShape(reader, () => downList = true);
                        bars = bars with { DownFill = downFill, DownLine = downLine, DownStatesEffectList = downList };
                        return true;

                    default:
                        return false;
                }
            });

            return bars;
        }

        /// <summary>The <c>c:spPr</c> of an element that holds nothing else.</summary>
        private (FillStyle? Fill, LineStyle? Line) OwnShape(XmlReader reader, Action? onEffectList = null)
        {
            (FillStyle? Fill, LineStyle? Line) shape = default;
            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader) || !Is(reader, "spPr"))
                {
                    return false;
                }

                shape = Shape(reader, onEffectList: onEffectList);
                return true;
            });

            return shape;
        }

        /// <summary>
        /// §2's series. What Excel writes of a pie, a ring or bars coloured one by one states no look for the series, only
        /// for its points, and those count for it when each of them has one (§7.2, measured).
        /// </summary>
        private ChartSeries ReadSeries(XmlReader reader, bool isByPoint, bool isLine, bool hasMarkers)
        {
            int idx = ChartSeries.Unstated;
            int order = ChartSeries.Unstated;
            string? name = null;
            string? nameReference = null;
            FillStyle? fill = null;
            LineStyle? line = null;
            Marker? marker = null;
            List<DataPoint> points = [];
            DataLabels? labels = null;
            DataRef? categories = null;
            DataRef? values = null;
            DataRef? xValues = null;
            DataRef? yValues = null;
            bool? invert = null;
            bool? smooth = null;
            bool effectList = false;
            int? explosion = null;
            List<string> decorations = [];
            DataRef? labelRange = null;
            FillStyle? invertFill = null;
            LineStyle? invertLine = null;
            (string? Format, double? StackUnit) options = default;
            bool look = false;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "idx":
                        idx = ChartXml.Integer(reader) ?? ChartSeries.Unstated;
                        return false;

                    case "errBars":
                    case "trendline":
                        // FS-05 names neither, so neither is drawn: OPEN-33 and OPEN-34 are the rows,
                        // and their fallback is a report entry on the series' family id. The presence
                        // is all that needs, and of the element only its look is read.
                        decorations.Add(reader.LocalName);
                        Looks(reader);
                        return true;

                    case "order":
                        order = ChartXml.Integer(reader) ?? ChartSeries.Unstated;
                        return false;

                    case "tx":
                        if (name is null)
                        {
                            (name, nameReference) = ReadSeriesName(reader);
                        }

                        return true;

                    case "spPr":
                        (fill, line) = Shape(reader, isLine, onEffectList: () => effectList = true);
                        look = true;
                        return true;

                    case "invertIfNegative":
                        invert = ChartXml.Flag(reader) ?? true;
                        return false;

                    case "pictureOptions":
                        options = ReadPictureOptions(reader);
                        return true;

                    case "marker":
                        marker ??= ReadMarker(reader);
                        return true;

                    case "dPt":
                        points.Add(ReadDataPoint(reader, isLine));
                        return true;

                    case "dLbls":
                        labels ??= ReadDataLabels(reader);
                        return true;

                    case "cat":
                        categories ??= ReadDataRef(reader);
                        return true;

                    case "val":
                        values ??= ReadDataRef(reader);
                        return true;

                    case "xVal":
                        xValues ??= ReadDataRef(reader);
                        return true;

                    case "yVal":
                        yValues ??= ReadDataRef(reader);
                        return true;

                    case "smooth":
                        smooth = ChartXml.Flag(reader);
                        return false;

                    case "explosion":
                        explosion = ChartXml.Integer(reader);
                        return false;

                    case "extLst":
                        (labelRange, invertFill, invertLine) = Aside(() => ReadSeriesExtension(reader));
                        return true;

                    default:
                        return false;
                }
            });

            _bare |= !look && !(isByPoint && EveryPointStatesALook(points, values?.PtCount));

            // A series that can have markers says what they are, or that it has none.
            _bare |= hasMarkers && marker is not ({ Symbol: "none" } or { Fill: not null });
            _bare |= labels is { Deleted: false, TxPr: not { IsWhole: true } };
            return new ChartSeries(
                idx,
                order,
                name,
                WithOptions(fill, options),
                line,
                marker,
                points,
                labels,
                categories,
                values,
                xValues,
                yValues,
                smooth,
                explosion,
                decorations)
            {
                StatesEffectList = effectList,
                InvertIfNegative = invert,
                LabelRange = labelRange,
                InvertFill = invertFill,
                InvertLine = invertLine,
                NameReference = nameReference,
            };
        }

        private static bool EveryPointStatesALook(IEnumerable<DataPoint> points, int? count) => count is > 0
            && points.Where(point => (point.Fill is not null || point.Line is not null) && point.Idx >= 0 && point.Idx < count)
                .Select(static point => new NumberKey(point.Idx!.Value)).Distinct().Count() == count;

        /// <summary>
        /// What a series' extensions state: the texts its labels take from cells — the <c>c15:datalabelsRange</c> —
        /// and what its inverted bars are drawn with, the <c>c14:invertSolidFillFmt</c>.
        /// </summary>
        private (DataRef? LabelRange, FillStyle? InvertFill, LineStyle? InvertLine) ReadSeriesExtension(XmlReader reader)
        {
            DataRef? range = null;
            (FillStyle? Fill, LineStyle? Line) inverted = default;
            ChartXml.Children(reader, () =>
            {
                ChartXml.Children(reader, () =>
                {
                    if (reader.NamespaceURI is Chart2010Namespace && Is(reader, "invertSolidFillFmt"))
                    {
                        ChartXml.Children(reader, () =>
                        {
                            if (!Is(reader, "spPr"))
                            {
                                return false;
                            }

                            inverted = Shape(reader);
                            return true;
                        });

                        return true;
                    }

                    if (!Is2012(reader, "datalabelsRange"))
                    {
                        return false;
                    }

                    DataRef read = ReadCells(reader, "dlblRangeCache");
                    range ??= read;
                    return true;
                });

                return true;
            });

            return (range, inverted.Fill, inverted.Line);
        }

        /// <summary>
        /// The cells that something in a 2012 extension names, a <c>c15:f</c> with a string cache like any other beside it.
        /// </summary>
        /// <param name="reader">A reader positioned on the element round both.</param>
        /// <param name="cacheName">What the cache is called there.</param>
        /// <param name="also">Told the text of every other element there, and what it is called.</param>
        private DataRef ReadCells(XmlReader reader, string cacheName, Action<string, string?>? also = null)
        {
            DataRef? cache = null;
            string? reference = null;
            ChartXml.Children(reader, () =>
            {
                if (cache is null && Is2012(reader, cacheName))
                {
                    cache = ReadCache(reader, numeric: false, multiLevel: false);
                    return true;
                }

                if (Is2012(reader, "f"))
                {
                    reference ??= ChartXml.Text(reader);
                    return true;
                }

                if (also is null || reader.NamespaceURI is not Chart2012Namespace)
                {
                    return false;
                }

                string name = reader.LocalName;
                also(name, ChartXml.Text(reader));
                return true;
            });

            return (cache ?? new DataRef(false, false, false, null, null, [])) with { Reference = reference };
        }

        private static bool Is2012(XmlReader reader, string name) =>
            reader.NamespaceURI is Chart2012Namespace && Is(reader, name);

        private static bool Is2017(XmlReader reader, string name) =>
            reader.NamespaceURI is Chart2017Namespace && Is(reader, name);

        /// <summary>
        /// §2's series name: <c>c:tx/c:strRef/c:strCache/c:pt[0]</c>, or a literal <c>c:tx/c:v</c>.
        /// </summary>
        /// <remarks>
        /// "The first <c>c:pt</c>" in document order rather than "the one whose <c>@idx</c> is 0":
        /// §2 writes <c>c:pt[0]</c>, the cache is sparse, and a name cache Excel writes holds
        /// exactly one point — so the two readings differ only on markup that states more than one
        /// name for one series, where the first is what the file said first.
        /// </remarks>
        private (string? Name, string? Reference) ReadSeriesName(XmlReader reader)
        {
            string? name = null;
            string? reference = null;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "v":
                        name ??= ChartXml.Text(reader);
                        return true;

                    case "strRef":
                        if (name is null)
                        {
                            // The reader is already ON the reference, so the reference itself is
                            // what is read — ReadDataRef looks for one among an element's children
                            // and would find none here.
                            DataRef cache = ReadReference(reader, numeric: false, multiLevel: false);
                            name = cache.Points.Count > 0 ? cache.Points[0].Text : null;
                            reference = cache.Reference;
                            return true;
                        }

                        return false;

                    default:
                        return false;
                }
            });

            return (name, reference);
        }

        private DataPoint ReadDataPoint(XmlReader reader, bool isLine)
        {
            int? idx = null;
            FillStyle? fill = null;
            LineStyle? line = null;
            Marker? marker = null;
            int? explosion = null;
            bool? invert = null;
            (string? Format, double? StackUnit) options = default;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "idx":
                        idx ??= ChartXml.Integer(reader);
                        return false;

                    case "invertIfNegative":
                        invert = ChartXml.Flag(reader) ?? true;
                        return false;

                    case "pictureOptions":
                        options = ReadPictureOptions(reader);
                        return true;

                    case "spPr":
                        (fill, line) = Shape(reader, isLine);
                        return true;

                    case "marker":
                        marker ??= ReadMarker(reader);
                        return true;

                    case "explosion":
                        explosion = ChartXml.Integer(reader);
                        return false;

                    default:
                        return false;
                }
            });

            return new DataPoint(idx, WithOptions(fill, options), line, marker, explosion) { InvertIfNegative = invert };
        }

        private Marker ReadMarker(XmlReader reader)
        {
            string? symbol = null;
            int? size = null;
            FillStyle? fill = null;
            LineStyle? line = null;
            bool effectList = false;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "symbol":
                        symbol ??= reader.GetAttribute("val");
                        return false;

                    case "size":
                        size = ChartXml.Integer(reader);
                        return false;

                    case "spPr":
                        (fill, line) = Shape(reader, onEffectList: () => effectList = true);
                        return true;

                    default:
                        return false;
                }
            });

            return new Marker(symbol, size, fill, line) { StatesEffectList = effectList };
        }

        /// <summary>
        /// Reads a <c>c:cat</c>, <c>c:val</c>, <c>c:xVal</c> or <c>c:yVal</c> — or the
        /// <c>c:strRef</c> of a series name, which has the same shape one level down.
        /// </summary>
        /// <remarks>
        /// <para>§2 names four carriers: <c>c:strRef/c:strCache</c>, <c>c:numRef/c:numCache</c>,
        /// <c>c:multiLvlStrRef</c> and — by omission — nothing else. ECMA-376 admits two more that
        /// hold the same content inline rather than behind a reference, <c>c:numLit</c> and
        /// <c>c:strLit</c>, and both are read here as the caches they are: a literal is a cached
        /// value with no formula in front of it. Reading them is the difference between plotting
        /// such a series and reporting it as no-data (FS-05 <b>Open 16</b>).</para>
        /// <para>The <b>first</b> <c>c:lvl</c> of a <c>c:multiLvlStrRef</c> is the innermost level, and the
        /// others follow from there outwards (§2).</para>
        /// </remarks>
        private DataRef ReadDataRef(XmlReader reader)
        {
            DataRef? found = null;

            ChartXml.Children(reader, () =>
            {
                if (found is not null || !IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "strRef":
                        found = ReadReference(reader, numeric: false, multiLevel: false);
                        return true;

                    case "numRef":
                        found = ReadReference(reader, numeric: true, multiLevel: false);
                        return true;

                    case "multiLvlStrRef":
                        found = ReadReference(reader, numeric: false, multiLevel: true);
                        return true;

                    case "strLit":
                        found = ReadCache(reader, numeric: false, multiLevel: false);
                        return true;

                    case "numLit":
                        found = ReadCache(reader, numeric: true, multiLevel: false);
                        return true;

                    default:
                        return false;
                }
            });

            // No carrier at all: the element is present and states no cached values, which is §2's
            // no-data series (W4001) rather than an absent reference.
            return found ?? new DataRef(false, false, false, null, null, []);
        }

        /// <summary>Reads a <c>c:strRef</c>, <c>c:numRef</c> or <c>c:multiLvlStrRef</c>.</summary>
        private DataRef ReadReference(XmlReader reader, bool numeric, bool multiLevel)
        {
            DataRef? cache = null;
            string? reference = null;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                if (Is(reader, "f"))
                {
                    reference ??= ChartXml.Text(reader);
                    return true;
                }

                if (cache is not null)
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "strCache":
                    case "numCache":
                        cache = ReadCache(reader, numeric, multiLevel);
                        return true;

                    case "multiLvlStrCache":
                        cache = ReadMultiLevelCache(reader);
                        return true;

                    default:
                        return false;
                }
            });

            return (cache ?? new DataRef(false, numeric, multiLevel, null, null, [])) with { Reference = reference };
        }

        /// <summary>
        /// Reads a <c>c:multiLvlStrCache</c>, whose first <c>c:lvl</c> is the innermost. One that has no other is a plain
        /// list of names.
        /// </summary>
        private DataRef ReadMultiLevelCache(XmlReader reader)
        {
            int? count = null;
            List<List<CachePoint>> levels = [];

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "ptCount":
                        count ??= ChartXml.Integer(reader);
                        return false;

                    // One more than is drawn round the innermost is enough to say so.
                    case "lvl" when levels.Count <= ChartDefaults.MaxOuterLevels + 1:
                        _checkpoints.Advance();
                        List<CachePoint> names = [];
                        ReadPoints(reader, numeric: false, names);
                        levels.Add(names);
                        return true;

                    default:
                        return false;
                }
            });

            return new DataRef(true, false, MultiLevel: levels.Count > 1, count, null, levels is [var innermost, ..] ? innermost : [])
            {
                OuterLevels = [.. levels.Skip(1)],
            };
        }

        /// <summary>Reads a <c>c:strCache</c>, <c>c:numCache</c>, <c>c:strLit</c> or <c>c:numLit</c>.</summary>
        private DataRef ReadCache(XmlReader reader, bool numeric, bool multiLevel)
        {
            int? count = null;
            string? formatCode = null;
            List<CachePoint> points = [];

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "ptCount":
                        count ??= ChartXml.Integer(reader);
                        return false;

                    case "formatCode":
                        formatCode ??= ChartXml.Text(reader);
                        return true;

                    case "pt":
                        points.Add(ReadPoint(reader, numeric));
                        return true;

                    default:
                        return false;
                }
            });

            return new DataRef(true, numeric, multiLevel, count, formatCode, points);
        }

        /// <summary>Reads the <c>c:pt</c> children of a <c>c:lvl</c> into an existing list.</summary>
        private void ReadPoints(XmlReader reader, bool numeric, List<CachePoint> points)
        {
            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader) || !Is(reader, "pt"))
                {
                    return false;
                }

                points.Add(ReadPoint(reader, numeric));
                return true;
            });
        }

        /// <summary>
        /// Reads one <c>c:pt</c>. §6: a <c>c:v</c> that is not a finite invariant double in a
        /// numeric cache is a <b>blank point</b> — which is what Excel's cached <c>#N/A</c> is.
        /// </summary>
        private CachePoint ReadPoint(XmlReader reader, bool numeric)
        {
            _checkpoints.Advance();

            // A @idx that is absent or unreadable states no position, and 0 is a position — two
            // such points would both claim the first category and be indistinguishable from one
            // the file really put there. Carried as null, the reading a c:dPt's own index already
            // takes (FS-05 Open 16 (e)).
            int? idx = ChartXml.Integer(reader.GetAttribute("idx"));
            string? formatCode = reader.GetAttribute("formatCode");
            string? text = null;

            ChartXml.Children(reader, () =>
            {
                if (text is not null || !IsChart(reader) || !Is(reader, "v"))
                {
                    return false;
                }

                // A cell with a space in it has a name, and one without a text has none (§2).
                text = ChartXml.Text(reader, blanks: true);
                return true;
            });

            return numeric
                ? new CachePoint(idx, ChartXml.Number(text), null, formatCode) { NotAvailable = text?.Trim() == "#N/A" }
                : new CachePoint(idx, null, text, formatCode);
        }

        private ChartAxis ReadAxis(XmlReader reader, AxisKind kind)
        {
            uint id = 0;
            uint crossAxis = 0;
            AxisPosition? position = null;
            bool? deleted = null;
            bool? auto = null;
            AxisScaling scaling = new(null, null, null, false);
            LineStyle? gridlineLine = null;
            LineStyle? minorLine = null;
            DisplayUnits? units = null;
            AxisCrossing? crosses = null;
            double? crossesAt = null;
            bool majorGridlines = false;
            bool minorGridlines = false;
            ChartTitle? title = null;
            NumberFormat? numberFormat = null;
            TickMark? majorTick = null;
            TickMark? minorTick = null;
            TickLabelPosition? labelPosition = null;
            CrossBetween? crossBetween = null;
            double? majorUnit = null;
            double? minorUnit = null;
            TimeUnit? baseTime = null;
            TimeUnit? majorTime = null;
            int? labelSkip = null;
            int? markSkip = null;
            int? labelOffset = null;
            bool? noLevels = null;
            LineStyle? line = null;
            TextProps? txPr = null;
            bool look = false;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "axId":
                        id = ChartXml.Unsigned(reader) ?? id;
                        return false;

                    case "crosses":
                        crosses = reader.GetAttribute("val") switch
                        {
                            "autoZero" => AxisCrossing.AutoZero,
                            "min" => AxisCrossing.Minimum,
                            "max" => AxisCrossing.Maximum,
                            _ => null,
                        };
                        return false;

                    case "crossesAt":
                        crossesAt = ChartXml.Number(reader);
                        return false;

                    case "crossAx":
                        crossAxis = ChartXml.Unsigned(reader) ?? crossAxis;
                        return false;

                    case "axPos":
                        position = Position(reader.GetAttribute("val"));
                        return false;

                    case "delete":
                        // CT_Boolean: an element with no @val says true.
                        deleted = ChartXml.Flag(reader) ?? reader.GetAttribute("val") is null;
                        return false;

                    case "auto":
                        auto = ChartXml.Flag(reader) ?? reader.GetAttribute("val") is null;
                        return false;

                    case "scaling":
                        scaling = ReadScaling(reader);
                        return true;

                    case "majorGridlines":
                        majorGridlines = true;
                        gridlineLine = ReadLine(reader, needsLook: true);
                        return true;

                    case "minorGridlines":
                        minorGridlines = true;
                        minorLine = ReadLine(reader, needsLook: true);
                        return true;

                    case "dispUnits":
                        units = ReadDisplayUnits(reader);
                        return true;

                    case "title":
                        title ??= ReadTitle(reader);
                        return true;

                    case "numFmt":
                        numberFormat ??= ReadNumberFormat(reader);
                        return false;

                    case "majorTickMark":
                        majorTick = Tick(reader.GetAttribute("val"));
                        return false;

                    case "minorTickMark":
                        minorTick = Tick(reader.GetAttribute("val"));
                        return false;

                    case "tickLblPos":
                        labelPosition = LabelPosition(reader.GetAttribute("val"));
                        return false;

                    case "crossBetween":
                        crossBetween = Between(reader.GetAttribute("val"));
                        return false;

                    case "majorUnit":
                        majorUnit = ChartXml.Number(reader);
                        return false;

                    case "baseTimeUnit":
                        baseTime = Time(reader.GetAttribute("val"));
                        return false;

                    case "majorTimeUnit":
                        majorTime = Time(reader.GetAttribute("val"));
                        return false;

                    case "minorUnit":
                        minorUnit = ChartXml.Number(reader);
                        return false;

                    case "tickLblSkip":
                        labelSkip = ChartXml.Integer(reader);
                        return false;

                    case "tickMarkSkip":
                        markSkip = ChartXml.Integer(reader);
                        return false;

                    case "lblOffset":
                        labelOffset = ChartXml.Integer(reader);
                        return false;

                    case "noMultiLvlLbl":
                        noLevels = ChartXml.Flag(reader) ?? reader.GetAttribute("val") is null;
                        return false;

                    case "spPr":
                        (_, line) = Shape(reader);
                        look = true;
                        return true;

                    case "txPr":
                        txPr = ChartStyleReader.ReadTextProperties(reader, theme);
                        return true;

                    default:
                        return false;
                }
            });

            // One that is deleted has none in Excel's own files either.
            _bare |= deleted != true && (!look || txPr is not { IsWhole: true });
            return new ChartAxis(
                kind,
                id,
                crossAxis,
                position,
                deleted ?? false,
                scaling,
                majorGridlines,
                minorGridlines,
                title,
                numberFormat,
                majorTick,
                minorTick,
                labelPosition,
                crossBetween,
                majorUnit,
                minorUnit,
                labelSkip,
                markSkip,
                line,
                txPr)
            {
                MajorGridlineLine = gridlineLine,
                Crosses = crosses,
                CrossesAt = crossesAt,
                MinorGridlineLine = minorLine,
                DeletedUnstated = deleted is null,
                Auto = auto,
                DisplayUnits = units,
                BaseTimeUnit = baseTime,
                MajorTimeUnit = majorTime,
                LabelOffset = labelOffset,
                NoMultiLevelLabels = noLevels,
            };
        }

        /// <summary>The line an element that is nothing else states: gridlines, series lines, leader lines.</summary>
        /// <param name="reader">A reader positioned on the element.</param>
        /// <param name="needsLook">Whether one without a shape counts for the chart (§7.2), as gridlines do.</param>
        private LineStyle? ReadLine(XmlReader reader, bool needsLook = false)
        {
            LineStyle? line = null;
            bool look = false;
            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader) || !Is(reader, "spPr"))
                {
                    return false;
                }

                (_, line) = Shape(reader, isLine: true);
                look = true;
                return true;
            });

            _bare |= needsLook && !look;
            return line;
        }

        /// <summary>A <c>c:dispUnits</c>, or <see langword="null"/> for one whose unit is no number to divide by.</summary>
        private DisplayUnits? ReadDisplayUnits(XmlReader reader)
        {
            double divisor = 0.0;
            string text = string.Empty;
            ChartTitle? label = null;
            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "builtInUnit":
                        (divisor, text) = reader.GetAttribute("val") switch
                        {
                            "hundreds" => (1e2, "Hundreds"),
                            null or "thousands" => (1e3, "Thousands"),
                            "tenThousands" => (1e4, "x 10000"),
                            "hundredThousands" => (1e5, "x 100000"),
                            "millions" => (1e6, "Millions"),
                            "tenMillions" => (1e7, "x 10000000"),
                            "hundredMillions" => (1e8, "x 100000000"),
                            "billions" => (1e9, "Billions"),
                            "trillions" => (1e12, "Trillions"),
                            _ => (0.0, string.Empty),
                        };
                        return false;

                    case "custUnit":
                        divisor = ChartXml.Number(reader) ?? 0.0;
                        text = string.Create(CultureInfo.InvariantCulture, $"x {divisor}");
                        return false;

                    case "dispUnitsLbl":
                        label = ReadTitle(reader);
                        return true;

                    default:
                        return false;
                }
            });

            // One whose text is empty takes no room, as a title of that kind does (measured).
            bool isEmpty = label?.Runs is { } runs && runs.All(static run => run.Text.Length == 0);
            return divisor > 0.0 ? new DisplayUnits(divisor, text, isEmpty ? null : label) : null;
        }

        private static AxisScaling ReadScaling(XmlReader reader)
        {
            double? min = null;
            double? max = null;
            double? logBase = null;
            bool maxMin = false;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "min":
                        min = ChartXml.Number(reader);
                        return false;

                    case "max":
                        max = ChartXml.Number(reader);
                        return false;

                    case "logBase":
                        logBase = ChartXml.Number(reader);
                        return false;

                    case "orientation":
                        maxMin = string.Equals(reader.GetAttribute("val"), "maxMin", StringComparison.Ordinal);
                        return false;

                    default:
                        return false;
                }
            });

            return new AxisScaling(min, max, logBase, maxMin);
        }

        private static NumberFormat ReadNumberFormat(XmlReader reader)
        {
            // §5: an absent element is sourceLinked, so an absent ATTRIBUTE on a present element
            // takes the same reading — the format follows the data unless the file says otherwise.
            bool linked = reader.GetAttribute("sourceLinked") is not ("0" or "false");

            // In a cell an empty code is General. An axis or a label that states one of its own shows no number at all,
            // and its room is that of a code that hides them (measured, §5).
            return new NumberFormat(reader.GetAttribute("formatCode") switch
            {
                null => string.Empty,
                "" when !linked => HidesNumbers,
                string code => code,
            }, linked);
        }

        private ChartTitle ReadTitle(XmlReader reader)
        {
            IReadOnlyList<ChartTextRun>? runs = null;
            bool? overlay = null;
            FillStyle? fill = null;
            LineStyle? line = null;
            string? reference = null;
            ManualLayout? layout = null;
            TextProps? txPr = null;
            double? turn = null;
            bool look = false;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "tx":
                        if (runs is null)
                        {
                            (runs, reference) = ReadTitleText(reader, stated => turn = stated);
                        }

                        return true;

                    case "overlay":
                        overlay = ChartXml.Flag(reader) ?? reader.GetAttribute("val") is null;
                        return false;

                    case "layout":
                        layout ??= ReadLayout(reader);
                        return true;

                    case "spPr":
                        (fill, line) = Shape(reader);
                        look = true;
                        return true;

                    case "txPr":
                        txPr = ChartStyleReader.ReadTextProperties(reader, theme);
                        return true;

                    default:
                        return false;
                }
            });

            _bare |= !look;
            return new ChartTitle(runs, overlay ?? false, layout, txPr)
            {
                OverlayUnstated = overlay is null,
                TurnDeg = turn ?? (Math.Abs(txPr?.RotationDeg ?? 0.0) <= 90.0 ? txPr?.RotationDeg : null),
                Fill = fill,
                Line = line,
                Reference = reference,
            };
        }

        /// <summary>
        /// Reads a title's <c>c:tx</c>: the runs of its <c>c:rich</c>, or the cached first point of
        /// a <c>c:strRef</c> as a single run.
        /// </summary>
        private (IReadOnlyList<ChartTextRun>? Runs, string? Reference) ReadTitleText(XmlReader reader, Action<double?> turn)
        {
            IReadOnlyList<ChartTextRun>? runs = null;
            string? reference = null;

            ChartXml.Children(reader, () =>
            {
                if (runs is not null || !IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "rich":
                        runs = ChartStyleReader.ReadRichText(reader, theme, turn);
                        return true;

                    case "strRef":
                        // A title bound to a cell. §2's rule for a series name applies for the
                        // same reason — the cache is the only value this module ever has — and the
                        // result is one run with no properties of its own, which §7's defaults
                        // then reach in full.
                        DataRef cache = ReadReference(reader, numeric: false, multiLevel: false);
                        runs = cache.Points.Count > 0 && cache.Points[0].Text is { } text
                            ? [new ChartTextRun(text, null) { HasParagraphDefaults = true }]
                            : null;
                        reference = cache.Reference;
                        return true;

                    default:
                        return false;
                }
            });

            return (runs, reference);
        }

        private ChartLegend ReadLegend(XmlReader reader)
        {
            LegendPosition? position = null;
            bool? overlay = null;
            List<int> deleted = [];
            ManualLayout? layout = null;
            FillStyle? fill = null;
            LineStyle? line = null;
            TextProps? txPr = null;
            bool look = false;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "legendPos":
                        position = Legend(reader.GetAttribute("val"));
                        return false;

                    case "overlay":
                        overlay = ChartXml.Flag(reader) ?? reader.GetAttribute("val") is null;
                        return false;

                    case "legendEntry":
                        if (ReadDeletedEntry(reader) is { } entry)
                        {
                            deleted.Add(entry);
                        }

                        return true;

                    case "layout":
                        layout ??= ReadLayout(reader);
                        return true;

                    case "spPr":
                        (fill, line) = Shape(reader);
                        look = true;
                        return true;

                    case "txPr":
                        txPr = ChartStyleReader.ReadTextProperties(reader, theme);
                        return true;

                    default:
                        return false;
                }
            });

            _bare |= !look || txPr is not { IsWhole: true };
            return new ChartLegend(position, overlay ?? false, layout, fill, line, txPr)
            {
                OverlayUnstated = overlay is null,
                DeletedEntries = deleted,
            };
        }

        /// <summary>The <c>c:idx</c> of a <c>c:legendEntry</c> that states <c>c:delete</c>, or <see langword="null"/>.</summary>
        private static int? ReadDeletedEntry(XmlReader reader)
        {
            int? index = null;
            bool deleted = false;
            ChartXml.Children(reader, () =>
            {
                if (IsChart(reader) && Is(reader, "idx"))
                {
                    index = ChartXml.Integer(reader);
                }
                else if (IsChart(reader) && Is(reader, "delete"))
                {
                    deleted = ChartXml.Flag(reader) ?? reader.GetAttribute("val") is null;
                }

                return false;
            });

            return deleted ? index : null;
        }

        internal DataLabels ReadDataLabels(XmlReader reader)
        {
            bool deleted = false;
            bool? legendKey = null;
            bool? value = null;
            bool? categoryName = null;
            bool? seriesName = null;
            bool? percent = null;
            bool? bubbleSize = null;
            string? position = null;
            string? separator = null;
            NumberFormat? numberFormat = null;
            TextProps? txPr = null;
            bool range = false;
            List<PointLabel> points = [];
            int? idx = null;
            IReadOnlyList<ChartTextRun>? runs = null;
            DataRef? link = null;
            ManualLayout? layout = null;
            FillStyle? fill = null;
            LineStyle? line = null;
            bool? leaders = null;
            LineStyle? leaderLine = null;
            TextBody? body = null;
            LabelExtension extension = new();
            bool look = false;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "delete":
                        // A DIRECT child only, which this walk already guarantees: a c:delete
                        // inside a c:dLbl switches off one point's label while the rest still
                        // show, and that leaves the enclosing element a live request (§4.8).
                        deleted = ChartXml.Flag(reader) ?? false;
                        return false;

                    case "dLbl":
                        // The same content for one point, read by the same walk; one that names no point is nobody's.
                        _checkpoints.Advance();
                        DataLabels own = ReadDataLabels(reader);
                        if (own.PointIdx is { } at)
                        {
                            points.Add(new PointLabel(at, own));
                        }

                        return true;

                    case "idx":
                        idx ??= ChartXml.Integer(reader);
                        return false;

                    case "tx":
                        if (runs is null && link is null)
                        {
                            (runs, link) = ReadLabelText(reader, stated => body = stated);
                            return true;
                        }

                        return false;

                    case "layout":
                        layout ??= ReadLayout(reader);
                        return true;

                    case "spPr":
                        (fill, line) = Shape(reader);
                        look = true;
                        return true;

                    case "showLeaderLines":
                        leaders = ChartXml.Flag(reader);
                        return false;

                    case "leaderLines":
                        leaderLine ??= Aside(() => ReadLine(reader));
                        return true;

                    case "extLst":
                        // Beside anything but a pie it is the extension that asks for leader lines, and the element's
                        // own flag says no.
                        extension = Aside(() => ReadLabelExtension(reader));
                        (range, leaders, leaderLine) = (range || extension.Cells, extension.Leaders ?? leaders, extension.LeaderLine ?? leaderLine);
                        return true;

                    case "showLegendKey":
                        legendKey = ChartXml.Flag(reader);
                        return false;

                    case "showVal":
                        value = ChartXml.Flag(reader);
                        return false;

                    case "showCatName":
                        categoryName = ChartXml.Flag(reader);
                        return false;

                    case "showSerName":
                        seriesName = ChartXml.Flag(reader);
                        return false;

                    case "showPercent":
                        percent = ChartXml.Flag(reader);
                        return false;

                    case "showBubbleSize":
                        bubbleSize = ChartXml.Flag(reader);
                        return false;

                    case "dLblPos":
                        position = reader.GetAttribute("val");
                        return false;

                    case "separator":
                        // A new line between the parts of a label is a separator of nothing but white space.
                        separator ??= ChartXml.Text(reader, blanks: true);
                        return true;

                    case "numFmt":
                        numberFormat ??= ReadNumberFormat(reader);
                        return false;

                    case "txPr":
                        txPr = ChartStyleReader.ReadTextProperties(reader, theme, stated => body ??= stated);
                        return true;

                    default:
                        return false;
                }
            });

            // Labels may leave their shape unsaid, a point's own only together with its text (§7.2, measured).
            _bare |= (look && txPr is not { IsWhole: true }) || (idx is not null && !look && txPr is not null);
            return new DataLabels(
                deleted,
                legendKey,
                value,
                categoryName,
                seriesName,
                percent,
                bubbleSize,
                position,
                separator,
                numberFormat,
                txPr)
            {
                ShowRange = range,
                Points = points,
                PointIdx = idx,
                Runs = WithCells(runs, extension.Fields),
                Link = link,
                Layout = layout,
                HasShape = look,
                Fill = fill,
                Line = line,
                ShowLeaderLines = leaders,
                LeaderLine = leaderLine,
                Shape = extension.Shape,
                Size = extension.Size,
                Body = body,
            };
        }

        /// <summary>
        /// What a single label states in place of its parts: a <c>c:rich</c> text, fields and all, or the cells it is
        /// linked to.
        /// </summary>
        /// <param name="reader">A reader positioned on the <c>c:tx</c>.</param>
        /// <param name="body">Told how it stands in the label's box.</param>
        private (IReadOnlyList<ChartTextRun>? Runs, DataRef? Link) ReadLabelText(XmlReader reader, Action<TextBody> body)
        {
            IReadOnlyList<ChartTextRun>? runs = null;
            DataRef? link = null;
            ChartXml.Children(reader, () =>
            {
                if (runs is not null || link is not null || !IsChart(reader))
                {
                    return false;
                }

                if (Is(reader, "strRef"))
                {
                    link = ReadReference(reader, numeric: false, multiLevel: false);
                    return true;
                }

                if (!Is(reader, "rich"))
                {
                    return false;
                }

                runs = ChartStyleReader.ReadRichText(reader, theme, fields: true, body: body);
                return true;
            });

            return (runs, link);
        }

        /// <summary>A label's text, each field that names a cell with the cells its entry in the table names.</summary>
        private static IReadOnlyList<ChartTextRun>? WithCells(IReadOnlyList<ChartTextRun>? runs, Dictionary<string, DataRef>? fields) =>
            runs is null || fields is null
                ? runs
                : [.. runs.Select(run => run is { Field: "CELLREF", FieldId: { } id } ? run with { Cells = fields.GetValueOrDefault(id) } : run)];

        /// <summary>What the 2012 extension of a <c>c:dLbls</c> or a <c>c:dLbl</c> states.</summary>
        /// <param name="Cells">That the labels come from cells.</param>
        /// <param name="Leaders">Whether they have leader lines, or <see langword="null"/>.</param>
        /// <param name="LeaderLine">What those are drawn with, or <see langword="null"/>.</param>
        /// <param name="Shape">The shape of their box, or <see langword="null"/>.</param>
        /// <param name="Size">How large that is, or <see langword="null"/>.</param>
        /// <param name="Fields">The cells of the <c>CELLREF</c> fields of its text, by their id, or <see langword="null"/>.</param>
        private sealed record LabelExtension(
            bool Cells = false,
            bool? Leaders = null,
            LineStyle? LeaderLine = null,
            string? Shape = null,
            ManualLayout? Size = null,
            Dictionary<string, DataRef>? Fields = null);

        private LabelExtension ReadLabelExtension(XmlReader reader)
        {
            bool cells = false;
            bool? leaders = null;
            LineStyle? line = null;
            string? shape = null;
            ManualLayout? size = null;
            Dictionary<string, DataRef>? fields = null;
            ChartXml.Children(reader, () =>
            {
                ChartXml.Children(reader, () =>
                {
                    if (Is2012(reader, "showDataLabelsRange"))
                    {
                        cells |= ChartXml.Flag(reader) == true;
                    }
                    else if (Is2012(reader, "showLeaderLines"))
                    {
                        leaders = ChartXml.Flag(reader);
                    }
                    else if (Is2012(reader, "leaderLines"))
                    {
                        line ??= ReadLine(reader);
                        return true;
                    }
                    else if (Is2012(reader, "spPr"))
                    {
                        ChartXml.Children(reader, () =>
                        {
                            shape ??= reader.LocalName is "prstGeom" ? reader.GetAttribute("prst") : null;
                            return false;
                        });

                        return true;
                    }
                    else if (Is2012(reader, "layout"))
                    {
                        size ??= ReadLayout(reader);
                        return true;
                    }
                    else if (Is2012(reader, "dlblFieldTable"))
                    {
                        ChartXml.Children(reader, () =>
                        {
                            if (!Is2012(reader, "dlblFTEntry"))
                            {
                                return false;
                            }

                            _checkpoints.Advance();
                            string? id = null;
                            DataRef cells = ReadCells(reader, "dlblFieldTableCache", (name, text) => id = name is "txfldGUID" ? text : id);
                            if (id is not null)
                            {
                                (fields ??= new(StringComparer.OrdinalIgnoreCase)).TryAdd(id.Trim(), cells);
                            }

                            return true;
                        });

                        return true;
                    }

                    return false;
                });

                return true;
            });

            return new LabelExtension(cells, leaders, line, shape, size, fields);
        }

        /// <summary>
        /// Reads a <c>c:layout</c>. An empty <c>&lt;c:layout/&gt;</c> — what Excel writes for an
        /// automatically placed plot — states no manual layout, and neither does an absent one.
        /// </summary>
        private static ManualLayout? ReadLayout(XmlReader reader)
        {
            ManualLayout? layout = null;

            ChartXml.Children(reader, () =>
            {
                if (layout is not null || !IsChart(reader) || !Is(reader, "manualLayout"))
                {
                    return false;
                }

                layout = ReadManualLayout(reader);
                return true;
            });

            return layout;
        }

        private static ManualLayout ReadManualLayout(XmlReader reader)
        {
            LayoutTarget? target = null;
            double? x = null;
            double? y = null;
            double? w = null;
            double? h = null;
            LayoutMode? xMode = null;
            LayoutMode? yMode = null;
            LayoutMode? wMode = null;
            LayoutMode? hMode = null;

            ChartXml.Children(reader, () =>
            {
                if (!IsChart(reader))
                {
                    return false;
                }

                switch (reader.LocalName)
                {
                    case "layoutTarget":
                        target = Target(reader.GetAttribute("val"));
                        return false;

                    case "x":
                        x = ChartXml.Number(reader);
                        return false;

                    case "y":
                        y = ChartXml.Number(reader);
                        return false;

                    case "w":
                        w = ChartXml.Number(reader);
                        return false;

                    case "h":
                        h = ChartXml.Number(reader);
                        return false;

                    case "xMode":
                        xMode = Mode(reader.GetAttribute("val"));
                        return false;

                    case "yMode":
                        yMode = Mode(reader.GetAttribute("val"));
                        return false;

                    case "wMode":
                        wMode = Mode(reader.GetAttribute("val"));
                        return false;

                    case "hMode":
                        hMode = Mode(reader.GetAttribute("val"));
                        return false;

                    default:
                        return false;
                }
            });

            return new ManualLayout(target, x, y, w, h, xMode, yMode, wMode, hMode);
        }

        // ---- token → enumeration. A token outside the FS's vocabulary is the Unknown arm rather
        // ---- than an absent member: "the file stated something this module does not read" is a
        // ---- different fact from "the file stated nothing", and every FS-05 rule over these
        // ---- tokens branches on a named value against everything else (FS-05 Open 16).

        private static BarDirection? Direction(string? value) => value switch
        {
            null => null,
            "col" => BarDirection.Column,
            "bar" => BarDirection.Bar,
            _ => BarDirection.Unknown,
        };

        private static Grouping? Group(string? value) => value switch
        {
            null => null,
            "clustered" => Grouping.Clustered,
            "standard" => Grouping.Standard,
            "stacked" => Grouping.Stacked,
            "percentStacked" => Grouping.PercentStacked,
            _ => Grouping.Unknown,
        };

        private static RadarStyle? Radar(string? value) => value switch
        {
            null => null,
            "standard" => RadarStyle.Standard,
            "marker" => RadarStyle.Marker,
            "filled" => RadarStyle.Filled,
            _ => RadarStyle.Unknown,
        };

        private static ScatterStyle? Scatter(string? value) => value switch
        {
            null => null,
            "none" => ScatterStyle.None,
            "marker" => ScatterStyle.Marker,
            "line" => ScatterStyle.Line,
            "lineMarker" => ScatterStyle.LineMarker,
            "smooth" => ScatterStyle.Smooth,
            "smoothMarker" => ScatterStyle.SmoothMarker,
            _ => ScatterStyle.Unknown,
        };

        private static DisplayBlanks? Blanks(string? value) => value switch
        {
            null => null,
            "gap" => DisplayBlanks.Gap,
            "zero" => DisplayBlanks.Zero,
            "span" => DisplayBlanks.Span,
            _ => DisplayBlanks.Unknown,
        };

        private static AxisPosition? Position(string? value) => value switch
        {
            null => null,
            "l" => AxisPosition.Left,
            "r" => AxisPosition.Right,
            "t" => AxisPosition.Top,
            "b" => AxisPosition.Bottom,
            _ => AxisPosition.Unknown,
        };

        private static TickMark? Tick(string? value) => value switch
        {
            null => null,
            "none" => TickMark.None,
            "in" => TickMark.Inside,
            "out" => TickMark.Outside,
            "cross" => TickMark.Cross,
            _ => TickMark.Unknown,
        };

        private static TickLabelPosition? LabelPosition(string? value) => value switch
        {
            null => null,
            "none" => TickLabelPosition.None,
            "low" => TickLabelPosition.Low,
            "high" => TickLabelPosition.High,
            "nextTo" => TickLabelPosition.NextTo,
            _ => TickLabelPosition.Unknown,
        };

        // CT_TimeUnit: an element with no @val says days, and so does a token outside the vocabulary.
        private static TimeUnit Time(string? value) => value switch
        {
            "months" => TimeUnit.Months,
            "years" => TimeUnit.Years,
            _ => TimeUnit.Days,
        };

        private static CrossBetween? Between(string? value) => value switch
        {
            null => null,
            "between" => CrossBetween.Between,
            "midCat" => CrossBetween.MidCat,
            _ => CrossBetween.Unknown,
        };

        private static LegendPosition? Legend(string? value) => value switch
        {
            null => null,
            "r" => LegendPosition.Right,
            "l" => LegendPosition.Left,
            "t" => LegendPosition.Top,
            "b" => LegendPosition.Bottom,
            "tr" => LegendPosition.TopRight,
            _ => LegendPosition.Unknown,
        };

        private static LayoutTarget? Target(string? value) => value switch
        {
            null => null,
            "inner" => LayoutTarget.Inner,
            "outer" => LayoutTarget.Outer,
            _ => LayoutTarget.Unknown,
        };

        private static LayoutMode? Mode(string? value) => value switch
        {
            null => null,
            "factor" => LayoutMode.Factor,
            "edge" => LayoutMode.Edge,
            _ => LayoutMode.Unknown,
        };
    }
}
