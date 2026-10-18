using Azure.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Email.Diagnostics;
using Rendlio.Playground.Email.Jobs;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Storage;
using Rendlio.Playground.Email.Tests.Fakes;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// The DEPLOYED composition — the graph <c>Program.cs</c> runs, not a rebuilt approximation of it.
/// </summary>
/// <remarks>
/// Every other class in this suite substitutes the two seams a deployment fills. These rows are what stop
/// that substitution from hiding a host that composes something else: they resolve out of the real
/// container and assert the concrete types.
/// </remarks>
public sealed class HostCompositionTests
{
    [Fact]
    public void The_host_composes_the_real_Postmark_adapter_and_the_FS16_settings()
    {
        using IHost host = Build();

        host.Services.GetRequiredService<IEmailSender>().ShouldBeOfType<PostmarkEmailSender>();
        host.Services.GetRequiredService<IMetrics>().ShouldBeOfType<LoggingMetrics>();
        host.Services.GetRequiredService<EmailJobSettings>().EmailsQueue.ShouldBe("emails");
        host.Services.GetRequiredService<EmailDrain>().ShouldNotBeNull();
    }

    [Fact]
    public void The_queue_port_is_the_throwing_stub_when_no_storage_is_configured()
    {
        // Not a hole in the composition — a registration that says what is missing and why. An
        // unregistered dependency would fail as an InvalidOperationException naming an interface, which
        // reads like a wiring bug rather than a configuration one.
        using IHost host = Build();

        IEmailQueue queue = host.Services.GetRequiredService<IEmailQueue>();
        queue.ShouldBeOfType<UnconfiguredEmailQueue>();

        NotSupportedException failure = Should.Throw<NotSupportedException>(
            () => { _ = queue.ReceiveAsync(CancellationToken.None); });

        // The message names both settings and the grant, because those are the three things an operator
        // reading one line of an execution log needs in order to fix it.
        failure.Message.ShouldContain(EmailJobSettings.StorageAccountKey);
        failure.Message.ShouldContain(EmailJobSettings.StorageEmulatorKey);
        failure.Message.ShouldContain("Storage Queue Data Message Processor");
    }

    [Fact]
    public void An_account_name_composes_the_Azure_adapter_over_the_managed_identity()
    {
        // The deployed shape, and the row that would have caught a widening that landed without a
        // registration to consume it. No token is requested: DefaultAzureCredential probes its chain on
        // the first REQUEST, not on construction, and nothing here sends one — so this reaches no
        // network on whoever's machine runs the suite.
        using IHost host = Build(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "not-a-real-token",
            [EmailJobSettings.StorageAccountKey] = "placeholderstorage",
        });

        host.Services.GetRequiredService<IEmailQueue>().ShouldBeOfType<AzureEmailQueue>();

