using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The half of FS-07 §3 a one-page fixture cannot state: <b>every</b> page content stream begins
/// with the flip, and the <c>H</c> in it is <b>that page's</b> height.
/// </summary>
/// <remarks>
/// <para>
/// <c>PDF/clip-nesting</c> has one page, and <c>PdfContentWriterTests</c> pins
/// <see cref="PdfContentWriter.FlipPrefix"/> as a function of a height handed to it. Between the two
/// sits a claim neither makes: that the height each page's stream is opened with is the one
/// <see cref="IPdfEmitter.BeginPage"/> was called with <em>for that page</em>. An emitter that
/// captured the first page's height, or reused one writer across pages, satisfies every other
/// assertion in this assembly and renders a mixed-size document — a landscape sheet after a portrait
/// one, which is a workbook away rather than a corner case — upside down from page two on.
/// </para>
/// <para>
/// Driven through <see cref="IrPlayback"/> rather than by calling the writer once per page, because
/// the per-page call order <em>is</em> the thing under test: FS-07 §1's <c>BeginPage</c> · ops ·
/// <c>EndPage</c>, for each page in <c>pages[]</c> order.
/// </para>
/// <para>
/// Synthetic documents rather than a fixture: a multi-page <c>spec/fixtures/PDF/*</c> directory
/// would be a second occurrence of <c>F-PDF-17</c> for a property that needs no golden to state, and
/// every row of FS-07's fixture table belongs to a child that emits something new.
/// </para>
/// </remarks>
public sealed class Fs07PageFlipTests
{
    private const uint OpaqueWhite = 0xFFFFFFFFu;

    private const uint OpaqueBlack = 0x000000FFu;

    /// <summary>
    /// Metadata for the plays below — every field a constant, because nothing here asserts about
    /// FS-07 §8 or §9 and a clock-derived value would make the test non-deterministic for no gain.
    /// Same shape as <c>IrPlaybackTests</c>' and <c>IrPlaybackResourceOrderTests</c>'.
    /// </summary>
    private static readonly PdfDocMeta Meta = new(
        Title: null,
        Producer: "Rendlio Sheets 0.0.0",
        Creator: "Rendlio Sheets",
        CreationDate: DateTimeOffset.UnixEpoch,
        ModDate: DateTimeOffset.UnixEpoch,
        DocumentId: new byte[PdfDocMeta.DocumentIdLength]);

    [Fact]
    public void Every_page_opens_with_the_flip_for_its_own_height()
    {
        // Three different heights, none of them equal to its own page's width either, so a stream
        // that took the wrong page's height — or its own width — reads differently from all three.
        // The fractional row is there because an emitter that rounded a height to an integer would
        // otherwise agree with every value here.
        IReadOnlyList<string> pages = Play(
            Page(216.0, 144.0),
            Page(144.0, 288.5),
            Page(595.276, 841.89));

        Assert.Equal(
            ["1 0 0 -1 0 144 cm", "1 0 0 -1 0 288.5 cm", "1 0 0 -1 0 841.89 cm"],
            pages.Select(FirstLine));
    }

    [Fact]
    public void The_prefix_of_every_page_is_the_one_flip_helper()
    {
        // The same statement as the row above, made against FlipPrefix rather than against literals:
        // "the flip lives in exactly one place" is a claim about the whole document, and a second
        // spelling introduced for — say — the first page only would still pass a test that read one
        // page. 14400 is FS-08 §7's largest legal page side, so the widest operand a real document
        // can carry is in the sample.
        double[] heights = [72.0, 1000.5, 14400.0];

        IReadOnlyList<string> pages = Play([.. heights.Select(height => Page(200.0, height))]);

        Assert.Equal(heights.Select(PdfContentWriter.FlipPrefix), pages.Select(FirstLine));
    }

    [Fact]
    public void A_pages_stream_carries_that_pages_ops_and_no_others()
    {
        // The other half of "per page". A writer reused across pages would give page 2 page 1's
        // fill as well as its own; the prefix assertions above would catch the prefix half of that
        // and not the body half, so this asserts each page's whole text. Distinct colours and
        // distinct heights make a bleed legible in the failure message rather than merely red.
        IReadOnlyList<string> pages = Play(
            Page(216.0, 144.0, new IrFillRectOp(new IrRect(0.0, 0.0, 216.0, 144.0), OpaqueWhite)),
            Page(216.0, 288.0, new IrFillRectOp(new IrRect(0.0, 0.0, 216.0, 288.0), OpaqueBlack)));

        Assert.Equal(
            ["1 0 0 -1 0 144 cm\n1.0000 1.0000 1.0000 rg\n0 0 216 144 re f\n",
             "1 0 0 -1 0 288 cm\n0.0000 0.0000 0.0000 rg\n0 0 216 288 re f\n"],
            pages);
    }

    [Fact]
    public void A_pages_save_depth_does_not_carry_into_the_next_page()
    {
        // FS-08 §7 balances save and restore *within* a page, so the graphics-state stack starts
        // empty on every page. A writer shared across pages would instead let page 2's `Q` balance
        // page 1's `q`: a document that is arithmetically balanced and wrong about which page's
        // state it restores. Here page 1 is balanced and page 2 opens with a bare restore, so the
        // shared-writer emitter accepts what a per-page one refuses.
        DocumentIr document = Document(
            Page(100.0, 100.0, new IrSaveOp(), new IrRestoreOp()),
            Page(100.0, 200.0, new IrRestoreOp()));

        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => IrPlayback.Play(
                document,
                emitter,
                Meta,
                PdfProfile.Pdf17,
                new Dictionary<int, PdfFontPayload>()));

        Assert.Contains("save depth 0", error.Message, StringComparison.Ordinal);
        Assert.Equal("1 0 0 -1 0 100 cm\nq\nQ\n", Assert.Single(emitter.Pages));
    }

    /// <summary>The first operator sequence of a page's stream.</summary>
    /// <param name="page">The page's content-stream text.</param>
    /// <returns>Its first line.</returns>
    private static string FirstLine(string page) => page.Split('\n')[0];

    /// <summary>One page of the given size, carrying the given ops.</summary>
    /// <param name="widthPt">The page width in points.</param>
    /// <param name="heightPt">The page height in points.</param>
    /// <param name="ops">The page's display list.</param>
    /// <returns>The page.</returns>
    private static IrPage Page(double widthPt, double heightPt, params IrOp[] ops) =>
        new(widthPt, heightPt, ops);

    /// <summary>A synthetic document of the given pages, with no fonts and no images.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>The document.</returns>
    private static DocumentIr Document(params IrPage[] pages) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
        [],
        [],
        pages);

    /// <summary>Plays a synthetic document of the given pages into a content-stream emitter.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>Each page's content-stream text, in page order.</returns>
    private static IReadOnlyList<string> Play(params IrPage[] pages)
    {
        DocumentIr document = Document(pages);

        // Collect, then play: FS-07 §5's two passes, in the order PdfExtGStateTable's remarks argue
        // for. These pages are opaque, so the table comes back empty — which is the claim, not a
        // shortcut around it.
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));

        IrPlayback.Play(
            document,
            emitter,
            Meta,
            PdfProfile.Pdf17,
            new Dictionary<int, PdfFontPayload>());

        return [.. emitter.Pages];
    }
}
