using System.Buffers;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Playground.Email.Jobs;

/// <summary>
/// A queue message that is not a valid FS-16 §7 notification.
/// </summary>
/// <remarks>
/// Carries <see cref="JobId"/> when the message got far enough to name a usable one, because that is
/// the only identifier an operator can correlate a refusal by — and a job id is not user data, it
/// is the value the submitter is already shown on the result page.
/// </remarks>
internal sealed class EmailJobMessageException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What was wrong. Never quotes the body and never names the recipient.</param>
    /// <param name="jobId">The job id if one was read and valid, otherwise <see langword="null"/>.</param>
    internal EmailJobMessageException(string message, string? jobId = null)
        : base(message)
    {
        JobId = jobId;
    }

    /// <summary>Creates the exception with an inner cause.</summary>
    /// <param name="message">What was wrong.</param>
    /// <param name="innerException">The parse failure underneath.</param>
    internal EmailJobMessageException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The job id, when the message named a usable one.</summary>
    internal string? JobId { get; }
}

/// <summary>
/// Reads and validates the FS-16 §7 message body.
/// </summary>
/// <remarks>
/// <para><b>The body is untrusted input, and two of its fields leave this process.</b>
/// <c>jobId</c> becomes a path segment in a URL a user clicks and <c>email</c> becomes the
/// recipient of an outbound message, so this is the type where a hostile message is stopped rather
/// than the type that hands one on. The job id is parsed as a <see cref="Guid"/> and re-serialised
/// from the parsed value; the address is held to one local part, one <c>@</c> and one domain, because
/// Postmark's <c>To</c> field takes a comma-separated recipient LIST — an address of
/// <c>them@x.example, someone-else@y.example</c> would send one submitter's report to a stranger.
/// </para>
/// <para><b>Strict, not tolerant.</b> Unknown properties are refused, a missing count is refused
/// rather than read as zero, a <c>template</c> other than <c>playground-report</c> is refused, and a
/// <c>resultStatus</c> outside the compat-report schema's six is refused. Every one of those would
/// otherwise put a wrong number or an arbitrary string into a user's inbox, which is the one
/// failure this service must not have — a person reading "0 warnings" cannot tell it came from a
/// producer that renamed the field.</para>
/// <para><b>[OPEN] — E-OPEN-1, the cost of that strictness.</b> The <c>emails</c> message carries no
/// <c>schemaVersion</c> (the converter worker's W-OPEN-5: FS-16 §7 quotes four fields and adding a
/// fifth to a quoted contract would be inventing it). A queue is a rolling-deployment boundary, so
/// the day §7 gains a field this consumer must be deployed BEFORE the producer or every notification
/// is refused. Resolving W-OPEN-5 removes the coupling; until then it is written down here and in
/// this lane's README rather than discovered during a deploy.</para>
/// <para>No failure message quotes the body and none names the address. A message body carries the
/// submitter's e-mail, and this exception's text reaches the log.</para>
/// </remarks>
internal static class EmailJobMessageParser
{
    /// <summary>Characters that may not appear in a recipient's local part or domain.</summary>
    /// <remarks>
    /// The list is short and each entry earns its place: <c>,</c> and <c>;</c> separate recipients in
    /// Postmark's <c>To</c>, <c>&lt;</c> and <c>&gt;</c> and <c>"</c> introduce the display-name form,
    /// and whitespace would let a second address hide behind the first. Control characters are refused
    /// separately, by category.
    /// </remarks>
    private static readonly SearchValues<char> ForbiddenInAddress =
        SearchValues.Create([',', ';', '<', '>', '"', '\\', ' ', '\t']);

    private static readonly JsonSerializerOptions ReaderOptions = new(JsonSerializerDefaults.Web)
    {
        // Web defaults are case-insensitive; FS-16 §7 spells the field names exactly once, so this
        // reads exactly those and a differently-cased twin is an unknown property.
        PropertyNameCaseInsensitive = false,

        // The wire shape is a contract. An extra property means the producer is speaking a schema this
        // job does not know — see E-OPEN-1 above for what that costs and why it is still the right
        // side of the trade.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,

        // Deliberately NOT AllowReadingFromString: the producer writes `"pages": 12` as a number, and
        // accepting `"12"` would let two producers disagree about the wire format while both appeared
        // to work.
        NumberHandling = JsonNumberHandling.Strict,
    };

