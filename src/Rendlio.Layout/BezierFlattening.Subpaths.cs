using System.Collections.Immutable;

namespace Rendlio.Layout;

/// <content>A shape's outline, whose parts Rendlio.Charts, which has the rest of this type too, does not know.</content>
internal static partial class BezierFlattening
{
    /// <summary>Flattens a whole outline at <see cref="TolerancePt"/>.</summary>
    /// <param name="subpaths">The outline.</param>
    /// <returns>Every run of every subpath, in order.</returns>
    internal static ImmutableArray<ImmutableArray<(double X, double Y)>> Flatten(
        ImmutableArray<ShapeSubpath> subpaths)
    {
        if (subpaths.IsDefaultOrEmpty)
        {
            return [];
        }

        ImmutableArray<ImmutableArray<(double X, double Y)>>.Builder all =
            ImmutableArray.CreateBuilder<ImmutableArray<(double X, double Y)>>();

        foreach (ShapeSubpath subpath in subpaths)
        {
            all.AddRange(Flatten(subpath.Segments, TolerancePt));
        }

        return all.ToImmutable();
    }
}
