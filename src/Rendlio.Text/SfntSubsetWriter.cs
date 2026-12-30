using System.Buffers.Binary;
using System.Numerics;
using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §11.2–§11.4's table surgery: one font file and one retained gid set in, one smaller,
/// still-parsable font file out, byte-identical for the same inputs on every machine.
/// </summary>
/// <remarks>
/// <para>
/// <b>Hand-rolled, because there is nothing to call.</b> FS-00 §5's admitted licence set has no
/// subsetter in it, and FS-06 §11 states the contract in terms of specific tables, specific
/// retained <c>name</c> ids and a specific <c>post</c> version — a general subsetter would have to
/// be configured into exactly this shape and then trusted to stay in it across a version bump. The
/// determinism obligation is the other half: FS-07 §2's ADR-001 swap criterion 3 is "inability to
/// honour the FS-06 §11 subset/tag contract byte-exactly", measured by
/// <c>spec/fixtures/TXT/subset-determinism</c> on win-x64 and linux-x64 against the same pinned
/// digest.
/// </para>
/// <para>
/// <b>What is rebuilt and what is copied.</b> Rebuilt: <c>glyf</c> and <c>loca</c> (§11.3),
/// <c>cmap</c> (§11.4), <c>name</c> (§11.2's ids 1, 2 and 6), <c>post</c> (§11.2's version 3.0),
/// and <c>head</c> — only its <c>indexToLocFormat</c> and <c>checkSumAdjustment</c>. Copied
/// verbatim: <c>hhea</c>, <c>hmtx</c>, <c>maxp</c>, <c>OS/2</c>, and on a CFF-flavoured face the
/// <c>CFF&#160;</c> table itself. Copying is not laziness — §11.3 keeps original glyph ids, so
/// glyph <c>N</c> of the subset has to stay glyph <c>N</c> of the source, which means
/// <c>maxp.numGlyphs</c> may not shrink and <c>hmtx</c> may not be re-indexed. The advance of every
/// glyph the source had therefore survives, which is also what lets FS-07 build its <c>/W</c> array
/// from the same numbers FS-03 laid out with.
/// </para>
/// <para>
/// <b>What no glyph brings with it.</b> Its hinting program. §11.2's table set has no <c>fpgm</c>,
/// <c>prep</c> or <c>cvt&#160;</c> in it, and those three are what a glyph program is written
/// against; FS-06's scope table puts font hinting <b>Out</b> and FS-07 §11 renders text as
/// unhinted glyph outlines so that PNG geometry stays identical to the PDF outlines. The removal is in
/// <see cref="SfntGlyphSource.OutlineWithoutInstructions"/>, which states the whole reading.
/// </para>
/// <para>
/// <b>Determinism.</b> No clock, no environment, no hash-order iteration: the retained set arrives
/// ascending, glyphs are written in gid order, <c>cmap</c> segments in code-point order,
/// <c>name</c> records in the order the format requires with the source's own record order breaking
/// ties, and the table directory ascending by tag. Nothing is read that is not in the input bytes
/// (FS-00 §3 R4, RENDLIO001/002).
/// </para>
/// </remarks>
internal static class SfntSubsetWriter
{
    /// <summary><c>CFF&#160;</c> — the CFF outline table. Its fourth character is a space.</summary>
    internal const uint CffTag = ((uint)'C' << 24) | ((uint)'F' << 16) | ((uint)'F' << 8) | ' ';

    /// <summary>The <c>post</c> version FS-06 §11.2 asks the subset to carry: 3.0, no glyph names.</summary>
    internal const uint PostVersion3 = 0x0003_0000;

    /// <summary>The bytes a version 3.0 <c>post</c> table occupies — the header and nothing after it.</summary>
    internal const int PostVersion3Length = 32;

    /// <summary>The three <c>name</c> ids FS-06 §11.2 retains: family, subfamily, PostScript name.</summary>
    private static readonly int[] RetainedNameIds = [1, 2, 6];

    /// <summary>The magic FS-06's format subtracts the whole-file checksum from.</summary>
    private const uint ChecksumMagic = 0xB1B0_AFBA;

    /// <summary>Bytes in the offset table that precede the first directory record.</summary>
    private const int OffsetTableLength = 12;

    /// <summary>Bytes in one table directory record: tag, checksum, offset, length.</summary>
    private const int DirectoryRecordLength = 16;

    /// <summary>Offset of <c>checkSumAdjustment</c> within <c>head</c>.</summary>
    private const int HeadChecksumAdjustmentOffset = 8;

    /// <summary>The bytes of <c>head</c> the format defines. A shorter table cannot be patched.</summary>
    private const int HeadLength = 54;

