using System.Collections.Frozen;
using System.Globalization;
using System.Xml;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 <b>§12</b> — what the compat report owes a chart at M1, when no family renders yet.
/// </summary>
/// <remarks>
/// <para><b>Why per construct rather than "a chart is present".</b> <c>docs/RUBRIC.md</c> §8 builds
/// <em>O(f)</em> from <b>tag ids</b> and requires, for every tag <c>t</c>, a <c>features[]</c> entry
/// with <c>id = t</c>, a status that is not <c>rendered</c> and a count of at least one. The corpus
/// tags charts per family and per part — <c>F-CHT-pie</c>, <c>F-CHT-column-clustered</c>,
/// <c>F-CHT-axis-category</c> and sixteen more — so one aggregate id would leave every one of those
/// pairs still failing while adding a registry row for nothing. §12's table is therefore
/// construct-by-construct, and <see cref="Detect"/> is the pass that reads it.</para>
/// <para><b>Element names, and seven attributes.</b> The pass reads what an element <em>is</em> and,
/// where §12's row turns on one, its <c>@val</c>: <c>c:barDir</c>, <c>c:grouping</c>,
/// <c>c:symbol</c>, <c>c:smooth</c>, <c>c:scatterStyle</c>, <c>c:explosion</c> and the
/// <c>c:delete</c> that switches a <c>c:dLbls</c> off. No cached series values, no category
/// strings, no <c>c:f</c>, no title text — the report carries no cell contents (ENG-12, FS-09 §5)
/// and a detection needs none of it. Only the ChartML namespace is dispatched on, so the DrawingML
/// a chart embeds decides nothing: an <c>a:t</c> inside a title is skipped, and so is every
/// <c>a:ln</c> and <c>a:solidFill</c>.</para>
/// <para><b>One sentence per part.</b> <b>W4021</b> names the part, so two charts are two sentences
/// and nothing collapses; a part two graphic frames embed is one chart and is reported once. The
/// family codes FS-05 publishes for the renderer — W4002, W4003, W4007, W4013 — are deliberately
/// not raised here: each is a claim about a rendering ("plot omitted", "series not rendered") and at
/// M1 nothing is rendered whatever the grouping is, so W4021 is the whole sentence and the feature
/// entries carry which constructs were in it.</para>
/// <para><b>A malformed part is FS-05's W4020, not FS-01's W1005.</b> The pass catches
/// <see cref="XmlException"/> itself, which is why the parse runs inside the
/// <see cref="PartReader.Read"/> delegate rather than being left to that type's optional arm: FS-05
/// publishes a code for a chart that will not parse and FS-09 §6 puts the wording in the owning
/// module's table. Everything else travels unchanged — a <see cref="ContainerGuardException"/> from
/// the guards beneath carries its own code and exit code (a DOCTYPE is FS-12's W8009), and an
/// encoding §1.4 does not honour is fatal at <see cref="PartReader"/> whatever this module
/// wants.</para>
/// <para><b>Locations name the OPC part.</b> FS-09 §2's model is <c>(sheet, ref, objectId)</c> and a
/// chart part belongs to no cell; which sheet anchors it is knowable only from the drawing's own
/// anchors, and this stage is handed a part graph rather than a model — <c>Rendlio.Ooxml.DrawingReader</c>
/// resolves the <c>r:id</c> of a chart <c>graphicFrame</c> onto the sheet that carries it
/// (<c>DrawingFrame.ChartPartName</c>), and does so a stage later, after the worksheet the drawing
/// hangs off has been read. So <c>objectId</c> carries the part name — the
/// reading FS-01 <b>OPEN-12</b> records for W1008 and the one
/// <c>Rendlio.Ooxml.DetectOnlyParts</c> and <c>Rendlio.Ooxml.MediaParts</c> already take.</para>
/// </remarks>
public static class ChartParts
{
    /// <summary>The ChartML namespace — <c>c:</c> in every FS-05 element name.</summary>
    public const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    /// <summary>The token <b>W4021</b> names a chart by when no chart-type child is recognised.</summary>
    public const string UnknownType = "unknown";

