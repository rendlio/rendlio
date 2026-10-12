using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.Samples;

namespace Rendlio.Playground.Api.Endpoints;

/// <summary>
/// The FS-16 §3 public surface this work item lands: the sample gallery, and the first rung of the
/// conversion and diagnose ladders.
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

    /// <summary>FS-16 §3.1 — the conversion ladder. B2-08 lands steps 2 and on.</summary>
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
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static void Map(
        IEndpointRouteBuilder routes,
        IConfiguration configuration,
        SampleGalleryResponse gallery,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(gallery);
        ArgumentNullException.ThrowIfNull(logger);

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

        // FS-16 §3.1 step 1 and §3.2's ladder, first rung only. The gate goes first and stays
        // first: B2-08 and B2-10 add Turnstile, size limits, queueing and the job record BELOW
        // this line, never above it.
        routes.MapPost(ConversionsPath, () => Ladder(configuration, logger, "B2-08"));
        routes.MapPost(DiagnosePath, () => Ladder(configuration, logger, "B2-10"));
    }

    /// <summary>
    /// The ladder as of this work item: the kill switch, then an honest refusal.
    /// </summary>
    /// <remarks>
    /// 501 rather than a fabricated success. The route has to exist now — the site island and the
    /// kill-switch drill (B2-19) need something to call, and <c>play-killswitch-body</c> is a
    /// fixture on this path — but claiming to have accepted a conversion would be a lie the
    /// caller could not detect.
    /// </remarks>
    private static IResult Ladder(IConfiguration configuration, ILogger logger, string workItem)
    {
        if (KillSwitch.IsClosed(configuration))
        {
            return ApiErrors.TemporarilyDisabledResult();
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
