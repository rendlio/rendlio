using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/icon-sets-all</c> — FS-04 §5.10 asserted against the committed bytes: every
/// row of its built-in table, the threshold walk over each, <c>@gte</c> both ways over a value
/// equal to a threshold, <c>@reverse</c>, <c>@showValue</c>, the value classes that get no icon,
/// and the three rule shapes the section does not apply.
/// </summary>
/// <remarks>
/// <para>Twenty-nine rules, one per row of the sheet, each at a <c>@priority</c> equal to its row
/// and each over the five cells of that row alone. So a rule and the cells it answers for are the
/// same number throughout, and nothing here depends on §3 step 5's one-per-kind claiming — that is
/// <c>CF/priority-stop</c>'s subject, and a fixture asserting glyph ids should not also be asserting
/// which of two rules produced them.</para>
/// <para>The thresholds are chosen so the row's five values reach every position of its set:
/// 0,0,1,2,2 for a three-icon set, 0,1,2,3,3 for a four-icon one and 0,1,2,3,4 for a five-icon one.
/// A set whose top or bottom glyph no cell selected would leave that position of §5.10's table
/// asserted by nothing.</para>
/// </remarks>
public sealed class IconSetsAllFixtureTests
{
    /// <summary>The columns each rule's row covers, in order — §5.10's <c>v</c> ascending.</summary>
    private static readonly string[] Columns = ["A", "B", "C", "D", "E"];

    /// <summary>
    /// The rows of FS-04 §5.10's table, in the fixture's own order, with the <c>idx</c> its five
    /// values select.
    /// </summary>
    /// <remarks>
    /// Row 4 is the one rule that omits <c>@iconSet</c>: FS-04 §1 defaults the attribute to
    /// <c>3TrafficLights1</c>, and this is the only place in the tree where that default decides
    /// what is drawn.
    /// </remarks>
    public static TheoryData<int, string[], int[]> TableRows()
    {
        TheoryData<int, string[], int[]> data = [];
        int[] three = [0, 0, 1, 2, 2];
        int[] four = [0, 1, 2, 3, 3];
        int[] five = [0, 1, 2, 3, 4];

        foreach ((int row, string set) in Sets)
        {
            string[] icons = Fs0410Table.Rows.Single(entry =>
                string.Equals(entry.Set, set, StringComparison.Ordinal)).Icons;

            data.Add(row, icons, icons.Length switch { 3 => three, 4 => four, _ => five });
        }

        return data;
    }

    /// <summary>The set each of the fixture's first twenty rules resolves to.</summary>
    private static (int Row, string Set)[] Sets =>
    [
        (1, "3Arrows"),
        (2, "3ArrowsGray"),
        (3, "3Flags"),
        (4, "3TrafficLights1"),
        (5, "3TrafficLights2"),
        (6, "3Signs"),
        (7, "3Symbols"),
        (8, "3Symbols2"),
        (9, "4Arrows"),
        (10, "4ArrowsGray"),
        (11, "4RedToBlack"),
        (12, "4Rating"),
        (13, "4TrafficLights"),
        (14, "5Arrows"),
        (15, "5ArrowsGray"),
        (16, "5Rating"),
        (17, "5Quarters"),
        (18, "3Triangles"),
        (19, "3Stars"),
        (20, "5Boxes"),
    ];

    [Theory]
    [MemberData(nameof(TableRows))]
    public void Every_row_of_section_5_10s_table_selects_its_own_glyph_at_every_position(
        int row,
        string[] icons,
        int[] expected)
    {
        // §5.10's walk and its table in one assertion: the idx the five values select, and the id
        // the set names at each of them. Asserting the id and not only the index is what makes this
        // about §5.10's table rather than about arithmetic — an off-by-one in the set lookup keeps
        // every index and draws the wrong picture.
        CfRunResult run = Run();

        for (int at = 0; at < Columns.Length; at++)
        {
            CfIconPlan plan = Icon(run, Columns[at] + row.ToString(Invariant));

            plan.Index.ShouldBe(expected[at], customMessage: Columns[at] + row.ToString(Invariant));
            plan.IconId.ShouldBe(icons[expected[at]], customMessage: Columns[at] + row.ToString(Invariant));
        }
    }

