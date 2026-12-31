using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>FS-03 §5.3: <see cref="FitScale"/> held to the scales Excel prints the same sheets at.</summary>
/// <remarks>
/// <para>
/// <b>The scales are Excel's and not the largest that fit.</b> Every number in the tables below was read off a page
/// Excel printed (16.0.20625, 600 dpi, on Letter with margins of one inch): a column of that page is a whole number of
/// printer pixels, which one scale alone gives.
/// </para>
/// <para>
/// Grids are declared as extents and not as sheets, through <see cref="PaginationAxis.Of"/>, so a case is one line.
/// </para>
/// </remarks>
public sealed class FitScaleTests
{
    /// <summary>A4 portrait's printable width — the budget at 100 %, and the fixtures' own.</summary>
    private const double Printable = PaginationFixtures.PrintableWidthPt;

    [Fact]
    public void The_scale_stays_between_ten_and_a_hundred()
    {
        FitScale.MinScalePercent.ShouldBe(10);
        FitScale.MaxScalePercent.ShouldBe(100);
        // "Fit never enlarges": the ceiling is 100 and not §5.3 step 1's 400.
        FitScale.MaxScalePercent.ShouldBeLessThan(PageSetupResolver.MaxScalePercent);
    }

    /// <summary>
    /// The scales of sheets of 434 pixel columns that are fitted to so many pages side by side; the first number is how
    /// many columns the first of them has, and each further one has one more.
    /// </summary>
    public static TheoryData<int, int, int[]> ExcelByColumns { get; } = new()
    {
        {
            1, 9,
            [
                99, 89, 81, 74, 69, 63, 59, 56, 52, 49, 47, 44, 42, 40, 39, 37,
                35, 34, 33, 31, 30, 29, 28, 27, 27, 26, 25, 24, 24, 23, 22, 22,
            ]
        },
        {
            2, 17,
            [
                99, 95, 89, 86, 81, 78, 74, 72, 69, 67, 63, 62, 59, 58, 56, 54, 52, 51, 49, 49,
                47, 46, 44, 44, 42, 42, 40, 40, 39, 38, 37, 37, 35, 35, 34, 34, 33, 33, 31,
            ]
        },
        {
            3, 25,
            [
                99, 96, 93, 89, 87, 84, 81, 79, 77, 74, 73, 71, 69, 67, 66, 63, 63, 61, 59, 59,
                57, 56, 55, 54, 52, 52, 51, 49, 49, 48, 47, 46, 46, 44, 44, 43, 42, 42, 41,
            ]
        },
        {
            4, 33,
            [
                99, 97, 95, 92, 89, 88, 86, 84, 81, 80, 78, 76, 74, 73, 72, 70, 69, 68, 67, 65,
                63, 63, 62, 61, 59, 59, 58, 57, 56, 55, 54, 54, 52, 52, 51, 51, 49, 49, 49,
            ]
        },
        {
            5, 41,
            [
                99, 98, 96, 94, 92, 89, 88, 86, 85, 83, 81, 80, 79, 77, 76, 74, 74, 72, 71, 70,
                69, 68, 67, 66, 65, 63, 63, 62, 62, 61, 59, 59, 58, 58, 57, 56, 55, 55, 54,
            ]
        },
        {
            7, 57,
            [
                99, 98, 97, 95, 94, 93, 91, 89, 89, 87, 86, 85, 84, 83, 81, 81, 80, 79, 78, 77,
                76, 74, 74, 73, 72, 71, 71, 70, 69, 68, 68, 67, 66, 66, 65, 63, 63, 63, 62,
            ]
        },
    };

    /// <summary>The same for rows of 121 pixels and pages one below the other, each sheet with seven rows more.</summary>
    public static TheoryData<int, int, int[]> ExcelByRows { get; } = new()
    {
        { 1, 45, [98, 85, 75, 67, 60, 55, 50, 47, 44, 40, 38, 36, 34, 32, 30, 29, 28, 26, 26, 25, 24, 23, 22] },
        { 2, 89, [98, 92, 85, 81, 75, 71, 67, 64, 60, 58, 55, 53, 50, 49, 47, 45, 44, 42, 40, 40, 38, 37, 36] },
        { 3, 133, [98, 94, 90, 85, 82, 79, 75, 73, 70, 67, 65, 63, 60, 59, 58, 55, 54, 53, 50, 49, 49, 47, 46] },
        { 4, 177, [98, 96, 92, 88, 85, 83, 81, 78, 75, 73, 71, 69, 67, 66, 64, 62, 60, 59, 58, 57, 55, 54, 53] },
    };

