using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>What a frame was drawn from, where its looks ask for more than what it draws.</summary>
/// <param name="Outline">Its outline on the sheet.</param>
/// <param name="Turned">What the frame is turned by with its mirrors left aside, in 60000ths of a degree.</param>
/// <param name="Filled">Whether the frame has a fill, on whichever of its paths that shows: one without is its line alone.</param>
internal readonly record struct FrameBody(ImmutableArray<ShapeSubpath> Outline, long Turned, bool Filled);

/// <content>The light of an <c>a:scene3d</c> and the bevel of an <c>a:sp3d</c> (FS-19 §6.1).</content>
internal sealed partial class ShapeFramePainter
{
    /// <summary>How far in from its edge the outermost pixel of a bevel is looked at, in pixels.</summary>
    private const double EdgePixel = 0.25;

    /// <summary>What a frame with a light draws: its own colours as the light leaves them, and its bevel.</summary>
    /// <param name="framed">What it draws without one.</param>
    /// <param name="light">The light.</param>
    /// <param name="depth">The frame's body, or null for a flat one.</param>
    /// <param name="body">What it was drawn from.</param>
    private List<ShapePaintOp> Lit(List<ShapePaintOp> framed, ShapeLight light, ShapeDepth? depth, FrameBody body)
    {
        var lighting = new FaceLighting(light, depth?.Material ?? ShapeMaterial.WarmMatte, body.Turned);
        ImmutableArray<ShapeSubpath> raised = [.. body.Outline.Where(static subpath => subpath.Extruded)];
        if (depth?.Bevel is not { } bevel || raised.IsEmpty)
        {
            // A face without a bevel has one light all over, and a colour stays a colour.
            return framed.TrueForAll(static op => op is ShapeFillOp or ShapeStrokeOp)
                ? [.. framed.Select(op => Flatly(op, lighting))]
                : Shone(framed, lighting, relief: null, cuts: false) is { } flat ? [flat] : [];
        }

        // What an open path encloses is a part of the body, but not painted (measured).
        List<ShapePaintOp> solid =
        [
            .. framed.Where(static op => op is not (ShapeFillOp { Segments: var fill }) || !HasOpenRun(fill))
                .Where(static op => op is not ShapeSampledOp { Line: null, Cut: var cut } || !HasOpenRun(cut))
                .Select(op => Mitred(op, keepsStrips: !body.Filled)),
        ];
        List<(List<BodyEdge> Edges, IrStrokePathOp? Along)> parts = [];
        if (body.Filled)
        {
            parts.Add(([.. raised.SelectMany(subpath => Around(subpath, solid))], null));
        }
        else
        {
            foreach (ShapeStrokeOp line in LinesOf(solid).Where(line => raised.Any(subpath => subpath.Segments == line.Segments)))
            {
                parts.AddRange(ShapeFramePlan.Drawn(line).Select(static op => (Ends(op), op as IrStrokePathOp)));
            }
        }

        parts.RemoveAll(static part => part.Edges.Count == 0);
        bool cuts = raised.Length > 1 || body.Outline.Any(static subpath => !subpath.Extruded || HasOpenRun(subpath.Segments));
        return Shone(solid, lighting, (bevel, parts), cuts) is { } lit ? [lit] : [];
    }

    private ShapePictureOp? Shone(
        List<ShapePaintOp> drawn,
        FaceLighting lighting,
        (ShapeBevel Bevel, List<(List<BodyEdge> Edges, IrStrokePathOp? Along)> Parts)? relief,
        bool cuts)
    {
        if (Reach(drawn) is not { } ink)
        {
            return null;
        }

        var grid = InkGrid.Over(ink, SharpDensity * Scale, MostPicturePixels);
        using IDisposable working = Pictures.Images.Edits.Working(grid.Pixels, Governor);
        DecodedImage painted = InkCanvas.Paint(Layers(drawn, ShapeTransform.Identity, grid), grid, Governor);

        // What shines is as strong on a faint face as on a full one, but not on the pixel an edge only touches.
        float[]? covered = drawn.TrueForAll(static op => op is ShapeFillOp { Rgba: var fill } && (fill & 0xFFu) == 0xFFu
                || (op is ShapeStrokeOp stroke && (stroke.Style.Rgba & 0xFFu) == 0xFFu))
            ? null
            : InkCanvas.Mask(Layers(drawn, ShapeTransform.Identity, grid), grid, Governor, any: true);
        if (relief is not { } raised)
        {
            Shade(painted, covered, lighting, static _ => default);
            return Painted(painted, grid, ink);
        }

        double width = raised.Bevel.Width / EmuPerPoint;
        double rise = (double)raised.Bevel.Height / raised.Bevel.Width;
        double least = EdgePixel / grid.PerPoint;
        List<EdgeDistances> parts =
            [.. raised.Parts.Select(part => EdgeDistances.Of(part.Edges, grid, Governor, Covered(part.Along))).OfType<EdgeDistances>()];
        byte[] alpha = painted.Alpha!;
        Shade(painted, covered, lighting, at =>
        {
            (double distance, double outX, double outY) = (double.NegativeInfinity, 0.0, 0.0);
            foreach (EdgeDistances part in parts)
            {
                (double Distance, double OutX, double OutY) here = part.At(at % grid.Width, at / grid.Width);
                if (here.Distance > distance)
                {
                    (distance, outX, outY) = here;
                }
            }

            double pixels = distance * grid.PerPoint;
            if (cuts && pixels < 0.5)
            {
                alpha[at] = (byte)((alpha[at] * Math.Clamp(pixels + 0.5, 0.0, 1.0)) + 0.5);
            }

            if (pixels < -1.0 || distance >= width)
            {
                return default;
            }

            double slope = rise * BevelProfiles.SlopeAt(raised.Bevel.Preset, Math.Max(distance, least) / width);
            return (outX * slope, outY * slope);
        });

        return Painted(painted, grid, ink);

        // The edges of a line that turns in less than half its width run on inside of it.
        float[]? Covered(IrStrokePathOp? along)
        {
            if (along is null)
            {
                return null;
            }

            var outline = new InkOutline();
            StrokeOutline.Add(outline, along, grid.FromSheet);
            return InkCanvas.Mask([new InkLayer(outline, Rgba.Black)], grid, Governor);
        }
    }

