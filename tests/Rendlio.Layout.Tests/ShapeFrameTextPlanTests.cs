using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.ShapeTextMarkup;
using ModelGeometryPath = Rendlio.Model.GeometryPath;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §7 through <see cref="ShapeFramePainter"/>: which rectangle a shape's body is laid out in,
/// which turn the frame chain hands it, and how its plan lands on a page — every expectation stated
/// as arithmetic over Carlito's metrics and the frame box, never read off a golden.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these are not fixture rows.</b> Every text-bearing shape the LAY fixtures declare is a
/// <c>rect</c>, whose §7.1 text rectangle is the frame box itself; no body sits in a turned or a
/// flipped group; and every LAY page is printed at 100 %. So the painter could lay a body out in the
/// frame box whatever the preset states, hand a group member its own turn without the group's, or
/// paint a body unscaled, and no golden would move. Each row below is the smallest frame that tells
/// the right wiring from the wrong one, beside a control.
/// </para>
/// <para>
/// <b>The arithmetic.</b> Carlito's <c>hhea</c> states an ascender of 1950 over 2048 units, so an
/// 11 pt first baseline sits 10.4736328125 pt below the body rect's top; §7.1's default insets put
/// that top 3.6 pt below the text rectangle's and the pen 7.2 pt in from its left edge.
/// </para>
/// </remarks>
public sealed class ShapeFrameTextPlanTests
{
    /// <summary>Carlito's ascender at 11 pt.</summary>
    private const double Ascent11 = 1950.0 / 2048.0 * 11.0;

    /// <summary>What two coordinates reached by different arithmetic may differ by.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The frame box's width in EMU — 100 pt.</summary>
    private const long WidthEmu = 1270000;

    /// <summary>The frame box's height in EMU — 50 pt.</summary>
    private const long HeightEmu = 635000;

    /// <summary>A 100 × 50 pt frame box at the sheet origin.</summary>
    private static readonly IrRect FrameRect = new(0.0, 0.0, 100.0, 50.0);

    private static readonly ReportLocation Where = new("Sheet1", "A1", "Frame");

    /// <summary>
    /// §7.1: the body rect is the preset's <c>a:rect</c> — evaluated in the shape's own box with the
    /// adjust values its outline uses — inset by the four defaults, and then placed with the frame.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The frame sits at (30, 40), so a text rectangle computed in sheet points rather than in the
    /// box would show. <c>roundRect</c>'s <c>a:rect</c> is <c>il il ir ib</c> with
    /// <c>il = x1 × 29289 / 100000</c> and <c>x1 = ss × a / 100000</c>: at <c>adj = 50000</c> over a
    /// 100 × 50 box, <c>ss = 50</c>, <c>x1 = 25</c> and <c>il = 7.32225</c> — and at the preset's own
    /// 16667, <c>il = 2.440797…</c>, so the row also proves the frame's adjust value reached it.
    /// </para>
    /// <para>
    /// <c>ellipse</c>'s is <c>il it ir ib</c> with <c>il = hc − wd2 × cos 45°</c> and
    /// <c>it = vc − hd2 × sin 45°</c>: 14.644660940672622 and 7.322330470336311.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_presets_text_rectangle_is_where_its_body_is_laid_out()
    {
        var at = new IrRect(30.0, 40.0, 100.0, 50.0);
        double halfRoot = Math.Sqrt(0.5);

        (ShapeGeometry Geometry, double Left, double Top)[] rows =
        [
            (new ShapeGeometry.Preset("rect", []), 0.0, 0.0),
            (new ShapeGeometry.Preset("roundRect", [new GeometryGuide("adj", "val 50000")]), 7.32225, 7.32225),
            (new ShapeGeometry.Preset("roundRect", []), 50.0 * 16667.0 / 100000.0 * 29289.0 / 100000.0, 50.0 * 16667.0 / 100000.0 * 29289.0 / 100000.0),
            (new ShapeGeometry.Preset("ellipse", []), 50.0 - (50.0 * halfRoot), 25.0 - (25.0 * halfRoot)),
        ];

        foreach ((ShapeGeometry geometry, double left, double top) in rows)
        {
            IrTextOp text = PaintedText(TextBox(Body(Paragraph(null, Run("Text"))), geometry), at)
                .OfType<IrTextOp>().ShouldHaveSingleItem();

            text.XPt.ShouldBe(30.0 + left + 7.2, 1e-6, geometry.ToString());
            text.YBaselinePt.ShouldBe(40.0 + top + 3.6 + Ascent11, 1e-6, geometry.ToString());
        }
    }