    /// <summary>
    /// Columns that are not equally wide, in pixels, and Excel's scale for one to five pages. A column of 7,068 is wider
    /// than a page.
    /// </summary>
    public static TheoryData<int[], int[]> ExcelByWidths { get; } = new()
    {
        { [235, 282, 329, 376, 423, 470, 517, 564, 611, 658, 705, 752, 799, 846, 893, 940, 987, 1034, 1081, 1128], [28, 55, 77, 100, 100] },
        { [1175, 1128, 1081, 1034, 987, 940, 893, 846, 799, 752, 705, 658, 611, 564, 517, 470, 423, 376, 329, 282], [26, 53, 74, 100, 100] },
        { [.. Enumerable.Repeat(1175, 13)], [25, 47, 66, 82, 100] },
        { [2820, 2820, 2820, 2820, 2820], [27, 46, 60, 68, 100] },
        { [2820, 2820, 2820, 2820], [34, 63, 68, 100, 100] },
        { [.. Enumerable.Repeat(430, 26), 1410], [30, 58, 90, 100, 100] },
        { [434, 434, 7068], [49, 55, 100, 100] },
        { [434, 434, 7068, .. Enumerable.Repeat(434, 7)], [35, 49, 100, 100] },
        { [434, 434, 7068, .. Enumerable.Repeat(434, 17)], [25, 41, 52, 98] },
    };

    /// <summary>The first two columns, or five rows, repeated on every page: how many there are in all, and the scales for one to four pages.</summary>
    public static TheoryData<int, int, int[]> ExcelByTitles { get; } = new()
    {
        { 2, 19, [42, 74, 99, 100] }, { 2, 24, [34, 62, 84, 100] }, { 2, 27, [30, 56, 77, 95] },
        { 2, 30, [27, 51, 71, 88] }, { 2, 33, [25, 47, 66, 81] }, { 2, 36, [23, 44, 61, 76] },
        { 5, 140, [30, 59, 85, 100] }, { 5, 160, [26, 52, 75, 98] }, { 5, 180, [24, 46, 68, 88] }, { 5, 200, [21, 42, 61, 80] },
    };

    /// <summary>
    /// Sheets that print their row numbers and column letters: pages, the columns or rows of the first sheet, how many
    /// more each further one has, whether it is rows, and the scales.
    /// </summary>
    public static TheoryData<int, int, int, bool, int[]> ExcelWithHeadings { get; } = new()
    {
        { 1, 9, 2, false, [95, 78, 66, 58, 51, 46, 41] },
        { 2, 17, 2, false, [98, 88, 80, 74, 68, 63, 59] },
        { 3, 25, 2, false, [98, 92, 86, 81, 76, 72, 68] },
        { 1, 45, 9, true, [97, 81, 69, 60, 54, 49, 44] },
        { 2, 89, 9, true, [98, 88, 82, 75, 70, 65, 61] },
        { 3, 133, 9, true, [98, 92, 87, 82, 78, 73, 70] },
    };

    // Letter less the margins, and less what §6.3 leaves of it.
    private const double LetterWidthPt = 468.0 - LayoutConstants.PageReservePt;
    private const double LetterHeightPt = 648.0 - LayoutConstants.PageReservePt;

    [Theory]
    [MemberData(nameof(ExcelByColumns))]
    public void Sheets_of_columns_get_Excels_scale(int pages, int first, int[] scales)
    {
        ArgumentNullException.ThrowIfNull(scales);
        for (int at = 0; at < scales.Length; at++)
        {
            FitScale.Search(Px(Enumerable.Repeat(434, first + at)), LetterWidthPt, pages).ShouldBe(scales[at], $"{first + at} columns");
        }
    }

