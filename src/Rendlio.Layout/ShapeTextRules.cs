using System.Globalization;
using System.Text;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// How far a frame chain turns a text body on the page, and whether it mirrors it — FS-19 §7.5's
/// "text is never mirrored by a flip", as arithmetic over <c>ST_Angle</c>'s units.
/// </summary>
/// <param name="Angle">
/// The turn, in 60000ths of a degree, clockwise (FS-00 §6), normalised into <c>[0, 21600000)</c>.
/// </param>
/// <param name="Mirrored">
/// Whether the chain's transform also reflects. A text body drops this half and keeps
/// <paramref name="Angle"/> — that dropping is the whole of what the type is for.
/// </param>
/// <remarks>
/// <para>
/// <b>Every flip-then-rotate is a rotation, or a rotation after one horizontal mirror.</b> FS-19 §3
/// composes a frame's <c>@flipH</c>/<c>@flipV</c> and <c>@rot</c> as <c>R(rot)·F</c>, and
/// <c>F</c> is one of four matrices: the identity, the horizontal mirror <c>Fh</c>, the vertical
/// mirror — which is <c>R(180°)·Fh</c> — and both, which is <c>R(180°)</c>. So every such transform,
/// and every composition of them down a group chain, is <c>R(θ)·Fh^k</c> for one angle and one
/// <c>k</c>, and the type carries exactly that pair. Composing is
/// <c>(a, i) then (b, j) = (a ± b, i xor j)</c>, the minus when the outer one mirrors, because
/// <c>Fh·R(b) = R(−b)·Fh</c>.
/// </para>
/// <para>
/// <b>Dropping <c>Fh^k</c> reproduces every text matrix the rig measured</b> (record §3.10, FS-19
/// §7.5): <c>flipH</c> leaves the text at the identity, <c>flipV</c> turns it through 180° —
/// <c>[-1 0 0 -1]</c> — and <c>flipH</c> with <c>rot="5400000"</c> turns it 90° clockwise. All
/// three determinants are +1, which is the "never mirrored" the section states. What the rig did
/// not measure — <c>flipV</c> beside a rotation, both flips, a flipped or turned group — is
/// FS-19 <b>OPEN-43</b>, and this decomposition is the reading implemented for it.
/// </para>
/// <para>
/// <b>Integers, not a matrix.</b> The angles are summed in <see cref="long"/> so that a body whose
/// net turn is zero is recognised as zero exactly — FS-19 §7.5's <c>vert270</c> inside a shape at
/// <c>rot="5400000"</c> is drawn as <c>text</c> ops, and a product of two
/// <see cref="DegreeTrig"/> matrices at 30° and −30° would come back a rounding away from the
/// identity and take the outline route for no reason.
/// </para>
/// </remarks>
internal readonly record struct TextOrientation(long Angle, bool Mirrored)
{
    /// <summary>Whether an odd number of the levels are mirrored from top to bottom.</summary>
    internal bool UpsideDown { get; init; }

    /// <summary>What the chain turns with every mirror of it left aside: a light turns with that alone (FS-19 §6.1).</summary>
    internal long Turned => UpsideDown ? Normalised(Angle + HalfTurn) : Angle;

    /// <summary>A full turn in <c>ST_Angle</c>'s units — <see cref="DegreeTrig.FullTurn"/>, as an integer.</summary>
    internal const long FullTurn = 21_600_000;

    /// <summary>A half turn.</summary>
    internal const long HalfTurn = 10_800_000;

    /// <summary>A quarter turn — <c>vert</c>'s 90°.</summary>
    internal const long QuarterTurn = 5_400_000;

    /// <summary>The orientation of a frame chain that turns and mirrors nothing.</summary>
    internal static TextOrientation Level => default;

    /// <summary>
    /// One level's flip-then-rotate (FS-19 §3) as <c>R(θ)·Fh^k</c>.
    /// </summary>
    /// <param name="flipH"><c>@flipH</c>.</param>
    /// <param name="flipV"><c>@flipV</c>.</param>
    /// <param name="rotation"><c>@rot</c>, in 60000ths of a degree.</param>
    /// <returns>The pair.</returns>
    /// <remarks>
    /// <c>Fv = R(180°)·Fh</c> and <c>Fh·Fv = R(180°)</c>, so a vertical flip contributes a half turn
    /// and toggles the mirror, and a horizontal one toggles the mirror alone.
    /// </remarks>
    internal static TextOrientation Of(bool flipH, bool flipV, long rotation) => flipV
        ? new TextOrientation(Normalised(rotation + HalfTurn), !flipH) { UpsideDown = true }
        : new TextOrientation(Normalised(rotation), flipH);

    /// <summary>This orientation applied after <paramref name="inner"/> — the outer level first in the chain.</summary>
    /// <param name="inner">The level inside this one.</param>
    /// <returns><c>this ∘ inner</c>.</returns>
    internal TextOrientation Then(TextOrientation inner) => new(
        Normalised(Angle + (Mirrored ? -inner.Angle : inner.Angle)),
        Mirrored != inner.Mirrored)
    {
        UpsideDown = UpsideDown != inner.UpsideDown,
    };

    /// <summary>An angle normalised into <c>[0, FullTurn)</c>.</summary>
    /// <param name="angle">Any angle, in 60000ths of a degree.</param>
    /// <returns>The same direction, normalised.</returns>
    internal static long Normalised(long angle)
    {
        long turned = angle % FullTurn;
        return turned < 0 ? turned + FullTurn : turned;
    }
}

/// <summary>
/// The FS-19 §7 rules whose firing a frame's <c>F-LAY-textbox</c> <c>detail</c> names, in the order
/// the <c>detail</c> prefers them.
/// </summary>
/// <remarks>
/// <b>One sentence per rule, and the first rule wins</b> — the reason
/// <c>ShapeFramePainter</c>'s own rule enum gives, and FS-09 §6's: the report keeps the first
/// <c>detail</c> per (id, status) and aggregates the locations under it, so a sentence composed per
/// body would describe one body and not the entry.
/// </remarks>
internal enum ShapeTextRule
{
    /// <summary>§7.3: a mathematical formula, drawn as one line.</summary>
    Formula,

    /// <summary>§7.1: an <c>a:rect</c> that cannot be evaluated or lies out of reach; the whole box is used.</summary>
    BodyRectangle,