    /// <summary>
    /// The <c>detail</c> §12's sentence carries for a part nothing drew — the sentence a
    /// <c>convert</c> run's unconsumed chart parts get.
    /// </summary>
    public const string NotRenderedDetail =
        "A chart is present and nothing is drawn in its frame (FS-05 §12). Chart rendering arrives "
        + "family by family; until a part's family lands, the area the chart occupies is left as "
        + "the sheet beneath it renders, and each construct the chart part carries is reported "
        + "separately so that a report read on ids alone names what was lost.";

    /// <summary>
    /// The <c>detail</c> §12's sentence carries under a verb that runs no LAYOUT stage.
    /// </summary>
    /// <remarks>
    /// FS-05 <c>OPEN-26</c>'s second policy question. <c>diagnose</c> stops after MODEL (FS-09 §5),
    /// so it never asks a painter anything and cannot know which charts a <c>convert</c> of the same
    /// workbook would draw. Reporting them as drawn would be a claim it has not earned, and
    /// reporting them as <em>not</em> drawn without saying why would be one too, so the sentence
    /// names the verb and points at the one that is definitive.
    /// </remarks>
    public const string NotRenderedByThisVerbDetail =
        "This report comes from the diagnose verb, which stops after the model is built (FS-09 "
        + "§5) and runs no layout, so no chart in this workbook was drawn and none was offered to "
        + "a renderer. Run convert with --report for what is actually drawn (FS-05 §12, OPEN-26).";

    /// <summary>
    /// The chart-type children FS-05's scope table puts in its last row — the M6 families and the
    /// 3-D variants. Every one of them is <see cref="ChartConstruct.Other"/>; the six M1S families
    /// are decided in <see cref="Pass"/> instead, because each of those turns on a grouping or a
    /// direction as well as on its own name.
    /// </summary>
    private static readonly FrozenSet<string> OtherFamilies = new[]
    {
        "doughnutChart",
        "radarChart",
        "bubbleChart",
        "stockChart",
        "surfaceChart",
        "surface3DChart",
        "ofPieChart",
        "bar3DChart",
        "line3DChart",
        "pie3DChart",
        "area3DChart",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The three axis elements §5 gives a plot area, for §12's secondary-axis count.</summary>
    private static readonly FrozenSet<string> AxisElements =
        new[] { "valAx", "catAx", "dateAx" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Every chart-type element FS-05 names: the five the pass below decides a family from, and
    /// the eleven of <c>OtherFamilies</c>.
    /// </summary>
    /// <remarks>
    /// Published to this assembly so <see cref="ChartReader"/> reads the same closed list rather
    /// than deciding what a chart type is by the shape of its name — a <c>c:fooChart</c> a later
    /// dialect invents is a plot to neither of them until §12's table gains a row for it. The two
    /// halves are held together by
    /// <c>ChartReaderTests.Every_element_the_model_calls_a_plot_is_one_section_12_names</c>, which
    /// drives each name through <see cref="Detect"/> and asserts it arrives as a chart-type child.
    /// </remarks>
    internal static readonly FrozenSet<string> ChartTypeElements = new[]
    {
        "barChart",
        "lineChart",
        "areaChart",
        "pieChart",
        "scatterChart",
    }.Concat(OtherFamilies).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Reports every chart part the graph found.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W4020 and W4021 land here.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// A chart part declares an encoding FS-01 §1.4 does not honour: W1004, <c>invalid-input</c>,
    /// exit 3. §1.4 states that arm unconditionally, so it is fatal for an optional part too.
    /// </exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    /// <remarks>
    /// Idempotent per part, not per call, exactly as <c>Rendlio.Ooxml.MediaParts.Report</c> is: the
    /// pipeline calls it once, and calling it twice for one graph would double every entry.
    /// </remarks>
    public static void Report(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);
        DetectParts(package, graph, governor, report).Report(report, NotRenderedDetail);
    }

    /// <summary>
    /// Reads every chart part the graph found and records what §12's pass saw, <b>without</b>
    /// reporting any of it.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">
    /// The run accumulator. Nothing §12 owes is written here — but the read itself reports through
    /// it, because <see cref="PartReader"/> is the one owner of FS-01 §1.4's required-versus-optional
    /// rule and its own warnings are facts about the package either way.
    /// </param>
    /// <returns>The ledger, with one entry per chart part in graph order.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// A chart part declares an encoding FS-01 §1.4 does not honour: W1004, <c>invalid-input</c>,
    /// exit 3. §1.4 states that arm unconditionally, so it is fatal for an optional part too.
    /// </exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    /// <remarks>
    /// <b>The read stays early and the sentence moves late.</b> See
    /// <see cref="ChartDetectionLedger"/> for why the two were split, and FS-05 <b>Open 14</b> for
    /// why this half must run before the intake can throw.
    /// </remarks>
    public static ChartDetectionLedger DetectParts(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        var ledger = new ChartDetectionLedger();
        var seen = new HashSet<string>(OpcPartName.Comparer);

        foreach (GraphPart part in graph.OfRole(PartRole.Chart))
        {
            // A missing or external target has no bytes to read. An unreachable chart is the
            // drawing's problem to state, not this stage's, and FS-01 §2's walk has already
            // recorded the dangling arrow.
            if (part.Part is not { } entry || !seen.Add(entry.Name))
            {
                continue;
            }

            ChartDetection detection = PartReader.Read(
                package,
                governor,
                report,
                entry,
                PartRequirement.Optional,
                Detect)
                // PartReader returns null only from its own XmlException arm, which cannot fire
                // here because Detect catches XmlException and reports the position as W4020's
                // detail instead. Coalesced rather than asserted: a null would otherwise be a
                // NullReferenceException in a stage FS-12 §10.4 makes unconditional.
                ?? ChartDetection.Empty;

            ledger.Record(entry.Name, detection);
        }

        return ledger;
    }

    /// <summary>
    /// Reads one chart part: FS-05 §12's table over a forward-only pass.
    /// </summary>
    /// <param name="reader">
    /// A reader positioned before the part's content, already hardened (FS-12 §4) and already
    /// resolving <c>mc:AlternateContent</c> (FS-01 §2.3).
    /// </param>
    /// <returns>
    /// What the pass found. <see cref="ChartDetection.Failure"/> is non-null when the part was not
    /// well-formed, and the constructs found before that point are still returned.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    public static ChartDetection Detect(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return new Pass().Run(reader);
    }

