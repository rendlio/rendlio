using System.Globalization;
using Rendlio.Ir;
using Rendlio.Ir.Tests;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Images.Tests;

/// <summary>
/// FS-01 §2.1's raster half through the images module (RE-1253): what an anchored BMP, GIF or TIFF
/// becomes on the model, what the report says about it — and about one only a group's pictures
/// embed — and FS-12 §11's guard and registration around its decode.
/// </summary>
/// <remarks>
/// <para><b>Driven like the rest of this assembly</b> — a real container through the real part
/// graph and intake (<see cref="MediaRun"/>) — and, where a rule is about a call that must or must
/// not happen, over <see cref="TranscodeSeams"/> that log each call against the run's real
/// governor. The registration is the governor's own <see cref="ResourceGovernor.AddTrackedNativeBytes"/>
/// in every case but one: the memory refusal, whose double throws exactly what the governor throws.</para>
/// <para><b>The rasters are the decoders' own test writers'</b> (<c>Rendlio.Ir.Tests</c>'
/// <see cref="BmpWriter"/>, <see cref="GifWriter"/>, <see cref="TiffWriter"/>, compiled in), and the
/// three the fixture carries are read out of the committed package, never off its generator.</para>
/// </remarks>
public sealed class MediaTranscodeTests
{
    private const string Sheet = "Rasters";

    private const string Fixture = "IMG/raster-transcode";

    /// <summary>What a 2 × 2 transcode registers: four pixels at the route's sixteen bytes.</summary>
    private const long TwoByTwo = 4 * MediaNormalisation.TranscodeBytesPerPixel;

    /// <summary>The log line a 2 × 2 transcode's registration writes.</summary>
    private static readonly string Track = Invariant($"track {TwoByTwo}");

    /// <summary>The log line the same transcode's release writes.</summary>
    private static readonly string Release = Invariant($"track {-TwoByTwo}");

    /// <summary>
    /// Each fixture part, the token W4101 names its format by, and the SHA-256 of the PNG it
    /// re-encodes to — the three constants <c>PngEncoderTests</c> pinned before this stage existed,
    /// restated so the stage is held to them from its own side.
    /// </summary>
    public static TheoryData<string, string, string> FixtureParts => new()
    {
        { "xl/media/image1.bmp", "bmp", "f41d16af12631c91bf16091d4ed0ebcd9dab7331836a79e77a7d0eb938618276" },
        { "xl/media/image2.gif", "gif", "f1da54bb5dade0515f330a0bc1947a6a0e383b90102d540d02dbf89d476cdb52" },
        { "xl/media/image3.tif", "tiff", "92a91d9f0502f1719c68bee048ea231b2ca6f6f5da9df98a7766ee3e8f78ae1e" },
    };

    /// <summary>
    /// Each fixture part is one media entry: a PNG, 2 × 2 and opaque, whose bytes are the pinned
    /// re-encode — which is what makes the golden's <c>images[]</c> writable rather than discovered.
    /// </summary>
    [Theory]
    [MemberData(nameof(FixtureParts))]
    public void Each_fixture_raster_is_admitted_as_the_pinned_PNG(string part, string codec, string sha256)
    {
        MediaRunResult run = MediaRun.OfFixture(Fixture);
        MediaImage image = run.Media[part];

        // And the one W4101 about it names the format it was transcoded from.
        run.Warnings.Where(warning => warning.Location?.ObjectId == part).ShouldHaveSingleItem()
            .Message.ShouldBe($"Image '{part}' transcoded ({codec} → png).");

        image.PartName.ShouldBe(part);
        image.Codec.ShouldBe("png");
        image.Width.ShouldBe(2);
        image.Height.ShouldBe(2);
        image.HasAlpha.ShouldBeFalse();
        MediaRun.Sha256(image.Bytes).ShouldBe(sha256);
    }

    /// <summary>
    /// The PNGs carry the pixels the fixture's README records — read back through
    /// <see cref="PngDecoder"/>, which was written against PNG 1.2 and not against the encoder, so
    /// the claim "lossless" is checked by an independent reader.
    /// </summary>
    [Fact]
    public void The_fixture_PNGs_hold_the_pixels_its_README_records()
    {
        IReadOnlyDictionary<string, MediaImage> media = MediaRun.OfFixture(Fixture).Media;

        // Red over blue: the BMP stores its rows bottom-up, so a decoder that ignored that is
        // visibly wrong here.
        Pixels(media["xl/media/image1.bmp"]).ShouldBe(["ff0000", "ff0000", "0000ff", "0000ff"]);

        // Indices 0 1 1 0 over a black/white table: not symmetric under transposition.
        Pixels(media["xl/media/image2.gif"]).ShouldBe(["000000", "ffffff", "ffffff", "000000"]);

        // The ramp 00 40 80 FF, min-is-black.
        Pixels(media["xl/media/image3.tif"]).ShouldBe(["000000", "404040", "808080", "ffffff"]);
    }

