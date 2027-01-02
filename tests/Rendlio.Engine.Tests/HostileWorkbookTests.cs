using System.Globalization;
using System.IO.Compression;
using System.Text;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-12 over whole conversions: small files made to use up memory or time, or to make a number no page can
/// hold. Each one ends at its limit with exit 4 and a sentence, or converts.
/// </summary>
/// <remarks>
/// The files are made here and not committed, for the reason FS-12 §Fixtures gives: what makes them hostile is
/// how often one line is repeated. Every run has a deadline of a minute and a memory cap of 4 GB, less than
/// what the same files took before they had a limit, so a limit that is lost shows as W8109 or W8110 and not
/// as a machine that stands still.
/// </remarks>
public sealed class HostileWorkbookTests
{
    private const string OneCell = """<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""";

    private const string Drawn = OneCell + """<drawing r:id="rId1"/>""";

    private const string Fonts = "<fonts><font/></fonts>";

    private const string OneFormat = "<cellXfs><xf/></cellXfs>";

    [Fact]
    public void A_string_cut_into_single_characters_ends_at_the_string_cap()
    {
        using ConversionRunResult run = Convert(
            """<sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>""" + Repeat("a<!---->", 2_000_000)
            + "</t></is></c></row></sheetData>");

        Refused(run, LimitKind.StringLength, SecurityWarnings.StringTooLong);
    }

    [Fact]
    public void A_string_in_a_million_runs_ends_at_the_string_cap()
    {
        using ConversionRunResult run = Convert(
            """<sheetData><row r="1"><c r="A1" t="inlineStr"><is>""" + Repeat("<r><t>a</t></r>", 1_000_000)
            + "</is></c></row></sheetData>");

        Refused(run, LimitKind.StringLength, SecurityWarnings.StringTooLong);
    }

    [Theory]
    [InlineData("inlineStr", "<is><t>", "</t></is>", "x_x000D_\n")]
    [InlineData("inlineStr", "<is><t>", "</t></is>", "_x005F_")]
    [InlineData("str", "<f>B1</f><v>", "</v>", "x_x000D_\n")]
    public void A_cell_holds_as_many_characters_as_in_Excel_however_the_file_writes_them(
        string type, string before, string after, string piece)
    {
        // Excel writes a Windows line end as _x000D_ and a line feed, seven characters more than it is.
        int most = ResourceLimits.Defaults.MaxStringLength;
        int characters = piece == "_x005F_" ? 1 : 3;
        string text = Repeat(piece, most / characters) + new string('x', most % characters);

        using ConversionRunResult full = Convert(Cell(text));
        full.Outcome.Failure.ShouldBeNull();
        full.Pdf.Length.ShouldBeGreaterThan(0);

        using ConversionRunResult over = Convert(Cell(text + "x"));
        Refused(over, LimitKind.StringLength, SecurityWarnings.StringTooLong);

        string Cell(string content) =>
            $"""<sheetData><row r="1"><c r="A1" t="{type}">{before}{content}{after}</c></row></sheetData>""";
    }

    [Fact]
    public void A_long_shared_string_with_Windows_line_ends_converts_as_Excel_saves_it()
    {
        // A cell of 32,000 characters, a Windows line end after every 98. In the file they are 33,920, more than
        // the cap; Excel 16.0.20625 saves it so, opens it and prints it (31 December 2026).
        const string cell = """<sheetData><row r="1"><c r="A1" t="s"><v>0</v></c></row></sheetData>""";
        string text = Repeat(new string('x', 98) + "_x000D_\n", 320);
        text.Length.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxStringLength);

        using ConversionRunResult full = Convert(cell, strings: Item(text));
        full.Outcome.Failure.ShouldBeNull();
        full.Pdf.Length.ShouldBeGreaterThan(0);

        // 768 characters more are one too many, and the same file ends at the cap.
        using ConversionRunResult over = Convert(cell, strings: Item(text + new string('x', 768)));
        Refused(over, LimitKind.StringLength, SecurityWarnings.StringTooLong);

