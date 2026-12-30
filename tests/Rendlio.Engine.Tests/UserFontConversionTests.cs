using System.Globalization;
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
            MatchCollection spans = Regex.Matches(
                Content(run), "/ActualText<FEFF([0-9A-F]*)>>> BDC\n(.*?)\nEMC", RegexOptions.Singleline);
            string.Concat(spans.Select(static span => Encoding.BigEndianUnicode.GetString(System.Convert.FromHexString(span.Groups[1].Value))))
                .ShouldBe(Uncovered, format.ToString());

            // A reader hangs that text on a shown glyph with ink and gives nothing for a path (measured with
            // pdfium, MuPDF and Xpdf). In PDF/A the boxes are paths, and glyph 0 may not be shown.
            foreach (Match span in spans)
            {
                PdfStreams.GlyphCodes(span.Groups[2].Value).Distinct().ShouldHaveSingleItem()
                    .ShouldBe(format == OutputFormat.Pdf ? "0000" : InkOf(run), format.ToString());
            }
        }

        // The Carlito that draws the boxes draws nothing else here, so its part of the font holds glyph 0
        // and one other with ink.
        static string InkOf(ConversionRunResult run)
        {
            var file = new PdfFile(run.Pdf);
            PdfObject carlito = PdfFontObjects.Type0Fonts(file).Single(static font =>
                PdfFontObjects.NameValue(font, "/BaseFont").EndsWith("+Carlito", StringComparison.Ordinal));
            Match kept = Regex.Match(PdfFontObjects.Descendant(file, carlito).Body, @"/W\s*\[\s*0\s*\[[\d.]+\]\s*(\d+)\s*\[[\d.]+\]\s*\]");
            kept.Success.ShouldBeTrue(PdfFontObjects.Descendant(file, carlito).Body);
            return int.Parse(kept.Groups[1].Value, CultureInfo.InvariantCulture).ToString("X4", CultureInfo.InvariantCulture);
        }
    }

    [Fact]
    public void A_reader_that_does_not_know_ActualText_gets_a_blank_for_the_box_and_never_a_digit()
    {
        // No bundled font has the wide yen sign. pdf.js, pypdf and pdfminer read codes and nothing else, so
        // the glyph nobody sees must not be one with a text: with the 0 of the same amount it was "02500".
        using var folder = new OutputDirectory();
        using ConversionRunResult run = Convert(folder, OutputFormat.PdfA, CffFace.Font(), "￥2500");

        var file = new PdfFile(run.Pdf);
        PdfObject carlito = PdfFontObjects.Type0Fonts(file).Single(static font =>
            PdfFontObjects.NameValue(font, "/BaseFont").EndsWith("+Carlito", StringComparison.Ordinal));
        string cmap = PdfStreams.InflateToText(PdfStreams.StreamBytes(file, PdfFontObjects.Referenced(file, carlito, "/ToUnicode")));
        var texts = Regex.Matches(cmap[cmap.IndexOf("beginbfchar", StringComparison.Ordinal)..], "^<([0-9A-F]{4})> <([0-9A-F]+)>$", RegexOptions.Multiline)
            .ToDictionary(static entry => entry.Groups[1].Value, static entry => Encoding.BigEndianUnicode.GetString(System.Convert.FromHexString(entry.Groups[2].Value)));

        Match amount = Regex.Match(Content(run), "/ActualText<FEFFFFE5>>> BDC\n(.*?)\nEMC\n(.*?)\nET", RegexOptions.Singleline);
        string silent = PdfStreams.GlyphCodes(amount.Groups[1].Value).ShouldHaveSingleItem();
        IReadOnlyList<string> shown = PdfStreams.GlyphCodes(amount.Groups[2].Value);

        string.Concat(shown.Select(code => texts[code])).ShouldBe("2500");
        texts[silent].ShouldBe(" ");
        shown.ShouldNotContain(silent);
    }

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    [InlineData(OutputFormat.Png)]
    public void A_character_map_that_points_past_the_font_costs_neither_the_document_nor_the_font(OutputFormat format)
    {
        // The A of every cell, upright, turned and bold, is glyph 40000 of a font with nine.
        byte[] face = CffFace.Font(capitalA: 40_000);

        using var folder = new OutputDirectory();
        using ConversionRunResult run = Convert(folder, format, face);

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Report.Warnings.ShouldNotContain(static warning => warning.Code == TextWarnings.FontFileUnreadable);
        run.Report.Warnings.Single(static warning => warning.Code == TextWarnings.CharactersFromAnotherFont)
            .Message.ShouldBe($"Some characters are not in the font used for '{CffFace.Family}'; they are drawn with 'Carlito'.");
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
    private static ConversionRunResult Convert(
        OutputDirectory folder, OutputFormat format, byte[] font, string calibri = Uncovered)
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
                + Row(1, 1, "HAl") + Row(2, 2, "HAl") + Row(3, 3, "HAl") + Row(4, 0, calibri) + "</sheetData></worksheet>")));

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
