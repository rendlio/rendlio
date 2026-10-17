using Azure.Core;
using Azure.Identity;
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

namespace Rendlio.Playground.Worker;

/// <summary>
/// Composes the FS-16 converter worker. <c>Program.cs</c> runs what this builds, and so does the test
/// suite — the deployed composition and the tested composition are the same code, not two copies.
/// </summary>
/// <remarks>
/// <para>A .NET generic host with one hosted service and no HTTP surface. FS-16's container hardening
/// gives it internal ingress only and a read-only root filesystem; nothing here listens on a port, and
/// nothing here writes outside <see cref="WorkerSettings.WorkRoot"/>.</para>
/// <para>The Microsoft.Extensions.Hosting types arrive through a <c>FrameworkReference</c> on the
/// ASP.NET Core shared framework rather than a package — see the project file for why, and for the one
/// consequence that reaches the Dockerfile.</para>
/// <para>Two hosted services, not one: the FS-16 §4 consumer, and the §9 queue-depth poll. The
/// second is registered by <see cref="Diagnostics.WorkerTelemetry"/> and is independent of the
/// first — a worker whose queue cannot be read still reports every metric a finished job produces,
/// and a worker with no OTLP endpoint still records all of them.</para>
/// </remarks>
internal static class WorkerHost
{
    /// <summary>Builds the worker.</summary>
    /// <param name="args">Process arguments, passed through to the host builder.</param>
    /// <param name="configure">
    /// Optional extra configuration, applied BEFORE the settings are read so a test can supply the
    /// <c>PLAY_*</c> values under test — and so it exercises the same fail-the-boot path a malformed
    /// revision setting takes. Nothing in the deployed path passes it.
    /// </param>
    /// <param name="configureServices">
    /// Optional extra composition, applied last so it wins. The suite uses it to substitute the two
    /// storage ports — the same seam <see cref="AddStorage"/> fills with Azure clients — so the
    /// hermetic rows drive the shipped graph; nothing in the deployed path passes it.
    /// </param>
    /// <returns>The built host, not yet started.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A <c>PLAY_*</c> setting is malformed.</exception>
    internal static IHost Build(
        string[] args,
        Action<IConfigurationBuilder>? configure = null,
        Action<HostApplicationBuilder>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(args);

        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,

            // The worker reads no file from the content root — there is no appsettings.json, and there
            // is not meant to be one: every setting is a PLAY_* environment variable, which is what an
            // ACA revision supplies. Pinning the content root to the assembly's own directory keeps
            // that true whatever the container's working directory happens to be, and matters more
            // here than in the API because this process changes its children's working directory.
            ContentRootPath = AppContext.BaseDirectory,
        });

        configure?.Invoke(builder.Configuration);

        // Read before Build, so a malformed value fails the revision rather than the first job.
        var settings = WorkerSettings.Read(builder.Configuration);
        var telemetry = PlaygroundTelemetrySettings.Read(builder.Configuration);

        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton(TimeProvider.System);

        builder.Services.AddSingleton<IOpsAlerter, LoggingOpsAlerter>();

        // The hard kill is a settings value rather than a constructor default, so a revision that
        // moved it moves what the child is actually held to.
        builder.Services.AddSingleton<ICliRunner>(_ => new CliRunner(settings.HardKill));

        // Steps 5, 6 (artefacts), 8 and the §3.1 corpus copy. Its CLI runner is NOT the one registered
        // above: the step 5 child shares the conversion's queue lease, so it gets what the visibility
        // timeout has left rather than a second full hard kill — see WorkerSettings.ThumbnailHardKill.
        builder.Services.AddSingleton<IJobOutputs>(services => new JobOutputs(
            settings,
            new CliRunner(settings.ThumbnailHardKill),
            services.GetRequiredService<IJobBlobStore>(),
            services.GetRequiredService<IEmailQueue>(),
            services.GetRequiredService<ICorpusInbox>(),
            services.GetRequiredService<ILogger<JobOutputs>>()));

        AddStorage(builder.Services, settings);

        // The FS-16 §9 recorder, the queue-depth poll and — when PLAY_OTEL_ENDPOINT is set — the
        // OTLP exporter. After the storage ports, because the depth poll resolves IJobQueue.
        WorkerTelemetry.Add(builder.Services, telemetry);

        builder.Services.AddSingleton<JobRunner>();
        builder.Services.AddHostedService(services => new ConversionWorker(
            services.GetRequiredService<IJobQueue>(),
            services.GetRequiredService<JobRunner>(),
            services.GetRequiredService<IOpsAlerter>(),
            services.GetRequiredService<ILogger<ConversionWorker>>()));

        configureServices?.Invoke(builder);

        return builder.Build();
    }

    /// <summary>
    /// Registers the FS-16 §4 queue and the §6 containers — the Azure clients when a storage
    /// connection is configured, <see cref="UnconfiguredStorage"/> when none is.
    /// </summary>
    /// <remarks>
    /// <para><b>The two ports are registered together or not at all.</b> There is no configuration
    /// that yields a queue without a blob store: both come from one account, and a worker that could
    /// dequeue a job but not write its <c>status.json</c> would take a message off the queue, fail
    /// outside the CLI, and leave it for redelivery — forever, and silently from the submitter's side.
    /// </para>
    /// <para><b><see cref="DefaultAzureCredential"/> comes from <c>Azure.Core</c>.</b> The
    /// <c>Azure.Identity</c> PACKAGE is deliberately not referenced by this project:
    /// <c>Azure.Core</c> — which arrives transitively under both storage packages — carries the
    /// credential types itself, and referencing both would define the type twice and make every use of
    /// it <c>CS0433</c> (measured in an earlier service, since removed). No version is quoted here on
    /// purpose: <c>Directory.Packages.props</c> and <c>apps/README.md</c> say "since 1.62.0", which is
    /// what <c>apps/playground-api</c> resolves, while this project's storage-only graph resolves
    /// <c>1.55.0</c> and compiles against the credential there. The project file records that.</para>
    /// <para><b>The credential is resolved lazily and only on the account-name branch.</b> It is
    /// registered as a service rather than constructed inline so the emulator branch never builds
    /// one — <see cref="DefaultAzureCredential"/>'s constructor probes the environment — and so a
    /// test can substitute one that refuses to hand out a token.</para>
    /// <para><b>The two B2-05 ports get the explaining stub in every configuration.</b> The FS-16 §7
    /// <c>emails</c> queue (<see cref="IEmailQueue"/>) and the §3.1 corpus inbox
    /// (<see cref="ICorpusInbox"/>) have no Azure adapter yet — B2-04b covers the two ports the §4/§5
    /// contract itself needs. They are registered rather than left absent because
    /// <see cref="Outputs.JobOutputs"/> resolves both as required services: without a registration a
    /// CONFIGURED worker would fail to compose at all, and with one the missing capability names
    /// itself at the call it is actually needed on.</para>
    /// </remarks>
    private static void AddStorage(IServiceCollection services, WorkerSettings settings)
    {
        services.AddSingleton<UnconfiguredStorage>();
        services.AddSingleton<IEmailQueue>(provider => provider.GetRequiredService<UnconfiguredStorage>());
        services.AddSingleton<ICorpusInbox>(provider => provider.GetRequiredService<UnconfiguredStorage>());

        if (!settings.HasStorage)
        {
            services.AddSingleton<IJobQueue>(provider => provider.GetRequiredService<UnconfiguredStorage>());
            services.AddSingleton<IJobBlobStore>(provider => provider.GetRequiredService<UnconfiguredStorage>());
            return;
        }

        services.AddSingleton<TokenCredential>(static _ => new DefaultAzureCredential());

        // The visibility timeout is passed rather than read from the static inside the adapter, for
        // the reason the CliRunner registration above gives: what the adapter is actually held to is
        // visible here, and therefore assertable here.
        services.AddSingleton<IJobQueue>(provider => new AzureJobQueue(
            StorageClients.Queues(settings, provider.GetRequiredService<TokenCredential>()),
            settings.ConversionsQueue,
            WorkerSettings.VisibilityTimeout));

        services.AddSingleton<IJobBlobStore>(provider => new AzureJobBlobStore(
            StorageClients.Blobs(settings, provider.GetRequiredService<TokenCredential>())));
    }
}