    /// <summary>
    /// The fixture's report: <b>W4101</b> three times at info, <c>F-IMG-transcode</c>
    /// <c>rendered</c> three times, and nothing else — no W4103, no other grade, exit 0.
    /// </summary>
    [Fact]
    public void The_fixture_reports_three_transcodes_and_nothing_else()
    {
        MediaRunResult run = MediaRun.OfFixture(Fixture);

        run.Warnings.Select(static warning => (warning.Code, warning.Severity, warning.Message)).ShouldBe(
        [
            (ParseWarnings.ImageTranscoded, WarningSeverity.Info, "Image 'xl/media/image1.bmp' transcoded (bmp → png)."),
            (ParseWarnings.ImageTranscoded, WarningSeverity.Info, "Image 'xl/media/image2.gif' transcoded (gif → png)."),
            (ParseWarnings.ImageTranscoded, WarningSeverity.Info, "Image 'xl/media/image3.tif' transcoded (tiff → png)."),
        ]);

        // Located by the part, as every other §2.1 media row is: no sheet, the OPC name as objectId.
        run.Warnings.ShouldAllBe(static warning => warning.Location != null && warning.Location.Sheet == null);

        FeatureEntry rendered = run.Diagnosed(Features.F_IMG_Transcode, FeatureStatus.Rendered);
        rendered.Count.ShouldBe(3);
        rendered.Locations.Select(static location => location.ObjectId)
            .ShouldBe(["xl/media/image1.bmp", "xl/media/image2.gif", "xl/media/image3.tif"]);
        rendered.Detail.ShouldBe(MediaNormalisation.TranscodedDetail);

        // FS-09 §3: a conversion's report drops `rendered`, so the convert-mode reading carries no
        // F-IMG-transcode entry at all — and FS-09 §4's floor keeps three info warnings at exit 0.
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode);
        run.Diagnosis.Features.Where(static entry => entry.Id == Features.F_IMG_Transcode)
            .ShouldHaveSingleItem();
        run.ExitCode.ShouldBe(0);
    }

    /// <summary>FS-00 §3 R4: two passes over the fixture admit byte-identical payloads.</summary>
    [Fact]
    public void Two_runs_admit_byte_identical_payloads()
    {
        IReadOnlyDictionary<string, MediaImage> first = MediaRun.OfFixture(Fixture).Media;
        IReadOnlyDictionary<string, MediaImage> second = MediaRun.OfFixture(Fixture).Media;

        foreach ((string part, MediaImage image) in first)
        {
            second[part].Bytes.ToArray().ShouldBe(image.Bytes.ToArray(), part);
        }
    }

    /// <summary>
    /// FS-12 §11 item 3, in order: the decode's bytes are registered with the run's own governor
    /// before the decoder runs — it holds them while the decoder works — and released after.
    /// </summary>
    [Fact]
    public void Each_decode_is_registered_before_it_runs_and_released_after()
    {
        var log = new List<string>();
        ResourceGovernor? observed = null;

        MediaRunResult run = MediaRun.OfFixture(
            Fixture,
            seams: governor =>
            {
                observed = governor;
                return Watched(governor, log);
            });

        run.Media.Count.ShouldBe(3);
        log.ShouldBe(
        [
            Track, Decoding("bmp"), Release,
            Track, Decoding("gif"), Release,
            Track, Decoding("tiff"), Release,
        ]);

        observed.ShouldNotBeNull().TrackedNativeBytes.ShouldBe(0);
    }

    /// <summary>A decode the decoder refuses releases its registration all the same.</summary>
    [Fact]
    public void A_refused_decode_releases_its_registration_too()
    {
        var log = new List<string>();

        MediaRun.Of(Package(Bmp(compression: 4)), seams: governor => Watched(governor, log));

        log.ShouldBe([Track, Decoding("bmp"), Release]);
    }

    /// <summary>
    /// A registration the memory cap cannot absorb ends the run at <b>W8110</b>, exit 4, before any
    /// decoder runs — the refusal FS-12 §7 item 4 exists to make up front.
    /// </summary>
    [Fact]
    public void A_registration_the_memory_cap_refuses_ends_the_run_before_any_decode()
    {
        var log = new List<string>();

        MediaRunResult run = MediaRun.Of(
            Package(Bmp()),
            seams: governor => Watched(
                governor,
                log,
                track: static bytes =>
                {
                    if (bytes > 0)
                    {
                        // What ResourceGovernor.AddTrackedNativeBytes throws when the cap cannot
                        // absorb a registration.
                        throw new ResourceLimitException(LimitKind.Memory, 32L);
                    }
                }));

        log.ShouldBe([Track]);
        run.Fault.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.Memory);
        run.FaultCode.ShouldBe(SecurityWarnings.MemoryCapExceeded);
        run.ExitCode.ShouldBe(4);
        run.Count(ParseWarnings.ImageTranscoded).ShouldBe(0);
    }

    /// <summary>
    /// FS-12 §6 item 4's per-decode checkpoint, which FS-01 §2.1 step 3 places between a
    /// transcode's registration and its release: a host cancellation that lands while the decoder
    /// runs is observed when the decode finishes — inside the pass, which has no other checkpoint
    /// after a package's last part — and the registration is released on the way out.
    /// </summary>
    [Fact]
    public void A_cancellation_during_a_decode_is_observed_at_its_checkpoint_and_releases_the_registration()
    {
        // The prefix MediaRun runs, taken by hand so the governor can carry a token this test owns.
        using var cancellation = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);
        var report = new ReportBuilder(MediaRun.Messages);
        using var stream = new MemoryStream(Package(Bmp()), writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, report);
        WorkbookModel workbook = WorkbookIntakeReader.Read(package, graph, governor, report).Workbook;

        var log = new List<string>();
        TranscodeSeams watched = Watched(governor, log);
        TranscodeSeams seams = watched with
        {
            DecodeBmp = (bytes, cap) =>
            {
                // After the part was opened, so no checkpoint before the decode can have seen it.
                cancellation.Cancel();
                return watched.DecodeBmp(bytes, cap);
            },
        };

        Should.Throw<OperationCanceledException>(
            () => MediaNormalisation.ApplyWith(package, graph, governor, report, workbook, seams));

        log.ShouldBe([Track, Decoding("bmp"), Release]);
        governor.TrackedNativeBytes.ShouldBe(0);
    }

    /// <summary>
    /// The same token cancelled before the pass begins: the part's open observes it, so nothing is
    /// registered and no decoder runs.
    /// </summary>
    [Fact]
    public void A_run_cancelled_before_the_pass_registers_and_decodes_nothing()
    {
        using var cancellation = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);
        var report = new ReportBuilder(MediaRun.Messages);
        using var stream = new MemoryStream(Package(Bmp()), writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, report);
        WorkbookModel workbook = WorkbookIntakeReader.Read(package, graph, governor, report).Workbook;

        var log = new List<string>();
        TranscodeSeams seams = Watched(governor, log);
        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(
            () => MediaNormalisation.ApplyWith(package, graph, governor, report, workbook, seams));

        log.ShouldBeEmpty();
        governor.TrackedNativeBytes.ShouldBe(0);
    }

    /// <summary>
    /// FS-12 §11.2 over a raster: a BMP whose DIB header claims 144 MP is skipped from its header
    /// alone — W8106 and <c>F-SEC-image-guard</c> <c>skipped</c> — and neither the registration nor
    /// the decoder is ever called.
    /// </summary>
    [Fact]
    public void A_bitmap_whose_header_claims_144_megapixels_is_skipped_and_never_decoded()
    {
        var log = new List<string>();

        // 54 bytes: a whole BITMAPINFOHEADER and no pixel array, which is all the guard reads.
        byte[] bomb = BmpWriter.Write(new BmpImage(12_000, 12_000, 24, []));
        bomb.Length.ShouldBe(54);

        MediaRunResult run = MediaRun.Of(
            Package(new MediaPart("xl/media/image1.bmp", "bmp", "image/bmp", bomb)),
            seams: governor => Watched(governor, log));

        log.ShouldBeEmpty();
        run.Media.ShouldBeEmpty();

        ReportWarning skipped = run.Warning(SecurityWarnings.ImagePixelsExceeded);
        skipped.Message.ShouldContain("12000x12000");
        skipped.Location.ShouldNotBeNull().Sheet.ShouldBe(Sheet);
        run.Feature(Features.F_SEC_ImageGuard, FeatureStatus.Skipped).Count.ShouldBe(1);

        // The guard's sentence is the only one about these bytes: no transcode was claimed and none
        // was refused.
        run.Count(ParseWarnings.ImageTranscoded).ShouldBe(0);
        run.Count(ParseWarnings.MediaNotRendered).ShouldBe(0);
        run.ExitCode.ShouldBe(1);
    }

    /// <summary>
    /// A decoder refusal is W4103 and <c>F-IMG-transcode</c> <c>unsupported</c> whose detail names
    /// the construct refused — BMP's <c>BI_JPEG</c>, TIFF's CCITT coding.
    /// </summary>
    /// <param name="format">Which refusal.</param>
    /// <param name="construct">What its detail has to name.</param>
    [Theory]
    [InlineData("bmp", "BI_JPEG (4)")]
    [InlineData("tiff", "CCITT Group 3/4")]
    public void A_decoder_refusal_is_W4103_and_its_detail_names_the_construct(string format, string construct)
    {
        MediaPart part = format == "bmp"
            ? Bmp(compression: 4)
            : new MediaPart("xl/media/image1.tif", "tif", "image/tiff", CcittTiff());

        MediaRunResult run = MediaRun.Of(Package(part));

        run.Media.ShouldBeEmpty();

        ReportWarning warning = run.Warning(ParseWarnings.MediaNotRendered);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe($"Image '{part.PartName}' ({format}) not rendered.");

        FeatureEntry entry = run.Feature(Features.F_IMG_Transcode, FeatureStatus.Unsupported);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(part.PartName);
        entry.Detail.ShouldNotBeNull().ShouldStartWith("The raster's decoder refused it");
        entry.Detail.ShouldContain(construct);

        run.Count(ParseWarnings.ImageTranscoded).ShouldBe(0);
        run.ExitCode.ShouldBe(2);
    }

    /// <summary>
    /// A part declared a raster whose bytes carry no header the transcode reads is W4103 and
    /// <c>unsupported</c> — and, its bounds unmeasured, it never reaches a decoder.
    /// </summary>
    [Fact]
    public void A_raster_header_that_does_not_read_is_W4103_and_is_never_decoded()
    {
        var log = new List<string>();

        MediaRunResult run = MediaRun.Of(
            Package(new MediaPart("xl/media/image1.bmp", "bmp", "image/bmp", [0x42, 0x4D, 0x00, 0x01])),
            seams: governor => Watched(governor, log));

        log.ShouldBeEmpty();
        run.Media.ShouldBeEmpty();
        run.Warning(ParseWarnings.MediaNotRendered).Message.ShouldContain("(bmp)");
        run.Feature(Features.F_IMG_Transcode, FeatureStatus.Unsupported).Detail
            .ShouldBe(MediaNormalisation.UnreadableDetail);
    }

    /// <summary>
    /// An animated GIF draws its first frame and is <c>approximated</c>: FS-01 §2.1's measured rule
    /// (RE-1241), with the frame count in the detail and W4101 beside it.
    /// </summary>
    [Fact]
    public void An_animated_gif_draws_its_first_frame_and_is_approximated()
    {
        byte[] gif = GifWriter.Write(new GifImage(
            2,
            2,
            2,
            2,
            [0, 1, 1, 0],
            GlobalTable: GifWriter.Table(0xFF0000, 0x0000FF),
            ExtraFrames: 1));

        MediaRunResult run = MediaRun.Of(Package(Gif(gif)));

        Pixels(run.Media.Values.ShouldHaveSingleItem()).ShouldBe(["ff0000", "0000ff", "0000ff", "ff0000"]);
        run.Count(ParseWarnings.ImageTranscoded).ShouldBe(1);

        FeatureEntry entry = run.Feature(Features.F_IMG_Transcode, FeatureStatus.Approximated);
        entry.Detail.ShouldBe(MediaNormalisation.ApproximatedDetail(frames: 2, frameSmallerThanScreen: false, pages: 1));
        entry.Detail.ShouldNotBeNull().ShouldContain("an animated GIF of 2 frames");
        run.Diagnosis.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Transcode && entry.Status == FeatureStatus.Rendered);
        run.ExitCode.ShouldBe(1);
    }

    /// <summary>
    /// A GIF whose first frame leaves part of its logical screen uncovered draws the screen with
    /// the uncovered part transparent, and is <c>approximated</c> under FS-01 OPEN-46.
    /// </summary>
    [Fact]
    public void A_gif_whose_first_frame_leaves_its_screen_uncovered_is_approximated()
    {
        byte[] gif = GifWriter.Write(new GifImage(
            4,
            4,
            2,
            2,
            [0, 1, 1, 0],
            GlobalTable: GifWriter.Table(0xFF0000, 0x0000FF),
            Left: 1,
            Top: 1));

        MediaRunResult run = MediaRun.Of(Package(Gif(gif)));

        MediaImage image = run.Media.Values.ShouldHaveSingleItem();
        image.Width.ShouldBe(4);
        image.Height.ShouldBe(4);
        image.HasAlpha.ShouldBeTrue();

        DecodedImage drawn = PngDecoder.Decode(image.Bytes.Span, 16);
        drawn.Alpha.ShouldNotBeNull()[0].ShouldBe((byte)0);
        drawn.Alpha[5].ShouldBe(byte.MaxValue);

        run.Feature(Features.F_IMG_Transcode, FeatureStatus.Approximated).Detail
            .ShouldNotBeNull()
            .ShouldContain("prints there is unmeasured");
    }

    /// <summary>
    /// A multi-page TIFF draws its first page and is <c>approximated</c> under FS-01 OPEN-47, the
    /// page count in the detail.
    /// </summary>
    [Fact]
    public void A_multi_page_tiff_draws_its_first_page_and_is_approximated()
    {
        byte[] tiff = TiffWriter.Write(
            little: true,
            [
                TiffTag.Short(256, 2),
                TiffTag.Short(257, 2),
                TiffTag.Short(258, 8),
                TiffTag.Short(262, 1),
            ],
            [[0x00, 0x40, 0x80, 0xFF]],
            pages: 3);

        MediaRunResult run = MediaRun.Of(Package(new MediaPart("xl/media/image1.tif", "tif", "image/tiff", tiff)));

        Pixels(run.Media.Values.ShouldHaveSingleItem()).ShouldBe(["000000", "404040", "808080", "ffffff"]);

        string detail = run.Feature(Features.F_IMG_Transcode, FeatureStatus.Approximated).Detail.ShouldNotBeNull();
        detail.ShouldContain("a TIFF of 3 pages");
        detail.ShouldContain("Excel prints is unmeasured");
    }

    /// <summary>
    /// FS-01 §2.1's rule: a part only hidden frames embed affects no output and owes no entry. The
    /// bytes would be W4103 if opened, so the silence proves the part was not — and the decoder
    /// count proves the same from the other side.
    /// </summary>
    /// <param name="hidden">Whether the frame is hidden rather than marked not to print.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_raster_only_frames_that_do_not_print_embed_is_never_opened_and_owes_no_entry(bool hidden)
    {
        var log = new List<string>();
        PictureFrame frame = hidden
            ? new PictureFrame("Hidden Bitmap", MediaPart.EmbedId(0)) { Hidden = true }
            : new PictureFrame("Unprinted Bitmap", MediaPart.EmbedId(0)) { PrintsWithSheet = false };

        MediaRunResult run = MediaRun.Of(
            MediaPackages.Build(Sheet, [new MediaPart("xl/media/image1.bmp", "bmp", "image/bmp", [0x42, 0x4D])], [frame]),
            seams: governor => Watched(governor, log));

        log.ShouldBeEmpty();
        run.Media.ShouldBeEmpty();
        run.MediaWarnings.ShouldBeEmpty();
        run.Diagnosis.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode);
        run.ExitCode.ShouldBe(0);

        // And the frame really is there, so the silence is about it rather than about nothing.
        run.Workbook.ShouldNotBeNull().Sheets.SelectMany(static sheet => sheet.Drawings)
            .ShouldHaveSingleItem().Kind.ShouldBe(DrawingFrameKind.Picture);
    }

    /// <summary>
    /// The other direction: a raster a hidden frame and a printing frame both embed is transcoded,
    /// once, for the frame that prints.
    /// </summary>
    [Fact]
    public void A_raster_a_printing_frame_also_embeds_is_transcoded_once()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Bmp()],
            [
                new PictureFrame("Hidden Copy", MediaPart.EmbedId(0)) { Hidden = true },
                new PictureFrame("Visible Copy", MediaPart.EmbedId(0)),
            ]));

        run.Media.ShouldHaveSingleItem().Key.ShouldBe("xl/media/image1.bmp");
        run.Count(ParseWarnings.ImageTranscoded).ShouldBe(1);
        run.Diagnosed(Features.F_IMG_Transcode, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    /// <summary>
    /// A raster a picture inside a printing group embeds — one group deep or nested — is transcoded as
    /// an anchored picture's is: registered, decoded once, W4101 and <c>rendered</c> (RE-1857).
    /// </summary>
    /// <param name="nested">How many groups nest inside the frame's own.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_raster_a_grouped_picture_embeds_is_transcoded(int nested)
    {
        var log = new List<string>();

        MediaRunResult run = MediaRun.Of(
            MediaPackages.Build(
                Sheet,
                [Bmp()],
                [new PictureFrame("Group", MediaPart.EmbedId(0)) { InGroup = true, NestedGroups = nested }]),
            seams: governor => Watched(governor, log));

        log.ShouldBe([Track, Decoding("bmp"), Release]);
        run.Media.ShouldHaveSingleItem().Key.ShouldBe("xl/media/image1.bmp");
        run.MediaWarnings.ShouldHaveSingleItem().Code.ShouldBe(ParseWarnings.ImageTranscoded);
        run.Diagnosed(Features.F_IMG_Transcode, FeatureStatus.Rendered).Count.ShouldBe(1);

        // And the picture really is a member, at the depth asked for, so the rule is about a group.
        GroupContent group = run.Workbook.ShouldNotBeNull().Sheets.SelectMany(static sheet => sheet.Drawings)
            .ShouldHaveSingleItem().Content.ShouldBeOfType<GroupContent>();
        for (int level = 0; level < nested; level++)
        {
            group = group.Members.ShouldHaveSingleItem().Content.ShouldBeOfType<GroupContent>();
        }

        group.Members.ShouldHaveSingleItem().Kind.ShouldBe(DrawingFrameKind.Picture);
    }

    /// <summary>
    /// FS-12 §11.2 stands in front of a grouped picture's decode as in front of any: 144 MP in the
    /// header is W8106 at the member's own name on its group's cell, and no decoder is called.
    /// </summary>
    [Fact]
    public void The_pixel_guard_reads_a_grouped_pictures_header()
    {
        var log = new List<string>();

        MediaRunResult run = MediaRun.Of(
            MediaPackages.Build(
                Sheet,
                [new MediaPart("xl/media/image1.bmp", "bmp", "image/bmp", BmpWriter.Write(new BmpImage(12_000, 12_000, 24, [])))],
                [new PictureFrame("Bomb", MediaPart.EmbedId(0)) { InGroup = true }]),
            seams: governor => Watched(governor, log));

        log.ShouldBeEmpty();
        run.Media.ShouldBeEmpty();
        ReportWarning warning = run.Warning(SecurityWarnings.ImagePixelsExceeded);
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe("Bomb Member");
        warning.Location.Ref.ShouldNotBeNull();
    }

    /// <summary>
    /// FS-12 §11 item 1's count and this pass's decode set name one population (~~OPEN-18~~): with
    /// every picture of a sheet inside groups, the cap that admits them all is exactly the number of
    /// parts opened, and one less refuses the sheet.
    /// </summary>
    [Fact]
    public void The_image_cap_counts_what_this_pass_decodes()
    {
        MediaPart[] parts = [.. Enumerable.Range(1, 3).Select(static index => Bmp() with { PartName = $"xl/media/image{index}.bmp" })];
        PictureFrame[] frames =
        [
            .. parts.Select(static (_, index) => new PictureFrame($"Group {index}", MediaPart.EmbedId(index)) { InGroup = true, NestedGroups = index }),
        ];
        byte[] package = MediaPackages.Build(Sheet, parts, frames);

        MediaRun.Of(package, limits: ResourceLimits.Defaults with { MaxImagesPerSheet = 3 }).Media.Count.ShouldBe(3);
        MediaRunResult refused = MediaRun.Of(package, limits: ResourceLimits.Defaults with { MaxImagesPerSheet = 2 });
        refused.Media.ShouldBeEmpty();
        refused.ExitCode.ShouldBe(4);
    }

    /// <summary>
    /// Per part, not per picture: a raster an anchored and a grouped picture both embed is one decode
    /// and one W4101.
    /// </summary>
    [Fact]
    public void A_raster_a_top_level_frame_also_embeds_is_transcoded_and_its_grouped_copy_adds_nothing()
    {
        var log = new List<string>();

        MediaRunResult run = MediaRun.Of(
            MediaPackages.Build(
                Sheet,
                [Bmp()],
                [
                    new PictureFrame("Group", MediaPart.EmbedId(0)) { InGroup = true },
                    new PictureFrame("Top-level Copy", MediaPart.EmbedId(0)),
                ]),
            seams: governor => Watched(governor, log));

        log.ShouldBe([Track, Decoding("bmp"), Release]);
        run.Media.ShouldHaveSingleItem().Key.ShouldBe("xl/media/image1.bmp");
        run.MediaWarnings.ShouldHaveSingleItem().Code.ShouldBe(ParseWarnings.ImageTranscoded);
        run.Diagnosis.Features.Where(static entry => entry.Id == Features.F_IMG_Transcode)
            .ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// The rule stops where the hidden-frame rule does: a raster whose grouped picture is hidden,
    /// or sits in a hidden group — the frame's own or a nested one — or in a group that does not
    /// print, is on no page and owes no entry; nothing is opened for it either.
    /// </summary>
    /// <param name="shape">Which way the grouped picture is not drawn.</param>
    [Theory]
    [InlineData("hidden picture")]
    [InlineData("hidden group")]
    [InlineData("hidden nested group")]
    [InlineData("unprinted group")]
    public void A_raster_in_a_group_that_draws_no_picture_owes_no_entry(string shape)
    {
        var log = new List<string>();
        var grouped = new PictureFrame("Group", MediaPart.EmbedId(0)) { InGroup = true };
        PictureFrame frame = shape switch
        {
            "hidden picture" => grouped with { Hidden = true },
            "hidden group" => grouped with { HiddenGroup = 0 },
            "hidden nested group" => grouped with { NestedGroups = 1, HiddenGroup = 1 },
            _ => grouped with { PrintsWithSheet = false },
        };

        MediaRunResult run = MediaRun.Of(
            MediaPackages.Build(Sheet, [Bmp()], [frame]),
            seams: governor => Watched(governor, log));

        log.ShouldBeEmpty();
        run.Media.ShouldBeEmpty();
        run.MediaWarnings.ShouldBeEmpty();
        run.Diagnosis.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode);
        run.ExitCode.ShouldBe(0);

        // And the group really is there, so the silence is about it rather than about nothing.
        run.Workbook.ShouldNotBeNull().Sheets.SelectMany(static sheet => sheet.Drawings)
            .ShouldHaveSingleItem().Kind.ShouldBe(DrawingFrameKind.GroupShape);
    }

    /// <summary>
    /// A grouped PNG is admitted verbatim and in silence, and a grouped metafile keeps the graph
    /// stage's one <b>W4102</b> and gets no second sentence here.
    /// </summary>
    /// <param name="extension">The grouped part's extension.</param>
    /// <param name="contentType">Its declared content type.</param>
    /// <param name="code">The one W41xx the run carries, or null for none.</param>
    /// <param name="admitted">Whether the part is on the media table.</param>
    [Theory]
    [InlineData("png", "image/png", null, true)]
    [InlineData("emf", "image/x-emf", ParseWarnings.MetafileNotRendered, false)]
    public void A_grouped_part_that_is_not_a_raster_is_treated_as_an_anchored_ones_is(
        string extension,
        string contentType,
        string? code,
        bool admitted)
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [new MediaPart("xl/media/image1." + extension, extension, contentType, ImageGuardFixtures.Png(2, 2))],
            [new PictureFrame("Group", MediaPart.EmbedId(0)) { InGroup = true }]));

        string[] expected = code is null ? [] : [code];
        run.MediaWarnings.Select(static warning => warning.Code).ShouldBe(expected);
        run.Media.Count.ShouldBe(admitted ? 1 : 0);
        run.HasFeature(Features.F_IMG_Transcode, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    /// <summary>
    /// Per part, not per frame: one BMP two frames embed is decoded once, one W4101, one occurrence.
    /// </summary>
    [Fact]
    public void Two_frames_embedding_one_raster_are_one_transcode()
    {
        var log = new List<string>();

        MediaRunResult run = MediaRun.Of(
            MediaPackages.Build(
                Sheet,
                [Bmp()],
                [new PictureFrame("Left", MediaPart.EmbedId(0)), new PictureFrame("Right", MediaPart.EmbedId(0))]),
            seams: governor => Watched(governor, log));

        log.Count(static entry => entry.StartsWith("decode", StringComparison.Ordinal)).ShouldBe(1);
        run.Media.ShouldHaveSingleItem();
        run.Count(ParseWarnings.ImageTranscoded).ShouldBe(1);
        run.Diagnosed(Features.F_IMG_Transcode, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    /// <summary>
    /// FS-01 OPEN-43 (d), extended: inside the raster arm the header chooses the decoder, so a BMP
    /// declared <c>image/gif</c> is decoded as the BMP it is and W4101 says so.
    /// </summary>
    [Fact]
    public void A_raster_declared_as_another_raster_is_decoded_as_what_its_bytes_are()
    {
        MediaPart mislabelled = new("xl/media/image1.gif", "gif", "image/gif", Bmp().Bytes);

        MediaRunResult run = MediaRun.Of(Package(mislabelled));

        Pixels(run.Media.Values.ShouldHaveSingleItem()).ShouldBe(["ff0000", "ff0000", "0000ff", "0000ff"]);
        run.Warning(ParseWarnings.ImageTranscoded).Message
            .ShouldBe("Image 'xl/media/image1.gif' transcoded (bmp → png).");
    }

    /// <summary>
    /// The header never moves a part between arms: PNG bytes under a raster declaration, and BMP
    /// bytes under a pass-through one, are each W4103 — the first with the transcode's
    /// <c>unsupported</c>, the second with nothing more, as a pass-through header that does not read
    /// has always been.
    /// </summary>
    /// <param name="raster">Whether the declaration is the raster one.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_header_outside_the_declared_arm_is_refused_with_W4103(bool raster)
    {
        MediaPart part = raster
            ? new MediaPart("xl/media/image1.bmp", "bmp", "image/bmp", ImageGuardFixtures.Png(2, 2))
            : new MediaPart("xl/media/image1.png", "png", "image/png", Bmp().Bytes);

        MediaRunResult run = MediaRun.Of(Package(part));

        run.Media.ShouldBeEmpty();
        run.Warning(ParseWarnings.MediaNotRendered).Message
            .ShouldContain(raster ? "(bmp)" : "(png)");
        run.Count(ParseWarnings.ImageTranscoded).ShouldBe(0);

        if (raster)
        {
            run.Feature(Features.F_IMG_Transcode, FeatureStatus.Unsupported).Detail
                .ShouldBe(MediaNormalisation.UnreadableDetail);
        }
        else
        {
            run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode);
        }
    }

    /// <summary>
    /// The guard measured the header and the registration was sized from it, so a raster that
    /// decodes to other bounds is refused rather than admitted.
    /// </summary>
    [Fact]
    public void A_raster_decoded_to_bounds_its_header_does_not_state_is_refused()
    {
        MediaRunResult run = MediaRun.Of(
            Package(Bmp()),
            seams: governor => TranscodeSeams.For(governor) with
            {
                DecodeBmp = static (_, _) => new DecodedImage(1, 1, [0, 0, 0], null),
            });

        run.Media.ShouldBeEmpty();
        run.Count(ParseWarnings.MediaNotRendered).ShouldBe(1);
        run.Feature(Features.F_IMG_Transcode, FeatureStatus.Unsupported).Detail
            .ShouldNotBeNull()
            .ShouldStartWith("The raster decoded to 1 x 1 and its header states 2 x 2");
    }

    /// <summary>
    /// A re-encode the encoder refuses — past one array's size, in practice — is W4103 and
    /// <c>unsupported</c>, not an exception out of the run.
    /// </summary>
    [Fact]
    public void A_re_encode_the_encoder_refuses_is_W4103_and_not_a_crash()
    {
        // A raster of the header's bounds whose colour plane is short: the one ArgumentException
        // PngEncoder can be made to throw without allocating gigabytes.
        MediaRunResult run = MediaRun.Of(
            Package(Bmp()),
            seams: governor => TranscodeSeams.For(governor) with
            {
                DecodeBmp = static (_, _) => new DecodedImage(2, 2, [0, 0, 0], null),
            });

        run.Fault.ShouldBeNull();
        run.Media.ShouldBeEmpty();
        run.Feature(Features.F_IMG_Transcode, FeatureStatus.Unsupported).Detail
            .ShouldNotBeNull()
            .ShouldStartWith("The raster decoded and its re-encode as a PNG was refused");
    }

    /// <summary>The <c>approximated</c> detail names every multi-image reading that applied, in order.</summary>
    [Fact]
    public void The_approximated_detail_names_each_reading_and_none_when_none_applied()
    {
        MediaNormalisation.ApproximatedDetail(1, frameSmallerThanScreen: false, 1).ShouldBeNull();

        string both = MediaNormalisation.ApproximatedDetail(3, frameSmallerThanScreen: true, 1).ShouldNotBeNull();
        both.IndexOf("an animated GIF of 3 frames", StringComparison.Ordinal)
            .ShouldBeLessThan(both.IndexOf("prints there is unmeasured", StringComparison.Ordinal));
        both.ShouldContain("the other 2 are dropped");
    }

    /// <summary>A package of one sheet anchoring one picture over one part.</summary>
    private static byte[] Package(MediaPart part) =>
        MediaPackages.Build(Sheet, [part], [new PictureFrame("Picture", MediaPart.EmbedId(0))]);

    /// <summary>
    /// A 2 × 2 24-bit BMP, red over blue — the fixture's own picture, written by the decoder tests'
    /// writer — with a compression field the caller may change.
    /// </summary>
    private static MediaPart Bmp(uint compression = 0) => new(
        "xl/media/image1.bmp",
        "bmp",
        "image/bmp",
        BmpWriter.Write(new BmpImage(
            2,
            2,
            24,
            BmpWriter.Rows(2, 2, 24, [0xFF0000, 0xFF0000, 0x0000FF, 0x0000FF]),
            Compression: compression)));

    private static MediaPart Gif(byte[] bytes) => new("xl/media/image1.gif", "gif", "image/gif", bytes);

    /// <summary>A 2 × 2 bilevel TIFF whose <c>Compression</c> is 3 — CCITT Group 3 fax coding.</summary>
    private static byte[] CcittTiff() => TiffWriter.Write(
        little: true,
        [
            TiffTag.Short(256, 2),
            TiffTag.Short(257, 2),
            TiffTag.Short(258, 1),
            TiffTag.Short(259, 3),
            TiffTag.Short(262, 0),
        ],
        [[0x00]]);

    /// <summary>
    /// Seams over the run's real governor that log each call: a registration as <c>track n</c> and a
    /// decode as <c>decode format holding n</c>, where <c>n</c> is what the governor holds while the
    /// decoder runs.
    /// </summary>
    private static TranscodeSeams Watched(ResourceGovernor governor, List<string> log, Action<long>? track = null)
    {
        var real = TranscodeSeams.For(governor);
        Action<long> register = track ?? real.TrackNativeBytes;

        return new TranscodeSeams(
            bytes =>
            {
                log.Add(Invariant($"track {bytes}"));
                register(bytes);
            },
            (bytes, cap) =>
            {
                log.Add(Invariant($"decode bmp holding {governor.TrackedNativeBytes}"));
                return real.DecodeBmp(bytes, cap);
            },
            (bytes, cap) =>
            {
                log.Add(Invariant($"decode gif holding {governor.TrackedNativeBytes}"));
                return real.DecodeGif(bytes, cap);
            },
            (bytes, cap) =>
            {
                log.Add(Invariant($"decode tiff holding {governor.TrackedNativeBytes}"));
                return real.DecodeTiff(bytes, cap);
            });
    }

    /// <summary>A payload's pixels, read back through <see cref="PngDecoder"/>, as lower-case <c>rrggbb</c>.</summary>
    private static List<string> Pixels(MediaImage image)
    {
        DecodedImage decoded = PngDecoder.Decode(image.Bytes.Span, 1_000_000);
        return
        [
            .. Enumerable.Range(0, decoded.Width * decoded.Height).Select(pixel => Invariant(
                $"{decoded.Rgb[pixel * 3]:x2}{decoded.Rgb[(pixel * 3) + 1]:x2}{decoded.Rgb[(pixel * 3) + 2]:x2}")),
        ];
    }

    /// <summary>The log line a 2 × 2 decode writes, with the registration the governor holds while it runs.</summary>
    private static string Decoding(string format) => Invariant($"decode {format} holding {TwoByTwo}");

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
