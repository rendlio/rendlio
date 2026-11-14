using System.Globalization;
using System.IO.Compression;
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

        using var emitter = new PdfSharpEmitter();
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
        // §A.4's reason for scoping the sweep: FS-07 §9 makes /Title caller-controlled and writes it
        // as a literal string, and `uuid:0123abcd-...-0123456789ab.xlsx` is a legal filename on
        // linux-x64. A whole-file sweep would rewrite that Title, pass a length assertion, and
        // produce a file that is not corrupt but wrong. This says the rewrite could not have reached
        // it — every literal in the file is in the object the catalog points at.
        var file = new PdfFile(PdfEmission.Emit(Fixture));
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);

        IReadOnlyList<int> offsets = file.UuidLiteralOffsets();
        Assert.Equal(2, offsets.Count);
        Assert.All(
            offsets,
            offset => Assert.InRange(offset, packet.Offset, packet.Offset + packet.Body.Length));
    }

    [Fact]
    public void The_XMP_UUID_forces_the_RFC_4122_version_and_variant_bits()
    {
        // FS-07 OPEN-12: §8.2 says "with RFC 4122 version/variant bits forced" and does not name the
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

            string expected = OperatorTextFor(document.Pages[page]);
            Assert.Equal(expected, InflateToText(StreamBytes(file, streams[page])));
        }
    }

    /// <summary>
    /// Inflates one PDF stream with a decoder this repository did not write, and reads it as the
    /// ASCII operator text it is.
    /// </summary>
    /// <param name="compressed">The stream data, RFC 1950 as <c>/FlateDecode</c> requires.</param>
    /// <returns>The operator text.</returns>
    /// <remarks>
    /// <see cref="ZLibStream"/> in decompression mode is <see cref="FlateEncoderTests"/>' standing
    /// oracle for the same reason it is this one's: what makes the emitted bytes <em>right</em>
    /// rather than merely stable is that something outside this tree can read them.
    /// </remarks>
    private static string InflateToText(byte[] compressed)
    {
        using MemoryStream source = new(compressed);
        using ZLibStream decompressor = new(source, CompressionMode.Decompress);
        using MemoryStream destination = new();
        decompressor.CopyTo(destination);
        return System.Text.Encoding.UTF8.GetString(destination.ToArray());
    }

    /// <summary>The operator text FS-07 §4 writes for one page, built by the writer that owns it.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The content stream text.</returns>
    private static string OperatorTextFor(IrPage page)
    {
        using var emitter = new ContentStreamEmitter();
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

    /// <summary>The raw bytes between <c>stream</c> and <c>endstream</c> of one object.</summary>
    /// <param name="file">The file.</param>
    /// <param name="stream">The object.</param>
    /// <returns>The stream data.</returns>
    private static byte[] StreamBytes(PdfFile file, PdfObject stream)
    {
        int declared = int.Parse(
            System.Text.RegularExpressions.Regex.Match(
                stream.Body,
                @"/Length\s+(\d+)",
                System.Text.RegularExpressions.RegexOptions.None).Groups[1].Value,
            CultureInfo.InvariantCulture);

        int keyword = stream.Body.IndexOf("stream", StringComparison.Ordinal);
        Assert.True(keyword >= 0, "the object carries no stream keyword");

        // ISO 32000-1 §7.3.8.1: the keyword is followed by CRLF or LF, never by CR alone.
        int data = stream.Offset + keyword + "stream".Length;
        if (file.Bytes[data] == (byte)'\r')
        {
            data++;
        }

        Assert.Equal((byte)'\n', file.Bytes[data]);
        data++;

        return file.Bytes[data..(data + declared)];
    }

    /// <summary>The derivation under test, so a signature change lands in one place here.</summary>
    /// <param name="documentId">The 16 bytes.</param>
    /// <returns>The UUID text.</returns>
    private static string Uuid(byte[] documentId) => PdfDocumentId.Uuid(documentId);
}
