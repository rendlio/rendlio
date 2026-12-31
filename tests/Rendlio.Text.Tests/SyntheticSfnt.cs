using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Rendlio.Text.Tests;

/// <summary>
/// Builds sfnt font files byte by byte, so the reader's contract can be pinned on faces the
/// vendored set does not contain.
/// </summary>
/// <remarks>
/// <para>
/// The twenty-six bundled faces (FS-06 §2) are the ground truth for what the reader must get
/// <i>right</i> — they are real fonts, and <c>BundledFontProvenanceTests</c> already holds their
/// tables to their manifest. What they cannot be is wrong: all twenty-six are TrueType 1.0, carry a
/// format 4 Windows BMP <c>cmap</c> and no format 12 one, and map every digit. Two of the paths
/// FS-06 §4 depends on — format 12 coverage and every malformed-table refusal — are therefore
/// unreachable from them.
/// </para>
/// <para>
/// <b>The trailing-advance run used to be a third, and ADR-018 took it off the list.</b> Carlito and
/// Caladea set <c>numberOfHMetrics</c> equal to <c>numGlyphs</c>, so until the bundle widened no
/// glyph of any bundled face could fall in the run; six of ADR-018's faces do — Liberation Mono's
/// Italic pair and all four Gelasio, named in <c>SfntFontTests.WithTrailingAdvanceRun</c>. The
/// written face is still what the run's *assertions* need, because its advances are numbers a test
/// can name and the bundled six end on glyphs no shaped run reaches, but it is no longer the only
/// thing that can reach the path at all.
/// </para>
/// <para>
/// So the tables here are written rather than found. Every field the reader looks at is a parameter;
/// the ones it ignores (checksums, the <c>head</c> dates, the format 4 binary-search hints) are
/// written to their correct values anyway, so that a sibling child which starts reading them finds
/// a font rather than a fixture.
/// </para>
/// </remarks>
internal static class SyntheticSfnt
{
    /// <summary><c>sfntVersion</c> 1.0 — TrueType outlines.</summary>
    internal const uint TrueTypeVersion = 0x0001_0000;

    /// <summary><c>sfntVersion</c> <c>'OTTO'</c> — CFF outlines.</summary>
    internal const uint OpenTypeCffVersion = 0x4F54_544F;

    /// <summary><c>sfntVersion</c> <c>'ttcf'</c> — the header of several fonts in one file (FS-06 §1).</summary>
    internal const uint CollectionVersion = 0x7474_6366;

    /// <summary>Bytes of offset table before the first directory record.</summary>
    internal const int OffsetTableLength = 12;

    /// <summary>Bytes in one table directory record.</summary>
    internal const int DirectoryRecordLength = 16;

    /// <summary>Bytes of <c>name</c> header before the first record.</summary>
    internal const int NameHeaderLength = 6;

    /// <summary>Bytes in one <c>NameRecord</c>.</summary>
    internal const int NameRecordLength = 12;

    /// <summary>Windows platform id — the <c>cmap</c> subtable font tools maintain.</summary>
    internal const int WindowsPlatform = 3;

    /// <summary>Unicode platform id.</summary>
    internal const int UnicodePlatform = 0;

    /// <summary>Macintosh platform id, whose subtables are byte encodings and are never read.</summary>
    internal const int MacintoshPlatform = 1;

    /// <summary>Windows encoding 1 — BMP (UCS-2).</summary>
    internal const int WindowsBmpEncoding = 1;

    /// <summary>Windows encoding 10 — the full repertoire (UCS-4).</summary>
    internal const int WindowsFullEncoding = 10;

    /// <summary>Windows encoding 0 — Symbol, which maps the U+F000 private-use block.</summary>
    internal const int WindowsSymbolEncoding = 0;

    /// <summary>The <c>hhea.ascender</c> the one-argument <see cref="Hhea(ushort)"/> writes.</summary>
    internal const int DefaultAscender = 800;

    /// <summary>The <c>hhea.descender</c> the one-argument <see cref="Hhea(ushort)"/> writes.</summary>
    internal const int DefaultDescender = -200;

    /// <summary>
    /// The last <c>OS/2</c> version that predates <c>sxHeight</c> and <c>sCapHeight</c>: version 1,
    /// whose table is 86 bytes and stops after the two code-page ranges.
    /// </summary>
    internal const int Os2VersionWithoutHeights = 1;

    /// <summary>
    /// The <c>OS/2</c> version the vendored faces carry and the first that declares the two heights:
    /// version 2 onwards, whose table is 96 bytes.
    /// </summary>
    internal const int Os2VersionWithHeights = 4;

    /// <summary>
    /// A complete, valid font: <c>head</c>, <c>maxp</c>, <c>hhea</c>, <c>hmtx</c>, <c>cmap</c>, in
    /// the tag order the format asks for.
    /// </summary>
    /// <param name="unitsPerEm">The em square in design units.</param>
    /// <param name="glyphCount"><c>maxp.numGlyphs</c>.</param>
    /// <param name="advances">
    /// The <c>hmtx</c> advances, which also fix <c>hhea.numberOfHMetrics</c>. Any glyph at or above
    /// their count takes the last one, which is the trailing-advance run.
    /// </param>
    /// <param name="cmap">The <c>cmap</c> table, from <see cref="Cmap"/>.</param>
    /// <returns>The font file.</returns>
    internal static byte[] Font(ushort unitsPerEm, ushort glyphCount, ushort[] advances, byte[] cmap) =>
        Assemble(
            TrueTypeVersion,
            ("cmap", cmap),
            ("head", Head(unitsPerEm)),
            ("hhea", Hhea((ushort)advances.Length)),
            ("hmtx", Hmtx(advances)),
            ("maxp", Maxp(glyphCount)));

