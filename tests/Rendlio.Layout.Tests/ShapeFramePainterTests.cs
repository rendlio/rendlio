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
/// table's <em>When</em> column, §5's two values a schema type forbids (<b>OPEN-38</b>), and the
/// combinations of §4's <c>a:grpFill</c> chain, a fully transparent colour and §9's <c>flipH</c>
/// that the five fixtures each hold one half of.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these are not fixtures.</b> Every committed workbook is schema-valid and every group in
/// <c>LAY/group-shapes</c> states its <c>a:chOff</c>/<c>a:chExt</c>, which is what makes those five
/// the control rather than the case. A fixture for any of the first four below would commit a
/// workbook whose only purpose is to pin a <em>fallback</em> — the reading OPEN-37 and OPEN-38 ask
/// the rig to replace — and FS-19's own rows say so. The model is built here instead. <b>Every one
/// of them is reachable from a real file</b>, which is why they are driven at all rather than left
/// to a defensive branch: OPEN-37's group is schema-valid (both attributes are
/// <c>minOccurs="0"</c>), and OPEN-38's two are values the reader parses and carries because the
/// model records what the file said.
/// </para>
/// <para>
/// <b>The last three are combinations rather than fallbacks.</b> <c>LAY/group-shapes</c> has a group
/// that states a fill and a member that inherits it, and a different group that is flipped, and
/// <c>LAY/shapes-basic</c> has a fill at 50 % alpha — so each rule is covered once, and the cases
/// where two of them meet (a chain that ends in no fill, an alpha of exactly zero, a flipped group
/// holding the connector) are not. Those are the ones below. Combining them in a fixture would mean
/// re-authoring a committed workbook and regenerating its golden to reach a case the model can state
/// in a line, which is the trade the whole class is built on.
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
        group.Detail.ShouldNotBeNull().ShouldContain("a:chOff and a:chExt");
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
        using var text = ShapeTextStage.Create(report);
        ShapeFramePainter.Plan(
            GroupFrame(ChildSpace(), Member("Shadowed One", shadow: true), Member("Shadowed Two", shadow: true)),
            Frame,
            Where,
            report,
            text.Layout,
            TestPictures.None);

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
    /// FS-19 §9.3 and §11: a name that is no preset inside a group is <b>one</b>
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
    public void A_group_whose_members_both_state_no_known_preset_earns_one_registry_row()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        using var text = ShapeTextStage.Create(report);
        ShapeFramePainter.Plan(
            GroupFrame(ChildSpace(), Member("One", preset: "noSuchShape"), Member("Two", preset: "noSuchShape")),
            Frame,
            Where,
            report,
            text.Layout,
            TestPictures.None);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);

        FeatureEntry other = sealed_
            .Feature(Features.F_LAY_ShapeGeometryOther, FeatureStatus.Unsupported)
            .ShouldNotBeNull();

        other.Count.ShouldBe(1);
        other.Detail.ShouldNotBeNull().ShouldContain("noSuchShape");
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
            .ShouldContain("the dash is dropped");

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
            .ShouldContain("a @w below zero");

        sealed_.Warnings.ShouldHaveSingleItem().Code.ShouldBe(ShapeWarnings.LineApproximated);
    }

    /// <summary>
    /// FS-19 §5: a line of no width is Excel's thinnest one, and a dash is measured in the width the file
    /// states, so there is none.
    /// </summary>
    [Fact]
    public void A_line_of_no_width_is_a_hairline_without_a_dash()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(
            LineFrame(Line(widthEmu: 0, dash: new LineDash.Preset("dash"))),
            report);

        IrStrokePathOp stroke = Painted(plan).OfType<IrStrokePathOp>().ShouldHaveSingleItem();
        stroke.WidthPt.ShouldBe(0.14);
        stroke.Dash.ShouldBeNull();

        LayoutReport.Seal(report).Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-19 §5.1: every preset the schema lists is drawn with Excel's own array, and a round or a square cap
    /// gives half a width at both ends of a dash back, so the pattern keeps its length.
    /// </summary>
    [Theory]
    [InlineData("dash", LineCap.Flat, new[] { 8.0, 6.0 })]
    [InlineData("dash", LineCap.Round, new[] { 6.0, 8.0 })]
    [InlineData("sysDot", LineCap.Square, new[] { 0.0, 4.0 })]
    [InlineData("lgDashDot", LineCap.Round, new[] { 14.0, 8.0, 0.0, 8.0 })]
    public void A_cap_is_taken_out_of_the_dash_it_ends(string preset, LineCap cap, double[] expected)
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ModelShapeLine line = Line(widthEmu: 2 * 12_700, dash: new LineDash.Preset(preset)) with { Cap = cap };

        IrStrokePathOp stroke = Painted(Plan(LineFrame(line), report)).OfType<IrStrokePathOp>().ShouldHaveSingleItem();

        stroke.Dash.ShouldNotBeNull().ShouldBe(expected);
        LayoutReport.Seal(report).Warnings.ShouldBeEmpty("Excel's own arrays, phase and caps are no approximation");
    }

    /// <summary>A preset that the schema does not list has no array: a continuous stroke, and W4206 says so.</summary>
    [Fact]
    public void A_dash_preset_the_schema_does_not_list_is_drawn_continuous_and_reported()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(LineFrame(Line(widthEmu: 12_700, dash: new LineDash.Preset("wavy"))), report);

        Painted(plan).OfType<IrStrokePathOp>().ShouldHaveSingleItem().Dash.ShouldBeNull();
        LayoutReport.Seal(report).Warnings.ShouldHaveSingleItem().Code.ShouldBe(ShapeWarnings.DashPresetUnknown);
    }

    /// <summary>FS-19 §5.1: the first dash of an upright rectangle stands at its lower left corner, and goes to the right.</summary>
    [Fact]
    public void The_dashes_of_a_rectangle_begin_below_on_the_left()
    {
        Around(new LineDash.Preset("dash")).ShouldBe([(Frame.X, Frame.Y + Frame.H), (Frame.X + Frame.W, Frame.Y + Frame.H)]);

        // A line without dashes looks alike from everywhere, and stays as its geometry has it.
        Around(dash: null).ShouldBe([(Frame.X, Frame.Y), (Frame.X + Frame.W, Frame.Y)]);

        static (double X, double Y)[] Around(LineDash? dash) =>
        [
            .. Painted(Plan(LineFrame(Line(widthEmu: 12_700, dash)), new ReportBuilder(LayoutStageMessages.Messages)))
                .OfType<IrStrokePathOp>().ShouldHaveSingleItem().Path.Take(2).Select(static segment => (segment.Args[0], segment.Args[1])),
        ];
    }

    /// <summary>FS-19 §5: a line that states no join is joined round, whatever its cap.</summary>
    [Fact]
    public void A_line_that_states_no_join_is_joined_round() =>
        Painted(Plan(LineFrame(Line(widthEmu: 12_700, dash: null)), new ReportBuilder(LayoutStageMessages.Messages)))
            .OfType<IrStrokePathOp>()
            .ShouldHaveSingleItem()
            .Join
            .ShouldBe(IrLineJoin.Round);

    /// <summary>
    /// FS-19 §4's <c>a:grpFill</c> row through §9.1's chain: a member inheriting its fill from a
    /// group that states none paints nothing, and does so <em>faithfully</em> — no code, no grade.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The control is the same group with a fill.</b> Without it the negative half asserts only
    /// that nothing was painted, which a painter that had lost <see cref="Rendlio.Model.ShapeFill.Group"/>
    /// altogether would also satisfy. The pair separates "inherited, and there was nothing to
    /// inherit" from "never inherited at all".
    /// </para>
    /// <para>
    /// <b>Why <c>rendered</c>.</b> §4 resolves <c>a:grpFill</c> by the same table as any other fill
    /// element and §9.1 makes an empty chain no fill, so the faithful page has no ink there and
    /// nothing was lost. A warning would report a deviation that did not happen, and an
    /// <c>approximated</c> grade would spend this frame's occurrence on the file being read
    /// correctly.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_grpFill_member_paints_nothing_when_no_group_up_the_chain_states_a_fill()
    {
        var control = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> inherited = Painted(Plan(
            FilledGroupFrame(ChildSpace(), GroupFill, Member("Member", fill: FromGroup)),
            control));

        inherited.OfType<IrFillPathOp>()
            .ShouldHaveSingleItem("the member takes the fill its group states")
            .Rgba
            .ShouldBe(GroupRgba);

        var report = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> orphaned = Painted(Plan(
            FilledGroupFrame(ChildSpace(), groupFill: null, Member("Member", fill: FromGroup)),
            report));

        orphaned.ShouldBeEmpty("a:grpFill with no fill anywhere up the chain is no fill");

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_GroupShape, FeatureStatus.Rendered).ShouldNotBeNull();
        sealed_.Warnings.ShouldBeEmpty("nothing was lost — the file asked for a fill that is not there");
    }

    /// <summary>
    /// FS-19 §9.1's chain is the <em>nearest enclosing group that states one</em>: a nested group
    /// stating no fill of its own passes its parent's down to its members.
    /// </summary>
    /// <remarks>
    /// The distinction this pins is between <see cref="Rendlio.Model.ShapeFill.Group"/> and a member that states
    /// no fill element at all — both reach the chain, and a nested group is the one place where the
    /// two can be told apart from the outside, because the fill the member ends up with came from
    /// two levels up rather than one.
    /// </remarks>
    [Fact]
    public void A_nested_group_that_states_no_fill_passes_its_parents_down_the_chain()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(
            FilledGroupFrame(
                ChildSpace(),
                GroupFill,
                NestedGroup("Inner", ChildSpace(), groupFill: null, Member("Member", fill: FromGroup))),
            report);

        Painted(plan)
            .OfType<IrFillPathOp>()
            .ShouldHaveSingleItem("the one member of the one nested group")
            .Rgba
            .ShouldBe(GroupRgba, "the nearest group that states a fill is the outer one");

        LayoutReport.Seal(report).Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-19 §4: a fill whose colour is fully transparent is painted and graded <c>rendered</c> —
    /// the alpha reaches the op rather than the shape being dropped for showing nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>a:alpha val="0"</c> is a schema-valid fill that a renderer composites to nothing, and the
    /// temptation is to treat "paints no visible ink" as "paints nothing" and skip the op. FS-08 §3
    /// gives <c>fillPath</c> an <c>rgba</c> and no separate opacity, so dropping the op and emitting
    /// it with a zero alpha byte are indistinguishable <em>on the page</em> — but not in the IR a
    /// later stage reads, and not in the report, where a dropped shape is a loss and this is not
    /// one. The colour is carried through unchanged, which is what the assertion on the whole
    /// <c>rgba</c> word says. The two byte assertions after it are a reading aid and not a second
    /// measurement — <c>ShouldBe(TransparentRgba)</c> has already pinned all thirty-two bits — and
    /// what they buy is naming which half of the word each clause above is about.
    /// </para>
    /// <para>
    /// The grade is the other half: nothing here is approximated, so this frame must not spend its
    /// §11 occurrence on anything but <c>rendered</c>.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_fully_transparent_fill_is_painted_with_its_alpha_and_graded_rendered()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeFramePlan? plan = Plan(ShapeFrame(Transparent), report);

        IrFillPathOp fill = Painted(plan).OfType<IrFillPathOp>().ShouldHaveSingleItem();
        fill.Rgba.ShouldBe(TransparentRgba);
        ((byte)(fill.Rgba & 0xFFu)).ShouldBe((byte)0, "a:alpha val=\"0\" is the alpha byte, not a dropped op");
        ((byte)(fill.Rgba >> 24)).ShouldBe((byte)0xFF, "and the colour it qualifies survives it");

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Rendered).ShouldNotBeNull();
        sealed_.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-19 §5.2 and §9: a group's <c>flipH</c> carries the line ends with the path, so a flipped
    /// connector's head and tail ink is the mirror of the same connector unflipped.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>What could go wrong, and what the assertion catches.</b> §5.3 builds a head from the path
    /// <em>tangent at the end it sits on</em>, and the path a head reads must be the one the group's
    /// transform has already turned — build the head in the member's own space and place it
    /// afterwards, and a flipped group draws its arrowheads at the wrong end pointing the wrong way
    /// while every other coordinate on the page is right. The mirror below is the whole statement of
    /// that: every head the flipped group paints is a head the unflipped one paints, reflected in
    /// the group box's vertical centre line.
    /// </para>
    /// <para>
    /// <b>Why the two ends differ in size.</b> A mirror assertion over a picture that is already
    /// symmetric proves nothing, so the connector carries an <c>oval</c> <c>sm</c> at one end and a
    /// <c>triangle</c> <c>lg</c> at the other: the second assertion reads which side the larger of
    /// the two sits on and requires it to change sides. The connector states no fill of its own, so
    /// every <see cref="IrFillPathOp"/> in either run is line-end ink and nothing else — the shaft
    /// is a <see cref="IrStrokePathOp"/>.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_flipped_groups_connector_mirrors_its_line_ends_with_its_path()
    {
        var upright = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> plain = Painted(Plan(
            FilledGroupFrame(ChildSpace(), groupFill: null, ConnectorMember()),
            upright));

        var flipped = new ReportBuilder(LayoutStageMessages.Messages);
        IReadOnlyList<IrOp> mirrored = Painted(Plan(
            FilledGroupFrame(FlippedChildSpace(), groupFill: null, ConnectorMember()),
            flipped));

        IReadOnlyList<(double X1, double Y1, double X2, double Y2)> plainEnds = Heads(plain);
        IReadOnlyList<(double X1, double Y1, double X2, double Y2)> mirroredEnds = Heads(mirrored);

        plainEnds.Count.ShouldBe(2, "an a:headEnd and an a:tailEnd, both of them filled types");
        mirroredEnds.Count.ShouldBe(plainEnds.Count, "a flip turns the picture, it does not lose a head");

        // The mirror, head by head: reflecting the upright run in the box's centre line reproduces
        // the flipped one exactly, which is only true if the heads were built from the turned path.
        double axis = Frame.X + (Frame.W / 2.0);
        foreach ((double X1, double Y1, double X2, double Y2) end in plainEnds)
        {
            (double X1, double Y1, double X2, double Y2) reflected =
                ((2.0 * axis) - end.X2, end.Y1, (2.0 * axis) - end.X1, end.Y2);

            mirroredEnds.ShouldContain(
                other => Near(other, reflected),
                $"the head at [{end.X1:F4}, {end.X2:F4}] has no mirror in the flipped group");
        }

        // And not vacuously: the two ends are different sizes, and the bigger one changes sides.
        static double Area((double X1, double Y1, double X2, double Y2) box) =>
            (box.X2 - box.X1) * (box.Y2 - box.Y1);

        (double X1, double Y1, double X2, double Y2) plainLarger = plainEnds.MaxBy(Area);
        (double X1, double Y1, double X2, double Y2) mirroredLarger = mirroredEnds.MaxBy(Area);

        Area(plainLarger).ShouldBeGreaterThan(
            Area(plainEnds.MinBy(Area)),
            "the two line ends must differ, or the mirror above is a symmetry that proves nothing");

        (plainLarger.X1 + plainLarger.X2 > 2.0 * axis)
            .ShouldNotBe(
                mirroredLarger.X1 + mirroredLarger.X2 > 2.0 * axis,
                "the tail's head sits on one side of the group upright and on the other flipped");
    }

    /// <summary>
    /// §10.1: a level line in a group that a quarter turn stands upright. The anchor has lost its width, and the
    /// group's own box its height, and the line and its ends are drawn all the same.
    /// </summary>
    [Fact]
    public void The_side_that_a_turned_group_has_lost_is_found()
    {
        DrawingFrame turned = GroupFrame(ChildSpace() with { Rotation = 5_400_000 }, ConnectorMember()) with
        {
            Anchor = new DrawingAnchor(DrawingAnchorKind.OneCell, From: null, To: null, new EmuVector(0, 0), new EmuVector(0, FrameWidthEmu)),
        };

        var planned = new ReportBuilder(LayoutStageMessages.Messages);
        using var text = ShapeTextStage.Create(planned);
        ShapeFramePlan plan = ShapeFramePainter
            .Plan(turned, new IrRect(50.0, 0.0, 0.0, 100.0), Where, planned, text.Layout, TestPictures.None)
            .ShouldNotBeNull();
        Heads(plan.Paint(new FrameTransform(0.0, 0.0, 1.0), Frame)).Count.ShouldBe(2);

        LayoutReport.Seal(planned).Warnings.Select(static warning => warning.Code)
            .ShouldBe([ShapeWarnings.ArrowheadApproximated]);
    }

    /// <summary>
    /// §10.1: a member of a group that is a point prints nothing, as a frame that is one does, and it is no fault
    /// of its geometry, whose guides divide by the sides it does not have.
    /// </summary>
    [Fact]
    public void A_member_that_is_a_point_prints_nothing_and_refuses_nothing()
    {
        GroupMember arrow = Member("Point", "rightArrow");
        GroupMember point = arrow with
        {
            Content = ((ShapeContent)arrow.Content!) with
            {
                Transform = new ModelShapeTransform(MemberOffset, new EmuVector(0, 0), null, null, null, null, null),
            },
        };

        var report = new ReportBuilder(LayoutStageMessages.Messages);
        Painted(Plan(GroupFrame(ChildSpace(), point, Member("Beside")), report)).Count.ShouldBe(1);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Warnings.ShouldBeEmpty();
        sealed_.Feature(Features.F_LAY_GroupShape, FeatureStatus.Rendered).ShouldNotBeNull();
    }

    /// <summary>
    /// §9.3: nothing draws a chart of the newer kinds in a group, and FS-05 §12 says so; the group does not say
    /// again that it holds something else. What no other section names, a diagram, it says itself.
    /// </summary>
    [Theory]
    [InlineData(GraphicFrameContent.NewerChart, false)]
    [InlineData(GraphicFrameContent.SmartArt, true)]
    public void A_group_leaves_a_newer_chart_to_the_sentence_that_charts_have(GraphicFrameContent graphic, bool said)
    {
        GroupMember member = Member("Inside") with { Kind = DrawingFrameKind.GraphicFrame, Graphic = graphic, Content = null };

        var report = new ReportBuilder(LayoutStageMessages.Messages);
        Painted(Plan(GroupFrame(ChildSpace(), member, Member("Beside")), report)).Count.ShouldBe(1);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Warnings.Any(static warning => warning.Code == ShapeWarnings.FrameSkipped).ShouldBe(said);
        sealed_.Features.Any(static entry => entry.Status == FeatureStatus.Unsupported).ShouldBe(said);
        sealed_.Feature(Features.F_LAY_GroupShape, FeatureStatus.Rendered).ShouldNotBeNull();
    }

    /// <summary>
    /// §10.1: a filled shape without a height has its outline and nothing inside it. A fill of no area would still
    /// be a thin line in the fill's colour in many PDF programs, beside a line of another colour or none.
    /// </summary>
    [Fact]
    public void A_filled_shape_without_a_height_has_an_outline_and_no_inside()
    {
        List<IrOp> Drawn(ModelShapeLine? line)
        {
            DrawingFrame level = ShapeFrame(Solid);
            level = level with { Content = ((ShapeContent)level.Content!) with { Line = line } };

            var report = new ReportBuilder(LayoutStageMessages.Messages);
            using var text = ShapeTextStage.Create(report);
            ShapeFramePlan? plan = ShapeFramePainter.Plan(
                level, new IrRect(0.0, 30.0, 100.0, 0.0), Where, report, text.Layout, TestPictures.None);
            return [.. Painted(plan).Where(static op => op is IrFillPathOp or IrStrokePathOp)];
        }

        Drawn(line: null).ShouldBeEmpty();
        Drawn(Line(12700, dash: null)).ShouldHaveSingleItem().ShouldBeOfType<IrStrokePathOp>();
    }

    /// <summary>
    /// §10.1: the ink says which pages hold a frame, so it reaches as far as every head that a line can end in, of
    /// a level line above all, which has nothing but its width without them.
    /// </summary>
    [Fact]
    public void The_ink_of_a_line_holds_the_heads_it_ends_in()
    {
        foreach (LineEndType type in Enum.GetValues<LineEndType>())
        {
            foreach (LineEndSize size in Enum.GetValues<LineEndSize>())
            {
                DrawingFrame level = LineFrame(Line(38100, dash: null) with { Head = new LineEnd(type, size, size), Tail = new LineEnd(type, size, size) });
                level = level with { Content = ((ShapeContent)level.Content!) with { Geometry = new ShapeGeometry.Preset("line", []) } };

                var report = new ReportBuilder(LayoutStageMessages.Messages);
                using var text = ShapeTextStage.Create(report);
                ShapeFramePlan plan = ShapeFramePainter
                    .Plan(level, new IrRect(0.0, 30.0, 100.0, 0.0), Where, report, text.Layout, TestPictures.None)
                    .ShouldNotBeNull();

                IrRect ink = plan.Ink.ShouldNotBeNull();
                ink.H.ShouldBeGreaterThanOrEqualTo(3.0, $"{type} {size}");
                foreach ((double x1, double y1, double x2, double y2) in Heads(Painted(plan)))
                {
                    (ink.X <= x1 && ink.Y <= y1 && ink.X + ink.W >= x2 && ink.Y + ink.H >= y2).ShouldBeTrue($"{type} {size}");
                }
            }
        }
    }

    /// <summary>The frame's <c>xdr:cNvPr/@name</c>, which is §11's <c>objectId</c>.</summary>
    private const string FrameName = "Frame";

    /// <summary>§11's location for the frame under test.</summary>
    private static readonly ReportLocation Where = new("Sheet1", "A1", FrameName);

    /// <summary>Plans one frame and returns its plan.</summary>
    private static ShapeFramePlan? Plan(DrawingFrame frame, ReportBuilder report)
    {
        using var text = ShapeTextStage.Create(report);
        return ShapeFramePainter.Plan(frame, Frame, Where, report, text.Layout, TestPictures.None);
    }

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
        FilledGroupFrame(xfrm, groupFill: null, members);

    /// <summary>The same, with the group stating a fill of its own for §4's chain to find.</summary>
    private static DrawingFrame FilledGroupFrame(
        ModelShapeTransform xfrm,
        ModelShapeFill? groupFill,
        params GroupMember[] members) =>
        new(
            DrawingFrameKind.GroupShape,
            GraphicFrameContent.None,
            Anchor,
            FrameName,
            Hidden: false,
            ChartPartName: null,
            ImagePartName: null,
            PictureSource.None,
            new GroupContent(
                xfrm,
                groupFill,
                ShapeEffects.None,
                members.Length == 0 ? [Member("Member")] : members),
            PrintsWithSheet: true);

    /// <summary>One <c>xdr:grpSp</c> <em>member</em> — §9.1's recursion, as a group inside a group.</summary>
    private static GroupMember NestedGroup(
        string name,
        ModelShapeTransform xfrm,
        ModelShapeFill? groupFill,
        params GroupMember[] members) => new(
        DrawingFrameKind.GroupShape,
        GraphicFrameContent.None,
        name,
        Hidden: false,
        new GroupContent(
            xfrm with { Offset = MemberOffset, Extent = MemberExtent },
            groupFill,
            ShapeEffects.None,
            members),
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None);

    /// <summary>
    /// One <c>xdr:cxnSp</c> member spanning the child space, with two line ends of different sizes.
    /// </summary>
    /// <remarks>
    /// It states <b>no fill</b>, so every <see cref="IrFillPathOp"/> the plan paints is §5.2's line
    /// end ink. <c>straightConnector1</c> is the one preset a connector fixture already uses and is
    /// in FS-19 §2's table, so the outline is drawn rather than reported away.
    /// </remarks>
    private static GroupMember ConnectorMember() => new(
        DrawingFrameKind.Connector,
        GraphicFrameContent.None,
        "Connector",
        Hidden: false,
        new ConnectorContent(
            new ShapeGeometry.Preset("straightConnector1", []),
            new ModelShapeTransform(
                new EmuVector(0, FrameHeightEmu / 2),
                new EmuVector(FrameWidthEmu, 0),
                null,
                null,
                null,
                null,
                null),
            Fill: null,
            new ModelShapeLine(
                Width: 19050,
                Cap: null,
                Compound: null,
                Alignment: null,
                Dash: null,
                Join: null,
                MiterLimit: null,
                Head: new LineEnd(LineEndType.Oval, LineEndSize.Small, LineEndSize.Small),
                Tail: new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Large),
                Fill: Solid),
            ShapeEffects.None,
            StyleReferences: null,
            StartConnection: null,
            EndConnection: null),
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None);

    /// <summary>§9.1's child space with the group's own <c>@flipH</c> set.</summary>
    private static ModelShapeTransform FlippedChildSpace() =>
        ChildSpace() with { FlipHorizontal = true };

    /// <summary>The bounding box of each filled line end, one box per <c>fillPath</c>.</summary>
    private static IReadOnlyList<(double X1, double Y1, double X2, double Y2)> Heads(
        IReadOnlyList<IrOp> ops) =>
        [.. ops.OfType<IrFillPathOp>().Select(fill => Bounds([fill]))];

    /// <summary>Whether two boxes are the same box, to <see cref="MirrorTolerancePt"/>.</summary>
    private static bool Near(
        (double X1, double Y1, double X2, double Y2) left,
        (double X1, double Y1, double X2, double Y2) right) =>
        Math.Abs(left.X1 - right.X1) <= MirrorTolerancePt
        && Math.Abs(left.Y1 - right.Y1) <= MirrorTolerancePt
        && Math.Abs(left.X2 - right.X2) <= MirrorTolerancePt
        && Math.Abs(left.Y2 - right.Y2) <= MirrorTolerancePt;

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
    /// <param name="name">The member's <c>cNvPr/@name</c>.</param>
    /// <param name="preset">Its <c>a:prstGeom/@prst</c>.</param>
    /// <param name="shadow">Whether it states an <c>a:effectLst</c>.</param>
    /// <param name="fill">
    /// Its own fill element; <see langword="null"/> takes <see cref="Solid"/>, which is what every
    /// member that is not about §4's chain wants.
    /// </param>
    private static GroupMember Member(
        string name,
        string preset = "rect",
        bool shadow = false,
        ModelShapeFill? fill = null) => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        name,
        Hidden: false,
        new ShapeContent(
            new ShapeGeometry.Preset(preset, []),
            new ModelShapeTransform(MemberOffset, MemberExtent, null, null, null, null, null),
            fill ?? Solid,
            Line: null,
            shadow ? new ShapeEffects(HasOtherEffect: true, HasScene3D: false, HasShape3D: false) : ShapeEffects.None,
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

    /// <summary>A grey a group states, so §4's <c>a:grpFill</c> chain has something to find.</summary>
    private const uint GroupRgba = 0xD9D9D9FFu;

    /// <summary>The same red as <see cref="Solid"/> under <c>a:alpha val="0"</c>.</summary>
    private const uint TransparentRgba = 0xFF000000u;

    /// <summary>
    /// What a reflected coordinate may differ by and still be the mirror.
    /// </summary>
    /// <remarks>
    /// Looser than <see cref="TolerancePt"/> because the two sides are reached by different
    /// arithmetic — one path is transformed by the identity and reflected by the assertion, the
    /// other by an affine map with a negative <c>a</c> — and tighter by six orders of magnitude than
    /// any error that could mean the heads did not follow the path, which would put one of them at
    /// the far end of a 100 pt box.
    /// </remarks>
    private const double MirrorTolerancePt = 1e-6;

    /// <summary>The group's own <c>a:solidFill</c>.</summary>
    private static ModelShapeFill GroupFill { get; } = new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(GroupRgba)));

    /// <summary>A member's <c>a:grpFill</c> — §4's "the nearest enclosing group's fill".</summary>
    private static ModelShapeFill FromGroup { get; } = new ModelShapeFill.Group();

    /// <summary>A solid fill whose colour is fully transparent.</summary>
    private static ModelShapeFill Transparent { get; } =
        new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(TransparentRgba)));

    /// <summary>One <c>xdr:sp</c> frame: a rectangle carrying the fill given, and no line.</summary>
    private static DrawingFrame ShapeFrame(ModelShapeFill fill) => new(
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
            fill,
            Line: null,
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
        new EmuVector(FrameWidthEmu, FrameHeightEmu));
}
