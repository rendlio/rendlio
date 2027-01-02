using System.Collections.Immutable;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// A picture, a pattern or a gradient inside an outline or along it, before its pixels are made: what
/// <see cref="ShapeFramePainter"/> holds until the frame's effects have been put on it.
/// </summary>
/// <param name="Cut">The outline, in sheet points.</param>
/// <param name="Source">What it is painted with.</param>
/// <param name="Shade">The shading mode of the path (§2.1).</param>
internal sealed record ShapeSampledOp(
    ImmutableArray<IrPathSeg> Cut,
    InkSource Source,
    GeometryPathFill Shade = GeometryPathFill.Norm) : ShapePaintOp
{
    /// <summary>The line along the outline that is painted, or null for what the outline encloses.</summary>
    internal ShapeStrokeOp? Line { get; init; }
}

/// <content>
/// What the IR has no operator for: a picture in an outline (FS-19 §4.2, FS-03 §14.5), a pattern, some gradients
/// (§4) and the effects of §6. All are painted as pixels here and go to the page as an <c>image</c> op.
/// </content>
internal sealed partial class ShapeFramePainter
{
    /// <summary>The pixels on a point that Excel makes its sharp effects with: 200 to the inch.</summary>
    private const double SharpDensity = 200.0 / 72.0;

    /// <summary>The most pixels on a point a picture that is turned or cut gets: 240 to the inch.</summary>
    private const double PictureDensity = 240.0 / 72.0;

    /// <summary>The most pixels one picture is made with.</summary>
    private const long MostPicturePixels = 16_000_000;

    /// <summary>The most pixels a shadow or a glow is made with: neither has an edge to lose.</summary>
    private const long MostEffectPixels = 4_000_000;

    /// <summary>What a shadow's outline is spread by, as a share of <c>@blurRad</c> (§6, measured).</summary>
    private const double ShadowSpread = 1.0 / 3.0;

    /// <summary>How far a glow's outline stands out, and what it is spread by, as shares of <c>@rad</c>.</summary>
    private const double GlowReach = 0.47;

    /// <inheritdoc cref="GlowReach"/>
    private const double GlowSpread = 1.0 / 6.0;

    /// <summary>How far a soft edge moves the outline in, and what it is spread by, as shares of <c>@rad</c>.</summary>
    private const double SoftReach = 0.87;

    /// <inheritdoc cref="SoftReach"/>
    private const double SoftSpread = 1.0 / 3.1;

    /// <summary>The most outlines a shadow is drawn as itself for; one of more is made of pixels.</summary>
    private const int MostShadowPaths = 4;

    /// <summary>
    /// FS-03 §14.5 for one picture that is turned, cut, framed or has an effect: its fill, itself in its outline,
    /// its line around the outline, and §6's effects.
    /// </summary>
    /// <param name="frame">The picture, whose crop leaves a pixel.</param>
    /// <param name="box">Where it lies.</param>
    /// <param name="image">The raster it shows.</param>
    /// <param name="sources">Where payloads come from.</param>
    /// <param name="where">Its location.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>
    /// The plan, or null when nothing of it is drawn; whether the raster decodes, without which nothing is; whether
    /// a rule of FS-19 was met that is an approximation; and the name of an outline that could not be drawn, in whose
    /// place the picture has the rectangle of its box.
    /// </returns>
    internal static (ShapeFramePlan? Plan, bool Decodes, bool Approximated, string? Geometry) FramedPicture(
        DrawingFrame frame,
        PictureBox box,
        MediaImage image,
        PictureSources sources,
        ReportLocation where,
        ReportBuilder report)
    {
        var painter = new ShapeFramePainter(report, frame, where, text: null, sources);
        bool decodes = painter.Framed(frame.Constructs?.Look ?? new PictureLook(), box, image, out string? geometry);
        return (
            decodes && painter._ops.Count > 0 ? new ShapeFramePlan(painter._ops.ToImmutable()) : null,
            decodes,
            painter._status != FeatureStatus.Rendered,
            geometry);
    }

