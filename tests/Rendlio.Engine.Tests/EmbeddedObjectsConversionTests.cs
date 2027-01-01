using System.Globalization;
using System.IO.Compression;
using System.Text;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/IMG/embedded-objects</c>, converted whole: what a page shows of an embedded object, of a
/// control and of a picture in the legacy drawing, and what the report says of each (FS-03 §14.3).
/// </summary>
/// <remarks>
/// The tables say what this program does. What Excel 16.0.20625 prints of the same workbook is in the
/// fixture's README. The workbook is written from the tables, only when <c>RENDLIO_WRITE_FIXTURES=1</c>.
/// </remarks>
public sealed class EmbeddedObjectsConversionTests
{
    private const string Fixture = "IMG/embedded-objects";

    private const string Filled = """filled="t" fillcolor="#ffcccc" stroked="t" strokecolor="blue" strokeweight="3pt" """;

    /// <summary>The place of an object is two columns wide and four rows high, three side by side.</summary>
    private const int Across = 3;

    /// <summary>
    /// Sheet <c>Objects</c>, one a place. The shape's id is <c>_x0000_s</c> and 1025 plus the row.
    /// </summary>
    private static readonly Row[] Rows =
    [
        new("picture", "rendered") { Picture = "64x32" },
        new("picture in a box", "rendered", Fill: "#ffccccff", Line: "3 #0000ffff") { Attributes = Filled, Picture = "64x32" },
        new("cropped", "rendered") { Crop = """cropleft=".25" cropright="16384f" cropbottom="50%" """, Picture = "32x16" },

        // What the worksheet says of the picture and the place counts before the legacy drawing.
        new("picture and place of the sheet", "rendered") { Elsewhere = true, Properties = """ r:id="rId7" """, Picture = "2x2" },
        new("box alone", "rendered", Fill: "#ffffe1ff", Line: "1.5 #00ff00ff")
        {
            Attributes = """filled="t" fillcolor="infoBackground [80]" stroked="t" strokecolor="#0f0" strokeweight="2px" """,
        },
        new("window colours", "rendered", Fill: "#ffffffff", Line: "0.75 #000000ff")
        {
            Attributes = """filled="t" fillcolor="window [65]" stroked="t" strokecolor="windowText [64]" """,
        },

        // The type of a control forbids a fill and a line.
        new("type without a box", "rendered") { Type = 201, Attributes = Filled, Picture = "64x32" },
        new("gradient and dashes", "approximated", Fill: "#ffccccff", Line: "3 #0000ffff")
        {
            Attributes = Filled,
            Inner = """<v:fill color2="blue" type="gradient"/><v:stroke dashstyle="dash"/>""",
        },
        new("half transparent", "rendered", Fill: "#ffcccc80", Line: "3 #0000ffff") { Attributes = Filled, Inner = """<v:fill opacity=".5"/>""" },

        // An offset longer than its column is wide ends with the column.
        new("offsets too long", "rendered", Fill: "#ffccccff", Line: "3 #0000ffff") { Attributes = Filled, Offsets = (500, 300), Narrow = true },
        new("not printed, by the sheet", "skipped") { Attributes = Filled, Properties = """ print="0" r:id="rId7" """ },
        new("not printed, by the shape", "skipped") { Attributes = Filled, Client = "<x:PrintObject>False</x:PrintObject>" },
        new("printed, by the sheet", "rendered") { Properties = """ r:id="rId7" """, Client = "<x:PrintObject>False</x:PrintObject>", Picture = "2x2" },

        // Where the worksheet names no picture, the rest of what it says does not count.
        new("no picture of the sheet", "rendered") { Properties = """ print="0" """, Picture = "64x32" },
        new("hidden", "skipped") { Attributes = Filled, Style = ";visibility:hidden" },
        new("shape without a type", "skipped") { Type = 0, Attributes = Filled },
        new("object without a shape", "skipped") { Shaped = false },
        new("picture without an object", "rendered") { Object = false, Picture = "64x32" },
        new("metafile in a box", "unsupported", Fill: "#ffccccff", Line: "3 #0000ffff") { Attributes = Filled, Media = "rId3" },
        new("metafile", "unsupported") { Media = "rId3" },
        new("in a group", "unsupported") { Attributes = Filled, Grouped = true, Lost = true },
        new("button", "skipped") { Object = false, Kind = "Button", Client = "<x:PrintObject>False</x:PrintObject>" },
        new("check box", "rendered", Fill: "#ffffffff", Line: "0.75 #000000ff")
        {
            Object = false,
            Kind = "Checkbox",
            Type = 201,
            Attributes = """filled="t" """,
            Inside = ["fill #000000ff", "fill #ffffffff"],
        },
    ];

    private static string InputPath => ImgGoldenTests.InputPath(Fixture);

    /// <summary>Column and row of a place, both from nought: the top left cell of the object.</summary>
    private static (int Column, int Row) Place(int at) => (1 + (3 * (at % Across)), 2 + (6 * (at / Across)));

