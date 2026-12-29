using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// The arms of FS-03 §8's pass whose record is owed by the drawings that <em>take</em> them, rather
/// than by the drawing that reached the cell first.
/// </summary>
/// <remarks>
/// <para>
/// <b>What the seven have in common is that the page, and not the cell, decides them.</b> Each is a
/// record whose trigger or whose status reads something one drawing was <em>handed</em>, and §8's
/// pass is handed two such things. The first is <c>wIn</c>, the inner width of this drawing's box;
/// the second is the <b>page segment</b> — <see cref="CellSite.FirstColumn"/> and
/// <see cref="CellSite.LastColumn"/>, the edges of the band the page draws the cell in, which §8.8's
/// walk is bounded by. Neither is the cell's own property, and a cell can be handed two of either.
/// </para>
/// <para>
/// <b>The box is FS-03 OPEN-43's.</b> For every shape but that one a differing <c>wIn</c> is a
/// distinction without a difference, because each page hands one cell the same width — a repeated
/// title row's cells carry their own column's §2 width, and a merged range carries its union's.
/// OPEN-43 is the exception: a range spanning a repeated title <em>column</em> seam has no rect that
/// is both its sheet-space union and the box its drawn members occupy, so one anchor cell is
/// measured against a different <c>wIn</c> on each page. That row is this module's own statement that
/// "the pass is a pure function of the cell's site" does not yield "every drawing of a cell reaches
/// the same arms" — under that rect the site is not the same one.
/// </para>
/// <para>
/// <b>The segment is §6.1's, it reaches NON-merged cells, and its two bands are not nested</b> —
/// which is why it is a second mechanism rather than the first one again.
/// <c>SheetPaginator.GridRange</c> widens an area's grid to the title band's own first column
/// because "titles are taken from the sheet even when the print area excludes them" (§6.1), and
/// <see cref="PaginationAxis.RepeatsTitles"/> is <c>first &gt; LastTitleIndex</c>. So where the title
/// columns begin before the area's first column, the strip that <em>starts</em> the area repeats no
/// titles and draws such a cell in its body band, while every later strip draws the same cell in the
/// title band — and the title band reaches further <em>left</em> (to the titles' own first column)
/// while stopping short on the right (at the last title column). Only a §4.1 area begins past the
/// titles; §4.2's begins at column <c>A</c>. <see cref="CellSpill.Extend"/> bounds its two walks with
/// those edges, so one drawing can admit a neighbour the other's walk could not enter.
/// </para>
/// <para>
/// <b>Answering these from <see cref="CellRecordLedger.FirstDrawing"/> would turn an inflated count
/// into a silence</b>, which is the one direction FS-00 §3 R2 does not tolerate. A drawing whose box
/// the content fits, or whose segment admitted no neighbour, takes no arm and has nothing to record;
/// a later drawing that reaches §8.7's floor, spills a line, is rescued by §8.1's budget or overflows
/// into a neighbour the band reaches would then find the cell already spoken for, and the page would
/// carry a deviation — or an occurrence — the report has no row for. So each of these asks the ledger
/// its own question, at the point its arm is taken.
/// </para>
/// <para>
/// <b>Every other record §8 writes rides the drawing's gate</b>, because its trigger reads the
/// cell's format and its value rather than either of those two: §8.2–§8.4's alignment, justify and
/// indent entries with their <b>W3010</b> pair, §8.6's rotation and stacked arms, §8.5's
/// <c>F-LAY-wrap</c> <em>trigger</em> ("wrapped, or more than one line" — the hard breaks are the
/// text's), and §8.11's <c>F-LAY-print-errors</c>. For the box that list is a reading of each
/// record's own trigger; for the segment it is a <em>census</em>, which is the stronger thing and is
/// why the two halves are stated apart. <see cref="CellSite.FirstColumn"/>,
/// <see cref="CellSite.LastColumn"/> and <see cref="CellSite.TrimmedColumns"/> are read in exactly
/// two places in this assembly: <see cref="CellSpill.Extend"/>, which is §8.8's two arms below, and
/// the <c>centerContinuous</c> run walk, whose width reaches no record at all — that row's
/// <c>allowedWidth</c> moves ink and nothing else, since <see cref="CellSpill.SidesOf"/> gives
/// <c>centerContinuous</c> no direction and so no occurrence to record. Anything OPEN-43's rect turns
/// out to reach that the box half missed is that row's to own.
/// </para>
/// </remarks>
internal enum CellRecordArm
{
    /// <summary>
    /// §8.1's hinting budget — <c>F-NUM-hash-fill</c> <c>approximated</c> with <b>W3022</b>, whose
    /// FS-03 row words the cadence "once per cell <em>it rescues</em>".
    /// </summary>
    HintingBudget,

