using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout;

/// <content>
/// FS-19 §4's fills of more than one colour, over an outline and along a line (§5): <c>a:gradFill</c> and
/// <c>a:pattFill</c>.
/// </content>
internal sealed partial class ShapeFramePainter
{
    /// <summary>
    /// §4's <c>a:gradFill</c> row: every filled <c>a:path</c> of the shape cut into
    /// <see cref="GradientBands.ShapeCount"/> bands of flat colour, each clipped to that path, or painted from a
    /// <see cref="GradientField"/> where bands cannot show it.
    /// </summary>
    /// <param name="gradient">The fill, already resolved through §4's <c>a:grpFill</c> row.</param>
    /// <param name="ground">What it is laid over.</param>
    /// <param name="geometry">What the outline is made by, or null for a whole group.</param>
    /// <param name="placed">The outline in sheet points.</param>
    /// <param name="where">The location the shape's own entries are written at.</param>
    /// <remarks>
    /// <para>
    /// <b>One op per band per path, and the path's own runs in it.</b> FS-19 <b>OPEN-32</b> reads a
    /// path's runs under one nonzero rule, so a band's op carries every run of its path, clipped
    /// alike — <c>donut</c>'s counter-wound hole still hollows each band it crosses, which
    /// <see cref="PolygonClip"/>'s remarks argue — and two paths stay two ops, because §2.1's
    /// shading modes can give them two colours. The outline is flattened once per path at
    /// <see cref="BezierFlattening.TolerancePt"/>, which is OPEN-7's tolerance; the ink of a band is
    /// that polyline, and the curve of the shape's own stroke is unaffected.
    /// </para>
    /// <para>
    /// <b>What a band's op covers is <see cref="GradientBand.Painted"/>, not the band alone.</b> Two
    /// abutting antialiased fills leave the page showing through wherever their shared edge falls
    /// inside a pixel, so a band is drawn over the band after it too, and
    /// the later band is then drawn over a pixel already covered; <see cref="GradientBands"/>' remarks
    /// give the mechanism, and why the overlap is one band and no more. A translucent band covers nothing, which is why
    /// a gradient with a translucent stop is a field.
    /// </para>
    /// <para>
    /// <b>W4202's count is the bands that reached the outline</b> — a band with no area inside it is
    /// dropped and not counted — which is "the count actually emitted" whatever the path count.
    /// </para>
    /// </remarks>
    private void Gradient(
        ShapeFill.Gradient gradient,
        FillGround ground,
        ShapeGeometry? geometry,
        ImmutableArray<ShapeSubpath> placed,
        ReportLocation where)
    {
        // The filled paths, each flattened once at OPEN-7's tolerance in the frame the gradient is
        // taken in. A path §2.1's fill mode leaves unfilled, and one whose runs enclose no area —
        // `line`'s single open run takes the default `norm` and still covers nothing — is no place
        // for a fill to go: an outline with none of the other kind has nothing to band, so nothing
        // is drawn there and nothing about the gradient is approximated.
        List<(GeometryPathFill Fill, ImmutableArray<ImmutableArray<(double X, double Y)>> Runs)> filled = [];
        foreach (ShapeSubpath subpath in ground.Outline)
        {
            if (subpath.Fill == GeometryPathFill.None)
            {
                continue;
            }

            ImmutableArray<ImmutableArray<(double X, double Y)>> runs =
                BezierFlattening.Flatten(subpath.Segments, BezierFlattening.TolerancePt);

            if (runs.Any(static run => !PolygonClip.IsDegenerate(run)))
            {
                filled.Add((subpath.Fill, runs));
            }
        }

        if (filled.Count == 0)
        {
            return;
        }

        ImmutableArray<GradientBandStop> stops = Stops(gradient.Stops, where);
        if (stops.Length < 2)
        {
            // FS-01 OPEN-29 (f)'s reading (FS-19 OPEN-39 (i)): one usable stop is its own colour
            // everywhere, and none names no colour at all. `CT_GradientStopList` requires two, so
            // only a file outside the schema — or one whose stops' colours name nothing — gets here.
            Note(Rule.GradientStops, FeatureStatus.Approximated);

            int drawn = 0;
            if (stops.Length == 1)
            {
                foreach (ShapeSubpath subpath in placed)
                {
                    if (subpath.Fill != GeometryPathFill.None)
                    {
                        _ops.Add(new ShapeFillOp(
                            subpath.Segments,
                            ShapeStyleTables.Shaded(stops[0].Color, subpath.Fill).Value));
                        drawn = 1;
                    }
                }
            }

            Warn(ShapeWarnings.GradientBanded, [drawn], where);
            return;
        }

        LaidGradient laid = Laid(
            gradient,
            stops,
            ground.Bounds,
            [.. filled.SelectMany(static path => path.Runs)],
            geometry);
        if (!laid.Banded)
        {
            Sampled(placed, GradientField.Of(laid.Gradient, ground.Bounds, laid.Tile, ground.ToSheet));
            return;
        }

        Note(Rule.Gradient, FeatureStatus.Approximated);
        bool[] reached = new bool[GradientBands.ShapeCount];
        foreach ((GeometryPathFill mode, ImmutableArray<ImmutableArray<(double X, double Y)>> runs) in filled)
        {
            ImmutableArray<GradientBand> bands = GradientBands.Band(laid.Gradient, laid.Tile, runs, GradientBands.ShapeCount);

            for (int band = 0; band < bands.Length; band++)
            {
                if (bands[band].IsEmpty)
                {
                    continue;
                }

                reached[band] = true;
                _ops.Add(new ShapeFillOp(
                    Segments(bands[band].Painted, ground.ToSheet),
                    ShapeStyleTables.Shaded(bands[band].Color, mode).Value));
            }
        }

        Warn(ShapeWarnings.GradientBanded, [reached.Count(static band => band)], where);
    }