    /// <summary>
    /// Records one construct under the feature id FS-05 §12's table gives it, at the status §12
    /// gives every row.
    /// </summary>
    /// <remarks>
    /// <para>Twenty-two near-identical arms, and each one has to be written out: analyzer RENDLIO003
    /// (FS-00 §9) accepts only a literal <c>Features.*</c> constant at a
    /// <see cref="ReportBuilder.Add"/> call site, so a lookup table of ids — however tidy — could
    /// not be reported from. What the repetition buys is the property FS-00 §7 wants: a registry row
    /// renamed or removed breaks this file at the next build.</para>
    /// <para>One shared detail for every row, because the reason is the same one for all of them and
    /// <see cref="ReportBuilder.Add"/> keeps only the first non-null detail per (id, status): the
    /// chart is not drawn. What differs between the rows is the id, which is the thing a reader
    /// filters on.</para>
    /// <para>This overload is §12's — the chart was <em>not</em> drawn, so every row is
    /// <c>unsupported</c> and carries that one sentence. A chart a family did render reports
    /// through the overload below, at the status the renderer decided.</para>
    /// <para><b>Internal rather than private</b>, so the mapping can be driven one construct at a
    /// time. Over a whole package only the <em>union</em> of the ids is observable, and a union
    /// cannot see two rows whose ids were swapped — which is the one mistake twenty-two
    /// near-identical arms invite. The grant is to the test assembly alone.</para>
    /// </remarks>
    /// <param name="report">The run accumulator.</param>
    /// <param name="where">The chart part, as FS-09 §2's <c>objectId</c>.</param>
    /// <param name="construct">The construct to record.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="construct"/> is not a value FS-05 §12's table declares.
    /// </exception>
    internal static void Add(ReportBuilder report, ReportLocation where, ChartConstruct construct) =>
        Add(report, where, construct, FeatureStatus.Unsupported, NotRenderedDetail);

