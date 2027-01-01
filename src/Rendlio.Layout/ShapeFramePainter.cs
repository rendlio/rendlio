using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using ModelGeometryPath = Rendlio.Model.GeometryPath;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout;

/// <summary>
/// FS-19 §2–§7 and §11 for one anchored frame: an <c>xdr:sp</c>, an <c>xdr:cxnSp</c>, an
/// <c>xdr:grpSp</c> or a diagram with a finished drawing turned into the ops FS-03 §12's layer 7
/// paints, and the report entries that decision owes.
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
/// <b>Fill, then line, then text, per shape; shapes in document order.</b> FS-19 §4 precedes §5 and
/// §9.2 puts every frame and every group member in the order the drawing part wrote them, so a
/// group's second member covers its first and a shape's outline sits over its own fill. Within one
/// shape, §2.4's "contributes to <em>the</em> fill … <em>the</em> stroke" is what puts all of its fill
/// ops before all of its stroke ops rather than interleaving them per path, and the shape's text
/// body is drawn on top of both (<see cref="ShapeTextOp"/> says why).
/// </para>
/// <para>
/// <b>Text bodies are drawn here and reported under their own id</b> (RE-1162 phase 5). A shape with
/// text is one <c>F-LAY-shape</c> <em>and</em> one <c>F-LAY-textbox</c> — §11's two true sentences
/// about one object — so a deviation in the body is the second sentence's and never the first's: a
/// justified paragraph does not make an outline <c>approximated</c>. The body is laid out by
/// <see cref="ShapeTextLayout"/> and graded by <see cref="ShapeTextRules"/>; the frame records one
/// <c>F-LAY-textbox</c> however many of its shapes carry a body (§11's "one occurrence per frame per
/// id", §9.3's "a member earns no registry row of its own"), at the worst grade they earn and the
/// first rule that fired, and <b>W4209</b> names each shape whose body a rule approximated.
/// </para>
/// <para>
/// <b>A gradient fill is banded</b> (§4, RE-1162 phase 4b): each filled <c>a:path</c> is cut into
/// <see cref="GradientBands.MaxCount"/> bands of flat colour by <see cref="GradientBands"/> — the
/// helper FS-01 §6.5's M4 cell gradients share — and each band is one <c>fillPath</c> carrying every
/// run of that path clipped to what the band is painted over, itself and an opaque band after it, so
/// a band keeps the path's own nonzero reading (OPEN-32), no page shows between two opaque bands, and a
/// gradient costs at most 64 ops per path. W4202 carries how many bands reached the outline. A
/// gradient <em>line</em> has no region to band and is stroked in one colour (§5, OPEN-40).
/// </para>
/// <para>
/// Pure over (frame, rectangle): no clock, no culture, no randomness (FS-00 §3 R4), and every angle
/// goes through <see cref="DegreeTrig"/> by way of <see cref="ShapeTransform"/> (FS-19 §2.3 rule 8).
/// </para>
/// </remarks>
internal sealed partial class ShapeFramePainter
{
    /// <summary>§5's default width where an <c>a:ln</c> states no <c>@w</c>: 9525 EMU, measured.</summary>
    private const double DefaultLineWidthEmu = 9525.0;

    /// <summary>What Excel draws a line of <c>w="0"</c> at: 0.14 pt (§5, measured).</summary>
    private const double HairlinePt = 0.14;

    /// <summary>FS-00 §6's EMU per point.</summary>
    private const double EmuPerPoint = 12700.0;

    /// <summary>A <c>a:custDash</c> stop's unit: thousandths of a percent of the line width.</summary>
    private const double DashPercentScale = 100000.0;

    /// <summary>
    /// How far a diagram's shapes may reach out of its frame, as a share of the frame's side, before the
    /// drawing counts as one made for another size (§9.4). Of Excel's 176 layouts none reaches a tenth.
    /// </summary>
    private const double DiagramSlack = 0.15;

    /// <summary>
    /// Between these two a diagram's drawing was made for this very frame: what a frame prints larger or
    /// smaller than it stands on the screen, at any width of the columns under it (§9.4).
    /// </summary>
    private const double LeastDiagramScale = 0.94;

    /// <inheritdoc cref="LeastDiagramScale"/>
    private const double MostDiagramScale = 1.08;

    private readonly ReportBuilder _report;
    private readonly DrawingFrame _frame;
    private readonly ReportLocation _where;

    /// <summary>
    /// §7's layout, or <see langword="null"/> for <see cref="Grade"/> — a diagnose grades a body from
    /// its markup and lays none of it out.
    /// </summary>
    private readonly ShapeTextLayout? _text;

    private readonly ImmutableArray<ShapePaintOp>.Builder _ops =
        ImmutableArray.CreateBuilder<ShapePaintOp>();

    /// <summary>The W42xx rows FS-19's table marks <em>per frame</em> that this frame has raised.</summary>
    private readonly HashSet<string> _raised = new(StringComparer.Ordinal);

    /// <summary>
    /// The (shape, rule) pairs a W4209 has been raised for — one row per sentence per object, the
    /// cadence FS-19's Warning-codes section gives a row that states none.
    /// </summary>
    private readonly HashSet<(string? ObjectId, ShapeTextRule Rule)> _textWarned = [];

    private FeatureStatus _status = FeatureStatus.Rendered;
    private Rule _rule = Rule.None;

    /// <summary>The first preset §2.1's second arm refused anywhere in this frame, or null.</summary>
    /// <remarks>Held rather than emitted, for the reason <see cref="EmitGeometryOther"/> gives.</remarks>
    private string? _geometryOther;

    /// <summary>Whether the walk reached a text body that draws — §11's <c>F-LAY-textbox</c> is then owed.</summary>
    private bool _textReached;

    private FeatureStatus _textStatus = FeatureStatus.Rendered;
    private ShapeTextRule _textRule = ShapeTextRule.None;

    /// <summary>How many of this frame's text runs §7.5 emitted as outlines — W4208's share.</summary>
    private int _outlinedRuns;

    /// <summary>
    /// Where the pictures standing in a group get their payloads, or <see langword="null"/> for a frame
    /// that is skipped before its members are asked about.
    /// </summary>
    private readonly PictureSources? _pictures;

    /// <summary>Who draws the charts standing in a group, or <see langword="null"/> where nobody does.</summary>
    private readonly GroupedCharts? _charts;

    /// <summary>What the form controls standing in a group ask the workbook, or <see langword="null"/> where nobody has it.</summary>
    private readonly FormControlSheet? _controls;

    /// <summary>What the drawing of the diagram being walked is scaled by, 1 outside of one (§9.4).</summary>
    private double _diagramScale = 1.0;

    /// <summary>
    /// Whether the box the walk was given has the frame's own proportions: always for a conversion, and
    /// for a diagnose wherever the markup states an extent (FS-09 §5).
    /// </summary>
    private readonly bool _extentKnown;

    /// <summary>Whether pixels are made for what the IR has no operator for: not in a diagnose.</summary>
    private readonly bool _draws;

    private ShapeFramePainter(
        ReportBuilder report,
        DrawingFrame frame,
        ReportLocation where,
        ShapeTextLayout? text,
        PictureSources? pictures,
        bool extentKnown,
        GroupedCharts? charts = null,
        FormControlSheet? controls = null)
    {
        _charts = charts;
        _controls = controls;
        _report = report;
        _frame = frame;
        _where = where;
        _text = text;
        _pictures = pictures;
        _extentKnown = extentKnown;
        _draws = pictures?.Images.Edits.Draws ?? false;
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
        NoChildSpace,
        DiagramSize,
        PictureFill,
        PictureEffect,
        GradientStops,
        GradientContour,
        GradientTile,
        Gradient,
        Pattern,
        LineWidthRefused,
        DashRefused,
        LineGradient,
        Arrowhead,
        DashPreset,
        CompoundLine,
        Effects,
        Placeholder,
        ColorTransform,
        Adjust,
        Diagram,
        None,
    }

    /// <summary>
    /// Plans one shape, connector or group frame, recording every entry the decision owes.
    /// </summary>
    /// <param name="frame">The frame, as FS-01's drawing reader put it on the model.</param>
    /// <param name="rect">FS-03 §14's <c>frameRect</c> in sheet points, with a positive area.</param>
    /// <param name="where">FS-09 §2's location for the frame (<c>DrawingFrames.Locate</c>).</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="text">
    /// §7's layout — the conversion's own shaper behind it, so a body's glyphs, its font ids and its
    /// FS-06 entries are the run's.
    /// </param>
    /// <param name="pictures">Where the pictures standing in a group get their payloads (FS-03 §14.1).</param>
    /// <param name="charts">
    /// Who draws the charts standing in a group, or <see langword="null"/> when the run composed no chart
    /// painter: such a chart is then left to FS-05 §12's sentence, as an anchored one is.
    /// </param>
    /// <param name="controls">What the form controls standing in a group ask the workbook (FS-03 §14.4).</param>
    /// <returns>
    /// The plan, or <see langword="null"/> when the frame paints nothing at all — a
    /// <c>@fPrintsWithSheet="0"</c> frame, a group whose child space is degenerate or absent, a
    /// shape whose geometry refused and whose body is empty, or one that simply states no fill, no
    /// line and no text. A null plan emits no ops and no <c>save</c>/<c>restore</c> pair; the
    /// occurrence is written either way.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal static ShapeFramePlan? Plan(
        DrawingFrame frame,
        IrRect rect,
        ReportLocation where,
        ReportBuilder report,
        ShapeTextLayout text,
        PictureSources pictures,
        GroupedCharts? charts = null,
        FormControlSheet? controls = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(pictures);