    /// <summary>A group whose own fill its members take (§9.1).</summary>
    /// <param name="Group">The group, with a fill that is none of a group in its turn.</param>
    /// <param name="Box">Its box.</param>
    /// <param name="ToGroup">What takes a member's box into the space of that box.</param>
    /// <param name="Place">What takes that space to the sheet.</param>
    private sealed record GroupFill(GroupContent Group, IrRect Box, ShapeTransform ToGroup, ShapeTransform Place)
    {
        /// <summary>What its members cover in the space of its box, once it has been asked for.</summary>
        internal IrRect? Turning { get; set; }

        /// <summary>What they cover on the sheet, likewise.</summary>
        internal IrRect? Still { get; set; }
    }

    /// <summary>The members of groups a frame looks at for what their groups' fills span.</summary>
    private const int MostSpanned = 50_000;

    private int _spanned;

    /// <summary>
    /// What a group's own fill spans. Measured: the bounds of the outlines of all its members that are not hidden,
    /// whatever fill they have and wherever they reach out of the group's box.
    /// </summary>
    private IrRect Span(GroupFill across, bool turns)
    {
        if ((turns ? across.Turning : across.Still) is { } known)
        {
            return known;
        }

        ShapeTransform to = turns ? ShapeTransform.Identity : across.Place;
        IrRect? covered = Covered(across.Group.Members, across.ToGroup, to);
        if (_spanned > MostSpanned)
        {
            Note(Rule.GroupSpan, FeatureStatus.Approximated);
            covered = null;
        }

        IrRect span = covered ?? Bounds(across.Box, to);
        if (turns)
        {
            across.Turning = span;
        }
        else
        {
            across.Still = span;
        }

        return span;
    }

