using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfSharpEmitter.EmbedFont"/> and <see cref="PdfSharpEmitter.TextRun"/> on a produced
/// document: FS-07 §4's six font objects, in FS-07 §8.3's Fonts slot, with the values
/// <see cref="PdfEmbeddedFont"/> derives written where §4 puts them; the page <c>/Font</c> resources
/// the <c>TextRun</c> row names; and the FS-07 §1 lifecycle the two members refuse to leave.
/// </summary>
/// <remarks>
/// <para>
/// Read off the bytes with <see cref="PdfFile"/> and <see cref="PdfFontObjects"/>, never through
/// PdfSharp (ADR-001 Addendum A §A.6 instruction 8). The fonts are <see cref="SpecFixtures.PayloadFor"/>'s
/// stand-ins — a four-byte "font file" and two glyphs — because what is under test here is where
/// the emitter puts each value, not the values themselves: those are <see cref="PdfEmbeddedFontTests"/>'
/// subject over synthetic inputs and <see cref="MinTextFixtureTests"/>' over a real FS-06 subset.
/// </para>
/// <para>
/// The Fonts slot's position is asserted here rather than in <see cref="Fs07ObjectOrderTests"/>,
/// whose fixture declares no font: a document with none gets no font object, so that suite can
/// only assert the slot is <em>absent</em>. This one plays a document with two, so it can assert
/// where they land.
/// </para>
/// </remarks>
public sealed class PdfSharpEmitterFontTests
{
    private const uint Black = 0x000000FFu;

    private static readonly IrFont Synthetic = new(0, "Synthetic", 400, false, new string('a', 64));

    /// <summary>A second face with a space in its family and the italic bit set — the two facts <see cref="PdfEmbeddedFont"/> reads off the record.</summary>
    private static readonly IrFont OtherItalic = new(1, "Other Face", 700, true, new string('b', 64));

    [Fact]
    public void Each_fonts_six_objects_are_consecutive_in_fonts_order_and_sit_between_the_catalog_and_the_first_page()
    {
        // FS-07 §8.3: fonts in fonts[] order, each one's descriptor, font file, CIDSet and ToUnicode
        // adjacent — inside the Fonts slot, which is after the catalog and before any page. Two
        // fonts, so "in fonts[] order" is a statement about two blocks and not one.
        DocumentIr document = Document([Synthetic, OtherItalic], [Run(0, 1, 10, 20), Run(1, 2, 10, 40)]);
        var file = new PdfFile(PdfEmission.Emit(document));

        IReadOnlyList<PdfObject> type0s = PdfFontObjects.Type0Fonts(file);
        Assert.Equal(2, type0s.Count);
        Assert.Equal("SUBSEA+Synthetic", PdfFontObjects.NameValue(type0s[0], "/BaseFont"));
        Assert.Equal("SUBSEB+Other#20Face", PdfFontObjects.NameValue(type0s[1], "/BaseFont"));

        int firstPage = file.Objects.Where(static candidate => string.Equals(candidate.Type, "Page", StringComparison.Ordinal)).Min(static page => page.Number);
        int previousLast = file.Catalog.Number;
        foreach (PdfObject type0 in type0s)
        {
            PdfObject cidFont = PdfFontObjects.Descendant(file, type0);
            PdfObject descriptor = PdfFontObjects.Referenced(file, cidFont, "/FontDescriptor");
            PdfObject fontProgram = PdfFontObjects.Referenced(file, descriptor, "/FontFile2");
            PdfObject cidSet = PdfFontObjects.Referenced(file, descriptor, "/CIDSet");
            PdfObject toUnicode = PdfFontObjects.Referenced(file, type0, "/ToUnicode");

            int first = type0.Number;
            Assert.Equal(
                [first, first + 1, first + 2, first + 3, first + 4, first + 5],
                new[] { type0.Number, cidFont.Number, descriptor.Number, fontProgram.Number, cidSet.Number, toUnicode.Number });

            Assert.True(first > previousLast, FormattableString.Invariant($"font block at {first} does not follow object {previousLast}"));
            Assert.True(first + 5 < firstPage, FormattableString.Invariant($"font block {first}..{first + 5} is not before the first page object {firstPage}"));
            previousLast = first + 5;
        }
    }