    [Fact]
    public void Rewrites_the_workbook_only_when_asked()
    {
        if (string.Equals(Environment.GetEnvironmentVariable("RENDLIO_WRITE_FIXTURES"), "1", StringComparison.Ordinal))
        {
            Directory.CreateDirectory(RepoPaths.Fixture(Fixture));
            File.WriteAllBytes(InputPath, Workbook());
        }

        File.ReadAllBytes(InputPath).ShouldBe(Workbook(), "the committed bytes are the generator's");
    }

    /// <summary>Every object at its place: its fill, its picture over it, and its line on top.</summary>
    [Fact]
    public void An_object_is_its_fill_its_picture_and_its_line()
    {
        (IrPage page, _) = Convert(0);
        for (int at = 0; at < Rows.Length; at++)
        {
            Row row = Rows[at];
            IrOp[] here = [.. page.Ops.Where(op => Box(op) is { } box && Holds(Area(at), box))];

            string[] expected =
            [
                .. row.Fill is { } fill && !row.Lost ? [$"fill {fill}"] : Array.Empty<string>(),
                .. row.Picture is { } picture ? [$"picture {picture}"] : Array.Empty<string>(),
                .. row.Line is { } line && !row.Lost ? [$"line {line}"] : Array.Empty<string>(),
                .. row.Inside,
            ];
            here.Select(op => Describe(op, _ir!)).ShouldBe(expected, row.Name);

            // Excel's place, to three quarters of a point. The line is all outside, whatever its width.
            foreach (IrOp op in here.SkipLast(row.Inside.Count))
            {
                IrRect box = Box(op)!.Value;
                IrRect place = Area(at);
                double outside = op is IrStrokePathOp stroke ? stroke.WidthPt / 2.0 : 0.0;
                double left = (row.Narrow ? place.X + ColumnPt : place.X) - outside;
                double top = (row.Narrow ? place.Y + RowPt : place.Y) - outside;
                box.X.ShouldBe(left, 0.75, row.Name);
                box.Y.ShouldBe(top, 0.75, row.Name);
                (box.X + box.W).ShouldBe(place.X + place.W + outside, 0.75, row.Name);
                (box.Y + box.H).ShouldBe(place.Y + place.H + outside, 0.75, row.Name);
            }
        }
    }