    /// <summary>
    /// §7.1's other arm: "custGeom is read the same way, from its own a:rect" — guide names evaluated
    /// in the shape's box, here a quarter of each side in from the top-left corner.
    /// </summary>
    [Fact]
    public void A_custom_geometrys_own_text_rectangle_is_where_its_body_is_laid_out()
    {
        var at = new IrRect(30.0, 40.0, 100.0, 50.0);
        var quartered = new ShapeGeometry.Custom(
            Adjustments: [],
            Guides:
            [
                new GeometryGuide("qx", "*/ w 1 4"),
                new GeometryGuide("qy", "*/ h 1 4"),
            ],
            TextRectangle: new GeometryRectangle("qx", "qy", "r", "b"),
            Paths: [BoxPath()]);

        IrTextOp text = PaintedText(TextBox(Body(Paragraph(null, Run("Text"))), quartered), at)
            .OfType<IrTextOp>().ShouldHaveSingleItem();

        text.XPt.ShouldBe(30.0 + 25.0 + 7.2, 1e-6);
        text.YBaselinePt.ShouldBe(40.0 + 12.5 + 3.6 + Ascent11, 1e-6);

        // The same path with no a:rect has the empty one at the corner of its box (§7.1, measured), and the insets of
        // a rectangle without a side leave the middle between them.
        IrTextOp cornered = PaintedText(TextBox(Body(Paragraph(null, Run("Text"))), quartered with { TextRectangle = null }), at)
            .OfType<IrTextOp>().ShouldHaveSingleItem();

        cornered.XPt.ShouldBe(30.0, 1e-6);
        cornered.YBaselinePt.ShouldBe(40.0 + Ascent11, 1e-6);
    }

    /// <summary>
    /// §7.5 and §9.1: a group's own rotation turns its members' text, so a body in a group turned a
    /// quarter is outlines — the same outlines, point for point, as a top-level text box turned a
    /// quarter about the same centre — and the same body in a level group is level <c>text</c>.
    /// </summary>
    [Fact]
    public void A_body_in_a_turned_group_takes_the_groups_turn()
    {
        TextBody body = Body(Paragraph(null, Run("Turned")));

        ShapeFramePlan turnedGroup = Plan(Group(Unturned() with { Rotation = 5400000 }, Member("Member", body)))
            .ShouldNotBeNull();
        turnedGroup.OutlinedRuns.ShouldBe(1);
        IReadOnlyList<IrOp> grouped = Painted(turnedGroup);
        grouped.ShouldNotContain(static op => op is IrTextOp);

        IReadOnlyList<IrOp> alone = Painted(Plan(TextBox(body, Rect, Unturned() with { Rotation = 5400000 })).ShouldNotBeNull());
        SamePaths(grouped, alone);

        // The control: a level group draws the member's body as text.
        ShapeFramePlan levelGroup = Plan(Group(Unturned(), Member("Member", body))).ShouldNotBeNull();
        levelGroup.OutlinedRuns.ShouldBe(0);
        Painted(levelGroup).OfType<IrTextOp>().ShouldHaveSingleItem().Unicode.ShouldBe("Turned");
    }

    /// <summary>
    /// §7.5's chain under a flipped group — OPEN-43's reading, through the painter: the group's
    /// mirror reverses the member's own quarter turn, so a member at <c>rot="5400000"</c> inside a
    /// <c>flipH</c> group reads as a top-level box at <c>rot="16200000"</c>, and not as one at a
    /// quarter, which composing the two the other way round would give.
    /// </summary>
    /// <remarks>
    /// The member's box is its <c>a:off</c>/<c>a:ext</c>, the unturned one; an anchor states the box
    /// of a quarter-turned frame on its side (FS-03 §14.1), so the two top-level boxes are given that.
    /// </remarks>
    [Fact]
    public void A_flipped_group_reverses_its_members_own_turn()
    {
        TextBody body = Body(Paragraph(null, Run("Mirror")));

        // The member stands on its side, and a page is given the letters that it shows.
        var onItsSide = new IrRect(25.0, -25.0, 50.0, 100.0);
        IReadOnlyList<IrOp> grouped = Plan(Group(
                Unturned() with { FlipHorizontal = true },
                Member("Member", body, Unturned() with { Rotation = 5400000 })))
            .ShouldNotBeNull()
            .Paint(new FrameTransform(0.0, 0.0, 1.0), onItsSide);

        IReadOnlyList<IrOp> threeQuarters = PaintedText(TextBox(body, Rect, Unturned() with { Rotation = 16200000 }), onItsSide);
        IReadOnlyList<IrOp> quarter = PaintedText(TextBox(body, Rect, Unturned() with { Rotation = 5400000 }), onItsSide);

        SamePaths(grouped, threeQuarters);
        Coordinates(grouped).SequenceEqual(Coordinates(quarter)).ShouldBeFalse("the quarter turn is the composition read inside out");
    }

