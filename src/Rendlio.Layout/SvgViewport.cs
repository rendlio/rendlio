namespace Rendlio.Layout;

/// <summary>How a viewBox is fitted into its viewport — SVG 1.1 §7.8's <c>preserveAspectRatio</c>.</summary>
/// <param name="AlignX">0 = xMin, 1 = xMid, 2 = xMax.</param>
/// <param name="AlignY">0 = yMin, 1 = yMid, 2 = yMax.</param>
/// <param name="Uniform">Whether the two axes share one scale — <see langword="false"/> is <c>none</c>.</param>
/// <param name="Slice">Whether the fit covers rather than fits; meaningless when not uniform.</param>
internal readonly record struct SvgAspectRatio(int AlignX, int AlignY, bool Uniform, bool Slice)
{
    /// <summary>
    /// <c>xMidYMid meet</c> — the initial value, and the one FS-01 §2.1.1 grades <c>rendered</c>.
    /// </summary>
    internal static SvgAspectRatio Default { get; } = new(1, 1, true, false);
}

/// <summary>
/// What a viewport-establishing element resolves to: the map into its parent's space, and the
/// rectangle <c>overflow: hidden</c> clips to.
/// </summary>
/// <param name="Transform">The map from the new user space to the parent's.</param>
/// <param name="ContentX">The clip rectangle's left edge, in the NEW user space.</param>
/// <param name="ContentY">The clip rectangle's top edge, in the new user space.</param>
/// <param name="ContentWidth">The clip rectangle's width, in the new user space.</param>
/// <param name="ContentHeight">The clip rectangle's height, in the new user space.</param>
internal readonly record struct SvgViewportFit(
    SvgAffine Transform,
    double ContentX,
    double ContentY,
    double ContentWidth,
    double ContentHeight);

/// <summary>
/// SVG 1.1 §7.7–§7.8's viewport transform: how a <c>viewBox</c> lands inside the rectangle it is
/// given, under <c>preserveAspectRatio</c>.
/// </summary>
/// <remarks>
/// <para><b>This is the one place FS-01 §2.1.1 chooses the specification over the oracle, and it
/// says so.</b> Excel's exporter ignores <c>preserveAspectRatio</c> entirely — it always stretches
/// the viewBox onto the frame in x and y independently, and clips to the viewport whatever
/// <c>overflow</c> says. Following that would mean deforming every icon whose frame a user has
/// since dragged out of square, to reproduce what reads as a defect rather than a rule. Both rows
/// are graded <c>approximated</c> and report the deviation, so the choice is recorded rather than
/// silent — and the construct is absent from real files in any case:
/// <c>preserveAspectRatio</c> appears in none of the 35 census parts and <c>overflow</c> is
/// <c>hidden</c> in all 35. What real files do carry is the initial value in a frame out of the
/// viewBox's aspect, which this fit letterboxes; the walker measures that letterbox
/// (<see cref="SvgTranslation.Letterbox"/>) and layer 7 reports it, because only layer 7 knows the
/// frame is the picture's own (RE-1254).</para>
/// <para><b>The clip rectangle is the viewBox's, not the viewport's.</b> §2.1.1's viewport
/// paragraph says what <c>overflow: visible</c> buys in so many words — "content outside the
/// viewBox is drawn" — so the rectangle <c>hidden</c> withholds is the viewBox, which under
/// <c>meet</c> is the letterboxed inner rectangle and under <c>slice</c> is larger than the frame.
/// Intersecting it with the frame gives the single <c>clipRect</c> the translator emits either
/// way.</para>
/// </remarks>
internal static class SvgViewport
{
    /// <summary>Parses a <c>preserveAspectRatio</c> value.</summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="ratio">The parsed value.</param>
    /// <returns>
    /// Whether it was inside the subset. <c>defer</c> is refused: SVG 1.1 gives it meaning only on
    /// <c>image</c>, which §2.1.1 does not carry, so on anything else it is a value no table names.
    /// </returns>
    internal static bool TryParseAspectRatio(string text, out SvgAspectRatio ratio)
    {
        ArgumentNullException.ThrowIfNull(text);

        ratio = SvgAspectRatio.Default;

        // Split as written, NOT lower-cased. SVG 1.1 §7.8's keywords are case-sensitive — the
        // grammar spells `xMidYMid` and `slice` exactly — and folding the value first would read
        // `XMIDYMID SLICE` as the nearest legal spelling. §2.1.1's closing rule puts a spelling no
        // table names on the not-carried path instead, which is what every token below now takes.
        // This is the one value in the subset that is not a CSS keyword, so the ASCII-insensitive
        // fold SvgProperties.Apply does for `MITER` deliberately does not reach here.
        string[] tokens = text.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (tokens.Length is 0 or > 2)
        {
            return false;
        }

        bool slice = false;
        if (tokens.Length == 2)
        {
            bool? meetOrSlice = tokens[1] switch
            {
                "meet" => false,
                "slice" => true,
                _ => null,
            };

            if (meetOrSlice is null)
            {
                return false;
            }

            slice = meetOrSlice.Value;
        }

        if (tokens[0].Equals("none", StringComparison.Ordinal))
        {
            ratio = new SvgAspectRatio(1, 1, false, slice);
            return true;
        }

        // SVG 1.1 §7.8 spells the nine align keywords `xMinYMin` … `xMaxYMax`: a lower-case `x`,
        // an upper-case `Y` at index 4, and a capitalised triple on each axis. Matched exactly, so
        // `xmidymid` and `XMIDYMID` are both values no table names rather than near misses.
        if (tokens[0].Length != 8
            || tokens[0][0] != 'x'
            || tokens[0][4] != 'Y')
        {
            return false;
        }

        int alignX = tokens[0].AsSpan(1, 3) switch
        {
            "Min" => 0,
            "Mid" => 1,
            "Max" => 2,
            _ => -1,
        };

        int alignY = tokens[0].AsSpan(5, 3) switch
        {
            "Min" => 0,
            "Mid" => 1,
            "Max" => 2,
            _ => -1,
        };

        if (alignX < 0 || alignY < 0)
        {
            return false;
        }

        ratio = new SvgAspectRatio(alignX, alignY, true, slice);
        return true;
    }

