using System.Buffers.Binary;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Hand-assembled subset font files for the two shapes FS-06 §11 can hand this front that
/// <c>Rendlio.Ir.SfntGlyphOutlines</c> declines to decode: a CFF-flavoured face, which is FS-07
/// OPEN-19's content case, and a face whose outline tables contradict each other, which is a
/// corrupt handoff.
/// </summary>
/// <remarks>
/// <para>
/// Assembled here rather than vendored, because no bundled face is CFF-flavoured (FS-06 §1 admits
/// one only through <c>--fonts-dir</c> or the opt-in system scan) and a real <c>.otf</c> in the
/// tree would be an ADR-016 licence decision this front has no reason to take. Only the fields the
/// reader reads are realistic; nothing here is a font a scaler could open, which is the point —
/// what these bytes have to be right about is the table directory, and that they are.
/// </para>
/// <para>
/// The same shape as <c>tests/Rendlio.Render.Png.Tests/SyntheticGlyf.cs</c> and
/// <c>tests/Rendlio.Text.Tests/SyntheticSfnt.cs</c>, and not shared with either: FS-07 §1 forbids
/// this front to reference <c>Rendlio.Text</c>, and FS-00 §4 makes the two emitters siblings that
/// do not reference each other. Three table directories written three times is what that costs; a
/// table directory is twelve lines.
/// </para>
/// </remarks>
internal static class SyntheticSubset
{
    /// <summary><c>sfntVersion</c> <c>'OTTO'</c> — outlines carried as Type 2 charstrings.</summary>
    private const uint OpenTypeCffVersion = 0x4F54_544F;

    /// <summary><c>sfntVersion</c> 1.0 — TrueType outlines.</summary>
    private const uint TrueTypeVersion = 0x0001_0000;

    private const int OffsetTableLength = 12;

    private const int DirectoryRecordLength = 16;

    /// <summary>
    /// A CFF-flavoured subset: an <c>OTTO</c> face carrying <c>head</c>, <c>maxp</c> and a
    /// <c>CFF </c> table, and no <c>glyf</c>/<c>loca</c> pair at all.
    /// </summary>
    /// <remarks>
    /// The shape <c>SfntSubsetWriter</c> writes for one — FS-06 §11 copies the <c>CFF </c> table
    /// across whole rather than rewriting charstrings, so the subset of a <c>.otf</c> is an
    /// <c>.otf</c>. The <c>CFF </c> bytes are its four-byte header (major 1, minor 0, hdrSize 4,
    /// offSize 1) and nothing after it: this front never looks inside.
    /// </remarks>
    /// <param name="glyphCount"><c>maxp.numGlyphs</c>.</param>
    /// <returns>The font file.</returns>
    internal static byte[] Cff(ushort glyphCount = 8) => Assemble(
        OpenTypeCffVersion,
        ("CFF ", [1, 0, 4, 1]),
        ("head", Head(1000)),
        ("maxp", Maxp(glyphCount)));

    /// <summary>
    /// A malformed subset: a TrueType face carrying <c>glyf</c> without the <c>loca</c> that says
    /// where each record starts.
    /// </summary>
    /// <remarks>
    /// Not a face any subsetter writes, which is the point — it is a corrupt handoff, the one case
    /// where refusing is FS-00 §10's bug arm rather than a judgement about content, and the
    /// diagnostic has to keep saying so on every call.
    /// </remarks>
    /// <returns>The font file.</returns>
    internal static byte[] GlyfWithoutLoca() => Assemble(
        TrueTypeVersion,
        ("glyf", new byte[16]),
        ("head", Head(1000)),
        ("maxp", Maxp(2)));

    /// <summary>An sfnt of the given version over the given tables, each table four-byte aligned.</summary>
    /// <param name="version">The <c>sfntVersion</c> word.</param>
    /// <param name="tables">The tables, in any order; the directory sorts them by tag.</param>
    /// <returns>The font file.</returns>
    private static byte[] Assemble(uint version, params (string Tag, byte[] Bytes)[] tables)
    {
        (string Tag, byte[] Bytes)[] sorted = [.. tables.OrderBy(static table => table.Tag, StringComparer.Ordinal)];

        int directory = OffsetTableLength + (DirectoryRecordLength * sorted.Length);
        byte[] file = new byte[directory + sorted.Sum(table => Aligned(table.Bytes.Length))];

        BinaryPrimitives.WriteUInt32BigEndian(file, version);
        BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(4), (ushort)sorted.Length);

        // searchRange, entrySelector and rangeShift: the reader does not read them, and a subsetter
        // that wrote them wrong would still be read by it. Left zero rather than computed, so that
        // nothing here reads as a claim about a field this front has an opinion on.
        int offset = directory;
        for (int index = 0; index < sorted.Length; index++)
        {
            (string tag, byte[] bytes) = sorted[index];
            Span<byte> record = file.AsSpan(OffsetTableLength + (index * DirectoryRecordLength));

            for (int letter = 0; letter < 4; letter++)
            {
                record[letter] = (byte)tag[letter];
            }

            BinaryPrimitives.WriteUInt32BigEndian(record[8..], (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(record[12..], (uint)bytes.Length);

            bytes.CopyTo(file.AsSpan(offset));
            offset += Aligned(bytes.Length);
        }

        return file;
    }

    /// <summary>A 54-byte <c>head</c>: <c>unitsPerEm</c> at 18, <c>indexToLocFormat</c> 0 at 50.</summary>
    /// <param name="unitsPerEm">The em.</param>
    /// <returns>The table.</returns>
    private static byte[] Head(ushort unitsPerEm)
    {
        byte[] head = new byte[54];
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(18), unitsPerEm);
        return head;
    }

    /// <summary>A 6-byte <c>maxp</c>: <c>numGlyphs</c> at 4.</summary>
    /// <param name="glyphCount">The glyph count.</param>
    /// <returns>The table.</returns>
    private static byte[] Maxp(ushort glyphCount)
    {
        byte[] maxp = new byte[6];
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), glyphCount);
        return maxp;
    }

    /// <summary>A table length rounded up to the four-byte boundary the format aligns tables on.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The padded length.</returns>
    private static int Aligned(int length) => (length + 3) & ~3;
}
