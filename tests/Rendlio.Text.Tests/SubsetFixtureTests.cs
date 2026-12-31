using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/subset-determinism</c> — FS-06 §11's contract over the workbook that pins
/// it: the subset's SHA-256 and the six-letter §11.5 tag as constants, so the win-x64 and linux-x64
/// runs assert against the same two values rather than each against itself.
/// </summary>
/// <remarks>
/// <para>
/// <b>What each pinned value is, and is not.</b> <see cref="PinnedTag"/> is an oracle: it was
/// computed from §11.5's prose with a throwaway hasher (the working is in the fixture's
/// <c>README.md</c>) and <c>Fs06SubsetContractTests</c> holds the same formula against the same
/// implementation over different operands. <see cref="PinnedSubsetSha256"/> is <b>not</b> an oracle
/// — nothing outside this repository knows what these bytes should be — it is a change detector and
/// a cross-OS comparator. What makes the bytes behind it right is the rest of this file and
/// <see cref="FontSubsetterTests"/>, which check the retained tables, the kept ids, the mapped code
/// points and the reload against readers and engines that did not write them. A diff in this digest
/// alone means "the subset moved"; whether it moved correctly is those assertions' answer.
/// </para>
/// <para>
/// <b>The cross-OS half is the linux-gate leg.</b> `tools/linux-gate/linux-gate.ps1 engine` runs
/// this same file on Ubuntu against these same constants. Two greens on two operating systems over
/// one pair of numbers is the win-x64 ↔ linux-x64 cross-compare FS-07 §8 asks for, and ADR-001's
/// swap criterion 3 is measured on it.
/// </para>
/// </remarks>
public sealed class SubsetFixtureTests
{
    /// <summary>
    /// The record of the FS-07 OPEN-1 spike, whose Addendum A measured ADR-001's criteria 2 and 3
    /// on this fixture's subset and copied the payload's identity into its §A.1 table.
    /// </summary>
    private const string Adr001 = "docs/adr/001-pdf-emitter-pdfsharp.md";

    /// <summary>
    /// A space standing between a digit and a three-digit group, as the addendum's prose writes
    /// <c>23 460</c> and no constant in this file does.
    /// </summary>
    private static readonly Regex DigitGroupSpace = new(@"(?<=[0-9]) (?=[0-9]{3}\b)");

    /// <summary>
    /// FS-06 §11.5's tag for the vendored Carlito Regular and this fixture's retained gid set.
    /// </summary>
    /// <remarks>
    /// Computed from the clause, not captured: SHA-256 of the 32 raw digest bytes
    /// <c>f6418f70…6595</c> concatenated with <c>00 00 00 02 00 43 07 D7</c> — gids 0, 2, 67 and
    /// 2007, two bytes big-endian each, ascending — reduced to six letters by
    /// <c>'A' + byte mod 26</c>. The fixture's <c>README.md</c> carries the full working.
    /// </remarks>
    private const string PinnedTag = "LWTDKV";

    /// <summary>
    /// SHA-256 of the subset bytes FS-06 §11 produces for this fixture's cell.
    /// </summary>
    /// <remarks>
    /// The determinism pin: identical across two emissions in one process, across two processes, and
    /// across win-x64 and linux-x64. Not an oracle — see this suite's own summary for what makes the
    /// bytes right.
    /// </remarks>
    private const string PinnedSubsetSha256 =
        "21a2eb36df3841987dd8dcf7ca1967790ec872faa76aa1b9e0b959656f013908";

    /// <summary>
    /// How many bytes those subset bytes are.
    /// </summary>
    /// <remarks>
    /// The fixture's <c>README.md</c> quotes this number, and until it was pinned here nothing held
    /// the two together — a digest that moved took the prose's byte count with it silently. It is
    /// the same kind of value as <see cref="PinnedSubsetSha256"/> and no more of an oracle: what it
    /// catches is a change nobody described.
    /// </remarks>
    private const int PinnedSubsetLength = 23_460;

