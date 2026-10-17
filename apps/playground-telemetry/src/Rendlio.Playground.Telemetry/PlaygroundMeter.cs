using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace Rendlio.Playground.Telemetry;

/// <summary>
/// The default <see cref="IPlaygroundMetrics"/>: the ten FS-16 §9 instruments, on the
/// <see cref="PlaygroundMetricNames.MeterName"/> meter.
/// </summary>
/// <remarks>
/// <para><b>The BCL's metrics API, not a package.</b> <c>System.Diagnostics.Metrics</c> is in the
/// shared framework, and an OpenTelemetry exporter subscribes to a meter BY NAME — so a host wires
/// this by adding <c>.AddMeter(<see cref="PlaygroundMetricNames.MeterName"/>)</c> to its pipeline
/// and changes nothing here. That is what lets this assembly carry no NuGet reference at all, which
/// is what lets it live outside the two lane directories the OpenTelemetry policy rows name. See the
/// project file.</para>
/// <para><b>Built through <see cref="IMeterFactory"/></b>, which every host registers, so the
/// meter's lifetime is the container's and a test can hold two servers at once without them sharing
/// one process-wide meter.</para>
/// <para><b>The histogram carries its own boundaries.</b> FS-16 §9's nine bucket edges travel on the
/// instrument as <see cref="InstrumentAdvice{T}.HistogramBucketBoundaries"/> rather than as a view
/// registered per host — two hosts registering different views under one metric name would produce
/// two incompatible histograms, and a host that forgot would produce the SDK's defaults with nothing
/// to say so.</para>
/// <para><b>Nothing request-derived or content-derived is ever a label.</b> Constants of this
/// assembly are checked and a wrong one throws; values from outside — a report's ids, an exit code,
/// a template — are checked against <see cref="PlaygroundLabelValues"/> and dropped when they do not
/// fit, with one log line naming the metric and the reason and never the value. See
/// <see cref="IPlaygroundMetrics"/> for why the two are treated differently.</para>
/// </remarks>
public sealed partial class PlaygroundMeter : IPlaygroundMetrics, IDisposable
{
    /// <summary>The sentinel <see cref="_queueDepth"/> holds when no depth is known.</summary>
    private const long DepthUnknown = -1;

    private readonly Meter _meter;
    private readonly Counter<long> _uploads;
    private readonly Counter<long> _uploadsRejected;
    private readonly Counter<long> _conversions;
    private readonly Histogram<double> _conversionDuration;
    private readonly Counter<long> _exitCodes;
    private readonly Counter<long> _reportFeatures;
    private readonly Counter<long> _reportWarnings;
    private readonly Counter<long> _emails;
    private readonly Counter<long> _cleanupDeletedBlobs;
    private readonly CardinalityGuard _featureIds = new(PlaygroundLabelValues.MaxDistinctFeatureIds);
    private readonly CardinalityGuard _templates = new(PlaygroundLabelValues.MaxDistinctEmailTemplates);
    private readonly HashSet<string> _refusalsAlreadyLogged = new(StringComparer.Ordinal);
    private readonly Lock _refusalGate = new();
    private readonly ILogger<PlaygroundMeter> _logger;

    private long _queueDepth = DepthUnknown;

    /// <summary>Creates the instruments.</summary>
    /// <param name="factory">The host's meter factory.</param>
    /// <param name="logger">Where a refused label value is reported. Never the value itself.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// Public constructor on a public type: hosts construct it from the container, and the API's
    /// registration resolves <see cref="IMeterFactory"/> out of it.
    /// </remarks>
    public PlaygroundMeter(IMeterFactory factory, ILogger<PlaygroundMeter> logger)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(logger);

        _logger = logger;

        // Scope is deliberately not set: IMeterFactory owns it, and it is the identity a test's
        // MeterListener filters on to hear one server's instruments and not the whole process's.
        _meter = factory.Create(new MeterOptions(PlaygroundMetricNames.MeterName)
        {
            Version = PlaygroundMetricNames.MeterVersion,
        });

        _uploads = _meter.CreateCounter<long>(
            PlaygroundMetricNames.UploadsTotal,
            description: "Uploads the FS-16 §3.1 ladder decided, by outcome.");

        _uploadsRejected = _meter.CreateCounter<long>(
            PlaygroundMetricNames.UploadRejectedTotal,
            description: "Rejected uploads, by the ladder rung that refused.");

        _conversions = _meter.CreateCounter<long>(
            PlaygroundMetricNames.ConversionsTotal,
            description: "Conversion jobs the worker retired, by outcome.");

