using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Jobs;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The invocation lines of FS-16 §5 step 3 and the environment the child runs in.
/// </summary>
/// <remarks>
/// These vectors are CONFORMANCE.md §1 rows C1, C2 and C4 — "the only invocation shapes the worker
/// ever produces". Swap day is proven by replacing one binary in the image and re-running that suite,
/// so a flag added, reordered or reworded here without a matching FS-16 amendment breaks the proof.
/// Spelled as literal arrays rather than rebuilt from the production helper, because a test that
/// derived the expectation from the code under test would agree with any change to it.
/// </remarks>
public sealed class CliContractTests
{
    [Fact]
    public void Given_a_convert_job_When_the_vector_is_built_Then_it_is_row_C1_byte_for_byte()
    {
        string[] arguments = CliInvocation.Convert(
            "/tmp/j/in.xlsx", "/tmp/j/out.pdf", "/tmp/j/report.json", pdfa: false, CliInvocation.DefaultTimeout);

        arguments.ShouldBe(
        [
            "convert", "/tmp/j/in.xlsx", "-o", "/tmp/j/out.pdf",
            "--deterministic",
            "--timeout", "60",
            "--max-memory", "3072",
            "--report", "/tmp/j/report.json",
        ]);
    }

    [Fact]
    public void Given_a_pdfa_job_When_the_vector_is_built_Then_it_is_row_C1_plus_format_pdfa()
    {
        // "plus `--format pdfa` when `options.pdfa` (there is no `--pdfa` flag)". Appended, and appended
        // at the end, which is how CONFORMANCE.md row C2 is defined (`[.. C1, "--format", "pdfa"]`).
        string[] arguments = CliInvocation.Convert(
            "/tmp/j/in.xlsx", "/tmp/j/out.pdf", "/tmp/j/report.json", pdfa: true, CliInvocation.DefaultTimeout);

        arguments.ShouldBe(
        [
            "convert", "/tmp/j/in.xlsx", "-o", "/tmp/j/out.pdf",
            "--deterministic",
            "--timeout", "60",
            "--max-memory", "3072",
            "--report", "/tmp/j/report.json",
            "--format", "pdfa",
        ]);

        arguments.ShouldNotContain("--pdfa");
    }

    [Fact]
    public void Given_a_diagnose_job_When_the_vector_is_built_Then_it_is_row_C4_and_asks_for_no_document()
    {
        string[] arguments = CliInvocation.Diagnose("/tmp/j/in.xlsx", "/tmp/j/report.json");

        arguments.ShouldBe(["diagnose", "/tmp/j/in.xlsx", "--report", "/tmp/j/report.json"]);

        // FS-10 §3: diagnose never writes documents, and the stub refuses -o outright (row T13).
        arguments.ShouldNotContain("-o");
        arguments.ShouldNotContain("--output");
    }

    [Fact]
    public void Given_the_default_settings_When_the_CLI_timeout_is_read_Then_it_is_the_FS16_value()
    {
        // The one flag value the suite is allowed to vary (CONFORMANCE.md row T9 does the same) — so
        // this row is what holds the DEFAULT to 60, and holds it against a configuration key existing.
        var settings = new WorkerSettings(
            WorkerSettings.DefaultCli,
            WorkerSettings.DefaultCli,
            WorkerSettings.DefaultConversionsQueue,
            "/tmp",
            WorkerSettings.DefaultPoisonDequeues,
            WorkerSettings.DefaultHardKill);

        settings.CliTimeout.ShouldBe(TimeSpan.FromSeconds(60));
        CliInvocation.MaxMemoryMegabytes.ShouldBe(3072);
    }

