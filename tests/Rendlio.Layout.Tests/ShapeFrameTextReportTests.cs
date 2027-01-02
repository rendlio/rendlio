using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.ShapeTextMarkup;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §11's two sentences about a shape with text, at the cadences FS-19's Warning-codes section
/// gives them: one <c>F-LAY-textbox</c> per frame whatever shape holds the body, one W4209 per shape
/// and rule, and nothing at all for a body that draws nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why not a fixture.</b> <c>LAY/group-shapes</c> holds one group with a text member and
/// <c>LAY/textbox-rich</c> eighteen text boxes with one rule each, so every cadence below is reached
/// once there and never twice — and a cadence is a claim about the second firing. Each row here is
/// the smallest frame that fires a rule twice, beside the control that fires it once.
/// </para>
/// <para>
/// The frame box is 100 × 50 pt at the sheet origin, and every frame is an <c>xdr:sp</c> or a group
/// of them stating no fill and no line, so the only ink a plan holds is its text.
/// </para>
/// </remarks>
public sealed class ShapeFrameTextReportTests
{
    /// <summary>The frame's <c>xdr:cNvPr/@name</c>.</summary>
    private const string FrameName = "Frame";

    /// <summary>The frame box in EMU, so a group's stated child space is the identity on it.</summary>
    private const long WidthEmu = 1270000;

    /// <summary>The frame box's height in EMU.</summary>
    private const long HeightEmu = 635000;

    private static readonly IrRect FrameRect = new(0.0, 0.0, 100.0, 50.0);

    private static readonly ReportLocation Where = new("Sheet1", "A1", FrameName);

    private static readonly TextBody Justified = Body(
        Paragraph(ParagraphProperties.Inherited with { Alignment = TextAlignment.Justify }, Run("Justified")));

