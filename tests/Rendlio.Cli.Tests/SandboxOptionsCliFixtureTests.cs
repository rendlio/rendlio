using Rendlio.Ooxml;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The <c>SEC/sandbox-options</c> fixture, driven through the real <c>rendlio</c> binary — the rows
/// that fixture's README owed "once the option surface exists".
/// </summary>
/// <remarks>
/// <para>
/// <b>Spawned, and it has to be.</b> FS-12 §16 reads <c>RENDLIO_SANDBOX</c> once at process start
/// and <see cref="SandboxPolicy.Current"/> is that read, so a sandboxed run is a property of a
/// process rather than of an argument. Every other test in this project drives
/// <see cref="RendlioCli.Run(IReadOnlyList{string}, TextWriter, CliHost)"/> with a policy handed in
/// — which is right for asserting what the CLI does with a policy, and blind to whether the
/// variable reaches one at all. These rows are the other half: the variable an operator actually
/// sets, on the binary this repo ships.
/// </para>
/// <para>
/// <b>Which spellings are asserted here.</b> The three FS-12 §16 flags — <c>--fonts-dir</c>,
/// <c>--use-system-fonts</c> and <c>--recalculate=strict-v1</c>. The environment halves of the same
/// two capabilities (<c>RENDLIO_FONTS_DIR</c>, <c>RENDLIO_RECALCULATE</c>) are on the deny-list too
/// and are asserted at engine level in <c>Rendlio.Ooxml.Tests</c>; the CLI cannot yet reach them,
/// because FS-10 §7's environment precedence is a later front's, and a row here would be asserting
/// a refusal for a value nothing reads.
/// </para>
/// <para>
/// <b><c>--use-system-fonts</c> is FS-12 OPEN-8 and is not settled here.</b> §16 item 2 hard-disables
/// the capability but, unlike items 1 and 3, names no W-code for the flag that asks for it. The
/// deny-list refuses it, fail-closed, which is what <c>apps/stub-cli</c> also does; the row below
/// pins the shipped fallback and takes no position on the open question.
/// </para>
/// </remarks>
public sealed class SandboxOptionsCliFixtureTests
{
    private const int InvalidUsage = 3;

    /// <summary>The fixture's own workbook: a sound package, so a refusal is the deny-list's doing.</summary>
    private static string Input { get; } = CliTestPaths.FixtureInput("SEC/sandbox-options");

    /// <summary>A directory the fonts-dir rows name and nothing ever reads.</summary>
    private const string SomeFontsDirectory = "fonts";

    [Theory]
    [InlineData("--fonts-dir", SomeFontsDirectory, "--fonts-dir")]
    [InlineData("--use-system-fonts", null, "--use-system-fonts")]
    [InlineData("--recalculate", "strict-v1", "--recalculate=strict-v1")]
    public void The_option_is_refused_with_W8112_at_exit_3(string flag, string? value, string named)
    {
        // FS-12 §14's template, spelled as §16 spells the refused thing: a value-scoped row reads
        // `--recalculate=strict-v1` and never `--recalculate`, which stays available in `off` mode.
        using var output = new ScratchOutput();
        BinaryRun run = Sandboxed(output, flag, value);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(SecurityWarnings.SandboxOptionDisabled, Case.Sensitive);
        run.Diagnostics.ShouldContain($"Option '{named}' is disabled in sandbox mode", Case.Sensitive);

        run.Diagnostics.ShouldContain(
            SandboxRefusal.Remedy,
            Case.Sensitive,
            "FS-10 §4's exit-3 row asks for the remedy beside the diagnosis.");

        output.ShouldBeEmpty();
    }

    [Fact]
    public void Each_refused_option_is_reported_on_its_own()
    {
        // §16 refuses each option on its own, so a host that passed all three hears about all
        // three rather than fixing one and coming back for the next.
        using var output = new ScratchOutput();

        BinaryRun run = Run(
            output,
            sandbox: true,
            "--fonts-dir",
            SomeFontsDirectory,
            "--use-system-fonts",
            "--recalculate",
            "strict-v1");

        run.ExitCode.ShouldBe(InvalidUsage);

        run.Diagnostics
            .Split('\n')
            .Count(static line => line.Contains(SecurityWarnings.SandboxOptionDisabled, StringComparison.Ordinal))
            .ShouldBe(3, "one W8112 line per refused option, which is FS-12 §16's own rule.");

        output.ShouldBeEmpty();
    }

