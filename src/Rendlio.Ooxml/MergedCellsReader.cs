using System.Numerics;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §4.7 — <c>mergeCells/mergeCell/@ref</c> into the sheet's <see cref="Sheet.Merges"/> list,
/// with the overlap rule (W1020), the silent clip to sheet limits, and FS-12 §5's merged-range cap
/// (W8104) enforced as the elements are counted.
/// </summary>
/// <remarks>
/// <para>One sheet's worth of state, so a new instance per worksheet part. §4.7's overlap rule is
/// stated against "a previously accepted merge", which is per-sheet state by construction: two
/// sheets' merges cannot overlap.</para>
/// <para>What this reader deliberately does not decide: which cell in a merged range supplies the
/// value and the format, and how border edges compose across one. §4.7 names the anchor rule and
/// then hands both to the layout module — "border edges are composed by the layout module" — and
/// FS-03 §8.9 owns merge-edge semantics. The model carries ranges.</para>
/// </remarks>
internal sealed class MergedCellsReader
{
    private const string MergeCellElement = "mergeCell";
    private const string ReferenceAttribute = "ref";

    /// <summary>
    /// Rows per bucket of the overlap index. 64 is small enough that the merges a real sheet
    /// carries — one to a few rows tall, spread down the sheet — land in buckets of one or two.
    /// </summary>
    private const int IndexBandRows = 64;

    /// <summary>
    /// How many buckets a range may span before the index stops being used for it. A range taller
    /// than <see cref="IndexBandRows"/> × this is written to <see cref="_unindexed"/> instead of
    /// into every bucket it covers, and a <em>query</em> that tall scans
    /// <see cref="_all"/> whole rather than walking sixteen thousand buckets.
    /// </summary>
    private const int IndexMaxBands = 16;

    /// <summary>
    /// FS-01 §4.7's detail for a <c>mergeCell</c> whose <c>@ref</c> names no rectangle. §4.7 gives
    /// no warning code for one, so the occurrence is the whole entry (FS-01 OPEN-34 (a)).
    /// </summary>
    internal const string NotARangeDetail =
        "A mergeCell/@ref that does not name a rectangle inside the sheet was dropped.";

    /// <summary>
    /// FS-01 §4.7's detail for a merge dropped under the overlap rule. The occurrence is
    /// <see cref="FeatureStatus.Approximated"/> and not <see cref="FeatureStatus.Skipped"/>:
    /// the range the file states is addressable and the cells it names still render, just not as
    /// one block — §7's "rendered inexactly" rather than its "no visual impact", which is also the
    /// exit code W1020's <em>warn</em> severity already implies.
    /// </summary>
    internal const string OverlapDroppedDetail =
        "A merged range overlapping one already accepted was dropped; its cells render unmerged.";

    private readonly ReportBuilder _report;
    private readonly string _sheetName;
    private readonly ResourceGovernor _governor;
    private readonly CheckpointCounter _checkpoints;

    private readonly List<CellRange> _accepted = [];
    private readonly RangeSet _all = new();
    private readonly Dictionary<int, RangeSet> _bands = [];
    private readonly RangeSet _unindexed = new();

    private int _declared;

    /// <summary>Creates the reader for one sheet.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="sheetName">The sheet's name, for the report locations this reader raises.</param>
    /// <param name="governor">
    /// The run's governor: it carries the FS-12 §5 cap this reader enforces, and takes a checkpoint
    /// on the merge cadence so a sheet whose merges are all one element does not run to the
    /// deadline without observing cancellation.
    /// </param>
    internal MergedCellsReader(ReportBuilder report, string sheetName, ResourceGovernor governor)
    {
        _report = report;
        _sheetName = sheetName;
        _governor = governor;

        // FS-12 §6 names no cadence for a merge loop, so `Every` states one rather than leaving
        // the loop uncheckpointed: the entry cadence is the closest analogue §6 does name
        // ("every 10,000 entries inside sharedStrings/styles parsing"), and a mergeCell is an
        // entry of exactly that kind.
        _checkpoints = CheckpointCounter.Every(
            governor,
            PipelineStage.Parse,
            ResourceGovernor.EntryCheckpointInterval);
    }

    /// <summary>The merges that survived §4.7's overlap rule, in document order.</summary>
    internal IReadOnlyList<CellRange> Merges => _accepted;

