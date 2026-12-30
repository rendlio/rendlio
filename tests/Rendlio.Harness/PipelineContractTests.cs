using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3.1's closed finding-code set with RUBRIC §3's severity for each, and the five
/// Warning-codes rows the §3 steps 1-5 pipeline emits.
/// </summary>
/// <remarks>
/// <para>Both are read out of the documents rather than restated here: the table is the contract,
/// so drift has to be a red test and not a discrepancy nobody looks for.</para>
/// <para><strong>What used to be here, and where it went.</strong> The HRN table had two readers
/// — one row in this project, all twelve in the <c>harness</c> binary — because neither project
/// could reference the other, and this suite held its row against FS-13's own text so the two
/// could not drift. The lift into <c>tests/Rendlio.Harness.Pipeline</c> made them one
/// <see cref="Hrn"/>, and <c>tests/Rendlio.Harness.Cli.Tests/HrnTableTests</c> is the suite that
/// holds it whole against FS-13's table — twenty-four rows, each template and severity word for word.
/// So the whole-table rows retired here rather than being run twice over one object.</para>
/// <para><strong>What stayed is the pipeline's own claim on which rows it emits</strong>, and steps
/// 4 and 5 made that claim five rows rather than one, with FS-13 <c>OPEN-36</c>'s refusal since
/// making it six: <c>HRN004</c>, a page that did not come out; <c>HRN023</c>, a page step 2 will
/// not rasterise for its size;
/// <c>HRN013</c>, a region source that could not produce its set; and step 5's <c>HRN014</c>,
/// <c>HRN015</c> and <c>HRN016</c> — a page whose extraction order FS-13 OPEN-3 has not decided, a
/// document the reader refuses, and a page past step 5b's alignment bound. None is about the table.
/// Each is also pinned at the point of emission — <c>DiffPipelineTests</c> asserts a rasterisation
/// failure's run state carries no other code, <c>RegionSeamTests</c> and
/// <c>RegionAnalysisTests</c> the same for a source that cannot run, <c>TextLayerDiffTests</c> the
/// same for each of step 5's three — so the row below that names the set builds what it can from a
/// real call rather than from a list, and asserts the partition the point-of-emission rows cannot
/// see.</para>
/// </remarks>
public sealed class PipelineContractTests
{
    /// <summary>The heading FS-13's Warning-codes table sits under.</summary>
    private const string WarningCodesHeading = "## Warning codes";

    /// <summary>The opening of FS-13 §3.1's closed-set sentence.</summary>
    private const string ClosedSetPrefix = "Finding codes (closed set";

    /// <summary>
    /// <c>HRN004</c> — the one Warning-codes row FS-13 gives steps 1-3.
    /// </summary>
    /// <remarks>
    /// Step 1's own failure is a <em>finding</em> and not a diagnostic (<c>C-RENDER-FAIL</c>,
    /// RUBRIC §3.1 rule C6): a candidate engine that cannot render is a fidelity result about the
    /// engine, not a fault in the measuring apparatus. Step 3's mismatch is likewise a finding. So
    /// this is the whole of steps 1-3's HRN surface, and <c>DiffPipelineTests</c> is where the
    /// run state is asserted to carry no other code.
    /// </remarks>
    [Fact]
    public void Hrn004_names_the_document_and_the_page_that_did_not_come_out()
    {
        HarnessDiagnostic entry = Hrn.Rasterisation("spec/fixtures/HARNESS/harness-identical-pair/oracle.pdf", 3);

        entry.Code.ShouldBeSameAs(Hrn.RasterisationFailed);
        entry.IsError.ShouldBeTrue("FS-13's Severity column reads 'error' for HRN004");
        entry.Line.ShouldBe(
            "HRN004: Rasterisation failed for "
            + "spec/fixtures/HARNESS/harness-identical-pair/oracle.pdf page 3");

        // A rendered message may never carry a brace: an unsubstituted placeholder reads as a
        // diagnostic about a document called "{pdf}".
        entry.Message.ShouldNotContain("{");
        entry.Message.ShouldNotContain("}");
    }

