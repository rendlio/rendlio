using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Samples;

namespace Rendlio.Playground.Api.Endpoints;

/// <summary>
/// The FS-16 §3 public surface: the sample gallery, the conversion ladder
/// (<see cref="ConversionEndpoint"/>) and the first rungs of the diagnose one.
/// </summary>
/// <remarks>
/// Every path is under <c>/v1/</c> and carries no engine or product token — <c>api.rendlio.com</c>
/// is the one hosted-API base for the whole suite, so a path that named the engine would stop being
/// reusable the moment a second product shipped behind it (FAMILY-CONTRACTS).
/// </remarks>
internal static partial class PlaygroundEndpoints
{
    /// <summary>FS-16 §3.3 — the static sample gallery.</summary>
    internal const string SamplesPath = "/v1/samples";

    /// <summary>FS-16 §3.1 — the conversion ladder, complete (<see cref="ConversionEndpoint"/>).</summary>
    internal const string ConversionsPath = "/v1/conversions";

    /// <summary>The diagnose ladder. B2-10 lands steps 2 and on.</summary>
    internal const string DiagnosePath = "/v1/diagnose";

    /// <summary>Maps the surface.</summary>
    /// <param name="routes">The route builder.</param>
    /// <param name="configuration">
    /// The configuration root the kill switch is read from. Captured as an instance, not as a
    /// value: indexing it happens inside the handler, once per request (see <see cref="KillSwitch"/>).
    /// </param>
    /// <param name="gallery">The gallery response, composed once at startup.</param>
    /// <param name="logger">Where the ladder records a request for a route it cannot serve yet.</param>
    /// <param name="rateLimiter">The FS-16 §8.2 rate check — step 3 of the ladder.</param>
    /// <param name="clientIpHeader">
    /// The header the caller's address is read from, or empty for the socket address alone
    /// (<see cref="RateLimiting.ClientIp"/>).
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static void Map(
        IEndpointRouteBuilder routes,
        IConfiguration configuration,
        SampleGalleryResponse gallery,
        ILogger logger,
        IRateLimiter rateLimiter,
        string clientIpHeader)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(gallery);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(rateLimiter);
        ArgumentNullException.ThrowIfNull(clientIpHeader);

        // FS-16 §3.3: static JSON, no Turnstile, no rate limit beyond Cloudflare's defaults, no
        // queue — and NO kill-switch gate. "It keeps working when PLAY_ENABLED=false — the gallery
        // is exactly what the site falls back to when the kill switch is on (PLAY-40)."
        routes.MapGet(SamplesPath, (HttpContext context) =>
        {
            // This response varies by Origin — the allow-origin header is there or not depending on
            // it — and a single-origin CORS policy makes ASP.NET Core omit Vary. FS-16 §1 puts this
            // service behind Cloudflare and §3.3 talks about long-lived cache headers for the
            // gallery, so a shared cache could otherwise store the no-Origin response and serve it
            // to the island, breaking the gallery in the browser precisely when the kill switch has
            // sent the island there. Declared here rather than left for whichever WI adds
            // Cache-Control, because by then the bug would be live.
            context.Response.Headers.Append("Vary", "Origin");
            return TypedResults.Ok(gallery);
        });

        // FS-16 §3.1, all twelve steps, in ConversionEndpoint — which starts with the same two rungs
        // the diagnose ladder below still ends at, in the same order, and continues past them.
        // The CancellationToken parameter is load-bearing twice over. Minimal APIs bind it to
        // HttpContext.RequestAborted, so a caller who hangs up stops the storage round trips they
        // started; and it is what keeps the lambda's shape off RequestDelegate — a handler that is
        // exactly `HttpContext -> Task` binds as one, and a RequestDelegate DISCARDS the IResult,
        // answering 200 with an empty body (ASP0016).
        routes.MapPost(
            ConversionsPath,
            (HttpContext context, CancellationToken cancellationToken) =>
                ConversionEndpoint.HandleAsync(
                    context, configuration, logger, rateLimiter, clientIpHeader, cancellationToken));

        // FS-16 §3.4's ladder is B2-10's: steps 1 and 3, in that order, then an honest refusal. The
        // gate goes first and stays first, and the rate check stays under it — B2-10 adds the size
        // limit, the parse, Turnstile, the upload and the queue BELOW them, never above the gate.
        routes.MapPost(
            DiagnosePath,
            (HttpContext context, CancellationToken cancellationToken) =>
                LadderAsync(context, configuration, logger, rateLimiter, clientIpHeader, "B2-10", cancellationToken));
    }

    /// <summary>
    /// The diagnose ladder as of B2-09: the kill switch, the rate check, then an honest refusal.
    /// </summary>
    /// <remarks>
    /// <para>501 rather than a fabricated success. The route has to exist now — the site island and
    /// the kill-switch drill (B2-19) need something to call, and <c>play-killswitch-body</c> is a
    /// fixture on this path — but claiming to have accepted a diagnosis would be a lie the caller
    /// could not detect.</para>
    /// <para><b>The rate check counts a request that then answers 501</b>, and that is deliberate
    /// rather than an oversight of the interim state: FS-16 §8.2 counts requests to the two POST
    /// routes, and a limiter that only started counting once the work below it landed would be a
    /// limiter nothing had ever exercised on the day it first mattered.</para>
    /// <para><b>The two routes share one counter.</b> §8.2's limits are "conversions + diagnoses
    /// combined", so nothing about which route was called reaches
    /// <see cref="IRateLimiter.TryAcquireAsync"/> — the key is the caller and the window, and that
    /// is the whole of it. <see cref="ConversionEndpoint"/> makes the same call with the same key.</para>
    /// <para><b>No FS-16 §9 counter is emitted here.</b> Those two are the conversion ladder's, and
    /// the diagnose ladder's own metric decisions belong to the work item that lands its rungs —
    /// counting a 501 as a rejected upload would put a number nobody chose on a dashboard.</para>
    /// </remarks>
    private static async Task<IResult> LadderAsync(
        HttpContext context,
        IConfiguration configuration,
        ILogger logger,
        IRateLimiter rateLimiter,
        string clientIpHeader,
        string workItem,
        CancellationToken cancellationToken)
    {
        if (KillSwitch.IsClosed(configuration))
        {
            return ApiErrors.TemporarilyDisabledResult();
        }

        // Resolved here and passed straight in: the address exists as a local for the length of one
        // call and reaches nothing but the hash (FS-16 §8.2, "only counts stored, never raw IPs").
        RateLimitDecision decision = await rateLimiter
            .TryAcquireAsync(ClientIp.Resolve(context, clientIpHeader), cancellationToken)
            .ConfigureAwait(false);

        if (!decision.IsAllowed)
        {
            return ApiErrors.RateLimitedResult(decision.RetryAfterSeconds);
        }

        // The work item goes in the log, not in the response: which item implements the route is
        // planning metadata and api.rendlio.com is not where a caller reads our backlog. The line
        // itself is worth having — it says somebody is calling a route we have not built.
        LadderPending(logger, workItem);
        return ApiErrors.NotImplementedResult();
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "A request reached a playground ladder that is not implemented yet ({WorkItem} lands it).")]
    private static partial void LadderPending(ILogger logger, string workItem);
}