    /// <summary>
    /// §7 and FS-19's scope table: WordArt text effects — a warp, a run's effects, the body's 3-D —
    /// not applied.
    /// </summary>
    TextEffects,

    /// <summary>§7.7: more letters than are drawn as outlines.</summary>
    ManyLetters,

    /// <summary>§7.2: a body or paragraph layout property this module does not lay out — OPEN-53.</summary>
    LayoutProperty,

    /// <summary>§7.2: <c>@algn</c> <c>just</c> or <c>dist</c>, drawn left.</summary>
    Justified,

    /// <summary>§7.3: a bullet with a font, a colour or a size of its own, drawn in the run's.</summary>
    Bullet,

    /// <summary>§7.3: an <c>a:buAutoNum</c> this module does not number — OPEN-46.</summary>
    BulletUnnumbered,

    /// <summary>§7.4: <c>@vertOverflow="ellipsis"</c>, clipped with no ellipsis glyph.</summary>
    Ellipsis,

    /// <summary>§7.4: an overflow clip a turned body cannot be given, because <c>clipRect</c> is axis-aligned.</summary>
    TurnedClip,

    /// <summary>
    /// §7.4: lines that do not fit, in place of a font that may be lower or narrower than they are, drawn and not left out.
    /// </summary>
    Uncounted,

    /// <summary>
    /// §7.2: a line that ends between two syllables of Korean — OPEN-53.
    /// </summary>
    Korean,

    /// <summary>§7.5: <c>eaVert</c>, <c>mongolianVert</c> or <c>wordArtVertRtl</c>, drawn as <c>vert</c>.</summary>
    VerticalScript,

    /// <summary>§7.5: a <c>wordArtVert</c> body, drawn as one stack in one style — OPEN-47.</summary>
    Stacked,

    /// <summary>§7.7: an underline of a stacked text in an envelope, drawn under each letter.</summary>
    StackedUnderline,

    /// <summary>§7.3: an underline or strike style FS-06 §8 has no row for — OPEN-45.</summary>
    Decoration,

    /// <summary>§7.3: a run's paint other than §7.3's colour ladder — OPEN-52.</summary>
    RunPaint,

    /// <summary>
    /// §7.3: a run's capitals, letter spacing, height normalization or right-to-left flag —
    /// OPEN-52.
    /// </summary>
    RunTypography,

    /// <summary>§7.3: a run colour carrying a transform FS-01 §6.7.2 gives no formula for.</summary>
    ColorTransform,

    /// <summary>No rule fired.</summary>
    None,
}

/// <summary>
/// One paragraph's bullet as FS-19 §7.3 draws it.
/// </summary>
/// <param name="Text">
/// The characters drawn — <c>@char</c>, or the scheme's numeral with its punctuation — or
/// <see langword="null"/> where an <c>a:buAutoNum</c> asked for a number this module does not
/// write (OPEN-46).
/// </param>
internal readonly record struct ParagraphBullet(string? Text);

/// <summary>
/// FS-19 §7's decisions that are decided from the markup alone — what a body is, how far it turns,
/// how a run's own properties read, and which rules it fires.
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything here reads the model and nothing else.</b> No face is resolved and nothing is shaped. What
/// needs either — §7.5's <c>unsupported</c> for a face with no outlines, <see cref="ShapeTextRule.Uncounted"/>
/// and <see cref="ShapeTextRule.Korean"/> — is the layout's to say.
/// </para>
/// <para>
/// Pure: functions of their arguments, no culture, no clock (FS-00 §3 R4).
/// </para>
/// </remarks>
internal static class ShapeTextRules
{
    /// <summary>
    /// <c>@sz</c>'s default in points: FS-19 §7.3 — <b>1100</b> hundredths, measured as a constant
    /// rather than the workbook's <c>Normal</c> size (OPEN-14, resolved).
    /// </summary>
    internal const double DefaultSizePt = 11.0;

    /// <summary><c>@sz</c>'s unit: hundredths of a point.</summary>
    internal const double HundredthsPerPoint = 100.0;

    /// <summary>The unit of <c>a:spcPct</c>, <c>@fontScale</c> and <c>@lnSpcReduction</c>: thousandths of a percent.</summary>
    internal const double PercentScale = 100000.0;

    /// <summary>How far Excel leans the letters of a face without an italic, as a share of their height (§7.5, measured).</summary>
    private const double OwnSlant = 0.34;

    /// <summary>
    /// The <c>ST_TextShapeType</c> token that states no warp — ECMA-376 §20.1.10.76: "the text
    /// should not be warped but instead be constrained by the normal text bounding box".
    /// </summary>
    internal const string NoWarp = "textNoShape";

    /// <summary>
    /// A run's size in points before §7.4's <c>@fontScale</c>: <c>@sz</c> in hundredths, the measured
    /// 11 pt where absent (OPEN-14).
    /// </summary>
    /// <param name="properties">The run's properties, or <see langword="null"/>.</param>
    /// <returns>The size.</returns>
    /// <remarks>
    /// A size that is not above zero is outside <c>ST_TextFontSize</c> and has no glyph to draw at, so
    /// it takes the default an absent one does. One spelling for the layout and the grade, so the two
    /// cannot disagree about which runs a size-dependent rule reaches.
    /// </remarks>
    internal static double SizePt(TextRunProperties? properties) =>
        properties?.SizeHundredths is > 0 and int size ? size / HundredthsPerPoint : DefaultSizePt;

    /// <summary>
    /// §7.4's <c>a:normAutofit/@fontScale</c>, as the factor every run's size is multiplied by.
    /// </summary>
    /// <param name="autofit">The body's autofit element, or <see langword="null"/>.</param>
    /// <returns>The factor; 1 where the body states none.</returns>
    /// <remarks>
    /// "Applied as stated — they are numbers in the file, not a re-measurement". A scale that is not
    /// above zero is outside <c>ST_TextFontScalePercentOrPercentString</c> and would scale every glyph
    /// out of existence, so it is read as no scale, which is what an absent one is.
    /// </remarks>
    internal static double FontScale(TextAutofit? autofit) =>
        autofit is { Kind: TextAutofitKind.Normal, FontScale: > 0 and int scale } ? scale / PercentScale : 1.0;

