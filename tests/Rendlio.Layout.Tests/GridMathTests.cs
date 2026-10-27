using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §2.2's and §2.3's formulas, and §3.2 step 4's — against the worked examples the document
/// itself prints, and against the FS's own sentences where it prints a rule rather than a number.
/// </summary>
/// <remarks>
/// <para>
/// <b>The two worked examples are the acceptance criteria of this whole front.</b> §2.2 carries
/// <c>width="10.7109375" → 75 px → 56.25 pt</c> and §2.3 carries <c>8×7+5 = 61 → 64 px → 48 pt</c>,
/// and every column width in every workbook is one of those two paths. They are asserted here at the
/// arithmetic and again in <c>SheetGridTests</c> through the committed fixtures, because the two can
/// fail separately: a right formula reached by a wrong resolution order produces a wrong page just
/// as reliably.
/// </para>
/// <para>
/// Where an assertion pins a number the FS states in prose, the number is read out of the document —
/// same technique and same reason as <see cref="LayoutConstantsTests"/>. Where it pins the FS's
/// <em>arithmetic</em>, the expected value is written out here, because a test that re-derived it
/// through the same expression would agree with any error in it.
/// </para>
/// </remarks>
public sealed class GridMathTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <summary>The MDW both of FS-03 §2's worked examples are computed at — Calibri 11.</summary>
    private const int CalibriElevenMdwPx = 7;

    [Fact]
    public void The_section_2_2_worked_example_reproduces_exactly()
    {
        // "stored width="10.7109375" (a 10-character column) → 256*w = 2742; Truncate(128/7) = 18;
        // (2742+18)/256 = 10.78125; *7 = 75.46… → 75 px → 56.25 pt". Every intermediate the FS
        // prints is checked, not only the answer: three of the four could be wrong in ways that
        // still land on 75 for this one input and on nothing else.
        const double stored = 10.7109375;

        (256.0 * stored).ShouldBe(2742.0);
        Math.Truncate(128.0 / CalibriElevenMdwPx).ShouldBe(18.0);
        ((2742.0 + 18.0) / 256.0).ShouldBe(10.78125);

        double px = GridMath.PixelsFromCharacters(stored, CalibriElevenMdwPx);

        px.ShouldBe(75.0);
        GridMath.PointsFromPixels(px).ShouldBe(56.25);

        // And the document still says so. A worked example that moved without the code following
        // is the failure this pair exists to catch, in both directions.
        Section("### 2.2 ", "### 2.3 ").ShouldContain("→ **75 px** → **56.25 pt**");
    }

    [Fact]
    public void The_section_2_3_worked_example_reproduces_exactly()
    {
        // "8*7+5 = 61 → 64 px → 48 pt", and the sentence after it: Excel's displayed 8.43 default
        // is exactly (64−5)/7 to 2 dp, so 64 is the pixel result that has to come out. Asserted
        // through the branch that takes no @defaultColWidth and no @baseColWidth, which is the one
        // an ordinary Excel-written workbook takes.
        double px = GridMath.DefaultColumnWidthPx(
            defaultColumnWidthChars: null, baseColumnWidth: null, CalibriElevenMdwPx);

        px.ShouldBe(64.0);
        GridMath.PointsFromPixels(px).ShouldBe(48.0);

        // The quantization is what makes it 64 and not 61, so the un-rounded value is asserted too:
        // an implementation that skipped the rounding would fail here rather than only on a fixture
        // where the two happen to differ.
        ((LayoutConstants.DefaultBaseColumnWidthChars * CalibriElevenMdwPx)
            + LayoutConstants.ColumnPaddingPx).ShouldBe(61);

        // Excel's displayed default, back out of the pixels: (64−5)/7 = 8.428571… → 8.43.
        Math.Round((64.0 - LayoutConstants.ColumnPaddingPx) / CalibriElevenMdwPx, 2)
            .ShouldBe(8.43);
        Section("### 2.3 ", "### 2.4 ").ShouldContain("our pixel result must be 64");
    }

    [Fact]
    public void An_explicit_default_column_width_takes_section_2_2_verbatim()
    {
        // §2.3 branch 1: px(w) and nothing else — no +5 and no multiple-of-8. The fixture value
        // 10 is chosen because both omissions are visible in it: with the padding it would be 75
        // px (the §2.2 example's answer), and with the rounding 72; the right answer is 70.
        double px = GridMath.DefaultColumnWidthPx(
            defaultColumnWidthChars: 10.0, baseColumnWidth: null, CalibriElevenMdwPx);

        px.ShouldBe(70.0);
        GridMath.PointsFromPixels(px).ShouldBe(52.5);

        GridMath.RoundUpToMultipleOf(70.0, LayoutConstants.DefaultColumnWidthQuantumPx)
            .ShouldBe(72.0, "the answer the rounding this branch must NOT apply would give");
        GridMath.PixelsFromCharacters(GridMath.StoredWidthFromCharacters(10, CalibriElevenMdwPx), CalibriElevenMdwPx)
            .ShouldBe(75.0, "the answer the padding this branch must NOT apply would give");
    }

    [Fact]
    public void An_explicit_default_column_width_beats_a_stated_baseColWidth()
    {
        // §2.3's two steps are ordered, and a writer may state both. Branch 1 is step 1, so a
        // @baseColWidth beside a @defaultColWidth changes nothing — asserted with a base whose own
        // branch would give a very different answer (20×7+5 = 145 → 152 px).
        GridMath.DefaultColumnWidthPx(10.0, baseColumnWidth: 20, CalibriElevenMdwPx).ShouldBe(70.0);
        GridMath.DefaultColumnWidthPx(null, baseColumnWidth: 20, CalibriElevenMdwPx).ShouldBe(152.0);
    }

    [Fact]
    public void The_reverse_formula_inverts_the_forward_one_at_the_documents_own_example()
    {
        // §2.2's last paragraph: `width = Truncate((chars * MDW + 5) / MDW * 256) / 256`, "needed
        // only by the harness when building fixtures programmatically". Ten characters at MDW 7 is
        // the stored width §2.2's forward example starts from, so the two halves of §2.2 meet here.
        GridMath.StoredWidthFromCharacters(10, CalibriElevenMdwPx).ShouldBe(10.7109375);

        Section("### 2.2 ", "### 2.3 ")
            .ShouldContain("`width = Truncate((chars * MDW + 5) / MDW * 256) / 256`");

        // It is not an exact inverse in general — the forward formula truncates to whole pixels —
        // so the round trip is asserted where §2.2 asserts it: on the pixel count, over a spread of
        // character counts and MDWs.
        foreach (int mdw in (int[])[5, 6, 7, 8, 9, 12])
        {
            foreach (int chars in (int[])[1, 2, 5, 8, 10, 20, 50, 100])
            {
                GridMath.PixelsFromCharacters(GridMath.StoredWidthFromCharacters(chars, mdw), mdw)
                    .ShouldBe(
                        (chars * mdw) + LayoutConstants.ColumnPaddingPx,
                        $"{chars} characters at MDW {mdw}");
            }
        }
    }

    [Theory]

    // Zero is a legitimate stored width and converts to zero pixels — which is NOT the same fact as
    // §2.4 step 2's hidden column, and SheetGridTests is where the two are separated.
    [InlineData(0.0, 0.0)]

    // The clamp's upper end, and the widest column a file can state.
    [InlineData(255.0, 1785.0)]

    // Past it: §2.4 step 5 clamps BEFORE conversion, so this is px(255) and not px(300).
    [InlineData(300.0, 1785.0)]

    // Below it: the clamp's lower end, so a negative width is a zero-width column rather than a
    // negative one — which ColMetric's "never negative" would otherwise be violated by.
    [InlineData(-1.0, 0.0)]
    [InlineData(-1000.0, 0.0)]
    public void A_stored_width_is_clamped_into_section_2_4_step_5s_range_before_conversion(
        double stored,
        double expectedPx)
    {
        GridMath.PixelsFromCharacters(GridMath.ClampStoredWidth(stored), CalibriElevenMdwPx)
            .ShouldBe(expectedPx);
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(15.0, 15.0)]
    [InlineData(409.5, 409.5)]
    [InlineData(410.0, 409.5)]
    [InlineData(1e9, 409.5)]
    [InlineData(-1.0, 0.0)]
    public void A_stored_row_height_is_clamped_into_section_3_1s_range(double stored, double expected) =>
        GridMath.ClampStoredHeight(stored).ShouldBe(expected);

    [Fact]
    public void A_non_finite_stored_length_clamps_to_zero_rather_than_propagating()
    {
        // The reader turns a non-finite @ht or @width into null and reports W2010, so these cannot
        // arrive from a file today — but the clamps are the last place a NaN could pass, and NaN
        // compares false to everything, so Math.Clamp returns it unchanged and every comparison
        // downstream would then be quietly false. Named here so the guard cannot be removed as
        // dead code.
        GridMath.ClampStoredWidth(double.NaN).ShouldBe(0.0);
        GridMath.ClampStoredHeight(double.NaN).ShouldBe(0.0);

        // The infinities need no special case — they clamp — but they are pinned so a later
        // refactor of the guard cannot lose them.
        GridMath.ClampStoredWidth(double.PositiveInfinity).ShouldBe(LayoutConstants.MaxColumnWidthChars);
        GridMath.ClampStoredWidth(double.NegativeInfinity).ShouldBe(0.0);
        GridMath.ClampStoredHeight(double.PositiveInfinity).ShouldBe(LayoutConstants.MaxRowHeightPt);
        GridMath.ClampStoredHeight(double.NegativeInfinity).ShouldBe(0.0);

        // And the width formula itself refuses one, rather than returning Truncate(NaN) — which is
        // NaN, which would reach the IR as a column of no width with nothing reported anywhere.
        Should.Throw<ArgumentOutOfRangeException>(
                () => GridMath.PixelsFromCharacters(double.NaN, CalibriElevenMdwPx))
            .ParamName.ShouldBe("widthChars");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void An_MDW_below_one_is_refused_by_every_formula_that_divides_by_it(int mdwPx)
    {
        // FS-03 §2.1 step 3's `max(1, …)` is what forecloses this, and it lives in
        // SheetGridBuilder.MeasureMdw. These are the calls it protects: Truncate(128 / 0) is a
        // division by zero in double arithmetic, which is Infinity rather than an exception, and
        // Truncate(Infinity) is Infinity — a column of infinite width, silently.
        Should.Throw<ArgumentOutOfRangeException>(() => GridMath.PixelsFromCharacters(10.0, mdwPx))
            .ParamName.ShouldBe("mdwPx");
        Should.Throw<ArgumentOutOfRangeException>(() => GridMath.StoredWidthFromCharacters(10, mdwPx))
            .ParamName.ShouldBe("mdwPx");
        Should.Throw<ArgumentOutOfRangeException>(() => GridMath.DefaultColumnWidthPx(null, null, mdwPx))
            .ParamName.ShouldBe("mdwPx");
    }

    [Fact]
    public void RoundUpToMultipleOf_rounds_up_and_leaves_an_exact_multiple_alone()
    {
        // Up, not to-nearest: §2.3 step 2 says "RoundUpToMultipleOf" and 61 → 64 is the whole of
        // its effect there. An exact multiple must not be pushed to the next one, which is the
        // error `Floor(v/s) + 1` would make and which would widen every default column by 8 px on
        // the workbooks where the raw value already lands on the grid.
        GridMath.RoundUpToMultipleOf(61.0, 8.0).ShouldBe(64.0);
        GridMath.RoundUpToMultipleOf(64.0, 8.0).ShouldBe(64.0);
        GridMath.RoundUpToMultipleOf(65.0, 8.0).ShouldBe(72.0);
        GridMath.RoundUpToMultipleOf(0.0, 8.0).ShouldBe(0.0);

        GridMath.RoundUpToMultipleOf(13.4, 0.75).ShouldBe(13.5);
        GridMath.RoundUpToMultipleOf(15.0, 0.75).ShouldBe(15.0);

        Should.Throw<ArgumentOutOfRangeException>(() => GridMath.RoundUpToMultipleOf(1.0, 0.0))
            .ParamName.ShouldBe("step");
        Should.Throw<ArgumentOutOfRangeException>(() => GridMath.RoundUpToMultipleOf(double.NaN, 0.75))
            .ParamName.ShouldBe("value");
    }

    [Fact]
    public void The_auto_height_of_one_line_is_FS06s_default_row_height()
    {
        // FS-03 §3.1 sends "sheetFormatPr absent entirely" to "§3.2 step 4 with lines=1", and FS-06
        // §5 owns a derivation of the same quantity. They are the same number by construction —
        // 0.75 × ceil(h/0.75 + 2) = 0.75 × (ceil(h × 96/72) + 2) — and this holds them to it across
        // a spread of metrics and sizes, so the two provisional paddings (FS-03 OPEN-3's 1.5 pt and
        // FS-06 OPEN-2's 2 px, which FS-03's OPEN-3 row says are the same physical padding) cannot
        // drift apart while they sit in two modules.
        //
        // Which is why SheetGridBuilder calls FS-06's method rather than GridMath's: one home for
        // the number that moves when a rig finally reports. This test is what makes that safe.
        foreach ((double ascent, double descent, double lineGap) in
            ((double, double, double)[])
            [
                (0.75, 0.25, 0.0),
                (0.952, 0.269, 0.0),
                (0.8, 0.2, 0.09),
                (1.0, 0.5, 0.221),
                (0.5, 0.125, 0.0),
            ])
        {
            var metrics = new FontMetrics(
                Ascent: ascent,
                Descent: descent,
                LineGap: lineGap,
                CapHeight: 0.7,
                XHeight: 0.5,
                UnderlinePos: -0.1,
                UnderlineThickness: 0.05,
                StrikePos: 0.25,
                StrikeThickness: 0.05);

            foreach (double sizePt in (double[])[6.0, 8.0, 9.0, 10.0, 11.0, 12.0, 14.0, 18.0, 24.0, 72.0])
            {
                GridMath.AutoHeightNeedPt(metrics.LineHeightPt(sizePt)).ShouldBe(
                    FontMeasurement.DefaultRowHeightPt(metrics, sizePt),
                    tolerance: LayoutConstants.Eps,
                    customMessage: FormattableString.Invariant(
                        $"ascent {ascent} descent {descent} lineGap {lineGap} at {sizePt} pt"));
            }
        }
    }

    [Fact]
    public void The_auto_height_formula_is_the_expression_section_3_2_step_4_prints()
    {
        // Read out of the document, so an FS edit that moved the padding or the quantum without the
        // code following fails here — the same double entry LayoutConstantsTests keeps on the two
        // constants, applied to the expression they appear in.
        Match formula = Regex.Match(
            Section("### 3.2 ", "### 3.3 "),
            @"`need = RoundUpToMultipleOf\(\(contentH \+ (?<padding>[0-9.]+)\), (?<quantum>[0-9.]+)\)`",
            RegexOptions.None);

        formula.Success.ShouldBeTrue();

        double padding = double.Parse(formula.Groups["padding"].Value, CultureInfo.InvariantCulture);
        double quantum = double.Parse(formula.Groups["quantum"].Value, CultureInfo.InvariantCulture);

        foreach (double contentH in (double[])[0.0, 1.0, 13.4, 13.5, 26.8, 100.0])
        {
            GridMath.AutoHeightNeedPt(contentH)
                .ShouldBe(Math.Ceiling((contentH + padding) / quantum) * quantum);
        }

        // §3.2's sanity anchor: Calibri 11's ≈13.4 pt line height must reach Excel's familiar 15,
        // and §3.2 states the arithmetic. Held to the document's own ±0.75 pt.
        GridMath.AutoHeightNeedPt(13.4).ShouldBe(15.0, tolerance: 0.75);
    }

    /// <summary>A section of FS-03, bounded by the next heading.</summary>
    /// <param name="from">The heading it opens with.</param>
    /// <param name="to">The heading that bounds it.</param>
    /// <returns>The section's text.</returns>
    private static string Section(string from, string to)
    {
        string document = RepoPaths.Text(Fs03);
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
