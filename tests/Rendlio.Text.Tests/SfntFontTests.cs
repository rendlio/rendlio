namespace Rendlio.Text.Tests;

/// <summary>
/// The sfnt reader behind FS-06 §4: the offset table and directory, <c>head.unitsPerEm</c>, the
/// <c>cmap</c> lookup that answers <c>gid(d)</c>, and the <c>hhea</c>/<c>hmtx</c> pair that answers
/// <c>advance(gid)</c>.
/// </summary>
/// <remarks>
/// <para>
/// Two halves, and they check different things. Against the twenty-six vendored faces, every pinned
/// number below was read out of the binaries' own tables — <c>head</c> offset 18, <c>maxp</c>
/// offset 4, <c>hhea</c> offset 34, and the <c>cmap</c> walk — so the ground truth is the font, not
/// an observation of any other renderer. Against synthetic faces (<see cref="SyntheticSfnt"/>),
/// the paths the bundled set cannot reach: format 12 coverage, the trailing-advance run, the
/// glyph-array branch of format 4, and every refusal.
/// </para>
/// <para>
/// The refusals matter as much as the arithmetic. FS-06 §1 step 1 turns an unreadable font into
/// W5007 and skips it, which it can only do if this reader throws rather than returning a number
/// it made up from a truncated table.
/// </para>
/// </remarks>
public sealed class SfntFontTests
{
    private const string FontResourcePrefix = "Rendlio.Text.Assets.Fonts.";

    /// <summary>The em square the synthetic faces below use, so their arithmetic reads in per-mille.</summary>
    private const ushort SyntheticUnitsPerEm = 1000;

    /// <summary>
    /// What each vendored face's own tables say. Read from the binaries with an independent parser,
    /// not produced by the reader under test.
    /// </summary>
    /// <param name="File">The face's file name under <c>Assets/Fonts</c>.</param>
    /// <param name="UnitsPerEm"><c>head</c> offset 18.</param>
    /// <param name="GlyphCount"><c>maxp</c> offset 4.</param>
    /// <param name="HorizontalMetricCount"><c>hhea</c> offset 34.</param>
    /// <param name="DigitGlyphs">The glyphs U+0030..U+0039 map to through the face's <c>cmap</c>.</param>
    /// <param name="DigitAdvances">Those glyphs' <c>hmtx</c> advances, in design units.</param>
    private sealed record FaceFacts(
        string File,
        ushort UnitsPerEm,
        ushort GlyphCount,
        ushort HorizontalMetricCount,
        ushort[] DigitGlyphs,
        ushort[] DigitAdvances);

