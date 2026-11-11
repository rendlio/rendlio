using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §10.3, over <c>spec/fixtures/PNG/deterministic-encode</c>: the encoder settings, the chunks
/// the clause forbids, and the bytes both platforms assert against.
/// </summary>
/// <remarks>
/// <para>
/// <b>§10.3 makes a claim it does not itself verify</b> — "byte-stability is guaranteed by the
/// pinned SkiaSharp version and verified by the CI double-run and cross-OS comparisons of §8" — so
/// this suite verifies it rather than restating it, in the two forms §8 names. The double-run is
/// <see cref="Two_encodes_of_one_page_are_byte_identical"/>: rasterise and encode the same committed
/// page twice, compare. The cross-OS comparison is <see cref="Pinned"/>: one table of lengths and
/// digests, which the Windows run and the Ubuntu run each assert against — never against each other.
/// <c>spec/fixtures/TXT/subset-determinism</c>'s README states why that asymmetry is the whole
/// point, and the PDF front's <c>Fs07FlateDeterminismTests</c> is the same instrument on the other
/// back-end.
/// </para>
/// <para>
/// <b>These digests are not an oracle.</b> Nothing outside this repository knows what a SkiaSharp
/// 3.119.0 encode of this display list should hash to. They are change detectors, and what they
/// detect is the thing §10.3 exists to forbid: bytes moving without a commit. What makes them
/// <i>right</i> rather than merely stable is everything else here — the chunk walk says the
/// container is well formed and carries nothing §10.3 excludes, and
/// <see cref="Fs07GeometryTests"/> and <see cref="Fs07OpMappingTests"/> say the pixels underneath
/// are the ones §10.1 and §11 describe.
/// </para>
/// <para>
/// <b>The fixture's first page is deliberately un-antialiasable and its second deliberately is
/// not.</b> At <see cref="FixtureDpi"/> the canvas scale is exactly <c>2f</c>, so page 1's
/// whole-point rectangles land on exact pixel boundaries and no rasteriser has a second way to draw
/// them: a cross-OS difference there is the encoder's, which is what §10.3 is about. Page 2 is
/// diagonals, a cubic and a dash, every edge of it antialiased, so it carries the risk page 1
/// excludes — and pinning both is what tells the two apart if one ever moves.
/// </para>
/// <para>
/// <b>OPEN-2 is open and this suite does not close it.</b> FS-07's row says the colour-signalling
/// question is settled by rendering both variants in four viewers, not by reading back what the
/// encoder emits — so <see cref="The_colour_is_signalled_by_an_sRGB_chunk_which_does_not_close_OPEN2"/>
/// records the variant in force as a fallback, and says so in its own failure message.
/// </para>
/// </remarks>
public sealed class Fs07PngEncodingTests
{
    /// <summary>
    /// The resolution the pinned bytes are taken at.
    /// </summary>
    /// <remarks>
    /// 144 rather than §10.1's default of 150 for one reason: <c>144f / 72f</c> is exactly <c>2f</c>
    /// in binary32, so the fixture's whole-point geometry scales to whole pixels with no rounding at
    /// all. 150 would put every edge a hair off an integer, which is a rasteriser question this
    /// child does not own.
    /// </remarks>
    private const int FixtureDpi = 144;

    /// <summary>
    /// Encoded length and SHA-256 per fixture page. <b>One table, both platforms.</b>
    /// </summary>
    private static readonly (int Length, string Digest)[] Pinned =
    [
        (1554, "33f95833ecca357c4be39e0e04caedb1a493c1922416079b855bea11c394ebfb"),
        (7193, "13ba638a6f75d5689bb10025ff1d5804b1bac71350b84391f440c5a0eee435ac"),
    ];

    /// <summary>The chunk sequence §10.3 admits, with the <c>IDAT</c> run collapsed to one entry.</summary>
    private static readonly string[] ExpectedChunkShape = ["IHDR", "sRGB", "sBIT", "IDAT", "IEND"];

    /// <summary>Every PNG chunk that carries text or a timestamp — the three §10.3 names, and the
    /// two spellings of a text chunk it does not, which are the ones a byte search would miss.</summary>
    private static readonly string[] ForbiddenChunks = ["tEXt", "zTXt", "iTXt", "tIME"];

