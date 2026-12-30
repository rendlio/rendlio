namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="JpegDecoder"/> against files built to break it — FS-12 §2's threat model applied to
/// FS-07 §6 row 2's decoder, whose input is bytes an attacker put in a workbook.
/// </summary>
/// <remarks>
/// <para>
/// <b>The contract under test is one exception type.</b> Every structural rule, every field
/// outside its range, the pixel cap and the entropy decoder's own end-of-data are restated as an
/// <see cref="InvalidDataException"/> naming the marker or the table — which is what lets FS-12
/// §14.1's <c>fuzz-jpeg-decode</c> declare a single-type refusal set, and what makes anything else
/// escaping the finding rather than a tolerated framework throw.
/// </para>
/// <para>
/// <b>Two ways of building a hostile file, chosen per case.</b> A case about a <em>field</em>
/// patches one byte of a committed sample, so everything around the field is a real encoder's
/// output and the case cannot pass because the file was malformed somewhere else. A case about a
/// <em>segment</em> the corpus does not contain — an arithmetic frame, a two-component frame, an
/// over-subscribed Huffman table — is assembled from <see cref="JpegBuilder"/>, because no encoder
/// in common use produces one.
/// </para>
/// </remarks>
public class JpegDecoderHostileTests
{
    /// <summary>FS-12 §5's <c>RENDLIO_MAX_IMAGE_PIXELS</c> default, which this decoder takes as a backstop.</summary>
    private const long HundredMegapixels = 100_000_000L;

    /// <summary>The sample most field cases are patched out of: 4:4:4, one scan, no restart.</summary>
    private const string Baseline = "baseline-444-colour.jpg";

    [Fact]
    public void No_prefix_of_a_valid_file_escapes_as_anything_but_a_refusal_or_a_whole_image()
    {
        // Truncation at EVERY byte offset, which subsumes "at every marker boundary and inside the
        // entropy data" and needs no table of offsets to stay in step with the corpus. The claim is
        // the decoder's whole contract at once: a short file is refused, never returned as a part of
        // a picture and never as some other exception. The tail of the sweep does decode — the last
        // bytes of a JPEG are the padding of the final entropy byte and then EOI, and a missing EOI
        // over complete scans is a complete image, which JpegDecoder's remarks state as the
        // deliberate reading it is.
        byte[] whole = JpegPayloads.Case(Baseline);
        int decoded = 0;

        for (int length = 0; length < whole.Length; length++)
        {
            byte[] prefix = whole[..length];
            try
            {
                DecodedImage image = JpegDecoder.Decode(prefix, HundredMegapixels);
                decoded++;

                // A decode that happened must be the whole picture: FS-00 §10 admits refusing, not
                // inventing, so a short file must never come back as a raster with a hole in it.
                Assert.Equal(16, image.Width);
                Assert.Equal(16, image.Height);
                Assert.Equal(16 * 16 * 3, image.Rgb.Length);
            }
            catch (InvalidDataException)
            {
                // The declared refusal, and the only one.
            }
        }

        // The sweep has to have reached both answers, or it is measuring nothing: a build that
        // refused every prefix including the ones carrying every scan would pass an
        // "everything throws" assertion while being wrong about the tolerated missing EOI.
        Assert.InRange(decoded, 1, whole.Length - 1);
    }

    [Fact]
    public void Entropy_data_that_stops_mid_scan_is_refused_as_truncated()
    {
        // Cut inside the scan rather than at a marker, and derived from the file rather than
        // guessed at a fraction of its length: the tables are most of a small JPEG, so "three
        // quarters of the way in" would land in a DHT and refuse for a different reason while
        // still passing a test that only asked for a refusal. Halfway between the end of the scan
        // header and the EOI is entropy data on every sample in the corpus.
        byte[] whole = JpegPayloads.Case(Baseline);
        int sos = IndexOfMarker(whole, JpegBuilder.Sos);
        int entropy = sos + 2 + ((whole[sos + 2] << 8) | whole[sos + 3]);
        int cut = entropy + ((whole.Length - 2 - entropy) / 2);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(whole.AsSpan(0, cut), HundredMegapixels));