    [Theory]
    [MemberData(nameof(ExcelWithHeadings))]
    public void Headings_count_as_one_more_column_or_row(int pages, int first, int step, bool rows, int[] scales)
    {
        ArgumentNullException.ThrowIfNull(scales);
        PrintHeadings headings = PrintHeadingsTests.Of("Calibri", 11.0, lastRow: 200);
        PaginationAxis one = Px([434]);
        for (int at = 0; at < scales.Length; at++)
        {
            PaginationAxis axis = Px(Enumerable.Repeat(rows ? 121 : 434, first + (step * at)));
            FitScaleResult fit = rows
                ? FitScale.Resolve([one], LetterWidthPt, 0, [axis], LetterHeightPt, pages, headings)
                : FitScale.Resolve([axis], LetterWidthPt, pages, [one], LetterHeightPt, 0, headings);
            fit.ScalePercent.ShouldBe(scales[at], $"{first + (step * at)} of them");
        }
    }

    /// <summary>
    /// The headings take their room on every page all the same, so a sheet can print on one page more than it asks for:
    /// 21 columns on two pages print on three in Excel.
    /// </summary>
    [Fact]
    public void Headings_can_take_one_page_more_than_the_sheet_is_fitted_to()
    {
        PaginationAxis columns = Px(Enumerable.Repeat(434, 21));

        FitScale.Resolve([columns], LetterWidthPt, 2, [Px([121])], LetterHeightPt, 0, PrintHeadingsTests.Of("Calibri", 11.0, lastRow: 3))
            .ShouldBe(new FitScaleResult(80, 3, 1, true));
    }

    [Theory]
    [MemberData(nameof(ExcelByRows))]
    public void Sheets_of_rows_get_Excels_scale(int pages, int first, int[] scales)
    {
        ArgumentNullException.ThrowIfNull(scales);
        for (int at = 0; at < scales.Length; at++)
        {
            FitScale.Search(Px(Enumerable.Repeat(121, first + (7 * at))), LetterHeightPt, pages).ShouldBe(scales[at], $"{first + (7 * at)} rows");
        }
    }

    [Theory]
    [MemberData(nameof(ExcelByWidths))]
    public void Columns_that_are_not_equally_wide_get_Excels_scale(int[] widths, int[] scales)
    {
        ArgumentNullException.ThrowIfNull(scales);
        for (int pages = 1; pages <= scales.Length; pages++)
        {
            FitScale.Search(Px(widths), LetterWidthPt, pages).ShouldBe(scales[pages - 1], $"{pages} pages");
        }
    }

    [Theory]
    [MemberData(nameof(ExcelByTitles))]
    public void Repeated_titles_cost_room_on_every_page_the_first_one_too(int titles, int count, int[] scales)
    {
        ArgumentNullException.ThrowIfNull(scales);
        bool columns = titles == 2;
        int length = columns ? 434 : 121;
        PaginationAxis axis = Px(Enumerable.Repeat(length, count), new PageBand(1, titles));
        for (int pages = 1; pages <= scales.Length; pages++)
        {
            FitScale.Search(axis, columns ? LetterWidthPt : LetterHeightPt, pages, titles: Titles(titles, (length, titles)))
                .ShouldBe(scales[pages - 1], $"{pages} pages");
        }
    }

