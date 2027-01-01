using System.IO.Compression;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The headers and footers of four workbooks against Excel's own PDF export of the same files (FS-03 §11):
/// every text on its page, in its colour and on its baseline, every picture in its rectangle, and the header,
/// the sheet and the footer painted one after the other as Excel paints them (§12).
/// </summary>
public sealed class HeaderFooterExcelFixtureTests
{
    /// <summary>Excel rounds each letter's advance to a printer pixel, so a line drifts by a letter or two's rounding.</summary>
    private const double AcrossPt = 1.6;

    private const double DownPt = 0.3;

    /// <summary>A tint is rounded to whole steps at other places.</summary>
    private const int ColourSteps = 2;

    [Theory]
    [InlineData("LAY/hf-letterhead")]
    [InlineData("LAY/hf-variants")]
    [InlineData("LAY/hf-align-margins")]
    [InlineData("LAY/hf-footer-color")]
    public void Every_header_and_footer_stands_where_Excel_prints_it(string fixture)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.FixtureFile(fixture, "excel.json")));
        JsonElement[] pages = [.. answers.RootElement.GetProperty("pages").EnumerateArray()];
        (LayoutResult ours, _) = Layout(fixture);

        ours.Ir.Pages.Count.ShouldBe(pages.Length);
        for (int page = 0; page < pages.Length; page++)
        {
            IReadOnlyList<IrOp> ops = ours.Ir.Pages[page].OutsideTheBodyClip();
            List<IrTextOp> texts = [.. ops.OfType<IrTextOp>().Where(static op => !string.IsNullOrWhiteSpace(op.Unicode))];
            foreach (JsonElement[] excel in pages[page].GetProperty("texts").EnumerateArray().Select(static one => one.EnumerateArray().ToArray()))
            {
                string where = $"{fixture}, page {page + 1}: {string.Join(' ', excel)}";
                IrTextOp? op = texts.Find(text =>
                    text.Unicode.Trim() == excel[0].GetString()
                    && Math.Abs(text.XPt - excel[1].GetDouble()) <= AcrossPt
                    && Math.Abs(text.YBaselinePt - excel[2].GetDouble()) <= DownPt);

                op.ShouldNotBeNull(where + Environment.NewLine + string.Join(Environment.NewLine, texts.Select(static text => $"{text.Unicode} {text.XPt:F2} {text.YBaselinePt:F2}")));
                texts.Remove(op);
                Channels(op.Rgba >> 8).Zip(Channels(Convert.ToUInt32(excel[4].GetString(), 16)))
                    .ShouldAllBe(static pair => Math.Abs(pair.First - pair.Second) <= ColourSteps, where);
            }

            texts.ShouldBeEmpty($"{fixture}, page {page + 1}: a text Excel does not print");
            ops.OfType<IrImageOp>().Select(static op => op.Rect).ShouldBe(
                pages[page].GetProperty("pictures").EnumerateArray().Select(static one => one.EnumerateArray().Select(static side => side.GetDouble()).ToArray())
                    .Select(static side => new IrRect(side[0], side[1], side[2] - side[0], side[3] - side[1])),
                new Nearly(DownPt),
                ignoreOrder: false,
                $"{fixture}, page {page + 1}");
        }
    }

    [Theory]
    [InlineData("LAY/hf-letterhead")]
    [InlineData("LAY/hf-variants")]
    [InlineData("LAY/hf-align-margins")]
    [InlineData("LAY/hf-footer-color")]
    public void Header_sheet_and_footer_are_painted_in_Excels_order(string fixture)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.FixtureFile(fixture, "excel.json")));
        JsonElement[] pages = [.. answers.RootElement.GetProperty("pages").EnumerateArray()];
        (LayoutResult ours, _) = Layout(fixture);

        for (int page = 0; page < pages.Length; page++)
        {
            string[] headerAndFooter = [.. pages[page].GetProperty("texts").EnumerateArray().Select(static one => one[0].GetString()!)];
            List<string> order = [];
            foreach (IrOp op in ours.Ir.Pages[page].Ops.Skip(1).Where(static op =>
                op is not (IrSaveOp or IrClipRectOp or IrRestoreOp) && (op is not IrTextOp text || !string.IsNullOrWhiteSpace(text.Unicode))))
            {
                // Told apart by what is drawn and where it stands, never by its place among the ops.
                double? at = op switch
                {
                    IrTextOp text when headerAndFooter.Contains(text.Unicode.Trim()) => text.YBaselinePt,
                    IrImageOp image => image.Rect.Y + (image.Rect.H / 2.0),
                    _ => null,
                };
                string layer = at is null ? "sheet" : at < ours.Ir.Pages[page].HeightPt / 2.0 ? "header" : "footer";
                if (order.LastOrDefault() != layer)
                {
                    order.Add(layer);
                }
            }

            order.ShouldBe(pages[page].GetProperty("order").EnumerateArray().Select(static one => one.GetString()!), $"{fixture}, page {page + 1}");
        }
    }

    [Fact]
    public void The_letterhead_says_what_it_drew_and_what_has_no_picture()
    {
        CompatibilityReport report = Layout("LAY/hf-letterhead").Report;

        // One on the first page, one in the footer of the second, two on the sheet at half the scale and two
        // on the last one; the &G of the sheet before it has no picture, and Excel prints nothing for it either.
        FeatureEntry drawn = report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Rendered).ShouldNotBeNull();
        drawn.Locations.Select(static at => (at.Sheet, at.ObjectId)).ShouldBe(
            [("Half", "CF"), ("Half", "LH"), ("Letter", "LHFIRST"), ("Letter", "RF"), ("Under", "CF"), ("Under", "CH")],
            ignoreOrder: true);
        report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Skipped).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForSheet("NoPicture")]);
        report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Unsupported).ShouldBeNull();
        report.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated).ShouldBeNull();
        report.Warnings(LayoutWarnings.HeaderFooterPictureNotRendered).ShouldBeEmpty();
    }

    /// <summary>Lays a fixture out with the pictures it holds, as a conversion hands them on.</summary>
    private static (LayoutResult Result, CompatibilityReport Report) Layout(string fixture)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        byte[] container = File.ReadAllBytes(LayoutFixtureRun.InputPath(fixture));
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutResult result = new LayoutEngine(LayoutEngineRun.Inputs(parse, container, text) with { Theme = parse.Theme }).Layout(
            parse.Workbook with { Media = MediaOf(container) },
            LayoutEngineRun.Options,
            report);
        return (result, LayoutReport.Seal(report));
    }

    private static Dictionary<string, MediaImage> MediaOf(byte[] container)
    {
        var media = new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase);
        using var zip = new ZipArchive(new MemoryStream(container), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("xl/media/", StringComparison.Ordinal)))
        {
            using Stream part = entry.Open();
            using var bytes = new MemoryStream();
            part.CopyTo(bytes);
            media.Add(entry.FullName, new MediaImage(entry.FullName, "png", bytes.ToArray(), Width: 120, Height: 60, HasAlpha: false));
        }

        return media;
    }

    private static int[] Channels(uint rgb) => [(int)(rgb >> 16) & 0xFF, (int)(rgb >> 8) & 0xFF, (int)rgb & 0xFF];

    /// <summary>Two rectangles are one when no side is farther off than this.</summary>
    private sealed class Nearly(double tolerancePt) : IEqualityComparer<IrRect>
    {
        public bool Equals(IrRect x, IrRect y) =>
            Math.Abs(x.X - y.X) <= tolerancePt
            && Math.Abs(x.Y - y.Y) <= tolerancePt
            && Math.Abs(x.X + x.W - y.X - y.W) <= tolerancePt
            && Math.Abs(x.Y + x.H - y.Y - y.H) <= tolerancePt;

        public int GetHashCode(IrRect obj) => 0;
    }
}
