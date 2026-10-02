using System.Text;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the encoding out of a part's XML declaration (FS-01 §1.4).
/// </summary>
/// <remarks>
/// Scanned from the bytes rather than taken from an <see cref="System.Xml.XmlReader"/> node,
/// for two reasons. The declaration is the reader's first node, so consuming it to inspect it
/// would change what every part parser sees; and an encoding .NET cannot load makes
/// <c>XmlReader.Create</c> itself throw, before any node exists to inspect. The same
/// bytes-first approach <see cref="GuardedXmlReader"/> uses for its DOCTYPE classification.
/// </remarks>
public static class XmlPrologue
{
    /// <summary>
    /// Bytes scanned for the declaration. XML allows only whitespace before it, and the
    /// declaration itself is short, so this is generous rather than tuned.
    /// </summary>
    public const int ScanLength = 1024;

    /// <summary>
    /// The encodings FS-01 §1.4 honours. UTF-8 with or without a BOM, and UTF-16 — anything
    /// else declared is W1004, exit 3. Deliberately not widened to the byte-order-specific
    /// spellings or to aliases: §1.4 names two encodings and this is that list.
    /// </summary>
    private static readonly string[] HonouredEncodings = ["utf-8", "utf-16"];

    /// <summary>Whether a declared encoding is one FS-01 §1.4 honours.</summary>
    /// <param name="declared">
    /// The <c>encoding</c> pseudo-attribute, or <see langword="null"/> when the part declares
    /// none. Absent is honoured: XML's default is UTF-8.
    /// </param>
    /// <returns>Whether the part may be read.</returns>
    public static bool IsHonoured(string? declared)
    {
        if (declared is null)
        {
            return true;
        }

        foreach (string honoured in HonouredEncodings)
        {
            // Encoding names are case-insensitive ASCII (XML 1.0 §4.3.3).
            if (string.Equals(declared, honoured, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Reads the <c>encoding</c> pseudo-attribute of a part's XML declaration.
    /// </summary>
    /// <param name="stream">
    /// A seekable stream over the part. Its position is restored before returning.
    /// </param>
    /// <returns>
    /// The declared encoding, or <see langword="null"/> when the part has no declaration or
    /// declares no encoding.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    public static string? ReadDeclaredEncoding(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek)
        {
            return null;
        }

        long resume = stream.Position;
        try
        {
            stream.Position = 0;
            byte[] buffer = new byte[(int)Math.Min(ScanLength, stream.Length)];
            int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            return ParseDeclaration(Decode(buffer.AsSpan(0, read)));
        }
        catch (IOException)
        {
            return null;
        }
        finally
        {
            stream.Position = resume;
        }
    }

    /// <summary>Extracts the encoding pseudo-attribute from a decoded prolog window.</summary>
    /// <param name="prolog">The start of the part, decoded.</param>
    /// <returns>The declared encoding, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prolog"/> is null.</exception>
    internal static string? ParseDeclaration(string prolog)
    {
        ArgumentNullException.ThrowIfNull(prolog);

        ReadOnlySpan<char> span = prolog.AsSpan().TrimStart();
        if (!span.StartsWith("<?xml", StringComparison.Ordinal))
        {
            return null;
        }

        int close = span.IndexOf("?>", StringComparison.Ordinal);
        if (close < 0)
        {
            return null;
        }

        ReadOnlySpan<char> declaration = span[..close];
        int at = declaration.IndexOf("encoding", StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        ReadOnlySpan<char> rest = declaration[(at + "encoding".Length)..].TrimStart();
        if (rest.IsEmpty || rest[0] != '=')
        {
            return null;
        }

        rest = rest[1..].TrimStart();
        if (rest.IsEmpty || (rest[0] != '"' && rest[0] != '\''))
        {
            return null;
        }

        char quote = rest[0];
        rest = rest[1..];
        int end = rest.IndexOf(quote);
        return end < 0 ? null : rest[..end].Trim().ToString();
    }

    // Only the encodings §1.4 admits are decoded, plus ASCII-compatible bytes for anything
    // else: the declaration itself is ASCII in every encoding XML permits for it, so a
    // mis-decode here can only fail to find a name that a stricter parse would also reject.
    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return Encoding.Unicode.GetString(bytes[2..]);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            bytes = bytes[3..];
        }

        // A BOM-less UTF-16 part: the declaration's characters arrive interleaved with NULs,
        // which no ASCII decode can read. Detected by the NUL after '<' rather than guessed.
        if (bytes.Length >= 2 && bytes[0] == (byte)'<' && bytes[1] == 0)
        {
            return Encoding.Unicode.GetString(bytes);
        }

        if (bytes.Length >= 2 && bytes[0] == 0 && bytes[1] == (byte)'<')
        {
            return Encoding.BigEndianUnicode.GetString(bytes);
        }

        return Encoding.UTF8.GetString(bytes);
    }
}
