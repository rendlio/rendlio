using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfEmbeddedFont"/>: what FS-07 §4 derives from FS-06 §11.6's handoff — the
/// <c>TAG+Family</c> name, the <c>/W</c> values and the nominal advance that reads them, the
/// <c>CIDSet</c> bits and the <c>ToUnicode</c> CMap — held against the clauses rather than against
/// the emitter that consumes them.
/// </summary>
public sealed class PdfEmbeddedFontTests
{
    private const string Tag = "ABCDEF";

    private static readonly IrFont Carlito = new(0, "Carlito", 400, false, new string('a', 64));

    private static readonly byte[] SubsetBytes = [0x00, 0x01, 0x00, 0x00];

    [Fact]
    public void BaseFont_is_the_tag_plus_the_IR_family_composed_once()
    {
        // FS-06 §11.5 / ADR-001 Addendum A §A.6 instruction 3: the tag is taken, never derived, and
        // the family is the IR's. One property, read by the Type0, the CIDFont and the descriptor.
        PdfEmbeddedFont font = Font();

        Assert.Equal("ABCDEF+Carlito", font.BaseFont);
        Assert.Equal("ABCDEF+Carlito", font.BaseFontName);
    }

    [Theory]
    [InlineData("Times New Roman", "ABCDEF+Times#20New#20Roman")]
    [InlineData("Noto Sans #1", "ABCDEF+Noto#20Sans#20#231")]
    [InlineData("Ünicode", "ABCDEF+#C3#9Cnicode")]
    [InlineData("a(b)c/d", "ABCDEF+a#28b#29c#2Fd")]
    public void A_family_the_name_syntax_cannot_carry_verbatim_is_escaped_not_truncated(string family, string token)
    {
        // ISO 32000-1 §7.3.5: a space ends a name token, so an unescaped family with one in it is a
        // /BaseFont a reader stops reading at the first word. The value survives; only its spelling
        // changes.
        PdfEmbeddedFont font = Font(Carlito with { Family = family });

        Assert.Equal(Tag + "+" + family, font.BaseFont);
        Assert.Equal(token, font.BaseFontName);
    }

    [Fact]
    public void The_resource_name_is_F_and_the_font_id()
    {
        Assert.Equal("F0", Font().ResourceName);
        Assert.Equal("F7", Font(Carlito with { Id = 7 }).ResourceName);
    }

    [Fact]
    public void Flags_is_symbolic_and_italic_follows_the_IR_record()
    {
        // Identity-H makes the codes glyph indices, which is not the standard Latin set the
        // Nonsymbolic bit asserts; the italic bit is the one descriptor fact the IR does carry.
        Assert.Equal(4, Font().Flags);
        Assert.Equal(4 | 64, Font(Carlito with { Italic = true }).Flags);
    }

    [Theory]
    [InlineData(1229, 2048, "600.0977")]
    [InlineData(1139, 2048, "556.1523")]
    [InlineData(8, 2048, "3.9062")]
    [InlineData(24, 2048, "11.7188")]
    [InlineData(500, 1000, "500")]
    [InlineData(2048, 2048, "1000")]
    [InlineData(0, 2048, "0")]
    public void A_width_entry_is_advance_times_1000_over_the_em_rounded_half_to_even_at_1e_4(int advance, int unitsPerEm, string spelled)
    {
        // FS-07 §4 item 1 gives the derivation and leaves the spelling to the emitter; this emitter
        // spells it as PdfOperands.Coordinate does. 8/2048 × 1000 = 3.90625 is the midpoint case §4
        // names for a 2048-em face — k/256 × 10^4 exactly half — and half-to-even takes it down;
        // 24/2048 × 1000 = 11.71875 is the same midpoint taken up.
        double entry = PdfEmbeddedFont.WidthEntry((ushort)advance, (ushort)unitsPerEm);

        Assert.Equal(spelled, PdfOperands.Coordinate(entry));

        // And the value is what its spelling parses back to — §4 item 2's "one number".
        Assert.Equal(double.Parse(spelled, CultureInfo.InvariantCulture), entry);
    }

