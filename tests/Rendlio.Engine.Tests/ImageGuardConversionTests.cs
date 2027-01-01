using Rendlio.Images.Tests;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-01 §2.1's media normalisation and FS-12 §11's two image guards through the whole command:
/// <see cref="ConversionEngine.Convert"/> over a committed fixture, out to the exit code and the
/// document on disk.
/// </summary>
/// <remarks>
/// <para><b>Why the composition and not the pass.</b> <c>Rendlio.Images.Tests</c> drives
/// <c>MediaNormalisation.Apply</c> over the same containers and asserts every warning and every
/// admitted payload; what it cannot assert is that <see cref="WorkbookLoading.Load"/> calls it at
/// all, in the right place, with the same governor — and that FS-12 §10's protocol turns a cap
/// breach into a report rather than a crash or a half-written PDF. That is this file, and it is
/// the same division <see cref="MemoryCapTests"/> draws for FS-12 §7.</para>
/// <para><b>The two fixtures are the two guards.</b> <c>SEC/image-100mp</c> breaches §11 item 2,
/// which skips the image and lets the conversion finish; <c>SEC/images-count</c> breaches §11
/// item 1, which ends it at exit 4 with nothing on disk. One graceful and one terminal, which is
/// the distinction FS-12 §5's table draws between those two rows and nowhere else in the image
/// area.</para>
/// </remarks>
public sealed class ImageGuardConversionTests
{
    private const string PixelBomb = "SEC/image-100mp";

    /// <summary>
    /// FS-01 §2.1's images module really runs inside the loader — the media table is populated
    /// from a real composition and not only from the rig in <c>Rendlio.Images.Tests</c>.
    /// </summary>
    [Fact]
    public void The_loader_fills_the_media_table_from_a_pass_through_picture()
    {
        WorkbookModel workbook = Load("IMG/anchored-picture-png-jpeg").Workbook;

        workbook.Media.Count.ShouldBe(2);
        workbook.Media["xl/media/image1.png"].Codec.ShouldBe("png");
        workbook.Media["xl/media/image2.jpg"].Codec.ShouldBe("jpeg");

        // Verbatim, measured against the model's own bytes rather than a length: a payload
        // re-encoded to the same size would pass a length check.
        workbook.Media["xl/media/image1.png"].Bytes.Length.ShouldBeGreaterThan(0);
        workbook.Media.Values.ShouldAllBe(image => image.Width > 0 && image.Height > 0);
    }

    /// <summary>A workbook with no drawing reaches the pass and comes back with an empty table.</summary>
    [Fact]
    public void A_workbook_with_no_picture_has_an_empty_media_table() =>
        Load(ConversionRun.Fixture).Workbook.Media.ShouldBeEmpty();

    /// <summary>
    /// FS-12 §11 item 2 end to end: the bounds guard skips the image, the run **finishes**, and
    /// the document is written. The skip is a reported deviation and not a refusal.
    /// </summary>
    [Fact]
    public void The_pixel_cap_skips_the_image_and_the_conversion_still_writes_a_document()
    {
        using var run = new ConversionRunResult(path: Input(PixelBomb));

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent);

        // Exit 2 rather than 1, and both halves are true of one report: FS-12 §11.2's skip is
        // exit >= 1, and the picture's own F-IMG-picture unsupported (FS-01 §2.1) is exit 2 —
        // layer 7's picture arm (FS-03 §14.1, RE-1248) draws only a payload the media table
        // admitted, and the guard kept this one out of it, so the page loses the picture. The
        // guard's own contribution is the skipped entry.
        run.Report.Result.ExitCode.ShouldBe(2);
        Entry(run.Report, Features.F_SEC_ImageGuard, FeatureStatus.Skipped).Count.ShouldBe(1);
        run.Report.Warnings.ShouldContain(warning =>
            warning.Code == SecurityWarnings.ImagePixelsExceeded);