    /// <summary>
    /// Whether a run draws no ink: its fill is <c>a:noFill</c> — ECMA-376 §20.1.8.44, "no fill is
    /// applied to the parent element" — FS-19 OPEN-52's reading, or <c>a:grpFill</c>, for which Excel
    /// draws none either, whatever the group around it is filled with (measured).
    /// </summary>
    /// <param name="properties">The run's properties, or <see langword="null"/>.</param>
    /// <returns>True for a run stating one of the two.</returns>
    internal static bool DrawsNoInk(TextRunProperties? properties) => properties?.NonSolidFill is "noFill" or "grpFill";

    /// <summary>
    /// The <c>ST_TextUnderlineType</c> tokens FS-06 §8 has no row for, which are drawn as its single
    /// rule (OPEN-45). <c>none</c>, <c>sng</c> and <c>dbl</c> are not here: the first is no rule and
    /// the other two are §8's own <c>single</c> and <c>double</c>.
    /// </summary>
    private static readonly string[] OtherUnderlines =
    [
        "words", "heavy", "dotted", "dottedHeavy", "dash", "dashHeavy", "dashLong", "dashLongHeavy",
        "dotDash", "dotDashHeavy", "dotDotDash", "dotDotDashHeavy", "wavy", "wavyHeavy", "wavyDbl",
    ];

    /// <summary>
    /// Whether a body draws anything — FS-19 §7's "an empty body draws nothing and records nothing
    /// beyond the frame's own occurrence", read as: no run or field of it carries a character.
    /// </summary>
    /// <param name="body">The body, or <see langword="null"/> for a shape with no <c>xdr:txBody</c>.</param>
    /// <returns><see langword="true"/> when at least one run carries text.</returns>
    /// <remarks>
    /// A paragraph of nothing but <c>a:br</c>, and one holding only an <c>a:endParaRPr</c>, carry
    /// no character: what they give a body is height, and a body made only of height draws nothing
    /// a page could show. A run of spaces <em>does</em> carry characters — its glyphs have no ink,
    /// but they are text the body states, so the body is laid out and graded.
    /// </remarks>
    internal static bool Draws(TextBody? body) =>
        body is not null && body.Paragraphs.Any(static paragraph => paragraph.Runs.Any(HasCharacters));

    /// <summary>Whether one run carries characters to draw.</summary>
    /// <param name="run">The run.</param>
    /// <returns>True for an <c>a:r</c> or an <c>a:fld</c> whose text is not empty.</returns>
    internal static bool HasCharacters(TextRun run) => Characters(run) is { Length: > 0 };

    /// <summary>
    /// The characters one run draws: an <c>a:r</c>'s text, an <c>a:fld</c>'s cached text — never
    /// evaluated (ADR-002, FS-19 §7.3) — or nothing for an <c>a:br</c>.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>The characters, or <see langword="null"/>.</returns>
    internal static string? Characters(TextRun run) => run switch
    {
        TextRun.Text text => text.Characters,
        TextRun.Field field => field.Characters,
        _ => null,
    };

    /// <summary><c>@vert</c>, with its schema default.</summary>
    /// <param name="properties">The body's properties.</param>
    /// <returns>The vertical type, <c>horz</c> where absent.</returns>
    internal static TextVertical VerticalOf(BodyProperties properties) =>
        properties.Vertical ?? TextVertical.Horizontal;

    /// <summary>
    /// The turn §7.5 adds for <c>@vert</c>: <c>vert</c> 90° clockwise, <c>vert270</c> 270°, and the
    /// three script-specific values as <c>vert</c>.
    /// </summary>
    /// <param name="vertical">The vertical type.</param>
    /// <returns>The turn, in 60000ths of a degree.</returns>
    /// <remarks>
    /// FS-19 §7.5's "turn the body ±90°", with FS-00 §6's clockwise-positive sign: <c>vert</c> is the
    /// quarter turn clockwise and <c>vert270</c> three of them. <c>wordArtVert</c> turns nothing —
    /// its glyphs stay upright in a stack (FS-06 §9).
    /// </remarks>
    internal static long VerticalTurn(TextVertical vertical) => vertical switch
    {
        TextVertical.Vertical
            or TextVertical.EastAsianVertical
            or TextVertical.MongolianVertical
            or TextVertical.WordArtVerticalRightToLeft => TextOrientation.QuarterTurn,
        TextVertical.Vertical270 => 3 * TextOrientation.QuarterTurn,
        _ => 0,
    };

    /// <summary>
    /// The body's net turn on the page: FS-19 §7.5's "<c>a:bodyPr/@rot</c> adds to the shape's
    /// rotation; <c>@upright="1"</c> cancels it", with <c>@vert</c>'s quarter turns added.
    /// </summary>
    /// <param name="properties">The body's properties.</param>
    /// <param name="chain">What the frame chain turns the body by (<see cref="TextOrientation"/>).</param>
    /// <returns>The net turn, normalised; zero when the body is drawn level.</returns>
    /// <remarks>
    /// <para>
    /// <b><c>@upright</c> cancels the chain's turn and the body's own <c>@rot</c> together</b> — the
    /// shape's <c>@rot</c>, a <c>@flipV</c>'s half turn, an enclosing group's, and
    /// <c>a:bodyPr/@rot</c>. ECMA-376 Part 1 §21.1.2.1.1 states it: the text is to "remain upright,
    /// regardless of the transform applied to it and the accompanying shape transform", and its own
    /// example — <c>upright="1" rot="5400000"</c> — "appears as though no transform has been applied
    /// to it".
    /// </para>
    /// <para>
    /// <b><c>@vert</c>'s quarter turns still apply beside it</b>, as measured (FS-19 §7.5): it is not a
    /// transform but an arrangement of the text.
    /// </para>
    /// </remarks>
    internal static long NetAngle(BodyProperties properties, TextOrientation chain) =>
        TextOrientation.Normalised(
            (properties.Upright == true ? 0L : chain.Angle + (properties.Rotation ?? 0))
            + VerticalTurn(VerticalOf(properties)));

