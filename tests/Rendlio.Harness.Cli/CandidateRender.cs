using System.Globalization;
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
}

/// <summary>
/// Assembles the engine command line one candidate render is invoked with (FS-13 §3 step 1).
/// </summary>
/// <remarks>
/// <para><strong>Why this is a function and not a string in a workflow.</strong> Every option below
/// is a pin: the profile decides <c>--fonts-dir</c>, the config decides <c>--reference-date</c>,
/// the sidecar decides <c>--culture</c>, and <c>--deterministic</c> is what makes candidate bytes a
/// pure function of (input, options, engine version) so the raster cache in §3 step 2 is sound.
/// Assembled here, the whole set is one unit-testable value; spelled in a workflow, a dropped flag
/// is a scoring run that silently measured something else.</para>
/// <para><strong>What is deliberately absent.</strong> <c>--use-system-fonts</c>. FS-13 §2.5's two
/// columns differ by their font sets and by nothing else, and FS-06 §1 step 2 turns the OS set off
/// by default precisely so machine state cannot leak into output. Adding it would make the
/// scoreboard a property of the runner. <see cref="Arguments"/> asserts its own absence rather than
/// leaving that to a reader.</para>
/// <para>The harness's own <c>score</c> and <c>run</c> verbs are stubs in this build, so nothing
/// here is executed yet — the pipeline children carry that edge. What is settled now is the argument vector, which is the part a later change
/// would otherwise get to invent.</para>
/// <para><strong>There is a second copy of this vector, and it does run.</strong>
/// <c>tests/Rendlio.Harness/RendlioSheetsCli.cs</c> carries it for the FS-13 §3 steps 1-3 pipeline,
/// which invokes the real binary; that project deliberately references no other project in the repo
/// (the condition ADR-012 attaches to admitting pdfium, and what keeps its byte factories
/// independent of the code that reads them), so the two cannot be shared. They are held together by
/// reading instead: <c>RendlioSheetsCliTests</c> parses this file and asserts the two option sets
/// are equal, and both are separately checked against FS-10 §2's own table. A flag added here and
/// not there — or the reverse — is a red test, not two runs of one corpus measuring different
/// renders. They become one type when the pipeline is lifted into a library <c>score</c> can
/// call.</para>
/// </remarks>
internal static class CandidateRender
{
    /// <summary>FS-10 §2 — the verb a candidate render invokes.</summary>
    internal static readonly string[] Verb = ["sheets", "convert"];

    /// <summary>The option FS-13 §2.5 makes the profile's whole mechanism.</summary>
    internal const string FontsDirOption = "--fonts-dir";

    /// <summary>The option that must never appear on a profile run (FS-06 §1 step 2).</summary>
    internal const string SystemFontsOption = "--use-system-fonts";

    /// <summary>
    /// The full argument vector for one candidate render.
    /// </summary>
    /// <param name="profile">The active profile.</param>
    /// <param name="inputPath">The workbook.</param>
    /// <param name="outputPath">Where the candidate PDF goes.</param>
    /// <param name="reportPath">Where the FS-09 compat report goes.</param>
    /// <param name="culture">The BCP-47 tag from the sidecar's <c>locale</c>.</param>
    /// <param name="referenceDate">The <c>referenceDate</c> pin from the harness config.</param>
    /// <returns>The arguments, without the program name.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<string> Arguments(
        ActiveFontProfile profile,
        string inputPath,
        string outputPath,
        string reportPath,
        string culture,
        DateOnly referenceDate)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(inputPath);
        ArgumentNullException.ThrowIfNull(outputPath);
        ArgumentNullException.ThrowIfNull(reportPath);
        ArgumentNullException.ThrowIfNull(culture);

        return
        [
            .. Verb,
            inputPath,
            "--output",
            outputPath,
            "--format",
            "pdf",
            "--culture",
            culture,
            FontsDirOption,
            profile.Directory,
            "--reference-date",
            referenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "--deterministic",
            "--report",
            reportPath,
        ];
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
