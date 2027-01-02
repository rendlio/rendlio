using System.Diagnostics.CodeAnalysis;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>What an <c>a:prstTxWarp</c> does with the letters of a body (FS-19 §7.7).</summary>
internal enum TextWarpKind
{
    /// <summary>Nothing: none is stated, or one that is not followed.</summary>
    None,

    /// <summary>The block of the lines is bent between pairs of paths.</summary>
    Envelope,

    /// <summary><c>textArchUp</c>: each letter stands on a path, the last line on the one the warp states.</summary>
    ArchUp,

    /// <summary><c>textArchDown</c>: the first line stands on it.</summary>
    ArchDown,

    /// <summary><c>textCircle</c>: as <see cref="ArchUp"/>, around.</summary>
    Circle,

    /// <summary><c>textButton</c>: three paths, with lines on each.</summary>
    Button,
}

/// <summary>
/// The text warps of <c>ST_TextShapeType</c>: <c>spec/drawing/text-warps.json</c> as an embedded resource, held as
/// <see cref="PresetGeometryTable"/> holds the shapes.
/// </summary>
internal static class TextWarps
{
    /// <summary>The asset's resource name, pinned by the <c>LogicalName</c> in this project's csproj.</summary>
    internal const string ResourceName = "Rendlio.Layout.text-warps.json";

    /// <summary>The path the asset is committed at, for error messages and for the tests.</summary>
    internal const string SourcePath = "spec/drawing/text-warps.json";

    /// <summary>The table, parsed.</summary>
    internal static PresetGeometryAsset Asset => Bundled.Value;

    /// <summary>Whether a body states a warp at all, one that is followed or not.</summary>
    /// <param name="properties">The body's properties.</param>
    internal static bool IsStated(BodyProperties properties) => properties.Warp is { } warp && warp.Name != ShapeTextRules.NoWarp;

    /// <summary>What a body's warp does with its letters.</summary>
    /// <param name="properties">The body's properties.</param>
    /// <returns>
    /// The kind. <see cref="TextWarpKind.None"/> for a name the standard does not have, and for a vertical text along a
    /// path, whose place nobody measured.
    /// </returns>
    internal static TextWarpKind KindOf(BodyProperties properties)
    {
        if (!IsStated(properties))
        {
            return TextWarpKind.None;
        }

        TextWarpKind kind = properties.Warp!.Name switch
        {
            "textArchUp" => TextWarpKind.ArchUp,
            "textArchDown" => TextWarpKind.ArchDown,
            "textCircle" => TextWarpKind.Circle,
            "textButton" => TextWarpKind.Button,
            { } name => Asset.TryGet(name, out _) ? TextWarpKind.Envelope : TextWarpKind.None,
        };
        return kind > TextWarpKind.Envelope && ShapeTextRules.VerticalOf(properties) != TextVertical.Horizontal
            ? TextWarpKind.None
            : kind;
    }

    /// <summary>The definition of a warp, its arcs as Excel takes them.</summary>
    /// <param name="name">The <c>@prst</c>.</param>
    /// <param name="definition">The definition, or null when no warp has this name.</param>
    /// <remarks>
    /// Measured: the angles of the eight round ones are the parameter of the ellipse, and not angles on the page, and the
    /// ellipse stands about the middle of the box. In the standard's words the arc begins where its <c>moveTo</c> put the
    /// pen, by angles on the page, which is the same for a box as high as it is wide and for no other.
    /// </remarks>
    internal static bool TryGet(string name, [NotNullWhen(true)] out PresetGeometryDefinition? definition)
    {
        if (!Asset.TryGet(name, out definition))
        {
            return false;
        }

        if (name is "textArchUp" or "textArchDown" or "textCircle" or "textButton"
            or "textArchUpPour" or "textArchDownPour" or "textCirclePour" or "textButtonPour")
        {
            definition = definition with { ArcsAboutTheMiddle = true };
        }

        return true;
    }

    private static class Bundled
    {
        internal static PresetGeometryAsset Value { get; } =
            PresetGeometryAsset.Parse(PresetGeometryTable.ReadResource(ResourceName, SourcePath), SourcePath);
    }
}
