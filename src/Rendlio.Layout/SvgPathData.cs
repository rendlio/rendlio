namespace Rendlio.Layout;

/// <summary>
/// The <c>path/@d</c> grammar of SVG 1.1 §8.3, whole: every command, absolute and relative,
/// implicit repetition, and the separator-free spellings a minifier writes.
/// </summary>
/// <remarks>
/// <para>FS-01 §2.1.1's <c>rendered</c> table names the mapping this performs —
/// <c>M</c>/<c>m</c>, <c>L</c>/<c>l</c>, <c>H</c>/<c>h</c>, <c>V</c>/<c>v</c> → <c>L</c>;
/// <c>C</c>/<c>c</c>; <c>S</c>/<c>s</c>, <c>Q</c>/<c>q</c>, <c>T</c>/<c>t</c> → cubics
/// <b>exactly</b>; <c>A</c>/<c>a</c> → cubics by the arc rule; <c>Z</c>/<c>z</c> — and the row
/// ends by saying the implicit and separator-free forms "are the grammar Office writes and are
/// read".</para>
/// <para><b>Quadratic to cubic is exact arithmetic, not an approximation.</b> Degree elevation
/// takes the quadratic (P₀, Q, P₂) to the cubic (P₀, P₀ + ⅔(Q − P₀), P₂ + ⅔(Q − P₂), P₂), and the
/// two curves are the same point set — which is what lets §2.1.1 grade <c>Q</c> and <c>T</c>
/// <c>rendered</c> beside <c>C</c>.</para>
/// <para><b>A malformed <c>d</c> is not half-drawn.</b> SVG 1.1's own error handling renders the
/// prefix up to the error, which would leave a hole in the picture with nothing in the report to
/// say so. §2.1.1's closing rule is what applies instead: the value is one no table names, so the
/// picture takes the not-carried path and falls back to its PNG blip with an entry naming the
/// construct. This method therefore answers <see langword="false"/> and emits nothing, rather than
/// answering with a prefix.</para>
/// </remarks>
internal static class SvgPathData
{
    /// <summary>Parses one <c>d</c> value into <paramref name="builder"/>.</summary>
    /// <param name="d">The attribute value.</param>
    /// <param name="builder">The builder, which applies the CTM and owns the segment budget.</param>
    /// <returns>
    /// Whether the whole value was well-formed. On <see langword="false"/> the caller discards the
    /// builder: a partially parsed path is never drawn.
    /// </returns>
    internal static bool TryParse(ReadOnlySpan<char> d, SvgPathBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        int index = 0;
        char command = '\0';
        char previousCommand = '\0';

        // The current point, the subpath's start (where Z returns to) and the previous curve's
        // second control point, which S and T reflect about the current point.
        double x = 0, y = 0;
        double startX = 0, startY = 0;
        double controlX = 0, controlY = 0;
        bool started = false;

        SvgNumbers.SkipSeparators(d, ref index);
        while (index < d.Length)
        {
            char letter = d[index];
            if (IsCommand(letter))
            {
                index++;
                command = letter;
            }
            else if (command == '\0')
            {
                // A number where the first command letter should be. Nothing has a current point
                // yet, so there is no command to repeat implicitly.
                return false;
            }
            else if (command is 'Z' or 'z')
            {
                // Z takes no arguments, so a number after one is not an implicit repetition of
                // anything — it is a malformed path.
                return false;
            }
            else
            {
                // Implicit repetition: a second coordinate set after M continues as L, per SVG 1.1
                // section 8.3.2, and every other command repeats as itself.
                command = command switch { 'M' => 'L', 'm' => 'l', _ => command };
            }

            bool relative = char.IsLower(command);
            double originX = relative ? x : 0;
            double originY = relative ? y : 0;

            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    {
                        if (!TryReadPoint(d, ref index, originX, originY, out x, out y))
                        {
                            return false;
                        }

                        builder.MoveTo(x, y);
                        startX = x;
                        startY = y;
                        started = true;
                        break;
                    }

                case 'L':
                    {
                        if (!started || !TryReadPoint(d, ref index, originX, originY, out x, out y))
                        {
                            return false;
                        }

                        builder.LineTo(x, y);
                        break;
                    }

                case 'H':
                    {
                        if (!started || !TryReadCoordinate(d, ref index, originX, out x))
                        {
                            return false;
                        }

                        builder.LineTo(x, y);
                        break;
                    }

                case 'V':
                    {
                        if (!started || !TryReadCoordinate(d, ref index, originY, out y))
                        {
                            return false;
                        }

                        builder.LineTo(x, y);
                        break;
                    }

                case 'C':
                    {
                        if (!started
                            || !TryReadPoint(d, ref index, originX, originY, out double c1x, out double c1y)
                            || !TryReadPoint(d, ref index, originX, originY, out double c2x, out double c2y)
                            || !TryReadPoint(d, ref index, originX, originY, out x, out y))
                        {
                            return false;
                        }

                        builder.CurveTo(c1x, c1y, c2x, c2y, x, y);
                        controlX = c2x;
                        controlY = c2y;
                        break;
                    }

                case 'S':
                    {
                        // The first control point is the reflection of the previous curve's second one
                        // about the current point — and is the current point itself when the previous
                        // command was not a cubic, which is SVG 1.1 section 8.3.6's rule.
                        (double r1x, double r1y) = IsCubic(previousCommand)
                            ? ((2 * x) - controlX, (2 * y) - controlY)
                            : (x, y);

                        if (!started
                            || !TryReadPoint(d, ref index, originX, originY, out double c2x, out double c2y)
                            || !TryReadPoint(d, ref index, originX, originY, out x, out y))
                        {
                            return false;
                        }

                        builder.CurveTo(r1x, r1y, c2x, c2y, x, y);
                        controlX = c2x;
                        controlY = c2y;
                        break;
                    }

                case 'Q':
                    {
                        if (!started
                            || !TryReadPoint(d, ref index, originX, originY, out double qx, out double qy)
                            || !TryReadPoint(d, ref index, originX, originY, out double endX, out double endY))
                        {
                            return false;
                        }

                        Quadratic(builder, x, y, qx, qy, endX, endY);
                        controlX = qx;
                        controlY = qy;
                        x = endX;
                        y = endY;
                        break;
                    }

                case 'T':
                    {
                        // Same reflection rule as S, over the previous QUADRATIC control point.
                        (double qx, double qy) = IsQuadratic(previousCommand)
                            ? ((2 * x) - controlX, (2 * y) - controlY)
                            : (x, y);

                        if (!started
                            || !TryReadPoint(d, ref index, originX, originY, out double endX, out double endY))
                        {
                            return false;
                        }

                        Quadratic(builder, x, y, qx, qy, endX, endY);
                        controlX = qx;
                        controlY = qy;
                        x = endX;
                        y = endY;
                        break;
                    }

                case 'A':
                    {
                        if (!started
                            || !TryReadNumber(d, ref index, out double rx)
                            || !TryReadNumber(d, ref index, out double ry)
                            || !TryReadNumber(d, ref index, out double rotation)
                            || !TryReadFlag(d, ref index, out bool largeArc)
                            || !TryReadFlag(d, ref index, out bool sweep)
                            || !TryReadPoint(d, ref index, originX, originY, out double endX, out double endY))
                        {
                            return false;
                        }

                        builder.ArcTo(x, y, endX, endY, rx, ry, rotation, largeArc, sweep);
                        x = endX;
                        y = endY;
                        break;
                    }

                case 'Z':
                    {
                        if (!started)
                        {
                            return false;
                        }

                        builder.Close();

                        // SVG 1.1 section 8.3.4: after Z the current point is the subpath's start, so a
                        // following relative command is relative to THAT and not to where the pen was.
                        x = startX;
                        y = startY;
                        break;
                    }

                default:
                    return false;
            }

            previousCommand = command;
            SvgNumbers.SkipSeparators(d, ref index);
        }

