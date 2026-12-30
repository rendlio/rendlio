namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §2.2's and §2.3's formulas on the display — against the worked examples the document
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
    private const int CalibriElevenMdwPx = 13;

    [Fact]
    public void The_section_2_2_worked_example_reproduces_exactly()
    {
        GridMath.PixelsFromCharacters(10.7109375, CalibriElevenMdwPx).ShouldBe(139.0);
        Section("### 2.2 ", "### 2.3 ").ShouldContain("→ **139 px**");
    }

    [Fact]
    public void The_stored_width_is_truncated_to_its_256ths_first()
    {
        // Measured with widths written so that the two readings part: 11.13 characters are 2849.28 of the
        // file's units, and Excel counts 2849. At this MDW the fraction would carry the column over to 145.
        GridMath.PixelsFromCharacters(11.12, CalibriElevenMdwPx).ShouldBe(144.0);
        ((256 * 11.12) + 9).ShouldBeGreaterThan(145 * 256 / 13.0);
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(7, 5)]
    [InlineData(8, 5)]
    [InlineData(9, 7)]
    [InlineData(13, 9)]
    [InlineData(47, 25)]
    public void The_padding_is_a_quarter_of_a_digit_on_each_side_and_a_gridline(int mdwPx, int expected) =>
        GridMath.ColumnPaddingPx(mdwPx).ShouldBe(expected);

    [Fact]
    public void The_section_2_3_worked_example_reproduces_exactly()
    {
        // 8*13+9 = 113 → 120 px, through the branch that takes no @defaultColWidth and no @baseColWidth,
        // which is the one an ordinary Excel-written workbook takes.
        GridMath.DefaultColumnWidthPx(null, null, CalibriElevenMdwPx).ShouldBe(120.0);
        Section("### 2.3 ", "### 2.4 ").ShouldContain("`8*13+9 = 113 → 120 px");
    }

    [Fact]
    public void An_explicit_default_column_width_takes_section_2_2_verbatim()
    {
        // §2.3 branch 1: px(w) and nothing else. With the padding it would be 139 px and with the
        // rounding 136; the right answer is 130.
        GridMath.DefaultColumnWidthPx(10.0, null, CalibriElevenMdwPx).ShouldBe(130.0);
    }

    [Fact]
    public void An_explicit_default_column_width_beats_a_stated_baseColWidth()
    {
        // §2.3's two steps are ordered, and a writer may state both. Branch 1 is step 1, so a
        // @baseColWidth beside a @defaultColWidth changes nothing — asserted with a base whose own
        // branch would give a very different answer (20×13+9 = 269 → 272 px).
        GridMath.DefaultColumnWidthPx(10.0, baseColumnWidth: 20, CalibriElevenMdwPx).ShouldBe(130.0);
        GridMath.DefaultColumnWidthPx(null, baseColumnWidth: 20, CalibriElevenMdwPx).ShouldBe(272.0);

        // A count no file Excel opens can state is only kept in bounds: 255×13+9 = 3324 → 3328 px.
        GridMath.DefaultColumnWidthPx(null, baseColumnWidth: int.MaxValue, CalibriElevenMdwPx).ShouldBe(3328.0);
        GridMath.DefaultColumnWidthPx(null, baseColumnWidth: -5, CalibriElevenMdwPx).ShouldBe(16.0);
    }

    [Fact]
    public void The_reverse_formula_inverts_the_forward_one_at_the_documents_own_example()
    {
        // Ten characters at an MDW of 7 are the stored width §2.2's forward example starts from: it is
        // what an Excel on an ordinary display writes.
        GridMath.StoredWidthFromCharacters(10, 7).ShouldBe(10.7109375);

        Section("### 2.2 ", "### 2.3 ")
            .ShouldContain("`width = Truncate((chars * MDW + pad) / MDW * 256) / 256`");

        // It is not an exact inverse in general — the forward formula truncates to whole pixels —
        // so the round trip is asserted where §2.2 asserts it: on the pixel count, over a spread of
        // character counts and MDWs.
        foreach (int mdw in (int[])[5, 6, 7, 8, 9, 12])
        {
            foreach (int chars in (int[])[1, 2, 5, 8, 10, 20, 50, 100])
            {
                GridMath.PixelsFromCharacters(GridMath.StoredWidthFromCharacters(chars, mdw), mdw)
                    .ShouldBe(
                        (chars * mdw) + GridMath.ColumnPaddingPx(mdw),
                        $"{chars} characters at MDW {mdw}");
            }
        }
    }

    [Theory]

    // Zero is a legitimate stored width and converts to zero pixels — which is NOT the same fact as
    // §2.4 step 2's hidden column, and SheetGridTests is where the two are separated.
    [InlineData(0.0, 0.0)]

    // The clamp's upper end, and the widest column a file can state.
    [InlineData(255.0, 3315.0)]

    // Past it: §2.4 step 5 clamps BEFORE conversion, so this is px(255) and not px(300).
    [InlineData(300.0, 3315.0)]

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
        // FS-03 §2.1's "at least 1" is what forecloses this, and it lives in ExcelFont. These are the
        // calls it protects: Truncate(128 / 0) is a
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
