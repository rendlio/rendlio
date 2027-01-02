using System.Collections.Immutable;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// One <c>a:headEnd</c> or <c>a:tailEnd</c> as FS-19 §5 states it: a type and the two independent
/// sizes §5.2 multiplies the drawn line width by.
/// </summary>
/// <param name="Type">The <c>@type</c>, mapped onto §5.3's outline table.</param>
/// <param name="Width">The <c>@w</c>, §5.2's <c>k(@w)</c>.</param>
/// <param name="Length">The <c>@len</c>, §5.2's <c>k(@len)</c>.</param>
/// <remarks>
/// The two are carried rather than folded into a length, because §5.2 sizes a head from the
/// <em>drawn</em> width — <c>base(w) = max(w, 2 pt)</c> — and the drawn width is the sheet width
/// times the page's scale factor (§5 rule 3). A clamp is not linear, so a head sized once in sheet
/// points and then scaled would be the wrong size on every page whose scale is not 1. The head is
/// therefore built at emission, from this record and that page's width.
/// </remarks>
internal readonly record struct ShapeArrowhead(ArrowheadType Type, ArrowheadSize Width, ArrowheadSize Length);

/// <summary>
/// FS-19 §5's line as one stroke, in <b>sheet</b> points — the width and the dash pitch the page
/// scale is applied to at emission (§5 rule 3).
/// </summary>
/// <param name="Rgba">The stroke colour, resolved sRGB with its alpha (FS-00 §6).</param>
/// <param name="WidthPt">The width in sheet points: <c>@w / 12700</c>, or §5's default.</param>
/// <param name="DashPt">
/// §5.1's array in sheet points, or empty for a continuous stroke. Empty rather than
/// <see langword="null"/> so the record has one absent value; <see cref="IrStrokePathOp.Dash"/>
/// takes <see langword="null"/>, which is what an empty array becomes at emission (FS-08 §3.1
/// refuses an empty one).
/// </param>
/// <param name="Cap">§5's <c>@cap</c> mapping.</param>
/// <param name="Join">§5's <c>a:round</c> / <c>a:bevel</c> / <c>a:miter</c> mapping.</param>
/// <param name="Head">The <c>a:headEnd</c>, or <see langword="null"/> for none.</param>
/// <param name="Tail">The <c>a:tailEnd</c>, or <see langword="null"/> for none.</param>
internal sealed record ShapeStrokeStyle(
    uint Rgba,
    double WidthPt,
    ImmutableArray<double> DashPt,
    IrLineCap Cap,
    IrLineJoin Join,
    ShapeArrowhead? Head,
    ShapeArrowhead? Tail)
{
    /// <summary>§5's <c>@cmpd</c>: the strips the line has side by side, or none for a single line.</summary>
    internal ImmutableArray<StrokeBand> Bands { get; init; } = [];
}

/// <summary>One thing a frame paints, laid out in sheet points and emitted once per page.</summary>
/// <remarks>
/// <b>Sheet space, exactly as <see cref="ChartFramePlanRequest.SheetRect"/> is.</b> A frame
/// straddling a page break is emitted on every page it reaches (FS-19 §10.1) and each page has its
/// own origin and scale; laying out in page points would mean laying the frame out once per page,
/// at which point two pages could disagree about what the shape is.
/// </remarks>
internal abstract record ShapePaintOp
{
    private protected ShapePaintOp()
    {
    }

    /// <summary>Whether it is letters: a page is given those that it shows, and not all of them.</summary>
    internal bool OfLetters { get; init; }
}

/// <summary>One <c>a:path</c>'s contribution to FS-19 §4's fill.</summary>
/// <param name="Segments">The subpath, in sheet points.</param>
/// <param name="Rgba">The fill colour, after §2.1's shading mode and §4's own table.</param>
/// <remarks>
/// One op per <c>a:path</c> and not one per frame — FS-19 <b>OPEN-32</b>: a single path's
/// <c>M</c>-delimited runs have to reach the nonzero rule in one operation, which is what punches
/// <c>donut</c>'s hole, and two paths with different <c>@fill</c> shading modes are two colours.
/// </remarks>
internal sealed record ShapeFillOp(ImmutableArray<IrPathSeg> Segments, uint Rgba) : ShapePaintOp;

