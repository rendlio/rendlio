using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Rendlio.Images.Tests;
using Rendlio.Layout;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using Rendlio.Text;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/IMG/anchored-pictures</c> through <see cref="ConversionEngine.Convert"/>: FS-03
/// §14.1's picture arm as a user meets it — the report, the PDF's image XObjects and the operators
/// that draw them, the PNG pages' pixels, and the same bytes on every run under every culture.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the whole conversion.</b> The arm draws from <c>WorkbookModel.Media</c>, which FS-01 §2.1's
/// images module fills at MODEL inside <c>WorkbookLoading</c> — so the layout suite sees the ops only
/// over a media table it built itself, and only a conversion carries a picture from the file's bytes
/// to a page. <c>ImgGoldenTests</c> holds the IR this run writes; this holds what the two back-ends
/// make of it.
/// </para>
/// <para>
/// <b>Pixels are read where nothing but one picture can paint them.</b> Each sample sits at the
/// centre of one of a picture's source pixels, mapped through FS-08 §8's 150 dpi
/// (<c>px = pt × 150 / 72</c>), and is asserted by the channel that dominates rather than by exact
/// value: the rasteriser resamples a 2 × 2 picture with a cubic filter, so a quadrant's centre is its
/// own colour blended a little with its neighbours'. The JPEG is the exception and is asserted
/// exactly — every one of its samples is 128, so no filter can move them.
/// </para>
/// </remarks>
public sealed class AnchoredPicturesConversionTests
{
    private const string Fixture = "IMG/anchored-pictures";

    /// <summary>The sibling whose two anchored payloads are the pass-through pair, one JPEG and one PNG.</summary>
    private const string PassThroughFixture = "IMG/anchored-picture-png-jpeg";

    /// <summary>FS-08 §8's resolution for these assertions: 150 dpi, the default.</summary>
    private const int Dpi = 150;

    /// <summary>
    /// The 140-byte JPEG <see cref="PassThroughFixture"/> carried until RE-1880 (SHA-256
    /// <c>08298b05…b024</c>), kept as a negative asset: its <c>SOF0</c> is
    /// <c>FF C0 00 0B 08 00 01 00 01 01 11 00</c>, one component and no component identifier, so the
    /// segment is a byte shorter than its own length field and a reader takes the next marker's
    /// <c>FF</c> for the component's quantization table.
    /// </summary>
    private const string MisframedJpegBase64 =
        "/9j/2wBDAAEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQH/"
        + "wAALCAABAAEBEQD/xAAUAAABAAAAAAAAAAAAAAAAAAAA/8QAFBAAAQAAAAAAAAAAAAAAAAAAAP/aAAgBAQAAPwAP/9k=";

    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    [Fact]
    public void The_report_carries_every_disposition_once_per_picture()
    {
        using var run = new Run(OutputFormat.Pdf);
        CompatibilityReport report = run.Outcome.Report;

        // The crop is drawn since RE-1298 and the turn since RE-1945, so nothing of a picture is lost.
        Rows(report, FeatureStatus.Approximated).ShouldBeEmpty();
        Rows(report, FeatureStatus.Skipped).ShouldBe(["Pictures!C6!Hidden picture", "Pictures!E6!Unprinted picture"]);

        // FS-09 §3: a conversion's report drops `rendered`, and nothing about a picture is lost.
        Rows(report, FeatureStatus.Rendered).ShouldBeEmpty();
        Rows(report, FeatureStatus.Unsupported).ShouldBeEmpty();

        report.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.PictureConstructNotApplied);

        ReportWarning cut = report.Warnings.Single(static warning => warning.Code == ShapeWarnings.FrameCutByPageBreak);
        cut.Location.ShouldNotBeNull().Sheet.ShouldBe("Break");

