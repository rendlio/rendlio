using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/IMG/picture-crop</c> through <see cref="ConversionEngine.Convert"/>: FS-03
/// §14.1's crop arm over markup desktop Excel wrote — the report, the PDF, and the PNG pages' pixels
/// inside and outside every crop's window.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the expectations are read off the golden.</b> The workbook is an Excel save on a 168-dpi
/// display, so its anchors are offsets on Excel's grid at that resolution and every rectangle §14
/// resolves from them is an awkward number on this engine's. What this class claims does not depend
/// on those numbers: that each crop Excel wrote reaches the page as §14.1's inverse — a ratio between
/// two rectangles of the golden — and that the pixels inside each window are the source pixels the
/// inverse puts there, which follows from where the golden draws the whole raster. The golden's own
/// bytes are <c>ImgGoldenTests</c>' to hold.
/// </para>
/// <para>
/// <b>The source raster is known pixel for pixel</b>: <c>quad.png</c>, 64 × 32, four quadrants —
/// <c>dc1e1e</c>, <c>1ea01e</c>, <c>1e3cdc</c>, <c>f0dc14</c> clockwise from the top left — and an
/// 8 × 4 black notch in the top-left corner (<c>tools/oracle-probe/fs03-pictures.ps1</c>). A sample is
/// classified by the nearest of those colours and paper, and is taken only where no quadrant edge,
/// notch edge or clip edge is within reach of the rasteriser's filter.
/// </para>
/// </remarks>
public sealed class PictureCropConversionTests
{
    private const string Fixture = "IMG/picture-crop";

    /// <summary>The fixture's one drawing part, which states every picture's <c>a:srcRect</c>.</summary>
    private const string DrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>FS-08 §8's resolution for these assertions: 150 dpi, the default.</summary>
    private const int Dpi = 150;

    /// <summary>The source raster's width and height in pixels.</summary>
    private const double SourceWidth = 64.0;

    private const double SourceHeight = 32.0;

    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    private static string GoldenPath => Path.Combine(RepoPaths.Fixture(Fixture), "expected.ir.json");

    /// <summary>
    /// The crop is drawn and the flip beside it is not: one <c>approximated</c> picture, whose W3023
    /// names <c>@flipH</c> alone; the break's W4212; nothing skipped and nothing unsupported.
    /// </summary>
    [Fact]
    public void The_report_names_the_flip_and_never_the_crop()
    {
        using var run = new Run(OutputFormat.Pdf);
        CompatibilityReport report = run.Outcome.Report;

        Rows(report, FeatureStatus.Approximated).ShouldBe(["Crop!E12!Flipped crop"]);
        Rows(report, FeatureStatus.Skipped).ShouldBeEmpty();
        Rows(report, FeatureStatus.Unsupported).ShouldBeEmpty();

        report.Warnings.Where(static warning => warning.Code == LayoutWarnings.PictureConstructNotApplied)
            .Select(static warning => warning.Message)
            .ShouldBe(["Picture 'Flipped crop': a:xfrm/@flipH not applied; the picture is drawn stretched to its anchor rectangle (FS-03 §14.1)"]);

        report.Warnings.Single(static warning => warning.Code == ShapeWarnings.FrameCutByPageBreak)
            .Message.ShouldStartWith("1 ");

        run.Outcome.ExitCode.ShouldBe(1);
    }

    /// <summary>
    /// One media part is one XObject however many pictures crop it, and the six ops are six
    /// <c>Do</c>s: five pictures on page 1, the straddling crop again on page 2.
    /// </summary>
    [Fact]
    public void The_PDF_draws_one_XObject_six_times()
    {
        using var run = new Run(OutputFormat.Pdf);
        var pdf = new PdfFile(run.Single());

        pdf.Objects.Count(static candidate => candidate.Name("/Subtype") == "Image").ShouldBe(1);
        PdfStreams.PageContents(pdf)
            .Select(content => Regex.Count(PdfStreams.InflateToText(PdfStreams.StreamBytes(pdf, content)), @"/[A-Za-z0-9]+\s+Do\b", RegexOptions.None))
            .ShouldBe([5, 1]);
    }

