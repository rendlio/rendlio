using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// A top, bottom or average rule that a pivot table has worked out for each of its groups and not over all of its cells
/// (FS-04 §5.5 and §5.6). What Excel paints on a page is asked by the sheets <c>Groups</c> and <c>GroupsEmpty</c> of
/// <c>STY/pivot-style-built-in</c>; here stand the tables that no sheet of it has.
/// </summary>
public sealed class CfPivotGroupsTests
{
    private static readonly PivotAxisField Field = new(IsValues: false, Outline: false, Compact: false, BreaksPages: false);
    private static readonly PivotAxisField Values = Field with { IsValues = true };

    /// <summary>One row or one column of a single field.</summary>
    private static readonly PivotAxis Single = new([Field], [Item(0), Item(0), Item(0)]);

    /// <summary>Two towns in the first land and one in the second, with two kinds in each.</summary>
    private static readonly PivotAxis Deep = new(
        [Field, Field, Field],
        [Item(0, 3), Item(2), Item(1, 2), Item(2), Item(0, 3), Item(2)]);

    /// <summary>The columns of two years with a total behind each.</summary>
    private static readonly PivotAxis Years = new([Field, Field], [Item(0, 2), Item(1), Total(0), Item(0, 2), Item(1), Total(0)]);

    [Fact]
    public void A_group_ends_where_the_item_of_the_field_before_ends()
    {
        Sheet sheet = Table(Deep, Single, [1, 9, 1], [2, 8, 1], [3, 1, 1], [4, 2, 1], [5, 3, 7], [6, 4, 6]);

        // The kinds of each town, and not of each land.
        Matched(sheet, Top("B2:C7"), ByRows(1)).ShouldBe("C2 B3 B5 C5 B7 C7");
        Matched(sheet, Top("B2:C7") with { Bottom = true }, ByRows(1)).ShouldBe("B2 C3 B4 C4 B6 C6");
        Matched(sheet, Top("B2:C7"), ByColumns(1)).ShouldBe("C2 C3 B4 B5 B6 B7");
        Matched(sheet, Top("B2:C7")).ShouldBe("C2");
    }

    /// <summary>In the compact form each field has rows of its own, and a rule is one for those of a single field.</summary>
    [Fact]
    public void The_items_of_an_outer_field_are_one_group_under_the_field_before_them()
    {
        var compact = new PivotAxis(
            [Field, Field, Field],
            [Item(0), Item(1), Item(2), Item(1), Item(2), Item(0), Item(1), Item(2)]);
        Sheet sheet = Table(compact, Single, [90], [11], [7], [12], [8], [80], [13], [9]);

        Matched(sheet, Top("B3 B5 B8"), ByRows(1)).ShouldBe("B5 B8");
        Matched(sheet, Top("B4 B6 B9"), ByRows(1)).ShouldBe("B4 B6 B9");
        Matched(sheet, Top("B2 B7"), ByRows(1)).ShouldBe("B2");

        // The cells of every field in one rule: those of two fields are two groups, also where as many items have begun.
        Matched(sheet, Top("B2:B9"), ByRows(1)).ShouldBe("B2 B4 B5 B6 B8 B9");
    }

    [Fact]
    public void The_place_of_several_values_is_no_field_of_the_groups()
    {
        // Two towns in a land, each with the row of one value and of the other; the rule is one for the second.
        var rows = new PivotAxis(
            [Field, Field, Values],
            [Item(0, 3), Item(2), Item(1, 2), Item(2), Item(0, 3), Item(2), Item(1, 2), Item(2)]);
        Sheet sheet = Table(rows, Single, [1], [10], [2], [30], [3], [20], [4], [40]);

        Matched(sheet, Top("B3 B5 B7 B9"), ByRows(1)).ShouldBe("B5 B9");
    }

