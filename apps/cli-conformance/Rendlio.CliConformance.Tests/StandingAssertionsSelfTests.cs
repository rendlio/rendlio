namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The non-vacuity proof for <see cref="CompatReport.ReadAndAssertStandingAssertions"/>. Three of
/// CONFORMANCE.md §1's standing assertions run there and nowhere else, on every row of both
/// binaries — so a helper that had quietly stopped checking one of them would leave the whole matrix
/// green while the reports broke the contract, and no row would notice.
/// </summary>
/// <remarks>
/// <para>Same method as <see cref="SchemaValidatorSelfTests"/>, and the same reason: each case is a
/// report the binary under test really wrote for row T1, with one deliberate mutation, so it is the
/// mutation that fails rather than some difference between a synthetic sample and a real report.
/// Every mutation below is chosen to be schema-<em>valid</em> except the one that names the schema —
/// otherwise assertion 1 would fire first and the case would prove nothing about the assertion it
/// is named after.</para>
/// <para>The argument for centralising the assertions is that a row cannot forget them; this file is
/// the other half of it.</para>
/// </remarks>
[Trait("Row", "selftest")]
public sealed class StandingAssertionsSelfTests
{
    /// <summary>
    /// A real T1 report. Cached per run: the mutation cases would otherwise be one conversion each.
    /// </summary>
    private static readonly Lazy<string> LazyRealReport = new(static () =>
    {
        using var scratch = ScratchDirectory.ForRow("standing-selftest");
        string reportPath = scratch.File("report.json");
        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), scratch.File("out.pdf"), reportPath));

        run.ExitCode.ShouldBe(0, run.StdErr);
        return File.ReadAllText(reportPath);
    });

    [Fact]
    public void The_unmutated_report_passes_every_standing_assertion()
    {
        // The control. Without it, a mutation case that fails for an unrelated reason — a broken
        // harness, a bad path — would read as the assertion working.
        using var scratch = ScratchDirectory.ForRow("standing-control");
        string path = Write(scratch, LazyRealReport.Value);

        CompatReport.ReadAndAssertStandingAssertions(path, RunThatExited(0), "convert");
    }

    [Fact]
    public void Assertion_1_fails_when_the_run_wrote_no_report_at_all()
    {
        using var scratch = ScratchDirectory.ForRow("standing-absent");

        Record.Exception(() => CompatReport.ReadAndAssertStandingAssertions(
                scratch.File("never-written.json"),
                RunThatExited(0),
                "convert"))
            .ShouldNotBeNull(
                "Assertion 1 requires the file to exist; a missing report must not read as a "
                + "vacuously valid one.");
    }

    /// <summary>
    /// One mutation per standing assertion the helper carries. The case name is the assertion.
    /// </summary>
    /// <param name="assertion">Which standing assertion the mutation breaks.</param>
    /// <param name="json">The mutated report.</param>
    [Theory]
    // DisableDiscoveryEnumeration, and it is load-bearing: BrokenReports drives a real C1 convert,
    // and xUnit calls a [MemberData] factory at DISCOVERY, which happens before VSTest applies
    // --filter. Without this the convert runs on every leg — including the real-CLI leg, which
    // excludes `Row=selftest` because the classes that convert, this one among them, do it from a
    // [MemberData] factory (.github/workflows/apps-ci.yml; the diagnose-only reason that file used
    // to give expired with RE-992's convert cutover, and the flag is what the current one rests
    // on). Measured: with the binary unavailable the factory threw during discovery, xUnit fell
    // back to a single non-pre-enumerated case, and the row filter then dropped it — a swallowed
    // failure reading as a green leg. Deferred to execution, the filter reaches the theory first
    // and the factory never runs. The stub leg, which excludes nothing, is unaffected: the cases
    // still run and still report one result each.
    [MemberData(nameof(BrokenReports), DisableDiscoveryEnumeration = true)]
    public void A_report_that_breaks_one_standing_assertion_is_rejected(string assertion, string json)
    {
        using var scratch = ScratchDirectory.ForRow($"standing-{PathSafe(assertion)}");
        string path = Write(scratch, json);

        Record.Exception(() => CompatReport.ReadAndAssertStandingAssertions(
                path,
                RunThatExited(0),
                "convert"))
            .ShouldNotBeNull(
                $"The standing assertions accepted a report that breaks {assertion}, so they are "
                + "not evidence that the rows which rely on them hold.");
    }

    /// <summary>The mutations, one per assertion clause.</summary>
    /// <returns>Assertion name and mutated document.</returns>
    public static TheoryData<string, string> BrokenReports()
    {
        string valid = LazyRealReport.Value;

        return new TheoryData<string, string>
        {
            // Assertion 1 — schema. `additionalProperties: false` on the envelope (FS-09 §2.1).
            { "assertion 1 (schema)", Insert(valid, "\"playgroundJobId\": \"abc\",") },

            // Assertion 2, first clause — result.exitCode == the process exit code. Schema-valid:
            // 2 is inside the 0..5 range, and it is the pairing that is wrong.
            { "assertion 2 (exitCode)", Replace(valid, "\"exitCode\": 0", "\"exitCode\": 2") },

            // Assertion 2, second clause — mode matches the verb. `diagnose` is in the enum.
            { "assertion 2 (mode)", Replace(valid, "\"mode\": \"convert\"", "\"mode\": \"diagnose\"") },

            // Assertion 2, third clause — the FS-09 §4 ladder. `warnings` is in the status enum and
            // pairs with exit 1, never with the 0 this run exited. Nothing but the ladder catches
            // it: the schema has no cross-field constraint, and each §2 row asserts only its own
            // status.
            { "assertion 2 (ladder)", Replace(valid, "\"status\": \"success\"", "\"status\": \"warnings\"") },

            // Assertion 6 — filename privacy (FS-16 §3.1 step 10). `fileName` is schema-optional, so
            // the schema is happy and the assertion is the only thing standing between the report
            // and the uploader's file name.
            { "assertion 6 (input.fileName)", Replace(valid, "\"sizeBytes\":", "\"fileName\": \"leak.xlsx\",\n    \"sizeBytes\":") },
        };
    }

    /// <summary>
    /// A case label as a directory name: everything that is not a letter or a digit becomes a
    /// hyphen.
    /// </summary>
    /// <remarks>
    /// The label rather than its hash, because <see cref="string.GetHashCode()"/> is randomised per
    /// process and this suite's scratch paths are meant to be reproducible — the same case gets the
    /// same directory on every run, which is also what makes the stale-directory delete in
    /// <see cref="ScratchDirectory.ForRow"/> mean anything.
    /// </remarks>
    /// <param name="label">The case label, e.g. <c>assertion 1 (schema)</c>.</param>
    /// <returns>The sanitised name.</returns>
    private static string PathSafe(string label) =>
        string.Concat(label.Select(static character =>
            char.IsAsciiLetterOrDigit(character) ? character : '-'));

    /// <summary>A run outcome with nothing in it but the exit code the assertions read.</summary>
    /// <param name="exitCode">The process exit code.</param>
    /// <returns>The synthetic result.</returns>
    private static CliUnderTest.Result RunThatExited(int exitCode) =>
        new(exitCode, string.Empty, string.Empty, "<standing-assertion self-test>");

    private static string Write(ScratchDirectory scratch, string json)
    {
        string path = scratch.File("report.json");
        File.WriteAllText(path, json);
        return path;
    }

    /// <summary>Inserts a raw member line straight after the opening brace.</summary>
    private static string Insert(string json, string memberLine) =>
        json.Insert(json.IndexOf('{') + 1, $"\n  {memberLine}");

    /// <summary>Replaces the first occurrence, and fails if there is none.</summary>
    private static string Replace(string json, string find, string replacement)
    {
        int at = json.IndexOf(find, StringComparison.Ordinal);
        at.ShouldBeGreaterThan(
            -1,
            $"The real report does not contain '{find}', so this mutation would be a no-op and the "
            + "case would prove nothing.");

        return string.Concat(json.AsSpan(0, at), replacement, json.AsSpan(at + find.Length));
    }
}
