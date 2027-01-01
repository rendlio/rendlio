using Rendlio.Ir;

namespace Rendlio.Charts;

/// <summary>
/// One chart laid out in <em>sheet</em> points, ready to be emitted once per page that holds part of
/// its frame.
/// </summary>
/// <remarks>
/// <para>
/// <b>Plan once, paint per page.</b> Everything that does not depend on the page — the scales, the
/// geometry, the shaped text, and every report occurrence the decision to draw them owed (FS-00 §3
/// R2) — was settled by <see cref="ChartRenderer.Plan"/>. <see cref="Paint"/> is pure: it applies
/// one page's transform to a list of ops that is already complete, and running it twice with the
/// same arguments produces the same ops.
/// </para>
/// <para>
/// <b>The clip inside is the plot's, not the page's.</b> §4 step 7 wraps the series geometry in
/// <c>save</c> / <c>clipRect(rect_plot)</c> / <c>restore</c>, and that pair is in this list, in
/// sheet space, like every other op. The page's own clip is the host's — <c>DrawingLayer</c> emits
/// <c>save</c> / <c>clipRect</c> / <c>restore</c> around whatever <see cref="Paint"/> returns — so
/// the two nest the way FS-08 §4 requires and neither knows about the other.
/// </para>
/// </remarks>
public sealed class ChartPlan
{
    private readonly IReadOnlyList<IrOp> _sheetOps;
    private readonly IReadOnlyDictionary<IrOp, FillDrawing>? _fills;

    /// <summary>Creates a plan over ops already in sheet points.</summary>
    /// <param name="sheetOps">The ops, in paint order.</param>
    /// <param name="fills">
    /// What stands on the page in the place of some of them: a gradient, a pattern or a picture (FS-05 §7.1).
    /// By the op itself and not by its value, which two bars may share.
    /// </param>
    internal ChartPlan(IReadOnlyList<IrOp> sheetOps, IReadOnlyDictionary<IrOp, FillDrawing>? fills = null)
    {
        _fills = fills is { Count: > 0 } ? fills : null;
        _sheetOps = sheetOps.All(op => Alpha(op) == Opaque || Dressed(op) is not null) ? sheetOps : Isolated(sheetOps);
    }

    private FillDrawing? Dressed(IrOp op) => _fills?.GetValueOrDefault(op);

    private const byte Opaque = 0xFF;

    /// <summary>
    /// The ops with every translucent one in a <c>save</c>/<c>restore</c> of its own — FS-07 §4 gives the
    /// opacity back no other way — and without those that nothing would be seen of.
    /// </summary>
    private List<IrOp> Isolated(IReadOnlyList<IrOp> ops)
    {
        var isolated = new List<IrOp>(ops.Count + 2);
        foreach (IrOp op in ops)
        {
            switch (Dressed(op) is null ? Alpha(op) : Opaque)
            {
                case Opaque:
                    isolated.Add(op);
                    break;
                case 0:
                    break;
                default:
                    isolated.Add(new IrSaveOp());
                    isolated.Add(op);
                    isolated.Add(new IrRestoreOp());
                    break;
            }
        }

        return isolated;
    }

    /// <summary>How much of what an op paints is there: its colour's alpha.</summary>
    private static byte Alpha(IrOp op) => (byte)(op switch
    {
        IrFillRectOp fill => fill.Rgba,
        IrFillPathOp fill => fill.Rgba,
        IrStrokePathOp stroke => stroke.Rgba,
        IrLineOp line => line.Rgba,
        IrTextOp text => text.Rgba,
        _ => Opaque,
    });

    /// <summary>How many ops this plan paints, before any page transform.</summary>
    /// <remarks>
    /// Published so a caller can tell a plan that draws nothing from one that draws — the difference
    /// between "this chart was rendered and is off every page" and "this chart rendered nothing".
    /// </remarks>
    public int OpCount => _sheetOps.Count;

    /// <summary>This chart's ops for one page, with every coordinate already in page points.</summary>
    /// <param name="transform">Sheet points → this page's points (FS-03 §5.3).</param>
    /// <param name="clip">
    /// The page rectangle the host will clip the result to. A clip with no area holds no part of the frame; and a text
    /// that lies outside it is not there, because it would be found, and read out, on a page that does not show it. The
    /// grid a pattern's dots lie on begins with it, which is the sheet's part of the page (FS-05 §7.1).
    /// </param>
    /// <returns>The ops, in paint order; empty when this page draws nothing of the chart.</returns>
    public IReadOnlyList<IrOp> Paint(ChartFrameTransform transform, IrRect clip)
    {
        if (_sheetOps.Count == 0 || clip.W <= 0.0 || clip.H <= 0.0)
        {
            return [];
        }

        var ops = new List<IrOp>(_sheetOps.Count);
        foreach (IrOp op in _sheetOps)
        {
            IrOp placed = Place(op, transform);
            if (Dressed(op) is { } fill)
            {
                fill.Paint(placed, transform, clip, ops);
            }
            else if (placed is not IrTextOp text || Shows(text, clip))
            {
                ops.Add(placed);
            }
        }

        return ops;
    }

