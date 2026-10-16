using System.Globalization;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Email.Diagnostics;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Storage;

namespace Rendlio.Playground.Email.Tests.Fakes;

/// <summary>One <see cref="IMetrics.Count"/> call.</summary>
/// <param name="Name">The metric name.</param>
/// <param name="Value">The count.</param>
/// <param name="Dimensions">The dimensions, or an empty map.</param>
internal sealed record RecordedMetric(string Name, long Value, IReadOnlyDictionary<string, string> Dimensions)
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

    /// <summary>Every <see cref="Count"/> call, in order.</summary>
    internal IReadOnlyList<RecordedMetric> Counts => _counts;

    /// <summary>Every count of one metric name.</summary>
    /// <param name="name">The metric name.</param>
    /// <returns>The matching records, in order.</returns>
    internal IReadOnlyList<RecordedMetric> Named(string name) =>
        [.. _counts.Where(metric => string.Equals(metric.Name, name, StringComparison.Ordinal))];

    /// <inheritdoc />
    public void Count(string name, long value = 1, IReadOnlyDictionary<string, string>? dimensions = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        _counts.Add(new RecordedMetric(name, value, dimensions ?? NoDimensions));
    }
}

/// <summary>
/// An <see cref="IEmailQueue"/> over a list, with an optional failure injected into either verb.
/// </summary>
/// <remarks>
/// A queue and not a stub of one: the drain's dispositions are all statements about what is left on a
/// queue afterwards, so a fake that could not be inspected for what remains would only be able to
/// assert the return value.
/// </remarks>
internal sealed class InMemoryEmailQueue : IEmailQueue
{
    private readonly Queue<QueueMessageLease> _pending = [];
    private readonly List<string> _deleted = [];

    /// <summary>Set to throw from <see cref="ReceiveAsync"/>.</summary>
    internal Exception? ReceiveFailure { get; set; }

    /// <summary>Set to throw from <see cref="DeleteAsync"/>.</summary>
    internal Exception? DeleteFailure { get; set; }

    /// <summary>How many times <see cref="ReceiveAsync"/> was called.</summary>
    internal int Receives { get; private set; }

    /// <summary>The message ids deleted, in order.</summary>
    internal IReadOnlyList<string> Deleted => _deleted;

    /// <summary>The messages still on the queue.</summary>
    internal IReadOnlyList<QueueMessageLease> Remaining => [.. _pending];

    /// <summary>Adds a message.</summary>
    /// <param name="body">The JSON body, already base64-decoded.</param>
    /// <param name="dequeueCount">Which delivery this is; Azure counts from 1.</param>
    /// <returns>This queue, so a test can chain.</returns>
    internal InMemoryEmailQueue Enqueue(string body, long dequeueCount = 1)
    {
        _pending.Enqueue(new QueueMessageLease(
            $"m{(_pending.Count + _deleted.Count + 1).ToString(CultureInfo.InvariantCulture)}",
            "receipt",
            body,
            dequeueCount));
        return this;
    }

    /// <inheritdoc />
    public Task<QueueMessageLease?> ReceiveAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Receives++;

        if (ReceiveFailure is { } failure)
        {
            throw failure;
        }

        return Task.FromResult(_pending.Count == 0 ? null : _pending.Dequeue());
    }

    /// <inheritdoc />
    public Task DeleteAsync(QueueMessageLease lease, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lease);

        cancellationToken.ThrowIfCancellationRequested();

        if (DeleteFailure is { } failure)
        {
            throw failure;
        }

        _deleted.Add(lease.MessageId);
        return Task.CompletedTask;
    }
}

/// <summary>
/// An <see cref="IEmailSender"/> that records what it was handed and answers from a script.
/// </summary>
/// <remarks>
/// The seam for every row about the drain rather than about the provider. It keeps the whole
/// <see cref="OutboundEmail"/> — including the recipient — because "the address reached the sender and
/// nothing else" is exactly what the privacy rows assert.
/// </remarks>
internal sealed class RecordingEmailSender : IEmailSender
{
    private readonly List<OutboundEmail> _sent = [];
    private readonly Func<OutboundEmail, EmailSendResult>? _respond;

    /// <summary>Accepts everything.</summary>
    internal RecordingEmailSender()
    {
    }

    /// <summary>Answers by calling <paramref name="respond"/>, which may throw.</summary>
    /// <param name="respond">Produces the result, or throws.</param>
    /// <exception cref="ArgumentNullException"><paramref name="respond"/> is <see langword="null"/>.</exception>
    internal RecordingEmailSender(Func<OutboundEmail, EmailSendResult> respond)
    {
        ArgumentNullException.ThrowIfNull(respond);
        _respond = respond;
    }

    /// <summary>Every message handed over, in order.</summary>
    internal IReadOnlyList<OutboundEmail> Sent => _sent;

    /// <summary>The one message this scenario sent.</summary>
    /// <returns>It.</returns>
    internal OutboundEmail Single() => _sent.ShouldHaveSingleItem();

    /// <inheritdoc />
    public Task<EmailSendResult> SendAsync(OutboundEmail email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);

        cancellationToken.ThrowIfCancellationRequested();

        if (_respond is not null)
        {
            // Called BEFORE the message is recorded, so a responder that throws records nothing: a
            // failed send must not read as one that happened.
            EmailSendResult scripted = _respond(email);
            _sent.Add(email);
            return Task.FromResult(scripted);
        }

        _sent.Add(email);
        return Task.FromResult(new EmailSendResult("stub-provider-id", new DateTimeOffset(
            2026,
            8,
            25,
            9,
            15,
            0,
            TimeSpan.Zero)));
    }
}

/// <summary>
/// An <see cref="ILoggerProvider"/> that keeps every rendered line, so the FS-16 §7 privacy rule can be
/// asserted against what this job would actually write rather than against a reading of the code.
/// </summary>
/// <remarks>
/// Renders through the same formatter the real providers use, so a value that reaches a log through a
/// message template — not only through a literal — is caught.
/// </remarks>
internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    private readonly List<string> _lines = [];

    /// <summary>Every line written, in order, as <c>Category|Level|message|exception type</c>.</summary>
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

            // The exception's MESSAGE as well as its type, deliberately: an exception raised while
            // handling a message is exactly where a body or an address could leak, and a recorder that
            // dropped the message would make the privacy rows weaker than the thing they check.
            _provider.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{_category}|{logLevel}|{formatter(state, exception)}|{exception?.GetType().Name ?? "-"}|{exception?.Message ?? "-"}"));
        }
    }
}
