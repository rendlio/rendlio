using System.Security.Cryptography;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// Same bytes in, same bytes out: the worker-shaped invocations that produce a document produce
/// the <em>same</em> document every time.
/// </summary>
/// <remarks>
/// <para>Not a CONFORMANCE.md §2 row, and deliberately so — §2 is one row per input class, and this
/// is a property that holds across all of them. It is here because C1 carries
/// <c>--deterministic</c> on every convert job and row T1 asserts only that
/// <c>options</c> echoes the flag back. An echo is not an effect: a binary that accepted
/// <c>--deterministic</c>, reported it, and then stamped a build timestamp into the document would
/// satisfy T1 in full. Determinism is a product feature (FS-00 §3 R4), so the seam should hold the
/// binary to it rather than to the flag's paperwork.</para>
/// <para>Binary-agnostic on purpose: no <c>PLAY_*</c> hook, nothing stub-shaped. The real CLI is
/// held to this the day it becomes <c>CLI_UNDER_TEST</c>.</para>
/// <para>Scope is the <em>document</em>, not the report. <c>timings</c> is wall-clock by
/// definition (FS-09), so a byte-identical report is not a contract anyone should write down; what
/// the worker hands a user, and what an output-cache would key on, is the document.</para>
/// </remarks>
[Trait("Row", "determinism")]
public sealed class DeterminismTests
{
    [Fact]
    public void C1_produces_a_byte_identical_pdf_on_a_second_run()
    {
        using var scratch = ScratchDirectory.ForRow("determinism-c1");
        string input = RepoPaths.Fixture(Fixtures.Valid);

        string first = Convert(scratch, input, "first");
        string second = Convert(scratch, input, "second");

        Sha256Of(second).ShouldBe(
            Sha256Of(first),
            "Two C1 runs over one fixture disagreed byte-for-byte. --deterministic is on both "
            + "invocations (FS-00 §3 R4), so the difference is a clock, a random source or an "
            + "unordered collection reaching the document.");
    }

    [Fact]
    public void C3_produces_byte_identical_thumbnails_on_a_second_run()
    {
        using var scratch = ScratchDirectory.ForRow("determinism-c3");
        string input = RepoPaths.Fixture(Fixtures.Valid);

        string[] first = Thumbnails(scratch, input, "first");
        string[] second = Thumbnails(scratch, input, "second");

        // The file names are part of it: --png-pattern decides them, so a run that produced the
        // same images under different names would still break the worker's upload step.
        second.Select(Path.GetFileName).ShouldBe(first.Select(Path.GetFileName));

        foreach ((string a, string b) in first.Zip(second))
        {
            Sha256Of(b).ShouldBe(Sha256Of(a), $"'{Path.GetFileName(a)}' differs between two runs.");
        }
    }

    /// <summary>Runs C1 into its own sub-directory and returns the document path.</summary>
    /// <param name="scratch">The row's scratch directory.</param>
    /// <param name="input">The workbook.</param>
    /// <param name="run">A name for this run's sub-directory.</param>
    /// <returns>The written document's path.</returns>
    private static string Convert(ScratchDirectory scratch, string input, string run)
    {
        string directory = scratch.File(run);
        Directory.CreateDirectory(directory);
        string output = Path.Combine(directory, "out.pdf");

        CliUnderTest.Result result = CliUnderTest.Run(
            Invocations.C1(input, output, Path.Combine(directory, "report.json")));

        // Separate directories per run, so "identical" cannot be an overwrite that never happened.
        result.ExitCode.ShouldBe(1, result.StdErr);
        PdfStructure.ReadAndAssertParseable(output);
        return output;
    }

    /// <summary>Runs C3 into its own sub-directory and returns the thumbnails in name order.</summary>
    /// <param name="scratch">The row's scratch directory.</param>
    /// <param name="input">The workbook.</param>
    /// <param name="run">A name for this run's sub-directory.</param>
    /// <returns>The written images, ordered by name.</returns>
    private static string[] Thumbnails(ScratchDirectory scratch, string input, string run)
    {
        string directory = scratch.File(run);

        CliUnderTest.Result result = CliUnderTest.Run(Invocations.C3(input, directory));

        result.ExitCode.ShouldBe(1, result.StdErr);

        string[] written = [.. Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal)];
        written.ShouldNotBeEmpty("C3 selects --pages 1-3, so at least one thumbnail is due.");
        return written;
    }

    private static string Sha256Of(string path) =>
        System.Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
