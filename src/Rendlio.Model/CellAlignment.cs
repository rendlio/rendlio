namespace Rendlio.Model;

/// <summary>
/// <c>alignment/@horizontal</c> (FS-01 §6.8). <see cref="General"/> is the schema default, so it
/// is the zero value: an <c>alignment</c> element that states no <c>@horizontal</c>, and a cell
/// format with no <c>alignment</c> element at all, are the same reading.
/// </summary>
public enum HorizontalAlignment
{
    /// <summary>No explicit alignment; the layout module aligns by value class.</summary>
    General,

    /// <summary>Left.</summary>
    Left,

    /// <summary>Centred.</summary>
    Center,

    /// <summary>Right.</summary>
    Right,

    /// <summary>The cell's text is repeated to fill the column.</summary>
    Fill,

    /// <summary>Justified across the cell width.</summary>
    Justify,

    /// <summary>Centred across the run of adjacent cells that carry this alignment.</summary>
    CenterContinuous,

    /// <summary>Distributed: justified with the first and last glyphs on the cell edges.</summary>
    Distributed,
}

/// <summary>
/// <c>alignment/@vertical</c> (FS-01 §6.8). <see cref="Bottom"/> is the schema default (§6.2), so
/// it is the zero value for the same reason <see cref="HorizontalAlignment.General"/> is.
/// </summary>
public enum VerticalAlignment
{
    /// <summary>Bottom — the default.</summary>
    Bottom,

    /// <summary>Top.</summary>
    Top,

    /// <summary>Centred.</summary>
    Center,

    /// <summary>Justified over the cell height.</summary>
    Justify,

    /// <summary>Distributed over the cell height.</summary>
    Distributed,
}

/// <summary>
/// <c>alignment/@readingOrder</c> (FS-01 §6.8). The numeric values are the format's own, so a
/// cast to <see cref="int"/> is the attribute value.
/// </summary>
public enum TextReadingOrder
{
    /// <summary>0 — determined by the first strong character in the text.</summary>
    Context = 0,

    /// <summary>1 — left to right.</summary>
    LeftToRight = 1,

    /// <summary>2 — right to left.</summary>
    RightToLeft = 2,
}