    /// <summary>
    /// Bytes of <c>post</c> this writer carries over: <c>italicAngle</c>, <c>underlinePosition</c>,
    /// <c>underlineThickness</c> and <c>isFixedPitch</c>, which are the face's own metrics and are
    /// the four FS-06 §5 reads. The four <c>memType</c> fields after them describe the memory the
    /// <em>source</em> font needed and are written as zero, the format's "unknown".
    /// </summary>
    private const int PostCarriedLength = 12;

    /// <summary>Bytes of a <c>name</c> table header: version, count, storageOffset.</summary>
    private const int NameHeaderLength = 6;

    /// <summary>Bytes in one <c>NameRecord</c>.</summary>
    private const int NameRecordLength = 12;

    /// <summary>
    /// The first <c>languageID</c> that names a language-tag record rather than a platform
    /// language. Such records dangle once the version 1 tail is dropped, so they are not retained.
    /// </summary>
    private const int NameLanguageTagBase = 0x8000;

    /// <summary>Bytes of a format 4 <c>cmap</c> subtable header, up to the first array.</summary>
    private const int Format4HeaderLength = 14;

    /// <summary>Bytes of a format 12 <c>cmap</c> subtable header, up to the first group.</summary>
    private const int Format12HeaderLength = 16;

    /// <summary>Bytes in one format 12 sequential-map group.</summary>
    private const int Format12GroupLength = 12;

    /// <summary>Bytes of a <c>cmap</c> header before the first encoding record.</summary>
    private const int CmapHeaderLength = 4;

    /// <summary>Bytes in one <c>cmap</c> encoding record.</summary>
    private const int CmapEncodingRecordLength = 8;

    /// <summary>Windows platform id — the platform both emitted subtables are filed under.</summary>
    private const int WindowsPlatform = 3;

    /// <summary>Windows encoding 1 — BMP, the format 4 subtable's encoding.</summary>
    private const int WindowsBmpEncoding = 1;

    /// <summary>Windows encoding 10 — the full repertoire, the format 12 subtable's encoding.</summary>
    private const int WindowsFullEncoding = 10;

    /// <summary>The highest code point a format 4 subtable can describe.</summary>
    private const int BmpMaxCodePoint = 0xFFFF;

    /// <summary>
    /// Writes the subset of one font file over one retained gid set (FS-06 §11.2–§11.4).
    /// </summary>
    /// <param name="fontFile">The complete source font file, as <c>ResolvedFont.FontBytes</c> carries it.</param>
    /// <param name="retainedGids">
    /// FS-06 §11.5's retained gid set — the used gids plus gid 0 — ascending and without repeats.
    /// </param>
    /// <returns>The subset font file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="retainedGids"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="retainedGids"/> is empty, not ascending, or repeats a gid — FS-06 §11.1
    /// always retains gid 0, so an empty set is a caller defect rather than a font with no glyphs.
    /// </exception>
    /// <exception cref="SfntFormatException">
    /// The source cannot be read as an sfnt, carries neither outline flavour's tables, lacks a
    /// table FS-06 §11.2 retains, names a glyph it does not define, or carries a retained
    /// <c>glyf</c> record that ends inside its own contour, instruction or component fields.
    /// </exception>
    internal static byte[] Write(ReadOnlyMemory<byte> fontFile, IReadOnlyList<ushort> retainedGids)
    {
        ArgumentNullException.ThrowIfNull(retainedGids);
        if (retainedGids.Count == 0)
        {
            throw new ArgumentException(
                "FS-06 §11.1 retains gid 0 in every subset, so the retained set is never empty.",
                nameof(retainedGids));
        }

        for (int index = 1; index < retainedGids.Count; index++)
        {
            if (retainedGids[index] <= retainedGids[index - 1])
            {
                throw new ArgumentException(
                    $"The retained gid set is not ascending: gid {retainedGids[index]} follows "
                    + $"{retainedGids[index - 1]}. FS-06 §11.5 hashes it in ascending order, so the "
                    + "order is part of the contract rather than a convenience.",
                    nameof(retainedGids));
            }
        }

        var source = SfntFont.Read(fontFile);
        var metrics = SfntHorizontalMetrics.Read(source);
        ushort glyphCount = metrics.GlyphCount;

        if (retainedGids[^1] >= glyphCount)
        {
            throw new SfntFormatException(
                $"Glyph {retainedGids[^1]} is retained from a font whose maxp.numGlyphs is "
                + $"{glyphCount}.");
        }

        List<(uint Tag, byte[] Bytes)> tables = [];
        bool hasOutlines;

        if (SfntGlyphSource.TryRead(source, glyphCount, out SfntGlyphSource? glyphs))
        {
            hasOutlines = true;
            (byte[] glyf, byte[] loca) = WriteOutlines(glyphs, retainedGids);
            tables.Add((SfntGlyphSource.GlyfTag, glyf));
            tables.Add((SfntGlyphSource.LocaTag, loca));
        }
        else if (source.TryGetTable(CffTag, out SfntTable cff))
        {
            hasOutlines = false;

            // §11.3 for charstrings: every glyph keeps its id, and one the document does not draw
            // keeps an outline that draws nothing.
            tables.Add((CffTag, WriteCharstrings(cff, retainedGids)));
        }
        else
        {
            throw new SfntFormatException(
                "The font carries neither 'glyf'/'loca' nor 'CFF ', so it has no outlines to subset.");
        }

        tables.Add((SfntFont.HeadTag, WriteHead(source, hasOutlines)));
        tables.Add((SfntFont.HheaTag, Copy(source, SfntFont.HheaTag)));
        tables.Add((SfntFont.HmtxTag, Copy(source, SfntFont.HmtxTag)));
        tables.Add((SfntFont.MaxpTag, Copy(source, SfntFont.MaxpTag)));
        tables.Add((SfntFont.CmapTag, WriteCmap(source, retainedGids)));

        // FS-06 §11.2 lists these among the retained tables, and "retained" is about a table the
        // source has: a face carrying no 'name' or no 'OS/2' has nothing to retain, and writing one
        // would be inventing strings and metrics no table was read for. Every one of FS-06 §2's
        // twenty-six bundled faces carries both.
        if (source.TryGetTable(SfntFont.NameTag, out _))
        {
            tables.Add((SfntFont.NameTag, WriteName(source)));
        }

        if (source.TryGetTable(SfntFont.PostTag, out _))
        {
            tables.Add((SfntFont.PostTag, WritePost(source)));
        }

        if (source.TryGetTable(SfntFont.Os2Tag, out _))
        {
            tables.Add((SfntFont.Os2Tag, Copy(source, SfntFont.Os2Tag)));
        }

        return Assemble(source.Version, tables);
    }

