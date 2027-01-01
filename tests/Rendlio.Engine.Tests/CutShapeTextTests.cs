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
            CultureInfo.InvariantCulture, $"""<row r="{row}"><c r="A{row}"><v>{row}</v></c></row>""")));
        using ConversionRunResult run = HostileWorkbookTests.Convert(
            $"""<sheetData>{rows}</sheetData><rowBreaks count="1" manualBreakCount="1"><brk id="10" max="16383" man="1"/></rowBreaks><drawing r:id="rId1"/>""",
            drawing: Shape("over", 100, 100, 1) + Shape("under", 180, 40, 1) + Shape("runs", 130, 20, 6),
            emitIr: true);

        IReadOnlyList<IrPage> pages = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages;

        pages.Count.ShouldBe(2);
        Texts(pages[0]).ShouldBe(["over0", "runs0", "runs1"]);
        Texts(pages[1]).ShouldBe(["under0", "runs0", "runs1", "runs2", "runs3", "runs4", "runs5"]);

        static string[] Texts(IrPage page) =>
            [.. page.Ops.OfType<IrTextOp>().Select(static text => text.Unicode).Where(static text => char.IsLetter(text[0]))];
    }

    private static string Shape(string name, int top, int height, int lines)
    {
        string text = string.Concat(Enumerable.Range(0, lines).Select(line => string.Create(
            CultureInfo.InvariantCulture,
            $"""<a:p><a:r><a:rPr lang="en-US" sz="900"><a:latin typeface="Arial"/></a:rPr><a:t>{name}{line}</a:t></a:r></a:p>""")));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<xdr:absoluteAnchor><xdr:pos x="1270000" y="{top * 12_700}"/><xdr:ext cx="889000" cy="{height * 12_700}"/><xdr:sp><xdr:nvSpPr><xdr:cNvPr id="2" name="{name}"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="DDEBF7"/></a:solidFill></xdr:spPr><xdr:txBody><a:bodyPr vertOverflow="overflow" horzOverflow="overflow" wrap="none"/><a:lstStyle/>{text}</xdr:txBody></xdr:sp><xdr:clientData/></xdr:absoluteAnchor>""");
    }
}