    /// <summary>
    /// The retained gid set this fixture's cell produces: the space, the <c>fi</c> ligature and the
    /// precomposed <c>é</c>, plus the gid 0 FS-06 §11.1 always retains.
    /// </summary>
    private static readonly ushort[] RetainedGids =
        [CarlitoTables.Notdef, CarlitoTables.Space, CarlitoTables.FiLigature, CarlitoTables.SmallEAcute];

    [Fact]
    public void The_fixtures_cell_subsets_to_the_pinned_bytes_and_the_pinned_tag()
    {
        FontSubset subset = SubsetTheFixture();

        subset.SubsetBytes.Length.ShouldBe(
            PinnedSubsetLength,
            customMessage: "The subset's size moved, and the fixture's README quotes it.");

        Sha256(subset.SubsetBytes.ToArray()).ShouldBe(
            PinnedSubsetSha256,
            customMessage:
                "The subset bytes moved. If that was intended, the change has to say what moved and "
                + "why — this digest is what the linux-x64 leg compares against, so a value updated "
                + "without a reason is a determinism claim nobody checked.");

        subset.SubsetTag.ShouldBe(
            PinnedTag,
            customMessage:
                "The FS-06 §11.5 tag moved. §11.5 is the oracle and both its operands are pinned in "
                + "it, so this is a G1 determinism failure rather than a constant to refresh.");
    }

    [Fact]
    public void The_ADR001_addendum_names_the_payload_it_says_it_measured_FS07_OPEN1()
    {
        // ADR-001 Addendum A answers FS-07 OPEN-1 on this fixture's subset, and §A.1 says in as
        // many words why the reading means anything: "The payload is not a stand-in." Its
        // criterion-3 verdict — the subset bytes reach the PDF unchanged — is worth exactly what
        // that sentence is worth, and the sentence is backed by four values copied out of this
        // suite into a table. Nothing held them to the bytes. The README beside the fixture
        // documents a regeneration switch and a re-vendored face would do it too: either moves the
        // digest and the length, and the addendum would go on describing a payload the tree no
        // longer produces, reading exactly like one describing a payload it does. That is the
        // double entry `Fs06Open2ProbeEvidenceTests` keeps over the FS-06 OPEN-2 probe record, for
        // the same reason and against the same failure.
        //
        // Asserted against the subset THIS RUN PRODUCED rather than against the constants above.
        // Holding the addendum to a constant would let one edit refresh the pin and the record
        // together — which is the drift, not the guard against it.
        FontSubset subset = SubsetTheFixture();
        string payloadTable = Ungrouped(Section(Adr001, "### A.1 "));

        foreach ((string what, string value) in new[]
        {
            ("the subset's size", subset.SubsetBytes.Length.ToString(CultureInfo.InvariantCulture)),
            ("the subset's SHA-256", $"`{Sha256(subset.SubsetBytes.ToArray())}`"),
            ("the FS-06 §11.5 tag", $"`{subset.SubsetTag}`"),
            ("the retained gid set", string.Join(", ", subset.UsedGids)),
            ("the source face's maxp.numGlyphs", CarlitoTables.GlyphCount.ToString(CultureInfo.InvariantCulture)),
        })
        {
            payloadTable.ShouldContain(
                value,
                customMessage:
                    $"{Adr001} §A.1 no longer names {what} — {value} — of the subset it says it "
                    + "measured, so its criterion-2 and criterion-3 verdicts describe a payload "
                    + "this tree does not produce. Re-run the probe (§A.8) against the payload "
                    + "that exists, or say in the addendum what moved and why the reading stands.");
        }
    }

    [Fact]
    public void Two_emissions_of_the_fixture_are_byte_identical()
    {
        // The double-emission byte-compare FS-07 §8 makes a standing scoreboard metric, over the
        // fixture rather than a synthetic run.
        FontSubset first = SubsetTheFixture();
        FontSubset second = SubsetTheFixture();

        second.SubsetBytes.ToArray().ShouldBe(first.SubsetBytes.ToArray());
        second.SubsetTag.ShouldBe(first.SubsetTag);
        second.UsedGids.ShouldBe(first.UsedGids);
        second.GidToUnicode.ShouldBe(first.GidToUnicode);
    }

