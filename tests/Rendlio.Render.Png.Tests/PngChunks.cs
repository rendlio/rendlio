using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// An encoded PNG walked as the chunk sequence it is: signature, then length / type / payload /
/// CRC-32 until <c>IEND</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>FS-07 §10.3's third clause is a claim about chunks, and only a chunk walk can test it.</b>
/// Searching the file for the bytes <c>tEXt</c> or <c>tIME</c> would be the wrong instrument twice
/// over: a four-byte string occurs inside a deflate stream by chance, so the search reports chunks
/// that are not there, and a chunk type is only a chunk type at the offset the lengths lead to, so
/// the search cannot tell an absent one from a coincidence either way. The walk reads the lengths.
/// </para>
/// <para>
/// <b>The reader validates rather than trusts</b> — every chunk's CRC-32 is recomputed and compared.
/// That is what keeps a walk from being a parser certifying its own output: a mis-stepped offset
/// lands on bytes whose CRC does not hold, so a wrong walk throws instead of returning a wrong
/// chunk list. <c>Fs07PngEncodingTests.A_reader_that_walks_past_a_chunk_boundary_refuses_the_file</c>
/// is the falsification.
/// </para>
/// <para>
/// BCL only, and no dependency on SkiaSharp: the point of reading the bytes back is that they are
/// read by something other than what wrote them. This is the same instrument, and the same argument,
/// as <c>apps/cli-conformance</c>'s <c>PngStructure</c>; that one lives behind the CLI in a lane this
/// project cannot reference, and it decodes the image where this one only walks the container.
/// </para>
/// </remarks>
internal static class PngChunks
{
    /// <summary>The eight-byte PNG signature every encoded page opens with.</summary>
    internal static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>
    /// Walks an encoded PNG and returns its chunks in file order.
    /// </summary>
    /// <param name="png">The encoded bytes.</param>
    /// <returns>Every chunk, in the order the file carries them.</returns>
    /// <exception cref="InvalidOperationException">
    /// The signature is wrong, a chunk runs past the end of the file, or a chunk's CRC-32 does not
    /// hold.
    /// </exception>
    internal static IReadOnlyList<PngChunk> Read(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);

        if (png.Length < Signature.Length || !png.AsSpan(0, Signature.Length).SequenceEqual(Signature))
        {
            throw new InvalidOperationException("Not a PNG: the eight-byte signature is missing.");
        }

        List<PngChunk> chunks = [];
        int at = Signature.Length;
        while (at < png.Length)
        {
            if (at + 12 > png.Length)
            {
                throw new InvalidOperationException(
                    $"The file ends inside a chunk header, {(png.Length - at).ToString(CultureInfo.InvariantCulture)} bytes short of one.");
            }

            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at, 4));
            string type = Encoding.ASCII.GetString(png, at + 4, 4);
            if (length < 0 || at + 12 + (long)length > png.Length)
            {
                throw new InvalidOperationException(
                    $"Chunk '{type}' declares {length.ToString(CultureInfo.InvariantCulture)} bytes, which runs past the end of the file.");
            }

            uint declared = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at + 8 + length, 4));
            uint actual = Crc32(png.AsSpan(at + 4, 4 + length));
            if (actual != declared)
            {
                throw new InvalidOperationException(
                    $"Chunk '{type}' at offset {at.ToString(CultureInfo.InvariantCulture)} has CRC-32 "
                    + $"{actual.ToString("x8", CultureInfo.InvariantCulture)} but declares "
                    + $"{declared.ToString("x8", CultureInfo.InvariantCulture)}.");
            }

            chunks.Add(new PngChunk(type, png[(at + 8)..(at + 8 + length)]));
            at += 12 + length;
        }

        return chunks;
    }

    /// <summary>The chunk types of an encoded PNG, in file order.</summary>
    /// <param name="png">The encoded bytes.</param>
    /// <returns>One entry per chunk.</returns>
    internal static IReadOnlyList<string> TypesOf(byte[] png) => [.. Read(png).Select(chunk => chunk.Type)];

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFF;
    }

    private static uint[] BuildCrcTable()
    {
        uint[] table = new uint[256];
        for (uint index = 0; index < table.Length; index++)
        {
            uint value = index;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            }

            table[index] = value;
        }

        return table;
    }
}

/// <summary>One PNG chunk: its four-letter type and its payload, CRC already checked.</summary>
/// <param name="Type">The four ASCII letters naming the chunk.</param>
/// <param name="Data">The payload, without the length, the type or the CRC.</param>
internal sealed record PngChunk(string Type, byte[] Data);
