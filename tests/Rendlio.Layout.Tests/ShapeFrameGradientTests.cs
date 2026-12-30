using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using ModelGeometryPath = Rendlio.Model.GeometryPath;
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
        // the sheet and stay vertical (OPEN-39 (b)). Each band is painted over its own strip and the
        // next one's (GradientBand.Painted), so its op is two strips across, the last band's one.
        var square = new IrRect(0.0, 0.0, 50.0, 50.0);

        IrFillPathOp[] turned = Fills(Turned(rotWithShape: true), square);
        IrFillPathOp[] upright = Fills(Turned(rotWithShape: false), square);

        turned.Length.ShouldBe(32);
        upright.Length.ShouldBe(32);

        for (int k = 0; k < 32; k++)
        {
            Height(turned[k]).ShouldBe(Strips(k) * 50.0 / 32.0, 1e-9, $"a turned band runs across the sheet, band {k}");
            Width(turned[k]).ShouldBe(50.0, 1e-9);

            Width(upright[k]).ShouldBe(Strips(k) * 50.0 / 32.0, 1e-9, $"an upright band runs down it, band {k}");
            Height(upright[k]).ShouldBe(50.0, 1e-9);
        }

        static DrawingFrame Turned(bool rotWithShape) => ShapeFrame(
            new ModelShapeFill.Gradient(TwoStops, new GradientShading.Linear(0, false), rotWithShape, null),
            transform: new ModelShapeTransform(null, null, null, null, 5400000, null, null));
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

        // The left half is outside the tile and takes the first band's colour: the first band shows
        // over the box's left half and the tile's first strip, up to where the second band begins,
        // and the 31 after it are the tile's strips.
        IrFillPathOp[] fills = [.. ops.OfType<IrFillPathOp>()];
        Left(fills[0]).ShouldBe(0.0, 1e-9);
        Left(fills[1]).ShouldBe(50.0 + (50.0 / 32.0), 1e-9);
    }

    [Fact]
    public void A_grpFill_member_bands_its_groups_gradient()
    {
        // §4's a:grpFill row is resolved before the fill is read, so a member inheriting a gradient
        // is banded exactly as one that states it.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        using var text = ShapeTextStage.Create(report);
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
            report,
            text.Layout,
            TestPictures.None));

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

    [Fact]
    public void A_gradient_line_whose_stops_name_no_colour_draws_no_stroke_and_still_says_why()
    {
        // OPEN-40's second clause: "a gradient with no usable stop draws no stroke". The frame has no
        // fill either, so nothing is painted at all — and the reading is still recorded, because the
        // line the file stated is not on the page.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ModelShapeFill colourless = new ModelShapeFill.Gradient(
            [new GradientStopEntry(0, null), new GradientStopEntry(100000, null)],
            new GradientShading.Linear(0, false),
            true,
            null);

        Plan(
            ShapeFrame(fill: ModelShapeFill.Nothing, line: new ModelShapeLine(12700, null, null, null, null, null, null, null, null, colourless)),
            report).ShouldBeNull("no fill and no stroke");

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldContain("OPEN-40");
        sealed_.Warnings.ShouldHaveSingleItem().Code.ShouldBe(ShapeWarnings.LineApproximated);
    }

    [Theory]
    [InlineData(5400000, true, "top")]
    [InlineData(16200000, true, "bottom")]
    [InlineData(5400000, false, "left")]
    [InlineData(16200000, false, "left")]
    public void The_first_stop_follows_the_shapes_left_edge_only_when_the_fill_rotates_with_it(
        int rotation,
        bool rotWithShape,
        string edge)
    {
        // §20.1.8.41 puts a 0° gradient's first stop at the left of the box it is laid over, and
        // @rot turns the shape clockwise (§20.1.10.3, +y down per FS-00 §6): a quarter turn takes the
        // shape's left edge to the top of the sheet and three quarters take it to the bottom. With
        // @rotWithShape set the bands turn with the shape, so the white end goes with that edge;
        // clear, they are taken on the sheet and the white end stays on the left (OPEN-39 (b)). The
        // strip dimensions alone cannot tell a quarter turn one way from one the other way. Band 0 is
        // painted over band 1's strip too, so where its colour stops showing is band 1's first edge.
        var square = new IrRect(0.0, 0.0, 50.0, 50.0);
        IrFillPathOp[] bands = Fills(
            ShapeFrame(
                new ModelShapeFill.Gradient(TwoStops, new GradientShading.Linear(0, false), rotWithShape, null),
                transform: Rotated(rotation)),
            square);

        bands.Length.ShouldBe(32);
        bands[0].Rgba.ShouldBe(GradientBands.ColourAt(Stops(), 0.5 / 32.0).Value, "band 0 is the first stop's end");

        const double strip = 50.0 / 32.0;
        switch (edge)
        {
            case "top":
                Top(bands[0]).ShouldBe(0.0, 1e-9);
                Top(bands[1]).ShouldBe(strip, 1e-9);
                Bottom(bands[^1]).ShouldBe(50.0, 1e-9);
                break;

            case "bottom":
                Bottom(bands[0]).ShouldBe(50.0, 1e-9);
                Bottom(bands[1]).ShouldBe(50.0 - strip, 1e-9);
                Top(bands[^1]).ShouldBe(0.0, 1e-9);
                break;

            default:
                Left(bands[0]).ShouldBe(0.0, 1e-9);
                Left(bands[1]).ShouldBe(strip, 1e-9);
                Right(bands[^1]).ShouldBe(50.0, 1e-9);
                break;
        }
    }

    [Theory]
    [InlineData(true, false, 0, true)]
    [InlineData(true, false, 0, false)]
    [InlineData(false, true, 5400000, true)]
    [InlineData(false, true, 5400000, false)]
    public void A_flip_mirrors_the_bands_with_the_shape_only_when_the_fill_rotates_with_it(
        bool flipH,
        bool flipV,
        int angle,
        bool rotWithShape)
    {
        // OPEN-39 (b): with @rotWithShape set the bands are "carried by its whole transform, a flip
        // included"; clear, they are taken on the sheet. So @flipH moves a 0° gradient's first stop
        // from the left edge to the right one, and @flipV a 90° gradient's from the top to the
        // bottom — set only. A flip with no rotation composes with nothing, so no W4216 either way.
        // Band 0 is painted over band 1's strip too, so band 0's strip ends where band 1 begins.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IrFillPathOp[] bands =
        [
            .. Painted(Plan(
                ShapeFrame(
                    new ModelShapeFill.Gradient(TwoStops, new GradientShading.Linear(angle, false), rotWithShape, null),
                    transform: new ModelShapeTransform(null, null, null, null, null, flipH, flipV)),
                report)).OfType<IrFillPathOp>(),
        ];

        bands.Length.ShouldBe(32);
        bands[0].Rgba.ShouldBe(GradientBands.ColourAt(Stops(), 0.5 / 32.0).Value);

        bool mirrored = rotWithShape;
        if (flipH)
        {
            (mirrored ? Right(bands[0]) : Left(bands[0])).ShouldBe(mirrored ? 100.0 : 0.0, 1e-9);
            (mirrored ? Right(bands[1]) : Left(bands[1])).ShouldBe(mirrored ? 100.0 - (100.0 / 32.0) : 100.0 / 32.0, 1e-9);
        }
        else
        {
            (mirrored ? Bottom(bands[0]) : Top(bands[0])).ShouldBe(mirrored ? 50.0 : 0.0, 1e-9);
            (mirrored ? Bottom(bands[1]) : Top(bands[1])).ShouldBe(mirrored ? 50.0 - (50.0 / 32.0) : 50.0 / 32.0, 1e-9);
        }

        LayoutReport.Seal(report).Warnings.ShouldHaveSingleItem().Code.ShouldBe(ShapeWarnings.GradientBanded);
    }

    [Fact]
    public void Two_filled_paths_are_banded_separately_each_in_its_own_shading_and_W4202_counts_the_bands_either_reached()
    {
        // FS-19 §4: "two paths stay two ops, because §2.1's shading modes can give them two colours",
        // and W4202 carries "the number of bands that reached the outline". Path A covers the left
        // three quarters of a 100 × 50 box and path B, `darken`, the right three: under a 0°
        // gradient A reaches bands 0–23 and B bands 8–31, so 48 fills — A's in band order, then B's
        // — and W4202 says 32, the bands either reached, which is neither path's 24 nor the 48 ops.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IrFillPathOp[] fills =
        [
            .. Painted(Plan(ShapeFrame(Linear(0), geometry: Overlapping()), report)).OfType<IrFillPathOp>(),
        ];

        fills.Length.ShouldBe(48);

        for (int k = 0; k < 24; k++)
        {
            fills[k].Rgba.ShouldBe(GradientBands.ColourAt(Stops(), (k + 0.5) / 32.0).Value, $"path A, band {k}");
            Left(fills[k]).ShouldBe(k * 100.0 / 32.0, 1e-9, $"path A, band {k}");
        }

        for (int k = 8; k < 32; k++)
        {
            IrFillPathOp fill = fills[24 + k - 8];
            Rgba band = GradientBands.ColourAt(Stops(), (k + 0.5) / 32.0);

            fill.Rgba.ShouldBe(ShapeStyleTables.Shaded(band, GeometryPathFill.Darken).Value, $"path B, band {k}");
            fill.Rgba.ShouldNotBe(band.Value, $"path B, band {k} is darkened");
            Left(fill).ShouldBe(k * 100.0 / 32.0, 1e-9, $"path B, band {k}");
        }

        LayoutReport.Seal(report).Warnings.ShouldHaveSingleItem().Message
            .ShouldBe("Gradient fill banded into 32 strips");
    }

    [Fact]
    public void One_usable_stop_over_two_filled_paths_is_each_paths_own_shading_of_that_stop()
    {
        // OPEN-39 (i)'s single stop on the multi-path arm: one solid per filled path, each shaded by
        // its own §2.1 mode, and W4202 says 1.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IrFillPathOp[] fills =
        [
            .. Painted(Plan(
                ShapeFrame(
                    new ModelShapeFill.Gradient([TwoStops[1]], new GradientShading.Linear(0, false), true, null),
                    geometry: Overlapping()),
                report)).OfType<IrFillPathOp>(),
        ];

        fills.Select(static fill => fill.Rgba).ShouldBe(
        [
            0x4472C4FFu,
            ShapeStyleTables.Shaded(new Rgba(0x4472C4FFu), GeometryPathFill.Darken).Value,
        ]);

        LayoutReport.Seal(report).Warnings.ShouldHaveSingleItem().Message
            .ShouldBe("Gradient fill banded into 1 strips");
    }

    [Fact]
    public void A_gradient_stating_no_shade_element_is_banded_as_an_unscaled_a_lin_at_zero_degrees()
    {
        // OPEN-39 (g): EG_ShadeProperties is minOccurs="0", and a gradient with neither a:lin nor
        // a:path is laid out as an unscaled 0° a:lin — vertical strips, the first stop on the left,
        // each painted over the next strip too.
        IrFillPathOp[] bands =
        [
            .. Painted(Plan(ShapeFrame(new ModelShapeFill.Gradient(TwoStops, null, true, null)), Report()))
                .OfType<IrFillPathOp>(),
        ];

        bands.Length.ShouldBe(32);
        for (int k = 0; k < 32; k++)
        {
            bands[k].Rgba.ShouldBe(GradientBands.ColourAt(Stops(), (k + 0.5) / 32.0).Value, $"band {k}");
            Left(bands[k]).ShouldBe(k * 100.0 / 32.0, 1e-9, $"band {k}");
            Width(bands[k]).ShouldBe(Strips(k) * 100.0 / 32.0, 1e-9, $"band {k}");
            Height(bands[k]).ShouldBe(50.0, 1e-9, $"band {k}");
        }
    }

    [Fact]
    public void An_a_path_gradient_with_no_fillToRect_is_one_band_the_whole_box_in_the_first_stops_colour()
    {
        // OPEN-39 (h): an absent a:fillToRect is four zero insets, CT_RelativeRect's defaults, which
        // by §20.1.8.31's own sentence makes the whole box the centre shade. So one band is drawn —
        // the box, in the colour at position 0 — the 31 rings have no area, and W4202 says 1.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IrFillPathOp only = Painted(Plan(
                ShapeFrame(new ModelShapeFill.Gradient(TwoStops, new GradientShading.Path("rect", null), true, null)),
                report))
            .OfType<IrFillPathOp>()
            .ShouldHaveSingleItem();

        only.Rgba.ShouldBe(0xFFFFFFFFu, "the first stop");
        Left(only).ShouldBe(0.0, 1e-9);
        Top(only).ShouldBe(0.0, 1e-9);
        Width(only).ShouldBe(100.0, 1e-9);
        Height(only).ShouldBe(50.0, 1e-9);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Warnings.ShouldHaveSingleItem().Message.ShouldBe("Gradient fill banded into 1 strips");
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldNotContain("is not rect");
    }

    [Theory]
    [InlineData("shape")]
    [InlineData("triangle")]
    [InlineData(null)]
    public void An_a_path_gradient_whose_path_is_not_rect_is_banded_on_rects_rectangles_and_says_so(string? kind)
    {
        // OPEN-39 (d) names `circle`, `shape` and "an absent or unknown @path" alike: §20.1.10.38
        // states no geometry for either contour, so every one of them is banded as `rect` is and the
        // frame's detail names the deviation. `circle` is driven by
        // An_a_path_gradient_bands_concentrically_and_a_circle_one_says_its_contour_is_rect_s.
        var focus = new GradientRectangle(50000, 50000, 50000, 50000);
        var report = new ReportBuilder(LayoutStageMessages.Messages);

        uint[] drawn =
        [
            .. Painted(Plan(
                    ShapeFrame(new ModelShapeFill.Gradient(TwoStops, new GradientShading.Path(kind, focus), true, null)),
                    report))
                .OfType<IrFillPathOp>()
                .Select(static fill => fill.Rgba),
        ];

        uint[] asRect =
        [
            .. Painted(Plan(
                    ShapeFrame(new ModelShapeFill.Gradient(TwoStops, new GradientShading.Path("rect", focus), true, null)),
                    Report()))
                .OfType<IrFillPathOp>()
                .Select(static fill => fill.Rgba),
        ];

        drawn.ShouldBe(asRect);
        LayoutReport.Seal(report).Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldContain("is not rect");
    }

    [Fact]
    public void A_tile_that_contains_the_box_is_exact_and_one_with_no_area_is_replaced_by_the_box()
    {
        // OPEN-39 (e)'s other two arms. A tile outset by a quarter on every side contains the box,
        // needs no copy, and costs nothing: the colour band runs over the tile's 150 pt, so the
        // box's 100 pt reach bands 5 to 26 — 22 of them. A tile whose left and right insets meet
        // has no area, is replaced by the box, and the detail says so.
        var outsetReport = new ReportBuilder(LayoutStageMessages.Messages);
        IrFillPathOp[] outset =
        [
            .. Painted(Plan(
                    ShapeFrame(new ModelShapeFill.Gradient(
                        TwoStops, new GradientShading.Linear(0, false), true, new GradientRectangle(-25000, -25000, -25000, -25000))),
                    outsetReport))
                .OfType<IrFillPathOp>(),
        ];

        outset.Length.ShouldBe(22);
        outset[0].Rgba.ShouldBe(GradientBands.ColourAt(Stops(), 5.5 / 32.0).Value, "band 5 is the first the box reaches");
        Left(outset[0]).ShouldBe(0.0, 1e-9);
        outset[^1].Rgba.ShouldBe(GradientBands.ColourAt(Stops(), 26.5 / 32.0).Value, "band 26 is the last");

        CompatibilityReport outsetSealed = LayoutReport.Seal(outsetReport);
        outsetSealed.Warnings.ShouldHaveSingleItem().Message.ShouldBe("Gradient fill banded into 22 strips");
        outsetSealed.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldNotContain("a:tileRect");

        var emptyReport = new ReportBuilder(LayoutStageMessages.Messages);
        IrFillPathOp[] empty =
        [
            .. Painted(Plan(
                    ShapeFrame(new ModelShapeFill.Gradient(
                        TwoStops, new GradientShading.Linear(0, false), true, new GradientRectangle(50000, 0, 50000, 0))),
                    emptyReport))
                .OfType<IrFillPathOp>(),
        ];

        empty.Length.ShouldBe(32, "the box, banded whole");
        Left(empty[1]).ShouldBe(100.0 / 32.0, 1e-9);

        CompatibilityReport emptySealed = LayoutReport.Seal(emptyReport);
        emptySealed.Warnings.ShouldHaveSingleItem().Message.ShouldBe("Gradient fill banded into 32 strips");
        emptySealed.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldContain("a:tileRect");
    }

    [Fact]
    public void The_bands_are_drawn_before_the_stroke_and_only_the_stroke_keeps_the_outlines_curves()
    {
        // FS-19 §4: "The ink of a band is that polyline; the shape's own stroke keeps its curves
        // (§2.4)" — and the class's own order, a shape's fill ops before its stroke ops. An ellipse's
        // bands are M/L/Z polygons flattened at the stated tolerance; its stroke is still the four
        // cubic arcs.
        IReadOnlyList<IrOp> ops = Painted(Plan(
            ShapeFrame(
                Linear(5400000),
                preset: "ellipse",
                line: new ModelShapeLine(12700, null, null, null, null, null, null, null, null, new ModelShapeFill.Solid(ShapeColor.Of(Rgba.Black)))),
            Report()));

        IrOp[] painted = [.. ops];
        int lastFill = Array.FindLastIndex(painted, static op => op is IrFillPathOp);
        int stroke = Array.FindIndex(painted, static op => op is IrStrokePathOp);

        painted.OfType<IrFillPathOp>().Count().ShouldBe(32);
        stroke.ShouldBeGreaterThan(lastFill, "every band before the stroke");
        painted.OfType<IrStrokePathOp>().ShouldHaveSingleItem().Path.ShouldContain(static segment => segment.Cmd == 'C');
        painted.OfType<IrFillPathOp>()
            .SelectMany(static fill => fill.Path)
            .ShouldAllBe(static segment => segment.Cmd == 'M' || segment.Cmd == 'L' || segment.Cmd == 'Z');
    }

    [Theory]
    [InlineData("rect", "donut", 32)]
    [InlineData("donut", "rect", 26)]
    public void A_group_whose_two_members_band_different_counts_raises_one_W4202_with_the_first_members(
        string first,
        string second,
        int reported)
    {
        // FS-19's Warning-codes table: W4202 is "per frame", and "where two firings differ in their
        // arguments the first is the one reported". At 30° a rect reaches all 32 bands of its box and
        // a donut 26 (see A_page_of_bands_passes_IrValidator), so a group holding both is one W4202
        // whose count is whichever member came first — and both members are still drawn.
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        using var text = ShapeTextStage.Create(report);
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
                    Fill: null,
                    ShapeEffects.None,
                    [Member(first, Linear(1800000)), Member(second, Linear(1800000))]),
                PrintsWithSheet: true),
            Frame,
            Where,
            report,
            text.Layout,
            TestPictures.None));

        ops.OfType<IrFillPathOp>().Count().ShouldBe(32 + 26);

        ReportWarning w4202 = LayoutReport.Seal(report).Warnings.ShouldHaveSingleItem();
        w4202.Code.ShouldBe(ShapeWarnings.GradientBanded);
        w4202.Message.ShouldBe($"Gradient fill banded into {reported} strips");

        static GroupMember Member(string preset, ModelShapeFill fill) => new(
            DrawingFrameKind.Shape,
            GraphicFrameContent.None,
            preset,
            Hidden: false,
            new ShapeContent(
                new ShapeGeometry.Preset(preset, []),
                new ModelShapeTransform(new EmuVector(0, 0), new EmuVector(1270000, 635000), null, null, null, null, null),
                fill,
                Line: null,
                ShapeEffects.None,
                StyleReferences: null,
                Text: null),
            ChartPartName: null,
            ImagePartName: null,
            PictureSource.None);
    }

    [Theory]
    [MemberData(nameof(ShapeOutlineTests.Tier1Presets), MemberType = typeof(ShapeOutlineTests))]
    public void Every_tier_1_preset_turned_and_banded_either_way_paints_valid_IR_within_32_ops_a_path(string preset)
    {
        // FS-08 §7's gate at emit time, and FS-19 §4's "≤ 32 ops per path", over the whole of §2.2's
        // table: each preset turned 30° and banded by an a:lin at 30°, a scaled one at 45° and an
        // a:path toward an off-centre focus, with @rotWithShape set (bands in the shape's own box,
        // carried by the turn) and clear (bands on the sheet over the turned box's bounds).
        ShapeOutline.TryBuildPreset(preset, Frame.W, Frame.H, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue(preset);
        int filledPaths = outline.Count(static path => path.Fill != GeometryPathFill.None);

        GradientShading[] shadings =
        [
            new GradientShading.Linear(1800000, false),
            new GradientShading.Linear(2700000, true),
            new GradientShading.Path("rect", new GradientRectangle(10000, 30000, 50000, 20000)),
        ];

        foreach (GradientShading shading in shadings)
        {
            foreach (bool rotWithShape in (bool[])[true, false])
            {
                string where = $"{preset}, {shading}, rotWithShape {rotWithShape}";
                IReadOnlyList<IrOp> ops = Painted(Plan(
                    ShapeFrame(new ModelShapeFill.Gradient(TwoStops, shading, rotWithShape, null), preset, transform: Rotated(1800000)),
                    Report()));

                IrProbe.Validate(ops).ShouldBeEmpty(where);
                ops.OfType<IrFillPathOp>().Count().ShouldBeLessThanOrEqualTo(GradientBands.MaxCount * filledPaths, where);
            }
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100001)]
    public void A_stop_one_step_off_either_end_of_the_band_is_dropped_and_the_rest_are_banded(int position)
    {
        // OPEN-39 (i) at the two boundaries: @pos is ST_PositiveFixedPercentage, 0 to 100000, and a
        // stop one unit outside it names no point on the band. It has to be dropped rather than
        // clamped or passed on — GradientBands refuses a position outside [0, 1] — so a red stop
        // just off either end leaves white to 4472C4 exactly as the two-stop control paints it.
        IReadOnlyList<GradientStopEntry> stops =
            [TwoStops[0], new GradientStopEntry(position, ShapeColor.Of(new Rgba(0xFF0000FFu))), TwoStops[1]];

        uint[] control = [.. Painted(Plan(ShapeFrame(Linear(0)), Report())).OfType<IrFillPathOp>().Select(static fill => fill.Rgba)];
        uint[] dropped = [.. Painted(Plan(
                ShapeFrame(new ModelShapeFill.Gradient(stops, new GradientShading.Linear(0, false), true, null)),
                Report()))
            .OfType<IrFillPathOp>()
            .Select(static fill => fill.Rgba)];

        dropped.ShouldBe(control);
    }

    [Fact]
    public void A_diagnose_bands_a_two_cell_frame_in_its_authored_box_so_only_W4202s_number_can_differ_from_a_conversion()
    {
        // FS-09 §5 and FS-19 §11: a diagnose grades a two-cell frame in its own a:xfrm/a:ext — the
        // extent it was authored at — where a conversion bands it over FS-03 §14's frameRect, and
        // W4202's count is then the one number the two verbs can disagree on, never whether W4202
        // is raised or the grade. A donut authored at 100 × 50 under a 30° gradient reaches 26 bands
        // of that box (A_page_of_bands_passes_IrValidator); laid into a square frameRect, the circle
        // it becomes spans the square's colour band from 18.3 to 118.3 of 136.6, bands 4 to 27: 24.
        DrawingFrame frame = new(
            DrawingFrameKind.Shape,
            GraphicFrameContent.None,
            new DrawingAnchor(DrawingAnchorKind.TwoCell, From: null, To: null, Position: null, Extent: null),
            FrameName,
            Hidden: false,
            ChartPartName: null,
            ImagePartName: null,
            PictureSource.None,
            new ShapeContent(
                new ShapeGeometry.Preset("donut", []),
                new ModelShapeTransform(new EmuVector(0, 0), new EmuVector(1270000, 635000), null, null, null, null, null),
                Linear(1800000),
                Line: null,
                ShapeEffects.None,
                StyleReferences: null,
                Text: null),
            PrintsWithSheet: true);

        var diagnosed = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePainter.Grade(frame, Where, TestPictures.None, diagnosed);

        var converted = new ReportBuilder(LayoutStageMessages.Messages);
        using var text = ShapeTextStage.Create(converted);
        ShapeFramePainter.Plan(frame, new IrRect(0.0, 0.0, 100.0, 100.0), Where, converted, text.Layout, TestPictures.None)
            .ShouldNotBeNull()
            .Paint(new FrameTransform(0.0, 0.0, 1.0), new IrRect(0.0, 0.0, 100.0, 100.0))
            .OfType<IrFillPathOp>()
            .Count()
            .ShouldBe(24, "what the conversion draws is what its W4202 counts");

        CompatibilityReport graded = LayoutReport.Seal(diagnosed);
        graded.Warnings.ShouldHaveSingleItem().Message.ShouldBe("Gradient fill banded into 26 strips");
        graded.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated).ShouldNotBeNull();

        CompatibilityReport painted = LayoutReport.Seal(converted);
        painted.Warnings.ShouldHaveSingleItem().Message.ShouldBe("Gradient fill banded into 24 strips");
        painted.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated).ShouldNotBeNull();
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
    private static ShapeFramePlan? Plan(DrawingFrame frame, ReportBuilder report)
    {
        using var text = ShapeTextStage.Create(report);
        return ShapeFramePainter.Plan(frame, Frame, Where, report, text.Layout, TestPictures.None);
    }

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

    /// <summary>
    /// One <c>xdr:sp</c> frame: a preset — or the geometry given — carrying the fill and line given.
    /// </summary>
    private static DrawingFrame ShapeFrame(
        ModelShapeFill fill,
        string preset = "rect",
        ModelShapeLine? line = null,
        ModelShapeTransform? transform = null,
        ShapeGeometry? geometry = null) => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        Anchor,
        FrameName,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new ShapeContent(
            geometry ?? new ShapeGeometry.Preset(preset, []),
            transform,
            fill,
            line,
            ShapeEffects.None,
            StyleReferences: null,
            Text: null),
        PrintsWithSheet: true);

    /// <summary>An <c>a:xfrm</c> stating a rotation and nothing else.</summary>
    private static ModelShapeTransform Rotated(int rotation) => new(null, null, null, null, rotation, null, null);

    /// <summary>
    /// An <c>a:custGeom</c> of two overlapping rectangles: a <c>norm</c> path over the left three
    /// quarters of the box and a <c>darken</c> one over the right three, in the shape's own
    /// coordinate space (no <c>@w</c>/<c>@h</c>).
    /// </summary>
    private static ShapeGeometry.Custom Overlapping() => new(
        Adjustments: [],
        Guides: [new GeometryGuide("q1", "*/ w 1 4"), new GeometryGuide("q3", "*/ w 3 4")],
        TextRectangle: null,
        Paths: [Rectangle(PathFillMode.Normal, "l", "q3"), Rectangle(PathFillMode.Darken, "q1", "r")]);

    /// <summary>One closed rectangular <c>a:path</c> from <paramref name="left"/> to <paramref name="right"/>, full height.</summary>
    private static ModelGeometryPath Rectangle(PathFillMode fill, string left, string right) => new(
        Width: null,
        Height: null,
        fill,
        Stroke: true,
        ExtrusionOk: false,
        [
            new PathCommand(PathCommandKind.MoveTo, "moveTo", [left, "t"]),
            new PathCommand(PathCommandKind.LineTo, "lnTo", [right, "t"]),
            new PathCommand(PathCommandKind.LineTo, "lnTo", [right, "b"]),
            new PathCommand(PathCommandKind.LineTo, "lnTo", [left, "b"]),
            new PathCommand(PathCommandKind.Close, "close", []),
        ]);

    /// <summary>The fills a frame paints on a page at the sheet's own origin and scale.</summary>
    private static IrFillPathOp[] Fills(DrawingFrame frame, IrRect rect)
    {
        ReportBuilder report = Report();
        using var text = ShapeTextStage.Create(report);
        return
        [
            .. (ShapeFramePainter.Plan(frame, rect, Where, report, text.Layout, TestPictures.None)?.Paint(new FrameTransform(0.0, 0.0, 1.0), rect) ?? [])
                .OfType<IrFillPathOp>(),
        ];
    }

    /// <summary>A one-cell anchor; the painter takes its rectangle as an argument, not from here.</summary>
    private static DrawingAnchor Anchor { get; } = new(
        DrawingAnchorKind.OneCell,
        From: null,
        To: null,
        new EmuVector(0, 0),
        new EmuVector(1270000, 635000));

    /// <summary>
    /// How many strips band <paramref name="band"/>'s op covers out of 32: its own and, where there
    /// is one, the next band's (<see cref="GradientBand.Painted"/>, every stop here being opaque).
    /// </summary>
    private static int Strips(int band) => Math.Min(2, 32 - band);

    /// <summary>The smallest <c>y</c> a fill's path reaches.</summary>
    private static double Top(IrFillPathOp fill) => Coordinates(fill, 1).Min();

    /// <summary>The largest <c>y</c> a fill's path reaches.</summary>
    private static double Bottom(IrFillPathOp fill) => Coordinates(fill, 1).Max();

    /// <summary>The smallest <c>x</c> a fill's path reaches.</summary>
    private static double Left(IrFillPathOp fill) => Coordinates(fill, 0).Min();

    /// <summary>The largest <c>x</c> a fill's path reaches.</summary>
    private static double Right(IrFillPathOp fill) => Coordinates(fill, 0).Max();

    /// <summary>How wide a fill's path is.</summary>
    private static double Width(IrFillPathOp fill) => Coordinates(fill, 0).Max() - Coordinates(fill, 0).Min();

    /// <summary>How tall a fill's path is.</summary>
    private static double Height(IrFillPathOp fill) => Coordinates(fill, 1).Max() - Coordinates(fill, 1).Min();

    /// <summary>Every <c>x</c> (axis 0) or <c>y</c> (axis 1) of a fill's path.</summary>
    private static IEnumerable<double> Coordinates(IrFillPathOp fill, int axis) =>
        fill.Path.Where(static segment => segment.Args.Length >= 2).Select(segment => segment.Args[axis]);
}