    /// <summary>
    /// §7.6's emission onto a page that FS-03 §5.3 scales: a level body's <c>text</c> op is placed by
    /// the page's origin and scale exactly as a cell's is — pen, baseline, size and every glyph
    /// advance — and §7.4's clip is the text rectangle on the same page, bound on the axis it names.
    /// </summary>
    /// <remarks>
    /// At 50 % from (50.4, 54): the pen at 50.4 + 0.5 × 7.2 = 54, the baseline at
    /// 54 + 0.5 × (3.6 + 10.4736328125), 5.5 pt, and the clip's top and height 54 and
    /// 0.5 × 50, its sides the region's.
    /// </remarks>
    [Fact]
    public void A_level_body_on_a_scaled_page_is_placed_and_scaled_as_cell_text_is()
    {
        ShapeFramePlan plan = Plan(TextBox(
            Body(BodyProperties.Default with { VerticalOverflow = TextOverflow.Clip }, Paragraph(null, Run("Scaled"))))).ShouldNotBeNull();

        var region = new IrRect(50.4, 54.0, 255.6, 342.0);
        IReadOnlyList<IrOp> page = plan.Paint(new FrameTransform(50.4, 54.0, 0.5), region);
        IrTextOp unscaled = Painted(plan).OfType<IrTextOp>().ShouldHaveSingleItem();

        page.Count.ShouldBe(4);
        page[0].ShouldBeOfType<IrSaveOp>();
        IrRect clip = page[1].ShouldBeOfType<IrClipRectOp>().Rect;
        IrTextOp text = page[2].ShouldBeOfType<IrTextOp>();
        page[3].ShouldBeOfType<IrRestoreOp>();

        clip.X.ShouldBe(region.X);
        clip.W.ShouldBe(region.W);
        clip.Y.ShouldBe(54.0, Tolerance);
        clip.H.ShouldBe(25.0, Tolerance);

        text.XPt.ShouldBe(54.0, Tolerance);
        text.YBaselinePt.ShouldBe(54.0 + (0.5 * (3.6 + Ascent11)), Tolerance);
        text.SizePt.ShouldBe(5.5, Tolerance);
        text.Glyphs.Select(static glyph => glyph.AdvPt)
            .ShouldBe(unscaled.Glyphs.Select(static glyph => 0.5 * glyph.AdvPt));
    }

    /// <summary>
    /// The same page for a turned body: every outline coordinate goes through the page's origin and
    /// scale, so the path at 50 % is the path at 100 % halved and moved — not left at full size beside
    /// a half-size page.
    /// </summary>
    [Fact]
    public void A_turned_bodys_outlines_on_a_scaled_page_are_scaled_with_it()
    {
        ShapeFramePlan plan = Plan(TextBox(Body(Paragraph(null, Run("Scaled"))), Rect, Unturned() with { Rotation = 1800000 }))
            .ShouldNotBeNull();

        IrFillPathOp full = Painted(plan).OfType<IrFillPathOp>().ShouldHaveSingleItem();
        IrFillPathOp half = plan.Paint(new FrameTransform(50.4, 54.0, 0.5), new IrRect(50.4, 54.0, 255.6, 342.0))
            .OfType<IrFillPathOp>().ShouldHaveSingleItem();

        half.Path.Count.ShouldBe(full.Path.Count);
        for (int segment = 0; segment < full.Path.Count; segment++)
        {
            half.Path[segment].Cmd.ShouldBe(full.Path[segment].Cmd);
            for (int arg = 0; arg + 1 < full.Path[segment].Args.Length; arg += 2)
            {
                half.Path[segment].Args[arg].ShouldBe(50.4 + (0.5 * full.Path[segment].Args[arg]), Tolerance);
                half.Path[segment].Args[arg + 1].ShouldBe(54.0 + (0.5 * full.Path[segment].Args[arg + 1]), Tolerance);
            }
        }
    }