    private bool Framed(PictureLook look, PictureBox box, MediaImage image, out string? refusedGeometry)
    {
        IrRect own = box.Local;
        refusedGeometry = null;
        if (look.Geometry is null || !TryOutline(look.Geometry, own, out ImmutableArray<ShapeSubpath> local))
        {
            refusedGeometry = look.Geometry switch
            {
                ShapeGeometry.Preset preset => string.Concat("a:prstGeom (", preset.Name, ")"),
                null => null,
                _ => "a:custGeom",
            };
            local = [new ShapeSubpath(Rectangle(own), GeometryPathFill.Norm, Stroke: true)];
        }

        ImmutableArray<ShapeSubpath> placed = PathTransform.Apply(local, box.Place);
        Fills(placed, local, box.Place, look.Geometry ?? WholeFrame, look.Fill, inheritedFill: null, _where);

        PictureCrop? crop = PictureFramePainter.Cropped(_frame.Crop);
        PictureRecolour? recolour = _frame.Constructs?.Recolour;
        bool whole = look is { Geometry: null, Tile: null, FillRect: null } && box.Orientation is not null;
        if (whole)
        {
            if (PictureFramePainter.Lay(_frame, box, image, Pictures, _report) is not { } plan)
            {
                return false;
            }

            // Its own pixels, as they are in the file. A shadow and a glow need no more than where it has ink.
            ShapePaintOp ink = new ShapeFillOp(Rectangle(plan.SheetRect), Rgba.Black.Value);
            if (look.Effects is { SoftEdge: not null } or { Reflection: not null } or { Light: not null }
                || (look.Effects.HasDrawn && (image.HasAlpha || recolour is { Alpha: not null } or { Key: not null })))
            {
                if (Sampler(image, crop, recolour, tile: null, fillRect: null, own, box.Place) is not { } seen)
                {
                    return false;
                }

                ink = new ShapeSampledOp(placed[0].Segments, seen);
            }

            _ops.Add(new ShapePictureOp(plan, plan.SheetRect) { Ink = ink });
        }
        else if (PathBounds.TryMeasure(Filled(local), out IrRect bounds))
        {
            if (Sampler(image, crop, recolour, look.Tile, look.FillRect, bounds, box.Place) is not { } sampler)
            {
                return false;
            }

            Sampled(placed, sampler);
        }

        if (Stroke(look.Line is null ? null : look.Line with { Alignment = null }, look.Geometry, box.Place, _where) is { } stroke)
        {
            // Excel draws a picture's line outside of it: as far out as half its width, so that it covers nothing. Only
            // along a path that says it is not extruded, a crease or a pointer, and on a bevel the line lies as a shape's does.
            bool raised = look.Effects is { Light: not null, Depth.Bevel: not null };
            List<ImmutableArray<IrPathSeg>> around = Around(placed);
            (uint? rgba, InkSource? source) = LineInk(
                look.Line!.Fill, stroke, Around(local), around, box.Place, look.Geometry ?? WholeFrame, _where);
            foreach (ImmutableArray<IrPathSeg> segments in around)
            {
                Draw(Stripped(new ShapeStrokeOp(segments, stroke, Ends: false), Places(look.Effects, box.Place, own), _where), rgba, source);
            }

            List<ImmutableArray<IrPathSeg>> Around(ImmutableArray<ShapeSubpath> outline) =>
            [
                .. outline.Where(static subpath => subpath.Stroke)
                    .Select(subpath => subpath.Extruded && !raised ? Outset(subpath.Segments, stroke.WidthPt / 2.0) : subpath.Segments),
            ];
        }

        // An effect without a rule is one of W3023's names here, and no second warning.
        ShapeEffects effects = look.Effects with { HasOtherEffect = false, HasScene3D = false, HasShape3D = false };
        Looks(0, effects, EffectInks(effects, _ops.Count > 0, _where), box.Place, own, new FrameBody(placed, box.Turned, Filled: true));
        return true;
    }

    private bool TryOutline(ShapeGeometry geometry, IrRect box, out ImmutableArray<ShapeSubpath> subpaths)
    {
        subpaths = [];
        return geometry switch
        {
            ShapeGeometry.Preset preset =>
                ShapeOutline.TryBuildPreset(preset.Name, box.W, box.H, Adjusts(preset.Adjustments), out subpaths, out _),
            ShapeGeometry.Custom custom =>
                ShapeOutline.TryBuild(Definition(custom), box.W, box.H, Adjusts(custom.Adjustments), out subpaths, out _),
            _ => false,
        };
    }

    private PictureSources Pictures => _pictures
        ?? throw new InvalidOperationException("A frame that shows a picture was given no picture sources.");

    /// <summary>§4.2: a shape filled with a picture.</summary>
    /// <param name="blip">The fill.</param>
    /// <param name="ground">What it is laid over, or null where the outline has no extent.</param>
    /// <param name="placed">The outline in sheet points.</param>
    /// <param name="where">The location the shape's own entries are written at.</param>
    private void BlipFill(
        ShapeFill.Blip blip,
        FillGround? ground,
        ImmutableArray<ShapeSubpath> placed,
        ReportLocation where)
    {
        if (blip.ImagePartName is not { } part
            || !Pictures.Images.Media.TryGetValue(part, out MediaImage? image)
            || !ImageTable.IsRaster(image))
        {
            Missing();
            return;
        }

        PictureCrop? crop = PictureFramePainter.Cropped(blip.Crop);
        if ((crop is { } cut && !PictureWindow.LeavesAPixel(cut, image))
            || ground is not { } laid
            || !placed.Any(static subpath => subpath.Fill != GeometryPathFill.None))
        {
            return;
        }

        // A fill that says neither how to stretch nor how to tile is laid beside itself (measured).
        BlipTile? tile = blip.Mode == BlipFillMode.Stretch ? null : blip.Tile ?? new BlipTile();
        if (Sampler(image, crop, blip.Recolour, tile, blip.FillRect, laid.Bounds, laid.ToSheet) is not { } sampler)
        {
            Missing();
            return;
        }

        if (blip.HasOtherEffect)
        {
            Note(Rule.PictureEffect, FeatureStatus.Approximated);
        }

        if (blip.SvgPartName is not null)
        {
            _report.Warn(
                ParseWarnings.SvgConstructNotCarried,
                WarningSeverity.Info,
                [where.ObjectId ?? string.Empty, "a:blipFill", SvgPictureArm.FillReason],
                where);
            _report.Add(Features.F_IMG_Svg, FeatureStatus.Approximated, where, SvgPictureArm.ApproximatedDetail);
        }

        Sampled(placed, sampler);

        void Missing()
        {
            Note(Rule.PictureFill, FeatureStatus.Approximated);
            Warn(ShapeWarnings.PictureFillNotRendered, [], where);
        }
    }

    private void Sampled(ImmutableArray<ShapeSubpath> placed, InkSource source)
    {
        if (!source.IsDrawn)
        {
            return;
        }

        foreach (ShapeSubpath subpath in placed)
        {
            if (subpath.Fill != GeometryPathFill.None)
            {
                _ops.Add(new ShapeSampledOp(subpath.Segments, source, subpath.Fill));
            }
        }
    }

