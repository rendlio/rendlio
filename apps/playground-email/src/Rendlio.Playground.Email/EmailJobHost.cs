using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Email.Diagnostics;
using Rendlio.Playground.Email.Jobs;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Storage;

namespace Rendlio.Playground.Email;

/// <summary>
/// Composes and runs the FS-16 §1 <c>playground-email</c> ACA Job. <c>Program.cs</c> runs what this
/// builds, and so does the test suite — the deployed composition and the tested composition are the
/// same code, not two copies.
/// </summary>
/// <remarks>
/// <para>A .NET generic host with no hosted service and no HTTP surface. It is here for three things:
/// configuration from the environment, logging, and the console lifetime's SIGTERM handling — which is
/// what makes <see cref="RunAsync(IHost)"/>'s token a real one, because an ACA Job execution that hits
/// its replica timeout is terminated by signal.</para>
/// <para><b>No <c>BackgroundService</c>, deliberately.</b> The converter worker is an ACA <em>app</em>
/// and loops; this is an ACA <em>Job</em> and drains once, so the work is the process rather than
/// something the process hosts. A hosted service would have to stop the application to end the run and
/// would have nowhere to put an exit code, which is the one thing the platform reads.</para>
/// <para>The Microsoft.Extensions.Hosting types arrive through a <c>FrameworkReference</c> on the
/// ASP.NET Core shared framework rather than a package — see the project file for why, and for the one
/// consequence that reaches the Dockerfile.</para>
/// </remarks>
internal static partial class EmailJobHost
{
    /// <summary>Builds the job.</summary>
    /// <param name="args">Process arguments, passed through to the host builder.</param>
    /// <param name="configure">
    /// Optional extra configuration, applied BEFORE the settings are read so a test can supply the
    /// <c>PLAY_*</c> values and the provider token under test — and so it exercises the same
    /// fail-the-boot path a malformed revision setting takes. Nothing in the deployed path passes it.
    /// </param>
    /// <param name="configureServices">
    /// Optional extra composition, applied last so it wins. The suite uses it to substitute the queue
    /// port and the provider adapter, which are exactly the two seams a deployment fills; nothing in the
    /// deployed path passes it, so the graph under test is still the graph that ships.
    /// </param>
    /// <returns>The built host, not yet started.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A setting is missing or malformed.</exception>
    internal static IHost Build(
        string[] args,
        Action<IConfigurationBuilder>? configure = null,
        Action<HostApplicationBuilder>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(args);

        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,

            // This job reads no file from the content root — there is no appsettings.json, and there is
            // not meant to be one: every setting is an environment variable, which is what an ACA Job
            // execution supplies, and the one secret among them is a Key Vault reference. Pinning the
            // content root to the assembly's own directory keeps that true whatever the container's
            // working directory happens to be.
            ContentRootPath = AppContext.BaseDirectory,
        });

        configure?.Invoke(builder.Configuration);

        // Read before Build, so a malformed value or a missing token fails the execution rather than the
        // first message it touches.
        var settings = EmailJobSettings.Read(builder.Configuration);

        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton<IMetrics, LoggingMetrics>();

        // The job's managed identity, and the ONE place it is constructed.
        //
        // DefaultAzureCredential comes from Azure.Core, which absorbed the credential types in 1.62.0 —
        // Azure.Identity is deliberately NOT referenced, because both assemblies then ship
        // Azure.Identity.DefaultAzureCredential and every use of the type becomes CS0433 (measured).
        // See this project's file.
        //
        // Registered lazily, and handed on as a FACTORY rather than as a resolved instance — so it is
        // constructed only where it is used, which is the account-name branch inside
        // EmailStorageClients.Queues. An unconfigured job, an emulator boot and every row in the suite
        // therefore construct none. Constructing it contacts nothing in any case (the chain is probed on
        // the first token request), but it does read the AZURE_* environment, and a job that is talking
        // to Azurite has no reason to.
        builder.Services.AddSingleton<TokenCredential>(static _ => new DefaultAzureCredential());

        if (settings.HasStorage)
        {
            builder.Services.AddSingleton<IEmailQueue>(services => new AzureEmailQueue(
                EmailStorageClients.Queues(
                    services.GetRequiredService<EmailJobSettings>(),

                    // A method group, so the resolution happens inside the branch that needs it rather
                    // than here. HostCompositionTests pins both halves of that with a registration that
                    // throws when it is resolved.
                    services.GetRequiredService<TokenCredential>),
                settings.EmailsQueue,

                // Stated at the composition rather than reached for inside the adapter, so what the
                // deployed job is actually held to is visible — and assertable — here. The derivation
                // for the number is on the constant.
                EmailJobSettings.VisibilityTimeout));
        }
        else
        {
            // No queue to reach. Every call fails with the reason, which is what keeps the state of this
            // service legible from its own output rather than from the platform's diagnostics.
            builder.Services.AddSingleton<IEmailQueue, UnconfiguredEmailQueue>();
        }

        // Its own HttpClient, and it disposes it — see the adapter for why that is the pattern here
        // rather than IHttpClientFactory. Registered by its concrete type behind the port so the
        // container's own disposal releases the client at the end of the execution.
        builder.Services.AddSingleton<IEmailSender>(services =>
            new PostmarkEmailSender(services.GetRequiredService<EmailJobSettings>()));

        // One instance per execution, which is what makes its in-run dedupe set exactly "within the job
        // run" — the scope FS-16 §7's one-email-per-job rule is enforced over.
        //
        // Constructed by hand rather than by the container's activator: every type in this assembly is
        // internal, including the constructors, and the activator only sees public ones. Spelling the
        // dependencies out is also what makes the registration a statement about which four collaborators
        // the deployed drain has.
        builder.Services.AddSingleton(services => new EmailDrain(
            services.GetRequiredService<EmailJobSettings>(),
            services.GetRequiredService<IEmailQueue>(),
            services.GetRequiredService<IEmailSender>(),
            services.GetRequiredService<IMetrics>(),
            services.GetRequiredService<ILogger<EmailDrain>>()));

        configureServices?.Invoke(builder);

        return builder.Build();
    }

    /// <summary>Builds and runs the job.</summary>
    /// <remarks>
    /// <para><b>A configuration refusal exits, it does not crash.</b> Measured, not assumed: letting the
    /// <see cref="InvalidOperationException"/> from <see cref="Build"/> escape ended the container on a
    /// signal — <c>docker run</c> reported 139 — and an operator reading an ACA Job execution's exit code
    /// would see a segfault where the truth is a missing setting. So the refusal is caught, its message
    /// goes to standard error (there is no logging pipeline yet: the host that would carry one is the
    /// thing that failed to build), and the process exits with the same code every other unresolved
    /// outcome uses.</para>
    /// <para>Nothing else is caught here. An <see cref="ArgumentNullException"/> from the guard below is a
    /// programming error and should look like one.</para>
    /// </remarks>
    /// <param name="args">Process arguments.</param>
    /// <returns>The process exit code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
    internal static async Task<int> RunAsync(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        IHost host;
        try
        {
            host = Build(args);
        }
        catch (InvalidOperationException e)
        {
            await Console.Error.WriteLineAsync(e.Message).ConfigureAwait(false);
            return DrainOutcome.Failure;
        }

        using (host)
        {
            return await RunAsync(host).ConfigureAwait(false);
        }
    }

    /// <summary>Runs one drain on an already-built host.</summary>
    /// <remarks>
    /// <para><see cref="IHost.StartAsync"/> is what installs the console lifetime's signal handlers, so
    /// <see cref="IHostApplicationLifetime.ApplicationStopping"/> is the token the drain observes: an
    /// ACA Job execution that reaches its replica timeout is sent SIGTERM, and a drain that ignored it
    /// would be killed mid-send.</para>
    /// <para>The stop is in a <c>finally</c> so a drain that threw still flushes the logging pipeline —
    /// on this path the log is the only record of what happened.</para>
    /// </remarks>
    /// <param name="host">The host from <see cref="Build"/>.</param>
    /// <returns>The process exit code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/>.</exception>
    internal static async Task<int> RunAsync(IHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        await host.StartAsync().ConfigureAwait(false);
        try
        {
            IHostApplicationLifetime lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
            EmailDrain drain = host.Services.GetRequiredService<EmailDrain>();

            DrainOutcome outcome = await drain.RunAsync(lifetime.ApplicationStopping).ConfigureAwait(false);
            return outcome.ExitCode;
        }
        catch (Exception e)
        {
            // The drain itself failed — not a message, and not something the drain already reported.
            // Logged here rather than left to escape as an unhandled exception, because an ACA Job
            // execution's stderr is the only place it would otherwise appear and an unhandled exception
            // on a host that has not stopped can lose buffered log lines.
            ExecutionFailed(host.Services.GetRequiredService<ILogger<EmailDrain>>(), e);
            return DrainOutcome.Failure;
        }
        finally
        {
            await host.StopAsync().ConfigureAwait(false);
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "the playground-email job execution failed")]
    private static partial void ExecutionFailed(ILogger logger, Exception failure);
}
