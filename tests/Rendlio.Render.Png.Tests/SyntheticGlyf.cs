using System.Buffers.Binary;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// Hand-assembled sfnt faces whose <c>glyf</c> records are written out point by point, so that a
/// test's expected outline is a transcription of the record rather than a second reading of it.
/// </summary>
/// <remarks>
/// <para>
/// Only the four tables <see cref="TrueTypeFace"/> reads — <c>head</c>, <c>maxp</c>, <c>loca</c>,
/// <c>glyf</c> — are written, and nothing about them beyond the fields it reads is realistic: a
/// face built here is not a font SkiaSharp could open, which is the point. The same shape as
/// <c>tests/Rendlio.Text.Tests/SyntheticSfnt.cs</c>, which the PDF front uses for the same reason,
/// and not shared with it because this project must not reference that one (FS-07 §11).
/// </para>
/// <para>
/// Two spellings of a simple glyph are provided on purpose. <see cref="Simple(Point[][])"/> writes every
/// coordinate as a signed word with no repeat flags — the long form, and the one a reader that
/// only handled the long form would pass. <see cref="Compact"/> writes the same points the way a
/// real face does — bytes with a sign bit for small deltas, "same as before" for a zero, repeat
/// counts for runs of equal flags — so a test can hold the two decodings equal.
/// </para>
/// </remarks>
internal static class SyntheticGlyf
{
    private const uint VersionTrueType = 0x00010000;

    /// <summary>One point of a simple glyph, in design units.</summary>
    /// <param name="X">The x coordinate.</param>
    /// <param name="Y">The y coordinate, y up as the format has it.</param>
    /// <param name="On">Whether the point is on the curve.</param>
    internal readonly record struct Point(int X, int Y, bool On);

    /// <summary>One component of a composite glyph.</summary>
    /// <param name="Gid">The component glyph's id.</param>
    /// <param name="Arg1">The x offset, or the parent's point index when <paramref name="XyValues"/> is off.</param>
    /// <param name="Arg2">The y offset, or the component's point index when <paramref name="XyValues"/> is off.</param>
    /// <param name="WordArguments"><c>ARG_1_AND_2_ARE_WORDS</c>: 16-bit arguments rather than 8-bit.</param>
    /// <param name="XyValues"><c>ARGS_ARE_XY_VALUES</c>: the arguments are an offset, not point indices.</param>
    /// <param name="Transform">
    /// <see langword="null"/> for none; one value for <c>WE_HAVE_A_SCALE</c>; two for
    /// <c>WE_HAVE_AN_X_AND_Y_SCALE</c>; four — xscale, scale01, scale10, yscale — for
    /// <c>WE_HAVE_A_TWO_BY_TWO</c>.
    /// </param>
    /// <param name="ScaledOffset"><c>SCALED_COMPONENT_OFFSET</c>.</param>
    /// <param name="UnscaledOffset"><c>UNSCALED_COMPONENT_OFFSET</c>.</param>
    internal sealed record Component(
        ushort Gid,
        int Arg1,
        int Arg2,
        bool WordArguments = false,
        bool XyValues = true,
        double[]? Transform = null,
        bool ScaledOffset = false,
        bool UnscaledOffset = false);

    /// <summary>A face over the given glyph records, with a long or short <c>loca</c>.</summary>
    /// <param name="unitsPerEm">The em to write into <c>head</c>.</param>
    /// <param name="longLoca">Whether <c>indexToLocFormat</c> is 1 (32-bit offsets) or 0 (16-bit half-offsets).</param>
    /// <param name="glyphs">One record per glyph id; an empty array is an empty glyph.</param>
    /// <returns>The font file.</returns>
    internal static byte[] Face(ushort unitsPerEm, bool longLoca, params byte[][] glyphs)
    {
        (byte[] glyf, byte[] loca) = Outlines(longLoca, glyphs);
        return Assemble(
            VersionTrueType,
            ("head", Head(unitsPerEm, (short)(longLoca ? 1 : 0))),
            ("maxp", Maxp((ushort)glyphs.Length)),
            ("loca", loca),
            ("glyf", glyf));
    }

    /// <summary>An sfnt of the given version over the given tables, offsets four-byte aligned.</summary>
    /// <param name="version">The <c>sfntVersion</c> word.</param>
    /// <param name="tables">The tables, in any order; the directory sorts them by tag.</param>
    /// <returns>The font file.</returns>
    internal static byte[] Assemble(uint version, params (string Tag, byte[] Bytes)[] tables)
    {
        (string Tag, byte[] Bytes)[] sorted = [.. tables.OrderBy(static table => table.Tag, StringComparer.Ordinal)];
        Writer file = new();
        file.UInt32(version);
        file.UInt16(sorted.Length);
        file.UInt16(0); // searchRange, entrySelector, rangeShift: unread here
        file.UInt16(0);
        file.UInt16(0);

        int offset = 12 + (16 * sorted.Length);
        foreach ((string tag, byte[] bytes) in sorted)
        {
            file.Bytes([(byte)tag[0], (byte)tag[1], (byte)tag[2], (byte)tag[3]]);
            file.UInt32(0); // checksum: unread here
            file.UInt32((uint)offset);
            file.UInt32((uint)bytes.Length);
            offset += Aligned(bytes.Length);
        }

        foreach ((_, byte[] bytes) in sorted)
        {
            file.Bytes(bytes);
            file.Pad(Aligned(bytes.Length) - bytes.Length);
        }

        return file.ToArray();
    }