    /// <summary>
    /// Records one construct under the feature id FS-05 §12's table gives it, at a status the
    /// caller decided.
    /// </summary>
    /// <remarks>
    /// <para><b>Why the status is a parameter now.</b> §12's own rows are all <c>unsupported</c>,
    /// because at M1 nothing in a chart is drawn. Once a family renders, the same table is the id
    /// list for a chart that <em>was</em> drawn and the status is whatever the renderer decided
    /// construct by construct — <c>rendered</c> for the bars and the axes, <c>approximated</c> for a
    /// data label it did not draw, <c>unsupported</c> for a plot child it omitted. One mapping for
    /// both, so a registry row renamed still breaks this file at the next build and the two callers
    /// cannot disagree about which id a construct is.</para>
    /// <para>The twenty-two near-identical arms are what analyzer RENDLIO003 (FS-00 §9) requires: it
    /// accepts only a literal <c>Features.*</c> constant at a <see cref="ReportBuilder.Add"/> call
    /// site, so a lookup table of ids — however tidy — could not be reported from.</para>
    /// </remarks>
    /// <param name="report">The run accumulator.</param>
    /// <param name="where">The chart, as FS-09 §2's location.</param>
    /// <param name="construct">The construct to record.</param>
    /// <param name="status">What the engine did with it.</param>
    /// <param name="detail">
    /// The documented deviation, for <c>approximated</c> and <c>unsupported</c>;
    /// <see langword="null"/> for <c>rendered</c>, which deviates from nothing.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="construct"/> is not a value FS-05 §12's table declares.
    /// </exception>
    internal static void Add(
        ReportBuilder report,
        ReportLocation where,
        ChartConstruct construct,
        FeatureStatus status,
        string? detail)
    {
        switch (construct)
        {
            case ChartConstruct.ColumnClustered:
                report.Add(Features.F_CHT_ColumnClustered, status, where, detail);
                break;
            case ChartConstruct.BarClustered:
                report.Add(Features.F_CHT_BarClustered, status, where, detail);
                break;
            case ChartConstruct.Line:
                report.Add(Features.F_CHT_Line, status, where, detail);
                break;
            case ChartConstruct.Pie:
                report.Add(Features.F_CHT_Pie, status, where, detail);
                break;
            case ChartConstruct.Area:
                report.Add(Features.F_CHT_Area, status, where, detail);
                break;
            case ChartConstruct.Scatter:
                report.Add(Features.F_CHT_Scatter, status, where, detail);
                break;
            case ChartConstruct.Stacked:
                report.Add(Features.F_CHT_Stacked, status, where, detail);
                break;
            case ChartConstruct.Other:
                report.Add(Features.F_CHT_Other, status, where, detail);
                break;
            case ChartConstruct.AxisValue:
                report.Add(Features.F_CHT_AxisValue, status, where, detail);
                break;
            case ChartConstruct.AxisCategory:
                report.Add(Features.F_CHT_AxisCategory, status, where, detail);
                break;
            case ChartConstruct.DateAxis:
                report.Add(Features.F_CHT_DateAxis, status, where, detail);
                break;
            case ChartConstruct.SecondaryAxis:
                report.Add(Features.F_CHT_SecondaryAxis, status, where, detail);
                break;
            case ChartConstruct.Gridlines:
                report.Add(Features.F_CHT_Gridlines, status, where, detail);
                break;
            case ChartConstruct.Legend:
                report.Add(Features.F_CHT_Legend, status, where, detail);
                break;
            case ChartConstruct.Title:
                report.Add(Features.F_CHT_Title, status, where, detail);
                break;
            case ChartConstruct.Markers:
                report.Add(Features.F_CHT_Markers, status, where, detail);
                break;
            case ChartConstruct.AxisNumberFormat:
                report.Add(Features.F_CHT_AxisNumfmt, status, where, detail);
                break;
            case ChartConstruct.SeriesColors:
                report.Add(Features.F_CHT_SeriesColors, status, where, detail);
                break;
            case ChartConstruct.Smooth:
                report.Add(Features.F_CHT_Smooth, status, where, detail);
                break;
            case ChartConstruct.ManualLayout:
                report.Add(Features.F_CHT_ManualLayout, status, where, detail);
                break;
            case ChartConstruct.DataLabels:
                report.Add(Features.F_CHT_DataLabels, status, where, detail);
                break;
            case ChartConstruct.PieExplosion:
                report.Add(Features.F_CHT_PieExplosion, status, where, detail);
                break;
            default:
                // Unreachable while the enum and this switch agree, which
                // ChartPartsTests.Every_construct_maps_to_a_distinct_registered_feature_id is what
                // keeps true: it drives every declared member through here. Throwing rather than
                // falling through, because a construct the pass found and the report dropped is
                // exactly the silence FS-00 §7 forbids.
                throw new ArgumentOutOfRangeException(
                    nameof(construct),
                    construct,
                    "FS-05 §12 declares this construct and no feature id is recorded for it.");
        }
    }