    /// <summary>The bounds of the outlines of a group's members.</summary>
    /// <param name="members">The members.</param>
    /// <param name="toGroup">What takes a member's box into the space of the group's box.</param>
    /// <param name="turned">What takes that space to where the bounds are wanted.</param>
    private IrRect? Covered(IReadOnlyList<GroupMember> members, ShapeTransform toGroup, ShapeTransform turned)
    {
        IrRect? all = null;
        foreach (GroupMember member in members)
        {
            if (++_spanned > MostSpanned)
            {
                return null;
            }

            if (!member.Hidden && CoveredBy(member, toGroup, turned) is { } one)
            {
                all = all is { } so ? Union(so, one) : one;
            }
        }

        return all;

        static IrRect Union(IrRect one, IrRect other)
        {
            double x = Math.Min(one.X, other.X);
            double y = Math.Min(one.Y, other.Y);
            return new IrRect(
                x, y, Math.Max(one.X + one.W, other.X + other.W) - x, Math.Max(one.Y + one.H, other.Y + other.H) - y);
        }
    }

    private IrRect? CoveredBy(GroupMember member, ShapeTransform toGroup, ShapeTransform turned)
    {
        switch (member.Content)
        {
            case ShapeContent shape:
                return Outlined(shape.Geometry, shape.Transform);

            case ConnectorContent connector:
                return Outlined(connector.Geometry, connector.Transform);

            case GroupContent group:
                return Box(group.Transform, toGroup) is { } box
                    && Child(group.Transform) is { } child
                    && ShapeTransform.TryChildSpace(child, box, out ShapeTransform inner)
                        ? Covered(group.Members, inner, ShapeTransform.Compose(turned, Turned(group.Transform, box)))
                        : null;

            case PictureContent { Transform: { Offset: { } offset, Extent: { } extent } transform }:
                IrRect picture = TurnedBox.ThroughGroup(
                    new IrRect(offset.XEmu, offset.YEmu, extent.XEmu, extent.YEmu), KeptTurn(transform), toGroup);
                return PictureBox.Of(picture, transform, turned).Bounds;

            default:
                return member.Transform is { Offset: { } from, Extent: { } size } ? Upright(from, size, turned, toGroup) : null;
        }

        IrRect? Outlined(ShapeGeometry? geometry, ModelShapeTransform? xfrm)
        {
            // What an outline costs is said where the member itself is drawn, and not here.
            (FeatureStatus status, Rule rule) = (_status, _rule);
            IrRect? covered = geometry is not null
                && Box(xfrm, toGroup) is { } box
                && TryOutline(geometry, box, out ImmutableArray<ShapeSubpath> outline)
                && PathBounds.TryMeasure(PathTransform.Apply(Filled(outline), Place(box, xfrm, turned)), out IrRect bounds)
                    ? bounds
                    : null;
            (_status, _rule) = (status, rule);
            return covered;
        }
    }

    /// <summary>
    /// The paths a fill reaches. Measured: the line of a line callout is no part of what a fill spans, the tail of a
    /// wedge callout is.
    /// </summary>
    private static ImmutableArray<ShapeSubpath> Filled(ImmutableArray<ShapeSubpath> outline) =>
        [.. outline.Where(static subpath => subpath.Fill != GeometryPathFill.None)];

    /// <summary>What a gradient or a picture is laid over.</summary>
    /// <param name="Outline">The outline that is filled, in the frame the fill is taken in.</param>
    /// <param name="Bounds">What the fill spans there.</param>
    /// <param name="ToSheet">What takes that frame to the sheet.</param>
    private readonly record struct FillGround(ImmutableArray<ShapeSubpath> Outline, IrRect Bounds, ShapeTransform ToSheet);