        var painter = new ShapeFramePainter(report, frame, where, text, pictures, extentKnown: true, charts, controls);
        return painter.Run(TurnedBox.Unturned(rect, KeptTurn(frame)));
    }

    /// <summary>
    /// FS-09 §5's diagnose reading of <see cref="Plan"/>: one frame graded by §2–§6 over the box its
    /// own markup states, with no rectangle, no page and no plan.
    /// </summary>
    /// <param name="frame">
    /// The frame — not hidden, and anchored by a rectangle its markup does not collapse.
    /// <see cref="DrawingLayer.Classify"/> settles both first, as <see cref="DrawingLayer"/>'s
    /// <c>Plan</c> settles them before it calls <see cref="Plan"/>.
    /// </param>
    /// <param name="where">FS-09 §2's location for the frame (<c>DrawingFrames.Locate</c>).</param>
    /// <param name="pictures">Where the pictures standing in a group get their payloads (FS-03 §14.1).</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="controls">What the form controls standing in a group ask the workbook (FS-03 §14.4).</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>The same walk, so the same entries.</b> This is <see cref="Plan"/>'s walk over the same
    /// frame, writing the same occurrences and the same W42xx rows at the same cadence, and dropping
    /// the ops: a run that cuts no page has nowhere to put them. Every rule of §2–§6 reads the frame
    /// and not the place it landed — the preset's tier, the fill and line elements, the effect flags,
    /// the flip beside a rotation, a group's child space — which is what lets a diagnose state them at
    /// all (RE-1434). §10.1's three page-assembly codes are not here because they are facts about a
    /// pagination, and this is the one call that never has one.
    /// </para>
    /// <para>
    /// <b>A text body is graded from its markup and not laid out.</b> §7's approximations are all
    /// facts about the body's own attributes (<see cref="ShapeTextRules"/>), so this gives a diagnose
    /// the <c>F-LAY-textbox</c> grade and the W4209 rows a conversion gives. Two things need the
    /// shaping a diagnose does not run, and FS-09 §5 states both as that mode's narrowing: §7.5's
    /// <c>unsupported</c> for a turned body whose face has no outline, which needs FS-06 §1 to resolve
    /// the face; and <b>W4208</b>, whose count is of runs that were emitted.
    /// </para>
    /// <para>
    /// <b>Which box, and the two things that read it.</b> §2.3 evaluates a geometry's guides against
    /// the box's two sides, so a guide whose divisor, root or <c>at2</c> turns on the box's shape can
    /// refuse in one box and evaluate in another — rule 7's value refusals. And §4's gradient bands
    /// are laid over the box, so how many of them a non-rectangular outline reaches at an angle that
    /// is not a multiple of 90°, or under <c>@scaled</c>, turns on its proportions too — W4202's
    /// count. Nothing else of §2–§6 reads a size. A conversion evaluates in FS-03 §14's
    /// <c>frameRect</c>, which is resolved through column widths and row heights a run that measures
    /// no grid does not have. So the box here is the size the file states for the frame
    /// (<see cref="StatedBox"/>), which for a one-cell or an absolute anchor is <c>frameRect</c>'s
    /// own size and for a two-cell anchor is the extent the frame was authored at. Where the two
    /// boxes differ, the two verbs can differ only in a refusal of that kind — and in the fill and
    /// line rows it stops short of, because a refused outline ends that shape's walk — and in the
    /// number W4202 carries, and FS-09 §5 says so.
    /// </para>
    /// </remarks>
    internal static void Grade(
        DrawingFrame frame, ReportLocation where, PictureSources pictures, ReportBuilder report, FormControlSheet? controls = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(report);

        IrRect? stated = StatedBox(frame);
        IrRect box = stated ?? UnstatedBox;
        (bool flatWidth, bool flatHeight) = AnchorGeometry.FlatSides(frame.Anchor);
        if (flatWidth || flatHeight)
        {
            // The anchor of a line has no height, or no width, under any grid. A frame that lies across is
            // anchored by the box a quarter turn makes of its own, so there the sides change places.
            if (TurnedBox.LiesAcross(KeptTurn(frame)))
            {
                (flatWidth, flatHeight) = (flatHeight, flatWidth);
            }

            box = new IrRect(0.0, 0.0, flatWidth ? 0.0 : box.W, flatHeight ? 0.0 : box.H);
        }

        _ = new ShapeFramePainter(report, frame, where, text: null, pictures, stated is not null, charts: null, controls).Run(box);
    }

    /// <summary>
    /// FS-09 §5's box: the size a frame's own markup states, in points, at the sheet origin — the box
    /// <see cref="Grade"/> evaluates a frame in, and the one <see cref="PictureFramePainter.Grade"/>
    /// translates an SVG picture into (FS-01 §2.1.1).
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <returns>
    /// The box, or <see langword="null"/> when the markup states no size with an area — a frame each
    /// caller grades in <see cref="UnstatedBox"/>.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>A one-cell or an absolute anchor states its size outright</b> — <c>xdr:ext</c> — and FS-03
    /// §14 takes that size for <c>frameRect</c> whatever the grid is, so for those two kinds this
    /// is the box a conversion evaluates in, exactly. Only the origin differs, and no rule of §2–§6
    /// reads an origin.
    /// </para>
    /// <para>
    /// <b>A two-cell anchor's size is the grid's</b>, so it is taken from the frame's own
    /// <c>a:xfrm/a:ext</c> instead: the extent the frame was authored at, which FS-19 §3 reads for
    /// placement nowhere (OPEN-1 measured the anchor winning) and which is the nearest statement of
    /// <c>frameRect</c>'s proportions the markup holds without a grid. A shape's, a connector's and a
    /// group's is on its content; a picture's is on <see cref="DrawingFrame.Transform"/>, which FS-03
    /// §14.1 places nothing by either and which is read for this box alone (RE-1254).
    /// </para>
    /// <para>
    /// <b>A frame that states neither has no box here</b>, and is graded in <see cref="UnstatedBox"/>
    /// — a one-point square — because nothing in the file gives it a size or a proportion, and
    /// inventing one from the cells its corners name would be inventing a grid. No rule of §2–§6 reads
    /// the box's size but a guide's evaluation and §4's banding, so the choice reaches only rule 7's
    /// value refusals and W4202's count, which <see cref="Grade"/>'s remarks bound.
    /// </para>
    /// </remarks>
    internal static IrRect? StatedBox(DrawingFrame frame)
    {
        if (frame.Anchor is { Kind: DrawingAnchorKind.OneCell or DrawingAnchorKind.Absolute, Extent: { } anchored }
            && Sized(anchored) is IrRect box)
        {
            return TurnedBox.Unturned(box, KeptTurn(frame));
        }

        EmuVector? authored = frame.Content switch
        {
            ShapeContent shape => shape.Transform?.Extent,
            ConnectorContent connector => connector.Transform?.Extent,
            GroupContent group => group.Transform?.Extent,
            _ when frame.Kind == DrawingFrameKind.Picture => frame.Transform?.Extent,
            _ => null,
        };

        return authored is EmuVector extent ? Sized(extent) : null;
    }

    /// <summary>
    /// One stated extent as a box at the origin, or <see langword="null"/> where it has no area.
    /// </summary>
    /// <remarks>
    /// Divided before the sign is dropped, so the one <see cref="long"/> with no positive twin is a
    /// <see cref="double"/> by the time <see cref="Math.Abs(double)"/> sees it: a hostile
    /// <c>@cx</c> of <see cref="long.MinValue"/> would otherwise throw from the integer overload, on a
    /// path FS-12 §4 keeps exception-free. The magnitude, because <see cref="AnchorGeometry"/>
    /// normalises a negative extent to its bounding box for <c>frameRect</c> too.
    /// </remarks>
    private static IrRect? Sized(EmuVector extent)
    {
        double width = Math.Abs(extent.XEmu / EmuPerPoint);
        double height = Math.Abs(extent.YEmu / EmuPerPoint);

        return width > 0.0 && height > 0.0 ? new IrRect(0.0, 0.0, width, height) : null;
    }

    /// <summary>The <see cref="TurnedBox.Turn"/> of a frame's own transform, or 0 when it states none.</summary>
    internal static double KeptTurn(DrawingFrame frame) => frame.Content switch
    {
        ShapeContent shape => KeptTurn(shape.Transform),
        ConnectorContent connector => KeptTurn(connector.Transform),
        GroupContent group => KeptTurn(group.Transform),
        _ => KeptTurn(frame.Transform ?? default),
    };

    private static double KeptTurn(ModelShapeTransform? xfrm) =>
        TurnedBox.Turn(xfrm?.Rotation ?? 0, xfrm?.FlipHorizontal == true, xfrm?.FlipVertical == true);

    private static double KeptTurn(PictureTransform transform) =>
        TurnedBox.Turn(transform.Rotation, transform.FlipHorizontal, transform.FlipVertical);

    /// <summary>
    /// The box FS-09 §5 grades a frame in whose markup states no size (<see cref="StatedBox"/> answers
    /// <see langword="null"/>): one point by one point, FS-00 §6's unit.
    /// </summary>
    internal static readonly IrRect UnstatedBox = new(0.0, 0.0, 1.0, 1.0);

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
    /// <para>
    /// Separate from <see cref="Plan"/> because none of the three has a rectangle to evaluate a
    /// rule against: a hidden frame is not read at all, and the other two have no place on the
    /// sheet to read one in. What they share with a planned frame is that the occurrence is owed —
    /// dropping it would make a hidden shape and an absent one the same answer in the report.
    /// </para>
    /// <para>
    /// <b>A frame with text owes its <c>F-LAY-textbox</c> too</b>, at the same grade and with the
    /// same sentence: a hidden text box's body is not drawn because its frame is not, and §11's two
    /// sentences about one object are both true of it. That is also what the pre-render pass this
    /// row moved from recorded for a hidden text box, so the report loses nothing by the move.
    /// </para>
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

        var painter = new ShapeFramePainter(report, frame, where, text: null, pictures: null, extentKnown: false);

        string detail = reason switch
        {
            ShapeFrameSkip.Hidden => HiddenDetail,
            ShapeFrameSkip.NoRectangle => NoRectangleDetail,
            _ => NoAreaDetail,
        };

        if (reason == ShapeFrameSkip.NoRectangle)
        {
            painter.Warn(
                ShapeWarnings.FrameSkipped,
                [where.ObjectId ?? string.Empty, "its anchor states no rectangle (FS-03 §14)"],
                where);
        }

        painter.Emit(FeatureStatus.Skipped, where, detail);

        if (HasText(frame.Content))
        {
            painter.EmitText(FeatureStatus.Skipped, detail);
        }
    }

    /// <summary>Whether this module draws a frame at all.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>
    /// <see langword="true"/> for the three kinds FS-19 §9.2 gives this front, and for a diagram whose
    /// finished drawing the file brings (§9.4).
    /// </returns>
    /// <remarks>
    /// <c>TextBox</c> is one of them: it is an <c>xdr:sp</c> whose <c>cNvSpPr/@txBox</c> is set
    /// (FS-19 §1), and its geometry, fill and line are §2–§5's exactly as an autoshape's, and its body
    /// §7's exactly as an autoshape's body is.
    /// </remarks>
    internal static bool Draws(DrawingFrame frame) => IsShape(frame.Kind) || frame.Content is DiagramContent;

    /// <summary>Whether a frame is a shape, a connector or a group, which prints as a line where it has one side.</summary>
    internal static bool IsShape(DrawingFrameKind kind) => kind is DrawingFrameKind.Shape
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
        "§10.1: the frame's rectangle is a point, or lies over nothing but hidden rows or columns, so "
        + "nothing is drawn. Excel prints nothing for it either.";

    private const string UnprintedDetail =
        "§10.2: the frame carries xdr:clientData/@fPrintsWithSheet=\"0\", so the standard says it "
        + "does not print and not printing it is faithful.";

    /// <summary>Plans the frame's content, whichever kind it is.</summary>
    private ShapeFramePlan? Run(IrRect rect)
    {
        // §10.2's first row. Faithful rather than a deviation, so the grade stays `rendered` and
        // the detail is the whole of what the report says about it (FS-09 §3: a `rendered` detail
        // is read in diagnose mode). A body the frame carries is not printed for the same reason
        // and earns the same sentence under §7's id.
        if (!_frame.PrintsWithSheet)
        {
            Emit(FeatureStatus.Rendered, _where, UnprintedDetail);
            if (HasText(_frame.Content))
            {
                EmitText(FeatureStatus.Rendered, UnprintedDetail);
            }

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
                    TextOrientation.Level,
                    inheritedFill: null,
                    shape.Text,
                    textBox: null,
                    shape.StyleReferences?.Font?.Color,
                    _where);
                break;

            case ConnectorContent connector:
                // §8: "Geometry, fill, line and transform are §2-§5's, unchanged." What makes a
                // connector a connector in this engine is its id, which Emit dispatches on, and its
                // line ends, which §5's table already gives every `a:ln`. It carries no text body —
                // the schema gives xdr:cxnSp none (§7).
                Shape(
                    connector.Geometry,
                    connector.Transform,
                    connector.Fill,
                    connector.Line,
                    connector.Effects,
                    rect,
                    ShapeTransform.Identity,
                    TextOrientation.Level,
                    inheritedFill: null,
                    text: null,
                    textBox: null,
                    fontColour: null,
                    _where);
                break;

            case GroupContent group:
                Group(group, rect, ShapeTransform.Identity, TextOrientation.Level, inheritedFill: null, _where);
                break;

            case DiagramContent diagram:
                Diagram(diagram, rect, _where);
                break;

            default:
                // A frame of one of the three kinds whose content the reader did not publish: the
                // markup stated no `xdr:spPr` this module can read. Nothing is drawn and nothing is
                // invented; the occurrence below is what says so.
                break;
        }

        Emit(
            _status,
            _where,
            _rule != Rule.None ? Sentence(_rule) : RenderedDetail());

        if (_geometryOther is string refused)
        {
            EmitGeometryOther(refused);
        }

        if (_textReached)
        {
            EmitText(
                _textStatus,
                _textRule switch
                {
                    ShapeTextRule.None => ShapeTextRules.RenderedDetail,
                    _ => ShapeTextRules.Sentence(_textRule),
                });
        }
        else if (HasText(_frame.Content))
        {
            // Every body of this frame is in a member or a group the walk did not draw (§9.1, §9.3),
            // and that member's or group's own occurrence says why. The body takes the group's grade
            // where the group itself was not drawn, and `skipped` where only a member was not — also
            // beside another member that is unsupported for a reason of its own.
            EmitText(
                _rule == Rule.NoChildSpace ? FeatureStatus.Unsupported : FeatureStatus.Skipped,
                ShapeTextRules.UnreachedDetail);
        }

        return _ops.Count == 0 ? null : new ShapeFramePlan(_ops.ToImmutable(), _outlinedRuns);
    }

    /// <summary>
    /// One shape, connector or group member: §2's outline, §4's fill, §5's line and §6's effects,
    /// in that order, and then §7's text body.
    /// </summary>
    /// <param name="geometry">The <c>a:prstGeom</c> or <c>a:custGeom</c>, or null for neither.</param>
    /// <param name="xfrm">The shape's <c>a:xfrm</c>, read for its flip and rotation only (§3).</param>
    /// <param name="fill">§4's fill, already resolved through the style matrix by the reader.</param>
    /// <param name="line">§5's line, likewise.</param>
    /// <param name="effects">§6's three flags, likewise.</param>
    /// <param name="box">The shape's box in sheet points, before its own flip and rotation.</param>
    /// <param name="outer">The group chain's transform, identity for a top-level frame.</param>
    /// <param name="outerTurn">What the group chain turns a text body by (§7.5).</param>
    /// <param name="inheritedFill">The nearest enclosing group's fill, for §4's <c>a:grpFill</c>.</param>
    /// <param name="text">The shape's <c>xdr:txBody</c>, or null — always null for a connector.</param>
    /// <param name="textBox">
    /// The text's own box in the space of <paramref name="box"/>, and its turn beside the shape's, for a shape
    /// of a diagram (§9.4); or null, and the geometry gives the box.
    /// </param>
    /// <param name="fontColour">The frame's <c>a:fontRef</c> colour, §7.3's second rung.</param>
    /// <param name="where">The location this shape's own entries are written at.</param>
    private void Shape(
        ShapeGeometry? geometry,
        ModelShapeTransform? xfrm,
        ShapeFill? fill,
        ShapeLine? line,
        ShapeEffects effects,
        IrRect box,
        ShapeTransform outer,
        TextOrientation outerTurn,
        ShapeFill? inheritedFill,
        TextBody? text,
        (IrRect Box, int Rotation)? textBox,
        ShapeColor? fontColour,
        ReportLocation where)
    {
        if (box.W <= 0.0 && box.H <= 0.0)
        {
            // §10.1: a member that is a point prints nothing, as a frame that is one does.
            return;
        }

        ShapeTransform place = Place(box, xfrm, outer);

        // §2.3 rule 2's overrides, read once: the outline and §7.1's text rectangle are two
        // evaluations of the same definition with the same adjust values.
        Dictionary<string, double>? adjusts = geometry switch
        {
            ShapeGeometry.Preset preset => Adjusts(preset.Adjustments),
            ShapeGeometry.Custom custom => Adjusts(custom.Adjustments),
            _ => null,
        };

        // §10.1: a frame without height or width has an outline and nothing inside it.
        bool flat = box.W <= 0.0 || box.H <= 0.0;
        bool outlined = Outline(geometry, box, adjusts, out ImmutableArray<ShapeSubpath> local, where);
        int first = _ops.Count;
        if (outlined)
        {
            ImmutableArray<ShapeSubpath> placed = PathTransform.Apply(local, place);
            Fills(placed, local, box, place, flat ? null : fill, inheritedFill, where);
            Strokes(placed, geometry, line, where);
        }

        Looks(first, effects, place, box, ShapeTextRules.Draws(text), where);

        // §7, on top of the shape — and drawn whether or not the outline was: §2.1's tier-2 preset
        // and §2.3 rule 7's refusal both leave "the frame's text body still drawing".
        if (!ShapeTextRules.Draws(text))
        {
            return;
        }

        if (textBox is (IrRect own, int turn))
        {
            // §9.4: the box stands where the file puts it, whatever the shape is turned by, and is turned
            // about its own middle by the two turns together. A mirror of the shape does not reach it.
            long turned = TextOrientation.Normalised((long)(xfrm?.Rotation ?? 0) + turn);
            Text(
                text!,
                new IrRect(0.0, 0.0, own.W, own.H),
                own.W,
                ShapeTransform.Compose(outer, ShapeTransform.ForFrame(own, flipH: false, flipV: false, turned)),
                outerTurn.Then(TextOrientation.Of(flipH: false, flipV: false, turned)),
                fontColour,
                where);
        }
        else
        {
            IrRect textRect = TextRect(geometry, box, adjusts, out bool refused);
            if (refused && outlined)
            {
                // Where the outline refused as well, W4210 has said why already.
                NoteText(ShapeTextRule.BodyRectangle, where);
            }

            Text(
                text!,
                textRect,
                box.W,
                place,
                outerTurn.Then(TextTurn(xfrm)),
                fontColour,
                where);
        }
    }

    /// <summary>§4's fill over one shape's placed outline.</summary>
    private void Fills(
        ImmutableArray<ShapeSubpath> subpaths,
        ImmutableArray<ShapeSubpath> local,
        IrRect box,
        ShapeTransform place,
        ShapeFill? fill,
        ShapeFill? inheritedFill,
        ReportLocation where)
    {
        // §4's `a:grpFill` row is resolved first — the nearest enclosing group's fill, read by the
        // same table — so a member inheriting a gradient bands it exactly as one stating it does.
        ShapeFill? painted = fill is ShapeFill.Group
            ? inheritedFill is ShapeFill.Group ? null : inheritedFill
            : fill;

        if (painted is ShapeFill.Gradient gradient)
        {
            Gradient(gradient, box, place, local, subpaths, where);
        }
        else if (painted is ShapeFill.Blip blip)
        {
            BlipFill(blip, place, local, subpaths, where);
        }
        else if (Fill(painted, inherited: null, where) is uint rgba)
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
    }

    /// <summary>§5's line over one shape's placed outline.</summary>
    private void Strokes(
        ImmutableArray<ShapeSubpath> subpaths,
        ShapeGeometry? geometry,
        ShapeLine? line,
        ReportLocation where)
    {
        if (Stroke(line, geometry, where) is not ShapeStrokeStyle stroke)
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

    /// <summary>
    /// §7 for one shape's body: its grade from the markup, and — on a conversion — its layout.
    /// </summary>
    /// <param name="body">The body, one that draws.</param>
    /// <param name="textRect">§7.1's text rectangle in the shape's own box.</param>
    /// <param name="frameWidth">The width of that box.</param>
    /// <param name="place">The shape's composed transform.</param>
    /// <param name="turn">What the frame chain, this shape's own flip and rotation included, turns the body by.</param>
    /// <param name="fontColour">The frame's <c>a:fontRef</c> colour.</param>
    /// <param name="where">The shape's location — the member's, inside a group.</param>
    private void Text(
        TextBody body,
        IrRect textRect,
        double frameWidth,
        ShapeTransform place,
        TextOrientation turn,
        ShapeColor? fontColour,
        ReportLocation where)
    {
        _textReached = true;

        foreach (ShapeTextRule rule in ShapeTextRules.Rules(body, ShapeTextRules.ClipsExactly(body.Properties, turn), fontColour))
        {
            NoteText(rule, where);
        }

        if (_text is not ShapeTextLayout layout)
        {
            return;
        }

        if (frameWidth <= 0.0)
        {
            // Measured: a body in a frame without width prints nothing, wrapped or not (§10.1). One whose text
            // rectangle alone has none does print (§7.1).
            return;
        }

        ShapeTextResult laid = layout.Lay(new ShapeTextSite(body, textRect, place, turn, fontColour, where));
        _outlinedRuns += laid.OutlinedRuns;
        if (laid.Uncounted)
        {
            NoteText(ShapeTextRule.Uncounted, where);
        }

        if (laid.InsideKorean)
        {
            NoteText(ShapeTextRule.Korean, where);
        }

        if (laid.Ops.Count > 0)
        {
            _ops.Add(new ShapeTextOp(laid.Ops, laid.Clip));
        }
    }

    /// <summary>
    /// §7.1's text rectangle in a shape's own box: the definition's <c>a:rect</c> evaluated there,
    /// or the box itself.
    /// </summary>
    /// <remarks>
    /// The box is the answer for a definition that states no <c>a:rect</c> — §20.1.9.22's "the
    /// default for this rectangle is the bounding box for the shape" (FS-19 ~~OPEN-22~~) — and for a
    /// shape that has no definition to ask: a preset outside the tier-1 table and a shape stating no
    /// geometry. It is also what a rectangle that cannot be evaluated, or that lies out of reach of any
    /// page, gives way to; <c>refused</c> tells that one from the others, because it owes the report a
    /// sentence.
    /// </remarks>
    private IrRect TextRect(
        ShapeGeometry? geometry,
        IrRect box,
        Dictionary<string, double>? adjusts,
        out bool refused)
    {
        refused = false;
        PresetGeometryDefinition? definition = geometry switch
        {
            ShapeGeometry.Preset preset when PresetGeometryTable.TryGet(preset.Name, out PresetGeometryDefinition? found) => found,
            ShapeGeometry.Custom custom => Definition(custom),
            _ => null,
        };

        if (definition is not null)
        {
            if (ShapeOutline.TryTextRect(definition, box.W, box.H, adjusts, out IrRect rect, out GeometryRefusal? refusal))
            {
                return rect;
            }

            refused = refusal is not null;
        }

        return new IrRect(0.0, 0.0, box.W, box.H);
    }

    /// <summary>§3's flip and rotation of one shape or group as the turn they give a text body (§7.5).</summary>
    private static TextOrientation TextTurn(ModelShapeTransform? xfrm) => TextOrientation.Of(
        xfrm?.FlipHorizontal ?? false,
        xfrm?.FlipVertical ?? false,
        xfrm?.Rotation ?? 0);

    /// <summary>§9's group: the child-space mapping, then the members in document order.</summary>
    private void Group(
        GroupContent group,
        IrRect box,
        ShapeTransform outer,
        TextOrientation outerTurn,
        ShapeFill? inheritedFill,
        ReportLocation where)
    {
        if (group.Effects.HasUndrawn || group.Effects.HasDrawn)
        {
            // §9.1: an effect of the group itself is one of all its members together, and is not drawn.
            Note(Rule.Effects, FeatureStatus.Approximated);
            Warn(ShapeWarnings.EffectsNotRendered, [], where);
        }

        if (Child(group.Transform) is not IrRect child)
        {
            // §9.1's mapping is stated over `a:chOff` and `a:chExt` together and over nothing
            // else, and its two sides are in different units — see `Child`. So a group missing
            // either is one this module cannot place the members of, and the documented fallback is
            // draw none of them and say so rather than to invent a space for them (FS-19 OPEN-37).
            // `unsupported` rather than `skipped`: a degenerate `chExt` is a group whose own extent
            // says it shows nothing, and this is a group that shows something nobody here has
            // measured where.
            Note(Rule.NoChildSpace, FeatureStatus.Unsupported);
            Warn(
                ShapeWarnings.FrameSkipped,
                [where.ObjectId ?? string.Empty, "its grpSpPr/a:xfrm does not state both a:chOff and a:chExt, so §9.1's child-space mapping is not stated for it (FS-19 OPEN-37)"],
                where);
            return;
        }

        if (!ShapeTransform.TryChildSpace(child, box, out ShapeTransform toGroup))
        {
            // §9.1: a mapping without a finite scale is none, and one that takes the members farther
            // away than anything on a page can be is no more a mapping than that.
            Note(Rule.DegenerateGroup, FeatureStatus.Skipped);
            Warn(
                ShapeWarnings.FrameSkipped,
                [where.ObjectId ?? string.Empty, "its a:chExt gives §9.1's child-space mapping no finite scale or takes its members out of reach of any page"],
                where);
            return;
        }

        // §9.1 → §3: the group's own flip and rotation apply about its box's centre, on top of
        // whatever chain the group itself sits in, and the composition is recursive. The child-space
        // mapping is NOT folded in here: it is spent on each member's own box (<see cref="Box"/>),
        // which is then already in this space, and folding it in as well would scale every member
        // twice.
        var turned = ShapeTransform.Compose(outer, Turned(group.Transform, box));

        // §7.5: the group's own flip and rotation turn its members' text too — the mirror dropped,
        // as it is for a shape's own (TextOrientation).
        TextOrientation turnedText = outerTurn.Then(TextTurn(group.Transform));

        ShapeFill? groupFill = Inherited(group.Fill, inheritedFill);

        foreach (GroupMember member in group.Members)
        {
            Member(member, turned, turnedText, toGroup, groupFill, where);
        }
    }

    /// <summary>
    /// §9.4's diagram: its background, the shapes of its finished drawing, and over them its own outline.
    /// </summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="box">Its frame.</param>
    /// <param name="where">Where its entries are written.</param>
    /// <remarks>
    /// Excel lays a diagram out anew for the size its frame prints at. The drawing in the file is that layout
    /// for the size the frame has on the screen, some hundredths smaller or larger, so it is scaled to the
    /// frame here. One that was made for another size altogether is not stretched: its shapes stand in EMU
    /// from the frame's corner, and the entry says so where they reach out of the frame.
    /// </remarks>
    private void Diagram(DiagramContent diagram, IrRect box, ReportLocation where)
    {
        Note(Rule.Diagram, FeatureStatus.Approximated);
        Frame(diagram.Fill, line: null, diagram.Effects);

        (double left, double top, double right, double bottom) = Reach(diagram);
        double scale = 1.0;
        double x = box.X;
        double y = box.Y;
        double across = box.W / (left + right);
        double down = box.H / (top + bottom);
        bool covers = right > left || bottom > top;
        if (covers && across is >= LeastDiagramScale and <= MostDiagramScale && down is >= LeastDiagramScale and <= MostDiagramScale)
        {
            // A layout fills one side of its frame, and what is free on the other plays no part.
            double fill = Math.Max((right - left) / (left + right), (bottom - top) / (top + bottom));
            scale = fill * Math.Min(box.W / (right - left), box.H / (bottom - top));
            x += (box.W - (scale * (left + right))) / 2.0;
            y += (box.H - (scale * (top + bottom))) / 2.0;
        }
        else if (_extentKnown && (right > box.W * (1.0 + DiagramSlack) || bottom > box.H * (1.0 + DiagramSlack)))
        {
            Note(Rule.DiagramSize, FeatureStatus.Approximated);
        }

        double units = scale / EmuPerPoint;
        var toFrame = new ShapeTransform(units, 0.0, 0.0, units, x, y);
        double around = _diagramScale;
        _diagramScale = scale;
        foreach (GroupMember member in diagram.Members)
        {
            Member(member, ShapeTransform.Identity, TextOrientation.Level, toFrame, groupFill: null, where);
        }

        _diagramScale = around;
        Frame(fill: null, diagram.Line, ShapeEffects.None);

        void Frame(ShapeFill? fill, ShapeLine? line, ShapeEffects effects) => Shape(
            WholeFrame,
            xfrm: null,
            fill,
            line,
            effects,
            box,
            ShapeTransform.Identity,
            TextOrientation.Level,
            inheritedFill: null,
            text: null,
            textBox: null,
            fontColour: null,
            where);
    }

    private static readonly ShapeGeometry WholeFrame = new ShapeGeometry.Preset("rect", []);

    /// <summary>
    /// The smallest box around the turned boxes of a drawing's shapes, in points from the frame's corner. Excel
    /// centres nearly every layout in its frame, so what is free before the shapes is free behind them, and the
    /// two sides of each axis add up to the frame the drawing was made for.
    /// </summary>
    private static (double Left, double Top, double Right, double Bottom) Reach(DiagramContent diagram)
    {
        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;
        foreach (GroupMember member in diagram.Members)
        {
            if (member.Content is ShapeContent { Transform: { Offset: { } offset, Extent: { } extent } transform })
            {
                var unturned = new IrRect(
                    offset.XEmu / EmuPerPoint, offset.YEmu / EmuPerPoint, extent.XEmu / EmuPerPoint, extent.YEmu / EmuPerPoint);
                IrRect covered = Bounds(unturned, ShapeTransform.Rotate(transform.Rotation ?? 0, unturned));
                left = Math.Min(left, covered.X);
                top = Math.Min(top, covered.Y);
                right = Math.Max(right, covered.X + covered.W);
                bottom = Math.Max(bottom, covered.Y + covered.H);
            }
        }

        return (left, top, right, bottom);
    }

    /// <summary>One member of a group, in the group's own child space.</summary>
    private void Member(
        GroupMember member,
        ShapeTransform turned,
        TextOrientation turnedText,
        ShapeTransform toGroup,
        ShapeFill? groupFill,
        ReportLocation groupWhere)
    {
        ReportLocation where = string.IsNullOrEmpty(member.Name)
            ? groupWhere
            : new ReportLocation(groupWhere.Sheet, groupWhere.Ref, member.Name);

        DrawingFrame? picture = member.AsPicture(_frame);
        if (member.Hidden)
        {
            // §3's closing rule, which extends FS-03 OPEN-50 from a top-level frame to a nested
            // one. It is its own occurrence because its objectId is the member's, so the report
            // names the thing that was not drawn rather than the group that held it.
            if (picture is not null)
            {
                SkipPicture(picture, where, ShapeFrameSkip.Hidden);
            }
            else
            {
                Emit(FeatureStatus.Skipped, where, HiddenMemberDetail);
            }

            return;
        }

        if (picture is not null)
        {
            Picture(picture, turned, toGroup, where);
            return;
        }

        if (member.AsChart(_frame) is { } chart)
        {
            Chart(chart, member.Transform, turned, toGroup, where);
            return;
        }

        if (member.Graphic == GraphicFrameContent.NewerChart)
        {
            // Nobody draws it, and FS-05 §12 says so, as of an ordinary chart that nobody drew.
            return;
        }

        if (member.Content is DiagramContent diagram)
        {
            GroupedDiagram(diagram, member.Transform, turned, toGroup, where);
            return;
        }

        if (member.Content is null)
        {
            // A diagram without a finished drawing, a slicer or ink: FS-19's scope table gives each to another module,
            // and none of them reaches inside a group.
            Warn(
                ShapeWarnings.FrameSkipped,
                [where.ObjectId ?? string.Empty, "it is a member of a group and neither a shape, a connector, a picture, a chart, a group nor a diagram with a finished drawing, and no other kind is drawn there"],
                where);
            Emit(FeatureStatus.Unsupported, where, UndrawnMemberDetail);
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
                    turnedText,
                    groupFill,
                    shape.Text,
                    Box(shape.TextTransform, toGroup) is { } textBox ? (textBox, shape.TextTransform?.Rotation ?? 0) : null,
                    shape.StyleReferences?.Font?.Color,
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
                    turnedText,
                    groupFill,
                    text: null,
                    textBox: null,
                    fontColour: null,
                    where);
                break;

            case GroupContent nested:
                Nested(nested, box, turned, turnedText, groupFill, where);
                break;

            default:
                // A picture and a member with no content of this module's were settled above.
                break;
        }
    }

    /// <summary>
    /// One picture standing in the group: FS-03 §14.1's arm over the box §9.1 maps it to, turned and
    /// mirrored by every group around it, and drawn where the group's members paint (§9.2).
    /// </summary>
    /// <remarks>
    /// <b>Its occurrence is the picture's own</b> — <c>F-IMG-picture</c>, or <c>F-IMG-svg</c>, under its
    /// own <c>objectId</c> — because it is a picture whatever holds it: the group's grade speaks for
    /// shapes, and a reader who lost a logo is told so by name (§9.3). An embedded object is placed the same
    /// way and has FS-03 §14.3's occurrence.
    /// </remarks>
    private void Picture(DrawingFrame picture, ShapeTransform turned, ShapeTransform toGroup, ReportLocation where)
    {
        PictureSources sources = _pictures
            ?? throw new InvalidOperationException("A frame whose members are drawn was given no picture sources.");

        if (picture.Transform is not { Offset: { } offset, Extent: { } extent } transform)
        {
            Warn(
                ShapeWarnings.FrameSkipped,
                [where.ObjectId ?? string.Empty, "it states no a:xfrm/a:off and a:ext, so §9.1 gives it no box in the group's child space"],
                where);
            SkipPicture(picture, where, ShapeFrameSkip.NoRectangle);
            return;
        }

        IrRect box = TurnedBox.ThroughGroup(
            new IrRect(offset.XEmu, offset.YEmu, extent.XEmu, extent.YEmu),
            KeptTurn(transform),
            toGroup);
        if (box.W <= 0.0 || box.H <= 0.0)
        {
            SkipPicture(picture, where, ShapeFrameSkip.NoArea);
            return;
        }

        var placed = PictureBox.Of(box, transform, turned);
        IChartFramePlan? plan = EmbeddedObjectPainter.Draws(picture.Kind)
            ? EmbeddedObjectPainter.Plan(picture, placed.Map(placed.Local), where, sources, _report)
            : FormControlPainter.Draws(picture.Kind) ? Control(picture, placed.Map(placed.Local), where)
            : PictureFramePainter.PlanIn(picture, placed, _extentKnown, where, sources, _report);
        if (plan is not null)
        {
            if ((plan is ShapeFramePlan looks ? looks.Ink : PictureBox.Of(box, transform, turned).Bounds) is { } ink)
            {
                _ops.Add(new ShapePictureOp(plan, ink));
            }
        }
    }

    /// <summary>One form control standing in the group (FS-03 §14.4), at its place and never turned.</summary>
    private IChartFramePlan? Control(DrawingFrame control, IrRect rect, ReportLocation where)
    {
        if (_text is not null)
        {
            return FormControlPainter.Plan(control, rect, where, _controls, _text, _report);
        }

        FormControlPainter.Grade(control, where, _controls, _report);
        return null;
    }

    /// <summary>
    /// One chart standing in the group (§9.3): laid out in the box §9.1 maps it to, and moved to where the
    /// turns and mirrors around it take that box's centre.
    /// </summary>
    /// <remarks>
    /// <b>The chart itself is never turned or mirrored</b>, by a group or by its own <c>xdr:xfrm</c>.
    /// Measured at 45°, 60°, 90°, 120°, 180°, 270° and 30°, under both mirrors and in a mirrored group
    /// inside a group: its box keeps its width and its height, and only its centre moves. What it reports is
    /// its own, under its own name; a chart nobody drew keeps FS-05 §12's sentence.
    /// </remarks>
    private void Chart(
        DrawingFrame chart,
        ModelShapeTransform? transform,
        ShapeTransform turned,
        ShapeTransform toGroup,
        ReportLocation where)
    {
        if (transform is not { Offset: { } offset, Extent: { } extent })
        {
            Warn(
                ShapeWarnings.FrameSkipped,
                [where.ObjectId ?? string.Empty, "it states no xdr:xfrm/a:off and a:ext, so §9.1 gives it no box in the group's child space"],
                where);
            Emit(FeatureStatus.Skipped, where, NoMemberBoxDetail);
            return;
        }

        IrRect placed = Upright(offset, extent, turned, toGroup);
        if (placed.W > 0.0
            && placed.H > 0.0
            && _charts?.Painter.Plan(new ChartFramePlanRequest(_charts.Sheet, chart, placed, where)) is { } plan)
        {
            _ops.Add(new ShapePictureOp(plan, placed));
        }
    }

    private void SkipPicture(DrawingFrame picture, ReportLocation where, ShapeFrameSkip reason)
    {
        if (EmbeddedObjectPainter.Draws(picture.Kind))
        {
            EmbeddedObjectPainter.Skip(picture, where, _report, reason);
        }
        else if (FormControlPainter.Draws(picture.Kind))
        {
            FormControlPainter.Skip(picture, where, _report, reason);
        }
        else
        {
            PictureFramePainter.Skip(picture, where, _report, reason);
        }
    }

    /// <summary>
    /// The box of a member Excel never turns nor mirrors, with its middle where the group around it puts it.
    /// </summary>
    private static IrRect Upright(EmuVector offset, EmuVector extent, ShapeTransform turned, ShapeTransform toGroup)
    {
        IrRect box = Bounds(new IrRect(offset.XEmu, offset.YEmu, extent.XEmu, extent.YEmu), toGroup);
        (double x, double y) = turned.Apply(box.X + (box.W / 2.0), box.Y + (box.H / 2.0));
        return box with { X = x - (box.W / 2.0), Y = y - (box.H / 2.0) };
    }

    /// <summary>
    /// One diagram standing in the group (§9.4), in the box §9.1 maps it to, under its own name and its own id.
    /// </summary>
    private void GroupedDiagram(
        DiagramContent diagram,
        ModelShapeTransform? transform,
        ShapeTransform turned,
        ShapeTransform toGroup,
        ReportLocation where)
    {
        if (transform is not { Offset: { } offset, Extent: { } extent })
        {
            Warn(
                ShapeWarnings.FrameSkipped,
                [where.ObjectId ?? string.Empty, "it states no xdr:xfrm/a:off and a:ext, so §9.1 gives it no box in the group's child space"],
                where);
            EmitDiagram(FeatureStatus.Skipped, where, NoMemberBoxDetail);
            return;
        }

        IrRect box = Upright(offset, extent, turned, toGroup);
        if (box.W <= 0.0 || box.H <= 0.0)
        {
            EmitDiagram(FeatureStatus.Skipped, where, NoAreaDetail);
            return;
        }

        (FeatureStatus outerStatus, Rule outerRule) = (_status, _rule);
        (_status, _rule) = (FeatureStatus.Rendered, Rule.None);

        Diagram(diagram, box, where);
        EmitDiagram(_status, where, Sentence(_rule));

        (_status, _rule) = (outerStatus, outerRule);
    }

    private const string HiddenMemberDetail =
        "§3: a member of a group carrying xdr:cNvPr/@hidden is not drawn, which extends FS-03 "
        + "OPEN-50's reading from a top-level frame to a nested one.";

    private const string UndrawnMemberDetail =
        "§9: a member of the group is a diagram without a finished drawing in the file, a slicer or ink, and "
        + "layer 7 draws none of these inside a group, so nothing is drawn for it.";

    private const string NoMemberBoxDetail =
        "§9.1: the member states no a:xfrm/a:off and a:ext, so the group's child-space mapping "
        + "gives it no box and nothing is drawn for it.";

    /// <summary>§2's outline for one shape, in its own box.</summary>
    /// <returns><see langword="false"/> when nothing is drawn in the outline.</returns>
    private bool Outline(
        ShapeGeometry? geometry,
        IrRect box,
        Dictionary<string, double>? adjusts,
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
                    adjusts,
                    out subpaths,
                    out GeometryRefusal? refusal))
                {
                    return true;
                }

                if (refusal is null)
                {
                    // §2.1's second arm: the preset is outside the tier-1 table. Its own row is the
                    // honest flag, and the frame's text body still draws (§7) — Shape draws it
                    // whether or not this returns an outline.
                    Note(Rule.GeometryOther, FeatureStatus.Unsupported);
                    Warn(ShapeWarnings.PresetNotImplemented, [preset.Name], where);
                    _geometryOther ??= preset.Name;
                    return false;
                }

                Refused(refusal, where);
                return false;

            case ShapeGeometry.Custom custom:
                if (ShapeOutline.TryBuild(
                    Definition(custom),
                    box.W,
                    box.H,
                    adjusts,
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
    /// <remarks>
    /// <b>A gradient reaches this table only from an <c>a:ln</c>.</b> A shape's own
    /// <c>a:gradFill</c> is banded before the table is read (<see cref="Gradient"/>), because §4
    /// draws it as many colours; a line has no region to band, and §5 states no gradient row, so
    /// <see cref="LineGradient"/> strokes it in one (OPEN-40).
    /// </remarks>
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
                return LineGradient(gradient, where);

            case ShapeFill.Pattern pattern:
                return Blend(pattern, where);

            case ShapeFill.Blip:
                // An `a:ln` has no picture fill in the schema, and no colour comes out of one.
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
    /// §4's <c>a:gradFill</c> row: every filled <c>a:path</c> of the shape cut into
    /// <see cref="GradientBands.MaxCount"/> bands of flat colour, each clipped to that path.
    /// </summary>
    /// <param name="gradient">The fill, already resolved through §4's <c>a:grpFill</c> row.</param>
    /// <param name="box">The shape's box, before its own flip and rotation.</param>
    /// <param name="place">The transform from the shape's local box to sheet points.</param>
    /// <param name="local">The outline in the shape's local box.</param>
    /// <param name="placed">The same outline in sheet points.</param>
    /// <param name="where">The location the shape's own entries are written at.</param>
    /// <remarks>
    /// <para>
    /// <b>Which frame the bands are taken in is <c>@rotWithShape</c>'s.</b> ECMA-376 Part 1
    /// §20.1.8.33: it "Specifies if a fill rotates along with a shape when the shape is rotated". Set
    /// — and the reader takes an absent one as set — the bands are §4's "taken in the shape's own
    /// box": computed against the local box and the local outline, then carried to the sheet by the
    /// shape's whole transform, its flip included. Clear, they are computed in sheet points over the
    /// axis-aligned bounds of the transformed box, so the gradient's angle is the sheet's. What box
    /// the unrotated fill spans, and whether a flip counts as a rotation here, the standard does not
    /// say: FS-19 <b>OPEN-39 (b)</b>.
    /// </para>
    /// <para>
    /// <b>One op per band per path, and the path's own runs in it.</b> FS-19 <b>OPEN-32</b> reads a
    /// path's runs under one nonzero rule, so a band's op carries every run of its path, clipped
    /// alike — <c>donut</c>'s counter-wound hole still hollows each band it crosses, which
    /// <see cref="PolygonClip"/>'s remarks argue — and two paths stay two ops, because §2.1's
    /// shading modes can give them two colours. The outline is flattened once per path at
    /// <see cref="BezierFlattening.TolerancePt"/>, which is OPEN-7's tolerance; the ink of a band is
    /// that polyline, and the curve of the shape's own stroke is unaffected.
    /// </para>
    /// <para>
    /// <b>What a band's op covers is <see cref="GradientBand.Painted"/>, not the band alone.</b> Two
    /// abutting antialiased fills leave the page showing through wherever their shared edge falls
    /// inside a pixel, so a band is drawn over the band after it too, where that one is opaque, and
    /// the later band is then drawn over a pixel already covered; <see cref="GradientBands"/>' remarks
    /// give the mechanism, and why the overlap is one band and no more.
    /// </para>
    /// <para>
    /// <b>W4202's count is the bands that reached the outline</b> — a band with no area inside it is
    /// dropped and not counted — which is "the count actually emitted" whatever the path count.
    /// </para>
    /// </remarks>
    private void Gradient(
        ShapeFill.Gradient gradient,
        IrRect box,
        ShapeTransform place,
        ImmutableArray<ShapeSubpath> local,
        ImmutableArray<ShapeSubpath> placed,
        ReportLocation where)
    {
        bool turned = gradient.RotateWithShape;

        // The filled paths, each flattened once at OPEN-7's tolerance in the frame the bands are
        // taken in. A path §2.1's fill mode leaves unfilled, and one whose runs enclose no area —
        // `line`'s single open run takes the default `norm` and still covers nothing — is no place
        // for a fill to go: an outline with none of the other kind has nothing to band, so nothing
        // is drawn there and nothing about the gradient is approximated.
        List<(GeometryPathFill Fill, ImmutableArray<ImmutableArray<(double X, double Y)>> Runs)> filled = [];
        foreach (ShapeSubpath subpath in turned ? local : placed)
        {
            if (subpath.Fill == GeometryPathFill.None)
            {
                continue;
            }

            ImmutableArray<ImmutableArray<(double X, double Y)>> runs =
                BezierFlattening.Flatten(subpath.Segments, BezierFlattening.TolerancePt);

            if (runs.Any(static run => !PolygonClip.IsDegenerate(run)))
            {
                filled.Add((subpath.Fill, runs));
            }
        }

        if (filled.Count == 0)
        {
            return;
        }

        Note(Rule.Gradient, FeatureStatus.Approximated);

        ImmutableArray<GradientBandStop> stops = Stops(gradient.Stops, where);
        if (stops.Length < 2)
        {
            // FS-01 OPEN-29 (f)'s reading (FS-19 OPEN-39 (i)): one usable stop is its own colour
            // everywhere, and none names no colour at all. `CT_GradientStopList` requires two, so
            // only a file outside the schema — or one whose stops' colours name nothing — gets here.
            Note(Rule.GradientStops, FeatureStatus.Approximated);

            int drawn = 0;
            if (stops.Length == 1)
            {
                foreach (ShapeSubpath subpath in placed)
                {
                    if (subpath.Fill != GeometryPathFill.None)
                    {
                        _ops.Add(new ShapeFillOp(
                            subpath.Segments,
                            ShapeStyleTables.Shaded(stops[0].Color, subpath.Fill).Value));
                        drawn = 1;
                    }
                }
            }

            Warn(ShapeWarnings.GradientBanded, [drawn], where);
            return;
        }

        var own = new IrRect(0.0, 0.0, box.W, box.H);
        IrRect rectangle = Tile(gradient.TileRect, turned ? own : Bounds(own, place));
        var banded = new BandedGradient(stops, Layout(gradient.Shading));
        ShapeTransform toSheet = turned ? place : ShapeTransform.Identity;

        bool[] reached = new bool[GradientBands.MaxCount];
        foreach ((GeometryPathFill mode, ImmutableArray<ImmutableArray<(double X, double Y)>> runs) in filled)
        {
            ImmutableArray<GradientBand> bands = GradientBands.Band(banded, rectangle, runs, GradientBands.MaxCount);

            for (int band = 0; band < bands.Length; band++)
            {
                if (bands[band].IsEmpty)
                {
                    continue;
                }

                reached[band] = true;
                _ops.Add(new ShapeFillOp(
                    Segments(bands[band].Painted, toSheet),
                    ShapeStyleTables.Shaded(bands[band].Color, mode).Value));
            }
        }

        Warn(ShapeWarnings.GradientBanded, [reached.Count(static band => band)], where);
    }

    /// <summary>
    /// §5's gradient line — <b>OPEN-40</b>: one solid colour, the stops interpolated at position 0.5.
    /// </summary>
    /// <param name="gradient">The <c>a:gradFill</c> inside the <c>a:ln</c>.</param>
    /// <param name="where">The location the shape's own entries are written at.</param>
    /// <returns>The stroke colour, or <see langword="null"/> where no stop names a colour.</returns>
    /// <remarks>
    /// §5's table states <c>a:solidFill</c> and <c>a:noFill</c> inside an <c>a:ln</c> and nothing for
    /// a gradient, and FS-08 §3.1's <c>strokePath</c> takes one <c>rgba</c>. §4's bands are a
    /// region's, and a stroke has none to clip them to, so the documented fallback is the one rule
    /// this engine already states for drawing a gradient as one colour — FS-01 §6.5's M1 midpoint —
    /// over the stops §4's banding reads, through the same <see cref="GradientBands.ColourAt"/>.
    /// </remarks>
    private uint? LineGradient(ShapeFill.Gradient gradient, ReportLocation where)
    {
        Note(Rule.LineGradient, FeatureStatus.Approximated);
        Warn(
            ShapeWarnings.LineApproximated,
            [where.ObjectId ?? string.Empty, "a:gradFill inside a:ln is drawn as one solid colour, its stops interpolated at position 0.5 as FS-01 §6.5's M1 rule does, because §5 states no rule for a gradient line; one whose stops name no colour draws no stroke (FS-19 OPEN-40)"],
            where);

        ImmutableArray<GradientBandStop> stops = Stops(gradient.Stops, where);
        return stops.IsEmpty ? null : GradientBands.ColourAt(stops, GradientFills.Midpoint).Value;
    }

    /// <summary>
    /// The stops §4's banding reads: the <c>a:gs</c> elements whose colour names a colour and whose
    /// <c>@pos</c> is on the colour band, in document order.
    /// </summary>
    /// <remarks>
    /// FS-19 <b>OPEN-39 (i)</b>. A stop whose colour names nothing — a <c>phClr</c> no reference
    /// filled, or a colour the reader could not resolve and reported with W2002 — contributes no
    /// colour, as every colour element that names nothing does, rather than a black nobody wrote; and
    /// a <c>@pos</c> outside <c>ST_PositiveFixedPercentage</c>'s 0–100000 names no point on the band
    /// and is dropped, FS-01 <b>OPEN-29 (e)</b>'s reading for a cell stop. <see cref="Colour"/>
    /// records what each colour cost on the way.
    /// </remarks>
    private ImmutableArray<GradientBandStop> Stops(IReadOnlyList<GradientStopEntry> entries, ReportLocation where)
    {
        ImmutableArray<GradientBandStop>.Builder usable = ImmutableArray.CreateBuilder<GradientBandStop>(entries.Count);

        foreach (GradientStopEntry entry in entries)
        {
            if (entry.Position is < 0 or > DrawingMlColorTransforms.PercentageScale)
            {
                continue;
            }

            if (Colour(entry.Color, where) is uint rgba)
            {
                usable.Add(new GradientBandStop(
                    entry.Position / (double)DrawingMlColorTransforms.PercentageScale,
                    new Rgba(rgba)));
            }
        }

        return usable.ToImmutable();
    }

    /// <summary>The <c>EG_ShadeProperties</c> choice as <see cref="GradientBands"/> lays it out.</summary>
    /// <remarks>
    /// <para>
    /// <c>a:lin</c> is §20.1.8.41's and is laid out as the section defines it. <c>a:path</c> is laid
    /// out as concentric rectangles toward its <c>a:fillToRect</c> whatever its <c>@path</c> —
    /// <c>rect</c>'s construction — and every other value is recorded, because §20.1.10.38 names a
    /// <c>circle</c> and a <c>shape</c> contour and states no geometry for either: FS-19
    /// <b>OPEN-39 (d)</b>.
    /// </para>
    /// <para>
    /// A gradient stating neither is laid out as an unscaled <c>a:lin</c> at 0° — FS-19
    /// <b>OPEN-39 (g)</b>: the reading the reader already takes for an absent <c>@ang</c>, and FS-01
    /// <b>OPEN-29 (c)</b>'s for a cell gradient with no <c>@degree</c>.
    /// </para>
    /// </remarks>
    private GradientBandLayout Layout(GradientShading? shading)
    {
        switch (shading)
        {
            case GradientShading.Linear linear:
                return new GradientBandLayout.Linear(linear.Angle, linear.Scaled);

            case GradientShading.Path path:
                if (!string.Equals(path.Kind, "rect", StringComparison.Ordinal))
                {
                    Note(Rule.GradientContour, FeatureStatus.Approximated);
                }

                // Measured: without an a:fillToRect the first colour sits in the middle (OPEN-39 (h)).
                return new GradientBandLayout.Concentric(
                    path.FillToRect is null ? new GradientInsets(0.5, 0.5, 0.5, 0.5) : Insets(path.FillToRect));

            default:
                return new GradientBandLayout.Linear(0.0, Scaled: false);
        }
    }

    /// <summary>
    /// The rectangle the gradient is laid over: <paramref name="bounds"/>, or its <c>a:tileRect</c>.
    /// </summary>
    /// <remarks>
    /// §20.1.8.33: "with the tileRect element, it is possible to define a "tile" rectangle which is
    /// smaller than the bounding box. In this situation, the gradient fill is encompassed within the
    /// tile rectangle, and the tile rectangle is tiled across the bounding box". The gradient is laid
    /// over the tile as stated; the tiling is not drawn — <c>@flip</c>, which decides how a copy is
    /// mirrored, is not read by the model at all — and the box beyond the one tile takes the end
    /// bands' colours. A tile that contains the box needs no copy and is exact; one that does not, and
    /// one with no area (which is replaced by the box), are recorded: FS-19 <b>OPEN-39 (e)</b>.
    /// </remarks>
    private IrRect Tile(GradientRectangle? tile, IrRect bounds)
    {
        if (tile is not GradientRectangle stated)
        {
            return bounds;
        }

        if (Insets(stated).Of(bounds) is not IrRect laid || !(laid.W > 0.0) || !(laid.H > 0.0))
        {
            Note(Rule.GradientTile, FeatureStatus.Approximated);
            return bounds;
        }

        if (stated.Left > 0 || stated.Top > 0 || stated.Right > 0 || stated.Bottom > 0)
        {
            Note(Rule.GradientTile, FeatureStatus.Approximated);
        }

        return laid;
    }

    /// <summary>
    /// An <c>a:fillToRect</c> or <c>a:tileRect</c> as fractions — or no inset at all where the
    /// element is absent, which is <c>CT_RelativeRect</c>'s own default for each of its four
    /// attributes.
    /// </summary>
    private static GradientInsets Insets(GradientRectangle? rectangle)
    {
        if (rectangle is not GradientRectangle stated)
        {
            return default;
        }

        const double scale = DrawingMlColorTransforms.PercentageScale;
        return new GradientInsets(stated.Left / scale, stated.Top / scale, stated.Right / scale, stated.Bottom / scale);
    }

    /// <summary>The axis-aligned bounds of a rectangle's four corners under a transform.</summary>
    internal static IrRect Bounds(IrRect box, ShapeTransform transform)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;

        foreach ((double x, double y) in (ReadOnlySpan<(double X, double Y)>)
            [(box.X, box.Y), (box.X + box.W, box.Y), (box.X + box.W, box.Y + box.H), (box.X, box.Y + box.H)])
        {
            (double mx, double my) = transform.Apply(x, y);
            minX = Math.Min(minX, mx);
            minY = Math.Min(minY, my);
            maxX = Math.Max(maxX, mx);
            maxY = Math.Max(maxY, my);
        }

        return new IrRect(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>
    /// One band's polygons as one path — <c>M</c>, <c>L</c> …, <c>Z</c> per polygon — mapped through a
    /// transform: IR-RFC-001 §2.4's "one op, many closed subpaths".
    /// </summary>
    private static ImmutableArray<IrPathSeg> Segments(
        ImmutableArray<ImmutableArray<(double X, double Y)>> polygons,
        ShapeTransform transform)
    {
        ImmutableArray<IrPathSeg>.Builder path = ImmutableArray.CreateBuilder<IrPathSeg>();

        foreach (ImmutableArray<(double X, double Y)> polygon in polygons)
        {
            for (int at = 0; at < polygon.Length; at++)
            {
                (double x, double y) = transform.Apply(polygon[at].X, polygon[at].Y);
                path.Add(new IrPathSeg(at == 0 ? 'M' : 'L', [x, y]));
            }

            path.Add(new IrPathSeg('Z', []));
        }

        return path.ToImmutable();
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
    private ShapeStrokeStyle? Stroke(ShapeLine? line, ShapeGeometry? geometry, ReportLocation where)
    {
        // §5: what an `a:ln` leaves out is the style's, and the reader has put the two together. So a line
        // without a fill here has none in either, and it draws no stroke whatever its width.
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
            // §5's first row is stated over `ST_LineWidth`, which admits 0 upwards; `@w="-12700"`
            // is a width this table has no row for and a stroke this engine has no width to draw.
            // Reported rather than dropped in silence (FS-00 §3 R2): the file asked for a line and
            // there is none on the page, and OPEN-38 is the row that asks what Excel does with it.
            Note(Rule.LineWidthRefused, FeatureStatus.Approximated);
            Warn(
                ShapeWarnings.LineApproximated,
                [where.ObjectId ?? string.Empty, "@w is outside ST_LineWidth's non-negative range, so no stroke is drawn (FS-19 OPEN-38)"],
                where);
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
            widthPt == 0.0 ? HairlinePt : widthPt,
            Dash(line.Dash, line.Cap, widthPt, where),
            Cap(line.Cap),
            Join(line.Join, geometry),
            End(line.Head),
            End(line.Tail));
    }

    /// <summary>§5.1's array in sheet points, or empty for a continuous stroke.</summary>
    /// <remarks>
    /// <b>An array of nothing but zeros is emitted as no array at all.</b> Every entry below is a
    /// multiple of the line width, so <c>@w="0"</c> — which §5's own first row admits, and
    /// <c>ST_LineWidth</c> with it — takes any dash to <c>[0, 0, …]</c>: a pattern with no period,
    /// which FS-08 §7 admits as a list of non-negative lengths and which no renderer can step
    /// through. The ink is the same either way, because a dash of zero length draws nothing and a
    /// gap of zero hides nothing, so this is a representability guard and not a deviation — §5's
    /// prose carries it.
    /// </remarks>
    private ImmutableArray<double> Dash(LineDash? dash, LineCap? cap, double widthPt, ReportLocation where)
    {
        ImmutableArray<double> stated = Stated(dash, widthPt, where);
        if (!stated.Any(static entry => entry > 0.0))
        {
            return [];
        }

        // §5.1: a round or a square cap adds half a width at both ends of every dash, and Excel takes it
        // out of the dash again, so that the pattern keeps its length.
        return cap is LineCap.Round or LineCap.Square
            ? [.. stated.Select((entry, at) => at % 2 == 0 ? Math.Max(0.0, entry - widthPt) : entry + widthPt)]
            : stated;
    }

    /// <summary>§5.1's array as the file states it, before <see cref="Dash"/>'s zero guard.</summary>
    private ImmutableArray<double> Stated(LineDash? dash, double widthPt, ReportLocation where)
    {
        switch (dash)
        {
            case LineDash.Preset preset when ShapeStyleTables.TryDash(preset.Value, out ImmutableArray<double> multiples):
                // §5.1: the arrays, the phase and the caps are all Excel's, so nothing is approximated.
                return Multiplied(multiples, widthPt);

            case LineDash.Preset other:
                // A `@val` outside `ST_PresetLineDashVal`: §5.1 states no array for a twelfth, so the
                // stroke is continuous and the code says so.
                Note(Rule.DashPreset, FeatureStatus.Approximated);
                Warn(ShapeWarnings.DashPresetUnknown, [other.Value], where);
                return [];

            case LineDash.Custom custom:
                // §5's exact row: `ds/@d` and `@sp` are thousandths of a percent of the width.
                return Custom(custom.Stops, widthPt, where);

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

    /// <summary>§5's <c>a:custDash</c> row, with the range its own schema type states.</summary>
    /// <remarks>
    /// <b>A negative stop is refused rather than spent.</b> <c>ST_PositivePercentage</c> is the type
    /// <c>a:ds/@d</c> and <c>@sp</c> are declared with and it admits nothing below zero, while
    /// <c>DrawingMlReader.Percent</c> admits any signed <c>int32</c> — this is the first front that
    /// spends the value, so the range check belongs here. What it stops is not a wrong dash: a
    /// negative entry reaches <c>IrValidator</c> as <c>NegativeLength</c> (FS-08 §7) and
    /// <c>WorkbookConversion.WriteIr</c> throws, so the same workbook converts with <c>--emit-ir</c>
    /// and without it to two different answers. Dropping the whole array rather than the one stop
    /// keeps the pattern the file stated from being replaced by a shorter one nobody wrote.
    /// </remarks>
    private ImmutableArray<double> Custom(
        IReadOnlyList<DashStop> stops,
        double widthPt,
        ReportLocation where)
    {
        if (stops.Count == 0)
        {
            return [];
        }

        foreach (DashStop stop in stops)
        {
            if (stop.Dash >= 0 && stop.Space >= 0)
            {
                continue;
            }

            Note(Rule.DashRefused, FeatureStatus.Approximated);
            Warn(
                ShapeWarnings.LineApproximated,
                [where.ObjectId ?? string.Empty, "an a:custDash stop states a @d or @sp outside ST_PositivePercentage's range, so the dash is dropped and the stroke drawn continuous (FS-19 OPEN-38)"],
                where);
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

    /// <summary>§5.2's deviation for one shape's line ends — <b>once</b>, however many it states.</summary>
    /// <remarks>
    /// <b>Both ends in one row here, and the frame's cadence in <see cref="Warn"/>.</b> W4207's row
    /// says <em>per frame</em> and a frame can hold many shapes, so the join below covers one shape's
    /// two ends and <see cref="Warn"/> covers the frame's many shapes — the same answer §6 argues for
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

    private static IrLineJoin Join(LineJoinKind? join, ShapeGeometry? geometry) => join switch
    {
        // Its `@lim` is read and dropped (§5 rule 1).
        LineJoinKind.Miter => IrLineJoin.Miter,
        LineJoinKind.Bevel => IrLineJoin.Bevel,

        // `a:round`, and a line that names no join: Excel rounds the corners of all but some presets.
        _ => geometry is ShapeGeometry.Preset preset && ShapeStyleTables.IsPointed(preset.Name)
            ? IrLineJoin.Miter
            : IrLineJoin.Round,
    };

    /// <summary>§3's flip and rotation for one shape, composed onto the chain it sits in.</summary>
    private static ShapeTransform Place(IrRect box, ModelShapeTransform? xfrm, ShapeTransform outer)
    {
        bool flipH = xfrm?.FlipHorizontal ?? false;
        bool flipV = xfrm?.FlipVertical ?? false;
        double rotation = xfrm?.Rotation ?? 0;

        // §3: "the anchor places the frame in BOTH origin and extent" (OPEN-1, measured), so a
        // top-level frame's own `a:off`/`a:ext` are not read here — only its flip and its rotation.
        return ShapeTransform.Compose(outer, ShapeTransform.ForFrame(box, flipH, flipV, rotation));
    }

    /// <summary>§3's flip and rotation for a group, about the group box's centre.</summary>
    private static ShapeTransform Turned(ModelShapeTransform? xfrm, IrRect box)
    {
        bool flipH = xfrm?.FlipHorizontal ?? false;
        bool flipV = xfrm?.FlipVertical ?? false;
        double rotation = xfrm?.Rotation ?? 0;

        // Flip, then rotate — §3's measured order, stated for a shape and applied to a group by
        // §9.1's "the group's own `@flipH`, `@flipV` and `@rot` apply about the group box's centre
        // (§3)".
        return ShapeTransform.Compose(
            ShapeTransform.Rotate(rotation, box),
            ShapeTransform.Flip(flipH, flipV, box));
    }

    /// <summary>
    /// §9.1's child-space rectangle — <c>a:chOff</c> and <c>a:chExt</c>, in EMU — or
    /// <see langword="null"/> where the group states neither.
    /// </summary>
    /// <remarks>
    /// <b>There is no identity to fall back on, and that is the whole of this method's care.</b>
    /// §9.1's mapping carries a member's <c>a:off</c>/<c>a:ext</c> from child space — <b>EMU</b> —
    /// onto the group's box, which this module has already resolved to <b>points</b>; the two sides
    /// are in different units and the mapping is what converts them. A group that does not state
    /// both has no identity available: reading the group's own box as its child space makes
    /// <c>TryChildSpace</c> the identity over points and spends every member's EMU offset as
    /// if it were one, which is a factor of 12700 and puts the ink off the page. §9.1 states the
    /// mapping over <c>chOff</c> and <c>chExt</c> together, and both are <c>minOccurs="0"</c> in
    /// <c>CT_GroupTransform2D</c>, so a file stating neither — or one of the two — is valid and the
    /// document is silent about it. FS-19
    /// <b>OPEN-37</b> is the row, and the fallback until it is measured is <see cref="Group"/>'s.
    /// </remarks>
    private static IrRect? Child(ModelShapeTransform? xfrm)
    {
        if (xfrm?.ChildOffset is not EmuVector offset || xfrm.ChildExtent is not EmuVector extent)
        {
            return null;
        }

        return new IrRect(offset.XEmu, offset.YEmu, extent.XEmu, extent.YEmu);
    }

    /// <summary>
    /// One member's unturned box in group space: its <c>a:off</c>/<c>a:ext</c> through §9.1's map,
    /// which stretches the box Excel keeps a turned member by (<see cref="TurnedBox"/>).
    /// </summary>
    private static IrRect? Box(ModelShapeTransform? xfrm, ShapeTransform toGroup) =>
        xfrm is { Offset: { } offset, Extent: { } extent }
            ? TurnedBox.ThroughGroup(
                new IrRect(offset.XEmu, offset.YEmu, extent.XEmu, extent.YEmu), KeptTurn(xfrm), toGroup)
            : null;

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
        TextOrientation turnedText,
        ShapeFill? groupFill,
        ReportLocation where)
    {
        (FeatureStatus outerStatus, Rule outerRule) = (_status, _rule);
        (_status, _rule) = (FeatureStatus.Rendered, Rule.None);

        Group(nested, box, turned, turnedText, groupFill, where);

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

    /// <summary>
    /// §2.3 rule 6's <c>custGeom</c>, adapted onto the geometry engine's own definition. In a diagram that is
    /// scaled its lengths are scaled with it.
    /// </summary>
    private PresetGeometryDefinition Definition(ShapeGeometry.Custom custom) =>
        CustomGeometry.ToDefinition(
            [.. custom.Adjustments],
            [.. custom.Guides],
            custom.TextRectangle is GeometryRectangle rect
                ? new GeometryTextRect(rect.Left, rect.Top, rect.Right, rect.Bottom)
                : null,
            [.. custom.Paths.Select(Path)])
        with
        {
            UnitsPerPoint = CustomGeometry.UnitsPerPoint / _diagramScale,
        };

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
    /// Zero is the engine's "no declared grid" (FS-19 §2.3 rule 3 — the path is read in the shape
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

    /// <summary>
    /// <see cref="Rule.Gradient"/>'s sentence, with the band cap and the flattening tolerance read
    /// off the two constants that are them rather than restated beside them.
    /// </summary>
    private static readonly string GradientSentence = string.Create(
        CultureInfo.InvariantCulture,
        $"§4: a:gradFill is drawn as at most {GradientBands.MaxCount} bands of flat colour — each the "
            + $"stops' per-channel sRGB interpolation at the band's centre, clipped to the outline "
            + $"flattened at {BezierFlattening.TolerancePt} pt — because the IR has no gradient "
            + $"(FS-08 §3.2); W4202 carries how many were drawn.");

    private static string Sentence(Rule rule) => rule switch
    {
        Rule.GeometryOther =>
            "§2.1: the a:prstGeom/@prst is outside FS-19 §2.2's tier-1 table, so nothing is drawn "
            + "in the outline; the preset is named in W4201 and the frame's text body is unaffected.",
        Rule.GeometryRefused =>
            "§2.3 rule 7: a guide of this shape's geometry could not be evaluated, so the whole "
            + "outline is dropped rather than half of it; W4210 names the rule that refused.",
        Rule.DegenerateGroup =>
            "§9.1: the group's a:chExt gives the child-space mapping no finite scale or takes its members "
            + "out of reach of any page, so neither the group nor its members are drawn.",
        Rule.NoChildSpace =>
            "§9.1: the group does not state both a:chOff and a:chExt, and §9.1 states its members' "
            + "mapping over those two together, so no member of it is placed and none is drawn "
            + "(OPEN-37).",
        Rule.DiagramSize =>
            "§9.4: the finished drawing of the diagram reaches far out of its frame, so it was made for a frame "
            + "of another size. It is drawn as it stands, where Excel lays the diagram out anew for the frame.",
        Rule.PictureFill =>
            "§4.2: the picture of an a:blipFill cannot be read — its a:blip names no part of the file, or one "
            + "whose bytes are no picture this release draws — so the shape is drawn without its fill.",
        Rule.PictureEffect =>
            "§4.2: the a:blip of the picture fill carries an effect with no stated rule, such as a duotone, so "
            + "the picture is drawn in its own colours.",
        Rule.GradientStops =>
            "§4: the a:gradFill states fewer than two usable stops, so there is no ramp to band — one "
            + "stop is drawn as its own solid colour and none as no fill, FS-01 OPEN-29 (f)'s reading "
            + "(OPEN-39).",
        Rule.GradientContour =>
            "§4: an a:path gradient whose @path is not rect is banded on rect's concentric rectangles "
            + "toward its a:fillToRect, where Excel paints circles round the middle or follows the "
            + "outline (OPEN-39).",
        Rule.GradientTile =>
            "§4: the a:tileRect is laid once and not repeated across the shape's box, where Excel puts "
            + "mirrored copies beside it; the box beyond the tile takes the end bands' colours, and a "
            + "tile with no area is replaced by the box (OPEN-39).",
        Rule.Gradient => GradientSentence,
        Rule.Pattern =>
            "§4.1: a:pattFill is blended flat at its measured coverage — out = fg×c + bg×(1−c) per "
            + "sRGB channel — so the colour is right and the texture is not drawn.",
        Rule.LineWidthRefused =>
            "§5: the a:ln states a @w outside ST_LineWidth's non-negative range, so there is no "
            + "width to stroke at and no stroke is drawn; the shape keeps its fill (OPEN-38).",
        Rule.DashRefused =>
            "§5: an a:custDash stop states a @d or @sp outside ST_PositivePercentage's range, so "
            + "the dash is dropped and the stroke is drawn continuous at its stated width (OPEN-38).",
        Rule.LineGradient =>
            "§5: a:gradFill inside a:ln is drawn as one solid colour — FS-01 §6.5's M1 rule, the "
            + "stops interpolated at position 0.5 — because an IR stroke has one colour (OPEN-40).",
        Rule.Arrowhead =>
            "§5.2: the line end is drawn from §5.3's outline table; W4207 carries which of the two "
            + "arms this frame reached.",
        Rule.DashPreset =>
            "§5.1: the a:prstDash/@val is none of the eleven the schema lists, so the stroke is drawn "
            + "continuous.",
        Rule.CompoundLine =>
            "§5: @cmpd other than sng, or @algn=\"in\", is drawn as one centred stroke at the "
            + "stated width.",
        Rule.Effects =>
            "§6: the shape carries an effect that is not drawn — a blur, a fill overlay, a preset shadow, a "
            + "reflection that is not mirrored straight down, a:scene3d, a:sp3d, an effect of a whole group, the "
            + "reflection of a text, or any effect of one without a shape around it — and keeps its fill, its "
            + "line, its text and the other effects.",
        Rule.Placeholder =>
            "§4: a style-matrix template's `phClr` was never substituted, because the "
            + "a:fillRef / a:lnRef that brought the template in stated no colour of its own. The "
            + "element names no colour and nothing is painted for it.",
        Rule.ColorTransform =>
            "§4: a colour of this frame carries a child transform with no value or no rule (FS-01 "
            + "§6.7.2), so the colour is the one the remaining transforms produced.",
        Rule.Adjust =>
            "§2.3 rule 2: an a:avLst entry states a formula rather than a literal, so the preset's "
            + "own default adjust value is drawn.",
        Rule.Diagram =>
            "§9.4: the diagram is drawn from the finished drawing the file brings, scaled to its frame. Excel "
            + "lays a diagram out anew for the size it prints at, so a text of it can be a point or two larger "
            + "or smaller there and break elsewhere, and a shape stand a little apart.",
        _ => string.Empty,
    };

    private static string RenderedDetail() =>
        "§2-§5: the frame is drawn from the rules FS-19 states exactly — its geometry, its fill "
        + "and its line, in the rectangle FS-03 §14 resolves its anchor to. Nothing about it is "
        + "approximated, reduced or unsupported.";

    /// <summary>Raises one W42xx row at its own severity and its own cadence, both FS-19's.</summary>
    /// <remarks>
    /// <b>The cadence is why this is a method and not a call to <see cref="ReportBuilder.Warn"/>.</b>
    /// A painter is one anchored frame, and a frame is a whole subtree: a group holding two shadowed
    /// members reaches §6's rule twice and a group holding two tier-2 presets reaches §2.1's twice.
    /// FS-19's table answers that in its <em>When</em> column — the rows marked <em>per frame</em>
    /// are raised once however many shapes inside it fire, and the rows that state no cadence carry
    /// an <c>{objectId}</c> and are raised at the object their sentence names, which inside a group
    /// is the member. The first firing's arguments are the ones reported, for the reason
    /// <see cref="Rule"/> gives about a <c>detail</c>: FS-09 §6 keeps the first and aggregates the
    /// rest under it, so a second row varying only in its arguments describes one shape and not the
    /// frame.
    /// </remarks>
    private void Warn(string code, object?[] args, ReportLocation where)
    {
        if (ShapeWarnings.Cadence(code) == ShapeWarningCadence.PerFrame && !_raised.Add(code))
        {
            return;
        }

        _report.Warn(code, ShapeWarnings.Severity(code), args, where);
    }

    /// <summary>
    /// §2.1's second arm as its own registry row — <b>once for the frame</b>, at its own location.
    /// </summary>
    /// <remarks>
    /// Deferred to the end of <see cref="Run"/> rather than written where the preset was refused,
    /// because §9.3 gives a group member no registry row of its own and §11 opens with "one
    /// occurrence per frame per id": a group holding two tier-2 members is one frame that lost two
    /// outlines, not two frames. The preset named is the first one refused, which is the same choice
    /// W4201 makes and for the same reason.
    /// </remarks>
    private void EmitGeometryOther(string preset) => _report.Add(
        Features.F_LAY_ShapeGeometryOther,
        FeatureStatus.Unsupported,
        _where,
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

            case DrawingFrameKind.GraphicFrame:
                EmitDiagram(status, where, detail);
                break;

            default:
                break;
        }

        void Add([FeatureId] string featureId) => _report.Add(featureId, status, where, detail);
    }

    /// <summary>§9.4's occurrence of one diagram, anchored or standing in a group.</summary>
    private void EmitDiagram(FeatureStatus status, ReportLocation where, string detail) =>
        _report.Add(Features.F_LAY_Smartart, status, where, detail);

    /// <summary>
    /// Records one §7 rule firing in one shape's body: the frame's text grade takes the worst status
    /// and the first rule, and the shape whose body it is gets its W4209 — once per rule.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="where">The shape's location — the member's, inside a group.</param>
    /// <remarks>
    /// <b>W4209's cadence is the object's</b>, FS-19's Warning-codes section's reading of a row that
    /// states none: the row carries an <c>{objectId}</c> and is raised at the object it names. So two
    /// members of one group with justified paragraphs are two rows, and one body with three justified
    /// paragraphs is one — the same sentence about the same shape is not a second sentence.
    /// </remarks>
    private void NoteText(ShapeTextRule rule, ReportLocation where)
    {
        if (rule < _textRule)
        {
            _textRule = rule;
        }

        FeatureStatus status = ShapeTextRules.StatusOf(rule);
        _textStatus = (_textStatus, status) switch
        {
            (FeatureStatus.Unsupported, _) or (_, FeatureStatus.Unsupported) => FeatureStatus.Unsupported,
            (FeatureStatus.Approximated, _) or (_, FeatureStatus.Approximated) => FeatureStatus.Approximated,
            _ => FeatureStatus.Rendered,
        };

        if (ShapeTextRules.Reading(rule) is string reading && _textWarned.Add((where.ObjectId, rule)))
        {
            Warn(ShapeWarnings.TextApproximated, [where.ObjectId ?? string.Empty, reading], where);
        }
    }

    /// <summary>§11's <c>F-LAY-textbox</c> occurrence for this frame — once, at the frame's location.</summary>
    /// <param name="status">The grade.</param>
    /// <param name="detail">The sentence of the rule that decided it.</param>
    /// <remarks>
    /// <b>The frame's location, whichever shape holds the body.</b> §9.3 gives a group member no
    /// registry row of its own, and §11 is one occurrence per frame per id: a group holding a text box
    /// is one <c>F-LAY-group-shape</c> and one <c>F-LAY-textbox</c>, both about the anchored frame.
    /// Which member's body a rule reached is W4209's to say, and it says so by the member's name.
    /// </remarks>
    private void EmitText(FeatureStatus status, string detail) =>
        _report.Add(Features.F_LAY_Textbox, status, _where, detail);

    /// <summary>
    /// Whether a frame's content carries a body that draws — anywhere in its subtree but under a
    /// hidden member, which the walk never enters (§9.3).
    /// </summary>
    private static bool HasText(DrawingContent? content) => content switch
    {
        ShapeContent shape => ShapeTextRules.Draws(shape.Text),
        GroupContent group => group.Members.Any(static member => !member.Hidden && HasText(member.Content)),
        DiagramContent diagram => diagram.Members.Any(static member => !member.Hidden && HasText(member.Content)),
        _ => false,
    };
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

/// <summary>What the charts standing in a sheet's groups are drawn with (FS-19 §9.3).</summary>
/// <param name="Sheet">The sheet.</param>
/// <param name="Painter">The run's chart painter, the one an anchored chart goes to.</param>
internal sealed record GroupedCharts(Sheet Sheet, IChartFramePainter Painter);
