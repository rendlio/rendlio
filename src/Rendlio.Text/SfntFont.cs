using System.Buffers.Binary;

namespace Rendlio.Text;

/// <summary>
/// Thrown when a font file cannot be read as an sfnt — a truncated or absent table, a directory
/// record pointing outside the file, a field the format requires to be non-zero that is zero.
/// </summary>
/// <remarks>
/// <para>
/// FS-06 emits no warning for this at the point of failure. The boundary that owns the code is
/// FS-06 §1 step 1: "Unreadable/unparseable files emit W5007 and are skipped." So this type
/// travels up to the resolver, which is inside this assembly and can catch it precisely, and the
/// resolver decides what the user is told. Nothing here reaches for
/// <c>Rendlio.Report.ReportBuilder</c> — a measurement primitive that reported its own warnings
/// would report them once per call, and FS-06 §1's contract is once per file.
/// </para>
/// <para>
/// Derives from <see cref="FormatException"/> rather than <see cref="Exception"/> so that the one
/// public method over this reader — <see cref="FontMeasurement.MeasureMaxDigitWidthPx"/> — has a
/// documentable, catchable failure type outside this assembly, while the exact type stays internal.
/// FS-03 is in another assembly and would otherwise be able to catch nothing narrower than
/// <see cref="Exception"/>. <see cref="System.IO.InvalidDataException"/> would read better still and
/// is sealed.
/// </para>
/// </remarks>
internal sealed class SfntFormatException : FormatException
{
    /// <summary>Initializes a new instance with the given message.</summary>
    /// <param name="message">What is wrong, naming the table and offset when known.</param>
    internal SfntFormatException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// One sfnt table, as a window onto the font file, with the big-endian readers the format needs.
/// </summary>
/// <remarks>
/// Every read is bounds-checked against the window and refuses out of it with
/// <see cref="SfntFormatException"/>. That is the single place a malformed table stops: the offsets
/// this reader walks are read out of the font itself, so any of them can point past the end, and a
/// framework <see cref="ArgumentOutOfRangeException"/> escaping from <see cref="BinaryPrimitives"/>
/// would be a failure the callers above never declared.
/// </remarks>
internal readonly struct SfntTable
{
    internal SfntTable(uint tag, ReadOnlyMemory<byte> bytes)
    {
        Tag = tag;
        Bytes = bytes;
    }

    /// <summary>The four-character table tag, packed big-endian into a 32-bit word.</summary>
    internal uint Tag { get; }

    /// <summary>The table's bytes, as a window onto the font file — never a copy.</summary>
    internal ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>The table's length in bytes, as the directory declared it.</summary>
    internal int Length => Bytes.Length;

    /// <summary>Reads a big-endian <c>uint16</c> / <c>Offset16</c> / <c>FWORD</c> field.</summary>
    /// <param name="offset">Byte offset from the start of the table.</param>
    /// <returns>The field's value.</returns>
    /// <exception cref="SfntFormatException">The field lies outside the table.</exception>
    internal ushort ReadUInt16(int offset) => BinaryPrimitives.ReadUInt16BigEndian(Window(offset, sizeof(ushort)));

    /// <summary>Reads a big-endian <c>int16</c> field.</summary>
    /// <param name="offset">Byte offset from the start of the table.</param>
    /// <returns>The field's value.</returns>
    /// <exception cref="SfntFormatException">The field lies outside the table.</exception>
    internal short ReadInt16(int offset) => BinaryPrimitives.ReadInt16BigEndian(Window(offset, sizeof(short)));

    /// <summary>Reads a big-endian <c>uint32</c> / <c>Offset32</c> field.</summary>
    /// <param name="offset">Byte offset from the start of the table.</param>
    /// <returns>The field's value.</returns>
    /// <exception cref="SfntFormatException">The field lies outside the table.</exception>
    internal uint ReadUInt32(int offset) => BinaryPrimitives.ReadUInt32BigEndian(Window(offset, sizeof(uint)));

    /// <summary>
    /// Reads a byte range of the table — the variable-length fields, of which the <c>name</c>
    /// table's strings are the first this project reads.
    /// </summary>
    /// <param name="offset">Byte offset from the start of the table.</param>
    /// <param name="length">How many bytes to read.</param>
    /// <returns>The bytes, as a window onto the font file.</returns>
    /// <exception cref="SfntFormatException">The range lies outside the table.</exception>
    internal ReadOnlySpan<byte> ReadBytes(int offset, int length) => Window(offset, length);

    private ReadOnlySpan<byte> Window(int offset, int size)
    {
        // One signed comparison chain rather than `offset + size > Length`, which overflows for an
        // offset near int.MaxValue and then reads a field the table does not contain.
        if (offset < 0 || size > Length - offset)
        {
            throw new SfntFormatException(
                $"The '{SfntFont.DescribeTag(Tag)}' table is {Length} bytes; a {size}-byte field at "
                + $"offset {offset} lies outside it.");
        }

        return Bytes.Span.Slice(offset, size);
    }
}

/// <summary>
/// The offset table and table directory of one sfnt font file, with every directory record already
/// checked to lie inside the file.
/// </summary>
/// <remarks>
/// <para>
/// This is the shared half of FS-06's font reading: the part that says which tables a file has and
/// where they are, and nothing about what any of them mean. FS-06 §4's MDW needs <c>head</c>,
/// <c>maxp</c>, <c>hhea</c>, <c>hmtx</c> and <c>cmap</c> (via
/// <see cref="SfntHorizontalMetrics"/> and <see cref="SfntCharacterMap"/>); §1's family and style
/// matching needs <c>name</c> and <c>OS/2</c>; §5's metrics need <c>hhea</c>, <c>OS/2</c> and
/// <c>post</c>; §11's subsetting needs all of them. Each of those reads its own tables through
/// <see cref="TryGetTable"/> and validates its own fields, so no sibling has to re-derive where a
/// table starts and none of them can disagree about it.
/// </para>
/// <para>
/// Direct table math rather than a shaping engine's measurement API, because FS-06 §4 states the
/// MDW formula in font units — <c>hmtx.advance(gid(d)) / head.unitsPerEm</c> — and that formula is
/// the requirement. A glyph-measurement call would answer a nearby question (hinted, device-space,
/// possibly scaled through a rounding of its own) and a ±1 px MDW error shifts every column width
/// FS-03 §2 derives and can flip a page break.
/// </para>
/// <para>
/// Nothing is copied. The instance holds a window onto the caller's bytes, so the caller must not
/// mutate them while it lives; <c>ResolvedFont.FontBytes</c> is a fresh array per resolution
/// (FS-06 §2's <c>BundledFontFace.ReadBytes</c>), which is what makes that safe.
/// </para>
/// </remarks>
internal sealed class SfntFont
{
    /// <summary><c>head</c> — the font header, source of <c>unitsPerEm</c>.</summary>
    internal const uint HeadTag = ((uint)'h' << 24) | ((uint)'e' << 16) | ((uint)'a' << 8) | 'd';

