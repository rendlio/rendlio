using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Endpoints;

/// <summary>
/// <c>GET /v1/conversions/{jobId}</c> — FS-16 §3.2 job status, and the SAS URLs a finished job
/// answers with.
/// </summary>
/// <remarks>
/// <para><b>One route for both ladders.</b> FS-16 §3.4: "Status is polled via the same
/// <c>GET /v1/conversions/{jobId}</c>". There is deliberately no <c>GET /v1/diagnose/{jobId}</c> —
/// a second route would be a second contract for one answer, and the difference between the two
/// pipelines is a property of the job, not of the path.</para>
/// <para><b>The kill switch does not reach here, and that is an FS-16 [OPEN] with a documented
/// fallback.</b> §3.1 step 1 is the first rung of the two POST ladders; §3.2's resolution is stated
/// as three cases and has no gate among them. Gating a status poll would strand every job the
/// service had already accepted — the caller holds an identifier for work that is still running and
/// has no other way to learn what became of it — and §8.3 makes the switch a lever against accepting
/// NEW work, which a read of an existing job is not. Recorded in the README; if FS-16 answers
/// otherwise, this is one gate call.</para>
/// <para><b>Storage is a port, and its absence is an answer.</b> The blob adapters behind
/// <see cref="IJobStore"/> and <see cref="IArtefactSasMinter"/> are registered only when a revision
/// names a storage account (<see cref="JobStorageRegistration"/>); with none named — the developer
/// loop's state — this route answers <c>501 not_implemented</c> for every identifier alike, so
/// nothing about the grammar can be read off the difference, rather than a fabricated <c>404</c>,
/// which would tell a caller its job does not exist when the truth is that this service has not
/// looked.</para>
/// </remarks>
internal static partial class JobStatusEndpoint
{
    /// <summary>The route: the conversions collection, plus the job identifier.</summary>
    internal const string Path = PlaygroundEndpoints.ConversionsPath + "/{jobId}";

    /// <summary>Maps the route.</summary>
    /// <param name="routes">The route builder.</param>
    /// <param name="logger">
    /// Where the route records that it has no store to read, and where the resolver records a worker
    /// drifting from the <c>status.json</c> contract.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static void Map(IEndpointRouteBuilder routes, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(logger);

        // The two ports are resolved inside the handler rather than bound as handler parameters:
        // minimal-API binding treats an unregistered type as a body or route value instead of a
        // service, so a missing adapter would surface as a binding failure rather than as the 501
        // this route means it to be.
        routes.MapGet(Path, (HttpContext context, string jobId) => HandleAsync(context, jobId, logger));
    }

    private static async Task<IResult> HandleAsync(HttpContext context, string jobId, ILogger logger)
    {
        // Set before anything that can answer. The `done` body carries capability URLs — holding one
        // IS the authorisation to read that blob — so a cache between this service and the caller
        // must never keep a copy to hand to the next visitor. FS-16 §1 puts this service behind
        // Cloudflare, which makes that a real shared cache rather than a hypothetical one. It also
        // keeps a poll honest: a cached `queued` would outlive the job it described.
        context.Response.Headers.CacheControl = "no-store";

        IServiceProvider services = context.RequestServices;
        IJobStore? store = services.GetService<IJobStore>();
        IArtefactSasMinter? minter = services.GetService<IArtefactSasMinter>();

        if (store is null || minter is null)
        {
            // Checked BEFORE the grammar, on purpose: answering 404 for a malformed identifier and
            // 501 for a well-formed one would publish the grammar through the status code.
            StorageNotConfigured(logger);
            return ApiErrors.NotImplementedResult();
        }

        if (!JobId.IsWellFormed(jobId))
        {
            return ApiErrors.NoSuchJobResult();
        }

        TimeProvider time = services.GetRequiredService<TimeProvider>();

        JobStatusResponse? response = await JobStatusResolver
            .ResolveAsync(jobId, store, minter, logger, time.GetUtcNow(), context.RequestAborted)
            .ConfigureAwait(false);

        return response is null ? ApiErrors.NoSuchJobResult() : TypedResults.Ok(response);
    }

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Warning,
        Message = "A job status was requested but this revision names no storage account, so the route answers 501. Set PLAY_STORAGE_ACCOUNT to serve it.")]
    private static partial void StorageNotConfigured(ILogger logger);
}
