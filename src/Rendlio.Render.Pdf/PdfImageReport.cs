using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Render.Pdf;

/// <summary>
/// FS-07 §6's report half: one <c>F-PDF-images</c> occurrence per <c>images[]</c> entry the emitter
/// decided about, W7003 for each that lost a sample on the way in, and W7006 for each that FS-07
/// §6's table could not reach.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it is recorded beside the seam rather than inside it.</b> FS-07 §1 freezes
/// <see cref="IPdfEmitter"/> as IR in, bytes out, and ADR-001 requires a second implementation of it
/// to be writable against nothing above stage 6 — so nothing on that interface reaches a
/// <see cref="ReportBuilder"/>. The emitter therefore decides at the moment of decision
/// (<see cref="PdfImageXObject.For"/>, inside <c>RegisterImage</c>), keeps the outcome, and whoever
/// drove the playback records it. That is exactly <see cref="PdfSizeBudget"/>'s and
/// <see cref="PdfNotdefPlaceholders"/>' shape, and FS-07 OPEN-7 named this split as the reason the
/// M1 fallback could not raise its own entry.
/// </para>
/// <para>
/// <b>One occurrence per <c>images[]</c> entry, not per <c>image</c> op.</b> §6's table is about
/// payloads and an XObject is written once however many pages draw it, so a picture placed on four
/// pages is one decision and one occurrence. The count in the report is therefore the number of
/// distinct images the document declared, which is also what makes it truthful: FS-07 §6 says
/// <c>RegisterImage</c> is called for every entry so the count is not a function of how the pages
/// happened to use them.
/// </para>
/// <para>
/// <b>The <c>unsupported</c> detail is one sentence and the cause rides in W7006.</b>
/// <see cref="ReportBuilder.Add"/> keeps the first non-null detail per (id, status) and says so:
/// "a stage must not vary the wording per occurrence — vary the location instead". So the detail
/// names the rule, the location names the entry (<c>images[n]</c>, the IR's own spelling and
/// <c>IrValidator</c>'s), and the per-image cause is W7006's second hole, whose phrases are
/// <see cref="PdfWarnings.ImageNotDrawnReasons"/>' and not a call site's (FS-09 §6).
/// </para>
/// </remarks>
public static class PdfImageReport
{
    /// <summary>
    /// The one detail every <c>unsupported</c> occurrence carries: what happened to the image and
    /// under which rule.
    /// </summary>
    private const string NotDrawnDetail =
        "An image was not drawn: FS-07 §6's table has no row this build can apply to its payload, "
        + "so the space it would have covered is left as the ops beneath it painted it. W7006 names "
        + "the image and the cause.";

    /// <summary>
    /// Applies FS-07 §6's report half to one emitted document: an occurrence per decision, W7003
    /// per transcode and W7006 per image that was not drawn.
    /// </summary>
    /// <param name="outcomes">
    /// What the emission decided, one entry per <c>RegisterImage</c> call in <c>images[]</c> order —
    /// <c>PdfSharpEmitter.ImageOutcomes</c> after <see cref="IPdfEmitter.EndDoc"/>. Empty for a
    /// document that declares no image, which is every document until a producer emits one.
    /// </param>
    /// <param name="report">
    /// The run's accumulator. Its message table must know W7003 and W7006 — compose
    /// <see cref="PdfWarnings.Messages"/> in.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="outcomes"/> or <paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An outcome carries a <see cref="PdfImageFallback"/> outside the declared members, so no
    /// W7006 phrase is published for it (<see cref="PdfWarnings.ImageNotDrawnReasons"/>).
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="report"/>'s message table has no template for a code this raises. A host
    /// defect, not a document one: the table is composed once per run and every FS module registers
    /// its own range (FS-00 §8).
    /// </exception>
    public static void Record(IReadOnlyList<PdfImageOutcome> outcomes, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(outcomes);
        ArgumentNullException.ThrowIfNull(report);

        foreach (PdfImageOutcome outcome in outcomes)
        {
            ReportLocation location = LocationFor(outcome.ImageId);

            if (!outcome.Drawn)
            {
                report.Warn(
                    PdfWarnings.ImageNotDrawn,
                    WarningSeverity.Warn,
                    [outcome.ImageId, PdfWarnings.ImageNotDrawnReasons(outcome.Fallback)],
                    location);

                // `unsupported` is FS-09 §3's "present in the file, not rendered", which is what
                // happened: the payload is in the workbook, the op that draws it was played, and
                // no ink reached the page. FS-00 §10 keeps that a report entry rather than a
                // refusal to emit, and FS-09's ladder turns it into exit 2.
                report.Add(Features.F_PDF_Images, FeatureStatus.Unsupported, location, NotDrawnDetail);
                continue;
            }

            if (outcome.TranscodedFrom is not null)
            {
                report.Warn(
                    PdfWarnings.ImageTranscoded,
                    WarningSeverity.Info,
                    [outcome.ImageId, outcome.TranscodedFrom, outcome.TranscodedTo],
                    location);
            }

            // `rendered` and not `approximated`, on both of §6's drawing routes and including the
            // transcoded one. FS-09 §3's `rendered` is "faithful per the FS rule for this feature",
            // and §6's table IS the rule: row 1 passes the bytes through, rows 3 and 4 put the
            // decoded samples in a FlateDecode stream, and a page drawn from either is the page the
            // display list asked for. W7003 states the reduction row 3 performs — the row calls it
            // `info` for that reason — and a reduction the FS itself specifies is not a deviation
            // from it.
            report.Add(Features.F_PDF_Images, FeatureStatus.Rendered, location);
        }
    }

    /// <summary>
    /// Where a finding about one <c>images[]</c> entry is: the entry itself, in the IR's own
    /// spelling.
    /// </summary>
    /// <param name="imageId">The <c>IrImage.Id</c>.</param>
    /// <returns>The location.</returns>
    /// <remarks>
    /// FS-09 §2 requires a location to have at least one non-null component and a display list
    /// carries neither a sheet nor a cell — FS-07 OPEN-7 is where that gap was first written down.
    /// What it does carry is the payload's own index, so this is FS-01 OPEN-12's reading of the
    /// location model (an <c>objectId</c> naming the part a part-level finding is about) applied to
    /// the IR's image table, spelled the way <c>IrValidator</c> spells the same path. Varying it
    /// per image is also what lets the aggregate's single detail stay one sentence —
    /// <see cref="ReportBuilder.Add"/>'s own instruction.
    /// </remarks>
    private static ReportLocation LocationFor(int imageId) => ReportLocation.ForObject(
        null,
        string.Create(CultureInfo.InvariantCulture, $"images[{imageId}]"));
}
