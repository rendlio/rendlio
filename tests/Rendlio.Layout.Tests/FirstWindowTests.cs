using System.Globalization;
using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §3.2: down to which row Excel fits the rows of a sheet before it calculates. Each answer is that of Excel 16.0.20625,
/// read off its pages on 2027-01-01: a calculated text of two lines stands in a row of one line above the limit, and in one of
/// two lines below it.
/// </summary>
/// <remarks>
/// The rows stand one after the other, each a letter, with the times it is repeated: <c>.</c> states no height, <c>d</c> states
/// the sheet's own, <c>e</c> 14.5 pt, <c>D</c> 15, <c>B</c> 29.25 and <c>C</c> 73.5; <c>f</c> is fixed at 10.5 pt, <c>s</c> at
/// 15, <c>F</c> at 29.25, <c>H</c> at 73.5, <c>T</c> at 1,000 and <c>l</c> at just a line; <c>x</c> is hidden and <c>-</c> is not in the file. A
/// <c>'</c> stands behind a row that holds a typed text of five lines. The rows behind the last one are not in the file either.
/// A row with a typed text is as high above the limit as below it, so that among such rows Excel's pages do not tell which
/// one is the last.
/// </remarks>
public sealed class FirstWindowTests
{
    private const int LinePx = 34;
    private const int FiveLinesPx = 170;

    [Theory]
    [InlineData(".*60", 39)]
    [InlineData(".' .*69", 39)]
    [InlineData("d'*5 d*65", 39)]
    [InlineData(". -*29 .*50", 39)]
    [InlineData(".*4 x*16 .*70", 55)]
    [InlineData("H*4 .*56", 23)]
    public void A_window_shows_so_many_rows_of_one_line(string rows, int last)
    {
        Last(rows, SheetWindow.Unspecified).ShouldBe(last);
    }

    [Theory]
    [InlineData(1, 40, true, 95)]
    [InlineData(1, 70, true, 55)]
    [InlineData(1, 125, true, 31)]
    [InlineData(1, 400, true, 9)]
    [InlineData(1, 500, true, 7)]
    [InlineData(31, 100, true, 69)]
    [InlineData(31, 50, true, 108)]
    [InlineData(1, 100, false, 40)]
    public void A_zoom_a_first_row_and_switched_off_headings_move_it(int top, int zoom, bool headings, int last)
    {
        Last(".*120", new SheetWindow(top, zoom, headings, null)).ShouldBe(last);
    }

    /// <summary>A height that the file states counts first, and then what it becomes: lower rows make room for more of them.</summary>
    [Theory]
    [InlineData("B*70", 39)]
    [InlineData("B' B*69", 35)]
    [InlineData("B B'*2 B*67", 31)]
    [InlineData("B'*5 B*65", 20)]
    [InlineData("B'*19 B*51", 20)]
    [InlineData("C*8 C' C C' C C' C C' C C' C C' C C' C C' C C' C*45", 19)]
    [InlineData("e*70", 40)]
    public void Rows_that_state_a_height_are_fitted_where_the_file_leaves_room(string rows, int last)
    {
        Last(rows, SheetWindow.Unspecified).ShouldBe(last);
    }

    /// <summary>The first row that states none ends the first look: from there on each row counts as high as it has become.</summary>
    [Theory]
    [InlineData("B' .*69", 1, 35)]
    [InlineData("e*2 e' e e' e*5 e'*2 e*5 s e e' e*4 e' e*6 .*6 e' e e'*2", 7, 31)]
    [InlineData("e' e e' e*3 e'*2 e e' e*2 e'*3 e*2 e' e e'*2 e*8 e'*2 .*2 .' .", 7, 31)]
    [InlineData("e*4 -*3 d*4 e*6 d*10 e*5 e'*2 e*2 B d*3", 1, 34)]
    [InlineData("e . .' .*9 .' .*6 f .*4 .' .*4 e*8 e' e*9", 7, 37)]
    [InlineData(".*10 B'*18 B*70", 11, 30)]
    [InlineData("B*10 B'*18 B*60 .*10", 11, 30)]
    [InlineData("B*10 .'*18 .*70", 11, 18)]
    [InlineData(".*10 .'*18 .*60 F*10", 11, 18)]
    [InlineData(".*10 .'*18 .*70", 11, 49)]
    public void A_row_that_states_none_ends_the_first_look(string rows, int top, int last)
    {
        Last(rows, SheetWindow.Unspecified with { TopRow1 = top }).ShouldBe(last);
    }