    /// <summary>
    /// Each crop Excel's writer stated reaches the page as §14.1's inverse: the whole raster's
    /// rectangle is the window's divided by the visible fraction, shifted by the cropped-off share —
    /// read off the golden for the four <c>a:srcRect</c>s the workbook carries.
    /// </summary>
    [Fact]
    public void Each_crop_Excel_wrote_reaches_the_page_as_section_14_1s_inverse()
    {
        DocumentIr golden = IrJson.ReadUtf8(File.ReadAllBytes(GoldenPath));

        // In document order: Inset crop, Outset crop, Flipped crop, Straddling crop — the control
        // is not cropped and carries no window of its own. The fractions are the markup's.
        (double Left, double Top, double Right, double Bottom)[] markup =
        [
            (0.25, 0.125, 0.5, 0.375),
            (-0.25, -0.25, 0.0, 0.0),
            (0.25, 0.125, 0.5, 0.375),
            (0.25, 0.125, 0.0, 0.125),
        ];

        List<(IrRect Clip, IrRect Window, IrRect Image)> windows = Windows(golden.Pages[0]);
        windows.Count.ShouldBe(markup.Length);

        for (int at = 0; at < markup.Length; at++)
        {
            (double left, double top, double right, double bottom) = markup[at];
            (_, IrRect window, IrRect image) = windows[at];

            // The golden rounds to 1e-4 pt (FS-08 §6), so the ratios are good to well inside 1e-3.
            image.W.ShouldBe(window.W / (1 - left - right), 1e-3, $"picture {at}: width");
            image.H.ShouldBe(window.H / (1 - top - bottom), 1e-3, $"picture {at}: height");
            image.X.ShouldBe(window.X - (left * image.W), 1e-3, $"picture {at}: x");
            image.Y.ShouldBe(window.Y - (top * image.H), 1e-3, $"picture {at}: y");
        }

        // And the straddling crop's second page carries the same window and image, moved together.
        (IrRect _, IrRect secondWindow, IrRect secondImage) = Windows(golden.Pages[1]).ShouldHaveSingleItem();
        (secondWindow.Y - secondImage.Y).ShouldBe(windows[3].Window.Y - windows[3].Image.Y, 1e-3);
        secondImage.W.ShouldBe(windows[3].Image.W);
        secondImage.H.ShouldBe(windows[3].Image.H);
    }

    /// <summary>
    /// Inside every crop's window the PNG shows the source pixels §14.1's inverse puts there; between
    /// a window and the whole raster's rectangle it shows paper — the crop's own clip cutting what an
    /// inset hides, and the outset's margin, which the raster never reaches.
    /// </summary>
    [Fact]
    public void Every_window_shows_its_part_of_the_source_and_nothing_outside_it()
    {
        DocumentIr golden = IrJson.ReadUtf8(File.ReadAllBytes(GoldenPath));
        using var run = new Run(OutputFormat.Png);
        List<byte[]> pages = run.All();
        pages.Count.ShouldBe(golden.Pages.Count);

        int samples = 0;
        int paper = 0;
        for (int page = 0; page < pages.Count; page++)
        {
            using SKBitmap bitmap = Decode(pages[page]);
            foreach ((IrRect clip, IrRect window, IrRect image) in Windows(golden.Pages[page]))
            {
                IrRect visible = Intersect(clip, window);
                for (int i = 1; i <= 9; i += 2)
                {
                    for (int j = 1; j <= 9; j += 2)
                    {
                        double x = visible.X + (visible.W * i / 10.0);
                        double y = visible.Y + (visible.H * j / 10.0);
                        if (Expected(image, x, y, visible) is not { } colour)
                        {
                            continue;
                        }

                        Classify(bitmap.GetPixel(Px(x), Px(y))).ShouldBe(colour, $"page {page + 1} at ({x:0.##}, {y:0.##})");
                        samples++;
                    }
                }

                // Paper between the window and the raster, on whichever side there is room: left of an
                // inset's window, and inside an outset's frame left of its raster.
                double gapLeft = Math.Min(window.X, image.X);
                double gapRight = Math.Max(window.X, image.X);
                double middleY = visible.Y + (visible.H / 2.0);
                if (gapRight - gapLeft > 8.0 && gapLeft >= clip.X)
                {
                    Classify(bitmap.GetPixel(Px((gapLeft + gapRight) / 2.0), Px(middleY))).ShouldBe("paper", $"page {page + 1}: the gap left of {window}");
                    paper++;
                }
            }
        }

        samples.ShouldBeGreaterThan(50, "a lattice that classified almost nothing tests almost nothing");
        paper.ShouldBe(5, "four insets' clipped margins (one twice, across the break) and one outset's empty margin");
    }