    [Fact]
    public void The_nominal_advance_reads_the_written_width_not_the_exact_quotient()
    {
        // 1139 × 1000 / 2048 = 556.15234375 exactly; the written /W is 556.1523, so a viewer
        // advances by 556.1523 × 12 / 1000 and the TJ rule must correct against that number.
        PdfEmbeddedFont font = Font(gids: [0, 33], advances: new() { [0] = 1229, [33] = 1139 });

        Assert.Equal(556.1523, font.Width(33));
        Assert.Equal(556.1523 * 12.0 / 1000.0, font.NominalAdvancePt(33, 12.0));
        Assert.NotEqual(556.15234375 * 12.0 / 1000.0, font.NominalAdvancePt(33, 12.0));
    }

    [Fact]
    public void The_W_array_groups_consecutive_gids_in_the_handoffs_order()
    {
        PdfEmbeddedFont font = Font(
            gids: [0, 2, 3, 67],
            advances: new() { [0] = 1229, [2] = 463, [3] = 1000, [67] = 1050 });

        // 1000 × 1000 / 2048 = 488.28125 is one of the midpoints FS-07 §4 names for a 2048-em face
        // (k ≡ 8 mod 16), and half-to-even takes it down to the even digit.
        Assert.Equal("[0 [600.0977] 2 [226.0742 488.2812] 67 [512.6953]]", font.WidthsArray());
    }

    [Theory]
    [InlineData(2048, 256, 0xFF)]
    [InlineData(2007, 251, 0xFE)]
    [InlineData(2001, 251, 0x80)]
    [InlineData(68, 9, 0xF0)]
    public void The_CIDSet_sets_a_bit_for_every_CID_the_program_defines_high_order_first(
        ushort glyphCount,
        int length,
        int last)
    {
        // ISO 19005-2 §6.2.11.4.2: the set identifies "all CIDs which are present in the font
        // program, regardless of whether a CID in the font is referenced or used by the PDF or
        // not". With FS-07 §4's /CIDToGIDMap /Identity a CID is a gid, and FS-06 §11.3's subset
        // keeps every one of the face's glyph slots — dropping a glyph empties its glyf record
        // rather than removing the slot — so the answer is maxp.numGlyphs bits, all set, whatever
        // the retained set is.
        //
        // Measured rather than reasoned into place: written from the retained set instead,
        // spec/fixtures/PDF/min-text failed veraPDF 1.30.2 on exactly this clause and on nothing
        // else (RE-690).
        PdfEmbeddedFont font = Font(
            gids: [0, 2, 67],
            advances: new() { [0] = 1, [2] = 1, [67] = 1 },
            glyphCount: glyphCount);

        byte[] bits = font.CidSet();

        Assert.Equal(length, bits.Length);
        Assert.All(bits[..^1], static octet => Assert.Equal(0xFF, octet));

        // The last byte is the only one that can hold spare bits, and they are zero: they name CIDs
        // the program does not define, and setting them would claim glyphs that are not there.
        Assert.Equal(last, bits[^1]);
        Assert.Equal(glyphCount, bits.Sum(octet => System.Numerics.BitOperations.PopCount(octet)));
    }

    [Fact]
    public void The_CIDSet_does_not_vary_with_which_glyphs_the_document_drew()
    {
        // The corollary, and the one that would catch a half-applied change: two fonts over the
        // same program and different retained sets have the same CIDSet, because the clause is
        // about the program. A CIDSet built from the retained set differs between these two.
        byte[] few = Font(gids: [0, 2], advances: new() { [0] = 1, [2] = 1 }, glyphCount: 300).CidSet();
        byte[] more = Font(
            gids: [0, 2, 67, 299],
            advances: new() { [0] = 1, [2] = 1, [67] = 1, [299] = 1 },
            glyphCount: 300).CidSet();

        Assert.Equal(few, more);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(67)]
    public void A_glyph_count_that_does_not_cover_the_retained_set_is_refused(ushort glyphCount)
    {
        // Zero is a program with no glyphs, which no font is; 67 is one glyph short of the highest
        // gid this handoff retains, so a CIDSet written to it would not list a glyph the document
        // draws. Both are broken handoffs rather than inputs, and both are refused by name.
        Assert.Equal(
            "glyphCount",
            Assert.Throws<ArgumentOutOfRangeException>(() => Font(
                gids: [0, 2, 67],
                advances: new() { [0] = 1, [2] = 1, [67] = 1 },
                glyphCount: glyphCount)).ParamName);
    }

