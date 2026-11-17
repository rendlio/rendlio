using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// Every numeric constant FS-03 states, in one place — and in particular every <b>provisional</b> one,
/// so that each OPEN row's discovery task lands as a one-line data change.
/// </summary>
/// <remarks>
/// <para>
/// <b>Seven of these sixteen values are provisional under an FS-03 OPEN row, and none of those seven
/// may be tuned.</b> Each names its row below. The discovery tasks are measurements — an Excel
/// print-to-PDF sampled on the oracle rig, glyph extents read off a rendered page — and no coding
/// run can drive one. Until a row has reported, moving its value for any other reason is a guess
/// about Excel's behaviour, which CONTRIBUTING.md's first hard rule forbids outright: nudging one to make a
/// golden IR or a rendered page look better replaces a documented provisional number with an
/// undocumented invented one, and the golden then encodes the guess. When a rig has reported, the
/// value moves here, in one change, with FS-03's own prose and that row's fixture beside it. This is
/// the arrangement <c>Rendlio.Text</c>'s <c>VertAlignGeometry</c> and <c>FontMeasurement</c>
/// <c>RowPaddingPx</c> already hold FS-06's provisional factors under.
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
    /// <b>Provisional under FS-03 OPEN-5, and may not be tuned.</b> The row's discovery task is
    /// fixture <c>LAY/grid-color</c>: print to PDF from Excel and sample the stroke colour and width
    /// objects. Until that has been done this width and <see cref="GridlineRgba"/> move together, in
    /// one change, because one measurement settles both.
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
    /// <b>2 ×</b> the advance of U+0020 in the cell's own font at its own size.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Provisional under FS-03 OPEN-2, and may not be tuned.</b> §8.4 says so in its own words —
    /// "do not silently trust the provisional value: the fixture task encodes it". The row's discovery
    /// task is fixture <c>LAY/indent-units</c>: print from Excel to PDF and measure the text
    /// x-offsets for indent 1..5 across fonts and sizes; the row records the competing hypotheses
    /// (2× space advance, 3× space advance, MDW-based), so the measurement may well replace the
    /// <em>form</em> of this constant and not only its value.
    /// </para>
    /// <para>
    /// A multiplier rather than a width in points, because the unit is font-relative: §8.4's rule is
    /// stated over "the advance of U+0020 in the cell's font at its size", which is FS-06's to
    /// measure. That is also why nothing in this seam references <c>Rendlio.Text</c> — the
    /// multiplication happens in the child that has a shaped advance to multiply.
    /// </para>
    /// </remarks>
    internal const double IndentSpaceAdvances = 2.0;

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
    /// <b>Provisional under FS-03 OPEN-4, and may not be tuned</b> — §8.7 step 3 says "Provisional
    /// floor <c>fMin</c>: final size ≥ 1 pt. Excel's true floor and quantization are OPEN-4". The
    /// row's discovery task is fixture <c>LAY/shrink-to-fit</c>: very long strings in 30/20/10 px
    /// cells, with the rendered glyph sizes measured in Excel's PDF output. A size, not a ratio: the
    /// binary search in §8.7 step 2 searches a scale factor, and this bounds the <em>result</em> of
    /// applying it, so the floor is the same for an 8 pt cell and a 72 pt one.
    /// </remarks>
    internal const double ShrinkToFitFloorPt = 1.0;

    /// <summary>
    /// FS-03 §8.7 step 3's shrink-to-fit quantization step, <b>0.25 pt</b> — the final size is
    /// quantized <em>down</em> to a multiple of it.
    /// </summary>
    /// <remarks>
    /// <b>Provisional under FS-03 OPEN-4, and may not be tuned.</b> See
    /// <see cref="ShrinkToFitFloorPt"/> for the row's discovery task; one measurement settles both.
    /// Down rather than to-nearest, because rounding up could undo the fit the search just found.
    /// </remarks>
    internal const double ShrinkToFitQuantumPt = 0.25;

    /// <summary>
    /// FS-03 §7's printed-gridline colour: sRGB <b>(128, 128, 128)</b>, opaque.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Provisional under FS-03 OPEN-5, and may not be tuned.</b> §7 names this very member as the
    /// one place it lives — "the constant lives in one place (<c>LayoutConstants.GridlineRgba</c>)" —
    /// and the row's discovery task is fixture <c>LAY/grid-color</c>: print to PDF from Excel and
    /// sample the stroke colour and width objects. It moves together with
    /// <see cref="GridlineWidthPt"/>.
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
    internal static Rgba GridlineRgba { get; } = Rgba.FromRgb(128, 128, 128);
}
