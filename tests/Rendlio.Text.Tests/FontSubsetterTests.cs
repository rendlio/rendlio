using System.Buffers.Binary;
using System.Security.Cryptography;
using HarfBuzzSharp;
using Rendlio.Ir;
using Rendlio.Ir.Tests;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §11's six rules, each against the thing it is a rule about: the tables the subset carries,
/// the ids it keeps, the code points it maps, the tag it derives, and the six members it hands
/// FS-07 §1's <c>EmbedFont</c>.
/// </summary>
/// <remarks>
/// <para>
/// The bundled Carlito carries the golden path — its <c>fi</c> ligature is composite over three
/// glyphs no shaped run names, which is what makes §11.3's closure falsifiable on a real face — and
/// <see cref="SubsetFaces"/> reaches the three claims the twenty-six vendored faces cannot: a format 12
/// <c>cmap</c>, a CFF flavour, and a <c>name</c> table with records outside the retained ids.
/// </para>
/// <para>
/// Nothing here reads the subset back through <c>SfntFont</c> alone.
/// <see cref="SubsetFaces.Table"/> is a second, throwaway reader, and the two validity assertions
/// hand the bytes to HarfBuzz and to SkiaSharp — the two engines that will actually be asked to
/// open them — because a subset only this project can parse is not a font.
/// </para>
/// </remarks>
public sealed class FontSubsetterTests
{
    /// <summary>The location every subset in this suite is attributed to.</summary>
    private static ReportLocation Location => TestLocations.Cell;

    /// <summary>
    /// The second bundled family (FS-06 §2), for the assertions whose subject is that two
    /// <c>IrFontId</c>s are subsetted apart. A different file, not a different style of one.
    /// </summary>
    private const string SerifFamily = "Caladea";

    /// <summary>The ten tables FS-06 §11.2 retains from a TrueType-flavoured face, ascending by tag.</summary>
    private static readonly string[] TrueTypeTables =
        ["OS/2", "cmap", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "name", "post"];

    /// <summary>
    /// The retained set of the fixture's text against the bundled Carlito: the space, the <c>fi</c>
    /// ligature and the precomposed <c>é</c>, plus the gid 0 FS-06 §11.1 always retains.
    /// </summary>
    /// <remarks>
    /// Read out of Carlito's own <c>cmap</c> and <c>GSUB</c>, not captured from the shaper — the same
    /// stance <see cref="CarlitoTables"/> takes, and the reason
    /// <see cref="The_retained_set_is_the_shaped_gids_plus_gid_0"/> can hold the shaper to them.
    /// </remarks>
    private static readonly ushort[] FixtureRetainedGids =
        [CarlitoTables.Notdef, CarlitoTables.Space, CarlitoTables.FiLigature, CarlitoTables.SmallEAcute];

    /// <summary>The retained composite of <see cref="CyclicComposites"/> — the one a subset asks for.</summary>
    private const ushort CycleFirstGid = 1;

    /// <summary>The composite <see cref="CycleFirstGid"/> points at, which points back at it.</summary>
    private const ushort CycleSecondGid = 2;

    /// <summary><c>maxp.numGlyphs</c> of <see cref="CyclicComposites"/>: gid 0 and the two composites.</summary>
    private const int CyclicGlyphCount = 3;

    /// <summary>
    /// The composite of <see cref="TrueTypeWithTruncatedComposite"/> — the record that ends inside
    /// its own component fields.
    /// </summary>
    private const ushort TruncatedCompositeGid = 1;

    /// <summary>
    /// <c>ARGS_ARE_XY_VALUES | WE_HAVE_INSTRUCTIONS</c>: 8-bit placement arguments and a hinting
    /// program promised, so two bytes are missing from the record and the walk overshoots by two.
    /// </summary>
    private const int TruncatedArgsWithProgram = 0x0102;

    /// <summary>
    /// <c>ARG_1_AND_2_ARE_WORDS | ARGS_ARE_XY_VALUES | WE_HAVE_A_TWO_BY_TWO |
    /// WE_HAVE_INSTRUCTIONS</c>: the widest overshoot the component walk admits — 16-bit arguments
    /// (four bytes) and a 2×2 transform (eight) promised after the header, so twelve bytes are
    /// missing rather than two.
    /// </summary>
    private const int TruncatedTransformWithProgram = 0x0183;

    /// <summary>
    /// <c>ARGS_ARE_XY_VALUES</c> alone: the same truncation with no program promised, which is the
    /// shape that raised nothing at all before the walk was bounded.
    /// </summary>
    private const int TruncatedArgsWithoutProgram = 0x0002;

    /// <summary>
    /// <c>ARGS_ARE_XY_VALUES | WE_HAVE_A_SCALE</c>: 8-bit placement arguments <i>and</i> a one-word
    /// scale, so a record carrying its two argument bytes and nothing after them ends inside the
    /// transform rather than inside the arguments. The only shape that reaches the second arm of the
    /// refusal's field arithmetic, and the only one a bound written over the arguments alone still
    /// walks past.
    /// </summary>
    private const int TruncatedScaleAfterArguments = 0x000A;

    /// <summary>
    /// The bytes of placement argument and transform present after the component's glyph index in
    /// the well-formed shapes — <c>dx</c> and <c>dy</c>, one byte each.
    /// </summary>
    private const int XyArgumentBytes = 2;

    // ---- Rule 1: per IrFontId, over the union of the whole document; gid 0 always retained ----

    [Fact]
    public void Gid_0_is_retained_even_for_a_face_nothing_drew_in()
    {
        // FS-06 §11.1's "gid 0 always retained", at its sharpest: a face that was resolved and never
        // painted still subsets, and to exactly one glyph. FS-07 §1 calls EmbedFont for every
        // DocumentIr.fonts[] entry, so this is not a hypothetical shape.
        var usage = new GlyphUsage();

        usage.RetainedGids(0).ShouldBe([(ushort)0]);
        usage.FontIds.ShouldBeEmpty();
        usage.GidToUnicode(0).ShouldBeEmpty();
    }

    [Fact]
    public void The_retained_set_is_the_union_over_the_whole_document_not_the_cell()
    {
        // §11.1 subsets "over the union of gids used in the whole document". Two cells of one
        // conversion, each drawing glyphs the other does not: the union is what a subset is taken
        // over, and a per-cell reading would produce two smaller ones.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();

        usage.Add(run.ShapeText("A"));
        usage.Add(run.ShapeText("V"));

        usage.RetainedGids(0).ShouldBe(
            [CarlitoTables.Notdef, CarlitoTables.CapitalA, CarlitoTables.CapitalV]);
    }

    [Fact]
    public void The_retained_set_is_the_shaped_gids_plus_gid_0()
    {
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();

        usage.Add(run.ShapeText(TextFixtures.SubsetText));

        usage.RetainedGids(0).ShouldBe(FixtureRetainedGids);
    }

    [Fact]
    public void Each_IrFontId_is_subsetted_separately()
    {
        // "Subset per IrFontId": two faces in one conversion keep two accumulations, and neither
        // borrows the other's bytes or its tag. Two bundled families rather than two styles of one,
        // so the faces really are two different files.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();

        usage.Add(run.Shape(ShapedRuns.Of("A", ShapedRuns.BundledFamily)));
        usage.Add(run.Shape(ShapedRuns.Of("A", SerifFamily)));

        usage.FontIds.ShouldBe([0, 1]);

        IReadOnlyList<FontSubset> subsets = new FontSubsetter(run.Resolver, run.Builder)
            .SubsetAll(usage, Location);

        subsets.Count.ShouldBe(2);
        subsets[0].SubsetTag.ShouldNotBe(subsets[1].SubsetTag);
        subsets[0].SubsetBytes.ToArray().ShouldNotBe(subsets[1].SubsetBytes.ToArray());
        foreach (FontSubset subset in subsets)
        {
            subset.UsedGids.Count.ShouldBe(2, "one letter plus the always-retained gid 0");
            subset.UsedGids[0].ShouldBe((ushort)0);
        }
    }

    [Fact]
    public void SubsetAll_is_index_aligned_with_the_IR_fonts_list()
    {
        // FS-07 §1's playback rule is "EmbedFont for every DocumentIr.fonts[] entry in array order",
        // and FS-08 §3's fonts[] is FontResolver.ToIrFonts(). A face nothing painted must therefore
        // still produce an entry, in its own slot: a gap would shift every id after it and FS-07
        // would embed one face's bytes under another's id.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();

        usage.Add(run.Shape(ShapedRuns.Of("A", ShapedRuns.BundledFamily)));
        run.Resolver.Resolve(new FontKey("Caladea", Bold: false, Italic: false), Location);

        var subsetter = new FontSubsetter(run.Resolver, run.Builder);
        IReadOnlyList<FontSubset> subsets = subsetter.SubsetAll(usage, Location);

        subsets.Select(static subset => subset.IrFontId).ShouldBe([0, 1]);
        subsets.Count.ShouldBe(run.Resolver.ToIrFonts().Count);
        subsets[1].UsedGids.ShouldBe([(ushort)0], "the face nothing painted keeps gid 0 alone");
    }

    // ---- Rule 2: the retained table set, exactly ----

    [Fact]
    public void The_subset_carries_exactly_the_tables_FS06_retains()
    {
        // §11.2's list, and nothing beside it: Carlito ships GDEF, GPOS, GSUB, cvt , fpgm, gasp and
        // prep too, and every one of them is shaping or hinting data that an embedded font is never
        // asked for. Ascending by tag, which the format requires of the directory.
        byte[] subset = Subset(SubsetFaces.TrueType(), [0, SubsetFaces.SimpleGid]);

        SubsetFaces.Tags(subset).ShouldBe(TrueTypeTables);
    }

    [Fact]
    public void The_subset_of_a_vendored_face_drops_its_shaping_and_hinting_tables()
    {
        byte[] subset = SubsetCarlito(FixtureRetainedGids);

        SubsetFaces.Tags(subset).ShouldBe(TrueTypeTables);
    }

