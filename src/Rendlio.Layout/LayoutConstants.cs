using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// Every numeric constant FS-03 states, in one place — and in particular every <b>provisional</b> one,
/// so that each OPEN row's discovery task lands as a one-line data change.
/// </summary>
/// <remarks>
/// <para>
/// <b>Four of these seventeen values are still provisional under an FS-03 OPEN row, and none of those
/// four may be tuned.</b> Each names its row below. The discovery tasks are measurements — an Excel
/// print-to-PDF sampled on the oracle rig, glyph extents read off a rendered page — and no automated
/// run can drive one. Until a row has reported, moving its value for any other reason is a guess
/// about Excel's behaviour, which CONTRIBUTING.md's first hard rule forbids outright: nudging one to make a
/// golden IR or a rendered page look better replaces a documented provisional number with an
/// undocumented invented one, and the golden then encodes the guess. This is the arrangement
/// <c>Rendlio.Text</c>'s <c>VertAlignGeometry</c> and <c>FontMeasurement</c> <c>RowPaddingPx</c>
/// already hold FS-06's provisional factors under.
/// </para>
/// <para>
/// <b>Four more were provisional and are now measured</b> — OPEN-2, OPEN-4's quantization and both
/// halves of OPEN-5 were run on the FS-13 §2.1 rig on 2026-11-28, and the readings are tabled in
/// the unpublished oracle-probe record <c>FS-03-open-2-3-4-5</c>. They are a category of their own rather
/// than being folded in with the FS-stated nine, because what a later change owes them is different:
/// an FS-stated number is moved by amending FS-03, and a measured one is moved by taking another
/// reading. Two of the four moved when the rig reported (<see cref="GridlineRgba"/>,
/// <see cref="IndentSpaceAdvances"/>), one changed form rather than value
/// (<see cref="ShrinkToFitQuantumFraction"/>, which used to be a length in points), and one did not
/// move at all (<see cref="GridlineWidthPt"/>, whose stated decomposition turned out to be the rule).
/// </para>
/// <para>
/// The other nine — <see cref="Eps"/>, the two §8.1 insets, §8.4's indent clamp, and the five §2/§3
/// grid-metric values — are FS-stated and carry no OPEN row.
/// They live here anyway because the reason for one home is the same either way: a constant with two
/// spellings is a constant that a change can move in one of them (FS-06 OPEN-13's resolution, which
/// says so).
/// </para>
/// <para>
/// <b>Internal, and this type is why the assembly grants its test project access.</b> A provisional
/// number on a public surface is a number that cannot move without being a breaking change — the
/// opposite of what these are for — and every consumer is a sibling FS-03 child inside this assembly.
/// </para>
/// <para>
/// Values are spelled the way FS-03 spells them, digit for digit, rather than derived from a px→pt
/// conversion that would read differently from the document. Points everywhere, per FS-00 §6.
/// </para>
/// </remarks>
internal static class LayoutConstants
{
    /// <summary>
    /// FS-03's tolerance, <c>EPS = 0.005 pt</c> — the epsilon every FP-sensitive comparison in the
    /// module uses (§1, and §6.3's pagination arithmetic where it is restated).
    /// </summary>
    /// <remarks>
    /// <para>
    /// FS-stated, not provisional: §1 fixes it as part of the determinism contract (URS ENG-33), and
    /// §6.3 spells it again in the algorithm that leans on it hardest. It exists because pagination
    /// compares sums of doubles — <c>used + w &gt; avail + EPS</c> in §6.3 step 3 — and a column whose
    /// accumulated width lands one representation step over the budget must not open a new strip. A
    /// page break is the most visible thing this module decides, so the comparison has to be stable
    /// rather than merely close.
    /// </para>
    /// <para>
    /// The sites that use it state which side it goes on; the value carries no direction of its own.
    /// FS-03 spells the name in capitals; C# naming here is the repo's, per <c>.editorconfig</c>.
    /// </para>
    /// </remarks>
    internal const double Eps = 0.005;

    /// <summary>
    /// FS-03 §2.3 step 2's <c>@baseColWidth</c> default, <b>8</b> characters of the Normal font's
    /// maximum digit width.
    /// </summary>
    /// <remarks>
    /// FS-stated, not provisional: §2.3 step 2 prints it as the value to use when the attribute is
    /// absent. Note it is <em>not</em> the 8.43 Excel displays — that figure is the same column read
    /// back out through <see cref="ColumnPaddingPx"/>, <c>(64−5)/7</c>, and §2.3's worked example
    /// says so. A default expressed in the displayed units would be a third encoding of one column.
    /// </remarks>
    internal const int DefaultBaseColumnWidthChars = 8;

