namespace Rendlio.Model;

/// <summary><c>a:bodyPr/@wrap</c> — <c>ST_TextWrappingType</c> (FS-19 §7.2).</summary>
public enum TextWrap
{
    /// <summary><c>square</c> — FS-03 §8.5's break over the inset width. The schema default.</summary>
    Square,

    /// <summary><c>none</c> — hard breaks only, and no horizontal clip.</summary>
    None,
}

/// <summary><c>a:bodyPr/@anchor</c> — where the block sits vertically in the body rect (FS-19 §7.2).</summary>
/// <remarks>
/// The three values §7.2 names, and no more. <c>ST_TextAnchoringType</c> is wider than this;
/// §7.2 states <c>t</c>, <c>ctr</c> and <c>b</c>, so a fourth member here would be a set this
/// model decided on the section's behalf. A value outside the three is <b>W2010</b> and the
/// attribute's default, which is the answer <c>Rendlio.Ooxml</c>'s attribute helpers give
/// everywhere else.
/// </remarks>
public enum TextAnchor
{
    /// <summary><c>t</c>.</summary>
    Top,

    /// <summary><c>ctr</c>.</summary>
    Center,

    /// <summary><c>b</c>.</summary>
    Bottom,
}

/// <summary><c>a:bodyPr/@vert</c> — <c>ST_TextVerticalType</c> (FS-19 §7.5).</summary>
/// <remarks>
/// All seven values §7.5 names, including the three it draws as <see cref="Vertical"/> with an
/// <c>approximated</c> entry — the model records which one the file asked for, because the front
/// that substitutes is the one that owes the report entry (FS-00 §3 R2).
/// </remarks>
public enum TextVertical
{
    /// <summary><c>horz</c> — level text. The schema default.</summary>
    Horizontal,

    /// <summary><c>vert</c> — the body turned 90°.</summary>
    Vertical,

    /// <summary><c>vert270</c> — the body turned 270°.</summary>
    Vertical270,

    /// <summary><c>wordArtVert</c> — FS-06 §9's upright stack.</summary>
    WordArtVertical,

    /// <summary><c>eaVert</c> — drawn as <see cref="Vertical"/>, <c>approximated</c> (§7.5).</summary>
    EastAsianVertical,

    /// <summary><c>mongolianVert</c> — drawn as <see cref="Vertical"/>, <c>approximated</c>.</summary>
    MongolianVertical,

    /// <summary><c>wordArtVertRtl</c> — drawn as <see cref="Vertical"/>, <c>approximated</c>.</summary>
    WordArtVerticalRightToLeft,
}

/// <summary>
/// <c>a:bodyPr/@vertOverflow</c> and <c>@horzOverflow</c> — what happens to text past the body
/// rect (FS-19 §7.4).
/// </summary>
/// <remarks>
/// One enum for both attributes, and <see cref="Ellipsis"/> belongs to the vertical one alone:
/// §7.4's table gives <c>@horzOverflow</c> only "as <c>@vertOverflow="clip"</c> on the other axis",
/// so the reader matches that attribute against <see cref="Overflow"/> and <see cref="Clip"/> and
/// gives anything else <b>W2010</b>.
/// </remarks>
public enum TextOverflow
{
    /// <summary><c>overflow</c> — no clip. The schema default.</summary>
    Overflow,

    /// <summary><c>clip</c> — a <c>clipRect</c> on the body rect.</summary>
    Clip,

    /// <summary><c>ellipsis</c> — clip, no ellipsis glyph (§7.4, <c>approximated</c>).</summary>
    Ellipsis,
}

/// <summary>Which autofit element an <c>a:bodyPr</c> carries (FS-19 §7.4).</summary>
public enum TextAutofitKind
{
    /// <summary><c>a:noAutofit</c>.</summary>
    None,

    /// <summary><c>a:normAutofit</c> — the scales below are applied as stated.</summary>
    Normal,

    /// <summary><c>a:spAutoFit</c> — the saved geometry is honoured (§7.4, <b>OPEN-16</b>).</summary>
    Shape,
}