    [Fact]
    public void The_fixture_retains_gid_0_and_the_three_glyphs_its_cell_draws()
    {
        // FS-06 §11.1. The three gids were read out of Carlito's own cmap and GSUB rather than
        // captured from the shaper (CarlitoTables), so this holds the shaper to the font's tables.
        FontSubset subset = SubsetTheFixture();

        subset.UsedGids.ShouldBe(RetainedGids);
        subset.UsedGids[0].ShouldBe(CarlitoTables.Notdef);
    }

    [Fact]
    public void The_fixtures_unused_glyf_entries_are_empty_and_its_retained_ones_keep_their_ids()
    {
        // FS-06 §11.3: original gids survive and the entries nothing needs are empty. Glyph 3 is
        // Carlito's 'A' — a real outline in the source that this cell does not draw — so it is the
        // clean witness for the emptying half; the retained ones are checked against the source's
        // own bytes at the same ids.
        byte[] subset = SubsetTheFixture().SubsetBytes.ToArray();

        SubsetFaces.Loca(subset).Count.ShouldBe(CarlitoTables.GlyphCount + 1);
        SubsetFaces.Outline(subset, CarlitoTables.CapitalA).ShouldBeEmpty();
        SubsetFaces.Outline(subset, CarlitoTables.SmallF).ShouldBeEmpty();

        foreach (ushort gid in (ushort[])[CarlitoTables.Notdef, CarlitoTables.FiLigature, CarlitoTables.SmallEAcute])
        {
            SubsetFaces.ShouldRetainOutline(subset, CarlitoBytes, gid, "the cell draws it");
        }

        // The space is glyph 2, and its glyf entry is empty in the source font too — the one case
        // where a retained glyph and an emptied one look the same in the rebuilt table.
        SubsetFaces.Outline(CarlitoBytes, CarlitoTables.Space).ShouldBeEmpty();
        SubsetFaces.Outline(subset, CarlitoTables.Space).ShouldBeEmpty();
    }

    [Fact]
    public void The_fixtures_ligature_keeps_the_components_it_is_drawn_out_of()
    {
        // FS-06 §11.3's closure, on the glyph the fixture's text exists to reach: Carlito's fi
        // ligature is composite over three glyphs no shaped run names. Without the closure this
        // fixture's cell would embed a ligature that paints nothing, and every structural assertion
        // above would still pass.
        byte[] subset = SubsetTheFixture().SubsetBytes.ToArray();

        foreach (ushort component in CarlitoTables.FiLigatureComponents)
        {
            SubsetFaces.ShouldRetainOutline(
                subset,
                CarlitoBytes,
                component,
                "it is a component of the retained fi ligature");
        }
    }

    [Fact]
    public void The_fixtures_glyphs_arrive_unhinted_and_reference_no_table_the_subset_dropped()
    {
        // FS-06 §11.2's instruction rule on the fixture's own cell. Carlito hints every glyph this
        // subset retains, and the subset keeps no fpgm, prep or cvt  — so a program carried over
        // would CALL into definitions that are not in the file. What the embedded font draws is the
        // unhinted outline, which is what FS-07 §11's outline route already draws in PNG and what
        // FS-06's scope table puts hinting Out for.
        byte[] subset = SubsetTheFixture().SubsetBytes.ToArray();

        SubsetFaces.Tags(CarlitoBytes).ShouldContain("fpgm", "the premise: the source face is hinted");
        SubsetFaces.Tags(subset).ShouldNotContain("fpgm");
        SubsetFaces.Tags(subset).ShouldNotContain("prep");
        SubsetFaces.Tags(subset).ShouldNotContain("cvt ");

        foreach (ushort gid in CarlitoTables.HintingProgramBytes.Keys)
        {
            SubsetFaces.InstructionBytes(SubsetFaces.Outline(CarlitoBytes, gid)).ShouldBe(
                CarlitoTables.HintingProgramBytes[gid],
                $"glyph {gid} is hinted in the vendored face");
            SubsetFaces.InstructionBytes(SubsetFaces.Outline(subset, gid)).ShouldBe(
                0,
                $"glyph {gid} keeps its outline and loses its program");
        }
    }

