using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using EngineTransform = Rendlio.Layout.ShapeTransform;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;

namespace Rendlio.Layout.Tests;

/// <summary>
/// How often a picture is read and painted that is turned, cut or lit, and what of it counts against
/// <c>RENDLIO_MAX_EDITED_PIXELS</c> (FS-12 §5): ordinary workbooks have the same logo on every sheet, and a photograph
/// in a frame on every page.
/// </summary>
public sealed class PaintedPictureTests
{
    private const string Logo = "xl/media/image1.png";
    private const string Seal = "xl/media/image2.png";

    private static readonly IrRect Place = new(10.0, 20.0, 40.0, 20.0);

    private static readonly PictureLook Rounded = new(new ShapeGeometry.Preset("roundRect", []));

    private static readonly ShapeEffects Lit = ShapeEffects.None with
    {
        Shadow = new ShapeShadow(ShapeColor.Of(Rgba.Black), 50_800, 50_800, 2_700_000),
    };

    /// <summary>
    /// The logo at one place of every sheet, cut the same way and with the same shadow, is one payload and counts once.
    /// Elsewhere it is painted anew.
    /// </summary>
    [Fact]
    public void A_logo_cut_the_same_way_on_every_sheet_is_painted_once()
    {
        PictureLook look = Rounded with { Effects = Lit };
        using var free = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        long once = Payloads(Planned(Sources(Table((Logo, 80, 40)), free), Logo, Place, look))
            .Sum(static image => (long)image.Width * image.Height);

        using ResourceGovernor governor = Governor(once);
        PictureSources sources = Sources(Table((Logo, 80, 40)), governor);
        MediaImage[] first = Payloads(Planned(sources, Logo, Place, look));
        for (int sheet = 0; sheet < 300; sheet++)
        {
            MediaImage[] next = Payloads(Planned(sources, Logo, Place, look));
            next.Length.ShouldBe(first.Length);
            next.Zip(first).ShouldAllBe(static pair => ReferenceEquals(pair.First, pair.Second));
        }

        Should.Throw<ResourceLimitException>(() => Planned(sources, Logo, Place with { X = 11.0 }, look))
            .Kind.ShouldBe(LimitKind.EditedPixels);
        governor.TrackedNativeBytes.ShouldBe(0);
    }

    /// <summary>
    /// Two logos of 160,000 pixels in turn, each time at another place: both are read once, and what counts is what is
    /// painted.
    /// </summary>
    [Fact]
    public void Two_logos_in_turn_are_read_once()
    {
        using ResourceGovernor governor = Governor(300_000);
        PictureSources sources = Sources(Table((Logo, 400, 400), (Seal, 400, 400)), governor);

        for (int sheet = 0; sheet < 40; sheet++)
        {
            Planned(sources, sheet % 2 == 0 ? Logo : Seal, new IrRect(10.0, 20.0 + sheet, 18.0, 18.0), Rounded);
        }
    }

    /// <summary>More photographs than the limit has room for, each in a frame of its own: reading one for the first time is free.</summary>
    [Fact]
    public void Every_photograph_is_read_once_without_being_counted()
    {
        (string Part, int Width, int Height)[] album = [.. Enumerable.Range(0, 12).Select(static at => ($"xl/media/photo{at}.png", 400, 400))];
        using ResourceGovernor governor = Governor(200_000);
        PictureSources sources = Sources(Table(album), governor);

        foreach ((string part, int width, int height) in album)
        {
            Payloads(Planned(sources, part, new IrRect(10.0, 20.0, 18.0, 18.0), Rounded)).ShouldHaveSingleItem();
        }
    }

    /// <summary>
    /// Another window out of a picture that is held is not read again, and counts for an eighth of its pixels: a file
    /// that asks for thousands of them out of a large one ends at the limit.
    /// </summary>
    [Fact]
    public void Windows_out_of_one_large_picture_end_at_the_limit()
    {
        // 800 by 800 less a column each time is 80,000 at the most; the first is free, and three more pass 200,000.
        using ResourceGovernor governor = Governor(200_000);
        PictureSources sources = Sources(Table((Logo, 800, 800)), governor);

        for (int window = 0; window < 3; window++)
        {
            Cut(window);
        }

        Should.Throw<ResourceLimitException>(() => Cut(3)).Kind.ShouldBe(LimitKind.EditedPixels);

        void Cut(int window) => PictureFramePainter.Plan(
            Picture(Logo, Rounded) with { Crop = new PictureCrop(125 * (window + 1), 0, 0, 0) },
            new IrRect(10.0, 20.0, 4.0, 4.0),
            Where,
            sources,
            LayoutReport.Builder());
    }