/// <summary><c>a:pPr/@algn</c> — the five values FS-19 §7.2 names.</summary>
/// <remarks>
/// <see cref="Justify"/> and <see cref="Distributed"/> are drawn left, <c>approximated</c> with
/// <b>W4209</b> (§7.2). They are members rather than a W2010 because §7.2 names them: the file
/// asked for something this engine does not do, which is a deviation to report and not a value
/// outside a set.
/// </remarks>
public enum TextAlignment
{
    /// <summary><c>l</c>.</summary>
    Left,

    /// <summary><c>ctr</c>.</summary>
    Center,

    /// <summary><c>r</c>.</summary>
    Right,

    /// <summary><c>just</c> — drawn left, <c>approximated</c>.</summary>
    Justify,

    /// <summary><c>dist</c> — drawn left, <c>approximated</c>.</summary>
    Distributed,
}

/// <summary>Which of <c>CT_TextSpacing</c>'s two children a spacing element states (FS-19 §7.2).</summary>
public enum TextSpacingUnit
{
    /// <summary><c>a:spcPct/@val</c> — thousandths of a percent.</summary>
    Percent,

    /// <summary><c>a:spcPts/@val</c> — hundredths of a point.</summary>
    Points,
}

/// <summary>
/// One <c>a:lnSpc</c>, <c>a:spcBef</c> or <c>a:spcAft</c> — <c>CT_TextSpacing</c> (FS-19 §7.2).
/// </summary>
/// <param name="Unit">Which child the element states.</param>
/// <param name="Value">
/// That child's <c>@val</c>, in the unit's own scale — thousandths of a percent for
/// <see cref="TextSpacingUnit.Percent"/>, hundredths of a point for
/// <see cref="TextSpacingUnit.Points"/>. Carried in the file's unit rather than converted, so
/// §7.2's "multiplied by <c>a:lnSpc</c>" arithmetic happens once, where the line height is known.
/// </param>
public readonly record struct TextSpacing(TextSpacingUnit Unit, int Value);

/// <summary><c>a:normAutofit</c>'s two scales, or the bare presence of the other two elements.</summary>
/// <param name="Kind">Which element the body states.</param>
/// <param name="FontScale">
/// <c>a:normAutofit/@fontScale</c> in thousandths of a percent, or <see langword="null"/> when the
/// element states none — which §7.4 reads as no scaling, applied by the front that lays the text
/// out rather than defaulted here.
/// </param>
/// <param name="LineSpaceReduction">
/// <c>a:normAutofit/@lnSpcReduction</c> in thousandths of a percent, or <see langword="null"/>.
/// </param>
/// <remarks>
/// Both scales are <see langword="null"/> for <see cref="TextAutofitKind.None"/> and
/// <see cref="TextAutofitKind.Shape"/>: neither element carries them.
/// </remarks>
public readonly record struct TextAutofit(TextAutofitKind Kind, int? FontScale, int? LineSpaceReduction);

/// <summary>
/// A paragraph's bullet, as one of the three kinds <c>EG_TextBullet</c> admits (FS-19 §7.3).
/// </summary>
/// <remarks>
/// The hierarchy is closed, the same shape <see cref="ShapeFill"/> and <see cref="LineDash"/>
/// take. <b><see langword="null"/> is the fourth answer and is not a kind</b>: §7.3 gives
/// "<c>a:buNone</c> and an absent bullet" the same disposition — draw nothing — and gives them
/// separate markup, so a paragraph that states <c>a:buNone</c> carries <see cref="NoBullet"/> and one
/// that states nothing carries null. The two are the same on the page and different in the file.
/// </remarks>
public abstract record TextBullet
{
    private protected TextBullet()
    {
    }

    /// <summary><c>a:buNone</c> — the paragraph states that it has no bullet.</summary>
    public static NoBullet Nothing { get; } = new();

    /// <summary><c>a:buNone</c>.</summary>
    public sealed record NoBullet : TextBullet;

