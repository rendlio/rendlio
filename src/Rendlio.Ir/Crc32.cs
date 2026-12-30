using System.Buffers.Binary;

namespace Rendlio.Ir;

/// <summary>
/// The CRC-32 a PNG chunk carries (PNG 1.2 §D) and a ZIP entry carries (APPNOTE 4.4.7): one
/// algorithm, the reflected polynomial 0xEDB88320, so one implementation.
/// </summary>
/// <remarks>
/// Compiled into two assemblies from this one file: <c>PngEncoder</c> writes the sum here,
/// and <c>Rendlio.Ooxml</c> links the file to hold the parts it reads against theirs. A link and not
/// a project reference, because the parser has no other use for the display list.
/// </remarks>
internal static class Crc32
{
    private const int BytesPerStep = 8;
    private const int ByteValues = 256;

    /// <summary>
    /// <see cref="BytesPerStep"/> tables of <see cref="ByteValues"/> entries, one after the other.
    /// The first is the ordinary one; entry <c>i</c> of table <c>n</c> is what byte <c>i</c> becomes
    /// after <c>n</c> further zero bytes, which is what lets a step take eight bytes at once.
    /// </summary>
    private static readonly uint[] Table = BuildTable();

    /// <summary>The checksum of a run of bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>Their CRC-32.</returns>
    internal static uint Of(ReadOnlySpan<byte> data) => Append(0, data);

    /// <summary>Carries a checksum on over the bytes that follow.</summary>
    /// <param name="crc">The checksum of everything before <paramref name="data"/>; 0 for nothing.</param>
    /// <param name="data">The bytes that follow.</param>
    /// <returns>The checksum of both together.</returns>
    internal static uint Append(uint crc, ReadOnlySpan<byte> data)
    {
        uint[] table = Table;
        uint state = ~crc;

        while (data.Length >= BytesPerStep)
        {
            uint low = state ^ BinaryPrimitives.ReadUInt32LittleEndian(data);
            uint high = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
            state = table[(7 * ByteValues) + (byte)low]
                ^ table[(6 * ByteValues) + (byte)(low >> 8)]
                ^ table[(5 * ByteValues) + (byte)(low >> 16)]
                ^ table[(4 * ByteValues) + (byte)(low >> 24)]
                ^ table[(3 * ByteValues) + (byte)high]
                ^ table[(2 * ByteValues) + (byte)(high >> 8)]
                ^ table[ByteValues + (byte)(high >> 16)]
                ^ table[(byte)(high >> 24)];
            data = data[BytesPerStep..];
        }

        foreach (byte value in data)
        {
            state = table[(byte)(state ^ value)] ^ (state >> 8);
        }

        return ~state;
    }

    private static uint[] BuildTable()
    {
        uint[] table = new uint[BytesPerStep * ByteValues];
        for (uint index = 0; index < ByteValues; index++)
        {
            uint value = index;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            }

            table[index] = value;
        }

        for (int index = ByteValues; index < table.Length; index++)
        {
            uint previous = table[index - ByteValues];
            table[index] = table[(byte)previous] ^ (previous >> 8);
        }

        return table;
    }
}
