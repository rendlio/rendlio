using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Reads one FS-03 §12 page by the boundary the section itself draws — the body clip — rather than
/// by an offset into the op list.
/// </summary>
/// <remarks>
/// <para>
/// §12 wraps "the body layers 2–7" in <c>save</c>/<c>clipRect(printable body rect)</c>/…/<c>restore</c>
/// and emits "Layers 8–9 … outside that clip". So §11's header and footer band is not a position in
/// the op list, it is <em>everything after the <c>restore</c> that closes the frame</em> — and a test
/// that says so keeps meaning what it meant however many body layers land later.
/// </para>
/// <para>
/// <b>Why not <c>Skip(PageAssembly.FrameOpCount)</c>, which is what these reads used to be.</b> That
/// constant counts the frame alone, so it is layer 8's start index only while every body layer is
/// empty. §11's suites could rely on that while §12 had layers 2, 5 and 6 unimplemented. RE-622's
/// cell content ended it: the `hf-*` workbooks put descriptive labels in their cells, so their pages
/// now carry a layer 6, and fifteen §11 rows were reading body ops as header ops — a green suite
/// asserting the wrong band. Nothing here has that premise.
/// </para>
/// <para>
/// The walk counts nesting, and both simpler readings are wrong. <b>The first <c>restore</c></b> is
/// not the frame's: §8.10 wraps a cell whose content does not provably fit in a
/// <c>save</c>/<c>clipRect</c>/<c>restore</c> of its own, so a page with content carries several
/// inside the frame's — measured at nesting depth 2 on all three <c>hf-*</c> goldens, so this is the
/// live case and not a defensive one. <b>The last <c>restore</c></b> happens to be the frame's today
/// only because nothing after it emits one; §12's layer 9 watermark is still to come. The frame's is
/// the <c>restore</c> that returns the nesting to zero, which is true either way.
/// </para>
/// </remarks>
internal static class PageLayers
{
    /// <summary>The ops §12 emits outside the body clip — layer 8 onward, in paint order.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The ops after the <c>restore</c> that closes the body clip; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The page carries no balanced body clip.</exception>
    internal static IReadOnlyList<IrOp> OutsideTheBodyClip(this IrPage page)
    {
        ArgumentNullException.ThrowIfNull(page);

        int depth = 0;
        for (int index = 0; index < page.Ops.Count; index++)
        {
            if (page.Ops[index] is IrSaveOp)
            {
                depth++;
            }
            else if (page.Ops[index] is IrRestoreOp && --depth == 0)
            {
                return [.. page.Ops.Skip(index + 1)];
            }
        }

        throw new InvalidOperationException(
            "FS-03 §12 wraps the body layers in save/clipRect/…/restore, and this page has no balanced "
            + "frame — so it has no outside-the-clip band to read.");
    }

    /// <summary>The ops §12 emits inside the body clip — layers 2 to 7, without the frame itself.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The ops between the <c>clipRect</c> and the <c>restore</c> that closes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The page carries no balanced body clip.</exception>
    internal static IReadOnlyList<IrOp> InsideTheBodyClip(this IrPage page)
    {
        ArgumentNullException.ThrowIfNull(page);

        int outside = OutsideTheBodyClip(page).Count;

        // The frame is fillRect, save, clipRect … restore: the body is what sits between the clipRect
        // and that restore, which is everything but the four frame ops and the band after them.
        return [.. page.Ops.Skip(PageAssembly.FrameOpCount - 1).Take(page.Ops.Count - PageAssembly.FrameOpCount - outside)];
    }
}