    /// <summary>
    /// Whether §7.4's clip can be given to this body as a <c>clipRect</c>: its text rectangle stands on the page
    /// with its sides level and upright.
    /// </summary>
    /// <param name="properties">The body's properties.</param>
    /// <param name="chain">The frame chain's orientation.</param>
    /// <returns>True when a clip on the text rectangle is a <c>clipRect</c> on the page.</returns>
    /// <remarks>
    /// A <c>clipRect</c> is axis-aligned (FS-08 §3.1), and the rectangle turns with the frame chain and with the
    /// body's own <c>@rot</c>, so the clip is exact at every quarter turn of the two. An upright body's rectangle
    /// always stands on the page, and <c>@vert</c> turns the lines in it and not the rectangle. At any other angle
    /// §7.4's "a rotated body is <c>approximated</c> instead" applies.
    /// </remarks>
    internal static bool ClipsExactly(BodyProperties properties, TextOrientation chain) =>
        properties.Upright == true || (chain.Angle + (properties.Rotation ?? 0)) % TextOrientation.QuarterTurn == 0;

    /// <summary>
    /// Whether the lines that do not fit into the body are left out: <c>@vertOverflow</c> <c>clip</c> or
    /// <c>ellipsis</c> (§7.4).
    /// </summary>
    /// <param name="properties">The body's properties.</param>
    internal static bool LeavesLinesOut(BodyProperties properties) =>
        properties.VerticalOverflow is TextOverflow.Clip or TextOverflow.Ellipsis;

    /// <summary>Whether the body asks §7.4 for a clip on either axis.</summary>
    /// <param name="properties">The body's properties.</param>
    /// <returns>True for <c>@vertOverflow</c> <c>clip</c> or <c>ellipsis</c>, or <c>@horzOverflow="clip"</c>.</returns>
    internal static bool AsksForClip(BodyProperties properties) =>
        LeavesLinesOut(properties) || properties.HorizontalOverflow is TextOverflow.Clip;

    /// <summary>
    /// §7.3's colour ladder, as far as the markup decides it: the run's own <c>a:solidFill</c>, else
    /// <c>xdr:style/a:fontRef</c>'s colour, else <see langword="null"/> — FS-19 §7.3's measured
    /// <c>FF000000</c> (OPEN-13, resolved).
    /// </summary>
    /// <param name="properties">The run's properties, or <see langword="null"/>.</param>
    /// <param name="fontColour">The frame's <c>a:fontRef</c> colour, or <see langword="null"/>.</param>
    /// <returns>The rung that applies, or <see langword="null"/> for black.</returns>
    /// <remarks>
    /// A placeholder names no colour — <see cref="ShapeColor.IsPlaceholder"/>'s own remarks — so it is
    /// not a rung, and the ladder steps past it to the next.
    /// </remarks>
    internal static ShapeColor? Colour(TextRunProperties? properties, ShapeColor? fontColour)
    {
        if (properties?.Color is { IsPlaceholder: false } own)
        {
            return own;
        }

        return fontColour is { IsPlaceholder: false } referenced ? referenced : null;
    }

    /// <summary>
    /// A run's <c>@u</c> on FS-06 §8's table: <c>sng</c> and <c>dbl</c> are its <c>single</c> and
    /// <c>double</c>, <c>none</c> and an absent attribute are no rule, and every other
    /// <c>ST_TextUnderlineType</c> token is drawn as <c>single</c> — OPEN-45.
    /// </summary>
    /// <param name="token">The token as written, or <see langword="null"/>.</param>
    /// <param name="approximated">Whether the token reached OPEN-45's arm.</param>
    /// <returns>The kind FS-06 §8 draws.</returns>
    /// <remarks>
    /// A token outside <c>ST_TextUnderlineType</c> altogether is markup the schema forbids, and it
    /// draws no rule: the reader keeps the raw token rather than validating it (FS-19 §1's model
    /// remarks on <c>TextRunProperties.Underline</c>), and inventing a rule for a value no type
    /// admits would put ink on the page out of nothing the file states.
    /// </remarks>
    internal static UnderlineKind Underline(string? token, out bool approximated)
    {
        approximated = false;
        switch (token)
        {
            case "sng":
                return UnderlineKind.Single;

            case "dbl":
                return UnderlineKind.Double;

            case null:
            case "none":
                return UnderlineKind.None;

            default:
                if (OtherUnderlines.Contains(token, StringComparer.Ordinal))
                {
                    approximated = true;
                    return UnderlineKind.Single;
                }

                return UnderlineKind.None;
        }
    }

    /// <summary>
    /// A run's <c>@strike</c>: <c>sngStrike</c> is FS-06 §8's strike, and <c>dblStrike</c> is drawn
    /// as it — OPEN-45.
    /// </summary>
    /// <param name="token">The token as written, or <see langword="null"/>.</param>
    /// <param name="approximated">Whether the token reached OPEN-45's arm.</param>
    /// <returns>Whether a strike is drawn.</returns>
    internal static bool Strike(string? token, out bool approximated)
    {
        approximated = string.Equals(token, "dblStrike", StringComparison.Ordinal);
        return approximated || string.Equals(token, "sngStrike", StringComparison.Ordinal);
    }