    /// <summary><c>maxp</c> — the maximum profile, source of <c>numGlyphs</c>.</summary>
    internal const uint MaxpTag = ((uint)'m' << 24) | ((uint)'a' << 16) | ((uint)'x' << 8) | 'p';

    /// <summary><c>hhea</c> — horizontal header, source of <c>numberOfHMetrics</c>.</summary>
    internal const uint HheaTag = ((uint)'h' << 24) | ((uint)'h' << 16) | ((uint)'e' << 8) | 'a';

    /// <summary><c>hmtx</c> — horizontal metrics, the per-glyph advances.</summary>
    internal const uint HmtxTag = ((uint)'h' << 24) | ((uint)'m' << 16) | ((uint)'t' << 8) | 'x';

    /// <summary><c>cmap</c> — character-to-glyph mapping.</summary>
    internal const uint CmapTag = ((uint)'c' << 24) | ((uint)'m' << 16) | ((uint)'a' << 8) | 'p';

    /// <summary><c>name</c> — the naming table, source of FS-06 §1's family ids 16 and 1.</summary>
    internal const uint NameTag = ((uint)'n' << 24) | ((uint)'a' << 16) | ((uint)'m' << 8) | 'e';

    /// <summary>
    /// <c>OS/2</c> — the OS/2 and Windows metrics table, source of FS-06 §1's <c>fsType</c> gate
    /// and <c>fsSelection</c> style bits, and of FS-06 §5's strikeout geometry, cap and x heights,
    /// and <c>usWinAscent</c>/<c>usWinDescent</c> fallback.
    /// </summary>
    /// <remarks>
    /// The tag's third byte is <c>'/'</c>, not a letter — the one four-character tag in the format
    /// that is not an identifier. Spelled the same way as its siblings so the packing is uniform.
    /// </remarks>
    internal const uint Os2Tag = ((uint)'O' << 24) | ((uint)'S' << 16) | ((uint)'/' << 8) | '2';