    /// <summary><c>a:buChar</c> (FS-19 §7.3, <c>approximated</c> + <b>W4209</b>).</summary>
    /// <param name="Glyph">
    /// <c>@char</c> as written — the whole attribute, not its first <see langword="char"/>: a
    /// bullet outside the basic plane is a surrogate pair, and truncating one would draw half of it.
    /// <see langword="null"/> when the element states none.
    /// </param>
    public sealed record Character(string? Glyph) : TextBullet;

    /// <summary><c>a:buAutoNum</c> (FS-19 §7.3 — the numbering restarts per body).</summary>
    /// <param name="Scheme">
    /// <c>@type</c> as written — one of <c>ST_TextAutonumberScheme</c>'s tokens. A raw token: §7.3
    /// names the construct and one token (<c>arabicPeriod</c>) and states no value set, so an enum
    /// here would be deciding the set on the section's behalf.
    /// </param>
    /// <param name="StartAt">
    /// <c>@startAt</c>, or <see langword="null"/> when the element states none — which the schema
    /// reads as 1, applied by the front that numbers.
    /// </param>
    public sealed record AutoNumber(string? Scheme, int? StartAt) : TextBullet;
}

/// <summary>
/// What one text run states about its own face — <c>a:rPr</c>, and the <c>a:endParaRPr</c> of a
/// paragraph with no runs (ECMA-376 Part 1 §21.1.2.3.9; FS-19 §7.3).
/// </summary>
/// <param name="SizeHundredths">
/// <c>@sz</c> in hundredths of a point, or <see langword="null"/> when the run states none —
/// §7.3's measured default of 1100 (<b>OPEN-14</b>, resolved), which the front that shapes applies
/// rather than this model defaulting it away.
/// </param>
/// <param name="Bold"><c>@b</c>, or null when absent.</param>
/// <param name="Italic"><c>@i</c>, or null when absent.</param>
/// <param name="Underline">
/// <c>@u</c> as written — a <c>ST_TextUnderlineType</c> token. <b>A raw token, deliberately.</b>
/// §7.3 sends the underline's geometry to FS-06 §8, whose table is stated over SpreadsheetML's
/// <c>ST_UnderlineValues</c> (<c>single</c>, <c>double</c>, the two accounting kinds) — a different
/// vocabulary from DrawingML's. Neither section states the mapping between them, so the reader
/// carries what the file wrote and the front that draws owns the mapping — FS-19 <b>OPEN-45</b>.
/// </param>
/// <param name="Strike">
/// <c>@strike</c> as written — <c>noStrike</c>, <c>sngStrike</c>, <c>dblStrike</c>. A raw token for
/// the reason <paramref name="Underline"/> is one.
/// </param>
/// <param name="Baseline">
/// <c>@baseline</c> in thousandths of a percent of the font size, or null — FS-06 §7's
/// superscript/subscript displacement, which §7.3 does not re-derive.
/// </param>
/// <param name="Color">
/// The run's own <c>a:solidFill</c> colour, or <see langword="null"/> when it states none — the
/// first rung of §7.3's ladder, whose other two rungs (the frame's <c>a:fontRef</c> colour and the
/// measured <c>FF000000</c> of <b>OPEN-13</b>, resolved) are the painter's, because only it knows
/// which <c>xdr:style</c> this run sits under.
/// </param>
/// <param name="Typeface">
/// <c>a:latin/@typeface</c>, with <c>+mn-lt</c> and <c>+mj-lt</c> <b>already resolved</b> to
/// <see cref="ResolvedTheme.MinorLatinTypeface"/> and <see cref="ResolvedTheme.MajorLatinTypeface"/>
/// — FS-00 §6: nothing downstream of MODEL sees a theme reference. <see langword="null"/> when the
/// run states no face, and equally when it asked for a scheme face the theme does not declare;
/// <paramref name="TypefaceScheme"/> is what separates those two.
/// </param>
/// <param name="TypefaceScheme">
/// Which scheme face the run asked for, or <see langword="null"/> when it named a face outright.
/// Kept beside the resolved name for the reason <see cref="RunProperties.Scheme"/> is: a face that
/// came from the theme and one a file spelled letter for letter are different facts, and the
/// fallback hints the text module needs differ between them.
/// </param>
/// <remarks>
/// <b>Every member is nullable and none is defaulted.</b> An <c>a:rPr</c> is a set of overrides
/// over the body's and the theme's list styles, so "the file said nothing" has to survive into the
/// model — the same contract <see cref="RunProperties"/> states for a cell's rich text, reached
/// here for the same reason.
/// </remarks>
public sealed record TextRunProperties(
    int? SizeHundredths,
    bool? Bold,
    bool? Italic,
    string? Underline,
    string? Strike,
    int? Baseline,
    ShapeColor? Color,
    string? Typeface,
    FontScheme? TypefaceScheme)
{
    /// <summary>The all-null record — an <c>a:rPr</c> that stated nothing at all.</summary>
    /// <remarks>
    /// Compared against so that a property element which said nothing collapses to a null
    /// <see cref="TextRun.RunProperties"/>. Record equality does every comparison — the nine
    /// positional members and the facts below — which keeps the check from drifting when §7.3's
    /// member list changes; the same device <c>RichTextReader.Inherited</c> uses.
    /// </remarks>
    public static TextRunProperties Inherited { get; } =
        new(null, null, null, null, null, null, null, null, null);

    /// <summary>
    /// The local name of the run's fill element when it is not <c>a:solidFill</c> — <c>noFill</c>,
    /// <c>gradFill</c>, <c>blipFill</c>, <c>pattFill</c> or <c>grpFill</c> — or <see langword="null"/>
    /// when the run states a solid fill or none.
    /// </summary>
    /// <remarks>
    /// A raw element name for the reason <see cref="Underline"/> is a raw token: §7.3 names
    /// <c>a:solidFill</c> and no other fill, so the front that draws owns what each other one means —
    /// FS-19 <b>OPEN-52</b>.
    /// </remarks>
    public string? NonSolidFill { get; init; }

    /// <summary>
    /// The fill <see cref="NonSolidFill"/> names, where that is a gradient or a pattern; <see langword="null"/> for every
    /// other one.
    /// </summary>
    public ShapeFill? Fill { get; init; }

    /// <summary>The run's <c>a:ln</c>, the line around its letters, or <see langword="null"/> where it states none.</summary>
    public ShapeLine? Outline { get; init; }

    /// <summary>
    /// Whether <see cref="Outline"/> draws: it has a fill other than <c>a:noFill</c>. An <c>a:ln</c> without one draws
    /// nothing, as around a shape (FS-19 §5, OPEN-12).
    /// </summary>
    public bool HasOutline => Outline is { Fill: not (null or ShapeFill.NoFill) };

    /// <summary>
    /// The run's <c>a:effectLst</c> or <c>a:effectDag</c>, or <see langword="null"/> where it states neither. An empty one
    /// states no effect, and takes a list style's away.
    /// </summary>
    public ShapeEffects? Effects { get; init; }

    /// <summary>Whether <see cref="Effects"/> states an effect, one that is drawn or another.</summary>
    public bool HasEffects => Effects is { } effects && (effects.HasEffect || effects.HasOtherEffect);

    /// <summary>Whether the run states an <c>a:highlight</c> colour behind its text (FS-19 OPEN-52).</summary>
    public bool HasHighlight { get; init; }

    /// <summary>
    /// Whether the run states its underline's own line or fill — <c>a:uLn</c> or <c>a:uFill</c> —
    /// rather than following the text's (<c>a:uLnTx</c>, <c>a:uFillTx</c>, or neither); FS-19 OPEN-52.
    /// </summary>
    public bool HasUnderlineStyle { get; init; }

    /// <summary>
    /// <c>@cap</c> as written — <c>ST_TextCapsType</c>'s <c>none</c>, <c>small</c> or <c>all</c> — or
    /// <see langword="null"/> (FS-19 OPEN-52).
    /// </summary>
    public string? Capitals { get; init; }

    /// <summary><c>@spc</c> — letter spacing in hundredths of a point — or <see langword="null"/> (FS-19 OPEN-52).</summary>
    public int? CharacterSpacing { get; init; }

    /// <summary>
    /// <c>@kern</c> — the smallest size, in hundredths of a point, at which the run is kerned — or
    /// <see langword="null"/>, which kerns nothing, and neither does 0 (FS-19 §7.3).
    /// </summary>
    public int? KerningThreshold { get; init; }

    /// <summary><c>@normalizeH</c>, or <see langword="null"/> (FS-19 OPEN-52).</summary>
    public bool? NormalizeHeight { get; init; }

    /// <summary>
    /// <c>a:rtl/@val</c> — ECMA-376 §21.1.2.2.8's right-to-left run, which takes its face from
    /// <c>a:cs</c> and overrides the direction of its neutral characters — or <see langword="null"/>
    /// when the run states no <c>a:rtl</c>. The attribute is false where omitted (FS-19 OPEN-52).
    /// </summary>
    public bool? RightToLeft { get; init; }

    /// <summary>Whether the run states an <c>a:hlinkClick</c> — a hyperlink (FS-19 OPEN-52).</summary>
    public bool HasHyperlink { get; init; }
}

