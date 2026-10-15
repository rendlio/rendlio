namespace Rendlio.Playground.Worker.Diagnostics;

/// <summary>
/// The worker's metric port: a counter and a measurement, and deliberately nothing else.
/// </summary>
/// <remarks>
/// <para>The same two members the licence lane's port carries, for the same reason — how often
/// something happened, and how big or deep it was. B2-14 backs this with the FS-16 §9 metric pipeline;
/// until then <see cref="LoggingMetrics"/> records to the log, so a counter written in B2-04 is
/// observable in B2-04 rather than in B2-14.</para>
/// <para>Both members are synchronous and must stay cheap: they are called on the dequeue path,
/// between a job finishing and its message being deleted.</para>
/// <para><b>A metric may carry no content and no customer data.</b> FS-16 §5 step 7 is explicit —
/// "counts only, never content". Dimensions are for outcomes, modes and queues; never a filename, a
/// sheet name, a hash, an IP or an email.</para>
/// </remarks>
internal interface IMetrics
{
    /// <summary>Counts an occurrence.</summary>
    /// <param name="name">Metric name, stable across releases. See <see cref="WorkerMetrics"/>.</param>
    /// <param name="value">How many occurrences to add. Defaults to one.</param>
    /// <param name="dimensions">Optional low-cardinality dimensions. No content, no customer data.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public void Count(string name, long value = 1, IReadOnlyDictionary<string, string>? dimensions = null);

    /// <summary>Records a measured value — a duration, a depth, a size.</summary>
    /// <param name="name">Metric name, stable across releases. See <see cref="WorkerMetrics"/>.</param>
    /// <param name="value">The measurement.</param>
    /// <param name="dimensions">Optional low-cardinality dimensions. No content, no customer data.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public void Measure(string name, double value, IReadOnlyDictionary<string, string>? dimensions = null);
}

/// <summary>
/// The metric names and dimension values this worker emits.
/// </summary>
/// <remarks>
/// <para><see cref="ConversionsTotal"/> and its <c>status="poison"</c> dimension are quoted in FS-16
/// §4: "increments <c>rendlio_play_conversions_total{status="poison"}</c>". The other two status values
/// are this lane's, and they are here because a poison count with no denominator cannot be read — a
/// rate needs the jobs that did not poison. They are the <c>status.json</c> spellings, so the metric
/// and the document agree by construction.</para>
/// <para><b>[OPEN]</b> — FS-16 §9's full metric set is B2-14's to implement and to pin. If §9 names a
/// different dimension vocabulary, it is these constants that change and not their call sites. The
/// report-aggregate metrics of §5 step 7 are not emitted here at all.</para>
/// </remarks>
internal static class WorkerMetrics
{
    /// <summary>The FS-16 §4 conversion counter.</summary>
    internal const string ConversionsTotal = "rendlio_play_conversions_total";

    /// <summary>How long a job took, end to end, in milliseconds. A duration, not content.</summary>
    internal const string JobDurationMilliseconds = "rendlio_play_job_duration_ms";

    /// <summary>The dimension carrying the job's disposition.</summary>
    internal const string StatusDimension = "status";

    /// <summary>The dimension carrying <c>convert</c> or <c>diagnose</c>.</summary>
    internal const string ModeDimension = "mode";

    /// <summary>
    /// <c>status="poison"</c> — FS-16 §4, a message past the <c>dequeueCount</c> threshold.
    /// </summary>
    /// <remarks>
    /// Reserved for that one path. A malformed or unknown-<c>mode</c> message is retired the same way
    /// — status written, message deleted — but it is not what §4 defines as poison, and counting it
    /// here would make the poison rate mean two different things.
    /// </remarks>
    internal const string PoisonStatus = "poison";
}
