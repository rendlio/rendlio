using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The evidence trail behind FS-01 §2.1.1 (SVG pictures) and ADR-020 — RE-1226's oracle run.
/// <para>
/// §2.1.1 is normative FS text whose entire justification is one document,
/// the unpublished oracle-probe record FS-01-svg-pictures, recording what licensed Excel drew for
/// sixteen SVG constructs. Unlike the OPEN-9 and OPEN-2 trails this is modelled on, the probe commits
/// <b>no fixture</b>: its inputs are authored by the driver on every run. So there are no committed
/// bytes to pin — and the pairing that has to hold instead is <b>driver ↔ record</b>. This class is
/// that double entry.
/// </para>
/// <para>Ten kinds of drift would each leave the FS citing evidence about something else:</para>
/// <list type="bullet">
/// <item>a probe cell edited in the driver without the record, so a recorded SHA-256 describes an
/// input that was never measured — the failure mode a committed fixture would have caught and that
/// nothing else here would;</item>
/// <item>a cell removed from the driver, so a row of the record can no longer be re-derived at
/// all;</item>
/// <item>§2.1.1's construct tables losing a grade, or the warning codes they name being dropped
/// from FS-01's own table;</item>
/// <item>ADR-020's licence argument going stale — a <c>Svg*</c> package appearing in the pins, or
/// MS-PL quietly joining the allow-list, either of which turns §B.1 from a decision into a
/// contradiction;</item>
/// <item>the rig's registration record moving underneath §1 of the write-up, which quotes its state
/// as the premise for deviating from FS-13 §2;</item>
/// <item>the record's stated package shape drifting from the cell list it was taken from — how a
/// sixteen-cell run came to be written up as fifteen parts, and repeated in the FS;</item>
/// <item>§2.1's SVG detection row and <see cref="MediaParts.Classify"/> parting company in either
/// direction: normative text for an arm nothing raises, or an arm that lands while the FS still
/// says nothing raises it;</item>
/// <item>§2.1.1's <c>stroke-miterlimit</c> grade inverting — it has to fire on the values that
/// deviate from the fixed limit FS-07 §4 writes, not on the one that matches it;</item>
/// <item>§2.1.1's <c>MsftOfcThm_*</c> grammar and the names it was written from parting company —
/// the rule spelled <c>_v2</c> on the wrong side of <c>_(Fill|Stroke)</c> while every name it was
/// written from spelled it last, with the grammar and the evidence pinned in separate assertions
/// that never met;</item>
/// <item>the two constants §2.1.1's arc rule borrows moving in the modules that own them — FS-05
/// §8's 90° magnitude and FS-08 §6.1 rule 6's coordinate quantum, which is what the `rendered`
/// grade on an approximation rests on.</item>
/// </list>
/// </summary>
public sealed class Fs01SvgProbeEvidenceTests
{
    // Unpublished maintainer records: this repository does not carry them, so a test that
    // reads one is skipped with this reason rather than left to fail on a missing file.
    private const string Unpublished =
        "Reads an unpublished maintainer record that this repository does not carry.";

    private const string ProbeRecord = "unpublished oracle-probe record FS-01-svg-pictures";

    private const string Driver = "tools/oracle-probe/fs01-svg-pictures.ps1";

    private const string Adr = "docs/adr/020-first-party-svg-subset-translator.md";

    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";

    private const string Fs05 = "docs/FS/FS-05-charts.md";

    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    private const string Fs08 = "docs/FS/FS-08-layout-ir.md";

    private const string Fs12 = "docs/FS/FS-12-security-hostile-files.md";

    private const string Runbook = "docs/ops/oracle-rig.md";

    private const string Policy = "spec/dependency-policy.json";

    private const string Pins = "Directory.Packages.props";

    /// <summary>
    /// <see cref="Runbook"/>'s status line, which the record's §1 rests on: the deviations §1 lists
    /// are permitted <em>because</em> the rig is not qualified, so a qualified rig would make that
    /// section's reasoning history rather than fact.
    /// </summary>
    private const string NotQualified = "**Status: registered 2026-11-27, not qualified.**";

    /// <summary>The Excel build every reading in the record is stated as observed at.</summary>
    private const string Build = "16.0";

    /// <summary>
    /// One probe cell as the driver declares it: the id it writes its <c>.svg</c> under, and the
    /// here-string body that becomes those bytes.
    /// </summary>
    /// <param name="Id">The cell id — also the worksheet name, and so the page attribution.</param>
    /// <param name="Svg">The SVG document text, exactly as the driver writes it.</param>
    private sealed record ProbeCell(string Id, string Svg);

    /// <summary>One row of the record's §5 verdict grid — what Excel's exporter drew for a cell.</summary>
    /// <param name="Page">The PDF page the cell was drawn on, which is also its grid position.</param>
    /// <param name="Id">The cell id, as §4 spells it.</param>
    /// <param name="Images">Image XObjects inside the frame — 0 is what "no raster" means.</param>
    /// <param name="Verdict">The verdict cell, e.g. <c>**VECTOR** (text)</c>.</param>
    private sealed record VerdictEntry(int Page, string Id, int Images, string Verdict);

    /// <summary>
    /// The driver's cell list: <c>Id    = '…'</c> followed by the <c>Svg   = @' … '@</c> here-string
    /// that belongs to it.
    /// </summary>
    /// <remarks>
    /// A PowerShell here-string's body is the lines between its two delimiters and carries no
    /// trailing newline, which is why the pattern anchors on <c>\n'@</c> rather than consuming it.
    /// The driver normalises CRLF to LF before writing, and the repository's format gate keeps the
    /// script LF-only, so the bytes this reconstructs are the bytes it wrote.
    /// </remarks>
    private static readonly Regex CellDeclaration = new(
        @"Id    = '(?<id>[^']+)'.*?Svg   = @'\n(?<svg>.*?)\n'@",
        RegexOptions.Singleline);

