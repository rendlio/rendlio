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
/// <see cref="ZLibStream"/> in decompression mode is <see cref="FlateEncoderTests"/>' standing
/// oracle for the same reason it is this type's: what makes the emitted bytes <em>right</em> rather
/// than merely stable is that something outside this tree can read them. Every test that compares
/// a page's operator text against a golden or against <see cref="PdfContentWriter"/>'s own output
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
    internal static string InflateToText(byte[] compressed)
    {
        using MemoryStream source = new(compressed);
        using ZLibStream decompressor = new(source, CompressionMode.Decompress);
        using MemoryStream destination = new();
        decompressor.CopyTo(destination);
        return System.Text.Encoding.UTF8.GetString(destination.ToArray());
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