/// <summary>One <c>a:path</c>'s contribution to FS-19 §5's stroke.</summary>
/// <param name="Segments">The subpath, in sheet points.</param>
/// <param name="Style">The stroke, in sheet points.</param>
/// <param name="Ends">
/// Whether this subpath is the one §5.2's line ends sit on. False on every subpath of a shape whose
/// outline has more than one stroked open run (FS-19 <b>OPEN-36</b>), and on a closed run, which
/// has no end for a head to sit on.
/// </param>
internal sealed record ShapeStrokeOp(
    ImmutableArray<IrPathSeg> Segments,
    ShapeStrokeStyle Style,
    bool Ends) : ShapePaintOp;

/// <summary>One shape's text body (FS-19 §7), laid out in sheet points.</summary>
/// <param name="Ops">
/// The body's <c>text</c> ops and FS-06 §8 rule <c>fillRect</c>s, in paint order — <see cref="ShapeTextResult.Ops"/>.
/// </param>
/// <param name="Clip">§7.4's clip, or <see langword="null"/> where the body is not clipped.</param>
/// <remarks>
/// <b>After the shape's own fill and line</b>, because the body is drawn on the shape: the rig printed
/// a run "black over a navy fill" (FS-19 §7.3, record §3.7), which is ink a fill painted afterwards
/// would have covered.
/// </remarks>
internal sealed record ShapeTextOp(IReadOnlyList<IrOp> Ops, ShapeTextClip? Clip) : ShapePaintOp
{
    /// <summary>The body where it is turned, in the place of the ops (§7.5), or <see langword="null"/>.</summary>
    internal TurnedText? Turned { get; init; }

    /// <summary>What its letters draw as outlines, beneath the ops and inside the same clip (§7.7).</summary>
    internal ImmutableArray<ShapePaintOp> Letters { get; init; } = [];

    /// <summary>What a part of a page is given of the body, in the body's own points: a level one whole, of a turned one what the part shows.</summary>
    /// <param name="page">The body's points → the page's points.</param>
    /// <param name="region">The part, in the page's points.</param>
    internal IReadOnlyList<IrOp> On(FrameTransform page, IrRect region) => Turned?.On(page, region) ?? Ops;
}

/// <summary>
/// A picture or a chart standing in the group, between the shapes it was written between (FS-19 §9.2).
/// </summary>
/// <param name="Picture">Its own arm's plan, in sheet points like everything else here.</param>
/// <param name="Box">The rectangle it covers, in sheet points.</param>
internal sealed record ShapePictureOp(IChartFramePlan Picture, IrRect Box) : ShapePaintOp
{
    /// <summary>
    /// What an effect sees in its place: where it has ink. Null for what has no effect of its own.
    /// </summary>
    internal ShapePaintOp? Ink { get; init; }
}

/// <summary>
/// FS-19 §10.1's half of one drawn frame: what it paints, in sheet points, emitted once per page
/// that holds part of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>It implements <see cref="IChartFramePlan"/>, which is the layer's plan contract rather than
/// a chart one.</b> <see cref="DrawingLayer"/> holds one plan per drawn frame and asks each of them
/// for one page's ops; the interface states exactly that and nothing about charts, so RE-1245's
/// shape, connector and group arms plan through it rather than through a second copy of it. What is
/// chart-specific is <see cref="IChartFramePainter"/> — the seam a module <em>above</em> this one
/// implements — and this front needs none, because FS-19 is this module's own.
/// </para>
/// <para>
/// <b>Every report entry this frame owes was written when the plan was made</b> (FS-00 §3 R2), so
/// this method records nothing: it runs once per page and a frame straddling a break would
/// otherwise be counted twice.
/// </para>
/// </remarks>
internal sealed class ShapeFramePlan : IChartFramePlan
{
    private readonly ImmutableArray<ShapePaintOp> _ops;