    /// <summary>
    /// The twenty-six faces of FS-06 §2.
    /// <para>
    /// Carlito is a Calibri metric substitute and gives all ten digits one advance — tabular
    /// figures — while its glyph ids are not contiguous: '6' and '8' sit at 1141 and 1142, far from
    /// the 399..406 run the other eight digits occupy. Caladea's figures are proportional, so its
    /// ten advances differ, and in the Bold and BoldItalic faces the widest digit is '8' rather
    /// than '0'. Both properties are load-bearing for the tests below: the first pins the
    /// segment walk on a real discontinuity, the second makes FS-06 §4's maximum a maximum.
    /// </para>
    /// </summary>
    private static readonly FaceFacts[] Vendored =
    [
        new(
            "Carlito-Regular.ttf", 2048, 2783, 2783,
            [399, 400, 401, 402, 403, 404, 1141, 405, 1142, 406],
            [1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038]),
        new(
            "Carlito-Bold.ttf", 2048, 2783, 2783,
            [399, 400, 401, 402, 403, 404, 1141, 405, 1142, 406],
            [1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038]),
        new(
            "Carlito-Italic.ttf", 2048, 2783, 2783,
            [398, 399, 400, 401, 402, 403, 1140, 404, 1141, 405],
            [1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038]),
        new(
            "Carlito-BoldItalic.ttf", 2048, 2782, 2782,
            [398, 399, 400, 401, 402, 403, 1140, 404, 1141, 405],
            [1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038, 1038]),
        new(
            "Caladea-Regular.ttf", 1000, 464, 464,
            [342, 343, 344, 345, 346, 347, 348, 349, 350, 351],
            [517, 362, 472, 461, 492, 475, 470, 470, 485, 478]),
        new(
            "Caladea-Bold.ttf", 1000, 464, 464,
            [342, 343, 344, 345, 346, 347, 348, 349, 350, 351],
            [533, 458, 507, 508, 553, 520, 538, 494, 556, 534]),
        new(
            "Caladea-Italic.ttf", 1000, 459, 459,
            [336, 337, 338, 339, 340, 341, 342, 343, 344, 345],
            [488, 394, 459, 439, 490, 455, 459, 442, 479, 465]),
        new(
            "Caladea-BoldItalic.ttf", 1000, 459, 459,
            [336, 337, 338, 339, 340, 341, 342, 343, 344, 345],
            [541, 438, 506, 510, 558, 522, 529, 513, 550, 529]),
        new(
            "LiberationSans-Regular.ttf", 2048, 2620, 2620,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139]),
        new(
            "LiberationSans-Bold.ttf", 2048, 2620, 2620,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139]),
        new(
            "LiberationSans-Italic.ttf", 2048, 2622, 2622,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139]),
        new(
            "LiberationSans-BoldItalic.ttf", 2048, 2622, 2622,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139, 1139]),
        new(
            "LiberationSerif-Regular.ttf", 2048, 2602, 2602,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024]),
        new(
            "LiberationSerif-Bold.ttf", 2048, 2602, 2602,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024]),
        new(
            "LiberationSerif-Italic.ttf", 2048, 2610, 2610,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024]),
        new(
            "LiberationSerif-BoldItalic.ttf", 2048, 2605, 2605,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024, 1024]),
        new(
            "LiberationMono-Regular.ttf", 2048, 2423, 2423,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229]),
        new(
            "LiberationMono-Bold.ttf", 2048, 2423, 2423,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229]),
        new(
            "LiberationMono-Italic.ttf", 2048, 2425, 2423,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229]),
        new(
            "LiberationMono-BoldItalic.ttf", 2048, 2425, 2423,
            [19, 20, 21, 22, 23, 24, 25, 26, 27, 28],
            [1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229, 1229]),
        new(
            "Selawik-Regular.ttf", 2048, 352, 352,
            [233, 234, 235, 236, 237, 238, 239, 240, 241, 242],
            [1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104]),
        new(
            "Selawik-Bold.ttf", 2048, 352, 352,
            [233, 234, 235, 236, 237, 238, 239, 240, 241, 242],
            [1178, 1178, 1178, 1178, 1178, 1178, 1178, 1178, 1178, 1178]),
        new(
            "Gelasio-Regular.ttf", 2048, 1070, 1068,
            [682, 683, 684, 685, 686, 687, 688, 689, 690, 691],
            [1257, 880, 1144, 1130, 1157, 1082, 1159, 1029, 1221, 1159]),
        new(
            "Gelasio-Bold.ttf", 2048, 1070, 1068,
            [682, 683, 684, 685, 686, 687, 688, 689, 690, 691],
            [1436, 1003, 1283, 1279, 1330, 1227, 1327, 1135, 1385, 1327]),
        new(
            "Gelasio-Italic.ttf", 2048, 1069, 1067,
            [682, 683, 684, 685, 686, 687, 688, 689, 690, 691],
            [1257, 880, 1144, 1130, 1157, 1082, 1159, 1017, 1221, 1159]),
        new(
            "Gelasio-BoldItalic.ttf", 2048, 1069, 1067,
            [682, 683, 684, 685, 686, 687, 688, 689, 690, 691],
            [1436, 1003, 1283, 1279, 1330, 1227, 1327, 1160, 1385, 1327]),
    ];

    /// <summary>
    /// The six bundled faces whose <c>hhea.numberOfHMetrics</c> is below their <c>maxp.numGlyphs</c>,
    /// so that their last glyphs take the trailing-advance run's repeated advance.
    /// </summary>
    /// <remarks>
    /// <b>Until ADR-018 there were none, and several suites said so.</b> Carlito and Caladea give
    /// every glyph its own <c>hmtx</c> pair, so the run was reachable only from a face
    /// <see cref="SyntheticSfnt"/> wrote — which is what <c>SubsetFaces.TrueTypeWithTrailingAdvanceRun</c>
    /// exists for and what <c>FontSubsetterTests</c> says it is for. Liberation Mono's Italic pair
    /// and all four Gelasio faces end two glyphs past their metric count, so the run is now a real
    /// face's shape as well as a written one. The synthetic face is not redundant — it is the one
    /// whose advances a test can name, and the bundled six end on glyphs no shaped run reaches —
    /// but the sentence "no bundled face has such a run" is retired, and this list is what replaces
    /// it. Read out of the binaries' own <c>hhea</c> and <c>maxp</c> and pinned by
    /// <see cref="The_vendored_face_reports_the_em_square_glyph_count_and_metric_count_its_tables_carry"/>,
    /// which asserts it in both directions.
    /// </remarks>
    private static readonly string[] WithTrailingAdvanceRun =
    [
        "LiberationMono-Italic.ttf",
        "LiberationMono-BoldItalic.ttf",
        "Gelasio-Regular.ttf",
        "Gelasio-Bold.ttf",
        "Gelasio-Italic.ttf",
        "Gelasio-BoldItalic.ttf",
    ];

    /// <summary>The twenty-six faces, by file name.</summary>
    /// <returns>One row per face.</returns>
    public static TheoryData<string> VendoredFaces()
    {
        TheoryData<string> data = new();
        foreach (FaceFacts facts in Vendored)
        {
            data.Add(facts.File);
        }

        return data;
    }

    /// <summary>The five tables FS-06 §4's formula cannot be evaluated without.</summary>
    /// <returns>One row per tag.</returns>
    public static TheoryData<string> RequiredTags() => new("head", "maxp", "hhea", "hmtx", "cmap");

    [Theory]
    [MemberData(nameof(VendoredFaces))]
    public void The_vendored_face_reports_the_em_square_glyph_count_and_metric_count_its_tables_carry(string file)
    {
        FaceFacts facts = Facts(file);
        var metrics = SfntHorizontalMetrics.Read(SfntFont.Read(Face(file)));

        metrics.UnitsPerEm.ShouldBe(
            facts.UnitsPerEm,
            customMessage:
                $"'{file}' declares head.unitsPerEm = {metrics.UnitsPerEm}. It is the denominator of "
                + "every ratio in FS-06 §4 and §5, so reading it from the wrong offset scales every "
                + "measurement of this face at once.");

        metrics.GlyphCount.ShouldBe(facts.GlyphCount);
        metrics.HorizontalMetricCount.ShouldBe(facts.HorizontalMetricCount);

        // Which faces have a trailing-advance run, in both directions. ADR-018 turned this from a
        // universal negative — "no bundled face has one, so a synthetic face has to" — into a census
        // of six, and the two directions are why: a seventh face acquiring one silently would leave
        // the suites that still reason from the negative unaware, and one of the six losing it would
        // quietly drop the only real-font coverage of FS-06 §4's "glyphs at or above that count take
        // the last entry's advance".
        bool expected = WithTrailingAdvanceRun.Contains(file, StringComparer.Ordinal);
        (metrics.HorizontalMetricCount < metrics.GlyphCount).ShouldBe(
            expected,
            customMessage:
                $"'{file}' has numberOfHMetrics {metrics.HorizontalMetricCount} against numGlyphs "
                + $"{metrics.GlyphCount}, so it {(expected ? "no longer has" : "now has")} a "
                + "trailing-advance run. SfntFontTests.WithTrailingAdvanceRun is the census and names "
                + "what depends on it.");
    }

    [Theory]
    [MemberData(nameof(VendoredFaces))]
    public void The_digits_resolve_to_the_glyph_ids_the_vendored_cmap_records(string file)
    {
        // FS-06 §4's `gid(d)`. Pinned per digit rather than through the §4 method, which takes a
        // maximum over the ten and so cannot distinguish a cmap walk that resolves nine of them.
        // Carlito is the sharp case: its '6' and '8' live at 1141/1142 while the other eight digits
        // run 399..406, so a segment walk that stops at the first segment, or that adds the wrong
        // segment's idDelta, gets a plausible-looking number for both.
        FaceFacts facts = Facts(file);
        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Face(file)));

        for (int digit = 0; digit < facts.DigitGlyphs.Length; digit++)
        {
            characterMap.GlyphId('0' + digit).ShouldBe(
                facts.DigitGlyphs[digit],
                customMessage: $"'{file}' maps U+003{digit} to a different glyph than its cmap records.");
        }
    }

    [Theory]
    [MemberData(nameof(VendoredFaces))]
    public void The_digit_glyphs_advance_by_the_widths_the_vendored_hmtx_records(string file)
    {
        FaceFacts facts = Facts(file);
        var font = SfntFont.Read(Face(file));
        var metrics = SfntHorizontalMetrics.Read(font);
        var characterMap = SfntCharacterMap.Read(font);

        for (int digit = 0; digit < facts.DigitAdvances.Length; digit++)
        {
            metrics.AdvanceWidth(characterMap.GlyphId('0' + digit)).ShouldBe(
                facts.DigitAdvances[digit],
                customMessage: $"'{file}' advances U+003{digit} by a different width than its hmtx records.");
        }
    }

    [Theory]
    [MemberData(nameof(VendoredFaces))]
    public void Every_vendored_face_maps_all_ten_digits(string file)
    {
        // Weaker than the pinned ids and worth having beside them: it says the *reason* the pins
        // hold is that these faces cover the digits, so a face re-vendored from a subset build
        // fails here with one sentence instead of ten mismatched numbers.
        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Face(file)));

        for (int digit = '0'; digit <= '9'; digit++)
        {
            characterMap.GlyphId(digit).ShouldNotBe(
                (ushort)0,
                customMessage:
                    $"'{file}' has no glyph for U+{digit:X4}, so FS-06 §4 would measure .notdef for it.");
        }
    }

    [Fact]
    public void Every_bundled_face_resolves_through_a_format_4_cmap()
    {
        // The premise SyntheticSfnt exists for, asserted rather than assumed: if a re-vendoring
        // ever brings a format 12 subtable with it, the format 4 branch stops being covered by the
        // eight theories above and this is where that is noticed.
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            SfntCharacterMap.Read(SfntFont.Read(face.ReadBytes())).Format.ShouldBe(4);
        }
    }

    [Fact]
    public void A_glyph_past_numberOfHMetrics_takes_the_last_advance()
    {
        // hmtx is numberOfHMetrics (advance, bearing) pairs followed by bearings alone, and every
        // glyph past the count repeats the last pair's advance. Reading it as a flat array returns
        // a left side bearing — signed, and here zero — as an advance for glyph 3 upwards, which
        // would make the MDW of a monospaced-tail font 0.
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("cmap", DigitCmap(1)),
            ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(3)),
            ("hmtx", SyntheticSfnt.Hmtx(100, 200, 300)),
            ("maxp", SyntheticSfnt.Maxp(12)));

        var metrics = SfntHorizontalMetrics.Read(SfntFont.Read(font));

        metrics.AdvanceWidth(0).ShouldBe((ushort)100);
        metrics.AdvanceWidth(1).ShouldBe((ushort)200);
        metrics.AdvanceWidth(2).ShouldBe((ushort)300);
        metrics.AdvanceWidth(3).ShouldBe((ushort)300, "the first glyph of the trailing run");
        metrics.AdvanceWidth(11).ShouldBe((ushort)300, "the last glyph of the trailing run");
    }

    [Fact]
    public void A_format_12_subtable_is_preferred_over_a_format_4_one()
    {
        byte[] cmap = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('0', '9', 1))),
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsFullEncoding,
                SyntheticSfnt.CoverageSubtable((0x30, 0x39, 20))));

        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Font(cmap, 40)));

        characterMap.Format.ShouldBe(12);
        characterMap.GlyphId('0').ShouldBe((ushort)20);
    }

    [Fact]
    public void A_format_12_subtable_maps_above_the_BMP()
    {
        // U+1D7F6..U+1D7FF, MATHEMATICAL MONOSPACE DIGIT ZERO..NINE — a range only format 12 can
        // reach, and the reason FS-06 §11.2 keeps a format 12 cmap in a subset when one is used.
        byte[] cmap = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsFullEncoding,
                SyntheticSfnt.CoverageSubtable((0x1D7F6, 0x1D7FF, 40))));

        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Font(cmap, 64)));

        characterMap.GlyphId(0x1D7F6).ShouldBe((ushort)40);
        characterMap.GlyphId(0x1D7FF).ShouldBe((ushort)49);
        characterMap.GlyphId(0x1D7F5).ShouldBe((ushort)0);
        characterMap.GlyphId(SfntCharacterMap.MaxCodePoint).ShouldBe((ushort)0);
    }

    [Fact]
    public void A_format_4_subtable_maps_nothing_above_the_BMP()
    {
        // Format 4's code points are uint16, so a supplementary code point is simply absent from it
        // — the unmapped case, not a malformed one, and not a truncation of the code point to its
        // low sixteen bits, which would map U+10030 onto the glyph for '0'.
        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Font(DigitCmap(1), 16)));

        characterMap.Format.ShouldBe(4);
        characterMap.GlyphId(0x10030).ShouldBe((ushort)0);
    }

    [Fact]
    public void A_hole_in_a_format_4_glyph_array_is_unmapped_rather_than_shifted_by_the_delta()
    {
        // The glyph-array branch of format 4, with a non-zero idDelta. The format says a zero entry
        // means unmapped and must not have the delta added: without that rule every hole in the
        // array becomes glyph 5 here, and a digit the font does not have would measure as one it
        // does.
        byte[] cmap = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.IndexedSubtable('0', 5, 7, 0, 9)));

        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Font(cmap, 32)));

        characterMap.GlyphId('0').ShouldBe((ushort)12);
        characterMap.GlyphId('1').ShouldBe((ushort)0);
        characterMap.GlyphId('2').ShouldBe((ushort)14);
    }

    [Fact]
    public void A_windows_subtable_wins_a_tie_with_a_unicode_one()
    {
        // Both are format 4 and both are Unicode, so the choice has to be a stated rule: the
        // Windows record wins even though it is the later of the two. A reader that took "the first
        // eligible" would measure this font differently after a re-vendoring that reordered two
        // subtables describing the same mapping — the same font, a different answer.
        byte[] cmap = SyntheticSfnt.Cmap(
            (SyntheticSfnt.UnicodePlatform, 3, SyntheticSfnt.SegmentedSubtable(('0', '9', 1))),
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('0', '9', 50))));

        SfntCharacterMap.Read(SfntFont.Read(Font(cmap, 64))).GlyphId('0').ShouldBe((ushort)50);
    }

    [Fact]
    public void A_symbol_subtable_is_not_read_as_Unicode()
    {
        // Platform 3 encoding 0 maps the U+F000 private-use block, so U+0030 in it is whatever glyph
        // the font put there — not a digit. Reading it as Unicode would give a confidently wrong
        // MDW for every symbol font.
        byte[] cmap = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsSymbolEncoding,
                SyntheticSfnt.SegmentedSubtable(('0', '9', 77))));

        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Font(cmap, 96)));

        characterMap.Format.ShouldBe(0);
        characterMap.GlyphId('0').ShouldBe((ushort)0);
    }

    [Fact]
    public void A_cmap_offering_no_format_4_or_12_Unicode_subtable_maps_every_code_point_to_glyph_zero()
    {
        // A format 6 Macintosh subtable, and a cmap with no subtables at all. Neither is a
        // malformed font, and FS-06 §4's formula applies literally to what is left: every digit is
        // unmapped, so every digit is glyph 0. Whether a font covers the text is FS-06 §6.4's
        // question, not this one's.
        byte[] trimmed = SyntheticSfnt.Cmap(
            (SyntheticSfnt.MacintoshPlatform, 0, SyntheticSfnt.TrimmedSubtable('0', 1, 2, 3)));

        SfntCharacterMap.Read(SfntFont.Read(Font(trimmed, 16))).GlyphId('0').ShouldBe((ushort)0);
        SfntCharacterMap.Read(SfntFont.Read(Font(SyntheticSfnt.Cmap(), 16))).GlyphId('0').ShouldBe((ushort)0);
    }

    [Fact]
    public void The_first_directory_record_of_a_duplicated_tag_wins()
    {
        // The format admits one record per tag; a file with two has two answers. Taking the earlier
        // one is a rule, so the reader gives the same measurement on every run and every machine —
        // FS-00 §3 R4 makes the output a function of the input bytes, malformed ones included.
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("cmap", DigitCmap(1)),
            ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
            ("head", SyntheticSfnt.Head(2048)),
            ("hhea", SyntheticSfnt.Hhea(16)),
            ("hmtx", SyntheticSfnt.Hmtx([.. Enumerable.Repeat((ushort)500, 16)])),
            ("maxp", SyntheticSfnt.Maxp(16)));

        SfntHorizontalMetrics.Read(SfntFont.Read(font)).UnitsPerEm.ShouldBe(SyntheticUnitsPerEm);
    }

    [Fact]
    public void A_CFF_flavoured_font_is_read()
    {
        // FS-06 §1 step 1 scans .otf, whose outlines live in a CFF table rather than glyf. Nothing
        // FS-06 §4 reads differs, so the only thing that could refuse such a font is an sfntVersion
        // check that admits 0x00010000 alone.
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.OpenTypeCffVersion,
            ("cmap", DigitCmap(1)),
            ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(16)),
            ("hmtx", SyntheticSfnt.Hmtx([.. Enumerable.Repeat((ushort)500, 16)])),
            ("maxp", SyntheticSfnt.Maxp(16)));

        SfntFont.Read(font).Version.ShouldBe(SyntheticSfnt.OpenTypeCffVersion);
        SfntHorizontalMetrics.Read(SfntFont.Read(font)).UnitsPerEm.ShouldBe(SyntheticUnitsPerEm);
    }

    [Fact]
    public void A_file_shorter_than_an_offset_table_is_refused()
    {
        Should.Throw<SfntFormatException>(() => SfntFont.Read(ReadOnlyMemory<byte>.Empty))
            .Message.ShouldContain("0 bytes");

        Should.Throw<SfntFormatException>(() => SfntFont.Read(new byte[SyntheticSfnt.OffsetTableLength - 1]))
            .Message.ShouldContain("11 bytes");
    }

    [Fact]
    public void A_collection_header_is_refused_by_name()
    {
        // FS-06 OPEN-7: §1 step 1 scans .ttc, but ResolvedFont carries no face index, so which face
        // of a collection was resolved is not stated anywhere. Defaulting to face 0 would be this
        // reader inventing the rule; the message names the open decision instead.
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.CollectionVersion,
            ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)));

        string message = Should.Throw<SfntFormatException>(() => SfntFont.Read(font)).Message;

        message.ShouldContain("ttcf");
        message.ShouldContain("OPEN-7");
    }

    [Fact]
    public void An_unknown_sfntVersion_is_refused()
    {
        byte[] font = SyntheticSfnt.Assemble(0x0002_0000, ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)));

        Should.Throw<SfntFormatException>(() => SfntFont.Read(font))
            .Message.ShouldContain("0x00020000");
    }

    [Fact]
    public void A_directory_that_does_not_fit_the_file_is_refused()
    {
        // numTables is sixteen bits of attacker-controlled input, and a directory of 500 records
        // needs 8012 bytes this file does not have. Refused before the loop allocates for it.
        byte[] font = SyntheticSfnt.PatchUInt16(ValidFont(), 4, 500);

        Should.Throw<SfntFormatException>(() => SfntFont.Read(font))
            .Message.ShouldContain("500 tables");
    }

    [Fact]
    public void A_table_reaching_past_the_end_of_the_file_is_refused()
    {
        byte[] valid = ValidFont();
        byte[] font = SyntheticSfnt.PatchUInt32(
            valid, SyntheticSfnt.DirectoryRecordOffset(valid, "head") + 12, 0x1_0000);

        Should.Throw<SfntFormatException>(() => SfntFont.Read(font))
            .Message.ShouldContain("'head' table is declared at offset");
    }

    [Fact]
    public void A_table_whose_offset_and_length_overflow_32_bits_is_refused()
    {
        // offset 0xFFFFFFF0 plus length 0x20 is 0x1_00000010, which truncated to 32 bits is 16 —
        // comfortably "inside" a file of any size. The bounds check is 64-bit for this reason.
        byte[] valid = ValidFont();
        int record = SyntheticSfnt.DirectoryRecordOffset(valid, "head");
        byte[] font = SyntheticSfnt.PatchUInt32(
            SyntheticSfnt.PatchUInt32(valid, record + 8, 0xFFFF_FFF0), record + 12, 0x20);

        Should.Throw<SfntFormatException>(() => SfntFont.Read(font));
    }

    [Theory]
    [MemberData(nameof(RequiredTags))]
    public void A_font_missing_a_required_table_is_refused(string missing)
    {
        (string Tag, byte[] Bytes)[] tables = [.. ValidTables().Where(table => table.Tag != missing)];

        Should.Throw<SfntFormatException>(
                () => ReadEverything(SyntheticSfnt.Assemble(SyntheticSfnt.TrueTypeVersion, tables)))
            .Message.ShouldContain($"no '{missing}' table");
    }

    [Fact]
    public void A_truncated_table_is_refused_at_the_field_that_leaves_it()
    {
        // head is 54 bytes and unitsPerEm sits at offset 18. A ten-byte head is structurally in the
        // file and in the directory, so nothing before the field read can notice it.
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            [.. Replace(ValidTables(), "head", new byte[10])]);

        Should.Throw<SfntFormatException>(() => ReadEverything(font))
            .Message.ShouldContain("'head' table is 10 bytes");
    }

    [Fact]
    public void A_zero_em_square_is_refused()
    {
        // The one value FS-06 §4's division cannot take. Every other unitsPerEm yields a ratio.
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            [.. Replace(ValidTables(), "head", SyntheticSfnt.Head(0))]);

        Should.Throw<SfntFormatException>(() => ReadEverything(font))
            .Message.ShouldContain("head.unitsPerEm = 0");
    }

    [Fact]
    public void A_zero_numberOfHMetrics_is_refused()
    {
        // With no entries there is no last entry for the trailing run to repeat, so no glyph in the
        // font would have a readable advance.
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            [.. Replace(ValidTables(), "hhea", SyntheticSfnt.Hhea(0))]);

        Should.Throw<SfntFormatException>(() => ReadEverything(font))
            .Message.ShouldContain("hhea.numberOfHMetrics = 0");
    }

    [Fact]
    public void A_numberOfHMetrics_above_numGlyphs_is_refused()
    {
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            [.. Replace(ValidTables(), "maxp", SyntheticSfnt.Maxp(3))]);

        Should.Throw<SfntFormatException>(() => ReadEverything(font))
            .Message.ShouldContain("cannot exceed the glyph count");
    }

    [Fact]
    public void An_hmtx_shorter_than_numberOfHMetrics_is_refused()
    {
        // Refused once, at construction, rather than at the first glyph that falls off the end:
        // a font this shape would otherwise measure some digits and throw on others, and the
        // maximum FS-06 §4 takes would depend on which.
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            [.. Replace(ValidTables(), "hmtx", SyntheticSfnt.Hmtx(100, 200))]);

        Should.Throw<SfntFormatException>(() => ReadEverything(font))
            .Message.ShouldContain("its hmtx table is 8 bytes");
    }

    [Fact]
    public void A_glyph_the_font_does_not_define_is_no_glyph_in_its_cmap_and_has_no_advance()
    {
        // FS-06 §1: the character is one the font does not cover, so another font can draw it. Asked for
        // by its number the glyph is refused, because nothing in the file describes it.
        var parsed = SfntFont.Read(Font(DigitCmap(15), 16));
        var metrics = SfntHorizontalMetrics.Read(parsed);
        var characterMap = SfntCharacterMap.Read(parsed);

        characterMap.GlyphId('0').ShouldBe((ushort)15);
        characterMap.GlyphId('1').ShouldBe((ushort)0);
        Should.Throw<SfntFormatException>(() => metrics.AdvanceWidth(16))
            .Message.ShouldContain("maxp.numGlyphs is 16");
    }

    [Fact]
    public void A_format_12_group_naming_a_glyph_above_65535_is_refused()
    {
        byte[] cmap = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsFullEncoding,
                SyntheticSfnt.CoverageSubtable((0x30, 0x39, 70_000))));

        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Font(cmap, 16)));

        Should.Throw<SfntFormatException>(() => characterMap.GlyphId('0'))
            .Message.ShouldContain("at most 65536 glyphs");
    }

    [Fact]
    public void A_format_4_subtable_with_no_segments_is_refused()
    {
        // segCountX2 = 0 leaves the binary search with an empty array to search, and the four
        // parallel arrays with no extent. Refused when the subtable is chosen, not on first use.
        byte[] valid = Font(DigitCmap(1), 16);
        int segmentCountField = SyntheticSfnt.TableOffset(valid, "cmap")
            + SyntheticSfnt.CmapSubtableOffset(1)
            + 6;

        Should.Throw<SfntFormatException>(
                () => SfntCharacterMap.Read(SfntFont.Read(SyntheticSfnt.PatchUInt16(valid, segmentCountField, 0))))
            .Message.ShouldContain("segCountX2 = 0");
    }

    [Fact]
    public void A_cmap_subtable_offset_outside_its_table_is_refused()
    {
        // Not skipped as ineligible: a Unicode encoding record pointing nowhere is a corrupt font,
        // and treating it as "this font has fewer subtables" would silently narrow its repertoire.
        byte[] valid = Font(DigitCmap(1), 16);
        int subtableOffsetField = SyntheticSfnt.TableOffset(valid, "cmap") + 8;

        Should.Throw<SfntFormatException>(
            () => SfntCharacterMap.Read(SfntFont.Read(SyntheticSfnt.PatchUInt32(valid, subtableOffsetField, 0x7FFF))));
    }

    [Fact]
    public void A_code_point_outside_Unicode_is_the_callers_error_not_the_fonts()
    {
        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Face("Carlito-Regular.ttf")));

        Should.Throw<ArgumentOutOfRangeException>(() => characterMap.GlyphId(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => characterMap.GlyphId(SfntCharacterMap.MaxCodePoint + 1));
    }

    [Fact]
    public void A_tag_is_described_by_its_characters_with_unprintable_bytes_replaced()
    {
        // The tag in a refusal message comes out of a malformed font, so it is arbitrary input.
        SfntFont.DescribeTag(SfntFont.HeadTag).ShouldBe("head");
        SfntFont.DescribeTag(SfntFont.CmapTag).ShouldBe("cmap");
        SfntFont.DescribeTag(0x0001_0000).ShouldBe("....");
    }

    [Fact]
    public void A_format_12_subtable_wins_even_when_the_format_4_one_is_the_Windows_record()
    {
        // The preference rule FS-06 §4 states is ordered — format first, platform only as its
        // tie-break — and this is the pairing that tells the two ranks apart. The other format 12
        // test gives both subtables platform 3, so a reader that ranked platform above format would
        // pass it and still measure this font through the format 4 subtable. Here the format 4 one
        // is the Windows record, which that reader would prefer; the FS says the format 12 one wins.
        byte[] cmap = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('0', '9', 1))),
            (SyntheticSfnt.UnicodePlatform, 4, SyntheticSfnt.CoverageSubtable((0x30, 0x39, 20))));

        var characterMap = SfntCharacterMap.Read(SfntFont.Read(Font(cmap, 40)));

        characterMap.Format.ShouldBe(12);
        characterMap.GlyphId('0').ShouldBe(
            (ushort)20,
            customMessage:
                "The format 4 Windows record won over the format 12 Unicode one, so the preference "
                + "ranks platform above format. FS-06 §4 ranks format first.");
    }

    [Fact]
    public void The_earlier_of_two_equally_ranked_encoding_records_wins()
    {
        // The third and last clause of FS-06 §4's preference rule, and the one with no observable
        // consequence until a font ships two records of the same platform and format — which is
        // exactly the font a re-vendoring can produce. A `>=` where the reader has `>` would take
        // the later record, and the same bytes would then measure differently depending on the
        // order a font tool happened to emit two equivalent subtables in (FS-00 §3 R4).
        byte[] twoFormat4 = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('0', '9', 11))),
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('0', '9', 31))));

        SfntCharacterMap.Read(SfntFont.Read(Font(twoFormat4, 64))).GlyphId('0').ShouldBe(
            (ushort)11,
            customMessage: "The second of two identically ranked format 4 records displaced the first.");

        byte[] twoFormat12 = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsFullEncoding,
                SyntheticSfnt.CoverageSubtable((0x30, 0x39, 11))),
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsFullEncoding,
                SyntheticSfnt.CoverageSubtable((0x30, 0x39, 31))));

        SfntCharacterMap.Read(SfntFont.Read(Font(twoFormat12, 64))).GlyphId('0').ShouldBe(
            (ushort)11,
            customMessage: "The second of two identically ranked format 12 records displaced the first.");
    }

    [Fact]
    public void The_last_glyph_a_font_defines_has_an_advance_and_the_one_past_it_does_not()
    {
        // The `>= GlyphCount` boundary itself. The other refusal test asks for glyph 900 of a
        // 16-glyph font, which a `>` would also reject; only numGlyphs exactly distinguishes them,
        // and a reader that admitted it would answer with the trailing run's last advance — a
        // plausible number for a glyph the font does not have.
        var metrics = SfntHorizontalMetrics.Read(SfntFont.Read(Font(DigitCmap(1), 16)));

        metrics.AdvanceWidth(15).ShouldBe((ushort)500, "the last glyph maxp.numGlyphs = 16 defines");

        Should.Throw<SfntFormatException>(() => metrics.AdvanceWidth(16))
            .Message.ShouldContain("maxp.numGlyphs is 16");
    }

    [Fact]
    public void A_cmap_declaring_more_encoding_records_than_it_holds_is_refused()
    {
        // numTables of the cmap is sixteen bits out of the font, and the encoding records are walked
        // before anything has been chosen. Refusing is what keeps the walk inside the table: the
        // alternative is reading platform ids out of whatever follows the cmap.
        byte[] valid = Font(DigitCmap(1), 16);
        int recordCountField = SyntheticSfnt.TableOffset(valid, "cmap") + 2;

        Should.Throw<SfntFormatException>(
                () => SfntCharacterMap.Read(SfntFont.Read(SyntheticSfnt.PatchUInt16(valid, recordCountField, 500))))
            .Message.ShouldContain("'cmap' table is");
    }

    [Fact]
    public void A_format_4_idRangeOffset_reaching_outside_the_cmap_is_refused()
    {
        // The glyph array is the one part of a format 4 subtable whose extent the subtable does not
        // declare, so choosing it cannot validate it and the lookup has to be bounds-checked in its
        // own right. idRangeOffset is added to the address it was read from, so a large one walks
        // the read straight off the end of the table — the read this reader most needs to refuse,
        // because a font is untrusted input.
        byte[] valid = Font(
            SyntheticSfnt.Cmap(
                (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                    SyntheticSfnt.IndexedSubtable('0', 5, 7, 0, 9))),
            32);

        // idRangeOffset[0] of a two-segment subtable: header 16, then endCode, startCode and
        // idDelta arrays of segCountX2 = 4 bytes each.
        int idRangeOffsetField = SyntheticSfnt.TableOffset(valid, "cmap")
            + SyntheticSfnt.CmapSubtableOffset(1)
            + 16 + (3 * 4);

        var characterMap = SfntCharacterMap.Read(
            SfntFont.Read(SyntheticSfnt.PatchUInt16(valid, idRangeOffsetField, 0xFFF0)));

        Should.Throw<SfntFormatException>(() => characterMap.GlyphId('0'))
            .Message.ShouldContain("lies outside it");
    }

    [Fact]
    public void A_format_12_subtable_declaring_more_groups_than_the_cmap_holds_is_refused()
    {
        // numGroups is thirty-two bits out of the font and bounds the group binary search. Refused
        // when the subtable is chosen, so the search never runs against a count the table cannot
        // back — and so that a count too large for an int cannot become a negative one.
        byte[] valid = Font(
            SyntheticSfnt.Cmap(
                (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsFullEncoding,
                    SyntheticSfnt.CoverageSubtable((0x30, 0x39, 1)))),
            16);

        int groupCountField = SyntheticSfnt.TableOffset(valid, "cmap")
            + SyntheticSfnt.CmapSubtableOffset(1)
            + 12;

        Should.Throw<SfntFormatException>(
                () => SfntCharacterMap.Read(
                    SfntFont.Read(SyntheticSfnt.PatchUInt32(valid, groupCountField, 0x1000_0000))))
            .Message.ShouldContain("268435456 groups");
    }

    [Fact]
    public void A_format_4_subtable_with_an_odd_segCountX2_is_refused()
    {
        // segCountX2 is twice a segment count by its own definition, so an odd one describes half a
        // segment. Halving it would give the four parallel arrays a length the subtable does not
        // have, and the binary search a last segment that is one byte of the next array.
        byte[] valid = Font(DigitCmap(1), 16);
        int segmentCountField = SyntheticSfnt.TableOffset(valid, "cmap")
            + SyntheticSfnt.CmapSubtableOffset(1)
            + 6;

        Should.Throw<SfntFormatException>(
                () => SfntCharacterMap.Read(SfntFont.Read(SyntheticSfnt.PatchUInt16(valid, segmentCountField, 5))))
            .Message.ShouldContain("segCountX2 = 5");
    }

    /// <summary>Reads every table FS-06 §4's formula needs, so one call exercises all five.</summary>
    /// <param name="font">The font file.</param>
    private static void ReadEverything(ReadOnlyMemory<byte> font)
    {
        var parsed = SfntFont.Read(font);
        SfntHorizontalMetrics.Read(parsed);
        SfntCharacterMap.Read(parsed);
    }

    /// <summary>A Windows BMP format 4 <c>cmap</c> mapping U+0030..U+0039 onto ten glyphs.</summary>
    /// <param name="startGlyph">The glyph U+0030 maps to.</param>
    /// <returns>The <c>cmap</c> table bytes.</returns>
    private static byte[] DigitCmap(int startGlyph) =>
        SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('0', '9', startGlyph))));

    /// <summary>A valid synthetic font with the given <c>cmap</c> and one advance per glyph.</summary>
    /// <param name="cmap">The <c>cmap</c> table.</param>
    /// <param name="glyphCount">How many glyphs the font defines.</param>
    /// <returns>The font file.</returns>
    private static byte[] Font(byte[] cmap, ushort glyphCount) =>
        SyntheticSfnt.Font(
            SyntheticUnitsPerEm, glyphCount, [.. Enumerable.Repeat((ushort)500, glyphCount)], cmap);

    private static byte[] ValidFont() =>
        SyntheticSfnt.Assemble(SyntheticSfnt.TrueTypeVersion, ValidTables());

    private static (string Tag, byte[] Bytes)[] ValidTables() =>
    [
        ("cmap", DigitCmap(1)),
        ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
        ("hhea", SyntheticSfnt.Hhea(16)),
        ("hmtx", SyntheticSfnt.Hmtx([.. Enumerable.Repeat((ushort)500, 16)])),
        ("maxp", SyntheticSfnt.Maxp(16)),
    ];

    private static IEnumerable<(string Tag, byte[] Bytes)> Replace(
        (string Tag, byte[] Bytes)[] tables,
        string tag,
        byte[] bytes) =>
        tables.Select(table => table.Tag == tag ? (table.Tag, bytes) : table);

    private static FaceFacts Facts(string file) => Vendored.Single(facts => facts.File == file);

    private static byte[] Face(string file) =>
        BundledFonts.Faces.Single(face => face.ResourceName == FontResourcePrefix + file).ReadBytes();
}
