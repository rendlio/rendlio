using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using ModelGeometryPath = Rendlio.Model.GeometryPath;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout;

/// <summary>
/// FS-19 §2–§6 and §11 for one anchored frame: an <c>xdr:sp</c>, an <c>xdr:cxnSp</c> or an
/// <c>xdr:grpSp</c> turned into the ops FS-03 §12's layer 7 paints, and the report entries that
/// decision owes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Plan once per frame, whatever pages hold it.</b> Every occurrence and every warning below is
/// written here, before any page exists, because a shape in a file is a shape in the report whether
/// or not a page happened to hold its anchor (FS-00 §3 R2). What comes out is a
/// <see cref="ShapeFramePlan"/> in <em>sheet</em> points, which
/// <see cref="ShapeFramePlan.Paint(FrameTransform, IrRect)"/> maps onto each page that reaches it.
/// </para>
/// <para>
/// <b>Fill before line, per shape; shapes in document order.</b> FS-19 §4 precedes §5 and §9.2 puts
/// every frame and every group member in the order the drawing part wrote them, so a group's second
/// member covers its first and a shape's outline sits over its own fill. Within one shape, §2.4's
/// "contributes to <em>the</em> fill … <em>the</em> stroke" is what puts all of its fill ops before
/// all of its stroke ops rather than interleaving them per path.
/// </para>
/// <para>
/// <b>Text bodies are not drawn and not reported here.</b> §7 is RE-1162 phase 5's, and
/// <c>F-LAY-textbox</c> with it; a <c>txBox</c> shape's <em>outline</em> is §2–§5's like any other
/// autoshape's and is drawn, which is what §11's "a shape with text is one <c>F-LAY-shape</c> and
/// one <c>F-LAY-textbox</c>" describes — two true sentences about one object.
/// </para>
/// <para>
/// <b>Gradient fills are an interim.</b> §4 bands a gradient into ≤ 32 strips and RE-1162 phase 4b
/// is the child that builds the banding helper; until it lands, a gradient is drawn by FS-01 §6.5's
/// own M1 cell rule — the interpolation of the stops around position 0.5 — which is a rule this
/// engine already states rather than a second one invented here. The occurrence says so and W4202
/// carries the strip count, which is one.
/// </para>
/// <para>
/// Pure over (frame, rectangle): no clock, no culture, no randomness (FS-00 §3 R4), and every angle
/// goes through <see cref="DegreeTrig"/> by way of <see cref="ShapeTransform"/> (FS-19 §2.3 rule 8).
/// </para>
/// </remarks>
internal sealed class ShapeFramePainter
{
    /// <summary>§5's default width where an <c>a:ln</c> states no <c>@w</c>: 9525 EMU, measured.</summary>
    private const double DefaultLineWidthEmu = 9525.0;

    /// <summary>FS-00 §6's EMU per point.</summary>
    private const double EmuPerPoint = 12700.0;

    /// <summary>A <c>a:custDash</c> stop's unit: thousandths of a percent of the line width.</summary>
    private const double DashPercentScale = 100000.0;

    /// <summary>Where FS-01 §6.5's M1 gradient rule samples, in a stop's own thousandths of a percent.</summary>
    private const double GradientMidpoint = 50000.0;

    /// <summary>Sixty-thousandths of a degree in a quarter turn — §3's OPEN-2 test.</summary>
    private const int QuarterTurn = 5400000;

    private readonly ReportBuilder _report;
    private readonly DrawingFrame _frame;
    private readonly ReportLocation _where;
    private readonly ImmutableArray<ShapePaintOp>.Builder _ops =
        ImmutableArray.CreateBuilder<ShapePaintOp>();

    private FeatureStatus _status = FeatureStatus.Rendered;
    private Rule _rule = Rule.None;

    private ShapeFramePainter(ReportBuilder report, DrawingFrame frame, ReportLocation where)
    {
        _report = report;
        _frame = frame;
        _where = where;
    }

    /// <summary>
    /// The rules whose firing this frame's <c>detail</c> names, in the order the <c>detail</c>
    /// prefers them.
    /// </summary>
    /// <remarks>
    /// <b>One sentence per rule, and the first rule wins.</b> FS-09 §6 keeps the first
    /// <c>detail</c> per (id, status) and aggregates the locations under it, so a stage must not
    /// vary its wording per occurrence — a sentence composed from whichever rules a particular
    /// frame happened to fire would describe that frame and not the entry. Each member below has
    /// one fixed sentence (<see cref="Sentence"/>), a frame takes the lowest-numbered one it fired,
    /// and which frames fired which is in the warnings.
    /// </remarks>
    private enum Rule
    {
        GeometryOther,
        GeometryRefused,
        DegenerateGroup,
        PictureFill,
        Gradient,
        Pattern,
        Arrowhead,
        DashPreset,
        CompoundLine,
        FlipRotation,
        Effects,
        Placeholder,
        ColorTransform,
        Adjust,
        None,
    }

    /// <summary>
    /// Plans one shape, connector or group frame, recording every entry the decision owes.
    /// </summary>
    /// <param name="frame">The frame, as FS-01's drawing reader put it on the model.</param>
    /// <param name="rect">FS-03 §14's <c>frameRect</c> in sheet points, with a positive area.</param>
    /// <param name="where">FS-09 §2's location for the frame (<c>DrawingFrames.Locate</c>).</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>
    /// The plan, or <see langword="null"/> when the frame paints nothing at all — a
    /// <c>@fPrintsWithSheet="0"</c> frame, a group whose child space is degenerate, a shape whose
    /// geometry refused, or one that simply states no fill and no line. A null plan emits no ops
    /// and no <c>save</c>/<c>restore</c> pair; the occurrence is written either way.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal static ShapeFramePlan? Plan(
        DrawingFrame frame,
        IrRect rect,
        ReportLocation where,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(report);