    [Fact]
    public void A_retained_simple_glyph_keeps_its_outline_and_drops_its_hinting_program()
    {
        // §11.2's instruction rule, on the record shape that carries a program in its own header.
        // The subset has no fpgm, prep or cvt , so a program carried over would CALL definitions
        // and read control values that are not in the file — undefined at rasterization time, and
        // FS-06's scope table puts hinting Out while FS-07 §11 draws unhinted glyph outlines
        // precisely to keep raster geometry identical to the PDF outlines.
        byte[] source = SubsetFaces.TrueTypeHinted();
        byte[] subset = Subset(source, [0, SubsetFaces.SimpleGid]);

        // The premise, measured rather than assumed: this glyph really is hinted, and the face
        // really does declare the three tables its program is written against. Without this the
        // assertions below pass on a face that never had a program to lose.
        SubsetFaces.InstructionBytes(SubsetFaces.Outline(source, SubsetFaces.SimpleGid))
            .ShouldBe(SubsetFaces.SimpleProgram.Length);
        SubsetFaces.Tags(source).ShouldContain("fpgm");

        SubsetFaces.InstructionBytes(SubsetFaces.Outline(subset, SubsetFaces.SimpleGid)).ShouldBe(0);
        SubsetFaces.ShouldRetainOutline(subset, source, SubsetFaces.SimpleGid, "the document draws it");

        // And the three tables went with them, so nothing in the subset references what nothing in
        // the subset defines.
        SubsetFaces.Tags(subset).ShouldBe(TrueTypeTables);
        SubsetFaces.Table(subset, "glyf").AsSpan().IndexOf(SubsetFaces.SimpleProgram.AsSpan())
            .ShouldBe(-1, "no retained record kept the program's bytes anywhere");
    }

    [Fact]
    public void A_retained_composite_glyph_drops_its_program_and_keeps_every_component_id()
    {
        // The other record shape: a composite carries its program after the last component, flagged
        // by WE_HAVE_INSTRUCTIONS rather than by a length field. Clearing the flag is half of the
        // removal — a record that dropped the bytes and kept the flag would send a reader past its
        // own end — and §11.3's "original gids survive" has to hold through the rewrite, because a
        // composite's component ids live in the bytes being edited.
        byte[] source = SubsetFaces.TrueTypeHinted();
        byte[] subset = Subset(source, [0, SubsetFaces.CompositeGid]);

        SubsetFaces.InstructionBytes(SubsetFaces.Outline(source, SubsetFaces.CompositeGid))
            .ShouldBe(SubsetFaces.CompositeProgram.Length);

        byte[] retained = SubsetFaces.Outline(subset, SubsetFaces.CompositeGid);
        SubsetFaces.InstructionBytes(retained).ShouldBe(0);
        SubsetFaces.ShouldRetainOutline(subset, source, SubsetFaces.CompositeGid, "the document draws it");

        // Read out of the record's own bytes rather than through the helper: the two component
        // records are six bytes each after the ten-byte header, the first still says MORE_COMPONENTS
        // and the last says only ARGS_ARE_XY_VALUES — WE_HAVE_INSTRUCTIONS cleared.
        BinaryPrimitives.ReadUInt16BigEndian(retained.AsSpan(10)).ShouldBe((ushort)0x0022);
        BinaryPrimitives.ReadUInt16BigEndian(retained.AsSpan(12))
            .ShouldBe(SubsetFaces.FirstComponentGid);
        BinaryPrimitives.ReadUInt16BigEndian(retained.AsSpan(16)).ShouldBe((ushort)0x0002);
        BinaryPrimitives.ReadUInt16BigEndian(retained.AsSpan(18))
            .ShouldBe(SubsetFaces.SecondComponentGid);

        // The closure still runs on the rewritten record, and its components are unhinted too.
        foreach (ushort component in (ushort[])[SubsetFaces.FirstComponentGid, SubsetFaces.SecondComponentGid])
        {
            SubsetFaces.ShouldRetainOutline(subset, source, component, "the retained composite draws it");
            SubsetFaces.InstructionBytes(SubsetFaces.Outline(subset, component)).ShouldBe(0);
        }
    }

    [Fact]
    public void The_vendored_faces_retained_glyphs_lose_the_programs_the_subset_has_no_tables_for()
    {
        // The same rule on the real face the golden path uses. Every glyph this fixture retains is
        // hinted in the vendored file — the ligature, the letters, and the three components the
        // closure adds — so the drop is measurable rather than vacuous, and it is roughly half the
        // bytes of the outlines the subset keeps. Unlike §11.3's accepted size cost, which buys id
        // preservation, these bytes buy nothing an embedded subset can use.
        byte[] subset = SubsetCarlito(FixtureRetainedGids);
        ushort[] hinted = [.. CarlitoTables.HintingProgramBytes.Keys];

        hinted.ToDictionary(
                static gid => gid,
                gid => SubsetFaces.InstructionBytes(SubsetFaces.Outline(CarlitoBytes, gid)))
            .ShouldBe(CarlitoTables.HintingProgramBytes);

        foreach (ushort gid in hinted)
        {
            SubsetFaces.InstructionBytes(SubsetFaces.Outline(subset, gid)).ShouldBe(
                0,
                $"glyph {gid} keeps its outline and loses its program");
        }
    }

    [Fact]
    public void The_retained_name_table_carries_ids_1_2_and_6_only()
    {
        // §11.2's "name (IDs 1, 2, 6 only)". The synthetic face interleaves two ids it does not
        // retain — 0 and 4 — between the three it does, so dropping a contiguous tail would fail.
        byte[] subset = Subset(SubsetFaces.TrueType(), [0, SubsetFaces.SimpleGid]);

        SubsetFaces.Names(subset).ShouldBe(
        [
            (1, SubsetFaces.Family),
            (2, SubsetFaces.Subfamily),
            (6, SubsetFaces.PostScriptName),
        ]);
    }

    [Fact]
    public void The_retained_post_table_is_version_3_0_and_keeps_the_faces_own_metrics()
    {
        // §11.2's "post (version 3.0)" — the version that declares no glyph names. The four fields
        // that survive are the ones FS-06 §5 measures underline geometry from, so a consumer of the
        // subset reads the numbers the layout was computed with.
        byte[] source = SubsetFaces.TrueType();
        byte[] subset = Subset(source, [0, SubsetFaces.SimpleGid]);

        byte[] post = SubsetFaces.Table(subset, "post");
        post.Length.ShouldBe(32);
        BinaryPrimitives.ReadUInt32BigEndian(post).ShouldBe(0x0003_0000u);
        post[4..16].ShouldBe(SubsetFaces.Table(source, "post")[4..16]);
        post[16..].ShouldAllBe(static value => value == 0);
    }

    [Fact]
    public void Mappings_that_format_4_cannot_hold_are_in_a_format_12_subtable_alone()
    {
        // 9,000 characters with a gap after each are 9,000 segments of eight bytes, and format 4 counts
        // its own bytes in sixteen bits. Every other character is another glyph's.
        byte[] face = SubsetFaces.TrueTypeWithCmap(SyntheticSfnt.Cmap((
            SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsFullEncoding,
            SyntheticSfnt.CoverageSubtable([.. Enumerable.Range(0, 18_000).Select(static index =>
                ((uint)(0x4E00 + index), (uint)(0x4E00 + index), (uint)(index % 2 == 0 ? SubsetFaces.SimpleGid : SubsetFaces.UnusedGid)))]))));

        IReadOnlyDictionary<int, IReadOnlyDictionary<int, ushort>> cmap = SubsetFaces.Cmap(Subset(face, [0, SubsetFaces.SimpleGid]));

        cmap.Keys.ShouldBe([12]);
        cmap[12].Count.ShouldBe(9_000);
        cmap[12][0x4E00].ShouldBe(SubsetFaces.SimpleGid);
        cmap[12][0x4E00 + 17_998].ShouldBe(SubsetFaces.SimpleGid);
    }

    [Fact]
    public void A_face_that_draws_boxes_keeps_a_glyph_nobody_sees_and_no_other_face_does()
    {
        // FS-06 §11.1. FS-07 §4 hangs the text of a box on it. It is none the document draws, because it
        // reads as a space: another letter's text would be copied where the box is.
        using var run = new ShaperRun(TestOptions.Default);
        run.ShapeText("2500");
        FontSubset Carlito() => new FontSubsetter(run.Resolver, run.Builder).SubsetAll(run.Shaper.Usage, TestLocations.Cell).ShouldHaveSingleItem();
        FontSubset without = Carlito();
        without.UsedGids.ShouldBe(run.Shaper.Usage.RetainedGids(0));
        without.GidToUnicode.Values.ShouldNotContain(" ");

        run.ShapeText("ก");
        ushort first = Silent();

        // Now the document draws that very glyph, the l, so it is another one.
        run.ShapeText("l");
        Carlito().GidToUnicode[first].ShouldBe("l");
        Silent().ShouldNotBe(first);

        ushort Silent()
        {
            FontSubset boxes = Carlito();
            ushort silent = boxes.UsedGids.Except(run.Shaper.Usage.RetainedGids(0)).ShouldHaveSingleItem();
            SubsetFaces.Outline(boxes.SubsetBytes.ToArray(), silent).ShouldNotBeEmpty();
            boxes.GidToAdvance[silent].ShouldBeGreaterThan((ushort)0);
            boxes.GidToUnicode[silent].ShouldBe(" ");
            boxes.GidToUnicode.Keys.ShouldBeInOrder();
            return silent;
        }
    }

    [Fact]
    public void A_format_12_subtable_is_added_only_when_a_retained_mapping_is_above_the_BMP()
    {
        // §11.2's "cmap (format 4, plus 12 if any retained mapping >U+FFFF)". Both halves: the
        // subtable appears when it is needed and does not when it is not.
        const int Supplementary = 0x1_0041;

        byte[] withSupplementary = Subset(
            SubsetFaces.TrueTypeAboveBmp(Supplementary),
            [0, SubsetFaces.SimpleGid]);
        byte[] bmpOnly = Subset(SubsetFaces.TrueType(), [0, SubsetFaces.SimpleGid]);

        SubsetFaces.Cmap(withSupplementary).Keys.Order().ShouldBe([4, 12]);
        SubsetFaces.Cmap(bmpOnly).Keys.ShouldBe([4]);

        // The format 12 subtable carries every mapping, not only the supplementary one: a reader
        // that prefers format 12 — this project's own SfntCharacterMap does — would otherwise see a
        // repertoire missing its BMP half.
        SubsetFaces.Cmap(withSupplementary)[12].ShouldBe(new Dictionary<int, ushort>
        {
            [SubsetFaces.SimpleCodePoint] = SubsetFaces.SimpleGid,
            [Supplementary] = SubsetFaces.SimpleGid,
        });

        SubsetFaces.Cmap(withSupplementary)[4].ShouldBe(new Dictionary<int, ushort>
        {
            [SubsetFaces.SimpleCodePoint] = SubsetFaces.SimpleGid,
        });
    }

    // ---- Rule 3: no gid renumbering; unused glyf entries empty ----