    /// <summary>One index per committed page.</summary>
    public static TheoryData<int> Pages
    {
        get
        {
            TheoryData<int> data = [];
            for (int index = 0; index < SpecFixtures.DeterministicEncodeDocument().Pages.Count; index++)
            {
                data.Add(index);
            }

            return data;
        }
    }

    [Fact]
    public void The_fixture_carries_the_two_pages_the_pins_are_indexed_by()
    {
        // The self-check every theory below leans on: a fixture edited down to one page would leave
        // Pages yielding one row and the second pin asserted by nothing at all, and the suite would
        // report a clean pass over half its subject.
        IReadOnlyList<IrPage> pages = SpecFixtures.DeterministicEncodeDocument().Pages;

        Assert.Equal(Pinned.Length, pages.Count);
    }

    [Fact]
    public void The_encoder_options_are_the_two_settings_FS07_1003_pins()
    {
        // §10.3, first clause, word for word: "zlib level 6, all standard filters enabled".
        Assert.Equal(6, PngEncoding.ZlibLevel);
        Assert.Equal(SKPngEncoderFilterFlags.AllFilters, PngEncoding.Filters);

        SKPngEncoderOptions options = PngEncoding.Options;
        Assert.Equal(PngEncoding.ZlibLevel, options.ZLibLevel);
        Assert.Equal(PngEncoding.Filters, options.FilterFlags);
    }

