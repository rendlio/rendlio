using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// Which DrawingML fill element a <c>c:spPr</c> carried (FS-05 §7).
/// </summary>
public enum FillKind
{
    /// <summary>A fill element outside the five below. See <see cref="ChartSpace"/>'s remarks.</summary>
    Unknown,

    /// <summary><c>a:noFill</c> — the element states that nothing is painted.</summary>
    None,

    /// <summary><c>a:solidFill</c>.</summary>
    Solid,

    /// <summary><c>a:gradFill</c> (§7.1).</summary>
    Gradient,

    /// <summary><c>a:pattFill</c> (§7.1).</summary>
    Pattern,

    /// <summary><c>a:blipFill</c> (§7.1).</summary>
    Picture,
}

/// <summary>
/// One <c>c:spPr</c> fill as the file states it (FS-05 §7).
/// </summary>
/// <param name="Kind">Which fill element the shape properties carried.</param>
/// <param name="Solid">
/// The colour of an <c>a:solidFill</c>, or <see langword="null"/> for every other kind and for a
/// solid fill whose colour FS-01 §6.7.2 gives no reading for.
/// </param>
/// <param name="FirstStopOrForeground">
/// The first gradient stop's colour, or a pattern's <c>a:fgClr</c>: what is painted where the gradient or
/// the pattern itself cannot be, with W4015. <see langword="null"/> for every other kind, and for a picture
/// fill, which has no colour at all.
/// </param>
/// <param name="UnappliedTransforms">
/// Whether the colour carried a DrawingML transform FS-01 §6.7 names without a formula
/// (<c>a:satMod</c>) or does not name at all. The renderer owes that a report
/// entry at the moment it paints; carrying the flag is what makes the deviation reportable
/// instead of silent (FS-00 §3 R2). See <see cref="Rendlio.Ooxml.DrawingMlColor"/>.
/// </param>
/// <param name="SubstitutedSystemColor">
/// Whether the colour is FS-01 §6.7.2's substitution for an <c>a:sysClr/@val</c> it does not name
/// — black standing in for a system colour, which §6.7.2 requires be reported and never
/// substituted silently. The W2002 that reports it is scoped to a theme slot, so out here the
/// renderer owes the entry, for the same reason and at the same moment as
/// <paramref name="UnappliedTransforms"/> (FS-01 <b>OPEN-41</b> (d)).
/// </param>
public sealed record FillStyle(
    FillKind Kind,
    Rgba? Solid,
    Rgba? FirstStopOrForeground,
    bool UnappliedTransforms,
    bool SubstitutedSystemColor)
{
    /// <summary>The gradient, for an <c>a:gradFill</c>.</summary>
    public ChartGradient? Gradient { get; init; }

    /// <summary>The pattern, for an <c>a:pattFill</c>.</summary>
    public ChartHatch? Hatch { get; init; }

    /// <summary>The picture, for an <c>a:blipFill</c>.</summary>
    public ChartPicture? Picture { get; init; }
}

/// <summary>
/// One <c>a:ln</c> as the file states it — the outline of a chart area, a plot area, a series or
/// an axis (FS-05 §7's widths and colours).
/// </summary>
/// <param name="Color">
/// The line's <c>a:solidFill</c> colour, or <see langword="null"/> when the element states none
/// this module has a reading for.
/// </param>
/// <param name="WidthPt">
/// <c>a:ln/@w</c> in <b>points</b> (FS-00 §6's unit everywhere), converted from the attribute's
/// EMU, or <see langword="null"/> when absent. §7's own widths — 0.75 pt for axis lines, 2.25 pt
/// for series — are defaults the renderer applies, not values this member ever holds by default.
/// </param>
/// <param name="NoLine">
/// Whether the outline carries <c>a:noFill</c>, which states that nothing is stroked — a
/// different claim from an absent <c>a:ln</c>, where §7's default applies instead.
/// </param>
/// <param name="UnappliedTransforms">As <see cref="FillStyle.UnappliedTransforms"/>, for this colour.</param>
/// <param name="SubstitutedSystemColor">
/// As <see cref="FillStyle.SubstitutedSystemColor"/>, for this colour.
/// </param>
public sealed record LineStyle(
    Rgba? Color,
    double? WidthPt,
    bool NoLine,
    bool UnappliedTransforms,
    bool SubstitutedSystemColor)
{
    /// <summary>
    /// Whether the <c>a:ln</c> has no fill of any kind. A shape's outline is then none, whatever width it
    /// states, while a series' line keeps §7's colour (measured, FS-05 §7).
    /// </summary>
    public bool FillUnstated { get; init; }

    /// <summary>
    /// The dash pattern — lengths drawn and left out in turn, in multiples of the line's width — or
    /// <see langword="null"/> for a line without gaps.
    /// </summary>
    public IReadOnlyList<double>? Dash { get; init; }

    /// <summary>Whether <see cref="Dash"/> is one of the named patterns (<c>a:prstDash</c>), which a legend gives a longer sample (FS-05 §9).</summary>
    public bool PresetDash { get; init; }

    /// <summary>Whether <c>a:ln/@cap</c> is <c>flat</c>: a chart's line has round ends otherwise.</summary>
    public bool FlatCap { get; init; }

    /// <summary>
    /// Whether the line states what is not drawn: two or three parallel lines (<c>@cmpd</c>), a gradient or a
    /// pattern along it, or an arrow at an end.
    /// </summary>
    public bool Simplified { get; init; }
}

/// <summary>
/// One <c>c:marker</c> — the per-point symbol FS-05 §8 constructs (line and scatter families).
/// </summary>
/// <param name="Symbol">
/// <c>c:symbol/@val</c> verbatim, or <see langword="null"/> when the element is absent. A raw
/// token rather than an enumeration because <b>W4014</b>'s template quotes it ("Unknown marker
/// symbol '{name}'; circle used"), so the name a file wrote has to survive as far as the report;
/// and because §8's <c>auto</c> arm resolves to a cycle by series index rather than to one symbol
/// (the unpublished oracle-probe record FS-05-open-1-13 §5), which a fixed vocabulary here would
/// prejudge.
/// </param>
/// <param name="SizePt">
/// <c>c:size/@val</c>, or <see langword="null"/> when absent — §8's default 5 is the renderer's.
/// The attribute is a point size in the schema, which is FS-00 §6's unit already.
/// </param>
/// <param name="Fill">The marker's own <c>c:spPr</c> fill, or <see langword="null"/>.</param>
/// <param name="Line">The marker's own <c>c:spPr</c> outline, or <see langword="null"/>.</param>
public sealed record Marker(string? Symbol, int? SizePt, FillStyle? Fill, LineStyle? Line)
{
    /// <summary>Whether its <c>c:spPr</c> says which effects it has, none included: otherwise the chart's style gives it some.</summary>
    public bool StatesEffectList { get; init; }
}
