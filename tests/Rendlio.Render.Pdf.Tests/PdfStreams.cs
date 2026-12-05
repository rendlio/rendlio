using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Reads the data of a stream object back out of a produced file, and inflates it with a decoder
/// this repository did not write.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ZLibStream"/> in decompression mode is <c>FlateEncoderTests</c>' standing
/// oracle for the same reason it is this type's: what makes the emitted bytes <em>right</em> rather
/// than merely stable is that something outside this tree can read them. Every test that compares
/// a page's operator text against a golden or against <c>PdfContentWriter</c>'s own output
/// goes through here, so the two comparisons cannot drift apart in how they reach the bytes.
/// </para>
/// </remarks>
internal static class PdfStreams
{
    /// <summary>
    /// Inflates one PDF stream with a decoder this repository did not write, and reads it as the
    /// ASCII operator text it is.
    /// </summary>
    /// <param name="compressed">The stream data, RFC 1950 as <c>/FlateDecode</c> requires.</param>
    /// <returns>The operator text.</returns>
    internal static string InflateToText(byte[] compressed) =>
        System.Text.Encoding.UTF8.GetString(Inflate(compressed));

    /// <summary>
    /// Inflates one PDF stream with a decoder this repository did not write, and hands back the
    /// bytes — for the streams that are samples rather than operator text.
    /// </summary>
    /// <param name="compressed">The stream data, RFC 1950 as <c>/FlateDecode</c> requires.</param>
    /// <returns>The uncompressed bytes.</returns>
    /// <remarks>
    /// FS-07 §6 rows 3 and 4 put an image's decoded samples and its alpha plane inside
    /// <c>FlateDecode</c> streams, and what those have to equal is <c>PngDecoder</c>'s own two
    /// buffers — a comparison of bytes, not of text, which reading them through
    /// <see cref="InflateToText"/> would corrupt the moment a sample was not valid UTF-8.
    /// </remarks>
    internal static byte[] Inflate(byte[] compressed)
    {
        using MemoryStream source = new(compressed);
        using ZLibStream decompressor = new(source, CompressionMode.Decompress);
        using MemoryStream destination = new();
        decompressor.CopyTo(destination);
        return destination.ToArray();
    }

    /// <summary>
    /// Every page's content stream object, in page order, resolved through the page's own
    /// <c>/Contents</c>.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>One object per page.</returns>
    /// <remarks>
    /// <b>Not "the stream-bearing objects with no <c>/Type</c>".</b> That recogniser was true of
    /// every document this emitter produced until FS-07 §7 row 3's ICC profile stream landed in
    /// every one of them (RE-690) — it has no <c>/Type</c> either, and it is created before the
    /// pages, so it came first and every caller comparing "the first content stream" against a
    /// page's operator text was suddenly reading a colour profile.
    /// <c>Fs07DoubleRunGateTests</c> had already said so in a comment and resolved the reference
    /// itself; this is that walk, in one place, for the callers that had not.
    /// </remarks>
    internal static IReadOnlyList<PdfObject> PageContents(PdfFile file)
    {
        List<PdfObject> streams = [];

        foreach (PdfObject page in file.Objects.Where(
            static candidate => string.Equals(candidate.Type, "Page", StringComparison.Ordinal)))
        {
            Match contents = Regex.Match(page.Body, @"/Contents\s*\[?\s*(\d+)\s+\d+\s+R", RegexOptions.None);
            Assert.True(contents.Success, $"page object {page.Number} names no content stream: {page.Body}");

            streams.Add(file.Object(int.Parse(contents.Groups[1].Value, CultureInfo.InvariantCulture)));
        }

        return streams;
    }

    /// <summary>
    /// Every glyph code one page's operator text shows, in paint order: the four-hex-digit codes
    /// inside the <c>&lt;…&gt;</c> strings of a <c>Tj</c> or a <c>TJ</c>, which with
    /// <c>Identity-H</c> are the gids themselves (FS-07 §4).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Code by code, because a substring is the wrong instrument for this question.</b> The
    /// obvious needle for "does this stream reference gid 0" is <c>&lt;0000</c>, and it only matches
    /// a gid 0 at a glyph string's <em>head</em>: <c>&lt;00410000&gt;</c> is a reference to
    /// <c>.notdef</c> that it reads straight past. Shortening it to <c>0000</c> makes it worse
    /// rather than better — <c>0.0000 0.0000 0.0000 rg</c> is FS-07 §4's own fill-colour row, so the
    /// needle fires on a page that shows no glyph at all. Parsing is what makes the claim ISO
    /// 19005-2 §6.2.11.8's claim.
    /// </para>
    /// <para>
    /// The reading is of one page's operator text, whether it came from
    /// <c>ContentStreamEmitter</c> or from <see cref="InflateToText"/> over a produced document, so
    /// the operator-level and end-to-end statements of a rule are one reading of the stream rather
    /// than two.
    /// </para>
    /// </remarks>
    /// <param name="operatorText">The page's operator text.</param>
    /// <returns>The codes, in the order they are shown.</returns>
    internal static List<string> GlyphCodes(string operatorText)
    {
        ArgumentNullException.ThrowIfNull(operatorText);

        List<string> codes = [];
        foreach (string line in operatorText.Split('\n'))
        {
            string trimmed = line.TrimEnd('\r');
            if (!trimmed.EndsWith(" Tj", StringComparison.Ordinal)
                && !trimmed.EndsWith(" TJ", StringComparison.Ordinal))
            {
                continue;
            }

            int cursor = 0;
            while ((cursor = trimmed.IndexOf('<', cursor)) >= 0)
            {
                int close = trimmed.IndexOf('>', cursor);
                Assert.True(close > cursor, "an unterminated hex string: " + trimmed);

                string hex = trimmed[(cursor + 1)..close];
                Assert.True(hex.Length % 4 == 0, "an Identity-H string of an odd byte count: " + trimmed);
                for (int index = 0; index < hex.Length; index += 4)
                {
                    codes.Add(hex.Substring(index, 4));
                }

                cursor = close + 1;
            }
        }

        return codes;
    }

    /// <summary>The raw bytes between <c>stream</c> and <c>endstream</c> of one object.</summary>
    /// <param name="file">The file.</param>
    /// <param name="stream">The object.</param>
    /// <returns>The stream data, exactly <c>/Length</c> bytes of it.</returns>
    internal static byte[] StreamBytes(PdfFile file, PdfObject stream)
    {
        int declared = int.Parse(
            Regex.Match(stream.Body, @"/Length\s+(\d+)", RegexOptions.None).Groups[1].Value,
            CultureInfo.InvariantCulture);

        int keyword = stream.Body.IndexOf("stream", StringComparison.Ordinal);
        Assert.True(keyword >= 0, "the object carries no stream keyword");

        // ISO 32000-1 §7.3.8.1: the keyword is followed by CRLF or LF, never by CR alone.
        int data = stream.Offset + keyword + "stream".Length;
        if (file.Bytes[data] == (byte)'\r')
        {
            data++;
        }

        Assert.Equal((byte)'\n', file.Bytes[data]);
        data++;

        return file.Bytes[data..(data + declared)];
    }
}
