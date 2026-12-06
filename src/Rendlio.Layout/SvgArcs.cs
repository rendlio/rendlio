namespace Rendlio.Layout;

/// <summary>
/// FS-01 §2.1.1's <b>arc rule</b>, which is normative and is the whole of why an SVG arc earns
/// status <c>rendered</c> rather than <c>approximated</c>.
/// </summary>
/// <remarks>
/// <para><b>What SVG 1.1 supplies and what it does not.</b> Appendix F.6.5 converts an
/// <c>A</c>/<c>a</c> command's <em>endpoint</em> parameters to the <em>centre</em> form — centre,
/// <c>rx</c>, <c>ry</c>, the x-axis rotation φ, a start angle θ₁ and a sweep Δθ — and stops. It
/// produces no cubics. FS-08 §3.1's <see cref="Rendlio.Ir.IrPathSeg"/> has no arc ("arcs are
/// pre-flattened to cubics by producers"), so the flattening is this engine's to fix, and an
/// unfixed flattening would leave two free parameters — how the sweep is split, and the
/// control-point magnitude — that would move the emitted bytes between one build and the next.
/// §2.1.1 fixes both, and this type is that text in code.</para>
/// <para><b>The rule, verbatim.</b></para>
/// <list type="number">
/// <item>Take F.6.5's centre form. Split the sweep into <c>n = ceil(|Δθ| / θmax)</c> <b>equal</b>
/// segments of <c>θseg = Δθ / n</c>.</item>
/// <item>Emit each segment as one cubic whose control points lie at distance
/// <c>k = (4/3)·tan(θseg/4)</c> along the tangents at its two ends, in the parameter space of the
/// <b>unrotated unit circle</b> — before <c>rx</c>/<c>ry</c>, φ and the CTM are applied.</item>
/// <item><c>θmax = 90° · min(1, (q / (E₉₀·R))^(1/6))</c>, where <c>q</c> = <see cref="Quantum"/> is
/// FS-08 §6.1 rule 6's coordinate quantum, <c>E₉₀</c> = <see cref="NinetyDegreeResidual"/> is the
/// maximum radial residual of a 90° segment as a fraction of its radius, and <c>R</c> bounds the
/// arc's radius in points <b>after</b> the CTM.</item>
/// </list>
/// <para><b>Why that earns the grade.</b> Rule 3 splits until the emitted curve is nowhere further
/// from the true arc than the quantum every emitted coordinate is rounded to, so the deviation is
/// at most one unit in the last place the IR can write and there is no deviation left to report.
/// A fixed 90° split would not earn it: its residual on a 96 pt radius is 0.0262 pt, 262 times the
/// quantum. That is why the split is by the bound and not by a number.</para>
/// <para><b>On transcendental arithmetic, which this file cannot avoid.</b>
/// <c>Rendlio.Layout.DegreeTrig</c> and <c>Rendlio.Ir.SyntheticStyle</c> both refuse the host's
/// libm for a <em>fixed</em> angle, because .NET's transcendental functions are the platform's and
/// are not required to be correctly rounded. Neither refusal is available here: <c>rotate(a)</c>
/// admits any real angle and an arc's θ₁/Δθ are computed from the file's own coordinates, so there
/// is no finite table to write and §2.1.1's own rule names <c>tan</c> and a sixth root. What
/// contains the exposure is the quantum: every emitted coordinate is rounded to 1e-4 pt by FS-08
/// §6.1 rule 6, twelve orders of magnitude above a last-place disagreement, and unlike a ceiling
/// that rounding has slack on both sides. The one place a last place can still be decisive is
/// <c>n</c> itself — <c>ceil</c> has no slack — and FS-07 §8's cross-platform compare is the guard
/// that would see it.</para>
/// </remarks>
internal static class SvgArcs
{
    /// <summary>FS-08 §6.1 rule 6's coordinate quantum, pt — <c>q</c> in the rule above.</summary>
    internal const double Quantum = 1e-4;

