using System.Text;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// One cell as the content pass sees it: the cell and its row, the format FS-01 §6.2 resolved for
/// it, its rect's size in sheet space, and what of the sheet and the page the §8 rules read.
/// </summary>
/// <param name="Sheet">The sheet, for its name, its column spans and its merged ranges' owner.</param>
/// <param name="Row">The cell's row.</param>
/// <param name="Cell">The cell.</param>
/// <param name="Format">The cell's effective format (FS-01 §6.2).</param>
/// <param name="WidthPt">The cell rect's width in sheet space — its column's §2 width.</param>
/// <param name="HeightPt">The cell rect's height in sheet space — its row's §3 height.</param>
/// <param name="FirstColumn">
/// The first column of the page segment that is drawn — the title band or the body strip.
/// </param>
/// <param name="LastColumn">
/// The last column of that segment.
/// </param>
/// <param name="Grid">The area's grid, for the widths of the columns a run or a spill spans.</param>
/// <param name="Merges">The sheet's merged ranges.</param>
/// <param name="Errors">The sheet's resolved <c>pageSetup/@errors</c> (§5.5).</param>
/// <param name="Merge">
/// The merged range this cell anchors (§8.9), or <see langword="null"/> for an ordinary cell. When
/// it is set, <see cref="WidthPt"/> and <see cref="HeightPt"/> are the union rect's rather than the
/// anchor cell's own, and <see cref="FirstColumn"/>/<see cref="LastColumn"/> are the range's.
/// </param>
/// <param name="PaintLimit">
/// What of the sheet this page shows, in cell-local coordinates: a merged range (§8.9) and a text that runs over the
/// edge of a page (§8.8) are drawn on every page they reach, each time cut to it. <see langword="null"/> for a range the
/// page draws whole.
/// </param>
/// <param name="TrimmedColumns">
/// The print range's own first and last column when §4.2 <em>trimmed</em> that range out of the
/// sheet's significant cells; <see langword="null"/> when §4.1's explicit print area gave the
/// rectangle instead. It is the one thing that tells a §8.8 walk which ran out of columns whether it
/// stopped where the file did or at the end of the automatic range (FS-03 §4.2), and
/// <see cref="CellSpill"/>'s remarks carry the reasoning.
/// </param>
/// <param name="DisplayFill">
/// §3.2's fill, in display pixels, for a cell that is measured to fit its row; <see langword="null"/> for one that
/// is drawn, whose text is divided in the width it has on the page.
/// </param>
/// <param name="Scale">The page's scale (§5.3): a number has to fit its column at the size it is printed in (§8.1).</param>
/// <param name="Look">
/// What conditional formatting changes about the cell's text, or <see langword="null"/> for a cell no
/// rule claims anything of.
/// </param>
/// <param name="Leans">Whether the borders of the cell lean with its text (<see cref="LeaningCells"/>), which stands otherwise then (§8.6).</param>
/// <param name="Later">
/// For a text that is repeated or centred across columns, on a page behind the one its cell stands on: what this page shows of it
/// (§8.2). <see langword="null"/> on the page of the cell.
/// </param>
/// <param name="AsksForRoom">
/// Whether only <see cref="CellContent.FitsItsRow"/> is asked of a turned cell, for a row that fits itself (§3.2).
/// </param>
internal sealed record CellSite(
    Sheet Sheet,
    Row Row,
    Cell Cell,
    CellFormat Format,
    double WidthPt,
    double HeightPt,
    int FirstColumn,
    int LastColumn,
    SheetGrid Grid,
    MergeIndex Merges,
    ErrorDisplay Errors,
    CellRange? Merge = null,
    IrRect? PaintLimit = null,
    PageBand? TrimmedColumns = null,
    LineFill? DisplayFill = null,
    double Scale = 1.0,
    CfTextLook? Look = null,
    bool Leans = false,
    LaterPart? Later = null,
    bool AsksForRoom = false);

/// <summary>What a later page shows of a text that is repeated or centred across columns (§8.2).</summary>
/// <param name="LastColumn">The last column of its run.</param>
/// <param name="WidthPt">How wide the run is, from the cell on.</param>
/// <param name="FromPt">Where the first column with a value begins, cell-local: the copies go on with the first one that has no room before it.</param>
/// <param name="ShownFromPt">Where the shown column before that one begins: to the left of it nothing of these copies is shown.</param>
internal sealed record LaterPart(int LastColumn, double WidthPt, double FromPt, double ShownFromPt);

/// <summary>What a cell's conditional formatting does to its text (FS-04 §6 step 3, §5.9, §5.10).</summary>
/// <param name="Format">The cell's format after the claimed facets were put over its own.</param>
/// <param name="ClaimsColor">Whether a rule gave the text its colour.</param>
/// <param name="ClaimsCode">Whether a rule gave the number its format.</param>
/// <param name="Hidden">Whether a bar or an icon that shows no value is the cell's.</param>
/// <param name="IconSidePt">The side of the icon beside the text; zero for a cell with none.</param>
internal sealed record CfTextLook(
    CfCellFormat Format,
    bool ClaimsColor,
    bool ClaimsCode,
    bool Hidden,
    double IconSidePt)
{
    /// <summary>A cell font with the claimed facets over it.</summary>
    /// <param name="font">The cell's own font.</param>
    /// <returns>The font.</returns>
    /// <remarks>
    /// Family and size stay: §6 has no facet for either. The parts of a text that have a font of their
    /// own do not follow what comes out of here: <see cref="Over(RichText, CellFont)"/> is for them.
    /// </remarks>
    internal CellFont Over(CellFont font) => font with
    {
        Key = font.Key with { Bold = Format.Bold, Italic = Format.Italic },
        Color = Format.FontColor,
        Underline = Format.Underline,
        Strike = Format.Strike,
    };

    /// <summary>A text with the claimed facets over the parts that have a font of their own.</summary>
    /// <param name="text">The text.</param>
    /// <param name="own">The cell's own font, before the rules.</param>
    /// <returns>The text.</returns>
    /// <remarks>
    /// §6 step 3, setting by setting: where a part has the cell's own, the rule's takes its place, and
    /// where it has another, that stays. A red word stays red under a rule that colours the cell, and
    /// is bold when the rule says bold. A part without properties needs nothing here, because it is
    /// drawn in the cell's font.
    /// </remarks>
    internal RichText Over(RichText text, CellFont own) => new(
    [
        .. text.Runs.Select(run => run.Props is RunProperties part ? run with { Props = Over(part, own) } : run),
    ]);

    private RunProperties Over(RunProperties part, CellFont own) => part with
    {
        Bold = part.Bold == own.Key.Bold ? Format.Bold : part.Bold,
        Italic = part.Italic == own.Key.Italic ? Format.Italic : part.Italic,
        Underline = part.Underline == own.Underline ? Format.Underline : part.Underline,
        Strike = part.Strike == own.Strike ? Format.Strike : part.Strike,

        // A font that states no colour is black (FS-01 §6.7 rule 1), the cell's and the rule's alike.
        Color = part.Color == (own.Color ?? Rgba.Black) ? Format.FontColor ?? Rgba.Black : part.Color,
    };
}

/// <summary>
/// What one cell puts in FS-03 §12's layer 6, in cell-local sheet space: its text ops, and the clip
/// rect §8.10 wraps them in when the content does not provably fit.
/// </summary>
/// <remarks>
/// Cell-local: <c>x</c> and <c>y</c> are measured from the cell rect's top-left corner at scale 1,
/// so <see cref="PageContent"/> places every cell of a page with one translation and one scale.
/// A <c>centerContinuous</c> run's ops and clip extend past the anchor's own width, to the right,
/// which cell-local coordinates express without a second origin.
/// </remarks>
/// <param name="Ops">
/// The ops, in paint order — §8.5's <c>text</c> ops with FS-06 §8's decoration <c>fillRect</c>s
/// interleaved after the run each crosses.
/// </param>
/// <param name="Clip">§8.10's allowed rect when the wrapper is owed, or <see langword="null"/> when the content provably fits.</param>
/// <param name="LineCount">
/// How many lines §8.5 divided the cell's text into — always at least one for a cell that draws.
/// Of a stacked cell it is the number of letters in its highest column.
/// </param>
/// <param name="Reach">
/// What a text covers of its row that runs over the cells beside it; <see langword="null"/> for one that does not. The
/// page has not cut it.
/// </param>
/// <param name="AcrossTo">The last column of the cells a text is centred across, when they are more than its own.</param>
internal sealed record CellContent(
    IReadOnlyList<IrOp> Ops,
    IrRect? Clip,
    int LineCount,
    CellReach? Reach = null,
    int? AcrossTo = null)
{
    /// <summary>What the outlines of a turned text cover, in the coordinates of its cell; <see langword="null"/> for any other.</summary>
    internal IrRect? Ink { get; init; }

    /// <summary>What each line is written in, for a cell that is measured to fit its row; empty for one that is drawn.</summary>
    internal IReadOnlyList<CellLine> Lines { get; init; } = [];

    /// <summary>Where a display begins that its format fills the cell with; <see langword="null"/> for every other one.</summary>
    internal double? FilledFromPt { get; init; }

    /// <summary>Whether §8.7 made the text smaller than its font, so that it fits the cell.</summary>
    internal bool Shrunk { get; init; }

    /// <summary>
    /// For a turned cell that is measured to fit its row: whether what it holds has room in the height of the row, a number
    /// without becoming shorter or hashes and a text without being divided.
    /// </summary>
    internal bool FitsItsRow { get; init; }
}

/// <summary>From where to where a text covers its row, in the coordinates of its cell.</summary>
/// <param name="FromPt">Where it begins; below zero for a text that runs to the left.</param>
/// <param name="ToPt">Where it ends.</param>
internal readonly record struct CellReach(double FromPt, double ToPt);

/// <summary>One line of a cell's text, by the runs that make it as high as it is (§8.3).</summary>
/// <param name="Runs">What is drawn on it; empty for an empty line.</param>
/// <param name="Feed">The run whose line feed ends it, or <see langword="null"/>.</param>
internal readonly record struct CellLine(IReadOnlyList<StyledRun> Runs, StyledRun? Feed);

/// <summary>
/// FS-03 §8.1–§8.7 and §8.10 for one cell: classify the display, measure the inner box, divide it
/// into lines, shrink it where §8.7 asks, align, and emit <c>text</c> ops with their baselines
/// (FS-00 §6) — or, for an angled cell, the <c>fillPath</c> ops §8.6 step 5 turns those runs into —
/// the content emission of the layout stage.
/// </summary>
/// <remarks>
/// <para>
/// <b>The pass, in the order §8 states it.</b> FS-02 renders the value (<see cref="CellDisplayFormatter"/>,
/// with §5.5's <c>@errors</c> applied to an error cell); §8.1 gives the inner box; §8.4 gives the
/// indent where the alignment admits one; FS-02 §17's two width rules run against the inner width —
/// the <c>*</c> fill expands and a too-narrow numeric display becomes <c>#</c> repeats, both through
/// <see cref="SegmentFillResolver"/> and never re-derived here; §8.5 divides the display into lines
/// (<see cref="CellLines"/>); §8.7 searches for the size a shrink-to-fit cell's widest line fits at
/// (<see cref="ShrinkFit"/>); §8.2 places each line horizontally, §8.3 the block vertically with the
/// first baseline at block top plus ascent; §8.10 decides whether the ops need the clip wrapper.
/// FS-06 shapes the text (<see cref="TextShaper.ShapeCell"/>, once per cell over every line's runs
/// at once, so §6.7's per-cell entries are recorded once however many lines there are) and this type
/// consumes the shaped runs with their widths, as FS-06 §6's closing paragraph asks.
/// </para>
/// <para>
/// <b>Turned and stacked text is the other half of this class</b> (§8.6, <c>CellContentTurned.cs</c>). A turned text is
/// divided by the height of its row where it wraps, placed by <see cref="TurnedFrame"/>, and each of its runs is
/// flattened to a <c>fillPath</c> of its glyph outlines (<see cref="RotatedRuns"/>), because the IR carries no turned
/// text (FS-08 §3.2). The sheet then owes <b>W3017</b> once with the count of the runs that were outlined
/// (<see cref="RotatedRunLedger"/>). A stacked text is FS-06 §9's: this section only says in which column each letter
/// stands.
/// </para>
/// <para>
/// <b>FS-06 §8's underline and strikethrough</b> — <see cref="Paint"/> hands the shaped segments and what each of their
/// runs asked for (<see cref="CellFonts.Decoration"/>) to <c>TextDecorator</c>, which returns the run's <c>text</c> ops
/// followed by its rules. What this pass computes is the two inputs FS-06 §8 says are FS-03's: the run positions, and where
/// the accounting underline of the cell lies (<see cref="RuleOf"/>). The entries for <c>F-TXT-vertical</c>, <c>F-TXT-underline</c> and
/// <c>F-TXT-strike</c> are written there, once per cell.
/// </para>
/// <para>
/// <b>§8.8 and §8.9 reach this pass through the allowed rect and through the site's size, and
/// through nothing else.</b> Spill widens §8.10's allowed rect and moves no text: §8.2 has already
/// placed each line against the cell's own inner box, and step 3's rect is "the union of the own
/// inner box and the admitted neighbours' full widths" — so step 1's "half the overhang each side"
/// for a centred cell is what centring already did, and the side whose neighbours ran out is the
/// side step 4 clips. The preconditions, the direction table and the admission walk are
/// <see cref="CellSpill"/>'s; what is decided here is the seventh precondition, "text wider than
/// <c>wIn</c>", which needs the shaped block. A merged range arrives as a <see cref="CellSite"/>
/// whose width and height are the <em>union's</em> (<see cref="MergeLayout"/>), which is how "content,
/// alignment, wrap, rotation come from the top-left anchor cell only" and "wrapping width = union
/// inner width" reach every rule above without either being restated: §8.1 takes its inner box from
/// the union, §8.5 fills to that width, §8.3 centres in that height. The union rect itself, the
/// per-page slice clip, <b>W3013</b> and the fill geometry layer 3 will paint are
/// <see cref="MergeLayout"/>'s, and the perimeter borders are <see cref="BorderLayer"/>'s.
/// </para>
/// <para>
/// <b>§8.5 is whole, and one thing about that is worth stating.</b> Step 2's greedy fill ends a line
/// behind a blank or a hyphen, as Excel does (<see cref="CellLines"/>). The one line it cannot narrow, a
/// single character wider than the box, is placed alone and clipped by §8.10, so the cell is
/// <c>Rendered</c> and no deviation is recorded for it. A display of several pieces (FS-02 §1, §17) is one text by
/// then, with a blank in the place of a skip, so a line may end there too (measured).
/// </para>
/// <para>
/// <b>§8.5's closing paragraph puts one more entry here, and it belongs to another module.</b> FS-06
/// §12 owns the dictionary-script deviation — UAX #14 leaves Thai, Lao, Khmer, Burmese and their
/// neighbours to a dictionary this engine does not have, so a run of one offers no interior break
/// opportunity — and puts the entry at the point of use, because a report entry needs a location and
/// that front is handed a bare string. Step 2 is that point: a cell that <em>needed</em> a soft break
/// and whose text carries an <c>SA</c>-derived character records <c>F-TXT-linebreak</c>
/// <c>approximated</c> with a detail naming the script. See <see cref="ReportLineBreak"/>, and note
/// that "needed" is not "took" — the arm where no break was available is the deviation itself.
/// </para>
/// <para>
/// <b>Rich text.</b> FS-02 §12 rule 3: the engine renders the concatenated characters, and layout
/// re-applies the runs when the display is exactly that text — so a display that is one
/// <see cref="OutText"/> equal to the runs' concatenation is shaped run by run with each run's own
/// font, size, colour and <c>vertAlign</c> over the cell font's (<see cref="CellFonts.Run"/>), and
/// any other display — literals around the <c>@</c>, a skip, a fill — demotes to the cell font.
/// §8.3's block height and baseline are the cell font's line height and ascent, which is the one
/// reading of "lineHeightPt" the section's text supports; a run at another size shares the line's
/// baseline (FS-06 §7 moves only a <c>vertAlign</c> run), and what a mixed-size line measures is
/// recorded as FS-03 <b>OPEN-38</b> rather than answered here.
/// </para>
/// <para>
/// <b>Reporting, per cell, at the decision.</b> <c>F-LAY-halign</c> for the four M1 edge rows,
/// <c>F-LAY-halign-fill</c> and <c>F-LAY-halign-cc</c> for theirs, <c>F-LAY-valign</c> for a placed
/// block, <c>F-LAY-indent</c> where an indent moved the block, <c>F-LAY-print-errors</c> for an error
/// cell laid out under a stated non-default <c>@errors</c>, <c>F-LAY-wrap</c> for a cell §8.5
/// divided or was asked to wrap, <c>F-LAY-halign-justify</c> for one that is justified or distributed on either axis,
/// <c>F-LAY-shrink</c> for a cell §8.7 sized, <c>F-LAY-spill</c> for a cell whose text §8.8 let run into a neighbour,
/// <c>F-LAY-rotation</c> <c>rendered</c> for a turned cell, and this deviation: <c>F-LAY-shrink</c>
/// <c>approximated</c> with <b>W3011</b>
/// for §8.7 step 4's floor — plus <c>F-TXT-linebreak</c> <c>approximated</c>, which is FS-06 §12's
/// entry recorded from §8.5's own step 2 and carries no warning code. FS-09 §6 aggregates the
/// occurrences with locations, so the cadence is the cell;
/// FS-02's diagnostics are the formatter's and FS-06's are the shaper's and the resolver's.
/// <b>The one record here whose cadence is not the cell is W3017</b>, which FS-03 §16 words over the
/// sheet: it is accumulated per cell and written after the sheet's last page
/// (<see cref="RotatedRunLedger"/>, <see cref="ReportSheet"/>).
/// </para>
/// <para>
/// <b>"Per cell" is a claim this pass has to keep, because it does not run per cell.</b> It runs per
/// cell <em>and per page</em> — §6.1's repeated title band lays one sheet row out again on every page
/// that repeats it, and §8.9's merged range is drawn by every page its union reaches — so an entry
/// written where the ops are emitted would count a cell once per page that drew it, and every number
/// above would be a fact about the paper rather than about the workbook. So every one of those
/// entries is written through a <see cref="CellRecord"/> and none of them through
/// <see cref="ReportBuilder"/>: the ledger behind it (<see cref="CellRecordLedger"/>) is asked once,
/// at the top of <see cref="Layout"/>, and one drawing's records are admitted or dropped together.
/// That is §8's own opening paragraph and FS-00 §3 R2's "at the moment of decision" — a second page
/// re-executes the decision rather than taking a new one — applied to the class rather than to the
/// two records whose cadence was noticed first. <b>Four records are asked a question of their own</b>
/// — the ones whose trigger or status reads what the page handed the drawing rather than what the
/// cell states. Two read this drawing's box, which OPEN-43's rect can make differ between two
/// drawings of one anchor cell: §8.7's floor and §8.5's dictionary break. Two read the page
/// <em>segment</em>, which §6.1's repeated title columns can make
/// differ between two drawings of one ordinary cell: §8.8's overflow into a neighbour and its
/// loss at a trimmed edge. <see cref="CellRecordArm"/> lists them and carries the argument; each
/// asks <see cref="CellRecordLedger.FirstArm"/> where its arm is taken, over the same key, the same
/// lifetime and the same writer.
/// </para>
/// <para>
/// Pure (FS-03 §1, FS-00 §3 R4): a function of the cell, its format, its rect and the conversion's
/// inputs, with every ambient read excluded and every list built in text order.
/// </para>
/// </remarks>
internal sealed partial class CellContentLayout
{
    /// <summary>The detail of the entry a cell with a tab in its text has.</summary>
    internal const string TabDetail =
        "Excel prints the sign of a missing character where a cell's text holds a tab, over the letter that follows. "
        + "The page has the text without it, at the same place.";

    /// <summary>The detail of the entry a text has whose accounting underline is not as in Excel yet (measured).</summary>
    internal const string AccountingUnderlineDetail =
        "Excel prints raised or lowered text that has an accounting underline about a fifth larger than here, "
        + "and a row that is fitted to it can be up to 3 pt higher or lower. Under a heading that is longer than the columns it "
        + "is centred across such a line begins further left in Excel, as the heading does. Excel can draw two lines more that are "
        + "left out here: one at the foot of a cell with a double underline whose lines are spread over its height, and one on "
        + "the next page under a text that is repeated across the edge of a page.";

