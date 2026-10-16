using Microsoft.Extensions.Logging;

namespace Rendlio.Playground.Email.Diagnostics;

/// <summary>
/// The <see cref="IMetrics"/> in force until the FS-16 §9 pipeline is wired (B2-14): records each
/// counter to the log at debug level.
/// </summary>
/// <remarks>
/// A no-op recorder would have been cheaper and wrong — a counter nobody can find afterwards is
/// indistinguishable from one that was never incremented, and
/// <see cref="EmailMetrics.SentTotal"/> is exactly the kind an operator goes looking for when a
/// submitter says no email arrived.
/// </remarks>
internal sealed partial class LoggingMetrics : IMetrics
{
    private readonly ILogger<LoggingMetrics> _logger;

    /// <summary>Creates the recorder.</summary>
    /// <param name="logger">Where metrics are written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="logger"/> is <see langword="null"/>.</exception>
    public LoggingMetrics(ILogger<LoggingMetrics> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    /// <inheritdoc />
    public void Count(string name, long value = 1, IReadOnlyDictionary<string, string>? dimensions = null)
    {
        ArgumentNullException.ThrowIfNull(name);

        // Formatting the dimensions allocates. Ask first, then format into a local: CA1873 reads the
        // arguments at the call site and cannot see through a LoggerMessage-generated method to the
        // guard above it.
        if (!_logger.IsEnabled(LogLevel.Debug))
        {
            return;
        }

        string formatted = Format(dimensions);
        Counted(_logger, name, value, formatted);
    }

    /// <summary>
    /// Dimensions as <c>key=value</c> pairs in ordinal key order: a stable line is a searchable one.
    /// </summary>
    private static string Format(IReadOnlyDictionary<string, string>? dimensions) =>
        dimensions is null || dimensions.Count == 0
            ? "-"
            : string.Join(
                ' ',
                dimensions.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => string.Concat(pair.Key, "=", pair.Value)));

    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "metric {Metric} += {Value} [{Dimensions}]")]
    private static partial void Counted(ILogger logger, string metric, long value, string dimensions);
}
