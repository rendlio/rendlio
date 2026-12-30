using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Ir;
using Rendlio.Ir.Tests;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §13's outline service: one glyph's <c>glyf</c> record as FS-08 §3.1's four commands, in
/// points, glyph origin at <c>(0, 0)</c>, +y down (FS-00 §6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Ground truth is the vendored binaries' own records, not another renderer.</b> Every
/// design-unit coordinate pinned below was read out of the committed face — the same discipline
/// <see cref="CarlitoTables"/> states for the gids and advances — and the arithmetic that turns it
/// into points is one multiplication and one division, written out per case so each row can be
/// checked by hand. Nothing here is captured from SkiaSharp, from a platform scaler, or from this
/// front's own PNG rasteriser.
/// </para>
/// <para>
/// <b>Two programs that are not ours agree with the decoder.</b> <see cref="SfntGlyphOutlines"/> is
/// the only one in the tree, and <c>tests/Rendlio.Render.Png.Tests/TrueTypeFaceTests.cs</c> holds it
/// to the platform's scaler, DirectWrite or FreeType, over every glyph of every bundled face.
/// </para>
/// <para>
/// <b>The digests are the cross-platform claim.</b> A <c>glyf</c> record is integers and the scale
/// to points is IEEE binary64 over the same operands on every host, so the whole-face renderings
/// hashed below are the same bytes on win-x64 and linux-x64 — pinned by constant, as
/// <c>TXT/subset-determinism</c> pins its two, so both platforms assert against one value rather
/// than against each other.
/// </para>
/// </remarks>
public sealed class GlyphOutlineTests
{
    private const string FontResourcePrefix = "Rendlio.Text.Assets.Fonts.";

    /// <summary>The em square the synthetic faces use, so their arithmetic reads in per-mille.</summary>
    private const ushort SyntheticUnitsPerEm = 1000;

    /// <summary>
    /// The size the sweeps below outline at. An ordinary cell size rather than a convenient one:
    /// 12 pt over a 2048-unit em is not a terminating fraction, which is what makes the digests a
    /// statement about binary64 agreement rather than about integers surviving a multiply.
    /// </summary>
    private const double SweepSizePt = 12.0;

    /// <summary>Where the fillPath assertion sets the pen down: an ordinary origin on the page.</summary>
    private const double PenXPt = 72.0;

    /// <summary>The baseline the same assertion draws on, far enough down to leave the ink on A4.</summary>
    private const double PenYPt = 720.0;

    /// <summary>Opaque black as FS-08 §4 spells a colour: <c>0xRRGGBBAA</c>.</summary>
    private const uint InkRgba = 0x000000FFu;

    /// <summary>A4's width in points, for the page the validator is handed.</summary>
    private const double A4WidthPt = 595.276;

    /// <summary>A4's height in points.</summary>
    private const double A4HeightPt = 841.89;

    /// <summary>
    /// Carlito's <c>fi</c> ligature (gid 67) places its <c>i</c> component this many design units
    /// along x — read out of the composite record, whose two drawing components are gids 75 and 193
    /// under a plain <c>ARGS_ARE_XY_VALUES</c> offset with no transform.
    /// </summary>
    private const double FiSecondComponentDx = 607.0;

    /// <summary>
    /// Every glyph of every vendored face, outlined at <see cref="SweepSizePt"/>: how many draw ink,
    /// and the SHA-256 of the whole face's rendering.
    /// </summary>
    private static readonly (string File, int Glyphs, int Drawn, int Segments, string Digest)[] PinnedFaces =
    [
        ("Carlito-Regular.ttf", 2783, 2754, 106361, "716c3f37009989d14513e821083c6826be52bf6aee450a2cd8f253070d73bf7c"),
        ("Carlito-Bold.ttf", 2783, 2754, 107671, "2b332d2b8e9f18d5b2c4ea466cc9128e278b9ae7c874fa46a66e76e2fe45df77"),
        ("Carlito-Italic.ttf", 2783, 2754, 105633, "911e3e84e6f703bf542d01e63338dd94f51b36584df4c31f28d59a2ed784d848"),
        ("Carlito-BoldItalic.ttf", 2782, 2754, 106994, "0070ce9f53a1c8b42336d1633d344b8cdafd03a4652741a25f95d3a53d4ef152"),
        ("Caladea-Regular.ttf", 464, 460, 13656, "8cde5aa5d694c5affba5b3428dfe5d9b30645abd99db45eaf7793026bbcc9c77"),
        ("Caladea-Bold.ttf", 464, 460, 13999, "95d46399a55f383f1ee02f262181baab34146ab80af6b0edf93352aec95a8c30"),
        ("Caladea-Italic.ttf", 459, 455, 14340, "8632e52c378d8f0b893551ec62492ea10c0320fed523432b7871f7b952437ae7"),
        ("Caladea-BoldItalic.ttf", 459, 455, 14315, "14af210c2f9327f227013eb5e8c16993b3797176713c72c569f585f004ed267a"),
        ("LiberationSans-Regular.ttf", 2620, 2603, 63784, "2ec1639a8dd91d7a6eea9e0c1ee8287fc1e18c8b186ee68d8b5161731bed2c06"),
        ("LiberationSans-Bold.ttf", 2620, 2601, 63108, "e352b43eeeea713114f3c832545b4b89c1e2a8210d29d165a317be4390be14b7"),
        ("LiberationSans-Italic.ttf", 2622, 2604, 66135, "62857cb78b0ab5471aac72ad962c38f3aff6d2bc82455530a79114df1efedc67"),
        ("LiberationSans-BoldItalic.ttf", 2622, 2602, 66484, "c4c2e5df63cbaf1581ecb28fa6c060ed450f031522c9c983a119f625752bde52"),
        ("LiberationSerif-Regular.ttf", 2602, 2583, 76962, "85c95ff3e505d90b94e38d4ebc8129fbac5f6cced0ecc91465ef8118d2f45759"),
        ("LiberationSerif-Bold.ttf", 2602, 2583, 76917, "dd8930afd26873bef15bae718fe41ffcbf634e32ffd0c3a273ee6446f7cceeb0"),
        ("LiberationSerif-Italic.ttf", 2610, 2591, 78260, "c11edaa8277b0543fc704593c1e143e5d5b4d078056800e7588835c6c7e11f9d"),
        ("LiberationSerif-BoldItalic.ttf", 2605, 2586, 77508, "131fe7d936ad2badc748b1f5cb5d89b4f212310be529559513147e91efd240c0"),
        ("LiberationMono-Regular.ttf", 2423, 2410, 60954, "21091d932a26632eec0a406036b08584476ea059ad764d58c657ceab9a7953ac"),
        ("LiberationMono-Bold.ttf", 2423, 2410, 61157, "de7bdb9063d61eb41270213b5a289242c72cbdb6f5c83e1073e5f872d206abce"),
        ("LiberationMono-Italic.ttf", 2425, 2412, 64641, "f09dae6cb543659d061f2dedb6ea3aa33fd3c90cce9c408f90db6c129585daab"),
        ("LiberationMono-BoldItalic.ttf", 2425, 2412, 64455, "96fd091e6582df509a4ec523db079659734c5a615c06e4c182bfa4786842ccde"),
        ("Selawik-Regular.ttf", 352, 349, 8473, "4b4196269984798ab296361021d451c7ee288e2dc0233f9a228c13b6d9eb89c4"),
        ("Selawik-Bold.ttf", 352, 349, 8321, "621245a32d991cc8cd2c8a9804f2c9b5eae3ad0938b3f0b41517c394710e0791"),
        ("Gelasio-Regular.ttf", 1070, 1048, 49764, "f5ecaea9a07b89688e2365c5429aa8d3d23674e3dea76cf0f9bd02289ae03427"),
        ("Gelasio-Bold.ttf", 1070, 1048, 49472, "3072da99502957aaa86775a8151d084c0294771e5d21c1a1b6a425033d7f1bc6"),
        ("Gelasio-Italic.ttf", 1069, 1048, 50970, "88ebc3339a61db752155c9538446c27cd97f7cc259d860ec3e5027be896c0cbf"),
        ("Gelasio-BoldItalic.ttf", 1069, 1048, 51168, "49aa3aa5fb3b2eca7c8c7726321b05274d2cd0c62d5416d248a82447216b341f"),
    ];

    /// <summary>The twenty-six vendored faces, by file name.</summary>
    /// <returns>One row per face.</returns>
    public static TheoryData<string> VendoredFaces()
    {
        TheoryData<string> data = [];
        foreach ((string file, _, _, _, _) in PinnedFaces)
        {
            data.Add(file);
        }

        return data;
    }