    /// <summary>FS-06 §11.3 for an <c>.otf</c> face (<see cref="CffFontProgram.Subset"/>).</summary>
    /// <param name="cff">The source's table.</param>
    /// <param name="retainedGids">FS-06 §11.5's retained gid set.</param>
    /// <returns>The table bytes.</returns>
    private static byte[] WriteCharstrings(SfntTable cff, IReadOnlyList<ushort> retainedGids)
    {
        try
        {
            return CffFontProgram.Read(cff.Bytes, GlyphOutlineSource.Provenance).Subset([.. retainedGids]);
        }
        catch (InvalidOperationException malformed)
        {
            throw new SfntFormatException(malformed.Message);
        }
    }

    /// <summary>
    /// FS-06 §11.3: the retained glyphs' outlines, and an index in which every other glyph is empty
    /// at its original id.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The retained set is closed over composite components first
    /// (<see cref="SfntGlyphSource.Closure"/>) — a composite whose components were emptied keeps its
    /// id and draws nothing, which is not what "retained" means.
    /// </para>
    /// <para>
    /// Each retained record is written without its hinting program
    /// (<see cref="SfntGlyphSource.OutlineWithoutInstructions"/>): §11.2's table set has no
    /// <c>fpgm</c>, <c>prep</c> or <c>cvt&#160;</c>, so a program carried over would <c>CALL</c>
    /// into definitions the subset no longer has. FS-06's scope table puts font hinting <b>Out</b>
    /// and FS-07 §11 renders unhinted glyph outlines to keep PNG geometry identical to the PDF
    /// outlines, so the unhinted outline is the one both fronts are specified to draw. Contours,
    /// components and ids are untouched.
    /// </para>
    /// <para>
    /// Each outline is padded to a four-byte boundary. The glyph parser derives its own extent from
    /// <c>numberOfContours</c>, so trailing zeros are never read; what the padding buys is that
    /// every outline starts aligned, which the format's short <c>loca</c> requires and every
    /// rasterizer's 16-bit reads assume. The index is always written long, so the padding is not
    /// what makes the offsets expressible — one rule for the width means one answer for the bytes,
    /// where "short while it fits" would make the same font and the same glyphs produce two files.
    /// </para>
    /// </remarks>
    /// <param name="glyphs">The source's outline index.</param>
    /// <param name="retainedGids">FS-06 §11.5's retained gid set.</param>
    /// <returns>The <c>glyf</c> and <c>loca</c> tables.</returns>
    private static (byte[] Glyf, byte[] Loca) WriteOutlines(
        SfntGlyphSource glyphs,
        IReadOnlyList<ushort> retainedGids)
    {
        IReadOnlyList<ushort> closure = glyphs.Closure(retainedGids);
        HashSet<ushort> kept = [.. closure];

        int glyphCount = glyphs.GlyphCount;
        var glyf = new SfntWriter(OutlineCapacity(closure, glyphs));
        uint[] offsets = new uint[glyphCount + 1];

        for (int glyphId = 0; glyphId < glyphCount; glyphId++)
        {
            offsets[glyphId] = (uint)glyf.Length;
            if (!kept.Contains((ushort)glyphId))
            {
                continue;
            }

            ReadOnlyMemory<byte> outline = glyphs.OutlineWithoutInstructions((ushort)glyphId);
            glyf.Write(outline.Span);
            glyf.Pad(Aligned(outline.Length) - outline.Length);
        }

        offsets[glyphCount] = (uint)glyf.Length;

        var loca = new SfntWriter((glyphCount + 1) * sizeof(uint));
        foreach (uint offset in offsets)
        {
            loca.UInt32(offset);
        }

        return (glyf.ToArray(), loca.ToArray());
    }

