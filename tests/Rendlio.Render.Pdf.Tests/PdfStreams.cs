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
