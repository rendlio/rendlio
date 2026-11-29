namespace Rendlio.Ir;

/// <summary>
/// Which style attribute a font's face does not carry and both FS-07 back-ends therefore
/// synthesise when they draw it (FS-06 §1, §14).
/// </summary>
/// <remarks>
/// <para>
/// A resolution that matched a family but not its exact face draws the nearest available one and
/// makes up the difference (FS-06 §1's style matching). The flag is a property of the resolved
/// font and therefore of the IR font id, because FS-06 §1 makes it part of what gives a face its
/// id: one id per <em>way a face is drawn</em> — used family, weight, slant, digest and these
/// flags — so a bold request over a Regular-only family does not share an id with the regular
/// request that reached the same face. Every run of one id is then synthesised identically, and
/// neither back-end has to read anything per run to know it.
/// </para>
/// <para>
/// <b>It is not in the IR.</b> FS-08 §2 rule 4 freezes the §3 type set at 1.0, and a synthetic
/// flag is not needed there: the PDF side receives it beside the subset bytes on FS-06 §11.6's
/// per-font handoff, and the raster side beside the face bytes on FS-07 §11's face lookup. Both
/// seams already carry per-font facts that the display list deliberately does not.
/// </para>
/// </remarks>
[Flags]
public enum SyntheticStyle
{
    /// <summary>The face is the one that was asked for; nothing is synthesised.</summary>
    None = 0,

    /// <summary>
    /// Bold was asked for and the face is not bold, so its outlines are emboldened
    /// (FS-06 §14.1).
    /// </summary>
    Bold = 1,

    /// <summary>
    /// Italic was asked for and the face is not italic, so its outlines are sheared
    /// (FS-06 §14.2).
    /// </summary>
    Oblique = 2,
}

/// <summary>
/// The two synthetic-style constants both FS-07 back-ends share: the emboldening stroke width as
/// a fraction of the em, and the oblique shear (FS-06 §14).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it lives here.</b> The home has to sit below both stage-7 projects, because FS-00 §4
/// makes <c>Rendlio.Render.Pdf</c> and <c>Rendlio.Render.Png</c> siblings that must not reference
/// each other, and <c>Rendlio.Text</c> — the other library below both — references
/// <c>Rendlio.Ooxml</c> and <c>Rendlio.Model</c>, so siting it there would put stages 1 and 2 into
/// an emitter's closure and break FS-00 §3 R1. That is FS-07 §4's argument for
/// <c>GlyphPlacement</c> and <see cref="EmitterStrokeState"/>'s for the stroke state, reached a
/// third time and settled the same way; their note for review applies unchanged:
/// <c>Rendlio.Ir</c> is a family-shared contract (FS-00 §14), but a non-serialized static helper
/// is outside the FS-08 §2 rule 4 freeze, which covers the §3 type set, the §3.1 op table and the
/// §6 canonical form. If that reading is wrong the answer is an IR change-control RFC, not a
/// refactor.
/// </para>
/// <para>
/// <b>Both numbers are provisional and both are FS-06 OPEN-20's.</b> FS-06 §14 states them as the
/// documented fallback until the rig measures what Excel does, and they are here — one place —
/// so that OPEN-20 has one place to move them. Nothing else in the tree may spell either number.
/// </para>
/// </remarks>
public static class SyntheticStyleGeometry
{
    /// <summary>
    /// The emboldening stroke width as a fraction of the em: FS-06 §14.1's <c>1/32</c>.
    /// </summary>
    /// <remarks>
    /// The fill is kept and a stroke of this width is laid over it, centred on the outline, so the
    /// glyph grows by half of it on each side. Provisional under FS-06 OPEN-20 — this is the
    /// documented fallback, not a reading of Excel's GDI emboldening.
    /// </remarks>
    public const double BoldStrokeEmFraction = 1.0 / 32.0;

    /// <summary>The end cap both back-ends lay the emboldening stroke down with.</summary>
    /// <remarks>
    /// PDF operand <c>1 J</c> (FS-07 §4); raster <c>SKStrokeCap.Round</c> (FS-07 §11) — the same
    /// two-way mapping every <c>strokePath</c> uses, so this is a value out of FS-08 §3.1's set
    /// rather than a fourth cap. Round because the stroke is a pen run round a closed glyph
    /// contour: it has no free end a butt cap could square off except where a contour's own
    /// segments meet, and there the rounding is what keeps a serif from growing a corner the type
    /// designer did not draw.
    /// </remarks>
    public const IrLineCap BoldStrokeCap = IrLineCap.Round;

    /// <summary>The join both back-ends lay the emboldening stroke down with.</summary>
    /// <remarks>
    /// PDF operand <c>1 j</c> (FS-07 §4); raster <c>SKStrokeJoin.Round</c> (FS-07 §11). Round
    /// rather than <see cref="EmitterStrokeState.MiterLimit"/>'s miter because a glyph outline is
    /// full of acute interior corners, and a mitered stroke on one throws a spike out to the miter
    /// limit — ten times the stroke width, which at this width is a third of the em. That is not an
    /// emboldening; it is a defect that would appear on some letters of some faces and not others.
    /// </remarks>
    public const IrLineJoin BoldStrokeJoin = IrLineJoin.Round;

    /// <summary>The oblique lean in degrees: FS-06 §14.2's 12°.</summary>
    /// <remarks>
    /// Stated for readers, and never computed with — <see cref="ObliqueShear"/> is the number the
    /// back-ends apply. Provisional under FS-06 OPEN-20.
    /// </remarks>
    public const double ObliqueDegrees = 12.0;

    /// <summary>
    /// The oblique shear: <c>tan(12°)</c>, as the nearest binary64 to it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A literal rather than <c>Math.Tan(12 × π / 180)</c>, and that is the determinism rule
    /// rather than a micro-optimisation.</b> .NET's transcendental functions are the host's — the
    /// C runtime's on Windows, the platform libm's on Unix — and neither the BCL nor IEEE 754
    /// requires them to be correctly rounded, so the two may part in the last place. One ulp here
    /// is a glyph whose sheared outline differs between win-x64 and linux-x64, which FS-00 §3 R4
    /// forbids and FS-07 §8's cross-platform compare is what would catch it. Written out, the
    /// shear is the same bits everywhere.
    /// </para>
    /// <para>
    /// The value is <c>0.212556561670022125259591660570…</c>, computed to 60 significant digits
    /// from the Taylor series of sine and cosine rather than from any host's libm, and rounded to
    /// nearest. <c>SyntheticStyleGeometryTests</c> holds it to that decimal expansion.
    /// </para>
    /// </remarks>
    public const double ObliqueShear = 0.21255656167002213;

    /// <summary>
    /// The emboldening stroke width for a run, in points: FS-06 §14.1 over the run's em size.
    /// </summary>
    /// <param name="sizePt">The run's <c>sizePt</c>.</param>
    /// <returns>The stroke width in points.</returns>
    /// <remarks>
    /// One multiplication, and it is a method rather than each back-end's own product for the
    /// reason <c>GlyphPlacement.Resolve</c> is: the two agree only while they share one
    /// implementation.
    /// </remarks>
    public static double BoldStrokeWidthPt(double sizePt) => sizePt * BoldStrokeEmFraction;
}
