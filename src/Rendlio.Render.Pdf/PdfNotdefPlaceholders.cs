using Rendlio.Report;

namespace Rendlio.Render.Pdf;

/// <summary>
/// FS-07 §7 row 5's report half: W7002 once per document that drew at least one missing glyph as a
/// placeholder outline instead of referencing <c>.notdef</c>, and W7004 once per document that had
/// to omit one instead (OPEN-19).
/// </summary>
/// <remarks>
/// <para>
/// <b>The rule, and what it is conditioned on.</b> ISO 19005-2 §6.2.11.8 forbids a PDF/A-2b document
/// from referencing <c>.notdef</c>, so under <see cref="PdfProfile.PdfA2b"/> the emitter draws gid
/// 0's outline as path ops. That is a deviation from the ordinary way a glyph reaches a page and
/// FS-00 §3 R2 makes it a report entry — but it is <em>not</em> a deviation from what the page
/// draws: FS-06 §6 step 7's gid-0 rule runs in both profiles and in both back-ends, and the outline
/// drawn here is the same <c>glyf</c> record the raster path fills, so the two back-ends draw one
/// geometry. W7002 is <c>info</c> for exactly that reason. Under <see cref="PdfProfile.Pdf17"/> gid
/// 0 is shown like any other glyph, nothing is substituted, and this code is not raised — the count
/// the emitter reports is zero and <see cref="Record"/> says nothing.
/// </para>
/// <para>
/// <b>W7004 is the case where that geometry does not exist</b>, and it is <c>warn</c> rather than
/// <c>info</c> because it costs the page ink: a CFF-flavoured subset carries its outlines as
/// charstrings, nothing in this tree decodes those (FS-07 OPEN-19, and OPEN-14 for the raster half),
/// and the alternatives — a scaler's outline, or a refusal — would respectively break row 5's one
/// claim or break FS-00 §10's. So the glyph is omitted, the clause is still honoured because no
/// reference is written, and the loss is stated as a warning and an <c>unsupported</c> occurrence.
/// </para>
/// <para>
/// <b>Why it is recorded beside the seam rather than inside it.</b> FS-07 §1 freezes
/// <see cref="IPdfEmitter"/>, and nothing on it reaches a <see cref="ReportBuilder"/>: the seam is
/// IR in, bytes out, and ADR-001 requires a second implementation of it to be writable against
/// nothing above stage 6. So the emitter counts — at the moment of decision, in
/// <c>PdfContentWriter</c>, where the substitution is made — and the count is recorded here, by
/// whoever drove the playback. The shape, and the reason for it, are <see cref="PdfSizeBudget"/>'s;
/// that clause measures the finished bytes and this one reads a tally the emission kept, and both
/// are FS-07 rules the seam has no room to carry.
/// </para>
/// <para>
/// <b>The count is of glyphs, not of runs or of cells.</b> W5004 is FS-06's per-cell warning about
/// the same characters and is raised upstream, at shaping time, where a cell still exists; by the
/// time a display list reaches this front there are no cells, only glyphs, and what this front can
/// count truthfully is how many of them it substituted. The two numbers are about the same
/// characters and are not the same number, which is why they are different codes on different
/// fronts.
/// </para>
/// </remarks>
public static class PdfNotdefPlaceholders
{
    /// <summary>
    /// The <c>objectId</c> the one occurrence carries: the emitted document, which is the only
    /// thing this front produces and the only thing the substitution is a property of.
    /// </summary>
    /// <remarks>
    /// FS-09 §2 requires a location to have at least one non-null component, and this finding has
    /// no sheet and no cell — the display list carries neither. The same reading of the location
    /// model as <see cref="PdfSizeBudget.OutputObjectId"/>, and the same value, because it is the
    /// same artefact.
    /// </remarks>
    internal const string OutputObjectId = PdfSizeBudget.OutputObjectId;