    /// <summary>
    /// The PDF carries every crop the way the IR states it: a cropped picture's <c>Do</c> sits under
    /// two clips — its page's, then its own window — and its <c>cm</c> places the whole raster over
    /// the rectangle §14.1's inverse recovers, while the control's sits under its page's clip alone.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the operators and not the pixels.</b> The PNG pages are sampled above; a PDF is shown by a
    /// viewer this suite does not run, so what it shows is fixed by its operators and by nothing else.
    /// An emitter that lost a window's <c>re W n</c> would show the cropped-away raster in the PDF
    /// alone, and the XObject and <c>Do</c> counts above cannot see that.
    /// </para>
    /// <para>
    /// FS-07 §3 writes IR coordinates verbatim after the page's flip prefix and §4's <c>Image</c> row
    /// places the XObject with <c>w 0 0 -h x y+h cm</c>, so each operand is the golden's own value — to
    /// the golden's 1e-4 rounding, and one step more where the matrix's <c>y + h</c> is a sum.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_PDF_draws_each_crop_under_its_own_window_over_the_uncropped_rectangle()
    {
        DocumentIr golden = IrJson.ReadUtf8(File.ReadAllBytes(GoldenPath));
        using var run = new Run(OutputFormat.Pdf);
        var pdf = new PdfFile(run.Single());
        IReadOnlyList<PdfObject> contents = PdfStreams.PageContents(pdf);
        contents.Count.ShouldBe(golden.Pages.Count);

        List<int> windowed = [];
        for (int page = 0; page < contents.Count; page++)
        {
            List<Placement> expected = Pictures(golden.Pages[page]);
            List<Placement> drawn = Placements(PdfStreams.InflateToText(PdfStreams.StreamBytes(pdf, contents[page])));
            drawn.Count.ShouldBe(expected.Count, $"page {page + 1}: one Do per image op");

            for (int at = 0; at < drawn.Count; at++)
            {
                string picture = $"page {page + 1}, picture {at}";
                drawn[at].Clips.Count.ShouldBe(expected[at].Clips.Count, $"{picture}: the clips its Do is drawn under");
                for (int clip = 0; clip < drawn[at].Clips.Count; clip++)
                {
                    ShouldBeNear(drawn[at].Clips[clip], expected[at].Clips[clip], $"{picture}, clip {clip}");
                }

                ShouldBeNear(drawn[at].Image, expected[at].Image, $"{picture}, the XObject's placement");
            }

            windowed.Add(drawn.Count(static placement => placement.Clips.Count == 2));
        }

        // Four crops on page 1 and the straddling one again on page 2: the comparison above is over
        // the crop arm, not over a document with no window in it.
        windowed.ShouldBe([4, 1]);
    }

