using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The <c>text</c> ops of a laid-out cell, for the assertions that are about glyphs and were
/// written before FS-06 §8's decoration rects could stand beside them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="CellContent.Ops"/> became <c>IrOp</c> when RE-639 wired FS-06 §8: a decorated cell's
/// list is its <c>text</c> ops with the rules interleaved after the run each crosses. Every cell
/// these helpers are used on states no underline and no strike, so the projection is total — and it
/// <b>throws</b> rather than filtering, because a rect appearing in one of those cells would be a
/// finding and a filter would swallow it.
/// </para>
/// <para>
/// A test whose subject <em>is</em> a decoration reads <see cref="CellContent.Ops"/> directly, in
/// order, which is the only way to see FS-06 §8's paint order at all.
/// </para>
/// </remarks>
internal static class CellOps
{
    /// <summary>One laid-out cell's ops, every one of which must be a <c>text</c> op.</summary>
    /// <param name="content">The cell.</param>
    /// <returns>The ops, in paint order.</returns>
    internal static IReadOnlyList<IrTextOp> Text(CellContent content) => Text(content.Ops);

    /// <summary>An op list every member of which must be a <c>text</c> op.</summary>
    /// <param name="ops">The ops.</param>
    /// <returns>The ops, in order.</returns>
    /// <exception cref="InvalidOperationException">One of them is not.</exception>
    internal static IReadOnlyList<IrTextOp> Text(IReadOnlyList<IrOp> ops)
    {
        List<IrTextOp> text = new(ops.Count);
        for (int index = 0; index < ops.Count; index++)
        {
            text.Add(ops[index] as IrTextOp
                ?? throw new InvalidOperationException(
                    $"Op {index} is a {ops[index].Op}; this cell was expected to draw text alone."));
        }

        return text;
    }

    /// <summary>One laid-out cell's ops, every one of which must be a <c>fillPath</c> op.</summary>
    /// <param name="content">The cell — an angled one, after FS-03 §8.6 step 5.</param>
    /// <returns>The ops, in paint order.</returns>
    /// <exception cref="InvalidOperationException">One of them is not.</exception>
    /// <remarks>
    /// The mirror of <see cref="Text(CellContent)"/> and total for the same reason: an angled cell
    /// whose face carries outlines emits paths and nothing else, so a <c>text</c> op among them is a
    /// finding rather than something to filter out.
    /// </remarks>
    internal static IReadOnlyList<IrFillPathOp> Paths(CellContent content)
    {
        List<IrFillPathOp> paths = new(content.Ops.Count);
        for (int index = 0; index < content.Ops.Count; index++)
        {
            paths.Add(content.Ops[index] as IrFillPathOp
                ?? throw new InvalidOperationException(
                    $"Op {index} is a {content.Ops[index].Op}; this cell was expected to draw outlines alone."));
        }

        return paths;
    }

    /// <summary>The box a path's own points span.</summary>
    /// <param name="path">The segments.</param>
    /// <returns>The bounding rectangle of every coordinate the path names.</returns>
    /// <remarks>
    /// <b>The control points' hull and not the curve's tight bounds</b>, which for a cubic is the
    /// larger of the two: a Bézier lies inside its control polygon. So "the ink is inside this box"
    /// is a claim this answer <em>establishes</em>, and "the ink reaches this far" is one it does
    /// not — every assertion built on it must be of the first kind. That is the honest reading and it
    /// costs nothing here, since what §8.6 step 4 asks about is containment.
    /// </remarks>
    internal static IrRect Bounds(IReadOnlyList<IrPathSeg> path)
    {
        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;

        foreach (IrPathSeg segment in path)
        {
            for (int at = 0; at + 1 < segment.Args.Length; at += 2)
            {
                left = Math.Min(left, segment.Args[at]);
                right = Math.Max(right, segment.Args[at]);
                top = Math.Min(top, segment.Args[at + 1]);
                bottom = Math.Max(bottom, segment.Args[at + 1]);
            }
        }

        if (double.IsInfinity(left))
        {
            throw new InvalidOperationException("A path with no point has no bounds; FS-08 §3.1 has no empty path.");
        }

        return new IrRect(left, top, right - left, bottom - top);
    }

    /// <summary>The box a whole cell's outlines span.</summary>
    /// <param name="paths">The cell's <c>fillPath</c> ops.</param>
    /// <returns>The union of their <see cref="Bounds(IReadOnlyList{IrPathSeg})"/>.</returns>
    internal static IrRect Bounds(IReadOnlyList<IrFillPathOp> paths)
    {
        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;

        foreach (IrFillPathOp op in paths)
        {
            IrRect box = Bounds(op.Path);
            left = Math.Min(left, box.X);
            top = Math.Min(top, box.Y);
            right = Math.Max(right, box.X + box.W);
            bottom = Math.Max(bottom, box.Y + box.H);
        }

        if (double.IsInfinity(left))
        {
            throw new InvalidOperationException("A cell with no path has no bounds.");
        }

        return new IrRect(left, top, right - left, bottom - top);
    }
}