    [Fact]
    public void Unused_glyf_entries_are_empty_and_the_retained_ones_keep_their_original_gids()
    {
        // §11.3, both halves in one assertion: glyph 3's outline is byte-identical to the source's
        // at glyph 3, and glyph 5 — which nothing retains — is an empty entry rather than a
        // renumbered absence.
        byte[] source = SubsetFaces.TrueType();
        byte[] subset = Subset(source, [0, SubsetFaces.SimpleGid]);

        SubsetFaces.Loca(subset).Count.ShouldBe(SubsetFaces.GlyphCount + 1);
        SubsetFaces.Outline(subset, SubsetFaces.SimpleGid)
            .ShouldBe(SubsetFaces.Outline(source, SubsetFaces.SimpleGid));
        SubsetFaces.Outline(subset, SubsetFaces.UnusedGid).ShouldBeEmpty();
        SubsetFaces.Outline(subset, 0).ShouldBe(SubsetFaces.Outline(source, 0));
    }

    [Fact]
    public void A_retained_composite_glyph_keeps_the_glyphs_it_is_drawn_out_of()
    {
        // The rule §11.3's "unused glyf entries become empty" turns on: a component of a retained
        // composite is not unused. Without the closure the composite keeps its id and its record,
        // every structural assertion above still passes, and the glyph paints nothing.
        byte[] source = SubsetFaces.TrueType();
        byte[] subset = Subset(source, [0, SubsetFaces.CompositeGid]);

        SubsetFaces.Outline(subset, SubsetFaces.CompositeGid)
            .ShouldBe(SubsetFaces.Outline(source, SubsetFaces.CompositeGid));
        SubsetFaces.Outline(subset, SubsetFaces.FirstComponentGid)
            .ShouldBe(SubsetFaces.Outline(source, SubsetFaces.FirstComponentGid));
        SubsetFaces.Outline(subset, SubsetFaces.SecondComponentGid)
            .ShouldBe(SubsetFaces.Outline(source, SubsetFaces.SecondComponentGid));

        // Still not the whole font: the glyph nothing retains is still empty.
        SubsetFaces.Outline(subset, SubsetFaces.UnusedGid).ShouldBeEmpty();
    }

    [Fact]
    public void The_vendored_ligatures_components_survive_although_no_shaped_run_names_them()
    {
        // The same rule on the real face the golden path uses. Carlito's fi ligature is composite
        // over glyphs 2781, 75 and 193; the shaper never emits any of the three, so a subset without
        // the closure would draw a blank where the fixture's cell says "fi".
        byte[] subset = SubsetCarlito(FixtureRetainedGids);

        foreach (ushort component in CarlitoTables.FiLigatureComponents)
        {
            SubsetFaces.Outline(subset, component).ShouldNotBeEmpty(
                $"glyph {component} is a component of the retained fi ligature");
        }
    }

    [Fact]
    public void The_closure_is_not_in_the_retained_set_the_tag_hashes()
    {
        // The other side of the closure: it changes which outlines survive and must not change the
        // tag or the usedGids FS-07 receives. §11.5 defines the hashed list as "the used gids plus
        // the always-retained gid 0", so a face's choice to build a glyph out of components is
        // invisible to it.
        FontSubset subset = SubsetFace(SubsetFaces.TrueType(), [0, SubsetFaces.CompositeGid]);

        subset.UsedGids.ShouldBe([(ushort)0, SubsetFaces.CompositeGid]);
        subset.SubsetTag.ShouldBe(
            FontSubsetter.SubsetTag(Digest(SubsetFaces.TrueType()), [0, SubsetFaces.CompositeGid]));
    }

    [Fact]
    public void maxp_hhea_hmtx_and_OS2_are_the_sources_so_every_original_gid_still_measures()
    {
        // §11.3 keeps original ids, so glyph N of the subset is glyph N of the source — which means
        // maxp.numGlyphs may not shrink and hmtx may not be re-indexed. FS-07 builds its /W array
        // from these numbers and FS-03 laid the text out with them.
        byte[] subset = SubsetCarlito(FixtureRetainedGids);

        foreach (string tag in (string[])["maxp", "hhea", "hmtx", "OS/2"])
        {
            SubsetFaces.Table(subset, tag).ShouldBe(
                SubsetFaces.Table(CarlitoBytes, tag),
                $"'{tag}' is retained verbatim");
        }
    }

    [Fact]
    public void The_subsets_loca_is_long_format_and_head_says_so()
    {
        // One rule for the index width, so one answer for the bytes: "short while it fits" would
        // make the same font and the same glyphs produce two files. The synthetic source is
        // short-format, so this is a change the subset makes rather than a property it inherits.
        byte[] source = SubsetFaces.TrueType();
        byte[] subset = Subset(source, [0, SubsetFaces.SimpleGid]);

        BinaryPrimitives.ReadInt16BigEndian(SubsetFaces.Table(source, "head").AsSpan(50)).ShouldBe((short)0);
        BinaryPrimitives.ReadInt16BigEndian(SubsetFaces.Table(subset, "head").AsSpan(50)).ShouldBe((short)1);
        SubsetFaces.Table(subset, "loca").Length.ShouldBe((SubsetFaces.GlyphCount + 1) * 4);
    }

    // ---- Rule 4: the retained cmap maps every retained gid's original code points ----

    [Fact]
    public void The_retained_cmap_maps_every_retained_gids_original_code_points_and_nothing_else()
    {
        // §11.4, both directions. The source maps three glyphs; a subset over one of them maps that
        // one's code point and drops the other two, so text extraction works for what was drawn and
        // claims nothing about what was not.
        byte[] subset = Subset(SubsetFaces.TrueType(), [0, SubsetFaces.SimpleGid]);

        SubsetFaces.Cmap(subset)[4].ShouldBe(new Dictionary<int, ushort>
        {
            [SubsetFaces.SimpleCodePoint] = SubsetFaces.SimpleGid,
        });
    }

    [Fact]
    public void The_vendored_faces_retained_cmap_round_trips_the_original_code_points()
    {
        // The same rule on the real face, where the three retained mappings are far apart — U+0020,
        // U+00E9 and U+FB01 — so the rebuilt table has three disjoint segments and a terminator
        // rather than one run.
        byte[] subset = SubsetCarlito(FixtureRetainedGids);

        SubsetFaces.Cmap(subset)[4].ShouldBe(new Dictionary<int, ushort>
        {
            [' '] = CarlitoTables.Space,
            [CarlitoTables.SmallEAcuteCodePoint] = CarlitoTables.SmallEAcute,
            [CarlitoTables.FiLigatureCodePoint] = CarlitoTables.FiLigature,
        });
    }

    [Fact]
    public void Adjacent_code_points_with_non_adjacent_glyphs_reach_the_glyph_array_encoding()
    {
        // Format 4 has two ways to describe a segment, and the writer picks between them: an idDelta
        // when one delta covers the whole run of consecutive code points, and a glyphIdArray slot
        // when none does. Every other face here is arithmetic over each of its runs, so without this
        // one the second branch would ship unexercised — which in a binary writer is where a
        // silently corrupt table hides. U+0041 → glyph 5 and U+0042 → glyph 3 is a two-code-point
        // run that no single delta covers.
        byte[] subset = Subset(
            SubsetFaces.TrueTypeShuffled(),
            [0, SubsetFaces.SimpleGid, SubsetFaces.UnusedGid]);

        SubsetFaces.Cmap(subset)[4].ShouldBe(new Dictionary<int, ushort>
        {
            [SubsetFaces.SimpleCodePoint] = SubsetFaces.UnusedGid,
            [SubsetFaces.CompositeCodePoint] = SubsetFaces.SimpleGid,
        });

        // The branch really was taken: the segment carries a non-zero idRangeOffset, and a glyph
        // array to point into. Read out of the subtable rather than inferred, so the assertion above
        // cannot pass through the delta path and still look right.
        Format4RangeOffsets(subset).ShouldContain(
            static offset => offset != 0,
            "no segment used the glyphIdArray, so the delta path described a run it cannot");

        // And it still round-trips through this front's own reader.
        var characters = SfntCharacterMap.Read(SfntFont.Read(subset));
        characters.GlyphId(SubsetFaces.SimpleCodePoint).ShouldBe(SubsetFaces.UnusedGid);
        characters.GlyphId(SubsetFaces.CompositeCodePoint).ShouldBe(SubsetFaces.SimpleGid);
        characters.GlyphId(SubsetFaces.UnusedCodePoint).ShouldBe((ushort)0);
    }

    [Fact]
    public void The_retained_cmap_is_readable_through_the_same_reader_that_wrote_its_source()
    {
        // The subset's cmap has to answer gid(c) the way the source's did for the code points it
        // kept, and this front's own reader is what will be asked. Round-tripping through it also
        // pins the format 4 encoding choice — delta or glyph array — against a decoder that did not
        // write it.
        byte[] subset = SubsetCarlito(FixtureRetainedGids);
        var characters = SfntCharacterMap.Read(SfntFont.Read(subset));

        characters.Format.ShouldBe(4);
        characters.GlyphId(' ').ShouldBe(CarlitoTables.Space);
        characters.GlyphId(CarlitoTables.SmallEAcuteCodePoint).ShouldBe(CarlitoTables.SmallEAcute);
        characters.GlyphId(CarlitoTables.FiLigatureCodePoint).ShouldBe(CarlitoTables.FiLigature);
        characters.GlyphId('A').ShouldBe((ushort)0, "a code point the subset did not retain");
    }

    [Fact]
    public void The_cmap_walk_and_the_cmap_lookup_agree_on_the_vendored_face()
    {
        // Mappings() is a second traversal of the subtable GlyphId() binary-searches, and FS-06 §11.4
        // is only correct if the two answer the same question. Asserted over the whole retained
        // repertoire rather than a sample: the walk reports a mapping, the lookup is asked for it.
        var font = SfntFont.Read(CarlitoBytes);
        var characters = SfntCharacterMap.Read(font);
        HashSet<ushort> everyGlyph = [.. Enumerable.Range(0, ushort.MaxValue + 1).Select(static id => (ushort)id)];

        IReadOnlyList<(int CodePoint, ushort GlyphId)> mappings = characters.Mappings(everyGlyph);

        mappings.ShouldNotBeEmpty();
        mappings.Select(static mapping => mapping.CodePoint).ShouldBeInOrder();
        foreach ((int codePoint, ushort glyphId) in mappings)
        {
            characters.GlyphId(codePoint).ShouldBe(glyphId, $"U+{codePoint:X4}");
        }
    }

    // ---- Rule 5: the subset tag ----