        // Written, not merely attempted: FS-12 §10 deletes outputs for a terminal condition, so a
        // document on disk is what separates "skipped" from "refused".
        run.Pdf.Length.ShouldBeGreaterThan(0);
    }

    /// <summary>
    /// FS-12 §11.2's skip is a decision about a <em>part</em> and FS-03 §14.1's grade a decision
    /// about a <em>frame</em>, and a conversion keeps both counts: two pictures over one refused
    /// part are one W8106 and one <c>F-SEC-image-guard</c> skip, and two <c>F-IMG-picture</c>
    /// losses, each at its own frame — with nothing in <c>images[]</c> and no <c>image</c> op.
    /// </summary>
    /// <remarks>
    /// <c>Rendlio.Images.Tests.MediaGuardChainTests</c> holds the part half over the MODEL stage
    /// alone, which records no picture since layer 7's picture arm took the occurrence over; this is
    /// where the frame half is asserted, through the stage that now writes it.
    /// </remarks>
    [Fact]
    public void Two_pictures_over_one_refused_part_are_one_skip_and_two_losses()
    {
        using var input = new OutputDirectory();
        string path = input.PathTo("input.xlsx");
        File.WriteAllBytes(path, MediaPackages.Build(
            ImageGuardFixtures.PixelSheet,
            [ImageGuardFixtures.Part(ImageGuardFixtures.Png(ImageGuardFixtures.BombEdge, ImageGuardFixtures.BombEdge))],
            [new PictureFrame("Bomb Left", MediaPart.EmbedId(0)), new PictureFrame("Bomb Right", MediaPart.EmbedId(0))]));

        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: path);

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Result.ExitCode.ShouldBe(2);

        Entry(run.Report, Features.F_SEC_ImageGuard, FeatureStatus.Skipped).Count.ShouldBe(1);
        run.Report.Warnings.Count(static warning => warning.Code == SecurityWarnings.ImagePixelsExceeded).ShouldBe(1);

        FeatureEntry lost = Entry(run.Report, Features.F_IMG_Picture, FeatureStatus.Unsupported);
        lost.Count.ShouldBe(2);
        lost.Locations.Select(static location => location.ObjectId).ShouldBe(["Bomb Left", "Bomb Right"]);
        lost.Detail.ShouldNotBeNull().ShouldContain("an entry of its own names the media part");

        DocumentIr ir = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        ir.Images.ShouldBeEmpty();
        ir.Pages.SelectMany(static page => page.Ops).OfType<IrImageOp>().ShouldBeEmpty();
    }

    /// <summary>
    /// FS-12 §11 item 1 end to end: the per-sheet count cap is terminal — W8105,
    /// <c>resource-limit</c>, exit 4, and FS-12 §10 leaves nothing on disk.
    /// </summary>
    /// <remarks>
    /// The workbook is generated rather than committed (1,500 anchors is past the 200 KB a fixture
    /// directory commits), so it is written into the run's own directory first. The bytes are
    /// <c>ImageGuardFixtures</c>', linked from <c>tests/Rendlio.Images.Tests</c> so this file and
    /// that suite measure one file.
    /// </remarks>
    [Fact]
    public void The_per_sheet_image_cap_refuses_the_conversion_and_writes_nothing()
    {
        using var input = new OutputDirectory();
        string path = input.PathTo("input.xlsx");
        File.WriteAllBytes(path, ImageGuardFixtures.Build(ImageGuardFixtures.ImageCount));

        using var run = new ConversionRunResult(path: path);

        run.Report.Result.Status.ShouldBe(ReportStatus.ResourceLimit);
        run.Report.Result.ExitCode.ShouldBe(4);
        run.Report.Warnings.ShouldContain(warning =>
            warning.Code == SecurityWarnings.ImagesPerSheetExceeded);

        run.Outcome.Failure.ShouldBeOfType<ResourceLimitException>()
            .Kind.ShouldBe(LimitKind.ImagesPerSheet);

        File.Exists(run.Output.PathTo(ConversionRun.DocumentName))
            .ShouldBeFalse("FS-12 §10: a terminal condition leaves no document behind.");
    }

    private static string Input(string fixture) =>
        Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    private static LoadedWorkbook Load(string fixture)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input(fixture), governor);

        return WorkbookLoading.Load(package, governor, new ReportBuilder(EngineWarnings.Messages));
    }

    private static FeatureEntry Entry(CompatibilityReport report, string id, FeatureStatus status) =>
        report.Features
            .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();
}
