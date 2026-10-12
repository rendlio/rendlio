namespace Rendlio.Playground.Api;

/// <summary>
/// The FS-16 §3.1 kill switch: <c>PLAY_ENABLED != "true"</c> closes the playground.
/// </summary>
/// <remarks>
/// <para><b>The comparison is the spec's, literally.</b> FS-16 §3.1 step 1 reads
/// <c>env PLAY_ENABLED != "true"</c>, so exactly the lowercase five characters <c>true</c> open
/// the playground and everything else closes it — unset, empty, <c>false</c>, <c>True</c>,
/// <c>TRUE</c>, <c>1</c>, <c>yes</c>, and <c>true</c> with a stray space. That is fail-closed,
/// which is the direction a kill switch should fail, and it is what the FS says rather than what a
/// reader might assume; §8.3 calls flipping it an abuse-response lever, and a lever that half-works
/// because someone typed <c>True</c> would be worse than one that is strict and documented.</para>
/// <para><b>Nothing is cached.</b> FS-16 §8.3 requires a flip to take effect "within 30 s", so the
/// value is re-read from <see cref="IConfiguration"/> on every request — this service's own cache
/// lifetime is zero. The remaining latency is the platform's: the environment-variable provider
/// snapshots at process start, and on ACA changing an app's environment creates a new revision, so
/// the flip arrives with the new revision rather than with a reload here. A provider that does
/// support reloading (App Configuration, a mounted file) is picked up on the next request with no
/// change to this code, because the read goes through the configuration root every time.</para>
/// <para><b><see cref="Endpoints.HealthEndpoint"/> is exempt, deliberately.</b> The probe is how
/// the platform decides the revision is alive; a kill switch that also failed the probe would take
/// the sample gallery down with it, and the gallery is precisely what the site falls back TO
/// (FS-16 §3.3, PLAY-40).</para>
/// </remarks>
internal static class KillSwitch
{
    /// <summary>The one value of <see cref="PlaygroundSettings.EnabledKey"/> that opens the playground.</summary>
    internal const string EnabledValue = "true";

    /// <summary>Whether the kill switch is closing the playground right now.</summary>
    /// <param name="configuration">The application configuration; read, not cached.</param>
    /// <returns><see langword="true"/> when conversion and diagnose requests must be refused.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is null.</exception>
    internal static bool IsClosed(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return !string.Equals(
            configuration[PlaygroundSettings.EnabledKey],
            EnabledValue,
            StringComparison.Ordinal);
    }
}
