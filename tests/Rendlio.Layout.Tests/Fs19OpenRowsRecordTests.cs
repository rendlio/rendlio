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
    /// The build this run observed, and the pin it was measured against on the day. Both are dated
    /// facts about 2026-12-03 and neither can move again, which is why they are constants; the
    /// LIVE pin is read out of <c>spec/harness-config.yaml</c> instead, because that one moves.
    /// See the record's §1 — it was <see cref="PinAtRunTime"/> when every reading below was taken,
    /// and it is <see cref="ObservedBuild"/> now.
    /// </summary>
    private const string ObservedBuild = "16.0.20326.20144";

    /// <inheritdoc cref="ObservedBuild"/>
    private const string PinAtRunTime = "16.0.20326.20132";

    /// <summary>
    /// What the record owes once the live pin is no longer <see cref="PinAtRunTime"/>. Held as a
    /// fragment rather than a whole sentence so the record may punctuate and emphasise it freely.
    /// </summary>
    private const string PinMoved = "pin has since moved onto this run's build";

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

    /// <summary>
    /// The number of rows in FS-19's own Open-decisions table, which the record's header states in
    /// words. <see cref="OpenRowsWord"/> is that spelling; declared as a pair for the reason
    /// <see cref="AuthoredInputs"/> and <see cref="AuthoredWord"/> are.
    /// </summary>
    private const int OpenRows = 51;

    /// <inheritdoc cref="OpenRows"/>
    private const string OpenRowsWord = "fifty-one";

    /// <summary>How <see cref="MeasuredRows"/>'s length is spelt in both documents' prose.</summary>
    private const string MeasuredWord = "eighteen";

    /// <summary>
    /// The rows of <see cref="OpenRows"/> this phase did not measure — OPEN-6, 7, 21, 22, 23, 24,
    /// 25, 26 and 27 through 51. Held as a number rather than a list because what the record's
    /// header claims about them is a count, and the count is what closes its arithmetic.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A row this phase did not measure stays counted here after it closes.</b> OPEN-6, OPEN-21
    /// and OPEN-22 were closed at RE-1162 phase 3, at the standard rather than at the rig, and they
    /// are struck rather than deleted — so <see cref="OpenRow"/> still counts them and this
    /// constant still has to. The claim is about the <em>run</em>: what phase 7 measured and what it
    /// did not. Dropping the struck three would break the split rather than update it.
    /// </para>
    /// <para>
    /// Twenty-eight of the thirty-three were filed after the run and could not have been measured by
    /// it: RE-1236's three §4 colour-transform rows, RE-1162 phase 3's nine, RE-1162 phase 4a's three,
    /// RE-1162 phase 4b's two and RE-1162 phase 5's eleven §7 text-body rows. The ids of the first
    /// three are not spelled out, for the reason the assertion below gives —
    /// <c>Fs04FixtureWiringTests</c> sweeps every <c>*.cs</c> of this assembly for the literal of
    /// FS-04's percentile row, and one of the three shares its number today.
    /// </para>
    /// <para>
    /// <b>It counted the same as <see cref="MeasuredWord"/> until RE-1162 phase 4a's review round
    /// filed two more, and the two were always different claims.</b> Eighteen rows named a rig task
    /// and this run measured every one of them; thirty-three others did not, for reasons spread over
    /// six phases. The record's header states the two in two sentences and the assertions below read
    /// each from its own — a single number could not have told them apart either, and the pair is
    /// what makes the arithmetic close.
    /// </para>
    /// </remarks>
    private const int UnmeasuredRows = 33;

    /// <inheritdoc cref="UnmeasuredRows"/>
    private const string UnmeasuredWord = "thirty-three";

    /// <summary>A row of §2.1's digest table: the input, its route, its frames, and its two digests.</summary>
    private static readonly Regex DigestRow = new(
        @"^\|\s*`(?<input>[a-z0-9-]+\.xlsx)`\s*\|\s*(?<route>com\b[^|]*|authored)\s*\|\s*(?<frames>\d+)\s*\|\s*`(?<package>[0-9a-f]{64})`\s*\|\s*`(?<drawing>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    /// <summary>A run of whitespace, for <see cref="Flattened"/>.</summary>
    private static readonly Regex WhitespaceRun = new(@"\s+");

    /// <summary>A row of FS-19's Open-decisions table, at the start of a line.</summary>
    private static readonly Regex OpenRow = new(@"^\|\s*(?:~~)?OPEN-\d+", RegexOptions.Multiline);

    /// <summary>
    /// The row list both documents spell out, as it reads after <see cref="Flattened"/>: the whole
    /// of "OPEN-1, 2, … 19 and 20", which each document wraps across a line in its own place.
    /// </summary>
    private const string RowListPattern = @"(?<rows>OPEN-1(?:,\s*\d+)*(?:\s+and\s+\d+))";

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
            $"all {MeasuredWord} were measured on 2026-12-03 — {RowListPattern}");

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
    public void The_record_states_the_build_it_observed_and_accounts_for_the_live_pin()
    {
        // HRN003, held to the record rather than to a memory of it.
        //
        // This asserted `pin != ObservedBuild` outright until RE-1341, on the reasoning that a
        // re-baseline moving the pin onto this run's build should red here and force §1 to be
        // re-taken. The forcing was right; the invariant was not. RE-1341 moved the pin onto
        // 16.0.20326.20144 lawfully — FS-13 §2.4's five steps, `docs/ops/rebaseline-log.md`
        // `RB-0002` behind it — and an assertion a legitimate re-baseline can never satisfy is one
        // a later author deletes rather than answers.
        //
        // WHAT REPLACES IT keeps the tripwire and drops the prohibition. What this run observed and
        // what the pin was ON THE DAY are dated facts that cannot move again, so they are constants
        // here and are asserted unconditionally. Whether the pin still stands where this run found
        // it is not a dated fact, so it is read out of spec/harness-config.yaml on every run: the
        // moment it differs, §1 owes a sentence saying the pin moved, because without one a reader
        // takes §1's HRN003 at face value and concludes these readings could not be scored — which
        // stopped being true of the BUILD on 2026-12-03. The opposite conclusion is the one that
        // must not be reachable either, and §1 states that too: a pin catching up with a run does
        // not turn the run into a rig baseline, and §1.1's five non-build deviations are what still
        // say so. That half is prose and is not held here; what is held is that the record cannot
        // stay silent about a pin that moved under it.
        string record = RepoPaths.Text(Record);
        string config = RepoPaths.Text("spec/harness-config.yaml");

        record.ShouldContain(
            ObservedBuild, Case.Sensitive, $"{Record} must state the build every reading was taken on.");
        record.ShouldContain("HRN003", Case.Sensitive, $"{Record} must name the drift by its harness code.");
        record.ShouldContain(
            PinAtRunTime,
            Case.Sensitive,
            $"{Record} §1 must state the pin this run deviated from, which was {PinAtRunTime} on "
            + "2026-12-03 whatever the pin has become since.");

        Match pin = Regex.Match(config, @"^\s*build:\s*(?<build>[\d.]+)", RegexOptions.Multiline);
        pin.Success.ShouldBeTrue("spec/harness-config.yaml states no oracle.build.");

        // Kept from the original, and honestly weaker than it looks WHILE the pin and the observed
        // build are the same string: today every "observed on Excel 16.0.20326.20144" sentence
        // satisfies it. It does its own work again the moment the pin moves off .20144, and the
        // branch below is what does the work in the meantime.
        record.ShouldContain(
            pin.Groups["build"].Value,
            Case.Sensitive,
            $"{Record} §1 must state the pin it is read against, and the pin is now "
            + $"{pin.Groups["build"].Value}.");

        if (!string.Equals(pin.Groups["build"].Value, PinAtRunTime, StringComparison.Ordinal))
        {
            record.ShouldContain(
                PinMoved,
                Case.Sensitive,
                $"spec/harness-config.yaml pins {pin.Groups["build"].Value} and this run was "
                + $"measured against {PinAtRunTime}, so the pin has moved since. Re-take "
                + $"{Record} §1: as written it reads as though the pin it deviates from were the "
                + "live one, which leaves a reader either believing these readings cannot be "
                + "scored at all or believing a moved pin made them rig baselines. Neither is "
                + "what happened.");
        }
        else
        {
            // The other direction, and not symmetry for its own sake. §2.4 step 4 (b) leaves a pin
            // where it was, and a roll-back onto PinAtRunTime is the act FS-13 §2 rule 7 and
            // `docs/ops/oracle-rig.md` §3 item 2 keep on the table for as long as that item stays
            // unticked — RE-1341 chose re-pinning over rolling back, it did not close the option.
            // Either route would put the live pin back at PinAtRunTime with §1's move sentence
            // still committed, and §1 would then assert a move the config does not show: the same
            // staleness the branch above exists to prevent, told the other way round, and pointing
            // a reader at a config that does not carry the build the record promises it does.
            //
            // Nothing above catches that. Every assertion up to here is satisfied by a record that
            // OVER-claims — `ObservedBuild` and `PinAtRunTime` are both still stated, and the live
            // pin, being PinAtRunTime, is stated too — so the over-claim passes on all three.
            //
            // DORMANT TODAY, deliberately: the live pin is ObservedBuild, so the branch above is
            // the one that runs on every execution. It was proven capable of failing by rolling the
            // committed pin back to PinAtRunTime, which reds this line and nothing else.
            record.ShouldNotContain(
                PinMoved,
                Case.Sensitive,
                $"spec/harness-config.yaml pins {pin.Groups["build"].Value}, which is the pin this "
                + $"run was measured against, so no move stands — and {Record} §1 says one does. "
                + "Re-take that §1: it sends a reader to a config that does not carry the build it "
                + "promises, and it reports this run's HRN003 build deviation as closed while the "
                + "pin has it open again.");
        }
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

    [Fact]
    public void Section_2s_frame_counts_are_section_2_1s_frames_column()
    {
        // The THIRD hand-transcribed series in the paragraph whose other two already drifted, and
        // the one the class was landed without: §2 restates §2.1's `frames` column as two runs of
        // bare numerals — twenty for the authored route and three for Excel's own — under the claim
        // that each equals what `Worksheets(1).Shapes.Count` printed, which is the whole of the
        // record's evidence that no package was silently repaired. A numeral mistyped there is the
        // repair check reporting a frame count the run never saw, and nothing else in the document
        // disagrees with it. "In §2.1's order" is the record's own wording, so the comparison is
        // ordered.
        string record = RepoPaths.Text(Record);
        string flat = Flattened(record);

        string[] table = [.. DigestRow.Matches(record).Select(row => row.Groups["frames"].Value)];
        table.Length.ShouldBe(ProbeInputs, $"{Record} §2.1's table did not parse.");

        Match authored = Regex.Match(
            flat, $@"for all \*\*{AuthoredWord}\*\* authored inputs — (?<counts>\d+(?:,\s*\d+)*), in §2\.1");
        authored.Success.ShouldBeTrue(
            $"{Record} §2 no longer lists the frame count of each authored input.");
        Numerals(authored.Groups["counts"].Value).ShouldBe(
            DigestRow.Matches(record)
                .Where(row => row.Groups["route"].Value == "authored")
                .Select(row => row.Groups["frames"].Value),
            $"{Record} §2's authored frame counts are not §2.1's `frames` column, in its order.");

        Match com = Regex.Match(
            flat, @"prints their counts too: (?<counts>\d+(?:,\s*\d+)*\s+and\s+\d+)\.");
        com.Success.ShouldBeTrue(
            $"{Record} §2 no longer lists the frame count of each `com`-route input.");
        Numerals(com.Groups["counts"].Value).ShouldBe(
            DigestRow.Matches(record)
                .Where(row => row.Groups["route"].Value != "authored")
                .Select(row => row.Groups["frames"].Value),
            $"{Record} §2's `com` frame counts are not §2.1's `frames` column, in its order.");
    }

    [Fact]
    public void The_records_header_counts_FS_19s_Open_rows_and_its_arithmetic_closes()
    {
        // The record opens by counting a table in ANOTHER document and then splitting that count in
        // two. Nothing re-derives either half, so a twenty-fourth row — which this front expects,
        // since three rows below stay open on phase 3 — would leave the record saying
        // "twenty-three" about a table of twenty-four and "eighteen and five" about a remainder of
        // six, in a document whose entire purpose is to be the thing FS-19's rows cite.
        //
        // That row is deliberately NOT named here as an id. Fs04FixtureWiringTests sweeps every
        // *.cs of this assembly for the literal of FS-04's percentile row — Open 24 today — and an
        // illustration reads to it exactly like a citation of another module's row. Its own comment
        // says the first version of that assertion failed on its own prose for the same reason.
        string fs = RepoPaths.Text(Fs19);
        string plain = Flattened(RepoPaths.Text(Record)).Replace("**", string.Empty, StringComparison.Ordinal);

        int start = fs.IndexOf("## Open decisions", StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, $"{Fs19} has no '## Open decisions' heading.");

        OpenRow.Count(fs[start..]).ShouldBe(
            OpenRows,
            $"{Fs19}'s Open-decisions table no longer has {OpenRows} rows, and {Record}'s header "
            + $"says it has {OpenRowsWord}.");

        plain.ShouldContain(
            $"Open-decisions table has {OpenRowsWord} rows",
            Case.Sensitive,
            $"{Record}'s header must state {Fs19}'s Open-row count, which is {OpenRows}.");

        // The split, and that it adds up. Either number moving alone is the drift this catches.
        (MeasuredRows.Length + UnmeasuredRows).ShouldBe(
            OpenRows,
            $"{Record}'s header splits {OpenRowsWord} rows into {MeasuredWord} measured and "
            + $"{UnmeasuredWord} not, which does not add up.");

        plain.ShouldContain(
            $"{MeasuredWord} name a rig task",
            // Insensitive because the record opens the sentence with it and this constant is the
            // spelling FS-19 uses mid-sentence.
            Case.Insensitive,
            $"{Record}'s header must say how many rows named a runnable rig task, which is "
            + $"{MeasuredRows.Length}.");

        plain.ShouldContain(
            $"Of the other {UnmeasuredWord},",
            Case.Sensitive,
            $"{Record}'s header must say how many rows it left unmeasured, which is "
            + $"{UnmeasuredRows}.");
    }

    [Fact]
    public void FS_19s_own_sentence_enumerates_the_rows_the_record_answers()
    {
        // The same eighteen ids, typed a second time into a second document. The record's copy is
        // held above; this is FS-19's, and the two were never joined — so FS-19's sentence could
        // name seventeen, or name OPEN-7, while every row below it stayed correctly stated and
        // every assertion in this class stayed green.
        string flat = Flattened(RepoPaths.Text(Fs19));

        Match claim = Regex.Match(
            flat, $@"the {MeasuredWord} rows that named a runnable rig task — {RowListPattern}");

        claim.Success.ShouldBeTrue(
            $"{Fs19} no longer states which of its Open rows RE-1162 phase 7 measured.");

        Numerals(claim.Groups["rows"].Value).ShouldBe(
            MeasuredRows.Order().Select(row => row.ToString(CultureInfo.InvariantCulture)),
            $"{Fs19}'s own sentence names a different row set than {Record}'s.");
    }

    /// <summary>
    /// <paramref name="text"/> with every run of whitespace collapsed to one space, so a series
    /// that wraps across a line — which both documents' do, in different places — matches as one.
    /// </summary>
    /// <param name="text">The document.</param>
    /// <returns>The flattened text.</returns>
    private static string Flattened(string text) => WhitespaceRun.Replace(text, " ");

    /// <summary>Every run of digits in <paramref name="list"/>, in order, as written.</summary>
    /// <param name="list">A prose series of numbers.</param>
    /// <returns>The numerals.</returns>
    private static string[] Numerals(string list) =>
        [.. Regex.Matches(list, @"\d+").Select(match => match.Value)];
}
