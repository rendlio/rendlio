namespace Rendlio.Model;

/// <summary>One <c>a:gs</c> of an <c>a:gsLst</c> (FS-19 §4).</summary>
/// <param name="Position">
/// <c>@pos</c> in thousandths of a percent — <c>ST_PositiveFixedPercentage</c>, so
/// <see cref="DrawingMlColorTransforms.PercentageScale"/> is the far end of the axis. Carried in
/// the file's own unit rather than as a fraction, because §4's banding is stated over the stops
/// and a conversion here would round before the arithmetic that needs the precision.
/// </param>
/// <param name="Color">
/// The stop's colour, or <see langword="null"/> when the stop states none and when the one it
/// states names nothing this module can resolve — the same distinction
/// <see cref="ShapeFill.Solid.Color"/> keeps, and for the same reason.
/// </param>
public readonly record struct GradientStopEntry(int Position, ShapeColor? Color);

/// <summary>
/// A rectangle stated as four percentage insets — an <c>a:fillToRect</c> or an <c>a:tileRect</c>
/// (FS-19 §4).
/// </summary>
/// <param name="Left"><c>@l</c> in thousandths of a percent; <c>0</c> when the attribute is absent.</param>
/// <param name="Top"><c>@t</c>.</param>
/// <param name="Right"><c>@r</c>.</param>
/// <param name="Bottom"><c>@b</c>.</param>
public readonly record struct GradientRectangle(int Left, int Top, int Right, int Bottom);

/// <summary>
/// How an <c>a:gradFill</c>'s stops are laid out — the <c>EG_ShadeProperties</c> choice
/// (FS-19 §4).
/// </summary>
/// <remarks>
/// The hierarchy is closed: <c>a:lin</c> and <c>a:path</c> are the two the schema admits, and a
/// gradient that states neither carries <see langword="null"/> rather than a third kind.
/// </remarks>
public abstract record GradientShading
{
    private protected GradientShading()
    {
    }

    /// <summary><c>a:lin</c> — a gradient along an axis (FS-19 §4's banding axis).</summary>
    /// <param name="Angle"><c>@ang</c>, in 60000ths of a degree clockwise, as <c>@rot</c> is (FS-19 §3).</param>
    /// <param name="Scaled"><c>@scaled</c> — whether the angle is scaled to the shape's bounding box.</param>
    public sealed record Linear(int Angle, bool Scaled) : GradientShading;

    /// <summary><c>a:path</c> — a gradient outward from an inset rectangle (FS-19 §4).</summary>
    /// <param name="Kind">
    /// <c>@path</c>, as written. A raw token rather than an enum: FS-19 §4 names the construct —
    /// "an <c>a:path</c> gradient becomes concentric inset bands toward its <c>fillToRect</c>" —
    /// and states no value set for the attribute, so a reader that declared one would be deciding
    /// which tokens exist on the section's behalf.
    /// </param>
    /// <param name="FillToRect"><c>a:fillToRect</c>, or null when the element states none.</param>
    public sealed record Path(string? Kind, GradientRectangle? FillToRect) : GradientShading;
}

/// <summary>How an <c>a:blipFill</c> places its image — the <c>EG_FillModeProperties</c> choice.</summary>
public enum BlipFillMode
{
    /// <summary>The fill states neither <c>a:stretch</c> nor <c>a:tile</c>.</summary>
    Unspecified,

    /// <summary><c>a:stretch</c>.</summary>
    Stretch,

    /// <summary><c>a:tile</c>.</summary>
    Tile,
}