/// <summary>
/// One run of a paragraph, as one of the three kinds <c>EG_TextRun</c> admits (FS-19 §7.3).
/// </summary>
/// <remarks>
/// <para>The hierarchy is closed. <c>a:r</c>, <c>a:br</c> and <c>a:fld</c> are the whole vocabulary
/// of a paragraph's content, and each of the three has its own sentence in §7.3 — a field is never
/// evaluated (ADR-002), a break is hard, and a run is text.</para>
/// <para><b>The base declares no members</b>, the same shape <see cref="ShapeFill"/> and
/// <see cref="ShapeGeometry"/> take: all three kinds happen to carry an <c>a:rPr</c>, but the
/// <see cref="RunProperties"/> accessor below reads it off the case rather than off a base member,
/// so a fourth kind that carried none would not have to pretend.</para>
/// </remarks>
public abstract record TextRun
{
    private protected TextRun()
    {
    }

    /// <summary>
    /// What this run states about its own face — the <c>a:rPr</c> of whichever kind it is, or
    /// <see langword="null"/> when it states none.
    /// </summary>
    public TextRunProperties? RunProperties => this switch
    {
        Text run => run.Properties,
        Field cached => cached.Properties,
        Break line => line.Properties,
        _ => null,
    };

    /// <summary><c>a:r</c> — a run of characters.</summary>
    /// <param name="Characters">
    /// <c>a:t</c>'s characters. Empty for a run whose <c>a:t</c> is empty or absent, which counts for
    /// nothing in the height of a line, whatever its properties state (FS-19 OPEN-50).
    /// </param>
    /// <param name="Properties">The run's <c>a:rPr</c>, or null.</param>
    public sealed record Text(string Characters, TextRunProperties? Properties) : TextRun
    {
        /// <summary>
        /// Whether the run is part of a mathematical formula, which Excel sets in two dimensions and this is
        /// one line of (FS-19 §7.3).
        /// </summary>
        public bool Formula { get; init; }
    }