    /// <summary>
    /// FS-06 §11.2's <c>head</c>: the source's, with the two fields the subset changes.
    /// </summary>
    /// <remarks>
    /// <c>indexToLocFormat</c> becomes 1 because <see cref="WriteOutlines"/> always writes a long
    /// index; <c>checkSumAdjustment</c> becomes 0 here and is patched once the whole file exists
    /// (<see cref="Assemble"/>), which is the order the format's own procedure states. Everything
    /// else — including <c>created</c> and <c>modified</c> — is the source's bytes, so nothing in
    /// this table comes from the clock (RENDLIO001).
    /// </remarks>
    /// <param name="source">The source font.</param>
    /// <param name="hasOutlines">Whether a <c>glyf</c>/<c>loca</c> pair was written.</param>
    /// <returns>The table bytes.</returns>
    private static byte[] WriteHead(SfntFont source, bool hasOutlines)
    {
        SfntTable head = source.GetTable(SfntFont.HeadTag);
        if (head.Length < HeadLength)
        {
            throw new SfntFormatException(
                $"The font's head table is {head.Length} bytes; the format defines {HeadLength}.");
        }

        byte[] bytes = head.Bytes.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(HeadChecksumAdjustmentOffset), 0);
        if (hasOutlines)
        {
            BinaryPrimitives.WriteInt16BigEndian(
                bytes.AsSpan(SfntGlyphSource.HeadIndexToLocFormatOffset),
                1);
        }