    /// <summary>A picture as it lies in the bounds of an outline: stretched over them, or tiled.</summary>
    /// <param name="image">The raster.</param>
    /// <param name="crop">Its crop, which leaves a pixel, or null.</param>
    /// <param name="recolour">What its blip's effects make of it, or null.</param>
    /// <param name="tile">How it is laid beside itself, or null for a picture stretched once.</param>
    /// <param name="fillRect">How far a stretched one stands in from each side, or null.</param>
    /// <param name="bounds">The bounds.</param>
    /// <param name="toSheet">What takes them to the sheet.</param>
    /// <returns>The picture, or null when the raster does not decode.</returns>
    private PictureSampler? Sampler(
        MediaImage image,
        PictureCrop? crop,
        PictureRecolour? recolour,
        BlipTile? tile,
        PictureCrop? fillRect,
        IrRect bounds,
        ShapeTransform toSheet)
    {
        IrRect spread = fillRect is { } insets
            ? new IrRect(
                bounds.X + (bounds.W * insets.Left / WholePercentage),
                bounds.Y + (bounds.H * insets.Top / WholePercentage),
                bounds.W * ((double)WholePercentage - insets.Left - insets.Right) / WholePercentage,
                bounds.H * ((double)WholePercentage - insets.Top - insets.Bottom) / WholePercentage)
            : bounds;
        var window = PictureWindow.Of(spread, crop, image);
        PictureSamples? pixels = Pictures.Images.Edits.Samples(
            image, window.Window, recolour, _frame.InBlackAndWhite, Pictures.Governor, out bool firstRefusal);
        if (firstRefusal)
        {
            PictureFramePainter.WarnRefused(image, _report);
        }

        if (pixels is null)
        {
            return null;
        }

        IrRect lies = window.Rect;
        PictureEdge edge = lies == bounds ? PictureEdge.Continued : PictureEdge.Paper;
        if (tile is not null)
        {
            (double dotsX, double dotsY) = RasterDensity.Of(image.Bytes.Span);

            // Measured: what a crop leaves is laid in the size of the whole picture.
            double width = image.Width * 72.0 / dotsX * tile.ScaleX / WholePercentage;
            double height = image.Height * 72.0 / dotsY * tile.ScaleY / WholePercentage;
            (double atX, double atY) = Anchor(bounds, tile.Alignment);
            (double onX, double onY) = Anchor(new IrRect(0.0, 0.0, width, height), tile.Alignment);
            lies = new IrRect(
                atX - onX + (tile.OffsetX / EmuPerPoint), atY - onY + (tile.OffsetY / EmuPerPoint), width, height);
            edge = PictureEdge.Repeated;
        }

        return new PictureSampler(
            pixels,
            edge,
            ShapeTransform.Compose(
                toSheet,
                new ShapeTransform(lies.W / pixels.Width, 0.0, 0.0, lies.H / pixels.Height, lies.X, lies.Y)));
    }

    /// <summary>100 % in thousandths of a percent.</summary>
    private const double WholePercentage = 100_000.0;

    private static (double X, double Y) Anchor(IrRect box, RectangleAlignment alignment) => (
        alignment switch
        {
            RectangleAlignment.TopLeft or RectangleAlignment.Left or RectangleAlignment.BottomLeft => box.X,
            RectangleAlignment.TopRight or RectangleAlignment.Right or RectangleAlignment.BottomRight => box.X + box.W,
            _ => box.X + (box.W / 2.0),
        },
        alignment switch
        {
            RectangleAlignment.TopLeft or RectangleAlignment.Top or RectangleAlignment.TopRight => box.Y,
            RectangleAlignment.BottomLeft or RectangleAlignment.Bottom or RectangleAlignment.BottomRight => box.Y + box.H,
            _ => box.Y + (box.H / 2.0),
        });

    private static ImmutableArray<IrPathSeg> Rectangle(IrRect rect) =>
    [
        new IrPathSeg('M', [rect.X, rect.Y]),
        new IrPathSeg('L', [rect.X + rect.W, rect.Y]),
        new IrPathSeg('L', [rect.X + rect.W, rect.Y + rect.H]),
        new IrPathSeg('L', [rect.X, rect.Y + rect.H]),
        new IrPathSeg('Z', []),
    ];

    /// <summary>
    /// A path moved out of what it encloses by a distance, its corners to a point. An open one encloses nothing: it
    /// goes around the way there and back (measured).
    /// </summary>
    private static ImmutableArray<IrPathSeg> Outset(ImmutableArray<IrPathSeg> path, double by)
    {
        List<(List<(double X, double Y)> Points, bool Closed)> runs =
        [
            .. StrokeOutline.Runs(path)
                .Select(static run => (Points: Apart(run.Points, run.Closed), run.Closed))
                .Where(static run => run.Points.Count > 1),
        ];
        if (runs.Count == 0)
        {
            return [];
        }

        // Which way round the largest run goes says which side of every one of them is the outer: a hole goes the
        // other way, and its outer side is the hole.
        double side = by * (runs.Select(static run => run.Closed ? PolygonClip.SignedArea(run.Points) : 0.0).MaxBy(Math.Abs) < 0.0
            ? -1.0
            : 1.0);
        ImmutableArray<IrPathSeg>.Builder outset = ImmutableArray.CreateBuilder<IrPathSeg>();
        foreach ((List<(double X, double Y)> points, bool closed) in runs)
        {
            List<(double X, double Y)> ring = closed ? points : [.. points, .. points.Skip(1).Take(points.Count - 2).Reverse()];
            char command = 'M';
            for (int at = 0; at < ring.Count; at++)
            {
                (double X, double Y) here = ring[at];
                (double X, double Y) came = Normal(ring[(at + ring.Count - 1) % ring.Count], here);
                (double X, double Y) goes = Normal(here, ring[(at + 1) % ring.Count]);
                double open = 1.0 + (came.X * goes.X) + (came.Y * goes.Y);
                if (open > LeastOpening)
                {
                    Add(here, came.X + goes.X, came.Y + goes.Y, side / open);
                }
                else
                {
                    Add(here, came.X, came.Y, side);
                    Add(here, goes.X, goes.Y, side);
                }
            }

            outset.Add(new IrPathSeg('Z', []));

            void Add((double X, double Y) here, double x, double y, double reach)
            {
                outset.Add(new IrPathSeg(command, [here.X + (x * reach), here.Y + (y * reach)]));
                command = 'L';
            }
        }

        return outset.ToImmutable();

        static (double X, double Y) Normal((double X, double Y) from, (double X, double Y) to)
        {
            double x = to.X - from.X;
            double y = to.Y - from.Y;
            double length = Math.Sqrt((x * x) + (y * y));
            return (y / length, -x / length);
        }

        // Two corners that are as good as one have a side between them whose direction says nothing.
        static List<(double X, double Y)> Apart(List<(double X, double Y)> points, bool closed)
        {
            List<(double X, double Y)> apart = [points[0]];
            foreach ((double X, double Y) point in points)
            {
                if (Far(point, apart[^1]))
                {
                    apart.Add(point);
                }
            }

            if (closed && apart.Count > 1 && !Far(apart[^1], apart[0]))
            {
                apart.RemoveAt(apart.Count - 1);
            }

            return apart;
        }

        static bool Far((double X, double Y) one, (double X, double Y) other) =>
            Math.Abs(one.X - other.X) + Math.Abs(one.Y - other.Y) > SamePlacePt;
    }

