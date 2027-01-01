using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What a fixture's <c>excel.json</c> says of the pages of its workbook, and what we make of the same workbook: the
/// fills and the lines, and where the file has them the texts.
/// </summary>
/// <remarks>
/// Both pages are asked for the colour that is on top, at points along every rectangle of either: what Excel shows there
/// has to be on our page, and what we show on Excel's. <see cref="PrintedGridFixtureTests"/> holds the exact places.
/// </remarks>
internal static class ExcelPages
{
    /// <summary>How far apart the same colour may stand, in printer pixels of 0.12 pt: less than one line's width.</summary>
    private const int Near = 6;

    /// <summary>The width of the widest line, in printer pixels.</summary>
    private const int Thick = 24;

    /// <summary>How far apart the same text may begin, in points.</summary>
    private const double NearTextPt = 2.0;

    /// <summary>How much its size may differ, in points: Excel rounds it to the printer's pixels.</summary>
    private const double NearSizePt = 0.2;

    /// <summary>One rectangle of a page, in printer pixels, and its colour as <c>0xRRGGBB</c>; below zero for none.</summary>
    internal readonly record struct Painted(double X, double Y, double Width, double Height, int Color)
    {
        internal bool Covers(double x, double y) =>
            X <= x && x < X + Width && Y <= y && y < Y + Height;
    }

    /// <summary>One text of a page: where it begins, in points, and how it looks.</summary>
    internal sealed record Written(double X, double Y, string Text, int Color, bool Bold, bool Italic, double SizePt)
    {
        internal bool IsLike(Written other, int unlike) =>
            Text == other.Text
            && Math.Abs(X - other.X) <= NearTextPt
            && Math.Abs(Y - other.Y) <= NearTextPt
            && Bold == other.Bold
            && Italic == other.Italic
            && Math.Abs(SizePt - other.SizePt) <= NearSizePt
            && ExcelPages.IsLike(Color, other.Color, unlike);
    }

    /// <summary>One page.</summary>
    internal sealed record Page(Painted[] Painted, Written[] Texts);

