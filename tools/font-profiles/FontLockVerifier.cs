namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Decides whether a materialised profile directory IS the profile that was locked.
/// </summary>
/// <remarks>
/// <para>FS-13 §2.5 gives every profile a <c>fonts.lock.json</c> of <c>(family, file, sha256)</c>,
/// and the whole value of that file is this check: before any run under a profile, every locked
/// file must exist and hash-match. Anything else is an infrastructure error (§4.2 exit 2) and never
/// a fidelity result — a run whose font set was not the one the baseline was measured against has
/// not measured the engine, and reporting a band for it would put a number on the wrong thing.</para>
/// <para><strong>Four ways a profile fails, and they are separate codes on purpose.</strong> A
/// missing file (FNT004) is a fetch that did not finish; a hash mismatch (FNT005) is a byte that
/// changed under a name that did not; an undeclared extra (FNT006) is the closed set leaking; a
/// required family with no file (FNT007) is a lock that was recorded on a machine that did not have
/// what §2.5 asks for. They have different fixes, so they read differently in a log. FNT009 is the
/// odd one out and is checked separately: it is a disagreement between two COMMITTED records, so it
/// is true of the repository rather than of any directory.</para>
/// <para>Pure over an inventory. The filesystem is <see cref="FontDirectory"/>'s job, which is what
/// lets the tests hand this a tampered inventory the tree does not have — the arrangement
/// <c>tools/licence-gate</c>'s evaluator and scanner already use.</para>
/// </remarks>
internal static class FontLockVerifier
{
    /// <summary>What one verification produced.</summary>
    /// <param name="Findings">Every problem, ordinal by code then text. Empty means verified.</param>
    /// <param name="Verified">How many locked files matched byte for byte.</param>
    internal sealed record Result(IReadOnlyList<Finding> Findings, int Verified)
    {
        /// <summary>Whether the profile may be run under.</summary>
        internal bool Ok => Findings.Count == 0;
    }

    /// <summary>
    /// Verifies a lock on its own, without a directory: the checks that are about the record
    /// rather than about the bytes.
    /// </summary>
    /// <param name="fontLock">The lock.</param>
    /// <returns>Findings about the lock itself.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fontLock"/> is null.</exception>
    /// <remarks>
    /// Separate from <see cref="Verify"/> because it answers a question that has an answer before
    /// anything is materialised — "could this profile ever score?" — and that is the question the
    /// harness asks when it picks a profile, long before a font directory exists.
    /// </remarks>
    internal static IReadOnlyList<Finding> VerifyLock(FontLock fontLock)
    {
        ArgumentNullException.ThrowIfNull(fontLock);

        var findings = new List<Finding>();
        string lockPath = FontProfile.LockPath(fontLock.Profile);

        if (fontLock.State == FontProfileState.Unregistered)
        {
            findings.Add(Finding.Of(Message.Fnt003Unregistered(fontLock.Profile, lockPath)));

            // One finding, then stop. Every family §2.5 requires is missing from an unregistered
            // profile by definition, and six FNT007 lines under it would describe the same fact
            // six more times while burying the one that says what to do about it.
            return findings;
        }

        if (fontLock.Fonts.Count == 0)
        {
            findings.Add(Finding.Of(Message.Fnt003NoFonts(fontLock.Profile, lockPath)));
        }

        foreach (string family in fontLock.MissingRequiredFamilies())
        {
            findings.Add(Finding.Of(Message.Fnt007MissingFamily(fontLock.Profile, family, lockPath)));
        }

        return findings;
    }