    /// <summary>
    /// A document whose own name looks like a placeholder is substituted once, not twice.
    /// </summary>
    /// <remarks>
    /// <see cref="HrnCode.Format"/> makes one pass over the template rather than a <c>Replace</c> per
    /// placeholder, and this is the case that tells the two apart: with repeated replacement the
    /// <c>{pdf}</c> pass puts a live <c>{n}</c> into the message and the <c>{n}</c> pass then
    /// rewrites the document's own name — so an HRN004 about <c>corpus/{n}.pdf</c> page 7 would name
    /// <c>corpus/7.pdf</c>, a diagnostic pointing at a file that does not exist. The defence is
    /// stated in that method's remarks and was pinned by nothing; this is the row that holds it.
    /// </remarks>
    [Fact]
    public void A_document_named_like_a_placeholder_is_substituted_once()
    {
        Hrn.Rasterisation("corpus/{n}.pdf", 7).Line
            .ShouldBe("HRN004: Rasterisation failed for corpus/{n}.pdf page 7");

        // The placeholder list is read off the template, so an argument that contains a brace must
        // not be able to add one to it either.
        Hrn.RasterisationFailed.Placeholders.ShouldBe(["pdf", "n"]);
    }

    /// <summary>
    /// <c>HRN013</c>'s severity is the half of the row that decides whether a fixture run can pass
    /// at all.
    /// </summary>
    /// <remarks>
    /// FS-13 §4.2 makes an error-severity diagnostic exit 1, and every HARNESS pair emits an
    /// <c>HRN013</c> — they are prepared PDFs with no workbook behind them (FS-13 §Fixtures), so
    /// step 4's third region source has nothing to read. The severity is read out of the FS's own
    /// Severity column by <c>HrnTableTests</c>; it is stated again here because the consequence of
    /// it moving is not local to that file, and because the rendered line is what a reader of a CI
    /// log has to be able to act on — which of three sources, over which file, and why.
    /// </remarks>
    [Fact]
    public void Hrn013_is_a_warning_and_names_the_source_the_file_and_the_reason()
    {
        HarnessDiagnostic entry = Hrn.RegionSource(
            RegionSources.WorkbookProbesName,
            HarnessPairs.IdenticalPair,
            "there is no workbook");

        entry.Code.ShouldBeSameAs(Hrn.RegionSourceUnavailable);
        entry.IsError.ShouldBeFalse("FS-13's Severity column reads 'warn' for HRN013");
        entry.Line.ShouldBe(
            "HRN013: Region source workbook-probes unavailable for harness-identical-pair: "
            + "there is no workbook");

        entry.Message.ShouldNotContain("{");
        entry.Message.ShouldNotContain("}");
        Hrn.RegionSourceUnavailable.Placeholders.ShouldBe(["source", "id", "reason"]);
    }

