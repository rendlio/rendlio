using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §6's table, read back out of the documents the two image fixtures produce:
/// <c>PDF/image-jpeg-passthrough</c> for row 1 and the fallback OPEN-26 owns, and
/// <c>PDF/image-png-alpha</c> for rows 3 and 4.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every claim about a stream is made over the produced file and inflated by a decoder this
/// repository did not write.</b> Row 1's whole content is "the bytes are the same bytes", which is
/// only worth asserting at the far end: comparing <c>PdfImageXObject.Data</c> with the payload would
/// compare a field with the field it was assigned from. <see cref="PdfStreams.StreamBytes"/> walks
/// the saved document and hands back exactly the <c>/Length</c> bytes between <c>stream</c> and
/// <c>endstream</c>, so what is compared is what a viewer will read.
/// </para>
/// <para>
/// <b>The report claims are made through <see cref="PdfImageReport.Record"/> and a real
/// <see cref="ReportBuilder"/>.</b> FS-07 §1 keeps the seam free of a report, so the occurrence and
/// the warning are a second step — and a test that read <c>ImageOutcomes</c> alone would assert the
/// emitter's tally rather than the entries FS-09 asks for.
/// </para>
/// </remarks>
public class ImageFixtureTests
{
    /// <summary>The fixture whose payloads are JPEGs — FS-07 §6 row 1 and OPEN-26's fallback.</summary>
    private const string JpegFixture = "PDF/image-jpeg-passthrough";

    /// <summary>The fixture whose payloads are PNGs — FS-07 §6 rows 3 and 4.</summary>
    private const string PngFixture = "PDF/image-png-alpha";

    /// <summary>Both, for the claims §6 makes about every XObject this front writes.</summary>
    public static TheoryData<string> Fixtures => [JpegFixture, PngFixture];

    /// <summary>Both fixtures under both conformance profiles — §7 row 8's "no code path" discipline.</summary>
    public static TheoryData<string, PdfProfile> FixturesAndProfiles => new()
    {
        { JpegFixture, PdfProfile.Pdf17 },
        { JpegFixture, PdfProfile.PdfA2b },
        { PngFixture, PdfProfile.Pdf17 },
        { PngFixture, PdfProfile.PdfA2b },
    };

    [Fact]
    public void The_jpeg_XObjects_stream_is_the_source_bytes_byte_for_byte()
    {
        // FS-07 §6 row 1, at the far end: "bytes copied verbatim — no recompression". The payload is
        // read out of the committed fixture and the stream out of the produced file, so nothing in
        // between is shared with the code that wrote it.
        DocumentIr document = PdfEmission.Input(JpegFixture);
        var file = new PdfFile(PdfEmission.Emit(JpegFixture));

        // Two image objects now that row 2 lands — the passthrough and the transcoded CMYK one —
        // so the row-1 claim is made over the one whose filter row 1 names. Picking it by filter
        // rather than by object number is what keeps this test about row 1 and not about §8.3's
        // ordering, which Fs07ObjectOrderTests owns.
        PdfObject image = Assert.Single(
            ImageObjects(file),
            candidate => string.Equals(candidate.Name("/Filter"), "DCTDecode", StringComparison.Ordinal));

        Assert.Equal(document.Images[0].Bytes, PdfStreams.StreamBytes(file, image));
    }

