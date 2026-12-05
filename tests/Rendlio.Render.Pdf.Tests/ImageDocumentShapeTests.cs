using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// What FS-07 §6's table makes of a <em>document</em> rather than of a payload: how many objects one
/// <c>images[]</c> entry becomes however many pages draw it, where those objects sit in §8.3's
/// traversal, what an entry no page draws leaves behind, what a destination rectangle with a zero
/// side draws, and what the row does beside the other thing §7 row 9 admits — §5's shared
/// <c>ExtGState</c>, on both sides of FS-07 OPEN-13's guard.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these are not in <c>ImageFixtureTests</c>.</b> The two committed fixtures are one page
/// each, which is the right shape for the rows §6 states — a person can look at the page and see
/// them. The claims below are about shapes a fixture would have to grow a second page or a unused
/// payload to carry, and each of those would make the fixture's own subject harder to read. They are
/// hand-built documents for that reason, the way <c>Fs07AlphaAcrossPagesTests</c> builds one for the
/// same clause one table over.
/// </para>
/// <para>
/// <b>Every one of them is an edge FS-07 §6 leaves to the emitter and this front answers.</b> The
/// answers are read out of the produced file, so what is asserted is what a viewer will find rather
/// than what the emitter believes it wrote.
/// </para>
/// </remarks>
public class ImageDocumentShapeTests
{
    /// <summary>A 2 × 2 RGBA PNG — §6 row 4's shape, so the pair of objects is the interesting one.</summary>
    private static byte[] Rgba => SyntheticImages.Png(
        2,
        2,
        8,
        6,
        [0xFF, 0x00, 0x00, 0xFF, 0x00, 0xFF, 0x00, 0x80, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00]);

    /// <summary>A 2 × 2 truecolour PNG with no alpha — §6 row 3's shape, one object.</summary>
    private static byte[] Opaque => SyntheticImages.Png(2, 2, 8, 2, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);

    [Fact]
    public void The_same_image_drawn_on_two_pages_is_one_XObject_that_both_pages_name()
    {
        // FS-07 §6 decides once per images[] entry and §8.3 puts the objects before any page, so a
        // picture placed on four pages is one XObject and four `Do`s. The failure this catches is an
        // emitter that built the XObject inside `Image` instead: it would still draw correctly, and
        // a workbook with a logo on forty sheets would carry forty copies of the logo.
        //
        // The resource NAME is the other half. FS-07 §4's /Im<id> is keyed on the IR id, so the same
        // image is /Im0 on every page that draws it; a per-page counter would make a page's bytes
        // depend on which images the pages before it happened to use, which is what §8's determinism
        // rule is about.
        var file = new PdfFile(PdfEmission.Emit(Document(
            [Rgba],
            [new IrImageOp(0, new IrRect(0, 0, 10, 10))],
            [new IrImageOp(0, new IrRect(5, 5, 20, 20))])));

        PdfObject image = Assert.Single(ImageXObjects(file), candidate => Masks(file, candidate) is not null);
        IReadOnlyList<PdfObject> pages = Kind(file, "Page");

        Assert.Equal(2, pages.Count);
        Assert.All(pages, page => Assert.Equal(image.Number, Reference(page, "/Im0")));

        // And the mask is shared too: one decode, one pair of objects, two pages.
        Assert.Equal(2, ImageXObjects(file).Count);
    }

