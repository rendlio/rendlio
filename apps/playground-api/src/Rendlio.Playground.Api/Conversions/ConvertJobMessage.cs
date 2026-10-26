using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// The FS-16 §4 queue message, the whole of it:
/// <c>{ "schemaVersion": 1, "jobId": "…", "mode": "convert"|"diagnose",
/// "inputBlob": "uploads/…/in.xlsx", "options": { … }, "enqueuedUtc": "…" }</c>.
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
    internal const string ConvertMode = "convert";

    /// <summary>The <c>mode</c> the FS-16 §3.4 diagnose ladder enqueues.</summary>
    /// <remarks>
    /// One queue and two modes, which is why §4 has a discriminator rather than two queues: §3.4's
    /// worker "runs <c>rendlio sheets diagnose</c>" over the same upload, and the difference is the
    /// pipeline rather than the transport.
    /// </remarks>
    internal const string DiagnoseMode = "diagnose";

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

    /// <summary>
    /// Which pipeline the worker runs — <see cref="ConvertMode"/> or <see cref="DiagnoseMode"/>.
    /// </summary>
    /// <remarks>
    /// <c>required</c> rather than defaulted to <see cref="ConvertMode"/>, and that is the failure
    /// direction that matters: a defaulted discriminator would let a future producer forget the
    /// member and have a diagnose job run as a conversion — rendering a workbook somebody asked us
    /// only to look at. <see cref="For"/> is the one thing that sets it.
    /// </remarks>
    [JsonPropertyName("mode")]
    [JsonPropertyOrder(2)]
    public required string Mode { get; init; }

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
    /// <param name="mode">
    /// Which ladder accepted it — the route, never anything the caller supplied.
    /// </param>
    /// <param name="options">The step 8 options.</param>
    /// <param name="enqueuedUtc">The clock's reading at step 11.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentException"><paramref name="jobId"/> is null or blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="mode"/> is not one of the two pipelines §4 spells.
    /// </exception>
    internal static ConvertJobMessage For(
        string jobId,
        Jobs.JobMode mode,
        ConversionOptions options,
        DateTimeOffset enqueuedUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        ArgumentNullException.ThrowIfNull(options);

        return new ConvertJobMessage
        {
            JobId = jobId,
            Mode = Wire(mode),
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

    /// <summary>How a pipeline is spelled on the wire — §4's two values and no third.</summary>
    /// <remarks>
    /// <para>The <see cref="Jobs.JobMode"/> enum is this service's in-process name for the pair of
    /// pipelines; this method is the PRODUCER's spelling table for it, and
    /// <c>Jobs.JobStatusDocument</c> holds the READER's. Two tables rather than one shared
    /// attribute-driven mapping, because §4 (the message this service writes) and §5 step 6 (the
    /// record the worker writes) are two contracts that happen to agree today — a rename forced on
    /// one of them must not silently move the other.</para>
    /// <para>An unrecognised value throws rather than falling back to <see cref="ConvertMode"/>, for
    /// the reason the reader refuses an unrecognised <c>mode</c>: defaulting is the one direction
    /// that leaks, because it would run a rendering pipeline over a workbook whose owner asked only
    /// for a diagnosis.</para>
    /// </remarks>
    private static string Wire(Jobs.JobMode mode) => mode switch
    {
        Jobs.JobMode.Convert => ConvertMode,
        Jobs.JobMode.Diagnose => DiagnoseMode,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "not an FS-16 §4 pipeline"),
    };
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
