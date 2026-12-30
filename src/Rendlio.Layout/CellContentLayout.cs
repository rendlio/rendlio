using System.Globalization;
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
/// The first column of the page segment the cell sits in — the title band or the body strip — which
/// a leftward §8.8 spill never passes ("the edge of the page strip").
/// </param>
/// <param name="LastColumn">
/// The last column of that segment, which a <c>centerContinuous</c> run never passes (§8.2) and a
/// rightward §8.8 spill never passes either.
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
/// §8.9's "every page draws it clipped to that page's slice" for a merged range this page draws part
/// of, in cell-local coordinates; <see langword="null"/> for anything the page draws whole, which is
/// every cell that is not a range crossing a strip or band boundary.
/// </param>
/// <param name="TrimmedColumns">
/// The print range's own first and last column when §4.2 <em>trimmed</em> that range out of the
/// sheet's significant cells; <see langword="null"/> when §4.1's explicit print area gave the
/// rectangle instead. It is the one thing that tells a §8.8 walk which ran out of columns whether it
/// stopped where the file did or where this engine's own trimming did — FS-03 <b>OPEN-46</b>, and
/// <see cref="CellSpill"/>'s remarks carry the reasoning. Never the page segment's edges, which
/// <see cref="FirstColumn"/> and <see cref="LastColumn"/> already are.
/// </param>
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
internal sealed record CellContent(
    IReadOnlyList<IrOp> Ops,
    IrRect? Clip,
    int LineCount,
    double? RotatedHeightPt,
    double? StackedHeightPt);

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
/// <b>The one angled cell that is still a deviation is one whose face has no outlines.</b> FS-06 §13
/// reads TrueType <c>glyf</c> records and not CFF charstrings, so an <c>OTTO</c> face answers
/// <see langword="false"/> to <c>TryOpen</c> and step 5 has nothing to flatten from (FS-06's own
/// OPEN-17, which names a charstring reader as the remedy and leaves what a consumer with no outline
/// records to that consumer's front). Such a cell is drawn upright and <b>says so</b>:
/// <c>F-LAY-rotation</c> <c>Unsupported</c> with <see cref="RotationNoOutlinesDetail"/>, and no
/// <b>W3xxx</b> beside it — FS-03's table has no row for an un-rotated cell and a code may not be
/// invented (CONTRIBUTING.md), and <b>W3017 is not it</b>, that row's own trigger being a run that
/// <em>was</em> emitted as outlines. No face FS-06 §2 bundles is CFF-flavoured and §1 admits one only
/// through <c>--fonts-dir</c> or the opt-in system scan, so the arm is stated rather than measured.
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
/// <b>§8.5 is whole, and one thing about that is worth stating.</b> Step 2's greedy fill consumes
/// <see cref="LineBreaker"/> and derives nothing itself — the front's ruling is that Unicode
/// segmentation comes from the FS-06 front and is never derived here, because a wrong break class
/// moves a line count, which moves a row height (§3.2 step 3), which moves a page count. The one
/// line the fill cannot narrow, a single break-unit wider than the box, is "placed alone and
/// overflows (clipped by §8.10)" — which is §8.5 step 2's own sentence about it, so the cell is
/// <c>Rendered</c> and no deviation is recorded for it. Two silences §8.5 leaves — whether Excel
/// breaks at the four non-LF mandatory breaks UAX #14 counts, and whether the trailing space LB7
/// glues to a unit is inside the width the fill compares — are FS-03 <b>OPEN-40</b> and are
/// implemented as the section's own words read, not as a guess at Excel. A third — how a display of
/// several pieces (FS-02 §1, §17) is filled, when it has no single "logical string" for step 2 to be
/// worded over — is <b>OPEN-41</b>, and the reading there is the one under which step 2's comparison
/// holds of the line rather than of a piece of it; see <see cref="Pieces.Of"/>. It is also where §8.5
/// <em>does</em> deviate: a §17 skip sharing a line with text — standing before it, after it, or
/// both — can put that line over the cell width when its text alone fits it, and because a skip
/// belongs to the line it was reached on and a line must carry at least one break-unit, no division
/// of the text takes it back. Such a cell is <c>Approximated</c>. The check is over every drawn
/// line's finished width rather than over any one stretch, precisely because the shape has more than
/// one arm — see <see cref="ReportContent"/>.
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
/// <b>Two silences §8.6 leaves, and neither is answered by inference.</b> Step 3 anchors the
/// <em>box</em> "per §8.2/§8.3 alignment (box, not baseline)" and says nothing about where a shorter
/// line sits inside a multi-line block — FS-03 <b>OPEN-47</b>, implemented as §8.2's own edge rule
/// against the block's own width, which is what the cell-local placement above already expresses
/// relative to the block's leftmost extreme, so no second alignment arithmetic exists to disagree
/// with the first. And neither this section nor FS-06 §8 says what an underline or a strikethrough
/// does to an angled run — FS-03 <b>OPEN-45</b>, implemented as the rule turning with the block: its
/// rect's four corners go through step 3's transform and it becomes the fourth <c>fillPath</c> that
/// row names. Both readings are recorded in the FS with the probe that would close them; neither is
/// a guess at Excel (CONTRIBUTING.md's first hard rule).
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
/// entry recorded from §8.5's own step 2 and carries no warning code, and <c>F-NUM-hash-fill</c>
/// <c>approximated</c> with <b>W3022</b> for a number §8.1's hinting budget drew clipped rather than
/// hashed, which is FS-02 §17 rule 4's arm decided here. FS-09 §6 aggregates the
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
/// two records whose cadence was noticed first. <b>Seven records are asked a question of their own</b>
/// — the ones whose trigger or status reads what the page handed the drawing rather than what the
/// cell states. Five read this drawing's box, which OPEN-43's rect can make differ between two
/// drawings of one anchor cell: §8.1's rescue and its slanted number, §8.7's floor, §8.5's forced spill and §8.5's
/// dictionary break. Two read the page <em>segment</em>, which §6.1's repeated title columns can make
/// differ between two drawings of one ordinary cell: §8.8's overflow into a neighbour and OPEN-46's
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
        "Justify and distributed alignment are M4: horizontally the cell is rendered left-aligned "
        + "and vertically top-aligned meanwhile (FS-03 §8.2, §8.3); W3010 beside this entry names "
        + "each alignment that took its fallback.";

    /// <summary>W3010's <c>{fallback}</c> for a horizontal justify or distributed (§8.2).</summary>
    internal const string HorizontalFallback = "left";

    /// <summary>W3010's <c>{fallback}</c> for a vertical justify or distributed (§8.3).</summary>
    internal const string VerticalFallback = "top";

    /// <summary>
    /// The detail every <c>F-LAY-rotation</c> <c>unsupported</c> occurrence carries: an angled cell
    /// drawn upright because the face its text resolved to carries no outlines to flatten.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Wording, not a code: FS-03's warning table has no <b>W3xxx</b> row for an un-rotated cell and
    /// one may not be invented (CONTRIBUTING.md); the feature entry is where FS-09 §6 carries this, and
    /// FS-09 keeps the first non-null detail per aggregate, so there is one wording per conversion.
    /// FS-03's <b>W3017</b> is not this either: its trigger is an angled run that <em>was</em>
    /// emitted as outlines, and this cell's was not.
    /// </para>
    /// <para>
    /// <b>It says what the face carries, never what this module consumes and never what exists in
    /// the tree.</b> The sentence this replaces read "this release's layout stage consumes none", and
    /// before that "no producer-side glyph-outline API exists to flatten from" — each true when
    /// written and each falsified by a change elsewhere (RE-1003 landed the producer; RE-1007
    /// consumes it). FS-09 puts this in the emitted report, so it is printed to whoever converts such
    /// a workbook; a claim about the <em>face</em> is one the cell that earns the entry establishes
    /// by itself, and is the only clause of the three that cannot be outlived.
    /// </para>
    /// </remarks>
    internal const string RotationNoOutlinesDetail =
        "Text with alignment/@textRotation in 1–180 is drawn upright: FS-03 §8.6 step 5 flattens an "
        + "angled run to fillPath ops from glyph outlines, and the face this cell's text resolved to "
        + "carries no TrueType outlines to take them from (FS-06 §13 reads glyf records and not CFF "
        + "charstrings — FS-06 OPEN-17). The cell's rotated bounding box is measured (FS-03 §8.6 "
        + "steps 1–4) and published to auto row height (§3.2); only the emission is upright.";

    /// <summary>
    /// The detail every <c>F-LAY-shrink</c> <c>approximated</c> occurrence carries — §8.7 step 4's
    /// floor, beside the <b>W3011</b> that names the cell.
    /// </summary>
    /// <remarks>
    /// It names the floor and nothing else, because after OPEN-4's rig run of 2026-11-28 the floor
    /// is the whole of that row: step 3's quantum was measured (1 % of the cell's own size) and the
    /// 0.25 pt this sentence used to call provisional is refuted. This string is shipped — it is the
    /// text a reader of the compat report is given for the one deviation §8.7 owns — so it states
    /// what is still open and does not inherit the row's old scope. <c>ShrinkFitTests</c> pins both
    /// halves, so the next constant to move here cannot leave the sentence behind.
    /// </remarks>
    internal const string ShrinkFloorApproximatedDetail =
        "Shrink-to-fit reached its floor and the text is still wider than the cell, so it is drawn at "
        + "the floor and clipped (FS-03 §8.7 step 4). The floor is provisional under FS-03 OPEN-4; "
        + "the quantization step is measured.";

    /// <summary>
    /// The detail every <c>F-LAY-wrap</c> <c>approximated</c> occurrence carries — the one line §8.5
    /// cannot keep inside the cell, and the only deviation the section owns (OPEN-41 arm (c)).
    /// </summary>
    /// <remarks>
    /// No warning code beside it: FS-03's §16 table has no row for a wrapped line that overflows,
    /// and FS-00 §15 rule 2 bans inventing one — "a module whose warning table has no row for the
    /// shape owes no warning". The entry is what R2 asks for, and it is counted against
    /// <c>F-LAY-wrap</c>, which is registered already.
    /// </remarks>
    internal const string WrapSkipOverflowApproximatedDetail =
        "A number-format skip (FS-02 §17) shares a line with text, and that line is wider than the "
        + "cell with the skip on it although its text alone fits — so §8.5 step 4's \"wrapped cells "
        + "never spill\" is broken and §8.10 clips the line. No division of the text avoids it: a skip "
        + "belongs to the line it was reached on and a line must carry at least one break-unit, so the "
        + "narrowest that line can be is the skips plus one unit. FS-03 OPEN-41 owns the rule and "
        + "names the probe that would close it.";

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
        "Vertically stacked text (alignment/@textRotation=\"255\") is drawn in the cell font, and this "
        + "cell's rich-text runs state a font, size, colour, vertAlign, underline or strike of their "
        + "own that was not applied. FS-06 §9 places a stack from a single size and a single ascent — "
        + "yBaseline of cluster k = stackTop + Ascent × sizePt + k × pitch — and states no baseline "
        + "for a stack whose runs differ, so the runs are rendered as the concatenated characters "
        + "(FS-02 §12 rule 3) at the cell font. FS-03 OPEN-44 owns the rule.";

    /// <summary>
    /// The detail every <c>F-LAY-spill</c> <c>approximated</c> occurrence carries — §8.8 step 2's
    /// walk stopped at the edge of a print range §4.2 trimmed, and the text is still wider than what
    /// that leaves (FS-03 OPEN-46).
    /// </summary>
    /// <remarks>
    /// No warning code beside it, for <see cref="WrapSkipOverflowApproximatedDetail"/>'s reason:
    /// FS-03's §16 table has no row for a clipped overflow and FS-00 §15 rule 2 bans inventing one.
    /// The entry is FS-00 §3 R2's "a <c>ReportBuilder</c> entry at the moment of decision", and it is
    /// counted against <c>F-LAY-spill</c>, which is registered already — the id's own
    /// <c>rendered</c> occurrences are the other arm of the same walk and aggregate separately
    /// (FS-09 §6 keys on id <em>and</em> status).
    /// </remarks>
    internal const string SpillTrimEdgeApproximatedDetail =
        "Text overflowing its column runs out of neighbours at the edge of the print range and is "
        + "clipped there (FS-03 §8.8 step 2, §8.10). The range was not stated by the workbook: §4.2 "
        + "trimmed it to the cells it calls significant, and no clause of §4.2 makes a cell "
        + "significant because another cell's overflow would reach it — so whether Excel widens the "
        + "automatic print range for overflow text decides whether this clip loses ink. FS-03 "
        + "OPEN-46 owns the rule and names the probe that would close it. A cell stopped by a "
        + "neighbour that holds a value, or by a page break inside the range, is clipped the same way "
        + "and is faithful; neither is counted here.";

    /// <summary>
    /// The detail every <c>F-NUM-hash-fill</c> <c>approximated</c> occurrence carries: §8.1's hinting
    /// budget declined FS-02 §17 rule 4 for this cell, beside the <b>W3022</b> that names it and both
    /// lengths, or a slanted number was replaced by <c>#</c> where Excel prints it.
    /// </summary>
    /// <remarks>
    /// It is <c>F-NUM-hash-fill</c> and not a new id because the behaviour that deviates is rule 4's:
    /// the cell would have hashed and does not. That id has never carried an occurrence — rule 4's
    /// own sentence keeps a faithful hash out of the report — so these entries are the whole of its
    /// count, and a cell past the budget still hashes and still records nothing.
    /// <para>
    /// A slanted number (<see cref="CellRecordArm.SlantedHash"/>) takes the same sentence, which
    /// therefore names both: the report keeps one detail for an id and a status (FS-09 §6), whichever
    /// cell comes first. <b>W3022</b> says which cells were drawn clipped.
    /// </para>
    /// </remarks>
    internal const string HashApproximatedDetail =
        "This number is too long for its cell, and this release does not decide about '#' as Excel does. "
        + "Where a W3022 names the cell, the number is over by less than 1 px per character and is drawn "
        + "clipped: the two lengths are not measured the same way, and Excel may print it or a row of '#' "
        + "(FS-03 §2.1, OPEN-57). Any other cell counted here holds a number written at a slant: Excel "
        + "prints it in full, over the cells beside it, and this release prints '#' repeats, because it "
        + "draws a turned cell inside its own cell only and would cut digits off (FS-03 §8.1, OPEN-59).";

    /// <summary>
    /// The <c>detail</c> an <c>F-TXT-linebreak</c> <c>approximated</c> occurrence carries, naming
    /// the scripts <see cref="LineBreaker.DictionaryScripts"/> found in the cell's text.
    /// </summary>
    /// <param name="scripts">
    /// The UCD <c>Script</c> values, in first-appearance order — never empty, since an empty answer
    /// is what makes a cell owe nothing.
    /// </param>
    /// <returns>The detail.</returns>
    /// <remarks>
    /// <b>Every script it found and not the first</b>, because a cell holding Thai and Khmer is
    /// ordinary in a glossary and a <c>detail</c> naming one of them would be true and incomplete.
    /// FS-09 §6 keeps the first non-null detail per aggregate, so what a report shows is the first
    /// such cell's scripts and the occurrence list is what says which cells there were.
    /// </remarks>
    internal static string DictionaryScriptDetail(IReadOnlyList<string> scripts) =>
        $"UAX #14 leaves line breaking for {string.Join(", ", scripts)} to a dictionary, and this engine "
        + "has none — it will not read the host's, because two machines must break one cell in the same "
        + "place (FS-00 §3 R4). So a run of one of those scripts offers no interior break opportunity "
        + "(FS-06 §12): this cell was divided at its spaces and nowhere else, and a run wider than the "
        + "column was placed alone and clipped by FS-03 §8.10 instead of wrapping. What desktop Excel "
        + "does with the same cell is unmeasured and is FS-06 OPEN-16.";

    private readonly TextShaper _shaper;
    private readonly TextDecorator _decorator;
    private readonly CellFonts _fonts;
    private readonly CellDisplayFormatter _display;
    private readonly StyleTable _styles;
    private readonly ReportBuilder _report;
    private readonly RotatedRunLedger _rotatedRuns = new();
    private readonly CellRecordLedger _cellRecords = new();

    /// <summary>Binds the pass to one conversion's shaper, fonts, formatter, styles and report.</summary>
    /// <param name="shaper">FS-06 §6's shaper for the conversion.</param>
    /// <param name="fonts">The cell-font resolution over the conversion's resolver.</param>
    /// <param name="display">The FS-02 seam.</param>
    /// <param name="styles">The workbook's style table.</param>
    /// <param name="report">The run's accumulator.</param>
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
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(shaper);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(report);

        _shaper = shaper;
        _decorator = new TextDecorator(report);
        _fonts = fonts;
        _display = display;
        _styles = styles;
        _report = report;
    }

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
    /// <see cref="CellRecordArm"/>'s seven among them, which the ledger answers a question of its own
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
    /// §8.1's hash-rule precondition: "not wrapped, upright, no shrink-that-fits".
    /// </summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <param name="shrinkThatFits">
    /// Whether §8.7 has a size that carries this display — <see cref="ShrinkFit.AnyFittingSize"/>,
    /// asked of FS-02 §17 rule 2's fill-less width, which is the width §8.1's own trigger is defined
    /// over. Always <see langword="false"/> for a cell §8.7's preconditions exclude.
    /// </param>
    /// <returns>Whether a numeric display wider than the inner box is replaced by <c>#</c> repeats.</returns>
    /// <remarks>
    /// <para>
    /// <b>The shrink half is the answer and not the question.</b> §8.1 does not say "no shrink asked
    /// for"; it says no shrink <em>that fits</em>, so a cell whose number §8.7 can size down is
    /// drawn small rather than hashed, and one whose number will not fit at any size §8.7 will draw
    /// is hashed like any other — the shrink having been tried and failed is precisely the condition
    /// the clause describes. The two orders compose without circling: where the shrink fits there is
    /// no hash, and where it does not the hash display replaces the number and fits the box by
    /// construction (FS-02 §17 rule 4's count), so the search that then runs over the resolved
    /// display exits at §8.7 step 1.
    /// </para>
    /// <para>
    /// <b>The column's width is asked of an upright cell alone.</b> Excel prints a turned and a stacked
    /// value in full, however narrow the column; what a turned one has to fit is the height of its row
    /// (<see cref="TurnedHashCount"/>).
    /// </para>
    /// <para>
    /// Whether the display is numeric is FS-02's (<see cref="CellDisplay.NumericHashEligible"/>) and
    /// is tested beside this.
    /// </para>
    /// </remarks>
    internal static bool HashRuleApplies(CellAlignment alignment, bool shrinkThatFits)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        return !alignment.WrapText && alignment.TextRotation == 0 && !shrinkThatFits;
    }

    /// <summary>How many <c>#</c> stand in a row too low for a turned value (§8.1).</summary>
    /// <param name="rowHeightPt">The height of the row, or of the merged range.</param>
    /// <param name="textHeightPt">The height of a line of the font with its insets.</param>
    /// <param name="hashAdvancePt">The advance of a <c>#</c>.</param>
    /// <param name="thetaDegrees">§8.6's angle, not 0.</param>
    /// <returns>The count; 0 when not one has room, and then nothing is drawn.</returns>
    /// <remarks>Read in Excel at 10, 45, 80 and 90 degrees in rows of 15 to 46 points.</remarks>
    internal static int TurnedHashCount(double rowHeightPt, double textHeightPt, double hashAdvancePt, int thetaDegrees)
    {
        double insets = Math.Abs(thetaDegrees) == 90 ? 2 * LayoutConstants.HorizontalTextInsetPt : 0;
        double room = rowHeightPt - insets - (textHeightPt * Math.Abs(DegreeTrig.Cos(thetaDegrees)));
        return hashAdvancePt > 0
            ? Math.Max(0, (int)Math.Floor((room + LayoutConstants.Eps) / (hashAdvancePt * Math.Abs(DegreeTrig.Sin(thetaDegrees)))))
            : 0;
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
    /// the stated <c>@textRotation</c> rather than against what is drawn, which is what keeps it a
    /// constant: §8.6 step 5 draws an angled cell turned, and a face carrying no outlines sends that
    /// same cell back to an upright drawing (<see cref="RotationNoOutlinesDetail"/>) — so a clause
    /// reading what is drawn would shrink a rotated cell or not depending on which font the host
    /// resolved. It takes the stacked 255 out too, which is §8.7's "rotation = 0" read as written.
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
    /// The horizontal axis only: §8.2's <c>justify</c> row says "wraps (implies wrap even if
    /// wrapText=0)" and <c>distributed</c> is "like justify", while §8.3's two same-named vertical
    /// values distribute leading between lines and say nothing about breaking them.
    /// </para>
    /// <para>
    /// <b>An angled cell is out, whatever it states.</b> §8.6 step 1 lays rotated text out as
    /// "unrotated lines (hard LF only; soft wrap is <b>not</b> applied to rotated text)", which is
    /// the narrower rule and wins over §8.5's trigger for the cells both describe. That is a
    /// provisional under OPEN-11 and is implemented rather than approximated, on the disposition
    /// this front already takes for OPEN-7's provisional — and took for OPEN-2's indent unit until
    /// the rig measured that row on 2026-11-28, which moved the number and not the status: what
    /// the row leaves open is which of two behaviours Excel has, not whether this one is faithfully
    /// drawn. It is visible in the report as an absence — a rotated cell whose line overflows earns
    /// no <c>F-LAY-wrap</c> entry <em>at all</em>, because no soft break was owed it, while the same
    /// text under the same <c>wrapText</c> without the angle is divided by step 2 and recorded
    /// <c>rendered</c> — and <c>LAY/rotation-wrap</c> is the fixture that pins that difference and
    /// the probe that settles the row. <b>Which is a claim only since §8.5 step 2 landed</b>: while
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
        return alignment.TextRotation == 0
            && (alignment.WrapText
                || alignment.Horizontal is HorizontalAlignment.Justify or HorizontalAlignment.Distributed);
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
    /// are two spellings of the rule — and the value is what <see cref="RotatedBlock"/> is built
    /// from.
    /// </remarks>
    internal static int? AngledRotation(CellAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        return alignment.AngleDegrees is int angle && angle != 0 ? angle : null;
    }

    /// <summary>Lays out one cell's content, or answers that the cell draws nothing.</summary>
    /// <param name="site">The cell and what the rules read.</param>
    /// <param name="measuresRow">
    /// Whether §3.2 asks, to learn how high the row has to be. A turned value is then laid out in full:
    /// §8.1 decides about its <c>#</c> on the page, where the row has its height.
    /// </param>
    /// <returns>The ops and clip in cell-local sheet space, or <see langword="null"/> for a cell with nothing to draw.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="site"/> is <see langword="null"/>.</exception>
    internal CellContent? Layout(CellSite site, bool measuresRow = false)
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
        // seven are the ones that ask the ledger a question of their own, further down, where the arm
        // is taken (`record.Arm(…)`).
        var record = new CellRecord(_report, location, _cellRecords, site.Sheet.Name, cellRef);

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

        // §5.9's and §5.10's showValue="0": the bar or the icon is the whole of what the cell shows.
        if (site.Look is { Hidden: true })
        {
            return null;
        }

        CellDisplay display = _display.Display(
            cell.Value,
            site.Format,
            site.Errors,
            location,
            site.Sheet.ShowZeros,
            site.Look is { ClaimsCode: true } coded ? coded.Format.NumberFormatCode : null);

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

        FontMetrics metrics = _fonts.MetricsOf(_fonts.Resolve(font.Key, location));

        double innerLeft = LayoutConstants.HorizontalTextInsetPt;
        double innerWidth = ContentGeometry.InnerWidth(site.WidthPt);
        double innerTop = LayoutConstants.VerticalTextInsetPt;
        double innerHeight = ContentGeometry.InnerHeight(site.HeightPt);
        var horizontal = HorizontalRule.Of(alignment.Horizontal, display.Class);

        // FS-04 §5.10: an icon takes its box off the cell's left side, and the value has the rest — a
        // number that fits the cell but not beside the icon becomes `#`. Centred text, across a selection
        // too, is still centred in the whole cell, so there the icon narrows what may fit and moves nothing.
        double iconPt = site.Look?.IconSidePt ?? 0.0;
        double besidePt = 0.0;
        if (horizontal is { Kind: HorizontalKind.Edge or HorizontalKind.CenterContinuous, Edge: ContentEdge.Center })
        {
            besidePt = iconPt;
        }
        else
        {
            innerLeft += iconPt;
            innerWidth -= iconPt;
        }

        var inner = new InnerBox(innerLeft, innerWidth, innerTop, innerHeight);
        var advances = new CellAdvances(_shaper, font, display.ColorOverride, location);

        // §8.4: applies to left, right and distributed only; the count is clamped before it is
        // multiplied. One unit is three space advances of the WORKBOOK'S NORMAL font — measured on
        // the rig for OPEN-2, and the font is the half of that reading worth being careful about.
        // The cell's own advance is deliberately NOT used: nine cells across three families and
        // three sizes gave one indent step in one workbook, and holding the cell font fixed while
        // varying only the Normal style moved it (probe record §2).
        double indentPt = horizontal.TakesIndent && alignment.Indent > 0
            ? ContentGeometry.IndentPt(
                alignment.Indent,
                new CellAdvances(_shaper, _fonts.Normal, display.ColorOverride, location).Of(' '))
            : 0.0;

        // FS-02 §17, in its numbered order: rule 2's W is the fixed segments' width, fills at 0;
        // rules 3 and 4 replace the whole display when a numeric one is wider than the inner box;
        // only a display that survives has the Fill paragraph expand its copies against the width
        // the fixed text left. (§17 numbers four rules; the fill is its own paragraph, not a fifth.)
        //
        // §17 rule 2's A is "column width minus padding and indent (FS-03)", where §8.1 words both
        // triggers against wIn alone — `> wIn + EPS` for the hash, `(wIn − otherContentW + EPS)` for
        // the fill — and §8.4 gives the indent a narrower job: it "reduces wIn for wrapping and
        // shrink-to-fit purposes". The two sentences disagree for a left- or right-aligned numeric
        // cell that states an indent, which hashes under one reading and renders under the other.
        // §8.1's is implemented, because §8 is the section that owns this decision and states it
        // twice in its own arithmetic; FS-03 OPEN-39 carries the reconciliation.
        //
        // What the row now records, and what this site cannot fix: under §8.1's reading the cell
        // does not merely render, it renders PAST THE CLIP. §8.2 places it at `wIn − indent` while
        // §8.10's wrapper is the whole inner box, so a cell that clears this trigger by fitting
        // `wIn` can still lose a whole advance off its leading edge with nothing in the report —
        // measured, `12345678` at `right indent="1"` in a 9.2-character column is cut by 7.062 pt
        // against a 5.5752 pt digit and no warning of any code is raised. §8.1's budget cannot
        // reach it: that arm is offered only to the cells this trigger chose. Closing it means
        // moving `A` itself, which is OPEN-39's ruling to make in both modules at once (FS-00 §15).
        IReadOnlyList<OutSegment> segments = display.Segments;

        // Rule 3's trigger, and nothing shaped for the page yet: a width decides what a numeric
        // cell draws, so that width is measured through TextShaper.Measure, which records none of
        // FS-06 §6.7's per-cell entries (§1's per-family ones still fire — RE-970, in FixedWidth).
        // Reading it off a shaping of the display instead would publish FS-06 §6.7's per-cell
        // entries for text a hashed cell then discards — and rule 4's own sentence is that "the
        // compat report is unaffected" by hashing. The measurement is asked for only where it can
        // change what is drawn, so a text cell and a wrapped or turned number are
        // shaped once and never measured (see FixedWidth's remarks).
        //
        // §8.7's own available width is `wIn − indent` and §8.1's hash trigger is `> wIn + EPS`;
        // both are asked here of the same fill-less display, so the "no shrink-that-fits" clause is
        // answered in the terms its own section states.
        bool wraps = WrapApplies(alignment);
        bool shrinks = ShrinkApplies(alignment);
        bool hashes = false;
        if (display.NumericHashEligible && HashRuleApplies(alignment, shrinkThatFits: false))
        {
            Func<double, LineMeasure> fixedWidth = FixedWidth(segments, cell.Value, display, font, advances, location);
            LineMeasure measured = fixedWidth(font.SizePt);
            double formattedWidth = measured.AdvancePt;
            if (formattedWidth > innerWidth - besidePt + LayoutConstants.Eps)
            {
                hashes = HashRuleApplies(
                    alignment,
                    shrinks && ShrinkFit.AnyFittingSize(
                        font.SizePt,
                        innerWidth - besidePt - indentPt,
                        sizePt => fixedWidth(sizePt).AdvancePt));

                // §8.1's hinting budget (OPEN-57), asked of the cells the trigger actually chose and
                // of no others: a shrink that fits has already answered, and a cell §8.7 can size
                // down is not one this arm has anything to say about. The budget is where the two
                // sides of the comparison stop being the same measurement — see
                // LayoutConstants.HintingBudgetPtPerAdvance — so a cell inside it is drawn, §8.10
                // clips it, and the deviation from FS-02 §17 rule 4 is recorded where it is decided.
                //
                // `measured.Advances` and not a count over `segments`: the budget bounds the width
                // this very call produced, and that width is the WIDEST LINE's, shaped. See
                // HintingBudgetPt's remarks for the two ways the segment count diverged from it.
                // `measured.NarrowestAdvancePt` is the second bound OPEN-57 asks for — what stops
                // §8.10's clip from removing a whole advance and printing a number this cell does not
                // hold. It is the WHOLE DISPLAY'S narrowest rather than the compared line's, because
                // §8.10 clips every line the cell draws; WidestMeasureAt's remarks give that argument
                // and the shape that breaks the narrower reading.
                //
                // `innerWidth - indentPt` and not `innerWidth`: the bound is about what §8.10
                // REMOVES, and §8.2 places the line against `wIn − indent` (ContentGeometry
                // .HorizontalStart, below) while §8.10's wrapper is the inner box and carries no
                // indent — so the clip takes `W − (wIn − indent)`, one whole indent unit more than
                // the trigger's own `W − wIn`, on the same side §8.2 put the overhang. Without the
                // subtraction the promise below is false by 7.460 pt per indent step at Carlito 11,
                // which is wider than any digit: measured through LayoutEngine, `12345678` in a
                // column whose `@width` is STATED as 8.43 — §2.2's `wIn` 41.25 pt, and NOT the
                // default column §2.3 derives at 64 px for `wIn` 45 pt, where this same cell is
                // inside its box, never reaches this arm, and is OPEN-39's silent case below — at
                // `horizontal="right" indent="1"` was rescued and then clipped by 10.812 pt, the
                // whole of its 5.5752 pt leading digit and most of the next, with a W3022 in the
                // report and the page reading `345678`. `indentPt` is already zero wherever §8.4
                // withholds the indent (`horizontal.TakesIndent`, above), so every other row is
                // untouched by this — `general`, `center`, `centerContinuous`, `fill` and `justify`
                // alike, which is HorizontalRule.Of's table exhausted — and the numeric cells the
                // NUM fixtures draw, all of them `general`, compare as before.
                //
                // This does NOT move OPEN-39. That row is about the TRIGGER's `A`, which stays
                // `wIn` alone on §8.1's reading; what changes here is the width the BOUND is
                // measured against, which §8.2 and §8.10 already fix between them. The two are
                // independent, and a cell below the trigger is still OPEN-39's — see that row for
                // the silent case this subtraction cannot reach.
                //
                // Not offered to `fill` at all, because the promise is about a number that is DRAWN
                // and §8.2's `fill` row draws only whole copies (ContentGeometry.FillCopies, below;
                // OPEN-8). Every display this arm rescues is wider than its box by construction, so
                // it would draw none: an empty box where rule 4 puts its hashes, under a W3022 that
                // says the number was drawn clipped — measured before this condition, `123` in a
                // 16.5 pt box drew no text op. Declined, the cell takes rule 4, whose hashes fit the
                // box wherever one `#` does, and the row draws them.
                if (hashes
                    && horizontal.Kind != HorizontalKind.Fill
                    && formattedWidth <= innerWidth - besidePt - indentPt
                        + HintingBudgetPt(measured.Advances, measured.NarrowestAdvancePt)
                        + LayoutConstants.Eps)
                {
                    hashes = false;
                    ReportHintingBudget(formattedWidth, innerWidth, cellRef, record);
                }
            }
        }
        else if (!measuresRow
            && display.NumericHashEligible
            && !alignment.WrapText
            && AngledRotation(alignment) is int angle)
        {
            LineMeasure measured = FixedWidth(segments, cell.Value, display, font, advances, location)(font.SizePt);
            double textHeight = metrics.LineHeightPt(font.SizePt) + (2 * LayoutConstants.VerticalTextInsetPt);
            var box = RotatedBlock.Of(measured.AdvancePt, textHeight, angle);
            double budget = HintingBudgetPt(measured.Advances, measured.NarrowestAdvancePt) * Math.Abs(box.SinTheta);
            if (measured.AdvancePt > 0 && box.HeightPt > site.HeightPt + budget + LayoutConstants.Eps)
            {
                // Longer than its row: as many `#` as the row has room for, which may be none.
                int count = TurnedHashCount(site.HeightPt, textHeight, advances.Of('#'), angle);
                segments = count > 0 ? [new OutText(new string('#', count))] : [];
            }
            else
            {
                if (box.HeightPt > site.HeightPt + LayoutConstants.Eps)
                {
                    ReportHintingBudget(box.HeightPt, site.HeightPt, cellRef, record);
                }

                // A slanted value wider than its cell: Excel draws it over the cells beside it, §8.6
                // step 4 cuts it. A word stays readable cut; a number that lost a digit is another one.
                if (Math.Abs(angle) != 90
                    && display.Class is ValueClass.Number or ValueClass.Date
                    && box.WidthPt > innerWidth - besidePt + LayoutConstants.Eps)
                {
                    hashes = true;
                    record.Arm(CellRecordArm.SlantedHash).Add(
                        Features.F_NUM_HashFill,
                        FeatureStatus.Approximated,
                        HashApproximatedDetail);
                }
            }
        }

        // FS-04 §5.10: a value of one character beside an icon stays, in the place of the `#`.
        bool stays = hashes && iconPt > 0.0 && segments is [OutText { Text.Length: 1 }];
        segments = WidthRules(segments, hashes && !stays, Math.Max(0.0, innerWidth - besidePt), advances.Of);

        // FS-04 §5.10: the `#` of a cell with an icon stand in the middle of the whole cell, whatever its
        // alignment is. Measured at seven font sizes under five alignments, and at nine widths.
        if (hashes && iconPt > 0.0 && besidePt == 0.0)
        {
            innerLeft -= iconPt;
            innerWidth += iconPt;
            inner = new InnerBox(innerLeft, innerWidth, innerTop, innerHeight);
            horizontal = new HorizontalRule(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false, horizontal.Approximated);
            indentPt = 0.0;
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
        LineFill? fill = wraps ? new LineFill(innerWidth - indentPt, Measurer(location)) : null;
        var pieces = Pieces.Of(segments, cell.Value, display, font, advances, fill);

        // §8.7 steps 1–4. The size is settled before anything is shaped for the page, because every
        // measurement after this one — the line height, the ascent, each line's advance — is of it.
        double sizePt = font.SizePt;
        ShrinkFitResult? shrink = null;
        if (shrinks)
        {
            shrink = ShrinkFit.Search(
                font.SizePt,
                innerWidth - besidePt - indentPt,
                size => pieces.WidestAt(size, Measurer(location)));
            sizePt = shrink.SizePt;
        }

        ShapedCell shaped = _shaper.ShapeCell(pieces.SegmentsAt(sizePt / font.SizePt), location, record.Occasion);

        // §8.3: "Content block height = lines × lineHeightPt"; justify and distributed take the top
        // fallback (M4). The line height is the drawn size's, so a shrunk cell's lines close up with
        // its glyphs — §8.7's "never changes row height" is about the row, which §3.2 sets from the
        // natural size, and not about the block inside it.
        VerticalAlignment vertical = alignment.Vertical;
        bool verticalApproximated = vertical is VerticalAlignment.Justify or VerticalAlignment.Distributed;
        if (verticalApproximated)
        {
            vertical = VerticalAlignment.Top;
        }

        double lineHeight = metrics.LineHeightPt(sizePt);
        double blockHeight = pieces.LineCount * lineHeight;
        double blockTop = ContentGeometry.BlockTop(vertical, innerTop, innerHeight, blockHeight);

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

        // §8.2's run "never crosses a merge", so a merged anchor's run is the range itself and its
        // union inner box is already `innerWidth` (§8.9 sized the site). Asking the walk here would
        // answer with the anchor's own column — the walk stops at the next member — and narrow the
        // box the section widened.
        if (horizontal.Kind == HorizontalKind.CenterContinuous && site.Merge is null)
        {
            int lastColumn = CenterContinuousRuns.LastColumn(site.Sheet, _styles, site.Row, cell, site.LastColumn, site.Merges);
            allowedWidth = ContentGeometry.InnerWidth(RunWidth(site.Grid, cell.Ref.Col1, lastColumn));
        }

        bool skipSpill = false;
        bool loneUnitSpill = false;

        // §8.6 step 1's `wB = max line advance`. Kept beside the extremes rather than read off them
        // because they are not the same number: `fill` draws whole copies upright, and its extremes span
        // them.
        double widestLinePt = 0.0;

        for (int line = 0; line < pieces.LineCount; line++)
        {
            double lineWidth = pieces.Width(shaped, line, sizePt);
            widestLinePt = Math.Max(widestLinePt, lineWidth);
            double baseline = ContentGeometry.Baseline(blockTop + (line * lineHeight), metrics, sizePt);

            // §8.5 step 4's "wrapped cells never spill", asked of every line that is drawn and at the
            // size it is drawn at — which is the only place all of §8.5's decisions have landed. See
            // ReportContent: a line over the box whose OWN TEXT fits it is one the §17 skips on it
            // pushed out, and no division of the text can take that back.
            //
            // The complement of that same subtraction is the OTHER half of §8.5's closing paragraph:
            // a line whose own text is over the box is step 2's "single break-unit … placed alone and
            // overflows", which the section licenses — and which is exactly the arm the dictionary
            // scripts are reported from, because a run with no interior opportunity NEEDED a break
            // and got none. See ReportLineBreak.
            if (wraps && lineWidth > innerWidth - indentPt + LayoutConstants.Eps)
            {
                bool textFits = lineWidth - pieces.SkipsWidth(line, sizePt) <= innerWidth - indentPt + LayoutConstants.Eps;
                skipSpill |= textFits;
                loneUnitSpill |= !textFits;
            }
            double left;
            double right;

            switch (horizontal.Kind)
            {
                case HorizontalKind.Edge:
                    left = ContentGeometry.HorizontalStart(horizontal.Edge, innerLeft, innerWidth, lineWidth, indentPt);
                    right = left + lineWidth;
                    pieces.Place(shaped, line, left, baseline, sizePt, placements);
                    break;

                case HorizontalKind.Fill:
                    // Whole copies, left-packed from the left inner edge; k = 0 draws nothing
                    // (OPEN-8). §8.2's row is stated over "the string"; a cell divided by §8.5 has
                    // one string per line, and each is repeated across the box it is drawn in —
                    // which is the only reading under which every other §8.2 row and this one mean
                    // the same thing once a cell has more than one line.
                    // A turned cell draws its string once, in a narrow column and in a wide one: that is
                    // what Excel prints of a file that states both.
                    int copies = AngledRotation(alignment) is null
                        ? ContentGeometry.FillCopies(innerWidth, lineWidth)
                        : 1;
                    left = innerLeft;
                    right = innerLeft + (copies * lineWidth);
                    for (int copy = 0; copy < copies; copy++)
                    {
                        pieces.Place(shaped, line, innerLeft + (copy * lineWidth), baseline, sizePt, placements);
                    }

                    break;

                case HorizontalKind.CenterContinuous:
                    left = ContentGeometry.HorizontalStart(ContentEdge.Center, innerLeft, allowedWidth, lineWidth, indentPt: 0.0);
                    right = left + lineWidth;
                    pieces.Place(shaped, line, left, baseline, sizePt, placements);
                    break;

                default:
                    throw new InvalidOperationException("FS-03 §8.2 has three shapes of horizontal rule.");
            }

            contentLeft = Math.Min(contentLeft, left);
            contentRight = Math.Max(contentRight, right);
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
        if (AngledRotation(alignment) is int theta)
        {
            var block = RotatedBlock.Of(widestLinePt, blockHeight, theta);
            double boxLeft = RotatedBoxLeft(horizontal, innerLeft, innerWidth, allowedWidth, block.WidthPt, indentPt);
            double boxTop = ContentGeometry.BlockTop(vertical, innerTop, innerHeight, block.HeightPt);

            rotatedHeightPt = block.HeightPt;

            // The transform alone. Where the turned ink LANDS cannot be settled here: it depends on
            // the ops, and FS-06 §8's rules are not emitted until below.
            turn = block.AnchoredAt(boxLeft, boxTop);
        }

        // §8.8. Six of the seven preconditions are CellSpill's; the seventh — "text wider than wIn" —
        // is the block this pass has just measured, and it is the widest drawn line rather than the
        // extremes above, for §8.6's reason: `fill` draws copies, and its extremes span them.
        SpillExtent spill = SpillExtent.None;
        if (CellSpill.Applies(alignment, display.Class, covering is not null, PrintRegions.HasContent(cell.Value))
            && widestLinePt > innerWidth + LayoutConstants.Eps)
        {
            spill = CellSpill.Extend(site, CellSpill.SidesOf(horizontal));

            // The occurrence is the overflow and not the candidacy. `F-LAY-spill` is registered as
            // "text overflow into neighbours", and nothing in a workbook selects it — FS-13 OPEN-18
            // classes it among the "layout consequences no markup selects" for exactly this reason —
            // so what there is to record is the consequence: this cell's text was let into a
            // neighbour's column. A cell whose every neighbour refused is one §8.10 clips to its own
            // inner box, which is what it would have done had §8.8 never been written, and it earns
            // no entry. That is the difference from `F-LAY-halign-cc`, whose id counts anchors
            // because a cell *states* centerContinuous whether or not a run joins it.
            //
            // It asks its own question rather than riding the drawing's gate, because the walk above
            // is bounded by the PAGE SEGMENT and §6.1 hands one non-merged cell two of those: where
            // the title columns begin before the print area's first column (SheetPaginator.GridRange
            // widens the grid for exactly that), the strip starting the area repeats no titles and
            // draws the cell in its body band, while every later strip draws it in the title band,
            // which reaches further left. So a drawing whose band admitted no neighbour would answer
            // for one whose band admits several, and a cell that spills on every page but the first
            // would have no `F-LAY-spill` row at all — CellRecordArm.SpillNeighbour.
            if (spill.Any)
            {
                record.Arm(CellRecordArm.SpillNeighbour).Add(Features.F_LAY_Spill, FeatureStatus.Rendered);
            }
        }

        Report(horizontal, alignment, verticalApproximated, indentPt > 0.0, record);
        ReportContent(wraps, pieces.LineCount, skipSpill, shrink, cellRef, record);
        ReportLineBreak(pieces, loneUnitSpill, record);

        // FS-06 §8, over the placements §8.2 has just settled: each run's text ops, then its rules.
        List<IrOp> ops = Paint(
            pieces,
            shaped,
            placements,
            ContentSpanOf(horizontal, inner, indentPt),
            location,
            record.Occasion);

        // §8.6 step 5, over exactly those ops. The block's left edge is `contentLeft` — under every
        // §8.2 row the widest line is the one that starts furthest left, so the extreme IS the
        // block's edge — and its top is §8.3's `blockTop`; together they take a cell-local point
        // into the frame RotatedPlacement.Map expects. That is also OPEN-47's answer: a shorter
        // line's offset inside the block is whatever §8.2 already gave it against the inner box,
        // measured from the block's own edge, so there is no second alignment rule here to disagree
        // with the first.
        IReadOnlyList<IrOp> content = ops;
        IrRect? turnedInk = null;
        if (turn is RotatedPlacement placement)
        {
            RotatedContent? flattened = RotatedRuns.Flatten(ops, placement, contentLeft, blockTop, _fonts);
            if (flattened is RotatedContent turned)
            {
                content = turned.Ops;

                // Measured from `ops` and not from `content`: the two describe the same ink, and the
                // pre-flattening list still says which part of it is a decoration rect and where
                // that rect's own sides are. After the turn every op is a path of mapped points.
                turnedInk = TurnedExtremes(
                    placement,
                    DrawnBlock(ops, contentLeft, contentRight, blockTop, blockHeight));

                record.Add(Features.F_LAY_Rotation, FeatureStatus.Rendered);

                // The count is the sheet's and the cadence is the sheet's; this pass runs per page,
                // so it hands the ledger a cell reference and the ledger decides (W3017, §16).
                _rotatedRuns.Record(site.Sheet.Name, cellRef, turned.Runs);
            }
            else
            {
                // No outlines to flatten from, so the cell keeps its upright ops and is measured
                // below as the upright cell it now is — the ink really is the block's.
                record.Add(Features.F_LAY_Rotation, FeatureStatus.Unsupported, RotationNoOutlinesDetail);
            }
        }

        // §8.10: the wrapper only where the content does not provably fit the allowed rect.
        //
        // For an upright cell the extremes are the TEXT's, and a decoration cannot move them: §8's
        // four underline rects sit below the baseline and its strike above it, so a rule is inside
        // the block's line box vertically; horizontally the ordinary kinds span the run they cross
        // and the accounting kinds span the content box, which is inside the inner box by
        // construction (ContentSpanOf).
        //
        // **That last clause is the one a rotation destroys**, which is why the turned arm cannot
        // reuse this reasoning: "inside the inner box" stops implying "inside the cell" the moment
        // the ink is turned about a corner of that box, so an accounting rule spanning a wide
        // column swings out of the cell while the text it decorates stays well inside. The turned
        // arm therefore measures the ops (DrawnBlock) rather than the text extremes above.
        //
        // For a flattened angled cell it is the TURNED extremes instead — §8.10's own scope sentence
        // covers "the fillPath ops of rotated text", and those ops sit where step 3's transform put
        // them rather than in the upright advance box that produced them. Measuring the upright box
        // would spare the wrapper a turned cell that overhangs its rect, which is §8.6 step 4's
        // "no spill, no overhang" going unenforced.
        IrRect allowed = AllowedRect(site, innerLeft, allowedWidth, spill);
        bool fits = turnedInk is IrRect turnedBox
            ? ContentGeometry.Fits(
                turnedBox.X,
                turnedBox.X + turnedBox.W,
                turnedBox.Y,
                turnedBox.Y + turnedBox.H,
                allowed)
            : ContentGeometry.Fits(contentLeft, contentRight, blockTop, blockTop + blockHeight, allowed);

        IrRect? clip = fits ? null : allowed;

        // OPEN-46, and it is asked here rather than beside the `rendered` occurrence above because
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
        if (spill.RightAtTrimEdge && contentRight > allowed.X + allowed.W + LayoutConstants.Eps)
        {
            record.Arm(CellRecordArm.SpillTrimEdge).Add(
                Features.F_LAY_Spill,
                FeatureStatus.Approximated,
                SpillTrimEdgeApproximatedDetail);
        }

        return new CellContent(content, clip, pieces.LineCount, rotatedHeightPt, StackedHeightPt: null);
    }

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
    /// measures. FS-06 §8's accounting rules are not inside them:
    /// <c>singleAccounting</c>/<c>doubleAccounting</c> span the <em>content box</em>
    /// (<see cref="ContentSpanOf"/> — the inner box less indent) and not the run they decorate, so
    /// on a short word in a wide column the rect runs far past <c>contentRight</c>. Upright that is
    /// harmless, the content box being inside the inner box by construction; turned it is not, and
    /// the rect is emitted as a <c>fillPath</c> like everything else.
    /// </para>
    /// <para>
    /// <b>Read off the rects that were emitted, never off <see cref="ContentSpanOf"/>.</b> An
    /// undecorated cell emits no rect and must keep the text's own extremes: widening every angled
    /// cell to the content box would put §8.10's wrapper on cells that need none — <c>rotation-45</c>
    /// among them — and move committed goldens for a decoration that is not there. Walking
    /// <paramref name="ops"/> is conditional by construction.
    /// </para>
    /// <para>
    /// The vertical union is taken for the same reason and costs the same: §8's rules sit inside the
    /// block's line box under every kind this pass emits today, so the union is <c>hB</c> in
    /// practice — but that is a fact about the current geometry rather than a rule either document
    /// states, and a reading of it that turns out wrong should widen a rect and not escape a clip.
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
    /// <b><c>fill</c> takes the left inner edge</b>, which is where its own row starts packing
    /// ("<c>k</c> whole copies, left-packed from the left inner edge"), and
    /// <b><c>centerContinuous</c> centres in the run's union</b>, which is the box §8.2 centred its
    /// lines in. Both are §8.2's rows read as they are written; neither row contemplates a turn, and
    /// FS-03 <b>OPEN-47</b> records that with the block-internal question it belongs to.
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
            HorizontalKind.Edge =>
                ContentGeometry.HorizontalStart(horizontal.Edge, innerLeft, innerWidth, boxWidthPt, indentPt),
            HorizontalKind.Fill => innerLeft,
            HorizontalKind.CenterContinuous =>
                ContentGeometry.HorizontalStart(ContentEdge.Center, innerLeft, allowedWidth, boxWidthPt, indentPt: 0.0),
            _ => throw new InvalidOperationException("FS-03 §8.2 has three shapes of horizontal rule."),
        };

    /// <summary>
    /// §8.8 step 3's allowed paint rect, with §8.9's slice clip applied to it — the rect §8.10 wraps
    /// the ops in when the block does not provably fit inside it.
    /// </summary>
    /// <param name="site">The cell, for its rect's width and height and for a merged range's slice clip.</param>
    /// <param name="innerLeft">§8.1's left inset.</param>
    /// <param name="allowedWidth">The box §8.2 placed the lines against — the inner width, or a <c>centerContinuous</c> run's union.</param>
    /// <param name="spill">§8.8 step 2's admitted widths, or <see cref="SpillExtent.None"/>.</param>
    /// <returns>The allowed rect, cell-local.</returns>
    /// <remarks>
    /// <para>
    /// <b>Step 3, verbatim: "the union of the own inner box and the admitted neighbours' full
    /// widths".</b> A union of rectangles is their bounding box, so an admitted neighbour carries the
    /// edge out to its own <em>outer</em> boundary and past the 1.5 pt inset §8.1 keeps — while the
    /// side that admitted nothing keeps that inset, because the own box is what the union is taken
    /// with there. A cell with no admitted neighbour therefore has exactly the rect it had before
    /// §8.8 existed.
    /// </para>
    /// <para>
    /// <b>Step 3's "then clipped to the page body" is already paid for.</b> §8.8 step 2's walk stops
    /// at the edge of the page segment (<see cref="CellSite.FirstColumn"/>,
    /// <see cref="CellSite.LastColumn"/>), so the rect cannot reach past what the page draws and
    /// "text never crosses a page/strip boundary" needs no second intersection here.
    /// </para>
    /// <para>
    /// <b>Vertically it is the cell rect and not the inner box</b> — §8.8 step 4: "Vertically, text
    /// is always clipped to the cell rect" — which for a merged anchor is the union rect §8.9 sized
    /// the site with.
    /// </para>
    /// <para>
    /// <b>§8.9's slice clip is the one intersection taken.</b> A merged range crossing a strip or
    /// band boundary is laid out once over the whole union and drawn "clipped to that page's slice",
    /// which is <see cref="CellSite.PaintLimit"/>; every other cell passes <see langword="null"/> and
    /// the rect is the union above, unchanged.
    /// </para>
    /// </remarks>
    private static IrRect AllowedRect(CellSite site, double innerLeft, double allowedWidth, SpillExtent spill)
    {
        double left = spill.LeftColumns > 0 ? -spill.LeftPt : innerLeft;
        double right = spill.RightColumns > 0 ? site.WidthPt + spill.RightPt : innerLeft + allowedWidth;
        var allowed = new IrRect(left, 0.0, Math.Max(0.0, right - left), site.HeightPt);

        if (site.PaintLimit is not IrRect slice)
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

        double stackTopPt = ContentGeometry.BlockTop(vertical, inner.TopPt, inner.HeightPt, blockHeightPt);
        double leftPt = ContentGeometry.HorizontalStart(
            horizontal.Edge, inner.LeftPt, inner.WidthPt, blockWidthPt, indentPt);
        double axisXPt = leftPt + (blockWidthPt / 2.0);

        // FS-06 §8 over §9's output: §8 draws "after the corresponding TextRun" and §9 emits "one
        // TextRun per cluster", so the two compose without a rule being invented for either. The
        // stack states one font and one size, so it asks for one decoration — the cell font's.
        RunDecoration decoration = CellFonts.Decoration(font, props: null);
        ContentBox content = ContentSpanOf(horizontal, inner, indentPt);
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
        IrRect allowed = AllowedRect(site, inner.LeftPt, inner.WidthPt, SpillExtent.None);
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
    /// "right edge of inner box − indent" moves its right, and <c>center</c> ignores the indent
    /// altogether (§8.4 admits it for <c>left</c>, <c>right</c> and <c>distributed</c> only, which
    /// <see cref="HorizontalRule.TakesIndent"/> has already answered). Either way the width is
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
    /// A fill has been expanded into ordinary characters by <see cref="WidthRules"/> already, and an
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

    /// <summary>
    /// <see cref="TextShaper.Measure"/> bound to one cell's location — the probe route §8.1's width
    /// rule and §8.7's search share.
    /// </summary>
    /// <remarks>
    /// <c>Measure</c> and not <c>ShapeCell</c>, and for the reason <see cref="FixedWidth"/> gives at
    /// length: a probe records none of FS-06 §6.7's per-cell entries, so §8.7's twenty-odd
    /// measurements of sizes the page never draws leave nothing in the report, and the one shaping
    /// that does draw records them once.
    /// </remarks>
    private Func<IReadOnlyList<StyledRun>, double> Measurer(ReportLocation location) =>
        runs => _shaper.Measure(runs, location).AdvancePt;

    /// <summary>The per-cell entries §8.5 and §8.7 owe, at the decisions this pass made.</summary>
    /// <param name="wraps">Whether §8.5's fill was asked for (<see cref="WrapApplies"/>).</param>
    /// <param name="lineCount">How many lines §8.5 divided the cell into.</param>
    /// <param name="skipSpill">
    /// Whether any drawn line came out over <c>wIn − indentPt</c> that its own text fits — an FS-02
    /// §17 skip on that line is then the only thing that put it there. §8.5's one deviation, and this
    /// entry's <c>approximated</c>.
    /// </param>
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
    /// <b>One entry per drawing, and the status is chosen once within it.</b> FS-09 §6 aggregates by
    /// (id, status), so two entries at one location would count the cell twice — which is why
    /// neither this id nor <c>F-LAY-shrink</c> is written twice for one drawing. Across drawings of
    /// one cell the two statuses are not interchangeable and do not share a gate: the
    /// <c>rendered</c> arm rides the drawing's, and the <c>approximated</c> one asks
    /// <see cref="CellRecordArm"/>'s own question, because only the latter reads this drawing's box.
    /// Under OPEN-43's rect a cell can therefore carry both — a faithful drawing and a deviating one,
    /// each recorded once — and that is the direction chosen deliberately: the alternative silences
    /// the deviation, which FS-00 §3 R2 does not admit. Every shape but that rect's hands each
    /// drawing the same box and so still yields exactly one entry <em>for these two ids</em>: the box
    /// is what §8.5 and §8.7 read, and it is not the pass's only page-scoped input — §8.8's pair is
    /// keyed on the page segment and carries the same split for the same reason
    /// (<see cref="CellRecordArm"/>).
    /// </para>
    /// <para>
    /// <b>It is <c>rendered</c> unless a drawn line spilled that did not have to.</b> Every arm of
    /// §8.5 is implemented — step 1's hard breaks, step 2's greedy fill over UAX #14, step 3's
    /// per-line shaping and step 4's no-spill — so most of what looks like a deviation is not one: a
    /// single break-unit wider than the box is not an unwrapped line but the outcome step 2 states
    /// for it ("placed alone and overflows, clipped by §8.10"), and a faithful rendering of a stated
    /// rule earns no <c>ReportBuilder</c> entry beyond this one (FS-00 §3 R2).
    /// </para>
    /// <para>
    /// <b>The exception is a line an FS-02 §17 skip pushed out</b>, and the two are told apart by one
    /// subtraction: a line over <c>wIn − indentPt</c> whose <em>own text</em> would have fitted is a
    /// line the skips on it put outside, which step 2 licenses nothing about. It is forced rather
    /// than chosen — a skip belongs to the line it was reached on, and a line must carry at least one
    /// break-unit, so the narrowest such a line can be made is still <c>skips + one unit</c> — and
    /// forced is precisely what obliges the entry: <c>approximated</c>, with
    /// <see cref="WrapSkipOverflowApproximatedDetail"/>, and with no warning code beside it because
    /// §16's table has no row for the shape and FS-00 §15 rule 2 bans inventing one. FS-03
    /// <b>OPEN-41</b> owns the rule.
    /// </para>
    /// <para>
    /// <b>Asked of every drawn line, and not of a stretch.</b> §8.5 step 2 places a line's first
    /// break-unit <em>unmeasured</em> — that is the step's own rule, and it is what stops the fill
    /// choosing the empty prefix and looping — so the line a break opens is never compared with
    /// anything, at <em>either</em> end of a stretch: the skips before it are inside the width the
    /// fill subtracted but not inside any comparison, and the skips after it glue onto whatever the
    /// last break opened. A per-stretch check answers one end and silently misses the other. The
    /// finished width of a drawn line, at the size it is drawn at, is the one place every one of
    /// §8.5's decisions has already landed.
    /// </para>
    /// </remarks>
    private static void ReportContent(
        bool wraps,
        int lineCount,
        bool skipSpill,
        ShrinkFitResult? shrink,
        string cellRef,
        CellRecord record)
    {
        if (wraps || lineCount > 1)
        {
            // The trigger rides the drawing's gate and the deviation does not, because the two read
            // different things: "wrapped, or more than one line" is the cell's flag and its hard
            // breaks, while `skipSpill` is a line measured against THIS drawing's box (see the loop
            // in Layout). Under OPEN-43's rect those differ, so a drawing whose box every line fits
            // would otherwise record `rendered` and leave the narrower drawing's forced spill with
            // no row anywhere — CellRecordArm.
            if (skipSpill)
            {
                record.Arm(CellRecordArm.WrapSkipSpill).Add(
                    Features.F_LAY_Wrap,
                    FeatureStatus.Approximated,
                    WrapSkipOverflowApproximatedDetail);
            }
            else
            {
                record.Add(Features.F_LAY_Wrap, FeatureStatus.Rendered);
            }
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
    /// FS-00 §3 R2 asks for. What desktop Excel does with the same cell is unmeasured and is FS-06
    /// <b>OPEN-16</b> (b); its answer may change the remedy — a bundled break table instead of this
    /// entry — but not whether the deviation is reported.
    /// </para>
    /// </remarks>
    private static void ReportLineBreak(Pieces pieces, bool loneUnitSpill, CellRecord record)
    {
        if (!pieces.SoftBreakTaken && !loneUnitSpill)
        {
            return;
        }

        IReadOnlyList<string> scripts = LineBreaker.DictionaryScripts(pieces.Text());
        if (scripts.Count == 0)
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
            .Add(Features.F_TXT_Linebreak, FeatureStatus.Approximated, DictionaryScriptDetail(scripts));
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

    /// <summary>
    /// FS-02 §17 rule 2's <c>W</c> as a function of the font size: the display's fixed segments'
    /// width, fills counted at 0, measured through <see cref="TextShaper.Measure"/> — which records
    /// none of FS-06 §6.7's per-cell entries, and is not silent altogether (see below).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A function of the size, because two rules ask it at two sizes.</b> §8.1's hash trigger
    /// asks at the cell font's own size and §8.7's "no shrink-that-fits" clause asks at the floor;
    /// both are the same width of the same display, so they are one expression evaluated twice
    /// rather than two spellings that could drift. The display is divided into lines first (§8.5),
    /// and the answer is the <em>widest</em> line — which for a display with no hard break, the case
    /// every number a format code produces is, is that one line's width and the number this returned
    /// before §8.5 landed. Summing across a line break would be a width no line has.
    /// </para>
    /// <para>
    /// "Fills at 0" is why the fill is dropped before the display is divided rather than measured and
    /// discarded: <see cref="Pieces"/> is the shape §6 shapes and an unresolved fill has no width to
    /// give it — the copies do not exist until the <b>Fill</b> paragraph has expanded them against a
    /// width this very number is an input to. A numeric cell whose code carries a <c>*</c> reaches
    /// here — rule 2 counts fills at 0, so the hash trigger is asked of a display whose copies do not
    /// exist yet — so this is a path a workbook takes and not a defensive one.
    /// </para>
    /// <para>
    /// <b>Measured and not read off the shaping that draws, even where the two are the same number.</b>
    /// For a display with no fill this width is the display's own, and <see cref="TextShaper"/>'s
    /// contract makes <c>Measure</c> and <c>Shape</c> agree over the same runs — so reading it off
    /// the pass's own <see cref="TextShaper.ShapeCell"/> call would save a shaping. It would also
    /// mean shaping a display before knowing whether the cell draws it, and <c>ShapeCell</c> writes
    /// FS-06 §6.7's three per-cell entries on every call: a hashed cell would then carry W5004's
    /// "rendered as placeholder", §6.3's W5005 and an <c>F-TXT-rtl</c> <c>Unsupported</c> earned by
    /// characters the page never shows. §17 rule 4 states the opposite outright ("the compat report
    /// is unaffected"). So the pass measures once and shapes once, for the page.
    /// </para>
    /// <para>
    /// <b>"Measures once" is not "reports nothing" — RE-970.</b> <see cref="TextShaper.Measure"/>
    /// withholds §6.7's <i>per-cell</i> entries and not FS-06 §1's <i>per-family</i> resolution
    /// reporting, which fires for any family a run needs — including one needed only by a
    /// format-code literal inside the display the <c>#</c> repeats then replace. So a hashed cell
    /// under such a code carries a second <c>fonts.substitutions[]</c> row whose only new content is
    /// a <c>Fallback</c> reason, its W5003 ("fell back to") and one more <c>F-TXT-resolution</c>
    /// occurrence, where the same value under a literal-free code draws the identical page and
    /// carries none of the three. That is the half of §17 rule 4 this call site does not yet meet,
    /// and it is recorded rather than claimed away: <c>CellContentLayoutTests</c>'
    /// <c>The_measurement_that_decides_the_hash_still_reports_the_families_the_page_never_shows</c>
    /// pins both arms, and <b>RE-970</b> owns the fix. It is not this section's to make: suppressing
    /// §1's report for a measurement without also suppressing <c>FontResolver</c>'s memo would lose
    /// the row for a later cell that <i>does</i> draw the family, so the change is FS-06's, in the
    /// same way §6.7's entries are.
    /// </para>
    /// <para>
    /// The cost is bounded by asking only where the answer can change what is drawn: the caller's
    /// trigger short-circuits on <see cref="CellDisplay.NumericHashEligible"/> and on
    /// <c>wrapText</c>, so text and wrapped numbers never reach here, and a
    /// shrink-to-fit number costs one more probe than a plain one — the floor, which
    /// <see cref="ShrinkFit.AnyFittingSize"/> asks once instead of searching. §8.7's own search adds
    /// its twenty to the same arrangement, over the resolved display, which is what <c>Measure</c>
    /// exists for; deferring §6.7's entries instead would need a report-later call on
    /// <see cref="TextShaper"/> that a caller can forget, which is the one thing <c>ShapeCell</c>'s
    /// remarks say its signature exists to prevent — an FS-06 change, not this section's.
    /// </para>
    /// </remarks>
    private Func<double, LineMeasure> FixedWidth(
        IReadOnlyList<OutSegment> segments,
        ModelValue value,
        CellDisplay display,
        CellFont font,
        CellAdvances advances,
        ReportLocation location)
    {
        // `fill: null` — §8.1's hash trigger is worded against the "formatted width", which is the
        // width of the display undivided, and its own precondition is a cell that is "not wrapped".
        // Handing §8.5's fill to the probe would answer a different question: how wide the widest
        // line of a *filled* block is, which is never above `wIn` and so would make the trigger
        // unreachable for exactly the numeric cells §8.1 wrote it for.
        //
        // `fill: null` does NOT mean one line: CellLines step 1 divides on a hard LF whatever the
        // fill is, so a numeric display carrying one is measured as the widest of its lines. That is
        // why the probe answers with a LineMeasure — §8.1's budget has to be the won line's `n` and
        // not the display's, or it bounds a width nobody measured (see WidestMeasureAt).
        var pieces = Pieces.Of(WithoutFill(segments), value, display, font, advances, fill: null);
        Func<IReadOnlyList<StyledRun>, SegmentMeasure> measure = ProbeMeasurer(location);

        return sizePt => pieces.WidestMeasureAt(sizePt, measure);
    }

    /// <summary>
    /// <see cref="Measurer"/>'s answer with the glyph count beside it — the shape §8.1's budget needs
    /// and the one §8.7's search does not.
    /// </summary>
    /// <param name="location">The cell, for the entries <see cref="TextShaper.Measure"/> may record.</param>
    /// <returns>A measurer over one segment's styled runs.</returns>
    /// <remarks>
    /// <para>
    /// The glyph count is read off the ops the measurement already produced
    /// (<c>ShapedLine.Ops</c> → <c>IrTextOp.Glyphs</c>), so it costs a walk of a list this call has in
    /// hand and no second shaping. It is the number of advances <c>ShapedLine.AdvancePt</c> is the sum
    /// of, which is the only count §8.1's derivation is about.
    /// </para>
    /// <para>
    /// <b>The narrowest advance comes off the same walk</b>, for the same reason and out of the same
    /// list: §8.1's whole-advance bound is a statement about the advances <em>this</em> width is made
    /// of, so a number arrived at any other way would bound something else. <b>Advances of zero are
    /// skipped</b> — a combining mark contributes no horizontal extent, so there is none of it for
    /// §8.10's clip to remove and a literal minimum would answer <c>0</c> and collapse the bound for
    /// every display carrying one.
    /// </para>
    /// </remarks>
    private Func<IReadOnlyList<StyledRun>, SegmentMeasure> ProbeMeasurer(ReportLocation location) =>
        runs =>
        {
            ShapedLine line = _shaper.Measure(runs, location);
            int glyphs = 0;
            double narrowest = 0.0;
            foreach (IrTextOp op in line.Ops)
            {
                glyphs += op.Glyphs.Count;
                foreach (IrGlyph glyph in op.Glyphs)
                {
                    if (glyph.AdvPt > 0.0 && (narrowest == 0.0 || glyph.AdvPt < narrowest))
                    {
                        narrowest = glyph.AdvPt;
                    }
                }
            }

            return new SegmentMeasure(line.AdvancePt, glyphs, narrowest);
        };

    /// <summary>
    /// §8.1's hinting budget: the lesser of <c>n × 0.75 pt</c> and one whole advance of the display,
    /// where <c>n</c> is the number of advances <c>W</c> was summed from.
    /// </summary>
    /// <param name="advances">
    /// §8.1's <c>n</c> — <see cref="Pieces.WidestMeasureAt"/>'s count for the line whose width is
    /// <c>W</c>, which is one per shaped glyph plus one per FS-02 §17 skip.
    /// </param>
    /// <param name="narrowestAdvancePt">
    /// The narrowest advance of the <b>whole display</b> carrying extent, in points; <c>0</c> where
    /// none of them does. The display's and not the compared line's, because §8.10 clips every line
    /// the cell draws — <see cref="Pieces.WidestMeasureAt"/>'s remarks give the argument.
    /// </param>
    /// <returns>
    /// The budget in points; <c>0</c> for a measurement summed from no advances, and never negative.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="advances"/> or <paramref name="narrowestAdvancePt"/> is negative.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>The second bound is what keeps the arm from printing a different number, and it is
    /// OPEN-57's own.</b> The per-advance bound scales with <c>n</c> while the divergence it models is
    /// per advance, so on a ten- or thirteen-glyph display it admits an overhang of more than one
    /// whole glyph — and §8.10 cuts that overhang off the <em>leading</em> side for the right
    /// alignment §8.2's <c>general</c> row gives a numeric class. The rescued cell then draws a
    /// value the page does not show: measured on this tree at <c>0bfed5a13</c>,
    /// <c>NUM/builtins</c>'s <c>8:42:27 AM</c> lost its <c>8</c> (7.019 pt clipped off a 5.5752 pt
    /// digit) and seven NUM fixtures printed an ISO date as <c>023-01-01</c>. A hash box is a
    /// deviation the reader can see; a wrong date is not, so the trade this arm makes against
    /// <c>########</c> is only available while the value survives the clip.
    /// </para>
    /// <para>
    /// <b>What the bound promises, exactly.</b> With the caller's comparison adding one
    /// <see cref="LayoutConstants.Eps"/> back, an overhang this budget admits is at most
    /// <c>narrowest − EPS</c>, so it is strictly narrower than every advance the display draws —
    /// which makes it impossible for §8.10 to remove the whole of any of them, on whichever side §8.2
    /// put the overhang (and on both, halved, for a <c>center</c>), <b>on every line</b> rather than
    /// only on the compared one: each line's own overhang is at most what the clip takes from the
    /// widest, so the one bound covers all of them once it is taken over all of them. It does <b>not</b> promise that every
    /// glyph is drawn whole: a wide leading digit can still lose the narrowest advance's worth of its
    /// left edge. It promises that no advance disappears, which is the clause FS-03 OPEN-57 asks for
    /// in those words ("the clip may not remove a whole advance"), and the alternative for a cell
    /// that fails it is the hash rather than the draw — also that row's.
    /// </para>
    /// <para>
    /// <b>It promises that only because the CALLER compares against <c>wIn − indent</c>.</b> This
    /// method returns a width and knows nothing about where §8.2 put the line; what makes the
    /// paragraph above true is that the arm subtracts §8.4's indent before adding this budget, since
    /// §8.10's wrapper is the inner box while §8.2 placed the line an indent inside it. Handed
    /// <c>wIn</c> instead, the same number admits an overhang a whole indent unit past its own bound
    /// — 7.460 pt at Carlito 11, wider than any digit — and the promise is simply false for the three
    /// rows §8.4 grants an indent to. That is a property of the comparison and not of the budget, so
    /// it is stated at the arm too; changing either without the other reopens it.
    /// </para>
    /// <para>
    /// <b>And only because the caller does not offer the arm to a <c>fill</c> cell.</b> A bound on
    /// the overhang is a statement about a display that is drawn, and §8.2's <c>fill</c> row draws
    /// only whole copies (<see cref="ContentGeometry.FillCopies"/>, OPEN-8), so a display wider than
    /// its box — which every display this arm rescues is — draws no copy at all. That row places
    /// neither an edge nor an overhang, so the list of sides above does not reach it; the caller's
    /// exclusion is what keeps "no advance disappears" true there, by sending the cell to the hash.
    /// </para>
    /// <para>
    /// <b>And it is a promise about rescued cells only.</b> A cell whose <c>W</c> is inside
    /// <c>wIn</c> is never offered to this arm, so no bound here is asked of it — and an indented one
    /// is still placed past the clip, losing a whole advance with nothing in the report. FS-03
    /// OPEN-39 owns that case, has the measurement, and is the row that can close it, because closing
    /// it means moving the trigger's own <c>A</c>.
    /// </para>
    /// <para>
    /// <b>The narrowest advance and not the leading one</b>, though the leading one is what the clip
    /// reaches for a right-aligned number. Three reasons, and the first is the deciding one:
    /// <c>LAY/spill</c>'s <c>Directions!A7</c> is 4.978 pt over on a 5.5752 pt leading digit, so a
    /// leading-advance bound would rescue the very cell OPEN-57 records as reading <c>.23457E+14</c>
    /// — a wrong number — and would have fixed nothing. The narrowest advance also needs no case
    /// analysis on §8.2 (<c>left</c> clips the trailing edge, <c>center</c> both), and it errs
    /// towards FS-02 §17 rule 4, which is the faithful behaviour this arm declines rather than a
    /// second deviation.
    /// </para>
    /// <para>
    /// Both bounds stay <b>provisional under OPEN-57</b> and neither may be tuned: what replaces
    /// them is a reading of Excel's own text-side measure on the FS-13 §2.1 rig, and moving either
    /// for any other reason is the guess about Excel's behaviour CONTRIBUTING.md's first hard rule forbids.
    /// </para>
    /// <para>
    /// <b>The count is the measured one, and it has to be.</b> §8.1's derivation is that a
    /// whole-pixel advance differs from the unhinted one by under 1 px, so <c>n</c> advances differ
    /// by under <c>n</c> px — an argument about the advances the compared width is <em>made of</em>.
    /// Any other <c>n</c> yields a number with no derivation behind it, so this takes its count from
    /// the same walk that produced <c>W</c> (<see cref="FixedWidth"/> → <see cref="ProbeMeasurer"/>)
    /// rather than from the segment list.
    /// </para>
    /// <para>
    /// <b>That is a correction, and both halves of it mattered.</b> Counting <c>OutText.Text.Length</c>
    /// over every segment — what this did until RE-1368 review round 1 — diverged from <c>W</c> twice,
    /// each time in the direction that rescues a cell that should hash: a display divided by a hard
    /// LF got a budget for every line while <c>W</c> was one line's, and a ligature, combining cluster
    /// or surrogate pair counted two or three <see langword="char"/>s where the shaped run carries one
    /// advance. Neither reaches the digits, hyphens and separators OPEN-57 is about — which is
    /// precisely why the invariant had to be made true rather than left to the fixture to catch.
    /// </para>
    /// <para>
    /// A fill contributes nothing on either side: rule 2's <c>W</c> counts fills at 0 and the trigger
    /// measures the fill-less display (<see cref="FixedWidth"/>), so a <c>*</c> that
    /// <see cref="WidthRules"/> has not expanded yet is in neither the width nor the count — and it
    /// is no candidate for the narrowest advance either, for the same reason.
    /// </para>
    /// </remarks>
    internal static double HintingBudgetPt(int advances, double narrowestAdvancePt)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(advances);
        ArgumentOutOfRangeException.ThrowIfNegative(narrowestAdvancePt);

        double perAdvance = advances * LayoutConstants.HintingBudgetPtPerAdvance;

        // Twice EPS below the advance, because the caller's comparison is `W <= wIn + budget + EPS`:
        // one EPS is given back there, and what has to be left over is a strict shortfall against the
        // advance rather than an equality the clip could satisfy by removing the whole of it.
        double wholeAdvance = narrowestAdvancePt - (2.0 * LayoutConstants.Eps);

        return Math.Max(0.0, Math.Min(perAdvance, wholeAdvance));
    }

    /// <summary>
    /// The entry and the warning §8.1's budget owes the cell it rescued — <b>once per cell</b>,
    /// however many pages draw it (FS-00 §3 R2, FS-03 §16's W3022 row).
    /// </summary>
    /// <param name="formattedWidth">Rule 2's <c>W</c> — the display's width at the cell font's size.</param>
    /// <param name="innerWidth">§8.1's <c>wIn</c>.</param>
    /// <param name="cellRef">The cell's A1 reference — W3022's <c>{ref}</c>.</param>
    /// <param name="record">The cell's share of the report, for this drawing of it.</param>
    /// <remarks>
    /// <para>
    /// <b>Guarded, because this site is reached once per <em>(cell × page that draws it)</em>.</b>
    /// §6.1's repeated title band lays one sheet row out again on every page that repeats it, and
    /// §8.9's merged range is drawn by every page its union reaches — so an unguarded write here
    /// would make the <c>F-NUM-hash-fill</c> count and the number of W3022 rows a function of how
    /// the sheet paginated, and the same workbook at another paper size or <c>@scale</c> would carry
    /// a different report for identical ink. That is the reading <see cref="PageContent.Report"/> and
    /// <see cref="RotatedRunLedger"/> already carry for W3017, and the one FS-03's W3022 row states
    /// ("once per cell it rescues"). RE-1368 review round 1 found this written per page.
    /// </para>
    /// <para>
    /// <b>Where the repeat is the same decision, dropping it loses nothing.</b> The pass is pure
    /// over its <see cref="CellSite"/>, so the only question is whether a second page hands it the
    /// same site. A repeated title row's cells do: <c>PageContent.PaintCell</c> takes the width from
    /// the column, which is a §2 sheet property and not a page one. A merged range that does not
    /// span §6.1's title seam does too: <c>MergePlacement.WidthPt</c> is its union's member columns,
    /// and what narrows per page is <c>PaintLimit</c>, which reaches §8.10's clip rather than the
    /// trigger.
    /// </para>
    /// <para>
    /// <b>One shape is the exception, and FS-03 OPEN-43 owns it.</b> A merged range spanning
    /// the seam — §6.1 repeating <em>columns</em>, with members of the range on both sides of them —
    /// has no rect that is both its sheet-space union and the box its drawn members occupy, and
    /// <see cref="PageAxis.TryProject"/> answers with the second (<see cref="MergeLayout"/>'s class
    /// remarks state that reading and name the row). That width reaches <c>wIn</c> unbroken, through
    /// <c>MergePlacement.WidthPt</c> and <c>CellSite.WidthPt</c>, so two pages of one anchor cell can
    /// land on opposite sides of <c>wIn + budget + EPS</c>: one draws the number and the other hashes
    /// it. The one record is then the <b>first drawing that takes this arm, in §6.4's page emission
    /// order</b>, and both the widths in its message are that drawing's — FS-03 §8.1 states that
    /// tie-break and this guard is what implements it, since a ruling on OPEN-43's rect is what would
    /// remove the tie rather than anything here. RE-1368 review round 2 found this paragraph claiming
    /// no such page existed; its round 3 found the citation reading §12, which orders ops within one
    /// page and so cannot order two pages' drawings, and left the correction to this fold.
    /// </para>
    /// <para>
    /// Both widths ride in the message because the reader's question is how close the call was: the
    /// difference against <see cref="LayoutConstants.HintingBudgetPtPerAdvance"/> is what says
    /// whether this cell was a pixel over or most of the budget over, and a one-sided message would
    /// leave that to be re-derived from the workbook.
    /// </para>
    /// <para>
    /// <b>Scope.</b> Every per-cell record this pass writes is guarded now, through one
    /// <see cref="CellRecordLedger"/> — RE-1368 guarded this one, RE-1401 generalised it to the class
    /// that shared the site and the property.
    /// <b>What is not shared is the question.</b> Most of those records are owed by a drawing and are
    /// admitted or dropped as one, because their triggers read the cell's format and its value.
    /// This one is not: it is owed by the drawings that take <em>this</em> arm, since OPEN-43's rect
    /// can hand one anchor cell a different <c>wIn</c> per page and a page whose box fits the number
    /// records nothing while a later, narrower one is rescued. So it asks
    /// <see cref="CellRecordLedger.FirstArm"/> rather than riding the drawing's gate, which is
    /// FS-03's W3022 row read literally: "once per cell it rescues". Answering it from the drawing's
    /// gate would drop that later rescue altogether and leave a clipped number unreported.
    /// <see cref="CellRecordArm"/> holds the same argument for the three other records keyed on
    /// <c>wIn</c> — §8.7's floor, §8.5's forced spill and §8.5's dictionary break — which RE-1401
    /// review round 1 found riding this one's gate and being silenced by it, and for §8.8's two,
    /// which are keyed on the page <em>segment</em> rather than on the box and which round 2 found
    /// the same way.
    /// </para>
    /// </remarks>
    private static void ReportHintingBudget(
        double formattedWidth,
        double innerWidth,
        string cellRef,
        CellRecord record)
    {
        // Through a CellRecord like every other per-cell entry, so that nothing in this pass reaches
        // `_report` directly — but over this ARM's question, for the reason the remarks give: the
        // drawing this record belongs to is the first that takes this arm, which under OPEN-43's
        // rect need not be the first that drew the cell. Asked once and held: the entry and its
        // W3022 are one arm's two writes.
        CellRecord rescue = record.Arm(CellRecordArm.HintingBudget);

        rescue.Add(Features.F_NUM_HashFill, FeatureStatus.Approximated, HashApproximatedDetail);
        rescue.Warn(
            LayoutWarnings.NumericDrawnInsideHintingBudget,
            LayoutWarnings.Severity(LayoutWarnings.NumericDrawnInsideHintingBudget),
            [cellRef, Points(formattedWidth), Points(innerWidth)]);
    }

    /// <summary>A point value as W3022's holes print it: invariant, no trailing zeros.</summary>
    /// <param name="value">The width in points.</param>
    /// <returns>The rendered number.</returns>
    /// <remarks>
    /// <para>
    /// <c>SheetPaginator.Points</c>'s spelling, and for its reason: a warning argument formatted in
    /// the ambient culture would put a comma in the report on a German host, which FS-00 §3 R4's
    /// determinism contract forbids.
    /// </para>
    /// <para>
    /// <b>The assertion that stands behind that sentence is one test, and it is named because it is
    /// one.</b> W3022 is the only warning this module raises whose message holes are <em>numbers</em>
    /// rather than a reference or a name, so this expression is the whole of the culture surface.
    /// <em>Every</em> committed workbook that still raises a W3022 reaches it, since each such
    /// warning carries two of these holes — <c>HintingBudgetClipBoundTests</c>' <c>ReachedRows</c>
    /// and <c>BestFit</c> are the two tables that enumerate them, and the count is deliberately left
    /// to those rather than restated here. What one workbook holds <em>alone</em> is the culture
    /// coverage: <c>spec/fixtures/LAY/hash-hinting-budget</c> is the only one whose message is read
    /// back under a foreign culture, by
    /// <c>HashHintingBudgetFixtureTests.Both_widths_are_spelled_with_a_point_under_a_real_foreign_culture</c>.
    /// This used to cite "this module's culture-invariance suites" in the plural: the one that read
    /// the message was <c>MergeSpillCultureInvarianceTests</c>, whose cell OPEN-57's second bound now
    /// hashes, so that suite asserts W3022's <em>absence</em> and no <c>*CultureInvarianceTests</c>
    /// file reaches a raising fixture. RE-1435 review round 1 found the plural pointing at a set that
    /// no longer covered this; round 2 found its replacement narrowing "reaches" to the one fixture
    /// that reads the message back, which is a claim about coverage and not about reach.
    /// </para>
    /// </remarks>
    private static string Points(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// FS-02 §17's two width-derived replacements over one display: rule 4's <c>#</c> repeats where
    /// rule 3's trigger fired, then the <b>Fill</b> paragraph's expansion of whatever rule 4 left.
    /// </summary>
    /// <param name="segments">The display FS-02 rendered.</param>
    /// <param name="hashes">Whether rule 3's trigger fired — the caller's, since it owns the width.</param>
    /// <param name="innerWidth">§8.1's <c>wIn</c>.</param>
    /// <param name="advance">
    /// The advance of one character in the cell font, in points — shaped, and memoised per character
    /// by the caller.
    /// </param>
    /// <returns>The display the cell draws: nothing here is unresolved.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="segments"/> or <paramref name="advance"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// <b>The fill expands over what rule 4 left, and not as its alternative.</b> Both replacements can
    /// decline — <see cref="Hashed"/> where <c>#</c> has no advance, <see cref="Expanded"/> where a
    /// character of the display has none — and a hash rule that declines hands back a display that
    /// still carries its <c>*</c>. <see cref="Pieces.Of"/> refuses an unresolved fill, so the two
    /// steps are sequenced rather than exclusive: whatever survives rule 4 goes through the fill
    /// expansion, and what comes out of here is drawable on every arm of both guards.
    /// </remarks>
    internal static IReadOnlyList<OutSegment> WidthRules(
        IReadOnlyList<OutSegment> segments,
        bool hashes,
        double innerWidth,
        Func<char, double> advance)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(advance);

        if (hashes)
        {
            segments = Hashed(segments, innerWidth, advance);
        }

        return HasFill(segments) ? Expanded(segments, innerWidth, advance) : segments;
    }

    /// <summary>
    /// FS-02 §17's <b>Fill</b> expansion of a display's fill — or the display with the fill dropped,
    /// where the resolver's argument contract cannot be met.
    /// </summary>
    /// <param name="segments">The display, which carries exactly one <see cref="OutFill"/>.</param>
    /// <param name="innerWidth">§8.1's <c>wIn</c>.</param>
    /// <param name="advance">The cell font's shaped advance of one character.</param>
    /// <returns>The resolved display.</returns>
    /// <remarks>
    /// <para>
    /// §8.1: <c>copies = max(0, Floor((wIn − otherContentW + EPS) / adv(char)))</c>, which is the
    /// resolver's <c>floor((A − W) / adv)</c> at <c>A = wIn + EPS</c>. The count is FS-02's
    /// arithmetic and is not re-derived here.
    /// </para>
    /// <para>
    /// <b>The guard is every character the resolver measures, not just the fill's.</b>
    /// <c>SegmentFillResolver.Resolve</c> asks the delegate for the fill character <em>and</em> for
    /// every character of every <see cref="OutText"/> and every <see cref="OutSkip"/> — its rule 2
    /// sum — and refuses an advance that is not finite and positive, which its own argument contract
    /// states outright. The advances this stage supplies are shaped ones, and a shaped advance is
    /// legitimately <b>zero</b> for a character that occupies no width: a soft hyphen, a zero-width
    /// space or joiner, a combining mark. Those are reachable from an ordinary workbook — a format
    /// code may carry any of them as a literal, a <c>_</c> skip subject or the <c>*</c> character
    /// itself — so asking the resolver about one would be this stage breaking a contract it was
    /// handed, and the conversion would end in an <see cref="ArgumentOutOfRangeException"/> rather
    /// than a page.
    /// </para>
    /// <para>
    /// The disposition is the one §8.1's silence already implies for the fill character alone: §17
    /// divides by an advance and states nothing for zero, and a character of no width contributes 0
    /// to rule 2's <c>W</c> either way — so dropping the fill changes no count and draws every
    /// character the display actually carries. Nothing visible is approximated by it and no W3xxx
    /// row describes it, so nothing is reported (CONTRIBUTING.md's warning-codes rule).
    /// </para>
    /// </remarks>
    private static IReadOnlyList<OutSegment> Expanded(
        IReadOnlyList<OutSegment> segments,
        double innerWidth,
        Func<char, double> advance) =>
        Measurable(segments, advance)
            ? SegmentFillResolver.Resolve(segments, innerWidth + LayoutConstants.Eps, advance)
            : WithoutFill(segments);

    /// <summary>
    /// FS-02 §17 rule 4's replacement display — <c>#</c> repeated to
    /// <c>max(1, Floor(wIn / adv('#')))</c> — or the display unchanged where <c>#</c> has no width.
    /// </summary>
    /// <param name="segments">The display the hash would replace.</param>
    /// <param name="innerWidth">§8.1's <c>wIn</c>.</param>
    /// <param name="advance">The cell font's shaped advance of one character.</param>
    /// <returns>The hash display, or <paramref name="segments"/> itself when the rule cannot be applied.</returns>
    /// <remarks>
    /// <c>HashFill</c> divides by <c>adv('#')</c> under the same argument contract
    /// <see cref="Expanded"/> describes, and a face whose <c>#</c> resolves to a zero-advance glyph
    /// would end the conversion in it. Returning the display unchanged renders the number and lets
    /// §8.10 clip it, which is what a cell too narrow for one <c>#</c> comes to anyway — rule 4's own
    /// <c>max(1, …)</c> says a single clipped <c>#</c> is the answer there, and a <c>#</c> of no
    /// width is a single <c>#</c> nobody can see. That display may still carry a fill, which is why
    /// <see cref="WidthRules"/> sequences the fill expansion after this rather than beside it.
    /// </remarks>
    private static IReadOnlyList<OutSegment> Hashed(
        IReadOnlyList<OutSegment> segments,
        double innerWidth,
        Func<char, double> advance) =>
        advance('#') > 0.0 ? SegmentFillResolver.HashFill(innerWidth, advance) : segments;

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
    /// Asked of the display <see cref="WidthRules"/> answered with and not of the one FS-02 rendered:
    /// zero copies of a fill that was the cell's only content is a display with nothing left in it,
    /// and an op with no glyphs is an op the IR would carry for nothing.
    /// </remarks>
    private static bool Visible(IReadOnlyList<OutSegment> segments, CellDisplay display) =>
        new CellDisplay(segments, display.ColorOverride, display.Class, display.NumericHashEligible).IsVisible;

    /// <summary>The union width of a centerContinuous run's columns, hidden ones at zero (§8.2).</summary>
    private static double RunWidth(SheetGrid grid, int first, int last)
    {
        double width = 0.0;
        for (int column = first; column <= last; column++)
        {
            width += ColumnWidth(grid, column);
        }

        return width;
    }

    /// <summary>A column's §2 width from the grid, or zero for one the grid does not carry.</summary>
    /// <remarks>
    /// The grid covers the area and its title band (<see cref="SheetPaginator"/>), and a run is
    /// bounded by the page segment the anchor sits in, so every column asked about is inside it; the
    /// zero is for the seam, not for a case a page can reach.
    /// </remarks>
    internal static double ColumnWidth(SheetGrid grid, int column)
    {
        ArgumentNullException.ThrowIfNull(grid);

        int at = column - grid.Cols[0].Index;
        return at >= 0 && at < grid.Cols.Count ? grid.Cols[at].WidthPt : 0.0;
    }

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
        /// <summary>§8.2's rows, exhaustively, with FS-02 §17's classification for <c>general</c>.</summary>
        internal static HorizontalRule Of(HorizontalAlignment alignment, ValueClass valueClass) => alignment switch
        {
            // general: text → left; numbers/dates/times → right; booleans and errors → center.
            // No indent: §8.4 admits it for left, right and distributed, and general is none of them.
            HorizontalAlignment.General => valueClass switch
            {
                ValueClass.Text => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: false, Approximated: false),
                ValueClass.Number or ValueClass.Date => new(HorizontalKind.Edge, ContentEdge.Right, TakesIndent: false, Approximated: false),
                ValueClass.Boolean or ValueClass.Error => new(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false, Approximated: false),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(valueClass),
                    valueClass,
                    "A blank display has no content to align and is excluded before §8.2 is asked."),
            },
            HorizontalAlignment.Left => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: true, Approximated: false),
            HorizontalAlignment.Center => new(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false, Approximated: false),
            HorizontalAlignment.Right => new(HorizontalKind.Edge, ContentEdge.Right, TakesIndent: true, Approximated: false),
            HorizontalAlignment.Fill => new(HorizontalKind.Fill, ContentEdge.Left, TakesIndent: false, Approximated: false),
            HorizontalAlignment.CenterContinuous => new(HorizontalKind.CenterContinuous, ContentEdge.Center, TakesIndent: false, Approximated: false),

            // M4: rendered as left, approximated, W3010.
            //
            // The two differ on the indent, and which question that answers is worth stating,
            // because §8.2's fallback for both rows is the same words ("render as left") and `left`
            // takes an indent. §8.4 admits the indent for "left, right, and distributed" — a list of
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
        private readonly TextShaper _shaper;
        private readonly CellFont _font;
        private readonly uint? _colorOverride;
        private readonly ReportLocation _location;
        private readonly Dictionary<(char Character, double SizePt), double> _measured = [];

        internal CellAdvances(TextShaper shaper, CellFont font, uint? colorOverride, ReportLocation location)
        {
            _shaper = shaper;
            _font = font;
            _colorOverride = colorOverride;
            _location = location;
        }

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
                advance = _shaper.Measure(
                    [CellFonts.Run(character.ToString(), _font with { SizePt = sizePt }, _colorOverride, props: null)],
                    _location).AdvancePt;
                _measured.Add((character, sizePt), advance);
            }

            return advance;
        }
    }

    /// <summary>
    /// One shaped segment as §8.1's budget has to see it: its advance width, how many glyph
    /// advances that width is the sum of, and the narrowest of them.
    /// </summary>
    /// <param name="AdvancePt">The segment's advance width in points — <c>ShapedLine.AdvancePt</c>.</param>
    /// <param name="Advances">
    /// How many glyph advances were summed to reach it. <b>Shaped</b>, so a ligature, a combining
    /// cluster or a surrogate pair is the one advance the width actually carries rather than the two
    /// or three <see langword="char"/>s behind it.
    /// </param>
    /// <param name="NarrowestAdvancePt">
    /// The narrowest of those advances that carries extent, in points — §8.1's whole-advance bound.
    /// <c>0</c> for a segment none of whose advances does.
    /// </param>
    private readonly record struct SegmentMeasure(double AdvancePt, int Advances, double NarrowestAdvancePt);

    /// <summary>One line's measurement: its advance width, the number of advances it is summed from, and the display's narrowest.</summary>
    /// <param name="AdvancePt">The line's advance width in points — FS-02 §17 rule 2's <c>W</c> when it is the widest.</param>
    /// <param name="Advances">§8.1's <c>n</c> for that same line.</param>
    /// <param name="NarrowestAdvancePt">
    /// The narrowest advance carrying extent in the <b>whole display</b> — not only in the line the
    /// other two members describe, because §8.10 clips every line the cell draws
    /// (<see cref="Pieces.WidestMeasureAt"/>'s remarks give the argument). The width §8.10's clip may
    /// not remove the whole of; <c>0</c> for a display none of whose advances carries any extent.
    /// </param>
    private readonly record struct LineMeasure(double AdvancePt, int Advances, double NarrowestAdvancePt);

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
        private readonly CellAdvances _advances;
        private readonly double _sizePt;

        private Pieces(
            List<List<Piece>> lines,
            IReadOnlyList<IReadOnlyList<StyledRun>> segments,
            IReadOnlyList<IReadOnlyList<RunDecoration>> decorations,
            CellAdvances advances,
            double sizePt,
            bool softBreakTaken)
        {
            _lines = lines;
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

        /// <summary>
        /// Whether §8.5 step 2's fill divided one of step 1's segments into more than one line —
        /// the first arm of the section's own test for a cell that <b>needed</b> a soft break.
        /// </summary>
        /// <remarks>
        /// Not <c>LineCount > 1</c>, which is also true of a cell step 1 divided at an LF and of one
        /// whose stretch the seam moved (<see cref="CellLines.OpensItsOwnLine"/>) — neither of which
        /// is a soft break. The flag comes back from the division itself.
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
        /// has to keep its own face on both sides. A skip belongs to the line it was reached on —
        /// FS-02 §17's skip is pen movement inside a stretch of text, and nothing in §8.5 breaks at
        /// one.
        /// </para>
        /// <para>
        /// <b>The fill is told what stands on the line at both ends of the piece it divides, because
        /// §8.5 step 2's comparison is about the line and not about one piece of it.</b> FS-02 §1
        /// makes a display a <em>sequence</em>, so a format code with a skip between two stretches
        /// of text (<c>"a "_("b "0</c>) reaches the <see cref="OutText"/> arm twice: a piece's first
        /// divided line is appended to the line its predecessor left open — the loop below pushes
        /// only for a piece's 2nd..nth — and the skips that follow a piece stand on the line it
        /// ends. So <see cref="Consumed"/> and <see cref="Reserved"/> make the piece's
        /// <see cref="LineShare"/>, and each line is filled to what is actually left of
        /// <c>wIn − indentPt</c> on it. Without either half the seam line was drawn at the sum:
        /// measured at 33.07 pt in a 16.50 pt box, starting 16.57 pt outside the cell, with §8.10
        /// clipping away what fell out and the line count one short of what the same characters give
        /// undivided; counting the pieces but not the skip left 23.59 pt and still lost a character.
        /// </para>
        /// <para>
        /// <b>And the seam is a place a line may end</b>, because otherwise it could not obey the
        /// section: a piece whose first break-unit is wider than the room its predecessors left has
        /// no prefix that fits at all. So <see cref="CellLines.OpensItsOwnLine"/> is asked first,
        /// and a piece that does not fit starts the next line instead. <b>No break class and no UAX
        /// #14 opportunity is derived here</b>: the units stay <see cref="LineBreaker"/>'s, and what
        /// is decided is whether a boundary FS-02 §1 already drew — with a §17 skip's pen movement
        /// across it, drawing nothing — is a place a line may end. The skip itself does not move: it
        /// belongs to the line it was reached on, which is the rule stated above, and reserving its
        /// width is how the fill keeps §8.5 step 4's "wrapped cells never spill" wherever it can.
        /// </para>
        /// <para>
        /// <b>It cannot always, and not at either end.</b> Step 2 places a line's first break-unit
        /// unmeasured, so the line a break opens is never compared with anything: the skips
        /// <em>after</em> a stretch glue onto whatever its last break opened, and the skips
        /// <em>before</em> one narrow the fill (<see cref="Consumed"/>) without ever being compared
        /// against the first unit that lands beside them — <see cref="CarriesText"/> deliberately
        /// does not move a stretch off a line that carries only skips, because a line must keep at
        /// least one break-unit. Either way the narrowest that line can be made is <c>skips + one
        /// unit</c>, so when that is over the box no division helps and the deviation is forced.
        /// It is detected on the finished width of every drawn line — see <c>ReportContent</c> — and
        /// not here, because a per-stretch check answers one end and misses the other.
        /// </para>
        /// <para>
        /// §8.5 states step 2 over "the logical string" and a display of several pieces has no
        /// single one, so this reading is documented rather than inferred — FS-03 <b>OPEN-41</b>.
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
            LineFill? fill)
        {
            List<List<Piece>> lines = [];
            List<Piece> current = [];
            List<IReadOnlyList<StyledRun>> texts = [];
            List<IReadOnlyList<RunDecoration>> decorations = [];
            bool softBreakTaken = false;

            RichText? rich = RichRuns(segments, value, display);

            for (int at = 0; at < segments.Count; at++)
            {
                OutSegment segment = segments[at];
                switch (segment)
                {
                    case OutText outText:
                        IReadOnlyList<StyledRun> runs = rich is null
                            ? [CellFonts.Run(outText.Text, font, display.ColorOverride, props: null)]
                            : [.. rich.Runs.Select(run => CellFonts.Run(run.Text, font, display.ColorOverride, run.Props))];

                        // FS-06 §8's half of the same runs, from the same overrides and in the same
                        // order, so that a slice's source index addresses both alike.
                        IReadOnlyList<RunDecoration> asked = rich is null
                            ? [CellFonts.Decoration(font, props: null)]
                            : [.. rich.Runs.Select(run => CellFonts.Decoration(font, run.Props))];

                        // §8.5 step 2's comparison is the LINE's, and this stretch neither has that
                        // line to itself nor is certain to be starting one: see the seam paragraph
                        // above. So the fill is told what stands on the line at each end of the
                        // stretch, and asked first whether anything of it belongs on this one.
                        var share = new LineShare(
                            Consumed(fill, current, texts, advances, font.SizePt),
                            Reserved(fill, segments, at, advances, font.SizePt));

                        // The seam is asked about only where a line ends at it: a line carrying no
                        // text yet has no prefix to keep, so moving this piece off it would answer
                        // §8.5 step 2 with an empty line — the one answer the fill never gives. A
                        // display that OPENS with a skip therefore divides as it always did, except
                        // that the skip's width is now inside the first line's budget.
                        if (CarriesText(current)
                            && fill is LineFill seam
                            && CellLines.OpensItsOwnLine(runs, seam, share))
                        {
                            lines.Add(current);
                            current = [];
                            share = share with { ConsumedPt = 0.0 };
                        }

                        List<List<StyledRun>> divided = CellLines.Lines(
                            runs, fill, share, out bool broke, out List<List<int>> sources);
                        softBreakTaken |= broke;
                        for (int line = 0; line < divided.Count; line++)
                        {
                            if (line > 0)
                            {
                                lines.Add(current);
                                current = [];
                            }

                            // A line the division left with no runs — text opening with a break, or
                            // two adjacent ones — contributes no segment: there is nothing to shape,
                            // and the line's existence is carried by the entry in `lines`.
                            if (divided[line].Count > 0)
                            {
                                current.Add(new Piece(texts.Count, NoSkip));
                                texts.Add(divided[line]);
                                decorations.Add([.. sources[line].Select(source => asked[source])]);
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
            return new Pieces(lines, texts, decorations, advances, font.SizePt, softBreakTaken);
        }

        /// <summary>
        /// The width the line a piece is about to be appended to already carries, in points — what
        /// §8.5 step 2's fill has to subtract before it compares.
        /// </summary>
        /// <param name="fill">§8.5 step 2's fill, or <see langword="null"/> for a cell that does not wrap.</param>
        /// <param name="current">The pieces already on that line.</param>
        /// <param name="texts">Every segment built so far, indexed by <see cref="Piece.Segment"/>.</param>
        /// <param name="advances">The cell's advance source, for the skips.</param>
        /// <param name="sizePt">The cell font's size — the one the fill runs at.</param>
        /// <returns>The width, in points; zero for a piece that opens its own line.</returns>
        /// <remarks>
        /// <para>
        /// <b><see cref="Width"/>'s own arithmetic</b>, skips included and at the same size: a fill
        /// that subtracted a different number from the one the page then spends on that line would
        /// leave the line either overflowing or short, which is the whole defect this answers. It is
        /// a sum over segments rather than one measurement of their concatenation for the same
        /// reason — <see cref="Width"/> and <see cref="WidestAt"/> are sums, and the three have to
        /// agree.
        /// </para>
        /// <para>
        /// <b>The empty line costs nothing.</b> Every cell whose display is one stretch of text —
        /// every cell of an ordinary sheet, and every cell of this module's three wrap fixtures —
        /// asks this with nothing on the line yet and takes the first branch, so no shaping is
        /// spent. A display of several pieces re-measures only the pieces standing on the one open
        /// line, never the lines already closed.
        /// </para>
        /// </remarks>
        private static double Consumed(
            LineFill? fill,
            List<Piece> current,
            List<IReadOnlyList<StyledRun>> texts,
            CellAdvances advances,
            double sizePt)
        {
            if (fill is not LineFill step2 || current.Count == 0)
            {
                return 0.0;
            }

            double consumed = 0.0;
            foreach (Piece piece in current)
            {
                consumed += piece.Segment < 0
                    ? advances.Of(piece.Skip, sizePt)
                    : step2.Measure(texts[piece.Segment]);
            }

            return consumed;
        }

        /// <summary>Whether a line has any text on it yet, or only FS-02 §17 skips.</summary>
        /// <param name="current">The pieces on the line.</param>
        /// <returns><see langword="true"/> when at least one of them is a text segment.</returns>
        /// <remarks>
        /// The guard on the seam rule. A line with no text on it has no prefix of break-units to
        /// keep, so ending it at the boundary would place an empty line — and §8.5 step 2 never
        /// does: its first unit is placed unmeasured precisely so that a line always carries one.
        /// A display opening with a skip therefore divides where it always did; the skip's width
        /// still narrows the first line, which is <see cref="Consumed"/>'s half and is unaffected.
        /// </remarks>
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
        /// The width that will be added to the line a piece <em>ends</em> on, in points — the FS-02
        /// §17 skips that immediately follow it in the display.
        /// </summary>
        /// <param name="fill">§8.5 step 2's fill, or <see langword="null"/> for a cell that does not wrap.</param>
        /// <param name="segments">The display's segments (FS-02 §1).</param>
        /// <param name="at">The index of the piece being divided.</param>
        /// <param name="advances">The cell's advance source.</param>
        /// <param name="sizePt">The cell font's size — the one the fill runs at.</param>
        /// <returns>The width, in points; zero for a piece no skip follows.</returns>
        /// <remarks>
        /// <b>Certain rather than speculative.</b> A skip belongs to the line it was reached on, so
        /// these skips stand on the line this piece ends on however the fill divides it and whatever
        /// follows them — the reservation cannot turn out to have been unnecessary. Ignoring them
        /// instead would put that line's advance over the box by their width, and §8.2's edge rule
        /// would draw the text outside the cell: measured at 23.59 pt in a 16.50 pt box under a
        /// `general` numeric alignment, whose block is placed from the right edge, so the overflow
        /// fell off the LEFT and §8.10 clipped a character away. The stop is one skip's own advance,
        /// because <see cref="CellLines"/> may not break at a skip and a line has to hold at least
        /// one break-unit.
        /// </remarks>
        private static double Reserved(
            LineFill? fill,
            IReadOnlyList<OutSegment> segments,
            int at,
            CellAdvances advances,
            double sizePt)
        {
            if (fill is null)
            {
                return 0.0;
            }

            double reserved = 0.0;
            for (int next = at + 1; next < segments.Count; next++)
            {
                if (segments[next] is not OutSkip skip)
                {
                    break;
                }

                reserved += advances.Of(skip.Ch, sizePt);
            }

            return reserved;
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

        /// <summary>
        /// How much of one line's advance is FS-02 §17 skips rather than text — what
        /// <see cref="Width"/> would not have spent if the display had none.
        /// </summary>
        /// <param name="line">The line's index, below <see cref="LineCount"/>.</param>
        /// <param name="sizePt">The size the cell is drawn at — §8.7's, or the cell font's.</param>
        /// <returns>The skips' advance, in points; zero for a line no skip was reached on.</returns>
        /// <remarks>
        /// <see cref="SkipWidth"/>'s arithmetic and <paramref name="sizePt"/>, so
        /// <c>Width − SkipsWidth</c> is exactly the line's shaped text: subtracting a differently
        /// measured skip would answer §8.5 step 4's question about a line the page never draws. Asked
        /// only of a line already found over the box, so an ordinary cell walks no line twice.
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
            return WidestMeasureAt(
                sizePt,
                runs => new SegmentMeasure(measure(runs), Advances: 0, NarrowestAdvancePt: 0.0)).AdvancePt;
        }

        /// <summary>
        /// <see cref="WidestAt"/>'s walk, answering with the widest line's advance <em>and</em> with
        /// how many advances that one line's width was summed from — §8.1's <c>n</c>.
        /// </summary>
        /// <param name="sizePt">The size to measure at, in points.</param>
        /// <param name="measure">One segment's advance width and glyph count.</param>
        /// <returns>The widest line's measurement; <c>(0, 0)</c> for a display with no lines that draw.</returns>
        /// <remarks>
        /// <para>
        /// <b>The count belongs to the line that won, not to the display.</b> A display divided by a
        /// hard LF (<c>CellLines</c> step 1, which runs whatever <c>fill</c> the probe passed) has a
        /// <c>W</c> that is <em>one</em> line's, so a budget counted over every line would bound a
        /// width nobody measured — over-generously, and in the direction that rescues a cell that
        /// should hash. The two numbers are returned together for that reason: they cannot be taken
        /// from different lines.
        /// </para>
        /// <para>
        /// <b>A tie keeps the earlier line.</b> The comparison is a strict <c>&gt;</c>, so two lines
        /// of <em>exactly</em> equal advance leave the first one's count in place. <c>W</c> is
        /// unaffected — the widths are equal, which is what makes it a tie — but the budget is not,
        /// since equal-width lines may be built from different numbers of advances (three wide glyphs
        /// against five narrow ones), and then <c>n</c> is decided by <see cref="CellLines"/>' order
        /// rather than by the width. That order is the display's own and is deterministic, so this is
        /// a stated tie-break and not a race; FS-03 §8.1's <c>n</c> bullet states the same one.
        /// RE-1368 review round 2 raised it as unstated.
        /// </para>
        /// <para>
        /// <b>A skip is one advance</b> — FS-02 §17 "Skip" moves the pen by one character's width and
        /// draws no glyph, and <see cref="SkipWidth"/> is that one advance, so it contributes one to
        /// the count exactly as it contributes its width to the sum.
        /// </para>
        /// <para>
        /// <b>The narrowest advance is the DISPLAY'S, not the compared line's</b>, and that is the one
        /// asymmetry between the two numbers this walk returns. §8.1's second bound is what §8.10's
        /// clip may remove without losing a whole advance — and §8.10 clips <em>every</em> line the
        /// cell draws, not only the widest. §8.2 right-aligns each line at
        /// <c>innerLeft + (wIn − indent − lineWidth)</c> — the indent is zero for a <c>general</c>
        /// cell, which is what this paragraph is about, and the arm's own comment is where it is
        /// not — so a line narrower than <c>W</c> but still wider than <c>wIn</c> is clipped by its
        /// own smaller overhang, and it loses a whole advance whenever that overhang reaches its
        /// own narrowest one. A bound taken from the widest line alone does not cover it: with
        /// Carlito 11 an <c>M</c> is 9.404785 pt and a comma 2.744629 pt — six places, because
        /// Carlito's em is 2048 units and the figures below do not reproduce from
        /// four — so thirteen <c>M</c>s against forty-two commas and a <c>0</c> placeholder
        /// (5.575195 pt) is a display whose second line is only 1.4126 pt narrower than <c>W</c>, and
        /// in a 120 pt column (<c>wIn</c> 117 pt) the two overhangs are 5.2622 pt and 3.8496 pt. The
        /// first is inside the 9.3948 pt a bound from line 1 allows — so the compared-line reading
        /// draws the cell — and the second is past a whole comma, so §8.10 takes commas off line 2
        /// entirely. The narrowness of the second line is what makes
        /// it reachable: <c>n = 13</c> leaves the per-advance bound loose enough to rescue line 1 at
        /// all. Taking the minimum over every line makes the promise hold for all of them, and errs
        /// towards FS-02 §17 rule 4 — the faithful behaviour this arm declines — for the displays
        /// where the lines disagree. <c>HashHintingBudgetFixtureTests</c>'
        /// <c>The_whole_advance_bound_is_the_displays_narrowest_and_not_the_compared_lines</c> is
        /// that display, with a wider column beside it as the control.
        /// </para>
        /// <para>
        /// <b>So the tie-break below governs <c>n</c> and not this.</b> Two lines of exactly equal
        /// width both draw and both take the same clip, so a narrowest read off whichever of them the
        /// walk kept would be a property of <see cref="CellLines"/>' order rather than of the ink;
        /// RE-1435 review round 1 raised that case, and taking the minimum over every line answers it
        /// and the strictly-narrower one together. A skip is one of the candidates, since it moves the
        /// pen exactly as a glyph does and a clip wider than one takes the whole of the pen movement
        /// the display needed. A zero advance is no candidate (see <see cref="ProbeMeasurer"/>), which
        /// is why the accumulator is seeded at <c>0</c> and read as "none seen yet" rather than as a
        /// minimum.
        /// </para>
        /// </remarks>
        internal LineMeasure WidestMeasureAt(double sizePt, Func<IReadOnlyList<StyledRun>, SegmentMeasure> measure)
        {
            ArgumentNullException.ThrowIfNull(measure);

            double scale = sizePt / _sizePt;
            var widest = new LineMeasure(0.0, 0, 0.0);
            double narrowestOfDisplay = 0.0;

            foreach (List<Piece> line in _lines)
            {
                double width = 0.0;
                int advances = 0;
                foreach (Piece piece in line)
                {
                    if (piece.Segment < 0)
                    {
                        double skip = SkipWidth(piece, sizePt);
                        width += skip;
                        advances++;
                        narrowestOfDisplay = Narrower(narrowestOfDisplay, skip);
                        continue;
                    }

                    SegmentMeasure segment = measure(Scaled(Segments[piece.Segment], scale));
                    width += segment.AdvancePt;
                    advances += segment.Advances;
                    narrowestOfDisplay = Narrower(narrowestOfDisplay, segment.NarrowestAdvancePt);
                }

                if (width > widest.AdvancePt)
                {
                    widest = new LineMeasure(width, advances, NarrowestAdvancePt: 0.0);
                }
            }

            return widest with { NarrowestAdvancePt = narrowestOfDisplay };
        }

        /// <summary>
        /// The narrower of two advances, where <c>0</c> on either side means "no advance carrying
        /// extent" rather than the narrowest possible one.
        /// </summary>
        /// <param name="running">What the line has seen so far.</param>
        /// <param name="candidate">The next piece's narrowest.</param>
        /// <returns>The narrower of the two, or <c>0</c> when neither carries extent.</returns>
        private static double Narrower(double running, double candidate)
        {
            if (candidate <= 0.0)
            {
                return running;
            }

            return running <= 0.0 ? candidate : Math.Min(running, candidate);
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
        private double SkipWidth(Piece piece, double sizePt) => _advances.Of(piece.Skip, sizePt);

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
        private readonly record struct Piece(int Segment, char Skip);
    }
}
