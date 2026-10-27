namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Records a profile's <c>fonts.lock.json</c> from font files that are already on a machine.
/// </summary>
/// <remarks>
/// <para><strong>The <c>ms-fonts</c> half of FS-13 §2.5, and the reason it exists.</strong> That
/// profile's faces are Aptos, Calibri, Cambria, Arial, Times New Roman and Segoe UI — Microsoft's,
/// under a licence that permits neither redistribution nor vendoring. They are already installed on
/// the licensed Windows rig (§2.1), so the profile is recorded there and only its RECORD is
/// committed. No Microsoft font binary is ever added to this repository, and nothing here would
/// let one be: the recorder writes hashes and names, and copies nothing into the tree.</para>
/// <para><strong>What it selects.</strong> Only files whose declared OpenType family is one the
/// lock's <c>requiredFamilies</c> names — read from each file's <c>name</c> table, never from its
/// file name. The two faces on a Windows rig that show why point opposite ways.
/// <c>ARIALN.TTF</c> declares Arial Narrow, which §2.5 does not ask for, so it is left out however
/// much its file name looks like Arial's. <c>seguisb.ttf</c> declares ID 1 "Segoe UI Semibold" and
/// ID 16 "Segoe UI", and ID 16 is read first (FS-06 §1), so it IS recorded — under Segoe UI, which
/// is the family the engine matches a workbook's request against. Going by file name would get
/// both wrong, in opposite directions.</para>
/// <para><strong>Deterministic.</strong> Source directories are searched in the order given, the
/// first hit for a file name wins, and rows come out ordinal by file name — so recording twice on
/// an unchanged machine writes identical bytes, and a one-line diff means one face moved.</para>
/// </remarks>
internal static class FontLockRecorder
{
    /// <summary>What one recording produced.</summary>
    /// <param name="Lock">The lock, ready to write.</param>
    /// <param name="Missing">Required families no source directory offered, ordinal.</param>
    /// <param name="Unreadable">Files that looked like fonts and could not be named, ordinal.</param>
    internal sealed record Result(
        FontLock Lock,
        IReadOnlyList<string> Missing,
        IReadOnlyList<string> Unreadable);

    /// <summary>
    /// Records a lock for <paramref name="profile"/> from the font files in
    /// <paramref name="sources"/>.
    /// </summary>
    /// <param name="profile">The profile name.</param>
    /// <param name="requiredFamilies">The families §2.5 requires the profile to provide.</param>
    /// <param name="sources">Directories to search, in preference order.</param>
    /// <returns>The lock and what it could not satisfy.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="IOException">A source file could not be read.</exception>
    internal static Result Record(
        string profile,
        IReadOnlyList<string> requiredFamilies,
        IReadOnlyList<string> sources)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(requiredFamilies);
        ArgumentNullException.ThrowIfNull(sources);

        var wanted = new HashSet<string>(
            requiredFamilies.Select(static family => family.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var chosen = new Dictionary<string, FontLockEntry>(StringComparer.Ordinal);
        var unreadable = new List<string>();

        foreach (string source in sources)
        {
            foreach (FontFile file in FontDirectory.List(source))
            {
                if (file.Families.Count == 0)
                {
                    // Named, not skipped in silence: a face the recorder cannot read is a face the
                    // profile will not carry, and the operator commissioning a rig has to be able
                    // to see which one.
                    unreadable.Add(file.FileName + " (" + (file.Error ?? "unreadable") + ")");
                    continue;
                }

                if (!file.Families.Any(family => wanted.Contains(family.Trim())))
                {
                    continue;
                }

                // First source directory wins. A per-user install shadowing a machine-wide one is
                // a real arrangement on Windows, and which of the two a run used has to be decided
                // by the order the operator passed rather than by directory enumeration order.
                if (chosen.ContainsKey(file.FileName))
                {
                    continue;
                }

                chosen[file.FileName] = new FontLockEntry(
                    file.Families[0],
                    file.FileName,
                    file.Sha256,
                    file.SizeBytes,
                    file.Families.Count > 1 ? file.Families : []);
            }
        }

        var recorded = new FontLock(
            FontLock.SupportedSchemaVersion,
            profile,
            FontProfileState.Locked,
            [.. requiredFamilies.Order(StringComparer.Ordinal)],
            [.. chosen.Values.OrderBy(static entry => entry.File, StringComparer.Ordinal)]);

        unreadable.Sort(StringComparer.Ordinal);
        return new Result(recorded, recorded.MissingRequiredFamilies(), unreadable);
    }
}