    [Fact]
    public void A_font_drawn_only_on_the_second_page_is_embedded_ahead_of_the_first_page()
    {
        // FS-07 §1: every fonts[] entry is embedded before any page, so a font first used on page 2
        // still sits in the Fonts slot, ahead of page 1's object — which is where a font embedded
        // "when first needed" would not be.
        DocumentIr document = Document([Synthetic, OtherItalic], [Run(0, 1, 10, 20)], [Run(1, 2, 10, 20)]);
        var file = new PdfFile(PdfEmission.Emit(document));

        IReadOnlyList<PdfObject> type0s = PdfFontObjects.Type0Fonts(file);
        Assert.Equal(2, type0s.Count);

        int firstPage = file.Objects.Where(static candidate => string.Equals(candidate.Type, "Page", StringComparison.Ordinal)).Min(static page => page.Number);
        Assert.True(type0s[1].Number + 5 < firstPage);
        Assert.Equal("SUBSEB+Other#20Face", PdfFontObjects.NameValue(type0s[1], "/BaseFont"));
    }

    [Fact]
    public void A_font_no_run_draws_with_is_absent_from_the_produced_file()
    {
        // The emitter embeds every fonts[] entry (FS-07 §1), but a font no page's /Font names is
        // unreachable from the trailer, and PdfSharp's save removes unreachable objects — its
        // cross-reference table is compacted on the way out. FS-08 §3 makes fonts[] "a font actually
        // used by at least one IrTextOp", so a valid document never reaches this; it is pinned so
        // that the produced file's answer to an invalid one is a known one and not a surprise.
        DocumentIr document = Document([Synthetic, OtherItalic], [Run(0, 1, 10, 20)]);
        var file = new PdfFile(PdfEmission.Emit(document));

        PdfObject type0 = PdfFontObjects.Type0(file);
        Assert.Equal("SUBSEA+Synthetic", PdfFontObjects.NameValue(type0, "/BaseFont"));
        Assert.DoesNotContain(file.Objects, static candidate => candidate.Body.Contains("SUBSEB", StringComparison.Ordinal));
    }

    [Fact]
    public void The_Type0_dictionary_is_Identity_H_over_its_CIDFont_with_the_ToUnicode_and_the_composed_name()
    {
        var file = new PdfFile(PdfEmission.Emit(Document([Synthetic], [Run(0, 1, 10, 20)])));
        PdfObject type0 = PdfFontObjects.Type0(file);

        Assert.Equal("Font", type0.Type);
        Assert.Equal("Identity-H", PdfFontObjects.NameValue(type0, "/Encoding"));
        Assert.Equal("SUBSEA+Synthetic", PdfFontObjects.NameValue(type0, "/BaseFont"));

        PdfObject cidFont = PdfFontObjects.Descendant(file, type0);
        Assert.Equal("CIDFontType2", cidFont.Name("/Subtype"));

        PdfObject toUnicode = PdfFontObjects.Referenced(file, type0, "/ToUnicode");
        Assert.True(toUnicode.HasStream, "the ToUnicode object carries no stream");
    }

    [Fact]
    public void The_CIDFont_carries_the_Identity_system_info_the_W_array_as_the_derived_literal_and_CIDToGIDMap_Identity()
    {
        var file = new PdfFile(PdfEmission.Emit(Document([OtherItalic], [Run(1, 2, 10, 20)])));
        PdfObject cidFont = PdfFontObjects.Descendant(file, PdfFontObjects.Type0(file));

        Assert.Equal("Font", cidFont.Type);
        Assert.Equal("SUBSEB+Other#20Face", PdfFontObjects.NameValue(cidFont, "/BaseFont"));
        Assert.Matches(@"/Registry\s*\(Adobe\)", cidFont.Body);
        Assert.Matches(@"/Ordering\s*\(Identity\)", cidFont.Body);
        Assert.Matches(@"/Supplement\s+0\b", cidFont.Body);
        Assert.Equal("Identity", cidFont.Name("/CIDToGIDMap"));

        // The /W spelling is PdfEmbeddedFont's, verbatim — FS-07 §4 item 2 reads nominalAdvance off
        // the number written, so the number written has to be the one that type computed. The
        // stand-in's em is 1001, so both entries are quotients that round, not integers that
        // would agree under any spelling.
        PdfEmbeddedFont derived = Embedded(OtherItalic);
        Assert.Equal(derived.WidthsArray(), PdfFontObjects.ArrayText(cidFont, "/W"));
        Assert.Equal("[0 [400.5994] 2 [500.4995]]", derived.WidthsArray());
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(1, 4 | 64)]
    public void The_descriptor_carries_the_flags_the_two_stream_references_and_the_fallback_metrics(int fontId, int flags)
    {
        // Flags: symbolic always, italic from the IR record (FS-07 §4). The six metrics are FS-07
        // OPEN-16's documented fallback — zero, because FS-06 §11.6's handoff carries none of them
        // and reading them out of the subset would be the second sfnt reader FS-07 §1 forecloses.
        IrFont font = fontId == 0 ? Synthetic : OtherItalic;
        var file = new PdfFile(PdfEmission.Emit(Document([Synthetic, OtherItalic], [Run(0, 1, 10, 20), Run(1, 2, 10, 40)])));
        PdfObject type0 = PdfFontObjects.Type0Fonts(file)[fontId];
        PdfObject descriptor = PdfFontObjects.Referenced(file, PdfFontObjects.Descendant(file, type0), "/FontDescriptor");

        Assert.Equal("FontDescriptor", descriptor.Type);
        Assert.Equal(Embedded(font).BaseFontName, PdfFontObjects.NameValue(descriptor, "/FontName"));
        Assert.Equal(flags, PdfFontObjects.Integer(descriptor, "/Flags"));
        Assert.Equal("[0 0 0 0]", PdfFontObjects.ArrayText(descriptor, "/FontBBox"));
        foreach (string metric in new[] { "/ItalicAngle", "/Ascent", "/Descent", "/CapHeight", "/StemV" })
        {
            Assert.Equal(PdfEmbeddedFont.FallbackMetric, PdfFontObjects.Integer(descriptor, metric));
        }

        Assert.True(PdfFontObjects.Referenced(file, descriptor, "/FontFile2").HasStream);
        Assert.True(PdfFontObjects.Referenced(file, descriptor, "/CIDSet").HasStream);
    }

