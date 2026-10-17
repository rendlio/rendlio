using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Telemetry;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Diagnostics;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Outputs;
using Rendlio.Playground.Worker.Storage;
using Rendlio.Playground.Worker.Tests.Fakes;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The deployed composition, and the queue-consumer loop that runs on top of it.
/// </summary>
/// <remarks>
/// <see cref="WorkerHost.Build"/> is what <c>Program.cs</c> runs, so these rows assert the graph that
/// ships rather than a rebuilt approximation of it — the same discipline the API's own suite follows.
/// </remarks>
public sealed class WorkerHostTests
{
    [Fact]
    public void Given_no_configuration_When_the_host_is_built_Then_the_whole_graph_resolves()
    {
        using IHost host = WorkerHost.Build([]);

        host.Services.GetRequiredService<JobRunner>().ShouldNotBeNull();
        host.Services.GetRequiredService<WorkerSettings>().ConvertCli.ShouldBe(WorkerSettings.DefaultCli);
        host.Services.GetRequiredService<ICliRunner>().ShouldBeOfType<CliRunner>();
        host.Services.GetRequiredService<IPlaygroundMetrics>().ShouldBeOfType<PlaygroundMeter>();
        host.Services.GetRequiredService<IOpsAlerter>().ShouldBeOfType<LoggingOpsAlerter>();
        host.Services.GetRequiredService<TimeProvider>().ShouldBe(TimeProvider.System);

        // Steps 5, 6 (artefacts), 8 and the §3.1 corpus copy. The rest of this suite substitutes the
        // seam, so this is the row that holds the DEPLOYED registration to the real publisher.
        host.Services.GetRequiredService<IJobOutputs>().ShouldBeOfType<JobOutputs>();

        // Two, and the FS-16 §9 queue-depth poll is the second: it is independent of the consumer,
        // so a worker whose queue cannot be read still records every metric a finished job produces.
        // Two is the NO-ENDPOINT shape, which is this row's "no configuration" and not a revision's:
        // with PLAY_OTEL_ENDPOINT set the OpenTelemetry publisher makes three, and
        // OtlpExporterWiringTests is where that shape is held.
        host.Services.GetServices<IHostedService>().Select(service => service.GetType())
            .ShouldBe([typeof(ConversionWorker), typeof(QueueDepthMonitor)], ignoreOrder: true);
    }

    [Fact]
    public async Task Given_no_storage_connection_When_any_storage_member_is_called_Then_all_seven_explain_themselves()
    {
        // All seven, not one. The point of a throwing stub over an absent registration is that the
        // state of the service is legible from its own output; a member that fell through to a silent
        // success — a status document that went nowhere, a download that left an empty file, a corpus
        // copy that never happened — would be worse than the "unable to resolve service" this shape
        // exists to avoid.
        //
        // WHICH port resolves for which configuration is StorageSettingsTests' subject; this row is
        // about the unconfigured one being complete.
        using IHost host = WorkerHost.Build([]);

        UnconfiguredStorage storage = host.Services.GetRequiredService<UnconfiguredStorage>();
        var lease = new QueueMessageLease("m", "r", "{}", 1);

        Should.Throw<NotSupportedException>(() => storage.ReceiveAsync(CancellationToken.None));
        Should.Throw<NotSupportedException>(() => storage.DeleteAsync(lease, CancellationToken.None));
        Should.Throw<NotSupportedException>(() => storage.DownloadAsync("uploads/x/in.xlsx", "in.xlsx", CancellationToken.None));
        Should.Throw<NotSupportedException>(() => storage.WriteAsync("results/x/status.json", default, CancellationToken.None));
        Should.Throw<NotSupportedException>(() => storage.UploadAsync("results/x/out.pdf", "out.pdf", CancellationToken.None));
        Should.Throw<NotSupportedException>(() => storage.CopyAsync("xlsx/x", "in.xlsx", CancellationToken.None));
        Should.Throw<NotSupportedException>(() => storage.SendAsync("{}", CancellationToken.None));

        // Seven and not eight: the FS-16 §9 depth read is the one member that answers instead of
        // throwing, because it is polled on a timer and "no adapter" and "the read failed" are the
        // same fact to a gauge — nobody can say how deep the queue is. A throw here would be a
        // warning every fifteen seconds saying what this type says once.
        (await storage.ApproximateDepthAsync(CancellationToken.None)).ShouldBeNull();
    }

    [Fact]
    public void Given_no_adapter_yet_When_the_two_B2_05_ports_resolve_Then_they_are_the_same_explaining_stub()
    {
        // The FS-16 §7 queue and the §3.1 corpus inbox are separate ports because they are separate
        // capabilities, and they resolve to one instance for the same reason the other two do: until
        // their adapters land the service is legible about why it cannot run. B2-04b replaced the
        // other two, so these are the registrations AddStorage keeps in every configuration.
        using IHost host = WorkerHost.Build([]);

        host.Services.GetRequiredService<IEmailQueue>().ShouldBeOfType<UnconfiguredStorage>();
        host.Services.GetRequiredService<ICorpusInbox>()
            .ShouldBeSameAs(host.Services.GetRequiredService<IEmailQueue>());
    }

