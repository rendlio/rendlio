using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Rendlio.Text;

/// <summary>
/// The family names FS-06 §1 matches a <see cref="FontKey"/> against: OpenType <c>name</c> IDs 16
/// (typographic family) then 1 (family).
/// </summary>
/// <remarks>
/// <para>
/// Facts only. The comparison itself — "Unicode case-fold, trimmed" — is FS-06 §1's rule and lives
/// with the resolver that applies it, in the same relationship <see cref="SfntCharacterMap"/> has
/// to FS-06 §4's formula: this reader says which names the font declares, not which of them counts
/// as a match.
/// </para>
/// <para>
/// <b>Every readable record of an id is kept, not one chosen record.</b> A font may carry the same
/// name id several times — once per platform, encoding and language — and is found by each of them.
/// Which face goes first when several have the name is asked of the Windows records
/// (<see cref="WindowsFamilies"/>). A user sees one of them where nobody asked for the font by a name: in
/// <c>rendlio sheets fonts list</c>, and in the report when a font of theirs draws letters that another
/// one does not have. That is <see cref="DisplayFamily"/>.
/// </para>
/// <para>
/// Records are kept in the order the font declares them, deduplicated ordinally, so two runs over
/// the same bytes produce the same list (FS-00 §3 R4).
/// </para>
/// </remarks>
internal readonly struct SfntNames
{
    /// <summary><c>name</c> ID 16 — the typographic (preferred) family. FS-06 §1 reads it first.</summary>
    internal const int TypographicFamilyNameId = 16;

    /// <summary><c>name</c> ID 1 — the family. FS-06 §1 reads it when there is no ID 16.</summary>
    internal const int FamilyNameId = 1;

    /// <summary>The Windows platform's language id for English (United States).</summary>
    private const int EnglishLanguage = 0x0409;

    /// <summary>Unicode platform: every encoding is UTF-16BE in the <c>name</c> table.</summary>
    private const int UnicodePlatform = 0;

    /// <summary>Macintosh platform, whose strings are code-page encoded.</summary>
    private const int MacintoshPlatform = 1;

    /// <summary>Windows platform: <c>name</c> strings are UTF-16BE whatever the encoding id says.</summary>
    private const int WindowsPlatform = 3;

    /// <summary>Bytes of <c>name</c> header before the first record: version, count, storageOffset.</summary>
    private const int HeaderLength = 6;

    /// <summary>Bytes in one <c>NameRecord</c>.</summary>
    private const int RecordLength = 12;

    private SfntNames(
        IReadOnlyList<string> typographicFamilies,
        IReadOnlyList<string> families,
        IReadOnlyList<string> windowsFamilies,
        string? displayFamily)
    {
        TypographicFamilies = typographicFamilies;
        Families = families;
        WindowsFamilies = windowsFamilies;
        DisplayFamily = displayFamily;
    }

    /// <summary>Every readable <c>name</c> ID 16 string, in declaration order, deduplicated.</summary>
    internal IReadOnlyList<string> TypographicFamilies { get; }

    /// <summary>Every readable <c>name</c> ID 1 string, in declaration order, deduplicated.</summary>
    internal IReadOnlyList<string> Families { get; }

    /// <summary>
    /// The <c>name</c> ID 1 strings Windows lists the font by: those of the Windows platform's records, in
    /// every language, or <see cref="Families"/> for a font that has none.
    /// </summary>
    /// <remarks>
    /// The records of the other platforms may say something else. Candara Light is "Candara Light" in its
    /// Windows record and "Candara" in its Macintosh one.
    /// </remarks>
    internal IReadOnlyList<string> WindowsFamilies { get; }

    /// <summary>
    /// The one name the font is shown under: ID 16 before ID 1, and of several the English one, which a
    /// Windows font declares beside its own language's (<c>Microsoft JhengHei</c>, after
    /// <c>微軟正黑體</c>). <see langword="null"/> for a font without a readable name.
    /// </summary>
    internal string? DisplayFamily { get; }

    /// <summary>
    /// Reads the family names of one font.
    /// </summary>
    /// <remarks>
    /// A font carrying no <c>name</c> table, or one whose header or records do not fit inside it,
    /// is refused rather than treated as nameless: a face nobody can identify can never be resolved,
    /// and FS-06 §1 step 1 turns the refusal into W5007 and skips the file, which is what tells a
    /// user why the font they supplied went unused. Same stance as the metric readers, and for the
    /// same reason — a malformed table stops here rather than becoming a plausible answer.
    /// </remarks>
    /// <param name="font">The font to read.</param>
    /// <returns>The family names.</returns>
    /// <exception cref="SfntFormatException">
    /// The font declares no <c>name</c> table, or a <c>name</c> table whose header, records or
    /// strings do not fit inside it.
    /// </exception>
    internal static SfntNames Read(SfntFont font)
    {
        ArgumentNullException.ThrowIfNull(font);

        SfntTable name = font.GetTable(SfntFont.NameTag);
        int recordCount = name.ReadUInt16(2);
        int storage = name.ReadUInt16(4);

        List<string> typographic = [];
        List<string> families = [];
        List<string> windowsFamilies = [];
        string? typographicEnglish = null;
        string? familyEnglish = null;

        for (int index = 0; index < recordCount; index++)
        {
            int record = HeaderLength + (index * RecordLength);
            int platform = name.ReadUInt16(record);
            int nameId = name.ReadUInt16(record + 6);

            if (nameId is not (TypographicFamilyNameId or FamilyNameId))
            {
                continue;
            }

            int length = name.ReadUInt16(record + 8);
            int offset = name.ReadUInt16(record + 10);

            // The bounds check is the table's own: a string declared past the end of the name table
            // is a malformed font, and refusing it here is the same decision the directory walk
            // makes for a table declared past the end of the file.
            ReadOnlySpan<byte> bytes = name.ReadBytes(storage + offset, length);
            if (!TryDecode(platform, bytes, out string? text))
            {
                continue;
            }

            List<string> target = nameId == TypographicFamilyNameId ? typographic : families;

            // Ordinal, because two spellings that differ only by case are two spellings: FS-06 §1's
            // case-folding belongs to the comparison, not to the set of names the font declares.
            if (!target.Contains(text, StringComparer.Ordinal))
            {
                target.Add(text);
            }

            if (platform == WindowsPlatform
                && nameId == FamilyNameId
                && !string.IsNullOrWhiteSpace(text)
                && !windowsFamilies.Contains(text, StringComparer.Ordinal))
            {
                windowsFamilies.Add(text);
            }

            if (platform != WindowsPlatform
                || name.ReadUInt16(record + 4) != EnglishLanguage
                || string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (nameId == TypographicFamilyNameId)
            {
                typographicEnglish ??= text;
            }
            else
            {
                familyEnglish ??= text;
            }
        }

        string? display =
            typographicEnglish ?? FirstReadable(typographic) ?? familyEnglish ?? FirstReadable(families);
        return new SfntNames(
            typographic,
            families,
            windowsFamilies.Count > 0 ? windowsFamilies : families,
            display?.Trim());
    }

    private static string? FirstReadable(List<string> names) =>
        names.Find(static name => !string.IsNullOrWhiteSpace(name));

    /// <summary>
    /// Decodes one <c>name</c> string, or declines a platform this reader has no encoding for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unicode (0) and Windows (3) platform strings are UTF-16BE; the Windows encoding id does not
    /// change that, which is why it is not read. An odd byte count cannot be UTF-16 at all, so such
    /// a record is declined rather than decoded into a trailing replacement character.
    /// </para>
    /// <para>
    /// Macintosh (1) strings are code-page encoded — Mac OS Roman for encoding 0 — and this reader
    /// carries no such table. An all-ASCII Macintosh record is read anyway, because every code page
    /// the platform defines agrees with ASCII below U+0080; one carrying a byte above that is
    /// declined rather than reinterpreted as Latin-1, which would map it to the wrong character.
    /// </para>
    /// </remarks>
    /// <param name="platform">The record's platform id.</param>
    /// <param name="bytes">The record's string bytes.</param>
    /// <param name="text">The decoded string, when this reader can decode it.</param>
    /// <returns><see langword="true"/> when the record was decoded.</returns>
    private static bool TryDecode(
        int platform,
        ReadOnlySpan<byte> bytes,
        [NotNullWhen(true)] out string? text)
    {
        text = null;

        if (bytes.Length == 0)
        {
            return false;
        }

        switch (platform)
        {
            case UnicodePlatform:
            case WindowsPlatform:
                if (bytes.Length % 2 != 0)
                {
                    return false;
                }

                text = Encoding.BigEndianUnicode.GetString(bytes);
                return true;

            case MacintoshPlatform:
                foreach (byte value in bytes)
                {
                    if (value > 0x7F)
                    {
                        return false;
                    }
                }

                text = Encoding.ASCII.GetString(bytes);
                return true;

            default:
                return false;
        }
    }
}
