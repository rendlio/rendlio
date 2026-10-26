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
        run.StdErr.ShouldContain("reportSchemaVersion 1.", Case.Sensitive);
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
}
