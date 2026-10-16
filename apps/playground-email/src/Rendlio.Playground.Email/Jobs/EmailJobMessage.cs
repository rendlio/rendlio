namespace Rendlio.Playground.Email.Jobs;

/// <summary>
/// How many report entries carried each of the four <c>features[].status</c> values the compat-report
/// v1 schema enumerates.
/// </summary>
/// <remarks>
/// Entries and not the sum of their <c>count</c> fields — the producer's own decision, restated here
/// because it is what makes the rendered sentence true: an entry is one kind of thing the engine could
/// or could not do, and 500 instances of one unsupported chart type is still one thing to tell someone
/// about.
/// </remarks>
/// <param name="Rendered">Entries the engine rendered faithfully.</param>
/// <param name="Approximated">Entries it approximated.</param>
/// <param name="Unsupported">Entries it could not render.</param>
/// <param name="Skipped">Entries it skipped.</param>
internal sealed record FeatureSummary(int Rendered, int Approximated, int Unsupported, int Skipped)
{
    /// <summary>Entries that were not rendered faithfully — the number a summary sentence leads with.</summary>
    internal int NotFaithful => Approximated + Unsupported + Skipped;
}

/// <summary>
/// The FS-16 §7 <c>context</c> object: the counts and the status a <c>playground-report</c> email is
/// written from.
/// </summary>
/// <remarks>
/// Nothing here is content-derived. Every member is a count, or a value from the closed
/// <c>result.status</c> enum of <c>schemas/compat-report.v1.schema.json</c>. No filename, no sheet
/// name, no warning text, no cell value — and the template has no slot one could be rendered into.
/// </remarks>
/// <param name="Pages">The page count the <c>done</c> document published.</param>
/// <param name="ResultStatus">
/// The report's own <c>result.status</c>, or <see langword="null"/> when the run produced no readable
/// report. One of <see cref="EmailJobMessage.ReportStatuses"/>.
/// </param>
/// <param name="WarningCount">How many entries <c>warnings[]</c> had. A count, never a code or a message.</param>
/// <param name="Features">The four feature-status counts.</param>
internal sealed record ReportContext(int Pages, string? ResultStatus, int WarningCount, FeatureSummary Features);

/// <summary>
/// The validated FS-16 §7 <c>emails</c> message.
/// </summary>
/// <remarks>
/// <para><b>The wire shape, quoted from FS-16 §7:</b> "the worker enqueues on queue <c>emails</c>:
/// <c>{ jobId, email, template: "playground-report", context: { pages, resultStatus, warningCount,
/// featureSummary } }</c>" — and the value of each of those keys is the contract
/// <c>apps/converter-worker/README.md</c> §"The <c>emails</c> message" writes down. This type consumes
/// that contract; it does not redefine it.</para>
/// <para><b><see cref="JobId"/> is the de-duplication key, and delivery is at-least-once.</b> The
/// producer enqueues after the terminal <c>status.json</c> and before FS-16 §5 step 9 deletes the
/// conversion's own queue message, so a crash in that window redelivers the conversion and produces a
/// second, byte-identical notification. Two messages with the same <see cref="JobId"/> are one
/// notification — see <see cref="EmailDrain"/> for the scope over which that is enforced.</para>
/// <para><b>There is no <c>marketingOptIn</c> on this message, and that is the guarantee.</b> FS-16 §7
/// permits no marketing-list subscription unless <c>marketingOptIn == true</c>; the field never
/// crosses this queue (the producer does not write it), so this job cannot subscribe anyone because
/// nothing reaching it says who might have consented. A compile-time guarantee rather than a review
/// item — and the parser refuses unknown properties, so a producer that started sending the field
/// would be refused rather than silently ignored.</para>
/// </remarks>
/// <param name="JobId">
/// The conversion's id, re-serialised from a parsed <see cref="Guid"/>. It becomes a path segment in
/// the result-page URL the email carries, which is why it is round-tripped rather than trusted.
/// </param>
/// <param name="Email">
/// The recipient. <b>The one piece of user data in this process</b> — FS-16 §7: "The address lives
/// only in the queue message and provider send log". It must never reach a log, a metric dimension or
/// an exception message.
/// </param>
/// <param name="Context">The counts and status the template renders.</param>
internal sealed record EmailJobMessage(string JobId, string Email, ReportContext Context)
{
    /// <summary>The FS-16 §7 template name — the only value this job accepts or sends.</summary>
    /// <remarks>
    /// One template, not a family: "email template parameterisation for products is rejected
    /// gold-plating" (FAMILY-CONTRACTS). A message naming anything else is a producer this job does
    /// not implement, and is refused rather than rendered with the one template it has.
    /// </remarks>
    internal const string Template = "playground-report";

    /// <summary>
    /// The six values <c>schemas/compat-report.v1.schema.json</c> allows for <c>result.status</c>, in
    /// the schema's own order.
    /// </summary>
    /// <remarks>
    /// A closed set because the message is untrusted input and the value is rendered into a user's
    /// inbox. The producer only ever sends one of the first three — it enqueues on <c>done</c> alone —
    /// but a consumer that accepted an arbitrary string would be putting a queue message's text into
    /// an email body, so all six are named and everything else is refused.
    /// </remarks>
    internal static readonly IReadOnlyList<string> ReportStatuses =
    [
        "success",
        "warnings",
        "unsupported-content",
        "invalid-input",
        "resource-limit",
        "error",
    ];
}
