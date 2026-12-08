using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// The cells FS-03 §8's pass has already recorded — which it has drawn, and which §8.1's hinting
/// budget has rescued — by sheet then A1 reference, the key that makes a second page's drawing of
/// one cell write nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>The cadence is the whole reason this type exists</b>, and the reason is
/// <see cref="RotatedRunLedger"/>'s stated for the rest of §8's records rather than for one of them.
/// The cell pass runs per cell <em>and per page</em>: §6.1's repeated title band lays one sheet row
/// out again on every page that repeats it, and §8.9's merged range is drawn by every page its union
/// reaches. An entry written where the ops are emitted therefore counts a cell once per page that
/// drew it, which makes the number a property of the paper rather than of the workbook — the same
/// sheet at another <c>@paperSize</c>, <c>@scale</c> or print area publishing different counts for
/// identical ink. FS-00 §3 R2 puts the record "at the moment of decision", and the decision is the
/// cell's: a page drawing that cell again re-executes one decision rather than taking a second one.
/// §8.6's <b>W3017</b> paragraph and §8.9's <b>W3013</b> sentence — "a cardinality cannot depend on
/// how many pages then draw the range" — are that same reading, written down for the two records
/// whose cadence was noticed first.
/// </para>
/// <para>
/// <b>What is remembered is the drawing, not the entry.</b> Every record one drawing would write is
/// admitted or dropped together, which is the difference between this and a set of
/// <c>(id, status, location)</c> triples: a cell whose horizontal <em>and</em> vertical alignment
/// both take their M4 fallback owes <b>W3010</b> twice on its first drawing — §8.2 and §8.3 each own
/// their axis, and <see cref="CellContentLayout"/> writes one row per axis — and owes neither on its
/// second. A ledger keyed on the entry would collapse that legitimate pair into one and call it a
/// fix.
/// </para>
/// <para>
/// <b>One record is owed by the drawings that take it rather than by all of them, and it is asked
/// its own question.</b> The pass is a pure function of its <see cref="CellSite"/>, so every drawing
/// of a cell reaches the same arms, and "the first drawing" is "the first occasion" for every record
/// above. §8.1's hinting budget is the exception, and FS-03 <b>OPEN-43</b> owns it: a merged range
/// spanning a repeated title <em>column</em> seam has no rect that is both its sheet-space union and
/// the box its drawn members occupy, so one anchor cell is measured against a different <c>wIn</c>
/// on each page — and a drawing whose box the number fits takes no arm at all while a later,
/// narrower one is rescued. FS-03's <b>W3022</b> row words that cadence "once per cell <em>it
/// rescues</em>", so <see cref="FirstRescue"/> is a second set over the same key: answering that arm
/// from <see cref="FirstDrawing"/> would drop the rescue of a cell whose first drawing had nothing
/// to report, which is the silence §8.1's budget exists to remove. Same key, same lifetime, one
/// <see cref="Forget"/>.
/// </para>
/// <para>
/// <b>Keyed by sheet, dropped by sheet.</b> <see cref="PageContent"/> is per conversion, so this
/// cannot be a field a constructor resets; the engine flushes each sheet after its last page
/// (<see cref="CellContentLayout.ReportSheet"/>) and the sheet's bucket goes as it does. The sheet
/// has to be in the key rather than left implicit in a "current sheet" reset: one A1 reference names
/// a cell on every sheet of the workbook, so a set of bare references would read the second sheet's
/// <c>A1</c> as a cell already recorded.
/// </para>
/// <para>
/// <b>§3.2's measuring pass holds one of these and never flushes it</b>, which is
/// <see cref="RotatedRunLedger"/>'s position exactly: <see cref="AutoHeightCells"/> builds its own
/// <see cref="CellContentLayout"/> over an accumulator it discards, so the memory is one
/// conversion's measured references rather than one sheet's, and nothing it remembers is ever read
/// back. The cost is a reference per candidate cell and the alternative — a second constructor
/// parameter saying which pass this is — would put a flag in the pass to save a set in the pass that
/// throws its report away.
/// </para>
/// <para>
/// Not thread-safe, and not shared: one instance per <see cref="CellContentLayout"/>, used by the
/// single-threaded layout walk.
/// </para>
/// </remarks>
internal sealed class CellRecordLedger
{
    private readonly Dictionary<string, HashSet<string>> _drawn = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _rescued = new(StringComparer.Ordinal);

    /// <summary>Answers whether this is the first drawing of one cell, and remembers that it was.</summary>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="cellRef">The cell, in A1 notation.</param>
    /// <returns>
    /// <see langword="true"/> the first time a sheet's cell is laid out, and
    /// <see langword="false"/> for every later page that draws the same one.
    /// </returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal bool FirstDrawing(string sheetName, string cellRef) => First(_drawn, sheetName, cellRef);