    /// <summary>
    /// Assembles an offset table and directory over the given tables, in the order given.
    /// </summary>
    /// <remarks>
    /// The order is not sorted for you: the format requires the directory to be ascending by tag and
    /// to hold each tag once, and a test that wants a font breaking either has to be able to write
    /// one. Tables are padded to a four-byte boundary, as the format requires; the per-table
    /// checksums are written as zero, which no reader in this project looks at.
    /// </remarks>
    /// <param name="version">The <c>sfntVersion</c> word.</param>
    /// <param name="tables">The four-character tags and their table bytes.</param>
    /// <returns>The font file.</returns>
    internal static byte[] Assemble(uint version, params (string Tag, byte[] Bytes)[] tables)
    {
        int directoryEnd = OffsetTableLength + (tables.Length * DirectoryRecordLength);

        Writer directory = new();
        directory.UInt32(version);
        directory.UInt16(tables.Length);
        int entrySelector = tables.Length == 0 ? 0 : BitOperations.Log2((uint)tables.Length);
        directory.UInt16(16 << entrySelector);
        directory.UInt16(entrySelector);
        directory.UInt16((tables.Length * DirectoryRecordLength) - (16 << entrySelector));

        int cursor = directoryEnd;
        foreach ((string tag, byte[] bytes) in tables)
        {
            directory.Tag(tag);
            directory.UInt32(0);
            directory.UInt32((uint)cursor);
            directory.UInt32((uint)bytes.Length);
            cursor += Aligned(bytes.Length);
        }

        Writer font = new();
        font.Bytes(directory.ToArray());
        foreach ((_, byte[] bytes) in tables)
        {
            font.Bytes(bytes);
            font.Pad(Aligned(bytes.Length) - bytes.Length);
        }

        return font.ToArray();
    }

