namespace Rendlio.Playground.Samples;

/// <summary>
/// The two invocation shapes this generator produces — rows C1 and C3 of
/// <c>apps/cli-conformance/CONFORMANCE.md</c> §1, "the only invocation shapes the worker ever
/// produces".
/// </summary>
/// <remarks>
/// <para><b>Copied from <c>apps/cli-conformance/Rendlio.CliConformance.Tests/Invocations.cs</c>,
/// deliberately, and it must stay a copy.</b> The point of this tool is that the gallery is
/// produced by the same CLI, invoked the same way, as a real playground job — so the vectors are
/// the conformance matrix's, verbatim. A ProjectReference into the conformance suite would make
/// this tool depend on a test project, and one into the worker would drag the worker's whole
/// package graph in; both would cost more than the twenty lines below. <c>SourceParityTests</c> in
/// this lane's suite holds the copy to the original by reading that file, so the two cannot drift
/// in silence — and holds the generator to calling it, which is the half a comparison of two copies
/// cannot see.</para>
/// <para>C2 (<c>--format pdfa</c>) and C4 (<c>diagnose</c>) are not here because the gallery uses
/// neither: §3.3 serves a PDF, a report and thumbnails. A shape this tool does not produce is a
/// shape it must not carry.</para>
/// </remarks>
internal static class Invocations
{
    /// <summary>
    /// The FS-10 §1 product segment every shape carries: the grammar is
    /// <c>rendlio sheets &lt;command&gt;</c>, and the segment is "required in the documented
    /// grammar" — one grammar for the dotnet tool, the archives and the container alike.
    /// </summary>
    internal const string ProductSegment = "sheets";

    /// <summary>C1 — every convert job (FS-16 §5 step 3).</summary>
    /// <param name="input">The workbook.</param>
    /// <param name="output">The document output path.</param>
    /// <param name="report">The report path.</param>
    /// <returns>The argument vector.</returns>
    internal static string[] C1(string input, string output, string report) =>
        [
            ProductSegment, "convert", input, "-o", output,
            "--deterministic",
            "--timeout", "60",
            "--max-memory", "3072",
            "--report", report,
        ];

    /// <summary>
    /// The ceiling FS-16 §5 step 5 puts on a thumbnail run: at most the first three pages.
    /// </summary>
    internal const int ThumbnailPageLimit = 3;

    /// <summary>C3 — thumbnails after a successful convert (FS-16 §5 step 5).</summary>
    /// <param name="input">The workbook.</param>
    /// <param name="thumbnailDirectory">The output directory.</param>
    /// <param name="pages">The <c>--pages</c> selection, from <see cref="ThumbnailPages"/>.</param>
    /// <returns>The argument vector.</returns>
    internal static string[] C3(string input, string thumbnailDirectory, string pages) =>
        [
            ProductSegment, "convert", input, "-o", thumbnailDirectory,
            "--format", "png",
            "--dpi", "96",
            "--pages", pages,
            "--png-pattern", "thumb-{page}.png",
        ];

    /// <summary>
    /// C3's <c>--pages</c> selection for a document of <paramref name="pageCount"/> pages: the
    /// first <see cref="ThumbnailPageLimit"/> pages, or every page when there are fewer.
    /// </summary>
    /// <remarks>
    /// The other half of the copy, and it must stay one for the same reason the vector must: FS-10
    /// OPEN-10's shipped fallback refuses a selection naming a page the document has not got, so
    /// the clamp is part of how a C3 caller invokes the CLI rather than a convenience of this tool.
    /// Measured, on the gallery's own one-page <c>timesheet-wide.xlsx</c>: a literal <c>1-3</c>
    /// exits 3 and writes nothing.
    /// </remarks>
    /// <param name="pageCount">The document's page count, from the C1 report.</param>
    /// <returns>The selection, e.g. <c>1-2</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageCount"/> is below 1.</exception>
    internal static string ThumbnailPages(int pageCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageCount, 1);

        return string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"1-{Math.Min(ThumbnailPageLimit, pageCount)}");
    }
}