    /// <summary>
    /// The detail every <c>F-LAY-shrink</c> <c>approximated</c> occurrence carries — §8.7 step 4's
    /// floor, beside the <b>W3011</b> that names the cell.
    /// </summary>
    /// <remarks>
    /// It names the floor and nothing else, because after OPEN-4's rig run of 2026-11-28 the floor
    /// is the whole of that row: step 3's quantum was measured (1 % of the cell's own size) and the
    /// 0.25 pt this sentence used to call provisional is refuted. This string is shipped — it is the
    /// text a reader of the compat report is given for the one deviation §8.7 owns — so it states
    /// what is still open and does not inherit the row's old scope.
    /// </remarks>
    internal const string ShrinkFloorApproximatedDetail =
        "Shrink to fit reached its smallest size and the text is still wider than the cell, so it is drawn at "
        + "that size and clipped. The smallest size that Excel uses is not measured yet.";

    /// <summary>The detail every <c>F-LAY-spill</c> <c>approximated</c> occurrence carries.</summary>
    /// <remarks>
    /// No warning code beside it: FS-03's §16 table has no row for it and FS-00 §15 rule 2 bans inventing one.
    /// </remarks>
    internal const string SpillApproximatedDetail =
        "This text runs over the last printed column. It is drawn wider than Excel counts it, as with another font, and is "
        + "cut at the end of the print range.";

    /// <summary>The detail an <c>F-NUM-fill-skip</c> <c>approximated</c> occurrence carries.</summary>
    internal const string IndentedFillDetail =
        "This text is indented and too long for its cell, and its number format has a fill ('*') with something behind it. "
        + "Excel prints what stands behind the fill at the end of the cells the text runs over; this release prints it "
        + "right behind the text.";

    /// <summary>The detail every <c>F-LAY-indent</c> <c>approximated</c> occurrence carries.</summary>
    internal const string LeftIndentDetail =
        "This cell states an indent and an alignment that is no edge of the cell, such as centred. Excel moves its value by "
        + "the indent, or breaks its lines earlier for it; this release prints it as without the indent.";

    /// <summary>The detail a <c>F-NUM-fill-skip</c> <c>approximated</c> occurrence of a stacked cell carries.</summary>
    internal const string StackedFillDetail =
        "This value is stacked, and its number format repeats a character to fill the cell. Excel repeats it as often as the "
        + "height of its row has places for it, or once more or less; this release goes by the height alone.";

    /// <summary>
    /// The dictionary scripts Excel ends a line of between two words, by their UCD <c>Script</c> values (measured, FS-06
    /// OPEN-16).
    /// </summary>
    private static readonly string[] DividedInExcel = ["Thai", "Lao", "Khmer"];

    /// <summary>
    /// The ones Excel cuts where the line is full, as this engine does (measured, the same row): a cell of them is drawn
    /// as Excel draws it and owes nothing.
    /// </summary>
    private static readonly string[] CutInExcel = ["Myanmar", "Tai_Le", "New_Tai_Lue"];

    /// <summary>
    /// The <c>detail</c> an <c>F-TXT-linebreak</c> <c>approximated</c> occurrence carries, naming
    /// the scripts of <see cref="LineBreaker.DictionaryScripts"/> that owe one.
    /// </summary>
    /// <param name="scripts">The UCD <c>Script</c> values found in the cell's text, in first-appearance order.</param>
    /// <returns>
    /// The detail, which says of each script what Excel does with it; <see langword="null"/> when none of them is
    /// divided otherwise than in Excel, which is what makes a cell owe nothing.
    /// </returns>
    /// <remarks>
    /// <b>Every script it found and not the first</b>, because a cell holding Thai and Khmer is
    /// ordinary in a glossary and a <c>detail</c> naming one of them would be true and incomplete.
    /// FS-09 §6 keeps the first non-null detail per aggregate, so what a report shows is the first
    /// such cell's scripts and the occurrence list is what says which cells there were.
    /// </remarks>
    internal static string? DictionaryScriptDetail(IReadOnlyList<string> scripts)
    {
        string[] owed = [.. scripts.Except(CutInExcel, StringComparer.Ordinal)];
        if (owed.Length == 0)
        {
            return null;
        }

        string divided = string.Join(", ", owed.Intersect(DividedInExcel, StringComparer.Ordinal));
        string unmeasured = string.Join(", ", owed.Except(DividedInExcel, StringComparer.Ordinal));
        return $"UAX #14 leaves line breaking for {string.Join(", ", owed)} to a dictionary, and this engine "
            + "has none; it does not ask the computer for one, because two computers have to break a cell in "
            + "the same place. So a line of this cell ends behind a space or a hyphen, and "
            + "inside a run that is longer than the line where the line is full."
            + (divided.Length > 0 ? $" Excel ends a line of {divided} between two words." : string.Empty)
            + (unmeasured.Length > 0 ? $" Where Excel ends a line of {unmeasured} is not measured." : string.Empty);
    }

    /// <summary>How far inside its cell Excel cuts upright text off, in points of the page: four printer pixels.</summary>
    internal const double ClipInsetPt = ClipPx * PrintedGrid.PrinterPixelPt;

    /// <summary>The same, in printer pixels.</summary>
    private const int ClipPx = 4;

    /// <summary>How far text may reach over that edge before it is cut, in printer pixels.</summary>
    private const int FitsPx = 2;

    /// <summary>
    /// How much a line may lack at the foot of its row before it is cut, in printer pixels: Excel's own edge lies between
    /// nothing and this, in three fonts at six scales.
    /// </summary>
    private const double LacksPx = 2.5;

    /// <summary>What a repeated text leaves free at the end of its run, over the margin of a number, in printer pixels.</summary>
    private const int FillEndPx = 4;

    /// <summary>What such a run keeps free in all, over a quarter of the digit of the cell's font.</summary>
    internal const int FillFreePx = 8;

    /// <summary>How far an accounting underline runs past the text's own margin on the right, in printer pixels.</summary>
    private const int UnderlinePastPx = 6;

    private readonly TextShaper _shaper;
    private readonly ExcelTextWidths _widths;
    private readonly TextDecorator _decorator;
    private readonly CellFonts _fonts;
    private readonly CellDisplayFormatter _display;
    private readonly StyleTable _styles;
    private readonly ReportBuilder _report;
    private readonly bool _draws;
    private readonly RotatedRunLedger _rotatedRuns = new();
    private readonly CellRecordLedger _cellRecords = new();

    /// <summary>
    /// Whether a cell with Hebrew or Arabic letters was set before: from then on Excel counts the spaces at the end of a
    /// justified line too (§8.2).
    /// </summary>
    private bool _afterRightToLeft;

    /// <summary>Binds the pass to one conversion's shaper, fonts, formatter, styles and report.</summary>
    /// <param name="shaper">FS-06 §6's shaper for the conversion.</param>
    /// <param name="fonts">The cell-font resolution over the conversion's resolver.</param>
    /// <param name="display">The FS-02 seam.</param>
    /// <param name="styles">The workbook's style table.</param>
    /// <param name="report">The run's accumulator.</param>
    /// <param name="draws">Whether what is laid out is drawn; see <see cref="CellRecord"/>.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// FS-06 §8's decorator is built here rather than taken, on the arrangement
    /// <see cref="CellFonts"/> and <see cref="HeaderFooterComposer"/> already use for the same kind
    /// of state: what it holds is a memo of FS-06 §5 metrics keyed on the resolver's dense face id,
    /// and a metric is a pure function of a face — so a second memo costs one <c>ReadMetrics</c> per
    /// face and can say nothing the first one would not. It writes to <paramref name="report"/>, so
    /// a cell's resolution, its glyphs and its rules are still one report.
    /// </remarks>
    internal CellContentLayout(
        TextShaper shaper,
        CellFonts fonts,
        CellDisplayFormatter display,
        StyleTable styles,
        ReportBuilder report,
        bool draws = true)
    {
        ArgumentNullException.ThrowIfNull(shaper);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(report);

        _shaper = shaper;
        _widths = new ExcelTextWidths(fonts, shaper);
        _decorator = new TextDecorator(report);
        _fonts = fonts;
        _display = display;
        _styles = styles;
        _report = report;
        _draws = draws;
    }

    private CellRecord RecordOf(string sheet, string cellRef, ReportLocation location) =>
        new(_report, location, _cellRecords, sheet, cellRef, _draws);

    /// <summary>
    /// The sheet's <b>W3017</b>, written after its last page — §16's "once per sheet, with the
    /// count".
    /// </summary>
    /// <param name="sheetName">The sheet whose pages have all been laid out.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheetName"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>It takes no <see cref="ReportBuilder"/>, unlike its sibling layers' <c>Report</c> methods,
    /// and that asymmetry is the safety property.</b> This pass already holds the accumulator it
    /// writes to, and the two instances of it in a conversion hold <em>different</em> ones:
    /// <see cref="PageContent"/>'s writes to the run's report and <see cref="AutoHeightCells"/>'s
    /// writes to the second one §3.2 builds and drops. A measuring pass therefore tallies rotated
    /// runs into a ledger nobody ever flushes, and a signature that let a caller hand this one a
    /// report would let §3.2's measurement raise the page's warning.
    /// </para>
    /// <para>
    /// Called once per sheet, from the engine, beside §7's, §9's and §8.9's layers — for the same
    /// reason those are: a page is not the cadence any of these four rows is worded at.
    /// </para>
    /// <para>
    /// <b>It also drops the sheet's per-cell ledger</b>, which is bookkeeping rather than a record:
    /// every entry <see cref="CellRecordLedger"/> gates is written at the cell it belongs to —
    /// <see cref="CellRecordArm"/>'s among them, which the ledger answers a question of its own
    /// for (<see cref="CellRecordLedger.FirstArm"/>) — so there is nothing to flush for it here,
    /// only the sheet's references to forget.
    /// </para>
    /// </remarks>
    internal void ReportSheet(string sheetName)
    {
        ArgumentNullException.ThrowIfNull(sheetName);

        _rotatedRuns.Report(_report, sheetName);
        _cellRecords.Forget(sheetName);
    }

    /// <summary>
    /// §8.7's preconditions: "Applies when <c>shrinkToFit=1</c>, <c>wrapText=0</c>, rotation = 0".
    /// </summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <returns>Whether the cell's size is §8.7's to choose.</returns>
    /// <remarks>
    /// The stacked 255 is a rotation here. A cell that repeats its text (<c>fill</c>) shrinks nothing (measured).
    /// </remarks>
    internal static bool ShrinkApplies(CellAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        return alignment.ShrinkToFit
            && !alignment.WrapText
            && alignment.TextRotation == 0
            && alignment.Horizontal != HorizontalAlignment.Fill;
    }

    /// <summary>§8.5's trigger: whether a text is divided into lines as long as its cell leaves them.</summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <returns>Whether the cell's lines are filled as well as divided at its line feeds.</returns>
    /// <remarks>
    /// <c>justify</c> and <c>distributed</c> divide on either axis, whatever <c>wrapText</c> says, and <c>fill</c> never
    /// does (measured). Upright text is as long as its column is wide, turned and stacked text as its row is high (§8.6).
    /// </remarks>
    internal static bool WrapApplies(CellAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        return alignment.Horizontal != HorizontalAlignment.Fill
            && (alignment.WrapText
                || alignment.Horizontal is HorizontalAlignment.Justify or HorizontalAlignment.Distributed
                || SpreadOf(alignment.Vertical) != Spread.None);
    }

    /// <summary>
    /// §8.6's angled arm: the signed angle of a cell whose <c>@textRotation</c> is in <c>1–180</c>,
    /// which is every value the attribute admits except <c>0</c> and the stacked <c>255</c>.
    /// </summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <returns>
    /// §8.6's <c>θ</c> in degrees, counter-clockwise-positive, or <see langword="null"/> for a cell
    /// the angled rules do not reach.
    /// </returns>
    /// <remarks>
    /// Read through <see cref="CellAlignment.AngleDegrees"/> rather than off the raw attribute, so
    /// that the two halves of <c>@textRotation</c>'s range are mapped onto a signed angle by FS-01's
    /// own single expression: <see langword="null"/> there is 255 and <c>0</c> is 0. One method
    /// rather than a predicate beside an accessor, because a predicate and a value that had to agree
    /// are two spellings of the rule — and the value is what <see cref="TurnedFrame"/> is built
    /// from.
    /// </remarks>
    internal static int? AngledRotation(CellAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        return alignment.AngleDegrees is int angle && angle != 0 ? angle : null;
    }

    /// <summary>Whether a cell's text is turned by less or more than a right angle.</summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <returns>Whether it is, and not stacked.</returns>
    internal static bool IsSlanted(CellAlignment alignment) =>
        AngledRotation(alignment) is int angle && Math.Abs(angle) != DegreeTrig.QuarterTurnDegrees;

    /// <summary>Whether a cell's text stands at a right angle, upwards or downwards.</summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <returns>Whether its angle is 90 or -90 degrees.</returns>
    internal static bool IsQuarterTurn(CellAlignment alignment) =>
        Math.Abs(AngledRotation(alignment) ?? 0) == DegreeTrig.QuarterTurnDegrees;

    /// <summary>
    /// Whether a row that fits itself lays a turned cell out in the height it stores first (§3.2): whatever wraps at a slant,
    /// and a text at a right angle or in a stack (measured).
    /// </summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <param name="value">What it holds.</param>
    /// <returns>Whether it does.</returns>
    internal static bool TurnsIntoLines(CellAlignment alignment, ModelValue value) =>
        alignment.TextRotation != 0
        && WrapApplies(alignment)
        && value is not ModelValue.Blank
        && (value is ModelValue.Text || IsSlanted(alignment));

