using System.Globalization;
using System.Text;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The little bit of PDF syntax this front reads back out of a file it just wrote — enough to reach
/// the object the catalog's <c>/Metadata</c> points at, and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why an emitter reads its own output at all.</b> ADR-001 Addendum A §A.4: PdfSharp generates
/// its own XMP packet at save time with two freshly random UUIDs, and neither the packet nor the
/// catalog entry pointing at it can be displaced through the public API. FS-07 §8.2 says what those
/// two ids are, so <see cref="PdfSharpEmitter.EndDoc"/> overwrites them in the saved bytes. Without
/// that fixup no two runs of the engine agree and the whole of FS-07 §8 is unreachable — §A.4 calls
/// it load-bearing, not cosmetic.
/// </para>
/// <para>
/// <b>The route to the object is the trailer, not a search for <c>/Catalog</c>.</b> A PDF's trailer
/// dictionary carries <c>/Root</c>, so the catalog's object number is stated by the file rather than
/// guessed from a byte pattern that a Title string or a compressed stream could also contain. From
/// the catalog, <c>/Metadata</c> states the metadata object's number, and the xref table states its
/// offset. Every step is the file describing itself.
/// </para>
/// <para>
/// <b>An object's extent is read from its own syntax, never found by searching for a keyword.</b>
/// The metadata object is a stream whose data is the packet PdfSharp assembles at save time, and
/// that packet carries the caller's title ahead of the ids — so the first <c>endobj</c> after the
/// header was, for a title spelling that word, inside the stream (RE-689). <see cref="ObjectSpan"/>
/// walks the dictionary by its delimiters and the stream by the direct <c>/Length</c> its
/// dictionary states, which is what ISO 32000-1 §7.3.8.1 says a stream's extent is.
/// </para>
/// <para>
/// <b>Bytes, not PdfSharp's reader</b> — ADR-001 Addendum A §A.6 instruction 8: "anything read back
/// out of a saved file is read out of the bytes. Do not settle a question about what PdfSharp wrote
/// by asking PdfSharp to read it." A writer and a reader that share an assumption can agree with
/// each other and still be wrong about the file.
/// </para>
/// <para>
/// <b>ISO-8859-1 is the decoding, and it is lossless here.</b> Where a region has to be searched as
/// text it is decoded with <see cref="Latin1"/>, which maps every one of the 256 byte values to the
/// code point of the same number and back. So a span holding arbitrary binary round-trips, and a
/// replacement of ASCII by ASCII moves exactly as many bytes as characters — which is what makes
/// "length-preserving" a property of the code rather than a hope.
/// </para>
/// </remarks>
internal static class PdfBytes
{
    /// <summary>
    /// The length of one XMP <c>uuid:</c> literal: the five-character scheme plus a 36-character
    /// UUID. Fixed whatever the UUID holds, which is the whole reason §A.4's rewrite moves no byte.
    /// </summary>
    internal const int UuidLiteralLength = 5 + PdfDocumentId.UuidLength;

    /// <summary>
    /// The element text PdfSharp writes immediately ahead of each of the two ids §A.4 rewrites: the
    /// opening tag and the <c>uuid:</c> scheme, with nothing between them. Each is the anchor the
    /// rewrite locates its literal by, and each has to occur exactly once in the packet.
    /// </summary>
    /// <remarks>
    /// Anchoring on the element name is what keeps the rewrite off text that is not an id. The
    /// packet is not only ids: PdfSharp echoes DocInfo <c>/Title</c> into <c>dc:title</c> inside the
    /// same object, ahead of both — measured off the emitted bytes — so a sweep over every
    /// <c>uuid:</c> in the span would have rewritten a title such as
    /// <c>uuid:0123abcd-1234-1234-1234-0123456789ab.xlsx</c> to the document id and left DocInfo and
    /// XMP disagreeing about the one field FS-07 §7 row 2 names first. The packet is written raw:
    /// PdfSharp does not XML-escape the title on its way into <c>dc:title</c> — measured,
    /// <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> all arrive byte-for-byte — so a title that spells an
    /// anchor puts a second copy of it inside the object. Each anchor is therefore required exactly
    /// once and the rewrite refuses otherwise, because nothing but a guess could tell the id from the
    /// title; <c>Fs07DeterminismTests</c> pins both the raw write and the refusal.
    /// </remarks>
    internal static readonly IReadOnlyList<string> XmpIdAnchors =
    [
        "<xmpMM:DocumentID>uuid:",
        "<xmpMM:InstanceID>uuid:",
    ];