    /// <summary>The twenty-six faces with their pinned census and digest.</summary>
    /// <returns>One row per face.</returns>
    public static TheoryData<string, int, int, int, string> PinnedFaceCensus()
    {
        TheoryData<string, int, int, int, string> data = [];
        foreach ((string file, int glyphs, int drawn, int segments, string digest) in PinnedFaces)
        {
            data.Add(file, glyphs, drawn, segments, digest);
        }

        return data;
    }

    [Fact]
    public void A_simple_glyphs_segments_are_its_records_own_points()
    {
        // Carlito-Regular's 'H' (gid 15, CarlitoTables.CapitalH) is one contour of twelve on-curve
        // points and no curve at all — the readable case for "the segments are the record". Asked
        // for at a size equal to the face's own em, the scale is 1 and the coordinates below ARE
        // the design units in the font file, with only FS-00 §6's y flip applied.
        GlyphOutlineSource carlito = Open("Carlito-Regular.ttf");

        Render(carlito.Outline(CarlitoTables.CapitalH, carlito.UnitsPerEm)).ShouldBe(
            "M 1136 0;L 953 0;L 953 -596;L 323 -596;L 323 0;L 140 0;L 140 -1314;L 323 -1314;"
            + "L 323 -729;L 953 -729;L 953 -1314;L 1136 -1314;Z;",
            "Carlito-Regular gid 15's twelve points, in design units with y down.");
    }

    [Fact]
    public void A_coordinate_is_its_design_units_times_the_size_over_the_em()
    {
        // The same glyph at a real cell size. Carlito's em is 2048, so each product below is an
        // exact binary fraction and can be checked by hand: 1136 × 11 / 2048 = 6.1015625,
        // 1314 × 11 / 2048 = 7.0576171875, 953 × 11 / 2048 = 5.11865234375,
        // 596 × 11 / 2048 = 3.201171875, 323 × 11 / 2048 = 1.73486328125,
        // 140 × 11 / 2048 = 0.751953125 and 729 × 11 / 2048 = 3.91552734375.
        GlyphOutlineSource carlito = Open("Carlito-Regular.ttf");

        Render(carlito.Outline(CarlitoTables.CapitalH, 11.0)).ShouldBe(
            "M 6.1015625 0;L 5.11865234375 0;L 5.11865234375 -3.201171875;"
            + "L 1.73486328125 -3.201171875;L 1.73486328125 0;L 0.751953125 0;"
            + "L 0.751953125 -7.0576171875;L 1.73486328125 -7.0576171875;"
            + "L 1.73486328125 -3.91552734375;L 5.11865234375 -3.91552734375;"
            + "L 5.11865234375 -7.0576171875;L 6.1015625 -7.0576171875;Z;");
    }

    [Fact]
    public void The_y_axis_is_flipped_and_a_baseline_zero_stays_positive()
    {
        // A glyf record's y grows upward and the IR's grows downward (FS-00 §6), so an upright
        // capital sits entirely at or below the origin, and its baseline points are the exact zero
        // rather than a small negative. The sign of that zero is asserted separately because
        // ShouldBe cannot see it — +0 and -0 compare equal — and the invariant it belongs to is
        // both axes' and is stated in full by
        // A_coordinate_this_type_hands_back_is_never_a_negative_zero.
        GlyphOutlineSource carlito = Open("Carlito-Regular.ttf");
        IReadOnlyList<IrPathSeg> capitalH = carlito.Outline(CarlitoTables.CapitalH, 11.0);

        foreach (IrPathSeg segment in capitalH)
        {
            for (int index = 1; index < segment.Args.Length; index += 2)
            {
                segment.Args[index].ShouldBeLessThanOrEqualTo(0.0);
            }
        }

        double baseline = capitalH[0].Args[1];
        baseline.ShouldBe(0.0);
        double.IsNegative(baseline).ShouldBeFalse("the baseline y of an upright capital is +0, not -0.");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(2781)]
    public void A_glyph_with_no_ink_returns_no_segments(int gid)
    {
        // Two ways a face draws nothing, and both are answered with an empty list rather than a
        // null: gid 2 is Carlito's space, whose glyf entry the face leaves empty, and gid 2781 is
        // the single on-curve point its composites match other components against — a contour with
        // no edge, which a decomposer emits a move and a close for and which reaches a scan
        // converter as nothing. The point still counts while decoding, so a composite's point
        // matching numbers it as the format does.
        Open("Carlito-Regular.ttf").Outline((ushort)gid, 11.0).ShouldBeEmpty();
    }

    [Fact]
    public void A_composite_is_its_components_placed_where_its_record_puts_them()
    {
        // Carlito's fi ligature — gid 67, CarlitoTables.FiLigature — is composite over gids 2781,
        // 75 and 193. 1387 of the face's 2783 glyphs are composite, so this is the common case
        // rather than an edge (SfntGlyphSource's own remarks). Its record places the components by
        // ARGS_ARE_XY_VALUES offsets and declares no transform: the f at the origin, the i at
        // +607 design units along x, and the anchor point contributing no segments at all.
        GlyphOutlineSource carlito = Open("Carlito-Regular.ttf");
        double em = carlito.UnitsPerEm;

        IReadOnlyList<IrPathSeg> ligature = carlito.Outline(CarlitoTables.FiLigature, em);
        IReadOnlyList<IrPathSeg> f = carlito.Outline(75, em);
        IReadOnlyList<IrPathSeg> i = carlito.Outline(193, em);

        f.Count.ShouldBe(25);
        i.Count.ShouldBe(18);
        ligature.Count.ShouldBe(f.Count + i.Count);

        // The f is at the origin, so its half is equal byte for byte.
        Render(ligature.Take(f.Count).ToList()).ShouldBe(Render(f));

        // The i's half is equal to within a last bit, and the residue is the point of the case:
        // the format places a component in DESIGN UNITS, so the +607 is inside the operands the
        // ⅔ raise is computed from, where translating an already-outlined component would add it
        // afterwards. Same curve either way; not the same double. It is why the decode scales to
        // points once, at the very end, and never per component.
        IrPathSeg[] placed = Translated(i, FiSecondComponentDx, 0.0);
        for (int index = 0; index < placed.Length; index++)
        {
            IrPathSeg actual = ligature[f.Count + index];
            actual.Cmd.ShouldBe(placed[index].Cmd);
            for (int arg = 0; arg < placed[index].Args.Length; arg++)
            {
                actual.Args[arg].ShouldBe(placed[index].Args[arg], 1e-9);
            }
        }
    }

    [Fact]
    public void A_components_transform_is_applied_in_design_units_before_its_offset()
    {
        // The format applies a component's 2×2 in design units and then places it, which is why the
        // decode scales to points only at the very end. A 0.5 scale (F2Dot14 0x2000) over a 200-unit
        // square gives a 100-unit one, and the unscaled offset (100, 300) is applied as written —
        // SCALED_COMPONENT_OFFSET is absent, and the format's default is the offset as spelled.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(new Component(1, 100, 300, WordArguments: true, Transform: [0.5])));

        GlyphOutlineSource outlines = Open(face);

        Render(outlines.Outline(2, SyntheticUnitsPerEm)).ShouldBe(
            "M 100 -300;L 200 -300;L 200 -400;L 100 -400;Z;");
    }

    [Fact]
    public void The_two_by_two_is_read_in_record_order_so_scale01_and_scale10_cannot_be_swapped()
    {
        // The format stores xscale, scale01, scale10, yscale, and every TrueType loader applies them
        // as x' = a·x + c·y, y' = b·x + d·y. The uniform-scale arm above cannot say so: there
        // b = c = 0 and a = d, so transposing the two — the classic loader bug — is invisible under
        // it. Here scale01 = 0.5 with scale10 = 0, which shears the square's y by half its x:
        // (200,0) rises to (200,100) and (200,200) to (200,300), while every x is untouched.
        // Transposed, the x values would move instead and the y values would not.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(new Component(1, 0, 0, Transform: [1.0, 0.5, 0.0, 1.0])),
            Composite(new Component(1, 0, 0, Transform: [1.5, 0.5])));

        GlyphOutlineSource outlines = Open(face);

        Render(outlines.Outline(2, SyntheticUnitsPerEm)).ShouldBe(
            "M 0 0;L 200 -100;L 200 -300;L 0 -200;Z;",
            "WE_HAVE_A_TWO_BY_TWO: scale01 = 0.5 shears y, not x.");

