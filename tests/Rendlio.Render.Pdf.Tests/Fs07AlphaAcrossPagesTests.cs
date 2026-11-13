using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The half of FS-07 §5 a one-page fixture cannot state: the <c>gs</c> operand a page writes is
/// decided by the alphas of <b>every</b> page, and each page's content stream nevertheless opens at
/// full opacity.
/// </summary>
/// <remarks>
/// <para>
/// <c>PDF/alpha-extgstate</c> has one page, so every name in its golden could equally have come from
/// a table collected for that page alone. <see cref="PdfExtGStateTableTests"/> makes the document-wide
/// claim about <see cref="PdfExtGStateTable.Collect"/> — but that is a claim about the collector, and
/// the property §5 actually states is about the bytes: a table collected per page, or collected
/// correctly and then re-collected inside <see cref="IPdfEmitter.BeginPage"/>, satisfies every other
/// assertion in this assembly and renders a two-page document with two different meanings for
/// <c>/GS1</c>. Only a play over more than one page can see it.
/// </para>
/// <para>
/// The second claim is the one that runs the other way. <see cref="PdfContentWriter"/> refuses an
/// opaque paint op under an established translucent alpha (FS-07 OPEN-12), and that guard has to be
/// per <em>page</em>: ISO 32000-1 Table 58 gives <c>ca</c> and <c>CA</c> an initial value of 1.0 in
/// every content stream, so page two starts opaque however page one ended. A guard hoisted to the
/// emitter or the document — the obvious place to put it if the page writer's per-instance state
/// looked like an accident — would refuse a document that is perfectly well formed.
/// </para>
/// <para>
/// Synthetic documents rather than a second fixture, for <see cref="Fs07PageFlipTests"/>'s reason:
/// every row of FS-07's fixture table belongs to a child that emits something new, and a multi-page
/// directory would be a second occurrence of <c>F-PDF-alpha</c> for a property that needs no golden.
/// </para>
/// </remarks>
public sealed class Fs07AlphaAcrossPagesTests
{
    private const uint OpaqueWhite = 0xFFFFFFFFu;

    /// <summary>Metadata for the plays below — every field a constant, as in the sibling suites.</summary>
    private static readonly PdfDocMeta Meta = new(
        Title: null,
        Producer: "Rendlio Sheets 0.0.0",
        Creator: "Rendlio Sheets",
        CreationDate: DateTimeOffset.UnixEpoch,
        ModDate: DateTimeOffset.UnixEpoch,
        DocumentId: new byte[PdfDocMeta.DocumentIdLength]);

    private static readonly IrRect Unit = new(1.0, 2.0, 3.0, 4.0);

    [Fact]
    public void The_operand_a_page_writes_is_decided_by_the_alphas_of_the_other_pages()
    {
        // FS-07 §5 names the states in ascending alpha order across the DOCUMENT, so page one's
        // operand depends on an alpha only page two paints — and page one's content stream is
        // finished before page two is ever seen. Three pages, because two would not separate the
        // failure from its cure: 0x80 · 0x20 · 0x80 gives the outer pages /GS2 and the middle one
        // /GS1, whereas a per-page table would name every page's own only alpha /GS1 and produce
        // three streams that are each internally consistent and collectively wrong.
        DocumentIr document = Document(
            Page(Fill(0x80)),
            Page(Fill(0x20)),
            Page(Fill(0x80)));

        IReadOnlyList<string> pages = Play(document);

        Assert.Equal(3, pages.Count);
        Assert.Equal(["/GS2 gs"], GsLines(pages[0]));
        Assert.Equal(["/GS1 gs"], GsLines(pages[1]));
        Assert.Equal(["/GS2 gs"], GsLines(pages[2]));

        // And the two outer pages share one object rather than each getting their own: "one shared
        // ExtGState" per distinct alpha is a statement about the document, so three pages painting
        // two alphas own two states between them.
        Assert.Equal<byte>(
            [0x20, 0x80],
            [.. PdfExtGStateTable.Collect(document).States.Select(state => state.Alpha)]);
    }

    [Fact]
    public void Every_page_opens_at_full_opacity_so_an_opaque_fill_on_the_next_page_is_not_refused()
    {
        // The complement, and the reason OPEN-12's guard is per page. Page one ends translucent;
        // page two opens with an opaque fill, which ISO 32000-1 Table 58 makes correct — a new
        // content stream starts at ca/CA = 1.0 and the §3 flip prefix does not touch them. A guard
        // that remembered "this document painted something translucent" would throw here, and the
        // throw would be the emitter refusing a document nothing is wrong with.
        IReadOnlyList<string> pages = Play(Document(
            Page(Fill(0x80)),
            Page(new IrFillRectOp(Unit, OpaqueWhite), Fill(0x20))));

        Assert.Equal(
            ["1 0 0 -1 0 10 cm", "/GS2 gs", "0.0000 0.0000 0.5020 rg", "1 2 3 4 re f"],
            Lines(pages[0]));

        // Page two's opaque fill carries no `gs` at all — §4's bracket — and the translucent fill
        // after it carries the document-wide name for 0x20 rather than the page's own first name.
        Assert.Equal(
            [
                "1 0 0 -1 0 10 cm",
                "1.0000 1.0000 1.0000 rg",
                "1 2 3 4 re f",
                "/GS1 gs",
                "0.0000 0.0000 0.1255 rg",
                "1 2 3 4 re f",
            ],
            Lines(pages[1]));
    }

    /// <summary>A blue <c>fillRect</c> carrying one alpha, so a stream names the alpha twice.</summary>
    /// <remarks>
    /// The blue channel is the alpha, so each fill's <c>rg</c> operand reads as the same number as
    /// its <c>ca</c> would — which is what makes a swapped operand visible in the expected lines
    /// above rather than only in a count.
    /// </remarks>
    /// <param name="alpha">The alpha channel, below 255.</param>
    /// <returns>The op.</returns>
    private static IrFillRectOp Fill(byte alpha) => new(Unit, ((uint)alpha << 8) | alpha);

    /// <summary>One 10 × 10 pt page carrying the given ops.</summary>
    /// <param name="ops">The display list.</param>
    /// <returns>The page.</returns>
    private static IrPage Page(params IrOp[] ops) => new(10.0, 10.0, ops);

    /// <summary>A synthetic document of the given pages, with no fonts and no images.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>The document.</returns>
    private static DocumentIr Document(params IrPage[] pages) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
        [],
        [],
        pages);

    /// <summary>
    /// Collects the document's table and plays it, in FS-07 §5's two passes — one table, handed to
    /// every page, which is the shape under test.
    /// </summary>
    /// <param name="document">The document to play.</param>
    /// <returns>Each page's content-stream text, in page order.</returns>
    private static IReadOnlyList<string> Play(DocumentIr document)
    {
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));

        IrPlayback.Play(
            document,
            emitter,
            Meta,
            PdfProfile.Pdf17,
            new Dictionary<int, PdfFontPayload>());

        return [.. emitter.Pages];
    }

    /// <summary>One page's lines, without the trailing empty one the final LF produces.</summary>
    /// <param name="page">The page's content-stream text.</param>
    /// <returns>One entry per operator sequence.</returns>
    private static string[] Lines(string page) => page.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The <c>gs</c> lines of one page's stream, in order.</summary>
    /// <param name="page">The page's content-stream text.</param>
    /// <returns>The lines.</returns>
    private static string[] GsLines(string page) =>
        [.. Lines(page).Where(line => line.EndsWith(" gs", StringComparison.Ordinal))];
}
