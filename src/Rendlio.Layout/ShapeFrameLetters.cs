using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <content>FS-19 §7.7: letters drawn as outlines, with a fill, a line and effects of their own.</content>
internal sealed partial class ShapeFramePainter
{
    /// <summary>What the shadow and the reflection of a shape show of its text.</summary>
    /// <param name="Letters">What prints of its letters, with the effects of their runs (measured).</param>
    /// <param name="Band">How far the text reaches where the reflection fades.</param>
    private sealed record ShownText(List<ShapePaintOp> Letters, ShapeFillOp Band);

    /// <summary>What the letters of a body draw, beneath the text that is written there.</summary>
    /// <param name="letters">The letters.</param>
    /// <param name="clip">Where the frame cuts them (§7.4), or null.</param>
    /// <param name="pages">How many pages draw them, or null where nobody counts.</param>
    /// <param name="where">The location the shape's own entries are written at.</param>
    /// <returns>What is drawn, and what the shadow and the reflection of the shape show, or null where they show no letter.</returns>
    private (ImmutableArray<ShapePaintOp> Drawn, ShownText? Shown) Lettered(
        LaidLetters letters, ShapeTextClip? clip, LetterPages? pages, ReportLocation where)
    {
        int first = _ops.Count;
        List<ShapePaintOp> thrown = [];
        foreach (LetterGroup group in letters.Groups)
        {
            int from = _ops.Count;
            Letters(group, letters, clip, pages, where);
            if (group.Written)
            {
                thrown.AddRange(_ops.Skip(from));
                _ops.RemoveRange(from, _ops.Count - from);
                continue;
            }

            // What of a run's effects has no rule is the text's to report (ShapeTextRule.TextEffects).
            // They turn with the letters, whatever @rotWithShape says (measured).
            ShapeEffects effects = group.Look.Effects ?? ShapeEffects.None;
            effects = effects with
            {
                HasOtherEffect = false,
                Shadow = effects.Shadow is { } shadow ? shadow with { RotatesWithShape = true } : null,
                Reflection = effects.Reflection is { } reflection ? reflection with { RotatesWithShape = true } : null,
            };
            IrRect box = group.Box;
            List<ShapePaintOp> looks = Looks(
                from,
                effects,
                EffectInks(effects, _ops.Count > from, where),
                ShapeTransform.Compose(letters.ToSheet, ShapeTransform.Box(box)),
                box,
                new FrameBody([], 0, Filled: true, Letters: true),
                group.Mirror,
                again: letters.Thrown);
            if (letters.Thrown)
            {
                // The pixels of these are kept until the shape's own effects are painted.
                thrown.AddRange(looks);
                Pictures.Images.Edits.Keeping(
                    looks.OfType<ShapePictureOp>().Sum(static op => op.Picture is PictureFramePlan { Image: var image } ? (long)image.Width * image.Height : 0),
                    Governor);
            }
        }

        ImmutableArray<ShapePaintOp> drawn = [.. _ops.Skip(first)];
        _ops.RemoveRange(first, drawn.Length);
        if (!letters.Thrown)
        {
            return (drawn, null);
        }

        // Measured: the letters are cut at the frame first, and what is left of them is moved or mirrored. A reflection fades
        // along the whole text all the same.
        var band = new ShapeFillOp(PathTransform.Apply(Rectangle(letters.Band), letters.ToSheet), Rgba.Black.Value);
        List<ShapePaintOp> shown = [.. thrown.Select(op => Cut(op, clip)).OfType<ShapePaintOp>().Select(static op => op with { OfLetters = true })];
        return (drawn, shown.Count > 0 ? new ShownText(shown, band) : null);
    }

    /// <summary>What the frame of a text leaves of something that is drawn for it, or null where it leaves nothing.</summary>
    private static ShapePaintOp? Cut(ShapePaintOp op, ShapeTextClip? clip)
    {
        if (clip is not { } at)
        {
            return op;
        }

        if (ShapeFramePlan.InkOf([op]) is not { } ink || ShapeFramePlan.Within(ink, at) is null)
        {
            return null;
        }

        if (!ShapeFramePlan.IsCut(ink, at))
        {
            return op;
        }

        return op switch
        {
            ShapePictureOp { Ink: { } shown } => Cut(shown, clip),
            ShapeFillOp fill => Filled(fill.Segments, fill.Rgba),
            ShapeStrokeOp stroke => Filled(Covered(stroke), stroke.Style.Rgba),
            ShapeSampledOp { Line: { } line } along => Kept(Covered(line), at) is { IsEmpty: false } rest ? along with { Cut = rest, Line = null } : null,
            ShapeSampledOp sampled => Kept(sampled.Cut, at) is { IsEmpty: false } rest ? sampled with { Cut = rest } : null,
            _ => op,
        };

        ShapeFillOp? Filled(ImmutableArray<IrPathSeg> path, uint rgba) => Kept(path, at) is { IsEmpty: false } rest ? new ShapeFillOp(rest, rgba) : null;

        // A line as what it covers.
        static ImmutableArray<IrPathSeg> Covered(ShapeStrokeOp stroke) =>
        [
            .. ShapeFramePlan.Drawn(stroke).SelectMany(static drawn => drawn switch
            {
                IrStrokePathOp line => StrokeOutline.Strips(line, [new StrokeBand(0.0, 1.0)]),
                IrFillPathOp fill => fill.Path,
                _ => (IEnumerable<IrPathSeg>)[],
            }),
        ];
    }