    /// <summary><c>post</c> — the PostScript table, source of FS-06 §5's underline geometry.</summary>
    internal const uint PostTag = ((uint)'p' << 24) | ((uint)'o' << 16) | ((uint)'s' << 8) | 't';

    /// <summary>Bytes in the offset table that precede the first directory record.</summary>
    private const int OffsetTableLength = 12;

    /// <summary>Offset of <c>unitsPerEm</c> within <c>head</c>.</summary>
    private const int HeadUnitsPerEmOffset = 18;

    /// <summary>Offset of <c>numGlyphs</c> within <c>maxp</c>.</summary>
    private const int MaxpNumGlyphsOffset = 4;

    /// <summary>Bytes in one table directory record: tag, checksum, offset, length.</summary>
    private const int DirectoryRecordLength = 16;

    /// <summary><c>sfntVersion</c> 1.0 — TrueType outlines in a <c>glyf</c> table.</summary>
    private const uint VersionTrueType = 0x0001_0000;

    /// <summary><c>sfntVersion</c> <c>'OTTO'</c> — CFF outlines. FS-06 §1 step 1 scans <c>.otf</c>.</summary>
    private const uint VersionOpenTypeCff = ((uint)'O' << 24) | ((uint)'T' << 16) | ((uint)'T' << 8) | 'O';

    /// <summary><c>sfntVersion</c> <c>'true'</c> — the legacy Apple TrueType magic.</summary>
    private const uint VersionAppleTrueType = ((uint)'t' << 24) | ((uint)'r' << 16) | ((uint)'u' << 8) | 'e';

    /// <summary>A <c>'ttcf'</c> collection header, refused with its own message below.</summary>
    private const uint VersionCollection = ((uint)'t' << 24) | ((uint)'t' << 16) | ((uint)'c' << 8) | 'f';

    private readonly SfntTable[] _tables;

    private SfntFont(uint version, SfntTable[] tables)
    {
        Version = version;
        _tables = tables;
    }

    /// <summary>
    /// The <c>sfntVersion</c> word: <see cref="VersionTrueType"/>, <c>'OTTO'</c> or <c>'true'</c>.
    /// FS-06 §11.2's retained-table set differs between the TrueType and CFF flavours, so the
    /// distinction survives the parse.
    /// </summary>
    internal uint Version { get; }