        var painter = new ShapeFramePainter(report, frame, where);
        return painter.Run(rect);
    }

    /// <summary>
    /// Records FS-19 §10.2's two flags and §11's "a frame this module skips entirely" for a frame
    /// nothing will be planned for.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="where">Its location.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="reason">Which of the three cases this is.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// Separate from <see cref="Plan"/> because none of the three has a rectangle to evaluate a
    /// rule against: a hidden frame is not read at all, and the other two have no place on the
    /// sheet to read one in. What they share with a planned frame is that the occurrence is owed —
    /// dropping it would make a hidden shape and an absent one the same answer in the report.
    /// </remarks>
    internal static void Skip(
        DrawingFrame frame,
        ReportLocation where,
        ReportBuilder report,
        ShapeFrameSkip reason)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(report);

        var painter = new ShapeFramePainter(report, frame, where);

        switch (reason)
        {
            case ShapeFrameSkip.Hidden:
                painter.Emit(FeatureStatus.Skipped, where, HiddenDetail);
                break;

            case ShapeFrameSkip.NoRectangle:
                report.Warn(
                    ShapeWarnings.FrameSkipped,
                    ShapeWarnings.Severity(ShapeWarnings.FrameSkipped),
                    [where.ObjectId ?? string.Empty, "its anchor states no rectangle (FS-03 §14)"],
                    where);
                painter.Emit(FeatureStatus.Skipped, where, NoRectangleDetail);
                break;

            case ShapeFrameSkip.NoArea:
            default:
                painter.Emit(FeatureStatus.Skipped, where, NoAreaDetail);
                break;
        }
    }

    /// <summary>Whether this module draws frames of one kind at all.</summary>
    /// <param name="kind">The frame's kind.</param>
    /// <returns><see langword="true"/> for the three kinds FS-19 §9.2 gives this front.</returns>
    /// <remarks>
    /// <c>TextBox</c> is one of them: it is an <c>xdr:sp</c> whose <c>cNvSpPr/@txBox</c> is set
    /// (FS-19 §1), and its geometry, fill and line are §2–§5's exactly as an autoshape's. Only its
    /// <em>body</em> waits for phase 5.
    /// </remarks>
    internal static bool Draws(DrawingFrameKind kind) => kind is DrawingFrameKind.Shape
        or DrawingFrameKind.TextBox
        or DrawingFrameKind.Connector
        or DrawingFrameKind.GroupShape;

    private const string HiddenDetail =
        "§10.2: the frame carries xdr:cNvPr/@hidden, so Excel does not show it and nothing is "
        + "drawn for it. A frame that would not have printed is not a fidelity loss, which is why "
        + "this is skipped rather than unsupported.";

    private const string NoRectangleDetail =
        "§10.1: the frame's anchor states no rectangle this module can resolve (FS-03 §14), so "
        + "there is no place on the sheet to draw it and nothing is drawn.";

    private const string NoAreaDetail =
        "§10.1: the frame's rectangle has no area on one axis — a collapsed row or column, or an "
        + "extent of zero — so it covers no part of any page and nothing is drawn (FS-03 OPEN-49, "
        + "FS-19 OPEN-34).";

    private const string UnprintedDetail =
        "§10.2: the frame carries xdr:clientData/@fPrintsWithSheet=\"0\", so the standard says it "
        + "does not print and not printing it is faithful.";

    /// <summary>Plans the frame's content, whichever of the three kinds it is.</summary>
    private ShapeFramePlan? Run(IrRect rect)
    {
        // §10.2's first row. Faithful rather than a deviation, so the grade stays `rendered` and
        // the detail is the whole of what the report says about it (FS-09 §3: a `rendered` detail
        // is read in diagnose mode).
        if (!_frame.PrintsWithSheet)
        {
            Emit(FeatureStatus.Rendered, _where, UnprintedDetail);
            return null;
        }

        switch (_frame.Content)
        {
            case ShapeContent shape:
                Shape(
                    shape.Geometry,
                    shape.Transform,
                    shape.Fill,
                    shape.Line,
                    shape.Effects,
                    rect,
                    ShapeTransform.Identity,
                    inheritedFill: null,
                    _where);
                break;

            case ConnectorContent connector:
                // §8: "Geometry, fill, line and transform are §2-§5's, unchanged." What makes a
                // connector a connector in this engine is its id, which Emit dispatches on, and its
                // line ends, which §5's table already gives every `a:ln`.
                Shape(
                    connector.Geometry,
                    connector.Transform,
                    connector.Fill,
                    connector.Line,
                    connector.Effects,
                    rect,
                    ShapeTransform.Identity,
                    inheritedFill: null,
                    _where);
                break;

            case GroupContent group:
                Group(group, rect, ShapeTransform.Identity, inheritedFill: null, _where);
                break;

            default:
                // A frame of one of the three kinds whose content the reader did not publish: the
                // markup stated no `xdr:spPr` this module can read. Nothing is drawn and nothing is
                // invented; the occurrence below is what says so.
                break;
        }

        Emit(_status, _where, _rule == Rule.None ? RenderedDetail() : Sentence(_rule));
        return _ops.Count == 0 ? null : new ShapeFramePlan(_ops.ToImmutable());
    }

    /// <summary>
    /// One shape, connector or group member: §2's outline, §4's fill, §5's line and §6's effects,
    /// in that order.
    /// </summary>
    /// <param name="geometry">The <c>a:prstGeom</c> or <c>a:custGeom</c>, or null for neither.</param>
    /// <param name="xfrm">The shape's <c>a:xfrm</c>, read for its flip and rotation only (§3).</param>
    /// <param name="fill">§4's fill, already resolved through the style matrix by the reader.</param>
    /// <param name="line">§5's line, likewise.</param>
    /// <param name="effects">§6's three flags, likewise.</param>
    /// <param name="box">The shape's box in sheet points, before its own flip and rotation.</param>
    /// <param name="outer">The group chain's transform, identity for a top-level frame.</param>
    /// <param name="inheritedFill">The nearest enclosing group's fill, for §4's <c>a:grpFill</c>.</param>
    /// <param name="where">The location this shape's own entries are written at.</param>
    private void Shape(
        ShapeGeometry? geometry,
        ModelShapeTransform? xfrm,
        ShapeFill? fill,
        ShapeLine? line,
        ShapeEffects effects,
        IrRect box,
        ShapeTransform outer,
        ShapeFill? inheritedFill,
        ReportLocation where)
    {
        if (effects.Any)
        {
            // §6: once per frame, not once per effect — one shape losing its shadow and its glow is
            // one deviation with two causes.
            Note(Rule.Effects, FeatureStatus.Approximated);
            Warn(ShapeWarnings.EffectsNotRendered, [], where);
        }

        ShapeTransform place = Place(box, xfrm, outer, where);

        if (!Outline(geometry, box, out ImmutableArray<ShapeSubpath> local, where))
        {
            return;
        }

        ImmutableArray<ShapeSubpath> subpaths = PathTransform.Apply(local, place);

        uint? paint = Fill(fill, inheritedFill, where);
        if (paint is uint rgba)
        {
            foreach (ShapeSubpath subpath in subpaths)
            {
                // §2.1's fill-mode rule: `none` contributes nothing to the fill, `norm` takes the
                // shape's own colour, and the four shading modes modulate it per sRGB channel.
                if (subpath.Fill != GeometryPathFill.None)
                {
                    _ops.Add(new ShapeFillOp(
                        subpath.Segments,
                        ShapeStyleTables.Shaded(new Rgba(rgba), subpath.Fill).Value));
                }
            }
        }

        if (Stroke(line, where) is not ShapeStrokeStyle stroke)
        {
            return;
        }

        int ends = EndsOn(subpaths);
        for (int at = 0; at < subpaths.Length; at++)
        {
            if (subpaths[at].Stroke)
            {
                _ops.Add(new ShapeStrokeOp(subpaths[at].Segments, stroke, at == ends));
            }
        }

        // §5.2's deviation, once, and after the outline is known — because which arm it reports
        // depends on whether the outline gave the ends a run to sit on.
        Ends(stroke.Head, stroke.Tail, ends >= 0, where);
    }

    /// <summary>§9's group: the child-space mapping, then the members in document order.</summary>
    private void Group(
        GroupContent group,
        IrRect box,
        ShapeTransform outer,
        ShapeFill? inheritedFill,
        ReportLocation where)
    {
        if (group.Effects.Any)
        {
            Note(Rule.Effects, FeatureStatus.Approximated);
            Warn(ShapeWarnings.EffectsNotRendered, [], where);
        }

        // §9.1's mapping is stated over `a:chOff`/`a:chExt`; a group that states neither is read at
        // the identity, which is the mapping its own box already is.
        IrRect child = Child(group.Transform, box);

        if (!ShapeTransform.TryChildSpace(child, box, out ShapeTransform toGroup))
        {
            // §9.1: "A `chExt` of zero on either axis makes the mapping undefined; the group and
            // its members are not drawn and the frame records `skipped` with W4211."
            Note(Rule.DegenerateGroup, FeatureStatus.Skipped);
            Warn(
                ShapeWarnings.FrameSkipped,
                [where.ObjectId ?? string.Empty, "its a:chExt has no extent on one axis, so §9.1's child-space mapping is undefined"],
                where);
            return;
        }

        // §9.1 → §3: the group's own flip and rotation apply about its box's centre, on top of
        // whatever chain the group itself sits in, and the composition is recursive. The child-space
        // mapping is NOT folded in here: it is spent on each member's own box (<see cref="Box"/>),
        // which is then already in this space, and folding it in as well would scale every member
        // twice.
        var turned = ShapeTransform.Compose(outer, Turn(group.Transform, box, where));

        ShapeFill? groupFill = Inherited(group.Fill, inheritedFill);

        foreach (GroupMember member in group.Members)
        {
            Member(member, turned, toGroup, groupFill, where);
        }
    }

    /// <summary>One member of a group, in the group's own child space.</summary>
    private void Member(
        GroupMember member,
        ShapeTransform turned,
        ShapeTransform toGroup,
        ShapeFill? groupFill,
        ReportLocation groupWhere)
    {
        ReportLocation where = member.Name is null
            ? groupWhere
            : new ReportLocation(groupWhere.Sheet, groupWhere.Ref, member.Name);

        if (member.Hidden)
        {
            // §3's closing rule, which extends FS-03 OPEN-50 from a top-level frame to a nested
            // one. It is its own occurrence because its objectId is the member's, so the report
            // names the thing that was not drawn rather than the group that held it.
            Emit(FeatureStatus.Skipped, where, HiddenMemberDetail);
            return;
        }

        ModelShapeTransform? xfrm = member.Content switch
        {
            ShapeContent shape => shape.Transform,
            ConnectorContent connector => connector.Transform,
            GroupContent group => group.Transform,
            _ => null,
        };

        if (Box(xfrm, toGroup) is not IrRect box)
        {
            // §9.1's mapping is stated over the member's own `a:off`/`a:ext`; a member that states
            // neither states no box in child space, and this module invents none for it.
            Warn(
                ShapeWarnings.FrameSkipped,
                [where.ObjectId ?? string.Empty, "it states no a:xfrm/a:off and a:ext, so §9.1 gives it no box in the group's child space"],
                where);
            Emit(FeatureStatus.Skipped, where, NoMemberBoxDetail);
            return;
        }

        switch (member.Content)
        {
            case ShapeContent shape:
                Shape(
                    shape.Geometry,
                    shape.Transform,
                    shape.Fill,
                    shape.Line,
                    shape.Effects,
                    box,
                    turned,
                    groupFill,
                    where);
                break;

            case ConnectorContent connector:
                Shape(
                    connector.Geometry,
                    connector.Transform,
                    connector.Fill,
                    connector.Line,
                    connector.Effects,
                    box,
                    turned,
                    groupFill,
                    where);
                break;

            case GroupContent nested:
                Nested(nested, box, turned, groupFill, where);
                break;

            default:
                // A picture, a chart or a content part inside a group: another module's, and
                // FS-19's scope table says so. Nothing is drawn and nothing is reported here.
                break;
        }
    }

    private const string HiddenMemberDetail =
        "§3: a member of a group carrying xdr:cNvPr/@hidden is not drawn, which extends FS-03 "
        + "OPEN-50's reading from a top-level frame to a nested one.";

    private const string NoMemberBoxDetail =
        "§9.1: the member states no a:xfrm/a:off and a:ext, so the group's child-space mapping "
        + "gives it no box and nothing is drawn for it.";

    /// <summary>§2's outline for one shape, in its own box.</summary>
    /// <returns><see langword="false"/> when nothing is drawn in the outline.</returns>
    private bool Outline(
        ShapeGeometry? geometry,
        IrRect box,
        out ImmutableArray<ShapeSubpath> subpaths,
        ReportLocation where)
    {
        subpaths = [];

        switch (geometry)
        {
            case ShapeGeometry.Preset preset:
                if (ShapeOutline.TryBuildPreset(
                    preset.Name,
                    box.W,
                    box.H,
                    Adjusts(preset.Adjustments),
                    out subpaths,
                    out GeometryRefusal? refusal))
                {
                    return true;
                }

                if (refusal is null)
                {
                    // §2.1's second arm: the preset is outside the tier-1 table. Its own row is the
                    // honest flag, and the frame's text body still draws (§7, phase 5's).
                    Note(Rule.GeometryOther, FeatureStatus.Unsupported);
                    Warn(ShapeWarnings.PresetNotImplemented, [preset.Name], where);
                    EmitGeometryOther(where, preset.Name);
                    return false;
                }

                Refused(refusal, where);
                return false;

            case ShapeGeometry.Custom custom:
                if (ShapeOutline.TryBuild(
                    Definition(custom),
                    box.W,
                    box.H,
                    Adjusts(custom.Adjustments),
                    out subpaths,
                    out GeometryRefusal? custRefusal))
                {
                    return true;
                }

                Refused(custRefusal, where);
                return false;

            default:
                // §1: a shape that states no geometry element. `CT_ShapeProperties` admits one,
                // the schema makes the geometry optional, and there is no outline to draw — which
                // is not a deviation, because nothing was stated to deviate from.
                return false;
        }
    }

    /// <summary>§2.3 rule 7: the geometry refused, so nothing is drawn in the outline.</summary>
    private void Refused(GeometryRefusal? refusal, ReportLocation where)
    {
        Note(Rule.GeometryRefused, FeatureStatus.Unsupported);
        Warn(
            ShapeWarnings.GeometryNotEvaluable,
            [where.ObjectId ?? string.Empty, refusal?.Detail ?? "the geometry could not be evaluated"],
            where);
    }

    /// <summary>§4's table: the colour one fill element paints, or null for nothing painted.</summary>
    private uint? Fill(ShapeFill? fill, ShapeFill? inherited, ReportLocation where)
    {
        switch (fill)
        {
            case null:
            case ShapeFill.NoFill:
                // §4's first row, and its last one where the style matrix resolved to nothing. Both
                // paint nothing and neither is a deviation.
                return null;

            case ShapeFill.Solid solid:
                return Colour(solid.Color, where);

            case ShapeFill.Gradient gradient:
                Note(Rule.Gradient, FeatureStatus.Approximated);
                Warn(ShapeWarnings.GradientBanded, [1], where);
                return Colour(Midpoint(gradient.Stops), where);

            case ShapeFill.Pattern pattern:
                return Blend(pattern, where);

            case ShapeFill.Blip:
                // §4: nothing at M1. The `image` op arrives with RE-1161's picture pipeline, which
                // is the front that decodes a blip at all; until then the shape is drawn without it
                // and W4204 (warn) says so.
                Note(Rule.PictureFill, FeatureStatus.Approximated);
                Warn(ShapeWarnings.PictureFillNotRendered, [], where);
                return null;

            case ShapeFill.Group:
                // §4's `a:grpFill` row, resolved by this same table. A `a:grpFill` with no
                // enclosing group is no fill (§9.1), which is what a null `inherited` is.
                return inherited is null or ShapeFill.Group ? null : Fill(inherited, inherited: null, where);

            default:
                return null;
        }
    }

    /// <summary>§4.1's blend: <c>out = fg×c + bg×(1−c)</c> per sRGB channel.</summary>
    private uint? Blend(ShapeFill.Pattern pattern, ReportLocation where)
    {
        if (!ShapeStyleTables.TryCoverage(pattern.Preset, out double coverage))
        {
            // A `@prst` outside `ST_PresetPatternVal`, or none at all. §4.1 measured the fifty-four
            // the type admits and states no rule for a value it does not hold, so the foreground is
            // painted flat and the deviation is the same one W4203 reports.
            Note(Rule.Pattern, FeatureStatus.Approximated);
            Warn(
                ShapeWarnings.PatternTextureNotDrawn,
                [pattern.Preset ?? string.Empty, ShapeStyleTables.CoverageText(1.0)],
                where);
            return Colour(pattern.Foreground, where);
        }

        Note(Rule.Pattern, FeatureStatus.Approximated);
        Warn(
            ShapeWarnings.PatternTextureNotDrawn,
            [pattern.Preset ?? string.Empty, ShapeStyleTables.CoverageText(coverage)],
            where);

        uint? foreground = Colour(pattern.Foreground, where);
        uint? background = Colour(pattern.Background, where);

        if (foreground is not uint fg)
        {
            return background;
        }

        if (background is not uint bg)
        {
            return fg;
        }

        var front = new Rgba(fg);
        var back = new Rgba(bg);

        return new Rgba(
            ((uint)Mix(front.R, back.R, coverage) << 24)
            | ((uint)Mix(front.G, back.G, coverage) << 16)
            | ((uint)Mix(front.B, back.B, coverage) << 8)
            | Mix(front.A, back.A, coverage)).Value;
    }

    private static byte Mix(byte foreground, byte background, double coverage) => (byte)Math.Clamp(
        Math.Round((foreground * coverage) + (background * (1.0 - coverage)), MidpointRounding.AwayFromZero),
        0.0,
        255.0);

    /// <summary>
    /// FS-01 §6.5's M1 gradient rule: the stops interpolated around position 0.5.
    /// </summary>
    /// <remarks>
    /// <b>The one rule this engine already states</b>, reached here rather than a second one
    /// invented for shapes: §4 bands a shape's gradient into ≤ 32 strips and RE-1162 phase 4b is
    /// the child that writes the banding helper, so until it lands a shape's gradient takes the
    /// cell rule and the occurrence says which rule it took.
    /// </remarks>
    private static ShapeColor? Midpoint(IReadOnlyList<GradientStopEntry> stops)
    {
        GradientStopEntry? below = null;
        GradientStopEntry? above = null;

        foreach (GradientStopEntry stop in stops)
        {
            if (stop.Color is null)
            {
                continue;
            }

            if (stop.Position <= GradientMidpoint && (below is null || stop.Position >= below.Value.Position))
            {
                below = stop;
            }

            if (stop.Position >= GradientMidpoint && (above is null || stop.Position < above.Value.Position))
            {
                above = stop;
            }
        }

        if (below is not GradientStopEntry low)
        {
            return above?.Color;
        }

        if (above is not GradientStopEntry high || high.Position == low.Position)
        {
            return low.Color;
        }

        double t = (GradientMidpoint - low.Position) / (double)(high.Position - low.Position);
        var first = new Rgba(low.Color!.Color.Value);
        var second = new Rgba(high.Color!.Color.Value);

        return ShapeColor.Of(new Rgba(
            ((uint)Mix(second.R, first.R, t) << 24)
            | ((uint)Mix(second.G, first.G, t) << 16)
            | ((uint)Mix(second.B, first.B, t) << 8)
            | Mix(second.A, first.A, t)));
    }

    /// <summary>One resolved colour, and the transforms FS-01 §6.7.2 could not apply to it.</summary>
    private uint? Colour(ShapeColor? colour, ReportLocation where)
    {
        if (colour is null)
        {
            return null;
        }

        if (colour.IsPlaceholder)
        {
            // A `phClr` reaches a frame's own model only when the style reference that brought the
            // template in stated no colour of its own, and `ShapeColor` keeps the placeholder
            // rather than resolving it so that "the reference stated no colour" stays tellable from
            // "the reference stated black" — `Rgba.Black` is its carrier value and not a reading.
            // So the element names no colour, and a fill element that names none contributes none,
            // which is the disposition `DrawingMlReader` already takes for a colour it cannot
            // resolve. Painting the carrier would put a black shape on the page out of a value
            // nothing measured.
            Note(Rule.Placeholder, FeatureStatus.Approximated);
            return null;
        }

        if (colour.DroppedTransforms.Count > 0)
        {
            // FS-00 §3 R2: the reader paints nothing, so the transform it could not apply is
            // reported by the stage that spends the colour. There is no W42xx row for it — FS-19 §4
            // gives the solid row no code — and the occurrence is where the report states it.
            Note(Rule.ColorTransform, FeatureStatus.Approximated);
        }

        return colour.Color.Value;
    }

    /// <summary>§5's table: the stroke an <c>a:ln</c> states, or null for no stroke.</summary>
    private ShapeStrokeStyle? Stroke(ShapeLine? line, ReportLocation where)
    {
        // §5's fourth row: "`a:ln` absent and `lnRef/@idx` 0 or absent - no line", and its fifth:
        // "`a:noFill` inside `a:ln`, or an `a:ln` with no fill child at all - no stroke, whatever
        // `@w` says". Both are measured and both are this branch.
        if (line is null || line.Fill is null or ShapeFill.NoFill)
        {
            return null;
        }

        if (Fill(line.Fill, inherited: null, where) is not uint rgba)
        {
            return null;
        }

        double widthPt = (line.Width ?? DefaultLineWidthEmu) / EmuPerPoint;
        if (!double.IsFinite(widthPt) || widthPt < 0.0)
        {
            return null;
        }

        if (line.Compound is not null and not LineCompound.SingleLine || line.Alignment == LineAlignment.Inset)
        {
            // §5's `@cmpd` / `@algn` row: one centred stroke at the stated width. The two share a
            // code and a sentence because they share an answer.
            Note(Rule.CompoundLine, FeatureStatus.Approximated);
            Warn(
                ShapeWarnings.LineApproximated,
                [where.ObjectId ?? string.Empty, "@cmpd or @algn=\"in\" drawn as one centred stroke at the stated width (FS-19 §5)"],
                where);
        }

        return new ShapeStrokeStyle(
            rgba,
            widthPt,
            Dash(line.Dash, widthPt, where),
            Cap(line.Cap),
            Join(line.Join),
            End(line.Head),
            End(line.Tail));
    }

    /// <summary>§5.1's array in sheet points, or empty for a continuous stroke.</summary>
    private ImmutableArray<double> Dash(LineDash? dash, double widthPt, ReportLocation where)
    {
        switch (dash)
        {
            case LineDash.Preset preset when ShapeStyleTables.TryDash(preset.Value, out ImmutableArray<double> multiples):
                if (multiples.IsEmpty)
                {
                    // §5.1's own row for `solid`: "no dash - the stroke is continuous, and no `d`
                    // is emitted". That is exactly what is drawn, so nothing is approximated and
                    // W4206 is not raised: its template says the stroke was "drawn with its
                    // measured array", and a template naming an array for a preset whose measured
                    // array is empty is the false sentence FS-19's Warning-codes section forbids.
                    return [];
                }

                Note(Rule.DashPreset, FeatureStatus.Approximated);
                Warn(ShapeWarnings.DashPhaseNotDerived, [preset.Value], where);
                return Multiplied(multiples, widthPt);

            case LineDash.Preset other:
                // A `@val` outside `ST_PresetLineDashVal`. §5.1 measured the eleven the type admits
                // and states no array for a twelfth, so the stroke is continuous and the code says
                // the preset was not drawn from an array.
                Note(Rule.DashPreset, FeatureStatus.Approximated);
                Warn(ShapeWarnings.DashPhaseNotDerived, [other.Value], where);
                return [];

            case LineDash.Custom custom:
                // §5's exact row: `ds/@d` and `@sp` are thousandths of a percent of the width.
                return Custom(custom.Stops, widthPt);

            default:
                return [];
        }
    }

    private static ImmutableArray<double> Multiplied(ImmutableArray<double> multiples, double widthPt)
    {
        ImmutableArray<double>.Builder scaled = ImmutableArray.CreateBuilder<double>(multiples.Length);
        foreach (double multiple in multiples)
        {
            scaled.Add(multiple * widthPt);
        }

        return scaled.MoveToImmutable();
    }

    private static ImmutableArray<double> Custom(IReadOnlyList<DashStop> stops, double widthPt)
    {
        if (stops.Count == 0)
        {
            return [];
        }

        ImmutableArray<double>.Builder built = ImmutableArray.CreateBuilder<double>(stops.Count * 2);
        foreach (DashStop stop in stops)
        {
            built.Add(stop.Dash / DashPercentScale * widthPt);
            built.Add(stop.Space / DashPercentScale * widthPt);
        }

        return built.MoveToImmutable();
    }

    /// <summary>§5.2's line end, or null where the file states none or states <c>none</c>.</summary>
    private static ShapeArrowhead? End(LineEnd? end)
    {
        if (end is not LineEnd stated || stated.Type == LineEndType.None)
        {
            return null;
        }

        ArrowheadType type = stated.Type switch
        {
            LineEndType.Triangle => ArrowheadType.Triangle,
            LineEndType.Stealth => ArrowheadType.Stealth,
            LineEndType.Diamond => ArrowheadType.Diamond,
            LineEndType.Oval => ArrowheadType.Oval,
            _ => ArrowheadType.Arrow,
        };

        return new ShapeArrowhead(type, Size(stated.Width), Size(stated.Length));
    }

    /// <summary>§5.2's deviation for one frame's line ends — <b>once</b>, however many it states.</summary>
    /// <remarks>
    /// <b>Per frame, which is the cadence FS-19's table states for W4207</b> and the one §6 argues for
    /// its own code: one shape losing the shape of both its heads is one deviation with two causes.
    /// §5.2's closing paragraph splits the <em>arm</em> into the detail rather than into a second
    /// code — what is approximated is the head's outline for the four types it fits with residual
    /// zero, and the outline <em>and</em> the size for <c>arrow</c>, which it deliberately gives no
    /// rule — so a frame whose two ends reach different arms carries both sentences and names both
    /// types, and one whose ends agree carries one of each.
    /// </remarks>
    private void Ends(ShapeArrowhead? head, ShapeArrowhead? tail, bool drawn, ReportLocation where)
    {
        if (head is null && tail is null)
        {
            return;
        }

        List<string> types = [];
        List<string> arms = [];

        foreach (ShapeArrowhead end in new[] { head, tail }.OfType<ShapeArrowhead>())
        {
            string name = Name(end.Type);
            if (!types.Contains(name, StringComparer.Ordinal))
            {
                types.Add(name);
            }

            // §5.2 sizes a head and §5.3 shapes it; neither states which run of a multi-run outline
            // carries the ends, and FS-19 OPEN-36 is the row — so an outline that gives them no
            // single open run draws no head, and this is the arm that says so. A closed outline
            // reaches it too, for the plainer reason that it has no end.
            string arm = !drawn
                ? "no head drawn: the outline states no single open run for it to sit on (FS-19 OPEN-36)"
                : end.Type == ArrowheadType.Arrow
                    ? "outline and size drawn at the closed heads' multiples; §5.2 fits no rule for this type"
                    : "outline drawn from §5.3's table at §5.2's measured size";
            if (!arms.Contains(arm, StringComparer.Ordinal))
            {
                arms.Add(arm);
            }
        }

        Note(Rule.Arrowhead, FeatureStatus.Approximated);
        Warn(
            ShapeWarnings.ArrowheadApproximated,
            [string.Join(" and ", types), string.Join("; ", arms)],
            where);
    }

    private static ArrowheadSize Size(LineEndSize? size) => size switch
    {
        LineEndSize.Small => ArrowheadSize.Small,
        LineEndSize.Large => ArrowheadSize.Large,

        // `@w` and `@len` default to `med` (ECMA-376 Part 1 §20.1.10.34/§20.1.10.33's own
        // ST_LineEndWidth / ST_LineEndLength), which is also the middle of §5.2's k(sm, med, lg).
        _ => ArrowheadSize.Medium,
    };

    private static string Name(ArrowheadType type) => type switch
    {
        ArrowheadType.Triangle => "triangle",
        ArrowheadType.Stealth => "stealth",
        ArrowheadType.Diamond => "diamond",
        ArrowheadType.Oval => "oval",
        ArrowheadType.Arrow => "arrow",
        _ => "none",
    };

    private static IrLineCap Cap(LineCap? cap) => cap switch
    {
        LineCap.Round => IrLineCap.Round,
        LineCap.Square => IrLineCap.Square,

        // `flat`, and the absent case: `@cap` defaults to `flat` (ECMA-376 Part 1 §20.1.10.31's
        // ST_LineCap), which is FS-19 §5's `butt`.
        _ => IrLineCap.Butt,
    };

    private static IrLineJoin Join(LineJoinKind? join) => join switch
    {
        LineJoinKind.Round => IrLineJoin.Round,
        LineJoinKind.Bevel => IrLineJoin.Bevel,

        // `a:miter`, and the absent case. §5 maps the three elements and states nothing for a line
        // that names none of them; what is emitted then is the op's own default, which FS-08 §3.1
        // makes `miter`. Its `@lim` is read and dropped either way (§5 rule 1).
        _ => IrLineJoin.Miter,
    };

    /// <summary>§3's flip and rotation for one shape, composed onto the chain it sits in.</summary>
    private ShapeTransform Place(
        IrRect box,
        ModelShapeTransform? xfrm,
        ShapeTransform outer,
        ReportLocation where)
    {
        bool flipH = xfrm?.FlipHorizontal ?? false;
        bool flipV = xfrm?.FlipVertical ?? false;
        double rotation = xfrm?.Rotation ?? 0;

        Composition(flipH, flipV, rotation, where);

        // §3: "the anchor places the frame in BOTH origin and extent" (OPEN-1, measured), so a
        // top-level frame's own `a:off`/`a:ext` are not read here — only its flip and its rotation.
        return ShapeTransform.Compose(outer, ShapeTransform.ForFrame(box, flipH, flipV, rotation));
    }

    /// <summary>§3's flip and rotation for a group, about the group box's centre.</summary>
    private ShapeTransform Turn(ModelShapeTransform? xfrm, IrRect box, ReportLocation where)
    {
        bool flipH = xfrm?.FlipHorizontal ?? false;
        bool flipV = xfrm?.FlipVertical ?? false;
        double rotation = xfrm?.Rotation ?? 0;

        Composition(flipH, flipV, rotation, where);

        // Flip, then rotate — §3's measured order, stated for a shape and applied to a group by
        // §9.1's "the group's own `@flipH`, `@flipV` and `@rot` apply about the group box's centre
        // (§3)".
        return ShapeTransform.Compose(
            ShapeTransform.Rotate(rotation, box),
            ShapeTransform.Flip(flipH, flipV, box));
    }

    /// <summary>§3's OPEN-2: a flip composed with a rotation that is not a multiple of 90°.</summary>
    private void Composition(bool flipH, bool flipV, double rotation, ReportLocation where)
    {
        if ((!flipH && !flipV) || rotation == 0.0 || rotation % QuarterTurn == 0.0)
        {
            return;
        }

        Note(Rule.FlipRotation, FeatureStatus.Approximated);
        Warn(
            ShapeWarnings.TransformApproximated,
            [where.ObjectId ?? string.Empty, "a flip composed with a rotation that is not a multiple of 90°; §3 measures the order only for multiples of 90° (FS-19 OPEN-2)"],
            where);
    }

    /// <summary>§9.1's child-space rectangle — <c>a:chOff</c> and <c>a:chExt</c>, in EMU.</summary>
    private static IrRect Child(ModelShapeTransform? xfrm, IrRect box)
    {
        if (xfrm?.ChildOffset is not EmuVector offset || xfrm.ChildExtent is not EmuVector extent)
        {
            // A group that states no child space is read at the identity: its members' coordinates
            // are the group box's own. That is the only mapping available from what the file states
            // and is the one the census says is never reached — one `a:chOff` per `xdr:grpSp`, 212
            // against 212.
            return box;
        }

        return new IrRect(offset.XEmu, offset.YEmu, extent.XEmu, extent.YEmu);
    }

    /// <summary>One member's box in group space: its <c>a:off</c>/<c>a:ext</c> through §9.1's map.</summary>
    private static IrRect? Box(ModelShapeTransform? xfrm, ShapeTransform toGroup)
    {
        if (xfrm?.Offset is not EmuVector offset || xfrm.Extent is not EmuVector extent)
        {
            return null;
        }

        (double x, double y) = toGroup.Apply(offset.XEmu, offset.YEmu);
        (double right, double bottom) = toGroup.Apply(offset.XEmu + extent.XEmu, offset.YEmu + extent.YEmu);

        return new IrRect(Math.Min(x, right), Math.Min(y, bottom), Math.Abs(right - x), Math.Abs(bottom - y));
    }

    /// <summary>
    /// §9.1's recursion, and §11's "once per <c>grpSp</c>, nested ones included": a nested group is
    /// its own occurrence under its own <c>objectId</c>, graded by its own subtree.
    /// </summary>
    /// <remarks>
    /// The grade is saved and restored around the walk so the nested group is graded by what
    /// <em>it</em> holds rather than by whatever a sibling before it fired — and is then merged back,
    /// because FS-19's scope table counts a member's fill or line deviation against the frame's id
    /// and the outer group is that frame.
    /// </remarks>
    private void Nested(
        GroupContent nested,
        IrRect box,
        ShapeTransform turned,
        ShapeFill? groupFill,
        ReportLocation where)
    {
        (FeatureStatus outerStatus, Rule outerRule) = (_status, _rule);
        (_status, _rule) = (FeatureStatus.Rendered, Rule.None);

        Group(nested, box, turned, groupFill, where);

        (FeatureStatus innerStatus, Rule innerRule) = (_status, _rule);
        Emit(innerStatus, where, innerRule == Rule.None ? RenderedDetail() : Sentence(innerRule));

        (_status, _rule) = (outerStatus, outerRule);

        // §9.1's degenerate child space is the nested group's own answer and not its parent's: the
        // parent still draws its other members, so merging a `skipped` upward would report a group
        // that is on the page as one this module left off it. Every other grade does merge, which
        // is the scope table's "a deviation is counted against the frame's id".
        if (innerStatus != FeatureStatus.Skipped)
        {
            Note(innerRule, innerStatus);
        }
    }

    /// <summary>§9.1's <c>a:grpFill</c> chain: the nearest enclosing group's fill.</summary>
    private static ShapeFill? Inherited(ShapeFill? own, ShapeFill? outer) => own switch
    {
        null or ShapeFill.Group => outer,
        _ => own,
    };

    /// <summary>
    /// Which subpath §5.2's line ends sit on, or −1 when the outline states no single open run.
    /// </summary>
    /// <remarks>
    /// FS-19 §5.2 and §5.3 are stated over "the line end" and "the path tangent at that end", and
    /// every preset a connector or a <c>line</c> shape can carry has exactly one path with one open
    /// run — so on every shape the standard puts a head on, this is that run. A <c>custGeom</c> with
    /// several stroked open runs is the case the sections do not reach and <b>OPEN-36</b> is the
    /// row; the head is not drawn and W4207 reports it.
    /// </remarks>
    private static int EndsOn(ImmutableArray<ShapeSubpath> subpaths)
    {
        int found = -1;
        for (int at = 0; at < subpaths.Length; at++)
        {
            if (!subpaths[at].Stroke || !IsOpen(subpaths[at].Segments))
            {
                continue;
            }

            if (found >= 0)
            {
                return -1;
            }

            found = at;
        }

        return found;
    }

    /// <summary>Whether a subpath has two ends — one run, not closed.</summary>
    private static bool IsOpen(ImmutableArray<IrPathSeg> segments)
    {
        if (segments.IsDefaultOrEmpty)
        {
            return false;
        }

        int moves = 0;
        foreach (IrPathSeg segment in segments)
        {
            if (segment.Cmd == 'Z')
            {
                return false;
            }

            if (segment.Cmd == 'M')
            {
                moves++;
            }
        }

        return moves == 1 && segments.Length > 1;
    }

    /// <summary>§2.3 rule 2's <c>a:avLst</c> overrides, by name.</summary>
    /// <remarks>
    /// An <c>a:gd</c> in an <c>a:avLst</c> states a literal — <c>fmla="val N"</c> — in the
    /// standard's own definitions and in every producer the census met, and
    /// <see cref="GeometryGuideEvaluator"/> takes the overrides as numbers for that reason. A
    /// formula that is not a literal states an adjust value this seam cannot carry: the preset's own
    /// default stands, and the occurrence records that a stated value was not applied.
    /// </remarks>
    private Dictionary<string, double>? Adjusts(IReadOnlyList<GeometryGuide> adjustments)
    {
        if (adjustments.Count == 0)
        {
            return null;
        }

        Dictionary<string, double>? values = null;
        foreach (GeometryGuide adjust in adjustments)
        {
            if (Literal(adjust.Formula) is double value)
            {
                (values ??= new Dictionary<string, double>(StringComparer.Ordinal))[adjust.Name] = value;
                continue;
            }

            // No W42xx row: FS-19's Warning-codes table states none for an adjust value, and one
            // minted here would be a row this document does not carry. The occurrence is where
            // FS-00 §3 R2 puts the deviation, and its detail names the rule.
            Note(Rule.Adjust, FeatureStatus.Approximated);
        }

        return values;
    }

    /// <summary><c>val N</c>, or null for any other formula.</summary>
    private static double? Literal(string formula)
    {
        const string valuePrefix = "val ";
        return formula.StartsWith(valuePrefix, StringComparison.Ordinal)
            && double.TryParse(
                formula.AsSpan(valuePrefix.Length).Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double value)
            && double.IsFinite(value)
                ? value
                : null;
    }

    /// <summary>§2.3 rule 6's <c>custGeom</c>, adapted onto the geometry engine's own definition.</summary>
    private static PresetGeometryDefinition Definition(ShapeGeometry.Custom custom) =>
        CustomGeometry.ToDefinition(
            [.. custom.Adjustments],
            [.. custom.Guides],
            custom.TextRectangle is GeometryRectangle rect
                ? new GeometryTextRect(rect.Left, rect.Top, rect.Right, rect.Bottom)
                : null,
            [.. custom.Paths.Select(Path)]);

    private static GeometryPath Path(ModelGeometryPath path) => new(
        Extent(path.Width),
        Extent(path.Height),
        path.Fill switch
        {
            PathFillMode.None => GeometryPathFill.None,
            PathFillMode.Lighten => GeometryPathFill.Lighten,
            PathFillMode.LightenLess => GeometryPathFill.LightenLess,
            PathFillMode.Darken => GeometryPathFill.Darken,
            PathFillMode.DarkenLess => GeometryPathFill.DarkenLess,
            _ => GeometryPathFill.Norm,
        },
        path.Stroke,
        path.ExtrusionOk,
        [.. path.Commands.Select(Command)]);

    /// <summary>
    /// A path grid as the geometry engine takes it: zero where the file stated none, or one outside
    /// <see cref="int"/>.
    /// </summary>
    /// <remarks>
    /// Zero is the engine's "no declared grid" (FS-19 <b>OPEN-29</b> — the path is read in the shape
    /// coordinate space), and it is also what a grid too large to be an <c>ST_PositiveCoordinate</c>
    /// in this seam becomes: `@w` is an EMU coordinate and the identity is the reading a path with
    /// no usable grid already has, so nothing new is invented for the overflow.
    /// </remarks>
    private static int Extent(long? value) => value is >= 0 and <= int.MaxValue ? (int)value.Value : 0;

    private static GeometryPathCommand Command(PathCommand command) => new(
        command.Kind switch
        {
            PathCommandKind.MoveTo => GeometryCommand.MoveTo,
            PathCommandKind.LineTo => GeometryCommand.LnTo,
            PathCommandKind.ArcTo => GeometryCommand.ArcTo,
            PathCommandKind.QuadraticBezierTo => GeometryCommand.QuadBezTo,
            PathCommandKind.CubicBezierTo => GeometryCommand.CubicBezTo,
            PathCommandKind.Close => GeometryCommand.Close,

            // A child of `a:path` this reader did not recognise. §2.3 rule 7's "a path this module
            // cannot walk" is the disposition, and `Close` is not it — so the command is passed
            // through as a `MoveTo` with the arguments it has, which the evaluator then refuses for
            // its argument count. Nothing is drawn and W4210 names the frame.
            _ => GeometryCommand.MoveTo,
        },
        [.. command.Arguments]);

    /// <summary>Records one rule firing: the worst status wins, and the first rule names it.</summary>
    private void Note(Rule rule, FeatureStatus status)
    {
        if (rule < _rule)
        {
            _rule = rule;
        }

        // Unsupported outranks approximated outranks rendered; `skipped` is a group whose child
        // space is degenerate, which draws nothing at all and is the strongest statement of the
        // three (FS-19 §11: "a frame this module skips entirely").
        _status = (_status, status) switch
        {
            (FeatureStatus.Skipped, _) or (_, FeatureStatus.Skipped) => FeatureStatus.Skipped,
            (FeatureStatus.Unsupported, _) or (_, FeatureStatus.Unsupported) => FeatureStatus.Unsupported,
            (FeatureStatus.Approximated, _) or (_, FeatureStatus.Approximated) => FeatureStatus.Approximated,
            _ => FeatureStatus.Rendered,
        };
    }

    private static string Sentence(Rule rule) => rule switch
    {
        Rule.GeometryOther =>
            "§2.1: the a:prstGeom/@prst is outside FS-19 §2.2's tier-1 table, so nothing is drawn "
            + "in the outline; the preset is named in W4201 and the frame's text body is unaffected.",
        Rule.GeometryRefused =>
            "§2.3 rule 7: a guide of this shape's geometry could not be evaluated, so the whole "
            + "outline is dropped rather than half of it; W4210 names the rule that refused.",
        Rule.DegenerateGroup =>
            "§9.1: the group's a:chExt has no extent on one axis, so the child-space mapping is "
            + "undefined and neither the group nor its members are drawn.",
        Rule.PictureFill =>
            "§4: a:blipFill is not rendered at M1, so the shape is drawn without its picture fill; "
            + "the image op arrives with RE-1161's picture pipeline.",
        Rule.Gradient =>
            "§4: a:gradFill is drawn as the solid colour FS-01 §6.5's M1 rule takes at position "
            + "0.5; §4's own banding into ≤ 32 strips is RE-1162 phase 4b's.",
        Rule.Pattern =>
            "§4.1: a:pattFill is blended flat at its measured coverage — out = fg×c + bg×(1−c) per "
            + "sRGB channel — so the colour is right and the texture is not drawn.",
        Rule.Arrowhead =>
            "§5.2: the line end is drawn from §5.3's outline table; W4207 carries which of the two "
            + "arms this frame reached.",
        Rule.DashPreset =>
            "§5.1: a:prstDash is drawn with its measured array, and the dash phase and the cap "
            + "interaction the array leaves open are not re-derived.",
        Rule.CompoundLine =>
            "§5: @cmpd other than sng, or @algn=\"in\", is drawn as one centred stroke at the "
            + "stated width.",
        Rule.FlipRotation =>
            "§3: a flip composed with a rotation that is not a multiple of 90° — the order §3 "
            + "measures covers the multiples of 90° and OPEN-2 stays open for the rest.",
        Rule.Effects =>
            "§6: a:effectLst, a:scene3d, a:sp3d and a resolved effectRef are not drawn; the shape "
            + "keeps its fill, its line and its text.",
        Rule.Placeholder =>
            "§4: a style-matrix template's `phClr` was never substituted, because the "
            + "a:fillRef / a:lnRef that brought the template in stated no colour of its own. The "
            + "element names no colour and nothing is painted for it.",
        Rule.ColorTransform =>
            "§4: a colour of this frame carries a child transform FS-01 §6.7.2 gives no formula "
            + "for, so the colour is the one the remaining transforms produced.",
        Rule.Adjust =>
            "§2.3 rule 2: an a:avLst entry states a formula rather than a literal, so the preset's "
            + "own default adjust value is drawn.",
        _ => string.Empty,
    };

    private static string RenderedDetail() =>
        "§2-§5: the frame is drawn from the rules FS-19 states exactly — its geometry, its fill "
        + "and its line, in the rectangle FS-03 §14 resolves its anchor to. Nothing about it is "
        + "approximated, reduced or unsupported.";

    /// <summary>Raises one W42xx row at its own severity, from FS-19's table and never from here.</summary>
    private void Warn(string code, object?[] args, ReportLocation where) =>
        _report.Warn(code, ShapeWarnings.Severity(code), args, where);

    /// <summary>§2.1's second arm as its own registry row.</summary>
    private void EmitGeometryOther(ReportLocation where, string preset) => _report.Add(
        Features.F_LAY_ShapeGeometryOther,
        FeatureStatus.Unsupported,
        where,
        "§2.1: the preset is outside FS-19 §2.2's tier-1 table. Nothing is drawn in its outline "
            + "and W4201 names it; the honest flag is this row's specified behaviour rather than a "
            + $"gap in it. Preset: {preset}.");

    /// <summary>§11's occurrence for this frame, under the id its kind earns.</summary>
    /// <remarks>
    /// The four arms are written out because analyzer RENDLIO003 (FS-00 §9) accepts only a literal
    /// <c>Features.*</c> constant where a feature id is bound — the same reason
    /// <c>Rendlio.Ooxml.DrawingFrames</c> writes its twenty out. What the repetition buys is that a
    /// registry row renamed or removed breaks this file at the next build.
    /// </remarks>
    private void Emit(FeatureStatus status, ReportLocation where, string detail)
    {
        switch (_frame.Kind)
        {
            case DrawingFrameKind.Connector:
                Add(Features.F_LAY_Connector);
                break;

            case DrawingFrameKind.GroupShape:
                Add(Features.F_LAY_GroupShape);
                break;

            case DrawingFrameKind.Shape:
            case DrawingFrameKind.TextBox:
                Add(Features.F_LAY_Shape);
                break;

            default:
                break;
        }

        void Add([FeatureId] string featureId) => _report.Add(featureId, status, where, detail);
    }
}

/// <summary>Why a frame this module would have drawn is not drawn at all (FS-19 §10.2, §11).</summary>
internal enum ShapeFrameSkip
{
    /// <summary><c>xdr:cNvPr/@hidden</c> — FS-03 OPEN-50's reading.</summary>
    Hidden,

    /// <summary>The anchor states no rectangle FS-03 §14 can resolve.</summary>
    NoRectangle,

    /// <summary>The rectangle has no area on one axis, so it covers no part of any page.</summary>
    NoArea,
}
