using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// The FS-13 §2.5 font-list hash: one SHA-256 over a canonical rendering of a machine's or a
/// profile's font set.
/// </summary>
/// <remarks>
/// <para><strong>What it is for.</strong> §2.5 requires the oracle rig's font list to be hashed
/// into every <c>oracle.json</c> (§2.2 item 3, field <c>fontListHash</c>), so a baseline carries
/// evidence of the font set it was produced under. §2.1 registers the same value for the machine in
/// <c>docs/ops/oracle-rig.md</c>, and the sidecars cross-check against that record. One helper, so
/// the rig runner and the profile machinery cannot compute it two ways.</para>
/// <para><strong>The canonical form, exactly.</strong> One line per FILE:
/// <c>family + TAB + file + TAB + sha256 + LF</c>; lines sorted ORDINALLY as whole lines; the
/// concatenation encoded UTF-8 without a BOM; SHA-256 of those bytes, lower-case hex. Every part of
/// that is a decision against a way the value could drift: a tab because a family name may contain
/// spaces, LF because the value must not depend on which OS produced it, ordinal because a
/// culture-aware sort differs between this box and the runner
/// (<c>docs/DEVELOPMENT.md</c> §6 row 3), and one line per file because the file's own SHA-256
/// already subsumes every face inside a collection.</para>
/// <para><strong>It is not a substitute for verification.</strong> The hash says two font sets are
/// the same set; <see cref="FontLockVerifier"/> says a set is the one that was locked. A run
/// records the first and is gated on the second.</para>
/// </remarks>
internal static class FontListHash
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The canonical text a hash is taken over. Exposed so a diff can be read, not just a hash.</summary>
    /// <param name="entries">The font set, in any order.</param>
    /// <returns>The canonical rendering, LF-terminated per line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
    internal static string Canonical(IEnumerable<FontListEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        List<string> lines = [.. entries.Select(static entry =>
            entry.Family + "\t" + entry.File + "\t" + entry.Sha256)];

        // Whole-line ordinal sort. Sorting by family first and file second would give a different
        // order for two sets that differ only in a family with a tab-adjacent character, and the
        // point of a canonical form is that it has exactly one answer.
        lines.Sort(StringComparer.Ordinal);
        return lines.Count == 0 ? string.Empty : string.Join("\n", lines) + "\n";
    }

    /// <summary>The FS-13 §2.5 font-list hash of a font set.</summary>
    /// <param name="entries">The font set, in any order.</param>
    /// <returns>64 lower-case hex characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
    internal static string Compute(IEnumerable<FontListEntry> entries) =>
        Convert.ToHexString(SHA256.HashData(Utf8NoBom.GetBytes(Canonical(entries)))).ToLowerInvariant();

    /// <summary>The font-list hash of a locked profile.</summary>
    /// <param name="fontLock">The lock.</param>
    /// <returns>64 lower-case hex characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fontLock"/> is null.</exception>
    /// <remarks>
    /// Taken from the LOCK rather than from the directory: the candidate side of a run is entitled
    /// to record what it was pinned to, and a directory that disagreed with its lock has already
    /// failed verification and produced no score to record it in.
    /// </remarks>
    internal static string OfLock(FontLock fontLock)
    {
        ArgumentNullException.ThrowIfNull(fontLock);

        return Compute(fontLock.Fonts.Select(static font =>
            new FontListEntry(font.Family, font.File, font.Sha256)));
    }

    /// <summary>The font-list hash of a directory as it is on disk.</summary>
    /// <param name="files">The files, from <see cref="FontDirectory.List"/>.</param>
    /// <returns>64 lower-case hex characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="files"/> is null.</exception>
    /// <remarks>
    /// The rig side of §2.5: the machine's installed set has no lock, so its list is what it has.
    /// A file whose family could not be read contributes the empty family rather than being
    /// dropped — a font the machine has is part of the machine's font list whether or not this
    /// reader can name it, and dropping it would make two different machines hash alike.
    /// </remarks>
    internal static string OfDirectory(IReadOnlyList<FontFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        return Compute(files.Select(static file =>
            new FontListEntry(file.Families.Count > 0 ? file.Families[0] : string.Empty, file.FileName, file.Sha256)));
    }
}

/// <summary>One line of the canonical font list.</summary>
/// <param name="Family">The OpenType family, or the empty string when it could not be read.</param>
/// <param name="File">The file's leaf name.</param>
/// <param name="Sha256">Lower-case hex SHA-256 of the file.</param>
internal sealed record FontListEntry(string Family, string File, string Sha256);