    [Fact]
    public void A_group_of_columns_is_a_part_of_one_row()
    {
        Sheet sheet = Table(Single, Years, [1, 2, 3, 8, 7, 15], [4, 3, 7, 5, 6, 11]);

        Matched(sheet, Top("B2:C3 E2:F3"), ByColumns(1)).ShouldBe("C2 E2 B3 F3");
        Matched(sheet, Average("B2:C3 E2:F3"), ByColumns(1)).ShouldBe("C2 E2 B3 F3");
        Matched(sheet, Top("B2:C3 E2:F3"), ByRows(1)).ShouldBe("E2 F2 B3 C3");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("none")]
    public void A_group_with_an_empty_cell_or_a_text_in_it_has_no_average(string? text)
    {
        Sheet sheet = With(Table(Deep, Single, [1, 1], [9, 9], [1, null], [9, 9], [1, 1], [9, 9]), "C4", text);
        CfRule average = Average("B2:C7");

        Matched(sheet, average, ByRows(1)).ShouldBe("B3 C3 B5 B7 C7");
        Matched(sheet, average with { AboveAverage = false }, ByRows(1)).ShouldBe("B2 C2 B4 B6 C6");

        // So many deviations off it there is one, and a top and a bottom: of the numbers that are there.
        Matched(sheet, average with { StdDev = 1 }, ByRows(1)).ShouldBe("B3 C3 B5 C5 B7 C7");
        Matched(sheet, Top("B2:C7"), ByRows(1)).ShouldBe("B3 C3 B5 C5 B7 C7");

        // A cell that the rule does not stand for is not missed in it.
        Matched(sheet, Average("B2:C3 B4:B5 C5 B6:C7"), ByRows(1)).ShouldBe("B3 C3 B5 B7 C7");
        Matched(sheet, Average("C5:C7 B2:B7 C2:C3"), ByRows(1)).ShouldBe("B3 C3 B5 B7 C7");
    }

    /// <summary>A rule may leave out a cell in the middle of a group, and another column of the same row is in it.</summary>
    [Fact]
    public void A_cell_between_the_ranges_of_a_rule_is_none_of_its_group()
    {
        var rows = new PivotAxis([Field, Field], [Item(0, 2), Item(1), Item(1), Item(0, 2), Item(1), Item(1)]);
        Sheet sheet = Table(rows, Single, [1, null], [2, 1], [3, 9], [1, 50], [2, 1], [3, 9]);

        // C2 is empty and C5 is the largest number of its group; neither is the rule's, and B2 and B5 beside them are.
        Matched(sheet, Average("B2:B7 C3:C4 C6:C7"), ByRows(1)).ShouldBe("B4 C4 B7 C7");
        Matched(sheet, Top("B2:B7 C3:C4 C6:C7"), ByRows(1)).ShouldBe("B4 C4 B7 C7");

        // Of the whole column they are: no average in the one group, another one in the other.
        Matched(sheet, Average("B2:C7"), ByRows(1)).ShouldBe("B4 C5 B7");
    }

    /// <summary>An error ends a rule with deviations in its own group (FS-04 §5.6); a top goes on over the numbers.</summary>
    [Fact]
    public void An_error_stops_a_rule_with_deviations_in_its_own_group_alone()
    {
        var rows = new PivotAxis([Field, Field], [Item(0, 2), Item(1), Item(1), Item(0, 2), Item(1), Item(1)]);
        Sheet sheet = With(
            Table(rows, Single, [1], [1], [9], [1], [1], [9]),
            "B2",
            new CellValue.Error(CellError.NA));
        CfRule deviations = Average("B2:B7") with { StdDev = 1 };

        Matched(sheet, deviations, ByRows(1)).ShouldBe("B7");
        Matched(sheet, deviations with { AboveAverage = false, StdDev = 0 }, ByRows(1)).ShouldBe("B5 B6");
        Matched(sheet, Average("B2:B7"), ByRows(1)).ShouldBe("B7");
        Matched(sheet, Top("B2:B7"), ByRows(1)).ShouldBe("B4 B7");

        // Over all of its cells the one error is in the way of every one.
        Matched(sheet, deviations).ShouldBeEmpty();
        Matched(Table(rows, Single, [1], [1], [9], [1], [1], [9]), deviations).ShouldBe("B4 B7");
    }