    /// <summary>Puts the light on pixels.</summary>
    /// <param name="pixels">The pixels, which change.</param>
    /// <param name="covered">How far each is covered at all, or null where the face lets nothing through.</param>
    /// <param name="lighting">The light.</param>
    /// <param name="slopeAt">How steeply the face falls at a pixel, to the right and down.</param>
    private void Shade(DecodedImage pixels, float[]? covered, FaceLighting lighting, Func<int, (double X, double Y)> slopeAt)
    {
        byte[] rgb = pixels.Rgb;
        byte[] alpha = pixels.Alpha!;
        for (int at = 0; at < alpha.Length; at++)
        {
            if (at % pixels.Width == 0)
            {
                Governor.Checkpoint(PipelineStage.Layout);
            }

            if (alpha[at] == 0)
            {
                continue;
            }

            double strength = covered is null ? 1.0 : Math.Clamp(alpha[at] / 255.0 / Math.Max(covered[at], 1e-3f), 1.0 / 255.0, 1.0);
            (double x, double y) = slopeAt(at);
            (rgb[at * 3], rgb[(at * 3) + 1], rgb[(at * 3) + 2]) =
                lighting.At(rgb[at * 3], rgb[(at * 3) + 1], rgb[(at * 3) + 2], strength, x, y);
        }
    }

    private static IEnumerable<ShapeStrokeOp> LinesOf(List<ShapePaintOp> drawn) =>
        drawn.Select(static op => op is ShapeSampledOp { Line: { } along } ? along : op).OfType<ShapeStrokeOp>();

    /// <summary>Whether a run of a path ends somewhere else than it began.</summary>
    private static bool HasOpenRun(ImmutableArray<IrPathSeg> path) =>
        path.Count(static segment => segment.Cmd == 'M') > path.Count(static segment => segment.Cmd == 'Z');

    private static ShapePaintOp Flatly(ShapePaintOp op, FaceLighting lighting) => op switch
    {
        ShapeFillOp fill => fill with { Rgba = lighting.Level(new Rgba(fill.Rgba)).Value },
        ShapeStrokeOp stroke => stroke with { Style = stroke.Style with { Rgba = lighting.Level(new Rgba(stroke.Style.Rgba)).Value } },
        _ => op,
    };

    /// <summary>A line of a raised body has pointed corners, no gaps, and is no double one where it goes around a face (measured).</summary>
    private static ShapePaintOp Mitred(ShapePaintOp op, bool keepsStrips)
    {
        return op switch
        {
            ShapeStrokeOp stroke => Line(stroke),
            ShapeSampledOp { Line: { } line } sampled => sampled with { Line = Line(line) },
            _ => op,
        };

        ShapeStrokeOp Line(ShapeStrokeOp stroke) => stroke with
        {
            Style = stroke.Style with
            {
                Join = IrLineJoin.Miter,
                DashPt = [],
                Bands = keepsStrips ? stroke.Style.Bands : [],
            },
        };
    }

    /// <summary>Where a filled path of a body ends, and how far the line along it goes on.</summary>
    private static IEnumerable<BodyEdge> Around(ShapeSubpath subpath, List<ShapePaintOp> drawn)
    {
        double beyond = LinesOf(drawn)
            .Where(line => line.Segments == subpath.Segments)
            .Select(static line => line.Style.WidthPt / 2.0)
            .FirstOrDefault();
        return StrokeOutline.Runs(subpath.Segments).Select(run => new BodyEdge(run.Points, run.Closed, beyond));
    }

    /// <summary>Where one piece of a line ends: its shaft, or one of its heads.</summary>
    private static List<BodyEdge> Ends(IrOp drawn)
    {
        ImmutableArray<IrPathSeg> path = drawn switch
        {
            IrStrokePathOp stroke => StrokeOutline.Strips(stroke, [new StrokeBand(0.0, 1.0)]),
            IrFillPathOp fill => [.. fill.Path],
            _ => [],
        };
        return [.. StrokeOutline.Runs(path).Select(static run => new BodyEdge(run.Points, Closes: true, 0.0))];
    }
}
