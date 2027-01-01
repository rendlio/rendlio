namespace Rendlio.Ir;

/// <summary>
/// The JSON <c>op</c> discriminator tokens of the IR 1.0 op table (FS-08 §3.1).
/// </summary>
public static class IrOpNames
{
    /// <summary>Discriminator of <see cref="IrSaveOp"/>.</summary>
    public const string Save = "save";

    /// <summary>Discriminator of <see cref="IrRestoreOp"/>.</summary>
    public const string Restore = "restore";

    /// <summary>Discriminator of <see cref="IrClipRectOp"/>.</summary>
    public const string ClipRect = "clipRect";

    /// <summary>Discriminator of <see cref="IrFillRectOp"/>.</summary>
    public const string FillRect = "fillRect";

    /// <summary>Discriminator of <see cref="IrLineOp"/>.</summary>
    public const string Line = "line";

    /// <summary>Discriminator of <see cref="IrFillPathOp"/>.</summary>
    public const string FillPath = "fillPath";

    /// <summary>Discriminator of <see cref="IrStrokePathOp"/>.</summary>
    public const string StrokePath = "strokePath";

    /// <summary>Discriminator of <see cref="IrTextOp"/>.</summary>
    public const string Text = "text";

    /// <summary>Discriminator of <see cref="IrImageOp"/>.</summary>
    public const string Image = "image";
}

/// <summary>
/// One paint operation. The hierarchy is closed: IR 1.0 has exactly the nine ops of the
/// FS-08 §3.1 table, and consumers may switch over them exhaustively. An unknown <c>op</c>
/// token in JSON is rejected by the reader rather than skipped (FS-08 §3.1: emitters must
/// reject unknown ops, fail fast).
/// </summary>
public abstract record IrOp
{
    private protected IrOp()
    {
    }

    /// <summary>The JSON <c>op</c> discriminator of this operation; one of <see cref="IrOpNames"/>.</summary>
    public abstract string Op { get; }
}

/// <summary>Pushes graphics state. The IR has no transforms, so the state is the clip only.</summary>
public sealed record IrSaveOp : IrOp
{
    /// <inheritdoc/>
    public override string Op => IrOpNames.Save;
}

/// <summary>Pops graphics state. Must balance <see cref="IrSaveOp"/> within the page.</summary>
public sealed record IrRestoreOp : IrOp
{
    /// <inheritdoc/>
    public override string Op => IrOpNames.Restore;
}

/// <summary>Intersects the current clip with a rectangle. Only legal inside a save/restore pair.</summary>
/// <param name="Rect">The clip rectangle, pt.</param>
public sealed record IrClipRectOp(IrRect Rect) : IrOp
{
    /// <inheritdoc/>
    public override string Op => IrOpNames.ClipRect;
}

/// <summary>Axis-aligned fill: cell fills, page background, data bars.</summary>
/// <param name="Rect">The rectangle to fill, pt.</param>
/// <param name="Rgba">Fill color as 0xRRGGBBAA (FS-08 §4).</param>
public sealed record IrFillRectOp(IrRect Rect, uint Rgba) : IrOp
{
    /// <inheritdoc/>
    public override string Op => IrOpNames.FillRect;

    /// <summary>
    /// The picture the rectangle is filled with, or <see langword="null"/> for one colour. A document
    /// that has one is IR 1.2 (<see cref="IrJson.VersionOf"/>).
    /// </summary>
    public IrTile? Tile { get; init; }
}

/// <summary>A stroked segment: borders and gridlines.</summary>
/// <param name="X1">Start x, pt.</param>
/// <param name="Y1">Start y, pt.</param>
/// <param name="X2">End x, pt.</param>
/// <param name="Y2">End y, pt.</param>
/// <param name="Rgba">Stroke color as 0xRRGGBBAA (FS-08 §4).</param>
/// <param name="WidthPt">Stroke width, pt.</param>
/// <param name="Dash">On/off dash lengths in pt, or <see langword="null"/> for a solid stroke.</param>
public sealed record IrLineOp(
    double X1,
    double Y1,
    double X2,
    double Y2,
    uint Rgba,
    double WidthPt,
    IReadOnlyList<double>? Dash = null) : IrOp
{
    /// <inheritdoc/>
    public override string Op => IrOpNames.Line;
}