    /// <summary>
    /// §8.1's slanted number — <c>F-NUM-hash-fill</c> <c>approximated</c>, <b>OPEN-59</b>'s, for a drawing
    /// whose box is narrower than the turned number.
    /// </summary>
    SlantedHash,

    /// <summary>
    /// §8.7 step 4's floor — <c>F-LAY-shrink</c> <c>approximated</c> with <b>W3011</b>, for a
    /// drawing whose box <c>ShrinkFit.Search</c> could not reach. Its complement is the
    /// <c>rendered</c> entry, which stays on the drawing's gate: a cell that fits on the drawing
    /// reaching it first is recorded there, and a narrower drawing adds the deviation beside it.
    /// </summary>
    ShrinkFloor,

    /// <summary>
    /// §8.5 step 4's forced spill (<b>OPEN-41</b>) — <c>F-LAY-wrap</c> <c>approximated</c>, for a
    /// drawing on which an FS-02 §17 skip pushed a line whose own text fits outside the box. Its
    /// complement, the <c>rendered</c> entry every wrapped cell owes, stays on the drawing's gate
    /// for <see cref="ShrinkFloor"/>'s reason.
    /// </summary>
    WrapSkipSpill,

    /// <summary>
    /// §8.5's closing paragraph — <c>F-TXT-linebreak</c> <c>approximated</c> (FS-06 §12's entry,
    /// recorded here), for a drawing whose fill took a break, or placed a lone unit and let it
    /// overflow, in text UAX&#160;#14 leaves to a dictionary.
    /// </summary>
    DictionaryBreak,

    /// <summary>
    /// §8.8's occurrence — <c>F-LAY-spill</c> <c>rendered</c>, for a drawing on which a neighbour
    /// inside the page segment admitted this cell's overflow. The segment bounds the walk, so a
    /// drawing whose band reaches no admitting neighbour takes no arm, records nothing, and must not
    /// answer for one whose band reaches one.
    /// </summary>
    SpillNeighbour,

    /// <summary>
    /// §8.8 step 2's other ending — <c>F-LAY-spill</c> <c>approximated</c>, <b>OPEN-46</b>'s, for a
    /// drawing whose walk ran out of columns at the edge of a print range §4.2 <em>trimmed</em> and
    /// lost ink to it. <b>A separate key from <see cref="SpillNeighbour"/> rather than the same
    /// one</b>, because the two are different facts about one id and <em>one</em> drawing can take
    /// both: a neighbour admits its overflow before the walk runs out of columns at that same edge.
    /// Sharing a key would let
    /// whichever write came first silence the other — through <see cref="CellRecord.Arm"/>'s
    /// answer-and-remember, which is why that one is documented as once per arm taken.
    /// </summary>
    SpillTrimEdge,
}

/// <summary>
/// The cells FS-03 §8's pass has already recorded — which it has drawn, and which of
/// <see cref="CellRecordArm"/>'s arms each has taken — by sheet then A1 reference, the key that
/// makes a second page's drawing of one cell write nothing.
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
/// <b>Seven records are owed by the drawings that take them rather than by all of them, and each is
/// asked its own question.</b> <see cref="CellRecordArm"/> is the list and carries the argument:
/// they are the records the page decides rather than the cell — five keyed on <c>wIn</c>, which
/// OPEN-43's rect can hand one anchor cell two of, and §8.8's two keyed on the page segment, which
/// §6.1's title columns can hand one ordinary cell two of. So "the first drawing" is "the first
/// occasion" for every record but those seven, and for each of those it is the first drawing that
/// <em>takes the arm</em>. A drawing is therefore admitted or dropped as one drawing <em>for the
/// arms it takes as one</em> — the <b>W3010</b> pair above is still the pair, since neither axis
/// reads the box or the segment.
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
/// <b>One keyed question rather than one named method per arm.</b> The second memory arrived with a
/// single caller and was named for it; the reading that put four arms in <see cref="CellRecordArm"/>
/// is what retired that shape, and the two §8.8 arms that followed are what a keyed mechanism costs
/// nothing to add — seven near-identical <c>FirstX</c> methods would each say what the enum says
/// once. The tie to the FS row wording a cadence is the member's own name and its documentation,
/// which is where the argument for it belongs.
/// </para>
/// <para>
/// <b>§3.2's measuring pass holds one of these and never flushes it</b>, which is
/// <see cref="RotatedRunLedger"/>'s position exactly: <see cref="AutoHeightCells"/> builds its own
/// <see cref="CellContentLayout"/> over an accumulator it discards, so the memory is one
/// conversion's measured references rather than one sheet's, and nothing it remembers is ever read
/// back. The cost is one reference per candidate cell plus one per arm that cell takes — at most
/// seven entries for a cell taking every arm, which no cell can, since §8.8's preconditions exclude
/// the wrapped and shrink-to-fit cells three of the other four need, and one for the overwhelming
/// majority, which take none — and the alternative, a second constructor parameter saying which
/// pass this is, would put a flag in the pass to save a set in the pass that throws its report away.
/// </para>
/// <para>
/// Not thread-safe, and not shared: one instance per <see cref="CellContentLayout"/>, used by the
/// single-threaded layout walk.
/// </para>
/// </remarks>
internal sealed class CellRecordLedger
{
    private readonly Dictionary<string, HashSet<string>> _drawn = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<(CellRecordArm Arm, string Cell)>> _taken =
        new(StringComparer.Ordinal);

