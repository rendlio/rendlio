using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// Accumulates one element's geometry as FS-08 §3.1 path segments, applying the CTM on the way in
/// — FS-01 §2.1.1's "flattened into the emitted coordinates", at the one point where a coordinate
/// stops being the file's and becomes the IR's.
/// </summary>
/// <remarks>
/// <para>Callers work in <b>user units</b> and never see points; this type owns the only
/// multiplication by the CTM, so there is no path by which a coordinate could reach
/// <see cref="IrPathSeg"/> untransformed or transformed twice.</para>
/// <para>It also carries the two things the traversal needs about a shape once it is flattened:
/// the segment budget (<see cref="SvgLimits.MaxPathSegments"/>), counted here because this is where
/// arc splitting turns one command into many; and the bounding box, which FS-01 §2.1.1's
/// group-opacity row needs to decide whether two children overlap. The box is taken over the
/// <em>control points</em> rather than over the curve, which over-estimates — deliberately, and in
/// the direction §2.1.1 asks for: "the error is one-sided by construction — a false positive costs
/// a W4105 on a picture that was exact, where a false negative would be the silent deviation FS-09
/// §3 does not allow".</para>
/// </remarks>
internal sealed class SvgPathBuilder
{
    private readonly List<IrPathSeg> _segments = [];
    private readonly SvgAffine _ctm;
    private readonly int _maximumSegments;

    private double _minX = double.PositiveInfinity;
    private double _minY = double.PositiveInfinity;
    private double _maxX = double.NegativeInfinity;
    private double _maxY = double.NegativeInfinity;
    private bool _overflowed;
    private bool _nonFinite;

    /// <summary>Creates a builder for one element.</summary>
    /// <param name="ctm">The map from this element's user space to points.</param>
    /// <param name="maximumSegments">
    /// How many segments may still be emitted across the whole picture — the caller's remaining
    /// budget, not this element's share of it.
    /// </param>
    internal SvgPathBuilder(SvgAffine ctm, int maximumSegments)
    {
        _ctm = ctm;
        _maximumSegments = maximumSegments;
    }

    /// <summary>Whether the segment budget ran out. A builder that overflowed emits nothing more.</summary>
    internal bool Overflowed => _overflowed;

    /// <summary>
    /// Whether a coordinate came out non-finite once the CTM was applied, so the path was
    /// abandoned.
    /// </summary>
    /// <remarks>
    /// Kept apart from <see cref="Overflowed"/> because the two are different sentences about the
    /// picture and take different construct names: a segment budget is a cap the host chose, and
    /// this is arithmetic the document forced. Reporting a denormal <c>viewBox</c> as
    /// <c>limit:path-segments</c> would send a reader to <see cref="SvgLimits"/> for a value no
    /// limit produced.
    /// </remarks>
    internal bool NonFinite => _nonFinite;

    /// <summary>Whether the path has been abandoned, for either reason. Emits nothing more.</summary>
    private bool Abandoned => _overflowed || _nonFinite;

    /// <summary>Whether anything has been emitted.</summary>
    internal bool IsEmpty => _segments.Count == 0;

    /// <summary>How many segments this builder has emitted.</summary>
    internal int Count => _segments.Count;

    /// <summary>The segments, in emission order.</summary>
    /// <returns>The list; the caller takes ownership and the builder is not used again.</returns>
    internal IrPathSeg[] ToPath() => [.. _segments];

    /// <summary>
    /// The bounding box of everything emitted, in points, or <see langword="null"/> when nothing
    /// was.
    /// </summary>
    /// <returns>The box, with width and height never negative.</returns>
    internal IrRect? Bounds() =>
        _minX > _maxX ? null : new IrRect(_minX, _minY, _maxX - _minX, _maxY - _minY);

    /// <summary>Starts a new subpath.</summary>
    /// <param name="x">User-space x.</param>
    /// <param name="y">User-space y.</param>
    internal void MoveTo(double x, double y) => Emit('M', x, y);