        // Azure.Core's, not Azure.Identity's. Both assemblies ship the type since Azure.Core 1.62.0 and
        // referencing both makes every use CS0433 (ADR-009), so this asserts on the full name rather
        // than with typeof — which is what makes the row survive the day someone adds the package.
        host.Services.GetRequiredService<TokenCredential>().GetType().FullName
            .ShouldBe("Azure.Identity.DefaultAzureCredential");
    }

    [Fact]
    public void The_deployed_adapter_is_held_to_the_visibility_timeout_and_the_queue_the_settings_name()
    {
        // What the composition passes the adapter is the point of stating it there rather than reaching
        // into the static from inside it. A lease shorter than a send is the duplicate FS-16 §7 rules
        // out, so the number is load-bearing and this is the only place it is chosen.
        EmailJobSettings.VisibilityTimeout.ShouldBe(TimeSpan.FromSeconds(90));

        // And it must clear the Postmark client timeout with room for the delete that follows. Asserted
        // as an inequality against the sender's own bound rather than as a second literal: the two move
        // together or the derivation on the constant stops being true.
        EmailJobSettings.VisibilityTimeout.ShouldBeGreaterThan(PostmarkEmailSender.RequestTimeout);

        using IHost host = Build(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "not-a-real-token",
            [EmailJobSettings.StorageEmulatorKey] = "UseDevelopmentStorage=true",
            [EmailJobSettings.EmailsQueueKey] = "a-different-queue",
        });

        host.Services.GetRequiredService<IEmailQueue>().ShouldBeOfType<AzureEmailQueue>();
        host.Services.GetRequiredService<EmailJobSettings>().EmailsQueue.ShouldBe("a-different-queue");
    }

    [Fact]
    public void An_ambient_storage_export_cannot_decide_a_row_because_the_suite_floors_both_keys()
    {
        // The row that pins HostConfiguration.WithoutAmbientSettings, because nothing else in the suite
        // can see the floor working: on a clean machine every row passes with or without it, and the one
        // that fails without it fails on whoever's machine exports PLAY_STORAGE_ACCOUNT.
        //
        // The developer's environment is modelled rather than mutated. Host.CreateApplicationBuilder has
        // already added the environment-variable provider by the time `configure` runs, so a source
        // added FIRST here sits in exactly the place that provider does — beneath everything the suite
        // layers on top. Setting a real environment variable would be the other way to write this, and
        // it would leak into every host this assembly's other classes build in parallel.
        using IHost host = EmailJobHost.Build(
            [],
            configuration => configuration
                .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    [EmailJobSettings.StorageAccountKey] = "placeholderstorage",
                })
                .AddInMemoryCollection(HostConfiguration.WithoutAmbientSettings(
                    new Dictionary<string, string?>(StringComparer.Ordinal)
                    {
                        [EmailJobSettings.PostmarkServerTokenKey] = "not-a-real-token",
                        [EmailJobSettings.StorageEmulatorKey] = "UseDevelopmentStorage=true",
                    })),
            builder => builder.Logging.ClearProviders());

        // Without the floor this row does not reach an assertion at all: Read refuses a boot that has
        // both shapes set, so a row whose subject is the emulator dies on the account it never named.
        EmailJobSettings settings = host.Services.GetRequiredService<EmailJobSettings>();
        settings.StorageAccount.ShouldBeNull();
        settings.StorageEmulator.ShouldBe("UseDevelopmentStorage=true");
        host.Services.GetRequiredService<IEmailQueue>().ShouldBeOfType<AzureEmailQueue>();
    }

    [Fact]
    public void The_emulator_branch_composes_the_adapter_without_resolving_the_managed_identity()
    {
        // What EmailStorageClients.Queues' remarks claim, made a row. The credential arrives as a
        // factory, so the developer-loop branch never asks the container for one — and "never asked" is
        // otherwise unobservable, so it is asserted from both sides with a registration that throws when
        // it is resolved. The override lands after the host's own because configureServices runs last.
        static void Unresolvable(HostApplicationBuilder builder) =>
            builder.Services.AddSingleton<TokenCredential>(
                static _ => throw new InvalidOperationException("no credential is resolvable in this row"));

        using IHost emulator = Build(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "not-a-real-token",
                [EmailJobSettings.StorageEmulatorKey] = "UseDevelopmentStorage=true",
            },
            Unresolvable);

        emulator.Services.GetRequiredService<IEmailQueue>().ShouldBeOfType<AzureEmailQueue>();

        using IHost account = Build(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "not-a-real-token",
                [EmailJobSettings.StorageAccountKey] = "placeholderstorage",
            },
            Unresolvable);

        // And the other side: the deployed branch does resolve it, so the factory is lazy rather than
        // dead. A row that only checked the emulator side would pass if the credential were never used.
        Should.Throw<InvalidOperationException>(() => account.Services.GetRequiredService<IEmailQueue>())
            .Message.ShouldBe("no credential is resolvable in this row");
    }

    [Fact]
    public void One_drain_instance_serves_the_whole_execution_so_its_dedupe_scope_is_the_job_run()
    {
        // FS-16 §7's one-email-per-job rule is enforced over a set held by the drain, so "within the job
        // run" is only true if the container hands out one instance.
        using IHost host = Build();

        host.Services.GetRequiredService<EmailDrain>()
            .ShouldBeSameAs(host.Services.GetRequiredService<EmailDrain>());
    }

    [Fact]
    public void A_missing_provider_token_fails_the_build_rather_than_the_first_message()
    {
        // Read before Build, so a revision that forgot the Key Vault reference never reaches the queue.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () =>
            {
                using IHost unused = EmailJobHost.Build([], configuration => configuration.AddInMemoryCollection(
                    HostConfiguration.WithoutAmbientSettings(
                        new Dictionary<string, string?> { [EmailJobSettings.PostmarkServerTokenKey] = null })));
            });

        failure.Message.ShouldContain(EmailJobSettings.PostmarkServerTokenKey);
    }

    [Fact]
    public void A_malformed_sender_fails_the_build()
    {
        Should.Throw<InvalidOperationException>(() =>
        {
            using IHost unused = Build(new Dictionary<string, string?>
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "token",
                [EmailJobSettings.FromKey] = "playground@not-the-verified-domain.example",
            });
        });
    }

    [Fact]
    public async Task Build_and_run_refuse_null_arguments()
    {
        Should.Throw<ArgumentNullException>(() =>
        {
            using IHost unused = EmailJobHost.Build(null!);
        });

        // RunAsync is an async method, so its guard surfaces on the returned task rather than at the call.
        await Should.ThrowAsync<ArgumentNullException>(() => EmailJobHost.RunAsync((IHost)null!));
        await Should.ThrowAsync<ArgumentNullException>(() => EmailJobHost.RunAsync((string[])null!));
    }

    [Fact]
    public async Task RunAsync_drains_the_substituted_queue_and_returns_the_exit_code()
    {
        // The whole process, end to end, over the deployed graph with only the two seams replaced — which
        // is the closest this suite gets to what an ACA Job execution does.
        RecordingEmailSender sender = new();
        InMemoryEmailQueue queue = new();
        queue.Enqueue(Messages.ProducerExample);

        using IHost host = Build(services: builder =>
        {
            builder.Services.AddSingleton<IEmailQueue>(queue);
            builder.Services.AddSingleton<IEmailSender>(sender);
        });

        int exitCode = await EmailJobHost.RunAsync(host);

        exitCode.ShouldBe(DrainOutcome.Success);
        sender.Sent.ShouldHaveSingleItem().To.ShouldBe(Messages.Recipient);
        queue.Deleted.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task RunAsync_reports_a_failure_when_the_queue_cannot_be_read()
    {
        InMemoryEmailQueue queue = new() { ReceiveFailure = new InvalidOperationException("unreachable") };

        using IHost host = Build(services: builder =>
            builder.Services.AddSingleton<IEmailQueue>(queue));

        int exitCode = await EmailJobHost.RunAsync(host);

        exitCode.ShouldBe(DrainOutcome.Failure);
    }

    [Fact]
    public async Task The_entry_point_returns_an_exit_code_rather_than_letting_anything_escape()
    {
        // The overload Program.cs calls, run with no configuration injected — so it takes whichever
        // unresolved path this machine gives it: a refused POSTMARK_SERVER_TOKEN, or a host that built and
        // then met the queue port with no adapter. Both must END, with a code.
        //
        // Measured, not assumed. Letting the settings refusal escape ended the container on a SIGNAL —
        // `docker run` reported 139 — and an operator reading an ACA Job execution would see a segfault
        // where the truth is a missing setting. The exit code is the whole contract with the platform, so
        // there is no path on which this may throw instead.
        int exitCode = await EmailJobHost.RunAsync([]);

        exitCode.ShouldBe(DrainOutcome.Failure);
    }

    [Fact]
    public void Deleting_through_the_unconfigured_queue_refuses_with_the_same_explanation()
    {
        // Both verbs, not just the one the drain reaches first. A DeleteAsync that quietly returned a
        // completed task would make the port look half-implemented: the drain would report a clean
        // execution for messages it never removed.
        using IHost host = Build();

        IEmailQueue queue = host.Services.GetRequiredService<IEmailQueue>();

        NotSupportedException failure = Should.Throw<NotSupportedException>(
            () => { _ = queue.DeleteAsync(new QueueMessageLease("m1", "receipt", "{}", 1), CancellationToken.None); });
        failure.Message.ShouldBe(UnconfiguredEmailQueue.Explanation);
    }

    [Fact]
    public async Task A_failure_the_drain_could_not_absorb_is_still_an_exit_code_and_the_host_still_stops()
    {
        // The backstop in EmailJobHost.RunAsync, which nothing else in this suite reaches. EmailDrain
        // handles a broken queue and a refused send itself; what it does NOT wrap is the recording that
        // follows an accepted send, so a metrics port that threw would take the whole drain with it.
        //
        // The claim being pinned is the platform contract, not the metric: whatever escapes, the process
        // RETURNS A CODE rather than dying on a signal — an operator reading an ACA Job execution must
        // not see a segfault where the truth is a bug — and the host is stopped either way, because on
        // this path the log is the only record of what happened and an unflushed pipeline loses it.
        using RecordingLoggerProvider logs = new();
        InMemoryEmailQueue queue = new();
        queue.Enqueue(Messages.ProducerExample);

        using IHost host = Build(services: builder =>
        {
            builder.Logging.AddProvider(logs);
            builder.Services.AddSingleton<IEmailQueue>(queue);
            builder.Services.AddSingleton<IEmailSender>(new RecordingEmailSender());
            builder.Services.AddSingleton<IMetrics>(new ThrowingMetrics());
        });

        int exitCode = await EmailJobHost.RunAsync(host);

        exitCode.ShouldBe(DrainOutcome.Failure);
        host.Services.GetRequiredService<IHostApplicationLifetime>()
            .ApplicationStopped.IsCancellationRequested
            .ShouldBeTrue("the stop is in a finally so a drain that threw still flushes the log");
        logs.Lines.ShouldContain(
            line => line.Contains("job execution failed", StringComparison.Ordinal),
            "the failure is logged rather than swallowed on the way to the exit code");
    }

    [Fact]
    public void Nothing_in_the_host_is_a_hosted_service()
    {
        // An ACA Job drains once and exits; a BackgroundService would have to stop the application to end
        // the run and would have nowhere to put the exit code the platform reads.
        using IHost host = Build();

        host.Services.GetServices<IHostedService>()
            .ShouldNotContain(service => service is BackgroundService);
    }

    /// <summary>
    /// An <see cref="IMetrics"/> that fails, standing in for anything the drain does not wrap.
    /// </summary>
    private sealed class ThrowingMetrics : IMetrics
    {
        public void Count(string name, long value = 1, IReadOnlyDictionary<string, string>? dimensions = null) =>
            throw new InvalidOperationException("the metrics port failed");
    }

    /// <summary>
    /// Builds the deployed host over an explicit configuration.
    /// </summary>
    /// <remarks>
    /// The in-memory source is applied by <c>configure</c>, which the host layers LAST — so a developer
    /// machine with <c>POSTMARK_SERVER_TOKEN</c> or a <c>PLAY_*</c> value exported cannot decide a row.
    /// That only holds for keys the source actually names, which is what
    /// <see cref="HostConfiguration.WithoutAmbientSettings"/> is for: the caller's values go over a floor
    /// that names all five <c>PLAY_*</c> settings, so a row that configures one of them is not silently
    /// accepting the environment's answer for the other four. The missing-token row relies on the same
    /// mechanism from the other side: a provider that holds the key with a null value shadows the
    /// environment provider beneath it.
    /// </remarks>
    private static IHost Build(
        Dictionary<string, string?>? values = null,
        Action<HostApplicationBuilder>? services = null)
    {
        Dictionary<string, string?> configured = HostConfiguration.WithoutAmbientSettings(
            values ?? new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "not-a-real-token",
            });

        return EmailJobHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(configured),
            builder =>
            {
                // Keep the suite's own output quiet; the rows that read log lines use the drain directly.
                builder.Logging.ClearProviders();
                services?.Invoke(builder);
            });
    }
}
