using System.Globalization;
using System.Text.Json;

namespace Rendlio.Playground.Worker.Jobs;

/// <summary>
/// A queue message that is not a valid FS-16 §4 job.
/// </summary>
/// <remarks>
/// Carries <see cref="JobId"/> when the message got far enough to name one, because that is the
/// difference between a failure the submitter can see and one only the log records: with an id the
/// worker still writes <c>results/{jobId}/status.json</c>, without one there is nowhere to write it.
/// </remarks>
internal sealed class JobMessageException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What was wrong with the message. Never quotes the message body.</param>
    /// <param name="jobId">The job id if one was read and valid, otherwise <see langword="null"/>.</param>
    internal JobMessageException(string message, string? jobId = null)
        : base(message)
    {
        JobId = jobId;
    }

    /// <summary>Creates the exception with an inner cause.</summary>
    /// <param name="message">What was wrong with the message.</param>
    /// <param name="innerException">The parse failure underneath.</param>
    internal JobMessageException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The job id, when the message named a usable one.</summary>
    internal string? JobId { get; }
}

/// <summary>
/// Reads and validates the FS-16 §4 message body.
/// </summary>
/// <remarks>
/// <para><b>The body is untrusted input.</b> It arrives over a queue, and two of its fields become
/// filesystem and blob paths — so this is the type where a hostile message is stopped, not the type
/// that hands one on. <see cref="JobMessage.JobId"/> is parsed as a <see cref="Guid"/> and
/// <em>re-serialised from the parsed value</em>, which is what makes <c>{workRoot}/{jobId}</c> and
/// <c>results/{jobId}/status.json</c> safe: a <c>jobId</c> of <c>../../etc</c> never becomes a path
/// segment because it never becomes a <see cref="Guid"/>.</para>
/// <para>Strict, not tolerant: unknown properties are refused, a <c>schemaVersion</c> other than 1 is
/// refused, and a <c>mode</c> outside the two FS-16 spells is refused. A queue consumer that guesses
/// at a shape it does not recognise produces a wrong answer where a refusal would have produced a
/// visible one — and the FS-16 §4 poison path exists precisely to give that refusal somewhere to go.
/// </para>
/// <para>No failure message ever quotes the body. A message body carries an email address
/// (<c>options.email</c>) and a blob path, and this exception's text reaches the log.</para>
/// </remarks>
internal static class JobMessageParser
{
    private static readonly JsonSerializerOptions ReaderOptions = new(JsonSerializerDefaults.Web)
    {
        // Web defaults are case-insensitive; FS-16 §4 spells the field names exactly once, so the
        // worker reads exactly those and a differently-cased twin is an unknown property.
        PropertyNameCaseInsensitive = false,

        // The wire shape is a contract. An extra property means the producer is speaking a schema
        // this worker does not know, which is the same situation as a bumped schemaVersion.
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,

        // Deliberately NOT AllowReadingFromString: FS-16 §4 shows `"schemaVersion": 1` as a number
        // and `"pdfa": false` as a boolean, and accepting `"1"` and `"false"` would let two
        // producers disagree about the wire format while both appeared to work.
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict,
    };

    /// <summary>Parses one message body.</summary>
    /// <param name="body">
    /// The JSON document. Already base64-decoded: the encoding is the transport's business and
    /// <see cref="Storage.IJobQueue"/> hands over the decoded text.
    /// </param>
    /// <returns>The validated message.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    /// <exception cref="JobMessageException">The body is not a valid FS-16 §4 message.</exception>
    internal static JobMessage Parse(string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        Wire wire;
        try
        {
            wire = JsonSerializer.Deserialize<Wire>(body, ReaderOptions)
                ?? throw new JobMessageException("the message body is the JSON literal null");
        }
        catch (JsonException e)
        {
            // e.Message names the offending property and position but never its value, so it is safe
            // to keep as the inner exception. Nothing logs an inner exception's message verbatim.
            throw new JobMessageException("the message body is not a well-formed FS-16 §4 job", e);
        }

        if (wire.SchemaVersion != JobMessage.SupportedSchemaVersion)
        {
            // Reported WITH the job id when the body carried a usable one, even though the version is
            // one this worker does not implement: `jobId` is the field a newer producer is least
            // likely to have moved, and having it is the difference between the submitter seeing
            // `failed` and seeing a job that never answers. When it is not usable there is simply
            // nowhere to write, and the refusal is the log's alone.
            throw new JobMessageException(
                $"schemaVersion {wire.SchemaVersion.ToString(CultureInfo.InvariantCulture)} is not "
                + $"{JobMessage.SupportedSchemaVersion.ToString(CultureInfo.InvariantCulture)}, "
                + "the only version this worker implements",
                Guid.TryParseExact(wire.JobId, "D", out Guid reportable)
                    ? reportable.ToString("D", CultureInfo.InvariantCulture)
                    : null);
        }

        string jobId = ReadJobId(wire.JobId);
        JobMode mode = ReadMode(wire.Mode, jobId);
        string inputBlob = ReadInputBlob(wire.InputBlob, jobId);
        DateTimeOffset enqueuedUtc = ReadEnqueuedUtc(wire.EnqueuedUtc, jobId);

        JobOptions options = wire.Options is null
            ? JobOptions.None
            : new JobOptions(
                wire.Options.Pdfa,
                string.IsNullOrWhiteSpace(wire.Options.Email) ? null : wire.Options.Email,
                wire.Options.MarketingOptIn,
                wire.Options.CorpusOptIn);

        return new JobMessage(jobId, mode, inputBlob, options, enqueuedUtc);
    }