    /// <summary><c>a:fld</c> — a field, drawn from its cached text and never evaluated (ADR-002).</summary>
    /// <param name="FieldType">
    /// <c>@type</c> as written, or <see langword="null"/> when the element states none. A raw
    /// token: §7.3 states that the cached text is drawn whatever the type is, so no value set is
    /// read and none is declared.
    /// </param>
    /// <param name="Characters">
    /// The cached <c>a:t</c>, or <see langword="null"/> when the field carries none — §7.3: "a
    /// field with no cached text draws nothing", which is a different fact from a field caching the
    /// empty string, and only a nullable member keeps them apart.
    /// </param>
    /// <param name="Properties">The field's <c>a:rPr</c>, or null.</param>
    public sealed record Field(string? FieldType, string? Characters, TextRunProperties? Properties) : TextRun;

    /// <summary><c>a:br</c> — a hard break (FS-19 §7.3).</summary>
    /// <param name="Properties">
    /// The break's own <c>a:rPr</c>, or null. Carried because it is the formatting of text inserted at
    /// the break (ECMA-376 Part 1 §21.1.2.2.1): its size is that of the line the break ends where that
    /// line holds no text of its own (FS-19 OPEN-50), and that of an empty last line behind it where the
    /// paragraph states no end. Its font counts towards the height of any line it ends (FS-19 §7.6).
    /// </param>
    public sealed record Break(TextRunProperties? Properties) : TextRun;
}