    /// <summary>
    /// Reads the offset table and directory of one font file.
    /// </summary>
    /// <param name="fontFile">The complete font file.</param>
    /// <returns>The parsed directory.</returns>
    /// <exception cref="SfntFormatException">
    /// The file is shorter than an offset table, carries an <c>sfntVersion</c> this reader does not
    /// accept, declares a directory that does not fit, or declares a table that does not.
    /// </exception>
    internal static SfntFont Read(ReadOnlyMemory<byte> fontFile)
    {
        if (fontFile.Length < OffsetTableLength)
        {
            throw new SfntFormatException(
                $"The font is {fontFile.Length} bytes; an sfnt offset table is {OffsetTableLength}.");
        }

        ReadOnlySpan<byte> header = fontFile.Span;
        uint version = BinaryPrimitives.ReadUInt32BigEndian(header);

        if (version == VersionCollection)
        {
            // A TrueType collection holds several faces behind one file, and choosing among them
            // is a resolution decision: FS-06 §1 step 1 scans .ttc files, but its ResolvedFont
            // record carries no face index, so there is no stated rule for which face of a
            // collection a resolution used (FS-06 OPEN-7). Defaulting to face 0 here would be
            // that rule, invented in a measurement primitive.
            throw new SfntFormatException(
                "The font is a 'ttcf' TrueType collection. FS-06 OPEN-7 has to settle which face of "
                + "a collection resolution uses before one can be read.");
        }

        if (version is not (VersionTrueType or VersionOpenTypeCff or VersionAppleTrueType))
        {
            throw new SfntFormatException(
                $"The font declares sfntVersion 0x{version:X8} ('{DescribeTag(version)}'), which is "
                + "neither 0x00010000, 'OTTO' nor 'true'.");
        }

        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(header[4..]);
        long directoryEnd = OffsetTableLength + ((long)tableCount * DirectoryRecordLength);
        if (directoryEnd > fontFile.Length)
        {
            throw new SfntFormatException(
                $"The font declares {tableCount} tables, whose directory needs {directoryEnd} bytes, "
                + $"but the file is {fontFile.Length}.");
        }

        var tables = new SfntTable[tableCount];
        for (int index = 0; index < tableCount; index++)
        {
            int record = OffsetTableLength + (index * DirectoryRecordLength);
            uint tag = BinaryPrimitives.ReadUInt32BigEndian(header[record..]);
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(header[(record + 8)..]);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(header[(record + 12)..]);

            // 64-bit arithmetic on two 32-bit fields read out of the font: the sum of two uint32s
            // overflows uint32, and the overflowed value can compare as "inside the file".
            if ((long)offset + length > fontFile.Length)
            {
                throw new SfntFormatException(
                    $"The '{DescribeTag(tag)}' table is declared at offset {offset} with length "
                    + $"{length}, which ends past the {fontFile.Length}-byte file.");
            }

            tables[index] = new SfntTable(tag, fontFile.Slice((int)offset, (int)length));
        }

        return new SfntFont(version, tables);
    }

    /// <summary>
    /// Finds one table by tag.
    /// </summary>
    /// <remarks>
    /// The first record carrying the tag wins. The format requires the directory to hold each tag
    /// once, sorted ascending; a file that breaks that has two answers, and taking the earlier one
    /// is a stated rule rather than a property of how the array happened to be walked — FS-00 §3 R4
    /// makes the output a function of the input bytes, which includes the malformed ones.
    /// </remarks>
    /// <param name="tag">The four-character tag, packed as <see cref="SfntTable.Tag"/>.</param>
    /// <param name="table">The table, or <see langword="default"/> when the font has none.</param>
    /// <returns><see langword="true"/> when the font declares the table.</returns>
    internal bool TryGetTable(uint tag, out SfntTable table)
    {
        foreach (SfntTable candidate in _tables)
        {
            if (candidate.Tag == tag)
            {
                table = candidate;
                return true;
            }
        }

        table = default;
        return false;
    }

    /// <summary>
    /// Finds one table by tag, refusing a font that does not declare it.
    /// </summary>
    /// <param name="tag">The four-character tag, packed as <see cref="SfntTable.Tag"/>.</param>
    /// <returns>The table.</returns>
    /// <exception cref="SfntFormatException">The font declares no table of that tag.</exception>
    internal SfntTable GetTable(uint tag) =>
        TryGetTable(tag, out SfntTable table)
            ? table
            : throw new SfntFormatException($"The font carries no '{DescribeTag(tag)}' table.");