    /// <summary>Parses one message body.</summary>
    /// <param name="body">
    /// The JSON document. Already base64-decoded: the encoding is the transport's business and
    /// <see cref="Storage.IEmailQueue"/> hands over the decoded text.
    /// </param>
    /// <returns>The validated message.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmailJobMessageException">The body is not a valid FS-16 §7 notification.</exception>
    internal static EmailJobMessage Parse(string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        Wire wire;
        try
        {
            wire = JsonSerializer.Deserialize<Wire>(body, ReaderOptions)
                ?? throw new EmailJobMessageException("the message body is the JSON literal null");
        }
        catch (JsonException e)
        {
            // e.Message names the offending property and position but never its value, so it is safe
            // to keep as the inner exception. Nothing logs an inner exception's message verbatim.
            throw new EmailJobMessageException("the message body is not a well-formed FS-16 §7 notification", e);
        }

        string jobId = ReadJobId(wire.JobId);
        ReadTemplate(wire.Template, jobId);
        string email = ReadEmail(wire.Email, jobId);
        ReportContext context = ReadContext(wire.Context, jobId);

        return new EmailJobMessage(jobId, email, context);
    }

    /// <summary>
    /// Validates the job id as a GUID and returns the canonical spelling of the parsed value.
    /// </summary>
    /// <remarks>
    /// Round-tripping through <see cref="Guid"/> rather than pattern-matching the string is the whole
    /// defence, and here the thing being defended is a link in an outbound email:
    /// <c>Guid.TryParseExact</c> with <c>"D"</c> accepts only the 8-4-4-4-12 hyphenated form and
    /// <c>ToString("D")</c> re-emits it lower-case from the 16 parsed bytes, so whatever the producer
    /// sent, what reaches <c>/playground/r/{jobId}</c> is 36 characters drawn from <c>[0-9a-f-]</c>.
    /// No separator, no scheme, no query, no markup.
    /// </remarks>
    private static string ReadJobId(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new EmailJobMessageException("jobId is missing or empty");
        }

        if (!Guid.TryParseExact(configured, "D", out Guid jobId))
        {
            // Echoed because a jobId is not user data — it is the identifier the submitter is
            // already shown, and an operator cannot correlate a rejection without it.
            throw new EmailJobMessageException($"jobId '{configured}' is not a hyphenated GUID");
        }