        return bytes;
    }

    /// <summary>
    /// FS-06 §11.4's <c>cmap</c>: every retained gid's original code points, in a format 4 subtable
    /// and — when any of them is above the BMP — a format 12 one beside it.
    /// </summary>
    /// <remarks>
    /// The format 12 subtable, when present, carries <em>every</em> mapping rather than only the
    /// supplementary ones. A reader that prefers format 12 (this front's own
    /// <see cref="SfntCharacterMap"/> does, and so does every shaping engine) would otherwise see a
    /// repertoire missing its BMP half, which is a narrower font than the one FS-06 §11.4 promises.
    /// </remarks>
    /// <param name="source">The source font.</param>
    /// <param name="retainedGids">FS-06 §11.5's retained gid set.</param>
    /// <returns>The table bytes.</returns>
    private static byte[] WriteCmap(SfntFont source, IReadOnlyList<ushort> retainedGids)
    {
        var characters = SfntCharacterMap.Read(source);
        IReadOnlyList<(int CodePoint, ushort GlyphId)> mappings =
            characters.Mappings(new HashSet<ushort>(retainedGids));

        var bmp = new List<(int CodePoint, ushort GlyphId)>(mappings.Count);
        bool needsFormat12 = false;
        foreach ((int codePoint, ushort glyphId) in mappings)
        {
            if (codePoint <= BmpMaxCodePoint)
            {
                bmp.Add((codePoint, glyphId));
            }
            else
            {
                needsFormat12 = true;
            }
        }

        byte[] format4 = WriteFormat4(bmp);
        byte[]? format12 = needsFormat12 ? WriteFormat12(mappings) : null;

        int subtableCount = format12 is null ? 1 : 2;
        int firstSubtable = CmapHeaderLength + (subtableCount * CmapEncodingRecordLength);

        var cmap = new SfntWriter(firstSubtable + format4.Length + (format12?.Length ?? 0));
        cmap.UInt16(0);
        cmap.UInt16(subtableCount);

        // Encoding records ascend by (platformID, encodingID) as the format requires; encoding 1
        // before encoding 10 is that order, not a coincidence of how the two were appended.
        cmap.UInt16(WindowsPlatform);
        cmap.UInt16(WindowsBmpEncoding);
        cmap.UInt32((uint)firstSubtable);
        if (format12 is not null)
        {
            cmap.UInt16(WindowsPlatform);
            cmap.UInt16(WindowsFullEncoding);
            cmap.UInt32((uint)(firstSubtable + format4.Length));
        }

        cmap.Write(format4);
        if (format12 is not null)
        {
            cmap.Write(format12);
        }

        return cmap.ToArray();
    }

    /// <summary>
    /// One format 4 subtable over ascending BMP mappings.
    /// </summary>
    /// <remarks>
    /// Segments are maximal runs of consecutive code points. A run whose glyph ids advance with its
    /// code points is written as an <c>idDelta</c> segment; any other run gets a slot in the glyph
    /// array, which is the only encoding that can describe it. The format requires the last segment
    /// to end at U+FFFF, so a terminator mapping U+FFFF to glyph 0 is appended unless a real run
    /// already ends there.
    /// </remarks>
    /// <param name="mappings">Ascending BMP <c>(code point, glyph id)</c> pairs.</param>
    /// <returns>The subtable bytes.</returns>
    private static byte[] WriteFormat4(List<(int CodePoint, ushort GlyphId)> mappings)
    {
        var starts = new List<int>();
        var ends = new List<int>();
        var deltas = new List<int>();
        var glyphSlots = new List<int?>();
        var glyphArray = new List<ushort>();

        int index = 0;
        while (index < mappings.Count)
        {
            int runEnd = index;
            while (runEnd + 1 < mappings.Count
                && mappings[runEnd + 1].CodePoint == mappings[runEnd].CodePoint + 1)
            {
                runEnd++;
            }

            int start = mappings[index].CodePoint;
            int end = mappings[runEnd].CodePoint;

            // The delta arithmetic is modulo 65536 by the format's own definition, so the run is
            // expressible as one delta exactly when every pair shares that residue.
            int delta = (mappings[index].GlyphId - start) & 0xFFFF;
            bool arithmetic = true;
            for (int step = index; step <= runEnd; step++)
            {
                if (((mappings[step].GlyphId - mappings[step].CodePoint) & 0xFFFF) != delta)
                {
                    arithmetic = false;
                    break;
                }
            }

            starts.Add(start);
            ends.Add(end);
            if (arithmetic)
            {
                deltas.Add(delta);
                glyphSlots.Add(null);
            }
            else
            {
                deltas.Add(0);
                glyphSlots.Add(glyphArray.Count);
                for (int step = index; step <= runEnd; step++)
                {
                    glyphArray.Add(mappings[step].GlyphId);
                }
            }

            index = runEnd + 1;
        }

        if (ends.Count == 0 || ends[^1] != BmpMaxCodePoint)
        {
            starts.Add(BmpMaxCodePoint);
            ends.Add(BmpMaxCodePoint);
            deltas.Add(1);
            glyphSlots.Add(null);
        }

        int segmentCount = ends.Count;
        int idRangeOffsets = Format4HeaderLength + (6 * segmentCount) + 2;
        int glyphArrayStart = idRangeOffsets + (2 * segmentCount);
        int length = glyphArrayStart + (2 * glyphArray.Count);
        if (length > ushort.MaxValue)
        {
            // Format 4 declares its own length in a 16-bit field, so a subset whose retained
            // mappings need more than 64 KiB of segments cannot be described by it at all. FS-06
            // §11.2 makes format 4 mandatory, so this is a refusal rather than a silent switch to
            // format 12 alone. Nothing in FS-06 §2's bundled set comes near it: the widest of the
            // eight has 149 segments against the roughly 8190 this ceiling admits.
            throw new SfntFormatException(
                $"The retained mappings need a {length}-byte format 4 cmap subtable, which does not "
                + "fit the format's 16-bit length field.");
        }

        var subtable = new SfntWriter(length);
        subtable.UInt16(4);
        subtable.UInt16(length);
        subtable.UInt16(0);
        subtable.UInt16(segmentCount * 2);

        // searchRange / entrySelector / rangeShift are the format's binary-search aids. Nothing in
        // this project reads them, and a validator that does would reject a font that guessed.
        int entrySelector = HighestPowerOfTwoExponent(segmentCount);
        int searchRange = 2 << entrySelector;
        subtable.UInt16(searchRange);
        subtable.UInt16(entrySelector);
        subtable.UInt16((segmentCount * 2) - searchRange);

        foreach (int end in ends)
        {
            subtable.UInt16(end);
        }

        subtable.UInt16(0);
        foreach (int start in starts)
        {
            subtable.UInt16(start);
        }

        foreach (int delta in deltas)
        {
            subtable.UInt16(delta);
        }

        for (int segment = 0; segment < segmentCount; segment++)
        {
            int? slot = glyphSlots[segment];
            if (slot is null)
            {
                subtable.UInt16(0);
                continue;
            }

            // The one offset in the format measured from where it was read rather than from the
            // start of anything, so its own slot is the origin.
            int distance = glyphArrayStart + (2 * slot.Value) - (idRangeOffsets + (2 * segment));
            if (distance > ushort.MaxValue)
            {
                throw new SfntFormatException(
                    $"A format 4 cmap segment needs an idRangeOffset of {distance}, which does not "
                    + "fit the format's 16-bit field.");
            }

            subtable.UInt16(distance);
        }

        foreach (ushort glyphId in glyphArray)
        {
            subtable.UInt16(glyphId);
        }

        return subtable.ToArray();
    }

    /// <summary>
    /// One format 12 subtable over ascending mappings, BMP and supplementary alike.
    /// </summary>
    /// <param name="mappings">Ascending <c>(code point, glyph id)</c> pairs.</param>
    /// <returns>The subtable bytes.</returns>
    private static byte[] WriteFormat12(IReadOnlyList<(int CodePoint, ushort GlyphId)> mappings)
    {
        var groups = new List<(int First, int Last, ushort StartGlyph)>();
        int index = 0;
        while (index < mappings.Count)
        {
            int runEnd = index;
            while (runEnd + 1 < mappings.Count
                && mappings[runEnd + 1].CodePoint == mappings[runEnd].CodePoint + 1
                && mappings[runEnd + 1].GlyphId == mappings[runEnd].GlyphId + 1)
            {
                runEnd++;
            }

            groups.Add((mappings[index].CodePoint, mappings[runEnd].CodePoint, mappings[index].GlyphId));
            index = runEnd + 1;
        }

        int length = Format12HeaderLength + (groups.Count * Format12GroupLength);
        var subtable = new SfntWriter(length);
        subtable.UInt16(12);
        subtable.UInt16(0);
        subtable.UInt32((uint)length);
        subtable.UInt32(0);
        subtable.UInt32((uint)groups.Count);
        foreach ((int first, int last, ushort startGlyph) in groups)
        {
            subtable.UInt32((uint)first);
            subtable.UInt32((uint)last);
            subtable.UInt32(startGlyph);
        }

        return subtable.ToArray();
    }

    /// <summary>
    /// FS-06 §11.2's <c>name</c>: the source's records of ids 1, 2 and 6, and nothing else.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Written at version 0. Version 1's tail is a language-tag array that the retained records
    /// would be the only readers of, so a record naming a language tag
    /// (<c>languageID</c> ≥ 0x8000) is dropped rather than left pointing at an array that is no
    /// longer there. The vendored faces declare every record under platform 3, encoding 1,
    /// language 1033, so none of them loses anything this way.
    /// </para>
    /// <para>
    /// String bytes are carried over untouched: the encoding a record's bytes are in is implied by
    /// its platform and encoding ids, both of which are carried with them, so re-encoding would
    /// change the string without changing what claims to describe it. Records are ordered as the
    /// format requires — by platform, encoding, language then name id — with the source's own
    /// record order breaking any tie, so a font declaring one id twice produces the same table on
    /// every run.
    /// </para>
    /// </remarks>
    /// <param name="source">The source font.</param>
    /// <returns>The table bytes.</returns>
    private static byte[] WriteName(SfntFont source)
    {
        SfntTable name = source.GetTable(SfntFont.NameTag);
        int recordCount = name.ReadUInt16(2);
        int storage = name.ReadUInt16(4);

        var kept = new List<(int Platform, int Encoding, int Language, int NameId, int Order, byte[] Text)>();
        for (int index = 0; index < recordCount; index++)
        {
            int record = NameHeaderLength + (index * NameRecordLength);
            int nameId = name.ReadUInt16(record + 6);
            if (Array.IndexOf(RetainedNameIds, nameId) < 0)
            {
                continue;
            }

            int language = name.ReadUInt16(record + 4);
            if (language >= NameLanguageTagBase)
            {
                continue;
            }

            int textLength = name.ReadUInt16(record + 8);
            int textOffset = name.ReadUInt16(record + 10);
            kept.Add((
                name.ReadUInt16(record),
                name.ReadUInt16(record + 2),
                language,
                nameId,
                index,
                name.ReadBytes(storage + textOffset, textLength).ToArray()));
        }

        kept.Sort(static (left, right) =>
        {
            int comparison = left.Platform.CompareTo(right.Platform);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = left.Encoding.CompareTo(right.Encoding);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = left.Language.CompareTo(right.Language);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = left.NameId.CompareTo(right.NameId);
            return comparison != 0 ? comparison : left.Order.CompareTo(right.Order);
        });

        int storageOffset = NameHeaderLength + (kept.Count * NameRecordLength);
        var table = new SfntWriter(storageOffset + kept.Sum(static entry => entry.Text.Length));
        table.UInt16(0);
        table.UInt16(kept.Count);
        table.UInt16(storageOffset);

        int cursor = 0;
        foreach ((int platform, int encoding, int language, int nameId, _, byte[] text) in kept)
        {
            table.UInt16(platform);
            table.UInt16(encoding);
            table.UInt16(language);
            table.UInt16(nameId);
            table.UInt16(text.Length);
            table.UInt16(cursor);
            cursor += text.Length;
        }

        foreach ((_, _, _, _, _, byte[] text) in kept)
        {
            table.Write(text);
        }

        return table.ToArray();
    }

    /// <summary>
    /// FS-06 §11.2's <c>post</c>: version 3.0, carrying the source's own four metric fields.
    /// </summary>
    /// <remarks>
    /// Version 3.0 is the version that declares no glyph names, which is what a subset keeping
    /// original glyph ids wants: the names would describe glyphs by a spelling nothing in the
    /// pipeline reads, and FS-07 addresses glyphs by id. The four fields that survive are the ones
    /// FS-06 §5 measures underline geometry from, so a consumer of the subset reads the same
    /// numbers the layout was computed with.
    /// </remarks>
    /// <param name="source">The source font.</param>
    /// <returns>The table bytes.</returns>
    private static byte[] WritePost(SfntFont source)
    {
        SfntTable post = source.GetTable(SfntFont.PostTag);
        var table = new SfntWriter(PostVersion3Length);
        table.UInt32(PostVersion3);
        table.Write(post.ReadBytes(sizeof(uint), PostCarriedLength));
        table.Pad(PostVersion3Length - sizeof(uint) - PostCarriedLength);
        return table.ToArray();
    }

    /// <summary>One source table, copied whole.</summary>
    /// <param name="source">The source font.</param>
    /// <param name="tag">The table's tag.</param>
    /// <returns>The table bytes.</returns>
    /// <exception cref="SfntFormatException">The font declares no table of that tag.</exception>
    private static byte[] Copy(SfntFont source, uint tag) => source.GetTable(tag).Bytes.ToArray();

    /// <summary>
    /// Writes the offset table, the directory and the tables, and patches
    /// <c>head.checkSumAdjustment</c>.
    /// </summary>
    /// <remarks>
    /// The format's own five-step procedure, in order: the field is zero while every table's
    /// checksum is computed and entered in the directory, then the whole file is summed, then
    /// 0xB1B0AFBA minus that sum is stored in the field. The directory's <c>head</c> checksum is
    /// deliberately <em>not</em> recomputed afterwards — it is the checksum of the table with the
    /// field zeroed, which is what the procedure says it is.
    /// </remarks>
    /// <param name="version">The source's <c>sfntVersion</c> word.</param>
    /// <param name="tables">The tables, in any order.</param>
    /// <returns>The font file.</returns>
    private static byte[] Assemble(uint version, List<(uint Tag, byte[] Bytes)> tables)
    {
        // Ascending by tag, which the format requires of the directory and which SfntFont's own
        // "first record carrying the tag wins" rule makes load-bearing for the reader.
        tables.Sort(static (left, right) => left.Tag.CompareTo(right.Tag));

        int directoryEnd = OffsetTableLength + (tables.Count * DirectoryRecordLength);
        int total = directoryEnd;
        foreach ((_, byte[] bytes) in tables)
        {
            total += Aligned(bytes.Length);
        }

        var file = new SfntWriter(total);
        file.UInt32(version);
        file.UInt16(tables.Count);
        int entrySelector = HighestPowerOfTwoExponent(tables.Count);
        file.UInt16(16 << entrySelector);
        file.UInt16(entrySelector);
        file.UInt16((tables.Count * DirectoryRecordLength) - (16 << entrySelector));

        int cursor = directoryEnd;
        int headOffset = -1;
        foreach ((uint tag, byte[] bytes) in tables)
        {
            file.UInt32(tag);
            file.UInt32(Checksum(bytes));
            file.UInt32((uint)cursor);
            file.UInt32((uint)bytes.Length);
            if (tag == SfntFont.HeadTag)
            {
                headOffset = cursor;
            }

            cursor += Aligned(bytes.Length);
        }

        foreach ((_, byte[] bytes) in tables)
        {
            file.Write(bytes);
            file.Pad(Aligned(bytes.Length) - bytes.Length);
        }

        byte[] font = file.ToArray();
        if (headOffset >= 0)
        {
            BinaryPrimitives.WriteUInt32BigEndian(
                font.AsSpan(headOffset + HeadChecksumAdjustmentOffset),
                unchecked(ChecksumMagic - Checksum(font)));
        }

        return font;
    }

    /// <summary>
    /// The format's checksum: the sum of the bytes read as big-endian 32-bit words, with the tail
    /// zero-padded to a word.
    /// </summary>
    /// <param name="bytes">The bytes to sum.</param>
    /// <returns>The checksum.</returns>
    private static uint Checksum(ReadOnlySpan<byte> bytes)
    {
        uint sum = 0;
        int index = 0;
        for (; index + sizeof(uint) <= bytes.Length; index += sizeof(uint))
        {
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(bytes[index..]));
        }

        if (index < bytes.Length)
        {
            Span<byte> tail = stackalloc byte[sizeof(uint)];
            bytes[index..].CopyTo(tail);
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(tail));
        }

        return sum;
    }

    /// <summary>The next multiple of four at or above a length.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The aligned length.</returns>
    private static int Aligned(int length) => (length + 3) & ~3;

    /// <summary>
    /// <c>floor(log2(count))</c>, or 0 for a count of zero — the exponent the offset table's and
    /// format 4's binary-search aids are derived from.
    /// </summary>
    /// <param name="count">The count.</param>
    /// <returns>The exponent.</returns>
    private static int HighestPowerOfTwoExponent(int count) =>
        count <= 0 ? 0 : BitOperations.Log2((uint)count);

    /// <summary>A starting capacity for the rebuilt <c>glyf</c>: what the retained outlines occupy.</summary>
    /// <remarks>
    /// Measured on the source's records, so it is an upper bound rather than the exact length —
    /// <see cref="WriteOutlines"/> writes each one without its hinting program
    /// (<see cref="SfntGlyphSource.OutlineWithoutInstructions"/>). A capacity that over-reserves
    /// costs one allocation's slack; one that under-reserved would cost a copy, and neither is
    /// visible in the bytes.
    /// </remarks>
    /// <param name="closure">The retained closure.</param>
    /// <param name="glyphs">The source's outline index.</param>
    /// <returns>The capacity.</returns>
    private static int OutlineCapacity(IReadOnlyList<ushort> closure, SfntGlyphSource glyphs)
    {
        int total = 0;
        foreach (ushort glyphId in closure)
        {
            total += Aligned(glyphs.Outline(glyphId).Length);
        }

        return total;
    }

    /// <summary>
    /// A grow-only big-endian byte writer. Every multi-byte field of an sfnt is big-endian, so the
    /// primitives are named for the field widths the format uses rather than for their CLR types.
    /// </summary>
    private sealed class SfntWriter(int capacity)
    {
        private readonly List<byte> _bytes = new(Math.Max(capacity, 0));

        /// <summary>How many bytes have been written.</summary>
        internal int Length => _bytes.Count;

        /// <summary>Writes a big-endian <c>uint16</c>. Values are masked to sixteen bits.</summary>
        /// <param name="value">The value.</param>
        internal void UInt16(int value)
        {
            _bytes.Add((byte)((value >> 8) & 0xFF));
            _bytes.Add((byte)(value & 0xFF));
        }

        /// <summary>Writes a big-endian <c>uint32</c>.</summary>
        /// <param name="value">The value.</param>
        internal void UInt32(uint value)
        {
            _bytes.Add((byte)(value >> 24));
            _bytes.Add((byte)((value >> 16) & 0xFF));
            _bytes.Add((byte)((value >> 8) & 0xFF));
            _bytes.Add((byte)(value & 0xFF));
        }

        /// <summary>Writes bytes verbatim.</summary>
        /// <param name="bytes">The bytes.</param>
        internal void Write(ReadOnlySpan<byte> bytes)
        {
            foreach (byte value in bytes)
            {
                _bytes.Add(value);
            }
        }

        /// <summary>Writes zero bytes.</summary>
        /// <param name="count">How many.</param>
        internal void Pad(int count)
        {
            for (int index = 0; index < count; index++)
            {
                _bytes.Add(0);
            }
        }

        /// <summary>The bytes written so far.</summary>
        /// <returns>A fresh array.</returns>
        internal byte[] ToArray() => [.. _bytes];
    }
}
