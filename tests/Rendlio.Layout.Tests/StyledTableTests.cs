using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-01 §6.9 in the places that <see cref="TableStyleFixtureTests"/> cannot hold against Excel's page: hatched and
/// blended fills, which print as one colour here, and what a sheet says of rows and columns that it does not list.
/// </summary>
public sealed class StyledTableTests
{
    private static readonly Rgba Red = Rgba.FromRgb(0xFF, 0, 0);
    private static readonly Rgba Green = Rgba.FromRgb(0, 0xFF, 0);
    private static readonly Rgba Blue = Rgba.FromRgb(0, 0, 0xFF);

    [Fact]
    public void A_part_changes_of_the_pattern_under_it_what_it_states()
    {
        var hatch = new DxfFill(PatternType.DarkGrid, Red, Green);

        FillOf(hatch, DxfFill.None with { Background = Blue }).ShouldBe(new Fill.Pattern(PatternType.DarkGrid, Red, Blue));
        FillOf(hatch, DxfFill.None with { Foreground = Blue }).ShouldBe(new Fill.Pattern(PatternType.DarkGrid, Blue, Green));
        FillOf(hatch, DxfFill.None with { Pattern = PatternType.LightUp }).ShouldBe(new Fill.Pattern(PatternType.LightUp, Red, Green));
        FillOf(hatch, DxfFill.None with { Pattern = PatternType.None }).ShouldBe(Fill.None);
    }

    [Fact]
    public void A_blend_stands_in_the_place_of_the_pattern_under_it()
    {
        var blend = new Fill.Gradient(
            GradientType.Linear,
            Degree: 0,
            Left: 0,
            Right: 0,
            Top: 0,
            Bottom: 0,
            [new GradientStop(0.0, Red), new GradientStop(1.0, Green)]);

        FillOf(new DxfFill(PatternType.Solid, Red, Green), DxfFill.None with { Gradient = blend }).ShouldBeSameAs(blend);
    }