    [Theory]
    [InlineData(".*100", 1, 1, 2, 41)]
    [InlineData(".*150", 1, 3, 50, 89)]
    [InlineData(".*120", 11, 2, 40, 79)]
    [InlineData("s .*99", 1, 1, 2, 39)]
    [InlineData("s*3 .*147", 1, 3, 4, 39)]
    [InlineData(". l .*68", 1, 1, 2, 39)]
    [InlineData("B .*28 B'*18 B*70", 1, 1, 30, 49)]
    [InlineData(". B*28 B'*18 B*70", 1, 1, 30, 49)]
    [InlineData(".*29 .'*18 .*70", 1, 1, 30, 69)]
    [InlineData(". F*28 .'*18 .*70", 1, 1, 30, 37)]
    [InlineData(".*4 x*16 .*70", 1, 1, 2, 55)]
    [InlineData("B*100", 1, 1, 2, 39)]
    [InlineData("B' B*69", 1, 1, 2, 35)]
    [InlineData("B' .*69", 1, 1, 2, 35)]
    [InlineData("x D*8 x*12 D*16 x*8 D*22", 1, 4, 5, 63)]
    public void Frozen_rows_take_their_room_only_where_the_rows_differ(string rows, int top, int frozen, int lower, int last)
    {
        Last(rows, new SheetWindow(top, 100, true, new LowerPane(lower, frozen, 0.0))).ShouldBe(last);
    }

    /// <summary>
    /// A row that states no height counts as high as an empty one under the formats of the columns, 43 pixels where one of them is
    /// in 14 pt, 37 in 12 and 25 where all are in 8. What has to be seen of the last row stays a line of the workbook's own font.
    /// </summary>
    [Theory]
    [InlineData(43, 100, true, 31)]
    [InlineData(37, 100, true, 36)]
    [InlineData(25, 100, true, 53)]
    [InlineData(43, 80, true, 39)]
    [InlineData(43, 130, true, 24)]
    [InlineData(43, 100, false, 32)]
    public void Rows_that_state_no_height_are_as_high_as_the_columns_make_an_empty_one(int emptyPx, int zoom, bool headings, int last)
    {
        Last(".*120", new SheetWindow(1, zoom, headings, null), emptyPx: emptyPx).ShouldBe(last);
        Last("d*120", new SheetWindow(1, zoom, headings, null), emptyPx: emptyPx).ShouldBe(last, "the sheet's own height, which is not fixed");
    }

    /// <summary>The pane under frozen rows has five pixels less than a window without them: nothing of a 37th row of 37 pixels is seen.</summary>
    [Theory]
    [InlineData(37, 1, 2, 37)]
    [InlineData(43, 3, 4, 34)]
    [InlineData(43, 5, 20, 50)]
    public void The_pane_under_frozen_rows_has_five_pixels_less(int emptyPx, int frozen, int lower, int last)
    {
        Last(".*120", new SheetWindow(1, 100, true, new LowerPane(lower, frozen, 0.0)), emptyPx: emptyPx).ShouldBe(last);
    }

    [Fact]
    public void A_pane_that_is_not_frozen_takes_its_height_from_the_one_below()
    {
        Last(".*120", new SheetWindow(1, 100, true, new LowerPane(30, 0, 150.0))).ShouldBe(58);
    }

    /// <summary>A row that states none then is as high as the sheet says, and the first look goes on beyond it.</summary>
    [Fact]
    public void A_height_that_the_sheet_fixes_for_all_rows_ends_nothing()
    {
        const string Rows = "D*4 . .' .*2 .' .*2 .'*3 . s*3 s' s*2 s' s s' s . D' D D'*2 .*2 .' .*2 .' .*2 .' . .' .*4";
        Last(Rows, SheetWindow.Unspecified with { ZoomPercent = 80 }, SheetFormat.Unspecified with { DefaultRowHeightPt = 20.25, CustomHeight = true })
            .ShouldBe(40);
    }

    /// <summary>
    /// Rows that the file does not list are hidden where the sheet says so. One that is listed without a height is then as high as
    /// the sheet says, whatever the columns hold, and does not end the first look.
    /// </summary>
    [Theory]
    [InlineData(". -*9 .*60", 15.0, LinePx, 0, 48)]
    [InlineData(". -*9 .*60", 15.0, LinePx, 1, 49)]
    [InlineData(". . B' . . B' . . B' . . B' . . B' . . B' . . B' . . B' . . B' . . B' . . B' . . B' .*50", 15.0, LinePx, 0, 29)]
    [InlineData(".*120", 12.0, LinePx, 0, 47)]
    [InlineData(".*120", 12.0, 43, 0, 47)]
    [InlineData(".*120", 15.0, 43, 0, 38)]
    [InlineData(".*120", 20.25, 43, 0, 31)]
    [InlineData(". .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' .*50", 15.0, LinePx, 0, 38)]
    [InlineData(". .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' . .' .*50", 20.25, LinePx, 0, 28)]
    public void Rows_that_are_hidden_unless_they_are_listed_take_no_room(string rows, double defaultPt, int emptyPx, int frozen, int last)
    {
        SheetWindow window = SheetWindow.Unspecified with { Lower = frozen == 0 ? null : new LowerPane(frozen + 1, frozen, 0.0) };
        Last(rows, window, SheetFormat.Unspecified with { DefaultRowHeightPt = defaultPt, ZeroHeight = true }, emptyPx).ShouldBe(last);
    }

