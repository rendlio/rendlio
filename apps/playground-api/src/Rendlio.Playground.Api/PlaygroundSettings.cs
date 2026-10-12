namespace Rendlio.Playground.Api;

/// <summary>
/// The service's own switches, read from configuration at startup and validated there.
/// </summary>
/// <remarks>
/// <para>Every name is in the <c>PLAY_*</c> namespace: <c>RENDLIO_*</c> is the engine's family
/// (FS-00 §2, FS-10 §7) and this lane's operational flags are ops-internal (apps/README.md, "The
/// <c>PLAY_*</c> environment namespace"). None of them is a secret, and none may become one — a
/// credential belongs in Key Vault, never in a service flag.</para>
/// <para><see cref="EnabledKey"/> is deliberately NOT read here. The kill switch has to be read at
/// request time (FS-16 §8.3 gives it a 30-second bound), so it is <see cref="KillSwitch"/>'s job
/// and nothing caches it. The two settings below are the opposite kind: they shape the response
/// document and the CORS policy, both of which are fixed for the lifetime of a revision, so they
/// are read once and a malformed value fails the boot rather than the first request.</para>
/// </remarks>
internal sealed class PlaygroundSettings
{
    /// <summary>
    /// The FS-16 §3.1 kill switch. Read per request by <see cref="KillSwitch"/>, never here.
    /// </summary>
    internal const string EnabledKey = "PLAY_ENABLED";

    /// <summary>Comma-separated list of browser origins allowed to call this API.</summary>
    internal const string CorsOriginsKey = "PLAY_CORS_ORIGINS";

    /// <summary>Absolute base the FS-16 §3.3 sample asset paths are resolved against.</summary>
    internal const string SamplesBaseUrlKey = "PLAY_SAMPLES_BASE_URL";

    /// <summary>
    /// The flagship site, the one origin the island is served from (FS-17). Staging and preview
    /// origins are added by configuration, never by editing this default.
    /// </summary>
    internal const string DefaultCorsOrigins = "https://rendlio.com";

    /// <summary>
    /// Where the pre-converted gallery assets live. See <see cref="SamplesBaseUrl"/> for why this
    /// is a setting with a default rather than a constant.
    /// </summary>
    internal const string DefaultSamplesBaseUrl = "https://rendlio.com/samples/";

    private PlaygroundSettings(IReadOnlyList<string> corsOrigins, Uri samplesBaseUrl)
    {
        CorsOrigins = corsOrigins;
        SamplesBaseUrl = samplesBaseUrl;
    }

    /// <summary>
    /// The browser origins allowed to call this API, in configured order.
    /// </summary>
    /// <remarks>
    /// FS-16 §6 specifies CORS for Azure Storage ("allow origin <c>https://rendlio.com</c>, method
    /// GET, for the pdf.js/report fetches") and says nothing about the API's own CORS — yet the
    /// island on <c>rendlio.com</c> calls <c>api.rendlio.com</c>, which is cross-origin by
    /// construction. Recorded as an FS-16 [OPEN]; the documented fallback until FS-16 answers is
    /// this setting, defaulting to the flagship origin alone, GET and POST, no credentials.
    /// </remarks>
    internal IReadOnlyList<string> CorsOrigins { get; }

    /// <summary>
    /// The absolute base the sample document's relative asset paths resolve against. Always ends
    /// in <c>/</c>, so <see cref="Uri(Uri, string)"/> appends rather than replaces the last segment.
    /// </summary>
    /// <remarks>
    /// FS-16 §3.3 says the gallery is "stored under a public-read <c>samples</c> blob container"
    /// but never names that container's public host, and inventing one in a committed file would
    /// be inventing infrastructure. Recorded as an FS-16 [OPEN]; the documented fallback is this
    /// setting, so the origin is ops' to set and the committed document carries paths only.
    /// </remarks>
    internal Uri SamplesBaseUrl { get; }

    /// <summary>Reads and validates the startup settings.</summary>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The validated settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A configured value is malformed.</exception>
    internal static PlaygroundSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return new PlaygroundSettings(
            ReadCorsOrigins(configuration[CorsOriginsKey]),
            ReadSamplesBaseUrl(configuration[SamplesBaseUrlKey]));
    }

    /// <summary>
    /// Splits and validates the origin list. An entry must be a bare scheme-and-authority — that
    /// is what a browser puts in an <c>Origin</c> header, and an entry carrying a path would
    /// silently match nothing.
    /// </summary>
    private static string[] ReadCorsOrigins(string? configured)
    {
        string[] origins = (string.IsNullOrWhiteSpace(configured) ? DefaultCorsOrigins : configured)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (origins.Length == 0)
        {
            throw Malformed(CorsOriginsKey, configured, "the list is empty");
        }

        string[] canonical = new string[origins.Length];
        for (int i = 0; i < origins.Length; i++)
        {
            string origin = origins[i];
            if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? parsed)
                || (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp))
            {
                throw Malformed(CorsOriginsKey, configured, origin + " is not an absolute http(s) URL");
            }

            if (parsed.AbsolutePath != "/" || !string.IsNullOrEmpty(parsed.Query) || !string.IsNullOrEmpty(parsed.Fragment))
            {
                throw Malformed(CorsOriginsKey, configured, origin + " carries a path, query or fragment; an origin is scheme://host[:port]");
            }

            // Re-serialised the way a browser serialises an Origin header, because that is the
            // string the CORS middleware compares against — ordinally. Written as configured,
            // `https://rendlio.com/` (trailing slash), `https://Rendlio.com` (upper case) and
            // `https://rendlio.com:443` (default port) would each pass every check above and then
            // match nothing at all, which surfaces as "CORS is broken in production" rather than as
            // a bad setting. Uri.Authority lower-cases the host and drops a default port.
            canonical[i] = parsed.Scheme + Uri.SchemeDelimiter + parsed.Authority;
        }

        return canonical;
    }

    /// <summary>
    /// Validates the sample asset base. HTTPS only — the assets are fetched by a browser on a
    /// secure page, so a plain-http base would be blocked as mixed content rather than merely
    /// insecure.
    /// </summary>
    private static Uri ReadSamplesBaseUrl(string? configured)
    {
        string value = string.IsNullOrWhiteSpace(configured) ? DefaultSamplesBaseUrl : configured.Trim();

        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            throw Malformed(SamplesBaseUrlKey, configured, "not an absolute https URL");
        }

        if (!string.IsNullOrEmpty(parsed.Query) || !string.IsNullOrEmpty(parsed.Fragment))
        {
            throw Malformed(SamplesBaseUrlKey, configured, "a base carries no query or fragment");
        }

        // Uri(Uri, string) replaces the last segment of a base that does not end in '/', which
        // would quietly drop the container name from every asset URL.
        if (!value.EndsWith('/'))
        {
            throw Malformed(SamplesBaseUrlKey, configured, "must end in '/' so asset paths append rather than replace the last segment");
        }

        return parsed;
    }

    private static InvalidOperationException Malformed(string key, string? configured, string why) =>
        new($"{key}={configured ?? "<unset>"} is not usable: {why}.");
}