    [Fact]
    public void The_table_rows_asserted_are_every_row_section_5_10_prints()
    {
        // This class says it asserts "every row of its built-in table", and `Sets` is the hand list
        // that decides which rows those are. `Fs0410Table` is the FS's own table, held to the
        // document by `CfIconAssetTests.The_transcribed_table_is_the_one_FS_04_5_10_actually_prints`
        // — so tying the two makes the completeness claim falsifiable rather than editorial.
        //
        // Nothing did. Measured: with `(11, "4RedToBlack")` dropped from `Sets`, this assembly ran
        // green — the theory quietly lost a row, `4RedToBlack` was left exercised by nothing in the
        // fixture, and no gate saw it: the whole-assembly floor is 1 101, and the report counts
        // below key on the twenty-nine rules the sheet declares and not on which of §5.10's sets
        // they name. The shape that reaches this in the other direction is a set added to §5.10 and
        // to the asset with no fixture row for it, which is what Open 15's calibration or a further
        // x14 row would be.
        Fs0410Table.SetCount.ShouldBeGreaterThan(0);

        Sets.Select(static entry => entry.Set)
            .ShouldBe(Fs0410Table.Rows.Select(static row => row.Set));

        // And the row each one sits on: §5.10's table order, one rule per sheet row counting from 1,
        // which is what lets every other assertion here address a cell by its set's position.
        Sets.Select(static entry => entry.Row).ShouldBe(Enumerable.Range(1, Fs0410Table.SetCount));
    }

    [Fact]
    public void The_three_x14_set_names_resolve_on_a_classic_rule()
    {
        // §5.10: "the §5.10 table is the resolver domain", and it holds `3Triangles`, `3Stars` and
        // `5Boxes` as rows of its own. A classic `@iconSet` naming one is therefore rendered like
        // any other row rather than being W2508's case — which is only visible from the report:
        // rows 18–20 draw glyphs, and no warning is raised about them.
        CfRunResult run = Run();

        Icon(run, "A18").IconId.ShouldBe("triangle-down-red");
        Icon(run, "E19").IconId.ShouldBe("star-full");
        Icon(run, "C20").IconId.ShouldBe("boxes-2");

        string[] located = [.. run.Warnings.Select(static warning => warning.Location?.Ref ?? string.Empty)];
        located.ShouldNotContain("A18:E18");
        located.ShouldNotContain("A19:E19");
        located.ShouldNotContain("A20:E20");
    }

    [Theory]
    [InlineData("A21", 0)]
    [InlineData("B21", 1)]
    [InlineData("C21", 1)]
    [InlineData("D21", 2)]
    [InlineData("E21", 2)]
    [InlineData("A22", 0)]
    [InlineData("B22", 0)]
    [InlineData("C22", 1)]
    [InlineData("D22", 1)]
    [InlineData("E22", 2)]
    public void Gte_decides_the_cell_whose_value_equals_a_threshold(string reference, int expected)
    {
        // §5.10: "(`cfvo_i.gte==1` ? v ≥ t_i : v > t_i)". Rows 21 and 22 state the same set over the
        // same five values — 0, 33, 50, 67, 100 — against `num` thresholds 33 and 67, so B and D sit
        // exactly on one. Row 21 omits @gte, which §1 defaults set; row 22 clears it on both cfvos,
        // and the two cells on the boundary step back a position while the other three do not move.
        Run().At(reference).Icon.ShouldNotBeNull().Index.ShouldBe(expected);
    }

    [Fact]
    public void Reverse_remaps_the_glyph_and_leaves_the_thresholds_alone()
    {
        // §5.10: "`reverse=1` → glyph = icons[n−1−idx] (thresholds unchanged)". Row 23 is row 1's
        // set, values and thresholds with @reverse set, so `Index` is row 1's answer cell for cell
        // and only `IconId` is mirrored. Asserting both is the whole point: a reading that reversed
        // the thresholds instead would give the same five glyphs and different indices.
        CfRunResult run = Run();

        Columns.Select(column => Icon(run, column + "23").Index).ShouldBe([0, 0, 1, 2, 2]);
        Columns.Select(column => Icon(run, column + "23").IconId).ShouldBe(
        [
            "arrow-up-green",
            "arrow-up-green",
            "arrow-side-yellow",
            "arrow-down-red",
            "arrow-down-red",
        ]);
    }

