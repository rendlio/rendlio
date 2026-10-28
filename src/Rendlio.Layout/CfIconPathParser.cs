using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// Reads one <c>path</c> string of <c>spec/icons/cf-icons.json</c> into the FS-08 §3.1 segment list
/// an <see cref="IrFillPathOp"/> carries.
/// </summary>
/// <remarks>
/// <para>
/// The accepted language is the IR's own path subset written out as text — <c>M</c> (2 arguments),
/// <c>L</c> (2), <c>C</c> (6) and <c>Z</c> (0), absolute coordinates only — and nothing wider. It is
/// deliberately NOT an SVG path parser: SVG admits relative commands, implicit repetition of the
/// previous command, arcs, quadratics, exponent notation and elided leading zeros, none of which the
/// IR has a representation for and all of which a hand-authored asset would only ever contain by
/// mistake. Refusing them here means the mistake is a red build over one glyph rather than a shape
/// that renders wrongly, or an <see cref="IrValidator"/> finding raised much later at emit time
/// about a document whose producer has already forgotten which glyph it came from.
/// </para>
/// <para>
/// Every segment therefore states its own command letter. Implicit repetition (<c>"L 1 1 2 2"</c>
/// for two line segments) is the one SVG shorthand that would be unambiguous here, and it is still
/// refused: it makes an argument-count slip parse successfully as a different, shorter path.
/// </para>
/// </remarks>
internal static class CfIconPathParser
{
    /// <summary>Argument count for each command the IR path language has (FS-08 §3.1).</summary>
    private const int MoveArgs = 2;
    private const int LineArgs = 2;
    private const int CurveArgs = 6;
    private const int CloseArgs = 0;

    /// <summary>Parses <paramref name="text"/> into IR path segments.</summary>
    /// <param name="text">The asset's <c>path</c> string.</param>
    /// <param name="path">The parsed segments, or <see langword="null"/> when parsing failed.</param>
    /// <param name="error">Why parsing failed, or the empty string on success.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> was a well-formed IR path.</returns>
    internal static bool TryParse(
        string text,
        [NotNullWhen(true)] out IrPathSeg[]? path,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(text);

        path = null;
        var segments = new List<IrPathSeg>();
        int i = 0;

        SkipSeparators(text, ref i);
        if (i == text.Length)
        {
            error = "the path is empty; a path needs at least one segment (FS-08 §3.1)";
            return false;
        }

        while (i < text.Length)
        {
            int commandAt = i;
            char command = text[i];
            int expected = command switch
            {
                'M' => MoveArgs,
                'L' => LineArgs,
                'C' => CurveArgs,
                'Z' => CloseArgs,
                _ => -1,
            };

            if (expected < 0)
            {
                error = FormattableString.Invariant($"at offset {commandAt}: '{command}' is not a path command; ")
                    + "the IR path language is M, L, C and Z, absolute and uppercase (FS-08 §3.1)";
                return false;
            }

            if (segments.Count == 0 && command != 'M')
            {
                error = FormattableString.Invariant($"at offset {commandAt}: a path starts with M, not '{command}': ")
                    + "there is no current point otherwise (FS-08 §3.1)";
                return false;
            }

            i++;
            double[] args = expected == 0 ? [] : new double[expected];
            for (int a = 0; a < expected; a++)
            {
                SkipSeparators(text, ref i);
                if (!TryReadNumber(text, ref i, out args[a], out string numberError))
                {
                    error = FormattableString.Invariant(
                        $"at offset {commandAt}: '{command}' takes {expected} argument(s) and argument {a + 1} {numberError}");
                    return false;
                }
            }

            segments.Add(new IrPathSeg(command, args));
            SkipSeparators(text, ref i);
        }

        path = [.. segments];
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Advances past run of separators. Space and comma both separate, as they do in SVG, and both
    /// are optional around a command letter — <c>"M 0 0 L 1 1"</c> and <c>"M0,0L1,1"</c> are the same
    /// path. Tabs and newlines are NOT separators: the asset is one line per path and admitting them
    /// would let a line break inside a coordinate pair pass unnoticed.
    /// </summary>
    private static void SkipSeparators(string text, ref int i)
    {
        while (i < text.Length && (text[i] == ' ' || text[i] == ','))
        {
            i++;
        }
    }

    /// <summary>
    /// Reads one coordinate: an optional <c>'-'</c>, then digits, then optionally <c>'.'</c> and more
    /// digits. No exponent, no leading <c>'+'</c>, and no elided integer part (<c>".5"</c>) — three
    /// ways two textually different assets could produce the same geometry, and three fewer forms a
    /// reader of the asset has to hold in their head. They are not all of them: redundant zeros
    /// (<c>"0.50"</c>, <c>"00.5"</c>) are the same digits-then-fraction shape this grammar already
    /// accepts, so they parse. One spelling per number is therefore a property of the bundled asset
    /// rather than of this parser, and it is pinned as one — by
    /// <c>CfIconAssetTests.Every_coordinate_in_the_asset_is_written_in_exactly_one_spelling</c>.
    /// </summary>
    private static bool TryReadNumber(string text, ref int i, out double value, out string error)
    {
        value = 0;
        int start = i;

        if (i < text.Length && text[i] == '-')
        {
            i++;
        }

        int integerDigits = ReadDigits(text, ref i);
        if (integerDigits == 0)
        {
            error = i < text.Length
                ? FormattableString.Invariant($"is not a number: '{text[i]}' where a digit was expected")
                : "is missing: the path ends here";
            i = start;
            return false;
        }

        if (i < text.Length && text[i] == '.')
        {
            i++;
            if (ReadDigits(text, ref i) == 0)
            {
                error = "is not a number: a decimal point with no digits after it";
                i = start;
                return false;
            }
        }

        // The span is now known to be sign? digits ('.' digits)?, so the only way this parse can
        // fail is overflow to infinity on an absurdly long literal — which double.TryParse reports
        // as success, hence the explicit finiteness check that IrValidator would otherwise make
        // about a document this asset had already reached.
        ReadOnlySpan<char> span = text.AsSpan(start, i - start);
        if (!double.TryParse(
                span,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out value)
            || !double.IsFinite(value))
        {
            error = FormattableString.Invariant($"is not a finite number: '{span.ToString()}'");
            i = start;
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static int ReadDigits(string text, ref int i)
    {
        int start = i;
        while (i < text.Length && text[i] is >= '0' and <= '9')
        {
            i++;
        }

        return i - start;
    }
}