    /// <summary>
    /// Titles that take most of the page or more, that end where the area ends, or that lie outside it: the columns or
    /// rows of the area, the last title and what each of them measures, the page, the pages asked for, and Excel's scale.
    /// </summary>
    public static TheoryData<int[], int, int[], int, int, int> ExcelByLargeTitles { get; } = new()
    {
        // Two repeated columns of 45 characters, then ten of the default width; three on a landscape page.
        { [2115, 2115, .. Enumerable.Repeat(434, 10)], 2, [2115, 2115], 3893, 1, 30 },
        { [580, 2812, 2812, .. Enumerable.Repeat(434, 11)], 3, [580, 2812, 2812], 5753, 1, 33 },

        // One column that is wider than the page itself.
        { [3948, .. Enumerable.Repeat(434, 8)], 1, [3948], 3893, 1, 34 },
        { [6580, .. Enumerable.Repeat(434, 8)], 1, [6580], 3893, 1, 23 },

        // Two rows of 350 pt over 28 of the default height.
        { [2906, 2906, .. Enumerable.Repeat(121, 28)], 2, [2906, 2906], 5393, 1, 35 },

        // Titles that fit, but leave no room for a second column: those pages have nothing left and do not count.
        { [3572, .. Enumerable.Repeat(434, 8)], 1, [3572], 3893, 3, 63 },
        { [.. Enumerable.Repeat(434, 12)], 2, [434, 434], 3893, 1, 64 },

        // Every column and every row of the area is a title: no page repeats them, and they count all the same.
        { [434, 434, 434], 3, [434, 434, 434], 3893, 1, 100 },
        { [.. Enumerable.Repeat(434, 8)], 8, [.. Enumerable.Repeat(434, 8)], 3893, 1, 56 },
        { [.. Enumerable.Repeat(434, 8)], 8, [.. Enumerable.Repeat(434, 8)], 3893, 2, 74 },
        { [.. Enumerable.Repeat(434, 12)], 12, [.. Enumerable.Repeat(434, 12)], 3893, 1, 37 },

        // Titles behind the area, and an area that lies inside them.
        { [.. Enumerable.Repeat(121, 60)], 82, [121, 121, 121], 5393, 1, 70 },
        { [.. Enumerable.Repeat(434, 6)], 10, [434, 434, 434], 3893, 1, 99 },
        { [.. Enumerable.Repeat(434, 4)], 6, [.. Enumerable.Repeat(434, 8)], 3893, 1, 74 },

        // On two pages and more: a page that begins before the last title or on it gives up nothing. Behind the area ...
        { Sizes(17, 434, (3, 1410), (6, 2820), (9, 1880), (13, 940)), 21, [434], 3893, 3, 69 },
        { Sizes(9, 434, (6, 1880)), 12, [434, 434], 3893, 2, 88 },
        { Sizes(129, 121, (100, 2491)), 133, [121, 121, 121], 5393, 3, 76 },
        { Sizes(90, 121, (47, 1661), (75, 3321)), 94, [121, 121, 121], 5393, 3, 86 },

        // ... and in the middle of it.
        { Sizes(7, 434, (1, 2820), (3, 1880), (4, 940), (7, 1410)), 6, [940, 434, 434], 3893, 3, 70 },
        { Sizes(17, 434, (13, 1410), (15, 2350)), 15, [2350], 3893, 3, 62 },
        { Sizes(66, 121, (4, 3321), (56, 2491), (59, 3321)), 60, [121, 3321, 121], 5393, 4, 62 },
        { Sizes(92, 121, (55, 830), (62, 2491), (77, 1661)), 82, [121, 121], 5393, 3, 97 },

        // A page that begins on the last title itself: it has the whole page too.
        { [2350, 434, 434, 434, 940, 2820], 5, [940], 3893, 2, 82 },
    };

    [Theory]
    [MemberData(nameof(ExcelByLargeTitles))]
    public void Every_title_counts_wherever_it_stands(int[] entries, int last, int[] titles, int page, int pages, int excel)
    {
        ArgumentNullException.ThrowIfNull(titles);
        FitScale.Search(Px(entries), page * PrintedGrid.PrinterPixelPt, pages, titles: Titles(last, [.. titles.Select(static title => (title, 1L))]))
            .ShouldBe(excel);
    }

    [Fact]
    public void A_hidden_title_counts_as_nothing()
    {
        // One column of 150 characters among default ones, and a hidden one repeated: Excel prints it as without titles.
        PaginationAxis axis = Px([0, 434, 7068, .. Enumerable.Repeat(434, 17)]);

        FitScale.Search(axis, LetterWidthPt, 3, titles: Titles(1, (0, 1))).ShouldBe(52);
        FitScale.Search(axis, LetterWidthPt, 3).ShouldBe(52);
    }

    [Fact]
    public void A_hidden_column_behind_one_that_is_wider_than_the_page_counts_as_nothing()
    {
        FitScale.Search(Px([5000]), LetterWidthPt, 1).ShouldBe(77);
        FitScale.Search(Px([5000, 0]), LetterWidthPt, 1).ShouldBe(77);
    }

