namespace Rendlio.Charts;

/// <summary>
/// The arithmetic FS-05's geometry is allowed to take from, and the whole of it:
/// <see cref="Pow10"/> and <see cref="FloorLog10"/> from an exact table, never from
/// <see cref="Math.Log10(double)"/> or <see cref="Math.Pow(double, double)"/>; and
/// <see cref="Sin"/>, <see cref="Cos"/> and <see cref="Tan"/> from fixed polynomials, never from
/// <see cref="Math.Sin(double)"/> and its family.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a table, in the same words <c>Rendlio.Layout.DegreeTrig</c> uses.</b> <c>Math.Log10</c>
/// and <c>Math.Pow</c> are the C runtime's, and glibc's and the Windows CRT's are free to differ in
/// the last place. FS-00 §3 R4 makes deterministic output a product feature and this project's
/// acceptance for charts is stronger than "close": the Linux leg regenerates every <c>CHT/</c>
/// golden <em>byte-identical</em> to the one Windows committed. A single last-place difference in
/// <c>log10</c> is enough to move §5 step 5's <c>k</c> across an integer boundary, which changes the
/// unit, which changes <c>axisMin</c>, which moves every gridline, every label and every bar on the
/// page. A tolerance cannot absorb a <c>floor</c>, so the input to it has to be the same number on
/// both platforms.
/// </para>
/// <para>
/// <b>What IEEE does guarantee, and is therefore still allowed.</b> <c>+</c>, <c>−</c>, <c>×</c>,
/// <c>÷</c> and <see cref="Math.Sqrt(double)"/> are correctly rounded by IEEE 754 and so are the
/// same on every conforming platform; <see cref="Math.Floor(double)"/>,
/// <see cref="Math.Ceiling(double)"/>, <see cref="Math.Round(double)"/>, <see cref="Math.Abs(double)"/>
/// , <see cref="Math.Min(double, double)"/> and <see cref="Math.Max(double, double)"/> are exact
/// selections rather than approximations. FS-05's geometry uses those freely. What it may not use is
/// the transcendental family, and <c>ChartMathSourceTests</c> is the scan that keeps it out of
/// <c>src/Rendlio.Charts/**/*.cs</c> — including out of this file, which is why
/// <see cref="FloorLog10"/> is a search over <see cref="Powers"/> rather than a call to
/// <c>Math.Log10</c> with a correction.
/// </para>
/// <para>
/// <b>The table is exact where a double can be.</b> Every <c>10^k</c> for <c>k</c> in
/// <c>[-22, 22]</c> is written as a C# literal, which the compiler converts to the correctly
/// rounded <see cref="double"/> — the values a decimal-to-binary conversion must produce, not
/// values this box computed. <c>10^k</c> is exactly representable for <c>0 ≤ k ≤ 22</c>; outside
/// that the literal is the nearest double, which is the best any representation can do.
/// </para>
/// <para>
/// <b>Beyond the table, by composition.</b> An exponent outside <c>[-22, 22]</c> is answered by
/// multiplying table entries (<see cref="Pow10"/>'s second arm). Each multiply is correctly rounded
/// and therefore identical on every platform, so the result is deterministic; it may differ from the
/// nearest double to the true <c>10^k</c> by a step or two, which is a precision claim this type
/// does not make and FS-05 does not need — a chart axis whose unit is outside <c>10^±22</c> has left
/// the range any spreadsheet plots.
/// </para>
/// <para>
/// <b>The trigonometry is §3.3's, and it is the same refusal one family over.</b> A pie slice's arc
/// is placed by <c>sin</c> and <c>cos</c> of its boundary angles and shaped by <c>tan</c> of a
/// quarter of each segment's sweep, and every one of those reaches the page as a coordinate. The
/// canonical IR rounds a coordinate to 1e-4 pt (FS-08 §6.1), and a rounding boundary has no more
/// tolerance than a <c>floor</c> does: one last-place difference between glibc's <c>sin</c> and the
/// Windows CRT's moves a coordinate that sits on a quantum boundary by a whole quantum, and the
/// Linux leg's golden is then a different file. <c>Rendlio.Layout.DegreeTrig</c> makes the same
/// refusal for the same reason, and this type cannot call it: FS-00 §4 puts that module and this one
/// at the same stage, so neither may name the other. So the construction is restated here rather
/// than shared — symmetry reduction that is exact by Sterbenz's lemma, then a fixed Taylor
/// polynomial in Horner form over <c>[0°, 45°]</c> — and the arguments are degrees, FS-00 §6's angle
/// unit and the unit <c>c:firstSliceAng</c> is written in, rather than <c>ST_Angle</c>'s 60000ths.
/// </para>
/// </remarks>
internal static class ChartMath
{
    /// <summary>The largest exponent <see cref="Powers"/> holds a literal for.</summary>
    internal const int MaxTabulatedExponent = 22;

    /// <summary>The smallest exponent <see cref="Powers"/> holds a literal for.</summary>
    internal const int MinTabulatedExponent = -MaxTabulatedExponent;

