namespace Rendlio.Ir;

/// <summary>
/// An area of a page that can be clicked (FS-08 §3.3). It paints nothing, so it is no op and has no
/// place in the paint order: the PDF back-end writes it, the PNG back-end has nothing to do with it.
/// </summary>
/// <remarks>
/// Exactly one of <paramref name="Uri"/> and <paramref name="Target"/> is there. Where two areas of
/// one page overlap, the later one is on top.
/// </remarks>
/// <param name="Rect">The area, pt.</param>
/// <param name="Uri">A web or mail address, in the spelling <see cref="IrLinkUri.IsValid"/> accepts.</param>
/// <param name="Target">A place in this document.</param>
public sealed record IrLink(IrRect Rect, string? Uri = null, IrDestination? Target = null);

/// <summary>A place in the document that a jump leads to.</summary>
/// <param name="Page">0-based index into <see cref="DocumentIr.Pages"/>.</param>
/// <param name="XPt">Where on that page, pt from its left edge.</param>
/// <param name="YPt">Where on that page, pt from its top edge.</param>
public sealed record IrDestination(int Page, double XPt, double YPt);

/// <summary>
/// Which addresses a document may carry: FS-12 T16's list of schemes and ISO 32000-1's spelling. The one
/// place that says so. The layout asks it before it makes a link, the validator checks it, and the PDF
/// back-end refuses whatever does not pass.
/// </summary>
public static class IrLinkUri
{
    /// <summary>The longest string ISO 19005-2 §6.1.13 allows in a PDF/A file, in bytes.</summary>
    public const int MaxLength = 32_767;

    private static readonly string[] Schemes = ["http:", "https:", "mailto:"];

    /// <summary>The scheme of an address with its colon, if it is <c>http</c>, <c>https</c> or <c>mailto</c>.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The scheme in lower case, or <see langword="null"/> for every other address.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is <see langword="null"/>.</exception>
    public static string? SchemeOf(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return Array.Find(Schemes, scheme => address.StartsWith(scheme, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether an address may stand in a document as it is.</summary>
    /// <param name="uri">The address.</param>
    /// <returns>
    /// True for an address with one of the three schemes that is written in visible ASCII characters
    /// (ISO 32000-1 §12.6.4.7) and is no longer than <see cref="MaxLength"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
    public static bool IsValid(string uri) =>
        SchemeOf(uri) is not null
        && uri.Length <= MaxLength
        && !uri.AsSpan().ContainsAnyExceptInRange('!', '~');
}

/// <summary>What a document's links make of the document: its version, and what becomes of a part of it.</summary>
public static class IrLinks
{
    /// <summary>
    /// The version a document with these pages states (FS-08 §2 rule 4): <see cref="IrJson.IrVersionWithLinks"/>
    /// if a page carries a link, else <see cref="IrJson.IrVersion"/>.
    /// </summary>
    /// <param name="pages">The document's pages.</param>
    /// <returns>The version.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is <see langword="null"/>.</exception>
    public static string VersionOf(IReadOnlyList<IrPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        return pages.Any(static page => page.Links is { Count: > 0 }) ? IrJson.IrVersionWithLinks : IrJson.IrVersion;
    }

    /// <summary>
    /// A document with some of the pages of another. A jump leads to the same page as before, under its new
    /// number; one whose page is left out is taken away, because it would lead nowhere.
    /// </summary>
    /// <param name="document">The whole document.</param>
    /// <param name="pages">The pages to keep, as 0-based indexes, in their new order.</param>
    /// <param name="lost">For every jump that was taken away, the 0-based index its page had in <paramref name="document"/>.</param>
    /// <returns>The document of those pages; everything but the pages and the version is <paramref name="document"/>'s.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An index names no page of <paramref name="document"/>.</exception>
    public static DocumentIr WithPages(DocumentIr document, IReadOnlyList<int> pages, out IReadOnlyList<int> lost)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(pages);

        Dictionary<int, int> renumbered = [];
        for (int at = 0; at < pages.Count; at++)
        {
            renumbered.TryAdd(pages[at], at);
        }

        List<IrPage> kept = new(pages.Count);
        List<int> taken = [];
        foreach (int index in pages)
        {
            IrPage page = document.Pages[index];
            if (page.Links is not { Count: > 0 } links)
            {
                kept.Add(page);
                continue;
            }

            List<IrLink> still = new(links.Count);
            foreach (IrLink link in links)
            {
                if (link.Target is not { } target)
                {
                    still.Add(link);
                }
                else if (renumbered.TryGetValue(target.Page, out int now))
                {
                    still.Add(link with { Target = target with { Page = now } });
                }
                else
                {
                    taken.Add(index);
                }
            }

            kept.Add(page with { Links = still.Count > 0 ? still : null });
        }

        lost = taken;
        return document with { IrVersion = VersionOf(kept), Pages = kept };
    }
}
