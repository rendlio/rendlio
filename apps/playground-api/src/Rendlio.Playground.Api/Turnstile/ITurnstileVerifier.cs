namespace Rendlio.Playground.Api.Turnstile;

/// <summary>
/// FS-16 §3.1 step 5 — the server-side half of the Cloudflare Turnstile challenge.
/// </summary>
/// <remarks>
/// <para><b>A port, because the deployed implementation talks to the internet.</b> Everything else
/// on this ladder is decided from the request; this rung is a round trip to
/// <c>challenges.cloudflare.com</c>, and the FS-16 §13 row <c>play-turnstile-invalid</c> is written
/// against a mocked siteverify. The seam is deliberately the HTTP transport rather than this
/// interface — see <see cref="TurnstileVerifier"/> — so the shipped verifier, its form encoding and
/// its response reading are what the fixture drives.</para>
/// <para><b>The answer is a bool and nothing more.</b> Siteverify returns
/// <c>error-codes</c> alongside <c>success</c>, and none of them reaches a caller: §3.1 gives one
/// code for every way the challenge can fail, and a body distinguishing "expired" from "invalid"
/// from "already used" would be telling whoever is probing the challenge which of their attempts got
/// closest.</para>
/// </remarks>
internal interface ITurnstileVerifier
{
    /// <summary>Asks Cloudflare whether a token is good.</summary>
    /// <param name="token">The <c>turnstileToken</c> form field, exactly as it arrived.</param>
    /// <param name="remoteIp">
    /// The caller's address, or empty when this deployment has none to give. Sent as siteverify's
    /// optional <c>remoteip</c> and never stored, logged or otherwise kept (FS-16 §8.2, SEC-04).
    /// </param>
    /// <param name="cancellationToken">Abandons the round trip.</param>
    /// <returns>
    /// <see langword="true"/> only when siteverify answered success. Every other outcome — a refusal,
    /// a timeout, an unreachable endpoint, a body that does not parse, a revision with no secret
    /// configured — is <see langword="false"/>, because a challenge that could not be checked has not
    /// been passed.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> or <paramref name="remoteIp"/> is null.</exception>
    public Task<bool> VerifyAsync(string token, string remoteIp, CancellationToken cancellationToken);
}
