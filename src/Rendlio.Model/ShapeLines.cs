namespace Rendlio.Model;

/// <summary><c>a:ln/@cap</c> — <c>ST_LineCap</c> (FS-19 §5).</summary>
public enum LineCap
{
    /// <summary><c>flat</c> — IR <c>butt</c>.</summary>
    Flat,

    /// <summary><c>rnd</c> — IR <c>round</c>.</summary>
    Round,

    /// <summary><c>sq</c> — IR <c>square</c>.</summary>
    Square,
}

/// <summary><c>a:ln/@cmpd</c> — <c>ST_CompoundLine</c> (FS-19 §5).</summary>
/// <remarks>
/// <para><see cref="SingleLine"/> is the only value §5 draws faithfully; the other four are one
/// centred stroke, <c>approximated</c> with <b>W4215</b>, at the front that draws them.</para>
/// <para>The two one-word members carry a <c>Line</c> suffix the markup tokens do not. That is
/// CA1720: a member named <c>Single</c> or <c>Double</c> names a CLR type, and this project takes
/// no new analyzer suppressions (CONTRIBUTING.md). The suffix is the smallest edit that keeps the
/// mapping to <c>sng</c> and <c>dbl</c> obvious, and each member's summary carries the token it
/// reads.</para>
/// </remarks>
public enum LineCompound
{
    /// <summary><c>sng</c>.</summary>
    SingleLine,

    /// <summary><c>dbl</c>.</summary>
    DoubleLine,

    /// <summary><c>thickThin</c>.</summary>
    ThickThin,

    /// <summary><c>thinThick</c>.</summary>
    ThinThick,

    /// <summary><c>tri</c>.</summary>
    Triple,
}

/// <summary><c>a:ln/@algn</c> — <c>ST_PenAlignment</c> (FS-19 §5).</summary>
public enum LineAlignment
{
    /// <summary><c>ctr</c> — the stroke is centred on the outline.</summary>
    Center,

    /// <summary><c>in</c> — inside the outline; §5 draws it centred, <c>approximated</c>.</summary>
    Inset,
}

/// <summary>Which join element an <c>a:ln</c> carries (FS-19 §5).</summary>
public enum LineJoinKind
{
    /// <summary><c>a:round</c>.</summary>
    Round,

    /// <summary><c>a:bevel</c>.</summary>
    Bevel,

    /// <summary><c>a:miter</c>.</summary>
    Miter,
}

/// <summary><c>a:headEnd/@type</c> and <c>a:tailEnd/@type</c> — <c>ST_LineEndType</c> (FS-19 §5).</summary>
public enum LineEndType
{
    /// <summary><c>none</c>.</summary>
    None,

    /// <summary><c>triangle</c>.</summary>
    Triangle,

    /// <summary><c>stealth</c>.</summary>
    Stealth,

    /// <summary><c>diamond</c>.</summary>
    Diamond,

    /// <summary><c>oval</c>.</summary>
    Oval,

    /// <summary><c>arrow</c>.</summary>
    Arrow,
}

/// <summary><c>@w</c> / <c>@len</c> on a line end — <c>ST_LineEndWidth</c> / <c>ST_LineEndLength</c>.</summary>
public enum LineEndSize
{
    /// <summary><c>sm</c>.</summary>
    Small,

    /// <summary><c>med</c>.</summary>
    Medium,

    /// <summary><c>lg</c>.</summary>
    Large,
}

/// <summary>One <c>a:headEnd</c> or <c>a:tailEnd</c> (FS-19 §5, <b>OPEN-11</b>).</summary>
/// <param name="Type"><c>@type</c>; <see cref="LineEndType.None"/> when absent.</param>
/// <param name="Width"><c>@w</c>, or null when the file states none.</param>
/// <param name="Length"><c>@len</c>, or null when the file states none.</param>
/// <remarks>
/// The two sizes are nullable rather than defaulted because §5's provisional size table is indexed
/// by <c>@type × @w × @len</c> and a defaulted <c>med</c> would make a file that stated it
/// indistinguishable from one that did not — which is exactly the distinction OPEN-11's probe
/// measures.
/// </remarks>
public readonly record struct LineEnd(LineEndType Type, LineEndSize? Width, LineEndSize? Length);

/// <summary>One <c>a:ds</c> of an <c>a:custDash</c> (FS-19 §5 — exact, not provisional).</summary>
/// <param name="Dash"><c>@d</c>, in thousandths of a percent of the line width.</param>
/// <param name="Space"><c>@sp</c>, in thousandths of a percent of the line width.</param>
public readonly record struct DashStop(int Dash, int Space);

/// <summary>A line's dash, as one of the two kinds <c>EG_LineDashProperties</c> admits (FS-19 §5).</summary>
public abstract record LineDash
{
    private protected LineDash()
    {
    }