    /// <summary>
    /// What a fill is laid over: the bounds of the paths it fills, or the group whose fill it is, and which way up.
    /// </summary>
    /// <param name="turns">
    /// <c>@rotWithShape</c> — ECMA-376 Part 1 §20.1.8.33: it "Specifies if a fill rotates along with a shape when the
    /// shape is rotated". Set, the fill is laid over the unturned outline and carried to the sheet by the shape's whole
    /// transform, its flip included. Clear, it is laid in sheet points over the upright bounds of the placed one.
    /// </param>
    /// <param name="place">The transform from the shape's local box to sheet points.</param>
    /// <param name="local">The outline in the shape's local box.</param>
    /// <param name="placed">The same outline in sheet points.</param>
    /// <param name="across">The group whose fill it is, or null.</param>
    /// <returns>The ground, or null where nothing of the outline is filled.</returns>
    private FillGround? Ground(
        bool turns,
        ShapeTransform place,
        ImmutableArray<ShapeSubpath> local,
        ImmutableArray<ShapeSubpath> placed,
        GroupFill? across)
    {
        if (across is not null)
        {
            return turns && across.Place.Inverse() is { } back
                ? new FillGround(PathTransform.Apply(placed, back), Span(across, turns: true), across.Place)
                : new FillGround(placed, Span(across, turns: false), ShapeTransform.Identity);
        }

        ImmutableArray<ShapeSubpath> filled = Filled(turns ? local : placed);
        return PathBounds.TryMeasure(filled, out IrRect bounds)
            ? new FillGround(filled, bounds, turns ? place : ShapeTransform.Identity)
            : null;
    }

    /// <summary>A gradient, the rectangle it is laid over, and whether flat bands show it.</summary>
    private readonly record struct LaidGradient(BandedGradient Gradient, IrRect Tile, bool Banded);

    /// <summary>§4's rules for one gradient over one outline.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="stops">Its stops: two or more.</param>
    /// <param name="bounds">The bounds of the outline, in the frame the gradient is taken in.</param>
    /// <param name="outline">What it is laid in, in the same frame.</param>
    /// <param name="geometry">What that outline is made by, or null for a whole group.</param>
    private LaidGradient Laid(
        ShapeFill.Gradient gradient,
        ImmutableArray<GradientBandStop> stops,
        IrRect bounds,
        ImmutableArray<ImmutableArray<(double X, double Y)>> outline,
        ShapeGeometry? geometry)
    {
        // Measured: a gradient along the shape has no tile, and in many presets, as in every shape of the file's own and
        // over a whole group, it runs in circles all the same.
        string? kind = (gradient.Shading as GradientShading.Path)?.Kind;
        GradientWay? way = kind != "shape" ? null
            : geometry is ShapeGeometry.Preset preset ? ShapeStyleTables.GradientAlong(preset.Name) : GradientWay.Circles;
        IrRect tile = way is null or GradientWay.Circles ? Tile(gradient.TileRect, bounds) : bounds;
        ImmutableArray<ImmutableArray<(double X, double Y)>>? along = way switch
        {
            GradientWay.Outline when !IsRectangle(outline, bounds) => outline,
            GradientWay.FirstRun => [outline[0]],
            _ => null,
        };
        if (way == GradientWay.FirstRun)
        {
            Note(Rule.GradientLid, FeatureStatus.Approximated);
        }

        GradientBandLayout layout = kind == "circle" || way == GradientWay.Circles
            ? new GradientBandLayout.Circular()
            : Layout(gradient.Shading, bounds, tile, along);

        // Measured: about a point or an outline Excel paints no stop translucent when the last one is not. Two stops
        // stay a straight line then: the last one twice makes them three. An ellipse is a circle in this, too.
        bool round = layout is GradientBandLayout.Contoured
            && geometry is ShapeGeometry.Preset { Name: var name }
            && ShapeStyleTables.IsRound(name);
        if (!round
            && layout is GradientBandLayout.Concentric or GradientBandLayout.Contoured
            && !stops.All(static stop => stop.Color.IsOpaque)
            && stops.OrderBy(static stop => stop.Position).Last() is { Color.IsOpaque: true } last)
        {
            stops = [.. stops.Select(static stop => stop with { Color = new Rgba(stop.Color.Value | 0xFFu) }), last];
        }

        bool covers = tile.X <= bounds.X && tile.Y <= bounds.Y
            && tile.X + tile.W >= bounds.X + bounds.W && tile.Y + tile.H >= bounds.Y + bounds.H;
        return new LaidGradient(
            new BandedGradient(stops, layout, Straight: round && stops.Any(static stop => stop.Position is > 0.0 and < 1.0)),
            tile,
            covers
                && layout is GradientBandLayout.Linear or GradientBandLayout.Concentric
                && stops.All(static stop => stop.Color.IsOpaque));
    }

