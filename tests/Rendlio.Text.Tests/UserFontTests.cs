using System.Buffers.Binary;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Ir.Tests;

namespace Rendlio.Text.Tests;

/// <summary>
/// Fonts a user brings along: an <c>.otf</c> one is drawn, measured and embedded like any other
/// (FS-06 §13 rule 7, §11.3), a damaged one costs a warning and not the document (§1), and what the PDF
/// says of a font is what the font says of itself (§11.6).
/// </summary>
public sealed class UserFontTests
{
    /// <summary>
    /// The bundled faces and what fontTools, which shares no code with this tree, reads out of them:
    /// box, slant, height, depth, capitals, and the ink halfway up the <c>l</c>.
    /// </summary>
    public static TheoryData<string, int[], double, int, int, int, int> BundledFacts() => new()
    {
        { "Caladea-Bold", [-343, -220, 1306, 961], 0.0, 900, -250, 667, 142 },
        { "Caladea-BoldItalic", [-288, -220, 1303, 965], -9.0, 900, -250, 667, 140 },
        { "Caladea-Italic", [-249, -222, 1165, 942], -9.0, 900, -250, 667, 86 },
        { "Caladea-Regular", [-313, -222, 1199, 936], 0.0, 900, -250, 667, 85 },
        { "Carlito-Bold", [-1027, -558, 2385, 2088], 0.0, 1950, -550, 1328, 254 },
        { "Carlito-BoldItalic", [-883, -554, 2329, 2088], -7.0, 1950, -550, 1328, 250 },
        { "Carlito-Italic", [-872, -532, 2276, 2078], -7.0, 1950, -550, 1314, 172 },
        { "Carlito-Regular", [-1002, -529, 2351, 2078], 0.0, 1950, -550, 1314, 176 },
        { "Gelasio-Bold", [-551, -626, 3039, 2506], 0.0, 1900, -700, 1419, 306 },
        { "Gelasio-Italic", [-570, -635, 2845, 2397], -8.5, 1900, -700, 1419, 192 },
        { "Gelasio-Regular", [-536, -620, 2707, 2593], 0.0, 1900, -700, 1419, 184 },
        { "LiberationMono-Regular", [-987, -615, 1521, 2009], 0.0, 1705, -615, 1349, 180 },
        { "LiberationSans-Bold", [-987, -771, 2671, 2116], 0.0, 1854, -434, 1409, 281 },
        { "LiberationSans-Regular", [-1114, -621, 2666, 2007], 0.0, 1854, -434, 1409, 180 },
        { "LiberationSerif-Italic", [-1114, -621, 2635, 2009], -16.3330078125, 1825, -443, 1341, 166 },
        { "LiberationSerif-Regular", [-1114, -621, 2618, 2010], 0.0, 1825, -443, 1341, 166 },
        { "Selawik-Bold", [-875, -674, 2484, 2013], 0.0, 2027, -431, 1434, 316 },
        { "Selawik-Regular", [-800, -617, 2402, 1976], 0.0, 2027, -431, 1434, 164 },
    };

    [Theory]
    [MemberData(nameof(BundledFacts))]
    public void The_descriptor_facts_are_the_faces_own(
        string face, int[] box, double angle, int ascent, int descent, int capHeight, int stem)
    {
        FontDescriptorFacts facts = Facts(BundledFonts.Faces.Single(
            bundled => bundled.ResourceName.EndsWith("." + face + ".ttf", StringComparison.Ordinal)).ReadBytes());

        facts.ShouldBe(new FontDescriptorFacts(
            IsCff: false, box[0], box[1], box[2], box[3], angle, ascent, descent, capHeight, stem));
    }

    [Fact]
    public void An_otf_face_states_its_stem_and_says_that_it_is_one() =>
        Facts(CffFace.Font()).ShouldBe(new FontDescriptorFacts(
            IsCff: true, 20, 0, 680, 750, 0.0, 800, -200, 700, CffFace.Stem));

    [Fact]
    public void A_face_without_Latin_letters_states_no_cap_height_and_an_unknown_stem()
    {
        // The synthetic TrueType face maps one letter that is neither an l, an I nor an H, and its OS/2
        // table is cut back to version 1, which knows no cap height.
        byte[] face = SubsetFaces.TrueType();
        face = SyntheticSfnt.PatchUInt16(face, SyntheticSfnt.TableOffset(face, "OS/2"), 1);

        FontDescriptorFacts facts = Facts(face);

        facts.CapHeight.ShouldBeNull();
        facts.StemV.ShouldBe(0);
    }

