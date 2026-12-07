namespace Rendlio.Layout;

/// <summary>
/// The sine, cosine, tangent and arc tangent of an angle, from a table and fixed polynomials
/// rather than from <see cref="Math.Sin(double)"/> — the one source FS-03 §8.6's rotation and
/// FS-19 §2.3 rule 8's guide language may take them from.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a table.</b> <c>Math.Sin</c> and <c>Math.Cos</c> are the C runtime's, and glibc's and the
/// Windows CRT's are free to differ in the last place. Square root is the one
/// transcendental-looking operation IEEE-754 requires to be correctly rounded, so a single angle
/// could be spelled as <c>Math.Sqrt(2.0) / 2.0</c>; §8.6 needs ninety-one angles rather than one,
/// so the refusal takes the shape of a table.
/// </para>
/// <para>
/// <b>The difference is measured, not feared.</b> Against this box's own CRT the largest
/// disagreement over the ninety-one entries is 1.1e-16 — one representation step. On a coordinate
/// that is nothing; on §3.2 step 4 it is a row. That step rounds a rotated cell's need <em>up</em>
/// to a whole 96-dpi pixel, and a ceiling has no tolerance: a height that lands exactly on a
/// 0.75 pt multiple gains a whole pixel from one step of error, which moves a row, which moves a
/// page count (FS-00 §3 R4). A tolerance cannot absorb a ceiling, so the input to it has to be the
/// same number everywhere.
/// </para>
/// <para>
/// <b>What is in the table.</b> <c>sin(d°)</c> for <c>d</c> in <c>0..90</c>, each the correctly
/// rounded <see cref="double"/> of the real value — computed to fifty-five decimal digits and
/// rounded once, so no entry inherits a platform's rounding. That one array answers both functions:
/// <c>cos(d°) = sin((90 − d)°)</c> is an identity between two spellings of one real number, so
/// their correctly rounded doubles are the same double, and <c>sin(−d°) = −sin(d°)</c> is an exact
/// negation. <c>DegreeTrigTests</c> holds the table against the identities that characterise it
/// — the three exact values, Pythagoras, and monotonicity — rather than against a second
/// transcription of the same ninety-one numbers.
/// </para>
/// <para>
/// <b>The integer-degree entry points are pure and narrow.</b> <see cref="Sin(int)"/> and
/// <see cref="Cos(int)"/> are defined only over the domain §8.6 reaches: <c>@textRotation</c> is
/// <c>0..180</c> or <c>255</c> (FS-01 §6.8, enforced by the style read), so the signed angle
/// <see cref="Rendlio.Model.CellAlignment.AngleDegrees"/> yields is a whole number of degrees in
/// <c>[−90, 90]</c>. Anything outside it is refused rather than clamped: a clamp would draw a cell
/// at an angle no workbook asked for.
/// </para>
/// <para>
/// <b>The fractional entry points are FS-19's, and they take 60000ths of a degree</b> — the unit
/// <c>ST_Angle</c> (ECMA-376 Part 1 §20.1.10.3) and the whole guide language use, positive
/// clockwise. FS-19 §2.3 rule 8 routes every angle in a preset's outline through this type for the
/// reason the table exists at all, and a preset's angles are not whole degrees: <c>rtTriangle</c>
/// reaches <c>at2</c>, <c>arc</c> pins an adjust anywhere in <c>0..21599999</c>, and a shape's
/// <c>@rot</c> is any <c>int</c>. <see cref="Sin(double)"/>, <see cref="Cos(double)"/>,
/// <see cref="Tan(double)"/> and <see cref="Atan2(double, double)"/> are those four.
/// </para>
/// <para>
/// <b>How the fractional path stays platform-identical.</b> Three steps, each of which is an
/// IEEE-754 basic operation and therefore correctly rounded and the same everywhere:
/// </para>
/// <list type="number">
/// <item><description>
/// <b>Exact symmetry reduction</b> into <c>[0°, 90°]</c> and then <c>[0°, 45°]</c>. Every
/// subtraction the reduction performs falls inside Sterbenz's interval — <c>t − 180°</c> is taken
/// only for <c>t ∈ [180°, 360°)</c>, <c>180° − t</c> only for <c>t ∈ (90°, 180°]</c>, and so on —
/// so each is exact rather than merely well rounded, and <c>x % 360°</c> is <c>fmod</c>, which is
/// exact by definition. The reduction therefore loses nothing, which is what lets the claim below
/// be about the polynomial alone.
/// </description></item>
/// <item><description>
/// <b>The table wherever it applies.</b> An angle that reduces to a whole number of degrees is
/// read out of <c>Sines</c>, so every value the integer-degree callers used to get is the value
/// they still get, and <c>Tan(45°)</c> is exactly <c>1.0</c> because <c>sin 45°</c> and
/// <c>cos 45°</c> are then the same <see cref="double"/>.
/// </description></item>
/// <item><description>
/// <b>Otherwise a fixed Taylor polynomial in Horner form</b>, in <see cref="double"/>. Taylor
/// rather than a minimax fit because its coefficients are reciprocals of factorials a reader can
/// check by eye, and on the reduced interval it is already far below what a coordinate can carry.
/// .NET does not contract a multiply and an add into an FMA, so the evaluation order the source
/// states is the order every platform runs.
/// </description></item>
/// </list>
/// <para>
/// <b>Measured error.</b> Over the ninety-one whole degrees, evaluated through the polynomial with
/// the table branch bypassed, the largest disagreement with the correctly rounded table entry is
/// <b>1.11e-16</b> for sine and <b>1.11e-16</b> for cosine — one representation step at that
/// magnitude, and the same order as the disagreement the type's opening paragraph measured against
/// this box's CRT. <c>DegreeTrigTests</c> takes that measurement rather than trusting this
/// sentence, and holds the arc tangent to the round trip through
/// <see cref="Sin(double)"/>/<see cref="Cos(double)"/> as well as to the six exact octant angles.
/// </para>
/// <para>
/// <b><see cref="Math.Sqrt(double)"/> is the one library call allowed</b>, in
/// <see cref="Atan2(double, double)"/>'s one reduction constant: IEEE-754 requires square root to
/// be correctly rounded, so it is a platform-identical value in the way <c>Math.Sin</c> is not.
/// <c>Math.PI</c> is a literal, not a call. Nothing here reads the clock, the environment or a
/// culture.
/// </para>
/// </remarks>
internal static class DegreeTrig
{
    /// <summary>The largest angle in the table's domain, in degrees.</summary>
    /// <remarks>
    /// A quarter turn, which is the whole of what §8.6 needs: <c>@textRotation</c> 1–90 maps to
    /// <c>+1..+90</c> and 91–180 to <c>−1..−90</c>, so the two halves of the attribute's range meet
    /// at 0 rather than continuing past a right angle.
    /// </remarks>
    internal const int QuarterTurnDegrees = 90;

