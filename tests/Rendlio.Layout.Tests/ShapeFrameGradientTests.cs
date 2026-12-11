using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §4's <c>a:gradFill</c> row through <see cref="ShapeFramePainter"/>: the bands it emits, the
/// report entries it owes at the moment it decides them (FS-00 §3 R2), and the readings FS-19
/// <b>OPEN-39</b> and <b>OPEN-40</b> record for what the standard leaves unstated.
/// </summary>
/// <remarks>
/// <b>Models built here rather than fixtures</b>, for <see cref="ShapeFramePainterTests"/>'s reason:
/// <c>LAY/shapes-basic</c>'s <c>Gradient Rect</c> is the one gradient a committed workbook carries,
/// and every arm below but that one is a fallback a fixture would pin rather than a rule.
/// </remarks>
public sealed class ShapeFrameGradientTests
{
    /// <summary>The frame's rectangle, in sheet points.</summary>
    private static readonly IrRect Frame = new(0.0, 0.0, 100.0, 50.0);

    /// <summary>The frame's <c>xdr:cNvPr/@name</c>.</summary>
    private const string FrameName = "Frame";

    /// <summary>§11's location for the frame under test.</summary>
    private static readonly ReportLocation Where = new("Sheet1", "A1", FrameName);

    /// <summary>White at 0 and 4472C4 at 100000 — <c>LAY/shapes-basic</c>'s own two stops.</summary>
    private static readonly IReadOnlyList<GradientStopEntry> TwoStops =
    [
        new GradientStopEntry(0, ShapeColor.Of(new Rgba(0xFFFFFFFFu))),
        new GradientStopEntry(100000, ShapeColor.Of(new Rgba(0x4472C4FFu))),
    ];

    [Fact]
    public void A_two_stop_linear_gradient_is_32_fills_with_W4202_counting_them_and_an_approximated_frame()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> ops = Painted(Plan(ShapeFrame(Linear(5400000)), report));

        IrFillPathOp[] fills = [.. ops.OfType<IrFillPathOp>()];
        fills.Length.ShouldBe(32, "§4: ≤ 32 strips, and a rectangle reaches every one");