    [Fact]
    public void The_jpeg_XObject_states_the_headers_own_width_height_and_colour_space()
    {
        // The entry describes the frame rather than the rectangle: §6 row 1 writes an XObject and
        // §4's `cm` is what scales it, so a build that had taken the dimensions from the op would
        // produce an 72 x 72 entry for an 8 x 8 picture and still look right at this one size.
        var file = new PdfFile(PdfEmission.Emit(JpegFixture));
        PdfObject image = Assert.Single(
            ImageObjects(file),
            candidate => string.Equals(candidate.Name("/Filter"), "DCTDecode", StringComparison.Ordinal));

        Assert.Equal("XObject", image.Name("/Type"));
        Assert.Equal("Image", image.Name("/Subtype"));
        Assert.Equal(8, Integer(image, "/Width"));
        Assert.Equal(8, Integer(image, "/Height"));
        Assert.Equal("DeviceGray", image.Name("/ColorSpace"));
        Assert.Equal(8, Integer(image, "/BitsPerComponent"));
        Assert.DoesNotContain("/SMask", image.Body, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(FixturesAndProfiles))]
    public void No_image_XObject_carries_an_interpolate_alternates_or_OPI_entry(string fixtureId, PdfProfile profile)
    {
        // FS-07 §6's "what an image XObject carries, and what it deliberately does not", which is §7
        // row 8's discipline applied to §6: the emitter has no code path for what ISO 19005-2
        // §6.2.4 and §6.2.8 restrict, so none of them is written under Pdf17 either.
        var file = new PdfFile(PdfEmission.Emit(fixtureId, profile));

        foreach (PdfObject image in ImageObjects(file))
        {
            Assert.DoesNotContain("/Interpolate", image.Body, StringComparison.Ordinal);
            Assert.DoesNotContain("/Alternates", image.Body, StringComparison.Ordinal);
            Assert.DoesNotContain("/OPI", image.Body, StringComparison.Ordinal);
            Assert.DoesNotContain("/Decode", image.Body, StringComparison.Ordinal);
            Assert.DoesNotContain("JPXDecode", image.Body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_CMYK_jpeg_is_decoded_to_RGB_flate_and_reported_as_a_transcode()
    {
        // FS-07 §6 row 2, at the far end and on every half of it: the XObject is /DeviceRGB
        // FlateDecode, its samples are the decoder's own buffer, the op draws it, and the report
        // carries W7003 at `info` with `rendered` rather than `unsupported`. The row was OPEN-26's
        // documented fallback until RE-1249 landed Rendlio.Ir.JpegDecoder; this test is the
        // fallback's replacement and asserts the opposite of what it used to.
        DocumentIr document = PdfEmission.Input(JpegFixture);
        var file = new PdfFile(PdfEmission.Emit(JpegFixture));

        PdfObject transcoded = Assert.Single(
            ImageObjects(file),
            candidate => string.Equals(candidate.Name("/Filter"), "FlateDecode", StringComparison.Ordinal));

        Assert.Equal("DeviceRGB", transcoded.Name("/ColorSpace"));
        Assert.Equal(8, Integer(transcoded, "/Width"));
        Assert.Equal(8, Integer(transcoded, "/Height"));
        Assert.Equal(8, Integer(transcoded, "/BitsPerComponent"));

        // No /SMask: no coding process T.81 defines carries an alpha channel, so §6 row 4's
        // distinction does not arise on this route however the payload was authored.
        Assert.DoesNotContain("/SMask", transcoded.Body, StringComparison.Ordinal);

        // The stream IS the decode, inflated by a reader that is not this front's compressor. Every
        // coefficient of the fixture's four blocks is zero, so every stored sample is the level
        // shift and row 2's conversion is (128 x 128 + 127) / 255 = 64 on all three channels —
        // arithmetic a reader can check without running a decoder.
        DecodedImage decoded = JpegDecoder.Decode(document.Images[1].Bytes, PdfImageXObject.MaxPixels);
        Assert.Equal(decoded.Rgb, PdfStreams.Inflate(PdfStreams.StreamBytes(file, transcoded)));
        Assert.All(decoded.Rgb, sample => Assert.Equal(64, sample));

        Assert.Contains("/Im1 Do", PageStream(file), StringComparison.Ordinal);
    }

    [Fact]
    public void The_transcode_and_the_fallback_are_both_recorded_and_neither_is_an_exception()
    {
        // The report half of the two rows this fixture now separates: images[1] is drawn and
        // carries W7003 at `info`, images[2] is not and carries W7006 at `warn` with one
        // `unsupported` occurrence. FS-00 §10's rule is the reason the document below finishes at
        // all, and the reason the fallback is still a row of this fixture rather than a unit test:
        // a decoder landing must not take the whole not-drawn chain out of the end-to-end suite.
        DocumentIr document = PdfEmission.Input(JpegFixture);
        using var emitter = new PdfSharpEmitter(document);
        PdfEmission.Play(
            document,
            PdfEmission.DeterministicMeta(document),
            deterministic: true,
            emitter,
            SpecFixtures.PayloadsFor(document));

        Assert.Equal(3, document.Images.Count);
        Assert.Equal(
            [PdfImageFallback.None, PdfImageFallback.None, PdfImageFallback.JpegPrecision],
            emitter.ImageOutcomes.Select(static outcome => outcome.Fallback));

        ReportBuilder report = Report();
        PdfImageReport.Record(emitter.ImageOutcomes, report);
        CompatibilityReport built = Seal(report);

        FeatureEntry rendered = Assert.Single(
            built.Features,
            entry => string.Equals(entry.Id, Features.F_PDF_Images, StringComparison.Ordinal)
                && entry.Status == FeatureStatus.Rendered);
        Assert.Equal(2, rendered.Count);

        FeatureEntry unsupported = Assert.Single(
            built.Features,
            entry => string.Equals(entry.Id, Features.F_PDF_Images, StringComparison.Ordinal)
                && entry.Status == FeatureStatus.Unsupported);
        Assert.Equal(1, unsupported.Count);
        Assert.NotNull(unsupported.Detail);

        ReportWarning transcode = Assert.Single(
            built.Warnings,
            row => string.Equals(row.Code, PdfWarnings.ImageTranscoded, StringComparison.Ordinal));
        Assert.Equal(WarningSeverity.Info, transcode.Severity);
        Assert.Equal("Image '1' transcoded (jpeg-cmyk → rgb).", transcode.Message);

        ReportWarning notDrawn = Assert.Single(
            built.Warnings,
            row => string.Equals(row.Code, PdfWarnings.ImageNotDrawn, StringComparison.Ordinal));
        Assert.Equal(WarningSeverity.Warn, notDrawn.Severity);
        Assert.Equal(
            "Image '2' not drawn: it is a JPEG whose samples are not 8-bit, which DCTDecode does "
            + "not carry and this build does not decode.",
            notDrawn.Message);
    }

    [Fact]
    public void The_same_payload_drawn_twice_is_one_XObject_and_two_Do_operators()
    {
        // The fixture draws images[0] at two sizes. One XObject per images[] entry is what §6 and
        // §8.3 say; one per op would be a file twice the size whose second copy no clause asks for.
        var file = new PdfFile(PdfEmission.Emit(JpegFixture));
        string stream = PageStream(file);

        Assert.Single(
            ImageObjects(file),
            candidate => string.Equals(candidate.Name("/Filter"), "DCTDecode", StringComparison.Ordinal));
        Assert.Equal(2, Regex.Count(stream, @"^/Im0 Do$", RegexOptions.Multiline));
    }

    [Fact]
    public void The_page_names_only_the_images_it_drew()
    {
        // The /XObject half of FS-07 §4's `/Im<id>`: the key is the image's own id, and an image
        // that took §6's fallback is in neither the resources nor the file.
        var file = new PdfFile(PdfEmission.Emit(JpegFixture));
        PdfObject page = Assert.Single(
            file.Objects,
            candidate => string.Equals(candidate.Type, "Page", StringComparison.Ordinal));

        Assert.Contains("/XObject", page.Body, StringComparison.Ordinal);
        Assert.Contains("/Im0 ", page.Body, StringComparison.Ordinal);
        Assert.Contains("/Im1 ", page.Body, StringComparison.Ordinal);

        // images[2] is the 12-bit frame: FS-07 §6's fallback, so it reaches neither the resources
        // nor the file. It is the reason this test still has a negative half to assert now that
        // row 2 draws the CMYK payload the negative used to be about.
        Assert.DoesNotContain("/Im2 ", page.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void The_alpha_PNGs_XObject_carries_an_SMask_whose_samples_are_the_decoders_alpha()
    {
        // FS-07 §6 row 4, at the far end, and the tie that makes §11's PDF-PNG agreement a property
        // of one decode: the two streams in the file are PngDecoder's own two buffers, deflated.
        DocumentIr document = PdfEmission.Input(PngFixture);
        var file = new PdfFile(PdfEmission.Emit(PngFixture));

        DecodedImage decoded = PngDecoder.Decode(document.Images[0].Bytes, PdfImageXObject.MaxPixels);
        Assert.NotNull(decoded.Alpha);

        PdfObject image = ImageWithWidth(file, decoded.Width, withSoftMask: true);
        Assert.Equal("FlateDecode", image.Name("/Filter"));
        Assert.Equal(decoded.Rgb, PdfStreams.Inflate(PdfStreams.StreamBytes(file, image)));

        PdfObject mask = file.Object(Reference(image, "/SMask"));
        Assert.Equal(decoded.Alpha, PdfStreams.Inflate(PdfStreams.StreamBytes(file, mask)));
    }

    [Fact]
    public void The_SMask_is_DeviceGray_at_the_images_own_pixel_size()
    {
        // ISO 32000-1 §11.6.5.3: a soft mask is a one-component image of the same extent. A mask
        // carrying a mask would be the nested transparency §7 row 9 restricts.
        var file = new PdfFile(PdfEmission.Emit(PngFixture));
        PdfObject image = ImageWithWidth(file, 2, withSoftMask: true);
        PdfObject mask = file.Object(Reference(image, "/SMask"));

        Assert.Equal("XObject", mask.Name("/Type"));
        Assert.Equal("Image", mask.Name("/Subtype"));
        Assert.Equal("DeviceGray", mask.Name("/ColorSpace"));
        Assert.Equal(8, Integer(mask, "/BitsPerComponent"));
        Assert.Equal(Integer(image, "/Width"), Integer(mask, "/Width"));
        Assert.Equal(Integer(image, "/Height"), Integer(mask, "/Height"));
        Assert.DoesNotContain("/SMask", mask.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_SMask_is_the_object_immediately_after_the_image_it_masks()
    {
        // FS-07 §8.3's images slot as this change extends it. Asserted as adjacency rather than as
        // two absolute numbers, which is what the clause constrains — Fs07TraversalOrder's remarks
        // carry that reading for every slot.
        var file = new PdfFile(PdfEmission.Emit(PngFixture));
        PdfObject image = ImageWithWidth(file, 2, withSoftMask: true);

        Assert.Equal(image.Number + 1, Reference(image, "/SMask"));

        // And the unmasked image comes after the pair, because images[1] follows images[0].
        PdfObject plain = ImageWithWidth(file, 2, withSoftMask: false);
        Assert.Equal(image.Number + 2, plain.Number);
    }

    [Fact]
    public void A_16_bit_PNG_is_reduced_and_raises_exactly_one_W7003()
    {
        // FS-07 §6 row 3: "16-bit reduced to 8-bit with W7003", and nothing for the alpha image
        // beside it — a per-PNG warning would fire on every image in the tree and say nothing.
        DocumentIr document = PdfEmission.Input(PngFixture);
        using var emitter = new PdfSharpEmitter(document);
        _ = PdfEmission.Play(
            document,
            PdfEmission.DeterministicMeta(document),
            deterministic: true,
            emitter,
            SpecFixtures.PayloadsFor(document));

        Assert.Equal(
            [PdfImageFallback.None, PdfImageFallback.None],
            emitter.ImageOutcomes.Select(static outcome => outcome.Fallback));

        ReportBuilder report = Report();
        PdfImageReport.Record(emitter.ImageOutcomes, report);
        CompatibilityReport built = Seal(report);

        ReportWarning warning = Assert.Single(
            built.Warnings,
            row => string.Equals(row.Code, PdfWarnings.ImageTranscoded, StringComparison.Ordinal));

        Assert.Equal(WarningSeverity.Info, warning.Severity);
        Assert.Equal("Image '1' transcoded (png16 → png8).", warning.Message);

        // Both images are drawn, so both are `rendered` — the reduction row 3 specifies is not a
        // deviation from the rule, it IS the rule.
        FeatureEntry images = Assert.Single(
            built.Features,
            entry => string.Equals(entry.Id, Features.F_PDF_Images, StringComparison.Ordinal));

        Assert.Equal(FeatureStatus.Rendered, images.Status);
        Assert.Equal(2, images.Count);
    }

    [Fact]
    public void The_16_bit_reduction_in_the_file_is_the_one_the_fixtures_readme_tabulates()
    {
        // OPEN-22's value in force, read off the produced document rather than off the decoder: the
        // first sample is 0x00FF, which truncates to 0x00 and rounds to 0x01, so this is the one
        // assertion in the tree that can tell the row's two candidates apart end to end.
        var file = new PdfFile(PdfEmission.Emit(PngFixture));
        PdfObject plain = ImageWithWidth(file, 2, withSoftMask: false);

        Assert.Equal<byte>(
            [0x00, 0xFF, 0x80, 0x01, 0x01, 0x00, 0xFF, 0x00, 0x7F, 0x12, 0xAB, 0xFE],
            PdfStreams.Inflate(PdfStreams.StreamBytes(file, plain)));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Playing_the_input_reproduces_the_golden_content_stream(string fixtureId)
    {
        // FS-07 §4's Image row and §3's placement matrix, as operator text, through the same
        // playback seam the shipped emitter drives.
        string golden = Encoding.UTF8.GetString(
            SpecFixtures.ReadAllBytes(fixtureId + "/" + PdfEmission.GoldenFileName));

        Assert.Equal(golden, OperatorText(fixtureId));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Playing_the_input_under_a_hostile_number_culture_reproduces_the_golden(string fixtureId)
    {
        // `-72` and `108` carry no decimal separator, but the `cm` row shares PdfOperands with the
        // colour row above it, and a culture that spelled `1,0000` would produce five operands where
        // `rg` declares three. The same guard every fixture in this assembly takes.
        string golden = Encoding.UTF8.GetString(
            SpecFixtures.ReadAllBytes(fixtureId + "/" + PdfEmission.GoldenFileName));

        HostileCulture.Run(() => Assert.Equal(golden, OperatorText(fixtureId)));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void A_golden_is_committed_with_LF_endings_and_no_BOM(string fixtureId)
    {
        // A CRLF golden matches on a Windows checkout and fails on Linux, in files the repo-wide
        // format gate does not read.
        byte[] bytes = SpecFixtures.ReadAllBytes(fixtureId + "/" + PdfEmission.GoldenFileName);

        Assert.False(
            bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
            "the golden starts with a UTF-8 BOM");
        Assert.DoesNotContain<byte>((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_input_is_a_valid_IR_document(string fixtureId)
    {
        // Checked in this assembly so the fixture does not depend on another one's discovery still
        // finding it.
        IrValidationResult result = IrValidator.Validate(PdfEmission.Input(fixtureId));

        Assert.Empty(result.Errors);
    }

    [Fact]
    public void The_inputs_are_the_payloads_their_readmes_describe()
    {
        // The firing control for every assertion above: a fixture whose images had been replaced
        // with something else would still produce a self-consistent document, and only this reads
        // the committed bytes against what the READMEs say they are.
        DocumentIr jpeg = PdfEmission.Input(JpegFixture);
        DocumentIr png = PdfEmission.Input(PngFixture);

        Assert.Equal(331, jpeg.Images[0].Bytes.Length);
        Assert.Equal(346, jpeg.Images[1].Bytes.Length);
        Assert.Equal(331, jpeg.Images[2].Bytes.Length);
        Assert.Equal(86, png.Images[0].Bytes.Length);
        Assert.Equal(94, png.Images[1].Bytes.Length);

        foreach (IrImage image in jpeg.Images)
        {
            Assert.True(ImageHeader.TryRead(image.Bytes, out ImageHeader header), "unreadable JPEG header");
            Assert.Equal(ImageCodec.Jpeg, header.Codec);
            Assert.Equal(8, header.Width);
            Assert.Equal(8, header.Height);
        }

        // images[2] is images[0] with two bytes changed — the frame marker and the precision — so
        // the two are the same length and only the header separates them. That is what the README
        // says it is, and it is the whole of why it takes the fallback.
        foreach (int drawn in new[] { 0, 1 })
        {
            Assert.True(ImageHeader.TryRead(jpeg.Images[drawn].Bytes, out ImageHeader header));
            Assert.Equal(8, header.JpegPrecision);
            Assert.Equal(JpegProcess.Baseline, header.JpegProcess);
        }

        Assert.True(ImageHeader.TryRead(jpeg.Images[2].Bytes, out ImageHeader twelveBit));
        Assert.Equal(12, twelveBit.JpegPrecision);
        Assert.Equal(JpegProcess.Extended, twelveBit.JpegProcess);
        Assert.Equal(1, twelveBit.Components);

        foreach (IrImage image in png.Images)
        {
            Assert.True(ImageHeader.TryRead(image.Bytes, out ImageHeader header), "unreadable PNG header");
            Assert.Equal(ImageCodec.Png, header.Codec);
            Assert.Equal(2, header.Width);
            Assert.Equal(2, header.Height);
            Assert.False(header.Interlaced);
        }

        Assert.True(ImageHeader.TryRead(jpeg.Images[1].Bytes, out ImageHeader cmyk));
        Assert.Equal(4, cmyk.Components);
        Assert.Equal(0, cmyk.JpegAdobeApp14);

        Assert.True(ImageHeader.TryRead(png.Images[0].Bytes, out ImageHeader alpha));
        Assert.True(alpha.HasAlpha);
        Assert.Equal(8, alpha.BitDepth);

        Assert.True(ImageHeader.TryRead(png.Images[1].Bytes, out ImageHeader deep));
        Assert.False(deep.HasAlpha);
        Assert.Equal(16, deep.BitDepth);
    }

    /// <summary>One fixture's operator text, played through the real seam into the content harness.</summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <returns>The one page's stream text.</returns>
    private static string OperatorText(string fixtureId)
    {
        DocumentIr document = PdfEmission.Input(fixtureId);
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));

        _ = IrPlayback.Play(
            document,
            emitter,
            PdfEmission.DeterministicMeta(document),
            PdfProfile.Pdf17,
            SpecFixtures.PayloadsFor(document));

        return Assert.Single(emitter.Pages);
    }

    /// <summary>The one page's inflated content stream, out of a produced document.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The operator text.</returns>
    private static string PageStream(PdfFile file) =>
        PdfStreams.InflateToText(PdfStreams.StreamBytes(file, Assert.Single(PdfStreams.PageContents(file))));

    /// <summary>Every image XObject of a produced file, in object order — masks excluded.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The objects whose <c>/Subtype</c> is <c>/Image</c> and which no image references as its mask.</returns>
    private static IReadOnlyList<PdfObject> ImageObjects(PdfFile file)
    {
        List<PdfObject> images = [.. file.Objects.Where(static candidate =>
            candidate.Body.Contains("/Subtype /Image", StringComparison.Ordinal)
            || candidate.Body.Contains("/Subtype/Image", StringComparison.Ordinal))];

        HashSet<int> masks = [.. images
            .Select(static image => MaskReference(image))
            .Where(static reference => reference is not null)
            .Select(static reference => reference!.Value)];

        return [.. images.Where(image => !masks.Contains(image.Number)).OrderBy(static image => image.Number)];
    }

    /// <summary>The image XObject of a given pixel width, with or without a mask.</summary>
    /// <param name="file">The file.</param>
    /// <param name="width">The <c>/Width</c> to match.</param>
    /// <param name="withSoftMask">Whether the wanted object carries an <c>/SMask</c>.</param>
    /// <returns>The single match.</returns>
    private static PdfObject ImageWithWidth(PdfFile file, int width, bool withSoftMask) => Assert.Single(
        ImageObjects(file),
        image => Integer(image, "/Width") == width
            && (MaskReference(image) is not null) == withSoftMask);

    /// <summary>The object number one image's <c>/SMask</c> points at, or <see langword="null"/>.</summary>
    /// <param name="image">The image XObject.</param>
    /// <returns>The object number, or <see langword="null"/> when there is no mask.</returns>
    private static int? MaskReference(PdfObject image)
    {
        Match match = Regex.Match(image.Body, @"/SMask\s+(\d+)\s+\d+\s+R", RegexOptions.None);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>One indirect reference of an object, refusing a missing one.</summary>
    /// <param name="holder">The object holding the entry.</param>
    /// <param name="key">The entry's key.</param>
    /// <returns>The object number referenced.</returns>
    private static int Reference(PdfObject holder, string key)
    {
        Match match = Regex.Match(holder.Body, Regex.Escape(key) + @"\s+(\d+)\s+\d+\s+R", RegexOptions.None);
        Assert.True(match.Success, $"object {holder.Number} names no {key}: {holder.Body}");

        return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>One integer entry of a dictionary, refusing a missing one.</summary>
    /// <param name="holder">The object holding the entry.</param>
    /// <param name="key">The entry's key.</param>
    /// <returns>The value.</returns>
    private static int Integer(PdfObject holder, string key)
    {
        Match match = Regex.Match(holder.Body, Regex.Escape(key) + @"\s+(-?\d+)", RegexOptions.None);
        Assert.True(match.Success, $"object {holder.Number} names no {key}: {holder.Body}");

        return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>A builder carrying the FS-07 message table, which is what <see cref="PdfImageReport"/> needs.</summary>
    /// <returns>The builder.</returns>
    private static ReportBuilder Report() => new(PdfWarnings.Messages);

    /// <summary>
    /// Seals a builder into a report, in <see cref="ReportMode.Diagnose"/> so the
    /// <c>rendered</c> occurrences are kept — <see cref="ReportBuilder.Build"/> drops them in
    /// convert mode (FS-09 §6), and this suite asserts on them.
    /// </summary>
    /// <param name="builder">The accumulator.</param>
    /// <returns>The report.</returns>
    /// <remarks>The envelope is <c>PdfSizeBudgetTests.Seal</c>'s, carrying nothing that varies per run.</remarks>
    private static CompatibilityReport Seal(ReportBuilder builder) =>
        builder.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(
                "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
                0,
                "input.ir.json"),
            new JsonObject(),
            ReportMode.Diagnose,
            PageCount: 1,
            FormulaReport.None,
            Timings.Zero));
}
