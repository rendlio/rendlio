using System.Globalization;
using System.Text;

namespace Rendlio.Ir.Tests;

/// <summary>
/// The outlines of an <c>.otf</c> face, read by <see cref="SfntGlyphOutlines"/> out of its
/// <c>CFF&#160;</c> table: what each operator draws, what a damaged table does, and what a subset keeps.
/// </summary>
/// <remarks>
/// Every expected path is worked out by hand from the operator's definition in Adobe Technical Note 5177.
/// That the reader also agrees with another program was measured once, on 128,761 glyphs of 76 real faces
/// against fontTools, name-keyed and CID-keyed, without a difference (RE-951).
/// </remarks>
public sealed class CffOutlineTests
{
    private const string Provenance = "Where the bytes came from.";

    [Theory]
    [InlineData(0, "M 50 0;L 550 0;L 550 700;L 50 700;Z;M 100 50;L 100 650;L 500 650;L 500 50;Z;")]
    [InlineData(1, "")]
    [InlineData(2, "M 20 0;L 320 700;L 620 0;Z;")]
    [InlineData(3, "M 80 0;L 80 700;L 170 700;L 170 400;L 450 400;L 450 700;L 540 700;L 540 0;L 450 0;L 450 320;L 170 320;L 170 0;Z;")]
    [InlineData(5, "M 75 0;L 165 0;L 165 740;L 75 740;Z;")]
    [InlineData(6, "M 40 250;C 40 390 140 510 260 510;C 380 510 480 390 480 250;Z;")]
    [InlineData(7, "M 80 560;L 140 560;L 220 710;L 140 710;Z;")]
    public void A_glyph_is_drawn_as_its_charstring_says(int gid, string expected) =>
        Assert.Equal(expected, Draw(Open(CffFace.Font()), gid));

    [Fact]
    public void An_accented_letter_in_the_old_form_is_the_letter_and_the_moved_accent()
    {
        SfntGlyphOutlines face = Open(CffFace.Font());

        Assert.Equal(Draw(face, 6) + "M 140 580;L 200 580;L 280 730;L 200 730;Z;", Draw(face, 8));
    }

    [Fact]
    public void A_CID_keyed_face_draws_each_glyph_with_the_subroutines_of_its_own_font_dictionary()
    {
        // The l calls local subroutine 0. In the first dictionary that one draws nothing, so the wrong
        // dictionary would leave the glyph empty.
        SfntGlyphOutlines names = Open(CffFace.Font());
        SfntGlyphOutlines cids = Open(CffFace.Font(CffFace.CidTable()));

        for (int gid = 0; gid < 8; gid++)
        {
            Assert.Equal(Draw(names, gid), Draw(cids, gid));
        }
    }

    [Fact]
    public void A_page_size_scales_the_design_units_and_turns_y_down()
    {
        IReadOnlyList<IrPathSeg>? path = Open(CffFace.Font()).Outline(5, 10.0);

        Assert.NotNull(path);
        Assert.Equal([0.75, 0.0], path[0].Args);
        Assert.Equal([1.65, -7.4], path[2].Args);
    }

