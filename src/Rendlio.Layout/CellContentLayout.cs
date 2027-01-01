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
    CfTextLook? Look = null);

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
/// This is §3.2 step 3's "line count from §8.5 at the cell's inner width", published here because
/// the pass that lays the lines out is the only thing that knows it; <see cref="AutoHeightCells"/>
/// multiplies it by the line height rather than re-deriving the division.
/// <para>
/// <b>For a stacked cell it is the cluster count</b>, which is the same quantity §8.6's stacked
/// paragraph counts the row's need in: "row auto-height need = <c>clusters × lineHeight</c>", beside
/// §8.3's own "<c>lines × lineHeightPt</c>". So a consumer multiplying this by the cell's line height
/// gets the right answer for both, and <see cref="StackedHeightPt"/> is the same number stated
/// directly.
/// </para>
/// </param>
/// <param name="RotatedHeightPt">
/// §8.6 step 2's <c>h′</c> for a cell that states an angled <c>@textRotation</c>, or
/// <see langword="null"/> for one that does not — §3.2 step 3's other reading of <c>contentH</c>,
/// "for rotated text the rotated bounding-box height h′ from §8.6".
/// </param>
/// <remarks>
/// <see cref="RotatedHeightPt"/> is what this pass got out of
/// <see cref="RotatedBlock.ContentHeightPt"/>, and is not the route §3.2 takes: row heights are
/// settled before pagination and this record is produced per page, after it. That method is the
/// seam; this is the same number where a consumer of the page pass can reach it, so a test can hold
/// the two together over a committed workbook.
/// </remarks>
/// <param name="StackedHeightPt">
/// §8.6's stacked branch: <c>clusters × lineHeight</c> for a cell that states
/// <c>@textRotation="255"</c>, or <see langword="null"/> for one that does not — §3.2 step 3's
/// content height for a stacked cell, published on the same terms as
/// <see cref="RotatedHeightPt"/> and never both with it (255 is not an angle).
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
    double? RotatedHeightPt,
    double? StackedHeightPt,
    CellReach? Reach = null,
    int? AcrossTo = null)
{
    /// <summary>What each line is written in, for a cell that is measured to fit its row; empty for one that is drawn.</summary>
    internal IReadOnlyList<CellLine> Lines { get; init; } = [];

    /// <summary>Where a display begins that its format fills the cell with; <see langword="null"/> for every other one.</summary>
    internal double? FilledFromPt { get; init; }

    /// <summary>Whether §8.7 made the text smaller than its font, so that it fits the cell.</summary>
    internal bool Shrunk { get; init; }

    /// <summary>
    /// For a turned cell that is measured to fit its row: whether what it holds has room in the height of the row, a number
    /// without becoming hashes and a text without being divided in Excel.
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
/// <b>§8.6's angled arm is whole, step 5 included.</b> Step 1 divides an angled cell on hard breaks
/// alone (the soft fill is suppressed — <see cref="WrapApplies"/>); <see cref="RotatedBlock"/> gives
/// step 2's <c>w′</c>/<c>h′</c> and step 3's transform; <see cref="CellContent.RotatedHeightPt"/>
/// carries step 4's half of §3.2; and step 5 flattens each of the cell's runs to a <c>fillPath</c>
/// whose points are the run's glyph outlines through that transform (<see cref="RotatedRuns"/>),
/// because the IR carries none (FS-08 §3.2). The outlines are FS-06 §13's
/// (<see cref="Rendlio.Text.GlyphOutlineSource"/>, reached once per font id through
/// <see cref="CellFonts.OutlinesOf"/>) and none is derived here: neither parsing font tables nor
/// rasterizing is this module's (FS-00 §3 R1, FS-00 §4). An angled cell that was flattened records
/// <c>F-LAY-rotation</c> <c>Rendered</c>, and the sheet it is on owes <b>W3017</b> once with the
/// count of the runs it outlined — the cadence is <see cref="RotatedRunLedger"/>'s, because this
/// pass runs per page and that row is worded over the sheet.
/// </para>
/// <para>
/// <b>The stacked value 255 and FS-06 §8's decorations are here.</b> Both were sibling seams until
/// RE-639 and both are now closed against the FS-06 front's own routines, never a second
/// implementation of them (FS-00 §3 R1, and the reason <see cref="LineBreaker"/> is consumed rather
/// than re-derived):
/// <list type="bullet">
/// <item><description><b>§8.6's stacked paragraph</b> — <see cref="Stacked"/> asks
/// <see cref="TextShaper.ShapeVertical"/> for FS-06 §9's stack (UAX&#160;#29 clusters, each shaped in
/// isolation, one <c>text</c> op per cluster at pitch <c>lineHeightPt</c>) and places the column it
/// comes back as by §8.2 and §8.3, exactly as a block of lines is placed. No cluster is cut and no
/// baseline is computed here.</description></item>
/// <item><description><b>FS-06 §8's underline and strikethrough</b> — <see cref="Paint"/> hands the
/// shaped segments and what each of their runs asked for
/// (<see cref="CellFonts.Decoration"/>) to <c>TextDecorator</c>, which returns the run's <c>text</c>
/// ops followed by its rules. The geometry table, its two OPEN-5 constants and the paint order are
/// that type's; what this pass computes is the two inputs FS-06 §8 says are FS-03's — the run
/// positions, and the accounting kinds' content span (<see cref="ContentSpanOf"/>).</description></item>
/// </list>
/// Neither records a feature entry from here. <c>F-TXT-vertical</c> is written by
/// <see cref="TextShaper.ShapeVertical"/> and <c>F-TXT-underline</c>/<c>F-TXT-strike</c> by
/// <c>TextDecorator</c>, each once per cell at the moment it drew; a second entry at the same
/// location would count the cell twice under FS-09 §6's aggregation. What is this section's is
/// <c>F-LAY-stacked</c>, and it is recorded here.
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
/// <b>Lines and rules of a turned block.</b> Step 3 anchors the <em>box</em> "per §8.2/§8.3 alignment
/// (box, not baseline)". A shorter line inside a multi-line block stands by §8.2's own edge rule against
/// the block's own width, which is what the cell-local placement above already expresses relative to the
/// block's leftmost extreme; at a right angle it is the vertical alignment that runs along the lines and
/// sets them (both measured). Neither this section nor FS-06 §8 says what an underline or a
/// strikethrough does to an angled run — FS-03 <b>OPEN-45</b>, implemented as the rule turning with the
/// block: its rect's four corners go through step 3's transform and it becomes the fourth
/// <c>fillPath</c> that row names. That reading is recorded in the FS with the probe that would close it;
/// it is not a guess at Excel (CONTRIBUTING.md's first hard rule).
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
/// divided or was asked to wrap, <c>F-LAY-shrink</c> for a cell §8.7 sized, <c>F-LAY-spill</c> for a
/// cell whose text §8.8 let run into a neighbour, <c>F-LAY-rotation</c> <c>rendered</c> for an
/// angled cell §8.6 step 5 flattened, and the three deviations
/// this pass decides: <c>F-LAY-halign-justify</c> <c>approximated</c> with <b>W3010</b> for each
/// axis that took its M4 fallback, <c>F-LAY-rotation</c> <c>unsupported</c> for an angled cell whose
/// face carries no outlines, and <c>F-LAY-shrink</c> <c>approximated</c> with <b>W3011</b>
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
/// two records whose cadence was noticed first. <b>Five records are asked a question of their own</b>
/// — the ones whose trigger or status reads what the page handed the drawing rather than what the
/// cell states. Three read this drawing's box, which OPEN-43's rect can make differ between two
/// drawings of one anchor cell: §8.7's floor, §8.5's forced spill and §8.5's
/// dictionary break. Two read the page <em>segment</em>, which §6.1's repeated title columns can make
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
internal sealed class CellContentLayout
{
    /// <summary>
    /// The detail every <c>F-LAY-halign-justify</c> <c>approximated</c> occurrence carries. One
    /// wording for the conversion — FS-09 §6 keeps the first non-null detail per aggregate.
    /// </summary>
    internal const string JustifyApproximatedDetail =
        "Justified and distributed alignment are not drawn yet: horizontally the cell is left-aligned and "
        + "vertically top-aligned. The W3010 warnings name each alignment that was replaced.";

    /// <summary>The detail of the entry a cell with a tab in its text has.</summary>
    internal const string TabDetail =
        "Excel prints the sign of a missing character where a cell's text holds a tab, over the letter that follows. "
        + "The page has the text without it, at the same place.";

    /// <summary>The detail of the entry a cell with an accounting underline has.</summary>
    internal const string AccountingUnderlineDetail =
        "Excel lifts a value with an accounting underline, by about 3 pt at a size of 11 pt, and draws the line clear below "
        + "its letters. Here the value is not lifted, and the line stands nearer to it.";

    /// <summary>W3010's <c>{fallback}</c> for a horizontal justify or distributed (§8.2).</summary>
    internal const string HorizontalFallback = "left";

    /// <summary>W3010's <c>{fallback}</c> for a vertical justify or distributed (§8.3).</summary>
    internal const string VerticalFallback = "top";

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

    /// <summary>
    /// The detail every <c>F-LAY-stacked</c> <c>approximated</c> occurrence carries — a stacked cell
    /// whose rich runs FS-06 §9 has no place for.
    /// </summary>
    /// <remarks>
    /// No warning code beside it: FS-03 §16's table has no row for a stacked cell and FS-00 §15
    /// rule 2 bans inventing one, so the occurrence is the whole of what FS-00 §3 R2 asks for. It
    /// names the section that would move rather than this module, because the missing thing is a
    /// baseline formula: §9's is a function of one <c>sizePt</c> and one <c>Ascent</c>, and a stack
    /// of two sizes has none the FS states.
    /// </remarks>
    internal const string StackedRichTextApproximatedDetail =
        "Vertically stacked text (alignment/@textRotation=\"255\") is drawn in the cell's font, and runs of this "
        + "cell's text state a font, size, colour, superscript or subscript, underline or strike of their own, "
        + "which was not applied. Where Excel places such runs in a stack is not measured yet.";

    /// <summary>The detail every <c>F-LAY-spill</c> <c>approximated</c> occurrence carries.</summary>
    /// <remarks>
    /// One sentence for its two causes, because the report keeps one detail for an id and a status (FS-09 §6). No warning
    /// code beside it: FS-03's §16 table has no row for either and FS-00 §15 rule 2 bans inventing one.
    /// </remarks>
    internal const string SpillApproximatedDetail =
        "This text is wider than its column and may stand on the page otherwise than in Excel. Either it is "
        + "drawn wider than Excel counts it, as with another font, and is cut at the end of the print range. Or it "
        + "runs over the edge of a page and goes on on the next one: Excel does so with a text that reaches the "
        + "last printed column, and with any other in some sheets and not in others.";

    /// <summary>The detail every <c>F-NUM-hash-fill</c> <c>approximated</c> occurrence carries.</summary>
    internal const string SlantedHashDetail =
        "This number is written at a slant and is wider than its cell. Excel prints it on over the cells beside it, and in a "
        + "merged range cuts it at the edge. This release draws a turned cell inside its own cell only and cuts no digits "
        + "off, so it prints '#' repeats instead.";

    /// <summary>The detail an <c>F-NUM-fill-skip</c> <c>approximated</c> occurrence carries.</summary>
    internal const string IndentedFillDetail =
        "This text is indented and too long for its cell, and its number format has a fill ('*') with something behind it. "
        + "Excel prints what stands behind the fill at the end of the cells the text runs over; this release prints it "
        + "right behind the text.";

    /// <summary>The detail every <c>F-LAY-rotation</c> <c>approximated</c> occurrence carries.</summary>
    internal const string TurnedCutDetail =
        "This cell is turned and does not fit its column. Excel prints it on over the cells beside it; this "
        + "release cuts it at the edge of its own cell.";

    /// <summary>The detail of <c>F-LAY-wrap</c> <c>approximated</c> for a turned cell.</summary>
    internal const string TurnedWrapDetail =
        "This cell is turned and Excel prints its text in several lines: one that wraps in lines as long as the row is high, "
        + "slanted lines side by side along the row, and at a right angle only the first ones where the column is too narrow "
        + "for all. A row that fits its text is only as high as these lines need. This release divides the text at its line "
        + "breaks alone, turns the lines as one block, makes such a row as high as the block and cuts what does not fit the "
        + "cell.";

    /// <summary>The detail every <c>F-LAY-indent</c> <c>approximated</c> occurrence carries.</summary>
    internal const string LeftIndentDetail =
        "This cell states an indent and an alignment that is no edge of the cell, such as centred. Excel moves its value by "
        + "the indent, or breaks its lines earlier for it; this release prints it as without the indent.";

    /// <summary>The detail every <c>F-NUM-fill-skip</c> <c>approximated</c> occurrence carries.</summary>
    internal const string TurnedFillDetail =
        "This value is turned, and its number format repeats a character to fill the cell. Excel repeats it for the "
        + "height of the row, and at a slant the value then stands outside its own cell. This release repeats it only as "
        + "far as the value stays inside, and for no more than 409.5 points.";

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

    /// <summary>How far before the edge of its row a turned text has no more room for a letter, in points (measured).</summary>
    private const double TurnedLineEndPt = 2.75;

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

    /// <summary>Records a text of which another page shows the rest where Excel may not (§8.8, OPEN-61).</summary>
    /// <param name="site">The cell.</param>
    internal void ReportRest(CellSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        string cellRef = site.Cell.Ref.ToA1();
        RecordOf(site.Sheet.Name, cellRef, ReportLocation.ForCell(site.Sheet.Name, cellRef))
            .Arm(CellRecordArm.SpillNextPage)
            .Add(Features.F_LAY_Spill, FeatureStatus.Approximated, SpillApproximatedDetail);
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
    /// All three, and no more: a cell that states <c>shrinkToFit</c> together with <c>wrapText</c>
    /// or a rotation is outside the section, so nothing is shrunk and nothing is reported — §8.7
    /// excluding a cell is not this module approximating one. The rotation clause is read against
    /// the stated <c>@textRotation</c>. It takes the stacked 255 out too, which is §8.7's
    /// "rotation = 0" read as written.
    /// </remarks>
    internal static bool ShrinkApplies(CellAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        return alignment.ShrinkToFit && !alignment.WrapText && alignment.TextRotation == 0;
    }

    /// <summary>
    /// §8.5's trigger: "effective <c>wrapText=1</c> (or alignment implies wrap — justify/distributed)",
    /// less §8.6 step 1's exclusion of rotated text.
    /// </summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <returns>Whether the cell's lines are filled to the inner width as well as divided at its hard breaks.</returns>
    /// <remarks>
    /// <para>
    /// <c>justify</c> and <c>distributed</c> wrap on either axis, whatever <c>wrapText</c> says; Excel makes
    /// the row as high for the vertical pair as for the horizontal one.
    /// </para>
    /// <para>
    /// <b>An angled cell is out, whatever it states.</b> §8.6 step 1 lays rotated text out as
    /// "unrotated lines (hard LF only; soft wrap is <b>not</b> applied to rotated text)", which is
    /// the narrower rule and wins over §8.5's trigger for the cells both describe. That is a
    /// provisional under OPEN-11 and is implemented rather than approximated, on the disposition
    /// this front already takes for OPEN-7's provisional — and took for OPEN-2's indent unit until
    /// the rig measured that row on 2026-11-28, which moved the number and not the status: what
    /// the row leaves open is which of two behaviours Excel has, not whether this one is faithfully
    /// drawn. It is visible in the report — a rotated cell whose text Excel divides earns
    /// <c>F-LAY-wrap</c> <c>approximated</c>, while the same text under the same <c>wrapText</c> without
    /// the angle is divided by step 2 and recorded <c>rendered</c> — and <c>LAY/rotation-wrap</c> is the
    /// fixture that pins that difference and the probe that settles the row. <b>Which is a claim only since §8.5 step 2 landed</b>: while
    /// the fill was absent, an angled cell and an upright one were both drawn whole, and the
    /// exclusion could not be told from the vacuum by any observation of a page.
    /// </para>
    /// <para>
    /// <b>Stacked text (255) is out too, and that is §8.6's other paragraph rather than step 1's.</b>
    /// The stacked branch divides a cell into grapheme clusters and stacks them at one pitch; it has
    /// no lines for a fill to fill and no width for one to fill to, so §8.5 does not describe it at
    /// all — <see cref="Stacked"/> returns before this is asked. The predicate says so anyway, which
    /// is what keeps it a statement about the cell rather than about the order of two branches, and
    /// it is the same clause §8.7 already reads (<see cref="ShrinkApplies"/>'s "rotation = 0", which
    /// takes 255 out for its own reasons). A stacked cell earns <c>F-LAY-stacked</c> and no
    /// <c>F-LAY-wrap</c>: nothing wrapped it, and an entry saying otherwise would send a reader to
    /// a cell to see a division that is not there.
    /// </para>
    /// </remarks>
    internal static bool WrapApplies(CellAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        return alignment.TextRotation == 0 && AsksForLines(alignment);
    }

    /// <summary>Whether a cell's text is to stand in lines, at whatever angle: the alignments that do so upright do so turned (measured).</summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <returns>Whether it is.</returns>
    internal static bool AsksForLines(CellAlignment alignment) =>
        alignment.WrapText
        || alignment.Horizontal is HorizontalAlignment.Justify or HorizontalAlignment.Distributed
        || alignment.Vertical is VerticalAlignment.Justify or VerticalAlignment.Distributed;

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
    /// are two spellings of the rule — and the value is what <see cref="RotatedBlock"/> is built
    /// from.
    /// </remarks>
    internal static int? AngledRotation(CellAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        return alignment.AngleDegrees is int angle && angle != 0 ? angle : null;
    }

    /// <summary>What a turned cell displays: a skip is one blank of its font there, whatever its character (measured).</summary>
    /// <param name="display">What the cell displays upright.</param>
    /// <returns>The same with blanks.</returns>
    internal static IReadOnlyList<OutSegment> Turned(IReadOnlyList<OutSegment> display) =>
        display.Any(static segment => segment is OutSkip)
            ? [.. display.Select(static segment => segment is OutSkip ? new OutSkip(' ') : segment)]
            : display;

    /// <summary>Whether a turned cell is laid out in the height its row has without it: at a slant whatever it holds, at a right angle a text (measured).</summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <param name="value">What it holds.</param>
    /// <returns>Whether it is.</returns>
    internal static bool TurnsIntoLines(CellAlignment alignment, ModelValue value) =>
        value is not ModelValue.Blank
        && (WrapsAtASlant(alignment) || (value is ModelValue.Text && AngledRotation(alignment) is 90 or -90 && AsksForLines(alignment)));

    /// <summary>Whether a cell wraps at an angle other than a right one.</summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <returns>Whether it does.</returns>
    internal static bool WrapsAtASlant(CellAlignment alignment) =>
        AngledRotation(alignment) is not (null or 90 or -90) && AsksForLines(alignment);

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
        if (!AsksForLines(alignment) && !alignment.IsStacked)
        {
            (ModelValue oneLine, display) = OneLineText.Of(cell.Value, display);
            cell = cell with { Value = oneLine };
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
        bool inLines = upright && (alignment.WrapText || WrapApplies(alignment) || HasRuns(display.Segments, cell.Value, display));
        // What it leaves free around the text is counted in pixels of the page either way.
        double laidOutAt = inLines ? 1.0 : site.Scale;
        double pixelPt = PrintedGrid.PrinterPixelPt / site.Scale;
        var printed = new PrintedText(_shaper, _fonts, _widths, laidOutAt, location);

        bool divided = alignment.WrapText || WrapApplies(alignment);
        CellMargins margins = upright ? CellMargins.Of(excel, font.SizePt, site.Scale, divided) : CellMargins.Turned;
        double innerLeft = margins.LeftPt;
        double innerWidth = site.WidthPt - margins.LeftPt - margins.RightPt;
        double centerShiftPt = margins.CenterShiftPt;
        double innerTop = LayoutConstants.VerticalTextInsetPt;
        double innerHeight = ContentGeometry.InnerHeight(site.HeightPt);
        var horizontal = HorizontalRule.Of(alignment, display.Class);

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
        if (horizontal is { Kind: HorizontalKind.Edge or HorizontalKind.CenterContinuous, Edge: ContentEdge.Center })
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
        // smaller too (measured at 100, 80 and 60 %, upright).
        bool indented = (horizontal.TakesIndent || alignment.IsStacked) && alignment.Indent > 0;
        double indentPt = indented ? ContentGeometry.Indent(alignment.Indent, SpaceAdvancePt(location)) / (upright ? site.Scale : 1.0) : 0.0;
        bool leavesIndent = !horizontal.TakesIndent
            && (upright || (horizontal.Kind == HorizontalKind.Fill && !alignment.IsStacked))
            && ContentGeometry.Indent(alignment.Indent, 1.0) > 0.0;

        // §8.1: a number that does not fit prints shorter or as hashes, and then the fill of whatever is left is expanded
        // (FS-02 §17). An upright one has to fit its column, a turned one the height of its row; a stacked one is
        // printed in full, and one §8.7 can size down is drawn small (all measured).
        //
        // Only text is divided: a number in a cell that wraps is hashed like any other, and so is a text with a fill behind it.
        // Its row is as high as the text would be in lines all the same (measured).
        bool hashes = site.DisplayFill is null ? display.HashesIn(alignment) : display.NumericHashEligible;
        bool wraps = WrapApplies(alignment) && !hashes;
        bool shrinks = ShrinkApplies(alignment);
        double shrinkToPt = ContentGeometry.InnerWidth(site.WidthPt) - takenPt - indentPt;
        int? acrossTo = null;
        double? acrossPt = null;

        // §8.2's run "never crosses a merge", so a merged anchor's run is the range itself and its
        // union inner box is already `innerWidth` (§8.9 sized the site). Asking the walk here would
        // answer with the anchor's own column — the walk stops at the next member — and narrow the
        // box the section widened.
        if (horizontal.Kind == HorizontalKind.CenterContinuous && site.Merge is null)
        {
            // Over the whole run, also where the page or the range ends in the middle of it (measured).
            int end = Math.Max(site.LastColumn, site.Row.Cells[^1].Ref.Col1);
            int lastColumn = CenterContinuousRuns.LastColumn(site.Sheet, _styles, site.Row, cell, end, site.Merges);
            acrossPt = RunWidth(site.Grid, cell.Ref.Col1, lastColumn);
            acrossTo = lastColumn > cell.Ref.Col1 ? lastColumn : null;
        }

        int? angle = AngledRotation(alignment);

        // In a cell that wraps, and in one that repeats its text, Excel has the display as one text: with a blank in the place of
        // every skip, whatever it names, and with what follows a fill right behind it. A line may end at such a blank (measured).
        bool inOnePiece = upright && (divided || horizontal.Kind == HorizontalKind.Fill);
        IReadOnlyList<OutSegment> segments = angle is null ? display.Segments : Turned(display.Segments);
        if (inOnePiece && segments.Any(static segment => segment is OutSkip))
        {
            segments = [.. segments.Select(static segment => segment is OutSkip ? new OutText(" ") : segment)];
        }

        double Advance(Rune character) => printed.WidthPt([CellFonts.Run(character.ToString(), font, display.ColorOverride, props: null)]);
        bool? fitsAsNumber = null;
        if (hashes && !alignment.IsStacked)
        {
            NumberRoom room = angle is int turned
                ? NumberRoom.OfTurned(excel, font.Key.Italic, font.SizePt, RoomOf(site)?.NumberPt ?? site.HeightPt, turned, site.Scale)
                : NumberRoom.Of(excel, font.Key.Italic, font.SizePt, (acrossPt ?? site.WidthPt) - takenPt, site.Scale);

            // What a formula comes to leaves a column without room for one sign empty, also under General (measured).
            bool typed = cell.Formula is null;
            bool one = typed && display.IsGeneralCharacter;
            double stepsPt = angle is null ? indentPt : 0.0;
            bool holds = segments is not [OutFill { Ch: '#' }] && room.Holds(segments, stepsPt, Advance);
            fitsAsNumber = holds;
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
                if (shown is not null && !(roomless && stepsPt == 0.0) && !room.Holds([new OutText(shown)], stepsPt, Advance))
                {
                    shown = null;
                }

                segments = shown is null ? segments : [new OutText(shown)];
                centred = !holds && (one || (roomless && shown is not null)) && angle is null;
                holds = shown is not null || one;
            }

            if (!holds)
            {
                // Without the # in the place of a skip, but not where the display is in one piece or turned; in a cell that wraps an
                // indent divides them (measured).
                segments = stays ? segments
                    : inOnePiece || angle is not null ? room.Hashes([], typed && display.ShowsAtLeastOne, Advance, alignment.WrapText ? stepsPt : 0.0)
                    : room.Hashes(segments, typed && display.ShowsAtLeastOne, Advance);
                centred = true;
            }
            else if (angle is int slant
                && Math.Abs(slant) != 90
                && display.Class is ValueClass.Number or ValueClass.Date
                && RotatedBlock.Of(
                    FixedWidth(segments, cell.Value, display, font, advances, printed)(font.SizePt),
                    metrics.LineHeightPt(font.SizePt) + (2 * LayoutConstants.VerticalTextInsetPt),
                    slant).WidthPt > innerWidth - besidePt - indentPt + LayoutConstants.Eps)
            {
                // A slanted value wider than its cell: Excel draws it over the cells beside it, §8.6
                // step 4 cuts it. A word stays readable cut; a number that lost a digit is another one.
                segments = SegmentFillResolver.HashFill(Math.Max(0.0, innerWidth - besidePt - indentPt), advances.Of);
                record.Arm(CellRecordArm.SlantedHash).Add(Features.F_NUM_HashFill, FeatureStatus.Approximated, SlantedHashDetail);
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
                if (acrossTo is null)
                {
                    horizontal = new HorizontalRule(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false, horizontal.Approximated);
                }

                indentPt = 0.0;
            }
        }

        if (leavesIndent)
        {
            record.Arm(CellRecordArm.LeftIndent).Add(Features.F_LAY_Indent, FeatureStatus.Approximated, LeftIndentDetail);
        }

        bool filled = HasFill(segments);
        NumberRoom? fillRoom = filled && upright ? NumberRoom.Of(excel, font.Key.Italic, font.SizePt, (acrossPt ?? site.WidthPt) - takenPt, site.Scale) : null;
        int? repeats = fillRoom?.Copies(segments, indentPt, Advance);
        if (fillRoom is not null && repeats is null)
        {
            // Excel prints a display whose fill is a character without a width as though the format had no fill (measured).
            segments = WithoutFill(segments);
            filled = false;
            fillRoom = null;
        }

        double alongPt = innerWidth + (acrossPt - site.WidthPt ?? 0.0) - besidePt - indentPt;
        if (angle is int slope && filled)
        {
            // Excel fills the room that decides on the hashes of a turned number (measured). At a slant no wider than leaves
            // the turned value whole in its cell: it stands at the end of the fill. A range merged over thousands of rows is no
            // longer filled than the highest single row.
            double line = metrics.LineHeightPt(font.SizePt) * Math.Abs(DegreeTrig.Sin(slope));
            double roomPt = NumberRoom.OfTurned(excel, font.Key.Italic, font.SizePt, site.HeightPt, slope, site.Scale).WidthPt;
            alongPt = Math.Min(
                Math.Min(LayoutConstants.MaxRowHeightPt, roomPt),
                Math.Abs(slope) == 90 ? roomPt : Math.Min(alongPt, (alongPt - line) / DegreeTrig.Cos(slope)));
            if (alongPt < roomPt)
            {
                record.Arm(CellRecordArm.TurnedFill).Add(Features.F_NUM_FillSkip, FeatureStatus.Approximated, TurnedFillDetail);
            }
        }

        // A display that §8.7 sizes down has no copies, and no copy makes a row higher (both measured).
        (segments, FillGap? gap) = Filled(
            segments,
            Math.Max(0.0, alongPt),
            (shrinks && upright) || site.DisplayFill is not null ? 0 : repeats,
            advances.Of);
        if (angle is not null)
        {
            // The blanks a turned text ends in count for the height of its row and for its room, and not for its place (measured).
            segments = [.. segments.Take(segments.Count - segments.Reverse().TakeWhile(static segment => segment is OutSkip).Count())];
        }

        if (inOnePiece && segments.Count > 1)
        {
            segments = [new OutText(string.Concat(segments.Cast<OutText>().Select(static part => part.Text)))];
        }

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
                inner,
                indentPt,
                location,
                record);
        }

        // FS-06 §6 shapes the pieces the display divides into — one segment per text run of each
        // line (§8.5 step 3's "shape each line separately"), a skip between them — once per cell,
        // over the characters the page shows, so §6.7's entries are the cell's, are recorded once
        // however many lines there are, and are about what was drawn.
        // §8.5's trigger decides whether step 2 runs, and its width is step 2's own — `wIn − indentPt`
        // and not the allowed rect, so a centerContinuous anchor fills to its own box and the run it
        // is centred across is §8.2's question about where the filled block lands.
        //
        // The division is made at the size the page is printed in, although the lines are laid out at full size: a small
        // page may put a word on another line (measured at eight scales).
        double fillPt = innerWidth - indentPt;
        PrintedText division = laidOutAt == site.Scale ? printed : new PrintedText(_shaper, _fonts, _widths, site.Scale, location);
        LineFill? fill = !wraps ? null
            : site.DisplayFill is { } fitting ? fitting with { AvailablePt = fitting.AvailablePt - Math.Round(indentPt * PrintedGrid.DisplayDpi / 72.0) }
            : new LineFill(fillPt, runs => division.WidthPt(runs) + division.HiddenPt(runs), Cell: true);
        var pieces = Pieces.Of(segments, cell.Value, display, font, advances, fill, feeds: wraps || alignment.WrapText || (angle is not null && AsksForLines(alignment)), gap);
        if (site.DisplayFill is not null)
        {
            return new CellContent([], Clip: null, pieces.LineCount, RotatedHeightPt: null, StackedHeightPt: null) { Lines = pieces.Lines() };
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
                margins = CellMargins.Of(excel, sizePt, site.Scale, divided);
                innerLeft = margins.LeftPt + takenPt - besidePt;
                innerWidth = site.WidthPt - margins.LeftPt - margins.RightPt - takenPt + besidePt;
                inner = new InnerBox(innerLeft, innerWidth, innerTop, innerHeight);
            }
        }

        ShapedCell shaped = printed.Shape(pieces.SegmentsAt(sizePt / font.SizePt), record.Occasion, horizontal.Edge);
        if (segments.OfType<OutText>().Any(static text => text.Text.Contains(CellLines.Tab, StringComparison.Ordinal)))
        {
            record.Add(Features.F_TXT_Shaping, FeatureStatus.Approximated, TabDetail);
        }

        // §8.3: justify and distributed take the top fallback (M4). The lines of a turned text are as high as an empty
        // row of its font, those of an upright one each as high as its own runs reach. Both are the drawn size's:
        // §8.7's "never changes row height" is about the row, and not about the block inside it.
        VerticalAlignment vertical = alignment.Vertical;
        bool verticalApproximated = vertical is VerticalAlignment.Justify or VerticalAlignment.Distributed;
        if (verticalApproximated)
        {
            vertical = VerticalAlignment.Top;
        }

        double lineHeight = metrics.LineHeightPt(sizePt);
        int drawnLines = pieces.LineCount;
        double blockHeight = drawnLines * lineHeight;
        double blockTop = ContentGeometry.BlockTop(vertical, innerTop, innerHeight, blockHeight);
        List<LineReach> reaches = [];
        bool tooHigh = false;
        if (upright)
        {
            reaches = Reaches(pieces, font, sizePt / font.SizePt, laidOutAt, inLines, location);
            drawnLines = ShownLines(reaches, site.HeightPt, pixelPt);
            blockHeight = reaches.Take(drawnLines).Sum(static line => line.HeightPt);
            double footPt = FootPt(
                reaches[drawnLines - 1],
                site.Grid.BaselineOf?.Invoke(site.Merge?.To.Row1 ?? site.Row.Index1) ?? _fonts.BaselinePt(font),
                pixelPt,
                inLines);
            blockTop = BlockTop(vertical, reaches[drawnLines - 1], blockHeight, site.HeightPt, footPt, pixelPt, inLines);

            // One line is cut where it has no room at the foot of the row, wherever it stands (measured).
            tooHigh = !inLines && reaches[0].UpPt + footPt > site.HeightPt + (LacksPx * pixelPt);
        }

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
        double allowedWidth = innerWidth;
        double repeatedToPt = double.PositiveInfinity;
        CellReach? reach = null;
        if (acrossPt is double run)
        {
            allowedWidth = run - margins.LeftPt - margins.RightPt;
        }

        // §8.6: at a right angle the lines of a block are set against each other by the cell's vertical alignment.
        HorizontalRule across = angle is 90 or -90
            ? new HorizontalRule(HorizontalKind.Edge, EdgeAlongTheRow(alignment.Vertical, angle.Value), TakesIndent: false, horizontal.Approximated)
            : horizontal;

        bool loneUnitSpill = false;

        // §8.6 step 1's `wB = max line advance`. Kept beside the extremes rather than read off them
        // because they are not the same number: `fill` draws whole copies upright, and its extremes span
        // them.
        double widestLinePt = 0.0;
        double lineTop = blockTop;

        // A turned line that is too long for its row stands as though it ended with the last letter that has room in it:
        // Excel prints its beginning, whatever the alignments are (measured).
        double alongTheRow = angle is int tilt ? (site.HeightPt / Math.Abs(DegreeTrig.Sin(tilt))) - TurnedLineEndPt : double.PositiveInfinity;

        // In a merged range one at a right angle that is not longer than the range is high stays inside: Excel cuts at its edge.
        double wholeTo = angle is 90 or -90 && site.Merge is not null ? site.HeightPt : alongTheRow;
        double standsForPt = 0.0;

        for (int line = 0; line < drawnLines; line++)
        {
            // The spaces a line of a cell that wraps ends in hang over the edge the line is set against, those of its last
            // line and of a number too (measured): Excel puts the visible text there, on the right and in the middle.
            double lineWidth = pieces.Width(shaped, line, sizePt)
                - ((inOnePiece && horizontal.Kind != HorizontalKind.Fill) || angle is not null ? pieces.HangingSpaces(shaped, line) : 0.0);

            // A hyphen at the end of a line that is full without it hangs over the edge like the space (§8.5).
            // One that has room on the line counts.
            double hyphen = wraps && lineWidth > innerWidth - indentPt + LayoutConstants.Eps ? pieces.HangingHyphen(shaped, line) : 0.0;
            lineWidth -= hyphen;
            widestLinePt = Math.Max(widestLinePt, lineWidth);
            double baseline = upright ? lineTop + reaches[line].UpPt : ContentGeometry.Baseline(lineTop, metrics, sizePt);
            lineTop += upright ? reaches[line].HeightPt : lineHeight;

            // §8.5 step 4's "wrapped cells never spill", asked of every line that is drawn and at the
            // size it is drawn at — which is the only place all of §8.5's decisions have landed. A line that is over the
            // box is step 2's "single break-unit … placed alone and overflows", which the section licenses — and which
            // is exactly the arm the dictionary scripts are reported from, because a run with no interior opportunity
            // NEEDED a break and got none. See ReportLineBreak.
            loneUnitSpill |= wraps
                && lineWidth > fillPt + LayoutConstants.Eps
                && AsDivided(line, lineWidth) > fillPt + LayoutConstants.Eps;

            double standsFor = lineWidth > wholeTo ? pieces.StartWidth(shaped, line, sizePt, alongTheRow) : lineWidth;
            standsForPt = Math.Max(standsForPt, standsFor);
            double left;
            double right;

            switch (across.Kind)
            {
                case HorizontalKind.Edge:
                    left = ContentGeometry.HorizontalStart(across.Edge, innerLeft, innerWidth, standsFor - behindFillPt, indentPt)
                        + (across.Edge == ContentEdge.Center ? centerShiftPt : 0.0)
                        + fillShiftPt;
                    right = left + lineWidth;
                    pieces.Place(shaped, line, left, baseline, sizePt, placements);
                    break;

                case HorizontalKind.Fill:
                    // Whole copies, left-packed from the left inner edge; k = 0 draws nothing
                    // (OPEN-8). §8.2's row is stated over "the string"; a cell divided by §8.5 has
                    // one string per line, and each is repeated across the box it is drawn in —
                    // which is the only reading under which every other §8.2 row and this one mean
                    // the same thing once a cell has more than one line.
                    // They are counted in the column without its margins: that is Excel's number in two of three cells, and
                    // nothing tried so far in more (OPEN-8, 1,176 cells).
                    // A turned cell draws its string once, in a narrow column and in a wide one: that is
                    // what Excel prints of a file that states both.
                    double room = innerWidth + margins.LeftPt + margins.RightPt - pixelPt;
                    int copies = AngledRotation(alignment) is null
                        ? ContentGeometry.FillCopies(room, lineWidth)
                        : 1;
                    left = innerLeft;
                    right = innerLeft + (copies * lineWidth);

                    // Excel ends them all together after 1,024 characters, in the middle of a copy too (measured).
                    int length = pieces.Length(line);
                    if (copies > OneLineText.MaxCharacters / Math.Max(1, length))
                    {
                        copies = (OneLineText.MaxCharacters / length) + 1;
                        repeatedToPt = innerLeft + ((copies - 1) * lineWidth) + pieces.WidthOf(line, OneLineText.MaxCharacters % length, sizePt, printed.WidthPt);
                        right = repeatedToPt;
                    }

                    for (int copy = 0; copy < copies; copy++)
                    {
                        // Of a range merged over many pages, those that this one shows.
                        double copyLeft = innerLeft + (copy * lineWidth);
                        if (site.PaintLimit is not IrRect slice
                            || (copyLeft < slice.X + slice.W + sizePt && copyLeft + lineWidth > slice.X - sizePt))
                        {
                            pieces.Place(shaped, line, copyLeft, baseline, sizePt, placements);
                        }
                    }

                    break;

                case HorizontalKind.CenterContinuous:
                    left = ContentGeometry.HorizontalStart(ContentEdge.Center, innerLeft, allowedWidth, standsFor - behindFillPt, indentPt: 0.0) + centerShiftPt + fillShiftPt;
                    right = left + lineWidth;
                    pieces.Place(shaped, line, left, baseline, sizePt, placements);
                    break;

                default:
                    throw new InvalidOperationException("FS-03 §8.2 has three shapes of horizontal rule.");
            }

            contentLeft = Math.Min(contentLeft, left);
            contentRight = Math.Max(contentRight, right + hyphen);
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

        // §8.6 steps 2 and 3 for an angled cell. Step 1's block is the one this pass already laid
        // out: its lines are divided on hard breaks alone, which is what step 1 asks for —
        // WrapApplies takes the fill off a rotated cell — so `wB` is the widest of their advances
        // and `hB` is §8.3's block height, the same two numbers everything above is placed by.
        //
        // Step 3's second half anchors the ROTATED box, not the block: "anchor the box in the cell
        // per §8.2/§8.3 alignment (box, not baseline)", so the same two edge rules are asked again
        // with `w′` and `h′` in place of the block's own sides. Step 4's `h′` falls out of the same
        // RotatedBlock, and it is the expression the auto-row-height side calls
        // (RotatedBlock.ContentHeightPt) rather than a second reading of step 2.
        double? rotatedHeightPt = null;
        RotatedPlacement? turn = null;
        bool inOtherLines = false;
        if (AngledRotation(alignment) is int theta)
        {
            rotatedHeightPt = RotatedBlock.Of(widestLinePt, blockHeight, theta).HeightPt;

            // Excel divides a turned text that wraps from a little before it is as high as its row, and no number at a right
            // angle (measured). A repeated character is no longer than the room there is.
            inOtherLines = AsksForLines(alignment) && !filled
                && (fitsAsNumber is null || Math.Abs(theta) != 90)
                && pieces.Lines().Any(static line => line.Runs.Sum(static run => run.Text.Length) > 1)
                && rotatedHeightPt > (RoomOf(site)?.TextPt ?? site.HeightPt) - TurnedLineEndPt;
            if (!_draws)
            {
                return new CellContent([], Clip: null, pieces.LineCount, rotatedHeightPt, StackedHeightPt: null)
                {
                    FitsItsRow = fitsAsNumber ?? !inOtherLines,
                };
            }

            var block = RotatedBlock.Of(standsForPt, blockHeight, theta);
            double boxLeft = RotatedBoxLeft(horizontal, innerLeft, innerWidth, allowedWidth, block.WidthPt, indentPt);
            double boxTop = ContentGeometry.BlockTop(vertical, innerTop, innerHeight, block.HeightPt);

            // The transform alone. Where the turned ink LANDS cannot be settled here: it depends on
            // the ops, and FS-06 §8's rules are not emitted until below.
            turn = block.AnchoredAt(boxLeft, boxTop);
        }

        // §8.8. Six of the seven preconditions are CellSpill's; the seventh — "text wider than wIn" —
        // is the block this pass has just measured, and it is the widest drawn line rather than the
        // extremes above, for §8.6's reason: `fill` draws copies, and its extremes span them.
        double frame = upright ? ClipPx * pixelPt : 0.0;
        double tolerance = upright ? FitsPx * pixelPt : 0.0;
        SpillExtent spill = SpillExtent.None;
        if (CellSpill.Applies(alignment, display.Class, covering is not null, PrintRegions.HasContent(cell.Value))
            && (contentLeft < frame - tolerance || contentRight > site.WidthPt - frame + tolerance))
        {
            spill = CellSpill.Extend(
                site,
                CellSpill.SidesOf(horizontal),
                Math.Max(0.0, frame - contentLeft),
                Math.Max(0.0, contentRight - site.WidthPt + frame));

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
                // Excel leaves a line out from four pixels before the text arrives at it, and that at the end of its own cell
                // also where an indent sets the whole text beyond it (measured, sheet FourDeep of STY/pivot-style-parts).
                double near = ClipPx * pixelPt;
                double from = spill.RightPt > 0.0 ? Math.Min(contentLeft, site.WidthPt) : contentLeft;
                reach = new CellReach(
                    Math.Max(from - near, -spill.LeftPt),
                    Math.Min(contentRight + near, site.WidthPt + spill.RightPt));
                record.Arm(CellRecordArm.SpillNeighbour).Add(Features.F_LAY_Spill, FeatureStatus.Rendered);
            }
        }

        Report(horizontal, alignment, verticalApproximated, indentPt > 0.0, record);
        ReportContent(wraps, pieces.LineCount, shrink, cellRef, record);
        ReportLineBreak(pieces, loneUnitSpill, record);

        // FS-06 §8, over the placements §8.2 has just settled: each run's text ops, then its rules.
        // An accounting underline of a turned text is as long as the text, however wide the column is (measured).
        var written = new ContentBox(contentLeft, contentRight - contentLeft);
        ContentBox ruled = pieces.Decorated && upright
            ? UnderlinedBox(segments, display, filled, horizontal, written, site.WidthPt, margins, pixelPt, takenPt - besidePt, indentPt, advances)
            : written;
        if (ruled.WidthPt > 0.0
            && pieces.Decorations.Any(static line => line.Any(static run => run.Underline is UnderlineKind.SingleAccounting or UnderlineKind.DoubleAccounting)))
        {
            record.Add(Features.F_TXT_Underline, FeatureStatus.Approximated, AccountingUnderlineDetail);
        }

        List<IrOp> ops = Paint(
            pieces,
            shaped,
            placements,
            ruled,
            location,
            record.Occasion);

        // §8.6 step 5, over exactly those ops. The block's left edge is `contentLeft` — under every
        // §8.2 row the widest line is the one that starts furthest left, so the extreme IS the
        // block's edge — and its top is §8.3's `blockTop`; together they take a cell-local point
        // into the frame RotatedPlacement.Map expects. That also places the lines of a block: a shorter
        // line's offset inside the block is whatever §8.2 already gave it against the inner box,
        // measured from the block's own edge, so there is no second alignment rule here to disagree
        // with the first; at a right angle it is the vertical alignment's (`across`).
        IReadOnlyList<IrOp> content = ops;
        IrRect? turnedInk = null;
        if (turn is RotatedPlacement placement)
        {
            RotatedContent turned = RotatedRuns.Flatten(ops, placement, contentLeft, blockTop, _fonts);
            content = turned.Ops;

            // Measured from `ops` and not from `content`: the two describe the same ink, and the
            // pre-flattening list still says which part of it is a decoration rect and where
            // that rect's own sides are. After the turn every op is a path of mapped points.
            turnedInk = TurnedExtremes(
                placement,
                DrawnBlock(ops, contentLeft, contentRight, blockTop, blockHeight));

            // The count is the sheet's and the cadence is the sheet's; this pass runs per page,
            // so it hands the ledger a cell reference and the ledger decides (W3017, §16).
            _rotatedRuns.Record(site.Sheet.Name, cellRef, turned.Runs);
        }

        // §8.10: the wrapper only where the content does not provably fit the allowed rect.
        //
        // For an upright cell the extremes are the TEXT's, and a decoration cannot move them: §8's
        // four underline rects sit below the baseline and its strike above it, so a rule is inside
        // the block's line box vertically; horizontally the ordinary kinds span the run they cross
        // and the accounting kinds span the content box, which is inside the inner box by
        // construction (ContentSpanOf).
        //
        // The turned arm measures the ops (DrawnBlock) instead: what stands below the block of an
        // upright text stands beside that of a turned one, where the next column begins.
        //
        // For a flattened angled cell it is the TURNED extremes instead — §8.10's own scope sentence
        // covers "the fillPath ops of rotated text", and those ops sit where step 3's transform put
        // them rather than in the upright advance box that produced them. Measuring the upright box
        // would spare the wrapper a turned cell that overhangs its rect, which is §8.6 step 4's
        // "no spill, no overhang" going unenforced.
        IrRect allowed = upright
            ? AllowedRect(site, iconPt > besidePt ? innerLeft : frame, acrossPt, spill, frame)
            : AllowedRect(site, innerLeft, allowedWidth);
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

        // A text at a right angle that is not longer than its row may end beyond it: Excel cuts there only one that is longer,
        // everything in a merged range, and what is beyond the rows this page shows (measured).
        if (angle is 90 or -90 && site.Merge is null && turnedInk is IrRect over && widestLinePt <= site.HeightPt + LayoutConstants.Eps)
        {
            double top = Math.Min(allowed.Y, over.Y);
            allowed = OnPage(site, allowed with { Y = top, H = Math.Max(allowed.Y + allowed.H, over.Y + over.H) - top });
        }

        // One line that is higher than its row says so itself (`tooHigh`), unless the page shows only a part of the
        // height: then what is cut depends on where the line stands (§8.9).
        bool byHeight = !upright || inLines || allowed.H < site.HeightPt - (2.0 * frame) - LayoutConstants.Eps;
        bool fits = turnedInk is IrRect turnedBox
            ? ContentGeometry.Fits(
                turnedBox.X,
                turnedBox.X + turnedBox.W,
                turnedBox.Y,
                turnedBox.Y + turnedBox.H,
                allowed)
            : ContentGeometry.Fits(
                contentLeft + tolerance,
                contentRight - tolerance,
                byHeight ? blockTop + frame + tolerance : allowed.Y,
                byHeight ? blockTop + blockHeight - frame - tolerance : allowed.Y,
                allowed) && !tooHigh && !endsInACopy;

        IrRect? clip = fits ? null : allowed;
        if (angle is int leaning)
        {
            ReportTurned(fits ? [] : content, innerLeft, allowedWidth, site, leaning, drawnLines, inOtherLines, record);
        }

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
        if (spill.RightAtTrimEdge && contentRight > site.WidthPt + spill.RightPt - frame + LayoutConstants.Eps)
        {
            record.Arm(CellRecordArm.SpillTrimEdge).Add(
                Features.F_LAY_Spill,
                FeatureStatus.Approximated,
                SpillApproximatedDetail);
        }

        return new CellContent(content, clip, pieces.LineCount, rotatedHeightPt, StackedHeightPt: null, reach, acrossTo)
        {
            FilledFromPt = filled && upright && !inOnePiece && !shrinks ? contentLeft : null,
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

    /// <summary>The height in which a row that fits itself lays out a turned cell that wraps (§8.6).</summary>
    /// <param name="site">The cell.</param>
    /// <returns>The height, or <see langword="null"/> where it is the one the cell is drawn in.</returns>
    private static TurnedRoom? RoomOf(CellSite site) =>
        site.Merge is null && TurnsIntoLines(site.Format.Alignment, site.Cell.Value) ? site.Grid.TurnedRoomOf?.Invoke(site.Row.Index1) : null;

    /// <summary>§8.6's entries for one angled cell: drawn as Excel does, or otherwise.</summary>
    /// <param name="cut">The cell's ops where some of them leave what the page shows, else none.</param>
    /// <param name="leftPt">Where the cell, or its whole merged range, begins to draw.</param>
    /// <param name="widthPt">How wide it draws.</param>
    /// <param name="site">The cell.</param>
    /// <param name="angle">The angle.</param>
    /// <param name="lines">How many lines it has.</param>
    /// <param name="divided">Whether Excel divides a line of it.</param>
    /// <param name="record">The cell's record.</param>
    private static void ReportTurned(
        IReadOnlyList<IrOp> cut, double leftPt, double widthPt, CellSite site, int angle, int lines, bool divided, CellRecord record)
    {
        bool leaves = LeavesItsColumn(cut, leftPt, leftPt + widthPt, site.HeightPt);

        // Excel sets lines at a slant side by side along the row, and of lines at a right angle it prints the first ones, as
        // many as have room (measured).
        bool otherLines = divided || (lines > 1 && (leaves || Math.Abs(angle) != 90));
        if (otherLines)
        {
            record.Arm(CellRecordArm.TurnedWrap).Add(Features.F_LAY_Wrap, FeatureStatus.Approximated, TurnedWrapDetail);
        }

        // One line it prints on over the cells beside it, unless the cell is a merged range: that cuts it too (measured).
        if (leaves && !otherLines && site.Merge is null)
        {
            record.Arm(CellRecordArm.TurnedCut).Add(Features.F_LAY_Rotation, FeatureStatus.Approximated, TurnedCutDetail);
        }
        else
        {
            record.Add(Features.F_LAY_Rotation, FeatureStatus.Rendered);
        }
    }

    /// <summary>Whether turned ink stands beside its column, in its own row: above and below the row cuts it, as in Excel.</summary>
    /// <param name="ops">The cell's ops.</param>
    /// <param name="leftPt">The left edge.</param>
    /// <param name="rightPt">The right edge.</param>
    /// <param name="heightPt">The height of the row.</param>
    /// <returns>Whether some of it does.</returns>
    private static bool LeavesItsColumn(IReadOnlyList<IrOp> ops, double leftPt, double rightPt, double heightPt) =>
        ops.OfType<IrFillPathOp>()
            .SelectMany(static run => BezierFlattening.Flatten([.. run.Path], BezierFlattening.TolerancePt))
            .SelectMany(static line => line)
            .Any(at => at.Y >= 0.0 && at.Y <= heightPt && (at.X < leftPt - LayoutConstants.Eps || at.X > rightPt + LayoutConstants.Eps));

    /// <summary>
    /// The block-local box one angled cell's ops actually cover — its <em>drawn</em> extent, before
    /// the turn.
    /// </summary>
    /// <param name="ops">The cell's ops as §8.2 and FS-06 §8 produced them, cell-local, unflattened.</param>
    /// <param name="contentLeftPt">The leftmost drawn text extreme, cell-local.</param>
    /// <param name="contentRightPt">The rightmost, cell-local.</param>
    /// <param name="blockTopPt">§8.3's block top, cell-local.</param>
    /// <param name="blockHeightPt">§8.3's block height.</param>
    /// <returns>The union, in the block-local frame <see cref="RotatedPlacement.Map"/> takes.</returns>
    /// <remarks>
    /// <para>
    /// <b>One thing reaches past the text.</b> The text's own extremes are
    /// <c>contentLeft</c>…<c>contentRight</c> by §8.3's block height, and they are what the upright arm
    /// measures. The second line of a <c>doubleAccounting</c> underline (FS-06 §8) stands below them, and a
    /// turn puts it beside the cell.
    /// </para>
    /// <para>
    /// <b>Read off the rects that were emitted.</b> An undecorated cell emits no rect and keeps the text's own extremes.
    /// </para>
    /// </remarks>
    private static IrRect DrawnBlock(
        IReadOnlyList<IrOp> ops,
        double contentLeftPt,
        double contentRightPt,
        double blockTopPt,
        double blockHeightPt)
    {
        double left = 0.0;
        double right = contentRightPt - contentLeftPt;
        double top = 0.0;
        double bottom = blockHeightPt;

        foreach (IrOp op in ops)
        {
            if (op is not IrFillRectOp rect)
            {
                continue;
            }

            left = Math.Min(left, rect.Rect.X - contentLeftPt);
            right = Math.Max(right, rect.Rect.X + rect.Rect.W - contentLeftPt);
            top = Math.Min(top, rect.Rect.Y - blockTopPt);
            bottom = Math.Max(bottom, rect.Rect.Y + rect.Rect.H - blockTopPt);
        }

        return new IrRect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// The cell-local box §8.6 step 5's ops actually occupy — the block <em>as drawn</em>, turned.
    /// </summary>
    /// <param name="placement">Step 3's transform, already anchored.</param>
    /// <param name="drawn">The block-local extent of what was drawn (<see cref="DrawnBlock"/>).</param>
    /// <returns>The bounding rectangle of the four mapped corners, cell-local.</returns>
    /// <remarks>
    /// Four corners rather than two, because <see cref="RotatedPlacement.Map"/> is a rotation: the
    /// image of an axis-aligned rectangle is not axis-aligned, and its extremes are attained at
    /// corners that depend on θ's quadrant. The map is affine, so the four are the whole of it — no
    /// interior point of the rectangle maps outside their hull, which is what lets one rectangle
    /// stand for every op inside it.
    /// </remarks>
    private static IrRect TurnedExtremes(RotatedPlacement placement, IrRect drawn)
    {
        double nearX = drawn.X;
        double farX = drawn.X + drawn.W;
        double nearY = drawn.Y;
        double farY = drawn.Y + drawn.H;

        (double leftTopX, double leftTopY) = placement.Map(nearX, nearY);
        (double rightTopX, double rightTopY) = placement.Map(farX, nearY);
        (double rightFootX, double rightFootY) = placement.Map(farX, farY);
        (double leftFootX, double leftFootY) = placement.Map(nearX, farY);

        double left = Math.Min(Math.Min(leftTopX, rightTopX), Math.Min(rightFootX, leftFootX));
        double right = Math.Max(Math.Max(leftTopX, rightTopX), Math.Max(rightFootX, leftFootX));
        double top = Math.Min(Math.Min(leftTopY, rightTopY), Math.Min(rightFootY, leftFootY));
        double bottom = Math.Max(Math.Max(leftTopY, rightTopY), Math.Max(rightFootY, leftFootY));

        return new IrRect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// §8.6 step 3's "anchor the box in the cell per §8.2 alignment" — the same three shapes the line
    /// loop takes, asked of the rotated box's width instead of a line's.
    /// </summary>
    /// <param name="horizontal">§8.2's row, resolved.</param>
    /// <param name="innerLeft">§8.1's left inset.</param>
    /// <param name="innerWidth">§8.1's inner width — the union's for a merged anchor.</param>
    /// <param name="allowedWidth">The box the lines were placed against: the inner width, or a <c>centerContinuous</c> run's union.</param>
    /// <param name="boxWidthPt">Step 2's <c>w′</c>.</param>
    /// <param name="indentPt">§8.4's indent, already zero where the alignment ignores it.</param>
    /// <returns>The <c>x</c> of the rotated box's left edge, cell-local.</returns>
    /// <remarks>
    /// <para>
    /// <b>The box and not the block, which is the whole of what step 3 says about placement.</b> The
    /// lines were placed against their own advances, and a right-aligned angled cell whose block is
    /// narrow but whose <c>w′</c> is wide would otherwise hang out of the cell on the right — §8.2's
    /// rule is about the thing that occupies the box, and after the turn that thing is <c>w′</c>
    /// wide.
    /// </para>
    /// <para>
    /// <b><c>fill</c> takes the left inner edge, and the right one when the text is turned downwards</b>
    /// (measured), and <b><c>centerContinuous</c> centres in the run's union</b>, which is the box §8.2
    /// centred its lines in.
    /// </para>
    /// </remarks>
    private static double RotatedBoxLeft(
        HorizontalRule horizontal,
        double innerLeft,
        double innerWidth,
        double allowedWidth,
        double boxWidthPt,
        double indentPt) => horizontal.Kind switch
        {
            HorizontalKind.Edge or HorizontalKind.Fill =>
                ContentGeometry.HorizontalStart(horizontal.Edge, innerLeft, innerWidth, boxWidthPt, indentPt),
            HorizontalKind.CenterContinuous =>
                ContentGeometry.HorizontalStart(ContentEdge.Center, innerLeft, allowedWidth, boxWidthPt, indentPt: 0.0),
            _ => throw new InvalidOperationException("FS-03 §8.2 has three shapes of horizontal rule."),
        };

    /// <summary>§8.6: where the lines of a block at a right angle stand flush, along the text.</summary>
    /// <param name="vertical">The cell's vertical alignment: it is what runs along such a text (measured).</param>
    /// <param name="angle">90, read upwards from the foot of the cell, or -90, read downwards from its head.</param>
    /// <returns>The edge, <see cref="ContentEdge.Left"/> being where the text begins.</returns>
    private static ContentEdge EdgeAlongTheRow(VerticalAlignment vertical, int angle) => vertical switch
    {
        VerticalAlignment.Center => ContentEdge.Center,
        VerticalAlignment.Bottom => angle > 0 ? ContentEdge.Left : ContentEdge.Right,
        VerticalAlignment.Top => angle > 0 ? ContentEdge.Right : ContentEdge.Left,
        _ => ContentEdge.Left,
    };

    /// <summary>
    /// The rect a turned or a stacked text is drawn in (§8.10): the inner box beside it and the whole cell above and below.
    /// </summary>
    /// <param name="site">The cell.</param>
    /// <param name="innerLeft">§8.1's left inset.</param>
    /// <param name="allowedWidth">The inner width.</param>
    /// <returns>The allowed rect, cell-local.</returns>
    /// <remarks>
    /// Of a merged range, laid out once over all of it, a page draws its slice (§8.9), which is
    /// <see cref="CellSite.PaintLimit"/>; every other cell passes <see langword="null"/>.
    /// </remarks>
    private static IrRect AllowedRect(CellSite site, double innerLeft, double allowedWidth) =>
        OnPage(site, new IrRect(innerLeft, 0.0, Math.Max(0.0, allowedWidth), site.HeightPt));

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
    /// <param name="inLines">Whether Excel lays the cell out as text in lines.</param>
    /// <param name="location">The cell.</param>
    /// <returns>One reach per line.</returns>
    /// <remarks>
    /// In a text in lines a raised run keeps what its font needs below the baseline at full size (measured).
    /// The line feed that ends a line counts with it, in the font it is written in; an empty last line is as high as the
    /// line feed before it (measured).
    /// </remarks>
    private List<LineReach> Reaches(Pieces pieces, CellFont font, double shrunk, double scale, bool inLines, ReportLocation location)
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
                var own = LineReach.Of(excel, run.SizePt * shrunk, run.VertAlign, scale);
                if (inLines && run.VertAlign == VertAlignKind.Superscript)
                {
                    own = own with { DownPt = LineReach.Of(excel, run.SizePt * shrunk, VertAlignKind.Baseline, scale).DownPt };
                }

                reach = reach is LineReach other ? other.With(own) : own;
            }
        }

        return reaches;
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
    internal static double BaselineOfLine(CellSite site, LineReach line, double rowBaselinePt)
    {
        double pixelPt = PrintedGrid.PrinterPixelPt / site.Scale;
        double footPt = FootPt(
            line, site.Grid.BaselineOf?.Invoke(site.Merge?.To.Row1 ?? site.Row.Index1) ?? rowBaselinePt, pixelPt, inLines: false);
        VerticalAlignment vertical = site.Format.Alignment.Vertical is VerticalAlignment.Justify or VerticalAlignment.Distributed
            ? VerticalAlignment.Bottom
            : site.Format.Alignment.Vertical;
        return BlockTop(vertical, line, line.HeightPt, site.HeightPt, footPt, pixelPt, inLines: false) + line.UpPt;
    }

    /// <summary>How high above the foot of its row the last line of an upright text stands that is aligned with the bottom.</summary>
    /// <param name="last">The last line that is drawn.</param>
    /// <param name="baselinePt">The row's own baseline at full size (<see cref="PrintedGrid.BaselinePt"/>).</param>
    /// <param name="pixelPt">One pixel of the page, in points of the sheet.</param>
    /// <param name="inLines">Whether Excel lays the cell out as text in lines, which lifts it twice as far.</param>
    /// <returns>The height in points of the sheet.</returns>
    /// <remarks>
    /// A part of it is counted in pixels of the page and does not shrink with its scale: two and a half of one line, two
    /// of a text in lines. Read off nine scales from 100 to 10 %: within a pixel.
    /// </remarks>
    private static double FootPt(LineReach last, double baselinePt, double pixelPt, bool inLines)
    {
        const double pixel = PrintedGrid.PrinterPixelPt;
        if (inLines)
        {
            double own = last.DownPt + pixel;
            return own + (2.0 * Math.Max(0.0, baselinePt - own)) - (2.0 * (pixelPt - pixel));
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
    private static double OwnRowPt(CellSite site)
    {
        int at = site.Row.Index1 - (site.Grid.Rows.Count > 0 ? site.Grid.Rows[0].Index : 0);
        return site.Merge is not null && at >= 0 && at < site.Grid.Rows.Count ? site.Grid.Rows[at].HeightPt : site.HeightPt;
    }

    /// <summary>What an accounting underline of the cell's font runs under (FS-06 §8), cell-local.</summary>
    /// <param name="segments">The display as it is drawn.</param>
    /// <param name="display">The display it came from.</param>
    /// <param name="filled">Whether the format fills the cell with a character.</param>
    /// <param name="horizontal">§8.2's row, resolved.</param>
    /// <param name="text">Where the text stands.</param>
    /// <param name="widthPt">The cell's width.</param>
    /// <param name="margins">What the text leaves free beside it.</param>
    /// <param name="pixelPt">One printer pixel at the size the cell is laid out in.</param>
    /// <param name="takenPt">What an icon or a button takes off the left side.</param>
    /// <param name="indentPt">The indent.</param>
    /// <param name="advances">The advances of the cell's font.</param>
    /// <returns>The box.</returns>
    /// <remarks>
    /// Read off eleven formats in two widths. A number without a fill is underlined where its digits are; everything else
    /// from margin to margin, less what the format keeps free at either end.
    /// </remarks>
    private static ContentBox UnderlinedBox(
        IReadOnlyList<OutSegment> segments,
        CellDisplay display,
        bool filled,
        HorizontalRule horizontal,
        ContentBox text,
        double widthPt,
        CellMargins margins,
        double pixelPt,
        double takenPt,
        double indentPt,
        CellAdvances advances)
    {
        double first = segments[0] is OutSkip opening ? advances.Of(opening.Ch) : 0.0;
        double last = segments[^1] is OutSkip closing ? advances.Of(closing.Ch) : 0.0;
        if (filled || display.Class != ValueClass.Number)
        {
            double left = margins.LeftPt + takenPt + first + (horizontal.Edge == ContentEdge.Left ? indentPt : 0.0);
            double right = widthPt - margins.LeftPt + (UnderlinePastPx * pixelPt) - last - (horizontal.Edge == ContentEdge.Right ? indentPt : 0.0);
            return new ContentBox(left, Math.Max(0.0, right - left));
        }

        double behind = 0.0;
        for (int at = segments.Count - 1; at >= 0; at--)
        {
            switch (segments[at])
            {
                case OutSkip skip:
                    behind += advances.Of(skip.Ch);
                    break;

                case OutText part:
                    for (int index = part.Text.Length - 1; index >= 0; index--)
                    {
                        if (char.IsAsciiDigit(part.Text[index]))
                        {
                            return Digits();
                        }

                        behind += advances.Of(part.Text[index]);
                    }

                    break;

                default:
                    break;
            }
        }

        // The hashes in place of a number, and a format that shows none of its digits.
        return text;

        ContentBox Digits()
        {
            if (behind == 0.0)
            {
                return text;
            }

            double before = segments[0] is OutText { Text: [char sign, ..] } && !char.IsAsciiDigit(sign) ? advances.Of(sign) : first;
            return new ContentBox(text.LeftPt + before, Math.Max(0.0, text.WidthPt - before - behind));
        }
    }

    /// <summary>
    /// FS-03 §8.6's stacked branch — <c>@textRotation="255"</c> — as one column of upright grapheme
    /// clusters, placed in the cell by §8.2 and §8.3.
    /// </summary>
    /// <param name="site">The cell and what the rules read.</param>
    /// <param name="segments">The display, with FS-02 §17's width rules already applied.</param>
    /// <param name="display">The display it came from, for FS-02 §14's colour override.</param>
    /// <param name="alignment">The cell's alignment.</param>
    /// <param name="horizontal">§8.2's row, resolved.</param>
    /// <param name="font">The cell font.</param>
    /// <param name="inner">§8.1's inner box.</param>
    /// <param name="indentPt">§8.4's indent, already zero where the alignment ignores it.</param>
    /// <param name="location">The cell, for the entries FS-06 §9's shaper records.</param>
    /// <param name="record">The cell's share of the report, for this drawing of it.</param>
    /// <returns>The stack's ops and clip, or <see langword="null"/> for a cell whose display has no characters.</returns>
    /// <remarks>
    /// <para>
    /// <b>The stack is FS-06 §9's and none of it is computed here.</b> §8.6's stacked paragraph and
    /// FS-06 §9 state one algorithm between them — split into UAX&#160;#29 grapheme clusters, shape
    /// each in isolation, stack top to bottom at pitch <c>lineHeightPt</c>, centre each cluster on
    /// the stack axis by its own shaped advance, and put cluster <c>k</c>'s baseline at
    /// <c>stackTop + Ascent × sizePt + k × pitch</c> — and <see cref="TextShaper.ShapeVertical"/> is
    /// that algorithm. Segmenting here instead would be the thing the front already refuses for
    /// <see cref="LineBreaker"/>: a wrong cluster boundary moves a cluster count, which moves a row
    /// height (§3.2), which moves a page count, and Unicode segmentation is the FS-06 front's.
    /// </para>
    /// <para>
    /// <b>What §8.6 leaves to this side is where the column goes</b>, and it is the one thing FS-06
    /// §9 declines to say (<c>VerticalStackOrigin</c>: "the cell rect, its text insets and its
    /// horizontal and vertical alignment are FS-03's"). §8.6 gives the column its width — "as wide as
    /// the widest cluster" — and its height follows from the pitch it also gives; those two make a
    /// block, and a block is what §8.2 and §8.3 place. So the column is anchored exactly as a block
    /// of lines is: §8.3 for <c>stackTop</c>, with the same M4 fallback and the same <b>W3010</b>,
    /// and §8.2's edge for the column's left, from which the axis is its middle.
    /// </para>
    /// <para>
    /// <b>Shaped once, at the stack's own origin, and translated.</b> The column's width is the
    /// widest cluster's advance and no caller can know it before the clusters are shaped — so the
    /// alternatives were to shape twice or to place afterwards. Twice is not available: every
    /// <see cref="TextShaper.ShapeVertical"/> call records FS-06 §6.7's per-cell entries and §9's own
    /// <c>F-TXT-vertical</c>, and FS-09 §6 aggregates by (id, status) with locations, so a second
    /// call would report one cell as two. The translation is the same one every horizontal segment
    /// already takes (<see cref="Pieces.Place"/>), and it is applied to the rules as well as the
    /// glyphs, so the two cannot come apart.
    /// </para>
    /// <para>
    /// <b>Three things §8.6 does not say about a stacked cell are decided here and recorded in FS-03
    /// OPEN-44</b>, not inferred from Excel: §8.2's <c>fill</c> and <c>centerContinuous</c> rows are
    /// written about repeating and centring "the string" horizontally and a stacked cell draws none
    /// horizontally, so each is taken at its edge alone — one column, in the anchor's own inner box;
    /// §8.5 does not run, because §8.6 divides this cell into clusters instead of lines; and §8.8's
    /// spill does not, because its subject is a line wider than <c>wIn</c>. A column wider than the
    /// inner box is clipped by §8.10 below, which is what a cell whose every neighbour refused comes
    /// to anyway.
    /// </para>
    /// <para>
    /// <b>The hard break disappears, and that is FS-06 §6.1 rather than a rule invented here.</b>
    /// §6.1 drops C0 controls before §9 cuts anything, so U+000A never reaches the segmenter and a
    /// stacked cell has no empty cluster where its LF was. That is the only reading §8.6's stacked
    /// paragraph supports — it counts clusters, not lines — and it is why §8.5's step 1 is not run
    /// over this branch either.
    /// </para>
    /// <para>
    /// <b>Rich runs demote to the cell font, and a cell that loses one says so.</b> FS-06 §9 is
    /// written over text at one size in one font — its pitch and its first baseline are both
    /// functions of a single <c>sizePt</c> and a single <c>Ascent</c> — so a stack of differently
    /// styled runs has no baseline the FS states, and <see cref="TextShaper.ShapeVertical"/>'s
    /// signature says as much. A cell whose FS-02 §12 rule 3 runs would have been re-applied on the
    /// horizontal path is therefore drawn in the cell font here, which is a deviation this pass
    /// decides and so a <c>ReportBuilder</c> entry at the decision (FS-00 §3 R2):
    /// <c>F-LAY-stacked</c> <c>approximated</c> with <see cref="StackedRichTextApproximatedDetail"/>.
    /// No <b>W3xxx</b> beside it — §16's table has no row for it and FS-00 §15 rule 2 bans inventing
    /// one.
    /// </para>
    /// </remarks>
    private CellContent? Stacked(
        CellSite site,
        IReadOnlyList<OutSegment> segments,
        CellDisplay display,
        CellAlignment alignment,
        HorizontalRule horizontal,
        CellFont font,
        InnerBox inner,
        double indentPt,
        ReportLocation location,
        CellRecord record)
    {
        string text = StackedText(segments);
        uint rgba = CellFonts.TextRgba(font, display.ColorOverride, runColor: null);

        ShapedVerticalText stack = _shaper.ShapeVertical(
            text,
            font.Key,
            font.SizePt,
            rgba,
            new VerticalStackOrigin(0.0, 0.0),
            location,
            record.Occasion);

        // §8.3, with §8.2's own M4 fallback beside it — the same two lines the line-block path runs.
        // Settled before the empty arm below, because the entries that go with it are owed either
        // way: see there.
        VerticalAlignment vertical = alignment.Vertical;
        bool verticalApproximated = vertical is VerticalAlignment.Justify or VerticalAlignment.Distributed;
        if (verticalApproximated)
        {
            vertical = VerticalAlignment.Top;
        }

        // §8.2–§8.4's entries and §8.6's own, before anything is placed: they are decisions this
        // section made about this cell, and it made them whether or not a glyph survived — the
        // alignment was resolved, the M4 fallback was taken or not, the indent was applied. The
        // line-block path records them for a cell whose every line was empty (its loop places
        // nothing and its `Report` call is unconditional), and a stacked cell whose text FS-06 §6.1
        // filtered away is that same cell with a rotation on it. Recording them in one place and not
        // the other would make the report say the two cells were laid out by different sections.
        Report(horizontal, alignment, verticalApproximated, indentPt > 0.0, record);
        ReportStacked(segments, site.Cell.Value, display, font, record);

        // A display of nothing but characters FS-06 §6.1 dropped shapes to no clusters at all — the
        // reachable shape is text that is nothing but hard breaks, which `IsVisible` admits and §6.1
        // then empties. It occupies no block and draws no op.
        //
        // FS-06 §9's own id is NOT recorded for it, and that asymmetry with the entries above is the
        // FS's rather than this pass's: `TextShaper.ShapeVertical` writes `F-TXT-vertical` for a
        // stack that drew ops, on FS-06's stance that an entry is about what was drawn, while §8.2
        // and §8.3 are about how a cell was aligned. Both are asked here and each answers for itself.
        if (stack.Clusters.Count == 0)
        {
            return null;
        }

        // §8.6: "each cluster horizontally centered in a column as wide as the widest cluster;
        // vertical pitch = lineHeight". The height is the pitch times the number of clusters, which
        // is the same expression the section states the row's auto-height need as.
        double blockWidthPt = 0.0;
        foreach (StackedCluster cluster in stack.Clusters)
        {
            blockWidthPt = Math.Max(blockWidthPt, cluster.AdvancePt);
        }

        double blockHeightPt = stack.Clusters.Count * stack.PitchPt;

        // §8.4: an indent moves a stack along its letters, away from the edge §8.3 puts it at, and not to the side.
        double stackTopPt = ContentGeometry.BlockTop(vertical, inner.TopPt, inner.HeightPt, blockHeightPt) + vertical switch
        {
            VerticalAlignment.Top => indentPt,
            VerticalAlignment.Bottom => -indentPt,
            _ => 0.0,
        };
        double leftPt = ContentGeometry.HorizontalStart(horizontal.Edge, inner.LeftPt, inner.WidthPt, blockWidthPt, indentPt: 0.0);
        double axisXPt = leftPt + (blockWidthPt / 2.0);

        // FS-06 §8 over §9's output: §8 draws "after the corresponding TextRun" and §9 emits "one
        // TextRun per cluster", so the two compose without a rule being invented for either. The
        // stack states one font and one size, so it asks for one decoration — the cell font's.
        RunDecoration decoration = CellFonts.Decoration(font, props: null);
        ContentBox content = ContentSpanOf(horizontal, inner, indentPt: 0.0);
        IReadOnlyList<IrOp> painted = decoration.Draws
            ? _decorator.DecorateStack(
                stack,
                decoration,
                new CellContentSpan(content.LeftPt - axisXPt, content.WidthPt),
                location,
                record.Occasion)
            : stack.Ops;

        List<IrOp> ops = new(painted.Count);
        foreach (IrOp op in painted)
        {
            ops.Add(ContentGeometry.Translate(op, axisXPt, stackTopPt));
        }

        // §8.10 against §8.8 step 3's rect with no admitted neighbour, which is the whole of what a
        // stacked cell's allowed rect is. Every cluster sits inside the column by construction — it
        // is centred on the axis by an advance no wider than the column — so the block's own extremes
        // are the column's.
        IrRect allowed = AllowedRect(site, inner.LeftPt, inner.WidthPt);
        IrRect? clip = ContentGeometry.Fits(
            leftPt, leftPt + blockWidthPt, stackTopPt, stackTopPt + blockHeightPt, allowed)
            ? null
            : allowed;

        return new CellContent(
            ops,
            clip,
            stack.Clusters.Count,
            RotatedHeightPt: null,
            StackedHeightPt: blockHeightPt);
    }

    /// <summary>
    /// FS-06 §8 over the placements §8.2 settled: each run's <c>text</c> ops, then the rules that
    /// cross it, translated to where the line was placed.
    /// </summary>
    /// <param name="pieces">The division, for what each segment's runs asked for.</param>
    /// <param name="shaped">The cell as FS-06 §6 shaped it.</param>
    /// <param name="placements">Where each drawn segment's pen starts, in the order §8.2 placed them.</param>
    /// <param name="content">§8.1/§8.4's content box, cell-local — the accounting kinds' span.</param>
    /// <param name="location">The cell.</param>
    /// <param name="occasion">
    /// Whether this drawing is the cell's first — <see cref="CellRecord.Occasion"/>, threaded here
    /// because the decorator's two entries are the cell's and this pass runs per page.
    /// </param>
    /// <returns>The cell's ops, in paint order.</returns>
    /// <remarks>
    /// <para>
    /// <b>One call for the cell, and it is what makes the count right.</b> <c>TextDecorator</c>
    /// records <c>F-TXT-underline</c> and <c>F-TXT-strike</c> once per <c>DecorateCell</c> call, and
    /// FS-09 §6 aggregates by (id, status) with locations — so a cell asked about per line would be
    /// counted once per line, and a <c>fill</c> alignment, which draws one segment <c>k</c> times,
    /// once per copy. Every placement of every line goes in together.
    /// </para>
    /// <para>
    /// <b>A placement is the unit rather than a segment, because the accounting span is.</b> FS-06
    /// §8's two accounting kinds span "the full cell content width … stated in the segment's own
    /// coordinates, since a wrapped and centred cell gives its segments different origins over one
    /// content box" — so the span is the one thing about a rule that changes between two copies of
    /// one shaped segment, and it is computed here by subtracting the placement's pen from the
    /// cell-local box. The four ordinary kinds span the run itself and are the same in every copy;
    /// asking about them per placement costs a walk and cannot answer differently.
    /// </para>
    /// <para>
    /// <b>A <c>fill</c> cell asking for an accounting kind draws <em>k</em> identical rules, and that
    /// is the rule read literally rather than a defect.</b> §8.2's <c>fill</c> row draws <c>k</c>
    /// whole copies of the string, so the segment is placed <c>k</c> times and §8's "a rule after the
    /// corresponding <c>TextRun</c>" owes one per copy. The four ordinary kinds then span the copy
    /// they cross and land where the glyphs did; an accounting kind spans the cell's content box,
    /// which does not move between copies — <see cref="ContentBox.LeftPt"/> is cell-local and the
    /// subtraction below is undone by the translation — so its <c>k</c> rects coincide exactly. They
    /// are byte-identical, deterministic, and paint what one rect paints (alpha compositing of one
    /// colour over itself is what §8's own paint-order note leans on), so nothing is approximated and
    /// nothing is reported. Collapsing them would be a rule about a construct FS-06 §8 does not
    /// mention, which is why the duplication is stated here rather than removed.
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
    private List<IrOp> Paint(
        Pieces pieces,
        ShapedCell shaped,
        List<SegmentPlacement> placements,
        ContentBox content,
        ReportLocation location,
        CellOccasion occasion)
    {
        if (!pieces.Decorated)
        {
            List<IrOp> plain = [];
            foreach (SegmentPlacement placement in placements)
            {
                foreach (IrTextOp op in shaped.Lines[placement.Segment].Ops)
                {
                    plain.Add(op with
                    {
                        XPt = placement.PenXPt + op.XPt,
                        YBaselinePt = placement.BaselinePt + op.YBaselinePt,
                    });
                }
            }

            return plain;
        }

        List<DecoratedSegment> decorated = new(placements.Count);
        foreach (SegmentPlacement placement in placements)
        {
            decorated.Add(new DecoratedSegment(
                shaped.Lines[placement.Segment],
                pieces.Decorations[placement.Segment],
                new CellContentSpan(content.LeftPt - placement.PenXPt, content.WidthPt)));
        }

        IReadOnlyList<IReadOnlyList<IrOp>> painted = _decorator.DecorateCell(decorated, location, occasion);

        List<IrOp> ops = [];
        for (int index = 0; index < placements.Count; index++)
        {
            SegmentPlacement placement = placements[index];
            foreach (IrOp op in painted[index])
            {
                ops.Add(ContentGeometry.Translate(op, placement.PenXPt, placement.BaselinePt));
            }
        }

        return ops;
    }

    /// <summary>
    /// FS-06 §8's accounting span as FS-03 states it: "cell inner rect minus FS-03 text insets and
    /// indent", cell-local.
    /// </summary>
    /// <param name="horizontal">§8.2's row, resolved — which edge the indent sits on.</param>
    /// <param name="inner">§8.1's inner box, insets already taken off.</param>
    /// <param name="indentPt">§8.4's indent, already zero where the alignment ignores it.</param>
    /// <returns>The content box.</returns>
    /// <remarks>
    /// <para>
    /// <b>Every term is FS-03's, which is why FS-06 §8 takes it as an input.</b> The rect is §8.1's
    /// <c>wIn</c> — the cell width less the 1.5 pt inset each side — and the indent comes off the
    /// edge §8.2's own rows put it on: "left edge of inner box + indent" moves the box's left,
    /// "right edge of inner box − indent" moves its right, and <c>center</c> takes none
    /// (<see cref="HorizontalRule.TakesIndent"/> has already answered which rows do). Either way the width is
    /// <c>wIn − indentPt</c>, which is the same expression §8.5's fill and §8.7's search are given.
    /// </para>
    /// <para>
    /// <b>It is the cell's own box even for a <c>centerContinuous</c> anchor</b>, whose text §8.2
    /// centres across a run of inner boxes: FS-06 §8 says "cell content width", the cell is the
    /// anchor, and widening the rule to the run would be a rule about a construct §8 never mentions.
    /// FS-03 <b>OPEN-44</b> records it with the other unstated compositions.
    /// </para>
    /// <para>
    /// The width is floored at zero because a cell narrower than its own insets has a negative
    /// <c>wIn</c> (<see cref="ContentGeometry.InnerWidth"/> admits it and leaves it to the callers),
    /// and a span is a length: <c>CellContentSpan</c> refuses a negative one at its boundary. A
    /// zero-width span draws no rule, which is what a cell with no content box has room for.
    /// </para>
    /// </remarks>
    private static ContentBox ContentSpanOf(HorizontalRule horizontal, InnerBox inner, double indentPt) =>
        new(
            inner.LeftPt + (horizontal.Edge == ContentEdge.Left ? indentPt : 0.0),
            Math.Max(0.0, inner.WidthPt - indentPt));

    /// <summary>The characters a stacked cell draws: its display's text, in display order.</summary>
    /// <param name="segments">The display, with FS-02 §17's width rules already applied.</param>
    /// <returns>The text to stack.</returns>
    /// <remarks>
    /// An FS-02 §17 skip is "pen movement, draws nothing", and a stack advances downwards by one
    /// pitch per cluster rather than rightwards by an advance — so a horizontal pen movement has
    /// nothing in a stack to move and contributes no cluster. That is the reading FS-03 <b>OPEN-44</b>
    /// records; §17 states the skip's effect in horizontal terms and §8.6 says nothing about it.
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
    /// <b>One entry per drawing.</b> FS-09 §6 aggregates by (id, status), so two entries at one location would count the cell
    /// twice, which is why neither this id nor <c>F-LAY-shrink</c> is written twice for one drawing.
    /// </para>
    /// <para>
    /// <b>It is always <c>rendered</c>.</b> Every arm of §8.5 is implemented — step 1's hard breaks, step 2's greedy fill,
    /// step 3's per-line shaping and step 4's no-spill — so what looks like a deviation is none: a single break-unit wider
    /// than the box is not an unwrapped line but the outcome step 2 states for it ("placed alone and overflows, clipped by
    /// §8.10"), and a faithful rendering of a stated rule earns no <c>ReportBuilder</c> entry beyond this one (FS-00 §3 R2).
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
    /// <param name="pieces">The division §8.5 made, which knows whether step 2 took a break.</param>
    /// <param name="loneUnitSpill">
    /// Whether a drawn line's own text is wider than <c>wIn − indentPt</c> — step 2's "a single
    /// break-unit wider than the line is placed alone and overflows", read off the page.
    /// </param>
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
    /// page knows the finished width of every line it drew, at the size it drew them, and
    /// <paramref name="loneUnitSpill"/> is the complement of the subtraction <c>ReportContent</c>'s
    /// own deviation already makes on that same line. Asking the fill to measure a lone unit instead
    /// would put a shaping on every one-word wrapped cell in the workbook to answer a question
    /// almost none of them raise.
    /// </para>
    /// <para>
    /// <b>No warning code</b> — FS-00 §8 closes the W5xxx set that would own it and FS-03 §16 has no
    /// row for it, so FS-00 §15 rule 2 bans inventing one. The occurrence is the whole of what
    /// FS-00 §3 R2 asks for. It is owed where Excel divides a script otherwise, or nobody has asked it:
    /// <see cref="DictionaryScriptDetail"/> knows which.
    /// </para>
    /// </remarks>
    private static void ReportLineBreak(Pieces pieces, bool loneUnitSpill, CellRecord record)
    {
        if (!pieces.SoftBreakTaken && !loneUnitSpill)
        {
            return;
        }

        if (DictionaryScriptDetail(LineBreaker.DictionaryScripts(pieces.Text())) is not { } detail)
        {
            return;
        }

        // Past both returns, so that a drawing this trigger passed over leaves the question for the
        // drawing it fires on. Both of its arms read THIS drawing's box — the fill is built at
        // `innerWidth − indentPt` and `loneUnitSpill` is measured against it — so under OPEN-43's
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
    /// display (literals around the <c>@</c>, a skip, a fill's copies) is the cell font's. One
    /// expression because two callers ask it: <see cref="Pieces.Of"/>, which styles the runs, and
    /// <see cref="ReportStacked"/>, which has to know whether the stacked branch took any away.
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

    /// <summary>
    /// §8.6's entry for a stacked cell: <c>F-LAY-stacked</c>, <c>rendered</c> unless FS-06 §9's
    /// one-font signature cost the cell its rich runs.
    /// </summary>
    /// <param name="segments">The display, with FS-02 §17's width rules already applied.</param>
    /// <param name="value">The cell's stored value — FS-02 §12 rule 3's subject.</param>
    /// <param name="display">The display it came from.</param>
    /// <param name="font">The cell font every run of the stack was drawn in.</param>
    /// <param name="record">The cell's share of the report, for this drawing of it.</param>
    /// <remarks>
    /// <para>
    /// <b>The test is the styled run the horizontal path would have built, against the one the stack
    /// drew</b> — <see cref="CellFonts.Run"/> and <see cref="CellFonts.Decoration"/> asked with the
    /// run's properties and asked with none. Comparing the two is exact where "does the cell carry
    /// rich runs" is not: a workbook may state an <c>rPr</c> that overrides nothing, and such a cell
    /// is drawn identically on both paths and has no deviation to report. Both records have value
    /// equality and the text is held constant, so what is compared is the style alone.
    /// </para>
    /// <para>
    /// FS-02 §12 rule 3's condition is <see cref="Pieces.Of"/>'s and is re-asked here rather than
    /// assumed: a display that is not exactly the runs' concatenation — literals around the
    /// <c>@</c>, a skip, a fill — demotes to the cell font on <em>both</em> paths, so the stack took
    /// nothing away from it and it earns the plain entry.
    /// </para>
    /// </remarks>
    private static void ReportStacked(
        IReadOnlyList<OutSegment> segments,
        ModelValue value,
        CellDisplay display,
        CellFont font,
        CellRecord record)
    {
        bool demoted = false;
        if (RichRuns(segments, value, display) is RichText rich)
        {
            StyledRun plain = CellFonts.Run(string.Empty, font, display.ColorOverride, props: null);
            RunDecoration plainDecoration = CellFonts.Decoration(font, props: null);

            foreach (RichRun run in rich.Runs)
            {
                if (CellFonts.Run(string.Empty, font, display.ColorOverride, run.Props) != plain
                    || CellFonts.Decoration(font, run.Props) != plainDecoration)
                {
                    demoted = true;
                    break;
                }
            }
        }

        record.Add(
            Features.F_LAY_Stacked,
            demoted ? FeatureStatus.Approximated : FeatureStatus.Rendered,
            demoted ? StackedRichTextApproximatedDetail : null);
    }

    /// <summary>The per-cell report entries §8.2–§8.4 owe, at the cell.</summary>
    private static void Report(
        HorizontalRule horizontal,
        CellAlignment alignment,
        bool verticalApproximated,
        bool indented,
        CellRecord record)
    {
        switch (horizontal.Kind)
        {
            case HorizontalKind.Fill:
                record.Add(Features.F_LAY_HalignFill, FeatureStatus.Rendered);
                break;
            case HorizontalKind.CenterContinuous:
                record.Add(Features.F_LAY_HalignCc, FeatureStatus.Rendered);
                break;
            default:
                if (!horizontal.Approximated)
                {
                    record.Add(Features.F_LAY_Halign, FeatureStatus.Rendered);
                }

                break;
        }

        if (horizontal.Approximated)
        {
            Warn(Token(alignment.Horizontal), HorizontalFallback, record);
        }

        if (verticalApproximated)
        {
            Warn(Token(alignment.Vertical), VerticalFallback, record);
        }
        else
        {
            record.Add(Features.F_LAY_Valign, FeatureStatus.Rendered);
        }

        // One occurrence per cell however many axes fell back: the id covers "horizontal & vertical",
        // and two entries at one location would count one cell twice.
        if (horizontal.Approximated || verticalApproximated)
        {
            record.Add(Features.F_LAY_HalignJustify, FeatureStatus.Approximated, JustifyApproximatedDetail);
        }

        if (indented)
        {
            record.Add(Features.F_LAY_Indent, FeatureStatus.Rendered);
        }
    }

    /// <summary>W3010, with the severity FS-03's own row assigns it.</summary>
    private static void Warn(string alignment, string fallback, CellRecord record) =>
        record.Warn(
            LayoutWarnings.AlignmentApproximated,
            LayoutWarnings.Severity(LayoutWarnings.AlignmentApproximated),
            [alignment, fallback]);

    /// <summary>The attribute token FS-01 §6.8 reads for a horizontal value — W3010's <c>{align}</c>.</summary>
    private static string Token(HorizontalAlignment alignment) => alignment switch
    {
        HorizontalAlignment.Justify => "justify",
        HorizontalAlignment.Distributed => "distributed",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Only the two M4 values take W3010."),
    };

    /// <summary>The attribute token FS-01 §6.8 reads for a vertical value — W3010's <c>{align}</c>.</summary>
    private static string Token(VerticalAlignment alignment) => alignment switch
    {
        VerticalAlignment.Justify => "justify",
        VerticalAlignment.Distributed => "distributed",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Only the two M4 values take W3010."),
    };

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
    /// subtracted to put it in the segment's (<see cref="CellContentSpan"/>).
    /// </summary>
    /// <param name="LeftPt">The content box's left edge, cell-local.</param>
    /// <param name="WidthPt">Its width; never negative.</param>
    private readonly record struct ContentBox(double LeftPt, double WidthPt);

    /// <summary>The three shapes §8.2's rows come in, once <c>general</c> is classified.</summary>
    /// <remarks>
    /// Internal rather than private because §8.8 step 1's direction table is keyed on it — <c>fill</c>
    /// and <c>centerContinuous</c> "never" spill, and the three edges each name a side — and that
    /// table belongs beside the walk it governs (<see cref="CellSpill.SidesOf"/>).
    /// </remarks>
    internal enum HorizontalKind
    {
        Edge,
        Fill,
        CenterContinuous,
    }

    /// <summary>
    /// §8.2's table, one row resolved: the shape of the rule, its edge where it has one, whether
    /// §8.4's indent applies, and whether the row is an M4 fallback that owes W3010.
    /// </summary>
    internal readonly record struct HorizontalRule(HorizontalKind Kind, ContentEdge Edge, bool TakesIndent, bool Approximated)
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
                ValueClass.Text => new(HorizontalKind.Edge, GeneralEdge(alignment.AngleDegrees, ContentEdge.Left), TakesIndent: true, Approximated: false),
                ValueClass.Number or ValueClass.Date => new(HorizontalKind.Edge, GeneralEdge(alignment.AngleDegrees, ContentEdge.Right), TakesIndent: true, Approximated: false),
                ValueClass.Boolean or ValueClass.Error => new(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false, Approximated: false),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(valueClass),
                    valueClass,
                    "A blank display has no content to align and is excluded before §8.2 is asked."),
            },
            HorizontalAlignment.Left => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: true, Approximated: false),
            HorizontalAlignment.Center => new(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false, Approximated: false),
            HorizontalAlignment.Right => new(HorizontalKind.Edge, ContentEdge.Right, TakesIndent: true, Approximated: false),
            HorizontalAlignment.Fill => new(
                HorizontalKind.Fill,
                alignment.AngleDegrees < 0 ? ContentEdge.Right : ContentEdge.Left,
                TakesIndent: false,
                Approximated: false),
            HorizontalAlignment.CenterContinuous => new(HorizontalKind.CenterContinuous, ContentEdge.Center, TakesIndent: false, Approximated: false),

            // M4: rendered as left, approximated, W3010.
            //
            // The two differ on the indent, and which question that answers is worth stating,
            // because §8.2's fallback for both rows is the same words ("render as left") and `left`
            // takes an indent. §8.4 admits the indent for `left`, `right` and `distributed` — a list of
            // *stated* alignments, and the alignment these cells state is `justify` and
            // `distributed`, not `left`. So the indent follows what the workbook asked for and not
            // what this release draws instead: `distributed` is on §8.4's list and keeps its indent,
            // `justify` is not on it and has none. Reading the fallback the other way — the drawn
            // alignment decides — would give `justify` an indent §8.4 never grants it, and would
            // make the M4 wrap sibling's arrival silently move the cell. Neither reading is stated
            // outright; this one is, here, and it is the one whose answer does not change when the
            // fallback does.
            HorizontalAlignment.Justify => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: false, Approximated: true),
            HorizontalAlignment.Distributed => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: true, Approximated: true),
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
        private readonly Dictionary<(char Character, double SizePt), double> _measured = [];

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
        /// that differ only in their <c>u</c> are the same <see cref="StyledRun"/> — see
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

                                    bool opens = !CarriesText(current);
                                    IReadOnlyList<StyledRun> printed = PrintedText.TabsApart(written[first..end], out IReadOnlyList<int> cut);
                                    List<int> origins = sources[line][first..end];
                                    current.Add(new Piece(texts.Count, NoSkip));
                                    texts.Add(printed);
                                    decorations.Add([.. cut.Select((from, run) => opens && run == 0 ? asked[origins[from]] : InsideLine(asked[origins[from]]))]);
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

        /// <summary>An accounting underline crosses the whole cell: one for each line is all of it.</summary>
        private static RunDecoration InsideLine(RunDecoration asked) =>
            asked.Underline is UnderlineKind.SingleAccounting or UnderlineKind.DoubleAccounting
                ? asked with { Underline = UnderlineKind.None }
                : asked;

        /// <summary>Whether a line has any text on it yet, or only FS-02 §17 skips.</summary>
        /// <param name="current">The pieces on the line.</param>
        /// <returns><see langword="true"/> when at least one of them is a text segment.</returns>
        private static bool CarriesText(List<Piece> current)
        {
            foreach (Piece piece in current)
            {
                if (piece.Segment >= 0)
                {
                    return true;
                }
            }

            return false;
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

        /// <summary>The advance of the first letters of one line, as many as have room.</summary>
        /// <param name="shaped">The cell as FS-06 shaped it, one entry per <see cref="Segments"/> member.</param>
        /// <param name="line">The line's index, below <see cref="LineCount"/>.</param>
        /// <param name="sizePt">The size the cell is drawn at.</param>
        /// <param name="roomPt">The room there is.</param>
        /// <returns>The advance, in points.</returns>
        internal double StartWidth(ShapedCell shaped, int line, double sizePt, double roomPt)
        {
            double width = 0.0;
            foreach (Piece piece in _lines[line])
            {
                IEnumerable<double> advances = piece.Segment < 0
                    ? [SkipWidth(piece, sizePt)]
                    : shaped.Lines[piece.Segment].Ops.SelectMany(static op => op.Glyphs).Select(static glyph => glyph.AdvPt);
                foreach (double advance in advances)
                {
                    if (width + advance > roomPt)
                    {
                        return width;
                    }

                    width += advance;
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
