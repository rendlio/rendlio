using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// What FS-05 §12's pass found, part by part, held until the run knows which of those charts a
/// family actually drew.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the sentence is held rather than written.</b> §12's W4021 says "a chart is present and
/// nothing is drawn in its frame", and that is false of a chart the renderer draws. But which charts
/// are drawn is not known when the part is read: it depends on the selection, on whether a frame
/// anchors the part on a selected sheet, and on whether §3's families cover what the part holds —
/// none of which exists until after LAYOUT. So the detection <em>read</em> stays where FS-05
/// <b>Open 14</b> put it, ahead of the intake, and only the <em>recording</em> moves to the end.
/// </para>
/// <para>
/// <b>The ordering property Open 14 records is kept, and it is kept here rather than promised.</b>
/// §12's rows have to survive a workbook whose sheets do not parse — the intake throws on a
/// malformed required part, and the report FS-12 §10.4 publishes anyway must still carry the chart
/// sentences. A run that ends before LAYOUT has settled which charts are drawn, in the intake or after
/// it, therefore names them through <see cref="ReportUnfinished"/> before the exception travels on.
/// </para>
/// <para>
/// <b>A consumed part is silent, not re-worded.</b> <see cref="Consume"/> is what a painter calls
/// when it plans a chart; the occurrences that chart owes are then the renderer's, at the statuses
/// it decided (<c>ChartRenderer</c>). A part two graphic frames embed is consumed once, which is
/// §12's own "a part two graphic frames embed is one chart and is reported once".
/// </para>
/// </remarks>
public sealed class ChartDetectionLedger
{
    private readonly List<Entry> _entries = [];
    private readonly Dictionary<string, int> _byPart = new(StringComparer.Ordinal);

    /// <summary>How many chart parts the detection pass reached.</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Records what §12's pass read out of one part. Called by <see cref="ChartParts.DetectParts"/>.
    /// </summary>
    /// <param name="partName">The OPC part name.</param>
    /// <param name="detection">What the pass found.</param>
    /// <exception cref="ArgumentException"><paramref name="partName"/> is null or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="detection"/> is null.</exception>
    /// <remarks>
    /// A part recorded twice keeps its first reading: one part is one chart however many
    /// arrows reach it.
    /// </remarks>
    internal void Record(string partName, ChartDetection detection)
    {
        ArgumentException.ThrowIfNullOrEmpty(partName);
        ArgumentNullException.ThrowIfNull(detection);

        if (_byPart.ContainsKey(partName))
        {
            return;
        }

        _byPart.Add(partName, _entries.Count);
        _entries.Add(new Entry(partName, detection));
    }

    /// <summary>
    /// Marks one part as drawn: it owes §12 no sentence, because something was rendered in its frame.
    /// </summary>
    /// <param name="partName">The OPC part name.</param>
    /// <returns>
    /// <see langword="true"/> when this call is what consumed the part, <see langword="false"/> when
    /// it was already consumed or already reported — which is how a second graphic frame embedding
    /// one chart is told from the first.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="partName"/> is null or empty.</exception>
    public bool Consume(string partName)
    {
        ArgumentException.ThrowIfNullOrEmpty(partName);

        if (!_byPart.TryGetValue(partName, out int index) || _entries[index].Settled)
        {
            return false;
        }

        _entries[index] = _entries[index] with { Settled = true };
        return true;
    }

    /// <summary>
    /// Writes §12's sentence for every part no plan consumed: W4020 where the part was malformed, W4021,
    /// and one occurrence per construct.
    /// </summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="sheets">The sheets of the workbook.</param>
    /// <param name="printed">
    /// The indexes of the sheets this run was asked for. A chart that stands on none of them, or is hidden
    /// or set not to print wherever it stands on them, is <c>skipped</c> without a W4021: nothing that
    /// belongs on a page is missing.
    /// </param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>A part is reported once: a second call, here or to <see cref="ReportUnfinished"/>, adds nothing.</remarks>
    public void Report(ReportBuilder report, IReadOnlyList<Sheet> sheets, IReadOnlySet<int> printed)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(printed);

        HashSet<string> unprinted = Unprinted(sheets, printed);
        foreach ((string part, ChartDetection detection) in Unsettled(report))
        {
            bool skipped = unprinted.Contains(part);
            if (!skipped)
            {
                report.Warn(
                    ChartWarnings.ChartNotRendered,
                    ChartWarnings.Severity(ChartWarnings.ChartNotRendered),
                    [part, detection.TypeList],
                    ReportLocation.ForObject(null, part));
            }

            Add(
                report,
                part,
                detection,
                skipped ? FeatureStatus.Skipped : FeatureStatus.Unsupported,
                skipped ? ChartParts.NotPrintedDetail : ChartParts.NotRenderedDetail);
        }
    }

    /// <summary>
    /// Names the charts of a run that ended before it knew which of them it draws: <c>skipped</c>, and no
    /// W4021, because nobody can say that they would not have been drawn.
    /// </summary>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    public void ReportUnfinished(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);

        foreach ((string part, ChartDetection detection) in Unsettled(report))
        {
            Add(report, part, detection, FeatureStatus.Skipped, ChartParts.RunEndedDetail);
        }
    }

    /// <summary>The parts nothing has spoken for, each settled and its W4020 written as it is handed out.</summary>
    private IEnumerable<(string Part, ChartDetection Detection)> Unsettled(ReportBuilder report)
    {
        for (int index = 0; index < _entries.Count; index++)
        {
            Entry entry = _entries[index];
            if (entry.Settled)
            {
                continue;
            }

            _entries[index] = entry with { Settled = true };
            if (entry.Detection.Failure is { } failure)
            {
                report.Warn(
                    ChartWarnings.ChartXmlMalformed,
                    ChartWarnings.Severity(ChartWarnings.ChartXmlMalformed),
                    [failure],
                    ReportLocation.ForObject(null, entry.PartName));
            }

            yield return (entry.PartName, entry.Detection);
        }
    }

    private static void Add(
        ReportBuilder report, string part, ChartDetection detection, FeatureStatus status, string detail)
    {
        foreach (ChartConstruct construct in detection.Constructs)
        {
            ChartParts.Add(report, ReportLocation.ForObject(null, part), construct, status, detail);
        }
    }

    /// <summary>The charts that stand on a sheet and that no asked-for sheet prints (FS-03 OPEN-50), by part name.</summary>
    private static HashSet<string> Unprinted(IReadOnlyList<Sheet> sheets, IReadOnlySet<int> asked)
    {
        var unprinted = new HashSet<string>(OpcPartName.Comparer);
        var printed = new HashSet<string>(OpcPartName.Comparer);
        foreach (Sheet sheet in sheets)
        {
            foreach (DrawingFrame frame in sheet.Drawings)
            {
                bool prints = asked.Contains(sheet.Index) && !frame.Hidden && frame.PrintsWithSheet && sheet.PrintsDrawings;
                Visit(frame.ChartPartName, frame.Content, prints);
            }
        }

        unprinted.ExceptWith(printed);
        return unprinted;

        void Visit(string? chart, DrawingContent? content, bool prints)
        {
            if (chart is not null)
            {
                (prints ? printed : unprinted).Add(chart);
            }

            foreach (GroupMember member in (content as GroupContent)?.Members ?? [])
            {
                Visit(member.ChartPartName, member.Content, prints && !member.Hidden);
            }
        }
    }

    /// <summary>One part's reading, and whether anything has spoken for it yet.</summary>
    private readonly record struct Entry(string PartName, ChartDetection Detection, bool Settled = false);
}