    [Fact]
    public void The_fixtures_cmap_round_trips_the_retained_gids_original_code_points()
    {
        // FS-06 §11.4. The three code points are far apart — U+0020, U+00E9 and U+FB01 — so the
        // rebuilt format 4 subtable is three disjoint segments and a terminator, and the code points
        // the cell did not use are gone.
        byte[] subset = SubsetTheFixture().SubsetBytes.ToArray();

        SubsetFaces.Cmap(subset).Keys.ShouldBe(
            [4],
            "no retained mapping is above the BMP, so §11.2 adds no format 12 subtable");

        SubsetFaces.Cmap(subset)[4].ShouldBe(new Dictionary<int, ushort>
        {
            [' '] = CarlitoTables.Space,
            [CarlitoTables.SmallEAcuteCodePoint] = CarlitoTables.SmallEAcute,
            [CarlitoTables.FiLigatureCodePoint] = CarlitoTables.FiLigature,
        });
    }

    [Fact]
    public void The_fixtures_name_table_carries_ids_1_2_and_6_only_and_its_post_is_v3()
    {
        // FS-06 §11.2's two rebuilt-table rules on the real face: Carlito declares fifteen name
        // records, ids 0 through 14, all under platform 3 / encoding 1 / language 1033.
        byte[] subset = SubsetTheFixture().SubsetBytes.ToArray();

        SubsetFaces.Names(CarlitoBytes).Select(static record => record.NameId).ShouldBe(Enumerable.Range(0, 15));
        SubsetFaces.Names(subset).Select(static record => record.NameId).ShouldBe([1, 2, 6]);
        SubsetFaces.Names(subset).Single(static record => record.NameId == 1).Text
            .ShouldBe(ShapedRuns.BundledFamily);

        byte[] post = SubsetFaces.Table(subset, "post");
        post.Length.ShouldBe(32);
        System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(post).ShouldBe(0x0003_0000u);
    }

    [Fact]
    public void The_fixtures_handoff_maps_the_two_character_cluster_to_its_lead_glyph()
    {
        // FS-06 §11.6. e + U+0301 is one cluster of two characters and one glyph, so the whole string
        // rides on that glyph — which is what makes a PDF's ToUnicode extract what was typed rather than
        // the U+00E9 the retained cmap would give on its own. The two rules are complementary here, not
        // redundant.
        FontSubset subset = SubsetTheFixture();

        subset.GidToUnicode.ShouldBe(new Dictionary<ushort, string>
        {
            [CarlitoTables.Space] = " ",
            [CarlitoTables.FiLigature] = "\uFB01",
            [CarlitoTables.SmallEAcute] = "e\u0301",
        });
    }

    [Fact]
    public void The_fixtures_handoff_carries_an_advance_for_every_retained_gid_and_the_faces_em()
    {
        // FS-06 §11.6's fifth member on the fixture's own face (RE-765). Total where the unicode
        // map above is partial — gid 0 draws nothing and has no cluster string, and FS-07 §4 still
        // needs its width, because `.notdef` is a glyph a document can put on a page.
        FontSubset subset = SubsetTheFixture();

        subset.UnitsPerEm.ShouldBe((ushort)CarlitoTables.UnitsPerEm);
        subset.GidToAdvance.ShouldBe(new Dictionary<ushort, ushort>
        {
            [CarlitoTables.Notdef] = CarlitoTables.AdvanceNotdef,
            [CarlitoTables.Space] = CarlitoTables.AdvanceSpace,
            [CarlitoTables.FiLigature] = CarlitoTables.AdvanceFiLigature,
            [CarlitoTables.SmallEAcute] = CarlitoTables.AdvanceSmallEAcute,
        });
    }

