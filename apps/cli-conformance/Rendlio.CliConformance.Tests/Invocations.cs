namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The four invocation shapes of CONFORMANCE.md §1 — "the only invocation shapes the worker ever
/// produces". Written once here so every row executes the shape verbatim with paths substituted,
/// rather than each test spelling out a flag list that could drift from the table.
/// </summary>
internal static class Invocations
{
    /// <summary>
    /// The FS-10 §1 product segment every shape carries: the grammar is
    /// <c>rendlio sheets &lt;command&gt;</c>, and the segment is "required in the documented
    /// grammar" — one grammar for the dotnet tool, the archives and the container alike.
    /// </summary>
    /// <remarks>
    /// argv[0] is the binary and is never part of a vector here (the suite invokes it by path), so
    /// this is the first argument of every shape. Named rather than spelled four times because the
    /// four cells of CONFORMANCE.md §1 have to agree with each other as well as with the document,
    /// and a segment that drifted on one shape would be a usage error on exactly one row.
    /// </remarks>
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

    /// <summary>C2 — C1 plus <c>--format pdfa</c> (there is no <c>--pdfa</c> flag).</summary>
    /// <param name="input">The workbook.</param>
    /// <param name="output">The document output path.</param>
    /// <param name="report">The report path.</param>
    /// <returns>The argument vector.</returns>
    internal static string[] C2(string input, string output, string report) =>
        [.. C1(input, output, report), "--format", "pdfa"];

    /// <summary>
    /// C1 with a different <c>--timeout</c>, which is how row T9 is spelled ("C1 with
    /// <c>--timeout 1</c>"). Kept as a shape rather than a hand-edited vector so the row cannot
    /// drift from C1 in any other flag.
    /// </summary>
    /// <param name="input">The workbook.</param>
    /// <param name="output">The document output path.</param>
    /// <param name="report">The report path.</param>
    /// <param name="timeoutSeconds">The <c>--timeout</c> value.</param>
    /// <returns>The argument vector.</returns>
    internal static string[] C1WithTimeout(string input, string output, string report, int timeoutSeconds)
    {
        string[] arguments = C1(input, output, report);
        int index = Array.IndexOf(arguments, "--timeout");
        arguments[index + 1] = timeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return arguments;
    }

    /// <summary>
    /// The ceiling FS-16 §5 step 5 puts on a thumbnail run: at most the first three pages.
    /// </summary>
    internal const int ThumbnailPageLimit = 3;

    /// <summary>C3 — thumbnails after a successful convert (FS-16 §5 step 5).</summary>
    /// <param name="input">The workbook.</param>
    /// <param name="thumbnailDirectory">The output directory.</param>
    /// <param name="pages">
    /// The <c>--pages</c> selection, from <see cref="ThumbnailPages"/>. A value rather than the
    /// literal <c>1-3</c> CONFORMANCE.md §1 used to spell, because FS-10 OPEN-10's shipped fallback
    /// refuses a selection naming a page the document has not got — see that method.
    /// </param>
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
    /// <para><b>Clamped by the caller, because FS-10 OPEN-10 refuses the alternative.</b> That row's
    /// shipped fallback makes a selection naming a page the document has not got an exit 3 with no
    /// document written — measured, on a two-page workbook: <c>--pages '1-3' selects page 3, and
    /// this workbook paginates to 2 pages</c>. So a literal <c>1-3</c> produces no thumbnail at all
    /// for any document under three pages, which is most of them.</para>
    /// <para>The count comes from the C1 report's <c>pages.count</c>, which every C3 caller has
    /// already read: FS-16 §5 runs step 5 after the convert of step 3, and this is the one thing
    /// step 5 needs from it.</para>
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

    /// <summary>C4 — diagnose-only privacy jobs (FS-16 §3.4/§5).</summary>
    /// <param name="input">The workbook.</param>
    /// <param name="report">The report path.</param>
    /// <returns>The argument vector.</returns>
    internal static string[] C4(string input, string report) =>
        [ProductSegment, "diagnose", input, "--report", report];
}