    /// <summary>
    /// The least 1 + cos of the turn at a corner whose line runs to a point: the point then lies fifty times as far
    /// out as the line does.
    /// </summary>
    private const double LeastOpening = 2.0 / (50.0 * 50.0);

    /// <summary>Two corners no farther apart than this are one, in points.</summary>
    private const double SamePlacePt = 0.01;

    /// <summary>The colours of a frame's effects, each null where there is no such effect or no such colour.</summary>
    private readonly record struct EffectInk(uint? Shadow, uint? Inner, uint? Glow);

    /// <summary>What the report owes for the effects of a frame, and their colours.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="inked">Whether the frame draws anything that could have them.</param>
    /// <param name="where">Its location.</param>
    private EffectInk EffectInks(ShapeEffects effects, bool inked, ReportLocation where)
    {
        if (effects.HasUndrawn)
        {
            Note(Rule.Effects, FeatureStatus.Approximated);
            Warn(ShapeWarnings.EffectsNotRendered, [], where);
        }

        return inked
            ? new EffectInk(
                effects.Shadow is null ? null : Colour(effects.Shadow.Color, where),
                effects.InnerShadow is null ? null : Colour(effects.InnerShadow.Color, where),
                effects.Glow is null ? null : Colour(effects.Glow.Color, where))
            : default;
    }

    /// <summary>
    /// §6 for what a shape, a picture or letters have just added: their reflection, their shadow and their glow under them,
    /// their edges softened, their inner shadow between fill and line; and every picture in an outline as pixels.
    /// </summary>
    /// <param name="first">The first op that is the shape's.</param>
    /// <param name="effects">Its effects.</param>
    /// <param name="inks">Their colours.</param>
    /// <param name="place">What takes its box to the sheet.</param>
    /// <param name="box">The box, before its own flip and rotation.</param>
    /// <param name="body">What it was drawn from.</param>
    /// <param name="mirror">What of its box a reflection is turned down from, or null for the bounds of its ink.</param>
    /// <param name="text">What its shadow and its reflection show of the text on it, or null for nothing.</param>
    /// <param name="again">Whether what is returned is painted once more, for the shadow of another.</param>
    /// <returns>What is drawn, with what each picture was made from where that is asked for.</returns>
    private List<ShapePaintOp> Looks(
        int first,
        ShapeEffects effects,
        EffectInk inks,
        ShapeTransform place,
        IrRect box,
        FrameBody body,
        IrRect? mirror = null,
        ShownText? text = null,
        bool again = false)
    {
        List<ShapePaintOp> framed = [.. _ops.Skip(first)];
        List<ShapePaintOp> letters = text?.Letters ?? [];
        if (framed.Count == 0 && letters.Count == 0)
        {
            return framed;
        }

        _ops.RemoveRange(first, framed.Count);
        bool paints = effects.HasDrawn || framed.Exists(static op => op is ShapeSampledOp);
        FrameLook? look = paints && !again && FrameLook.DigestOf(framed, effects.Light is null ? [] : body.Outline, text is null ? [] : [text.Band, .. letters]) is { } ink
            ? new FrameLook(ink, FrameLook.Colourless(effects), inks.Shadow, inks.Inner, inks.Glow, place, box, mirror, Scale, body.Turned, body.Filled, body.Letters)
            : null;
        if (look is { } asked && Pictures.Images.Looks.TryGetValue(asked, out ImmutableArray<ShapePaintOp> before))
        {
            _ops.AddRange(before);
            return [.. before];
        }

        // A body that a light falls on has no soft edge and no inner shadow any more (measured).
        if (effects is { Light: not null, Depth.Solid: true })
        {
            effects = effects with { SoftEdge = null };
            inks = inks with { Inner = null };
        }

        List<ShapePaintOp> painted = Dressed(framed, effects, inks, place, box, body, letters);
        if (effects.Reflection is { } reflection)
        {
            // What is mirrored has no light and no bevel (measured).
            List<ShapePaintOp> seen =
                effects.Light is null ? painted : Dressed(framed, effects with { Light = null }, inks, place, box, body, letters);
            List<ShapePaintOp> edge = mirror is { } of ? [Area(of)] : framed.Count > 0 ? framed : [Area(box)];
            if (Reflected(reflection, [.. seen, .. letters], edge, place, text?.Band) is { } reflected)
            {
                painted.Insert(0, reflected);
            }
        }

        foreach (ShapePaintOp op in painted)
        {
            // The page needs the payload alone. The pixels it was made from are ten times as large.
            ShapePaintOp? done = op is ShapeSampledOp sampled ? Baked(sampled) : op;
            if (done is not null)
            {
                _ops.Add(done is ShapePictureOp { Ink: not null } picture ? picture with { Ink = null } : done);
            }
        }

        if (look is { } made)
        {
            Pictures.Images.Looks.Add(made, [.. _ops.Skip(first)]);
        }

        return painted;

        // A part of the box as a fill, for what asks how far something reaches.
        ShapeFillOp Area(IrRect of) => new(
            PathTransform.Apply(Rectangle(of with { X = of.X - box.X, Y = of.Y - box.Y }), place), Rgba.Black.Value);
    }

