namespace Rendlio.Playground.Email.Diagnostics;

/// <summary>
/// The job's metric port: a counter, and deliberately nothing else.
/// </summary>
/// <remarks>
/// <para>One member and not the two the sibling services' ports carry, because FS-16 §9 asks this job
/// for one thing — <c>rendlio_play_emails_sent_total{template}</c> — and every disposition below it is
/// also a count. There is nothing here to measure: this process has no clock, and the one duration
/// worth knowing (queue wait to provider accept) needs the producer's timestamp, which the FS-16 §7
/// message does not carry.</para>
/// <para><b>A metric may carry no content and no user data.</b> FS-16 §5 step 7's rule — "counts
/// only, never content" — governs here too, and this service has one thing to get wrong: the
/// recipient's address is never a dimension value, never part of a metric name, and never anywhere
/// near this port. Dimensions are for outcomes, templates and reasons.</para>
/// </remarks>
internal interface IMetrics
{
    /// <summary>Counts an occurrence.</summary>
    /// <param name="name">Metric name, stable across releases. See <see cref="EmailMetrics"/>.</param>
    /// <param name="value">How many occurrences to add. Defaults to one.</param>
    /// <param name="dimensions">Optional low-cardinality dimensions. No content, no user data.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public void Count(string name, long value = 1, IReadOnlyDictionary<string, string>? dimensions = null);
}

/// <summary>
/// The metric names and dimension values this job emits.
/// </summary>
/// <remarks>
/// <para><see cref="SentTotal"/> and its <c>template</c> dimension are FS-16 §9's, quoted:
/// <c>rendlio_play_emails_sent_total{template}</c>. The other two metrics are this lane's, and they are
/// here for the reason the converter worker gives for its own additions (W-OPEN-3): a count of what
/// succeeded with no count of what did not cannot be read. A notification rate needs the messages that
/// were dropped and the sends that failed, or an outage looks like an idle queue.</para>
/// <para><b>[OPEN] — E-OPEN-4.</b> FS-16 §9's full metric set is not quoted for this job beyond the one
/// name above. If §9 names a different vocabulary for the other two, it is these constants that change
/// and not their call sites.</para>
/// </remarks>
internal static class EmailMetrics
{
    /// <summary>FS-16 §9, quoted: one per message the provider accepted.</summary>
    internal const string SentTotal = "rendlio_play_emails_sent_total";

    /// <summary>
    /// One per message this job retired without sending — a duplicate, a message past the delivery
    /// threshold, or one it could not read.
    /// </summary>
    /// <remarks>
    /// Deliberately one metric with a <see cref="ReasonDimension"/> rather than three: all three end
    /// the same way (the message is deleted and no email is sent), and an operator's question is "how
    /// many notifications did not go out", with the reason as the follow-up.
    /// </remarks>
    internal const string DroppedTotal = "rendlio_play_emails_dropped_total";

    /// <summary>
    /// One per delivery attempt whose send failed. The message is left on the queue, so this counts
    /// attempts and not messages.
    /// </summary>
    internal const string FailedTotal = "rendlio_play_emails_failed_total";

    /// <summary>The FS-16 §9 dimension: which template was sent.</summary>
    internal const string TemplateDimension = "template";

    /// <summary>The dimension carrying why a message was retired unsent.</summary>
    internal const string ReasonDimension = "reason";

    /// <summary>The dimension carrying whether a failed send is worth retrying.</summary>
    internal const string TransientDimension = "transient";

    /// <summary>
    /// <c>reason="duplicate"</c> — a redelivery of a job already notified in this run.
    /// </summary>
    /// <remarks>
    /// Expected rather than exceptional: the producer's enqueue precedes its own queue delete, so a
    /// crash in that window redelivers the conversion and produces a second, byte-identical message
    /// (apps/converter-worker/README.md). A non-zero count here is that window being hit, not a defect.
    /// </remarks>
    internal const string DuplicateReason = "duplicate";

    /// <summary>
    /// <c>reason="poison"</c> — a message past <see cref="EmailJobSettings.PoisonDequeues"/> deliveries.
    /// </summary>
    internal const string PoisonReason = "poison";

    /// <summary>
    /// <c>reason="malformed"</c> — a message this job could not read as an FS-16 §7 notification.
    /// </summary>
    /// <remarks>
    /// Counted separately from <see cref="PoisonReason"/> for the reason the converter worker gives for
    /// the same split: folding a producer bug into the poison count would make the poison rate mean two
    /// things at once. Both are terminal; only one of them is a delivery ladder running out.
    /// </remarks>
    internal const string MalformedReason = "malformed";
}