    /// <summary>
    /// The state of one forward pass. A class rather than a pile of <c>ref</c> locals because
    /// eight of §12's rows are decided at an element's <em>end</em> — a chart type by the grouping
    /// inside it, a <c>c:dLbls</c> by whether it carries a <c>c:delete</c> — and the ancestor chain
    /// has to be carried alongside.
    /// </summary>
    private sealed class Pass
    {
        private readonly List<ChartConstruct> _constructs = [];
        private readonly List<string> _types = [];

        /// <summary>Local names of the ChartML elements currently open, outermost first.</summary>
        private readonly List<string> _open = [];

        /// <summary>The chart-type element currently open. They do not nest, so one is enough.</summary>
        private string? _plot;
        private string? _barDirection;
        private string? _grouping;
        private bool _labelsOpen;
        private bool _labelsDeleted;

        /// <summary>
        /// Axis elements seen in the <c>c:plotArea</c> currently open — the count §12's
        /// secondary-axis row is keyed on, and keeps
        /// (<c>docs/internal/oracle-probes/FS-05-open-1-13.md</c> §11).
        /// </summary>
        private int _axes;
        private bool _rooted;
        private string? _failure;

        internal ChartDetection Run(XmlReader reader)
        {
            try
            {
                Walk(reader);
            }
            catch (XmlException exception)
            {
                _failure = Describe(exception);
            }

            _constructs.Sort(static (left, right) => ((int)left).CompareTo((int)right));
            return new ChartDetection(_constructs, _types, _failure);
        }

        /// <summary>
        /// The parse failure as a position, never as the parser's own words — the reason
        /// <c>PartReader</c> gives for the same choice on W1004/W1005:
        /// <see cref="XmlException.Message"/> is localised from .NET's resources, so it would make
        /// the report read differently on a German host and break FS-01 §7's "no locale reads", and
        /// it can quote the offending markup, which FS-09 §5 forbids a <c>detail</c> from carrying.
        /// </summary>
        private static string Describe(XmlException exception) => string.Format(
            CultureInfo.InvariantCulture,
            "not well-formed XML at line {0}, column {1}",
            exception.LineNumber,
            exception.LinePosition);

        /// <summary>An OOXML boolean attribute: <c>1</c>/<c>true</c> are set, everything else is not.</summary>
        private static bool IsSet(string? value) =>
            string.Equals(value, "1", StringComparison.Ordinal)
            || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

        private static bool IsChartMl(XmlReader reader) =>
            string.Equals(reader.NamespaceURI, ChartNamespace, StringComparison.Ordinal);

        private void Walk(XmlReader reader)
        {
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement)
                {
                    if (IsChartMl(reader))
                    {
                        Finish(reader.LocalName);
                        Pop(reader.LocalName);
                    }

                    continue;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (!_rooted)
                {
                    _rooted = true;
                    if (!IsChartMl(reader))
                    {
                        // FS-05 §1's chartEx row, reached without naming its namespace: a chart part
                        // whose root is not ChartML is a dialect this module does not read, and §1
                        // puts a `cx:` chartEx part in F-CHT-other. Deciding it from "not ChartML"
                        // rather than from the chartex URI is deliberate, and it stays deliberate
                        // now that the URI is written down: FS-01 §2.1 states it, and
                        // RelationshipRegistry carries the row that puts such a part in front of
                        // this pass at all. The reading generalises to any later dialect, where a
                        // namespace test here would need a new branch for each.
                        Record(ChartConstruct.Other);
                        Name(reader.LocalName);
                        return;
                    }
                }

                if (!IsChartMl(reader))
                {
                    continue;
                }

                string name = reader.LocalName;
                bool empty = reader.IsEmptyElement;

                Open(name, reader);

                if (empty)
                {
                    // No EndElement is coming and it was never pushed, so the element's own end is
                    // here. Eight of §12's rows are decided at an end, and `<c:dLbls/>` — a request
                    // for the default labels — is one of them.
                    Finish(name);
                }
                else
                {
                    _open.Add(name);
                }
            }
        }

