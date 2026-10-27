using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Reads family names out of a font file's OpenType <c>name</c> table.
/// </summary>
/// <remarks>
/// <para><strong>Why this exists at all.</strong> A lock row's <c>family</c> is the family the
/// engine will match a workbook's request against (FS-06 §1), and it is not the file name:
/// <c>NotoSansCJK-Regular.ttc</c> declares ten families and none of them is "Noto Sans CJK". A
/// recorder that read the file name would write a lock that looks right and answers "does this
/// profile provide Arial?" wrongly.</para>
/// <para><strong>Why it does not use the engine's reader.</strong> The same reason
/// <c>Rendlio.Harness.HostileFileFactory</c> references no engine project: this is measurement
/// machinery, and a lock derived from the code under test would move whenever that code did. It
/// reads two tables' worth of structure and nothing else — no glyphs, no metrics, no shaping.</para>
/// <para><strong>Scope.</strong> <c>name</c> ID 16 (typographic family) where present, else ID 1
/// (family) — FS-06 §1's rule, so the recorder and the resolver ask the same question. Windows
/// records (platform 3, encoding 1 or 10, language 0x0409) are preferred and decoded UTF-16BE;
/// a Macintosh Roman record (platform 1, encoding 0, language 0) is the fallback, decoded as
/// ASCII, which is exact for every family name that is spellable in it and is why a non-ASCII
/// Mac-only name is reported as unreadable rather than mangled.</para>
/// <para>Everything is bounds-checked against the buffer. These files arrive from the internet and
/// from a rig's font directory, so a truncated or hostile one has to be a finding rather than an
/// <c>IndexOutOfRangeException</c> — the discipline FS-12 asks of the engine, applied here because
/// the same class of input reaches here first.</para>
/// </remarks>
internal static class OpenTypeNames
{
    /// <summary>The <c>ttcf</c> tag that starts a font collection.</summary>
    private const uint CollectionTag = 0x74746366;

    /// <summary>The <c>name</c> table's tag.</summary>
    private const uint NameTag = 0x6E616D65;

    /// <summary>OpenType <c>name</c> ID 16 — typographic (preferred) family.</summary>
    private const int TypographicFamilyId = 16;

    /// <summary>OpenType <c>name</c> ID 1 — family.</summary>
    private const int FamilyId = 1;

    /// <summary>
    /// The upper bound on faces read from one collection. A <c>ttcf</c> header can claim four
    /// billion fonts in four bytes; the largest collection anyone ships is two orders of magnitude
    /// below this, so a file above it is malformed rather than ambitious.
    /// </summary>
    private const int MaxFacesPerCollection = 4096;

    /// <summary>What one read produced.</summary>
    /// <param name="Families">
    /// The families the file declares, in face order, de-duplicated and never empty on success.
    /// The first is the file's primary family.
    /// </param>
    /// <param name="Error">Why nothing could be read, or null on success.</param>
    internal sealed record Result(IReadOnlyList<string> Families, string? Error)
    {
        /// <summary>Whether a family was read.</summary>
        internal bool Ok => Error is null;
    }

    /// <summary>Reads the families a font file declares.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <returns>The families, or the reason there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> is null.</exception>
    internal static Result Read(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        ReadOnlySpan<byte> file = bytes;
        if (file.Length < 12)
        {
            return Failed("the file is shorter than a font header");
        }

        List<int> offsets = [];
        if (U32(file, 0) == CollectionTag)
        {
            long count = U32(file, 8);
            if (count == 0)
            {
                return Failed("the collection declares no font");
            }

            if (count > MaxFacesPerCollection)
            {
                return Failed($"the collection declares {count} fonts, which is not a font collection");
            }

            for (int i = 0; i < count; i++)
            {
                int at = 12 + (i * 4);
                if (at + 4 > file.Length)
                {
                    return Failed("the collection's font offsets run past the end of the file");
                }

                offsets.Add((int)U32(file, at));
            }
        }
        else
        {
            offsets.Add(0);
        }

        var families = new List<string>();
        foreach (int offset in offsets)
        {
            string? family = FamilyAt(file, offset, out string? error);
            if (family is null)
            {
                return Failed(error ?? "no family name");
            }

            if (!families.Contains(family, StringComparer.Ordinal))
            {
                families.Add(family);
            }
        }

        return new Result(families, null);
    }

    private static Result Failed(string reason) => new([], reason);

