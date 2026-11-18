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
    /// the read, and the packet writer emits no <c>&amp;#xD;</c> to write instead.
    /// FS-07 OPEN-17 is where that choice is open, and
    /// <see cref="A_carriage_return_is_refused_by_choice_and_a_bell_by_impossibility"/>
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
        // reference (FS-07 §7 and OPEN-17 state that as a choice; the row below says which is
        // which). Either way the document is refused at BeginDoc rather than emitted with a packet
        // no consumer can parse or with a title silently changed — this seam reaches no
        // ReportBuilder to record the second.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = title };

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfEmission.Emit(document, meta, deterministic: true));

        Assert.Contains("The document's Title carries", thrown.Message, StringComparison.Ordinal);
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

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfEmission.Emit(document, meta, deterministic: true));

        Assert.Contains("U+D800", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_carriage_return_is_refused_by_choice_and_a_bell_by_impossibility()
    {
        // The rule above puts both characters in one refused set, and FS-07 §7, §9 and OPEN-17 turn
        // on their not being one case. The distinction is measurable, so it is measured here rather
        // than transcribed into prose that nothing checks — with the parser FS-07 §7 row 2 names.
        // Relocated from XmpPacketTests when the packet became this front's own (RE-690): the
        // measurement is about XML, not about which writer produced the bytes.
        const char CarriageReturn = (char)0x0D;
        const char Bell = (char)0x07;

        // §2.11 normalises a *literal* #xD (and a #xD#xA pair) to a single #xA "on input, before
        // parsing"; a character reference is expanded after that, which is why Canonical XML writes
        // a carriage return in text content as `&#xD;` rather than losing it. So a well-formed
        // packet whose dc:title equals a /Title carrying one does exist.
        Assert.Equal(
            "Q3" + CarriageReturn + "report",
            XDocument.Parse("<a>Q3&#xD;report</a>").Root!.Value);
        const char LineFeed = (char)0x000A;
        Assert.Equal(
            "Q3" + LineFeed + "report",
            XDocument.Parse("<a>Q3" + CarriageReturn + "report</a>").Root!.Value);

        // A bell is not a Char under §2.2 at all, so the reference is refused by the parser too —
        // there is no spelling for it, which is the half of the refused set that really is an
        // impossibility.
        Assert.Throws<System.Xml.XmlException>(() => XDocument.Parse("<a>alarm &#x7;</a>"));
        Assert.Throws<System.Xml.XmlException>(() => XDocument.Parse("<a>alarm " + Bell + "</a>"));

        // And the choice this front makes: the packet writer emits the three predefined entities and
        // no numeric character reference, so a carriage return arrives at the guard unspelt and is
        // refused with everything else. Changing that is OPEN-17's third candidate, not this test's.
        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfXmp.RefuseAStringXmlCannotHold("Q3" + CarriageReturn + " report", PdfXmp.TitleMember));
        Assert.Contains("carriage return", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("OPEN-17", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The three FS-07 §9 values <see cref="PdfXmp.Packet"/> writes as XML text, each paired with a
    /// character the packet cannot carry — one from each half of the refused set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why a row per member and not one for the title.</b> RE-690's packet ran all three of these
    /// through the escape and checked only the first, so a <c>Creator</c> carrying U+0007 reached
    /// <c>xmp:CreatorTool</c> raw and the packet stopped being the well-formed XML FS-07 §7 row 1
    /// requires — with DocInfo unaffected, because PdfSharp encodes a text string as UTF-16BE
    /// happily, so only the packet broke and nothing said so. That is FS-00 §10's silent
    /// approximation, and it is not reachable from the CLI (the engine fixes Producer and Creator)
    /// but is reachable through the seam ADR-001 §2 exists to keep writable: <c>PdfDocMeta</c> is
    /// public with unvalidated strings and <c>IrPlayback.Play</c> takes one.
    /// </para>
    /// <para>
    /// The bell is the impossibility half — XML 1.0 §2.2 excludes it from <c>Char</c>, so no packet
    /// spells it. The carriage return is the by-choice half, and it applies to all three because §7
    /// row 2's requirement column names all three: a literal <c>#xD</c> in any of these elements
    /// decodes to <c>#xA</c> on the read while the DocInfo entry beside it still holds <c>#xD</c>,
    /// which is the disagreement row 2 forbids.
    /// <see cref="A_carriage_return_is_refused_by_choice_and_a_bell_by_impossibility"/> is the
    /// measurement both halves rest on and is not repeated here.
    /// </para>
    /// </remarks>
    public static TheoryData<string, string, bool> ValuesThePacketRefuses
    {
        get
        {
            const char CarriageReturn = (char)0x0D;
            const char Bell = (char)0x07;

            var data = new TheoryData<string, string, bool>();
            foreach (string member in new[] { PdfXmp.TitleMember, PdfXmp.ProducerMember, PdfXmp.CreatorMember })
            {
                data.Add(member, "alarm " + Bell, false);
                data.Add(member, "Q3" + CarriageReturn + " report", true);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ValuesThePacketRefuses))]
    public void Every_value_the_packet_escapes_is_also_checked_for_what_no_escape_can_carry(
        string member,
        string value,
        bool byChoice)
    {
        // PdfXmp.Packet directly, NOT through BeginDoc: the point is that the guard is on the path
        // that WRITES the value rather than in a list beside it, so a fourth value could not be
        // added to the packet without one. The BeginDoc half is the test below.
        PdfDocMeta meta = PdfEmission.DeterministicMeta(PdfEmission.Input(Fixture)) with
        {
            Title = member == PdfXmp.TitleMember ? value : null,
            Producer = member == PdfXmp.ProducerMember ? value : "Rendlio Sheets 0.0.0",
            Creator = member == PdfXmp.CreatorMember ? value : "Rendlio Sheets",
        };

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfXmp.Packet(meta, PdfProfile.PdfA2b));

        // The member is named, which is what FS-07 OPEN-17's documented-fallback column promises a
        // reader, and the two halves are told apart rather than merged into one sentence.
        Assert.Contains("The document's " + member + " carries", thrown.Message, StringComparison.Ordinal);
        if (byChoice)
        {
            Assert.Contains("carriage return", thrown.Message, StringComparison.Ordinal);
            Assert.Contains("OPEN-17", thrown.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("U+0007", thrown.Message, StringComparison.Ordinal);
            Assert.Contains("Char production does not admit", thrown.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(ValuesThePacketRefuses))]
    public void A_value_the_packet_cannot_carry_is_refused_before_anything_is_written(
        string member,
        string value,
        bool byChoice)
    {
        // The fail-early half: BeginDoc runs the guard over the whole record ahead of any object, so
        // a refused document leaves nothing half-built. Without it the refusal would come out of
        // EndDoc, after every object had been created.
        _ = byChoice;
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with
        {
            Title = member == PdfXmp.TitleMember ? value : null,
            Producer = member == PdfXmp.ProducerMember ? value : "Rendlio Sheets 0.0.0",
            Creator = member == PdfXmp.CreatorMember ? value : "Rendlio Sheets",
        };

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfEmission.Emit(document, meta, deterministic: true));

        Assert.Contains("The document's " + member + " carries", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_three_characters_an_escape_answers_are_escaped_in_every_member_and_not_refused()
    {
        // The other side of the rule above, and the one a too-eager guard would break: `&`, `<` and
        // `>` are ordinary text in all three members. They are what RE-943's finding was about —
        // PdfSharp wrote them raw — and escaping is the answer, so a writer that refused them would
        // have replaced a broken packet with a refused document.
        PdfDocMeta meta = PdfEmission.DeterministicMeta(PdfEmission.Input(Fixture)) with
        {
            Title = "Profit & Loss <Q3>",
            Producer = "Rendlio & Sheets <0.0.0>",
            Creator = "Rendlio & Sheets",
        };

        string packet = Encoding.UTF8.GetString(PdfXmp.Packet(meta, PdfProfile.PdfA2b));
        var parsed = XDocument.Parse(packet);

        // Decoded, which is FS-07 §7 row 2's own verb, so the assertion is about the value the
        // packet carries rather than about the spelling it carries it in.
        Assert.Equal(meta.Title, parsed.Descendants(DcTitle).Single().Value);
        Assert.Equal(meta.Creator, parsed.Descendants(XmpCreatorTool).Single().Value);
        Assert.Equal(
            meta.Producer,
            parsed.Descendants(XName.Get("Producer", "http://ns.adobe.com/pdf/1.3/")).Single().Value);

        // And the spelling really is escaped rather than the raw characters happening to parse.
        Assert.Contains("Rendlio &amp; Sheets &lt;0.0.0&gt;", packet, StringComparison.Ordinal);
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
        Assert.Equal(2, emitter.UuidsVerified);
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

        Assert.Equal(2, emitter.UuidsVerified);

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

        Assert.Equal(2, emitter.UuidsVerified);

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
    public void A_title_that_spells_an_id_elements_own_text_is_emitted_rather_than_refused()
    {
        // This document used to be refused. PdfSharp wrote the title into its own packet raw, so a
        // title spelling `<xmpMM:DocumentID>uuid:` put a second copy of §A.4's anchor inside the
        // metadata object, and nothing but a guess could tell the id from the title — EndDoc threw
        // (RE-689). The packet is now this front's (PdfXmp) and the title is XML-escaped on its way
        // in, so `<` never reaches the packet as markup, the anchor occurs exactly once by
        // construction, and a legitimate document with an alarming title is emitted.
        //
        // §A.4's fixup still runs and still requires exactly one of each anchor: it is now a check
        // on the packet this front wrote rather than a repair of PdfSharp's, and the count below is
        // what says the check reached it.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with
        {
            Title = "<xmpMM:DocumentID>uuid:0123abcd-1234-1234-1234-0123456789ab",
        };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(2, emitter.UuidsVerified);

        var file = new PdfFile(pdf);
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);

        Assert.Equal(meta.Title, PdfFile.LiteralString(file.Info.Body, "/Title"));
        Assert.Equal(
            "&lt;xmpMM:DocumentID&gt;uuid:0123abcd-1234-1234-1234-0123456789ab",
            DcTitleAsWritten(packet));

        string expected = "uuid:" + Uuid(meta.DocumentId);
        Assert.Contains("<xmpMM:DocumentID>" + expected + "</xmpMM:DocumentID>", packet.Body, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>" + expected + "</xmpMM:InstanceID>", packet.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Profit & Loss", "Profit &amp; Loss")]
    [InlineData("Q3 <draft>", "Q3 &lt;draft&gt;")]
    public void The_title_reaches_the_packet_XML_escaped_and_DocInfo_unescaped(string title, string escaped)
    {
        // The measurement this replaces said PdfSharp wrote the title into its own packet WITHOUT
        // escaping it, and recorded the consequence as RE-943: a title carrying `&` or `<` left the
        // packet not well-formed XML. That defect is closed here rather than filed on — the packet
        // is PdfXmp's and PdfXmp escapes — and the two halves are asserted together because FS-07 §7
        // row 2 is about the VALUE agreeing, not the spelling: DocInfo is a PDF literal string where
        // `&` needs nothing, and the packet is XML where it needs `&amp;`.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = title };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        var file = new PdfFile(pdf);
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);

        // DocInfo carries the title as handed over, and the packet decodes back to the same string —
        // which is FS-07 §7 row 2's Title, from both ends. The decode is the row's acceptance; the
        // spelling below is the weaker second statement, and it is what a writer that emitted no
        // escape at all could not satisfy.
        Assert.Equal(title, PdfFile.LiteralString(file.Info.Body, "/Title"));
        Assert.Equal(title, PacketValue(file, DcTitle));
        Assert.Equal(escaped, DcTitleAsWritten(packet));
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

        IReadOnlyList<PdfObject> streams = PdfStreams.PageContents(file);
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
    /// written. Read as text rather than through an XML parser on purpose — the value the packet
    /// carries is the <em>escaped</em> one, and
    /// <see cref="The_title_reaches_the_packet_XML_escaped_and_DocInfo_unescaped"/> is about that
    /// spelling, so a parser that helpfully unescaped it would make the test unable to see the
    /// escaping it exists to check.
    /// </summary>
    /// <param name="packet">The metadata object.</param>
    /// <returns>The title as spelled in the packet.</returns>
    /// <remarks>
    /// This is the weaker of the two statements and it is deliberately kept beside the stronger one:
    /// <see cref="PacketValue"/> decoding to DocInfo's <c>/Title</c> is FS-07 §7 row 2's acceptance,
    /// and a row that reads the escaped bytes cannot be satisfied by a writer that emitted no escape
    /// at all. Neither replaces the other.
    /// </remarks>
    private static string DcTitleAsWritten(PdfObject packet)
    {
        Match match = Regex.Match(
            packet.Body,
            @"<dc:title>\s*<rdf:Alt>\s*<rdf:li xml:lang=""x-default"">(.*?)</rdf:li>",
            RegexOptions.Singleline);

        Assert.True(match.Success, "the packet carries no dc:title alternative: " + packet.Body);
        return match.Groups[1].Value;
    }

    /// <summary>
    /// One element's text out of the packet, read by parsing the packet as the XML FS-07 §7 row 1
    /// requires it to be — so an escaped title comes back as the title, which is what §7 row 2 is
    /// about. <see cref="DcTitleAsWritten"/> is the other reader, for the rows about the spelling
    /// rather than the value.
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
    /// nothing here asks <see cref="PdfXmp"/> what it wrote. <c>Assert.Single</c> is part of the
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