    internal ShapeFramePlan(ImmutableArray<ShapePaintOp> ops, int outlinedRuns = 0)
    {
        _ops = ops;
        OutlinedRuns = outlinedRuns;
    }

    /// <summary>
    /// The ops, in paint order — per shape its fill, its line and then its text body, shapes in
    /// document order.
    /// </summary>
    internal ImmutableArray<ShapePaintOp> Ops => _ops;

    /// <summary>
    /// How many of this frame's text runs FS-19 §7.5 emitted as outlines — the frame's share of the
    /// sheet's W4208 <c>{count}</c>, which <see cref="DrawingLayer"/> sums once per sheet.
    /// </summary>
    /// <remarks>
    /// A property of the plan and not of a page, which is the cadence W4208's row takes from FS-03
    /// §8.6's W3017 paragraph: a frame straddling a break is painted on two pages and its runs are
    /// counted once.
    /// </remarks>
    internal int OutlinedRuns { get; }

    /// <summary>
    /// The rectangle this frame's ink reaches, in sheet points: its outlines with half the width of
    /// their lines, its text and its pictures, or <see langword="null"/> where that has no extent.
    /// </summary>
    /// <remarks>
    /// It says which pages hold a part of the frame (FS-19 §10.1). Excel prints a line, a turned corner
    /// or a text that leaves the frame's rectangle on the page it runs onto, and a line without height
    /// has nothing but this.
    /// </remarks>
    internal IrRect? Ink => _ink ??= InkOf(_ops);

    private IrRect? _ink;

    /// <summary>The rectangle the ink of some ops reaches (<see cref="Ink"/>).</summary>
    /// <param name="ops">The ops.</param>
    /// <returns>The rectangle, or null where they have none.</returns>
    internal static IrRect? InkOf(IReadOnlyList<ShapePaintOp> ops)
    {
        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;

        void Add(IrRect rect, double by = 0.0)
        {
            left = Math.Min(left, rect.X - by);
            top = Math.Min(top, rect.Y - by);
            right = Math.Max(right, rect.X + rect.W + by);
            bottom = Math.Max(bottom, rect.Y + rect.H + by);
        }

        foreach (ShapePaintOp op in ops)
        {
            switch (op)
            {
                case ShapeFillOp fill when PathBounds.TryMeasure(fill.Segments, out IrRect filled):
                    Add(filled);
                    break;

                case ShapeStrokeOp stroke when PathBounds.TryMeasure(stroke.Segments, out IrRect line):
                    // §5.2's largest head is five widths long and as broad, and half of it lies beyond
                    // the end it sits on.
                    Add(line, stroke.Ends && (stroke.Style.Head ?? stroke.Style.Tail) is not null
                        ? 2.5 * ArrowheadGeometry.BasePt(stroke.Style.WidthPt)
                        : stroke.Style.WidthPt / 2.0);
                    break;

                case ShapeTextOp text:
                    foreach (IrOp drawn in text.Ops)
                    {
                        if (!IsUnseen(drawn) && Bounds(drawn) is IrRect glyphs && Within(glyphs, text.Clip) is IrRect seen)
                        {
                            Add(seen);
                        }
                    }

                    foreach (IrRect turned in text.Turned?.Ink ?? [])
                    {
                        if (Within(turned, text.Clip) is IrRect inked)
                        {
                            Add(inked);
                        }
                    }

                    if (InkOf(text.Letters) is IrRect outlines && Within(outlines, text.Clip) is IrRect shown)
                    {
                        Add(shown);
                    }

                    break;

                case ShapePictureOp picture:
                    Add(picture.Box);
                    break;

                case ShapeSampledOp { Line: { } line } when InkOf([line]) is { } along:
                    Add(along);
                    break;

                case ShapeSampledOp { Line: null } sampled when PathBounds.TryMeasure(sampled.Cut, out IrRect cut):
                    Add(cut);
                    break;

                default:
                    break;
            }
        }

        return right > left && bottom > top ? new IrRect(left, top, right - left, bottom - top) : null;
    }

