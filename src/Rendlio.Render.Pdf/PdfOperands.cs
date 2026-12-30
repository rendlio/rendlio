using System.Globalization;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// How a number reaches a PDF content stream. FS-07 §2 makes content streams raw operator text
/// generated here, so every operand in one is a string this type produced.
/// </summary>
/// <remarks>
/// <para>
/// <b>Invariant culture, always, and that is not a style preference.</b> A content stream is parsed
/// by a viewer against ISO 32000-1 §7.3.3, whose numeric syntax admits a leading sign, digits and
/// at most one <c>.</c> — nothing else. On a host whose current culture spells the decimal
/// separator <c>,</c> the platform's default formatting would emit <c>36,5</c>, which a viewer
/// reads as the two integers <c>36</c> and <c>5</c>: not a parse error, a silently wrong page. The
/// same host also breaks FS-07 §8's byte-identical guarantee, so the invariant culture is load
/// bearing twice over.
/// </para>
/// <para>
/// <b>Two rules, because FS-07 states two.</b> §5 fixes colour components at four decimal places;
/// §3 says IR coordinates are "written verbatim" and fixes no digit count, so
/// <see cref="Coordinate"/> derives its form rather than inventing one — see its own remarks. The
/// two are separate methods rather than one with a flag because they are separate clauses, and a
/// later edit to either should not be able to move the other. <see cref="AlphaConstant"/> is a
/// third method and not a third rule: §5's <c>ca</c>/<c>CA</c> is the same <c>value / 255</c> over
/// the same byte range, so it delegates to the colour rule rather than restating it — its remarks
/// carry the argument.
/// </para>
/// <para>
/// <b>No exponent, ever.</b> ISO 32000-1 §7.3.3 is explicit that PDF does not accept the
/// exponential form ("1E-07"), which .NET's shortest-round-trip formatting will produce for
/// magnitudes outside roughly 1e-5..1e16. A viewer meeting one is entitled to reject the whole
/// stream, so both methods below are positional by construction.
/// </para>
/// <para>
/// <b>Internal, like every other piece behind the seam.</b> The public surface of this assembly is
/// <see cref="IPdfEmitter"/> and the types it names (FS-07 §1, ADR-001 "the engine targets the
/// interface"); a number formatter is machinery behind it, in the same sense the csproj gives the
/// RFC 1951 pieces behind <see cref="IFlate"/>. The tests reach it through the
/// <c>InternalsVisibleTo</c> that grant already carries.
/// </para>
/// </remarks>
internal static class PdfOperands
{
    /// <summary>
    /// Decimal places in a colour component (FS-07 §5, "component = value/255, 4 decimal places,
    /// invariant culture").
    /// </summary>
    internal const int ColorDecimals = 4;

    /// <summary>
    /// The quantum a coordinate is written to, 1e-4 pt — FS-08 §6.1 rule 6's number contract, which
    /// is the form a point value already has by the time it is in an IR document.
    /// </summary>
    /// <remarks>
    /// Taken from <see cref="IrJson.CanonicalDecimalPlaces"/> rather than restated:
    /// <c>CanonicalJsonBuilder</c> declares that constant the single source for the quantum, and the
    /// operand's whole justification (see <see cref="Coordinate"/>) is that it says the same thing as
    /// the <c>input.ir.json</c> a reader compares it against. Written as a literal here, the two
    /// would agree by coincidence and could be moved apart by an edit to either.
    /// </remarks>
    internal const int CoordinateDecimals = IrJson.CanonicalDecimalPlaces;

    /// <summary>The largest colour component, and the divisor FS-07 §5 names.</summary>
    private const double ComponentMax = 255.0;

