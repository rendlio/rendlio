using System.Buffers.Binary;
using System.IO.Compression;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The five committed media parts of the two IMG fixtures, held to the fields their own formats
/// say must agree — sizes against the part length, offsets inside it, a sorted IFD, a checksum
/// that covers what it claims to.
/// </summary>
/// <remarks>
/// <para><b>Why this is separate from <see cref="ImageFixtureTests"/>.</b> That class pins the
/// package: the graph, the content types, the anchors, and the first bytes of each part. What it
/// cannot pin is that the parts are still <em>images</em>. Its generator comparison is a
/// two-sided check — edit <see cref="ImageFixtures"/> and regenerate, and the committed bytes and
/// the generator move together — and <c>spec/excel-verdicts.json</c>'s SHA-256 is re-pinnable in
/// one line. So the one claim both READMEs rest their `opens` row on, "all three were measured to
/// decode", has nothing holding it but a measurement nobody in CI can repeat.</para>
/// <para>These assertions are that holding. Every one reads a field out of the committed part and
/// compares it against another field of the same part or against the part's own length — the
/// checks a decoder makes before it accepts a file, which is the property FS-01 §2.1's transcode
/// stage will need of them at M1S. None of them consults the generator, so a regenerated fixture
/// that stopped being a valid BMP/GIF/TIFF/EMF/WMF reds here rather than at whatever front first
/// hands the bytes to SkiaSharp.</para>
/// </remarks>
public sealed class ImageMediaFormatTests
{
    [Fact]
    public void The_BMP_headers_agree_with_the_part_they_are_in_and_the_rows_are_red_over_blue()
    {
        byte[] bmp = Media(ImageFixtures.RasterTranscode, "xl/media/image1.bmp");

        // BITMAPFILEHEADER: bfSize is the whole file and bfOffBits the start of the pixel array.
        // GDI+ reads the pixels at bfOffBits and trusts biSizeImage for how many, so a header that
        // disagrees with the part length is the one way this file stops being loadable while still
        // starting "BM".
        U32(bmp, 2).ShouldBe((uint)bmp.Length);
        U32(bmp, 10).ShouldBe(54u);

        // BITMAPINFOHEADER, the 40-byte version bfOffBits implies.
        U32(bmp, 14).ShouldBe(40u);
        I32(bmp, 18).ShouldBe(2);
        I32(bmp, 22).ShouldBe(2);       // positive: rows stored bottom-up
        U16(bmp, 26).ShouldBe((ushort)1);
        U16(bmp, 28).ShouldBe((ushort)24);
        U32(bmp, 30).ShouldBe(0u);      // BI_RGB — uncompressed, so the strides below are exact
        U32(bmp, 34).ShouldBe((uint)(bmp.Length - 54));

        // Two rows of two BGR triples padded to a 4-byte boundary: 8 bytes each, 16 in all.
        U32(bmp, 34).ShouldBe(16u);

        // The rows the README records and Excel's HTML export was read for — "top row red, bottom
        // row blue". Stored bottom-up, so the first row in the file is the blue one. Asserted
        // because a generator edit that swapped them would leave both READMEs and the ledger
        // evidence describing a picture the bytes no longer hold.
        for (int x = 0; x < 2; x++)
        {
            int bottom = 54 + (x * 3);
            bmp[bottom..(bottom + 3)].ShouldBe([0xFF, 0x00, 0x00]);      // BGR: blue

            int top = 54 + 8 + (x * 3);
            bmp[top..(top + 3)].ShouldBe([0x00, 0x00, 0xFF]);            // BGR: red
        }
    }

