using System.Text;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfBytes"/> — the little bit of PDF syntax the emitter reads back out of its own
/// output to reach ADR-001 Addendum A §A.4's fixup.
/// </summary>
/// <remarks>
/// <para>
/// The happy path is covered from the other end, over real emissions, by
/// <see cref="Fs07DeterminismTests"/>. What is here is the refusals — the cases where the file does
/// not describe itself and the honest answer is to stop. They matter because the alternative is
/// rewriting bytes at a position nothing vouched for: FS-07 §8's whole guarantee rests on the
/// packet's ids being replaced <em>in place</em>, and a wrong offset would corrupt the file rather
/// than merely fail to correct it.
/// </para>
/// <para>
/// The inputs below are hand-written miniature PDFs. They are not valid documents in any other
/// sense and are not meant to be — each one is the smallest thing that exercises one refusal.
/// </para>
/// </remarks>
public class PdfBytesTests
{
    /// <summary>The replacement UUID every rewrite below hands over.</summary>
    private const string NewUuid = "01234567-89ab-4cde-8f01-234567890abc";

    /// <summary>
    /// A minimal file whose catalog points at a metadata object holding the two id elements, in
    /// the shape PdfSharp writes them: opening tag, <c>uuid:</c>, the UUID, closing tag.
    /// </summary>
    private const string TwoIds =
        "%PDF-1.7\n"
        + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 2 0 R\n>>\nendobj\n"
        + "2 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
        + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
        + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
        + "endstream\nendobj\n";

    [Fact]
    public void The_metadata_object_is_reached_through_the_trailer_and_the_catalog()
    {
        byte[] pdf = Assemble(TwoIds);

        Range span = Assert.IsType<Range>(PdfBytes.MetadataObject(pdf));

        Assert.StartsWith("2 0 obj", Text(pdf, span), StringComparison.Ordinal);
        Assert.EndsWith("endobj", Text(pdf, span), StringComparison.Ordinal);
    }