    [Fact]
    public void The_tag_is_the_FS06_11_5_formula_over_the_faces_digest_and_the_retained_list()
    {
        FontSubset subset = SubsetFace(SubsetFaces.TrueType(), [0, SubsetFaces.SimpleGid]);

        subset.SubsetTag.ShouldBe(
            FontSubsetter.SubsetTag(Digest(SubsetFaces.TrueType()), [0, SubsetFaces.SimpleGid]));
        subset.SubsetTag.Length.ShouldBe(6);
        subset.SubsetTag.ShouldAllBe(static character => character >= 'A' && character <= 'Z');
    }

    [Fact]
    public void The_tag_moves_when_the_glyph_set_moves_and_when_the_font_does()
    {
        // Both operands are load-bearing. Same font, one more glyph: a different tag, so two
        // documents that used the same face differently cannot collide on a PDF BaseFont prefix.
        // Different font, same glyphs: a different tag too.
        string oneGlyph = FontSubsetter.SubsetTag(Digest(SubsetFaces.TrueType()), [0]);
        string twoGlyphs = FontSubsetter.SubsetTag(
            Digest(SubsetFaces.TrueType()),
            [0, SubsetFaces.SimpleGid]);
        string otherFont = FontSubsetter.SubsetTag(Digest(CffFace.Font()), [0]);

        new[] { oneGlyph, twoGlyphs, otherFont }.Distinct(StringComparer.Ordinal).Count().ShouldBe(3);
    }

    [Fact]
    public void The_tag_refuses_a_digest_that_is_not_the_lowercase_hex_FS06_1_states()
    {
        // FS-06 §11.5's first operand is the bytes ResolvedFont.SourceSha256 spells, so a face
        // carrying a digest in another spelling has no tag rather than a plausible one — the
        // uppercase reading and the raw reading are different bytes and therefore different tags.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();
        usage.Add(run.ShapeText("A"));

        ResolvedFont face = run.Resolver.GetFace(0);
        var subsetter = new FontSubsetter(run.Resolver, run.Builder);

        Should.Throw<ArgumentException>(() => subsetter.Subset(
            face with { SourceSha256 = face.SourceSha256.ToUpperInvariant() },
            usage,
            Location));
        Should.Throw<ArgumentException>(() => subsetter.Subset(
            face with { SourceSha256 = "not a digest" },
            usage,
            Location));
    }

    // ---- Rule 6: the handoff record ----

    [Fact]
    public void The_handoff_carries_the_six_members_EmbedFont_takes_beside_the_font_id()
    {
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();
        usage.Add(run.ShapeText(TextFixtures.SubsetText));

        FontSubset subset = new FontSubsetter(run.Resolver, run.Builder)
            .SubsetAll(usage, Location)
            .ShouldHaveSingleItem();

        subset.IrFontId.ShouldBe(0);
        subset.SubsetBytes.Length.ShouldBeGreaterThan(0);
        subset.SubsetTag.Length.ShouldBe(6);
        subset.UsedGids.ShouldBe(FixtureRetainedGids);
        subset.GidToUnicode.Keys.ShouldBe(
            [CarlitoTables.Space, CarlitoTables.FiLigature, CarlitoTables.SmallEAcute]);
        subset.GidToAdvance.Keys.ShouldBe(FixtureRetainedGids);
        subset.UnitsPerEm.ShouldBe((ushort)CarlitoTables.UnitsPerEm);
    }

    [Fact]
    public void A_multi_character_cluster_maps_its_whole_string_to_its_lead_glyph()
    {
        // §11.6's ligature-safe rule. "fi" is two characters and one glyph, so the map has to carry
        // both characters against that glyph or a PDF's ToUnicode would extract "f" and lose the i.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();

        usage.Add(run.ShapeText("fi"));

        usage.GidToUnicode(0).ShouldBe(new Dictionary<ushort, string>
        {
            [CarlitoTables.FiLigature] = "fi",
        });
    }

    [Fact]
    public void A_gid_two_clusters_disagree_about_takes_the_shortest_string_FS06_OPEN14()
    {
        // FS-06 OPEN-14. §6.4's own example: Carlito's cmap maps no U+0301, yet Carlito draws
        // e + U+0301 as the one composed glyph U+00E9 also maps to. So one gid is reached by a
        // one-character cluster and a two-character one, and §11.6 states the rule per cluster
        // rather than per document. The documented tiebreak is shortest-then-ordinal, which is a
        // property of the strings and not of the order the cells were shaped in.
        using var run = new ShaperRun(TestOptions.Default);

        ushort decomposedLead = run.ShapeText("é").Ops.ShouldHaveSingleItem().Glyphs[0].Gid;
        decomposedLead.ShouldBe(
            CarlitoTables.SmallEAcute,
            "the premise: Carlito composes e + U+0301 into the glyph U+00E9 maps to");

        // Both orders of arrival, and the same answer from each.
        Both("é", "é").ShouldBe("é");
        Both("é", "é").ShouldBe("é");

        static string Both(string first, string second)
        {
            using var run = new ShaperRun(TestOptions.Default);
            var usage = new GlyphUsage();
            usage.Add(run.ShapeText(first));
            usage.Add(run.ShapeText(second));
            return usage.GidToUnicode(0)[CarlitoTables.SmallEAcute];
        }
    }

    [Fact]
    public void The_fi_ligature_is_the_case_where_shortest_wins_is_the_worse_extraction_FS06_OPEN14()
    {
        // FS-06 OPEN-14's counterexample, and the reason its row no longer claims shortest-wins is
        // also the better extraction. Carlito reaches gid 67 two ways: U+FB01 straight out of its
        // cmap, one character, and f + i through GSUB, two. Nothing between them normalises —
        // FS-06 §6.1's filter touches C0 alone — so a workbook carrying both spellings keeps the
        // presentation form, and FS-07 §7 would then extract "fi" (U+FB01) from text a reader typed
        // as two letters. That is the outcome §11.6's ligature-safe lead-glyph rule exists to
        // prevent; it is reachable, and it is pinned here so the row's discovery task is scoped
        // from something executable rather than from a claim.
        //
        // This is NOT an assertion that the rule is right. It is an assertion that the rule's cost
        // is this, and that the cost does not move without a test saying so.
        string presentationForm = char.ConvertFromUtf32(CarlitoTables.FiLigatureCodePoint);

        using (var run = new ShaperRun(TestOptions.Default))
        {
            run.ShapeText(presentationForm).Ops.ShouldHaveSingleItem().Glyphs
                .ShouldHaveSingleItem().Gid
                .ShouldBe(
                    CarlitoTables.FiLigature,
                    "the premise: Carlito's cmap maps U+FB01 onto the same glyph GSUB builds from f + i");
        }

        Both("fi", presentationForm).ShouldBe(presentationForm);
        Both(presentationForm, "fi").ShouldBe(presentationForm);

        static string Both(string first, string second)
        {
            using var run = new ShaperRun(TestOptions.Default);
            var usage = new GlyphUsage();
            usage.Add(run.ShapeText(first));
            usage.Add(run.ShapeText(second));
            return usage.GidToUnicode(0)[CarlitoTables.FiLigature];
        }
    }

    [Fact]
    public void No_cluster_the_shaper_produces_is_empty_so_no_gid_maps_to_the_empty_string()
    {
        // The premise GlyphUsage.Record's floor is written against. Shortest-wins would give every
        // gid an empty string if one ever reached it, which is a ToUnicode entry that says nothing
        // about a glyph the document really drew — strictly worse than the partial answer OPEN-14
        // settles for. ShapedCluster declares TextLength "never zero" and TextShaper.ClustersOf
        // clamps an out-of-range HarfBuzz cluster to keep it that way; this holds the shaper to it
        // over the shapes that reach the clamp — a ligature, a composed mark, a surrogate pair, and
        // a run the §6.1 filter shortened.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();

        foreach (string text in (string[])["fi", "e\u0301x", "A\U0001F600B", "a\u0001b", TextFixtures.SubsetText])
        {
            ShapedLine line = run.Shape(ShapedRuns.Of(text));
            foreach (ShapedRun shaped in line.Runs)
            {
                shaped.Clusters.ShouldAllBe(cluster => cluster.TextLength > 0, text);
            }

            usage.Add(line);
        }

        foreach (int fontId in usage.FontIds)
        {
            usage.GidToUnicode(fontId).Values.ShouldAllBe(static text => text.Length > 0);
        }
    }

    [Fact]
    public void The_handoff_map_enumerates_ascending_by_gid()
    {
        // FS-07 §7 writes a ToUnicode CMap out of this map, and a deterministic PDF needs a
        // deterministic order. Ascending by gid rather than by insertion, so the order is the map's
        // own property and FS-07 does not have to sort to be deterministic.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();

        usage.Add(run.ShapeText("VA fi"));

        usage.GidToUnicode(0).Keys.ShouldBeInOrder();
        usage.RetainedGids(0).ShouldBeInOrder();
    }

    [Fact]
    public void A_subset_records_F_TXT_subset_as_rendered()
    {
        // FS-09 §6, at the moment of decision. Nothing about §11 is an approximation — §11.3's size
        // cost is a stated choice of the contract, not a deviation from faithful rendering — so
        // there is no warning beside it and FS-06's W5xxx table has no code for one.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();
        usage.Add(run.ShapeText("A"));

        new FontSubsetter(run.Resolver, run.Builder).SubsetAll(usage, Location);

        run.Feature(Features.F_TXT_Subset, FeatureStatus.Rendered).ShouldNotBeNull();
        run.Report.Warnings.ShouldBeEmpty();
    }

    // ---- Rule 6's fifth member: the advances FS-07 §4 writes /W and its TJ rule from (RE-765) ----

    [Fact]
    public void The_advances_handed_over_are_the_faces_own_hmtx_values()
    {
        // §11.6's fifth member. Held against CarlitoTables' pinned design units — read out of the
        // face's own hmtx and written down before this member existed — rather than against
        // whatever the subsetter produced, so agreement here is agreement about the font.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();
        usage.Add(run.ShapeText(TextFixtures.SubsetText));

        FontSubset subset = new FontSubsetter(run.Resolver, run.Builder)
            .SubsetAll(usage, Location)
            .ShouldHaveSingleItem();

        subset.GidToAdvance[CarlitoTables.Notdef].ShouldBe((ushort)CarlitoTables.AdvanceNotdef);
        subset.GidToAdvance[CarlitoTables.Space].ShouldBe((ushort)CarlitoTables.AdvanceSpace);
        subset.GidToAdvance[CarlitoTables.FiLigature].ShouldBe((ushort)CarlitoTables.AdvanceFiLigature);
        subset.GidToAdvance[CarlitoTables.SmallEAcute].ShouldBe((ushort)CarlitoTables.AdvanceSmallEAcute);
    }

