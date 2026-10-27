namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Materialises a locked profile: resolves every locked file out of one or more source directories,
/// checks its bytes against the lock, and only then copies the set into the profile directory.
/// </summary>
/// <remarks>
/// <para>This is the "binds the profile to local installs" half of FS-13 §2.5's <c>ms-fonts</c>
/// story, and it works for any locked profile — <c>ofl-only</c> binds from the fetch cache
/// <c>fetch.ps1</c> fills, <c>ms-fonts</c> from the Windows font directories.</para>
/// <para><strong>Nothing is copied until everything resolves.</strong> A half-materialised
/// directory is the worst outcome available here: it verifies as "some files missing" on a good
/// day and, on a bad one, as a profile whose absent faces silently become substitutions that the
/// scoreboard then attributes to the engine. So the resolve pass is complete and clean before the
/// first byte is written.</para>
/// <para>The verdict is the same <c>FNT0nn</c> vocabulary the verifier uses, because the questions
/// are the same ones: is the file there, and are its bytes the locked bytes.</para>
/// </remarks>
internal static class ProfileBinder
{
    /// <summary>What one bind produced.</summary>
    /// <param name="Findings">Every problem, ordinal. Empty means the directory was written.</param>
    /// <param name="Copied">How many files were written.</param>
    internal sealed record Result(IReadOnlyList<Finding> Findings, int Copied)
    {
        /// <summary>Whether the profile directory now holds the locked set.</summary>
        internal bool Ok => Findings.Count == 0;
    }

    /// <summary>Resolves and copies a locked profile into <paramref name="destination"/>.</summary>
    /// <param name="fontLock">The lock.</param>
    /// <param name="sources">Directories to resolve from, in preference order.</param>
    /// <param name="destination">Absolute path of the profile directory to write.</param>
    /// <returns>What happened.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="IOException">A file could not be read or written.</exception>
    internal static Result Bind(
        FontLock fontLock,
        IReadOnlyList<string> sources,
        string destination)
    {
        ArgumentNullException.ThrowIfNull(fontLock);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(destination);

        var findings = new List<Finding>(FontLockVerifier.VerifyLock(fontLock));
        if (findings.Count > 0)
        {
            return new Result(findings, 0);
        }

        // Ordinal, and built by LISTING each source rather than probing names: File.Exists says
        // yes to a differently-cased name on Windows and no on the Linux runner, and a profile
        // bound from `arial.ttf` under a lock naming `Arial.ttf` would be a profile that only
        // exists on one of the two (docs/DEVELOPMENT.md §6 row 2).
        var available = new Dictionary<string, FontFile>(StringComparer.Ordinal);
        foreach (string source in sources)
        {
            foreach (FontFile file in FontDirectory.List(source))
            {
                if (!available.ContainsKey(file.FileName))
                {
                    available[file.FileName] = file;
                }
            }
        }

        string sourceNames = string.Join(", ", sources);
        var resolved = new List<(FontLockEntry Entry, FontFile File)>();
        foreach (FontLockEntry entry in fontLock.Fonts.OrderBy(static font => font.File, StringComparer.Ordinal))
        {
            if (!available.TryGetValue(entry.File, out FontFile? file))
            {
                findings.Add(Finding.Of(Message.Fnt004Missing(fontLock.Profile, entry.File, sourceNames)));
                continue;
            }

            if (file.SizeBytes != entry.SizeBytes)
            {
                findings.Add(Finding.Of(
                    Message.Fnt005Size(fontLock.Profile, entry.File, entry.SizeBytes, file.SizeBytes)));
                continue;
            }

            if (!string.Equals(file.Sha256, entry.Sha256, StringComparison.Ordinal))
            {
                findings.Add(Finding.Of(
                    Message.Fnt005Mismatch(fontLock.Profile, entry.File, entry.Sha256, file.Sha256)));
                continue;
            }

            resolved.Add((entry, file));
        }

        if (findings.Count > 0)
        {
            return new Result(findings, 0);
        }

        Directory.CreateDirectory(destination);
        foreach ((FontLockEntry entry, FontFile file) in resolved)
        {
            string target = Path.Combine(destination, entry.File);

            // Not File.Move: overwriting an existing target throws on Windows only (RE-88), which
            // is the platform-divergence class §6 row 4 names. Copy with overwrite behaves the
            // same on both, and the destination is a directory this tool owns.
            File.Copy(file.Path, target, overwrite: true);
        }

        return new Result([], resolved.Count);
    }
}