    /// <summary>Lays out one cell's content, or answers that the cell draws nothing.</summary>
    /// <param name="site">The cell and what the rules read.</param>
    /// <returns>The ops and clip in cell-local sheet space, or <see langword="null"/> for a cell with nothing to draw.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="site"/> is <see langword="null"/>.</exception>
    internal CellContent? Layout(CellSite site)
    {
        ArgumentNullException.ThrowIfNull(site);

        Cell cell = site.Cell;
        string cellRef = cell.Ref.ToA1();
        var location = ReportLocation.ForCell(site.Sheet.Name, cellRef);

        // Every per-cell entry below goes through this and none through `_report`, because this pass
        // runs per cell AND per page and their cadence is the cell (§8's opening paragraph, FS-00
        // §3 R2). The drawing's question is asked once, here, so that the records one drawing owes
        // as one are admitted or dropped as one — see CellRecord. W3017 is the one record the pass
        // writes past it, its cadence being the sheet's (§16, RotatedRunLedger); CellRecordArm's
        // are the ones that ask the ledger a question of their own, further down, where the arm
        // is taken (`record.Arm(…)`).
        CellRecord record = RecordOf(site.Sheet.Name, cellRef, location);

        // §8.9: "values stored in non-anchor members are ignored", so a member that is not the
        // top-left anchor draws nothing whatever it holds. The anchor itself arrives with the union
        // rect as its size (CellSite.Merge), which is what carries "content, alignment, wrap,
        // rotation come from the top-left anchor cell only" and "wrapping width = union inner width"
        // into every rule below without either being a second arithmetic.
        CellRange? covering = site.Merges.Covering(cell.Ref.Row1, cell.Ref.Col1);
        if (covering is CellRange member && !MergeIndex.IsAnchor(member, cell.Ref.Row1, cell.Ref.Col1))
        {
            return null;
        }

        // A merged range all of whose columns or rows are hidden shows nothing, so nothing is said of its text either.
        if (site.WidthPt <= 0.0 || site.HeightPt <= 0.0)
        {
            return null;
        }

        // §5.9's and §5.10's showValue="0": the bar or the icon is the whole of what the cell shows.
        if (site.Look is { Hidden: true })
        {
            return null;
        }

        // §8.11: a format may show TRUE and FALSE as a check box, and any other value as ever.
        if (site.Format.CheckBox && cell.Value is ModelValue.Boolean { Value: var ticked })
        {
            if (!site.Sheet.PrintsCellFills)
            {
                record.Add(Features.F_LAY_CellCheckbox, FeatureStatus.Skipped, CellCheckBox.NotPrintedDetail);
                return null;
            }

            CellFont own = _fonts.Of(site.Format.FontId);
            CellFont shown = site.Look?.Over(own) ?? own;
            record.Add(Features.F_LAY_CellCheckbox, FeatureStatus.Rendered);
            return CellCheckBox.Draw(site, ticked, shown, _fonts.ExcelOf(_fonts.Resolve(shown.Key, location)), _fonts.BaselinePt(shown));
        }

        CellDisplay display = _display.Display(
            cell.Value,
            site.Format,
            site.Errors,
            location,
            site.Sheet.ShowZeros,
            site.Look is { ClaimsCode: true } coded ? coded.Format.NumberFormatCode : null,
            record.Occasion == CellOccasion.First);

        // A rule's colour outranks FS-02 §14's section colour, which outranks the cell's own: a
        // negative under `0.0;[Red]-0.0` is green in Excel's export where a rule says green.
        if (site.Look is { ClaimsColor: true })
        {
            display = display with { ColorOverride = null };
        }

        // §5.5's application point: an error cell laid out under a stated non-default @errors is
        // the occurrence — including `blank`, whose whole effect is that nothing is drawn. The
        // default is not an occurrence, on the reading FS-01 §6.8 takes for a default alignment.
        if (cell.Value is ModelValue.Error && site.Errors != ErrorDisplay.Displayed)
        {
            record.Add(Features.F_LAY_PrintErrors, FeatureStatus.Rendered);
        }

        if (!display.IsVisible)
        {
            return null;
        }

        CellAlignment alignment = site.Format.Alignment;
        if (!WrapApplies(alignment) && !alignment.WrapText && !alignment.IsStacked)
        {
            (ModelValue oneLine, display) = OneLineText.Of(cell.Value, display);
            cell = cell with { Value = oneLine };
        }

        if (alignment.Horizontal == HorizontalAlignment.Fill)
        {
            int copies = Enumerable.Range(cell.Ref.Col1, LastSlantedCopy(site) - cell.Ref.Col1 + 1)
                .Count(column => ColumnWidth(site.Grid, column) > 0.0);
            (ModelValue plain, display) = Repeated(cell.Value, display, copies);
            cell = cell with { Value = plain };
            if (SpreadOf(alignment.Vertical) != Spread.None && (AngledRotation(alignment) is null || IsQuarterTurn(alignment)))
            {
                // What is repeated has one line, and an alignment that spreads lines over the height sets it at the foot
                // (measured).
                alignment = alignment with { Vertical = VerticalAlignment.Bottom };
            }
        }

        CellFont font = _fonts.Of(site.Format.FontId);
        if (site.Look is CfTextLook look)
        {
            // The parts first: they are held against the cell's own font.
            if (cell.Value is ModelValue.Text { Value: RichText parts })
            {
                cell = cell with { Value = new ModelValue.Text(look.Over(parts, font)) };
                site = site with { Cell = cell };
            }

            font = look.Over(font);
        }

        ResolvedFont face = _fonts.Resolve(font.Key, location);
        FontMetrics metrics = _fonts.MetricsOf(face);
        ExcelFont excel = _fonts.ExcelOf(face);

        // §8.3: Excel lays out what wraps or has runs of its own at full size, and the page's scale shrinks the outcome.
        // Everything else is laid out at the size it is printed in.
        bool upright = alignment.TextRotation == 0;
        bool inLines = upright && (WrapApplies(alignment) || HasRuns(display.Segments, cell.Value, display));
        // What it leaves free around the text is counted in pixels of the page either way.
        double laidOutAt = inLines ? 1.0 : site.Scale;
        double pixelPt = PrintedGrid.PrinterPixelPt / site.Scale;
        var printed = new PrintedText(_shaper, _fonts, _widths, laidOutAt, location);

        bool divided = WrapApplies(alignment);
        var horizontal = HorizontalRule.Of(alignment, display.Class);

        // The columns a text is centred across are one cell to it: it is divided, shrunk and placed in the width of all of
        // them (§8.2, measured). A merged range is that cell already, because no run crosses one.
        (int LastColumn, double WidthPt)? run = horizontal.Kind == HorizontalKind.CenterContinuous && site.Merge is null ? Across(site) : null;
        double? acrossPt = run?.WidthPt;
        int? acrossTo = run?.LastColumn > cell.Ref.Col1 ? run?.LastColumn : null;
        double boxPt = upright && acrossPt is double whole ? whole : site.WidthPt;

        CellMargins margins = upright ? CellMargins.Of(excel, font.SizePt, site.Scale, divided, run is not null) : CellMargins.Turned;
        double innerLeft = margins.LeftPt;
        double innerWidth = boxPt - margins.LeftPt - margins.RightPt;
        double centerShiftPt = margins.CenterShiftPt;
        double innerTop = LayoutConstants.VerticalTextInsetPt;
        double innerHeight = ContentGeometry.InnerHeight(site.HeightPt);
        if (upright && horizontal.Spread != Spread.None && ComplexScript.IsIn(cell.Value))
        {
            horizontal = horizontal with { Edge = ContentEdge.Left, KeepsSpaces = true };
        }

        // FS-04 §5.10: an icon takes its box off the cell's left side, and the value has the rest — a
        // number that fits the cell but not beside the icon becomes `#`. Centred text, across a selection
        // too, is still centred in the whole cell, so there the icon narrows what may fit and moves nothing.
        double iconPt = site.Look?.IconSidePt ?? 0.0;

        // §8.12: so does the button that folds an item of a pivot table, only that text in a cell that wraps is centred in
        // what it leaves.
        double buttonPt = alignment.PivotLabel is PivotLabelKind.None ? 0.0
            : FoldButton.RoomPt(excel, font.SizePt, OwnRowPt(site), site.Scale)
                + (alignment.PivotLabel is PivotLabelKind.FoldableInSteps && horizontal is { TakesIndent: true, Edge: ContentEdge.Left }
                    ? FoldButton.StepPt(OwnRowPt(site), site.Scale) * alignment.Indent
                    : 0.0);
        double takenPt = iconPt + buttonPt;
        double besidePt = 0.0;
        if (horizontal is { Kind: HorizontalKind.Edge or HorizontalKind.CenterContinuous, Edge: ContentEdge.Center, Spread: Spread.None })
        {
            besidePt = divided ? iconPt : takenPt;
        }

        innerLeft += takenPt - besidePt;
        innerWidth -= takenPt - besidePt;

        var inner = new InnerBox(innerLeft, innerWidth, innerTop, innerHeight);
        var advances = new CellAdvances(printed, font, display.ColorOverride);

        // §8.4: applies to the rows of §8.2 that take one. One unit is three space advances of the
        // WORKBOOK'S NORMAL font — measured on the rig for OPEN-2, and the font is the half of that
        // reading worth being careful about.
        // The cell's own advance is deliberately NOT used: nine cells across three families and
        // three sizes gave one indent step in one workbook, and holding the cell font fixed while
        // varying only the Normal style moved it (probe record §2). Excel counts the space in whole
        // pixels: 21 of the printer's for Calibri 11, so a unit is 63 of them, on a page that is printed
        // smaller too (measured at 100, 80 and 60 %, turned and stacked text at 60 and 70 %).
        bool indented = (horizontal.TakesIndent || alignment.IsStacked) && alignment.Indent > 0;
        double indentPt = indented ? ContentGeometry.Indent(alignment.Indent, SpaceAdvancePt(location)) / site.Scale : 0.0;
        bool leavesIndent = !horizontal.TakesIndent
            && (upright || (horizontal.Kind == HorizontalKind.Fill && !alignment.IsStacked))
            && ContentGeometry.Indent(alignment.Indent, 1.0) > 0.0;

        // What is justified or distributed keeps the indent free on both sides (measured).
        int indents = upright && horizontal.Spread != Spread.None ? 2 : 1;

        // §8.1: a number that does not fit prints shorter or as hashes, and then the fill of whatever is left is expanded
        // (FS-02 §17). An upright one has to fit its column, a turned one the height of its row, and one §8.7 can size
        // down is drawn small (all measured). A stacked one is another matter: StackedNumber.
        //
        // Only text is divided: a number in a cell that wraps is hashed like any other, and so is a text with a fill behind it.
        // Its row is as high as the text would be in lines all the same. But one that is justified or distributed has its room
        // without the indent, and is divided where the indent leaves it less. A turned one has more room than a line that is
        // divided, and is divided after it is hashed (all measured).
        bool hashes = site.DisplayFill is null ? display.HashesIn(alignment) : display.NumericHashEligible;
        bool wraps = WrapApplies(alignment) && (!hashes || (indents == 2 && indentPt > 0.0));
        bool shrinks = ShrinkApplies(alignment);
        double shrinkToPt = ContentGeometry.InnerWidth(boxPt) - takenPt - (indents * indentPt);

        // The run an upright text is repeated over (§8.2); a merged range is a run of its own.
        double? filledPt = null;
        if (horizontal.Kind == HorizontalKind.Fill && upright && site.Merge is null)
        {
            filledPt = site.Later?.WidthPt ?? RunWidth(
                site.Grid,
                cell.Ref.Col1,
                CenterContinuousRuns.LastFilledColumn(
                    site.Sheet, _styles, site.Row, cell, site.Merges, column => ColumnWidth(site.Grid, column) <= 0.0));
        }

        // The room a format leaves for a sign is as wide as the sign in a level value of one line. In one that is turned or
        // stacked, in a cell that wraps and where it is repeated, it is a blank like any other, at which a line may end, and the
        // display is one text, with what follows a fill right behind it (measured).
        bool inOnePiece = upright && (divided || horizontal.Kind == HorizontalKind.Fill);
        bool blanks = inOnePiece || (!upright && display.Segments.Count > 1);
        IReadOnlyList<OutSegment> segments = blanks ? Blanks(display.Segments) : display.Segments;
        int? angle = AngledRotation(alignment);
        bool hashed = false;
        bool shortened = false;
        double Advance(Rune character) => printed.WidthPt([CellFonts.Run(character.ToString(), font, display.ColorOverride, props: null)]);

        // What is turned and centred across columns has the room of these columns, however low its row is. A merged range has the
        // room of its rows all the same (measured).
        bool isAcross = angle is not null && acrossPt is not null;
        NumberRoom RoomAt(int degrees) => acrossPt is double columnsPt
            ? NumberRoom.OfTurnedAcross(excel, font.Key.Italic, font.SizePt, columnsPt, degrees, site.Scale)
            : NumberRoom.OfTurned(excel, font.Key.Italic, font.SizePt, site.HeightPt, degrees, site.Scale);
        if (display.NumericHashEligible && alignment.IsStacked)
        {
            segments = StackedNumber(site, display, font, excel, acrossPt, Advance);
            segments = blanks ? Blanks(segments) : segments;
        }
        else if (hashes)
        {
            NumberRoom room = angle is int turned
                ? RoomAt(turned)
                : NumberRoom.Of(excel, font.Key.Italic, font.SizePt, (acrossPt ?? site.WidthPt) - takenPt, site.Scale);

            // What a formula comes to leaves a column without room for one sign empty, also under General (measured).
            bool typed = cell.Formula is null;
            bool one = typed && display.IsGeneralCharacter;
            double stepsPt = angle is null && horizontal.Spread == Spread.None ? indentPt : 0.0;

            // A turned number has to fit together with its indent under every alignment, also where the indent moves nothing. The
            // hashes do not count it (measured at four angles).
            double besideItPt = angle is null ? stepsPt : ContentGeometry.Indent(alignment.Indent, SpaceAdvancePt(location)) / site.Scale;
            bool holds = segments is not [OutFill { Ch: '#' }] && room.Holds(segments, besideItPt, Advance);
            shortened = !holds;
            bool centred = false;

            // FS-04 §5.10: a value of one character beside an icon stays, in the place of the `#`.
            bool stays = !holds && iconPt > 0.0 && segments is [OutText { Text.Length: 1 }];
            if (!holds && shrinks && angle is null)
            {
                Func<double, double> width = FixedWidth(segments, cell.Value, display, font, advances, printed);
                holds = ShrinkFit.AnyFittingSize(font.SizePt, shrinkToPt, width);
            }
            else if (!stays && display.General is CultureSpec culture && cell.Value is ModelValue.Number { Value: double number })
            {
                // Excel counts characters here and not widths: a number whose narrow point would let it fit is
                // shortened all the same.
                int characters = room.Characters(number < 0, Advance);
                bool roomless = room.Characters(negative: false, Advance) == 0;
                string? shown = one ? null : NumberFormatEngine.ShortenGeneral(number, culture, characters);

                // Under the text format, and for the result of a formula, a column without room for one digit stays empty.
                // Under the text format a negative number whose sign takes all the room is a 0, and one that is shortened
                // to nothing has no sign (measured).
                if (!(typed && display.ShowsAtLeastOne) && roomless)
                {
                    shown = null;
                }
                else if (!display.ShowsAtLeastOne && ((number < 0 && characters == 0) || shown is "-0"))
                {
                    shown = "0";
                }

                // It is shortened as though there were no indent, by counting characters, and then has to fit with it: in a bold
                // face an E and a plus are wider than a digit (measured).
                if (shown is not null && !(roomless && besideItPt == 0.0) && !room.Holds([new OutText(shown)], besideItPt, Advance))
                {
                    shown = null;
                }

                segments = shown is null ? segments : [new OutText(shown)];
                centred = !holds && (one || (roomless && shown is not null)) && angle is null;
                holds = shown is not null || one;
            }

            if (!holds)
            {
                // Without the first # for a leading skip, but not in a cell that is turned or wraps or where they would be repeated;
                // where it wraps an indent divides them (measured).
                segments = stays ? segments
                    : alignment.WrapText || inOnePiece || angle is not null ? room.Hashes([], typed && display.ShowsAtLeastOne, Advance, wraps ? indentPt : stepsPt)
                    : room.Hashes(segments, typed && display.ShowsAtLeastOne, Advance);
                centred = true;
                hashed = !stays;
            }

            // As many hashes as the columns have room for that the value is centred across; but they stand in the first of
            // those alone, and where the cell wraps they are divided in its width (measured).
            if (hashed && upright && acrossTo is not null)
            {
                boxPt = site.WidthPt;
                acrossPt = null;
                acrossTo = null;
                wraps = divided;
                margins = CellMargins.Of(excel, font.SizePt, site.Scale, divided);
                innerLeft = margins.LeftPt + takenPt - besidePt;
                innerWidth = boxPt - margins.LeftPt - margins.RightPt - takenPt + besidePt;
            }

            if (centred)
            {
                // In the middle of the column, whatever alignment and indent the cell states, and whatever icon stands in it
                // (FS-04 §5.10): the hashes, and a value of one character that has no room either (measured).
                innerLeft -= takenPt - besidePt;
                innerWidth += takenPt - besidePt;
                inner = new InnerBox(innerLeft, innerWidth, innerTop, innerHeight);
                centerShiftPt = inLines ? 0.0 : room.HashShiftPt;
                leavesIndent = false;
                if (angle is not null)
                {
                    // Turned, they stand in the middle of the row as well, whatever its alignment (measured).
                    alignment = alignment with { Vertical = VerticalAlignment.Center };
                }

                if (acrossTo is null)
                {
                    horizontal = new HorizontalRule(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false);
                }

                indentPt = 0.0;
            }
        }

        if (leavesIndent)
        {
            record.Arm(CellRecordArm.LeftIndent).Add(Features.F_LAY_Indent, FeatureStatus.Approximated, LeftIndentDetail);
        }

        bool filled = HasFill(segments);
        TurnedFrame? frameOfTurned = null;
        if (angle is int turning)
        {
            (ExcelFont tallest, double tallestPt) = HighestLine(segments, cell.Value, display, font, location);
            frameOfTurned = new TurnedFrame(
                tallest,
                tallestPt,
                site.Scale,
                turning,
                acrossPt ?? site.WidthPt,
                site.HeightPt,
                site.Leans,
                font.Key.Italic,
                merged: site.Merge is not null,
                RuleRoomPt(font, font.SizePt, site.Scale, location));

            // At a slant, and in a merged range, a line that is divided has a little less room than a number, its hashes and its
            // fill have: in a cell that wraps the last sign of them may stand on a line of its own. In a row that Excel has fitted
            // to it a value stays whole, and at a slant such a row may be some pixels lower here (all measured).
            bool isFittedTo = hashes && !hashed && site.Merge is null && OwnRow(site) is { AutoGrown: true };
            wraps = divided && !isFittedTo;
        }

        // Under justify the copies count an indent once, and where a cell that wraps shrinks its text too there are none (measured).
        // A turned number counts it under every alignment, and only under distributed twice; a text where it is centred across
        // columns (measured).
        double asidePt = isAcross || (angle is not null && display.Class != ValueClass.Text)
            ? (horizontal.Spread == Spread.Distributed ? 2 : 1) * ContentGeometry.Indent(alignment.Indent, SpaceAdvancePt(location)) / site.Scale
            : (horizontal.Spread == Spread.Justify ? 1 : indents) * indentPt;
        double alongPt = 0.0;
        NumberRoom? fillRoom = null;
        int? repeats = null;
        if (filled && alignment.IsStacked)
        {
            // As many as the height has places for. Excel has one more or less now and then, by a rule that is not known.
            alongPt = Math.Ceiling(site.HeightPt * site.Scale / (PrintedGrid.PrinterPixelPt * excel.PrintedLinePx(font.SizePt * site.Scale)));
            record.Arm(CellRecordArm.StackedFill).Add(Features.F_NUM_FillSkip, FeatureStatus.Approximated, StackedFillDetail);
        }
        else if (filled)
        {
            NumberRoom room = angle is int tilted
                ? RoomAt(tilted)
                : NumberRoom.Of(excel, font.Key.Italic, font.SizePt, (acrossPt ?? site.WidthPt) - takenPt, site.Scale);
            if (display.Class == ValueClass.Text && !isAcross && angle is int slope && Math.Abs(slope) != DegreeTrig.QuarterTurnDegrees)
            {
                // A text goes on only as far as its row is high, at every slant (measured).
                room = room with { WidthPx = NumberRoom.Pixels(site.HeightPt * site.Scale) };
            }

            repeats = room.Copies(segments, asidePt, Advance);
            if (repeats is null)
            {
                // Excel prints a display whose fill is a character without a width as though the format had no fill (measured).
                segments = WithoutFill(segments);
                filled = false;
            }
            else if (upright)
            {
                fillRoom = room;
            }
        }

        // A display that §8.7 sizes down has no copies, and no copy makes a row higher, whichever way the cell turns (all measured).
        (segments, FillGap? gap) = Filled(
            segments,
            Math.Max(0.0, upright ? innerWidth - besidePt - asidePt : alongPt),
            (upright && (shrinks || (inOnePiece && alignment.ShrinkToFit))) || site.DisplayFill is not null || site.AsksForRoom ? 0 : repeats,
            alignment.IsStacked ? static _ => 1.0 : advances.Of);

        double behindFillPt = 0.0;
        double fillShiftPt = 0.0;
        if (fillRoom is NumberRoom around)
        {
            if (gap is not null && indentPt > 0.0 && display.Class == ValueClass.Text && site.DisplayFill is null
                && !around.Holds(segments, indentPt, Advance))
            {
                record.Add(Features.F_NUM_FillSkip, FeatureStatus.Approximated, IndentedFillDetail);
            }

            // Under General a filled display stands on the left, a number too, but TRUE in the middle (measured).
            horizontal = alignment.Horizontal is HorizontalAlignment.General && horizontal.Edge is ContentEdge.Right
                ? horizontal with { Edge = ContentEdge.Left }
                : horizontal;
            if (inOnePiece)
            {
                gap = null;
            }
            else
            {
                // The display stands where its alignment puts it with as many copies as it has, an italic one with room for
                // the overhang of its last letter. What follows the fill ends at the right margin whatever the alignment is,
                // and there a right indent keeps its place only in a format without any skip (all measured).
                double overhangPt = around.OverhangPx * pixelPt;
                fillShiftPt = horizontal.Edge switch
                {
                    ContentEdge.Right => -overhangPt,
                    ContentEdge.Center => -overhangPt / 2.0,
                    _ => 0.0,
                };
                if (gap is FillGap left)
                {
                    behindFillPt = horizontal.Edge switch
                    {
                        ContentEdge.Right => overhangPt + (segments.Any(static part => part is OutSkip) ? indentPt : 0.0),
                        ContentEdge.Center => ((left.WidthPt + besidePt + overhangPt) / 2.0) - centerShiftPt,
                        _ => left.WidthPt,
                    };
                    gap = left with { WidthPt = behindFillPt };
                }
            }
        }

        if (blanks)
        {
            (segments, gap) = Joined(segments, gap);
        }

        if (!Visible(segments, display))
        {
            return null;
        }

        // §8.6's other arm. It is taken before §8.5 divides anything, because a stacked cell is not
        // divided into lines at all: its unit is the grapheme cluster and its stack is FS-06 §9's.
        if (alignment.IsStacked)
        {
            return Stacked(
                site,
                segments,
                display,
                alignment,
                horizontal,
                font,
                indentPt,
                acrossPt,
                acrossTo,
                location,
                record);
        }

        // FS-06 §6 shapes the pieces the display divides into — one segment per text run of each
        // line (§8.5 step 3's "shape each line separately"), a skip between them — once per cell,
        // over the characters the page shows, so §6.7's entries are the cell's, are recorded once
        // however many lines there are, and are about what was drawn.
        // §8.5's trigger decides whether step 2 runs, and its width is step 2's own — `wIn − indentPt`
        // and not the allowed rect; of a text that is centred across columns it is the room of all of them (measured).
        // A turned line is as long as its row is high.
        //
        // The division is made at the size the page is printed in, although the lines are laid out at full size: a small
        // page may put a word on another line (measured at eight scales).
        double fillPt = frameOfTurned?.DividedPt ?? innerWidth - (indents * indentPt);
        PrintedText division = laidOutAt == site.Scale ? printed : new PrintedText(_shaper, _fonts, _widths, site.Scale, location);
        LineFill? fill = !wraps ? null
            : site.DisplayFill is { } fitting ? fitting
            : new LineFill(
                fillPt,
                runs => division.WidthPt(runs) + division.HiddenPt(runs),
                Cell: true,
                MostLines: frameOfTurned?.MostLines ?? int.MaxValue);
        var pieces = Pieces.Of(segments, cell.Value, display, font, advances, fill, feeds: divided, gap);
        if (site.DisplayFill is not null)
        {
            return new CellContent([], Clip: null, pieces.LineCount) { Lines = pieces.Lines() };
        }

        if (frameOfTurned is not null && site.AsksForRoom)
        {
            return new CellContent([], Clip: null, pieces.LineCount)
            {
                FitsItsRow = !shortened && !pieces.SoftBreakTaken && division.WidthPt(pieces.Lines()[0].Runs) <= fillPt + LayoutConstants.Eps,
            };
        }

        // §8.7 steps 1–4. The size is settled before anything is shaped for the page, because every
        // measurement after this one — the line height, the ascent, each line's advance — is of it.
        double sizePt = font.SizePt;
        ShrinkFitResult? shrink = null;
        if (shrinks)
        {
            shrink = ShrinkFit.Search(font.SizePt, shrinkToPt, size => pieces.WidestAt(size, printed.WidthPt));
            sizePt = shrink.SizePt;
            if (sizePt < font.SizePt)
            {
                margins = CellMargins.Of(excel, sizePt, site.Scale, divided, run is not null);
                innerLeft = margins.LeftPt + takenPt - besidePt;
                innerWidth = boxPt - margins.LeftPt - margins.RightPt - takenPt + besidePt;
                inner = new InnerBox(innerLeft, innerWidth, innerTop, innerHeight);
            }
        }

        ShapedCell shaped = printed.Shape(pieces.SegmentsAt(sizePt / font.SizePt), record.Occasion, horizontal.Edge);
        _afterRightToLeft |= shaped.ContainsRightToLeft;
        if (segments.OfType<OutText>().Any(static text => text.Text.Contains(CellLines.Tab, StringComparison.Ordinal)))
        {
            record.Add(Features.F_TXT_Shaping, FeatureStatus.Approximated, TabDetail);
        }

        if (frameOfTurned is not null)
        {
            int feed = wraps || Math.Abs(frameOfTurned.Angle) != DegreeTrig.QuarterTurnDegrees ? -1 : StackedText(segments).IndexOf(CellLines.HardBreak, StringComparison.Ordinal);
            double beforeFeedPt = feed < 0 ? double.PositiveInfinity : printed.WidthPt([.. FirstOf(pieces.Lines()[0].Runs, feed)]);
            // A number on one line has not been divided, whatever its cell says.
            bool inParts = wraps && (!hashes || pieces.LineCount > 1);
            bool overRows = isAcross && !hashed && HoldsUpright(site, Reaches(pieces, font, sizePt / font.SizePt, site.Scale, ruled: false, location)[0], font);
            return Turned(site, frameOfTurned, alignment, horizontal, pieces, shaped, font, display.ColorOverride, inParts, shortened, overRows, beforeFeedPt, sizePt, indentPt, takenPt - besidePt, record, location);
        }

        // §8.3. The lines are each as high as their own runs reach, at the drawn size: §8.7's "never changes row height"
        // is about the row, and not about the block inside it. What is justified or distributed is spread over the height,
        // the first line at the top and the last at the very foot; a single line stands at the top of the one and in the
        // middle of the other (measured).
        // At the foot of a row its own baseline leaves the room for an accounting underline (measured).
        List<LineReach> reaches = Reaches(
            pieces, font, sizePt / font.SizePt, laidOutAt, inLines || alignment.Vertical != VerticalAlignment.Bottom || OverRows(site), location);
        int drawnLines = ShownLines(reaches, site.HeightPt, pixelPt);
        double blockHeight = reaches.Take(drawnLines).Sum(static line => line.HeightPt);
        double footPt = FootPt(
            reaches[drawnLines - 1],
            RowBaselinePt(site) ?? _fonts.BaselinePt(font),
            pixelPt,
            inLines,
            site);
        double Top(VerticalAlignment edge) => BlockTop(edge, reaches[drawnLines - 1], blockHeight, site.HeightPt, footPt, pixelPt, inLines);

        double lineGap = 0.0;
        double blockTop;
        if (SpreadOf(alignment.Vertical) is not Spread.None and var over)
        {
            blockTop = Top(drawnLines == 1 && over == Spread.Distributed ? VerticalAlignment.Center : VerticalAlignment.Top);
            lineGap = drawnLines == 1 ? 0.0 : Math.Max(0.0, (site.HeightPt - blockTop - blockHeight) / (drawnLines - 1));
        }
        else
        {
            blockTop = Top(alignment.Vertical);
        }

        // One line is cut where it has no room at the foot of the row, wherever it stands (measured).
        bool tooHigh = !inLines && reaches[0].UpPt + footPt > site.HeightPt + (LacksPx * pixelPt);

        // §8.2, line by line. The allowed rect is §8.8 step 3's with no admitted neighbours — the
        // own inner box horizontally, and step 4's cell rect vertically — or the run's union for a
        // centerContinuous anchor. Each line is placed by the same edge rule against the same box,
        // which is what a divided cell's alignment means; the extremes are accumulated because
        // §8.10's "provably fits" is a question about the block and not about any one line.
        //
        // What the loop collects is where each shaped segment's pen starts, not the ops themselves:
        // FS-06 §8's accounting kinds span "the full cell content width … in the segment's own
        // coordinates", so a rule's rect cannot be built until the segment's origin is known — and
        // the decorator has to be asked ONCE for the cell, because its feature entry is per cell and
        // a `fill` alignment draws the same segment k times. Paint is where both land.
        List<SegmentPlacement> placements = [];
        double contentLeft = double.PositiveInfinity;
        double contentRight = double.NegativeInfinity;
        double repeatedToPt = double.PositiveInfinity;
        CellReach? reach = null;

        // The space a wrapped line ends in hangs over the edge the line is set against: Excel puts the visible text there, on
        // the right and in the middle too. Then the lines that are stretched, all at once.
        bool spreads = horizontal is { KeepsSpaces: false } && horizontal.Spread != Spread.None;
        double[] widths = new double[drawnLines];
        double[] hyphens = new double[drawnLines];
        for (int line = 0; line < drawnLines; line++)
        {
            // The spaces a line ends in take no room where the cell wraps, those of the last one and of a number included
            // (measured).
            widths[line] = pieces.Width(shaped, line, sizePt) - (divided ? pieces.HangingSpaces(shaped, line) : 0.0);

            // A hyphen at the end of a line that is full without it hangs over the edge like the space (§8.5).
            // One that has room on the line counts.
            hyphens[line] = wraps && widths[line] > fillPt + LayoutConstants.Eps ? pieces.HangingHyphen(shaped, line) : 0.0;
            widths[line] -= hyphens[line];
        }

        HashSet<int> stretched = [];
        if (spreads)
        {
            shaped = pieces.Stretch(shaped, horizontal.Spread, fillPt, _afterRightToLeft, widths, stretched);
        }

        bool loneUnitSpill = false;

        double lineTop = blockTop;

        for (int line = 0; line < drawnLines; line++)
        {
            double lineWidth = widths[line];
            double baseline = lineTop + reaches[line].UpPt;
            lineTop += reaches[line].HeightPt + lineGap;

            // A line over the box, at the size it is drawn at, is §8.5 step 2's "single break-unit … placed alone and
            // overflows", which the section licenses — and which is exactly the arm the dictionary
            // scripts are reported from, because a run with no interior opportunity NEEDED a break
            // and got none. See ReportLineBreak.
            loneUnitSpill |= wraps && lineWidth > fillPt + LayoutConstants.Eps && AsDivided(line, lineWidth) > fillPt + LayoutConstants.Eps;

            double left;
            double right;

            switch (horizontal.Kind)
            {
                case HorizontalKind.Edge:
                    left = ContentGeometry.HorizontalStart(horizontal.Edge, innerLeft, innerWidth, lineWidth - behindFillPt, indentPt)
                        + (horizontal.Edge == ContentEdge.Center ? centerShiftPt : 0.0)
                        + fillShiftPt;
                    right = left + lineWidth;
                    pieces.Place(shaped, line, left, baseline, sizePt, placements);
                    break;

                case HorizontalKind.Fill:
                    // Whole copies one behind the other over the whole run, and one in any case, which the run then cuts
                    // (measured: OPEN-8). None is drawn that ends before the page or begins behind it. On a later page the first
                    // one is the one that has no room before the first column with a value, and of any but the very first copy
                    // nothing is shown to the left of the column before that one (measured).
                    double runPt = (filledPt ?? site.WidthPt) - margins.LeftPt - (FillEndPx * pixelPt) - takenPt;
                    // A line feed or a tab takes room from the run and does not move the next copy (measured). Of a text that is
                    // nothing else every copy would stand on the first one, so one is enough: a run can have room for a million.
                    double copyPt = lineWidth - pieces.SkipsWidth(line, sizePt);
                    bool moves = copyPt > LayoutConstants.Eps;
                    int copies = moves ? Math.Max(1, (int)Math.Floor((runPt + LayoutConstants.Eps) / lineWidth)) : 1;

                    // Excel ends them all together after 1,024 characters, in the middle of a copy too (measured).
                    int length = pieces.Length(line);
                    if (copies > OneLineText.MaxCharacters / Math.Max(1, length))
                    {
                        copies = (OneLineText.MaxCharacters / length) + 1;
                        repeatedToPt = innerLeft + ((copies - 1) * copyPt) + pieces.WidthOf(line, OneLineText.MaxCharacters % length, sizePt, printed.WidthPt);
                    }

                    double fromPt = site.Later?.FromPt ?? site.PaintLimit?.X ?? 0.0;
                    double shownPt = site.PaintLimit is IrRect shown ? shown.X + shown.W : double.PositiveInfinity;
                    int first = !moves ? 0
                        : site.Later is null ? Math.Max(0, (int)Math.Ceiling((fromPt - innerLeft - LayoutConstants.Eps) / copyPt) - 1)
                        : Math.Max(0, (int)Math.Floor((fromPt - innerLeft - (FillEndPx * pixelPt) + LayoutConstants.Eps) / copyPt));
                    if (site.Later is LaterPart later)
                    {
                        if (first >= copies)
                        {
                            return null;
                        }

                        if (first > 0 && site.PaintLimit is IrRect limit && later.ShownFromPt > limit.X)
                        {
                            if (later.ShownFromPt >= limit.X + limit.W)
                            {
                                return null;
                            }

                            site = site with { PaintLimit = limit with { X = later.ShownFromPt, W = limit.X + limit.W - later.ShownFromPt } };
                        }
                    }

                    left = innerLeft + (first * copyPt);
                    right = Math.Min(innerLeft + (copies * copyPt), repeatedToPt);
                    for (int copy = first; copy < copies && (copy == first || innerLeft + (copy * copyPt) < shownPt); copy++)
                    {
                        pieces.Place(shaped, line, innerLeft + (copy * copyPt), baseline, sizePt, placements);
                    }

                    break;

                case HorizontalKind.CenterContinuous:
                    left = ContentGeometry.HorizontalStart(ContentEdge.Center, innerLeft, innerWidth, lineWidth - behindFillPt, indentPt: 0.0) + centerShiftPt + fillShiftPt;
                    right = left + lineWidth;
                    pieces.Place(shaped, line, left, baseline, sizePt, placements);
                    break;

                default:
                    throw new InvalidOperationException("FS-03 §8.2 has three shapes of horizontal rule.");
            }

            contentLeft = Math.Min(contentLeft, left);
            contentRight = Math.Max(contentRight, right + hyphens[line]);
        }

        // Of a text that stands on the pages before or behind this one, nothing is left to draw but its accounting underline.
        bool elsewhere = site.Later is not null
            && site.PaintLimit is IrRect seen && (contentRight <= seen.X || contentLeft >= seen.X + seen.W);
        if (elsewhere && !(IsAccounting(font.Underline) && acrossPt is not null))
        {
            return null;
        }

        // A cell whose every line was empty (text of nothing but hard breaks) placed nothing and has
        // no extremes; the block still occupies §8.3's height, and the left inner edge is where a
        // block of no width sits under every one of §8.2's rows. The loop above always ran — Pieces.Of
        // ends with an unconditional `lines.Add`, so LineCount is never zero — and this is the one
        // way out of it that leaves the extremes untouched.
        if (double.IsInfinity(contentLeft))
        {
            contentLeft = innerLeft;
            contentRight = innerLeft;
        }

        // §8.8. Six of the seven preconditions are CellSpill's; the seventh — "text wider than wIn" —
        // is the block this pass has just measured.
        double frame = ClipPx * pixelPt;
        double tolerance = FitsPx * pixelPt;

        // Excel leaves a line out from four pixels before the text arrives at it (measured).
        double near = ClipPx * pixelPt;
        if (filledPt is double repeated && contentRight > site.WidthPt - near)
        {
            reach = new CellReach(
                site.Later is null ? 0.0 : Math.Max(contentLeft - near, site.PaintLimit?.X ?? contentLeft),
                Math.Min(contentRight + near, repeated));
        }

        SpillExtent spill = SpillExtent.None;
        // The hashes of a date, of TRUE and of an error value run over like a text, those of a number are cut (measured).
        ValueClass spills = hashed && display.Class != ValueClass.Number ? ValueClass.Text : display.Class;
        if (CellSpill.Applies(alignment, spills, covering is not null, PrintRegions.HasContent(cell.Value))
            && (contentLeft < frame - tolerance || contentRight > boxPt - frame + tolerance))
        {
            spill = CellSpill.Extend(
                site,
                CellSpill.SidesOf(horizontal),
                Math.Max(0.0, frame - contentLeft),
                Math.Max(0.0, contentRight - boxPt + frame),
                acrossTo);

            // The occurrence is the overflow and not the candidacy. `F-LAY-spill` is registered as
            // "text overflow into neighbours", and nothing in a workbook selects it — FS-13 OPEN-18
            // classes it among the "layout consequences no markup selects" for exactly this reason —
            // so what there is to record is the consequence: this cell's text was let into a
            // neighbour's column. A cell whose every neighbour refused is one §8.10 clips to its own
            // inner box, which is what it would have done had §8.8 never been written, and it earns
            // no entry. That is the difference from `F-LAY-halign-cc`, whose id counts anchors
            // because a cell *states* centerContinuous whether or not a run joins it.
            //
            // It asks its own question rather than riding the drawing's gate, because a text is drawn on every page it
            // runs over, and the first of them may be one that shows no more than its end (§8.8).
            if (spill.Any)
            {
                // At the end of its own cell Excel leaves the line out also where an indent sets the whole text beyond it
                // (measured, sheet FourDeep of STY/pivot-style-parts).
                double from = spill.RightPt > 0.0 ? Math.Min(contentLeft, boxPt) : contentLeft;
                reach = new CellReach(
                    Math.Max(from - near, -spill.LeftPt),
                    Math.Min(contentRight + near, boxPt + spill.RightPt));
                record.Arm(CellRecordArm.SpillNeighbour).Add(Features.F_LAY_Spill, FeatureStatus.Rendered);
            }
        }

        Report(horizontal, alignment, indentPt > 0.0, record);
        ReportContent(wraps, pieces.LineCount, shrink, cellRef, record);
        if (pieces.SoftBreakTaken || loneUnitSpill)
        {
            ReportLineBreak(pieces.Text(), record);
        }

        // FS-06 §8, over the placements §8.2 has just settled: each run's text ops, then its rules.
        var written = new ContentBox(contentLeft, contentRight - contentLeft);
        // Under the hashes of a number Excel draws no such line, under those of a date or a time it does (measured).
        bool accounted = IsAccounting(font.Underline)
            && !(hashed && display.Class == ValueClass.Number)
            && site.Format.Alignment.Vertical is not (VerticalAlignment.Justify or VerticalAlignment.Distributed);
        double Drawn(Rune sign) => sign.IsBmp
            ? advances.Of((char)sign.Value, sizePt)
            : printed.WidthPt([CellFonts.Run(sign.ToString(), font with { SizePt = sizePt }, display.ColorOverride, props: null)]);
        double reachedPt = accounted ? CellSpill.ReachedLeftPt(site, Math.Max(0.0, margins.LeftPt - contentLeft)) : 0.0;
        ContentBox ruled = accounted
            ? UnderlinedBox(
                segments,
                display,
                filled,
                divided && !filled && display.Class == ValueClass.Number && horizontal.Kind == HorizontalKind.Edge
                    ? Undivided(
                        segments,
                        horizontal.Edge,
                        site.WidthPt,
                        CellMargins.Of(excel, font.SizePt, site.Scale, divided: false),
                        takenPt - besidePt,
                        indentPt,
                        Drawn)
                    : written,
                acrossPt ?? (display.Class == ValueClass.Number ? filledPt : null) ?? site.WidthPt,
                spill.LeftColumns > 0 ? reachedPt : 0.0,
                acrossPt is not null,
                margins,
                pixelPt,
                takenPt - besidePt,
                Drawn)
            : default;
        if (accounted && site.PaintLimit is not null)
        {
            // Of a line over columns of two pages each page has its part (measured).
            IrRect shown = OnPage(site, new IrRect(ruled.LeftPt, 0.0, ruled.WidthPt, site.HeightPt));
            ruled = new ContentBox(shown.X, shown.W);
        }

        CellRule rule = accounted && ruled.WidthPt > 0.0
            ? RuleOf(site, font, sizePt, alignment.Vertical, ruled, CellFonts.TextRgba(font, divided ? null : display.ColorOverride, runColor: null), location)
            : default;
        if (elsewhere && rule.HeightPt <= 0.0)
        {
            return null;
        }

        if (!ReportAccounting(pieces, record) && IsAccounting(font.Underline) && !AsInExcel())
        {
            record.Add(Features.F_TXT_Underline, FeatureStatus.Approximated, AccountingUnderlineDetail);
        }

        // What is left of OPEN-73.
        bool AsInExcel() => horizontal.Kind switch
        {
            _ when site.Format.Alignment.Vertical is VerticalAlignment.Distributed => font.Underline != UnderlineKind.DoubleAccounting,
            HorizontalKind.CenterContinuous => spill.LeftColumns > 0 || acrossPt is null || reachedPt <= 0.0,
            HorizontalKind.Fill => filledPt is not double run || site.PaintLimit is not IrRect page || run <= page.X + page.W + tolerance,
            _ => true,
        };

        IReadOnlyList<IrOp> content =
        [
            .. Paint(pieces, shaped, placements, stretched, rule.HeightPt > 0.0 ? new() { [0] = rule } : [], location, record.Occasion)
                .SelectMany(static ops => ops),
        ];

        // §8.10: the wrapper only where the content does not provably fit the allowed rect. The extremes are the text's,
        // and a decoration cannot move them: §8's underline rects sit below the baseline and its strike above it, so a rule is
        // inside the block's line box; horizontally the ordinary kinds span the run they cross, and the accounting underline
        // lies between the margins of the cells that the text is let into.
        IrRect allowed = AllowedRect(site, iconPt > besidePt ? innerLeft : frame, acrossPt ?? filledPt, spill, frame);
        bool endsInACopy = allowed.X + allowed.W > repeatedToPt;
        if (endsInACopy && allowed.X >= repeatedToPt)
        {
            // The rest of that copy, on the page behind the end.
            return null;
        }

        if (endsInACopy)
        {
            allowed = allowed with { W = repeatedToPt - allowed.X };
        }

        // One line that is higher than its row says so itself (`tooHigh`), unless the page shows only a part of the
        // height: then what is cut depends on where the line stands (§8.9).
        bool byHeight = inLines || allowed.H < site.HeightPt - (2.0 * frame) - LayoutConstants.Eps;
        bool fits = ContentGeometry.Fits(
            contentLeft + tolerance,
            contentRight - tolerance,
            byHeight ? blockTop + frame + tolerance : allowed.Y,
            byHeight ? blockTop + blockHeight + (lineGap * (drawnLines - 1)) - frame - tolerance : allowed.Y,
            allowed) && !tooHigh && !endsInACopy;

        // §4.2, and it is asked here rather than beside the `rendered` occurrence above because
        // it needs the rect: the walk ending at §4.2's own edge costs nothing while the text still
        // fits what the admitted neighbours gave it, and a cell whose overflow is entirely inside
        // the allowed rect has lost no ink to that edge. So the question is the right side's — the
        // block's own extreme against the rect's; §4.2's range begins at column A, so a leftward walk
        // never ends at an edge this engine derived — and vertical overflow, which §8.8 step 4 clips
        // to the cell rect for every cell, is not it.
        //
        // Its own arm for the `rendered` occurrence's reason, and a SEPARATE key from it: ONE drawing
        // can take both, when a neighbour admits its overflow before the walk runs out of columns at
        // that same edge. One key would silence the second write, which is what CellRecordArm exists
        // to refuse — CellRecordArm.SpillTrimEdge.
        if (spill.RightAtTrimEdge && contentRight > boxPt + spill.RightPt - frame + LayoutConstants.Eps)
        {
            record.Arm(CellRecordArm.SpillTrimEdge).Add(
                Features.F_LAY_Spill,
                FeatureStatus.Approximated,
                SpillApproximatedDetail);
        }

        return new CellContent(content, fits ? null : allowed, pieces.LineCount, elsewhere ? null : reach, elsewhere ? null : acrossTo)
        {
            FilledFromPt = filled && !inOnePiece && !shrinks ? contentLeft : null,
            Shrunk = shrink is { Shrunk: true },
        };

        // The width of a line at the size it was divided at: at full size it may be a pixel or two over the edge.
        double AsDivided(int line, double widthPt)
        {
            IReadOnlyList<StyledRun> runs = pieces.Lines()[line].Runs;
            double fullPt = printed.WidthPt(runs);
            return fullPt > 0.0 ? widthPt * division.WidthPt(runs) / fullPt : widthPt;
        }
    }