    [Fact]
    public void ShowValue_clear_suppresses_the_cells_text_ops_and_set_does_not()
    {
        // §5.10: "`showValue=0` suppresses the cell's TextRun ops". Row 24 clears it and row 25
        // states it, so the flag is asserted against a control that differs in nothing else — the
        // two rules state different sets only because a fixture reading better with one rule per
        // row should not repeat a set it can spend on coverage.
        CfRunResult run = Run();

        foreach (string column in Columns)
        {
            run.At(column + "24").SuppressTextOps.ShouldBeTrue(column + "24");
            run.At(column + "25").SuppressTextOps.ShouldBeFalse(column + "25");
        }
    }

    [Fact]
    public void The_metrics_the_plan_carries_are_section_5_10s_constants()
    {
        // §5.10's rendering paragraph, read off the record FS-03 consumes: the box is 12 pt wide,
        // the leading inset is 0.9 pt, and left-aligned text shifts by the two together — 12 + 1.5.
        // The plan is where the paint site reads them, so this asserts them there rather than at the
        // constants they forward to. Row 1 is asked for its plan first because these numbers are
        // only §5.10's while there is a glyph they place; what the shift is *worth* end to end is
        // FS-03's text placement, and the §7 pipeline sibling's to assert.
        CfIconPlan plan = Icon(Run(), "A1");

        plan.IconId.ShouldBe("arrow-down-red");
        CfIconPlan.BoxWidthPt.ShouldBe(12.0);
        CfIconPlan.LeadingInsetPt.ShouldBe(0.9);
        CfIconPlan.TextShiftPt.ShouldBe(13.5);
    }

    [Theory]
    [InlineData("C26")]
    [InlineData("D26")]
    [InlineData("E26")]
    public void A_non_numeric_cell_gets_no_icon(string reference)
    {
        // §5.10: "Non-numeric cells get no icon". Row 26's C, D and E are a text, a boolean and an
        // error — the text spelt as a number, so a cell a reader sees as 50 is still not numeric.
        // The rule still matched nothing there, so the cell resolves to no plan at all rather than
        // to a plan with no glyph.
        Run().At(reference).Icon.ShouldBeNull();
    }

    [Fact]
    public void The_numeric_cells_beside_them_still_get_theirs()
    {
        // The other half of the row, and what makes the three assertions above about the value class
        // rather than about a rule that failed to apply: the same rule draws over A and B.
        CfRunResult run = Run();

        Icon(run, "A26").IconId.ShouldBe("cross-circled-red");
        Icon(run, "B26").IconId.ShouldBe("check-circled-green");
    }

    [Fact]
    public void An_unknown_set_name_raises_W2508_and_the_rule_is_not_applied()
    {
        // §5.10: "Unknown set name → rule not applied, W2508". Row 27 names a set outside the
        // section's table, so no cell of it draws and the rule matched none — "not applied" is
        // stronger than "claimed nothing", which is what the empty match list shows.
        CfRunResult run = Run();

        ReportWarning warning = run.Warning(CfWarnings.UnknownIconSet);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe($"Unknown icon set '{CfFixtureNames.UnknownIconSetName}'; rule not applied");
        warning.Location?.Sheet.ShouldBe(CfFixtureNames.IconSetsAllSheet);
        warning.Location?.Ref.ShouldBe("A27:E27");

        foreach (string column in Columns)
        {
            run.At(column + "27").Matched.ShouldBeEmpty(column + "27");
        }
    }

    [Fact]
    public void A_cfvo_count_the_set_does_not_take_is_not_applied_and_raises_no_code()
    {
        // FS-04 Open 32. Row 28 states three value objects against `4Rating`'s four icons, so
        // §5.10's `n` names two numbers and the walk is undefined. The documented fallback is the
        // row's — the rule is not applied — and FS-04's Warning-codes table has no row for the
        // shape, so nothing is raised: the whole of what the report says about it is the feature
        // occurrence asserted below.
        CfRunResult run = Run();

        foreach (string column in Columns)
        {
            run.At(column + "28").Matched.ShouldBeEmpty(column + "28");
        }

        // Two warnings on the sheet, and they belong to rows 27 and 29. A third would mean this row
        // had invented a code for itself.
        run.Warnings.Select(static warning => warning.Code).Order(StringComparer.Ordinal).ShouldBe(
            [CfWarnings.CustomIconsUnsupported, CfWarnings.UnknownIconSet]);
    }