    /// <summary>Every paragraph's bullet, its number counted as Excel counts it (FS-19 §7.3).</summary>
    /// <param name="body">The body.</param>
    /// <param name="count">
    /// The shaper's count of letters, called with nought for each paragraph, so that the limits of a run are looked at in
    /// a body of millions of them (FS-12 §6), or <see langword="null"/>.
    /// </param>
    /// <returns>One entry per paragraph: its bullet, or <see langword="null"/> where it draws none.</returns>
    /// <remarks>
    /// <para>
    /// <b>A bullet is drawn on a paragraph that draws text, and on no other</b> — a bullet beside
    /// nothing marks no item. <c>a:buNone</c>, an absent bullet and an <c>a:buChar</c> stating no
    /// <c>@char</c> draw nothing.
    /// </para>
    /// <para>
    /// <b>One count per level, measured.</b> A paragraph goes on counting where the last one of its level
    /// stopped if that one is numbered by the same scheme from the same <c>@startAt</c>, 1 where it states none,
    /// and begins anew otherwise: after another scheme, another start, a bullet character, or no bullet at all. What stands
    /// at a deeper level in between does not matter, and a paragraph ends every count deeper than its own.
    /// An empty paragraph ends its level's count too, unless it carries the same number itself.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<ParagraphBullet?> Bullets(TextBody body, Action<int>? count = null)
    {
        ArgumentNullException.ThrowIfNull(body);

        var bullets = new ParagraphBullet?[body.Paragraphs.Count];
        Dictionary<int, (string? Scheme, int StartAt, int Counted)> counts = [];
        for (int at = 0; at < bullets.Length; at++)
        {
            count?.Invoke(0);
            TextParagraph paragraph = body.Paragraphs[at];
            int level = paragraph.Properties?.Level ?? 0;
            var number = paragraph.Properties?.Bullet as TextBullet.AutoNumber;

            foreach (int deeper in counts.Keys.Where(key => key > level).ToList())
            {
                counts.Remove(deeper);
            }

            int counted = 0;
            if (number is null)
            {
                counts.Remove(level);
            }
            else if (counts.TryGetValue(level, out (string? Scheme, int StartAt, int Counted) last)
                && last.Scheme == number.Scheme
                && last.StartAt == (number.StartAt ?? 1))
            {
                counted = last.Counted;
            }

            if (!paragraph.Runs.Any(HasCharacters))
            {
                continue;
            }

            if (number is not null)
            {
                counts[level] = (number.Scheme, number.StartAt ?? 1, counted + 1);
            }

            bullets[at] = paragraph.Properties?.Bullet switch
            {
                TextBullet.Character { Glyph: { Length: > 0 } glyph } => new ParagraphBullet(glyph),
                // Summed wide and held at int's top: a @startAt the reader admitted near it would
                // otherwise wrap negative, and past MaxNumber the answer is "no number" either way.
                TextBullet.AutoNumber => new ParagraphBullet(
                    Numeral(number!.Scheme, (int)Math.Min((long)(number.StartAt ?? 1) + counted, int.MaxValue))),
                _ => null,
            };
        }

        return bullets;
    }

    /// <summary>
    /// One number in one <c>ST_TextAutonumberScheme</c>, or <see langword="null"/> where this module
    /// does not write it (OPEN-46).
    /// </summary>
    /// <param name="scheme">The <c>@type</c> token.</param>
    /// <param name="number">The number.</param>
    /// <returns>The numeral with the scheme's punctuation.</returns>
    /// <remarks>
    /// <para>
    /// The schemes written are the ones whose names state their whole rendering — a numeral system
    /// (<c>arabic</c>, <c>alphaLc</c>/<c>alphaUc</c>, <c>romanLc</c>/<c>romanUc</c>) and a
    /// punctuation (<c>Plain</c>, <c>Period</c>, <c>ParenR</c>, <c>ParenBoth</c>) — over the range
    /// each system has a spelling for: arabic from 0, roman numerals from 1 to 3999, and letters from
    /// 1 with ECMA-376 Part 1 §21.1.2.4.1's own rule past the alphabet: "If the numbers are larger
    /// than 26, then multiple letters should be used. For instance 27 should be represented as 'aa'
    /// and similarly 53 should be 'aaa'." The East Asian, Hebrew, Arabic-script, Hindi, Thai and
    /// circled schemes, and a number outside its system's range, draw no number rather than one this
    /// module would have to invent.
    /// </para>
    /// <para>
    /// <b>No number past <see cref="MaxNumber"/>, in any system.</b> That is
    /// <c>ST_TextBulletStartAtNum</c>'s own maximum (§20.1.10.63), and a ceiling the letters need:
    /// each pass of the alphabet adds a letter, and the reader admits any non-negative
    /// <c>@startAt</c> (FS-01's model records what the file said), so without one a file could ask a
    /// single bullet for tens of millions of characters.
    /// </para>
    /// </remarks>
    internal static string? Numeral(string? scheme, int number)
    {
        if (number > MaxNumber)
        {
            return null;
        }

        if (scheme is null)
        {
            return null;
        }

        (string system, string punctuation) = scheme switch
        {
            _ when scheme.StartsWith("arabic", StringComparison.Ordinal) => ("arabic", scheme["arabic".Length..]),
            _ when scheme.StartsWith("alphaLc", StringComparison.Ordinal) => ("alphaLc", scheme["alphaLc".Length..]),
            _ when scheme.StartsWith("alphaUc", StringComparison.Ordinal) => ("alphaUc", scheme["alphaUc".Length..]),
            _ when scheme.StartsWith("romanLc", StringComparison.Ordinal) => ("romanLc", scheme["romanLc".Length..]),
            _ when scheme.StartsWith("romanUc", StringComparison.Ordinal) => ("romanUc", scheme["romanUc".Length..]),
            _ => (string.Empty, string.Empty),
        };

        string? numeral = system switch
        {
            "arabic" when number >= 0 => number.ToString(CultureInfo.InvariantCulture),
            "alphaLc" when number >= 1 => Letters('a', number),
            "alphaUc" when number >= 1 => Letters('A', number),
            "romanLc" when number is >= 1 and <= 3999 => Roman(number).ToLowerInvariant(),
            "romanUc" when number is >= 1 and <= 3999 => Roman(number),
            _ => null,
        };

        return numeral is null
            ? null
            : punctuation switch
            {
                "Plain" => numeral,
                "Period" => numeral + ".",
                "ParenR" => numeral + ")",
                "ParenBoth" => "(" + numeral + ")",
                _ => null,
            };
    }

    /// <summary>
    /// The largest number an autonumber is written for — <c>ST_TextBulletStartAtNum</c>'s maximum,
    /// ECMA-376 Part 1 §20.1.10.63.
    /// </summary>
    internal const int MaxNumber = 32767;

    /// <summary>
    /// A number from 1 as §21.1.2.4.1's letters: its place in the alphabet, repeated once for every
    /// pass the count has made through it — 1 is <c>a</c>, 26 <c>z</c>, 27 <c>aa</c>, 53 <c>aaa</c>.
    /// </summary>
    private static string Letters(char first, int number) =>
        new((char)(first + ((number - 1) % 26)), ((number - 1) / 26) + 1);

    /// <summary>A number from 1 to 3999 as upper-case roman numerals.</summary>
    private static string Roman(int number)
    {
        ReadOnlySpan<int> values = [1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1];
        string[] symbols = ["M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I"];

        var roman = new StringBuilder();
        for (int at = 0; at < values.Length; at++)
        {
            while (number >= values[at])
            {
                roman.Append(symbols[at]);
                number -= values[at];
            }
        }

        return roman.ToString();
    }