    /// <summary>
    /// <c>E₉₀</c>: the maximum radial residual of one 90° cubic segment of the
    /// <c>k = (4/3)·tan(θ/4)</c> family, as a fraction of the radius.
    /// </summary>
    /// <remarks>
    /// A property of the construction rather than a reading off any oracle, and re-derivable in
    /// ten lines by sampling the cubic against the unit circle — which is what
    /// <c>SvgArcRuleTests</c> does rather than transcribing this number a second time.
    /// </remarks>
    internal const double NinetyDegreeResidual = 2.7253e-4;

    /// <summary>The largest segment the rule ever emits, in radians — a quarter turn.</summary>
    private const double QuarterTurn = Math.PI / 2;

    /// <summary>The exponent of rule 3's sixth root: the residual of the k-family falls as θ⁶.</summary>
    private const double ResidualOrder = 6.0;

    /// <summary>
    /// One arc in the centre form F.6.5 produces, in the user space the command was written in.
    /// </summary>
    /// <param name="CentreX">Centre x, user units.</param>
    /// <param name="CentreY">Centre y, user units.</param>
    /// <param name="RadiusX">The x semi-axis, user units; already corrected per F.6.6.2.</param>
    /// <param name="RadiusY">The y semi-axis, user units; already corrected per F.6.6.2.</param>
    /// <param name="RotationRadians">The x-axis rotation φ.</param>
    /// <param name="StartAngle">θ₁, radians, in the unrotated unit-circle parameter space.</param>
    /// <param name="SweepAngle">Δθ, radians, signed.</param>
    internal readonly record struct CentreArc(
        double CentreX,
        double CentreY,
        double RadiusX,
        double RadiusY,
        double RotationRadians,
        double StartAngle,
        double SweepAngle);

    /// <summary>
    /// SVG 1.1 F.6.5's endpoint-to-centre conversion, with F.6.6's out-of-range corrections
    /// applied: negative radii take their absolute value and a radius pair too small to span the
    /// chord is scaled up until it can.
    /// </summary>
    /// <param name="x1">Start x, user units.</param>
    /// <param name="y1">Start y, user units.</param>
    /// <param name="x2">End x, user units.</param>
    /// <param name="y2">End y, user units.</param>
    /// <param name="rx">The command's <c>rx</c>.</param>
    /// <param name="ry">The command's <c>ry</c>.</param>
    /// <param name="rotationDegrees">The command's <c>x-axis-rotation</c>, degrees.</param>
    /// <param name="largeArc">The command's large-arc flag.</param>
    /// <param name="sweep">The command's sweep flag.</param>
    /// <returns>
    /// The centre form, or <see langword="null"/> when F.6.2 says the arc degenerates: the two
    /// endpoints coincide (the segment is omitted entirely) or a radius is zero (the segment is a
    /// straight line). The caller distinguishes the two by comparing the endpoints itself.
    /// </returns>
    internal static CentreArc? ToCentreForm(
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
        // F.6.2: coincident endpoints omit the segment; a zero radius draws a line. Both are
        // "there is no ellipse here", which is what the null answers.
        if ((x1 == x2 && y1 == y2) || rx == 0 || ry == 0)
        {
            return null;
        }

        // F.6.6.1: the sign of a radius carries no information.
        rx = Math.Abs(rx);
        ry = Math.Abs(ry);

        double phi = rotationDegrees * Math.PI / 180.0;
        double cosPhi = Math.Cos(phi);
        double sinPhi = Math.Sin(phi);

        // F.6.5 step 1 — the chord midpoint, in the ellipse's own frame.
        double halfDx = (x1 - x2) / 2;
        double halfDy = (y1 - y2) / 2;
        double x1p = (cosPhi * halfDx) + (sinPhi * halfDy);
        double y1p = (-sinPhi * halfDx) + (cosPhi * halfDy);

        // F.6.6.2: scale the radii up together until the ellipse can reach both endpoints. Without
        // this the square root in step 2 is of a negative number for every under-sized radius pair,
        // which is a shape a real file writes when a path is scaled down after it was authored.
        double lambda = ((x1p * x1p) / (rx * rx)) + ((y1p * y1p) / (ry * ry));
        if (lambda > 1)
        {
            double correction = Math.Sqrt(lambda);
            rx *= correction;
            ry *= correction;
        }

        // F.6.5 step 2 — the centre in the ellipse's frame. The two flags choose between the two
        // ellipses through the endpoints; they only ever pick the sign.
        double rxSquared = rx * rx;
        double rySquared = ry * ry;
        double numerator = (rxSquared * rySquared) - (rxSquared * y1p * y1p) - (rySquared * x1p * x1p);
        double denominator = (rxSquared * y1p * y1p) + (rySquared * x1p * x1p);

        // Clamped at zero against the rounding F.6.6.2's correction leaves behind: after scaling by
        // exactly sqrt(lambda) the numerator is zero in exact arithmetic and a few ulps either side
        // in binary64, and the negative side would make the root NaN.
        double factor = Math.Sqrt(Math.Max(0.0, numerator / denominator));
        if (largeArc == sweep)
        {
            factor = -factor;
        }

        double cxp = factor * rx * y1p / ry;
        double cyp = -factor * ry * x1p / rx;

        // F.6.5 step 3 — back to user space.
        double cx = (cosPhi * cxp) - (sinPhi * cyp) + ((x1 + x2) / 2);
        double cy = (sinPhi * cxp) + (cosPhi * cyp) + ((y1 + y2) / 2);

        // F.6.5 step 4 — the two angles, in the unrotated unit-circle parameter space that step 2
        // of the arc rule emits its control points in.
        double startUx = (x1p - cxp) / rx;
        double startUy = (y1p - cyp) / ry;
        double endUx = (-x1p - cxp) / rx;
        double endUy = (-y1p - cyp) / ry;

        double theta1 = Angle(1, 0, startUx, startUy);
        double delta = Angle(startUx, startUy, endUx, endUy);

        // F.6.5 step 4's last clause: the sweep flag decides which way round, and the raw angle
        // between two vectors is always the short way.
        if (!sweep && delta > 0)
        {
            delta -= 2 * Math.PI;
        }
        else if (sweep && delta < 0)
        {
            delta += 2 * Math.PI;
        }

        return new CentreArc(cx, cy, rx, ry, phi, theta1, delta);
    }

