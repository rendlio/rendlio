using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/icon-sets-newer</c> — FS-04 §5.10 over the icon rules that stand only in the newer
/// part of the file: stars, triangles, boxes and sets put together from others, beside classic rules.
/// </summary>
/// <remarks>Every expectation is what Excel 16.0.20625 prints of these bytes; the fixture's README has the page.</remarks>
public sealed class IconSetsNewerFixtureTests
{
    private static readonly string[] Columns = ["A", "B", "C", "D", "E"];

    [Theory]
    [InlineData(1, "star-empty star-empty star-half star-full star-full")]
    [InlineData(2, "triangle-down-red triangle-down-red dash-yellow triangle-up-green triangle-up-green")]
    [InlineData(3, "boxes-0 boxes-1 boxes-2 boxes-3 boxes-4")]

    // Put together from 3Symbols, an empty place and 5Boxes; then with reverse, which does not turn the list.
    [InlineData(4, "cross-circled-red cross-circled-red none boxes-4 boxes-4")]
    [InlineData(5, "star-empty star-empty flag-yellow arrow-up-green arrow-up-green")]
    [InlineData(6, "star-full star-full star-half star-empty star-empty")]

    // Beside a classic rule: the lower priority first, and the classic one where they are equal.
    [InlineData(7, "star-empty star-empty star-half star-full star-full")]
    [InlineData(8, "arrow-down-red arrow-down-red arrow-side-yellow arrow-up-green arrow-up-green")]
    [InlineData(9, "arrow-down-red arrow-down-red arrow-side-yellow arrow-up-green arrow-up-green")]

    // One icon named for three places; three named by a set that does not say it is a custom one.
    [InlineData(11, "flag-red flag-red star-half star-full star-full")]
    [InlineData(12, "star-empty star-empty star-half star-full star-full")]

    // Empty places keep the cells from the classic rule after them; and gte=0 at 33 and 67.
    [InlineData(13, "none none none none none")]
    [InlineData(15, "star-empty star-empty star-half star-half star-full")]

