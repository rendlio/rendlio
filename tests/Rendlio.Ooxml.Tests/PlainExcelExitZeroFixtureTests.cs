using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>PARSE/plain-excel-exit-0</c>: the claim RE-1148 exists to make, end to end. A package
/// carrying the parts and the content an ordinary Excel save produces converts with an empty
/// <c>warnings</c> array and <b>exit 0</b>.
/// </summary>
/// <remarks>
/// <para>Before RE-1148 this same package produced eleven warnings and exit 1 — five W1009s for
/// housekeeping parts FS-01 §2.1/§2.2 had no row for, three W1012s, a W1015, a W1023 and a W1029 —
/// and none of the eleven named a mark that was missing from the page. The targeted tests each own
/// one of those codes; this class owns the only claim none of them can make on its own, which is
/// that <em>nothing else</em> is left.</para>
/// <para>The fixture is deliberately short of one thing an ordinary save has: a date on a
/// machine-composed built-in <c>numFmtId</c>. That records <c>F-NUM-builtin</c>
/// <c>approximated</c>, which is FS-09 §4's other disjunct and is still exit 1 — FS-02 §16.3 says
/// why and names the front that will change it. The date here carries an explicit
/// <c>numFmt</c> instead, which is what Excel writes for a format a user picked.</para>
/// <para><b>The claim here is scoped to the parse stage because of where this suite sits, not
/// because of what the file can earn.</b> That distinction used to be moot: converting these same
/// bytes end to end recorded <c>F-TXT-metric-subst</c> and <c>F-TXT-resolution</c> at
/// <c>approximated</c> — the normal font is Calibri and none is bundled — so a full <c>convert</c>
/// was exit 1 on those occurrences whatever licence it held. RE-1169 settled that where it belonged,
/// in FS-06 <b>§3.1</b>: a substitution is graded by what it changes about the page, and a
/// <c>metric-substitute</c> row is <c>rendered</c> because the substitute states the requested
/// family's advances. The pipeline claim is now real and is asserted in
/// <c>Rendlio.Engine.Tests.PlainExcelExitZeroPipelineTests</c>, which converts this workbook end to
/// end: every feature entry is <c>skipped</c>. This class keeps the parse-stage half, which is the half
/// <c>Rendlio.Ooxml.Tests</c> can see.</para>
/// </remarks>
public sealed class PlainExcelExitZeroFixtureTests
{
    /// <summary>The five housekeeping parts §2.4 added, each of which was a W1009 before.</summary>
    public static TheoryData<string> HousekeepingParts =>
    [
        "docProps/app.xml",
        "docProps/custom.xml",
        "docProps/thumbnail.jpeg",
        "docMetadata/LabelInfo.xml",
        "xl/printerSettings/printerSettings1.bin",
    ];

    [Fact]
    public void The_fixture_converts_with_no_warning_at_all_and_exits_zero()
    {
        WorksheetRunResult run = Read();

        // The headline, and the whole reason the fixture exists. An empty array rather than a list
        // of absent codes: "this file has nothing to say" is the claim, and it fails for a
        // twelfth code nobody thought to name as surely as for one of the eleven.
        run.Warnings.ShouldBeEmpty(
            "a faithful conversion of an ordinary Excel package says nothing in `warnings`. "
            + "Whatever code is in there now is either a new emitter that needs a row in FS-01's "
            + "table, or one RE-1148 retired coming back.");

        run.Status.ShouldBe(ReportStatus.Success);
        run.ExitCode.ShouldBe(0);
    }

    [Theory]
    [MemberData(nameof(HousekeepingParts))]
    public void Each_housekeeping_part_is_recorded_and_says_nothing(string part)
    {
        // §2.4: classified, in the graph, never opened, never warned about. The graph membership
        // is what separates "silent" from "the walk never reached it" — a fixture whose parts were
        // simply unreachable would satisfy the warning assertion above and prove nothing.
        OpcPartGraph graph = GraphRun.BuildFile(
            RepoPaths.FixtureInput(ParseFixtures.PlainExcelExitZero)).Graph.ShouldNotBeNull();

        GraphPart found = graph.Parts
            .Where(entry => string.Equals(entry.Target, part, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        found.Role.ShouldBe(PartRole.Housekeeping, part);
        found.ReadMode.ShouldBe(PartReadMode.Detected, part);
    }

    [Fact]
    public void The_detections_are_all_still_on_the_record_as_occurrences()
    {
        // The other half of the headline, and the one that would catch a "fix" that deleted the
        // reporting instead of moving it. Every construct whose warning went is still in
        // `features[]`, with the count the warning used to quote.
        WorksheetRunResult run = Read();

        // W1015 was "2 data-validation rules skipped."; the count is the occurrence's now.
        run.Feature(Features.F_PARSE_DataValidation, FeatureStatus.Skipped)
            .Count
            .ShouldBe(ParseFixtures.PlainExcelValidationCount);

        // W1012 was "Data connections present; ignored." and "Custom XML present; ignored."
        run.Feature(Features.F_PARSE_PivotRefresh, FeatureStatus.Skipped).Count.ShouldBe(2);

        // W1023 was "Defined name 'TaxRate' is not a literal reference union; ignored for print."
        FeatureEntry names = run.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Skipped);
        names.Count.ShouldBe(1);
        names.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(ParseFixtures.PlainExcelName);

        // W1029 was "AlternateContent element skipped (no understood Choice, no Fallback)."
        run.Feature(Features.F_PARSE_McCompat, FeatureStatus.Skipped).Count.ShouldBe(1);
    }

    [Fact]
    public void Nothing_in_the_run_is_approximated_or_unsupported()
    {
        // FS-09 §4's other two disjuncts, stated separately from the exit code: a run can reach 0
        // only by satisfying none of the three, and asserting the code alone would not say which
        // of them the fixture is actually exercising.
        WorksheetRunResult run = Read();

        run.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Approximated);
        run.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported);
    }

    [Fact]
    public void The_cells_and_the_name_survived_the_silence()
    {
        // Silence has to be silence about a file that was read, not about a file that was
        // refused. The two cells, the explicit date format and the defined name are what say the
        // package parsed — the same four things desktop Excel reports for it (README §Ground
        // truth).
        WorksheetRunResult run = Read();

        run.Fault.ShouldBeNull();
        run.Only.Sheet.Rows.SelectMany(static row => row.Cells)
            .Select(static cell => cell.Ref.ToA1())
            .ShouldBe(["A1", "A2"]);

        run.Workbook.ShouldNotBeNull().DefinedNames
            .ShouldHaveSingleItem()
            .Name
            .ShouldBe(ParseFixtures.PlainExcelName);
    }

    private static WorksheetRunResult Read() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.PlainExcelExitZero));
}