    /// <summary>
    /// The arc rule's steps 1–3: how many equal cubic segments <paramref name="arc"/> is split
    /// into so that its residual is inside <see cref="Quantum"/> once <paramref name="ctm"/> has
    /// been applied.
    /// </summary>
    /// <param name="arc">The centre form.</param>
    /// <param name="ctm">The map from this arc's user space to points.</param>
    /// <returns>The segment count, at least 1.</returns>
    internal static int SegmentCount(CentreArc arc, SvgAffine ctm)
    {
        // R — "max(rx, ry) times the larger singular value of the CTM's 2x2 linear part". The
        // larger singular value is the most the map can stretch any direction, so R is an upper
        // bound on the arc's radius in points however the ellipse happens to be oriented under it.
        double radius = Math.Max(arc.RadiusX, arc.RadiusY) * ctm.SingularValues().Max;

        return SegmentCountForSweep(arc.SweepAngle, radius);
    }

    /// <summary>
    /// The arc rule's step 3 and step 1, over a sweep and an already-bounded radius — the form the
    /// basic shapes need, whose radius is known directly rather than through a centre form.
    /// </summary>
    /// <param name="sweepAngle">Δθ, radians, signed.</param>
    /// <param name="radiusPt">
    /// <c>R</c>: a bound on the arc's radius in points after the CTM.
    /// </param>
    /// <returns>The segment count, at least 1.</returns>
    internal static int SegmentCountForSweep(double sweepAngle, double radiusPt)
    {
        double sweep = Math.Abs(sweepAngle);
        if (!double.IsFinite(sweep) || sweep <= 0)
        {
            return 1;
        }

        // theta-max = 90 degrees * min(1, (q / (E90*R))^(1/6)). The guard is the min itself read
        // forward: when E90*R is at or below the quantum the ratio is at least 1, the min is 1, and
        // a quarter turn is already inside the bound — which is also the arm that takes R = 0
        // without dividing by it.
        double scaledResidual = NinetyDegreeResidual * radiusPt;
        double thetaMax = scaledResidual <= Quantum
            ? QuarterTurn
            : QuarterTurn * Math.Pow(Quantum / scaledResidual, 1.0 / ResidualOrder);

        double count = Math.Ceiling(sweep / thetaMax);

        // The cast is safe for every arc a document can express: a full turn at the largest radius
        // a PDF page admits is 24 segments, and thetaMax falls only as the sixth root of the
        // radius, so reaching int.MaxValue would need a radius past the range of a double.
        return count >= 1 && count <= int.MaxValue ? (int)count : 1;
    }

