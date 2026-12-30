using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Ir.Tests;

/// <summary>
/// A whole <c>.otf</c> face made in code: nine glyphs whose charstrings are written out below, so that
/// every test of FS-06 §13 and FS-07 §4 with charstring outlines has a font and the tree holds no font
/// file for it. Compiled into each test project that needs one.
/// </summary>
/// <remarks>
/// The letters are plain on purpose. Between them they use a line, a curve, a hint mask, both kinds of
/// subroutine and an accented letter in the old <c>endchar</c> form; the operators one by one are
/// <c>Type2CharstringTests</c>', and whether the reader agrees with other people's was measured on 76
/// real faces (RE-951).
/// </remarks>
internal static class CffFace
{
    /// <summary>The family its <c>name</c> table declares.</summary>
    internal const string Family = "Rendlio Cff";

    /// <summary><c>head.unitsPerEm</c>.</summary>
    internal const ushort UnitsPerEm = 1000;

    /// <summary>The stem of the <c>l</c>, which is also what the Private DICT states as <c>StdVW</c>.</summary>
    internal const int Stem = 90;

    /// <summary>What the characters are, in glyph order; glyph 0 is <c>.notdef</c>.</summary>
    internal const string Characters = "\0 AHOle´é";

    /// <summary>The advance of each glyph.</summary>
    internal static readonly ushort[] Advances = [600, 250, 650, 700, 720, 240, 520, 300, 520];

    /// <summary>The string id of each glyph's name, which an accented letter is looked up by.</summary>
    private static readonly int[] Names = [0, 1, 34, 41, 48, 77, 70, 125, 201];

    /// <summary><c>.notdef</c>: a box with a hole, the hole drawn the other way round.</summary>
    private static readonly byte[] Notdef =
    [
        .. N(600, 50, 0), Rmoveto, .. N(500), Hlineto, .. N(700), Vlineto, .. N(-500), Hlineto,
        .. N(50, -650), Rmoveto, .. N(600, 400, -600), Vlineto, Endchar,
    ];

    /// <summary>The charstrings, in glyph order. The first number of each is the glyph's advance.</summary>
    internal static readonly byte[][] Charstrings =
    [
        Notdef,
        [.. N(250), Endchar],

        // A: a triangle, its last line spelled out though closing would draw it.
        [.. N(650, 20, 0), Rmoveto, .. N(300, 700, 300, -700, -600, 0), Rlineto, Endchar],

        // H: a hint mask over two stems, then an outline out of a global subroutine.
        [.. N(700, 80, Stem, 370, Stem), Vstemhm, Hintmask, 0b1100_0000, .. N(80, 0), Rmoveto, .. N(0 - Bias), Callgsubr, Endchar],

        // O: four curves outside, four inside.
        [
            .. N(720, 40), Hmoveto, .. N(350), Vmoveto,
            .. N(200, 120, 160, 200, 200, 120, -160, -200, -200, -120, -160, -200, -200, -120, 160, 200), Vhcurveto,
            .. N(90, 0), Rmoveto,
            .. N(-140, 80, -120, 150, 150, 80, 120, 140, 140, -80, 120, -150, -150, -80, -120, -140), Vhcurveto,
            Endchar,
        ],

        // l: the stem, out of a local subroutine.
        [.. N(240, 75, 0), Rmoveto, .. N(0 - Bias), Callsubr, Endchar],

        // e: one round shape.
        [.. N(520, 40, 250), Rmoveto, .. N(140, 100, 120, 120, 120, 100, -120, -140), Vhcurveto, Endchar],

        // acute: a slanted bar.
        [.. N(300, 80, 560), Rmoveto, .. N(60, 0, 80, 150, -80, 0), Rlineto, Endchar],

        // eacute: no outline of its own, but "e, and an acute moved by 60 and 20".
        [.. N(520, 60, 20, 'e', 0xC2), Endchar],
    ];