    /// <summary>
    /// The stops §4's banding reads: the <c>a:gs</c> elements whose colour names a colour and whose
    /// <c>@pos</c> is on the colour band, in document order.
    /// </summary>
    /// <remarks>
    /// FS-19 <b>OPEN-39 (i)</b>. A stop whose colour names nothing — a <c>phClr</c> no reference
    /// filled, or a colour the reader could not resolve and reported with W2002 — contributes no
    /// colour, as every colour element that names nothing does, rather than a black nobody wrote; and
    /// a <c>@pos</c> outside <c>ST_PositiveFixedPercentage</c>'s 0–100000 names no point on the band
    /// and is dropped, FS-01 <b>OPEN-29 (e)</b>'s reading for a cell stop. <see cref="Colour"/>
    /// records what each colour cost on the way.
    /// </remarks>
    private ImmutableArray<GradientBandStop> Stops(IReadOnlyList<GradientStopEntry> entries, ReportLocation where)
    {
        ImmutableArray<GradientBandStop>.Builder usable = ImmutableArray.CreateBuilder<GradientBandStop>(entries.Count);

        foreach (GradientStopEntry entry in entries)
        {
            if (entry.Position is < 0 or > DrawingMlColorTransforms.PercentageScale)
            {
                continue;
            }

            if (Colour(entry.Color, where) is uint rgba)
            {
                usable.Add(new GradientBandStop(
                    entry.Position / (double)DrawingMlColorTransforms.PercentageScale,
                    new Rgba(rgba)));
            }
        }

        return usable.ToImmutable();
    }

    /// <summary>The <c>EG_ShadeProperties</c> choice as it is laid out over the bounds of an outline.</summary>
    /// <remarks>
    /// <para>
    /// <c>a:lin</c> is §20.1.8.41's and is laid out as the section defines it. Of <c>a:path</c>, §20.1.10.38 names
    /// three contours and states no geometry for them; what they are is measured (FS-19 §4): rectangles about a
    /// point, circles about the tile's middle, the outline about a point.
    /// </para>
    /// <para>
    /// A gradient stating neither is laid out as an unscaled <c>a:lin</c> at 0° — FS-19
    /// <b>OPEN-39 (g)</b>: the reading the reader already takes for an absent <c>@ang</c>, and FS-01
    /// <b>OPEN-29 (c)</b>'s for a cell gradient with no <c>@degree</c>.
    /// </para>
    /// </remarks>
    private static GradientBandLayout Layout(
        GradientShading? shading, IrRect bounds, IrRect tile, ImmutableArray<ImmutableArray<(double X, double Y)>>? outline)
    {
        switch (shading)
        {
            case GradientShading.Linear linear:
                return new GradientBandLayout.Linear(linear.Angle, linear.Scaled);

            case GradientShading.Path path:
                // Measured: without an a:fillToRect the first colour sits in the middle (OPEN-39 (h)).
                GradientInsets focus = path.FillToRect is null ? new GradientInsets(0.5, 0.5, 0.5, 0.5) : Insets(path.FillToRect);
                double x = Point(bounds.X, bounds.W, focus.Left, focus.Right, tile.X, tile.W);
                double y = Point(bounds.Y, bounds.H, focus.Top, focus.Bottom, tile.Y, tile.H);
                if (outline is { } contour)
                {
                    return new GradientBandLayout.Contoured(contour, x, y);
                }

                double across = (x - tile.X) / tile.W;
                double down = (y - tile.Y) / tile.H;
                return new GradientBandLayout.Concentric(new GradientInsets(across, down, 1.0 - across, 1.0 - down));

            default:
                return new GradientBandLayout.Linear(0.0, Scaled: false);
        }

        // Where on an axis the first colour sits. Measured: the rectangle that a:fillToRect cuts out of the bounds is
        // no area of one colour. It says of one point how far it lies from the two ends of the tile, as shares of both.
        static double Point(double from, double length, double near, double far, double tileFrom, double tileLength)
        {
            double before = from + (near * length) - tileFrom;
            double behind = Math.Min(tileFrom + tileLength - (from + length - (far * length)), tileLength - before);
            double at = tileFrom + (tileLength * before / (before + behind));
            return double.IsFinite(at) ? at : tileFrom;
        }
    }

