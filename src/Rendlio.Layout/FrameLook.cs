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
/// <param name="Scale">What the sheet is printed at.</param>
internal readonly record struct FrameLook(
    string Ink,
    ShapeEffects Effects,
    uint? Shadow,
    uint? InnerShadow,
    uint? Glow,
    ShapeTransform Place,
    IrRect Box,
    double Scale)
{
    /// <summary>The digest of what a frame draws before its effects.</summary>
    /// <param name="ops">What it draws.</param>
    /// <returns>The digest, or null where something of it cannot be told from another by what it states.</returns>
    internal static string? DigestOf(IReadOnlyList<ShapePaintOp> ops)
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

    private static void Describe(BinaryWriter to, IrRect rect)
    {
        to.Write(rect.X);
        to.Write(rect.Y);
        to.Write(rect.W);
        to.Write(rect.H);
    }
}
