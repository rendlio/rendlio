using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Images.Tests;

/// <summary>
/// FS-01 §2.1's images module end to end: which anchored pictures reach
/// <see cref="WorkbookModel.Media"/>, what the report says about the ones that do not, and FS-12
/// §11's two guards over both.
/// </summary>
/// <remarks>
/// <para>Every case is driven over a real container through the real part graph and the real
/// §3.1 intake (<see cref="MediaRun"/>), never over a hand-built <see cref="Sheet"/>: the
/// module's whole subject is the relationship between a drawing's markup and a package's entries,
/// and a model assembled in a test would assert the assembly rather than the file.</para>
/// <para>The caps come from <see cref="ResourceLimits"/> at assertion time rather than being
/// written down here, so a fixture cannot be tuned to a limit that has moved.</para>
/// </remarks>
public sealed class MediaNormalisationTests
{
    private const string Sheet = "Pictures";

    [Fact]
    public void Every_argument_is_guarded()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        var report = new ReportBuilder(MediaRun.Messages);
        byte[] container = MediaPackages.Build(Sheet, [Png()], [Embedded("Logo")]);

        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, report);
        WorkbookModel workbook = WorkbookIntakeReader.Read(package, graph, governor, report).Workbook;

        Should.Throw<ArgumentNullException>(
            () => MediaNormalisation.Apply(null!, graph, governor, report, workbook));
        Should.Throw<ArgumentNullException>(
            () => MediaNormalisation.Apply(package, null!, governor, report, workbook));
        Should.Throw<ArgumentNullException>(
            () => MediaNormalisation.Apply(package, graph, null!, report, workbook));
        Should.Throw<ArgumentNullException>(
            () => MediaNormalisation.Apply(package, graph, governor, null!, workbook));
        Should.Throw<ArgumentNullException>(
            () => MediaNormalisation.Apply(package, graph, governor, report, null!));
    }

    /// <summary>
    /// §2.1's pass-through pair, admitted verbatim with the bounds their own headers declare —
    /// the positive case the whole module exists for.
    /// </summary>
    [Fact]
    public void The_pass_through_pair_is_admitted_with_its_header_bounds()
    {
        byte[] png = ImageGuardFixtures.PngWithAlpha();
        byte[] jpeg = ImageGuardFixtures.Jpeg(7, 5);

        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(png), Jpeg(jpeg)],
            [Embedded("Logo PNG", 0), Embedded("Logo JPEG", 1)]));

        run.Media.Count.ShouldBe(2);

        MediaImage admitted = run.Media["xl/media/image1.png"];
        admitted.Codec.ShouldBe("png");
        admitted.Width.ShouldBe(1);
        admitted.Height.ShouldBe(1);
        admitted.HasAlpha.ShouldBeTrue();

        // Verbatim, and asserted by digest rather than by length: "pass-through" is a claim about
        // every byte, and a payload that had been re-encoded to the same size would pass a length
        // check.
        MediaRun.Sha256(admitted.Bytes).ShouldBe(MediaRun.Sha256(png));

        MediaImage photo = run.Media["xl/media/image2.jpg"];
        photo.Codec.ShouldBe("jpeg");
        photo.Width.ShouldBe(7);
        photo.Height.ShouldBe(5);

        // ITU-T T.81 defines no alpha channel in any process, so a JPEG's answer is fixed.
        photo.HasAlpha.ShouldBeFalse();
        MediaRun.Sha256(photo.Bytes).ShouldBe(MediaRun.Sha256(jpeg));

        // No stage this run reaches records the picture: layer 7's picture arm writes its
        // occurrence when it draws what this pass admitted (FS-19 §11, RE-1248). And the codec rows
        // stay silent for a pass-through payload — the negative half of FS-01 §2.1's last table row.
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
        run.MediaWarnings.ShouldBeEmpty();
    }

    /// <summary>
    /// The media table is about payloads, so one part two frames anchor is one entry — the
    /// opposite of the per-frame rule layer 7's picture arm takes for the same two pictures, which
    /// are two occurrences and two <c>image</c> ops over one <c>images[]</c> entry
    /// (<c>Rendlio.Layout.Tests.PictureFramePainterTests</c>).
    /// </summary>
    [Fact]
    public void Two_frames_embedding_one_part_yield_one_entry()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png()],
            [Embedded("Logo Left"), Embedded("Logo Right")]));

        run.Media.ShouldHaveSingleItem().Key.ShouldBe("xl/media/image1.png");
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
    }

    /// <summary>
    /// OPC part names compare ASCII-case-insensitively, and the media table has to agree — a
    /// workbook that spells one part two ways reaches one entry.
    /// </summary>
    [Fact]
    public void The_media_table_is_keyed_the_way_OPC_part_names_compare()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(Sheet, [Png()], [Embedded("Logo")]));

        run.Media.ContainsKey("XL/MEDIA/IMAGE1.PNG").ShouldBeTrue();

        // And the comparer really is the one OpcPartName uses, asserted from the side that sees
        // both rather than by naming StringComparer.OrdinalIgnoreCase twice.
        OpcPartName.Comparer.Equals("xl/media/image1.png", "XL/MEDIA/IMAGE1.PNG").ShouldBeTrue();
    }

    /// <summary>
    /// RE-220: a dangling <c>a:blip/@r:embed</c> used to be silent. It is <b>W4106</b> now, located
    /// at the frame — and the picture beside it is still admitted, because one broken relationship
    /// is not a broken workbook.
    /// </summary>
    [Fact]
    public void A_dangling_embed_is_W4106_at_the_frame_and_its_sibling_is_admitted()
    {
        MediaRunResult run = MediaRun.OfFixture("IMG/dangling-blip");

        ReportWarning warning = run.Warning(ParseWarnings.PictureBytesMissing);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location.ShouldNotBeNull();
        warning.Location.Sheet.ShouldBe("Broken");
        warning.Location.ObjectId.ShouldBe("Missing Logo");

        run.Media.ShouldHaveSingleItem().Key.ShouldBe("xl/media/image1.png");

        // The two frames' occurrences are layer 7's and not this run's (RE-1248): the dangling
        // frame is `unsupported` there and its drawn sibling `rendered`, which the whole command
        // reads in Rendlio.Engine.Tests.DrawingFlaggingFixtureTests.
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);

        // And exactly one W41xx: the codec rows are about a part's bytes and the package holds no
        // part for this frame at all.
        run.MediaWarnings.ShouldHaveSingleItem().Code.ShouldBe(ParseWarnings.PictureBytesMissing);
    }

    /// <summary>
    /// A linked picture has no bytes in the package and never will — so nothing is admitted, and
    /// no code fires either: FS-01 §2.1's table names none for it and FS-00 §15 rule 2 forbids
    /// inventing one. What the report does carry is the frame's own occurrence, whose detail says
    /// which of §2.1's three byte sources it had.
    /// </summary>
    [Fact]
    public void A_linked_picture_is_admitted_by_nothing_and_raises_no_media_warning()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png()],
            [new PictureFrame("Linked Logo", EmbedId: null) { LinkTarget = "file:///C:/logo.png" }]));

        run.Media.ShouldBeEmpty();
        run.MediaWarnings.ShouldBeEmpty();

        // The frame's own occurrence, worded for a linked source, is layer 7's picture arm's
        // (RE-1248, Rendlio.Layout.Tests.PictureFramePainterTests) — no stage here records one.
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
    }

    /// <summary>
    /// A picture with no <c>a:blip</c> at all states no bytes and is neither admitted nor singled
    /// out: the ordinary picture wording is the true one for it.
    /// </summary>
    [Fact]
    public void A_picture_with_no_blip_is_neither_admitted_nor_warned_about()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png()],
            [new PictureFrame("Empty", EmbedId: null) { NoBlip = true }]));

        run.Media.ShouldBeEmpty();
        run.MediaWarnings.ShouldBeEmpty();
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
    }

    /// <summary>
    /// FS-03 OPEN-50: a hidden frame is not drawn, so its part is never opened — and the proof is
    /// that a payload which would have been reported had it been read is silent.
    /// </summary>
    /// <remarks>
    /// The seam is the payload rather than a counter on <c>OpenPart</c>: the part declares
    /// <c>image/png</c> and carries bytes no PNG header can be read from, so opening it is
    /// <b>W4103</b> and not opening it is silence. That makes the assertion a fact about the run
    /// rather than about an instrumented double.
    /// </remarks>
    [Fact]
    public void A_hidden_frames_part_is_never_opened()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00])],
            [new PictureFrame("Hidden Logo", MediaPart.EmbedId(0)) { Hidden = true }]));

        run.Media.ShouldBeEmpty();
        run.MediaWarnings.ShouldBeEmpty();

        // The frame is still reported — as skipped, by layer 7's picture arm (FS-03 §14.1,
        // RE-1248) rather than by any stage this run reaches.
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
    }

    /// <summary>
    /// Hiding one of two frames over one part costs the other nothing: the part is opened for the
    /// visible frame and admitted once.
    /// </summary>
    [Fact]
    public void A_part_a_visible_frame_also_anchors_is_still_admitted()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png()],
            [
                new PictureFrame("Hidden Copy", MediaPart.EmbedId(0)) { Hidden = true },
                Embedded("Visible Copy"),
            ]));

        run.Media.ShouldHaveSingleItem().Key.ShouldBe("xl/media/image1.png");
    }

    /// <summary>
    /// A part the package declares as a pass-through codec and whose bytes are neither: not
    /// admitted, and <b>W4103</b> — whose sentence, "not rendered", is the true one.
    /// </summary>
    [Fact]
    public void A_header_that_will_not_read_is_W4103_and_is_not_admitted()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png([0x00, 0x01, 0x02, 0x03])],
            [Embedded("Corrupt Logo")]));

        run.Media.ShouldBeEmpty();

        ReportWarning warning = run.Warning(ParseWarnings.MediaNotRendered);
        warning.Message.ShouldContain("xl/media/image1.png");

        // The codec token is what the PACKAGE claimed, which is the fact the file states and the
        // one a reader has to reconcile with the bytes.
        warning.Message.ShouldContain("png");
    }

    /// <summary>
    /// FS-12 §11.2: bounds past <c>RENDLIO_MAX_IMAGE_PIXELS</c> skip the image and let the
    /// conversion continue. The header is read and no pixel is decoded, which is the only way a
    /// two-kilobyte file can claim 144 MP.
    /// </summary>
    [Fact]
    public void The_pixel_cap_skips_the_image_and_records_the_guard()
    {
        MediaRunResult run = MediaRun.OfFixture(ImageGuardFixtures.ImagePixels);

        ReportWarning warning = run.Warning(SecurityWarnings.ImagePixelsExceeded);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location.ShouldNotBeNull();
        warning.Location.Sheet.ShouldBe(ImageGuardFixtures.PixelSheet);
        warning.Location.ObjectId.ShouldBe(ImageGuardFixtures.PixelPictureName);

        string edge = ImageGuardFixtures.BombEdge.ToString(CultureInfo.InvariantCulture);
        warning.Message.ShouldContain($"{edge}x{edge}");

        FeatureEntry guard = run.Feature(Features.F_SEC_ImageGuard, FeatureStatus.Skipped);
        guard.Count.ShouldBe(1);

        run.Media.ShouldBeEmpty();
        run.Fault.ShouldBeNull();

        // A skipped occurrence is exit 1, not exit 2 and not exit 4: the run completed and the
        // deviation is reported (FS-12 §11.2, OPEN-3 on skip-versus-abort). The picture's own
        // unsupported occurrence — its bytes were not admitted — is what takes a conversion's
        // report to 2, and it is layer 7's to write (RE-1248), so this run stops at 1;
        // Rendlio.Engine.Tests.ImageGuardConversionTests reads the 2 through the whole command.
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
        run.ExitCode.ShouldBe(1);
    }

    /// <summary>
    /// The cap is the one an operator set, not a constant: one pixel refuses a 2 × 2 PNG the
    /// default would have admitted.
    /// </summary>
    [Fact]
    public void An_operators_pixel_cap_is_the_one_the_run_is_measured_against()
    {
        byte[] container = MediaPackages.Build(
            Sheet,
            [Png(ImageGuardFixtures.Png(2, 2))],
            [Embedded("Small Logo")]);

        MediaRun.Of(container).Media.ShouldHaveSingleItem();

        MediaRunResult capped = MediaRun.Of(container, ResourceLimits.Defaults with { MaxImagePixels = 1 });
        capped.Media.ShouldBeEmpty();
        capped.Warning(SecurityWarnings.ImagePixelsExceeded).Message.ShouldContain("2x2");
    }

    /// <summary>
    /// FS-12 §11 item 1: more anchored pictures on one sheet than the cap allows ends the run at
    /// <b>W8105</b>, <c>resource-limit</c>, exit 4 — during the drawing parse, so the model is
    /// never built.
    /// </summary>
    [Fact]
    public void The_per_sheet_image_cap_ends_the_run_at_exit_4()
    {
        MediaRunResult run = MediaRun.Of(ImageGuardFixtures.Build(ImageGuardFixtures.ImageCount));

        run.FaultCode.ShouldBe(SecurityWarnings.ImagesPerSheetExceeded);
        run.Fault.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.ImagesPerSheet);
        run.ExitCode.ShouldBe(4);
        run.Report.Result.Status.ShouldBe(ReportStatus.ResourceLimit);

        // The message names the SHEET, which is what an operator raising the cap reads, and the
        // limit as it stood — not a number this test wrote down.
        run.Warning(SecurityWarnings.ImagesPerSheetExceeded).Message
            .ShouldContain(ImageGuardFixtures.CountSheet);
        run.Warning(SecurityWarnings.ImagesPerSheetExceeded).Message.ShouldContain(
            ResourceLimits.Defaults.MaxImagesPerSheet.ToString(CultureInfo.InvariantCulture));

        run.Media.ShouldBeEmpty();
    }

    /// <summary>
    /// A sheet exactly at the cap is accepted: the guard is "more than", which is what FS-12 §5's
    /// row and W8105's own message say.
    /// </summary>
    [Fact]
    public void A_sheet_exactly_at_the_cap_is_accepted()
    {
        const int cap = 3;
        MediaRunResult run = MediaRun.Of(
            MediaPackages.Build(
                Sheet,
                [Png()],
                [.. Enumerable.Range(0, cap).Select(index => Embedded(
                    string.Create(CultureInfo.InvariantCulture, $"Logo {index}")))]),
            ResourceLimits.Defaults with { MaxImagesPerSheet = cap });

        run.Fault.ShouldBeNull();
        run.Media.ShouldHaveSingleItem();
    }

    /// <summary>
    /// The cap counts anchored <em>pictures</em> and not anchors: a sheet of shapes costs no
    /// decode and so costs nothing against FS-12 §11's budget.
    /// </summary>
    [Fact]
    public void The_cap_counts_pictures_and_not_every_anchor()
    {
        // Two pictures and two groups. A group's picture member is not separately anchored — the
        // group's anchor is the only one the markup states — so the sheet declares two, not four.
        MediaRunResult run = MediaRun.Of(
            MediaPackages.Build(
                Sheet,
                [Png()],
                [
                    Embedded("Logo A"),
                    new PictureFrame("Group A", MediaPart.EmbedId(0)) { InGroup = true },
                    Embedded("Logo B"),
                    new PictureFrame("Group B", MediaPart.EmbedId(0)) { InGroup = true },
                ]),
            ResourceLimits.Defaults with { MaxImagesPerSheet = 2 });

        run.Fault.ShouldBeNull();
    }

    /// <summary>
    /// FS-19's boundary, and this module stops at it: a PNG inside an <c>xdr:grpSp</c> is a member
    /// of a <b>group</b> frame, so it admits nothing and is reported as the group it is. A raster in
    /// the same place is reported, unopened — <see cref="MediaTranscodeTests"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The narrowing is <c>DrawingReader</c>'s and this pass inherits it: the content element at
    /// the anchor's own child depth decides the frame's kind, and a group's members reach the model
    /// as <c>GroupMember</c>s, whose parts this pass opens none of. RE-1162 owns what a group's
    /// members become — and since its phase 4a drew layer 7,
    /// <c>F-LAY-group-shape</c> is written by <c>Rendlio.Layout.ShapeFramePainter</c> at the moment
    /// of drawing rather than by the pre-render pass this run reaches (FS-19 §11).
    /// </para>
    /// <para>
    /// So the assertion below is the <em>absence</em> of a picture and of an id, which is the whole
    /// of what this module has to say about the frame: the group's own occurrence is a stage away
    /// and <c>Rendlio.Engine.Tests.DrawingFlaggingFixtureTests</c> is where it is read.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_picture_inside_a_group_admits_nothing()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png()],
            [new PictureFrame("Badge Group", MediaPart.EmbedId(0)) { InGroup = true }]));

        run.Media.ShouldBeEmpty();
        run.MediaWarnings.ShouldBeEmpty();
        run.HasFeature(Features.F_IMG_Picture, FeatureStatus.Unsupported).ShouldBeFalse();
        run.HasFeature(Features.F_LAY_GroupShape, FeatureStatus.Unsupported).ShouldBeFalse();

        // And the frame really is there to have been read as a group — the negative above is about
        // a package that states one, not about a package that states nothing.
        run.Workbook.ShouldNotBeNull()
            .Sheets
            .SelectMany(static sheet => sheet.Drawings)
            .Select(static frame => frame.Kind)
            .ShouldBe([DrawingFrameKind.GroupShape]);
    }

    /// <summary>
    /// The division of labour from this side, over the fixture whose README pinned the old one: the
    /// three rasters are this module's now (RE-1253) — admitted, one W4101 each — and the graph
    /// stage's W4103 about them is gone rather than standing beside the transcode as a second
    /// sentence. <see cref="MediaTranscodeTests"/> holds what the transcode itself says.
    /// </summary>
    [Fact]
    public void A_raster_part_is_this_modules_and_the_graph_stage_says_nothing_about_it()
    {
        MediaRunResult run = MediaRun.OfFixture("IMG/raster-transcode");

        run.Media.Count.ShouldBe(3);
        run.Count(ParseWarnings.ImageTranscoded).ShouldBe(3);
        run.Count(ParseWarnings.MediaNotRendered).ShouldBe(0);
        run.Count(ParseWarnings.PictureBytesMissing).ShouldBe(0);
        run.HasFeature(Features.F_IMG_Transcode, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    /// <summary>
    /// The pass-through fixture, whose whole point is that a JPEG and a PNG need no codec: two
    /// entries, and not one W41xx before or after this module existed.
    /// </summary>
    [Fact]
    public void The_pass_through_fixture_admits_both_and_reports_no_codec_warning()
    {
        MediaRunResult run = MediaRun.OfFixture("IMG/anchored-picture-png-jpeg");

        run.Media.Count.ShouldBe(2);
        run.MediaWarnings.ShouldBeEmpty();
    }

    /// <summary>
    /// The codec tokens this module writes are the two <c>Rendlio.Ir.IrValidator</c> admits, held
    /// equal from the side that sees both rather than spelled twice and hoped about.
    /// </summary>
    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    public void The_codec_tokens_are_the_ones_the_IR_admits(string codec)
    {
        string digest = new('0', 64);
        var document = new DocumentIr(
            "1.0",
            new IrMeta("0.0.0", digest, Deterministic: true, Title: null),
            Fonts: [],
            Images: [new IrImage(0, codec, digest, [1])],
            Pages: [new IrPage(1.0, 1.0, [new IrImageOp(0, new IrRect(0, 0, 1, 1))])]);

        IrValidator.Validate(document).Errors.ShouldBeEmpty();
    }

    /// <summary>
    /// Every token this module can write is one of the pair above — asserted over real payloads,
    /// so the mapping from a header's codec to a token cannot drift.
    /// </summary>
    [Fact]
    public void Every_admitted_payload_carries_one_of_those_two_tokens()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [Png(), Jpeg(ImageGuardFixtures.Jpeg(4, 4))],
            [Embedded("A", 0), Embedded("B", 1)]));

        run.Media.Values.Select(static image => image.Codec)
            .ShouldBe(["png", "jpeg"], ignoreOrder: true);
    }

    /// <summary>
    /// The token comes from the <em>header</em>, not from the declaration: a JPEG mislabelled
    /// <c>image/png</c> is admitted as the JPEG it is, because a back-end handed "png" would reach
    /// for a decoder that cannot read it. FS-01 OPEN-43 records that §2.1 states no rule for the
    /// disagreement.
    /// </summary>
    [Fact]
    public void A_mislabelled_pass_through_payload_is_admitted_as_what_its_bytes_are()
    {
        MediaRunResult run = MediaRun.Of(MediaPackages.Build(
            Sheet,
            [new MediaPart("xl/media/image1.png", "png", "image/png", ImageGuardFixtures.Jpeg(3, 2))],
            [Embedded("Mislabelled")]));

        MediaImage admitted = run.Media.Values.ShouldHaveSingleItem();
        admitted.Codec.ShouldBe("jpeg");
        admitted.Width.ShouldBe(3);
        admitted.Height.ShouldBe(2);
    }

    /// <summary>
    /// The input model is left alone: <see cref="MediaNormalisation.Apply"/> returns a new
    /// workbook and mutates nothing, which is what lets FS-01 §3.1's report-free intake stay a
    /// pure read.
    /// </summary>
    [Fact]
    public void The_input_model_is_returned_unchanged_but_for_its_media()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        var report = new ReportBuilder(MediaRun.Messages);
        byte[] container = MediaPackages.Build(Sheet, [Png()], [Embedded("Logo")]);

        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, report);
        WorkbookModel before = WorkbookIntakeReader.Read(package, graph, governor, report).Workbook;

        WorkbookModel after = MediaNormalisation.Apply(package, graph, governor, report, before);

        before.Media.ShouldBeEmpty();
        after.Media.ShouldHaveSingleItem();
        after.ShouldBe(before with { Media = after.Media });
    }

    private static MediaPart Png(byte[]? bytes = null) =>
        new("xl/media/image1.png", "png", "image/png", bytes ?? ImageGuardFixtures.Png(1, 1));

    private static MediaPart Jpeg(byte[] bytes) =>
        new("xl/media/image2.jpg", "jpg", "image/jpeg", bytes);

    private static PictureFrame Embedded(string name, int part = 0) =>
        new(name, MediaPart.EmbedId(part));
}