    /// <summary>
    /// <c>10^k</c> for <c>k = -22 … 22</c>, indexed by <c>k + 22</c>. See the type's remarks for why
    /// these are literals.
    /// </summary>
    private static readonly double[] Powers =
    [
        // -22 … -15
        1e-22, 1e-21, 1e-20, 1e-19, 1e-18, 1e-17, 1e-16, 1e-15,

        // -14 … -7
        1e-14, 1e-13, 1e-12, 1e-11, 1e-10, 1e-9, 1e-8, 1e-7,

        // -6 … 0
        1e-6, 1e-5, 1e-4, 1e-3, 1e-2, 1e-1, 1e0,

        // 1 … 8
        1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8,

        // 9 … 16
        1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16,

        // 17 … 22
        1e17, 1e18, 1e19, 1e20, 1e21, 1e22,
    ];

    /// <summary><c>10^exponent</c>, from the table.</summary>
    /// <param name="exponent">The power of ten.</param>
    /// <returns>
    /// The tabulated value for <c>|exponent| ≤ 22</c>; otherwise the same value composed from table
    /// entries by multiplication, which is deterministic on every platform (see the type's remarks).
    /// </returns>
    internal static double Pow10(int exponent)
    {
        if (exponent is >= MinTabulatedExponent and <= MaxTabulatedExponent)
        {
            return Powers[exponent - MinTabulatedExponent];
        }

        // Composed, not iterated one decade at a time: the loop below multiplies by the largest
        // table entry each round, so an exponent of 300 costs fourteen correctly rounded multiplies
        // rather than three hundred, and the rounding it can accumulate is bounded by that count.
        double step = exponent > 0 ? Powers[^1] : Powers[0];
        int remaining = Math.Abs(exponent);
        double value = 1.0;
        while (remaining > MaxTabulatedExponent)
        {
            value *= step;
            remaining -= MaxTabulatedExponent;
        }

        // The residue, signed back: index k + 22, with k = +remaining or −remaining.
        return value * Powers[exponent > 0
            ? remaining + MaxTabulatedExponent
            : MaxTabulatedExponent - remaining];
    }

    /// <summary>
    /// <c>floor(log10(value))</c> for a positive, finite <paramref name="value"/> — FS-05 §5 step 5's
    /// <c>k</c>.
    /// </summary>
    /// <param name="value">A positive, finite number.</param>
    /// <returns>The largest <c>k</c> with <c>10^k ≤ value</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is not positive and finite. §5 step 5 reaches this only with
    /// <c>span/5</c> of a non-degenerate span, which steps 1–4 guarantee is positive; a caller that
    /// broke that invariant would otherwise get a silent zero.
    /// </exception>
    /// <remarks>
    /// Defined by the comparison rather than by a logarithm, which makes it exact at a power of ten:
    /// <c>Math.Floor(Math.Log10(1000.0))</c> is free to return 2 on a runtime whose <c>log10</c>
    /// lands a step below 3, and this returns 3 because <c>1e3 ≤ 1000.0</c> is a comparison of two
    /// doubles.
    /// </remarks>
    internal static int FloorLog10(double value)
    {
        if (!double.IsFinite(value) || value <= 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "FS-05 §5 step 5 takes floor(log10(rough)) of a positive, finite span/5.");
        }

        // Linear from the top of the table downward: an axis unit is within a few decades of 1 for
        // every workbook a spreadsheet plots, so the loop below finds k in a handful of comparisons
        // and the binary search it replaces would need the same table anyway.
        if (value >= Powers[^1])
        {
            int high = MaxTabulatedExponent;
            while (value >= Pow10(high + 1))
            {
                high++;
            }

            return high;
        }

        if (value < Powers[0])
        {
            int low = MinTabulatedExponent;
            while (value < Pow10(low - 1))
            {
                low--;
            }

            return low - 1;
        }

        int index = Powers.Length - 1;
        while (index > 0 && Powers[index] > value)
        {
            index--;
        }

