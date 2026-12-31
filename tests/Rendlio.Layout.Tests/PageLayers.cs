using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Reads one FS-03 §12 page by the boundary the section itself draws — the body clip — rather than
/// by an offset into the op list.
/// </summary>
/// <remarks>
/// <para>
/// §12 puts the page's header straight on the white background, wraps "the body layers 2–7" in
/// <c>save</c>/<c>clipRect(printable body rect)</c>/…/<c>restore</c> and lets the footer follow. So the header is
/// <em>everything between the background and the <c>save</c> that opens the frame</em>, and the footer
/// <em>everything after the <c>restore</c> that closes it</em>, however many body layers there are.
/// </para>
/// <para>
/// The walk counts nesting, because the first <c>restore</c> is not the frame's: §8.10 wraps a cell whose
/// content does not provably fit in a <c>save</c>/<c>clipRect</c>/<c>restore</c> of its own. The frame's is the
/// one that returns the nesting to zero.
/// </para>
/// </remarks>
internal static class PageLayers
{
    /// <summary>The header's ops, which §12 emits under the body: after the background, before the frame.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The ops, in paint order; empty when the page has no header.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The page carries no balanced body clip.</exception>
    internal static IReadOnlyList<IrOp> UnderTheBody(this IrPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return [.. page.Ops.Take(Frame(page).Save).Skip(1)];
    }

    /// <summary>The footer's ops, which §12 emits over the body — layer 8.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The ops after the <c>restore</c> that closes the body clip; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The page carries no balanced body clip.</exception>
    internal static IReadOnlyList<IrOp> OverTheBody(this IrPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return [.. page.Ops.Skip(Frame(page).Restore + 1)];
    }

    /// <summary>The header's ops and then the footer's: what §12 emits outside the body clip.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The ops, in paint order; empty when the page has neither.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The page carries no balanced body clip.</exception>
    internal static IReadOnlyList<IrOp> OutsideTheBodyClip(this IrPage page) => [.. UnderTheBody(page), .. OverTheBody(page)];

    /// <summary>The ops §12 emits inside the body clip — layers 2 to 7, without the frame itself.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The ops between the <c>clipRect</c> and the <c>restore</c> that closes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The page carries no balanced body clip.</exception>
    internal static IReadOnlyList<IrOp> InsideTheBodyClip(this IrPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        (int save, int restore) = Frame(page);

        // The frame opens with two ops, the save and its clipRect.
        return [.. page.Ops.Take(restore).Skip(save + 2)];
    }

    /// <summary>Where the frame's <c>save</c> and its <c>restore</c> stand.</summary>
    private static (int Save, int Restore) Frame(IrPage page)
    {
        int depth = 0;
        int save = -1;
        for (int index = 0; index < page.Ops.Count; index++)
        {
            if (page.Ops[index] is IrSaveOp)
            {
                save = depth++ == 0 ? index : save;
            }
            else if (page.Ops[index] is IrRestoreOp && --depth == 0)
            {
                return (save, index);
            }
        }

        throw new InvalidOperationException(
            "FS-03 §12 wraps the body layers in save/clipRect/…/restore, and this page has no balanced "
            + "frame — so it has no outside-the-clip band to read.");
    }
}