    [Fact]
    public void The_GIF_declares_two_by_two_in_both_its_headers_and_ends_on_its_trailer()
    {
        byte[] gif = Media(ImageFixtures.RasterTranscode, "xl/media/image2.gif");

        // Logical screen descriptor: the canvas, and the global colour table flag plus the size
        // field that says how many entries follow. 0x80 is "present, 2^(0+1) = two entries", and
        // two entries is what makes the LZW minimum code size below legal.
        U16(gif, 6).ShouldBe((ushort)2);
        U16(gif, 8).ShouldBe((ushort)2);
        gif[10].ShouldBe((byte)0x80);
        ColourTableEntries(gif[10]).ShouldBe(2);

        // The image descriptor, found by walking the header rather than at a remembered offset.
        int at = ImageDescriptor(gif);
        gif[at].ShouldBe((byte)0x2C);
        U16(gif, at + 5).ShouldBe((ushort)2);
        U16(gif, at + 7).ShouldBe((ushort)2);
        (gif[at + 9] & 0x80).ShouldBe(0, "no local colour table, so the global one is the palette");

        // A minimum code size of 2 is the floor: the LZW alphabet needs the two palette indices
        // plus the clear and end-of-information codes, which is four, and 2^2 is four.
        gif[at + 10].ShouldBe((byte)2);

        // Sub-block framing: one block, then the terminator, then the trailer as the last byte of
        // the part. A GIF whose data blocks run past the terminator is one a decoder reads into
        // the trailer.
        int data = at + 11;
        gif[data].ShouldBe((byte)3);
        gif[data + 1 + 3].ShouldBe((byte)0x00);
        gif[data + 1 + 3 + 1].ShouldBe((byte)0x3B);
        (data + 1 + 3 + 2).ShouldBe(gif.Length);
    }

    [Fact]
    public void The_GIF_code_stream_decodes_to_the_indices_the_README_records()
    {
        // The three packed bytes are the one place in these five images where a single wrong bit
        // produces a part that still passes every signature and header check above and is no
        // longer a decodable image — the widths are variable, so the bytes cannot be read off the
        // pixel indices by eye. Both READMEs record the indices as `0 1 1 0` (the checker Excel's
        // HTML export was read for), and ImageFixtures documents the stream as
        // `CLEAR(4) 0 1 1 0 EOI(5)`.
        //
        // Decoded here at the widths the GIF89a spec's Appendix F states and giflib's reference
        // decoder implements: three bits from the clear code, and one more as soon as the next
        // free code no longer fits the current width. The clear and end-of-information codes are
        // 2^minimum and one above it.
        //
        // The reader is proved before it is believed. This is the stream every "smallest GIF"
        // carries — one pixel of colour 1, packed `CLEAR 1 EOI` at three bits — and a reader that
        // has the bit order or the code numbering wrong cannot produce it. A decoder written to
        // agree with one writer is worth nothing against that writer's own bytes.
        Codes([0x4C, 0x01], minimum: 2).ShouldBe([4, 1, 5]);

        byte[] gif = Media(ImageFixtures.RasterTranscode, "xl/media/image2.gif");

        LzwCodes(gif).ShouldBe([4, 0, 1, 1, 0, 5]);
    }