    /// <summary>What a text's clip leaves of one of its boxes, on the axes that it binds.</summary>
    internal static IrRect? Within(IrRect box, ShapeTextClip? clip)
    {
        double left = clip is { Horizontal: true } l ? Math.Max(box.X, l.Rect.X) : box.X;
        double right = clip is { Horizontal: true } r ? Math.Min(box.X + box.W, r.Rect.X + r.Rect.W) : box.X + box.W;
        double top = clip is { Vertical: true } t ? Math.Max(box.Y, t.Rect.Y) : box.Y;
        double bottom = clip is { Vertical: true } b ? Math.Min(box.Y + box.H, b.Rect.Y + b.Rect.H) : box.Y + box.H;
        return right > left && bottom > top ? new IrRect(left, top, right - left, bottom - top) : null;
    }

    /// <summary>Whether a text's clip takes something of a box away that a page could show.</summary>
    /// <param name="box">The box.</param>
    /// <param name="clip">The clip, or null.</param>
    internal static bool IsCut(IrRect box, ShapeTextClip? clip) =>
        Within(box, clip) is not { } left || left.W < box.W - SeenPt || left.H < box.H - SeenPt;

    /// <summary>Whether an op is a text that is there to be found, and drawn as outlines beside it.</summary>
    private static bool IsUnseen(IrOp op) => op is IrTextOp text && (text.Rgba & 0xFFu) == 0;

    private static IrRect? Bounds(IrOp op) => op switch
    {
        // The size above the baseline and a third of it below: every face's letters are inside that.
        IrTextOp text => new IrRect(
            text.XPt,
            text.YBaselinePt - text.SizePt,
            text.Glyphs.Sum(static glyph => glyph.AdvPt),
            text.SizePt * 4.0 / 3.0),
        IrFillRectOp rect => rect.Rect,
        IrFillPathOp path => PathBounds.TryMeasure([.. path.Path], out IrRect bounds) ? bounds : null,
        _ => null,
    };

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
    {
        if (_ops.IsDefaultOrEmpty)
        {
            return [];
        }

        List<IrOp> emitted = [];
        foreach (ShapePaintOp op in _ops)
        {
            Paint(emitted, op.OfLetters ? OnPage([op], transform, clip) : [op], transform, clip);
        }

        return emitted;
    }

    private static void Paint(List<IrOp> emitted, ImmutableArray<ShapePaintOp> ops, FrameTransform transform, IrRect clip)
    {
        foreach (ShapePaintOp op in ops)
        {
            switch (op)
            {
                case ShapeFillOp fill:
                    emitted.Add(new IrFillPathOp(
                        [.. Map(fill.Segments, transform)],
                        fill.Rgba,
                        ShapeOutline.FillRule));
                    break;

                case ShapeStrokeOp stroke:
                    Stroke(emitted, stroke, transform, clip);
                    break;

                case ShapeTextOp text:
                    Text(emitted, Reaches(text, transform, clip) ? text : text with { Ops = [] }, transform, clip);
                    break;

                case ShapePictureOp picture:
                    emitted.AddRange(picture.Picture.Paint(transform, clip));
                    break;

                default:
                    break;
            }
        }
    }