    /// <summary>
    /// Two pictures too large to be held beside each other, cut otherwise each time: every one is read again, all its
    /// pixels count, and a small file that asks for it thousands of times ends at the limit.
    /// </summary>
    [Fact]
    public void Two_large_pictures_in_turn_end_at_the_limit()
    {
        using ResourceGovernor governor = Governor(12_000_000);
        PictureSources sources = Sources(Table((Logo, 2_900, 2_900), (Seal, 2_900, 2_900)), governor);

        // 8,410,000 pixels each: the first two readings are free, and the second one after them passes the limit.
        int frame = 0;
        Should.Throw<ResourceLimitException>(() =>
        {
            for (; frame < 100; frame++)
            {
                PictureFramePainter.Plan(
                    Picture(frame % 2 == 0 ? Logo : Seal, Rounded) with { Crop = new PictureCrop(100 * (frame + 1), 99_000 - (100 * frame), 0, 0) },
                    new IrRect(10.0, 20.0, 4.0, 4.0),
                    Where,
                    sources,
                    LayoutReport.Builder());
            }
        }).Kind.ShouldBe(LimitKind.EditedPixels);
        frame.ShouldBe(3);
    }

    /// <summary>A diagnose reads each picture once, paints none and counts none, whatever is cut out of it.</summary>
    [Fact]
    public void A_diagnose_counts_no_pixel_of_a_cut_picture()
    {
        using ResourceGovernor governor = Governor(1);
        PictureSources sources = Sources(new ImageTable(Media((Logo, 80, 40)), draws: false), governor);

        for (int sheet = 0; sheet < 3; sheet++)
        {
            PictureFramePainter.Plan(
                Picture(Logo, Rounded with { Effects = Lit }) with { Crop = new PictureCrop(10_000 * sheet, 0, 0, 0) },
                Place,
                Where,
                sources,
                LayoutReport.Builder());
        }

        governor.TrackedNativeBytes.ShouldBe(0);
    }

