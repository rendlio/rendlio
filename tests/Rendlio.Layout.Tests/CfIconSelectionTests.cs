using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.10's semantics on their own: which set a name stands for, the threshold walk, the first
/// cfvo's literal reading, a threshold count the set does not have, <c>@gte</c> and <c>@reverse</c>.
/// </summary>
/// <remarks>
/// Hand-built specs, for the reason <see cref="CfSheet"/> gives about §4's arithmetic: <c>idx</c> is
/// a function of a value, a list of value objects and a set's length, and shapes like a cfvo count
/// its set does not take are ones no producer writes and no committed workbook should have to carry
/// for a branch to be reachable. What a hand-built spec cannot answer — that the parse produces
/// these shapes, that the report says the right thing about them and that a whole sheet of them
/// evaluates the same way twice — is <c>CF/icon-sets-all</c>'s, asserted in
/// <see cref="IconSetsAllFixtureTests"/>.
/// </remarks>
public sealed class CfIconSelectionTests
{
    /// <summary>Statistics over 0…100, so a <c>percent p</c> cfvo resolves to <c>p</c>.</summary>
    private static CfRangeStatistics ZeroToHundred =>
        CfSheet.Over(CfSheet.OfColumn("A", 0, 25, 50, 75, 100), "A1", "A9");

    [Theory]
    [InlineData("3TrafficLights1", true)]
    [InlineData("5Quarters", true)]
    [InlineData("3trafficlights1", false)]
    [InlineData("7Bogus", false)]
    [InlineData("3Triangles", false)]
    [InlineData("3Stars", false)]
    [InlineData("5Boxes", false)]
    public void A_classic_rule_knows_the_seventeen_classic_names(string set, bool known) =>
        CfIconSelection.Knows(Spec(set)).ShouldBe(known);

