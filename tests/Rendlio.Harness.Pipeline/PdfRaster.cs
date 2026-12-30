using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using PDFtoImage;
using SkiaSharp;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// The numbers FS-13 §3 step 2 fixes. Every one of them is specification, not a tuning knob.
/// </summary>
/// <remarks>
/// <para><strong>The raster boundary is the only pixel domain in the harness.</strong> FS-00 §6 puts
/// the whole project in points with a top-left origin; this is the one place a point becomes a
/// pixel, and <see cref="PixelsPerPoint"/> is the whole of that conversion. Anything downstream that
/// converted again would be measuring a second, unstated resolution — which is why the drift rule
/// is fed a media-box delta in <em>points</em> (<see cref="RasterPairing"/>) and not a pixel count.
/// </para>
/// <para><strong>None of these is tunable.</strong> 150 dpi is FS-13 §3 step 2 and RUBRIC §2's
/// definition of SSIM ("150 dpi grayscale rasters"); the three luma coefficients are step 2's own
/// formula; white is step 2's padding colour. Moving any of them re-baselines every band in
/// <c>spec/corpus-baseline.json</c>, so a change here is an amendment to FS-13 and to the rubric —
/// which RUBRIC §12 can only take by version bump and re-signature.</para>
/// </remarks>
internal static class RasterConstants
{
    /// <summary>FS-13 §3 step 2 — the one rasterisation resolution.</summary>
    internal const int Dpi = 150;

    /// <summary>The PDF user-space unit: 1/72 inch (FS-00 §6, and the reason points are the unit).</summary>
    internal const double PointsPerInch = 72.0;

    /// <summary>
    /// FS-13 §3 step 2's <c>1 pt = 150/72 px ≈ 2.0833 px</c>, written as the quotient rather than as
    /// the decimal the FS rounds it to: 2.0833 is the FS telling a reader the magnitude, and a
    /// raster built on the truncation would be 0.0016 % short on every dimension.
    /// </summary>
    internal const double PixelsPerPoint = Dpi / PointsPerInch;

    /// <summary>FS-13 §3 step 2's red coefficient in <c>Y = round(0.299R + 0.587G + 0.114B)</c>.</summary>
    internal const double LumaRed = 0.299;

    /// <summary>FS-13 §3 step 2's green coefficient.</summary>
    internal const double LumaGreen = 0.587;

    /// <summary>FS-13 §3 step 2's blue coefficient.</summary>
    internal const double LumaBlue = 0.114;

    /// <summary>Bytes per pixel in the 24-bit sRGB plane FS-13 §3 step 2 names.</summary>
    internal const int RgbBytesPerPixel = 3;

    /// <summary>
    /// FS-13 §3 step 2's padding colour, as a grey level: a page pair of unequal pixel size has the
    /// smaller padded bottom/right with <em>white</em>.
    /// </summary>
    internal const byte PadLuma = 255;

    /// <summary>The same padding colour in the 24-bit plane.</summary>
    internal static SKColor PadColour => SKColors.White;

