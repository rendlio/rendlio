using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §5.5: what a sheet that asks for black and white prints of its header and of its shapes, where one workbook
/// cannot hold every case. The cells, and one drawing of each kind, are held against Excel's own page in
/// <c>LAY/black-and-white</c>.
/// </summary>
public sealed class BlackAndWhiteTests
{
    private const string Logo = "xl/media/image1.png";

    private static readonly Rgba Red = Rgba.FromRgb(255, 0, 0);

    /// <summary>
    /// A section is black when it is one text in one look, and keeps its colours as soon as anything after its first
    /// text changes the look, be it back again (measured: every one of these sections was printed by Excel).
    /// </summary>
    [Theory]
    [InlineData("&KFF0000red", true)]
    [InlineData("&KFF0000&P of &N", true)]
    [InlineData("&KFF0000red &G", true)]
    [InlineData("&B&B&KFF0000red", true)]
    [InlineData("&KFF0000red&11", true)]
    [InlineData("&KFF0000red\n", false)]
    [InlineData("&KFF0000red&10", false)]
    [InlineData("&KFF0000red&B", false)]
    [InlineData("&KFF0000red&B&B", false)]
    [InlineData("&KFF0000red&K00FF00&KFF0000", false)]
    [InlineData("&KFF0000red&Bagain", false)]
    [InlineData("&KFF0000\nred", false)]
    [InlineData("&KFF0000one\ntwo", false)]
    public void A_header_section_is_black_only_as_one_text_in_one_look(string section, bool black)
    {
        foreach (bool asked in new[] { true, false })
        {
            // In the middle nothing stands before the section, and a draft changes nothing.
            Sheet sheet = Asked("&C" + section, blackAndWhite: asked, draft: !asked);

            IrTextOp[] texts = [.. Lay(sheet).Ir.Pages.ShouldHaveSingleItem().OutsideTheBodyClip().OfType<IrTextOp>()];

            texts.ShouldNotBeEmpty();
            texts.ShouldAllBe(text => text.Rgba == (asked && black ? Rgba.Black : Red).Value);
        }
    }

    [Fact]
    public void A_header_picture_is_grey_and_its_section_keeps_its_colours()
    {
        Sheet sheet = Asked("&C&KFF0000red&G", blackAndWhite: true) with
        {
            HeaderPictures = [new HeaderFooterPicture("CH", 20.0, 20.0, PictureSource.Embedded, Logo)],
        };

        LayoutResult laid = Lay(sheet, OneRedPixel());

        laid.Ir.Pages.ShouldHaveSingleItem().OutsideTheBodyClip().OfType<IrTextOp>().ShouldHaveSingleItem().Rgba.ShouldBe(Red.Value);
        PngDecoder.Decode(laid.Ir.Images.ShouldHaveSingleItem().Bytes.ToArray(), 100).Rgb.ShouldBe([0x36, 0x36, 0x36]);
    }

