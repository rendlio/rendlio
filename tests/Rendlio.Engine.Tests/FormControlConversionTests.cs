using System.Globalization;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// Form controls and the check boxes of cells through a whole conversion (FS-03 §14.4 and §8.11). Where each part of
/// them stands is <c>Rendlio.Layout.Tests.FormControlFixtureTests</c>' to say.
/// </summary>
public sealed class FormControlConversionTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Package = "http://schemas.openxmlformats.org/package/2006/";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    [Fact]
    public void A_diagnose_says_of_the_controls_what_a_conversion_says()
    {
        string path = Path.Combine(RepoPaths.Fixture("LAY/form-controls"), "input.xlsx");
        using ConversionRunResult run = ConversionRun.Run(path: path);
        run.Report.Result.ExitCode.ShouldBe(0);

        CompatibilityReport diagnosed = Diagnose(path);
        diagnosed.Result.ExitCode.ShouldBe(0);
        Losses(diagnosed).ShouldBe(Losses(run.Report));
        diagnosed.Features.Single(static entry => entry.Id == Features.F_LAY_FormControl && entry.Status == FeatureStatus.Rendered).Count.ShouldBe(32);

        // A conversion lists what is drawn exactly in no report (FS-09 §3).
        static string[] Losses(CompatibilityReport report) =>
        [
            .. report.Features
                .Where(static entry => entry.Id == Features.F_LAY_FormControl && entry.Status != FeatureStatus.Rendered)
                .Select(static entry => $"{entry.Status} {entry.Count} {string.Join(' ', entry.Locations)}"),
        ];
    }

    /// <summary>The numbers of a legacy drawing and of a <c>ctrlProp</c> part, and an entry's text, do not go by the culture of the computer.</summary>
    [Theory]
    [InlineData("LAY/form-controls", OutputFormat.Pdf, "de-DE")]
    [InlineData("LAY/form-controls", OutputFormat.PdfA, "tr-TR")]
    [InlineData("LAY/form-control-entries-legacy", OutputFormat.Pdf, "de-DE")]
    [InlineData("LAY/cell-check-boxes", OutputFormat.PdfA, "ar-SA")]
    public void Every_run_writes_the_same_bytes(string fixture, OutputFormat format, string culture)
    {
        string path = Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");
        using ConversionRunResult first = ConversionRun.Run(ConversionRun.Options(format: format), path: path);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            using ConversionRunResult second = ConversionRun.Run(ConversionRun.Options(format: format), path: path);

            second.Pdf.SequenceEqual(first.Pdf).ShouldBeTrue(culture);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// A control is painted where its stand-in is among the shapes, in a group too: over what comes before it and
    /// under what comes behind it. The colour of each is its place in the file.
    /// </summary>
    [Fact]
    public void A_control_is_painted_where_its_stand_in_stands()
    {
        string anchors = Anchored(Shape(2, "111111") + Close + Open + StandIn(1025) + Close + Open + Shape(3, "333333"))
            + Anchored($"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="9" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr><a:xfrm>{Box}<a:chOff x="0" y="0"/><a:chExt cx="914400" cy="457200"/></a:xfrm></xdr:grpSpPr>{Shape(4, "444444")}{StandIn(1026)}{Shape(5, "666666")}</xdr:grpSp>""");

        using var scratch = new OutputDirectory();
        string path = Write(scratch, Workbook(anchors, ("Checkbox", "#222222", string.Empty), ("Radio", "#555555", string.Empty)));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: path);

        uint[] greys = [0x111111FFu, 0x222222FFu, 0x333333FFu, 0x444444FFu, 0x555555FFu, 0x666666FFu];
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages.ShouldHaveSingleItem()
            .Ops.Select(static op => op switch
            {
                IrFillRectOp fill => fill.Rgba,
                IrFillPathOp path => path.Rgba,
                _ => 0u,
            })
            .Where(greys.Contains).ShouldBe(greys);
        run.Report.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported);
    }

    /// <summary>A field to write in, of a dialog of Excel 5, is the one kind that is not drawn: both verbs name it, with exit code 2.</summary>
    [Fact]
    public void A_control_that_is_not_drawn_is_named()
    {
        using var scratch = new OutputDirectory();
        string path = Write(scratch, Workbook(Anchored(StandIn(1025)), ("Edit", "#222222", string.Empty)));
        using ConversionRunResult run = ConversionRun.Run(path: path);

        foreach (CompatibilityReport report in (CompatibilityReport[])[run.Report, Diagnose(path)])
        {
            report.Result.ExitCode.ShouldBe(2);
            FeatureEntry entry = report.Features.Single(static entry => entry.Id == Features.F_LAY_FormControl);
            entry.Status.ShouldBe(FeatureStatus.Unsupported);
            entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Control 1025");
        }
    }

    /// <summary>
    /// A control in a group asks the workbook as any other does: the check box is ticked by its cell, which holds 1, and the
    /// drop-down whose cells nobody can name is missing its entries, which both verbs say.
    /// </summary>
    [Fact]
    public void A_control_in_a_group_asks_the_cells_too()
    {
        string group = Anchored($"""<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="9" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr><a:xfrm>{Box}<a:chOff x="0" y="0"/><a:chExt cx="914400" cy="457200"/></a:xfrm></xdr:grpSpPr>{StandIn(1025)}{StandIn(1026)}</xdr:grpSp>""");

        using var scratch = new OutputDirectory();
        string path = Write(scratch, Workbook(
            group,
            ("Checkbox", "#222222", "<x:FmlaLink>$A$1</x:FmlaLink>"),
            ("Drop", "#222222", "<x:FmlaRange>NoSuchName</x:FmlaRange><x:Sel>1</x:Sel>")));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: path);

        // The tick, and the arrow of the drop-down.
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages.ShouldHaveSingleItem()
            .Ops.OfType<IrFillPathOp>().Count().ShouldBe(2);
        foreach (CompatibilityReport report in (CompatibilityReport[])[run.Report, Diagnose(path)])
        {
            report.Features.Single(static entry => entry.Id == Features.F_LAY_FormControl && entry.Status == FeatureStatus.Unsupported)
                .Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Control 1026");
        }
    }

    /// <summary>
    /// A list at the very top of the page that is as high as its own line, 0.5 pt, has no room for a row, and is drawn like one a
    /// hair lower or higher. NaN as a whole number is 0 on .NET 10 and the smallest there is on .NET 8.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(6_349)]
    [InlineData(6_350)]
    [InlineData(6_351)]
    public void A_list_as_low_as_its_line_is_drawn(int heightEmu)
    {
        string anchor = FormattableString.Invariant(
            $"<xdr:twoCellAnchor><xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>2</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>0</xdr:row><xdr:rowOff>{heightEmu}</xdr:rowOff></xdr:to>");
        const string client = "<x:Sel>2</x:Sel><x:Page>3</x:Page><x:ListItem>Oak</x:ListItem><x:ListItem>Larch</x:ListItem>";

        using var scratch = new OutputDirectory();
        string path = Write(scratch, Workbook(anchor + StandIn(1025) + Close, ("List", "#222222", client)));
        using ConversionRunResult run = ConversionRun.Run(path: path);

        // 1 for the font that stands in for Excel's own, and not 5.
        run.Report.Result.ExitCode.ShouldBe(1);
        run.Pdf.Length.ShouldBeGreaterThan(0);
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_FormControl);
    }

    private const string Box = """<a:off x="0" y="0"/><a:ext cx="914400" cy="457200"/>""";
    private const string Open = "<xdr:twoCellAnchor><xdr:from><xdr:col>1</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>1</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>3</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>4</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>";
    private const string Close = "<xdr:clientData/></xdr:twoCellAnchor>";

    private static string Anchored(string content) => Open + content + Close;

    private static string Shape(int id, string colour) => FormattableString.Invariant(
        $"""<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="{id}" name="Shape {id}"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm>{Box}</a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="{colour}"/></a:solidFill></xdr:spPr></xdr:sp>""");

    private static string StandIn(int id) => FormattableString.Invariant(
        $"""<xdr:sp><xdr:nvSpPr><xdr:cNvPr id="{id}" name="Control {id}" hidden="1"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm>{Box}</a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:sp>""");

    /// <summary>One sheet with a value, a drawing, and the controls 1025 and on, stated as Excel 2007 does: in the legacy drawing and with a <c>control</c> each.</summary>
    private static byte[] Workbook(string anchors, params (string Kind, string Fill, string Client)[] controls)
    {
        string shapes = string.Concat(controls.Select(static (one, at) => FormattableString.Invariant(
            $"""<v:shape id="_x0000_s{1025 + at}" fillcolor="{one.Fill}" stroked="f"><x:ClientData ObjectType="{one.Kind}">{one.Client}</x:ClientData></v:shape>""")));
        string listed = string.Concat(controls.Select(static (_, at) => FormattableString.Invariant(
            $"""<control shapeId="{1025 + at}" r:id="rId9" name="Control {1025 + at}"><controlPr/></control>""")));
        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", $"""<Types xmlns="{Package}content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="vml" ContentType="application/vnd.openxmlformats-officedocument.vmlDrawing"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/></Types>"""),
            ZipEntrySpec.Text("_rels/.rels", Relationships(("officeDocument", "xl/workbook.xml"))),
            ZipEntrySpec.Text("xl/workbook.xml", $"""<workbook xmlns="{Main}" xmlns:r="{Office}"><sheets><sheet name="Form" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", Relationships(("worksheet", "worksheets/sheet1.xml"))),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", $"""<worksheet xmlns="{Main}" xmlns:r="{Office}"><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData><drawing r:id="rId1"/><legacyDrawing r:id="rId2"/><controls>{listed}</controls></worksheet>"""),
            ZipEntrySpec.Text("xl/worksheets/_rels/sheet1.xml.rels", Relationships(("drawing", "../drawings/drawing1.xml"), ("vmlDrawing", "../drawings/vmlDrawing1.vml"))),
            ZipEntrySpec.Text("xl/drawings/drawing1.xml", $"""<xdr:wsDr xmlns:xdr="{Drawing}" xmlns:a="{DrawingMl}">{anchors}</xdr:wsDr>"""),
            ZipEntrySpec.Text("xl/drawings/vmlDrawing1.vml", $"""<xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:x="urn:schemas-microsoft-com:office:excel">{shapes}</xml>"""),
        ]);
    }

    private static string Relationships(params (string Type, string Target)[] all) =>
        $"""<Relationships xmlns="{Package}relationships">"""
        + string.Concat(all.Select(static (one, at) => FormattableString.Invariant($"""<Relationship Id="rId{at + 1}" Type="{Office}/{one.Type}" Target="{one.Target}"/>""")))
        + "</Relationships>";

    private static string Write(OutputDirectory scratch, byte[] workbook)
    {
        string path = scratch.PathTo("input.xlsx");
        File.WriteAllBytes(path, workbook);
        return path;
    }

    private static CompatibilityReport Diagnose(string path) => ConversionEngine.Convert(
        ConversionRun.Request(path, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
        WorkbookInspection.ForFile(path, RecalcEngineSources.None),
        static _ => { }).Report;
}
