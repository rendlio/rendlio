using System.Buffers;
using System.Globalization;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §10.2 and §11: one <see cref="IrPage"/> onto one Skia surface, at a given resolution.
/// </summary>
/// <remarks>
/// <para>
/// <b>The IR is the input, and the PDF never is.</b> FS-07 §10 rasterises "from the <em>same</em>
/// <c>DocumentIr</c> via SkiaSharp — never from the PDF", so this back-end and the §1 emitter are
/// two readings of one display list rather than a pipeline. That is what makes
/// <c>PNG/pdf-raster-agreement</c> a meaningful fixture and what puts the shared stroke state
/// (<see cref="EmitterStrokeState"/>) and the shared glyph placement below both.
/// </para>
/// <para>
/// <b>No flip. This is the line to read before "fixing" it.</b> FS-07 §3 begins every PDF page's
/// content stream with <c>1 0 0 -1 0 H cm</c> because PDF's origin is bottom-left and +y is up. The
/// IR's is top-left with +y down (FS-00 §6) and so is Skia's, so the raster path applies
/// <see cref="PngGeometry.ScaleFor"/> and nothing else: FS-07 §10.2, "IR coordinates then play back
/// verbatim (IR is y-down like Skia — no flip needed)". A flip copied over from §3 would render
/// every page upside down while every geometric assertion about a single centred rectangle still
/// passed.
/// </para>
/// <para>
/// <b>Playback is one call per op, in <see cref="IrPage.Ops"/> order.</b> No reordering, no culling,
/// no coalescing, no state tracking — FS-08 §5's z-order contract is a statement about array order,
/// and FS-07 §1 states the rule for the emitter seam in terms this back-end owes identically. An op
/// whose geometry lies entirely outside the page box is still played. Same rule, same reasoning and
/// same deliberate omissions as <c>Rendlio.Render.Pdf</c>'s <c>IrPlayback</c>.
/// </para>
/// <para>
/// <b>Two rows need a seam the page does not carry, and each one has its own.</b> A <c>text</c> op
/// is drawn only by an overload given an <see cref="IFontFaceSource"/>: FS-07 §11's <c>fontId</c> →
/// face lookup is a seam this front declares, because a project reference to <c>Rendlio.Text</c>
/// would break FS-00 §3 R1, and the overloads without one refuse a <c>text</c> op rather than
/// drawing it in some other face. An <c>image</c> op likewise resolves its <c>imageId</c> against
/// the document's <c>images[]</c> table, which FS-08 §3 puts on <c>DocumentIr</c> and not on a
/// page, so <see cref="RasterisePage(IrPage, int, IFontFaceSource, PngImageTable)"/> takes a
/// <see cref="PngImageTable"/>. The difference between the two is what the overload without one
/// does: <c>text</c> is refused, and <c>image</c> takes FS-07 §6's documented fallback — not
/// drawn, and recorded as <c>unsupported</c> for <c>F-PDF-images</c> with W7005 naming the reason,
/// through <see cref="PngImageReport.Record"/>. Neither is invented, which is FS-00 §10's rule;
/// which of the two answers it gets is §6's, and §6 states a fallback for an image and none for a
/// face.
/// </para>
/// </remarks>
public static class PngRasteriser
{
    /// <summary>
    /// FS-07 §10.2's page background: opaque white, <c>#FFFFFFFF</c>.
    /// </summary>
    /// <remarks>
    /// Written rather than inherited, because there is nothing to inherit it from: "PDF pages have
    /// no intrinsic background, PNG must". FS-08 §5's z-order has the producer emit an explicit
    /// page-background <c>fillRect</c> as its first op, so on a well-formed page this prefill is
    /// painted over immediately — it is the guarantee for the region no op covers, not the page
    /// colour. There is no transparency option at M1.
    /// </remarks>
    public static readonly SKColor PageBackground = new(0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>
    /// FS-07 §10.2's <c>sRGB SKColorSpace</c>, held once and never disposed.
    /// </summary>
    /// <remarks>
    /// <c>SKColorSpace.CreateSrgb()</c> hands back a cached instance rather than a fresh handle —
    /// it is the same reference on every call — so disposing it would tear down a colour space every
    /// other surface in the process is still using, and holding it here leaks nothing that a local
    /// would not have leaked. A field rather than a local also settles CA2000, which cannot see that
    /// the object is not owned. Pinned by <c>Fs07RasteriserSurfaceTests</c>.
    /// </remarks>
    private static readonly SKColorSpace SrgbColorSpace = SKColorSpace.CreateSrgb();

    /// <summary>
    /// How many glyph positions a run resolves on the stack before renting a buffer instead.
    /// </summary>
    /// <remarks>
    /// 2 KB of stack — a cell's worth of text several times over, so the pool is reached by a run
    /// long enough that renting is the cheaper of the two anyway. Not a rule of FS-07; the number
    /// changes nothing a caller can observe, because
    /// <see cref="GlyphPlacement.Resolve(IrTextOp, Span{GlyphOrigin})"/> writes the same
    /// positions into whichever buffer it is handed.
    /// </remarks>
    private const int StackGlyphs = 128;

    /// <summary>
    /// Rasterises one page onto a new surface: FS-07 §10.1's dimensions, §10.2's surface and canvas
    /// prefix, then §11's mapping for every op in order.
    /// </summary>
    /// <param name="page">The page to draw. Its ops are played in array order.</param>
    /// <param name="dpi">
    /// The resolution, which must be one <see cref="PngGeometry.IsSupportedDpi"/> admits. A caller
    /// taking the value from a user checks it with <see cref="PngGeometry.ValidateDpi"/> first and
    /// maps the finding to FS-10 §4's exit 3; reaching here with an out-of-range value is a wiring
    /// bug, not user input, so it throws rather than returning a verdict.
    /// </param>
    /// <returns>
    /// The finished surface. <b>The caller owns it and must dispose it</b> — this front hands over
    /// pixels and writes no file, because FS-07 §10 and FS-12 §10 make
    /// <c>Rendlio.Engine</c>'s <c>PartialOutputScope</c> the single write site and multi-page PNG
    /// output all-or-nothing. Encoding it is FS-07 §10.3's, and naming the file §10.4's.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="dpi"/> is outside FS-07 §10.1's range, or a page side is not a positive
    /// finite number of points.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The page carries a <c>text</c> op, which needs FS-07 §11's <c>fontId</c> → face lookup that
    /// this overload has not been given — pass one to
    /// <see cref="RasterisePage(IrPage, int, IFontFaceSource)"/>. It is not drawn in some other
    /// face to avoid the throw.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The surface could not be allocated, or the page carries an op outside IR 1.0 or a path
    /// segment FS-08 §3.1 does not define.
    /// </exception>
    /// <remarks>
    /// An <c>image</c> op on a page rasterised through this overload takes FS-07 §6's fallback and
    /// is not drawn: there is no <c>images[]</c> table to resolve its <c>imageId</c> against, and
    /// no report to record the occurrence in either. A caller that has a <c>ReportBuilder</c> uses
    /// <see cref="RasterisePage(IrPage, int, IFontFaceSource, PngImageTable)"/>, whose table
    /// collects the occurrence for <see cref="PngImageReport.Record"/>.
    /// </remarks>
    public static SKSurface RasterisePage(IrPage page, int dpi) =>
        Rasterise(page, dpi, faces: null, images: null);

    /// <summary>
    /// Rasterises one page whose <c>text</c> ops are drawn through FS-07 §11's <c>fontId</c> → face
    /// lookup.
    /// </summary>
    /// <param name="page">The page to draw. Its ops are played in array order.</param>
    /// <param name="dpi">The resolution, as <see cref="RasterisePage(IrPage, int)"/> takes it.</param>
    /// <param name="faces">
    /// The seam FS-07 §11 declares: <c>text.fontId</c> → the face's bytes. <c>Rendlio.Engine</c>
    /// wires <c>FontResolver.GetFace</c> into it; this project must not reference the resolver
    /// itself (FS-00 §3 R1), which is why it arrives as an argument.
    /// </param>
    /// <returns>The finished surface, which the caller owns and disposes.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="page"/> or <paramref name="faces"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="dpi"/> is outside FS-07 §10.1's range, or a page side is not a positive
    /// finite number of points.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The surface could not be allocated; a face's <c>glyf</c> or <c>loca</c> table is malformed,
    /// or a face without them is not one SkiaSharp can build a typeface from; or the page carries
    /// an op outside IR 1.0 or a path segment FS-08 §3.1 does not define.
    /// </exception>
    /// <remarks>
    /// An overload rather than an optional parameter on the one above: the pages of
    /// <c>PNG/dpi-scaling</c> and every geometry assertion in this front carry no text and need no
    /// seam, and a caller that has one always has it. Both go through the same body, so there is
    /// one playback and not two. An <c>image</c> op takes FS-07 §6's fallback here for the reason
    /// the overload above states.
    /// </remarks>
    public static SKSurface RasterisePage(IrPage page, int dpi, IFontFaceSource faces)
    {
        ArgumentNullException.ThrowIfNull(faces);
        return Rasterise(page, dpi, faces, images: null);
    }

    /// <summary>
    /// Rasterises one page whose <c>image</c> ops resolve against the document's <c>images[]</c>
    /// table — FS-07 §11's <c>Image</c> row, entire.
    /// </summary>
    /// <param name="page">The page to draw. Its ops are played in array order.</param>
    /// <param name="dpi">The resolution, as <see cref="RasterisePage(IrPage, int)"/> takes it.</param>
    /// <param name="faces">FS-07 §11's <c>fontId</c> → face lookup, as the overload above takes it.</param>
    /// <param name="images">
    /// The document's <c>images[]</c> table, the optional FS-12 §7.4 native-bytes hook and the
    /// image-pixel backstop — <b>one instance for the whole document</b>, because
    /// <see cref="PngImageTable.Outcomes"/> accumulates FS-07 §6's report half across its pages and
    /// <see cref="PngImageReport.Record"/> reads it once at the end.
    /// </param>
    /// <returns>The finished surface, which the caller owns and disposes.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="page"/>, <paramref name="faces"/> or <paramref name="images"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="dpi"/> is outside FS-07 §10.1's range, or a page side is not a positive
    /// finite number of points.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// As the overload above, plus: Skia refused an image surface for a resample the backstop had
    /// already admitted, which is a wiring fault rather than a document.
    /// </exception>
    /// <remarks>
    /// <b>No overload draws an image without this one's table, and none of them throws for one
    /// either.</b> FS-07 §6 states the fallback for an <c>image</c> op an emitter cannot draw —
    /// not drawn, and the occurrence recorded as <c>unsupported</c> for <c>F-PDF-images</c> — so
    /// every route through this front takes it rather than refusing the page; what this overload
    /// adds is the table that lets the row be drawn instead, and the list of outcomes that lets the
    /// fallback reach a report.
    /// </remarks>
    public static SKSurface RasterisePage(
        IrPage page,
        int dpi,
        IFontFaceSource faces,
        PngImageTable images)
    {
        ArgumentNullException.ThrowIfNull(faces);
        ArgumentNullException.ThrowIfNull(images);
        return Rasterise(page, dpi, faces, images);
    }

    /// <summary>The body every public overload shares.</summary>
    /// <param name="page">The page to draw.</param>
    /// <param name="dpi">The resolution.</param>
    /// <param name="faces">
    /// The face lookup, or <see langword="null"/> when the caller supplied none — which is a page
    /// that may carry no <c>text</c> op.
    /// </param>
    /// <param name="images">
    /// The image table, or <see langword="null"/> when the caller supplied none — in which case an
    /// <c>image</c> op takes FS-07 §6's fallback into a table nobody reads.
    /// </param>
    /// <returns>The finished surface.</returns>
    private static SKSurface Rasterise(
        IrPage page,
        int dpi,
        IFontFaceSource? faces,
        PngImageTable? images)
    {
        ArgumentNullException.ThrowIfNull(page);

        int pixelWidth = PngGeometry.PixelWidthOf(page, dpi);
        int pixelHeight = PngGeometry.PixelHeightOf(page, dpi);

        // FS-07 §10.2: 8-bit RGBA, sRGB colour space. The alpha type is the one thing the section
        // does not name, and it cannot change a pixel here: Premul is Skia's canonical alpha type
        // for an Rgba8888 render target, and with the opaque prefill below every pixel ends at
        // alpha 255 whatever composites onto it — so premultiplied and straight storage hold the
        // same bytes, and §10.3's encode reads the same image either way. OPEN-2 is the colour
        // question this surface leaves open, and it is about the chunk the encoder writes
        // (`sRGB` vs `iCCP`), not about this colour space.
        SKImageInfo info = new(
            pixelWidth,
            pixelHeight,
            SKColorType.Rgba8888,
            SKAlphaType.Premul,
            SrgbColorSpace);

        SKSurface surface = SKSurface.Create(info)
            ?? throw new InvalidOperationException(string.Format(
                CultureInfo.InvariantCulture,
                "Skia refused a {0}x{1} px RGBA surface for a {2}x{3} pt page at {4} dpi "
                + "({5:N0} bytes of pixels). FS-08 §7 admits a page side up to 14400 pt, and no "
                + "FS-12 §5 row caps the raster surface — its only pixel budget is "
                + "RENDLIO_MAX_IMAGE_PIXELS, which guards image decode (FS-12 §11).",
                pixelWidth,
                pixelHeight,
                page.WidthPt,
                page.HeightPt,
                dpi,
                (long)pixelWidth * pixelHeight * 4L));

        try
        {
            SKCanvas canvas = surface.Canvas;

            // The prefill comes before the transform on purpose: Clear ignores the matrix and fills
            // the whole surface, so a page side that ceil rounded up has its partial last row and
            // column covered too.
            canvas.Clear(PageBackground);

            // FS-07 §10.2's canvas prefix, entire. Everything after this is IR points.
            //
            // An unbalanced `restore` cannot pop it: Skia's Restore is a no-op at the base save
            // count, and this scale is applied at that base. FS-08 §7 reports such a page as
            // UnbalancedRestore, so the document is refused upstream rather than drawn at 1:1 here.
            canvas.Scale(PngGeometry.ScaleFor(dpi));

            Play(canvas, page.Ops, dpi, faces, images);
            return surface;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    /// <summary>Plays a page's ops into a prepared canvas, one call each, in array order.</summary>
    /// <param name="canvas">A canvas already carrying the §10.2 prefix.</param>
    /// <param name="ops">The page's ops.</param>
    /// <param name="dpi">
    /// The resolution, which FS-07 §11's <c>Image</c> row needs and no other row does: every other
    /// op plays in points through the canvas prefix, while an image is filtered onto the whole
    /// device pixels its rectangle covers and so has to know what they are.
    /// </param>
    /// <param name="faces">FS-07 §11's face lookup, or <see langword="null"/>.</param>
    /// <param name="images">FS-07 §11's image table, or <see langword="null"/>.</param>
    private static void Play(
        SKCanvas canvas,
        IReadOnlyList<IrOp> ops,
        int dpi,
        IFontFaceSource? faces,
        PngImageTable? images)
    {
        // Two paints for the whole page rather than one per op. Every op of a kind wants the same
        // paint but for its colour — and its width and dash, for a stroke — so the alternative is a
        // native allocation and a finalizable handle per op, on pages FS-12 §5 caps in the
        // millions of them. Nothing here is shared across pages or threads: both are local.
        using SKPaint fill = new()
        {
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
        };

        using SKPaint stroke = new()
        {
            Style = SKPaintStyle.Stroke,
            IsAntialias = true,

            // EmitterStrokeState is FS-07 §4's PDF stroke state, which §11 requires this raster
            // state to equal. Read from there rather than retyped so the requirement is a
            // compile-time fact. Only the miter limit is set here: §4 fixes it for both ops, while
            // the cap and the join are per-op and ApplyStroke sets them.
            StrokeMiter = (float)EmitterStrokeState.MiterLimit,
        };

        // FS-06 §14.1's emboldening paint: the fill paint with a stroke of the same colour laid
        // over it, which is what PDF text render mode 2 does to a shown glyph (FS-07 §4). A third
        // page paint rather than a Style flipped on `fill` and flipped back, for the reason the
        // page has two already — a field left set is an op drawn differently because of what
        // preceded it. Its width is per run and DrawTextRun sets it; the cap and the join are
        // FS-06 §14.1's and are set once, here, so that this paint cannot be reached without them.
        using SKPaint embolden = new()
        {
            Style = SKPaintStyle.StrokeAndFill,
            IsAntialias = true,
            StrokeCap = CapOf(SyntheticStyleGeometry.BoldStrokeCap),
            StrokeJoin = JoinOf(SyntheticStyleGeometry.BoldStrokeJoin),
            StrokeMiter = (float)EmitterStrokeState.MiterLimit,
        };

        // The page's typefaces and fonts, built on first use and released with the page. Nothing is
        // built for a page with no text, so the pages every geometry assertion in this front draws
        // pay nothing for this.
        using TextFaces text = new(faces);

        // The page's decoded images, likewise: §11's row caches one raster per imageId for the
        // rasterisation and releases them — and the FS-12 §7.4 registration that covers them —
        // with it. A table nobody handed over still gets one, so the row has a single code path
        // and the fallback it records simply goes nowhere (see the public overloads).
        using PngImageDraw pictures = new(images ?? new PngImageTable([]), dpi);

        try
        {
            for (int at = 0; at < ops.Count; at++)
            {
                if (ops[at] is IrClipRectOp window && CutsOnlyAPicture(ops, at))
                {
                    canvas.ClipRect(RectOf(window.Rect), SKClipOperation.Intersect, antialias: false);
                }
                else
                {
                    PlayOp(canvas, ops[at], fill, stroke, embolden, text, pictures);
                }
            }
        }
        finally
        {
            // Disposing an SKPaint does not dispose the effect attached to it, and ApplyStroke only
            // releases the one it replaces — so the last dashed op's effect is this method's to
            // release. In a finally rather than after the loop because §11's rows still throw for
            // a page outside IR 1.0: one whose second op is a `Q` path segment would otherwise
            // leave the first op's dash handle to the finalizer.
            stroke.PathEffect?.Dispose();
            stroke.PathEffect = null;
        }
    }

    /// <summary>Whether a clip holds one <c>image</c> op and nothing else: a picture's own window, or a page's edge.</summary>
    /// <remarks>
    /// §11's Image row lays a picture on whole device pixels, so a clip that cuts one does the same. With a
    /// soft edge two crops of one photograph that touch would let the paper through where they meet.
    /// </remarks>
    private static bool CutsOnlyAPicture(IReadOnlyList<IrOp> ops, int at) =>
        at + 2 < ops.Count && ops[at + 1] is IrImageOp && ops[at + 2] is IrRestoreOp;

    /// <summary>One SkiaSharp call for one op — the FS-07 §11 table, row by row and in its order.</summary>
    /// <param name="canvas">The canvas to draw on.</param>
    /// <param name="op">The op to play.</param>
    /// <param name="fill">The page's fill paint; its colour is set per op.</param>
    /// <param name="stroke">The page's stroke paint; colour, width and dash are set per op.</param>
    /// <param name="embolden">The page's fill-and-stroke paint, for a run FS-06 §14.1 emboldens.</param>
    /// <param name="text">The page's typeface and font cache over FS-07 §11's face lookup.</param>
    /// <param name="pictures">The page's decode cache over FS-07 §11's image table.</param>
    private static void PlayOp(
        SKCanvas canvas,
        IrOp op,
        SKPaint fill,
        SKPaint stroke,
        SKPaint embolden,
        TextFaces text,
        PngImageDraw pictures)
    {
        switch (op)
        {
            case IrSaveOp:
                canvas.Save();
                break;

            case IrRestoreOp:
                canvas.Restore();
                break;

            case IrClipRectOp clipRect:
                // FS-08 §7 reports a clip outside a save/restore pair as ClipOutsideSave, so a clip
                // that leaks into the rest of the page is a document defect and not this back-end's
                // to compensate for — intersecting the current clip is the whole of the row.
                canvas.ClipRect(RectOf(clipRect.Rect), SKClipOperation.Intersect, antialias: true);
                break;

            case IrFillRectOp fillRect:
                fill.Color = ColorOf(fillRect.Rgba);
                canvas.DrawRect(RectOf(fillRect.Rect), fill);
                break;

            case IrFillPathOp fillPath:
                fill.Color = ColorOf(fillPath.Rgba);
                using (SKPath path = PathOf(fillPath.Path, FillTypeOf(fillPath.FillRule)))
                {
                    canvas.DrawPath(path, fill);
                }

                break;

            case IrStrokePathOp strokePath:
                // The op's Cap and Join are drawn, not narrowed away: FS-07 OPEN-5 resolved to
                // honouring all three of each, so this row costs the two arguments below and no
                // report entry — there is nothing left here to approximate (FS-00 §10). §4's PDF
                // stroke row writes the same two values as its `J` and `j` operands, which is what
                // §11's "must equal §4's PDF stroke state" now binds.
                ApplyStroke(
                    stroke,
                    strokePath.Rgba,
                    strokePath.WidthPt,
                    strokePath.Dash,
                    strokePath.Cap,
                    strokePath.Join);
                using (SKPath path = PathOf(strokePath.Path, SKPathFillType.Winding))
                {
                    canvas.DrawPath(path, stroke);
                }

                break;

            case IrLineOp line:
                // FS-08 §3.1 gives `line` no cap and no join, so §11's "same stroke paint rules"
                // resolves to the §3.1 strokePath defaults EmitterStrokeState holds — the same two
                // values §4's Line row writes as `0 J 0 j`.
                ApplyStroke(
                    stroke,
                    line.Rgba,
                    line.WidthPt,
                    line.Dash,
                    EmitterStrokeState.LineOpCap,
                    EmitterStrokeState.LineOpJoin);
                canvas.DrawLine(
                    (float)line.X1,
                    (float)line.Y1,
                    (float)line.X2,
                    (float)line.Y2,
                    stroke);
                break;

            case IrTextOp textRun:
                DrawTextRun(canvas, textRun, fill, embolden, text);
                break;

            case IrImageOp image:
                // FS-07 §11's Image row: the payload decoded once per imageId, filtered onto the
                // whole device pixels the rectangle covers by this front's own Mitchell resampler,
                // and blitted there 1:1. Every way it can fail is FS-07 §6's fallback recorded on
                // the table rather than a throw — PngImageDraw states each of them.
                pictures.Draw(canvas, image);
                break;

            default:
                // Unreachable while IR 1.0 is frozen; FS-08 §3.1's rule for the day it is not.
                throw new InvalidOperationException(
                    $"IR op '{op.Op}' ({op.GetType().Name}) is outside the frozen nine of FS-08 "
                    + "§3.1, so no SkiaSharp call is defined for it. A document reaching here has "
                    + "come from a producer this build does not know.");
        }
    }

    /// <summary>FS-07 §11's TextRun row: one shaped run, glyph by glyph, at FS-07 §4's shared positions.</summary>
    /// <param name="canvas">The canvas to draw on.</param>
    /// <param name="run">The op: font, size, colour, pen origin, direction and visual-order glyphs.</param>
    /// <param name="fill">The page's fill paint; its colour is set to the run's.</param>
    /// <param name="embolden">
    /// The page's fill-and-stroke paint, used instead of <paramref name="fill"/> when FS-06 §14.1
    /// makes this font's bold synthetic; its colour and stroke width are set to the run's.
    /// </param>
    /// <param name="faces">The page's typeface, font and outline cache.</param>
    /// <exception cref="NotSupportedException">No face lookup was supplied — see <see cref="TextFaces"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>Outlines — one <see cref="SKCanvas.DrawPath(SKPath, SKPaint)"/> per glyph — and not a
    /// text blob.</b> The row used to build an <c>SKTextBlob</c> and draw it, which hands each
    /// glyph to the platform's scaler for rasterisation; DirectWrite and FreeType compute
    /// anti-aliasing coverage differently, so the same run hashed to different pixels on win-x64
    /// and linux-x64 while a text-free page hashed the same (RE-679, RE-937 — FS-07 OPEN-14).
    /// <see cref="TrueTypeFace"/> states why the outline is read out of the face's own <c>glyf</c>
    /// record rather than taken from the scaler. What this method adds is the position, and it
    /// goes into the <em>path</em>
    /// rather than onto the canvas: the outline is cached at the origin, the translation is one
    /// single-precision add Skia performs identically everywhere, and the CTM stays the scale-only
    /// one §10.2 set — so text reaches Skia's scan converter through exactly the device transform
    /// every other §11 row does, with no new arithmetic between the shared placement and the
    /// pixels.
    /// </para>
    /// <para>
    /// <b>Raw gids, and no reshaping.</b> §11's row looks each glyph up by the id the IR carries,
    /// which is FS-08 §3.1's contract read out: the IR carries glyphs a shaper already produced, in
    /// visual order, so this back-end neither maps characters to glyphs nor reorders them. Drawing
    /// the run's <c>unicode</c> string through one of Skia's text APIs would re-shape it with
    /// Skia's own itemisation and produce a different line from the PDF's — which is the
    /// disagreement <c>PNG/pdf-raster-agreement</c> exists to catch, arriving through the one path
    /// that looks like the obvious way to draw text.
    /// </para>
    /// <para>
    /// <b><c>dir</c> is not read, and that is the rule rather than an omission.</b> FS-08 §3.1
    /// puts the glyphs in visual order, so an <c>rtl</c> run is already laid out and a back-end
    /// that reversed it would lay it out twice.
    /// <see cref="GlyphPlacement.Resolve(IrTextOp, Span{GlyphOrigin})"/> does not read
    /// <see cref="IrTextOp.Dir"/> either; <c>spec/fixtures/PNG/text-placement</c> carries the same
    /// glyphs under both directions so that a back-end which started reading it reddens.
    /// </para>
    /// <para>
    /// <b>The positions come from <see cref="GlyphPlacement"/> and are not re-derived here.</b> The
    /// arithmetic is four terms and writing it inline would be shorter than the buffer below — and
    /// it is exactly what FS-07 §4 forbids, because the two back-ends agree only while they share
    /// one implementation. The scratch buffer is the price of that: <c>Rendlio.Ir</c> knows no
    /// <c>SKPoint</c>, so the positions are resolved in points and narrowed to Skia's single
    /// precision here, at this front's own boundary.
    /// </para>
    /// </remarks>
    private static void DrawTextRun(
        SKCanvas canvas,
        IrTextOp run,
        SKPaint fill,
        SKPaint embolden,
        TextFaces faces)
    {
        int count = run.Glyphs.Count;
        if (count == 0)
        {
            // A run with no glyphs is valid IR — IrValidator only ties `unicode` to a run that has
            // some — and it paints nothing. Returning before the face lookup keeps it from being
            // the one op that can fail on a document that draws nothing.
            return;
        }

        GlyphOrigin[]? rented = null;
        Span<GlyphOrigin> placed = count <= StackGlyphs
            ? stackalloc GlyphOrigin[StackGlyphs]
            : (rented = ArrayPool<GlyphOrigin>.Shared.Rent(count));

        try
        {
            GlyphPlacement.Resolve(run, placed);

            // FS-06 §14.1's two halves are drawn in two places, and per font rather than per run:
            // the emboldening is this paint, and the oblique shear is already inside the outline
            // the cache hands back, because it is a property of the font id the cache keys on. The
            // seam is asked before the loop here — unlike the outline, whose first ask is what
            // keeps a run of blank glyphs from reaching the face at all — because the paint has to
            // be chosen once for the whole run.
            SKPaint ink = faces.SyntheticFor(run.FontId).HasFlag(SyntheticStyle.Bold)
                ? embolden
                : fill;
            ink.Color = ColorOf(run.Rgba);
            if (ReferenceEquals(ink, embolden))
            {
                ink.StrokeWidth = (float)SyntheticStyleGeometry.BoldStrokeWidthPt(run.SizePt);
            }

            for (int k = 0; k < count; k++)
            {
                // The face is reached here, glyph by glyph, and not before the loop: a run of
                // nothing but glyphs that draw nothing still asks the seam once, which is what
                // keeps "the seam is asked only for the ids the page draws with" true either way.
                SKPath? outline = faces.OutlineFor(run.FontId, run.SizePt, run.Glyphs[k].Gid);
                if (outline is null)
                {
                    // A glyph with no contours — a space, most often — draws nothing, and its
                    // advance has already been applied to every glyph after it by the placement.
                    continue;
                }

                // The position is absolute in IR points already: §4 resolves it against the run's
                // own origin, so it is the whole of the translation and nothing is added here.
                canvas.DrawPath(
                    faces.Translated(outline, (float)placed[k].XPt, (float)placed[k].YPt),
                    ink);
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<GlyphOrigin>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Sets the per-op half of the stroke paint: colour, width, dash, cap and join.</summary>
    /// <param name="stroke">The page's stroke paint.</param>
    /// <param name="rgba">Stroke colour, 0xRRGGBBAA.</param>
    /// <param name="widthPt">Stroke width in points, which the canvas prefix scales.</param>
    /// <param name="dash">On/off lengths in points, or <see langword="null"/> for a solid stroke.</param>
    /// <param name="cap">The cap to draw — a <c>strokePath</c>'s own, or
    /// <see cref="EmitterStrokeState.LineOpCap"/> for a <c>line</c>.</param>
    /// <param name="join">The join to draw — a <c>strokePath</c>'s own, or
    /// <see cref="EmitterStrokeState.LineOpJoin"/> for a <c>line</c>.</param>
    /// <remarks>
    /// <para>
    /// The cap and the join are set here, per op, because FS-07 §4 and §11 draw the ones the op
    /// asked for (FS-07 OPEN-5). Both callers pass a value — <c>line</c> its constant — rather
    /// than one of them leaving the paint as the previous op left it: the paint is shared across
    /// the whole page, so an unset field is a stroke whose appearance depends on which op preceded
    /// it, which is the one way a deterministic back-end can still produce two pages from one
    /// display list.
    /// </para>
    /// <para>
    /// The miter limit is not here: FS-08 §3.1 puts it on neither op, so §4's <c>10 M</c> is fixed
    /// for the section and is set once on the paint.
    /// </para>
    /// </remarks>
    private static void ApplyStroke(
        SKPaint stroke,
        uint rgba,
        double widthPt,
        IReadOnlyList<double>? dash,
        IrLineCap cap,
        IrLineJoin join)
    {
        stroke.Color = ColorOf(rgba);

        // FS-07 §11's StrokePath row, as OPEN-5 resolved it: the op's own cap and join, mapped
        // value for value onto §4's `J`/`j` operands by CapOf/JoinOf.
        stroke.StrokeCap = CapOf(cap);
        stroke.StrokeJoin = JoinOf(join);

        // FS-07 §11: StrokeWidth = widthPt. In points, because the canvas prefix scales the pen
        // with the geometry — a 1 pt rule is 1.33 px at 96 dpi and 8.33 px at 600.
        stroke.StrokeWidth = (float)widthPt;

        // Disposed before being replaced: SKPathEffect is a native handle, and a page of dashed
        // strokes would otherwise leak one per op until the finalizer ran.
        SKPathEffect? previous = stroke.PathEffect;
        stroke.PathEffect = DashEffectOf(dash);
        previous?.Dispose();
    }

    /// <summary>FS-07 §11's <c>SKPathEffect.CreateDash(dash, 0)</c>, over an array Skia accepts.</summary>
    /// <param name="dash">The op's dash lengths in points, or <see langword="null"/>.</param>
    /// <returns>The dash effect, or <see langword="null"/> for a solid stroke.</returns>
    /// <remarks>
    /// <para>
    /// <b>An odd-length array is doubled, and that changes no pixel.</b> FS-08 §3.1 admits any
    /// non-empty array of on/off lengths and PDF cycles through it — <c>[3] 0 d</c> is 3 on, 3 off —
    /// while Skia requires an even count. Repeating the array once expresses the same cycle in the
    /// form Skia takes: <c>[3, 1, 2]</c> means 3 on, 1 off, 2 on, 3 off, 1 on, 2 off, so its period
    /// is already <c>2 x count</c> and <c>[3, 1, 2, 3, 1, 2]</c> is the identity on it. The two
    /// back-ends therefore draw the same dashes from the same array, which FS-07 §11 requires and
    /// <c>PNG/pdf-raster-agreement</c> measures. An even-length array is passed through unchanged.
    /// </para>
    /// <para>
    /// <b>An array with no period is a solid stroke.</b> An empty array and an all-zero array are
    /// both invalid rather than meaningful: FS-08 §3.1 says a solid stroke omits <c>dash</c> and
    /// FS-08 §7 reports the empty case as <c>EmptyDash</c>, while ISO 32000-1 §8.4.3.6 requires the
    /// PDF dash array's values to be "nonnegative numbers, not all zero" and prescribes an
    /// unbroken line for the empty array. Skia refuses both. So the one rendering the two back-ends
    /// can agree on is the unbroken line PDF prescribes, and it is taken here rather than turned
    /// into a throw, because <c>IrValidator</c> is where a malformed document is refused and it
    /// has no check for a zero-period dash — filed as a follow-up rather than answered here, since
    /// a new FS-08 §7 row is that front's.
    /// </para>
    /// </remarks>
    private static SKPathEffect? DashEffectOf(IReadOnlyList<double>? dash)
    {
        if (dash is null || dash.Count == 0)
        {
            return null;
        }

        bool odd = (dash.Count & 1) == 1;
        float[] intervals = new float[odd ? dash.Count * 2 : dash.Count];
        double total = 0.0;
        for (int i = 0; i < dash.Count; i++)
        {
            float length = (float)dash[i];
            total += dash[i];
            intervals[i] = length;
            if (odd)
            {
                intervals[i + dash.Count] = length;
            }
        }

        return total > 0.0
            ? SKPathEffect.CreateDash(intervals, (float)EmitterStrokeState.DashPhase)
            : null;
    }

    /// <summary>Builds an <see cref="SKPath"/> from FS-08 §3.1's four path commands.</summary>
    /// <param name="segments">The op's path segments.</param>
    /// <param name="fillType">The winding rule; <see cref="SKPathFillType.Winding"/> for a stroke.</param>
    /// <returns>The path. The caller disposes it.</returns>
    /// <exception cref="InvalidOperationException">
    /// A segment carries a command outside <c>M</c>, <c>L</c>, <c>C</c>, <c>Z</c> or the wrong
    /// number of arguments for its command — FS-08 §7's <c>InvalidPathCommand</c> and
    /// <c>InvalidPathArgumentCount</c>.
    /// </exception>
    private static SKPath PathOf(IReadOnlyList<IrPathSeg> segments, SKPathFillType fillType)
    {
        SKPath path = new() { FillType = fillType };

        try
        {
            foreach (IrPathSeg segment in segments)
            {
                switch (segment.Cmd)
                {
                    case 'M':
                        RequireArgs(segment, 2);
                        path.MoveTo((float)segment.Args[0], (float)segment.Args[1]);
                        break;

                    case 'L':
                        RequireArgs(segment, 2);
                        path.LineTo((float)segment.Args[0], (float)segment.Args[1]);
                        break;

                    case 'C':
                        // Cubic Béziers only: FS-08 §3.1 has producers pre-flatten arcs, so there
                        // is no arc row to map and no quadratic either.
                        RequireArgs(segment, 6);
                        path.CubicTo(
                            (float)segment.Args[0],
                            (float)segment.Args[1],
                            (float)segment.Args[2],
                            (float)segment.Args[3],
                            (float)segment.Args[4],
                            (float)segment.Args[5]);
                        break;

                    case 'Z':
                        RequireArgs(segment, 0);
                        path.Close();
                        break;

                    default:
                        throw new InvalidOperationException(
                            $"Path command '{segment.Cmd}' is not one of FS-08 §3.1's four (M, L, "
                            + "C, Z), which IrValidator reports as InvalidPathCommand.");
                }
            }
        }
        catch
        {
            path.Dispose();
            throw;
        }

        return path;
    }

    /// <summary>Refuses a segment whose argument count its command does not admit.</summary>
    /// <param name="segment">The segment.</param>
    /// <param name="expected">The count FS-08 §3.1 fixes for the command.</param>
    /// <exception cref="InvalidOperationException">The count differs.</exception>
    private static void RequireArgs(IrPathSeg segment, int expected)
    {
        if (segment.Args.Length != expected)
        {
            throw new InvalidOperationException(
                $"Path command '{segment.Cmd}' takes {expected} argument(s) and carries "
                + $"{segment.Args.Length}, which IrValidator reports as "
                + "InvalidPathArgumentCount (FS-08 §3.1).");
        }
    }

    /// <summary>FS-08 §4's 0xRRGGBBAA as an <see cref="SKColor"/>.</summary>
    /// <param name="rgba">The colour, already resolved to sRGB in the MODEL stage (FS-00 §6).</param>
    /// <returns>The Skia colour.</returns>
    /// <remarks>
    /// Byte by byte rather than through <see cref="SKColor"/>'s <see langword="uint"/> conversion,
    /// which reads 0xAARRGGBB — the two orders differ, and the wrong one is a plausible-looking
    /// image in which every colour has slid one channel.
    /// </remarks>
    private static SKColor ColorOf(uint rgba) => new(
        (byte)(rgba >> 24),
        (byte)(rgba >> 16),
        (byte)(rgba >> 8),
        (byte)rgba);

    /// <summary>FS-08's rect, in points, as Skia's.</summary>
    /// <param name="rect">The IR rectangle: left, top, width, height (FS-00 §6).</param>
    /// <returns>The Skia rectangle.</returns>
    private static SKRect RectOf(IrRect rect) => SKRect.Create(
        (float)rect.X,
        (float)rect.Y,
        (float)rect.W,
        (float)rect.H);

    /// <summary>FS-07 §11's <c>SKPath.FillType</c> for an IR fill rule.</summary>
    /// <param name="fillRule">The op's winding rule.</param>
    /// <returns>The Skia fill type.</returns>
    /// <exception cref="InvalidOperationException">The value is outside <see cref="IrFillRule"/>.</exception>
    private static SKPathFillType FillTypeOf(IrFillRule fillRule) => fillRule switch
    {
        IrFillRule.Nonzero => SKPathFillType.Winding,
        IrFillRule.Evenodd => SKPathFillType.EvenOdd,
        _ => throw new InvalidOperationException(
            $"Fill rule {(int)fillRule} is outside IrFillRule, which IrValidator reports as "
            + "UndefinedEnumValue (FS-08 §7)."),
    };

    /// <summary>The <see cref="SKStrokeCap"/> for an IR cap.</summary>
    /// <param name="cap">The cap.</param>
    /// <returns>The Skia cap.</returns>
    /// <exception cref="InvalidOperationException">The value is outside <see cref="IrLineCap"/>.</exception>
    /// <remarks>
    /// All three of FS-08 §3.1's caps are mapped, and FS-07 OPEN-5 resolved to drawing whichever
    /// one the op carries. The two enums are declared in the same order — butt, round, square —
    /// which is also ISO 32000-1 §8.4.3.3's <c>J</c> operand order, so the mapping is total and the
    /// PDF back-end reaches the same three values from the same op. Written as a switch rather
    /// than a cast for the <c>default:</c> arm below: an out-of-range value cast in from an
    /// integer would otherwise silently become a cap Skia happened to number that way.
    /// </remarks>
    private static SKStrokeCap CapOf(IrLineCap cap) => cap switch
    {
        IrLineCap.Butt => SKStrokeCap.Butt,
        IrLineCap.Round => SKStrokeCap.Round,
        IrLineCap.Square => SKStrokeCap.Square,
        _ => throw new InvalidOperationException(
            $"Line cap {(int)cap} is outside IrLineCap, which IrValidator reports as "
            + "UndefinedEnumValue (FS-08 §7)."),
    };

    /// <summary>The <see cref="SKStrokeJoin"/> for an IR join.</summary>
    /// <param name="join">The join.</param>
    /// <returns>The Skia join.</returns>
    /// <exception cref="InvalidOperationException">The value is outside <see cref="IrLineJoin"/>.</exception>
    /// <remarks>The same reasoning as <see cref="CapOf"/>.</remarks>
    private static SKStrokeJoin JoinOf(IrLineJoin join) => join switch
    {
        IrLineJoin.Miter => SKStrokeJoin.Miter,
        IrLineJoin.Round => SKStrokeJoin.Round,
        IrLineJoin.Bevel => SKStrokeJoin.Bevel,
        _ => throw new InvalidOperationException(
            $"Line join {(int)join} is outside IrLineJoin, which IrValidator reports as "
            + "UndefinedEnumValue (FS-08 §7)."),
    };

    /// <summary>
    /// One page's faces and glyph outlines — and, for a face the <c>glyf</c> reader cannot serve,
    /// its SkiaSharp typefaces and <see cref="SKFont"/>s — built on first use over FS-07 §11's face
    /// lookup and released with the page.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Cached because the page is the unit, not the op.</b> A sheet is thousands of short runs
    /// over two or three faces at two or three sizes, so reading a face per op would parse the same
    /// sfnt thousands of times. The seam is asked once per <c>fontId</c> and its bytes are kept for
    /// the page; the outline key is <c>(fontId, sizePt, gid)</c>, because a page of text is the
    /// same few hundred glyphs drawn thousands of times and <see cref="TrueTypeFace.Outline"/>
    /// decodes a record and builds a path each time it is asked.
    /// </para>
    /// <para>
    /// <b>Two outline sources, and the order between them is the row.</b> FS-07 §11 reads a glyph's
    /// outline out of the face's own <c>glyf</c> table (<see cref="TrueTypeFace"/>), which is what
    /// makes the pixels the same on win-x64 and linux-x64 (OPEN-14). Only a face that has no such
    /// table — CFF-flavoured, which no vendored face is — is handed to SkiaSharp, and its outlines
    /// are then the platform scaler's as it reports them: identical within a platform and not across
    /// them, the open half OPEN-14 states. Bytes neither reader can make a face of are refused by
    /// the SkiaSharp step, whose message names the fault, so a source that is not a font is still
    /// refused rather than answered with a substitute.
    /// </para>
    /// <para>
    /// <b>Per page, and deliberately not per document.</b> <see cref="RasterisePage(IrPage, int,
    /// IFontFaceSource)"/> hands back one surface and owns nothing across calls (FS-07 §10: this
    /// front writes no file and holds no document), so a document-level cache would need a
    /// disposable rasteriser and an owner for it. What that costs is one sfnt parse per face per
    /// page; what it buys is that nothing survives a page, which is the property
    /// <c>PngRasterDeterminismTests</c> is about.
    /// </para>
    /// <para>
    /// <b>The <see cref="SKData"/> is held, not disposed after construction.</b>
    /// <c>SKTypeface.FromData</c> builds a face that reads those bytes; keeping the copy alive for
    /// exactly as long as the typeface removes the question of whether the native side took its
    /// own reference, and costs nothing — the typeface does not copy them, so this is the one copy
    /// either way.
    /// </para>
    /// </remarks>
    /// <param name="faces">The seam, or <see langword="null"/> when the caller supplied none.</param>
    private sealed class TextFaces(IFontFaceSource? faces) : IDisposable
    {
        private readonly IFontFaceSource? _faces = faces;

        private Dictionary<int, ReadOnlyMemory<byte>>? _bytes;

        private Dictionary<int, TrueTypeFace?>? _trueType;

        private Dictionary<int, (SKTypeface Face, SKData Bytes)>? _typefaces;

        private Dictionary<(int FontId, double SizePt), SKFont>? _fonts;

        private Dictionary<(int FontId, double SizePt, ushort Gid), SKPath?>? _outlines;

        private Dictionary<int, SyntheticStyle>? _synthetic;

        private SKPath? _translated;

        /// <summary>
        /// FS-07 §11's outline for one glyph of one run, at the origin, cached for the page: the
        /// face's own <c>glyf</c> record through <see cref="TrueTypeFace.Outline"/>, or — for a
        /// face without one — the platform scaler's outline as it reports it.
        /// </summary>
        /// <param name="fontId">The run's <c>fontId</c>.</param>
        /// <param name="sizePt">The run's <c>sizePt</c>.</param>
        /// <param name="gid">The glyph id, as the IR carries it.</param>
        /// <returns>
        /// The outline, which this cache owns and the caller does not dispose, or
        /// <see langword="null"/> for a glyph that draws nothing.
        /// </returns>
        /// <exception cref="NotSupportedException">No face lookup was supplied.</exception>
        /// <exception cref="InvalidOperationException">
        /// The face's <c>glyf</c> or <c>loca</c> is malformed, or a face without them is not one
        /// SkiaSharp can build a typeface from.
        /// </exception>
        internal SKPath? OutlineFor(int fontId, double sizePt, ushort gid)
        {
            _outlines ??= [];
            if (_outlines.TryGetValue((fontId, sizePt, gid), out SKPath? cached))
            {
                return cached;
            }

            TrueTypeFace? face = TrueTypeFor(fontId);
            SKPath? outline = face is not null
                ? face.Outline(gid, sizePt)
                : ScalerOutline(FontFor(fontId, sizePt), gid);

            if (outline is not null && SyntheticFor(fontId).HasFlag(SyntheticStyle.Oblique))
            {
                // FS-06 §14.2's shear, into the cached outline rather than onto the canvas: it is a
                // property of the font id this cache already keys on, so a glyph is sheared once
                // per page however many times it is drawn, and the CTM stays the scale-only one
                // §10.2 set. The sign is the page's: the outline is in FS-00 §6's y-down
                // coordinates, so a point above the baseline has NEGATIVE y and `x - shear·y` is
                // what moves it to the right. The PDF side spells the same lean with a positive
                // `c` in its Tm, whose text space is y-up (FS-07 §4).
                //
                // It pivots on the glyph's own origin, which is where the cached outline sits —
                // FS-06 §14.2's rule, and the one the PDF side can also apply without knowing how
                // this one grouped anything.
                outline.Transform(SKMatrix.CreateSkew((float)-SyntheticStyleGeometry.ObliqueShear, 0f));
            }

            _outlines[(fontId, sizePt, gid)] = outline;
            return outline;
        }

        /// <summary>
        /// FS-06 §14's flags for one IR font id, asked of the seam once per page and kept.
        /// </summary>
        /// <param name="fontId">The run's <c>fontId</c>.</param>
        /// <returns>What this back-end synthesises for that font.</returns>
        /// <exception cref="NotSupportedException">No face lookup was supplied.</exception>
        internal SyntheticStyle SyntheticFor(int fontId)
        {
            if (_faces is null)
            {
                throw Unwired();
            }

            _synthetic ??= [];
            if (_synthetic.TryGetValue(fontId, out SyntheticStyle cached))
            {
                return cached;
            }

            SyntheticStyle synthetic = _faces.SyntheticStyleOf(fontId);
            _synthetic[fontId] = synthetic;
            return synthetic;
        }

        /// <summary>An outline moved to a glyph's resolved origin, in a scratch path this cache owns.</summary>
        /// <param name="outline">The cached outline, at the origin.</param>
        /// <param name="xPt">The glyph's resolved x, in points.</param>
        /// <param name="yPt">The glyph's resolved baseline y, in points.</param>
        /// <returns>The translated path — the same instance on every call, valid until the next.</returns>
        internal SKPath Translated(SKPath outline, float xPt, float yPt)
        {
            _translated ??= new SKPath();
            outline.Transform(SKMatrix.CreateTranslation(xPt, yPt), _translated);
            return _translated;
        }

        /// <summary>
        /// An <see cref="SKFont"/> over the face for a run's <c>fontId</c>, at its size — built only
        /// for a face the <c>glyf</c> reader declined.
        /// </summary>
        /// <param name="fontId">The run's <c>fontId</c>.</param>
        /// <param name="sizePt">The run's <c>sizePt</c>.</param>
        /// <returns>The font. This cache owns it; the caller does not dispose it.</returns>
        /// <exception cref="NotSupportedException">No face lookup was supplied.</exception>
        /// <exception cref="InvalidOperationException">The face's bytes are not a typeface.</exception>
        internal SKFont FontFor(int fontId, double sizePt)
        {
            _fonts ??= [];
            if (_fonts.TryGetValue((fontId, sizePt), out SKFont? cached))
            {
                return cached;
            }

            // No Hinting, Subpixel or Edging on it, and that is not an omission. This font
            // rasterises nothing: it yields outlines through Skia's getPath, which canonicalises
            // all three — hinting off, subpixel on, its own path size — before it reads the face,
            // so none of the constants §11's row used to name can reach a pixel any more.
            // Fs07TextRunTests measures that flipping each of the three on the oracle's font
            // changes nothing.
            SKFont font = new(TypefaceFor(fontId), (float)sizePt);

            _fonts[(fontId, sizePt)] = font;
            return font;
        }

        /// <summary>Releases the page's outlines, fonts, typefaces and face bytes.</summary>
        public void Dispose()
        {
            _translated?.Dispose();
            _translated = null;

            if (_outlines is not null)
            {
                foreach (SKPath? outline in _outlines.Values)
                {
                    outline?.Dispose();
                }

                _outlines = null;
            }

            if (_fonts is not null)
            {
                // Fonts first: each holds the typeface below it, and disposing a face out from
                // under a live font is the one ordering that could reach freed native memory.
                foreach (SKFont font in _fonts.Values)
                {
                    font.Dispose();
                }

                _fonts = null;
            }

            if (_typefaces is not null)
            {
                foreach ((SKTypeface face, SKData bytes) in _typefaces.Values)
                {
                    face.Dispose();
                    bytes.Dispose();
                }

                _typefaces = null;
            }

            // Managed windows onto the seam's bytes; nothing native to release, and dropping them
            // is what keeps a face from surviving the page.
            _trueType = null;
            _bytes = null;
            _synthetic = null;
        }

        /// <summary>
        /// The platform scaler's outline for one glyph, as it reports it — the route for a face the
        /// <c>glyf</c> reader cannot serve (FS-07 OPEN-14's open half).
        /// </summary>
        /// <param name="font">The font over the face at the run's size.</param>
        /// <param name="gid">The glyph id.</param>
        /// <returns>The outline, or <see langword="null"/> for a glyph with no contours.</returns>
        private static SKPath? ScalerOutline(SKFont font, ushort gid)
        {
            SKPath? raw = font.GetGlyphPath(gid);
            if (raw is null)
            {
                return null;
            }

            if (raw.IsEmpty)
            {
                raw.Dispose();
                return null;
            }

            return raw;
        }

        /// <summary>The seam's bytes for one IR font id, asked for once per page.</summary>
        /// <param name="fontId">The run's <c>fontId</c>.</param>
        /// <returns>The complete font file.</returns>
        /// <exception cref="NotSupportedException">No face lookup was supplied.</exception>
        private ReadOnlyMemory<byte> BytesFor(int fontId)
        {
            if (_faces is null)
            {
                throw Unwired();
            }

            _bytes ??= [];
            if (_bytes.TryGetValue(fontId, out ReadOnlyMemory<byte> cached))
            {
                return cached;
            }

            ReadOnlyMemory<byte> bytes = _faces.FaceBytes(fontId);
            _bytes[fontId] = bytes;
            return bytes;
        }

        /// <summary>
        /// Why a text op cannot be drawn when FS-07 §11's seam was not supplied.
        /// </summary>
        /// <returns>The exception to throw.</returns>
        private static NotSupportedException Unwired() =>
            new("FS-07 §11's TextRun row reads each glyph's outline out of the face for the "
                + "run's fontId, and this call was given no way to get one. §11 makes the "
                + "fontId -> face lookup a seam this front declares — IFontFaceSource — "
                + "precisely so the rasteriser does not reference Rendlio.Text (FS-00 §3 R1), "
                + "and Rendlio.Engine wires the resolver into it. Pass one to the "
                + "RasterisePage overload that takes it. Refused rather than skipped: a page "
                + "silently missing its text is the deviation FS-00 §10 forbids, and drawing "
                + "it with a substituted face would be worse.");

        /// <summary>
        /// The <c>glyf</c> reader over one IR font id, or <see langword="null"/> for a face whose
        /// outlines are not in a <c>glyf</c> table — which the scaler route then draws.
        /// </summary>
        /// <param name="fontId">The run's <c>fontId</c>.</param>
        /// <returns>The face, or <see langword="null"/>.</returns>
        /// <exception cref="NotSupportedException">No face lookup was supplied.</exception>
        /// <exception cref="InvalidOperationException">The face's <c>glyf</c> or <c>loca</c> is malformed.</exception>
        private TrueTypeFace? TrueTypeFor(int fontId)
        {
            _trueType ??= [];
            if (_trueType.TryGetValue(fontId, out TrueTypeFace? cached))
            {
                return cached;
            }

            TrueTypeFace? face = TrueTypeFace.TryRead(BytesFor(fontId), out TrueTypeFace? read) ? read : null;
            _trueType[fontId] = face;
            return face;
        }

        /// <summary>The typeface for one IR font id, built from the bytes the seam hands over.</summary>
        /// <param name="fontId">The run's <c>fontId</c>.</param>
        /// <returns>The typeface. This cache owns it.</returns>
        /// <exception cref="InvalidOperationException">The bytes are not a typeface SkiaSharp can read.</exception>
        private SKTypeface TypefaceFor(int fontId)
        {
            _typefaces ??= [];
            if (_typefaces.TryGetValue(fontId, out (SKTypeface Face, SKData Bytes) cached))
            {
                return cached.Face;
            }

            ReadOnlyMemory<byte> face = BytesFor(fontId);
            var bytes = SKData.CreateCopy(face.Span);

            SKTypeface typeface;
            try
            {
                typeface = SKTypeface.FromData(bytes, 0)
                    ?? throw new InvalidOperationException(string.Format(
                        CultureInfo.InvariantCulture,
                        "SkiaSharp could not read font id {0}'s {1:N0} byte(s) as a typeface. The "
                        + "bytes come from FS-07 §11's face lookup, which FS-06 §11 fills with a "
                        + "complete sfnt — so this is a wiring fault or a corrupt source face, and "
                        + "it is raised rather than answered with a substitute, which would render "
                        + "the page in a font the document never asked for.",
                        fontId,
                        face.Length));
            }
            catch
            {
                bytes.Dispose();
                throw;
            }

            _typefaces[fontId] = (typeface, bytes);
            return typeface;
        }
    }
}
