using Rendlio.Ir;
using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The usual report: a print area that begins under its headings, white words on a dark band above it, and more rows
/// than a page holds. Every page shows the words on the band (FS-03 §6.1 and §12 line 3).
/// </summary>
/// <remarks>
/// <c>LAY/page-windows</c> has its titles inside of the print area. Outside of it they are none of the area's own rows
/// and columns, and Excel repeats them whole all the same (measured 2026-12-31, Excel 16.0.20625).
/// </remarks>
public sealed class RepeatedTitlesPageTests
{
    private static readonly Rgba Dark = Rgba.FromRgb(0x1F3864);

    [Fact]
    public void White_words_on_dark_headings_outside_the_print_area_stand_on_their_colour_on_every_page()
    {
        // Titles A:A and 1:1, print area C3:D8, a new page after row 5. Row 2 and column B are never printed.
        Sheet sheet = Of(
        [
            PlainRow(1, TestSheets.Text("A1", "No", 1), TestSheets.Text("C1", "Name", 1), TestSheets.Text("D1", "Place", 1)),
            PlainRow(2, TestSheets.Text("C2", "never", 0)),
            .. Enumerable.Range(3, 6).Select(static row => PlainRow(
                row,
                TestSheets.Text($"A{row}", "head", 1),
                TestSheets.Text($"B{row}", "never", 0),
                Number($"C{row}", row, 0),
                Number($"D{row}", row, 0))),
        ]) with
        {
            Print = new PrintSettings(
                FitToPage: null,
                PageSetupRun.EmptyPageSetup,
                PrintOptions: null,
                PageMargins: null,
                HeaderFooter: null,
                [new PageBreak(Id: 5, Min: 0, Max: CellRef.MaxColumn - 1, Manual: true)],
                ColumnBreaks: []),
        };
        StyleTable styles = Styles(
            [Xf(), Xf(fillId: 1, fontId: 1)],
            fills: [Fill.None, new Fill.Pattern(PatternType.Solid, Dark, Rgba.White)],
            fonts: [FontRecord.Default, FontRecord.Default with { Color = Rgba.White }]);

        IReadOnlyList<IrPage> pages = CfTestRules.Pages(
            sheet,
            styles,
            limits: null,
            Name(DefinedName.PrintArea, new NameArea("Sheet1", NameAreaKind.Rectangle, Range("C3", "D8"))),
            Name(
                DefinedName.PrintTitles,
                new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 1))),
                new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn))))).Pages;

        pages.Count.ShouldBe(2);
        foreach (IrPage page in pages)
        {
            IrRect[] bands = [.. page.Ops.OfType<IrFillRectOp>().Where(static op => op.Rgba == Dark.Value).Select(static op => op.Rect)];
            IrTextOp[] texts = [.. page.Ops.OfType<IrTextOp>()];
            IrTextOp[] white = [.. texts.Where(static op => op.Rgba == Rgba.White.Value)];

            // One band across the page and one down it, and the first of them has no line between its cells.
            bands.Length.ShouldBe(2);
            white.Select(static op => op.Unicode).ShouldBe(["No", "Name", "Place", "head", "head", "head"]);
            white.ShouldAllBe(op => bands.Any(band => Covers(band, op)));
            texts.Select(static op => op.Unicode).ShouldNotContain("never");
        }
    }

    private static bool Covers(IrRect band, IrTextOp text) =>
        band.X <= text.XPt
        && band.X + band.W >= text.XPt + text.Glyphs.Sum(static glyph => glyph.AdvPt)
        && band.Y <= text.YBaselinePt - (text.SizePt / 2.0)
        && band.Y + band.H >= text.YBaselinePt;

    private static DefinedName Name(string name, params NameArea[] areas) => new(name, LocalSheetId: 0, name, areas);
}
