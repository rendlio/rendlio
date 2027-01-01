using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.2 over more pages than one: where a text that is repeated or centred across columns goes on behind the page its
/// cell stands on.
/// </summary>
/// <remarks>
/// Every case was printed by Excel (16.0.20625). Three columns stand on a page here, and the run is stated in row 2. The places
/// themselves are held by the sheet <c>Pages</c> of <see cref="TurnedTextFixtureTests"/>.
/// </remarks>
public sealed class RepeatedTextPageWalkTests
{
    private const string Repeated = "ab ";

    private const int Plain = 0;
    private const int Fill = 1;
    private const int Centred = 2;

    /// <summary>How wide a column is on the page.</summary>
    private static readonly double ColumnPt = WidthOfAColumn();

    /// <summary>Which column of the second page the copies begin in, by what else stands in its rows.</summary>
    /// <param name="what">What stands there, beside the run over A to I.</param>
    /// <param name="place">The place of the column on the page, the first one 0; none where no copy is drawn.</param>
    [Theory]
    [InlineData("nothing", null)]
    [InlineData("a value in E", 1)]
    [InlineData("values in E and F", 1)]
    [InlineData("an empty text in E", 1)]
    [InlineData("a format in D, a value in F", 2)]
    [InlineData("a hidden row between, with a value in D", 0)]
    [InlineData("a hidden row at the foot, with a value in D", 2)]
    [InlineData("a hidden row at the head, with a value in D", 2)]
    [InlineData("a value in the hidden column D", 0)]
    [InlineData("a merged range from C on", 0)]
    [InlineData("a value in D on the page below", 2)]
    public void Copies_go_on_from_the_first_column_of_the_page_that_has_a_value(string what, int? place)
    {
        Sheet sheet = what switch
        {
            "nothing" => With(),
            "a value in E" => With(PlainRow(4, Mark("E4"))),
            "values in E and F" => With(PlainRow(4, Mark("F4")), PlainRow(5, Mark("E5"))),
            "an empty text in E" => With(PlainRow(4, TestSheets.Text("E4", string.Empty), Mark("F4"))),
            "a format in D, a value in F" => With(PlainRow(4, Blank("D4", Centred), Mark("F4"))),
            "a hidden row between, with a value in D" => With(HiddenRow(4, Mark("D4")), PlainRow(5, Mark("F5"))),
            "a hidden row at the foot, with a value in D" => With(PlainRow(4, Mark("F4")), HiddenRow(5, Mark("D5"))),
            "a hidden row at the head, with a value in D" => With(HiddenRow(1, Mark("D1")), PlainRow(4, Mark("F4"))),
            "a value in the hidden column D" => With(PlainRow(4, Mark("D4"), Mark("F4"))) with { Columns = [ColumnsOfWidth(1, 3, 10.0), HiddenColumns(4, 4), ColumnsOfWidth(5, 9, 10.0)] },
            "a merged range from C on" => With(PlainRow(4, Mark("C4"), Mark("F4"))) with { Merges = [Range("C4", "D5")] },
            "a value in D on the page below" => With(PlainRow(4, Mark("F4")), PlainRow(6, Mark("D6"))) with { Print = Broken(gridlines: false, 5) },
            _ => throw new ArgumentOutOfRangeException(nameof(what), what, "No such case."),
        };
        IReadOnlyList<IrPage> pages = Pages(sheet);
        IrTextOp[] own = Copies(pages[0]);
        int second = what.EndsWith("below", StringComparison.Ordinal) ? 2 : 1;

        IrTextOp[] later = Copies(pages[second]);

        double widthPt = own[1].XPt - own[0].XPt;
        own.Length.ShouldBe((int)Math.Ceiling(3 * ColumnPt / widthPt));
        if (place is not int column)
        {
            later.ShouldBeEmpty();
            return;
        }

        // The first copy begins before the column and ends in it, and all of them are in step with those of the page before.
        double first = later[0].XPt - own[0].XPt;
        first.ShouldBeLessThan(column * ColumnPt);
        (first + widthPt).ShouldBeGreaterThanOrEqualTo((column * ColumnPt) - 1.0);
        double steps = (first + (3 * ColumnPt)) / widthPt;
        steps.ShouldBe(Math.Round(steps), 1e-6);
        double edge = own[0].XPt + ((what.EndsWith("hidden column D", StringComparison.Ordinal) ? 2 : 3) * ColumnPt);
        later[^1].XPt.ShouldBeInRange(edge - (2 * widthPt), edge);
        Copies(pages[second + 1]).ShouldBeEmpty("no value stands on the third page");
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void Repeated_title_rows_have_a_first_value_of_their_own(int titleMark, int bodyMark)
    {
        // Row 2 is a title and holds a run, and so does row 4, which begins a page.
        Sheet sheet = Of(
            [
                PlainRow(1, Mark(new CellRef(1, 4 + titleMark).ToA1())),
                PlainRow(2, Run(2, 9, Repeated, Fill)),
                PlainRow(4, Run(4, 9, Repeated, Fill)),
                PlainRow(5, Mark(new CellRef(5, 4 + bodyMark).ToA1())),
            ],
            columns: [ColumnsOfWidth(1, 9, 10.0)]) with
        {
            Print = Broken(gridlines: false, 3),
        };

        IrTextOp[][] rows = [.. Copies(Pages(sheet, titles: true)[3]).GroupBy(static copy => copy.YBaselinePt).OrderBy(static row => row.Key).Select(static row => row.ToArray())];

        rows.Length.ShouldBe(2);
        Math.Round((rows[1][0].XPt - rows[0][0].XPt) / ColumnPt).ShouldBe(bodyMark - titleMark);
    }

    /// <summary>A text over B to E, whose middle is the edge of the page.</summary>
    /// <param name="mark">Where the only value of the second page stands.</param>
    /// <param name="goesOn">Whether the other half is printed there.</param>
    [Theory]
    [InlineData("D", true)]
    [InlineData("E", true)]
    [InlineData("F", false)]
    [InlineData(null, false)]
    public void A_centred_text_goes_on_while_its_run_reaches_the_first_value(string? mark, bool goesOn)
    {
        const string Heading = "A heading over four columns";
        Sheet sheet = With(Run(2, 5, Heading, Centred, first: 2), mark is null ? [PlainRow(4, Mark("I4"))] : [PlainRow(4, Mark(mark + "4"))]);
        IReadOnlyList<IrPage> pages = Pages(sheet);

        IrTextOp own = pages[0].Ops.OfType<IrTextOp>().Single(static text => text.Unicode == Heading);
        IrTextOp[] later = [.. pages[1].Ops.OfType<IrTextOp>().Where(static text => text.Unicode == Heading)];

        later.Length.ShouldBe(goesOn ? 1 : 0);
        later.ShouldAllBe(text => Math.Abs(own.XPt - text.XPt - (3 * ColumnPt)) < 1e-6);
    }

    /// <summary>A value in a hidden column stands where the next shown one begins, and a run that ends in it does not reach that.</summary>
    /// <param name="last">The last column of the run; the fourth is hidden and holds the value.</param>
    /// <param name="goesOn">Whether the rest of the text is printed on the second page.</param>
    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void A_centred_text_whose_run_ends_in_the_hidden_column_of_the_value_does_not_go_on(int last, bool goesOn)
    {
        const string Heading = "A heading over four columns";
        Sheet sheet = With(Run(2, last, Heading, Centred, first: 2), [PlainRow(4, Mark("D4"))]) with
        {
            Columns = [ColumnsOfWidth(1, 3, 10.0), HiddenColumns(4, 4), ColumnsOfWidth(5, 9, 10.0)],
        };

        Pages(sheet)[1].Ops.OfType<IrTextOp>().Any(static text => text.Unicode == Heading).ShouldBe(goesOn);
    }

    [Fact]
    public void A_centred_text_that_ends_on_its_own_page_is_not_drawn_on_the_next()
    {
        Sheet sheet = With(Run(2, 5, "x", Centred, first: 1), [PlainRow(4, Mark("D4"))]);

        Pages(sheet)[1].Ops.OfType<IrTextOp>().Select(static text => text.Unicode).ShouldBe(["m"]);
    }

    /// <summary>One copy is drawn whatever the run has room for, and that one may reach a value behind the run (measured).</summary>
    /// <param name="text">What is repeated over A to D.</param>
    /// <param name="mark">The only value of the second page.</param>
    /// <param name="goesOn">Whether the rest of it is printed there.</param>
    [Theory]
    [InlineData("A text that is longer than the four columns it has, and by more than one", "E", true)]
    [InlineData("A text that is longer than the four columns it has, and by more than one", "F", true)]
    [InlineData("A text that is longer than the four columns it has", "F", false)]
    [InlineData("ab", "E", false)]
    [InlineData("ab", "D", true)]
    public void A_copy_that_is_longer_than_its_run_goes_on_where_it_reaches_the_first_value(string text, string mark, bool goesOn)
    {
        Sheet sheet = With(Run(2, 4, text, Fill), [PlainRow(4, Mark(mark + "4"))]);

        IReadOnlyList<IrPage> pages = Pages(sheet);

        pages[1].Ops.OfType<IrTextOp>().Any(op => op.Unicode == text).ShouldBe(goesOn);
    }

    /// <summary>On a page that shows copies the gridlines go from the first of them on, and on one that shows none they all stay.</summary>
    /// <param name="mark">The only value of the second page.</param>
    /// <param name="left">How many of the four vertical lines are left in the row of the run.</param>
    [Theory]
    [InlineData("E4", 2)]
    [InlineData("F4", 3)]
    [InlineData("G4", 4)]
    public void The_lines_under_the_copies_of_a_later_page_go(string mark, int left)
    {
        Sheet sheet = With(PlainRow(4, Mark(mark))) with { Print = Broken(gridlines: true) };

        IrPage page = Pages(sheet)[1];

        double[] level = [.. page.Ops.OfType<IrLineOp>().Where(static line => line.Y1 == line.Y2).Select(static line => line.Y1).Distinct().Order()];
        double middle = (level[1] + level[2]) / 2.0;
        page.Ops.OfType<IrLineOp>()
            .Where(line => line.X1 == line.X2 && Math.Min(line.Y1, line.Y2) < middle && Math.Max(line.Y1, line.Y2) > middle)
            .Select(static line => line.X1)
            .Distinct()
            .Count()
            .ShouldBe(left);
    }

    private static double WidthOfAColumn()
    {
        double[] marks = [.. Pages(With(PlainRow(4, Mark("A4"), Mark("B4"))))[0].Ops.OfType<IrTextOp>().Where(static text => text.Unicode == "m").Select(static text => text.XPt)];
        return marks[1] - marks[0];
    }

    private static Sheet With(params Row[] more) => With(Run(2, 9, Repeated, Fill), more);

    private static Sheet With(Cell[] run, Row[] more) =>
        Of([.. more.Where(static row => row.Index1 < 2), PlainRow(2, run), .. more.Where(static row => row.Index1 > 2)], columns: [ColumnsOfWidth(1, 9, 10.0)]) with
        {
            Print = Broken(gridlines: false),
        };

    private static Cell[] Run(int row, int last, string text, int style, int first = 1) =>
    [
        TestSheets.Text(new CellRef(row, first).ToA1(), text, style),
        .. Enumerable.Range(first + 1, last - first).Select(column => Blank(new CellRef(row, column).ToA1(), style)),
    ];

    private static Cell Mark(string a1) => TestSheets.Text(a1, "m", Plain);

    private static IrTextOp[] Copies(IrPage page) => [.. page.Ops.OfType<IrTextOp>().Where(static text => text.Unicode == Repeated)];

    private static PrintSettings Broken(bool gridlines, params int[] rows) => new(
        FitToPage: null,
        PageSetupRun.EmptyPageSetup,
        new PrintOptions(null, null, Gridlines: gridlines, Headings: null),
        PageMargins: null,
        HeaderFooter: null,
        RowBreaks: [.. rows.Select(static row => new PageBreak(row, 0, CellRef.MaxColumn - 1, Manual: true))],
        ColumnBreaks: [new PageBreak(3, 0, CellRef.MaxRow - 1, Manual: true), new PageBreak(6, 0, CellRef.MaxRow - 1, Manual: true)]);

    private static IReadOnlyList<IrPage> Pages(Sheet sheet, bool titles = false)
    {
        CellFormat Aligned(HorizontalAlignment horizontal) => Xf() with { Alignment = CellAlignment.Default with { Horizontal = horizontal } };
        StyleTable styles = Styles([Xf(), Aligned(HorizontalAlignment.Fill), Aligned(HorizontalAlignment.CenterContinuous)]);

        // Columns A to I are printed, whatever stands in them.
        string lastRow = sheet.Rows[^1].Index1.ToString(System.Globalization.CultureInfo.InvariantCulture);
        List<DefinedName> names =
        [
            new DefinedName(DefinedName.PrintArea, 0, $"Sheet1!$A$1:$I${lastRow}", [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "I" + lastRow))]),
        ];
        if (titles)
        {
            names.Add(new DefinedName(DefinedName.PrintTitles, 0, "Sheet1!$1:$2", [new NameArea("Sheet1", NameAreaKind.RowRange, Range("A1", "XFD2"))]));
        }

        using var text = TextStage.Create();
        var inputs = new LayoutInputs(
            styles,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));
        return new LayoutEngine(inputs).Layout(
            new WorkbookModel(DateSystem.Date1900, [sheet], names, DocProps: null, WorkbookDetections.None),
            LayoutEngineRun.Options,
            new ReportBuilder(LayoutEngineRun.Messages)).Ir.Pages;
    }
}
