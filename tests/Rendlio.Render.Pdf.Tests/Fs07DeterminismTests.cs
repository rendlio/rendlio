using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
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

    /// <summary>The packet's title element, as PdfSharp namespaces it.</summary>
    private static readonly XName DcTitle = XName.Get("title", "http://purl.org/dc/elements/1.1/");

    /// <summary>The element PdfSharp echoes DocInfo's <c>/Creator</c> into.</summary>
    private static readonly XName XmpCreatorTool =
        XName.Get("CreatorTool", "http://ns.adobe.com/xap/1.0/");

    /// <summary>FS-07 §8.2's first id.</summary>
    private static readonly XName XmpMmDocumentId =
        XName.Get("DocumentID", "http://ns.adobe.com/xap/1.0/mm/");

    /// <summary>Its second, which §8.2 makes the same value.</summary>
    private static readonly XName XmpMmInstanceId =
        XName.Get("InstanceID", "http://ns.adobe.com/xap/1.0/mm/");

    /// <summary>
    /// Titles <c>BeginDoc</c> refuses, for the two different reasons FS-07 §7 gives.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The two reasons are not the same claim, and these rows are one of each.</b> A bell has no
    /// spelling in a packet at all — XML 1.0 §2.2 excludes it from <c>Char</c>, so
    /// <c>&amp;#x7;</c> is refused by the parser as surely as a raw one is. A carriage return is
    /// admitted by §2.2 and refused here by <em>choice</em>: §2.11 normalises a literal one away on
    /// the read, and <see cref="XmpPacket.EscapeText"/> emits no <c>&amp;#xD;</c> to write instead.
    /// FS-07 OPEN-16 is where that choice is open, and
    /// <see cref="XmpPacketTests.A_carriage_return_is_refused_by_choice_and_a_bell_by_impossibility"/>
    /// is the measurement both halves rest on.
    /// </para>
    /// <para>
    /// Built from code points rather than written as escapes in a string literal: none of these
    /// characters has a printable form, and a literal of one in a source file is a byte an editor,
    /// a diff or a format gate is free to mangle. The names say which is which.
    /// </para>
    /// <para>
    /// <b>The unpaired-surrogate case cannot be a row here</b>, and that is measured rather than
    /// preferred: xUnit serialises theory data to identify a test case, and the round trip replaces
    /// a lone surrogate with U+FFFD — which XML admits, so the row arrived at the emitter as a
    /// title that is legal and was rightly not refused.
    /// <see cref="An_unpaired_surrogate_in_a_title_is_refused"/> builds the string in its own body
    /// for that reason.
    /// </para>
    /// </remarks>
    public static TheoryData<string> TitlesTheEmitterRefuses
    {
        get
        {
            const char CarriageReturn = (char)0x0D;
            const char Bell = (char)0x07;

            return
            [
                CarriageReturn.ToString(),
                "Q3" + CarriageReturn + " report",
                "alarm " + Bell,
            ];
        }
    }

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
        Assert.Equal(title, PacketValue(file, DcTitle));

        string expected = "uuid:" + Uuid(meta.DocumentId);
        Assert.Contains("<xmpMM:DocumentID>" + expected + "</xmpMM:DocumentID>", packet.Body, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>" + expected + "</xmpMM:InstanceID>", packet.Body, StringComparison.Ordinal);

        // And the document with the title in it still reproduces.
        Assert.Equal(pdf, PdfEmission.Emit(document, meta, deterministic: true));
    }

    [Fact]
    public void A_title_that_spells_an_id_elements_own_text_is_escaped_rather_than_refused()
    {
        // Until RE-943 this document was REFUSED, and the refusal was right at the time: PdfSharp
        // wrote the title into the packet raw, so a title spelling `<xmpMM:DocumentID>uuid:` put a
        // second copy of §A.4's anchor inside the metadata object, and nothing but a guess could
        // have told the id from the title. The packet is now escaped before the ids are rewritten
        // (PdfSharpEmitter.EndDoc says why in that order), so the title reaches the packet as
        // `&lt;xmpMM:DocumentID&gt;uuid:`, which is not an anchor — the count is two because the
        // packet holds two id elements, and this front no longer declines a document over the
        // spelling of its title. Re-measured here rather than assumed.
        //
        // The refusal itself is unchanged and still reachable: PdfBytesTests reds it over a packet
        // that repeats an anchor for any other reason, which is what its own rows are for.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with
        {
            Title = "<xmpMM:DocumentID>uuid:0123abcd-1234-1234-1234-0123456789ab",
        };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(1, emitter.XmpStringsEscaped);
        Assert.Equal(2, emitter.UuidsReplaced);

        var file = new PdfFile(pdf);
        Assert.Equal(meta.Title, PdfFile.LiteralString(file.Info.Body, "/Title"));
        Assert.Equal(meta.Title, PacketValue(file, DcTitle));

        // The ids are PdfSharp's own two elements and hold the derived UUID; the title's copy is
        // inert text beside them.
        string uuid = "uuid:" + Uuid(meta.DocumentId);
        Assert.Equal(uuid, PacketValue(file, XmpMmDocumentId));
        Assert.Equal(uuid, PacketValue(file, XmpMmInstanceId));
        Assert.Equal(pdf, PdfEmission.Emit(document, meta, deterministic: true));
    }

    [Theory]
    [InlineData("Profit & Loss")]
    [InlineData("Q3 <draft>")]
    [InlineData("A & B < C > D")]
    [InlineData("</rdf:li></rdf:Alt></dc:title>")]
    public void A_title_carrying_XML_metacharacters_leaves_the_packet_well_formed(string title)
    {
        // FS-07 §7 row 1 makes the packet a required artefact and row 2 makes it agree with DocInfo,
        // and PdfSharp 6.2 writes every DocInfo string into it RAW — `&`, `<` and `>` byte for byte
        // — so before RE-943 a title as ordinary as `Profit & Loss.xlsx`'s stem left the packet not
        // well-formed XML: an XMP consumer's parse failed on it, and ISO 19005-2 §6.6.2 would have
        // failed a PDF/A-2b file for it. XmpPacket escapes the echoes after the save; this is the
        // row that says the result parses and still says the same thing DocInfo does.
        //
        // XmpStringsEscaped == 1 is the measurement of PdfSharp's raw write, taken on every run
        // rather than recorded once: this front escapes only what it found raw and refuses a packet
        // holding neither form, so the day PdfSharp starts escaping this reads 0 and everything
        // below still holds.
        //
        // The fourth row is a title that spells its own closing tag, which is why the escape is
        // anchored on the element's OPENING text and verified against the string handed to DocInfo:
        // a reader that searched for `</rdf:li>` would have measured this value as empty. The fifth
        // is UTF-8 beside the escape, so the length arithmetic is exercised over multi-byte text.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = title };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(1, emitter.XmpStringsEscaped);

        var file = new PdfFile(pdf);

        // DocInfo carries the title as handed over, and the packet decodes back to the same string —
        // which is FS-07 §7 row 2's Title, from both ends.
        Assert.Equal(title, PdfFile.LiteralString(file.Info.Body, "/Title"));
        Assert.Equal(title, PacketValue(file, DcTitle));

        // And the escape did not disturb what the rest of the packet says.
        Assert.Equal(PdfEmission.Creator, PacketValue(file, XmpCreatorTool));
        Assert.Equal(2, emitter.UuidsReplaced);
        Assert.Equal(pdf, PdfEmission.Emit(document, meta, deterministic: true));
    }

    [Fact]
    public void A_creator_carrying_XML_metacharacters_is_escaped_too()
    {
        // FS-07 §9 fixes Creator to `Rendlio Sheets`, so this cannot arrive from the engine — but
        // PdfDocMeta is public, PdfSharp echoes /Creator into xmp:CreatorTool with the same raw
        // write, and the echo's element text is exact, so escaping it costs one row of XmpPacket's
        // table. This is that row, and it is also what exercises the ordered walk over more than
        // one echo: the title is escaped first and the cursor is past it before CreatorTool's
        // anchor is looked for.
        const string Creator = "Acme & Co <ltd>";
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with
        {
            Title = "Q3 & Q4",
            Creator = Creator,
        };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(2, emitter.XmpStringsEscaped);

        var file = new PdfFile(pdf);
        Assert.Equal(Creator, PdfFile.LiteralString(file.Info.Body, "/Creator"));
        Assert.Equal(Creator, PacketValue(file, XmpCreatorTool));
        Assert.Equal("Q3 & Q4", PacketValue(file, DcTitle));
    }

    [Fact]
    public void A_title_carrying_none_of_the_three_characters_leaves_the_packet_exactly_as_PdfSharp_wrote_it()
    {
        // The other half of the correction, and the reason every committed digest in this front is
        // unaffected by it existing: nothing is rewritten when nothing needs rewriting, so the
        // bytes of a document whose strings carry none of `&`, `<` and `>` are the bytes PdfSharp
        // saved. Without this row the escape could have been re-normalising every packet — moving
        // every digest — and the theory above would look the same.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = "Quarterly report" };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(0, emitter.XmpStringsEscaped);
        Assert.Equal(2, emitter.UuidsReplaced);

        // The stated /Length still matches the packet it describes, which is what a rewrite that
        // ran and then changed nothing would also satisfy — so the count above is the assertion and
        // this is the corroboration that the file is coherent either way.
        var file = new PdfFile(pdf);
        PdfObject metadata = Assert.IsType<PdfObject>(file.XmpMetadata);
        Assert.Equal("Quarterly report", PacketValue(file, DcTitle));
        Assert.Equal(
            PdfStreams.StreamBytes(file, metadata).Length.ToString(CultureInfo.InvariantCulture),
            Regex.Match(metadata.Body, @"/Length\s+(\d+)").Groups[1].Value);
    }

    [Theory]
    [MemberData(nameof(TitlesTheEmitterRefuses))]
    public void A_title_XML_text_cannot_hold_is_refused_before_anything_is_written(string title)
    {
        // Escaping answers `&`, `<` and `>`; it cannot answer a character XML has no spelling for.
        // XML 1.0 §2.2 admits #x9, #xA, #xD and #x20 upwards, so every other C0 control cannot
        // appear in a packet raw or as a character reference, and for one of those there is no
        // well-formed packet to emit at all. #xD is the other reason and not that one: §2.2 admits
        // it, §2.11 normalises only a *literal* one away, and `&#xD;` decodes back — so the packet
        // exists and this front does not write it, because the escape emits no numeric character
        // reference (FS-07 §7 and OPEN-16 state that as a choice; the row above says which is
        // which). Either way the document is refused at BeginDoc rather than emitted with a packet
        // no consumer can parse or with a title silently changed — this seam reaches no
        // ReportBuilder to record the second.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = title };

        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => PdfEmission.Emit(document, meta, deterministic: true));

        Assert.Contains("PdfDocMeta.Title carries U+", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("XML 1.0 §2.2", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unpaired_surrogate_in_a_title_is_refused()
    {
        // The fourth member of the class above, in its own body because xUnit's theory-data
        // serialisation replaces a lone surrogate with U+FFFD (see that member's remarks). A .NET
        // string can hold half a character; UTF-8 cannot encode it and XML 1.0 §2.2 excludes
        // #xD800-#xDFFF from Char outright, so the packet has no spelling for it — and the encoder
        // this front would reach for would substitute U+FFFD silently, which would leave the packet
        // saying something DocInfo does not.
        const char LoneHighSurrogate = (char)0xD800;
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with
        {
            Title = "half a character " + LoneHighSurrogate,
        };

        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => PdfEmission.Emit(document, meta, deterministic: true));

        Assert.Contains("PdfDocMeta.Title carries U+D800", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_non_ASCII_title_carrying_an_ampersand_is_escaped_and_still_decodes_to_it()
    {
        // The escape moves bytes, and a multi-byte title is what shows the arithmetic is over bytes
        // rather than characters: `Umsätze & Kosten.xlsx` is an ordinary input, its stem is eight
        // bytes longer than it is characters long, and the packet's /Length and every offset after
        // it have to move by the escape's four rather than by anything the character count implies.
        //
        // It reads the packet and not DocInfo's literal string, and that is measured rather than a
        // preference: PdfSharp writes a title above U+00FF as a UTF-16BE hex string with a byte-order
        // mark (`/Title<FEFF0055006D0073...>`), so PdfFile.LiteralString finds nothing to compare —
        // the same trap Fs07InvarianceTests' own non-ASCII row records. What FS-07 §7 row 2 needs
        // from this row is that the packet decodes to the title, and it does.
        const string Title = "Übersicht Q3 – Umsätze & Kosten in €";
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = Title };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(1, emitter.XmpStringsEscaped);
        Assert.Equal(2, emitter.UuidsReplaced);
        Assert.Equal(Title, PacketValue(new PdfFile(pdf), DcTitle));
        Assert.Equal(pdf, PdfEmission.Emit(document, meta, deterministic: true));
    }

    [Fact]
    public void A_producer_the_packet_cannot_escape_is_refused_and_names_FS_07_9()
    {
        // The one echo XmpPacket's table deliberately omits. PdfSharp composes the packet's
        // pdf:Producer around ours — `PDFsharp 6.2.0 (Original: …)`, ADR-001 Addendum A arm 4 — so
        // it is not a string this front wrote and cannot be verified against one without modelling
        // that wrapping, which arm 7 records as a trap. FS-07 §9 fixes Producer to the product name
        // followed by a semantic version (`Rendlio Sheets 1.0.0` is §9's own example), and no
        // semantic version carries one of the three — so this refusal cannot fire for a document
        // the engine produces; it exists because PdfDocMeta is public and a malformed packet is not
        // diagnosable where an exception is.
        //
        // The Title refusal above is NOT in that position and the rows must not be read as a pair:
        // §9's rule 2 takes a POSIX filename stem, so it is reachable from an ordinary input, and
        // FS-07 OPEN-16 owns what should happen upstream when it fires.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with
        {
            Producer = "Rendlio Sheets & Partners 0.0.0",
        };

        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => PdfEmission.Emit(document, meta, deterministic: true));

        Assert.Contains("PdfDocMeta.Producer carries '&'", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("FS-07 §9", thrown.Message, StringComparison.Ordinal);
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
    /// One element's text out of the packet, read by parsing the packet as the XML FS-07 §7 row 1
    /// requires it to be.
    /// </summary>
    /// <param name="file">The emitted file.</param>
    /// <param name="element">The element, namespace-qualified.</param>
    /// <returns>Its decoded text — so an escaped title comes back as the title.</returns>
    /// <remarks>
    /// <para>
    /// <b>A parser, and that is the change RE-943 made.</b> This helper used to be a regular
    /// expression over the packet's bytes, with a comment saying a parser would refuse exactly the
    /// titles it existed for — which was true while PdfSharp's raw echo left the packet ill-formed.
    /// The packet is now well-formed for every document this front emits, so the assertion can be
    /// made by the thing that has to be able to read it: <c>XDocument.Parse</c> accepting the packet
    /// is half of what each row below claims, and the decoded value being DocInfo's string is the
    /// other half.
    /// </para>
    /// <para>
    /// <b>It is a second reader, not this front's.</b> ADR-001 Addendum A §A.6 instruction 8 —
    /// nothing here asks <see cref="XmpPacket"/> what it wrote. <c>Assert.Single</c> is part of the
    /// assertion: a packet carrying two of an element would be a packet whose value is ambiguous,
    /// which is the shape a title used to be able to produce.
    /// </para>
    /// </remarks>
    private static string PacketValue(PdfFile file, XName element)
    {
        PdfObject metadata = Assert.IsType<PdfObject>(file.XmpMetadata);
        string text = Encoding.UTF8.GetString(PdfStreams.StreamBytes(file, metadata));

        var packet = XDocument.Parse(text);
        return Assert.Single(packet.Descendants(element)).Value;
    }
}