    [Fact]
    public void The_FontFile2_stream_is_the_handoffs_bytes_deflated_through_the_seam_at_their_own_Length1()
    {
        // ADR-001 Addendum A §A.6 instruction 2: the bytes verbatim, /Length1 their length; §A.6
        // instruction 7: deflated by us and declared by us.
        var file = new PdfFile(PdfEmission.Emit(Document([Synthetic], [Run(0, 1, 10, 20)])));
        PdfObject descriptor = PdfFontObjects.Referenced(file, PdfFontObjects.Descendant(file, PdfFontObjects.Type0(file)), "/FontDescriptor");
        PdfObject fontProgram = PdfFontObjects.Referenced(file, descriptor, "/FontFile2");

        byte[] handed = SpecFixtures.PayloadFor(0).SubsetBytes.ToArray();
        Assert.Equal(handed, PdfFontObjects.Inflated(file, fontProgram));
        Assert.Equal(handed.Length, PdfFontObjects.Integer(fontProgram, "/Length1"));
    }

    [Fact]
    public void The_CIDSet_and_ToUnicode_streams_inflate_to_the_derived_bits_and_program()
    {
        var file = new PdfFile(PdfEmission.Emit(Document([Synthetic], [Run(0, 1, 10, 20)])));
        PdfObject type0 = PdfFontObjects.Type0(file);
        PdfObject descriptor = PdfFontObjects.Referenced(file, PdfFontObjects.Descendant(file, type0), "/FontDescriptor");
        PdfEmbeddedFont derived = Embedded(Synthetic);

        Assert.Equal(derived.CidSet(), PdfFontObjects.Inflated(file, PdfFontObjects.Referenced(file, descriptor, "/CIDSet")));
        Assert.Equal(
            derived.ToUnicodeCMap(),
            Encoding.ASCII.GetString(PdfFontObjects.Inflated(file, PdfFontObjects.Referenced(file, type0, "/ToUnicode"))));
    }