    /// <summary>Draws a straight segment to a point.</summary>
    /// <param name="x">User-space x.</param>
    /// <param name="y">User-space y.</param>
    internal void LineTo(double x, double y) => Emit('L', x, y);

    /// <summary>Draws a cubic segment.</summary>
    /// <param name="c1x">First control point, user-space x.</param>
    /// <param name="c1y">First control point, user-space y.</param>
    /// <param name="c2x">Second control point, user-space x.</param>
    /// <param name="c2y">Second control point, user-space y.</param>
    /// <param name="x">End point, user-space x.</param>
    /// <param name="y">End point, user-space y.</param>
    internal void CurveTo(double c1x, double c1y, double c2x, double c2y, double x, double y) =>
        Emit('C', c1x, c1y, c2x, c2y, x, y);

    /// <summary>Closes the current subpath.</summary>
    internal void Close() => Emit('Z');

    /// <summary>
    /// Draws one arc, split and flattened by FS-01 §2.1.1's arc rule
    /// (<see cref="SvgArcs"/>), from the current point to
    /// (<paramref name="x2"/>, <paramref name="y2"/>).
    /// </summary>
    /// <param name="x1">Start x, user units — the current point.</param>
    /// <param name="y1">Start y, user units.</param>
    /// <param name="x2">End x, user units.</param>
    /// <param name="y2">End y, user units.</param>
    /// <param name="rx">The command's <c>rx</c>.</param>
    /// <param name="ry">The command's <c>ry</c>.</param>
    /// <param name="rotationDegrees">The command's <c>x-axis-rotation</c>, degrees.</param>
    /// <param name="largeArc">The command's large-arc flag.</param>
    /// <param name="sweep">The command's sweep flag.</param>
    internal void ArcTo(
        double x1,
        double y1,
        double x2,
        double y2,
        double rx,
        double ry,
        double rotationDegrees,
        bool largeArc,
        bool sweep)
    {
        SvgArcs.CentreArc? centre =
            SvgArcs.ToCentreForm(x1, y1, x2, y2, rx, ry, rotationDegrees, largeArc, sweep);

        if (centre is null)
        {
            // F.6.2: coincident endpoints omit the segment entirely; a zero radius is a line. The
            // first case leaves the current point where it was, which a LineTo to the same point
            // also does, so one arm serves both.
            if (x1 != x2 || y1 != y2)
            {
                LineTo(x2, y2);
            }

            return;
        }

        Sweep(centre.Value, SvgArcs.SegmentCount(centre.Value, _ctm), x2, y2);
    }

    /// <summary>
    /// Draws a complete ellipse as its own subpath, split by the same arc rule — the form
    /// <c>circle</c> and <c>ellipse</c> take, whose sweep is a full turn and which therefore cannot
    /// be written as a single <c>A</c> command.
    /// </summary>
    /// <remarks>
    /// The start point is (<c>cx + rx</c>, <c>cy</c>) and the direction is SVG 2's shape-to-path
    /// equivalence for <c>circle</c> and <c>ellipse</c>: positive sweep, which is clockwise on
    /// screen because +y is down. A closed curve has to start somewhere and that is where the
    /// specification starts it.
    /// </remarks>
    /// <param name="cx">Centre x, user units.</param>
    /// <param name="cy">Centre y, user units.</param>
    /// <param name="rx">The x semi-axis, user units; must be positive.</param>
    /// <param name="ry">The y semi-axis, user units; must be positive.</param>
    internal void Ellipse(double cx, double cy, double rx, double ry)
    {
        var arc = new SvgArcs.CentreArc(cx, cy, rx, ry, 0, 0, 2 * Math.PI);

        MoveTo(cx + rx, cy);
        Sweep(arc, SvgArcs.SegmentCount(arc, _ctm), cx + rx, cy);
        Close();
    }