    /// <summary><c>a:prstDash</c> (FS-19 §5, <b>OPEN-10</b>).</summary>
    /// <param name="Value">
    /// <c>@val</c> as written — one of the eleven <c>ST_PresetLineDashVal</c> tokens §5 gives a
    /// provisional array. A raw token because the array that closes OPEN-10 is per preset and lives
    /// with the front that strokes it, not here.
    /// </param>
    public sealed record Preset(string Value) : LineDash;

    /// <summary><c>a:custDash</c> (FS-19 §5).</summary>
    /// <param name="Stops">The <c>a:ds</c> entries, in document order.</param>
    public sealed record Custom(IReadOnlyList<DashStop> Stops) : LineDash
    {
        /// <inheritdoc/>
        public bool Equals(Custom? other) => other is not null && ModelSequence.Equal(Stops, other.Stops);

        /// <inheritdoc/>
        public override int GetHashCode() => ModelSequence.Hash(Stops);
    }
}

/// <summary>A shape's <c>a:ln</c> (ECMA-376 Part 1 §20.1.2.2.24; FS-19 §5).</summary>
/// <param name="Width">
/// <c>@w</c> in EMU, or <see langword="null"/> when the element states none — §5's provisional
/// 9525 EMU arm (<b>OPEN-12</b>), applied by the front that strokes rather than defaulted here, so
/// that "the file stated no width" survives into the model.
/// </param>
/// <param name="Cap"><c>@cap</c>, or null when absent.</param>
/// <param name="Compound"><c>@cmpd</c>, or null when absent.</param>
/// <param name="Alignment"><c>@algn</c>, or null when absent.</param>
/// <param name="Dash"><c>a:prstDash</c> or <c>a:custDash</c>, or null when the line states neither.</param>
/// <param name="Join"><c>a:round</c> / <c>a:bevel</c> / <c>a:miter</c>, or null when absent.</param>
/// <param name="MiterLimit">
/// <c>a:miter/@lim</c> in thousandths of a percent, or null. §5 rule 1 states that FS-08 §3.1's
/// <c>strokePath</c> has a join and no limit, so this is <b>read and dropped</b> by the stroke —
/// carried because the model records what the file said and the drop is the front's, and separately
/// reported by nobody, which §5 rule 1 states outright.
/// </param>
/// <param name="Head"><c>a:headEnd</c>, or null.</param>
/// <param name="Tail"><c>a:tailEnd</c>, or null.</param>
/// <param name="Fill">
/// The line's own fill — an <c>a:noFill</c>, an <c>a:solidFill</c> or any other of §4's elements
/// stated inside the <c>a:ln</c> — or <see langword="null"/> when the element states none, which
/// defers to <c>a:lnRef</c> exactly as an absent shape fill defers to <c>a:fillRef</c>.
/// </param>
/// <remarks>
/// <b>Every member is nullable and none is defaulted</b>, for the reason
/// <see cref="DrawingAnchor"/> gives: §5's table is stated over what a file states, and three of its
/// rows (<c>@w</c> absent, <c>a:ln</c> absent, <c>lnRef/@idx</c> 0) are different answers that a
/// defaulted model could not tell apart.
/// </remarks>
public sealed record ShapeLine(
    long? Width,
    LineCap? Cap,
    LineCompound? Compound,
    LineAlignment? Alignment,
    LineDash? Dash,
    LineJoinKind? Join,
    int? MiterLimit,
    LineEnd? Head,
    LineEnd? Tail,
    ShapeFill? Fill)
{
    /// <summary>An <c>a:ln</c> that states nothing at all — <c>&lt;a:ln/&gt;</c>.</summary>
    public static ShapeLine Empty { get; } = new(null, null, null, null, null, null, null, null, null, null);
}