    /// <summary>The first draws the <c>H</c>; nobody calls the second.</summary>
    internal static readonly byte[][] Globals =
    [
        [
            .. N(700, Stem, -300, 280, 300, Stem, -700, -Stem, 320, -280, -320), Vlineto, Return,
        ],
        [.. N(1, 2), Rlineto, Return],
    ];

    /// <summary>The first draws the <c>l</c>; nobody calls the second.</summary>
    internal static readonly byte[][] Locals =
    [
        [.. N(Stem, 740, -Stem), Hlineto, Return],
        [.. N(3, 4), Rlineto, Return],
    ];

    /// <summary>What a subroutine's number is less by in the file, for fewer than 1240 of them.</summary>
    internal const int Bias = 107;

    internal const byte Hstem = 1;
    internal const byte Vmoveto = 4;
    internal const byte Rlineto = 5;
    internal const byte Hlineto = 6;
    internal const byte Vlineto = 7;
    internal const byte Rrcurveto = 8;
    internal const byte Callsubr = 10;
    internal const byte Return = 11;
    internal const byte Endchar = 14;
    internal const byte Hintmask = 19;
    internal const byte Rmoveto = 21;
    internal const byte Hmoveto = 22;
    internal const byte Vstemhm = 23;
    internal const byte Callgsubr = 29;
    internal const byte Vhcurveto = 30;

    /// <summary>Numbers as a charstring and a dictionary both spell them.</summary>
    internal static byte[] N(params int[] values)
    {
        List<byte> bytes = [];
        foreach (int value in values)
        {
            switch (value)
            {
                case >= -107 and <= 107:
                    bytes.Add((byte)(value + 139));
                    break;
                case >= 108 and <= 1131:
                    bytes.AddRange([(byte)(((value - 108) >> 8) + 247), (byte)(value - 108)]);
                    break;
                case >= -1131 and <= -108:
                    bytes.AddRange([(byte)(((-value - 108) >> 8) + 251), (byte)(-value - 108)]);
                    break;
                default:
                    bytes.AddRange([28, (byte)(value >> 8), (byte)value]);
                    break;
            }
        }

        return [.. bytes];
    }