/// <summary>A paragraph's <c>a:pPr</c> (ECMA-376 Part 1 §21.1.2.2.7; FS-19 §7.2, §7.3).</summary>
/// <param name="Alignment"><c>@algn</c>, or null when absent.</param>
/// <param name="MarginLeft"><c>@marL</c> in EMU, or null — the indent §7.3 draws a bullet at.</param>
/// <param name="Indent"><c>@indent</c> in EMU, or null. Negative is the ordinary hanging indent.</param>
/// <param name="LineSpacing"><c>a:lnSpc</c>, or null when the paragraph states none (§7.2's 100 %).</param>
/// <param name="SpaceBefore"><c>a:spcBef</c>, or null.</param>
/// <param name="SpaceAfter"><c>a:spcAft</c>, or null.</param>
/// <param name="Bullet">The bullet element, or null when the paragraph states none.</param>
/// <remarks>
/// Every member nullable and none defaulted, for the reason <see cref="TextRunProperties"/> gives:
/// a paragraph's properties are overrides over the body's list styles, and §7.2's defaults are the
/// consumer's to apply.
/// </remarks>
public sealed record ParagraphProperties(
    TextAlignment? Alignment,
    long? MarginLeft,
    long? Indent,
    TextSpacing? LineSpacing,
    TextSpacing? SpaceBefore,
    TextSpacing? SpaceAfter,
    TextBullet? Bullet)
{
    /// <summary>The all-null record — an <c>a:pPr</c> that stated nothing at all.</summary>
    public static ParagraphProperties Inherited { get; } = new(null, null, null, null, null, null, null);

    /// <summary>
    /// The paragraph's level, 0 to 8: <c>a:pPr/@lvl</c>, or 0 where it states none. What the level
    /// brings — a list style's properties, a margin — is in the other members already; the level itself
    /// is what a list counts by (FS-19 §7.3).
    /// </summary>
    public int Level { get; init; }

    /// <summary>
    /// Whether the bullet has a font, a colour or a size of its own — the <c>a:buFont</c> of a character,
    /// <c>a:buClr</c>, <c>a:buSzPct</c> or <c>a:buSzPts</c>, stated by the paragraph or by its level — which FS-19
    /// §7.3 draws in the paragraph's first run's instead.
    /// </summary>
    public bool BulletHasOwnLook { get; init; }

    /// <summary>
    /// <c>@marR</c> in EMU, or <see langword="null"/> — ECMA-376 §21.1.2.2.7's right margin, additive
    /// with the body's right inset and 0 where the attribute is omitted.
    /// </summary>
    public long? MarginRight { get; init; }

    /// <summary>
    /// <c>@fontAlgn</c> as written — <c>ST_TextFontAlignType</c>'s <c>auto</c>, <c>t</c>, <c>ctr</c>,
    /// <c>base</c> or <c>b</c> — or <see langword="null"/>, which §21.1.2.2.7 reads as <c>base</c>
    /// (FS-19 OPEN-53).
    /// </summary>
    public string? FontAlignment { get; init; }

    /// <summary>
    /// <c>@rtl</c> — the paragraph's flow direction, which §21.1.2.2.7 reads as left-to-right where
    /// omitted — or <see langword="null"/> (FS-19 OPEN-53).
    /// </summary>
    public bool? RightToLeft { get; init; }

    /// <summary>
    /// <c>@eaLnBrk</c> — whether an east-asian word may be broken in half, true where omitted — or
    /// <see langword="null"/> (FS-19 OPEN-53).
    /// </summary>
    public bool? EastAsianLineBreak { get; init; }

    /// <summary>
    /// <c>@hangingPunct</c> — whether punctuation at the end of a line hangs rather than being carried
    /// to the next, false where omitted — or <see langword="null"/> (FS-19 OPEN-53).
    /// </summary>
    public bool? HangingPunctuation { get; init; }
}