    /// <summary>A row is no higher than the 409.5 pt Excel makes of one, whatever the file says: 955 pixels, and eleven rows below it.</summary>
    [Fact]
    public void A_row_beyond_the_highest_there_is_leaves_room_for_others()
    {
        Last("T .*60", SheetWindow.Unspecified).ShouldBe(12);
    }

    /// <summary>A hidden row takes no room, but behind rows that have filled the window it is in it no more.</summary>
    [Fact]
    public void Hidden_rows_behind_a_gap_that_fills_the_window_are_not_in_it()
    {
        Last(". -*60 x*5 .*10", SheetWindow.Unspecified).ShouldBe(39);
    }

    /// <summary>A row that has a height has a pixel of the window at any zoom, so that a window ends, and the work on its rows with it.</summary>
    [Fact]
    public void A_window_has_no_more_rows_than_pixels()
    {
        Last(".*3", SheetWindow.Unspecified with { ZoomPercent = 10 }, SheetFormat.Unspecified with { DefaultRowHeightPt = 1.0, CustomHeight = true }).ShouldBe(1337);
    }

    [Theory]
    [InlineData(CellRef.MaxRow, 100, 0, 0.0)]
    [InlineData(CellRef.MaxRow, 10, CellRef.MaxRow, 0.0)]
    [InlineData(1, 400, CellRef.MaxRow, 0.0)]
    [InlineData(1, 0, 1, 0.0)]
    [InlineData(1, 10_000, 1, 0.0)]
    [InlineData(1, 10, 0, 100_000.0)]
    public void No_window_goes_beyond_the_sheet(int top, int zoom, int frozen, double splitPt)
    {
        var window = new SheetWindow(top, zoom, false, new LowerPane(top, frozen, splitPt));
        foreach (string rows in (string[])[".*3", "x*9", "F*9", "B'*9"])
        {
            Last(rows, window).ShouldBeInRange(0, CellRef.MaxRow);
        }

        Last("x", window, SheetFormat.Unspecified with { ZeroHeight = true }).ShouldBeInRange(0, CellRef.MaxRow);
    }

    private static int Last(string rows, SheetWindow window, SheetFormat? format = null, int emptyPx = LinePx)
    {
        SheetFormat own = format ?? SheetFormat.Unspecified with { DefaultRowHeightPt = rows.Contains('D', StringComparison.Ordinal) ? 14.4 : 15.0 };
        List<Row> listed = [];
        HashSet<int> high = [];
        int index = 0;
        foreach (string part in rows.Split(' '))
        {
            string[] sides = part.Split('*');
            for (int times = sides.Length == 1 ? 1 : int.Parse(sides[1], CultureInfo.InvariantCulture); times > 0; times--)
            {
                index++;
                if (sides[0][0] != '-')
                {
                    listed.Add(Kind(index, sides[0][0], own));
                }

                if (sides[0].EndsWith('\''))
                {
                    high.Add(index);
                }
            }
        }

        return new FirstWindow(
            Of(listed, format: own) with { Window = window },
            LinePx,
            emptyPx,
            row => row.CustomHeight ? null : high.Contains(row.Index1) ? FiveLinesPx : Math.Max(LinePx, emptyPx)).LastRow;
    }

    private static Row Kind(int index, char kind, SheetFormat own) => kind switch
    {
        '.' => PlainRow(index),
        'd' => PlainRow(index) with { HeightPt = own.DefaultRowHeightPt },
        'D' => PlainRow(index) with { HeightPt = 15.0 },
        'e' => PlainRow(index) with { HeightPt = 14.5 },
        'B' => PlainRow(index) with { HeightPt = 29.25 },
        'C' => PlainRow(index) with { HeightPt = 73.5 },
        'f' => PlainRow(index) with { HeightPt = 10.5, CustomHeight = true },
        's' => PlainRow(index) with { HeightPt = 15.0, CustomHeight = true },
        'l' => PlainRow(index) with { HeightPt = LinePx * 72.0 / 168.0, CustomHeight = true },
        'F' => PlainRow(index) with { HeightPt = 29.25, CustomHeight = true },
        'H' => PlainRow(index) with { HeightPt = 73.5, CustomHeight = true },
        'T' => PlainRow(index) with { HeightPt = 1000.0, CustomHeight = true },
        'x' => PlainRow(index) with { Hidden = true },
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "no such row"),
    };
}