    /// <summary>
    /// FS-03 §2.3 step 2's column padding, <b>5</b> pixels — 2 px each side plus the 1 px gridline.
    /// </summary>
    /// <remarks>
    /// <para>
    /// FS-stated, not provisional; §2.3 step 2 gives both the number and the decomposition.
    /// </para>
    /// <para>
    /// <b>It belongs to exactly two expressions and must not spread to a third.</b> §2.3 step 2's
    /// <c>rawPx = base × MDW + 5</c> adds it, and §2.2's reverse formula adds it again because a
    /// stored width already has it folded in by the writer. §2.3 step 1 — the
    /// <c>@defaultColWidth</c> branch — deliberately does <b>not</b>, and §2.3 says the asymmetry is
    /// the file format's rather than ours. A "consistent" third use would silently widen every
    /// column of every workbook that states the attribute.
    /// </para>
    /// </remarks>
    internal const int ColumnPaddingPx = 5;

    /// <summary>
    /// FS-03 §2.3 step 2's quantization of the derived default column width: rounded <b>up</b> to a
    /// multiple of <b>8</b> pixels.
    /// </summary>
    /// <remarks>
    /// FS-stated, not provisional. Its whole load-bearing effect is §2.3's worked example: Calibri
    /// 11 gives <c>rawPx = 61</c>, which is 64 only because of this step, and 64 px is the width
    /// Excel's familiar 8.43 default is a rendering of. On §2.3 step 1's branch there is no
    /// rounding at all — see <see cref="ColumnPaddingPx"/>.
    /// </remarks>
    internal const int DefaultColumnWidthQuantumPx = 8;

    /// <summary>
    /// FS-03 §2.4 step 5's upper clamp on a stored column width, <b>255</b> character units.
    /// </summary>
    /// <remarks>
    /// FS-stated, not provisional. Applied <em>before</em> conversion, which is the half of step 5
    /// that matters: the pixel value of a clamped 255 is not the clamp of a pixel value. Silent by
    /// specification — §2 defines no W3xxx row for a width outside the range, so nothing is
    /// reported and nothing may be invented (CONTRIBUTING.md's warning-codes rule).
    /// </remarks>
    internal const double MaxColumnWidthChars = 255.0;

    /// <summary>
    /// FS-03 §3.1's upper clamp on a stored row height, <b>409.5</b> points.
    /// </summary>
    /// <remarks>
    /// FS-stated, not provisional: §3.1's first bullet gives the range outright. Silent on the same
    /// terms as <see cref="MaxColumnWidthChars"/>. Points rather than pixels because §3.1 stores
    /// row heights directly in points — the one length in this module that needs no conversion, and
    /// <c>409.5 = 546 × 0.75</c> is why it looks like a pixel count that has already been through
    /// one.
    /// </remarks>
    internal const double MaxRowHeightPt = 409.5;

    /// <summary>
    /// FS-03 §7's printed-gridline stroke width, <b>0.75 pt</b> (1 px).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Measured under FS-03 OPEN-5, and may not be tuned without a further reading.</b>
    /// The value does not move — the discovery task has been run
    /// (2026-11-28, the unpublished oracle-probe record <c>FS-03-open-2-3-4-5</c> §3.2). Excel's
    /// printed gridline is <em>one device pixel</em>: the filled sliver under every stroke is
    /// 0.12 pt thick in both axes, which is exactly 1/600 inch on the 600-dpi printer the export
    /// went through. §7's "0.75 pt (1 px)" is that same rule on FS-00 §6's 96-dpi reference grid, so
    /// the <b>parenthesis is the normative half of the sentence and the points are derived from it</b>.
    /// </para>
    /// <para>
    /// The measurement did <em>not</em> leave <see cref="GridlineRgba"/> where it was: that half of
    /// OPEN-5 moved, from grey to black. The two no longer "move together" — one reading settled
    /// both, and it settled them differently.
    /// </para>
    /// </remarks>
    internal const double GridlineWidthPt = 0.75;

    /// <summary>
    /// FS-03 §8.1's horizontal text inset, <b>1.5 pt</b> (2 px) on <em>each</em> side — so a cell's
    /// inner width is <c>w − 3</c>.
    /// </summary>
    /// <remarks>
    /// FS-stated, not provisional: §8.1 gives the number outright and no OPEN row questions it. It is
    /// per side, and the two subtractions are the caller's, so that §8.4's indent and §8.2's
    /// alignments can each say which edge they measure from.
    /// </remarks>
    internal const double HorizontalTextInsetPt = 1.5;