    /// <summary>Whether any of a text can be seen inside a rectangle, with a letter's room to spare on every side.</summary>
    private static bool Shows(IrTextOp text, IrRect clip)
    {
        double room = text.SizePt;
        double width = text.Glyphs.Sum(static glyph => glyph.AdvPt);
        return text.XPt - room < clip.X + clip.W
            && text.XPt + width + room > clip.X
            && text.YBaselinePt - (2.0 * room) < clip.Y + clip.H
            && text.YBaselinePt + room > clip.Y;
    }

    /// <summary>
    /// One op from sheet points to page points — the arithmetic <c>PageContent.Place</c> applies to
    /// a cell's ops, over the op kinds §3–§10 produce.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The plan holds an op kind this renderer does not emit. Thrown rather than passed through: an
    /// op that reached the page unprojected would be drawn at sheet coordinates, which on a scaled
    /// page is a chart in the wrong place and at the wrong size, and silently so.
    /// </exception>
    private static IrOp Place(IrOp op, ChartFrameTransform transform) => op switch
    {
        IrSaveOp or IrRestoreOp => op,

        IrClipRectOp rect => rect with { Rect = transform.Map(rect.Rect) },

        IrFillRectOp rect => rect with { Rect = transform.Map(rect.Rect) },

        IrLineOp line => line with
        {
            X1 = transform.MapX(line.X1),
            Y1 = transform.MapY(line.Y1),
            X2 = transform.MapX(line.X2),
            Y2 = transform.MapY(line.Y2),
            WidthPt = transform.Scaled(line.WidthPt),
            Dash = Scale(line.Dash, transform),
        },

        IrFillPathOp path => path with { Path = Place(path.Path, transform) },

        IrStrokePathOp path => path with
        {
            Path = Place(path.Path, transform),
            WidthPt = transform.Scaled(path.WidthPt),
            Dash = Scale(path.Dash, transform),
        },

        IrTextOp text => Place(text, transform),

        _ => throw new InvalidOperationException(
            $"FS-05 §3–§10 emit fills, lines, paths and text; {op.Op} is none of them."),
    };

    /// <summary>One path's segments, every coordinate mapped.</summary>
    /// <remarks>
    /// Every argument of every segment FS-05 emits is a coordinate pair in order — <c>M</c>,
    /// <c>L</c> and <c>C</c> all are, and <c>Z</c> takes none — so the mapping alternates x and y
    /// across the whole argument list. A segment kind whose arguments were not pairs (an arc's
    /// radii, say) would need its own arm; FS-08 §3's path grammar has none, and §3.3's arcs are
    /// cubic Béziers for exactly that reason.
    /// </remarks>
    private static IrPathSeg[] Place(
        IReadOnlyList<IrPathSeg> path,
        ChartFrameTransform transform)
    {
        var mapped = new IrPathSeg[path.Count];
        for (int index = 0; index < path.Count; index++)
        {
            IrPathSeg segment = path[index];
            double[] args = new double[segment.Args.Length];
            for (int arg = 0; arg < args.Length; arg++)
            {
                args[arg] = (arg % 2) == 0
                    ? transform.MapX(segment.Args[arg])
                    : transform.MapY(segment.Args[arg]);
            }

            mapped[index] = new IrPathSeg(segment.Cmd, args);
        }

        return mapped;
    }

    /// <summary>One <c>text</c> op at the page: origin on the position, scale on every length.</summary>
    private static IrTextOp Place(IrTextOp op, ChartFrameTransform transform)
    {
        IReadOnlyList<IrGlyph> glyphs = op.Glyphs;
        if (transform.Scale != 1.0)
        {
            var scaled = new IrGlyph[glyphs.Count];
            for (int index = 0; index < scaled.Length; index++)
            {
                IrGlyph glyph = glyphs[index];
                scaled[index] = new IrGlyph(
                    glyph.Gid,
                    transform.Scaled(glyph.AdvPt),
                    transform.Scaled(glyph.DxPt),
                    transform.Scaled(glyph.DyPt));
            }

            glyphs = scaled;
        }

        return op with
        {
            SizePt = transform.Scaled(op.SizePt),
            XPt = transform.MapX(op.XPt),
            YBaselinePt = transform.MapY(op.YBaselinePt),
            Glyphs = glyphs,
        };
    }

    /// <summary>A dash pattern is a list of lengths, so it scales and does not translate.</summary>
    private static double[]? Scale(
        IReadOnlyList<double>? dash,
        ChartFrameTransform transform)
    {
        if (dash is null)
        {
            return null;
        }

        double[] scaled = new double[dash.Count];
        for (int index = 0; index < scaled.Length; index++)
        {
            scaled[index] = transform.Scaled(dash[index]);
        }

        return scaled;
    }
}