    /// <summary>A frame with its light and all its effects but the reflection.</summary>
    private List<ShapePaintOp> Dressed(
        List<ShapePaintOp> framed,
        ShapeEffects effects,
        EffectInk inks,
        ShapeTransform place,
        IrRect box,
        FrameBody body,
        List<ShapePaintOp> text)
    {
        // The light comes first. The soft edge comes before all others (measured): it takes the inner shadow back with the
        // fill it lies on, and the glow and the shadow are those of what it leaves.
        List<ShapePaintOp> drawn = framed;
        int? lines = null;
        if (effects.Light is { } shines)
        {
            // A light makes one picture of a picture and its line. An inner shadow lies between the two, and so they are lit
            // one after the other for it.
            bool apart = inks.Inner is not null && framed.Exists(IsLine) && framed.Exists(static op => op is not (ShapeFillOp or ShapeStrokeOp));
            drawn = Lit(apart ? [.. framed.Where(static op => !IsLine(op))] : framed, shines, effects.Depth, body);
            if (apart)
            {
                lines = drawn.Count;
                drawn.AddRange(Lit([.. framed.Where(IsLine)], shines, effects.Depth, body));
            }
        }

        bool softens = effects.SoftEdge is > 0;
        drawn = softens && Softened(Shaded(drawn), effects.SoftEdge!.Value / EmuPerPoint) is { } softened ? [softened] : drawn;
        ShapePictureOp? around =
            inks.Glow is { } light && effects.Glow!.Radius > 0 ? Glow(drawn, light, effects.Glow.Radius / EmuPerPoint) : null;

        // The glow and the text throw a shadow, too (measured).
        List<ShapePaintOp> glowing = around is null ? [] : [around];
        List<ShapePaintOp> painted =
            inks.Shadow is { } dark ? [.. Shadow(effects.Shadow!, dark, [.. glowing, .. drawn, .. text], place, box)] : [];
        painted.AddRange(glowing);

        painted.AddRange(softens ? drawn : Shaded(drawn));
        return painted;

        // An inner shadow lies between the fill and the line. That of letters is one of both, and lies on them (measured).
        List<ShapePaintOp> Shaded(List<ShapePaintOp> of)
        {
            List<ShapePaintOp> throws = body.Letters ? of : lines is { } from ? of[..from] : [.. of.Where(static op => !IsLine(op))];
            if (inks.Inner is not { } within || InnerShadow(effects.InnerShadow!, within, throws, place, box) is not { } inside)
            {
                return of;
            }

            int line = body.Letters ? -1 : lines ?? of.FindIndex(IsLine);
            List<ShapePaintOp> shaded = [.. of];
            shaded.Insert(line < 0 ? shaded.Count : line, inside);
            return shaded;
        }
    }

    private static bool IsLine(ShapePaintOp op) => op is ShapeStrokeOp or ShapeSampledOp { Line: not null };

    private double Scale => Pictures.Scale;

    private ResourceGovernor Governor => Pictures.Governor
        ?? throw new InvalidOperationException(
            "A picture that is turned or cut, or an effect, has to be painted, and this layout run was composed without the "
            + "run's ResourceGovernor (FS-12 §11 item 3).");

    /// <summary>The pixels of a picture, a pattern or a gradient in an outline or along it.</summary>
    /// <remarks>
    /// <b>As many as the picture has, or a whole multiple of them</b> where it has fewer than the outline's own edge
    /// needs, so that the pixels of a small picture and of a pattern keep their edges; and no more than
    /// <see cref="PictureDensity"/>. A gradient has no pixels of its own, and gets what the edge needs.
    /// </remarks>
    private ShapePictureOp? Baked(ShapeSampledOp op)
    {
        if (Reach([op]) is not { } ink)
        {
            return null;
        }

        double sharp = SharpDensity * Scale;
        double own = op.Source.PerPoint;
        double density = own >= sharp ? Math.Min(own, Math.Max(sharp, PictureDensity * Scale)) : own * Math.Ceiling(sharp / own);
        if (!(density <= 2.0 * sharp))
        {
            density = sharp;
        }

        var grid = InkGrid.Over(ink, density, MostPicturePixels, op.Source.Corner);
        using IDisposable working = Pictures.Images.Edits.Working(grid.Pixels, Governor);
        return Painted(InkCanvas.Paint(Layers([op], ShapeTransform.Identity, grid), grid, Governor, Bare), grid, ink);
    }

    /// <summary>Black beside white shows as a grey seam, and white is what such a sheet is filled with.</summary>
    private byte Bare => _frame.InBlackAndWhite ? byte.MaxValue : byte.MinValue;