    [Fact]
    public void A_typeface_goes_over_another_with_its_family_and_its_scheme()
    {
        DxfFont arial = DxfFont.None with { Name = "Arial", Family = 2, Charset = 0 };
        DxfFont theme = DxfFont.None with { Name = "Cambria", Family = 1, Scheme = FontScheme.Major };

        FontOf(theme, DxfFont.None with { Bold = true }).ShouldBe(theme with { Bold = true });
        FontOf(theme, arial).ShouldBe(arial);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_row_that_is_hidden_or_has_no_height_is_not_counted(bool hidden)
    {
        Row third = TestSheets.PlainRow(3) with { Hidden = hidden, HeightPt = hidden ? null : 0.0 };

        // Under the heading of row 2: the first stripe is row 4 when row 3 is not there.
        Fills(Sheet([third]), "B3", "B4", "B5").ShouldBe([Red, Red, Green]);
        Fills(Sheet([]), "B3", "B4", "B5").ShouldBe([Red, Green, Red]);
    }

    [Fact]
    public void In_a_sheet_that_hides_what_it_does_not_list_only_the_listed_rows_are_counted()
    {
        Sheet sheet = Sheet([TestSheets.PlainRow(2), TestSheets.PlainRow(4), TestSheets.PlainRow(6)]) with
        {
            Format = SheetFormat.Unspecified with { ZeroHeight = true },
        };

        Fills(sheet, "B4", "B6").ShouldBe([Red, Green]);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, 0.0)]
    public void A_column_that_is_hidden_or_has_no_width_is_not_counted(bool hidden, double? widthChars)
    {
        Sheet sheet = Sheet([]) with
        {
            Columns = [new ColumnSpan(3, 3, widthChars, hidden, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
        };

        SheetTables tables = Tables(sheet, columns: true);
        tables.At(TestSheets.Ref("B4"))!.Fill.ShouldBe(Solid(Red));
        tables.At(TestSheets.Ref("D4"))!.Fill.ShouldBe(Solid(Green));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_line_a_heading_ends_with_is_the_cells_own_only_where_a_part_states_one_for_the_cell(bool lines)
    {
        // A page that begins below the heading shows the line then and only then (measured, STY/pivot-style-breaks and tables alike).
        var thin = new BorderEdge(BorderStyle.Thin, Green);
        TableLook look = SheetTables.Of(Sheet([]), Styles(Style(
                DxfRecord.None with { Border = DxfBorder.None with { Horizontal = lines ? thin : null } },
                new TableStyleElement(
                    TableStylePart.HeaderRow,
                    DxfRecord.None with { Border = DxfBorder.None with { Bottom = thin with { Color = Red } } }))))
            .At(TestSheets.Ref("C3"))
            .ShouldNotBeNull();

        look.Top.Color.ShouldBe(Red);
        look.Borrowed.HasFlag(CellSides.Top).ShouldBe(!lines);
    }

    [Fact]
    public void A_heading_of_format_0_does_not_take_what_its_column_says()
    {
        StyleTable styles = Texts(FontRecord.Default, FontRecord.Default with { Italic = true }, DxfFont.None with { Bold = true });
        Sheet sheet = Sheet([TestSheets.PlainRow(2, TestSheets.Text("B2", "Heading", style: 0))]) with
        {
            Columns = [new ColumnSpan(2, 2, WidthChars: null, Hidden: false, CustomWidth: false, StyleXf: 1, OutlineLevel: 0)],
        };
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);

        TableTexts.TryDress(model, styles, out WorkbookModel? dressed, out StyleTable? extended, out _).ShouldBeTrue();

        Cell heading = dressed!.Sheets[0].Rows[0].Cells[0];
        FontRecord font = extended!.ResolveFont(extended.Resolve(heading.XfIndex!.Value).FontId);
        (font.Bold, font.Italic).ShouldBe((true, false));
    }

    [Theory]
    [InlineData(FontColorKind.Stated, FontColorKind.Stated, true)]
    [InlineData(FontColorKind.Stated, FontColorKind.Indexed, false)]
    [InlineData(FontColorKind.Indexed, FontColorKind.Stated, false)]
    [InlineData(FontColorKind.ThemeText, FontColorKind.ThemeText, true)]
    [InlineData(FontColorKind.Automatic, FontColorKind.SystemText, false)]
    public void A_black_text_takes_the_tables_colour_where_its_black_is_written_as_the_first_fonts(
        FontColorKind first,
        FontColorKind own,
        bool takes)
    {
        StyleTable styles = Texts(Black(first), Black(own), DxfFont.None with { Color = Red });
        Sheet sheet = Sheet([TestSheets.PlainRow(2, TestSheets.Text("B2", "Heading") with { XfIndex = 1 })]);
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);

        TableTexts.TryDress(model, styles, out _, out StyleTable? extended, out _).ShouldBe(takes);
        (extended?.AddedFonts[^1].Color).ShouldBe(takes ? Red : null);

        static FontRecord Black(FontColorKind kind) => FontRecord.Default with { Color = Rgba.Black, ColorKind = kind };
    }

    [Fact]
    public void A_cell_that_has_the_tables_colour_already_is_not_made_anew()
    {
        FontRecord font = FontRecord.Default with { Color = Rgba.Black, ColorKind = FontColorKind.ThemeText };
        Sheet sheet = Sheet([TestSheets.PlainRow(2, TestSheets.Text("B2", "Heading"))]);
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);

        TableTexts.TryDress(model, Texts(font, font, DxfFont.None with { Color = Rgba.Black }), out _, out _, out _).ShouldBeFalse();
    }

