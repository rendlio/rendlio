using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>The next shown column, to either side, and that a run of hidden ones is gone over once.</summary>
public sealed class ShownColumnsTests
{
    private const int Behind = CellRef.MaxColumn + 1;

    [Fact]
    public void The_next_shown_column_is_the_one_a_search_finds_whatever_was_asked_before()
    {
        // Columns 1, 5, 6 and 12 of the first twenty are shown, and none behind them.
        int[] shown = [1, 5, 6, 12];
        int[] asked = [.. Enumerable.Range(1, 20), .. Enumerable.Range(1, 20).Reverse(), 8, 3, 8, CellRef.MaxColumn, 13];
        var columns = new ShownColumns(column => shown.Contains(column) ? 1.0 : 0.0);

        foreach (int column in asked)
        {
            columns.From(column, step: 1).ShouldBe(shown.Where(at => at >= column).DefaultIfEmpty(Behind).Min(), $"from {column} on");
            columns.From(column, step: -1).ShouldBe(shown.Where(at => at <= column).DefaultIfEmpty(0).Max(), $"back from {column}");
        }

        // From the edges of the sheet there is nowhere to go.
        columns.From(Behind, step: 1).ShouldBe(Behind);
        columns.From(0, step: -1).ShouldBe(0);
        new ShownColumns(static _ => 0.0).From(CellRef.MaxColumn, step: -1).ShouldBe(0);
    }

    [Theory]
    [InlineData(2, 1, CellRef.MaxColumn)]
    [InlineData(CellRef.MaxColumn - 1, -1, 1)]
    public void A_run_of_hidden_columns_is_gone_over_once_for_all_the_texts_beside_it(int first, int step, int next)
    {
        long asked = 0;
        var columns = new ShownColumns(column =>
        {
            asked++;
            return column is 1 or CellRef.MaxColumn ? 1.0 : 0.0;
        });

        for (int text = 0; text < 1_000; text++)
        {
            columns.From(first, step).ShouldBe(next);
        }

        asked.ShouldBeLessThanOrEqualTo(CellRef.MaxColumn);
    }

    [Theory]
    [InlineData(true, "B", "C", "XFC", "XFD")]
    [InlineData(false, "A", "C", "A", "XFD")]
    public void Two_hundred_texts_beside_all_columns_but_two_hidden_cost_what_they_cost_beside_none(
        bool area, string nearFirst, string nearLast, string farFirst, string farLast)
    {
        // A text in every row of column A that runs on over two columns: into the print area that begins beside it,
        // or, without one, as far as the range is measured.
        (int nearTexts, long near) = Lay(area ? (nearFirst, nearLast) : null, nearLast, []);
        (int farTexts, long far) = Lay(area ? (farFirst, farLast) : null, farLast, [HiddenColumns(2, CellRef.MaxColumn - 2)]);

        farTexts.ShouldBe(nearTexts);
        nearTexts.ShouldBeGreaterThanOrEqualTo(200);

        // One look at a column takes 32 bytes, and 200 times all of them a hundred million.
        (far - near).ShouldBeLessThan(20_000_000L);
    }

    /// <summary>The texts on the pages of a sheet with a long text in each of 200 rows of column A, and what they took.</summary>
    private static (int Texts, long Bytes) Lay((string First, string Last)? area, string lastColumn, IReadOnlyList<ColumnSpan> columns)
    {
        const int rows = 200;
        const string text = "a text that runs on over the two columns beside it";
        Sheet sheet = Of(
            [
                PlainRow(1, TestSheets.Text("A1", text)),
                .. Enumerable.Range(2, rows - 2).Select(static row => PlainRow(row, TestSheets.Text($"A{row}", text))),
                PlainRow(rows, TestSheets.Text($"A{rows}", text), TestSheets.Text($"{lastColumn}{rows}", "x")),
            ],
            columns: columns,
            name: "First");
        IReadOnlyList<DefinedName> names = area is not var (first, last)
            ? []
            :
            [
                new DefinedName(
                    DefinedName.PrintArea,
                    LocalSheetId: 0,
                    "First!$A$1",
                    [new NameArea("First", NameAreaKind.Rectangle, Range($"{first}1", $"{last}{rows}"))]),
            ];
        var workbook = new WorkbookModel(DateSystem.Date1900, [sheet], names, DocProps: null, WorkbookDetections.None);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var stage = TextStage.Create(report);
        var inputs = new LayoutInputs(
            Styles([Xf()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            stage.Fonts,
            stage.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));

        long before = GC.GetAllocatedBytesForCurrentThread();
        DocumentIr document = new LayoutEngine(inputs).Layout(workbook, LayoutEngineRun.Options, report).Ir;
        long spent = GC.GetAllocatedBytesForCurrentThread() - before;
        return (document.Pages.Sum(static page => page.Ops.OfType<IrTextOp>().Count()), spent);
    }
}
