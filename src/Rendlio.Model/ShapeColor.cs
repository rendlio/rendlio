namespace Rendlio.Model;

/// <summary>
/// One DrawingML child transform element as the file wrote it — the local name and its
/// <c>@val</c> (ECMA-376 Part 1 §20.1.2.3's <c>EG_ColorTransform</c>).
/// </summary>
/// <param name="Element">
/// The element's local name, without a prefix: <c>tint</c>, <c>shade</c>, <c>lumMod</c>,
/// <c>lumOff</c>, <c>alpha</c>, <c>satMod</c>, and every other transform the group admits.
/// </param>
/// <param name="Value">
/// <c>@val</c> in thousandths of a percent (<see cref="DrawingMlColorTransforms.PercentageScale"/>
/// is 100 %), or <see langword="null"/> when the element states none or states one outside its
/// lexical space. A transform with no usable value is not applied.
/// </param>
public readonly record struct ColorTransform(string Element, int? Value);

/// <summary>
/// A DrawingML colour as it reaches the shape model: resolved sRGB (FS-00 §6), plus what the
/// resolution could not do.
/// </summary>
/// <param name="Color">
/// The colour, resolved through FS-01 §6.7.2's table and
/// <see cref="DrawingMlColorTransforms"/>. Meaningless while
/// <paramref name="IsPlaceholder"/> is set — a <c>phClr</c> names no colour until a style
/// reference supplies one — and <see cref="Rgba.Black"/> is the carrier value in that case rather
/// than a reading.
/// </param>
/// <param name="IsPlaceholder">
/// The colour is <c>a:schemeClr/@val="phClr"</c>, which FS-19 §4 resolves to the colour carried by
/// the <c>a:fillRef</c> / <c>a:lnRef</c> / <c>a:effectRef</c> that reached this style. Only a
/// colour inside <see cref="ResolvedTheme.FormatScheme"/> can be one: a placeholder that reaches a
/// frame's own model has met a reference that stated no colour, and <see cref="Substituted"/>'s
/// remarks say what that means.
/// </param>
/// <param name="PendingTransforms">
/// The transform elements stated on a placeholder, in document order, kept so
/// <see cref="Substituted"/> can apply them to the colour the reference supplies. Always empty for
/// a colour that is not a placeholder: its transforms are already in <paramref name="Color"/>.
/// </param>
/// <param name="DroppedTransforms">
/// The local names of the transform elements this colour carried and FS-01 §6.7.2 gives no formula
/// for — <c>a:satMod</c> and every transform outside the helper's five — in document order, with
/// duplicates kept. <b>Nothing is approximated for them</b> (FS-00 §10): the colour is the one the
/// remaining transforms produced, and the painter that spends this colour is the stage that records
/// <c>approximated</c>, because the reader paints nothing and a deviation is reported at the moment
/// of decision (FS-00 §3 R2).
/// </param>
/// <remarks>
/// <para><b>Composition order is document order, and that is a reading rather than a quotation.</b>
/// FS-01 §6.7.2's last paragraph gives each transform's formula and no order for composing several,
/// and the orders differ for any colour carrying both a <c>tint</c> and a <c>shade</c>. Document
/// order is implemented because it is the one order the file itself states — FS-19 <b>OPEN-24</b>
/// records it with the probe that would settle it. <c>lumMod</c> and <c>lumOff</c> are the one
/// exception and are not an ordering decision: §6.7.2 states them as a single formula
/// (<c>L' = L·mod + off</c>), so the pair is applied once, at the position of whichever of the two
/// the file wrote first.</para>
/// <para><b>Alpha is a channel, not a step.</b> <c>a:alpha</c> sets
/// <see cref="Rgba.A"/> and the other transforms operate on the three colour channels, so where the
/// element sits among them cannot change the answer and the alpha is stamped on at the end.</para>
/// </remarks>
public sealed record ShapeColor(
    Rgba Color,
    bool IsPlaceholder,
    IReadOnlyList<ColorTransform> PendingTransforms,
    IReadOnlyList<string> DroppedTransforms)
{
    /// <summary><c>a:schemeClr/@val</c>'s placeholder token (FS-19 §4).</summary>
    public const string PlaceholderValue = "phClr";

    /// <summary>The five transform elements FS-01 §6.7.2 gives a formula for.</summary>
    private const string Tint = "tint";
    private const string Shade = "shade";
    private const string LuminanceModulation = "lumMod";
    private const string LuminanceOffset = "lumOff";
    private const string Alpha = "alpha";

    /// <summary>A colour the file stated outright, carrying no transform at all.</summary>
    /// <param name="color">The resolved colour.</param>
    /// <returns>The colour, with nothing pending and nothing dropped.</returns>
    public static ShapeColor Of(Rgba color) => new(color, IsPlaceholder: false, [], []);

    /// <summary>
    /// A colour the file stated, with FS-01 §6.7.2's transforms applied and the rest recorded.
    /// </summary>
    /// <param name="color">The colour the element's <c>@val</c> resolved to.</param>
    /// <param name="transforms">The child transform elements, in document order.</param>
    /// <returns>The transformed colour.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="transforms"/> is null.</exception>
    public static ShapeColor Resolved(Rgba color, IReadOnlyList<ColorTransform> transforms)
    {
        ArgumentNullException.ThrowIfNull(transforms);
        (Rgba transformed, IReadOnlyList<string> dropped) = Apply(color, transforms);
        return new ShapeColor(transformed, IsPlaceholder: false, [], dropped);
    }

    /// <summary>
    /// The <c>phClr</c> placeholder a style-matrix template carries (FS-19 §4).
    /// </summary>
    /// <param name="transforms">The child transform elements, in document order.</param>
    /// <returns>The placeholder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="transforms"/> is null.</exception>
    public static ShapeColor Placeholder(IReadOnlyList<ColorTransform> transforms)
    {
        ArgumentNullException.ThrowIfNull(transforms);
        return new ShapeColor(Rgba.Black, IsPlaceholder: true, transforms, Dropped(transforms));
    }

    /// <summary>
    /// This colour with FS-19 §4's <c>phClr</c> substitution applied — the style reference's own
    /// colour, transformed by whatever the template stated on the placeholder.
    /// </summary>
    /// <param name="supplied">
    /// The colour the <c>a:fillRef</c> / <c>a:lnRef</c> / <c>a:effectRef</c> carried, or
    /// <see langword="null"/> when it carried none.
    /// </param>
    /// <returns>
    /// The substituted colour, or this one unchanged when it is not a placeholder, when
    /// <paramref name="supplied"/> is <see langword="null"/>, or when the reference's own colour is
    /// itself a placeholder. <b>Nothing is invented for the last two</b>: the model keeps the
    /// placeholder, so a consumer can tell "the reference stated no colour" from "the reference
    /// stated black".
    /// </returns>
    public ShapeColor Substituted(ShapeColor? supplied)
    {
        if (!IsPlaceholder || supplied is null || supplied.IsPlaceholder)
        {
            return this;
        }

        (Rgba transformed, IReadOnlyList<string> dropped) = Apply(supplied.Color, PendingTransforms);

        // The reference's own dropped transforms first: they were stated on the colour that is
        // being substituted IN, so they precede the template's in the order a reader would meet
        // them. Both lists are kept whole — a transform dropped twice was stated twice.
        return new ShapeColor(
            transformed,
            IsPlaceholder: false,
            [],
            [.. supplied.DroppedTransforms, .. dropped]);
    }

    /// <inheritdoc/>
    public bool Equals(ShapeColor? other) =>
        other is not null
        && Color.Equals(other.Color)
        && IsPlaceholder == other.IsPlaceholder
        && ModelSequence.Equal(PendingTransforms, other.PendingTransforms)
        && ModelSequence.Equal(DroppedTransforms, other.DroppedTransforms);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(
        Color,
        IsPlaceholder,
        ModelSequence.Hash(PendingTransforms),
        ModelSequence.Hash(DroppedTransforms));

    /// <summary>
    /// FS-01 §6.7.2's helper over a transform list: the four RGB transforms in document order, the
    /// alpha stamped on at the end, and the names of everything else collected.
    /// </summary>
    private static (Rgba Color, IReadOnlyList<string> Dropped) Apply(
        Rgba color,
        IReadOnlyList<ColorTransform> transforms)
    {
        if (transforms.Count == 0)
        {
            return (color, []);
        }

        // The pair is read out first because §6.7.2 states it as one formula: applying lumMod and
        // lumOff as two independent steps is a different colour, and the section gives no such
        // step.
        int? modulation = Value(transforms, LuminanceModulation);
        int? offset = Value(transforms, LuminanceOffset);
        bool luminanceApplied = false;

        Rgba result = color;
        byte alpha = color.A;
        List<string>? dropped = null;

        foreach (ColorTransform transform in transforms)
        {
            switch (transform.Element)
            {
                case Tint when IsFixedPercentage(transform.Value):
                    result = DrawingMlColorTransforms.Tint(result, transform.Value!.Value);
                    break;

                case Shade when IsFixedPercentage(transform.Value):
                    result = DrawingMlColorTransforms.Shade(result, transform.Value!.Value);
                    break;

                // A luminance element states no factor this helper can apply when its own @val is
                // absent or unreadable, exactly as a tint's does — and it is recorded for the same
                // reason. The pair's formula tolerates a null on either side (mod defaults to 1,
                // off to 0), so the COLOUR is right either way; what would otherwise be lost is the
                // trace, and DroppedTransforms is what the painter spends to say a transform the
                // file asked for was not applied (FS-00 §3 R2). The chart-side reader of these same
                // elements records its equivalent, so recording here is also what stops two readers
                // of one element disagreeing.
                case LuminanceModulation or LuminanceOffset when transform.Value is null:
                    (dropped ??= []).Add(transform.Element);
                    break;

                case LuminanceModulation or LuminanceOffset when !luminanceApplied:
                    luminanceApplied = true;
                    result = DrawingMlColorTransforms.LuminanceModulation(result, modulation, offset);
                    break;

                // The second of the pair, already spent by the first.
                case LuminanceModulation or LuminanceOffset:
                    break;

                case Alpha when IsFixedPercentage(transform.Value):
                    alpha = Channel(transform.Value!.Value);
                    break;

                default:
                    // Includes a tint, shade or alpha whose @val is absent or outside
                    // ST_PositiveFixedPercentage: the element states no factor this helper can
                    // apply, so it is dropped with the transforms that have no formula at all.
                    (dropped ??= []).Add(transform.Element);
                    break;
            }
        }

        return (new Rgba((result.Value & 0xFFFF_FF00u) | alpha), dropped ?? (IReadOnlyList<string>)[]);
    }

    /// <summary>The names <see cref="Apply"/> would drop, without applying anything.</summary>
    private static IReadOnlyList<string> Dropped(IReadOnlyList<ColorTransform> transforms) =>
        Apply(Rgba.Black, transforms).Dropped;

    private static int? Value(IReadOnlyList<ColorTransform> transforms, string element)
    {
        foreach (ColorTransform transform in transforms)
        {
            if (string.Equals(transform.Element, element, StringComparison.Ordinal))
            {
                return transform.Value;
            }
        }

        return null;
    }

    private static bool IsFixedPercentage(int? value) =>
        value is >= 0 and <= DrawingMlColorTransforms.PercentageScale;

    /// <summary>
    /// <c>a:alpha/@val</c> as the alpha byte: <c>255 · val / 100000</c>, rounded half away from
    /// zero — FS-01 §6.7.2 step 4's rounding, which is the only one this document states.
    /// </summary>
    private static byte Channel(int value) => (byte)Math.Round(
        255.0 * value / DrawingMlColorTransforms.PercentageScale,
        MidpointRounding.AwayFromZero);
}