    /// <summary>The operators, each on its own after a move to (100, 100).</summary>
    public static TheoryData<string, byte[], string> Operators() => new()
    {
        { "hlineto, turn about", [.. N(10, 20, 30), CffFace.Hlineto], "L 110 100;L 110 120;L 140 120;" },
        { "vlineto, turn about", [.. N(10, 20, 30), CffFace.Vlineto], "L 100 110;L 120 110;L 120 140;" },
        { "rrcurveto twice", [.. N(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12), CffFace.Rrcurveto], "C 101 102 104 106 109 112;C 116 120 125 130 136 142;" },
        { "hhcurveto with a step across", [.. N(5, 10, 20, 30, 40), 27], "C 110 105 130 135 170 135;" },
        { "hhcurveto twice", [.. N(10, 20, 30, 40, 1, 2, 3, 4), 27], "C 110 100 130 130 170 130;C 171 130 173 133 177 133;" },
        { "vvcurveto with a step across", [.. N(5, 10, 20, 30, 40), 26], "C 105 110 125 140 125 180;" },
        { "hvcurveto, the last with a step across", [.. N(10, 20, 30, 40, 1, 2, 3, 4, 5), 31], "C 110 100 130 130 130 170;C 130 171 132 174 136 179;" },
        { "vhcurveto with a step across", [.. N(10, 20, 30, 40, 5), 30], "C 100 110 120 140 160 145;" },
        { "rcurveline", [.. N(1, 2, 3, 4, 5, 6, 7, 8), 24], "C 101 102 104 106 109 112;L 116 120;" },
        { "rlinecurve", [.. N(7, 8, 1, 2, 3, 4, 5, 6), 25], "L 107 108;C 108 110 111 114 116 120;" },
        { "flex", [.. N(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 50), 12, 35], "C 101 102 104 106 109 112;C 116 120 125 130 136 142;" },
        { "hflex", [.. N(1, 2, 3, 4, 5, 6, 7), 12, 34], "C 101 100 103 103 107 103;C 112 103 118 100 125 100;" },
        { "hflex1", [.. N(1, 2, 3, 4, 5, 6, 7, 8, 9), 12, 36], "C 101 102 104 106 109 106;C 115 106 122 114 131 100;" },
        { "flex1, wider than high", [.. N(10, 1, 10, 1, 10, 1, 10, 1, 10, 1, 7), 12, 37], "C 110 101 120 102 130 103;C 140 104 150 105 157 100;" },
        { "flex1, higher than wide", [.. N(1, 10, 1, 10, 1, 10, 1, 10, 1, 10, 7), 12, 37], "C 101 110 102 120 103 130;C 104 140 105 150 100 157;" },
        { "a number in 16.16", [255, 0, 1, 0x80, 0, .. N(2), CffFace.Rlineto], "L 101.5 102;" },
        { "a number of two bytes", [28, 0x01, 0xF4, .. N(-300), CffFace.Rlineto], "L 600 -200;" },
        { "add, sub, div, mul, neg", [.. N(7, 3), 12, 10, .. N(9, 4), 12, 11, .. N(3), 12, 24, 12, 14, .. N(30, 4), 12, 12, CffFace.Rrcurveto, .. N(30, 4), 12, 12, .. N(2), CffFace.Rlineto], "L 107.5 102;" },
        { "exch, dup, index, drop, abs", [.. N(1, -2), 12, 28, 12, 9, 12, 27, .. N(1), 12, 29, 12, 18, 12, 18, CffFace.Rlineto], "L 98 101;" },
        { "roll", [.. N(1, 2, 3, 4, 4, 1), 12, 30, CffFace.Rlineto], "L 104 101;L 106 104;" },
        { "put, get, ifelse, eq, not, and, or, sqrt", [.. N(16), 12, 26, .. N(3), 12, 20, .. N(3), 12, 21, .. N(5, 6, 1, 1), 12, 15, 12, 5, .. N(1), 12, 3, .. N(1), 12, 4, .. N(2), 12, 22, CffFace.Rlineto], "L 104 105;" },
    };

    [Theory]
    [MemberData(nameof(Operators))]
    public void An_operator_draws_what_its_definition_says(string name, byte[] code, string expected)
    {
        byte[] charstring = [.. N(100, 100), CffFace.Rmoveto, .. code, CffFace.Endchar];

        Assert.True(Draw(With(charstring), 1) == "M 100 100;" + expected + "Z;", name + ": " + Draw(With(charstring), 1));
    }

    [Fact]
    public void A_width_before_the_first_operator_is_no_part_of_the_outline()
    {
        string plain = Draw(With([.. N(100, 100), CffFace.Rmoveto, .. N(10, 20), CffFace.Rlineto, CffFace.Endchar]), 1);

        Assert.Equal(plain, Draw(With([.. N(500, 100, 100), CffFace.Rmoveto, .. N(10, 20), CffFace.Rlineto, CffFace.Endchar]), 1));
        Assert.Equal(plain, Draw(With([.. N(500, 1, 2), CffFace.Hstem, .. N(100, 100), CffFace.Rmoveto, .. N(10, 20), CffFace.Rlineto, CffFace.Endchar]), 1));
    }