    /// <summary>
    /// Validates the job id as a GUID and returns the canonical spelling of the parsed value.
    /// </summary>
    /// <remarks>
    /// Round-tripping through <see cref="Guid"/> rather than pattern-matching the string is the whole
    /// defence. FS-16 §4's example is a GUID, <c>Guid.TryParseExact</c> with <c>"D"</c> accepts only
    /// the 8-4-4-4-12 hyphenated form, and <c>ToString("D")</c> then re-emits it lower-case from the
    /// 16 parsed bytes — so whatever the producer sent, what reaches a path is 36 characters drawn
    /// from <c>[0-9a-f-]</c>. No separator, no dot segment, no absolute root, no NUL.
    /// </remarks>
    private static string ReadJobId(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new JobMessageException("jobId is missing or empty");
        }

        if (!Guid.TryParseExact(configured, "D", out Guid jobId))
        {
            // The value is echoed because a jobId is not user data — it is the identifier the
            // submitter is already shown, and an operator cannot correlate a rejection without it.
            throw new JobMessageException($"jobId '{configured}' is not a hyphenated GUID");
        }

        return jobId.ToString("D", CultureInfo.InvariantCulture);
    }

    private static JobMode ReadMode(string? configured, string jobId) => configured switch
    {
        "convert" => JobMode.Convert,
        "diagnose" => JobMode.Diagnose,
        null or "" => throw new JobMessageException("mode is missing or empty", jobId),

        // Echoed for the same reason a jobId is: `mode` is a fixed vocabulary, not user content, and
        // an operator debugging a producer needs to see which word it sent.
        _ => throw new JobMessageException(
            $"mode '{configured}' is neither 'convert' nor 'diagnose'", jobId),
    };

    /// <summary>
    /// Validates the input blob path. Never echoed — a blob path is content-adjacent, and the FS-16
    /// logging rule keeps it out of every message this worker produces.
    /// </summary>
    /// <remarks>
    /// The path is not otherwise constrained here: it is the API's to choose (FS-16 §3.1 writes
    /// <c>uploads/{jobId}/in.xlsx</c>), the blob client resolves it against a fixed container, and
    /// this worker only ever passes it back to <see cref="Storage.IJobBlobStore"/>. What it never
    /// does is derive a local filename from it — see <see cref="JobMessage.InputFileName"/>.
    /// </remarks>
    private static string ReadInputBlob(string? configured, string jobId) =>
        string.IsNullOrWhiteSpace(configured)
            ? throw new JobMessageException("inputBlob is missing or empty", jobId)
            : configured;

    private static DateTimeOffset ReadEnqueuedUtc(string? configured, string jobId)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new JobMessageException("enqueuedUtc is missing or empty", jobId);
        }

        // RoundtripKind keeps the offset the producer wrote instead of reinterpreting a Z-suffixed
        // instant in the host's zone — the worker runs in UTC but nothing guarantees a test host does.
        if (!DateTimeOffset.TryParse(
                configured,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out DateTimeOffset enqueuedUtc))
        {
            throw new JobMessageException($"enqueuedUtc '{configured}' is not an ISO-8601 instant", jobId);
        }

        return enqueuedUtc;
    }

    /// <summary>
    /// The wire shape, separate from <see cref="JobMessage"/> so the validated type has no state that
    /// could still be invalid: every property here is nullable and unchecked, and none of them is.
    /// </summary>
    private sealed record Wire(
        int SchemaVersion,
        string? JobId,
        string? Mode,
        string? InputBlob,
        Wire.OptionsWire? Options,
        string? EnqueuedUtc)
    {
        internal sealed record OptionsWire(bool Pdfa, string? Email, bool MarketingOptIn, bool CorpusOptIn);
    }
}
