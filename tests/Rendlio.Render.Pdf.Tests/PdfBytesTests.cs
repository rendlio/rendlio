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
        // as a well-formed XML producer would write it inside dc:title — is not one, and the copy in
        // DocInfo sits in another object, outside the span. Both keep their bytes and the count is
        // two. PdfSharp 6.2 is NOT that producer: it writes the title into the packet raw
        // (Fs07DeterminismTests measures it), so the shape it actually produces for this title is two
        // byte-identical anchors, which A_packet_with_two_DocumentID_elements_is_refused refuses.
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
    /// <returns>The file.</returns>
    private static byte[] Assemble(string body, int? root = 1, bool lengths = true)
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

        text.Append(">>\nstartxref\n").Append(xrefAt).Append("\n%%EOF\n");

        return Encoding.Latin1.GetBytes(text.ToString());
    }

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