    /// <summary>
    /// A length in points, in pixels — FS-13 §3 step 2's conversion, and nothing else.
    /// </summary>
    /// <param name="points">The length.</param>
    /// <returns>The pixel count <see cref="PixelsPerPoint"/> gives it.</returns>
    /// <remarks>
    /// <para>Rounds rather than truncates, because a length that is not a whole number of pixels
    /// has to land on one of the two neighbours by a stated rule rather than by whichever cast was
    /// written first.</para>
    /// <para><strong>This is the conversion, NOT a prediction of the raster's extent — and the two
    /// differ by a pixel.</strong> Measured on pdfium 139.0.7215 through <c>PDFtoImage</c> 5.1.1: a
    /// 612 × 792 pt page rasterises to 1275 × <b>1649</b> px, where this conversion gives 1275 ×
    /// 1650. The width is exact and the height is one short, on both arms of the wrapper's
    /// aspect-ratio switch, so it is the wrapper's own point-to-pixel arithmetic truncating and not
    /// something a caller chose. <c>PdfRasterTests</c> pins both numbers, so a pdfium or wrapper
    /// bump that moves either is a red test rather than a silent re-baseline of the whole
    /// corpus.</para>
    /// <para>Nothing in steps 1–3 depends on the difference: a page pair is rasterised by one
    /// rasteriser, so both halves get the same extent, and FS-13 §3 step 2's padding rule covers the
    /// case where they do not. It matters to step 4, which maps probe regions from
    /// points into pixels — over 792 pt the shortfall accumulates to 0.48 pt, just inside RUBRIC
    /// §3.3 N2's 0.5 pt noise floor — so which of the two mappings a mask uses was a decision that
    /// front had to take deliberately: <see cref="RectPt.ToPixels"/> takes the FS's factor and
    /// records the clip where a rectangle then runs past the raster. FS-13 states the factor and
    /// not the extent, which is why
    /// this front asks the renderer for 150 dpi and records what it gives rather than forcing an
    /// extent: passing explicit pixel dimensions would be rasterising to a size, not at a
    /// resolution.</para>
    /// </remarks>
    internal static int ToPixels(double points) =>
        (int)Math.Round(points * PixelsPerPoint, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The largest page this front can pack into one raster, in pixels — FS-13 <c>OPEN-36</c>'s
    /// ceiling.
    /// </summary>
    /// <value>Four bytes per pixel into one <c>byte[]</c>: <see cref="Array.MaxLength"/> / 4.</value>
    /// <remarks>
    /// <para><strong>Arithmetic, and deliberately not a memory budget.</strong> <c>PdfRaster.Read</c>
    /// takes a page through a 32-bit-per-pixel buffer whose length is <c>SKImageInfo.BytesSize</c> —
    /// an <see langword="int"/> — held in a <c>byte[]</c>, which <see cref="Array.MaxLength"/> caps.
    /// Four bytes per pixel therefore fixes a ceiling no page can cross on any machine, and that is
    /// the point: it is the one bound on a page's size that is a property of this code rather than of
    /// the box it runs on, and FS-13's band for a corpus file has to be the same on both.</para>
    /// <para><strong>It is not a promise the machine can honour, and <c>OPEN-36</c> says so.</strong>
    /// One page at this ceiling is two gigabytes of read buffer beside pdfium's own two, so a page
    /// well under it can still be more memory than the box has. That case is not this rule's — it is
    /// the scoring loop's, which records the document and goes on to the next id rather than ending
    /// the run. Which of the two numbers the budget should be is what <c>OPEN-36</c> is open about.
    /// </para>
    /// </remarks>
    internal static readonly int MaxPagePixels = Array.MaxLength / 4;

    /// <summary>How many drawn pages of one document are kept in memory; a longer document is drawn page by page.</summary>
    internal const int MaxPagesHeld = 8;

    /// <summary>How many pages a document may have for all of them to be compared.</summary>
    /// <remarks>
    /// A file has a quarter of an hour, and 1,821 pages of Letter take six minutes of it by themselves (2026-12-29). A
    /// file that ends in time only on a quiet machine would be in one table and not in the next.
    /// </remarks>
    internal const int MaxDocumentPages = 2000;

    /// <summary>
    /// How many pixels a media box of the given size rasterises to at <see cref="Dpi"/>.
    /// </summary>
    /// <param name="widthPt">The media-box width in points, as pdfium reports it.</param>
    /// <param name="heightPt">The media-box height in points.</param>
    /// <returns>The pixel count.</returns>
    /// <remarks>
    /// <para>In <see langword="double"/> throughout rather than as a product of two
    /// <see cref="ToPixels"/> calls, because the product is the thing being range-checked and it is
    /// the half that overflows: the largest page ISO 32000-1 Annex C.2 admits is 14400 pt square,
    /// whose two factors are 30000 px each — well inside <see langword="int"/> — over a product of
    /// 900 million that is not inside this ceiling.</para>
    /// <para>Conservative by up to one row and one column, for the reason <see cref="ToPixels"/>
    /// gives: the wrapper's own point-to-pixel arithmetic truncates where this rounds. A guard that
    /// erred the other way would admit the page it exists to refuse.</para>
    /// </remarks>
    internal static double PagePixels(double widthPt, double heightPt) =>
        Math.Round(widthPt * PixelsPerPoint, MidpointRounding.AwayFromZero)
        * Math.Round(heightPt * PixelsPerPoint, MidpointRounding.AwayFromZero);
}

/// <summary>One rasterised page: FS-13 §3 step 2's two planes, plus the media box they came from.</summary>
/// <param name="WidthPx">Pixel width.</param>
/// <param name="HeightPx">Pixel height.</param>
/// <param name="WidthPt">Media-box width in points, as pdfium reports it.</param>
/// <param name="HeightPt">Media-box height in points.</param>
/// <param name="Rgb">
/// The 24-bit sRGB plane, three bytes per pixel in R, G, B order, row-major from the top-left
/// (FS-00 §6's origin, which is <em>not</em> a PDF's own bottom-left one — pdfium hands back
/// top-down rasters, so no flip happens here or anywhere else).
/// </param>
/// <param name="Gray">
/// The 8-bit grayscale derivation, one byte per pixel, same order. Derived from
/// <paramref name="Rgb"/> by FS-13 §3 step 2's formula and stored rather than recomputed, because
/// it is what the cache holds and what RUBRIC §2's SSIM is defined over.
/// </param>
internal sealed record RasterPage(
    int WidthPx,
    int HeightPx,
    double WidthPt,
    double HeightPt,
    ReadOnlyMemory<byte> Rgb,
    ReadOnlyMemory<byte> Gray);

/// <summary>Every page of one document, rasterised.</summary>
/// <param name="Pages">The pages, in document order.</param>
internal sealed record RasterDocument(IReadOnlyList<RasterPage> Pages)
{
    /// <summary>How many pages the document has — FS-13 §3 step 3's input.</summary>
    internal int PageCount => Pages.Count;

