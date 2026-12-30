using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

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
        ? new TextOrientation(Normalised(rotation + HalfTurn), !flipH)
        : new TextOrientation(Normalised(rotation), flipH);

    /// <summary>This orientation applied after <paramref name="inner"/> — the outer level first in the chain.</summary>
    /// <param name="inner">The level inside this one.</param>
    /// <returns><c>this ∘ inner</c>.</returns>
    internal TextOrientation Then(TextOrientation inner) => new(
        Normalised(Angle + (Mirrored ? -inner.Angle : inner.Angle)),
        Mirrored != inner.Mirrored);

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
    /// <summary>§7.1: an <c>a:rect</c> that cannot be evaluated or lies out of reach; the whole box is used.</summary>
    BodyRectangle,

    /// <summary>
    /// §7 and FS-19's scope table: WordArt text effects — a warp, a run's effects, the body's 3-D —
    /// not applied.
    /// </summary>
    TextEffects,

    /// <summary>§7.2: a body or paragraph layout property this module does not lay out — OPEN-53.</summary>
    LayoutProperty,

    /// <summary>§7.2: <c>@algn</c> <c>just</c> or <c>dist</c>, drawn left.</summary>
    Justified,

    /// <summary>§7.3: a bullet character or number, drawn approximately.</summary>
    Bullet,

    /// <summary>§7.3: an <c>a:buAutoNum</c> this module does not number — OPEN-46.</summary>
    BulletUnnumbered,

    /// <summary>§7.4: <c>@vertOverflow="ellipsis"</c>, clipped with no ellipsis glyph.</summary>
    Ellipsis,

    /// <summary>§7.4: an overflow clip a turned body cannot be given, because <c>clipRect</c> is axis-aligned.</summary>
    TurnedClip,

    /// <summary>§7.5: <c>eaVert</c>, <c>mongolianVert</c> or <c>wordArtVertRtl</c>, drawn as <c>vert</c>.</summary>
    VerticalScript,

    /// <summary>§7.5: a <c>wordArtVert</c> stack whose runs differ — OPEN-47.</summary>
    StackedRichText,

    /// <summary>§7.3: an underline or strike style FS-06 §8 has no row for — OPEN-45.</summary>
    Decoration,

    /// <summary>§7.3: a run's paint other than §7.3's colour ladder — OPEN-52.</summary>
    RunPaint,

    /// <summary>
    /// §7.3: a run's capitals, letter spacing, height normalization, kerning threshold or
    /// right-to-left flag — OPEN-52.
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
/// how a run's own properties read, and which rules it fires — shared by a conversion and by a
/// diagnose, which grades a body without shaping it (FS-09 §5).
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything here reads the model and nothing else.</b> No face is resolved and nothing is
/// shaped, which is what lets <c>ShapeFramePainter.Grade</c> give a diagnose the same
/// <c>F-LAY-textbox</c> grade and the same W4209 rows a conversion gives. The one grade it cannot give
/// is §7.5's <c>unsupported</c> for a face with no outlines, which needs FS-06 §1's resolution; FS-09
/// §5 states that narrowing.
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
    /// applied to the parent element" — FS-19 OPEN-52's reading.
    /// </summary>
    /// <param name="properties">The run's properties, or <see langword="null"/>.</param>
    /// <returns>True for a run stating <c>a:noFill</c>.</returns>
    internal static bool DrawsNoInk(TextRunProperties? properties) =>
        string.Equals(properties?.NonSolidFill, "noFill", StringComparison.Ordinal);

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
    /// Whether a body's lines are laid out across its rect's height rather than its width: the rect
    /// as the text's own frame sees it is turned a quarter turn — FS-19 <b>OPEN-48</b>'s reading.
    /// </summary>
    /// <param name="netAngle">The text's net turn on the page (<see cref="NetAngle"/>).</param>
    /// <param name="chain">The turn the frame chain gives the body rect itself.</param>
    /// <returns>
    /// True when the two differ by an odd number of quarter turns, so the layout box is the body rect
    /// with its sides exchanged.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>One rule for the three ways §7.5 turns a body against its own rect.</b> The rect turns with
    /// the frame chain and the text turns by <see cref="NetAngle"/>, and the two part company in
    /// exactly three ways: <c>@vert</c>'s quarter turns, <c>a:bodyPr/@rot</c>, and <c>@upright</c>
    /// cancelling the chain's turn with the body's own. Wherever they differ by a quarter turn the
    /// lines are laid out along the rect's other side, so a vertical body's lines run down its
    /// height, a body turned 90° by its own <c>@rot</c> stays inside the box it is turned in, and an
    /// upright body in a shape turned 90° wraps across the box as it stands on the page rather than
    /// across the one it was drawn in. Where they agree — every shape whose body nothing turns apart
    /// from the shape — the rect is the rect, and the body turns with the box.
    /// </para>
    /// <para>
    /// A difference that is not a multiple of a quarter turn leaves no side of the rect level in the
    /// text's frame, and the rect is then taken as it stands; OPEN-48 states that arm too.
    /// </para>
    /// </remarks>
    internal static bool TurnsLayoutBox(long netAngle, TextOrientation chain) =>
        TextOrientation.Normalised(chain.Angle - netAngle) % TextOrientation.HalfTurn == TextOrientation.QuarterTurn;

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
    /// <b><c>@vert</c>'s quarter turns still apply beside it</b>, and that half is FS-19
    /// <b>OPEN-42</b>'s reading: <c>@vert</c> is not a transform but an arrangement of the text, and the
    /// standard states nothing for the two together.
    /// </para>
    /// </remarks>
    internal static long NetAngle(BodyProperties properties, TextOrientation chain) =>
        TextOrientation.Normalised(
            (properties.Upright == true ? 0L : chain.Angle + (properties.Rotation ?? 0))
            + VerticalTurn(VerticalOf(properties)));

    /// <summary>
    /// Whether §7.4's <c>clipRect</c> can be given to this body: it is not turned on the page, and its
    /// rect lands axis-aligned there with its own axes.
    /// </summary>
    /// <param name="netAngle">The body's net turn (<see cref="NetAngle"/>).</param>
    /// <param name="chain">The frame chain's orientation.</param>
    /// <returns>True when a clip on the body rect is a <c>clipRect</c> on the page.</returns>
    /// <remarks>
    /// <c>@vertOverflow</c> clips the body along its own block direction, and a <c>clipRect</c> is
    /// axis-aligned (FS-08 §3.1) — so the clip is exact only where the text is level and the frame
    /// chain turns its rect by a multiple of 180°, which leaves the rect's height on the page's
    /// height. Everywhere else §7.4's "a rotated body is <c>approximated</c> instead" applies.
    /// </remarks>
    internal static bool ClipsExactly(long netAngle, TextOrientation chain) =>
        netAngle == 0 && chain.Angle % TextOrientation.HalfTurn == 0;

    /// <summary>Whether the body asks §7.4 for a clip on either axis.</summary>
    /// <param name="properties">The body's properties.</param>
    /// <returns>True for <c>@vertOverflow</c> <c>clip</c> or <c>ellipsis</c>, or <c>@horzOverflow="clip"</c>.</returns>
    internal static bool AsksForClip(BodyProperties properties) =>
        properties.VerticalOverflow is TextOverflow.Clip or TextOverflow.Ellipsis
        || properties.HorizontalOverflow is TextOverflow.Clip;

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

    /// <summary>
    /// Every paragraph's bullet, numbered across the body — §7.3's "<c>a:buAutoNum</c>'s numbering
    /// restarts per body".
    /// </summary>
    /// <param name="body">The body.</param>
    /// <returns>One entry per paragraph: its bullet, or <see langword="null"/> where it draws none.</returns>
    /// <remarks>
    /// <para>
    /// <b>A bullet is drawn on a paragraph that draws text, and on no other</b> — a bullet beside
    /// nothing marks no item. <c>a:buNone</c>, an absent bullet and an <c>a:buChar</c> stating no
    /// <c>@char</c> draw nothing.
    /// </para>
    /// <para>
    /// <b>The counter is one per body</b>: the <em>k</em>-th numbered paragraph that draws text is
    /// numbered <c>@startAt + k</c>, an absent <c>@startAt</c> reading as 1 (the model's own remarks
    /// on <see cref="TextBullet.AutoNumber"/>). ECMA-376 §21.1.2.4.1 numbers by paragraph level as
    /// well — its own example numbers three paragraphs at levels 0, 1 and 0 as 1, 1, 2 — and the model
    /// reads no <c>a:pPr/@lvl</c>, so every paragraph counts here as one level: the standard's own
    /// sequence wherever a body's numbered paragraphs share a level, and FS-19 <b>OPEN-46</b>'s reading
    /// where they do not, which every bullet's <c>approximated</c> already reports.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<ParagraphBullet?> Bullets(TextBody body)
    {
        ArgumentNullException.ThrowIfNull(body);

        var bullets = new ParagraphBullet?[body.Paragraphs.Count];
        int numbered = 0;
        for (int at = 0; at < bullets.Length; at++)
        {
            TextParagraph paragraph = body.Paragraphs[at];
            if (!paragraph.Runs.Any(HasCharacters))
            {
                continue;
            }

            bullets[at] = paragraph.Properties?.Bullet switch
            {
                TextBullet.Character { Glyph: { Length: > 0 } glyph } => new ParagraphBullet(glyph),
                // Summed wide and held at int's top: a @startAt the reader admitted near it would
                // otherwise wrap negative, and past MaxNumber the answer is "no number" either way.
                TextBullet.AutoNumber number => new ParagraphBullet(
                    Numeral(number.Scheme, (int)Math.Min((long)(number.StartAt ?? 1) + numbered++, int.MaxValue))),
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
    /// <returns>The rules.</returns>
    internal static IEnumerable<ShapeTextRule> Rules(TextBody body, bool exactClip, ShapeColor? fontColour)
    {
        ArgumentNullException.ThrowIfNull(body);

        BodyProperties properties = body.Properties;
        IReadOnlyList<ParagraphBullet?> bullets = Bullets(body);
        double fontScale = FontScale(properties.Autofit);

        // FS-19's scope table: a warp other than textNoShape, and the body's 3-D, are WordArt text
        // effects §7 does not apply.
        if ((properties.Warp is { } warp && !string.Equals(warp, NoWarp, StringComparison.Ordinal))
            || properties.HasThreeD)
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

            if (bullets[at] is ParagraphBullet bullet)
            {
                yield return bullet.Text is null ? ShapeTextRule.BulletUnnumbered : ShapeTextRule.Bullet;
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

                if (runProperties?.HasEffects == true)
                {
                    yield return ShapeTextRule.TextEffects;
                }

                if (runProperties is not null && PaintsUnread(runProperties))
                {
                    yield return ShapeTextRule.RunPaint;
                }

                if (runProperties is not null && TypesetsUnread(runProperties, fontScale))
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

        if (properties.VerticalOverflow == TextOverflow.Ellipsis)
        {
            yield return ShapeTextRule.Ellipsis;
        }

        if (AsksForClip(properties) && !exactClip)
        {
            yield return ShapeTextRule.TurnedClip;
        }

        TextVertical vertical = VerticalOf(properties);
        if (vertical is TextVertical.EastAsianVertical
            or TextVertical.MongolianVertical
            or TextVertical.WordArtVerticalRightToLeft)
        {
            yield return ShapeTextRule.VerticalScript;
        }

        if (vertical == TextVertical.WordArtVertical && StacksRichText(body, fontColour))
        {
            yield return ShapeTextRule.StackedRichText;
        }
    }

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
        (run.NonSolidFill is not null && !DrawsNoInk(run))
        || run.HasOutline
        || run.HasHighlight
        || (run.HasUnderlineStyle && Underline(run.Underline, out _) != UnderlineKind.None)
        || run.HasHyperlink;

    /// <summary>
    /// Whether a run states typography this module does not set — FS-19 OPEN-52: <c>@cap</c>
    /// <c>small</c> or <c>all</c>, an <c>@spc</c> other than 0, <c>@normalizeH</c>, a <c>@kern</c>
    /// threshold above the run's own size, or <c>a:rtl</c>, which ECMA-376 §21.1.2.2.8 draws in the
    /// <c>a:cs</c> face with its neutral characters turned right to left.
    /// </summary>
    /// <param name="run">The run's properties.</param>
    /// <param name="fontScale">§7.4's <c>@fontScale</c>, so the threshold is compared with the size drawn.</param>
    /// <remarks>
    /// The threshold is "the minimum font size at which character kerning occurs" (ECMA-376
    /// §21.1.2.3.9), and FS-06 §6 step 5 kerns every run — the reading an omitted <c>@kern</c> takes —
    /// so a run below its own threshold is kerned where the file asks for none.
    /// </remarks>
    private static bool TypesetsUnread(TextRunProperties run, double fontScale) =>
        run.Capitals is "small" or "all"
        || (run.CharacterSpacing is { } spacing && spacing != 0)
        || run.NormalizeHeight == true
        || (run.KerningThreshold is { } kern && kern / HundredthsPerPoint > SizePt(run) * fontScale)
        || run.RightToLeft == true;

    /// <summary>
    /// Whether a <c>wordArtVert</c> body's runs state anything the one-font stack cannot carry —
    /// a face, a size, a colour, a shift or a decoration other than its first run's.
    /// </summary>
    /// <remarks>
    /// Compared on what each run <em>resolves</em> to under the markup's own defaults — an absent
    /// <c>@sz</c> is 1100, an absent face is the same absent face — so a run restating its
    /// neighbour's values is not rich text.
    /// </remarks>
    private static bool StacksRichText(TextBody body, ShapeColor? fontColour)
    {
        StackStyle? first = null;
        foreach (TextRun run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            if (!HasCharacters(run))
            {
                continue;
            }

            var style = StackStyle.Of(run.RunProperties, fontColour);
            if (first is null)
            {
                first = style;
                continue;
            }

            if (style != first)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What one stacked run resolves to, for <see cref="StacksRichText"/>.</summary>
    private sealed record StackStyle(
        string? Typeface,
        bool Bold,
        bool Italic,
        double SizePt,
        uint Rgba,
        bool NoInk,
        int Shift,
        UnderlineKind Underline,
        bool Strike)
    {
        internal static StackStyle Of(TextRunProperties? properties, ShapeColor? fontColour) => new(
            properties?.Typeface,
            properties?.Bold ?? false,
            properties?.Italic ?? false,
            ShapeTextRules.SizePt(properties),
            (ShapeTextRules.Colour(properties, fontColour)?.Color ?? Model.Rgba.Black).Value,
            ShapeTextRules.DrawsNoInk(properties),
            Math.Sign(properties?.Baseline ?? 0),
            ShapeTextRules.Underline(properties?.Underline, out _),
            ShapeTextRules.Strike(properties?.Strike, out _));
    }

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
        ShapeTextRule.BodyRectangle =>
            "§7.1: the shape's text rectangle (a:rect) cannot be evaluated or lies out of reach of any page, "
            + "so the text is laid out in the whole box of the shape, which is the standard's default.",
        ShapeTextRule.TextEffects =>
            "§7: WordArt text effects — an a:prstTxWarp other than textNoShape, a run's a:effectLst "
            + "or a:effectDag, or the body's a:scene3d or a:sp3d — are not applied, so the text is drawn "
            + "flat, unwarped and without them; FS-19's scope table gives them §7's approximated.",
        ShapeTextRule.LayoutProperty =>
            "§7.2: the body or a paragraph asks for a layout this module does not do — @numCol "
            + "columns, @compatLnSpc's line spacing, a paragraph's @fontAlgn of t, ctr or b, its "
            + "right-to-left @rtl, an @eaLnBrk of 0 or an @hangingPunct of 1 — so the text is laid out "
            + "by §7.6's rules as if it were absent (OPEN-53).",
        ShapeTextRule.Justified =>
            "§7.2: a paragraph's @algn is just or dist, which is drawn left — the disposition FS-03 "
            + "§8.2 gives justify and distributed at M1, reached for the same reason.",
        ShapeTextRule.Bullet =>
            "§7.3: a:buChar or a:buAutoNum is drawn in the paragraph's first run's font at @marL + "
            + "@indent, with the first line's text after it; the bullet's own font, size and colour "
            + "elements, the paragraph's tab stops and its @lvl are not read, so an autonumber counts "
            + "the body's numbered paragraphs as one level (OPEN-46).",
        ShapeTextRule.BulletUnnumbered =>
            "§7.3: an a:buAutoNum's @type is outside the arabic, alphabetic and roman schemes this "
            + "module numbers, or its number is outside the scheme's range, so no number is drawn for "
            + "it (OPEN-46).",
        ShapeTextRule.Ellipsis =>
            "§7.4: @vertOverflow=\"ellipsis\" clips the body as clip does and draws no ellipsis glyph.",
        ShapeTextRule.TurnedClip =>
            "§7.4: the body is turned on the page and a clipRect is axis-aligned, so its "
            + "@vertOverflow or @horzOverflow clip is not applied and the text overflows the body rect.",
        ShapeTextRule.VerticalScript =>
            "§7.5: @vert is eaVert, mongolianVert or wordArtVertRtl, which is drawn as vert; the "
            + "script-specific arrangement each states is not implemented.",
        ShapeTextRule.StackedRichText =>
            "§7.5: a wordArtVert body is FS-06 §9's one-font stack, so it is drawn in its first run's "
            + "face, size, colour, shift and decoration, and runs that state other ones are not "
            + "applied (OPEN-47).",
        ShapeTextRule.Decoration =>
            "§7.3: an @u other than sng or dbl, or @strike=\"dblStrike\", is drawn as FS-06 §8's "
            + "single rule (OPEN-45).",
        ShapeTextRule.RunPaint =>
            "§7.3: a run states a paint this module does not draw — a gradient, picture, pattern or "
            + "group fill, an a:ln text outline, an a:highlight or an underline's own a:uLn or a:uFill — "
            + "or an a:hlinkClick, whose colour the standard leaves to the application, so the run is "
            + "drawn in §7.3's colour ladder alone (OPEN-52).",
        ShapeTextRule.RunTypography =>
            "§7.3: a run's @cap, @spc or @normalizeH, a @kern threshold above its size, or its "
            + "right-to-left a:rtl, is not applied, so its characters are drawn as stored, in the "
            + "a:latin face at its own spacing, with FS-06 §6's kerning and direction (OPEN-52).",
        ShapeTextRule.ColorTransform =>
            "§7.3: a run's colour carries a child transform FS-01 §6.7.2 gives no formula for, so the "
            + "colour is the one the remaining transforms produced.",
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
        ShapeTextRule.BodyRectangle =>
            "the text rectangle (a:rect) cannot be evaluated or lies out of reach of any page; the whole box of the shape is used (FS-19 §7.1)",
        ShapeTextRule.TextEffects =>
            "WordArt text effects (a:prstTxWarp, a run's a:effectLst or a:effectDag, 3-D) not applied; the text is drawn flat (FS-19 §7)",
        ShapeTextRule.LayoutProperty =>
            "@numCol, @compatLnSpc, @fontAlgn or a paragraph's @rtl, @eaLnBrk or @hangingPunct not applied; the text is laid out as if it were absent (FS-19 OPEN-53)",
        ShapeTextRule.RunPaint =>
            "a run's fill, text outline, highlight or underline style not drawn, or its hyperlink drawn as plain text; the run takes §7.3's colour ladder (FS-19 OPEN-52)",
        ShapeTextRule.RunTypography =>
            "a run's @cap, @spc, @normalizeH, @kern threshold or a:rtl not applied (FS-19 OPEN-52)",
        ShapeTextRule.Justified => "@algn just or dist drawn left (FS-19 §7.2)",
        ShapeTextRule.Bullet =>
            "a bullet drawn in the paragraph's first run's font at @marL + @indent; its own font, size, colour, tab stops and @lvl are not read (FS-19 §7.3, OPEN-46)",
        ShapeTextRule.BulletUnnumbered =>
            "an a:buAutoNum scheme or number this module does not write; no number drawn (FS-19 OPEN-46)",
        ShapeTextRule.Ellipsis => "@vertOverflow=\"ellipsis\" clipped with no ellipsis glyph (FS-19 §7.4)",
        ShapeTextRule.TurnedClip =>
            "the overflow clip of a turned body is not applied, because clipRect is axis-aligned (FS-19 §7.4)",
        ShapeTextRule.VerticalScript =>
            "@vert drawn as vert; the script-specific arrangement is not implemented (FS-19 §7.5)",
        ShapeTextRule.StackedRichText =>
            "a wordArtVert stack drawn in its first run's font; the other runs' properties are not applied (FS-19 OPEN-47)",
        ShapeTextRule.Decoration => "an underline or strike style drawn as FS-06 §8's single rule (FS-19 OPEN-45)",
        _ => null,
    };

    /// <summary>The <c>F-LAY-textbox</c> <c>detail</c> of a body nothing approximated.</summary>
    internal const string RenderedDetail =
        "§7: the text body is laid out by FS-19's own rules — its insets, its wrapping, its alignment "
        + "and line pitch, and its runs' faces, sizes and colours — inside the shape's body rect, and "
        + "nothing about it is approximated, reduced or unsupported.";

    /// <summary>
    /// The <c>F-LAY-textbox</c> <c>detail</c> of a frame whose bodies the walk never reached — every
    /// shape holding one is in a group member or a group this module does not draw.
    /// </summary>
    internal const string UnreachedDetail =
        "§7: no text body of this frame is laid out, because the shape that holds it is not drawn "
        + "(§9.1, §9.3); that shape's or its group's own occurrence says why.";
}