    private ShapePictureOp? Softened(List<ShapePaintOp> drawn, double radius)
    {
        if (Reach([.. drawn]) is not { } ink)
        {
            return null;
        }

        var grid = InkGrid.Over(ink, SharpDensity * Scale, MostPicturePixels);
        using IDisposable working = Pictures.Images.Edits.Working(grid.Pixels, Governor);
        DecodedImage painted = InkCanvas.Paint(Layers(drawn, ShapeTransform.Identity, grid), grid, Governor, Bare);
        byte[] alpha = painted.Alpha!;
        float[] edge = InkCanvas.Shrunk(
            InkCanvas.Mask(Layers(drawn, ShapeTransform.Identity, grid), grid, Governor, any: true),
            grid,
            SoftReach * radius * grid.PerPoint);
        InkCanvas.Blur(edge, grid, SoftSpread * radius * grid.PerPoint);
        for (int at = 0; at < edge.Length; at++)
        {
            alpha[at] = (byte)Math.Clamp((int)((alpha[at] * edge[at]) + 0.5f), 0, 255);
        }

        Governor.Checkpoint(PipelineStage.Layout);
        return Painted(painted, grid, ink);
    }

    private ShapePaintOp[] Shadow(
        ShapeShadow shadow,
        uint rgba,
        List<ShapePaintOp> drawn,
        ShapeTransform place,
        IrRect box)
    {
        ShapeTransform move = Moved(shadow, place, box);
        double blur = shadow.BlurRadius / EmuPerPoint;

        // Without a blur the shadow of a plain shape is the shape again, in one colour.
        if (IsMovedAlone(shadow)
            && drawn.Count <= MostShadowPaths
            && drawn.TrueForAll(op => Strength(op) is { } alpha && (drawn.Count == 1 || (alpha & (byte)rgba) == 0xFF)))
        {
            return drawn.Select(op =>
            {
                uint colour = (rgba & 0xFFFF_FF00u) | ((((rgba & 0xFFu) * Strength(op)!.Value) + 127u) / 255u);
                return op is ShapeStrokeOp stroke
                    ? (ShapePaintOp)(stroke with
                    {
                        Segments = PathTransform.Apply(stroke.Segments, move),
                        Style = stroke.Style with { Rgba = colour },
                    })
                    : (ShapeFillOp)op with { Segments = PathTransform.Apply(((ShapeFillOp)op).Segments, move), Rgba = colour };
            }).ToArray();
        }

        if (Reach([.. drawn]) is not { } ink)
        {
            return [];
        }

        double density = Math.Clamp(10.0 / Math.Max(blur, 0.1), 1.0, SharpDensity) * Scale;
        IrRect reach = Grown(Bounds(ink, move), blur);
        var grid = InkGrid.Over(reach, density, MostEffectPixels);
        using IDisposable working = Pictures.Images.Edits.Working(grid.Pixels, Governor);
        float[] mask = InkCanvas.Mask(Layers(drawn, move, grid), grid, Governor);
        InkCanvas.Blur(mask, grid, ShadowSpread * blur * grid.PerPoint);
        return [Painted(InkCanvas.Tinted(mask, grid, new Rgba(rgba)), grid, reach)];

        static uint? Strength(ShapePaintOp op) => op switch
        {
            ShapeFillOp fill => fill.Rgba & 0xFFu,
            ShapeStrokeOp stroke => stroke.Style.Rgba & 0xFFu,
            _ => null,
        };
    }

    private ShapePictureOp? Glow(List<ShapePaintOp> drawn, uint rgba, double radius)
    {
        if (Reach([.. drawn]) is not { } ink)
        {
            return null;
        }

        double density = Math.Clamp(14.0 / radius, 1.0, SharpDensity) * Scale;
        IrRect reach = Grown(ink, radius);
        var grid = InkGrid.Over(reach, density, MostEffectPixels);
        using IDisposable working = Pictures.Images.Edits.Working(grid.Pixels, Governor);
        float[] mask = InkCanvas.Mask(Layers(drawn, ShapeTransform.Identity, grid), grid, Governor, any: true);
        mask = InkCanvas.Grown(mask, grid, GlowReach * radius * grid.PerPoint);
        InkCanvas.Blur(mask, grid, GlowSpread * radius * grid.PerPoint);
        return Painted(InkCanvas.Tinted(mask, grid, new Rgba(rgba)), grid, reach);
    }

    /// <summary>A shadow the outline throws into the shape: what of the fill lies outside of the moved, spread fill.</summary>
    /// <param name="shadow">The effect.</param>
    /// <param name="rgba">Its colour.</param>
    /// <param name="filled">What throws it, and what it falls on.</param>
    /// <param name="place">What takes the frame's box to the sheet.</param>
    /// <param name="box">The box.</param>
    private ShapePictureOp? InnerShadow(
        ShapeShadow shadow,
        uint rgba,
        List<ShapePaintOp> filled,
        ShapeTransform place,
        IrRect box)
    {
        if (Reach(filled) is not { } ink)
        {
            return null;
        }

        double blur = shadow.BlurRadius / EmuPerPoint;
        var grid = InkGrid.Over(Grown(ink, blur), SharpDensity * Scale, MostEffectPixels);
        using IDisposable working = Pictures.Images.Edits.Working(grid.Pixels, Governor);
        float[] mask = InkCanvas.Mask(Layers(filled, ShapeTransform.Identity, grid), grid, Governor);

        // Excel puts it on the side that @dir points to (measured): what throws it stands on the other.
        float[] moved = InkCanvas.Mask(Layers(filled, Moved(shadow with { Distance = -shadow.Distance }, place, box), grid), grid, Governor);
        InkCanvas.Blur(moved, grid, ShadowSpread * blur * grid.PerPoint);
        for (int at = 0; at < mask.Length; at++)
        {
            mask[at] *= Math.Max(0.0f, 1.0f - moved[at]);
        }

        return Painted(InkCanvas.Tinted(mask, grid, new Rgba(rgba)), grid, ink);
    }