    [Fact]
    public void Stems_that_stand_before_a_hint_mask_make_it_longer()
    {
        // Nine stems need two bytes of mask. Read as one, the second byte would be run as an operator.
        byte[] charstring =
        [
            .. N(1, 2, 1, 2, 1, 2, 1, 2), CffFace.Vstemhm, .. N(1, 2, 1, 2, 1, 2, 1, 2, 1, 2), CffFace.Hintmask, 0xFF, 0x80,
            .. N(100, 100), CffFace.Rmoveto, .. N(10, 20), CffFace.Rlineto, CffFace.Endchar,
        ];

        Assert.Equal("M 100 100;L 110 120;Z;", Draw(With(charstring), 1));
    }

    [Fact]
    public void The_em_is_the_scale_unless_the_face_states_another_matrix()
    {
        // 0.000999 is a rounded 0.001 and means the em; 0.002 does not, and doubles every glyph.
        byte[] rounded = Matrix(0x0A, 0x00, 0x09, 0x99, 0x95, 0xFF);
        byte[] doubled = Matrix(0x0A, 0x00, 0x2F);

        string plain = Draw(Open(CffFace.Font()), 5);
        Assert.Equal(plain, Draw(Open(CffFace.Font(CffFace.Table(fontMatrix: rounded))), 5));
        Assert.Equal("M 150 0;L 330 0;L 330 1480;L 150 1480;Z;", Draw(Open(CffFace.Font(CffFace.Table(fontMatrix: doubled))), 5));
    }

    [Theory]
    [InlineData("a subroutine that calls itself")]
    [InlineData("a million operators")]
    [InlineData("a subroutine that is not there")]
    [InlineData("a random number")]
    [InlineData("a division by zero")]
    [InlineData("too few numbers")]
    [InlineData("a letter the Standard Encoding does not have")]
    public void A_charstring_that_cannot_be_run_is_refused_with_a_sentence(string what)
    {
        byte[] self = [.. N(-CffFace.Bias), CffFace.Callsubr];
        byte[] thousand = [.. Enumerable.Repeat(self, 1000).SelectMany(static call => call)];
        (byte[] charstring, byte[][] locals, string says) = what switch
        {
            "a subroutine that calls itself" => (self, (byte[][])[self], "more than 10 deep"),
            "a million operators" => (Calls(0), [.. Enumerable.Range(1, 9).Select(Calls), [.. thousand[..0], CffFace.Return]], "operators"),
            "a subroutine that is not there" => ([.. N(5), CffFace.Callsubr], CffFace.Locals, "does not hold"),
            "a random number" => ([12, 23], CffFace.Locals, "12 23"),
            "a division by zero" => ([.. N(1, 0), 12, 12], CffFace.Locals, "zero"),
            "too few numbers" => ([.. N(1), CffFace.Rmoveto], CffFace.Locals, "too few"),
            _ => ([.. N(0, 0, 200, 201), CffFace.Endchar], CffFace.Locals, "Standard Encoding"),
        };
        SfntGlyphOutlines face = Open(CffFace.Font(CffFace.Table(Nine(charstring), locals)));

        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => face.Outline(1, 10.0));

        Assert.Contains(says, refused.Message, StringComparison.Ordinal);
        Assert.EndsWith(Provenance, refused.Message, StringComparison.Ordinal);