    [Fact]
    public void Each_group_has_its_own_number_of_cells_for_a_rule_in_per_cent()
    {
        var rows = new PivotAxis([Field, Field], [Item(0, 2), Item(1), Item(1), Item(1), Item(0, 2), Item(1)]);
        Sheet sheet = Table(rows, Single, [1], [2], [3], [4], [5], [6]);

        Matched(sheet, Top("B2:B7") with { Rank = 50, Percent = true }, ByRows(1)).ShouldBe("B4 B5 B7");
    }

    [Fact]
    public void The_priority_says_which_rule_it_is_and_only_a_rule_of_a_pivot_table_has_groups()
    {
        Sheet sheet = Table(Deep, Single, [1], [2], [3], [4], [5], [6]);

        Matched(sheet, Top("B2:B7"), ByRows(2)).ShouldBe("B7");
        Matched(sheet, Top("B2:B7") with { Priority = 2 }, ByRows(2)).ShouldBe("B3 B5 B7");
        Matched(sheet, Top("B2:B7"), pivot: false, groups: ByRows(1)).ShouldBe("B7");

        // Two rules of one table, each with the groups that are stated for it.
        Sheet both = Table(Deep, Single, [1, 9], [8, 2], [3, 7], [6, 4], [5, 5], [1, 1]) with
        {
            ConditionalFormatting =
            [
                new CfBlock(Ranges("B2:C7"), [Top("B2:C7")], Pivot: true),
                new CfBlock(Ranges("B2:C7"), [Top("B2:C7") with { Priority = 2, Bottom = true }], Pivot: true),
            ],
        };
        both = both with { PivotTables = [both.PivotTables[0] with { GroupedRules = [ByColumns(2), ByRows(1)] }] };
        CfEvaluator evaluator = Over(both, out _);

        Priorities(evaluator, "B2").ShouldBe([2]);
        Priorities(evaluator, "C2").ShouldBe([1]);
        Priorities(evaluator, "B3").ShouldBe([1]);
        Priorities(evaluator, "B7").ShouldBe([2]);
    }

    [Fact]
    public void Two_tables_of_a_sheet_have_their_own_groups()
    {
        Sheet sheet = Table(Deep, Single, [1], [2], [3], [4], [5], [6]);
        SheetPivotTable table = sheet.PivotTables[0];
        var flat = new PivotAxis([Field], [.. Enumerable.Repeat(Item(0), 6)]);
        SheetPivotTable over = table with { Rows = flat, GroupedRules = [ByRows(3)] };
        CfRule rule = Top("B2:B7") with { Priority = 3 };

        Matched(sheet with { PivotTables = [table, over] }, rule).ShouldBe("B7");
        Matched(sheet with { PivotTables = [over, table with { GroupedRules = [ByRows(3)] }] }, rule).ShouldBe("B7");
        Matched(sheet with { PivotTables = [table with { GroupedRules = [ByRows(3)] }, over] }, rule).ShouldBe("B3 B5 B7");
    }

    /// <summary>The ranges of a rule in a file that nobody has made with Excel: past the table, over it twice, over nothing.</summary>
    [Fact]
    public void Cells_beyond_the_table_are_a_group_of_each_column_or_row()
    {
        Sheet sheet = Table(new PivotAxis([Field], [Item(0), Item(0)]), new PivotAxis([Field], [Item(0)]), [1, 7], [2, 8], [3, 9], [4, 6]);

        Matched(sheet, Top("B2:C5"), ByRows(1)).ShouldBe("B3 C3 C4 B5");
        Matched(sheet, Average("B2:B3 B2:B3 B2"), ByRows(1)).ShouldBe("B3");
        Matched(sheet, Average("X900:Y1048576"), ByRows(1)).ShouldBeEmpty();
        Matched(Table(PivotAxis.None, PivotAxis.None, [1, 7], [2, 8]), Top("B2:C3"), ByRows(1)).ShouldBe("B3 C3");
    }