    /// <summary>
    /// FS-03 §8.1's vertical text inset, <b>0.75 pt</b> (1 px) top and bottom — inner height
    /// <c>h − 1.5</c>.
    /// </summary>
    /// <remarks>FS-stated, not provisional, on the same terms as <see cref="HorizontalTextInsetPt"/>.</remarks>
    internal const double VerticalTextInsetPt = 0.75;

    /// <summary>
    /// FS-03 §8.4's indent unit expressed as a multiple of the space advance: one unit is
    /// <b>3 ×</b> the advance of U+0020 in the workbook's <b>Normal</b> font at the Normal font's
    /// own size — <em>not</em> in the cell's font, and not at the cell's size.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Measured under FS-03 OPEN-2, and may not be tuned without a further reading.</b>
    /// Both halves moved — the discovery task has been run on the FS-13
    /// §2.1 rig (2026-11-28, record
    /// the unpublished oracle-probe record <c>FS-03-open-2-3-4-5</c> §2). The row listed three candidates
    /// — 2× the space advance, 3× the space advance, MDW-based — and warned that the measurement
    /// might replace the <em>form</em> of this constant rather than only its value. It did both.
    /// </para>
    /// <para>
    /// <b>The multiplicand was wrong before the multiplier was.</b> Nine cells — Calibri, Arial and
    /// Times New Roman at 8, 11 and 14 pt — all produced an indent step of <c>6.12</c> pt in one
    /// workbook, while the same page's rulers measured their space advances as 1.80 to 3.96 pt. A
    /// unit proportional to the cell's own advance would have varied across all nine. Holding the
    /// cell font fixed at Calibri 11 and varying only the <c>Normal</c> style then moved the step to
    /// 7.56 / 8.28 / 7.20 pt for a Calibri / Times New Roman / Cambria Normal — each exactly three
    /// times that workbook's own Normal space advance, and 7.56 is what the committed
    /// <c>LAY/indent-units</c> fixture (Normal = Calibri 11) prints.
    /// </para>
    /// <para>
    /// Still a multiplier and not a width in points, for the reason it always was: the unit is
    /// font-relative and the advance is FS-06's to measure. What changed is <em>which</em> font the
    /// caller must measure it on — see <c>CellContentLayout</c>, which now resolves the Normal
    /// font's advance rather than the cell's.
    /// </para>
    /// </remarks>
    internal const double IndentSpaceAdvances = 3.0;

    /// <summary>
    /// FS-03 §8.4's upper clamp on <c>alignment/@indent</c>: <b>250</b> units.
    /// </summary>
    /// <remarks>
    /// <para>
    /// FS-stated, not provisional: §8.4 opens with the range outright ("clamp 0–250") and no OPEN
    /// row questions it — OPEN-2 asks how wide one unit is, not how many of them a cell may state.
    /// Only the upper bound is a constant of this module; the lower one is the model's, since
    /// <c>CellAlignment.Indent</c> is "never negative" by FS-01 §6.8's read of the attribute.
    /// </para>
    /// <para>
    /// A count of units and not a width, because the clamp is applied to the stored number before
    /// §8.4's multiplication and not to its product — the same half of the rule that matters for
    /// <see cref="MaxColumnWidthChars"/>: 250 units of a 16 pt font is not the clamp of 250 units of
    /// an 8 pt one. Silent by specification — §8 defines no W3xxx row for an indent outside the
    /// range, so nothing is reported and nothing may be invented (CONTRIBUTING.md's warning-codes rule).
    /// </para>
    /// </remarks>
    internal const int MaxIndentUnits = 250;

    /// <summary>
    /// FS-03 §3.2 step 4's auto-height padding, <b>1.5 pt</b> — 1 px top plus 1 px bottom, added to
    /// the content height before quantization.
    /// </summary>
    /// <remarks>
    /// <b>Provisional under FS-03 OPEN-3, and may not be tuned</b> — §3.2 step 4 marks the whole
    /// expression provisional ("exact Excel padding/rounding is OPEN-3"). The row's discovery task is
    /// fixture <c>LAY/row-auto-metrics</c>: a grid of fonts × sizes × 1–4 lines compared against
    /// Excel-printed row extents, plus a run of the generator-written corpus (which omits
    /// <c>@ht</c> entirely) through Excel to validate §3.1's "stored <c>ht</c> as minimum" trust rule.
    /// This padding and <see cref="AutoRowHeightQuantumPt"/> are one formula and move together.
    /// </remarks>
    internal const double AutoRowHeightPaddingPt = 1.5;

