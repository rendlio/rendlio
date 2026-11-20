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
}