    /// <summary>Excel's pages, by sheet.</summary>
    /// <param name="fixture">The fixture's folder below <c>spec/fixtures</c>.</param>
    /// <returns>The pages.</returns>
    internal static ILookup<string, Page> Excels(string fixture)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.FixtureFile(fixture, "excel.json")));
        return answers.RootElement.GetProperty("pages").EnumerateArray()
            .Select(static page => (
                Sheet: page.GetProperty("sheet").GetString()!,
                Page: new Page(
                    [.. page.GetProperty("painted").EnumerateArray().Select(static rect => new Painted(
                        rect[0].GetInt32(),
                        rect[1].GetInt32(),
                        rect[2].GetInt32(),
                        rect[3].GetInt32(),
                        int.Parse(rect[4].GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture)))],
                    page.TryGetProperty("texts", out JsonElement texts) ? [.. texts.EnumerateArray().Select(Text)] : [])))
            .ToLookup(static page => page.Sheet, static page => page.Page);

        static Written Text(JsonElement text) => new(
            text[0].GetDouble(),
            text[1].GetDouble(),
            text[2].GetString()!,
            int.Parse(text[3].GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            text[4].GetInt32() == 1,
            text[5].GetInt32() == 1,
            text[6].GetDouble());
    }

    /// <summary>Our pages, by sheet: the workbook over its own grid font, resolved as a conversion resolves it.</summary>
    /// <param name="fixture">The fixture's folder below <c>spec/fixtures</c>.</param>
    /// <returns>The pages.</returns>
    internal static ILookup<string, Page> Ours(string fixture) =>
        Ours(File.ReadAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx")));

    /// <summary>The same of a workbook that is no fixture.</summary>
    /// <param name="container">The workbook.</param>
    /// <returns>The pages.</returns>
    internal static ILookup<string, Page> Ours(byte[] container)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.ParseWhole(container);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, container, text) with
        {
            NormalFace = text.Fonts.Resolve(
                NormalFont.KeyOf(parse.Styles),
                ReportLocation.ForSheet(parse.Workbook.Sheets[0].Name)),
            NormalSizePt = NormalFont.SizePtOf(parse.Styles),
        };

        LayoutResult result = new LayoutEngine(inputs).Layout(parse.Workbook, LayoutEngineRun.Options, report);
        int at = 0;
        return result.PageMaps
            .SelectMany(map => Enumerable.Range(0, map.PageCount)
                .Select(_ => (map.SheetName, Page: PageOf(result.Ir.Pages[at++], result.Ir.Fonts))))
            .ToLookup(static page => page.SheetName, static page => page.Page);
    }

    /// <summary>Holds a sheet's pages against Excel's.</summary>
    /// <param name="ours">Our pages of it.</param>
    /// <param name="excels">Excel's.</param>
    /// <param name="sheet">The sheet, for the message.</param>
    /// <param name="unlike">How much a channel of one colour may differ.</param>
    /// <param name="corners">Whether to ask for the place where two lines meet, too: which of them goes through there.</param>
    internal static void ShouldBeAlike(
        IEnumerable<Page> ours,
        IEnumerable<Page> excels,
        string sheet,
        int unlike = 0,
        bool corners = true)
    {
        Page[] our = [.. ours];
        Page[] excel = [.. excels];
        our.Length.ShouldBe(excel.Length, sheet);
        for (int page = 0; page < excel.Length; page++)
        {
            Missing(excel[page].Painted, our[page].Painted, unlike, corners)
                .ShouldBeEmpty($"{sheet}, page {page + 1}: on Excel's page and not on ours");
            Missing(our[page].Painted, excel[page].Painted, unlike, corners)
                .ShouldBeEmpty($"{sheet}, page {page + 1}: on our page and not on Excel's");
        }
    }

    /// <summary>How many of the places that <see cref="ShouldBeAlike"/> asks for are not alike.</summary>
    /// <param name="our">Our page.</param>
    /// <param name="excel">Excel's.</param>
    /// <returns>Their number, each side's own.</returns>
    internal static int Unlike(Page our, Page excel) =>
        Missing(excel.Painted, our.Painted, unlike: 0, corners: false).Count + Missing(our.Painted, excel.Painted, unlike: 0, corners: false).Count;

    /// <summary>Holds the texts of a sheet's pages against Excel's: the place, the colour, the size, bold and italic.</summary>
    /// <param name="ours">Our pages of it.</param>
    /// <param name="excels">Excel's.</param>
    /// <param name="sheet">The sheet, for the message.</param>
    /// <param name="unlike">How much a channel of one colour may differ.</param>
    internal static void TextsShouldBeAlike(IEnumerable<Page> ours, IEnumerable<Page> excels, string sheet, int unlike = 0)
    {
        foreach ((Page our, Page excel) in ours.Zip(excels))
        {
            excel.Texts.Where(text => !Array.Exists(our.Texts, other => other.IsLike(text, unlike)))
                .ShouldBeEmpty($"{sheet}: on Excel's page and not on ours");
            our.Texts.Where(text => !Array.Exists(excel.Texts, other => other.IsLike(text, unlike)))
                .ShouldBeEmpty($"{sheet}: on our page and not on Excel's");
        }
    }

    /// <summary>The places where one page shows one of its rectangles and the other has that colour nowhere near.</summary>
    private static List<string> Missing(Painted[] page, Painted[] other, int unlike, bool corners)
    {
        List<string> missing = [];
        for (int at = 0; at < page.Length; at++)
        {
            Painted rect = page[at];
            if (!corners && rect is { Width: <= Thick, Height: <= Thick })
            {
                // The end of a line that reaches over from the column before the page.
                continue;
            }

            foreach (double y in Points(rect.Y, rect.Height))
            {
                foreach (double x in Points(rect.X, rect.Width))
                {
                    if (!Array.Exists(page[(at + 1)..], later => later.Covers(x, y))
                        && !Shows(other, rect.Color, x, y, unlike)
                        && (corners || !(Meet(page, x, y) || Meet(other, x, y))))
                    {
                        missing.Add(string.Create(CultureInfo.InvariantCulture, $"{rect.Color:X6} at {x:F0}, {y:F0}"));
                    }
                }
            }
        }

        return missing;
    }

    /// <summary>The middle of a short side, and a point every 40 pixels of a long one, clear of its ends.</summary>
    private static IEnumerable<double> Points(double start, double length)
    {
        if (length <= 4 * Near)
        {
            yield return start + (length / 2.0);
            yield break;
        }

        for (double at = start + (2 * Near); at < start + length - Near; at += 40.0)
        {
            yield return at;
        }
    }

    private static bool Shows(Painted[] page, int color, double x, double y, int unlike)
    {
        Painted[] close = Array.FindAll(page, rect =>
            rect.X <= x + Near + 1 && rect.X + rect.Width >= x - Near - 1
            && rect.Y <= y + Near + 1 && rect.Y + rect.Height >= y - Near - 1);
        for (int down = -Near; down <= Near; down++)
        {
            for (int across = -Near; across <= Near; across++)
            {
                double px = Math.Floor(x) + across + 0.5;
                double py = Math.Floor(y) + down + 0.5;
                int top = Array.FindLastIndex(close, rect => rect.Covers(px, py));
                if (top >= 0 && IsLike(close[top].Color, color, unlike))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether a level and an upright line lie on one place, or end at it.</summary>
    private static bool Meet(Painted[] page, double x, double y)
    {
        return Array.Exists(page, rect => rect.Height <= Thick && rect.Width > Thick && Reaches(rect))
            && Array.Exists(page, rect => rect.Width <= Thick && rect.Height > Thick && Reaches(rect));

        bool Reaches(Painted rect) =>
            rect.X - Near <= x && x < rect.X + rect.Width + Near && rect.Y - Near <= y && y < rect.Y + rect.Height + Near;
    }

    private static bool IsLike(int one, int other, int unlike)
    {
        return Channel(16) && Channel(8) && Channel(0);

        bool Channel(int shift) => Math.Abs((one >> shift & 0xFF) - (other >> shift & 0xFF)) <= unlike;
    }

    /// <summary>The fills and the lines of a page of ours, without the white one under everything, and its texts.</summary>
    private static Page PageOf(IrPage page, IReadOnlyList<IrFont> fonts) => new(
        [.. page.Ops.Skip(1).Select(static op => op switch
        {
            IrFillRectOp fill => At(fill.Rect.X, fill.Rect.Y, fill.Rect.W, fill.Rect.H, fill.Rgba),
            IrLineOp line when line.Y1 == line.Y2 => At(
                Math.Min(line.X1, line.X2), line.Y1 - (line.WidthPt / 2.0), Math.Abs(line.X2 - line.X1), line.WidthPt, line.Rgba),
            IrLineOp line => At(
                line.X1 - (line.WidthPt / 2.0), Math.Min(line.Y1, line.Y2), line.WidthPt, Math.Abs(line.Y2 - line.Y1), line.Rgba),
            _ => new Painted(0, 0, 0, 0, -1),
        }).Where(static rect => rect.Color >= 0)],
        [.. Shown(page.Ops).Select(text => new Written(
            text.XPt,
            text.YBaselinePt,
            text.Unicode.Trim(),
            (int)(text.Rgba >> 8),
            fonts[text.FontId].Weight >= 600,
            fonts[text.FontId].Italic,
            text.SizePt))]);

    /// <summary>The texts of a page without those that lie beside their clip: nobody sees them.</summary>
    private static IEnumerable<IrTextOp> Shown(IEnumerable<IrOp> ops)
    {
        IrRect? shown = null;
        foreach (IrOp op in ops)
        {
            switch (op)
            {
                case IrRestoreOp:
                    shown = null;
                    break;
                case IrClipRectOp clip:
                    shown = clip.Rect;
                    break;
                case IrTextOp text when shown is not IrRect rect
                    || (text.XPt < rect.X + rect.W && text.XPt + text.Glyphs.Sum(static glyph => glyph.AdvPt) > rect.X):
                    yield return text;
                    break;
            }
        }
    }

    private static Painted At(double x, double y, double width, double height, uint rgba) => new(
        x / PrintedGrid.PrinterPixelPt,
        y / PrintedGrid.PrinterPixelPt,
        width / PrintedGrid.PrinterPixelPt,
        height / PrintedGrid.PrinterPixelPt,
        (int)(rgba >> 8));
}
