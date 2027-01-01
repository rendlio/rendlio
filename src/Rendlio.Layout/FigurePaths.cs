using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>The outlines that the check boxes of a sheet and of its cells are drawn with (FS-03 §8.11, §14.4).</summary>
internal static class FigurePaths
{
    /// <summary>A closed polygon.</summary>
    /// <param name="corners">Its corners.</param>
    /// <returns>The outline.</returns>
    internal static List<IrPathSeg> Polygon(params ReadOnlySpan<(double X, double Y)> corners)
    {
        var path = new List<IrPathSeg>(corners.Length + 1);
        foreach ((double x, double y) in corners)
        {
            path.Add(new IrPathSeg(path.Count == 0 ? 'M' : 'L', [x, y]));
        }

        path.Add(new IrPathSeg('Z', []));
        return path;
    }

    /// <summary>A rectangle whose corners are quarters of a circle; a circle when the radius is half its side.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="radius">The radius, cut to half the shorter side.</param>
    /// <returns>The outline, clockwise.</returns>
    internal static List<IrPathSeg> Rounded(IrRect rect, double radius)
    {
        double r = Math.Min(radius, Math.Min(rect.W, rect.H) / 2.0);
        double k = r * (1.0 - ArrowheadGeometry.Kappa);
        double right = rect.X + rect.W;
        double bottom = rect.Y + rect.H;
        return
        [
            new('M', [rect.X + r, rect.Y]),
            new('L', [right - r, rect.Y]),
            new('C', [right - k, rect.Y, right, rect.Y + k, right, rect.Y + r]),
            new('L', [right, bottom - r]),
            new('C', [right, bottom - k, right - k, bottom, right - r, bottom]),
            new('L', [rect.X + r, bottom]),
            new('C', [rect.X + k, bottom, rect.X, bottom - k, rect.X, bottom - r]),
            new('L', [rect.X, rect.Y + r]),
            new('C', [rect.X, rect.Y + k, rect.X + k, rect.Y, rect.X + r, rect.Y]),
            new('Z', []),
        ];
    }
}
