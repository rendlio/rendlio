namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.5's fills: the pictures of <see cref="PatternFills"/>, the colour between two stops
/// (<see cref="GradientFills"/>), and the two <see cref="Fill"/> records.
/// </summary>
public sealed class FillsTests
{
    [Fact]
    public void A_tile_reads_from_the_top_left_a_row_at_a_time()
    {
        // They are Excel's own tiles as its PDF holds them.
        Picture(PatternType.LightHorizontal).ShouldBe(
            ["########", "########", "........", "........", "........", "........", "........", "........"]);
        Picture(PatternType.LightVertical).ShouldBe(
            ["##......", "##......", "##......", "##......", "##......", "##......", "##......", "##......"]);
        Picture(PatternType.LightDown).ShouldBe(
            ["##......", ".##.....", "..##....", "...##...", "....##..", ".....##.", "......##", "#......#"]);
        Picture(PatternType.LightUp).ShouldBe(
            ["...##...", "..##....", ".##.....", "##......", "#......#", "......##", ".....##.", "....##.."]);
    }

    [Theory]
    [InlineData(PatternType.None, "........ ........ ........ ........ ........ ........ ........ ........")]
    [InlineData(PatternType.Solid, "######## ######## ######## ######## ######## ######## ######## ########")]
    [InlineData(PatternType.Gray0625, "#....... ........ ........ ........ ....#... ........ ........ ........")]
    [InlineData(PatternType.Gray125, "#....... ........ ....#... ........ #....... ........ ....#... ........")]
    [InlineData(PatternType.LightGray, "#...#... ........ ..#...#. ........ #...#... ........ ..#...#. ........")]
    [InlineData(PatternType.MediumGray, "#...#... ..#...#. #...#... ..#...#. #...#... ..#...#. #...#... ..#...#.")]
    [InlineData(PatternType.DarkGray, "#.#.#.#. .#.#.#.# #.#.#.#. .#.#.#.# #.#.#.#. .#.#.#.# #.#.#.#. .#.#.#.#")]
    [InlineData(PatternType.LightGrid, "######## ######## ##...... ##...... ##...... ##...... ##...... ##......")]
    [InlineData(PatternType.LightTrellis, "##.##... .###.... .###.... ##.##... #...##.# .....### .....### #...##.#")]
    [InlineData(PatternType.DarkHorizontal, "######## ######## ######## ######## ........ ........ ........ ........")]
    [InlineData(PatternType.DarkVertical, "####.... ####.... ####.... ####.... ####.... ####.... ####.... ####....")]
    [InlineData(PatternType.DarkDown, "####.... .####... ..####.. ...####. ....#### #....### ##....## ###....#")]
    [InlineData(PatternType.DarkUp, "..####.. .####... ####.... ###....# ##....## #....### ....#### ...####.")]
    [InlineData(PatternType.DarkGrid, "####.... ####.... ####.... ####.... ....#### ....#### ....#### ....####")]
    [InlineData(PatternType.DarkTrellis, "######## .######. ..####.. .######. ######## ###..### ##....## ###..###")]
    public void The_other_tiles_are_the_ones_in_Excels_own_page(PatternType pattern, string rows)
    {
        // `none` and `solid` have no picture of their own. The others were decoded on 2026-12-30 from the PDF that
        // Excel 16.0.20625 makes of STY/pattern-fills-all, not from the table under test.
        string.Join(' ', Picture(pattern)).ShouldBe(rows);
    }

    private static string[] Picture(PatternType pattern) =>
        [.. Enumerable.Range(0, 8).Select(row => string.Concat(Enumerable.Range(0, 8).Select(
            column => (PatternFills.Tile(pattern) >> (63 - (8 * row) - column) & 1) == 1 ? '#' : '.')))];

    [Fact]
    public void A_pattern_outside_the_nineteen_is_refused()
    {
        // Unreachable from a parse — the reader maps only the nineteen spellings — so this keeps
        // the table total rather than covering a case a workbook can trigger.
        Should.Throw<ArgumentOutOfRangeException>(() => PatternFills.Tile((PatternType)99));
    }

