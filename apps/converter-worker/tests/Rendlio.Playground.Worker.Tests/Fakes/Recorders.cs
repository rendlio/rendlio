using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Diagnostics;
using Rendlio.Playground.Worker.Outputs;

namespace Rendlio.Playground.Worker.Tests.Fakes;

/// <summary>One <see cref="IMetrics.Count"/> or <see cref="IMetrics.Measure"/> call.</summary>
/// <param name="Name">The metric name.</param>
/// <param name="Value">The count or the measurement.</param>
/// <param name="Dimensions">The dimensions, or an empty map.</param>
internal sealed record RecordedMetric(string Name, double Value, IReadOnlyDictionary<string, string> Dimensions)
{
    /// <summary>The value of one dimension, or <see langword="null"/>.</summary>
    /// <param name="name">The dimension name.</param>
    /// <returns>The value.</returns>
    internal string? Dimension(string name) =>
        Dimensions.TryGetValue(name, out string? value) ? value : null;
}

/// <summary>An <see cref="IMetrics"/> that keeps every call.</summary>
internal sealed class RecordingMetrics : IMetrics
{
    private static readonly IReadOnlyDictionary<string, string> NoDimensions =
        new Dictionary<string, string>(StringComparer.Ordinal);

    private readonly List<RecordedMetric> _counts = [];
    private readonly List<RecordedMetric> _measurements = [];

    /// <summary>Every <see cref="Count"/> call, in order.</summary>
    internal IReadOnlyList<RecordedMetric> Counts => _counts;

    /// <summary>Every <see cref="Measure"/> call, in order.</summary>
    internal IReadOnlyList<RecordedMetric> Measurements => _measurements;

    /// <inheritdoc />
    public void Count(string name, long value = 1, IReadOnlyDictionary<string, string>? dimensions = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        _counts.Add(new RecordedMetric(name, value, dimensions ?? NoDimensions));
    }

    /// <inheritdoc />
    public void Measure(string name, double value, IReadOnlyDictionary<string, string>? dimensions = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        _measurements.Add(new RecordedMetric(name, value, dimensions ?? NoDimensions));
    }
}

/// <summary>One <see cref="IOpsAlerter.AlertAsync"/> call.</summary>
/// <param name="Summary">The operator-facing line.</param>
/// <param name="Context">The key/value detail, or an empty map.</param>
internal sealed record RecordedAlert(string Summary, IReadOnlyDictionary<string, string> Context);

/// <summary>An <see cref="IOpsAlerter"/> that keeps every call.</summary>
internal sealed class RecordingOpsAlerter : IOpsAlerter
{
    private static readonly IReadOnlyDictionary<string, string> NoContext =
        new Dictionary<string, string>(StringComparer.Ordinal);

    private readonly List<RecordedAlert> _alerts = [];

    /// <summary>Every alert raised, in order.</summary>
    internal IReadOnlyList<RecordedAlert> Alerts => _alerts;

    /// <inheritdoc />
    public Task AlertAsync(
        string summary,
        IReadOnlyDictionary<string, string>? context = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(summary);

        _alerts.Add(new RecordedAlert(summary, context ?? NoContext));
        return Task.CompletedTask;
    }
}

/// <summary>
/// An <see cref="ILoggerProvider"/> that keeps every rendered line, so the privacy rules can be
/// asserted against what the worker would actually write rather than against a reading of the code.
/// </summary>
/// <remarks>
/// Renders through the same formatter the real providers use, so a value that reaches a log through a
/// message template — not just through a literal — is caught.
/// </remarks>
internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    private readonly List<string> _lines = [];

    /// <summary>Every line written, in order, as <c>Category|Level|message</c>.</summary>
    internal IReadOnlyList<string> Lines
    {
        get
        {
            lock (_lines)
            {
                return [.. _lines];
            }
        }
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Recorder(this, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
        // Nothing to release; the lines outlive the provider on purpose so a test can assert after the
        // host has been disposed.
    }

    private void Add(string line)
    {
        lock (_lines)
        {
            _lines.Add(line);
        }
    }

    private sealed class Recorder : ILogger
    {
        private readonly RecordingLoggerProvider _provider;
        private readonly string _category;

        internal Recorder(RecordingLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);

            // The exception's TYPE, never its message: an exception from a storage client can carry a
            // blob path, and a recorder that swallowed it would make the privacy assertions weaker
            // than the thing they are checking.
            _provider.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{_category}|{logLevel}|{formatter(state, exception)}|{exception?.GetType().Name ?? "-"}"));
        }
    }
}

