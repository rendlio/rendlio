using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Reads FS-07 §4's six font objects back out of a produced file — the Type0 dictionary, its
/// CIDFontType2 descendant, the descriptor, and the three streams the descriptor and the Type0
/// name — through <see cref="PdfFile"/>, so every reading is off the bytes and never through
/// PdfSharp (ADR-001 Addendum A §A.6 instruction 8).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PdfObject.Name"/> reads a name whose characters are letters and digits, which is
/// every name the document layer writes and not the ones the font layer adds: FS-06 §11.5's
/// <c>TAG+Family</c> carries a <c>+</c>, and a family outside the regular character range arrives
/// as <c>#xx</c> escapes (<see cref="PdfEmbeddedFont.NameToken"/>). <see cref="NameValue"/> reads a
/// name token as ISO 32000-1 §7.3.5 delimits one — up to the next white-space or delimiter — so the
/// three <c>/BaseFont</c> and <c>/FontName</c> values can be compared whole.
/// </para>
/// <para>
/// Streams inflate through <see cref="ZLibStream"/>, the same decoder <see cref="PdfStreams"/> uses
/// for operator text; this type adds the byte form, because a font program and a <c>CIDSet</c> are
/// bytes and reading them as UTF-8 would fold any invalid sequence into U+FFFD before the compare.
/// </para>
/// </remarks>
internal static class PdfFontObjects
{
    /// <summary>The <c>/Subtype /Type0</c> font dictionaries, in object-number order.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The Type0 fonts; empty for a document that embedded none.</returns>
    internal static IReadOnlyList<PdfObject> Type0Fonts(PdfFile file) =>
        [.. file.Objects.Where(static candidate => string.Equals(candidate.Name("/Subtype"), "Type0", StringComparison.Ordinal))];

    /// <summary>The one Type0 font of a document that embedded exactly one.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The Type0 font dictionary.</returns>
    internal static PdfObject Type0(PdfFile file) => Assert.Single(Type0Fonts(file));

    /// <summary>The CIDFontType2 a Type0 font descends to — its <c>/DescendantFonts</c>' one element.</summary>
    /// <param name="file">The file.</param>
    /// <param name="type0">The Type0 font.</param>
    /// <returns>The CIDFont dictionary.</returns>
    internal static PdfObject Descendant(PdfFile file, PdfObject type0)
    {
        Match match = Regex.Match(type0.Body, @"/DescendantFonts\s*\[\s*(\d+)\s+0\s+R\s*\]", RegexOptions.None);
        Assert.True(match.Success, "the Type0 font names no single descendant: " + type0.Body);
        return file.Object(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>The object one key of one dictionary references indirectly.</summary>
    /// <param name="file">The file.</param>
    /// <param name="from">The dictionary.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The referenced object.</returns>
    internal static PdfObject Referenced(PdfFile file, PdfObject from, string key)
    {
        Match match = Regex.Match(from.Body, Regex.Escape(key) + @"\s+(\d+)\s+0\s+R\b", RegexOptions.None);
        Assert.True(match.Success, $"no indirect reference under {key} in object {from.Number.ToString(CultureInfo.InvariantCulture)}: {from.Body}");
        return file.Object(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The value of one name-valued key as its whole token — every character up to the next
    /// white-space or delimiter (ISO 32000-1 §7.3.5), so <c>+</c> and <c>#xx</c> escapes are kept.
    /// </summary>
    /// <param name="from">The dictionary.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The token without its leading slash.</returns>
    internal static string NameValue(PdfObject from, string key)
    {
        Match match = Regex.Match(from.Body, Regex.Escape(key) + @"\s*/([^\s/\[\]<>(){}%]+)", RegexOptions.None);
        Assert.True(match.Success, $"no name under {key} in object {from.Number.ToString(CultureInfo.InvariantCulture)}: {from.Body}");
        return match.Groups[1].Value;
    }

    /// <summary>The value of one integer-valued key.</summary>
    /// <param name="from">The dictionary.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The integer.</returns>
    internal static int Integer(PdfObject from, string key)
    {
        Match match = Regex.Match(from.Body, Regex.Escape(key) + @"\s+(-?\d+)\b", RegexOptions.None);
        Assert.True(match.Success, $"no integer under {key} in object {from.Number.ToString(CultureInfo.InvariantCulture)}: {from.Body}");
        return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The text of one array-valued key, brackets included, read up to the matching close bracket
    /// so a nested array — the CIDFont's <c>/W</c> — comes back whole.
    /// </summary>
    /// <param name="from">The dictionary.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The array text.</returns>
    internal static string ArrayText(PdfObject from, string key)
    {
        Match match = Regex.Match(from.Body, Regex.Escape(key) + @"\s*\[", RegexOptions.None);
        Assert.True(match.Success, $"no array under {key} in object {from.Number.ToString(CultureInfo.InvariantCulture)}: {from.Body}");

        int start = match.Index + match.Length - 1;
        int depth = 0;
        for (int at = start; at < from.Body.Length; at++)
        {
            if (from.Body[at] == '[')
            {
                depth++;
            }
            else if (from.Body[at] == ']' && --depth == 0)
            {
                return from.Body[start..(at + 1)];
            }
        }

        throw new InvalidOperationException($"the array under {key} is not closed: {from.Body}");
    }

    /// <summary>One stream's data, inflated with a decoder this repository did not write, as bytes.</summary>
    /// <param name="file">The file.</param>
    /// <param name="stream">The stream object.</param>
    /// <returns>The inflated bytes.</returns>
    internal static byte[] Inflated(PdfFile file, PdfObject stream)
    {
        Assert.Equal("FlateDecode", stream.Name("/Filter"));

        using MemoryStream source = new(PdfStreams.StreamBytes(file, stream));
        using ZLibStream decompressor = new(source, CompressionMode.Decompress);
        using MemoryStream destination = new();
        decompressor.CopyTo(destination);
        return destination.ToArray();
    }
}