    [Fact]
    public void The_default_fill_is_a_none_pattern_over_section_6_5s_defaults()
    {
        // What `fillId` 0 is in a workbook with no fills table, and what a `fill` element with no
        // child states.
        Fill.None.Type.ShouldBe(PatternType.None);
        Fill.None.Foreground.ShouldBe(Rgba.Black);
        Fill.None.Background.ShouldBe(Rgba.White);
        Fill.None.Paints.ShouldBeFalse();
    }

    [Fact]
    public void Every_fill_paints_but_a_pattern_of_none()
    {
        foreach (PatternType pattern in Enum.GetValues<PatternType>())
        {
            new Fill.Pattern(pattern, Rgba.Black, Rgba.White).Paints.ShouldBe(pattern != PatternType.None, pattern.ToString());
        }

        // Excel fills a cell black whose gradient has no stop.
        new Fill.Gradient(GradientType.Linear, Degree: 0, Left: 0, Right: 0, Top: 0, Bottom: 0, []).Paints.ShouldBeTrue();
    }

    [Fact]
    public void The_interpolation_is_per_channel_and_rounds_half_away_from_zero()
    {
        // 0 -> 255 at t = 0.5 is exactly 127.5 in every channel: 128 under §6.5's rule, 128 under
        // banker's rounding too, and 127 under truncation — which is the failure this catches.
        GradientFills.Interpolate(Rgba.Black, Rgba.White, 0.5)
            .ShouldBe(Rgba.FromRgb(0x80, 0x80, 0x80));

        GradientFills.Interpolate(Rgba.FromRgb(0x10, 0x20, 0x30), Rgba.FromRgb(0x90, 0xB0, 0xD0), 0.5)
            .ShouldBe(Rgba.FromRgb(0x50, 0x68, 0x80));

        GradientFills.Interpolate(Rgba.Black, Rgba.White, 0.0).ShouldBe(Rgba.Black);
        GradientFills.Interpolate(Rgba.Black, Rgba.White, 1.0).ShouldBe(Rgba.White);
        GradientFills.Interpolate(Rgba.Black, Rgba.White, 0.5).IsOpaque.ShouldBeTrue();

        // 127.5 is an EVEN x.5, so the two rows above cannot tell "half away from zero" from
        // banker's rounding. The odd-x.5 theory below is what does that.
    }

    [Theory]
    [InlineData(0, 5, 3)]       // 2.5 -> 3 away from zero, 2 to even
    [InlineData(0, 3, 2)]       // 1.5 -> 2 away from zero, 2 to even (the control)
    [InlineData(2, 9, 6)]       // 5.5 -> 6 away from zero, 6 to even (the control)
    [InlineData(0, 7, 4)]       // 3.5 -> 4 away from zero, 4 to even (the control)
    [InlineData(4, 9, 7)]       // 6.5 -> 7 away from zero, 6 to even
    [InlineData(0, 1, 1)]       // 0.5 -> 1 away from zero, 0 to even
    public void The_interpolation_rounds_half_away_from_zero_where_the_modes_disagree(
        byte from,
        byte to,
        byte expected)
    {
        // The rounding mode is FS-01 OPEN-29 (j). Three of these rows land on an ODD x.5,
        // where MidpointRounding.ToEven gives a different byte; the three even-x.5 controls are
        // here so a reader can see which rows are doing the work.
        GradientFills.Interpolate(
                Rgba.FromRgb(from, from, from),
                Rgba.FromRgb(to, to, to),
                0.5)
            .ShouldBe(Rgba.FromRgb(expected, expected, expected));
    }

    [Fact]
    public void The_interpolation_refuses_a_fraction_that_is_not_a_fraction()
    {
        // All unreachable from a parse — a stop's position is inside §6.5's 0..1 and finite before
        // it reaches the model — so these refuse a programming error rather than a document. NaN is
        // included because the two range checks are the only thing standing between it and a
        // channel cast that would silently produce 0.
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, -0.001));
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, 1.001));
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, double.NaN));
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, double.PositiveInfinity));
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, double.NegativeInfinity));
    }
}
