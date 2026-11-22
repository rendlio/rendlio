namespace Rendlio.Harness.Pipeline;

/// <summary>A colour in CIELAB, as FS-13 §3 step 4's <c>sRGB → Lab under D65</c> produces it.</summary>
/// <param name="L">Lightness, 0 (black) to 100 (diffuse white).</param>
/// <param name="A">The green–red axis.</param>
/// <param name="B">The blue–yellow axis.</param>
internal readonly record struct LabColour(double L, double A, double B);

/// <summary>
/// FS-13 §3 step 4's colour metric: <c>sRGB → Lab (D65)</c>, then CIEDE2000.
/// </summary>
/// <remarks>
/// <para><strong>Implemented here rather than taken from a package</strong>, per this change's
/// rails and FS-00 §5. A colour-science dependency would need an ADR and a licence chain for
/// arithmetic that is fully specified by two public standards, and it would put a third party
/// between a signed rubric threshold and the number measured against it.</para>
/// <para><strong>The two published constants, and the one place they disagree.</strong> The
/// transfer function and the RGB → XYZ matrix are IEC 61966-2-1's; the white point is the same
/// standard's D65 chromaticity <c>(x, y) = (0.3127, 0.3290)</c> carried to seven places, which is
/// <c>(0.9504559, 1, 1.0890578)</c>. The published matrix's rows sum to <c>(0.95047, 1, 1.08883)</c>
/// — the four-decimal rounding of the same white — so pure white lands at <c>a* = 0.0025</c>,
/// <c>b* = 0.014</c> rather than at exactly zero. That is the pairing
/// <c>spec/fixtures/HARNESS/harness-colour-delta/README.md</c> tabulates its Lab coordinates under,
/// and reproducing them is worth more than the cosmetic property: the fixture's whole point is that
/// its 8.000 can be recomputed by hand from stated numbers, and <c>Ciede2000Tests</c> re-derives
/// both coordinates to four decimals. The choice is also numerically irrelevant to the metric — the
/// fixture's own README measures the spread across all three legitimate readings of D65 at
/// <b>0.0059</b>, because a white-point offset moves both colours the same way and cancels in the
/// difference. What is <em>not</em> irrelevant is D50, the classic wrong turn: the same pair comes
/// out at 5.86 under it, and FS-13 §3 step 4 says D65.</para>
/// <para><strong>CIEDE2000 is the CIE 2001 formula with <c>kL = kC = kH = 1</c></strong>, in the
/// arrangement of Sharma, Wu &amp; Dalal (2005), whose supplementary test data
/// <c>Ciede2000Tests</c> asserts row by row. Their two implementation notes are both honoured
/// below: the hue difference and the mean hue take the ±180° and 360° branches explicitly rather
/// than through a single <c>atan2</c>, and a pair in which either chroma is zero takes the branch
/// that leaves the hue term out instead of dividing by it.</para>
/// </remarks>
internal static class Ciede2000
{
    /// <summary>The sRGB transfer function's linear-segment threshold (IEC 61966-2-1).</summary>
    private const double TransferThreshold = 0.04045;

    /// <summary>The slope of that linear segment.</summary>
    private const double TransferSlope = 12.92;

    /// <summary>The offset of the power segment.</summary>
    private const double TransferOffset = 0.055;

    /// <summary>The exponent of the power segment.</summary>
    private const double TransferExponent = 2.4;

    /// <summary>CIE 15's <c>ε</c> = 216/24389, the cube-root branch's threshold.</summary>
    private const double LabEpsilon = 216.0 / 24389.0;

    /// <summary>CIE 15's <c>κ/116</c> = 841/108, the linear branch's slope.</summary>
    private const double LabSlope = 841.0 / 108.0;

    /// <summary>CIE 15's linear-branch offset, 16/116.</summary>
    private const double LabOffset = 4.0 / 29.0;

    /// <summary>IEC 61966-2-1's linear-sRGB → XYZ matrix, row-major.</summary>
    private static readonly double[] ToXyz =
    [
        0.4124564, 0.3575761, 0.1804375,
        0.2126729, 0.7151522, 0.0721750,
        0.0193339, 0.1191920, 0.9503041,
    ];