    [Fact]
    public void The_fixture_resolves_through_the_bundled_set_and_reports_no_deviation()
    {
        // Every warning this fixture's suite could see would be §11's, because §1 answers the
        // request in silence and §6 finds a glyph for every character: the family it asks for is the
        // one FS-06 §2 bundles, and Carlito has a glyph for every cluster of the cell.
        using var run = new ShaperRun(TestOptions.Default);
        run.ShapeText(TextFixtures.SubsetText, TextFixtures.ShapedFamily);
        new FontSubsetter(run.Resolver, run.Builder).SubsetAll(run.Shaper.Usage, TestLocations.Cell);

        ResolvedFont resolved = run.Resolver.GetFace(0);
        resolved.Source.ShouldBe(FontSource.Bundled);
        resolved.UsedFamily.ShouldBe(TextFixtures.ShapedFamily);
        resolved.SubstitutionReason.ShouldBeNull();

        run.Report.Warnings.ShouldBeEmpty();
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
            (Features.F_TXT_Subset, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void The_fixture_ships_the_two_files_a_workbook_fixture_owes_and_no_golden()
    {
        // REG004's two files. There is deliberately no expected.* golden beside them: what this
        // fixture pins is a SHA-256 and six letters, both constants in this file, so a committed
        // subset would be a 23 KiB binary saying the same thing — and one that a regeneration switch
        // could quietly rewrite underneath the assertion that reads it.
        Directory.GetFiles(TextRepoPaths.Fixture(TextFixtures.SubsetDeterminism))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["README.md", "input.xlsx"]);
    }

    [Fact]
    public void The_fixtures_workbook_is_well_under_the_input_size_limit()
    {
        new FileInfo(TextRepoPaths.FixtureFile(TextFixtures.SubsetDeterminism, "input.xlsx"))
            .Length.ShouldBeLessThan(200 * 1024);
    }

    /// <summary>The vendored Carlito Regular's bytes — the face this fixture's workbook asks for.</summary>
    private static byte[] CarlitoBytes { get; } = BundledFonts.Faces
        .Single(static face =>
            face.Family == TextFixtures.ShapedFamily && !face.Bold && !face.Italic)
        .ReadBytes();

    /// <summary>
    /// Shapes the fixture's cell text and subsets the face it resolved to — one whole pass of
    /// FS-06 §1, §6 and §11, in the order a conversion runs them.
    /// </summary>
    /// <returns>The handoff FS-07 §1's <c>EmbedFont</c> takes.</returns>
    private static FontSubset SubsetTheFixture()
    {
        using var run = new ShaperRun(TestOptions.Default);
        run.ShapeText(TextFixtures.SubsetText, TextFixtures.ShapedFamily);

        // The shaper's own union (FS-06 §11.1, OPEN-18), not one assembled beside it: the fixture's
        // determinism claim is about the route a conversion takes, and a usage this file filled by
        // hand would produce the same tag while proving nothing about that route.
        return new FontSubsetter(run.Resolver, run.Builder)
            .SubsetAll(run.Shaper.Usage, TestLocations.Cell)
            .ShouldHaveSingleItem();
    }

    /// <summary>Lowercase-hex SHA-256, the spelling this repository pins digests in.</summary>
    /// <param name="bytes">The bytes to digest.</param>
    /// <returns>The digest.</returns>
    private static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>The text of a document from one heading to the next of the same level.</summary>
    /// <param name="document">The repo-relative path.</param>
    /// <param name="heading">The heading's opening, trailing space included.</param>
    /// <returns>The section's text.</returns>
    private static string Section(string document, string heading)
    {
        string text = TextRepoPaths.Doc(document);
        int start = text.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{document} has no heading '{heading.Trim()}'.");

        int end = text.IndexOf(
            '\n' + new string('#', heading.TakeWhile(static character => character == '#').Count()) + ' ',
            start + heading.Length,
            StringComparison.Ordinal);

        return end < 0 ? text[start..] : text[start..end];
    }

    /// <summary>
    /// The text with the space taken out of its digit groups, so a count written for a reader
    /// compares against the same count written for a machine.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text, ungrouped.</returns>
    private static string Ungrouped(string text) => DigitGroupSpace.Replace(text, string.Empty);
}