        static string Item(string content) => $"""<si><t xml:space="preserve">{content}</t></si>""";
    }

    [Theory]
    [InlineData("numFmts", """<numFmt numFmtId="{0}" formatCode="0"/>""")]
    [InlineData("fonts", "<font/>")]
    [InlineData("fills", "<fill/>")]
    [InlineData("borders", "<border/>")]
    [InlineData("cellStyleXfs", "<xf/>")]
    [InlineData("cellXfs", "<xf/>")]
    [InlineData("cellStyles", "<cellStyle/>")]
    [InlineData("tableStyles", "<tableStyle/>")]
    public void A_style_table_without_end_ends_at_the_style_cap(string table, string record)
    {
        using ConversionRunResult run = Convert(
            OneCell, $"<{table}>{Repeat(record, ResourceLimits.Defaults.MaxStyles + 1)}</{table}>");

        Refused(run, LimitKind.Styles, SecurityWarnings.StylesExceeded);
    }

    [Fact]
    public void A_million_unreadable_cells_make_a_short_report()
    {
        var rows = new StringBuilder("<sheetData>");
        for (int row = 1; row <= 200_000; row++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"""<row r="{row}">{Repeat("<c><v>x</v></c>", 5)}</row>""");
        }

        // One page of the two hundred thousand rows, so that the run ends as a success and not at the page cap. What counts
        // here is the length of the report and not the time: a busy build machine may take more than a minute to read them.
        using ConversionRunResult run = Convert(
            rows.Append("</sheetData>").ToString(),
            names: """<definedNames><definedName name="_xlnm.Print_Area" localSheetId="0">S!$A$1:$E$20</definedName></definedNames>""",
            deadline: TimeSpan.FromMinutes(10));

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Result.ExitCode.ShouldBe(1);
        ReportWarning[] unreadable = [.. run.Report.Warnings
            .Where(static warning => warning.Code == ParseWarnings.UnparseableNumericValue)];
        unreadable.Length.ShouldBe(ReportBuilder.MaxWarningsPerCode + 1);
        unreadable.ShouldContain(static warning =>
            warning.Message == "This warning was raised 1000000 times; the first 1000 are listed.");
    }

    [Theory]
    [InlineData(1100)]
    [InlineData(1)]
    public void A_sheet_full_of_merges_no_index_can_part_is_read_before_the_deadline(int rows)
    {
        // None overlaps another: 1100 rows tall, or single cells side by side. A quarter of the cap, because
        // the work grows with the square and an unoptimised build takes twenty seconds over the whole of it.
        var merges = new StringBuilder(OneCell + "<mergeCells>");
        for (int merge = 0; merge < ResourceLimits.Defaults.MaxMergedRanges / 4; merge++)
        {
            string column = Column((merge % 16_384) + 1);
            int top = (merge / 16_384 * rows) + 1;
            merges.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="{column}{top}:{column}{top + rows - 1}"/>""");
        }

        using ConversionRunResult run = Convert(
            merges.Append("</mergeCells>").ToString(),
            names: """<definedNames><definedName name="_xlnm.Print_Area" localSheetId="0">S!$A$1:$E$20</definedName></definedNames>""");

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Warnings.ShouldNotContain(static warning => warning.Code == ParseWarnings.OverlappingMergedRange);
    }

    [Fact]
    public void Merges_as_tall_as_the_sheet_over_many_rows_stay_within_memory()
    {
        // Before the lookup was bounded this file, half a megabyte, took more than 24 GB.
        var sheet = new StringBuilder(
            """<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr><sheetFormatPr defaultRowHeight="0.1" customHeight="1"/><sheetData>""");
        for (int row = 1; row <= 20_000; row++)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"""<row r="{row}"><c r="A{row}"><v>1</v></c></row>""");
        }

        sheet.Append("</sheetData><mergeCells>");
        for (int column = 2; column <= 16_384; column++)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="{Column(column)}1:{Column(column)}1048576"/>""");
        }

        using ConversionRunResult run = Convert(
            sheet.Append("""</mergeCells><pageSetup fitToWidth="1" fitToHeight="1"/>""").ToString(),
            names: """<definedNames><definedName name="_xlnm.Print_Area" localSheetId="0">S!$A$1:$A$20000</definedName></definedNames>""");

        run.Outcome.Failure.ShouldBeNull();
    }

    [Fact]
    public void A_cell_format_that_names_no_record_says_so()
    {
        using ConversionRunResult run = Convert(
            """<sheetData><row r="1"><c r="A1" s="1"><v>1</v></c></row></sheetData>""",
            Fonts + """<cellXfs><xf/><xf fontId="98" fillId="99" borderId="97"/></cellXfs>""");

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Result.ExitCode.ShouldBe(1);
        run.Report.Warnings.Where(static warning => warning.Code == ParseWarnings.StyleRecordMissing)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "A cell format states fontId 98, which names no record; the default was used.",
                "A cell format states fillId 99, which names no record; the default was used.",
                "A cell format states borderId 97, which names no record; the default was used.",
            ]);
    }

    [Fact]
    public void A_default_font_of_1e30_points_is_no_size_and_ends_no_conversion()
    {
        using ConversionRunResult run = Convert(
            OneCell, """<fonts><font><sz val="1e30"/><name val="Calibri"/></font></fonts>""" + OneFormat);

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Warnings.ShouldContain(static warning => warning.Code == ParseWarnings.UnknownEnumValue);
    }

    [Theory]
    [InlineData("""<sheetFormatPr defaultRowHeight="1e300" customHeight="1"/>""", "")]
    [InlineData("", """<pageMargins left="1e300" right="1e300" top="1e300" bottom="1e300" header="1e300" footer="1e300"/><headerFooter><oddHeader>Head</oddHeader></headerFooter>""")]
    [InlineData("", """<pageSetup paperWidth="1000000000mm" paperHeight="1000000000mm"/>""")]
    public void An_absurd_length_reaches_no_page_as_a_number_of_three_hundred_digits(string before, string after)
    {
        using ConversionRunResult run = Convert(before + OneCell + after, emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        Page(run).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(20, true)]
    public void Groups_in_groups_that_multiply_what_they_hold_reach_no_page(int levels, bool refused)
    {
        // Each level takes what it holds 4.6 × 10^10 times as far. No number of the file is out of reach by
        // itself, only what the levels make of it together, so the place has to be asked at every level.
        const string place = """<a:off x="9223372036854775807" y="9223372036854775807"/><a:ext cx="9223372036854775807" cy="9223372036854775807"/>""";
        string member = $"""<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="Member"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm rot="2700000">{place}</a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="4472C4"/></a:solidFill><a:ln w="12700"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln></xdr:spPr><xdr:txBody><a:bodyPr/><a:p><a:r><a:t>Text</a:t></a:r></a:p></xdr:txBody></xdr:sp>""";
        for (int level = 0; level < levels; level++)
        {
            member = $"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="3" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr><a:xfrm rot="2700000" flipH="1">{place}<a:chOff x="0" y="0"/><a:chExt cx="200000000" cy="200000000"/></a:xfrm></xdr:grpSpPr>{member}</xdr:grpSp>""";
        }

        using ConversionRunResult run = Convert(
            OneCell + """<drawing r:id="rId1"/>""",
            drawing: $"""<xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="1270000" cy="1270000"/>{member}<xdr:clientData/></xdr:absoluteAnchor>""",
            emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Warnings.Any(static warning => warning.Code == ShapeWarnings.FrameSkipped).ShouldBe(refused);
        Page(run).IsValid.ShouldBeTrue();
    }

    /// <summary>
    /// FS-12 §6 item 2: the time limit and the cancellation are asked for inside a text, wherever it stands. Before,
    /// a thousand small shapes full of text kept a run for two minutes that was allowed five seconds. Most rows work
    /// on a letter many times.
    /// </summary>
    [Theory]
    [InlineData("shape", 5_000, "", "", 100)]
    [InlineData("shape", 5_000, "wrap=\"none\"", "", 1)] // one line, shaped in one go
    [InlineData("shape", 1_000, "vert=\"wordArtVert\"", "", 50)]
    [InlineData("shape", 1_000, "", " rot=\"600000\"", 20)]
    [InlineData("wrapped", 1_000, "", "", 200)] // for the height of its row, and once more to draw it
    [InlineData("turned", 5_000, "", "", 3)]
    [InlineData("reaching", 5_000, "", "", 5)] // laid out once to see whether it reaches the print area, and once more
    public void A_long_text_asks_for_the_limits_of_the_run_while_it_is_laid_out(
        string where, int words, string body, string turn, int least)
    {
        int more = Asked(Repeat("lorem ", words)) - Asked("lorem ");

        more.ShouldBeGreaterThanOrEqualTo(least);

        int Asked(string text) => where switch
        {
            "wrapped" => Checkpoints(Cell(text), Format("wrapText=\"1\"")),
            "turned" => Checkpoints(Cell(text), Format("textRotation=\"45\"")),
            "reaching" => Checkpoints(Cell(text), names: """<definedNames><definedName name="_xlnm.Print_Area" localSheetId="0">S!$C$1:$D$2</definedName></definedNames>"""),
            _ => Checkpoints(Drawn, drawing: Box(text, body, turn)),
        };

        static string Cell(string text) =>
            $"""<sheetData><row r="1"><c r="A1" s="1" t="inlineStr"><is><t xml:space="preserve">{text}</t></is></c></row></sheetData>""";

        static string Format(string alignment) =>
            $"""{Fonts}<cellXfs><xf/><xf applyAlignment="1"><alignment {alignment}/></xf></cellXfs>""";
    }

    /// <summary>
    /// FS-19 §7.4: a box that cuts its text off works out the lines it shows, so a long text there is counted like a
    /// short one.
    /// </summary>
    [Theory]
    [InlineData("vertOverflow=\"clip\"")]
    [InlineData("vertOverflow=\"ellipsis\" horzOverflow=\"clip\"")]
    public void A_box_that_cuts_its_text_off_costs_what_it_shows(string body)
    {
        int more = Checkpoints(Drawn, drawing: Box(Repeat("lorem ", 5_000), body, "")) - Checkpoints(Drawn, drawing: Box("lorem ", body, ""));

        more.ShouldBeLessThanOrEqualTo(1);
    }

    /// <summary>
    /// FS-19 §7.5: a turned text is outlines, and a page is given those of the letters that it shows. A quarter of a million
    /// letters in one line, or in lines below each other, were a page of a hundred megabytes, and four times as many ended
    /// the run as a bug of the engine.
    /// </summary>
    [Theory]
    [InlineData("wrap=\"none\"")]
    [InlineData("")]
    public void A_turned_text_costs_what_its_pages_show(string body)
    {
        string runs = Repeat($"<a:r><a:t>{Repeat("lorem ", 5_461)}</a:t></a:r>", 8);

        using ConversionRunResult run = Convert(
            Drawn, drawing: Box("X", body, " rot=\"600000\"").Replace("<a:r><a:t>X</a:t></a:r>", runs, StringComparison.Ordinal));

        run.Outcome.Failure.ShouldBeNull();
        run.Pdf.Length.ShouldBeLessThan(200_000);
        run.Report.Warnings.ShouldContain(static warning => warning.Code == ShapeWarnings.ShapeRunsOutlined);
    }

    /// <summary>
    /// FS-12 §5: a page whose content is larger than it may be ends the run like every other limit, and the report says which
    /// page of the document it is, and of which sheet. Here the second sheet's page has 1,840 bytes and the first one's 902.
    /// </summary>
    /// <param name="split">Whether each sheet is a document of its own.</param>
    /// <param name="pages">The pages that are asked for, or all.</param>
    /// <param name="page">The number the page has in its document.</param>
    [Theory]
    [InlineData(false, null, 2)]
    [InlineData(false, "2", 1)]
    [InlineData(true, null, 1)]
    public void A_page_with_too_much_content_ends_the_run_and_is_named(bool split, string? pages, int page)
    {
        string path = Path.Combine(RepoPaths.Fixture("LAY/cli-range-override"), "input.xlsx");
        ConvertOptions options = ConversionRun.Options(pages: pages) with { SplitSheets = split };

        Converted(ResourceLimits.Defaults.MaxPageContentBytes).ExitCode.ShouldBeLessThan(2);

        ConversionOutcome refused = Converted(1_400);
        refused.ExitCode.ShouldBe(4);
        refused.Failure.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.PageContent);
        refused.Report.Result.Status.ShouldBe(ReportStatus.ResourceLimit);
        ReportWarning warning = refused.Report.Warnings.Single(static entry => entry.Code == SecurityWarnings.PageContentExceeded);
        warning.Message.ShouldBe($"The content of page {page} of the PDF exceeds 1400 bytes (RENDLIO_MAX_PAGE_CONTENT)");
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe("Other");

        ConversionOutcome Converted(long most)
        {
            using var folder = new OutputDirectory();
            ResourceLimits limits = ResourceLimits.Defaults with { MaxPageContentBytes = most };
            using var governor = new ResourceGovernor(limits, CancellationToken.None);
            ConversionOutcome outcome = Governed(path, folder, options, limits, governor);

            folder.FileNames().Count.ShouldBe(outcome.Failure is not null ? 0 : split ? 2 : 1, "no document, whole or partial");
            return outcome;
        }
    }

    [Fact]
    public void Many_shapes_without_a_text_ask_for_the_limits_too()
    {
        // Once when a shape is planned and once when it is painted.
        int more = Checkpoints(Drawn, drawing: Repeat(Box("", "", ""), 101)) - Checkpoints(Drawn, drawing: Box("", "", ""));

        more.ShouldBe(200);
    }

    /// <summary>
    /// A line without a letter costs a hundred (FS-12 §6), each time it is walked over: ten million of them in one shape are
    /// a hundred kilobytes in the file.
    /// </summary>
    /// <param name="piece">What is repeated inside the shape's text.</param>
    /// <param name="walks">How often the layout walks over it.</param>
    [Theory]
    [InlineData("<a:p/>", 8)] // its rules, its bullet twice and its text are looked at, its line is divided, shaped, placed and drawn
    [InlineData("<a:p><a:r><a:t>a</a:t></a:r>LINES</a:p>", 5)] // the last four of these, and once the pieces between two breaks
    [InlineData("<a:p><a:r><a:t>aFEEDS</a:t></a:r></a:p>", 5)]
    [InlineData("<a:p><a:r><a:t>a</a:t></a:r>RUNS</a:p>", 1)]
    public void Lines_without_a_letter_ask_for_the_limits_too(string piece, int walks)
    {
        const int many = 5_000;

        (Asked(many) - Asked(0)).ShouldBeInRange(walks * many / 100, (walks * many / 100) + 2);

        int Asked(int times)
        {
            string body = piece
                .Replace("LINES", Repeat("<a:br/>", times), StringComparison.Ordinal)
                .Replace("FEEDS", Repeat("\n", times), StringComparison.Ordinal)
                .Replace("RUNS", Repeat("<a:r><a:t/></a:r>", times), StringComparison.Ordinal);
            string paragraphs = body == piece ? Repeat(piece, times) : body;
            return Checkpoints(Drawn, drawing: Box("a", "", "").Replace("</xdr:txBody>", paragraphs + "</xdr:txBody>", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// What a stream of the PDF is packed from and what of the file is stored are counted, in one document and in one of
    /// its own sheet: three megabytes of a picture, which every document packs, and as many on the disk where they do not
    /// pack.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_large_picture_asks_for_the_limits_while_it_is_packed_and_stored(bool split)
    {
        const int side = 1_000;
        byte[] noise = new byte[side * side * 3];
        new Random(1).NextBytes(noise);

        var small = new DecodedImage(10, 10, new byte[300], Alpha: null);
        var plain = new DecodedImage(side, side, new byte[noise.Length], Alpha: null);
        var mixed = new DecodedImage(side, side, noise, Alpha: null);

        // Each pair is two workbooks of one size, which are read alike.
        (Asked(PngEncoder.EncodeCompressed(plain)) - Asked(PngEncoder.EncodeCompressed(small)))
            .ShouldBe(2, "a question to each whole megabyte of its samples");
        (Asked(PngEncoder.Encode(mixed)) - Asked(PngEncoder.Encode(plain)))
            .ShouldBe(1, "and one between the first two megabytes of the file and the rest");

        int Asked(byte[] picture) => Checkpoints(
            Drawn, drawing: Picture, options: ConversionRun.Options() with { SplitSheets = split }, picture: picture);
    }

    private const string Picture =
        """<xdr:oneCellAnchor><xdr:from><xdr:col>1</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:ext cx="952500" cy="952500"/><xdr:pic><xdr:nvPicPr><xdr:cNvPr id="2" name="Picture"/><xdr:cNvPicPr/></xdr:nvPicPr><xdr:blipFill><a:blip r:embed="rId1"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="952500" cy="952500"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic><xdr:clientData/></xdr:oneCellAnchor>""";

    /// <summary>
    /// FS-12 §6 item 4: a page of ten thousand cells is written in more than one go, into a document of its own sheet
    /// and as a picture as well as into one document.
    /// </summary>
    [Fact]
    public void A_full_page_asks_for_the_limits_while_it_is_written()
    {
        string sheet = """<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr><sheetData>""" + string.Concat(Enumerable.Range(1, 100).Select(static row =>
            $"""<row r="{row}">{string.Concat(Enumerable.Range(1, 100).Select(column => $"""<c r="{Column(column)}{row}"><v>1</v></c>"""))}</row>""")) + "</sheetData>";

        int document = Checkpoints(sheet);
        int documents = Checkpoints(sheet, options: ConversionRun.Options() with { SplitSheets = true });
        int picture = Checkpoints(sheet, options: ConversionRun.Options(format: OutputFormat.Png));

        documents.ShouldBe(document);
        picture.ShouldBeInRange(document, document + 1);
    }

    [Theory]
    [InlineData("""<conditionalFormatting sqref="A1:A2"><cfRule type="dataBar" priority="1"><dataBar><cfvo type="min"/><cfvo type="max"/><color rgb="FF638EC6"/></dataBar></cfRule></conditionalFormatting>""")]
    [InlineData("""<conditionalFormatting sqref="A1:A2"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="min"/><cfvo type="max"/><color rgb="FFF8696B"/><color rgb="FF63BE7B"/></colorScale></cfRule></conditionalFormatting>""")]
    [InlineData("""<conditionalFormatting sqref="A1:A2"><cfRule type="iconSet" priority="1"><iconSet><cfvo type="percent" val="0"/><cfvo type="percent" val="33"/><cfvo type="percent" val="67"/></iconSet></cfRule></conditionalFormatting>""")]
    [InlineData(SparklineStart + "line" + SparklineEnd)]
    [InlineData(SparklineStart + "column" + SparklineEnd)]
    [InlineData(SparklineStart + "stacked" + SparklineEnd)]
    public void Two_values_no_double_can_subtract_reach_no_page(string drawnFromBoth)
    {
        // Each is a number a cell may hold. How far apart they are is not a number, and neither is a place
        // worked out from it.
        using ConversionRunResult run = Convert(
            """<sheetData><row r="1"><c r="A1"><v>-1.7976931348623157E+308</v></c></row><row r="2"><c r="A2"><v>1.7976931348623157E+308</v></c></row></sheetData>"""
            + drawnFromBoth,
            emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        Page(run).IsValid.ShouldBeTrue();
    }

    private const string SparklineStart =
        """<extLst><ext uri="{05C60535-1F16-4fd2-B633-F4F36F0B64E0}" xmlns:x14="http://schemas.microsoft.com/office/spreadsheetml/2009/9/main"><x14:sparklineGroups xmlns:xm="http://schemas.microsoft.com/office/excel/2006/main"><x14:sparklineGroup displayXAxis="1" markers="1" type='""";

    private const string SparklineEnd =
        """'><x14:colorSeries rgb="FF376092"/><x14:colorAxis rgb="FF000000"/><x14:colorMarkers rgb="FF000000"/><x14:sparklines><x14:sparkline><xm:f>S!A1:A2</xm:f><xm:sqref>B1</xm:sqref></x14:sparkline></x14:sparklines></x14:sparklineGroup></x14:sparklineGroups></ext></extLst>""";

    [Theory]
    [InlineData("IMG/svg-icons", "stroke-width=\"6\" stroke-linecap", "stroke-width=\"1e39\" stroke-linecap", ParseWarnings.SvgConstructNotCarried)]
    [InlineData("CF/sparkline-line", "lineWeight=\"1.75\"", "lineWeight=\"1e39\"", ParseWarnings.UnknownEnumValue)]
    [InlineData("LAY/textbox-rich", "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", FarTextRectangle, ShapeWarnings.TextApproximated)]
    public void A_number_too_large_for_a_page_is_reported_and_ends_no_conversion(
        string fixture, string from, string to, string code)
    {
        // Each reaches the page by a way of its own, and the number is finite: a stroke of a picture,
        // a line of a sparkline, and the place of a shape's text. The PDF cannot hold it.
        using var input = new OutputDirectory();
        string path = input.PathTo("input.xlsx");
        File.Copy(Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"), path);
        Replace(path, from, to);

        using ConversionRunResult run = ConversionRun.Run(path: path);

        run.Outcome.Failure.ShouldBeNull();
        run.Pdf.Length.ShouldBeGreaterThan(0);
        run.Report.Warnings.ShouldContain(warning => warning.Code == code);
    }

    /// <summary>A rectangle whose text stands at 4 × 10^38 times the width of the shape.</summary>
    private const string FarTextRectangle =
        """<a:custGeom><a:avLst/><a:gdLst><a:gd name="a" fmla="*/ w 1000000000000000000 1"/><a:gd name="b" fmla="*/ a 1000000000000000000 1"/><a:gd name="c" fmla="*/ b 400 1"/></a:gdLst><a:rect l="c" t="t" r="c" b="b"/><a:pathLst><a:path w="1" h="1"><a:moveTo><a:pt x="0" y="0"/></a:moveTo><a:lnTo><a:pt x="1" y="0"/></a:lnTo><a:lnTo><a:pt x="1" y="1"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>""";

    /// <summary>Changes the first place a text stands at in the parts of a workbook.</summary>
    private static void Replace(string path, string from, string to)
    {
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Update);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            int at = text.IndexOf(from, StringComparison.Ordinal);
            if (at >= 0)
            {
                using Stream part = entry.Open();
                part.SetLength(0);
                part.Write(Encoding.UTF8.GetBytes(text[..at] + to + text[(at + from.Length)..]));
                return;
            }
        }

        Assert.Fail($"'{from}' is in no part of {path}.");
    }

    /// <summary>What <see cref="IrValidator"/> says of the pages of a run that wrote them down.</summary>
    private static IrValidationResult Page(ConversionRunResult run) =>
        IrValidator.Validate(IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))));

    private static void Refused(ConversionRunResult run, LimitKind limit, string code)
    {
        run.Outcome.Failure.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(limit);
        run.Report.Result.Status.ShouldBe(ReportStatus.ResourceLimit);
        run.Report.Result.ExitCode.ShouldBe(4);
        run.Report.Warnings.ShouldContain(warning => warning.Code == code);
        Directory.EnumerateFileSystemEntries(run.Output.FullPath).ShouldBeEmpty("FS-12 §10: no document, whole or partial.");
    }

    /// <summary>
    /// FS-12 §6 and §10: the limits are asked for from deep inside a text now, so whichever question finds a run cancelled,
    /// over its time or over its memory has to end it there. Nobody on the way out takes that for a shape or a page that
    /// cannot be drawn, no file is left, and the document that stood in its place keeps its bytes.
    /// </summary>
    /// <param name="kind">What is written.</param>
    /// <param name="limit">What the run is over.</param>
    [Theory]
    [InlineData("pdf", LimitKind.Memory)] // over it for this one question alone, so a question that is lost lets the run go on
    [InlineData("split", LimitKind.Memory)]
    [InlineData("png", LimitKind.Memory)]
    [InlineData("pdf", LimitKind.Timeout)]
    [InlineData("pdf", null)] // cancelled
    public void Whichever_question_finds_a_run_over_its_limits_ends_it(string kind, LimitKind? limit)
    {
        string text = Repeat("lorem ", 80);
        string sheet =
            $"""<sheetData><row r="1"><c r="A1" s="1" t="inlineStr"><is><t>{text}</t></is></c></row></sheetData><headerFooter><oddHeader>&amp;L{text}</oddHeader></headerFooter><drawing r:id="rId1"/>""";
        const string styles =
            Fonts + """<cellXfs><xf/><xf applyAlignment="1"><alignment wrapText="1"/></xf></cellXfs>""";
        string drawing = Box(text, "", "") + Box(text, "vertOverflow=\"clip\"", "") + Box(text, "", " rot=\"600000\"");
        ConvertOptions options = ConversionRun.Options(format: kind == "png" ? OutputFormat.Png : OutputFormat.Pdf) with
        {
            SplitSheets = kind == "split",
        };
        byte[] workbook = Package(sheet, styles, names: "", drawing, picture: null, strings: null);

        using var folder = new OutputDirectory();
        string path = folder.PathTo("input.xlsx");
        File.WriteAllBytes(path, workbook);
        (ConversionOutcome whole, int questions) = Run(endsAt: int.MaxValue);
        whole.Failure.ShouldBeNull();
        questions.ShouldBeInRange(40, 200, "the texts ask most of them, and each is a conversion here");

        IReadOnlyList<string> files = folder.FileNames();
        files.Count.ShouldBe(2, "the workbook and one document or page");
        string document = files.Single(static name => name != "input.xlsx");
        folder.Plant(document, "yesterday's");

        for (int at = 1; at <= questions; at++)
        {
            (ConversionOutcome outcome, int asked) = Run(endsAt: at);

            // The time and the token are looked at before the memory, which is where this test hears a question. So what
            // happens during the last one is found by nobody, and the document is finished.
            if (at == questions && limit != LimitKind.Memory)
            {
                outcome.Failure.ShouldBeNull();
                break;
            }

            string question = $"question {at} of {questions}";
            outcome.ExitCode.ShouldBe(4, question);
            if (limit is { } kindOfLimit)
            {
                outcome.Failure.ShouldBeOfType<ResourceLimitException>(question).Kind.ShouldBe(kindOfLimit, question);
            }
            else
            {
                outcome.Failure.ShouldBeAssignableTo<OperationCanceledException>(question);
            }

            outcome.Report.Warnings.Select(static warning => warning.Code).ShouldContain(
                limit switch
                {
                    LimitKind.Memory => SecurityWarnings.MemoryCapExceeded,
                    LimitKind.Timeout => SecurityWarnings.TimeoutExceeded,
                    _ => SecurityWarnings.Cancelled,
                },
                question);

            // A memory above the cap is looked at a second time, behind a collection.
            asked.ShouldBe(limit == LimitKind.Memory ? at + 1 : at, $"nobody asks behind {question}");
            folder.FileNames().ShouldBe(files, question);
            folder.Read(document).ShouldBe("yesterday's", question);
        }

        (ConversionOutcome Outcome, int Asked) Run(int endsAt)
        {
            int asked = 0;
            var clock = new FakeTimeProvider();
            using var host = new CancellationTokenSource();
            ResourceLimits limits = ResourceLimits.Defaults with { MaxMemoryBytes = 4L << 30 };
            using var governor = new ResourceGovernor(limits, clock, Sample, static () => { }, host.Token);

            return (Governed(path, folder, options, limits, governor), asked);

            long Sample()
            {
                asked++;
                if (limit == LimitKind.Memory)
                {
                    return asked == endsAt || asked == endsAt + 1L ? 5L << 30 : 0L;
                }

                if (asked == endsAt && limit is null)
                {
                    host.Cancel();
                }
                else if (asked == endsAt)
                {
                    clock.Advance(limits.Timeout);
                }

                return 0L;
            }
        }
    }
    /// <summary>A small shape with a text of one run.</summary>
    private static string Box(string text, string body, string turn) =>
        $"""<xdr:twoCellAnchor><xdr:from><xdr:col>1</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>3</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>4</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to><xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="Box"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm{turn}><a:off x="0" y="0"/><a:ext cx="1219200" cy="571500"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln></xdr:spPr><xdr:txBody><a:bodyPr {body}/><a:p><a:r><a:t>{text}</a:t></a:r></a:p></xdr:txBody></xdr:sp><xdr:clientData/></xdr:twoCellAnchor>""";

    /// <summary>How often a whole conversion asks for the limits of its run, counted where it samples the memory.</summary>
    private static int Checkpoints(
        string sheet,
        string styles = Fonts + OneFormat,
        string names = "",
        string? drawing = null,
        ConvertOptions? options = null,
        byte[]? picture = null)
    {
        using var folder = new OutputDirectory();
        string path = folder.PathTo("input.xlsx");
        File.WriteAllBytes(path, Package(sheet, styles, names, drawing, picture, strings: null));

        int asked = 0;
        ResourceLimits limits = ResourceLimits.Defaults with { MaxMemoryBytes = 4L << 30 };
        using ResourceGovernor governor = OutputFixtures.Governor(
            new FakeTimeProvider(),
            limits,
            () =>
            {
                asked++;
                return 0L;
            },
            static () => { });

        Governed(path, folder, options ?? ConversionRun.Options(), limits, governor).Failure.ShouldBeNull();
        return asked;
    }

    /// <summary>A whole conversion into a folder, under a governor that the test keeps in its hands.</summary>
    private static ConversionOutcome Governed(
        string path, OutputDirectory folder, ConvertOptions options, ResourceLimits limits, ResourceGovernor governor)
    {
        ConversionRequest request = ConversionRun.Request(path, options) with { Limits = limits };
        var report = new ReportBuilder(EngineWarnings.Messages);
        ReportEnvelope envelope = OutputFixtures.Envelope();
        var context = new ConversionContext(request, envelope, report, governor);
        ConversionDestination destination = options.Format == OutputFormat.Png || options.SplitSheets
            ? ConversionDestination.ToDirectory(folder.FullPath)
            : ConversionDestination.ToFile(folder.PathTo(ConversionRun.DocumentName), irPath: null);

        return OutputProtocol.Run(
            report,
            envelope,
            outputs => WorkbookConversion.ForFile(path, destination, RecalcEngineSources.None)(context, outputs),
            static _ => { },
            governor);
    }

    /// <summary>Converts a workbook of one sheet that is written here, under a minute and four gigabytes.</summary>
    /// <param name="sheet">What the sheet's part holds.</param>
    /// <param name="styles">What the styles part holds.</param>
    /// <param name="names">What stands after the sheets in the workbook part.</param>
    /// <param name="drawing">What the drawing <c>rId1</c> of the sheet holds, or null for none.</param>
    /// <param name="emitIr">Whether the display list is written, too.</param>
    /// <param name="picture">The PNG that is <c>rId1</c> of the drawing, or null for none.</param>
    /// <param name="limits">The other limits, or null for the default ones.</param>
    /// <param name="deadline">How long it may take, or null for a minute.</param>
    /// <param name="strings">What the shared strings hold, or null for no such part.</param>
    /// <returns>The run.</returns>
    internal static ConversionRunResult Convert(
        string sheet,
        string styles = Fonts + OneFormat,
        string names = "",
        string? drawing = null,
        bool emitIr = false,
        byte[]? picture = null,
        ResourceLimits? limits = null,
        TimeSpan? deadline = null,
        string? strings = null)
    {
        using var input = new OutputDirectory();
        string path = input.PathTo("input.xlsx");
        File.WriteAllBytes(path, Package(sheet, styles, names, drawing, picture, strings));
        return new ConversionRunResult(
            path: path,
            emitIr: emitIr,
            limits: (limits ?? ResourceLimits.Defaults) with
            {
                Timeout = deadline ?? TimeSpan.FromMinutes(1),
                MaxMemoryBytes = 4L << 30,
            });
    }

    private static byte[] Package(string sheet, string styles, string names, string? drawing, byte[]? picture, string? strings)
    {
        const string main = OoxmlNamespaces.SpreadsheetMl;
        const string office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string package = "http://schemas.openxmlformats.org/package/2006/";
        const string type = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

        string shared = strings is null
            ? string.Empty
            : $"""<Relationship Id="rId3" Type="{office}/sharedStrings" Target="sharedStrings.xml"/>""";

        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            Part("[Content_Types].xml",
                $"""<Types xmlns="{package}content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="png" ContentType="image/png"/><Override PartName="/xl/workbook.xml" ContentType="{type}sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="{type}worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="{type}styles+xml"/><Override PartName="/xl/sharedStrings.xml" ContentType="{type}sharedStrings+xml"/><Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/></Types>""");
            Part("_rels/.rels",
                $"""<Relationships xmlns="{package}relationships"><Relationship Id="rId1" Type="{office}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Part("xl/workbook.xml",
                $"""<workbook xmlns="{main}" xmlns:r="{office}"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>{names}</workbook>""");
            Part("xl/_rels/workbook.xml.rels",
                $"""<Relationships xmlns="{package}relationships"><Relationship Id="rId1" Type="{office}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{office}/styles" Target="styles.xml"/>{shared}</Relationships>""");
            Part("xl/worksheets/sheet1.xml", $"""<worksheet xmlns="{main}" xmlns:r="{office}">{sheet}</worksheet>""");
            Part("xl/styles.xml", $"""<styleSheet xmlns="{main}">{styles}</styleSheet>""");
            if (strings is not null)
            {
                Part("xl/sharedStrings.xml", $"""<sst xmlns="{main}">{strings}</sst>""");
            }

            if (drawing is not null)
            {
                Part("xl/worksheets/_rels/sheet1.xml.rels",
                    $"""<Relationships xmlns="{package}relationships"><Relationship Id="rId1" Type="{office}/drawing" Target="../drawings/drawing1.xml"/></Relationships>""");
                Part("xl/drawings/drawing1.xml",
                    $"""<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="{office}">{drawing}</xdr:wsDr>""");
            }

            if (picture is not null)
            {
                Part("xl/drawings/_rels/drawing1.xml.rels",
                    $"""<Relationships xmlns="{package}relationships"><Relationship Id="rId1" Type="{office}/image" Target="../media/image1.png"/></Relationships>""");
                Bytes("xl/media/image1.png", picture);
            }

            void Part(string name, string xml) => Bytes(name, Encoding.UTF8.GetBytes(xml));

            // Stored, because what repeats one line a million times would meet the ratio guard first.
            void Bytes(string name, byte[] content)
            {
                using Stream part = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                part.Write(content);
            }
        }

        return bytes.ToArray();
    }

    private static string Repeat(string piece, int times)
    {
        var text = new StringBuilder(piece.Length * times);
        for (int at = 0; at < times; at++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{(piece.Contains("{0}", StringComparison.Ordinal) ? string.Format(CultureInfo.InvariantCulture, piece, at + 200) : piece)}");
        }

        return text.ToString();
    }

    private static string Column(int number)
    {
        string name = string.Empty;
        for (int rest = number; rest > 0; rest = (rest - 1) / 26)
        {
            name = (char)('A' + ((rest - 1) % 26)) + name;
        }

        return name;
    }
}