    /// <summary>
    /// A crop leaving less than one source pixel visible on one axis paints nothing and is
    /// <c>skipped</c> by both verbs, through the drawing reader and the payload header the product
    /// itself reads — and the rule is read on that axis: two per cent of the source's 64 columns is
    /// 1.28 columns and is drawn, two per cent of its 32 rows is 0.64 of a row and is not.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the fixture is rewritten here rather than carrying the case.</b> Excel's object model
    /// never writes such a crop — <c>FS-03-picture-crop.md</c> §4 found it clamping the second side —
    /// so a desktop save cannot hold one, and the arm's own tests hand the rule a payload whose bounds
    /// they state. This takes the committed package and rewrites two <c>a:srcRect</c>s, so the rule
    /// meets the sides the drawing reader parsed and the bounds FS-01 §2.1's images module read out of
    /// the PNG's own header. Both windows sit inside the record's brackets: §5 drew nothing at 0.599
    /// and 0.750 of a pixel, and one column from 1.001 to 1.449.
    /// </para>
    /// <para>
    /// <b>The two crops are each other's control.</b> Read on the wrong axis, the rule would draw the
    /// 0.64-row sliver (2 % of 64 is 1.28) and skip the 1.28-column one (2 % of 32 is 0.64); read on
    /// neither, it would draw both. Each sliver lies inside one band of the source — columns 12.8 to
    /// 14.08 are red over blue, rows 6.4 to 7.04 red beside green, both clear of the notch — so the
    /// pixels say which part of the source was drawn, and where nothing should be, that nothing was.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_crop_leaving_under_one_source_pixel_on_an_axis_is_skipped_and_one_leaving_more_is_drawn()
    {
        using var scratch = new OutputDirectory();
        string input = WithCrops(
            scratch.FullPath,
            ("Control", "<a:srcRect l=\"20000\" r=\"78000\"/>"),
            ("Outset crop", "<a:srcRect t=\"20000\" b=\"78000\"/>"));

        // The conversion: the row sliver is skipped, a faithful absence that names nothing in W3023;
        // the column sliver is drawn, so a conversion's report is silent about it (FS-09 §3).
        using ConversionRunResult converted = ConversionRun.Run(emitIr: true, path: input);
        CompatibilityReport report = converted.Report;
        Rows(report, FeatureStatus.Skipped).ShouldBe(["Crop!A10!Outset crop"]);
        Detail(report, FeatureStatus.Skipped).ShouldContain("less than one pixel of its source visible");
        Rows(report, FeatureStatus.Approximated).ShouldBe(["Crop!E12!Flipped crop"]);
        Rows(report, FeatureStatus.Unsupported).ShouldBeEmpty();
        report.Warnings.Where(static warning => warning.Code == LayoutWarnings.PictureConstructNotApplied)
            .Select(static warning => warning.Location?.ObjectId)
            .ShouldBe(["Flipped crop"]);
        converted.Outcome.ExitCode.ShouldBe(1);

        // The IR: one image op fewer on page 1 than the committed fixture draws, and the column
        // sliver drawn by §14.1's inverse — its raster fifty times its window's width, a fifth of it
        // left of the window, and its window's own height.
        DocumentIr ir = IrJson.ReadUtf8(File.ReadAllBytes(converted.Output.PathTo(ConversionRun.IrName)));
        ir.Pages.Select(static page => page.Ops.OfType<IrImageOp>().Count()).ShouldBe([4, 1]);
        List<(IrRect Clip, IrRect Window, IrRect Image)> windows = Windows(ir.Pages[0]);
        windows.Count.ShouldBe(4, "Control, Inset crop, Flipped crop and Straddling crop, in document order");
        (IrRect clip, IrRect sliver, IrRect raster) = windows[0];
        raster.W.ShouldBe(sliver.W / 0.02, 1e-2);
        raster.X.ShouldBe(sliver.X - (0.2 * raster.W), 1e-2);
        raster.H.ShouldBe(sliver.H, 1e-3);
        raster.Y.ShouldBe(sliver.Y, 1e-3);

        // The PDF: four Dos on page 1 where the committed fixture has five.
        var pdf = new PdfFile(converted.Pdf);
        PdfStreams.PageContents(pdf)
            .Select(content => Regex.Count(PdfStreams.InflateToText(PdfStreams.StreamBytes(pdf, content)), @"/[A-Za-z0-9]+\s+Do\b", RegexOptions.None))
            .ShouldBe([4, 1]);

        // The PNG: the column sliver shows source column 13, red over blue, wherever the filter cannot
        // blend a second colour in; and the row sliver's frame — the committed golden's, since its
        // anchor is untouched — is paper where its red and green halves would be.
        using var png = new Run(OutputFormat.Png, input);
        using SKBitmap first = Decode(png.All()[0]);

        IrRect visible = Intersect(clip, sliver);
        int samples = 0;
        for (int i = 1; i <= 9; i += 2)
        {
            for (int j = 1; j <= 9; j += 2)
            {
                double x = visible.X + (visible.W * i / 10.0);
                double y = visible.Y + (visible.H * j / 10.0);
                if (Expected(raster, x, y, visible) is not { } colour)
                {
                    continue;
                }

                colour.ShouldBeOneOf("red", "blue");
                Classify(first.GetPixel(Px(x), Px(y))).ShouldBe(colour, $"the column sliver at ({x:0.##}, {y:0.##})");
                samples++;
            }
        }

        samples.ShouldBeGreaterThanOrEqualTo(10, "a lattice that classified almost nothing tests almost nothing");

        DocumentIr golden = IrJson.ReadUtf8(File.ReadAllBytes(GoldenPath));
        IrRect skipped = Windows(golden.Pages[0])[1].Window;
        foreach (double across in new[] { 0.25, 0.75 })
        {
            double x = skipped.X + (skipped.W * across);
            double y = skipped.Y + (skipped.H / 2.0);
            Classify(first.GetPixel(Px(x), Px(y))).ShouldBe("paper", $"the skipped row sliver's frame at ({x:0.##}, {y:0.##})");
        }

        // The diagnose: the same skipped row with the same sentence, and the three faithful pictures
        // graded `rendered` — the column sliver among them.
        ConversionOutcome diagnosed = Inspect(input);
        Rows(diagnosed.Report, FeatureStatus.Skipped).ShouldBe(["Crop!A10!Outset crop"]);
        Detail(diagnosed.Report, FeatureStatus.Skipped).ShouldBe(Detail(report, FeatureStatus.Skipped));
        Rows(diagnosed.Report, FeatureStatus.Approximated).ShouldBe(["Crop!E12!Flipped crop"]);
        diagnosed.Report.Features
            .Where(static entry => entry.Id == Features.F_IMG_Picture && entry.Status == FeatureStatus.Rendered)
            .Sum(static entry => entry.Count)
            .ShouldBe(3);
    }