    /// <summary>
    /// The one detail the <c>unsupported</c> occurrence carries: why a placeholder was not drawn.
    /// </summary>
    /// <remarks>
    /// One sentence for every such glyph, because <see cref="ReportBuilder.Add"/> keeps the first
    /// non-null detail per (id, status) and the reason is the same one each time — the count is
    /// W7004's to state.
    /// </remarks>
    private const string NotdefOutlineDetail =
        "A missing glyph could not be drawn as a PDF/A-2b placeholder: the font's embedded subset "
        + "is CFF-flavoured and carries no glyf outline (FS-07 OPEN-19).";

    /// <summary>
    /// Applies FS-07 §7 row 5's report half to one emitted document: W7002 once when at least one
    /// missing glyph was drawn as a placeholder, W7004 once when at least one could not be, and
    /// nothing at all when neither happened.
    /// </summary>
    /// <param name="placeholders">
    /// How many glyphs the emission substituted — <c>PdfSharpEmitter.NotdefPlaceholders</c> after
    /// <see cref="IPdfEmitter.EndDoc"/>. Zero for every <see cref="PdfProfile.Pdf17"/> document and
    /// for every <see cref="PdfProfile.PdfA2b"/> one that drew no missing glyph.
    /// </param>
    /// <param name="outlinesUnavailable">
    /// How many glyphs the emission had to omit instead, their font's subset being CFF-flavoured —
    /// <c>PdfSharpEmitter.NotdefOutlinesUnavailable</c>, FS-07 OPEN-19. Disjoint from
    /// <paramref name="placeholders"/>; a document with two fonts can carry both.
    /// </param>
    /// <param name="report">
    /// The run's accumulator. Its message table must know W7002 and W7004 — compose
    /// <see cref="PdfWarnings.Messages"/> in.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Either count is negative.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="report"/>'s message table has no template for a code this raises. A host
    /// defect, not a document one: the table is composed once per run and every FS module registers
    /// its own range (FS-00 §8).
    /// </exception>
    public static void Record(int placeholders, int outlinesUnavailable, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentOutOfRangeException.ThrowIfNegative(placeholders);
        ArgumentOutOfRangeException.ThrowIfNegative(outlinesUnavailable);

        if (placeholders > 0)
        {
            // No location: the finding is the document's, and W7002's template names neither a
            // sheet nor a cell. PdfSizeBudget's pairing, for the same reason.
            report.Warn(
                PdfWarnings.NotdefSubstituted,
                WarningSeverity.Info,
                [placeholders],
                location: null);

            // `rendered` is FS-09 §3's "faithful per the FS rule for this feature", and that is
            // what happened: row 5's own text is that both back-ends draw one geometry for a
            // missing glyph, so the page a viewer opens is the page the display list asked for. The
            // feature is the profile — spec/features.yaml calls F-PDF-a2b "PDF/A-2b profile,
            // veraPDF-clean" — and this is one of its clauses being met, not deviated from.
            report.Add(
                Features.F_PDF_A2b,
                FeatureStatus.Rendered,
                ReportLocation.ForObject(null, OutputObjectId));
        }

        if (outlinesUnavailable > 0)
        {
            report.Warn(
                PdfWarnings.NotdefOutlineUnavailable,
                WarningSeverity.Warn,
                [outlinesUnavailable],
                location: null);

            // `unsupported` is FS-09 §3's "present in the file, not rendered", which is exactly
            // what happened to those glyphs: the profile's clause was honoured — no reference to
            // .notdef was written — and the ink row 5 promises in its place was not drawn, because
            // the only geometry that would have been the raster back-end's own is not in the
            // subset. FS-00 §10 keeps that a report entry rather than a refusal to emit, and
            // FS-09's ladder turns it into exit 2.
            report.Add(
                Features.F_PDF_A2b,
                FeatureStatus.Unsupported,
                ReportLocation.ForObject(null, OutputObjectId),
                NotdefOutlineDetail);
        }
    }
}