    [Fact]
    public void A_million_equal_titles_are_counted_as_one_length()
    {
        FitTitles titles = Titles(CellRef.MaxRow, (121, CellRef.MaxRow - 1L), (121, 1L));

        titles.Px(100).ShouldBe(121.0 * CellRef.MaxRow);
        FitScale.Search(Px([121]), LetterHeightPt, 1, titles: titles).ShouldBe(10);
    }

    [Theory]
    [InlineData(2, 4230, true)]
    [InlineData(1, 4230, false)]
    [InlineData(2, 3892, true)]
    [InlineData(2, 3890, false)]
    [InlineData(0, 4230, false)]
    public void Titles_as_large_as_the_page_are_told_on_a_sheet_of_two_pages_or_more(int pages, int titles, bool told)
    {
        PaginationAxis many = Px(Enumerable.Repeat(434, 12));
        FitTitles large = Titles(1, (titles, 1));

        FitScale.Resolve([many], LetterWidthPt, pages, [Px([121])], LetterHeightPt, 0, titleColumns: large).TitlesFillThePage.ShouldBe(told);
        FitScale.Resolve([Px([121])], LetterHeightPt, 0, [many], LetterWidthPt, pages, titleRows: large).TitlesFillThePage.ShouldBe(told);
    }

    [Fact]
    public void A_hidden_column_counts_as_nothing()
    {
        int[] shown = [.. Enumerable.Repeat(434, 23)];
        int[] hidden = [.. shown[..4], 0, 0, 0, 0, .. shown[4..]];

        FitScale.Search(Px(hidden), LetterWidthPt, 2).ShouldBe(FitScale.Search(Px(shown), LetterWidthPt, 2));
    }

    [Theory]
    [InlineData(434, 63, 273)]
    [InlineData(434, 69, 299)]
    [InlineData(503, 50, 252)]
    [InlineData(987, 50, 494)]
    [InlineData(121, 93, 113)]
    [InlineData(121, 86, 104)]
    [InlineData(4, 10, 0)]
    [InlineData(434, 200, 868)]
    public void A_scaled_column_or_row_is_a_whole_number_of_printer_pixels(int px, int percent, int printed)
    {
        double length = PrintedGrid.AtScale(px * 0.12, percent);

        (length * percent / 100.0).ShouldBe(printed * 0.12, 1e-9);
        PrintedGrid.AtScale(length, percent).ShouldBe(length, 1e-9, "a length that was scaled before stays as it is");
    }

    [Fact]
    public void Both_targets_zero_is_a_hundred_with_nothing_searched()
    {
        // Step 2: "Both 0 → s = 100." Even where the sheet needs far more than one page at 100.
        PaginationAxis wide = Axis(Enumerable.Repeat(200.0, 20));

        FitScaleResult fit = FitScale.Resolve([wide], Printable, 0, [wide], Printable, 0);

        fit.ScalePercent.ShouldBe(100);
        fit.TargetMet.ShouldBeTrue();
        fit.ColStrips.ShouldBe(wide.Count(Printable, 100));
    }

    [Fact]
    public void A_target_no_scale_reaches_is_ten_with_the_flag()
    {
        // 46 columns are 5370.96 pt against 4936.36 at the floor.
        PaginationAxis tooWide = Axis(Enumerable.Repeat(PaginationFixtures.TwentyCharsPt, 46));

        FitScaleResult fit = FitScale.Resolve([tooWide], Printable, 1, [Axis([15.0])], Printable, 0);

        fit.ScalePercent.ShouldBe(10);
        fit.TargetMet.ShouldBeFalse();
        fit.ColStrips.ShouldBe(2);
    }

    [Fact]
    public void The_scale_is_the_smaller_of_the_two_axes_answers()
    {
        PaginationAxis columns = Px(Enumerable.Repeat(434, 27));
        PaginationAxis rows = Px(Enumerable.Repeat(121, 190));

        FitScale.Search(columns, LetterWidthPt, 2).ShouldBe(63);
        FitScale.Search(rows, LetterHeightPt, 3).ShouldBe(69);
        FitScaleResult fit = FitScale.Resolve([columns], LetterWidthPt, 2, [rows], LetterHeightPt, 3);

        fit.ShouldBe(new FitScaleResult(63, ColStrips: 2, RowBands: 3, TargetMet: true));
        FitScale.Resolve([columns], LetterWidthPt, 0, [rows], LetterHeightPt, 3).ScalePercent.ShouldBe(69);
        FitScale.Resolve([columns], LetterWidthPt, 2, [rows], LetterHeightPt, 0).ScalePercent.ShouldBe(63);
    }

