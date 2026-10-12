using System.Reflection;

namespace Rendlio.Playground.Api.Endpoints;

/// <summary>
/// <c>GET /health</c> — the container probe: 200 and the deployed version, no auth and no data.
/// </summary>
/// <remarks>
/// <para>Not in FS-16, deliberately: the ACA revision needs a liveness/readiness target, and a
/// probe is neither versioned nor public API. It therefore stays out of the <c>/v1/*</c> grammar —
/// that prefix is the public contract on <c>api.rendlio.com</c>, and putting a probe under it would
/// make the probe part of that contract.</para>
/// <para><b>The kill switch does not reach here.</b> If it did, flipping <c>PLAY_ENABLED</c> to
/// <c>false</c> would fail the platform's probe, kill the revision, and take the sample gallery down
/// with it — and the gallery is exactly what the site falls back to (FS-16 §3.3, PLAY-40).</para>
/// <para>The response carries no configuration: an anonymous endpoint that echoed settings would be
/// an unauthenticated read of the app's configuration. The version is the assembly's own, which is
/// what makes the probe useful — it says which build answered.</para>
/// </remarks>
internal static class HealthEndpoint
{
    /// <summary>The route. Outside <c>/v1/*</c>, and pinned by the test suite.</summary>
    internal const string Path = "/health";

    /// <summary>The service name in the body, for a shared ingress.</summary>
    internal const string ServiceName = "playground-api";

    /// <summary>
    /// The build's informational version with any SourceLink <c>+commit</c> suffix removed, or the
    /// assembly version, or <c>unknown</c>. Read once: it cannot change while the app runs.
    /// </summary>
    private static readonly string ServiceVersion = ReadVersion();

    /// <summary>Maps the probe.</summary>
    /// <param name="routes">The route builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="routes"/> is null.</exception>
    internal static void Map(IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);

        routes.MapGet(Path, () => TypedResults.Ok(new HealthResponse("ok", ServiceName, ServiceVersion)));
    }

    private static string ReadVersion()
    {
        Assembly assembly = typeof(HealthEndpoint).Assembly;
        string? informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrEmpty(informational))
        {
            int plus = informational.IndexOf('+', StringComparison.Ordinal);
            return plus < 0 ? informational : informational[..plus];
        }

        return assembly.GetName().Version?.ToString() ?? "unknown";
    }
}

/// <summary>The health probe's body.</summary>
/// <param name="Status">Always <c>ok</c> — a probe that can answer is healthy.</param>
/// <param name="Service">Which service answered, for a shared ingress.</param>
/// <param name="Version">Which build answered.</param>
internal sealed record HealthResponse(string Status, string Service, string Version);
