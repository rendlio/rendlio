using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// The FS-16 §4 queue message, the whole of it:
/// <c>{ "schemaVersion": 1, "jobId": "…", "mode": "convert", "inputBlob": "uploads/…/in.xlsx",
/// "options": { … }, "enqueuedUtc": "…" }</c>.
/// </summary>
/// <remarks>
/// <para><b>This is a contract with a consumer written from the same FS text</b> — the Lane B
/// converter worker, whose own work item reads §4 rather than this file. A renamed member, a
/// dropped one or an extra one is an FS-16 §4 change and therefore an RFC, never a silent drift
/// (FS-17 Open decision 1 makes the same rule for the HTTP shapes).</para>
/// <para><b>The member order is §4's</b>, pinned with <see cref="JsonPropertyOrderAttribute"/>
/// rather than left to declaration order. Nothing on the consuming side depends on it — JSON
/// objects are unordered — but the message is a determinism surface: the same job enqueued twice
/// has to produce the same bytes, and a reader diffing a captured message against §4 should not
/// have to sort it first.</para>
/// <para><b><c>email</c> is always present, as <c>null</c> when the caller gave none.</b> §4's
/// example shows the member with a value and §3.1 types it <c>string?</c>; emitting the key
/// unconditionally makes the options object a fixed four-member shape the consumer can bind
/// without an optional-member branch. Recorded as an FS-16 §4 [OPEN] in the lane README — the
/// alternative, omitting it, is the same information and a different shape, and §4 does not say
/// which.</para>
/// <para><b>Nothing derived from the upload is in here beyond what §4 lists.</b> No filename, no
/// size, no hash, no address: §3.1 step 10 drops the filename at the boundary and the rest was
/// never collected.</para>
/// </remarks>
internal sealed record ConvertJobMessage
{
    /// <summary>The only <c>schemaVersion</c> this producer writes.</summary>
    internal const int CurrentSchemaVersion = 1;

    /// <summary>The <c>mode</c> the FS-16 §3.1 conversion ladder enqueues.</summary>
    /// <remarks>
    /// A constant rather than a parameter: §3.4's diagnose ladder is B2-10's, it enqueues
    /// <c>diagnose</c>, and the discriminator belongs to whichever ladder wrote the message. One
    /// queue, two modes, and this file only ever writes the one it is the ladder for.
    /// </remarks>
    internal const string ConvertMode = "convert";

    /// <summary>
    /// The instant format §4's example uses: whole seconds, UTC, <c>Z</c>.
    /// </summary>
    /// <remarks>
    /// Sub-second precision is truncated deliberately. §4 spells
    /// <c>"2026-08-19T09:15:00Z"</c>, the field is a record of when the job was accepted rather
    /// than a measurement, and a format with a variable-length fractional part would make the
    /// message's bytes depend on the clock's resolution.
    /// </remarks>
    internal const string InstantFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web)
    {
        // Not the Web default of camelCase-from-property-name: every wire name below is stated on
        // its property, so the naming policy has nothing left to decide and turning it off is what
        // says so.
        PropertyNamingPolicy = null,

        // Compact, and no unicode-escaping surprises beyond the strict default: the message is read
        // by a worker, not by a person, and the default encoder escapes anything non-ASCII — which
        // is exactly right for an `email` that could carry an internationalised domain.
        WriteIndented = false,
    };

    /// <summary>FS-16 §4's <c>schemaVersion</c>. Always <see cref="CurrentSchemaVersion"/>.</summary>
    [JsonPropertyName("schemaVersion")]
    [JsonPropertyOrder(0)]
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>The job's identifier — the same one step 12 answers with.</summary>
    [JsonPropertyName("jobId")]
    [JsonPropertyOrder(1)]
    public required string JobId { get; init; }

    /// <summary>Which pipeline the worker runs. Always <see cref="ConvertMode"/> from this ladder.</summary>
    [JsonPropertyName("mode")]
    [JsonPropertyOrder(2)]
    public string Mode { get; init; } = ConvertMode;

    /// <summary>
    /// The uploaded workbook's path, container included: <c>uploads/{jobId}/in.xlsx</c>.
    /// </summary>
    [JsonPropertyName("inputBlob")]
    [JsonPropertyOrder(3)]
    public required string InputBlob { get; init; }

    /// <summary>The FS-16 §3.1 <c>options</c> object, as parsed at step 8.</summary>
    [JsonPropertyName("options")]
    [JsonPropertyOrder(4)]
    public required ConvertJobOptions Options { get; init; }

    /// <summary>When the ladder accepted the job, in <see cref="InstantFormat"/>.</summary>
    [JsonPropertyName("enqueuedUtc")]
    [JsonPropertyOrder(5)]
    public required string EnqueuedUtc { get; init; }

    /// <summary>Composes the §4 message for one accepted job.</summary>
    /// <param name="jobId">The step 9 identifier.</param>
    /// <param name="options">The step 8 options.</param>
    /// <param name="enqueuedUtc">The clock's reading at step 11.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentException"><paramref name="jobId"/> is null or blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    internal static ConvertJobMessage For(string jobId, ConversionOptions options, DateTimeOffset enqueuedUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        ArgumentNullException.ThrowIfNull(options);

        return new ConvertJobMessage
        {
            JobId = jobId,
            InputBlob = Jobs.JobBlobs.UploadsContainer + "/" + Jobs.JobBlobs.Upload(jobId),
            Options = new ConvertJobOptions
            {
                Pdfa = options.Pdfa,
                Email = options.Email,
                MarketingOptIn = options.MarketingOptIn,
                CorpusOptIn = options.CorpusOptIn,
            },
            EnqueuedUtc = enqueuedUtc.ToUniversalTime().ToString(InstantFormat, CultureInfo.InvariantCulture),
        };
    }

    /// <summary>The message as the bytes that go on the queue.</summary>
    /// <returns>The UTF-8 JSON.</returns>
    internal BinaryData ToPayload() => new(JsonSerializer.SerializeToUtf8Bytes(this, WireOptions));
}

/// <summary>
/// The <c>options</c> object inside the FS-16 §4 message — the same four members §3.1's form field
/// carries, after validation.
/// </summary>
/// <remarks>
/// A separate type from <see cref="ConversionOptions"/> on purpose. That one is a PARSER for
/// caller-supplied JSON and is strict about what it will accept; this one is a WRITER for a message
/// the worker binds. Sharing one type would make the queue message's shape a consequence of the
/// request parser's attributes, so a change made for one side's reasons would silently move the
/// other side's contract.
/// </remarks>
internal sealed record ConvertJobOptions
{
    /// <summary>Whether the caller asked for PDF/A-2b.</summary>
    [JsonPropertyName("pdfa")]
    [JsonPropertyOrder(0)]
    public required bool Pdfa { get; init; }

    /// <summary>Where the result link goes, or <see langword="null"/>.</summary>
    [JsonPropertyName("email")]
    [JsonPropertyOrder(1)]
    public required string? Email { get; init; }

    /// <summary>Whether the caller opted in to marketing.</summary>
    [JsonPropertyName("marketingOptIn")]
    [JsonPropertyOrder(2)]
    public required bool MarketingOptIn { get; init; }

    /// <summary>The URS COR-03 / PLAY-22 corpus consent.</summary>
    [JsonPropertyName("corpusOptIn")]
    [JsonPropertyOrder(3)]
    public required bool CorpusOptIn { get; init; }
}
