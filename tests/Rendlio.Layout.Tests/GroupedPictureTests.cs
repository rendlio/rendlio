using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §9.1 and FS-03 §14.1 over a picture standing in a group: where it lies, which way round its
/// pixels lie, and whose occurrence it is.
/// </summary>
/// <remarks>
/// <b>The placements are Excel's.</b> Each row of <see cref="A_grouped_picture_lies_where_Excel_puts_it"/>
/// is one sheet of the unpublished oracle-probe record FS-03-grouped-pictures (2026-12-29, Excel 16.0
/// build 20625): a 120 × 60 pt picture and a grey box in one group, the quadrants read off the exported
/// page. The box is here too, so a picture placed by its own turn alone would land wrong.
/// </remarks>
public sealed class GroupedPictureTests : IDisposable
{
    private const string PngPart = "xl/media/image1.png";

    private const int Pt = 12_700;

    private const int Quarter = 5_400_000;

    private static readonly ReportLocation Where = new("Sheet1", "B2", "Group");

    /// <summary>What a decode is registered with: every mirror and turn needs one.</summary>
    private readonly ResourceGovernor _governor = new(ResourceLimits.Defaults, CancellationToken.None);

    /// <inheritdoc/>
    public void Dispose() => _governor.Dispose();

    /// <summary>A group's flips and turn, and a member's under them, put the picture where Excel does.</summary>
    /// <param name="group">The group's mirrors and turn, and how far it is stretched in x.</param>
    /// <param name="member">The picture's own.</param>
    /// <param name="at">The picture's rectangle on the page, from the corner of the group's: x y w h, pt.</param>
    /// <param name="quadrants">Red, green, blue and yellow as they lie: top left, top right, bottom left, bottom right.</param>
    [Theory]
    [InlineData("", "", "0 0 120 60", "RGBY")]
    [InlineData("90", "", "0 0 60 120", "BRYG")]
    [InlineData("270", "", "0 30 60 120", "GYRB")]
    [InlineData("H", "", "30 0 120 60", "GRYB")]
    [InlineData("V", "", "0 0 120 60", "BYRG")]
    [InlineData("", "90", "0 0 60 120", "BRYG")]
    [InlineData("", "H", "0 0 120 60", "GRYB")]
    [InlineData("x1.5", "90", "0 0 90 120", "BRYG")]
    [InlineData("H", "90", "60 0 60 120", "RBGY")]
    [InlineData("90", "H", "0 0 60 120", "YGBR")]
    [InlineData("90", "90", "0 0 120 60", "YBGR")]
    [InlineData("H 90", "V", "0 30 60 120", "GYRB")]
    public void A_grouped_picture_lies_where_Excel_puts_it(string group, string member, string at, string quadrants)
    {
        DrawingFrame frame = Group(group, member, out IrRect anchored);

        (PictureFramePlan plan, CompatibilityReport report) = Planned(frame, anchored);

        double[] expected = [.. at.Split(' ').Select(static number => double.Parse(number, CultureInfo.InvariantCulture))];
        (plan.SheetRect.X - anchored.X).ShouldBe(expected[0], 1e-6);
        (plan.SheetRect.Y - anchored.Y).ShouldBe(expected[1], 1e-6);
        plan.SheetRect.W.ShouldBe(expected[2], 1e-6);
        plan.SheetRect.H.ShouldBe(expected[3], 1e-6);
        Quadrants(plan).ShouldBe(quadrants);

        report.Warnings.ShouldBeEmpty();
        FeatureEntry entry = report.Features.Where(static entry => entry.Id == Features.F_IMG_Picture).ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Locations.ShouldHaveSingleItem().ShouldBe(new ReportLocation("Sheet1", "B2", "Picture"));
    }

