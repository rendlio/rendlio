using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.10's semantics on their own: the two whole-rule refusals, the threshold walk, the
/// first cfvo's literal reading, <c>@gte</c> and <c>@reverse</c>.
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

    [Fact]
    public void A_set_name_outside_the_table_is_W2508_and_the_rule_is_not_applied()
    {
        // §5.10: "Unknown set name → rule not applied, W2508". The refusal carries the code and the
        // name, because W2508's template has a {name} hole and the report has to print the spelling
        // the file used rather than a description of it.
        CfIconRefusal refusal = CfIconSelection.Refusal(Spec("7Bogus", 33, 67)).ShouldNotBeNull();

        refusal.Code.ShouldBe(CfWarnings.UnknownIconSet);
        refusal.MessageArgument.ShouldBe("7Bogus");
        refusal.Detail.ShouldBe(CfIconSelection.UnknownSetDetail);
    }

    [Fact]
    public void The_set_lookup_is_case_sensitive()
    {
        // CfIconAsset.TryGetSet's documented rule, reached from here: @iconSet is an XSD
        // enumeration, so `3trafficlights1` is not one of its values — a producer that writes it has
        // written something this module cannot interpret rather than a differently-cased spelling of
        // something it can. The correctly-cased name beside it is what makes this about the case and
        // not about the name.
        CfIconSelection.Refusal(Spec("3trafficlights1", 33, 67)).ShouldNotBeNull();
        CfIconSelection.Refusal(Spec("3TrafficLights1", 33, 67)).ShouldBeNull();
    }

    [Theory]
    [InlineData("3TrafficLights1", 3)]
    [InlineData("4Rating", 4)]
    [InlineData("5Quarters", 5)]
    [InlineData("3Triangles", 3)]
    [InlineData("3Stars", 3)]
    [InlineData("5Boxes", 5)]
    public void A_rule_stating_its_sets_own_cfvo_count_is_applied(string set, int count)
    {
        // §5.10: "n icons require n cfvos". The three x14 names are in the theory because §5.10's
        // table "is the resolver domain" and lists them as rows of its own, so a classic @iconSet
        // naming one resolves here rather than reaching W2508.
        CfIconSelection.Refusal(Spec(set, Thresholds(count))).ShouldBeNull();
    }

    [Theory]
    [InlineData("4Rating", 3, "states 3 conditional-format value objects and '4Rating' takes 4")]
    [InlineData("4Rating", 5, "states 5 conditional-format value objects and '4Rating' takes 4")]
    [InlineData("3Flags", 2, "states 2 conditional-format value objects and '3Flags' takes 3")]
    [InlineData("5Boxes", 3, "states 3 conditional-format value objects and '5Boxes' takes 5")]
    public void A_cfvo_count_its_set_does_not_take_is_refused_with_no_code(
        string set,
        int count,
        string detail)
    {
        // FS-04 Open 32, both directions — too few thresholds and too many. The documented fallback
        // is the row's: the rule is not applied, and no warning code is raised because FS-04's table
        // has no row for the shape and inventing a W25xx is banned. The detail names both counts,
        // because "the rule was declined" is not actionable and "it states three where its set takes
        // four" is.
        CfIconRefusal refusal = CfIconSelection.Refusal(Spec(set, Thresholds(count))).ShouldNotBeNull();

        refusal.Code.ShouldBeNull();
        refusal.MessageArgument.ShouldBeEmpty();
        refusal.Detail.ShouldContain(detail, Case.Sensitive);

        // The row's own number is not written here: it is picked by appending "the next number", so
        // a sibling reaching `main` first moves it. Fs04FixtureWiringTests holds the number against
        // every document that cites it, including this very string; what belongs here is that the
        // detail cites the row at all, which is what makes the refusal a documented fallback.
        refusal.Detail.ShouldContain("OPEN-", Case.Sensitive);
    }

    [Theory]
    [InlineData(-1000, 0)]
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
        // §5.10's `idx`, over the whole real line: below the first threshold, on each of the two,
        // between them, and past the last. The two out-of-range values matter because §4's
        // thresholds are resolved over the rule's own domain and a cell of the rule's range can sit
        // outside it — the walk has no clamp and neither should it.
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
    [InlineData(CfvoType.Min)]
    [InlineData(CfvoType.Max)]
    [InlineData(CfvoType.Percentile)]
    public void The_first_cfvo_is_never_resolved(CfvoType type)
    {
        // §5.10: "the first is by convention `percent 0` and is taken literally", which the walk
        // makes observable by never reading `t_0` — its `i == 0` clause answers true on its own.
        // Each of these three first cfvos would resolve to something quite different through §4
        // (0, 100 and the 100th percentile of the domain), and none of them moves a single cell.
        IconSetSpec icons = new(
            "3TrafficLights1",
            [Cfvo(type, 100), Cfvo(CfvoType.Num, 33), Cfvo(CfvoType.Num, 67)],
            ShowValue: true,
            Reverse: false);

        CfIconSelection.Select(icons, ZeroToHundred, 0).Index.ShouldBe(0);
        CfIconSelection.Select(icons, ZeroToHundred, 50).Index.ShouldBe(1);
        CfIconSelection.Select(icons, ZeroToHundred, 100).Index.ShouldBe(2);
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
    public void The_walk_refuses_a_rule_the_collector_would_have_withheld()
    {
        // Both refusals again, from the other side. CfRuleCollection tests Refusal before any cell,
        // so neither shape can reach Select — and if one ever did, the contradiction is named rather
        // than silently drawing the wrong glyph or stepping off the set.
        Should.Throw<InvalidOperationException>(
            () => CfIconSelection.Select(Spec("7Bogus", 33, 67), ZeroToHundred, 50))
            .Message.ShouldContain("W2508", Case.Sensitive);

        Should.Throw<InvalidOperationException>(
            () => CfIconSelection.Select(Spec("4Rating", 33, 67), ZeroToHundred, 50))
            .Message.ShouldContain("Open 32", Case.Sensitive);
    }

    [Fact]
    public void Every_argument_is_guarded()
    {
        Should.Throw<ArgumentNullException>(() => CfIconSelection.Refusal(null!));
        Should.Throw<ArgumentNullException>(() => CfIconSelection.Glyph(null!));
        Should.Throw<ArgumentNullException>(
            () => CfIconSelection.Select(null!, ZeroToHundred, 1));
        Should.Throw<ArgumentNullException>(
            () => CfIconSelection.Select(Spec("3Flags", 33, 67), null!, 1));
    }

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