    /// <summary>
    /// The body is painted after the shape's own fill and line — on top of the shape, which is where
    /// the rig saw a run print "black over a navy fill" (§7.3).
    /// </summary>
    [Fact]
    public void A_body_is_painted_after_its_shapes_fill_and_line()
    {
        var black = new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0x000000FFu)));
        DrawingFrame frame = TextBox(Body(Paragraph(null, Run("Ink"))), Rect) with
        {
            Content = new ShapeContent(
                Rect,
                Transform: null,
                new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0x1F3864FFu))),
                new ModelShapeLine(12700, null, null, null, null, null, null, null, null, black),
                ShapeEffects.None,
                StyleReferences: null,
                Body(Paragraph(null, Run("Ink")))),
        };

        IReadOnlyList<IrOp> painted = Painted(Plan(frame).ShouldNotBeNull());

        painted.Select(static op => op.GetType()).ShouldBe([typeof(IrFillPathOp), typeof(IrStrokePathOp), typeof(IrTextOp)]);
    }

    /// <summary>
    /// §7.4's rotated arm, end to end: a turned shape whose body asks for
    /// <c>@vertOverflow="clip"</c> by 30° is graded <c>approximated</c> with the turned-clip sentence and its
    /// W4209, and paints no <c>clipRect</c> — a <c>clipRect</c> is axis-aligned — while the same body
    /// level is clipped exactly and graded <c>rendered</c>.
    /// </summary>
    [Fact]
    public void A_turned_shapes_clip_is_approximated_and_not_painted()
    {
        TextBody clipped = Body(BodyProperties.Default with { VerticalOverflow = TextOverflow.Clip }, Paragraph(null, Run("Clipped")));

        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> turned = Painted(Plan(TextBox(clipped, Rect, Unturned() with { Rotation = 1800000 }), report).ShouldNotBeNull());

        turned.ShouldNotContain(static op => op is IrClipRectOp || op is IrTextOp);
        turned.OfType<IrFillPathOp>().ShouldNotBeEmpty();

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Textbox, FeatureStatus.Approximated).ShouldNotBeNull()
            .Detail.ShouldBe(ShapeTextRules.Sentence(ShapeTextRule.TurnedClip));
        sealed_.Warnings.Where(static warning => warning.Code == ShapeWarnings.TextApproximated)
            .ShouldHaveSingleItem().Message
            .ShouldBe($"Text in '{Where.ObjectId}' approximated: {ShapeTextRules.Reading(ShapeTextRule.TurnedClip)}");

        // The control: level, the clip is painted and nothing is approximated.
        var level = new ReportBuilder(LayoutStageMessages.Messages);
        Painted(Plan(TextBox(clipped), level).ShouldNotBeNull()).OfType<IrClipRectOp>().ShouldHaveSingleItem();
        CompatibilityReport levelReport = LayoutReport.Seal(level);
        levelReport.Feature(Features.F_LAY_Textbox, FeatureStatus.Rendered).ShouldNotBeNull();
        levelReport.Warnings.ShouldNotContain(static warning => warning.Code == ShapeWarnings.TextApproximated);
    }

    /// <summary>
    /// §7.5's <c>@upright</c> in a shape turned a half: the text is level and its insets stay where they
    /// stand on the page, as measured, so §7.4's clip is exact and neither moves — here with the insets made
    /// unequal, so a clip turned with the shape would miss the text.
    /// </summary>
    /// <remarks>
    /// <c>tIns</c> 0 and <c>bIns</c> 20 pt put the body rect at (7.2, 0, 85.6, 30) in the box, so the line's baseline
    /// is one ascent below 0, and the clip binds the whole box.
    /// </remarks>
    [Fact]
    public void An_upright_body_in_a_half_turned_shape_keeps_its_insets_and_its_clip()
    {
        TextBody body = Body(
            BodyProperties.Default with
            {
                Upright = true,
                TopInset = 0,
                BottomInset = 254000,
                VerticalOverflow = TextOverflow.Clip,
            },
            Paragraph(null, Run("Up")));

        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> painted = Painted(Plan(TextBox(body, Rect, Unturned() with { Rotation = 10800000 }), report).ShouldNotBeNull());

        painted.Count.ShouldBe(4);
        IrRect clip = painted[1].ShouldBeOfType<IrClipRectOp>().Rect;
        IrTextOp text = painted[2].ShouldBeOfType<IrTextOp>();

        clip.Y.ShouldBe(0.0, Tolerance);
        clip.H.ShouldBe(50.0, Tolerance);
        text.XPt.ShouldBe(7.2, Tolerance);
        text.YBaselinePt.ShouldBe(Ascent11, Tolerance);

        LayoutReport.Seal(report).Feature(Features.F_LAY_Textbox, FeatureStatus.Rendered).ShouldNotBeNull();
    }

    /// <summary>
    /// §7.1: a pie's text stands in the rectangle of its four guides, which the standard's file states with the top and
    /// the right exchanged; Excel does not (measured). The table keeps the file's own words.
    /// </summary>
    [Fact]
    public void A_pies_text_stands_in_the_pie()
    {
        TextBody body = Body(
            BodyProperties.Default with { LeftInset = 0, TopInset = 0, RightInset = 0, BottomInset = 0 },
            Paragraph(null, Run("Slice")));

        IrTextOp text = PaintedText(TextBox(body, new ShapeGeometry.Preset("pie", [])), FrameRect)
            .OfType<IrTextOp>().ShouldHaveSingleItem();

        double half = Math.Sqrt(0.5);
        text.XPt.ShouldBe(50.0 - (half * 50.0), 1e-6);
        text.YBaselinePt.ShouldBe(25.0 - (half * 25.0) + Ascent11, 1e-6);

        PresetGeometryTable.Asset.TryGet("pie", out PresetGeometryDefinition? stated).ShouldBeTrue();
        stated.TextRect.ShouldBe(new GeometryTextRect("il", "ir", "it", "ib"));
    }

    /// <summary>
    /// §7.1 and §10.1: a text rectangle without a width still has a text, and a frame without one has none (measured).
    /// </summary>
    [Fact]
    public void A_text_rectangle_without_a_width_prints_its_text_and_a_frame_without_one_does_not()
    {
        var narrow = new ShapeGeometry.Custom([], [], new GeometryRectangle("hc", "t", "hc", "b"), [BoxPath()]);
        TextBody body = Body(Paragraph(null, Run("Text")));

        PaintedText(TextBox(body, narrow), FrameRect).OfType<IrTextOp>().ShouldHaveSingleItem().XPt.ShouldBe(50.0, 1e-6);

        Plan(TextBox(body, narrow), new IrRect(0.0, 0.0, 0.0, 50.0), new ReportBuilder(LayoutStageMessages.Messages))
            ?.Paint(new FrameTransform(0.0, 0.0, 1.0), FrameRect).OfType<IrTextOp>().ShouldBeEmpty();
    }

    /// <summary>
    /// §7.2: Excel ends a line of Korean in a text box between two syllables or at the blank, by the language the text
    /// states. The report says so where a line ends inside a word, and not where it ends at the blank or at a line feed
    /// between two syllables.
    /// </summary>
    [Theory]
    [InlineData("한국어문장은단어사이에공백이있습니다한국어문장은단어사이에공백이있습니다", true)]
    [InlineData("가 나 다 라 마 바 사 아 자 차 카 타 파 하 가 나 다 라 마 바 사 아 자 차 카 타 파 하", false)]
    [InlineData("漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字", false)]
    [InlineData("한국", false)]
    [InlineData("한국\n한국", false)]
    public void A_line_of_a_shape_that_ends_inside_a_Korean_word_is_approximated(string text, bool reported)
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        Plan(TextBox(Body(Paragraph(null, Run(text)))), report);
        CompatibilityReport sealedReport = LayoutReport.Seal(report);

        string message = $"Text in '{Where.ObjectId}' approximated: {ShapeTextRules.Reading(ShapeTextRule.Korean)}";
        sealedReport.Warnings.Count(warning => warning.Message == message).ShouldBe(reported ? 1 : 0);
        (sealedReport.Feature(Features.F_LAY_Textbox, FeatureStatus.Approximated)?.Detail == ShapeTextRules.Sentence(ShapeTextRule.Korean))
            .ShouldBe(reported);
    }

    /// <summary>
    /// §7.4: a text too high for its box, in a font whose height nobody here knows, is drawn whole, and the report says
    /// that the clip cuts it where Excel may not. One that has its room is not named.
    /// </summary>
    [Fact]
    public void A_text_that_cannot_be_counted_is_approximated()
    {
        CompatibilityReport Reported(int lines)
        {
            var report = new ReportBuilder(LayoutStageMessages.Messages);
            Plan(
                TextBox(Body(
                    BodyProperties.Default with { VerticalOverflow = TextOverflow.Clip },
                    [.. Enumerable.Range(1, lines).Select(_ => Paragraph(null, Run("line", Properties(typeface: "No Such Family"))))])),
                report);
            return LayoutReport.Seal(report);
        }

        CompatibilityReport cut = Reported(5);
        cut.Feature(Features.F_LAY_Textbox, FeatureStatus.Approximated).ShouldNotBeNull()
            .Detail.ShouldBe(ShapeTextRules.Sentence(ShapeTextRule.Uncounted));
        cut.Warnings.Where(static warning => warning.Code == ShapeWarnings.TextApproximated).ShouldHaveSingleItem()
            .Message.ShouldBe($"Text in '{Where.ObjectId}' approximated: {ShapeTextRules.Reading(ShapeTextRule.Uncounted)}");

        CompatibilityReport whole = Reported(2);
        whole.Feature(Features.F_LAY_Textbox, FeatureStatus.Rendered).ShouldNotBeNull();
        whole.Warnings.ShouldNotContain(static warning => warning.Code == ShapeWarnings.TextApproximated);
    }

    /// <summary>
    /// §10.1: the ink says which pages hold a frame, and a clip takes from it what it cuts and no more. A text
    /// that is cut at its sides alone still runs out of the shape below, and one that is cut above and below ends
    /// at the shape, also where a line's room begins above it.
    /// </summary>
    [Fact]
    public void The_ink_of_a_clipped_text_ends_where_the_clip_cuts()
    {
        IrRect Ink(TextOverflow down, TextOverflow across) => Plan(TextBox(Body(
                BodyProperties.Default with { TopInset = 0, Wrap = TextWrap.None, VerticalOverflow = down, HorizontalOverflow = across },
                [.. Enumerable.Repeat(Paragraph(null, Run("a line that is wider than its shape")), 5)])))
            .ShouldNotBeNull().Ink.ShouldNotBeNull();

        IrRect sides = Ink(TextOverflow.Overflow, TextOverflow.Clip);
        (sides.X + sides.W).ShouldBe(100.0, Tolerance);
        (sides.Y + sides.H).ShouldBeGreaterThan(60.0);

        IrRect ends = Ink(TextOverflow.Clip, TextOverflow.Overflow);
        ends.Y.ShouldBe(0.0, Tolerance);
        (ends.Y + ends.H).ShouldBeLessThanOrEqualTo(50.0);
        (ends.X + ends.W).ShouldBeGreaterThan(120.0);
    }

    /// <summary>A <c>rect</c>.</summary>
    private static ShapeGeometry Rect { get; } = new ShapeGeometry.Preset("rect", []);

    /// <summary>Plans one frame at the sheet origin over a fresh text stage.</summary>
    private static ShapeFramePlan? Plan(DrawingFrame frame, ReportBuilder? report = null) =>
        Plan(frame, FrameRect, report ?? new ReportBuilder(LayoutStageMessages.Messages));

    /// <summary>Plans one frame at a rect over a fresh text stage.</summary>
    private static ShapeFramePlan? Plan(DrawingFrame frame, IrRect rect, ReportBuilder report)
    {
        using var text = ShapeTextStage.Create(report);
        return ShapeFramePainter.Plan(frame, rect, Where, report, text.Layout, TestPictures.None);
    }

    /// <summary>The plan's ops on a page at the sheet's origin and scale, inside the frame box.</summary>
    private static IReadOnlyList<IrOp> Painted(ShapeFramePlan plan) =>
        plan.Paint(new FrameTransform(0.0, 0.0, 1.0), FrameRect);

    /// <summary>A frame planned at a rect and painted at the sheet's origin and scale.</summary>
    private static IReadOnlyList<IrOp> PaintedText(DrawingFrame frame, IrRect at)
    {
        ShapeFramePlan plan = Plan(frame, at, new ReportBuilder(LayoutStageMessages.Messages)).ShouldNotBeNull();
        return plan.Paint(new FrameTransform(0.0, 0.0, 1.0), at);
    }

    /// <summary>Every <c>fillPath</c> coordinate of a page's ops, in order.</summary>
    private static List<double> Coordinates(IReadOnlyList<IrOp> ops) =>
        [.. ops.OfType<IrFillPathOp>().SelectMany(static path => path.Path).SelectMany(static segment => segment.Args)];

    /// <summary>Two pages' <c>fillPath</c>s are the same commands at the same coordinates.</summary>
    private static void SamePaths(IReadOnlyList<IrOp> actual, IReadOnlyList<IrOp> expected)
    {
        IrFillPathOp[] left = [.. actual.OfType<IrFillPathOp>()];
        IrFillPathOp[] right = [.. expected.OfType<IrFillPathOp>()];

        left.Length.ShouldBe(right.Length);
        left.Length.ShouldBeGreaterThan(0);
        for (int path = 0; path < left.Length; path++)
        {
            left[path].Rgba.ShouldBe(right[path].Rgba);
            left[path].Path.Select(static segment => segment.Cmd).ShouldBe(right[path].Path.Select(static segment => segment.Cmd));
        }

        List<double> actualCoordinates = Coordinates(actual);
        List<double> expectedCoordinates = Coordinates(expected);
        actualCoordinates.Count.ShouldBe(expectedCoordinates.Count);
        for (int at = 0; at < actualCoordinates.Count; at++)
        {
            actualCoordinates[at].ShouldBe(expectedCoordinates[at], 1e-6);
        }
    }

    /// <summary>An <c>a:xfrm</c> stating the frame's own box and nothing else.</summary>
    private static ModelShapeTransform Unturned() => new(
        new EmuVector(0, 0),
        new EmuVector(WidthEmu, HeightEmu),
        ChildOffset: null,
        ChildExtent: null,
        Rotation: null,
        FlipHorizontal: null,
        FlipVertical: null);

    /// <summary>The box's own outline in the shape coordinate space (no <c>@w</c>/<c>@h</c>, FS-19 §2.3 rule 3).</summary>
    private static ModelGeometryPath BoxPath() => new(
        Width: null,
        Height: null,
        PathFillMode.Normal,
        Stroke: true,
        ExtrusionOk: false,
        [
            new PathCommand(PathCommandKind.MoveTo, "moveTo", ["l", "t"]),
            new PathCommand(PathCommandKind.LineTo, "lnTo", ["r", "t"]),
            new PathCommand(PathCommandKind.LineTo, "lnTo", ["r", "b"]),
            new PathCommand(PathCommandKind.LineTo, "lnTo", ["l", "b"]),
            new PathCommand(PathCommandKind.Close, "close", []),
        ]);

    /// <summary>One <c>xdr:sp</c> text box with no fill and no line.</summary>
    private static DrawingFrame TextBox(TextBody body, ShapeGeometry? geometry = null, ModelShapeTransform? xfrm = null) => new(
        DrawingFrameKind.TextBox,
        GraphicFrameContent.None,
        Anchor,
        Where.ObjectId,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new ShapeContent(
            geometry ?? Rect,
            xfrm,
            Fill: null,
            Line: null,
            ShapeEffects.None,
            StyleReferences: null,
            body),
        PrintsWithSheet: true);

    /// <summary>
    /// One <c>xdr:grpSp</c> frame with the <c>a:xfrm</c> given and a child space that is its own box,
    /// so every member's box is the one it states.
    /// </summary>
    private static DrawingFrame Group(ModelShapeTransform xfrm, params GroupMember[] members) => new(
        DrawingFrameKind.GroupShape,
        GraphicFrameContent.None,
        Anchor,
        Where.ObjectId,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new GroupContent(
            xfrm with { ChildOffset = new EmuVector(0, 0), ChildExtent = new EmuVector(WidthEmu, HeightEmu) },
            Fill: null,
            ShapeEffects.None,
            members),
        PrintsWithSheet: true);

    /// <summary>One member: a <c>rect</c> filling the group's child space, with the body given.</summary>
    private static GroupMember Member(string name, TextBody text, ModelShapeTransform? xfrm = null) => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        name,
        Hidden: false,
        new ShapeContent(
            Rect,
            xfrm ?? Unturned(),
            Fill: null,
            Line: null,
            ShapeEffects.None,
            StyleReferences: null,
            text),
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None);

    /// <summary>A one-cell anchor; the painter takes its rectangle as an argument.</summary>
    private static DrawingAnchor Anchor { get; } = new(
        DrawingAnchorKind.OneCell,
        From: null,
        To: null,
        new EmuVector(0, 0),
        new EmuVector(WidthEmu, HeightEmu));
}