    [Theory]
    [InlineData(2, 12, 100)]
    [InlineData(2, 14, 100)]
    [InlineData(2, 18, 95)]
    [InlineData(2, 24, 72)]
    [InlineData(3, 24, 100)]
    public void Each_print_area_may_take_the_pages_the_file_asks_for(int pages, int columns, int excel)
    {
        // Two areas, the second of nine columns. Together they take up to four pages where the file asks for two: what
        // is counted is the pages of one area, and one scale serves all of them.
        PaginationAxis rows = Px([121]);

        FitScaleResult fit = FitScale.Resolve(
            [Px(Enumerable.Repeat(434, columns)), Px(Enumerable.Repeat(434, 9))], LetterWidthPt, pages, [rows, rows], LetterHeightPt, 0);

        fit.ScalePercent.ShouldBe(excel);
        fit.TargetMet.ShouldBeTrue();
        FitScale.Resolve([Px(Enumerable.Repeat(434, columns))], LetterWidthPt, pages, [rows], LetterHeightPt, 0).ScalePercent.ShouldBe(excel);
    }

    [Fact]
    public void The_page_floor_is_never_above_the_pages_any_scale_in_the_range_yields()
    {
        // The property FS-12 §5's charge rests on, asserted rather than argued: SheetPaginator
        // commits PageFloor while measuring and `pageCount − floor` once the axes are cut, so a
        // floor above the truth is a negative Commit — an ArgumentOutOfRangeException escaping as a
        // crash rather than a ResourceLimitException — and, below the cap, a refusal of a workbook
        // the cap admits, quoting a page count the document never had. Low is safe; high is not.
        int checks = 0;
        foreach ((string name, PaginationAxis columns, double width, PaginationAxis rows, double height) in FloorCases())
        {
            long floor = FitScale.PageFloor(columns, width, rows, height);
            floor.ShouldBeGreaterThanOrEqualTo(1, name);

            for (int scale = FitScale.MinScalePercent; scale <= FitScale.MaxScalePercent; scale++)
            {
                long actual = (long)columns.Count(width, scale) * rows.Count(height, scale);
                floor.ShouldBeLessThanOrEqualTo(actual, $"{name} at s={scale}");
                checks++;
            }
        }

        checks.ShouldBe(FloorCases().Count() * 91);
    }

    [Fact]
    public void The_two_shapes_a_zero_extent_entry_makes_are_counted_and_not_assumed()
    {
        // Both are §6.3 step 4 read exactly: its test is `extent > avail + EPS`, and `0 > 0.005` is
        // false, so a zero-extent entry is never oversize however small the budget. A floor derived
        // from the axis extent instead of from the counter gets both wrong in the unsafe direction.

        // FS-03 OPEN-28's empty printable body. Consecutive hidden entries share a strip, so three
        // by three is one page and not nine — the row's "every column and row is step 4's own strip"
        // does not reach a zero-extent one.
        var hiddenColumns = PaginationAxis.Of([0.0, 0.0, 0.0], first: 1);
        var hiddenRows = PaginationAxis.Of([0.0, 0.0, 0.0], first: 1);
        hiddenColumns.Count(0.0, 100).ShouldBe(1);
        FitScale.PageFloor(hiddenColumns, 0.0, hiddenRows, 0.0).ShouldBe(1);

        // A hundred zeroHeight rows against no printable height: still one band.
        var zeroHeight = PaginationAxis.Of([.. Enumerable.Repeat(0.0, 100)], first: 1);
        zeroHeight.Count(0.0, 100).ShouldBe(1);
        FitScale.PageFloor(PaginationAxis.Of([48.0], first: 1), 0.0, zeroHeight, 0.0).ShouldBe(1);

        // FS-03 OPEN-25's second shape: an oversize entry with hidden ones behind it. Step 4 gives
        // the 3000 pt entry its own strip and the two hidden ones join the next — two strips over
        // three entries, so the entry count is a ceiling and not the answer.
        var oversizeThenHidden = PaginationAxis.Of([3000.0, 0.0, 0.0], first: 1);
        oversizeThenHidden.Count(100.0, 100).ShouldBe(2);
        FitScale.PageFloor(oversizeThenHidden, 100.0, PaginationAxis.Of([10.0], first: 1), 100.0).ShouldBe(2);
    }

