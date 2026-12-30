using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir.Tests;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Engine.Tests;

/// <summary>
/// Whole conversions with fonts a user brings along: an <c>.otf</c> font drawn, turned and embedded; a
/// damaged font that costs a warning; text no font has the letters for, which can still be copied; and
/// the PDF/A documents of these cases, for the checker that runs over <c>artifacts/pdf-a2b</c>.
/// </summary>
public sealed class UserFontConversionTests
{
    /// <summary>Thai, a Han character and a sign: three characters no bundled face has, in one cell.</summary>
    private const string Uncovered = "ส漢⌘";

    [Fact]
    public void An_otf_font_is_drawn_turned_and_embedded_without_a_word_of_loss()
    {
        using var folder = new OutputDirectory();
        using ConversionRunResult run = Convert(folder, OutputFormat.Pdf, CffFace.Font());

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Features.ShouldNotContain(static entry =>
            entry.Status == FeatureStatus.Unsupported && entry.Id == Features.F_LAY_Rotation);
        run.Report.Fonts.Missing.ShouldBeEmpty();

        var file = new PdfFile(run.Pdf);
        PdfObject otf = PdfFontObjects.Type0Fonts(file).First(static font =>
            PdfFontObjects.NameValue(font, "/BaseFont").EndsWith("+Rendlio#20Cff", StringComparison.Ordinal));
        PdfObject cidFont = PdfFontObjects.Descendant(file, otf);
        PdfObject descriptor = PdfFontObjects.Referenced(file, cidFont, "/FontDescriptor");

        cidFont.Name("/Subtype").ShouldBe("CIDFontType0");
        PdfFontObjects.ArrayText(descriptor, "/FontBBox").ShouldBe("[20 0 680 750]");
        PdfFontObjects.Integer(descriptor, "/StemV").ShouldBe(CffFace.Stem);
        PdfFontObjects.Referenced(file, descriptor, "/FontFile3").Name("/Subtype").ShouldBe("OpenType");

        // The angled cell is a filled path, whose l is a leaning stem of the font's own outline.
        Content(run).ShouldContain("\nf\n");
    }

    [Fact]
    public void Text_without_glyphs_can_be_copied_from_the_pdf_and_from_the_pdfa()
    {
        foreach (OutputFormat format in new[] { OutputFormat.Pdf, OutputFormat.PdfA })
        {
            using var folder = new OutputDirectory();
            using ConversionRunResult run = Convert(folder, format, CffFace.Font());

            // A run for each script, and each says what it stands for. No other run on the page does.
            string stated = string.Concat(Regex.Matches(Content(run), "/ActualText<FEFF([0-9A-F]*)>")
                .Select(static match => Encoding.BigEndianUnicode.GetString(System.Convert.FromHexString(match.Groups[1].Value))));
            stated.ShouldBe(Uncovered, format.ToString());
        }
    }

    [Fact]
    public void A_damaged_font_costs_a_warning_and_not_the_document()
    {
        // The last glyph divides by zero. No cell uses it, and before RE-854 the file was found out only
        // where the PDF was written.
        byte[] damaged = CffFace.Font(CffFace.Table(
            [.. CffFace.Charstrings[..^1], [.. CffFace.N(1, 0), 12, 12, CffFace.Endchar]]));

        using var folder = new OutputDirectory();
        using ConversionRunResult run = Convert(folder, OutputFormat.Pdf, damaged);

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Warnings.Single(static warning => warning.Code == TextWarnings.FontFileUnreadable)
            .Message.ShouldBe("Font file 'face.otf' in fonts directory could not be read; ignored.");
        run.Report.Fonts.Missing.ShouldBe([CffFace.Family]);
    }

