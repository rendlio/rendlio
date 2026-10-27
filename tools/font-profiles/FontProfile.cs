namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Whether a profile's lock records real bytes yet — FS-13 §2.5's two candidate profiles are not
/// in the same condition and the difference has to be machine-readable, not a comment.
/// </summary>
internal enum FontProfileState
{
    /// <summary>
    /// The lock has been recorded on a real machine: every row's <c>sha256</c> was measured from
    /// the file it names. Only a locked profile may be verified, and only a verified profile may
    /// score (FS-13 §2.5, §4.2).
    /// </summary>
    Locked,

    /// <summary>
    /// The lock exists, states what the profile must provide, and records no file — the
    /// <c>ms-fonts</c> case, whose faces are the licensed Windows rig's own installs and are never
    /// committed here. A run under an unregistered profile is an infrastructure error, never a
    /// score: an empty closed set renders every workbook in the last-resort font and would report
    /// that as a fidelity result.
    /// </summary>
    Unregistered,
}

/// <summary>
/// The two candidate font profiles of FS-13 §2.5, and where their committed halves live.
/// </summary>
/// <remarks>
/// <para><strong>Exactly two, and a third is an amendment.</strong> §2.5 names <c>ms-fonts</c> and
/// <c>ofl-only</c>; the scoreboard publishes both columns side by side (URS ENG-22) and every
/// corpus file yields one <c>score.json</c> per profile. A name outside this pair silently scores
/// nothing, so it is refused rather than treated as a new profile.</para>
/// <para><strong>A profile is a closed set.</strong> The candidate render is given
/// <c>--fonts-dir &lt;profile directory&gt;</c> and never <c>--use-system-fonts</c> (FS-10; FS-06
/// §1 step 2). That is the whole mechanism: what the profile directory holds is what the engine can
/// resolve, so the two columns of the scoreboard differ by their font sets and by nothing else.
/// Adding the system font set back would make the measurement a property of the runner.</para>
/// <para><strong>Committed half and materialised half.</strong> The lock, the sources and the
/// licence texts are committed under <see cref="SpecRoot"/>; the font files themselves are not —
/// they are Microsoft's on one side and 50 MB of OFL binaries on the other. They are materialised
/// into a git-ignored directory under <see cref="DefaultRoot"/>, and the verifier is what stands
/// between "a directory exists" and "the profile is the one that was locked".</para>
/// </remarks>
internal static class FontProfile
{
    /// <summary>FS-13 §2.5 — the Windows user with the Office fonts installed.</summary>
    internal const string MsFonts = "ms-fonts";

    /// <summary>FS-13 §2.5 — the Linux/container user without them.</summary>
    internal const string OflOnly = "ofl-only";

    /// <summary>Both profile names, in the order <c>spec/harness-config.yaml</c> lists them.</summary>
    internal static readonly string[] All = [MsFonts, OflOnly];

    /// <summary>Where the committed half of every profile lives, repo-relative.</summary>
    internal const string SpecRoot = "spec/font-profiles";

    /// <summary>
    /// Default root of the materialised half, repo-relative and git-ignored — the shape
    /// <c>corpus/</c>, <c>oracle/</c> and <c>runs/</c> already have (FS-13 §1.2).
    /// </summary>
    internal const string DefaultRoot = "fonts";

    /// <summary>The lock file's name inside a profile's committed directory (FS-13 §2.5).</summary>
    internal const string LockFileName = "fonts.lock.json";

    /// <summary>The fetch manifest's name, for a profile whose bytes are fetched rather than local.</summary>
    internal const string SourcesFileName = "sources.lock.json";

    /// <summary>Extensions the engine's font resolution reads (FS-06 §1 step 1).</summary>
    /// <remarks>
    /// The same three <c>tools/licence-gate</c> calls vendorable, and for the same reason in
    /// reverse: these are the files a font directory is made of, so a profile that locked anything
    /// else would be locking something the engine will never open.
    /// </remarks>
    internal static readonly string[] FontExtensions = [".otf", ".ttc", ".ttf"];

    /// <summary>Whether <paramref name="name"/> is one of the two profiles §2.5 defines.</summary>
    /// <param name="name">The candidate profile name.</param>
    /// <returns><see langword="true"/> when §2.5 defines it.</returns>
    internal static bool IsKnown(string? name) => All.Contains(name, StringComparer.Ordinal);

    /// <summary>Repo-relative path of a profile's committed directory.</summary>
    /// <param name="profile">The profile name.</param>
    /// <returns>The repo-relative, forward-slashed directory.</returns>
    internal static string SpecDirectory(string profile) => SpecRoot + "/" + profile;

    /// <summary>Repo-relative path of a profile's lock file.</summary>
    /// <param name="profile">The profile name.</param>
    /// <returns>The repo-relative, forward-slashed path.</returns>
    internal static string LockPath(string profile) => SpecDirectory(profile) + "/" + LockFileName;

    /// <summary>Repo-relative path of a profile's fetch manifest.</summary>
    /// <param name="profile">The profile name.</param>
    /// <returns>The repo-relative, forward-slashed path.</returns>
    internal static string SourcesPath(string profile) => SpecDirectory(profile) + "/" + SourcesFileName;

    /// <summary>Whether a file name is one the engine's font scan would open.</summary>
    /// <param name="fileName">A file name, with or without a directory.</param>
    /// <returns><see langword="true"/> for <c>.ttf</c>, <c>.otf</c> and <c>.ttc</c>.</returns>
    /// <remarks>
    /// Case-insensitively, because the question is about the bytes: a face delivered as
    /// <c>.TTF</c> is the same font. The <em>comparison of names</em> against a lock is ordinal
    /// (<see cref="FontLockVerifier"/>) — that is the opposite rule for the opposite reason, and
    /// <c>docs/DEVELOPMENT.md</c> §6 row 2 is why both are stated rather than defaulted.
    /// </remarks>
    internal static bool IsFontFile(string fileName) =>
        FontExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);
}
