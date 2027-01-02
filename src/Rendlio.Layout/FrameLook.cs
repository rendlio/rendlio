using System.Collections.Immutable;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// Everything the pixels of a frame follow from. A frame that agrees with an earlier one in all of it is not painted
/// again: the logo at the same place of every sheet costs one picture (FS-12 §5).
/// </summary>
/// <param name="Ink">What the frame draws, as a digest.</param>
/// <param name="Effects">Its effects, without their colours.</param>
/// <param name="Shadow">The colour of its shadow, or null.</param>
/// <param name="InnerShadow">The colour of its inner shadow, or null.</param>
/// <param name="Glow">The colour of its glow, or null.</param>
/// <param name="Place">What takes its box to the sheet.</param>
/// <param name="Box">The box.</param>
/// <param name="Mirror">What its reflection is turned down from, where that is not its ink.</param>
/// <param name="Scale">What the sheet is printed at.</param>
/// <param name="Turned">What the frame is turned by without its mirrors, which <paramref name="Place"/> does not tell: its light follows it.</param>
/// <param name="Filled">Whether the frame has a fill.</param>
/// <param name="Letters">Whether it is letters.</param>
internal readonly record struct FrameLook(
    string Ink,
    ShapeEffects Effects,
    uint? Shadow,
    uint? InnerShadow,
    uint? Glow,
    ShapeTransform Place,
    IrRect Box,
    IrRect? Mirror,
    double Scale,
    long Turned,
    bool Filled,
    bool Letters)
{
    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(
        Ink.GetHashCode(StringComparison.Ordinal),
        HashOf(Effects),
        (int)(Shadow ?? 0),
        (int)(InnerShadow ?? 0),
        (int)(Glow ?? 0),
        HashOf(Place),
        KeyHash.Of(Box.X),
        KeyHash.Of(Box.Y),
        KeyHash.Of(Box.W),
        KeyHash.Of(Box.H),
        Mirror is { } mirror ? KeyHash.Of(KeyHash.Of(mirror.X), KeyHash.Of(mirror.Y), KeyHash.Of(mirror.W), KeyHash.Of(mirror.H)) : 0,
        KeyHash.Of(Scale),
        KeyHash.Of(Turned),
        (Filled ? 1 : 0) | (Letters ? 2 : 0));

    /// <summary>The digest of what a frame draws before its effects.</summary>
    /// <param name="ops">What it draws.</param>
    /// <param name="outline">The outline of a frame whose looks follow from that as well, else none.</param>
    /// <param name="text">The letters on it that its shadow and its reflection show, or null for none.</param>
    /// <returns>The digest, or null where something of it cannot be told from another by what it states.</returns>
    internal static string? DigestOf(
        IReadOnlyList<ShapePaintOp> ops, ImmutableArray<ShapeSubpath> outline = default, IReadOnlyList<ShapePaintOp>? text = null)
    {
        using var stated = new MemoryStream();
        using var to = new BinaryWriter(stated);
        foreach (ShapePaintOp op in ops)
        {
            if (!Describe(to, op))
            {
                return null;
            }
        }

        foreach (ShapeSubpath subpath in outline.IsDefault ? [] : outline)
        {
            to.Write('O');
            to.Write(subpath.Extruded);
            Describe(to, subpath.Segments);
        }

        foreach (ShapePaintOp letters in text ?? [])
        {
            to.Write('T');
            if (!Describe(to, letters))
            {
                return null;
            }
        }

        to.Flush();
        return Convert.ToHexString(SHA256.HashData(stated.ToArray()));
    }

    /// <summary>The effects without the colours the file names, which <see cref="FrameLook"/> holds as they come out.</summary>
    /// <param name="effects">The effects.</param>
    /// <returns>The rest of them.</returns>
    internal static ShapeEffects Colourless(ShapeEffects effects) => effects with
    {
        Shadow = effects.Shadow is { } shadow ? shadow with { Color = null } : null,
        InnerShadow = effects.InnerShadow is { } inner ? inner with { Color = null } : null,
        Glow = effects.Glow is { } glow ? glow with { Color = null } : null,
    };

    /// <summary>Writes the six numbers of a transform.</summary>
    /// <param name="to">Where to.</param>
    /// <param name="transform">The transform.</param>
    internal static void Describe(BinaryWriter to, ShapeTransform transform)
    {
        to.Write(transform.A);
        to.Write(transform.B);
        to.Write(transform.C);
        to.Write(transform.D);
        to.Write(transform.E);
        to.Write(transform.F);
    }

    private static bool Describe(BinaryWriter to, ShapePaintOp op)
    {
        switch (op)
        {
            case ShapeFillOp fill:
                to.Write('F');
                Describe(to, fill.Segments);
                to.Write(fill.Rgba);
                return true;

            case ShapeStrokeOp stroke:
                to.Write('S');
                Describe(to, stroke.Segments);
                Describe(to, stroke.Style);
                to.Write(stroke.Ends);
                return true;

            case ShapeSampledOp sampled:
                to.Write('I');
                Describe(to, sampled.Cut);
                to.Write((int)sampled.Shade);
                to.Write(sampled.Line is not null);
                return (sampled.Line is not { } line || Describe(to, line)) && sampled.Source.Describe(to);

            case ShapePictureOp { Picture: PictureFramePlan plan, Ink: { } ink } picture:
                to.Write('P');
                to.Write(plan.Image.PartName);
                Describe(to, plan.SheetRect);
                Describe(to, picture.Box);
                return Describe(to, ink);

            default:
                return false;
        }
    }

    private static void Describe(BinaryWriter to, ImmutableArray<IrPathSeg> path)
    {
        to.Write(path.Length);
        foreach (IrPathSeg segment in path)
        {
            to.Write(segment.Cmd);
            foreach (double number in segment.Args)
            {
                to.Write(number);
            }
        }
    }

    private static void Describe(BinaryWriter to, ShapeStrokeStyle style)
    {
        to.Write(style.Rgba);
        to.Write(style.WidthPt);
        ImmutableArray<double> dash = style.DashPt.IsDefault ? [] : style.DashPt;
        to.Write(dash.Length);
        foreach (double length in dash)
        {
            to.Write(length);
        }

        to.Write(style.Bands.Length);
        foreach (StrokeBand band in style.Bands)
        {
            to.Write(band.From);
            to.Write(band.To);
        }

        to.Write((int)style.Cap);
        to.Write((int)style.Join);
        Describe(to, style.Head);
        Describe(to, style.Tail);
    }

    private static void Describe(BinaryWriter to, ShapeArrowhead? head)
    {
        to.Write(head is not null);
        if (head is { } drawn)
        {
            to.Write((int)drawn.Type);
            to.Write((int)drawn.Width);
            to.Write((int)drawn.Length);
        }
    }

    /// <summary>The hash of effects without their colours.</summary>
    /// <param name="effects">The effects. Distances, radii and bevels are whole numbers of 64 bits, and a file may state any of them.</param>
    internal static int HashOf(ShapeEffects effects) => KeyHash.Of(
        HashCode.Combine(effects.HasOtherEffect, effects.HasScene3D, effects.HasShape3D),
        HashOf(effects.Shadow),
        HashOf(effects.InnerShadow),
        effects.Glow is { } glow ? KeyHash.Of(glow.Radius) : 0,
        effects.SoftEdge is { } edge ? KeyHash.Of(edge) : 0,
        effects.Reflection is { } mirrored
            ? KeyHash.Of(
                KeyHash.Of(mirrored.BlurRadius),
                mirrored.StartAlpha,
                mirrored.StartPosition,
                mirrored.EndAlpha,
                mirrored.EndPosition,
                KeyHash.Of(mirrored.Distance),
                mirrored.Direction,
                mirrored.ScaleY,
                (int)mirrored.Alignment,
                mirrored.RotatesWithShape ? 1 : 0)
            : 0,
        effects.Light is { } light ? KeyHash.Of((int)light.Rig, light.Direction, light.Latitude, light.Longitude, light.Revolution) : 0,
        effects.Depth is { } depth
            ? KeyHash.Of(
                (int)depth.Material,
                depth.Solid ? 1 : 0,
                depth.Bevel is { } bevel ? KeyHash.Of(KeyHash.Of(bevel.Width), KeyHash.Of(bevel.Height), (int)bevel.Preset) : 0)
            : 0);

    private static int HashOf(ShapeShadow? shadow) => shadow is null
        ? 0
        : KeyHash.Of(
            KeyHash.Of(shadow.BlurRadius),
            KeyHash.Of(shadow.Distance),
            shadow.Direction,
            shadow.ScaleX,
            shadow.ScaleY,
            shadow.SkewX,
            shadow.SkewY,
            (int)shadow.Alignment,
            shadow.RotatesWithShape ? 1 : 0);

    private static int HashOf(ShapeTransform place) => KeyHash.Of(
        KeyHash.Of(place.A), KeyHash.Of(place.B), KeyHash.Of(place.C), KeyHash.Of(place.D), KeyHash.Of(place.E), KeyHash.Of(place.F));

    private static void Describe(BinaryWriter to, IrRect rect)
    {
        to.Write(rect.X);
        to.Write(rect.Y);
        to.Write(rect.W);
        to.Write(rect.H);
    }
}