    /// <summary>
    /// Every §7 rule the markup of one body fires, in the order the body states them — duplicates
    /// and all; the caller keeps one per object.
    /// </summary>
    /// <param name="body">A body that <see cref="Draws"/>.</param>
    /// <param name="exactClip">Whether §7.4's clip can be given (<see cref="ClipsExactly"/>).</param>
    /// <param name="fontColour">The frame's <c>a:fontRef</c> colour, for the colour ladder.</param>
    /// <param name="count">As <see cref="Bullets"/> takes it.</param>
    /// <returns>The rules.</returns>
    internal static IEnumerable<ShapeTextRule> Rules(
        TextBody body,
        bool exactClip,
        ShapeColor? fontColour,
        Action<int>? count = null)
    {
        ArgumentNullException.ThrowIfNull(body);

        BodyProperties properties = body.Properties;

        // §7.7: a warp that is not followed, and the body's 3-D, are not drawn. Along a path no paragraph has a bullet.
        TextWarpKind warp = TextWarps.KindOf(properties);
        bool along = warp > TextWarpKind.Envelope;
        IReadOnlyList<ParagraphBullet?> bullets = along ? new ParagraphBullet?[body.Paragraphs.Count] : Bullets(body, count);
        if ((warp == TextWarpKind.None && TextWarps.IsStated(properties)) || properties.HasThreeD)
        {
            yield return ShapeTextRule.TextEffects;
        }

        // OPEN-53: columns, and a line spacing the standard calls "simplistic" and states no
        // arithmetic for. One column is what an absent @numCol states.
        if (properties.Columns is > 1 || properties.CompatibleLineSpacing == true)
        {
            yield return ShapeTextRule.LayoutProperty;
        }

        for (int at = 0; at < body.Paragraphs.Count; at++)
        {
            count?.Invoke(0);
            TextParagraph paragraph = body.Paragraphs[at];
            if (!paragraph.Runs.Any(HasCharacters))
            {
                continue;
            }

            if (paragraph.Properties?.Alignment is TextAlignment.Justify or TextAlignment.Distributed)
            {
                yield return ShapeTextRule.Justified;
            }

            // OPEN-53: §7.6 puts every run of a line on one baseline, which is base, the value an
            // absent @fontAlgn states; auto leaves the choice to the application and takes the same.
            // It lays every line out left to right, which is what an absent @rtl states, and FS-03
            // §8.5's breaker divides it, which breaks between ideographs and never before a closing
            // mark or a full stop — the two defaults, so only their opposites fire.
            if (paragraph.Properties is { } stated
                && (stated.FontAlignment is "t" or "ctr" or "b"
                    || stated.RightToLeft == true
                    || stated.EastAsianLineBreak == false
                    || stated.HangingPunctuation == true))
            {
                yield return ShapeTextRule.LayoutProperty;
            }

            if (bullets[at] is { Text: null })
            {
                yield return ShapeTextRule.BulletUnnumbered;
            }
            else if (bullets[at] is not null && paragraph.Properties!.BulletHasOwnLook)
            {
                yield return ShapeTextRule.Bullet;
            }

            foreach (TextRun run in paragraph.Runs)
            {
                if (!HasCharacters(run))
                {
                    continue;
                }

                TextRunProperties? runProperties = run.RunProperties;
                _ = Underline(runProperties?.Underline, out bool underline);
                _ = Strike(runProperties?.Strike, out bool strike);
                if (underline || strike)
                {
                    yield return ShapeTextRule.Decoration;
                }

                if (run is TextRun.Text { Formula: true })
                {
                    yield return ShapeTextRule.Formula;
                }

                if (runProperties?.Effects is { HasOtherEffect: true })
                {
                    yield return ShapeTextRule.TextEffects;
                }

                if (runProperties is not null && PaintsUnread(runProperties))
                {
                    yield return ShapeTextRule.RunPaint;
                }

                if (runProperties is not null && TypesetsUnread(runProperties))
                {
                    yield return ShapeTextRule.RunTypography;
                }

                // A run that draws no ink has no colour to approximate.
                if (!DrawsNoInk(runProperties) && Colour(runProperties, fontColour) is { DroppedTransforms.Count: > 0 })
                {
                    yield return ShapeTextRule.ColorTransform;
                }
            }
        }

        if (properties.VerticalOverflow == TextOverflow.Ellipsis && !along)
        {
            yield return ShapeTextRule.Ellipsis;
        }

        // §7.7: a warp is never cut (measured).
        bool warped = warp != TextWarpKind.None;
        if (AsksForClip(properties) && !exactClip && !warped)
        {
            yield return ShapeTextRule.TurnedClip;
        }

        if (warp != TextWarpKind.Envelope || !IsStacked(properties))
        {
            if (Unbent(properties) is { } unbent)
            {
                yield return unbent;
            }
        }
        else if (body.Paragraphs.Any(static paragraph => paragraph.Runs.Any(static run =>
            HasCharacters(run) && Underline(run.RunProperties?.Underline, out _) != UnderlineKind.None)))
        {
            yield return ShapeTextRule.StackedUnderline;
        }
    }

    /// <summary>Whether the letters of a body stand upright, one below the other.</summary>
    /// <param name="properties">The body's properties.</param>
    internal static bool IsStacked(BodyProperties properties) =>
        VerticalOf(properties) is TextVertical.WordArtVertical or TextVertical.WordArtVerticalRightToLeft;

    /// <summary>
    /// The rule of a vertical text that no envelope bends, or null where it stands as Excel prints it. An envelope changes
    /// that for a stacked text alone: there too Excel lays the letters of <c>eaVert</c> and <c>mongolianVert</c> on their
    /// side, and begins with the last line of <c>mongolianVert</c> (measured).
    /// </summary>
    /// <param name="properties">The body's properties.</param>
    internal static ShapeTextRule? Unbent(BodyProperties properties) => VerticalOf(properties) switch
    {
        TextVertical.EastAsianVertical or TextVertical.MongolianVertical or TextVertical.WordArtVerticalRightToLeft =>
            ShapeTextRule.VerticalScript,
        TextVertical.WordArtVertical => ShapeTextRule.Stacked,
        _ => null,
    };