    [Fact]
    public void An_absurd_target_ends_all_the_same()
    {
        PaginationAxis huge = Axis(Enumerable.Repeat(400.0, 4096));

        FitScale.Search(huge, Printable, int.MaxValue).ShouldBe(100);
        FitScale.Search(huge, Printable, 1).ShouldBe(10);
        FitScaleResult fit = FitScale.Resolve([huge], Printable, 1, [huge], Printable, 1);
        fit.ScalePercent.ShouldBe(10);
        fit.TargetMet.ShouldBeFalse();
    }

    [Fact]
    public void Every_axis_ends_at_a_scale_whatever_it_holds()
    {
        // No room at all, titles wider than the page, one column of a hundred pages: the scale goes down one percent at
        // a time where no guess is any good, and stops.
        double[][] axes = [[0.0, 0.0], [3000.0, 0.0, 0.0], [48.0, 60000.0, 48.0], [.. Enumerable.Repeat(0.12, 500)], [1e300, 1e300], [600.0, 600.0, 600.0]];
        foreach (double[] extents in axes)
        {
            foreach (double page in (double[])[0.0, 0.5, 101.0, Printable])
            {
                foreach (FitTitles? titles in (FitTitles?[])[null, Titles(1, (0, 1)), Titles(2, (434, 1), (50_000, 1)), new FitTitles(9, [(1e300, 1_000_000)])])
                {
                    for (int pages = 1; pages <= 4; pages++)
                    {
                        FitScale.Search(PaginationAxis.Of(extents, first: 1), page, pages, titles: titles).ShouldBeInRange(10, 100);
                    }
                }
            }
        }
    }

