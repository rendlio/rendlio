using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The evidence trail behind RE-1162 phase 7's probe run of 2026-12-03 — FS-19's Open-decisions
/// table held to the record it now cites, and that record held to the only properties a
/// transcription can have when the bytes it describes are not in the tree.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing here can re-hash an input, and that is a fact about the run rather than a gap in this
/// class.</b> The probe inputs live under the git-ignored <c>corpus/probe/FS-19/</c> (FS-13 §1.2's
/// probe tier) and the exports under git-ignored <c>oracle-output/</c>, so neither is committed; and
/// the record's own §2.1 records that a probe input authored through Excel is not even
/// byte-reproducible, because <c>docProps/core.xml</c> carries <c>dcterms:created</c> and Excel
/// stamps a fresh <c>a16:creationId</c> into every frame it writes itself. A test that re-derived a
/// package digest would fail on the next <c>-Verb author</c> with nothing wrong. So what is checked
/// is the join: the FS cites sections that exist, the record answers the rows the FS says it
/// answered, and the digest table is internally consistent. Same shape, and the same reason, as
/// <see cref="Fs03Open2345ProbeEvidenceTests"/>'s second half.
/// </para>
/// <para>
/// <b>The one digest claim that IS checkable is checked</b> — §2.1 states that
/// <c>page-scale-100</c> and <c>page-scale-50</c> share a drawing part byte for byte, which is what
/// makes OPEN-20's reading a measurement of the page scale rather than of two different drawings.
/// That is a claim about two cells of the record's own table, and
/// <see cref="The_two_page_scale_arms_are_stated_to_share_a_drawing_part"/> holds it.
/// </para>
/// </remarks>
public sealed class Fs19OpenRowsRecordTests
{
    private const string Fs19 = "docs/FS/FS-19-drawing-shapes.md";
    private const string Record = "docs/internal/oracle-probes/FS-19-open-rows.md";
    private const string Driver = "tools/oracle-probe/fs19-open-rows.ps1";

    /// <summary>
    /// The eighteen FS-19 Open rows phase 7 measured. Named here rather than parsed out of either
    /// document, so a row dropped from one of them is caught as an absence rather than passing as
    /// "the ones that are listed all agree".
    /// </summary>
    private static readonly int[] MeasuredRows =
        [1, 2, 3, 4, 5, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20];

    /// <summary>
    /// The build this run observed. It is NOT <c>spec/harness-config.yaml</c>'s pin, which is the
    /// whole of why every reading is labelled — see the record's §1.
    /// </summary>
    private const string ObservedBuild = "16.0.20326.20144";

    /// <summary>The number of probe inputs §2.1's digest table states.</summary>
    private const int ProbeInputs = 23;

    /// <summary>
    /// How many of <see cref="ProbeInputs"/> §2.1 puts on the generator-authored route — the rest
    /// are Excel's own writing. <see cref="AuthoredWord"/> is the same number as §2's prose spells
    /// it; the two are declared together because that is the pair that drifted apart.
    /// </summary>
    private const int AuthoredInputs = 20;

    /// <inheritdoc cref="AuthoredInputs"/>
    private const string AuthoredWord = "twenty";