    /// <summary>Answers whether this is the first drawing of one cell, and remembers that it was.</summary>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="cellRef">The cell, in A1 notation.</param>
    /// <returns>
    /// <see langword="true"/> the first time a sheet's cell is laid out, and
    /// <see langword="false"/> for every later page that draws the same one.
    /// </returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal bool FirstDrawing(string sheetName, string cellRef)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ArgumentNullException.ThrowIfNull(cellRef);

        if (!_drawn.TryGetValue(sheetName, out HashSet<string>? cells))
        {
            cells = new HashSet<string>(StringComparer.Ordinal);
            _drawn.Add(sheetName, cells);
        }

        return cells.Add(cellRef);
    }

    /// <summary>
    /// Answers whether this is the first drawing of one cell to take one of
    /// <see cref="CellRecordArm"/>'s arms, and remembers that it was.
    /// </summary>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="cellRef">The cell, in A1 notation.</param>
    /// <param name="arm">The arm, which is asked for separately from every other.</param>
    /// <returns>
    /// <see langword="true"/> the first time a sheet's cell takes that arm, and
    /// <see langword="false"/> for every later drawing that takes the same one.
    /// </returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// Asked where the arm is taken and not at the top of the pass, which is the whole of the
    /// difference from <see cref="FirstDrawing"/>: a drawing that does not take the arm has to leave
    /// the question unanswered for the drawing that does. The set's tuple key carries no comparer
    /// because the default one for <see cref="string"/> is ordinal — the determinism
    /// <see cref="FirstDrawing"/> states explicitly — and nothing here is ever iterated, so no order
    /// in the report depends on either memory.
    /// </remarks>
    internal bool FirstArm(string sheetName, string cellRef, CellRecordArm arm)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ArgumentNullException.ThrowIfNull(cellRef);

        if (!_taken.TryGetValue(sheetName, out HashSet<(CellRecordArm Arm, string Cell)>? arms))
        {
            arms = [];
            _taken.Add(sheetName, arms);
        }

        return arms.Add((arm, cellRef));
    }

    /// <summary>Forgets a sheet whose pages have all been drawn.</summary>
    /// <param name="sheetName">The sheet.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheetName"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Bookkeeping and not a record: every entry this gates is written at the cell, so there is
    /// nothing to flush here — only the sheet's references to drop, both memories' alike. A sheet
    /// whose pages have all been drawn cannot present one of its cells again.
    /// </remarks>
    internal void Forget(string sheetName)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        _drawn.Remove(sheetName);
        _taken.Remove(sheetName);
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
/// <b>It carries the ledger so that an arm can ask its own question where it is taken.</b> That is
/// what lets the pass's report methods stay <see langword="static"/>: the seven records
/// <see cref="CellRecordArm"/> lists take <see cref="Arm"/> from the record they were handed, and
/// nothing in the pass needs a second route to the accumulator to reach them. <see cref="Arm"/>
/// answers <em>and</em> remembers, as the ledger does, so one taken arm asks it once and both of
/// that arm's writes go through the one record it returns; asking twice would leave the second write
/// answering for a drawing that had already spoken.
/// </para>
/// <para>
/// A <see langword="struct"/> because the pass builds one per cell per page and none of them
/// outlives the call that made it. Nothing in the pass constructs a <see langword="default"/> —
/// every instance is the constructor's, which is why the writes below are null-forgiving, and
/// <see cref="Add"/> and <see cref="Warn"/> test the ledger's answer before they dereference
/// anything in any case.
/// </para>
/// </remarks>
internal readonly struct CellRecord
{
    private readonly ReportBuilder? _report;
    private readonly ReportLocation? _location;
    private readonly CellRecordLedger? _ledger;
    private readonly string? _sheetName;
    private readonly string? _cellRef;
    private readonly bool _first;

    /// <summary>
    /// Binds the writes one drawing of one cell may make, and asks the ledger whether this drawing
    /// is the cell's first.
    /// </summary>
    /// <param name="report">The accumulator the pass writes to.</param>
    /// <param name="location">The cell — every entry below is at it.</param>
    /// <param name="ledger">The pass's ledger, which this drawing's answer comes from.</param>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="cellRef">The cell, in A1 notation.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// The question is asked here, once, so that the records a drawing owes as one are admitted or
    /// dropped as one. The seven <see cref="CellRecordArm"/> arms are the exception and are not asked
    /// here — see <see cref="Arm"/>.
    /// </remarks>
    internal CellRecord(
        ReportBuilder report,
        ReportLocation location,
        CellRecordLedger ledger,
        string sheetName,
        string cellRef)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(sheetName);
        ArgumentNullException.ThrowIfNull(cellRef);

        _report = report;
        _location = location;
        _ledger = ledger;
        _sheetName = sheetName;
        _cellRef = cellRef;
        _first = ledger.FirstDrawing(sheetName, cellRef);
    }

    /// <summary>The same cell and the same writes, over one arm's answer instead of the drawing's.</summary>
    /// <param name="record">The drawing's record, which holds everything but the answer.</param>
    /// <param name="first">The arm's answer.</param>
    private CellRecord(in CellRecord record, bool first)
    {
        _report = record._report;
        _location = record._location;
        _ledger = record._ledger;
        _sheetName = record._sheetName;
        _cellRef = record._cellRef;
        _first = first;
    }

    /// <summary>
    /// This cell's share for one arm this drawing has taken — the ledger's answer for that arm
    /// rather than for the drawing.
    /// </summary>
    /// <param name="arm">The arm, which the caller has just established this drawing takes.</param>
    /// <returns>A record whose <see cref="Add"/> and <see cref="Warn"/> write on that answer.</returns>
    /// <remarks>
    /// <b>Call it once per arm taken, and use what it returns for every write that arm owes.</b> It
    /// answers and remembers in one step, as <see cref="CellRecordLedger.FirstArm"/> does, so a
    /// second call for one taken arm answers <see langword="false"/> and would silence the write it
    /// was made for — which is why <see cref="CellContentLayout"/>'s floor branch writes its entry
    /// and its <b>W3011</b> through one local rather than two calls.
    /// </remarks>
    internal CellRecord Arm(CellRecordArm arm) =>
        new(in this, _ledger!.FirstArm(_sheetName!, _cellRef!, arm));

    /// <summary>
    /// This drawing's answer, for the fronts §8's pass calls that write per-cell entries of their
    /// own — FS-06 §6's, which are recorded inside <see cref="CellContentLayout.Layout"/> and not by
    /// it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The same answer <see cref="Add"/> and <see cref="Warn"/> ride, handed on rather than asked
    /// for again.</b> <c>TextShaper</c> and <c>TextDecorator</c> write <c>F-TXT-shaping</c> with its
    /// <b>W5004</b>, <c>F-TXT-rtl</c> with its <b>W5005</b>, <c>F-TXT-cjk</c>, <c>F-TXT-vertalign</c>,
    /// <c>F-TXT-vertical</c>, <c>F-TXT-underline</c> and <c>F-TXT-strike</c> at the location this
    /// pass hands them, once per call — and this pass calls them once per <em>drawing</em>. FS-06 §6's
    /// opening paragraph is the cadence for those ids, worded there because FS-06 owns them (FS-00
    /// §15 rule 1), and <c>CellOccasion</c> is the parameter it is answered through. The route is
    /// this property because the ledger has already been asked: a second question at the front's call
    /// site would be a second memory to keep in step with this one.
    /// </para>
    /// <para>
    /// <b>The drawing's answer and not an arm's.</b> None of those ids is a
    /// <see cref="CellRecordArm"/>: each is triggered by the cell's characters and its font — what
    /// FS-06 §6's input <em>is</em> — rather than by the box or the page segment this drawing was
    /// handed. Where FS-03 hands one cell two different displays or two different content spans
    /// across <b>OPEN-43</b>'s rect the first drawing's entries are the ones recorded, which FS-06
    /// <b>OPEN-22</b> states and owns.
    /// </para>
    /// </remarks>
    internal CellOccasion Occasion => _first ? CellOccasion.First : CellOccasion.Repeat;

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