    /// <summary>A 54-byte <c>head</c>: <c>unitsPerEm</c> at offset 18, <c>indexToLocFormat</c> at 50.</summary>
    /// <param name="unitsPerEm">The em.</param>
    /// <param name="indexToLocFormat">0 or 1 — or another value, for a test of the refusal.</param>
    /// <returns>The table.</returns>
    internal static byte[] Head(ushort unitsPerEm, short indexToLocFormat)
    {
        Writer head = new();
        head.UInt32(0x00010000);   // version
        head.UInt32(0);            // fontRevision
        head.UInt32(0);            // checksumAdjustment
        head.UInt32(0x5F0F3CF5);   // magicNumber
        head.UInt16(0);            // flags
        head.UInt16(unitsPerEm);   // unitsPerEm @ 18
        head.Pad(16);              // created, modified
        head.Pad(8);               // xMin, yMin, xMax, yMax
        head.UInt16(0);            // macStyle
        head.UInt16(8);            // lowestRecPPEM
        head.Int16(2);             // fontDirectionHint
        head.Int16(indexToLocFormat); // @ 50
        head.Int16(0);             // glyphDataFormat
        return head.ToArray();
    }

    /// <summary>A 32-byte version-1.0 <c>maxp</c>: <c>numGlyphs</c> at offset 4, the limits zero.</summary>
    /// <param name="glyphCount">The glyph count.</param>
    /// <returns>The table.</returns>
    internal static byte[] Maxp(ushort glyphCount)
    {
        Writer maxp = new();
        maxp.UInt32(0x00010000);
        maxp.UInt16(glyphCount);
        maxp.Pad(26);
        return maxp.ToArray();
    }

    /// <summary>A <c>glyf</c> table and the <c>loca</c> that indexes it, records four-byte aligned.</summary>
    /// <param name="longLoca">Whether to write 32-bit offsets or 16-bit half-offsets.</param>
    /// <param name="glyphs">One record per glyph id.</param>
    /// <returns>The two tables.</returns>
    internal static (byte[] Glyf, byte[] Loca) Outlines(bool longLoca, byte[][] glyphs)
    {
        Writer glyf = new();
        Writer loca = new();
        int cursor = 0;
        foreach (byte[] glyph in glyphs)
        {
            WriteOffset(loca, longLoca, cursor);
            glyf.Bytes(glyph);
            glyf.Pad(Aligned(glyph.Length) - glyph.Length);
            cursor += Aligned(glyph.Length);
        }

        WriteOffset(loca, longLoca, cursor);
        return (glyf.ToArray(), loca.ToArray());
    }

    /// <summary>
    /// A simple glyph in the long form: every coordinate a signed word, every flag its own byte.
    /// </summary>
    /// <param name="contours">The contours, each a list of points in the record's order.</param>
    /// <returns>The record.</returns>
    internal static byte[] Simple(params Point[][] contours) => Simple(contours, compact: false, instructions: []);

    /// <summary>
    /// The same glyph as <see cref="Simple(Point[][])"/>, spelled the way a real face spells it: a zero delta as
    /// "same as before", a delta that fits a byte as a byte with a sign bit, and runs of equal flags
    /// folded into a repeat count.
    /// </summary>
    /// <param name="contours">The contours.</param>
    /// <returns>The record.</returns>
    internal static byte[] Compact(params Point[][] contours) => Simple(contours, compact: true, instructions: []);

    /// <summary>A simple glyph carrying a hinting program, which the reader has to step over.</summary>
    /// <param name="instructions">The program's bytes.</param>
    /// <param name="contours">The contours.</param>
    /// <returns>The record.</returns>
    internal static byte[] Hinted(byte[] instructions, params Point[][] contours) => Simple(contours, compact: false, instructions);