    /// <summary>
    /// A turn that comes to no right angle once the group's is counted turns the picture's pixels with the
    /// group's box about the group's centre, and nothing shows where the picture no longer is.
    /// </summary>
    [Fact]
    public void A_picture_in_a_tilted_group_is_turned_with_it()
    {
        DrawingFrame frame = Group("30", string.Empty, out IrRect anchored);

        ReportBuilder builder = Builder();
        using var text = ShapeTextStage.Create(builder);
        PictureSources sources = Sources();
        ShapeFramePlan plan = ShapeFramePainter.Plan(frame, anchored, Where, builder, text.Layout, sources).ShouldNotBeNull();

        IrImageOp op = plan.Paint(new FrameTransform(0, 0, 1), anchored).OfType<IrImageOp>().ShouldHaveSingleItem();
        DecodedImage image = PngDecoder.Decode(sources.Images.Images[op.ImageId].Bytes.ToArray(), 4_000_000);
        byte[] alpha = image.Alpha.ShouldNotBeNull();

        // The places are the group's own, 150 × 60 pt before its turn; the picture is its first 120 pt.
        At(30, 15).ShouldBe("R");
        At(90, 15).ShouldBe("G");
        At(30, 45).ShouldBe("B");
        At(90, 45).ShouldBe("Y");
        At(3, 3).ShouldBe("R");
        At(117, 57).ShouldBe("Y");
        At(123, 57).ShouldBe("-");
        At(30, -3).ShouldBe("-");
        At(-3, 30).ShouldBe("-");
        At(60, 63).ShouldBe("-");

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_IMG_Picture, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        report.Feature(Features.F_LAY_GroupShape, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        report.Warnings.ShouldBeEmpty();

        string At(double x, double y)
        {
            double cos = Math.Sqrt(0.75);
            double pageX = anchored.X + 75.0 + (cos * (x - 75.0)) - (0.5 * (y - 30.0));
            double pageY = anchored.Y + 30.0 + (0.5 * (x - 75.0)) + (cos * (y - 30.0));
            int column = (int)Math.Floor((pageX - op.Rect.X) / op.Rect.W * image.Width);
            int row = (int)Math.Floor((pageY - op.Rect.Y) / op.Rect.H * image.Height);
            if (column < 0 || row < 0 || column >= image.Width || row >= image.Height || alpha[(row * image.Width) + column] == 0)
            {
                return "-";
            }

            int pixel = 3 * ((row * image.Width) + column);
            return "RGBY"[image.Rgb[pixel] + (2 * image.Rgb[pixel + 1])].ToString();
        }
    }

    /// <summary>
    /// A hidden picture is a picture that does not print, and one its <c>a:xfrm</c> places nowhere is a
    /// picture that is lost: each in its own row, and neither drawn.
    /// </summary>
    /// <param name="hidden">Whether the picture is hidden; otherwise it states no <c>a:off</c>.</param>
    /// <param name="status">Its grade.</param>
    /// <param name="warnings">How many W4211 it raises.</param>
    [Theory]
    [InlineData(true, FeatureStatus.Skipped, 0)]
    [InlineData(false, FeatureStatus.Unsupported, 1)]
    public void A_grouped_picture_that_is_not_drawn_is_named_as_a_picture(bool hidden, FeatureStatus status, int warnings)
    {
        var transform = new PictureTransform(0, false, false, Emu(120, 60), hidden ? Emu(0, 0) : null);
        DrawingFrame frame = Group(
            new ModelShapeTransform(Emu(0, 0), Emu(150, 60), Emu(0, 0), Emu(150, 60), null, null, null),
            Picture(transform) with { Hidden = hidden },
            Box());
        var sheet = new IrRect(0, 0, 150, 60);

        ReportBuilder builder = Builder();
        using var text = ShapeTextStage.Create(builder);
        ShapeFramePlan plan = ShapeFramePainter.Plan(frame, sheet, Where, builder, text.Layout, Sources()).ShouldNotBeNull();

        plan.Paint(new FrameTransform(0, 0, 1), sheet).OfType<IrImageOp>().ShouldBeEmpty();
        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Features.Where(static feature => feature.Id == Features.F_IMG_Picture).ShouldHaveSingleItem();
        (entry.Status, entry.Count).ShouldBe((status, 1));
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Picture");
        report.Warnings(ShapeWarnings.FrameSkipped).Count.ShouldBe(warnings);
    }

    /// <summary>Plans a group and takes the one picture out of its ops, with what the run reported.</summary>
    private (PictureFramePlan Plan, CompatibilityReport Report) Planned(DrawingFrame frame, IrRect anchored)
    {
        ReportBuilder builder = Builder();
        using var text = ShapeTextStage.Create(builder);
        ShapeFramePlan plan = ShapeFramePainter.Plan(frame, anchored, Where, builder, text.Layout, Sources()).ShouldNotBeNull();

        // §9.2: the picture is written first, so it is painted first and the grey box after it.
        plan.Paint(new FrameTransform(0, 0, 1), anchored)
            .Where(static op => op is IrImageOp or IrFillPathOp)
            .Select(static op => op is IrImageOp)
            .ShouldBe([true, false]);

        PictureFramePlan picture = plan.Ops.OfType<ShapePictureOp>().ShouldHaveSingleItem()
            .Picture.ShouldBeOfType<PictureFramePlan>();
        return (picture, LayoutReport.Seal(builder));
    }

    private static ReportBuilder Builder() => new(LayoutStageMessages.Messages);

    private PictureSources Sources() => TestPictures.None with
    {
        Images = new ImageTable(PictureFramePainterTests.Media(PngPart)),
        Governor = _governor,
    };

    /// <summary>The four pixels of the payload, by the colours the probe's raster has in their places.</summary>
    private static string Quadrants(PictureFramePlan plan)
    {
        DecodedImage image = PngDecoder.Decode(plan.Image.Bytes.ToArray(), 1_000_000);
        (image.Width, image.Height).ShouldBe((2, 2));
        return string.Concat(Enumerable.Range(0, 4).Select(at => "RGBY"[image.Rgb[at * 3] + (2 * image.Rgb[(at * 3) + 1])]));
    }

    /// <summary>
    /// The probe's group: the picture, and a 20 × 60 pt box 10 pt beside it, in a child space as large
    /// as the boxes its members are kept by; anchored at (200, 100) by the box the group is kept by.
    /// </summary>
    private static DrawingFrame Group(string group, string member, out IrRect anchored)
    {
        (int rotation, bool flipH, bool flipV, double stretch) = Read(group);
        (int own, bool ownH, bool ownV, _) = Read(member);

        // A picture on its side takes 60 × 120 pt about the same centre, and the child space Excel
        // writes is as large as that.
        (int x, int y, int width, int height) = own == Quarter ? (30, -30, 120, 120) : (0, 0, 150, 60);

        anchored = rotation is Quarter or (3 * Quarter)
            ? new IrRect(200, 100, height, width * stretch)
            : new IrRect(200, 100, width * stretch, height);

        return Group(
            new ModelShapeTransform(
                Emu(0, 0), Emu(width * stretch, height), Emu(x, y), Emu(width, height), rotation, flipH, flipV),
            Picture(new PictureTransform(own, ownH, ownV, Emu(120, 60), Emu(0, 0))),
            Box());
    }

    /// <summary>"H 90", "x1.5": the mirrors, the turn in degrees and the stretch one cell of a row states.</summary>
    private static (int Rotation, bool FlipH, bool FlipV, double Stretch) Read(string placement)
    {
        string[] parts = placement.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string? stretch = parts.FirstOrDefault(static part => part[0] == 'x');
        string? turn = parts.FirstOrDefault(static part => char.IsAsciiDigit(part[0]));
        return (
            turn is null ? 0 : int.Parse(turn, CultureInfo.InvariantCulture) * 60_000,
            parts.Contains("H"),
            parts.Contains("V"),
            stretch is null ? 1.0 : double.Parse(stretch[1..], CultureInfo.InvariantCulture));
    }

    private static EmuVector Emu(double x, double y) => new((long)(x * Pt), (long)(y * Pt));

    private static DrawingFrame Group(ModelShapeTransform transform, params GroupMember[] members) => new(
        DrawingFrameKind.GroupShape,
        GraphicFrameContent.None,
        new DrawingAnchor(DrawingAnchorKind.OneCell, From: null, To: null, Position: null, Extent: null),
        "Group",
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new GroupContent(transform, Fill: null, ShapeEffects.None, members),
        PrintsWithSheet: true);

    private static GroupMember Picture(PictureTransform transform) => new(
        DrawingFrameKind.Picture,
        GraphicFrameContent.None,
        "Picture",
        Hidden: false,
        new PictureContent(transform, Crop: null, Constructs: null, PictureSource.None, SvgPartName: null),
        ChartPartName: null,
        PngPart,
        PictureSource.Embedded);

    private static GroupMember Box() => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        "Box",
        Hidden: false,
        new ShapeContent(
            new ShapeGeometry.Preset("rect", []),
            new ModelShapeTransform(Emu(130, 0), Emu(20, 60), null, null, null, null, null),
            new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0x808080FFu))),
            Line: null,
            ShapeEffects.None,
            StyleReferences: null,
            Text: null),
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None);
}