    /// <summary>
    /// Excel's own answers: sheet <c>IconCount</c> of <c>tools/oracle-probe/fs04-cf-paint-author.py</c>,
    /// whose range holds −100 to 100. A position without a threshold is one the value takes above zero,
    /// a threshold past the set's last position is not read, and an unknown name is the traffic lights.
    /// </summary>
    [Theory]
    [InlineData("4Rating", new[] { 0, 33, 67 }, "bars-1 bars-1 bars-2 bars-2 bars-4 bars-4 bars-4 bars-4")]
    [InlineData("4Rating", new[] { 0 }, "bars-1 bars-1 bars-1 bars-1 bars-4 bars-4 bars-4 bars-4")]
    [InlineData("5Arrows", new[] { 0, 33, 67 }, "arrow-down-red arrow-down-red arrow-downincline-yellow arrow-downincline-yellow arrow-up-green arrow-up-green arrow-up-green arrow-up-green")]
    [InlineData("3Arrows", new[] { 0, 25, 50, 75 }, "arrow-down-red arrow-side-yellow arrow-side-yellow arrow-up-green arrow-up-green arrow-up-green arrow-up-green arrow-up-green")]
    [InlineData("3Triangles", new[] { 0, 33, 67 }, "circle-red circle-red circle-yellow circle-yellow circle-yellow circle-yellow circle-green circle-green")]
    [InlineData("5Boxes", new[] { 0, 20, 40, 60, 80 }, "circle-red circle-yellow circle-green circle-green circle-green circle-green circle-green circle-green")]
    [InlineData("7Bogus", new[] { 0, 25, 50, 75 }, "circle-red circle-yellow circle-yellow circle-green circle-green circle-green circle-green circle-green")]
    [InlineData("3Stars", new[] { 0, 50 }, "circle-red circle-red circle-red circle-yellow circle-green circle-green circle-green circle-green")]
    [InlineData("5Quarters", new[] { 0, 20, 40, 60 }, "quarter-0 quarter-1 quarter-2 quarter-2 quarter-4 quarter-4 quarter-4 quarter-4")]
    public void A_set_with_another_number_of_thresholds_draws_what_Excel_draws(string set, int[] percents, string expected)
    {
        double[] values = [-100, -50, -1, 0, 1, 25, 50, 100];
        CfRangeStatistics statistics = CfSheet.Over(CfSheet.OfColumn("A", values), "A1", "A8");
        IconSetSpec icons = new(
            set,
            [.. percents.Select(static percent => Cfvo(CfvoType.Percent, percent))],
            ShowValue: true,
            Reverse: false);

        string.Join(' ', values.Select(value => CfIconSelection.Select(icons, statistics, value).IconId)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(-1000, -1)]
    [InlineData(0, 0)]
    [InlineData(32.9, 0)]
    [InlineData(33, 1)]
    [InlineData(66.9, 1)]
    [InlineData(67, 2)]
    [InlineData(1000, 2)]
    public void The_walk_returns_the_largest_position_whose_threshold_the_value_reaches(
        double value,
        int expected)
    {
        // §5.10's `idx`, over the whole real line: below the first of the three thresholds, on each,
        // between them, and past the last. -1 is a value that reaches none, which has no icon.
        CfIconSelection.Select(Spec("3TrafficLights1", 33, 67), ZeroToHundred, value)
            .Index.ShouldBe(expected);
    }

    [Theory]
    [InlineData(true, 33, 1)]
    [InlineData(false, 33, 0)]
    [InlineData(true, 67, 2)]
    [InlineData(false, 67, 1)]
    public void Gte_decides_only_the_value_equal_to_a_threshold(bool gte, double value, int expected)
    {
        // §5.10: "(`cfvo_i.gte==1` ? v ≥ t_i : v > t_i)". Asserted at v = t, which is the only place
        // the two readings differ — a test at any other value passes whichever way the comparison
        // is spelt.
        IconSetSpec icons = new(
            "3TrafficLights1",
            [Cfvo(CfvoType.Percent, 0), Cfvo(CfvoType.Num, 33, gte), Cfvo(CfvoType.Num, 67, gte)],
            ShowValue: true,
            Reverse: false);

        CfIconSelection.Select(icons, ZeroToHundred, value).Index.ShouldBe(expected);
    }

    [Fact]
    public void Gte_is_read_per_cfvo_and_not_off_the_rule()
    {
        // §5.10 states the test inside the walk, against `cfvo_i`, so two value objects of one rule
        // may answer differently. Nothing in the schema makes @gte uniform and FS-04 §1 defaults it
        // per cfvo, so a reading that took the first one's flag for the rule would agree with every
        // file a producer writes and disagree with this one.
        IconSetSpec icons = new(
            "3TrafficLights1",
            [Cfvo(CfvoType.Percent, 0), Cfvo(CfvoType.Num, 33, gte: false), Cfvo(CfvoType.Num, 67, gte: true)],
            ShowValue: true,
            Reverse: false);

        CfIconSelection.Select(icons, ZeroToHundred, 33).Index.ShouldBe(0);
        CfIconSelection.Select(icons, ZeroToHundred, 67).Index.ShouldBe(2);
    }

    [Theory]
    [InlineData(CfvoType.Num, 20, true, "none red red yellow green")]
    [InlineData(CfvoType.Num, 20, false, "none none red yellow green")]
    [InlineData(CfvoType.Percent, 25, true, "none none red yellow green")]
    [InlineData(CfvoType.Percentile, 60, true, "none none none yellow green")]

    // Above the second one: what reaches that has its icon.
    [InlineData(CfvoType.Num, 90, true, "none none none yellow green")]

    // Above the lowest value, which every value but that one is.
    [InlineData(CfvoType.Percent, 0, false, "none red red yellow green")]
    public void A_value_below_the_first_threshold_has_no_icon(CfvoType type, double from, bool gte, string expected)
    {
        IconSetSpec icons = new(
            "3TrafficLights1",
            [Cfvo(type, from, gte), Cfvo(CfvoType.Num, 40), Cfvo(CfvoType.Num, 67)],
            ShowValue: true,
            Reverse: false);

        Over(icons, 0, 20, 30, 50, 100).ShouldBe(expected);

        // Turned over it is the icons that change places, and none stays none.
        Over(icons with { Reverse = true }, 0, 20, 30, 50, 100).ShouldBe(
            expected.Replace("red", "x", StringComparison.Ordinal)
                .Replace("green", "red", StringComparison.Ordinal)
                .Replace("x", "green", StringComparison.Ordinal));
        CfIconSelection.Select(icons, ZeroToHundred, 0).ShouldBe((-1, CfIconSelection.NoIcon));
    }

    [Fact]
    public void Thresholds_that_are_not_there_are_no_reason_for_the_lowest_icon()
    {
        // One of three: from above zero on it is the highest icon, and what does not reach the one has none.
        IconSetSpec icons = new("3TrafficLights1", [Cfvo(CfvoType.Num, 20)], ShowValue: true, Reverse: false);

        Over(icons, -10, 0, 5, 20, 100).ShouldBe("none none green green green");
    }

    [Theory]
    [InlineData(CfvoType.Min)]
    [InlineData(CfvoType.Max)]
    public void The_lowest_and_the_highest_value_as_a_threshold_are_zero(CfvoType type)
    {
        foreach (double value in new[] { double.NaN, 40d })
        {
            Cfvo zero = Cfvo(type, value);
            Cfvo above = zero with { Gte = false };
            Cfvo low = Cfvo(CfvoType.Num, -100);

            At(zero, Cfvo(CfvoType.Num, 20), Cfvo(CfvoType.Num, 70)).ShouldBe("none red red yellow green");
            At(above, Cfvo(CfvoType.Num, 20), Cfvo(CfvoType.Num, 70)).ShouldBe("none none red yellow green");
            At(low, zero, Cfvo(CfvoType.Num, 70)).ShouldBe("red yellow yellow yellow green");
            At(low, Cfvo(CfvoType.Num, -20), zero).ShouldBe("yellow green green green green");
        }

        string At(params Cfvo[] cfvos) =>
            Over(new IconSetSpec("3TrafficLights1", cfvos, ShowValue: true, Reverse: false), -10, 0, 1, 50, 100);
    }

    [Fact]
    public void The_lowest_of_values_too_far_apart_still_has_the_first_icon()
    {
        // From -1e308 to 1e308 is further than a double can hold; 0 percent of the way is the lowest all the same.
        CfRangeStatistics statistics = CfSheet.Over(CfSheet.OfColumn("A", -1e308, 1e308), "A1", "A2");

        CfIconSelection.Select(Spec("3TrafficLights1", 33, 67), statistics, -1e308).ShouldBe((0, "circle-red"));
    }

    [Theory]
    [InlineData(0, 0, "circle-red")]
    [InlineData(50, 1, "circle-yellow")]
    [InlineData(100, 2, "circle-green")]
    public void Without_reverse_the_glyph_is_the_sets_idxth(double value, int index, string icon)
    {
        (int Index, string IconId) selected =
            CfIconSelection.Select(Spec("3TrafficLights1", 33, 67), ZeroToHundred, value);

        selected.Index.ShouldBe(index);
        selected.IconId.ShouldBe(icon);
    }

    [Theory]
    [InlineData(0, 0, "circle-green")]
    [InlineData(50, 1, "circle-yellow")]
    [InlineData(100, 2, "circle-red")]
    public void Reverse_mirrors_the_glyph_and_leaves_idx_alone(double value, int index, string icon)
    {
        // §5.10: "`reverse=1` → glyph = icons[n−1−idx] (thresholds unchanged)". The index asserted
        // beside the id is what makes the parenthesis falsifiable: a reading that reversed the
        // thresholds would return the same three glyphs against different indices.
        IconSetSpec icons = Spec("3TrafficLights1", 33, 67) with { Reverse = true };
        (int Index, string IconId) selected = CfIconSelection.Select(icons, ZeroToHundred, value);

        selected.Index.ShouldBe(index);
        selected.IconId.ShouldBe(icon);
    }

    [Fact]
    public void Reverse_over_a_five_icon_set_mirrors_the_middle_onto_itself()
    {
        // The odd-length case, where an off-by-one in `n−1−idx` is invisible at the centre and
        // visible at both ends. A four-icon set has no fixed point at all, which is why the pair
        // below is asserted with it.
        IconSetSpec five = Spec("5Quarters", 20, 40, 60, 80) with { Reverse = true };

        CfIconSelection.Select(five, ZeroToHundred, 0).IconId.ShouldBe("quarter-4");
        CfIconSelection.Select(five, ZeroToHundred, 50).IconId.ShouldBe("quarter-2");
        CfIconSelection.Select(five, ZeroToHundred, 100).IconId.ShouldBe("quarter-0");

        IconSetSpec four = Spec("4Rating", 25, 50, 75) with { Reverse = true };
        CfIconSelection.Select(four, ZeroToHundred, 0).IconId.ShouldBe("bars-4");
        CfIconSelection.Select(four, ZeroToHundred, 100).IconId.ShouldBe("bars-1");
    }

    [Fact]
    public void A_threshold_with_no_resolution_leaves_the_walk_where_it_was()
    {
        // §4's null: a domain holding no number leaves `min(V)` and `max(V)` undefined, so a
        // `percent` cfvo resolves to nothing. It is unreachable through the evaluator — a numeric
        // cell a rule covers is inside that rule's own domain by construction — and it is asserted
        // anyway, because the alternative to a defined answer here is an exception on a paint path.
        // The two positions below it still answer, which is the whole of "leaves the walk where it
        // was": idx falls back rather than the rule failing.
        CfRangeStatistics empty = CfSheet.Over(CfSheet.Of(("A1", CellValue.Blank.Instance)), "A1", "A9");
        IconSetSpec icons = new(
            "3TrafficLights1",
            [Cfvo(CfvoType.Percent, 0), Cfvo(CfvoType.Num, 33), Cfvo(CfvoType.Percent, 67)],
            ShowValue: true,
            Reverse: false);

        CfIconSelection.Select(icons, empty, 1000).Index.ShouldBe(1);
    }

    [Fact]
    public void The_glyph_lookup_answers_from_the_asset_the_id_came_out_of()
    {
        // The paint site's half of the contract: an id Select handed out resolves to a glyph with
        // layers to draw, and one it never could is a contradiction rather than a lookup that fails
        // quietly.
        CfIconSelection.Glyph("circle-green").Layers.ShouldNotBeEmpty();

        Should.Throw<InvalidOperationException>(() => CfIconSelection.Glyph("circle-heliotrope"))
            .Message.ShouldContain(CfIcons.SourcePath, Case.Sensitive);
    }

    [Fact]
    public void Every_argument_is_guarded()
    {
        Should.Throw<ArgumentNullException>(() => CfIconSelection.Knows(null!));
        Should.Throw<ArgumentNullException>(() => CfIconSelection.KnowsCustomIcons(null!));
        Should.Throw<ArgumentNullException>(() => CfIconSelection.Glyph(null!));
        Should.Throw<ArgumentNullException>(
            () => CfIconSelection.Select(null!, ZeroToHundred, 1));
        Should.Throw<ArgumentNullException>(
            () => CfIconSelection.Select(Spec("3Flags", 33, 67), null!, 1));
    }

    /// <summary>The colours of the traffic lights that values have in a range from 0 to 100.</summary>
    private static string Over(IconSetSpec icons, params double[] values) => string.Join(
        ' ',
        values.Select(value => CfIconSelection.Select(icons, ZeroToHundred, value).IconId.Replace("circle-", string.Empty, StringComparison.Ordinal)));

    /// <summary>A spec naming a set, with <c>percent 0</c> then the given thresholds as <c>num</c>.</summary>
    private static IconSetSpec Spec(string set, params double[] thresholds) => new(
        set,
        [Cfvo(CfvoType.Percent, 0), .. thresholds.Select(static value => Cfvo(CfvoType.Num, value))],
        ShowValue: true,
        Reverse: false);

    private static Cfvo Cfvo(CfvoType type, double value, bool gte = true) =>
        new(type, value, gte, Formula: null);

    /// <summary><c>count − 1</c> thresholds, so a spec built from them states <c>count</c> cfvos.</summary>
    private static double[] Thresholds(int count) =>
        [.. Enumerable.Range(1, count - 1).Select(at => 100.0 * at / count)];
}