    /// <summary>The media boxes in points, where they are known without drawing the pages.</summary>
    internal IReadOnlyList<(double WidthPt, double HeightPt)>? Sizes { get; init; }

    /// <summary>One page's media box in points.</summary>
    /// <param name="index">The page, from 0.</param>
    /// <returns>Its width and height.</returns>
    internal (double WidthPt, double HeightPt) Size(int index) =>
        Sizes is null ? (Pages[index].WidthPt, Pages[index].HeightPt) : Sizes[index];
}

/// <summary>What one rasterisation produced: a document, or the HRN that says why not.</summary>
/// <param name="Document">The rasterised document, or null when it did not come out.</param>
/// <param name="Diagnostic">
/// The HRN004 or HRN023 occurrence, or null on success. Which of the two it is, a caller reads off
/// <see cref="NotMeasured"/> rather than off the code — the two outcomes differ in what the run then
/// does, not only in what it prints.
/// </param>
internal sealed record RasterResult(RasterDocument? Document, HarnessDiagnostic? Diagnostic)
{
    /// <summary>Whether the document came out.</summary>
    internal bool Ok => Document is not null;

    /// <summary>
    /// Why this document is not measured at all, or null — which covers both a success and a
    /// rasterisation FS-13 §3 step 2 <em>failed</em>.
    /// </summary>
    /// <remarks>
    /// <para><strong>The two non-success outcomes are not the same outcome.</strong> A rasterisation
    /// failure is step 2's own sentence — HRN004, band D, stop — and band D is a verdict about the
    /// document, carried by a <c>C-RENDER-FAIL</c>. A refusal is FS-13 <c>OPEN-36</c>'s: the harness
    /// declined to rasterise a page it cannot hold, which is a statement about the apparatus and
    /// about nothing either document did, so it takes no finding, no band and no <c>score.json</c>.
    /// Scoring one as the other would publish the harness's own ceiling as a fidelity result — on the
    /// oracle side, as a fidelity result against Excel.</para>
    /// <para>A string rather than a flag because the run owes the reader the "why" beside the
    /// refusal, and the HRN023 line above it names the page and the extent but not the ceiling it is
    /// measured against.</para>
    /// </remarks>
    internal string? NotMeasured { get; init; }
}

/// <summary>
/// FS-13 §3 step 2 — rasterise a PDF at 150 dpi into a 24-bit sRGB plane and its 8-bit grayscale
/// derivation, one pair per page.
/// </summary>
/// <remarks>
/// <para><strong>The renderer is pdfium, through the MIT <c>PDFtoImage</c> wrapper</strong>, which
/// FS-13 §3 step 2 names and <c>docs/adr/012-pdfium-rasteriser-licence-chain.md</c> attested
/// component by component when it closed FS-13 OPEN-1. Not SkiaSharp: Skia draws, it does not parse
/// PDF, so it could not rasterise a document in the first place. Skia appears below only as the
/// pixel container and the PNG encoder the wrapper and this repo already share.</para>
/// <para><strong>Page by page, deliberately.</strong> The wrapper offers a whole-document overload
/// and this asks for one page at a time, because FS-13's HRN004 template is page-scoped
/// ("Rasterisation failed for {pdf} page {n}") and a document-wide call can only report that
/// something, somewhere, failed. The one case with no page of its own is a document pdfium declines
/// to open; <see cref="Hrn.Rasterisation"/> records why that is page 1.</para>
/// <para><strong>What is not configured, and why that is not an omission.</strong> FS-13 fixes the
/// resolution and nothing else about the render. Anti-aliasing in particular is left at the
/// wrapper's default (all of it, which is pdfium's own default) because RUBRIC §3.3 N1 exists to
/// classify anti-aliasing differences — a rubric with a rule for them is a rubric that expects them
/// to be there, and turning them off would silence one of its own rows. Annotations and form
/// filling are likewise the wrapper's defaults: FS-13 §2.2's oracle export is a print, and neither
/// document in a pair carries an annotation.</para>
/// </remarks>
internal static class PdfRaster
{
    /// <summary>The render options every rasterisation in this harness uses.</summary>
    /// <value>A fresh value on every read, so no caller can mutate a shared one.</value>
    /// <remarks>
    /// Only <see cref="RasterConstants.Dpi"/> is set. See the type's remarks for why the rest are
    /// the wrapper's defaults rather than choices this front had no basis to make.
    /// </remarks>
    internal static RenderOptions Options => new(Dpi: RasterConstants.Dpi);

