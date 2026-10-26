using System.Globalization;

namespace Rendlio.Layout;

/// <summary>
/// <c>ST_PositiveUniversalMeasure</c> — the number-with-a-unit-suffix FS-03 §5.1 reads
/// <c>pageSetup/@paperWidth</c> and <c>@paperHeight</c> as ("e.g. <c>210mm</c>, <c>8.5in</c>; units
/// mm|cm|in|pt|pc|pi").
/// </summary>
/// <remarks>
/// <para>
/// <b>Six units, one of which FS-03 gives a constant for and five of which are definitions.</b> §5.1
/// states <c>72 / 25.4</c> for millimetres and names the other five without a factor, because they
/// are not facts about Excel: a point is 1/72 inch and a pica is 12 points by definition, and a
/// centimetre is ten millimetres. ECMA-376 Part 1's <c>ST_UniversalMeasure</c> is where the six
/// spellings come from, and it gives <c>pc</c> and <c>pi</c> as two names for the pica. So nothing
/// here is inferred behaviour — it is arithmetic on units the format itself names.
/// </para>
/// <para>
/// <b>Strict, because the fallback is defined and silence is not.</b> The type's lexical space is
/// <c>[0-9]+(\.[0-9]+)?(mm|cm|in|pt|pc|pi)</c>: no sign, no exponent, no whitespace, no bare number.
/// A value outside it — and a value that parses to zero, which the pattern admits and a page cannot
/// be — is refused here and read by §5.1 as no explicit dimension at all, which is
/// <b>OPEN-16</b>'s implemented fallback. Accepting a looser spelling would put a paper size on the
/// page that the file did not state in a unit the format does not define.
/// </para>
/// </remarks>
internal static class UniversalMeasure
{
    /// <summary>Points in one pica, per ECMA-376's <c>pc</c>/<c>pi</c> units.</summary>
    private const double PointsPerPica = 12.0;

    /// <summary>Millimetres in one centimetre.</summary>
    private const double MillimetresPerCentimetre = 10.0;

    /// <summary>The unit suffixes, longest-first irrelevant because all six are two characters.</summary>
    private static readonly (string Suffix, double PointsPerUnit)[] Units =
    [
        ("mm", PaperSizes.PointsPerInch / PaperSizes.MillimetresPerInch),
        ("cm", MillimetresPerCentimetre * (PaperSizes.PointsPerInch / PaperSizes.MillimetresPerInch)),
        ("in", PaperSizes.PointsPerInch),
        ("pt", 1.0),
        ("pc", PointsPerPica),
        ("pi", PointsPerPica),
    ];

    /// <summary>Reads a positive universal measure into points.</summary>
    /// <param name="value">The attribute value as the file states it, or <see langword="null"/>.</param>
    /// <param name="points">The measure in points; meaningful only when this returns true.</param>
    /// <returns>
    /// Whether the value is a readable, strictly positive measure. <see langword="false"/> for an
    /// absent value, a missing or unknown suffix, a number outside the type's lexical space, and a
    /// measure that is zero or not finite.
    /// </returns>
    internal static bool TryReadPoints(string? value, out double points)
    {
        points = 0.0;
        if (value is null || value.Length < 3)
        {
            return false;
        }

        double perUnit = 0.0;
        foreach ((string suffix, double factor) in Units)
        {
            if (value.EndsWith(suffix, StringComparison.Ordinal))
            {
                perUnit = factor;
                break;
            }
        }

        if (perUnit == 0.0)
        {
            return false;
        }

        // The shape is checked before the parse rather than delegated to a NumberStyles flag,
        // because no combination of flags spells this pattern: AllowDecimalPoint alone still accepts
        // `.5` and `12.`, which `[0-9]+(\.[0-9]+)?` does not, and the two would otherwise reach a
        // page as sizes the format cannot express.
        ReadOnlySpan<char> number = value.AsSpan(0, value.Length - 2);
        if (!IsLexicalDecimal(number))
        {
            return false;
        }

        if (!double.TryParse(
                number,
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out double magnitude))
        {
            return false;
        }

        points = magnitude * perUnit;
        return double.IsFinite(points) && points > 0.0;
    }

    /// <summary>Whether a span is <c>[0-9]+(\.[0-9]+)?</c> exactly.</summary>
    /// <param name="number">The characters before the unit suffix.</param>
    /// <returns>Whether they spell the type's number part.</returns>
    private static bool IsLexicalDecimal(ReadOnlySpan<char> number)
    {
        int point = -1;
        for (int index = 0; index < number.Length; index++)
        {
            char character = number[index];
            if (char.IsAsciiDigit(character))
            {
                continue;
            }

            if (character != '.' || point >= 0)
            {
                return false;
            }

            point = index;
        }

        // Non-empty, and a decimal point that is present has at least one digit on each side.
        return number.Length > 0 && point != 0 && point != number.Length - 1;
    }
}