    /// <summary>
    /// Holds a profile's two committed records to the same file set.
    /// </summary>
    /// <param name="fontLock">The lock — what each file must be.</param>
    /// <param name="sources">The fetch manifest — where each file comes from.</param>
    /// <returns>One finding per file only one of the two describes.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <para>The join between FS-13 §2.5's two records. There is exactly one SHA-256 and it is the
    /// lock's, so this is what keeps a URL from pointing at a file nothing verifies, and a locked
    /// file from having no way to be obtained — the two shapes that would otherwise sit in the tree
    /// looking correct.</para>
    /// <para>A profile whose bytes are the rig's own installs has nowhere to fetch them from and
    /// commits no manifest at all. That absence is the <c>ms-fonts</c> arrangement and not drift, so
    /// the caller asks this only when the file is there.</para>
    /// </remarks>
    internal static IReadOnlyList<Finding> VerifySources(FontLock fontLock, SourcesLock sources)
    {
        ArgumentNullException.ThrowIfNull(fontLock);
        ArgumentNullException.ThrowIfNull(sources);

        var locked = new HashSet<string>(
            fontLock.Fonts.Select(static font => font.File),
            StringComparer.Ordinal);
        var fetched = new HashSet<string>(
            sources.Files.Select(static file => file.File),
            StringComparer.Ordinal);

        var findings = new List<Finding>();
        foreach (string file in fetched.Except(locked, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            findings.Add(Finding.Of(Message.Fnt009SourcesDrift(
                fontLock.Profile,
                $"'{file}' is fetched and not locked, so nothing would check the bytes it places")));
        }

        foreach (string file in locked.Except(fetched, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            findings.Add(Finding.Of(Message.Fnt009SourcesDrift(
                fontLock.Profile,
                $"'{file}' is locked and not fetched, so no machine could obtain it")));
        }

        return findings;
    }

    /// <summary>
    /// Verifies a materialised directory against a lock.
    /// </summary>
    /// <param name="fontLock">The lock.</param>
    /// <param name="present">What the directory holds, from <see cref="FontDirectory.List"/>.</param>
    /// <param name="directoryName">How the directory is named in findings.</param>
    /// <returns>The findings and the number of files that matched.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Verify(
        FontLock fontLock,
        IReadOnlyList<FontFile> present,
        string directoryName)
    {
        ArgumentNullException.ThrowIfNull(fontLock);
        ArgumentNullException.ThrowIfNull(present);
        ArgumentNullException.ThrowIfNull(directoryName);

        var findings = new List<Finding>(VerifyLock(fontLock));
        if (fontLock.State == FontProfileState.Unregistered)
        {
            // Nothing below can be said about a directory the lock does not describe, and the one
            // finding above already says what has to happen first.
            return new Result(findings, 0);
        }

        // Ordinal, so one input gets one verdict on both platforms: a directory holding
        // `arial.ttf` against a lock naming `Arial.ttf` is a miss here and a miss on the Linux
        // runner, rather than a pass here and a red build there.
        var onDisk = new Dictionary<string, FontFile>(StringComparer.Ordinal);
        foreach (FontFile file in present)
        {
            onDisk[file.FileName] = file;
        }

        int verified = 0;
        foreach (FontLockEntry entry in fontLock.Fonts.OrderBy(static font => font.File, StringComparer.Ordinal))
        {
            if (!onDisk.TryGetValue(entry.File, out FontFile? file))
            {
                findings.Add(Finding.Of(Message.Fnt004Missing(fontLock.Profile, entry.File, directoryName)));
                continue;
            }

            // Size first: it is what makes a truncated fetch legible as one. A mismatch reports
            // both lines rather than one, because "wrong size" and "wrong bytes at the right size"
            // are a broken download and a substituted file, and those are not the same incident.
            bool matched = true;
            if (file.SizeBytes != entry.SizeBytes)
            {
                findings.Add(Finding.Of(
                    Message.Fnt005Size(fontLock.Profile, entry.File, entry.SizeBytes, file.SizeBytes)));
                matched = false;
            }

            if (!string.Equals(file.Sha256, entry.Sha256, StringComparison.Ordinal))
            {
                findings.Add(Finding.Of(
                    Message.Fnt005Mismatch(fontLock.Profile, entry.File, entry.Sha256, file.Sha256)));
                matched = false;
            }

            if (matched)
            {
                verified++;
            }
        }

        var locked = new HashSet<string>(
            fontLock.Fonts.Select(static font => font.File),
            StringComparer.Ordinal);
        foreach (FontFile file in present.Where(file => !locked.Contains(file.FileName))
            .OrderBy(static file => file.FileName, StringComparer.Ordinal))
        {
            findings.Add(Finding.Of(Message.Fnt006Undeclared(fontLock.Profile, file.FileName, directoryName)));
        }

        return new Result(findings, verified);
    }
}