    /// <summary>
    /// FS-03 §3.2 step 4's auto-height rounding step, <b>0.75 pt</b> — the padded content height is
    /// rounded <em>up</em> to a whole 96-dpi pixel.
    /// </summary>
    /// <remarks>
    /// <b>Provisional under FS-03 OPEN-3, and may not be tuned.</b> See
    /// <see cref="AutoRowHeightPaddingPt"/> for the row's discovery task; the two are one formula.
    /// §3.2's sanity anchor is what a change here breaks first: Calibri 11 must reach Excel's default
    /// 15 pt, and fixture <c>LAY/row-auto-metrics</c> asserts it within ±0.75 pt until the row closes.
    /// </remarks>
    internal const double AutoRowHeightQuantumPt = 0.75;

    /// <summary>
    /// FS-03 §8.7 step 3's shrink-to-fit floor: the shrunk font size never goes below <b>1.0 pt</b>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Provisional under FS-03 OPEN-4, and may not be tuned</b> — narrowed by the rig run of
    /// 2026-11-28 to the floor alone, since that run settled the quantization (see
    /// <see cref="ShrinkToFitQuantumFraction"/>). Record
    /// the unpublished oracle-probe record <c>FS-03-open-2-3-4-5</c> §4.3.
    /// </para>
    /// <para>
    /// <b>The reading refutes 1 pt without naming a replacement, which is why this stays where it
    /// is.</b> Excel rendered <c>1.2</c>, <c>0.24</c> and <c>0.24</c> pt in the three narrowest
    /// columns of a 72 pt sweep — an order of magnitude below this floor, so Excel does not stop
    /// here. Those same three cells are also the only <em>non-monotonic</em> ones in either sweep (a
    /// wider column produced a smaller size) and the only ones that are not a whole percent of the
    /// base, so whatever Excel does at extreme shrink obeys neither this floor nor the quantization
    /// rule beside it. Three cells that break two rules at once do not measure a floor; moving this
    /// number to one of them would replace a documented provisional value with an undocumented
    /// invented one, which CONTRIBUTING.md's first hard rule forbids outright. §8.7 step 4's
    /// <c>W3011</c> continues to report every cell this floor refuses.
    /// </para>
    /// <para>
    /// A size, not a ratio: the binary search in §8.7 step 2 searches a scale factor, and this
    /// bounds the <em>result</em> of applying it, so the floor is the same for an 8 pt cell and a
    /// 72 pt one.
    /// </para>
    /// </remarks>
    internal const double ShrinkToFitFloorPt = 1.0;

    /// <summary>
    /// FS-03 §8.7 step 3's shrink-to-fit quantization step, <b>1 %</b> of the cell's own font size —
    /// the final size is quantized <em>down</em> to a whole percent of it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Measured under FS-03 OPEN-4, and may not be tuned without a further reading.</b>
    /// The form moved — the discovery task has been run on the FS-13 §2.1
    /// rig (2026-11-28, the unpublished oracle-probe record <c>FS-03-open-2-3-4-5</c> §4.2). The
    /// step is a fraction of the size and not a length in points, so an absolute
    /// <c>0.25 pt</c> could not have been right at two sizes at once.
    /// </para>
    /// <para>
    /// <b>0.25 pt is refuted rather than merely unconfirmed.</b> A sixteen-column sweep of one
    /// string at 11 pt rendered thirteen distinct sizes, of which <c>0.6</c> and <c>2.16</c> are
    /// 0.10 and 0.09 pt from the nearest quarter-point — outside the ±0.06 the export's own 0.12 pt
    /// quantum allows. Every one of the thirteen is <c>11 × n/100</c> for an integer <c>n</c>. At
    /// 11 pt a 1 % step is 0.11 pt and hides inside that quantum, so the same sweep was re-run at a
    /// <b>72 pt</b> base where 1 % is 0.72 pt: nine monotonic cells came out at exactly 2, 4, 5, 7,
    /// 8, 10, 13, 16 and 19 % with no rounding left to hide in.
    /// </para>
    /// <para>
    /// Down rather than to-nearest, unchanged and for the unchanged reason: rounding up could undo
    /// the fit the search just found.
    /// </para>
    /// </remarks>
    internal const double ShrinkToFitQuantumFraction = 0.01;

