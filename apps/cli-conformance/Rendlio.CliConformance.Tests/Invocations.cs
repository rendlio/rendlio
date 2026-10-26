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

    /// <summary>C3 — thumbnails after a successful convert (FS-16 §5 step 5).</summary>
    /// <param name="input">The workbook.</param>
    /// <param name="thumbnailDirectory">The output directory.</param>
    /// <returns>The argument vector.</returns>
    internal static string[] C3(string input, string thumbnailDirectory) =>
        [
            ProductSegment, "convert", input, "-o", thumbnailDirectory,
            "--format", "png",
            "--dpi", "96",
            "--pages", "1-3",
            "--png-pattern", "thumb-{page}.png",
        ];

    /// <summary>C4 — diagnose-only privacy jobs (FS-16 §3.4/§5).</summary>
    /// <param name="input">The workbook.</param>
    /// <param name="report">The report path.</param>
    /// <returns>The argument vector.</returns>
    internal static string[] C4(string input, string report) =>
        [ProductSegment, "diagnose", input, "--report", report];
}
