using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §8.1 (the fixed dates), §8.2 (the <c>/ID</c> pair and the XMP UUID) and §8.5 (no
/// randomness anywhere), read back out of a document this front produced.
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything is read from the bytes.</b> ADR-001 Addendum A §A.6 instruction 8 forbids settling
/// a question about what PdfSharp wrote by asking PdfSharp to read it, so the oracle is
/// <see cref="PdfFile"/> — a reader written from ISO 32000-1 that walks the xref itself.
/// </para>
/// <para>
/// <b>The fixture is <c>PDF/deterministic-double-run</c></b>, and it is two pages on purpose: one
/// page cannot show that §8.3's per-page pair interleaves, and a single-page document's <c>/ID</c>
/// would be just as identical if the emitter wrote the same 16 bytes by accident.
/// </para>
/// </remarks>
public class Fs07DeterminismTests
{
    /// <summary>The fixture this file is about.</summary>
    private const string Fixture = "PDF/deterministic-double-run";

    [Fact]
    public void The_pinned_instant_formats_to_the_pinned_text()
    {
        // FS-07 §8.1 states one value in two forms — an instant and the bytes DocInfo carries — and
        // PdfDates holds both. A constant nobody checks against its own formatter is two constants,
        // and the day they disagree is the day the fixture below and the caller that builds
        // PdfDocMeta stop describing the same document.
        Assert.Equal(PdfDates.DeterministicText, PdfDates.Format(PdfDates.DeterministicInstant));
        Assert.Equal("D:20000101000000Z", PdfDates.DeterministicText);
    }

    [Theory]
    [InlineData("2000-01-01T00:00:00+00:00", "D:20000101000000Z")]
    [InlineData("2000-01-01T01:00:00+01:00", "D:20000101000000Z")]
    [InlineData("1999-12-31T19:00:00-05:00", "D:20000101000000Z")]
    [InlineData("2026-09-02T17:24:05+00:00", "D:20260902172405Z")]
    public void A_date_is_written_in_UTC_with_the_Z_suffix(string instant, string expected)
    {
        // The three offset spellings of the same instant are the load-bearing rows: FS-07 §8.1 is a
        // statement about an instant, and a caller in another zone that handed over a correct
        // DateTimeOffset must not produce different bytes. The fourth row is a real timestamp, which
        // is what §8.6's non-deterministic mode hands over.
        Assert.Equal(
            expected,
            PdfDates.Format(DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void DocInfo_carries_FS_07_8_1s_date_spelling_in_both_entries()
    {
        // ADR-001 Addendum A §A.6 instruction 6 measured that PdfSharp's own date property writes
        // `D:20000101000000+00'00'` and required whoever implements §8.1 to decide rather than
        // default. The decision was to write the entries as PDF strings ourselves; this is the
        // assertion that the decision survives PdfSharp's save, which is the only thing that makes
        // it a decision rather than a hope.
        var file = new PdfFile(PdfEmission.Emit(Fixture));

        Assert.Equal(PdfDates.DeterministicText, PdfFile.LiteralString(file.Info.Body, "/CreationDate"));
        Assert.Equal(PdfDates.DeterministicText, PdfFile.LiteralString(file.Info.Body, "/ModDate"));
    }

    [Fact]
    public void Both_ID_entries_are_the_same_16_bytes_and_they_are_the_ones_handed_over()
    {
        // FS-07 §8.2's first clause, in three parts: identical to each other, the right length, and
        // the bytes the caller handed over rather than any the library invented.
        DocumentIr document = PdfEmission.Input(Fixture);
        byte[] handed = PdfEmission.DocumentIdFrom(document);

        var file = new PdfFile(PdfEmission.Emit(document));

        Assert.Equal(2, file.DocumentIds.Count);
        Assert.Equal(file.DocumentIds[0], file.DocumentIds[1]);
        Assert.Equal(PdfDocMeta.DocumentIdLength * 2, file.DocumentIds[0].Length);
        Assert.Equal(Convert.ToHexString(handed), file.DocumentIds[0]);
    }

    [Fact]
    public void An_id_whose_bytes_a_string_API_could_mangle_reaches_both_entries_and_the_UUID_intact()
    {
        // FS-07 §8.2's id is the first 16 bytes of a SHA-256, so every byte value is equally likely
        // and about a third of real ids carry at least one of NUL, LF, CR, space, `(`, `)` or `\`.
        // Those bytes cross PdfSharp's public API as a STRING: PdfSharpEmitter.DocumentIdString
        // decodes them as ISO-8859-1 for Internals.FirstDocumentID, so a library that stopped at a
        // NUL, trimmed white space, normalised a line ending or escaped a backslash would write an
        // /ID that is not the id it was handed — deterministically, and with every other assertion
        // in this file still green. The ids the rows above hand over are a digest prefix and a
        // one-bit variant of it, and neither carries any of them.
        DocumentIr document = PdfEmission.Input(Fixture);
        byte[] hostile =
        [
            0x00, 0x0A, 0x0D, 0x20, 0x28, 0x29, 0x5C, 0x5B,
            0x7F, 0x80, 0xA0, 0xC3, 0xE9, 0xFE, 0xFF, 0x01,
        ];
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { DocumentId = hostile };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        var file = new PdfFile(pdf);
        Assert.Equal(2, file.DocumentIds.Count);
        Assert.Equal(file.DocumentIds[0], file.DocumentIds[1]);
        Assert.Equal(Convert.ToHexString(hostile), file.DocumentIds[0]);

        // §8.2's other half over the same bytes, read out of the packet. The expected text is
        // written out rather than only derived, so the row states an answer of its own: octet 6's
        // 0x5C reads as 4c and octet 8's 0x7F as bf, which is the version and variant forcing.
        Assert.Equal(2, emitter.UuidsReplaced);
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);
        Assert.Equal("000a0d20-2829-4c5b-bf80-a0c3e9feff01", Uuid(hostile));
        Assert.Contains(
            "<xmpMM:DocumentID>uuid:000a0d20-2829-4c5b-bf80-a0c3e9feff01</xmpMM:DocumentID>",
            packet.Body,
            StringComparison.Ordinal);
        Assert.Contains(
            "<xmpMM:InstanceID>uuid:" + Uuid(hostile) + "</xmpMM:InstanceID>",
            packet.Body,
            StringComparison.Ordinal);

        // And the document reproduces, because a byte mangled once can be mangled from a buffer the
        // second run inherits rather than from the id.
        Assert.Equal(pdf, PdfEmission.Emit(document, meta, deterministic: true));
    }

    [Fact]
    public void A_different_document_id_yields_a_different_document()
    {
        // The negative half of §8.2, and the one that stops every assertion above from passing over
        // an emitter that ignored the id and wrote a constant. One bit is flipped in the last byte,
        // which is the smallest change the rule can carry.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);

        byte[] other = [.. meta.DocumentId];
        other[^1] ^= 0x01;

        byte[] first = PdfEmission.Emit(document, meta, deterministic: true);
        byte[] second = PdfEmission.Emit(document, meta with { DocumentId = other }, deterministic: true);

        Assert.Equal(first.Length, second.Length);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void The_XMP_ids_are_the_UUID_FS_07_8_2_derives_and_there_are_exactly_two()
    {
        // §8.2's second clause and ADR-001 Addendum A §A.4's fixup together. §A.4 requires BOTH its
        // assertions and says neither substitutes for the other: the count bounds the sweep, and the
        // unchanged length is checked inside EndDoc. The packet PdfSharp writes carries
        // xmpMM:DocumentID and xmpMM:InstanceID, and §8.2 says both are this one value.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(2, emitter.UuidsReplaced);

        var file = new PdfFile(pdf);
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);
        string expected = "uuid:" + Uuid(meta.DocumentId);

        // Read out of the packet's own bytes rather than out of the count above: the count says two
        // literals were rewritten, and this says what they now hold.
        Assert.Contains("xmpMM:DocumentID>" + expected, packet.Body, StringComparison.Ordinal);
        Assert.Contains("xmpMM:InstanceID>" + expected, packet.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_uuid_literal_in_the_file_is_inside_the_metadata_object()
    {
        // A statement about this fixture's document rather than about the rewrite: with no title,
        // the only two `uuid:` literals in the whole file are the packet's two ids, so the count of
        // two above and the two element assertions account for every literal there is. The rewrite
        // itself is anchored on the two element names and never sweeps — a `uuid:` anywhere else,
        // in DocInfo's /Title or in the packet's own dc:title, is not a candidate — and the test
        // below is the one that proves that on a document which carries such a literal.
        var file = new PdfFile(PdfEmission.Emit(Fixture));
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);

        IReadOnlyList<int> offsets = file.UuidLiteralOffsets();
        Assert.Equal(2, offsets.Count);
        Assert.All(
            offsets,
            offset => Assert.InRange(offset, packet.Offset, packet.Offset + packet.Body.Length));
    }

    [Theory]
    [InlineData("uuid:0123abcd-1234-1234-1234-0123456789ab.xlsx")]
    [InlineData("uuid: the scheme our quarterly finance identifiers use")]
    public void A_title_carrying_a_uuid_literal_keeps_it_in_DocInfo_and_in_the_packets_dc_title(string title)
    {
        // FS-07 §9 makes /Title caller-controlled — IrMeta.Title verbatim or the input filename
        // stem, and `uuid:0123abcd-...-0123456789ab.xlsx` is a legal filename on linux-x64 — and
        // PdfSharp writes it twice: DocInfo's literal string, and dc:title INSIDE the metadata
        // object, ahead of both ids. The rewrite this branch shipped before this test swept every
        // `uuid:` in that object, so both rows here came out with dc:title rewritten to the document
        // id (the second one truncated mid-word) while DocInfo kept the original: FS-07 §7 row 2's
        // DocInfo/XMP agreement broken by this front's own hand, silently. Both rows now: both
        // copies survive, they agree, and the count is two.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = title };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(2, emitter.UuidsReplaced);

        var file = new PdfFile(pdf);
        Assert.Equal(title, PdfFile.LiteralString(file.Info.Body, "/Title"));

        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);
        Assert.Equal(title, DcTitle(packet));

        string expected = "uuid:" + Uuid(meta.DocumentId);
        Assert.Contains("<xmpMM:DocumentID>" + expected + "</xmpMM:DocumentID>", packet.Body, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>" + expected + "</xmpMM:InstanceID>", packet.Body, StringComparison.Ordinal);

        // And the document with the title in it still reproduces.
        Assert.Equal(pdf, PdfEmission.Emit(document, meta, deterministic: true));
    }

    [Fact]
    public void A_title_that_spells_an_id_elements_own_text_is_refused_rather_than_guessed_at()
    {
        // PdfSharp writes the title into the packet raw (the test below measures it), so a title
        // that spells `<xmpMM:DocumentID>uuid:` puts a second copy of the anchor inside the metadata
        // object. This front cannot tell the id from the title by any rule that is not a guess, and
        // a guess that picked the title would ship a random id — so EndDoc refuses, and the message
        // names the element text and the DocInfo string that can carry it.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with
        {
            Title = "<xmpMM:DocumentID>uuid:0123abcd-1234-1234-1234-0123456789ab",
        };

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfEmission.Emit(document, meta, deterministic: true));

        Assert.Contains("'<xmpMM:DocumentID>uuid:' more than once", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("/Title", thrown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Profit & Loss")]
    [InlineData("Q3 <draft>")]
    public void PdfSharp_writes_the_title_into_the_packet_without_XML_escaping_it(string title)
    {
        // Measured, and pinned because the refusal above rests on it: an anchor in a title reaches
        // the packet byte-for-byte, so the "exactly once" check is the guard and XML escaping is
        // not. The same fact has a consequence this front does not own — a title carrying `&` or
        // `<` leaves the packet not well-formed XML, which is PdfSharp's XMP writer's defect in the
        // packet's CONTENT, ADR-001 Addendum A §A.5's criterion-1 owner's area, filed from this
        // change as RE-943 (wi-119f9c4a, [discovered:RE-689]). The day this test reds, PdfSharp has
        // started escaping, and both the refusal's comment and that follow-up can be revisited.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = title };

        var file = new PdfFile(PdfEmission.Emit(document, meta, deterministic: true));
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);

        Assert.Equal(title, PdfFile.LiteralString(file.Info.Body, "/Title"));
        Assert.Equal(title, DcTitle(packet));
    }

    [Fact]
    public void The_XMP_UUID_forces_the_RFC_4122_version_and_variant_bits()
    {
        // FS-07 OPEN-15: §8.2 says "with RFC 4122 version/variant bits forced" and does not name the
        // version, so the value in force is derived and PdfDocumentId.Uuid's remarks carry the
        // derivation. What is not open is that the bits are forced at all, and this is the pair of
        // inputs that shows it: all-zero and all-ones document ids differ in every bit except the
        // six the rule pins, so the version nibble and the variant's two bits are the only positions
        // both answers can agree on.
        Assert.Equal("00000000-0000-4000-8000-000000000000", Uuid(new byte[16]));
        Assert.Equal("ffffffff-ffff-4fff-bfff-ffffffffffff", Uuid(Enumerable.Repeat((byte)0xFF, 16).ToArray()));
    }

    [Fact]
    public void The_XMP_UUID_keeps_the_bytes_in_file_order()
    {
        // Guid's binary constructor reads its first three fields in the host's endianness, so
        // `new Guid(bytes).ToString()` reverses octets 0-3, 4-5 and 6-7 on a little-endian machine.
        // That would still be deterministic and still be a valid UUID, and it would silently
        // disagree with the /ID array's hex over the same 16 bytes — which §8.2 makes the same id.
        // This is the assertion that the two spellings describe one value.
        byte[] id = [0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF, 0x10, 0x32, 0x54, 0x76, 0x98, 0xBA, 0xDC, 0xFE];

        Assert.Equal("01234567-89ab-4def-9032-547698badcfe", Uuid(id));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(17)]
    [InlineData(32)]
    public void A_document_id_of_the_wrong_length_is_refused(int length)
    {
        // The length is the invariant every consumer reads a fixed number of bytes out of, and
        // PdfDocMeta refuses it on construction. This is the second gate, on the derivation itself,
        // because a span reaching it short would produce a UUID of the wrong size and the §A.4
        // rewrite's length assertion would then fire from a long way away.
        Assert.Throws<ArgumentException>(() => Uuid(new byte[length]));
    }

    [Fact]
    public void Two_emissions_of_one_document_in_one_process_are_byte_identical()
    {
        // FS-07 §8.5's "no randomness anywhere", stated the way it fails: the two random uuids
        // ADR-001 Addendum A arm 1 found are the only thing that ever moved, and §A.4's fixup is
        // what removes them. The whole-tree version of this is Fs07DoubleRunGateTests; this one is
        // here so that a §8.5 regression names §8.5.
        Assert.Equal(PdfEmission.Emit(Fixture), PdfEmission.Emit(Fixture));
    }

    [Fact]
    public void The_content_streams_are_the_ones_FS_07_4_writes_for_this_input()
    {
        // The tie between this document and PDF/clip-nesting's golden: the bytes inside the page
        // streams are PdfContentWriter's, deflated by FS-07 §8.4's Flate and nothing else. Checked
        // by inflating the streams back with the runtime's decoder — a decoder this repository did
        // not write, which is FlateEncoderTests' standing pattern — and comparing against the
        // operator text the same writer produces for the same page.
        DocumentIr document = PdfEmission.Input(Fixture);
        var file = new PdfFile(PdfEmission.Emit(document));

        var streams = file.Objects.Where(o => o.HasStream && o.Type is null).ToList();
        Assert.Equal(document.Pages.Count, streams.Count);

        for (int page = 0; page < document.Pages.Count; page++)
        {
            Assert.Equal("FlateDecode", streams[page].Name("/Filter"));

            string expected = OperatorTextFor(document, document.Pages[page]);
            Assert.Equal(expected, PdfStreams.InflateToText(PdfStreams.StreamBytes(file, streams[page])));
        }
    }

    /// <summary>The operator text FS-07 §4 writes for one page, built by the writer that owns it.</summary>
    /// <param name="document">The document the page belongs to, for FS-07 §5's table.</param>
    /// <param name="page">The page.</param>
    /// <returns>The content stream text.</returns>
    private static string OperatorTextFor(DocumentIr document, IrPage page)
    {
        // The document's own table, collected the way PdfSharpEmitter's constructor collects it, so
        // both sides of the comparison name a translucent op's state the same way. This fixture
        // paints nothing translucent, so the table is empty here and no `gs` is written; the
        // fixture that reaches the alpha route through a whole document is PDF/alpha-extgstate, in
        // Fs07DoubleRunGateTests' golden theory.
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));
        emitter.BeginPage(page.WidthPt, page.HeightPt);
        foreach (IrOp op in page.Ops)
        {
            switch (op)
            {
                case IrSaveOp:
                    emitter.Save();
                    break;
                case IrRestoreOp:
                    emitter.Restore();
                    break;
                case IrClipRectOp clip:
                    emitter.ClipRect(clip.Rect);
                    break;
                case IrFillRectOp fill:
                    emitter.FillRect(fill.Rect, fill.Rgba);
                    break;
                default:
                    throw new InvalidOperationException(
                        $"{Fixture} carries a '{op.Op}' op, which neither this helper nor "
                        + "PdfContentWriter emits — the fixture has grown past what its owner can "
                        + "draw, and the rows that draw the rest are named siblings.");
            }
        }

        emitter.EndPage();
        return emitter.SinglePage();
    }

    /// <summary>The derivation under test, so a signature change lands in one place here.</summary>
    /// <param name="documentId">The 16 bytes.</param>
    /// <returns>The UUID text.</returns>
    private static string Uuid(byte[] documentId) => PdfDocumentId.Uuid(documentId);

    /// <summary>
    /// The packet's <c>dc:title</c>: the bytes between the <c>x-default</c> alternative's tags, as
    /// written. Not parsed as XML, because PdfSharp writes the title into the packet raw — see
    /// <see cref="PdfSharp_writes_the_title_into_the_packet_without_XML_escaping_it"/> — and a
    /// parser would refuse exactly the titles that test exists for.
    /// </summary>
    /// <param name="packet">The metadata object.</param>
    /// <returns>The title's bytes, ISO-8859-1 decoded like the rest of the file.</returns>
    private static string DcTitle(PdfObject packet)
    {
        Match match = Regex.Match(
            packet.Body,
            @"<dc:title>\s*<rdf:Alt>\s*<rdf:li xml:lang=""x-default"">(.*?)</rdf:li>",
            RegexOptions.Singleline);

        Assert.True(match.Success, "the packet carries no dc:title alternative: " + packet.Body);
        return match.Groups[1].Value;
    }
}