    /// <summary>
    /// The encoding used for every text search over PDF bytes: one byte to one code point, in both
    /// directions, for all 256 values.
    /// </summary>
    private static readonly Encoding Latin1 = Encoding.Latin1;

    /// <summary>
    /// The span of the object the catalog's <c>/Metadata</c> entry points at.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <returns>
    /// The object's byte range, from its <c>N 0 obj</c> header through the <c>endobj</c> that closes
    /// it, or <see langword="null"/> when the catalog carries no <c>/Metadata</c> — which is what a
    /// document saved by a PdfSharp that stopped generating a packet would look like.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The file does not describe itself: no trailer, no <c>/Root</c>, an xref that does not list
    /// the object, or an offset that does not land on that object's own header. Each is a defect in
    /// something this front cannot correct by carrying on, and carrying on would mean rewriting
    /// bytes at a position nothing vouched for.
    /// </exception>
    internal static Range? MetadataObject(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        IReadOnlyDictionary<int, int> offsets = XrefOffsets(pdf);
        Range trailer = TrailerDictionary(pdf);

        int root = IndirectReference(pdf, trailer, "/Root")
            ?? throw Malformed("the trailer dictionary carries no /Root entry");

        Range catalog = ObjectSpan(pdf, offsets, root);
        int? metadata = IndirectReference(pdf, catalog, "/Metadata");

        return metadata is null ? null : ObjectSpan(pdf, offsets, metadata.Value);
    }

    /// <summary>
    /// Replaces the UUID that follows each of the two <see cref="XmpIdAnchors"/> inside one span with
    /// <paramref name="uuid"/>, in place and without moving a byte.
    /// </summary>
    /// <param name="pdf">The whole saved file. Mutated only when both literals were found and checked.</param>
    /// <param name="span">The region to rewrite — the metadata object's, never the whole file.</param>
    /// <param name="uuid">The replacement UUID, exactly <see cref="PdfDocumentId.UuidLength"/> characters.</param>
    /// <returns>How many literals were replaced — the number of anchors, by construction.</returns>
    /// <exception cref="ArgumentException"><paramref name="uuid"/> is the wrong length, so the rewrite would move bytes.</exception>
    /// <exception cref="InvalidOperationException">
    /// An anchor is absent from the span, occurs more than once, or is not followed by a 36-character
    /// UUID and its closing tag. Each means the packet is not the one PdfSharp 6.2 writes, so the ids
    /// this front owes cannot be set and the document's determinism cannot be established. Nothing
    /// is written before the last check passes.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Anchored, not swept.</b> The literal is the 36 characters after the element text, and only
    /// that: a <c>uuid:</c> anywhere else in the span is not a candidate. That is what makes the
    /// count two by construction, and it is what a whole-span sweep could not do — FS-07 §9 makes
    /// <c>/Title</c> either <c>IrMeta.Title</c> verbatim or the input filename stem, both
    /// caller-controlled, and PdfSharp writes the title into the packet's <c>dc:title</c> as well as
    /// into DocInfo. A sweep bounded to the span reached that copy; a count of three would then have
    /// been the only symptom, and <see cref="PdfSharpEmitter.EndDoc"/> did not refuse one. The
    /// remarks on <see cref="XmpIdAnchors"/> carry the measurement.
    /// </para>
    /// <para>
    /// <b>Refusing is the honest outcome when an anchor is missing.</b> A packet without both
    /// elements, or with a value of another shape after one, is a packet a different PdfSharp wrote;
    /// carrying on would emit a document with at least one random id in it, which is exactly the
    /// non-determinism §A.4 exists to remove. The test hook <see cref="PdfSharpEmitter.UuidsReplaced"/>
    /// keeps reporting the count so a suite can tell a packet that was rewritten from a catalog that
    /// carried none.
    /// </para>
    /// </remarks>
    internal static int ReplaceXmpIdLiterals(byte[] pdf, Range span, string uuid)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(uuid);