    /// <summary>
    /// Reads one <c>mergeCells</c> element, leaving the reader on its end tag.
    /// </summary>
    /// <param name="reader">A reader positioned on a <c>mergeCells</c> start tag.</param>
    /// <exception cref="ResourceLimitException">
    /// The sheet declares more merges than <see cref="ResourceLimits.MaxMergedRanges"/>: W8104,
    /// <c>resource-limit</c>, exit 4 (FS-12 §5). Also the run's deadline or memory cap, at a
    /// checkpoint.
    /// </exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    /// <remarks>
    /// <c>mergeCells/@count</c> is ignored and the elements are tallied, which is the same answer
    /// FS-01 §3 gives for <c>sharedStrings</c>'s <c>@count</c>/<c>@uniqueCount</c> ("attributes
    /// ignored, actual count used"). §4.7 does not restate it — FS-01 OPEN-34 (c).
    /// </remarks>
    internal void Read(XmlReader reader) => XmlChildren.Each(reader, name =>
    {
        if (string.Equals(name, MergeCellElement, StringComparison.Ordinal))
        {
            Accept(reader.GetAttribute(ReferenceAttribute));
        }
    });

    private void Accept(string? reference)
    {
        // Counted before anything is parsed or allocated, so a file declaring a hundred and fifty
        // thousand merges is refused at the cap rather than after the ranges behind it exist —
        // the same reason UsedRangeBudget counts a cell before it is read. The tally is of declared
        // elements: an overlapping one still cost the parse that found it, and FS-12's own
        // SEC/merge-explosion fixture pins the count to "the declaration or the element tally".
        _declared++;
        if (_declared > _governor.Limits.MaxMergedRanges)
        {
            throw new ResourceLimitException(LimitKind.MergedRanges, _governor.Limits.MaxMergedRanges);
        }

        _checkpoints.Advance();

        if (reference is null || !TryRange(reference, out CellRange range))
        {
            // §4.7 states no rule for a @ref that names no rectangle, and FS-01 offers no warning
            // code for schema-invalid markup — so the drop is an occurrence and the occurrence is
            // the whole entry, the reading §4.6 already uses for a nameless definedName and §3 for
            // a col span outside the grid (OPEN-23 (e)). Not silent: a merged block that does not
            // render is a visible difference.
            _report.Add(
                Features.F_PARSE_MergedCells,
                FeatureStatus.Skipped,
                ReportLocation.ForSheet(_sheetName),
                NotARangeDetail);
            return;
        }

        if (Overlaps(range))
        {
            // §4.7: "A merge overlapping a previously accepted merge is dropped with W1020". The
            // message and the location both quote the file's own @ref rather than the clipped
            // range, because that is the string a reader has to find in the markup.
            _report.Warn(
                ParseWarnings.OverlappingMergedRange,
                WarningSeverity.Warn,
                [reference],
                ReportLocation.ForCell(_sheetName, reference));
            _report.Add(
                Features.F_PARSE_MergedCells,
                FeatureStatus.Approximated,
                ReportLocation.ForCell(_sheetName, reference),
                OverlapDroppedDetail);
            return;
        }

        Index(range);
        _accepted.Add(range);

        // One occurrence per accepted merge, located at the range — the shape §4.6's defined names
        // already have (WorkbookReader records a `rendered` occurrence per name that parsed). The
        // accumulator counts them and keeps the first twenty locations (FS-01 §7), so a sheet at
        // the FS-12 cap costs one entry rather than a hundred thousand.
        _report.Add(
            Features.F_PARSE_MergedCells,
            FeatureStatus.Rendered,
            ReportLocation.ForCell(_sheetName, reference));
    }

    /// <summary>
    /// §4.7's <c>@ref</c>: an A1 rectangle, clipped to the sheet's limits — silently, which is the
    /// one place FS-01 asks for a deviation with no report entry, and it asks in those words.
    /// </summary>
    private static bool TryRange(string reference, out CellRange range)
    {
        range = default;

        int separator = reference.IndexOf(':', StringComparison.Ordinal);
        if (separator < 0)
        {
            // ST_Ref admits a single cell, and a one-cell merge is the degenerate rectangle —
            // the same reading §4.6's `area` production gets for "$A$1" (DefinedNameGrammar).
            if (A1Reference.TryParseClipped(reference, out int column, out int row) != A1TokenKind.Cell)
            {
                return false;
            }

            range = new CellRange(new CellRef(row, column), new CellRef(row, column));
            return true;
        }

        // Both corners must name a cell. A row range ("1:3") or a column range ("A:C") is not an
        // ST_Ref, so it names no rectangle here even though §4.6's grammar admits both shapes for
        // a defined name; a second ':' is carried into the right-hand token, which refuses it.
        if (A1Reference.TryParseClipped(reference.AsSpan(..separator), out int fromColumn, out int fromRow)
                != A1TokenKind.Cell
            || A1Reference.TryParseClipped(reference.AsSpan((separator + 1)..), out int toColumn, out int toRow)
                != A1TokenKind.Cell)
        {
            return false;
        }

        // "B2:A1" names the same block as "A1:B2", so the corners are ordered once here rather
        // than at every consumer — the same contract DefinedNameGrammar's areas carry.
        range = new CellRange(
            new CellRef(Math.Min(fromRow, toRow), Math.Min(fromColumn, toColumn)),
            new CellRef(Math.Max(fromRow, toRow), Math.Max(fromColumn, toColumn)));
        return true;
    }

