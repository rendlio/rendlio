namespace Rendlio.Model;

/// <summary>
/// The <c>font</c> child of a <c>dxfs/dxf</c> record: FS-01 §6.4's members, each of which the
/// differential format either <em>claims</em> or leaves alone.
/// </summary>
/// <remarks>
/// <para><b>Why this is not a <see cref="FontRecord"/>.</b> §6.2 asks for "per-property nullable
/// overrides", and a <see cref="FontRecord"/> cannot express one: its <see cref="FontRecord.Bold"/>,
/// <see cref="FontRecord.Italic"/>, <see cref="FontRecord.Strike"/>,
/// <see cref="FontRecord.Underline"/> and <see cref="FontRecord.VertAlign"/> carry the schema
/// defaults a <c>fonts/font</c> takes when it states nothing, because a font record inherits from
/// nothing. A differential font inherits from everything — <c>&lt;font&gt;&lt;b/&gt;&lt;/font&gt;</c>
/// claims bold and says nothing whatever about italic — so reading it into a
/// <see cref="FontRecord"/> would turn every unstated member into an override that <em>clears</em>
/// the cell's own value. FS-04 §6 spends the distinction: <c>font.bold</c>, <c>font.italic</c>,
/// <c>font.strike</c>, <c>font.underline</c> and <c>font.color</c> are facets claimed one at a
/// time.</para>
/// <para><b>The members outside those five facets are still carried.</b> FS-04 §6 ignores a dxf's
/// font name, size, family and scheme "with W2510" — a warning it can only raise about content the
/// model tells it the dxf claimed.</para>
/// <para><b>A <c>scheme</c> claims a scheme and never a typeface.</b> §6.4's "a <c>scheme</c> value
/// replaces the typeface with the theme <c>fontScheme</c> major/minor latin typeface at model
/// build" is a rule about the <em>font table</em>, whose records name the face a cell is drawn in.
/// Applying it here would put a <see cref="Name"/> on a differential font that states none, which
/// is a claim on a property the file did not claim (FS-01 <b>OPEN-33</b>).</para>
/// </remarks>
/// <param name="Name"><c>name/@val</c>, or <see langword="null"/> when the font states none.</param>
/// <param name="SizePt"><c>sz/@val</c> in points, or <see langword="null"/>.</param>
/// <param name="Bold"><c>b</c>, or <see langword="null"/> when the element is absent.</param>
/// <param name="Italic"><c>i</c>, or <see langword="null"/>.</param>
/// <param name="Underline"><c>u</c>, or <see langword="null"/>.</param>
/// <param name="Strike"><c>strike</c>, or <see langword="null"/>.</param>
/// <param name="VertAlign"><c>vertAlign</c>, or <see langword="null"/>.</param>
/// <param name="Color">
/// <c>color</c>, resolved to opaque sRGB through §6.7's ladder, or <see langword="null"/> when the
/// font states no <c>color</c> element.
/// </param>
/// <param name="Family"><c>family/@val</c>, uninterpreted (§6.4), or <see langword="null"/>.</param>
/// <param name="Charset"><c>charset/@val</c>, uninterpreted, or <see langword="null"/>.</param>
/// <param name="Scheme"><c>scheme/@val</c>, or <see langword="null"/>.</param>
public sealed record DxfFont(
    string? Name,
    double? SizePt,
    bool? Bold,
    bool? Italic,
    UnderlineKind? Underline,
    bool? Strike,
    VertAlignKind? VertAlign,
    Rgba? Color,
    int? Family,
    int? Charset,
    FontScheme? Scheme)
{
    /// <summary>
    /// The reading of <c>&lt;font/&gt;</c> — an element present and claiming nothing.
    /// </summary>
    /// <remarks>
    /// Not the same as a <see cref="DxfRecord"/> whose <see cref="DxfRecord.Font"/> is
    /// <see langword="null"/>: that is a dxf with no <c>font</c> child at all. Neither claims a
    /// facet, and the model keeps the difference because the markup does.
    /// </remarks>
    public static DxfFont None { get; } = new(
        Name: null,
        SizePt: null,
        Bold: null,
        Italic: null,
        Underline: null,
        Strike: null,
        VertAlign: null,
        Color: null,
        Family: null,
        Charset: null,
        Scheme: null);

    /// <summary>Whether the element claimed no member at all.</summary>
    public bool ClaimsNothing => this == None;

    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(
        Name?.GetHashCode(StringComparison.Ordinal) ?? 0,
        SizePt is { } size ? KeyHash.Of(size) : 0,
        (int)(Color?.Value ?? 0),
        Family ?? -1,
        Charset ?? -1,
        HashCode.Combine(Bold, Italic, Underline, Strike, VertAlign, Scheme));
}

