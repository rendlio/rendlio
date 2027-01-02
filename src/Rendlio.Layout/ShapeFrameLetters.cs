using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <content>FS-19 §7.7: letters drawn as outlines, with a fill, a line and effects of their own.</content>
internal sealed partial class ShapeFramePainter
{
    /// <summary>What the shadow and the reflection of a shape show of its text.</summary>
    /// <param name="Letters">Every letter of it, with the effects of its run (measured).</param>
    /// <param name="Band">How far the text reaches where the reflection fades.</param>
    private sealed record ShownText(List<ShapePaintOp> Letters, ShapeFillOp Band);

    /// <summary>What the letters of a body draw, beneath the text that is written there.</summary>
    /// <param name="letters">The letters.</param>
    /// <param name="where">The location the shape's own entries are written at.</param>
    /// <returns>What is drawn, and what the shadow and the reflection of the shape show, or null where they show no letter.</returns>
    private (ImmutableArray<ShapePaintOp> Drawn, ShownText? Shown) Lettered(LaidLetters letters, ReportLocation where)
    {
        int first = _ops.Count;
        List<ShapePaintOp> thrown = [];
        foreach (LetterGroup group in letters.Groups)
        {
            int from = _ops.Count;
            Letters(group, letters.ToSheet, where);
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
        var band = new ShapeFillOp(PathTransform.Apply(Rectangle(letters.Band), letters.ToSheet), Rgba.Black.Value);
        return (drawn, letters.Thrown ? new ShownText(thrown, band) : null);
    }

    /// <summary>The fill and the line of letters of one look.</summary>
    private void Letters(LetterGroup group, ShapeTransform toSheet, ReportLocation where)
    {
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
        Draw(new ShapeStrokeOp(placed[0].Segments, stroke, Ends: false), ink, source, where);
    }
}