    [Fact]
    public void The_ToUnicode_CMap_maps_each_gid_to_its_cluster_string_as_UTF16BE()
    {
        // A one-character cluster, a two-character one (Carlito's fi ligature, FS-06 §11.6's
        // lead-glyph rule) and one above U+FFFF, which is two code units — the multi-character
        // support FS-07 §4 names, exercised in both directions.
        PdfEmbeddedFont font = Font(
            gids: [0, 33, 67, 70],
            unicode: new SortedDictionary<ushort, string> { [33] = "R", [67] = "fi", [70] = "\U0001F600" },
            advances: new() { [0] = 1, [33] = 1, [67] = 1, [70] = 1 });

        string cmap = font.ToUnicodeCMap();

        string[] lines = cmap.Split('\n');
        Assert.Equal("/CIDInit /ProcSet findresource begin", lines[0]);
        Assert.Contains("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def", lines);
        Assert.Contains("/CMapName /Adobe-Identity-UCS def", lines);
        Assert.Contains("1 begincodespacerange", lines);
        Assert.Contains("<0000> <FFFF>", lines);
        Assert.Contains("3 beginbfchar", lines);
        Assert.Contains("<0021> <0052>", lines);
        Assert.Contains("<0043> <00660069>", lines);
        Assert.Contains("<0046> <D83DDE00>", lines);
        Assert.Contains("endbfchar", lines);
        Assert.EndsWith("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n", cmap, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', cmap);
        Assert.All(cmap, static character => Assert.True(character < 0x80, "the CMap is ASCII"));

        // The entries come out in the map's own order, and that order is the one it arrived in.
        Assert.True(
            Array.IndexOf(lines, "<0021> <0052>") < Array.IndexOf(lines, "<0043> <00660069>")
            && Array.IndexOf(lines, "<0043> <00660069>") < Array.IndexOf(lines, "<0046> <D83DDE00>"));
    }

    [Fact]
    public void A_CMap_with_more_than_a_hundred_entries_is_written_in_sections_of_at_most_a_hundred()
    {
        var unicode = new SortedDictionary<ushort, string>();
        var advances = new Dictionary<ushort, ushort> { [0] = 1 };
        var gids = new List<ushort> { 0 };
        for (ushort gid = 1; gid <= 250; gid++)
        {
            gids.Add(gid);
            unicode[gid] = ((char)('A' + (gid % 26))).ToString();
            advances[gid] = 1;
        }

        string cmap = Font(gids: [.. gids], unicode: unicode, advances: advances).ToUnicodeCMap();

        Assert.Equal(2, cmap.Split('\n').Count(static line => line == "100 beginbfchar"));
        Assert.Equal(1, cmap.Split('\n').Count(static line => line == "50 beginbfchar"));
        Assert.Equal(3, cmap.Split('\n').Count(static line => line == "endbfchar"));
    }

    [Fact]
    public void A_font_no_cluster_led_gets_a_CMap_with_no_bfchar_section_rather_than_none()
    {
        // FS-07 §4: every Type0 font gets a ToUnicode CMap. A face retained with gid 0 alone has
        // nothing to map, and says so as an empty program rather than as a missing object.
        string cmap = Font(gids: [0], unicode: new SortedDictionary<ushort, string>(), advances: new() { [0] = 1 }).ToUnicodeCMap();

        Assert.DoesNotContain("bfchar", cmap, StringComparison.Ordinal);
        Assert.Contains("begincmap", cmap, StringComparison.Ordinal);
        Assert.Contains("endcmap", cmap, StringComparison.Ordinal);
    }

    [Fact]
    public void A_glyph_outside_the_retained_set_is_refused_when_its_width_is_asked_for()
    {
        PdfEmbeddedFont font = Font();

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => font.Width(9999));

        Assert.Contains("9999", failure.Message, StringComparison.Ordinal);
        Assert.Contains("FS-06 §11.1", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("abcdef")]
    [InlineData("ABCDE")]
    [InlineData("ABCDEFG")]
    [InlineData("ABCDE1")]
    public void A_tag_that_is_not_six_capital_letters_is_refused(string tag)
    {
        ArgumentException failure = Assert.Throws<ArgumentException>(() => Font(tag: tag));

        Assert.Equal("subsetTag", failure.ParamName);
    }

    [Fact]
    public void A_zero_em_an_empty_subset_and_an_empty_retained_set_are_refused()
    {
        Assert.Equal("unitsPerEm", Assert.Throws<ArgumentOutOfRangeException>(() => Font(unitsPerEm: 0)).ParamName);
        Assert.Equal("subsetBytes", Assert.Throws<ArgumentException>(() => Font(bytes: [])).ParamName);
        Assert.Equal("usedGids", Assert.Throws<ArgumentException>(() => Font(gids: [], advances: new())).ParamName);
    }

    [Fact]
    public void A_retained_set_that_is_not_strictly_ascending_is_refused_not_sorted()
    {
        // FS-06 §11.5 hands the set over ascending; the CIDSet and /W are written in that order
        // without sorting (FS-00 §3 R4), so a set that arrived otherwise is a broken handoff.
        Assert.Equal(
            "usedGids",
            Assert.Throws<ArgumentException>(() => Font(gids: [0, 3, 2], advances: new() { [0] = 1, [2] = 1, [3] = 1 })).ParamName);
        Assert.Equal(
            "usedGids",
            Assert.Throws<ArgumentException>(() => Font(gids: [0, 2, 2], advances: new() { [0] = 1, [2] = 1 })).ParamName);
    }

    [Fact]
    public void A_retained_gid_without_an_advance_is_refused()
    {
        // FS-06 §11.6 makes the advance map total over the retained set; a hole is the one thing
        // that would send a viewer to /DW for a drawn glyph.
        ArgumentException failure = Assert.Throws<ArgumentException>(
            () => Font(gids: [0, 33], advances: new() { [0] = 1229 }));

        Assert.Equal("gidToAdvance", failure.ParamName);
        Assert.Contains("33", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_unicode_map_outside_the_retained_set_out_of_order_or_mapping_to_nothing_is_refused()
    {
        Assert.Equal(
            "gidToUnicode",
            Assert.Throws<ArgumentException>(() => Font(unicode: new SortedDictionary<ushort, string> { [9999] = "x" })).ParamName);

        var descending = new SortedDictionary<ushort, string>(Comparer<ushort>.Create(static (a, b) => b.CompareTo(a)))
        {
            [33] = "R",
            [2] = " ",
        };
        Assert.Equal(
            "gidToUnicode",
            Assert.Throws<ArgumentException>(() => Font(unicode: descending)).ParamName);

        Assert.Equal(
            "gidToUnicode",
            Assert.Throws<ArgumentException>(() => Font(unicode: new SortedDictionary<ushort, string> { [33] = string.Empty })).ParamName);
    }

    [Fact]
    public void Null_arguments_are_refused_by_name()
    {
        Assert.Equal("font", Assert.Throws<ArgumentNullException>(() => new PdfEmbeddedFont(null!, SubsetBytes, Tag, [0], Map(), Advances(), 2048, 2048,
                                                                                                                                                       SyntheticStyle.None)).ParamName);
        Assert.Equal("subsetTag", Assert.Throws<ArgumentNullException>(() => new PdfEmbeddedFont(Carlito, SubsetBytes, null!, [0], Map(), Advances(), 2048, 2048,
                                                                                                                                                                SyntheticStyle.None)).ParamName);
        Assert.Equal("usedGids", Assert.Throws<ArgumentNullException>(() => new PdfEmbeddedFont(Carlito, SubsetBytes, Tag, null!, Map(), Advances(), 2048, 2048,
                                                                                                                                                               SyntheticStyle.None)).ParamName);
        Assert.Equal("gidToUnicode", Assert.Throws<ArgumentNullException>(() => new PdfEmbeddedFont(Carlito, SubsetBytes, Tag, [0], null!, Advances(), 2048, 2048,
                                                                                                                                                                 SyntheticStyle.None)).ParamName);
        Assert.Equal("gidToAdvance", Assert.Throws<ArgumentNullException>(() => new PdfEmbeddedFont(Carlito, SubsetBytes, Tag, [0], Map(), null!, 2048, 2048,
                                                                                                                                                            SyntheticStyle.None)).ParamName);
    }

    [Fact]
    public void A_CFF_flavoured_subset_answers_false_rather_than_throwing()
    {
        // FS-07 OPEN-19, and the whole of why it is a `bool` and not an exception: FS-06 §1 admits
        // a user's own .otf through --fonts-dir, FS-06 §6 step 7 emits gid 0 in the run's OWN
        // resolved font rather than swapping to the last-resort one, and FS-06 §11 copies a `CFF `
        // table into the subset whole — so this is a supported input, and FS-00 §10 says the engine
        // never throws for content. The caller draws nothing and W7004 states the loss.
        PdfEmbeddedFont font = Font(bytes: SyntheticSubset.Cff());

        Assert.False(font.TryNotdefOutline(12.0, out IReadOnlyList<IrPathSeg>? outline));
        Assert.Null(outline);

        // And it stays an answer rather than becoming one: the read is cached, and a second call
        // must not start throwing what the first declined to.
        Assert.False(font.TryNotdefOutline(24.0, out _));
    }

    [Fact]
    public void A_malformed_subset_keeps_naming_its_own_defect_on_every_call()
    {
        // The other half of the same seam, and the opposite verdict. A subset carrying `glyf` with
        // no `loca` is not a face any subsetter writes — it is the corrupt handoff FS-00 §10
        // reserves an exception for (a bug, exit 5), so it throws rather than degrading to the
        // OPEN-19 fallback.
        //
        // Twice, because the caching is the thing under test: the read is memoised, and a flag set
        // BEFORE the read would cache a throwing face as "no glyf/loca" and answer every later call
        // with the CFF fallback — the wrong diagnosis of a real defect, and a silent one.
        PdfEmbeddedFont font = Font(bytes: SyntheticSubset.GlyfWithoutLoca());

        for (int call = 0; call < 2; call++)
        {
            InvalidOperationException thrown =
                Assert.Throws<InvalidOperationException>(() => font.TryNotdefOutline(12.0, out _));

            Assert.Contains("malformed rather than CFF-flavoured", thrown.Message, StringComparison.Ordinal);

            // The provenance sentence, which is what tells a reader whose bug this is — and which
            // must not claim FS-00 §10 authorises refusing content, because it does not.
            Assert.Contains("corrupt handoff or a wiring fault", thrown.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>A font over Carlito's space and R by default, with every argument overridable.</summary>
    private static PdfEmbeddedFont Font(
        IrFont? font = null,
        byte[]? bytes = null,
        string tag = Tag,
        ushort[]? gids = null,
        IReadOnlyDictionary<ushort, string>? unicode = null,
        Dictionary<ushort, ushort>? advances = null,
        ushort unitsPerEm = 2048,

        // Wider than every gid any case here retains, so a case about something else is never
        // refused by the CIDSet extent check instead.
        ushort glyphCount = 2048)
    {
        ushort[] retained = gids ?? [0, 2, 33];
        return new(
            font ?? Carlito,
            bytes ?? SubsetBytes,
            tag,
            retained,
            unicode ?? Map(retained),
            advances ?? Advances(),
            unitsPerEm,
            glyphCount,
                      SyntheticStyle.None);
    }

    /// <summary>
    /// Carlito's space and R, narrowed to the gids a case retains: a map naming a gid outside the
    /// retained set is a refusal in its own right, so the default must not smuggle one into a case
    /// about something else.
    /// </summary>
    private static SortedDictionary<ushort, string> Map(IReadOnlyCollection<ushort>? retained = null)
    {
        var map = new SortedDictionary<ushort, string> { [2] = " ", [33] = "R" };
        if (retained is not null)
        {
            foreach (ushort gid in map.Keys.Where(gid => !retained.Contains(gid)).ToArray())
            {
                map.Remove(gid);
            }
        }

        return map;
    }

    private static Dictionary<ushort, ushort> Advances() => new() { [0] = 1229, [2] = 463, [33] = 1139 };
}
