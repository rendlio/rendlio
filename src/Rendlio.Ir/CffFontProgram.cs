using System.Buffers.Binary;
using System.Globalization;

namespace Rendlio.Ir;

/// <summary>
/// One <c>CFF&#160;</c> table: the outlines of an <c>.otf</c> face, which are Type 2 charstrings
/// rather than <c>glyf</c> records. Reads the structure around them and writes the FS-06 §11 subset of
/// it; <see cref="Type2Charstring"/> runs the charstrings themselves.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it is read here and not asked of a scaler.</b> For the reason <see cref="SfntGlyphOutlines"/>
/// gives for a <c>glyf</c> record: DirectWrite and FreeType spell one outline two ways, so a page drawn
/// from either is one picture on Windows and another on Linux. A charstring is numbers, and adding them
/// up in binary64 gives the same sums on every host.
/// </para>
/// <para>
/// <b>What it reads.</b> The Compact Font Format 1.0 (Adobe Technical Note 5176): header, the four
/// INDEX structures, the Top DICT, and for each font dictionary its Private DICT and local subroutines,
/// name-keyed and CID-keyed alike. The <c>CFF2</c> table of variable fonts is another format and is not
/// read. Glyph names and the encoding are of no use to a caller that arrives with a glyph id.
/// </para>
/// <para>
/// <b>Every offset is checked where it is read</b>, so a file that lies about one is refused with a
/// sentence rather than read past its end. The bytes come from a font on the user's machine, which is
/// input like a workbook is.
/// </para>
/// </remarks>
public sealed class CffFontProgram
{
    private const int HeaderLength = 4;

    // One-byte DICT operators; the two-byte ones are 12 followed by a second byte.
    private const int CharsetOperator = 15;
    private const int EncodingOperator = 16;
    private const int CharStringsOperator = 17;
    private const int PrivateOperator = 18;
    private const int SubrsOperator = 19;
    private const int StdVwOperator = 11;
    private const int UniqueIdOperator = 13;
    private const int XuidOperator = 14;
    private const int Escape = 12;
    private const int CharstringTypeOperator = (Escape << 8) | 6;
    private const int FontMatrixOperator = (Escape << 8) | 7;
    private const int RosOperator = (Escape << 8) | 30;
    private const int FdArrayOperator = (Escape << 8) | 36;
    private const int FdSelectOperator = (Escape << 8) | 37;

    /// <summary>How many strings the format defines itself; the String INDEX continues the numbering.</summary>
    private const int StandardStringCount = 391;

    /// <summary>The highest glyph id the ISOAdobe charset names, where a glyph's string id is its glyph id.</summary>
    private const int IsoAdobeLast = 228;

    /// <summary>A charstring that draws nothing: <c>endchar</c>.</summary>
    private static readonly byte[] EmptyCharstring = [14];

    /// <summary>A subroutine nobody calls: <c>return</c>.</summary>
    private static readonly byte[] EmptySubroutine = [11];

    private readonly ReadOnlyMemory<byte> _table;
    private readonly string _provenance;
    private readonly CffIndex _names;
    private readonly CffIndex _strings;
    private readonly CffIndex _globalSubroutines;
    private readonly CffIndex _charstrings;
    private readonly List<DictEntry> _top;
    private readonly FontDict[] _fonts;
    private readonly int _charsetOffset;
    private readonly int _fdSelectOffset;