    /// <summary>
    /// Where Excel cuts upright text off: a little inside its cell and the cells it runs over, on all four sides (measured).
    /// </summary>
    /// <param name="site">The cell.</param>
    /// <param name="leftPt">Where its own part begins: behind an icon, or the frame.</param>
    /// <param name="acrossPt">The width of the columns the text is centred across, or <see langword="null"/>.</param>
    /// <param name="spill">§8.8 step 2's admitted widths, or <see cref="SpillExtent.None"/>.</param>
    /// <param name="framePt">What stays free on each side.</param>
    /// <returns>The allowed rect, cell-local.</returns>
    /// <remarks>
    /// The walk of §8.8 goes past the edge of the page, because the text goes on on the next one;
    /// <see cref="CellSite.PaintLimit"/> is what this page shows.
    /// </remarks>
    private static IrRect AllowedRect(CellSite site, double leftPt, double? acrossPt, SpillExtent spill, double framePt)
    {
        double left = spill.LeftColumns > 0 ? framePt - spill.LeftPt : leftPt;
        double right = (acrossPt ?? site.WidthPt) + spill.RightPt - framePt;
        return OnPage(site, new IrRect(left, framePt, Math.Max(0.0, right - left), Math.Max(0.0, site.HeightPt - (2.0 * framePt))));
    }

    /// <summary>What of a rectangle of a cell this page shows (<see cref="CellSite.PaintLimit"/>).</summary>
    /// <param name="site">The cell.</param>
    /// <param name="allowed">The rectangle, cell-local.</param>
    /// <returns>The part.</returns>
    internal static IrRect OnPage(CellSite site, IrRect allowed)
    {
        // What the page shows all of keeps its rect as it is.
        if (site.PaintLimit is not IrRect slice
            || (slice.X <= allowed.X && slice.Y <= allowed.Y
                && slice.X + slice.W >= allowed.X + allowed.W && slice.Y + slice.H >= allowed.Y + allowed.H))
        {
            return allowed;
        }

        double clippedLeft = Math.Max(allowed.X, slice.X);
        double clippedTop = Math.Max(allowed.Y, slice.Y);
        double clippedRight = Math.Min(allowed.X + allowed.W, slice.X + slice.W);
        double clippedBottom = Math.Min(allowed.Y + allowed.H, slice.Y + slice.H);

        return new IrRect(
            clippedLeft,
            clippedTop,
            Math.Max(0.0, clippedRight - clippedLeft),
            Math.Max(0.0, clippedBottom - clippedTop));
    }

