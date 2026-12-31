using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/STY/table-style-…</c>: what the style of its table gives a cell, its fill, its lines and its text, is
/// what Excel's own PDF export shows of the same workbook (FS-01 §6.9).
/// </summary>
public sealed class TableStyleFixtureTests
{
    /// <summary>
    /// How much a channel of a colour may differ: Excel tints a colour of the theme in whole numbers, and comes out up
    /// to this far beside FS-01 §6.7.2.
    /// </summary>
    private const int Tinted = 3;

    /// <summary>How many fonts the workbook of <c>STY/table-style-normal</c> has.</summary>
    private const int FontsOfNormal = 4;

    private static readonly byte[] NormalFixture =
        File.ReadAllBytes(RepoPaths.FixtureFile("STY/table-style-normal", "input.xlsx"));

    private static readonly Dictionary<string, Lazy<(ILookup<string, ExcelPages.Page> Ours, ILookup<string, ExcelPages.Page> Excels)>> Pages =
        new[]
            {
                "STY/table-style-parts",
                "STY/table-style-own",
                "STY/table-style-lines",
                "STY/table-style-built-in",
                "STY/table-style-normal",
                "STY/table-style-filled",
                "STY/table-style-first-font",
                "STY/table-style-no-theme",
            }
            .ToDictionary(
                static fixture => fixture,
                static fixture => new Lazy<(ILookup<string, ExcelPages.Page> Ours, ILookup<string, ExcelPages.Page> Excels)>(
                    () => (ExcelPages.Ours(fixture), ExcelPages.Excels(fixture))));

    /// <summary>Every sheet of the workbooks.</summary>
    public static TheoryData<string, string> Sheets
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (string fixture in Pages.Keys)
            {
                foreach (IGrouping<string, ExcelPages.Page> sheet in ExcelPages.Excels(fixture))
                {
                    data.Add(fixture, sheet.Key);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_page_shows_the_fills_the_lines_and_the_texts_that_Excels_shows(string fixture, string sheet)
    {
        (ILookup<string, ExcelPages.Page> ours, ILookup<string, ExcelPages.Page> excels) = Pages[fixture].Value;

        // Of two lines that meet Excel draws the stronger one through, and this engine the upright one (FS-03 §9.3).
        // And the end of a thick line that reaches over the edge of its page is a speck of one pixel on Excel's next one.
        IEnumerable<ExcelPages.Page> clean = excels[sheet].Select(static page => page with
        {
            Painted = [.. page.Painted.Where(static rect => rect.Width > 1 || rect.Height > 20)],
        });
        ExcelPages.ShouldBeAlike(ours[sheet], clean, sheet, Tinted, corners: false);
        ExcelPages.TextsShouldBeAlike(ours[sheet], excels[sheet], sheet, Tinted);
    }

    /// <summary>
    /// A cell outside the table whose row, column or own <c>@s</c> names a cell format that the workbook does not have
    /// looks the same whatever the number: also with the first one behind the file's own thirteen, the one that a format
    /// made for a table's cell would take next. The formats are the workbook's, so a sheet without a table (here
    /// <c>Again</c>, which loses its own) is asked too.
    /// </summary>
    /// <remarks>
    /// Excel 16.0.20625 opens the workbook where a row has such a number, and prints the text as without it; it refuses
    /// the two others (measured 2026-12-31).
    /// </remarks>
    [Theory]
    [InlineData("Normal", "first of 0", """<row r="3"><c r="A3" s="0" """, """<row r="3" s="{0}" customFormat="1"><c r="A3" """)]
    [InlineData("Normal", "first of 0", """<c r="A3" s="0" """, """<c r="A3" s="{0}" """)]
    [InlineData("Again", "format 0", """<c r="A3" """, """<c r="A3" s="{0}" """)]
    [InlineData(
        "Normal",
        "in column D",
        """</cols><sheetData>""",
        """<col min="4" max="4" width="24" style="{0}" customWidth="1"/></cols><sheetData><row r="1"><c r="D1" t="inlineStr"><is><t>in column D</t></is></c></row>""")]
    public void A_cell_format_that_the_workbook_does_not_have_is_none_that_a_tables_style_makes(
        string sheet,
        string text,
        string written,
        string beyond)
    {
        ExcelPages.Written next = TextOutside(13);
        ExcelPages.Written far = TextOutside(1000);

        next.ShouldBe(far);

        ExcelPages.Written TextOutside(int format)
        {
            (string From, string To) index = (
                written,
                beyond.Replace("{0}", format.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
            byte[] workbook = sheet == "Normal"
                ? Changed(NormalFixture, "xl/worksheets/sheet1.xml", index)
                : Changed(
                    NormalFixture,
                    "xl/worksheets/sheet2.xml",
                    index,
                    ("""<tableParts count="1"><tablePart r:id="rId1"/></tableParts>""", string.Empty));
            return Single(workbook, sheet, text);
        }
    }

    /// <summary>
    /// The same for the font of a cell format: the report says of one that the workbook does not have that the default
    /// was used (W2011), also of the first one behind the file's own.
    /// </summary>
    /// <remarks>Excel refuses such a workbook (measured 2026-12-30), so there is no page of its own to be like.</remarks>
    [Fact]
    public void A_font_that_the_workbook_does_not_have_is_none_that_a_tables_style_makes()
    {
        TextOutside(FontsOfNormal).ShouldBe(TextOutside(1000));

        static ExcelPages.Written TextOutside(int font)
        {
            byte[] workbook = Changed(
                Changed(NormalFixture, "xl/worksheets/sheet1.xml", ("""<c r="A3" s="0" """, """<c r="A3" s="13" """)),
                "xl/styles.xml",
                ("</cellXfs>", string.Create(CultureInfo.InvariantCulture, $"<xf fontId=\"{font}\" xfId=\"0\"/></cellXfs>")));
            return Single(workbook, "Normal", "first of 0");
        }
    }

    [Fact]
    public void Every_sheet_of_the_workbooks_is_asked()
    {
        foreach ((string fixture, Lazy<(ILookup<string, ExcelPages.Page> Ours, ILookup<string, ExcelPages.Page> Excels)> pages) in Pages)
        {
            pages.Value.Ours.Select(static sheet => sheet.Key)
                .ShouldBe(pages.Value.Excels.Select(static sheet => sheet.Key), fixture);
        }
    }

    /// <summary>The one text of a sheet that says this.</summary>
    private static ExcelPages.Written Single(byte[] workbook, string sheet, string text) => ExcelPages.Ours(workbook)[sheet]
        .SelectMany(static page => page.Texts)
        .Single(one => one.Text == text);

    /// <summary>A workbook with some places of one part written otherwise.</summary>
    private static byte[] Changed(byte[] container, string part, params (string From, string To)[] places)
    {
        using var workbook = new MemoryStream();
        workbook.Write(container);
        using (var archive = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry(part).ShouldNotBeNull();
            string text;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                text = reader.ReadToEnd();
            }

            foreach ((string from, string to) in places)
            {
                text.ShouldContain(from);
                text = text.Replace(from, to, StringComparison.Ordinal);
            }

            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry(part).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write(text);
        }

        return workbook.ToArray();
    }
}