/// <summary>
/// A frame's effect blocks (FS-19 §6): the effects §6 draws, as values, and a flag for each block that
/// states something it does not.
/// </summary>
/// <param name="HasOtherEffect">
/// Whether <c>a:effectLst</c> holds an effect without a value here — a blur, a fill over the fill, a preset
/// shadow other than <c>shdw1</c>, a reflection that stands upright, is made narrower, leans or fades sideways, a
/// second one of a kind, one that names no colour — or the frame states an <c>a:effectDag</c>.
/// </param>
/// <param name="HasScene3D"><c>a:scene3d</c> with a camera that turns or leans the frame.</param>
/// <param name="HasShape3D"><c>a:sp3d</c> with a contour, or with a material that is drawn as another.</param>
/// <remarks>
/// An <em>empty</em> block is not an effect. The theme's own <c>a:effectStyleLst</c> entries are written
/// that way, and Excel writes the camera that looks straight on beside every bevel, so a flag set by the
/// element's presence alone would report a deviation on every themed frame in a real workbook.
/// </remarks>
public readonly record struct ShapeEffects(bool HasOtherEffect, bool HasScene3D, bool HasShape3D)
{
    /// <summary>Nothing to draw and nothing to lose.</summary>
    public static ShapeEffects None => default;

    /// <summary><c>a:outerShdw</c>, or null.</summary>
    public ShapeShadow? Shadow { get; init; }

    /// <summary><c>a:innerShdw</c>, or null.</summary>
    public ShapeShadow? InnerShadow { get; init; }

    /// <summary><c>a:glow</c>, or null.</summary>
    public ShapeGlow? Glow { get; init; }

    /// <summary><c>a:softEdge/@rad</c> in EMU, or null.</summary>
    public long? SoftEdge { get; init; }

    /// <summary><c>a:reflection</c>, or null.</summary>
    public ShapeReflection? Reflection { get; init; }

    /// <summary>The light of the frame's <c>a:scene3d</c>, or null for a frame without one, which is not lit.</summary>
    public ShapeLight? Light { get; init; }

    /// <summary>The <c>a:sp3d</c>, or null. It shows where there is a <see cref="Light"/> alone.</summary>
    public ShapeDepth? Depth { get; init; }

    /// <summary>Whether a block states something §6 does not draw, and so its <c>approximated</c> is owed.</summary>
    public bool HasUndrawn => HasOtherEffect || HasScene3D || HasShape3D;

    /// <summary>Whether §6 draws anything for the frame.</summary>
    public bool HasDrawn => HasEffect || Light is not null;

    /// <summary>Whether §6 draws an effect of the frame's <c>a:effectLst</c>.</summary>
    public bool HasEffect =>
        Shadow is not null || InnerShadow is not null || Glow is not null || SoftEdge is not null || Reflection is not null;
}

/// <summary><c>a:outerShdw</c> or <c>a:innerShdw</c> as the file states it (FS-19 §6).</summary>
/// <param name="Color">Its colour, or null for one that names nothing.</param>
/// <param name="BlurRadius"><c>@blurRad</c> in EMU.</param>
/// <param name="Distance"><c>@dist</c> in EMU.</param>
/// <param name="Direction"><c>@dir</c> in 60000ths of a degree, clockwise from the right.</param>
/// <param name="ScaleX"><c>@sx</c> in thousandths of a percent.</param>
/// <param name="ScaleY"><c>@sy</c>, the same way.</param>
/// <param name="SkewX"><c>@kx</c> in 60000ths of a degree.</param>
/// <param name="SkewY"><c>@ky</c>, the same way.</param>
/// <param name="Alignment"><c>@algn</c>: the point of the frame that a scaled or a leaning shadow keeps.</param>
/// <param name="RotatesWithShape"><c>@rotWithShape</c>: whether the shadow turns and mirrors with the frame.</param>
public sealed record ShapeShadow(
    ShapeColor? Color,
    long BlurRadius,
    long Distance,
    int Direction,
    int ScaleX = ShapeShadow.Whole,
    int ScaleY = ShapeShadow.Whole,
    int SkewX = 0,
    int SkewY = 0,
    RectangleAlignment Alignment = RectangleAlignment.Bottom,
    bool RotatesWithShape = true)
{
    /// <summary>100 % in thousandths of a percent.</summary>
    public const int Whole = 100_000;
}

/// <summary><c>a:glow</c> (FS-19 §6).</summary>
/// <param name="Color">Its colour, or null for one that names nothing.</param>
/// <param name="Radius"><c>@rad</c> in EMU.</param>
public sealed record ShapeGlow(ShapeColor? Color, long Radius);