    [Fact]
    public void The_custom_icon_twin_is_approximated_and_its_classic_set_still_renders()
    {
        // §5.10: "x14 per-position custom icons (`x14:cfIcon`) → M4; at M1 the built-in `@iconSet`
        // set is used, status approximated, W2507". Both halves, because they are what the row is
        // for: FS-04 §1's merge reports the custom list, and §5.10 draws the classic set anyway —
        // the flag changes the report, not the picture.
        CfRunResult run = Run();

        ReportWarning warning = run.Warning(CfWarnings.CustomIconsUnsupported);
        warning.Message.ShouldBe("Custom icon entries not supported; no icons are drawn (the rule's built-in set is 3Symbols2)");
        warning.Location?.Ref.ShouldBe("A29:E29");

        FeatureEntry custom = run.Feature(Features.F_CF_IconCustom, FeatureStatus.Approximated);
        custom.Count.ShouldBe(1);

        Columns.Select(column => Icon(run, column + "29").IconId).ShouldBe(
            ["cross-red", "cross-red", "exclaim-yellow", "check-green", "check-green"]);
    }

    [Fact]
    public void The_report_counts_every_applied_rule_rendered_and_every_withheld_one_unsupported()
    {
        // FS-00 §7's "silence is a defect", at §5.2's and §5.4's cadence: the status is a fact about
        // the rule, so the count is the number of rules in the file — twenty-seven applied and the
        // two §5.10 withheld. Gate G1's second criterion is the pair below: the two rules this
        // engine declines are both flagged, and neither is quietly counted as drawn.
        CfRunResult run = Run();

        run.Feature(Features.F_CF_IconSet, FeatureStatus.Rendered).Count.ShouldBe(27);

        FeatureEntry withheld = run.Feature(Features.F_CF_IconSet, FeatureStatus.Unsupported);
        withheld.Count.ShouldBe(2);
        withheld.Detail.ShouldNotBeNull().ShouldContain("FS-04 §5.10", Case.Sensitive);

        // A `rendered` entry carries no detail (FS-09 §3): a detail names a documented deviation,
        // and a rule §5.10 renders faithfully has none.
        run.Feature(Features.F_CF_IconSet, FeatureStatus.Rendered).Detail.ShouldBeNull();
    }

    [Fact]
    public void The_same_bytes_evaluate_to_the_same_answer_twice()
    {
        // FS-00 §3 R4, and DEVELOPMENT §2.4's "run twice, diff". The asset is parsed once per
        // process and the thresholds resolve through §4's lazy statistics, so a second evaluation
        // of the same fixture runs against warm state that the first one built — which is exactly
        // the arrangement where an order-dependent answer would show.
        //
        // The report is compared as a projection rather than as its own records: FeatureEntry
        // carries its locations as an IReadOnlyList, whose equality is the reference's, so two
        // byte-identical reports never compare equal as objects. The projection is every field a
        // reader of the report would see.
        Projection(Run()).ShouldBe(Projection(Run()));

        // And the per-cell answer, over a five-icon row so every position is exercised. Projected
        // for the same reason: a plan holds the rule, whose ranges and operands are lists, so two
        // plans off two evaluations of one file are equal in every field and unequal as objects.
        CfRunResult first = Run();
        CfRunResult second = Run();
        foreach (string column in Columns)
        {
            Selection(first, column + "16").ShouldBe(Selection(second, column + "16"), column + "16");
        }
    }

    /// <summary>What §5.10 decided for one cell: the rule, the value, the position and the glyph.</summary>
    private static string Selection(CfRunResult run, string reference) => run.At(reference).Icon is CfIconPlan plan
        ? string.Create(Invariant, $"{plan.Rule.Priority} {plan.Value} {plan.Index} {plan.IconId}")
        : "none";

    /// <summary>The report's features and warnings as text — everything a reader of one sees.</summary>
    private static string[] Projection(CfRunResult run) =>
    [
        .. run.Features.Select(entry => string.Create(
            Invariant,
            $"{entry.Id} {entry.Status} {entry.Count} {entry.LocationsTruncated} {entry.Detail} "
            + $"{string.Join('|', entry.Locations.Select(static at => at.Sheet + "!" + at.Ref))}")),
        .. run.Warnings.Select(static warning => string.Join(
            ' ',
            warning.Code,
            warning.Severity,
            warning.Message,
            warning.Location?.Sheet,
            warning.Location?.Ref)),
    ];

    private static System.Globalization.CultureInfo Invariant =>
        System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>The icon one cell renders, failing the test when the cell renders none.</summary>
    private static CfIconPlan Icon(CfRunResult run, string reference) =>
        run.At(reference).Icon.ShouldNotBeNull(reference);

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.IconSetsAll);
}