    /// <summary>
    /// SVG 1.1 §7.7's viewport transform: the map that puts the viewBox
    /// (<paramref name="boxX"/>, <paramref name="boxY"/>, <paramref name="boxWidth"/>,
    /// <paramref name="boxHeight"/>) inside the rectangle
    /// (<paramref name="viewportX"/>, <paramref name="viewportY"/>, <paramref name="viewportWidth"/>,
    /// <paramref name="viewportHeight"/>) under <paramref name="ratio"/>.
    /// </summary>
    /// <param name="boxX">The viewBox's min-x.</param>
    /// <param name="boxY">The viewBox's min-y.</param>
    /// <param name="boxWidth">The viewBox's width; must be positive.</param>
    /// <param name="boxHeight">The viewBox's height; must be positive.</param>
    /// <param name="viewportX">The viewport rectangle's left edge, parent user units.</param>
    /// <param name="viewportY">The viewport rectangle's top edge, parent user units.</param>
    /// <param name="viewportWidth">The viewport rectangle's width, parent user units.</param>
    /// <param name="viewportHeight">The viewport rectangle's height, parent user units.</param>
    /// <param name="ratio">The resolved <c>preserveAspectRatio</c>.</param>
    /// <returns>The fit: the transform, and the viewBox as the clip rectangle it becomes.</returns>
    internal static SvgViewportFit Fit(
        double boxX,
        double boxY,
        double boxWidth,
        double boxHeight,
        double viewportX,
        double viewportY,
        double viewportWidth,
        double viewportHeight,
        SvgAspectRatio ratio)
    {
        double scaleX = viewportWidth / boxWidth;
        double scaleY = viewportHeight / boxHeight;

        if (ratio.Uniform)
        {
            double scale = ratio.Slice ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
            scaleX = scale;
            scaleY = scale;
        }

        double translateX = viewportX - (boxX * scaleX);
        double translateY = viewportY - (boxY * scaleY);

        // The alignment keywords distribute whatever the uniform scale left over. Skipped under
        // `none`, where the leftover is zero in exact arithmetic and a rounding artefact in
        // binary64 -- adding half of one would move the picture by a few ulps for no reason.
        if (ratio.Uniform)
        {
            translateX += ratio.AlignX * (viewportWidth - (boxWidth * scaleX)) / 2;
            translateY += ratio.AlignY * (viewportHeight - (boxHeight * scaleY)) / 2;
        }

        return new SvgViewportFit(
            SvgAffine.Concat(SvgAffine.Translate(translateX, translateY), SvgAffine.Scale(scaleX, scaleY)),
            boxX,
            boxY,
            boxWidth,
            boxHeight);
    }
}
