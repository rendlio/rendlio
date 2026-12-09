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
/// derived the expectation from the code under test would agree with any change to it — the leading
/// <c>sheets</c> included, which is why it is typed out below rather than taken from
/// <c>CliInvocation.ProductSegment</c>.
/// <para>That segment is FS-10 §1's, and it is the one place these vectors are ahead of FS-16 §5's
/// own text: CONFORMANCE.md's header makes FS-10 the authority for the CLI contract, and the FS-16
/// amendment is the ops repository's (RE-642).</para>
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
            "sheets", "convert", "/tmp/j/in.xlsx", "-o", "/tmp/j/out.pdf",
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
            "sheets", "convert", "/tmp/j/in.xlsx", "-o", "/tmp/j/out.pdf",
            "--deterministic",
            "--timeout", "60",
            "--max-memory", "3072",
            "--report", "/tmp/j/report.json",
            "--format", "pdfa",
        ]);

        arguments.ShouldNotContain("--pdfa");
    }

    [Fact]
    public void Given_a_thumbnail_run_When_the_vector_is_built_Then_it_is_row_C3_byte_for_byte()
    {
        // FS-16 §5 step 5, quoted: `rendlio convert /tmp/{jobId}/in.xlsx -o /tmp/{jobId}/thumbs/
        // --format png --dpi 96 --pages 1-3 --png-pattern "thumb-{page}.png"`, plus the FS-10 §1
        // product segment that quotation predates (see this class's remarks). The double quotes are
        // shell quoting in a readable document; the VALUE is thumb-{page}.png, and `{page}` is the
        // CLI's own token (FS-10 §2) which the worker must pass through rather than substitute.
        string[] arguments = CliInvocation.Thumbnails(
            "/tmp/j/in.xlsx",
            "/tmp/j/thumbs",
            WorkerSettings.DefaultThumbnailDpi,
            WorkerSettings.DefaultThumbnailPages);

        arguments.ShouldBe(
        [
            "sheets", "convert", "/tmp/j/in.xlsx", "-o", "/tmp/j/thumbs",
            "--format", "png",
            "--dpi", "96",
            "--pages", "1-3",
            "--png-pattern", "thumb-{page}.png",
        ]);

        // The report was written by the C1/C2 run; a second --report would overwrite it with a
        // document-less version of itself, and neither --deterministic nor --timeout is in the line.
        arguments.ShouldNotContain("--report");
        arguments.ShouldNotContain("--deterministic");
        arguments.ShouldNotContain("--timeout");
        arguments.ShouldNotContain("--max-memory");
    }

    [Theory]
    // The FS-16 §5 default, narrowed to what the document has.
    [InlineData("1-3", 1, "1-1")]
    [InlineData("1-3", 2, "1-2")]
    [InlineData("1-3", 3, "1-3")]
    [InlineData("1-3", 40, "1-3")]
    // The setting's other spellings, which PLAY_THUMB_PAGES admits (WorkerSettings.ReadThumbnailPages).
    [InlineData("1", 1, "1")]
    [InlineData("1,2,3", 2, "1-2")]
    [InlineData("1-5", 4, "1-4")]
    // `all` is every page this document has, whatever the count — it cannot name a page past the end.
    [InlineData("all", 1, "all")]
    [InlineData("all", 40, "all")]
    // No count to clamp to: a report the worker could not read. The setting goes through untouched,
    // which is the pre-clamp behaviour and the only one that invents nothing.
    [InlineData("1-3", 0, "1-3")]
    public void Given_a_page_count_When_the_C3_selection_is_built_Then_it_names_no_page_past_the_end(
        string configured,
        int pageCount,
        string expected)
    {
        // FS-16 §5 step 5's "(N ≤ 3)" reads the selection as an intersection; FS-10 OPEN-10 shipped
        // the refusal instead — exit 3, nothing written, message naming the smallest page past the
        // end. So the worker clamps before it invokes, and CONFORMANCE.md §1 states the same rule
        // for row C3 because the conformance suite and the gallery generator do it too.
        CliInvocation.ThumbnailSelection(configured, pageCount).ShouldBe(expected);
    }

    [Theory]
    [InlineData("first-three")]
    [InlineData("1-")]
    [InlineData("1-2,")]
    [InlineData("1-two")]
    public void Given_a_selection_the_clamp_cannot_read_When_it_is_built_Then_the_setting_goes_through_untouched(
        string configured)
    {
        // The direction an unreadable value fails in, which is the half the row above cannot show.
        // `ThumbnailSelection` decides by asking for the largest page the selection names, and that
        // reading has to answer something for a string it does not understand. It answers 0 — never
        // greater than a page count — so the setting is passed through as typed and the CLI gets the
        // last word, which is the pre-clamp behaviour. The other direction is what makes this worth
        // a row: an unreadable value read as "enormous" would rewrite every configured selection to
        // `1-{pageCount}` and silently discard whatever the operator actually set.
        //
        // Unreachable through WorkerSettings today — ReadThumbnailPages admits only `all` or a
        // leading contiguous range from 1, so none of these four boots — and asserted anyway
        // because the method is what the settings reader is trusted BY, not the other way round.
        CliInvocation.ThumbnailSelection(configured, 2).ShouldBe(configured);
    }

    [Fact]
    public void Given_no_selection_at_all_When_the_clamp_is_built_Then_it_refuses_rather_than_inventing_one()
    {
        // The vector helper below already refuses a null `pages`; the clamp runs before it, so a
        // null that reached here would otherwise be dereferenced inside the reading above and fail
        // as a NullReferenceException from a line that says nothing about the caller's mistake.
        Should.Throw<ArgumentNullException>(() => CliInvocation.ThumbnailSelection(null!, 2));
    }

    [Fact]
    public void Given_the_C3_output_directory_When_the_vector_is_built_Then_no_trailing_separator_is_added()
    {
        // The one token in the C3 cell that can be read two ways. `{thumbs}/` looks like "the path,
        // then a slash", and the conformance suite — which IS the executable definition of this row —
        // reads the slash as part of the PLACEHOLDER: its substitution table pairs the token
        // `{thumbs}/` with `/conformance/thumbs`, no separator, and Invocations.C3 passes that through
        // verbatim. So a worker that appended one would be sending a command line one character away
        // from the one swap day is proven against, and neither suite would see it. This row is the
        // whole of why not, spelled where someone would otherwise "fix" it.
        // Index 4, not 3: `sheets convert {in} -o {thumbs}` — the FS-10 §1 segment is element 0.
        CliInvocation.Thumbnails("/tmp/j/in.xlsx", "/tmp/j/thumbs", 96, "1-3")[4]
            .ShouldBe("/tmp/j/thumbs");
    }

    [Theory]
    [InlineData(1, "thumb-1.png")]
    [InlineData(3, "thumb-3.png")]
    [InlineData(12, "thumb-12.png")]
    public void Given_a_page_When_its_thumbnail_is_named_Then_the_name_round_trips(int page, string expected)
    {
        // The two directions of the --png-pattern token, both derived from the one constant: the worker
        // hands the pattern to the CLI and then has to recognise what the CLI wrote, and a reader that
        // drifted from the pattern would report a thumbnail count no page has.
        CliInvocation.ThumbnailName(page).ShouldBe(expected);
        CliInvocation.ThumbnailPage(expected).ShouldBe(page);
    }

    [Theory]
    [InlineData("thumb-.png")]
    [InlineData("thumb-0.png")]
    [InlineData("thumb--1.png")]
    [InlineData("thumb-+1.png")]
    [InlineData("thumb- 1.png")]
    [InlineData("thumb-1.PNG")]
    [InlineData("thumb-1")]
    [InlineData("out.pdf")]
    [InlineData("")]
    public void Given_a_name_that_is_not_a_thumbnail_When_it_is_read_Then_it_is_no_page(string fileName)
    {
        // `thumbnails` in the done document is what the site will try to fetch, so the reader accepts
        // only what the pattern can actually have produced: a positive whole number, no sign, no
        // whitespace, exact case.
        CliInvocation.ThumbnailPage(fileName).ShouldBeNull();
    }

    [Fact]
    public void Given_a_diagnose_job_When_the_vector_is_built_Then_it_is_row_C4_and_asks_for_no_document()
    {
        string[] arguments = CliInvocation.Diagnose("/tmp/j/in.xlsx", "/tmp/j/report.json");

        arguments.ShouldBe(["sheets", "diagnose", "/tmp/j/in.xlsx", "--report", "/tmp/j/report.json"]);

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
            ("RENDLIO_LICENSE", "/etc/rendlio/Rendlio.Sheets.license"),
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