    /// <summary>How far each line reaches above and below its baseline (§8.3).</summary>
    /// <param name="pieces">The division.</param>
    /// <param name="font">The cell's font, which an empty text without any run is as high as.</param>
    /// <param name="shrunk">The drawn size over the cell font's own (§8.7).</param>
    /// <param name="scale">The page's scale; 1 for a cell that is laid out at full size.</param>
    /// <param name="ruled">Whether an accounting underline has room of its own below its line.</param>
    /// <param name="location">The cell.</param>
    /// <returns>One reach per line.</returns>
    /// <remarks>
    /// The line feed that ends a line counts with it, in the font it is written in; an empty last line is as high as the
    /// line feed before it (measured).
    /// </remarks>
    private List<LineReach> Reaches(Pieces pieces, CellFont font, double shrunk, double scale, bool ruled, ReportLocation location)
    {
        List<LineReach> reaches = new(pieces.LineCount);
        StyledRun before = CellFonts.Run(string.Empty, font, colorOverride: null, props: null);
        foreach (CellLine line in pieces.Lines())
        {
            LineReach? reach = null;
            foreach (StyledRun run in line.Runs)
            {
                Add(_fonts.ExcelOf(_fonts.Resolve(run.Font, location)), run);
            }

            if (line.Feed is StyledRun feed)
            {
                Add(ExcelFonts.Of(feed.Font), feed);
                before = feed;
            }

            if (reach is null)
            {
                Add(ExcelFonts.Of(before.Font), before);
            }

            reaches.Add(reach!.Value);

            void Add(ExcelFont excel, StyledRun run)
            {
                LineReach own = ReachOf(excel, run.SizePt * shrunk, run.VertAlign, scale, ruled ? run.Underline : UnderlineKind.None);
                reach = reach is LineReach other ? other.With(own) : own;
            }
        }

        return reaches;
    }

    /// <summary>The reach of a run of a cell's text: what is raised or lowered keeps the other side of its font at full size (measured).</summary>
    private static LineReach ReachOf(ExcelFont font, double sizePt, VertAlignKind raised, double scale, UnderlineKind underline)
    {
        var own = LineReach.Of(font, sizePt, raised, scale, underline);
        if (raised == VertAlignKind.Baseline)
        {
            return own;
        }

        var level = LineReach.Of(font, sizePt, VertAlignKind.Baseline, scale, underline);
        return raised == VertAlignKind.Superscript ? own with { DownPt = level.DownPt } : own with { UpPt = level.UpPt };
    }

    /// <summary>How many lines a cell shows: as many as it takes to fill its height, and at least one.</summary>
    /// <remarks>
    /// Excel leaves out what comes behind them, and sets those it shows as though they were all: a text at the foot of a
    /// row that is too low shows its first lines and not its last (measured, in all three alignments). It counts in whole
    /// pixels of the page, each line by itself (measured at 20 scales).
    /// </remarks>
    private static int ShownLines(List<LineReach> reaches, double heightPt, double pixelPt)
    {
        double height = 0.0;
        double cell = Math.Round(heightPt / pixelPt, MidpointRounding.AwayFromZero);
        for (int line = 0; line < reaches.Count; line++)
        {
            height += Math.Round(reaches[line].HeightPt / pixelPt, MidpointRounding.AwayFromZero);
            if (height >= cell)
            {
                return line + 1;
            }
        }

        return reaches.Count;
    }

    /// <summary>Where the baseline of one upright line stands in its cell (§8.3).</summary>
    /// <param name="site">The cell.</param>
    /// <param name="line">How far the line reaches.</param>
    /// <param name="rowBaselinePt">The baseline of an empty row in the font of the cell, for a row that has none of its own.</param>
    /// <returns>The baseline, cell-local.</returns>
    internal static double BaselineOfLine(CellSite site, LineReach line, double rowBaselinePt) => BaselineOfLine(
        site,
        site.Format.Alignment.Vertical is VerticalAlignment.Justify or VerticalAlignment.Distributed
            ? VerticalAlignment.Bottom
            : site.Format.Alignment.Vertical,
        line,
        rowBaselinePt);

    private static double BaselineOfLine(CellSite site, VerticalAlignment vertical, LineReach line, double rowBaselinePt)
    {
        double pixelPt = PrintedGrid.PrinterPixelPt / site.Scale;
        double footPt = FootPt(
            line, RowBaselinePt(site) ?? rowBaselinePt, pixelPt, inLines: false, site);
        return BlockTop(vertical, line, line.HeightPt, site.HeightPt, footPt, pixelPt, inLines: false) + line.UpPt;
    }

    /// <summary>The baseline of the row a cell stands in; a range over several rows stands on that of its first one, above the foot of its last (measured).</summary>
    private static double? RowBaselinePt(CellSite site) => site.Grid.BaselineOf?.Invoke(site.Row.Index1);

    /// <summary>Whether a cell is merged over several rows.</summary>
    private static bool OverRows(CellSite site) => site.Merge is { } range && range.To.Row1 > range.From.Row1;

    /// <summary>Whether an underline is one that belongs to the cell.</summary>
    private static bool IsAccounting(UnderlineKind underline) =>
        underline is UnderlineKind.SingleAccounting or UnderlineKind.DoubleAccounting;

    /// <summary>The entry of raised or lowered text with an accounting underline (OPEN-73).</summary>
    private static bool ReportAccounting(Pieces pieces, CellRecord record)
    {
        bool raised = pieces.Decorated
            && pieces.Segments.Any(static line => line.Any(static run => IsAccounting(run.Underline) && run.VertAlign != VertAlignKind.Baseline));
        if (raised)
        {
            record.Add(Features.F_TXT_Underline, FeatureStatus.Approximated, AccountingUnderlineDetail);
        }

        return raised;
    }

    /// <summary>The room an accounting underline has below a line of turned or stacked text.</summary>
    private double RuleRoomPt(CellFont font, double sizePt, double scale, ReportLocation location) => IsAccounting(font.Underline)
        ? _fonts.ExcelOf(_fonts.Resolve(font.Key, location)).PrintedUnderlinePx(sizePt * scale, font.Underline) * PrintedGrid.PrinterPixelPt / scale
        : 0.0;

    /// <summary>Where the accounting underline of a cell lies (§8.3).</summary>
    /// <param name="site">The cell.</param>
    /// <param name="font">Its font.</param>
    /// <param name="sizePt">The size it is drawn in.</param>
    /// <param name="vertical">Where its text stands, the fallback taken; <see langword="null"/> for turned text.</param>
    /// <param name="across">What the line runs under.</param>
    /// <param name="rgba">The colour of the cell's font.</param>
    /// <param name="location">The cell.</param>
    /// <returns>The line; none where the row is too low to show it.</returns>
    /// <remarks>
    /// There is one for the cell, and it lies where it would if the text were one line in the cell's own font, whatever
    /// the text is written in and however many lines it has. Turned text has one below each line (both measured).
    /// </remarks>
    private CellRule RuleOf(
        CellSite site,
        CellFont font,
        double sizePt,
        VerticalAlignment? vertical,
        ContentBox across,
        uint rgba,
        ReportLocation location)
    {
        ExcelFont excel = _fonts.ExcelOf(_fonts.Resolve(font.Key, location));
        double pixelPt = PrintedGrid.PrinterPixelPt / site.Scale;
        AccountingRule rule = excel.PrintedRule(sizePt * site.Scale, font.Underline);
        double heightPt = rule.HeightPx * pixelPt;
        double stepPt = font.Underline == UnderlineKind.DoubleAccounting ? rule.StepPx * pixelPt : 0.0;
        if (vertical is not VerticalAlignment upright)
        {
            return new CellRule(across, rule.TopPx * pixelPt, heightPt, stepPt, rgba);
        }

        // At the foot of a row the line stands on the row's own baseline, which leaves room for it where the row does (measured).
        LineReach line = ReachOf(
            excel,
            sizePt,
            font.VertAlign,
            site.Scale,
            upright == VerticalAlignment.Bottom && !OverRows(site) ? UnderlineKind.None : font.Underline);
        double topPt = BaselineOfLine(site, upright, line, _fonts.BaselinePt(font)) + (rule.TopPx * pixelPt);

        return Hidden(topPt)
            ? default
            : new CellRule(across, topPt, heightPt, Hidden(topPt + stepPt) ? 0.0 : stepPt, rgba);

        // A line of which half or more would stand below the lower edge of its row is left out, in whole pixels (measured).
        bool Hidden(double at) =>
            2.0 * (Math.Round(site.HeightPt / pixelPt) - Math.Round(at / pixelPt, MidpointRounding.AwayFromZero)) <= rule.HeightPx;
    }

    /// <summary>How high above the foot of its row the last line of an upright text stands that is aligned with the bottom.</summary>
    /// <param name="last">The last line that is drawn.</param>
    /// <param name="baselinePt">The row's own baseline at full size (<see cref="PrintedGrid.BaselinePt"/>).</param>
    /// <param name="pixelPt">One pixel of the page, in points of the sheet.</param>
    /// <param name="inLines">Whether Excel lays the cell out as text in lines, which lifts it twice as far.</param>
    /// <param name="site">The cell. What the lines of a merged one ask for has no part in the depth of its row, so they stand no lower than that.</param>
    /// <returns>The height in points of the sheet.</returns>
    /// <remarks>
    /// A part of it is counted in pixels of the page and does not shrink with its scale: two and a half of one line, two
    /// of a text in lines. Read off nine scales from 100 to 10 %: within a pixel. In a range over several rows a text in
    /// lines is lifted by two pixels of the display less (472 ranges, within a pixel).
    /// </remarks>
    private static double FootPt(LineReach last, double baselinePt, double pixelPt, bool inLines, CellSite site)
    {
        const double pixel = PrintedGrid.PrinterPixelPt;
        if (inLines)
        {
            double own = last.DownPt + pixel;
            double lifted = own + (2.0 * (baselinePt - own));
            if (OverRows(site))
            {
                lifted = Math.Max(baselinePt - pixel, lifted - (2.0 * 72.0 / PrintedGrid.DisplayDpi));
            }

            return (site.Merge is null ? lifted : Math.Max(own, lifted)) - (2.0 * (pixelPt - pixel));
        }

        double atFullSize = last.DownPt - (LineReach.PaddingPx * (pixelPt - pixel)) + pixel;
        return Math.Max(baselinePt - pixel, atFullSize) - (2.5 * (pixelPt - pixel));
    }

    /// <summary>Where the first line of an upright text begins (§8.3), as Excel sets it.</summary>
    /// <param name="vertical">The alignment, its fallback taken.</param>
    /// <param name="last">The last line that is drawn.</param>
    /// <param name="blockHeight">The height of all that are.</param>
    /// <param name="heightPt">The cell's height.</param>
    /// <param name="footPt">How high above the foot of the row the last one stands (<see cref="FootPt"/>).</param>
    /// <param name="pixelPt">One pixel of the page, in points of the sheet.</param>
    /// <param name="inLines">Whether the lines are laid out at full size, without what they leave free on a smaller page.</param>
    /// <returns>The top, in cell-local points; negative for a text that is higher than its cell.</returns>
    private static double BlockTop(
        VerticalAlignment vertical,
        LineReach last,
        double blockHeight,
        double heightPt,
        double footPt,
        double pixelPt,
        bool inLines)
    {
        double freePt = inLines ? LineReach.PaddingPx * (pixelPt - PrintedGrid.PrinterPixelPt) : 0.0;
        return vertical switch
        {
            VerticalAlignment.Top => freePt,
            VerticalAlignment.Center => ((heightPt - blockHeight) / 2.0) + freePt - (0.75 * (inLines ? PrintedGrid.PrinterPixelPt : pixelPt)),
            _ => heightPt - footPt - (blockHeight - last.DownPt),
        };
    }

    /// <summary>The height of the row a cell stands in, of a merged range that of its first.</summary>
    private static double OwnRowPt(CellSite site) =>
        site.Merge is not null && OwnRow(site) is RowMetric row ? row.HeightPt : site.HeightPt;

    /// <summary>The row a cell stands in, of a merged range its first, or <see langword="null"/> where the grid does not hold it.</summary>
    private static RowMetric? OwnRow(CellSite site)
    {
        int at = site.Row.Index1 - (site.Grid.Rows.Count > 0 ? site.Grid.Rows[0].Index : 0);
        return at >= 0 && at < site.Grid.Rows.Count ? site.Grid.Rows[at] : null;
    }

    /// <summary>Whether a line of a cell would have room in the height of its row if it stood upright on the baseline of the row.</summary>
    /// <param name="site">The cell.</param>
    /// <param name="line">How far the line reaches.</param>
    /// <param name="font">The cell's font.</param>
    /// <returns><see langword="true"/> when nothing of it would be above the row.</returns>
    /// <remarks>
    /// What is centred across columns at a right angle Excel cuts at its row only where this is false, however long it is.
    /// Read off 2,073 rows in eleven fonts from 8 to 28 points, one pixel of the display apart, under three grid fonts: 2,001
    /// are as here, the others within three pixels of the limit, most of them in Arial and Times New Roman.
    /// </remarks>
    private bool HoldsUpright(CellSite site, LineReach line, CellFont font)
    {
        double pixelPt = PrintedGrid.PrinterPixelPt / site.Scale;
        double baselinePt = site.Grid.BaselineOf?.Invoke(site.Row.Index1) ?? _fonts.BaselinePt(font);
        double upPt = line.UpPt - (LineReach.PaddingPx * (pixelPt - PrintedGrid.PrinterPixelPt));
        return baselinePt + upPt <= site.HeightPt + LayoutConstants.Eps;
    }

    /// <summary>Where the number of a cell that wraps would stand if the cell did not: its accounting underline stays there (measured).</summary>
    /// <param name="segments">The display as it is drawn, with a blank in the place of every skip.</param>
    /// <param name="edge">The side it stands at.</param>
    /// <param name="widthPt">The cell's width.</param>
    /// <param name="margins">What a cell that does not wrap leaves free beside its text.</param>
    /// <param name="takenPt">What an icon or a button takes off the left side.</param>
    /// <param name="indentPt">The indent.</param>
    /// <param name="advance">How wide a sign of the cell's font is, as it is drawn.</param>
    /// <returns>The box, with every blank of the number.</returns>
    private static ContentBox Undivided(
        IReadOnlyList<OutSegment> segments,
        ContentEdge edge,
        double widthPt,
        CellMargins margins,
        double takenPt,
        double indentPt,
        Func<Rune, double> advance)
    {
        double longPt = segments.OfType<OutText>().Sum(part => part.Text.EnumerateRunes().Sum(advance));
        double left = ContentGeometry.HorizontalStart(
            edge, margins.LeftPt + takenPt, widthPt - margins.LeftPt - margins.RightPt - takenPt, longPt, indentPt);
        return new ContentBox(edge == ContentEdge.Center ? left + margins.CenterShiftPt : left, longPt);
    }

    /// <summary>What an accounting underline of the cell's font runs under (FS-06 §8), cell-local.</summary>
    /// <param name="segments">The display as it is drawn.</param>
    /// <param name="display">The display it came from.</param>
    /// <param name="filled">Whether the format fills the cell with a character.</param>
    /// <param name="text">Where the text stands; in a cell that wraps, where its number would stand without that.</param>
    /// <param name="widthPt">The width of the cell, or of the columns its text is centred across.</param>
    /// <param name="overLeftPt">How wide the cells are that the text runs over on its left.</param>
    /// <param name="across">Whether it is centred across columns; its line keeps its length then, where the text begins further left (OPEN-73).</param>
    /// <param name="margins">What the text leaves free beside it.</param>
    /// <param name="pixelPt">One printer pixel at the size the cell is laid out in.</param>
    /// <param name="takenPt">What an icon or a button takes off the left side.</param>
    /// <param name="advance">How wide a sign of the cell's font is, as it is drawn.</param>
    /// <returns>The box.</returns>
    /// <remarks>
    /// Read off 31 formats with positive and negative numbers, zeros and texts, 432 cells, and off 1,404 more with and
    /// without a wrap. A number has the line under its digits, or from margin to margin where its format fills the cell;
    /// everything else has it from margin to margin, whatever its indent is. Under a text that runs over cells on its left
    /// it begins in the one the text begins in; cells on the right get none.
    /// </remarks>
    private static ContentBox UnderlinedBox(
        IReadOnlyList<OutSegment> segments,
        CellDisplay display,
        bool filled,
        ContentBox text,
        double widthPt,
        double overLeftPt,
        bool across,
        CellMargins margins,
        double pixelPt,
        double takenPt,
        Func<Rune, double> advance)
    {
        // A number: as many signs as stand behind its last digit are left out at both ends, whatever they are - a blank
        // place, a currency, a parenthesis, a copy of the fill - but never a digit.
        if (display.Class == ValueClass.Number)
        {
            List<(double WidthPt, bool Digit)> signs = [];
            foreach (OutSegment segment in segments)
            {
                if (segment is OutSkip skip)
                {
                    signs.Add((OfSkip(skip), skip.Ch == '0'));
                }
                else if (segment is OutText part)
                {
                    signs.AddRange(part.Text.EnumerateRunes().Select(sign => (advance(sign), sign.Value is >= '0' and <= '9')));
                }
            }

            int lastDigit = signs.FindLastIndex(static sign => sign.Digit);
            if (lastDigit >= 0)
            {
                int count = signs.Count - 1 - lastDigit;
                double before = signs.Take(Math.Min(count, signs.FindIndex(static sign => sign.Digit))).Sum(static sign => sign.WidthPt);
                double behind = signs.Skip(lastDigit + 1).Sum(static sign => sign.WidthPt);
                double from = filled ? margins.LeftPt + takenPt : text.LeftPt;
                double to = filled ? widthPt - margins.LeftPt + (UnderlinePastPx * pixelPt) : text.LeftPt + text.WidthPt;
                return new ContentBox(from + before, Math.Max(0.0, to - behind - from - before));
            }

            // In a cell that wraps the blank place of a digit is a blank like any other, and with no digit beside it there
            // is no line: the dash that the accounting formats show for a zero.
            if (display.Segments.Any(static segment => segment is OutSkip { Ch: '0' }))
            {
                return default;
            }
        }

        // A date keeps its line from margin to margin whatever its format leaves free.
        double first = segments[0] is OutSkip opening && display.Class != ValueClass.Date ? OfSkip(opening) : 0.0;
        double last = segments[^1] is OutSkip closing && display.Class != ValueClass.Date ? OfSkip(closing) : 0.0;
        double left = margins.LeftPt + takenPt + first - overLeftPt;
        double right = widthPt - (across ? overLeftPt : 0.0) - margins.LeftPt + (UnderlinePastPx * pixelPt) - last;
        return new ContentBox(left, Math.Max(0.0, right - left));

        // Half of a pair names no character.
        double OfSkip(OutSkip skip) => Rune.TryCreate(skip.Ch, out Rune sign) ? advance(sign) : 0.0;
    }

