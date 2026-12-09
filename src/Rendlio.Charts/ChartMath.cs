namespace Rendlio.Charts;

/// <summary>
/// The arithmetic FS-05's geometry is allowed to take from, and the whole of it:
/// <see cref="Pow10"/> and <see cref="FloorLog10"/> from an exact table, never from
/// <see cref="Math.Log10(double)"/> or <see cref="Math.Pow(double, double)"/>.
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
}
