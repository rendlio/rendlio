using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>
/// How many pages draw the letters of a text (FS-19 §7.7). Each has those whole that it shows; and a shadow without a blur is the
/// letters again, which the pages have that it is moved to. One with a blur is a single picture, which its pages share.
/// </summary>
/// <param name="windows">What the pages of the sheet show of it.</param>
/// <param name="thrown">How far the shadow of the shape moves the letters, or null where it has a blur or the shape has none.</param>
internal sealed class LetterPages(SheetWindows windows, (double X, double Y)? thrown)
{
    /// <summary>
    /// The largest side of a letter, in points, whose looks count once on a page: ten inches. The sides that a curve is cut
    /// into grow as the root of its size.
    /// </summary>
    private const double LargeLetterPt = 720.0;

    /// <summary>
    /// How often the looks of a text's letters count: once for every page that draws the letter, and a letter of more than ten
    /// inches as often again as the root of its size says. A warp makes one as high as its frame, and that may be a hundred
    /// pages.
    /// </summary>
    /// <param name="laid">The letters.</param>
    /// <param name="governor">The run's governor, whose clock runs on.</param>
    /// <returns>The average over all looks: one where every letter stands on one page.</returns>
    internal double Spread(LaidLetters laid, ResourceGovernor? governor)
    {
        double looks = 0.0;
        double spread = 0.0;
        foreach (LetterGroup group in laid.Groups)
        {
            governor?.Checkpoint(PipelineStage.Layout);
            double each = 1.0 + ShapeTextLayout.LooksOfEach(group.Look.Fill, group.Look.Line is not null, group.Look.Effects);
            (double X, double Y)[] places = Places(group, laid.ToSheet);
            foreach ((_, IrRect letter) in Letters(group.Outline, laid.ToSheet))
            {
                looks += each;
                spread += each
                    * Drawing(letter, group, places)
                    * Math.Sqrt(Math.Max(1.0, Math.Max(letter.W, letter.H) / LargeLetterPt));
            }
        }

        return looks > 0.0 ? spread / looks : 1.0;
    }

    /// <summary>
    /// How many corners and dashes the line around letters has that an effect shows. Where the frame cuts them, a shadow of the
    /// shape without a blur has each dash as an outline of its own, and that on every page that draws it.
    /// </summary>
    /// <param name="group">The letters.</param>
    /// <param name="toSheet">What takes their outlines to the sheet.</param>
    /// <param name="dash">The dashes.</param>
    /// <param name="clip">Where the frame cuts the letters, or null.</param>
    internal double Dashes(LetterGroup group, ShapeTransform toSheet, ImmutableArray<double> dash, ShapeTextClip? clip)
    {
        ImmutableArray<IrPathSeg> outline = PathTransform.Apply(group.Outline, toSheet);
        (Range At, IrRect Box)[] letters = [.. Letters(outline, ShapeTransform.Identity)];
        double half = ShapeFramePainter.DrawnWidthPt(group.Look.Line) / 2.0;
        if (thrown is null || clip is null || !Own(group, toSheet).Any(place => letters.Any(letter => ShapeFramePlan.IsCut(Placed(letter.Box, place, half), clip))))
        {
            return StrokeOutline.Pieces(outline, dash);
        }

        (double X, double Y)[] places = Places(group, toSheet);
        return letters.Sum(letter => StrokeOutline.Pieces(outline[letter.At], dash) * Drawing(letter.Box, group, places));
    }

    /// <summary>How many pages draw one letter: where it stands, or where a shadow has it again, whichever are more.</summary>
    private int Drawing(IrRect letter, LetterGroup group, (double X, double Y)[] places)
    {
        double beyond = ShapeFramePlan.PointReach * ShapeFramePainter.DrawnWidthPt(group.Look.Line);
        int most = 1;
        foreach ((double X, double Y) place in places)
        {
            most = Math.Max(most, windows.Count(Placed(letter, place, beyond)));
        }

        return most;
    }

    private static IrRect Placed(IrRect letter, (double X, double Y) place, double beyond) => new(
        letter.X + place.X - beyond, letter.Y + place.Y - beyond, letter.W + (2.0 * beyond), letter.H + (2.0 * beyond));

    /// <summary>How far from their own place letters are drawn: as <see cref="Own"/>, and where the shape's shadow moves that.</summary>
    /// <param name="group">The letters.</param>
    /// <param name="toSheet">What takes their outlines to the sheet.</param>
    internal (double X, double Y)[] Places(LetterGroup group, ShapeTransform toSheet)
    {
        (double X, double Y)[] own = Own(group, toSheet);
        return thrown is var (x, y) ? [.. own, .. own.Select(place => (place.X + x, place.Y + y))] : own;
    }

    /// <summary>How far from their own place their run draws letters: there, and where a shadow moves them that is the letters again.</summary>
    private static (double X, double Y)[] Own(LetterGroup group, ShapeTransform toSheet) =>
        group.Look.Effects?.Shadow is { } shadow
            && ShapeFramePainter.MovedAlone(
                shadow with { RotatesWithShape = true }, ShapeTransform.Compose(toSheet, ShapeTransform.Box(group.Box)), group.Box) is { } moved
            ? [(0.0, 0.0), moved]
            : [(0.0, 0.0)];

    /// <summary>The single outlines of a path, and what each covers on the sheet.</summary>
    private static IEnumerable<(Range At, IrRect Box)> Letters(ImmutableArray<IrPathSeg> path, ShapeTransform toSheet)
    {
        for (int from = 0, next; from < path.Length; from = next)
        {
            (double left, double top) = (double.PositiveInfinity, double.PositiveInfinity);
            (double right, double bottom) = (double.NegativeInfinity, double.NegativeInfinity);
            for (next = from; next < path.Length && (next == from || path[next].Cmd != 'M'); next++)
            {
                double[] args = path[next].Args;
                for (int at = 0; at + 1 < args.Length; at += 2)
                {
                    (double x, double y) = toSheet.Apply(args[at], args[at + 1]);
                    (left, right) = (Math.Min(left, x), Math.Max(right, x));
                    (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
                }
            }

            if (right >= left && bottom >= top)
            {
                yield return (from..next, new IrRect(left, top, right - left, bottom - top));
            }
        }
    }
}