    /// <summary>
    /// Two conversions of the fixture write the same PDF, and the same PNG pages, byte for byte
    /// (FS-00 §3 R4, FS-07 §8).
    /// </summary>
    /// <param name="format">The output format.</param>
    /// <remarks>
    /// FS-07 §8's double-run gate emits every <c>spec/fixtures/PDF/</c> display list twice, and no
    /// <c>IMG/</c> workbook is one of them. This fixture is the first whose <c>image</c> ops reach
    /// far past the clip they are drawn under — the PNG back-end resamples each cropped picture's
    /// whole raster and the PDF places it whole — so its two outputs are compared rather than assumed.
    /// </remarks>
    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.Png)]
    public void Two_conversions_write_the_same_bytes(OutputFormat format)
    {
        using var first = new Run(format);
        using var second = new Run(format);

        List<string> digests = [.. first.All().Select(Digest)];
        List<string> again = [.. second.All().Select(Digest)];

        digests.ShouldNotBeEmpty();
        again.ShouldBe(digests, format.ToString());
    }

    /// <summary>
    /// The colour the source pixel under a page point has, or <see langword="null"/> where the
    /// rasteriser's filter could blend two — within two source pixels of a quadrant or notch edge,
    /// or within a point and a half of the visible part's edge.
    /// </summary>
    private static string? Expected(IrRect image, double x, double y, IrRect visible)
    {
        if (x - visible.X < 1.5 || visible.X + visible.W - x < 1.5 || y - visible.Y < 1.5 || visible.Y + visible.H - y < 1.5)
        {
            return null;
        }

        double u = (x - image.X) / image.W * SourceWidth;
        double v = (y - image.Y) / image.H * SourceHeight;
        if (u < 0 || u >= SourceWidth || v < 0 || v >= SourceHeight)
        {
            return "paper";
        }

        const double margin = 2.0;
        if (Math.Abs(u - 32) < margin || Math.Abs(v - 16) < margin || Math.Abs(u - 8) < margin || Math.Abs(v - 4) < margin)
        {
            return null;
        }

        return (u < 8 && v < 4, u < 32, v < 16) switch
        {
            (true, _, _) => "black",
            (false, true, true) => "red",
            (false, false, true) => "green",
            (false, true, false) => "blue",
            _ => "yellow",
        };
    }

    /// <summary>The nearest of the source's five colours and paper, or <c>"other"</c> when none is near.</summary>
    private static string Classify(SKColor colour)
    {
        (string Name, int R, int G, int B)[] palette =
        [
            ("red", 0xDC, 0x1E, 0x1E),
            ("green", 0x1E, 0xA0, 0x1E),
            ("blue", 0x1E, 0x3C, 0xDC),
            ("yellow", 0xF0, 0xDC, 0x14),
            ("black", 0, 0, 0),
            ("paper", 255, 255, 255),
        ];

        (string name, int distance) = palette
            .Select(entry => (entry.Name, Distance: Math.Abs(entry.R - colour.Red) + Math.Abs(entry.G - colour.Green) + Math.Abs(entry.B - colour.Blue)))
            .MinBy(static candidate => candidate.Distance);

        return distance <= 60 ? name : $"other {colour}";
    }

    /// <summary>
    /// Every cropped picture on one IR page: the page clip, the picture's own window, and the
    /// rectangle the whole raster is drawn over — the <c>save</c>, two <c>clipRect</c>s, <c>image</c>
    /// shape FS-03 §14.1's crop takes inside §12's layer-7 wrapper.
    /// </summary>
    private static List<(IrRect Clip, IrRect Window, IrRect Image)> Windows(IrPage page)
    {
        IReadOnlyList<IrOp> ops = page.Ops;
        List<(IrRect Clip, IrRect Window, IrRect Image)> windows = [];
        for (int at = 2; at < ops.Count; at++)
        {
            if (ops[at] is IrImageOp image && ops[at - 1] is IrClipRectOp window && ops[at - 2] is IrClipRectOp clip)
            {
                ops[at - 3].ShouldBeOfType<IrSaveOp>();
                windows.Add((clip.Rect, window.Rect, image.Rect));
            }
        }

        return windows;
    }

    private static IrRect Intersect(IrRect first, IrRect second)
    {
        double x = Math.Max(first.X, second.X);
        double y = Math.Max(first.Y, second.Y);
        return new IrRect(
            x,
            y,
            Math.Min(first.X + first.W, second.X + second.W) - x,
            Math.Min(first.Y + first.H, second.Y + second.H) - y);
    }

    /// <summary>The picture rows at one status, as <c>sheet!ref!name</c>.</summary>
    private static List<string> Rows(CompatibilityReport report, FeatureStatus status) =>
    [
        .. report.Features
            .Where(entry => entry.Id == Features.F_IMG_Picture && entry.Status == status)
            .SelectMany(static entry => entry.Locations)
            .Select(static location => $"{location.Sheet}!{location.Ref}!{location.ObjectId}"),
    ];

    /// <summary>The <c>detail</c> of the one picture entry at a status.</summary>
    private static string Detail(CompatibilityReport report, FeatureStatus status) =>
        report.Features
            .Single(entry => entry.Id == Features.F_IMG_Picture && entry.Status == status)
            .Detail.ShouldNotBeNull();

    /// <summary>
    /// Every <c>image</c> op on one IR page with every clip between its layer-7 wrapper's
    /// <c>save</c> and itself: the page's, then — for a cropped picture — its own window.
    /// </summary>
    private static List<Placement> Pictures(IrPage page)
    {
        IReadOnlyList<IrOp> ops = page.Ops;
        List<Placement> pictures = [];
        for (int at = 0; at < ops.Count; at++)
        {
            if (ops[at] is not IrImageOp image)
            {
                continue;
            }

            List<IrRect> clips = [];
            int before = at - 1;
            while (ops[before] is IrClipRectOp clip)
            {
                clips.Insert(0, clip.Rect);
                before--;
            }

            ops[before].ShouldBeOfType<IrSaveOp>();
            pictures.Add(new Placement(clips, image.Rect));
        }

        return pictures;
    }

    /// <summary>
    /// Every <c>Do</c> in one page's operator text, read back into the IR's terms: the clips its scope
    /// stacks, outermost first, and the rectangle its <c>cm</c> places the XObject over.
    /// </summary>
    /// <remarks>
    /// FS-07 §4's spelling of the layer-7 wrapper around one picture: <c>q</c>, one <c>re W n</c> per
    /// clip, then the image row's own <c>q</c>, <c>w 0 0 -h x y+h cm</c>, <c>Do</c> and <c>Q</c>, and the
    /// wrapper's <c>Q</c>. An opaque <c>image</c> establishes no alpha, so no <c>gs</c> comes between.
    /// </remarks>
    private static List<Placement> Placements(string operatorText)
    {
        string[] lines = operatorText.Split('\n');
        List<Placement> placements = [];
        for (int at = 0; at < lines.Length; at++)
        {
            if (!lines[at].EndsWith(" Do", StringComparison.Ordinal))
            {
                continue;
            }

            double[] matrix = Operands(lines[at - 1], "cm", 6);
            lines[at - 2].ShouldBe("q", "the image row's own scope");
            lines[at + 1].ShouldBe("Q", "the image row's own scope");
            lines[at + 2].ShouldBe("Q", "the frame's wrapper closes after its one picture");

            List<IrRect> clips = [];
            int before = at - 3;
            while (lines[before].EndsWith(" re W n", StringComparison.Ordinal))
            {
                double[] rect = Operands(lines[before], "re W n", 4);
                clips.Insert(0, new IrRect(rect[0], rect[1], rect[2], rect[3]));
                before--;
            }

            lines[before].ShouldBe("q", "the frame's wrapper opens with the save that pops its clips");

            // w 0 0 -h x y+h, so the rectangle is (x, (y + h) - h, w, h).
            placements.Add(new Placement(clips, new IrRect(matrix[4], matrix[5] + matrix[3], matrix[0], -matrix[3])));
        }

        return placements;
    }

    /// <summary>The numeric operands of one operator line, which has to carry exactly <paramref name="count"/>.</summary>
    private static double[] Operands(string line, string op, int count)
    {
        line.EndsWith(" " + op, StringComparison.Ordinal).ShouldBeTrue($"'{line}' is not a '{op}' line");
        string[] operands = line[..^(op.Length + 1)].Split(' ');
        operands.Length.ShouldBe(count, line);
        return [.. operands.Select(static operand => double.Parse(operand, NumberStyles.Float, CultureInfo.InvariantCulture))];
    }

    /// <summary>
    /// Two rectangles equal to the golden's 1e-4 rounding, with room for the one step more a
    /// placement's <c>y + h</c> takes.
    /// </summary>
    private static void ShouldBeNear(IrRect actual, IrRect expected, string what)
    {
        actual.X.ShouldBe(expected.X, 2e-4, $"{what}: x");
        actual.Y.ShouldBe(expected.Y, 2e-4, $"{what}: y");
        actual.W.ShouldBe(expected.W, 2e-4, $"{what}: w");
        actual.H.ShouldBe(expected.H, 2e-4, $"{what}: h");
    }

    /// <summary>
    /// The fixture's package with the named pictures' <c>a:srcRect</c> replaced by the one given, every
    /// other part copied as it is, written into <paramref name="directory"/>.
    /// </summary>
    /// <param name="directory">A scratch directory to write into.</param>
    /// <param name="crops">Each picture's <c>cNvPr/@name</c> and the element its fill is to state.</param>
    /// <returns>The path of the rewritten workbook.</returns>
    private static string WithCrops(string directory, params (string Picture, string SourceRect)[] crops)
    {
        string path = Path.Combine(directory, "recropped.xlsx");

        using ZipArchive source = ZipFile.OpenRead(InputPath);
        using FileStream file = File.Create(path);
        using var target = new ZipArchive(file, ZipArchiveMode.Create);

        foreach (ZipArchiveEntry entry in source.Entries)
        {
            using Stream reading = entry.Open();
            using Stream writing = target.CreateEntry(entry.FullName, CompressionLevel.Optimal).Open();

            if (!string.Equals(entry.FullName, DrawingPart, StringComparison.Ordinal))
            {
                reading.CopyTo(writing);
                continue;
            }

            using var text = new StreamReader(reading, Encoding.UTF8);
            string drawing = text.ReadToEnd();
            foreach ((string picture, string sourceRect) in crops)
            {
                drawing = Recropped(drawing, picture, sourceRect);
            }

            using var rewritten = new StreamWriter(writing, new UTF8Encoding(false));
            rewritten.Write(drawing);
        }

        return path;
    }

    /// <summary>
    /// One picture's <c>xdr:blipFill</c> with its <c>a:srcRect</c> replaced — or, where it states
    /// none, given one where DrawingML puts it, before the <c>a:stretch</c>.
    /// </summary>
    private static string Recropped(string drawing, string picture, string sourceRect)
    {
        int name = drawing.IndexOf($"name=\"{picture}\"", StringComparison.Ordinal);
        name.ShouldBeGreaterThan(0, $"{DrawingPart} of {Fixture} no longer names a picture '{picture}'.");

        int open = drawing.IndexOf("<xdr:blipFill>", name, StringComparison.Ordinal);
        int close = drawing.IndexOf("</xdr:blipFill>", name, StringComparison.Ordinal);
        int next = drawing.IndexOf("<xdr:cNvPr ", name, StringComparison.Ordinal);
        open.ShouldBeGreaterThan(name, $"'{picture}' states no xdr:blipFill");
        close.ShouldBeGreaterThan(open, $"'{picture}' states no xdr:blipFill");
        (next < 0 || next > close).ShouldBeTrue($"the xdr:blipFill after '{picture}' is the next picture's");

        string fill = drawing[open..close];
        int stated = fill.IndexOf("<a:srcRect", StringComparison.Ordinal);
        if (stated >= 0)
        {
            fill = fill.Remove(stated, fill.IndexOf("/>", stated, StringComparison.Ordinal) + 2 - stated);
        }

        int stretch = fill.IndexOf("<a:stretch>", StringComparison.Ordinal);
        stretch.ShouldBeGreaterThan(0, $"'{picture}' states no a:stretch to put a crop before");

        return string.Concat(drawing.AsSpan(0, open), fill.Insert(stretch, sourceRect), drawing.AsSpan(close));
    }

    /// <summary>A diagnose of one workbook through the protocol a conversion takes (FS-09 §5).</summary>
    private static ConversionOutcome Inspect(string path) => ConversionEngine.Convert(
        new ConversionRequest
        {
            Input = new InputInfo(new string('0', 64), new FileInfo(path).Length, Path.GetFileName(path)),
            Mode = ReportMode.Diagnose,
            Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
        },
        WorkbookInspection.ForFile(path, RecalcEngineSources.None),
        static _ => { });

    /// <summary>One output file's SHA-256, for a comparison whose failure names files and not bytes.</summary>
    private static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>A page point as a device pixel at <see cref="Dpi"/>.</summary>
    private static int Px(double points) => (int)Math.Floor(points * Dpi / 72.0);

    private static SKBitmap Decode(byte[] png) =>
        SKBitmap.Decode(png) ?? throw new InvalidOperationException("a page did not decode.");

    /// <summary>One picture as the page draws it: every clip it is drawn under, and its raster's rectangle.</summary>
    /// <param name="Clips">The clips, outermost first.</param>
    /// <param name="Image">The rectangle the whole raster is drawn over.</param>
    private sealed record Placement(IReadOnlyList<IrRect> Clips, IrRect Image);

    /// <summary>One conversion of the fixture — or of a rewrite of it — to a PDF or to a PNG set, in a fresh directory.</summary>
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
