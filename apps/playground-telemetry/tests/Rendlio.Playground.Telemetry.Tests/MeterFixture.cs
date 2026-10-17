using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>One measurement, as a listener saw it.</summary>
/// <param name="Instrument">The metric name, e.g. <c>rendlio_play_uploads_total</c>.</param>
/// <param name="Value">What was added or recorded.</param>
/// <param name="Tags">The labels, by name.</param>
internal sealed record RecordedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, string> Tags)
{
    /// <summary>One label's value, or <see langword="null"/> when the measurement had no such label.</summary>
    /// <param name="name">The label name, e.g. <c>reason</c>.</param>
    /// <returns>The value.</returns>
    internal string? Tag(string name) => Tags.TryGetValue(name, out string? value) ? value : null;
}

/// <summary>
/// A <see cref="PlaygroundMeter"/> and a real <see cref="MeterListener"/> watching it.
/// </summary>
/// <remarks>
/// <para><b>The listener, not a fake port.</b> FS-16 §9's contract is the metric names and the label
/// values that reach an exporter, and a fake in front of <see cref="IPlaygroundMetrics"/> would let
/// both be wrong while every assertion passed. The OTLP exporter subscribes to a meter by name and
/// reads exactly what this reads.</para>
/// <para><b>Scoped to this fixture's own meter.</b> A <see cref="Meter"/> is published process-wide
/// and these classes run in parallel, so the listener enables only instruments whose meter carries
/// this fixture's factory as its scope — the identity <see cref="IMeterFactory"/> gives every meter
/// it creates.</para>
/// </remarks>
internal sealed class MeterFixture : IDisposable
{
    private readonly DummyMeterFactory _factory = new();
    private readonly MeterListener _listener = new();
    private readonly Lock _gate = new();
    private readonly List<RecordedMeasurement> _measurements = [];

    /// <summary>Creates the meter and starts listening.</summary>
    /// <param name="logger">
    /// Where the meter reports a refused label value. <see cref="NullLogger{T}"/> unless the case is
    /// about the refusal itself.
    /// </param>
    internal MeterFixture(ILogger<PlaygroundMeter>? logger = null)
    {
        Meter = new PlaygroundMeter(_factory, logger ?? NullLogger<PlaygroundMeter>.Instance);

        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, _factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };

        _listener.SetMeasurementEventCallback<long>(
            (instrument, measurement, tags, _) => Record(instrument, measurement, tags));
        _listener.SetMeasurementEventCallback<double>(Record);
        _listener.Start();
    }

    /// <summary>The recorder under test.</summary>
    internal PlaygroundMeter Meter { get; }

    /// <summary>Every measurement seen so far, in order.</summary>
    internal IReadOnlyList<RecordedMeasurement> All
    {
        get
        {
            lock (_gate)
            {
                return [.. _measurements];
            }
        }
    }

    /// <summary>Every measurement on one metric.</summary>
    /// <param name="instrument">The metric name.</param>
    /// <returns>The measurements, in order.</returns>
    internal IReadOnlyList<RecordedMeasurement> On(string instrument) =>
        [.. All.Where(measurement => measurement.Instrument == instrument)];

    /// <summary>
    /// Drives the observable instruments once, so a gauge reports what it currently holds.
    /// </summary>
    /// <remarks>
    /// The counters and the histogram report on the call; a gauge reports only when something
    /// collects, which in a deployed process is the exporter's own cadence and here is this.
    /// </remarks>
    internal void Collect() => _listener.RecordObservableInstruments();

    /// <summary>Stops listening and disposes the meter.</summary>
    public void Dispose()
    {
        _listener.Dispose();
        Meter.Dispose();
        _factory.Dispose();
    }

    private void Record(
        Instrument instrument,
        double measurement,
        ReadOnlySpan<KeyValuePair<string, object?>> tags,
        object? state = null)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, object?> tag in tags)
        {
            labels[tag.Key] = tag.Value?.ToString() ?? string.Empty;
        }

        lock (_gate)
        {
            _measurements.Add(new RecordedMeasurement(instrument.Name, measurement, labels));
        }
    }
}

/// <summary>Runs one body on several threads that all start at the same instant.</summary>
/// <remarks>
/// <para><b>Real threads and a gate, not <see cref="Parallel.For(int, int, Action{int})"/>.</b> The
/// recorder and its guards are the shared state of a singleton, and the faults they are written
/// against — a torn <see cref="HashSet{T}"/>, a check-then-act that admits past its ceiling — are
/// reachable only while two threads are genuinely inside the same method. <c>Parallel.For</c> is free
/// to run the iterations one after another on one thread, which is the shape that makes a concurrency
/// row look green for the same reason a single-threaded one would; and a barrier inside it can
/// deadlock for exactly the same reason. Explicit threads that wait on one gate cost a millisecond
/// and race on purpose.</para>
/// <para><b>The rows built on this are guards, not repros.</b> A missing lock makes them red SOME of
/// the time, which is the most any test of a data race can offer. What they never do is the other
/// thing: their assertions are exact equalities that correct code satisfies on every run, so a red
/// one is a finding rather than a flake.</para>
/// </remarks>
internal static class Racing
{
    /// <summary>How many threads to race — enough to contend on any machine the suite runs on.</summary>
    internal const int Threads = 8;