        // The unit is "s" AND the name already ends in _seconds, which is not a contradiction: the
        // OTLP-to-Prometheus translation appends a unit suffix only when the name does not already
        // carry it, so the exported series is §9's name exactly and a reader still gets the unit.
        _conversionDuration = _meter.CreateHistogram(
            PlaygroundMetricNames.ConversionDurationSeconds,
            unit: "s",
            description: "End-to-end conversion job duration.",
            tags: null,
            advice: new InstrumentAdvice<double>
            {
                HistogramBucketBoundaries = [.. PlaygroundMetricNames.ConversionDurationSecondsBuckets],
            });

        _exitCodes = _meter.CreateCounter<long>(
            PlaygroundMetricNames.EngineExitCodeTotal,
            description: "CLI exits, by the FS-10 §4 exit code.");

        _reportFeatures = _meter.CreateCounter<long>(
            PlaygroundMetricNames.ReportFeatureStatusTotal,
            description: "Feature-occurrence aggregates from report.json, by registry id and status.");

        _reportWarnings = _meter.CreateCounter<long>(
            PlaygroundMetricNames.ReportWarningTotal,
            description: "Warning entries from report.json, by W-code.");

        _emails = _meter.CreateCounter<long>(
            PlaygroundMetricNames.EmailsSentTotal,
            description: "Result mails sent, by template.");

        _cleanupDeletedBlobs = _meter.CreateCounter<long>(
            PlaygroundMetricNames.CleanupDeletedBlobsTotal,
            description: "Blobs removed by the retention sweep.");