        Assert.Contains("truncated", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_frame_above_the_cap_is_refused_before_it_is_allocated_for()
    {
        // 65 535 x 65 535 is the largest frame SOFn's two 16-bit fields can state: 4.29 gigapixels,
        // which is 12 GB of RGB and, at 4:4:4, 51 GB of coefficients. The refusal is measured rather
        // than reasoned about, and the minimum over several rounds is taken for
        // PngDecoderHostileTests' reason — the first round pays for whatever the runtime happens to
        // initialise on the way in.
        byte[] jpeg = Patched(Baseline, JpegBuilder.Sof0, payload =>
        {
            payload[1] = 0xFF;
            payload[2] = 0xFF;
            payload[3] = 0xFF;
            payload[4] = 0xFF;
        });

        long cheapest = long.MaxValue;
        for (int round = 0; round < 8; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(jpeg, HundredMegapixels));
            cheapest = Math.Min(cheapest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(
            cheapest < 64 * 1024,
            "a refused 65535 x 65535 frame cost " + cheapest + " bytes of allocation.");

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(jpeg, HundredMegapixels));

        Assert.Contains("SOFn", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("4294836225 pixels", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_twelve_bit_sample_precision_is_refused_by_name()
    {
        // The extended and progressive processes admit 12-bit samples and this decoder implements
        // only the 8-bit half of them, so the refusal names the precision rather than the process —
        // FS-07 §6's fallback, and PdfImageFallback.JpegPrecision, both read the same way.
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(Patched(Baseline, JpegBuilder.Sof0, p => p[0] = 12), HundredMegapixels));

        Assert.Contains("SOFn", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("sample precision 12 bits", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sampling_factors_outside_T81_or_in_no_whole_ratio_are_refused_by_name()
    {
        // T.81 §B.2.2 admits 1 to 4. Within them, a component is laid over the frame by repeating each
        // of its samples, which needs a whole number of repeats: 2 beside 3 has none.
        InvalidDataException five = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(Patched(Baseline, JpegBuilder.Sof0, p => p[7] = 0x51), HundredMegapixels));
        Assert.Contains("SOFn", five.Message, StringComparison.Ordinal);
        Assert.Contains("sampling factors 5x1", five.Message, StringComparison.Ordinal);

        InvalidDataException ratio = Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(
            JpegWriter.Sampled([(3, 1), (2, 1), (1, 1)], [[0, 0, 0], [0, 0], [0]]),
            HundredMegapixels));
        Assert.Contains("2x1 beside the frame's 3x1", ratio.Message, StringComparison.Ordinal);

        // §B.2.3: ten blocks to an interleaved MCU. Four by four beside two is eighteen.
        InvalidDataException blocks = Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(
            JpegWriter.Sampled([(4, 4), (1, 1), (1, 1)], [new int[16], [0], [0]]),
            HundredMegapixels));
        Assert.Contains("holds 18 blocks", blocks.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_zero_extent_is_refused_by_name()
    {
        // T.81's DNL form, where Y is zero in SOFn and the height arrives after the first scan.
        // Refused rather than implemented, so that a file this decoder accepts is one
        // ImageHeader.TryRead also describes — its contract states a non-zero extent.
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(
                Patched(Baseline, JpegBuilder.Sof0, p =>
                {
                    p[1] = 0;
                    p[2] = 0;
                }),
                HundredMegapixels));

        Assert.Contains("SOFn", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("16 x 0 frame", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sixteen_bit_quantization_table_is_refused_by_name()
    {
        // Pq = 1 doubles every table entry's width and only the 12-bit processes use it, so a file
        // carrying one is refused at the table rather than read as an 8-bit table of half the
        // length — which would put the decoder 64 bytes out of step for the rest of the segment.
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(Patched(Baseline, JpegBuilder.Dqt, p => p[0] = 0x10), HundredMegapixels));

        Assert.Contains("DQT", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("16-bit quantization table", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_scan_naming_a_table_no_segment_defined_is_refused_by_name()
    {
        // Slot 3 is a legal selector and this file defines slots 0 and 1, so the refusal is about
        // the table being absent rather than the selector being out of range — the two are separate
        // messages because a fuzzer reaches them by different mutations.
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(Patched(Baseline, JpegBuilder.Sos, p => p[2] = 0x33), HundredMegapixels));

        Assert.Contains("SOS", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("which no DHT segment defined", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_restart_interval_whose_marker_is_not_there_is_refused_by_name()
    {
        // The restart sample's DRI is one MCU, so the first RST0 stands a few bytes into the scan.
        // Renaming it RST1 leaves the entropy data intact and the resynchronisation point where it
        // was — what is gone is the agreement about which interval has ended, which T.81 §B.2.1
        // makes the marker's whole job. A decoder that resynchronised on any RSTn would pass this
        // and would silently mis-order the MCUs of a file that had actually lost one.
        byte[] jpeg = JpegPayloads.Case("restart-420-colour.jpg");
        int at = IndexOfMarker(jpeg, 0xD0);
        Assert.True(at > 0, "the restart sample carries no RST0 to remove.");
        jpeg[at + 1] = 0xD1;

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(jpeg, HundredMegapixels));

        Assert.Contains("RST0", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_over_subscribed_Huffman_table_is_refused_by_name()
    {
        // Three codes of length one: a binary tree of depth one has two leaves, so the third code
        // T.81 §C.2's generation would assign does not exist. A decoder that built the table anyway
        // would read a value past the end of HUFFVAL for any input that reached it.
        byte[] counts = new byte[16];
        counts[0] = 3;

        byte[] jpeg = JpegBuilder.File(
            JpegBuilder.Segment(JpegBuilder.Dht, [0x00, .. counts, 0x01, 0x02, 0x03]),
            JpegBuilder.Frame(JpegBuilder.Sof0, 8, 8, 1));

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(jpeg, HundredMegapixels));

        Assert.Contains("DHT", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("over-subscribe", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_Huffman_table_declaring_more_than_256_codes_is_refused_by_name()
    {
        // 16 lengths x 255 codes is 4 080, and the value list that would follow is not there. The
        // count is checked against the format's own limit before the list is sliced, so the refusal
        // is about the table rather than about the segment ending.
        byte[] counts = new byte[16];
        Array.Fill(counts, (byte)255);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(
                JpegBuilder.File(JpegBuilder.Segment(JpegBuilder.Dht, [0x00, .. counts])),
                HundredMegapixels));

        Assert.Contains("DHT", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("admits at most 256", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(JpegBuilder.Sof3, "SOF3")]
    [InlineData(JpegBuilder.Sof5, "SOF5")]
    [InlineData(JpegBuilder.Sof9, "SOF9")]
    public void A_frame_outside_the_implemented_processes_is_refused_by_its_own_name(byte marker, string name)
    {
        // Lossless, hierarchical-differential and arithmetic: the three families ImageHeader already
        // separates, refused here by the same names so that a report reading "SOF9" and a decoder
        // message reading "SOF9" are about one thing.
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(
                JpegBuilder.File(JpegBuilder.Frame(marker, 8, 8, 3)),
                HundredMegapixels));

        Assert.Contains(name, refusal.Message, StringComparison.Ordinal);
        Assert.Contains("outside the Huffman-coded 8-bit processes", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void A_component_count_FS_07_has_no_row_for_is_refused_by_name(int components)
    {
        // Two components is a shape T.81 admits and no colour model this FS names; five and above
        // is out of the format's own frame-header arithmetic for any sensible file. Both are
        // refused rather than guessed at, because "which channel is which" would be the invention
        // CONTRIBUTING.md's first hard rule forbids.
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(
                JpegBuilder.File(JpegBuilder.Frame(JpegBuilder.Sof0, 8, 8, components)),
                HundredMegapixels));

        Assert.Contains("SOFn", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("components", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_frame_header_is_refused_rather_than_silently_replacing_the_first()
    {
        // A hierarchical stream carries more than one frame and this decoder does not implement
        // that mode. The refusal matters more than it looks: a build that took the second header
        // would discard every coefficient the scans behind the first had decoded and reconstruct a
        // frame with no scan, which is a rectangle of the level shift — a picture nothing in the
        // file asked for, arriving where a refusal was due.
        byte[] jpeg = JpegPayloads.Case(Baseline);
        byte[] second = JpegBuilder.Frame(JpegBuilder.Sof0, 8, 8, 1);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode([.. jpeg[..^2], .. second, 0xFF, 0xD9], HundredMegapixels));

        Assert.Contains("SOF0", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("second frame header", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_whole_files_concatenated_decode_as_the_first_and_a_second_SOI_inside_one_is_refused()
    {
        // Two readings of "a stream of two images", and they are not the same file. A JPEG ends at
        // its `EOI` — T.81 §B.2.1 — so bytes after one are not part of the image and the walk stops
        // before it ever sees the second `SOI`. That is the ordinary concatenation some scanners
        // produce, and decoding the first picture is the right answer rather than a tolerance.
        byte[] jpeg = JpegPayloads.Case(Baseline);
        DecodedImage first = JpegDecoder.Decode([.. jpeg, .. jpeg], HundredMegapixels);
        Assert.Equal(JpegDecoder.Decode(jpeg, HundredMegapixels).Rgb, first.Rgb);

        // A second `SOI` reached while the first image is still open is the other reading, and
        // there is no rule for it: the walk has a frame and tables in hand and is being told to
        // start over.
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode([.. jpeg[..^2], .. jpeg], HundredMegapixels));

        Assert.Contains("SOI", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("stream of two files", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Bytes_that_are_not_a_JPEG_are_refused_at_the_signature()
    {
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(Convert.FromBase64String(IrFixtures.OnePixelPngBase64), HundredMegapixels));

        Assert.Contains("SOI", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_with_a_frame_and_no_scan_is_refused_rather_than_returned_blank()
    {
        // A frame header describes a picture and codes none of it. Returning the level shift for
        // every sample would be a mid-grey rectangle nothing in the file asked for, which FS-00
        // §10 calls silent approximation.
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(
                JpegBuilder.File(JpegBuilder.Frame(JpegBuilder.Sof0, 8, 8, 1)),
                HundredMegapixels));

        Assert.Contains("SOS", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("no scan", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_with_no_frame_at_all_is_refused_by_name()
    {
        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(
                JpegBuilder.File(JpegBuilder.Segment(JpegBuilder.Com, "nothing here"u8)),
                HundredMegapixels));

        Assert.Contains("SOFn", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("no frame header", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_segment_whose_declared_length_runs_past_the_file_is_refused_by_name()
    {
        // The oldest image-parser bug there is: a length field read and trusted. Every segment this
        // decoder reads is bounded against the input before a byte of it is used, so the refusal
        // names the segment rather than surfacing as an IndexOutOfRangeException.
        byte[] jpeg = JpegPayloads.Case(Baseline);
        int at = IndexOfMarker(jpeg, JpegBuilder.Dqt);
        jpeg[at + 2] = 0xFF;
        jpeg[at + 3] = 0xFF;

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegDecoder.Decode(jpeg, HundredMegapixels));

        Assert.Contains("DQT", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("past the end of the file", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_single_byte_mutation_of_a_sample_is_a_refusal_or_a_whole_image()
    {
        // A cheap sweep with real teeth: one byte of the smallest sample set to each of four
        // values, at every offset. Nothing here checks what the pixels become — a mutated file is
        // a different picture and this decoder has no opinion about which — only that the two
        // answers the contract admits are the only two that come back, and that a decode which did
        // happen filled the whole raster its own header describes.
        byte[] whole = JpegPayloads.Case("progressive-grey.jpg");
        int decoded = 0;
        int mutations = 0;

        foreach (byte value in (byte[])[0x00, 0x01, 0x7F, 0xFF])
        {
            for (int at = 0; at < whole.Length; at++)
            {
                byte[] mutated = [.. whole];
                mutated[at] = value;
                mutations++;

                try
                {
                    DecodedImage image = JpegDecoder.Decode(mutated, HundredMegapixels);
                    decoded++;
                    Assert.Equal((long)image.Width * image.Height * 3, image.Rgb.Length);
                    Assert.Null(image.Alpha);
                    Assert.Equal((image.Width, image.Height), JpegDecoder.Verify(mutated, HundredMegapixels));
                }
                catch (InvalidDataException refusal)
                {
                    // The declared refusal, and the only one — and Verify, which makes no samples, has the
                    // same one: a JPEG is copied into a PDF on its word alone.
                    Assert.Equal(
                        refusal.Message,
                        Assert.Throws<InvalidDataException>(() => JpegDecoder.Verify(mutated, HundredMegapixels)).Message);
                }
            }
        }

        // The same control the truncation sweep above carries, and for the same reason: both
        // answers have to have been reached or the sweep measures half of what it claims. Without
        // it, a change that made every mutation refuse would leave the two assertions inside the
        // try block unexecuted and this test green while asserting nothing about a decode. The
        // bound is one either way rather than a measured split, because which mutations decode is
        // a property of the sample's bytes and would move under any re-encoding of it.
        Assert.InRange(decoded, 1, mutations - 1);
    }

    /// <summary>Copies a sample and rewrites one segment's payload in place.</summary>
    /// <param name="name">The sample to patch.</param>
    /// <param name="marker">Which segment, by marker byte.</param>
    /// <param name="patch">What to do to its payload — the bytes after the two-byte length.</param>
    /// <returns>The patched file.</returns>
    private static byte[] Patched(string name, byte marker, Action<byte[]> patch)
    {
        byte[] jpeg = JpegPayloads.Case(name);
        int at = IndexOfMarker(jpeg, marker);
        Assert.True(at > 0, $"'{name}' carries no FF {marker:X2} segment.");

        int length = (jpeg[at + 2] << 8) | jpeg[at + 3];
        byte[] payload = jpeg[(at + 4)..(at + 2 + length)];
        patch(payload);
        payload.CopyTo(jpeg, at + 4);
        return jpeg;
    }

    /// <summary>Finds the first <c>FF &lt;marker&gt;</c> pair, walking segments rather than scanning.</summary>
    /// <param name="jpeg">The file.</param>
    /// <param name="marker">The marker byte.</param>
    /// <returns>The index of the <c>FF</c>, or −1.</returns>
    /// <remarks>
    /// A plain byte scan would find the pair inside a quantization table or inside entropy data as
    /// readily as in a marker position, and a patch applied there would be testing the decoder's
    /// tolerance of a corrupted table while claiming to test a field. So the walk is the format's:
    /// segments are stepped over by their declared length, and the entropy data after <c>SOS</c> is
    /// scanned only for the restart markers a caller asks for by name.
    /// </remarks>
    private static int IndexOfMarker(byte[] jpeg, byte marker)
    {
        int at = 2;
        bool inScan = false;

        while (at < jpeg.Length - 1)
        {
            if (jpeg[at] != 0xFF)
            {
                at++;
                continue;
            }

            byte candidate = jpeg[at + 1];
            if (candidate == marker)
            {
                return at;
            }

            if (inScan || candidate is 0x00 or 0xFF || (candidate >= 0xD0 && candidate <= 0xD9))
            {
                at += 2;
                continue;
            }

            inScan = candidate == JpegBuilder.Sos;
            at += 2 + ((jpeg[at + 2] << 8) | jpeg[at + 3]);
        }

        return -1;
    }
}