    /// <summary>
    /// How far the letters of a face lean where they are drawn as outlines, as a share of their height (§7.5, measured):
    /// nothing where the face is the slanted one. Without a slanted one Excel leans the letters by 0.34, and so do we where
    /// the face is the one that Excel has too, or one that has letters the face of the text lacks. A face that stands for
    /// another family leans as in every other text, by about as much as the italic of that family.
    /// </summary>
    /// <param name="face">The face.</param>
    internal static double Slant(ResolvedFont face)
    {
        double text = SlantOfText(face);
        return text > 0.0 && face.Source is FontSource.UserDir or FontSource.System or FontSource.Bundled or FontSource.ScriptFallback
            ? OwnSlant
            : text;
    }

    /// <summary>How far the letters of a face lean where the back-ends write them as text (FS-06 §14.2).</summary>
    /// <param name="face">The face.</param>
    internal static double SlantOfText(ResolvedFont face) =>
        face.Synthetic.HasFlag(SyntheticStyle.Oblique) ? SyntheticStyleGeometry.ObliqueShear : 0.0;

    /// <summary>
    /// Whether a run states a paint §7.3's colour ladder does not draw — FS-19 OPEN-52: a fill other
    /// than <c>a:solidFill</c> and <c>a:noFill</c>, an <c>a:ln</c> stating a paint, an
    /// <c>a:highlight</c>, an underline's own <c>a:uLn</c>/<c>a:uFill</c> on a run that draws one, or
    /// an <c>a:hlinkClick</c>, a link whose colour ECMA-376 §21.1.2.3.5 leaves to the application
    /// ("so the generating application can determine the color of this text").
    /// </summary>
    /// <remarks>
    /// <c>a:noFill</c> is not here: it is drawn as the standard states it, as no ink
    /// (<see cref="DrawsNoInk"/>). An underline style on a run that draws no underline styles
    /// nothing, so it is not reported either.
    /// </remarks>
    private static bool PaintsUnread(TextRunProperties run) =>
        (run.NonSolidFill is not null && run.Fill is null && !DrawsNoInk(run))
        || run.HasHighlight
        || (run.HasUnderlineStyle && Underline(run.Underline, out _) != UnderlineKind.None)
        || run.HasHyperlink;

    /// <summary>
    /// Whether a run states typography this module does not set — FS-19 OPEN-52: <c>@cap</c>
    /// <c>small</c> or <c>all</c>, an <c>@spc</c> other than 0, <c>@normalizeH</c>, or
    /// <c>a:rtl</c>, which ECMA-376 §21.1.2.2.8 draws in the
    /// <c>a:cs</c> face with its neutral characters turned right to left.
    /// </summary>
    /// <param name="run">The run's properties.</param>
    private static bool TypesetsUnread(TextRunProperties run) =>
        run.Capitals is "small" or "all"
        || (run.CharacterSpacing is { } spacing && spacing != 0)
        || run.NormalizeHeight == true
        || run.RightToLeft == true;

    /// <summary>
    /// Whether a run's pairs of letters are kerned (§7.3): a <c>@kern</c> above 0 kerns text of its size and
    /// larger; without one, or at 0, no pair is.
    /// </summary>
    /// <param name="run">The run's properties.</param>
    /// <param name="sizePt">The size the run is drawn at, <c>@fontScale</c> included.</param>
    internal static bool Kerned(TextRunProperties? run, double sizePt) =>
        run?.KerningThreshold is > 0 and var kern && kern / HundredthsPerPoint <= sizePt;

    /// <summary>The status one rule earns.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns><c>rendered</c> for no rule at all, <c>approximated</c> for each.</returns>
    internal static FeatureStatus StatusOf(ShapeTextRule rule) => rule switch
    {
        ShapeTextRule.None => FeatureStatus.Rendered,
        _ => FeatureStatus.Approximated,
    };

    /// <summary>The <c>F-LAY-textbox</c> <c>detail</c> for one rule — one fixed sentence per rule.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The sentence.</returns>
    internal static string Sentence(ShapeTextRule rule) => rule switch
    {
        ShapeTextRule.Formula =>
            "A mathematical formula is drawn as one line of text: its fractions with a slash, its exponents "
            + "raised, an exponent of an exponent behind a ^, and brackets where the line would say something "
            + "else. Excel sets it in two dimensions and in Cambria Math. A brace over or under a part, a frame, a "
            + "strike, an arrow over a letter, an accent over more than one letter and a bar over more than one "
            + "word are left out.",
        ShapeTextRule.BodyRectangle =>
            "The shape's text rectangle (a:rect) cannot be evaluated or lies out of reach of any page, so the "
            + "text is laid out in the whole box of the shape, which is the standard's default.",
        ShapeTextRule.TextEffects =>
            "A look of the text is not drawn: the a:scene3d or the a:sp3d of its body; an a:prstTxWarp that leads "
            + "vertical text along a path, that the format does not have or that cannot be evaluated; or a blur, a "
            + "fill overlay, a preset shadow or an a:effectDag of a run. Its other looks are drawn.",
        ShapeTextRule.ManyLetters =>
            string.Create(
                CultureInfo.InvariantCulture,
                $"A text of more than {ShapeTextLayout.MostLetters:#,0} letters is drawn in its plain colour and without its warp, ")
            + string.Create(
                CultureInfo.InvariantCulture,
                $"and the shadow and the reflection of its shape leave it out. So is a text that brings the letters of the workbook to more than {PictureEdits.MostLooks:#,0} looks ")
            + "on all pages together: on each page that shows a letter a fill, an outline, an effect and a warp are one each, and a gradient "
            + "is ten. A letter larger than ten inches counts for more.",
        ShapeTextRule.LayoutProperty =>
            "The body or a paragraph asks for a layout that is not done: @numCol columns, the line spacing of "
            + "@compatLnSpc, a paragraph's @fontAlgn of t, ctr or b, its right-to-left @rtl, an @eaLnBrk of 0 or "
            + "an @hangingPunct of 1. The text is laid out as if it were absent.",
        ShapeTextRule.Justified =>
            "A paragraph's @algn is just or dist, which is not drawn yet; the paragraph is drawn left-aligned.",
        ShapeTextRule.Bullet =>
            "A bullet states a font, a colour or a size of its own and is drawn in the font, the colour and the "
            + "size of the paragraph's first run.",
        ShapeTextRule.BulletUnnumbered =>
            "An a:buAutoNum's @type is not one of the arabic, alphabetic and roman numberings that are known, or "
            + "its number is outside the numbering's range, so no number is drawn for it.",
        ShapeTextRule.Ellipsis =>
            "@vertOverflow=\"ellipsis\" leaves out the lines that do not fit, as clip does, and draws no "
            + "ellipsis behind the last one.",
        ShapeTextRule.TurnedClip =>
            "The body's rectangle is turned by an angle that is no quarter turn, so letters that reach over its "
            + "edge are not cut there; lines that do not fit are left out all the same.",
        ShapeTextRule.Uncounted =>
            "In the font that the file names, the text may be lower or narrower; lines that do not fit into the "
            + "shape here are drawn, because Excel may have room for them.",
        ShapeTextRule.Korean =>
            "A line ends between two syllables of Korean; where the text states Korean as its language, Excel "
            + "ends a line at a blank instead, and the stated language is not read.",
        ShapeTextRule.VerticalScript =>
            "@vert is eaVert, mongolianVert or wordArtVertRtl, which is drawn as vert; the arrangement each of "
            + "them states is not done.",
        ShapeTextRule.Stacked =>
            "A wordArtVert body is drawn as one stack in its first run's face, size, colour, shift and "
            + "decoration; Excel begins another stack beside it where the body ends and at every paragraph.",
        ShapeTextRule.StackedUnderline =>
            "An underline of a wordArtVert or wordArtVertRtl text that a warp bends is drawn under each letter; Excel draws "
            + "one line along the column, beside the letters.",
        ShapeTextRule.Decoration =>
            "An @u other than sng or dbl, or @strike=\"dblStrike\", is drawn as a single line.",
        ShapeTextRule.RunPaint =>
            "A run states a paint that is not drawn: a picture as its fill, an a:highlight or an underline's own "
            + "a:uLn or a:uFill, or an a:hlinkClick, whose colour the standard leaves to the application. The run is "
            + "drawn in its plain colour.",
        ShapeTextRule.RunTypography =>
            "A run's @cap, @spc or @normalizeH, or its right-to-left a:rtl, is not applied, so its characters "
            + "are drawn as stored, in the a:latin face at its own spacing and from left to right.",
        ShapeTextRule.ColorTransform =>
            "A run's colour carries a transform with no value or one that is not reproduced, so the colour is "
            + "the one the other transforms give.",
        _ => RenderedDetail,
    };