    /// <summary>The whole font file.</summary>
    /// <param name="cff">Its <c>CFF&#160;</c> table; the name-keyed one when none is given.</param>
    /// <param name="capitalA">The glyph its character map gives the letter A, which is 2.</param>
    /// <param name="italicAngle">The slant its <c>post</c> table states, in degrees.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Font(byte[]? cff = null, int capitalA = 2, double italicAngle = 0.0) => Assemble(
        0x4F54544F,
        ("CFF ", cff ?? Table()),
        ("OS/2", Os2()),
        ("cmap", Cmap(capitalA)),
        ("head", Head()),
        ("hhea", Hhea()),
        ("hmtx", [.. Advances.SelectMany(static advance => (byte[])[(byte)(advance >> 8), (byte)advance, 0, 0])]),
        ("maxp", [0, 0, 0x50, 0, 0, (byte)Advances.Length]),
        ("name", Name()),
        ("post", Post(italicAngle)));

    /// <summary>The name-keyed <c>CFF&#160;</c> table.</summary>
    /// <param name="charstrings">Its charstrings; this face's own when none are given.</param>
    /// <param name="locals">Its local subroutines; this face's own when none are given.</param>
    /// <param name="fontMatrix">The operands of a FontMatrix, already spelled, or nothing.</param>
    /// <param name="charset">
    /// Its charset; the list of this face's own names when none is given, and an empty one for a program
    /// that states no charset, which then has the format's own first one.
    /// </param>
    /// <returns>The bytes.</returns>
    internal static byte[] Table(
        byte[][]? charstrings = null, byte[][]? locals = null, byte[]? fontMatrix = null, byte[]? charset = null)
    {
        charstrings ??= Charstrings;
        charset ??= [0, .. Names[1..].SelectMany(static name => (byte[])[(byte)(name >> 8), (byte)name])];
        byte[] privateDict = Private(locals ?? Locals, out int privateLength);

        return Laid(
            at =>
            [
                .. fontMatrix is null ? (byte[])[] : [.. fontMatrix, 12, 7],
                .. charset.Length == 0 ? (byte[])[] : [.. Offset(at[0]), 15], .. Offset(at[1]), 17,
                .. Offset(privateLength), .. Offset(at[2]), 18,
            ],
            charset,
            Index(charstrings),
            privateDict);
    }

    /// <summary>
    /// The same glyphs CID-keyed, as a CJK face is: glyph <c>g</c> has the id <c>10·g</c>, and the glyphs
    /// from 5 on belong to a second font dictionary with other local subroutines.
    /// </summary>
    /// <param name="fdSelectOfEach">Whether the font dictionary is listed for each glyph and not for ranges.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] CidTable(bool fdSelectOfEach = false)
    {
        byte[] charset = [0, .. Enumerable.Range(1, Charstrings.Length - 1).SelectMany(static gid => (byte[])[0, (byte)(gid * 10)])];
        byte[] fdSelect = fdSelectOfEach
            ? [0, .. Enumerable.Range(0, Charstrings.Length).Select(static gid => (byte)(gid < 5 ? 0 : 1))]
            : [3, 0, 2, 0, 0, 0, 0, 5, 1, 0, (byte)Charstrings.Length];
        byte[] first = Private([[Return]], out int firstLength);
        byte[] second = Private(Locals, out int secondLength);

        // An accented letter in the old form names letters, and a CID-keyed face has no names.
        byte[][] charstrings = [.. Charstrings[..^1], Charstrings[6]];

        return Laid(
            at =>
            [
                .. N(391, 392, 0), 12, 30, .. Offset(at[0]), 15, .. Offset(at[2]), 17,
                .. Offset(at[5]), 12, 36, .. Offset(at[1]), 12, 37,
            ],
            charset,
            fdSelect,
            Index(charstrings),
            first,
            second,
            (Func<int[], byte[]>)(at => Index(
                [.. Offset(firstLength), .. Offset(at[3]), 18],
                [.. Offset(secondLength), .. Offset(at[4]), 18])));
    }

    /// <summary>A table: the four structures every one begins with, then parts whose places the dictionaries state.</summary>
    private static byte[] Laid(Func<int[], byte[]> top, params object[] parts)
    {
        int[] at = new int[parts.Length];
        byte[][] written = [];
        byte[] head = [];

        // Twice: an offset is written in the five-byte form, so the second time everything is where the
        // first time said it would be.
        for (int round = 0; round < 2; round++)
        {
            head =
            [
                1, 0, 4, 4,
                .. Index(Encoding.ASCII.GetBytes("RendlioCff")),
                .. Index(top(at)),
                .. Index(Encoding.ASCII.GetBytes("Adobe"), Encoding.ASCII.GetBytes("Japan1")),
                .. Index(Globals),
            ];
            written = [.. parts.Select(part => part as byte[] ?? ((Func<int[], byte[]>)part)(at))];
            int next = head.Length;
            for (int index = 0; index < written.Length; index++)
            {
                at[index] = next;
                next += written[index].Length;
            }
        }

        return [.. head, .. written.SelectMany(static part => part)];
    }

    private static byte[] Private(byte[][] locals, out int length)
    {
        byte[] stem = [.. N(Stem), 11];
        length = stem.Length + 6;
        return [.. stem, .. Offset(length), 19, .. Index(locals)];
    }

    private static byte[] Offset(int value) => [29, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static byte[] Index(params byte[][] entries)
    {
        List<byte> index = [(byte)(entries.Length >> 8), (byte)entries.Length, 2];
        int place = 1;
        index.AddRange([0, 1]);
        foreach (byte[] entry in entries)
        {
            place += entry.Length;
            index.AddRange([(byte)(place >> 8), (byte)place]);
        }

        return [.. index, .. entries.SelectMany(static entry => entry)];
    }

    private static byte[] Head()
    {
        byte[] head = new byte[54];
        head[1] = 1;
        Write(head, 12, 0x5F0F);
        Write(head, 14, 0x3CF5);
        Write(head, 18, UnitsPerEm);
        Write(head, 36, 20);
        Write(head, 38, 0);
        Write(head, 40, 680);
        Write(head, 42, 750);
        return head;
    }

    private static byte[] Hhea()
    {
        byte[] hhea = new byte[36];
        hhea[1] = 1;
        Write(hhea, 4, 800);
        Write(hhea, 6, -200);
        Write(hhea, 34, Advances.Length);
        return hhea;
    }

    private static byte[] Os2()
    {
        byte[] os2 = new byte[96];
        Write(os2, 0, 4);
        Write(os2, 4, 400);
        Write(os2, 26, 50);
        Write(os2, 28, 250);
        Write(os2, 62, 0x0040);
        Write(os2, 74, 800);
        Write(os2, 76, 200);
        Write(os2, 86, 500);
        Write(os2, 88, 700);
        return os2;
    }

    private static byte[] Post(double italicAngle)
    {
        byte[] post = new byte[32];
        post[1] = 3;
        BinaryPrimitives.WriteInt32BigEndian(post.AsSpan(4), (int)(italicAngle * 65536.0));
        Write(post, 8, -100);
        Write(post, 10, 50);
        return post;
    }

    private static byte[] Cmap(int capitalA)
    {
        // Format 12, one group for each character: the simplest subtable there is.
        (int Character, int Gid)[] mapped =
        [
            .. Characters.Select((character, gid) => ((int)character, character == 'A' ? capitalA : gid))
                .Skip(1).OrderBy(static pair => pair.Item1),
        ];
        byte[] cmap = new byte[12 + 16 + (12 * mapped.Length)];
        Write(cmap, 2, 1);
        Write(cmap, 4, 3);
        Write(cmap, 6, 10);
        Write(cmap, 10, 12);
        Write(cmap, 12, 12);
        Write(cmap, 18, 16 + (12 * mapped.Length));
        Write(cmap, 26, mapped.Length);
        for (int group = 0; group < mapped.Length; group++)
        {
            Write(cmap, 30 + (12 * group), mapped[group].Character);
            Write(cmap, 34 + (12 * group), mapped[group].Character);
            Write(cmap, 38 + (12 * group), mapped[group].Gid);
        }

        return cmap;
    }

    private static byte[] Name()
    {
        (int Id, string Text)[] names = [(1, Family), (2, "Regular"), (4, Family), (6, "RendlioCff-Regular")];
        byte[] name = new byte[6 + (12 * names.Length)];
        Write(name, 2, names.Length);
        Write(name, 4, name.Length);
        List<byte> text = [];
        for (int record = 0; record < names.Length; record++)
        {
            byte[] utf16 = Encoding.BigEndianUnicode.GetBytes(names[record].Text);
            int at = 6 + (12 * record);
            Write(name, at, 3);
            Write(name, at + 2, 1);
            Write(name, at + 4, 1033);
            Write(name, at + 6, names[record].Id);
            Write(name, at + 8, utf16.Length);
            Write(name, at + 10, text.Count);
            text.AddRange(utf16);
        }

        return [.. name, .. text];
    }

    private static void Write(byte[] table, int at, int value) =>
        BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(at), unchecked((short)value));

    private static byte[] Assemble(uint version, params (string Tag, byte[] Bytes)[] tables)
    {
        int next = 12 + (16 * tables.Length);
        List<byte> directory = [(byte)(version >> 24), (byte)(version >> 16), (byte)(version >> 8), (byte)version, 0, (byte)tables.Length, 0, 0, 0, 0, 0, 0];
        List<byte> body = [];
        foreach ((string tag, byte[] bytes) in tables)
        {
            directory.AddRange(Encoding.ASCII.GetBytes(tag));
            directory.AddRange([0, 0, 0, 0, .. Offset(next + body.Count)[1..], .. Offset(bytes.Length)[1..]]);
            body.AddRange(bytes);
            body.AddRange(new byte[-bytes.Length & 3]);
        }

        return [.. directory, .. body];
    }
}