    [Theory]
    [InlineData(null, 30)]
    [InlineData("45", 75)]
    public void Given_a_configured_hard_kill_When_the_host_composes_the_publisher_Then_the_thumbnail_child_gets_the_rest_of_the_lease(
        string? configured,
        int expectedSeconds)
    {
        // W-OPEN-4. Step 5 adds a SECOND child process to the same queue lease and FS-16 bounds neither
        // the pair nor the C3 line (which carries no --timeout, so the CLI's own FS-10 §2 default of
        // 300 s applies). Two children at the full 90 s hard kill would take 180 s against a 120 s
        // visibility timeout — the two-replicas-one-job race the timeout exists to prevent. So the
        // conversion keeps its FS-16 budget and the thumbnails get what is left.
        //
        // Read off the field for the same reason the row above does: making a child outlive the kill
        // needs PLAY_STUB_SLEEP_MS, and the host-composed runner's allow-list correctly refuses it.
        using IHost host = WorkerHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(
                [new KeyValuePair<string, string?>(WorkerSettings.HardKillSecondsKey, configured)]));

        var publisher = (JobOutputs)host.Services.GetRequiredService<IJobOutputs>();

        var thumbnailCli = (CliRunner)typeof(JobOutputs)
            .GetField("_thumbnailCli", BindingFlags.Instance | BindingFlags.NonPublic)
            .ShouldNotBeNull("JobOutputs no longer stores its runner in _thumbnailCli; update this row")
            .GetValue(publisher)
            .ShouldNotBeNull();

        // Not the runner the container registers for the conversion: a shared instance would give the
        // thumbnail child the conversion's full budget and put the pair outside the lease.
        thumbnailCli.ShouldNotBeSameAs(host.Services.GetRequiredService<ICliRunner>());

