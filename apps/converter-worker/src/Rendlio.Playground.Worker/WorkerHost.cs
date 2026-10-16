using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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
    /// storage ports, which is exactly the seam B2-04b fills with Azure clients; nothing in the
    /// deployed path passes it, so the graph under test is still the graph that ships.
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

        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton(TimeProvider.System);

        builder.Services.AddSingleton<IMetrics, LoggingMetrics>();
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

        // B2-04b replaces these four. See UnconfiguredStorage for why they are throwing stubs today.
        builder.Services.AddSingleton<UnconfiguredStorage>();
        builder.Services.AddSingleton<IJobQueue>(services => services.GetRequiredService<UnconfiguredStorage>());
        builder.Services.AddSingleton<IJobBlobStore>(services => services.GetRequiredService<UnconfiguredStorage>());
        builder.Services.AddSingleton<IEmailQueue>(services => services.GetRequiredService<UnconfiguredStorage>());
        builder.Services.AddSingleton<ICorpusInbox>(services => services.GetRequiredService<UnconfiguredStorage>());

        builder.Services.AddSingleton<JobRunner>();
        builder.Services.AddHostedService(services => new ConversionWorker(
            services.GetRequiredService<IJobQueue>(),
            services.GetRequiredService<JobRunner>(),
            services.GetRequiredService<IOpsAlerter>(),
            services.GetRequiredService<ILogger<ConversionWorker>>()));

        configureServices?.Invoke(builder);

        return builder.Build();
    }
}
