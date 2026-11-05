using System.Text.RegularExpressions;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The seam itself: which binary this run is testing, and that it is the one the rows were written
/// for. Swap day replaces one file in the worker image and re-runs this suite, so "which binary"
/// has to be an assertion rather than an assumption.
/// </summary>
/// <remarks>
/// Every leg runs this class, whichever row subset it selects (CONFORMANCE.md §5), which is why its
/// <c>Row</c> trait is <c>seam</c> rather than a row id: a filtered leg that excluded these would
/// lose the one place that says the binary and the kind agree.
/// </remarks>
[Trait("Row", "seam")]
public sealed class BinaryUnderTestTests
{
    [Fact]
    public void The_binary_under_test_resolves_to_a_file_that_exists()
    {
        // Resolving through the property is the test: it fails with the remedy in the message when
        // CLI_UNDER_TEST is wrong and when the fallback build output is absent.
        File.Exists(CliUnderTest.Path).ShouldBeTrue(CliUnderTest.Path);
    }

    [Fact]
    public void The_kind_of_binary_under_test_is_one_this_suite_knows()
    {
        // The failure this prevents is silent and total. `CLI_UNDER_TEST_KIND=Stub` — or `reaL`, or
        // a trailing space — is not `real`, so RealLegGaps skips nothing and the stub-only rows run;
        // and it is not `stub` either, so StubOnlyHook fails them all with a confusing message. A
        // typo is a misconfigured leg, and this is the one test that says so in those words.
        CliUnderTest.KnownKinds.ShouldContain(
            CliUnderTest.Kind,
            $"CLI_UNDER_TEST_KIND is '{CliUnderTest.Kind}'. The suite knows "
            + $"'{CliUnderTest.StubKind}' and '{CliUnderTest.RealKind}' (the WI's stub|real), and "
            + "the value is compared case-sensitively.");
    }

    [Fact]
    public void The_binary_under_test_answers_the_version_verb_on_stderr()
    {
        // A liveness probe with no fixture in it. If this fails, every row below it fails for a
        // reason that has nothing to do with the contract, and the message says so once. Under the
        // product segment, like every other invocation the suite makes: FS-10 §1 puts `version`
        // among the commands, so the probe is `rendlio sheets version` and not the bare verb.
        CliUnderTest.Result run = CliUnderTest.Run([Invocations.ProductSegment, "version"]);

        run.ExitCode.ShouldBe(0, run.StdErr);
        run.StdErr.ShouldContain("rendlio", Case.Insensitive);

        // FS-10 §1: human text is on stderr; stdout carries document bytes only.
        run.StdOut.ShouldBeEmpty();

        // FS-10 §3: `version` reports the report/IR schema versions the binary speaks. The suite
        // validates against schema v1, so a binary announcing something else would be validating
        // reports against a schema it does not claim to write.
        ShouldAnnounceSchemaMajor(run.StdErr, "irVersion");
        ShouldAnnounceSchemaMajor(run.StdErr, "reportSchemaVersion");
    }

    [Fact]
    public void The_top_level_version_flag_prints_the_same_banner_as_the_version_command()
    {
        // FS-10 §1 leaves exactly two forms at the top level: the product segment, and
        // `rendlio --version`, which "stays valid top-level". Row T13's `no-product-segment` case
        // holds the first half of that — everything else is a usage error — and nothing held the
        // second, so a binary that refused BOTH forms passed the whole suite. That is not a
        // hypothetical shape: the top-level gate this suite now depends on is one `if` away from
        // rejecting the flag with it, and `--version` is the one invocation no other row types.
        CliUnderTest.Result flag = CliUnderTest.Run(["--version"]);

        flag.ExitCode.ShouldBe(
            0,
            "FS-10 §1: `rendlio --version` stays valid top-level, so it is not a usage error. "
            + $"stderr: {flag.StdErr}");

        // FS-10 §1: human text is on stderr; stdout carries document bytes only.
        flag.StdOut.ShouldBeEmpty();

        string banner = FirstLine(flag.StdErr);

        banner.ShouldNotBeEmpty(
            "`--version` exited 0 and printed nothing, so it announced no version at all.");

        // FS-10 §3: "`rendlio --version` prints the same banner line top-level." Containment of the
        // first LINE rather than equality of the stream, because §3 gives the command itself the
        // `irVersion` and `reportSchemaVersion` fields as well — what the two forms owe each other
        // is the banner, not the byte count.
        CliUnderTest.Result command = CliUnderTest.Run([Invocations.ProductSegment, "version"]);

        command.StdErr.ShouldContain(
            banner,
            Case.Sensitive,
            $"`--version` announced '{banner}', and `{Invocations.ProductSegment} version` "
            + $"announced '{FirstLine(command.StdErr)}'. FS-10 §3 makes them the same banner line, "
            + "so a consumer reading either form gets the same answer about which build this is.");
    }

