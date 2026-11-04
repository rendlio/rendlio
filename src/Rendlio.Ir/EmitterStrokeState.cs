namespace Rendlio.Ir;

/// <summary>
/// The fixed stroke state both FS-07 back-ends paint with: butt caps, miter joins, miter limit 10
/// and dash phase 0.
/// </summary>
/// <remarks>
/// <para>
/// FS-07 §4 fixes the PDF stroke operators at <c>[d…] 0 d  0 J 0 j 10 M</c>; FS-07 §11's
/// <c>StrokePath</c> row fixes the raster paint at <c>SKStrokeCap.Butt</c>,
/// <c>SKStrokeJoin.Miter</c>, <c>StrokeMiter = 10</c> and <c>SKPathEffect.CreateDash(dash, 0)</c>,
/// and states the binding between them: the raster "constants must equal §4's PDF stroke state".
/// Written twice, that is prose an emitter can drift out of silently — the two back-ends would
/// still compile, still pass their own suites, and disagree by one pixel wherever a join lands. So
/// it is written once, and each back-end spells it in its own vocabulary from these values.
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
/// <b>This state is narrower than the IR, and the narrowing is reported.</b> FS-08 §3.1 admits
/// three caps and three joins and <c>Rendlio.Ir</c> ships all six, so a <c>strokePath</c> carrying
/// anything but the defaults below is drawn butt and miter. FS-07 §4 makes that a
/// <c>ReportBuilder</c> <c>approximated</c> entry raised at the moment of decision, one per
/// narrowed op, required of <em>both</em> back-ends — see <see cref="Narrows"/> for the predicate
/// and for what is still unallocated. Whether the narrowing survives at all is FS-07 OPEN-5
/// (RE-764); that it is reported while it stands is not open (FS-00 §10).
/// </para>
/// </remarks>
public static class EmitterStrokeState
{
    /// <summary>The end cap both back-ends draw, whatever <see cref="IrStrokePathOp.Cap"/> asked for.</summary>
    /// <remarks>PDF operand <c>0 J</c> (FS-07 §4); raster <c>SKStrokeCap.Butt</c> (FS-07 §11).</remarks>
    public const IrLineCap Cap = IrLineCap.Butt;

    /// <summary>The join both back-ends draw, whatever <see cref="IrStrokePathOp.Join"/> asked for.</summary>
    /// <remarks>PDF operand <c>0 j</c> (FS-07 §4); raster <c>SKStrokeJoin.Miter</c> (FS-07 §11).</remarks>
    public const IrLineJoin Join = IrLineJoin.Miter;

    /// <summary>
    /// The miter limit both back-ends draw with: the ratio at which a miter is cut back to a bevel.
    /// </summary>
    /// <remarks>
    /// PDF operand <c>10 M</c> (FS-07 §4); raster <c>SKPaint.StrokeMiter</c> (FS-07 §11). A ratio
    /// rather than a length, and a <see langword="double"/> because that is this assembly's numeric
    /// type (FS-00 §6); the raster back-end narrows it to the <see langword="float"/> Skia takes at
    /// its own boundary, which is exact for this value.
    /// </remarks>
    public const double MiterLimit = 10.0;

    /// <summary>The dash phase both back-ends draw with: no offset into the pattern.</summary>
    /// <remarks>
    /// The <c>0</c> of PDF's <c>[d…] 0 d</c> (FS-07 §4) and of
    /// <c>SKPathEffect.CreateDash(dash, 0)</c> (FS-07 §11). FS-08 §3.1's <c>dash</c> carries the
    /// on/off lengths and no phase, so there is nothing on the op for this to come from — it is a
    /// constant of the mapping, not a defaulted field.
    /// </remarks>
    public const double DashPhase = 0.0;

    /// <summary>
    /// Whether a <c>strokePath</c> op's cap and join survive this state — <see langword="true"/>
    /// when at least one of them is narrowed away and the occurrence therefore owes a report entry.
    /// </summary>
    /// <param name="cap">The cap the op carries (<see cref="IrStrokePathOp.Cap"/>).</param>
    /// <param name="join">The join the op carries (<see cref="IrStrokePathOp.Join"/>).</param>
    /// <returns><see langword="true"/> when the op asked for something this state does not draw.</returns>
    /// <remarks>
    /// <para>
    /// The predicate is here rather than in either back-end because FS-07 §4 requires both to reach
    /// the same verdict on the same op: "§11's raster state is this state, so the two agree on the
    /// report as they do on the pixels."
    /// </para>
    /// <para>
    /// <b>What this deliberately does not do.</b> It does not raise the entry. FS-07 §4 leaves two
    /// things about it unallocated — the feature row it attaches to, for which no id is registered,
    /// and its <c>W7xxx</c> code — and assigns both to the emitter child that raises it. A helper
    /// here that picked either would be allocating a registry row from a leaf library. What §4 does
    /// fix, and what the raising child inherits: the <c>detail</c> names the rule and never the
    /// requested value, because FS-09 §6 keeps the first detail recorded under a
    /// <c>(featureId, status)</c> key and aggregates the rest, so a detail naming <c>round</c>
    /// would be printed over a count that includes occurrences which asked for <c>square</c>.
    /// </para>
    /// <para>
    /// The <c>line</c> op is not a caller: FS-08 §3.1 gives it no cap and no join, so FS-07 §4's
    /// "same paint state" carries no narrowing for it to report.
    /// </para>
    /// </remarks>
    public static bool Narrows(IrLineCap cap, IrLineJoin join) => cap != Cap || join != Join;
}