    /// <summary>
    /// Rasterises every page of one document.
    /// </summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <param name="name">
    /// What to call the document in an HRN004 — the way the run names it, not a bare file name.
    /// </param>
    /// <param name="ct">
    /// Cancellation, observed once per page. A hundred-page document at 150 dpi is tens of seconds
    /// of work and this is where nearly all of it is, so a token the caller can set and this loop
    /// does not read is a pipeline that cannot be stopped mid-file.
    /// </param>
    /// <returns>
    /// The rasterised document; the HRN004 that says which page did not come out; or the HRN023
    /// refusal of a page past <see cref="RasterConstants.MaxPagePixels"/>, which
    /// <see cref="RasterResult.NotMeasured"/> tells apart from the other two.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    /// <exception cref="PlatformNotSupportedException">
    /// No pdfium native is published for the platform this is running on.
    /// </exception>
    internal static RasterResult Rasterise(byte[] pdf, string name, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(name);

        // The three platforms `bblanchon.PDFium.*` publishes a native for, which is also the whole
        // of what ADR-012 attested. A platform with no native is the apparatus missing rather than a
        // document failing, so it throws instead of producing an HRN004 — FS-13 §4.2 calls that an
        // infrastructure error, and a harness that scored it as band D would publish it.
        //
        // Written as a guard rather than as [SupportedOSPlatform] on this method, so the whole of
        // the pipeline above it stays platform-neutral: the annotation would propagate to every
        // caller including the fixture tests, which is the shape
        // `tests/Rendlio.Harness.OracleRunner/Program.cs` avoids the same way.
        ct.ThrowIfCancellationRequested();

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            return RasteriseSupported(pdf, name, ct);
        }

        throw new PlatformNotSupportedException(
            "FS-13 §3 step 2's rasteriser is pdfium, and no native is published for this platform "
                + "(ADR-012 pins linux, win32 and macOS).");
    }

    /// <summary>The whole of the pdfium reach, on a platform that has one.</summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <param name="name">What to call the document in an HRN004.</param>
    /// <param name="ct">Cancellation, observed once per page.</param>
    /// <returns>The rasterised document, or the HRN004.</returns>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    private static RasterResult RasteriseSupported(byte[] pdf, string name, CancellationToken ct)
    {
        int pageCount;
        double[] widthsPt;
        double[] heightsPt;
        try
        {
            pageCount = Conversion.GetPageCount(pdf);

            // The media boxes, in points — pdfium reports page sizes at 72 dpi, which FS-00 §6's
            // unit already is. Read here rather than inferred from the raster extents: a page whose
            // width is not a whole number of pixels would come back up to 0.24 pt out, and the
            // media-box delta this feeds to the drift rule is compared against a 0.5 pt noise floor
            // (RUBRIC §3.3 N2). Half the floor is not a rounding error worth carrying.
            IList<SizeF> sizes = Conversion.GetPageSizes(pdf);
            widthsPt = [.. sizes.Select(static size => (double)size.Width)];
            heightsPt = [.. sizes.Select(static size => (double)size.Height)];
        }
        catch (Exception exception) when (IsRasterFailure(exception))
        {
            // The document did not open, so no page of it exists to be named. Page 1 is the first
            // unit of work asked for and not delivered; Hrn.Rasterisation records the
            // reading.
            return Failed(name, 1);
        }

        if (pageCount <= 0 || widthsPt.Length != pageCount)
        {
            // pdfium opened it and either reports no page or disagrees with itself about how many.
            // Nothing downstream can pair pages with a page that is not there, and neither case is
            // a page-count *difference* to be scored — it is a document that produced no raster,
            // which is what HRN004 is for.
            return Failed(name, 1);
        }

        // FS-13 `OPEN-36`'s budget, over every page and before any of them is rasterised. Off the
        // media boxes, which pdfium has already reported, so nothing is allocated to find out —
        // which is the whole of the guard's value: `PDFtoImage` 5.1.1 answers a page it cannot
        // allocate with a bare `System.Exception("Unable to allocate pixels for the bitmap.")` out
        // of `PdfDocument.RenderSubset`, and a bare Exception is not a type `IsRasterFailure` can
        // admit without admitting the apparatus failing beside it.
        //
        // Ahead of the loop rather than inside it, because a refusal is the same refusal whichever
        // page earns it and a document is not measured page by page: forty pages of raster before
        // page forty-one refuses is forty pages of work thrown away, and the run would still emit
        // nothing for the file.
        for (int index = 0; index < pageCount; index++)
        {
            double pixels = RasterConstants.PagePixels(widthsPt[index], heightsPt[index]);
            if (pixels > RasterConstants.MaxPagePixels)
            {
                return Refused(name, index + 1, widthsPt[index], heightsPt[index]);
            }
        }

        // A long document is drawn page by page as step 4 takes its pages, and none is kept.
        if (pageCount > RasterConstants.MaxPagesHeld)
        {
            var drawn = new OnDemandList<RasterPage>(pageCount, index =>
            {
                ct.ThrowIfCancellationRequested();
                return Drawn(pdf, name, index, widthsPt[index], heightsPt[index]);
            });
            return new RasterResult(new RasterDocument(drawn) { Sizes = [.. widthsPt.Zip(heightsPt)] }, null);
        }

        var pages = new List<RasterPage>(pageCount);
        for (int index = 0; index < pageCount; index++)
        {
            // Per page, before the work rather than after it: one page of a 150 dpi raster plus its
            // luma derivation is the unit of time in this whole front.
            ct.ThrowIfCancellationRequested();

            RasterPage? page = RasterisePage(pdf, index, widthsPt[index], heightsPt[index]);
            if (page is null)
            {
                return Failed(name, index + 1);
            }

            pages.Add(page);
        }

        return new RasterResult(new RasterDocument(pages), null);
    }

