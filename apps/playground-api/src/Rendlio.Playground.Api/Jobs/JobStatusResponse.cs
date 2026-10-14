using System.Text.Json.Serialization;

namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// The body of <c>GET /v1/conversions/{jobId}</c> (FS-16 §3.2).
/// </summary>
/// <remarks>
/// <para>The shape is §3.2's, exactly, and B1 mocks it from that text (FS-17 Open decision 1):
/// <c>status</c> always, then <c>resultUrl</c>, <c>reportUrl</c> and <c>thumbnails</c> when the job
/// is <c>done</c>, and <c>error</c> when it <c>failed</c>. A renamed member or an added one is an
/// FS-16 §3.2 change and therefore an RFC — contract, client and mocked fixtures in one PR — never a
/// silent drift.</para>
/// <para><b>Absent, not null.</b> Every conditional member is omitted when it does not apply, the
/// way <c>killSwitch</c> is omitted from every error but one. §3.2 says these are "present only
/// when <c>done</c>", and a client that reads presence would see <c>"resultUrl": null</c> as a
/// present member with a broken value.</para>
/// <para><b>Nothing from the job record leaks in.</b> <c>exitCode</c>, <c>pages</c>,
/// <c>startedUtc</c> and <c>finishedUtc</c> are in <c>status.json</c> and are not members here,
/// because §3.2 does not list them — the job record is an internal document, not this response
/// under a different name.</para>
/// </remarks>
internal sealed record JobStatusResponse
{
    /// <summary>One of <see cref="JobStatusWire.All"/>. The only member every response carries.</summary>
    public required string Status { get; init; }

    /// <summary>The converted PDF, read-only for one hour. <c>done</c> convert jobs only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResultUrl { get; init; }

    /// <summary>
    /// The compat report (schema v1), read-only for one hour. Present on every <c>done</c> job —
    /// and, per §3.4, the only URL a diagnose job carries.
    /// </summary>
    /// <remarks>
    /// The report is served through the SAS verbatim: FAMILY-CONTRACTS makes compat-report schema v1
    /// the artefact, so this API hands out a link to the worker's own file rather than a transformed
    /// copy of it.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReportUrl { get; init; }

    /// <summary>Page thumbnails in page order, read-only for one hour. <c>done</c> convert jobs only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Thumbnails { get; init; }

    /// <summary>Why the job failed. <c>failed</c> jobs only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JobStatusError? Error { get; init; }
}

/// <summary>The <c>error</c> object of a <c>failed</c> job (FS-16 §3.2).</summary>
/// <param name="Code">One of <see cref="JobErrorCodes.All"/>, stable — clients switch on it.</param>
/// <param name="Message">
/// A fixed caller-facing sentence for that code. Never the worker's own text: see
/// <see cref="JobErrorCodes"/>.
/// </param>
/// <remarks>
/// Deliberately a second type rather than a reuse of <c>Errors.ApiError</c>. That one is the
/// envelope of a FAILED HTTP response and its codes are the transport's; this one rides inside a
/// <c>200</c> and its codes are the job's. Sharing a type would make a rename in either catalogue
/// silently change the other.
/// </remarks>
internal sealed record JobStatusError(string Code, string Message);
