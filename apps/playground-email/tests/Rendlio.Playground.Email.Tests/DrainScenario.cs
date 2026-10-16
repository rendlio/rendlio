using Microsoft.Extensions.Logging;
using Rendlio.Playground.Email.Jobs;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Tests.Fakes;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// One <see cref="EmailDrain"/>, wired over an in-memory queue and a substituted provider.
/// </summary>
/// <remarks>
/// <para>The drain under test is the real one, and so is the template it renders through — the only
/// substitutions are the two seams a deployment fills: the queue port (whose Azure adapter is the
/// M1-queue dependency item) and the <see cref="IEmailSender"/>. That is deliberate: every claim in
/// FS-16 §7 is either about what goes on the wire to the provider or about what is left on the queue
/// afterwards, and both are only observable at those two seams.</para>
/// <para>A fresh drain per scenario, because a drain's dedupe set is scoped to one job execution and a
/// shared instance would make the second row in a class see the first row's job ids.</para>
/// </remarks>
internal sealed class DrainScenario : IDisposable
{
    private readonly ILoggerFactory _loggerFactory;

    private DrainScenario(
        EmailJobSettings settings,
        InMemoryEmailQueue queue,
        RecordingEmailSender sender,
        RecordingMetrics metrics,
        RecordingLoggerProvider logs,
        ILoggerFactory loggerFactory,
        EmailDrain drain)
    {
        Settings = settings;
        Queue = queue;
        Sender = sender;
        Metrics = metrics;
        Logs = logs;
        _loggerFactory = loggerFactory;
        Drain = drain;
    }

    /// <summary>The settings this scenario runs under.</summary>
    internal EmailJobSettings Settings { get; }

    /// <summary>The FS-16 §7 <c>emails</c> queue.</summary>
    internal InMemoryEmailQueue Queue { get; }

    /// <summary>Every message handed to the provider.</summary>
    internal RecordingEmailSender Sender { get; }

    /// <summary>Every metric the execution emitted.</summary>
    internal RecordingMetrics Metrics { get; }

    /// <summary>Every log line the execution wrote.</summary>
    internal RecordingLoggerProvider Logs { get; }

    /// <summary>The drain under test.</summary>
    internal EmailDrain Drain { get; }

    /// <summary>Creates a scenario.</summary>
    /// <param name="sender">
    /// The provider seam. A <see cref="RecordingEmailSender"/> that accepts everything unless the row is
    /// about a send that fails.
    /// </param>
    /// <param name="poisonDequeues">The retirement threshold; FS-16 §4's 3 when omitted.</param>
    /// <param name="from">The envelope sender; the settings default when omitted.</param>
    /// <returns>The scenario, to be disposed by the caller.</returns>
    internal static DrainScenario Create(
        RecordingEmailSender? sender = null,
        int? poisonDequeues = null,
        string? from = null)
    {
        var settings = EmailJobSettings.ForTests(
            "not-a-real-token",
            poisonDequeues: poisonDequeues,
            from: from);

        RecordingLoggerProvider logs = new();
        ILoggerFactory loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            builder.AddProvider(logs);
        });

        InMemoryEmailQueue queue = new();
        RecordingEmailSender provider = sender ?? new RecordingEmailSender();
        RecordingMetrics metrics = new();

        EmailDrain drain = new(
            settings,
            queue,
            provider,
            metrics,
            loggerFactory.CreateLogger<EmailDrain>());

        return new DrainScenario(settings, queue, provider, metrics, logs, loggerFactory, drain);
    }

    /// <summary>Drains the queue once.</summary>
    /// <param name="cancellationToken">The host's token.</param>
    /// <returns>What the execution did.</returns>
    internal Task<DrainOutcome> RunAsync(CancellationToken cancellationToken = default) =>
        Drain.RunAsync(cancellationToken);

    /// <inheritdoc />
    public void Dispose() => _loggerFactory.Dispose();
}