    [Fact]
    public void Both_literals_are_replaced_and_no_byte_moves()
    {
        byte[] pdf = Assemble(TwoIds);
        int before = pdf.Length;
        Range span = PdfBytes.MetadataObject(pdf)!.Value;

        int replaced = PdfBytes.ReplaceXmpIdLiterals(pdf, span, NewUuid);

        Assert.Equal(2, replaced);
        Assert.Equal(before, pdf.Length);

        string text = Encoding.Latin1.GetString(pdf);
        Assert.Contains("<xmpMM:DocumentID>uuid:" + NewUuid + "</xmpMM:DocumentID>", text, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>uuid:" + NewUuid + "</xmpMM:InstanceID>", text, StringComparison.Ordinal);
        Assert.Equal(2, CountOf(text, "uuid:" + NewUuid));
        Assert.DoesNotContain("11111111", text, StringComparison.Ordinal);
        Assert.DoesNotContain("aaaaaaaaaaaa", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_uuid_literal_in_the_packets_own_title_is_left_alone()
    {
        // The shape the file actually has, in miniature. FS-07 §9's /Title is caller-controlled and
        // `uuid:...xlsx` is a legal filename on linux-x64 — and PdfSharp writes the title TWICE: as
        // DocInfo's literal string in another object, and as dc:title INSIDE the metadata object,
        // ahead of both ids. So the span alone cannot keep a rewrite off it; only anchoring each
        // replacement on the id element's own text can. The rewrite this replaced swept every
        // `uuid:` in the span, rewrote this title to the document id and reported three.
        const string Title = "uuid:0123abcd-1234-1234-1234-0123456789ab.xlsx";
        byte[] pdf = Assemble(
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 3 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Title(" + Title + ")\n>>\nendobj\n"
            + "3 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
            + "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">" + Title + "</rdf:li></rdf:Alt></dc:title>\n"
            + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
            + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
            + "endstream\nendobj\n");

        int replaced = PdfBytes.ReplaceXmpIdLiterals(pdf, PdfBytes.MetadataObject(pdf)!.Value, NewUuid);

        Assert.Equal(2, replaced);

        string text = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Title(" + Title + ")", text, StringComparison.Ordinal);
        Assert.Contains("<rdf:li xml:lang=\"x-default\">" + Title + "</rdf:li>", text, StringComparison.Ordinal);
        Assert.Equal(2, CountOf(text, Title));
        Assert.Contains("<xmpMM:DocumentID>uuid:" + NewUuid + "</xmpMM:DocumentID>", text, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>uuid:" + NewUuid + "</xmpMM:InstanceID>", text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_escaped_lookalike_of_an_anchor_is_not_an_anchor()
    {
        // The anchor is matched byte-exact: `&lt;xmpMM:DocumentID&gt;uuid:` — the id element's text
        // as XML text content spells it inside dc:title — is not one, and the copy in DocInfo sits in
        // another object, outside the span. Both keep their bytes and the count is two.
        //
        // This is the shape a real emission has, and it was not always: PdfSharp wrote the title
        // into its packet RAW, so before RE-943 such a title produced two byte-identical anchors and
        // A_packet_with_two_DocumentID_elements_is_refused was what met it. EndDoc now splices in a
        // packet of this front's own (PdfXmp.Packet), which escapes every value it writes, so the
        // escaped lookalike is what reaches this code — which is why this row is the live one and
        // that one is now about a packet a different PdfSharp wrote.
        const string Title = "<xmpMM:DocumentID>uuid:0123abcd-1234-1234-1234-0123456789ab";
        const string Escaped = "&lt;xmpMM:DocumentID&gt;uuid:0123abcd-1234-1234-1234-0123456789ab";
        byte[] pdf = Assemble(
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 3 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Title(" + Title + ")\n>>\nendobj\n"
            + "3 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
            + "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">" + Escaped + "</rdf:li></rdf:Alt></dc:title>\n"
            + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
            + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
            + "endstream\nendobj\n");

        int replaced = PdfBytes.ReplaceXmpIdLiterals(pdf, PdfBytes.MetadataObject(pdf)!.Value, NewUuid);

        Assert.Equal(2, replaced);

        string text = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Title(" + Title + ")", text, StringComparison.Ordinal);
        Assert.Contains("<rdf:li xml:lang=\"x-default\">" + Escaped + "</rdf:li>", text, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:DocumentID>uuid:" + NewUuid + "</xmpMM:DocumentID>", text, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>uuid:" + NewUuid + "</xmpMM:InstanceID>", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<xmpMM:DocumentID>uuid:")]
    [InlineData("<xmpMM:InstanceID>uuid:")]
    public void A_packet_missing_either_id_element_is_refused_and_nothing_is_written(string anchor)
    {
        // A packet without one of the two elements is a packet a different PdfSharp wrote: carrying
        // on would ship a document with a random id still in it, which is the non-determinism §A.4
        // exists to remove. Refusal has to leave the bytes as they arrived — both literals are
        // located before either is written — so the array is compared whole.
        string body = string.Join(
            "\n",
            TwoIds.Split('\n').Where(line => !line.Contains(anchor, StringComparison.Ordinal)));
        byte[] pdf = Assemble(body);
        byte[] untouched = [.. pdf];

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfBytes.ReplaceXmpIdLiterals(pdf, PdfBytes.MetadataObject(pdf)!.Value, NewUuid));

        Assert.Contains("carries no '" + anchor + "'", thrown.Message, StringComparison.Ordinal);
        Assert.Equal(untouched, pdf);
    }

    [Fact]
    public void A_packet_with_two_DocumentID_elements_is_refused()
    {
        // Rewriting one of two would leave the other random. Two of one element is not the packet
        // PdfSharp writes, so it is refused rather than half-corrected.
        string body = TwoIds.Replace(
            "endstream\nendobj\n",
            "<xmpMM:DocumentID>uuid:77777777-8888-9999-aaaa-bbbbbbbbbbbb</xmpMM:DocumentID>\nendstream\nendobj\n",
            StringComparison.Ordinal);
        byte[] pdf = Assemble(body);
        byte[] untouched = [.. pdf];

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfBytes.ReplaceXmpIdLiterals(pdf, PdfBytes.MetadataObject(pdf)!.Value, NewUuid));

        Assert.Contains("more than once", thrown.Message, StringComparison.Ordinal);
        Assert.Equal(untouched, pdf);
    }

    [Theory]
    [InlineData("zzzzzzzz-zzzz-zzzz-zzzz-zzzzzzzzzzzz")]
    [InlineData("11111111-2222-3333-4444-5555555555555")]
    [InlineData("11111111-2222-3333-4444-55555555555")]
    [InlineData("11111111+2222+3333+4444+555555555555")]
    public void A_value_that_is_not_a_UUID_closed_by_its_tag_is_refused(string value)
    {
        // Four ways for the 36 characters after the anchor not to be the literal §A.4's in-place
        // replacement is sized for: the right length in the wrong alphabet, one character too many
        // (so the closing tag is not where it must be), one too few (so the tag's `<` sits inside the
        // 36), and the right alphabet with the wrong separators.
        string body = TwoIds.Replace("11111111-2222-3333-4444-555555555555", value, StringComparison.Ordinal);
        byte[] pdf = Assemble(body);
        byte[] untouched = [.. pdf];

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfBytes.ReplaceXmpIdLiterals(pdf, PdfBytes.MetadataObject(pdf)!.Value, NewUuid));

        Assert.Contains("is not a 36-character UUID closed by its tag", thrown.Message, StringComparison.Ordinal);
        Assert.Equal(untouched, pdf);
    }

    [Fact]
    public void A_catalog_without_a_Metadata_entry_yields_no_span()
    {
        // Not an error: a PdfSharp that stopped generating a packet would leave FS-07 §7 row 1 to
        // the XMP child and take this fixup out of the way. EndDoc reports zero replacements, and
        // Fs07DeterminismTests is where "exactly two" is required.
        byte[] pdf = Assemble("%PDF-1.7\n1 0 obj\n<<\n/Type/Catalog\n>>\nendobj\n");

        Assert.Null(PdfBytes.MetadataObject(pdf));
    }

    [Fact]
    public void A_uuid_of_the_wrong_length_is_refused_before_anything_is_written()
    {
        byte[] pdf = Assemble(TwoIds);
        Range span = PdfBytes.MetadataObject(pdf)!.Value;
        byte[] untouched = [.. pdf];

        Assert.Throws<ArgumentException>(() => PdfBytes.ReplaceXmpIdLiterals(pdf, span, "too-short"));
        Assert.Equal(untouched, pdf);
    }

    [Fact]
    public void An_id_element_whose_value_runs_off_the_end_of_the_object_is_refused()
    {
        // An anchor so close to the end of the object that no UUID can follow it: rewriting from
        // there would run past the span and into the next object's bytes. The other element is
        // whole, so this is the truncation being refused and not the absence.
        byte[] pdf = Assemble(
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 2 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
            + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
            + "<xmpMM:DocumentID>uuid:\nendstream\nendobj\n");
        byte[] untouched = [.. pdf];

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfBytes.ReplaceXmpIdLiterals(pdf, PdfBytes.MetadataObject(pdf)!.Value, NewUuid));

        Assert.Contains("<xmpMM:DocumentID>uuid:", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("is not a 36-character UUID closed by its tag", thrown.Message, StringComparison.Ordinal);
        Assert.Equal(untouched, pdf);
    }

    [Fact]
    public void A_stream_whose_data_spells_endobj_is_closed_by_its_Length_and_not_by_the_word()
    {
        // The shape RE-689's failing rows found, in miniature. FS-07 §9 makes /Title
        // caller-controlled — a workbook named `endobj.xlsx` is an ordinary input — and PdfSharp
        // echoes it into the packet's dc:title ahead of both ids. The reader used to close the
        // object at the first `endobj` after its header, which for this title is inside the stream:
        // the span held neither anchor and EndDoc refused the document, blaming the packet's shape.
        // The object's dictionary states /Length, and that — not the word — is where the data ends.
        const string Title = "endobj";
        byte[] pdf = Assemble(
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 3 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Title(" + Title + ")\n>>\nendobj\n"
            + "3 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
            + "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">" + Title + "</rdf:li></rdf:Alt></dc:title>\n"
            + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
            + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
            + "endstream\nendobj\n");

        Range span = Assert.IsType<Range>(PdfBytes.MetadataObject(pdf));

        string metadata = Text(pdf, span);
        Assert.StartsWith("3 0 obj", metadata, StringComparison.Ordinal);
        Assert.EndsWith("endstream\nendobj", metadata, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>uuid:", metadata, StringComparison.Ordinal);

        Assert.Equal(2, PdfBytes.ReplaceXmpIdLiterals(pdf, span, NewUuid));

        string text = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Title(" + Title + ")", text, StringComparison.Ordinal);
        Assert.Contains("<rdf:li xml:lang=\"x-default\">" + Title + "</rdf:li>", text, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:DocumentID>uuid:" + NewUuid + "</xmpMM:DocumentID>", text, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>uuid:" + NewUuid + "</xmpMM:InstanceID>", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stream_keyword_followed_by_CR_LF_is_read_past_both_bytes()
    {
        // ISO 32000-1 §7.3.8.1 admits CR LF or LF alone after `stream`, and not CR alone. PdfSharp
        // writes LF; the other legal spelling has to start counting the data from the same place, or
        // the stated /Length would land one byte short of endstream on a file another producer
        // wrote correctly.
        byte[] pdf = Assemble(TwoIds.Replace("stream\n<xmpMM", "stream\r\n<xmpMM", StringComparison.Ordinal));

        Range span = Assert.IsType<Range>(PdfBytes.MetadataObject(pdf));

        Assert.EndsWith("endstream\nendobj", Text(pdf, span), StringComparison.Ordinal);
        Assert.Equal(2, PdfBytes.ReplaceXmpIdLiterals(pdf, span, NewUuid));
    }

    [Theory]
    [InlineData("/Type/Metadata")]
    [InlineData("/Type/Metadata\n/Length 9 0 R")]
    public void A_stream_object_that_states_no_direct_Length_is_refused(string dictionary)
    {
        // ISO 32000-1 §7.3.8.2 requires /Length, and PdfSharp writes it as a direct integer for
        // every stream it creates. A file without one, or with a reference in its place, is not a
        // file PdfSharp saved — and finding the end of the data by any other means would be the
        // keyword search this reader stopped doing, over a stream that carries the title.
        byte[] pdf = Assemble(TwoIds.Replace("/Type/Metadata", dictionary, StringComparison.Ordinal), lengths: false);

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => PdfBytes.MetadataObject(pdf));

        Assert.Contains("states no direct /Length", thrown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000000)]
    public void A_Length_that_does_not_lead_to_endstream_is_refused(int length)
    {
        // Too short lands inside the data; too long runs off the file. Either way the file's own
        // statement of where the stream ends is false, and the reader says so rather than looking
        // for the keyword the statement should have led to.
        string stated = length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        byte[] pdf = Assemble(
            TwoIds.Replace(">>\nstream\n", "/Length " + stated + "\n>>\nstream\n", StringComparison.Ordinal),
            lengths: false);

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => PdfBytes.MetadataObject(pdf));

        Assert.Contains("/Length " + stated, thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_dictionary_is_closed_by_its_own_delimiters_and_not_by_the_first_closing_pair()
    {
        // The walk to the metadata object passes through the catalog. A producer may nest a
        // dictionary in it (/ViewerPreferences), or write a string or a comment holding `>>`, or a
        // hexadecimal string whose closing `>` runs straight into the pair — and a reader that took
        // the first `>>` for the catalog's closer would look for endobj in the wrong place and
        // refuse a legal file. Every one of those shapes here, and the catalog's span still runs to
        // its own endobj, which is also what lets /Metadata be found in it.
        byte[] pdf = Assemble(
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/ViewerPreferences\n<<\n/DisplayDocTitle true\n>>\n"
            + "/Lang(>> is not the end \\) and nor is this)\n/Hex<3E3E>\n% >> nor a comment\n/Metadata 2 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
            + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
            + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
            + "endstream\nendobj\n");

        Range catalog = PdfBytes.ObjectSpan(pdf, PdfBytes.XrefOffsets(pdf), 1);
        Assert.EndsWith("/Metadata 2 0 R\n>>\nendobj", Text(pdf, catalog), StringComparison.Ordinal);

        Range span = Assert.IsType<Range>(PdfBytes.MetadataObject(pdf));
        Assert.StartsWith("2 0 obj", Text(pdf, span), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1 0 obj\n[1 2 3]\nendobj\n", "does not open with a dictionary")]
    [InlineData("1 0 obj\n<<\n/Type/Catalog\nendobj\n", "is never closed")]
    public void An_object_that_does_not_open_and_close_a_dictionary_is_refused(string catalog, string reason)
    {
        // The two objects this front walks are both dictionaries, so an object that is not one, or
        // one whose dictionary runs to the end of the file, is a file this front did not write. The
        // refusal names which.
        byte[] pdf = Assemble("%PDF-1.7\n" + catalog);

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => PdfBytes.MetadataObject(pdf));

        Assert.Contains(reason, thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_with_no_startxref_is_refused()
    {
        byte[] pdf = Encoding.Latin1.GetBytes("%PDF-1.7\n1 0 obj\n<<\n/Type/Catalog\n>>\nendobj\n%%EOF\n");

        Assert.Throws<InvalidOperationException>(() => PdfBytes.MetadataObject(pdf));
    }

    [Fact]
    public void A_trailer_with_no_Root_is_refused()
    {
        byte[] pdf = Assemble("%PDF-1.7\n1 0 obj\n<<\n>>\nendobj\n", root: null);

        Assert.Throws<InvalidOperationException>(() => PdfBytes.MetadataObject(pdf));
    }

    [Fact]
    public void An_xref_offset_that_does_not_land_on_its_object_is_refused()
    {
        // Arm 6's check, from the failing side. This is what would catch a rewrite that moved a
        // byte: every subsequent offset would then point one byte short of its own header.
        byte[] pdf = Assemble(TwoIds);
        string text = Encoding.Latin1.GetString(pdf);

        // Shift OBJECT 1's xref entry by one byte, which is exactly what a non-length-preserving
        // replacement earlier in the file would do. Object 1 is the catalog, so /Root's lookup is
        // the one that lands off its header. Three lines to skip: the `xref` keyword, the
        // subsection header, and object 0's mandatory free entry — which is never read, so shifting
        // that one would prove nothing.
        int entry = text.IndexOf("\nxref\n", StringComparison.Ordinal) + "\nxref\n".Length;
        entry = text.IndexOf('\n', entry) + 1;
        entry = text.IndexOf('\n', entry) + 1;
        int shifted = int.Parse(text.AsSpan(entry, 10), System.Globalization.CultureInfo.InvariantCulture) + 1;
        byte[] replacement = Encoding.Latin1.GetBytes(shifted.ToString("D10", System.Globalization.CultureInfo.InvariantCulture));
        replacement.CopyTo(pdf, entry);

        InvalidOperationException thrown =
            Assert.Throws<InvalidOperationException>(() => PdfBytes.MetadataObject(pdf));

        Assert.Contains("does not begin", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cross_reference_stream_is_refused_rather_than_followed()
    {
        // FS-07 §8.3 requires one xref table and no incremental updates, so a file whose startxref
        // names an object rather than an `xref` keyword is a file this front did not write. Refusing
        // says so; following it would hide the fact.
        byte[] pdf = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<<\n/Type/XRef\n>>\nendobj\nstartxref\n9\n%%EOF\n");

        Assert.Throws<InvalidOperationException>(() => PdfBytes.MetadataObject(pdf));
    }

    [Fact]
    public void A_longer_packet_moves_the_stated_length_and_the_pointer_and_nothing_else()
    {
        // The splice RE-943 needs, in miniature. Escaping is not length-preserving — `&` becoming
        // `&amp;` is four bytes longer — so §A.4's in-place technique does not apply and three
        // positions have to be corrected: the stream's own /Length, every object offset the change
        // moved, and startxref's pointer. Here the metadata object is last, which is where PdfSharp
        // puts the packet, so no object offset moves and the pointer's does.
        byte[] pdf = Assemble(TwoIds);
        PdfBytes.MetadataObjectParts parts = Assert.IsType<PdfBytes.MetadataObjectParts>(PdfBytes.MetadataStream(pdf));
        byte[] longer = Encoding.Latin1.GetBytes(Text(pdf, parts.Data) + "<dc:x>&amp;</dc:x>\n");

        byte[] rewritten = PdfBytes.ReplaceMetadataPacket(pdf, parts, longer);

        Assert.Equal(pdf.Length + 19, rewritten.Length);

        // The file describes itself: the product's own walk, and then the oracle's, which is a
        // reader this front does not share (§A.6 instruction 8).
        PdfBytes.RefuseAnXrefThatNoLongerDescribesTheFile(rewritten);
        var file = new PdfFile(rewritten);
        Assert.Equal(1, file.XrefSections);
        Assert.Equal(2, file.Objects.Count);

        // The metadata object still states the length of the data it holds, and the data is the new
        // packet.
        PdfBytes.MetadataObjectParts after =
            Assert.IsType<PdfBytes.MetadataObjectParts>(PdfBytes.MetadataStream(rewritten));
        Assert.Equal(Encoding.Latin1.GetString(longer), Text(rewritten, after.Data));
        Assert.Equal(parts.Object.Start.Value, after.Object.Start.Value);
    }

    [Fact]
    public void A_longer_packet_shifts_the_offsets_of_the_objects_written_after_it()
    {
        // PdfSharp gives the save-time packet the last object number and writes objects in number
        // order (ADR-001 Addendum A arm 5), so today nothing follows the packet but the table. This
        // row does not rely on that: the arithmetic is "every offset at or after the end of a
        // replaced region moves by that region's delta", and here two objects are written after the
        // metadata object so that the shifted branch is the one under test rather than a branch
        // nothing reaches.
        byte[] pdf = Assemble(
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 2 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
            + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
            + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
            + "endstream\nendobj\n"
            + "3 0 obj\n<<\n/Type/Page\n>>\nendobj\n"
            + "4 0 obj\n<<\n/Type/Pages\n>>\nendobj\n");

        PdfBytes.MetadataObjectParts parts = Assert.IsType<PdfBytes.MetadataObjectParts>(PdfBytes.MetadataStream(pdf));
        IReadOnlyDictionary<int, int> before = PdfBytes.XrefOffsets(pdf);
        byte[] longer = Encoding.Latin1.GetBytes(Text(pdf, parts.Data) + "0123456789");

        byte[] rewritten = PdfBytes.ReplaceMetadataPacket(pdf, parts, longer);

        PdfBytes.RefuseAnXrefThatNoLongerDescribesTheFile(rewritten);
        IReadOnlyDictionary<int, int> after = PdfBytes.XrefOffsets(rewritten);

        // Objects 1 and 2 begin before the replaced data and do not move; 3 and 4 are written after
        // it and move by exactly the ten bytes the packet grew.
        Assert.Equal(before[1], after[1]);
        Assert.Equal(before[2], after[2]);
        Assert.Equal(before[3] + 10, after[3]);
        Assert.Equal(before[4] + 10, after[4]);

        // And the oracle agrees, which is what makes the shift a claim rather than a hope: PdfFile
        // asserts each offset lands on its own header while reading.
        var file = new PdfFile(rewritten);
        Assert.Equal([1, 2, 3, 4], file.ScannedObjectNumbers);
    }

    [Fact]
    public void A_packet_that_pushes_the_stated_length_past_a_power_of_ten_still_leads_to_endstream()
    {
        // The /Length digits are spliced rather than overwritten, because a packet crossing a power
        // of ten restates its length one digit longer and everything after those digits — the data
        // included — moves with it. This miniature's packet is 995 bytes and grows to 1002, so the
        // dictionary goes from `/Length 995` to `/Length 1002` and the stream still starts where the
        // file says it does. An implementation that had assumed a fixed width would leave /Length
        // pointing one byte short of endstream, which is the shape A_Length_that_does_not_lead_to
        // _endstream_is_refused reds from the other side.
        string padding = new('x', 995 - 158);
        byte[] pdf = Assemble(
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 2 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
            + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
            + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
            + padding
            + "\nendstream\nendobj\n");

        PdfBytes.MetadataObjectParts parts = Assert.IsType<PdfBytes.MetadataObjectParts>(PdfBytes.MetadataStream(pdf));
        Assert.Equal("995", Text(pdf, parts.StatedLength));

        byte[] rewritten = PdfBytes.ReplaceMetadataPacket(
            pdf,
            parts,
            Encoding.Latin1.GetBytes(Text(pdf, parts.Data) + "&amp;xx"));

        PdfBytes.RefuseAnXrefThatNoLongerDescribesTheFile(rewritten);
        PdfBytes.MetadataObjectParts after =
            Assert.IsType<PdfBytes.MetadataObjectParts>(PdfBytes.MetadataStream(rewritten));

        Assert.Equal("1002", Text(rewritten, after.StatedLength));
        Assert.EndsWith("&amp;xx", Text(rewritten, after.Data), StringComparison.Ordinal);
        Assert.Equal(2, PdfBytes.ReplaceXmpIdLiterals(rewritten, after.Object, NewUuid));
    }

    [Fact]
    public void A_file_that_crosses_a_power_of_ten_states_its_own_xref_pointer_one_digit_longer()
    {
        // The third position a longer packet invalidates, and the only one whose WIDTH the splice
        // has to choose. An xref entry's offset goes back into the fixed twenty-byte field
        // ISO 32000-1 §7.5.4 gives it, and the stated /Length is spliced in the same pass as the
        // data — but `startxref` holds a bare integer at the end of the file, so a file whose
        // section crosses a power of ten states it one digit longer and the rewritten array is that
        // byte longer than the packet's own growth accounts for. Every other row leaves that term
        // zero, so without this one the array-size arithmetic would be pinned only where it cannot
        // be wrong: drop the pointer's width from it and the tail no longer fits.
        //
        // The section is put at 995 so that ten bytes of packet push it to 1005. The padding is
        // measured rather than counted by hand: one character of packet moves the section one byte,
        // and the stated /Length is three digits both before and after the pad, so one correction is
        // exact — and the assertion below is what says the derivation landed where this row needs
        // it rather than leaving that to arithmetic in a comment.
        string Body(string padding) =>
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 2 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
            + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
            + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
            + padding
            + "\nendstream\nendobj\n"
            + "3 0 obj\n<<\n/Type/Page\n>>\nendobj\n";

        byte[] pdf = Assemble(Body(new string('x', 995 - PdfBytes.Xref(Assemble(Body(string.Empty))).SectionAt)));
        PdfBytes.XrefTable before = PdfBytes.Xref(pdf);
        Assert.Equal(995, before.SectionAt);
        Assert.Equal("995", Text(pdf, before.Pointer));

        PdfBytes.MetadataObjectParts parts = Assert.IsType<PdfBytes.MetadataObjectParts>(PdfBytes.MetadataStream(pdf));
        byte[] longer = Encoding.Latin1.GetBytes(Text(pdf, parts.Data) + "0123456789");

        byte[] rewritten = PdfBytes.ReplaceMetadataPacket(pdf, parts, longer);

        // Ten bytes of packet and one of pointer. The stated /Length keeps its three digits across
        // this growth, which is why the file grows by eleven and not twelve.
        Assert.Equal(pdf.Length + 11, rewritten.Length);

        PdfBytes.XrefTable after = PdfBytes.Xref(rewritten);
        Assert.Equal(1005, after.SectionAt);
        Assert.Equal("1005", Text(rewritten, after.Pointer));

        // The file still describes itself — the product's own whole-table walk, and then the
        // oracle's, which is a reader this front does not share (§A.6 instruction 8). Object 3 is
        // written after the packet, so its offset moved with it and the trailing `%%EOF` has to
        // still be where the splice left room for it.
        PdfBytes.RefuseAnXrefThatNoLongerDescribesTheFile(rewritten);
        var file = new PdfFile(rewritten);
        Assert.Equal(1, file.XrefSections);
        Assert.Equal([1, 2, 3], file.ScannedObjectNumbers);
        Assert.Equal(PdfBytes.XrefOffsets(pdf)[3] + 10, PdfBytes.XrefOffsets(rewritten)[3]);
        Assert.EndsWith("%%EOF\n", Encoding.Latin1.GetString(rewritten), StringComparison.Ordinal);

        // And the object the whole splice exists to repair is still the one the catalog points at,
        // holding the packet that was handed over.
        PdfBytes.MetadataObjectParts spliced =
            Assert.IsType<PdfBytes.MetadataObjectParts>(PdfBytes.MetadataStream(rewritten));
        Assert.Equal(Encoding.Latin1.GetString(longer), Text(rewritten, spliced.Data));
        Assert.Equal(2, PdfBytes.ReplaceXmpIdLiterals(rewritten, spliced.Object, NewUuid));
    }

    [Fact]
    public void A_startxref_pointer_written_ahead_of_the_packet_is_refused()
    {
        // ISO 32000-1 §7.5.5 puts the trailer and its pointer after the objects, and the splice
        // rewrites the pointer's own digits from where the section moved to — so a file with the
        // pointer ahead of the data is one whose bytes the splice would move under itself. Refused
        // rather than corrupted, which is the same call every other refusal in this file makes.
        const string Header = "%PDF-1.7\n";
        const string Catalog = "1 0 obj\n<<\n/Type/Catalog\n/Metadata 2 0 R\n>>\nendobj\n";
        const string Metadata = "2 0 obj\n<<\n/Type/Metadata\n/Length 4\n>>\nstream\nabcd\nendstream\nendobj\n";

        // The table sits straight after the header, so the pointer's value is the header's own
        // length; every xref entry is a fixed twenty bytes (§7.5.4), so the objects' offsets can be
        // computed from the shape of the table before its digits are known.
        const string TableShape = "xref\n0 3\n0000000000 65535 f \n0000000000 00000 n \n0000000000 00000 n \n";
        const string Tail = "trailer\n<<\n/Root 1 0 R\n>>\nstartxref\n9\n";

        int catalogAt = Header.Length + TableShape.Length + Tail.Length;
        string table = "xref\n0 3\n0000000000 65535 f \n"
            + Digits(catalogAt, 10) + " 00000 n \n"
            + Digits(catalogAt + Catalog.Length, 10) + " 00000 n \n";

        byte[] pdf = Encoding.Latin1.GetBytes(Header + table + Tail + Catalog + Metadata + "%%EOF\n");

        // The file describes itself — otherwise the refusal below could be about something else.
        PdfBytes.RefuseAnXrefThatNoLongerDescribesTheFile(pdf);
        PdfBytes.MetadataObjectParts parts = Assert.IsType<PdfBytes.MetadataObjectParts>(PdfBytes.MetadataStream(pdf));

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfBytes.ReplaceMetadataPacket(pdf, parts, Encoding.Latin1.GetBytes("abcde")));

        Assert.Contains("ahead of the metadata object's data", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_offset_that_no_longer_fits_the_digits_its_entry_holds_is_refused()
    {
        // ISO 32000-1 §7.5.4 makes an xref entry a fixed twenty bytes with a ten-digit offset, so
        // this cannot happen in a file PdfSharp saved — an int cannot exceed ten digits. The reader
        // accepts the width the file states rather than assuming ten, though, so a file that states
        // fewer has a reachable boundary: this one writes three-digit offsets and an object at 998
        // that the splice would move past 999. Writing it short would silently point at the wrong
        // byte, so the refusal is what the guard is for.
        const string Header = "%PDF-1.7\n";
        const string Catalog = "1 0 obj\n<<\n/Type/Catalog\n/Metadata 2 0 R\n>>\nendobj\n";
        const string Metadata = "2 0 obj\n<<\n/Type/Metadata\n/Length 1\n>>\nstream\nx\nendstream\nendobj\n";
        const string Third = "3 0 obj\n<<\n>>\nendobj\n";
        const int ThirdAt = 998;

        int catalogAt = Header.Length;
        int metadataAt = catalogAt + Catalog.Length;
        string body = Header + Catalog + Metadata
            + new string(' ', ThirdAt - metadataAt - Metadata.Length) + Third;

        string table = "xref\n0 4\n000 00 f \n"
            + Digits(catalogAt, 3) + " 00 n \n"
            + Digits(metadataAt, 3) + " 00 n \n"
            + Digits(ThirdAt, 3) + " 00 n \n";

        byte[] pdf = Encoding.Latin1.GetBytes(
            body + table + "trailer\n<<\n/Root 1 0 R\n>>\nstartxref\n"
            + body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n%%EOF\n");

        // The hand-written table has to describe this file before the guard is the thing under test.
        PdfBytes.RefuseAnXrefThatNoLongerDescribesTheFile(pdf);
        PdfBytes.MetadataObjectParts parts = Assert.IsType<PdfBytes.MetadataObjectParts>(PdfBytes.MetadataStream(pdf));

        // One byte of packet becomes four, so object 3 would move from 998 to 1001 and no longer
        // fit the three digits its entry holds.
        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfBytes.ReplaceMetadataPacket(pdf, parts, Encoding.Latin1.GetBytes("xxxx")));

        Assert.Contains("needs more than the 3 digits", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_offset_no_other_walk_visits_is_still_checked_by_the_whole_table_walk()
    {
        // The check EndDoc runs after the splice, and what it adds over the walk to the metadata
        // object is coverage: MetadataStream verifies the two entries it follows — the catalog's and
        // the packet's — and a rewrite that shifted a byte would have broken every entry after it,
        // most of which nothing follows. ADR-001 Addendum A arm 6 walked ALL of them and called it
        // "what makes length-preserving a claim rather than a hope"; a splice is not
        // length-preserving, so the same walk is what makes the shift arithmetic a claim rather than
        // a hope. Here object 3's entry is corrupted: the metadata walk is happy and this one is not.
        byte[] pdf = Assemble(
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 2 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Type/Metadata\n>>\nstream\n"
            + "<xmpMM:DocumentID>uuid:11111111-2222-3333-4444-555555555555</xmpMM:DocumentID>\n"
            + "<xmpMM:InstanceID>uuid:66666666-7777-8888-9999-aaaaaaaaaaaa</xmpMM:InstanceID>\n"
            + "endstream\nendobj\n"
            + "3 0 obj\n<<\n/Type/Page\n>>\nendobj\n");

        // Object 3's entry is the third `NNNNNNNNNN 00000 n` after the free-list head.
        string text = Encoding.Latin1.GetString(pdf);
        int table = text.IndexOf("\nxref\n", StringComparison.Ordinal) + "\nxref\n".Length;
        int entry = table;
        for (int line = 0; line < 4; line++)
        {
            entry = text.IndexOf('\n', entry) + 1;
        }

        Encoding.Latin1.GetBytes(Digits(1, 10)).CopyTo(pdf, entry);

        // The walk this front does to reach the packet is unaffected — it never looks at object 3.
        Assert.NotNull(PdfBytes.MetadataStream(pdf));

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfBytes.RefuseAnXrefThatNoLongerDescribesTheFile(pdf));

        Assert.Contains("the xref offset for object 3 is 1", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("does not begin that object's own header", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_metadata_object_that_is_not_a_stream_is_refused()
    {
        // ISO 32000-1 §14.3.2 makes a metadata object a stream whose data is the packet. An object
        // without one holds no packet — nothing to read the ids out of and nothing to correct — so
        // it is refused rather than treated as an empty packet, which would then fail the id walk
        // with a message about the wrong thing.
        byte[] pdf = Assemble(
            "%PDF-1.7\n"
            + "1 0 obj\n<<\n/Type/Catalog\n/Metadata 2 0 R\n>>\nendobj\n"
            + "2 0 obj\n<<\n/Type/Metadata\n>>\nendobj\n");

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => PdfBytes.MetadataStream(pdf));

        Assert.Contains("carries no stream", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_free_xref_entry_is_not_an_object()
    {
        // ISO 32000-1 §7.5.4 makes object 0 the free-list head, always marked `f`. A reader that
        // treated it as an object would look for a `0 0 obj` header that no file has.
        byte[] pdf = Assemble(TwoIds);

        IReadOnlyDictionary<int, int> offsets = PdfBytes.XrefOffsets(pdf);

        Assert.DoesNotContain(0, offsets.Keys);
        Assert.Contains(1, offsets.Keys);
        Assert.Contains(2, offsets.Keys);
    }

    [Fact]
    public void The_Producer_is_the_entrys_value_and_not_the_first_copy_of_the_key_in_the_dictionary()
    {
        // InfoValue's remarks name this case and nothing had put a file in front of it: FS-07 §9
        // makes /Title caller-controlled, so a workbook titled `/Producer (PDFsharp 6.2.0)` puts
        // the key's own text inside a literal string. A search would find that copy and rewrite
        // bytes inside the title, leaving DocInfo's real Producer as PdfSharp wrote it and the
        // document's title corrupted — a produced file failing FS-07 §9 in two rows at once.
        //
        // The emitter cannot reach it today, and that is the reason it is asserted HERE rather than
        // over an emission: PdfSharp writes DocInfo's entries in a fixed order with /Producer ahead
        // of /Title, so a naive search happens to find the right one first. The defence is real,
        // the order is not this front's to keep, and a file whose /Title comes first is one line of
        // a future PdfSharp release away.
        byte[] pdf = DocInfoFile(
            "/Title(/Producer (PDFsharp 6.2.0))\n"
            + "/Producer(Rendlio Sheets 0.0.0)\n");

        Range value = Assert.IsType<Range>(PdfBytes.InfoValue(pdf, PdfDocInfo.ProducerKey));

        Assert.Equal("(Rendlio Sheets 0.0.0)", Text(pdf, value));
    }

    [Fact]
    public void Rewriting_that_Producer_leaves_the_title_that_spells_the_key_alone()
    {
        // The consequence, end to end over the primitive PdfSharpEmitter.RewriteProducer calls:
        // the value moves, the title does not, and ReplaceRange's own walk accepts the result.
        byte[] pdf = DocInfoFile(
            "/Title(/Producer (PDFsharp 6.2.0))\n"
            + "/Producer(Rendlio Sheets 0.0.0)\n");

        byte[] rewritten = PdfBytes.ReplaceRange(
            pdf,
            PdfBytes.InfoValue(pdf, PdfDocInfo.ProducerKey)!.Value,
            PdfDocInfo.ProducerLiteral("Rendlio Sheets 9.9.9-rc.1"));

        string text = Encoding.Latin1.GetString(rewritten);

        Assert.Contains("/Title(/Producer (PDFsharp 6.2.0))", text, StringComparison.Ordinal);
        Assert.Contains("/Producer(Rendlio Sheets 9.9.9-rc.1)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Rendlio Sheets 0.0.0", text, StringComparison.Ordinal);

        // The file grew by exactly the value's growth and still describes itself — the check
        // ReplaceRange runs before returning, taken again here so the assertion is this test's.
        PdfBytes.RefuseAnXrefThatNoLongerDescribesTheFile(rewritten);
        Assert.Equal(pdf.Length + 5, rewritten.Length);
    }

    [Fact]
    public void A_trailer_with_no_Info_reference_offers_no_value_to_rewrite()
    {
        // RewriteProducer's first early-out. A PdfSharp that stopped reserving the entry would
        // leave BeginDoc's own write standing, so the honest answer is "nothing here" rather than a
        // refusal — and it has to be told apart from the refusal below, which is a malformed file.
        byte[] pdf = Assemble("%PDF-1.7\n1 0 obj\n<<\n/Type/Catalog\n>>\nendobj\n");

        Assert.Null(PdfBytes.InfoValue(pdf, PdfDocInfo.ProducerKey));
    }

    [Fact]
    public void A_DocInfo_without_the_key_offers_no_value_to_rewrite()
    {
        // The second arm of the same early-out: the dictionary exists and the key is not in it.
        byte[] pdf = DocInfoFile("/Title(Minimal text)\n");

        Assert.Null(PdfBytes.InfoValue(pdf, PdfDocInfo.ProducerKey));
        Assert.NotNull(PdfBytes.InfoValue(pdf, "/Title"));
    }

    /// <summary>
    /// A miniature whose trailer references a DocInfo dictionary holding the entries given.
    /// </summary>
    /// <param name="entries">The dictionary's entries, each on its own line.</param>
    /// <returns>The file.</returns>
    private static byte[] DocInfoFile(string entries) => Assemble(
        "%PDF-1.7\n"
        + "1 0 obj\n<<\n/Type/Catalog\n>>\nendobj\n"
        + "2 0 obj\n<<\n" + entries + ">>\nendobj\n",
        info: 2);

    /// <summary>
    /// Wraps hand-written object text in a real xref table and trailer, with the offsets computed
    /// from the text so the file describes itself correctly — and, unless <paramref name="lengths"/>
    /// says otherwise, with each stream's <c>/Length</c> computed and written into its dictionary
    /// for the same reason.
    /// </summary>
    /// <param name="body">
    /// The header line and the objects. A stream is written as <c>&gt;&gt;</c>, <c>stream</c> and
    /// its end-of-line, the data, then <c>endstream</c> on its own line, with no <c>/Length</c> of
    /// its own.
    /// </param>
    /// <param name="root">The catalog's object number, or <see langword="null"/> to omit <c>/Root</c>.</param>
    /// <param name="lengths">
    /// Whether to state each stream's <c>/Length</c>. Off only for the rows about a file that does
    /// not state it, or states it wrongly and writes the entry itself.
    /// </param>
    /// <param name="info">
    /// The DocInfo dictionary's object number, or <see langword="null"/> to omit <c>/Info</c> —
    /// which is the trailer <see cref="PdfBytes.InfoValue"/> answers <see langword="null"/> for.
    /// </param>
    /// <returns>The file.</returns>
    private static byte[] Assemble(string body, int? root = 1, bool lengths = true, int? info = null)
    {
        if (lengths)
        {
            // The reader closes a stream by the /Length its dictionary states (ISO 32000-1 §7.3.8.1),
            // so every miniature has to state one. It is computed here rather than counted by hand so
            // that a row which edits the packet — drops an element, lengthens a value — stays a file
            // that describes itself. The miniatures are ISO-8859-1, one byte per character.
            body = System.Text.RegularExpressions.Regex.Replace(
                body,
                @">>\nstream(?<eol>\r?\n)(?<data>.*?)\nendstream",
                match => "/Length " + match.Groups["data"].Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "\n>>\nstream" + match.Groups["eol"].Value + match.Groups["data"].Value + "\nendstream",
                System.Text.RegularExpressions.RegexOptions.Singleline);
        }

        List<(int Number, int Offset)> objects = [];
        foreach (System.Text.RegularExpressions.Match match in
            System.Text.RegularExpressions.Regex.Matches(
                body,
                @"(?:^|\n)(\d+) 0 obj",
                System.Text.RegularExpressions.RegexOptions.None))
        {
            int at = match.Value.StartsWith('\n') ? match.Index + 1 : match.Index;
            objects.Add((int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), at));
        }

        var text = new StringBuilder(body);
        int xrefAt = text.Length;

        int highest = objects.Count == 0 ? 0 : objects.Max(o => o.Number);
        text.Append("xref\n0 ").Append(highest + 1).Append('\n');
        text.Append("0000000000 65535 f \n");

        for (int number = 1; number <= highest; number++)
        {
            int offset = objects.Where(o => o.Number == number).Select(o => o.Offset).FirstOrDefault();
            text.Append(offset.ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        text.Append("trailer\n<<\n/Size ").Append(highest + 1).Append('\n');
        if (root is not null)
        {
            text.Append("/Root ").Append(root.Value).Append(" 0 R\n");
        }

        if (info is not null)
        {
            text.Append("/Info ").Append(info.Value).Append(" 0 R\n");
        }

        text.Append(">>\nstartxref\n").Append(xrefAt).Append("\n%%EOF\n");

        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>One number as a zero-padded, fixed-width xref offset field.</summary>
    /// <param name="value">The offset.</param>
    /// <param name="width">How many digits the field holds — ten in a file ISO 32000-1 §7.5.4 describes.</param>
    /// <returns>The digits.</returns>
    private static string Digits(int value, int width) =>
        value.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(width, '0');

    /// <summary>The text of one range.</summary>
    /// <param name="pdf">The file.</param>
    /// <param name="span">The range.</param>
    /// <returns>The text.</returns>
    private static string Text(byte[] pdf, Range span)
    {
        (int start, int length) = span.GetOffsetAndLength(pdf.Length);
        return Encoding.Latin1.GetString(pdf, start, length);
    }

    /// <summary>How many times a needle occurs.</summary>
    /// <param name="haystack">The text.</param>
    /// <param name="needle">The needle.</param>
    /// <returns>The count.</returns>
    private static int CountOf(string haystack, string needle)
    {
        int count = 0;
        int at = 0;
        while ((at = haystack.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += needle.Length;
        }

        return count;
    }
}