/// <summary>A <see cref="TimeProvider"/> the test sets, so a status document is an assertion.</summary>
/// <remarks>
/// Hand-written rather than <c>Microsoft.Extensions.TimeProvider.Testing</c>: the whole of it is the
/// few lines below, and this lane's dependency rule asks for an M1-queue item per package.
/// </remarks>
internal sealed class StubTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    /// <summary>Creates a clock reading <paramref name="now"/>.</summary>
    /// <param name="now">The instant to report until it is changed.</param>
    internal StubTimeProvider(DateTimeOffset now)
    {
        _now = now;
    }

    /// <summary>Creates a clock reading an ISO-8601 instant.</summary>
    /// <param name="iso8601">The instant, e.g. <c>2026-08-19T09:15:00Z</c>.</param>
    internal StubTimeProvider(string iso8601)
        : this(DateTimeOffset.Parse(
            iso8601,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal))
    {
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>Moves the clock on.</summary>
    /// <param name="seconds">How far.</param>
    internal void Advance(int seconds) => _now = _now.AddSeconds(seconds);
}

/// <summary>
/// What one <see cref="IJobOutputs.PublishAsync"/> call saw, captured DURING the call.
/// </summary>
/// <remarks>
/// Facts and not paths, deliberately. <see cref="JobArtefacts.WorkDirectory"/> is documented as valid
/// only for the duration of the call — FS-16 §5 step 9 deletes it in the <c>finally</c> immediately
/// afterwards — so a recorder that kept the paths and looked at them later would assert about a
/// directory that no longer exists, and would report "the document was not written" for a worker that
/// wrote it correctly.
/// </remarks>
/// <param name="DocumentPath">
/// <see cref="JobArtefacts.DocumentPath"/> as handed over: <see langword="null"/> for a diagnose job,
/// which writes no document anywhere (FS-16 §3.4).
/// </param>
/// <param name="DocumentExisted">Whether the document was on disk when the call was made.</param>
/// <param name="DocumentPrefix">The document's first bytes as ASCII, or <c>""</c> when there was none.</param>
/// <param name="ReportExisted">Whether <c>report.json</c> was on disk when the call was made.</param>
/// <param name="ExitCode">The exit code the runner passed through.</param>
/// <param name="Pages">The report's <c>pages.count</c>, as the runner read it.</param>
/// <param name="JobId">The job the artefacts belonged to.</param>
internal sealed record PublishedArtefacts(
    string? DocumentPath,
    bool DocumentExisted,
    string DocumentPrefix,
    bool ReportExisted,
    int ExitCode,
    int Pages,
    string JobId);

/// <summary>
/// An <see cref="IJobOutputs"/> that publishes nothing and reports no thumbnails.
/// </summary>
/// <remarks>
/// <para>The default for every row that is about steps 1–4 and 9 rather than about publication. The
/// deployed composition is <c>JobOutputs</c> (asserted by <c>WorkerHostTests</c>), and the rows that are
/// about it wire it explicitly through <see cref="WorkerScenario.Create"/>'s <c>publish</c> flag —
/// otherwise every unrelated row in this suite would start a second child process for thumbnails it
/// does not assert on.</para>
/// <para>It lives here and not in the service because nothing in production registers it: it was
/// <c>Rendlio.Playground.Worker.Outputs.NoJobOutputs</c> until B2-05 filled the seam in.</para>
/// </remarks>
internal sealed class NoJobOutputs : IJobOutputs
{
    /// <inheritdoc />
    public Task<int> PublishAsync(JobArtefacts artefacts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(artefacts);

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(0);
    }