    [Fact]
    public void An_images_entry_no_page_draws_reaches_no_object_and_is_still_decided_and_counted()
    {
        // FS-08 §3 assigns image ids "in order of first use", so an entry nothing draws is a
        // document whose producer contradicts that clause — but `IrValidator` does not refuse one
        // (its image rules are the digest, the codec token and `UnknownImageId` in the other
        // direction), so an emitter meets it and has to do something.
        //
        // WHAT IT DOES, pinned as observed rather than as assumed: `RegisterImage` decides §6's
        // table for the entry and records the outcome — so the report's count stays the number of
        // images the document DECLARED — and the XObject it builds, referenced by no page, is
        // dropped by the save. The file therefore carries objects for the drawn entries alone, in
        // images[] order, which is what §8.3 constrains; nothing is left over and nothing shifts.
        //
        // This is a change-detector on a corner the FS does not spell: if FS-07 §6 is later read as
        // requiring the unused entry's object to survive, this assertion is the one that has to move
        // with it, deliberately.
        DocumentIr document = Document(
            [Rgba, Opaque],
            [new IrImageOp(0, new IrRect(0, 0, 10, 10))]);

        Assert.Empty(IrValidator.Validate(document).Errors);

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(
            document,
            PdfEmission.DeterministicMeta(document),
            deterministic: true,
            emitter,
            SpecFixtures.PayloadsFor(document));

        // Both entries were decided, both were drawable, and the tally is the document's and not
        // the pages' — FS-07 §6's "the count is truthful" turns on exactly this.
        Assert.Equal(
            [PdfImageFallback.None, PdfImageFallback.None],
            emitter.ImageOutcomes.Select(static outcome => outcome.Fallback));

        var file = new PdfFile(pdf);

        // images[0] and its mask; images[1] is in no object, because no page names it.
        Assert.Equal(2, ImageXObjects(file).Count);
        Assert.All(Kind(file, "Page"), page => Assert.DoesNotContain("/Im1", page.Body, StringComparison.Ordinal));

        // Deterministic either way, which is the property FS-07 §8 actually owes here: the same
        // document twice is the same bytes, undrawn entry and all.
        Assert.Equal(
            pdf,
            PdfEmission.Emit(document, PdfEmission.DeterministicMeta(document), deterministic: true));
    }

    [Fact]
    public void The_image_XObjects_take_section_8_3s_slot_after_the_fonts_and_before_the_first_page()
    {
        // FS-07 §8 rule 3's traversal, over the one document shape that can falsify the new half of
        // it: "… ExtGStates (§5 order), fonts in `fonts[]` order (font descriptor, font file,
        // CIDSet, ToUnicode adjacent), images in `images[]` order …, then per page: page object,
        // content stream". A document with no font cannot tell "images after the fonts" from
        // "images anywhere before the pages", so this one carries both — the font is embedded
        // because a text op draws with it, and the image because an image op does.
        //
        // Read as relative order rather than as absolute numbers, for Fs07TraversalOrder's stated
        // reason: the DocInfo dictionary and the page-tree node are objects §8.3 does not list, so
        // an ordinal assertion would pin something the clause does not contain.
        var document = new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", EmptySha256, true, null),
            [new IrFont(0, "Carlito", 400, false, EmptySha256)],
            [Image(0, Rgba)],
            [
                new IrPage(
                    216,
                    144,
                    [
                        new IrTextOp(0, 10.0, 0x000000FFu, 10.0, 20.0, IrTextDirection.Ltr, "0", [new IrGlyph(1, 5.0, 0.0, 0.0)]),
                        new IrImageOp(0, new IrRect(0, 40, 10, 10)),
                    ]),
            ]);

        var file = new PdfFile(PdfEmission.Emit(document));

        int lastFont = Kind(file, "Font").Concat(Kind(file, "FontDescriptor")).Max(o => o.Number);
        int firstPage = Kind(file, "Page").Min(o => o.Number);
        IReadOnlyList<PdfObject> images = ImageXObjects(file);

        // The slot exists on both sides — a vacuous "after nothing, before nothing" would pass an
        // emitter that wrote no font and no page at all.
        Assert.NotEmpty(Kind(file, "Font"));
        Assert.Equal(2, images.Count);