    [Fact]
    public void A_repeated_fonts_dir_is_one_refused_option_rather_than_two_identical_lines()
    {
        // The dedup is by option row: FS-10 §2 marks this row repeatable, so a command line naming
        // two directories has asked for one capability twice.
        using var output = new ScratchOutput();

        BinaryRun run = Run(
            output,
            sandbox: true,
            "--fonts-dir",
            SomeFontsDirectory,
            "--fonts-dir",
            "other");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics
            .Split('\n')
            .Count(static line => line.Contains(SecurityWarnings.SandboxOptionDisabled, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void Strict_v1_is_refused_by_the_sandbox_and_not_by_the_milestone()
    {
        // Both refusals are exit 3 and only the message says which fired, so the ordering inside
        // `convert` is observable exactly here. FS-12 §16.3 is a security boundary and FS-11 §3.8's
        // "not available in this build" is a milestone note; a sandboxed host told the second would
        // conclude the option becomes available at M4, which under the sandbox it does not.
        using var output = new ScratchOutput();
        BinaryRun run = Sandboxed(output, "--recalculate", "strict-v1");

        run.Diagnostics.ShouldContain(SecurityWarnings.SandboxOptionDisabled, Case.Sensitive);
        run.Diagnostics.ShouldNotContain("not available in this build", Case.Sensitive);
    }

    [Fact]
    public void Recalculate_off_under_the_sandbox_is_the_run_an_unsandboxed_one_would_have_been()
    {
        // §16 hardens a run; it does not stop it. The sandboxed playground converts with exactly
        // these options, so the two invocations have to end the same way — which at this commit is
        // the interim refusal every accepted workbook gets, and never a W8112.
        using var sandboxed = new ScratchOutput();
        using var plain = new ScratchOutput();

        BinaryRun inside = Run(sandboxed, sandbox: true, "--recalculate", "off");
        BinaryRun outside = Run(plain, sandbox: false, "--recalculate", "off");

        inside.ExitCode.ShouldBe(outside.ExitCode);
        inside.Diagnostics.ShouldBe(outside.Diagnostics);
        inside.Diagnostics.ShouldNotContain(SecurityWarnings.SandboxOptionDisabled, Case.Sensitive);
    }

    [Fact]
    public void A_plain_sandboxed_convert_is_the_run_an_unsandboxed_one_would_have_been()
    {
        // The control that keeps every assertion above from passing for the wrong reason: a policy
        // that refused everything, or a fixture that was simply a broken workbook, would satisfy
        // them all.
        using var sandboxed = new ScratchOutput();
        using var plain = new ScratchOutput();

        BinaryRun inside = Run(sandboxed, sandbox: true);
        BinaryRun outside = Run(plain, sandbox: false);

        inside.ExitCode.ShouldBe(outside.ExitCode);
        inside.Diagnostics.ShouldBe(outside.Diagnostics);
        inside.Diagnostics.ShouldNotContain(SecurityWarnings.SandboxOptionDisabled, Case.Sensitive);
    }

    [Fact]
    public void The_same_font_options_are_ordinary_options_outside_sandbox_mode()
    {
        // The other control, on the two rows that are options rather than modes: away from
        // RENDLIO_SANDBOX=1 they are accepted (FS-12 §12.3) and the run ends on its own terms.
        using var output = new ScratchOutput();

        BinaryRun run = Run(
            output,
            sandbox: false,
            "--fonts-dir",
            SomeFontsDirectory,
            "--use-system-fonts");

        run.Diagnostics.ShouldNotContain(SecurityWarnings.SandboxOptionDisabled, Case.Sensitive);
        run.Diagnostics.ShouldContain("not available in this build", Case.Sensitive);
    }

    [Fact]
    public void Nothing_but_the_refusal_reaches_standard_output()
    {
        // FS-10 §1 reserves stdout for document bytes under `-o -`. A refused run writes no
        // document at all, so a byte here would corrupt a piped conversion for no gain whatever.
        using var output = new ScratchOutput();

        Sandboxed(output, "--fonts-dir", SomeFontsDirectory).StandardOutput.ShouldBeEmpty();
    }

    /// <summary>One sandboxed run carrying a single option.</summary>
    private static BinaryRun Sandboxed(ScratchOutput output, string flag, string? value) =>
        Run(output, sandbox: true, value is null ? [flag] : [flag, value]);

    /// <summary>
    /// Spawns <c>rendlio sheets convert</c> over the fixture, with or without the sandbox.
    /// </summary>
    /// <remarks>
    /// The environment is scrubbed of every variable this build reads before the run's own are set
    /// — several runs share the box this suite runs on, and an FS-12 §5 override left in the
    /// session would end the run before the deny-list was reached.
    /// </remarks>
    private static BinaryRun Run(ScratchOutput output, bool sandbox, params string[] options)
    {
        Dictionary<string, string?> environment = new(StringComparer.Ordinal);

        // Every FS-12 §5 override, from the registry itself rather than from a list here: a row
        // added to §5 is scrubbed without this file being edited.
        foreach (LimitDefinition limit in ResourceLimitRegistry.All)
        {
            environment[limit.EnvironmentVariable] = null;
        }

        environment[ResourceLimitRegistry.SandboxVariable] =
            sandbox ? SandboxPolicy.EnabledValue : null;

        return CliBinary.Spawn(
            [
                "sheets",
                CliGrammar.Convert,
                Input,
                CliGrammar.ShortOutputOption,
                output.Path,
                .. options,
            ],
            environment);
    }

    /// <summary>
    /// An output destination in a directory of its own, so "no document and no partial" is a
    /// statement about an empty directory rather than about names somebody remembered to check.
    /// </summary>
    private sealed class ScratchOutput : IDisposable
    {
        private readonly string _directory =
            Directory.CreateTempSubdirectory("rendlio-sandbox-cli-").FullName;

        internal string Path => System.IO.Path.Combine(_directory, "out.pdf");

        internal void ShouldBeEmpty() =>
            Directory.EnumerateFileSystemEntries(_directory).ShouldBeEmpty(
                "FS-12 §10 for an option refusal: the run never began, so there is no output to "
                + "delete and no .rendlio-partial to leave behind.");

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }
}