    [Fact]
    public void The_TIFF_IFD_is_tag_sorted_and_every_offset_it_states_lands_inside_the_part()
    {
        byte[] tiff = Media(ImageFixtures.RasterTranscode, "xl/media/image3.tif");

        // Header: byte order, the 42 that fixes it, and the offset of the first IFD.
        U16(tiff, 2).ShouldBe((ushort)42);
        uint ifd = U32(tiff, 4);
        ifd.ShouldBeLessThan((uint)tiff.Length);

        int count = U16(tiff, (int)ifd);
        count.ShouldBe(8);

        // TIFF 6.0 requires the entries be written in ascending tag order — a reader is entitled
        // to binary-search them, and libtiff warns on an unsorted directory. Strictly ascending,
        // so a duplicated tag is caught too.
        var tags = new List<ushort>();
        var values = new Dictionary<ushort, uint>();
        for (int entry = 0; entry < count; entry++)
        {
            int at = (int)ifd + 2 + (entry * 12);
            ushort tag = U16(tiff, at);
            ushort type = U16(tiff, at + 2);
            U32(tiff, at + 4).ShouldBe(1u, "one value per entry, so each fits the value field");

            tags.Add(tag);
            values[tag] = type == 3 ? U16(tiff, at + 8) : U32(tiff, at + 8);
        }

        tags.ShouldBeInOrder(SortDirection.Ascending);
        tags.Distinct().Count().ShouldBe(count);

        // The single next-IFD offset, which terminates the chain.
        U32(tiff, (int)ifd + 2 + (count * 12)).ShouldBe(0u);

        values[256].ShouldBe(2u);       // ImageWidth
        values[257].ShouldBe(2u);       // ImageLength
        values[258].ShouldBe(8u);       // BitsPerSample
        values[259].ShouldBe(1u);       // Compression = none
        values[262].ShouldBe(1u);       // PhotometricInterpretation = BlackIsZero
        values[277].ShouldBe(1u);       // SamplesPerPixel

        // 2 × 2 samples of 8 bits with one sample per pixel is four bytes, and the strip has to be
        // those four bytes and lie inside the part: a StripOffsets past the end is the classic way
        // a hand-written TIFF loads as a blank or fails outright.
        uint strip = values[273];
        uint bytes = values[279];
        bytes.ShouldBe(4u);
        (strip + bytes).ShouldBe((uint)tiff.Length);

        // The ramp both READMEs record, and the one Excel's HTML export was read for.
        tiff[(int)strip..].ShouldBe([0x00, 0x40, 0x80, 0xFF]);
    }

    [Fact]
    public void The_EMF_states_the_length_it_is_and_a_handle_table_index_0_can_be_reserved_in()
    {
        byte[] emf = Media(ImageFixtures.VectorMetafile, "xl/media/image1.emf");

        // EMR_HEADER: record type, then the header's own size, then — at offset 48 — the size of
        // the whole metafile. GDI+ reads the record chain against nBytes, so a header that
        // disagrees with the part length is a metafile that ends early or runs off the end.
        U32(emf, 0).ShouldBe(1u);
        U32(emf, 4).ShouldBe(88u);
        U32(emf, 48).ShouldBe((uint)emf.Length);
        U32(emf, 52).ShouldBe(2u);      // nRecords: this header and the EOF

        // The field the fixture's provenance was bisected down to. Index 0 of the handle table is
        // reserved (MS-EMF §2.3.4.2), so a count of 0 leaves no usable index and GDI+ refuses the
        // file — with every other byte identical. It creates no object, so 0 is the value an edit
        // would reach for.
        U16(emf, 56).ShouldBeGreaterThanOrEqualTo((ushort)1);

        // EMR_EOF, at the offset nSize puts it: type, size, and the trailing nSizeLast that has to
        // repeat it for a reader walking the chain backwards.
        U32(emf, 88).ShouldBe(14u);
        U32(emf, 92).ShouldBe(20u);
        U32(emf, 104).ShouldBe(20u);
        (88 + 20).ShouldBe(emf.Length);
    }

    [Fact]
    public void The_WMF_checksum_covers_the_placeable_header_and_the_records_end_on_META_EOF()
    {
        byte[] wmf = Media(ImageFixtures.VectorMetafile, "xl/media/image2.wmf");

        // The Aldus placeable header's checksum is the XOR of the ten 16-bit words before it, and
        // a consumer that validates it drops the whole placeable wrapper — the bounding box with
        // it — when it does not match. Recomputed rather than compared to a literal: a checksum
        // written as a number is a number nobody can check by reading.
        ushort checksum = 0;
        for (int word = 0; word < 10; word++)
        {
            checksum ^= U16(wmf, word * 2);
        }

        U16(wmf, 20).ShouldBe(checksum);

        // The bounding box, which is the only place a WMF states its own aspect, and the unit
        // count that gives it a scale.
        (I16(wmf, 10) - I16(wmf, 6)).ShouldBe(1000);
        (I16(wmf, 12) - I16(wmf, 8)).ShouldBe(1000);
        U16(wmf, 14).ShouldBeGreaterThan((ushort)0);

        // METAHEADER, after the 22-byte placeable header. mtHeaderSize and mtSize are both in
        // 16-bit words, and mtSize covers the metafile from the METAHEADER on — so it is the part
        // length less the wrapper, halved.
        U16(wmf, 24).ShouldBe((ushort)9);
        U32(wmf, 28).ShouldBe((uint)((wmf.Length - 22) / 2));
        U32(wmf, 34).ShouldBe(3u);      // mtMaxRecord, the EOF record's three words

        // The one record: rdSize in words, then rdFunction 0, which is META_EOF. A metafile whose
        // last record is not META_EOF is one a player reads past.
        U32(wmf, 40).ShouldBe(3u);
        U16(wmf, 44).ShouldBe((ushort)0);
        (22 + (int)U32(wmf, 28) * 2).ShouldBe(wmf.Length);
    }