        if (uuid.Length != PdfDocumentId.UuidLength)
        {
            throw new ArgumentException(
                $"a UUID is {PdfDocumentId.UuidLength} characters and this one is {uuid.Length}; "
                + "replacing a uuid: literal with it would move every xref offset after it.",
                nameof(uuid));
        }

        (int start, int length) = span.GetOffsetAndLength(pdf.Length);

        // Both literals are located and checked before either is written, so a refusal leaves the
        // array exactly as it arrived.
        int[] literals = new int[XmpIdAnchors.Count];
        for (int index = 0; index < XmpIdAnchors.Count; index++)
        {
            literals[index] = start + LocateXmpIdLiteral(new ReadOnlySpan<byte>(pdf, start, length), XmpIdAnchors[index]);
        }

        byte[] replacement = Latin1.GetBytes(uuid);
        foreach (int literal in literals)
        {
            replacement.CopyTo(pdf, literal);
        }

        return literals.Length;
    }

    /// <summary>
    /// The offset, within one span, of the UUID that follows one anchor — after checking that the
    /// anchor occurs exactly once and that what follows it is a UUID closed by its tag.
    /// </summary>
    /// <param name="region">The metadata object's bytes.</param>
    /// <param name="anchor">One of <see cref="XmpIdAnchors"/>.</param>
    /// <returns>The offset of the literal's first character, relative to <paramref name="region"/>.</returns>
    /// <exception cref="InvalidOperationException">The anchor is absent or repeated, or its value is not a UUID closed by a tag.</exception>
    private static int LocateXmpIdLiteral(ReadOnlySpan<byte> region, string anchor)
    {
        ReadOnlySpan<byte> needle = Latin1.GetBytes(anchor);

        int first = region.IndexOf(needle);
        if (first < 0)
        {
            throw Malformed(
                $"the metadata object carries no '{anchor}' — the packet is not the one PdfSharp 6.2 "
                + "writes, and the id that element should hold cannot be set");
        }

        int literal = first + needle.Length;
        if (region[literal..].IndexOf(needle) >= 0)
        {
            throw Malformed(
                $"the metadata object carries '{anchor}' more than once. PdfSharp echoes DocInfo "
                + "strings into the packet without XML-escaping them, so a /Title that spells an id "
                + "element's own text puts a second copy inside the packet, and the id cannot be told "
                + "from the title by anything but a guess — a guess that picked the title would ship "
                + "a random id");
        }

        int end = literal + PdfDocumentId.UuidLength;
        if (end >= region.Length || !IsUuidShaped(region[literal..end]) || region[end] != (byte)'<')
        {
            throw Malformed(
                $"the value after '{anchor}' is not a {PdfDocumentId.UuidLength}-character UUID closed "
                + "by its tag — the literal is not the shape §A.4's in-place replacement is sized for");
        }

        return literal;
    }

    /// <summary>Whether 36 bytes spell an RFC 4122 UUID: hex digits in 8-4-4-4-12 groups joined by hyphens.</summary>
    /// <param name="candidate">The bytes, exactly <see cref="PdfDocumentId.UuidLength"/> of them.</param>
    /// <returns>True when they do.</returns>
    private static bool IsUuidShaped(ReadOnlySpan<byte> candidate)
    {
        if (candidate.Length != PdfDocumentId.UuidLength)
        {
            return false;
        }

        for (int index = 0; index < candidate.Length; index++)
        {
            char character = (char)candidate[index];
            bool expectHyphen = index is 8 or 13 or 18 or 23;

            if (expectHyphen ? character != '-' : !char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The xref table as object number to file offset, read from the section
    /// <c>startxref</c> names.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <returns>The in-use entries, by object number.</returns>
    /// <exception cref="InvalidOperationException">There is no <c>startxref</c>, or the section it names is not an xref table.</exception>
    /// <remarks>
    /// One section and no <c>/Prev</c> chain, because FS-07 §8.3 requires exactly that — "single
    /// xref section, no incremental updates" — so a file with a second section is a file this front
    /// did not write, and following the chain would hide that rather than report it.
    /// </remarks>
    internal static IReadOnlyDictionary<int, int> XrefOffsets(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        int startxref = LastIndexOf(pdf, "startxref")
            ?? throw Malformed("the file has no startxref keyword");

        int cursor = startxref + "startxref".Length;
        int sectionAt = ReadInteger(pdf, ref cursor)
            ?? throw Malformed("startxref is not followed by an offset");

        if (sectionAt < 0 || sectionAt >= pdf.Length || !Matches(pdf, sectionAt, "xref"))
        {
            throw Malformed(
                $"startxref points at offset {sectionAt.ToString(CultureInfo.InvariantCulture)}, "
                + "which does not begin an xref table — a cross-reference stream is not something "
                + "FS-07 §8.3's single-section rule admits");
        }

        Dictionary<int, int> offsets = [];
        cursor = sectionAt + "xref".Length;

        while (true)
        {
            SkipWhitespace(pdf, ref cursor);
            if (cursor >= pdf.Length || !char.IsAsciiDigit((char)pdf[cursor]))
            {
                // `trailer` — or anything else that is not a subsection header — ends the table.
                return offsets;
            }

            int first = ReadInteger(pdf, ref cursor) ?? throw Malformed("an xref subsection header has no first object number");
            int count = ReadInteger(pdf, ref cursor) ?? throw Malformed("an xref subsection header has no entry count");

            for (int index = 0; index < count; index++)
            {
                SkipWhitespace(pdf, ref cursor);
                int offset = ReadInteger(pdf, ref cursor) ?? throw Malformed("an xref entry has no offset");
                _ = ReadInteger(pdf, ref cursor) ?? throw Malformed("an xref entry has no generation number");

                SkipWhitespace(pdf, ref cursor);
                bool inUse = cursor < pdf.Length && pdf[cursor] == (byte)'n';
                cursor++;

                if (inUse)
                {
                    offsets[first + index] = offset;
                }
            }
        }
    }

    /// <summary>
    /// The span of one indirect object, verified against its own header and read to its end by its
    /// own syntax.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="offsets">The xref, from <see cref="XrefOffsets"/>.</param>
    /// <param name="objectNumber">The object to locate.</param>
    /// <returns>The object's byte range, header through <c>endobj</c>.</returns>
    /// <exception cref="InvalidOperationException">
    /// The xref does not list it, its offset does not land on its header, it does not open with a
    /// dictionary or the dictionary is never closed, it carries a stream whose dictionary states no
    /// direct <c>/Length</c> or whose <c>/Length</c> does not lead to <c>endstream</c>, or it is not
    /// closed by <c>endobj</c>.
    /// </exception>
    /// <remarks>
    /// <b>The end of the object is read from the object, not found by searching for the word
    /// <c>endobj</c>.</b> This method used to close the span at the first <c>endobj</c> after the
    /// header. The metadata object is a stream whose data is the packet PdfSharp assembles at save
    /// time, that packet carries the caller's title as <c>dc:title</c> ahead of both ids, and FS-07
    /// §9 makes the title either <c>IrMeta.Title</c> or the input filename stem — so for a workbook
    /// named <c>endobj.xlsx</c> the first occurrence of the word was inside the stream, the span
    /// closed there holding neither anchor, and <see cref="PdfSharpEmitter.EndDoc"/> refused a
    /// legitimate document with a message blaming the packet's shape (RE-689; the rows of
    /// <c>Fs07InvarianceTests</c> that spell PDF keywords into the title are the regression). ISO
    /// 32000-1 §7.3.8.1 makes a stream's extent its dictionary's <c>/Length</c>, and PdfSharp writes
    /// that entry as a direct integer for every stream it creates. So the walk is: the dictionary by
    /// its own delimiters, then — when <c>stream</c> follows — exactly <c>/Length</c> bytes, then
    /// <c>endstream</c>, then <c>endobj</c>. Nothing a title can contain is consulted, and a file in
    /// which that is not what follows is refused rather than searched.
    /// </remarks>
    internal static Range ObjectSpan(byte[] pdf, IReadOnlyDictionary<int, int> offsets, int objectNumber)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(offsets);

        string number = objectNumber.ToString(CultureInfo.InvariantCulture);

        if (!offsets.TryGetValue(objectNumber, out int start))
        {
            throw Malformed($"the xref table has no in-use entry for object {number}");
        }

        // ADR-001 Addendum A arm 6 checked exactly this for every entry and called it "what makes
        // length-preserving a claim rather than a hope". Checking the one entry we are about to
        // write through is the same check where it counts.
        string header = number + " 0 obj";
        if (start < 0 || start >= pdf.Length || !Matches(pdf, start, header))
        {
            throw Malformed(
                $"the xref offset for object {number} is {start.ToString(CultureInfo.InvariantCulture)}, "
                + $"which does not begin '{header}'");
        }

        int cursor = start + header.Length;
        Range dictionary = DictionarySpan(pdf, ref cursor, number);

        SkipWhitespace(pdf, ref cursor);
        if (Matches(pdf, cursor, "stream"))
        {
            cursor = SkipStream(pdf, cursor, dictionary, number);
            SkipWhitespace(pdf, ref cursor);
        }

        if (!Matches(pdf, cursor, "endobj"))
        {
            throw Malformed($"object {number} is not closed by an endobj");
        }

        return start..(cursor + "endobj".Length);
    }

    /// <summary>
    /// The span of the dictionary an indirect object opens with, read by its own delimiters: nested
    /// dictionaries are balanced, and a literal string, a hexadecimal string or a comment is stepped
    /// over whole, so a <c>&gt;&gt;</c> inside one of those does not close it.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="cursor">Just past the object's header; advanced past the closing <c>&gt;&gt;</c>.</param>
    /// <param name="number">The object number, for the message.</param>
    /// <returns>The dictionary's range, <c>&lt;&lt;</c> through <c>&gt;&gt;</c>.</returns>
    /// <exception cref="InvalidOperationException">The object does not open with a dictionary, or the dictionary is never closed.</exception>
    private static Range DictionarySpan(byte[] pdf, ref int cursor, string number)
    {
        SkipWhitespace(pdf, ref cursor);
        if (!Matches(pdf, cursor, "<<"))
        {
            throw Malformed(
                $"object {number} does not open with a dictionary — the catalog and the metadata "
                + "object, the two this front walks, both do");
        }

        int start = cursor;
        int depth = 0;
        while (cursor < pdf.Length)
        {
            byte current = pdf[cursor];
            byte next = cursor + 1 < pdf.Length ? pdf[cursor + 1] : (byte)0;

            if (current == (byte)'<' && next == (byte)'<')
            {
                depth++;
                cursor += 2;
            }
            else if (current == (byte)'>' && next == (byte)'>')
            {
                depth--;
                cursor += 2;
                if (depth == 0)
                {
                    return start..cursor;
                }
            }
            else if (current == (byte)'(')
            {
                SkipLiteralString(pdf, ref cursor);
            }
            else if (current == (byte)'<')
            {
                // A hexadecimal string (ISO 32000-1 §7.3.4.3) runs to its first `>`, and a `>>`
                // straight after that belongs to the dictionary.
                int close = Array.IndexOf(pdf, (byte)'>', cursor);
                cursor = close < 0 ? pdf.Length : close + 1;
            }
            else if (current == (byte)'%')
            {
                // A comment (§7.2.3) runs to the end of its line.
                while (cursor < pdf.Length && pdf[cursor] is not (0x0A or 0x0D))
                {
                    cursor++;
                }
            }
            else
            {
                cursor++;
            }
        }

        throw Malformed($"object {number} opens a dictionary that is never closed");
    }

    /// <summary>Advances past a literal string: from its <c>(</c> to the <c>)</c> that balances it.</summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="cursor">At the opening parenthesis; advanced past the closing one, or to the end of the file when there is none.</param>
    private static void SkipLiteralString(byte[] pdf, ref int cursor)
    {
        // ISO 32000-1 §7.3.4.2: balanced parentheses inside a literal string need no escape, and a
        // backslash escapes the byte after it — so a `)` closes the string only when it balances
        // the opener, and an escaped one never does.
        int depth = 0;
        while (cursor < pdf.Length)
        {
            byte current = pdf[cursor];
            cursor++;

            if (current == (byte)'\\')
            {
                cursor++;
            }
            else if (current == (byte)'(')
            {
                depth++;
            }
            else if (current == (byte)')')
            {
                depth--;
                if (depth == 0)
                {
                    return;
                }
            }
        }

        cursor = Math.Min(cursor, pdf.Length);
    }

    /// <summary>
    /// Advances from an object's <c>stream</c> keyword to just past the <c>endstream</c> that closes
    /// its data, by the extent the object's own dictionary states.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="at">The offset of the <c>stream</c> keyword.</param>
    /// <param name="dictionary">The object's dictionary, which has to state a direct <c>/Length</c>.</param>
    /// <param name="number">The object number, for the messages.</param>
    /// <returns>The offset just past <c>endstream</c>.</returns>
    /// <exception cref="InvalidOperationException">
    /// The dictionary states no direct <c>/Length</c>, the keyword is not followed by an end-of-line,
    /// the length runs past the end of the file, or the bytes after that much data do not begin
    /// <c>endstream</c>.
    /// </exception>
    /// <remarks>
    /// ISO 32000-1 §7.3.8.1: the keyword is followed by CR LF or by LF alone, then by exactly
    /// <c>/Length</c> bytes of data, then by an end-of-line and <c>endstream</c>. The data of the one
    /// stream this front walks is the XMP packet, which carries the caller's title, so a search for
    /// <c>endstream</c> or <c>endobj</c> through it finds whichever copy of the word comes first —
    /// <see cref="ObjectSpan"/> says what that cost. The length is what the file states, so it is
    /// what is followed.
    /// </remarks>
    private static int SkipStream(byte[] pdf, int at, Range dictionary, string number)
    {
        int length = DirectInteger(pdf, dictionary, "/Length")
            ?? throw Malformed(
                $"stream object {number} states no direct /Length — the file does not say where the "
                + "data ends, and PdfSharp writes the entry as a direct integer for every stream it "
                + "creates, so this is not a file it saved");

        int cursor = at + "stream".Length;
        if (cursor < pdf.Length && pdf[cursor] == 0x0D)
        {
            cursor++;
        }

        if (cursor >= pdf.Length || pdf[cursor] != 0x0A)
        {
            throw Malformed($"the stream keyword of object {number} is not followed by an end-of-line");
        }

        cursor++;

        string stated = length.ToString(CultureInfo.InvariantCulture);
        if (length > pdf.Length - cursor)
        {
            throw Malformed($"object {number} states /Length {stated}, which runs past the end of the file");
        }

        cursor += length;
        SkipWhitespace(pdf, ref cursor);
        if (!Matches(pdf, cursor, "endstream"))
        {
            throw Malformed(
                $"object {number} states /Length {stated}, but the bytes after that much data do not "
                + "begin endstream — the stream does not describe its own extent, and closing it by "
                + "any other means would be a guess");
        }

        return cursor + "endstream".Length;
    }

    /// <summary>The trailer dictionary's span: the <c>trailer</c> keyword through the <c>startxref</c> after it.</summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <returns>The range.</returns>
    /// <exception cref="InvalidOperationException">There is no trailer.</exception>
    private static Range TrailerDictionary(byte[] pdf)
    {
        int trailer = LastIndexOf(pdf, "trailer")
            ?? throw Malformed("the file has no trailer keyword");

        int startxref = IndexOf(pdf, "startxref", trailer) ?? pdf.Length;
        return trailer..startxref;
    }

    /// <summary>
    /// The object number of an indirect reference held under one key inside one span, e.g. the
    /// <c>12</c> of <c>/Root 12 0 R</c>.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="span">The dictionary's span.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The object number, or <see langword="null"/> when the key is absent or does not hold a reference.</returns>
    private static int? IndirectReference(byte[] pdf, Range span, string key)
    {
        int? value = KeyValueOffset(pdf, span, key);
        if (value is null)
        {
            return null;
        }

        int cursor = value.Value;
        int? number = ReadInteger(pdf, ref cursor);
        return number is not null && IsReferenceTail(pdf, cursor) ? number : null;
    }

    /// <summary>
    /// The value held under one key inside one span when it is a direct integer, e.g. the
    /// <c>1400</c> of <c>/Length 1400</c>.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="span">The dictionary's span.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or holds anything else — an indirect reference to an integer included.</returns>
    private static int? DirectInteger(byte[] pdf, Range span, string key)
    {
        int? value = KeyValueOffset(pdf, span, key);
        if (value is null)
        {
            return null;
        }

        int cursor = value.Value;
        int? number = ReadInteger(pdf, ref cursor);
        return number is not null && !IsReferenceTail(pdf, cursor) ? number : null;
    }

    /// <summary>Whether a generation number and an <c>R</c> follow — the tail that makes the integer before them a reference.</summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="cursor">Just past the object number.</param>
    /// <returns>True when they do.</returns>
    private static bool IsReferenceTail(byte[] pdf, int cursor)
    {
        int? generation = ReadInteger(pdf, ref cursor);
        SkipWhitespace(pdf, ref cursor);
        return generation is not null && cursor < pdf.Length && pdf[cursor] == (byte)'R';
    }

    /// <summary>
    /// The offset just past one key inside one span — the position its value starts at, white space
    /// included.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="span">The dictionary's span.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The offset, or <see langword="null"/> when the key is absent.</returns>
    /// <remarks>
    /// A key is delimited: <c>/Root</c> is not the start of <c>/RootSomething</c>, and
    /// <c>/Length</c> is not the start of <c>/Length1</c>. ISO 32000-1 §7.2.2 ends a name at white
    /// space or at a delimiter, so the byte after the key has to be one of those or the end of the
    /// span, and an occurrence that runs on is passed over in favour of the next.
    /// </remarks>
    private static int? KeyValueOffset(byte[] pdf, Range span, string key)
    {
        (int start, int length) = span.GetOffsetAndLength(pdf.Length);
        string text = Latin1.GetString(pdf, start, length);

        int at = text.IndexOf(key, StringComparison.Ordinal);
        while (at >= 0)
        {
            int after = at + key.Length;
            if (after >= text.Length || IsWhitespaceOrDelimiter(text[after]))
            {
                return start + after;
            }

            at = text.IndexOf(key, after, StringComparison.Ordinal);
        }

        return null;
    }

    /// <summary>Whether a character is ISO 32000-1 §7.2.2 white space or one of its delimiters — what ends a name.</summary>
    /// <param name="character">The character, one byte of the file.</param>
    /// <returns>True when it is.</returns>
    private static bool IsWhitespaceOrDelimiter(char character) =>
        character is '\0' or '\t' or '\n' or '\f' or '\r' or ' '
            or '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';

    /// <summary>Reads a non-negative decimal integer, skipping whitespace before it.</summary>
    /// <param name="pdf">The bytes.</param>
    /// <param name="cursor">Position; advanced past the digits.</param>
    /// <returns>The value, or <see langword="null"/> when no digit follows.</returns>
    private static int? ReadInteger(byte[] pdf, ref int cursor)
    {
        SkipWhitespace(pdf, ref cursor);

        int first = cursor;
        long value = 0;
        while (cursor < pdf.Length && char.IsAsciiDigit((char)pdf[cursor]))
        {
            value = (value * 10) + (pdf[cursor] - (byte)'0');
            if (value > int.MaxValue)
            {
                throw Malformed("an integer in the file's structure does not fit in 32 bits");
            }

            cursor++;
        }

        return cursor == first ? null : (int)value;
    }

    /// <summary>Advances past ISO 32000-1 §7.2.2 white-space bytes.</summary>
    /// <param name="pdf">The bytes.</param>
    /// <param name="cursor">Position; advanced.</param>
    private static void SkipWhitespace(byte[] pdf, ref int cursor)
    {
        while (cursor < pdf.Length && pdf[cursor] is 0x00 or 0x09 or 0x0A or 0x0C or 0x0D or 0x20)
        {
            cursor++;
        }
    }

    /// <summary>Whether an ASCII keyword sits at one offset.</summary>
    /// <param name="pdf">The bytes.</param>
    /// <param name="at">The offset.</param>
    /// <param name="keyword">The ASCII keyword.</param>
    /// <returns>True when it does.</returns>
    private static bool Matches(byte[] pdf, int at, string keyword) =>
        at >= 0
        && at + keyword.Length <= pdf.Length
        && new ReadOnlySpan<byte>(pdf, at, keyword.Length).SequenceEqual(Latin1.GetBytes(keyword));

    /// <summary>The first offset of an ASCII keyword at or after a position.</summary>
    /// <param name="pdf">The bytes.</param>
    /// <param name="keyword">The ASCII keyword.</param>
    /// <param name="from">Where to start.</param>
    /// <returns>The offset, or <see langword="null"/>.</returns>
    private static int? IndexOf(byte[] pdf, string keyword, int from)
    {
        int found = new ReadOnlySpan<byte>(pdf, from, pdf.Length - from).IndexOf(Latin1.GetBytes(keyword));
        return found < 0 ? null : from + found;
    }

    /// <summary>The last offset of an ASCII keyword.</summary>
    /// <param name="pdf">The bytes.</param>
    /// <param name="keyword">The ASCII keyword.</param>
    /// <returns>The offset, or <see langword="null"/>.</returns>
    private static int? LastIndexOf(byte[] pdf, string keyword)
    {
        int found = new ReadOnlySpan<byte>(pdf).LastIndexOf(Latin1.GetBytes(keyword));
        return found < 0 ? null : found;
    }

    /// <summary>The one exception this type throws, so every message reads the same way.</summary>
    /// <param name="what">What was wrong, as a clause.</param>
    /// <returns>The exception.</returns>
    private static InvalidOperationException Malformed(string what) => new(
        "The PDF this front just saved cannot be read back: " + what + ". FS-07 §8.2's document ids "
        + "live in the XMP packet PdfSharp generates at save time, and ADR-001 Addendum A §A.4's "
        + "fixup is what puts the right ones there — so a file whose structure cannot be walked is "
        + "a file whose determinism cannot be established, and emitting it anyway would ship a "
        + "document that does not reproduce.");
}