    /// <summary>
    /// Steps 1-5 have exactly six degraded paths FS-13 gives a code to; the other eighteen rows are
    /// the FS-13 §7 verbs' and are reached from <c>tests/Rendlio.Harness.Cli</c>.
    /// </summary>
    /// <remarks>
    /// <para>Steps 1-4's three are <em>collected from a call</em> where a call can produce them
    /// rather than transcribed into a list, because a hand-written set asserted against its own
    /// literals would pass over any code the pipeline actually emitted.
    /// <see cref="Hrn.Rasterisation"/> is the rasteriser's own failure path (the two rows above
    /// render it), <see cref="Hrn.RasterBudget"/> is step 2's refusal of a page past
    /// <see cref="RasterConstants.MaxPagePixels"/> (FS-13 <c>OPEN-36</c>), and
    /// <see cref="RegionSources.Collect"/> is step 4's seam consulting a source that cannot produce
    /// its set — which is the shape every HARNESS pair takes.</para>
    /// <para>Step 5's three are collected from their own constructors rather than from a run,
    /// because a run that produced all three would need three prepared documents and each is
    /// already asserted where it is emitted: <c>TextLayerDiffTests</c> holds <c>HRN014</c> against a
    /// page of right-to-left text, <c>HRN015</c> against a document the reader refuses, and
    /// <c>HRN016</c> against a page past step 5b's bound, each with the run state beside it. What
    /// this row adds to those is the partition, which none of them can see.</para>
    /// <para>The complement is asserted too, and that is the half that keeps the split honest. A
    /// new row added to <see cref="Hrn"/> without a decision about which side of the graph
    /// emits it reddens here rather than joining neither side, and a row moved from the verbs to
    /// the pipeline (or back) has to be moved here in the same change.</para>
    /// </remarks>
    [Fact]
    public void The_pipeline_emits_exactly_six_of_the_twenty_four_rows_steps_1_to_5_can_reach()
    {
        RegionSet set = RegionSources.Collect(
            HarnessPairs.IdenticalPair,
            [RegionSources.WorkbookProbes()]);

        string[] emitted =
        [
            .. new[]
                {
                    Hrn.Rasterisation("oracle.pdf", 1),
                    Hrn.RasterBudget("oracle.pdf", 1, 14400, 14400),
                    Hrn.TooLong(HarnessPairs.IdenticalPair, 1501),
                    set.Diagnostics.ShouldHaveSingleItem(),
                    Hrn.TextOrder(HarnessPairs.IdenticalPair, 1, "right-to-left script"),
                    Hrn.TextExtraction(HarnessPairs.IdenticalPair, "oracle: PdfDocumentFormatException"),
                    Hrn.AlignmentBound(HarnessPairs.IdenticalPair, 1, 2001, 2001),
                }
                .Select(static diagnostic => diagnostic.Code.Id)
                .Order(StringComparer.Ordinal),
        ];

        emitted.ShouldBe(["HRN004", "HRN013", "HRN014", "HRN015", "HRN016", "HRN023", "HRN025"]);

        // The denominator, and it is load-bearing rather than decorative: with a row missing from
        // the table the complement below would still be eighteen, so the split would read as intact
        // over a table that had lost one of the rows this row is about. That the twenty-five are
        // FS-13's twenty-five is HrnTableTests' claim, not this one's.
        Hrn.All.Count.ShouldBe(25, "Hrn.All carries twenty-five rows");
        Hrn.All
            .Count(code => !emitted.Contains(code.Id, StringComparer.Ordinal))
            .ShouldBe(
                18,
                "the other eighteen rows are emitted outside steps 1-5 — the FS-13 §7 verbs', "
                    + "including the scoring loop's own HRN024, and the runner's HRN001 and §1.8's "
                    + "HRN021");
    }

    [Fact]
    public void The_finding_code_table_is_fs13s_closed_set_in_fs13s_order()
    {
        FindingCodes.All.ShouldBe(ClosedSet());
    }

    [Fact]
    public void Every_finding_code_carries_the_severity_rubric_3_gives_it()
    {
        IReadOnlyDictionary<string, FindingSeverity> rubric = RubricSeverities();

        // The three RUBRIC §3 tables between them name every code in the closed set. A scan that
        // found fewer would leave a code's severity asserted against nothing.
        rubric.Count.ShouldBe(FindingCodes.All.Count, string.Join(", ", rubric.Keys));

        foreach (string code in FindingCodes.All)
        {
            rubric.ShouldContainKey(code);
            FindingCodes.SeverityOf(code).ShouldBe(rubric[code], code + "'s severity is RUBRIC §3's");
        }
    }