    [Theory]
    [InlineData(CfRuleType.Top10, null, false, true)]
    [InlineData(CfRuleType.Top10, null, true, false)]
    [InlineData(CfRuleType.AboveAverage, null, true, false)]
    [InlineData(CfRuleType.AboveAverage, 1, true, false)]
    [InlineData(CfRuleType.AboveAverage, null, false, true)]
    [InlineData(CfRuleType.DataBar, null, true, true)]
    public void Groups_across_a_table_without_a_field_on_the_rows_are_reported(CfRuleType type, int? deviations, bool byColumns, bool like)
    {
        Sheet sheet = Table(PivotAxis.None, Years, [1, 2, 3, 4, 5, 6]);
        CfRule rule = Top("B2:C2 E2:F2") with { Type = type, StdDev = deviations };

        IsReported(sheet, rule, new PivotGroupedRule(1, byColumns)).ShouldBe(!like);
    }

    [Theory]
    [InlineData(CfRuleType.Top10, null, true)]
    [InlineData(CfRuleType.AboveAverage, null, false)]
    [InlineData(CfRuleType.AboveAverage, 1, true)]
    public void An_average_along_the_values_alone_is_reported(CfRuleType type, int? deviations, bool like)
    {
        var alone = new PivotAxis([Values], [Item(0), Item(0)]);
        CfRule rule = Top("B2:C3") with { Type = type, StdDev = deviations };

        IsReported(Table(Single, alone, [1, 2], [3, 4]), rule, ByColumns(1)).ShouldBe(!like);
        IsReported(Table(alone, Single, [1, 2], [3, 4]), rule, ByRows(1)).ShouldBe(!like);
        IsReported(Table(Single, alone, [1, 2], [3, 4]), rule, ByRows(1)).ShouldBeFalse();
    }

    [Fact]
    public void What_the_groups_cost_is_charged_to_the_sheet()
    {
        // A hundred thousand cells, each of them a group, with the least that a sheet may look up.
        double?[][] values = [.. Enumerable.Range(0, 1000).Select(static _ => Enumerable.Repeat<double?>(1, 2).ToArray())];
        var rows = new PivotAxis([Field, Field], [.. Enumerable.Repeat(Item(0, 2), values.Length)]);
        Sheet sheet = WithRule(Table(rows, Single, values), Top("B2:C1001"), pivot: true, [ByRows(1)]);
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Over(sheet, report, CfRun.Limits with { MaxCfEvaluations = 800 });

        evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldBeEmpty();
        CfRun.Seal(report).Warnings.ShouldHaveSingleItem().Code.ShouldBe("W2512");

        // Enough for the cells and not for the groups was the case above: each of them once, and the rule has them all.
        evaluator = Over(sheet, new ReportBuilder(CfWarnings.Messages), CfRun.Limits with { MaxCfEvaluations = 2100 });
        evaluator.Evaluate(A1.Parse("B2")).Matched.ShouldHaveSingleItem();
    }

    private static PivotGroupedRule ByRows(int priority) => new(priority, ByColumns: false);

    private static PivotGroupedRule ByColumns(int priority) => new(priority, ByColumns: true);

    private static PivotLine Item(int level, int labels = 1) => new(PivotLineKind.Item, level, labels);

    private static PivotLine Total(int level) => new(PivotLineKind.Subtotal, level, 1);

    private static CfRule Top(string ranges) => Rule(CfRuleType.Top10, ranges) with { Rank = 1 };

    private static CfRule Average(string ranges) => Rule(CfRuleType.AboveAverage, ranges) with { AboveAverage = true };

    private static CfRule Rule(CfRuleType type, string ranges) =>
        CfTestRules.Rule(type, "A1", "A1") with { Ranges = Ranges(ranges), DataBar = null };

    private static CellRange[] Ranges(string ranges) =>
        [.. ranges.Split(' ').Select(static range => range.Split(':')).Select(static ends => CfSheet.Range(ends[0], ends[^1]))];

