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
/// The local names of the transform elements this colour carried that
/// <see cref="DrawingMlColorTransforms.Apply"/> did not apply, in document order, with duplicates
/// kept. <b>Nothing is approximated for them</b> (FS-00 §10): the colour is the one the remaining
/// transforms produced, and the painter that spends this colour is the stage that records
/// <c>approximated</c>, because the reader paints nothing and a deviation is reported at the moment
/// of decision (FS-00 §3 R2).
/// </param>
/// <remarks>
/// The transforms compose in document order, which is Excel's (FS-01 §6.7.2).
/// </remarks>
public sealed record ShapeColor(
    Rgba Color,
    bool IsPlaceholder,
    IReadOnlyList<ColorTransform> PendingTransforms,
    IReadOnlyList<string> DroppedTransforms)
{
    /// <summary><c>a:schemeClr/@val</c>'s placeholder token (FS-19 §4).</summary>
    public const string PlaceholderValue = "phClr";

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
        (Rgba transformed, IReadOnlyList<string> dropped) = DrawingMlColorTransforms.Apply(color, transforms);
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

        (Rgba transformed, IReadOnlyList<string> dropped) = DrawingMlColorTransforms.Apply(supplied.Color, PendingTransforms);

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

    /// <summary>The names that substituting the placeholder would drop, before there is a colour to substitute.</summary>
    /// <remarks>Over a colour with a hue, because a grey drops two transforms that a colour does not.</remarks>
    private static IReadOnlyList<string> Dropped(IReadOnlyList<ColorTransform> transforms) =>
        DrawingMlColorTransforms.Apply(new Rgba(0x4472_C4FFu), transforms).NotApplied;
}