    [Fact]
    public void A_page_names_the_fonts_it_drew_with_as_F_id_in_first_use_order_and_a_page_without_text_names_none()
    {
        // FS-07 §4's /F<id>. Page 1 draws with font 1, then font 0, then font 1 again: two entries,
        // F1 before F0, and no third. Page 2 draws no text and carries no /Font at all — which is
        // what keeps every no-text fixture's committed digest where the document layer left it.
        DocumentIr document = Document(
            [Synthetic, OtherItalic],
            [Run(1, 2, 10, 20), Run(0, 1, 10, 40), Run(1, 2, 10, 60)],
            [new IrFillRectOp(new IrRect(0, 0, 216, 144), 0xFFFFFFFFu)]);
        var file = new PdfFile(PdfEmission.Emit(document));
        IReadOnlyList<PdfObject> type0s = PdfFontObjects.Type0Fonts(file);
        PdfObject[] pages = [.. file.Objects.Where(static candidate => string.Equals(candidate.Type, "Page", StringComparison.Ordinal))];
        Assert.Equal(2, pages.Length);

        string first = ResourcesOf(file, pages[0]);
        Match fonts = Regex.Match(first, @"/Font\s*<<(?<entries>.*?)>>", RegexOptions.Singleline);
        Assert.True(fonts.Success, "page 1 names no /Font resource: " + first);
        MatchCollection entries = Regex.Matches(fonts.Groups["entries"].Value, @"/(F\d+)\s+(\d+)\s+0\s+R");
        Assert.Equal(
            [("F1", type0s[1].Number), ("F0", type0s[0].Number)],
            entries.Select(static entry => (entry.Groups[1].Value, int.Parse(entry.Groups[2].Value, CultureInfo.InvariantCulture))).ToArray());

        Assert.DoesNotContain("/Font", ResourcesOf(file, pages[1]), StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_pages_content_stream_is_the_writers_own_text_for_the_same_runs()
    {
        // The route from the seam to PdfContentWriter.TextRun, read out of the produced document
        // and compared with the operator text the same writer produces through the test harness —
        // so the emitter added nothing of its own around the row (FS-07 §4 is one table).
        DocumentIr document = Document([Synthetic, OtherItalic], [Run(1, 2, 10, 20), Run(0, 1, 12.5, 40)]);
        IReadOnlyDictionary<int, PdfFontPayload> payloads = SpecFixtures.PayloadsFor(document);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);

        var file = new PdfFile(PdfEmission.Emit(document, meta, deterministic: true, payloads));
        PdfObject page = Assert.Single(file.Objects, static candidate => string.Equals(candidate.Type, "Page", StringComparison.Ordinal));
        PdfObject stream = PdfFontObjects.Referenced(file, page, "/Contents");

        using var harness = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));
        IrPlayback.Play(document, harness, meta, PdfProfile.Pdf17, payloads);

