namespace Rendlio.Playground.Api.Conversions;

/// <summary>
/// FS-16 §3.1 step 12's body: <c>{ "jobId": "…", "statusUrl": "/v1/conversions/{jobId}" }</c> — from
/// both POST ladders, because §3.4 polls "the same <c>GET /v1/conversions/{jobId}</c>".
/// </summary>
/// <param name="JobId">The step 9 identifier, lower-case hyphenated.</param>
/// <param name="StatusUrl">
/// Where the caller polls — <b>relative</b>, exactly as §3.1 writes it. The island is served from
/// <c>rendlio.com</c> and calls <c>api.rendlio.com</c>, so it resolves this against the API base it
/// already holds; an absolute URL here would hard-code that base into every 202 and would have to be
/// a setting to survive a staging deployment.
/// </param>
/// <remarks>
/// Two members and no others. A <c>status</c>, an <c>expiresAt</c> or a <c>reportUrl</c> would each
/// be gold-plating a shape B1 has already mocked from the FS text (FS-17 Open decision 1): the job
/// is queued and nothing else is known about it yet, which is precisely what
/// <c>GET /v1/conversions/{jobId}</c> is for.
/// </remarks>
internal sealed record ConversionAccepted(string JobId, string StatusUrl);