    [Fact]
    public void Given_the_child_environment_When_it_is_built_Then_it_is_RENDLIO_SANDBOX_and_PATH_only()
    {
        IReadOnlyDictionary<string, string> environment = CliRunner.BuildEnvironment();

        environment[CliRunner.SandboxVariable].ShouldBe(CliRunner.SandboxValue);
        environment.ShouldContainKey(CliRunner.PathVariable);

        // Everything present is either the sandbox switch or a name on the allow-list. Asserted this
        // way round rather than "does not contain X" so a variable nobody thought of is caught too.
        IReadOnlyList<string> allowed =
        [
            CliRunner.SandboxVariable,
            CliRunner.PathVariable,
            .. OperatingSystem.IsWindows() ? CliRunner.WindowsBootstrapVariables : [],
        ];

        foreach (string name in environment.Keys)
        {
            allowed.ShouldContain(name, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Given_engine_and_lane_variables_in_the_parent_When_the_child_environment_is_built_Then_none_are_inherited()
    {
        // The acceptance criterion: "the process receives ONLY the env it needs (RENDLIO_SANDBOX=1 +
        // PATH)". An engine variable leaking in from a developer's shell or a mis-set revision would
        // change what the playground converts. AZURE_* stands for the managed-identity variables the
        // SDK reads.
        using var parent = new TemporaryEnvironment(
            ("RENDLIO_LICENSE", "/etc/rendlio/Rendlio.license"),
            ("RENDLIO_FONTS_DIR", "/usr/share/fonts"),
            ("PLAY_STUB_EXIT", "5"),
            ("AZURE_CLIENT_ID", "00000000-0000-0000-0000-000000000000"));

        IReadOnlyDictionary<string, string> environment = CliRunner.BuildEnvironment();

        environment.ShouldNotContainKey("RENDLIO_LICENSE");
        environment.ShouldNotContainKey("RENDLIO_FONTS_DIR");
        environment.ShouldNotContainKey("PLAY_STUB_EXIT");
        environment.ShouldNotContainKey("AZURE_CLIENT_ID");
        environment[CliRunner.SandboxVariable].ShouldBe(CliRunner.SandboxValue);
    }

    [Fact]
    public async Task Given_a_stub_hook_in_the_parent_When_a_job_runs_with_the_default_environment_Then_it_does_not_reach_the_child()
    {
        // The scrubbing, proven end to end rather than on the dictionary alone. PLAY_STUB_EXIT=5 would
        // make the stub exit 5; the job comes back done/1, which is what a run with no hooks does — so
        // the variable did not cross the process boundary. It is also the reason CliRunner takes an
        // environment at all: the rest of this suite has to get past exactly this.
        using var parent = new TemporaryEnvironment((StubCli.ExitHook, "5"));
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_stub_hook_in_the_parent_When_a_job_runs_with_the_default_environment_Then_it_does_not_reach_the_child));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        System.Text.Json.JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        status.GetProperty("exitCode").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Given_a_job_When_the_child_runs_Then_RENDLIO_SANDBOX_is_set_on_it()
    {
        // FS-16 §5 step 3 sets RENDLIO_SANDBOX=1 (the FS-12 §16 hostile-input hardening profile) on
        // every invocation. The stub acknowledges it on stderr, which is the only observable proof that
        // the variable crossed the boundary — and that stderr is captured but never logged is what
        // PrivacyTests then holds.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_job_When_the_child_runs_Then_RENDLIO_SANDBOX_is_set_on_it));
        scenario.PutInput(JobMessages.JobId);

        var runner = new CliRunner(TimeSpan.FromSeconds(30));
        string directory = Directory.CreateDirectory(scenario.JobDirectory()).FullName;
        await File.WriteAllBytesAsync(
            Path.Combine(directory, JobMessage.InputFileName), StubCli.ValidWorkbook());

        CliResult result = await runner.RunAsync(
            StubCli.Path,
            CliInvocation.Convert(
                Path.Combine(directory, JobMessage.InputFileName),
                Path.Combine(directory, CliInvocation.OutputFileName),
                Path.Combine(directory, CliInvocation.ReportFileName),
                pdfa: false,
                CliInvocation.DefaultTimeout),
            directory,
            CancellationToken.None);

        result.HardKilled.ShouldBeFalse();
        result.StandardError.ShouldContain("RENDLIO_SANDBOX=1 acknowledged");
    }
}

/// <summary>
/// Sets process environment variables for the duration of a test and restores them afterwards.
/// </summary>
/// <remarks>
/// The variables under test are read from the process environment, so they have to be set there. xUnit
/// runs test CLASSES in parallel but not the tests within one, and only this class uses it — which is
/// why it lives here rather than in Fakes: moving it would make the collection-level constraint easy
/// to lose.
/// </remarks>
internal sealed class TemporaryEnvironment : IDisposable
{
    private readonly (string Name, string? Previous)[] _restore;

    /// <summary>Sets the variables.</summary>
    /// <param name="variables">Names and values.</param>
    internal TemporaryEnvironment(params (string Name, string Value)[] variables)
    {
        ArgumentNullException.ThrowIfNull(variables);

        _restore = new (string, string?)[variables.Length];
        for (int i = 0; i < variables.Length; i++)
        {
            (string name, string value) = variables[i];
            _restore[i] = (name, Environment.GetEnvironmentVariable(name));
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach ((string name, string? previous) in _restore)
        {
            Environment.SetEnvironmentVariable(name, previous);
        }
    }
}
