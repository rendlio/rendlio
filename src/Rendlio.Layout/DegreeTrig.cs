namespace Rendlio.Layout;

/// <summary>
/// The sine and cosine of a whole number of degrees, from a table rather than from
/// <see cref="Math.Sin(double)"/> — the one source FS-03 §8.6's rotation may take them from.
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
/// Pure, and defined only over the domain §8.6 reaches: <c>@textRotation</c> is <c>0..180</c> or
/// <c>255</c> (FS-01 §6.8, enforced by the style read), so the signed angle
/// <see cref="Rendlio.Model.CellAlignment.AngleDegrees"/> yields is a whole number of degrees in
/// <c>[−90, 90]</c>. Anything outside it is refused rather than clamped: a clamp would draw a cell
/// at an angle no workbook asked for.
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
}
