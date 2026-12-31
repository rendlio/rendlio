using System.Buffers.Binary;

namespace Rendlio.Text;

/// <summary>
/// Takes one font out of a font collection (<c>.ttc</c>), as a font file of its own (FS-06 §1).
/// </summary>
/// <remarks>
/// <para>
/// A collection is one file with several table directories that share tables. Every reader after the
/// scan (the shaper, the subsetter, the outline reader both back-ends draw from) takes one font file and
/// knows of no number beside it, so the font is taken out here, once: its directory and the tables it
/// names, copied one after the other. That way no reader can be handed a collection without being told
/// which of its fonts is meant, and the digest of the bytes tells two fonts of one file apart, which the
/// font id of the IR and the subset tag (FS-06 §11.5) both rest on.
/// </para>
/// <para>
/// Nothing in a table is changed, and the order is that of the directory, so the same file gives the same
/// bytes on every machine (FS-00 §3 R4). <c>head.checkSumAdjustment</c> stays the collection's, which
/// nobody reads; the subset writer computes its own.
/// </para>
/// </remarks>
internal static class SfntCollection
{
    /// <summary>
    /// The most fonts one collection may declare. The largest that is published holds 128; the header
    /// could claim four thousand million.
    /// </summary>
    internal const int MaxFonts = 1024;

    /// <summary>Bytes of a collection's header before the first offset: tag, version, number of fonts.</summary>
    private const int HeaderLength = 12;

    /// <summary>Whether a file starts as a collection does.</summary>
    /// <param name="file">The font file.</param>
    /// <returns><see langword="true"/> for a <c>ttcf</c> header.</returns>
    internal static bool IsCollection(ReadOnlySpan<byte> file) =>
        file.Length >= sizeof(uint)
        && BinaryPrimitives.ReadUInt32BigEndian(file) == SfntFont.VersionCollection;

    /// <summary>How many fonts a collection holds.</summary>
    /// <param name="file">The collection.</param>
    /// <returns>The number, at least 1.</returns>
    /// <exception cref="SfntFormatException">
    /// The header is cut short, or declares no font, more than <see cref="MaxFonts"/>, or more than the file
    /// has offsets for.
    /// </exception>
    internal static int Count(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderLength)
        {
            throw new SfntFormatException(
                $"The font collection is {file.Length} bytes; its header alone is {HeaderLength}.");
        }

        uint count = BinaryPrimitives.ReadUInt32BigEndian(file[8..]);
        if (count is 0 or > MaxFonts || HeaderLength + (count * sizeof(uint)) > file.Length)
        {
            throw new SfntFormatException(
                $"The font collection declares {count} fonts, which a file of {file.Length} bytes does not hold.");
        }

        return (int)count;
    }

    /// <summary>One font of a collection, as a complete font file.</summary>
    /// <param name="file">The collection.</param>
    /// <param name="index">Which font, from 0, in the order of the collection's header.</param>
    /// <returns>The font file.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The collection has no font of that number.</exception>
    /// <exception cref="SfntFormatException">
    /// The header is malformed (<see cref="Count"/>), the font's directory or one of its tables lies outside
    /// the file, or its tables are together longer than the file, so that some must lie over each other.
    /// </exception>
    internal static byte[] Font(ReadOnlySpan<byte> file, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count(file));

        uint start = BinaryPrimitives.ReadUInt32BigEndian(file[(HeaderLength + (index * sizeof(uint)))..]);
        if (start > file.Length - SfntFont.OffsetTableLength)
        {
            throw new SfntFormatException(
                $"Font {index} of the collection is declared at offset {start}, outside the {file.Length}-byte file.");
        }

        ReadOnlySpan<byte> directory = file[(int)start..];
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(directory[4..]);
        int directoryLength = SfntFont.OffsetTableLength + (tableCount * SfntFont.DirectoryRecordLength);
        if (directoryLength > directory.Length)
        {
            throw new SfntFormatException(
                $"Font {index} of the collection declares {tableCount} tables, whose directory does not fit the file.");
        }

        // Added up before anything is allocated: 65,535 records may each name the whole file.
        long tables = 0;
        long length = directoryLength;
        for (int table = 0; table < tableCount; table++)
        {
            (uint tag, uint at, uint size) = Record(directory, table);

            // 64-bit arithmetic on two 32-bit fields read out of the font, as in SfntFont.Read.
            if ((long)at + size > file.Length)
            {
                throw new SfntFormatException(
                    $"The '{SfntFont.DescribeTag(tag)}' table of font {index} is declared at offset {at} with length "
                    + $"{size}, which ends past the {file.Length}-byte file.");
            }

            tables += size;
            length += Aligned(size);
        }

        if (tables > file.Length || length > Array.MaxLength)
        {
            throw new SfntFormatException(
                $"The tables of font {index} are together {tables} bytes, in a file of {file.Length}.");
        }

        byte[] font = new byte[length];
        directory[..directoryLength].CopyTo(font);
        int cursor = directoryLength;
        for (int table = 0; table < tableCount; table++)
        {
            (_, uint at, uint size) = Record(directory, table);
            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(RecordStart(table) + 8), (uint)cursor);
            file.Slice((int)at, (int)size).CopyTo(font.AsSpan(cursor));
            cursor += (int)Aligned(size);
        }

        return font;
    }

    private static (uint Tag, uint At, uint Size) Record(ReadOnlySpan<byte> directory, int table)
    {
        ReadOnlySpan<byte> record = directory[RecordStart(table)..];
        return (
            BinaryPrimitives.ReadUInt32BigEndian(record),
            BinaryPrimitives.ReadUInt32BigEndian(record[8..]),
            BinaryPrimitives.ReadUInt32BigEndian(record[12..]));
    }

    private static int RecordStart(int table) =>
        SfntFont.OffsetTableLength + (table * SfntFont.DirectoryRecordLength);

    /// <summary>A table's length with the padding the format asks for behind it.</summary>
    private static long Aligned(uint length) => (length + 3L) & ~3L;
}