    /// <summary>A pivot table in A1 with one row of headings, one column of labels and these values, <c>null</c> for an empty cell.</summary>
    private static Sheet Table(PivotAxis rows, PivotAxis columns, params double?[][] values)
    {
        int width = values.Max(static row => row.Length);
        Sheet sheet = CfSheet.OfNumbers(
            [.. values.SelectMany((row, r) => row.Select((value, c) => (new CellRef(r + 2, c + 2).ToA1(), value)))
                .Where(static cell => cell.value is not null).Select(static cell => (cell.Item1, cell.value!.Value))]);
        return sheet with
        {
            PivotTables =
            [
                new SheetPivotTable("Sales", new CellRange(new CellRef(1, 1), new CellRef(values.Length + 1, width + 1)), 1, 1, 1, null)
                {
                    Rows = rows,
                    Columns = columns,
                    HasValues = true,
                },
            ],
        };
    }

    private static Sheet With(Sheet sheet, string at, string? text) =>
        text is null ? sheet : With(sheet, at, new CellValue.Text(RichText.Plain(text)));

    /// <summary>A sheet with one cell more, or another in the place of one.</summary>
    private static Sheet With(Sheet sheet, string at, CellValue value)
    {
        CellRef place = A1.Parse(at);
        var cell = new Cell(place, value, null, null);
        return sheet with
        {
            Rows = [.. sheet.Rows.Select(row => row.Index1 == place.Row1
                ? row with { Cells = [.. row.Cells.Where(one => one.Ref != place).Append(cell).OrderBy(static one => one.Ref.Col1)] }
                : row)],
        };
    }

    private static Sheet WithRule(Sheet sheet, CfRule rule, bool pivot, PivotGroupedRule[] groups) => sheet with
    {
        ConditionalFormatting = [new CfBlock(rule.Ranges, [rule], pivot)],
        PivotTables = groups.Length == 0 ? sheet.PivotTables : [sheet.PivotTables[0] with { GroupedRules = groups }],
    };

    private static string Matched(Sheet sheet, CfRule rule, params PivotGroupedRule[] groups) => Matched(sheet, rule, pivot: true, groups);

    /// <summary>The cells that a rule paints, row by row.</summary>
    private static string Matched(Sheet sheet, CfRule rule, bool pivot, params PivotGroupedRule[] groups)
    {
        Sheet stated = WithRule(sheet, rule, pivot, groups);
        CfEvaluator evaluator = Over(stated, out _);
        return string.Join(' ', stated.Rows.SelectMany(static row => row.Cells)
            .Where(cell => evaluator.Evaluate(cell.Ref).Matched.Count > 0)
            .Select(static cell => cell.Ref.ToA1()));
    }

    private static bool IsReported(Sheet sheet, CfRule rule, PivotGroupedRule groups)
    {
        _ = Over(WithRule(sheet, rule, pivot: true, [groups]), out ReportBuilder report);
        FeatureEntry entry = CfRun.Seal(report).Features.Where(static one => one.Id == Features.F_CF_Pivot).ShouldHaveSingleItem();
        entry.Detail.ShouldBe(entry.Status is FeatureStatus.Approximated ? CfPivotGroups.UnlikeDetail : null);
        return entry.Status is FeatureStatus.Approximated;
    }

    private static int[] Priorities(CfEvaluator evaluator, string at) =>
        [.. evaluator.Evaluate(A1.Parse(at)).Matched.Select(static rule => rule.Priority)];

    private static CfEvaluator Over(Sheet sheet, out ReportBuilder report)
    {
        report = new ReportBuilder(CfWarnings.Messages);
        return Over(sheet, report, CfRun.Limits);
    }

    private static CfEvaluator Over(Sheet sheet, ReportBuilder report, ResourceLimits limits) =>
        CfEvaluator.Create(sheet, CfTestRules.Styles(), report, CfRun.Context, limits);
}
