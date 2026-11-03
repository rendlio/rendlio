namespace Rendlio.Licensing;

/// <summary>
/// Which of FS-15 §4's five discovery steps produced the candidate.
/// </summary>
/// <remarks>
/// The values are §4's own order, and the split between the first two and the next two is
/// load-bearing rather than descriptive: §5 step 9 makes an <c>Invalid</c> result from steps
/// 4.1–4.2 a hard error and degrades one from steps 4.3–4.4 to evaluation mode.
/// <see cref="LicenseSource.IsExplicit"/> is where that line is drawn once.
/// </remarks>
public enum LicenseSourceKind
{
    /// <summary>§4 item 5: no candidate — evaluation mode and W9001.</summary>
    None,

    /// <summary>§4 item 1: the CLI's <c>--license &lt;path&gt;</c> or the API's licence option.</summary>
    Explicit,

    /// <summary>§4 item 2: the <c>RENDLIO_LICENSE</c> environment variable.</summary>
    Environment,

    /// <summary>§4 item 3: <c>Rendlio.Sheets.license</c> in the current working directory.</summary>
    WorkingDirectory,

    /// <summary>§4 item 4: <c>~/.rendlio/Rendlio.Sheets.license</c>.</summary>
    HomeDirectory,
}

/// <summary>
/// Where a licence came from, and how loudly this engine may complain about it (FS-15 §4, §5 step 9).
/// </summary>
/// <remarks>
/// <para>
/// <strong>The asymmetry this type exists for.</strong> A licence the user pointed at and a licence
/// the engine happened to find are the same file with two different meanings. §5 step 9 says so:
/// an invalid explicit source is a hard error — <c>LicenseException</c> in the API, W9002 and exit
/// 3 at the CLI — while an invalid discovered file degrades to evaluation mode with W9003, because
/// "a stray broken file must not hard-fail CI pipelines". Nothing else in the front distinguishes
/// them, so <see cref="IsExplicit"/> is the whole of that rule.
/// </para>
/// <para>
/// <strong><see cref="Description"/> is for a human, not a machine.</strong> It fills §14's
/// <c>{source}</c> hole in W9002 and is what <c>license info</c>'s <c>Source:</c> line (§10) is
/// built from. For every path-shaped source it is the path as resolved; for a raw JWS handed in
/// through the environment there is no path, so it is the variable's name — the only thing that
/// could point the reader at where to look.
/// </para>
/// </remarks>
public sealed record LicenseSource
{
    private LicenseSource(LicenseSourceKind kind, string description)
    {
        Kind = kind;
        Description = description;
    }

    /// <summary>The §4 step that matched.</summary>
    public LicenseSourceKind Kind { get; }

    /// <summary>
    /// The source as a reader should see it: a file path, <c>RENDLIO_LICENSE</c> for a raw JWS in
    /// the environment, or the empty string when nothing was found.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Whether this is one of FS-15 §5 step 9's explicit sources (§4 items 1–2), for which an
    /// <c>Invalid</c> result is a hard error rather than a degrade to evaluation mode.
    /// </summary>
    public bool IsExplicit => Kind is LicenseSourceKind.Explicit or LicenseSourceKind.Environment;

    /// <summary>FS-15 §4 item 5: discovery found nothing.</summary>
    /// <remarks>
    /// <see cref="Description"/> is empty because there is nothing to describe, and no template
    /// renders it: W9001 — the only warning this source can produce — states the whole situation
    /// without a hole.
    /// </remarks>
    public static LicenseSource NotFound { get; } = new(LicenseSourceKind.None, string.Empty);

    /// <summary>
    /// A source that matched one of FS-15 §4's four probes.
    /// </summary>
    /// <param name="kind">The step that matched.</param>
    /// <param name="description">The path, or the environment variable's name.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="description"/> is null or empty, or <paramref name="kind"/> is
    /// <see cref="LicenseSourceKind.None"/> — that one is <see cref="NotFound"/>, which is a
    /// singleton precisely so "nothing was found" cannot arrive wearing a description.
    /// </exception>
    internal static LicenseSource Found(LicenseSourceKind kind, string description)
    {
        ArgumentException.ThrowIfNullOrEmpty(description);
        if (kind == LicenseSourceKind.None)
        {
            throw new ArgumentException(
                "FS-15 §4 item 5 is the absence of a source; use LicenseSource.NotFound.",
                nameof(kind));
        }

        return new LicenseSource(kind, description);
    }
}