    /// <summary>On a page at half size the line is half as wide. Where it lies there is out of Excel's PDF.</summary>
    [Fact]
    public void A_line_is_as_wide_as_the_scale_of_the_page_makes_it()
    {
        using var scratch = new OutputDirectory();
        string half = Path.Combine(scratch.FullPath, "half.xlsx");
        File.WriteAllBytes(half, Workbook(""" scale="50" """));

        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: half);
        IrStrokePathOp line = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)))
            .Pages[0].Ops.OfType<IrStrokePathOp>().First();

        line.WidthPt.ShouldBe(1.5);
        IrRect box = Box(line).ShouldNotBeNull();
        box.X.ShouldBe(125.5, 0.2);
        box.Y.ShouldBe(49.9, 0.2);
        (box.X + box.W).ShouldBe(172.2, 0.2);
        (box.Y + box.H).ShouldBe(80.7, 0.2);
    }

    /// <remarks>Asked of a <c>diagnose</c>, which counts what is drawn as well.</remarks>
    [Fact]
    public void Every_object_has_one_entry_that_says_what_became_of_it()
    {
        CompatibilityReport report = Diagnose();
        for (int at = 0; at < Rows.Length; at++)
        {
            string id = Rows[at].Kind == "Pict" ? Features.F_PARSE_EmbeddedObjects : Features.F_LAY_FormControl;
            Statuses(report, id, "Objects", Id(1025, at)).ShouldBe([Rows[at].Status], Rows[at].Name);
        }

        string[] lost = [.. Named(report, "W1021").Order(StringComparer.Ordinal)];
        lost.ShouldBe([Id(1025, 18), Id(1025, 19), Id(1025, 20)]);
        report.Warnings.Single(static warning => warning.Code == "W3023").Message
            .ShouldContain("v:fill/@type, v:stroke/@dashstyle");
        report.Result.ExitCode.ShouldBe(2);
    }

    /// <summary>
    /// An object whose picture the worksheet names is painted where its stand-in is among the shapes of the
    /// drawing part; any other is on top, by its <c>z-index</c>. A stand-in for nothing is a shape like any
    /// other.
    /// </summary>
    [Fact]
    public void An_object_is_painted_where_its_stand_in_stands_among_the_shapes()
    {
        (IrPage page, CompatibilityReport report) = Convert(1);

        page.Ops.Select(op => Describe(op, _ir!)).Where(static text => text.StartsWith("fill #", StringComparison.Ordinal) && text != "fill #ffffffff")
            .ShouldBe(["fill #111111ff", "fill #00ff00ff", "fill #222222ff", "fill #555555ff", "fill #ff00ffff", "fill #ffff00ff", "fill #00ffffff"]);
        Statuses(Diagnose(), Features.F_PARSE_EmbeddedObjects, "Order", "Object 1").ShouldBe(["rendered"]);
        report.Features.SelectMany(static entry => entry.Locations).ShouldNotContain(static location => location.ObjectId == "Object 2");
        Statuses(report, Features.F_LAY_Shape, "Order", "Hidden stand-in").ShouldBe(["skipped"]);
    }

    /// <summary>
    /// Sheet <c>Places</c>, from the first painted to the last: an object between the two shapes it is grouped
    /// with; one that no legacy shape shows, in the box of its stand-in and under the shape behind that; one
    /// that only the worksheet knows, above the shapes; and both of two legacy shapes with one id.
    /// </summary>
    [Fact]
    public void An_object_in_a_group_without_a_shape_or_with_the_id_of_another_is_there()
    {
        (IrPage page, CompatibilityReport report) = Convert(2);

        // The white is the page's own and that of the text box.
        page.Ops.Where(static op => op is IrImageOp or IrFillRectOp or IrFillPathOp or IrStrokePathOp).Select(op => Describe(op, _ir!))
            .Where(static text => text != "fill #ffffffff").ShouldBe(
        [
            "fill #111111ff", "fill #00ff00ff", "picture 2x2", "fill #222222ff",
            "fill #333333ff",
            "fill #ffcc00ff", "picture 2x2", "line 3 #cc0000ff",
            "fill #444444ff",
            "fill #ff00ffff", "fill #00ffffff",
            "picture 2x2",
        ]);
        IrRect[] pictures = [.. page.Ops.OfType<IrImageOp>().Select(static op => op.Rect)];
        (int Column, int Row)[] places = [(2, 3), (1, 10), (5, 10)];
        pictures.Length.ShouldBe(places.Length);
        foreach ((IrRect picture, (int column, int row)) in pictures.Zip(places))
        {
            picture.X.ShouldBe(36.0 + (ColumnPt * column), 0.75);
            picture.Y.ShouldBe(36.0 + (RowPt * row), 0.75);
            picture.W.ShouldBe(2.0 * ColumnPt, 0.75);
            picture.H.ShouldBe(3.0 * RowPt, 0.75);
        }

        // Nothing of the objects is missing, and nobody says so.
        report.Features.Where(static entry => entry.Locations.Any(static location => location.Sheet == "Places"))
            .Select(static entry => $"{entry.Id} {entry.Status}").ShouldBe([$"{Features.F_LAY_Textbox} {FeatureStatus.Approximated}"]);
    }

    /// <summary>
    /// A formula is one line: the fraction with a slash, the exponent raised, in brackets what is more than
    /// a word, and the letters the plain ones.
    /// </summary>
    [Fact]
    public void A_formula_of_a_text_box_is_one_line_of_text()
    {
        (IrPage page, CompatibilityReport report) = Convert(1);

        string text = string.Concat(page.Ops.OfType<IrTextOp>().Select(static op => op.Unicode));
        text.ShouldContain("before ex=1+x/(n+1) after");
        Statuses(report, Features.F_LAY_Textbox, "Order", "Formula").ShouldBe(["approximated"]);

        // The exponent of the exponent, the two and a half, the accent and the two rows of a bracket.
        string.Concat(_ir!.Pages[2].Ops.OfType<IrTextOp>().Select(static op => op.Unicode))
            .ShouldContain("line e-x^2=2(1/2)ŷ(n; k) end");
    }

    /// <summary>What a <c>diagnose</c> says of the objects, without a page, is what a conversion says.</summary>
    [Fact]
    public void A_diagnose_says_the_same()
    {
        (_, CompatibilityReport converted) = Convert(0);

        Entries(Diagnose()).ShouldBe(Entries(converted));

        static string[] Entries(CompatibilityReport report) =>
        [
            .. report.Features
                .Where(static entry => entry.Status != FeatureStatus.Rendered && entry.Id is Features.F_PARSE_EmbeddedObjects or Features.F_LAY_FormControl or Features.F_IMG_Metafile)
                .Select(static entry => $"{entry.Id} {entry.Status} {entry.Count}"),
        ];
    }

    /// <summary>
    /// Two conversions write the same bytes and say the same, also under a culture that writes numbers another
    /// way or folds an <c>i</c> to another letter: the lengths, parts and colours of a legacy drawing are words
    /// and numbers in plain text.
    /// </summary>
    /// <param name="format">The output format.</param>
    /// <param name="culture">The second run's culture.</param>
    [Theory]
    [InlineData(OutputFormat.Pdf, "")]
    [InlineData(OutputFormat.PdfA, "de-DE")]
    [InlineData(OutputFormat.Pdf, "tr-TR")]
    public void Every_run_writes_the_same_bytes_and_says_the_same(OutputFormat format, string culture)
    {
        using ConversionRunResult first = ConversionRun.Run(ConversionRun.Options(format: format), path: InputPath);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            using ConversionRunResult second = ConversionRun.Run(ConversionRun.Options(format: format), path: InputPath);

            second.Pdf.SequenceEqual(first.Pdf).ShouldBeTrue(culture);
            Said(second).ShouldBe(Said(first), culture);
            Said(first).ShouldNotBeEmpty();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        static string[] Said(ConversionRunResult run) =>
        [
            .. run.Report.Features.Select(static entry => $"{entry.Id} {entry.Status} {entry.Count} {entry.Detail} {string.Join(' ', entry.Locations)}"),
            .. run.Report.Warnings.Select(static warning => $"{warning.Code} {warning.Message}"),
        ];
    }

    private static CompatibilityReport Diagnose() => ConversionEngine.Convert(
        ConversionRun.Request(InputPath, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
        WorkbookInspection.ForFile(InputPath, RecalcEngineSources.None),
        static _ => { }).Report;

    private DocumentIr? _ir;

    private (IrPage Page, CompatibilityReport Report) Convert(int sheet)
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: InputPath);
        _ir = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        _ir.Pages.Count.ShouldBe(3);
        return (_ir.Pages[sheet], run.Report);
    }

    private static string Id(int first, int at) => "_x0000_s" + (first + at).ToString(CultureInfo.InvariantCulture);

    private static string[] Statuses(CompatibilityReport report, string id, string sheet, string name) =>
    [
        .. report.Features
            .Where(entry => entry.Id == id && entry.Locations.Any(location => location.Sheet == sheet && location.ObjectId == name))
            .Select(static entry => entry.Status.ToString().ToLowerInvariant()),
    ];

    private static IEnumerable<string> Named(CompatibilityReport report, string code) => report.Warnings
        .Where(warning => warning.Code == code)
        .Select(static warning => warning.Location?.ObjectId ?? string.Empty);

    /// <summary>
    /// Where Excel prints a place, out of its PDF. The margins are half an inch; two columns of width 8 are
    /// 90.3 pt wide there and four rows of 15 pt 58.1 pt high.
    /// </summary>
    private static IrRect Area(int at)
    {
        (int column, int row) = Place(at);
        return new IrRect(36.0 + (ColumnPt * column), 36.0 + (RowPt * row), 2.0 * ColumnPt, 4.0 * RowPt);
    }

    private const double ColumnPt = 90.3 / 2.0;
    private const double RowPt = 58.1 / 4.0;

    private static bool Holds(IrRect place, IrRect box) =>
        box.X > place.X - 5.0 && box.Y > place.Y - 5.0
        && box.X + box.W < place.X + place.W + 5.0 && box.Y + box.H < place.Y + place.H + 5.0;

    private static IrRect? Box(IrOp op) => op switch
    {
        IrFillRectOp fill => fill.Rect,
        IrImageOp image => image.Rect,
        IrStrokePathOp { Path: [{ Args: [double left, double top] }, _, { Args: [double right, double bottom] }, ..] } =>
            new IrRect(left, top, right - left, bottom - top),
        _ => null,
    };

    private static string Describe(IrOp op, DocumentIr document) => op switch
    {
        IrFillRectOp fill => "fill " + new Rgba(fill.Rgba),
        IrFillPathOp path => "fill " + new Rgba(path.Rgba),
        IrImageOp image => "picture " + Size(document.Images.Single(one => one.Id == image.ImageId).Bytes),
        IrStrokePathOp line => string.Create(CultureInfo.InvariantCulture, $"line {line.WidthPt:0.##} {new Rgba(line.Rgba)}"),
        _ => op.GetType().Name,
    };

    private static string Size(byte[] image)
    {
        ImageHeader.TryRead(image, out ImageHeader header).ShouldBeTrue();
        return string.Create(CultureInfo.InvariantCulture, $"{header.Width}x{header.Height}");
    }

    /// <summary>One object: how the workbook states it, and what is drawn and said of it.</summary>
    /// <param name="Name">What the cell above it says.</param>
    /// <param name="Status">Its status in the report.</param>
    /// <param name="Fill">The colour of its fill.</param>
    /// <param name="Line">The width and the colour of its line.</param>
    private sealed record Row(string Name, string Status, string? Fill = null, string? Line = null)
    {
        internal string? Picture { get; init; }

        internal string Attributes { get; init; } = string.Empty;

        internal string Inner { get; init; } = string.Empty;

        internal string Crop { get; init; } = string.Empty;

        internal string Client { get; init; } = string.Empty;

        internal string Style { get; init; } = string.Empty;

        internal string Kind { get; init; } = "Pict";

        internal int Type { get; init; } = 75;

        /// <summary>The picture's relationship in the legacy drawing, where it is not the picture of 64 × 32.</summary>
        internal string? Media { get; init; }

        /// <summary>The attributes of an <c>objectPr</c>; none for an object as Excel 2007 writes it.</summary>
        internal string? Properties { get; init; }

        internal (int X, int Y) Offsets { get; init; }

        internal bool Narrow { get; init; }

        internal bool Elsewhere { get; init; }

        internal bool Grouped { get; init; }

        internal bool Object { get; init; } = true;

        internal bool Shaped { get; init; } = true;

        /// <summary>What is drawn inside the place, over the rest.</summary>
        internal IReadOnlyList<string> Inside { get; init; } = [];

        /// <summary>Whether nothing at all is drawn of what the row states.</summary>
        internal bool Lost { get; init; }
    }

    private static byte[] Workbook(string setup = "")
    {
        const string Head = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Package = "http://schemas.openxmlformats.org/package/2006/";
        const string Spreadsheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
        const string Markup = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        const string Anchors = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
        const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
        const string Drawing2010 = "http://schemas.microsoft.com/office/drawing/2010/main";
        const string Math = "http://schemas.openxmlformats.org/officeDocument/2006/math";

        const string Styles = $"""{Head}<styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";

        // The object itself: a workbook with one empty sheet.
        byte[] inner = Package1(
            $"""<sheet name="Sheet1" sheetId="1" r:id="rId1"/>""",
            Relation("rId1", "worksheet", "worksheets/sheet1.xml"),
            string.Empty,
            [ZipEntrySpec.Text("xl/worksheets/sheet1.xml", $"""{Head}<worksheet xmlns="{Main}"><sheetData/></worksheet>""")]);

        string embedded = Relation("rId4", "package", "../embeddings/Microsoft_Excel_Worksheet.xlsx");
        return Package1(
            """<sheet name="Objects" sheetId="1" r:id="rId1"/><sheet name="Order" sheetId="2" r:id="rId2"/><sheet name="Places" sheetId="3" r:id="rId3"/>""",
            Relation("rId1", "worksheet", "worksheets/sheet1.xml") + Relation("rId2", "worksheet", "worksheets/sheet2.xml") + Relation("rId3", "worksheet", "worksheets/sheet3.xml"),
            $"""<Default Extension="vml" ContentType="application/vnd.openxmlformats-officedocument.vmlDrawing"/><Default Extension="xlsx" ContentType="{Spreadsheet}sheet"/><Default Extension="png" ContentType="image/png"/><Default Extension="emf" ContentType="image/x-emf"/><Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/><Override PartName="/xl/drawings/drawing2.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/>""",
            [
                Sheet(1, Objects()),
                Relations("worksheets/_rels/sheet1.xml.rels", Relation("rId3", "vmlDrawing", "../drawings/vmlDrawing1.vml") + embedded + Relation("rId7", "image", "../media/image2.png")),
                ZipEntrySpec.Text("xl/drawings/vmlDrawing1.vml", Legacy(string.Concat(Enumerable.Range(0, Rows.Length).Where(static at => Rows[at].Shaped).Select(Shape)))),
                Relations("drawings/_rels/vmlDrawing1.vml.rels", Relation("rId1", "image", "../media/image1.png") + Relation("rId3", "image", "../media/image3.emf")),
                Sheet(2, Order()),
                Relations("worksheets/_rels/sheet2.xml.rels", Relation("rId2", "drawing", "../drawings/drawing1.xml") + Relation("rId3", "vmlDrawing", "../drawings/vmlDrawing2.vml") + embedded + Relation("rId7", "image", "../media/image2.png")),
                ZipEntrySpec.Text("xl/drawings/drawing1.xml", Shapes()),
                ZipEntrySpec.Text("xl/drawings/vmlDrawing2.vml", Legacy(
                    Painted(2049, "lime", (2, 3), 1) + Painted(2050, "aqua", (6, 7), 9) + Painted(2051, "yellow", (5, 6), 5) + Painted(2052, "fuchsia", (4, 5), 3))),
                Sheet(3, Places()),
                Relations("worksheets/_rels/sheet3.xml.rels", Relation("rId2", "drawing", "../drawings/drawing2.xml") + Relation("rId3", "vmlDrawing", "../drawings/vmlDrawing3.vml") + embedded + Relation("rId7", "image", "../media/image2.png")),
                ZipEntrySpec.Text("xl/drawings/drawing2.xml", ShapesOfPlaces()),
                ZipEntrySpec.Text("xl/drawings/vmlDrawing3.vml", Legacy(
                    PaintedAt(3073, "lime", (2, 3), 1) + PaintedAt(3076, "fuchsia", (1, 17), 2) + PaintedAt(3076, "aqua", (4, 17), 3))),
                new ZipEntrySpec("xl/embeddings/Microsoft_Excel_Worksheet.xlsx", inner),
                new ZipEntrySpec("xl/media/image1.png", Media("IMG/picture-crop", "image1.png")),
                new ZipEntrySpec("xl/media/image2.png", Media("IMG/anchored-pictures", "image1.png")),
                new ZipEntrySpec("xl/media/image3.emf", Media("IMG/vector-metafile", "image1.emf")),
            ]);

        static byte[] Package1(string sheets, string relationships, string types, ZipEntrySpec[] parts) => ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", $"""{Head}<Types xmlns="{Package}content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="{Spreadsheet}sheet.main+xml"/>{string.Concat(parts.Where(static part => part.Name.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal)).Select(static part => $"""<Override PartName="/{part.Name}" ContentType="{Spreadsheet}worksheet+xml"/>"""))}<Override PartName="/xl/styles.xml" ContentType="{Spreadsheet}styles+xml"/>{types}</Types>"""),
            ZipEntrySpec.Text("_rels/.rels", $"""{Head}<Relationships xmlns="{Package}relationships">{Relation("rId1", "officeDocument", "xl/workbook.xml")}</Relationships>"""),
            ZipEntrySpec.Text("xl/workbook.xml", $"""{Head}<workbook xmlns="{Main}" xmlns:r="{Office}"><sheets>{sheets}</sheets></workbook>"""),
            Relations("_rels/workbook.xml.rels", relationships + Relation("rId9", "styles", "styles.xml")),
            ZipEntrySpec.Text("xl/styles.xml", Styles),
            .. parts,
        ]);

        static string Relation(string id, string type, string target) =>
            $"""<Relationship Id="{id}" Type="{Office}/{type}" Target="{target}"/>""";

        static ZipEntrySpec Relations(string name, string relationships) => ZipEntrySpec.Text(
            "xl/" + name, $"""{Head}<Relationships xmlns="{Package}relationships">{relationships}</Relationships>""");

        static byte[] Media(string fixture, string name)
        {
            using ZipArchive archive = ZipFile.OpenRead(ImgGoldenTests.InputPath(fixture));
            using Stream part = archive.GetEntry("xl/media/" + name).ShouldNotBeNull().Open();
            using var bytes = new MemoryStream();
            part.CopyTo(bytes);
            return bytes.ToArray();
        }

        static ZipEntrySpec Sheet(int number, string body) => ZipEntrySpec.Text(
            Invariant($"xl/worksheets/sheet{number}.xml"),
            $"""{Head}<worksheet xmlns="{Main}" xmlns:r="{Office}" xmlns:mc="{Markup}" xmlns:xdr="{Anchors}"><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="15"/><cols><col min="1" max="10" width="8" customWidth="1"/></cols>{body}</worksheet>""");

        string Page(string drawing) =>
            $"""<pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/><pageSetup paperSize="9"{setup}/>{drawing}<legacyDrawing r:id="rId3"/>""";

        string Objects()
        {
            var cells = new StringBuilder();
            var objects = new StringBuilder();
            for (int at = 0; at < Rows.Length; at++)
            {
                (int column, int row) = Place(at);
                if (at % Across == 0)
                {
                    cells.Append(Invariant($"""<row r="{row}">"""));
                }

                cells.Append(Invariant($"""<c r="{(char)('A' + column)}{row}" t="inlineStr"><is><t>{Rows[at].Name}</t></is></c>"""));
                if (at % Across == Across - 1 || at == Rows.Length - 1)
                {
                    cells.Append("</row>");
                }

                if (Rows[at].Object)
                {
                    objects.Append(Object(1025 + at, Rows[at].Properties, Place(at)));
                }
            }

            return $"<sheetData>{cells}</sheetData>{Page(string.Empty)}<oleObjects>{objects}</oleObjects>";
        }

        // As Excel writes it since 2010; its fallback is what Excel 2007 wrote.
        static string Object(int id, string? properties, (int Column, int Row) place, int height = 4)
        {
            string plain = Invariant($"""<oleObject progId="Excel.Sheet.12" shapeId="{id}" r:id="rId4"/>""");
            return properties is null
                ? plain
                : Invariant($"""<mc:AlternateContent><mc:Choice Requires="x14" xmlns:x14="http://schemas.microsoft.com/office/spreadsheetml/2009/9/main"><oleObject progId="Excel.Sheet.12" shapeId="{id}" r:id="rId4"><objectPr defaultSize="0"{properties.TrimEnd()}><anchor moveWithCells="1"><from><xdr:col>{place.Column}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{place.Row}</xdr:row><xdr:rowOff>0</xdr:rowOff></from><to><xdr:col>{place.Column + 2}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{place.Row + height}</xdr:row><xdr:rowOff>0</xdr:rowOff></to></anchor></objectPr></oleObject></mc:Choice><mc:Fallback>{plain}</mc:Fallback></mc:AlternateContent>""");
        }

        static string Shape(int at)
        {
            Row one = Rows[at];
            (int column, int row) = one.Elsewhere ? (0, 0) : Place(at);
            string type = one.Type == 0 ? string.Empty : Invariant($" type=\"#_x0000_t{one.Type}\"");
            string image = one.Picture is null && one.Media is null
                ? string.Empty
                : $"""<v:imagedata o:relid="{one.Media ?? "rId1"}" o:title="" {one.Crop}/>""";
            string shape = Invariant($"""<v:shape id="{Id(1025, at)}"{type} style='position:absolute;width:10pt;height:10pt;z-index:{at + 1}{one.Style}' {one.Attributes}>{one.Inner}{image}<x:ClientData ObjectType="{one.Kind}"><x:SizeWithCells/><x:Anchor>{column}, {one.Offsets.X}, {row}, {one.Offsets.Y}, {column + 2}, 0, {row + 4}, 0</x:Anchor>{one.Client}{(one.Kind == "Pict" ? "<x:CF>Pict</x:CF><x:AutoPict/>" : string.Empty)}</x:ClientData></v:shape>""");
            return one.Grouped
                ? Invariant($"""<v:group id="_x0000_s1100" style='position:absolute;margin-left:90pt;margin-top:570pt;width:90pt;height:60pt;z-index:{at + 1}' coordorigin="1,1" coordsize="100,100">{shape}<x:ClientData ObjectType="Group"><x:Anchor>{column}, 0, {row}, 0, {column + 2}, 0, {row + 4}, 0</x:Anchor></x:ClientData></v:group>""")
                : shape;
        }

        static string Painted(int id, string colour, (int From, int To) place, int order) => Invariant(
            $"""<v:shape id="_x0000_s{id}" type="#_x0000_t75" style='position:absolute;width:10pt;height:10pt;z-index:{order}' filled="t" fillcolor="{colour}"><x:ClientData ObjectType="Pict"><x:SizeWithCells/><x:Anchor>{place.From}, 0, {place.From}, 0, {place.To + 1}, 0, {place.To + 2}, 0</x:Anchor><x:CF>Pict</x:CF><x:AutoPict/></x:ClientData></v:shape>""");

        static string PaintedAt(int id, string colour, (int Column, int Row) place, int order) => Invariant(
            $"""<v:shape id="_x0000_s{id}" type="#_x0000_t75" style='position:absolute;width:10pt;height:10pt;z-index:{order}' filled="t" fillcolor="{colour}"><x:ClientData ObjectType="Pict"><x:SizeWithCells/><x:Anchor>{place.Column}, 0, {place.Row}, 0, {place.Column + 2}, 0, {place.Row + 3}, 0</x:Anchor><x:CF>Pict</x:CF><x:AutoPict/></x:ClientData></v:shape>""");

        static string Legacy(string shapes) =>
            $"""<xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:x="urn:schemas-microsoft-com:office:excel"><o:shapelayout v:ext="edit"><o:idmap v:ext="edit" data="1"/></o:shapelayout><v:shapetype id="_x0000_t75" coordsize="21600,21600" o:spt="75" o:preferrelative="t" path="m@4@5l@4@11@9@11@9@5xe" filled="f" stroked="f"><v:stroke joinstyle="miter"/><v:formulas><v:f eqn="if lineDrawn pixelLineWidth 0"/><v:f eqn="sum @0 1 0"/><v:f eqn="sum 0 0 @1"/><v:f eqn="prod @2 1 2"/><v:f eqn="prod @3 21600 pixelWidth"/><v:f eqn="prod @3 21600 pixelHeight"/><v:f eqn="sum @0 0 1"/><v:f eqn="prod @6 1 2"/><v:f eqn="prod @7 21600 pixelWidth"/><v:f eqn="sum @8 21600 0"/><v:f eqn="prod @7 21600 pixelHeight"/><v:f eqn="sum @10 21600 0"/></v:formulas><v:path o:extrusionok="f" gradientshapeok="t" o:connecttype="rect"/><o:lock v:ext="edit" aspectratio="t"/></v:shapetype><v:shapetype id="_x0000_t201" coordsize="21600,21600" o:spt="201" path="m,l,21600r21600,l21600,xe"><v:stroke joinstyle="miter"/><v:path shadowok="f" o:extrusionok="f" strokeok="f" fillok="f" o:connecttype="rect"/><o:lock v:ext="edit" shapetype="t"/></v:shapetype>{shapes}</xml>""";

        string Order() =>
            $"""<sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>one over the other</t></is></c></row></sheetData>{Page("""<drawing r:id="rId2"/>""")}<oleObjects>{Object(2049, """ r:id="rId7" """, (2, 2), height: 3)}{Object(2052, null, default)}</oleObjects>""";

        // An object in a group, one as Apache POI writes it, one that only the worksheet knows, and one id twice.
        string Places() =>
            $"""<sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>in a group, without a shape, twice</t></is></c></row></sheetData>{Page("""<drawing r:id="rId2"/>""")}<oleObjects>{Object(3073, """ r:id="rId7" """, (2, 3), height: 3)}{Object(3074, """ r:id="rId7" """, (1, 10), height: 3)}{Object(3075, """ r:id="rId7" """, (5, 10), height: 3)}{Object(3076, null, default)}</oleObjects>""";

        static string ShapesOfPlaces() =>
            $"""{Head}<xdr:wsDr xmlns:xdr="{Anchors}" xmlns:a="{Drawing}">"""
            + Together()
            + Rectangle(5, "After the group", "333333", (3, 4))
            + Choice(Rectangle(3074, "Object 2", "FFCC00", (1, 13), standsFor: "_x0000_s3074", inner: """<a:ln w="38100"><a:solidFill><a:srgbClr val="CC0000"/></a:solidFill></a:ln>"""))
            + Rectangle(6, "Over the object", "444444", (2, 11))
            + Choice(Rectangle(7, "Formulas", "FFFFFF", (1, 22), text: Formulas(), wide: true))
            + "</xdr:wsDr>";

        // One member under the object and one over it, in the places that Excel gave them when it made the group. The
        // members have to fill the group to the last unit, else Excel does not open the workbook.
        static string Together()
        {
            const string From = "<xdr:from><xdr:col>1</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>2</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>";
            const string To = "<xdr:to><xdr:col>5</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>7</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>";
            const string Place = """<a:xfrm><a:off x="566057" y="370114"/><a:ext cx="2264229" cy="925286"/><a:chOff x="566057" y="370114"/><a:chExt cx="2264229" cy="925286"/></a:xfrm>""";
            return $"""<xdr:twoCellAnchor>{From}{To}<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="4" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr><xdr:grpSpPr>{Place}</xdr:grpSpPr>"""
                + Member(2, "Below", "111111", (566057, 370114, 1132114, 555172))
                + Choice(Member(3073, "Object 1", "FFFFFF", (1132114, 555171, 1132115, 555172), hidden: true, standsFor: "_x0000_s3073"))
                + Member(3, "Above", "222222", (1698171, 740229, 1132115, 555171))
                + "</xdr:grpSp><xdr:clientData/></xdr:twoCellAnchor>";
        }

        static string Member(int id, string name, string colour, (int X, int Y, int Width, int Height) at, bool hidden = false, string? standsFor = null) => Body(
            id, name, colour, Invariant($"""<a:xfrm><a:off x="{at.X}" y="{at.Y}"/><a:ext cx="{at.Width}" cy="{at.Height}"/></a:xfrm>"""), hidden, standsFor);

        // The stand-ins of two objects lie between two shapes. Two more stand for a shape that is not there.
        static string Shapes() =>
            $"""{Head}<xdr:wsDr xmlns:xdr="{Anchors}" xmlns:a="{Drawing}">"""
            + Rectangle(2, "Below", "111111", (1, 2))
            + Choice(Rectangle(2049, "Object 1", "FFFFFF", (2, 3), hidden: true, standsFor: "_x0000_s2049"))
            + Choice(Rectangle(2052, "Object 2", "FFFFFF", (4, 4), hidden: true, standsFor: "_x0000_s2052"))
            + Rectangle(3, "Above", "222222", (3, 4))
            + Choice(Rectangle(4, "Stand-in for nothing", "555555", (1, 12), standsFor: "_x0000_s3000"))
            + Choice(Rectangle(5, "Hidden stand-in", "666666", (1, 16), hidden: true, standsFor: "_x0000_s3001"))
            + Choice(Rectangle(6, "Formula", "FFFFFF", (1, 20), text: Formula(), wide: true))
            + "</xdr:wsDr>";

        static string Choice(string anchor) =>
            $"""<mc:AlternateContent xmlns:mc="{Markup}"><mc:Choice xmlns:a14="{Drawing2010}" Requires="a14">{anchor}</mc:Choice><mc:Fallback/></mc:AlternateContent>""";

        static string Rectangle(int id, string name, string colour, (int Column, int Row) at, bool hidden = false, string? standsFor = null, string text = "", bool wide = false, string inner = "")
        {
            string shape = Body(id, name, colour, string.Empty, hidden, standsFor, text, inner);
            return Invariant($"""<xdr:twoCellAnchor><xdr:from><xdr:col>{at.Column}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{at.Row}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:to><xdr:col>{at.Column + (wide ? 5 : 2)}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{at.Row + 3}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>{shape}<xdr:clientData/></xdr:twoCellAnchor>""");
        }

        static string Body(int id, string name, string colour, string place, bool hidden, string? standsFor, string text = "", string inner = "")
        {
            string extension = standsFor is null
                ? string.Empty
                : $$"""<a:extLst><a:ext uri="{63B3BB69-23CF-44E3-9099-C40C66FF867C}"><a14:compatExt spid="{{standsFor}}"/></a:ext></a:extLst>""";
            return Invariant($"""<xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="{id}" name="{name}"{(hidden ? " hidden=\"1\"" : string.Empty)}>{extension}</xdr:cNvPr><xdr:cNvSpPr{(text.Length > 0 ? " txBox=\"1\"" : string.Empty)}/></xdr:nvSpPr><xdr:spPr>{place}<a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="{colour}"/></a:solidFill>{inner}</xdr:spPr>{text}</xdr:sp>""");
        }

        // e to the power of x, equals one plus x over n plus one; the letters as Excel writes them.
        static string Formula()
        {
            string fraction = $"<m:f><m:num>{Letters("\U0001D465")}</m:num><m:den>{Letters("\U0001D45B+1")}</m:den></m:f>";
            return Text("before ", Power(Letters("\U0001D452"), Letters("\U0001D465")) + Letters("=1+") + fraction, " after");
        }

        // What a line says otherwise if it only leaves the two dimensions out: a power in a power, two and a half,
        // a letter with an accent, n over k, and a part that is not shown.
        static string Formulas() => Text(
            "line ",
            Power(Letters("e"), Letters("-") + Power(Letters("x"), Letters("2")))
                + Letters("=2") + $"<m:f><m:num>{Letters("1")}</m:num><m:den>{Letters("2")}</m:den></m:f>"
                + $"<m:acc><m:accPr><m:chr m:val=\"\u0302\"/></m:accPr><m:e>{Letters("y")}</m:e></m:acc>"
                + $"<m:d><m:e><m:f><m:fPr><m:type m:val=\"noBar\"/></m:fPr><m:num>{Letters("n")}</m:num><m:den>{Letters("k")}</m:den></m:f></m:e></m:d>"
                + $"<m:phant><m:phantPr><m:show m:val=\"0\"/></m:phantPr><m:e>{Letters("gone")}</m:e></m:phant>",
            " end");

        static string Power(string of, string to) => $"<m:sSup><m:e>{of}</m:e><m:sup>{to}</m:sup></m:sSup>";

        static string Letters(string text) =>
            $"""<m:r><a:rPr lang="en-US" sz="1100" i="1"><a:latin typeface="Cambria Math"/></a:rPr><m:t>{text}</m:t></m:r>""";

        static string Text(string before, string formula, string after) =>
            $"""<xdr:txBody><a:bodyPr wrap="square"/><a:lstStyle/><a:p><a:r><a:rPr lang="en-US" sz="1100"/><a:t>{before}</a:t></a:r><a14:m><m:oMath xmlns:m="{Math}">{formula}</m:oMath></a14:m><a:r><a:rPr lang="en-US" sz="1100"/><a:t>{after}</a:t></a:r></a:p></xdr:txBody>""";

        static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
