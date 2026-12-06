using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The presentation properties FS-01 §2.1.1 carries, resolved for one element.
/// </summary>
/// <remarks>
/// <para><b>The initial values are SVG 1.1's own</b>, which ADR-020 names as this front's source
/// ("written from the W3C SVG 1.1 Second Edition and SVG 2 recommendations"). They are stated on
/// each member below rather than left implicit, because an initial value is as much a rendering
/// decision as a declared one: <c>stroke</c> starting at <c>none</c> is why an icon that declares
/// no stroke is not outlined, and <c>stroke-miterlimit</c> starting at <c>4</c> is why §2.1.1's
/// miter-limit row "fires for essentially every miter join".</para>
/// <para><b>Inheritance is the CSS split, not a convenience.</b> <see cref="Inherit"/> carries the
/// inherited properties down and resets the rest to their initial values. <c>opacity</c> is in the
/// second group and is folded multiplicatively by the traversal instead — §2.1.1's group-opacity
/// row is about exactly that difference.</para>
/// </remarks>
internal sealed record SvgComputedStyle
{
    /// <summary>The root style: every property at its SVG 1.1 initial value.</summary>
    internal static SvgComputedStyle Initial { get; } = new();

    /// <summary><c>fill</c>. Initial: opaque black.</summary>
    internal SvgPaint Fill { get; init; } = new(SvgPaintKind.Color, Rgba.Black);

    /// <summary><c>fill-opacity</c>. Initial: 1.</summary>
    internal double FillOpacity { get; init; } = 1.0;

    /// <summary><c>fill-rule</c>. Initial: <c>nonzero</c>.</summary>
    internal IrFillRule FillRule { get; init; } = IrFillRule.Nonzero;

    /// <summary><c>clip-rule</c>. Initial: <c>nonzero</c>.</summary>
    /// <remarks>
    /// <b>Cascaded and inherited, and deliberately read by nothing.</b> The only clip FS-08 §3.1
    /// gives is an axis-aligned <c>clipRect</c>, which has no interior rule to carry, so there is
    /// nowhere for this value to go. It is kept rather than dropped because dropping it would make
    /// <c>clip-rule</c> fall to <c>PropertyNotCarried</c> and refuse the whole picture under
    /// §2.1.1's closing rule — and a declaration that cannot change what is drawn is not a
    /// fidelity gap. That is what this shape buys: a part that states <c>clip-rule</c> beside a
    /// rectangular clip stays exact instead of falling back to its PNG blip. Should the IR ever
    /// gain a path clip, this is the field it reads.
    /// </remarks>
    internal IrFillRule ClipRule { get; init; } = IrFillRule.Nonzero;

    /// <summary><c>stroke</c>. Initial: <c>none</c> — an unstroked shape is the SVG default.</summary>
    internal SvgPaint Stroke { get; init; } = SvgPaint.None;

    /// <summary><c>stroke-opacity</c>. Initial: 1.</summary>
    internal double StrokeOpacity { get; init; } = 1.0;

    /// <summary><c>stroke-width</c>, user units. Initial: 1.</summary>
    internal double StrokeWidth { get; init; } = 1.0;

    /// <summary><c>stroke-linecap</c>. Initial: <c>butt</c>.</summary>
    internal IrLineCap StrokeLineCap { get; init; } = IrLineCap.Butt;

    /// <summary><c>stroke-linejoin</c>. Initial: <c>miter</c>.</summary>
    internal IrLineJoin StrokeLineJoin { get; init; } = IrLineJoin.Miter;

    /// <summary>
    /// <c>stroke-miterlimit</c>. Initial: <b>4</b>, which is SVG's and not the 10 FS-07 §4 writes
    /// on every stroke — the whole content of §2.1.1's miter-limit row.
    /// </summary>
    internal double StrokeMiterLimit { get; init; } = 4.0;

    /// <summary>
    /// <c>stroke-dasharray</c> in user units, or <see langword="null"/> for a solid stroke —
    /// which is what <c>none</c> and the empty list both resolve to. Initial: <see langword="null"/>.
    /// </summary>
    internal double[]? StrokeDashArray { get; init; }

    /// <summary><c>stroke-dashoffset</c>, user units. Initial: 0.</summary>
    internal double StrokeDashOffset { get; init; }

    /// <summary>
    /// <c>color</c>, which <c>currentColor</c> resolves through. Initial: <b>black</b>.
    /// </summary>
    /// <remarks>
    /// SVG 1.1 and CSS 2.1 both leave this one "depends on user agent". Black is the value every
    /// agent uses and the one <see cref="Fill"/> already starts at, so a <c>currentColor</c> with
    /// no <c>color</c> anywhere above it paints what an undeclared <c>fill</c> would have painted.
    /// Recorded in FS-01 §2.1.1's initial-values paragraph rather than left to this comment.
    /// </remarks>
    internal Rgba Color { get; init; } = Rgba.Black;

    /// <summary><c>visibility</c>. Initial: <c>visible</c>. Inherited, and a child may turn it back on.</summary>
    internal bool Visible { get; init; } = true;

    /// <summary>
    /// <c>opacity</c> — <b>not inherited</b>. The traversal multiplies it into the group opacity it
    /// carries down, which is §2.1.1's "folded into each child's alpha".
    /// </summary>
    internal double Opacity { get; init; } = 1.0;

    /// <summary>
    /// The fragment named by <c>clip-path: url(#…)</c>, without the <c>#</c>, or
    /// <see langword="null"/> for <c>none</c>. Not inherited.
    /// </summary>
    internal string? ClipPath { get; init; }

    /// <summary>
    /// <c>overflow: visible</c> on an element that establishes a viewport. Not inherited; initial
    /// is <see langword="false"/>, which is the <c>hidden</c> SVG's own user-agent stylesheet sets
    /// and which §2.1.1 records as what "Office writes on every root it saves".
    /// </summary>
    internal bool OverflowVisible { get; init; }

    /// <summary>
    /// <c>display: none</c>. Not inherited — but the traversal skips the whole subtree when it is
    /// set, which is what CSS's "generates no box" means and why an inherited flag would be the
    /// wrong shape. §2.1.1: "the subtree is not drawn and is not reported: an author's own hidden
    /// element is not a fidelity gap."
    /// </summary>
    internal bool DisplayNone { get; init; }

    /// <summary>
    /// The style a child starts from: the inherited properties kept, the rest back to their
    /// initial values.
    /// </summary>
    /// <returns>The child's starting style.</returns>
    internal SvgComputedStyle Inherit() => this with
    {
        Opacity = 1.0,
        ClipPath = null,
        OverflowVisible = false,
        DisplayNone = false,
    };
}