    private CffFontProgram(ReadOnlyMemory<byte> table, string provenance)
    {
        _table = table;
        _provenance = provenance;

        ReadOnlySpan<byte> bytes = table.Span;
        if (bytes.Length < HeaderLength)
        {
            throw Malformed("is shorter than its own header");
        }

        _names = ReadIndex(bytes[2], "Name INDEX");
        CffIndex tops = ReadIndex(_names.End, "Top DICT INDEX");
        _strings = ReadIndex(tops.End, "String INDEX");
        _globalSubroutines = ReadIndex(_strings.End, "Global Subr INDEX");
        if (tops.Count != 1)
        {
            throw Malformed(FormattableString.Invariant(
                $"holds {tops.Count} fonts; an OpenType face holds exactly one"));
        }

        _top = ReadDict(tops[0], "Top DICT");
        if (Integer(_top, CharstringTypeOperator, 2) != 2)
        {
            throw Malformed("holds Type 1 charstrings, which an OpenType face may not");
        }

        _charstrings = ReadIndex(Required(_top, CharStringsOperator, "CharStrings"), "CharStrings INDEX");
        _charsetOffset = Integer(_top, CharsetOperator, 0);
        IsCidKeyed = Find(_top, RosOperator) is not null;

        double[]? topMatrix = Matrix(_top);
        if (IsCidKeyed)
        {
            _fdSelectOffset = Required(_top, FdSelectOperator, "FDSelect");
            CffIndex dicts = ReadIndex(Required(_top, FdArrayOperator, "FDArray"), "Font DICT INDEX");
            if (dicts.Count == 0)
            {
                throw Malformed("is CID-keyed and holds no font dictionary");
            }

            _fonts = new FontDict[dicts.Count];
            for (int index = 0; index < dicts.Count; index++)
            {
                _fonts[index] = ReadFont(ReadDict(dicts[index], "Font DICT"), topMatrix);
            }
        }
        else
        {
            _fonts = [ReadFont(_top, topMatrix: null)];
        }
    }

    /// <summary>How many glyphs the program defines: one charstring each.</summary>
    public int GlyphCount => _charstrings.Count;

    /// <summary>
    /// Whether the glyphs are named by character id (a CJK face) rather than by glyph name. Such a
    /// program maps an id to a glyph through its own charset, which <see cref="Subset"/> makes the
    /// identity, so that a PDF code is a glyph id for both kinds.
    /// </summary>
    public bool IsCidKeyed { get; }

    /// <summary>
    /// The width of the dominant vertical stems in design units, as the face itself states it
    /// (<c>StdVW</c>), or <see langword="null"/> when it does not.
    /// </summary>
    public double? StandardVerticalStem => _fonts[0].StandardVerticalStem;