        // Created last and never stored: an observable instrument is kept alive by its meter, and
        // the callback is what the exporter drives on its own collection cadence.
        _meter.CreateObservableGauge(
            PlaygroundMetricNames.QueueDepth,
            ObserveDepth,
            description: "Messages waiting on the FS-16 §4 conversions queue.");
    }

    /// <inheritdoc />
    public void UploadAccepted() =>
        _uploads.Add(1, Tag(PlaygroundMetricLabels.Outcome, UploadOutcomes.Accepted));

    /// <inheritdoc />
    public void UploadRejected(string? reason)
    {
        if (reason is not null && !UploadRejectionReasons.All.Contains(reason, StringComparer.Ordinal))
        {
            // Refused rather than passed through. The label set is FS-16 §9's, and an unrecognised
            // value here would either be a typo nobody notices until a dashboard is empty, or
            // something derived from the request on its way into a metric dimension.
            throw new ArgumentException(
                $"'{reason}' is not one of the FS-16 §9 rejection reasons", nameof(reason));
        }

        _uploads.Add(1, Tag(PlaygroundMetricLabels.Outcome, UploadOutcomes.Rejected));

        if (reason is not null)
        {
            _uploadsRejected.Add(1, Tag(PlaygroundMetricLabels.Reason, reason));
        }
    }

    /// <inheritdoc />
    public void ConversionCompleted(string status)
    {
        ArgumentNullException.ThrowIfNull(status);

        if (!ConversionStatuses.All.Contains(status, StringComparer.Ordinal))
        {
            throw new ArgumentException(
                $"'{status}' is not one of the FS-16 §9 conversion statuses", nameof(status));
        }

        _conversions.Add(1, Tag(PlaygroundMetricLabels.Status, status));
    }

    /// <inheritdoc />
    public void ConversionDuration(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
        {
            Refused(PlaygroundMetricNames.ConversionDurationSeconds, "came from a clock that moved backwards");
            return;
        }

        _conversionDuration.Record(elapsed.TotalSeconds);
    }

    /// <inheritdoc />
    public void EngineExited(int exitCode)
    {
        if (!EngineExitCodes.IsDefined(exitCode))
        {
            Refused(PlaygroundMetricNames.EngineExitCodeTotal, PlaygroundMetricLabels.Code, "outside the FS-10 §4 table");
            return;
        }

        _exitCodes.Add(
            1,
            Tag(PlaygroundMetricLabels.Code, EngineExitCodes.All[exitCode - EngineExitCodes.Lowest]));
    }

    /// <inheritdoc />
    public void ReportFeature(string? featureId, string? status)
    {
        if (!PlaygroundLabelValues.IsFeatureId(featureId))
        {
            Refused(
                PlaygroundMetricNames.ReportFeatureStatusTotal,
                PlaygroundMetricLabels.FeatureId,
                "not a spec/features.yaml registry id");
            return;
        }

        if (status is null || !FeatureStatuses.All.Contains(status, StringComparer.Ordinal))
        {
            Refused(
                PlaygroundMetricNames.ReportFeatureStatusTotal,
                PlaygroundMetricLabels.Status,
                "not one of the four compat-report statuses");
            return;
        }

        if (!_featureIds.Admit(featureId))
        {
            Refused(
                PlaygroundMetricNames.ReportFeatureStatusTotal,
                PlaygroundMetricLabels.FeatureId,
                "the distinct-id ceiling is reached");
            return;
        }

        _reportFeatures.Add(
            1,
            Tag(PlaygroundMetricLabels.FeatureId, featureId),
            Tag(PlaygroundMetricLabels.Status, status));
    }

    /// <inheritdoc />
    public void ReportWarning(string? code)
    {
        if (!PlaygroundLabelValues.IsWarningCode(code))
        {
            Refused(
                PlaygroundMetricNames.ReportWarningTotal,
                PlaygroundMetricLabels.WarningCode,
                "not a W-code");
            return;
        }

        _reportWarnings.Add(1, Tag(PlaygroundMetricLabels.WarningCode, code));
    }

    /// <inheritdoc />
    public void EmailSent(string? templateName)
    {
        if (!PlaygroundLabelValues.IsEmailTemplate(templateName))
        {
            Refused(
                PlaygroundMetricNames.EmailsSentTotal,
                PlaygroundMetricLabels.Template,
                "not a template identifier");
            return;
        }

        if (!_templates.Admit(templateName))
        {
            Refused(
                PlaygroundMetricNames.EmailsSentTotal,
                PlaygroundMetricLabels.Template,
                "the distinct-template ceiling is reached");
            return;
        }

        _emails.Add(1, Tag(PlaygroundMetricLabels.Template, templateName));
    }

    /// <inheritdoc />
    public void CleanupDeletedBlobs(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _cleanupDeletedBlobs.Add(count);
    }

    /// <inheritdoc />
    public void ObserveQueueDepth(long? depth)
    {
        if (depth is { } value)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(depth));
        }

        Volatile.Write(ref _queueDepth, depth ?? DepthUnknown);
    }

    /// <summary>Disposes the meter, and with it every instrument on it.</summary>
    public void Dispose() => _meter.Dispose();

    /// <summary>One label, spelled once so a call site cannot misname it.</summary>
    private static KeyValuePair<string, object?> Tag(string name, string value) => new(name, value);

    /// <summary>
    /// What the gauge reports: the last depth handed to <see cref="ObserveQueueDepth"/>, or nothing
    /// at all when there is none.
    /// </summary>
    private IEnumerable<Measurement<long>> ObserveDepth()
    {
        long depth = Volatile.Read(ref _queueDepth);
        return depth == DepthUnknown ? [] : [new Measurement<long>(depth)];
    }

    /// <summary>
    /// Reports a label value that was refused — once per metric, label and reason, whatever produced
    /// it.
    /// </summary>
    /// <remarks>
    /// Once, because the input can be a hostile or simply broken <c>report.json</c> and a line per
    /// entry would be a log-flooding primitive. The metric and the label and the reason, never the
    /// value: the value is the one thing here that might be content.
    /// </remarks>
    private void Refused(string metric, string label, string reason)
    {
        if (FirstRefusal(string.Concat(metric, "|", label, "|", reason)))
        {
            LabelRefused(_logger, metric, label, reason);
        }
    }

    /// <summary>
    /// Reports a measurement that was refused on a metric that has no label — the duration
    /// histogram, whose whole point is that it carries none.
    /// </summary>
    /// <remarks>
    /// Its own sentence rather than the one above with a placeholder label: "its (none) label was
    /// measured against a clock that moved backwards" is not something an operator can act on, and
    /// the FS-16 §9 table has two more label-free metrics that may one day need to say the same.
    /// </remarks>
    private void Refused(string metric, string reason)
    {
        if (FirstRefusal(string.Concat(metric, "||", reason)))
        {
            MeasurementRefused(_logger, metric, reason);
        }
    }

    /// <summary>Whether this exact refusal has not been reported before.</summary>
    /// <param name="key">The metric, label and reason, joined.</param>
    /// <returns><see langword="true"/> the first time, and never again.</returns>
    private bool FirstRefusal(string key)
    {
        lock (_refusalGate)
        {
            return _refusalsAlreadyLogged.Add(key);
        }
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "metric {Metric} not recorded: its {Label} label was {Reason} (further occurrences are silent)")]
    private static partial void LabelRefused(ILogger logger, string metric, string label, string reason);

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Warning,
        Message = "metric {Metric} not recorded: the measurement {Reason} (further occurrences are silent)")]
    private static partial void MeasurementRefused(ILogger logger, string metric, string reason);
}