    /// <summary>
    /// Reads <c>head.unitsPerEm</c> — the em square in design units.
    /// </summary>
    /// <remarks>
    /// The denominator of every ratio this front computes: FS-06 §4's MDW formula divides by it, and
    /// FS-06 §5's <see cref="FontMetrics"/> are em ratios by definition. It lives on the directory
    /// rather than in either reader because both need it and neither owns it — and because a second
    /// spelling of "offset 18 of <c>head</c>" is a second thing to get wrong.
    /// <para>
    /// Only zero is refused. The format asks for 16 to 16384, but a value outside that range still
    /// yields an em ratio, and rejecting a font over a number that changes no arithmetic would be
    /// this reader's rule rather than the format's.
    /// </para>
    /// </remarks>
    /// <returns>The em square in design units, never zero.</returns>
    /// <exception cref="SfntFormatException">
    /// The font carries no <c>head</c> table, the table is too short to hold the field, or it
    /// declares <c>unitsPerEm</c> as zero.
    /// </exception>
    internal ushort ReadUnitsPerEm()
    {
        ushort unitsPerEm = GetTable(HeadTag).ReadUInt16(HeadUnitsPerEmOffset);
        if (unitsPerEm == 0)
        {
            throw new SfntFormatException("The font declares head.unitsPerEm = 0.");
        }

        return unitsPerEm;
    }

    /// <summary>
    /// Reads <c>maxp.numGlyphs</c> — one past the highest glyph id the font defines.
    /// </summary>
    /// <remarks>
    /// Beside <see cref="ReadUnitsPerEm"/> and for its reason: three readers need it and none of
    /// them owns it — <see cref="SfntHorizontalMetrics"/> to know where <c>hmtx</c>'s
    /// trailing-advance run begins, <see cref="SfntGlyphSource"/> to size the <c>loca</c> index it
    /// walks, and FS-06 §13's outline service to bound a glyph id it is handed. A second spelling
    /// of "offset 4 of <c>maxp</c>" is a second thing to get wrong, and the three disagreeing about
    /// how many glyphs a face has would put the subset writer and the outline reader on different
    /// faces.
    /// <para>
    /// Zero is not refused. A font declaring no glyphs indexes nothing, which every caller already
    /// answers by its own bound — <c>loca</c> would then carry a single entry and every glyph id is
    /// past it — and rejecting the file here would be this reader's rule rather than the format's,
    /// the same line <see cref="ReadUnitsPerEm"/> draws.
    /// </para>
    /// </remarks>
    /// <returns>The glyph count.</returns>
    /// <exception cref="SfntFormatException">
    /// The font carries no <c>maxp</c> table, or the table is too short to hold the field.
    /// </exception>
    internal ushort ReadGlyphCount() => GetTable(MaxpTag).ReadUInt16(MaxpNumGlyphsOffset);

    /// <summary>
    /// Renders a packed tag as its four characters, for a diagnostic message.
    /// </summary>
    /// <remarks>
    /// Non-printable bytes become <c>'.'</c>: a tag in a malformed font is arbitrary input, and a
    /// message carrying raw control bytes would be one this reader wrote into a log rather than one
    /// a reader can read. Hand-rolled rather than decoded through an <c>Encoding</c>, so the
    /// rendering has one answer on every host regardless of code page.
    /// </remarks>
    /// <param name="tag">The packed tag.</param>
    /// <returns>The four-character rendering.</returns>
    internal static string DescribeTag(uint tag)
    {
        Span<char> characters = stackalloc char[4];
        for (int index = 0; index < characters.Length; index++)
        {
            char character = (char)((tag >> (24 - (8 * index))) & 0xFF);
            characters[index] = character is >= ' ' and <= '~' ? character : '.';
        }

        return new string(characters);
    }
}
