using Rendlio.Ir;

namespace Rendlio.Engine.Tests;

/// <summary>
/// What the page shows of a cell that the file holds without a format number, <c>&lt;c r="F25"/&gt;</c>, in
/// a row or a column with a format of its own: the workbook's first format and nothing of theirs
/// (FS-01 §6.2). Excel writes such cells itself, mostly in pivot tables.
/// </summary>
/// <remarks>
/// Excel 16.0.20625 printed <c>STY/rowcol-precedence</c> on 2026-12-31, and sheets with empty cells, numbers,
/// texts and formulas like the ones here. Which format number a cell has is <c>Rendlio.Ooxml.Tests</c>'
/// subject; here it is what a reader of the page sees.
/// </remarks>
public sealed class UnnumberedCellConversionTests
{
    private const string Paper = "ffffff";
    private const string Own = "ffc0c0";
    private const string OfTheRow = "c0ffc0";
    private const string OfTheColumn = "c0c0ff";

    /// <summary>The kinds of cell, each with the format number or the nothing in front of its content.</summary>
    private static readonly (string Before, string After, string Shown)[] Kinds =
    [
        ("<c r=\"B{0}\"", " t=\"inlineStr\"><is><t>Dealers</t></is></c>", "Dealers"),
        ("<c r=\"B{0}\"", "><v>42</v></c>", "42"),
        ("<c r=\"B{0}\"", "><f>40+3</f><v>43</v></c>", "43"),
    ];

    [Fact]
    public void Only_the_places_without_a_cell_show_the_fill_of_their_row_or_column()
    {
        using ConversionRunResult run = ConversionRun.Run(
            emitIr: true, path: Path.Combine(RepoPaths.Fixture("STY/rowcol-precedence"), "input.xlsx"));
        IrPage page = Read(run).Pages.ShouldHaveSingleItem();

        IrTextOp[] texts = [.. page.Ops.OfType<IrTextOp>()];
        texts.Where(static text => text.Unicode == "CELL1.5").ShouldHaveSingleItem();
        texts.Count(static text => text.Unicode == "1.5").ShouldBe(6, "B1, C1, A2, A3, G3 and A4");
        foreach (IrTextOp text in texts)
        {
            FillUnder(page, text).ShouldBe(text.Unicode == "CELL1.5" ? Own : Paper, $"at {text.XPt}, {text.YBaselinePt}");
        }

        // And beside the cells both formats are on the page.
        string[] fills = [.. page.Ops.OfType<IrFillRectOp>().Select(static fill => Colour(fill.Rgba)).Distinct()];
        fills.ShouldBe([Paper, Own, OfTheRow, OfTheColumn], ignoreOrder: true);
    }

    [Theory]
    [InlineData("<cols><col min=\"2\" max=\"2\" width=\"12\" customWidth=\"1\" style=\"1\"/></cols>", "")]
    [InlineData("", " s=\"1\" customFormat=\"1\"")]
    [InlineData("<cols><col min=\"1\" max=\"16384\" width=\"12\" customWidth=\"1\" style=\"1\"/></cols>", " s=\"1\" customFormat=\"1\"")]
    public void A_cell_without_a_number_prints_in_the_first_font_whatever_it_holds(string cols, string row)
    {
        foreach ((string number, (string Family, int Weight, double Size) font) in
            (ReadOnlySpan<(string, (string, int, double))>)
            [
                (string.Empty, ("Carlito", 400, 11)),
                (" s=\"0\"", ("Carlito", 400, 11)),
                (" s=\"1\"", ("Liberation Sans", 700, 9)),
            ])
        {
            string rows = string.Concat(Kinds.Select((kind, at) =>
                $"<row r=\"{at + 1}\"{row}>{kind.Before.Replace("{0}", $"{at + 1}", StringComparison.Ordinal)}{number}{kind.After}</row>"));
            using var scratch = new OutputDirectory();
            using ConversionRunResult run = Convert(scratch, cols, rows);
            DocumentIr ir = Read(run);

            IrTextOp[] texts = [.. ir.Pages.ShouldHaveSingleItem().Ops.OfType<IrTextOp>()];
            texts.Select(static text => text.Unicode).ShouldBe(Kinds.Select(static kind => kind.Shown), $"cells with '{number}'");
            foreach (IrTextOp text in texts)
            {
                IrFont used = ir.Fonts.Single(one => one.Id == text.FontId);
                (used.Family, used.Weight, text.SizePt).ShouldBe(font, $"{text.Unicode} with '{number}'");
            }
        }
    }