    // From 20 on: what is below has none, not even that of the classic rule after it. The type min is zero.
    [InlineData(16, "none none star-empty star-half star-full")]
    [InlineData(17, "none none star-empty star-half star-full")]
    [InlineData(18, "none none arrow-up-green arrow-up-green arrow-up-green")]
    public void Every_cell_has_the_icon_Excel_prints(int row, string icons)
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.IconSetsNewer);

        string.Join(' ', Columns.Select(column => run.At($"{column}{row}").Icon.ShouldNotBeNull().IconId)).ShouldBe(icons);
    }

    [Fact]
    public void A_rule_without_a_priority_is_no_rule()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.IconSetsNewer);

        foreach (string column in Columns)
        {
            run.At(column + "10").Icon.ShouldBeNull();
        }
    }

    [Fact]
    public void Texts_truth_values_and_errors_have_no_icon()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.IconSetsNewer);

        Columns.Select(column => run.At(column + "14").Icon?.IconId).ShouldBe(["star-empty", "star-full", null, null, null]);
    }

    [Fact]
    public void ShowValue_hides_the_numbers_and_an_empty_place_hides_none()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.IconSetsNewer);

        run.At("A6").SuppressTextOps.ShouldBeTrue();
        run.At("C4").SuppressTextOps.ShouldBeFalse();
        run.At("A13").SuppressTextOps.ShouldBeFalse();
        run.At("A16").SuppressTextOps.ShouldBeFalse();
        run.At("A18").SuppressTextOps.ShouldBeTrue();
    }

    [Fact]
    public void The_report_names_the_sets_and_the_icons_as_drawn()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.IconSetsNewer);

        // Sixteen rules of the x14 half and six classic ones; four of the sixteen are custom sets.
        run.Feature(Features.F_CF_IconSet, FeatureStatus.Rendered).Count.ShouldBe(22);
        run.Feature(Features.F_CF_IconCustom, FeatureStatus.Rendered).Count.ShouldBe(4);

        // Row 10, whose rule states no priority and belongs to no classic one.
        run.Warnings.ShouldHaveSingleItem().Location!.Ref.ShouldBe("A10:E10");
    }

    [Fact]
    public void A_name_that_is_no_icon_leaves_the_sets_own_and_is_told()
    {
        // Excel does not open a workbook with one.
        IconSetSpec icons = Stars with
        {
            CustomIcons =
            [
                new CfCustomIcon("9Moons", 0),
                new CfCustomIcon("3Flags", 3),
                new CfCustomIcon("3Flags", null),
            ],
        };

        CfIconSelection.KnowsCustomIcons(icons).ShouldBeFalse();
        Icons(icons).ShouldBe("star-empty star-half star-full");
    }

    [Fact]
    public void A_custom_set_is_not_reversed_not_even_where_it_names_no_icon()
    {
        IconSetSpec icons = Stars with { Reverse = true, CustomIcons = [new CfCustomIcon("3Flags", 0)] };

        Icons(icons).ShouldBe("flag-red star-half star-full");
    }

    [Fact]
    public void The_newer_names_are_known_there_and_NoIcons_stands_for_the_arrows()
    {
        foreach (string name in new[] { "3Stars", "3Triangles", "5Boxes", "3Arrows", "NoIcons" })
        {
            CfIconSelection.Knows(Stars with { SetName = name }).ShouldBeTrue(name);
        }

        CfIconSelection.Knows(Stars with { SetName = "9Moons" }).ShouldBeFalse();
        Icons(Stars with { SetName = "NoIcons" }).ShouldBe("arrow-down-red arrow-side-yellow arrow-up-green");
    }

    [Fact]
    public void A_custom_icon_that_does_not_exist_is_told_and_the_rest_of_the_rule_is_drawn()
    {
        CompatibilityReport report = Reported(Rule(Stars with { CustomIcons = [new CfCustomIcon("9Moons", 0)] }), "star-empty");

        report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(CfWarnings.UnknownCustomIcon);
        FeatureEntry custom = report.Features.Single(static entry => entry.Id == Features.F_CF_IconCustom);
        custom.Status.ShouldBe(FeatureStatus.Approximated);
        custom.Detail.ShouldBe(CfRuleCollection.UnknownCustomIconDetail);
    }

    [Fact]
    public void A_rule_with_content_that_is_not_read_is_told_and_not_drawn()
    {
        CompatibilityReport unread = Reported(Rule(Stars) with { UnreadContent = CfUnreadX14Content.Other }, icon: null);
        unread.Features.ShouldHaveSingleItem().Detail.ShouldBe(CfTwinMerge.OwnRuleDetail);
        unread.Warnings.Select(static warning => warning.Code)
            .ShouldBe([CfWarnings.OperandNotLiteralOrCellRef, CfWarnings.UnmatchableTwin]);
    }

    [Fact]
    public void A_rule_of_a_pivot_table_is_drawn_like_any_other()
    {
        CompatibilityReport pivot = Reported(Rule(Stars) with { Pivot = true }, "star-empty");

        pivot.Warnings.ShouldBeEmpty();
        pivot.Features.Single(static entry => entry.Id == Features.F_CF_Pivot).Status.ShouldBe(FeatureStatus.Rendered);
    }

    [Fact]
    public void An_empty_place_draws_nothing()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.IconSetsNewer);

        Drawn("C4").ShouldBeEmpty();
        Drawn("D4").ShouldNotBeEmpty();

        IReadOnlyList<IrOp> Drawn(string cell) => CfCellPaint.Icon(
            new IrRect(0d, 0d, 60d, 24d),
            run.At(cell).Icon.ShouldNotBeNull(),
            CellAlignment.Default,
            11);
    }

    /// <summary>The icons of the lowest, a middle and the highest value of a range from 0 to 100.</summary>
    private static string Icons(IconSetSpec icons)
    {
        CfRangeStatistics statistics = CfSheet.Over(CfSheet.OfColumn("A", 0, 100), "A1", "A2");
        double[] values = [0d, 50d, 100d];
        return string.Join(' ', values.Select(value => CfIconSelection.Select(icons, statistics, value).IconId));
    }

    /// <summary>A rule of the newer part over <c>A1:A2</c>, with a priority of its own.</summary>
    private static CfRuleExtension Rule(IconSetSpec icons) => new(
        Id: null,
        CfRuleType.IconSet,
        [new CellRange(new CellRef(1, 1), new CellRef(2, 1))],
        DataBar: null,
        UnreadContent: CfUnreadX14Content.None)
    {
        Priority = 1,
        IconSet = icons,
    };

    /// <summary>What a sheet with this one rule over 0 and 100 reports, and the icon its first cell has.</summary>
    private static CompatibilityReport Reported(CfRuleExtension rule, string? icon)
    {
        var report = new ReportBuilder(CfWarnings.Messages);
        var evaluator = CfEvaluator.Create(
            CfSheet.OfColumn("A", 0, 100) with { ConditionalFormattingExtensions = [rule] },
            CfRun.Of(CfFixtureNames.IconSetsNewer).Styles,
            report,
            CfRun.Context,
            CfRun.Limits);

        (evaluator.Evaluate(new CellRef(1, 1)).Icon?.IconId).ShouldBe(icon);
        return CfRun.Seal(report);
    }

    private static IconSetSpec Stars { get; } = new(
        "3Stars",
        [
            new Cfvo(CfvoType.Percent, 0d, Gte: true, Formula: null),
            new Cfvo(CfvoType.Percent, 33d, Gte: true, Formula: null),
            new Cfvo(CfvoType.Percent, 67d, Gte: true, Formula: null),
        ],
        ShowValue: true,
        Reverse: false)
    {
        Newer = true,
    };
}