    /// <summary>
    /// <c>sin(d°)</c> for <c>d = 0..90</c>, correctly rounded — see the type's remarks for how it was
    /// produced and what holds it.
    /// </summary>
    private static readonly double[] Sines =
    [
        // 0–4
        0.0, 0.01745240643728351, 0.03489949670250097, 0.052335956242943835, 0.0697564737441253,

        // 5–9
        0.08715574274765818, 0.10452846326765347, 0.12186934340514748, 0.13917310096006544, 0.15643446504023087,

        // 10–14
        0.17364817766693036, 0.1908089953765448, 0.20791169081775934, 0.224951054343865, 0.24192189559966773,

        // 15–19
        0.25881904510252074, 0.27563735581699916, 0.2923717047227367, 0.30901699437494745, 0.32556815445715664,

        // 20–24
        0.3420201433256687, 0.35836794954530027, 0.374606593415912, 0.39073112848927377, 0.4067366430758002,

        // 25–29
        0.42261826174069944, 0.4383711467890774, 0.4539904997395468, 0.46947156278589075, 0.484809620246337,

        // 30–34
        0.5, 0.5150380749100542, 0.5299192642332049, 0.5446390350150271, 0.5591929034707468,

        // 35–39
        0.573576436351046, 0.5877852522924731, 0.6018150231520483, 0.6156614753256583, 0.6293203910498375,

        // 40–44
        0.6427876096865394, 0.6560590289905073, 0.6691306063588582, 0.6819983600624985, 0.6946583704589973,

        // 45–49
        0.7071067811865476, 0.7193398003386512, 0.7313537016191705, 0.7431448254773942, 0.754709580222772,

        // 50–54
        0.766044443118978, 0.7771459614569709, 0.7880107536067219, 0.7986355100472928, 0.8090169943749475,

        // 55–59
        0.8191520442889918, 0.8290375725550417, 0.838670567945424, 0.848048096156426, 0.8571673007021123,

        // 60–64
        0.8660254037844386, 0.8746197071393959, 0.882947592858927, 0.8910065241883679, 0.898794046299167,

        // 65–69
        0.9063077870366499, 0.9135454576426009, 0.9205048534524404, 0.9271838545667874, 0.9335804264972017,

        // 70–74
        0.9396926207859084, 0.9455185755993168, 0.9510565162951535, 0.9563047559630354, 0.9612616959383189,

        // 75–79
        0.9659258262890683, 0.9702957262759965, 0.9743700647852352, 0.9781476007338057, 0.981627183447664,

        // 80–84
        0.984807753012208, 0.9876883405951378, 0.9902680687415704, 0.992546151641322, 0.9945218953682733,

        // 85–89
        0.9961946980917455, 0.9975640502598242, 0.9986295347545738, 0.9993908270190958, 0.9998476951563913,

        // 90
        1.0,
    ];