    /// <summary>
    /// Whether a body has a line on a part of a page. Measured (FS-19 §10.1): a shape that a page break cuts has its
    /// text on the pages that its letters reach or nearly reach, and not on the others; one that cuts its text at its frame has
    /// it only where the frame itself reaches. Behind the clip nobody would see it there, and a search would find it all the
    /// same. No search finds a turned text, which is outlines: each page has those of its letters that it shows.
    /// </summary>
    private static bool Reaches(ShapeTextOp text, FrameTransform transform, IrRect region)
    {
        foreach (IrOp op in text.Ops)
        {
            if (op is IrFillRectOp)
            {
                // The rule under a run or through it.
                continue;
            }

            if (op is not IrTextOp run || Bounds(op) is not { } line)
            {
                return true;
            }

            double beside = HalfLine * run.SizePt;
            IrRect near = new(
                line.X - beside,
                run.YBaselinePt - (TallestLetter * run.SizePt),
                line.W + (2.0 * beside),
                (TallestLetter + Descent + HalfLine) * run.SizePt);
            if (Within(near, text.Clip) is { } seen
                && transform.Map(seen) is var at
                && at.X < region.X + region.W + RightEdgePt && region.X < at.X + at.W
                && at.Y < region.Y + region.H && region.Y < at.Y + at.H)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// How far beside a page, or above it, a text may end and still be written on it, as a share of the size. Measured
    /// with five faces at eight sizes: half the height of its line, which is 0.57 to 0.61 of the size.
    /// </summary>
    private const double HalfLine = 0.59;

    /// <summary>How much farther than that on the right of the page, in points: measured 0.8 to 1.1.</summary>
    private const double RightEdgePt = 1.0;

    /// <summary>How far a line reaches under its baseline, as a share of the size.</summary>
    private const double Descent = 0.25;

    /// <summary>How far a letter with a mark on its mark stands over the line, as a share of the size.</summary>
    private const double TallestLetter = 1.25;

    /// <summary>
    /// One text body on one page: every op through FS-03 §5.3's scale by the method cell text takes
    /// it through, inside §7.4's clip where the body asks for one.
    /// </summary>
    /// <param name="emitted">The page's ops so far.</param>
    /// <param name="text">The body.</param>
    /// <param name="transform">Sheet points → this page's points.</param>
    /// <param name="region">The clip layer 7 already opened for this region of the page.</param>
    /// <remarks>
    /// <para>
    /// <b><see cref="PageContent.Place(IrOp, double, double, double)"/>, and no second scaling
    /// rule.</b> <see cref="FrameTransform"/> is <c>origin + scale × coordinate</c>, which is that
    /// method's arithmetic exactly, so handing it the transform's origin and scale puts a shape's text
    /// on the page as a cell's is put there — glyph advances, font size and baseline alike.
    /// </para>
    /// <para>
    /// <b>One axis or both.</b> §7.4's <c>@vertOverflow</c> and <c>@horzOverflow</c> each cut
    /// on an axis of their own, so a body asking for one leaves the other as the
    /// region's own clip already has it — which is that axis unclipped by the body, since a nested
    /// <c>clipRect</c> only ever intersects. A body with nothing to draw opens no clip.
    /// </para>
    /// </remarks>
    private static void Text(List<IrOp> emitted, ShapeTextOp text, FrameTransform transform, IrRect region)
    {
        IReadOnlyList<IrOp> ops = text.On(transform, region);
        if (ops.Count == 0 && text.Letters.IsEmpty)
        {
            return;
        }

        if (text.Clip is ShapeTextClip clip)
        {
            IrRect body = transform.Map(clip.Rect);
            emitted.Add(new IrSaveOp());
            emitted.Add(new IrClipRectOp(new IrRect(
                clip.Horizontal ? body.X : region.X,
                clip.Vertical ? body.Y : region.Y,
                clip.Horizontal ? body.W : region.W,
                clip.Vertical ? body.H : region.H)));
        }

        Paint(emitted, OnPage(text.Letters, transform, region), transform, region);
        foreach (IrOp op in ops)
        {
            // A page ends with the line that its foot cuts; those behind it are the next page's (§10.1).
            IrOp placed = PageContent.Place(op, transform.OriginXPt, transform.OriginYPt, transform.Scale);
            if (placed is not IrTextOp run || run.YBaselinePt - (TallestLetter * run.SizePt) < region.Y + region.H)
            {
                emitted.Add(placed);
            }
        }

        if (text.Clip is not null)
        {
            emitted.Add(new IrRestoreOp());
        }
    }

    /// <summary>How far a pointed corner of a line stands out, in its widths: ten half ones at the most.</summary>
    internal const double PointReach = 5.0;

    /// <summary>How much of an outline a page has to show to be given it, in points: nobody sees less, and two sums may differ by it.</summary>
    private const double SeenPt = 0.001;

    /// <summary>
    /// Whether a part of a page shows something of a box. Of one that stays clear of it, or only touches it, it does not.
    /// </summary>
    /// <param name="box">The box, in sheet points.</param>
    /// <param name="transform">Sheet points → the page's points.</param>
    /// <param name="region">The part, in the page's points.</param>
    internal static bool IsShown(IrRect box, FrameTransform transform, IrRect region) =>
        transform.Map(box) is var at
        && at.X + SeenPt < region.X + region.W && region.X + SeenPt < at.X + at.W
        && at.Y + SeenPt < region.Y + region.H && region.Y + SeenPt < at.Y + at.H;

    /// <summary>
    /// The letters that a page shows: the outlines of a word across twenty pages are long, and most of those pages show one letter
    /// or none. An outline that stays clear of the page, or only touches it, covers nothing there under either fill rule.
    /// </summary>
    private static ImmutableArray<ShapePaintOp> OnPage(ImmutableArray<ShapePaintOp> letters, FrameTransform transform, IrRect region)
    {
        ImmutableArray<ShapePaintOp>.Builder shown = ImmutableArray.CreateBuilder<ShapePaintOp>(letters.Length);
        foreach (ShapePaintOp op in letters)
        {
            switch (op)
            {
                case ShapeFillOp fill when Near(fill.Segments, 0.0) is var segments:
                    if (!segments.IsEmpty)
                    {
                        shown.Add(fill with { Segments = segments });
                    }

                    break;

                case ShapeStrokeOp stroke when Near(stroke.Segments, PointReach * stroke.Style.WidthPt) is var segments:
                    if (!segments.IsEmpty)
                    {
                        shown.Add(stroke with { Segments = segments });
                    }

                    break;

                default:
                    shown.Add(op);
                    break;
            }
        }

        return shown.ToImmutable();

        ImmutableArray<IrPathSeg> Near(ImmutableArray<IrPathSeg> path, double by)
        {
            ImmutableArray<IrPathSeg>.Builder near = ImmutableArray.CreateBuilder<IrPathSeg>();
            for (int from = 0, next; from < path.Length; from = next)
            {
                next = from + 1;
                while (next < path.Length && path[next].Cmd != 'M')
                {
                    next++;
                }

                ImmutableArray<IrPathSeg> run = path[from..next];
                if (!PathBounds.TryMeasure(run, out IrRect bounds)
                    || IsShown(new IrRect(bounds.X - by, bounds.Y - by, bounds.W + (2.0 * by), bounds.H + (2.0 * by)), transform, region))
                {
                    near.AddRange(run);
                }
            }

            return near.Count == path.Length ? path : near.ToImmutable();
        }
    }

    /// <summary>One sheet-space subpath as a page-space one.</summary>
    private static ImmutableArray<IrPathSeg> Map(ImmutableArray<IrPathSeg> segments, FrameTransform transform) =>
        PathTransform.Apply(
            segments,
            new ShapeTransform(transform.Scale, 0.0, 0.0, transform.Scale, transform.OriginXPt, transform.OriginYPt));

    /// <summary>What one stroked subpath draws, in the points it is given in.</summary>
    /// <param name="stroke">The subpath.</param>
    /// <returns>Its shaft and its line ends.</returns>
    internal static List<IrOp> Drawn(ShapeStrokeOp stroke)
    {
        List<IrOp> drawn = [];
        Stroke(drawn, stroke, new FrameTransform(0.0, 0.0, 1.0), region: null);
        return drawn;
    }

    /// <summary>
    /// One stroked subpath on one page: FS-19 §5's stroke at the drawn width, with §5.2's line ends
    /// built at that width and the shaft stopped where each head begins.
    /// </summary>
    private static void Stroke(List<IrOp> emitted, ShapeStrokeOp op, FrameTransform transform, IrRect? region)
    {
        ImmutableArray<IrPathSeg> path = Map(op.Segments, transform);
        double widthPt = transform.Scaled(op.Style.WidthPt);

        // §5.2 is stated over the DRAWN width — base(w) = max(w, 2 pt) — so the heads are built
        // here, on the page's own width, and not once in sheet space. `ArrowheadGeometry.Build`
        // returns no head for a width that paints nothing, which is the same guard from the other
        // side.
        List<IrOp>? heads = null;
        if (op.Ends)
        {
            path = WithHead(op.Style.Head, path, atStart: true, widthPt, op.Style, ref heads);
            path = WithHead(op.Style.Tail, path, atStart: false, widthPt, op.Style, ref heads);
        }

        var shaft = new IrStrokePathOp(
            op.Style.DashPt is { IsDefaultOrEmpty: false } && op.Style.Bands.IsEmpty ? [.. FromBelow(path)] : [.. path],
            op.Style.Rgba,
            widthPt,
            Dash(op.Style.DashPt, transform),
            op.Style.Cap,
            op.Style.Join);
        if (op.Style.Bands.IsEmpty)
        {
            emitted.Add(shaft);
        }
        else if (StrokeOutline.Strips(shaft, op.Style.Bands, region) is { IsEmpty: false } strips)
        {
            emitted.Add(new IrFillPathOp([.. strips], op.Style.Rgba, ShapeOutline.FillRule));
        }

        // After the shaft, so a filled head covers the stroke's own end rather than being covered
        // by it — §5.2's insets leave the two overlapping by design ("no cap shows behind the head").
        if (heads is not null)
        {
            emitted.AddRange(heads);
        }
    }

    /// <summary>
    /// An upright rectangle as Excel's page has it: from its lower left corner along its bottom (measured). It shows in
    /// where the dashes of the line fall, and nowhere else. Any other path is left as it is.
    /// </summary>
    private static ImmutableArray<IrPathSeg> FromBelow(ImmutableArray<IrPathSeg> path)
    {
        if (path is not [{ Cmd: 'M' } one, { Cmd: 'L' } two, { Cmd: 'L' } three, { Cmd: 'L' } four, { Cmd: 'Z' } end]
            || !(Level(one, two) && Plumb(two, three) && Level(three, four) && Plumb(four, one)
                || (Plumb(one, two) && Level(two, three) && Plumb(three, four) && Level(four, one))))
        {
            return path;
        }

        double left = Math.Min(one.Args[0], three.Args[0]);
        double right = Math.Max(one.Args[0], three.Args[0]);
        double top = Math.Min(one.Args[1], three.Args[1]);
        double bottom = Math.Max(one.Args[1], three.Args[1]);
        return
        [
            new IrPathSeg('M', [left, bottom]),
            new IrPathSeg('L', [right, bottom]),
            new IrPathSeg('L', [right, top]),
            new IrPathSeg('L', [left, top]),
            end,
        ];

        static bool Level(IrPathSeg from, IrPathSeg to) => Math.Abs(from.Args[1] - to.Args[1]) < 1e-6;
        static bool Plumb(IrPathSeg from, IrPathSeg to) => Math.Abs(from.Args[0] - to.Args[0]) < 1e-6;
    }

    /// <summary>
    /// One end of one stroked subpath: the head's ops, and the shaft shortened by §5.2's inset.
    /// </summary>
    /// <returns>The path, with its terminal vertex pulled back where the head asks for one.</returns>
    private static ImmutableArray<IrPathSeg> WithHead(
        ShapeArrowhead? end,
        ImmutableArray<IrPathSeg> path,
        bool atStart,
        double widthPt,
        ShapeStrokeStyle style,
        ref List<IrOp>? heads)
    {
        if (end is not ShapeArrowhead head || head.Type == ArrowheadType.None)
        {
            return path;
        }

        Arrowhead built = ArrowheadGeometry.Build(head.Type, head.Width, head.Length, widthPt);
        if (built.Segments.IsDefaultOrEmpty
            || !ArrowheadGeometry.TryFrameFor(path, atStart, out ShapeTransform frame))
        {
            return path;
        }

        // §5.3: the head's own frame has its origin at the tip and +x pointing the way the head
        // points, and §5.2 says where that tip sits relative to the line end — at it for `triangle`
        // and `stealth`, `len/2` beyond it for the two heads it measures as centred on the end
        // point. The overhang is therefore a translation along the head's own +x, applied before
        // the frame places it, and not a second rotation.
        ImmutableArray<IrPathSeg> segments = PathTransform.Apply(
            Shifted(built.Segments, built.OverhangPt),
            frame);

        (heads ??= []).Add(built.Filled
            ? new IrFillPathOp([.. segments], style.Rgba, ShapeOutline.FillRule)
            : new IrStrokePathOp([.. segments], style.Rgba, widthPt, Dash: null, style.Cap, style.Join));

        // Rule 2's inset: the shaft stops where the head begins. The direction is the frame's own
        // first column, which is the unit tangent `TryFrameFor` read off the control polygon, so
        // nothing is differentiated a second time here.
        return built.InsetPt > 0.0 ? PulledBack(path, atStart, built.InsetPt, frame.A, frame.B) : path;
    }

    /// <summary>The head's outline moved along its own <c>+x</c> by <paramref name="byPt"/>.</summary>
    private static ImmutableArray<IrPathSeg> Shifted(ImmutableArray<IrPathSeg> segments, double byPt)
    {
        if (byPt == 0.0)
        {
            return segments;
        }

        ImmutableArray<IrPathSeg>.Builder shifted = ImmutableArray.CreateBuilder<IrPathSeg>(segments.Length);
        foreach (IrPathSeg segment in segments)
        {
            double[] args = [.. segment.Args];
            for (int a = 0; a + 1 < args.Length; a += 2)
            {
                args[a] += byPt;
            }

            shifted.Add(new IrPathSeg(segment.Cmd, args));
        }

        return shifted.MoveToImmutable();
    }

    /// <summary>
    /// The subpath with its first or last <em>anchor point</em> moved back along the tangent.
    /// </summary>
    /// <remarks>
    /// The anchor alone moves, and a curve's control points stay where the file put them: the
    /// alternative is re-parameterising the terminal Bézier, which is a different curve rather than
    /// a shorter one. On a straight connector — every connector preset but the curved family, and
    /// every <c>line</c> shape — the two are the same thing, and where they are not, W4207 already
    /// reports the end as approximated.
    /// </remarks>
    private static ImmutableArray<IrPathSeg> PulledBack(
        ImmutableArray<IrPathSeg> path,
        bool atStart,
        double byPt,
        double cos,
        double sin)
    {
        int at = atStart ? 0 : path.Length - 1;

        // A `Z` carries no coordinates, so a closed run's last segment is not the vertex to move.
        // `Ends` is false for a closed run, so this cannot be reached; it is tested rather than
        // asserted because the alternative is an index into an empty argument array.
        while (at >= 0 && at < path.Length && path[at].Args.Length < 2)
        {
            at += atStart ? 1 : -1;
        }

        if (at < 0 || at >= path.Length)
        {
            return path;
        }

        IrPathSeg terminal = path[at];
        double[] args = [.. terminal.Args];
        int point = atStart ? 0 : args.Length - 2;
        args[point] -= cos * byPt;
        args[point + 1] -= sin * byPt;

        return path.SetItem(at, new IrPathSeg(terminal.Cmd, args));
    }

    /// <summary>§5.1's array at the page's scale, or <see langword="null"/> for a continuous stroke.</summary>
    private static double[]? Dash(ImmutableArray<double> dashPt, FrameTransform transform)
    {
        if (dashPt.IsDefaultOrEmpty)
        {
            return null;
        }

        double[] scaled = new double[dashPt.Length];
        for (int i = 0; i < scaled.Length; i++)
        {
            scaled[i] = transform.Scaled(dashPt[i]);
        }

        return scaled;
    }
}