    /// <summary>
    /// Draws one corner of a rounded <c>rect</c>: a quarter of an axis-aligned ellipse, under the
    /// same arc rule as everything else.
    /// </summary>
    /// <param name="centreX">The corner ellipse's centre x, user units.</param>
    /// <param name="centreY">The corner ellipse's centre y, user units.</param>
    /// <param name="rx">The x semi-axis, user units.</param>
    /// <param name="ry">The y semi-axis, user units.</param>
    /// <param name="startAngle">The quarter's start angle, radians.</param>
    /// <param name="endX">The corner's end point, user-space x — emitted exactly.</param>
    /// <param name="endY">The corner's end point, user-space y — emitted exactly.</param>
    internal void CornerArc(
        double centreX,
        double centreY,
        double rx,
        double ry,
        double startAngle,
        double endX,
        double endY)
    {
        var arc = new SvgArcs.CentreArc(centreX, centreY, rx, ry, 0, startAngle, Math.PI / 2);
        Sweep(arc, SvgArcs.SegmentCount(arc, _ctm), endX, endY);
    }

    /// <summary>
    /// Emits <paramref name="segmentCount"/> equal cubics over <paramref name="arc"/>, forcing the
    /// last one to land on the caller's own end point rather than on the one the parameterisation
    /// recomputes.
    /// </summary>
    /// <remarks>
    /// The forcing matters. F.6.5's centre form is derived <em>from</em> the endpoints, so
    /// re-deriving the last point from θ₁ + Δθ gives the same place to within rounding — and
    /// "to within rounding" is how a closed subpath acquires a hairline gap. Taking the endpoint
    /// the command wrote makes a path that closes in the file close in the IR.
    /// </remarks>
    private void Sweep(SvgArcs.CentreArc arc, int segmentCount, double endX, double endY)
    {
        SvgAffine toUser = SvgArcs.UnitCircleToUserSpace(arc);
        double segmentAngle = arc.SweepAngle / segmentCount;

        for (int i = 0; i < segmentCount; i++)
        {
            if (Abandoned)
            {
                return;
            }

            (double c1x, double c1y, double c2x, double c2y, double unitEndX, double unitEndY) =
                SvgArcs.UnitSegment(arc.StartAngle + (i * segmentAngle), segmentAngle);

            (double p1x, double p1y) = toUser.Apply(c1x, c1y);
            (double p2x, double p2y) = toUser.Apply(c2x, c2y);
            (double px, double py) = toUser.Apply(unitEndX, unitEndY);

            bool last = i == segmentCount - 1;
            CurveTo(p1x, p1y, p2x, p2y, last ? endX : px, last ? endY : py);
        }
    }

    private void Emit(char command, params double[] userCoordinates)
    {
        if (Abandoned)
        {
            return;
        }

        if (_segments.Count >= _maximumSegments)
        {
            _overflowed = true;
            _segments.Clear();
            return;
        }

        double[] points = new double[userCoordinates.Length];
        for (int i = 0; i < userCoordinates.Length; i += 2)
        {
            (double x, double y) = _ctm.Apply(userCoordinates[i], userCoordinates[i + 1]);

            // SvgNumbers.TryReadNumber refuses a non-finite LITERAL, for the reason its remarks
            // give; the same value is reachable by ARITHMETIC, and this is that path. A denormal
            // viewBox in a point-sized frame gives a viewport scale around 1e302, after which an
            // ordinary coordinate maps to +/-infinity, and infinity times a zero shear term is
            // NaN. Either would reach IrFillPathOp/IrStrokePathOp with outcome Rendered and an
            // empty findings list, leaving IrValidator.CheckPath to reject the whole document far
            // from the cause -- so the picture takes section 2.1.1's not-carried path here, where
            // the element that produced it can still be named. A number no page can hold (PageReach)
            // is no better than an infinity: the validator refuses that as well, and so does the PDF.
            if (!PageReach.Holds(x) || !PageReach.Holds(y))
            {
                _nonFinite = true;
                _segments.Clear();
                return;
            }

            points[i] = x;
            points[i + 1] = y;

            _minX = Math.Min(_minX, x);
            _minY = Math.Min(_minY, y);
            _maxX = Math.Max(_maxX, x);
            _maxY = Math.Max(_maxY, y);
        }

        _segments.Add(new IrPathSeg(command, points));
    }
}
