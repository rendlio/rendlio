using Microsoft.Extensions.Logging;

namespace Rendlio.Playground.Worker.Diagnostics;

/// <summary>
/// Raises the FS-16 §5 step 4 ops alert: "5 or hard kill → <c>failed/internal_error</c> + ops alert".
/// </summary>
/// <remarks>
/// <para>The port exists from the first commit in this service so B2-04 can raise the alert step 4
/// asks for and assert on it against a fake, rather than wait for a sink. B2-14 delivers the real
/// poster; until then <see cref="LoggingOpsAlerter"/> writes it to the log, which loses nothing but
/// the notification.</para>
/// <para><b>[OPEN] — no closed code set, deliberately.</b> A closed <c>AlertCode</c> set is the
/// better shape: an unlisted code will not compile. FS-16's own alert vocabulary is not quoted in this work item, and inventing
/// <c>ALRT-PLAY-00N</c> here would be inventing the contract rather than implementing it. So the
/// summary is free text for now, and the day §12's equivalent is quoted, an <c>AlertCode</c> type
/// lands exactly as B3's did — one parameter added at the two call sites in
/// <see cref="Jobs.JobRunner"/>.</para>
/// <para>An alert carries no content and no user data: the job id, the mode, the exit code and
/// durations. Not the blob path, not the workbook, not the email, and never the child's stderr —
/// FS-10 §6 puts sheet and chart names there.</para>
/// </remarks>
internal interface IOpsAlerter
{
    /// <summary>Raises an alert with a short operator-facing summary.</summary>
    /// <param name="summary">What happened, in one line, for a human on call. No content.</param>
    /// <param name="context">Optional key/value detail — ids, modes, counts. Same constraint.</param>
    /// <param name="cancellationToken">Cancels the post.</param>
    /// <returns>A task that completes when the alert has been handed to the sink.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> is <see langword="null"/>.</exception>
    public Task AlertAsync(
        string summary,
        IReadOnlyDictionary<string, string>? context = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The <see cref="IOpsAlerter"/> in force until B2-14 ships the real poster: writes the alert to the
/// log at warning level.
/// </summary>
internal sealed partial class LoggingOpsAlerter : IOpsAlerter
{
    private readonly ILogger<LoggingOpsAlerter> _logger;

    /// <summary>Creates the alerter.</summary>
    /// <param name="logger">Where alerts are written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="logger"/> is <see langword="null"/>.</exception>
    public LoggingOpsAlerter(ILogger<LoggingOpsAlerter> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    /// <inheritdoc />
    public Task AlertAsync(
        string summary,
        IReadOnlyDictionary<string, string>? context = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(summary);

        cancellationToken.ThrowIfCancellationRequested();
        Alert(_logger, summary, Format(context));
        return Task.CompletedTask;
    }

    /// <summary>
    /// The context as <c>key=value</c> pairs in ordinal key order, so two runs of the same alert
    /// produce the same line and a log search can be an equality match.
    /// </summary>
    private static string Format(IReadOnlyDictionary<string, string>? context) =>
        context is null || context.Count == 0
            ? "-"
            : string.Join(
                ' ',
                context.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => string.Concat(pair.Key, "=", pair.Value)));

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "ops alert: {Summary} [{Context}]")]
    private static partial void Alert(ILogger logger, string summary, string context);
}