    /// <summary>D65's <c>X</c>, from <c>x/y</c> at <c>(0.3127, 0.3290)</c>.</summary>
    private const double WhiteX = 0.9504559;

    /// <summary>D65's <c>Y</c>, which is 1 by construction.</summary>
    private const double WhiteY = 1.0;

    /// <summary>D65's <c>Z</c>, from <c>(1 − x − y)/y</c>.</summary>
    private const double WhiteZ = 1.0890578;

    /// <summary>CIEDE2000's chroma-rotation pivot, 25 raised to the seventh.</summary>
    private static readonly double RotationPivot = Math.Pow(25.0, 7.0);

    /// <summary>
    /// Converts one 8-bit sRGB triple to CIELAB under D65.
    /// </summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>The Lab coordinates.</returns>
    internal static LabColour ToLab(byte red, byte green, byte blue)
    {
        double r = Linear(red);
        double g = Linear(green);
        double b = Linear(blue);

        double x = ((ToXyz[0] * r) + (ToXyz[1] * g) + (ToXyz[2] * b)) / WhiteX;
        double y = ((ToXyz[3] * r) + (ToXyz[4] * g) + (ToXyz[5] * b)) / WhiteY;
        double z = ((ToXyz[6] * r) + (ToXyz[7] * g) + (ToXyz[8] * b)) / WhiteZ;

        double fx = Pivot(x);
        double fy = Pivot(y);
        double fz = Pivot(z);

        return new LabColour((116.0 * fy) - 16.0, 500.0 * (fx - fy), 200.0 * (fy - fz));
    }

    /// <summary>
    /// The CIEDE2000 difference between two Lab colours, with <c>kL = kC = kH = 1</c>.
    /// </summary>
    /// <param name="oracle">One colour.</param>
    /// <param name="candidate">The other.</param>
    /// <returns><c>ΔE₀₀</c>, which is zero exactly when the two coordinates are equal.</returns>
    internal static double Difference(LabColour oracle, LabColour candidate)
    {
        double chromaOracle = Math.Sqrt((oracle.A * oracle.A) + (oracle.B * oracle.B));
        double chromaCandidate = Math.Sqrt((candidate.A * candidate.A) + (candidate.B * candidate.B));
        double chromaMean = (chromaOracle + chromaCandidate) / 2.0;

        double seventh = Math.Pow(chromaMean, 7.0);
        double g = 0.5 * (1.0 - Math.Sqrt(seventh / (seventh + RotationPivot)));

        double aOracle = (1.0 + g) * oracle.A;
        double aCandidate = (1.0 + g) * candidate.A;

        double primeOracle = Math.Sqrt((aOracle * aOracle) + (oracle.B * oracle.B));
        double primeCandidate = Math.Sqrt((aCandidate * aCandidate) + (candidate.B * candidate.B));

        double hueOracle = Hue(aOracle, oracle.B);
        double hueCandidate = Hue(aCandidate, candidate.B);

        double deltaLightness = candidate.L - oracle.L;
        double deltaChroma = primeCandidate - primeOracle;

        double product = primeOracle * primeCandidate;
        double deltaHueDegrees;
        if (product == 0.0)
        {
            // Sharma et al., note 2: with either chroma zero the hue is undefined, and the formula
            // is defined so that the hue term drops out rather than being computed from a hue that
            // does not exist.
            deltaHueDegrees = 0.0;
        }
        else
        {
            double raw = hueCandidate - hueOracle;
            deltaHueDegrees = Math.Abs(raw) <= 180.0 ? raw : raw > 180.0 ? raw - 360.0 : raw + 360.0;
        }

        double deltaHue = 2.0 * Math.Sqrt(product) * Math.Sin(Radians(deltaHueDegrees) / 2.0);

        double lightnessMean = (oracle.L + candidate.L) / 2.0;
        double primeMean = (primeOracle + primeCandidate) / 2.0;

        double hueMean;
        if (product == 0.0)
        {
            hueMean = hueOracle + hueCandidate;
        }
        else if (Math.Abs(hueOracle - hueCandidate) <= 180.0)
        {
            hueMean = (hueOracle + hueCandidate) / 2.0;
        }
        else
        {
            hueMean = hueOracle + hueCandidate < 360.0
                ? (hueOracle + hueCandidate + 360.0) / 2.0
                : (hueOracle + hueCandidate - 360.0) / 2.0;
        }

        double t = 1.0
            - (0.17 * Math.Cos(Radians(hueMean - 30.0)))
            + (0.24 * Math.Cos(Radians(2.0 * hueMean)))
            + (0.32 * Math.Cos(Radians((3.0 * hueMean) + 6.0)))
            - (0.20 * Math.Cos(Radians((4.0 * hueMean) - 63.0)));

        double offset = (hueMean - 275.0) / 25.0;
        double rotationAngle = 30.0 * Math.Exp(-(offset * offset));
        double primeSeventh = Math.Pow(primeMean, 7.0);
        double chromaRotation = 2.0 * Math.Sqrt(primeSeventh / (primeSeventh + RotationPivot));

        double lightnessOffset = lightnessMean - 50.0;
        double weightLightness =
            1.0 + ((0.015 * lightnessOffset * lightnessOffset) / Math.Sqrt(20.0 + (lightnessOffset * lightnessOffset)));
        double weightChroma = 1.0 + (0.045 * primeMean);
        double weightHue = 1.0 + (0.015 * primeMean * t);

        double interaction = -Math.Sin(Radians(2.0 * rotationAngle)) * chromaRotation;

        double lightnessTerm = deltaLightness / weightLightness;
        double chromaTerm = deltaChroma / weightChroma;
        double hueTerm = deltaHue / weightHue;

        return Math.Sqrt(
            (lightnessTerm * lightnessTerm)
            + (chromaTerm * chromaTerm)
            + (hueTerm * hueTerm)
            + (interaction * chromaTerm * hueTerm));
    }

