using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Rendlio.Ooxml;

/// <summary>Why an entry name is not a usable OPC part name (FS-12 §3.2).</summary>
public enum PartNameRejection
{
    /// <summary>The name is a valid OPC part name.</summary>
    None,

    /// <summary>Rule 1 — the bytes are not valid in the encoding the entry declares, or carry a control character.</summary>
    Encoding,

    /// <summary>Rule 2 — a backslash, a leading slash, an empty segment, or a <c>.</c>/<c>..</c> segment.</summary>
    Traversal,

    /// <summary>Rule 3 — a drive-letter prefix, or a percent-decoded form that violates rule 2.</summary>
    AbsolutePath,

    /// <summary>Rule 4 — longer than <see cref="OpcPartName.MaxLength"/> characters.</summary>
    TooLong,
}

/// <summary>
/// OPC part-name validation and equivalence (FS-12 §3.2). Names arrive as raw central-directory
/// bytes and are decoded here rather than by the ZIP reader, so the rules are applied to what
/// the archive actually stored and not to something a decoder already normalised.
/// </summary>
public static class OpcPartName
{
    /// <summary>Rule 4 — the longest part name Rendlio accepts.</summary>
    public const int MaxLength = 1024;

    /// <summary>
    /// ASCII case-insensitive ordinal comparison, which is what OPC part-name equivalence means.
    /// Used for duplicate detection and every part lookup.
    /// </summary>
    /// <remarks>
    /// Deliberately not <see cref="StringComparer.OrdinalIgnoreCase"/>: its case folding covers
    /// the whole Unicode range, so it equates <c>xl/Ä.xml</c> with <c>xl/ä.xml</c> — two distinct
    /// OPC parts — and a workbook holding both would be refused as a duplicate (W8006). FS-12
    /// §3.2 says ASCII, so only <c>A</c>–<c>Z</c> fold here.
    /// </remarks>
    public static StringComparer Comparer { get; } = new AsciiCaseInsensitiveComparer();

    /// <summary>
    /// Decodes and validates a raw entry name.
    /// </summary>
    /// <param name="rawName">The name bytes exactly as the central directory stored them.</param>
    /// <param name="utf8">
    /// Whether general-purpose flag bit 11 is set. When it is, the bytes must be valid UTF-8;
    /// otherwise they must be valid CP437, which for the names OPC admits means ASCII.
    /// </param>
    /// <param name="name">
    /// The decoded name when the result is <see cref="PartNameRejection.None"/>, and the empty
    /// string otherwise — a rejected name has no meaning downstream, so it is not handed back.
    /// </param>
    /// <returns>The first rule the name violates, or <see cref="PartNameRejection.None"/>.</returns>
    public static PartNameRejection Validate(ReadOnlySpan<byte> rawName, bool utf8, out string name)
    {
        name = string.Empty;

        // Rule 4 is applied to the bytes first so the work is bounded before any decoding: a
        // 4 GB entry name must not become a 4 GB string just to be rejected for being long.
        // Both admitted encodings produce at most one UTF-16 unit per byte, so a byte count
        // over the cap is already a character count over it; ValidateDecoded re-checks exactly.
        if (rawName.Length > MaxLength)
        {
            return PartNameRejection.TooLong;
        }

        if (!TryDecode(rawName, utf8, out string? decoded))
        {
            return PartNameRejection.Encoding;
        }

        PartNameRejection rejection = ValidateDecoded(decoded);
        if (rejection != PartNameRejection.None)
        {
            return rejection;
        }

        name = decoded;
        return PartNameRejection.None;
    }

    /// <summary>Applies rules 1 (control characters) to 4 to an already-decoded name.</summary>
    /// <param name="name">The decoded name.</param>
    /// <returns>The first rule it violates, or <see cref="PartNameRejection.None"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public static PartNameRejection ValidateDecoded(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (name.Length > MaxLength)
        {
            return PartNameRejection.TooLong;
        }

        // Rule 1's character clause: code points below U+0020, and DEL. Deliberately not
        // char.IsControl, which would also reject U+0080–U+009F and so refuse names FS-12
        // §3.2 admits.
        const char deleteCharacter = (char)0x7F;
        foreach (char character in name)
        {
            if (character < ' ' || character == deleteCharacter)
            {
                return PartNameRejection.Encoding;
            }
        }

        PartNameRejection structural = ValidateStructure(name);
        if (structural != PartNameRejection.None)
        {
            return structural;
        }