    [Theory]
    [InlineData(810, -190, 810, -190)]
    [InlineData(0, -190, 905, -310)]
    [InlineData(810, 0, 905, -310)]
    [InlineData(-810, 190, 905, -310)]
    public void Height_and_depth_are_those_the_line_height_is_made_of(int ascender, int descender, int ascent, int descent)
    {
        // FS-06 §5 rule 2: an hhea table with no height or no depth is not believed, and the two of OS/2 are
        // taken together. The descriptor and the rows of the page have to say the same of one font.
        byte[] face = SubsetFaces.TrueType();
        int hhea = SyntheticSfnt.TableOffset(face, "hhea");
        int os2 = SyntheticSfnt.TableOffset(face, "OS/2");
        foreach ((int at, int value) in new[] { (hhea + 4, ascender), (hhea + 6, descender), (os2 + 74, 905), (os2 + 76, 310) })
        {
            face = SyntheticSfnt.PatchUInt16(face, at, value & 0xFFFF);
        }

        FontDescriptorFacts facts = Facts(face);
        FontMetrics line = FontMeasurement.ReadMetrics(Resolved(face));

        facts.Ascent.ShouldBe(ascent);
        facts.Descent.ShouldBe(descent);
        (line.Ascent * SubsetFaces.UnitsPerEm).ShouldBe(facts.Ascent, 1e-9);
        (-line.Descent * SubsetFaces.UnitsPerEm).ShouldBe(facts.Descent, 1e-9);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 650)]
    [InlineData(4, 0)]
    public void Capitals_the_face_states_no_height_of_are_measured_on_the_H(int os2Version, int stated)
    {
        // A version 1 table has no such field, whatever stands behind it, and 0 is no height. The H of this
        // face is 700 high.
        byte[] face = CffFace.Font();
        int os2 = SyntheticSfnt.TableOffset(face, "OS/2");
        face = SyntheticSfnt.PatchUInt16(face, os2, os2Version);
        face = SyntheticSfnt.PatchUInt16(face, os2 + 88, stated);

        Facts(face).CapHeight.ShouldBe(700);
    }

    [Fact]
    public void An_otf_font_in_the_fonts_folder_is_found_shaped_and_embedded()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With("face.otf", CffFace.Font());
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        ShapedLine line = run.ShapeText("HAl", CffFace.Family);

        run.Resolver.GetFace(0).Source.ShouldBe(FontSource.UserDir);
        run.Report.Warnings.ShouldBeEmpty();
        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.Glyphs.Select(static glyph => (int)glyph.Gid).ShouldBe([3, 2, 5]);
        op.Glyphs[0].AdvPt.ShouldBe(CffFace.Advances[3] * op.SizePt / CffFace.UnitsPerEm, 1e-9);

        FontSubset subset = new FontSubsetter(run.Resolver, run.Builder).SubsetAll(run.Shaper.Usage, TestLocations.Cell).ShouldHaveSingleItem();

        // Still an .otf file, with the outlines that were drawn and no others, at their own ids.
        BinaryPrimitives.ReadUInt32BigEndian(subset.SubsetBytes.Span).ShouldBe(SyntheticSfnt.OpenTypeCffVersion);
        SfntGlyphOutlines.TryRead(subset.SubsetBytes, "The subset.", out SfntGlyphOutlines? after).ShouldBeTrue();
        SfntGlyphOutlines.TryRead(CffFace.Font(), "The face.", out SfntGlyphOutlines? before).ShouldBeTrue();
        for (ushort gid = 0; gid < CffFace.Advances.Length; gid++)
        {
            int drawn = after.ShouldNotBeNull().Outline(gid, 10.0)?.Count ?? 0;
            drawn.ShouldBe(gid is 0 or 2 or 3 or 5 ? before.ShouldNotBeNull().Outline(gid, 10.0)?.Count ?? 0 : 0, $"glyph {gid}");
        }
    }

    /// <summary>What is wrong with a file, and how a good one is made into it.</summary>
    public static TheoryData<string> Damages() =>
    [
        "unitsPerEm is 0",
        "numberOfHMetrics is 0",
        "hmtx is shorter than it says",
        "no OS/2 table",
        "no outlines",
        "loca runs past glyf",
        "a glyph ends inside its points",
        "a glyph is built from itself",
        "a glyph is built from one that is not there",
        "a charstring divides by zero",
        "a CFF table with a place outside",
    ];

    [Theory]
    [MemberData(nameof(Damages))]
    public void A_damaged_font_is_named_and_the_next_file_of_its_family_is_used(string damage)
    {
        byte[] good = damage.Contains("CFF", StringComparison.Ordinal) || damage.Contains("charstring", StringComparison.Ordinal)
            ? CffFace.Font()
            : SubsetFaces.TrueType();
        string family = good[0] == 'O' ? CffFace.Family : SubsetFaces.Family;
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("a-damaged.ttf", Damaged(good, damage))
            .With("b-good.ttf", good);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(family);

        resolved.SourceSha256.ShouldBe(Convert.ToHexString(SHA256.HashData(good)).ToLowerInvariant());
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem().Message
            .ShouldBe("Font file 'a-damaged.ttf' in fonts directory could not be read; ignored.");
    }

    [Theory]
    [MemberData(nameof(Damages))]
    public void A_damaged_font_alone_leaves_a_conversion_that_finishes(string damage)
    {
        byte[] good = damage.Contains("CFF", StringComparison.Ordinal) || damage.Contains("charstring", StringComparison.Ordinal)
            ? CffFace.Font()
            : SubsetFaces.TrueType();
        string family = good[0] == 'O' ? CffFace.Family : SubsetFaces.Family;
        using TempFontDirectory directory = TempFontDirectory.Create().With("damaged.ttf", Damaged(good, damage));
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        run.ShapeText("Alone", family);

        ResolvedFont used = run.Resolver.Faces.ShouldHaveSingleItem();
        used.Source.ShouldBe(FontSource.FamilyClass);
        FontMeasurement.ReadMetrics(used).Ascent.ShouldBeGreaterThan(0.0);
        new FontSubsetter(run.Resolver, run.Builder).SubsetAll(run.Shaper.Usage, TestLocations.Cell).Count.ShouldBe(1);
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem();
        run.Report.Fonts.Missing.ShouldBe([family]);
    }

    [Theory]
    [InlineData("cmap")]
    [InlineData("GSUB")]
    public void A_glyph_the_font_does_not_have_is_a_character_it_does_not_cover(string table)
    {
        // The character map, or a substitution, names glyph 50000 of a font with six. The font is good
        // for everything else and stays in use; the one character comes from another font.
        const ushort Nowhere = 50_000;
        byte[] cmap = SyntheticSfnt.Cmap((
            SyntheticSfnt.WindowsPlatform,
            SyntheticSfnt.WindowsBmpEncoding,
            SyntheticSfnt.SegmentedSubtable(('A', 'A', SubsetFaces.SimpleGid), ('C', 'C', table == "cmap" ? Nowhere : SubsetFaces.UnusedGid))));
        byte[] face = table == "cmap"
            ? SubsetFaces.TrueTypeWithCmap(cmap)
            : SubsetFaces.TrueTypeWithCmap(cmap, ("GSUB", SubsetFaces.Substitution(SubsetFaces.UnusedGid, Nowhere)));
        using TempFontDirectory directory = TempFontDirectory.Create().With("face.ttf", face);
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        ShapedLine line = run.ShapeText("AC", SubsetFaces.Family);

        run.Warnings(TextWarnings.FontFileUnreadable).ShouldBeEmpty();
        line.Ops.Select(op => run.Resolver.GetFace(op.FontId).UsedFamily).ShouldBe([SubsetFaces.Family, FontResolver.LastResortFamily]);
        line.Ops[0].Glyphs.ShouldHaveSingleItem().Gid.ShouldBe(SubsetFaces.SimpleGid);
        line.Ops[1].Glyphs.ShouldHaveSingleItem().Gid.ShouldNotBe((ushort)0);
        line.MissingGlyphCount.ShouldBe(0);
        run.Warnings(TextWarnings.CharactersFromAnotherFont).ShouldHaveSingleItem();
        new FontSubsetter(run.Resolver, run.Builder).SubsetAll(run.Shaper.Usage, TestLocations.Cell).Count.ShouldBe(2);
    }

    [Fact]
    public void A_font_with_more_characters_than_format_4_can_list_is_found_shaped_and_embedded()
    {
        // 40,000 characters, no two neighbours in glyph order: a large Chinese font. Its whole character
        // map does not fit into a format 4 table, and no document needs it to.
        byte[] face = SubsetFaces.TrueTypeWithCmap(SyntheticSfnt.Cmap((
            SyntheticSfnt.WindowsPlatform,
            SyntheticSfnt.WindowsFullEncoding,
            SyntheticSfnt.CoverageSubtable([.. Enumerable.Range(0, 40_000).Select(static index =>
                ((uint)(0x3400 + index), (uint)(0x3400 + index), (uint)(1 + (index * 2 % 5))))]))));
        using TempFontDirectory directory = TempFontDirectory.Create().With("face.ttf", face);
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        ShapedLine line = run.ShapeText("中文", SubsetFaces.Family);

        run.Report.Warnings.ShouldBeEmpty();
        run.Resolver.GetFace(line.Ops.ShouldHaveSingleItem().FontId).Source.ShouldBe(FontSource.UserDir);
        FontSubset subset = new FontSubsetter(run.Resolver, run.Builder).SubsetAll(run.Shaper.Usage, TestLocations.Cell).ShouldHaveSingleItem();
        SubsetFaces.Cmap(subset.SubsetBytes.ToArray())[12]['中'].ShouldBe(line.Ops[0].Glyphs[0].Gid);
    }

    [Fact]
    public void Every_bundled_face_passes_the_check_a_users_font_has_to_pass()
    {
        // The resolver does not examine a bundled face, because its digest is pinned. This is where it
        // was examined.
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            var candidate = FontCandidate.Read(face.ResourceName, face.ReadBytes);
            candidate.Materialise(examine: true);
            candidate.Bytes.Length.ShouldBeGreaterThan(0);
        }
    }

    [Fact]
    public void A_missing_glyph_has_a_text_while_it_stands_for_one_character_and_none_for_two()
    {
        // FS-06 §11.6. Two Thai letters are both glyph 0. Whichever were chosen, a reader would copy the
        // one as the other.
        using var run = new ShaperRun(TestOptions.Default);

        run.ShapeText("ก");
        int font = run.Resolver.Faces.ShouldHaveSingleItem().IrFontId;
        run.Shaper.Usage.GidToUnicode(font)[0].ShouldBe("ก");

        run.ShapeText("ข");
        run.Shaper.Usage.GidToUnicode(font).Keys.ShouldNotContain((ushort)0);

        run.ShapeText("ก");
        run.Shaper.Usage.GidToUnicode(font).Keys.ShouldNotContain((ushort)0, "the order of the cells must not matter");
    }

    private static FontDescriptorFacts Facts(byte[] face)
    {
        using var run = new ShaperRun(TestOptions.Default);
        return new FontSubsetter(run.Resolver, run.Builder).Subset(Resolved(face), new GlyphUsage(), TestLocations.Cell).Descriptor;
    }

    private static ResolvedFont Resolved(byte[] face) => new(
        0,
        new FontKey("Any", Bold: false, Italic: false),
        "Any",
        UsedBold: false,
        UsedItalic: false,
        FontSource.UserDir,
        SubstitutionReason: null,
        face,
        Convert.ToHexString(SHA256.HashData(face)).ToLowerInvariant(),
        SyntheticStyle.None);

    private static byte[] Damaged(byte[] font, string damage)
    {
        int At(string table) => SyntheticSfnt.TableOffset(font, table);

        // A record of the directory renamed is a table that is not there.
        byte[] Without(params string[] tables)
        {
            byte[] renamed = [.. font];
            foreach (string table in tables)
            {
                int record = Enumerable.Range(0, BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4)))
                    .Select(static index => 12 + (16 * index))
                    .Single(at => font.AsSpan(at, 4).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(table)));
                renamed[record] = (byte)'x';
            }

            return renamed;
        }

        switch (damage)
        {
            case "unitsPerEm is 0":
                return SyntheticSfnt.PatchUInt16(font, At("head") + 18, 0);
            case "numberOfHMetrics is 0":
                return SyntheticSfnt.PatchUInt16(font, At("hhea") + 34, 0);
            case "hmtx is shorter than it says":
                return Assembled(("hmtx", SyntheticSfnt.Hmtx(500, 501)));
            case "no OS/2 table":
                return Without("OS/2");
            case "no outlines":
                return Without("glyf", "loca");
            case "loca runs past glyf":
                (byte[] glyf, _) = SyntheticSfnt.Outlines([.. Enumerable.Repeat(SyntheticSfnt.SimpleGlyph(100), 6)]);
                return Assembled(("glyf", glyf[..20]));
            case "a glyph ends inside its points":
                return Outlined(SyntheticSfnt.SimpleGlyph(500)[..^2]);
            case "a glyph is built from itself":
                return Outlined(SyntheticSfnt.CompositeGlyph(5));
            case "a glyph is built from one that is not there":
                return Outlined(SyntheticSfnt.CompositeGlyph(999));
            case "a charstring divides by zero":
                return CffFace.Font(CffFace.Table([.. CffFace.Charstrings[..^1], [.. CffFace.N(1, 0), 12, 12, CffFace.Endchar]]));
            default:
                byte[] table = CffFace.Table();
                return CffFace.Font(table[..^20]);
        }

        // The same face with other outlines, the last glyph the one given.
        byte[] Outlined(byte[] last)
        {
            (byte[] glyf, byte[] loca) = SyntheticSfnt.Outlines(
                SyntheticSfnt.SimpleGlyph(100),
                SyntheticSfnt.SimpleGlyph(200),
                SyntheticSfnt.SimpleGlyph(300),
                SyntheticSfnt.SimpleGlyph(400),
                SyntheticSfnt.SimpleGlyph(100),
                last);
            return Assembled(("glyf", glyf), ("loca", loca));
        }

        byte[] Assembled(params (string Tag, byte[] Bytes)[] other) => SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            [.. SubsetFaces.Tags(font).Select(tag => (tag, other.FirstOrDefault(table => table.Tag == tag).Bytes ?? SubsetFaces.Table(font, tag)))]);
    }
}
