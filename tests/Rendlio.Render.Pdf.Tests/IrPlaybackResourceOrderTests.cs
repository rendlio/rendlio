using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Where FS-07 §1's resource order comes from, and what survives an emission that cannot finish.
/// </summary>
/// <remarks>
/// <para>
/// §1 says <c>EmbedFont</c> once per <c>fonts[]</c> entry and <c>RegisterImage</c> once per
/// <c>images[]</c> entry, both <em>in array order</em>. The array is the document's; the payload
/// lookup is the caller's, and the two are different objects that can disagree. Every test in
/// <c>IrPlaybackTests</c> builds the lookup from the document it plays, so the two agree there by
/// construction and a driver reading its order out of the lookup would pass all of them — these
/// make the lookup disagree on purpose.
/// </para>
/// <para>
/// The image half has the same hole for a different reason: <c>IR/zorder-standard</c> carries
/// exactly one image, so "in array order" is unfalsifiable over it. The order tests below use a
/// synthetic document with three.
/// </para>
/// </remarks>
public class IrPlaybackResourceOrderTests
{
    private static readonly PdfDocMeta Meta = new(
        Title: "Resource order",
        Producer: "Rendlio Sheets 0.0.0",
        Creator: "Rendlio Sheets",
        CreationDate: DateTimeOffset.UnixEpoch,
        ModDate: DateTimeOffset.UnixEpoch,
        DocumentId: new byte[PdfDocMeta.DocumentIdLength]);