    /// <summary>
    /// The arc rule's step 2: the cubic control points of one equal segment, in the parameter space
    /// of the unrotated unit circle.
    /// </summary>
    /// <param name="startAngle">The segment's start angle, radians.</param>
    /// <param name="segmentAngle">
    /// <c>θseg</c>, radians, signed — the sweep of this one segment, not of the whole arc.
    /// </param>
    /// <returns>
    /// The three points after the current point: the two control points and the end point, each on
    /// the unit circle's own axes. The caller maps them through
    /// <see cref="UnitCircleToUserSpace(CentreArc)"/> composed with the CTM.
    /// </returns>
    internal static (double C1X, double C1Y, double C2X, double C2Y, double EndX, double EndY) UnitSegment(
        double startAngle,
        double segmentAngle)
    {
        double endAngle = startAngle + segmentAngle;

        double cosStart = Math.Cos(startAngle);
        double sinStart = Math.Sin(startAngle);
        double cosEnd = Math.Cos(endAngle);
        double sinEnd = Math.Sin(endAngle);

        // k = (4/3)*tan(thetaSeg/4), signed: tan carries the direction, so the same expression
        // serves a clockwise and an anticlockwise segment and the tangents below need no sign of
        // their own. At a quarter turn this is 0.5522847498307933 — FS-05 section 8's marker-circle
        // constant, which is this family at its coarsest split.
        double k = 4.0 / 3.0 * Math.Tan(segmentAngle / 4);

        return (
            C1X: cosStart - (k * sinStart),
            C1Y: sinStart + (k * cosStart),
            C2X: cosEnd + (k * sinEnd),
            C2Y: sinEnd - (k * cosEnd),
            EndX: cosEnd,
            EndY: sinEnd);
    }

    /// <summary>
    /// The map from the unrotated unit circle to the user space the arc was written in: scale by
    /// the radii, rotate by φ, translate to the centre — applied in that order, which is step 2's
    /// "before <c>rx</c>/<c>ry</c>, φ and the CTM are applied" read backwards.
    /// </summary>
    /// <param name="arc">The centre form.</param>
    /// <returns>The map. Compose it under the CTM to reach points.</returns>
    internal static SvgAffine UnitCircleToUserSpace(CentreArc arc)
    {
        double cosPhi = Math.Cos(arc.RotationRadians);
        double sinPhi = Math.Sin(arc.RotationRadians);
        var rotate = new SvgAffine(cosPhi, sinPhi, -sinPhi, cosPhi, 0, 0);

        return SvgAffine.Concat(
            SvgAffine.Translate(arc.CentreX, arc.CentreY),
            SvgAffine.Concat(rotate, SvgAffine.Scale(arc.RadiusX, arc.RadiusY)));
    }

    /// <summary>
    /// F.6.5 step 4's angle between two vectors: the signed, short-way angle from
    /// (<paramref name="ux"/>, <paramref name="uy"/>) to (<paramref name="vx"/>, <paramref name="vy"/>).
    /// </summary>
    /// <param name="ux">First vector x.</param>
    /// <param name="uy">First vector y.</param>
    /// <param name="vx">Second vector x.</param>
    /// <param name="vy">Second vector y.</param>
    /// <returns>The angle in radians, in <c>(-π, π]</c>.</returns>
    private static double Angle(double ux, double uy, double vx, double vy)
    {
        double dot = (ux * vx) + (uy * vy);
        double cross = (ux * vy) - (uy * vx);

        // Atan2 rather than F.6.5's literal acos(dot/|u||v|): the two agree everywhere, and this
        // one needs no clamp against a quotient that rounding can push past 1 near a half turn,
        // where acos would answer NaN.
        return Math.Atan2(cross, dot);
    }
}