        private void Open(string name, XmlReader reader)
        {
            switch (name)
            {
                // ---- the plot: its family is resolved at its end, from the children below ----
                case "barChart":
                case "lineChart":
                case "areaChart":
                case "pieChart":
                case "scatterChart":
                    _plot = name;
                    _barDirection = null;
                    _grouping = null;
                    Name(name);
                    break;

                case "barDir":
                    _barDirection = reader.GetAttribute("val");
                    break;

                case "grouping":
                    _grouping = reader.GetAttribute("val");
                    break;

                // ---- one element, one row ----
                case "plotArea":
                    _axes = 0;
                    break;

                case "valAx":
                    Axis(ChartConstruct.AxisValue);
                    break;

                case "catAx":
                    Axis(ChartConstruct.AxisCategory);
                    break;

                case "dateAx":
                    Axis(ChartConstruct.DateAxis);
                    break;

                case "majorGridlines":
                    Record(ChartConstruct.Gridlines);
                    break;

                case "legend":
                    Record(ChartConstruct.Legend);
                    break;

                case "title":
                    Record(ChartConstruct.Title);
                    break;

                case "ser":
                    Record(ChartConstruct.SeriesColors);
                    break;

                case "symbol":
                    // §8's vocabulary: a symbol that is not `none` draws a marker. `<c:marker
                    // val="1"/>` under c:lineChart is a different element — a show-markers flag —
                    // and the auto arm (a c:marker under c:ser with no c:symbol at all) is §12's
                    // measured second arm (docs/internal/oracle-probes/FS-05-open-1-13.md §5),
                    // which this pass does not key on yet; RE-1163 lands it.
                    if (!string.Equals(reader.GetAttribute("val"), "none", StringComparison.Ordinal))
                    {
                        Record(ChartConstruct.Markers);
                    }

                    break;

                case "numFmt":
                    // §5's axis-number-format paragraph, so the axis is the point: a c:numFmt also
                    // sits inside a c:dLbls and inside a c:ser, and neither is an axis label
                    // format. The parent decides.
                    if (Parent() is { } parent && AxisElements.Contains(parent))
                    {
                        Record(ChartConstruct.AxisNumberFormat);
                    }

                    break;

                case "smooth":
                    if (IsSet(reader.GetAttribute("val")))
                    {
                        Record(ChartConstruct.Smooth);
                    }

                    break;

                case "scatterStyle":
                    switch (reader.GetAttribute("val"))
                    {
                        case "smooth":
                        case "smoothMarker":
                            Record(ChartConstruct.Smooth);
                            break;
                        default:
                            break;
                    }

                    break;

                case "manualLayout":
                    // §4.5 is the *plot area's* manual layout. A title's and a legend's layout carry
                    // the same element, and an axis title's sits under c:valAx, which is itself
                    // inside c:plotArea — so the ancestor chain has to be the exact two steps
                    // c:plotArea/c:layout rather than "somewhere under a plot area".
                    if (string.Equals(Parent(), "layout", StringComparison.Ordinal)
                        && string.Equals(Grandparent(), "plotArea", StringComparison.Ordinal))
                    {
                        Record(ChartConstruct.ManualLayout);
                    }

                    break;

                case "dLbls":
                    _labelsOpen = true;
                    _labelsDeleted = false;
                    break;

                case "delete":
                    // §4.8's "requests them": Excel writes `<c:dLbls><c:delete val="1"/></c:dLbls>`
                    // for a chart with labels switched off, and that is not a request. A direct
                    // child only — a c:delete inside a c:dLbl switches off one point's label while
                    // the rest still show, and a c:delete inside an axis is a different rule
                    // entirely (§4.4 keeps a deleted axis's scale).
                    if (_labelsOpen && string.Equals(Parent(), "dLbls", StringComparison.Ordinal))
                    {
                        _labelsDeleted |= IsSet(reader.GetAttribute("val"));
                    }

                    break;

                case "explosion":
                    if (int.TryParse(
                            reader.GetAttribute("val"),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out int explosion)
                        && explosion > 0)
                    {
                        Record(ChartConstruct.PieExplosion);
                    }

                    break;

                default:
                    if (OtherFamilies.Contains(name))
                    {
                        Record(ChartConstruct.Other);
                        Name(name);
                    }

                    break;
            }
        }