    /// <summary>How many entries the table holds — <c>0..90</c> inclusive.</summary>
    internal static int Count => Sines.Length;

    /// <summary><c>sin(degrees°)</c>, exactly as the table has it.</summary>
    /// <param name="degrees">A whole number of degrees in <c>[−90, 90]</c>.</param>
    /// <returns>The sine.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="degrees"/> is outside the domain.</exception>
    internal static double Sin(int degrees)
    {
        Domain(degrees);
        return degrees >= 0 ? Sines[degrees] : -Sines[-degrees];
    }

    /// <summary><c>cos(degrees°)</c> — the table read from the other end.</summary>
    /// <param name="degrees">A whole number of degrees in <c>[−90, 90]</c>.</param>
    /// <returns>The cosine, never negative over this domain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="degrees"/> is outside the domain.</exception>
    internal static double Cos(int degrees)
    {
        Domain(degrees);
        return Sines[QuarterTurnDegrees - Math.Abs(degrees)];
    }

    /// <summary>Refuses an angle the table does not cover.</summary>
    private static void Domain(int degrees)
    {
        if (degrees is < -QuarterTurnDegrees or > QuarterTurnDegrees)
        {
            throw new ArgumentOutOfRangeException(
                nameof(degrees),
                degrees,
                $"FS-03 §8.6's signed rotation is a whole number of degrees in [-{QuarterTurnDegrees}, "
                    + $"{QuarterTurnDegrees}]; @textRotation's own range (FS-01 §6.8) admits nothing else.");
        }
    }

    // ---- FS-19 §2.3: 60000ths of a degree -------------------------------------------------

    /// <summary>A full turn, in 60000ths of a degree — <c>ST_Angle</c>'s unit (§20.1.10.3).</summary>
    internal const double FullTurn = 21_600_000.0;

    /// <summary>A half turn (180°), in 60000ths of a degree.</summary>
    internal const double HalfTurn = 10_800_000.0;

    /// <summary>A quarter turn (90°), in 60000ths of a degree — the guide language's <c>cd4</c>.</summary>
    internal const double QuarterTurn = 5_400_000.0;

    /// <summary>An eighth turn (45°), in 60000ths of a degree — the guide language's <c>cd8</c>.</summary>
    internal const double EighthTurn = 2_700_000.0;

    /// <summary>How many of <c>ST_Angle</c>'s units make one degree.</summary>
    internal const double UnitsPerDegree = 60_000.0;

    /// <summary>Radians per <c>ST_Angle</c> unit. A literal quotient, not a library call.</summary>
    private const double RadiansPerUnit = Math.PI / HalfTurn;

    /// <summary><c>ST_Angle</c> units per radian — the inverse, for the arc tangent's result.</summary>
    private const double UnitsPerRadian = HalfTurn / Math.PI;

    /// <summary>
    /// <c>tan(22.5°)</c>, exactly <c>√2 − 1</c>, which is where <see cref="AtanUnits"/> switches
    /// reduction so that its polynomial never sees an argument outside <c>[−(√2−1), √2−1]</c>.
    /// </summary>
    /// <remarks>
    /// <see cref="Math.Sqrt(double)"/> is correctly rounded per IEEE-754, and the subtraction of 1
    /// from a value in <c>[1, 2)</c> is exact by Sterbenz, so this constant is the same
    /// <see cref="double"/> on every platform.
    /// </remarks>
    private static readonly double TanEighthTurn = Math.Sqrt(2.0) - 1.0;