    [Fact]
    public void Play_takes_the_font_order_from_the_document_not_from_the_payload_lookup()
    {
        // The lookup enumerates 1 then 0 — a SortedDictionary with a descending comparer, so the
        // order is the comparer's and not an implementation detail of hashing. zorder-standard
        // declares fonts 0 then 1, and FS-07 §1's "in array order" is about that array.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        SortedDictionary<int, PdfFontPayload> descending = new(Comparer<int>.Create(
            static (left, right) => right.CompareTo(left)));
        foreach (IrFont font in document.Fonts)
        {
            descending[font.Id] = SpecFixtures.PayloadFor(font.Id);
        }

        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, descending);

        // Stated, so a day when the lookup happens to agree with the document is a red test rather
        // than a silently inert one.
        Assert.Equal<int>([1, 0], descending.Keys);
        Assert.Equal<int>([0, 1], document.Fonts.Select(static font => font.Id));

        Assert.Equal<int>([0, 1], recorder.Fonts.Select(static font => font.FontId));
        Assert.Equal<string>(["SUBSEA", "SUBSEB"], recorder.Fonts.Select(static font => font.SubsetTag));
    }

    [Fact]
    public void Play_embeds_no_font_the_document_does_not_declare()
    {
        // The other half of "once per fonts[] entry". A driver walking the lookup would embed a
        // seventh font that no text op can reference, and — in PDF/A-2b, where FS-07 §7 row 4 makes
        // every font's embedding mandatory — write a font object nothing points at.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        Dictionary<int, PdfFontPayload> extra = new();
        foreach (IrFont font in document.Fonts)
        {
            extra[font.Id] = SpecFixtures.PayloadFor(font.Id);
        }

        extra[7] = SpecFixtures.PayloadFor(7);
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, extra);

        Assert.Equal(3, extra.Count);
        Assert.Equal<int>([0, 1], recorder.Fonts.Select(static font => font.FontId));
    }

    [Fact]
    public void Play_registers_every_image_in_the_documents_array_order()
    {
        // zorder-standard has one image, so the fixture tests cannot tell array order from any
        // other order. Three can, and identity is asserted rather than equality so a driver that
        // rebuilt an IrImage on the way would be visible too.
        IrImage first = Image(0);
        IrImage second = Image(1);
        IrImage third = Image(2);
        DocumentIr document = Document([], [first, second, third], []);
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, NoFonts());

        Assert.Equal(3, recorder.Images.Count);
        Assert.Same(first, recorder.Images[0]);
        Assert.Same(second, recorder.Images[1]);
        Assert.Same(third, recorder.Images[2]);
    }

    [Fact]
    public void Play_finishes_every_font_and_image_before_it_opens_the_first_page()
    {
        // §1's three-stage order over a document that has more than one of everything: all the
        // fonts, then all the images, then the pages. zorder-standard's 2/1/1 cannot separate
        // "images after fonts" from "images interleaved with them" once there is only one image.
        DocumentIr document = Document(
            [Font(0), Font(1)],
            [Image(0), Image(1), Image(2)],
            [new IrPage(100.0, 50.0, [new IrSaveOp()]), new IrPage(72.0, 72.0, [])]);
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, Payloads(document));

        Assert.Equal<string>(
            [
                nameof(IPdfEmitter.BeginDoc),
                nameof(IPdfEmitter.EmbedFont),
                nameof(IPdfEmitter.EmbedFont),
                nameof(IPdfEmitter.RegisterImage),
                nameof(IPdfEmitter.RegisterImage),
                nameof(IPdfEmitter.RegisterImage),
                nameof(IPdfEmitter.BeginPage),
                nameof(IPdfEmitter.Save),
                nameof(IPdfEmitter.EndPage),
                nameof(IPdfEmitter.BeginPage),
                nameof(IPdfEmitter.EndPage),
                nameof(IPdfEmitter.EndDoc),
            ],
            recorder.Calls);
    }

    [Fact]
    public void Play_produces_the_same_call_sequence_every_time_it_is_run()
    {
        // FS-00 §3 R4 makes determinism a product feature, and the driver is the one place between
        // a frozen display list and a PDF where a cache or a memo could make the second emission
        // differ from the first. Two plays of one document, two emitters, one sequence.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter first = new();
        using RecordingEmitter second = new();

        IrPlayback.Play(document, first, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));
        IrPlayback.Play(document, second, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        // Two empty recordings are also equal, so the sequence is stated to have happened at all.
        Assert.Equal(16, first.Ops.Count);

        Assert.Equal(first.Calls, second.Calls);
        Assert.Equal(first.Ops, second.Ops);
        Assert.Equal(
            first.Fonts.Select(static font => font.SubsetTag),
            second.Fonts.Select(static font => font.SubsetTag));
    }

    [Fact]
    public void Play_does_not_close_a_document_it_could_not_finish()
    {
        // The refusal path, from the emitter's side. EndDoc returns the bytes, so an emitter that
        // saw one would have handed a caller a PDF whose second font was never embedded; and the
        // emitter is the caller's to dispose on every path, not just the one that returns.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();
        Dictionary<int, PdfFontPayload> incomplete = new() { [0] = SpecFixtures.PayloadFor(0) };

        Assert.Throws<InvalidOperationException>(
            () => IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, incomplete));

        Assert.Equal<string>(
            [nameof(IPdfEmitter.BeginDoc), nameof(IPdfEmitter.EmbedFont)],
            recorder.Calls);
        Assert.Equal(0, recorder.DisposeCount);
    }

    /// <summary>A document with no fonts and no images, so no payload can be missing.</summary>
    /// <returns>The empty lookup.</returns>
    private static Dictionary<int, PdfFontPayload> NoFonts() => [];

    /// <summary>One payload per font the document declares, in the document's own order.</summary>
    /// <param name="document">The document whose fonts need payloads.</param>
    /// <returns>The lookup.</returns>
    private static Dictionary<int, PdfFontPayload> Payloads(DocumentIr document)
    {
        Dictionary<int, PdfFontPayload> payloads = [];
        foreach (IrFont font in document.Fonts)
        {
            payloads[font.Id] = SpecFixtures.PayloadFor(font.Id);
        }

        return payloads;
    }

    /// <summary>A font declaration whose every member spells its id.</summary>
    /// <param name="id">The <c>IrFont.Id</c>.</param>
    /// <returns>The font.</returns>
    private static IrFont Font(int id) => new(id, "Carlito", 400, Italic: false, new string((char)('0' + id), 64));

    /// <summary>An image declaration whose bytes spell its id, so identity and order are visible.</summary>
    /// <param name="id">The <c>IrImage.Id</c>.</param>
    /// <returns>The image.</returns>
    private static IrImage Image(int id) => new(id, "png", new string((char)('a' + id), 64), [(byte)id]);

    /// <summary>A document assembled from parts, with the meta the IR always carries.</summary>
    /// <param name="fonts">The font declarations.</param>
    /// <param name="images">The image declarations.</param>
    /// <param name="pages">The pages.</param>
    /// <returns>The document.</returns>
    private static DocumentIr Document(
        IReadOnlyList<IrFont> fonts,
        IReadOnlyList<IrImage> images,
        IReadOnlyList<IrPage> pages) => new(
        IrJson.IrVersion,
        new IrMeta(
            "0.0.0",
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            Deterministic: true,
            Title: null),
        fonts,
        images,
        pages);
}