    private static string? FamilyAt(ReadOnlySpan<byte> file, int sfnt, out string? error)
    {
        error = null;

        // Widened deliberately, and the `name`-table check below is widened for the same reason: a
        // ttcf font offset is a uint32, so one in [0x7FFFFFF4, 0x7FFFFFFF] survives the cast to int
        // as a positive number and then makes `sfnt + 12` wrap NEGATIVE in int arithmetic. Compared
        // that way the guard passes, and the read four lines down throws — an exception out of a
        // class whose whole contract is that a hostile file is a finding.
        if (sfnt < 0 || (long)sfnt + 12 > file.Length)
        {
            error = "a font offset points outside the file";
            return null;
        }

        int tables = U16(file, sfnt + 4);
        int nameOffset = -1;
        int nameLength = 0;
        for (int i = 0; i < tables; i++)
        {
            // `tables` is a uint16 and sfnt may sit just inside the buffer, so the product is
            // computed in long and narrowed only once it is known to be inside the file.
            long start = (long)sfnt + 12 + ((long)i * 16);
            if (start + 16 > file.Length)
            {
                error = "the table directory runs past the end of the file";
                return null;
            }

            int record = (int)start;
            if (U32(file, record) == NameTag)
            {
                nameOffset = (int)U32(file, record + 8);
                nameLength = (int)U32(file, record + 12);
                break;
            }
        }

        if (nameOffset < 0)
        {
            error = "the font has no 'name' table";
            return null;
        }

        if (nameOffset < 0 || nameLength < 6 || (long)nameOffset + nameLength > file.Length)
        {
            error = "the 'name' table runs past the end of the file";
            return null;
        }

        ReadOnlySpan<byte> table = file.Slice(nameOffset, nameLength);
        int count = U16(table, 2);
        int storage = U16(table, 4);
        if (6 + (count * 12) > table.Length)
        {
            error = "the 'name' table's records run past its own length";
            return null;
        }

        string? typographic = null;
        string? family = null;
        bool typographicIsWindows = false;
        bool familyIsWindows = false;

        for (int i = 0; i < count; i++)
        {
            int record = 6 + (i * 12);
            int platform = U16(table, record);
            int encoding = U16(table, record + 2);
            int language = U16(table, record + 4);
            int nameId = U16(table, record + 6);
            int length = U16(table, record + 8);
            int offset = U16(table, record + 10);

            if (nameId is not (TypographicFamilyId or FamilyId))
            {
                continue;
            }

            if ((long)storage + offset + length > table.Length)
            {
                // A record pointing outside its own table is skipped rather than fatal: the rest
                // of the table is still readable, and a font with one bad record still has a name.
                continue;
            }

            ReadOnlySpan<byte> raw = table.Slice(storage + offset, length);
            bool windows = platform == 3 && encoding is 1 or 10 && language == 0x0409;
            string? value = windows
                ? Utf16Be(raw)
                : platform == 1 && encoding == 0 && language == 0 ? Ascii(raw) : null;

            if (value is null)
            {
                continue;
            }

            if (nameId == TypographicFamilyId)
            {
                if (typographic is null || (windows && !typographicIsWindows))
                {
                    typographic = value;
                    typographicIsWindows = windows;
                }
            }
            else if (family is null || (windows && !familyIsWindows))
            {
                family = value;
                familyIsWindows = windows;
            }
        }

        string? chosen = typographic ?? family;
        if (chosen is null)
        {
            error = "the 'name' table declares no readable family (ID 16 or ID 1)";
            return null;
        }

        return chosen;
    }

    private static string? Utf16Be(ReadOnlySpan<byte> raw)
    {
        if (raw.Length == 0 || raw.Length % 2 != 0)
        {
            return null;
        }

        string value = Encoding.BigEndianUnicode.GetString(raw).Trim();
        return value.Length == 0 ? null : value;
    }

    /// <summary>
    /// A Macintosh Roman record, accepted only where it is ASCII. Macintosh Roman agrees with
    /// ASCII below 0x80 and diverges above it, and this reader has no Mac Roman table — so a name
    /// that needs one is reported as unreadable rather than silently transliterated into a family
    /// the engine would never match.
    /// </summary>
    private static string? Ascii(ReadOnlySpan<byte> raw)
    {
        foreach (byte b in raw)
        {
            if (b >= 0x80)
            {
                return null;
            }
        }

        string value = Encoding.ASCII.GetString(raw).Trim();
        return value.Length == 0 ? null : value;
    }

    private static int U16(ReadOnlySpan<byte> span, int offset) =>
        BinaryPrimitives.ReadUInt16BigEndian(span[offset..]);

    private static uint U32(ReadOnlySpan<byte> span, int offset) =>
        BinaryPrimitives.ReadUInt32BigEndian(span[offset..]);
}