    [Fact]
    public void The_advance_map_is_total_over_the_retained_set_and_ascends_by_gid()
    {
        // Two claims §11.6 makes and FS-07 §4 leans on. Total, so a /W entry exists for every glyph
        // the document draws and PDF's /DW default is never the source for one — this is where the
        // map differs from the gid → unicode one, which is partial by design because only a
        // cluster's lead glyph has a string. Ascending, so a deterministic /W array needs no sort
        // on the far side (FS-00 §3 R4).
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();
        usage.Add(run.ShapeText("VA fi é"));

        FontSubset subset = new FontSubsetter(run.Resolver, run.Builder)
            .SubsetAll(usage, Location)
            .ShouldHaveSingleItem();

        subset.GidToAdvance.Keys.ShouldBe(subset.UsedGids);
        subset.GidToAdvance.Keys.ShouldBeInOrder();
        subset.GidToUnicode.Count.ShouldBeLessThan(
            subset.GidToAdvance.Count,
            "the unicode map is partial and the advance map is not, so the two cannot be one member");
    }

    [Fact]
    public void The_advance_handed_over_is_not_the_shaped_advance_which_is_what_gives_FS07_4s_TJ_rule_work()
    {
        // The substance of RE-765. FS-07 §4's adjustments encode (nominalAdvance − adv_k), where
        // adv_k is the IR's shaped advance; if the handoff carried adv_k every adjustment would be
        // zero and the rule vacuous. Carlito kerns A before V by −89 design units, so the run's own
        // advance for A and the face's advance for A are two different numbers — and this member is
        // the second one, which is the only one a TJ adjustment can correct.
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText("AV");
        var usage = new GlyphUsage();
        usage.Add(line);

        FontSubset subset = new FontSubsetter(run.Resolver, run.Builder)
            .SubsetAll(usage, Location)
            .ShouldHaveSingleItem();

        IrGlyph kerned = line.Ops.ShouldHaveSingleItem().Glyphs[0];
        kerned.Gid.ShouldBe(CarlitoTables.CapitalA);
        kerned.AdvPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceA + CarlitoTables.KernAV));

        subset.GidToAdvance[CarlitoTables.CapitalA].ShouldBe((ushort)CarlitoTables.AdvanceA);
        CarlitoTables.Pt(subset.GidToAdvance[CarlitoTables.CapitalA]).ShouldNotBe(kerned.AdvPt);
    }

    [Fact]
    public void The_unitsPerEm_handed_over_is_the_faces_own_and_not_a_constant()
    {
        // §11.6 sends the em with the advances because the advances mean nothing without it, and
        // FS-07 cannot read head.unitsPerEm without a second sfnt reader. Two faces with two
        // different ems, so a hard-coded 1000 — or a hard-coded 2048 — is visible.
        SubsetFace(SubsetFaces.TrueType(), [0, SubsetFaces.SimpleGid])
            .UnitsPerEm.ShouldBe(SubsetFaces.UnitsPerEm);

        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();
        usage.Add(run.ShapeText("A"));

        new FontSubsetter(run.Resolver, run.Builder)
            .SubsetAll(usage, Location)
            .ShouldHaveSingleItem()
            .UnitsPerEm.ShouldBe((ushort)CarlitoTables.UnitsPerEm);
    }

    [Fact]
    public void An_em_of_1000_hands_the_faces_integers_over_unscaled()
    {
        // Why §11.6 hands design units rather than thousandths: a CIDFontType2's glyph space is
        // 1/1000 of text space, so for a face whose em is already 1000 the /W values are the
        // font's own integers and FS-07 scales by one. Pre-scaling here would have routed those
        // integers through a division and a multiplication for no gain.
        FontSubset subset = SubsetFace(SubsetFaces.TrueType(), [0, SubsetFaces.SimpleGid]);

        subset.UnitsPerEm.ShouldBe((ushort)1000);
        subset.GidToAdvance[0].ShouldBe((ushort)500);
        subset.GidToAdvance[SubsetFaces.SimpleGid].ShouldBe((ushort)503);
    }

    [Fact]
    public void A_retained_gid_in_the_trailing_advance_run_is_handed_the_last_entrys_advance()
    {
        // hmtx is numberOfHMetrics (advance, bearing) pairs followed by bearings alone, and a glyph
        // past the count repeats the last pair's advance. Read as a flat array it yields a left
        // side bearing instead — zero on this face — so a /W array built that way would tell a
        // viewer that every glyph of a monospaced tail is zero-wide. Six bundled faces have such a
        // run since ADR-018 (SfntFontTests.WithTrailingAdvanceRun), but their trailing glyphs are
        // ones no shaped run names, so a synthetic face is what puts named advances in the tail.
        FontSubset subset = SubsetFace(
            SubsetFaces.TrueTypeWithTrailingAdvanceRun(),
            [0, SubsetFaces.FirstComponentGid, SubsetFaces.SimpleGid, SubsetFaces.UnusedGid]);

        subset.GidToAdvance[0].ShouldBe((ushort)500);
        subset.GidToAdvance[SubsetFaces.FirstComponentGid].ShouldBe((ushort)501);
        subset.GidToAdvance[SubsetFaces.SimpleGid].ShouldBe(
            (ushort)501, "the first retained glyph of the trailing run");
        subset.GidToAdvance[SubsetFaces.UnusedGid].ShouldBe(
            (ushort)501, "the last glyph of the trailing run");
    }

    [Fact]
    public void The_advances_are_the_ones_inside_the_bytes_that_travel_with_them()
    {
        // The property §11.6 states and the reason the map is read out of the subset rather than
        // out of the source face: PDF requires a /W array and the font program it describes to
        // state one number, and §11.2's verbatim hmtx copy plus §11.3's original glyph ids are what
        // make that true. Re-read here through a parse of the handed-over bytes, so the claim is
        // about the two things FS-07 actually receives.
        using var run = new ShaperRun(TestOptions.Default);
        var usage = new GlyphUsage();
        usage.Add(run.ShapeText(TextFixtures.SubsetText));

        FontSubset subset = new FontSubsetter(run.Resolver, run.Builder)
            .SubsetAll(usage, Location)
            .ShouldHaveSingleItem();

        var embedded = SfntHorizontalMetrics.Read(SfntFont.Read(subset.SubsetBytes));

        subset.UnitsPerEm.ShouldBe(embedded.UnitsPerEm);
        foreach ((ushort gid, ushort advance) in subset.GidToAdvance)
        {
            advance.ShouldBe(embedded.AdvanceWidth(gid), $"gid {gid}");
        }
    }

    [Fact]
    public void A_CFF_flavoured_face_hands_advances_over_too()
    {
        // FS-06 §11.2 keeps the same `hmtx` for that flavour, so the handoff is not TrueType-only —
        // which is also where most of the 1000-em faces the design-unit choice is for come from.
        FontSubset subset = SubsetFace(CffFace.Font(), [0, 3]);

        subset.UnitsPerEm.ShouldBe(CffFace.UnitsPerEm);
        subset.GidToAdvance.Keys.ShouldBe([(ushort)0, (ushort)3]);
        subset.GidToAdvance[3].ShouldBe(CffFace.Advances[3]);
    }

    /// <summary>
    /// FS-06 §11.6's advance map, produced on each of §2's twenty-six faces rather than on the one a
    /// shaped run reaches.
    /// </summary>
    /// <param name="file">The face's file name.</param>
    [Theory]
    [MemberData(nameof(SfntFontTests.VendoredFaces), MemberType = typeof(SfntFontTests))]
    public void Every_bundled_face_hands_over_the_advances_its_own_hmtx_states(string file)
    {
        // §11.6's map is read back out of the subset the writer just produced, and that read is the
        // one thing on this front that sees a whole font file. Every other assertion about it
        // reaches exactly one real face: Carlito Regular, the only one the resolver hands a Latin
        // shaped run. The all-glyphs sweep below covers the other seven, but it calls the writer
        // directly and never builds a FontSubset, so no GidToAdvance is produced for them at all.
        //
        // The oracle is the source face's own hmtx, read before subsetting — §11.2 copies the table
        // verbatim and §11.3 keeps original glyph ids, so those are the numbers §11.6 promises
        // FS-07, and a writer that re-indexed or truncated hmtx for one face is what this catches.
        // Per face because the two families do not share the em the design units are measured in:
        // Carlito's is 2048 and Caladea's is 1000, the class FS-07 §4 scales by one.
        byte[] source = BundledFonts.Faces
            .Single(face => face.ResourceName == FontResourcePrefix + file)
            .ReadBytes();

        var stated = SfntHorizontalMetrics.Read(SfntFont.Read(source));

        // Every glyph the face declares, so the retained set is closed under §11.1's composite rule
        // whatever each face's outlines reference, and totality is asserted over the whole domain
        // rather than a sample of it.
        ushort[] retained = [.. Enumerable.Range(0, stated.GlyphCount).Select(static id => (ushort)id)];

        FontSubset subset = SubsetFace(source, retained);

        subset.UnitsPerEm.ShouldBe(stated.UnitsPerEm, customMessage: file);
        subset.GidToAdvance.Keys.ShouldBe(retained, customMessage: file);

        foreach (ushort gid in retained)
        {
            subset.GidToAdvance[gid].ShouldBe(
                stated.AdvanceWidth(gid), customMessage: $"{file} gid {gid}");
        }
    }

    // ---- Validity: the subset still parses, in the engines that will be asked ----

    [Fact]
    public void The_subset_opens_in_HarfBuzz_and_resolves_its_retained_code_points()
    {
        // A subset only this project can read is not a font. HarfBuzz parses the offset table, the
        // directory, head and maxp to open a face at all, and the retained cmap to turn a character
        // into a glyph — so this is FS-06 §11.4's round trip through one of the two engines that
        // will actually be asked, rather than through a reader in this repository.
        //
        // The ligature is deliberately reached by its own code point rather than by shaping "fi":
        // §11.2 retains no GSUB, so the subset draws f and i as themselves and that is correct. What
        // the subset does still answer is U+FB01, which its rebuilt cmap kept.
        byte[] subset = SubsetCarlito(FixtureRetainedGids);

        using var face = ShapingFont.Open(subset);

        face.UnitsPerEm.ShouldBe(CarlitoTables.UnitsPerEm);

        ShapedGlyphs ligature = face.Shape("ﬁ", Script.Latin);
        ligature.Count.ShouldBe(1);
        ligature.Infos[0].Codepoint.ShouldBe((uint)CarlitoTables.FiLigature);

        ShapedGlyphs accented = face.Shape("é", Script.Latin);
        accented.Count.ShouldBe(1);
        accented.Infos[0].Codepoint.ShouldBe((uint)CarlitoTables.SmallEAcute);
    }

    [Fact]
    public void The_subset_opens_in_SkiaSharp_and_still_names_its_family_and_resolves_its_glyphs()
    {
        // The other engine, and the one that reads the tables §11 rebuilt rather than only the ones
        // it copied: the family comes out of the retained `name` table and the glyph ids out of the
        // retained `cmap`.
        byte[] subset = SubsetCarlito(FixtureRetainedGids);

        using MemoryStream stream = new(subset, writable: false);
        using var typeface = SKTypeface.FromStream(stream);

        typeface.ShouldNotBeNull("SkiaSharp could not open the subset");
        typeface.FamilyName.ShouldBe(ShapedRuns.BundledFamily);
        typeface.GlyphCount.ShouldBe(CarlitoTables.GlyphCount);

        using var font = new SKFont(typeface);
        font.GetGlyph(CarlitoTables.FiLigatureCodePoint).ShouldBe(CarlitoTables.FiLigature);
        font.GetGlyph(CarlitoTables.SmallEAcuteCodePoint).ShouldBe(CarlitoTables.SmallEAcute);
    }

    [Fact]
    public void Every_table_checksum_and_head_checkSumAdjustment_follow_the_formats_own_procedure()
    {
        // The format's five steps: the field is zero while each table's checksum is entered in the
        // directory, then the whole file is summed, then 0xB1B0AFBA minus that sum is stored. The
        // head table's directory checksum is deliberately the one computed with the field zeroed,
        // which is what makes the last assertion the shape it is.
        byte[] subset = SubsetCarlito(FixtureRetainedGids);

        foreach (string tag in SubsetFaces.Tags(subset))
        {
            byte[] table = SubsetFaces.Table(subset, tag);
            uint expected = tag == "head" ? ChecksumWithZeroedAdjustment(table) : SubsetFaces.Checksum(table);
            SubsetFaces.DeclaredChecksum(subset, tag).ShouldBe(expected, tag);
        }

        SubsetFaces.Checksum(subset).ShouldBe(0xB1B0_AFBAu);
    }

    [Fact]
    public void The_subset_parses_through_this_projects_own_reader_and_measures()
    {
        byte[] subset = SubsetCarlito(FixtureRetainedGids);
        var metrics = SfntHorizontalMetrics.Read(SfntFont.Read(subset));

        metrics.UnitsPerEm.ShouldBe((ushort)CarlitoTables.UnitsPerEm);
        metrics.GlyphCount.ShouldBe((ushort)CarlitoTables.GlyphCount);
        metrics.AdvanceWidth(CarlitoTables.FiLigature).ShouldBe((ushort)CarlitoTables.AdvanceFiLigature);
        metrics.AdvanceWidth(CarlitoTables.Notdef).ShouldBe((ushort)CarlitoTables.AdvanceNotdef);
    }

    [Fact]
    public void The_subset_is_smaller_than_the_face_it_came_from()
    {
        // Not a size promise — §11.3 accepts the cost of keeping original ids and says so — but the
        // one number that shows the surgery happened at all. Carlito's glyf is 503 KiB of 613 KiB.
        byte[] subset = SubsetCarlito(FixtureRetainedGids);

        subset.Length.ShouldBeLessThan(CarlitoBytes.Length / 4);
    }

    // ---- The CFF flavour: FS-06 §11.2's set with `CFF ` for `glyf` and `loca` ----

    [Fact]
    public void An_otf_face_keeps_the_outlines_it_draws_and_the_rest_of_the_set()
    {
        // §11.3 for charstrings; what the smaller table holds is CffOutlineTests' to say. The wrapper
        // around it is the rest of §11.2's set, with cmap, name and post rebuilt exactly as on the
        // TrueType path.
        byte[] subset = Subset(CffFace.Font(), [0, 3]);

        SubsetFaces.Tags(subset).ShouldBe(
            ["CFF ", "OS/2", "cmap", "head", "hhea", "hmtx", "maxp", "name", "post"]);
        SubsetFaces.Table(subset, "CFF ").Length.ShouldBeLessThan(CffFace.Table().Length);
        BinaryPrimitives.ReadUInt32BigEndian(subset).ShouldBe(SyntheticSfnt.OpenTypeCffVersion);
        SubsetFaces.Names(subset).Select(static record => record.NameId).ShouldBe([1, 2, 6]);
        SubsetFaces.Cmap(subset)[4].ShouldBe(new Dictionary<int, ushort> { ['H'] = 3 });
    }

    [Fact]
    public void A_face_with_no_outlines_at_all_is_refused()
    {
        // Neither flavour's tables, so there is nothing to subset and nothing to guess. The synthetic
        // metrics face is the shape FS-06 §5's suites use, which is why it is worth saying that §11
        // does not accept it.
        byte[] noOutlines = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("cmap", SyntheticSfnt.Cmap((
                SyntheticSfnt.WindowsPlatform,
                SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(
                    (SubsetFaces.SimpleCodePoint, SubsetFaces.SimpleCodePoint, SubsetFaces.SimpleGid))))),
            ("head", SyntheticSfnt.Head(SubsetFaces.UnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(SubsetFaces.GlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 501, 502, 503, 504, 505)),
            ("maxp", SyntheticSfnt.Maxp(SubsetFaces.GlyphCount)));

        Should.Throw<FormatException>(() => Subset(noOutlines, [0]))
            .Message.ShouldContain("no outlines to subset");
    }

    // ---- Determinism ----

    [Fact]
    public void Subsetting_the_same_face_over_the_same_gids_twice_produces_the_same_bytes()
    {
        SubsetCarlito(FixtureRetainedGids).ShouldBe(SubsetCarlito(FixtureRetainedGids));
    }

    [Fact]
    public void Subsetting_reads_no_culture()
    {
        // FS-00 §3 R4: the output is a function of the input bytes and the options alone. The tag is
        // the part most exposed to a culture — it is characters derived from numbers — so both halves
        // are pinned under the two cultures that break a careless conversion.
        byte[] invariant = SubsetCarlito(FixtureRetainedGids);
        string tag = FontSubsetter.SubsetTag(Digest(CarlitoBytes), FixtureRetainedGids);

        foreach (string culture in (string[])[TestCultures.CommaDecimal, TestCultures.TurkishI])
        {
            TestCultures.In(culture, () =>
            {
                SubsetCarlito(FixtureRetainedGids).ShouldBe(invariant, culture);
                FontSubsetter.SubsetTag(Digest(CarlitoBytes), FixtureRetainedGids).ShouldBe(tag, culture);
            });
        }
    }

    // ---- Argument and font-defect refusals ----

    [Fact]
    public void A_gid_the_face_does_not_define_is_refused()
    {
        Should.Throw<FormatException>(() => Subset(SubsetFaces.TrueType(), [0, SubsetFaces.GlyphCount]))
            .Message.ShouldContain("maxp.numGlyphs");
    }

    [Fact]
    public void A_retained_set_that_is_empty_or_out_of_order_is_refused()
    {
        // The order is part of the contract rather than a convenience: §11.5 hashes the list
        // ascending, so a caller that handed it over unsorted would get a tag for a list nobody has.
        Should.Throw<ArgumentException>(() => Subset(SubsetFaces.TrueType(), []));
        Should.Throw<ArgumentException>(() => Subset(SubsetFaces.TrueType(), [3, 0]));
        Should.Throw<ArgumentException>(() => Subset(SubsetFaces.TrueType(), [0, 3, 3]));
    }

    [Fact]
    public void The_public_boundary_refuses_null_and_a_face_with_no_bytes()
    {
        using var run = new ShaperRun(TestOptions.Default);
        var subsetter = new FontSubsetter(run.Resolver, run.Builder);
        var usage = new GlyphUsage();
        ResolvedFont face = run.Resolver.Resolve(
            new FontKey(ShapedRuns.BundledFamily, Bold: false, Italic: false),
            Location);

        Should.Throw<ArgumentNullException>(() => new FontSubsetter(null!, run.Builder));
        Should.Throw<ArgumentNullException>(() => new FontSubsetter(run.Resolver, null!));
        Should.Throw<ArgumentNullException>(() => subsetter.SubsetAll(null!, Location));
        Should.Throw<ArgumentNullException>(() => subsetter.SubsetAll(usage, null!));
        Should.Throw<ArgumentNullException>(() => subsetter.Subset(null!, usage, Location));
        Should.Throw<ArgumentNullException>(() => usage.Add((ShapedCell)null!));
        Should.Throw<ArgumentNullException>(() => usage.Add((ShapedLine)null!));
        Should.Throw<ArgumentNullException>(() => usage.Add((ShapedVerticalText)null!));
        Should.Throw<ArgumentOutOfRangeException>(() => usage.RetainedGids(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => usage.GidToUnicode(-1));

        Should.Throw<ArgumentException>(() => subsetter.Subset(
            face with { FontBytes = [] },
            usage,
            Location));
    }

    // ---- Malformed composites: the two records the closure and the strip have to survive ----

    [Fact]
    public void A_composite_reference_cycle_closes_instead_of_recursing_for_ever()
    {
        // SfntGlyphSource.Closure's contract says a font whose composite references form a cycle
        // "terminates instead of overflowing the stack", and that such a font is not refused — its
        // records are copied verbatim, so the subset says what the source said. Nothing held that
        // claim, and the failure it describes is the one kind this project cannot report: a
        // StackOverflowException cannot be caught, so a malformed face reached through --fonts-dir
        // would kill the process at the last step of a conversion that had otherwise finished.
        //
        // Both shapes of the cycle are here. The self-reference is the one a single glyph can carry.
        foreach ((byte[] face, ushort[] closure, string shape) in ((byte[], ushort[], string)[])
        [
            (CyclicComposites(CycleSecondGid), [0, CycleFirstGid, CycleSecondGid], "1 → 2 → 1"),
            (CyclicComposites(CycleFirstGid), [0, CycleFirstGid], "1 → 1"),
        ])
        {
            byte[] subset = Subset(face, [0, CycleFirstGid]);

            // Every glyph the cycle reaches keeps the source's record, program-stripped and padded:
            // §11.3's answer to a malformed record is the bytes the source shipped, not a repair.
            foreach (ushort glyphId in closure)
            {
                SubsetFaces.ShouldRetainOutline(subset, face, glyphId, $"the cycle {shape} reaches it");
            }

            // And nothing beyond the closure rode along, so terminating did not mean retaining
            // everything: the self-reference case leaves glyph 2 empty at its own id.
            foreach (ushort glyphId in Enumerable
                .Range(0, CyclicGlyphCount)
                .Select(static id => (ushort)id)
                .Except(closure))
            {
                SubsetFaces.Outline(subset, glyphId).ShouldBeEmpty($"the cycle {shape} does not reach it");
            }

            // And the file is still a font, so the cycle was carried rather than patched around: the
            // reader that will be asked opens it and counts the glyphs the source had.
            SfntHorizontalMetrics.Read(SfntFont.Read(subset)).GlyphCount.ShouldBe(
                (ushort)CyclicGlyphCount,
                shape);
        }
    }

    [Fact]
    public void A_composite_record_that_ends_inside_its_own_component_fields_is_refused_as_a_format_defect()
    {
        // The component walk measures every field of a component record to find the next one, and it
        // bounds-checks the four bytes it reads rather than the ones it steps over — so a record
        // whose last component promises placement arguments it does not carry ends past its own
        // extent. SfntGlyphSource.OutlineWithoutInstructions documents that case as an
        // SfntFormatException ("the record ends inside ... a composite's component list"), and
        // FontSubsetter.Subset publishes it to callers as a FormatException. That is the assertion
        // here, because the type is the contract: FS-12's error path is what a conversion refuses
        // through, and a defect in a user-supplied face that surfaced as some other exception would
        // reach it as a crash rather than as a refusal.
        //
        // Reachable rather than hypothetical: FS-06 §1's resolution reads `name`, `OS/2` and `head`
        // and never walks glyf, so a face like this passes step 1 in silence, measures an MDW, shapes
        // a whole workbook, and is only opened here — at the last step of §11.
        byte[] face = TrueTypeWithTruncatedComposite(TruncatedArgsWithProgram);

        Should.Throw<FormatException>(() => Subset(face, [0, TruncatedCompositeGid]))
            .Message.ShouldContain(
                "component",
                customMessage: "the refusal has to name the field it ran out of");
    }

    [Fact]
    public void The_widest_component_overshoot_is_refused_by_the_same_rule_as_the_narrowest()
    {
        // The same walk, at the far end of its own arithmetic. WalkComponents steps over the
        // placement arguments and then the optional transform, bounding neither, so the cursor it
        // returns can be twelve bytes past the record rather than two: 16-bit arguments are four
        // bytes and a 2×2 transform is eight.
        //
        // This case is here because the narrow one does not pin the rule. A fix that bounded the
        // placement arguments alone — the field the first failure points at — would still read past
        // this record by eight bytes, and the suite would go green on a defect that had only been
        // narrowed. What FS-06 §11.2 requires is that a composite's components be measured, and the
        // measurement is the whole record.
        byte[] face = TrueTypeWithTruncatedComposite(TruncatedTransformWithProgram);

        Should.Throw<FormatException>(() => Subset(face, [0, TruncatedCompositeGid]))
            .Message.ShouldContain(
                "component",
                customMessage: "the refusal has to name the field it ran out of");
    }

    [Fact]
    public void A_truncated_composite_promising_no_program_is_refused_rather_than_carried()
    {
        // The silent half of the same defect, and the half no exception type describes. The strip in
        // CompositeWithoutInstructions slices to the walk's end only when some component set
        // WE_HAVE_INSTRUCTIONS, so a record that ends inside its placement arguments and promises no
        // program raises nothing at all: the closure walks it, the writer copies it, and the subset
        // carries a malformed composite whose dx and dy a rasterizer then reads out of the alignment
        // padding the writer happened to put after it. A subset that embeds bytes the format does not
        // define is the one outcome FS-06 §11's "the subset must still parse" rules out.
        //
        // Three doc comments in this change promise the refusal, and not one of them conditions it on
        // the flag: SfntSubsetWriter.Write refuses "a retained glyf record that ends inside its own
        // contour, instruction or component fields", and AppendComponents and WalkComponents both
        // refuse a record that "ends before its component list does" — which this record does.
        // Bounding the whole record inside the walk satisfies all three at once; validating the slice
        // in CompositeWithoutInstructions satisfies only the shapes that carry a program.
        byte[] face = TrueTypeWithTruncatedComposite(TruncatedArgsWithoutProgram);

        Should.Throw<FormatException>(() => Subset(face, [0, TruncatedCompositeGid]))
            .Message.ShouldContain(
                "component",
                customMessage: "the refusal has to name the field it ran out of");
    }

    [Fact]
    public void A_composite_that_ends_inside_its_transform_is_refused_and_says_so()
    {
        // The three refusals above all stop inside the placement arguments: their record is fourteen
        // bytes, its component header ends at fourteen, and every flags word they use promises at
        // least two argument bytes that are not there. So a bound written over `header + 4 +
        // arguments` alone — the arithmetic the widest case appears to ask for, since its sixteen-bit
        // arguments already overrun on their own — turns all three green while still walking past
        // this record by two. FS-06 §11.2's measurement is the whole component: arguments and
        // transform together.
        //
        // This is the record that separates the two. It carries its dx and dy in full and then stops,
        // with WE_HAVE_A_SCALE promising a scale word after them, so the arguments fit and the
        // transform does not. It is also the only case that reaches the second arm of the refusal's
        // own field arithmetic, which re-derives `header + 4 + arguments > outline.Length` to decide
        // which field to name — untaken by every other face in this suite, and therefore free to be
        // wrong.
        byte[] face = TrueTypeWithTruncatedComposite(
            TruncatedScaleAfterArguments,
            placementBytes: XyArgumentBytes);

        FormatException refusal = Should.Throw<FormatException>(
            () => Subset(face, [0, TruncatedCompositeGid]));

        refusal.Message.ShouldContain(
            "transform",
            customMessage: "the record ends inside the transform, not inside the arguments");
        refusal.Message.ShouldNotContain(
            "placement arguments",
            customMessage: "naming the field the record does carry sends the reader to the wrong one");
    }

    [Fact]
    public void A_composite_whose_components_end_exactly_at_the_record_end_is_kept()
    {
        // The bound has to be inclusive, and this is the case that says so on a face rather than on a
        // comment. Same builder and the same flags word as the silent refusal two tests up
        // (ARGS_ARE_XY_VALUES, no transform, no program); the only thing that moves is that the two
        // bytes those flags promise are now in the record. The component's last field therefore ends
        // at exactly the record's own end, which is well-formed — so the verdict flips from refusal
        // to acceptance on the record's length alone, which is the whole content of `>` rather than
        // `>=`.
        //
        // The_component_bound_refuses_no_composite_the_bundled_faces_carry covers this too, but only
        // through whichever vendored faces happen to be short-loca and unpadded: Caladea's records
        // end exactly, Carlito's are padded and end slack. That makes the inclusiveness of the bound
        // a property of FS-06 §2's current bundle rather than of the walk. Here it is neither
        // bundle-dependent nor slow, and it states the rule where it cannot drift.
        byte[] face = TrueTypeWithTruncatedComposite(
            TruncatedArgsWithoutProgram,
            placementBytes: XyArgumentBytes);

        byte[] subset = Subset(face, [0, TruncatedCompositeGid]);

        // Kept, not merely tolerated: the record came over whole, so the walk measured it and the
        // writer copied it rather than emptying a glyph it could not read.
        SubsetFaces.Outline(subset, TruncatedCompositeGid).ShouldBe(
            SubsetFaces.Outline(face, TruncatedCompositeGid),
            "the well-formed composite is carried byte for byte");
    }

    [Fact]
    public void The_component_bound_refuses_no_composite_the_bundled_faces_carry()
    {
        // The other side of the three refusals above. What they ask of the component walk is a bound
        // it did not have, and the thing a new bound must not do is refuse a well-formed record —
        // which every other subset in this suite is too narrow to say, because it retains a handful
        // of gids whose closure reaches a few dozen composites. Here every glyph each face defines
        // is retained, so every composite record in FS-06 §2's twenty-six bundled faces is walked,
        // measured and written.
        //
        // The counts are pinned per face because "nothing threw" is equally what a sweep that walked
        // no composite at all would report. They are counted here off each source record's own
        // numberOfContours, and they were measured out of the vendored files by a reader outside this
        // project — 4955 records over the eight, of which the 1387 of Carlito Regular are the figure
        // SfntGlyphSource's own remarks quote. Carlito BoldItalic is the row worth reading twice: it
        // ships fully decomposed and carries none, which is why no single face can stand in for the
        // bundle here.
        Dictionary<string, int> composites = [];

        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            byte[] source = face.ReadBytes();
            ushort glyphCount = SfntHorizontalMetrics.Read(SfntFont.Read(source)).GlyphCount;
            byte[] subset = Subset(
                source,
                [.. Enumerable.Range(0, glyphCount).Select(static id => (ushort)id)]);

            IReadOnlyList<uint> sourceLoca = SubsetFaces.Loca(source);
            IReadOnlyList<uint> subsetLoca = SubsetFaces.Loca(subset);
            byte[] glyf = SubsetFaces.Table(source, "glyf");
            int walked = 0;

            subsetLoca.Count.ShouldBe(glyphCount + 1, face.ResourceName);
            for (int glyphId = 0; glyphId < glyphCount; glyphId++)
            {
                if (sourceLoca[glyphId + 1] == sourceLoca[glyphId])
                {
                    continue;
                }

                // Every record the source had came over as a record of its own, so the sweep really
                // did carry the whole face rather than empty the glyphs it could not measure.
                subsetLoca[glyphId + 1].ShouldBeGreaterThan(
                    subsetLoca[glyphId],
                    $"{face.ResourceName} glyph {glyphId} lost its outline");

                if (BinaryPrimitives.ReadInt16BigEndian(glyf.AsSpan((int)sourceLoca[glyphId])) < 0)
                {
                    walked++;
                }
            }

            composites[face.ResourceName[FontResourcePrefix.Length..]] = walked;
        }

        // In the manifest's own order, which BundledFonts.Faces is pinned to elsewhere.
        composites.ShouldBe(new Dictionary<string, int>
        {
            ["Carlito-Regular.ttf"] = 1387,
            ["Carlito-Bold.ttf"] = 1400,
            ["Carlito-Italic.ttf"] = 1364,
            ["Carlito-BoldItalic.ttf"] = 0,
            ["Caladea-Regular.ttf"] = 189,
            ["Caladea-Bold.ttf"] = 189,
            ["Caladea-Italic.ttf"] = 213,
            ["Caladea-BoldItalic.ttf"] = 213,
            ["LiberationSans-Regular.ttf"] = 1076,
            ["LiberationSans-Bold.ttf"] = 1092,
            ["LiberationSans-Italic.ttf"] = 1082,
            ["LiberationSans-BoldItalic.ttf"] = 1101,
            ["LiberationSerif-Regular.ttf"] = 1021,
            ["LiberationSerif-Bold.ttf"] = 1069,
            ["LiberationSerif-Italic.ttf"] = 1054,
            ["LiberationSerif-BoldItalic.ttf"] = 1077,
            ["LiberationMono-Regular.ttf"] = 997,
            ["LiberationMono-Bold.ttf"] = 1012,
            ["LiberationMono-Italic.ttf"] = 1000,
            ["LiberationMono-BoldItalic.ttf"] = 1015,
            ["Selawik-Regular.ttf"] = 91,
            ["Selawik-Bold.ttf"] = 91,
            ["Gelasio-Regular.ttf"] = 638,
            ["Gelasio-Bold.ttf"] = 638,
            ["Gelasio-Italic.ttf"] = 642,
            ["Gelasio-BoldItalic.ttf"] = 642,
        });
    }

    /// <summary>Where the bundled faces live in the assembly, as the four sibling suites name it.</summary>
    private const string FontResourcePrefix = "Rendlio.Text.Assets.Fonts.";

    /// <summary>The vendored Carlito Regular's bytes — the face FS-06 §2 bundles and §6 shapes with.</summary>
    private static byte[] CarlitoBytes { get; } = BundledFonts.Faces
        .Single(static face =>
            face.Family == ShapedRuns.BundledFamily && !face.Bold && !face.Italic)
        .ReadBytes();

    /// <summary>Subsets one font file directly through the writer FS-06 §11.2–§11.4 is about.</summary>
    /// <param name="fontFile">The source font file.</param>
    /// <param name="retainedGids">The retained gid set, ascending.</param>
    /// <returns>The subset font file.</returns>
    private static byte[] Subset(byte[] fontFile, ushort[] retainedGids) =>
        SfntSubsetWriter.Write(fontFile, retainedGids);

    /// <summary>Subsets the vendored Carlito Regular.</summary>
    /// <param name="retainedGids">The retained gid set, ascending.</param>
    /// <returns>The subset font file.</returns>
    private static byte[] SubsetCarlito(ushort[] retainedGids) => Subset(CarlitoBytes, retainedGids);

    /// <summary>
    /// A face whose composite references form a cycle: glyph <see cref="CycleSecondGid"/> is drawn
    /// out of <see cref="CycleFirstGid"/>, and <see cref="CycleFirstGid"/> is drawn out of whichever
    /// glyph the caller names.
    /// </summary>
    /// <remarks>
    /// Malformed on purpose, and no font tool would emit it — which is exactly why the closure's
    /// termination claim needs a face built by hand. Naming glyph <see cref="CycleSecondGid"/> makes
    /// the two-glyph cycle; naming <see cref="CycleFirstGid"/> makes the self-reference, and leaves
    /// glyph <see cref="CycleSecondGid"/> outside the closure so that "it terminated" and "it
    /// retained everything" cannot be confused.
    /// </remarks>
    /// <param name="firstComponent">The glyph <see cref="CycleFirstGid"/> is drawn out of.</param>
    /// <returns>The font file.</returns>
    private static byte[] CyclicComposites(ushort firstComponent)
    {
        (byte[] glyf, byte[] loca) = SyntheticSfnt.Outlines(
            SyntheticSfnt.SimpleGlyph(100),                 // 0 — .notdef, a real outline
            SyntheticSfnt.CompositeGlyph(firstComponent),    // 1
            SyntheticSfnt.CompositeGlyph(CycleFirstGid));    // 2

        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(fsType: 0, fsSelection: 0x0040)),
            ("cmap", SyntheticSfnt.Cmap((
                SyntheticSfnt.WindowsPlatform,
                SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(
                    (SubsetFaces.SimpleCodePoint, SubsetFaces.SimpleCodePoint, CycleFirstGid))))),
            ("glyf", glyf),
            ("head", SyntheticSfnt.Head(SubsetFaces.UnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(CyclicGlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 501, 502)),
            ("loca", loca),
            ("maxp", SyntheticSfnt.Maxp(CyclicGlyphCount)),
            ("name", SubsetFaces.Name()),
            ("post", SyntheticSfnt.Post()));
    }

    /// <summary>
    /// A face whose one composite record stops <paramref name="placementBytes"/> after its
    /// component's glyph index, so whatever its flags promise beyond that — the placement arguments,
    /// and the transform when it asks for one — is not in it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Built with a hand-written <c>loca</c> rather than through
    /// <see cref="SyntheticSfnt.Outlines"/>, because that helper pads every record to a four-byte
    /// boundary — and the padding is precisely what would make the missing fields readable again and
    /// the record well-formed after all. The entry is <c>14 + placementBytes</c> and <c>loca</c> says
    /// the same.
    /// </para>
    /// <para>
    /// Both arguments move independently, and separating them is the point: with
    /// <paramref name="placementBytes"/> at zero the flags alone decide how far past its own end the
    /// walk's arithmetic lands, and with the flags held still the length alone decides whether the
    /// record is malformed at all. The second is what
    /// <see cref="A_composite_whose_components_end_exactly_at_the_record_end_is_kept"/> and
    /// <see cref="A_truncated_composite_promising_no_program_is_refused_rather_than_carried"/> are:
    /// one flags word, two lengths, opposite verdicts.
    /// </para>
    /// </remarks>
    /// <param name="componentFlags">
    /// The component record's <c>flags</c> word. <c>MORE_COMPONENTS</c> must not be in it — a walk
    /// that is told another record follows refuses on the next iteration's own bounds check, which is
    /// the path that already works.
    /// </param>
    /// <param name="placementBytes">
    /// How many bytes of the placement arguments and transform are actually present after the
    /// component header. Must be even, so the record stays expressible in the short <c>loca</c>
    /// below.
    /// </param>
    /// <returns>The font file.</returns>
    private static byte[] TrueTypeWithTruncatedComposite(int componentFlags, int placementBytes = 0)
    {
        byte[] notdef = SyntheticSfnt.SimpleGlyph(100);
        byte[] truncated =
        [
            0xFF, 0xFF,             // numberOfContours = -1 — composite
            0x00, 0x00, 0x00, 0x00, // xMin, yMin
            0x01, 0xF4, 0x01, 0xF4, // xMax, yMax
            (byte)((componentFlags >> 8) & 0xFF), (byte)(componentFlags & 0xFF),
            0x00, 0x00,             // glyphIndex = 0 — and then dx and dy, as far as they go
            .. new byte[placementBytes],
        ];

        int second = (notdef.Length + 3) & ~3;
        byte[] glyf = new byte[second + truncated.Length];
        notdef.CopyTo(glyf, 0);
        truncated.CopyTo(glyf, second);

        // Short format, matching the indexToLocFormat of 0 that SyntheticSfnt.Head writes, so every
        // offset is stored halved. Both are even, so both are expressible.
        byte[] loca =
        [
            0, 0,
            (byte)((second / 2) >> 8), (byte)((second / 2) & 0xFF),
            (byte)((glyf.Length / 2) >> 8), (byte)((glyf.Length / 2) & 0xFF),
        ];

        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(fsType: 0, fsSelection: 0x0040)),
            ("cmap", SyntheticSfnt.Cmap((
                SyntheticSfnt.WindowsPlatform,
                SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(
                    (SubsetFaces.SimpleCodePoint, SubsetFaces.SimpleCodePoint, TruncatedCompositeGid))))),
            ("glyf", glyf),
            ("head", SyntheticSfnt.Head(SubsetFaces.UnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(2)),
            ("hmtx", SyntheticSfnt.Hmtx(500, 501)),
            ("loca", loca),
            ("maxp", SyntheticSfnt.Maxp(2)),
            ("name", SubsetFaces.Name()),
            ("post", SyntheticSfnt.Post()));
    }

    /// <summary>
    /// Subsets one synthetic face through the public boundary, so the handoff record is the thing
    /// under test rather than the writer beneath it.
    /// </summary>
    /// <param name="fontFile">The source font file.</param>
    /// <param name="retainedGids">The retained gid set, ascending.</param>
    /// <returns>The handoff.</returns>
    private static FontSubset SubsetFace(byte[] fontFile, ushort[] retainedGids)
    {
        using var run = new ShaperRun(TestOptions.Default);
        var face = new ResolvedFont(
            0,
            new FontKey(SubsetFaces.Family, Bold: false, Italic: false),
            SubsetFaces.Family,
            UsedBold: false,
            UsedItalic: false,
            FontSource.UserDir,
            SubstitutionReason: null,
            fontFile,
            Convert.ToHexString(SHA256.HashData(fontFile)).ToLowerInvariant(),
            SyntheticStyle.None);

        return new FontSubsetter(run.Resolver, run.Builder)
            .Subset(face, retainedGids, new SortedDictionary<ushort, string>(), Location);
    }

    /// <summary>The 32 digest bytes of one font file — FS-06 §11.5's pinned first operand.</summary>
    /// <param name="fontFile">The font file.</param>
    /// <returns>The digest bytes.</returns>
    private static byte[] Digest(byte[] fontFile) => SHA256.HashData(fontFile);

    /// <summary>
    /// A <c>head</c> table's checksum with <c>checkSumAdjustment</c> zeroed — the value the format's
    /// procedure says belongs in the directory.
    /// </summary>
    /// <param name="head">The table bytes.</param>
    /// <returns>The checksum.</returns>
    private static uint ChecksumWithZeroedAdjustment(byte[] head)
    {
        byte[] zeroed = [.. head];
        BinaryPrimitives.WriteUInt32BigEndian(zeroed.AsSpan(8), 0);
        return SubsetFaces.Checksum(zeroed);
    }

    /// <summary>
    /// The <c>idRangeOffset</c> of every segment of a subset's format 4 subtable — zero for a delta
    /// segment, non-zero for one that points into the glyph array.
    /// </summary>
    /// <param name="subset">The subset font file.</param>
    /// <returns>One offset per segment, in segment order.</returns>
    private static List<int> Format4RangeOffsets(byte[] subset)
    {
        byte[] cmap = SubsetFaces.Table(subset, "cmap");

        // The first encoding record's subtable, which the writer always files under platform 3 /
        // encoding 1 and always writes as format 4.
        int subtable = (int)BinaryPrimitives.ReadUInt32BigEndian(cmap.AsSpan(8));
        BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(subtable)).ShouldBe((ushort)4);

        int segmentCount = BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(subtable + 6)) / 2;
        int rangeOffsets = subtable + 14 + (6 * segmentCount) + 2;

        var offsets = new List<int>(segmentCount);
        for (int segment = 0; segment < segmentCount; segment++)
        {
            offsets.Add(BinaryPrimitives.ReadUInt16BigEndian(cmap.AsSpan(rangeOffsets + (segment * 2))));
        }

        return offsets;
    }
}