    /// <summary>How many pages a document has.</summary>
    /// <param name="pdf">The document.</param>
    /// <returns>The count, 0 for a document without a page, or null when pdfium does not open it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is null.</exception>
    internal static int? PageCount(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (!(OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()))
        {
            return null;
        }

        try
        {
            return Conversion.GetPageCount(pdf);
        }
        catch (Exception exception) when (IsRasterFailure(exception))
        {
            return null;
        }
    }

    /// <summary>Rasterises a document's first page and no other.</summary>
    /// <param name="pdf">The document.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>
    /// The page, or null when there is none, it does not rasterise, or it is past
    /// <see cref="RasterConstants.MaxPagePixels"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is null.</exception>
    internal static RasterPage? First(byte[] pdf, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ct.ThrowIfCancellationRequested();
        if (!(OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            || PageCount(pdf) is not > 0)
        {
            return null;
        }

        try
        {
            SizeF size = Conversion.GetPageSizes(pdf)[0];
            return RasterConstants.PagePixels(size.Width, size.Height) > RasterConstants.MaxPagePixels
                ? null
                : RasterisePage(pdf, 0, size.Width, size.Height);
        }
        catch (Exception exception) when (IsRasterFailure(exception))
        {
            return null;
        }
    }

    /// <summary>
    /// Encodes one plane as a PNG with this repo's pinned encoder settings.
    /// </summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="pixels">The plane's bytes.</param>
    /// <param name="colourType">
    /// <see cref="SKColorType.Rgb888x"/> for the 24-bit sRGB plane, <see cref="SKColorType.Gray8"/>
    /// for the grayscale one.
    /// </param>
    /// <returns>The PNG bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pixels"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Skia refused the encode.</exception>
    /// <remarks>
    /// The two planes FS-13 §3 step 2 names are 24-bit and 8-bit, and a PNG states its own bit depth
    /// and colour type in its IHDR — so what this writes is checkable rather than asserted, and
    /// <c>PdfRasterTests</c> reads those two header bytes back for both planes. The encoder settings
    /// are <c>src/Rendlio.Render.Png/PngEncoding.cs</c>'s, for the reason that file gives: a default
    /// that happens to match is not a setting, and a SkiaSharp bump that moved one would otherwise
    /// change every cached raster in silence.
    /// </remarks>
    internal static byte[] EncodePng(int width, int height, ReadOnlyMemory<byte> pixels, SKColorType colourType)
    {
        var info = new SKImageInfo(width, height, colourType, SKAlphaType.Opaque);

        byte[] source = Widen(width, height, pixels, colourType);
        var handle = GCHandle.Alloc(source, GCHandleType.Pinned);
        try
        {
            using var map = new SKPixmap(info, handle.AddrOfPinnedObject(), info.RowBytes);
            using SKData? encoded = map.Encode(new SKPngEncoderOptions(PngFilters, PngZlibLevel));

            return encoded?.ToArray() ?? throw new InvalidOperationException(
                "Skia refused to encode a "
                    + width.ToString(CultureInfo.InvariantCulture) + "x"
                    + height.ToString(CultureInfo.InvariantCulture) + " px " + colourType
                    + " plane as PNG.");
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>
    /// Reads a plane back out of a PNG this harness wrote.
    /// </summary>
    /// <param name="png">The PNG bytes.</param>
    /// <param name="colourType">The plane's colour type, as handed to <see cref="EncodePng"/>.</param>
    /// <returns>The pixel plane, packed as <see cref="RasterPage.Rgb"/> or <see cref="RasterPage.Gray"/> is.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="png"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The PNG would not decode.</exception>
    /// <remarks>
    /// The cache's read path. PNG is lossless, so a plane written and read back is the same plane —
    /// which <c>RasterCacheTests</c> asserts on real pdfium output rather than taking on trust,
    /// because a cache that returned nearly the right pixels would move an SSIM in the fourth
    /// decimal and there is a signed floor at the fourth decimal.
    /// </remarks>
    internal static ReadOnlyMemory<byte> DecodePng(byte[] png, SKColorType colourType)
    {
        ArgumentNullException.ThrowIfNull(png);

        using SKBitmap? decoded = SKBitmap.Decode(png)
            ?? throw new InvalidOperationException("Skia could not decode a PNG this harness wrote.");

        return Read(decoded, colourType);
    }

    /// <summary>FS-07 §10.3's filter set, reused: all five PNG filters, chosen per scanline.</summary>
    private const SKPngEncoderFilterFlags PngFilters = SKPngEncoderFilterFlags.AllFilters;

    /// <summary>FS-07 §10.3's zlib level, reused.</summary>
    private const int PngZlibLevel = 6;

    /// <summary>
    /// Rasterises one page, or reports that pdfium would not.
    /// </summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <param name="index">The 0-based page index.</param>
    /// <param name="widthPt">The page's media-box width in points, as pdfium reports it.</param>
    /// <param name="heightPt">The page's media-box height in points.</param>
    /// <returns>The page, or null when pdfium returned an error for it.</returns>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    private static RasterPage? RasterisePage(byte[] pdf, int index, double widthPt, double heightPt)
    {
        SKBitmap? bitmap = null;
        try
        {
            bitmap = Conversion.ToImage(pdf, index, password: null, Options);
        }
        catch (Exception exception) when (IsRasterFailure(exception))
        {
            return null;
        }

        if (bitmap is null)
        {
            return null;
        }

        using (bitmap)
        {
            ReadOnlyMemory<byte> rgb = Read(bitmap, SKColorType.Rgb888x);

            return new RasterPage(bitmap.Width, bitmap.Height, widthPt, heightPt, rgb, Luma(rgb));
        }
    }

    /// <summary>One page of a long document, or the exception that ends the file: its pages are drawn while they are compared.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    private static RasterPage Drawn(byte[] pdf, string name, int index, double widthPt, double heightPt) =>
        RasterisePage(pdf, index, widthPt, heightPt)
        ?? throw new InvalidOperationException(FormattableString.Invariant($"pdfium does not draw page {index + 1} of {name}."));

    /// <summary>The sizes of a document's pages, without rasterising any of them.</summary>
    /// <param name="pdf">The document.</param>
    /// <returns>Width and height in points, per page; empty when pdfium does not open it.</returns>
    internal static IReadOnlyList<(double WidthPt, double HeightPt)> PageSizes(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (!(OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()))
        {
            return [];
        }

        try
        {
            return [.. Conversion.GetPageSizes(pdf).Select(static size => ((double)size.Width, (double)size.Height))];
        }
        catch (Exception exception) when (IsRasterFailure(exception))
        {
            return [];
        }
    }

    /// <summary>
    /// Rasterises some pages, one after the other as the caller takes them: a document of four thousand
    /// pages does not fit in memory, and opening it anew for each of them takes longer than drawing them.
    /// </summary>
    /// <param name="pdf">The document.</param>
    /// <param name="indexes">The pages, from 0, in the order of the document: pdfium draws them in no other, and each once.</param>
    /// <param name="dpi">The resolution; lower than <see cref="RasterConstants.Dpi"/> for a very large page.</param>
    /// <returns>The pictures, which the caller disposes of: <see cref="Page"/> does.</returns>
    /// <exception cref="ArgumentException">The pages are asked for in another order, or one of them twice.</exception>
    /// <exception cref="PlatformNotSupportedException">No pdfium is published for this platform.</exception>
    internal static IEnumerable<SKBitmap> Bitmaps(byte[] pdf, IEnumerable<int> indexes, int dpi = RasterConstants.Dpi)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(indexes);

        // Whoever puts the pictures beside the pages asked for would get those of other pages, and not know it.
        int[] pages = [.. indexes];
        if (pages.Zip(pages.Skip(1)).Any(static two => two.Second <= two.First))
        {
            throw new ArgumentException("The pages have to be asked for in the order of the document, each once.", nameof(indexes));
        }

        return OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()
            ? Conversion.ToImages(pdf, pages, password: null, Options with { Dpi = dpi })
            : throw new PlatformNotSupportedException("No pdfium is published for this platform (ADR-012).");
    }

    /// <summary>Takes one of <see cref="Bitmaps"/> over as a page.</summary>
    /// <param name="bitmap">The picture; it is disposed of.</param>
    /// <param name="size">The page's size, from <see cref="PageSizes"/>.</param>
    /// <returns>The page.</returns>
    internal static RasterPage Page(SKBitmap bitmap, (double WidthPt, double HeightPt) size)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        using (bitmap)
        {
            ReadOnlyMemory<byte> rgb = Read(bitmap, SKColorType.Rgb888x);

            return new RasterPage(bitmap.Width, bitmap.Height, size.WidthPt, size.HeightPt, rgb, Luma(rgb));
        }
    }

    /// <summary>
    /// FS-13 §3 step 2's grayscale derivation: <c>Y = round(0.299R + 0.587G + 0.114B)</c>.
    /// </summary>
    /// <param name="rgb">The 24-bit plane.</param>
    /// <returns>The 8-bit plane, one byte per pixel.</returns>
    /// <remarks>
    /// <c>round</c> is taken as round-half-away-from-zero, the arithmetic reading of the word, and
    /// not .NET's <see cref="Math.Round(double)"/> default of round-half-to-even. The two differ
    /// only on an exact <c>.5</c> and only by one grey level, but "only by one" is not a reason to
    /// leave it to a framework default: the derivation is the input to a signed SSIM floor, and a
    /// harness whose grey levels depend on which overload someone reached for is a harness whose
    /// numbers cannot be reproduced from the specification. Written out so a reader can check it
    /// against step 2's own sentence.
    /// </remarks>
    internal static ReadOnlyMemory<byte> Luma(ReadOnlyMemory<byte> rgb)
    {
        ReadOnlySpan<byte> source = rgb.Span;
        int pixels = source.Length / RasterConstants.RgbBytesPerPixel;
        byte[] gray = new byte[pixels];

        for (int pixel = 0; pixel < pixels; pixel++)
        {
            int at = pixel * RasterConstants.RgbBytesPerPixel;
            double luma = (RasterConstants.LumaRed * source[at])
                + (RasterConstants.LumaGreen * source[at + 1])
                + (RasterConstants.LumaBlue * source[at + 2]);

            gray[pixel] = (byte)Math.Round(luma, MidpointRounding.AwayFromZero);
        }

        return gray;
    }

    /// <summary>
    /// Copies a Skia bitmap's pixels into one of FS-13 §3 step 2's two packed planes.
    /// </summary>
    /// <param name="bitmap">The source.</param>
    /// <param name="colourType">
    /// <see cref="SKColorType.Rgb888x"/> to pack three bytes per pixel, <see cref="SKColorType.Gray8"/>
    /// to pack one.
    /// </param>
    /// <returns>The packed plane.</returns>
    /// <remarks>
    /// Read through <c>Rgba8888</c> rather than off the bitmap's own memory. What pdfium hands back
    /// is whichever 32-bit order Skia is built for — BGRA on every platform this repo gates on —
    /// so a plane packed straight from <c>GetPixelSpan</c> would have red and blue swapped, and the
    /// swap is invisible in a grayscale derivation whose coefficients are then simply wrong by
    /// 0.185 per channel. <c>Rgba8888</c> is the one colour type Skia's converting read is
    /// guaranteed to honour, so the byte order is stated by the request rather than inherited from
    /// the build.
    /// </remarks>
    private static ReadOnlyMemory<byte> Read(SKBitmap bitmap, SKColorType colourType)
    {
        var request = new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        byte[] rgba = new byte[request.BytesSize];

        using SKPixmap source = bitmap.PeekPixels()
            ?? throw new InvalidOperationException(
                "A pdfium raster's pixels cannot be read directly, so there is nothing here to "
                    + "pack into FS-13 §3 step 2's two planes.");

        var handle = GCHandle.Alloc(rgba, GCHandleType.Pinned);
        try
        {
            if (!source.ReadPixels(request, handle.AddrOfPinnedObject(), request.RowBytes))
            {
                throw new InvalidOperationException(
                    "Skia would not convert a " + bitmap.ColorType + " raster to Rgba8888, so the "
                        + "byte order of the 24-bit plane FS-13 §3 step 2 asks for is unknown.");
            }
        }
        finally
        {
            handle.Free();
        }

        int pixels = bitmap.Width * bitmap.Height;
        if (colourType == SKColorType.Gray8)
        {
            byte[] gray = new byte[pixels];
            for (int pixel = 0; pixel < pixels; pixel++)
            {
                gray[pixel] = rgba[pixel * 4];
            }

            return gray;
        }

        byte[] rgb = new byte[pixels * RasterConstants.RgbBytesPerPixel];
        for (int pixel = 0; pixel < pixels; pixel++)
        {
            rgb[(pixel * RasterConstants.RgbBytesPerPixel) + 0] = rgba[(pixel * 4) + 0];
            rgb[(pixel * RasterConstants.RgbBytesPerPixel) + 1] = rgba[(pixel * 4) + 1];
            rgb[(pixel * RasterConstants.RgbBytesPerPixel) + 2] = rgba[(pixel * 4) + 2];
        }

        return rgb;
    }

    /// <summary>
    /// Widens a packed plane into the 32-bit-per-pixel buffer Skia's encoder reads.
    /// </summary>
    /// <param name="width">Pixel width.</param>
    /// <param name="height">Pixel height.</param>
    /// <param name="pixels">The packed plane.</param>
    /// <param name="colourType">The plane's colour type.</param>
    /// <returns>A buffer laid out as <paramref name="colourType"/> requires.</returns>
    private static byte[] Widen(int width, int height, ReadOnlyMemory<byte> pixels, SKColorType colourType)
    {
        ReadOnlySpan<byte> source = pixels.Span;
        int count = width * height;

        if (colourType == SKColorType.Gray8)
        {
            // One byte per pixel either way; the plane is already the buffer.
            return source[..count].ToArray();
        }

        // Rgb888x is four bytes per pixel with the fourth ignored. Packing the plane's three bytes
        // into it — rather than declaring a three-byte colour type Skia does not have — is what
        // makes the encoded PNG 8-bit truecolour with no alpha channel.
        byte[] widened = new byte[count * 4];
        for (int pixel = 0; pixel < count; pixel++)
        {
            int from = pixel * RasterConstants.RgbBytesPerPixel;
            int to = pixel * 4;
            widened[to + 0] = source[from + 0];
            widened[to + 1] = source[from + 1];
            widened[to + 2] = source[from + 2];
            widened[to + 3] = byte.MaxValue;
        }

        return widened;
    }

    /// <summary>An HRN004 result for one page of one document.</summary>
    /// <param name="name">The document, as the run names it.</param>
    /// <param name="page">The 1-based page.</param>
    /// <returns>The failed result.</returns>
    private static RasterResult Failed(string name, int page) =>
        new(null, Hrn.Rasterisation(name, page));

    /// <summary>
    /// An HRN023 result: the page is past <see cref="RasterConstants.MaxPagePixels"/>, so the
    /// document is not measured (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <param name="name">The document, as the run names it.</param>
    /// <param name="page">The 1-based page that is over the budget — the first one, in page order.</param>
    /// <param name="widthPt">Its media-box width in points.</param>
    /// <param name="heightPt">Its media-box height in points.</param>
    /// <returns>The refusal, with the reason a run prints beneath the HRN line.</returns>
    private static RasterResult Refused(string name, int page, double widthPt, double heightPt) =>
        new(null, Hrn.RasterBudget(name, page, widthPt, heightPt))
        {
            NotMeasured =
                "FS-13 OPEN-36: page " + page.ToString(CultureInfo.InvariantCulture) + " of " + name
                    + " is "
                    + Math.Round(widthPt, 1).ToString(CultureInfo.InvariantCulture) + " x "
                    + Math.Round(heightPt, 1).ToString(CultureInfo.InvariantCulture)
                    + " pt, which at " + RasterConstants.Dpi.ToString(CultureInfo.InvariantCulture)
                    + " dpi is past the "
                    + RasterConstants.MaxPagePixels.ToString(CultureInfo.InvariantCulture)
                    + "-pixel page budget. Neither side of this document is measured and no"
                    + " score.json is emitted for it: the ceiling is the harness's and scoring it as"
                    + " a band would publish an apparatus limit as a fidelity result.",
        };

    /// <summary>
    /// Whether an exception out of the wrapper is "pdfium returned an error" — FS-13's HRN004 "When".
    /// </summary>
    /// <param name="exception">What the wrapper threw.</param>
    /// <returns><see langword="true"/> when the failure belongs to the document rather than to this code.</returns>
    /// <remarks>
    /// <para>The wrapper's own <c>PdfException</c> hierarchy covers the cases it can name — cannot
    /// open, invalid format, password, unsupported security scheme, page not found, unknown. Two
    /// framework exceptions are added because a byte array that is not a PDF reaches pdfium's own
    /// argument validation rather than its parser, and an <c>ArgumentException</c> or
    /// <c>InvalidOperationException</c> there is still a statement about the document.</para>
    /// <para>Deliberately <em>not</em> a bare <c>catch (Exception)</c>: an
    /// <c>OutOfMemoryException</c> or a <c>DllNotFoundException</c> is the apparatus failing, and
    /// FS-13 §4.2 calls that an infrastructure error (exit 2) rather than a band D — a harness that
    /// scored a missing native library as a fidelity result would publish it.</para>
    /// </remarks>
    private static bool IsRasterFailure(Exception exception) => exception
        is PDFtoImage.Exceptions.PdfException
        or ArgumentException
        or InvalidOperationException;
}