    /// <summary>
    /// How long one raced body may take before the row fails rather than hangs.
    /// </summary>
    /// <remarks>
    /// Generous by orders of magnitude — the bodies here are a few hundred contended calls and finish
    /// in milliseconds — so it can only be reached by a thread that is not coming back.
    /// </remarks>
    private static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Runs <paramref name="body"/> on <see cref="Threads"/> threads and waits for them.</summary>
    /// <param name="body">What each thread does, given its own index.</param>
    /// <exception cref="AggregateException">One or more threads threw.</exception>
    /// <exception cref="TimeoutException">A thread did not finish within <see cref="JoinTimeout"/>.</exception>
    /// <remarks>
    /// <para><b>Every body runs inside a catch, and that is the whole point of this helper.</b> An
    /// exception leaving a <see cref="Thread"/> delegate does not fail the test — it terminates the
    /// test host. Measured, with the probe reverted: <c>The active test run was aborted. Reason: Test
    /// host process crashed</c>, and no verdict for any row in the assembly. The faults these rows
    /// exist to catch are precisely the ones that throw: a <see cref="HashSet{T}"/> torn by a
    /// concurrent add surfaces as an <see cref="IndexOutOfRangeException"/> or a
    /// <see cref="NullReferenceException"/> as readily as it surfaces as a wrong count. Worse than
    /// losing the verdict, an aborted host is the presentation this repo's runbook attributes to a
    /// known test-platform flake and re-runs (root <c>CONTRIBUTING.md</c>, <c>TRN003</c>/<c>TRN004</c>/
    /// <c>TRN005</c>) — so the one red these rows exist to produce is the one red that would be
    /// dismissed. Captured and rethrown, it is an ordinary failing test with a stack.</para>
    /// <para><b>And the join is bounded</b>, because the other way a torn <see cref="HashSet{T}"/>
    /// presents is a thread that never returns — it can loop inside its own resize. An unbounded
    /// <see cref="Thread.Join()"/> would hang the run, which carries no verdict either.</para>
    /// </remarks>
    internal static void OnManyThreads(Action<int> body)
    {
        ArgumentNullException.ThrowIfNull(body);

        using var start = new ManualResetEventSlim(initialState: false);
        var workers = new Thread[Threads];
        var failures = new List<Exception>();
        var failureGate = new Lock();

        for (int index = 0; index < Threads; index++)
        {
            int thread = index;
            workers[index] = new Thread(() =>
            {
                try
                {
                    start.Wait();
                    body(thread);
                }
                catch (Exception failure) when (failure is not OutOfMemoryException)
                {
                    lock (failureGate)
                    {
                        failures.Add(failure);
                    }
                }
            })
            {
                IsBackground = true,
            };

            workers[index].Start();
        }

        start.Set();

        int stuck = 0;
        foreach (Thread worker in workers)
        {
            if (!worker.Join(JoinTimeout))
            {
                stuck++;
            }
        }

        // A throw is reported ahead of a stuck thread even when both happened, because it carries a
        // stack and the stuck one does not. The threads are background threads, so any still running
        // cannot hold the host open past the failure.
        lock (failureGate)
        {
            if (failures.Count > 0)
            {
                throw new AggregateException(
                    FormattableString.Invariant(
                        $"{failures.Count} of {Threads} raced threads threw; the first is below."),
                    failures);
            }
        }

        if (stuck > 0)
        {
            throw new TimeoutException(
                FormattableString.Invariant(
                    $"{stuck} of {Threads} raced threads did not finish within {JoinTimeout}."));
        }
    }
}

/// <summary>An <see cref="IMeterFactory"/> that keeps its meters apart from every other case's.</summary>
internal sealed class DummyMeterFactory : IMeterFactory
{
    private readonly List<Meter> _meters = [];

    /// <inheritdoc />
    public Meter Create(MeterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var meter = new Meter(options.Name, options.Version, options.Tags, scope: this);
        _meters.Add(meter);
        return meter;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (Meter meter in _meters)
        {
            meter.Dispose();
        }

        _meters.Clear();
    }
}

/// <summary>An <see cref="ILogger{T}"/> that keeps every rendered line.</summary>
/// <remarks>
/// Hand-written for the same reason the worker's is: the whole of it is below, and this lane's
/// dependency rule asks for an M1-queue item per package (apps/README.md, "Dependencies").
/// </remarks>
internal sealed class RecordingLogger : ILogger<PlaygroundMeter>
{
    private readonly List<string> _lines = [];

    /// <summary>Every line written, in order.</summary>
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
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    /// <inheritdoc />
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);

        lock (_lines)
        {
            _lines.Add(formatter(state, exception));
        }
    }
}