    /// <summary>
    /// The W4209 <c>{detail}</c> for one rule, or <see langword="null"/> for a rule FS-19 raises no
    /// code for.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The reading, short, naming the section or the row.</returns>
    /// <remarks>
    /// Two rules carry no code. §7.5's face with no outlines takes FS-03 §8.6's disposition, which is
    /// an occurrence with no warning beside it. A colour's dropped transform is §4's solid row reached
    /// from a run, and §4 gives it no code either — the occurrence is where the report states it.
    /// </remarks>
    internal static string? Reading(ShapeTextRule rule) => rule switch
    {
        ShapeTextRule.Formula =>
            "a mathematical formula drawn as one line of text",
        ShapeTextRule.BodyRectangle =>
            "the text rectangle (a:rect) cannot be evaluated or lies out of reach of any page; the whole box of "
            + "the shape is used",
        ShapeTextRule.TextEffects =>
            "the 3-D of the text, a warp that leads vertical text along a path or that is not known, or a blur, a fill "
            + "overlay, a preset shadow or an a:effectDag of a run is not applied",
        ShapeTextRule.ManyLetters =>
            string.Create(
                CultureInfo.InvariantCulture,
                $"more than {ShapeTextLayout.MostLetters:#,0} letters, or a text that brings the letters of the workbook to more than {PictureEdits.MostLooks:#,0} looks on all pages together, ")
            + "drawn in their plain colour and without a warp; the shadow and the reflection of the shape leave them out",
        ShapeTextRule.LayoutProperty =>
            "@numCol, @compatLnSpc, @fontAlgn or a paragraph's @rtl, @eaLnBrk or @hangingPunct not applied; the "
            + "text is laid out as if it were absent",
        ShapeTextRule.RunPaint =>
            "a run's picture fill, highlight or underline style is not drawn, or its hyperlink is drawn as plain "
            + "text; the run is drawn in its plain colour",
        ShapeTextRule.RunTypography =>
            "a run's @cap, @spc, @normalizeH or a:rtl not applied",
        ShapeTextRule.Justified => "@algn just or dist drawn left",
        ShapeTextRule.Bullet =>
            "a bullet's own font, colour or size not applied; it is drawn like the paragraph's first run",
        ShapeTextRule.BulletUnnumbered =>
            "an a:buAutoNum scheme or number that is not known; no number drawn",
        ShapeTextRule.Ellipsis => "the lines that do not fit under @vertOverflow=\"ellipsis\" left out with no ellipsis behind the "
            + "last one",
        ShapeTextRule.TurnedClip =>
            "letters that reach over the edge of a turned body not cut, because clipRect is axis-aligned",
        ShapeTextRule.Uncounted =>
            "in the font that the file names, the text may be lower or narrower; lines that do not fit into the "
            + "shape here are drawn, because Excel may have room for them",
        ShapeTextRule.Korean =>
            "a line ends between two syllables of Korean, where Excel ends it at a blank if the text states "
            + "Korean as its language",
        ShapeTextRule.VerticalScript =>
            "@vert drawn as vert; the script-specific arrangement is not implemented",
        ShapeTextRule.Stacked =>
            "a wordArtVert body drawn as one stack in its first run's font, whatever its height, paragraphs and "
            + "runs",
        ShapeTextRule.StackedUnderline =>
            "an underline drawn under each letter of a stacked text that a warp bends, where Excel draws one line along the "
            + "column",
        ShapeTextRule.Decoration => "an underline or strike style is drawn as a single line",
        _ => null,
    };

    /// <summary>The <c>F-LAY-textbox</c> <c>detail</c> of a body nothing approximated.</summary>
    internal const string RenderedDetail =
        "The text body is laid out with its insets, its wrapping, its alignment and line pitch, and its runs' "
        + "faces, sizes and colours, and nothing about it is approximated, reduced or unsupported.";

    /// <summary>
    /// The <c>F-LAY-textbox</c> <c>detail</c> of a frame whose bodies the walk never reached — every
    /// shape holding one is in a group member or a group this module does not draw.
    /// </summary>
    internal const string UnreachedDetail =
        "No text of this frame is laid out, because the shape that holds it is not drawn; that shape's or its "
        + "group's own entry says why.";
}