/// <summary>One <c>a:p</c> of a text body (FS-19 §7.2, §7.3).</summary>
/// <param name="Properties">The paragraph's <c>a:pPr</c>, or null when it states none.</param>
/// <param name="Runs">The runs, in document order. Empty for a paragraph with no content.</param>
/// <param name="EndProperties">
/// <c>a:endParaRPr</c>, or null when the paragraph states none. Kept because it is the only thing
/// an <b>empty</b> paragraph states about its own height — a blank line between two paragraphs is
/// as tall as this record says and as tall as nothing else does — and because it counts towards the
/// height of the last line of any other (FS-19 §7.6). An element that says nothing is
/// <see cref="TextRunProperties.Inherited"/> and not null, for that line has it all the same. Where the
/// file states no element, a paragraph of nothing but runs without a letter has the look of its level here.
/// </param>
public sealed record TextParagraph(
    ParagraphProperties? Properties,
    IReadOnlyList<TextRun> Runs,
    TextRunProperties? EndProperties)
{
    /// <inheritdoc/>
    public bool Equals(TextParagraph? other) =>
        other is not null
        && Properties == other.Properties
        && ModelSequence.Equal(Runs, other.Runs)
        && EndProperties == other.EndProperties;

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(Properties, ModelSequence.Hash(Runs), EndProperties);
}

/// <summary>A text body's <c>a:bodyPr</c> (ECMA-376 Part 1 §21.1.2.1.1; FS-19 §7.1, §7.2, §7.4, §7.5).</summary>
/// <param name="LeftInset"><c>@lIns</c> in EMU, or null when the body states none.</param>
/// <param name="TopInset"><c>@tIns</c>, or null.</param>
/// <param name="RightInset"><c>@rIns</c>, or null.</param>
/// <param name="BottomInset"><c>@bIns</c>, or null.</param>
/// <param name="Wrap"><c>@wrap</c>, or null when absent (§7.2 reads that as <c>square</c>).</param>
/// <param name="Anchor"><c>@anchor</c>, or null.</param>
/// <param name="AnchorCenter"><c>@anchorCtr</c>, or null.</param>
/// <param name="Vertical"><c>@vert</c>, or null.</param>
/// <param name="Rotation"><c>@rot</c> in 60000ths of a degree, or null — §7.5 <b>adds</b> it to the shape's.</param>
/// <param name="Upright"><c>@upright</c>, or null. Set, it cancels the shape's rotation for the body (§7.5).</param>
/// <param name="VerticalOverflow"><c>@vertOverflow</c>, or null.</param>
/// <param name="HorizontalOverflow"><c>@horzOverflow</c>, or null.</param>
/// <param name="Autofit">
/// Which autofit element the body states and its scales, or <see langword="null"/> when it states
/// none — which §7.4's last row gives the same disposition as <c>a:noAutofit</c> and which is still
/// a different fact about the file.
/// </param>
/// <remarks>
/// <para><b>The four insets are nullable and the ECMA defaults are NOT applied here.</b> §7.1
/// tabulates them — 91440 / 45720 / 91440 / 45720 EMU — and calls them the standard's own, so they
/// are not an open row; what they are is the <em>consumer's</em> to apply, at the moment it insets a
/// rectangle. A model that baked them in could not tell <c>LAY/textbox-rich</c>'s
/// <c>Custom Insets</c> frame, which states all four away, from one that states nothing — and §7.1
/// keeps that fixture precisely so a reader which ignored the attributes and one which ignored the
/// defaults give different answers.</para>
/// <para><b>WordArt's warp is carried as it is written,</b> with its adjust values: which of them is
/// followed is §7.7's, and one that is not is reported. <c>a:lstStyle</c> is not here: §7 states the body's
/// properties, the paragraph's and the run's, and a list style is a fourth cascade level nothing in
/// §7 reads.</para>
/// </remarks>
public sealed record BodyProperties(
    long? LeftInset,
    long? TopInset,
    long? RightInset,
    long? BottomInset,
    TextWrap? Wrap,
    TextAnchor? Anchor,
    bool? AnchorCenter,
    TextVertical? Vertical,
    int? Rotation,
    bool? Upright,
    TextOverflow? VerticalOverflow,
    TextOverflow? HorizontalOverflow,
    TextAutofit? Autofit)
{
    /// <summary>An <c>a:bodyPr</c> with no attributes and no children — the all-null record.</summary>
    public static BodyProperties Default { get; } =
        new(null, null, null, null, null, null, null, null, null, null, null, null, null);

    /// <summary>
    /// The <c>a:prstTxWarp</c>: its <c>@prst</c> as written — one of <c>ST_TextShapeType</c>'s tokens — and its adjust
    /// values, or <see langword="null"/> when the body states no warp element. <c>textNoShape</c> is the token
    /// that states no warp.
    /// </summary>
    public ShapeGeometry.Preset? Warp { get; init; }

    /// <summary>
    /// Whether the body states 3-D text: an <c>a:scene3d</c> or <c>a:sp3d</c> child of
    /// <c>a:bodyPr</c>, which FS-19 §7.6 grades with WordArt's other text effects.
    /// </summary>
    public bool HasThreeD { get; init; }

    /// <summary>
    /// <c>@numCol</c>, or <see langword="null"/> — which ECMA-376 §21.1.2.1.1 reads as one column
    /// (FS-19 OPEN-53).
    /// </summary>
    public int? Columns { get; init; }

    /// <summary><c>@compatLnSpc</c>, or <see langword="null"/> — false where omitted (FS-19 OPEN-53).</summary>
    public bool? CompatibleLineSpacing { get; init; }

    /// <summary>
    /// <c>@spcFirstLastPara</c>, or <see langword="null"/> — which §21.1.2.1.1 reads as false: the
    /// first paragraph's <c>a:spcBef</c> and the last's <c>a:spcAft</c> are then not respected.
    /// </summary>
    public bool? SpaceFirstLastParagraph { get; init; }
}