        Assert.All(images, image => Assert.True(
            image.Number > lastFont,
            $"image XObject {image.Number} precedes font object {lastFont}; §8.3 puts images after the fonts"));
        Assert.All(images, image => Assert.True(
            image.Number < firstPage,
            $"image XObject {image.Number} follows page object {firstPage}; §8.3 puts images before the pages"));
    }

    [Fact]
    public void A_palette_PNGs_tRNS_transparency_still_becomes_an_SMask()
    {
        // FS-07 §6 row 4 is keyed on the image HAVING alpha, not on its colour type carrying an
        // alpha channel: a palette image's transparency is a tRNS table beside the palette, and
        // PngDecoder folds it into `DecodedImage.Alpha`. This front reads that buffer and nothing
        // else, so the mask arrives for a colour type that has no alpha samples at all — which is
        // the reading that would break first if the branch were ever rewritten off `ImageHeader`'s
        // colour type instead of off the decode.
        DecodedImage decoded = PngDecoder.Decode(PaletteWithTransparency, PdfImageXObject.MaxPixels);
        Assert.NotNull(decoded.Alpha);

        var file = new PdfFile(PdfEmission.Emit(Document(
            [PaletteWithTransparency],
            [new IrImageOp(0, new IrRect(0, 0, 20, 10))])));

        PdfObject image = Assert.Single(ImageXObjects(file), candidate => Masks(file, candidate) is not null);
        PdfObject mask = file.Object(Masks(file, image)!.Value);

        Assert.Equal("DeviceRGB", image.Name("/ColorSpace"));
        Assert.Equal("DeviceGray", mask.Name("/ColorSpace"));
        Assert.Equal(decoded.Rgb, PdfStreams.Inflate(PdfStreams.StreamBytes(file, image)));
        Assert.Equal(decoded.Alpha, PdfStreams.Inflate(PdfStreams.StreamBytes(file, mask)));
    }

    [Theory]
    [InlineData(0.0, 30.0, "0 0 0 -30 10 50 cm")]
    [InlineData(40.0, 0.0, "40 0 0 0 10 20 cm")]
    [InlineData(0.0, 0.0, "0 0 0 0 10 20 cm")]
    public void A_destination_rectangle_with_a_zero_side_is_written_verbatim_like_any_other(
        double widthPt,
        double heightPt,
        string matrix)
    {
        // FS-07 §6's reading (c), and the one of this front's three readings that goes AGAINST the
        // obvious simplification: §4's Image row is unconditional, FS-08 §7 admits a zero width or
        // height, and §4's FillRect row already writes a zero-area `re f`. Skipping the op would be
        // a rule FS-07 does not state, which is the one thing an emitter child may not add — so an
        // contributor later "tidying" this into a skip has to change this test to do it, deliberately.
        //
        // BOTH halves are held, because the reading rests on both. Reachability: IrValidator refuses
        // a NEGATIVE length and admits zero, so a document like this one validates and arrives at
        // the writer; without that assertion the paragraph would be describing a branch nothing can
        // enter. Behaviour: the whole q/cm/Do/Q arrives, and the zero side is the singular `0` —
        // PdfOperands.Coordinate normalises `-0`, so a zero HEIGHT, which reaches the matrix negated,
        // cannot become a second spelling of one page for a golden to disagree about (FS-07 §8).
        DocumentIr document = Document(
            [Rgba],
            [new IrImageOp(0, new IrRect(10, 20, widthPt, heightPt))]);

        Assert.Empty(IrValidator.Validate(document).Errors);

        var file = new PdfFile(PdfEmission.Emit(document));
        string content = PdfStreams.InflateToText(
            PdfStreams.StreamBytes(file, Assert.Single(PdfStreams.PageContents(file))));

        Assert.Equal(
            ["1 0 0 -1 0 144 cm", "q", matrix, "/Im0 Do", "Q"],
            content.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void An_image_after_a_translucent_fill_in_the_same_scope_is_refused_and_names_itself()
    {
        // FS-07 OPEN-13, on the row §6 landed. The image row carries no colour, so it is outside
        // §4's `[gs]` bracket and outside the four-row loop
        // PdfContentWriterTests.Every_paint_row_refuses_an_opaque_colour_under_an_established_translucent_alpha_and_names_itself
        // walks — but an opaque op still inherits whatever `ca`/`CA` the last `gs` established, so
        // an image drawn after a translucent fill in the same scope would composite translucent.
        // `PdfContentWriter.Image` and `PdfSharpEmitter.Image` both claim that refusal in their
        // <exception> docs and `PdfContentWriter.Image`'s remarks argue it; this is what holds them
        // to it. Drop the EstablishAlpha call from the image row and the picture goes
        // half-transparent with nothing else in the tree reddening.
        //
        // Reachability is asserted for the same reason the zero-side theory asserts it: OPEN-13's
        // subject is a display list "FS-08 §3.1 admits and IrValidator accepts", so a document that
        // did not validate would be describing a refusal nothing can provoke.
        DocumentIr document = Document(
            [Rgba],
            [
                new IrFillRectOp(new IrRect(0, 0, 216, 144), 0x4472C480u),
                new IrImageOp(0, new IrRect(0, 0, 10, 10)),
            ]);

        Assert.Empty(IrValidator.Validate(document).Errors);

        NotSupportedException error = Assert.Throws<NotSupportedException>(() => PdfEmission.Emit(document));

        Assert.Contains("OPEN-13", error.Message, StringComparison.Ordinal);
        Assert.Contains($"'{IrOpNames.Image}'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PdfProfile.Pdf17)]
    [InlineData(PdfProfile.PdfA2b)]
    public void A_page_that_paints_a_translucent_fill_and_draws_an_image_names_both_resource_kinds(PdfProfile profile)
    {
        // FS-07 §7 row 9's two permitted transparency mechanisms in ONE document — §5's shared
        // ExtGState carrying ca/CA, and §6 row 4's image SMask — and the page-resources interaction
        // they reach that nothing else in the tree does. `BeginPage` writes the page's /Resources
        // wholesale for the ExtGState half; `EndPage` adds /XObject through PdfSharp's own typed
        // accessor afterwards. A document carrying both is the only shape that can show the second
        // does not discard the first, and before this nothing had that shape: every alpha-bearing
        // display list in spec/fixtures declares an empty images[] — PDF/alpha-extgstate, the
        // fixture whose whole subject is §5's table, draws no image at all — and both image
        // fixtures paint opaque.
        //
        // The fill is wrapped in save/restore, which is OPEN-13's own documented escape — "the 'Q'
        // gives the opacity back" — so this document is the accepted sibling of the refused one
        // above, and the pair says the guard is per graphics-state scope rather than per page.
        DocumentIr document = Document(
            [Rgba],
            [
                new IrSaveOp(),
                new IrFillRectOp(new IrRect(0, 0, 216, 144), 0x4472C480u),
                new IrRestoreOp(),
                new IrImageOp(0, new IrRect(0, 40, 10, 10)),
            ]);

        Assert.Empty(IrValidator.Validate(document).Errors);

        byte[] pdf = PdfEmission.Emit(
            document,
            PdfEmission.DeterministicMeta(document),
            deterministic: true,
            profile,
            SpecFixtures.PayloadsFor(document));

        var file = new PdfFile(pdf);
        PdfObject page = Assert.Single(Kind(file, "Page"));

        // Both kinds are named by the one page, and both names resolve to the objects they should:
        // an ExtGState dictionary carrying the two alpha entries §7 row 9 restricts it to (it has
        // no /Type of its own — §5 mints ca/CA and nothing else), and the image XObject with its
        // mask. A /Resources that had been replaced would fail here by naming one kind and not the
        // other.
        PdfObject state = file.Object(Reference(page, "/GS1"));
        PdfObject image = file.Object(Reference(page, "/Im0"));

        Assert.Contains("/ca", state.Dictionary, StringComparison.Ordinal);
        Assert.Contains("/CA", state.Dictionary, StringComparison.Ordinal);
        Assert.Equal("Image", image.Name("/Subtype"));
        Assert.NotNull(Masks(file, image));

        // And the stream drew through both of them, so the resources are not two entries a page
        // names without using.
        string content = PdfStreams.InflateToText(
            PdfStreams.StreamBytes(file, Assert.Single(PdfStreams.PageContents(file))));

        Assert.Contains("/GS1 gs", content, StringComparison.Ordinal);
        Assert.Contains("/Im0 Do", content, StringComparison.Ordinal);
    }

    /// <summary>The SHA-256 of the empty byte string, which is what a hand-built document's source is.</summary>
    private static string EmptySha256 => Convert.ToHexString(SHA256.HashData([])).ToLowerInvariant();

    /// <summary>
    /// A 2 × 1 indexed PNG whose <c>tRNS</c> makes the first palette entry transparent and leaves
    /// the second opaque — colour type 3, so the transparency is entirely outside the samples.
    /// </summary>
    private static byte[] PaletteWithTransparency
    {
        get
        {
            // One scanline: filter byte 0 (None), then two 8-bit palette indices.
            byte[] raw = [0x00, 0x00, 0x01];
            byte[] header = [0, 0, 0, 2, 0, 0, 0, 1, 8, 3, 0, 0, 0];

            return
            [
                0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
                .. SyntheticImages.Chunk("IHDR", header),
                .. SyntheticImages.Chunk("PLTE", [0x11, 0x22, 0x33, 0x44, 0x55, 0x66]),

                // One byte, so entry 0 is fully transparent and every entry past the table's end is
                // fully opaque (PNG 1.2 §4.2.4's short-tRNS rule).
                .. SyntheticImages.Chunk("tRNS", [0x00]),
                .. SyntheticImages.Chunk("IDAT", Deflate(raw)),
                .. SyntheticImages.Chunk("IEND", []),
            ];
        }
    }

    /// <summary>A hand-built document over given payloads, one page per op list.</summary>
    /// <param name="payloads">The <c>images[]</c> entries' encoded bytes, in id order.</param>
    /// <param name="pages">One op list per page.</param>
    /// <returns>The document.</returns>
    private static DocumentIr Document(IReadOnlyList<byte[]> payloads, params IReadOnlyList<IrOp>[] pages) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", EmptySha256, true, null),
        [],
        [.. payloads.Select(static (bytes, id) => Image(id, bytes))],
        [.. pages.Select(static ops => new IrPage(216, 144, ops))]);

    /// <summary>An <c>images[]</c> entry with the digest FS-08 §3 requires, so <c>IrValidator</c> accepts it.</summary>
    /// <param name="id">The id.</param>
    /// <param name="bytes">The encoded bytes.</param>
    /// <returns>The entry.</returns>
    private static IrImage Image(int id, byte[] bytes) => new(
        id,
        "png",
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
        bytes);

    /// <summary>The zlib stream a PNG <c>IDAT</c> carries.</summary>
    /// <param name="raw">The filtered scanlines.</param>
    /// <returns>The compressed bytes, RFC 1950 framed.</returns>
    private static byte[] Deflate(byte[] raw)
    {
        using var destination = new MemoryStream();
        using (var compressor = new ZLibStream(destination, CompressionLevel.Optimal, leaveOpen: true))
        {
            compressor.Write(raw);
        }

        return destination.ToArray();
    }

    /// <summary>Every image XObject in a produced file, masks included, in object order.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The objects whose <c>/Subtype</c> is <c>/Image</c>.</returns>
    private static IReadOnlyList<PdfObject> ImageXObjects(PdfFile file) =>
    [
        .. file.Objects
            .Where(static candidate => candidate.Body.Contains("/Subtype/Image", StringComparison.Ordinal)
                || candidate.Body.Contains("/Subtype /Image", StringComparison.Ordinal))
            .OrderBy(static candidate => candidate.Number),
    ];

    /// <summary>Every object of one <c>/Type</c>, in object order.</summary>
    /// <param name="file">The file.</param>
    /// <param name="type">The <c>/Type</c> name, without its solidus.</param>
    /// <returns>The objects.</returns>
    private static IReadOnlyList<PdfObject> Kind(PdfFile file, string type) =>
    [
        .. file.Objects
            .Where(candidate => string.Equals(candidate.Type, type, StringComparison.Ordinal))
            .OrderBy(static candidate => candidate.Number),
    ];

    /// <summary>The object number an image's <c>/SMask</c> points at, or <see langword="null"/>.</summary>
    /// <param name="file">The file the object came from, for symmetry with the other readers.</param>
    /// <param name="image">The image XObject.</param>
    /// <returns>The object number, or <see langword="null"/> when there is no mask.</returns>
    private static int? Masks(PdfFile file, PdfObject image)
    {
        _ = file;
        Match match = Regex.Match(image.Body, @"/SMask\s+(\d+)\s+\d+\s+R", RegexOptions.None);

        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>The object number one indirect reference in a dictionary points at, refusing a missing one.</summary>
    /// <param name="holder">The object holding the entry.</param>
    /// <param name="key">The entry's key.</param>
    /// <returns>The object number referenced.</returns>
    private static int Reference(PdfObject holder, string key)
    {
        Match match = Regex.Match(holder.Body, Regex.Escape(key) + @"\s+(\d+)\s+\d+\s+R", RegexOptions.None);
        Assert.True(match.Success, $"object {holder.Number} names no {key}: {holder.Body}");

        return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }
}