        // 90°: horizontal strips from the top, white first (§20.1.8.41's (cos x, sin x) points
        // down the page at 90°), each the band centre's interpolation.
        fills[0].Rgba.ShouldBe(GradientBands.ColourAt(Stops(), 0.5 / 32.0).Value);
        fills[^1].Rgba.ShouldBe(GradientBands.ColourAt(Stops(), 31.5 / 32.0).Value);
        Top(fills[0]).ShouldBe(0.0, 1e-9);
        Top(fills[1]).ShouldBe(50.0 / 32.0, 1e-9);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        FeatureEntry shape = sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated).ShouldNotBeNull();
        shape.Detail.ShouldNotBeNull().ShouldContain("32 bands");
        shape.Detail.ShouldContain("0.05 pt");

        ReportWarning w4202 = sealed_.Warnings.ShouldHaveSingleItem();
        w4202.Code.ShouldBe(ShapeWarnings.GradientBanded);
        w4202.Message.ShouldBe("Gradient fill banded into 32 strips");
    }

    [Fact]
    public void A_page_of_bands_passes_IrValidator()
    {
        // FS-08 §7 is the gate every band meets at emit time — a path that starts with M, carries
        // only M/L/Z with the right argument counts, and finite coordinates. Bands of a curved,
        // holed outline are the hardest case the painter emits.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> ops = Painted(Plan(ShapeFrame(Linear(1800000), preset: "donut"), report));

        // Fewer than 32: the colour band spans the box's corners (§20.1.8.33's "the entire bounding
        // box of the shape"), and at 30° an inscribed ellipse stops short of the first three bands
        // and the last three. What is emitted is what W4202 counts.
        int drawn = ops.OfType<IrFillPathOp>().Count();
        drawn.ShouldBe(26);
        LayoutReport.Seal(report).Warnings.ShouldHaveSingleItem().Message
            .ShouldBe("Gradient fill banded into 26 strips");

        IrProbe.Validate(ops).ShouldBeEmpty();
    }

    [Fact]
    public void Two_plans_of_one_gradient_frame_are_identical()
    {
        // FS-00 §3 R4 at the painter's seam: two plans of one model paint the same ops, to the bit.
        string first = IrJson.Write(Page(Painted(Plan(ShapeFrame(Linear(1234567), preset: "star5"), Report()))));
        string second = IrJson.Write(Page(Painted(Plan(ShapeFrame(Linear(1234567), preset: "star5"), Report()))));

        second.ShouldBe(first);
    }

    [Fact]
    public void One_usable_stop_is_drawn_as_its_own_solid_and_the_detail_says_why()
    {
        // FS-01 OPEN-29 (f)'s reading, reached through FS-19 OPEN-39 (i): `CT_GradientStopList`
        // requires two stops, and a gradient with one is that stop's colour everywhere.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> ops = Painted(Plan(
            ShapeFrame(new ModelShapeFill.Gradient([TwoStops[1]], new GradientShading.Linear(0, false), true, null)),
            report));

        ops.OfType<IrFillPathOp>().ShouldHaveSingleItem().Rgba.ShouldBe(0x4472C4FFu);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull()
            .Detail
            .ShouldNotBeNull()
            .ShouldContain("fewer than two usable stops");
        sealed_.Warnings.ShouldHaveSingleItem().Message.ShouldBe("Gradient fill banded into 1 strips");
    }

    [Fact]
    public void A_gradient_whose_stops_name_no_colour_paints_no_fill_and_reports_it()
    {
        // OPEN-26's "contributes no colour", for every stop at once: there is nothing to band and
        // nothing to paint, and the frame says so rather than drawing black.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(
            ShapeFrame(new ModelShapeFill.Gradient(
                [new GradientStopEntry(0, null), new GradientStopEntry(100000, null)],
                new GradientShading.Linear(0, false),
                true,
                null)),
            report);

        plan.ShouldBeNull("no fill and no line: nothing to paint");

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated).ShouldNotBeNull();
        sealed_.Warnings.ShouldHaveSingleItem().Message.ShouldBe("Gradient fill banded into 0 strips");
    }

    [Fact]
    public void A_stop_that_names_no_colour_or_sits_off_the_band_is_dropped_and_the_rest_are_banded()
    {
        // OPEN-39 (i): the middle stop names nothing and the last is at 150 %, outside
        // ST_PositiveFixedPercentage — both are dropped, which leaves white to 4472C4 exactly as
        // the two-stop control paints it.
        IReadOnlyList<GradientStopEntry> noisy =
        [
            TwoStops[0],
            new GradientStopEntry(50000, null),
            TwoStops[1],
            new GradientStopEntry(150000, ShapeColor.Of(new Rgba(0xFF0000FFu))),
        ];

        uint[] control = [.. Painted(Plan(ShapeFrame(Linear(0)), Report())).OfType<IrFillPathOp>().Select(static fill => fill.Rgba)];
        uint[] dropped = [.. Painted(Plan(
                ShapeFrame(new ModelShapeFill.Gradient(noisy, new GradientShading.Linear(0, false), true, null)),
                Report()))
            .OfType<IrFillPathOp>()
            .Select(static fill => fill.Rgba)];

        dropped.ShouldBe(control);
    }

    [Fact]
    public void RotWithShape_set_turns_the_bands_with_the_shape_and_clear_keeps_them_on_the_sheet()
    {
        // §20.1.8.33: @rotWithShape "Specifies if a fill rotates along with a shape when the shape
        // is rotated". A 0° gradient on a square turned a quarter: set, the vertical strips of the
        // shape's own box turn with it and lie horizontally on the sheet; clear, they are taken on
        // the sheet and stay vertical (OPEN-39 (b)).
        var square = new IrRect(0.0, 0.0, 50.0, 50.0);

        IrFillPathOp[] turned = Fills(Turned(rotWithShape: true), square);
        IrFillPathOp[] upright = Fills(Turned(rotWithShape: false), square);

        turned.Length.ShouldBe(32);
        upright.Length.ShouldBe(32);

        foreach (IrFillPathOp band in turned)
        {
            Height(band).ShouldBe(50.0 / 32.0, 1e-9, "a turned strip is one band tall");
            Width(band).ShouldBe(50.0, 1e-9);
        }

        foreach (IrFillPathOp band in upright)
        {
            Width(band).ShouldBe(50.0 / 32.0, 1e-9, "an upright strip is one band wide");
            Height(band).ShouldBe(50.0, 1e-9);
        }

        static DrawingFrame Turned(bool rotWithShape) => ShapeFrame(
            new ModelShapeFill.Gradient(TwoStops, new GradientShading.Linear(0, false), rotWithShape, null),
            transform: new ModelShapeTransform(null, null, null, null, 5400000, null, null));

        static IrFillPathOp[] Fills(DrawingFrame frame, IrRect rect) =>
        [
            .. (ShapeFramePainter.Plan(frame, rect, Where, Report())?.Paint(new FrameTransform(0.0, 0.0, 1.0), rect) ?? [])
                .OfType<IrFillPathOp>(),
        ];
    }

    [Fact]
    public void An_a_path_gradient_bands_concentrically_and_a_circle_one_says_its_contour_is_rect_s()
    {
        // OPEN-39 (c) and (d): an a:path gradient is concentric rectangles toward its fillToRect,
        // the first band the focus itself. `rect` is the construction exactly; `circle` is banded
        // the same way and the frame's detail names the deviation.
        var focus = new GradientRectangle(50000, 50000, 50000, 50000);

        var rectReport = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> rect = Painted(Plan(
            ShapeFrame(new ModelShapeFill.Gradient(TwoStops, new GradientShading.Path("rect", focus), true, null)),
            rectReport));

        // A point focus has no area of its own, so 31 rings reach the page.
        rect.OfType<IrFillPathOp>().Count().ShouldBe(31);
        LayoutReport.Seal(rectReport).Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldContain("32 bands");

        var circleReport = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> circle = Painted(Plan(
            ShapeFrame(new ModelShapeFill.Gradient(TwoStops, new GradientShading.Path("circle", focus), true, null)),
            circleReport));

        circle.OfType<IrFillPathOp>().Select(static fill => fill.Rgba)
            .ShouldBe(rect.OfType<IrFillPathOp>().Select(static fill => fill.Rgba));
        LayoutReport.Seal(circleReport).Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldContain("is not rect");
    }

    [Fact]
    public void A_tile_smaller_than_the_box_is_laid_once_and_the_frame_says_it_was_not_repeated()
    {
        // §20.1.8.59 tiles a:tileRect across the box; OPEN-39 (e) lays it once. An empty
        // <a:tileRect/> is the box itself, needs no copy and costs nothing.
        var whole = new ReportBuilder(LayoutStageMessages.Messages);
        Painted(Plan(ShapeFrame(new ModelShapeFill.Gradient(
            TwoStops, new GradientShading.Linear(0, false), true, new GradientRectangle(0, 0, 0, 0))), whole));
        LayoutReport.Seal(whole).Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldNotContain("a:tileRect");

        var half = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> ops = Painted(Plan(ShapeFrame(new ModelShapeFill.Gradient(
            TwoStops, new GradientShading.Linear(0, false), true, new GradientRectangle(50000, 0, 0, 0))), half));

        LayoutReport.Seal(half).Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldContain("a:tileRect");

        // The left half is outside the tile and takes the first band's colour: the first fill is
        // the box's left half and the 31 after it are the tile's strips.
        IrFillPathOp first = ops.OfType<IrFillPathOp>().First();
        Width(first).ShouldBe(50.0 + (50.0 / 32.0), 1e-9);
    }

    [Fact]
    public void A_grpFill_member_bands_its_groups_gradient()
    {
        // §4's a:grpFill row is resolved before the fill is read, so a member inheriting a gradient
        // is banded exactly as one that states it.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> ops = Painted(ShapeFramePainter.Plan(
            new DrawingFrame(
                DrawingFrameKind.GroupShape,
                GraphicFrameContent.None,
                Anchor,
                FrameName,
                Hidden: false,
                ChartPartName: null,
                ImagePartName: null,
                PictureSource.None,
                new GroupContent(
                    new ModelShapeTransform(
                        new EmuVector(0, 0),
                        new EmuVector(1270000, 635000),
                        new EmuVector(0, 0),
                        new EmuVector(1270000, 635000),
                        null,
                        null,
                        null),
                    Linear(0),
                    ShapeEffects.None,
                    [
                        new GroupMember(
                            DrawingFrameKind.Shape,
                            GraphicFrameContent.None,
                            "Member",
                            Hidden: false,
                            new ShapeContent(
                                new ShapeGeometry.Preset("rect", []),
                                new ModelShapeTransform(new EmuVector(0, 0), new EmuVector(1270000, 635000), null, null, null, null, null),
                                new ModelShapeFill.Group(),
                                Line: null,
                                ShapeEffects.None,
                                StyleReferences: null,
                                Text: null),
                            ChartPartName: null,
                            ImagePartName: null,
                            PictureSource.None),
                    ]),
                PrintsWithSheet: true),
            Frame,
            Where,
            report));

        ops.OfType<IrFillPathOp>().Count().ShouldBe(32);
        LayoutReport.Seal(report).Warnings.ShouldHaveSingleItem().Code.ShouldBe(ShapeWarnings.GradientBanded);
    }

    [Theory]
    [InlineData("line")]
    [InlineData("straightConnector1")]
    public void A_gradient_on_an_outline_that_encloses_no_area_draws_nothing_and_approximates_nothing(string preset)
    {
        // Two routes to an outline no fill can show on. `straightConnector1`'s one path states
        // fill="none" (§2.1's fill-mode rule); `line`'s states no @fill, takes §20.1.9.15's default
        // `norm`, and is still one open run from corner to corner — a fill there covers nothing. A
        // gradient on either is no deviation from anything that could have been drawn, so it costs
        // neither an `approximated` grade nor a W4202 claiming a strip count about no ink.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        Plan(ShapeFrame(Linear(0), preset: preset), report).ShouldBeNull();

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Rendered).ShouldNotBeNull(preset);
        sealed_.Warnings.ShouldBeEmpty(preset);
    }

    [Fact]
    public void A_gradient_line_is_stroked_in_the_one_colour_its_stops_take_at_the_midpoint()
    {
        // OPEN-40: §5 states no gradient row and a strokePath has one rgba, so the line takes FS-01
        // §6.5's M1 rule — black to white is 127.5 per channel there, 128 rounded half away from
        // zero — and W4215 names the reading.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ModelShapeFill gradient = new ModelShapeFill.Gradient(
            [new GradientStopEntry(0, ShapeColor.Of(Rgba.Black)), new GradientStopEntry(100000, ShapeColor.Of(Rgba.White))],
            new GradientShading.Linear(0, false),
            true,
            null);

        IReadOnlyList<IrOp> ops = Painted(Plan(
            ShapeFrame(fill: ModelShapeFill.Nothing, line: new ModelShapeLine(12700, null, null, null, null, null, null, null, null, gradient)),
            report));

        ops.OfType<IrStrokePathOp>().ShouldHaveSingleItem().Rgba.ShouldBe(0x808080FFu);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldContain("OPEN-40");

        ReportWarning raised = sealed_.Warnings.ShouldHaveSingleItem();
        raised.Code.ShouldBe(ShapeWarnings.LineApproximated);
        raised.Message.ShouldContain("a:gradFill inside a:ln");
    }

    /// <summary>A fresh report accumulator.</summary>
    private static ReportBuilder Report() => new(LayoutStageMessages.Messages);

    /// <summary>The usable stops <see cref="TwoStops"/> become.</summary>
    private static GradientBandStop[] Stops() =>
        [new GradientBandStop(0.0, new Rgba(0xFFFFFFFFu)), new GradientBandStop(1.0, new Rgba(0x4472C4FFu))];

    /// <summary>A two-stop <c>a:lin</c> gradient at an angle, set to rotate with its shape.</summary>
    private static ModelShapeFill.Gradient Linear(int angle) =>
        new(TwoStops, new GradientShading.Linear(angle, false), true, null);

    /// <summary>Plans one frame in <see cref="Frame"/>.</summary>
    private static ShapeFramePlan? Plan(DrawingFrame frame, ReportBuilder report) =>
        ShapeFramePainter.Plan(frame, Frame, Where, report);

    /// <summary>The plan's ops on a page at the sheet's own origin and scale.</summary>
    private static IReadOnlyList<IrOp> Painted(ShapeFramePlan? plan) =>
        plan is null ? [] : plan.Paint(new FrameTransform(0.0, 0.0, 1.0), Frame);

    /// <summary>A one-page document carrying the ops, for the canonical writer.</summary>
    private static DocumentIr Page(IReadOnlyList<IrOp> ops) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
        [],
        [],
        [new IrPage(612.0, 792.0, ops)]);

    /// <summary>One <c>xdr:sp</c> frame: a preset carrying the fill and line given.</summary>
    private static DrawingFrame ShapeFrame(
        ModelShapeFill fill,
        string preset = "rect",
        ModelShapeLine? line = null,
        ModelShapeTransform? transform = null) => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        Anchor,
        FrameName,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new ShapeContent(
            new ShapeGeometry.Preset(preset, []),
            transform,
            fill,
            line,
            ShapeEffects.None,
            StyleReferences: null,
            Text: null),
        PrintsWithSheet: true);

    /// <summary>A one-cell anchor; the painter takes its rectangle as an argument, not from here.</summary>
    private static DrawingAnchor Anchor { get; } = new(
        DrawingAnchorKind.OneCell,
        From: null,
        To: null,
        new EmuVector(0, 0),
        new EmuVector(1270000, 635000));

    /// <summary>The smallest <c>y</c> a fill's path reaches.</summary>
    private static double Top(IrFillPathOp fill) => Coordinates(fill, 1).Min();

    /// <summary>How wide a fill's path is.</summary>
    private static double Width(IrFillPathOp fill) => Coordinates(fill, 0).Max() - Coordinates(fill, 0).Min();

    /// <summary>How tall a fill's path is.</summary>
    private static double Height(IrFillPathOp fill) => Coordinates(fill, 1).Max() - Coordinates(fill, 1).Min();

    /// <summary>Every <c>x</c> (axis 0) or <c>y</c> (axis 1) of a fill's path.</summary>
    private static IEnumerable<double> Coordinates(IrFillPathOp fill, int axis) =>
        fill.Path.Where(static segment => segment.Args.Length >= 2).Select(segment => segment.Args[axis]);
}
