using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>What an <c>a:gradFill</c> of a chart states (FS-05 §7.1).</summary>
/// <param name="Stops">
/// The stops in the order of the file, their positions from 0 to 1. One whose position lies outside, or whose
/// colour FS-01 §6.7 gives no reading for, is not among them.
/// </param>
/// <param name="Shading">The <c>a:lin</c> or <c>a:path</c>, or <see langword="null"/> when neither is stated.</param>
/// <param name="TileRect">The <c>a:tileRect</c>, or <see langword="null"/> when it states no side.</param>
public sealed record ChartGradient(IReadOnlyList<GradientStop> Stops, GradientShading? Shading, GradientRectangle? TileRect)
{
    /// <summary>Whether the file states a stop that is not among them.</summary>
    public bool Unread { get; init; }

    /// <inheritdoc/>
    public override int GetHashCode() =>
        KeyHash.Of(Stops.GetHashCode(), Shading?.GetHashCode() ?? 0, TileRect?.GetHashCode() ?? 0, Unread ? 1 : 0);
}

/// <summary>What an <c>a:pattFill</c> of a chart states (FS-05 §7.1).</summary>
/// <param name="Preset"><c>@prst</c> as the file writes it, or <see langword="null"/>.</param>
/// <param name="Foreground">The <c>a:fgClr</c>, or <see langword="null"/>.</param>
/// <param name="Background">The <c>a:bgClr</c>, or <see langword="null"/>.</param>
public sealed record ChartHatch(string? Preset, Rgba? Foreground, Rgba? Background);

/// <summary>What an <c>a:blipFill</c> of a chart states (FS-05 §7.1).</summary>
/// <param name="ImagePartName">
/// The part that holds the picture, or <see langword="null"/> when the package has none: a linked picture, or a
/// relationship that leads nowhere.
/// </param>
/// <param name="Crop">The <c>a:srcRect</c>, or <see langword="null"/> when it states no side.</param>
/// <param name="FillRect">The <c>a:stretch/a:fillRect</c>, or <see langword="null"/> when it states no side.</param>
/// <param name="Tile">The <c>a:tile</c>, or <see langword="null"/> for a picture that is stretched.</param>
/// <param name="Alpha">The <c>a:alphaModFix/@amt</c> in thousandths of a percent, or <see langword="null"/>.</param>
/// <param name="OtherEffects">Whether the <c>a:blip</c> has an effect beside that one, which is not drawn.</param>
public sealed record ChartPicture(
    string? ImagePartName,
    PictureCrop? Crop,
    GradientRectangle? FillRect,
    ChartPictureTile? Tile,
    int? Alpha,
    bool OtherEffects)
{
    /// <summary>
    /// The <c>c:pictureOptions/c:pictureFormat</c> of the bar the picture fills: <c>stretch</c>, <c>stack</c> or
    /// <c>stackScale</c>; or <see langword="null"/>.
    /// </summary>
    public string? Format { get; init; }

    /// <summary>The <c>c:pictureStackUnit</c>: how many units of the value axis one picture stands for.</summary>
    public double? StackUnit { get; init; }

    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(
        HashCode.Combine(ImagePartName, Format, OtherEffects),
        Crop?.GetHashCode() ?? 0,
        FillRect?.GetHashCode() ?? 0,
        Tile?.GetHashCode() ?? 0,
        Alpha ?? -1,
        StackUnit is { } unit ? KeyHash.Of(unit) : 0);
}

/// <summary>An <c>a:tile</c>: a picture at its own size, laid side by side.</summary>
/// <param name="OffsetXPt"><c>@tx</c>, in points.</param>
/// <param name="OffsetYPt"><c>@ty</c>, in points.</param>
/// <param name="ScaleX"><c>@sx</c>; 1 is the picture's own width.</param>
/// <param name="ScaleY"><c>@sy</c>; 1 is the picture's own height.</param>
/// <param name="Alignment"><c>@algn</c> as the file writes it, or <see langword="null"/>.</param>
public sealed record ChartPictureTile(double OffsetXPt, double OffsetYPt, double ScaleX, double ScaleY, string? Alignment)
{
    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(
        KeyHash.Of(OffsetXPt), KeyHash.Of(OffsetYPt), KeyHash.Of(ScaleX), KeyHash.Of(ScaleY), Alignment?.GetHashCode(StringComparison.Ordinal) ?? 0);
}
