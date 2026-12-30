namespace Rendlio.CliConformance.Tests;

/// <summary>That there is a command to test, and that it says which one it is.</summary>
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
        VersionAnnouncement.ShouldAnnounceSchemaMajor(
            run.StdErr, VersionAnnouncement.IrVersionField);
        VersionAnnouncement.ShouldAnnounceSchemaMajor(
            run.StdErr, VersionAnnouncement.ReportSchemaVersionField);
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

    /// <summary>The first line of a stream, without its line terminator.</summary>
    /// <param name="stream">The captured stderr.</param>
    /// <returns>The line, or the empty string when nothing was written.</returns>
    private static string FirstLine(string stream) =>
        stream.Split('\n')[0].TrimEnd('\r');
}
