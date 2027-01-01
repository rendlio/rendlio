using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-01 §6.12 on a pivot table built by hand, in the place that no sheet of <see cref="PivotStyleFixtureTests"/> has:
/// which column of a list in the classic form is its last one.
/// </summary>
public sealed class StyledPivotTests
{
    private static readonly Rgba Red = Rgba.FromRgb(0xFF, 0, 0);
    private static readonly Rgba Green = Rgba.FromRgb(0, 0xFF, 0);

    /// <summary>
    /// The classic form keeps columns free for the values to be dropped on. The first of them is the last column of the style,
    /// from the last row of the head down, and the others are not; without grand totals none is.
    /// </summary>
    [Fact]
    public void Of_the_empty_columns_of_a_list_the_first_is_the_last_column()
    {
        Painted(List(grandTotals: true)).ShouldBe(["D3", "D4", "D5", "D6"]);
        Painted(List(grandTotals: false)).ShouldBeEmpty();
    }

    /// <summary>With one column beside its labels a pivot table has its values there, whatever stands on its columns.</summary>
    [Fact]
    public void The_only_column_of_values_is_the_last_one_too()
    {
        SheetPivotTable narrow = List(grandTotals: true) with { Range = TestSheets.Range("B2", "D6"), HasValues = true };

        Painted(narrow).ShouldBe(["D3", "D4", "D5", "D6"]);
        Painted(narrow with { Style = narrow.Style! with { LastColumn = false } }).ShouldBeEmpty();
    }

    /// <summary>B2:F6: two rows of head, two columns of labels, three items without a value and three free columns.</summary>
    private static SheetPivotTable List(bool grandTotals)
    {
        var field = new PivotAxisField(IsValues: false, Outline: false, Compact: false, BreaksPages: false);
        var item = new PivotLine(PivotLineKind.Item, Level: 0, Labels: 2);
        return new SheetPivotTable(
            "P",
            TestSheets.Range("B2", "F6"),
            FirstHeaderRow: 1,
            FirstDataRow: 2,
            FirstDataColumn: 2,
            new PivotTableStyleInfo("S", RowHeaders: true, ColumnHeaders: true, RowStripes: false, ColumnStripes: false, LastColumn: true))
        {
            Rows = new PivotAxis([field, field], [item, item, item]),
            Columns = new PivotAxis([], [new PivotLine(PivotLineKind.Item, Level: 0, Labels: 0)]),
            GrandTotals = grandTotals,
        };
    }

    /// <summary>The cells that the last column of the style paints red over the green of the whole table.</summary>
    private static string[] Painted(SheetPivotTable pivot)
    {
        StyleTable plain = StyleTable.Synthetic;
        var style = new TableStyle(
            "S",
            [new TableStyleElement(TableStylePart.WholeTable, Filled(Green)), new TableStyleElement(TableStylePart.LastColumn, Filled(Red))]);
        var styles = new StyleTable(
            plain.CellFormats,
            plain.NamedFormats,
            plain.NamedStyles,
            plain.NumberFormats,
            plain.Fonts,
            plain.Fills,
            plain.Borders,
            plain.DifferentialFormats,
            tableStyleCount: 1,
            plain.Palette)
        {
            TableStyles = plain.TableStyles.Add(style.Name, style),
        };
        var tables = SheetTables.Of(TestSheets.Of(rows: []) with { PivotTables = [pivot] }, styles);
        CellRange range = pivot.Range;
        (string Cell, Rgba Color)[] cells =
        [
            .. from column in Enumerable.Range(range.From.Col1, range.To.Col1 - range.From.Col1 + 1)
               from row in Enumerable.Range(range.From.Row1, range.To.Row1 - range.From.Row1 + 1)
               let cell = new CellRef(row, column)
               select (cell.ToA1(), tables.At(cell).ShouldNotBeNull().Fill.ShouldBeOfType<Fill.Pattern>().Foreground),
        ];
        cells.ShouldAllBe(static cell => cell.Color == Red || cell.Color == Green);
        return [.. cells.Where(static cell => cell.Color == Red).Select(static cell => cell.Cell)];
    }

    private static DxfRecord Filled(Rgba color) => DxfRecord.None with
    {
        Fill = DxfFill.None with { Pattern = PatternType.Solid, Background = color },
    };
}