    /// <summary>A composite glyph over the given components.</summary>
    /// <param name="components">The components, in record order.</param>
    /// <returns>The record.</returns>
    internal static byte[] Composite(params Component[] components)
    {
        Writer glyph = new();
        glyph.Int16(-1);   // numberOfContours < 0 — composite
        glyph.Pad(8);      // bounding box: unread here

        for (int index = 0; index < components.Length; index++)
        {
            Component component = components[index];
            int flags = 0;
            if (component.WordArguments)
            {
                flags |= 0x0001;
            }

            if (component.XyValues)
            {
                flags |= 0x0002;
            }

            flags |= component.Transform?.Length switch
            {
                null => 0,
                1 => 0x0008,
                2 => 0x0040,
                4 => 0x0080,
                _ => throw new ArgumentException("A transform is one, two or four F2Dot14 values.", nameof(components)),
            };

            if (index < components.Length - 1)
            {
                flags |= 0x0020;
            }

            if (component.ScaledOffset)
            {
                flags |= 0x0800;
            }

            if (component.UnscaledOffset)
            {
                flags |= 0x1000;
            }

            glyph.UInt16(flags);
            glyph.UInt16(component.Gid);
            if (component.WordArguments)
            {
                glyph.Int16(component.Arg1);
                glyph.Int16(component.Arg2);
            }
            else
            {
                // Signed bytes: a test that asks for an offset outside -128..127 without WordArguments
                // has mis-spelled its own record, and fails here rather than decoding to a surprise.
                glyph.Bytes([(byte)checked((sbyte)component.Arg1), (byte)checked((sbyte)component.Arg2)]);
            }

            foreach (double value in component.Transform ?? [])
            {
                glyph.Int16((int)Math.Round(value * 16384.0));
            }
        }

        return glyph.ToArray();
    }

    private static byte[] Simple(Point[][] contours, bool compact, byte[] instructions)
    {
        Point[] points = [.. contours.SelectMany(static contour => contour)];

        Writer glyph = new();
        glyph.Int16(contours.Length);
        glyph.Pad(8); // bounding box: unread here

        int end = -1;
        foreach (Point[] contour in contours)
        {
            end += contour.Length;
            glyph.UInt16(end);
        }

        glyph.UInt16(instructions.Length);
        glyph.Bytes(instructions);

        // One flag byte per point, then the x deltas, then the y deltas — the format's order.
        byte[] flags = new byte[points.Length];
        List<byte> xs = [];
        List<byte> ys = [];
        int previousX = 0, previousY = 0;
        for (int index = 0; index < points.Length; index++)
        {
            int dx = points[index].X - previousX;
            int dy = points[index].Y - previousY;
            previousX = points[index].X;
            previousY = points[index].Y;

            byte flag = points[index].On ? (byte)0x01 : (byte)0x00;
            flag |= Encode(dx, compact, shortBit: 0x02, sameOrPositiveBit: 0x10, xs);
            flag |= Encode(dy, compact, shortBit: 0x04, sameOrPositiveBit: 0x20, ys);
            flags[index] = flag;
        }

        if (compact)
        {
            for (int index = 0; index < flags.Length;)
            {
                int run = 1;
                while (index + run < flags.Length && flags[index + run] == flags[index] && run < 256)
                {
                    run++;
                }

                if (run > 1)
                {
                    glyph.Bytes([(byte)(flags[index] | 0x08), (byte)(run - 1)]);
                }
                else
                {
                    glyph.Bytes([flags[index]]);
                }

                index += run;
            }
        }
        else
        {
            glyph.Bytes(flags);
        }

        glyph.Bytes([.. xs]);
        glyph.Bytes([.. ys]);
        return glyph.ToArray();
    }

    /// <summary>Writes one delta and returns the flag bits that describe how it was written.</summary>
    private static byte Encode(int delta, bool compact, byte shortBit, byte sameOrPositiveBit, List<byte> into)
    {
        if (compact && delta == 0)
        {
            return sameOrPositiveBit;
        }

        if (compact && Math.Abs(delta) <= byte.MaxValue)
        {
            into.Add((byte)Math.Abs(delta));
            return delta > 0 ? (byte)(shortBit | sameOrPositiveBit) : shortBit;
        }

        Span<byte> word = stackalloc byte[2];
        BinaryPrimitives.WriteInt16BigEndian(word, checked((short)delta));
        into.Add(word[0]);
        into.Add(word[1]);
        return 0;
    }

    private static void WriteOffset(Writer loca, bool longLoca, int offset)
    {
        if (longLoca)
        {
            loca.UInt32((uint)offset);
        }
        else
        {
            loca.UInt16(offset / 2);
        }
    }

    private static int Aligned(int length) => (length + 3) & ~3;

    /// <summary>A big-endian byte writer.</summary>
    private sealed class Writer
    {
        private readonly List<byte> _bytes = [];

        internal void UInt32(uint value)
        {
            Span<byte> word = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(word, value);
            _bytes.AddRange(word);
        }

        internal void UInt16(int value)
        {
            Span<byte> word = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16BigEndian(word, checked((ushort)value));
            _bytes.AddRange(word);
        }

        internal void Int16(int value)
        {
            Span<byte> word = stackalloc byte[2];
            BinaryPrimitives.WriteInt16BigEndian(word, checked((short)value));
            _bytes.AddRange(word);
        }

        internal void Bytes(ReadOnlySpan<byte> bytes) => _bytes.AddRange(bytes);

        internal void Pad(int count)
        {
            for (int index = 0; index < count; index++)
            {
                _bytes.Add(0);
            }
        }

        internal byte[] ToArray() => [.. _bytes];
    }
}