/// <summary>
/// One <c>xdr:txBody</c> (ECMA-376 Part 1 §21.1.2; FS-19 §7). A connector carries none — the
/// schema gives <c>xdr:cxnSp</c> no text body.
/// </summary>
/// <param name="Properties">The body's <c>a:bodyPr</c>. Never null; an absent element is <see cref="BodyProperties.Default"/>.</param>
/// <param name="Paragraphs">
/// The paragraphs, in document order. <b>Empty is a real answer</b> — §7: "an empty body draws
/// nothing and records nothing beyond the frame's own occurrence" — and so is a single paragraph
/// holding no runs, which is what a producer writes for an empty text box. The two are different
/// markup and the model keeps them apart.
/// </param>
/// <remarks>
/// <b>Nothing here is laid out.</b> §7.2's wrapping, §7.4's autofit and §7.5's rotation are the
/// front that draws the body; this record carries what the part states so that front has something
/// to lay out without re-opening it (FS-00 §3 R2).
/// </remarks>
public sealed record TextBody(BodyProperties Properties, IReadOnlyList<TextParagraph> Paragraphs)
{
    /// <summary>
    /// The face of a run that names none: the theme's major or minor latin face, whichever the shape's
    /// <c>a:fontRef</c> asks for (FS-19 §7.3), or <see langword="null"/> where the theme declares none.
    /// </summary>
    public string? Typeface { get; init; }

    /// <inheritdoc/>
    public bool Equals(TextBody? other) =>
        other is not null
        && Properties == other.Properties
        && string.Equals(Typeface, other.Typeface, StringComparison.Ordinal)
        && ModelSequence.Equal(Paragraphs, other.Paragraphs);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Properties, Typeface, ModelSequence.Hash(Paragraphs));
}
