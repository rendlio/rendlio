using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.4's indent unit is three spaces of the workbook's own font, the first of its list, and not of the
/// cell's.
/// </summary>
/// <remarks>
/// A workbook of this shape rather than a fixture: the cells carry a font of twice the size, in another slot.
/// </remarks>
public sealed class IndentNormalFontTests
{
    /// <summary>Wide enough that the indented cell is drawn rather than replaced by §8.1's hash.</summary>
    private const double WidthPt = 200.0;

    /// <summary>Tall enough for one line of the larger of the two fonts.</summary>
    private const double HeightPt = 60.0;

    /// <summary>The <c>fonts</c> slot the cells carry: not the first.</summary>
    private const int CellFontId = 1;

    /// <summary>The Normal size every LAY fixture declares, so the advance measured here is theirs.</summary>
    private const double NormalSizePt = LayoutEngineRun.NormalSizePt;

    /// <summary>The cell font's size — twice the Normal one, so the two advances cannot coincide.</summary>
    private const double CellSizePt = 2.0 * NormalSizePt;

    /// <summary>The indent the measured cell states; two units, so a factor error shows as one.</summary>
    private const int IndentUnits = 2;

    [Fact]
    public void One_indent_unit_is_measured_on_the_normal_font_and_not_on_the_cells()
    {
        // §8.4 as OPEN-2's run of 2026-11-28 settled it: "3 × the advance of U+0020 in the
        // workbook's Normal font at the Normal font's size". The cell is at twice the Normal size,
        // so the two candidate advances differ by a factor of two and the rendered indent says
        // which of them was multiplied.
        double indentPt = FirstPen(IndentUnits) - FirstPen(indent: 0);

        // Not vacuous: an indent of no width would leave the two pens equal and say nothing.
        indentPt.ShouldBeGreaterThan(0.0);

        double normalUnit = LayoutConstants.IndentSpaceAdvances
            * Math.Round(SpaceAdvanceAt(NormalSizePt) / PrintedGrid.PrinterPixelPt) * PrintedGrid.PrinterPixelPt;
        double cellUnit = LayoutConstants.IndentSpaceAdvances * SpaceAdvanceAt(CellSizePt);

        // The control that gives the line below its force: the two units really are different
        // numbers on this workbook, so landing on one of them is a reading and not an identity.
        cellUnit.ShouldBeGreaterThan(normalUnit);

        indentPt.ShouldBe(IndentUnits * normalUnit, tolerance: 1e-9);
    }

    /// <summary>The x of the first pen of the cell at a stated indent, in the pass's own coordinates.</summary>
    /// <param name="indent">The <c>alignment/@indent</c> the cell states.</param>
    /// <returns>The pen's x, in points.</returns>
    private static double FirstPen(int indent)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);

        CellFormat format = Indented(indent);
        StyleTable styles = Table(format);
        var fonts = new CellFonts(styles, text.Fonts, LayoutEngineRun.NormalFace, NormalSizePt);
        var pass = new CellContentLayout(
            text.Shaper,
            fonts,
            new CellDisplayFormatter(styles, CultureSpec.EnUs, DateSystem.Date1900, report),
            styles,
            report);

        Cell cell = TestSheets.Text("A1", "n");
        Sheet sheet = Of([PlainRow(1, cell)], columns: []);
        CellContent content = pass.Layout(new CellSite(
            sheet,
            sheet.Rows[0],
            cell,
            format,
            WidthPt,
            HeightPt,
            FirstColumn: 1,
            LastColumn: 1,
            new SheetGrid(
                [new ColMetric(1, WidthPt, Hidden: false)],
                [new RowMetric(1, HeightPt, false, false)],
                WidthPt,
                HeightPt,
                7),
            new MergeIndex(sheet.Merges),
            ErrorDisplay.Displayed))!;

        content.ShouldNotBeNull();

        return CellOps.Text(content)[0].XPt;
    }

    /// <summary>The shaped advance of U+0020 in the Normal face at a stated size, in points.</summary>
    /// <param name="sizePt">The em size to shape at.</param>
    /// <returns>The advance, in points.</returns>
    /// <remarks>
    /// Measured through <see cref="TextShaper"/> over a stage of this class's own — the route
    /// <c>CellContentLayout</c> itself measures through — so nothing here reads a number the layout
    /// wrote.
    /// </remarks>
    private static double SpaceAdvanceAt(double sizePt)
    {
        using var text = TextStage.Create();

        return text.Shaper.Measure(
            [
                new StyledRun(
                    " ",
                    new FontKey(LayoutEngineRun.NormalFace.Requested.Family, Bold: false, Italic: false),
                    sizePt,
                    0xFF),
            ],
            ReportLocation.ForCell("Sheet1", "A1")).AdvancePt;
    }

    /// <summary>An <c>xf</c> in <see cref="CellFontId"/>, left-aligned at a stated indent.</summary>
    /// <param name="indent">The <c>@indent</c>.</param>
    /// <returns>The format.</returns>
    /// <remarks>
    /// <c>left</c> rather than <c>general</c>: §8.4 admits the indent for left, right and
    /// distributed, and stating it leaves nothing to §8.2's class-dependent default.
    /// </remarks>
    private static CellFormat Indented(int indent) =>
        Xf(fontId: CellFontId) with
        {
            Alignment = CellAlignment.Default with
            {
                Horizontal = HorizontalAlignment.Left,
                Indent = indent,
            },
        };

    /// <summary>
    /// A workbook whose one <c>xf</c> names slot <see cref="CellFontId"/>.
    /// </summary>
    /// <param name="format">The <c>cellXfs</c> entry the cell carries.</param>
    /// <returns>The table.</returns>
    /// <remarks>
    /// Both records state a size and no face, so the two fonts differ in exactly one property and the
    /// advance is the only thing that can separate them.
    /// </remarks>
    private static StyleTable Table(CellFormat format) => new(
        [format],
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: new Dictionary<int, string>(),
        fonts:
        [
            FontRecord.Default with { SizePt = NormalSizePt },
            FontRecord.Default with { SizePt = CellSizePt },
        ],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);
}
