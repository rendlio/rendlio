using Rendlio.Playground.Worker.Jobs;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The FS-16 privacy rules, asserted against what the worker would actually emit.
/// </summary>
/// <remarks>
/// Two rules, and they are hard ones. "Nothing content-derived in logs (never log filenames, bytes,
/// hashes, IPs, emails — log jobId, exit code, durations)." And the original filename never appears
/// anywhere: the worker only ever sees <c>in.xlsx</c>, because FS-16 §3.1 step 10 keeps the name out
/// of the report and the API keeps it out of the message.
/// </remarks>
public sealed class PrivacyTests
{
    /// <summary>An address that must not survive anywhere the worker writes.</summary>
    private const string Email = "someone@example.invalid";

    /// <summary>A blob path shaped like a real upload, to catch a worker that logs one.</summary>
    private const string InputBlob = "uploads/9f3c2d84/Q3 Revenue Forecast FINAL.xlsx";

    [Fact]
    public async Task Given_a_job_with_an_email_When_it_completes_Then_the_address_is_in_no_log_line()
    {
        using WorkerScenario scenario = await RunAsync(
            nameof(Given_a_job_with_an_email_When_it_completes_Then_the_address_is_in_no_log_line));

        ShouldNotAppear(scenario, Email);
    }

    [Fact]
    public async Task Given_a_job_with_an_email_When_it_completes_Then_the_address_is_in_no_status_document()
    {
        // The status document is fetched by a browser (FS-16 §3.2) with nothing but the job id, so an
        // address in it would be readable by anyone holding the id.
        using WorkerScenario scenario = await RunAsync(
            nameof(Given_a_job_with_an_email_When_it_completes_Then_the_address_is_in_no_status_document));

        foreach ((_, string content) in scenario.Blobs.Writes)
        {
            content.ShouldNotContain(Email, Case.Insensitive);
        }
    }

    [Fact]
    public async Task Given_a_job_with_an_email_When_it_completes_Then_the_address_is_in_no_metric_dimension()
    {
        // FS-16 §5 step 7: metrics are "counts only, never content". A dimension is the easiest place
        // for user data to end up, because it looks like a label.
        using WorkerScenario scenario = await RunAsync(
            nameof(Given_a_job_with_an_email_When_it_completes_Then_the_address_is_in_no_metric_dimension));

        IEnumerable<string> values = scenario.Metrics.Counts
            .Concat(scenario.Metrics.Measurements)
            .SelectMany(metric => metric.Dimensions.Values);

        foreach (string value in values)
        {
            value.ShouldNotContain(Email, Case.Insensitive);
            value.ShouldNotContain("Revenue", Case.Insensitive);
        }
    }

    [Fact]
    public async Task Given_a_blob_path_that_looks_like_a_filename_When_the_job_runs_Then_it_is_in_no_log_line()
    {
        using WorkerScenario scenario = await RunAsync(
            nameof(Given_a_blob_path_that_looks_like_a_filename_When_the_job_runs_Then_it_is_in_no_log_line));

        ShouldNotAppear(scenario, "Q3 Revenue Forecast FINAL");
        ShouldNotAppear(scenario, "uploads/");
    }

    [Fact]
    public async Task Given_a_completed_job_When_the_log_is_read_Then_it_carries_the_job_id_and_the_exit_code()
    {
        // The other half of the rule, and the reason it is not simply "log nothing": FS-16 names what
        // an operator IS given — "log jobId, exit code, durations" — and a worker whose log said
        // nothing useful would be no more operable than one that leaked.
        using WorkerScenario scenario = await RunAsync(
            nameof(Given_a_completed_job_When_the_log_is_read_Then_it_carries_the_job_id_and_the_exit_code));

        string? finished = scenario.Logs.Lines
            .FirstOrDefault(line => line.Contains("exit 1", StringComparison.Ordinal));

        finished.ShouldNotBeNull("the job's exit code is not in the log at all");
        finished.ShouldContain(JobMessages.JobId);
        finished.ShouldContain("convert");
    }

    [Fact]
    public async Task Given_a_child_that_writes_to_stderr_When_the_job_completes_Then_the_stream_is_in_no_log_line()
    {
        // FS-10 §6 puts the human summary on stderr, and that summary names sheets, chart titles and
        // the output path. The worker drains the stream — an undrained pipe fills and the child blocks —
        // and then never writes it anywhere. The stub's own summary line is the fixture.
        using WorkerScenario scenario = await RunAsync(
            nameof(Given_a_child_that_writes_to_stderr_When_the_job_completes_Then_the_stream_is_in_no_log_line));

        // Two fragments of the stub's stderr: the FS-10 §6 summary and the sandbox acknowledgement.
        ShouldNotAppear(scenario, "0.0.1-stub");
        ShouldNotAppear(scenario, "acknowledged");
        ShouldNotAppear(scenario, CliInvocationOutputFileName);
    }

    /// <summary>The document name the stub echoes in its summary line, spelled once.</summary>
    private static string CliInvocationOutputFileName =>
        Rendlio.Playground.Worker.Cli.CliInvocation.OutputFileName;

    private static async Task<WorkerScenario> RunAsync(string name)
    {
        var scenario = WorkerScenario.Create(name);
        try
        {
            scenario.Blobs.Put(InputBlob, StubCli.ValidWorkbook());
            await scenario.RunAsync(JobMessages.Body(email: Email, inputBlob: InputBlob))
                .ConfigureAwait(false);

            scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
            return scenario;
        }
        catch
        {
            scenario.Dispose();
            throw;
        }
    }

    private static void ShouldNotAppear(WorkerScenario scenario, string forbidden)
    {
        foreach (string line in scenario.Logs.Lines)
        {
            line.ShouldNotContain(forbidden, Case.Insensitive);
        }
    }
}