/// <summary>
/// A shape's fill element, as one of the six kinds <c>EG_FillProperties</c> admits (FS-19 §4).
/// </summary>
/// <remarks>
/// <para>The hierarchy is closed, the same shape <see cref="Fill"/> takes: §4's table has one row
/// per element the schema admits, and a seventh kind would need that table edited first.</para>
/// <para><b><see langword="null"/> is the seventh answer and is not a kind.</b> §4's last row is
/// <em>absent</em> — no fill element at all — which defers to the style matrix. A frame whose
/// <c>a:spPr</c> states no fill and whose <c>xdr:style</c> states no <c>a:fillRef</c> therefore
/// carries a null fill and a null <see cref="StyleMatrixReferences"/>, which is a different fact
/// from <see cref="NoFill"/>: the first says the file stated nothing, the second says it stated
/// "paint nothing".</para>
/// <para><b>Nothing here is painted by this stage.</b> §4's banding, its coverage blend and its
/// <c>approximated</c> entries belong to the front that draws the shape, at the moment it draws it
/// (FS-00 §3 R2). The model carries what the part states.</para>
/// </remarks>
public abstract record ShapeFill
{
    private protected ShapeFill()
    {
    }

    /// <summary><c>a:noFill</c> — the frame paints no fill (FS-19 §4, <c>rendered</c>).</summary>
    public static NoFill Nothing { get; } = new();

    /// <summary><c>a:grpFill</c> — the nearest enclosing group's fill (FS-19 §4, §9.1).</summary>
    public static Group FromGroup { get; } = new();

    /// <summary><c>a:noFill</c>.</summary>
    public sealed record NoFill : ShapeFill;

    /// <summary><c>a:solidFill</c> (FS-19 §4).</summary>
    /// <param name="Color">
    /// The colour, resolved; <c>a:alpha</c> is already in <see cref="Rgba.A"/>. <b>Nullable, and
    /// the null is load-bearing</b>: it means the element was <em>there</em> and its colour named
    /// nothing this module can resolve — an <c>a:schemeClr</c> whose <c>@val</c> names no slot or one
    /// the theme leaves unset, a preset name outside <c>ST_PresetColorVal</c>, or a value outside its
    /// own type. Each of those took its own <b>W2002</b> as it was read and contributed no colour, so a
    /// shape whose only fill is one of them is drawn with no fill. A substituted black would be the one answer no document states, and would be
    /// byte-identical to the record a file spelling <c>&lt;a:srgbClr val="000000"/&gt;</c> produces
    /// — so the painter could not tell them apart and FS-19's own row would be unimplementable.
    /// </param>
    /// <remarks>
    /// <b>Three states, not two.</b> A frame that states no fill element at all carries a null
    /// <see cref="ShapeContent.Fill"/>; one that states <c>a:noFill</c> carries
    /// <see cref="NoFill"/>; one that states <c>a:solidFill</c> over an unresolvable colour carries
    /// this record with a null <paramref name="Color"/>. The three reach FS-19 §4's table by
    /// different rows and only the last one owes a report entry.
    /// </remarks>
    public sealed record Solid(ShapeColor? Color) : ShapeFill;

    /// <summary><c>a:gradFill</c> (FS-19 §4).</summary>
    /// <param name="Stops"><c>a:gsLst</c>'s stops, in document order — <b>not</b> sorted by position.</param>
    /// <param name="Shading">
    /// <c>a:lin</c> or <c>a:path</c>, or <see langword="null"/> when the fill states neither.
    /// </param>
    /// <param name="RotateWithShape"><c>@rotWithShape</c>. An absent one is <see langword="true"/>, as measured (FS-19 OPEN-39 (b)); the schema states no default.</param>
    /// <param name="TileRect"><c>a:tileRect</c>, or null when the fill states none.</param>
    /// <remarks>
    /// The stops keep document order because that is what the file states; §4's banding interpolates
    /// between them by <see cref="GradientStopEntry.Position"/>, and sorting here would lose the
    /// distinction between a producer that wrote them out of order and one that did not.
    /// </remarks>
    public sealed record Gradient(
        IReadOnlyList<GradientStopEntry> Stops,
        GradientShading? Shading,
        bool RotateWithShape,
        GradientRectangle? TileRect) : ShapeFill
    {
        /// <inheritdoc/>
        public bool Equals(Gradient? other) =>
            other is not null
            && ModelSequence.Equal(Stops, other.Stops)
            && Shading == other.Shading
            && RotateWithShape == other.RotateWithShape
            && TileRect == other.TileRect;

        /// <inheritdoc/>
        public override int GetHashCode() =>
            HashCode.Combine(ModelSequence.Hash(Stops), Shading, RotateWithShape, TileRect);
    }

