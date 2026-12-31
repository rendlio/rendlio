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
/// sentences. <c>Rendlio.Engine.WorkbookLoading</c> therefore reports this ledger from its own
/// failure path before rethrowing, and <see cref="Report"/> is idempotent so the later call on the
/// success path cannot double an entry.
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

    /// <summary>The drawings each chart hangs on, by part name, once for each relationship.</summary>
    /// <remarks>
    /// Never joined with <see cref="Sheets"/>. A small file can name one drawing twenty thousand times and
    /// one chart on it as often, and the pairs of the two would be four hundred million.
    /// </remarks>
    internal ILookup<string, string> Drawings { get; init; } = None;

    /// <summary>The sheets each drawing belongs to, by part name, once for each relationship.</summary>
    internal ILookup<string, string> Sheets { get; init; } = None;

    private static ILookup<string, string> None { get; } =
        Array.Empty<string>().ToLookup(static name => name, OpcPartName.Comparer);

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
    /// A part recorded twice keeps its first reading, which is the same de-duplication
    /// <c>ChartParts.Report</c> applied before this type existed: one part is one chart however many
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
    /// Writes §12's sentence — W4020 where the part was malformed, then W4021, then one occurrence
    /// per construct — for every part no plan consumed.
    /// </summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="detail">
    /// The <c>detail</c> every occurrence carries. FS-05 <c>OPEN-32</c> is why it is a parameter: a
    /// <c>diagnose</c> run reaches no LAYOUT stage, so it cannot know what a <c>convert</c> would
    /// have drawn, and its sentence says so. One shared detail for every row, because the reason is
    /// the same one for all of them and <see cref="ReportBuilder.Add"/> keeps only the first non-null
    /// detail per (id, status); what differs between the rows is the id, which is the thing a reader
    /// filters on.
    /// </param>
    /// <param name="leftOut">
    /// The part names of the chart sheets the run was not asked to print, or <see langword="null"/> for
    /// none. A chart that stands on nothing else is <c>skipped</c>: nothing that would have printed is
    /// missing.
    /// </param>
    /// <param name="sheets">
    /// The sheets as they were read, or <see langword="null"/> when they were not. A chart that is hidden or
    /// set not to print wherever it stands on them is <c>skipped</c>, without a W4021: Excel prints none.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="report"/> or <paramref name="detail"/> is null.
    /// </exception>
    /// <remarks>
    /// <b>Idempotent, deliberately.</b> Called once on the success path and once from the loader's
    /// failure path, and a part reported by either is settled for both — so a run that threw halfway
    /// still carries its chart rows exactly once.
    /// </remarks>
    public void Report(
        ReportBuilder report,
        string detail,
        IReadOnlySet<string>? leftOut = null,
        IReadOnlyList<Sheet>? sheets = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(detail);

        HashSet<string> notAsked = LeftOutDrawings(leftOut);
        HashSet<string> unprinted = Unprinted(sheets ?? []);

        // The report keeps one sentence for all that is skipped, so it has to be true of each.
        string absent = unprinted.Count > 0 ? ChartParts.NotPrintedDetail : ChartParts.LeftOutDetail;
        for (int index = 0; index < _entries.Count; index++)
        {
            Entry entry = _entries[index];
            if (entry.Settled)
            {
                continue;
            }

            _entries[index] = entry with { Settled = true };
            var where = ReportLocation.ForObject(null, entry.PartName);

            if (entry.Detection.Failure is { } failure)
            {
                report.Warn(
                    ChartWarnings.ChartXmlMalformed,
                    ChartWarnings.Severity(ChartWarnings.ChartXmlMalformed),
                    [failure],
                    where);
            }

            bool prints = !unprinted.Contains(entry.PartName);
            if (prints)
            {
                report.Warn(
                    ChartWarnings.ChartNotRendered,
                    ChartWarnings.Severity(ChartWarnings.ChartNotRendered),
                    [entry.PartName, entry.Detection.TypeList],
                    where);
            }

            bool asked = prints && !StandsOnlyOn(notAsked, entry.PartName);
            foreach (ChartConstruct construct in entry.Detection.Constructs)
            {
                ChartParts.Add(
                    report,
                    where,
                    construct,
                    asked ? FeatureStatus.Unsupported : FeatureStatus.Skipped,
                    asked ? detail : absent);
            }
        }
    }

    /// <summary>The charts that stand on a sheet and print nowhere on it (FS-03 OPEN-50), by part name.</summary>
    private static HashSet<string> Unprinted(IReadOnlyList<Sheet> sheets)
    {
        var unprinted = new HashSet<string>(OpcPartName.Comparer);
        var printed = new HashSet<string>(OpcPartName.Comparer);
        foreach (DrawingFrame frame in sheets.SelectMany(static sheet => sheet.Drawings))
        {
            Visit(frame.ChartPartName, frame.Content, !frame.Hidden && frame.PrintsWithSheet);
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

    /// <summary>The drawings that belong to sheets of <paramref name="leftOut"/> and to no other.</summary>
    private HashSet<string> LeftOutDrawings(IReadOnlySet<string>? leftOut) =>
        leftOut is null or { Count: 0 }
            ? []
            : Sheets
                .Where(drawing => drawing.All(leftOut.Contains))
                .Select(static drawing => drawing.Key)
                .ToHashSet(OpcPartName.Comparer);

    /// <summary>
    /// Whether the drawings the chart hangs on are all among <paramref name="drawings"/>. A chart that
    /// hangs on no sheet's drawing stands on none.
    /// </summary>
    private bool StandsOnlyOn(HashSet<string> drawings, string chart)
    {
        IEnumerable<string> own = Drawings[chart].Where(Sheets.Contains);
        return drawings.Count > 0 && own.Any() && own.All(drawings.Contains);
    }

    /// <summary>One part's reading, and whether anything has spoken for it yet.</summary>
    private readonly record struct Entry(string PartName, ChartDetection Detection, bool Settled = false);
}