    /// <summary>
    /// Formats one colour component for a <c>rg</c> or <c>RG</c> operator: FS-07 §5's
    /// <c>value / 255</c> at <see cref="ColorDecimals"/> decimal places, invariant culture.
    /// </summary>
    /// <remarks>
    /// Fixed four places, so an opaque white writes <c>1.0000</c> rather than <c>1</c> — "4 decimal
    /// places" is what §5 says, and a trimmed spelling would be a second form of the same operand
    /// for goldens to disagree about. The parameter is a <see cref="byte"/> because FS-08 §4 makes
    /// every IR channel one; nothing can arrive out of range, so there is nothing to validate.
    /// </remarks>
    /// <param name="component">The channel value, 0–255, as FS-08 §4 stores it.</param>
    /// <returns>The operand text, e.g. <c>0.2667</c>.</returns>
    internal static string ColorComponent(byte component) =>
        (component / ComponentMax).ToString(
            "F" + ColorDecimals.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);

    /// <summary>
    /// Formats the <c>ca</c> and <c>CA</c> value of an <c>ExtGState</c> (FS-07 §5's
    /// <c>{ca: a/255, CA: a/255}</c>) — ISO 32000-1 §11.6.4.4's constant alpha.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why it delegates instead of formatting.</b> §5 states the four-decimal rule on the
    /// sentence about <c>DeviceRGB</c> operands and states <c>ca</c> as <c>a/255</c> one sentence
    /// later, so the digit count of an alpha constant is not spelled — but the arithmetic is
    /// identical (a <see cref="byte"/> over the same <see cref="ComponentMax"/>) and the two numbers
    /// sit in the same content stream, so a second digit count would be two written forms of one
    /// quantity. Deriving it from <see cref="ColorComponent"/> is what makes that impossible rather
    /// than merely unlikely: there is one implementation, and an edit to §5's digit count moves both
    /// operands together or neither.
    /// </para>
    /// <para>
    /// It is a separate method all the same, because the two are separate clauses and a call site
    /// writing <c>/ca</c> should not have to claim an alpha is a colour component. If §5 ever fixes
    /// a digit count for <c>ca</c> that differs from the colour rule, this is the one line that
    /// changes.
    /// </para>
    /// </remarks>
    /// <param name="alpha">The alpha channel, 0–255, as FS-08 §4 stores it.</param>
    /// <returns>The operand text, e.g. <c>0.5020</c>.</returns>
    internal static string AlphaConstant(byte alpha) => ColorComponent(alpha);

    /// <summary>
    /// A text string (ISO 32000-1 §7.9.2.2) as a hexadecimal string: UTF-16BE behind its byte-order
    /// mark, so that every character is spelled one way and nothing in it has to be escaped.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The operand, angle brackets included.</returns>
    internal static string TextString(string text)
    {
        var operand = new StringBuilder("<FEFF", 6 + (text.Length * 4));
        foreach (char unit in text)
        {
            operand.Append(((int)unit).ToString("X4", CultureInfo.InvariantCulture));
        }

        return operand.Append('>').ToString();
    }