        return true;
    }

    /// <summary>
    /// Emits a quadratic as the cubic with the same point set — exact degree elevation, which is
    /// why FS-01 §2.1.1 grades <c>Q</c>/<c>T</c> <c>rendered</c>.
    /// </summary>
    private static void Quadratic(
        SvgPathBuilder builder,
        double x0,
        double y0,
        double qx,
        double qy,
        double x2,
        double y2)
    {
        const double twoThirds = 2.0 / 3.0;

        builder.CurveTo(
            x0 + (twoThirds * (qx - x0)),
            y0 + (twoThirds * (qy - y0)),
            x2 + (twoThirds * (qx - x2)),
            y2 + (twoThirds * (qy - y2)),
            x2,
            y2);
    }

    private static bool IsCommand(char c) =>
        c is 'M' or 'm' or 'L' or 'l' or 'H' or 'h' or 'V' or 'v'
            or 'C' or 'c' or 'S' or 's' or 'Q' or 'q' or 'T' or 't'
            or 'A' or 'a' or 'Z' or 'z';

    private static bool IsCubic(char command) => command is 'C' or 'c' or 'S' or 's';

    private static bool IsQuadratic(char command) => command is 'Q' or 'q' or 'T' or 't';

    private static bool TryReadNumber(ReadOnlySpan<char> d, ref int index, out double value)
    {
        SvgNumbers.SkipSeparators(d, ref index);
        return SvgNumbers.TryReadNumber(d, ref index, out value);
    }

    private static bool TryReadCoordinate(ReadOnlySpan<char> d, ref int index, double origin, out double value)
    {
        if (!TryReadNumber(d, ref index, out value))
        {
            return false;
        }

        value += origin;
        return true;
    }

    private static bool TryReadPoint(
        ReadOnlySpan<char> d,
        ref int index,
        double originX,
        double originY,
        out double x,
        out double y)
    {
        y = 0;
        return TryReadCoordinate(d, ref index, originX, out x)
            && TryReadCoordinate(d, ref index, originY, out y);
    }

    /// <summary>
    /// Reads an arc flag: exactly one <c>'0'</c> or <c>'1'</c>, with no separator needed before the
    /// number after it.
    /// </summary>
    /// <remarks>
    /// This is the reason the arc command needs its own reader rather than seven calls to
    /// <see cref="SvgNumbers.TryReadNumber"/>. In <c>a1 1 0 011 5 5</c> the two flags and the first
    /// coordinate are the run <c>011</c>: a number reader would take all three digits as eleven and
    /// then run out of arguments. SVG 1.1 §8.3.8's grammar makes a flag a single character
    /// precisely so this spelling is unambiguous, and it is what every minifier emits.
    /// </remarks>
    private static bool TryReadFlag(ReadOnlySpan<char> d, ref int index, out bool value)
    {
        SvgNumbers.SkipSeparators(d, ref index);

        if (index < d.Length && d[index] is '0' or '1')
        {
            value = d[index] == '1';
            index++;
            return true;
        }

        value = false;
        return false;
    }
}
