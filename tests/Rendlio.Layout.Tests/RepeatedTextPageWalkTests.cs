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
    private const int Wrapped = 3;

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
    [InlineData("a value in the hidden column D", 1)]
    [InlineData("a value in the hidden column E", 1)]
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
            "a value in the hidden column E" => With(PlainRow(4, Mark("E4"))) with { Columns = [ColumnsOfWidth(1, 4, 10.0), HiddenColumns(5, 5), ColumnsOfWidth(6, 9, 10.0)] },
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
        double edge = own[0].XPt + ((what.Contains("hidden column", StringComparison.Ordinal) ? 2 : 3) * ColumnPt);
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

    /// <summary>
    /// The accounting underline of a heading goes from the first column of its run to the last, and each page has its part of
    /// it, also the one that has nothing of the text (16 runs in Excel, all within a pixel).
    /// </summary>
    [Fact]
    public void An_accounting_underline_goes_on_over_the_edge_of_the_page_without_its_text()
    {
        IrRect whole = Lines(first: 1, "C4")[0].ShouldNotBeNull();
        IrRect?[] parts = Lines(first: 2, "D4");

        IrRect own = parts[0].ShouldNotBeNull();
        IrRect later = parts[1].ShouldNotBeNull();
        (own.X - whole.X).ShouldBe(ColumnPt, 1e-6);
        (own.W + later.W).ShouldBe(whole.W, 1e-6);
        later.W.ShouldBeInRange(ColumnPt - 3.0, ColumnPt);
        later.Y.ShouldBe(own.Y, 1e-6);

        // The line of each page, which is longer than any other on it; the page itself is a rectangle too.
        static IrRect?[] Lines(int first, string mark)
        {
            Sheet sheet = With(Run(2, first + 2, "ab", Centred, first), [PlainRow(4, Mark(mark))]);
            return [.. Pages(sheet, font: FontRecord.Default with { Underline = UnderlineKind.SingleAccounting }).Select(static page => page.Ops
                .OfType<IrFillRectOp>()
                .Select(static op => (IrRect?)op.Rect)
                .FirstOrDefault(static line => line?.W > ColumnPt - 3.0 && line?.H < 2.0))];
        }
    }

    /// <summary>
    /// The first value is looked for on the pages behind and outside the print area too: a page that holds none of its own shows
    /// the text all the same.
    /// </summary>
    /// <param name="what">What stands to the right of the second page, whose own columns are empty. The print area ends with I.</param>
    /// <param name="goesOn">Whether the other half of the text is printed on that page.</param>
    [Theory]
    [InlineData("a value in G", true)]
    [InlineData("a value in I", true)]
    [InlineData("a value in K, outside the print area", true)]
    [InlineData("a value in M, behind the run", false)]
    [InlineData("a merged range from H on", true)]
    [InlineData("an empty merged range from G on, a value in M", false)]
    [InlineData("a value under an empty merged range from G on", false)]
    [InlineData("a merged range from G on, on the page below", false)]
    [InlineData("a merged range from G on, on the page above", false)]
    [InlineData("an empty text in G", true)]
    [InlineData("a hidden row between, with a value in G", true)]
    [InlineData("a hidden row at the foot, with a value in G", false)]
    [InlineData("a value in G on the page below", false)]
    public void A_centred_text_goes_on_over_a_page_without_a_value(string what, bool goesOn)
    {
        const string Heading = "A heading over ten columns";
        int breakAfter = what.EndsWith("below", StringComparison.Ordinal) ? 5 : what.EndsWith("above", StringComparison.Ordinal) ? 1 : 0;
        Row end = PlainRow(5, Blank("A5", Plain));
        Row[] others = what switch
        {
            "a value in G" => [PlainRow(4, Mark("G4")), end],
            "a value in I" => [PlainRow(4, Mark("I4")), end],
            "a value in K, outside the print area" => [PlainRow(4, Mark("K4")), end],
            "a value in M, behind the run" => [PlainRow(4, Mark("M4")), end],
            "a merged range from H on" => [PlainRow(4, Mark("H4")), end],
            "an empty merged range from G on, a value in M" => [PlainRow(4, Blank("G4", Plain), Mark("M4")), end],
            "a value under an empty merged range from G on" => [PlainRow(4, Blank("G4", Plain), Mark("H4")), end],
            "a merged range from G on, on the page below" => [end, PlainRow(6, Mark("G6"))],
            "a merged range from G on, on the page above" => [PlainRow(1, Mark("G1")), end],
            "an empty text in G" => [PlainRow(4, TestSheets.Text("G4", string.Empty)), end],
            "a hidden row between, with a value in G" => [HiddenRow(4, Mark("G4")), end],
            "a hidden row at the foot, with a value in G" => [PlainRow(4, Blank("A4", Plain)), HiddenRow(5, Mark("G5"))],
            "a value in G on the page below" => [PlainRow(4, Blank("A4", Plain)), PlainRow(6, Mark("G6"))],
            _ => throw new ArgumentOutOfRangeException(nameof(what), what, "No such case."),
        };
        Sheet sheet = With(Run(2, 11, Heading, Centred), others) with
        {
            Columns = [ColumnsOfWidth(1, 13, 10.0)],
            Merges = what switch
            {
                "a merged range from H on" => [Range("H4", "I5")],
                "an empty merged range from G on, a value in M" or "a value under an empty merged range from G on" => [Range("G4", "I5")],
                "a merged range from G on, on the page below" => [Range("G6", "H6")],
                "a merged range from G on, on the page above" => [Range("G1", "H1")],
                _ => [],
            },
            Print = breakAfter is 0 ? Broken(gridlines: false) : Broken(gridlines: false, breakAfter),
        };

        IReadOnlyList<IrPage> pages = Pages(sheet);
        int second = breakAfter switch { 0 => 1, 1 => 3, _ => 2 };

        pages[second].Ops.OfType<IrTextOp>().Select(static text => text.Unicode).ShouldBe(goesOn ? [Heading] : []);
    }

    /// <summary>
    /// Nothing of the copies of a later page is shown to the left of the column before the value, and on the page before that only
    /// what falls into that column. The very first copy is an exception: it goes on like any other text.
    /// </summary>
    /// <param name="words">How many words are repeated over A to I: five are longer than two columns, twelve longer than five.</param>
    /// <param name="mark">The only value behind the first page.</param>
    /// <param name="hidden">A column that is hidden, or 0.</param>
    /// <param name="place">Where the text is shown from on the second page, in columns from its edge; null where nothing is.</param>
    [Theory]
    [InlineData(5, "F4", 0, 1)]
    [InlineData(5, "F4", 5, 0)]
    [InlineData(5, "G4", 0, 2)]
    [InlineData(5, "H4", 0, null)]
    [InlineData(12, "F4", 0, 0)]
    public void A_long_copy_is_shown_from_the_column_before_the_value_on(int words, string mark, int hidden, int? place)
    {
        string text = string.Concat(Enumerable.Repeat("words ", words));
        Sheet sheet = With(Run(2, 9, text, Fill), [PlainRow(4, Mark(mark))]);
        if (hidden > 0)
        {
            sheet = sheet with { Columns = [ColumnsOfWidth(1, hidden - 1, 10.0), HiddenColumns(hidden, hidden), ColumnsOfWidth(hidden + 1, 9, 10.0)] };
        }

        IReadOnlyList<IrPage> pages = Pages(sheet);

        double edge = pages[0].Ops.OfType<IrTextOp>().First(op => op.Unicode == text).XPt;
        IrRect? shown = null;
        double? from = null;
        foreach (IrOp op in pages[1].Ops)
        {
            shown = op is IrClipRectOp clip ? clip.Rect : shown;
            from ??= op is IrTextOp drawn && drawn.Unicode == text ? (shown ?? throw new InvalidOperationException("The page has a clip.")).X : null;
        }

        from.HasValue.ShouldBe(place.HasValue);
        (from - edge).GetValueOrDefault().ShouldBe(place.GetValueOrDefault() * ColumnPt, 3.0);
    }

    /// <summary>
    /// A copy that ends within four pixels of the printer before the value has no room there, and is the first one shown.
    /// </summary>
    /// <param name="text">What is repeated, in Arial 10, from B on.</param>
    /// <param name="widerPx">How much wider the column before the value is than the others, in pixels of the display.</param>
    /// <param name="beforePt">How far the first copy begins before the value's text in Excel's print.</param>
    [Theory]
    [InlineData("=", 0, 3.24)]
    [InlineData("=", 3, 5.4)]
    [InlineData("=", 6, 8.04)]
    [InlineData("=", 7, 3.12)]
    [InlineData("ab", 0, 8.52)]
    [InlineData("ab", 6, 13.32)]
    [InlineData("ab", 7, 3.12)]
    public void The_first_copy_is_the_one_without_room_before_the_value(string text, int widerPx, double beforePt)
    {
        Sheet sheet = Of(
            [PlainRow(2, Run(2, 38, text, Fill, first: 2)), PlainRow(4, Mark("O4"))],
            columns: [ColumnsOfWidth(1, 13, 9.0), ColumnsOfWidth(14, 14, 9.0 + (widerPx / 7.0)), ColumnsOfWidth(15, 38, 9.0)]) with
        {
            Print = Broken(gridlines: false) with { ColumnBreaks = [new PageBreak(10, 0, CellRef.MaxRow - 1, Manual: true), new PageBreak(20, 0, CellRef.MaxRow - 1, Manual: true)] },
        };

        IrTextOp[] texts = [.. Pages(sheet, lastColumn: "AL", font: FontRecord.Default with { Name = "Arial", SizePt = 10.0 })[1].Ops.OfType<IrTextOp>()];

        (texts.Single(static op => op.Unicode == "m").XPt - texts.First(op => op.Unicode == text).XPt).ShouldBe(beforePt, 0.01);
    }

    /// <summary>No copy is begun that has no room, however little a long one lacks.</summary>
    [Fact]
    public void A_long_copy_that_lacks_a_pixel_is_not_begun()
    {
        // Sixteen pixels of the printer before the text, and four behind it.
        const double FreePt = 20 * PrintedGrid.PrinterPixelPt;
        string text = string.Concat(Enumerable.Repeat("words ", 6));
        (double widthPt, double[] starts) = Printed(80.0);
        double neededPt = (2 * (starts[1] - starts[0])) + FreePt;
        List<int> counts = [];

        for (int px = -12; px < 12; px++)
        {
            (double ownPt, double[] own) = Printed((80.0 * neededPt / widthPt) + (px / 7.0));
            own.Length.ShouldBe(ownPt > neededPt - LayoutConstants.Eps ? 2 : 1, $"{ownPt} of {neededPt}");
            counts.Add(own.Length);
        }

        counts.Distinct().Count().ShouldBe(2);

        (double WidthPt, double[] Starts) Printed(double widthChars)
        {
            Sheet sheet = Of([PlainRow(2, TestSheets.Text("A2", text, Fill), Mark("B2"))], columns: [ColumnsOfWidth(1, 1, widthChars), ColumnsOfWidth(2, 2, 3.0)]);
            IrTextOp[] texts = [.. Pages(sheet, lastColumn: "B")[0].Ops.OfType<IrTextOp>()];
            double[] starts = [.. texts.Where(op => op.Unicode == text).Select(static op => op.XPt)];
            return (texts.Single(static op => op.Unicode == "m").XPt - starts[0], starts);
        }
    }

    /// <summary>
    /// The rows of a page are read once for all the pages beside each other: a thousand of them cost what they draw, and not a
    /// thousand times the row.
    /// </summary>
    [Fact]
    public void The_first_value_is_looked_for_once_for_a_band_of_rows_and_once_for_the_sheet()
    {
        Walks(Fill).ShouldBeLessThanOrEqualTo(Walks(Plain) + 2);

        static int Walks(int style)
        {
            var asked = new CountedCells([.. Enumerable.Range(1, 300).Select(static column => Blank(new CellRef(4, column).ToA1(), Plain)), Mark("KP4")]);
            Sheet sheet = Of([PlainRow(2, Run(2, 302, Repeated, style)), PlainRow(4) with { Cells = asked }], columns: [ColumnsOfWidth(1, 302, 10.0)]) with
            {
                Print = Broken(gridlines: false),
            };
            Pages(sheet, lastColumn: "KP").Count.ShouldBeGreaterThan(30);
            return asked.Walks;
        }
    }

    /// <summary>
    /// A text of nothing but a line feed or a tab moves no copy on, so one is laid out and not as many as the run has room for.
    /// </summary>
    /// <param name="text">What is repeated.</param>
    [Theory]
    [InlineData("\n")]
    [InlineData("\t")]
    [InlineData("\n\t\n\t\t")]
    public void A_text_that_moves_no_copy_on_is_drawn_once(string text)
    {
        long wide = Spent(text, last: 9);
        long one = Spent(text, last: 1);

        wide.ShouldBeLessThan(one + 300_000, $"{wide} {one}");

        static long Spent(string text, int last)
        {
            Sheet sheet = Of([PlainRow(2, TestSheets.Text("A2", text, Fill))], columns: [ColumnsOfWidth(1, 9, 250.0)], merges: [Range("A2", new CellRef(2, last).ToA1())]);
            Pages(sheet);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Pages(sheet);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    /// <summary>A page begins with its first column that shows: a value in a hidden one before that does not count.</summary>
    /// <param name="last">The last column of the run; the fourth is hidden, and the first behind the edge of the page.</param>
    /// <param name="value">Where the only value stands.</param>
    /// <param name="goesOn">Whether the rest of the text is printed on the second page.</param>
    [Theory]
    [InlineData(4, "D4", false)]
    [InlineData(5, "D4", false)]
    [InlineData(4, "E4", true)]
    [InlineData(5, "E4", true)]
    public void A_centred_text_goes_on_where_it_reaches_a_value_in_a_column_that_shows(int last, string value, bool goesOn)
    {
        const string Heading = "A heading over four columns";
        Sheet sheet = With(Run(2, last, Heading, Centred, first: 2), [PlainRow(4, Mark(value))]) with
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

    /// <summary>
    /// Two pages that lie between a centred text and the value it has to reach show the same texts: how far a text runs is asked
    /// on the first of them alone, and the four pixels that count with it are the printer's, whatever the scale (measured).
    /// </summary>
    /// <param name="last">The last column of the run, which begins in C; the value stands in H, in the last of three pages.</param>
    /// <param name="style">Its style.</param>
    /// <param name="scale">The scale of the sheet.</param>
    [Theory]
    [InlineData(3, Centred, 100)]
    [InlineData(3, Centred, 60)]
    [InlineData(7, Wrapped, 100)]
    [InlineData(7, Wrapped, 60)]
    public void A_centred_text_is_seen_on_every_page_before_the_value_it_reaches(int last, int style, int scale)
    {
        // Forty texts that all end within two points of the value, in steps of a fraction of a pixel.
        PrintSettings print = Broken(gridlines: false) with { PageSetup = PageSetupRun.EmptyPageSetup with { Scale = scale } };
        double digitPt = LetterPt('1');
        double narrowPt = LetterPt('i');
        double toPt = (((5 * 2) - (last - 2)) * ColumnPt) - 2.0;
        Row[] rows =
        [
            .. Enumerable.Range(1, 40).Select(row => PlainRow(
                row,
                Run(row, last, new string('1', (int)Math.Round((toPt - (row * narrowPt)) / digitPt)) + new string('i', row), style, first: 3))),
        ];

        IReadOnlyList<IrPage> pages = Beside(Mark("H41"));

        pages.Count.ShouldBe(3);
        string[] second = Seen(pages[1]);
        second.Length.ShouldBeInRange(10, 30, "some end before the value and some do not");
        Seen(pages[2]).ShouldBe(second);

        // A value on the first of them lets all of the texts go on there, and the other shows what it did.
        IReadOnlyList<IrPage> other = Beside(Mark("E41"), Mark("H41"));
        Seen(other[1]).Length.ShouldBe(40);
        Seen(other[2]).ShouldBe(second);

        IReadOnlyList<IrPage> Beside(params Cell[] marks) => Pages(
            Of(
                [.. rows.Append(PlainRow(41, marks)).Select(static row => row with { HeightPt = 15.0, CustomHeight = true })],
                columns: [ColumnsOfWidth(1, 9, 10.0)]) with
            {
                Print = print,
            });

        double LetterPt(char letter) =>
            Pages(With([PlainRow(4, TestSheets.Text("A4", new string(letter, 20)))]) with { Print = print })[0].Ops.OfType<IrTextOp>()
                .Single(text => text.Unicode[0] == letter).Glyphs.Average(static glyph => glyph.AdvPt) / (scale / 100.0);

        // Of one that is divided the second line is too short for the page with the value.
        static string[] Seen(IrPage page) => [.. page.Ops.OfType<IrTextOp>().Select(static text => text.Unicode).Where(static text => text.Length > 20)];
    }

    /// <summary>A hidden column is no part of the columns a text is centred across, on a later page as on its own (measured 2027-01-02).</summary>
    /// <param name="hidden">The hidden column: B on the first page, or E on the second.</param>
    /// <param name="what">What stands in it.</param>
    [Theory]
    [InlineData(2, "a value")]
    [InlineData(2, "no cell")]
    [InlineData(5, "a value")]
    [InlineData(5, "no cell")]
    public void A_centred_text_goes_on_in_its_place_over_a_hidden_column_whatever_that_holds(int hidden, string what)
    {
        double[] places = PlacesWith(what);

        places.Length.ShouldBe(2, "one piece on each page");
        places.ShouldBe(PlacesWith("the alignment"));
        (places[0] - places[1]).ShouldBe((hidden == 2 ? 2 : 3) * ColumnPt, 0.01, "the same place on the sheet");

        double[] PlacesWith(string cell)
        {
            Cell[] run = Run(2, 7, "A heading over all of the columns from the first to the last", Centred);
            Cell[] own = cell switch
            {
                "a value" => [.. run.Where(each => each.Ref.Col1 < hidden), Mark(new CellRef(2, hidden).ToA1()), .. run.Where(each => each.Ref.Col1 > hidden)],
                "no cell" => [.. run.Where(each => each.Ref.Col1 != hidden)],
                _ => run,
            };
            Sheet sheet = With(own, [PlainRow(4, Mark("D4"))]) with
            {
                Columns = [ColumnsOfWidth(1, hidden - 1, 10.0), HiddenColumns(hidden, hidden), ColumnsOfWidth(hidden + 1, 9, 10.0)],
            };
            return [.. Pages(sheet).SelectMany(static page => page.Ops.OfType<IrTextOp>()).Where(static text => text.Unicode.Length > 1).Select(static text => text.XPt)];
        }
    }

    /// <summary>
    /// None of the lines of a heading that wraps is seen behind its columns, although one that fills them ends a fraction of a
    /// point after them. So where these columns end with the page, the next one holds nothing of it, not even behind a clip,
    /// where only a search would find it.
    /// </summary>
    /// <param name="last">The last column of the run; the second page begins with D, the fourth.</param>
    /// <param name="style">Its style.</param>
    /// <param name="goesOn">Whether the next page holds something of it.</param>
    [Theory]
    [InlineData(3, Wrapped, false)]
    [InlineData(4, Wrapped, true)]
    [InlineData(3, Centred, true)]
    public void A_heading_that_wraps_leaves_nothing_on_a_page_behind_its_columns(int last, int style, bool goesOn)
    {
        // Forty texts without a blank, whose first lines end in steps of a fraction of a pixel.
        Row[] rows =
        [
            .. Enumerable.Range(1, 40).Select(row => PlainRow(
                row, Run(row, last, new string('i', row) + new string('1', 200), style)) with { HeightPt = 15.0, CustomHeight = true }),
            PlainRow(41, Mark("D41")),
        ];
        Sheet sheet = Of(rows, columns: [ColumnsOfWidth(1, 9, 10.0)]) with
        {
            Print = Broken(gridlines: false) with { PageSetup = PageSetupRun.EmptyPageSetup with { Scale = 40 } },
        };

        IrTextOp[] next = [.. Pages(sheet)[1].Ops.OfType<IrTextOp>()];

        next.Count(static text => text.Unicode == "m").ShouldBe(1);
        next.Any(static text => text.Unicode != "m").ShouldBe(goesOn);
    }

    /// <summary>One copy is drawn whatever the run has room for, and that one may reach a value behind the run (measured).</summary>
    /// <param name="text">What is repeated over A to D.</param>
    /// <param name="mark">The only value of the second page.</param>
    /// <param name="goesOn">Whether the rest of it is printed there.</param>
    /// <param name="inItsRow">Whether the value stands in the row of the text and stops it.</param>
    [Theory]
    [InlineData("A text that is longer than the four columns it has, and by more than one", "E", true)]
    [InlineData("A text that is longer than the four columns it has, and by more than one", "E", false, true)]
    [InlineData("A text that is longer than the four columns it has, and by more than one", "F", true)]
    [InlineData("A text that is longer than the four columns it has", "F", false)]
    [InlineData("ab", "E", false)]
    [InlineData("ab", "D", true)]
    public void A_copy_that_is_longer_than_its_run_goes_on_where_it_reaches_the_first_value(string text, string mark, bool goesOn, bool inItsRow = false)
    {
        Sheet sheet = inItsRow
            ? With([.. Run(2, 4, text, Fill), Mark(mark + "2")], [])
            : With(Run(2, 4, text, Fill), [PlainRow(4, Mark(mark + "4"))]);

        IReadOnlyList<IrPage> pages = Pages(sheet);

        pages[1].Ops.OfType<IrTextOp>().Any(op => op.Unicode == text).ShouldBe(goesOn);
    }

    /// <summary>On a page that shows copies the gridlines go from the first of them on, and on one that shows none they all stay.</summary>
    /// <param name="mark">The only value of the second page.</param>
    /// <param name="left">How many of the four vertical lines are left in the row of the run.</param>
    /// <param name="text">What is repeated.</param>
    [Theory]
    [InlineData("E4", 2)]
    [InlineData("F4", 3)]
    [InlineData("G4", 4)]
    [InlineData("F4", 3, "a text that is longer than two columns ")]
    [InlineData("G4", 4, "a text that is longer than two columns ")]
    public void The_lines_under_the_copies_of_a_later_page_go(string mark, int left, string text = Repeated)
    {
        Sheet sheet = With(Run(2, 9, text, Fill), [PlainRow(4, Mark(mark))]) with { Print = Broken(gridlines: true) };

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

    private static IReadOnlyList<IrPage> Pages(Sheet sheet, bool titles = false, string lastColumn = "I", FontRecord? font = null)
    {
        CellFormat Aligned(HorizontalAlignment horizontal) => Xf() with { Alignment = CellAlignment.Default with { Horizontal = horizontal } };
        CellFormat Wrapping() => Xf() with { Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.CenterContinuous, Vertical = VerticalAlignment.Top, WrapText = true } };
        StyleTable styles = Styles([Xf(), Aligned(HorizontalAlignment.Fill), Aligned(HorizontalAlignment.CenterContinuous), Wrapping()], fonts: [font ?? FontRecord.Default]);

        // All the columns are printed, whatever stands in them.
        string last = lastColumn + sheet.Rows[^1].Index1.ToString(System.Globalization.CultureInfo.InvariantCulture);
        List<DefinedName> names =
        [
            new DefinedName(DefinedName.PrintArea, 0, "Sheet1!$A$1:" + last, [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", last))]),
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

    /// <summary>The cells of a row, and how often all of them were walked over.</summary>
    private sealed class CountedCells(IReadOnlyList<Cell> cells) : IReadOnlyList<Cell>
    {
        internal int Walks { get; private set; }

        public int Count => cells.Count;

        public Cell this[int index] => cells[index];

        public IEnumerator<Cell> GetEnumerator()
        {
            Walks++;
            return cells.GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