        // Every part is a pass-through payload: no codec row and no media warning.
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Metafile);
        report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W41", StringComparison.Ordinal));

        // Nothing is approximated and nothing unsupported: FS-09 §4's exit 0.
        run.Outcome.Status.ShouldBe(ReportStatus.Success);
        run.Outcome.ExitCode.ShouldBe(0);
    }

    /// <summary>
    /// The four <c>images[]</c> entries are four XObjects under either PDF profile — FS-07 §6's
    /// table has one row per payload whatever the profile, and its row 4 marks the RGBA PNG's
    /// <c>/SMask</c> "permitted in PDF/A-2" — and the seven ops are seven <c>Do</c>s.
    /// </summary>
    /// <param name="format">The PDF profile.</param>
    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    public void The_PDF_carries_four_image_XObjects_drawn_by_seven_Do_operators(OutputFormat format)
    {
        using var run = new Run(format);
        var pdf = new PdfFile(run.Single());

        List<PdfObject> images = [.. pdf.Objects.Where(static candidate => candidate.Name("/Subtype") == "Image")];

        // FS-07 §6 row 4: an RGBA PNG's alpha is an /SMask image of its own, referenced by its
        // picture's XObject; the source is one and the turned picture, which has corners to leave out,
        // another. The four images[] entries are the rest — one each, however many ops
        // name one, because the back-end writes an XObject per IR image.
        List<int> masks =
        [
            .. images.Select(static image => Regex.Match(image.Dictionary, @"/SMask\s+(\d+)\s+0\s+R", RegexOptions.None))
                .Where(static match => match.Success)
                .Select(static match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)),
        ];

        masks.Count.ShouldBe(2);
        images.Count(image => !masks.Contains(image.Number)).ShouldBe(4);

        // Five pictures drawn on page 1, and the straddling one once on each of pages 2 and 3.
        PdfStreams.PageContents(pdf)
            .Select(content => DoOperators(PdfStreams.InflateToText(PdfStreams.StreamBytes(pdf, content))))
            .ShouldBe([5, 1, 1]);
    }

    [Fact]
    public void The_PNG_pages_show_each_picture_at_its_rectangle_and_the_fill_through_its_transparent_pixel()
    {
        using var run = new Run(OutputFormat.Png);
        List<byte[]> pages = run.All();
        pages.Count.ShouldBe(3);

        using SKBitmap first = Decode(pages[0]);

        // Alpha PNG at (110.76, 73.92, 112.5, 40): its four source pixels' centres, a quarter of the
        // frame in from each edge. Top-right is fully transparent over the yellow B2:C3 fill.
        Dominant(first.GetPixel(Px(138.885), Px(83.92))).ShouldBe("red");
        Dominant(first.GetPixel(Px(195.135), Px(83.92))).ShouldBe("yellow");
        Dominant(first.GetPixel(Px(138.885), Px(103.92))).ShouldBe("blue");
        Dominant(first.GetPixel(Px(195.135), Px(103.92))).ShouldBe("green");

        // Grey JPEG at (291.84, 73.92, 120.72, 39.84), and the JPEG again, turned by 30° about the middle of
        // (50.4, 233.28, …): 50 pt along its own axis there is grey, and 50 pt along the row there is paper.
        first.GetPixel(Px(352.2), Px(93.84)).ShouldBe(new SKColor(128, 128, 128));
        first.GetPixel(Px(110.76), Px(253.2)).ShouldBe(new SKColor(128, 128, 128));
        first.GetPixel(Px(110.76 + 43.3), Px(253.2 + 25.0)).ShouldBe(new SKColor(128, 128, 128));
        first.GetPixel(Px(110.76 - 43.3), Px(253.2 - 25.0)).ShouldBe(new SKColor(128, 128, 128));
        IsWhite(first.GetPixel(Px(110.76 + 50.0), Px(253.2))).ShouldBeTrue("the picture is turned away from here");
        IsWhite(first.GetPixel(Px(110.76 - 50.0), Px(253.2))).ShouldBeTrue("the picture is turned away from here");

        // The absolute-anchored PNG at (50.4, 154, …): its top-left pixel is red over no fill.
        Dominant(first.GetPixel(Px(78.525), Px(164))).ShouldBe("red");

        // Neither absence painted: the hidden picture's and the unprinted one's rectangles are paper.
        IsWhite(first.GetPixel(Px(231.48), Px(173.52))).ShouldBeTrue("the hidden picture is on no page");
        IsWhite(first.GetPixel(Px(352.2), Px(173.52))).ShouldBeTrue("the unprinted picture is on no page");

        // Cropped PNG (RE-1298) at (231.48, 233.28, 120.72, 39.84): FS-03 §14.1 rounds the 1.5 columns
        // the crop leaves to both, so the frame shows the whole 2 x 2 source — red over blue just inside
        // its left edge, green at the bottom of the right column — and nothing is drawn left of it.
        Dominant(first.GetPixel(Px(233.33), Px(243.24))).ShouldBe("red");
        Dominant(first.GetPixel(Px(233.33), Px(263.16))).ShouldBe("blue");
        Dominant(first.GetPixel(Px(311.96), Px(263.16))).ShouldBe("green");
        IsWhite(first.GetPixel(Px(212.33), Px(253.2))).ShouldBeTrue("a cropped picture paints nothing beside its frame");

        // Split PNG: the same rectangle on two pages, cut twice. Page 2 shows its top row (red) down
        // to the clip at y 253.2 and nothing below; page 3 its bottom row (blue) from the clip at y 54.
        using SKBitmap second = Decode(pages[1]);
        Dominant(second.GetPixel(Px(171.12), Px(233.28))).ShouldBe("red");
        IsWhite(second.GetPixel(Px(171.12), Px(262))).ShouldBeTrue("page 2's clip ends at the break");

        using SKBitmap third = Decode(pages[2]);
        Dominant(third.GetPixel(Px(171.12), Px(73.92))).ShouldBe("blue");
        IsWhite(third.GetPixel(Px(171.12), Px(46))).ShouldBeTrue("page 3's clip starts at the break");
    }

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    [InlineData(OutputFormat.Png)]
    public void Two_runs_write_the_same_bytes(OutputFormat format)
    {
        // FS-00 §3 R4 over the arm's two outputs that are a function of an order: images[]'s ids,
        // which name the XObjects and decide the PDF's object numbering, and the paint order of the
        // ops on each page.
        using var first = new Run(format);
        using var second = new Run(format);

        Digests(second.All()).ShouldBe(Digests(first.All()));
    }

    [Theory]
    [InlineData("de-DE", OutputFormat.Pdf)]
    [InlineData("tr-TR", OutputFormat.Pdf)]
    [InlineData("de-DE", OutputFormat.Png)]
    [InlineData("tr-TR", OutputFormat.Png)]
    public void A_hostile_culture_writes_the_same_bytes(string culture, OutputFormat format)
    {
        // Every coordinate the arm produces is formatted into a content stream: de-DE writes a comma where
        // an operand needs a dot, tr-TR lower-cases an I to a dotless one. The reference run is taken under the invariant culture, so a path that
        // read the ambient culture cannot agree with itself and pass.
        //
        // Self-check first, for WorkbookToPdfFixtureTests' reason: on a host applying no culture data
        // every culture formats as the invariant one, and this theory would pass testing nothing.
        ConversionRun.ReferenceDate.ToString("d", new CultureInfo(culture))
            .ShouldNotBe(ConversionRun.ReferenceDate.ToString("d", CultureInfo.InvariantCulture), culture);

        List<byte[]> invariant = Under(CultureInfo.InvariantCulture, format);
        List<byte[]> hostile = Under(new CultureInfo(culture), format);

        Digests(hostile).ShouldBe(Digests(invariant), culture);
    }

    /// <summary>Each file's SHA-256, lower-case hex, in the order given.</summary>
    private static List<string> Digests(List<byte[]> files) =>
        [.. files.Select(static bytes => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant())];

    [Theory]
    [InlineData("IMG/vector-metafile", 2)]
    public void A_picture_whose_payload_is_not_drawn_is_still_one_unsupported_occurrence_per_frame(string fixture, int frames)
    {
        // The package whose parts FS-01 §2.1 does not admit: its verdict is the one it had before
        // layer 7 drew pictures — one `unsupported` per frame, one codec row and one W41xx per part,
        // exit 2 — now written by the picture arm rather than the pre-render emitter, and with no
        // `image` op on any page. IMG/raster-transcode left this theory with RE-1253: its three
        // parts are transcoded and drawn, which RasterTranscodeConversionTests reads.
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));
        CompatibilityReport report = run.Report;

        FeatureEntry pictures = report.Features.Single(static entry => entry.Id == Features.F_IMG_Picture);
        pictures.Status.ShouldBe(FeatureStatus.Unsupported);
        pictures.Count.ShouldBe(frames);

        report.Features.Single(static entry => entry.Id is Features.F_IMG_Transcode or Features.F_IMG_Metafile)
            .Count.ShouldBe(frames);
        report.Warnings.Count(static warning => warning.Code.StartsWith("W41", StringComparison.Ordinal)).ShouldBe(frames);
        report.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.PictureConstructNotApplied);
        run.Outcome.ExitCode.ShouldBe(2);

        Rendlio.Ir.DocumentIr ir = Rendlio.Ir.IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        ir.Images.ShouldBeEmpty();
        ir.Pages.SelectMany(static page => page.Ops).OfType<Rendlio.Ir.IrImageOp>().ShouldBeEmpty();
    }

    /// <summary>
    /// A picture whose header passes FS-12 §11.2's guard and whose pixels do not decode is admitted,
    /// graded and drawn as an <c>image</c> op — FS-01 §2.1's images module reads a header and never
    /// a pixel — so it is the back-end that loses it, by FS-07 §6's fallback: the run finishes, the
    /// document is written, and the report names the image and the cause, W7006 from the PDF
    /// emitter and W7005 from the rasteriser, at exit 2.
    /// </summary>
    /// <param name="format">The back-end.</param>
    /// <param name="jpeg">Whether the payload is the JPEG rather than the PNG.</param>
    /// <param name="code">The warning that back-end owes.</param>
    /// <remarks>
    /// <para>
    /// The route every workbook with a damaged picture takes now that pictures draw, and no
    /// committed fixture carries one: the PNG states 2 × 2 in its <c>IHDR</c> and holds one scanline
    /// of one pixel, the JPEG stops after its frame header. Both decoders refuse such bytes with the
    /// one exception type each back-end turns into its fallback; anything else they threw would end
    /// the conversion at exit 5, and this is the test that would say so.
    /// </para>
    /// <para>
    /// The JPEG is asked of both back-ends. Until RE-1880 it was asked of the rasteriser only:
    /// FS-07 §6 row 1 copied a baseline JPEG into the PDF verbatim and decoded nothing, so the PDF
    /// emitter could not see what the rasteriser refused, and wrote the header-only stream into the
    /// file under a report that said nothing. Row 1 now reads the payload through the same decoder
    /// first.
    /// </para>
    /// </remarks>
    [Theory]
    [InlineData(OutputFormat.Pdf, false, Rendlio.Render.Pdf.PdfWarnings.ImageNotDrawn)]
    [InlineData(OutputFormat.Pdf, true, Rendlio.Render.Pdf.PdfWarnings.ImageNotDrawn)]
    [InlineData(OutputFormat.PdfA, true, Rendlio.Render.Pdf.PdfWarnings.ImageNotDrawn)]
    [InlineData(OutputFormat.Png, false, Rendlio.Render.Png.PngWarnings.ImageNotDrawn)]
    [InlineData(OutputFormat.Png, true, Rendlio.Render.Png.PngWarnings.ImageNotDrawn)]
    public void A_picture_whose_pixels_do_not_decode_is_lost_by_the_back_end_and_reported(
        OutputFormat format,
        bool jpeg,
        string code)
    {
        using var input = new OutputDirectory();
        string path = input.PathTo("input.xlsx");
        MediaPart part = jpeg
            ? new MediaPart("xl/media/image1.jpeg", "jpeg", "image/jpeg", ImageGuardFixtures.Jpeg(8, 8))
            : new MediaPart("xl/media/image1.png", "png", "image/png", ImageGuardFixtures.Png(2, 2));
        File.WriteAllBytes(path, MediaPackages.Build("Damaged", [part], [new PictureFrame("Damaged Picture", MediaPart.EmbedId(0))]));

        using var run = new Run(format, path);

        run.Outcome.Failure.ShouldBeNull();
        run.All().ShouldNotBeEmpty("FS-00 §10: a picture that does not draw is a report entry, not a refusal to write");
        run.Outcome.ExitCode.ShouldBe(2);

        CompatibilityReport report = run.Outcome.Report;
        report.Warnings.Single(warning => warning.Code == code).Location.ShouldNotBeNull().ObjectId.ShouldBe("images[0]");
        report.Features.Single(static entry => entry.Id == Features.F_PDF_Images && entry.Status == FeatureStatus.Unsupported)
            .Locations.ShouldAllBe(static location => location.ObjectId == "images[0]");

        // Layer 7 drew the picture — `rendered`, which FS-09 §3 drops from a conversion's report — so
        // the one loss in the report is the back-end's, and the picture is not reported lost twice.
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
    }

    /// <summary>
    /// <see cref="MisframedJpegBase64"/> — a header every reader admits over a stream no decoder
    /// reads — is refused by both back-ends with one sentence at one rung, and the PDF carries no
    /// image at all rather than a stream a viewer has to refuse.
    /// </summary>
    /// <remarks>
    /// The two back-ends disagreed about these bytes until RE-1880: the rasteriser refused them
    /// with W7005 at exit 2, and the PDF emitter copied them verbatim into a <c>DCTDecode</c>
    /// stream under a report that said nothing, at exit 1 — a stream MuPDF and Pillow refuse as
    /// well. <c>ImageHeader</c> reads a 1 × 1, 8-bit, one-component baseline
    /// frame from them, which is every field FS-07 §6 row 1 asks, so only the decode can say no.
    /// </remarks>
    [Fact]
    public void The_misframed_JPEG_is_refused_by_both_back_ends_with_one_sentence_at_one_rung()
    {
        byte[] jpeg = Convert.FromBase64String(MisframedJpegBase64);
        jpeg.Length.ShouldBe(140);

        Rendlio.Ir.ImageHeader.TryRead(jpeg, out Rendlio.Ir.ImageHeader header).ShouldBeTrue("the frame header reads");
        (header.Width, header.Height, header.Components, header.JpegPrecision).ShouldBe((1, 1, 1, 8));
        header.JpegProcess.ShouldBe(Rendlio.Ir.JpegProcess.Baseline);
        Should.Throw<InvalidDataException>(() => Rendlio.Ir.JpegDecoder.Decode(jpeg, 100_000_000L));

        using var input = new OutputDirectory();
        string path = input.PathTo("input.xlsx");
        File.WriteAllBytes(path, MediaPackages.Build(
            "Logos",
            [new MediaPart("xl/media/image1.jpg", "jpg", "image/jpeg", jpeg)],
            [new PictureFrame("Logo JPEG", MediaPart.EmbedId(0))]));

        using var pdf = new Run(OutputFormat.Pdf, path);
        using var png = new Run(OutputFormat.Png, path);

        string sentence = NotDrawn(pdf, Rendlio.Render.Pdf.PdfWarnings.ImageNotDrawn);
        sentence.ShouldBe("Image '0' not drawn: its bytes could not be decoded.");
        NotDrawn(png, Rendlio.Render.Png.PngWarnings.ImageNotDrawn).ShouldBe(sentence);

        new PdfFile(pdf.Single()).Objects.ShouldNotContain(static candidate => candidate.Name("/Subtype") == "Image");

        static string NotDrawn(Run run, string code)
        {
            run.Outcome.Failure.ShouldBeNull();
            run.All().ShouldNotBeEmpty("FS-00 §10: a picture that does not draw is a report entry, not a refusal to write");
            run.Outcome.ExitCode.ShouldBe(2);

            CompatibilityReport report = run.Outcome.Report;
            report.Features.Single(static entry => entry.Id == Features.F_PDF_Images && entry.Status == FeatureStatus.Unsupported)
                .Count.ShouldBe(1);

            ReportWarning refusal = report.Warnings.Single(warning => warning.Code == code);
            refusal.Location.ShouldNotBeNull().ObjectId.ShouldBe("images[0]");
            return refusal.Message;
        }
    }

    /// <summary>
    /// <see cref="PassThroughFixture"/> draws its JPEG on both back-ends at exit 0, with no warning,
    /// and the JPEG is a picture rather than bytes a viewer has to refuse: the PDF's <c>DCTDecode</c> stream is the part's own bytes, this tree's decoder and
    /// Skia's both read them as one grey sample, and the PNG page carries that sample at the frame.
    /// </summary>
    /// <remarks>
    /// The package's JPEG decoded nowhere until RE-1880 — its generator dropped the component
    /// identifier from <c>SOF0</c> — and nothing here could see it: the PDF route copied the stream
    /// unread under a clean report, and no test converted the package to PNG, where the raster route
    /// refused it at exit 2. <c>WorkbookInspectionTests</c> holds the PDF conversion to the
    /// diagnose's rung; this holds both conversions to the picture.
    /// </remarks>
    [Fact]
    public void The_pass_through_fixture_draws_its_JPEG_on_both_back_ends_and_reports_nothing_but_its_font()
    {
        string input = Path.Combine(RepoPaths.Fixture(PassThroughFixture), "input.xlsx");
        byte[] part = Part(input, "xl/media/image2.jpg");

        // A decoder this repository did not write reads the committed bytes, and so does the one
        // both back-ends call.
        using (SKBitmap outside = SKBitmap.Decode(part) ?? throw new InvalidOperationException("Skia did not decode the JPEG part."))
        {
            (outside.Width, outside.Height).ShouldBe((1, 1));
            outside.GetPixel(0, 0).ShouldBe(new SKColor(128, 128, 128));
        }

        Rendlio.Ir.DecodedImage decoded = Rendlio.Ir.JpegDecoder.Decode(part, 100_000_000L);
        (decoded.Width, decoded.Height).ShouldBe((1, 1));
        decoded.Rgb.ShouldBe([128, 128, 128]);

        using var pdf = new Run(OutputFormat.Pdf, input);
        using var png = new Run(OutputFormat.Png, input);
        HasNothingToReport(pdf);
        HasNothingToReport(png);

        // FS-07 §6 row 1 at the far end: the stream is the part, byte for byte.
        var file = new PdfFile(pdf.Single());
        PdfObject stream = file.Objects.Single(static candidate =>
            candidate.Name("/Subtype") == "Image" && candidate.Name("/Filter") == "DCTDecode");
        PdfStreams.StreamBytes(file, stream).ShouldBe(part);

        // The PNG page, at the centre of the frame the display list put the JPEG in.
        using ConversionRunResult laidOut = ConversionRun.Run(emitIr: true, path: input);
        Rendlio.Ir.DocumentIr ir = Rendlio.Ir.IrJson.ReadUtf8(File.ReadAllBytes(laidOut.Output.PathTo(ConversionRun.IrName)));
        int jpegId = ir.Images.Single(static image => image.Codec == "jpeg").Id;
        Rendlio.Ir.IrRect frame = ir.Pages.ShouldHaveSingleItem().Ops
            .OfType<Rendlio.Ir.IrImageOp>()
            .Single(op => op.ImageId == jpegId)
            .Rect;

        using SKBitmap page = Decode(png.All().ShouldHaveSingleItem());
        page.GetPixel(Px(frame.X + (frame.W / 2)), Px(frame.Y + (frame.H / 2))).ShouldBe(new SKColor(128, 128, 128));

        static void HasNothingToReport(Run run)
        {
            run.Outcome.Failure.ShouldBeNull();

            // The workbook has no style part, so its font is Excel's own default, which is not bundled (FS-01 §6.4).
            run.Outcome.ExitCode.ShouldBe(1);
            run.Outcome.Report.Warnings.Where(static warning => warning.Severity >= WarningSeverity.Warn)
                .ShouldHaveSingleItem().Code.ShouldBe(TextWarnings.NoMetricCompatibleSubstitute);
            run.Outcome.Report.Features.Where(static entry =>
                    entry.Status == FeatureStatus.Unsupported || entry.Status == FeatureStatus.Approximated)
                .Select(static entry => entry.Id)
                .ShouldBe([Features.F_TXT_MetricSubst, Features.F_TXT_Resolution]);
        }
    }

    /// <summary>One entry of a committed package, read the way any ZIP reader would.</summary>
    /// <param name="package">The package's path.</param>
    /// <param name="entryName">The entry.</param>
    /// <returns>Its bytes.</returns>
    private static byte[] Part(string package, string entryName)
    {
        using ZipArchive archive = ZipFile.OpenRead(package);
        using Stream entry = archive.GetEntry(entryName).ShouldNotBeNull(entryName).Open();
        using var bytes = new MemoryStream();
        entry.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>
    /// FS-08 §3's "first use" is the laid-out document's: with only <c>Break</c> selected, its PNG —
    /// the third entry when the whole workbook is converted — is the first and only entry, and the
    /// op on each of its two pages names id 0.
    /// </summary>
    [Fact]
    public void A_sheet_filter_numbers_the_images_its_own_pages_draw_from_zero()
    {
        using ConversionRunResult run = ConversionRun.Run(
            ConversionRun.Options(sheets: ["Break"]),
            emitIr: true,
            path: InputPath);

        Rendlio.Ir.DocumentIr ir = Rendlio.Ir.IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));

        ir.Images.ShouldHaveSingleItem().Sha256.ShouldBe("f41d16af12631c91bf16091d4ed0ebcd9dab7331836a79e77a7d0eb938618276");
        ir.Pages.Select(static page => page.Ops.OfType<Rendlio.Ir.IrImageOp>().ShouldHaveSingleItem().ImageId).ShouldBe([0, 0]);
        Rendlio.Ir.IrValidator.Validate(ir).Errors.ShouldBeEmpty();
    }

    /// <summary>One run's output files and its W3023 turn, under a culture.</summary>
    private static List<byte[]> Under(CultureInfo culture, OutputFormat format)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            using var run = new Run(format);
            return run.All();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>The picture rows at one status, as <c>sheet!ref!name</c>.</summary>
    private static List<string> Rows(CompatibilityReport report, FeatureStatus status) =>
    [
        .. report.Features
            .Where(entry => entry.Id == Features.F_IMG_Picture && entry.Status == status)
            .SelectMany(static entry => entry.Locations)
            .Select(static location => $"{location.Sheet}!{location.Ref}!{location.ObjectId}"),
    ];

    /// <summary>How many XObjects one page's operator text paints.</summary>
    private static int DoOperators(string operators) =>
        Regex.Count(operators, @"/[A-Za-z0-9]+\s+Do\b", RegexOptions.None);

    /// <summary>A page point as a device pixel at <see cref="Dpi"/>.</summary>
    private static int Px(double points) => (int)Math.Floor(points * Dpi / 72.0);

    private static SKBitmap Decode(byte[] png) =>
        SKBitmap.Decode(png) ?? throw new InvalidOperationException("a page did not decode.");

    private static bool IsWhite(SKColor color) => color.Red > 250 && color.Green > 250 && color.Blue > 250;

    /// <summary>Which of five colours a pixel is, by its dominant channels, or <c>"other"</c>.</summary>
    private static string Dominant(SKColor color) => (color.Red > 200, color.Green > 200, color.Blue > 200, color.Red < 80, color.Green < 80, color.Blue < 80) switch
    {
        (true, false, false, false, true, true) => "red",
        (false, true, false, true, false, true) => "green",
        (false, false, true, true, true, false) => "blue",
        (true, true, false, false, false, true) => "yellow",
        _ => "other " + color,
    };

    /// <summary>
    /// One conversion of the fixture — or of the workbook at <c>path</c> — to a PDF or to a PNG set,
    /// in a fresh directory.
    /// </summary>
    private sealed class Run : IDisposable
    {
        internal Run(OutputFormat format, string? path = null)
        {
            string input = path ?? InputPath;
            Output = new OutputDirectory();
            Outcome = ConversionEngine.Convert(
                ConversionRun.Request(input, ConversionRun.Options(format: format, dpi: Dpi)),
                WorkbookConversion.ForFile(
                    input,
                    format == OutputFormat.Png
                        ? ConversionDestination.ToDirectory(Output.FullPath, null)
                        : ConversionDestination.ToFile(Output.PathTo(ConversionRun.DocumentName), null),
                    RecalcEngineSources.None),
                static _ => { });
        }

        internal ConversionOutcome Outcome { get; }

        private OutputDirectory Output { get; }

        /// <summary>Every file the run wrote, in name order — the PDF, or the pages in page order.</summary>
        internal List<byte[]> All() => [.. Output.FileNames().Select(name => File.ReadAllBytes(Output.PathTo(name)))];

        /// <summary>The one file the run wrote.</summary>
        internal byte[] Single() => All().ShouldHaveSingleItem();

        public void Dispose() => Output.Dispose();
    }
}