    [Fact]
    public void A_code_outside_the_closed_set_has_no_severity_to_give()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => FindingCodes.SeverityOf("C-NOT-A-CODE"));
    }

    /// <summary>RUBRIC §6's four bands, and §5's acceptance, over the counts that produce each.</summary>
    /// <param name="criticals">How many CRITICAL findings.</param>
    /// <param name="majors">How many MAJOR findings.</param>
    /// <param name="band">The band RUBRIC §6 gives that pair.</param>
    /// <param name="acceptable">What RUBRIC §5 says about it.</param>
    [Theory]
    [InlineData(0, 0, 'A', true)]
    [InlineData(0, 1, 'B', true)]
    [InlineData(0, 2, 'B', true)]
    [InlineData(0, 3, 'C', false)]
    [InlineData(0, 9, 'C', false)]
    [InlineData(1, 0, 'D', false)]
    [InlineData(1, 5, 'D', false)]
    public void The_verdict_is_rubric_6s_function_of_the_two_counts(
        int criticals,
        int majors,
        char band,
        bool acceptable)
    {
        List<PipelineFinding> findings =
        [
            .. Enumerable.Range(0, criticals)
                .Select(static index => new PipelineFinding(FindingCodes.PageCount, index, "critical")),
            .. Enumerable.Range(0, majors)
                .Select(static index => new PipelineFinding(FindingCodes.SsimFloor, index, "major")),

            // MINOR findings are unlimited and never move a band (RUBRIC §5, §6). One is included
            // in every row so that a band computed from "any findings at all" would be wrong here.
            new PipelineFinding(FindingCodes.AntiAliasing, 1, "minor"),
        ];

        var verdict = RubricVerdict.From(findings);

        verdict.Band.ShouldBe(band);
        verdict.Acceptable.ShouldBe(acceptable);
        verdict.Criticals.ShouldBe(criticals);
        verdict.Majors.ShouldBe(majors);
        verdict.Minors.ShouldBe(1);
    }

    /// <summary>FS-13's Warning-codes table, keyed by code.</summary>
    /// <returns>Each row's severity and message template, read from the FS.</returns>
    private static Dictionary<string, (string Severity, string Template)> WarningCodes()
    {
        string fs13 = Read(HarnessFixturePaths.Fs13);
        int start = fs13.IndexOf("\n" + WarningCodesHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, "FS-13 has no " + WarningCodesHeading + " section");
        int end = fs13.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, WarningCodesHeading + " does not end");

        Dictionary<string, (string Severity, string Template)> rows = new(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(
            fs13[start..end],
            @"^\| (HRN\d{3}) \| (warn|error) \| ""([^""]*)"" \|",
            RegexOptions.Multiline))
        {
            rows[match.Groups[1].Value] = (match.Groups[2].Value, match.Groups[3].Value);
        }

        return rows;
    }

    /// <summary>FS-13 §3.1's closed finding-code set, in the order the sentence lists it.</summary>
    /// <returns>The codes.</returns>
    private static IReadOnlyList<string> ClosedSet()
    {
        string fs13 = Read(HarnessFixturePaths.Fs13);
        int start = fs13.IndexOf(ClosedSetPrefix, StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, "FS-13 §3.1 no longer opens its closed set with '" + ClosedSetPrefix + "'");
        int end = fs13.IndexOf('\n', start);

        IReadOnlyList<string> codes =
        [
            .. Regex
                .Matches(fs13[start..end], @"`([CMN]-[A-Z-]+)`")
                .Select(static match => match.Groups[1].Value),
        ];

        codes.Count.ShouldBe(19, "FS-13 §3.1's closed set lists nineteen codes");

        return codes;
    }

    /// <summary>RUBRIC §3's three severity tables, as a code-to-severity map.</summary>
    /// <returns>The map.</returns>
    private static Dictionary<string, FindingSeverity> RubricSeverities()
    {
        string rubric = Read(HarnessFixturePaths.Rubric);

        Dictionary<string, FindingSeverity> severities = new(StringComparer.Ordinal);
        foreach ((string heading, FindingSeverity severity) in new[]
        {
            ("### 3.1 CRITICAL", FindingSeverity.Critical),
            ("### 3.2 MAJOR", FindingSeverity.Major),
            ("### 3.3 MINOR", FindingSeverity.Minor),
        })
        {
            int start = rubric.IndexOf(heading, StringComparison.Ordinal);
            start.ShouldBeGreaterThan(-1, "RUBRIC has no '" + heading + "' section");
            int end = rubric.IndexOf("\n## ", start, StringComparison.Ordinal);
            end.ShouldBeGreaterThan(start, heading + " does not end");

            // The finding-code column only: a condition cell can quote a code too (M6 names
            // M-SSIM-FLOOR's threshold in prose), and a scan over whole rows would assign the same
            // code twice from one table and once from another.
            foreach (Match match in Regex.Matches(
                rubric[start..end],
                @"\| `([CMN]-[A-Z-]+)`(?:, `([CMN]-[A-Z-]+)`)? \|$",
                RegexOptions.Multiline))
            {
                severities[match.Groups[1].Value] = severity;
                if (match.Groups[2].Success)
                {
                    severities[match.Groups[2].Value] = severity;
                }
            }
        }

        return severities;
    }

    private static string Read(string path) =>
        File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
}