    [Fact]
    public void A_negative_target_and_a_missing_axis_are_refused_at_the_boundary()
    {
        PaginationAxis axis = Axis([100.0]);

        Should.Throw<ArgumentNullException>(() => FitScale.Resolve(null!, Printable, 1, [axis], Printable, 1));
        Should.Throw<ArgumentNullException>(() => FitScale.Resolve([axis], Printable, 1, null!, Printable, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => FitScale.Resolve([], Printable, 1, [], Printable, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => FitScale.Resolve([axis], Printable, -1, [axis], Printable, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => FitScale.Resolve([axis], Printable, 1, [axis], Printable, -1));
        Should.Throw<ArgumentException>(() => FitScale.Resolve([axis], Printable, 1, [axis, axis], Printable, 1));
        Should.Throw<ArgumentNullException>(() => FitScale.Search(null!, Printable, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => FitScale.Search(axis, double.PositiveInfinity, 1));
    }

    [Fact]
    public void The_monotone_regime_is_the_one_a_binary_search_is_exact_on()
    {
        IReadOnlyList<double> extents = [.. Enumerable.Repeat(100.0, 12)];

        // No titles at all.
        FitScale.IsMonotone([PaginationAxis.Of(extents, first: 1)], Printable).ShouldBeTrue();

        // A band the area starts after: every strip pays the same deduction.
        FitScale.IsMonotone(
            [PaginationAxis.Of(extents, first: 5, titles: new PageBand(1, 2), titleExtents: [40.0, 20.0])],
            Printable).ShouldBeTrue();

        // A band the area starts at, whose extent fits the smallest budget in the range: strip 1
        // always carries the whole band, so every later strip pays it.
        FitScale.IsMonotone([PaginationAxis.Of(extents, first: 1, titles: new PageBand(1, 2))], Printable)
            .ShouldBeTrue();

        // The two shapes that are not: an area that starts BEFORE its band, where a strip beginning
        // inside the titles pays nothing and one beginning after them pays all of them…
        FitScale.IsMonotone([PaginationAxis.Of(extents, first: 1, titles: new PageBand(3, 4))], Printable)
            .ShouldBeFalse();

        // …and a band wider than the budget itself, which is OPEN-26's own counterexample.
        FitScale.IsMonotone(
            [PaginationAxis.Of([.. Enumerable.Repeat(600.0, 12)], first: 1, titles: new PageBand(1, 2))],
            Printable).ShouldBeFalse();
    }

    /// <summary>
    /// The grids <see cref="The_page_floor_is_never_above_the_pages_any_scale_in_the_range_yields"/>
    /// runs over: ordinary ones, both shapes a zero-extent entry makes, and both title regimes.
    /// </summary>
    private static IEnumerable<(string Name, PaginationAxis Columns, double Width, PaginationAxis Rows, double Height)> FloorCases()
    {
        yield return ("ordinary", Axis([108.75, 108.75, 108.75]), Printable, Axis([.. Enumerable.Repeat(15.0, 40)]), 733.89);
        yield return ("one entry", Axis([48.0]), Printable, Axis([15.0]), 733.89);

        // FS-12 §2 T17's rectangle, at the sizes the fixtures use.
        yield return (
            "T17",
            Axis([.. Enumerable.Repeat(48.0, 4096)]),
            Printable,
            Axis([.. Enumerable.Repeat(15.0, 8192)]),
            733.89);

        // OPEN-28: no printable body at all, with and without zero-extent entries.
        yield return ("empty body, hidden", Axis([0.0, 0.0, 0.0]), 0.0, Axis([0.0, 0.0, 0.0]), 0.0);
        yield return ("empty body, sized", Axis([48.0, 48.0]), 0.0, Axis([15.0, 15.0]), 0.0);
        yield return ("empty body, mixed", Axis([48.0, 0.0, 0.0, 48.0]), 0.0, Axis([0.0, 15.0, 0.0]), 0.0);

        // OPEN-25's second shape, and its transpose.
        yield return ("oversize then hidden", Axis([3000.0, 0.0, 0.0]), 100.0, Axis([10.0]), 100.0);
        yield return ("hidden then oversize", Axis([0.0, 0.0, 3000.0]), 100.0, Axis([10.0, 0.0]), 100.0);
        yield return ("255-char column", Axis([1342.5]), 44.0, Axis([.. Enumerable.Repeat(15.0, 20)]), 44.0);

        // Both title regimes, since AxisFloor picks its arm off IsMonotone.
        yield return (
            "titles, monotone",
            PaginationAxis.Of([108.75, 108.75, 108.75, 108.75], first: 1, titles: new PageBand(1, 1)),
            Printable,
            Axis([.. Enumerable.Repeat(15.0, 30)]),
            733.89);
        yield return (
            "titles, not monotone",
            PaginationAxis.Of([50.0, 30.0, 30.0, 35.0, 35.0], first: 1, titles: new PageBand(2, 3)),
            101.0,
            Axis([54.5, 54.5]),
            100.0);
    }

    private static PaginationAxis Axis(IEnumerable<double> extents) => PaginationAxis.Of([.. extents], first: 1);

    /// <summary>So many columns or rows of one length, but for a few of their own; those are named by their 1-based place.</summary>
    private static int[] Sizes(int count, int length, params (int At, int Px)[] others)
    {
        int[] sizes = [.. Enumerable.Repeat(length, count)];
        foreach ((int at, int px) in others)
        {
            sizes[at - 1] = px;
        }

        return sizes;
    }

    /// <summary>The titles of a sheet in printer pixels, and how many are of each length.</summary>
    private static FitTitles Titles(int last, params (int Px, long Count)[] lengths) =>
        new(last, lengths.Select(static one => (one.Px * PrintedGrid.PrinterPixelPt, one.Count)));

    /// <summary>An axis whose entries are stated in printer pixels, as they were read off Excel's pages.</summary>
    private static PaginationAxis Px(IEnumerable<int> pixels, PageBand? titles = null) =>
        PaginationAxis.Of([.. pixels.Select(static px => px * PrintedGrid.PrinterPixelPt)], first: 1, titles: titles);
}