    /// <summary>
    /// §9.3 and §11: a group whose two members both carry a body is one <c>F-LAY-textbox</c>, at the
    /// frame — and W4209 names each member, because its sentence is about whose text it is.
    /// </summary>
    [Fact]
    public void A_group_holding_two_bodies_is_one_textbox_row_and_one_W4209_per_member()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(Group(Member("Member One", Justified), Member("Member Two", Justified)), report);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);

        FeatureEntry textbox = sealed_.Feature(Features.F_LAY_Textbox, FeatureStatus.Approximated).ShouldNotBeNull();
        textbox.Count.ShouldBe(1);
        textbox.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(FrameName);
        textbox.Detail.ShouldBe(ShapeTextRules.Sentence(ShapeTextRule.Justified));

        sealed_.Warnings
            .Where(static warning => warning.Code == ShapeWarnings.TextApproximated)
            .Select(static warning => warning.Location!.ObjectId)
            .ShouldBe(["Member One", "Member Two"]);

        // The body's deviation is §7's sentence and never §2's: the group itself is drawn exactly.
        sealed_.Feature(Features.F_LAY_GroupShape, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        sealed_.Feature(Features.F_LAY_GroupShape, FeatureStatus.Approximated).ShouldBeNull();

        Painted(plan).OfType<IrTextOp>().Count().ShouldBe(2, "both bodies are drawn");
    }

    /// <summary>
    /// The control for the row above: one shape whose three paragraphs fire one rule is one sentence
    /// about one shape, so one W4209.
    /// </summary>
    [Fact]
    public void One_body_firing_one_rule_in_three_paragraphs_is_one_W4209()
    {
        ParagraphProperties justify = ParagraphProperties.Inherited with { Alignment = TextAlignment.Justify };
        var report = new ReportBuilder(LayoutStageMessages.Messages);

        Plan(
            TextBox(Body(Paragraph(justify, Run("one")), Paragraph(justify, Run("two")), Paragraph(justify, Run("three")))),
            report);

        LayoutReport.Seal(report).Warnings
            .Count(static warning => warning.Code == ShapeWarnings.TextApproximated)
            .ShouldBe(1);
    }

    /// <summary>
    /// Two rules in one body are two sentences about it — and the frame's detail is the first rule's,
    /// in <see cref="ShapeTextRule"/>'s order rather than the order the body met them.
    /// </summary>
    [Fact]
    public void Two_rules_in_one_body_are_two_W4209s_and_the_frame_takes_the_first_rules_sentence()
    {
        TextBody body = Body(
            BodyProperties.Default with { VerticalOverflow = TextOverflow.Ellipsis },
            Paragraph(ParagraphProperties.Inherited with { Alignment = TextAlignment.Distributed }, Run("both")));

        var report = new ReportBuilder(LayoutStageMessages.Messages);
        Plan(TextBox(body), report);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Textbox, FeatureStatus.Approximated).ShouldNotBeNull()
            .Detail.ShouldBe(ShapeTextRules.Sentence(ShapeTextRule.Justified));

        sealed_.Warnings
            .Where(static warning => warning.Code == ShapeWarnings.TextApproximated)
            .Select(static warning => warning.Message)
            .ShouldBe(
                [
                    $"Text in '{FrameName}' approximated: {ShapeTextRules.Reading(ShapeTextRule.Justified)}",
                    $"Text in '{FrameName}' approximated: {ShapeTextRules.Reading(ShapeTextRule.Ellipsis)}",
                ],
                Case.Sensitive);
    }

    /// <summary>
    /// §10.2 and §11: a hidden text box draws neither its outline nor its body, and both sentences
    /// say so — the body's under its own id, at the frame's own grade.
    /// </summary>
    [Fact]
    public void A_hidden_text_box_records_its_body_skipped_beside_its_outline()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePainter.Skip(TextBox(Justified) with { Hidden = true }, Where, report, ShapeFrameSkip.Hidden);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        FeatureEntry shape = sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Skipped).ShouldNotBeNull();
        FeatureEntry textbox = sealed_.Feature(Features.F_LAY_Textbox, FeatureStatus.Skipped).ShouldNotBeNull();

        textbox.Detail.ShouldBe(shape.Detail);
        textbox.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(FrameName);

        // Nothing about the body was evaluated, so no rule of §7 is reported for it.
        sealed_.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// §9.3: a hidden member is never entered, so a group whose only body is in one has no
    /// <c>F-LAY-textbox</c> at all — the member's own <c>skipped</c> row is the sentence about it.
    /// </summary>
    [Fact]
    public void A_hidden_member_holding_the_only_body_leaves_no_textbox_row()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        Plan(Group(Member("Hidden Text", Justified, hidden: true), Member("Plain", text: null)), report);

        // The member's row is the frame's id at the member's name — §3's closing rule.
        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Textbox);
        sealed_.Feature(Features.F_LAY_GroupShape, FeatureStatus.Skipped).ShouldNotBeNull()
            .Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Hidden Text");

        // The control: the same group with the member shown has its row.
        var shown = new ReportBuilder(LayoutStageMessages.Messages);
        Plan(Group(Member("Hidden Text", Justified), Member("Plain", text: null)), shown);
        LayoutReport.Seal(shown).Feature(Features.F_LAY_Textbox, FeatureStatus.Approximated).ShouldNotBeNull();
    }

    /// <summary>
    /// §10.2's first row: a frame that does not print paints nothing, faithfully, and its body earns
    /// the same <c>rendered</c> sentence under §7's id.
    /// </summary>
    [Fact]
    public void A_frame_that_does_not_print_records_its_body_rendered_and_paints_nothing()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(TextBox(Justified) with { PrintsWithSheet = false }, report);

        plan.ShouldBeNull();

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        FeatureEntry textbox = sealed_.Feature(Features.F_LAY_Textbox, FeatureStatus.Rendered).ShouldNotBeNull();
        textbox.Detail.ShouldBe(sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Rendered).ShouldNotBeNull().Detail);

        // The justified paragraph is never laid out, so its rule is not reached.
        sealed_.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// §7: "an empty body draws nothing and records nothing beyond the frame's own occurrence" — a
    /// paragraph of nothing but <c>a:br</c> included, and a body whose own properties would fire a
    /// rule if it had text to apply them to.
    /// </summary>
    [Fact]
    public void An_empty_body_records_nothing_beyond_the_frames_own_occurrence()
    {
        foreach (TextBody empty in new[]
        {
            Body(),
            Body(Paragraph(null)),
            Body(Paragraph(ParagraphProperties.Inherited with { Alignment = TextAlignment.Justify }, new TextRun.Break(null))),
            Body(BodyProperties.Default with { Warp = new ShapeGeometry.Preset("textWave1", []), Columns = 2 }, Paragraph(null, new TextRun.Break(null))),
        })
        {
            var report = new ReportBuilder(LayoutStageMessages.Messages);
            ShapeFramePlan? plan = Plan(TextBox(empty), report);

            plan.ShouldBeNull("no fill, no line and no text: nothing to paint");

            CompatibilityReport sealed_ = LayoutReport.Seal(report);
            sealed_.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Textbox);
            sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Rendered).ShouldNotBeNull();
            sealed_.Warnings.ShouldBeEmpty();
        }
    }

    /// <summary>
    /// §2.1's second arm leaves "the frame's text body still drawing": a name that is no
    /// preset loses its outline, and its body is laid out in the frame box all the same.
    /// </summary>
    [Fact]
    public void A_preset_outside_the_table_loses_its_outline_and_still_draws_its_body()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(TextBox(Body(Paragraph(null, Run("Text"))), preset: "noSuchShape"), report);

        IrTextOp text = Painted(plan).OfType<IrTextOp>().ShouldHaveSingleItem();
        text.Unicode.ShouldBe("Text");
        text.XPt.ShouldBe(7.2, 1e-9);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Unsupported).ShouldNotBeNull();
        sealed_.Feature(Features.F_LAY_Textbox, FeatureStatus.Rendered).ShouldNotBeNull();
    }

    /// <summary>
    /// §7.5's measured flips: a <c>flipH</c> shape draws its text at the identity — unmirrored and
    /// unmoved, so as level <c>text</c> exactly where the unflipped shape's is — and a <c>flipV</c>
    /// shape turns it through 180°, which is the outline route.
    /// </summary>
    [Fact]
    public void A_flipH_shape_draws_its_text_where_an_unflipped_one_does_and_a_flipV_one_turns_it()
    {
        TextBody body = Body(Paragraph(null, Run("Flip")));

        IrTextOp plain = Painted(Plan(TextBox(body), new ReportBuilder(LayoutStageMessages.Messages)))
            .OfType<IrTextOp>().ShouldHaveSingleItem();

        IReadOnlyList<IrOp> flippedH = Painted(Plan(
            TextBox(body, xfrm: Unturned() with { FlipHorizontal = true }),
            new ReportBuilder(LayoutStageMessages.Messages)));

        IrTextOp mirrored = flippedH.OfType<IrTextOp>().ShouldHaveSingleItem();
        mirrored.XPt.ShouldBe(plain.XPt, 1e-9);
        mirrored.YBaselinePt.ShouldBe(plain.YBaselinePt, 1e-9);
        mirrored.Glyphs.ShouldBe(plain.Glyphs);

        ShapeFramePlan? flippedV = Plan(
            TextBox(body, xfrm: Unturned() with { FlipVertical = true }),
            new ReportBuilder(LayoutStageMessages.Messages));

        flippedV.ShouldNotBeNull().OutlinedRuns.ShouldBe(1);
        Painted(flippedV).ShouldNotContain(static op => op is IrTextOp);
    }

    /// <summary>
    /// §9.1 and §9.3 from the body's side: a frame whose only body sits in a group or a member the
    /// walk does not draw records one <c>F-LAY-textbox</c> saying so — at the group's own
    /// <c>unsupported</c> where the frame's group states no child space (OPEN-37), and <c>skipped</c> where
    /// the member holding the body states no box, also beside a member that is unsupported for a reason of
    /// its own.
    /// </summary>
    /// <remarks>
    /// The last two rows are the controls: the same body in a group that draws it, one with a child space
    /// without a height among them (§9.1), is graded by its own rule. No other row raises a W4209, because no
    /// rule of §7 was evaluated for a body that was not laid out.
    /// </remarks>
    [Fact]
    public void A_body_the_group_walk_does_not_reach_takes_the_grade_of_what_was_not_drawn()
    {
        ModelShapeTransform flat = OwnChildSpace() with { ChildExtent = new EmuVector(WidthEmu, 0) };
        GroupMember boxless = Member("Boxless", Justified);
        boxless = boxless with { Content = boxless.Content.ShouldBeOfType<ShapeContent>() with { Transform = null } };
        GroupMember unknown = Member("Unknown", text: null);
        unknown = unknown with { Content = unknown.Content.ShouldBeOfType<ShapeContent>() with { Geometry = new ShapeGeometry.Preset("noSuchShape", []) } };

        (DrawingFrame Frame, FeatureStatus Grade, string Detail)[] rows =
        [
            (GroupOver(Unturned(), Member("Text", Justified)), FeatureStatus.Unsupported, ShapeTextRules.UnreachedDetail),
            (Group(boxless), FeatureStatus.Skipped, ShapeTextRules.UnreachedDetail),
            (Group(boxless, unknown), FeatureStatus.Skipped, ShapeTextRules.UnreachedDetail),
            (GroupOver(flat, Member("Text", Justified)), FeatureStatus.Approximated, ShapeTextRules.Sentence(ShapeTextRule.Justified)),
            (Group(Member("Text", Justified)), FeatureStatus.Approximated, ShapeTextRules.Sentence(ShapeTextRule.Justified)),
        ];

        foreach ((DrawingFrame frame, FeatureStatus grade, string detail) in rows)
        {
            var report = new ReportBuilder(LayoutStageMessages.Messages);
            Plan(frame, report);

            CompatibilityReport sealed_ = LayoutReport.Seal(report);
            FeatureEntry textbox = sealed_.Features
                .Where(static entry => entry.Id == Features.F_LAY_Textbox)
                .ShouldHaveSingleItem();

            textbox.Status.ShouldBe(grade);
            textbox.Detail.ShouldBe(detail);
            textbox.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(FrameName);
            sealed_.Warnings.Count(static warning => warning.Code == ShapeWarnings.TextApproximated)
                .ShouldBe(grade == FeatureStatus.Approximated ? 1 : 0);
        }
    }

    /// <summary>
    /// §7.4's clip on the page, one axis at a time: <c>@horzOverflow="clip"</c> binds the left and right of the
    /// shape's text rectangle, here an ellipse's, and leaves the top and bottom as the region already clips
    /// them, and <c>@vertOverflow="clip"</c> the reverse.
    /// </summary>
    [Fact]
    public void A_clip_asked_for_on_one_axis_binds_the_text_rectangle_on_that_axis_alone()
    {
        IrRect across = PaintedClip(BodyProperties.Default with { HorizontalOverflow = TextOverflow.Clip });
        across.X.ShouldBe(14.645, 0.001);
        across.W.ShouldBe(70.711, 0.001);
        across.Y.ShouldBe(FrameRect.Y);
        across.H.ShouldBe(FrameRect.H);

        IrRect down = PaintedClip(BodyProperties.Default with { VerticalOverflow = TextOverflow.Clip });
        down.X.ShouldBe(FrameRect.X);
        down.W.ShouldBe(FrameRect.W);
        down.Y.ShouldBe(7.322, 0.001);
        down.H.ShouldBe(35.355, 0.001);
    }

    /// <summary>Plans one frame over a fresh text stage writing to the builder.</summary>
    private static ShapeFramePlan? Plan(DrawingFrame frame, ReportBuilder report)
    {
        using var text = ShapeTextStage.Create(report);
        return ShapeFramePainter.Plan(frame, FrameRect, Where, report, text.Layout, TestPictures.None);
    }

    /// <summary>The plan's ops on a page at the sheet's origin and scale.</summary>
    private static IReadOnlyList<IrOp> Painted(ShapeFramePlan? plan) =>
        plan is null ? [] : plan.Paint(new FrameTransform(0.0, 0.0, 1.0), FrameRect);

    /// <summary>
    /// The <c>clipRect</c> a one-run text box with these properties paints inside the region, which
    /// is the frame box — checking that it opens the body's ops and is closed after them.
    /// </summary>
    private static IrRect PaintedClip(BodyProperties properties)
    {
        IReadOnlyList<IrOp> painted = Painted(Plan(
            TextBox(Body(properties, Paragraph(null, Run("Clipped"))), "ellipse"),
            new ReportBuilder(LayoutStageMessages.Messages)));

        painted[0].ShouldBeOfType<IrSaveOp>();
        painted[^1].ShouldBeOfType<IrRestoreOp>();
        painted.OfType<IrTextOp>().ShouldNotBeEmpty();
        return painted[1].ShouldBeOfType<IrClipRectOp>().Rect;
    }

    /// <summary>An <c>a:xfrm</c> stating the frame's own box and nothing else.</summary>
    private static ModelShapeTransform Unturned() => new(
        new EmuVector(0, 0),
        new EmuVector(WidthEmu, HeightEmu),
        null,
        null,
        null,
        null,
        null);

    /// <summary>One <c>xdr:sp</c> text box with no fill and no line.</summary>
    private static DrawingFrame TextBox(TextBody body, string preset = "rect", ModelShapeTransform? xfrm = null) => new(
        DrawingFrameKind.TextBox,
        GraphicFrameContent.None,
        Anchor,
        FrameName,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new ShapeContent(
            new ShapeGeometry.Preset(preset, []),
            xfrm,
            Fill: null,
            Line: null,
            ShapeEffects.None,
            StyleReferences: null,
            body),
        PrintsWithSheet: true);

    /// <summary>A group's <c>a:xfrm</c> stating the frame's box and a child space that is the same box.</summary>
    private static ModelShapeTransform OwnChildSpace() =>
        Unturned() with { ChildOffset = new EmuVector(0, 0), ChildExtent = new EmuVector(WidthEmu, HeightEmu) };

    /// <summary>One <c>xdr:grpSp</c> frame whose child space is its own box.</summary>
    private static DrawingFrame Group(params GroupMember[] members) => GroupOver(OwnChildSpace(), members);

    /// <summary>One <c>xdr:grpSp</c> frame with the <c>a:xfrm</c> given.</summary>
    private static DrawingFrame GroupOver(ModelShapeTransform xfrm, params GroupMember[] members) => new(
        DrawingFrameKind.GroupShape,
        GraphicFrameContent.None,
        Anchor,
        FrameName,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new GroupContent(xfrm, Fill: null, ShapeEffects.None, members),
        PrintsWithSheet: true);

    /// <summary>A member that is itself a group, with the <c>a:xfrm</c> given.</summary>
    private static GroupMember Nested(string name, ModelShapeTransform xfrm, params GroupMember[] members) => new(
        DrawingFrameKind.GroupShape,
        GraphicFrameContent.None,
        name,
        Hidden: false,
        new GroupContent(xfrm, Fill: null, ShapeEffects.None, members),
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None);

    /// <summary>One member of a group: a <c>rect</c> filling the child space, with the body given.</summary>
    private static GroupMember Member(string name, TextBody? text, bool hidden = false) => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        name,
        hidden,
        new ShapeContent(
            new ShapeGeometry.Preset("rect", []),
            Unturned(),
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
