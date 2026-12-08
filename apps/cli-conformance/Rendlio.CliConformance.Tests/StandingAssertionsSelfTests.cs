using System.Text.Json;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The non-vacuity proof for <see cref="CompatReport.ReadAndAssertStandingAssertions"/>. Four of
/// CONFORMANCE.md §1's six standing assertions run there and nowhere else, on every row of both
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

        run.ExitCode.ShouldBe(1, run.StdErr);
        return File.ReadAllText(reportPath);
    });

    [Fact]
    public void The_unmutated_report_passes_every_standing_assertion()
    {
        // The control. Without it, a mutation case that fails for an unrelated reason — a broken
        // harness, a bad path — would read as the assertion working.
        using var scratch = ScratchDirectory.ForRow("standing-control");
        string path = Write(scratch, LazyRealReport.Value);

        CompatReport.ReadAndAssertStandingAssertions(path, RunThatExited(1), "convert");
    }

    [Fact]
    public void Assertion_1_fails_when_the_run_wrote_no_report_at_all()
    {
        using var scratch = ScratchDirectory.ForRow("standing-absent");

        Record.Exception(() => CompatReport.ReadAndAssertStandingAssertions(
                scratch.File("never-written.json"),
                RunThatExited(1),
                "convert"))
            .ShouldNotBeNull(
                "Assertion 1 requires the file to exist; a missing report must not read as a "
                + "vacuously valid one.");
    }

    [Fact]
    public void Assertion_5_fails_when_a_watermarked_convert_still_exits_0()
    {
        // Assertion 5's third clause — "so exit is >= 1" — is the one the theory below cannot reach,
        // because it needs the process exit code to move too. It is worth its own case: a report
        // with W9001 in warnings[] and exit 0 satisfies the ladder lookup (0 pairs with `success`),
        // satisfies the exitCode clause, and satisfies "W9001 present". Only this clause is left.
        using var scratch = ScratchDirectory.ForRow("standing-exit0");
        string json = Replace(
            Replace(LazyRealReport.Value, "\"status\": \"warnings\"", "\"status\": \"success\""),
            "\"exitCode\": 1",
            "\"exitCode\": 0");

        Record.Exception(() => CompatReport.ReadAndAssertStandingAssertions(
                Write(scratch, json),
                RunThatExited(0),
                "convert"))
            .ShouldNotBeNull(
                "A licence-less convert that reported W9001 and still exited 0 was accepted. The "
                + "FS-09 §4 ladder puts anything in warnings[] at exit >= 1.");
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
                RunThatExited(1),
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
            { "assertion 2 (exitCode)", Replace(valid, "\"exitCode\": 1", "\"exitCode\": 2") },

            // Assertion 2, second clause — mode matches the verb. `diagnose` is in the enum.
            { "assertion 2 (mode)", Replace(valid, "\"mode\": \"convert\"", "\"mode\": \"diagnose\"") },

            // Assertion 2, third clause — the FS-09 §4 ladder. `success` is in the status enum and
            // pairs with exit 0, never with the 1 this run exited. Nothing but the ladder catches
            // it: the schema has no cross-field constraint, and each §2 row asserts only its own
            // status.
            { "assertion 2 (ladder)", Replace(valid, "\"status\": \"warnings\"", "\"status\": \"success\"") },

            // Assertion 5 — watermark honesty, code present. Dropping the entry leaves an empty
            // warnings[], which the schema permits.
            { "assertion 5 (W9001 present)", WithoutTheWatermarkWarning(valid) },

            // Assertion 5 — and its severity. `info` is in the severity enum, so only the assertion
            // says that a watermark warning nobody would surface is not the contract.
            { "assertion 5 (W9001 severity)", Replace(valid, "\"severity\": \"warn\"", "\"severity\": \"info\"") },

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

    /// <summary>Removes the <c>W9001</c> entry from <c>warnings[]</c>, leaving the array.</summary>
    private static string WithoutTheWatermarkWarning(string json)
    {
        using var document = JsonDocument.Parse(json);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (!string.Equals(property.Name, "warnings", StringComparison.Ordinal))
                {
                    property.WriteTo(writer);
                    continue;
                }

                writer.WriteStartArray("warnings");
                foreach (JsonElement warning in property.Value.EnumerateArray())
                {
                    if (!string.Equals(
                        warning.GetProperty("code").GetString(),
                        CompatReport.WatermarkWarningCode,
                        StringComparison.Ordinal))
                    {
                        warning.WriteTo(writer);
                    }
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        string mutated = System.Text.Encoding.UTF8.GetString(buffer.ToArray());
        mutated.ShouldNotContain(
            CompatReport.WatermarkWarningCode,
            Case.Sensitive,
            "The mutation left the warning in place, so the case would prove nothing.");

        return mutated;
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