        // Rule 3: a name that only becomes a traversal after percent-decoding is still a
        // traversal. Consumers resolve OPC targets against percent-decoded names, so %2e%2e%2f
        // and ../ have to be refused by the same rule.
        string decoded = PercentDecode(name);
        if (!string.Equals(decoded, name, StringComparison.Ordinal))
        {
            PartNameRejection afterDecoding = ValidateStructure(decoded);
            if (afterDecoding != PartNameRejection.None)
            {
                return PartNameRejection.AbsolutePath;
            }
        }

        return PartNameRejection.None;
    }

    private static PartNameRejection ValidateStructure(string name)
    {
        if (name.Length == 0)
        {
            return PartNameRejection.Traversal;
        }

        // Rule 3: a drive-letter prefix is an absolute path however the rest of it reads.
        if (name.Length >= 2 && char.IsAsciiLetter(name[0]) && name[1] == ':')
        {
            return PartNameRejection.AbsolutePath;
        }

        if (name.Contains('\\', StringComparison.Ordinal) || name[0] == '/')
        {
            return PartNameRejection.Traversal;
        }

        // Every segment, including the one after a trailing slash — "xl/" has an empty final
        // segment and is not a part name. (The walk drops ZIP directory markers before they
        // reach this; that is the walk's decision to make, not this validator's.)
        int start = 0;
        while (true)
        {
            int slash = name.AsSpan(start).IndexOf('/');
            int end = slash < 0 ? name.Length : start + slash;
            ReadOnlySpan<char> segment = name.AsSpan(start, end - start);
            if (segment.IsEmpty || segment is "." or "..")
            {
                return PartNameRejection.Traversal;
            }

            if (slash < 0)
            {
                return PartNameRejection.None;
            }

            start = end + 1;
        }
    }

    private static bool TryDecode(ReadOnlySpan<byte> rawName, bool utf8, [NotNullWhen(true)] out string? name)
    {
        name = null;
        if (!utf8)
        {
            // CP437 maps every byte to some character, so "valid CP437" only bites above 0x7F,
            // where the mapping produces box-drawing and accented glyphs that no OPC part name
            // may contain (OPC part names are pchar-restricted ASCII).
            foreach (byte value in rawName)
            {
                if (value > 0x7F)
                {
                    return false;
                }
            }

            name = Encoding.ASCII.GetString(rawName);
            return true;
        }

        try
        {
            name = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(rawName);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static string PercentDecode(string name)
    {
        if (!name.Contains('%'))
        {
            return name;
        }

        var builder = new StringBuilder(name.Length);
        for (int index = 0; index < name.Length; index++)
        {
            if (name[index] == '%'
                && index + 2 < name.Length
                && TryHex(name[index + 1], out int high)
                && TryHex(name[index + 2], out int low))
            {
                builder.Append((char)((high << 4) | low));
                index += 2;
            }
            else
            {
                builder.Append(name[index]);
            }
        }

        return builder.ToString();
    }

    private static bool TryHex(char value, out int digit)
    {
        digit = value switch
        {
            >= '0' and <= '9' => value - '0',
            >= 'a' and <= 'f' => value - 'a' + 10,
            >= 'A' and <= 'F' => value - 'A' + 10,
            _ => -1,
        };

        return digit >= 0;
    }

    /// <summary>
    /// Ordinal comparison that folds only the 26 ASCII letters, per FS-12 §3.2. Every other code
    /// point compares by its own value, so two names that differ outside ASCII stay two names.
    /// </summary>
    private sealed class AsciiCaseInsensitiveComparer : StringComparer
    {
        public override int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is null)
            {
                return -1;
            }

            if (y is null)
            {
                return 1;
            }

            int shared = Math.Min(x.Length, y.Length);
            for (int index = 0; index < shared; index++)
            {
                int difference = Fold(x[index]) - Fold(y[index]);
                if (difference != 0)
                {
                    return difference;
                }
            }

            return x.Length - y.Length;
        }

        public override bool Equals(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
            {
                return true;
            }

            if (x is null || y is null || x.Length != y.Length)
            {
                return false;
            }

            for (int index = 0; index < x.Length; index++)
            {
                if (Fold(x[index]) != Fold(y[index]))
                {
                    return false;
                }
            }

            return true;
        }

        public override int GetHashCode(string obj)
        {
            ArgumentNullException.ThrowIfNull(obj);

            // Folded char by char so the hash agrees with Equals — the two must not disagree or
            // the part dictionary would miss lookups that Equals says are the same part.
            var hash = new HashCode();
            foreach (char character in obj)
            {
                hash.Add(Fold(character));
            }

            return hash.ToHashCode();
        }

        private static char Fold(char value) =>
            char.IsAsciiLetterUpper(value) ? (char)(value + ('a' - 'A')) : value;
    }
}
