namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// One row of a profile's <c>fonts.lock.json</c> — FS-13 §2.5's "(family, file, sha256)", plus the
/// size, plus the families a collection carries beyond its first.
/// </summary>
/// <param name="Family">
/// The OpenType family the file declares — <c>name</c> ID 16 where present, else ID 1 (FS-06 §1).
/// Read from the bytes, never inferred from the file name: <c>NotoSansCJK-Regular.ttc</c> declares
/// no family called "Noto Sans CJK".
/// </param>
/// <param name="File">The file's name inside the profile directory. No directory part, ever.</param>
/// <param name="Sha256">Lower-case hex SHA-256 of the file's bytes.</param>
/// <param name="SizeBytes">The file's length. Redundant against the hash and kept anyway: it is
/// what makes a truncated download legible as a truncated download.</param>
/// <param name="CollectionFamilies">
/// Every family a <c>.ttc</c> collection declares, in collection order, or empty for a single
/// font. FS-06 §1 step 1 resolves a request against any face in the directory, so a collection
/// provides all of them and a profile that ignored the rest would report families it has as
/// missing.
/// </param>
internal sealed record FontLockEntry(
    string Family,
    string File,
    string Sha256,
    long SizeBytes,
    IReadOnlyList<string> CollectionFamilies)
{
    /// <summary>Every family this file provides — the collection's, or just <see cref="Family"/>.</summary>
    internal IReadOnlyList<string> Families =>
        CollectionFamilies.Count > 0 ? CollectionFamilies : [Family];
}

/// <summary>
/// A profile's <c>fonts.lock.json</c>: what the profile directory must contain, byte for byte.
/// </summary>
/// <param name="SchemaVersion">Schema version of the file. <c>1</c>.</param>
/// <param name="Profile">The profile this lock belongs to — cross-checked against its directory.</param>
/// <param name="State">Whether the rows were recorded on a real machine.</param>
/// <param name="RequiredFamilies">
/// The families FS-13 §2.5 requires this profile to offer, ordinal-sorted. Stated separately from
/// the rows because the two answer different questions: the rows say what was recorded, this says
/// what was asked for, and a profile that quietly lost a family would otherwise verify clean.
/// </param>
/// <param name="Fonts">The locked files, ordinal-sorted by <see cref="FontLockEntry.File"/>.</param>
internal sealed record FontLock(
    int SchemaVersion,
    string Profile,
    FontProfileState State,
    IReadOnlyList<string> RequiredFamilies,
    IReadOnlyList<FontLockEntry> Fonts)
{
    /// <summary>The only schema version this build reads.</summary>
    internal const int SupportedSchemaVersion = 1;

    /// <summary>Every family the locked files provide, ordinal-sorted and de-duplicated.</summary>
    internal IReadOnlyList<string> ProvidedFamilies =>
        [.. Fonts.SelectMany(static font => font.Families).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Whether the profile offers <paramref name="family"/>.
    /// </summary>
    /// <param name="family">An OpenType family name, as a workbook would request it.</param>
    /// <returns><see langword="true"/> when some locked file declares it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is null.</exception>
    /// <remarks>
    /// Trimmed and case-insensitive, which is FS-06 §1's family-matching rule for steps 1-3 — the
    /// rule that decides whether the engine will find the face, so this has to be the same question
    /// and not a stricter one. Ordinal-ignore-case rather than a culture's: the ICU build differs
    /// between a Windows development box and the Linux runner (<c>docs/DEVELOPMENT.md</c> §6 row 3),
    /// and a profile that "lacks" a family on one of them is the platform divergence class this
    /// project has already been bitten by.
    /// </remarks>
    internal bool Provides(string family)
    {
        ArgumentNullException.ThrowIfNull(family);

        string wanted = family.Trim();
        return Fonts.Any(font => font.Families.Any(
            candidate => string.Equals(candidate.Trim(), wanted, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// The required families this profile does NOT provide, ordinal-sorted.
    /// </summary>
    /// <returns>The gap, empty when the profile is complete.</returns>
    /// <remarks>
    /// The API FS-13's honest-flagging work needs from this side (RUBRIC §8): a run under
    /// <c>ofl-only</c> is expected to substitute, and a reviewer reading a substitution wants to
    /// know whether the profile could ever have satisfied the request. This states it from the
    /// lock, without opening a font.
    /// </remarks>
    internal IReadOnlyList<string> MissingRequiredFamilies() =>
        [.. RequiredFamilies.Where(family => !Provides(family)).Order(StringComparer.Ordinal)];
}
