namespace Rendlio.Playground.Telemetry;

/// <summary>
/// The FS-16 §9 metric table as a port: one member per metric, and deliberately nothing else.
/// </summary>
/// <remarks>
/// <para><b>Typed members, not <c>Count(name, dimensions)</c>.</b> §9 fixes ten names and, for each,
/// the exact label set. A free-form recorder cannot hold either — a typo becomes a metric nobody
/// notices is empty, and an extra dimension becomes a series nobody decided to publish. Every label
/// set below is closed by the signature, which is what makes "no extra labels" a compile-time fact
/// rather than a review note.</para>
/// <para><b>One port for three services.</b> The API uses the two upload members, the converter
/// worker the five conversion and report ones, and the jobs the last two; the queue-depth observation
/// belongs to whoever can see the queue. A service implementing members it never calls costs
/// nothing, and it is what lets the ten names be pinned once, in one snapshot test, instead of once
/// per lane.</para>
/// <para><b>Nothing here takes content, and two different rules keep it that way.</b> A label value
/// that is a constant of this assembly — an outcome, a rejection reason, a conversion status — is
/// CHECKED and a wrong one throws, because the only way to pass one is a bug at the call site. A
/// label value that arrives from outside — a feature id or a W-code out of <c>report.json</c>, an
/// exit code from the operating system, a mail template — is checked against
/// <see cref="PlaygroundLabelValues"/> and DROPPED when it does not fit, because a malformed report
/// must not fail the job that produced it (the same reasoning the worker's report reader uses) and
/// because a string that turned out to be content must not reach an instrument on its way to being
/// rejected.</para>
/// <para>Every member is synchronous and must stay cheap: they are called on the request path and on
/// the dequeue path, between a job finishing and its message being deleted.</para>
/// </remarks>
public interface IPlaygroundMetrics
{
    /// <summary>
    /// Counts one accepted job — FS-16 §3.1 step 12 answered 202, on either POST route.
    /// </summary>
    /// <remarks>
    /// Emitted after the blob and the queue message are both written, so the counter means "this
    /// service accepted the job" rather than "this service was about to". A §3.4 diagnose job counts
    /// here too, in the same series and with no <c>mode</c> dimension to tell it apart — see
    /// <see cref="UploadOutcomes"/>.
    /// </remarks>
    public void UploadAccepted();

    /// <summary>Counts one rejected upload, and why.</summary>
    /// <param name="reason">
    /// One of <see cref="UploadRejectionReasons"/>, or <see langword="null"/> for a rejection §9
    /// gives no label for.
    /// <para><b>Step 4 has no <c>reason</c>, and that is an FS-16 §9 [OPEN] rather than an omission
    /// here.</b> The eight values §9 lists cover ladder steps 1, 2, 3, 5, 6, 7 (twice) and 8 — there
    /// is no value for step 4's <c>missing_field</c>. Inventing a ninth would be inventing part of
    /// the metric contract the ops dashboards read, so the documented fallback is this: the
    /// rejection still counts in <c>rendlio_play_uploads_total{outcome=rejected}</c>, and only the
    /// per-reason breakdown is silent about it.</para>
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="reason"/> is neither null nor one of the §9 values.
    /// </exception>
    public void UploadRejected(string? reason);

    /// <summary>Counts one job the worker retired, by outcome.</summary>
    /// <param name="status">One of <see cref="ConversionStatuses"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="status"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="status"/> is not one of the §9 values.</exception>
    public void ConversionCompleted(string status);

    /// <summary>
    /// Records how long a job took, end to end, into the §9 histogram.
    /// </summary>
    /// <param name="elapsed">
    /// From the worker picking the message up to the status document being written — not the child
    /// process's own lifetime, which is a subset of it and is what the FS-16 §5 step 3 hard kill
    /// bounds.
    /// </param>
    /// <remarks>
    /// No labels, because §9 gives it none. A negative duration is DROPPED rather than recorded or
    /// clamped: it can only mean the wall clock moved backwards between the two readings, which is a
    /// fact about the host and not about the job. Dropped rather than thrown because this is called
    /// on the dequeue path between a job finishing and its message being deleted — a telemetry
    /// concern must not be what sends a completed job round the redelivery ladder.
    /// </remarks>
    public void ConversionDuration(TimeSpan elapsed);

    /// <summary>Counts one CLI exit, by the FS-10 §4 code.</summary>
    /// <param name="exitCode">
    /// The child's exit code. Codes outside 0–5 are dropped rather than labelled — see
    /// <see cref="EngineExitCodes.IsDefined"/>.
    /// </param>
    public void EngineExited(int exitCode);

    /// <summary>
    /// Counts one <c>features[]</c> entry of one conversion's report — the URS §9.5 feed.
    /// </summary>
    /// <param name="featureId">
    /// The entry's <c>id</c>, verbatim from <c>report.json</c>. Dropped when it is not
    /// registry-shaped, or when the process has already published
    /// <see cref="PlaygroundLabelValues.MaxDistinctFeatureIds"/> distinct ids.
    /// </param>
    /// <param name="status">
    /// The entry's <c>status</c>. Dropped when it is not one of <see cref="FeatureStatuses"/>.
    /// </param>
    /// <remarks>
    /// One increment per entry, whatever the entry's own <c>count</c> says. See
    /// <see cref="PlaygroundMetricNames.ReportFeatureStatusTotal"/> for why.
    /// </remarks>
    public void ReportFeature(string? featureId, string? status);

    /// <summary>Counts one <c>warnings[]</c> entry of one conversion's report.</summary>
    /// <param name="code">
    /// The entry's <c>code</c>. Dropped when it is not a W-code. The <c>message</c> is never passed
    /// here and never published — FS-09 puts sheet names and cell references in it.
    /// </param>
    public void ReportWarning(string? code);

    /// <summary>Counts one FS-16 §5 step 8 mail, by template.</summary>
    /// <param name="templateName">
    /// The template's identifier. Never an address, a subject or a rendered body — dropped when it
    /// is not a short kebab-case identifier.
    /// <para>Named <c>templateName</c> and not <c>template</c> because CA1716 reserves the latter;
    /// the LABEL is still <c>template</c>, which is what §9 spells and what a dashboard reads.</para>
    /// </param>
    public void EmailSent(string? templateName);

    /// <summary>Counts blobs removed by the FS-16 retention sweep.</summary>
    /// <param name="count">
    /// How many were deleted. Zero is recorded rather than skipped, so a sweep that found nothing is
    /// distinguishable from a sweep that did not run.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public void CleanupDeletedBlobs(long count);

    /// <summary>
    /// Publishes the current depth of the FS-16 §4 queue, or withdraws the reading.
    /// </summary>
    /// <param name="depth">
    /// The approximate message count, or <see langword="null"/> when it could not be read.
    /// <para><b>Null withdraws rather than reporting zero</b>, and the difference matters: zero says
    /// "the queue is empty", which is what an autoscaling decision is made on, while a queue whose
    /// depth could not be read is a fact about the reader. A gauge that answered zero for both would
    /// make a storage outage look like an idle service.</para>
    /// </param>
    /// <remarks>
    /// A gauge is observed rather than pushed: the last value handed here is what the exporter reads
    /// on its own collection cadence. A caller therefore updates it on a poll, and does not need to
    /// know when a collection happens.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is negative.</exception>
    public void ObserveQueueDepth(long? depth);
}