    private static bool IsRectangle(ImmutableArray<ImmutableArray<(double X, double Y)>> outline, IrRect bounds) =>
        outline.Length == 1
        && Math.Abs(Math.Abs(PolygonClip.SignedArea(outline[0])) - (bounds.W * bounds.H)) <= 1e-6 * bounds.W * bounds.H;

    /// <summary>
    /// The rectangle the gradient is laid over: <paramref name="bounds"/>, or its <c>a:tileRect</c>.
    /// </summary>
    /// <remarks>
    /// §20.1.8.33: "with the tileRect element, it is possible to define a "tile" rectangle which is
    /// smaller than the bounding box. In this situation, the gradient fill is encompassed within the
    /// tile rectangle, and the tile rectangle is tiled across the bounding box". A tile that does not cover the
    /// bounds is a <see cref="GradientField"/>'s. One with no area is replaced by the bounds and recorded: FS-19
    /// <b>OPEN-39 (e)</b>.
    /// </remarks>
    private IrRect Tile(GradientRectangle? tile, IrRect bounds)
    {
        if (tile is not GradientRectangle stated)
        {
            return bounds;
        }

        GradientInsets insets = Insets(stated);
        if (insets.Of(bounds) is not IrRect laid || !(laid.W > 0.0) || !(laid.H > 0.0))
        {
            Note(Rule.GradientTile, FeatureStatus.Approximated);
            return bounds;
        }

        return laid;
    }

    /// <summary>
    /// An <c>a:fillToRect</c> or <c>a:tileRect</c> as fractions — or no inset at all where the
    /// element is absent, which is <c>CT_RelativeRect</c>'s own default for each of its four
    /// attributes.
    /// </summary>
    private static GradientInsets Insets(GradientRectangle? rectangle)
    {
        if (rectangle is not GradientRectangle stated)
        {
            return default;
        }

        const double scale = DrawingMlColorTransforms.PercentageScale;
        return new GradientInsets(stated.Left / scale, stated.Top / scale, stated.Right / scale, stated.Bottom / scale);
    }

    /// <summary>§4.1: a pattern over the paper, or null for a name that is none of the fifty-four.</summary>
    private PictureSampler? Patterned(ShapeFill.Pattern pattern, ReportLocation where)
    {
        // Measured: a pattern without a foreground has a black one, and without a background a white one. A colour that
        // names nothing paints nothing.
        uint front = pattern.Foreground is null ? Rgba.Black.Value : Colour(pattern.Foreground, where) ?? 0u;
        uint back = pattern.Background is null ? Rgba.White.Value : Colour(pattern.Background, where) ?? 0u;
        if (PatternTiles.Of(pattern.Preset, new Rgba(front), new Rgba(back)) is not { } tile)
        {
            return null;
        }

        double side = PatternTiles.PixelPt / Scale;
        return new PictureSampler(
            tile, PictureEdge.Repeated, new ShapeTransform(side, 0.0, 0.0, side, Pictures.Paper.X, Pictures.Paper.Y));
    }