    /// <summary>The record's §4 digest table: <c>| 1 | `01-…` | 460 | `29a9…` |</c>.</summary>
    private static readonly Regex DigestRow = new(
        @"^\|\s*\d+\s*\|\s*`(?<id>[^`]+)`\s*\|\s*(?<bytes>[\d ]+?)\s*\|\s*`(?<sha>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    /// <summary>
    /// The record's §5 verdict grid: <c>| 1 | `01-…` | 4 | 4 | 0 | 0 | **VECTOR** |</c>.
    /// </summary>
    /// <remarks>
    /// The counting columns are optionally bold because the record emphasises the readings that
    /// surprised it — <c>| 2 | **3** |</c> on page 8, the sub-path count that does not equal the
    /// path count — and a grid reader that could not see through the asterisks would silently drop
    /// exactly the rows the write-up argues from. §4's rows cannot match this: their fourth column
    /// is a digest, not a count.
    /// </remarks>
    private static readonly Regex VerdictRow = new(
        @"^\|\s*(?<page>\d+)\s*\|\s*`(?<id>[^`]+)`\s*\|\s*\*{0,2}\d+\*{0,2}\s*\|\s*\*{0,2}\d+\*{0,2}"
            + @"\s*\|\s*\*{0,2}(?<img>\d+)\*{0,2}\s*\|\s*\*{0,2}\d+\*{0,2}\s*\|\s*(?<verdict>[^|]+?)\s*\|",
        RegexOptions.Multiline);

    /// <summary>
    /// The double entry. Every cell the driver declares has a row in the record, every row has a
    /// cell, and each row's byte count and digest are the ones that cell actually produces.
    /// </summary>
    /// <remarks>
    /// This is the whole of the trail. A fixture-backed probe pins committed bytes and lets the
    /// record vouch for them; this probe authors its inputs, so the only thing that can go stale is
    /// the agreement between the script and the document, and the only way to check it is to
    /// recompute.
    /// </remarks>
    [Fact(Skip = Unpublished)]
    public void Every_probe_cell_is_the_one_the_record_measured_FS01_2_1_1()
    {
        ProbeCell[] cells = Cells();
        cells.Length.ShouldBe(16, "the record's §4 table and §5 grid are both sixteen rows");

        Dictionary<string, (int Bytes, string Sha)> recorded = DigestRow
            .Matches(Doc(ProbeRecord))
            .ToDictionary(
                match => match.Groups["id"].Value,
                match => (
                    int.Parse(match.Groups["bytes"].Value.Replace(" ", string.Empty, StringComparison.Ordinal),
                        Culture),
                    match.Groups["sha"].Value),
                StringComparer.Ordinal);

        recorded.Count.ShouldBe(
            cells.Length,
            $"{ProbeRecord} §4 must carry exactly one digest row per cell of {Driver}");

        foreach (ProbeCell cell in cells)
        {
            recorded.ShouldContainKey(
                cell.Id,
                $"{Driver} declares cell '{cell.Id}' and {ProbeRecord} §4 has no row for it — "
                + "a cell that is not in the digest table was never measured.");

            byte[] bytes = new UTF8Encoding(false).GetBytes(cell.Svg);
            // `ToHexStringLower` is net9.0+ and this assembly still targets net8.0 as well.
            string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

            (int recordedBytes, string recordedSha) = recorded[cell.Id];
            recordedBytes.ShouldBe(
                bytes.Length,
                $"{ProbeRecord} §4 records {recordedBytes} bytes for '{cell.Id}'; {Driver} now "
                + $"produces {bytes.Length}. Re-run the probe and update the record.");
            recordedSha.ShouldBe(
                sha,
                $"{ProbeRecord} §4's digest for '{cell.Id}' describes bytes {Driver} no longer "
                + "writes. The readings in §5 were taken from the old input; re-run the probe.");
        }
    }

    /// <summary>
    /// §5's verdict grid measures every cell §4 digests, in the same order — and the three counts
    /// the paragraph under it states are counted from that grid rather than stated beside it.
    /// </summary>
    /// <remarks>
    /// <para>§4 is pinned above and §5 was not, and §5 is the half everything rests on: FS-01
    /// §2.1.1's construct table is derived from these sixteen readings, and the sentence
    /// "<c>**Fourteen** of sixteen pages carry the construct as drawn geometry</c>" IS the operator
    /// premise this probe was run to test. Nothing counted it. A later correction to one verdict
    /// cell — the sort of edit a re-run or a review round makes — would leave the headline
    /// asserting what the grid no longer shows, which is the exact failure the §5.3 package-shape
    /// cardinal had before the test below caught it.</para>
    /// <para>Both halves are derived: the row set from <see cref="Cells"/>, the cardinals from the
    /// rows. So neither the grid nor the sentence can be edited alone, and the pairing is the same
    /// double entry §4 gets — with the difference that these readings cannot be recomputed, only
    /// re-measured, which is why agreement between the grid and the prose above it is all there is
    /// to hold.</para>
    /// </remarks>
    [Fact(Skip = Unpublished)]
    public void The_verdict_grid_measures_every_cell_and_states_its_own_counts_FS01_2_1_1()
    {
        VerdictEntry[] grid = VerdictGrid();
        ProbeCell[] cells = Cells();

        grid.Select(static row => row.Id).ShouldBe(
            cells.Select(static cell => cell.Id),
            $"{ProbeRecord} §5's grid is one row per cell of {Driver}, in the driver's own order — "
            + "§4's `#` column is §5's `page` column, which is the convention §4 states where the "
            + "grid is introduced. A cell with no row was never measured, and a row with no cell "
            + "describes an input nothing authors.");

        foreach ((VerdictEntry row, int index) in grid.Select(static (row, index) => (row, index)))
        {
            row.Page.ShouldBe(
                index + 1,
                $"{ProbeRecord} §5 numbers pages by position and '{row.Id}' sits at position "
                + (index + 1).ToString(Culture) + ".");
        }

        // Counted from the grid above, never from the sentence being checked.
        int drawn = grid.Count(static row => Drew(row.Verdict));
        int vectorOnly = grid.Count(static row =>
            row.Verdict.Contains("VECTOR", StringComparison.Ordinal));
        int withoutImage = grid.Count(static row => row.Images == 0);

        // A grid every row of which drew, or none of which did, would make the three sentences
        // below vacuous rather than false — so the mix the record argues from is asserted first.
        drawn.ShouldBeInRange(
            1,
            grid.Length - 1,
            $"{ProbeRecord} §5's paragraph contrasts the pages that drew geometry with the ones "
            + "that did not; if every row now falls on one side the paragraph needs rewriting, not "
            + "renumbering.");

        string record = Whitespace.Replace(Doc(ProbeRecord), " ");

        record.ShouldContain(
            $"**{Capitalised(Spelled(drawn))}** of {Spelled(grid.Length)} pages carry the construct "
                + "as drawn geometry",
            Case.Sensitive,
            $"{ProbeRecord} §5's grid has {drawn} of {grid.Length} rows whose verdict is VECTOR or "
            + "MIXED. That sentence is the operator premise ADR-020 and FS-01 §2.1.1 were written "
            + "on, so it states the grid's count or it states nothing.");

        record.ShouldContain(
            $"({Spelled(vectorOnly)} VECTOR and the MIXED one)",
            Case.Sensitive,
            $"the parenthesis splits the {drawn} into its two kinds, and the grid now has "
            + $"{vectorOnly} VECTOR rows.");

        record.ShouldContain(
            $"**{Spelled(withoutImage)}** of {Spelled(grid.Length)} pages carry no image XObject at "
                + "all",
            Case.Sensitive,
            $"{ProbeRecord} §5 counts the same grid a second way — {withoutImage} of {grid.Length} "
            + "rows have an empty `img` column — and §5.1 takes each of the other "
            + (grid.Length - withoutImage).ToString(Culture) + " in turn.");
    }

    /// <summary>
    /// The package shape the record states is the one the driver's own cell list produces: one
    /// picture per cell, one SVG part per picture, and one PNG blip per picture except where two
    /// cells rasterise identically and Office stores the blip once.
    /// </summary>
    /// <remarks>
    /// <para>This is the drift that got past review once already. §5.3 gave "15 SVG parts and 14
    /// PNGs" for a sixteen-cell run and FS-01 §2.1.1 repeated the count, because the numbers were
    /// taken before cells 14–16 were added — a stale cardinal in normative text, with nothing
    /// reading it.</para>
    /// <para>Derived from <see cref="Cells"/> rather than restated, so adding or removing a cell
    /// moves the expectation and the record has to move with it. The shared-blip count is the one
    /// thing that cannot be derived — it is Office's de-duplication, measured — so it is named here
    /// as the single constant it is.</para>
    /// </remarks>
    [Fact(Skip = Unpublished)]
    public void The_record_states_the_package_shape_the_driver_produces_FS01_2_1_1()
    {
        const int SharedBlips = 1; // 12a and 12b rasterise identically: one part, two pictures.

        int pictures = Cells().Length;

        // Whitespace-flattened, because both sentences wrap in the source and a phrase broken over
        // two lines is exactly what a literal search fails to find.
        string record = Whitespace.Replace(Doc(ProbeRecord), " ");

        record.ShouldContain(
            $"**{pictures} SVG parts and {pictures - SharedBlips} PNGs**",
            Case.Sensitive,
            $"{Driver} declares {pictures} cells and inserts one picture per cell, so the package it "
            + $"saves holds {pictures} SVG parts and {pictures - SharedBlips} PNG blips — 12a and 12b "
            + $"share one. {ProbeRecord} §5.3 states a different shape, so either a cell was added "
            + "without re-reading the package or the record was written from an earlier run.");

        record.ShouldContain(
            $"Every one of the {Spelled(pictures)} stored parts",
            Case.Sensitive,
            $"{ProbeRecord} §5.3 opens on the stored-part count, which is one per cell of {Driver} "
            + "and has to agree with the shape stated below it.");
    }

    /// <summary>
    /// The three cells added mid-run are still there. They are not decoration: cells 15 and 16 are
    /// the ones that turned <c>MsftOfcThm_*</c> from an anomaly on page 1 into §2.1.1's normative
    /// theme-hook rule, and cell 14 is the control that separates "Excel ignores
    /// <c>&lt;style&gt;</c>" from "Excel substitutes for this class name".
    /// </summary>
    /// <remarks>
    /// Cells are numbered by grid <b>position</b> here and in the record — §4's <c>#</c> column,
    /// which is also §5's <c>page</c> column and the convention §4 states where the grid is
    /// introduced. The ids do not line up with it: three cells were added mid-run, so the ids
    /// beginning <c>13-</c>, <c>14-</c> and <c>15-</c> sit at positions 14, 15 and 16, and a
    /// remark that said "cell 13" meaning <c>13-style-plain-selectors</c> sent a reader to
    /// <c>12b-preserve-slice</c> instead.
    /// </remarks>
    [Fact]
    public void The_theme_hook_rule_keeps_its_control_and_its_two_probes_FS01_2_1_1()
    {
        string[] ids = [.. Cells().Select(cell => cell.Id)];

        ids.ShouldContain("13-style-plain-selectors");
        ids.ShouldContain("14-msft-theme-class");
        ids.ShouldContain("15-msft-theme-grammar");

        string control = Cells().Single(cell => cell.Id == "13-style-plain-selectors").Svg;
        control.ShouldNotContain(
            "MsftOfcThm",
            Case.Sensitive,
            "cell 14 is the control: its selectors must be ordinary ones, or it cannot tell a "
            + "theme substitution apart from a <style> block being ignored.");

        string substitution = Cells().Single(cell => cell.Id == "14-msft-theme-class").Svg;
        substitution.ShouldContain(
            "MsftOfcThm_Accent1_Fill",
            Case.Sensitive,
            "cell 15 must declare the same class name cell 1 does, or the two readings do not pair.");
        substitution.ShouldContain(
            "#FF0000",
            Case.Sensitive,
            "cell 15's declared colours have to be ones the theme cannot contain — that is the "
            + "whole argument that the declared value is ignored rather than coincidentally equal.");

        string grammar = Cells().Single(cell => cell.Id == "15-msft-theme-grammar").Svg;
        foreach (string segment in (string[])["_lumMod_60_lumOff_40_", "_lumMod_75_", "_Fill_v2", "Nonesuch"])
        {
            grammar.ShouldContain(
                segment,
                Case.Sensitive,
                $"cell 16 measured '{segment}' and FS-01 §2.1.1's grammar rule cites that reading.");
        }
    }

    /// <summary>
    /// FS-01 §2.1.1's <c>MsftOfcThm_*</c> grammar, <b>executed</b> against every hook name this
    /// branch measured — the ones the driver's cell 16 authored, and the nine the census declares
    /// in the record — and against the names the rule legislates for without measuring.
    /// </summary>
    /// <remarks>
    /// <para>The grammar and the evidence for it were pinned in two assertions that never met, and
    /// they drifted: the rule put <c>_v2</c> before <c>_(Fill|Stroke)</c> while every name it was
    /// written from puts it last. Both assertions passed, because neither read the other.</para>
    /// <para>This one reads the sentence's own regex out of the FS, fills in its placeholders and
    /// runs it. A rule that stops matching what was measured fails here rather than reaching the
    /// translator — where an unrecognised hook is not an error but a wrong colour, the file's
    /// declared value instead of the workbook's theme, which is the outcome the whole subsection
    /// exists to prevent.</para>
    /// <para>The measured names cannot catch every way that outcome arrives, which is why the third
    /// population is synthesised. A grammar narrower than the rule's own fall-through is silent in
    /// exactly the same way and by construction invisible to both bands above: every name either of
    /// them holds matches whatever the grammar says, because the grammar was written from them.
    /// </para>
    /// </remarks>
    [Fact(Skip = Unpublished)]
    public void The_theme_hook_grammar_matches_every_name_it_was_written_from_FS01_2_1_1()
    {
        Regex grammar = ThemeHookGrammar();

        // Cell 16 authored the grammar readings; the record's §3.3 table is what the census
        // declares. Both sides, so neither the authored evidence nor the real-world spelling can
        // move under the rule on its own.
        string[] authored = [.. HookNames(Cells().Single(cell => cell.Id == "15-msft-theme-grammar").Svg)];
        string[] recorded = [.. QuotedHookNames(Doc(ProbeRecord))];

        authored.Length.ShouldBeGreaterThanOrEqualTo(
            11,
            $"{Driver}'s cell 16 is the eleven-band grammar picture; finding fewer hook names in it "
            + "means this assertion is reading the wrong thing and is no longer checking anything.");
        recorded.ShouldContain(
            "MsftOfcThm_Accent1_Fill_v2",
            $"{ProbeRecord} is where the `_v2` spelling is measured — §3.3's census table and "
            + "§5.4's grid both carry it. Not finding it means the names are no longer being read "
            + "out of the record and the grammar below is being checked against nothing.");

        foreach (string name in authored.Concat(recorded).Distinct(StringComparer.Ordinal))
        {
            grammar.IsMatch(name).ShouldBeTrue(
                $"FS-01 §2.1.1's theme-hook grammar does not match '{name}', which is a name this "
                + $"branch measured. A translator reading the rule as written would not treat it as "
                + "a hook at all and would paint the colour the file declares — the exact failure "
                + "§2.1.1 says must not happen.");
        }

        // And the ordering from the other side: `_v2` was measured as a trailing suffix in every
        // one of the population's nine names and as an infix in none, so a grammar admitting the
        // infix claims something no reading supports.
        grammar.IsMatch("MsftOfcThm_Accent1_v2_Fill").ShouldBeFalse(
            "FS-01 §2.1.1's grammar admits `_v2` before the `_Fill`/`_Stroke` segment. No measured "
            + "name spells it there — the census has it last in seven of nine distinct names and "
            + "never as an infix — so the rule would be describing a name shape nothing observed.");

        // And the third population: the names the rule legislates for but nothing measured. Neither
        // side above can hold this one — cell 16 authors no such band and the census carries none —
        // so the only name that puts the two sentences in the same room is one built here.
        string[] unresolved = [.. UnresolvedTransformSegments()];

        unresolved.ShouldNotBeEmpty(
            $"{Fs01} §2.1.1's second fall-through is where the unmeasured transform segments are "
            + "legislated for, and their names are read out of it rather than listed here. Finding "
            + "none means either that sentence moved — follow it — or OPEN-40 closed and took the "
            + "fall-through with it, in which case retire this block alongside the row.");
        unresolved.ShouldNotContain(
            "lumMod",
            $"{Fs01} §2.1.1 resolves `lumMod`, so reading it out of the sentence that lists what "
            + "the rule does *not* resolve means the sentence is being parsed wrong.");

        foreach (string segment in unresolved)
        {
            string name = $"MsftOfcThm_Accent1_{segment}_50_Fill";

            grammar.IsMatch(name).ShouldBeTrue(
                $"FS-01 §2.1.1's grammar does not match '{name}', so by the rule's own opening "
                + $"sentence that name is not a theme hook at all — yet the same subsection "
                + $"legislates for a `{segment}` segment, promising W4105 and `approximated`. A "
                + "translator reading the two together never reaches the second: the name takes the "
                + "ordinary-class row instead and is painted the colour its file declares, with "
                + "nothing in the report. That is the silent deviation FS-09 §3 forbids, arrived at "
                + "by grammar rather than by decision.");
        }
    }

    /// <summary>
    /// FS-01 §2.1.1's arc rule is stated, and the two constants it leans on are still the ones the
    /// modules that own them write.
    /// </summary>
    /// <remarks>
    /// SVG 1.1 F.6.5 stops at the centre parameterisation, so a citation to it does not supply a
    /// cubic; the split and the control-point magnitude are §2.1.1's own, and the `rendered` grade
    /// rests on the residual being under FS-08 §6.1 rule 6's coordinate quantum. Both numbers
    /// belong to other modules — the 90° magnitude to FS-05 §8's marker circle, the quantum to
    /// FS-08 — so both are read there rather than restated here, the same way the miter grade above
    /// reads FS-07's own limit.
    /// </remarks>
    [Fact]
    public void The_arc_rule_supplies_the_cubics_F_6_5_does_not_FS01_2_1_1()
    {
        string fs01 = Whitespace.Replace(Doc(Fs01), " ");

        fs01.ShouldContain("**The arc rule (normative).**", Case.Sensitive);
        fs01.ShouldContain(
            "F.6.5 does not produce cubics",
            Case.Sensitive,
            "the row grades arc conversion `rendered`, so the FS has to say where the cubics come "
            + "from — F.6.5 yields a centre, two radii and two angles and stops.");
        fs01.ShouldContain("`k = (4/3)·tan(θseg/4)`", Case.Sensitive);

        Doc(Fs05).ShouldContain(
            "k=0.5523",
            Case.Sensitive,
            $"{Fs01} §2.1.1 cites FS-05 §8's marker constant as the 90° value of its own k family; "
            + "the citation is only true while FS-05 still writes that number.");
        fs01.ShouldContain("the constant **FS-05 §8** already writes", Case.Sensitive);

        Doc(Fs08).ShouldContain(
            "rounded to **1e-4 pt**",
            Case.Sensitive,
            $"{Fs01} §2.1.1 grades arc conversion `rendered` because the residual is under FS-08 "
            + "§6.1 rule 6's quantum. Move the quantum and the grade has to be re-argued.");
        fs01.ShouldContain("FS-08 §6.1 rule 6's coordinate quantum", Case.Sensitive);
    }

    /// <summary>
    /// FS-01 §2.1.1 exists, is reachable from the two modules FS-00 §15 rule 3 sends a reader
    /// through, and carries the three grade tables its rule is made of.
    /// </summary>
    [Fact]
    public void The_SVG_subsection_is_normative_and_cross_referenced_FS01_2_1_1()
    {
        string fs01 = Doc(Fs01);
        fs01.ShouldContain("#### 2.1.1 SVG pictures", Case.Sensitive);
        fs01.ShouldContain("##### Constructs carried exactly — status `rendered`", Case.Sensitive);
        fs01.ShouldContain(
            "##### Constructs approximated in place — status `approximated`, the picture stays vector",
            Case.Sensitive);
        fs01.ShouldContain(
            "##### Constructs not carried — the whole picture falls back to the PNG blip",
            Case.Sensitive);

        // Three tables enumerate; without a default they are a list, not a rule, and a construct
        // none of them names would be left to the translator to invent a grade for.
        fs01.ShouldContain(
            "**A construct in none of the three tables (normative).**",
            Case.Sensitive,
            $"{Fs01} §2.1.1's tables are a subset of SVG and §2.1's arm classifies any "
            + "image/svg+xml part, so the subsection has to say what happens to a construct it does "
            + "not name — CONTRIBUTING.md's second hard rule forbids the translator inferring one.");

        // The id, the two codes, and the record itself.
        fs01.ShouldContain("F-IMG-svg", Case.Sensitive);
        fs01.ShouldContain("| W4104 | warn |", Case.Sensitive);
        fs01.ShouldContain("| W4105 | info |", Case.Sensitive);
        fs01.ShouldContain(ProbeRecord, Case.Sensitive);

        foreach (string neighbour in (string[])["docs/FS/FS-03-layout-print.md", "docs/FS/FS-07-pdf-png-output.md"])
        {
            Doc(neighbour).ShouldContain(
                "§2.1.1",
                Case.Sensitive,
                $"FS-00 §15 rule 3: {neighbour} is where a reader arrives asking what is drawn in a "
                + "drawing frame, and it has to point at the subsection that answers for an SVG.");
        }
    }

    /// <summary>
    /// §2.1's SVG detection row and <see cref="MediaParts.Classify"/> say the same thing about an
    /// SVG part: it has an arm of its own, the graph stage leaves it to the picture that embeds it,
    /// and the per-part W4104 is for a part no anchored picture embeds.
    /// </summary>
    /// <remarks>
    /// RE-1226 wrote the row and, deliberately, no engine code; this test was its interlock, failing
    /// the moment the arm landed so the FS text had to move with it. RE-1254 landed the arm, the
    /// reader and the translator call, and the interlock is now a pin from the other side: the FS
    /// may not drift back to describing an arm nothing raises, nor stop saying who reports what.
    /// </remarks>
    [Fact]
    public void The_FS_says_what_the_engine_does_with_an_SVG_part_FS01_2_1()
    {
        MediaParts.Classify("image/svg+xml", "xl/media/logo.svg").ShouldBe((MediaFormat.Svg, MediaParts.SvgCodec));
        string fs01 = Whitespace.Replace(Doc(Fs01), " ");

        fs01.ShouldNotContain(
            "raised by nothing yet",
            Case.Sensitive,
            "the SVG detection arm has landed, so FS-01 §2.1 may not read as though nothing raised it.");
        fs01.ShouldContain(
            "**The SVG row is §2.1.1's since RE-1254, and what this stage still says is about the parts §2.1.1 cannot reach.**",
            Case.Sensitive,
            "FS-01 §2.1's paragraph after the detection table is where a reader learns that the graph "
            + "stage is silent about an SVG part and why; MediaParts.Report's Svg arm is that silence.");
        fs01.ShouldContain(
            "no anchored picture embeds",
            Case.Sensitive,
            "the per-part W4104 the images module raises is narrowed to the parts layer 7's picture arm "
            + "cannot reach, and the table has to say so or a reader expects one per SVG part.");
    }

    /// <summary>
    /// §2.1.1's <c>stroke-miterlimit</c> grade fires on the side of the threshold that actually
    /// deviates: the emitter writes a fixed limit of 10, so 10 is the value that renders exactly.
    /// </summary>
    /// <remarks>
    /// The row was written against SVG's initial value of 4, which inverted it — a file declaring
    /// the PDF default would have been reported as approximated while the common case deviated in
    /// silence, which is the one thing FS-09 §3 does not allow. The threshold belongs to FS-07 §4's
    /// stroke row, so both ends are read here rather than the number being restated.
    /// </remarks>
    [Fact]
    public void The_miter_limit_grade_fires_on_the_value_that_deviates_FS01_2_1_1()
    {
        Doc(Fs07).ShouldContain(
            "10 M",
            Case.Sensitive,
            $"{Fs07} §4 is where the emitter's fixed miter limit is stated; §2.1.1's grade is only "
            + "right while that value is 10.");

        string fs01 = Whitespace.Replace(Doc(Fs01), " ");
        fs01.ShouldContain("| `stroke-miterlimit` other than `10` |", Case.Sensitive);
        fs01.ShouldNotContain(
            "| `stroke-miterlimit` other than `4` |",
            Case.Sensitive,
            "4 is SVG's initial value and what Office writes — the case that deviates from the "
            + "emitter's fixed 10, not the case that matches it.");
    }

    /// <summary>
    /// ADR-020's licence argument, executed. §B.1 rejects <c>Svg.Skia</c> because the document model
    /// under it is MS-PL; that decision is only sound while MS-PL is still outside the allow-list
    /// and no <c>Svg*</c> package has been pinned in the meantime.
    /// </summary>
    /// <remarks>
    /// Deliberately over the <b>pins</b> rather than over a restore: <c>tools/licence-gate</c>
    /// already re-reads restored nuspecs, and a pin is the last point at which the package can still
    /// be refused (<c>Directory.Packages.props</c>'s own header). The two files this reads are both
    /// committed, so this assertion means the same thing on a machine with no network.
    /// </remarks>
    [Fact]
    public void The_ADR_020_licence_argument_still_holds_FS00_5()
    {
        string policy = Doc(Policy);
        policy.ShouldNotContain(
            "\"MS-PL\"",
            Case.Sensitive,
            $"{Adr} §B.1 rejects Svg.Skia because Svg.Custom is MS-PL and MS-PL is not an allowed "
            + "licence. Adding it needs its own argued ADR — see §B.1's note on MS-PL §3(D) — and "
            + "that ADR has to say what becomes of this decision.");

        string pins = Doc(Pins);
        foreach (string package in (string[])["Svg.Skia", "Svg.Model", "Svg.Custom", "ShimSkiaSharp", "SharpVectors"])
        {
            pins.ShouldNotContain(
                $"Include=\"{package}\"",
                Case.Sensitive,
                $"{Adr} decided FS-01 §2.1.1's translator is first-party and pins no SVG package. "
                + $"'{package}' is pinned, so either the ADR is stale or the pin is unrecorded.");
        }

        // The ADR names what it rejected and why; a version-less survey is not one a reader can check.
        string adr = Doc(Adr);
        adr.ShouldContain("MS-PL", Case.Sensitive);
        adr.ShouldContain("BSD-3-Clause", Case.Sensitive);
        adr.ShouldContain(ProbeRecord, Case.Sensitive);
    }

    /// <summary>
    /// FS-12 §14.1 carries <c>fuzz-svg</c> as <c>live</c> — RE-1238 landed the translator, its
    /// entry point and its seeds together — and the FS's own prose about how many M1 targets there
    /// are moved with it.
    /// </summary>
    /// <remarks>
    /// The matrix invariant itself — that the nightly's <c>target:</c> list equals this column — is
    /// <c>Rendlio.Fuzz.Tests</c>'s and is not restated here. What this holds is the pairing FS-12
    /// §14.1 makes between the row and the prose around it, which nothing else reads: the sentence
    /// counting the rows, and the paragraph that explains this row's own state.
    /// </remarks>
    [Fact]
    public void The_SVG_translator_is_a_live_fuzz_target_FS12_14()
    {
        string fs12 = Doc(Fs12);
        fs12.ShouldContain("| fuzz-svg | `SvgTranslate` | live |", Case.Sensitive);

        // The sentence counts the table it sits above, so the count comes from the table. Spelling
        // it as a literal here would make an assembly with nothing to do with fuzzing the first
        // thing to redden when a target lands, with a message that did not say why.
        int m1Targets = Regex.Count(
            fs12,
            @"^\|\s*fuzz-\S+\s*\|\s*`[^`]+`\s*\|\s*(?:live|pending)\s*\|",
            RegexOptions.Multiline);

        m1Targets.ShouldBeGreaterThan(
            0,
            $"{Fs12} §14.1's target table no longer parses row by row, so the sentence counting "
            + "those rows is being checked against nothing.");
        fs12.ShouldContain(
            $"the {Spelled(m1Targets)} M1 targets below, no more and no fewer",
            Case.Sensitive,
            $"{Fs12} §14.1 counts its own table in prose, and the table now carries {m1Targets} "
            + "rows whose State is not `M1S`.");
        // The paragraph beside the table explains the row's state in prose, and the flip to `live`
        // is exactly the edit that can be made in one place and not the other: a table row is one
        // word, and the paragraph arguing why the row was pending is a dozen lines further down.
        // The old reading here — a sentence claiming no M1 row was pending while fuzz-svg was — is
        // spent now the row is live, and this is the same pairing from the side that can still go
        // stale.
        fs12.ShouldContain(
            "the state is now `live`",
            Case.Sensitive,
            $"{Fs12} §14.1's table carries `fuzz-svg` as live; the paragraph explaining that row's "
            + "state has to say so too, or the row and the prose disagree.");
    }

    /// <summary>
    /// The record's §1 quotes the rig's state as the reason it may deviate from FS-13 §2. A rig that
    /// has since been qualified would make §1 describe a world that no longer exists — and, worse,
    /// would mean these readings could have been taken on the pinned build and were not.
    /// </summary>
    [Fact(Skip = Unpublished)]
    public void The_rig_is_still_the_one_the_record_deviates_from_FS13_2()
    {
        Doc(Runbook).ShouldContain(
            NotQualified,
            Case.Sensitive,
            $"{ProbeRecord} §1 records the rig as REGISTERED and NOT QUALIFIED and deviates from "
            + "FS-13 §2 on that basis.");

        string record = Doc(ProbeRecord);
        record.ShouldContain("REGISTERED and NOT QUALIFIED", Case.Sensitive);
        record.ShouldContain(
            Build,
            Case.Sensitive,
            "every reading in the record is stated as observed-at-build, not as Excel behaviour in "
            + "general.");
    }

    /// <summary>
    /// OPEN-38 (a) was struck for SVG by this record and closed for the rest by the corpus-mirror
    /// census its §8 says it could not take. Both halves matter: a row that lost the SVG sentence
    /// would hide where <c>F-IMG-svg</c> came from, and a row that still called the residual open
    /// would ask for a census its own discovery cell now carries twice (RE-1254).
    /// </summary>
    [Fact]
    public void OPEN_38_is_struck_for_SVG_and_closed_for_the_rest_FS01()
    {
        string row = OpenRow("OPEN-38");

        row.ShouldContain("**SVG half resolved**", Case.Sensitive);
        row.ShouldContain("F-IMG-svg", Case.Sensitive);
        row.ShouldContain("**The `image/webp`-and-undeclared half is closed too** (RE-1254)", Case.Sensitive);
        row.ShouldContain("(a) **Done** (RE-1254)", Case.Sensitive);
        row.ShouldContain("**Re-taken 2026-10-11 (RE-1254)**", Case.Sensitive);
        row.Contains("stays open", StringComparison.Ordinal).ShouldBeFalse(
            "the image/webp-and-undeclared half was closed on the mirror census; a sentence still "
            + "calling it open contradicts the discovery cell beside it.");
        row.Contains("**Still owed:**", StringComparison.Ordinal).ShouldBeFalse(
            "(a)'s discovery task is done — the census was taken twice and the residual stays on "
            + "F-IMG-transcode.");

        // And the residual it left behind has a row of its own rather than living in prose.
        OpenRow("OPEN-40").ShouldContain("MsftOfcThm", Case.Sensitive);
    }

    /// <summary>Any run of whitespace, so a phrase that wraps in the source still reads as one.</summary>
    private static readonly Regex Whitespace = new(@"\s+");

    /// <summary>
    /// The record and FS-12 §14.1 both write their counts as words. Spelled here rather than
    /// hard-coded so the list being counted stays the single source of the number; the range covers
    /// a construct grid and a fuzz-target table alike, and a count outside it should fail loudly
    /// rather than silently stop checking.
    /// </summary>
    /// <param name="value">The count to spell.</param>
    /// <returns>The English word for <paramref name="value"/>.</returns>
    private static string Spelled(int value)
    {
        string[] words =
        [
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
            "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen",
            "eighteen", "nineteen", "twenty",
        ];

        value.ShouldBeInRange(0, words.Length - 1, "a count being checked is outside the spelled range");
        return words[value];
    }

    /// <summary>
    /// FS-01 §2.1.1's theme-hook grammar, lifted out of the sentence that states it and compiled.
    /// </summary>
    /// <remarks>
    /// The FS writes the rule as a regex with three placeholders — <c>&lt;Slot&gt;</c>,
    /// <c>&lt;transform&gt;</c> and <c>&lt;n&gt;</c> — so filling those in is the only
    /// transformation here. That is deliberate: a guard that re-spelled the pattern would go on
    /// passing while the FS said something else, which is exactly how the ordering defect survived
    /// every gate this branch has. The alphabets are not chosen here either; the sentence after the
    /// grammar states them, and the assertion below makes reading it a precondition.
    /// </remarks>
    /// <returns>The grammar as the FS states it, anchored at both ends.</returns>
    private static Regex ThemeHookGrammar()
    {
        string fs01 = Doc(Fs01);
        Match rule = Regex.Match(fs01, @"A class name matching `(?<grammar>MsftOfcThm_[^`]+)`");

        rule.Success.ShouldBeTrue(
            $"{Fs01} §2.1.1's theme-hook rule no longer opens with its grammar in backticks, so "
            + "this suite cannot read the rule it exists to check.");

        fs01.ShouldContain(
            "`<Slot>` and `<transform>` of letters and digits, `<n>` of digits",
            Case.Sensitive,
            $"the substitutions below are read from that sentence rather than chosen here. Without "
            + $"it this helper invents the alphabets {Fs01} §2.1.1's grammar is written over, and a "
            + "rule that widened or narrowed one of them would go on passing against the old one.");

        string pattern = rule.Groups["grammar"].Value
            .Replace("<Slot>", "[A-Za-z0-9]+", StringComparison.Ordinal)
            .Replace("<transform>", "[A-Za-z0-9]+", StringComparison.Ordinal)
            .Replace("<n>", "[0-9]+", StringComparison.Ordinal);

        return new Regex($"^{pattern}$");
    }

    /// <summary>
    /// The transform-segment names FS-01 §2.1.1's second fall-through legislates for — the ones the
    /// grammar admits into the family but the rule does not resolve.
    /// </summary>
    /// <remarks>
    /// Read out of the sentence for the same reason the grammar itself is: a list restated in this
    /// file would go on agreeing with itself while the FS said something else.
    /// </remarks>
    /// <returns>The names, in the order the sentence gives them.</returns>
    private static IEnumerable<string> UnresolvedTransformSegments()
    {
        Match fallThrough = Regex.Match(
            Doc(Fs01),
            @"transform segment other than `lumMod`/`lumOff`\*\*[^`]*(?<names>(?:`[A-Za-z]+`(?:, )?)+)");

        return fallThrough.Success
            ? Regex
                .Matches(fallThrough.Groups["names"].Value, "`(?<name>[A-Za-z]+)`")
                .Select(match => match.Groups["name"].Value)
            : [];
    }

    /// <summary>Every <c>MsftOfcThm_*</c> name in a document, however it is written.</summary>
    /// <param name="text">The text to read — an authored SVG.</param>
    /// <returns>The names, in order, with duplicates.</returns>
    private static IEnumerable<string> HookNames(string text) =>
        Regex.Matches(text, "MsftOfcThm_[A-Za-z0-9_]+").Select(match => match.Value);

    /// <summary>
    /// Every <c>MsftOfcThm_*</c> name the record quotes as a name, with the leading selector dot
    /// dropped.
    /// </summary>
    /// <remarks>
    /// Backticks are the filter. The record also writes <c>MsftOfcThm_*</c> with a literal asterisk
    /// when it means the family rather than a name, and that is not a name to match a grammar
    /// against; requiring a word character after the underscore leaves it out.
    /// </remarks>
    /// <param name="text">The record's text.</param>
    /// <returns>The quoted names, in order, with duplicates.</returns>
    private static IEnumerable<string> QuotedHookNames(string text) =>
        Regex
            .Matches(text, "`\\.?(?<name>MsftOfcThm_[A-Za-z0-9_]+)`")
            .Select(match => match.Groups["name"].Value);

    private static ProbeCell[] Cells() =>
    [
        .. CellDeclaration
            .Matches(Doc(Driver))
            .Select(match => new ProbeCell(match.Groups["id"].Value, match.Groups["svg"].Value)),
    ];

    /// <summary>The record's §5 verdict grid, in the order it is written.</summary>
    /// <returns>One entry per grid row.</returns>
    private static VerdictEntry[] VerdictGrid() =>
    [
        .. VerdictRow
            .Matches(Doc(ProbeRecord))
            .Select(match => new VerdictEntry(
                int.Parse(match.Groups["page"].Value, Culture),
                match.Groups["id"].Value,
                int.Parse(match.Groups["img"].Value, Culture),
                match.Groups["verdict"].Value)),
    ];

    /// <summary>
    /// Whether a verdict cell says the construct reached the page as geometry.
    /// </summary>
    /// <remarks>
    /// §5 states the vocabulary above its grid: VECTOR is drawn geometry with no image XObject,
    /// MIXED is both, RASTER is an image and no geometry. So the two that drew are VECTOR and
    /// MIXED, and the qualifier the text verdict carries — <c>**VECTOR** (text)</c> — does not
    /// change which side it is on.
    /// </remarks>
    /// <param name="verdict">The verdict cell as written.</param>
    /// <returns><see langword="true"/> if the page carries drawn geometry.</returns>
    private static bool Drew(string verdict) =>
        verdict.Contains("VECTOR", StringComparison.Ordinal)
        || verdict.Contains("MIXED", StringComparison.Ordinal);

    /// <summary>
    /// <paramref name="word"/> with its first letter capitalised, for a cardinal the record spells
    /// at the start of a sentence.
    /// </summary>
    /// <param name="word">A word from <see cref="Spelled"/>.</param>
    /// <returns>The word, sentence-initial.</returns>
    private static string Capitalised(string word) =>
        char.ToUpperInvariant(word[0]) + word[1..];

    /// <summary>One row of FS-01's Open-decisions table, by id.</summary>
    /// <param name="id">The row's id, e.g. <c>OPEN-38</c>.</param>
    /// <returns>The row's text.</returns>
    private static string OpenRow(string id)
    {
        string[] rows =
        [
            .. Doc(Fs01)
                .Split('\n')
                .Where(line => line.StartsWith($"| {id} |", StringComparison.Ordinal)),
        ];

        rows.Length.ShouldBe(1, $"{Fs01} must carry exactly one {id} row");
        return rows[0];
    }

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));

    private static System.Globalization.CultureInfo Culture =>
        System.Globalization.CultureInfo.InvariantCulture;
}