    /// <summary>
    /// Answers whether this is the first drawing of one cell that §8.1's hinting budget rescued, and
    /// remembers that it was.
    /// </summary>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="cellRef">The cell, in A1 notation.</param>
    /// <returns>
    /// <see langword="true"/> the first time a sheet's cell takes that arm, and
    /// <see langword="false"/> for every later drawing that takes it again.
    /// </returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// Asked only from <see cref="CellContentLayout.ReportHintingBudget"/>, and separate from
    /// <see cref="FirstDrawing"/> for the reason this type's remarks give under "one record is owed
    /// by the drawings that take it": W3022's cadence is "once per cell it rescues", and the drawing
    /// that rescues need not be the one that drew the cell first.
    /// </remarks>
    internal bool FirstRescue(string sheetName, string cellRef) => First(_rescued, sheetName, cellRef);

    /// <summary>Forgets a sheet whose pages have all been drawn.</summary>
    /// <param name="sheetName">The sheet.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheetName"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Bookkeeping and not a record: every entry this gates is written at the cell, so there is
    /// nothing to flush here — only the sheet's references to drop, both questions' alike. A sheet
    /// whose pages have all been drawn cannot present one of its cells again.
    /// </remarks>
    internal void Forget(string sheetName)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        _drawn.Remove(sheetName);
        _rescued.Remove(sheetName);
    }

    /// <summary>Adds one cell to one of the two per-sheet memories, and says whether it was new.</summary>
    /// <param name="memory">The question being asked.</param>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="cellRef">The cell, in A1 notation.</param>
    /// <returns><see langword="true"/> if this cell was not already in that sheet's bucket.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    private static bool First(
        Dictionary<string, HashSet<string>> memory,
        string sheetName,
        string cellRef)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ArgumentNullException.ThrowIfNull(cellRef);

        if (!memory.TryGetValue(sheetName, out HashSet<string>? cells))
        {
            cells = new HashSet<string>(StringComparer.Ordinal);
            memory.Add(sheetName, cells);
        }

        return cells.Add(cellRef);
    }
}

/// <summary>
/// One cell's share of the report for one drawing of it — <see cref="ReportBuilder"/>'s two writes,
/// carrying the cell's location and the <see cref="CellRecordLedger"/>'s answer about this drawing.
/// </summary>
/// <remarks>
/// <para>
/// <b>It exists so that the cadence is one decision rather than one per call site.</b> FS-03 §8's
/// pass writes some twenty per-cell entries across five methods, and the property that makes them
/// right — once per cell, however many pages draw it — is a property of all of them. Expressed as a
/// test at each site it is a rule a later record joins by remembering to; expressed as the only
/// writer the pass holds, it is a rule a later record cannot help but obey. So
/// <see cref="CellContentLayout"/> reaches <see cref="ReportBuilder"/> directly for exactly the
/// records whose cadence is <em>not</em> the cell — §16's <b>W3017</b>, which
/// <see cref="RotatedRunLedger"/> words over the sheet — and through this for every other.
/// </para>
/// <para>
/// A <see langword="struct"/> because the pass builds one per cell per page and none of them
/// outlives the call that made it. <see langword="default"/> is the drawing that writes nothing,
/// which is why nothing here dereferences the builder before asking the ledger's answer.
/// </para>
/// </remarks>
internal readonly struct CellRecord
{
    private readonly ReportBuilder? _report;
    private readonly ReportLocation? _location;
    private readonly bool _first;

    /// <summary>Binds the writes one drawing of one cell may make.</summary>
    /// <param name="report">The accumulator the pass writes to.</param>
    /// <param name="location">The cell — every entry below is at it.</param>
    /// <param name="first">
    /// The <see cref="CellRecordLedger"/>'s answer for this cell: whether the records below are owed
    /// at all, or were already written by an earlier drawing of it.
    /// <see cref="CellRecordLedger.FirstDrawing"/> answers it for the records a drawing owes as one,
    /// and <see cref="CellRecordLedger.FirstRescue"/> for §8.1's, which is owed by the drawings that
    /// take its arm.
    /// </param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal CellRecord(ReportBuilder report, ReportLocation location, bool first)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(location);

        _report = report;
        _location = location;
        _first = first;
    }

    /// <summary>Records one occurrence of a feature at this cell, on its first drawing only.</summary>
    /// <param name="featureId">A generated <see cref="Features"/> constant.</param>
    /// <param name="status">What the engine did with it.</param>
    /// <param name="detail">
    /// The documented deviation, for <see cref="FeatureStatus.Approximated"/> and
    /// <see cref="FeatureStatus.Unsupported"/> — one wording per id, as FS-09 §6 requires.
    /// </param>
    internal void Add([FeatureId] string featureId, FeatureStatus status, string? detail = null)
    {
        if (_first)
        {
            _report!.Add(featureId, status, _location!, detail);
        }
    }

    /// <summary>Records a warning at this cell, on its first drawing only.</summary>
    /// <param name="code">A warning code from FS-03's own table.</param>
    /// <param name="severity">The severity that table's row assigns it.</param>
    /// <param name="messageArgs">Template arguments in template order.</param>
    internal void Warn(string code, WarningSeverity severity, IReadOnlyList<object?> messageArgs)
    {
        if (_first)
        {
            _report!.Warn(code, severity, messageArgs, _location);
        }
    }
}