        return jobId.ToString("D", CultureInfo.InvariantCulture);
    }

    /// <summary>Refuses any template but the one this job implements.</summary>
    private static void ReadTemplate(string? configured, string jobId)
    {
        if (string.IsNullOrEmpty(configured))
        {
            throw new EmailJobMessageException("template is missing or empty", jobId);
        }

        if (!string.Equals(configured, EmailJobMessage.Template, StringComparison.Ordinal))
        {
            // Echoed for the same reason a jobId is: `template` is a fixed vocabulary, not user
            // content, and an operator debugging a producer needs to see which word it sent.
            throw new EmailJobMessageException(
                $"template '{configured}' is not '{EmailJobMessage.Template}', the only template this "
                + "job sends",
                jobId);
        }
    }

    /// <summary>
    /// Validates the recipient. Never echoed — the address is the one piece of user data here, and
    /// FS-16 §7 confines it to the queue message and the provider's send log.
    /// </summary>
    /// <remarks>
    /// Checked by hand rather than with <c>MailAddress</c>, which accepts display names, angle brackets
    /// and comments — none of which belongs in a queue message, and the first of which is how a second
    /// recipient hides in a field that looks like one address. What is wanted is the narrow thing: one
    /// local part, one <c>@</c>, one dotted domain, and nothing that could split into a list.
    /// </remarks>
    private static string ReadEmail(string? configured, string jobId)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new EmailJobMessageException("email is missing or empty", jobId);
        }

        string email = configured;
        int at = email.IndexOf('@', StringComparison.Ordinal);

        bool usable = at > 0
            && at < email.Length - 1
            && email.IndexOf('@', at + 1) < 0
            && email.AsSpan().IndexOfAny(ForbiddenInAddress) < 0
            && email.AsSpan(at + 1).Contains('.')
            && !email.Any(char.IsControl);

        return usable
            ? email
            : throw new EmailJobMessageException(
                "email is not a single deliverable address: exactly one local part, one '@' and one "
                + "dotted domain are required, and none of ',', ';', '<', '>', '\"', '\\\\', "
                + "whitespace or a control character may appear. The value is not echoed — it is the "
                + "submitter's address and this message reaches the log. Refused rather than trimmed "
                + "or split, because Postmark's 'To' takes a recipient LIST and a value that splits "
                + "would deliver one submitter's report to a stranger",
                jobId);
    }

    private static ReportContext ReadContext(Wire.ContextWire? wire, string jobId)
    {
        if (wire is null)
        {
            throw new EmailJobMessageException("context is missing", jobId);
        }

        Wire.FeaturesWire features = wire.FeatureSummary
            ?? throw new EmailJobMessageException("context.featureSummary is missing", jobId);

        return new ReportContext(
            Count(wire.Pages, "context.pages", jobId),
            ReadResultStatus(wire.ResultStatus, jobId),
            Count(wire.WarningCount, "context.warningCount", jobId),
            new FeatureSummary(
                Count(features.Rendered, "context.featureSummary.rendered", jobId),
                Count(features.Approximated, "context.featureSummary.approximated", jobId),
                Count(features.Unsupported, "context.featureSummary.unsupported", jobId),
                Count(features.Skipped, "context.featureSummary.skipped", jobId)));
    }

    /// <summary>
    /// Reads one count, refusing a missing or negative one.
    /// </summary>
    /// <remarks>
    /// Nullable on the wire so a key the producer dropped is a refusal rather than a zero. That
    /// distinction is the whole reason these are not plain <see cref="int"/>: a rendered "no warnings"
    /// and a producer that renamed <c>warningCount</c> are indistinguishable to the person reading the
    /// email, and only one of them is true.
    /// </remarks>
    private static int Count(int? configured, string field, string jobId) => configured switch
    {
        null => throw new EmailJobMessageException(
            $"{field} is missing; a dropped count would be rendered as zero, which is a statement "
            + "about someone's workbook that nobody checked",
            jobId),
        < 0 => throw new EmailJobMessageException(
            $"{field} is negative, and every count in the FS-16 §7 context is a cardinality",
            jobId),
        _ => configured.Value,
    };

    /// <summary>
    /// Reads <c>resultStatus</c>: one of the compat-report schema's six, or <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// Absent and JSON <c>null</c> are read the same way, and this is the one field where that is
    /// deliberate: both mean "the run produced no readable report", which is exactly one sentence in
    /// the template, so distinguishing them would buy a refusal with no different consequence. An
    /// unrecognised STRING is a different matter and is refused — it would otherwise be an arbitrary
    /// value from a queue message rendered into a user's inbox.
    /// </remarks>
    private static string? ReadResultStatus(string? configured, string jobId)
    {
        if (configured is null)
        {
            return null;
        }

        if (!EmailJobMessage.ReportStatuses.Contains(configured, StringComparer.Ordinal))
        {
            throw new EmailJobMessageException(
                $"context.resultStatus '{configured}' is none of the six values "
                + "schemas/compat-report.v1.schema.json allows for result.status: "
                + string.Join(", ", EmailJobMessage.ReportStatuses),
                jobId);
        }

        return configured;
    }

    /// <summary>
    /// The wire shape, separate from <see cref="EmailJobMessage"/> so the validated type has no state
    /// that could still be invalid: every property here is nullable and unchecked, and none of them is.
    /// </summary>
    private sealed record Wire(string? JobId, string? Email, string? Template, Wire.ContextWire? Context)
    {
        internal sealed record ContextWire(
            int? Pages,
            string? ResultStatus,
            int? WarningCount,
            FeaturesWire? FeatureSummary);

        internal sealed record FeaturesWire(int? Rendered, int? Approximated, int? Unsupported, int? Skipped);
    }
}