    /// <summary>
    /// Everything the shape or the picture prints once more, mirrored about the edge of its ink and fading along the
    /// height of it.
    /// </summary>
    /// <param name="reflection">The effect.</param>
    /// <param name="painted">What it prints, its shadow and its glow with it.</param>
    /// <param name="framed">What of that is the frame itself: its bounds are where the mirror stands.</param>
    /// <param name="place">What takes its box to the sheet.</param>
    /// <param name="band">How far a text on it reaches: what is mirrored fades along the two together (measured).</param>
    private ShapePictureOp? Reflected(
        ShapeReflection reflection,
        List<ShapePaintOp> painted,
        List<ShapePaintOp> framed,
        ShapeTransform place,
        ShapeFillOp? band)
    {
        ShapeTransform? back = reflection.RotatesWithShape ? place.Inverse() : null;
        if (Reach(painted) is not { } ink || Own(framed) is not { } bounds)
        {
            return null;
        }

        ShapeTransform own = Moved(
            new ShapeShadow(
                Color: null,
                reflection.BlurRadius,
                reflection.Distance,
                reflection.Direction,
                ScaleY: reflection.ScaleY,
                Alignment: reflection.Alignment),
            bounds);
        IrRect fades = band is null ? bounds : Own([.. framed, band]) ?? bounds;
        double height = fades.H * Math.Abs(own.D);
        double top = Math.Min((own.D * fades.Y) + own.F, (own.D * (fades.Y + fades.H)) + own.F);
        if (!(height > 0.0))
        {
            return null;
        }

        // It begins to fade halfway between the edge that it is turned down from and its own (measured), or where the text on
        // it ends, if that is before.
        double below = fades.Y + fades.H - bounds.Y - bounds.H;
        double risen = Math.Max(0.0, (reflection.Distance / EmuPerPoint * DegreeTrig.Sin((double)reflection.Direction) / 2.0) - below);
        (top, height) = (top - risen, height + risen);
        ShapeTransform move = back is null ? own : ShapeTransform.Compose(place, ShapeTransform.Compose(own, back.Value));
        double blur = reflection.BlurRadius / EmuPerPoint;
        IrRect reach = Grown(Bounds(ink, move), blur);
        var grid = InkGrid.Over(reach, Math.Clamp(10.0 / Math.Max(blur, 0.1), 1.0, SharpDensity) * Scale, MostEffectPixels);
        using IDisposable working = Pictures.Images.Edits.Working(grid.Pixels, Governor);
        DecodedImage copy = InkCanvas.Paint(Layers(painted, move, grid), grid, Governor, Bare);
        copy = InkCanvas.Blurred(copy, grid, ShadowSpread * blur * grid.PerPoint);
        Governor.Checkpoint(PipelineStage.Layout);

        byte[] alpha = copy.Alpha!;
        ShapeTransform toOwn = back ?? ShapeTransform.Identity;
        double side = 1.0 / grid.PerPoint;
        for (int at = 0; at < alpha.Length; at++)
        {
            if (alpha[at] != 0)
            {
                (_, double y) = toOwn.Apply(grid.X + (((at % grid.Width) + 0.5) * side), grid.Y + (((at / grid.Width) + 0.5) * side));
                alpha[at] = (byte)((alpha[at] * reflection.StrengthAt((y - top) / height)) + 0.5);
            }
        }

        return Painted(copy, grid, reach);

        IrRect? Own(List<ShapePaintOp> of) => Reach(back is { } home ? [.. of.Select(op => Sent(op, home))] : of);
    }

    /// <summary>What a shape draws, taken elsewhere as a whole.</summary>
    private static ShapePaintOp Sent(ShapePaintOp op, ShapeTransform by) => op switch
    {
        ShapeFillOp fill => fill with { Segments = PathTransform.Apply(fill.Segments, by) },
        ShapeStrokeOp stroke => stroke with { Segments = PathTransform.Apply(stroke.Segments, by) },
        ShapeSampledOp sampled => sampled with
        {
            Cut = PathTransform.Apply(sampled.Cut, by),
            Line = sampled.Line is { } line ? (ShapeStrokeOp)Sent(line, by) : null,
        },
        ShapePictureOp { Ink: { } ink } => Sent(ink, by),
        _ => op,
    };

    /// <summary>
    /// Where a shadow lies: moved by its distance, scaled and leaning about the point <c>@algn</c> names, all of it in
    /// the shape's own box, or under <c>@rotWithShape="0"</c> in the upright bounds of the turned one.
    /// </summary>
    private static ShapeTransform Moved(ShapeShadow shadow, ShapeTransform place, IrRect box)
    {
        var own = new IrRect(0.0, 0.0, box.W, box.H);
        ShapeTransform? back = shadow.RotatesWithShape ? place.Inverse() : null;
        ShapeTransform moved = Moved(shadow, back is null ? Bounds(own, place) : own);
        return back is null ? moved : ShapeTransform.Compose(place, ShapeTransform.Compose(moved, back.Value));
    }

    private static bool IsMovedAlone(ShapeShadow shadow) => shadow is
    {
        BlurRadius: 0, ScaleX: ShapeShadow.Whole, ScaleY: ShapeShadow.Whole, SkewX: 0, SkewY: 0,
    };

    /// <summary>How far a shadow moves a shape that it leaves as it is, or null for one that is blurred, scaled or leaning.</summary>
    /// <param name="shadow">The shadow.</param>
    /// <param name="place">What takes the shape's box to the sheet.</param>
    /// <param name="box">The box.</param>
    internal static (double X, double Y)? MovedAlone(ShapeShadow shadow, ShapeTransform place, IrRect box) =>
        IsMovedAlone(shadow) && Moved(shadow, place, box) is var move ? (move.E, move.F) : null;