    /// <summary>What a line is drawn with (§5): one colour, or a pattern or a gradient, or neither.</summary>
    /// <param name="fill">The fill the <c>a:ln</c> states.</param>
    /// <param name="stroke">The line, whose own colour counts where the fill is a single one.</param>
    /// <param name="local">The stroked paths in the shape's local box.</param>
    /// <param name="placed">The same paths in sheet points.</param>
    /// <param name="place">The transform from that box to sheet points.</param>
    /// <param name="geometry">What the paths are made by.</param>
    /// <param name="where">The location the shape's own entries are written at.</param>
    private (uint? Rgba, InkSource? Source) LineInk(
        ShapeFill? fill,
        ShapeStrokeStyle stroke,
        IReadOnlyList<ImmutableArray<IrPathSeg>> local,
        IReadOnlyList<ImmutableArray<IrPathSeg>> placed,
        ShapeTransform place,
        ShapeGeometry? geometry,
        ReportLocation where)
    {
        if (fill is ShapeFill.Pattern pattern && Patterned(pattern, where) is { } tiles)
        {
            return (null, tiles);
        }

        if (fill is not ShapeFill.Gradient gradient)
        {
            return (stroke.Rgba, null);
        }

        ImmutableArray<GradientBandStop> stops = Stops(gradient.Stops, where);
        if (stops.Length < 2)
        {
            Note(Rule.GradientStops, FeatureStatus.Approximated);
            return (stops.IsEmpty ? null : stops[0].Color.Value, null);
        }

        ImmutableArray<ImmutableArray<(double X, double Y)>> runs =
        [
            .. (gradient.RotateWithShape ? local : placed)
                .SelectMany(static path => BezierFlattening.Flatten(path, BezierFlattening.TolerancePt)),
        ];
        if (!PathBounds.TryMeasure(runs, out IrRect around))
        {
            return (null, null);
        }

        // Measured: over the bounds of what the line covers, half its width beyond the outline.
        IrRect bounds = Grown(around, stroke.WidthPt / 2.0);
        LaidGradient laid = Laid(gradient, stops, bounds, runs, geometry);
        return (null, GradientField.Of(laid.Gradient, bounds, laid.Tile, gradient.RotateWithShape ? place : ShapeTransform.Identity));
    }

    /// <summary>
    /// A line with its strips, if the workbook has room for them. Every page cuts out those that it shows, and so do the pages
    /// that a shadow without a blur moves them to.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="places">How far from its own place it is drawn.</param>
    /// <param name="where">The location the shape's own entries are written at.</param>
    private ShapeStrokeOp Stripped(ShapeStrokeOp line, IReadOnlyList<(double X, double Y)> places, ReportLocation where)
    {
        if (!line.Style.Bands.IsEmpty
            && _pictures is { } sources
            && !sources.Images.Edits.Cut(places.Sum(place => StrokeOutline.Pieces(line.Segments, line.Style.DashPt, sources.Windows?.Value, line.Style.WidthPt, place))))
        {
            line = line with { Style = line.Style with { Bands = [] } };
            Note(Rule.ManyStrips, FeatureStatus.Approximated);
            Warn(
                ShapeWarnings.LineApproximated,
                [where.ObjectId ?? string.Empty, "@cmpd drawn as one line, as the workbook has more corners and dashes of such lines than are drawn"],
                where);
        }

        return line;
    }

    /// <summary>How far from its own place the outline of a shape is drawn: there, and where a shadow has it again.</summary>
    /// <param name="effects">Its effects.</param>
    /// <param name="place">What takes its box to the sheet.</param>
    /// <param name="box">The box.</param>
    private static (double X, double Y)[] Places(ShapeEffects effects, ShapeTransform place, IrRect box) =>
        effects.Shadow is { } shadow && MovedAlone(shadow, place, box) is { } moved ? [(0.0, 0.0), moved] : [(0.0, 0.0)];

    /// <summary>Draws one line in the ink <see cref="LineInk"/> found for it.</summary>
    private void Draw(ShapeStrokeOp line, uint? rgba, InkSource? source)
    {
        if (source is not null)
        {
            _ops.Add(new ShapeSampledOp(line.Segments, source) { Line = line });
        }
        else if (rgba is uint colour)
        {
            _ops.Add(line with { Style = line.Style with { Rgba = colour } });
        }
    }
}
