using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>What one option-validated run produced (FS-12 §16).</summary>
/// <param name="Report">The compat report, built exactly as the engine will build it.</param>
/// <param name="Faults">The refusals, in the order the options were validated.</param>
internal sealed record SandboxRunResult(CompatibilityReport Report, IReadOnlyList<GuardFault> Faults)
{
    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;
}

/// <summary>
/// The <c>SEC/sandbox-options</c> fixture (FS-12 §Fixtures): <c>RENDLIO_SANDBOX=1</c> with a
/// fonts-dir flag and with <c>--recalculate=strict-v1</c>, each refused with W8112 at exit 3.
/// </summary>
/// <remarks>
/// The FS-10 option parser does not exist yet, so the run modelled here is the part of it FS-12
/// §16 owns: validate the options the host asked for, and if any is refused, report it and end
/// the run before the workbook is opened. That ordering is the assertion, not an implementation
/// detail — a sandbox that refused an option only after parsing the input would have done the
/// work the sandbox exists to avoid.
/// </remarks>
[Collection(SerialWorkingDirectory.Name)]
public sealed class SandboxOptionsFixtureTests
{
    private static string Input => RepoPaths.FixtureInput(HostileFileFactory.SandboxOptions);

    [Theory]
    [InlineData("--fonts-dir", "/tmp/fonts", "--fonts-dir")]
    [InlineData("RENDLIO_FONTS_DIR", "/tmp/fonts", "RENDLIO_FONTS_DIR")]
    [InlineData("--recalculate", "strict-v1", "--recalculate=strict-v1")]
    [InlineData("RENDLIO_RECALCULATE", "strict-v1", "RENDLIO_RECALCULATE=strict-v1")]
    [InlineData("--recalculate", "auto", "--recalculate=auto")]
    [InlineData("RENDLIO_RECALCULATE", "auto", "RENDLIO_RECALCULATE=auto")]
    public void The_option_is_refused_with_W8112_at_exit_3(string option, string value, string named)
    {
        SandboxRunResult result = Run(SandboxPolicy.On, (option, value));

        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);

        ReportWarning warning = result.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.SandboxOptionDisabled);
        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldBe($"Option '{named}' is disabled in sandbox mode");
    }

    [Fact]
    public void Each_refused_option_is_reported_on_its_own()
    {
        // "Exit 3 per rejected option": a host that passed both hears about both, rather than
        // fixing the first and coming back for the second.
        SandboxRunResult result = Run(
            SandboxPolicy.On,
            ("--fonts-dir", "/tmp/fonts"),
            ("--recalculate", "strict-v1"));

        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);
        result.Faults.Count.ShouldBe(2);
        result.Warnings.Count.ShouldBe(2);
        result.Warnings.ShouldAllBe(warning => warning.Code == SecurityWarnings.SandboxOptionDisabled);
    }

    [Fact]
    public void The_refused_run_reads_no_part_of_the_workbook_and_writes_nothing()
    {
        // FS-12 §10 for an option refusal: there is no output to delete because there was never
        // a conversion. The sandbox directory catches anything a relative path would have left.
        using var sandbox = new CurrentDirectorySandbox("rendlio-sandbox-");

        SandboxRunResult result = Run(SandboxPolicy.On, ("--fonts-dir", "/tmp/fonts"));

        result.Faults.ShouldNotBeEmpty();
        result.Report.PageCount.ShouldBe(0);
        sandbox.ShouldBeEmpty();
    }

    [Fact]
    public void The_same_options_are_accepted_and_the_fixture_converts_outside_sandbox_mode()
    {
        // The control case. Without it, a policy that refused everything — or a fixture that was
        // simply a broken workbook — would pass every assertion above.
        SandboxRunResult result = Run(
            SandboxPolicy.Off,
            ("--fonts-dir", "/tmp/fonts"),
            ("--recalculate", "strict-v1"));

        result.Faults.ShouldBeEmpty();
        result.Warnings.ShouldBeEmpty();
        result.Status.ShouldBe(ReportStatus.Success);
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Recalculate_off_converts_the_fixture_under_the_sandbox()
    {
        // §16 hardens the run; it does not stop it. `--recalculate=off` is the M1 mode, so the
        // sandboxed playground has to be able to convert with exactly these options.
        SandboxRunResult result = Run(SandboxPolicy.On, ("--recalculate", "off"), ("--format", "pdf"));

        result.Faults.ShouldBeEmpty();
        result.Status.ShouldBe(ReportStatus.Success);
        result.ExitCode.ShouldBe(0);
    }

    // "The fixture workbook is beyond reproach" — the guarantee that keeps every W8112 assertion
    // above from passing for the wrong reason — now lives in SecFixtureTests as
    // A_benign_control_fixture_walks_clean, a theory over HostileFileFactory.BenignControlFixtures.
    // SEC/cancel joined this fixture on that list, both are excused from the walk-level abort
    // contract for the same reason, and both owe the same pin; asserting it once, from the list
    // that grants the excuse, is what stops a future entry from getting the excuse without the pin.

    [Fact]
    public void The_committed_fixture_still_matches_its_generator()
    {
        // Structure, not bytes — the same standard the other SEC fixtures are held to, so the
        // fixture is not pinned to one deflate implementation's output.
        using var committed = new System.IO.Compression.ZipArchive(
            File.OpenRead(Input),
            System.IO.Compression.ZipArchiveMode.Read);
        using var regenerated = new System.IO.Compression.ZipArchive(
            new MemoryStream(HostileFileFactory.Build(HostileFileFactory.SandboxOptions), writable: false),
            System.IO.Compression.ZipArchiveMode.Read);

        committed.Entries.Select(static entry => entry.FullName)
            .ShouldBe(regenerated.Entries.Select(static entry => entry.FullName));
    }

    /// <summary>
    /// Validates the requested options against the policy and, only if none was refused, runs
    /// the conversion — which at this commit is the guarded walk of FS-12 §3.
    /// </summary>
    private static SandboxRunResult Run(SandboxPolicy policy, params (string Option, string? Value)[] requested)
    {
        byte[] input = File.ReadAllBytes(Input);
        var builder = new ReportBuilder(GuardedRun.Messages);

        List<GuardFault> faults = [];
        foreach ((string option, string? value) in requested)
        {
            GuardFault? fault = policy.Validate(option, value);
            if (fault is not null)
            {
                fault.Report(builder);
                faults.Add(fault);
            }
        }

        if (faults.Count > 0)
        {
            // Every refusal is exit 3, so the terminal condition is the same whichever one — or
            // however many — fired.
            return new SandboxRunResult(
                builder.Build(GuardedRun.Envelope(input, TerminalCondition.InvalidInput)),
                faults);
        }

        GuardedRunResult walk = GuardedRun.WalkFile(Input);
        return new SandboxRunResult(walk.Report, []);
    }
}