    /// <summary>
    /// A frame is painted again as soon as anything of it is another: planned behind all the others it comes to the
    /// same pixels at the same place as planned alone.
    /// </summary>
    [Fact]
    public void Frames_that_differ_in_one_thing_are_not_taken_for_each_other()
    {
        var colour = ShapeColor.Of(new Rgba(0x4472_C4FFu));
        var line = new ModelShapeFill.Pattern("pct50", colour, null);
        ModelShapeLine stroke = ModelShapeLine.Empty with { Width = 38_100, Fill = new ModelShapeFill.Solid(colour) };
        ShapeShadow shadow = Lit.Shadow!;
        PictureLook look = Rounded with { Line = stroke, Effects = Lit };
        DrawingFrame ordinary = Picture(Logo, look);

        (string What, DrawingFrame Frame, IrRect Rect, double Scale)[] others =
        [
            ("place", ordinary, Place with { Y = 21.0 }, 1.0),
            ("size", ordinary, Place with { W = 41.0 }, 1.0),
            ("scale of the sheet", ordinary, Place, 0.5),
            ("picture", Picture(Seal, look), Place, 1.0),
            ("crop", ordinary with { Crop = new PictureCrop(25_000, 0, 0, 0) }, Place, 1.0),
            ("turn", ordinary with { Transform = new PictureTransform(600_000, false, false) }, Place, 1.0),
            ("colours", With(ordinary, recolour: new PictureRecolour(Greyscale: true)), Place, 1.0),
            ("outline", Picture(Logo, look with { Geometry = new ShapeGeometry.Preset("ellipse", []) }), Place, 1.0),
            ("tile", Picture(Logo, look with { Tile = new BlipTile(ScaleX: 10_000, ScaleY: 10_000) }), Place, 1.0),
            ("fill", Picture(Logo, look with { Fill = new ModelShapeFill.Solid(colour), FillRect = new PictureCrop(20_000, 0, 0, 0) }), Place, 1.0),
            ("width of the line", Lined(stroke with { Width = 25_400 }), Place, 1.0),
            ("colour of the line", Lined(stroke with { Fill = new ModelShapeFill.Solid(ShapeColor.Of(Rgba.Black)) }), Place, 1.0),
            ("dash", Lined(stroke with { Dash = new LineDash.Preset("dash") }), Place, 1.0),
            ("pattern of the line", Lined(stroke with { Fill = line }), Place, 1.0),
            ("colour of the pattern", Lined(stroke with { Fill = line with { Foreground = ShapeColor.Of(Rgba.Black) } }), Place, 1.0),
            ("colour of the shadow", Shaded(shadow with { Color = colour }), Place, 1.0),
            ("blur of the shadow", Shaded(shadow with { BlurRadius = 25_400 }), Place, 1.0),
            ("glow", Picture(Logo, look with { Effects = Lit with { Glow = new ShapeGlow(colour, 50_800) } }), Place, 1.0),
            ("colour of the glow", Picture(Logo, look with { Effects = Lit with { Glow = new ShapeGlow(ShapeColor.Of(Rgba.Black), 50_800) } }), Place, 1.0),
            ("soft edge", Picture(Logo, look with { Effects = Lit with { SoftEdge = 25_400 } }), Place, 1.0),
            ("inner shadow", Picture(Logo, look with { Effects = Lit with { InnerShadow = shadow } }), Place, 1.0),
            ("colour of the inner shadow", Picture(Logo, look with { Effects = Lit with { InnerShadow = shadow with { Color = colour } } }), Place, 1.0),
        ];

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        (string Part, int Width, int Height)[] parts = [(Logo, 80, 40), (Seal, 60, 60)];
        PictureSources shared = Sources(Table(parts), governor);
        string before = Said(shared, ordinary, Place);
        Said(shared, ordinary, Place).ShouldBe(before);
        List<string> taken = [];
        foreach ((string what, DrawingFrame frame, IrRect rect, double scale) in others)
        {
            string behind = Said(shared with { Scale = scale }, frame, rect);
            string alone = Said(Sources(Table(parts), governor) with { Scale = scale }, frame, rect);
            if (behind != alone || behind == before)
            {
                taken.Add(what);
            }
        }

        taken.ShouldBeEmpty();

        // The pattern begins at the corner of the paper, which lies elsewhere on the sheet for another page.
        DrawingFrame patterned = Lined(stroke with { Fill = line });
        Said(shared, patterned, Place).ShouldNotBe(Said(shared with { Paper = (1.0, 1.0) }, patterned, Place));

        DrawingFrame Lined(ModelShapeLine drawn) => Picture(Logo, look with { Line = drawn });

        DrawingFrame Shaded(ShapeShadow thrown) => Picture(Logo, look with { Effects = Lit with { Shadow = thrown } });
    }

