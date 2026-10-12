using System.Text.Json.Serialization;

namespace Rendlio.Playground.Api.Errors;

/// <summary>
/// The FS-16 §3 error envelope: <c>{ "error": { "code": "...", "message": "..." } }</c>, plus the
/// top-level <c>killSwitch</c> flag §3.1 adds to the kill switch's 503.
/// </summary>
/// <remarks>
/// <para>One type for every error this API returns, so "the envelope, exactly" is a property of
/// the code rather than of everyone's diligence. The wire names come from
/// <see cref="System.Text.Json.JsonSerializerDefaults.Web"/>, which is what minimal APIs
/// serialise with: <c>Error</c> to <c>error</c>, <c>KillSwitch</c> to <c>killSwitch</c>.</para>
/// <para>B1 mocks this shape from the FS text (FS-17 Open decision 1), so a renamed or extra
/// property is an FS-16 §3 change and an RFC — never a silent drift.</para>
/// </remarks>
internal sealed class ErrorEnvelope
{
    /// <summary>Creates an envelope.</summary>
    /// <param name="code">The FS-16 error code, snake_case.</param>
    /// <param name="message">A caller-facing sentence. Carries nothing derived from the request.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is blank.</exception>
    internal ErrorEnvelope(string code, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Error = new ApiError(code, message);
    }

    /// <summary>The error itself — the only member every error response carries.</summary>
    public ApiError Error { get; }

    /// <summary>
    /// <see langword="true"/> on the kill switch's 503, absent otherwise.
    /// </summary>
    /// <remarks>
    /// FS-16 §3.1 step 1: the 503 body "additionally carries top-level <c>killSwitch: true</c> so
    /// the site island can fall back to the sample gallery" (PLAY-40, FS-17 §6). "Additionally" is
    /// why this is omitted rather than serialised as <c>false</c> on every other error: the island
    /// switches state on the flag's presence, and an ordinary failure is not a kill switch.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? KillSwitch { get; init; }
}

/// <summary>The <c>error</c> object of <see cref="ErrorEnvelope"/>.</summary>
/// <param name="Code">The FS-16 error code, snake_case and stable — clients switch on it.</param>
/// <param name="Message">A caller-facing sentence, for a human reading a console.</param>
internal sealed record ApiError(string Code, string Message);