/// <summary>
/// The <c>numFmt</c> child of a <c>dxfs/dxf</c> record: the <c>(@numFmtId, @formatCode)</c> pair,
/// carried verbatim.
/// </summary>
/// <remarks>
/// <b>Plumbing only</b>, the way FS-01 §6.3 is plumbing only: what a format code means, and what an
/// id that names no code resolves to, are FS-02 §16's. Both halves are nullable because either
/// attribute can be absent from the markup, and a dxf that writes only a <c>@formatCode</c> has
/// still claimed FS-04 §6's <c>numFmt</c> facet — with a code and no id.
/// </remarks>
/// <param name="Id"><c>@numFmtId</c>, or <see langword="null"/> when absent or unreadable.</param>
/// <param name="Code"><c>@formatCode</c>, or <see langword="null"/> when the element states none.</param>
public sealed record DxfNumberFormat(int? Id, string? Code);

/// <summary>
/// The <c>border</c> child of a <c>dxfs/dxf</c> record: FS-01 §6.6's five sides, each of which the
/// differential format either claims or leaves alone.
/// </summary>
/// <remarks>
/// <para><b>Why this is not a <see cref="BorderRecord"/>.</b> Its sides are non-nullable and an
/// absent one reads as <see cref="BorderEdge.None"/> — right for a <c>borders/border</c>, which
/// inherits from nothing, and wrong for a differential border, where an absent <c>right</c> means
/// "leave the cell's own right edge alone" and not "draw no right edge". FS-04 §6 claims
/// <c>border.left</c>, <c>border.right</c>, <c>border.top</c> and <c>border.bottom</c> one edge at
/// a time, which is the distinction.</para>
/// <para>A side that <em>is</em> present and states no <c>@style</c> claims
/// <see cref="BorderEdge.None"/> and means it: <c>none</c> is <c>CT_BorderPr/@style</c>'s own
/// schema default, so <c>&lt;right/&gt;</c> is a claim that no right edge is drawn.</para>
/// <para>The diagonal and its two flags are carried although FS-04 §6 ignores them "with W2510",
/// for the reason <see cref="DxfFont"/> carries its non-facet members: a warning about content the
/// model discards cannot be raised.</para>
/// </remarks>
/// <param name="Left"><c>left</c>, or <see langword="null"/> when the border states no such side.</param>
/// <param name="Right"><c>right</c>, or <see langword="null"/>.</param>
/// <param name="Top"><c>top</c>, or <see langword="null"/>.</param>
/// <param name="Bottom"><c>bottom</c>, or <see langword="null"/>.</param>
/// <param name="Diagonal"><c>diagonal</c>, or <see langword="null"/>.</param>
/// <param name="DiagonalUp"><c>@diagonalUp</c>, or <see langword="null"/> when the attribute is absent.</param>
/// <param name="DiagonalDown"><c>@diagonalDown</c>, or <see langword="null"/>.</param>
public sealed record DxfBorder(
    BorderEdge? Left,
    BorderEdge? Right,
    BorderEdge? Top,
    BorderEdge? Bottom,
    BorderEdge? Diagonal,
    bool? DiagonalUp,
    bool? DiagonalDown)
{
    /// <summary>
    /// <c>vertical</c>: the lines between the columns of what the format covers, or <see langword="null"/>. Only a
    /// table style draws them (FS-01 §6.9); a rule covers one cell at a time.
    /// </summary>
    public BorderEdge? Vertical { get; init; }

    /// <summary><c>horizontal</c>: the lines between its rows, or <see langword="null"/>.</summary>
    public BorderEdge? Horizontal { get; init; }

    /// <summary>The reading of <c>&lt;border/&gt;</c> — an element present and claiming no side.</summary>
    public static DxfBorder None { get; } = new(
        Left: null,
        Right: null,
        Top: null,
        Bottom: null,
        Diagonal: null,
        DiagonalUp: null,
        DiagonalDown: null);

    /// <summary>Whether the element claimed no side and neither flag.</summary>
    public bool ClaimsNothing => this == None;
}

/// <summary>
/// The <c>fill</c> child of a <c>dxfs/dxf</c> record: a pattern, the colour of its lines and the colour
/// behind them, each of which the differential format either claims or leaves alone.
/// </summary>
/// <remarks>
/// <para><b>Why this is not a <see cref="Fill"/>.</b> A <c>fills/fill</c> inherits from nothing, so a
/// colour it leaves out is black or white. A differential fill inherits from the cell: a pattern without
/// colours is a black hatch over the cell's own colour, and a colour without a pattern keeps the cell's
/// hatch (measured, build 16.0.20625, <c>tools/oracle-probe/fs04-cf-paint-author.py</c>, sheet
/// <c>HatchOwn</c>).</para>
/// <para><b>The solid colour is <paramref name="Background"/></b>, the other way round from a
/// <see cref="Fill.Pattern"/>. That is the element Excel writes for a highlight rule.</para>
/// </remarks>
/// <param name="Pattern"><c>patternFill/@patternType</c>, or <see langword="null"/> when the attribute is absent.</param>
/// <param name="Foreground"><c>fgColor</c>, resolved, or <see langword="null"/> when the fill states none.</param>
/// <param name="Background"><c>bgColor</c>, resolved, or <see langword="null"/> when the fill states none.</param>
/// <param name="Gradient">The <c>gradientFill</c>, which then is the whole of the fill, or <see langword="null"/>.</param>
public sealed record DxfFill(
    PatternType? Pattern,
    Rgba? Foreground,
    Rgba? Background,
    Fill.Gradient? Gradient = null)
{
    /// <summary>The reading of <c>&lt;fill/&gt;</c> — an element present and claiming nothing.</summary>
    public static DxfFill None { get; } = new(Pattern: null, Foreground: null, Background: null);

    /// <summary>Whether the element claimed no part of a fill.</summary>
    public bool ClaimsNothing => this == None;
}