        string text = PdfStreams.InflateToText(PdfStreams.StreamBytes(file, stream));
        Assert.Equal(harness.SinglePage(), text);
        Assert.Contains("/F1 10 Tf", text, StringComparison.Ordinal);
        Assert.Contains("/F0 10 Tf", text, StringComparison.Ordinal);
        Assert.Contains("[<0002>] TJ", text, StringComparison.Ordinal);
        Assert.Contains("[<0001>] TJ", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_emissions_of_a_text_document_are_byte_identical_and_reproduce_under_a_hostile_culture()
    {
        // FS-07 §8 over the font objects: the /W literal, the descriptor integers and the CMap are
        // all numbers this front spells, and every one of them has to come out the same on a host
        // whose culture writes a decimal comma.
        DocumentIr document = Document([Synthetic, OtherItalic], [Run(0, 1, 10, 20), Run(1, 2, 10.25, 40)]);
        byte[] expected = PdfEmission.Emit(document);

        Assert.Equal(expected, PdfEmission.Emit(document));
        HostileCulture.Run(() => Assert.Equal(expected, PdfEmission.Emit(document)));
    }

    [Fact]
    public void EmbedFont_before_BeginDoc_is_refused()
    {
        using var emitter = new PdfSharpEmitter(Lifecycle());

        Assert.Throws<InvalidOperationException>(() => Embed(emitter, Synthetic));
    }

    [Fact]
    public void EmbedFont_after_BeginPage_is_refused()
    {
        // FS-07 §1: every font before any page — that is what puts the six objects in §8.3's Fonts
        // slot, ahead of every page object. A font embedded later would land after a page.
        using var emitter = new PdfSharpEmitter(Lifecycle());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => Embed(emitter, Synthetic));

        Assert.Contains("BeginPage", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_EmbedFont_for_the_same_id_is_refused()
    {
        using var emitter = new PdfSharpEmitter(Lifecycle());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        Embed(emitter, Synthetic);

        Assert.Throws<InvalidOperationException>(() => Embed(emitter, Synthetic));
    }

    [Fact]
    public void A_TextRun_naming_a_font_no_EmbedFont_embedded_is_refused_not_drawn()
    {
        using var emitter = new PdfSharpEmitter(Lifecycle());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => emitter.TextRun(Run(0, 1, 10, 20)));

        Assert.Contains("EmbedFont", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_null_font_record_is_refused_by_name()
    {
        using var emitter = new PdfSharpEmitter(Lifecycle());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        PdfFontPayload payload = SpecFixtures.PayloadFor(0);

        ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => emitter.EmbedFont(
            null!, payload.SubsetBytes, payload.SubsetTag, payload.UsedGids, payload.GidToUnicode, payload.GidToAdvance, payload.UnitsPerEm, payload.GlyphCount,
                                                                                                                                                               SyntheticStyle.None));

        Assert.Equal("font", failure.ParamName);
    }

    [Fact]
    public void A_malformed_handoff_is_refused_before_the_font_is_registered()
    {
        // The derivation runs before any object exists, so a refused handoff leaves nothing behind:
        // the same id can be embedded correctly afterwards, which a half-registered font would
        // refuse as a duplicate.
        using var emitter = new PdfSharpEmitter(Lifecycle());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        PdfFontPayload payload = SpecFixtures.PayloadFor(0);

        ArgumentException failure = Assert.Throws<ArgumentException>(() => emitter.EmbedFont(
            Synthetic, payload.SubsetBytes, "bad", payload.UsedGids, payload.GidToUnicode, payload.GidToAdvance, payload.UnitsPerEm, payload.GlyphCount,
                                                                                                                                                       SyntheticStyle.None));
        Assert.Equal("subsetTag", failure.ParamName);

        Embed(emitter, Synthetic);
        emitter.BeginPage(216, 144);
        emitter.TextRun(Run(0, 1, 10, 20));
        emitter.EndPage();

        var file = new PdfFile(emitter.EndDoc());
        Assert.Single(PdfFontObjects.Type0Fonts(file));
    }

    /// <summary>The page's resource dictionary text — direct in the page object, or the object it references.</summary>
    private static string ResourcesOf(PdfFile file, PdfObject page)
    {
        Match indirect = Regex.Match(page.Body, @"/Resources\s+(\d+)\s+0\s+R\b", RegexOptions.None);
        return indirect.Success
            ? file.Object(int.Parse(indirect.Groups[1].Value, CultureInfo.InvariantCulture)).Body
            : page.Body;
    }

    /// <summary>Embeds one font through the stand-in payload for its id.</summary>
    private static void Embed(PdfSharpEmitter emitter, IrFont font)
    {
        PdfFontPayload payload = SpecFixtures.PayloadFor(font.Id);
        emitter.EmbedFont(font, payload.SubsetBytes, payload.SubsetTag, payload.UsedGids, payload.GidToUnicode, payload.GidToAdvance, payload.UnitsPerEm, payload.GlyphCount,
                                                                                                                                                                            SyntheticStyle.None);
    }

    /// <summary>What FS-07 §4 derives from one stand-in handoff — the values the produced objects are compared against.</summary>
    private static PdfEmbeddedFont Embedded(IrFont font)
    {
        PdfFontPayload payload = SpecFixtures.PayloadFor(font.Id);
        return new PdfEmbeddedFont(font, payload.SubsetBytes, payload.SubsetTag, payload.UsedGids, payload.GidToUnicode, payload.GidToAdvance, payload.UnitsPerEm, payload.GlyphCount,
                                                                                                                                                                                     SyntheticStyle.None);
    }

    /// <summary>A one-glyph run at 10 pt whose IR advance is the stand-in font's own, so its <c>TJ</c> array carries no adjustment.</summary>
    private static IrTextOp Run(int fontId, ushort gid, double x, double y) =>
        new(fontId, 10.0, Black, x, y, IrTextDirection.Ltr, "x", [new IrGlyph(gid, 5.0, 0.0, 0.0)]);

    /// <summary>A document over the given fonts, one 216 × 144 pt page per op list.</summary>
    private static DocumentIr Document(IReadOnlyList<IrFont> fonts, params IReadOnlyList<IrOp>[] pages) =>
        new(
            "1.0",
            new IrMeta("0.0.0", MinTextFixture.EmptySha256, Deterministic: true, "Fonts"),
            fonts,
            [],
            [.. pages.Select(static ops => new IrPage(216.0, 144.0, ops))]);

    /// <summary>
    /// The document the lifecycle tests construct their emitter over: the two synthetic faces and
    /// no page, so FS-07 §5's table is empty and nothing about those tests' subject depends on it.
    /// </summary>
    /// <returns>The display list.</returns>
    private static DocumentIr Lifecycle() => Document([Synthetic, OtherItalic]);

    /// <summary>Metadata for the lifecycle tests, whose subject is not the metadata.</summary>
    private static PdfDocMeta Meta() => new(
        "Fonts",
        PdfEmission.Producer,
        PdfEmission.Creator,
        PdfDates.DeterministicInstant,
        PdfDates.DeterministicInstant,
        new byte[PdfDocMeta.DocumentIdLength]);
}
