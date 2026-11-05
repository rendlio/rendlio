using System.Globalization;
using Rendlio.Ir;
using Rendlio.Report;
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
/// <b>Two ops are refused rather than drawn, and each refusal names its owner.</b> <c>text</c>
/// needs the <c>fontId</c> → face lookup FS-07 §11 declares as an injected delegate, which lands
/// with the TextRun child; <c>image</c> has an M1 fallback in FS-07 §6 whose <c>ReportBuilder</c>
/// entry needs a location the IR does not carry and the <c>RegisterImage</c> count that makes it
/// truthful, both of which are the images child's (OPEN-7). Inventing a rendering for either would
/// be the silent approximation FS-00 §10 forbids, so neither is invented.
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
    /// The page carries a <c>text</c> or an <c>image</c> op. Both are named holes with named owners
    /// — see the type's remarks — and neither is drawn wrongly to avoid the throw.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The surface could not be allocated, or the page carries an op outside IR 1.0 or a path
    /// segment FS-08 §3.1 does not define.
    /// </exception>
    public static SKSurface RasterisePage(IrPage page, int dpi)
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

            Play(canvas, page.Ops);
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
    private static void Play(SKCanvas canvas, IReadOnlyList<IrOp> ops)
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

        try
        {
            foreach (IrOp op in ops)
            {
                PlayOp(canvas, op, fill, stroke);
            }
        }
        finally
        {
            // Disposing an SKPaint does not dispose the effect attached to it, and ApplyStroke only
            // releases the one it replaces — so the last dashed op's effect is this method's to
            // release. In a finally rather than after the loop because two of the §11 rows throw:
            // a page whose first op is `text` would otherwise leave the handle to the finalizer.
            stroke.PathEffect?.Dispose();
            stroke.PathEffect = null;
        }
    }

    /// <summary>One SkiaSharp call for one op — the FS-07 §11 table, row by row and in its order.</summary>
    /// <param name="canvas">The canvas to draw on.</param>
    /// <param name="op">The op to play.</param>
    /// <param name="fill">The page's fill paint; its colour is set per op.</param>
    /// <param name="stroke">The page's stroke paint; colour, width and dash are set per op.</param>
    private static void PlayOp(SKCanvas canvas, IrOp op, SKPaint fill, SKPaint stroke)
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

            case IrTextOp:
                throw new NotSupportedException(
                    "FS-07 §11's TextRun row draws a shaped run through an SKFont over the face for "
                    + "the run's fontId, and this build has no way to get one: §11 makes the "
                    + "fontId -> face lookup an injected delegate declared by this front precisely "
                    + "so the rasteriser does not reference Rendlio.Text (FS-00 §3 R1), and that "
                    + "delegate lands with the TextRun child together with GlyphPlacement.Resolve. "
                    + "Refused rather than skipped: a page silently missing its text is the "
                    + "deviation FS-00 §10 forbids, and drawing it with a substituted face would "
                    + "be worse.");

            case IrImageOp:
                throw new NotSupportedException(
                    "FS-07 §6 states the M1 fallback for an image op — not drawn, and recorded "
                    + "through ReportBuilder as unsupported for " + Features.F_PDF_Images
                    + " with count >= 1 (exit 2 per FS-10 §4) — and this build cannot raise it: "
                    + "ReportLocation needs a sheet, ref or objectId, none of which the IR carries "
                    + "(FS-08 §2 rule 1), and §6 makes the count truthful through the "
                    + "RegisterImage call the PDF seam owns. Both halves are the images child's, "
                    + "which closes FS-07 OPEN-7 at M1S. Refused rather than skipped, for the "
                    + "reason OPEN-7 gives: neither an invented behaviour nor a silent skip.");

            default:
                // Unreachable while IR 1.0 is frozen; FS-08 §3.1's rule for the day it is not.
                throw new InvalidOperationException(
                    $"IR op '{op.Op}' ({op.GetType().Name}) is outside the frozen nine of FS-08 "
                    + "§3.1, so no SkiaSharp call is defined for it. A document reaching here has "
                    + "come from a producer this build does not know.");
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
}