    /// <summary>A row of §2.1's digest table: the input, its route, and its two digests.</summary>
    private static readonly Regex DigestRow = new(
        @"^\|\s*`(?<input>[a-z0-9-]+\.xlsx)`\s*\|\s*(?<route>com\b[^|]*|authored)\s*\|[^|]*\|\s*`(?<package>[0-9a-f]{64})`\s*\|\s*`(?<drawing>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    /// <summary>A section heading of the record, at any depth.</summary>
    private static readonly Regex Heading =
        new(@"^#{2,3}\s+(?<number>\d+(?:\.\d+)?)\.?\s", RegexOptions.Multiline);

    /// <summary>A citation of the record from anywhere in FS-19, as "§3.7" or "§3.7 / §4.12".</summary>
    private static readonly Regex Citation =
        new(@"[Rr]ecord §(?<first>\d+\.\d+)(?:\s*/\s*§(?<second>\d+\.\d+))?");

    [Fact]
    public void Every_measured_row_says_so_in_the_FS_and_cites_the_record()
    {
        // The half that actually protects a reader. An Open row that carries a measured value and
        // does not name where it came from is the shape CONTRIBUTING.md's "never guess Excel behaviour"
        // rule exists to keep out of this tree: it reads exactly like a row somebody reasoned to.
        string fs = RepoPaths.Text(Fs19);

        foreach (int row in MeasuredRows)
        {
            // The strike-through and any decoration after the id are admitted deliberately. This
            // branch RE-STATED its eighteen rows, which the WI permitted equally with striking
            // them; FS-03 writes a settled row the other way — "| ~~OPEN-51~~ **RESOLVED**
            // (RE-1163) | …" (docs/FS/FS-03-layout-print.md) — and a matcher that only knew this
            // branch's spelling would turn the house convention into a red for whoever later
            // normalises FS-19's table. The (?!\d) is what keeps OPEN-1 off OPEN-10's row.
            Match match = Regex.Match(
                fs, $@"^\|\s*(?:~~)?OPEN-{row}(?!\d)(?:~~)?[^|]*\|.*$", RegexOptions.Multiline);

            match.Success.ShouldBeTrue($"{Fs19} has no OPEN-{row} row at all.");
            match.Value.ShouldContain(
                "2026-12-03",
                Case.Sensitive,
                $"FS-19 OPEN-{row} was measured by RE-1162 phase 7 and must date its reading.");
            match.Value.ShouldContain(
                "Record §",
                Case.Sensitive,
                $"FS-19 OPEN-{row} states a measured value and must cite {Record}.");
        }
    }

    [Fact]
    public void Every_record_section_FS_19_cites_exists_in_the_record()
    {
        // A citation is only evidence if it resolves. This walks FS-19's own §-references into the
        // record and checks each against the record's headings, in both the "§3.7" and the
        // "§3.7 / §4.12" spellings the rows use.
        string[] sections =
            [.. Heading.Matches(RepoPaths.Text(Record)).Select(match => match.Groups["number"].Value)];

        sections.Length.ShouldBeGreaterThan(
            20,
            $"{Record}'s headings did not parse; every assertion below would be vacuous.");

        var cited = new List<string>();
        foreach (Match match in Citation.Matches(RepoPaths.Text(Fs19)))
        {
            cited.Add(match.Groups["first"].Value);
            if (match.Groups["second"].Success)
            {
                cited.Add(match.Groups["second"].Value);
            }
        }

        cited.Count.ShouldBeGreaterThanOrEqualTo(
            MeasuredRows.Length,
            $"{Fs19} cites {Record} fewer times than it has measured rows.");

        foreach (string section in cited.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            sections.ShouldContain(section, $"{Fs19} cites {Record} §{section}, which has no heading.");
        }
    }

    [Fact]
    public void The_record_answers_exactly_the_rows_it_says_it_answers()
    {
        // Set equality against MeasuredRows, so a nineteenth row quietly claimed by the record — or
        // one of the eighteen quietly dropped from its header — is caught here rather than by a
        // reader counting them.
        string record = RepoPaths.Text(Record);

        Match claim = Regex.Match(
            record,
            @"all eighteen were measured on 2026-12-03 — (?<rows>OPEN-1(?:,\s*\d+)*(?:\s+and\s+\d+))");

        claim.Success.ShouldBeTrue($"{Record}'s header no longer states which rows it measured.");

        string[] claimed =
        [
            .. Regex.Matches(claim.Groups["rows"].Value, @"\d+")
                .Select(match => int.Parse(match.Value, CultureInfo.InvariantCulture))
                .Order()
                .Select(row => row.ToString(CultureInfo.InvariantCulture))
        ];

        claimed.ShouldBe(
            MeasuredRows.Order().Select(row => row.ToString(CultureInfo.InvariantCulture)),
            $"{Record} claims a different row set than this class.");
    }

    [Fact]
    public void The_record_states_the_build_it_observed_and_does_not_claim_the_pin()
    {
        // HRN003, held to the record rather than to a memory of it. The pin is read out of
        // spec/harness-config.yaml on every run so that a re-baseline which moved it would red here
        // and force the record's §1 to be re-taken, instead of leaving a stale "not the pinned
        // build" sentence that is no longer true.
        string record = RepoPaths.Text(Record);
        string config = RepoPaths.Text("spec/harness-config.yaml");

        record.ShouldContain(
            ObservedBuild, Case.Sensitive, $"{Record} must state the build every reading was taken on.");
        record.ShouldContain("HRN003", Case.Sensitive, $"{Record} must name the drift by its harness code.");

        Match pin = Regex.Match(config, @"^\s*build:\s*(?<build>[\d.]+)", RegexOptions.Multiline);
        pin.Success.ShouldBeTrue("spec/harness-config.yaml states no oracle.build.");
        pin.Groups["build"].Value.ShouldNotBe(
            ObservedBuild,
            $"The pin now equals the build {Record} calls drifted. Re-take that record's §1: either "
            + "the readings are rig baselines now, or they were taken on yet another build.");

        record.ShouldContain(
            pin.Groups["build"].Value,
            Case.Sensitive,
            $"{Record} §1 must state the pin it deviates from, and the pin is now "
            + $"{pin.Groups["build"].Value}.");
    }

    [Fact]
    public void The_digest_table_is_well_formed()
    {
        // The uncommitted half. Nothing here can check a digest against bytes, so what is checked is
        // the transcription: the right number of rows, and no digest copied from one row into
        // another — which is the shape a partially re-run probe or a copy-paste would leave.
        MatchCollection rows = DigestRow.Matches(RepoPaths.Text(Record));

        rows.Count.ShouldBe(
            ProbeInputs,
            $"{Record} §2.1 must state one row per probe input the run authored.");

        string[] inputs = [.. rows.Select(row => row.Groups["input"].Value)];
        inputs.Distinct(StringComparer.Ordinal).Count().ShouldBe(
            inputs.Length,
            $"{Record} §2.1 names an input twice.");

        string[] packages = [.. rows.Select(row => row.Groups["package"].Value)];
        packages.Distinct(StringComparer.Ordinal).Count().ShouldBe(
            packages.Length,
            $"{Record} §2.1 states one package digest for two different inputs, which no two "
            + "packages of that run can have had.");
    }

    [Fact]
    public void The_prose_counts_in_section_2_agree_with_section_2_1s_table()
    {
        // §2 and §2.2 restate §2.1's table in words, and both restatements drifted before this
        // assertion existed: §2 claimed twenty-TWO authored inputs against a table holding twenty,
        // and §2.2 claimed 24 PDFs where Invoke-Export clears its output directory and writes
        // exactly one PDF per input — so the PDF count is the table's row count and can be nothing
        // else. Neither number is reachable from the run that produced it, which is the whole
        // problem with a cardinal transcribed by hand into the record that exists to be re-derived.
        string record = RepoPaths.Text(Record);
        string plain = record.Replace("**", string.Empty, StringComparison.Ordinal);
        MatchCollection rows = DigestRow.Matches(record);

        rows.Count(row => row.Groups["route"].Value == "authored").ShouldBe(
            AuthoredInputs,
            $"{Record} §2.1's authored-route row count moved; §2's prose still says {AuthoredWord}.");

        plain.ShouldContain(
            $"all {AuthoredWord} authored inputs",
            Case.Sensitive,
            $"{Record} §2 must state the same authored-input count as §2.1's table, which is "
            + $"{AuthoredInputs}.");

        plain.ShouldContain(
            $"{rows.Count} PDFs",
            Case.Sensitive,
            $"{Record} §2.2 must state one PDF per §2.1 row, which is {rows.Count}.");
    }

    [Fact]
    public void The_two_page_scale_arms_are_stated_to_share_a_drawing_part()
    {
        // OPEN-20's reading rests on this and on nothing else: if the two arms' drawings differed,
        // the difference between their exports would not be attributable to the page scale. The
        // record makes the claim in prose AND in its digest table, and the two have to agree.
        string record = RepoPaths.Text(Record);
        var drawings = DigestRow.Matches(record)
            .ToDictionary(
                row => row.Groups["input"].Value,
                row => row.Groups["drawing"].Value,
                StringComparer.Ordinal);

        drawings.ShouldContainKey("page-scale-100.xlsx");
        drawings.ShouldContainKey("page-scale-50.xlsx");
        drawings["page-scale-50.xlsx"].ShouldBe(
            drawings["page-scale-100.xlsx"],
            $"{Record} §2.1 gives OPEN-20's two arms different drawing parts, which makes its "
            + "reading a comparison of two drawings rather than of two page scales.");

        record.ShouldContain(
            "share a drawing digest",
            Case.Sensitive,
            $"{Record} §2.1 must say in prose why the two arms' equal digest matters.");
    }

    [Fact]
    public void The_driver_the_record_cites_is_committed_and_carries_the_verbs_it_names()
    {
        // tools/oracle-probe/README.md §1: a driver is committed in the turn it is built, because a
        // record whose numbers cannot be re-derived is a record that has to be trusted. This is the
        // half of that rule a test can hold.
        File.Exists(RepoPaths.File(Driver)).ShouldBeTrue(
            $"{Record} cites {Driver}, which is not in the tree.");

        string driver = RepoPaths.Text(Driver);
        foreach (string verb in new[] { "author", "export", "read", "summary" })
        {
            driver.ShouldContain(
                $"'{verb}'",
                Case.Sensitive,
                $"{Driver} no longer offers the {verb} verb its record names.");
        }

        // The §2.2 settings, by value. A driver that drifted off them would still run and would
        // produce numbers that are not the ones FS-13 §2.2 asks for.
        driver.ShouldContain("MsoAutomationSecurityForceDisable = 3", Case.Sensitive);
        driver.ShouldContain("$excel.DisplayAlerts = $false", Case.Sensitive);
        driver.ShouldContain("$excel.AskToUpdateLinks = $false", Case.Sensitive);
    }
}