        /// <summary>
        /// The one row §12 decides at an element's end besides the seven a chart-type element
        /// yields between them — <c>F-CHT-data-labels</c> — plus the plot's own family, which is
        /// where those seven are settled. Eight rows in all.
        /// </summary>
        private void Finish(string name)
        {
            if (string.Equals(name, "dLbls", StringComparison.Ordinal))
            {
                if (_labelsOpen && !_labelsDeleted)
                {
                    Record(ChartConstruct.DataLabels);
                }

                _labelsOpen = false;
                _labelsDeleted = false;
                return;
            }

            if (!string.Equals(name, _plot, StringComparison.Ordinal))
            {
                return;
            }

            Record(Family(name, _barDirection, _grouping));
            _plot = null;
            _barDirection = null;
            _grouping = null;
        }

        /// <summary>
        /// Which §12 family row a chart-type element satisfies, given the direction and grouping
        /// its children stated.
        /// </summary>
        /// <remarks>
        /// The grouping is asked first because FS-05's scope table gives stacked and percentStacked
        /// a row of their own — <c>F-CHT-stacked</c>, M6 — rather than making them a variant of the
        /// clustered and standard rows that are M1S. A bar chart with no <c>c:grouping</c> is
        /// clustered and a line or area chart with none is standard, which is what the M1S rows are
        /// written for.
        /// </remarks>
        private static ChartConstruct Family(string element, string? barDirection, string? grouping)
        {
            bool stacked = string.Equals(grouping, "stacked", StringComparison.Ordinal)
                || string.Equals(grouping, "percentStacked", StringComparison.Ordinal);

            return element switch
            {
                "pieChart" => ChartConstruct.Pie,
                "scatterChart" => ChartConstruct.Scatter,
                "lineChart" => stacked ? ChartConstruct.Stacked : ChartConstruct.Line,
                "areaChart" => stacked ? ChartConstruct.Stacked : ChartConstruct.Area,
                "barChart" when stacked => ChartConstruct.Stacked,
                "barChart" => string.Equals(barDirection, "bar", StringComparison.Ordinal)
                    ? ChartConstruct.BarClustered
                    : ChartConstruct.ColumnClustered,

                // Unreachable: `element` is `_plot`, which only the five cases above ever set.
                _ => ChartConstruct.Other,
            };
        }

        private void Axis(ChartConstruct construct)
        {
            Record(construct);

            // §12's secondary-axis proxy: a plot area needs two axes (one category and one value,
            // or two value axes for scatter), so a third is a secondary pair. The count stands —
            // both shapes Excel authors for a secondary axis declare exactly four axis elements,
            // Excel writing the unused one as `c:delete val="1"` rather than omitting it, so the
            // count catches the scatter pair an extra-valAx test would miss
            // (docs/internal/oracle-probes/FS-05-open-1-13.md §11).
            if (++_axes > 2)
            {
                Record(ChartConstruct.SecondaryAxis);
            }
        }

        private string? Parent() => _open.Count > 0 ? _open[^1] : null;

        private string? Grandparent() => _open.Count > 1 ? _open[^2] : null;

        private void Pop(string name)
        {
            if (_open.Count > 0 && string.Equals(_open[^1], name, StringComparison.Ordinal))
            {
                _open.RemoveAt(_open.Count - 1);
            }
        }

        private void Record(ChartConstruct construct)
        {
            if (!_constructs.Contains(construct))
            {
                _constructs.Add(construct);
            }
        }

        private void Name(string element)
        {
            if (!_types.Contains(element, StringComparer.Ordinal))
            {
                _types.Add(element);
            }
        }
    }
}