    [Theory]
    [InlineData("", " s=\"1\" customFormat=\"1\"")]
    [InlineData("<cols><col min=\"1\" max=\"16384\" width=\"12\" customWidth=\"1\" style=\"1\"/></cols>", "")]
    public void An_empty_cell_without_a_number_makes_its_row_as_high_as_the_first_font(string cols, string row)
    {
        // Every row is in 9 pt. The second one holds an empty cell too: without a number, or with one of
        // the two written out. The text below tells how high it is.
        double Third(string between)
        {
            using var scratch = new OutputDirectory();
            using ConversionRunResult run = Convert(
                scratch,
                cols,
                Row(1, string.Empty) + Row(2, between) + Row(3, string.Empty));
            IrTextOp[] texts = [.. Read(run).Pages.ShouldHaveSingleItem().Ops.OfType<IrTextOp>()];
            texts.Length.ShouldBe(3);
            return texts[2].YBaselinePt;
        }

        string Row(int number, string more) =>
            $"<row r=\"{number}\"{row}><c r=\"A{number}\" s=\"1\"><v>{number}</v></c>{more}</row>";

        double absent = Third(string.Empty);
        Third("<c r=\"C2\" s=\"1\"/>").ShouldBe(absent);
        Third("<c r=\"C2\" s=\"0\"/>").ShouldBeGreaterThan(absent + 1);
        Third("<c r=\"C2\"/>").ShouldBe(Third("<c r=\"C2\" s=\"0\"/>"));
    }

    private static DocumentIr Read(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));

    /// <summary>The colour last painted under the first letter of a text.</summary>
    private static string FillUnder(IrPage page, IrTextOp text) =>
        page.Ops.TakeWhile(op => !ReferenceEquals(op, text)).OfType<IrFillRectOp>()
            .Where(fill => fill.Rect.X <= text.XPt + 1 && text.XPt + 1 <= fill.Rect.X + fill.Rect.W
                && fill.Rect.Y <= text.YBaselinePt - 2 && text.YBaselinePt - 2 <= fill.Rect.Y + fill.Rect.H)
            .Select(static fill => Colour(fill.Rgba))
            .Last();

    private static string Colour(uint rgba) => $"{rgba >> 8:x6}";

    /// <summary>One sheet with two formats: 0 is Calibri 11, 1 is Arial 9 bold.</summary>
    private static ConversionRunResult Convert(OutputDirectory folder, string cols, string rows)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string packages = "http://schemas.openxmlformats.org/package/2006";
        const string types = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

        string workbook = folder.PathTo("input.xlsx");
        File.WriteAllBytes(workbook, ZipBuilder.Build(
            ZipEntrySpec.Text("[Content_Types].xml", $"<Types xmlns=\"{packages}/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + $"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{types}sheet.main+xml\"/>"
                + $"<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"{types}worksheet+xml\"/>"
                + $"<Override PartName=\"/xl/styles.xml\" ContentType=\"{types}styles+xml\"/></Types>"),
            ZipEntrySpec.Text("_rels/.rels", $"<Relationships xmlns=\"{packages}/relationships\">"
                + $"<Relationship Id=\"rId1\" Type=\"{relationships}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"),
            ZipEntrySpec.Text("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{relationships}\">"
                + "<sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>"),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{packages}/relationships\">"
                + $"<Relationship Id=\"rId1\" Type=\"{relationships}/worksheet\" Target=\"worksheets/sheet1.xml\"/>"
                + $"<Relationship Id=\"rId2\" Type=\"{relationships}/styles\" Target=\"styles.xml\"/></Relationships>"),
            ZipEntrySpec.Text("xl/styles.xml", $"<styleSheet xmlns=\"{main}\">"
                + "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"9\"/><name val=\"Arial\"/></font></fonts>"
                + "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>"
                + "<borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs>"
                + "<cellXfs count=\"2\"><xf/><xf fontId=\"1\" applyFont=\"1\"/></cellXfs></styleSheet>"),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{main}\">"
                + "<sheetViews><sheetView workbookViewId=\"0\"/></sheetViews>"
                + $"<sheetFormatPr defaultRowHeight=\"15\"/>{cols}<sheetData>{rows}</sheetData></worksheet>")));

        return ConversionRun.Run(emitIr: true, path: workbook);
    }
}