    private static ShapeTransform Moved(ShapeShadow shadow, IrRect bounds)
    {
        (double x, double y) = Anchor(bounds, shadow.Alignment);
        double distance = shadow.Distance / EmuPerPoint;
        double scaleX = shadow.ScaleX / WholePercentage;
        double scaleY = shadow.ScaleY / WholePercentage;
        double skewX = Lean(shadow.SkewX);
        double skewY = Lean(shadow.SkewY);
        return new ShapeTransform(
            scaleX,
            skewY,
            skewX,
            scaleY,
            x - (scaleX * x) - (skewX * y) + (distance * DegreeTrig.Cos((double)shadow.Direction)),
            y - (skewY * x) - (scaleY * y) + (distance * DegreeTrig.Sin((double)shadow.Direction)));
    }

    /// <summary>The tangent of a lean, which has none at a right angle: there it is as good as one beside it.</summary>
    private static double Lean(int angle) => angle == 0 ? 0.0 : DegreeTrig.Tan(Math.Clamp(angle, -5_340_000.0, 5_340_000.0));

    /// <summary>How far the ink of ops reaches: a pointed corner of a line stands out farther than half its width.</summary>
    /// <param name="ops">What is drawn.</param>
    private static IrRect? Reach(IReadOnlyList<ShapePaintOp> ops)
    {
        IrRect? ink = ShapeFramePlan.InkOf(ops);
        foreach (ShapePaintOp op in ops)
        {
            if ((op is ShapeSampledOp { Line: { } along } ? along : op) is not ShapeStrokeOp stroke)
            {
                continue;
            }

            foreach (IrStrokePathOp line in ShapeFramePlan.Drawn(stroke).OfType<IrStrokePathOp>())
            {
                var outline = new InkOutline(measures: true);
                StrokeOutline.Add(outline, line, ShapeTransform.Identity);
                if (outline.Bounds is { } drawn && ink is { } before)
                {
                    double left = Math.Min(before.X, drawn.X);
                    double top = Math.Min(before.Y, drawn.Y);
                    ink = new IrRect(
                        left,
                        top,
                        Math.Max(before.X + before.W, drawn.X + drawn.W) - left,
                        Math.Max(before.Y + before.H, drawn.Y + drawn.H) - top);
                }
            }
        }

        return ink;
    }

    private static IrRect Grown(IrRect rect, double by) => new(rect.X - by, rect.Y - by, rect.W + (2.0 * by), rect.H + (2.0 * by));

    /// <summary>What a shape draws, as layers on a grid.</summary>
    /// <param name="ops">What it draws.</param>
    /// <param name="move">Where it is moved to on the sheet first.</param>
    /// <param name="grid">The grid.</param>
    private static List<InkLayer> Layers(IReadOnlyList<ShapePaintOp> ops, ShapeTransform move, InkGrid grid)
    {
        var toGrid = ShapeTransform.Compose(grid.FromSheet, move);
        List<InkLayer> layers = [];
        foreach (ShapePaintOp op in ops)
        {
            switch (op is ShapePictureOp { Ink: { } ink } ? ink : op)
            {
                case ShapeFillOp fill:
                    layers.Add(new InkLayer(Filled(fill.Segments, toGrid), new Rgba(fill.Rgba)));
                    break;

                case ShapeSampledOp { Line: { } painted } along:
                    Line(painted, along.Source.Moved(move));
                    break;

                case ShapeSampledOp sampled:
                    layers.Add(new InkLayer(
                        Filled(sampled.Cut, toGrid), Rgba.Black, sampled.Source.Moved(move), sampled.Shade));
                    break;

                case ShapeStrokeOp stroke:
                    Line(stroke, source: null);
                    break;

                default:
                    break;
            }
        }

        return layers;

        void Line(ShapeStrokeOp stroke, InkSource? source)
        {
            foreach (IrOp drawn in ShapeFramePlan.Drawn(stroke))
            {
                if (drawn is IrFillPathOp head)
                {
                    layers.Add(new InkLayer(Filled([.. head.Path], toGrid), new Rgba(head.Rgba), source));
                }
                else if (drawn is IrStrokePathOp line)
                {
                    var outline = new InkOutline();
                    StrokeOutline.Add(outline, line, toGrid);
                    layers.Add(new InkLayer(outline, new Rgba(line.Rgba), source));
                }
            }
        }
    }

    private static InkOutline Filled(ImmutableArray<IrPathSeg> segments, ShapeTransform toGrid)
    {
        var outline = new InkOutline();
        foreach (ImmutableArray<(double X, double Y)> run in BezierFlattening.Flatten(segments, BezierFlattening.TolerancePt))
        {
            outline.Add(run.AsSpan(), toGrid);
        }

        return outline;
    }

    /// <summary>Pixels as an op. Two frames that come to the same pixels share one picture in the document.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="grid">Where they lie.</param>
    /// <param name="ink">
    /// What they show: a grid stands out over it by less than a pixel, and that is no reason to print a page more.
    /// </param>
    private ShapePictureOp Painted(DecodedImage pixels, InkGrid grid, IrRect ink)
    {
        byte[] png = PngEncoder.EncodeCompressed(pixels);
        var image = new MediaImage(
            "ink/" + Convert.ToHexString(SHA256.HashData(png)), "png", png, pixels.Width, pixels.Height, HasAlpha: true);
        double side = 1.0 / grid.PerPoint;
        return new ShapePictureOp(new PictureFramePlan(new EditedPicture(image), grid.Rect, Pictures.Images), ink)
        {
            Ink = new ShapeSampledOp(
                Rectangle(grid.Rect),
                new PictureSampler(pixels, PictureEdge.Paper, new ShapeTransform(side, 0.0, 0.0, side, grid.X, grid.Y))),
        };
    }
}