/// <summary>A filled path: charts, CF icons, pattern fills.</summary>
/// <param name="Path">Path segments in the FS-08 §3.1 SVG subset.</param>
/// <param name="Rgba">Fill color as 0xRRGGBBAA (FS-08 §4).</param>
/// <param name="FillRule">Winding rule.</param>
public sealed record IrFillPathOp(
    IReadOnlyList<IrPathSeg> Path,
    uint Rgba,
    IrFillRule FillRule) : IrOp
{
    /// <inheritdoc/>
    public override string Op => IrOpNames.FillPath;

    /// <summary>
    /// The picture the path is filled with, or <see langword="null"/> for one colour. A document that has
    /// one is IR 1.2 (<see cref="IrJson.VersionOf"/>).
    /// </summary>
    public IrTile? Tile { get; init; }
}

/// <summary>A stroked path: chart series lines, leader lines.</summary>
/// <param name="Path">Path segments in the FS-08 §3.1 SVG subset.</param>
/// <param name="Rgba">Stroke color as 0xRRGGBBAA (FS-08 §4).</param>
/// <param name="WidthPt">Stroke width, pt.</param>
/// <param name="Dash">On/off dash lengths in pt, or <see langword="null"/> for a solid stroke.</param>
/// <param name="Cap">End-cap style; default <see cref="IrLineCap.Butt"/>.</param>
/// <param name="Join">Join style; default <see cref="IrLineJoin.Miter"/>.</param>
public sealed record IrStrokePathOp(
    IReadOnlyList<IrPathSeg> Path,
    uint Rgba,
    double WidthPt,
    IReadOnlyList<double>? Dash = null,
    IrLineCap Cap = IrLineCap.Butt,
    IrLineJoin Join = IrLineJoin.Miter) : IrOp
{
    /// <inheritdoc/>
    public override string Op => IrOpNames.StrokePath;
}

/// <summary>
/// One shaped run of a single font, size, color and direction. The pen starts at
/// (<paramref name="XPt"/>, <paramref name="YBaselinePt"/>) — the baseline, not the ascender.
/// </summary>
/// <param name="FontId">Index into <see cref="DocumentIr.Fonts"/>.</param>
/// <param name="SizePt">Em size, pt.</param>
/// <param name="Rgba">Text color as 0xRRGGBBAA (FS-08 §4).</param>
/// <param name="XPt">Pen origin x, pt.</param>
/// <param name="YBaselinePt">Pen origin y on the baseline, pt.</param>
/// <param name="Dir">Base direction; glyphs are already in visual order.</param>
/// <param name="Unicode">The logical-order string of exactly this run, for ToUnicode CMaps and text diffs (FS-08 §2 rule 3).</param>
/// <param name="Glyphs">The shaped glyphs in visual order.</param>
public sealed record IrTextOp(
    int FontId,
    double SizePt,
    uint Rgba,
    double XPt,
    double YBaselinePt,
    IrTextDirection Dir,
    string Unicode,
    IReadOnlyList<IrGlyph> Glyphs) : IrOp
{
    /// <inheritdoc/>
    public override string Op => IrOpNames.Text;
}

/// <summary>Draws an image scaled into a rectangle; aspect ratio is handled upstream.</summary>
/// <param name="ImageId">Index into <see cref="DocumentIr.Images"/>.</param>
/// <param name="Rect">Destination rectangle, pt.</param>
public sealed record IrImageOp(int ImageId, IrRect Rect) : IrOp
{
    /// <inheritdoc/>
    public override string Op => IrOpNames.Image;
}