    /// <summary>Reads one <c>CFF&#160;</c> table.</summary>
    /// <param name="table">The table's bytes. Not copied, so they must stay as they are.</param>
    /// <param name="provenance">One sentence that says where the bytes come from, for every message.</param>
    /// <returns>The program.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="provenance"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The table does not hold what its own offsets say.</exception>
    public static CffFontProgram Read(ReadOnlyMemory<byte> table, string provenance)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        return new CffFontProgram(table, provenance);
    }

    /// <summary>
    /// The matrix from a glyph's design units to the em, when the program states one that is not simply
    /// one over <paramref name="unitsPerEm"/>.
    /// </summary>
    /// <param name="gid">The glyph id.</param>
    /// <param name="unitsPerEm"><c>head.unitsPerEm</c>.</param>
    /// <returns>Six numbers, or <see langword="null"/> for the ordinary case.</returns>
    /// <remarks>
    /// Programs write the ordinary matrix rounded to a few digits (0.000488281 for 1/2048), so one that
    /// is within a ten-thousandth of it <em>is</em> it: the em is the number the advances use too.
    /// </remarks>
    internal double[]? MatrixOf(ushort gid, int unitsPerEm)
    {
        if (FontOf(gid).Matrix is not { } matrix)
        {
            return null;
        }

        double em = 1.0 / unitsPerEm;
        double slack = em * 1e-4;
        bool ordinary = Math.Abs(matrix[0] - em) <= slack && Math.Abs(matrix[3] - em) <= slack
            && Math.Abs(matrix[1]) <= slack && Math.Abs(matrix[2]) <= slack
            && matrix[4] == 0.0 && matrix[5] == 0.0;
        return ordinary ? null : matrix;
    }

    /// <summary>Runs one glyph's charstring.</summary>
    /// <param name="gid">The glyph id.</param>
    /// <param name="contours">Where the contours go.</param>
    /// <param name="used">Where the subroutines and glyphs it needs are noted, or <see langword="null"/>.</param>
    internal void Run(ushort gid, CubicContours contours, SubsetUse? used = null)
    {
        int font = FontIndexOf(gid);
        new Type2Charstring(this, _globalSubroutines, _fonts[font].Subroutines, contours, used, font)
            .Run(_charstrings[gid]);
    }

    /// <summary>One glyph's charstring.</summary>
    /// <param name="gid">The glyph id, below <see cref="GlyphCount"/>.</param>
    /// <returns>Its bytes.</returns>
    internal ReadOnlyMemory<byte> Charstring(ushort gid) => _charstrings[gid];

    /// <summary>
    /// The glyph an accented letter's charstring names by its place in the Standard Encoding.
    /// </summary>
    /// <param name="code">The character code.</param>
    /// <returns>The glyph id.</returns>
    /// <exception cref="InvalidOperationException">The face has no such glyph.</exception>
    internal ushort StandardGlyph(int code)
    {
        int name = StandardEncodingString(code);
        if (name != 0 && !IsCidKeyed)
        {
            for (int gid = 1; gid < GlyphCount; gid++)
            {
                if (StringIdOf(gid) == name)
                {
                    return (ushort)gid;
                }
            }
        }

        throw Malformed(FormattableString.Invariant(
            $"builds an accented letter from the character {code} of the Standard Encoding, which it does not define"));
    }

    /// <summary>The refusal every malformed table gets, naming where its bytes came from.</summary>
    /// <param name="what">What is wrong, as the end of a sentence that begins "The face's CFF table".</param>
    /// <returns>The exception to throw.</returns>
    internal InvalidOperationException Malformed(string what) =>
        new("The face's CFF table " + what + ". " + _provenance);

    /// <summary>
    /// Writes the program again with the outlines of some glyphs only (FS-06 §11.3): every other glyph
    /// keeps its id and draws nothing, and every subroutine that no kept glyph calls is empty.
    /// </summary>
    /// <param name="retainedGids">The glyphs to keep.</param>
    /// <returns>The table's bytes, the same for the same input on every host.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="retainedGids"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A glyph is not one of this program's, or its charstring is malformed.</exception>
    /// <remarks>
    /// The charset of a CID-keyed program becomes the identity, and its character collection
    /// Adobe-Identity with it: ISO 32000-1 §9.7.4.2 looks a PDF code up in that charset, and FS-07 §4
    /// writes glyph ids as codes.
    /// </remarks>
    public byte[] Subset(IReadOnlyCollection<ushort> retainedGids)
    {
        ArgumentNullException.ThrowIfNull(retainedGids);

        SubsetUse used = new();
        foreach (ushort gid in retainedGids)
        {
            used.Glyphs.Add(gid);
            Run(gid, new CubicContours(), used);
        }

        byte[][] charstrings = new byte[GlyphCount][];
        for (int gid = 0; gid < GlyphCount; gid++)
        {
            charstrings[gid] = used.Glyphs.Contains((ushort)gid) ? _charstrings[gid].ToArray() : EmptyCharstring;
        }

        byte[] names = _table[_names.Start.._names.End].ToArray();
        byte[] strings = IsCidKeyed
            ? WriteIndex([.. Entries(_strings), "Adobe"u8.ToArray(), "Identity"u8.ToArray()])
            : _table[_strings.Start.._strings.End].ToArray();
        byte[] globalSubroutines = WriteIndex(Pruned(_globalSubroutines, used, SubsetUse.Global));
        byte[] charstringIndex = WriteIndex(charstrings);
        byte[] charset = WriteCharset();
        byte[] fdSelect = IsCidKeyed ? _table.Slice(_fdSelectOffset, FdSelectLength()).ToArray() : [];

        // Each font's Private DICT, followed at once by its local subroutines: the offset between the
        // two is then the length of the DICT itself.
        byte[][] privates = new byte[_fonts.Length][];
        int[] privateLengths = new int[_fonts.Length];
        for (int index = 0; index < _fonts.Length; index++)
        {
            (privates[index], privateLengths[index]) = WritePrivate(_fonts[index], used, index);
        }

        // Every offset is written in the five-byte form, so a dictionary is as long before its offsets
        // are known as after, and the places can be counted once.
        int topLength = WriteTop(0, 0, 0, 0, 0, 0).Length;
        int at = HeaderLength + names.Length + IndexLength([topLength]) + strings.Length + globalSubroutines.Length;
        int charsetAt = at;
        int fdSelectAt = charsetAt + charset.Length;
        int charstringsAt = fdSelectAt + fdSelect.Length;
        int fdArrayAt = charstringsAt + charstringIndex.Length;
        int privateAt = fdArrayAt;
        if (IsCidKeyed)
        {
            privateAt += IndexLength([.. _fonts.Select(static font => WriteFontDict(font, 0, 0).Length)]);
        }

        var output = new List<byte>(privateAt + privates.Sum(static part => part.Length));
        output.AddRange([1, 0, HeaderLength, 4]);
        output.AddRange(names);
        output.AddRange(WriteIndex(
            [WriteTop(charset.Length == 0 ? 0 : charsetAt, charstringsAt, privateLengths[0], privateAt, fdArrayAt, fdSelectAt)]));
        output.AddRange(strings);
        output.AddRange(globalSubroutines);
        output.AddRange(charset);
        output.AddRange(fdSelect);
        output.AddRange(charstringIndex);
        if (IsCidKeyed)
        {
            byte[][] dicts = new byte[_fonts.Length][];
            int place = privateAt;
            for (int index = 0; index < _fonts.Length; index++)
            {
                dicts[index] = WriteFontDict(_fonts[index], privateLengths[index], place);
                place += privates[index].Length;
            }

            output.AddRange(WriteIndex(dicts));
        }

        foreach (byte[] part in privates)
        {
            output.AddRange(part);
        }

        return [.. output];
    }

    private byte[] WriteTop(
        int charsetAt, int charstringsAt, int privateLength, int privateAt, int fdArrayAt, int fdSelectAt)
    {
        List<byte> dict = [];
        foreach (DictEntry entry in _top)
        {
            switch (entry.Operator)
            {
                case RosOperator:
                    AppendInteger(dict, StandardStringCount + _strings.Count);
                    AppendInteger(dict, StandardStringCount + _strings.Count + 1);
                    AppendInteger(dict, 0);
                    AppendOperator(dict, RosOperator);
                    break;

                // Places in the old file; and the two ids that name exactly the font this no longer is.
                case CharsetOperator or EncodingOperator or CharStringsOperator or PrivateOperator
                    or FdArrayOperator or FdSelectOperator or UniqueIdOperator or XuidOperator:
                    break;
                default:
                    dict.AddRange(entry.Raw.Span);
                    break;
            }
        }

        // With no charset of its own the program names one of the format's three, by its number.
        AppendInteger(dict, charsetAt == 0 ? _charsetOffset : charsetAt);
        AppendOperator(dict, CharsetOperator);
        AppendInteger(dict, charstringsAt);
        AppendOperator(dict, CharStringsOperator);
        if (IsCidKeyed)
        {
            AppendInteger(dict, fdArrayAt);
            AppendOperator(dict, FdArrayOperator);
            AppendInteger(dict, fdSelectAt);
            AppendOperator(dict, FdSelectOperator);
        }
        else
        {
            AppendInteger(dict, privateLength);
            AppendInteger(dict, privateAt);
            AppendOperator(dict, PrivateOperator);
        }

        return [.. dict];
    }

    private static byte[] WriteFontDict(FontDict font, int privateLength, int privateAt)
    {
        List<byte> dict = [];
        foreach (DictEntry entry in font.Entries)
        {
            if (entry.Operator != PrivateOperator)
            {
                dict.AddRange(entry.Raw.Span);
            }
        }

        AppendInteger(dict, privateLength);
        AppendInteger(dict, privateAt);
        AppendOperator(dict, PrivateOperator);
        return [.. dict];
    }

    private static (byte[] Bytes, int DictLength) WritePrivate(FontDict font, SubsetUse used, int index)
    {
        List<byte> dict = [];
        foreach (DictEntry entry in font.PrivateEntries)
        {
            if (entry.Operator != SubrsOperator)
            {
                dict.AddRange(entry.Raw.Span);
            }
        }

        if (font.Subroutines.Count == 0)
        {
            return ([.. dict], dict.Count);
        }

        const int subrsEntryLength = 6;
        AppendInteger(dict, dict.Count + subrsEntryLength);
        AppendOperator(dict, SubrsOperator);
        int length = dict.Count;
        dict.AddRange(WriteIndex(Pruned(font.Subroutines, used, index)));
        return ([.. dict], length);
    }

    private static byte[][] Entries(CffIndex index)
    {
        byte[][] entries = new byte[index.Count][];
        for (int entry = 0; entry < entries.Length; entry++)
        {
            entries[entry] = index[entry].ToArray();
        }

        return entries;
    }

    private static byte[][] Pruned(CffIndex subroutines, SubsetUse used, int font)
    {
        byte[][] kept = new byte[subroutines.Count][];
        for (int index = 0; index < kept.Length; index++)
        {
            kept[index] = used.Subroutines.Contains((font, index)) ? subroutines[index].ToArray() : EmptySubroutine;
        }

        return kept;
    }

    /// <summary>The charset: the identity for a CID-keyed program, else the source's own bytes.</summary>
    private byte[] WriteCharset()
    {
        if (!IsCidKeyed)
        {
            return _charsetOffset <= 2 ? [] : _table.Slice(_charsetOffset, CharsetLength()).ToArray();
        }

        if (GlyphCount < 2)
        {
            return [0];
        }

        // Format 2, one range: the ids 1 to n-1, in glyph order. Glyph 0 is never listed.
        byte[] identity = [2, 0, 1, 0, 0];
        BinaryPrimitives.WriteUInt16BigEndian(identity.AsSpan(3), (ushort)(GlyphCount - 2));
        return identity;
    }

    private int CharsetLength()
    {
        int format = Byte(_charsetOffset, "charset");
        if (format == 0)
        {
            int length = 1 + ((GlyphCount - 1) * sizeof(ushort));
            Window(_charsetOffset, length, "charset");
            return length;
        }

        int at = _charsetOffset + 1;
        for (int gid = 1; gid < GlyphCount;)
        {
            gid += 1 + RangeLeft(format, at);
            at += RangeLength(format);
        }

        return at - _charsetOffset;
    }

    /// <summary>The string id of one glyph's name, out of the charset.</summary>
    private int StringIdOf(int gid)
    {
        if (_charsetOffset <= 2)
        {
            // Of the format's own three only ISOAdobe numbers its strings as its glyphs. The two Expert
            // ones hold no accented letters, so a glyph that asks for one asks in vain there.
            return _charsetOffset == 0 && gid <= IsoAdobeLast ? gid : -1;
        }

        int format = Byte(_charsetOffset, "charset");
        if (format == 0)
        {
            return Word(_charsetOffset + 1 + ((gid - 1) * sizeof(ushort)), "charset");
        }

        int at = _charsetOffset + 1;
        int first = 1;
        while (true)
        {
            int left = RangeLeft(format, at);
            if (gid <= first + left)
            {
                return Word(at, "charset") + gid - first;
            }

            first += left + 1;
            at += RangeLength(format);
        }
    }

    private int RangeLeft(int format, int at) => format switch
    {
        1 => Byte(at + sizeof(ushort), "charset"),
        2 => Word(at + sizeof(ushort), "charset"),
        _ => throw Malformed(FormattableString.Invariant($"has a charset of the unknown format {format}")),
    };

    private static int RangeLength(int format) => format == 1 ? 3 : 4;

    private FontDict FontOf(ushort gid) => _fonts[FontIndexOf(gid)];

    /// <summary>Which font dictionary a glyph belongs to: the only one, or the one <c>FDSelect</c> names.</summary>
    private int FontIndexOf(ushort gid)
    {
        if (gid >= GlyphCount)
        {
            throw Malformed(FormattableString.Invariant($"defines {GlyphCount} glyphs, and glyph {gid} was asked for"));
        }

        if (!IsCidKeyed)
        {
            return 0;
        }

        int font = -1;
        int format = Byte(_fdSelectOffset, "FDSelect");
        if (format == 0)
        {
            font = Byte(_fdSelectOffset + 1 + gid, "FDSelect");
        }
        else if (format == 3)
        {
            int ranges = Word(_fdSelectOffset + 1, "FDSelect");
            int low = 0;
            int high = ranges - 1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                int at = _fdSelectOffset + 3 + (middle * 3);
                if (gid < Word(at, "FDSelect"))
                {
                    high = middle - 1;
                }
                else if (gid >= Word(at + 3, "FDSelect"))
                {
                    low = middle + 1;
                }
                else
                {
                    font = Byte(at + 2, "FDSelect");
                    break;
                }
            }
        }

        return font >= 0 && font < _fonts.Length
            ? font
            : throw Malformed(FormattableString.Invariant($"assigns glyph {gid} to no font dictionary of its own"));
    }

    private int FdSelectLength()
    {
        int format = Byte(_fdSelectOffset, "FDSelect");
        int length = format switch
        {
            0 => 1 + GlyphCount,
            3 => 5 + (Word(_fdSelectOffset + 1, "FDSelect") * 3),
            _ => throw Malformed(FormattableString.Invariant($"has an FDSelect of the unknown format {format}")),
        };
        Window(_fdSelectOffset, length, "FDSelect");
        return length;
    }

    private FontDict ReadFont(List<DictEntry> entries, double[]? topMatrix)
    {
        double[]? own = Matrix(entries);
        double[]? matrix = own is null ? topMatrix : topMatrix is null ? own : Multiply(own, topMatrix);

        List<DictEntry> privateEntries = [];
        CffIndex subroutines = default;
        if (Find(entries, PrivateOperator) is { } place)
        {
            if (place.Operands.Length != 2)
            {
                throw Malformed("has a Private entry without a length and a place");
            }

            int length = ToInteger(place.Operands[0]);
            int offset = ToInteger(place.Operands[1]);
            privateEntries = ReadDict(Window(offset, length, "Private DICT"), "Private DICT");
            if (Find(privateEntries, SubrsOperator) is not null)
            {
                subroutines = ReadIndex(
                    offset + Required(privateEntries, SubrsOperator, "Subrs"), "Local Subr INDEX");
            }
        }

        double? stem = Find(privateEntries, StdVwOperator) is { Operands.Length: > 0 } width && width.Operands[0] > 0
            ? width.Operands[0]
            : null;
        return new FontDict(entries, privateEntries, subroutines, matrix, stem);
    }

    private double[]? Matrix(List<DictEntry> dict)
    {
        if (Find(dict, FontMatrixOperator) is not { } entry)
        {
            return null;
        }

        return entry.Operands.Length == 6 && entry.Operands[0] != 0.0
            ? entry.Operands
            : throw Malformed("has a FontMatrix that is not six numbers");
    }

    /// <summary>One matrix, then another: x' = a·x + c·y + e, y' = b·x + d·y + f.</summary>
    private static double[] Multiply(double[] first, double[] then) =>
    [
        (first[0] * then[0]) + (first[1] * then[2]),
        (first[0] * then[1]) + (first[1] * then[3]),
        (first[2] * then[0]) + (first[3] * then[2]),
        (first[2] * then[1]) + (first[3] * then[3]),
        (first[4] * then[0]) + (first[5] * then[2]) + then[4],
        (first[4] * then[1]) + (first[5] * then[3]) + then[5],
    ];

    private static DictEntry? Find(List<DictEntry> dict, int key) =>
        dict.Find(entry => entry.Operator == key);

    private int Integer(List<DictEntry> dict, int key, int otherwise) =>
        Find(dict, key) is { } entry
            ? entry.Operands.Length > 0 ? ToInteger(entry.Operands[^1]) : throw Malformed("has an entry without a value")
            : otherwise;

    private int Required(List<DictEntry> dict, int key, string name)
    {
        int value = Integer(dict, key, -1);
        return value >= 0 ? value : throw Malformed("says nowhere where its " + name + " is");
    }

    private int ToInteger(double value) =>
        value >= 0 && value <= int.MaxValue && Math.Floor(value) == value
            ? (int)value
            : throw Malformed(FormattableString.Invariant($"gives {value} as a place or a length"));

    private List<DictEntry> ReadDict(ReadOnlyMemory<byte> dict, string name)
    {
        List<DictEntry> entries = [];
        List<double> operands = [];
        ReadOnlySpan<byte> bytes = dict.Span;
        int start = 0;
        int at = 0;
        while (at < bytes.Length)
        {
            int first = bytes[at];
            if (first <= 21)
            {
                int key = first;
                at++;
                if (first == Escape)
                {
                    key = at < bytes.Length ? (Escape << 8) | bytes[at++] : throw EndsInside(name);
                }

                entries.Add(new DictEntry(key, [.. operands], dict[start..at]));
                operands.Clear();
                start = at;
                continue;
            }

            int length = first switch
            {
                28 => 3,
                29 => 5,
                >= 32 and <= 246 => 1,
                >= 247 and <= 254 => 2,
                30 => RealLength(bytes[at..]),
                _ => throw Malformed(FormattableString.Invariant($"has the reserved byte {first} in its {name}")),
            };
            if (length == 0 || at + length > bytes.Length)
            {
                throw EndsInside(name);
            }

            ReadOnlySpan<byte> operand = bytes.Slice(at, length);
            operands.Add(first switch
            {
                28 => BinaryPrimitives.ReadInt16BigEndian(operand[1..]),
                29 => BinaryPrimitives.ReadInt32BigEndian(operand[1..]),
                30 => ReadReal(operand[1..], name),
                <= 246 => first - 139,
                <= 250 => ((first - 247) * 256) + operand[1] + 108,
                _ => (-(first - 251) * 256) - operand[1] - 108,
            });
            at += length;
        }

        return entries;
    }

    /// <summary>How many bytes a decimal takes, up to the half-byte <c>f</c> that ends it; 0 when none does.</summary>
    private static int RealLength(ReadOnlySpan<byte> bytes)
    {
        for (int at = 1; at < bytes.Length; at++)
        {
            if ((bytes[at] & 0x0F) == 0x0F || bytes[at] >> 4 == 0x0F)
            {
                return at + 1;
            }
        }

        return 0;
    }

    private double ReadReal(ReadOnlySpan<byte> bytes, string name)
    {
        Span<char> text = stackalloc char[64];
        int length = 0;
        foreach (byte pair in bytes)
        {
            for (int shift = 4; shift >= 0; shift -= 4)
            {
                int digit = (pair >> shift) & 0x0F;
                string spelled = digit switch
                {
                    < 10 => ((char)('0' + digit)).ToString(),
                    0xA => ".",
                    0xB => "E",
                    0xC => "E-",
                    0xE => "-",
                    0xF => string.Empty,
                    _ => "?",
                };
                if (length + spelled.Length > text.Length)
                {
                    throw Malformed("has a number of more than 64 digits in its " + name);
                }

                spelled.CopyTo(text[length..]);
                length += spelled.Length;
                if (digit == 0xF)
                {
                    shift = -1;
                }
            }
        }

        return double.TryParse(text[..length], NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            && double.IsFinite(value)
            ? value
            : throw Malformed("has a number in its " + name + " that is not one");
    }

    private InvalidOperationException EndsInside(string name) => Malformed("ends inside its " + name);

    private CffIndex ReadIndex(int start, string name)
    {
        int count = Word(start, name);
        if (count == 0)
        {
            return new CffIndex(default, [], start, start + sizeof(ushort));
        }

        int width = Byte(start + 2, name);
        if (width is < 1 or > 4)
        {
            throw Malformed(FormattableString.Invariant($"writes the places of its {name} in {width} bytes"));
        }

        ReadOnlySpan<byte> places = Window(start + 3, (count + 1) * width, name).Span;
        int data = start + 3 + ((count + 1) * width) - 1;
        int[] offsets = new int[count + 1];
        for (int entry = 0; entry <= count; entry++)
        {
            uint place = 0;
            foreach (byte digit in places.Slice(entry * width, width))
            {
                place = (place << 8) | digit;
            }

            // The first is 1 by the format, and each is where the object before it ends.
            if (place > (uint)(_table.Length - data) || place < (entry == 0 ? 1 : (uint)offsets[entry - 1]))
            {
                throw Malformed("has places in its " + name + " that decrease or lie outside the table");
            }

            offsets[entry] = (int)place;
        }

        return new CffIndex(_table[data..], offsets, start, data + offsets[count]);
    }

    private int Byte(int at, string name) => Window(at, 1, name).Span[0];

    private int Word(int at, string name) => BinaryPrimitives.ReadUInt16BigEndian(Window(at, sizeof(ushort), name).Span);

    private ReadOnlyMemory<byte> Window(int at, int length, string name) =>
        at >= 0 && length >= 0 && length <= _table.Length - (long)at
            ? _table.Slice(at, length)
            : throw EndsInside(name);

    private static void AppendInteger(List<byte> dict, int value)
    {
        dict.Add(29);
        dict.AddRange([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
    }

    private static void AppendOperator(List<byte> dict, int key)
    {
        if (key >> 8 == Escape)
        {
            dict.Add(Escape);
        }

        dict.Add((byte)key);
    }

    private static int OffsetWidth(long last) => last switch { <= 0xFF => 1, <= 0xFFFF => 2, <= 0xFF_FFFF => 3, _ => 4 };

    private static int IndexLength(int[] lengths)
    {
        int data = lengths.Sum();
        return lengths.Length == 0 ? 2 : 3 + ((lengths.Length + 1) * OffsetWidth(data + 1L)) + data;
    }

    private static byte[] WriteIndex(byte[][] entries)
    {
        if (entries.Length == 0)
        {
            return [0, 0];
        }

        int data = entries.Sum(static entry => entry.Length);
        int width = OffsetWidth(data + 1L);
        byte[] index = new byte[3 + ((entries.Length + 1) * width) + data];
        BinaryPrimitives.WriteUInt16BigEndian(index, (ushort)entries.Length);
        index[2] = (byte)width;

        int place = 1;
        int at = 3;
        int body = 3 + ((entries.Length + 1) * width);
        for (int entry = 0; entry <= entries.Length; entry++)
        {
            for (int digit = width - 1; digit >= 0; digit--)
            {
                index[at++] = (byte)(place >> (8 * digit));
            }

            if (entry < entries.Length)
            {
                entries[entry].CopyTo(index, body + place - 1);
                place += entries[entry].Length;
            }
        }

        return index;
    }

    /// <summary>The string id the Standard Encoding gives a character code, 0 for a code it leaves free.</summary>
    private static int StandardEncodingString(int code) => code switch
    {
        >= 32 and <= 126 => code - 31,
        >= 161 and <= 175 => code - 65,
        >= 177 and <= 180 => code - 66,
        >= 182 and <= 189 => code - 67,
        191 => 123,
        >= 193 and <= 200 => code - 69,
        202 or 203 => code - 70,
        >= 205 and <= 208 => code - 71,
        225 => 138,
        227 => 139,
        >= 232 and <= 235 => code - 92,
        241 => 144,
        245 => 145,
        >= 248 and <= 251 => code - 102,
        _ => 0,
    };

    /// <summary>What a set of glyphs needs of the program: more glyphs, and the subroutines they call.</summary>
    internal sealed class SubsetUse
    {
        /// <summary>The font index that stands for the global subroutines.</summary>
        internal const int Global = -1;

        /// <summary>The glyphs, those an accented letter is built from among them.</summary>
        internal HashSet<ushort> Glyphs { get; } = [];

        /// <summary>The subroutines, by font dictionary and number.</summary>
        internal HashSet<(int Font, int Index)> Subroutines { get; } = [];
    }

    /// <summary>One entry of a dictionary, with its own bytes: a value that is copied keeps its spelling.</summary>
    private sealed record DictEntry(int Operator, double[] Operands, ReadOnlyMemory<byte> Raw);

    private sealed record FontDict(
        List<DictEntry> Entries,
        List<DictEntry> PrivateEntries,
        CffIndex Subroutines,
        double[]? Matrix,
        double? StandardVerticalStem);
}

/// <summary>One INDEX of a CFF table: a numbered list of byte strings.</summary>
/// <param name="data">The table from the byte before the first object on, which is what the format counts from.</param>
/// <param name="offsets">Where each object begins, and where the last one ends.</param>
/// <param name="start">Where the INDEX begins in the table.</param>
/// <param name="end">Where the next thing after it begins.</param>
internal readonly struct CffIndex(ReadOnlyMemory<byte> data, int[] offsets, int start, int end)
{
    /// <summary>How many objects it holds.</summary>
    internal int Count => offsets is null || offsets.Length == 0 ? 0 : offsets.Length - 1;

    /// <summary>Where it begins in the table.</summary>
    internal int Start => start;

    /// <summary>Where the next thing after it begins.</summary>
    internal int End => end;

    /// <summary>One object's bytes.</summary>
    /// <param name="index">Its number, below <see cref="Count"/>.</param>
    internal ReadOnlyMemory<byte> this[int index] => data[offsets[index]..offsets[index + 1]];
}