    [Fact]
    public void The_documents_the_pdfa_checker_validates_are_written()
    {
        // tools/verapdf-gate takes every *.pdf below artifacts/pdf-a2b. A folder of their own, because
        // the other suites empty theirs. The two synthetic styles are here for text render mode 2 and a
        // sheared text matrix, which no other PDF/A document carries (RE-1201).
        string framework = Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        string directory = Path.Combine(RepoPaths.Root, "artifacts", "pdf-a2b", "fonts-" + framework);
        Directory.CreateDirectory(directory);

        using var folder = new OutputDirectory();
        using (ConversionRunResult run = Convert(folder, OutputFormat.PdfA, CffFace.Font()))
        {
            File.WriteAllBytes(Path.Combine(directory, "otf-font.pdf"), run.Pdf);
        }

        foreach (string style in new[] { "synthetic-bold", "synthetic-oblique" })
        {
            string fixture = RepoPaths.Fixture("TXT/" + style);
            using ConversionRunResult run = ConversionRun.Run(
                ConversionRun.Options(format: OutputFormat.PdfA) with { FontsDirs = [Path.Combine(fixture, "fonts")] },
                path: Path.Combine(fixture, "input.xlsx"));
            run.Outcome.Failure.ShouldBeNull();
            File.WriteAllBytes(Path.Combine(directory, style + ".pdf"), run.Pdf);
        }

        Directory.GetFiles(directory, "*.pdf").Length.ShouldBe(3);
    }

    /// <summary>
    /// One sheet: the font upright, turned by 45 degrees, bold (which it does not have), and a Calibri
    /// cell with characters nobody has.
    /// </summary>
    private static ConversionRunResult Convert(OutputDirectory folder, OutputFormat format, byte[] font)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
        const string types = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

        string fonts = Path.Combine(folder.FullPath, "fonts");
        Directory.CreateDirectory(fonts);
        File.WriteAllBytes(Path.Combine(fonts, "face.otf"), font);

        string workbook = folder.PathTo("input.xlsx");
        File.WriteAllBytes(workbook, ZipBuilder.Build(
            ZipEntrySpec.Text("[Content_Types].xml", head + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + $"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{types}sheet.main+xml\"/>"
                + $"<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"{types}worksheet+xml\"/>"
                + $"<Override PartName=\"/xl/styles.xml\" ContentType=\"{types}styles+xml\"/></Types>"),
            ZipEntrySpec.Text("_rels/.rels", head + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + $"<Relationship Id=\"rId1\" Type=\"{relationships}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"),
            ZipEntrySpec.Text("xl/workbook.xml", head + $"<workbook xmlns=\"{main}\" xmlns:r=\"{relationships}\">"
                + "<sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>"),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", head + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + $"<Relationship Id=\"rId1\" Type=\"{relationships}/worksheet\" Target=\"worksheets/sheet1.xml\"/>"
                + $"<Relationship Id=\"rId2\" Type=\"{relationships}/styles\" Target=\"styles.xml\"/></Relationships>"),
            ZipEntrySpec.Text("xl/styles.xml", head + $"<styleSheet xmlns=\"{main}\"><fonts count=\"3\">"
                + "<font><sz val=\"11\"/><name val=\"Calibri\"/></font>"
                + $"<font><sz val=\"20\"/><name val=\"{CffFace.Family}\"/></font>"
                + $"<font><b/><sz val=\"20\"/><name val=\"{CffFace.Family}\"/></font></fonts>"
                + "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>"
                + "<borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"4\"><xf/>"
                + "<xf fontId=\"1\" applyFont=\"1\"/>"
                + "<xf fontId=\"1\" applyFont=\"1\" applyAlignment=\"1\"><alignment textRotation=\"45\"/></xf>"
                + "<xf fontId=\"2\" applyFont=\"1\"/></cellXfs></styleSheet>"),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", head + $"<worksheet xmlns=\"{main}\"><sheetData>"
                + Row(1, 1, "HAl") + Row(2, 2, "HAl") + Row(3, 3, "HAl") + Row(4, 0, Uncovered) + "</sheetData></worksheet>")));

        return ConversionRun.Run(ConversionRun.Options(format: format) with { FontsDirs = [fonts] }, path: workbook);

        static string Row(int row, int style, string text) =>
            $"<row r=\"{row}\"><c r=\"A{row}\" s=\"{style}\" t=\"inlineStr\"><is><t>{text}</t></is></c></row>";
    }

    /// <summary>The operators of all pages.</summary>
    private static string Content(ConversionRunResult run)
    {
        var file = new PdfFile(run.Pdf);
        return string.Concat(PdfStreams.PageContents(file)
            .Select(stream => PdfStreams.InflateToText(PdfStreams.StreamBytes(file, stream))));
    }
}