    /// <summary>Whatever fills a shape is white, and as opaque as it was: the stops of a gradient each on their own.</summary>
    [Fact]
    public void A_fill_is_white_and_as_opaque_as_it_was()
    {
        var half = ShapeColor.Of(new Rgba(0xFF000080));
        var whole = ShapeColor.Of(Red);
        var clearWhite = ShapeColor.Of(new Rgba(0xFFFFFF80));
        var white = ShapeColor.Of(Rgba.White);

        Printed(new ModelShapeFill.Solid(whole)).ShouldBe(new ModelShapeFill.Solid(white));
        Printed(new ModelShapeFill.Solid(half)).ShouldBe(new ModelShapeFill.Solid(clearWhite));
        Printed(Gradient(whole, whole)).ShouldBe(new ModelShapeFill.Solid(white));
        Printed(Gradient(whole, half)).ShouldBe(Gradient(white, clearWhite));
        Printed(new ModelShapeFill.Pattern("wdUpDiag", whole, whole)).ShouldBe(new ModelShapeFill.Solid(white));
        Printed(new ModelShapeFill.Pattern("wdUpDiag", half, whole)).ShouldBe(new ModelShapeFill.Pattern("wdUpDiag", clearWhite, white));
        Printed(new ModelShapeFill.Blip("xl/media/image1.png", BlipFillMode.Tile)).ShouldBe(new ModelShapeFill.Solid(white));

        // No fill stays none, and what is the group's is left to the group.
        Printed(ModelShapeFill.Nothing).ShouldBe(ModelShapeFill.Nothing);
        Printed(ModelShapeFill.FromGroup).ShouldBe(ModelShapeFill.FromGroup);
        Printed(null).ShouldBeNull();

        static ModelShapeFill.Gradient Gradient(ShapeColor first, ShapeColor last) =>
            new([new GradientStopEntry(0, first), new GradientStopEntry(100_000, last)], null, RotateWithShape: true, TileRect: null);
        static ModelShapeFill? Printed(ModelShapeFill? fill) => Content<ShapeContent>(Shape(fill, null, null)).Fill;
    }