        return index + MinTabulatedExponent;
    }

    /// <summary>How many digits a finite number has before its point: 1 for one below 1, a negative one included.</summary>
    internal static int DigitsBeforePoint(double value) => value >= 1.0 ? FloorLog10(value) + 1 : 1;

    // -------------------------------------------------------- trigonometry ---

    /// <summary>A full turn, in degrees.</summary>
    internal const double FullTurnDegrees = 360.0;

    /// <summary>A half turn, in degrees.</summary>
    private const double HalfTurnDegrees = 180.0;

    /// <summary>A quarter turn, in degrees.</summary>
    private const double QuarterTurnDegrees = 90.0;

    /// <summary>An eighth turn, in degrees — where the reduction swaps sine for cosine.</summary>
    private const double EighthTurnDegrees = 45.0;

    /// <summary>Radians per degree. A quotient of two literals, folded by the compiler, not a call.</summary>
    private const double RadiansPerDegree = Math.PI / HalfTurnDegrees;

    /// <summary><c>sin(degrees°)</c>.</summary>
    /// <param name="degrees">The angle, in degrees. Any finite value; it is reduced exactly.</param>
    /// <returns>The sine, or <see cref="double.NaN"/> for an argument that is not finite.</returns>
    /// <remarks>
    /// Every reduction step is exact rather than merely well rounded: the negation is a sign flip,
    /// <c>x % 360</c> is <c>fmod</c>, which IEEE 754 defines exactly, and each subtraction below is
    /// taken only for operands within a factor of two of each other, which Sterbenz's lemma makes
    /// exact. So the only rounding is the polynomial's own, and it is the same on every platform.
    /// </remarks>
    internal static double Sin(double degrees)
    {
        if (!double.IsFinite(degrees))
        {
            return double.NaN;
        }

        // sin(−x) = −sin(x), so the reduction only ever sees a non-negative angle and fmod's sign
        // rule cannot leave it below zero.
        if (degrees < 0.0)
        {
            return -Sin(-degrees);
        }

        double t = degrees % FullTurnDegrees;

        // sin(180° + x) = −sin(x). t ∈ [180°, 360°) puts the subtraction inside Sterbenz.
        double sign = 1.0;
        if (t >= HalfTurnDegrees)
        {
            t -= HalfTurnDegrees;
            sign = -1.0;
        }

        // sin(180° − x) = sin(x). t ∈ (90°, 180°) is within a factor of two of 180°.
        if (t > QuarterTurnDegrees)
        {
            t = HalfTurnDegrees - t;
        }

        // sin(x) = cos(90° − x) past 45°, so the polynomials only ever see [0°, 45°].
        return sign * (t > EighthTurnDegrees
            ? CosPolynomial(QuarterTurnDegrees - t)
            : SinPolynomial(t));
    }

    /// <summary><c>cos(degrees°)</c>.</summary>
    /// <param name="degrees">The angle, in degrees. Any finite value; it is reduced exactly.</param>
    /// <returns>The cosine, or <see cref="double.NaN"/> for an argument that is not finite.</returns>
    /// <remarks>
    /// Reduced on its own rather than as <c>Sin(x + 90°)</c>: that addition rounds for most
    /// arguments, and the point of the reduction is that it never does.
    /// </remarks>
    internal static double Cos(double degrees)
    {
        if (!double.IsFinite(degrees))
        {
            return double.NaN;
        }

        // cos(−x) = cos(x).
        double t = Math.Abs(degrees) % FullTurnDegrees;

        // cos(360° − x) = cos(x). t ∈ [180°, 360°) is within a factor of two of 360°.
        if (t >= HalfTurnDegrees)
        {
            t = FullTurnDegrees - t;
        }

        // cos(180° − x) = −cos(x). t ∈ (90°, 180°].
        double sign = 1.0;
        if (t > QuarterTurnDegrees)
        {
            t = HalfTurnDegrees - t;
            sign = -1.0;
        }

        return sign * (t > EighthTurnDegrees
            ? SinPolynomial(QuarterTurnDegrees - t)
            : CosPolynomial(t));
    }

    /// <summary><c>tan(degrees°)</c>, as the quotient of <see cref="Sin"/> and <see cref="Cos"/>.</summary>
    /// <param name="degrees">The angle, in degrees.</param>
    /// <returns>
    /// The tangent. Where the cosine is exactly zero the quotient is an infinity; FS-05 §3.3, the one
    /// caller, takes it of a quarter of a sweep of at most 90°, so its argument never exceeds 22.5°.
    /// </returns>
    /// <remarks>
    /// A quotient rather than a polynomial of its own, for the reason <c>DegreeTrig.Tan</c> gives:
    /// IEEE 754 division is correctly rounded, so the result is as platform-identical as its
    /// operands, and the three functions cannot stop agreeing with each other.
    /// </remarks>
    internal static double Tan(double degrees) => Sin(degrees) / Cos(degrees);

    /// <summary><c>sin(t°)</c> by Taylor series, for <c>t</c> in <c>[0°, 45°]</c>.</summary>
    /// <remarks>
    /// <c>sin x = x·(1 − x²/3! + x⁴/5! − … + x¹⁶/17!)</c>, Horner in <c>x²</c>. The first omitted term
    /// is <c>x¹⁹/19!</c>, 8.3e-20 at <c>x = π/4</c> — far below a <see cref="double"/>'s resolution
    /// there, so the error is the evaluation's rounding and not the series'. .NET does not contract a
    /// multiply and an add into an FMA, so the order written is the order every platform runs.
    /// </remarks>
    private static double SinPolynomial(double t)
    {
        double x = t * RadiansPerDegree;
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

    /// <summary><c>cos(t°)</c> by Taylor series, for <c>t</c> in <c>[0°, 45°]</c>.</summary>
    /// <remarks>
    /// <c>cos x = 1 − x²/2! + x⁴/4! − … − x¹⁸/18!</c>, Horner in <c>x²</c>. The first omitted term is
    /// <c>x²⁰/20!</c>, 3.3e-21 at <c>x = π/4</c>.
    /// </remarks>
    private static double CosPolynomial(double t)
    {
        double x = t * RadiansPerDegree;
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
}