    /// <summary>
    /// FS-06 §8 over the placements §8.2 settled: each run's <c>text</c> ops, then the rules that
    /// cross it, translated to where the line was placed.
    /// </summary>
    /// <param name="pieces">The division, for what each segment's runs asked for.</param>
    /// <param name="shaped">The cell as FS-06 §6 shaped it.</param>
    /// <param name="placements">Where each drawn segment's pen starts, in the order §8.2 placed them.</param>
    /// <param name="stretched">The segments whose spaces were widened: Excel rules their words and not the spaces (measured).</param>
    /// <param name="rules">The accounting underlines of the cell, each by the placement that brings it: one of an upright
    /// text, and one for each line of a turned one.</param>
    /// <param name="location">The cell.</param>
    /// <param name="occasion">
    /// Whether this drawing is the cell's first — <see cref="CellRecord.Occasion"/>, threaded here
    /// because the decorator's two entries are the cell's and this pass runs per page.
    /// </param>
    /// <returns>The ops of each placement, in paint order.</returns>
    /// <remarks>
    /// <para>
    /// <b>One call for the cell, and it is what makes the count right.</b> <c>TextDecorator</c>
    /// records <c>F-TXT-underline</c> and <c>F-TXT-strike</c> once per <c>DecorateCell</c> call, and
    /// FS-09 §6 aggregates by (id, status) with locations — so a cell asked about per line would be
    /// counted once per line, and a <c>fill</c> alignment, which draws one segment <c>k</c> times,
    /// once per copy. Every placement of every line goes in together.
    /// </para>
    /// <para>
    /// <b>The accounting underline is the cell's</b>, so the first segment brings it, and of turned text the first of every
    /// line. FS-06 §8 takes its place in the segment's own coordinates: the pen and the baseline of the placement are taken
    /// off here and put back by the translation.
    /// </para>
    /// <para>
    /// <b>A cell no run of which asks for a rule does not reach the decorator at all</b>, and the two
    /// paths emit the same ops: with every <c>RunDecoration</c> at <see cref="RunDecoration.None"/>,
    /// <c>DecorateCell</c> appends each shaped run's ops in run order, adds no rect and records
    /// nothing — which is this branch. What it would cost is a list per placement for every cell of
    /// every page, and the report would be identical. <c>CellContentLayoutTests</c> pins the two
    /// against each other so the shortcut cannot drift into a difference.
    /// </para>
    /// </remarks>
    private List<IReadOnlyList<IrOp>> Paint(
        Pieces pieces,
        ShapedCell shaped,
        List<SegmentPlacement> placements,
        HashSet<int> stretched,
        Dictionary<int, CellRule> rules,
        ReportLocation location,
        CellOccasion occasion)
    {
        List<IReadOnlyList<IrOp>> ops = new(placements.Count);
        if (!pieces.Decorated && rules.Count == 0)
        {
            foreach (SegmentPlacement placement in placements)
            {
                ops.Add(Placed(shaped.Lines[placement.Segment].Ops, placement));
            }

            return ops;
        }

        List<DecoratedSegment> decorated = new(placements.Count);
        List<int> ends = new(placements.Count);
        for (int index = 0; index < placements.Count; index++)
        {
            SegmentPlacement placement = placements[index];
            CellUnderline underline = rules.TryGetValue(index, out CellRule rule)
                ? new CellUnderline(
                    rule.Across.LeftPt - placement.PenXPt,
                    rule.Across.WidthPt,
                    rule.TopPt - placement.BaselinePt,
                    rule.HeightPt,
                    rule.StepPt,
                    rule.Rgba)
                : CellUnderline.None;
            ShapedLine line = shaped.Lines[placement.Segment];
            IReadOnlyList<RunDecoration> asked = pieces.Decorations[placement.Segment];
            IReadOnlyList<ShapedLine> ruled = stretched.Contains(placement.Segment) && line.Words() is { Count: > 0 } words ? words : [line];
            decorated.AddRange(ruled.Select((part, at) => new DecoratedSegment(part, asked, at == 0 ? underline : CellUnderline.None)));
            ends.Add(decorated.Count);
        }

        IReadOnlyList<IReadOnlyList<IrOp>> painted = _decorator.DecorateCell(decorated, location, occasion);
        int first = 0;
        for (int index = 0; index < placements.Count; index++)
        {
            // The words of a stretched line bring its rules, and the line itself the letters, with the spaces between them.
            int end = ends[index];
            IEnumerable<IrOp> own = end - first == 1 && ReferenceEquals(decorated[first].Line, shaped.Lines[placements[index].Segment])
                ? painted[first]
                : [.. shaped.Lines[placements[index].Segment].Ops, .. painted.Skip(first).Take(end - first).SelectMany(static word => word.OfType<IrFillRectOp>())];
            ops.Add(Placed(own, placements[index]));
            first = end;
        }

        return ops;

        static List<IrOp> Placed(IEnumerable<IrOp> own, SegmentPlacement placement) =>
            [.. own.Select(op => ContentGeometry.Translate(op, placement.PenXPt, placement.BaselinePt))];
    }

    /// <summary>The characters a stacked cell draws: its display's text, in display order.</summary>
    /// <param name="segments">The display, with FS-02 §17's width rules already applied.</param>
    /// <returns>The text to stack.</returns>
    /// <remarks>
    /// An FS-02 §17 skip is "pen movement, draws nothing", and a stack advances downwards by one
    /// pitch per cluster rather than rightwards by an advance — so a horizontal pen movement has
    /// nothing in a stack to move and contributes no cluster. §17 states the skip's effect in horizontal terms and §8.6 says
    /// nothing about it.
    /// A fill has been expanded into ordinary characters by <see cref="Filled"/> already, and an
    /// unresolved one is the same programming error <see cref="Pieces.Of"/> refuses.
    /// </remarks>
    private static string StackedText(IReadOnlyList<OutSegment> segments)
    {
        var text = new System.Text.StringBuilder();
        foreach (OutSegment segment in segments)
        {
            switch (segment)
            {
                case OutText outText:
                    text.Append(outText.Text);
                    break;

                case OutSkip:
                    break;

                case OutFill:
                    throw new InvalidOperationException("A fill is resolved before a stacked cell is shaped (FS-02 §17).");

                default:
                    throw new InvalidOperationException(
                        $"FS-02 §1 defines three segment kinds and {segment.GetType().Name} is not one of them.");
            }
        }

        return text.ToString();
    }

    /// <summary>The per-cell entries §8.5 and §8.7 owe, at the decisions this pass made.</summary>
    /// <param name="wraps">Whether §8.5's fill was asked for (<see cref="WrapApplies"/>).</param>
    /// <param name="lineCount">How many lines §8.5 divided the cell into.</param>
    /// <param name="shrink">§8.7's result, or <see langword="null"/> for a cell its preconditions exclude.</param>
    /// <param name="cellRef">The cell's A1 reference — W3011's <c>{ref}</c>.</param>
    /// <param name="record">The cell's share of the report, for this drawing of it.</param>
    /// <remarks>
    /// <para>
    /// <b><c>F-LAY-wrap</c> covers §8.5 whole</b> — the section is "Wrapping and line breaking" and
    /// its step 1 is the hard break — so a cell divided at an LF records it even with
    /// <c>wrapText=0</c>. That division is provisional under OPEN-7 and is <c>rendered</c> all the
    /// same, on the disposition this front already takes for a provisional-but-documented rule:
    /// <c>F-LAY-indent</c> was <c>rendered</c> for as long as OPEN-2's unit was provisional, and the
    /// reading of 2026-11-28 moved the number without moving that status. What OPEN-7 leaves
    /// open is which of two behaviours Excel has, not whether this one is faithfully implemented.
    /// </para>
    /// <para>
    /// <b>It is always <c>rendered</c>.</b> Every arm of §8.5 is implemented — step 1's hard breaks, step 2's greedy fill, step
    /// 3's per-line shaping and step 4's no-spill — so what looks like a deviation is not one: a single break-unit wider than
    /// the box is not an unwrapped line but the outcome step 2 states for it ("placed alone and overflows, clipped by §8.10"),
    /// and a faithful rendering of a stated rule earns no <c>ReportBuilder</c> entry beyond this one (FS-00 §3 R2).
    /// </para>
    /// </remarks>
    private static void ReportContent(
        bool wraps,
        int lineCount,
        ShrinkFitResult? shrink,
        string cellRef,
        CellRecord record)
    {
        if (wraps || lineCount > 1)
        {
            record.Add(Features.F_LAY_Wrap, FeatureStatus.Rendered);
        }

        if (shrink is null)
        {
            return;
        }

        // §8.7 step 4: the floor reached with the text still too wide is the one deviation the
        // section owns. Everything else it does — including choosing a size — is a faithful
        // rendering of the rule, on the terms OPEN-4's provisional floor is held under — the only
        // term left in that row since the 2026-11-28 run measured step 3's quantum.
        if (shrink.FloorReached && !shrink.Fits)
        {
            // Asked once and held, because the entry and its W3011 are one arm's two writes: a
            // second `Arm` call would answer for a drawing that had already spoken and drop the
            // warning. `ShrinkFit.Search` is given `innerWidth − indentPt`, so this branch is a
            // function of THIS drawing's box — CellRecordArm.ShrinkFloor.
            CellRecord floor = record.Arm(CellRecordArm.ShrinkFloor);
            floor.Add(Features.F_LAY_Shrink, FeatureStatus.Approximated, ShrinkFloorApproximatedDetail);
            floor.Warn(
                LayoutWarnings.ShrinkToFitFloorReached,
                LayoutWarnings.Severity(LayoutWarnings.ShrinkToFitFloorReached),
                [cellRef]);
            return;
        }

        record.Add(Features.F_LAY_Shrink, FeatureStatus.Rendered);
    }

    /// <summary>
    /// FS-03 §8.5's closing paragraph: the <c>F-TXT-linebreak</c> <c>approximated</c> entry a cell
    /// owes when the fill needed a soft break and the text it was run over carries a script UAX&#160;#14
    /// leaves to a dictionary.
    /// </summary>
    /// <param name="text">What was divided, or could not be: the caller asks where a break was taken or a line was too long.</param>
    /// <param name="record">The cell's share of the report, for this drawing of it.</param>
    /// <remarks>
    /// <para>
    /// <b>Whose entry this is.</b> FS-06 §12 classifies the opportunities and owns the deviation —
    /// the annex leaves Thai, Lao, Khmer, Burmese and their neighbours to a dictionary this engine
    /// has none of and will not read the host's (FS-00 §3 R4), so LB1's stated default applies and a
    /// run of one of them offers <em>no interior opportunity</em>. §12 puts the entry on its
    /// consumer because a report entry needs a location and that front is handed a bare string. This
    /// is the consumer: §8.5 step 2 is the first and only caller of the fill.
    /// </para>
    /// <para>
    /// <b>Needed, not took — and that is why there are two arms.</b> §8.5 states the trigger as
    /// "step 2's greedy fill broke one of step 1's segments into more than one line, <em>or</em>
    /// placed a single break-unit alone and let it overflow". The second arm is the deviation
    /// itself: a dictionary-script run with no interior opportunity is one unit, so it is placed
    /// alone and clipped where a dictionary would have divided it. A trigger asking only whether a
    /// break was <em>taken</em> would exempt the very cell this entry exists for. A cell whose every
    /// segment fitted its line took none and needed none, and reports nothing however much Thai it
    /// holds — it was rendered faithfully.
    /// </para>
    /// <para>
    /// <b>The two arms are answered from the two places that know them</b>, and neither costs a
    /// measurement. The division knows whether it broke (<see cref="Pieces.SoftBreakTaken"/>); the
    /// page knows the finished width of every line it drew, at the size it drew them. Asking the fill to measure a lone unit
    /// instead would put a shaping on every one-word wrapped cell in the workbook to answer a question almost none of them raise.
    /// </para>
    /// <para>
    /// <b>No warning code</b> — FS-00 §8 closes the W5xxx set that would own it and FS-03 §16 has no
    /// row for it, so FS-00 §15 rule 2 bans inventing one. The occurrence is the whole of what
    /// FS-00 §3 R2 asks for. It is owed where Excel divides a script otherwise, or nobody has asked it:
    /// <see cref="DictionaryScriptDetail"/> knows which.
    /// </para>
    /// </remarks>
    private static void ReportLineBreak(string text, CellRecord record)
    {
        if (DictionaryScriptDetail(LineBreaker.DictionaryScripts(text)) is not { } detail)
        {
            return;
        }

        // Asked only where the arm is taken, so that a drawing this trigger passed over leaves the question for the
        // drawing it fires on. Both of its arms read THIS drawing's box, so under OPEN-43's
        // rect a wider drawing that needed no break must not answer for a narrower one that did:
        // CellRecordArm.DictionaryBreak. The scripts themselves are the text's and are the same on
        // every drawing.
        record.Arm(CellRecordArm.DictionaryBreak)
            .Add(Features.F_TXT_Linebreak, FeatureStatus.Approximated, detail);
    }

    /// <summary>
    /// FS-02 §12 rule 3's condition: the rich runs layout re-applies, or <see langword="null"/> for a
    /// display that demotes to the cell font.
    /// </summary>
    /// <param name="segments">The display, with FS-02 §17's width rules already applied.</param>
    /// <param name="value">The cell's stored value.</param>
    /// <param name="display">The display it came from.</param>
    /// <returns>The runs, or <see langword="null"/>.</returns>
    /// <remarks>
    /// Rule 3 is "the engine renders the concatenated characters, and layout re-applies the runs" —
    /// so the runs come back only when the display <em>is</em> exactly that text, and any other
    /// display (literals around the <c>@</c>, a skip, a fill's copies) is the cell font's.
    /// </remarks>
    private static RichText? RichRuns(
        IReadOnlyList<OutSegment> segments,
        ModelValue value,
        CellDisplay display) =>
        value is ModelValue.Text text
        && display.Class == ValueClass.Text
        && segments.Count == 1
        && segments[0] is OutText only
        && string.Equals(only.Text, CfCellText.Flatten(text.Value), StringComparison.Ordinal)
            ? text.Value
            : null;

    /// <summary>Whether the text has runs of its own, which Excel lays out as text in lines (§8.3).</summary>
    private static bool HasRuns(IReadOnlyList<OutSegment> segments, ModelValue value, CellDisplay display) =>
        RichRuns(segments, value, display) is { Runs: not ([] or [{ Props: null }]) };

    /// <summary>What a cell repeats (§8.2's <c>fill</c>): its characters in the cell's own font (measured).</summary>
    /// <param name="value">The cell's value.</param>
    /// <param name="display">What it shows.</param>
    /// <param name="copies">How often a text at a slant is drawn; everything else is repeated where it is placed.</param>
    /// <returns>The same two, in one format.</returns>
    internal static (ModelValue Value, CellDisplay Display) Repeated(ModelValue value, CellDisplay display, int copies = 1)
    {
        string Flat(string text) => copies <= 1 || text.Length == 0
            ? text
            : string.Concat(Enumerable.Repeat(text, Math.Clamp(OneLineText.MaxCharacters / text.Length, 1, copies)));

        return (
            value is ModelValue.Text { Value: RichText text } ? new ModelValue.Text(RichText.Plain(Flat(CfCellText.Flatten(text)))) : value,
            display with { Segments = [.. display.Segments.Select(segment => segment is OutText shown ? new OutText(Flat(shown.Text)) : segment)] });
    }

    /// <summary>
    /// The last cell of the run a text under <c>fill</c> is drawn over at a slant: once for each cell, however wide they are.
    /// At a right angle, stacked and in a merged range it is drawn once, in its own cell (measured).
    /// </summary>
    private int LastSlantedCopy(CellSite site) =>
        site.Cell.Value is not ModelValue.Text
            || site.Merge is not null
            || AngledRotation(site.Format.Alignment) is null
            || IsQuarterTurn(site.Format.Alignment)
            ? site.Cell.Ref.Col1
            : CenterContinuousRuns.LastFilledColumn(
                site.Sheet, _styles, site.Row, site.Cell, site.Merges, column => ColumnWidth(site.Grid, column) <= 0.0);

    /// <summary>The font a turned cell's lines are counted in (§8.6): of its runs the one with the highest line, else the cell's.</summary>
    private (ExcelFont Font, double SizePt) HighestLine(
        IReadOnlyList<OutSegment> segments,
        ModelValue value,
        CellDisplay display,
        CellFont font,
        ReportLocation location)
    {
        IReadOnlyList<RichRun> parts = RichRuns(segments, value, display) is { Runs: { Count: > 0 } runs } ? runs : [new RichRun(string.Empty, null)];
        return parts
            .Select(part => CellFonts.Run(part.Text, font, colorOverride: null, part.Props))
            .Select(run => (Font: _fonts.ExcelOf(_fonts.Resolve(run.Font, location)), run.SizePt))
            .MaxBy(static run => run.Font.PrintedLinePx(run.SizePt));
    }

    /// <summary>How a vertical alignment spreads the lines over the height.</summary>
    private static Spread SpreadOf(VerticalAlignment vertical) => vertical switch
    {
        VerticalAlignment.Justify => Spread.Justify,
        VerticalAlignment.Distributed => Spread.Distributed,
        _ => Spread.None,
    };

    /// <summary>The per-cell report entries §8.2–§8.4 owe, at the cell.</summary>
    private static void Report(HorizontalRule horizontal, CellAlignment alignment, bool indented, CellRecord record)
    {
        bool across = alignment.Horizontal is HorizontalAlignment.Justify or HorizontalAlignment.Distributed;
        bool down = SpreadOf(alignment.Vertical) != Spread.None;
        switch (horizontal.Kind)
        {
            case HorizontalKind.Fill:
                record.Add(Features.F_LAY_HalignFill, FeatureStatus.Rendered);
                break;
            case HorizontalKind.CenterContinuous:
                record.Add(Features.F_LAY_HalignCc, FeatureStatus.Rendered);
                break;
            default:
                if (!across)
                {
                    record.Add(Features.F_LAY_Halign, FeatureStatus.Rendered);
                }

                break;
        }

        if (!down)
        {
            record.Add(Features.F_LAY_Valign, FeatureStatus.Rendered);
        }

        // One occurrence per cell however many axes: the id covers "horizontal & vertical".
        if (across || down)
        {
            record.Add(Features.F_LAY_HalignJustify, FeatureStatus.Rendered);
        }

        if (indented)
        {
            record.Add(Features.F_LAY_Indent, FeatureStatus.Rendered);
        }
    }

    /// <summary>The advance of a space in the workbook's own font, as Excel counts it for an indent (§8.4).</summary>
    /// <param name="location">The cell.</param>
    /// <returns>The advance in points: a whole number of printer pixels.</returns>
    private double SpaceAdvancePt(ReportLocation location)
    {
        CellFont font = _fonts.Normal;
        return _fonts.ExcelOf(_fonts.Resolve(font.Key, location)).PrintedAdvancePx(' ', font.SizePt) is int px
            ? px * PrintedGrid.PrinterPixelPt
            : new CellAdvances(new PrintedText(_shaper, _fonts, _widths, 1.0, location), font, null).Of(' ');
    }

    /// <summary>
    /// The width of a number at a size, its fill at zero: what §8.7 tries before §8.1 replaces the number.
    /// </summary>
    /// <remarks>
    /// Measured through <see cref="TextShaper.Measure"/>, which records none of FS-06 §6.7's per-cell entries and
    /// names no other font it takes a character from (§6.4): the cell may yet show something else.
    /// </remarks>
    private static Func<double, double> FixedWidth(
        IReadOnlyList<OutSegment> segments,
        ModelValue value,
        CellDisplay display,
        CellFont font,
        CellAdvances advances,
        PrintedText printed)
    {
        var pieces = Pieces.Of(WithoutFill(segments), value, display, font, advances, fill: null, feeds: false);
        return sizePt => pieces.WidestAt(sizePt, printed.WidthPt);
    }

    /// <summary>The display with its fill expanded over what the fixed text leaves of the width (FS-02 §17).</summary>
    /// <param name="segments">The display FS-02 rendered, or the hashes in its place.</param>
    /// <param name="innerWidth">§8.1's <c>wIn</c>, less the indent.</param>
    /// <param name="copies">How many there are, or <see langword="null"/> for as many as the width holds.</param>
    /// <param name="advance">The advance of one character in the cell font, in points.</param>
    /// <returns>
    /// The display the cell draws, with nothing unresolved, and what is left of the width; <see langword="null"/> where
    /// nothing follows a fill.
    /// </returns>
    /// <remarks>
    /// A character without a width is no error: a format may carry a zero-width space as its fill, as a skip or between its
    /// digits. Such a display is drawn without the fill, which the resolver cannot be asked for.
    /// </remarks>
    private static (IReadOnlyList<OutSegment> Segments, FillGap? Gap) Filled(
        IReadOnlyList<OutSegment> segments,
        double innerWidth,
        int? copies,
        Func<char, double> advance)
    {
        int at = 0;
        while (at < segments.Count && segments[at] is not OutFill)
        {
            at++;
        }

        if (at == segments.Count)
        {
            return (segments, null);
        }

        if (copies is null && !Measurable(segments, advance))
        {
            return (WithoutFill(segments), null);
        }

        IReadOnlyList<OutSegment> resolved = copies switch
        {
            null => SegmentFillResolver.Resolve(segments, innerWidth + LayoutConstants.Eps, advance),
            0 => WithoutFill(segments),
            int count => [.. segments.Take(at), new OutText(new string(((OutFill)segments[at]).Ch, count)), .. segments.Skip(at + 1)],
        };

        // Without one copy, and with nothing before it, there is no fill to stand behind (measured).
        bool any = resolved.Count == segments.Count;
        if (at == segments.Count - 1 || (copies is 0 && at == 0))
        {
            return (resolved, null);
        }

        double left = innerWidth - resolved.Sum(segment => segment switch
        {
            OutText text => text.Text.Sum(advance),
            OutSkip skip => advance(skip.Ch),
            _ => 0.0,
        });

        // The room of a number is up to four pixels more than the width: what follows then stands over the end of the last
        // copy (measured).
        return (resolved, new FillGap(any ? at + 1 : at, any && copies is not null ? left : Math.Max(0.0, left)));
    }

    /// <summary>The same display with a blank for each room that is left for a sign.</summary>
    private static IReadOnlyList<OutSegment> Blanks(IReadOnlyList<OutSegment> segments) =>
        [.. segments.Select(static segment => segment is OutSkip ? new OutText(" ") : segment)];