    /// <summary>
    /// The CIEDE2000 difference between two 8-bit sRGB triples.
    /// </summary>
    /// <param name="oracleRed">The oracle's red channel.</param>
    /// <param name="oracleGreen">The oracle's green channel.</param>
    /// <param name="oracleBlue">The oracle's blue channel.</param>
    /// <param name="candidateRed">The candidate's red channel.</param>
    /// <param name="candidateGreen">The candidate's green channel.</param>
    /// <param name="candidateBlue">The candidate's blue channel.</param>
    /// <returns><c>ΔE₀₀</c>.</returns>
    internal static double Difference(
        byte oracleRed,
        byte oracleGreen,
        byte oracleBlue,
        byte candidateRed,
        byte candidateGreen,
        byte candidateBlue) =>
        Difference(
            ToLab(oracleRed, oracleGreen, oracleBlue),
            ToLab(candidateRed, candidateGreen, candidateBlue));

    /// <summary>The sRGB transfer function, inverted: an 8-bit channel to linear light.</summary>
    /// <param name="channel">The channel.</param>
    /// <returns>The linear value in [0, 1].</returns>
    private static double Linear(byte channel)
    {
        double value = channel / 255.0;

        return value <= TransferThreshold
            ? value / TransferSlope
            : Math.Pow((value + TransferOffset) / (1.0 + TransferOffset), TransferExponent);
    }

    /// <summary>CIE 15's <c>f(t)</c>: the cube root above <c>ε</c>, its linear extension below.</summary>
    /// <param name="value">The normalised tristimulus value.</param>
    /// <returns><c>f(t)</c>.</returns>
    private static double Pivot(double value) =>
        value > LabEpsilon ? Math.Cbrt(value) : (LabSlope * value) + LabOffset;

    /// <summary>
    /// The hue angle of a rotated <c>(a', b)</c> pair, in degrees on [0, 360).
    /// </summary>
    /// <param name="a">The rotated green–red coordinate.</param>
    /// <param name="b">The blue–yellow coordinate.</param>
    /// <returns>The angle, or 0 for the origin, per Sharma et al. note 1.</returns>
    private static double Hue(double a, double b)
    {
        if (a == 0.0 && b == 0.0)
        {
            return 0.0;
        }

        double degrees = Math.Atan2(b, a) * (180.0 / Math.PI);

        return degrees < 0.0 ? degrees + 360.0 : degrees;
    }

    /// <summary>Degrees to radians.</summary>
    /// <param name="degrees">The angle in degrees.</param>
    /// <returns>The angle in radians.</returns>
    private static double Radians(double degrees) => degrees * (Math.PI / 180.0);
}
