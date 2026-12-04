using Rendlio.Report;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §6's report half for the raster back-end: the <c>F-PDF-images</c> occurrences and W7005,
/// from the tallies one document's rasterisation kept.
/// </summary>
/// <remarks>
/// <para>
/// <b>Here rather than inside the rasteriser, for FS-07 §1's reason.</b> §1 freezes the emitter
/// seam as "IR in, bytes out" and nothing on it reaches a <c>ReportBuilder</c>; §10's raster seam
/// hands back a surface and owes the same. So the rasteriser records what it decided into the
/// <see cref="PngImageTable"/> it was handed, the driver of the rasterisation calls this once the
/// document is finished, and the feature id and the warning code appear in exactly one place. The
/// pairing is <c>PdfSizeBudget.Record</c>'s and <c>PdfNotdefPlaceholders.Record</c>'s, whose own
/// remarks describe it from the PDF side.
/// </para>
/// <para>
/// <b>Both statuses are raised, and §6 is why neither is the other.</b> An image drawn as §11's row
/// describes is FS-09 §3's <c>rendered</c> — "faithful per the FS rule for this feature" — and an
/// image not drawn is <c>unsupported</c>, "present in the file, not rendered; the space it would
/// occupy follows the FS rule", which for this row means the space is left exactly as the ops
/// beneath it painted it. FS-09 §4 makes the second one exit 2 and FS-09 §6 drops the first from a
/// convert-mode report, so a document whose every image drew says nothing and a document that lost
/// one says which.
/// </para>
/// </remarks>
public static class PngImageReport
{
    /// <summary>
    /// The one detail every <c>unsupported</c> occurrence carries: what happened, and where the
    /// per-image cause is.
    /// </summary>
    /// <remarks>
    /// One sentence for all of them, because <see cref="ReportBuilder.Add"/> keeps the first
    /// non-null detail per (id, status) pair and FS-09 §6 forbids varying the wording per
    /// occurrence — "vary the location instead", which this does. The cause is W7005's to name, per
    /// image, which is also why the detail does not try to.
    /// </remarks>
    internal const string NotDrawnDetail =
        "An image the display list draws was not drawn, and the space it covers is left as the ops "
        + "beneath it painted it (FS-07 §6). W7005 names the image and the reason.";

    /// <summary>
    /// Applies FS-07 §6's report half to one document's rasterisation: one <c>F-PDF-images</c>
    /// occurrence per <c>image</c> op played, and W7005 once per image-and-reason that was not
    /// drawn.
    /// </summary>
    /// <param name="images">
    /// The seam every page of the document was rasterised through, after the last page. A table
    /// whose <see cref="PngImageTable.Outcomes"/> is empty — the usual case, since most documents
    /// carry no images — produces nothing at all.
    /// </param>
    /// <param name="report">
    /// The run's accumulator. Its message table must know W7005 — compose
    /// <see cref="PngWarnings.Messages"/> in.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="images"/> or <paramref name="report"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="report"/>'s message table has no template for W7005. A host defect and not
    /// a document one: the table is composed once per run and every FS module registers its own
    /// rows (FS-00 §8).
    /// </exception>
    /// <remarks>
    /// <b>The warnings are deduplicated and the occurrences are not.</b> FS-09 §6 aggregates
    /// feature occurrences itself — the count rises and the location is appended — so one entry per
    /// op is what makes the count the number of times the document asked for that picture. A
    /// warning list is not aggregated, so the same image missing from all four pages of a document
    /// would be four identical sentences; one per <c>(imageId, reason)</c> pair is the same
    /// information, and the pair is what the operator can act on.
    /// </remarks>
    public static void Record(PngImageTable images, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(report);

        var warned = new HashSet<(int ImageId, PngImageFallback Fallback)>();

        foreach (PngImageOutcome outcome in images.Outcomes)
        {
            ReportLocation location = LocationOf(outcome.ImageId);

            if (outcome.Fallback is not { } fallback)
            {
                report.Add(Features.F_PDF_Images, FeatureStatus.Rendered, location);
                continue;
            }

            report.Add(Features.F_PDF_Images, FeatureStatus.Unsupported, location, NotDrawnDetail);

            if (warned.Add((outcome.ImageId, fallback)))
            {
                report.Warn(
                    PngWarnings.ImageNotDrawn,
                    WarningSeverity.Warn,
                    [outcome.ImageId, PngWarnings.ImageNotDrawnReasons(fallback)],
                    location);
            }
        }
    }

    /// <summary>Where an image finding is, in the only terms the IR gives.</summary>
    /// <param name="imageId">The op's <c>imageId</c>.</param>
    /// <returns>An <c>objectId</c> location naming the display list's own resource slot.</returns>
    /// <remarks>
    /// FS-08 §2 rule 1 keeps the IR free of workbook identity, so there is no sheet and no cell to
    /// name here — the display list knows the picture and not the drawing it came from. FS-09 §2
    /// requires a location to carry at least one non-null component, and FS-01 OPEN-12's reading of
    /// the model is that an <c>objectId</c> names the part a part-level finding is about; applied to
    /// a display-list resource that is its own slot. The precedent is <c>PdfSizeBudget</c>'s
    /// <c>objectId</c> of <c>pdf</c> for a finding about a whole artefact — an output rather than an
    /// input part, and the same reading.
    /// </remarks>
    private static ReportLocation LocationOf(int imageId) => ReportLocation.ForObject(
        sheet: null,
        FormattableString.Invariant($"images[{imageId}]"));
}