        // And the third spelling beside it — WE_HAVE_AN_X_AND_Y_SCALE, the only other arm that can
        // make a and d differ: x stretched by 1.5, y halved.
        Render(outlines.Outline(3, SyntheticUnitsPerEm)).ShouldBe(
            "M 0 0;L 300 0;L 300 -100;L 0 -100;Z;");
    }

    [Fact]
    public void A_component_offset_is_scaled_only_when_the_record_asks_for_it()
    {
        // The format's default is the offset as written. SCALED_COMPONENT_OFFSET asks for it to be
        // scaled, and FreeType does that also where UNSCALED_COMPONENT_OFFSET stands beside it
        // (FS-06 §13 rule 8). Half scale with an offset of (200, 400): scaled it lands at (100, 200).
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(new Component(1, 200, 400, WordArguments: true, Transform: [0.5], ScaledOffset: true)),
            Composite(new Component(1, 200, 400, WordArguments: true, Transform: [0.5])),
            Composite(new Component(1, 200, 400, WordArguments: true, Transform: [0.5], ScaledOffset: true, UnscaledOffset: true)));

        GlyphOutlineSource outlines = Open(face);

        Render(outlines.Outline(2, SyntheticUnitsPerEm)).ShouldBe(
            "M 100 -200;L 200 -200;L 200 -300;L 100 -300;Z;");
        Render(outlines.Outline(3, SyntheticUnitsPerEm)).ShouldBe(
            "M 200 -400;L 300 -400;L 300 -500;L 200 -500;Z;");
        Render(outlines.Outline(4, SyntheticUnitsPerEm)).ShouldBe(Render(outlines.Outline(2, SyntheticUnitsPerEm)));
    }

    [Fact]
    public void A_scaled_offset_keeps_its_sign_and_takes_the_length_of_the_transforms_rows()
    {
        // Where the three readings of the flag part (FS-06 §13 rule 8). A mirrored component: the
        // transform turns the square over to -200…0, and the offset stays +200, where pushing it
        // through the transform would make it -200. A sheared one: x' = 0.75x + y, whose first row is
        // 1.25 long, so 200 becomes 250.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(new Component(1, 200, 400, WordArguments: true, Transform: [-1.0, 1.0], ScaledOffset: true)),
            Composite(new Component(1, 200, 400, WordArguments: true, Transform: [0.75, 0.0, 1.0, 1.0], ScaledOffset: true)));

        GlyphOutlineSource outlines = Open(face);

        Render(outlines.Outline(2, SyntheticUnitsPerEm)).ShouldBe(
            "M 200 -400;L 0 -400;L 0 -600;L 200 -600;Z;");
        Render(outlines.Outline(3, SyntheticUnitsPerEm)).ShouldBe(
            "M 250 -400;L 400 -400;L 600 -600;L 450 -600;Z;");
    }

    [Fact]
    public void A_component_without_a_point_is_passed_over_even_where_it_asks_to_be_matched()
    {
        // Glyph 0 is empty here. The second component wants its point 0 matched and has none; FreeType
        // goes on to the third.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(
                new Component(1, 0, 0),
                new Component(0, 2, 0, XyValues: false),
                new Component(1, 500, 0, WordArguments: true)));

        Render(Open(face).Outline(2, SyntheticUnitsPerEm)).ShouldBe(
            "M 0 0;L 200 0;L 200 -200;L 0 -200;Z;M 500 0;L 700 0;L 700 -200;L 500 -200;Z;");
    }

    [Fact]
    public void A_record_shorter_than_its_own_header_draws_nothing()
    {
        // Four bytes where a header takes ten. FreeType refuses the glyph and keeps the face, so no
        // viewer of the PDF draws anything for it either.
        Open(Face(SyntheticUnitsPerEm, [], [0, 1, 0, 0])).Outline(1, SyntheticUnitsPerEm).ShouldBeEmpty();
    }

    [Fact]
    public void A_composite_of_more_components_than_the_format_can_count_is_refused()
    {
        // Three levels of 300 components each are 27 million visits to a glyph without a point, so
        // neither the depth nor the number of points ever stops them.
        Component[] Many(ushort of) => [.. Enumerable.Repeat(new Component(of, 0, 0), 300)];
        byte[] face = Face(SyntheticUnitsPerEm, [], Composite(Many(0)), Composite(Many(1)), Composite(Many(2)));

        Should.Throw<FormatException>(() => Open(face).Outline(3, SyntheticUnitsPerEm))
            .Message.ShouldContain("built from more than 65535 components");
    }

    [Fact]
    public void A_composite_can_place_a_component_by_matching_one_of_its_points_to_the_parents()
    {
        // ARGS_ARE_XY_VALUES clear: the two arguments are point numbers, not an offset. Point 2 of
        // what the composite has placed so far — the first square's (200,200) — is made to coincide
        // with point 0 of the arriving component — its (0,0) — so the second square sits corner to
        // corner with the first. None of the 13,431 component records in the vendored faces spells
        // this, so no face reaches it.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(new Component(1, 0, 0), new Component(1, 2, 0, XyValues: false)));

        Render(Open(face).Outline(2, SyntheticUnitsPerEm)).ShouldBe(
            "M 0 0;L 200 0;L 200 -200;L 0 -200;Z;"
            + "M 200 -200;L 400 -200;L 400 -400;L 200 -400;Z;");
    }

    [Fact]
    public void A_nested_composite_numbers_its_matched_point_from_its_own_first_point()
    {
        // A composite used as a component of another. The format numbers every glyph's points from
        // zero, so a matched point is read relative to the composite's OWN first point — the
        // `start` the decode captures on entry, and FreeType's `k += start_point`. Gid 2 places a
        // square at (1000,1000) and a second corner to corner with it; gid 3 places a square at the
        // origin and then gid 2. Numbered from the accumulator instead, gid 2's "point 2" would be
        // the origin square's corner and the third square would land at (200,200).
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(
                new Component(1, 1000, 1000, WordArguments: true),
                new Component(1, 2, 0, XyValues: false)),
            Composite(new Component(1, 0, 0), new Component(2, 0, 0)));

        Render(Open(face).Outline(3, SyntheticUnitsPerEm)).ShouldBe(
            "M 0 0;L 200 0;L 200 -200;L 0 -200;Z;"
            + "M 1000 -1000;L 1200 -1000;L 1200 -1200;L 1000 -1200;Z;"
            + "M 1200 -1200;L 1400 -1200;L 1400 -1400;L 1200 -1400;Z;");
    }

    [Fact]
    public void A_matched_point_neither_glyph_has_is_refused()
    {
        // Both halves of the point-matching bound. A composite whose FIRST component is matched has
        // no point of its own to match to; and a component's point number has to be one that
        // component actually has. Either is a malformed record, and a placement computed from a
        // point that is not there is a glyph drawn somewhere arbitrary.
        byte[] noParent = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(new Component(1, 0, 0, XyValues: false)));

        FormatException first = Should.Throw<FormatException>(
            () => Open(noParent).Outline(2, SyntheticUnitsPerEm));
        first.Message.ShouldContain("but only 0 of its points precede that component");

        byte[] pastComponent = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(
                new Component(1, 0, 0),
                new Component(1, 2, 999, WordArguments: true, XyValues: false)));

        FormatException second = Should.Throw<FormatException>(
            () => Open(pastComponent).Outline(2, SyntheticUnitsPerEm));
        second.Message.ShouldContain("component glyph 1's point 999, which has 4 points");
    }

    [Fact]
    public void A_coordinate_this_type_hands_back_is_never_a_negative_zero()
    {
        // Both axes, and x is the one that needs saying. `-0 + -0` is `-0` where every mixed-sign
        // sum is `+0`, so a point at the origin under a 2×2 whose xscale and scale10 are both
        // negative — an ordinary mirrored component — reaches X() as a negative zero and would come
        // straight back out as one. Y's `0.0 - units` spelling never produces one for the same
        // reason it is written that way, which is exactly why guarding only y would be a rule
        // nobody could state. The serializers below this normalise too; that is not what this is
        // for, because FS-03 §8.6 step 5 transforms these numbers and compares them long before one
        // of them runs.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(new Component(1, 0, 0, Transform: [-1.0, 0.0, -0.5, -1.0])));

        IReadOnlyList<IrPathSeg> path = Open(face).Outline(2, SyntheticUnitsPerEm);

        path.ShouldNotBeEmpty();
        foreach (IrPathSeg segment in path)
        {
            foreach (double value in segment.Args)
            {
                if (value == 0.0)
                {
                    double.IsNegative(value).ShouldBeFalse(
                        $"a -0 in the '{segment.Cmd}' segment of a mirrored component.");
                }
            }
        }

        // And the coordinate that would be one without the guard is there to be found.
        Render(path).ShouldContain("M 0 0;");
    }

    [Fact]
    public void A_component_the_face_does_not_define_is_refused()
    {
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Square(200),
            Composite(new Component(7, 0, 0)));

        FormatException refusal = Should.Throw<FormatException>(
            () => Open(face).Outline(2, SyntheticUnitsPerEm));

        refusal.Message.ShouldContain("glyph 7, which a face of 3 glyphs does not define");
    }

    [Fact]
    public void A_record_that_ends_inside_its_coordinates_is_refused()
    {
        // The square's record is 34 bytes; cut to 32 the last y delta is missing. Refused with the
        // glyph, the length and the field named, rather than decoded to a point that is not there.
        byte[] record = Square(200);
        record.Length.ShouldBe(34);

        FormatException refusal = Should.Throw<FormatException>(
            () => Open(Face(SyntheticUnitsPerEm, [], record[..32])).Outline(1, SyntheticUnitsPerEm));

        refusal.Message.ShouldStartWith(
            "Glyph 1's record is 32 bytes and ends inside its y coordinate at offset 32.");
    }

    [Fact]
    public void Contour_end_points_that_do_not_ascend_are_refused()
    {
        // endPtsOfContours indexes one point array, so it has to increase: a second contour ending
        // before the first describes a contour running backwards through points the first already
        // owns. Fourteen bytes is the whole case — the walk refuses before it reads a coordinate.
        List<byte> record = [];
        Int16(record, 2);                       // numberOfContours
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 5);                       // endPtsOfContours[0]
        Int16(record, 2);                       // endPtsOfContours[1] — below the one before it

        FormatException refusal = Should.Throw<FormatException>(
            () => Open(Face(SyntheticUnitsPerEm, [], [.. record])).Outline(1, SyntheticUnitsPerEm));

        refusal.Message.ShouldStartWith(
            "Glyph 1's contour 1 ends at point 2, before the 5 the contour before it ends at.");
    }

    [Fact]
    public void A_composite_that_grows_past_the_formats_point_limit_is_refused()
    {
        // A composite's point indices and maxp.maxCompositePoints are both uint16, so 65535 is the
        // format's own ceiling and a record claiming more is hostile or corrupt. Two components of
        // 60,000 points each reach it on the second — and the whole face is a few hundred bytes,
        // because the record spells its points with the repeat flag and zero deltas.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            RepeatedPoints(60000),
            Composite(new Component(1, 0, 0), new Component(1, 0, 0)));

        FormatException refusal = Should.Throw<FormatException>(
            () => Open(face).Outline(2, SyntheticUnitsPerEm));

        refusal.Message.ShouldContain(
            $"accumulates more than {SfntGlyphOutlines.MaxPoints} points, the format's own limit");
    }

    [Fact]
    public void A_contour_that_begins_off_curve_starts_at_its_last_on_curve_point()
    {
        // TrueType's own rule, and the one every decomposer applies: a contour whose first point is
        // a control point has to begin somewhere on the outline, and the last on-curve point of the
        // contour is where. Points here: (100,0) off, (200,0) on, (200,200) on — so the walk starts
        // at (200,200), curves through (100,0) to (200,0), and Z draws the edge back.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Contour([(100, 0, false), (200, 0, true), (200, 200, true)]));

        IReadOnlyList<IrPathSeg> path = Open(face).Outline(1, SyntheticUnitsPerEm);

        path.Count.ShouldBe(3);
        path[0].Cmd.ShouldBe('M');
        path[0].Args.ShouldBe([200.0, -200.0]);
        path[1].Cmd.ShouldBe('C');
        path[2].Cmd.ShouldBe('Z');
    }

    [Fact]
    public void A_contour_with_no_on_curve_point_starts_at_an_implied_midpoint()
    {
        // Every point a control point: the contour begins at the on-curve point implied midway
        // between its last and its first, which for (0,0) and (0,400) is (0,200).
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Contour([(0, 0, false), (400, 200, false), (0, 400, false)]));

        IReadOnlyList<IrPathSeg> path = Open(face).Outline(1, SyntheticUnitsPerEm);

        path[0].Cmd.ShouldBe('M');
        path[0].Args.ShouldBe([0.0, -200.0]);
        path.Count(segment => segment.Cmd == 'C').ShouldBe(3, "three control points, three curves.");
        path[^1].Cmd.ShouldBe('Z');
    }

    [Fact]
    public void Two_consecutive_off_curve_points_imply_an_on_curve_point_between_them()
    {
        // The implied point is the exact midpoint in design units — a half-integer, which scales
        // like any other coordinate. (100,0) and (300,100) imply (200,50), so the first curve ends
        // there rather than at either control point.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Contour([(0, 0, true), (100, 0, false), (300, 100, false), (0, 200, true)]));

        IReadOnlyList<IrPathSeg> path = Open(face).Outline(1, SyntheticUnitsPerEm);

        path.Count(segment => segment.Cmd == 'C').ShouldBe(2);
        path[1].Cmd.ShouldBe('C');
        path[1].Args[4].ShouldBe(200.0);
        path[1].Args[5].ShouldBe(-50.0);
    }

    [Fact]
    public void A_quadratic_is_raised_to_a_cubic_that_is_the_same_curve()
    {
        // FS-08 §3.1 has no quadratic, and C1 = P0 + ⅔(P1 − P0), C2 = P2 + ⅔(P1 − P2) is an
        // identity rather than an approximation — which is exactly why no ReportBuilder entry is
        // owed for the raise (FS-00 §3 R2). Asserted as the claim itself: the emitted cubic and the
        // record's quadratic are evaluated at eleven parameters and agree at every one, to a
        // tolerance far below FS-08 §6's own 1e-4 pt canonical precision.
        (double X, double Y) p0 = (0.0, 0.0);
        (double X, double Y) p1 = (100.0, 300.0);
        (double X, double Y) p2 = (400.0, 100.0);

        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Contour([(0, 0, true), (100, 300, false), (400, 100, true)]));

        IReadOnlyList<IrPathSeg> path = Open(face).Outline(1, SyntheticUnitsPerEm);
        path[1].Cmd.ShouldBe('C');
        double[] cubic = path[1].Args;

        for (int step = 0; step <= 10; step++)
        {
            double t = step / 10.0;
            (double x, double y) = Quadratic(p0, p1, p2, t);
            (double cubicX, double cubicY) = Cubic(
                (0.0, 0.0),
                (cubic[0], cubic[1]),
                (cubic[2], cubic[3]),
                (cubic[4], cubic[5]),
                t);

            cubicX.ShouldBe(x, 1e-9, FormattableString.Invariant($"x at t = {t}"));

            // The y axis is flipped between the record's frame and the IR's (FS-00 §6).
            cubicY.ShouldBe(0.0 - y, 1e-9, FormattableString.Invariant($"y at t = {t}"));
        }
    }

    [Fact]
    public void The_raise_is_spelled_the_way_FS06_13_writes_it()
    {
        // The identity above, on a real record, with the arithmetic written out. Carlito-Regular's
        // 'A' (gid 3, CarlitoTables.CapitalA) leaves its first on-curve point at (1037, 0), carries
        // a control point at (1013, 0) and then an off-curve point at (984, -24) whose implied
        // midpoint with the first is (998.5, -12). So the emitted cubic is
        // C1 = 1037 + ⅔(1013 − 1037) = 1021 and C2 = 998.5 + ⅔(1013 − 998.5) = 1008.1666…,
        // with the y half of C2 at −12 + ⅔(0 − (−12)) = −4.
        GlyphOutlineSource carlito = Open("Carlito-Regular.ttf");
        IReadOnlyList<IrPathSeg> capitalA = carlito.Outline(CarlitoTables.CapitalA, carlito.UnitsPerEm);

        capitalA[1].Cmd.ShouldBe('L');
        capitalA[1].Args.ShouldBe([1037.0, 0.0]);
        capitalA[2].Cmd.ShouldBe('C');
        capitalA[2].Args[0].ShouldBe(1021.0);
        capitalA[2].Args[1].ShouldBe(0.0);
        capitalA[2].Args[3].ShouldBe(-4.0);
        capitalA[2].Args[4].ShouldBe(998.5);
        capitalA[2].Args[5].ShouldBe(-12.0);
    }

    [Fact]
    public void A_closing_line_the_record_spells_as_a_point_is_dropped()
    {
        // A record may spell its closing edge as a last on-curve point repeating the first; 48 to 71
        // glyphs of each Carlito face do. Z draws that edge already, so the point is dropped and one
        // spelling reaches the IR — which is not tidiness: the PNG front picks its anti-aliaser by a
        // path's point count against its bounds, so the extra point changes pixels.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Contour([(0, 0, true), (100, 0, true), (100, 100, true), (0, 0, true)]));

        Render(Open(face).Outline(1, SyntheticUnitsPerEm)).ShouldBe("M 0 0;L 100 0;L 100 -100;Z;");
    }

    [Fact]
    public void A_contour_that_draws_nothing_gets_no_move_of_its_own()
    {
        // Two points at one place have no edge between them, so there is nothing to move to. The
        // whole glyph is then empty, which is the same answer a face's own empty entry gets.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Contour([(50, 50, true), (50, 50, true)]));

        Open(face).Outline(1, SyntheticUnitsPerEm).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(PinnedFaceCensus))]
    public void Every_glyph_of_a_vendored_face_decodes_to_the_same_bytes(
        string file,
        int glyphs,
        int drawn,
        int segments,
        string digest)
    {
        // FS-00 §3 R4, measured over the whole bundle rather than claimed. The counts are here
        // beside the digest so a failure says which half moved: a changed `drawn` is a glyph that
        // gained or lost ink, a changed digest with the counts intact is the geometry itself.
        GlyphOutlineSource outlines = Open(file);
        outlines.GlyphCount.ShouldBe(glyphs);

        (int actualDrawn, int actualSegments, string actualDigest) = Sweep(outlines);

        actualDrawn.ShouldBe(drawn);
        actualSegments.ShouldBe(segments);
        actualDigest.ShouldBe(
            digest,
            $"the outlines of '{file}' at {SweepSizePt.ToString(CultureInfo.InvariantCulture)} pt. "
            + "A glyf record is integers and the scale to points is binary64 over the same operands "
            + "on every host, so this digest is the same on win-x64 and linux-x64.");
    }

    [Theory]
    [MemberData(nameof(VendoredFaces))]
    public void Every_path_a_vendored_face_yields_is_one_FS08_31_admits(string file)
    {
        // The IR's path language is M, L, C and Z with fixed argument counts, a path starts with a
        // move, and this type additionally promises no line back to a contour's start before its
        // close and no move for a contour that draws nothing. Swept over every glyph of the face,
        // because the promise is what a consumer builds a fillPath op out of.
        GlyphOutlineSource outlines = Open(file);

        for (int gid = 0; gid < outlines.GlyphCount; gid++)
        {
            IReadOnlyList<IrPathSeg> path = outlines.Outline((ushort)gid, SweepSizePt);
            if (path.Count == 0)
            {
                continue;
            }

            string where = FormattableString.Invariant($"glyph {gid} of '{file}'");
            path[0].Cmd.ShouldBe('M', where);
            path[^1].Cmd.ShouldBe('Z', where);

            double[] subpathStart = path[0].Args;
            for (int index = 0; index < path.Count; index++)
            {
                IrPathSeg segment = path[index];
                int expectedArgs = segment.Cmd switch
                {
                    'M' => 2,
                    'L' => 2,
                    'C' => 6,
                    'Z' => 0,
                    _ => -1,
                };

                expectedArgs.ShouldNotBe(-1, $"'{segment.Cmd}' in {where}");
                segment.Args.Length.ShouldBe(expectedArgs, where);
                foreach (double value in segment.Args)
                {
                    double.IsFinite(value).ShouldBeTrue(where);
                }

                if (segment.Cmd == 'M')
                {
                    subpathStart = segment.Args;
                    path[index + 1].Cmd.ShouldNotBe('Z', $"an empty subpath in {where}");
                }
                else if (segment.Cmd == 'Z' && path[index - 1] is { Cmd: 'L', Args: [double x, double y] })
                {
                    (x == subpathStart[0] && y == subpathStart[1]).ShouldBeFalse(
                        $"a line back to the subpath start before its close, in {where}");
                }
            }
        }
    }

    [Fact]
    public void Doubling_the_size_doubles_every_coordinate_exactly()
    {
        // Carlito's em is a power of two, so `units × sizePt / 2048` is exact for both sizes and
        // the equality below is bit-for-bit rather than within a tolerance. It is the scale being
        // one multiplication and one division and nothing else — no snap, no grid, no rounding
        // (which is what a half-unit snap exists to undo for a scaler, and has nothing to undo
        // here).
        GlyphOutlineSource carlito = Open("Carlito-Regular.ttf");

        IReadOnlyList<IrPathSeg> small = carlito.Outline(CarlitoTables.CapitalA, 12.0);
        IReadOnlyList<IrPathSeg> large = carlito.Outline(CarlitoTables.CapitalA, 24.0);

        large.Count.ShouldBe(small.Count);
        for (int index = 0; index < small.Count; index++)
        {
            large[index].Cmd.ShouldBe(small[index].Cmd);
            for (int arg = 0; arg < small[index].Args.Length; arg++)
            {
                large[index].Args[arg].ShouldBe(small[index].Args[arg] * 2.0);
            }
        }
    }

    [Fact]
    public void Outlining_the_same_glyph_twice_gives_equal_but_unshared_segments()
    {
        // Two independently read copies of one face, and two calls over one of them.
        // BundledFontFace.ReadBytes hands out a fresh array each time, so this also says the reader
        // neither consumes nor mutates what it was given. The arrays must not be shared: IrPathSeg
        // carries a mutable double[], and FS-03 §8.6 step 5 bakes a rotation into exactly those
        // coordinates.
        GlyphOutlineSource first = Open("Carlito-Regular.ttf");
        GlyphOutlineSource second = Open("Carlito-Regular.ttf");

        IReadOnlyList<IrPathSeg> once = first.Outline(CarlitoTables.CapitalA, 13.5);
        IReadOnlyList<IrPathSeg> twice = first.Outline(CarlitoTables.CapitalA, 13.5);
        IReadOnlyList<IrPathSeg> other = second.Outline(CarlitoTables.CapitalA, 13.5);

        Render(twice).ShouldBe(Render(once));
        Render(other).ShouldBe(Render(once));

        once[0].Args[0] = double.NaN;
        double.IsNaN(twice[0].Args[0]).ShouldBeFalse("each call owns its own coordinate arrays.");
    }

    [Fact]
    public void An_otf_face_is_outlined_from_its_charstrings()
    {
        // FS-06 §13 rule 7. The curves of a charstring are cubics already, so nothing is raised.
        Render(Open(CffFace.Font()).Outline(5, SyntheticUnitsPerEm)).ShouldBe(
            "M 75 0;L 165 0;L 165 -740;L 75 -740;Z;");
        Open(CffFace.Font()).Outline(6, SyntheticUnitsPerEm).Count(static segment => segment.Cmd == 'C').ShouldBe(2);
    }

    [Fact]
    public void A_face_with_no_outlines_at_all_says_so()
    {
        byte[] face = SyntheticSfnt.Assemble(
            SyntheticSfnt.OpenTypeCffVersion,
            ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
            ("maxp", SyntheticSfnt.Maxp(2)));

        GlyphOutlineSource.TryOpen(Synthetic(face), out GlyphOutlineSource? outlines).ShouldBeFalse();
        outlines.ShouldBeNull();
    }

    [Fact]
    public void A_face_carrying_one_of_glyf_and_loca_is_refused_as_malformed()
    {
        // Neither table means anything without the other, so this is not the CFF case wearing a
        // different hat: it is a broken file, and it is refused with a message rather than answered
        // with "no outlines here".
        byte[] face = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("glyf", Square(200)),
            ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
            ("maxp", SyntheticSfnt.Maxp(2)));

        Should.Throw<FormatException>(
            () => GlyphOutlineSource.TryOpen(Synthetic(face), out _));
    }

    [Fact]
    public void A_composite_that_reaches_itself_is_refused_rather_than_expanded_forever()
    {
        // Closure answers a cycle by closing over a set and needs no ceiling; a point decode
        // expands each component, so a cycle would allocate until the process died. The depth
        // ceiling is what turns that into a refusal naming the glyph.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Composite(new Component(1, 0, 0)));

        GlyphOutlineSource outlines = Open(face);

        FormatException refusal = Should.Throw<FormatException>(() => outlines.Outline(1, 11.0));
        refusal.Message.ShouldContain("nested more than");
    }

    [Fact]
    public void A_glyph_id_past_the_face_is_a_wiring_fault_and_not_a_glyph_with_no_ink()
    {
        // The IR carries glyph ids a shaper produced over the face its fontId names, so an id past
        // the face cannot be answered with "draws nothing" — that would put a page on paper with a
        // letter missing and nothing recorded, which FS-00 §10 forecloses.
        GlyphOutlineSource carlito = Open("Carlito-Regular.ttf");

        Should.Throw<ArgumentOutOfRangeException>(
            () => carlito.Outline((ushort)carlito.GlyphCount, 11.0));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-11.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void An_em_size_is_a_finite_positive_number_of_points(double sizePt)
    {
        // NaN first, because it is neither negative nor zero: a guard that only refused those would
        // wave it through and every coordinate would then be NaN, failing IR validation far from
        // the call that made it.
        Should.Throw<ArgumentOutOfRangeException>(
            () => Open("Carlito-Regular.ttf").Outline(CarlitoTables.CapitalA, sizePt));
    }

    [Fact]
    public void A_resolved_font_with_no_bytes_is_the_callers_defect()
    {
        // ResolvedFont validates none of its members, so its FontBytes can be empty however
        // non-nullable the declaration is. That is distinguished from a malformed font on purpose:
        // no bytes at all is the caller's, and bytes that are not an sfnt are the file's, which
        // FS-06 §1 step 1 turns into W5007 and skips.
        Should.Throw<ArgumentException>(() => GlyphOutlineSource.TryOpen(Synthetic([]), out _));
        Should.Throw<ArgumentNullException>(() => GlyphOutlineSource.TryOpen(null!, out _));
    }

    [Fact]
    public void An_outline_placed_on_a_page_is_a_fillPath_op_the_IR_validator_accepts()
    {
        // The consumer's own gate, run rather than transcribed. The sweep above re-states FS-08
        // §3.1's path rules inside this file, which is a copy that can drift from the code that
        // enforces them; this one asserts against IrValidator itself, over exactly what FS-03 §8.6
        // step 5 builds — outlines translated to a pen position and wrapped in an IrFillPathOp
        // under the non-zero winding rule FS-06 §13 states.
        GlyphOutlineSource carlito = Open("Carlito-Regular.ttf");
        ushort[] gids = [CarlitoTables.CapitalA, CarlitoTables.CapitalH, CarlitoTables.FiLigature];

        List<IrOp> ops = [];
        foreach (ushort gid in gids)
        {
            IReadOnlyList<IrPathSeg> outline = carlito.Outline(gid, 11.0);
            outline.ShouldNotBeEmpty();
            ops.Add(new IrFillPathOp(
                Translated(outline, PenXPt, PenYPt), InkRgba, IrFillRule.Nonzero));
        }

        var document = new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            [],
            [],
            [new IrPage(A4WidthPt, A4HeightPt, ops)]);

        IrValidator.Validate(document).Errors.ShouldBeEmpty(
            "an outline is what FS-03 §8.6 step 5 puts in a fillPath op, so the IR's own validator "
            + "is the contract this service is written against.");

        // And through the canonical writer FS-08 §6 writes goldens with, twice: a glyph's ink
        // reaching a golden IR is the whole point of the service, and FS-00 §3 R4 asks for the same
        // bytes both times and for a document that still validates after the round trip.
        byte[] written = IrJson.WriteUtf8(document);
        IrJson.WriteUtf8(document).ShouldBe(written);
        IrValidator.Validate(IrJson.ReadUtf8(written)).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void One_source_shared_across_threads_needs_no_lock()
    {
        // The type's remarks promise it: an instance is immutable once opened — a table window and
        // an offset array — and every call allocates its own working state, so a caller may hold
        // one per font id and outline from several threads. Nothing in the tree does that yet, and
        // the promise is the kind a later cache added "for speed" would quietly break, so it is
        // pinned here rather than left to a consumer to discover. Not a timing assertion: a shared
        // accumulator would hand back wrong points, not a slow answer.
        GlyphOutlineSource carlito = Open("Carlito-Regular.ttf");
        const int glyphs = 200;

        string[] sequential = new string[glyphs];
        for (int gid = 0; gid < glyphs; gid++)
        {
            sequential[gid] = Render(carlito.Outline((ushort)gid, SweepSizePt));
        }

        // Four rounds, because what this guards against is a race and one round can miss it: a
        // scratch accumulator hoisted onto the instance and cleared per call — the shape a later
        // "one allocation per glyph is wasteful" change takes — was caught by two rounds in three
        // when this was written, and by every set of four.
        for (int round = 0; round < 4; round++)
        {
            string[][] concurrent = new string[4][];
            Parallel.For(0, concurrent.Length, worker =>
            {
                string[] mine = new string[glyphs];
                for (int gid = 0; gid < glyphs; gid++)
                {
                    mine[gid] = Render(carlito.Outline((ushort)gid, SweepSizePt));
                }

                concurrent[worker] = mine;
            });

            foreach (string[] worker in concurrent)
            {
                worker.ShouldBe(sequential);
            }
        }
    }

    [Fact]
    public void Flags_that_run_past_a_records_points_are_refused()
    {
        // The repeat flag says how many more points one flag byte covers, and a count that reaches
        // past the last point is a record describing points it never declared. Refused as a
        // malformed font — the type documents FormatException for a record like this, and without
        // the bound the flag array would be written past its end and the caller would get an
        // IndexOutOfRangeException with no glyph named in it.
        List<byte> record = [];
        Int16(record, 1);                       // numberOfContours
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 3);                       // endPtsOfContours[0] — four points
        Int16(record, 0);                       // instructionLength
        record.Add(0x01 | 0x08);                // ON_CURVE_POINT | REPEAT_FLAG
        record.Add(8);                          // …and eight more points, which is five too many

        FormatException refusal = Should.Throw<FormatException>(
            () => Open(Face(SyntheticUnitsPerEm, [], [.. record])).Outline(1, SyntheticUnitsPerEm));

        refusal.Message.ShouldStartWith("Glyph 1's flags run past its 4 points.");
    }

    [Fact]
    public void A_record_that_ends_inside_its_contour_end_points_is_refused()
    {
        // numberOfContours is read before the array it counts, so a record declaring three contours
        // and carrying one end point is refused before the count is used to size anything. Twelve
        // bytes exactly, so the four-byte alignment the glyf writer applies adds nothing to the
        // length the message states.
        List<byte> record = [];
        Int16(record, 3);                       // numberOfContours — three
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 5);                       // endPtsOfContours[0] — and then the record stops
        record.Count.ShouldBe(12);

        FormatException refusal = Should.Throw<FormatException>(
            () => Open(Face(SyntheticUnitsPerEm, [], [.. record])).Outline(1, SyntheticUnitsPerEm));

        refusal.Message.ShouldStartWith(
            "Glyph 1's record is 12 bytes and ends inside its endPtsOfContours at offset 10.");
    }

    [Fact]
    public void A_record_that_ends_inside_its_instructions_is_refused()
    {
        // instructionLength is a uint16 read out of the file, so a corrupt one is how a record
        // sends a reader past its own end. The program is skipped rather than run (FS-06 §11.2),
        // but it still has to be there to be skipped over.
        List<byte> record = [];
        Int16(record, 1);                       // numberOfContours
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 3);                       // endPtsOfContours[0]
        Int16(record, 200);                     // instructionLength — 200 bytes of program…
        Int16(record, 0);                       // …of which the record carries two
        record.Count.ShouldBe(16);

        FormatException refusal = Should.Throw<FormatException>(
            () => Open(Face(SyntheticUnitsPerEm, [], [.. record])).Outline(1, SyntheticUnitsPerEm));

        refusal.Message.ShouldStartWith(
            "Glyph 1's record is 16 bytes and ends inside its instructions at offset 14.");
    }

    [Fact]
    public void A_record_that_declares_no_contours_draws_nothing()
    {
        // A header and nothing after it. Distinct from the empty loca entry a space gets: this one
        // has a record, and it says it has no contours — so it is answered with the empty list a
        // glyph with no ink gets, not refused for the instructionLength a zero-contour record has
        // no reason to carry.
        //
        // glyf and loca are written by hand rather than through Face, because that writer aligns
        // every record to four bytes and those two bytes of padding are exactly what the field this
        // case skips would otherwise read — which would make the branch's presence invisible. Here
        // the record is ten bytes and loca says so.
        byte[] record = new byte[10];           // numberOfContours 0, then a zero bounding box
        byte[] loca = [0, 0, 0, 0, 0, 5];       // glyph 0 empty at 0, glyph 1 [0, 10)

        byte[] face = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("glyf", record),
            ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
            ("loca", loca),
            ("maxp", SyntheticSfnt.Maxp(2)));

        Open(face).Outline(1, SyntheticUnitsPerEm).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(129, 0, 300.0, -400.0)]
    [InlineData(0, 129, -300.0, 400.0)]
    public void A_byte_sized_component_point_number_is_read_unsigned(
        int parentPoint,
        int componentPoint,
        double dxPt,
        double dyPt)
    {
        // ARG_1_AND_2_ARE_WORDS clear makes the pair one byte each, and ARGS_ARE_XY_VALUES decides
        // how that byte reads: an offset is signed, a point number is not. The two disagree from
        // 128 up, so a glyph of more than 128 points matched by byte-sized arguments is the only
        // case that can tell them apart — and the vendored faces do not contain one (all 13,431 of
        // their component records carry xy values), which is why it is spelled here. Read as a
        // signed byte, point 129 becomes −127 and the match is against a point before the glyph.
        byte[] face = Face(
            SyntheticUnitsPerEm,
            [],
            Anchor(),
            Composite(
                new Component(1, 0, 0),
                new Component(1, parentPoint, componentPoint, XyValues: false)));

        GlyphOutlineSource outlines = Open(face);
        IReadOnlyList<IrPathSeg> anchor = outlines.Outline(1, SyntheticUnitsPerEm);

        Render(outlines.Outline(2, SyntheticUnitsPerEm)).ShouldBe(
            Render(anchor) + Render(Translated(anchor, dxPt, dyPt)),
            "the second component is placed by making the two named points coincide.");
    }

    /// <summary>Evaluates a quadratic Bézier at a parameter.</summary>
    /// <param name="p0">Its start point.</param>
    /// <param name="p1">Its control point.</param>
    /// <param name="p2">Its end point.</param>
    /// <param name="t">The parameter, in [0, 1].</param>
    /// <returns>The point on the curve.</returns>
    private static (double X, double Y) Quadratic(
        (double X, double Y) p0,
        (double X, double Y) p1,
        (double X, double Y) p2,
        double t)
    {
        double u = 1.0 - t;
        return (
            (u * u * p0.X) + (2.0 * u * t * p1.X) + (t * t * p2.X),
            (u * u * p0.Y) + (2.0 * u * t * p1.Y) + (t * t * p2.Y));
    }

    /// <summary>Evaluates a cubic Bézier at a parameter.</summary>
    /// <param name="p0">Its start point.</param>
    /// <param name="c1">Its first control point.</param>
    /// <param name="c2">Its second.</param>
    /// <param name="p3">Its end point.</param>
    /// <param name="t">The parameter, in [0, 1].</param>
    /// <returns>The point on the curve.</returns>
    private static (double X, double Y) Cubic(
        (double X, double Y) p0,
        (double X, double Y) c1,
        (double X, double Y) c2,
        (double X, double Y) p3,
        double t)
    {
        double u = 1.0 - t;
        return (
            (u * u * u * p0.X) + (3.0 * u * u * t * c1.X) + (3.0 * u * t * t * c2.X) + (t * t * t * p3.X),
            (u * u * u * p0.Y) + (3.0 * u * u * t * c1.Y) + (3.0 * u * t * t * c2.Y) + (t * t * t * p3.Y));
    }

    /// <summary>One face's whole rendering, as the digest table pins it.</summary>
    /// <param name="outlines">The opened face.</param>
    /// <returns>How many glyphs draw, how many segments in all, and the SHA-256 of the rendering.</returns>
    private static (int Drawn, int Segments, string Digest) Sweep(GlyphOutlineSource outlines)
    {
        StringBuilder rendered = new();
        int drawn = 0;
        int segments = 0;

        for (int gid = 0; gid < outlines.GlyphCount; gid++)
        {
            IReadOnlyList<IrPathSeg> path = outlines.Outline((ushort)gid, SweepSizePt);
            if (path.Count > 0)
            {
                drawn++;
            }

            segments += path.Count;
            rendered.Append(Render(path)).Append('\n');
        }

        string digest = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(rendered.ToString()))).ToLowerInvariant();

        return (drawn, segments, digest);
    }

    /// <summary>
    /// One path as text: <c>&lt;cmd&gt; &lt;args…&gt;;</c> per segment, coordinates round-tripped.
    /// </summary>
    /// <remarks>
    /// "R" and the invariant culture, so the rendering is the same characters on every host — .NET's
    /// shortest round-trippable formatting is IEEE-conformant and platform-independent, which is
    /// what lets the digests above be one constant rather than one per platform.
    /// </remarks>
    /// <param name="path">The path.</param>
    /// <returns>The rendering.</returns>
    private static string Render(IReadOnlyList<IrPathSeg> path)
    {
        StringBuilder text = new();
        foreach (IrPathSeg segment in path)
        {
            text.Append(segment.Cmd);
            foreach (double value in segment.Args)
            {
                text.Append(' ').Append(value.ToString("R", CultureInfo.InvariantCulture));
            }

            text.Append(';');
        }

        return text.ToString();
    }

    /// <summary>A path moved, for the composite assertion.</summary>
    /// <param name="path">The path.</param>
    /// <param name="dx">How far along x, in the path's own units.</param>
    /// <param name="dy">How far along y, in the path's own units.</param>
    /// <returns>The moved path.</returns>
    private static IrPathSeg[] Translated(IReadOnlyList<IrPathSeg> path, double dx, double dy)
    {
        var moved = new IrPathSeg[path.Count];
        for (int index = 0; index < path.Count; index++)
        {
            double[] args = (double[])path[index].Args.Clone();
            for (int arg = 0; arg + 1 < args.Length; arg += 2)
            {
                args[arg] += dx;
                args[arg + 1] += dy;
            }

            moved[index] = new IrPathSeg(path[index].Cmd, args);
        }

        return moved;
    }

    /// <summary>A synthetic TrueType face carrying nothing but what an outline decode reads.</summary>
    /// <param name="unitsPerEm">The em square.</param>
    /// <param name="outlines">One <c>glyf</c> record per glyph, in glyph-id order.</param>
    /// <returns>The font file.</returns>
    private static byte[] Face(ushort unitsPerEm, params byte[][] outlines)
    {
        (byte[] glyf, byte[] loca) = SyntheticSfnt.Outlines(outlines);

        // Ascending by tag, as the format requires and as SyntheticSfnt.Assemble does not do for
        // you: 'glyf' < 'head' < 'loca' < 'maxp'.
        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("glyf", glyf),
            ("head", SyntheticSfnt.Head(unitsPerEm)),
            ("loca", loca),
            ("maxp", SyntheticSfnt.Maxp((ushort)outlines.Length)));
    }

    /// <summary>A one-contour simple glyph over the given points.</summary>
    /// <remarks>
    /// Every coordinate is written as a signed 16-bit delta and every flag byte on its own, which is
    /// the format's least compressed spelling and the one that leaves the record readable beside the
    /// assertion. <see cref="SyntheticSfnt.SimpleGlyph(int)"/> writes the same shape for a square;
    /// this takes the points, because the cases below are about which of them lie on the outline.
    /// </remarks>
    /// <param name="points">The contour's points, in record order.</param>
    /// <returns>The outline record.</returns>
    private static byte[] Contour((int X, int Y, bool OnCurve)[] points)
    {
        List<byte> record = [];
        Int16(record, 1);                       // numberOfContours
        Int16(record, 0);                       // xMin
        Int16(record, 0);                       // yMin
        Int16(record, 0);                       // xMax — never read by the decode
        Int16(record, 0);                       // yMax
        Int16(record, points.Length - 1);       // endPtsOfContours[0]
        Int16(record, 0);                       // instructionLength

        foreach ((_, _, bool onCurve) in points)
        {
            record.Add((byte)(onCurve ? 0x01 : 0x00));
        }

        int previous = 0;
        foreach ((int x, _, _) in points)
        {
            Int16(record, x - previous);
            previous = x;
        }

        previous = 0;
        foreach ((_, int y, _) in points)
        {
            Int16(record, y - previous);
            previous = y;
        }

        return [.. record];
    }

    /// <summary>
    /// A one-contour glyph of 130 on-curve points, every one at the origin but the last, which is
    /// at (300, 400) in design units.
    /// </summary>
    /// <remarks>
    /// 130 because the case it exists for is a component point number above 127 — where a byte read
    /// as signed and a byte read as unsigned part company — and the one displaced point is what
    /// makes the resulting placement visible in the rendering.
    /// </remarks>
    /// <returns>The outline record.</returns>
    private static byte[] Anchor()
    {
        var points = new (int X, int Y, bool OnCurve)[130];
        Array.Fill(points, (0, 0, true));
        points[^1] = (300, 400, true);
        return Contour(points);
    }

    /// <summary>A square contour of on-curve points, the size given.</summary>
    /// <param name="size">Its side in design units.</param>
    /// <returns>The outline record.</returns>
    private static byte[] Square(int size) =>
        Contour([(0, 0, true), (size, 0, true), (size, size, true), (0, size, true)]);

    /// <summary>
    /// One component of a composite record, in the format's own vocabulary rather than in the one
    /// arm a particular test happens to need.
    /// </summary>
    /// <remarks>
    /// Deliberately the same shape as <c>tests/Rendlio.Render.Png.Tests</c>' builder for the twin
    /// reader, so the four placement cases below can be read side by side with that suite's. The
    /// earlier version of this helper could spell only a words-and-xy offset under a uniform scale
    /// — where <c>b</c> and <c>c</c> are both zero and <c>a</c> equals <c>d</c> — which left every
    /// branch that separates them unreachable from any test.
    /// </remarks>
    /// <param name="Gid">The glyph this component draws.</param>
    /// <param name="Arg1">The x offset, or — with <paramref name="XyValues"/> false — the parent's point number.</param>
    /// <param name="Arg2">The y offset, or the component's point number.</param>
    /// <param name="WordArguments"><c>ARG_1_AND_2_ARE_WORDS</c>: the pair is 16-bit rather than 8-bit.</param>
    /// <param name="XyValues"><c>ARGS_ARE_XY_VALUES</c>: the pair is an offset rather than two point numbers.</param>
    /// <param name="Transform">
    /// One, two or four F2Dot14 values — <c>WE_HAVE_A_SCALE</c>, <c>WE_HAVE_AN_X_AND_Y_SCALE</c> or
    /// <c>WE_HAVE_A_TWO_BY_TWO</c> — or <see langword="null"/> for the identity.
    /// </param>
    /// <param name="ScaledOffset"><c>SCALED_COMPONENT_OFFSET</c>.</param>
    /// <param name="UnscaledOffset"><c>UNSCALED_COMPONENT_OFFSET</c>.</param>
    private sealed record Component(
        ushort Gid,
        int Arg1,
        int Arg2,
        bool WordArguments = false,
        bool XyValues = true,
        double[]? Transform = null,
        bool ScaledOffset = false,
        bool UnscaledOffset = false);

    /// <summary>A composite record over the given components.</summary>
    /// <param name="components">The components, in the order the record lists them.</param>
    /// <returns>The outline record.</returns>
    private static byte[] Composite(params Component[] components)
    {
        List<byte> record = [];
        Int16(record, -1);                      // numberOfContours < 0 — composite
        Int16(record, 0);                       // xMin
        Int16(record, 0);                       // yMin
        Int16(record, 0);                       // xMax — never read by the decode
        Int16(record, 0);                       // yMax

        for (int index = 0; index < components.Length; index++)
        {
            Component component = components[index];
            int flags = 0;
            if (component.WordArguments)
            {
                flags |= 0x0001;                // ARG_1_AND_2_ARE_WORDS
            }

            if (component.XyValues)
            {
                flags |= 0x0002;                // ARGS_ARE_XY_VALUES
            }

            flags |= component.Transform?.Length switch
            {
                null => 0,
                1 => 0x0008,                    // WE_HAVE_A_SCALE
                2 => 0x0040,                    // WE_HAVE_AN_X_AND_Y_SCALE
                4 => 0x0080,                    // WE_HAVE_A_TWO_BY_TWO
                _ => throw new ArgumentException(
                    "A transform is one, two or four F2Dot14 values.", nameof(components)),
            };

            if (index != components.Length - 1)
            {
                flags |= 0x0020;                // MORE_COMPONENTS
            }

            if (component.ScaledOffset)
            {
                flags |= 0x0800;                // SCALED_COMPONENT_OFFSET
            }

            if (component.UnscaledOffset)
            {
                flags |= 0x1000;                // UNSCALED_COMPONENT_OFFSET
            }

            Int16(record, flags);
            Int16(record, component.Gid);
            if (component.WordArguments)
            {
                Int16(record, component.Arg1);
                Int16(record, component.Arg2);
            }
            else if (component.XyValues)
            {
                // Checked, so a test asking for an offset outside a byte has mis-spelled its own
                // record and fails here rather than decoding to a surprise.
                record.Add((byte)checked((sbyte)component.Arg1));
                record.Add((byte)checked((sbyte)component.Arg2));
            }
            else
            {
                // A point number is unsigned, so a byte holds 0 to 255 rather than -128 to 127 —
                // the same split the decode itself makes, and the reason it cannot read both pairs
                // one way. Spelling point 200 as a signed byte is what this arm exists to allow.
                record.Add(checked((byte)component.Arg1));
                record.Add(checked((byte)component.Arg2));
            }

            foreach (double value in component.Transform ?? [])
            {
                Int16(record, (int)Math.Round(value * 16384.0));
            }
        }

        return [.. record];
    }

    /// <summary>
    /// A one-contour glyph of <paramref name="pointCount"/> points, all at the origin, spelled with
    /// the format's repeat flag and "same as the previous" on both axes — so a glyph with tens of
    /// thousands of points is a few hundred bytes and the record still fits a short <c>loca</c>.
    /// </summary>
    /// <param name="pointCount">How many points; at most 65536, the format's own ceiling on an end point.</param>
    /// <returns>The outline record.</returns>
    private static byte[] RepeatedPoints(int pointCount)
    {
        List<byte> record = [];
        Int16(record, 1);                       // numberOfContours
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, 0);
        Int16(record, pointCount - 1);          // endPtsOfContours[0]
        Int16(record, 0);                       // instructionLength

        // ON_CURVE_POINT | REPEAT_FLAG | X_SAME_OR_POSITIVE | Y_SAME_OR_POSITIVE: on the outline,
        // both deltas zero, and the next byte says how many more points this flag covers.
        const byte flag = 0x01 | 0x08 | 0x10 | 0x20;
        for (int written = 0; written < pointCount;)
        {
            int repeats = Math.Min(255, pointCount - written - 1);
            record.Add(flag);
            record.Add((byte)repeats);
            written += repeats + 1;
        }

        return [.. record];
    }

    /// <summary>Appends one big-endian 16-bit field.</summary>
    /// <param name="into">The record under construction.</param>
    /// <param name="value">The value, signed or unsigned.</param>
    private static void Int16(List<byte> into, int value)
    {
        into.Add((byte)((value >> 8) & 0xFF));
        into.Add((byte)(value & 0xFF));
    }

    /// <summary>Opens one vendored face for outlines.</summary>
    /// <param name="file">Its file name under <c>Assets/Fonts</c>.</param>
    /// <returns>The service.</returns>
    private static GlyphOutlineSource Open(string file)
    {
        BundledFontFace face = BundledFonts.Faces.Single(
            candidate => candidate.ResourceName == FontResourcePrefix + file);

        GlyphOutlineSource.TryOpen(
            new ResolvedFont(
                IrFontId: 0,
                Requested: new FontKey(face.Family, face.Bold, face.Italic),
                UsedFamily: face.Family,
                UsedBold: face.Bold,
                UsedItalic: face.Italic,
                Source: FontSource.Bundled,
                SubstitutionReason: null,
                FontBytes: face.ReadBytes(),
                SourceSha256: face.Sha256,
                Synthetic: SyntheticStyle.None),
            out GlyphOutlineSource? outlines).ShouldBeTrue($"'{file}' carries TrueType outlines.");

        return outlines!;
    }

    /// <summary>Opens a synthetic face for outlines.</summary>
    /// <param name="fontBytes">The font file.</param>
    /// <returns>The service.</returns>
    private static GlyphOutlineSource Open(byte[] fontBytes)
    {
        GlyphOutlineSource.TryOpen(Synthetic(fontBytes), out GlyphOutlineSource? outlines)
            .ShouldBeTrue();
        return outlines!;
    }

    /// <summary>A resolved font over arbitrary bytes, for the faces the bundled set does not hold.</summary>
    /// <param name="fontBytes">The font file.</param>
    /// <returns>The resolved font.</returns>
    private static ResolvedFont Synthetic(byte[] fontBytes) =>
        new(
            IrFontId: 0,
            Requested: new FontKey("Synthetic", false, false),
            UsedFamily: "Synthetic",
            UsedBold: false,
            UsedItalic: false,
            Source: FontSource.UserDir,
            SubstitutionReason: null,
            FontBytes: fontBytes,
            SourceSha256: new string('0', 64),
            Synthetic: SyntheticStyle.None);
}
