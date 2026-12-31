using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Six workbooks against Excel's own PDF export of the same files (<c>spec/fixtures/STY/workbook-themes</c>): the
/// theme of a workbook (FS-01 §6.7.3), its first font where the file leaves something out (§6.4), and what the
/// height of its rows (FS-03 §2.1) and its header (§11.4) take from the two.
/// </summary>
public sealed class WorkbookThemesFixtureTests
{
    private const string Fixture = "STY/workbook-themes";

    /// <summary>The names of the fixture's workbooks, which are the keys of <c>excel.json</c>.</summary>
    public static TheoryData<string> Workbooks => ["input", "no-styles", "version-2007", "version-2013", "part", "first-font"];

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void Every_word_is_in_Excels_colour_on_Excels_fill(string workbook)
    {
        (IrPage page, _) = Layout(workbook);

        // In the order they are painted in: the header from left to right, then the cells from the top. Word by
        // word, because a line under a part of a text divides it here and not in Excel's PDF.
        List<IrFillRectOp> fills = [];
        List<string> ours = [];
        foreach (IrOp op in page.Ops)
        {
            switch (op)
            {
                case IrFillRectOp fill when fill.Rect.H > 5.0 && fill.Rect.W < page.WidthPt:
                    fills.Add(fill);
                    break;
                case IrTextOp text:
                    IrFillRectOp? under = fills.FindLast(fill =>
                        fill.Rect.X <= text.XPt && text.XPt <= fill.Rect.X + fill.Rect.W
                        && fill.Rect.Y <= text.YBaselinePt && text.YBaselinePt <= fill.Rect.Y + fill.Rect.H);
                    ours.AddRange(Words(text.Unicode, Hex(text.Rgba), under is null ? null : Hex(under.Rgba)));
                    break;
            }
        }

        ours.ShouldBe(Excel(workbook).SelectMany(static text => Words(text.Text, text.Colour, text.Fill)));
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void Every_row_of_the_first_font_is_as_high_as_in_Excel(string workbook)
    {
        // The place of a baseline in its row is another rule's; that of one row against the next is the height.
        (IrPage page, _) = Layout(workbook);

        int[] ours = [.. page.Ops.OfType<IrTextOp>().Where(static op => op.Unicode.StartsWith("Row ", StringComparison.Ordinal))
            .Select(static op => (int)Math.Round(op.YBaselinePt / 0.12))];
        int[] excel = [.. Excel(workbook).Where(static text => text.Text.StartsWith("Row ", StringComparison.Ordinal))
            .Select(static text => text.Baseline)];

        excel.Length.ShouldBe(5);
        ours.Select(at => at - ours[0]).ShouldBe(excel.Select(at => at - excel[0]));
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void The_fonts_that_are_asked_for_are_those_of_Excels_page(string workbook)
    {
        // None of them is bundled, so each one that a text asks for is in the report, by the name it was asked by.
        (_, CompatibilityReport report) = Layout(workbook);

        report.Fonts.Substitutions.Select(static font => font.Requested).Distinct()
            .ShouldBe(Excel(workbook).Select(static text => text.Font).Distinct(), ignoreOrder: true);
    }

    private static string Hex(uint rgba) => (rgba >> 8).ToString("X6", System.Globalization.CultureInfo.InvariantCulture);

    private static IEnumerable<string> Words(string text, string colour, string? fill) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => $"{word} {colour} on {fill ?? "paper"}");

    /// <summary>Excel's texts, in the order of its page.</summary>
    private static List<(string Text, int Baseline, string Font, string Colour, string? Fill)> Excel(string workbook)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.FixtureFile(Fixture, "excel.json")));
        return [.. answers.RootElement.GetProperty("workbooks").GetProperty(workbook).EnumerateArray().Select(static text =>
            (text[0].GetString()!, text[1].GetInt32(), text[2].GetString()!, text[4].GetString()!, text[5].GetString()))];
    }

    private static (IrPage Page, CompatibilityReport Report) Layout(string workbook)
    {
        byte[] container = File.ReadAllBytes(RepoPaths.FixtureFile(Fixture, workbook + ".xlsx"));
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, container, text) with
        {
            Theme = parse.Theme,
            NormalFace = text.Fonts.Resolve(NormalFont.KeyOf(parse.Styles), ReportLocation.ForObject(null, "xl/styles.xml")),
            NormalSizePt = NormalFont.SizePtOf(parse.Styles),
        };
        LayoutResult result = new LayoutEngine(inputs).Layout(
            parse.Workbook,
            LayoutEngineRun.Options,
            report);
        return (result.Ir.Pages.ShouldHaveSingleItem(), LayoutReport.Seal(report));
    }
}