    /// <summary>
    /// Formats one coordinate or length in points, for any operand of the FS-07 §4 operator table
    /// that is a geometry value rather than a colour.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this form.</b> FS-07 §3 says IR coordinates are written verbatim after the page's flip
    /// prefix and fixes no digit count, and FS-07 §5's four-decimal rule is scoped to colour, so the
    /// written form of a coordinate is not stated. It is derived here from the two constraints that
    /// are: the operand must agree with the IR value (§3's "verbatim"), and the bytes must be
    /// identical across runs, cultures and platforms (§8). FS-08 §6.1 rule 6 already settles both
    /// for a point value — round half-to-even at 1e-4 on the binary64 value, normalise <c>-0</c> to
    /// <c>0</c>, write the shortest round-trip digits positionally — and it is the form the number
    /// carries in a canonical IR document, so writing it that way is the one choice that adds no
    /// deviation of its own: the PDF operand and the <c>input.ir.json</c> a reader is comparing it
    /// against say the same thing. Recorded as FS-07 OPEN-8, because a derivation is still a
    /// decision and the goldens of every later operator child will be built on it.
    /// </para>
    /// <para>
    /// <b>Why not call <c>Rendlio.Ir</c>'s.</b> <c>CanonicalJsonBuilder.FormatPt</c> is the same
    /// arithmetic and is <see langword="internal"/> to <c>Rendlio.Ir</c> on purpose — it is part of
    /// how the canonical *JSON* is written, a form FS-08 §2 rule 4 freezes. Reaching it would mean
    /// either widening that freeze's surface or an <c>InternalsVisibleTo</c> from the IR to an
    /// emitter, and neither is a thing to do for a formatter. If a second emitter ever needs this
    /// too, the answer is to promote one implementation under IR change control — the route FS-07 §4
    /// took for <c>GlyphPlacement</c> — and not to write it a third time.
    /// </para>
    /// </remarks>
    /// <param name="valuePt">The value in points, top-left origin (FS-00 §6).</param>
    /// <returns>The operand text, positional and exponent-free, e.g. <c>36</c> or <c>-0.5</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="valuePt"/> is NaN, infinite, or further from zero than
    /// <see cref="IrValidator.MaxMagnitudePt"/>. FS-08 §7 bounds IR geometry so and
    /// <c>IrValidator</c> rejects anything else, so such a value here is an engine bug rather
    /// than bad input — and the alternative, writing <c>NaN</c> or a number of 300 digits into a
    /// content stream, is a corrupt PDF that no viewer can diagnose back to this line.
    /// </exception>
    internal static string Coordinate(double valuePt)
    {
        if (!(Math.Abs(valuePt) <= IrValidator.MaxMagnitudePt))
        {
            throw new ArgumentOutOfRangeException(
                nameof(valuePt),
                valuePt,
                "A PDF content-stream operand must be a real number a reader can hold (ISO 32000-1 §7.3.3 and "
                + "Annex C), and FS-08 §7 already bounds IR geometry so. Run IrValidator before emitting.");
        }

        // Rounding the binary64 value rather than a decimal the producer typed is deliberate and is
        // FS-08 §6.1 rule 6's own choice; CanonicalJsonBuilder.FormatPt carries the worked example
        // of why the two differ at a tie. Math.Round leaves |x| >= 1e16 alone, which is right —
        // every double that large is already an integer, hence already a multiple of 1e-4.
        double rounded = Math.Round(valuePt, CoordinateDecimals, MidpointRounding.ToEven);

        // -0 compares equal to 0, so this one test normalises both zeros. A literal "-0" is legal
        // PDF and would still be a second spelling of one value for a golden to disagree about.
        if (rounded == 0.0)
        {
            return "0";
        }

        string shortest = rounded.ToString("R", CultureInfo.InvariantCulture);
        return shortest.Contains('E', StringComparison.Ordinal) ? ToPositional(shortest) : shortest;
    }

    /// <summary>
    /// Re-renders .NET's exponential form into the positional digits ISO 32000-1 §7.3.3 requires,
    /// keeping the identical shortest-round-trip digits.
    /// </summary>
    /// <param name="shortest">The <c>R</c>-formatted text, known to contain an <c>E</c>.</param>
    /// <returns>The same value, positional.</returns>
    private static string ToPositional(string shortest)
    {
        int exponentAt = shortest.IndexOf('E', StringComparison.Ordinal);
        int exponent = int.Parse(
            shortest.AsSpan(exponentAt + 1),
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture);

        ReadOnlySpan<char> mantissa = shortest.AsSpan(0, exponentAt);
        string sign = string.Empty;
        if (mantissa[0] is '-' or '+')
        {
            sign = mantissa[0] == '-' ? "-" : string.Empty;
            mantissa = mantissa[1..];
        }

        int pointAt = mantissa.IndexOf('.');
        string digits = pointAt < 0
            ? mantissa.ToString()
            : string.Concat(mantissa[..pointAt], mantissa[(pointAt + 1)..]);
        int integerLength = (pointAt < 0 ? mantissa.Length : pointAt) + exponent;

        if (integerLength >= digits.Length)
        {
            return sign + digits + new string('0', integerLength - digits.Length);
        }

        // Unreachable for a value already rounded to 1e-4 — anything under 5e-5 in magnitude has
        // become 0 above — but the conversion stays total so it can never emit a malformed operand.
        if (integerLength <= 0)
        {
            return sign + "0." + new string('0', -integerLength) + digits;
        }

        return sign + digits[..integerLength] + "." + digits[integerLength..];
    }
}