        // A subroutine that calls the next one 200 times: nine levels of them are 200^9 calls.
        static byte[] Calls(int next) =>
            [.. Enumerable.Repeat((byte[])[.. N(next - CffFace.Bias), CffFace.Callsubr], 200).SelectMany(static call => call), CffFace.Return];
    }

    [Fact]
    public void A_damaged_table_is_refused_and_never_read_past_its_end()
    {
        // Cut off at each length, and with each byte changed in three ways, both kinds of face: every
        // glyph is drawn or refused by the one exception a caller is told about.
        foreach (byte[] table in new[] { CffFace.Table(), CffFace.CidTable() })
        {
            for (int length = 0; length < table.Length; length++)
            {
                Survive(table[..length]);
            }

            for (int at = 0; at < table.Length; at++)
            {
                foreach (byte change in (byte[])[0x01, 0x80, 0xFF])
                {
                    byte[] damaged = [.. table];
                    damaged[at] ^= change;
                    Survive(damaged);
                }
            }
        }

        static void Survive(byte[] table)
        {
            try
            {
                SfntGlyphOutlines face = Open(CffFace.Font(table));
                for (int gid = 0; gid < face.GlyphCount; gid++)
                {
                    face.Outline((ushort)gid, 10.0);
                }

                CffFontProgram.Read(table, Provenance).Subset([0, 3, 8]);
            }
            catch (InvalidOperationException refused)
            {
                Assert.EndsWith(Provenance, refused.Message, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_subset_draws_what_it_keeps_and_nothing_else_at_the_same_ids(bool cid)
    {
        byte[] table = cid ? CffFace.CidTable() : CffFace.Table();
        var program = CffFontProgram.Read(table, Provenance);

        byte[] subset = program.Subset([0, 3, 5]);

        Assert.Equal(cid, program.IsCidKeyed);
        Assert.True(subset.Length < table.Length, $"{subset.Length} bytes of {table.Length}");
        Assert.Equal(subset, program.Subset([0, 3, 5]));
        SfntGlyphOutlines before = Open(CffFace.Font(table));
        SfntGlyphOutlines after = Open(CffFace.Font(subset));
        for (int gid = 0; gid < before.GlyphCount; gid++)
        {
            Assert.Equal(gid is 0 or 3 or 5 ? Draw(before, gid) : string.Empty, Draw(after, gid));
        }

        Assert.Equal(CffFace.Stem, after.StandardVerticalStem);
    }

    [Fact]
    public void A_subset_with_an_accented_letter_keeps_the_letters_it_is_built_from()
    {
        SfntGlyphOutlines after = Open(CffFace.Font(CffFontProgram.Read(CffFace.Table(), Provenance).Subset([0, 8])));

        Assert.Equal(Draw(Open(CffFace.Font()), 8), Draw(after, 8));
        Assert.Equal(string.Empty, Draw(after, 3));
    }

    /// <summary>
    /// The ways a program lists its glyphs' names beside one for each: ranges with a count of one byte and
    /// of two, some of one glyph and some of three. The e is glyph 6 and the acute glyph 7 in all of them.
    /// </summary>
    public static TheoryData<byte[]> Charsets() =>
    [
        [1, 0, 1, 1, 0, 41, 2, 0, 70, 0, 0, 125, 1],
        [2, 0, 1, 0, 1, 0, 41, 0, 2, 0, 70, 0, 0, 0, 125, 0, 1],
    ];

    [Theory]
    [MemberData(nameof(Charsets))]
    public void Names_in_ranges_find_the_parts_of_an_accented_letter_before_and_after_a_subset(byte[] charset)
    {
        string expected = Draw(Open(CffFace.Font()), 8);
        byte[] table = CffFace.Table(charset: charset);

        byte[] subset = CffFontProgram.Read(table, Provenance).Subset([0, 8]);

        Assert.Equal(expected, Draw(Open(CffFace.Font(table)), 8));
        Assert.Equal(expected, Draw(Open(CffFace.Font(subset)), 8));
        Assert.True(subset.AsSpan().IndexOf(charset) > 0, "the list goes into the subset as it stands");
    }

    [Fact]
    public void A_face_that_states_no_charset_has_the_formats_own_before_and_after_a_subset()
    {
        // ISOAdobe: a glyph's name has the number of the glyph, so the e is glyph 70 and the acute glyph 125.
        byte[][] charstrings = [.. Enumerable.Repeat((byte[])[CffFace.Endchar], 126)];
        charstrings[1] = CffFace.Charstrings[8];
        charstrings[70] = CffFace.Charstrings[6];
        charstrings[125] = CffFace.Charstrings[7];
        byte[] table = CffFace.Table(charstrings, charset: []);

        byte[] subset = CffFontProgram.Read(table, Provenance).Subset([0, 1]);

        string expected = Draw(Open(CffFace.Font()), 8);
        Assert.Equal(expected, Draw(Open(CffFace.Font(table)), 1));
        Assert.Equal(expected, Draw(Open(CffFace.Font(subset)), 1));
    }

    [Fact]
    public void A_font_dictionary_listed_for_each_glyph_is_read_and_kept_like_one_listed_for_ranges()
    {
        byte[] table = CffFace.CidTable(fdSelectOfEach: true);
        SfntGlyphOutlines ranges = Open(CffFace.Font(CffFace.CidTable()));
        SfntGlyphOutlines each = Open(CffFace.Font(table));
        SfntGlyphOutlines subset = Open(CffFace.Font(CffFontProgram.Read(table, Provenance).Subset([0, 3, 5])));

        for (int gid = 0; gid < CffFace.Charstrings.Length; gid++)
        {
            Assert.Equal(Draw(ranges, gid), Draw(each, gid));
            Assert.Equal(gid is 0 or 3 or 5 ? Draw(ranges, gid) : string.Empty, Draw(subset, gid));
        }
    }

    [Fact]
    public void What_a_caller_gets_wrong_is_refused_by_name_and_a_glyph_past_the_program_with_a_sentence()
    {
        var program = CffFontProgram.Read(CffFace.Table(), Provenance);

        Assert.Equal("provenance", Assert.Throws<ArgumentNullException>(() => CffFontProgram.Read(CffFace.Table(), null!)).ParamName);
        Assert.Equal("retainedGids", Assert.Throws<ArgumentNullException>(() => program.Subset(null!)).ParamName);
        InvalidOperationException past = Assert.Throws<InvalidOperationException>(() => program.Subset([0, (ushort)program.GlyphCount]));
        Assert.Contains("glyph 9 was asked for", past.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_CID_keyed_subset_maps_every_id_to_the_glyph_of_that_number()
    {
        // ISO 32000-1 §9.7.4.2 looks a PDF code up in the charset, and FS-07 §4 writes glyph ids as
        // codes. The source's charset has 10·g; the subset's is format 2 with the one range 1 to 8, in
        // the Adobe-Identity collection.
        byte[] subset = CffFontProgram.Read(CffFace.CidTable(), Provenance).Subset([0, 3]);

        Assert.True(subset.AsSpan().IndexOf((ReadOnlySpan<byte>)[2, 0, 1, 0, 7]) > 0);
        Assert.True(subset.AsSpan().IndexOf("AdobeIdentity"u8) > 0);
    }

    private static byte[] N(params int[] values) => CffFace.N(values);

    /// <summary>A FontMatrix of one scale, whose decimal is spelled by the bytes given.</summary>
    private static byte[] Matrix(params byte[] scale) => [30, .. scale, .. N(0, 0), 30, .. scale, .. N(0, 0)];

    /// <summary>This face with another charstring as glyph 1.</summary>
    private static SfntGlyphOutlines With(byte[] charstring) => Open(CffFace.Font(CffFace.Table(Nine(charstring))));

    private static byte[][] Nine(byte[] charstring) => [CffFace.Charstrings[0], charstring, .. CffFace.Charstrings[2..]];

    private static SfntGlyphOutlines Open(byte[] font)
    {
        Assert.True(SfntGlyphOutlines.TryRead(font, Provenance, out SfntGlyphOutlines? face));
        return face;
    }

    /// <summary>One glyph in design units, y up again, as text.</summary>
    private static string Draw(SfntGlyphOutlines face, int gid)
    {
        var text = new StringBuilder();
        foreach (IrPathSeg segment in face.Outline((ushort)gid, face.UnitsPerEm) ?? [])
        {
            text.Append(segment.Cmd);
            for (int at = 0; at < segment.Args.Length; at++)
            {
                double value = at % 2 == 0 ? segment.Args[at] : 0.0 - segment.Args[at];
                text.Append(' ').Append(Math.Round(value, 6).ToString(CultureInfo.InvariantCulture));
            }

            text.Append(';');
        }

        return text.ToString();
    }
}