    /// <summary><c>a:pattFill</c> (FS-19 §4).</summary>
    /// <param name="Preset">
    /// <c>@prst</c> as written, or <see langword="null"/> when absent. A raw token: §4 gives
    /// <c>pctN</c> an exact coverage and every other <c>ST_PresetPatternVal</c> a provisional 0.5
    /// (<b>OPEN-8</b>), and the table that closes that row is the painter's, not the reader's.
    /// </param>
    /// <param name="Foreground"><c>a:fgClr</c>, or null when the element states none.</param>
    /// <param name="Background"><c>a:bgClr</c>, or null when the element states none.</param>
    public sealed record Pattern(string? Preset, ShapeColor? Foreground, ShapeColor? Background) : ShapeFill;

    /// <summary><c>a:blipFill</c> (FS-19 §4.2).</summary>
    /// <param name="ImagePartName">
    /// The OPC part name <c>a:blip/@r:embed</c> resolves to through the drawing part's own
    /// relationships, or <see langword="null"/> when the fill embeds nothing, links to an external
    /// image, or names a dangling relationship.
    /// </param>
    /// <param name="Mode">Which of <c>a:stretch</c> / <c>a:tile</c> the fill states.</param>
    public sealed record Blip(string? ImagePartName, BlipFillMode Mode) : ShapeFill
    {
        /// <summary>
        /// The SVG the blip brings beside its raster (<c>asvg:svgBlip</c>), or null. The raster is drawn.
        /// </summary>
        public string? SvgPartName { get; init; }

        /// <summary><c>a:srcRect</c>, or null.</summary>
        public PictureCrop? Crop { get; init; }

        /// <summary><c>a:stretch/a:fillRect</c>: how far the picture stands in from each side, or null.</summary>
        public PictureCrop? FillRect { get; init; }

        /// <summary><c>a:tile</c>, or null.</summary>
        public BlipTile? Tile { get; init; }

        /// <summary><c>@rotWithShape</c>: whether the picture turns and mirrors with the shape.</summary>
        public bool RotatesWithShape { get; init; } = true;

        /// <summary>What the blip's effects make of its samples (FS-03 §14.1), or null.</summary>
        public PictureRecolour? Recolour { get; init; }

        /// <summary>Whether the blip states an effect without a rule.</summary>
        public bool HasOtherEffect { get; init; }
    }

    /// <summary><c>a:grpFill</c> (FS-19 §4, §9.1).</summary>
    /// <remarks>
    /// The inheritance is <em>not</em> resolved here. A member's <c>a:grpFill</c> names the nearest
    /// enclosing group's fill, which the model already carries on
    /// <see cref="GroupContent.Fill"/> — copying it down would make a member that inherits
    /// indistinguishable from one that restates, and §4's table gives the two different rows.
    /// </remarks>
    public sealed record Group : ShapeFill;
}

/// <summary>
/// <c>a:tile</c>: a picture laid beside itself (FS-19 §4.2). Its <c>@flip</c> is not carried: Excel prints
/// every tile the same way round, whatever it says.
/// </summary>
/// <param name="OffsetX"><c>@tx</c> in EMU.</param>
/// <param name="OffsetY"><c>@ty</c>.</param>
/// <param name="ScaleX"><c>@sx</c> in thousandths of a percent of the picture's own size.</param>
/// <param name="ScaleY"><c>@sy</c>.</param>
/// <param name="Alignment"><c>@algn</c>: the point of the box the first tile stands at.</param>
public sealed record BlipTile(
    long OffsetX = 0,
    long OffsetY = 0,
    int ScaleX = ShapeShadow.Whole,
    int ScaleY = ShapeShadow.Whole,
    RectangleAlignment Alignment = RectangleAlignment.TopLeft);