/// <summary><c>a:reflection</c> (FS-19 §6): the frame once more, mirrored and fading along its height.</summary>
/// <param name="BlurRadius"><c>@blurRad</c> in EMU.</param>
/// <param name="StartAlpha"><c>@stA</c> in thousandths of a percent: how strong it is at <paramref name="StartPosition"/>.</param>
/// <param name="StartPosition"><c>@stPos</c>, the same way, of its height from the top.</param>
/// <param name="EndAlpha"><c>@endA</c>, at <paramref name="EndPosition"/>.</param>
/// <param name="EndPosition"><c>@endPos</c>.</param>
/// <param name="Distance"><c>@dist</c> in EMU.</param>
/// <param name="Direction"><c>@dir</c> in 60000ths of a degree, clockwise from the right.</param>
/// <param name="ScaleY"><c>@sy</c> in thousandths of a percent, negative: it is mirrored.</param>
/// <param name="Alignment"><c>@algn</c>: the point of the frame that stays where it is.</param>
/// <param name="RotatesWithShape"><c>@rotWithShape</c>: whether it is mirrored in the frame's own box, and turns with it.</param>
public sealed record ShapeReflection(
    long BlurRadius,
    int StartAlpha,
    int StartPosition,
    int EndAlpha,
    int EndPosition,
    long Distance,
    int Direction,
    int ScaleY,
    RectangleAlignment Alignment,
    bool RotatesWithShape)
{
    /// <summary>How strong it is at a place of its height: even beyond both positions, and between them on a line.</summary>
    /// <param name="position">The place, from 0 at its top to 1 at its bottom.</param>
    /// <returns>The strength, from 0 to 1.</returns>
    public double StrengthAt(double position)
    {
        double at = position * ShapeShadow.Whole;
        double alpha = at <= StartPosition ? StartAlpha
            : at >= EndPosition ? EndAlpha
            : StartAlpha + ((EndAlpha - StartAlpha) * (at - StartPosition) / (EndPosition - StartPosition));
        return Math.Clamp(alpha / ShapeShadow.Whole, 0.0, 1.0);
    }
}

/// <summary><c>ST_RectAlignment</c>: one of nine points of a rectangle.</summary>
public enum RectangleAlignment
{
    /// <summary><c>tl</c>.</summary>
    TopLeft,

    /// <summary><c>t</c>.</summary>
    Top,

    /// <summary><c>tr</c>.</summary>
    TopRight,

    /// <summary><c>l</c>.</summary>
    Left,

    /// <summary><c>ctr</c>.</summary>
    Center,

    /// <summary><c>r</c>.</summary>
    Right,

    /// <summary><c>bl</c>.</summary>
    BottomLeft,

    /// <summary><c>b</c>.</summary>
    Bottom,

    /// <summary><c>br</c>.</summary>
    BottomRight,
}

/// <summary><c>a:fontRef/@idx</c> — <c>ST_FontCollectionIndex</c> (FS-19 §7.3).</summary>
public enum FontCollectionIndex
{
    /// <summary><c>none</c>, and an <c>@idx</c> the reader could not read.</summary>
    None,

    /// <summary><c>major</c> — the theme's major latin face.</summary>
    Major,

    /// <summary><c>minor</c> — the theme's minor latin face.</summary>
    Minor,
}

/// <summary>
/// One of <c>xdr:style</c>'s three indexed references — <c>a:lnRef</c>, <c>a:fillRef</c>,
/// <c>a:effectRef</c> (ECMA-376 Part 1 §20.1.4.2; FS-19 §4).
/// </summary>
/// <param name="Index">
/// <c>@idx</c>: <c>0</c> is none, <c>1</c>–<c>3</c> index the style list, <c>1001</c>+ index
/// <c>a:bgFillStyleLst</c>. Carried raw — the resolution is already on the frame's own
/// <see cref="ShapeContent.Fill"/> / <see cref="ShapeContent.Line"/>, and this member is what
/// FS-19 §11's <c>detail</c> can name.
/// </param>
/// <param name="Color">
/// The <c>EG_ColorChoice</c> the reference carries — the colour that substitutes for <c>phClr</c>
/// — or <see langword="null"/> when it carries none.
/// </param>
public sealed record StyleReference(int Index, ShapeColor? Color);

/// <summary><c>xdr:style/a:fontRef</c> (FS-19 §7.3).</summary>
/// <param name="Index"><c>@idx</c>.</param>
/// <param name="Color">The colour the reference carries — §7.3's second rung of the run-colour ladder.</param>
public sealed record FontReference(FontCollectionIndex Index, ShapeColor? Color);

/// <summary>
/// A frame's <c>xdr:style</c> block, kept raw beside the fill and line it already resolved
/// (FS-19 §4, §11).
/// </summary>
/// <param name="Line"><c>a:lnRef</c>, or null when the block states none.</param>
/// <param name="Fill"><c>a:fillRef</c>, or null.</param>
/// <param name="Effect"><c>a:effectRef</c>, or null.</param>
/// <param name="Font"><c>a:fontRef</c>, or null.</param>
/// <remarks>
/// <b>Why both.</b> FS-00 §6 forbids a theme reference downstream of the model, so the fill and the
/// line a reference resolves to are already resolved records on the content. These four are kept
/// anyway because FS-19 §11 makes <c>detail</c> name the rule that fired, and "styled through
/// <c>fillRef</c> 3" is a sentence only the reference can support — the resolved
/// <see cref="ShapeFill.Solid"/> it produced looks exactly like one the file stated outright.
/// </remarks>
public sealed record StyleMatrixReferences(
    StyleReference? Line,
    StyleReference? Fill,
    StyleReference? Effect,
    FontReference? Font);
