using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// The two tables FS-13 owns and this pipeline reads: the Warning-codes row it can emit, and §3.1's
/// closed finding-code set with RUBRIC §3's severity for each.
/// </summary>
/// <remarks>
/// Both are read out of the documents rather than restated here, which is the arrangement
/// <c>tests/Rendlio.Harness.Cli.Tests/HrnTableTests.cs</c> already uses on the other reader of the
/// same HRN table: the table is the contract, so drift has to be a red test and not a discrepancy
/// nobody looks for. This is also what keeps the two readers of the HRN table from diverging without
/// either project referencing the other — see <see cref="PipelineHrn"/>.
/// </remarks>
public sealed class PipelineContractTests
{
    /// <summary>The heading FS-13's Warning-codes table sits under.</summary>
    private const string WarningCodesHeading = "## Warning codes";

    /// <summary>The opening of FS-13 §3.1's closed-set sentence.</summary>
    private const string ClosedSetPrefix = "Finding codes (closed set";

    [Fact]
    public void Every_hrn_row_this_pipeline_can_emit_is_fs13s_row_verbatim()
    {
        IReadOnlyDictionary<string, (string Severity, string Template)> table = WarningCodes();

        // A scan that found nothing would pass every assertion below without reading anything.
        table.Count.ShouldBe(12, "FS-13's Warning-codes table has twelve rows: " + string.Join(", ", table.Keys));

        foreach (HrnRow row in PipelineHrn.All)
        {
            table.ShouldContainKey(row.Id);
            (string severity, string template) = table[row.Id];

            template.ShouldBe(row.Template, row.Id + "'s message template is FS-13's, verbatim");
            severity.ShouldBe(
                row.Severity == HrnSeverity.Error ? "error" : "warn",
                row.Id + "'s severity is FS-13's Severity column");
        }
    }

    /// <summary>
    /// Steps 1–3 have exactly one degraded path FS-13 gives a code to. The other eleven rows are
    /// reachable from the <c>harness</c> binary and not from here, which is why this reader carries
    /// one row rather than a copy of the table.
    /// </summary>
    [Fact]
    public void The_pipeline_claims_exactly_the_one_row_steps_1_to_3_can_reach()
    {
        PipelineHrn.All.Select(static row => row.Id).ShouldBe(["HRN004"]);
    }

    [Fact]
    public void Hrn004_names_the_document_and_the_page_that_did_not_come_out()
    {
        HrnEntry entry = PipelineHrn.Rasterisation("spec/fixtures/HARNESS/harness-identical-pair/oracle.pdf", 3);

        entry.Row.ShouldBeSameAs(PipelineHrn.RasterisationFailed);
        entry.IsError.ShouldBeTrue("FS-13's Severity column reads 'error' for HRN004");
        entry.Line.ShouldBe(
            "HRN004: Rasterisation failed for "
            + "spec/fixtures/HARNESS/harness-identical-pair/oracle.pdf page 3");

        // A rendered message may never carry a brace: an unsubstituted placeholder reads as a
        // diagnostic about a document called "{pdf}".
        entry.Message.ShouldNotContain("{");
        entry.Message.ShouldNotContain("}");
    }

    [Fact]
    public void An_hrn_row_refuses_the_wrong_number_of_arguments()
    {
        PipelineHrn.RasterisationFailed.Placeholders.ShouldBe(["pdf", "n"]);

        Should.Throw<ArgumentException>(() => PipelineHrn.RasterisationFailed.Format("only-one"));
    }

    /// <summary>
    /// A document whose own name looks like a placeholder is substituted once, not twice.
    /// </summary>
    /// <remarks>
    /// <see cref="HrnRow.Format"/> makes one pass over the template rather than a <c>Replace</c> per
    /// placeholder, and this is the case that tells the two apart: with repeated replacement the
    /// <c>{pdf}</c> pass puts a live <c>{n}</c> into the message and the <c>{n}</c> pass then
    /// rewrites the document's own name — so an HRN004 about <c>corpus/{n}.pdf</c> page 7 would name
    /// <c>corpus/7.pdf</c>, a diagnostic pointing at a file that does not exist. The defence is
    /// stated in that method's remarks and was pinned by nothing; this is the row that holds it.
    /// </remarks>
    [Fact]
    public void A_document_named_like_a_placeholder_is_substituted_once()
    {
        PipelineHrn.Rasterisation("corpus/{n}.pdf", 7).Line
            .ShouldBe("HRN004: Rasterisation failed for corpus/{n}.pdf page 7");

        // The placeholder list is read off the template, so an argument that contains a brace must
        // not be able to add one to it either.
        PipelineHrn.RasterisationFailed.Placeholders.ShouldBe(["pdf", "n"]);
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
        string fs13 = Read(HarnessRepoPaths.Fs13);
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
        string fs13 = Read(HarnessRepoPaths.Fs13);
        int start = fs13.IndexOf(ClosedSetPrefix, StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, "FS-13 §3.1 no longer opens its closed set with '" + ClosedSetPrefix + "'");
        int end = fs13.IndexOf('\n', start);

        IReadOnlyList<string> codes =
        [
            .. Regex
                .Matches(fs13[start..end], @"`([CMN]-[A-Z-]+)`")
                .Select(static match => match.Groups[1].Value),
        ];

        codes.Count.ShouldBe(18, "FS-13 §3.1's closed set lists eighteen codes");

        return codes;
    }

    /// <summary>RUBRIC §3's three severity tables, as a code-to-severity map.</summary>
    /// <returns>The map.</returns>
    private static Dictionary<string, FindingSeverity> RubricSeverities()
    {
        string rubric = Read(HarnessRepoPaths.Rubric);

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