    /// <summary>What the rest of the page asks of the styles, a sheet with notes at its end among it, does not depend on a table.</summary>
    [Fact]
    public void The_styles_say_of_the_first_font_what_they_said_before_the_tables()
    {
        StyleTable plain = StyleTable.Synthetic;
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
            HasFontOfNewWorkbook = true,
            TableStyles = plain.TableStyles.Add("S", Style(DxfRecord.None with { Font = DxfFont.None with { Bold = true } })),
        };
        Sheet sheet = Sheet([TestSheets.PlainRow(2, TestSheets.Text("B2", "Heading"))]);
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);

        TableTexts.TryDress(model, styles, out _, out StyleTable? extended, out _).ShouldBeTrue();

        extended!.HasFontOfNewWorkbook.ShouldBeTrue();
    }

    [Fact]
    public void In_a_workbook_without_a_font_or_a_cell_format_the_heading_does_not_become_the_first_one()
    {
        StyleTable plain = StyleTable.Synthetic;
        var styles = new StyleTable(
            [],
            [],
            [],
            plain.NumberFormats,
            [],
            [],
            [],
            [],
            tableStyleCount: 1,
            plain.Palette)
        {
            TableStyles = plain.TableStyles.Add("S", Style(DxfRecord.None with { Font = DxfFont.None with { Bold = true } })),
        };
        Sheet sheet = Sheet([TestSheets.PlainRow(2, TestSheets.Text("A2", "Outside"), TestSheets.Text("B2", "Heading"))]);
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);

        TableTexts.TryDress(model, styles, out WorkbookModel? dressed, out StyleTable? extended, out _).ShouldBeTrue();

        Row row = dressed!.Sheets[0].Rows[0];
        FontOf(row.Cells[1]).Bold.ShouldBeTrue();
        FontOf(row.Cells[0]).ShouldBe(FontRecord.Default);
        extended!.ResolveFont(StyleTable.DefaultFontId).ShouldBe(FontRecord.Default);

        FontRecord FontOf(Cell cell) =>
            extended!.ResolveFont(extended.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns)).FontId);
    }

    /// <summary>The styles of a workbook with two fonts, a cell format for each, and a table style for the texts.</summary>
    private static StyleTable Texts(FontRecord first, FontRecord second, DxfFont table)
    {
        StyleTable plain = StyleTable.Synthetic;
        return new StyleTable(
            [CellFormat.Default, CellFormat.Default with { FontId = 1 }],
            plain.NamedFormats,
            plain.NamedStyles,
            plain.NumberFormats,
            [first, second],
            plain.Fills,
            plain.Borders,
            plain.DifferentialFormats,
            tableStyleCount: 1,
            plain.Palette)
        {
            TableStyles = plain.TableStyles.Add("S", Style(DxfRecord.None with { Font = table })),
        };
    }

    /// <summary>The fill of a cell that two parts cover.</summary>
    private static Fill FillOf(DxfFill under, DxfFill over) => Look(
        DxfRecord.None with { Fill = under },
        DxfRecord.None with { Fill = over }).Fill;

    private static DxfFont FontOf(DxfFont under, DxfFont over) => Look(
        DxfRecord.None with { Font = under },
        DxfRecord.None with { Font = over }).Font;

    private static TableLook Look(DxfRecord under, DxfRecord over) =>
        SheetTables.Of(Sheet([]), Styles(Style(under, new TableStyleElement(TableStylePart.HeaderRow, over))))
            .At(TestSheets.Ref("B2"))
            .ShouldNotBeNull();

    private static Rgba[] Fills(Sheet sheet, params string[] cells)
    {
        SheetTables tables = Tables(sheet, columns: false);
        return [.. cells.Select(cell => ((Fill.Pattern)tables.At(TestSheets.Ref(cell))!.Fill).Foreground)];
    }

    /// <summary>The table with red first stripes and green second ones.</summary>
    private static SheetTables Tables(Sheet sheet, bool columns) => SheetTables.Of(sheet, Styles(Style(
        DxfRecord.None,
        new TableStyleElement(columns ? TableStylePart.FirstColumnStripe : TableStylePart.FirstRowStripe, Painted(Red)),
        new TableStyleElement(columns ? TableStylePart.SecondColumnStripe : TableStylePart.SecondRowStripe, Painted(Green)))));

    private static DxfRecord Painted(Rgba color) => DxfRecord.None with
    {
        Fill = DxfFill.None with { Pattern = PatternType.Solid, Background = color },
    };

    private static Fill.Pattern Solid(Rgba color) => new Fill.Pattern(PatternType.Solid, color, Rgba.White);

    private static TableStyle Style(DxfRecord whole, params TableStyleElement[] more) =>
        new("S", [new TableStyleElement(TableStylePart.WholeTable, whole), .. more]);

    private static StyleTable Styles(TableStyle style)
    {
        StyleTable plain = StyleTable.Synthetic;
        return new StyleTable(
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
    }

    private static Sheet Sheet(IReadOnlyList<Row> rows) => TestSheets.Of(rows) with
    {
        Tables =
        [
            new SheetTable(
                "T",
                TestSheets.Range("B2", "E9"),
                HeaderRow: true,
                TotalRow: false,
                new TableStyleInfo("S", FirstColumn: false, LastColumn: false, RowStripes: true, ColumnStripes: true)),
        ],
    };
}
