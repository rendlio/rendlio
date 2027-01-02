using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Engine.Tests;

/// <summary>Which page has the text of a shape that a page break cuts (FS-19 §10.1).</summary>
public sealed class CutShapeTextTests
{
    /// <summary>
    /// A page has the texts whose letters reach it, down to the line its foot cuts. What lies behind the clip is not
    /// written: nobody sees it, and a search would find it. Measured on the sheet "Texts over a break" of
    /// tools/oracle-probe/fs19-shapes.py.
    /// </summary>
    [Fact]
    public void A_page_has_only_the_texts_that_reach_it()
    {
        string rows = string.Concat(Enumerable.Range(1, 20).Select(static row => string.Create(
            CultureInfo.InvariantCulture, $"""<row r="{row}" ht="14.4" customHeight="1"><c r="A{row}"><v>{row}</v></c></row>""")));
        using ConversionRunResult run = HostileWorkbookTests.Convert(
            $"""<sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetData>{rows}</sheetData><rowBreaks count="1" manualBreakCount="1"><brk id="10" max="16383" man="1"/></rowBreaks><drawing r:id="rId1"/>""",
            drawing: Shape("over", 100, 100, 1) + Shape("under", 180, 40, 1) + Shape("runs", 130, 20, 6),
            emitIr: true);

        IReadOnlyList<IrPage> pages = Pages(run);

        pages.Count.ShouldBe(2);
        Texts(pages[0]).ShouldBe(["over0", "runs0", "runs1"]);
        Texts(pages[1]).ShouldBe(["under0", "runs0", "runs1", "runs2", "runs3", "runs4", "runs5"]);
    }

    /// <summary>
    /// A text beside a page is on it when it begins less than half the height of its line away: here the page ends 282 pt from
    /// the corner of the sheet, and texts of 28 pt begin 17 and 18 pt behind that. Measured on the sheet "Texts near a page".
    /// </summary>
    [Fact]
    public void A_text_beside_a_page_is_on_it_only_when_it_is_near()
    {
        using ConversionRunResult run = HostileWorkbookTests.Convert(
            """<cols><col min="1" max="5" width="10" customWidth="1"/></cols><sheetData><row r="1"><c r="F1"><v>1</v></c></row></sheetData><colBreaks count="1" manualBreakCount="1"><brk id="5" max="1048575" man="1"/></colBreaks><drawing r:id="rId1"/>""",
            drawing: Beside("near", 40, 17) + Beside("far", 100, 18),
            emitIr: true);

        IReadOnlyList<IrPage> pages = Pages(run);

        pages.Count.ShouldBe(2);
        Texts(pages[0]).ShouldBe(["near"]);
        Texts(pages[1]).ShouldBe(["near", "far"]);

        static string Beside(string name, int top, int gap) => Shape(
            new IrRect(200.0, top, 200.0, 50.0),
            string.Create(CultureInfo.InvariantCulture, $"lIns=\"{(82 + gap) * 12_700}\""),
            $"""<a:p><a:r><a:rPr lang="en-US" sz="2800"><a:latin typeface="Arial"/></a:rPr><a:t>{name}</a:t></a:r></a:p>""");
    }

    /// <summary>
    /// A frame that begins 2 pt behind the page and throws its shadow onto it, with its text 10 pt inside: a text that may leave its
    /// frame is near enough to be written there, and one that its frame cuts is not. PUB-0001 has such a button,
    /// and a search found its "SUBMIT" on both pages.
    /// </summary>
    /// <param name="overflow">The <c>@horzOverflow</c>.</param>
    /// <param name="written">Whether the page before has the text too.</param>
    [Theory]
    [InlineData("overflow", true)]
    [InlineData("clip", false)]
    public void A_text_cut_at_its_frame_is_on_no_page_that_the_frame_does_not_reach(string overflow, bool written)
    {
        using ConversionRunResult run = HostileWorkbookTests.Convert(
            """<cols><col min="1" max="5" width="10" customWidth="1"/></cols><sheetData><row r="1"><c r="F1"><v>1</v></c></row></sheetData><colBreaks count="1" manualBreakCount="1"><brk id="5" max="1048575" man="1"/></colBreaks><drawing r:id="rId1"/>""",
            drawing: Shape(
                new IrRect(284.0, 40.0, 120.0, 51.0),
                "lIns=\"127000\"",
                """<a:p><a:r><a:rPr lang="en-US" sz="2800"><a:latin typeface="Arial"/></a:rPr><a:t>SUBMIT</a:t></a:r></a:p>""",
                overflow,
                """<a:effectLst><a:outerShdw blurRad="44450" dist="27940" dir="5400000" algn="ctr"><a:srgbClr val="000000"/></a:outerShdw></a:effectLst>"""),
            emitIr: true);

        IReadOnlyList<IrPage> pages = Pages(run);

        pages.Count.ShouldBe(2);
        pages[0].Ops.OfType<IrImageOp>().ShouldNotBeEmpty();
        Texts(pages[0]).ShouldBe(written ? ["SUBMIT"] : []);
        Texts(pages[1]).ShouldBe(["SUBMIT"]);
    }

    private static IReadOnlyList<IrPage> Pages(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages;

    private static string[] Texts(IrPage page) =>
        [.. page.Ops.OfType<IrTextOp>().Select(static text => text.Unicode).Where(static text => char.IsLetter(text[0]))];

    private static string Shape(string name, int top, int height, int lines)
    {
        string text = string.Concat(Enumerable.Range(0, lines).Select(line => string.Create(
            CultureInfo.InvariantCulture,
            $"""<a:p><a:r><a:rPr lang="en-US" sz="900"><a:latin typeface="Arial"/></a:rPr><a:t>{name}{line}</a:t></a:r></a:p>""")));
        return Shape(new IrRect(100.0, top, 70.0, height), "", text);
    }

    private static string Shape(IrRect box, string insets, string text, string across = "overflow", string look = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"""<xdr:absoluteAnchor><xdr:pos x="{box.X * 12_700}" y="{box.Y * 12_700}"/><xdr:ext cx="{box.W * 12_700}" cy="{box.H * 12_700}"/><xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="Box"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="DDEBF7"/></a:solidFill>{look}</xdr:spPr><xdr:txBody><a:bodyPr vertOverflow="overflow" horzOverflow="{across}" wrap="none" {insets}/><a:lstStyle/>{text}</xdr:txBody></xdr:sp><xdr:clientData/></xdr:absoluteAnchor>""");
}