    [Fact]
    public void The_kind_of_binary_matches_what_the_binary_says_it_is()
    {
        // The failure this prevents: CLI_UNDER_TEST pointed at the real CLI while
        // CLI_UNDER_TEST_KIND still says `stub`. The stub-hook rows (T8-T10) would then send
        // PLAY_* variables to a binary that ignores them and assert exit codes it never produces —
        // a red suite with a misleading reason. Caught here, once, with the reason named.
        CliUnderTest.Result run = CliUnderTest.Run([Invocations.ProductSegment, "version"]);

        if (string.Equals(CliUnderTest.Kind, CliUnderTest.StubKind, StringComparison.Ordinal))
        {
            run.StdErr.ShouldContain(
                "stub",
                Case.Insensitive,
                "CLI_UNDER_TEST_KIND says `stub`, but the binary's version line does not identify "
                + "itself as one. Set CLI_UNDER_TEST_KIND=real for the real CLI.");
            return;
        }

        run.StdErr.ShouldNotContain(
            "stub",
            Case.Insensitive,
            $"CLI_UNDER_TEST_KIND is '{CliUnderTest.Kind}', but the binary identifies itself as a "
            + "stub.");
    }

    /// <summary>
    /// The schema major this suite's validators are written for. A binary announcing anything else
    /// is validating its reports against a schema it does not claim to write.
    /// </summary>
    private const string SchemaMajor = "1";

    /// <summary>
    /// Asserts that <paramref name="stderr"/> announces <paramref name="field"/> at major version
    /// <see cref="SchemaMajor"/> — whatever the binary writes between the name and the number.
    /// </summary>
    /// <remarks>
    /// FS-10 §3 names <c>irVersion</c> and <c>reportSchemaVersion</c> as things <c>version</c>
    /// reports and stops there: it spells neither a separator nor a line layout. The two binaries
    /// read that differently and both keep §3 — the stub appends
    /// <c>irVersion 1.0 reportSchemaVersion 1.0</c> to its banner line, the real CLI gives each its
    /// own <c>&lt;name&gt;: &lt;value&gt;</c> row. So the separator is exactly what this assertion
    /// must not pin. It used to: a literal <c>"reportSchemaVersion 1."</c> matched the stub's space
    /// and missed the real binary's colon, which would have made this row — whose whole job is to
    /// fail for contract reasons only — the first red on the day the real leg was armed (RE-727).
    /// </remarks>
    /// <param name="stderr">The captured stderr of the <c>version</c> invocation.</param>
    /// <param name="field">The FS-10 §3 field name to look for.</param>
    private static void ShouldAnnounceSchemaMajor(string stderr, string field)
    {
        Regex.IsMatch(stderr, $@"{Regex.Escape(field)}\s*:?\s*{SchemaMajor}\.")
            .ShouldBeTrue(
                $"FS-10 §3: `{Invocations.ProductSegment} version` reports `{field}`, and this "
                + $"suite validates against schema v{SchemaMajor}, so the binary has to announce "
                + $"`{field}` at {SchemaMajor}.x — in any punctuation, since §3 spells none. "
                + $"stderr was:{Environment.NewLine}{stderr}");
    }

    /// <summary>The first line of a stream, without its line terminator.</summary>
    /// <param name="stream">The captured stderr.</param>
    /// <returns>The line, or the empty string when nothing was written.</returns>
    private static string FirstLine(string stream) =>
        stream.Split('\n')[0].TrimEnd('\r');
}