    /// <summary>The same display with texts that stand side by side as one, so that blanks at their seams are one gap.</summary>
    private static (IReadOnlyList<OutSegment> Segments, FillGap? Gap) Joined(IReadOnlyList<OutSegment> segments, FillGap? gap)
    {
        List<OutSegment> joined = [];
        var text = new System.Text.StringBuilder();
        int before = gap?.Before ?? 0;
        for (int at = 0; at < segments.Count; at++)
        {
            bool divides = gap is FillGap left && at == left.Before && left.WidthPt > 0.0;
            if (divides || segments[at] is not OutText)
            {
                Close();
            }

            before = divides ? joined.Count : before;
            if (segments[at] is OutText own)
            {
                text.Append(own.Text);
            }
            else
            {
                joined.Add(segments[at]);
            }
        }

        Close();
        return (joined, gap is FillGap behind ? behind with { Before = before } : null);

        void Close()
        {
            if (text.Length > 0)
            {
                joined.Add(new OutText(text.ToString()));
                text.Clear();
            }
        }
    }

    /// <summary>What a format's fill leaves over: behind the last copy, so that what follows ends at the right margin (measured).</summary>
    /// <param name="Before">The segment it stands in front of.</param>
    /// <param name="WidthPt">Its width; negative where the last copy reaches over the right margin.</param>
    private readonly record struct FillGap(int Before, double WidthPt);

    /// <summary>
    /// Whether every character <c>SegmentFillResolver.Resolve</c> would measure has a positive
    /// advance — the resolver's argument contract, checked before it is handed the delegate.
    /// </summary>
    /// <param name="segments">The display.</param>
    /// <param name="advance">The cell font's shaped advance of one character, memoised per character.</param>
    /// <returns>Whether the resolver may be asked.</returns>
    /// <remarks>
    /// The same walk the resolver's own rule 2 sum makes, in the same order: every character of every
    /// <see cref="OutText"/>, each <see cref="OutSkip"/>'s character, and the fill's. The advances are
    /// memoised per character on <see cref="CellAdvances"/>, so the characters this asks about are the
    /// ones the resolver would ask about and each is shaped once for both.
    /// </remarks>
    private static bool Measurable(IReadOnlyList<OutSegment> segments, Func<char, double> advance)
    {
        foreach (OutSegment segment in segments)
        {
            switch (segment)
            {
                case OutText text:
                    foreach (char character in text.Text)
                    {
                        if (!(advance(character) > 0.0))
                        {
                            return false;
                        }
                    }

                    break;

                case OutSkip skip when !(advance(skip.Ch) > 0.0):
                case OutFill fill when !(advance(fill.Ch) > 0.0):
                    return false;

                default:
                    break;
            }
        }

        return true;
    }

    /// <summary>Whether a resolved display still puts a glyph on the page (<see cref="CellDisplay.IsVisible"/>).</summary>
    /// <param name="segments">The resolved display.</param>
    /// <param name="display">The display it came from, for the members the resolution does not change.</param>
    /// <returns>Whether anything is drawn.</returns>
    /// <remarks>
    /// Asked of the display <see cref="Filled"/> answered with and not of the one FS-02 rendered:
    /// zero copies of a fill that was the cell's only content is a display with nothing left in it,
    /// and an op with no glyphs is an op the IR would carry for nothing.
    /// </remarks>
    private static bool Visible(IReadOnlyList<OutSegment> segments, CellDisplay display) =>
        new CellDisplay(segments, display.ColorOverride, display.Class, display.NumericHashEligible).IsVisible;

    /// <summary>The columns a cell's text is centred across (§8.2): the last of them, and how wide they are together.</summary>
    /// <remarks>Over the whole run, also where the page or the range ends in the middle of it (measured).</remarks>
    private (int LastColumn, double WidthPt) Across(CellSite site)
    {
        if (site.Later is LaterPart later)
        {
            return (later.LastColumn, later.WidthPt);
        }

        int end = Math.Max(site.LastColumn, site.Row.Cells[^1].Ref.Col1);
        int last = CenterContinuousRuns.LastColumn(
            site.Sheet, _styles, site.Row, site.Cell, end, site.Merges, column => ColumnWidth(site.Grid, column) <= 0.0);
        return (last, RunWidth(site.Grid, site.Cell.Ref.Col1, last));
    }

    /// <summary>The width of several columns together, hidden ones at zero: of a centerContinuous run (§8.2), of a merged range.</summary>
    internal static double RunWidth(SheetGrid grid, int first, int last)
    {
        double width = 0.0;
        for (int column = first; column <= last; column++)
        {
            width += ColumnWidth(grid, column);
        }

        return width;
    }

    /// <summary>A column's §2 width: from the grid, or from what the grid knows of the columns beside it.</summary>
    /// <remarks>The zero is for a grid that was built without them (<see cref="SheetGrid.WidthBeside"/>).</remarks>
    internal static double ColumnWidth(SheetGrid grid, int column)
    {
        ArgumentNullException.ThrowIfNull(grid);

        int at = column - grid.Cols[0].Index;
        return at >= 0 && at < grid.Cols.Count ? grid.Cols[at].WidthPt : grid.WidthBeside?.Invoke(column) ?? 0.0;
    }

    /// <summary>The column a walk over a row goes on with: the first shown one from this on, where the grid knows it.</summary>
    internal static int NextShown(SheetGrid grid, int column, int step) => grid.Shown?.From(column, step) ?? column;

