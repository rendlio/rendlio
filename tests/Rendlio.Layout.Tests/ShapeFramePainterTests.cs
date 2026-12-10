using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The arms of <see cref="ShapeFramePainter"/> that no committed workbook reaches: a group stating
/// no child space (FS-19 §9.1, <b>OPEN-37</b>), the per-frame cadence of §9.3 and the Warning-codes
/// table's <em>When</em> column, and §5's two values a schema type forbids (<b>OPEN-38</b>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these are not fixtures.</b> Every committed workbook is schema-valid and every group in
/// <c>LAY/group-shapes</c> states its <c>a:chOff</c>/<c>a:chExt</c>, which is what makes those five
/// the control rather than the case. A fixture for any of the four below would commit a workbook
/// whose only purpose is to pin a <em>fallback</em> — the reading OPEN-37 and OPEN-38 ask the rig to
/// replace — and FS-19's own rows say so. The model is built here instead. <b>Every one of the four
/// is reachable from a real file</b>, which is why they are driven at all rather than left to a
/// defensive branch: OPEN-37's group is schema-valid (both attributes are <c>minOccurs="0"</c>), and
/// OPEN-38's two are values the reader parses and carries because the model records what the file
/// said.
/// </para>
/// <para>
/// <b>Each of the first two carries its own control</b>, because both are about ink that is
/// <em>not</em> emitted, and a painter that emitted nothing at all would pass the negative half
/// while drawing nothing anywhere. The control is the same frame with the one attribute restored.
/// </para>
/// </remarks>
public sealed class ShapeFramePainterTests
{
    /// <summary>The frame's rectangle, in sheet points — FS-03 §14's <c>frameRect</c>.</summary>
    private static readonly IrRect Frame = new(0.0, 0.0, 100.0, 50.0);

    /// <summary>The same rectangle in EMU, so a stated child space is the identity on the box.</summary>
    private const long FrameWidthEmu = 1270000;

    /// <summary>The frame's height in EMU.</summary>
    private const long FrameHeightEmu = 635000;

    /// <summary>A member at the middle of the group box, a quarter of it on each axis.</summary>
    private static readonly EmuVector MemberOffset = new(FrameWidthEmu / 2, FrameHeightEmu / 2);

    /// <summary>That member's extent.</summary>
    private static readonly EmuVector MemberExtent = new(FrameWidthEmu / 4, FrameHeightEmu / 4);

    /// <summary>What a coordinate may differ by and still be the same point.</summary>
    private const double TolerancePt = 1e-9;

    /// <summary>
    /// The control for the one below: a group that <em>states</em> its child space draws its members
    /// inside the frame the anchor gave it.
    /// </summary>
    /// <remarks>
    /// §9.1's mapping is the identity on this box by construction — <c>chOff</c>/<c>chExt</c> equal
    /// the group's own <c>off</c>/<c>ext</c> — so the member's EMU offset of half the box comes out
    /// at half of 100 × 50 pt, and every coordinate is inside the frame. That is the reading the
    /// next test says is <em>unavailable</em> when the two attributes are absent, so it is measured
    /// here rather than assumed.
    /// </remarks>
    [Fact]
    public void A_group_that_states_its_child_space_draws_its_members_inside_the_frame()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(GroupFrame(ChildSpace()), report);

        IReadOnlyList<IrOp> ops = Painted(plan);
        ops.OfType<IrFillPathOp>().ShouldNotBeEmpty("the member states a solid fill");

        foreach (IrFillPathOp fill in ops.OfType<IrFillPathOp>())
        {
            foreach (IrPathSeg segment in fill.Path)
            {
                for (int at = 0; at + 1 < segment.Args.Length; at += 2)
                {
                    segment.Args[at].ShouldBeInRange(Frame.X, Frame.X + Frame.W);
                    segment.Args[at + 1].ShouldBeInRange(Frame.Y, Frame.Y + Frame.H);
                }
            }
        }

