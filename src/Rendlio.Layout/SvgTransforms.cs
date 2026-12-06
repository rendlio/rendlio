namespace Rendlio.Layout;

/// <summary>
/// SVG 1.1 §7.6's <c>transform</c> attribute: the six functions, composed left to right into one
/// <see cref="SvgAffine"/>.
/// </summary>
/// <remarks>
/// FS-01 §2.1.1 grades the whole row <c>rendered</c> because the composition is <b>flattened into
/// the emitted coordinates</b> — FS-08 §3.2's IR has no transform op, and Excel's own export emits
/// none either. There is nothing approximate about that: an affine map takes a cubic to a cubic
/// exactly, so what reaches the IR is the same curve the file drew and not a sampling of it.
/// </remarks>
internal static class SvgTransforms
{
    /// <summary>
    /// How many functions one <c>transform</c> list may hold. A bound rather than a rule: a longer
    /// list is a denial-of-service shape rather than a picture, and every real one is under five.
    /// </summary>
    private const int MaximumFunctions = 256;

    /// <summary>Parses a <c>transform</c> attribute.</summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="transform">The composed map; the identity for an empty list.</param>
    /// <returns>Whether the whole value was a well-formed list of the six functions.</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, out SvgAffine transform)
    {
        transform = SvgAffine.Identity;

        int index = 0;
        int functions = 0;

        SvgNumbers.SkipSeparators(text, ref index);
        while (index < text.Length)
        {
            if (++functions > MaximumFunctions)
            {
                transform = SvgAffine.Identity;
                return false;
            }

            int nameStart = index;
            while (index < text.Length && char.IsAsciiLetter(text[index]))
            {
                index++;
            }

            ReadOnlySpan<char> name = text[nameStart..index];
            SvgNumbers.SkipWhitespace(text, ref index);

            if (name.IsEmpty || index >= text.Length || text[index] != '(')
            {
                transform = SvgAffine.Identity;
                return false;
            }

            index++;
            int close = text[index..].IndexOf(')');
            if (close < 0)
            {
                transform = SvgAffine.Identity;
                return false;
            }

            ReadOnlySpan<char> arguments = text.Slice(index, close);
            index += close + 1;

            if (!TryApply(name, arguments, ref transform))
            {
                transform = SvgAffine.Identity;
                return false;
            }

            SvgNumbers.SkipSeparators(text, ref index);
        }

        return true;
    }

    private static bool TryApply(ReadOnlySpan<char> name, ReadOnlySpan<char> arguments, ref SvgAffine transform)
    {
        Span<double> values = stackalloc double[6];
        int count = 0;
        int index = 0;

        SvgNumbers.SkipSeparators(arguments, ref index);
        while (index < arguments.Length)
        {
            if (count == values.Length || !SvgNumbers.TryReadNumber(arguments, ref index, out values[count]))
            {
                return false;
            }

            count++;
            SvgNumbers.SkipSeparators(arguments, ref index);
        }

        SvgAffine step;
        switch (name)
        {
            case "matrix" when count == 6:
                step = new SvgAffine(values[0], values[1], values[2], values[3], values[4], values[5]);
                break;

            case "translate" when count is 1 or 2:
                step = SvgAffine.Translate(values[0], count == 2 ? values[1] : 0);
                break;

            case "scale" when count is 1 or 2:
                // One argument scales both axes alike, which is SVG 1.1's rule and the reason a
                // uniform scale is the common case the stroke-width row calls exact.
                step = SvgAffine.Scale(values[0], count == 2 ? values[1] : values[0]);
                break;

            case "rotate" when count is 1 or 3:
                {
                    double radians = values[0] * Math.PI / 180.0;
                    double cos = Math.Cos(radians);
                    double sin = Math.Sin(radians);
                    var rotate = new SvgAffine(cos, sin, -sin, cos, 0, 0);

                    // rotate(a cx cy) is translate(cx cy) rotate(a) translate(-cx -cy), which is the
                    // specification's own expansion rather than a second formula.
                    step = count == 1
                        ? rotate
                        : SvgAffine.Concat(
                            SvgAffine.Translate(values[1], values[2]),
                            SvgAffine.Concat(rotate, SvgAffine.Translate(-values[1], -values[2])));
                    break;
                }

            case "skewX" when count == 1:
                step = new SvgAffine(1, 0, Math.Tan(values[0] * Math.PI / 180.0), 1, 0, 0);
                break;

            case "skewY" when count == 1:
                step = new SvgAffine(1, Math.Tan(values[0] * Math.PI / 180.0), 0, 1, 0, 0);
                break;

            default:
                return false;
        }

        transform = SvgAffine.Concat(transform, step);
        return true;
    }
}