    private static int ColourTableEntries(byte packed) => 1 << ((packed & 0x07) + 1);

    /// <summary>The offset of the image descriptor, walked past the header and colour table.</summary>
    private static int ImageDescriptor(byte[] gif)
    {
        int at = 13;
        if ((gif[10] & 0x80) != 0)
        {
            at += 3 * ColourTableEntries(gif[10]);
        }

        return at;
    }

    /// <summary>
    /// The codes of the fixture's LZW stream, in the order a decoder reads them, stopping at the
    /// end-of-information code or when the packed bits run out.
    /// </summary>
    private static List<int> LzwCodes(byte[] gif)
    {
        int at = ImageDescriptor(gif) + 10;
        int minimum = gif[at++];

        var packed = new List<byte>();
        for (int length = gif[at++]; length != 0; length = gif[at++])
        {
            packed.AddRange(gif[at..(at + length)]);
            at += length;
        }

        return Codes(packed, minimum);
    }

    /// <summary>
    /// The codes a packed LZW stream holds, in the order a decoder reads them, stopping at the
    /// end-of-information code or when the bits run out.
    /// </summary>
    private static List<int> Codes(List<byte> packed, int minimum)
    {
        int clear = 1 << minimum;
        int end = clear + 1;
        int width = minimum + 1;
        int free = clear + 2;

        var codes = new List<int>();
        int bit = 0;
        while (bit + width <= packed.Count * 8)
        {
            int code = ReadBits(packed, bit, width);

            // Advanced by the width this code was *read* at, before any widening below. Getting
            // that order wrong inserts a bit at every widening — which is a decoder that agrees
            // only with a writer making the same mistake, and would read a mis-packed stream as
            // if it were sound.
            bit += width;
            codes.Add(code);

            if (code == end)
            {
                break;
            }

            // One free code per code read, the reference decoder's accounting (giflib's
            // DGifDecompressInput, and the reset giflib does on the clear code): the width grows
            // as soon as the next free code no longer fits it.
            if (code == clear)
            {
                width = minimum + 1;
                free = clear + 2;
                continue;
            }

            if (++free > (1 << width) && width < 12)
            {
                width++;
            }
        }

        return codes;
    }

    private static int ReadBits(List<byte> packed, int at, int count)
    {
        // Least significant bit of the first byte first, which is how a GIF code stream is packed.
        int value = 0;
        for (int offset = 0; offset < count; offset++)
        {
            int bit = at + offset;
            value |= ((packed[bit / 8] >> (bit % 8)) & 1) << offset;
        }

        return value;
    }

    private static ushort U16(byte[] part, int at) => BinaryPrimitives.ReadUInt16LittleEndian(part.AsSpan(at));

    private static short I16(byte[] part, int at) => BinaryPrimitives.ReadInt16LittleEndian(part.AsSpan(at));

    private static uint U32(byte[] part, int at) => BinaryPrimitives.ReadUInt32LittleEndian(part.AsSpan(at));

    private static int I32(byte[] part, int at) => BinaryPrimitives.ReadInt32LittleEndian(part.AsSpan(at));

    private static byte[] Media(string fixture, string partName)
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));
        using Stream entry = package.GetEntry(partName).ShouldNotBeNull(partName).Open();
        using var buffer = new MemoryStream();
        entry.CopyTo(buffer);
        return buffer.ToArray();
    }
}