    private static bool HasFill(IReadOnlyList<OutSegment> segments)
    {
        foreach (OutSegment segment in segments)
        {
            if (segment is OutFill)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The display with its fill dropped — what zero copies of it come to.</summary>
    private static List<OutSegment> WithoutFill(IReadOnlyList<OutSegment> segments)
    {
        List<OutSegment> kept = [];
        foreach (OutSegment segment in segments)
        {
            if (segment is not OutFill)
            {
                kept.Add(segment);
            }
        }

        return kept;
    }

    /// <summary>
    /// Where one shaped segment's pen was put — §8.2's answer for one drawn copy of one line's one
    /// piece of text, in cell-local coordinates.
    /// </summary>
    /// <remarks>
    /// The unit is a <em>drawn</em> segment and not a segment: §8.2's <c>fill</c> row draws one
    /// shaped segment several times, and each copy carries its own accounting span (see
    /// <see cref="Paint"/>). <see cref="Segment"/> indexes <see cref="ShapedCell.Lines"/> and
    /// <see cref="Pieces.Decorations"/> alike.
    /// </remarks>
    /// <param name="Segment">Which shaped segment is drawn.</param>
    /// <param name="PenXPt">Where its pen starts.</param>
    /// <param name="BaselinePt">The baseline it sits on (§8.3).</param>
    private readonly record struct SegmentPlacement(int Segment, double PenXPt, double BaselinePt);

    /// <summary>§8.1's inner box, cell-local — the four numbers §8.2, §8.3 and §8.4 measure from.</summary>
    /// <param name="LeftPt">The inset left edge.</param>
    /// <param name="WidthPt">§8.1's <c>wIn</c>, which may be negative for a cell narrower than its insets.</param>
    /// <param name="TopPt">The inset top edge.</param>
    /// <param name="HeightPt">§8.1's <c>hIn</c>.</param>
    private readonly record struct InnerBox(double LeftPt, double WidthPt, double TopPt, double HeightPt);

    /// <summary>
    /// FS-06 §8's accounting span in the <em>cell's</em> coordinates, before a placement's pen is
    /// subtracted to put it in the segment's (<see cref="CellUnderline"/>).
    /// </summary>
    /// <param name="LeftPt">The content box's left edge, cell-local.</param>
    /// <param name="WidthPt">Its width; never negative.</param>
    private readonly record struct ContentBox(double LeftPt, double WidthPt);

    /// <summary>The accounting underline of a cell, or of each line of a turned one.</summary>
    /// <param name="Across">What it runs under, cell-local; <see langword="null"/> where each line of text has its own.</param>
    /// <param name="TopPt">Its upper edge, cell-local, or below the baseline of each line.</param>
    /// <param name="HeightPt">How high it is, and each of two; 0 where nothing is drawn.</param>
    /// <param name="StepPt">How far below the first of two the second begins; 0 for one line.</param>
    /// <param name="Rgba">Its colour.</param>
    private readonly record struct CellRule(ContentBox Across, double TopPt, double HeightPt, double StepPt, uint Rgba);

    /// <summary>The three shapes §8.2's rows come in, once <c>general</c> is classified.</summary>
    /// <remarks>
    /// Internal rather than private because §8.8 step 1's direction table is keyed on it — <c>fill</c>
    /// "never" spills, <c>centerContinuous</c> does to both sides, and the three edges each name a side — and that
    /// table belongs beside the walk it governs (<see cref="CellSpill.SidesOf"/>).
    /// </remarks>
    internal enum HorizontalKind
    {
        Edge,
        Fill,
        CenterContinuous,
    }

    /// <summary>What a cell spreads over the room it has: nothing, or its words along the lines and its lines over the block.</summary>
    internal enum Spread
    {
        /// <summary>Nothing.</summary>
        None,

        /// <summary>All but the last line of a paragraph.</summary>
        Justify,

        /// <summary>Every line; what cannot be spread stands in the middle.</summary>
        Distributed,
    }

    /// <summary>
    /// §8.2's table, one row resolved: the shape of the rule, its edge where it has one, whether
    /// §8.4's indent applies, and whether the text is spread over the room it has.
    /// </summary>
    /// <param name="Kind">What it does with the text.</param>
    /// <param name="Edge">The edge it sets it against.</param>
    /// <param name="TakesIndent">Whether an indent moves it.</param>
    /// <param name="Spread">Whether it spreads the words of a line over the column, or the lines of a turned text.</param>
    /// <param name="KeepsSpaces">Whether the text has letters that Excel spreads no words of (<see cref="ComplexScript"/>).</param>
    internal readonly record struct HorizontalRule(
        HorizontalKind Kind, ContentEdge Edge, bool TakesIndent, Spread Spread = Spread.None, bool KeepsSpaces = false)
    {
        /// <summary>
        /// §8.2's rows, exhaustively, with FS-02 §17's classification and §8.6's angle for <c>general</c>.
        /// </summary>
        internal static HorizontalRule Of(CellAlignment alignment, ValueClass valueClass) => alignment.Horizontal switch
        {
            // general: text → left; numbers/dates/times → right; both by the angle where they are turned; booleans
            // and errors → center.
            HorizontalAlignment.General => valueClass switch
            {
                ValueClass.Text => new(HorizontalKind.Edge, GeneralEdge(alignment.AngleDegrees, ContentEdge.Left), TakesIndent: true),
                ValueClass.Number or ValueClass.Date => new(HorizontalKind.Edge, GeneralEdge(alignment.AngleDegrees, ContentEdge.Right), TakesIndent: true),
                ValueClass.Boolean or ValueClass.Error => new(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(valueClass),
                    valueClass,
                    "A blank display has no content to align and is excluded before §8.2 is asked."),
            },
            HorizontalAlignment.Left => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: true),
            HorizontalAlignment.Center => new(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false),
            HorizontalAlignment.Right => new(HorizontalKind.Edge, ContentEdge.Right, TakesIndent: true),
            HorizontalAlignment.Fill => new(
                HorizontalKind.Fill,
                alignment.AngleDegrees < 0 ? ContentEdge.Right : ContentEdge.Left,
                TakesIndent: false),
            HorizontalAlignment.CenterContinuous => new(HorizontalKind.CenterContinuous, ContentEdge.Center, TakesIndent: false),

            // Both are left at a slant that rises and right at one that falls, and spread nothing there. Upright, stacked
            // and at a right angle a justified text begins where it is read from, and what a distributed one cannot
            // spread stands in the middle, whatever it is (all measured).
            HorizontalAlignment.Justify => new(
                HorizontalKind.Edge, alignment.AngleDegrees < 0 ? ContentEdge.Right : ContentEdge.Left, TakesIndent: true, Spread.Justify),
            HorizontalAlignment.Distributed => new(
                HorizontalKind.Edge,
                alignment.AngleDegrees switch
                {
                    null or 0 or 90 or -90 => ContentEdge.Center,
                    > 0 => ContentEdge.Left,
                    _ => ContentEdge.Right,
                },
                TakesIndent: true,
                Spread.Distributed),
            _ => throw new ArgumentOutOfRangeException(
                nameof(alignment),
                alignment,
                "FS-01 §6.8 defines eight horizontal values and FS-03 §8.2 has a row for each."),
        };

        /// <summary>
        /// Where a text or a number stands that states no alignment: turned it is the angle that decides, and the
        /// two exact right angles go the other way than the slants beside them (measured, §8.2).
        /// </summary>
        /// <param name="angle"><see cref="CellAlignment.AngleDegrees"/>: <see langword="null"/> for stacked text.</param>
        /// <param name="upright">The edge of an upright one.</param>
        private static ContentEdge GeneralEdge(int? angle, ContentEdge upright) => angle switch
        {
            null => ContentEdge.Center,
            0 => upright,
            90 => ContentEdge.Right,
            -90 => ContentEdge.Left,
            > 0 => ContentEdge.Left,
            _ => ContentEdge.Right,
        };
    }

    /// <summary>
    /// FS-02 §17's <c>advance</c> delegate for one cell: the shaped advance of one character in the
    /// cell font at its size, measured without recording anything and remembered per character.
    /// </summary>
    /// <remarks>
    /// Shaped rather than read off <c>hmtx</c>, because §8.1's <c>adv(char)</c> is the width the
    /// character would draw at — for a character the cell font does not cover, that is the fallback
    /// face's advance, which only the shaping pipeline knows. A one-character run has no neighbour
    /// to kern with or ligate against, so for a covered character the two readings agree.
    /// </remarks>
    private sealed class CellAdvances
    {
        private readonly PrintedText _text;
        private readonly CellFont _font;
        private readonly uint? _colorOverride;
        private readonly Dictionary<(char Character, NumberKey SizePt), double> _measured = [];

        internal CellAdvances(PrintedText text, CellFont font, uint? colorOverride)
        {
            _text = text;
            _font = font;
            _colorOverride = colorOverride;
        }

        /// <summary>What the tabs of a line take of its room (<see cref="PrintedText.HiddenPt"/>).</summary>
        internal double HiddenPt(IReadOnlyList<StyledRun> runs) => _text.HiddenPt(runs);

        /// <summary>The advance at the cell font's own size — FS-02 §17's <c>adv(char)</c>.</summary>
        internal double Of(char character) => Of(character, _font.SizePt);

        /// <summary>
        /// The advance at a stated size — §8.7's probes, which reshape rather than scale.
        /// </summary>
        /// <remarks>
        /// A skip is a pen movement of one character's advance (FS-02 §17), so it shrinks with the
        /// text around it; measuring it at the probe's size rather than scaling the natural one is
        /// the same refusal to assume linearity that §8.7 step 2 makes about the glyphs. Memoised on
        /// the pair, so the twenty-odd sizes one cell probes cost one shaping each per character
        /// and nothing on a page whose cells carry no skip.
        /// </remarks>
        internal double Of(char character, double sizePt)
        {
            if (!_measured.TryGetValue((character, sizePt), out double advance))
            {
                advance = _text.WidthPt([CellFonts.Run(character.ToString(), _font with { SizePt = sizePt }, _colorOverride, props: null)]);
                _measured.Add((character, sizePt), advance);
            }

            return advance;
        }
    }

    /// <summary>
    /// The display divided the way FS-06 §6 shapes it: one segment of styled runs per stretch of
    /// text, and the skips between them as pen movements with no glyphs (FS-02 §17 "Skip").
    /// </summary>
    private sealed class Pieces
    {
        /// <summary>The <see cref="Piece.Skip"/> of a piece that is a text segment and not a skip.</summary>
        /// <remarks>Never read: <see cref="Piece.Segment"/> tells the two apart before anyone asks.</remarks>
        private const char NoSkip = '\0';

        private readonly List<List<Piece>> _lines;
        private readonly List<StyledRun?> _feeds;
        private readonly CellAdvances _advances;
        private readonly double _sizePt;
        private List<CellLine>? _written;

        private Pieces(
            List<List<Piece>> lines,
            List<StyledRun?> feeds,
            IReadOnlyList<IReadOnlyList<StyledRun>> segments,
            IReadOnlyList<IReadOnlyList<RunDecoration>> decorations,
            CellAdvances advances,
            double sizePt,
            bool softBreakTaken)
        {
            _lines = lines;
            _feeds = feeds;
            Segments = segments;
            Decorations = decorations;
            _advances = advances;
            _sizePt = sizePt;
            SoftBreakTaken = softBreakTaken;

            foreach (IReadOnlyList<RunDecoration> segment in decorations)
            {
                foreach (RunDecoration decoration in segment)
                {
                    Decorated |= decoration.Draws;
                }
            }
        }

        /// <summary>
        /// Every line's text segments, flattened and in order — what <see cref="TextShaper.ShapeCell"/>
        /// is handed, in <b>one</b> call, so FS-06 §6.7's per-cell entries are recorded once for a
        /// cell however many lines §8.5 divided it into.
        /// </summary>
        internal IReadOnlyList<IReadOnlyList<StyledRun>> Segments { get; }

        /// <summary>
        /// What each segment's runs ask FS-06 §8 to draw over them — index-aligned with
        /// <see cref="Segments"/>, and inside a segment with that segment's own runs.
        /// </summary>
        /// <remarks>
        /// The alignment is <c>TextDecorator</c>'s stated contract ("one entry per styled run,
        /// including runs that shaped to nothing") and is checked at that boundary. It is built from
        /// the division's own source indices rather than re-derived from the slices: §8.5 cuts a
        /// rich run across lines and a slice carries no trace of the run it came from, and two runs
        /// that differ only in their <c>strike</c> are the same <see cref="StyledRun"/> — see
        /// <see cref="CellLines.Lines(IReadOnlyList{StyledRun}, LineFill?, LineShare, out bool, out List{List{int}})"/>.
        /// </remarks>
        internal IReadOnlyList<IReadOnlyList<RunDecoration>> Decorations { get; }

        /// <summary>
        /// Whether any run of any segment asks for a rule — what decides whether FS-06 §8 is asked
        /// at all (<see cref="Paint"/>).
        /// </summary>
        internal bool Decorated { get; }

        /// <summary>How many lines §8.5 divided the display into — never fewer than one.</summary>
        internal int LineCount => _lines.Count;

        /// <summary>What each line is written in, in order. Built once: it is asked for line by line.</summary>
        internal List<CellLine> Lines() => _written ??=
        [
            .. _lines.Select((line, index) => new CellLine(
                [.. line.Where(static piece => piece.Segment >= 0).SelectMany(piece => Segments[piece.Segment])],
                _feeds[index])),
        ];

        /// <summary>
        /// Whether §8.5 step 2's fill divided one of step 1's segments into more than one line —
        /// the first arm of the section's own test for a cell that <b>needed</b> a soft break.
        /// </summary>
        /// <remarks>
        /// Not <c>LineCount > 1</c>, which is also true of a cell step 1 divided at an LF. The flag comes back from the
        /// division itself.
        /// </remarks>
        internal bool SoftBreakTaken { get; }

        /// <summary>
        /// The characters the page draws, in order — every line's runs concatenated.
        /// </summary>
        /// <remarks>
        /// What the drawn text <em>is</em>, and so the string FS-06 §12's dictionary-script question
        /// is asked of: the LFs step 1 dropped are gone (they are breaks, not characters to shape)
        /// and a display's literals are in, which is right on both counts — a break class is a
        /// property of the characters the fill was run over, and §8.5's closing paragraph asks about
        /// "a cell … whose text carries an <c>SA</c>-derived character", not about its value.
        /// </remarks>
        internal string Text() => string.Concat(Segments.SelectMany(static segment => segment).Select(static run => run.Text));

        /// <summary>Text as the page shows it: a line feed ends a line in a cell that wraps, and is like a tab in another.</summary>
        private static string Drawn(string text, bool feeds) => feeds ? text : text.Replace(CellLines.HardBreak, CellLines.Tab);

        /// <summary>The runs of a line as they are printed: with a hyphen for each soft one.</summary>
        private static List<StyledRun> Printed(List<StyledRun> line) =>
            line.Exists(static run => run.Text.Contains(CellLines.SoftHyphen, StringComparison.Ordinal))
                ? [.. line.Select(static run => run with { Text = run.Text.Replace(CellLines.SoftHyphen, '-') })]
                : line;

        /// <summary>Divides a display into lines, and each line into pieces.</summary>
        /// <remarks>
        /// <para>
        /// FS-02 §12 rule 3's re-application of rich runs happens here and only for the display it
        /// names: one <see cref="OutText"/> that is exactly the runs' concatenation. Anything else
        /// — literals around the <c>@</c>, a skip, a fill's copies — is the cell font's.
        /// </para>
        /// <para>
        /// §8.5 then divides each text piece's runs — at their hard breaks (step 1), and, for a cell
        /// <see cref="WrapApplies"/> answered for, into as many lines as the width takes (step 2's
        /// greedy fill). Both through <see cref="CellLines"/>, which is why the division is made
        /// after the runs are built and not over the display's strings: a rich run spanning a break
        /// has to keep its own face on both sides. What is filled is one text: the caller has put a blank in the
        /// place of every skip of a cell that wraps. A skip that is left belongs to the line it was reached on.
        /// </para>
        /// <para>
        /// <b>The fill runs at the cell font's own size, before §8.7 has chosen one.</b> The two
        /// sections meet on one cell only — <c>shrinkToFit="1"</c> with <c>wrapText="0"</c> under a
        /// <c>justify</c> or <c>distributed</c> alignment, which is §8.7's precondition met and
        /// §8.5's trigger fired — and the order composes without either section moving: the fill
        /// leaves every line inside <c>wIn − indentPt</c>, so §8.7 step 1's "if widest ≤ wIn −
        /// indent + EPS → done" exits at the natural size and nothing is shrunk. The exception is
        /// the one line a fill cannot narrow, a single break-unit wider than the box, and shrinking
        /// the cell until <em>that</em> fits is what §8.7 says to do with it.
        /// </para>
        /// </remarks>
        internal static Pieces Of(
            IReadOnlyList<OutSegment> segments,
            ModelValue value,
            CellDisplay display,
            CellFont font,
            CellAdvances advances,
            LineFill? fill,
            bool feeds,
            FillGap? gap = null)
        {
            List<List<Piece>> lines = [];
            List<StyledRun?> ends = [];
            List<Piece> current = [];
            List<IReadOnlyList<StyledRun>> texts = [];
            List<IReadOnlyList<RunDecoration>> decorations = [];
            bool softBreakTaken = false;

            RichText? rich = RichRuns(segments, value, display);

            for (int at = 0; at < segments.Count; at++)
            {
                if (gap is FillGap behind && at == behind.Before)
                {
                    current.Add(new Piece(-1, NoSkip, behind.WidthPt));
                }

                OutSegment segment = segments[at];
                switch (segment)
                {
                    case OutText outText:
                        IReadOnlyList<StyledRun> runs = rich is null
                            ? [CellFonts.Run(Drawn(outText.Text, feeds), font, display.ColorOverride, props: null)]
                            : [.. rich.Runs.Select(run => CellFonts.Run(Drawn(run.Text, feeds), font, display.ColorOverride, run.Props))];

                        // FS-06 §8's half of the same runs, from the same overrides and in the same
                        // order, so that a slice's source index addresses both alike.
                        IReadOnlyList<RunDecoration> asked = rich is null
                            ? [CellFonts.Decoration(font, props: null)]
                            : [.. rich.Runs.Select(run => CellFonts.Decoration(font, run.Props))];

                        List<List<StyledRun>> divided = CellLines.Lines(
                            runs, fill, LineShare.None, out bool broke, out List<List<int>> sources, out List<StyledRun?> fed);
                        softBreakTaken |= broke;
                        for (int line = 0; line < divided.Count; line++)
                        {
                            if (line > 0)
                            {
                                lines.Add(current);
                                ends.Add(fed[line - 1]);
                                current = [];
                            }

                            // A line the division left with no runs — text opening with a break, or
                            // two adjacent ones — contributes no segment: there is nothing to shape,
                            // and the line's existence is carried by the entry in `lines`.
                            if (divided[line].Count > 0)
                            {
                                // What a tab takes stands behind the run it is in (measured), so such a run ends a piece.
                                List<StyledRun> written = Printed(divided[line]);
                                for (int first = 0; first < written.Count;)
                                {
                                    int end = first + 1;
                                    while (end < written.Count && !written[end - 1].Text.Contains(CellLines.Tab, StringComparison.Ordinal))
                                    {
                                        end++;
                                    }

                                    IReadOnlyList<StyledRun> printed = PrintedText.TabsApart(written[first..end], out IReadOnlyList<int> cut);
                                    List<int> origins = sources[line][first..end];
                                    current.Add(new Piece(texts.Count, NoSkip));
                                    texts.Add(printed);
                                    decorations.Add([.. cut.Select(from => asked[origins[from]])]);
                                    double hiddenPt = advances.HiddenPt(printed);
                                    if (hiddenPt > 0.0)
                                    {
                                        current.Add(new Piece(-1, NoSkip, hiddenPt));
                                    }

                                    first = end;
                                }
                            }
                        }

                        break;

                    case OutSkip skip:
                        // The character, and deliberately not its advance: that depends on the size
                        // §8.7 has not chosen yet. See Piece's remarks.
                        current.Add(new Piece(-1, skip.Ch));
                        break;

                    case OutFill:
                        throw new InvalidOperationException("A fill is resolved before the display is divided into pieces (FS-02 §17).");

                    default:
                        throw new InvalidOperationException(
                            $"FS-02 §1 defines three segment kinds and {segment.GetType().Name} is not one of them.");
                }
            }

            lines.Add(current);
            ends.Add(null);
            return new Pieces(lines, ends, texts, decorations, advances, font.SizePt, softBreakTaken);
        }

        /// <summary>
        /// <see cref="Segments"/> with every run's size scaled — what §8.7's chosen size is shaped
        /// from.
        /// </summary>
        /// <param name="scale">The ratio of the drawn size to the cell font's, <b>1</b> for no shrink.</param>
        /// <returns>The segments to shape.</returns>
        /// <remarks>
        /// Every run scales, including a rich run that states its own <c>sz</c>: §8.7 shrinks the
        /// cell's text, and a run left at its stated size would be the one part of a shrunk cell
        /// that still overflowed. A scale of exactly 1 returns the segments themselves, so the cells
        /// that are not shrink-to-fit — every cell of an ordinary sheet — allocate nothing for it.
        /// </remarks>
        internal IReadOnlyList<IReadOnlyList<StyledRun>> SegmentsAt(double scale) =>
            scale == 1.0
                ? Segments
                : [.. Segments.Select(segment =>
                    (IReadOnlyList<StyledRun>)[.. segment.Select(run => run with { SizePt = run.SizePt * scale })])];

        /// <summary>One line's advance width: its shaped segments plus its skips.</summary>
        /// <param name="shaped">The cell as FS-06 shaped it, one entry per <see cref="Segments"/> member.</param>
        /// <param name="line">The line's index, below <see cref="LineCount"/>.</param>
        /// <param name="sizePt">The size the cell is drawn at — §8.7's, or the cell font's.</param>
        /// <returns>The advance width, in points; zero for a line the division left empty.</returns>
        /// <remarks>
        /// <paramref name="sizePt"/> reaches only the skips: the shaped segments were already shaped
        /// at that size by <see cref="SegmentsAt"/>, and asking them again would be measuring the
        /// same thing twice. It is <see cref="SkipWidth"/> that makes this the same arithmetic
        /// <see cref="WidestAt"/> searched with.
        /// </remarks>
        internal double Width(ShapedCell shaped, int line, double sizePt)
        {
            double width = 0.0;
            foreach (Piece piece in _lines[line])
            {
                width += piece.Segment < 0 ? SkipWidth(piece, sizePt) : shaped.Lines[piece.Segment].AdvancePt;
            }

            return width;
        }

        /// <summary>The advance of the spaces one line of text from left to right ends in.</summary>
        /// <param name="shaped">The cell as FS-06 shaped it, one entry per <see cref="Segments"/> member.</param>
        /// <param name="line">The line's index, below <see cref="LineCount"/>.</param>
        /// <returns>The advance, in points; zero for a line that ends in anything else.</returns>
        internal double HangingSpaces(ShapedCell shaped, int line)
        {
            if (_lines[line] is not [.., { Segment: >= 0 } last])
            {
                return 0.0;
            }

            double width = 0.0;
            foreach (IrTextOp op in shaped.Lines[last.Segment].Ops.Reverse())
            {
                int spaces = op.Unicode.Length - op.Unicode.TrimEnd(' ').Length;
                if (op.Dir != IrTextDirection.Ltr || spaces == 0)
                {
                    break;
                }

                width += op.Glyphs.TakeLast(spaces).Sum(static glyph => glyph.AdvPt);
                if (spaces < op.Unicode.Length)
                {
                    break;
                }
            }

            return width;
        }

        /// <summary>The advance of the hyphen one line of text from left to right ends in, spaces behind it or not.</summary>
        /// <param name="shaped">The cell as FS-06 shaped it, one entry per <see cref="Segments"/> member.</param>
        /// <param name="line">The line's index, below <see cref="LineCount"/>.</param>
        /// <returns>The advance, in points; zero for a line that ends in anything else, or is a hyphen alone.</returns>
        internal double HangingHyphen(ShapedCell shaped, int line)
        {
            if (_lines[line] is not [.., { Segment: >= 0 } last])
            {
                return 0.0;
            }

            IReadOnlyList<IrTextOp> ops = shaped.Lines[last.Segment].Ops;
            for (int index = ops.Count - 1; index >= 0 && ops[index].Dir == IrTextDirection.Ltr; index--)
            {
                string text = ops[index].Unicode.TrimEnd(' ');
                if (text.Length > 0)
                {
                    int behind = ops[index].Unicode.Length - text.Length;
                    return text[^1] == '-' && (text.Length > 1 || index > 0) && ops[index].Glyphs.Count > behind
                        ? ops[index].Glyphs[^(behind + 1)].AdvPt
                        : 0.0;
                }
            }

            return 0.0;
        }

        /// <summary>Widens the gaps between the words of the lines that are justified or distributed (§8.2), all at once.</summary>
        /// <param name="shaped">The cell as FS-06 shaped it.</param>
        /// <param name="spread">Which lines are: every one, or all but the last of a paragraph and the last that is drawn.</param>
        /// <param name="roomPt">How long they are to be.</param>
        /// <param name="countsTheEnd">Whether the spaces a line was divided at belong to it, so that its last word ends before the edge.</param>
        /// <param name="widths">How long each drawn line is; told the new length.</param>
        /// <param name="stretched">Told which segments were widened.</param>
        /// <returns>The cell with those lines.</returns>
        internal ShapedCell Stretch(
            ShapedCell shaped, Spread spread, double roomPt, bool countsTheEnd, double[] widths, HashSet<int> stretched)
        {
            Dictionary<int, (double EachPt, bool AtTheEnd)> wider = [];
            for (int line = 0; line < widths.Length; line++)
            {
                if (spread == Spread.Justify && (line == widths.Length - 1 || _feeds[line] is not null))
                {
                    continue;
                }

                // Each gap by the same, however many spaces stand in it, and none at the end of a line: those hang over it.
                int[] segments = [.. _lines[line].Where(static piece => piece.Segment >= 0).Select(static piece => piece.Segment)];
                bool AtTheEnd(int segment) => segment != segments[^1];
                int gaps = segments.Sum(segment => shaped.Lines[segment].GapCount(AtTheEnd(segment)));
                double freePt = roomPt - widths[line];
                if (gaps == 0 || !(freePt > 0.0))
                {
                    continue;
                }

                double eachPt = countsTheEnd
                    ? Math.Max(0.0, freePt - HangingSpaces(shaped, line)) / segments.Sum(segment => shaped.Lines[segment].GapCount(atTheEnd: true))
                    : freePt / gaps;
                widths[line] = roomPt;
                foreach (int segment in segments)
                {
                    wider.Add(segment, (eachPt, AtTheEnd(segment)));
                    stretched.Add(segment);
                }
            }

            return wider.Count == 0
                ? shaped
                : shaped.WithLines((segment, line) => wider.TryGetValue(segment, out (double EachPt, bool AtTheEnd) by) ? line.WithWiderGaps(by.EachPt, by.AtTheEnd) : line);
        }

        /// <summary>The length of as many of a line's first letters as have room, in points.</summary>
        /// <param name="shaped">The cell as FS-06 shaped it.</param>
        /// <param name="line">The line's index, below <see cref="LineCount"/>.</param>
        /// <param name="sizePt">The size the cell is drawn at.</param>
        /// <param name="roomPt">The room.</param>
        /// <returns>The length.</returns>
        internal double LengthWithin(ShapedCell shaped, int line, double sizePt, double roomPt)
        {
            double length = 0.0;
            foreach (double advance in _lines[line].SelectMany(piece => piece.Segment < 0
                ? [SkipWidth(piece, sizePt)]
                : shaped.Lines[piece.Segment].Ops.SelectMany(static op => op.Glyphs).Select(static glyph => glyph.AdvPt)))
            {
                if (length + advance > roomPt)
                {
                    break;
                }

                length += advance;
            }

            return length;
        }

        /// <summary>
        /// How much of one line's advance is FS-02 §17 skips rather than text — what
        /// <see cref="Width"/> would not have spent if the display had none.
        /// </summary>
        /// <param name="line">The line's index, below <see cref="LineCount"/>.</param>
        /// <param name="sizePt">The size the cell is drawn at — §8.7's, or the cell font's.</param>
        /// <returns>The skips' advance, in points; zero for a line no skip was reached on.</returns>
        /// <remarks>
        /// Of a repeated text these are its line feeds, which draw nothing: the next copy begins as though they were not there
        /// (measured). <see cref="SkipWidth"/>'s arithmetic, so <c>Width − SkipsWidth</c> is exactly the line's shaped text.
        /// </remarks>
        internal double SkipsWidth(int line, double sizePt)
        {
            double width = 0.0;
            foreach (Piece piece in _lines[line])
            {
                if (piece.Segment < 0)
                {
                    width += SkipWidth(piece, sizePt);
                }
            }

            return width;
        }

        /// <summary>
        /// The widest line's advance when the whole display is reshaped at a stated size — §8.7's
        /// probe, and FS-02 §17 rule 2's <c>W</c> at the natural size.
        /// </summary>
        /// <param name="sizePt">The size to measure at, in points.</param>
        /// <param name="measure">One segment's advance width — <see cref="TextShaper.Measure"/> bound to the cell.</param>
        /// <returns>The widest line's advance, in points; zero for a display with no lines that draw.</returns>
        /// <remarks>
        /// <para>
        /// Reshaped and not scaled, per §8.7 step 2: every segment is measured again at the probe's
        /// size and every skip asked for again at it. The measurement is bounded by the display and
        /// not by the search — one probe walks the cell's segments once — so §8.7's twenty probes
        /// cost twenty walks of one cell's text and nothing more.
        /// </para>
        /// <para>
        /// <b>The skip is <see cref="SkipWidth"/>'s, which is what <see cref="Width"/> and
        /// <see cref="Place"/> spend too.</b> A search that measured a skip at one size while the
        /// page drew it at another would converge on a size whose line the page then draws wider —
        /// and <see cref="ShrinkFitResult.Fits"/>, measured through this very method, would say the
        /// block fitted. That is the defect this shape exists to make unstateable.
        /// </para>
        /// </remarks>
        internal double WidestAt(double sizePt, Func<IReadOnlyList<StyledRun>, double> measure)
        {
            ArgumentNullException.ThrowIfNull(measure);

            double widest = 0.0;
            foreach (List<Piece> line in _lines)
            {
                double width = 0.0;
                foreach (Piece piece in line)
                {
                    width += piece.Segment < 0
                        ? SkipWidth(piece, sizePt)
                        : measure(Scaled(Segments[piece.Segment], sizePt / _sizePt));
                }

                widest = Math.Max(widest, width);
            }

            return widest;
        }

        /// <summary>How many characters a line has; a skip counts as one.</summary>
        internal int Length(int line) =>
            _lines[line].Sum(piece => piece.Segment < 0 ? 1 : Segments[piece.Segment].Sum(static run => run.Text.Length));

        /// <summary>The advance width of the first characters of a line, at the size it is drawn at.</summary>
        internal double WidthOf(int line, int characters, double sizePt, Func<IReadOnlyList<StyledRun>, double> measure)
        {
            double width = 0.0;
            int left = characters;
            foreach (Piece piece in _lines[line].TakeWhile(_ => left > 0))
            {
                if (piece.Segment < 0)
                {
                    width += SkipWidth(piece, sizePt);
                    left--;
                    continue;
                }

                List<StyledRun> runs = [];
                foreach (StyledRun run in Scaled(Segments[piece.Segment], sizePt / _sizePt).TakeWhile(_ => left > 0))
                {
                    runs.Add(run with { Text = OneLineText.Start(run.Text, left) });
                    left -= run.Text.Length;
                }

                width += measure(runs);
            }

            return width;
        }

        /// <summary>
        /// Places one copy of one line with its pen starting at <paramref name="startX"/> on
        /// <paramref name="baseline"/>: the pen position each shaped segment's predecessors and the
        /// skips between them leave it at, which is the offset <see cref="ShapedLine"/>'s remarks say
        /// its ops are translated by.
        /// </summary>
        /// <param name="shaped">The cell as FS-06 shaped it.</param>
        /// <param name="line">The line's index, below <see cref="LineCount"/>.</param>
        /// <param name="startX">Where §8.2 put this copy's left edge.</param>
        /// <param name="baseline">The line's baseline (§8.3).</param>
        /// <param name="sizePt">The size the cell is drawn at — §8.7's, or the cell font's.</param>
        /// <param name="into">The placements, appended in paint order.</param>
        /// <remarks>
        /// <b>Positions rather than ops</b>, because FS-06 §8's rules cannot be built until every
        /// position is known: the accounting kinds' span is stated in the segment's own coordinates,
        /// and the decorator is asked once for the whole cell so that its feature entry counts the
        /// cell once. <see cref="Paint"/> is where the translation and the rules happen; this says
        /// where.
        /// </remarks>
        internal void Place(
            ShapedCell shaped,
            int line,
            double startX,
            double baseline,
            double sizePt,
            List<SegmentPlacement> into)
        {
            double pen = startX;
            foreach (Piece piece in _lines[line])
            {
                if (piece.Segment < 0)
                {
                    pen += SkipWidth(piece, sizePt);
                    continue;
                }

                into.Add(new SegmentPlacement(piece.Segment, pen, baseline));
                pen += shaped.Lines[piece.Segment].AdvancePt;
            }
        }

        /// <summary>One segment's runs at a scaled size, or the runs themselves at scale 1.</summary>
        private static IReadOnlyList<StyledRun> Scaled(IReadOnlyList<StyledRun> runs, double scale) =>
            scale == 1.0 ? runs : [.. runs.Select(run => run with { SizePt = run.SizePt * scale })];

        /// <summary>
        /// FS-02 §17's skip, in points, at the size the cell is being measured or drawn at — the one
        /// expression <see cref="Width"/>, <see cref="WidestAt"/> and <see cref="Place"/> all spend.
        /// </summary>
        /// <param name="piece">A skip piece.</param>
        /// <param name="sizePt">The size in question.</param>
        /// <returns>The advance the pen moves by.</returns>
        /// <remarks>
        /// <para>
        /// <b>One expression on purpose, and it is the fix for a real defect.</b> A skip is a pen
        /// movement of one character's advance, so it shrinks with the text around it — which means
        /// its width is a function of the drawn size and cannot be captured when the display is
        /// divided, because §8.7 has not chosen that size yet. Holding a frozen natural-size width
        /// beside a size-aware probe is exactly what let §8.7's search converge on a size the page
        /// then drew wider: a shrink-to-fit cell under an accounting-style code (a trailing
        /// <c>_x</c>) lost about half its digits off the left of the box, and
        /// <see cref="ShrinkFitResult.Fits"/> — measured through <see cref="WidestAt"/> — still said
        /// the block fitted, so no <b>W3011</b> was raised and <c>F-LAY-shrink</c> was reported
        /// <c>rendered</c>. <c>CellContentLayoutTests</c>'
        /// <c>A_shrink_to_fit_cell_whose_code_carries_a_skip_is_drawn_inside_its_box</c> is that
        /// case, and it fails if the two arithmetics are ever separated again.
        /// </para>
        /// <para>
        /// Free for the cells that are not shrunk: <see cref="CellAdvances"/> memoises on
        /// <c>(character, size)</c> and the size there is the cell font's own, so the lookup is the
        /// one FS-02 §17's fill and hash rules already made.
        /// </para>
        /// </remarks>
        private double SkipWidth(Piece piece, double sizePt) =>
            piece.Skip == NoSkip ? piece.GapPt * sizePt / _sizePt : _advances.Of(piece.Skip, sizePt);

        /// <summary>
        /// One piece of a line: a text segment's index, or −1 with the character an FS-02 §17 skip
        /// moves the pen by.
        /// </summary>
        /// <remarks>
        /// The skip's <em>advance</em> is deliberately absent. It is a function of the size the cell
        /// is drawn at, and §8.7 chooses that after the display has been divided, so a width
        /// captured here would be the one size a shrunk cell is not drawn at — see
        /// <see cref="SkipWidth"/>.
        /// </remarks>
        /// <param name="Segment">The text segment's index, or −1.</param>
        /// <param name="Skip">The skip's character; <see cref="NoSkip"/> for text and for a gap.</param>
        /// <param name="GapPt">What a fill left over (<see cref="FillGap"/>) or tabs take, at the cell font's own size.</param>
        private readonly record struct Piece(int Segment, char Skip, double GapPt = 0.0);
    }
}
