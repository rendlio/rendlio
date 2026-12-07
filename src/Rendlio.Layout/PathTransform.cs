using System.Collections.Immutable;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// Bakes a <see cref="ShapeTransform"/> into an outline's coordinates, which is the only way the IR
/// can carry one (FS-08 §3.2: no transforms — everything is in the coordinates producer-side).
/// </summary>
internal static class PathTransform
{
    /// <summary>Maps every coordinate of one path.</summary>
    /// <param name="segments">The path, in the space <paramref name="transform"/> maps from.</param>
    /// <param name="transform">The transform.</param>
    /// <returns>A new path in the mapped space.</returns>
    /// <remarks>
    /// Arguments alternate <c>x</c>, <c>y</c> from index 0 for every command the IR has — <c>M</c>
    /// and <c>L</c> are one point, <c>C</c> is three, <c>Z</c> has none — so one loop over the pairs
    /// serves all four and there is no per-command table to keep in step with FS-08 §3.1. The same
    /// shape and the same reason as <c>CfIcon.ToFillPathOps</c>.
    /// </remarks>
    internal static ImmutableArray<IrPathSeg> Apply(
        ImmutableArray<IrPathSeg> segments,
        ShapeTransform transform)
    {
        if (segments.IsDefaultOrEmpty)
        {
            return [];
        }

        ImmutableArray<IrPathSeg>.Builder mapped =
            ImmutableArray.CreateBuilder<IrPathSeg>(segments.Length);

        foreach (IrPathSeg segment in segments)
        {
            double[] args = new double[segment.Args.Length];
            for (int a = 0; a + 1 < args.Length; a += 2)
            {
                (double x, double y) = transform.Apply(segment.Args[a], segment.Args[a + 1]);
                args[a] = x;
                args[a + 1] = y;
            }

            mapped.Add(new IrPathSeg(segment.Cmd, args));
        }

        return mapped.MoveToImmutable();
    }

    /// <summary>Maps every coordinate of every subpath, keeping each one's fill and stroke.</summary>
    /// <param name="subpaths">The outline.</param>
    /// <param name="transform">The transform.</param>
    /// <returns>The mapped outline, in the same order.</returns>
    internal static ImmutableArray<ShapeSubpath> Apply(
        ImmutableArray<ShapeSubpath> subpaths,
        ShapeTransform transform)
    {
        if (subpaths.IsDefaultOrEmpty)
        {
            return [];
        }

        ImmutableArray<ShapeSubpath>.Builder mapped =
            ImmutableArray.CreateBuilder<ShapeSubpath>(subpaths.Length);

        foreach (ShapeSubpath subpath in subpaths)
        {
            mapped.Add(subpath with { Segments = Apply(subpath.Segments, transform) });
        }

        return mapped.MoveToImmutable();
    }
}
