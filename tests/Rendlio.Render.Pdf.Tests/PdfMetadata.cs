using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Reads FS-07 §9's metadata back out of a produced file — the XMP packet as text, one DocInfo
/// text-string entry decoded from whichever spelling PdfSharp used, one packet element's content,
/// and the object numbers an array-valued catalog key references.
/// </summary>
/// <remarks>
/// <para>
/// <b>One copy of these five, because two suites read the same claim.</b> FS-07 §7 rows 1–3 are
/// asserted over emitter fixtures by <c>Fs07PdfA2bChecklistTests</c> and over a
/// workbook-derived document by <c>Rendlio.Engine.Tests</c>' <c>WorkbookToPdfaFixtureTests</c>, and
/// each of those readings is a small trap: the DocInfo entry has two ISO 32000-1 §7.9.2.2
/// spellings and the packet has one, the packet's element content is still XML-escaped, and an
/// array of indirect references is not a value. A second implementation of any of them would let
/// the two suites disagree about the same file. Compiled into
/// <c>tests/Rendlio.Engine.Tests</c> by source beside <see cref="PdfFile"/>,
/// <see cref="PdfStreams"/> and <see cref="PdfFontObjects"/>, and for the reason that csproj's own
/// comment gives for those three.
/// </para>
/// <para>
/// <b>These read bytes, and they assert nothing.</b> Each returns what it found or
/// <see langword="null"/>/throws on a malformed file, so the two suites can state their own
/// expectations in their own assertion library — <c>Rendlio.Render.Pdf.Tests</c> is xunit's
/// <c>Assert</c> and <c>Rendlio.Engine.Tests</c> is Shouldly. A helper that asserted would force
/// one of the two.
/// </para>
/// </remarks>
internal static class PdfMetadata
{
    /// <summary>The XMP packet of one produced document, as text.</summary>
    /// <param name="file">The document.</param>
    /// <returns>The packet.</returns>
    /// <exception cref="InvalidOperationException">The catalog names no metadata stream.</exception>
    /// <remarks>
    /// Read as UTF-8, which is what ISO 16684-1 §7.3.2 makes the packet's encoding and what the
    /// emitter writes; the stream is unfiltered — ISO 19005-2 §6.6.2.3 requires it — so the bytes
    /// between <c>stream</c> and <c>endstream</c> are the packet.
    /// </remarks>
    internal static string Packet(PdfFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        PdfObject metadata = file.XmpMetadata
            ?? throw new InvalidOperationException(
                "the catalog names no /Metadata stream, so this document has no XMP packet.");

        return Encoding.UTF8.GetString(PdfStreams.StreamBytes(file, metadata));
    }

    /// <summary>The XMP packet of one produced document, as text.</summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <returns>The packet.</returns>
    internal static string Packet(byte[] pdf) => Packet(new PdfFile(pdf));

    /// <summary>
    /// One DocInfo text-string entry, decoded from whichever of ISO 32000-1 §7.9.2.2's two
    /// spellings PdfSharp used for it.
    /// </summary>
    /// <param name="body">The DocInfo object's body.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The decoded text, or <see langword="null"/> when the key is absent.</returns>
    /// <exception cref="FormatException">
    /// The value is a hexadecimal string without §7.9.2.2's UTF-16BE byte-order mark, so it is not
    /// a text string at all.
    /// </exception>
    /// <remarks>
    /// <b>FS-07 §7 row 2 is about the value, not about the spelling.</b> A PDF text string is either
    /// PDFDocEncoded in a literal string or UTF-16BE behind a <c>FE FF</c> byte-order mark, and
    /// PdfSharp picks per value: <c>Quarterly results</c> comes out as <c>(Quarterly results)</c>
    /// and a title with an umlaut in it comes out as a hexadecimal string. The XMP packet has one
    /// spelling for both (UTF-8 XML text), so a comparison that only knew the literal form would
    /// report row 2 broken on exactly the titles where the two halves are hardest to keep together.
    /// </remarks>
    internal static string? DocInfoText(string body, string key)
    {
        if (PdfFile.LiteralString(body, key) is string literal)
        {
            return literal;
        }

        // White space inside the digits, because ISO 32000-1 §7.3.4.3 admits it and PdfSharp uses
        // it: a long value comes out wrapped, with a line break in the middle of the hex.
        Match hex = Regex.Match(body, Regex.Escape(key) + @"\s*<([0-9A-Fa-f\s]*)>", RegexOptions.None);
        if (!hex.Success)
        {
            return null;
        }

        byte[] bytes = Convert.FromHexString(
            Regex.Replace(hex.Groups[1].Value, @"\s", string.Empty, RegexOptions.None));

        if (bytes.Length < 2 || bytes[0] != 0xFE || bytes[1] != 0xFF)
        {
            throw new FormatException(
                $"{key} is a hexadecimal string without ISO 32000-1 §7.9.2.2's UTF-16BE "
                + "byte-order mark, so it is not a text string.");
        }

        return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
    }

    /// <summary>The text content of the first occurrence of one element.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="element">The element name, e.g. <c>pdf:Producer</c>.</param>
    /// <returns>The text, still XML-escaped, or <see langword="null"/> when the element is absent.</returns>
    internal static string? Element(string packet, string element)
    {
        Match match = Regex.Match(
            packet,
            "<" + Regex.Escape(element) + "[^>]*>(.*?)</" + Regex.Escape(element) + ">",
            RegexOptions.Singleline);

        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>Reverses <c>PdfXmp</c>'s three escapes, so a round trip can be asserted.</summary>
    /// <param name="escaped">The escaped text.</param>
    /// <returns>The original.</returns>
    internal static string Unescape(string escaped)
    {
        ArgumentNullException.ThrowIfNull(escaped);

        return escaped
            .Replace("&lt;", "<", StringComparison.Ordinal)
            .Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&amp;", "&", StringComparison.Ordinal);
    }

    /// <summary>The object numbers an array-valued key of one dictionary references.</summary>
    /// <param name="body">The dictionary text.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The numbers, in array order.</returns>
    /// <exception cref="InvalidOperationException">The key holds no array.</exception>
    internal static int[] ArrayReferences(string body, string key)
    {
        Match array = Regex.Match(body, Regex.Escape(key) + @"\s*\[([^\]]*)\]", RegexOptions.Singleline);
        if (!array.Success)
        {
            throw new InvalidOperationException($"no array under {key} in: {body}");
        }

        return
        [
            .. Regex.Matches(array.Groups[1].Value, @"(\d+)\s+\d+\s+R")
                .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)),
        ];
    }
}
