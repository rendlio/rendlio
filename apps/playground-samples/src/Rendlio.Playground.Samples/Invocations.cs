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
/// package graph in; both would cost more than the twenty lines below. <c>InvocationParityTests</c> in this
/// lane's suite holds the copy to the original by reading that file, so the two cannot drift in
/// silence.</para>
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
}
