namespace Rendlio.Ir;

/// <summary>
/// The stroke constants both FS-07 back-ends share: miter limit 10, dash phase 0, and the cap and
/// join the <c>line</c> op draws with.
/// </summary>
/// <remarks>
/// <para>
/// FS-07 §4 fixes the PDF stroke operators' invariant part at <c>[d…] 0 d … 10 M</c>; FS-07 §11
/// fixes the raster paint's at <c>StrokeMiter = 10</c> and
/// <c>SKPathEffect.CreateDash(dash, 0)</c>, and states the binding between them: the raster
/// "constants must equal §4's PDF stroke state". Written twice, that is prose an emitter can drift
/// out of silently — the two back-ends would still compile, still pass their own suites, and
/// disagree by one pixel wherever a miter is cut back. So it is written once, and each back-end
/// spells it in its own vocabulary from these values.
/// </para>
/// <para>
/// <b>Why it lives here.</b> The home has to sit below both stage-7 projects, because FS-00 §4
/// makes <c>Rendlio.Render.Pdf</c> and <c>Rendlio.Render.Png</c> siblings that must not reference
/// each other, and <c>Rendlio.Text</c> — the other library below both — references
/// <c>Rendlio.Ooxml</c> and <c>Rendlio.Model</c>, so siting it there would put stages 1 and 2 into
/// an emitter's closure and break FS-00 §3 R1. That is FS-07 §4's own argument for
/// <c>GlyphPlacement</c>, reached again here for the same reason and settled the same way, and its
/// note for review applies unchanged: <c>Rendlio.Ir</c> is a family-shared contract (FS-00 §14),
/// but a non-serialized static helper is outside the FS-08 §2 rule 4 freeze, which covers the §3
/// type set, the §3.1 op table and the §6 canonical form. If that reading is wrong the answer is
/// an IR change-control RFC, not a refactor.
/// </para>
/// <para>
/// <b>The cap and join here are the <c>line</c> op's, not every stroke's.</b> FS-07 OPEN-5 asked
/// whether the two back-ends honour FS-08 §3.1's three caps and three joins or narrow them to
/// butt and miter, and it resolved to honouring all six: a <c>strokePath</c> is drawn with the
/// <see cref="IrStrokePathOp.Cap"/> and <see cref="IrStrokePathOp.Join"/> it carries, so neither
/// back-end reads <see cref="LineOpCap"/> or <see cref="LineOpJoin"/> for one. What still needs a
/// constant is <c>line</c>: FS-08 §3.1 gives that op no <c>cap</c> and no <c>join</c>, so the
/// values below are what §4's "same paint state" and §11's "same stroke paint rules" resolve to
/// for it — FS-08 §3.1's own <c>strokePath</c> defaults, which is what makes them the neutral
/// choice rather than a preference. <see cref="MiterLimit"/> and <see cref="DashPhase"/> are
/// unconditional: they apply to every stroke of both ops, because FS-08 §3.1 puts neither on any
/// op for a producer to vary.
/// </para>
/// </remarks>
public static class EmitterStrokeState
{
    /// <summary>The end cap both back-ends draw a <c>line</c> op with.</summary>
    /// <remarks>
    /// PDF operand <c>0 J</c> (FS-07 §4); raster <c>SKStrokeCap.Butt</c> (FS-07 §11). It is
    /// FS-08 §3.1's <c>strokePath</c> default reached for the op that carries no cap of its own —
    /// a <c>strokePath</c> takes <see cref="IrStrokePathOp.Cap"/> and never this.
    /// </remarks>
    public const IrLineCap LineOpCap = IrLineCap.Butt;

    /// <summary>The join both back-ends draw a <c>line</c> op with.</summary>
    /// <remarks>
    /// PDF operand <c>0 j</c> (FS-07 §4); raster <c>SKStrokeJoin.Miter</c> (FS-07 §11). A single
    /// segment has no interior vertex to join, so the value is unobservable on a well-formed
    /// <c>line</c> and is set anyway: the paint is shared across the page's ops, and leaving a
    /// previous <c>strokePath</c>'s join standing would make a <c>line</c>'s paint depend on what
    /// preceded it. FS-08 §3.1's <c>strokePath</c> default, for the reason
    /// <see cref="LineOpCap"/> gives.
    /// </remarks>
    public const IrLineJoin LineOpJoin = IrLineJoin.Miter;

    /// <summary>
    /// The miter limit both back-ends draw with: the ratio at which a miter is cut back to a bevel.
    /// </summary>
    /// <remarks>
    /// PDF operand <c>10 M</c> (FS-07 §4); raster <c>SKPaint.StrokeMiter</c> (FS-07 §11). Fixed for
    /// both ops and both back-ends, because FS-08 §3.1 puts no miter limit on either op — unlike
    /// <c>cap</c> and <c>join</c>, which OPEN-5 resolved to reading from the op. A ratio rather
    /// than a length, and a <see langword="double"/> because that is this assembly's numeric type
    /// (FS-00 §6); the raster back-end narrows it to the <see langword="float"/> Skia takes at its
    /// own boundary, which is exact for this value.
    /// </remarks>
    public const double MiterLimit = 10.0;

    /// <summary>The dash phase both back-ends draw with: no offset into the pattern.</summary>
    /// <remarks>
    /// The <c>0</c> of PDF's <c>[d…] 0 d</c> (FS-07 §4) and of
    /// <c>SKPathEffect.CreateDash(dash, 0)</c> (FS-07 §11). FS-08 §3.1's <c>dash</c> carries the
    /// on/off lengths and no phase, so there is nothing on either op for this to come from — it is
    /// a constant of the mapping, not a defaulted field.
    /// </remarks>
    public const double DashPhase = 0.0;
}