    /// <summary>
    /// Whether a candidate range intersects one already accepted.
    /// </summary>
    /// <remarks>
    /// <para>Indexed by row band, because the alternative — comparing every candidate against
    /// every accepted range — is quadratic in the merge count, and FS-12 §5 admits a hundred
    /// thousand of them. A sheet whose merges are the ordinary one-to-three rows tall therefore
    /// costs one or two bucket lookups per candidate however many it has.</para>
    /// <para>A range taller than <see cref="IndexBandRows"/> × <see cref="IndexMaxBands"/> falls
    /// out of the index at both ends: it is stored once in <see cref="_unindexed"/> instead of in
    /// every bucket it covers, and a query that tall scans <see cref="_all"/> — which holds
    /// the indexed and unindexed alike, so the answer is the same.</para>
    /// <para>A file can defeat any such index: merges a thousand rows tall, or a hundred thousand single
    /// cells side by side in six rows. Then every candidate does meet every range before it, and what keeps
    /// that short is <see cref="RangeSet"/>, which compares a whole vector of them at once: a sheet at
    /// FS-12 §5's cap is read in a second or two, whatever the shape of its merges.</para>
    /// </remarks>
    private bool Overlaps(CellRange range)
    {
        int first = range.From.Row1 / IndexBandRows;
        int last = range.To.Row1 / IndexBandRows;
        if (last - first >= IndexMaxBands)
        {
            return _all.Intersects(range);
        }

        for (int band = first; band <= last; band++)
        {
            if (_bands.TryGetValue(band, out RangeSet? bucket) && bucket.Intersects(range))
            {
                return true;
            }
        }

        return _unindexed.Intersects(range);
    }

    private void Index(CellRange range)
    {
        _all.Add(range);
        int first = range.From.Row1 / IndexBandRows;
        int last = range.To.Row1 / IndexBandRows;
        if (last - first >= IndexMaxBands)
        {
            _unindexed.Add(range);
            return;
        }

        for (int band = first; band <= last; band++)
        {
            if (!_bands.TryGetValue(band, out RangeSet? bucket))
            {
                bucket = new RangeSet();
                _bands[band] = bucket;
            }

            bucket.Add(range);
        }
    }

    /// <summary>
    /// Ranges whose four sides stand in a column each, so that one range is compared with a vector of them
    /// at a time.
    /// </summary>
    private sealed class RangeSet
    {
        private int[] _top = [];
        private int[] _bottom = [];
        private int[] _left = [];
        private int[] _right = [];
        private int _count;

        internal void Add(CellRange range)
        {
            if (_count == _top.Length)
            {
                int length = Math.Max(4, _count * 2);
                Array.Resize(ref _top, length);
                Array.Resize(ref _bottom, length);
                Array.Resize(ref _left, length);
                Array.Resize(ref _right, length);
            }

            _top[_count] = range.From.Row1;
            _bottom[_count] = range.To.Row1;
            _left[_count] = range.From.Col1;
            _right[_count] = range.To.Col1;
            _count++;
        }

        /// <summary>Whether any of the ranges shares a cell with this one.</summary>
        internal bool Intersects(CellRange range)
        {
            var top = new Vector<int>(range.From.Row1);
            var bottom = new Vector<int>(range.To.Row1);
            var left = new Vector<int>(range.From.Col1);
            var right = new Vector<int>(range.To.Col1);

            int at = 0;
            for (; at <= _count - Vector<int>.Count; at += Vector<int>.Count)
            {
                Vector<int> shared = Vector.LessThanOrEqual(new Vector<int>(_top, at), bottom)
                    & Vector.GreaterThanOrEqual(new Vector<int>(_bottom, at), top)
                    & Vector.LessThanOrEqual(new Vector<int>(_left, at), right)
                    & Vector.GreaterThanOrEqual(new Vector<int>(_right, at), left);
                if (shared != Vector<int>.Zero)
                {
                    return true;
                }
            }

            for (; at < _count; at++)
            {
                if (_top[at] <= range.To.Row1
                    && _bottom[at] >= range.From.Row1
                    && _left[at] <= range.To.Col1
                    && _right[at] >= range.From.Col1)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