        // And the mapping itself, not merely containment: the member's box is the middle quarter.
        (double x1, double y1, double x2, double y2) = Bounds(ops);
        x1.ShouldBe(50.0, TolerancePt);
        y1.ShouldBe(25.0, TolerancePt);
        x2.ShouldBe(75.0, TolerancePt);
        y2.ShouldBe(37.5, TolerancePt);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_GroupShape, FeatureStatus.Rendered).ShouldNotBeNull();
        sealed_.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-19 §9.1 / <b>OPEN-37</b>: a group stating no <c>a:chOff</c>/<c>a:chExt</c> draws nothing,
    /// and the report says so.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The failure this replaces was silent and off the page.</b> §9.1's mapping carries a
    /// member's <b>EMU</b> coordinates onto a group box already resolved to <b>points</b>, so
    /// falling back to the identity spends this member's offset of 635000 EMU as 635000 pt — a
    /// factor of 12700 on a 612 × 792 pt page, with the same compatibility report as the control
    /// above. Both halves are asserted: no ink, and a row that says why.
    /// </para>
    /// <para>
    /// <c>unsupported</c> rather than <c>skipped</c>, which is §9.1's own distinction: a zero
    /// <c>chExt</c> is a group whose extent says it shows nothing, and this is a group that shows
    /// something nobody has measured where. The difference reaches an operator as an exit code —
    /// <c>skipped</c> does not participate in FS-09 §4's exit 2 and a <c>warn</c> code over an
    /// <c>unsupported</c> occurrence does.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_group_that_states_no_child_space_draws_nothing_and_records_the_loss()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(GroupFrame(NoChildSpace()), report);

        Painted(plan).ShouldBeEmpty("§9.1 states the member mapping over a:chOff/a:chExt alone");

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        FeatureEntry group = sealed_
            .Feature(Features.F_LAY_GroupShape, FeatureStatus.Unsupported)
            .ShouldNotBeNull();

        group.Count.ShouldBe(1);
        group.Detail.ShouldNotBeNull().ShouldContain("OPEN-37");
        group.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(FrameName);

        ReportWarning raised = sealed_.Warnings.ShouldHaveSingleItem();
        raised.Code.ShouldBe(ShapeWarnings.FrameSkipped);
        raised.Message.ShouldContain("a:chOff");
    }

    /// <summary>
    /// FS-19's Warning-codes table: a row marked <em>per frame</em> is raised once for the frame,
    /// however many shapes under it fire the rule.
    /// </summary>
    /// <remarks>
    /// §6 states it of W4205 outright — "once per frame — not once per effect" — and its own
    /// argument covers this direction too: a group losing two members' shadows is one frame drawn
    /// without its effects. Two members rather than one, because a single-member group cannot tell a
    /// per-frame cadence from a per-shape one, which is why no committed fixture sees this.
    /// </remarks>
    [Fact]
    public void A_group_whose_members_both_state_effects_raises_one_W4205_for_the_frame()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePainter.Plan(
            GroupFrame(ChildSpace(), Member("Shadowed One", shadow: true), Member("Shadowed Two", shadow: true)),
            Frame,
            Where,
            report);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);

        sealed_.Warnings
            .Count(static warning => string.Equals(
                warning.Code,
                ShapeWarnings.EffectsNotRendered,
                StringComparison.Ordinal))
            .ShouldBe(1);

        // And the frame's own occurrence is one, at the frame's objectId rather than a member's.
        FeatureEntry group = sealed_
            .Feature(Features.F_LAY_GroupShape, FeatureStatus.Approximated)
            .ShouldNotBeNull();

        group.Count.ShouldBe(1);
        group.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(FrameName);
    }

    /// <summary>
    /// FS-19 §9.3 and §11: a tier-2 preset inside a group is <b>one</b>
    /// <c>F-LAY-shape-geometry-other</c> for the frame and one W4201, not one of each per member.
    /// </summary>
    /// <remarks>
    /// "A member earns no registry row of its own" is §9.3's sentence and "one occurrence per frame
    /// per id" is §11's, and the row that would break both is the one §2.1 mints — it is the only
    /// registry id in this module that is not the frame's kind, so it is the one an arm can write
    /// from inside the walk without noticing. The location is the frame's, because a member is not
    /// anchored and §11's <c>ref</c> is the anchor's from-cell.
    /// </remarks>
    [Fact]
    public void A_group_whose_members_both_state_a_tier_two_preset_earns_one_registry_row()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePainter.Plan(
            GroupFrame(ChildSpace(), Member("Cube One", preset: "cube"), Member("Cube Two", preset: "cube")),
            Frame,
            Where,
            report);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);

        FeatureEntry other = sealed_
            .Feature(Features.F_LAY_ShapeGeometryOther, FeatureStatus.Unsupported)
            .ShouldNotBeNull();

        other.Count.ShouldBe(1);
        other.Detail.ShouldNotBeNull().ShouldContain("cube");
        other.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(FrameName);

        sealed_.Warnings
            .Count(static warning => string.Equals(
                warning.Code,
                ShapeWarnings.PresetNotImplemented,
                StringComparison.Ordinal))
            .ShouldBe(1);

        // The frame's grade merges upward from the members even though their rows do not.
        sealed_.Feature(Features.F_LAY_GroupShape, FeatureStatus.Unsupported)
            .ShouldNotBeNull()
            .Count
            .ShouldBe(1);
    }

    /// <summary>
    /// FS-19 §5 / <b>OPEN-38</b>: an <c>a:custDash</c> stop outside <c>ST_PositivePercentage</c> is
    /// dropped, and the stroke is drawn continuous.
    /// </summary>
    /// <remarks>
    /// <b>What this stops is a run that ends in an exception.</b> A negative entry reaches
    /// <c>IrValidator</c> as <c>NegativeLength</c> (FS-08 §7) and <c>WorkbookConversion.WriteIr</c>
    /// throws, so the same workbook answers differently with <c>--emit-ir</c> and without it. The
    /// assertion is therefore over the <em>emitted</em> op rather than over the planned style: the
    /// op is what the validator sees.
    /// </remarks>
    [Fact]
    public void A_custom_dash_with_a_negative_stop_is_dropped_and_reported()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(
            LineFrame(Line(widthEmu: 12700, dash: new LineDash.Custom([new DashStop(-50000, 50000)]))),
            report);

        IrStrokePathOp stroke = Painted(plan).OfType<IrStrokePathOp>().ShouldHaveSingleItem();
        stroke.Dash.ShouldBeNull("the whole array goes, not the one stop");
        stroke.WidthPt.ShouldBe(1.0, TolerancePt);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull()
            .Detail
            .ShouldNotBeNull()
            .ShouldContain("OPEN-38");

        ReportWarning raised = sealed_.Warnings.ShouldHaveSingleItem();
        raised.Code.ShouldBe(ShapeWarnings.LineApproximated);
        raised.Message.ShouldContain("ST_PositivePercentage");
    }

    /// <summary>
    /// FS-19 §5 / <b>OPEN-38</b>: an <c>@w</c> outside <c>ST_LineWidth</c> draws no stroke, and the
    /// silence it used to draw is now a row.
    /// </summary>
    /// <remarks>
    /// The shape keeps its fill, which is what makes this an <c>approximated</c> frame rather than
    /// an unsupported one: what was lost is the line the file asked for and nothing else.
    /// </remarks>
    [Fact]
    public void A_negative_line_width_draws_no_stroke_and_is_reported()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(LineFrame(Line(widthEmu: -12700, dash: null)), report);

        IReadOnlyList<IrOp> ops = Painted(plan);
        ops.OfType<IrStrokePathOp>().ShouldBeEmpty();
        ops.OfType<IrFillPathOp>().ShouldNotBeEmpty("the shape keeps the fill it states");

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Approximated)
            .ShouldNotBeNull()
            .Detail
            .ShouldNotBeNull()
            .ShouldContain("ST_LineWidth");

        sealed_.Warnings.ShouldHaveSingleItem().Code.ShouldBe(ShapeWarnings.LineApproximated);
    }

    /// <summary>
    /// FS-19 §5: a dash array computed at <c>@w="0"</c> is all zeros, and is emitted as no array.
    /// </summary>
    /// <remarks>
    /// <c>ST_LineWidth</c> admits <c>0</c> and §5's first row resolves it to 0 pt, so this is a
    /// schema-valid file rather than the refused one above — and the array it produces is a pattern
    /// with no period, which <c>IrValidator</c> admits (every entry is non-negative) and no renderer
    /// can step through. W4206 is still raised, because the dash preset was still reduced to §5.1's
    /// measured array; what changes is only what reaches the op.
    /// </remarks>
    [Fact]
    public void A_dash_preset_at_zero_width_is_emitted_as_no_dash()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(
            LineFrame(Line(widthEmu: 0, dash: new LineDash.Preset("dash"))),
            report);

        IrStrokePathOp stroke = Painted(plan).OfType<IrStrokePathOp>().ShouldHaveSingleItem();
        stroke.WidthPt.ShouldBe(0.0);
        stroke.Dash.ShouldBeNull("every entry of §5.1's array is a multiple of the width");

        LayoutReport.Seal(report)
            .Warnings
            .ShouldHaveSingleItem()
            .Code
            .ShouldBe(ShapeWarnings.DashPhaseNotDerived);
    }

    /// <summary>The frame's <c>xdr:cNvPr/@name</c>, which is §11's <c>objectId</c>.</summary>
    private const string FrameName = "Frame";

    /// <summary>§11's location for the frame under test.</summary>
    private static readonly ReportLocation Where = new("Sheet1", "A1", FrameName);

    /// <summary>Plans one frame and returns its plan.</summary>
    private static ShapeFramePlan? Plan(DrawingFrame frame, ReportBuilder report) =>
        ShapeFramePainter.Plan(frame, Frame, Where, report);

    /// <summary>The plan's ops on a page at the sheet's own origin and scale.</summary>
    private static IReadOnlyList<IrOp> Painted(ShapeFramePlan? plan) =>
        plan is null ? [] : plan.Paint(new FrameTransform(0.0, 0.0, 1.0), Frame);

    /// <summary>The bounding box of every painted point, as (x1, y1, x2, y2).</summary>
    private static (double X1, double Y1, double X2, double Y2) Bounds(IReadOnlyList<IrOp> ops)
    {
        double x1 = double.MaxValue;
        double y1 = double.MaxValue;
        double x2 = double.MinValue;
        double y2 = double.MinValue;

        foreach (IrFillPathOp fill in ops.OfType<IrFillPathOp>())
        {
            foreach (IrPathSeg segment in fill.Path)
            {
                for (int at = 0; at + 1 < segment.Args.Length; at += 2)
                {
                    x1 = Math.Min(x1, segment.Args[at]);
                    x2 = Math.Max(x2, segment.Args[at]);
                    y1 = Math.Min(y1, segment.Args[at + 1]);
                    y2 = Math.Max(y2, segment.Args[at + 1]);
                }
            }
        }

        return (x1, y1, x2, y2);
    }

    /// <summary>A group's <c>a:xfrm</c> with §9.1's child space stated as its own box.</summary>
    private static ModelShapeTransform ChildSpace() => new(
        new EmuVector(0, 0),
        new EmuVector(FrameWidthEmu, FrameHeightEmu),
        new EmuVector(0, 0),
        new EmuVector(FrameWidthEmu, FrameHeightEmu),
        null,
        null,
        null);

    /// <summary>The same <c>a:xfrm</c> with both child-space attributes absent — OPEN-37's case.</summary>
    private static ModelShapeTransform NoChildSpace() => new(
        new EmuVector(0, 0),
        new EmuVector(FrameWidthEmu, FrameHeightEmu),
        null,
        null,
        null,
        null,
        null);

    /// <summary>One <c>xdr:grpSp</c> frame holding the members given, or one plain member.</summary>
    private static DrawingFrame GroupFrame(ModelShapeTransform xfrm, params GroupMember[] members) =>
        new(
            DrawingFrameKind.GroupShape,
            GraphicFrameContent.None,
            Anchor,
            FrameName,
            Hidden: false,
            ChartPartName: null,
            ImagePartName: null,
            PictureSource.None,
            new GroupContent(xfrm, Fill: null, ShapeEffects.None, members.Length == 0 ? [Member("Member")] : members),
            PrintsWithSheet: true);

    /// <summary>One <c>xdr:sp</c> frame carrying the line given, over a solid-filled rectangle.</summary>
    private static DrawingFrame LineFrame(ModelShapeLine line) => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        Anchor,
        FrameName,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new ShapeContent(
            new ShapeGeometry.Preset("rect", []),
            Transform: null,
            Solid,
            line,
            ShapeEffects.None,
            StyleReferences: null,
            Text: null),
        PrintsWithSheet: true);

    /// <summary>One member of a group: a filled rectangle at the middle of the child space.</summary>
    private static GroupMember Member(string name, string preset = "rect", bool shadow = false) => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        name,
        Hidden: false,
        new ShapeContent(
            new ShapeGeometry.Preset(preset, []),
            new ModelShapeTransform(MemberOffset, MemberExtent, null, null, null, null, null),
            Solid,
            Line: null,
            shadow ? new ShapeEffects(HasEffectList: true, HasScene3D: false, HasShape3D: false) : ShapeEffects.None,
            StyleReferences: null,
            Text: null),
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None);

    /// <summary>An <c>a:ln</c> stating a width and a dash and nothing else.</summary>
    private static ModelShapeLine Line(long widthEmu, LineDash? dash) => new(
        Width: widthEmu,
        Cap: null,
        Compound: null,
        Alignment: null,
        Dash: dash,
        Join: null,
        MiterLimit: null,
        Head: null,
        Tail: null,
        Fill: Solid);

    /// <summary>An opaque red <c>a:solidFill</c>, so a drawn shape leaves an op.</summary>
    private static ModelShapeFill Solid { get; } = new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0xFF0000FFu)));

    /// <summary>A one-cell anchor; the painter takes its rectangle as an argument, not from here.</summary>
    private static DrawingAnchor Anchor { get; } = new(
        DrawingAnchorKind.OneCell,
        From: null,
        To: null,
        new EmuVector(0, 0),
        new EmuVector(FrameWidthEmu, FrameHeightEmu));
}
