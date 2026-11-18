using System.Globalization;
using System.Text;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The little bit of PDF syntax this front reads back out of a file it just wrote — enough to reach
/// the object the catalog's <c>/Metadata</c> points at and repair it, and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why an emitter reads its own output at all.</b> ADR-001 Addendum A §A.4: PdfSharp generates
/// its own XMP packet at save time with two freshly random UUIDs, and neither the packet nor the
/// catalog entry pointing at it can be displaced through the public API — re-measured on the pinned
/// 6.2.0 by RE-943, which pointed the catalog at a packet of its own and got its object left in the
/// file orphaned and the catalog repointed at PdfSharp's. FS-07 §8.2 says what those two ids are, so
/// <see cref="PdfSharpEmitter.EndDoc"/> overwrites them in the saved bytes. Without that fixup no
/// two runs of the engine agree and the whole of FS-07 §8 is unreachable — §A.4 calls it
/// load-bearing, not cosmetic.
/// </para>
/// <para>
/// <b>Two rewrites of that object, and only one of them moves no byte.</b> The ids are a fixed
/// 36 characters whatever they hold, so §A.4's fixup is an in-place overwrite
/// (<see cref="ReplaceXmpIdLiterals"/>). The packet itself is not: it is this front's, written from
/// <c>PdfDocMeta</c> by <c>PdfXmp.Packet</c>, and nothing makes it the length of the one PdfSharp
/// generated at save time (FS-07 §7 rows 1–2 for why it is ours at all). So
/// <see cref="ReplaceMetadataPacket"/> splices: the packet, the <c>/Length</c> its own dictionary
/// states, the pointer <c>startxref</c> holds, and every xref offset the change moved.
/// <see cref="RefuseAnXrefThatNoLongerDescribesTheFile"/> is the check that the result still
/// describes itself — ADR-001 Addendum A arm 6's walk, over the whole table, which is what makes a
/// splice a claim rather than a hope.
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
/// header was, for a title spelling that word, inside the stream (RE-689). <see cref="ObjectSpan(byte[], IReadOnlyDictionary{int, int}, int)"/>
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

    /// <summary>One in-use entry of the xref table, and where the file writes it.</summary>
    /// <param name="ObjectNumber">The object it names.</param>
    /// <param name="Offset">The offset it states.</param>
    /// <param name="OffsetAt">Where the digits of that offset begin in the file.</param>
    /// <param name="OffsetDigits">
    /// How many digits the field holds — ten in every file ISO 32000-1 §7.5.4 describes, read from
    /// the file rather than assumed so that rewriting one keeps the width the file chose.
    /// </param>
    internal readonly record struct XrefEntry(int ObjectNumber, int Offset, int OffsetAt, int OffsetDigits);

    /// <summary>The one xref section FS-07 §8.3 admits, as the file states it.</summary>
    /// <param name="SectionAt">Where the <c>xref</c> keyword is.</param>
    /// <param name="Pointer">The digits of the value <c>startxref</c> holds.</param>
    /// <param name="Entries">The in-use entries, in the order the table lists them.</param>
    internal readonly record struct XrefTable(int SectionAt, Range Pointer, IReadOnlyList<XrefEntry> Entries);

    /// <summary>The spans of one stream object that a rewrite of its data has to move.</summary>
    /// <param name="StatedLength">The digits of the direct <c>/Length</c> its dictionary states.</param>
    /// <param name="Data">The data itself, between the keyword's end-of-line and <c>endstream</c>.</param>
    internal readonly record struct StreamParts(Range StatedLength, Range Data);

    /// <summary>The metadata object, with the spans a rewrite of its packet has to move.</summary>
    /// <param name="Object">The whole object, header through <c>endobj</c>.</param>
    /// <param name="StatedLength">The digits of its dictionary's direct <c>/Length</c>.</param>
    /// <param name="Data">The packet.</param>
    internal readonly record struct MetadataObjectParts(Range Object, Range StatedLength, Range Data);

    /// <summary>
    /// The element text PdfSharp writes immediately ahead of each of the two ids §A.4 rewrites: the
    /// opening tag and the <c>uuid:</c> scheme, with nothing between them. Each is the anchor the
    /// rewrite locates its literal by, and each has to occur exactly once in the packet.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Anchoring on the element name is what keeps the rewrite off text that is not an id. The
    /// packet is not only ids: PdfSharp echoes DocInfo <c>/Title</c> into <c>dc:title</c> inside the
    /// same object, ahead of both — measured off the emitted bytes — so a sweep over every
    /// <c>uuid:</c> in the span would have rewritten a title such as
    /// <c>uuid:0123abcd-1234-1234-1234-0123456789ab.xlsx</c> to the document id and left DocInfo and
    /// XMP disagreeing about the one field FS-07 §7 row 2 names first.
    /// <c>Fs07DeterminismTests.A_title_carrying_a_uuid_literal_keeps_it_in_DocInfo_and_in_the_packets_dc_title</c>
    /// is that measurement, from the fixed side.
    /// </para>
    /// <para>
    /// <b>Each anchor is required exactly once, and a <c>/Title</c> can no longer be why it is
    /// not.</b> PdfSharp wrote the title into its packet raw, so a title spelling an anchor once
    /// put a second copy of it inside the object and this rewrite refused the document rather than
    /// guess which copy was the id. The packet <see cref="PdfSharpEmitter.EndDoc"/> now splices in
    /// ahead of this is this front's own (<c>PdfXmp.Packet</c>), and it escapes every value it
    /// writes, so such a title arrives as <c>&amp;lt;xmpMM:DocumentID&amp;gt;uuid:</c> — not an
    /// anchor. The requirement stays, because a
    /// packet that repeats or omits an anchor for any *other* reason is one a different PdfSharp
    /// wrote and the ids in it cannot be set; <c>PdfBytesTests</c> reds it over synthetic packets,
    /// and <c>Fs07DeterminismTests.A_title_that_spells_an_id_elements_own_text_is_escaped_rather_than_refused</c>
    /// pins that a title is no longer one of the reasons.
    /// </para>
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
    internal static Range? MetadataObject(byte[] pdf) => MetadataStream(pdf)?.Object;

    /// <summary>
    /// The object the catalog's <c>/Metadata</c> entry points at, with the spans a rewrite of its
    /// packet has to move.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <returns>
    /// The object's parts, or <see langword="null"/> when the catalog carries no <c>/Metadata</c> —
    /// which is what a document saved by a PdfSharp that stopped generating a packet would look
    /// like.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The file does not describe itself: no trailer, no <c>/Root</c>, an xref that does not list
    /// the object, an offset that does not land on that object's own header, or an object that
    /// carries no stream where ISO 32000-1 §14.3.2 requires one. Each is a defect in something this
    /// front cannot correct by carrying on, and carrying on would mean rewriting bytes at a position
    /// nothing vouched for.
    /// </exception>
    internal static MetadataObjectParts? MetadataStream(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        IReadOnlyDictionary<int, int> offsets = XrefOffsets(pdf);
        Range trailer = TrailerDictionary(pdf);

        int root = IndirectReference(pdf, trailer, "/Root")
            ?? throw Malformed("the trailer dictionary carries no /Root entry");

        Range catalog = ObjectSpan(pdf, offsets, root);
        int? metadata = IndirectReference(pdf, catalog, "/Metadata");
        if (metadata is null)
        {
            return null;
        }

        Range span = ObjectSpan(pdf, offsets, metadata.Value, out StreamParts? stream);
        if (stream is null)
        {
            throw Malformed(
                "the object the catalog's /Metadata points at carries no stream. ISO 32000-1 §14.3.2 "
                + "makes a metadata object a stream whose data is the XMP packet, so an object "
                + "without one holds no packet to read the ids out of or to correct");
        }

        return new MetadataObjectParts(span, stream.Value.StatedLength, stream.Value.Data);
    }

    /// <summary>
    /// Replaces the metadata object's packet, correcting the <c>/Length</c> its dictionary states,
    /// every xref offset the change moved and the pointer <c>startxref</c> holds.
    /// </summary>
    /// <param name="pdf">The saved file. Not mutated — the rewrite is a new array, because it is not the same length.</param>
    /// <param name="parts">The object's parts, from <see cref="MetadataStream"/> over <paramref name="pdf"/>.</param>
    /// <param name="packet">The corrected packet.</param>
    /// <returns>The rewritten file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The file's pointer to its xref section is written ahead of the packet, or a moved offset no
    /// longer fits the digits its entry holds. Both mean the arithmetic below cannot be carried out
    /// without moving a byte something else states the position of.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Why a splice rather than §A.4's in-place overwrite.</b> Escaping changes length, so the
    /// fixed-offset technique the ids use does not apply and ADR-001 Addendum A §A.5's "the
    /// replacement packet must fit the room PdfSharp's packet left" is not a bound this rewrite is
    /// under — it makes the room instead. What that costs is the three positions a longer packet
    /// invalidates, each corrected here: the stream's own stated length, the offset of every object
    /// written after it, and the file's pointer to its xref section.
    /// </para>
    /// <para>
    /// <b>The offsets are moved by arithmetic, never by re-scanning for object headers.</b> A
    /// caller-controlled <c>/Title</c> can spell one — <c>Fs07InvarianceTests</c> emits a document
    /// whose title is <c>7 0 obj</c> — so a rewrite that rebuilt the table from a search would find
    /// the title and renumber the file around it. Each offset moves by the deltas of the replaced
    /// regions that lie before it, and nothing else is consulted.
    /// </para>
    /// </remarks>
    internal static byte[] ReplaceMetadataPacket(byte[] pdf, MetadataObjectParts parts, ReadOnlySpan<byte> packet)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        (int statedAt, int statedLength) = parts.StatedLength.GetOffsetAndLength(pdf.Length);
        (int dataAt, int dataLength) = parts.Data.GetOffsetAndLength(pdf.Length);

        byte[] stated = Latin1.GetBytes(packet.Length.ToString(CultureInfo.InvariantCulture));
        int statedDelta = stated.Length - statedLength;
        int dataDelta = packet.Length - dataLength;

        XrefTable xref = Xref(pdf);
        (int pointerAt, int pointerLength) = xref.Pointer.GetOffsetAndLength(pdf.Length);

        if (pointerAt < dataAt + dataLength)
        {
            throw Malformed(
                "the value startxref holds is written ahead of the metadata object's data, so a "
                + "longer packet would move the pointer's own bytes. ISO 32000-1 §7.5.5 puts the "
                + "trailer and its pointer after the objects, and FS-07 §8.3 admits one section and "
                + "no incremental update");
        }

        // A position at or after the end of a replaced region moves by that region's delta; one
        // before it does not. No position corrected below is *inside* a replaced region: an object
        // header is either ahead of the metadata object's /Length digits — its own is — or past the
        // end of its data.
        int Shift(int offset) =>
            offset
            + (offset >= statedAt + statedLength ? statedDelta : 0)
            + (offset >= dataAt + dataLength ? dataDelta : 0);

        // The section moves with the data, and the pointer is rewritten from where it moved to. Its
        // own digit count can change (a file crossing a power of ten), which is why it is spliced
        // rather than overwritten — and nothing after it states a position, so nothing follows it
        // that this has to correct in turn.
        byte[] pointer = Latin1.GetBytes(Shift(xref.SectionAt).ToString(CultureInfo.InvariantCulture));

        byte[] rewritten = new byte[pdf.Length + statedDelta + dataDelta + (pointer.Length - pointerLength)];
        int written = 0;
        written = Append(rewritten, written, pdf.AsSpan(0, statedAt));
        written = Append(rewritten, written, stated);
        written = Append(rewritten, written, pdf.AsSpan(statedAt + statedLength, dataAt - statedAt - statedLength));
        written = Append(rewritten, written, packet);
        written = Append(rewritten, written, pdf.AsSpan(dataAt + dataLength, pointerAt - dataAt - dataLength));
        written = Append(rewritten, written, pointer);
        _ = Append(rewritten, written, pdf.AsSpan(pointerAt + pointerLength));

        // ISO 32000-1 §7.5.4 makes an xref entry a fixed twenty bytes, so a moved offset is written
        // into the width the field already has and one that no longer fits is refused rather than
        // truncated.
        foreach (XrefEntry entry in xref.Entries)
        {
            WriteOffset(rewritten, Shift(entry.OffsetAt), entry.OffsetDigits, Shift(entry.Offset));
        }

        return rewritten;
    }

    /// <summary>
    /// ADR-001 Addendum A arm 6's walk, over the whole table: every in-use entry's offset has to
    /// land on that object's own <c>N 0 obj</c> header.
    /// </summary>
    /// <param name="pdf">The file, after a rewrite that moved bytes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// An offset does not, or the file no longer states where its xref section is. Either means the
    /// rewrite corrupted the file, and a corrupt document must not be returned from
    /// <see cref="PdfSharpEmitter.EndDoc"/> whatever else about it is correct.
    /// </exception>
    /// <remarks>
    /// Arm 6 checked this after §A.4's in-place fixup and called it "what makes length-preserving a
    /// claim rather than a hope". A splice is not length-preserving, so the same check is what makes
    /// <see cref="ReplaceMetadataPacket"/>'s arithmetic a claim rather than a hope — and it is the
    /// product's own, not only the suite's: <c>PdfFile</c> in the PDF test assembly walks the same
    /// table from a reader this front does not share, which is the second witness §A.6 instruction 8
    /// asks for.
    /// </remarks>
    internal static void RefuseAnXrefThatNoLongerDescribesTheFile(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        foreach (XrefEntry entry in Xref(pdf).Entries)
        {
            string number = entry.ObjectNumber.ToString(CultureInfo.InvariantCulture);
            if (!Matches(pdf, entry.Offset, number + " 0 obj"))
            {
                throw Malformed(
                    $"the xref offset for object {number} is "
                    + $"{entry.Offset.ToString(CultureInfo.InvariantCulture)} after the packet rewrite, "
                    + "which does not begin that object's own header");
            }
        }
    }

    /// <summary>
    /// The span of one key's value inside the DocInfo dictionary the trailer's <c>/Info</c> names.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>
    /// The value's byte range, or <see langword="null"/> when the trailer names no <c>/Info</c> or
    /// the dictionary carries no such key at its top level.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The file does not describe itself — see
    /// <see cref="ObjectSpan(byte[], IReadOnlyDictionary{int, int}, int)"/>.
    /// </exception>
    /// <remarks>
    /// <b>Top level, and that is the load-bearing word.</b> FS-07 §9 makes <c>/Title</c> either
    /// <c>IrMeta.Title</c> verbatim or the input filename stem, so a caller can put any text at all
    /// into a literal string inside this dictionary — <c>/Producer (x)</c> included. A search for
    /// the key's text would find that copy first and rewrite bytes inside the title;
    /// <see cref="TopLevelValue"/> walks the dictionary's entries by ISO 32000-1 §7.3.7's syntax
    /// instead, stepping over each value whole, so nothing a string can contain is ever read as a
    /// key. This is the same class of defect RE-689 measured twice over on the XMP fixup, and the
    /// same answer: read the file's syntax, never search its text.
    /// </remarks>
    internal static Range? InfoValue(byte[] pdf, string key)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(key);

        IReadOnlyDictionary<int, int> offsets = XrefOffsets(pdf);
        Range trailer = TrailerDictionary(pdf);

        int? info = IndirectReference(pdf, trailer, "/Info");
        if (info is null)
        {
            return null;
        }

        Range docInfo = ObjectSpan(pdf, offsets, info.Value);
        int cursor = docInfo.Start.Value;
        SkipToDictionary(pdf, ref cursor);

        return TopLevelValue(pdf, cursor, key);
    }

    /// <summary>
    /// The whole file with one byte range replaced and the cross-reference table repaired for the
    /// length change.
    /// </summary>
    /// <param name="pdf">The saved file. Not modified.</param>
    /// <param name="span">The range to replace — an object's whole extent, or one value inside one.</param>
    /// <param name="replacement">The bytes that take its place. May be longer or shorter.</param>
    /// <returns>The new file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The range is not entirely ahead of the xref section, an entry's new offset does not fit the
    /// ten-digit field ISO 32000-1 §7.5.4 fixes, or the repaired file no longer describes itself.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Why a length-changing rewrite exists at all.</b> ADR-001 Addendum A §A.4's uuid fixup is
    /// length-preserving because a <c>uuid:</c> literal is a fixed 41 characters. FS-07 §7 rows 1
    /// and 2 are not that shape: the <c>pdfaid</c> description PdfSharp's packet lacks is a couple
    /// of hundred bytes that have nowhere to go, and §A.5 says so — "the replacement packet must fit
    /// the room PdfSharp's packet left, and that room varies with the DocInfo fields, so it needs a
    /// bound before it can be relied on. <b>That bound has not been measured.</b>" This method is
    /// the answer that needs no bound: replace the object outright and move the table.
    /// </para>
    /// <para>
    /// <b>What makes it safe is that PDF offsets live in exactly two places.</b> A file this front
    /// writes has one xref section and no <c>/Prev</c> chain (FS-07 §8.3), so every byte offset in
    /// it is either an entry of that table or the integer after <c>startxref</c>. Nothing else —
    /// no object refers to another by position, and stream lengths are counts rather than offsets.
    /// So a splice needs three repairs and no more: entries whose objects moved, the table's own
    /// position, and the file's length. Each entry's offset field is the ten zero-padded digits
    /// ISO 32000-1 §7.5.4 fixes, so rewriting one moves no byte and cannot cascade.
    /// </para>
    /// <para>
    /// <b>Verified afterwards, not argued.</b> The repaired file is walked with
    /// <see cref="RefuseAnXrefThatNoLongerDescribesTheFile"/> before it is returned, which is
    /// ADR-001 Addendum A arm 6's check — every in-use entry's offset lands on its own
    /// <c>N 0 obj</c> header — applied to every entry rather than to the one being written through.
    /// A file that fails it is refused rather than emitted.
    /// </para>
    /// </remarks>
    internal static byte[] ReplaceRange(byte[] pdf, Range span, ReadOnlySpan<byte> replacement)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        (int start, int length) = span.GetOffsetAndLength(pdf.Length);

        XrefTable xref = Xref(pdf);
        (int pointerAt, int pointerLength) = xref.Pointer.GetOffsetAndLength(pdf.Length);

        if (start + length > xref.SectionAt)
        {
            throw Malformed(
                $"the range to replace ends at offset {(start + length).ToString(CultureInfo.InvariantCulture)}, "
                + $"at or past the xref section at {xref.SectionAt.ToString(CultureInfo.InvariantCulture)} — "
                + "a rewrite that reached into the table would be repairing the offsets it was "
                + "corrupting");
        }

        int delta = replacement.Length - length;

        // A position at or after the end of the replaced region moves by that region's delta; one
        // before it does not. ReplaceMetadataPacket states the same rule over two regions, and this
        // is the one-region case of it — the offsets are moved by arithmetic, never by re-scanning
        // for object headers, because a caller-controlled /Title can spell one.
        int Shift(int offset) => offset + (offset >= start + length ? delta : 0);

        // The section moves with the bytes ahead of it, and the pointer is rewritten from where it
        // moved to. Its own digit count can change (a file crossing a power of ten), which is why it
        // is spliced rather than overwritten — and nothing after it states a position, so nothing
        // follows it that this has to correct in turn.
        byte[] pointer = Latin1.GetBytes(Shift(xref.SectionAt).ToString(CultureInfo.InvariantCulture));

        byte[] rewritten = new byte[pdf.Length + delta + (pointer.Length - pointerLength)];
        int written = 0;
        written = Append(rewritten, written, pdf.AsSpan(0, start));
        written = Append(rewritten, written, replacement);
        written = Append(rewritten, written, pdf.AsSpan(start + length, pointerAt - start - length));
        written = Append(rewritten, written, pointer);
        _ = Append(rewritten, written, pdf.AsSpan(pointerAt + pointerLength));

        // ISO 32000-1 §7.5.4 makes an xref entry a fixed twenty bytes, so a moved offset is written
        // into the width the field already has and one that no longer fits is refused rather than
        // truncated.
        foreach (XrefEntry entry in xref.Entries)
        {
            WriteOffset(rewritten, Shift(entry.OffsetAt), entry.OffsetDigits, Shift(entry.Offset));
        }

        RefuseAnXrefThatNoLongerDescribesTheFile(rewritten);
        return rewritten;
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
    /// non-determinism §A.4 exists to remove. The test hook
    /// <see cref="PdfSharpEmitter.UuidsVerified"/> keeps reporting the count so a suite can tell a
    /// packet that was checked from a catalog that carried none — though the emitter now reaches
    /// <see cref="VerifyXmpIdLiterals"/> rather than this method, for the reason stated there.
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

        // Both literals are located and checked before either is written, so a refusal leaves the
        // array exactly as it arrived.
        int[] literals = LocateXmpIdLiterals(pdf, span);

        byte[] replacement = Latin1.GetBytes(uuid);
        foreach (int literal in literals)
        {
            replacement.CopyTo(pdf, literal);
        }

        return literals.Length;
    }

    /// <summary>
    /// Reads the UUID that follows each of the two <see cref="XmpIdAnchors"/> inside one span and
    /// refuses the file unless both equal <paramref name="uuid"/>. Writes nothing.
    /// </summary>
    /// <param name="pdf">The whole saved file. Never mutated.</param>
    /// <param name="span">The region to read — the metadata object's, never the whole file.</param>
    /// <param name="uuid">The value both ids must already hold, exactly <see cref="PdfDocumentId.UuidLength"/> characters.</param>
    /// <returns>How many literals were verified — the number of anchors, by construction.</returns>
    /// <exception cref="ArgumentException"><paramref name="uuid"/> is the wrong length, so no literal in a well-formed packet could equal it.</exception>
    /// <exception cref="InvalidOperationException">
    /// An anchor is absent from the span, occurs more than once, is not followed by a 36-character
    /// UUID and its closing tag, or holds a value other than <paramref name="uuid"/>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Why the emitter verifies where it used to replace.</b> ADR-001 Addendum A §A.4's fixup was
    /// written when the packet was PdfSharp's and the two ids in it were random, so replacing them
    /// was the repair that made a run reproducible. RE-690 made the packet this front's own
    /// (<see cref="PdfXmp"/>), written from <c>PdfDocMeta</c> with both ids already derived from
    /// <see cref="PdfDocumentId.Uuid"/> — and a replacement then wrote each value over itself. That
    /// is not a check: <b>an overwrite cannot fail on a wrong id, it repairs one</b>, so the
    /// packet writer's own id emission was asserted by nothing and a change to it produced a
    /// byte-identical file with the whole suite green.
    /// </para>
    /// <para>
    /// Comparing instead keeps every assertion that read the ids out of the finished bytes and makes
    /// them mean what the ADR says they mean — the one check that reads the ids out of the produced
    /// file rather than out of the writer that produced it, which is §A.6 instruction 8's rule
    /// applied to this front's own output. <see cref="ReplaceXmpIdLiterals"/> is kept beside it
    /// because the repair is still the right operation over a packet this front did not write, and
    /// <c>PdfBytesTests</c> exercises it over exactly those.
    /// </para>
    /// </remarks>
    internal static int VerifyXmpIdLiterals(byte[] pdf, Range span, string uuid)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(uuid);

        if (uuid.Length != PdfDocumentId.UuidLength)
        {
            throw new ArgumentException(
                $"a UUID is {PdfDocumentId.UuidLength} characters and this one is {uuid.Length}; "
                + "no literal in a packet this front wrote could equal it.",
                nameof(uuid));
        }

        int[] literals = LocateXmpIdLiterals(pdf, span);

        for (int index = 0; index < literals.Length; index++)
        {
            string found = Latin1.GetString(pdf, literals[index], PdfDocumentId.UuidLength);
            if (!string.Equals(found, uuid, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The metadata packet's '" + XmpIdAnchors[index] + "' literal holds " + found
                    + " where FS-07 §8.2 derives " + uuid
                    + " from the document id. Both ids are written by PdfXmp.Packet from the same "
                    + "PdfDocMeta this check reads, so a difference here is the packet writer and "
                    + "this reader disagreeing about the finished bytes — which is the one thing "
                    + "ADR-001 Addendum A §A.6 instruction 8 has this walk for.");
            }
        }

        return literals.Length;
    }

    /// <summary>
    /// The offsets, in the whole file, of the UUID following each of the two
    /// <see cref="XmpIdAnchors"/> inside one span. Every anchor is located and checked before the
    /// caller acts on any of them, so a refusal leaves the file untouched.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="span">The region to search — the metadata object's, never the whole file.</param>
    /// <returns>One offset per anchor, in <see cref="XmpIdAnchors"/> order.</returns>
    /// <exception cref="InvalidOperationException">
    /// An anchor is absent from the span, occurs more than once, or is not followed by a
    /// 36-character UUID and its closing tag.
    /// </exception>
    private static int[] LocateXmpIdLiterals(byte[] pdf, Range span)
    {
        (int start, int length) = span.GetOffsetAndLength(pdf.Length);

        int[] literals = new int[XmpIdAnchors.Count];
        for (int index = 0; index < XmpIdAnchors.Count; index++)
        {
            literals[index] = start + LocateXmpIdLiteral(new ReadOnlySpan<byte>(pdf, start, length), XmpIdAnchors[index]);
        }

        return literals;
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
                $"the metadata object carries '{anchor}' more than once, so the id cannot be told "
                + "from the other copy by anything but a guess, and a guess that picked the wrong "
                + "one would ship a random id. A caller-controlled /Title used to be able to cause "
                + "this — PdfSharp echoes DocInfo strings into the packet without XML-escaping them "
                + "— but the packet is escaped before this rewrite runs, so a title spelling the "
                + "element's text arrives as an entity reference and is not a second anchor; a "
                + "packet that repeats one now is a packet a different PdfSharp wrote");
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
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">There is no <c>startxref</c>, or the section it names is not an xref table.</exception>
    /// <remarks>
    /// The reading is <see cref="Xref"/>'s, whose remarks carry the single-section rule and why the
    /// last <c>startxref</c> in the file is the file's own. This projection is what a lookup by
    /// object number wants and drops the positions a rewrite needs.
    /// </remarks>
    internal static IReadOnlyDictionary<int, int> XrefOffsets(byte[] pdf)
    {
        Dictionary<int, int> offsets = [];
        foreach (XrefEntry entry in Xref(pdf).Entries)
        {
            offsets[entry.ObjectNumber] = entry.Offset;
        }

        return offsets;
    }

    /// <summary>
    /// The xref section <c>startxref</c> names, with the position of every offset the table states
    /// and of the pointer itself — what a rewrite that moves bytes has to correct.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">There is no <c>startxref</c>, or the section it names is not an xref table.</exception>
    /// <remarks>
    /// <para>
    /// One section and no <c>/Prev</c> chain, because FS-07 §8.3 requires exactly that — "single
    /// xref section, no incremental updates" — so a file with a second section is a file this front
    /// did not write, and following the chain would hide that rather than report it.
    /// </para>
    /// <para>
    /// <b>The last <c>startxref</c> in the file is the file's own</b>, even when a caller-controlled
    /// <c>/Title</c> spells the word: the metadata object that echoes the title is written before
    /// the table, and ISO 32000-1 §7.5.5 puts the pointer after it.
    /// <c>Fs07InvarianceTests</c> emits a document titled <c>startxref</c> for exactly this reason.
    /// </para>
    /// </remarks>
    internal static XrefTable Xref(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        int startxref = LastIndexOf(pdf, "startxref")
            ?? throw Malformed("the file has no startxref keyword");

        int cursor = startxref + "startxref".Length;
        SkipWhitespace(pdf, ref cursor);
        int pointerAt = cursor;
        int sectionAt = ReadInteger(pdf, ref cursor)
            ?? throw Malformed("startxref is not followed by an offset");
        Range pointer = pointerAt..cursor;

        if (sectionAt < 0 || sectionAt >= pdf.Length || !Matches(pdf, sectionAt, "xref"))
        {
            throw Malformed(
                $"startxref points at offset {sectionAt.ToString(CultureInfo.InvariantCulture)}, "
                + "which does not begin an xref table — a cross-reference stream is not something "
                + "FS-07 §8.3's single-section rule admits");
        }

        List<XrefEntry> entries = [];
        cursor = sectionAt + "xref".Length;

        while (true)
        {
            SkipWhitespace(pdf, ref cursor);
            if (cursor >= pdf.Length || !char.IsAsciiDigit((char)pdf[cursor]))
            {
                // `trailer` — or anything else that is not a subsection header — ends the table.
                return new XrefTable(sectionAt, pointer, entries);
            }

            int first = ReadInteger(pdf, ref cursor) ?? throw Malformed("an xref subsection header has no first object number");
            int count = ReadInteger(pdf, ref cursor) ?? throw Malformed("an xref subsection header has no entry count");

            for (int index = 0; index < count; index++)
            {
                SkipWhitespace(pdf, ref cursor);
                int offsetAt = cursor;
                int offset = ReadInteger(pdf, ref cursor) ?? throw Malformed("an xref entry has no offset");
                int digits = cursor - offsetAt;
                _ = ReadInteger(pdf, ref cursor) ?? throw Malformed("an xref entry has no generation number");

                SkipWhitespace(pdf, ref cursor);
                bool inUse = cursor < pdf.Length && pdf[cursor] == (byte)'n';
                cursor++;

                if (inUse)
                {
                    entries.Add(new XrefEntry(first + index, offset, offsetAt, digits));
                }
            }
        }
    }

    /// <summary>
    /// Advances a cursor from an object's <c>N 0 obj</c> header to just past the <c>&lt;&lt;</c> its
    /// dictionary opens with.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="cursor">At the object's header; advanced past the opening delimiter.</param>
    /// <exception cref="InvalidOperationException">The object does not open with a dictionary.</exception>
    private static void SkipToDictionary(byte[] pdf, ref int cursor)
    {
        _ = ReadInteger(pdf, ref cursor) ?? throw Malformed("an object header has no object number");
        _ = ReadInteger(pdf, ref cursor) ?? throw Malformed("an object header has no generation number");
        SkipWhitespace(pdf, ref cursor);

        if (!Matches(pdf, cursor, "obj"))
        {
            throw Malformed("an object header is not followed by the obj keyword");
        }

        cursor += "obj".Length;
        SkipWhitespace(pdf, ref cursor);

        if (!Matches(pdf, cursor, "<<"))
        {
            throw Malformed("the object does not open with a dictionary");
        }

        cursor += 2;
    }

    /// <summary>
    /// The span of one key's value inside a dictionary, found by walking the dictionary's entries
    /// rather than by searching its text.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="cursor">Just past the dictionary's opening <c>&lt;&lt;</c>.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The value's range, or <see langword="null"/> when the dictionary has no such key.</returns>
    /// <exception cref="InvalidOperationException">The dictionary is never closed, or an entry has a key that is not a name.</exception>
    /// <remarks>
    /// ISO 32000-1 §7.3.7: a dictionary is a sequence of name/value pairs. Keys and values strictly
    /// alternate, so the walk reads a name, then steps over one whole value — and
    /// <see cref="SkipValue"/> steps over a string, an array or a nested dictionary as a unit. That
    /// is what makes the answer independent of what any string in the dictionary contains, which is
    /// the whole reason this exists beside <see cref="KeyValueOffset"/>'s text search.
    /// </remarks>
    private static Range? TopLevelValue(byte[] pdf, int cursor, string key)
    {
        while (true)
        {
            SkipWhitespace(pdf, ref cursor);

            if (Matches(pdf, cursor, ">>"))
            {
                return null;
            }

            if (cursor >= pdf.Length || pdf[cursor] != (byte)'/')
            {
                throw Malformed("a dictionary entry's key is not a name");
            }

            int nameAt = cursor;
            SkipName(pdf, ref cursor);
            bool wanted = cursor - nameAt == key.Length && Matches(pdf, nameAt, key);

            SkipWhitespace(pdf, ref cursor);
            int valueAt = cursor;
            SkipValue(pdf, ref cursor);

            if (wanted)
            {
                return valueAt..cursor;
            }
        }
    }

    /// <summary>Advances past a name token, from its <c>/</c> to the delimiter that ends it.</summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="cursor">At the slash; advanced past the last character of the name.</param>
    private static void SkipName(byte[] pdf, ref int cursor)
    {
        cursor++;
        while (cursor < pdf.Length && !IsWhitespaceOrDelimiter((char)pdf[cursor]))
        {
            cursor++;
        }
    }

    /// <summary>
    /// Advances past one whole dictionary value, whatever kind it is.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="cursor">At the value's first byte; advanced past its last.</param>
    /// <exception cref="InvalidOperationException">A nested dictionary or array is never closed.</exception>
    /// <remarks>
    /// The kinds ISO 32000-1 §7.3 admits, each stepped over as a unit: a literal string by its
    /// balanced parentheses, a hexadecimal string to its <c>&gt;</c>, a dictionary and an array by
    /// their nesting, a name to its delimiter, and everything else — a number, a boolean,
    /// <c>null</c>, or the three tokens of an indirect reference — as a run of tokens that are
    /// neither. The reference case is why the fallback consumes runs rather than a single token:
    /// <c>12 0 R</c> is one value spelled as three, and a walker that stopped after <c>12</c> would
    /// read <c>0</c> as the next key and refuse a legal dictionary.
    /// </remarks>
    private static void SkipValue(byte[] pdf, ref int cursor)
    {
        SkipWhitespace(pdf, ref cursor);

        if (cursor >= pdf.Length)
        {
            throw Malformed("a dictionary entry has no value");
        }

        if (pdf[cursor] == (byte)'(')
        {
            SkipLiteralString(pdf, ref cursor);
            return;
        }

        if (Matches(pdf, cursor, "<<"))
        {
            SkipNested(pdf, ref cursor, "<<", ">>");
            return;
        }

        if (pdf[cursor] == (byte)'<')
        {
            while (cursor < pdf.Length && pdf[cursor] != (byte)'>')
            {
                cursor++;
            }

            cursor = Math.Min(cursor + 1, pdf.Length);
            return;
        }

        if (pdf[cursor] == (byte)'[')
        {
            SkipNested(pdf, ref cursor, "[", "]");
            return;
        }

        if (pdf[cursor] == (byte)'/')
        {
            SkipName(pdf, ref cursor);
            return;
        }

        // A number, a boolean, `null`, or an indirect reference's three tokens. Consumed as the run
        // of plain tokens up to the next delimiter, which is where the next key or the closing
        // `>>` begins.
        while (cursor < pdf.Length && !IsDelimiter((char)pdf[cursor]))
        {
            cursor++;
        }
    }

    /// <summary>Advances past a nested dictionary or array, balancing its delimiters.</summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="cursor">At the opening delimiter; advanced past the matching closing one.</param>
    /// <param name="open">The opening delimiter's text.</param>
    /// <param name="close">The closing delimiter's text.</param>
    /// <exception cref="InvalidOperationException">The construct is never closed.</exception>
    private static void SkipNested(byte[] pdf, ref int cursor, string open, string close)
    {
        int depth = 0;
        while (cursor < pdf.Length)
        {
            if (Matches(pdf, cursor, open))
            {
                depth++;
                cursor += open.Length;
            }
            else if (Matches(pdf, cursor, close))
            {
                depth--;
                cursor += close.Length;
                if (depth == 0)
                {
                    return;
                }
            }
            else if (pdf[cursor] == (byte)'(')
            {
                SkipLiteralString(pdf, ref cursor);
            }
            else
            {
                cursor++;
            }
        }

        throw Malformed($"a {open} in a dictionary is never closed by a {close}");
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
    internal static Range ObjectSpan(byte[] pdf, IReadOnlyDictionary<int, int> offsets, int objectNumber) =>
        ObjectSpan(pdf, offsets, objectNumber, out _);

    /// <summary>
    /// The span of one indirect object, and — when it carries a stream — the two spans inside it
    /// that a rewrite of that stream's data has to move.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="offsets">The xref, from <see cref="XrefOffsets"/>.</param>
    /// <param name="objectNumber">The object to locate.</param>
    /// <param name="stream">
    /// The object's <c>/Length</c> digits and its data, or <see langword="null"/> when the object
    /// carries no stream.
    /// </param>
    /// <returns>The object's byte range, header through <c>endobj</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> or <paramref name="offsets"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">See the overload without <paramref name="stream"/>.</exception>
    internal static Range ObjectSpan(
        byte[] pdf,
        IReadOnlyDictionary<int, int> offsets,
        int objectNumber,
        out StreamParts? stream)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(offsets);

        stream = null;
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
            cursor = SkipStream(pdf, cursor, dictionary, number, out StreamParts parts);
            stream = parts;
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
    /// <param name="parts">The <c>/Length</c> digits and the data, for a caller that means to rewrite them.</param>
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
    /// <see cref="ObjectSpan(byte[], IReadOnlyDictionary{int, int}, int)"/> says what that cost. The length is what the file states, so it is
    /// what is followed.
    /// </remarks>
    private static int SkipStream(byte[] pdf, int at, Range dictionary, string number, out StreamParts parts)
    {
        (int length, Range digits) = DirectIntegerAt(pdf, dictionary, "/Length")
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

        int dataAt = cursor;
        cursor += length;
        int dataEnd = cursor;
        SkipWhitespace(pdf, ref cursor);
        if (!Matches(pdf, cursor, "endstream"))
        {
            throw Malformed(
                $"object {number} states /Length {stated}, but the bytes after that much data do not "
                + "begin endstream — the stream does not describe its own extent, and closing it by "
                + "any other means would be a guess");
        }

        parts = new StreamParts(digits, dataAt..dataEnd);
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
    /// The value held under one key inside one span when it is a direct integer, and the span of the
    /// digits it is written with — e.g. the <c>1400</c> of <c>/Length 1400</c> and where it sits.
    /// </summary>
    /// <param name="pdf">The whole saved file.</param>
    /// <param name="span">The dictionary's span.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The value and its digits, or <see langword="null"/> when the key is absent or holds anything else — an indirect reference to an integer included.</returns>
    /// <remarks>
    /// The digits come back because a rewrite of the stream this <c>/Length</c> describes has to
    /// restate it, and a value that gains a digit moves the data after it — so the caller needs the
    /// span rather than only the number.
    /// </remarks>
    private static (int Value, Range Digits)? DirectIntegerAt(byte[] pdf, Range span, string key)
    {
        int? value = KeyValueOffset(pdf, span, key);
        if (value is null)
        {
            return null;
        }

        int cursor = value.Value;
        SkipWhitespace(pdf, ref cursor);
        int digitsAt = cursor;
        int? number = ReadInteger(pdf, ref cursor);

        return number is not null && !IsReferenceTail(pdf, cursor)
            ? (number.Value, digitsAt..cursor)
            : null;
    }

    /// <summary>Copies one buffer into another at a cursor, and returns where the cursor now is.</summary>
    /// <param name="target">The buffer being built.</param>
    /// <param name="at">Where to write.</param>
    /// <param name="source">What to write.</param>
    /// <returns>The offset just past what was written.</returns>
    private static int Append(byte[] target, int at, ReadOnlySpan<byte> source)
    {
        source.CopyTo(target.AsSpan(at));
        return at + source.Length;
    }

    /// <summary>Writes one xref entry's offset into the digits the field already holds.</summary>
    /// <param name="pdf">The file being corrected.</param>
    /// <param name="at">Where the digits begin.</param>
    /// <param name="digits">How many there are.</param>
    /// <param name="offset">The value to write.</param>
    /// <exception cref="InvalidOperationException">The value needs more digits than the field holds.</exception>
    private static void WriteOffset(byte[] pdf, int at, int digits, int offset)
    {
        string text = offset.ToString(CultureInfo.InvariantCulture);
        if (text.Length > digits)
        {
            throw Malformed(
                $"the moved offset {text} needs more than the "
                + $"{digits.ToString(CultureInfo.InvariantCulture)} digits its xref entry holds, so "
                + "correcting the table would move the table");
        }

        Latin1.GetBytes(text.PadLeft(digits, '0')).CopyTo(pdf, at);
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

    /// <summary>Whether a character is one of ISO 32000-1 §7.2.2's delimiters, white space excluded.</summary>
    /// <param name="character">The character, one byte of the file.</param>
    /// <returns>True when it is.</returns>
    /// <remarks>
    /// The pair of <see cref="IsWhitespaceOrDelimiter"/> with the white space left out, because one
    /// value can be spelled with white space inside it: an indirect reference is the three tokens
    /// <c>N G R</c>, so a walk that ended a value at the first space would read its generation
    /// number as the next key.
    /// </remarks>
    private static bool IsDelimiter(char character) =>
        character is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';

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