    /// <summary>Whatever a frame's ink states is part of the digest it is known by, and what cannot be described has none.</summary>
    [Fact]
    public void Everything_the_ink_states_is_part_of_its_digest()
    {
        IrPathSeg[] corner = [new('M', [0.0, 0.0]), new('L', [10.0, 0.0]), new('L', [10.0, 10.0])];
        IrPathSeg[] other = [new('M', [0.0, 0.0]), new('L', [10.0, 0.0]), new('L', [10.0, 11.0])];
        var arrow = new ShapeArrowhead(ArrowheadType.Triangle, ArrowheadSize.Medium, ArrowheadSize.Medium);
        var style = new ShapeStrokeStyle(0xFFu, 2.0, [4.0, 2.0], IrLineCap.Butt, IrLineJoin.Miter, arrow, null);
        var stroke = new ShapeStrokeOp([.. corner], style, Ends: false);
        PictureSampler dots = Sampler([1, 2, 3, 4, 5, 6], [7, 8]);
        var sampled = new ShapeSampledOp([.. corner], dots);
        var fill = new ShapeFillOp([.. corner], 0xFFu);
        var images = new ImageTable(Media((Logo, 2, 1), (Seal, 2, 1)));
        ShapePictureOp picture = Laid(Logo, Place, Place);

        ShapePaintOp[] ops =
        [
            fill,
            fill with { Rgba = 0x1FFu },
            fill with { Segments = [.. other] },
            fill with { Segments = [new('M', [0.0, 0.0]), new('M', [10.0, 0.0]), new('L', [10.0, 10.0])] },
            stroke,
            stroke with { Segments = [.. other] },
            stroke with { Ends = true },
            stroke with { Style = style with { Rgba = 0x1FFu } },
            stroke with { Style = style with { WidthPt = 3.0 } },
            stroke with { Style = style with { DashPt = [4.0, 3.0] } },
            stroke with { Style = style with { DashPt = [] } },
            stroke with { Style = style with { Cap = IrLineCap.Round } },
            stroke with { Style = style with { Join = IrLineJoin.Round } },
            stroke with { Style = style with { Head = null } },
            stroke with { Style = style with { Head = null, Tail = arrow } },
            stroke with { Style = style with { Head = arrow with { Type = ArrowheadType.Oval } } },
            stroke with { Style = style with { Head = arrow with { Width = ArrowheadSize.Large } } },
            stroke with { Style = style with { Head = arrow with { Length = ArrowheadSize.Large } } },
            sampled,
            sampled with { Cut = [.. other] },
            sampled with { Shade = GeometryPathFill.Darken },
            sampled with { Line = stroke },
            sampled with { Line = stroke with { Ends = true } },
            sampled with { Source = Sampler([1, 2, 3, 4, 5, 9], [7, 8]) },
            sampled with { Source = Sampler([1, 2, 3, 4, 5, 6], [7, 9]) },
            sampled with { Source = Sampler([1, 2, 3, 4, 5, 6], null) },
            sampled with { Source = Sampler([1, 2, 3, 4, 5, 6], [7, 8], PictureEdge.Repeated) },
            sampled with { Source = dots.Moved(new EngineTransform(1.0, 0.0, 0.0, 1.0, 5.0, 0.0)) },
            picture,
            Laid(Seal, Place, Place),
            Laid(Logo, Place with { W = 41.0 }, Place),
            Laid(Logo, Place, Place with { W = 41.0 }),
            picture with { Ink = stroke },
        ];

        string?[] digests = [.. ops.Select(static op => FrameLook.DigestOf([op]))];
        digests.ShouldAllBe(static digest => digest != null);
        digests.Distinct().Count().ShouldBe(ops.Length);
        FrameLook.DigestOf([fill, stroke]).ShouldNotBe(FrameLook.DigestOf([stroke, fill]));
        FrameLook.DigestOf([fill, picture with { Ink = null }]).ShouldBeNull();

        static PictureSampler Sampler(byte[] rgb, byte[]? alpha, PictureEdge edge = PictureEdge.Paper) =>
            new(new DecodedImage(2, 1, rgb, alpha), edge, EngineTransform.Identity);

        ShapePictureOp Laid(string part, IrRect lies, IrRect box) => new(
            new PictureFramePlan(new EditedPicture(images.Media[part]), lies, images), box)
        { Ink = fill };
    }

    /// <summary>
    /// What a plan keeps of a picture is its payload. The pixels it was made from are ten times as large, and thousands
    /// of small shapes on a sheet would fill the memory with them.
    /// </summary>
    [Fact]
    public void A_plan_keeps_no_pixels()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        PictureLook look = Rounded with
        {
            Line = ModelShapeLine.Empty with { Width = 38_100, Fill = new ModelShapeFill.Pattern("pct50", null, null) },
            Effects = Lit,
        };

        ShapeFramePlan plan = Planned(Sources(Table((Logo, 80, 40)), governor), Logo, Place, look);

