using Rendlio.Harness.Pipeline;
using Rendlio.Tools.FontProfiles;

namespace Rendlio.Harness.Cli;

/// <summary>
/// The active font profile of one run: its name, its materialised directory, and its lock.
/// </summary>
/// <param name="Name">The profile name, recorded verbatim in every <c>score.json</c> (FS-13 §3.1).</param>
/// <param name="Directory">
/// Absolute path of the materialised profile directory — the value that becomes
/// <c>--fonts-dir</c>.
/// </param>
/// <param name="Lock">The profile's committed lock, already verified.</param>
internal sealed record ActiveFontProfile(string Name, string Directory, FontLock Lock)
{
    /// <summary>
    /// Whether the profile can satisfy <paramref name="family"/> at all.
    /// </summary>
    /// <param name="family">A family a workbook requests.</param>
    /// <returns><see langword="true"/> when a locked file declares it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is null.</exception>
    /// <remarks>
    /// The question RUBRIC §8's honest-flagging work asks from the other side: an <c>ofl-only</c>
    /// run is expected to substitute, and a reviewer reading a substitution wants to know whether
    /// the profile could ever have honoured the request. Answered from the lock, without opening a
    /// font, so it is answerable on a runner that has not materialised the profile.
    /// </remarks>
    internal bool Provides(string family) => Lock.Provides(family);

    /// <summary>The families the profile is required to offer and does not.</summary>
    /// <returns>The gap, ordinal-sorted; empty for a complete profile.</returns>
    internal IReadOnlyList<string> MissingFamilies() => Lock.MissingRequiredFamilies();

    /// <summary>
    /// The pins one candidate render is invoked under (FS-13 §3 step 1), for this profile.
    /// </summary>
    /// <param name="culture">The BCP-47 tag from the entry's sidecar <c>locale</c> (FS-13 §1.3).</param>
    /// <param name="referenceDate">The <c>referenceDate</c> pin from <c>spec/harness-config.yaml</c>.</param>
    /// <returns>The record the pipeline's adapter builds its argument vector from.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is null.</exception>
    /// <remarks>
    /// <para><strong>The argument vector itself is not here, and used to be.</strong> This file
    /// carried a second copy of FS-10 §2's option list for the <c>score</c> verb, held equal to
    /// the pipeline's by a test that read the other file's source, because the pipeline lived in an
    /// xUnit assembly this project could not reference. It can now:
    /// <see cref="Rendlio.Harness.Pipeline.RendlioSheetsCli.Arguments"/> is the one vector, and this
    /// method is the whole of what was left — the mapping from a *verified* profile to the pins,
    /// which is the part that was never duplicated.</para>
    /// <para><strong>Why the name and the directory both travel.</strong> The directory becomes
    /// <c>--fonts-dir</c>; the name is what reaches the raster cache key and every
    /// <c>score.json</c> (FS-13 §3.1), because it is the machine-independent identity of the same
    /// font set. A key carrying the directory would be per-machine.</para>
    /// <para><strong>Only a verified profile can produce one.</strong> There is no path to an
    /// <see cref="ActiveFontProfile"/> except <see cref="FontProfileSelector.Select"/>, which
    /// returns null rather than an unverified profile — so a run that may not score has no pins
    /// to render under (FS-13 §2.5, §4.2 exit 2).</para>
    /// </remarks>
    internal CandidateRenderOptions RenderOptions(string culture, DateOnly referenceDate)
    {
        ArgumentNullException.ThrowIfNull(culture);

        return new CandidateRenderOptions(culture, referenceDate, Name, Directory);
    }
}

/// <summary>
/// Picks the profile a run scores under, and refuses to hand back one that may not score.
/// </summary>
/// <remarks>
/// The whole of FS-13 §2.5's gate, on the harness side: a profile is selected from
/// <c>spec/harness-config.yaml</c>'s <c>fontProfiles</c>, its lock is read through
/// <c>tools/font-profiles</c>'s own reader — not a second one that could disagree with the gate —
/// and its materialised directory is verified byte for byte before any argument vector exists. A
/// run under an unverified profile must never score (§4.2 exit 2), and the way to guarantee that is
/// for the unverified case to have no value to return.
/// </remarks>
internal static class FontProfileSelector
{
    /// <summary>What one selection produced.</summary>
    /// <param name="Profile">The verified profile, or null.</param>
    /// <param name="Findings">One line per reason there is not one, already carrying its code.</param>
    internal sealed record Result(ActiveFontProfile? Profile, IReadOnlyList<string> Findings);

    /// <summary>
    /// Selects and verifies one profile.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="config">The harness configuration.</param>
    /// <param name="profileName">The profile asked for, e.g. from <c>score --profile</c>.</param>
    /// <param name="directoryOverride">
    /// An explicit profile directory, or null to use <c>paths.fonts</c> from the configuration.
    /// </param>
    /// <returns>The verified profile, or the reasons a run may not proceed under it.</returns>
    /// <exception cref="ArgumentNullException">Any required argument is null.</exception>
    internal static Result Select(
        string repoRoot,
        HarnessConfig config,
        string profileName,
        string? directoryOverride)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(profileName);

        if (!FontProfile.IsKnown(profileName))
        {
            return Failed(Message.Fnt008UnknownProfile(profileName));
        }

        // The config's list is the set of profiles THIS rig runs, and it is narrower than the two
        // §2.5 defines: the Linux runner has no Microsoft fonts. Asking for one it does not name is
        // a configuration error rather than a font problem, so it says which list it is not in.
        if (!config.FontProfiles.Contains(profileName, StringComparer.Ordinal))
        {
            return Failed(
                "harness: profile '" + profileName + "' is not in fontProfiles in "
                    + RepoLocator.ConfigRelativePath + " (" + string.Join(", ", config.FontProfiles) + ")");
        }

        FontLockReader.Result read = FontLockReader.Load(repoRoot, profileName);
        if (read.Lock is null)
        {
            return new Result(null, [.. read.Findings.Select(static finding => finding.Text)]);
        }

        string directory = directoryOverride is null
            ? RepoLocator.Absolute(repoRoot, config.Paths.Fonts + "/" + profileName)
            : Path.GetFullPath(directoryOverride);
        string name = RepoLocator.Display(repoRoot, directory);

        IReadOnlyList<Finding> lockFindings = FontLockVerifier.VerifyLock(read.Lock);
        if (lockFindings.Count > 0)
        {
            // The lock itself is not scorable — unregistered, empty, or short of a family §2.5
            // requires. Reported before the directory is looked at: an unregistered profile has no
            // rows, so an EMPTY directory would otherwise verify against it and the run would
            // proceed with no font at all.
            return new Result(null, [.. lockFindings.Select(static finding => finding.Text)]);
        }

        if (!Directory.Exists(directory))
        {
            return Failed(Message.Fnt001NoDirectory(profileName, name));
        }

        FontLockVerifier.Result verified =
            FontLockVerifier.Verify(read.Lock, FontDirectory.List(directory), name);
        return verified.Ok
            ? new Result(new ActiveFontProfile(profileName, directory, read.Lock), [])
            : new Result(null, [.. verified.Findings.Select(static finding => finding.Text)]);
    }

    private static Result Failed(string finding) => new(null, [finding]);
}