    /// <inheritdoc />
    public Task CompleteAsync(JobCompletion completion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(completion);

        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}

/// <summary>
/// An <see cref="IJobOutputs"/> that records what it was handed and reports a fixed thumbnail count.
/// </summary>
/// <remarks>
/// The count is settable because the FS-16 §5 step 6 <c>done</c> document's <c>thumbnails</c> field is
/// written from this return value: <see cref="NoJobOutputs"/> always answers zero, so a runner that
/// ignored the seam and wrote a literal would look correct against it.
/// </remarks>
internal sealed class RecordingJobOutputs : IJobOutputs
{
    private readonly List<PublishedArtefacts> _published = [];
    private readonly List<JobCompletion> _completed = [];

    /// <summary>Creates the recorder.</summary>
    /// <param name="thumbnails">What to report as the thumbnail count.</param>
    internal RecordingJobOutputs(int thumbnails = 0)
    {
        Thumbnails = thumbnails;
    }

    /// <summary>Every publication, in order.</summary>
    internal IReadOnlyList<PublishedArtefacts> Published => _published;

    /// <summary>Every completion, in order — including the failure paths, which publish nothing.</summary>
    internal IReadOnlyList<JobCompletion> Completed => _completed;

    /// <summary>The count this seam reports for the <c>done</c> document.</summary>
    internal int Thumbnails { get; }

    /// <inheritdoc />
    public Task<int> PublishAsync(JobArtefacts artefacts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(artefacts);

        cancellationToken.ThrowIfCancellationRequested();

        bool documentExisted = artefacts.DocumentPath is { } path && File.Exists(path);
        string prefix = documentExisted
            ? Encoding.ASCII.GetString(ReadPrefix(artefacts.DocumentPath!))
            : string.Empty;

        _published.Add(new PublishedArtefacts(
            artefacts.DocumentPath,
            documentExisted,
            prefix,
            File.Exists(artefacts.ReportPath),
            artefacts.ExitCode,
            artefacts.Pages,
            artefacts.Message.JobId));

        return Task.FromResult(Thumbnails);
    }

    /// <inheritdoc />
    public Task CompleteAsync(JobCompletion completion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(completion);

        cancellationToken.ThrowIfCancellationRequested();

        // The record itself and not a projection of it: everything a row asserts on here is a value —
        // the outcome, the options, the counts. Its WorkDirectory is the one exception and is only a
        // string by the time a row reads it, because step 9's `finally` has deleted what it names.
        _completed.Add(completion);
        return Task.CompletedTask;
    }

    private static byte[] ReadPrefix(string path)
    {
        using FileStream stream = File.OpenRead(path);
        byte[] buffer = new byte[4];
        int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        return buffer[..read];
    }
}

/// <summary>
/// An <see cref="ICliRunner"/> that records the invocation and then runs it for real.
/// </summary>
/// <remarks>
/// <para>A decorator and not a substitute, deliberately. Replacing the runner would test that the
/// mapping maps; wrapping it keeps the child process, the exit code and the report exactly as they
/// were, and adds the one thing the suite could not otherwise see — the argument vector the RUNNER
/// built, as opposed to the one <see cref="CliInvocation"/> can be asked to build.</para>
/// <para>That gap is real: <see cref="CliContractTests"/> calls the helper directly, so nothing else
/// establishes that a convert job's <c>options.pdfa</c> reaches the helper's <c>pdfa</c> parameter, or
/// that a diagnose job is routed to the vector with no <c>-o</c> in it.</para>
/// </remarks>
internal sealed class RecordingCliRunner : ICliRunner
{
    private readonly ICliRunner _inner;
    private readonly List<(string Executable, IReadOnlyList<string> Arguments)> _runs = [];

    /// <summary>Wraps a runner.</summary>
    /// <param name="inner">The real runner; every call is passed through to it.</param>
    internal RecordingCliRunner(ICliRunner inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <summary>Every invocation, in order.</summary>
    internal IReadOnlyList<(string Executable, IReadOnlyList<string> Arguments)> Runs => _runs;

    /// <summary>The one invocation this scenario made.</summary>
    /// <returns>Its argument vector.</returns>
    internal IReadOnlyList<string> SingleVector() => _runs.ShouldHaveSingleItem().Arguments;

    /// <inheritdoc />
    public Task<CliResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        _runs.Add((executable, [.. arguments]));
        return _inner.RunAsync(executable, arguments, workingDirectory, cancellationToken);
    }
}