    [Fact]
    public void Lines_and_texts_are_black_in_a_group_too()
    {
        ModelShapeLine dashed = ModelShapeLine.Empty with { Width = 25400, Dash = new LineDash.Preset("dash"), Fill = new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0x00FF0080))) };
        TextRunProperties yellow = TextRunProperties.Inherited with { Color = ShapeColor.Of(Rgba.FromRgb(255, 255, 0)) };
        TextRunProperties gradient = TextRunProperties.Inherited with { NonSolidFill = "gradFill" };
        TextRunProperties hollow = TextRunProperties.Inherited with { NonSolidFill = "noFill" };
        TextBody body = new(BodyProperties.Default, [new TextParagraph(null, [new TextRun.Text("a", yellow), new TextRun.Text("b", gradient), new TextRun.Text("c", hollow)], yellow)]);
        ShapeContent shape = Shape(new ModelShapeFill.Solid(ShapeColor.Of(Red)), dashed, body);
        var connector = new ConnectorContent(null, null, null, dashed, ShapeEffects.None, null, null, null);
        var group = new GroupContent(null, new ModelShapeFill.Solid(ShapeColor.Of(Red)), ShapeEffects.None, [Member(shape), Member(new GroupContent(null, null, ShapeEffects.None, [Member(connector)]))]);

        GroupContent printed = Content<GroupContent>(group);

        printed.Fill.ShouldBe(new ModelShapeFill.Solid(ShapeColor.Of(Rgba.White)));
        ShapeContent inside = printed.Members[0].Content.ShouldBeOfType<ShapeContent>();
        ModelShapeLine black = dashed with { Fill = new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0x00000080))) };
        inside.Line.ShouldBe(black);
        TextParagraph paragraph = inside.Text.ShouldNotBeNull().Paragraphs.ShouldHaveSingleItem();
        paragraph.Runs.Select(static run => run.RunProperties!.Color).ShouldBe([ShapeColor.Of(Rgba.Black), null, null]);
        paragraph.Runs.Select(static run => run.RunProperties!.NonSolidFill).ShouldBe([null, null, "noFill"]);
        paragraph.EndProperties!.Color.ShouldBe(ShapeColor.Of(Rgba.Black));
        printed.Members[1].Content.ShouldBeOfType<GroupContent>().Members[0].Content.ShouldBeOfType<ConnectorContent>().Line.ShouldBe(black);
    }

    /// <summary>
    /// Letters with a look are black as any others (measured): what fills them as opaque as it was, and the stops of a gradient
    /// each on their own, as in a shape. Their outline and their shadow are black too, and letters without a fill stay without.
    /// </summary>
    [Fact]
    public void Letters_with_a_look_are_black_too()
    {
        var half = ShapeColor.Of(new Rgba(0xFF000080));
        var whole = ShapeColor.Of(Red);
        var halfBlack = ShapeColor.Of(new Rgba(0x00000080));
        var black = ShapeColor.Of(Rgba.Black);
        ModelShapeLine line = ModelShapeLine.Empty with { Width = 12_700, Fill = new ModelShapeFill.Solid(half) };
        var shadow = new ShapeShadow(whole, 50_800, 50_800, 2_700_000);

        TextRunProperties plain = Printed("gradFill", Gradient(half, half));
        plain.Color.ShouldBe(halfBlack);
        plain.Fill.ShouldBeNull();
        plain.NonSolidFill.ShouldBeNull();
        plain.Outline.ShouldBe(line with { Fill = new ModelShapeFill.Solid(halfBlack) });
        plain.Effects.ShouldBe(ShapeEffects.None with { Shadow = shadow with { Color = black } });

        TextRunProperties fading = Printed("gradFill", Gradient(whole, half));
        fading.NonSolidFill.ShouldBe("gradFill");
        fading.Fill.ShouldBeOfType<ModelShapeFill.Gradient>().Stops.Select(static stop => stop.Color).ShouldBe([black, halfBlack]);

        Printed("pattFill", new ModelShapeFill.Pattern("wdDnDiag", whole, whole)).Color.ShouldBe(black);
        foreach (string none in new[] { "noFill", "grpFill" })
        {
            TextRunProperties hollow = Printed(none, null);
            hollow.NonSolidFill.ShouldBe(none);
            hollow.Outline.ShouldBe(line with { Fill = new ModelShapeFill.Solid(halfBlack) });
        }

        static ModelShapeFill.Gradient Gradient(ShapeColor first, ShapeColor last) =>
            new([new GradientStopEntry(0, first), new GradientStopEntry(100_000, last)], null, RotateWithShape: true, TileRect: null);

        TextRunProperties Printed(string states, ModelShapeFill? fill)
        {
            TextRunProperties look = TextRunProperties.Inherited with
            {
                NonSolidFill = states,
                Fill = fill,
                Outline = line,
                Effects = ShapeEffects.None with { Shadow = shadow },
            };
            var body = new TextBody(BodyProperties.Default, [new TextParagraph(null, [new TextRun.Text("a", look)], null)]);
            return Content(Shape(null, null, body)).Text.ShouldNotBeNull().Paragraphs[0].Runs[0].RunProperties.ShouldNotBeNull();
        }
    }

    /// <summary>A shadow is black and a glow white, each as strong as it was, whatever casts them.</summary>
    [Fact]
    public void A_shadow_is_black_and_a_glow_is_white()
    {
        var half = ShapeColor.Of(new Rgba(0xFF000080));
        var shadow = new ShapeShadow(half, 50_800, 50_800, 2_700_000);
        ShapeEffects red = ShapeEffects.None with { Shadow = shadow, InnerShadow = shadow, Glow = new ShapeGlow(half, 63_500) };
        ShapeShadow black = shadow with { Color = ShapeColor.Of(new Rgba(0x00000080)) };
        ShapeEffects printed = ShapeEffects.None with { Shadow = black, InnerShadow = black, Glow = new ShapeGlow(ShapeColor.Of(new Rgba(0xFFFFFF80)), 63_500) };

        Content(Shape(null, null, null) with { Effects = red }).Effects.ShouldBe(printed);
        Content(new ConnectorContent(null, null, null, null, red, null, null, null)).Effects.ShouldBe(printed);
        Content(new DiagramContent(null, null, red, [])).Effects.ShouldBe(printed);
        Content(Picture(new PictureLook(Effects: red))).Constructs.ShouldNotBeNull().Look.ShouldNotBeNull().Effects.ShouldBe(printed);
        Content(Shape(null, null, null)).Effects.ShouldBe(ShapeEffects.None);
    }

    /// <summary>What a picture stands on is no fill of a shape: it is the grey of its colour. The line around it is black.</summary>
    [Fact]
    public void A_picture_stands_on_a_grey_and_in_a_black_line()
    {
        var half = ShapeColor.Of(new Rgba(0xFF000080));
        var green = ShapeColor.Of(new Rgba(0x00B050FF));
        var grey = ShapeColor.Of(new Rgba(0x36363680));
        var lighter = ShapeColor.Of(new Rgba(0x848484FF));
        ModelShapeLine line = ModelShapeLine.Empty with { Width = 12_700, Fill = new ModelShapeFill.Solid(ShapeColor.Of(Red)) };

        foreach ((ModelShapeFill? fill, ModelShapeFill? printed) in new (ModelShapeFill?, ModelShapeFill?)[]
        {
            (new ModelShapeFill.Solid(half), new ModelShapeFill.Solid(grey)),
            (Gradient(half, green), Gradient(grey, lighter)),
            (new ModelShapeFill.Pattern("wdUpDiag", green, half), new ModelShapeFill.Pattern("wdUpDiag", lighter, grey)),
            (ModelShapeFill.Nothing, ModelShapeFill.Nothing),
            (null, null),
        })
        {
            PictureContent picture = Picture(new PictureLook(Fill: fill, Line: line));
            var look = new PictureLook(Fill: printed, Line: line with { Fill = new ModelShapeFill.Solid(ShapeColor.Of(Rgba.Black)) });

            PrintedDrawings.InBlackAndWhite(Frame(Shape(null, null, null)) with { Constructs = picture.Constructs }).Constructs.ShouldNotBeNull().Look.ShouldBe(look);
            Content(new GroupContent(null, null, ShapeEffects.None, [Member(picture)]))
                .Members[0].Content.ShouldBeOfType<PictureContent>().Constructs.ShouldNotBeNull().Look.ShouldBe(look);
        }

        static ModelShapeFill.Gradient Gradient(ShapeColor first, ShapeColor last) =>
            new([new GradientStopEntry(0, first), new GradientStopEntry(100_000, last)], null, RotateWithShape: true, TileRect: null);
    }

    /// <summary>A cube and a can have a lighter and a darker side. On such a sheet all sides are white, as Excel prints them.</summary>
    /// <param name="preset">The shape.</param>
    /// <param name="blackAndWhite">Whether the sheet asks for black and white.</param>
    [Theory]
    [InlineData("cube", true)]
    [InlineData("cube", false)]
    [InlineData("can", true)]
    [InlineData("can", false)]
    public void A_solid_shape_is_white_on_every_side(string preset, bool blackAndWhite)
    {
        ShapeContent solid = Shape(new ModelShapeFill.Solid(ShapeColor.Of(Red)), null, null) with { Geometry = new ShapeGeometry.Preset(preset, []) };

        uint[] sides =
        [
            .. Lay(Asked(string.Empty, blackAndWhite) with { Drawings = [Frame(solid)] })
                .Ir.Pages.ShouldHaveSingleItem().Ops.OfType<IrFillPathOp>().Select(static op => op.Rgba).Distinct(),
        ];

        if (blackAndWhite)
        {
            sides.ShouldBe([Rgba.White.Value]);
        }
        else
        {
            sides.Length.ShouldBeGreaterThan(1);
        }
    }

    /// <summary>
    /// A diagram prints as shapes do, but for the picture in a shape of it, which is grey: the report says that Excel
    /// leaves some white. On another sheet of the workbook the same picture keeps its colours.
    /// </summary>
    /// <param name="pictured">Whether a shape of the diagram is filled with a picture.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_diagram_is_white_and_its_picture_grey(bool pictured)
    {
        var red = new ModelShapeFill.Solid(ShapeColor.Of(Red));
        ModelShapeLine line = ModelShapeLine.Empty with { Width = 12_700, Fill = red };
        TextRunProperties yellow = TextRunProperties.Inherited with { Color = ShapeColor.Of(Rgba.FromRgb(255, 255, 0)) };
        var words = new TextBody(BodyProperties.Default, [new TextParagraph(null, [new TextRun.Text("a", yellow)], null)]);
        ModelShapeFill second = pictured ? new ModelShapeFill.Blip(Logo, BlipFillMode.Stretch) : red;
        var diagram = new DiagramContent(red, line, ShapeEffects.None, [At(0, Shape(red, line, words)), At(635_000, Shape(second, line, words))]);

        DiagramContent printed = Content(diagram);
        var white = new ModelShapeFill.Solid(ShapeColor.Of(Rgba.White));
        ModelShapeLine black = line with { Fill = new ModelShapeFill.Solid(ShapeColor.Of(Rgba.Black)) };
        (printed.Fill, printed.Line).ShouldBe((white, black));
        ShapeContent[] shapes = [.. printed.Members.Select(static member => member.Content.ShouldBeOfType<ShapeContent>())];
        shapes.Select(static shape => shape.Fill).ShouldBe([white, pictured ? second : white]);
        shapes.ShouldAllBe(shape => shape.Line == black && shape.Text!.Paragraphs[0].Runs[0].RunProperties!.Color == ShapeColor.Of(Rgba.Black));

        // The two sheets share the workbook's pictures, whichever of them asks for the picture first.
        DrawingFrame frame = Frame(diagram) with { Kind = DrawingFrameKind.GraphicFrame, Graphic = GraphicFrameContent.SmartArt };
        foreach (bool greyFirst in new[] { true, false })
        {
            var report = new ReportBuilder(LayoutEngineRun.Messages);
            LayoutResult laid = Lay(
                Asked(string.Empty, greyFirst) with { Drawings = [frame] },
                OneRedPixel(),
                report,
                next: Asked(string.Empty, !greyFirst) with { Name = "Next", Drawings = [frame] });

            byte[][] colours =
            [
                .. laid.Ir.Pages.Select(page => page.Ops.OfType<IrImageOp>().ToArray()).Where(static ops => ops.Length > 0).Select(ops =>
                    PngDecoder.Decode(laid.Ir.Images.Single(image => image.Id == ops.ShouldHaveSingleItem().ImageId).Bytes.ToArray(), 1_000_000).Rgb[..3].ToArray()),
            ];
            byte[][] asked = [[0x36, 0x36, 0x36], [0xFF, 0x00, 0x00]];
            colours.ShouldBe(!pictured ? [] : greyFirst ? asked : [.. asked.Reverse()]);

            string?[] said = [.. CfRun.Seal(report).Features.Where(static entry => entry.Id == Features.F_LAY_Smartart).Select(static entry => entry.Detail)];
            said.ShouldAllBe(static detail => detail != null);
            said.Any(static detail => detail!.Contains("black and white", StringComparison.Ordinal)).ShouldBe(pictured && greyFirst);
        }

        static GroupMember At(long x, ShapeContent shape) => Member(shape with
        {
            Transform = ModelShapeTransform.Empty with { Offset = new EmuVector(x, 0), Extent = new EmuVector(635_000, 635_000) },
        });
    }

    /// <summary>An embedded object stands in a white box with a black edge, and one that has neither gets none.</summary>
    [Fact]
    public void The_box_of_an_embedded_object_is_white_and_black()
    {
        DrawingFrame frame = Frame(Shape(null, null, null)) with { Box = new LegacyBox(Red, Red, 0.75) };

        PrintedDrawings.InBlackAndWhite(frame).Box.ShouldBe(new LegacyBox(Rgba.White, Rgba.Black, 0.75));
        PrintedDrawings.InBlackAndWhite(frame with { Box = new LegacyBox(null, null, 0.75) }).Box.ShouldBe(new LegacyBox(null, null, 0.75));
    }

    /// <summary>What stands behind a form control is the grey of its colour and not white; its line and its words are black.</summary>
    [Fact]
    public void A_form_control_keeps_its_fill_as_a_grey()
    {
        TextRunProperties red = TextRunProperties.Inherited with { Color = ShapeColor.Of(Red) };
        var control = new FormControl(FormControlKind.CheckBox)
        {
            Text = new TextBody(BodyProperties.Default, [new TextParagraph(null, [new TextRun.Text("Yes", red)], null)]),
        };
        DrawingFrame frame = Frame(Shape(null, null, null)) with
        {
            Kind = DrawingFrameKind.FormControl,
            Box = new LegacyBox(new Rgba(0x00B05080), Red, 1.5),
            Control = control,
        };
        var group = new GroupContent(null, null, ShapeEffects.None, [Member(Shape(null, null, null)) with { Embedded = frame }]);

        foreach (DrawingFrame printed in new[] { PrintedDrawings.InBlackAndWhite(frame), Content<GroupContent>(group).Members[0].Embedded.ShouldNotBeNull() })
        {
            printed.Box.ShouldBe(new LegacyBox(new Rgba(0x84848480), Rgba.Black, 1.5));
            printed.Control.ShouldNotBeNull().Text.ShouldNotBeNull().Paragraphs[0].Runs[0].RunProperties!.Color.ShouldBe(ShapeColor.Of(Rgba.Black));
        }
    }

    /// <summary>A check box in a cell goes with the fills: Excel prints none on such a sheet, and no TRUE in its place.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void A_check_box_in_a_cell_prints_where_fills_do(bool blackAndWhite, bool draft)
    {
        bool prints = !blackAndWhite && !draft;
        Sheet sheet = Asked(string.Empty, blackAndWhite, draft) with
        {
            Rows = [PlainRow(1, new Cell(new CellRef(1, 1), new Rendlio.Model.CellValue.Boolean(true), null, null), TestSheets.Text("B1", "x"))],
        };
        var report = new ReportBuilder(LayoutEngineRun.Messages);

        IReadOnlyList<IrOp> ops = Lay(sheet, report: report, format: Xf() with { CheckBox = true }).Ir.Pages.ShouldHaveSingleItem().Ops;

        ops.OfType<IrFillPathOp>().Count().ShouldBe(prints ? 1 : 0);
        ops.OfType<IrTextOp>().ShouldHaveSingleItem().Unicode.ShouldBe("x");
        FeatureEntry entry = CfRun.Seal(report).Features.Where(static entry => entry.Id == Features.F_LAY_CellCheckbox).ShouldHaveSingleItem();
        entry.Status.ShouldBe(prints ? FeatureStatus.Rendered : FeatureStatus.Skipped);
        entry.Detail.ShouldBe(prints ? null : CellCheckBox.NotPrintedDetail);
    }

    /// <summary>
    /// A draft has no drawing and no link of one, and a chart sheet asked for the same keeps its chart: draft says
    /// nothing to it.
    /// </summary>
    [Theory]
    [InlineData(SheetKind.Worksheet, true, false, false)]
    [InlineData(SheetKind.Worksheet, false, false, true)]
    [InlineData(SheetKind.Worksheet, false, true, true)]
    [InlineData(SheetKind.Chartsheet, true, true, true)]
    public void A_draft_worksheet_prints_no_drawing(SheetKind kind, bool draft, bool blackAndWhite, bool prints)
    {
        Sheet sheet = Asked("", blackAndWhite, draft) with { Kind = kind, Drawings = [Frame(Shape(null, null, null))] };

        sheet.PrintsDrawings.ShouldBe(prints);
        DrawingFrame printed = PrintedDrawings.Of(sheet).ShouldHaveSingleItem();
        printed.PrintsWithSheet.ShouldBe(prints);
        printed.InBlackAndWhite.ShouldBe(blackAndWhite);
        sheet.Drawings[0].PrintsWithSheet.ShouldBeTrue("what the sheet holds, and how many pages that makes, stays");
    }

    /// <summary>Rec. 709 over the bytes as they stand, rounded once; a grey is its own, and what shows through stays.</summary>
    [Theory]
    [InlineData(0xFF0000FFu, 0x363636FFu)]
    [InlineData(0x00B050FFu, 0x848484FFu)]
    [InlineData(0x0000FF80u, 0x12121280u)]
    [InlineData(0x595959FFu, 0x595959FFu)]
    [InlineData(0xFFFFFF00u, 0xFFFFFF00u)]
    public void A_grey_is_as_light_as_Excels(uint color, uint grey) => new Rgba(color).ToGrey().ShouldBe(new Rgba(grey));

    /// <summary>The line around the printed cells goes with the gridlines, and a draft has neither.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_draft_without_headings_has_no_line_either(bool draft)
    {
        Sheet sheet = Asked(string.Empty, blackAndWhite: false, draft);
        sheet = sheet with { Print = sheet.Print! with { PrintOptions = PageSetupRun.EmptyPrintOptions with { Gridlines = true } } };

        Lay(sheet).Ir.Pages.ShouldHaveSingleItem().Ops.Skip(1).Any(static op => op is IrLineOp or IrFillRectOp or IrStrokePathOp).ShouldBe(!draft);
    }

    /// <summary>A draft has no drawing, so that a link on one is not missing from the page either.</summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void A_link_on_a_drawing_is_named_where_the_drawing_prints(bool draft, int named)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        Sheet sheet = Asked(string.Empty, blackAndWhite: false, draft) with { Drawings = [Frame(Shape(null, null, null)) with { Linked = true }] };

        _ = Lay(sheet, report: report);

        CfRun.Seal(report).Features.Count(static entry => entry.Id == Features.F_LAY_DrawingLinks).ShouldBe(named);
    }

    private static Sheet Asked(string header, bool blackAndWhite, bool draft = false) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x"))]) with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { BlackAndWhite = blackAndWhite, Draft = draft }) with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with { OddHeader = header },
            },
        };

    private static T Content<T>(T content)
        where T : DrawingContent => PrintedDrawings.InBlackAndWhite(Frame(content)).Content.ShouldBeOfType<T>();

    private static ShapeContent Shape(ModelShapeFill? fill, ModelShapeLine? line, TextBody? text) =>
        new(new ShapeGeometry.Preset("rect", []), null, fill, line, ShapeEffects.None, StyleReferences: null, text);

    private static PictureContent Picture(PictureLook look) =>
        new(null, null, new PictureConstructs([]) { Look = look }, PictureSource.None, null);

    private static Dictionary<string, MediaImage> OneRedPixel() => new(StringComparer.OrdinalIgnoreCase)
    {
        [Logo] = new MediaImage(Logo, "png", PngEncoder.Encode(new DecodedImage(1, 1, [255, 0, 0], Alpha: null)), 1, 1, HasAlpha: false),
    };

    private static GroupMember Member(DrawingContent content) =>
        new(DrawingFrameKind.Shape, GraphicFrameContent.None, "Member", Hidden: false, content, ChartPartName: null, ImagePartName: null, PictureSource.None);

    private static DrawingFrame Frame(DrawingContent content) => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        new DrawingAnchor(DrawingAnchorKind.OneCell, new DrawingAnchorCell(1, 0, 1, 0), To: null, Position: null, new EmuVector(1_270_000, 635_000)),
        "Frame",
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        content,
        PrintsWithSheet: true);

    private static LayoutResult Lay(
        Sheet sheet,
        IReadOnlyDictionary<string, MediaImage>? media = null,
        ReportBuilder? report = null,
        CellFormat? format = null,
        Sheet? next = null)
    {
        report ??= new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        var inputs = new LayoutInputs(
            Styles([format ?? Xf()]),
            LayoutEngineRun.NormalFace,
            11.0,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            "0.0.0",
            new string('0', 64),
            Governor: governor);
        var workbook = new WorkbookModel(DateSystem.Date1900, next is null ? [sheet] : [sheet, next], [], null, WorkbookDetections.None);
        return new LayoutEngine(inputs).Layout(media is null ? workbook : workbook with { Media = media }, LayoutEngineRun.Options, report);
    }
}