/// <summary>
/// One <c>alignment</c> child of an <c>xf</c> (FS-01 §6.8) — the model contract; the semantics
/// belong to the layout module.
/// </summary>
/// <remarks>
/// <para>Every member carries a value rather than being nullable, and the values are the schema
/// defaults where the markup states none. FS-01 §6.2 is what makes that safe: since OPEN-1 was
/// resolved there is <b>no inheritance</b> from <c>cellStyleXfs</c>, so "the attribute is absent"
/// and "the attribute states its default" resolve to the same rendering and nothing downstream can
/// tell them apart. §6.2 says so itself — "an element present but empty equals the default, so the
/// useful test is per-attribute, not per-element" — and warns against modelling a distinction the
/// format cannot express.</para>
/// <para><see cref="TextRotation"/> is kept as the raw attribute value because that is what the
/// format states; <see cref="AngleDegrees"/> applies §6.8's own mapping for the callers that want
/// an angle.</para>
/// </remarks>
/// <param name="Horizontal"><c>@horizontal</c>.</param>
/// <param name="Vertical"><c>@vertical</c>.</param>
/// <param name="WrapText"><c>@wrapText</c>.</param>
/// <param name="ShrinkToFit"><c>@shrinkToFit</c>.</param>
/// <param name="Indent"><c>@indent</c>, never negative.</param>
/// <param name="ReadingOrder"><c>@readingOrder</c>.</param>
/// <param name="TextRotation">
/// <c>@textRotation</c>: 0–180, or <see cref="StackedRotation"/> for vertically stacked text. The
/// domain is the caller's to keep — see <see cref="AngleDegrees"/>.
/// </param>
public sealed record CellAlignment(
    HorizontalAlignment Horizontal,
    VerticalAlignment Vertical,
    bool WrapText,
    bool ShrinkToFit,
    int Indent,
    TextReadingOrder ReadingOrder,
    int TextRotation)
{
    /// <summary>The <c>@textRotation</c> value meaning vertically stacked text (FS-01 §6.8).</summary>
    public const int StackedRotation = 255;

    /// <summary>The largest rotation <c>@textRotation</c> admits before <see cref="StackedRotation"/>.</summary>
    public const int MaxRotation = 180;

    /// <summary>
    /// The rotation above which §6.8's values encode negative angles: <c>angle = 90 − v</c>.
    /// </summary>
    public const int NegativeRotationThreshold = 90;

    /// <summary>
    /// The schema defaults — the value for an <c>xf</c> with no <c>alignment</c> child, and the
    /// starting point for one that has (FS-01 §6.2).
    /// </summary>
    public static CellAlignment Default { get; } = new(
        HorizontalAlignment.General,
        VerticalAlignment.Bottom,
        WrapText: false,
        ShrinkToFit: false,
        Indent: 0,
        TextReadingOrder.Context,
        TextRotation: 0);

    /// <summary>
    /// What the pivot table of the cell makes of its text: no attribute states it, and no reader sets it (FS-01 §6.12).
    /// </summary>
    public PivotLabelKind PivotLabel { get; init; }

    /// <summary>Whether the text runs vertically stacked (<c>@textRotation="255"</c>).</summary>
    public bool IsStacked => TextRotation == StackedRotation;

    /// <summary>
    /// <see cref="TextRotation"/> as a signed angle in degrees counter-clockwise, or
    /// <see langword="null"/> when the text is stacked.
    /// </summary>
    /// <remarks>
    /// <para>FS-01 §6.8's mapping verbatim: 0–90 are the angle itself and 91–180 are negative
    /// angles <c>90 − v</c>, so 135 is −45°. Exposed here rather than restated by each consumer,
    /// because the arithmetic is the FS's and two copies of it could disagree.</para>
    /// <para><b>Defined only over <see cref="TextRotation"/>'s own domain</b> — 0–180 or
    /// <see cref="StackedRotation"/>. This record validates nothing, as <see cref="Row"/> and
    /// <see cref="ColumnSpan"/> do not, so a caller that constructs one with a rotation outside
    /// that domain gets the formula applied to it and a meaningless angle back. Nothing in the
    /// engine can reach that: the reader takes W2010 and the schema default for any other value,
    /// and every model this assembly hands out came from the reader.</para>
    /// </remarks>
    public int? AngleDegrees => TextRotation switch
    {
        StackedRotation => null,
        > NegativeRotationThreshold => NegativeRotationThreshold - TextRotation,
        _ => TextRotation,
    };

    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(
        (int)Horizontal,
        (int)Vertical,
        WrapText ? 1 : 0,
        ShrinkToFit ? 1 : 0,
        Indent,
        (int)ReadingOrder,
        TextRotation,
        (int)PivotLabel);
}

/// <summary>
/// One <c>protection</c> child of an <c>xf</c> (FS-01 §6.2). Rendlio never enforces protection —
/// it is recorded because §6.2 makes it one of the six format groups and because FS-09's report
/// answers "what did this file declare".
/// </summary>
/// <remarks>
/// Non-nullable members with schema defaults, for the reason <see cref="CellAlignment"/> gives.
/// </remarks>
/// <param name="Locked"><c>@locked</c> — the schema default is <see langword="true"/>.</param>
/// <param name="Hidden"><c>@hidden</c> — the schema default is <see langword="false"/>.</param>
public sealed record CellProtection(bool Locked, bool Hidden)
{
    /// <summary>
    /// The schema defaults — the value for an <c>xf</c> with no <c>protection</c> child (§6.2).
    /// </summary>
    public static CellProtection Default { get; } = new(Locked: true, Hidden: false);
}