/// <summary>
/// One <c>dxfs/dxf</c> record — a differential format (FS-01 §6.2): the five properties §6.2 names
/// plus the <c>protection</c> child, each <see langword="null"/> when the dxf states no override
/// for it.
/// </summary>
/// <remarks>
/// <para><b>An override, not a format.</b> Nothing here is resolved against a cell: FS-04 §6 owns
/// the composition — "claimed facets replace; unclaimed facets keep base values" — and this record
/// is its input. <see langword="null"/> is the whole point of the type: it is what lets a rule that
/// makes a cell bold leave its italic, its fill and its number format exactly as the cell's own
/// <c>cellXfs</c> entry stated them.</para>
/// <para><b>Colours are already resolved.</b> §6.7's opening sentence names dxf colours among the
/// ones that "resolve at model build to opaque sRGB", so a <c>@theme</c> or <c>@indexed</c> colour
/// inside a dxf is an <see cref="Rgba"/> here, exactly as it is on a <see cref="FontRecord"/>.</para>
/// <para><b><see cref="Protection"/> is carried although §6.2's list does not name it.</b> §6.2
/// names font, numFmt, fill, border and alignment; <c>CT_Dxf</c> also admits <c>protection</c>, and
/// FS-04 §6 lists protection among the dxf content it "ignores with W2510" — which it can only do
/// if the record says the dxf claimed it. Carrying it is the verbatim reading and the one that
/// keeps FS-04's own warning reachable (FS-01 <b>OPEN-33</b>).</para>
/// <para><b>What a dxf index that addresses no record does</b> is
/// <see cref="StyleTable.TryResolveDifferentialFormat(int, out DxfRecord)"/>'s answer: §6.2 gives
/// that case <b>W2006</b> and "differential format ignored".</para>
/// </remarks>
/// <param name="Font"><c>font</c>, or <see langword="null"/> when the dxf states no font override.</param>
/// <param name="NumberFormat"><c>numFmt</c>, or <see langword="null"/>.</param>
/// <param name="Fill">
/// <c>fill</c>, or <see langword="null"/> when the dxf states no fill override. FS-04 §6 claims its
/// pattern and its two colours one at a time.
/// </param>
/// <param name="Border"><c>border</c>, or <see langword="null"/>.</param>
/// <param name="Alignment">
/// <c>alignment</c>, or <see langword="null"/> when the dxf states none. One property, as §6.2
/// lists it: FS-04 §6 ignores a dxf's alignment whole, so the per-attribute nullability
/// <see cref="DxfFont"/> and <see cref="DxfBorder"/> carry would model a distinction no consumer
/// can spend (FS-01 <b>OPEN-33</b>).
/// </param>
/// <param name="Protection"><c>protection</c>, or <see langword="null"/>. One property, likewise.</param>
public sealed record DxfRecord(
    DxfFont? Font,
    DxfNumberFormat? NumberFormat,
    DxfFill? Fill,
    DxfBorder? Border,
    CellAlignment? Alignment,
    CellProtection? Protection)
{
    /// <summary>
    /// A differential format that overrides nothing — the reading of <c>&lt;dxf/&gt;</c>, and what
    /// <see cref="StyleTable.TryResolveDifferentialFormat(int, out DxfRecord)"/> hands back for an
    /// index that addresses no record.
    /// </summary>
    public static DxfRecord None { get; } = new(
        Font: null,
        NumberFormat: null,
        Fill: null,
        Border: null,
        Alignment: null,
        Protection: null);

    /// <summary>Whether the record claims no property at all.</summary>
    /// <remarks>
    /// <see langword="true"/> for <c>&lt;dxf/&gt;</c> and <see langword="false"/> for
    /// <c>&lt;dxf&gt;&lt;font/&gt;&lt;/dxf&gt;</c>: the second states a font child, which claims no
    /// facet but is still something the file wrote.
    /// </remarks>
    public bool ClaimsNothing => this == None;
}