    /// <summary>
    /// FS-03 §7's printed-gridline colour: sRGB <b>(0, 0, 0)</b>, opaque.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Measured under FS-03 OPEN-5, and may not be tuned without a further reading.</b>
    /// It moved — the discovery task has been run on the FS-13 §2.1 rig
    /// (2026-11-28, the unpublished oracle-probe record <c>FS-03-open-2-3-4-5</c> §3.1). Every one
    /// of the twenty-four paints `LAY/grid-color` produces in Excel's own PDF — twelve strokes and
    /// twelve fills — carries <c>0 G</c> / <c>0 g</c>. The provisional grey (128, 128, 128) was not
    /// a dimmer black that the reading rounded off: the same run's control sheet fills cells with
    /// that exact grey and reads it back as <c>0.502 g</c>, and with Excel's on-screen gridline grey
    /// (217, 217, 217) as <c>0.851 g</c>. The instrument resolves greys; the gridlines have none.
    /// </para>
    /// <para>
    /// The grey it replaced is the colour Excel draws gridlines on <em>screen</em>, which is the
    /// likeliest origin of the provisional value and is not what §7 is about — §7 is the printed
    /// page. <see cref="GridlineWidthPt"/> did <em>not</em> move with it; see its remarks.
    /// </para>
    /// <para>
    /// A <see cref="Rgba"/> rather than a bare <c>uint</c>, because FS-00 §6's storage is RGBA while
    /// the format's own <c>@rgb</c> is ARGB and the two spellings differ for every colour that is not
    /// a shade of grey — this one is, which is exactly when a byte-order slip goes unnoticed. The IR
    /// takes <see cref="Rgba.Value"/> unchanged (FS-08 §4), so the conversion at the emission site is
    /// a static-type change and not a re-packing.
    /// </para>
    /// <para>
    /// A property rather than a field, matching <see cref="Rgba.Black"/> and
    /// <see cref="Rgba.White"/>: <see cref="Rgba"/> is a struct, so <c>const</c> is not available.
    /// </para>
    /// </remarks>
    internal static Rgba GridlineRgba { get; } = Rgba.FromRgb(0, 0, 0);

    /// <summary>
    /// FS-03 §8.1's hinting budget, per advance rule 2's <c>W</c> sums: <b>0.75 pt</b> — 1 px at
    /// 96 dpi.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Provisional under FS-03 OPEN-57, and may not be tuned.</b> §8.1's hash trigger compares a
    /// <c>W</c> summed from unhinted HarfBuzz advances with a <c>wIn</c> that descends through §2.2
    /// from a column width Excel computed with GDI-hinted, whole-pixel ones. §2.1 states the
    /// divergence — "hinting differences between GDI (what Excel measured with) and unhinted
    /// HarfBuzz metrics can shift MDW by ±1 px" — and OPEN-1's rig sweep calibrated only the
    /// <em>column</em> side of it. The text side is uncalibrated, so a column Excel AutoFitted to a
    /// numeric string is a fraction of a pixel per glyph too narrow for this module's measure of the
    /// same string, and the trigger fires where Excel shows the value.
    /// </para>
    /// <para>
    /// <b>1 px is the bound, not a taste.</b> A whole-pixel advance differs from the unhinted one by
    /// less than 1 px by construction, so over <c>n</c> advances the two measures differ by less than
    /// <c>n</c> px; a <c>W</c> inside that band carries no information about which side Excel's own
    /// comparison would have landed on. It is deliberately the worst case, so it also spares cells
    /// Excel may genuinely hash — which is why §8.1 makes the arm <c>approximated</c> with
    /// <c>W3022</c> rather than silent. What would replace it is a reading of Excel's <em>text</em>
    /// measure, which is OPEN-57's discovery task; moving it for any other reason is the guess about
    /// Excel's behaviour CONTRIBUTING.md's first hard rule forbids.
    /// </para>
    /// <para>
    /// <b>This rate is not the whole budget, and the other half is not a constant.</b> §8.1 takes the
    /// lesser of <c>n ×</c> this and <b>one whole advance of the display</b> — see
    /// <c>CellContentLayout.HintingBudgetPt</c> — because a rate multiplied by <c>n</c> admits an
    /// overhang of more than one glyph on a ten-glyph display, and §8.10 cuts that off the
    /// <em>leading</em> side of a right-aligned number, so the rescued cell draws a value the page
    /// does not show. The second bound is a property of the measured line rather than of the grid, so
    /// it has no constant here; it is provisional under OPEN-57 on exactly these terms.
    /// </para>
    /// </remarks>
    internal const double HintingBudgetPtPerAdvance = 0.75;
}