    /// <summary><c>sin(angle)</c> for an angle in 60000ths of a degree (FS-19 §2.3 rule 1).</summary>
    /// <param name="sixtyThousandthsOfADegree">The angle, positive clockwise (FS-00 §6).</param>
    /// <returns>
    /// The sine, or <see cref="double.NaN"/> when the argument is not finite — FS-19 §2.3 rule 7
    /// refuses the shape on a non-finite value, so propagating it is what lets the evaluator see it.
    /// </returns>
    internal static double Sin(double sixtyThousandthsOfADegree)
    {
        if (!double.IsFinite(sixtyThousandthsOfADegree))
        {
            return double.NaN;
        }

        // Into [0, 360). fmod is exact, so nothing is lost before the symmetry reductions.
        double t = sixtyThousandthsOfADegree % FullTurn;
        if (t < 0.0)
        {
            t += FullTurn;
        }

        // sin(180° + x) = −sin(x). Exact: t ∈ [180°, 360°) puts the subtraction inside Sterbenz.
        double sign = 1.0;
        if (t >= HalfTurn)
        {
            t -= HalfTurn;
            sign = -1.0;
        }

        // sin(180° − x) = sin(x). Exact for the same reason: t ∈ (90°, 180°].
        if (t > QuarterTurn)
        {
            t = HalfTurn - t;
        }

        return sign * SinQuadrant(t);
    }

    /// <summary><c>cos(angle)</c> for an angle in 60000ths of a degree (FS-19 §2.3 rule 1).</summary>
    /// <param name="sixtyThousandthsOfADegree">The angle, positive clockwise (FS-00 §6).</param>
    /// <returns>The cosine, or <see cref="double.NaN"/> for a non-finite argument.</returns>
    /// <remarks>
    /// Reduced on its own rather than as <c>Sin(x + 90°)</c>: that addition is exact only while the
    /// sum stays an integer, and the point of the reduction is that it is exact for every argument.
    /// </remarks>
    internal static double Cos(double sixtyThousandthsOfADegree)
    {
        if (!double.IsFinite(sixtyThousandthsOfADegree))
        {
            return double.NaN;
        }

        double t = sixtyThousandthsOfADegree % FullTurn;
        if (t < 0.0)
        {
            t += FullTurn;
        }

        // cos(360° − x) = cos(x). Exact: t ∈ [180°, 360°) gives 2t ≥ 360°.
        if (t >= HalfTurn)
        {
            t = FullTurn - t;
        }

        // cos(180° − x) = −cos(x). Exact: t ∈ (90°, 180°].
        double sign = 1.0;
        if (t > QuarterTurn)
        {
            t = HalfTurn - t;
            sign = -1.0;
        }

        return sign * CosQuadrant(t);
    }

    /// <summary><c>tan(angle)</c> for an angle in 60000ths of a degree (FS-19 §2.3 rule 1).</summary>
    /// <param name="sixtyThousandthsOfADegree">The angle, positive clockwise (FS-00 §6).</param>
    /// <returns>
    /// The tangent. At a quarter turn the cosine is exactly zero and the result is an infinity,
    /// which FS-19 §2.3 rule 7 refuses — deliberately, rather than being clamped to a large number
    /// no file asked for.
    /// </returns>
    /// <remarks>
    /// The quotient of the two above rather than a polynomial of its own, for two reasons. IEEE-754
    /// division is correctly rounded, so the quotient is as platform-identical as its operands; and
    /// a separate fit would disagree with them at 45°, where the table makes
    /// <c>sin 45° = cos 45°</c> the same <see cref="double"/> and the quotient therefore exactly
    /// <c>1.0</c>. One fewer polynomial to audit and one fewer place for the three functions to
    /// stop agreeing with each other.
    /// </remarks>
    internal static double Tan(double sixtyThousandthsOfADegree)
        => Sin(sixtyThousandthsOfADegree) / Cos(sixtyThousandthsOfADegree);