        typeof(CliRunner)
            .GetField("_hardKill", BindingFlags.Instance | BindingFlags.NonPublic)
            .ShouldNotBeNull()
            .GetValue(thumbnailCli)
            .ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Fact]
    public void Given_a_malformed_setting_When_the_host_is_built_Then_the_boot_fails()
    {
        // Not the first job: the revision. This is the whole reason WorkerSettings.Read runs before
        // builder.Build().
        Should.Throw<InvalidOperationException>(() => WorkerHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(
                [new KeyValuePair<string, string?>(WorkerSettings.HardKillSecondsKey, "0")])));
    }

    [Fact]
    public void Given_configuration_When_the_host_is_built_Then_the_PLAY_names_are_the_ones_read()
    {
        // The names come from the Bicep seed, so a rename here is a revision that silently keeps its
        // defaults. Asserted through the built host rather than through WorkerSettings.Read directly,
        // because what matters is that the host reads the same configuration the platform writes.
        using IHost host = WorkerHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(
            [
                new KeyValuePair<string, string?>(WorkerSettings.ConvertCliKey, "/opt/a/rendlio"),
                new KeyValuePair<string, string?>(WorkerSettings.DiagnoseCliKey, "/opt/b/rendlio"),
                new KeyValuePair<string, string?>(WorkerSettings.ConversionsQueueKey, "conversions-2"),
                new KeyValuePair<string, string?>(WorkerSettings.PoisonDequeuesKey, "5"),
                new KeyValuePair<string, string?>(WorkerSettings.HardKillSecondsKey, "45"),
                new KeyValuePair<string, string?>(WorkerSettings.WorkRootKey, "/scratch"),
            ]));

        WorkerSettings settings = host.Services.GetRequiredService<WorkerSettings>();
        settings.ConvertCli.ShouldBe("/opt/a/rendlio");
        settings.DiagnoseCli.ShouldBe("/opt/b/rendlio");
        settings.ConversionsQueue.ShouldBe("conversions-2");
        settings.PoisonDequeues.ShouldBe(5);
        settings.HardKill.ShouldBe(TimeSpan.FromSeconds(45));
        settings.WorkRoot.ShouldBe("/scratch");
    }

    [Theory]
    [InlineData(null, 90)]
    [InlineData("45", 45)]
    public void Given_a_configured_hard_kill_When_the_host_composes_the_runner_Then_that_is_what_the_child_is_held_to(
        string? configured,
        int expectedSeconds)
    {
        // WorkerHost registers `new CliRunner(settings.HardKill)` and says why: "the hard kill is a
        // settings value rather than a constructor default, so a revision that moved it moves what the
        // child is actually held to". Nothing checked that. A one-token edit to CliRunner's argument
        // would leave PLAY_HARD_KILL_SECONDS parsing correctly, resolving correctly, and having no
        // effect whatever on a running child — every other row here would stay green.
        //
        // Read off the field rather than timed, and deliberately: making a child outlive the kill needs
        // PLAY_STUB_SLEEP_MS, and the host-composed runner builds its child's environment from an
        // allow-list that (correctly) refuses it. The scrubbing is worth more than a black-box assertion
        // here, so this is the white-box one that fits behind it.
        using IHost host = WorkerHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(
                [new KeyValuePair<string, string?>(WorkerSettings.HardKillSecondsKey, configured)]));

        var runner = (CliRunner)host.Services.GetRequiredService<ICliRunner>();

        FieldInfo field = typeof(CliRunner)
            .GetField("_hardKill", BindingFlags.Instance | BindingFlags.NonPublic)
            .ShouldNotBeNull("CliRunner no longer stores its hard kill in _hardKill; update this row");

        field.GetValue(runner).ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Fact]
    public async Task Given_messages_on_the_queue_When_the_consumer_runs_Then_it_drains_them_one_at_a_time()
    {
        // FS-16 §4's consumer, end to end: two messages, both converted, both deleted. One at a time is
        // the KEDA contract (queueLength: 1, one message per replica) and the memory budget — a replica
        // that took two would exceed the 4 GiB it was given.
        using var scenario = WorkerScenario.Create(
            nameof(Given_messages_on_the_queue_When_the_consumer_runs_Then_it_drains_them_one_at_a_time));

        const string SecondJobId = "1f2b3c4d-5e6f-4a1e-9d7e-5f479f3c2d84";
        scenario.PutInput(JobMessages.JobId);
        scenario.PutInput(SecondJobId);
        scenario.Queue.Enqueue(JobMessages.Body());
        scenario.Queue.Enqueue(JobMessages.Body(jobId: SecondJobId));

        await RunConsumerUntilAsync(scenario, () => scenario.Queue.Deleted.Count == 2);

        scenario.Queue.Deleted.Count.ShouldBe(2);
        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        scenario.Status(SecondJobId).GetProperty("status").GetString().ShouldBe(JobStatus.Done);
    }

    [Fact]
    public async Task Given_a_receive_that_throws_When_the_consumer_runs_Then_it_keeps_going()
    {
        // A consumer that died on a transient storage fault would stop the queue draining at all, and
        // every FS-16 §4 retry mechanism assumes it is still running.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_receive_that_throws_When_the_consumer_runs_Then_it_keeps_going));

        scenario.PutInput(JobMessages.JobId);
        scenario.Queue.FailNextReceive = new IOException("the queue endpoint blinked");
        scenario.Queue.Enqueue(JobMessages.Body());

        await RunConsumerUntilAsync(scenario, () => scenario.Queue.Deleted.Count == 1);

        scenario.Queue.Deleted.ShouldHaveSingleItem();
        scenario.Logs.Lines.ShouldContain(
            line => line.Contains("could not receive", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_job_that_fails_outside_the_CLI_When_the_consumer_handles_it_Then_the_message_is_left_and_an_alert_is_raised()
    {
        // The difference between "storage blipped" and "this job is bad". Nothing writes a status
        // document or deletes the message: the FS-16 §4 visibility timeout redelivers it, and the
        // dequeueCount ladder retires it if the cause persists.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_job_that_fails_outside_the_CLI_When_the_consumer_handles_it_Then_the_message_is_left_and_an_alert_is_raised));

        scenario.Blobs.FailDownload = new IOException("storage is unreachable");
        scenario.Queue.Enqueue(JobMessages.Body());

        await RunConsumerUntilAsync(scenario, () => scenario.Alerts.Alerts.Count == 1);

        scenario.Queue.Deleted.ShouldBeEmpty();

        RecordedAlert alert = scenario.Alerts.Alerts.ShouldHaveSingleItem();
        alert.Summary.ShouldContain("left for redelivery");
        alert.Context["failure"].ShouldBe(nameof(IOException));

        // The exception's TYPE, never its message: a storage exception can carry a blob path.
        alert.Context.Values.ShouldNotContain("storage is unreachable");
    }

    /// <summary>
    /// Starts the consumer, waits for <paramref name="done"/>, then stops it — the same start/stop the
    /// host performs, so <c>ExecuteAsync</c> runs under a real <see cref="BackgroundService"/>
    /// lifetime.
    /// </summary>
    /// <remarks>
    /// Waits on the OUTCOME rather than on the queue emptying: a message is taken off the queue before
    /// its job runs, so "pending is zero" is true while a child process is still going. Polling rather
    /// than a fixed sleep for the usual reason — a fixed sleep is either flaky on a loaded machine or
    /// slow on an idle one.
    /// </remarks>
    private static async Task RunConsumerUntilAsync(WorkerScenario scenario, Func<bool> done)
    {
        using ILoggerFactory loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            builder.AddProvider(scenario.Logs);
        });

        using var consumer = new ConversionWorker(
            scenario.Queue,
            scenario.Runner,
            scenario.Alerts,
            loggerFactory.CreateLogger<ConversionWorker>(),
            idleDelay: TimeSpan.FromMilliseconds(10));

        await consumer.StartAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            for (int attempt = 0; attempt < 800 && !done(); attempt++)
            {
                await Task.Delay(25).ConfigureAwait(false);
            }
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        done().ShouldBeTrue("the consumer did not reach the expected state");
    }
}
