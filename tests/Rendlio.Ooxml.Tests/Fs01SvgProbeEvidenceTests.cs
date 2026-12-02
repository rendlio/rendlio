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
/// <para>Five kinds of drift would each leave the FS citing evidence about something else:</para>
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
/// as the premise for deviating from FS-13 §2.</item>
/// </list>
/// </summary>
public sealed class Fs01SvgProbeEvidenceTests
{
    private const string ProbeRecord = "docs/internal/oracle-probes/FS-01-svg-pictures.md";

    private const string Driver = "tools/oracle-probe/fs01-svg-pictures.ps1";

    private const string Adr = "docs/adr/020-first-party-svg-subset-translator.md";

    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";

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
    /// The double entry. Every cell the driver declares has a row in the record, every row has a
    /// cell, and each row's byte count and digest are the ones that cell actually produces.
    /// </summary>
    /// <remarks>
    /// This is the whole of the trail. A fixture-backed probe pins committed bytes and lets the
    /// record vouch for them; this probe authors its inputs, so the only thing that can go stale is
    /// the agreement between the script and the document, and the only way to check it is to
    /// recompute.
    /// </remarks>
    [Fact]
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
    /// The three cells added mid-run are still there. They are not decoration: cells 14 and 15 are
    /// the ones that turned <c>MsftOfcThm_*</c> from an anomaly on page 1 into §2.1.1's normative
    /// theme-hook rule, and cell 13 is the control that separates "Excel ignores
    /// <c>&lt;style&gt;</c>" from "Excel substitutes for this class name".
    /// </summary>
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
            "cell 13 is the control: its selectors must be ordinary ones, or it cannot tell a "
            + "theme substitution apart from a <style> block being ignored.");

        string substitution = Cells().Single(cell => cell.Id == "14-msft-theme-class").Svg;
        substitution.ShouldContain(
            "MsftOfcThm_Accent1_Fill",
            Case.Sensitive,
            "cell 14 must declare the same class name cell 1 does, or the two readings do not pair.");
        substitution.ShouldContain(
            "#FF0000",
            Case.Sensitive,
            "cell 14's declared colours have to be ones the theme cannot contain — that is the "
            + "whole argument that the declared value is ignored rather than coincidentally equal.");

        string grammar = Cells().Single(cell => cell.Id == "15-msft-theme-grammar").Svg;
        foreach (string segment in (string[])["_lumMod_60_lumOff_40_", "_lumMod_75_", "_Fill_v2", "Nonesuch"])
        {
            grammar.ShouldContain(
                segment,
                Case.Sensitive,
                $"cell 15 measured '{segment}' and FS-01 §2.1.1's grammar rule cites that reading.");
        }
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

        // The id, the two codes, and the record itself.
        fs01.ShouldContain("F-IMG-svg", Case.Sensitive);
        fs01.ShouldContain("| W4104 | warn |", Case.Sensitive);
        fs01.ShouldContain("| W4105 | info |", Case.Sensitive);
        fs01.ShouldContain("FS-01-svg-pictures.md", Case.Sensitive);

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
        adr.ShouldContain(ProbeRecord[(ProbeRecord.LastIndexOf('/') + 1)..], Case.Sensitive);
    }

    /// <summary>
    /// FS-12 §14.1 carries <c>fuzz-svg</c> as <c>pending</c>, and the FS's own prose about how many
    /// M1 targets there are moved with it.
    /// </summary>
    /// <remarks>
    /// The matrix invariant itself — that the nightly's <c>target:</c> list equals this column — is
    /// <c>Rendlio.Fuzz.Tests</c>'s and is not restated here. What this holds is the pairing FS-12
    /// §14.1 makes between the row and the sentence counting the rows, which is prose and which
    /// nothing else reads.
    /// </remarks>
    [Fact]
    public void The_SVG_translator_is_a_pending_fuzz_target_FS12_14()
    {
        string fs12 = Doc(Fs12);
        fs12.ShouldContain("| fuzz-svg | `SvgTranslate` | pending |", Case.Sensitive);
        fs12.ShouldContain("the nine M1 targets below, no more and no fewer", Case.Sensitive);
        fs12.ShouldNotContain(
            "**No M1 row is `pending` today.**",
            Case.Sensitive,
            "FS-12 §14.1 said no M1 row was pending; fuzz-svg is. The sentence and the table cannot "
            + "both be right.");
    }

    /// <summary>
    /// The record's §1 quotes the rig's state as the reason it may deviate from FS-13 §2. A rig that
    /// has since been qualified would make §1 describe a world that no longer exists — and, worse,
    /// would mean these readings could have been taken on the pinned build and were not.
    /// </summary>
    [Fact]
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
    /// OPEN-38 was struck for SVG and kept for the rest. Both halves matter: a row left whole would
    /// say the id question is unanswered when §2.1.1 answers it, and a row struck whole would claim
    /// a corpus census that §8 of the record says was not run.
    /// </summary>
    [Fact]
    public void OPEN_38_is_struck_for_SVG_and_open_for_the_rest_FS01()
    {
        string row = OpenRow("OPEN-38");

        row.ShouldContain("**SVG half resolved**", Case.Sensitive);
        row.ShouldContain("F-IMG-svg", Case.Sensitive);
        row.ShouldContain(
            "stays open",
            Case.Sensitive,
            "the image/webp-and-undeclared half needs the corpus-mirror census, which RE-1226 could "
            + "not run — see the record §8.");

        // And the residual it left behind has a row of its own rather than living in prose.
        OpenRow("OPEN-40").ShouldContain("MsftOfcThm", Case.Sensitive);
    }

    private static ProbeCell[] Cells() =>
    [
        .. CellDeclaration
            .Matches(Doc(Driver))
            .Select(match => new ProbeCell(match.Groups["id"].Value, match.Groups["svg"].Value)),
    ];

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