    /// <summary>
    /// <c>atan2(y, x)</c> in 60000ths of a degree — the guide language's <c>at2</c>, and the inner
    /// call of its <c>cat2</c> and <c>sat2</c> (FS-19 §2.3).
    /// </summary>
    /// <param name="y">The ordinate. <c>at2 x y</c> passes its <em>second</em> argument here.</param>
    /// <param name="x">The abscissa.</param>
    /// <returns>
    /// The angle in <c>(−180°, 180°]</c>, expressed in 60000ths of a degree; or
    /// <see cref="double.NaN"/> when either argument is not finite, or when both are zero.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Both arguments zero yields NaN</b>, which FS-19 §2.3 rule 7 turns into a refusal. The
    /// standard spells this operator <c>arctan(y / x)</c> (§20.1.9.11), and <c>0 / 0</c> is not a
    /// number; the two-argument convention of returning zero there is a value no text in front of
    /// this engine states, so it is not invented. FS-19 OPEN-31 carries the reading.
    /// </para>
    /// <para>
    /// The octant reduction is exact — a division of the smaller magnitude by the larger, then at
    /// most one subtraction from a quarter or half turn, each inside Sterbenz's interval.
    /// </para>
    /// </remarks>
    internal static double Atan2(double y, double x)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            return double.NaN;
        }

        if (x == 0.0 && y == 0.0)
        {
            return double.NaN;
        }

        double ax = Math.Abs(x);
        double ay = Math.Abs(y);

        // atan(1/t) = 90° − atan(t), so the ratio fed to the polynomial is always in [0, 1].
        bool swapped = ay > ax;
        double ratio = swapped ? ax / ay : ay / ax;
        double angle = AtanUnits(ratio);
        if (swapped)
        {
            angle = QuarterTurn - angle;
        }

        // The first quadrant's magnitude is now in hand; the signs place it.
        if (x < 0.0)
        {
            angle = HalfTurn - angle;
        }

        return y < 0.0 ? -angle : angle;
    }

    /// <summary><c>sin(t)</c> for <c>t</c> already reduced to <c>[0°, 90°]</c>.</summary>
    private static double SinQuadrant(double t)
    {
        // A whole number of degrees is the table's, which is what keeps FS-03 §8.6's callers on the
        // exact values they were on before this type grew a fractional path.
        if (t % UnitsPerDegree == 0.0)
        {
            return Sines[(int)(t / UnitsPerDegree)];
        }

        // sin(x) = cos(90° − x) past 45°, so the polynomials only ever see [0°, 45°].
        return t > EighthTurn ? CosPolynomial(QuarterTurn - t) : SinPolynomial(t);
    }

    /// <summary><c>cos(t)</c> for <c>t</c> already reduced to <c>[0°, 90°]</c>.</summary>
    private static double CosQuadrant(double t)
    {
        if (t % UnitsPerDegree == 0.0)
        {
            // cos(d°) = sin((90 − d)°): two spellings of one real number, hence one double.
            return Sines[QuarterTurnDegrees - (int)(t / UnitsPerDegree)];
        }

        return t > EighthTurn ? SinPolynomial(QuarterTurn - t) : CosPolynomial(t);
    }

    /// <summary>
    /// <c>sin(t)</c> by Taylor series for <c>t</c> in <c>[0°, 45°]</c>, in 60000ths of a degree.
    /// </summary>
    /// <remarks>
    /// <c>sin x = x·(1 − x²/3! + x⁴/5! − … + x¹⁶/17!)</c>, Horner in <c>x²</c>, through the
    /// <c>x¹⁷</c> term. The first omitted term is <c>x¹⁹/19!</c>, which at <c>x = π/4</c> is 8.3e-20
    /// — four orders below a <see cref="double"/>'s own resolution there, so what the measurement
    /// in the type's remarks records is accumulated rounding rather than truncation. Two terms
    /// fewer would have put truncation at 2.0e-14 and made the series, not the rounding, the error:
    /// measured, not assumed, which is what <c>DegreeTrigFractionalTests</c> is for.
    /// </remarks>
    private static double SinPolynomial(double t)
    {
        double x = t * RadiansPerUnit;
        double y = x * x;

        double s = 1.0 / 355_687_428_096_000.0;   // 1/17!
        s = (s * y) - (1.0 / 1_307_674_368_000.0); // -1/15!
        s = (s * y) + (1.0 / 6_227_020_800.0);     // +1/13!
        s = (s * y) - (1.0 / 39_916_800.0);        // -1/11!
        s = (s * y) + (1.0 / 362_880.0);           // +1/9!
        s = (s * y) - (1.0 / 5_040.0);             // -1/7!
        s = (s * y) + (1.0 / 120.0);               // +1/5!
        s = (s * y) - (1.0 / 6.0);                 // -1/3!
        s = (s * y) + 1.0;
        return s * x;
    }

    /// <summary>
    /// <c>cos(t)</c> by Taylor series for <c>t</c> in <c>[0°, 45°]</c>, in 60000ths of a degree.
    /// </summary>
    /// <remarks>
    /// <c>cos x = 1 − x²/2! + x⁴/4! − … − x¹⁸/18!</c>, Horner in <c>x²</c>, through the
    /// <c>x¹⁸</c> term. The first omitted term is <c>x²⁰/20!</c>, 3.3e-21 at <c>x = π/4</c> — so, as
    /// for sine, the residual is rounding rather than series truncation.
    /// </remarks>
    private static double CosPolynomial(double t)
    {
        double x = t * RadiansPerUnit;
        double y = x * x;

        double c = -1.0 / 6_402_373_705_728_000.0;  // -1/18!
        c = (c * y) + (1.0 / 20_922_789_888_000.0); // +1/16!
        c = (c * y) - (1.0 / 87_178_291_200.0);     // -1/14!
        c = (c * y) + (1.0 / 479_001_600.0);        // +1/12!
        c = (c * y) - (1.0 / 3_628_800.0);          // -1/10!
        c = (c * y) + (1.0 / 40_320.0);             // +1/8!
        c = (c * y) - (1.0 / 720.0);                // -1/6!
        c = (c * y) + (1.0 / 24.0);                 // +1/4!
        c = (c * y) - (1.0 / 2.0);                  // -1/2!
        return (c * y) + 1.0;
    }

    /// <summary><c>atan(ratio)</c> in 60000ths of a degree, for <c>ratio</c> in <c>[0, 1]</c>.</summary>
    private static double AtanUnits(double ratio)
    {
        // atan(u) = 45° + atan((u − 1)/(u + 1)) moves the upper half of [0, 1] onto
        // [−(√2−1), 0], so the series below never sees |v| above √2 − 1 = 0.41421…
        if (ratio > TanEighthTurn)
        {
            return EighthTurn + AtanPolynomial((ratio - 1.0) / (ratio + 1.0));
        }

        return AtanPolynomial(ratio);
    }

    /// <summary>
    /// <c>atan(v)</c> in 60000ths of a degree by Taylor series, for <c>|v| ≤ √2 − 1</c>.
    /// </summary>
    /// <remarks>
    /// <c>atan v = v·(1 − v²/3 + v⁴/5 − v⁶/7 + …)</c>, Horner in <c>v²</c>, through the
    /// <c>v³⁹</c> term. The arc tangent's series is the slow one of the three — hence the
    /// reduction above and the twenty terms here rather than the seven sine needs — and at
    /// <c>|v| = √2 − 1</c> the first omitted term, <c>v⁴¹/41</c>, is 4.4e-18: two orders below the
    /// resolution of the result it is added to.
    /// </remarks>
    private static double AtanPolynomial(double v)
    {
        double y = v * v;

        double a = 1.0 / 39.0;
        a = (a * y) - (1.0 / 37.0);
        a = (a * y) + (1.0 / 35.0);
        a = (a * y) - (1.0 / 33.0);
        a = (a * y) + (1.0 / 31.0);
        a = (a * y) - (1.0 / 29.0);
        a = (a * y) + (1.0 / 27.0);
        a = (a * y) - (1.0 / 25.0);
        a = (a * y) + (1.0 / 23.0);
        a = (a * y) - (1.0 / 21.0);
        a = (a * y) + (1.0 / 19.0);
        a = (a * y) - (1.0 / 17.0);
        a = (a * y) + (1.0 / 15.0);
        a = (a * y) - (1.0 / 13.0);
        a = (a * y) + (1.0 / 11.0);
        a = (a * y) - (1.0 / 9.0);
        a = (a * y) + (1.0 / 7.0);
        a = (a * y) - (1.0 / 5.0);
        a = (a * y) + (1.0 / 3.0);
        a = (a * y) - 1.0;

        // The Horner chain above accumulates −atan(v)/v, so one negation closes it.
        return -a * v * UnitsPerRadian;
    }

    /// <summary>
    /// The polynomials with the table branch bypassed, so a test can measure one against the other.
    /// </summary>
    /// <param name="sixtyThousandthsOfADegree">An angle in <c>[0°, 45°]</c>.</param>
    /// <returns>The sine and the cosine, both from the series.</returns>
    /// <remarks>
    /// Exposed for <c>DegreeTrigTests</c>' error measurement and for nothing else: the whole point
    /// of <see cref="SinQuadrant"/>'s first branch is that production never reaches the series at a
    /// whole degree, so the comparison the type's remarks quote is unreachable through the public
    /// entry points. Measuring it is the only way that sentence is a fact.
    /// </remarks>
    internal static (double Sin, double Cos) SeriesOnly(double sixtyThousandthsOfADegree)
        => (SinPolynomial(sixtyThousandthsOfADegree), CosPolynomial(sixtyThousandthsOfADegree));
}