    /// <summary>The part of a path that lies within a text's clip. A letter that the clip leaves whole keeps its curves.</summary>
    private static ImmutableArray<IrPathSeg> Kept(ImmutableArray<IrPathSeg> path, ShapeTextClip clip)
    {
        ImmutableArray<HalfPlane>.Builder sides = ImmutableArray.CreateBuilder<HalfPlane>();
        if (clip.Horizontal)
        {
            sides.Add(new HalfPlane(1.0, 0.0, clip.Rect.X));
            sides.Add(new HalfPlane(-1.0, 0.0, -(clip.Rect.X + clip.Rect.W)));
        }

        if (clip.Vertical)
        {
            sides.Add(new HalfPlane(0.0, 1.0, clip.Rect.Y));
            sides.Add(new HalfPlane(0.0, -1.0, -(clip.Rect.Y + clip.Rect.H)));
        }

        ImmutableArray<HalfPlane> region = sides.ToImmutable();
        ImmutableArray<IrPathSeg>.Builder kept = ImmutableArray.CreateBuilder<IrPathSeg>();
        for (int from = 0, next; from < path.Length; from = next)
        {
            next = from + 1;
            while (next < path.Length && path[next].Cmd != 'M')
            {
                next++;
            }

            ImmutableArray<IrPathSeg> run = path[from..next];
            if (!PathBounds.TryMeasure(run, out IrRect bounds) || ShapeFramePlan.Within(bounds, clip) is null)
            {
                continue;
            }

            kept.AddRange(!ShapeFramePlan.IsCut(bounds, clip)
                ? run
                : Segments(
                    [
                        .. BezierFlattening.Flatten(run, BezierFlattening.TolerancePt)
                            .Select(polygon => PolygonClip.Clip(polygon, region))
                            .Where(static polygon => !polygon.IsEmpty),
                    ],
                    ShapeTransform.Identity));
        }

        return kept.ToImmutable();
    }

    /// <summary>The fill and the line of letters of one look.</summary>
    /// <param name="group">The letters.</param>
    /// <param name="letters">All letters of the text.</param>
    /// <param name="clip">Where the frame cuts them, or null.</param>
    /// <param name="pages">How many pages draw them, or null where nobody counts.</param>
    /// <param name="where">The location the shape's own entries are written at.</param>
    private void Letters(LetterGroup group, LaidLetters letters, ShapeTextClip? clip, LetterPages? pages, ReportLocation where)
    {
        ShapeTransform toSheet = letters.ToSheet;
        LetterLook look = group.Look;
        ImmutableArray<ShapeSubpath> local = [new ShapeSubpath(group.Outline, GeometryPathFill.Norm, Stroke: true)];
        ImmutableArray<ShapeSubpath> placed = PathTransform.Apply(local, toSheet);
        if (look.Fill is ShapeFill.Gradient gradient)
        {
            // A gradient turns with the letters, whatever its @rotWithShape says, and that of their line does too (measured).
            Gradient(gradient, new FillGround(local, group.Box, toSheet), geometry: null, placed, where);
        }
        else if (look.Fill is ShapeFill.Pattern pattern && Patterned(pattern, where) is { } tiles)
        {
            Sampled(placed, tiles);
        }
        else if ((look.Fill is null ? look.Rgba : Fill(look.Fill, where)) is uint rgba && (rgba & 0xFFu) != 0)
        {
            _ops.Add(new ShapeFillOp(placed[0].Segments, rgba));
        }

        if (look.Line is not { } line || Stroke(line, geometry: null, toSheet, where) is not { } stroke)
        {
            return;
        }

        // Letters have no ends for an arrow to sit on.
        stroke = stroke with { Head = null, Tail = null };
        (uint? ink, InkSource? source) = LineInk(
            line.Fill is ShapeFill.Gradient along ? along with { RotateWithShape = true } : line.Fill,
            stroke,
            [local[0].Segments],
            [placed[0].Segments],
            toSheet,
            geometry: null,
            where);

        ShapeStrokeOp around = Stripped(new ShapeStrokeOp(placed[0].Segments, stroke, Ends: false), pages?.Places(group, toSheet) ?? [(0.0, 0.0)], where);

        // A page writes a dashed line as a line and its dashes. What paints it or cuts it makes an outline of every dash. Those of a
        // compound line are counted.
        if (around.Style.Bands.IsEmpty
            && (source is not null || letters.Thrown || look.Effects is { HasDrawn: true })
            && !stroke.DashPt.IsDefaultOrEmpty
            && _pictures?.Images.Edits.Cut(
                pages?.Dashes(group, toSheet, stroke.DashPt, letters.Thrown ? clip : null) ?? StrokeOutline.Pieces(placed[0].Segments, stroke.DashPt)) == false)
        {
            around = around with { Style = around.Style with { DashPt = [] } };
            Note(Rule.ManyStrips, FeatureStatus.Approximated);
            Warn(
                ShapeWarnings.LineApproximated,
                [where.ObjectId ?? string.Empty, "the line around letters drawn without its dashes, as the workbook has more corners and dashes of such lines than are drawn"],
                where);
        }

        Draw(around, ink, source);
    }
}