    /// <summary>
    /// A font collection of complete font files: a header, a directory for each font, and every table once,
    /// however many of the fonts have it. That is what a collection is for, and what a reader that took one
    /// font for the rest of the file would trip over.
    /// </summary>
    /// <param name="fonts">The font files, as <see cref="Assemble"/> writes them.</param>
    /// <returns>The <c>.ttc</c> file.</returns>
    internal static byte[] Collection(params byte[][] fonts)
    {
        int headers = OffsetTableLength + (fonts.Length * sizeof(uint));
        int directories = fonts.Sum(DirectoryLength);

        Writer header = new();
        header.UInt32(CollectionVersion);
        header.UInt32(0x0001_0000);
        header.UInt32((uint)fonts.Length);
        Writer written = new();
        Writer tables = new();
        Dictionary<string, int> at = new(StringComparer.Ordinal);
        int next = headers + directories;
        int start = headers;
        foreach (byte[] font in fonts)
        {
            header.UInt32((uint)start);
            byte[] directory = font[..DirectoryLength(font)];
            for (int record = OffsetTableLength; record < directory.Length; record += DirectoryRecordLength)
            {
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
                int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
                byte[] table = font[offset..(offset + length)];
                if (!at.TryGetValue(Convert.ToHexString(table), out int place))
                {
                    place = next;
                    at.Add(Convert.ToHexString(table), place);
                    tables.Bytes(table);
                    tables.Pad(Aligned(length) - length);
                    next += Aligned(length);
                }

                BinaryPrimitives.WriteUInt32BigEndian(directory.AsSpan(record + 8), (uint)place);
            }

            written.Bytes(directory);
            start += directory.Length;
        }

        return [.. header.ToArray(), .. written.ToArray(), .. tables.ToArray()];

        static int DirectoryLength(byte[] font) =>
            OffsetTableLength + (BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4)) * DirectoryRecordLength);
    }

    /// <summary>A 54-byte <c>head</c> table with <c>macStyle</c> zero.</summary>
    /// <param name="unitsPerEm">The em square, at offset 18.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Head(ushort unitsPerEm) => Head(unitsPerEm, macStyle: 0);

    /// <summary>A 54-byte <c>head</c> table.</summary>
    /// <param name="unitsPerEm">The em square, at offset 18.</param>
    /// <param name="macStyle">
    /// <c>macStyle</c>, at offset 44 — bit 0 Bold, bit 1 Italic. FS-06 §1's style match reads it
    /// when the font carries no <c>OS/2</c> table to read <c>fsSelection</c> from.
    /// </param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Head(ushort unitsPerEm, int macStyle)
    {
        Writer head = new();
        head.UInt32(0x0001_0000);       // version 1.0
        head.UInt32(0x0001_0000);       // fontRevision
        head.UInt32(0);                 // checkSumAdjustment
        head.UInt32(0x5F0F_3CF5);       // magicNumber
        head.UInt16(0);                 // flags
        head.UInt16(unitsPerEm);
        head.UInt32(0);                 // created, high
        head.UInt32(0);                 // created, low
        head.UInt32(0);                 // modified, high
        head.UInt32(0);                 // modified, low
        head.Int16(0);                  // xMin
        head.Int16(0);                  // yMin
        head.Int16(unitsPerEm);         // xMax
        head.Int16(unitsPerEm);         // yMax
        head.UInt16(macStyle);
        head.UInt16(8);                 // lowestRecPPEM
        head.Int16(2);                  // fontDirectionHint
        head.Int16(0);                  // indexToLocFormat
        head.Int16(0);                  // glyphDataFormat
        return head.ToArray();
    }

    /// <summary>A 32-byte version 1.0 <c>maxp</c> table.</summary>
    /// <param name="glyphCount"><c>numGlyphs</c>, at offset 4.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Maxp(ushort glyphCount)
    {
        Writer maxp = new();
        maxp.UInt32(0x0001_0000);       // version 1.0
        maxp.UInt16(glyphCount);
        maxp.Pad(26);                   // the thirteen instruction/composite limits, all zero
        return maxp.ToArray();
    }

    /// <summary>
    /// A 36-byte <c>hhea</c> table with FS-06 §5's three vertical fields at their conventional
    /// values — ascender 800, descender −200, lineGap 0.
    /// </summary>
    /// <param name="horizontalMetricCount"><c>numberOfHMetrics</c>, its last field at offset 34.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Hhea(ushort horizontalMetricCount) =>
        Hhea(horizontalMetricCount, DefaultAscender, DefaultDescender, 0);

    /// <summary>
    /// A 36-byte <c>hhea</c> table stating FS-06 §5's three vertical fields.
    /// </summary>
    /// <remarks>
    /// The three are parameters because FS-06 §5's precedence turns on their <em>signs</em>, and no
    /// bundled face can take the other branch: all twenty-six state a positive ascender and a negative
    /// descender, so rule 2's <c>OS/2</c> fallback is only reachable from a font written here.
    /// </remarks>
    /// <param name="horizontalMetricCount"><c>numberOfHMetrics</c>, its last field at offset 34.</param>
    /// <param name="ascender"><c>ascender</c>, at offset 4.</param>
    /// <param name="descender"><c>descender</c>, at offset 6 — negative in a sane font.</param>
    /// <param name="lineGap"><c>lineGap</c>, at offset 8.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Hhea(ushort horizontalMetricCount, int ascender, int descender, int lineGap)
    {
        Writer hhea = new();
        hhea.UInt32(0x0001_0000);       // version 1.0
        hhea.Int16(ascender);
        hhea.Int16(descender);
        hhea.Int16(lineGap);
        hhea.UInt16(1000);              // advanceWidthMax
        hhea.Int16(0);                  // minLeftSideBearing
        hhea.Int16(0);                  // minRightSideBearing
        hhea.Int16(1000);               // xMaxExtent
        hhea.Int16(1);                  // caretSlopeRise
        hhea.Int16(0);                  // caretSlopeRun
        hhea.Int16(0);                  // caretOffset
        hhea.Pad(8);                    // four reserved words
        hhea.Int16(0);                  // metricDataFormat
        hhea.UInt16(horizontalMetricCount);
        return hhea.ToArray();
    }

    /// <summary>
    /// An <c>OS/2</c> table carrying the five fields FS-06 §5 reads from it, at the version given.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Length follows the version, as the format requires: 86 bytes through version 1, and 96 from
    /// version 2, where <c>sxHeight</c> and <c>sCapHeight</c> were added. A caller asking for
    /// version 1 therefore gets a table that <em>cannot</em> hold the two heights, which is the
    /// shape FS-06 §5's zero-fallback has to survive — and passing heights with that version is
    /// refused rather than silently dropped, so a test cannot state an expectation the bytes do not
    /// carry.
    /// </para>
    /// <para>
    /// Every other field is written to an unremarkable value. <c>sTypoAscender</c>,
    /// <c>sTypoDescender</c> and <c>sTypoLineGap</c> in particular are written to values that
    /// disagree with both the <c>hhea</c> and the <c>usWin</c> pairs, because FS-06 §5's precedence
    /// names neither of them: a reader that reached for the typographic trio would produce a
    /// different number here rather than the same one by luck.
    /// </para>
    /// </remarks>
    /// <param name="version">The <c>version</c> field, and the table length it implies.</param>
    /// <param name="windowsAscent"><c>usWinAscent</c>, at offset 74.</param>
    /// <param name="windowsDescent"><c>usWinDescent</c>, at offset 76.</param>
    /// <param name="strikeoutSize"><c>yStrikeoutSize</c>, at offset 26.</param>
    /// <param name="strikeoutPosition"><c>yStrikeoutPosition</c>, at offset 28.</param>
    /// <param name="xHeight"><c>sxHeight</c>, at offset 86. Version 2 or above only.</param>
    /// <param name="capHeight"><c>sCapHeight</c>, at offset 88. Version 2 or above only.</param>
    /// <param name="selection"><c>fsSelection</c>, at offset 62: REGULAR where not given.</param>
    /// <param name="typographic">The three typographic numbers, at offsets 68, 70 and 72.</param>
    /// <param name="codePages"><c>ulCodePageRange1</c>, at offset 78. Version 1 or above only.</param>
    /// <returns>The table bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A non-zero height was asked for at a version whose table has no field to put it in.
    /// </exception>
    internal static byte[] Os2(
        int version,
        int windowsAscent,
        int windowsDescent,
        int strikeoutSize,
        int strikeoutPosition,
        int xHeight = 0,
        int capHeight = 0,
        int selection = 0x0040,
        (int Ascender, int Descender, int LineGap)? typographic = null,
        uint codePages = 0)
    {
        bool hasHeights = version >= 2;
        if (!hasHeights && (xHeight != 0 || capHeight != 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(version),
                version,
                "sxHeight and sCapHeight were added in OS/2 version 2; a lower version cannot state them.");
        }

        Writer os2 = new();
        os2.UInt16(version);
        os2.Int16(500);                 // xAvgCharWidth
        os2.UInt16(400);                // usWeightClass — Regular
        os2.UInt16(5);                  // usWidthClass — Medium
        os2.UInt16(0);                  // fsType — installable embedding (FS-06 §1's fsType gate)
        os2.Pad(16);                    // the eight sub/superscript size and offset fields
        os2.Int16(strikeoutSize);
        os2.Int16(strikeoutPosition);
        os2.Int16(0);                   // sFamilyClass
        os2.Pad(10);                    // panose
        os2.Pad(16);                    // ulUnicodeRange1..4
        os2.Tag("REND");                // achVendID
        os2.UInt16(selection);          // fsSelection
        os2.UInt16(0x0020);             // usFirstCharIndex
        os2.UInt16(0xFFFF);             // usLastCharIndex

        // Unless a test asks: deliberately unlike either pair FS-06 §5 does name — see the remarks.
        (int ascender, int descender, int lineGap) = typographic ?? (1, -1, 1);
        os2.Int16(ascender);            // sTypoAscender
        os2.Int16(descender);           // sTypoDescender
        os2.Int16(lineGap);             // sTypoLineGap

        os2.UInt16(windowsAscent);
        os2.UInt16(windowsDescent);

        if (version >= 1)
        {
            os2.UInt32(codePages);      // ulCodePageRange1
            os2.Pad(4);                 // ulCodePageRange2
        }

        if (hasHeights)
        {
            os2.Int16(xHeight);
            os2.Int16(capHeight);
            os2.UInt16(0);              // usDefaultChar
            os2.UInt16(0x0020);         // usBreakChar
            os2.UInt16(1);              // usMaxContext
        }

        return os2.ToArray();
    }

    /// <summary>A 32-byte version 3.0 <c>post</c> table — the version the vendored Carlito carries.</summary>
    /// <param name="underlinePosition"><c>underlinePosition</c>, at offset 8 — negative is below the baseline.</param>
    /// <param name="underlineThickness"><c>underlineThickness</c>, at offset 10.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Post(int underlinePosition, int underlineThickness)
    {
        Writer post = new();
        post.UInt32(0x0003_0000);       // version 3.0 — no glyph names
        post.UInt32(0);                 // italicAngle
        post.Int16(underlinePosition);
        post.Int16(underlineThickness);
        post.UInt32(0);                 // isFixedPitch
        post.Pad(16);                   // the four memory-usage fields
        return post.ToArray();
    }

    /// <summary>
    /// A font carrying every table FS-06 §5 reads — <c>head</c>, <c>hhea</c>, <c>OS/2</c>,
    /// <c>post</c> — in the tag order the format asks for, plus the <c>maxp</c> and <c>hmtx</c> the
    /// directory's other readers expect so that one synthetic face serves both §4 and §5.
    /// </summary>
    /// <param name="unitsPerEm">The em square, the denominator of every §5 ratio.</param>
    /// <param name="hhea">The <c>hhea</c> table, from <see cref="Hhea(ushort, int, int, int)"/>.</param>
    /// <param name="os2">The <c>OS/2</c> table, from the <c>Os2</c> above that takes a version.</param>
    /// <param name="post">The <c>post</c> table, from <see cref="Post(int, int)"/>.</param>
    /// <returns>The font file.</returns>
    internal static byte[] MetricsFont(ushort unitsPerEm, byte[] hhea, byte[] os2, byte[] post) =>
        Assemble(
            TrueTypeVersion,
            ("OS/2", os2),
            ("head", Head(unitsPerEm)),
            ("hhea", hhea),
            ("hmtx", Hmtx(500)),
            ("maxp", Maxp(1)),
            ("post", post));

    /// <summary>An <c>hmtx</c> table of <c>longHorMetric</c> entries, left side bearings zero.</summary>
    /// <param name="advances">One advance width per entry.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Hmtx(params ushort[] advances)
    {
        Writer hmtx = new();
        foreach (ushort advance in advances)
        {
            hmtx.UInt16(advance);
            hmtx.Int16(0);
        }

        return hmtx.ToArray();
    }

    /// <summary>
    /// A <c>cmap</c> table holding the given subtables, in the order given.
    /// </summary>
    /// <param name="subtables">Platform id, encoding id, and the subtable bytes.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Cmap(params (int Platform, int Encoding, byte[] Subtable)[] subtables)
    {
        Writer cmap = new();
        cmap.UInt16(0);                 // version
        cmap.UInt16(subtables.Length);

        int cursor = CmapSubtableOffset(subtables.Length);
        foreach ((int platform, int encoding, byte[] subtable) in subtables)
        {
            cmap.UInt16(platform);
            cmap.UInt16(encoding);
            cmap.UInt32((uint)cursor);
            cursor += subtable.Length;
        }

        foreach ((_, _, byte[] subtable) in subtables)
        {
            cmap.Bytes(subtable);
        }

        return cmap.ToArray();
    }

    /// <summary>Where the first subtable of a <c>cmap</c> with this many encoding records begins.</summary>
    /// <param name="subtableCount">The number of encoding records.</param>
    /// <returns>The byte offset from the start of the <c>cmap</c> table.</returns>
    internal static int CmapSubtableOffset(int subtableCount) => 4 + (subtableCount * 8);

    /// <summary>
    /// A format 4 subtable in delta mode: each segment maps a contiguous code-point range onto a
    /// contiguous glyph range, with <c>idRangeOffset</c> zero.
    /// </summary>
    /// <remarks>
    /// The mandatory terminating segment (U+FFFF onto glyph 0) is appended for you. Segments must be
    /// given in ascending order, as the format requires.
    /// </remarks>
    /// <param name="segments">First and last code point, and the glyph the first maps to.</param>
    /// <returns>The subtable bytes.</returns>
    internal static byte[] SegmentedSubtable(params (int First, int Last, int StartGlyph)[] segments)
    {
        int segmentCount = segments.Length + 1;

        Writer subtable = new();
        subtable.UInt16(4);
        subtable.UInt16(16 + (8 * segmentCount));   // length
        subtable.UInt16(0);                         // language
        WriteSegmentHeader(subtable, segmentCount);

        foreach ((_, int last, _) in segments)
        {
            subtable.UInt16(last);
        }

        subtable.UInt16(0xFFFF);                    // endCode of the terminating segment
        subtable.UInt16(0);                         // reservedPad

        foreach ((int first, _, _) in segments)
        {
            subtable.UInt16(first);
        }

        subtable.UInt16(0xFFFF);                    // startCode of the terminating segment

        foreach ((int first, _, int startGlyph) in segments)
        {
            // The format adds idDelta modulo 65536, so the difference wraps for a glyph range below
            // its code-point range.
            subtable.UInt16((startGlyph - first) & 0xFFFF);
        }

        subtable.UInt16(1);                         // idDelta 1 maps U+FFFF onto glyph 0

        for (int index = 0; index < segmentCount; index++)
        {
            subtable.UInt16(0);                     // idRangeOffset: delta mode throughout
        }

        return subtable.ToArray();
    }

    /// <summary>
    /// A format 4 subtable in glyph-array mode: one segment whose <c>idRangeOffset</c> points into
    /// the <c>glyphIdArray</c>, so the mapping need not be contiguous and can carry holes.
    /// </summary>
    /// <param name="first">The code point <paramref name="glyphs"/> starts at.</param>
    /// <param name="delta">
    /// The segment's <c>idDelta</c>, added to every non-zero entry of <paramref name="glyphs"/>. A
    /// non-zero value is what makes the format's "a zero entry stays unmapped" rule observable.
    /// </param>
    /// <param name="glyphs">One glyph id per code point; 0 means unmapped.</param>
    /// <returns>The subtable bytes.</returns>
    internal static byte[] IndexedSubtable(int first, int delta, params ushort[] glyphs)
    {
        const int SegmentCount = 2;

        Writer subtable = new();
        subtable.UInt16(4);
        subtable.UInt16(16 + (8 * SegmentCount) + (2 * glyphs.Length));
        subtable.UInt16(0);
        WriteSegmentHeader(subtable, SegmentCount);

        subtable.UInt16(first + glyphs.Length - 1); // endCode[0]
        subtable.UInt16(0xFFFF);                    // endCode[1]
        subtable.UInt16(0);                         // reservedPad
        subtable.UInt16(first);                     // startCode[0]
        subtable.UInt16(0xFFFF);                    // startCode[1]
        subtable.UInt16(delta & 0xFFFF);            // idDelta[0]
        subtable.UInt16(1);                         // idDelta[1]

        // idRangeOffset is measured from its own slot, not from the start of the subtable: the one
        // offset in the format that is relative to where it was read. idRangeOffset[0] sits four
        // bytes before the end of the array, and the glyph array begins right after it.
        subtable.UInt16(4);                         // idRangeOffset[0]
        subtable.UInt16(0);                         // idRangeOffset[1]

        foreach (ushort glyph in glyphs)
        {
            subtable.UInt16(glyph);
        }

        return subtable.ToArray();
    }

    /// <summary>A format 12 subtable: segmented coverage of the full repertoire.</summary>
    /// <param name="groups">First and last code point, and the glyph the first maps to.</param>
    /// <returns>The subtable bytes.</returns>
    internal static byte[] CoverageSubtable(params (uint First, uint Last, uint StartGlyph)[] groups)
    {
        Writer subtable = new();
        subtable.UInt16(12);
        subtable.UInt16(0);                         // reserved
        subtable.UInt32((uint)(16 + (12 * groups.Length)));
        subtable.UInt32(0);                         // language
        subtable.UInt32((uint)groups.Length);

        foreach ((uint first, uint last, uint startGlyph) in groups)
        {
            subtable.UInt32(first);
            subtable.UInt32(last);
            subtable.UInt32(startGlyph);
        }

        return subtable.ToArray();
    }

    /// <summary>
    /// A subtable of a format this reader does not read — format 6, the trimmed single-range
    /// mapping Macintosh subtables use.
    /// </summary>
    /// <param name="first">The code point the range starts at.</param>
    /// <param name="glyphs">One glyph id per code point.</param>
    /// <returns>The subtable bytes.</returns>
    internal static byte[] TrimmedSubtable(int first, params ushort[] glyphs)
    {
        Writer subtable = new();
        subtable.UInt16(6);
        subtable.UInt16(10 + (2 * glyphs.Length));
        subtable.UInt16(0);                         // language
        subtable.UInt16(first);
        subtable.UInt16(glyphs.Length);

        foreach (ushort glyph in glyphs)
        {
            subtable.UInt16(glyph);
        }

        return subtable.ToArray();
    }

    /// <summary>
    /// A <c>name</c> table holding the given records, in the order given.
    /// </summary>
    /// <remarks>
    /// Version 0 — the format with no language-tag records — because FS-06 §1 reads name ids 16
    /// and 1 and never a language-tagged localisation of one. Strings are written verbatim: the
    /// encoding is the caller's to choose through the platform id, which is the axis the reader's
    /// decoding rule turns on.
    /// </remarks>
    /// <param name="records">Platform id, encoding id, language id, name id, and the string bytes.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] NameTable(params (int Platform, int Encoding, int Language, int NameId, byte[] Text)[] records)
    {
        int storage = NameHeaderLength + (records.Length * NameRecordLength);

        Writer name = new();
        name.UInt16(0);                 // version 0
        name.UInt16(records.Length);
        name.UInt16(storage);

        int cursor = 0;
        foreach ((int platform, int encoding, int language, int nameId, byte[] text) in records)
        {
            name.UInt16(platform);
            name.UInt16(encoding);
            name.UInt16(language);
            name.UInt16(nameId);
            name.UInt16(text.Length);
            name.UInt16(cursor);
            cursor += text.Length;
        }

        foreach ((_, _, _, _, byte[] text) in records)
        {
            name.Bytes(text);
        }

        return name.ToArray();
    }

    /// <summary>
    /// A format 12 subtable: each group maps a contiguous code-point range onto a contiguous glyph
    /// range. The format needed above U+FFFF, and the one FS-06 §11.2 adds beside format 4 when a
    /// retained mapping is up there.
    /// </summary>
    /// <remarks>
    /// No terminating group: unlike format 4, format 12 describes exactly what it lists. Groups must
    /// be given ascending and non-overlapping, as the format requires.
    /// </remarks>
    /// <param name="groups">First and last code point, and the glyph the first maps to.</param>
    /// <returns>The subtable bytes.</returns>
    internal static byte[] SegmentedCoverageSubtable(params (int First, int Last, int StartGlyph)[] groups)
    {
        Writer subtable = new();
        subtable.UInt16(12);
        subtable.UInt16(0);                                 // reserved
        subtable.UInt32((uint)(16 + (groups.Length * 12))); // length
        subtable.UInt32(0);                                 // language
        subtable.UInt32((uint)groups.Length);
        foreach ((int first, int last, int startGlyph) in groups)
        {
            subtable.UInt32((uint)first);
            subtable.UInt32((uint)last);
            subtable.UInt32((uint)startGlyph);
        }

        return subtable.ToArray();
    }

    /// <summary>
    /// A simple glyph outline with one square contour, whose only purpose is to be a distinguishable
    /// number of bytes that FS-06 §11.3 either keeps or empties.
    /// </summary>
    /// <remarks>
    /// A real TrueType outline: <c>numberOfContours</c> 1, the bounding box, one end point, no
    /// instructions, four on-curve points as 8-bit deltas. Written out rather than faked because
    /// <c>SfntGlyphSource</c> reads <c>numberOfContours</c> to tell a composite from a simple glyph,
    /// and a rasterizer that reloads the subset reads the rest.
    /// </remarks>
    /// <param name="size">The square's side in design units, which also makes each glyph distinct.</param>
    /// <returns>The outline record.</returns>
    internal static byte[] SimpleGlyph(int size) => SimpleGlyph(size, []);

    /// <summary>
    /// The same outline carrying a hinting program — the bytes FS-06 §11.2 drops, because the
    /// <c>fpgm</c>, <c>prep</c> and <c>cvt&#160;</c> tables a program is written against are not in
    /// the retained set.
    /// </summary>
    /// <remarks>
    /// The program is opaque: it is never interpreted here, only carried, counted and looked for in
    /// a subset that should not have it. What has to be right is the record's shape around it —
    /// <c>instructionLength</c> and the coordinate arrays after it — because a strip that measured
    /// either wrongly would corrupt the outline rather than lose the program.
    /// </remarks>
    /// <param name="size">The square's side in design units.</param>
    /// <param name="instructions">The program's bytes; empty for an unhinted glyph.</param>
    /// <returns>The outline record.</returns>
    internal static byte[] SimpleGlyph(int size, byte[] instructions)
    {
        ArgumentNullException.ThrowIfNull(instructions);

        Writer glyph = new();
        glyph.Int16(1);                 // numberOfContours
        glyph.Int16(0);                 // xMin
        glyph.Int16(0);                 // yMin
        glyph.Int16(size);              // xMax
        glyph.Int16(size);              // yMax
        glyph.UInt16(3);                // endPtsOfContours[0] — four points
        glyph.UInt16(instructions.Length);          // instructionLength
        glyph.Bytes(instructions);
        glyph.Bytes([0x01, 0x01, 0x01, 0x01]);      // flags: on-curve, x and y as 16-bit signed
        glyph.Int16(0);
        glyph.Int16(size);
        glyph.Int16(0);
        glyph.Int16(-size);             // x deltas
        glyph.Int16(0);
        glyph.Int16(0);
        glyph.Int16(size);
        glyph.Int16(0);                 // y deltas
        return glyph.ToArray();
    }

    /// <summary>
    /// A composite glyph outline drawn out of other glyphs — the shape FS-06 §11.3's retained
    /// closure exists for.
    /// </summary>
    /// <param name="components">The component glyph ids, placed at the origin.</param>
    /// <returns>The outline record.</returns>
    internal static byte[] CompositeGlyph(params ushort[] components) =>
        CompositeGlyph([], components);

    /// <summary>
    /// A composite outline carrying a hinting program: <c>WE_HAVE_INSTRUCTIONS</c> on the last
    /// component record, and the program after it — the shape FS-06 §11.2's strip has to unmake
    /// without touching a component id.
    /// </summary>
    /// <param name="instructions">The program's bytes; empty for an unhinted composite.</param>
    /// <param name="components">The component glyph ids, placed at the origin.</param>
    /// <returns>The outline record.</returns>
    internal static byte[] CompositeGlyph(byte[] instructions, params ushort[] components)
    {
        ArgumentNullException.ThrowIfNull(instructions);
        ArgumentNullException.ThrowIfNull(components);

        Writer glyph = new();
        glyph.Int16(-1);                // numberOfContours < 0 — composite
        glyph.Int16(0);
        glyph.Int16(0);
        glyph.Int16(500);
        glyph.Int16(500);
        for (int index = 0; index < components.Length; index++)
        {
            // ARGS_ARE_XY_VALUES (0x0002), plus MORE_COMPONENTS (0x0020) on all but the last, and
            // WE_HAVE_INSTRUCTIONS (0x0100) on the last when there is a program. The arguments are
            // 8-bit because ARG_1_AND_2_ARE_WORDS is not set, which is the branch SfntGlyphSource's
            // component walk has to measure correctly.
            bool last = index == components.Length - 1;
            int flags = last ? 0x0002 : 0x0022;
            if (last && instructions.Length > 0)
            {
                flags |= 0x0100;
            }

            glyph.UInt16(flags);
            glyph.UInt16(components[index]);
            glyph.Bytes([0, 0]);        // dx, dy
        }

        if (instructions.Length > 0)
        {
            glyph.UInt16(instructions.Length);
            glyph.Bytes(instructions);
        }

        return glyph.ToArray();
    }

    /// <summary>
    /// A <c>glyf</c> table and the short-format <c>loca</c> that indexes it, over one outline per
    /// glyph.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Short format, matching the <c>indexToLocFormat</c> of 0 that <see cref="Head(ushort)"/>
    /// writes, so the pair drops into a synthetic face with no patching. The format stores half of
    /// each offset, which the four-byte alignment below keeps expressible. The vendored Carlito is
    /// long-format, so between them the two <c>loca</c> widths <c>SfntGlyphSource</c> reads are both
    /// exercised — a synthetic face that mirrored the vendored one would leave one of them unread.
    /// </para>
    /// <para>
    /// An empty outline is an empty entry, which is how a real font spells a space and how FS-06
    /// §11.3 spells an unused glyph.
    /// </para>
    /// </remarks>
    /// <param name="outlines">One outline record per glyph, in glyph-id order.</param>
    /// <returns>The two tables.</returns>
    internal static (byte[] Glyf, byte[] Loca) Outlines(params byte[][] outlines)
    {
        Writer glyf = new();
        Writer loca = new();
        int cursor = 0;
        foreach (byte[] outline in outlines)
        {
            loca.UInt16(cursor / 2);
            glyf.Bytes(outline);
            glyf.Pad(Aligned(outline.Length) - outline.Length);
            cursor += Aligned(outline.Length);
        }

        loca.UInt16(cursor / 2);
        return (glyf.ToArray(), loca.ToArray());
    }

    /// <summary>A Windows-platform BMP <c>name</c> record's string bytes: UTF-16BE.</summary>
    /// <param name="text">The string.</param>
    /// <returns>The encoded bytes.</returns>
    internal static byte[] Utf16(string text) => Encoding.BigEndianUnicode.GetBytes(text);

    /// <summary>A Macintosh-platform Roman <c>name</c> record's string bytes: one byte per character.</summary>
    /// <param name="text">The string; ASCII only, which is where Mac OS Roman and ASCII agree.</param>
    /// <returns>The encoded bytes.</returns>
    internal static byte[] MacRoman(string text) => Encoding.ASCII.GetBytes(text);

    /// <summary>
    /// A 96-byte version 4 <c>OS/2</c> table — the two fields FS-06 §1 reads set, the rest zero
    /// except the few a font tool would always fill.
    /// </summary>
    /// <param name="fsType">
    /// <c>fsType</c>, at offset 8. <c>0x0002</c> with no editable bit is the restricted-embedding
    /// value FS-06 §1's gate rejects.
    /// </param>
    /// <param name="fsSelection">
    /// <c>fsSelection</c>, at offset 62 — bit 0 ITALIC, bit 5 BOLD, bit 6 REGULAR.
    /// </param>
    /// <param name="weightClass"><c>usWeightClass</c>, at offset 4.</param>
    /// <param name="familyClass">
    /// <c>sFamilyClass</c>, at offset 30 — the whole <c>int16</c>, whose HIGH byte is the IBM font
    /// class FS-06 §1 step 5b reads. <c>0x0100</c> is Oldstyle Serifs, <c>0x0800</c> is Sans Serif;
    /// the default 0 is "no classification", which is what every other face this class builds
    /// states and what leaves step 5b to its name table.
    /// </param>
    /// <param name="panose">
    /// The ten <c>panose</c> bytes at offset 32. All zero by default — <c>bFamilyType</c> 0 is
    /// "any", which classifies nothing. Step 5b reads bytes 0, 1 and 3.
    /// </param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Os2(
        int fsType,
        int fsSelection,
        int weightClass = 400,
        int familyClass = 0,
        byte[]? panose = null)
    {
        Writer os2 = new();
        os2.UInt16(4);                  // version 4
        os2.Int16(500);                 // xAvgCharWidth
        os2.UInt16(weightClass);
        os2.UInt16(5);                  // usWidthClass — medium
        os2.UInt16(fsType);
        os2.Pad(16);                    // the eight subscript/superscript metrics
        os2.Int16(50);                  // yStrikeoutSize
        os2.Int16(250);                 // yStrikeoutPosition
        os2.Int16(familyClass);         // sFamilyClass
        if (panose is null)
        {
            os2.Pad(10);                // panose — all zero: classifies nothing
        }
        else
        {
            os2.Bytes(panose);
        }

        os2.UInt32(1);                  // ulUnicodeRange1 — Basic Latin
        os2.UInt32(0);                  // ulUnicodeRange2
        os2.UInt32(0);                  // ulUnicodeRange3
        os2.UInt32(0);                  // ulUnicodeRange4
        os2.Tag("REND");                // achVendID
        os2.UInt16(fsSelection);
        os2.UInt16(0x0020);             // usFirstCharIndex
        os2.UInt16(0x0039);             // usLastCharIndex
        os2.Int16(800);                 // sTypoAscender
        os2.Int16(-200);                // sTypoDescender
        os2.Int16(0);                   // sTypoLineGap
        os2.UInt16(800);                // usWinAscent
        os2.UInt16(200);                // usWinDescent
        os2.UInt32(1);                  // ulCodePageRange1 — Latin 1
        os2.UInt32(0);                  // ulCodePageRange2
        os2.Int16(500);                 // sxHeight
        os2.Int16(700);                 // sCapHeight
        os2.UInt16(0);                  // usDefaultChar
        os2.UInt16(0x0020);             // usBreakChar
        os2.UInt16(1);                  // usMaxContext
        return os2.ToArray();
    }

    /// <summary>
    /// A short-format <c>loca</c> table whose every offset is zero, so every glyph is empty.
    /// </summary>
    /// <param name="glyphCount"><c>maxp.numGlyphs</c>; the table holds one more entry than that.</param>
    /// <returns>The table bytes.</returns>
    internal static byte[] Loca(ushort glyphCount)
    {
        Writer loca = new();
        for (int index = 0; index <= glyphCount; index++)
        {
            loca.UInt16(0);
        }

        return loca.ToArray();
    }

    /// <summary>
    /// A short-format <c>loca</c> over <paramref name="glyphCount"/> records of one length — the
    /// index a face whose glyphs actually carry an outline needs.
    /// </summary>
    /// <remarks>
    /// Short format, because <see cref="Head(ushort, int)"/> writes <c>indexToLocFormat</c> 0: every
    /// entry is the byte offset divided by two, so a record of odd length could not be indexed at
    /// all. That is checked rather than assumed — a silently truncated offset is an outline that
    /// reads as the previous glyph's.
    /// </remarks>
    /// <param name="glyphCount"><c>maxp.numGlyphs</c>; the table carries one more entry than that.</param>
    /// <param name="recordLength">The length in bytes of each glyph record, which must be even.</param>
    /// <returns>The table bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The record length is odd or negative.</exception>
    internal static byte[] Loca(ushort glyphCount, int recordLength)
    {
        if (recordLength < 0 || (recordLength % 2) != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(recordLength),
                recordLength,
                "A short-format loca stores offset/2, so a glyph record has to be an even number of "
                + "bytes long (head.indexToLocFormat is 0 here).");
        }

        Writer loca = new();
        for (int index = 0; index <= glyphCount; index++)
        {
            loca.UInt16(index * recordLength / 2);
        }

        return loca.ToArray();
    }

    /// <summary>A 32-byte version 3.0 <c>post</c> table — no glyph names, which is FS-06 §11.2's form.</summary>
    /// <returns>The table bytes.</returns>
    internal static byte[] Post()
    {
        Writer post = new();
        post.UInt32(0x0003_0000);       // version 3.0
        post.UInt32(0);                 // italicAngle
        post.Int16(-100);               // underlinePosition
        post.Int16(50);                 // underlineThickness
        post.UInt32(0);                 // isFixedPitch
        post.Pad(16);                   // the four memory hints
        return post.ToArray();
    }

    /// <summary>The file offset of one table's directory record.</summary>
    /// <param name="font">The font file.</param>
    /// <param name="tag">The four-character tag.</param>
    /// <returns>The record's offset from the start of the file.</returns>
    internal static int DirectoryRecordOffset(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4, 2));
        for (int index = 0; index < count; index++)
        {
            int record = OffsetTableLength + (index * DirectoryRecordLength);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return record;
            }
        }

        throw new InvalidOperationException($"The synthetic font declares no '{tag}' table.");
    }

    /// <summary>The file offset of one table's contents, as its directory record declares it.</summary>
    /// <param name="font">The font file.</param>
    /// <param name="tag">The four-character tag.</param>
    /// <returns>The table's offset from the start of the file.</returns>
    internal static int TableOffset(byte[] font, string tag) =>
        (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(DirectoryRecordOffset(font, tag) + 8, 4));

    /// <summary>A copy of the font with one big-endian <c>uint16</c> replaced.</summary>
    /// <param name="font">The font file.</param>
    /// <param name="offset">The field's file offset.</param>
    /// <param name="value">The value to write.</param>
    /// <returns>The patched copy.</returns>
    internal static byte[] PatchUInt16(byte[] font, int offset, int value)
    {
        byte[] copy = [.. font];
        BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(offset, 2), (ushort)value);
        return copy;
    }

    /// <summary>A copy of the font with one big-endian <c>uint32</c> replaced.</summary>
    /// <param name="font">The font file.</param>
    /// <param name="offset">The field's file offset.</param>
    /// <param name="value">The value to write.</param>
    /// <returns>The patched copy.</returns>
    internal static byte[] PatchUInt32(byte[] font, int offset, uint value)
    {
        byte[] copy = [.. font];
        BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(offset, 4), value);
        return copy;
    }

    private static void WriteSegmentHeader(Writer subtable, int segmentCount)
    {
        int entrySelector = BitOperations.Log2((uint)segmentCount);
        subtable.UInt16(segmentCount * 2);                          // segCountX2
        subtable.UInt16(2 << entrySelector);                        // searchRange
        subtable.UInt16(entrySelector);
        subtable.UInt16((segmentCount * 2) - (2 << entrySelector)); // rangeShift
    }

    private static int Aligned(int length) => (length + 3) & ~3;

    /// <summary>A big-endian byte sink, which is all the sfnt format needs to be written with.</summary>
    private sealed class Writer
    {
        private readonly List<byte> _bytes = [];

        internal void UInt16(int value)
        {
            _bytes.Add((byte)(value >> 8));
            _bytes.Add((byte)value);
        }

        internal void Int16(int value) => UInt16(value & 0xFFFF);

        internal void UInt32(uint value)
        {
            _bytes.Add((byte)(value >> 24));
            _bytes.Add((byte)(value >> 16));
            _bytes.Add((byte)(value >> 8));
            _bytes.Add((byte)value);
        }

        internal void Tag(string tag)
        {
            foreach (char character in tag)
            {
                _bytes.Add((byte)character);
            }
        }

        internal void Bytes(byte[] value) => _bytes.AddRange(value);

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