    [Fact]
    public void SkiaSharps_own_default_currently_equals_the_pin_which_is_why_the_pin_is_written()
    {
        // Not a requirement — a requirement would be §10.3's, and §10.3 says nothing about
        // SkiaSharp's defaults. This is the measurement that makes PngEncoding's constants worth
        // having: today they are invisible in the output, so nothing about the bytes would notice
        // if they were deleted, and the only thing that can notice is an assertion on the constants
        // themselves. When this reddens, §10.3 is still satisfied and the pin has simply started to
        // bite; the fix is to update this test and PngEncoding's remarks, not the constants.
        SKPngEncoderOptions skiaDefault = SKPngEncoderOptions.Default;

        Assert.True(
            skiaDefault.ZLibLevel == PngEncoding.ZlibLevel
                && skiaDefault.FilterFlags == PngEncoding.Filters,
            $"SkiaSharp's default is now ({skiaDefault.FilterFlags}, {skiaDefault.ZLibLevel.ToString(CultureInfo.InvariantCulture)}) "
            + $"and no longer equals FS-07 §10.3's ({PngEncoding.Filters}, {PngEncoding.ZlibLevel.ToString(CultureInfo.InvariantCulture)}). "
            + "That is not a defect: it is the day the pin started doing work. Update this test and "
            + "the remarks on PngEncoding that cite the old equality.");
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void Two_encodes_of_one_page_are_byte_identical(int pageIndex)
    {
        // §8's double-run, in the form one test process can take it: two independent passes through
        // rasterise-and-encode over the same committed page. It is the weaker half of the claim —
        // the cross-process and cross-OS half is the pinned table, which two runs of one process
        // cannot reach — and it is the half that catches a surface, a paint or an encoder option
        // that carried state from the previous page.
        byte[] first = EncodePage(pageIndex);
        byte[] second = EncodePage(pageIndex);

        Assert.Equal(first.Length, second.Length);
        Assert.True(
            first.AsSpan().SequenceEqual(second),
            $"page {(pageIndex + 1).ToString(CultureInfo.InvariantCulture)} encoded to different bytes twice in one process, "
            + $"first differing at byte {FirstDifference(first, second).ToString(CultureInfo.InvariantCulture)}.");
    }

    [Fact]
    public void Every_page_encodes_to_the_bytes_both_platforms_assert_against()
    {
        List<string> moved = [];
        for (int index = 0; index < Pinned.Length; index++)
        {
            byte[] encoded = EncodePage(index);
            string digest = Sha256(encoded);
            if (encoded.Length != Pinned[index].Length
                || !string.Equals(digest, Pinned[index].Digest, StringComparison.Ordinal))
            {
                moved.Add($"({encoded.Length.ToString(CultureInfo.InvariantCulture)}, \"{digest}\"),");
            }
        }

        Assert.True(
            moved.Count == 0,
            "FS-07 §10.3's pinned encode moved. A deliberate change — the fixture, the encoder "
            + "options, or a SkiaSharp bump — replaces the whole Pinned table below, and the Linux "
            + "leg (tools/linux-gate/linux-gate.ps1 engine) re-runs before it is believed. A move "
            + "that is red on ONE platform only is not a stale pin: it is a finding against §10.3's "
            + "byte-stability claim, and it is reported with both hashes rather than tolerated.\n"
            + string.Join("\n", moved));
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void The_encoded_page_carries_no_text_and_no_timestamp_chunk(int pageIndex)
    {
        // §10.3's third clause. A tIME chunk is a clock read and a tEXt chunk is where a producer
        // string lands, so both are FS-00 §3 R4 questions and not cosmetic ones — and zTXt and iTXt
        // are text chunks too, deliberately included because a compressed one is exactly what a
        // search for the four letters "tEXt" in the file would fail to find.
        IReadOnlyList<string> types = PngChunks.TypesOf(EncodePage(pageIndex));

        foreach (string forbidden in ForbiddenChunks)
        {
            Assert.False(
                types.Contains(forbidden, StringComparer.Ordinal),
                $"page {(pageIndex + 1).ToString(CultureInfo.InvariantCulture)} carries a '{forbidden}' chunk, which FS-07 §10.3 excludes. "
                + $"Chunks: {string.Join(", ", types)}.");
        }
    }

    [Theory]
    [InlineData("tEXt")]
    [InlineData("zTXt")]
    [InlineData("iTXt")]
    [InlineData("tIME")]
    public void A_forbidden_chunk_spliced_into_the_stream_is_seen_by_the_two_checks_above(string forbidden)
    {
        // The positive control the two absence assertions need, and without it neither is a claim.
        // "No chunk of this type is in the list" is satisfied just as well by a walker that returns
        // an empty list, a walker that stops at the first chunk, or a `ForbiddenChunks` array
        // somebody emptied — and every one of those failures is GREEN. So the same instrument is
        // run over a file that provably does carry the chunk: a well-formed one, correct length and
        // correct CRC, spliced in after IHDR where PNG admits all four of these.
        //
        // A_reader_that_walks_past_a_chunk_boundary_refuses_the_file falsifies the reader from the
        // other side — it proves a wrong walk throws rather than lying. This proves a right walk
        // reports what is there. The absence in the encoder's own output is only evidence with both.
        byte[] clean = EncodePage(0);
        byte[] spliced = SpliceAfterHeader(clean, PngChunks.Chunk(forbidden, PayloadFor(forbidden)));

        IReadOnlyList<string> types = PngChunks.TypesOf(spliced);

        // Exactly the predicate The_encoded_page_carries_no_text_and_no_timestamp_chunk asserts is
        // false, asserted true here, so that test cannot pass over a walk that finds nothing.
        Assert.True(
            types.Contains(forbidden, StringComparer.Ordinal),
            $"a '{forbidden}' chunk was spliced into the file and the walk did not report it — so the "
            + $"absence of '{forbidden}' in an unmodified encode is not evidence of anything. "
            + $"Chunks: {string.Join(", ", types)}.");

        // And the sequence assertion notices it too, which is what makes that one a check on
        // anything NEW rather than only on the five chunks it happens to list. This is its exact
        // inverse: same two operands, same xUnit comparer — which is structural rather than
        // reference-based, as the sibling Assert.Equal passing on two distinct arrays shows.
        Assert.NotEqual(ExpectedChunkShape, CollapseIdat(types));

        // The clean file is the control's control: the splice is what put the chunk there.
        Assert.DoesNotContain(forbidden, PngChunks.TypesOf(clean), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(600)]
    public void Two_encodes_of_one_page_are_byte_identical_at_the_resolutions_deferred_to_this_child(int dpi)
    {
        // PngRasterDeterminismTests runs its double-rasterisation at 96 and 150 and says in as many
        // words that "300 and 600 are the same claim over sixteen times the pixels and are left to
        // the §10.3 child, which has to read them all anyway". This child pins its bytes at 144 dpi,
        // for the exact-scale reason FixtureDpi's remarks give, so that deferral would otherwise
        // have been made to a test that never took it. It is taken here.
        //
        // Byte-identity of the encode is the stronger form of the deferred claim: the encoded stream
        // is a function of every pixel, so two encodes agreeing means the two rasterisations agreed
        // everywhere and not merely everywhere a probe looked. No digest is pinned at these two
        // resolutions — a pinned constant is a cross-OS claim, and this one has been measured on one.
        foreach (int pageIndex in Enumerable.Range(0, Pinned.Length))
        {
            byte[] first = EncodePage(pageIndex, dpi);
            byte[] second = EncodePage(pageIndex, dpi);

            Assert.Equal(first.Length, second.Length);
            Assert.True(
                first.AsSpan().SequenceEqual(second),
                $"page {(pageIndex + 1).ToString(CultureInfo.InvariantCulture)} at {dpi.ToString(CultureInfo.InvariantCulture)} dpi "
                + $"encoded to different bytes twice in one process, first differing at byte "
                + $"{FirstDifference(first, second).ToString(CultureInfo.InvariantCulture)}.");
        }
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void The_encoded_page_carries_exactly_the_chunks_this_encode_is_known_to_write(int pageIndex)
    {
        // Stronger than the forbidden list above and for a different reason: that one holds §10.3's
        // own words, this one notices anything NEW. A SkiaSharp version that started writing a gAMA,
        // a cHRM, a pHYs or an iCCP would pass every named check and change what consumers do with
        // the file, so the whole sequence is the assertion. The IDAT run is collapsed because its
        // length is libpng's buffering and not a property of this front.
        IReadOnlyList<string> types = PngChunks.TypesOf(EncodePage(pageIndex));

        Assert.Equal(ExpectedChunkShape, CollapseIdat(types));
    }

    [Fact]
    public void The_colour_is_signalled_by_an_sRGB_chunk_which_does_not_close_OPEN2()
    {
        // FS-07 OPEN-2 asks sRGB chunk vs embedded iCCP profile, and §10.3 pins neither — so an
        // encoder ships one by omission, and this is the one it ships. The row's own Discovery
        // column is what closes it: encode both, render in Chrome, Firefox, Windows Photos and
        // macOS Preview, pick the variant with consistent colour and the smaller size. None of that
        // happens here, and reading back what the encoder emitted is explicitly NOT the evidence
        // that closes the row.
        foreach (int pageIndex in Enumerable.Range(0, Pinned.Length))
        {
            IReadOnlyList<PngChunk> chunks = PngChunks.Read(EncodePage(pageIndex));

            Assert.DoesNotContain(chunks, chunk => string.Equals(chunk.Type, "iCCP", StringComparison.Ordinal));

            PngChunk srgb = Assert.Single(chunks, chunk => string.Equals(chunk.Type, "sRGB", StringComparison.Ordinal));

            // The payload is one byte: PNG's rendering intent, of which 0 is perceptual.
            byte intent = Assert.Single(srgb.Data);
            Assert.Equal(0, intent);
        }
    }

    [Fact]
    public void The_fixtures_readme_records_that_variant_as_provisional_and_names_the_row()
    {
        // The other half of leaving OPEN-2 open: a fallback that is only in the code is a decision
        // nobody can find. spec/fixtures/PNG/deterministic-encode/README.md is where a reader of
        // the fixture meets it, so the words have to be there and this is what keeps them there.
        string readme = SpecFixtures.ReadText(SpecFixtures.DeterministicEncodeReadme);

        Assert.Contains("OPEN-2", readme, StringComparison.Ordinal);
        Assert.Contains("provisional", readme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("`sRGB`", readme, StringComparison.Ordinal);
        Assert.Contains("`iCCP`", readme, StringComparison.Ordinal);
    }

    [Fact]
    public void The_fixtures_readme_quotes_the_same_pins_this_suite_asserts()
    {
        // The README carries the length and digest of each page as a prose table, which is a second
        // copy of Pinned above — and the two are kept in step by nothing. A SkiaSharp bump moves the
        // constants, whoever takes the bump re-blesses them, and the prose is left describing bytes
        // that no longer exist anywhere. A reader of the fixture meets the prose first, so it is
        // asserted against the constants rather than trusted alongside them.
        //
        // Matched a row at a time — both values on one line — rather than as two independent
        // substring searches: a digest and a length that appear in the file but in different rows
        // would satisfy the loose form while describing a page-to-bytes pairing that is wrong.
        string[] lines = SpecFixtures.ReadText(SpecFixtures.DeterministicEncodeReadme).Split('\n');

        foreach ((int Length, string Digest) pin in Pinned)
        {
            // The table writes the length space-grouped ("1 554 bytes"); the bare form is accepted
            // too, so that re-typing the table without the separator is not a failure.
            string bare = pin.Length.ToString(CultureInfo.InvariantCulture);
            string grouped = pin.Length.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', ' ');

            Assert.True(
                lines.Any(line =>
                    line.Contains(pin.Digest, StringComparison.Ordinal)
                    && (line.Contains(grouped, StringComparison.Ordinal)
                        || line.Contains(bare, StringComparison.Ordinal))),
                $"spec/fixtures/PNG/deterministic-encode/README.md has no row carrying both {grouped} and "
                + $"{pin.Digest}, so its pinned table no longer describes the bytes this suite asserts. "
                + "The table and the Pinned constants move together or not at all.");
        }
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void Encode_writes_the_bytes_FS07_1003s_two_settings_produce(int pageIndex)
    {
        // The control the nine mutation rows below are missing, and the only assertion here that
        // ties an option value to the bytes Encode actually emits. Each of those rows asserts a
        // DIFFERENCE — pinned != narrowed — and a difference is produced just as well by an
        // EncodeWith that has drifted onto the wrong page, the wrong resolution or a broken surface:
        // nine green rows measuring the harness. This is their positive control, run at the one
        // option value where the two must agree.
        //
        // It is written from §10.3's words rather than from PngEncoding's constants on purpose, so
        // it is not the same claim as The_encoder_options_are_the_two_settings_FS07_1003_pins with
        // an encode attached. That test says the constants are the clause; this one says the bytes
        // are, whatever the constants say. An Encode that quietly stopped passing Options — or
        // passed different ones — moves the pinned digests, and a digest is a constant somebody can
        // re-bless; this cannot be reconciled by editing a hash.
        byte[] fromEncode = EncodePage(pageIndex);
        byte[] fromTheClause = EncodeWith(pageIndex, new SKPngEncoderOptions(SKPngEncoderFilterFlags.AllFilters, 6));

        Assert.Equal(fromEncode.Length, fromTheClause.Length);
        Assert.True(
            fromEncode.AsSpan().SequenceEqual(fromTheClause),
            $"page {(pageIndex + 1).ToString(CultureInfo.InvariantCulture)} encodes differently through PngEncoding.Encode "
            + "than through FS-07 §10.3's own two settings (all standard filters, zlib level 6), first differing at byte "
            + $"{FirstDifference(fromEncode, fromTheClause).ToString(CultureInfo.InvariantCulture)}. Either Encode is not "
            + "using the settings the clause names, or EncodeWith is no longer the same encode with one value changed — "
            + "and in the second case every load-bearing row below is measuring itself.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(9)]
    public void The_zlib_level_is_load_bearing_on_this_fixture(int level)
    {
        // Without this, "zlib level 6" is a constant nothing can distinguish from any other. The
        // page is the rectilinear one, whose content is chosen partly so the levels separate on it.
        byte[] pinned = EncodePage(0);
        byte[] other = EncodeWith(0, new SKPngEncoderOptions(PngEncoding.Filters, level));

        Assert.False(
            pinned.AsSpan().SequenceEqual(other),
            $"zlib level {level.ToString(CultureInfo.InvariantCulture)} produces the same bytes as FS-07 §10.3's level "
            + $"{PngEncoding.ZlibLevel.ToString(CultureInfo.InvariantCulture)} on this fixture, so the pin is unfalsifiable here. "
            + "Give the fixture content the levels separate on rather than deleting the case.");
    }

    [Theory]
    [InlineData(SKPngEncoderFilterFlags.None)]
    [InlineData(SKPngEncoderFilterFlags.Sub)]
    [InlineData(SKPngEncoderFilterFlags.Up)]
    [InlineData(SKPngEncoderFilterFlags.Avg)]
    [InlineData(SKPngEncoderFilterFlags.Paeth)]
    public void The_filter_set_is_load_bearing_on_this_fixture(SKPngEncoderFilterFlags narrowed)
    {
        // "All standard filters enabled" is a choice only if narrowing it changes the file. Each of
        // the five admits exactly one filter type where §10.3 admits all five.
        byte[] pinned = EncodePage(0);
        byte[] other = EncodeWith(0, new SKPngEncoderOptions(narrowed, PngEncoding.ZlibLevel));

        Assert.False(
            pinned.AsSpan().SequenceEqual(other),
            $"a filter set narrowed to {narrowed} produces the same bytes as FS-07 §10.3's {PngEncoding.Filters} "
            + "on this fixture, so the pin is unfalsifiable here.");
    }

    [Fact]
    public void The_empty_filter_flag_set_is_not_a_narrowing_and_is_not_the_mutation_to_use()
    {
        // A trap worth a test rather than a comment. SKPngEncoderFilterFlags.NoFilters is 0 — the
        // empty set, not "filter type None" — and it encodes byte-identically to AllFilters, so a
        // load-bearing test written against it would pass no matter what PngEncoding.Filters said.
        // SKPngEncoderFilterFlags.None, the flag for filter type 0, is the real narrowing and is
        // the one the theory above uses. If this ever reddens, NoFilters has become a real
        // narrowing and belongs in that theory instead.
        byte[] pinned = EncodePage(0);
        byte[] empty = EncodeWith(0, new SKPngEncoderOptions(SKPngEncoderFilterFlags.NoFilters, PngEncoding.ZlibLevel));

        Assert.True(pinned.AsSpan().SequenceEqual(empty));
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void The_header_the_walk_reads_is_the_geometry_1001_computes(int pageIndex)
    {
        // What keeps the chunk walk from being a parser certifying its own output: IHDR's declared
        // dimensions are checked against PngGeometry's formula, which is derived from the committed
        // page and not from the file. A mis-stepped walk cannot agree with both.
        IrPage page = SpecFixtures.DeterministicEncodeDocument().Pages[pageIndex];
        IReadOnlyList<PngChunk> chunks = PngChunks.Read(EncodePage(pageIndex));

        PngChunk header = chunks[0];
        Assert.Equal("IHDR", header.Type);
        Assert.Equal(13, header.Data.Length);
        Assert.Equal(PngGeometry.PixelWidthOf(page, FixtureDpi), ReadBigEndian(header.Data, 0));
        Assert.Equal(PngGeometry.PixelHeightOf(page, FixtureDpi), ReadBigEndian(header.Data, 4));
        Assert.Equal(8, header.Data[8]);      // bit depth: FS-07 §10.2's 8-bit channels
        Assert.Equal(6, header.Data[9]);      // colour type 6: truecolour with alpha, §10.2's RGBA
        Assert.Equal(0, header.Data[10]);     // compression method 0, the only one PNG defines
        Assert.Equal(0, header.Data[12]);     // not interlaced
        Assert.Equal("IEND", chunks[^1].Type);
    }

    [Fact]
    public void A_reader_that_walks_past_a_chunk_boundary_refuses_the_file()
    {
        // The falsification of the instrument. Flip one byte inside IDAT's payload: every length in
        // the file still leads where it did, so the walk still finds five chunks and would happily
        // report that none of them is a tEXt — except that the CRC it recomputes no longer holds.
        byte[] encoded = EncodePage(0);
        int idatPayload = OffsetOfFirstIdatPayload(encoded);
        encoded[idatPayload] ^= 0xFF;

        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => PngChunks.Read(encoded));

        Assert.Contains("CRC-32", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Encode_refuses_a_null_surface()
    {
        Assert.Throws<ArgumentNullException>(() => PngEncoding.Encode(null!));
    }

    [Fact]
    public void Encode_refuses_a_surface_whose_pixels_it_cannot_read()
    {
        // Encode's other documented failure, and the only branch in it that is neither the happy
        // path nor the null check. Skia's null surface accepts every draw and keeps nothing, so it
        // has no pixel storage to peek — the same shape a GPU-backed surface has, and neither is the
        // raster surface FS-07 §10.2 describes. Asserted on the sentence as well as the type,
        // because the sentence is what names §10.2 to whoever reads the failure, and because
        // InvalidOperationException alone would not tell this branch from the Skia-refused-the-
        // encode one beside it.
        using var nowhere = SKSurface.CreateNull(64, 64);
        Assert.NotNull(nowhere);

        // The precondition, without which this test is about nothing: were PeekPixels ever to hand
        // back a pixmap here, the branch below would be unreachable and this test would be green
        // having asserted neither half of it.
        Assert.Null(nowhere.PeekPixels());

        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => PngEncoding.Encode(nowhere));

        Assert.Contains("FS-07 §10.2", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Encode_reads_the_surface_and_leaves_it_to_the_caller()
    {
        // Encode's parameter is documented as read and not consumed — "the caller still owns it and
        // still disposes it" — and that is a contract every call site's `using` already depends on.
        // It is also the contract nothing else here can see: every other test in this file hands
        // Encode a surface inside a `using` and never touches it again, so an Encode that disposed
        // what it was given, or that disposed the pixmap's borrowed backing store, would be
        // invisible to all of them and would double-dispose in FS-12 §10's write site instead.
        using SKSurface surface = PngRasteriser.RasterisePage(
            SpecFixtures.DeterministicEncodeDocument().Pages[0],
            FixtureDpi);

        byte[] first = PngEncoding.Encode(surface);

        // Caught by READING the handle, and read before the surface is used again. Measured, on the
        // mutation that puts a `surface.Dispose()` at the end of Encode: the second call below then
        // becomes a use-after-free inside `sk_surface_peek_pixels`, and an 0xC0000005 there aborts
        // the test host — 193 of 207 tests reported, under a "Passed!" line, with no failing test
        // named anywhere. That is the worst possible way to detect a real defect, and CONTRIBUTING.md's
        // re-run rule would send the next reader after a flake that is not one. So the ownership
        // violation is asserted one step before it can become a crash.
        Assert.NotEqual(IntPtr.Zero, surface.Handle);

        byte[] second = PngEncoding.Encode(surface);

        Assert.NotEqual(IntPtr.Zero, surface.Handle);

        // Both encodes, not just the first: an Encode that merely damaged the surface rather than
        // freeing it would come back with something other than the pinned page.
        Assert.Equal(Pinned[0].Digest, Sha256(first));
        Assert.Equal(Pinned[0].Digest, Sha256(second));

        // And the surface is still the caller's afterwards — it still hands back its own pixels,
        // and the `using` above is what disposes it.
        using SKPixmap? after = surface.PeekPixels();
        Assert.NotNull(after);
        Assert.Equal(PngGeometry.PixelWidthOf(SpecFixtures.DeterministicEncodeDocument().Pages[0], FixtureDpi), after.Width);
    }

    /// <summary>Rasterises one committed page at <see cref="FixtureDpi"/> and encodes it per §10.3.</summary>
    /// <param name="pageIndex">The 0-based page index.</param>
    /// <returns>The encoded PNG.</returns>
    private static byte[] EncodePage(int pageIndex) => EncodePage(pageIndex, FixtureDpi);

    /// <summary>Rasterises one committed page at a given resolution and encodes it per §10.3.</summary>
    /// <param name="pageIndex">The 0-based page index.</param>
    /// <param name="dpi">The resolution to rasterise at.</param>
    /// <returns>The encoded PNG.</returns>
    private static byte[] EncodePage(int pageIndex, int dpi)
    {
        using SKSurface surface = PngRasteriser.RasterisePage(
            SpecFixtures.DeterministicEncodeDocument().Pages[pageIndex],
            dpi);

        return PngEncoding.Encode(surface);
    }

    /// <summary>Puts one chunk immediately after <c>IHDR</c>, where PNG admits all four forbidden types.</summary>
    /// <param name="png">The encoded bytes.</param>
    /// <param name="chunk">A well-formed chunk from <see cref="PngChunks.Chunk"/>.</param>
    /// <returns>A new file carrying the chunk.</returns>
    private static byte[] SpliceAfterHeader(byte[] png, byte[] chunk)
    {
        // IHDR is fixed-size and always first: 8 signature bytes, then 4 length + 4 type + 13
        // payload + 4 CRC. Asserted rather than assumed, because a splice at the wrong offset would
        // corrupt the file and the control would then pass for the wrong reason.
        const int AfterIhdr = 8 + 12 + 13;

        Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(png, 12, 4));

        byte[] spliced = new byte[png.Length + chunk.Length];
        png.AsSpan(0, AfterIhdr).CopyTo(spliced);
        chunk.CopyTo(spliced.AsSpan(AfterIhdr));
        png.AsSpan(AfterIhdr).CopyTo(spliced.AsSpan(AfterIhdr + chunk.Length));

        return spliced;
    }

    /// <summary>A payload each forbidden chunk type would plausibly carry.</summary>
    /// <param name="type">The chunk type.</param>
    /// <returns>The payload bytes.</returns>
    private static byte[] PayloadFor(string type) => type switch
    {
        // tIME is seven bytes — year big-endian, then month, day, hour, minute, second. The values
        // are a fixed date rather than a clock read: FS-00 §3 R4 forbids one in engine code, and a
        // test that read the clock to prove the engine does not would be its own contradiction.
        "tIME" => [0x07, 0xE6, 0x01, 0x02, 0x03, 0x04, 0x05],

        // A keyword, a NUL, and the producer string a text chunk is exactly where somebody would
        // put. zTXt and iTXt really carry more than this — a compression method, a language tag —
        // and deliberately do not get it: the walk reads lengths, types and CRCs and never decodes a
        // payload, so a structurally complete one would test nothing extra while suggesting the
        // reader parses more than it does.
        _ => [.. "Software"u8.ToArray(), 0x00, .. "Rendlio Sheets"u8.ToArray()],
    };

    /// <summary>The same page through options that are deliberately not §10.3's.</summary>
    /// <param name="pageIndex">The 0-based page index.</param>
    /// <param name="options">The options to encode with.</param>
    /// <returns>The encoded PNG.</returns>
    private static byte[] EncodeWith(int pageIndex, SKPngEncoderOptions options)
    {
        using SKSurface surface = PngRasteriser.RasterisePage(
            SpecFixtures.DeterministicEncodeDocument().Pages[pageIndex],
            FixtureDpi);
        using SKPixmap pixels = surface.PeekPixels()
            ?? throw new InvalidOperationException("The surface's pixels cannot be read directly.");
        using SKData encoded = pixels.Encode(options)
            ?? throw new InvalidOperationException($"Skia refused an encode at ({options.FilterFlags}, {options.ZLibLevel.ToString(CultureInfo.InvariantCulture)}).");

        return encoded.ToArray();
    }

    /// <summary>The chunk types with any run of <c>IDAT</c> reduced to a single entry.</summary>
    /// <param name="types">The chunk types in file order.</param>
    /// <returns>The collapsed sequence.</returns>
    private static string[] CollapseIdat(IReadOnlyList<string> types)
    {
        List<string> collapsed = [];
        foreach (string type in types)
        {
            if (collapsed.Count > 0
                && string.Equals(type, "IDAT", StringComparison.Ordinal)
                && string.Equals(collapsed[^1], "IDAT", StringComparison.Ordinal))
            {
                continue;
            }

            collapsed.Add(type);
        }

        return [.. collapsed];
    }

    /// <summary>The file offset of the first <c>IDAT</c> chunk's payload.</summary>
    /// <param name="png">The encoded bytes.</param>
    /// <returns>The offset of the payload's first byte.</returns>
    private static int OffsetOfFirstIdatPayload(byte[] png)
    {
        int at = PngChunks.Signature.Length;
        while (at < png.Length)
        {
            int length = ReadBigEndian(png, at);
            if (string.Equals(System.Text.Encoding.ASCII.GetString(png, at + 4, 4), "IDAT", StringComparison.Ordinal))
            {
                return at + 8;
            }

            at += 12 + length;
        }

        throw new InvalidOperationException("The encoded page carries no IDAT chunk.");
    }

    private static int ReadBigEndian(byte[] bytes, int offset) =>
        System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset, 4));

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static int FirstDifference(byte[] left, byte[] right)
    {
        int shared = Math.Min(left.Length, right.Length);
        for (int index = 0; index < shared; index++)
        {
            if (left[index] != right[index])
            {
                return index;
            }
        }

        return left.Length == right.Length ? -1 : shared;
    }
}