        plan.Ops.Length.ShouldBe(3);
        plan.Ops.ShouldAllBe(static op => ((ShapePictureOp)op).Ink == null);
    }

    /// <summary>What is held is what was asked for last, and one raster beyond the room is held alone.</summary>
    [Fact]
    public void The_rasters_that_were_asked_for_last_are_held()
    {
        var memory = new RasterMemory(100);
        memory.Keep("a", Raster(40));
        memory.Keep("b", Raster(40));
        memory.Find("a").ShouldNotBeNull().Width.ShouldBe(40);

        // There is room for two: the one that was asked for longest ago goes.
        memory.Keep("c", Raster(40));
        memory.Find("b").ShouldBeNull();
        memory.Find("a").ShouldNotBeNull();
        memory.Find("c").ShouldNotBeNull();

        memory.Keep("large", Raster(300));
        memory.Find("a").ShouldBeNull();
        memory.Find("c").ShouldBeNull();
        memory.Find("large").ShouldNotBeNull().Width.ShouldBe(300);

        memory.MakeRoom(1);
        memory.Find("large").ShouldBeNull();

        static DecodedImage Raster(int pixels) => new(pixels, 1, new byte[pixels * 3], null);
    }

    private static readonly ReportLocation Where = new("Sheet1", "B2", "Picture");

    private static ResourceGovernor Governor(long mostPixels) =>
        new(ResourceLimits.Defaults with { MaxEditedPixels = mostPixels }, CancellationToken.None);

    private static PictureSources Sources(ImageTable images, ResourceGovernor governor) =>
        new(images, new SvgPictureTranslations(theme: null, governor: null, SvgLimits.Defaults), governor);

    private static ImageTable Table(params (string Part, int Width, int Height)[] parts) => new(Media(parts));

    private static Dictionary<string, MediaImage> Media(params (string Part, int Width, int Height)[] parts) => parts.ToDictionary(
        static part => part.Part,
        static part => new MediaImage(part.Part, "png", Png(part.Width, part.Height), part.Width, part.Height, HasAlpha: false),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>A PNG whose red grows with the column and whose green grows with the row.</summary>
    private static byte[] Png(int width, int height)
    {
        byte[] rgb = new byte[width * height * 3];
        for (int at = 0; at < width * height; at++)
        {
            rgb[at * 3] = (byte)(at % width * 255 / width);
            rgb[(at * 3) + 1] = (byte)(at / width * 255 / height);
        }

        return PngEncoder.EncodeCompressed(new DecodedImage(width, height, rgb, Alpha: null));
    }

    private static DrawingFrame Picture(string part, PictureLook look) => new(
        DrawingFrameKind.Picture,
        GraphicFrameContent.None,
        new DrawingAnchor(DrawingAnchorKind.TwoCell, From: null, To: null, Position: null, Extent: null),
        "Picture",
        Hidden: false,
        ChartPartName: null,
        ImagePartName: part,
        PictureSource.Embedded,
        Content: null,
        PrintsWithSheet: true)
    {
        Constructs = new PictureConstructs([]) { Look = look },
    };

    private static DrawingFrame With(DrawingFrame frame, PictureRecolour recolour) =>
        frame with { Constructs = new PictureConstructs([], recolour) { Look = frame.Constructs!.Look } };

    private static ShapeFramePlan Planned(PictureSources sources, string part, IrRect rect, PictureLook look) =>
        PictureFramePainter.Plan(Picture(part, look), rect, Where, sources, LayoutReport.Builder()).ShouldBeOfType<ShapeFramePlan>();

    private static MediaImage[] Payloads(ShapeFramePlan plan) =>
        [.. plan.Ops.OfType<ShapePictureOp>().Select(static op => ((PictureFramePlan)op.Picture).Image)];

    /// <summary>Every op of a frame's plan as text: a payload by the digest that is its name.</summary>
    private static string Said(PictureSources sources, DrawingFrame frame, IrRect rect)
    {
        ShapeFramePlan plan = PictureFramePainter.Plan(frame, rect, Where, sources, LayoutReport.Builder()).ShouldBeOfType<ShapeFramePlan>();
        return string.Join("; ", plan.Ops.Select(static op => op switch
        {
            ShapePictureOp { Picture: PictureFramePlan picture } => $"{picture.Image.PartName} {picture.SheetRect}",
            ShapeFillOp fill => $"fill {fill.Rgba:x8} {fill.Segments[0].Args[0]}",
            ShapeStrokeOp stroke => $"line {stroke.Style.Rgba:x8} {stroke.Style.WidthPt} {stroke.Style.DashPt.Length} {stroke.Segments[0].Args[0]}",
            _ => op.ToString(),
        }));
    }
}
