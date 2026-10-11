using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §7, first bullet: "parsing is a pure function of input bytes + options". Asserted the
/// only way a purity claim can be — by doing it twice.
/// </summary>
/// <remarks>
/// <para><b>What "the same" means here.</b> §7 words its own assertion as a byte diff of the
/// canonical IR, and there is no <c>DocumentIr</c> from a parse alone at this milestone: FS-08's
/// canonical serializer takes a laid-out document, which is the layout front's artifact. So this
/// suite asserts the two strongest artifacts a parse does produce — the whole model, walked member
/// by member (<see cref="StructuralEquivalence"/>), and the serialized compat report, compared as
/// bytes. The report is the load-bearing half for §7's <em>second</em> bullet as well: it carries
/// the warning order, every feature occurrence, every count and every retained location, so a
/// byte-identical report is an identically-ordered report. When the layout front lands
/// <c>DocumentIr</c>, this suite should gain the canonical-IR byte diff §7 actually names.</para>
/// <para><b>Over every workbook the front committed</b>, discovered from the tree rather than
/// listed (<see cref="FrontFixtureInventory"/>) — including the fixtures whose subject is a fault:
/// the two compound-file containers and the strict-namespace refusal have to reach the same verdict
/// twice as much as a clean parse does.</para>
/// <para>Two legs per workbook, because no single run reaches the whole front:
/// <see cref="WorksheetRun"/> is container → graph → detect-only → workbook → theme → shared
/// strings → worksheets → FS-11's off-mode pass, and <see cref="StyleRun"/> is container → graph →
/// theme → <c>xl/styles.xml</c>. Between them they cover every reader FS-01 owns.</para>
/// </remarks>
public sealed class Fs01DeterminismTests
{
    public static TheoryData<string> FrontInputs
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string input in FrontFixtureInventory.Inputs)
            {
                data.Add(input);
            }

            return data;
        }
    }

    [Fact]
    public void The_inventory_reaches_every_committed_workbook_of_both_areas()
    {
        // Every sweep in this file is exactly as wide as this list, and a discovery that narrowed
        // — one glob character, one area name — would still report a green Theory over whatever it
        // did find. An empty list xunit would call out by itself; a list of three it would not.
        //
        // Two floors, because the front's tree is two counts and only one of them is this list's:
        // 31 fixture directories, and 38 workbooks across them. Flooring only at 31 is the bug
        // this pair replaces — narrowing the glob from `input*.xls*` to `input.xlsx` drops all
        // seven secondary workbooks, leaves exactly 31, and passes.
        IReadOnlyList<string> inputs = FrontFixtureInventory.Inputs;

        inputs.Count.ShouldBeGreaterThanOrEqualTo(38);

        inputs.Select(static input => input[..input.LastIndexOf('/')])
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBeGreaterThanOrEqualTo(31);

        // And the gap between the two floors, named rather than left to arithmetic: a directory
        // whose subject is its *second* workbook is the case neither generator list carries, and
        // the case tree-discovery exists for. Counted on its own so it survives the front growing
        // — seven directories added tomorrow would satisfy the 38 without any secondary at all.
        inputs.Count(static input => !input.EndsWith("/input.xlsx", StringComparison.Ordinal))
            .ShouldBeGreaterThanOrEqualTo(7);

        foreach (string area in FrontFixtureInventory.Areas)
        {
            inputs.ShouldContain(
                input => input.StartsWith(area + "/", StringComparison.Ordinal),
                $"no workbook found under spec/fixtures/{area}");
        }

        foreach (string input in inputs)
        {
            File.Exists(FrontFixtureInventory.Absolute(input)).ShouldBeTrue(input);
        }

        // Every fixture the two generator lists know about is reached, so the discovery cannot
        // have quietly stopped seeing a directory those lists still name.
        foreach (string fixture in ParseFixtures.All.Concat(StyleFixtures.All))
        {
            inputs.ShouldContain($"{fixture}/input.xlsx");
        }
    }

    [Theory]
    [MemberData(nameof(FrontInputs))]
    public void Two_parses_of_the_same_bytes_serialize_to_the_same_report_bytes(string input)
    {
        string path = FrontFixtureInventory.Absolute(input);

        string first = CompatibilityReportSerializer.ToJson(WorksheetRun.BuildFile(path).Report);
        string second = CompatibilityReportSerializer.ToJson(WorksheetRun.BuildFile(path).Report);

        second.ShouldBe(first, input);
    }

    [Theory]
    [MemberData(nameof(FrontInputs))]
    public void Two_parses_of_the_same_bytes_build_the_same_model(string input)
    {
        string path = FrontFixtureInventory.Absolute(input);

        WorksheetRunResult first = WorksheetRun.BuildFile(path);
        WorksheetRunResult second = WorksheetRun.BuildFile(path);

        StructuralEquivalence.ShouldMatchStructurally(
            second.Workbook,
            first.Workbook,
            $"{input}:WorkbookModel");

        // The per-sheet result too, not only the model: FS-01 §3 records the `drawing` and
        // `legacyDrawing` relationships and `pageSetUpPr/@fitToPage` here because §4.1's Sheet has
        // nowhere to hold them (OPEN-22), so a model-only comparison would leave them unasserted.
        StructuralEquivalence.ShouldMatchStructurally(
            second.Contents,
            first.Contents,
            $"{input}:WorksheetContent");

        // The fault is part of the verdict, so an input that faults must fault identically.
        second.FaultCode.ShouldBe(first.FaultCode, input);
        second.ExitCode.ShouldBe(first.ExitCode, input);
    }

    [Theory]
    [MemberData(nameof(FrontInputs))]
    public void Two_style_reads_of_the_same_bytes_agree_on_table_theme_and_report(string input)
    {
        string path = FrontFixtureInventory.Absolute(input);

        StyleRunResult first = StyleRun.BuildFile(path);
        StyleRunResult second = StyleRun.BuildFile(path);

        StructuralEquivalence.ShouldMatchStructurally(second.Styles, first.Styles, $"{input}:StyleTable");
        StructuralEquivalence.ShouldMatchStructurally(second.Theme, first.Theme, $"{input}:ResolvedTheme");

        CompatibilityReportSerializer.ToJson(second.Report)
            .ShouldBe(CompatibilityReportSerializer.ToJson(first.Report), input);
    }

    [Theory]
    [MemberData(nameof(FrontInputs))]
    public void Two_parses_emit_the_warnings_and_the_occurrences_in_the_same_order(string input)
    {
        // Implied by the report bytes above, and asserted on its own anyway: §7's second bullet is
        // about *order*, and a failure that reads "warning 3 moved" is worth more to whoever has to
        // fix it than a 400-line JSON diff.
        string path = FrontFixtureInventory.Absolute(input);

        CompatibilityReport first = WorksheetRun.BuildFile(path).Report;
        CompatibilityReport second = WorksheetRun.BuildFile(path).Report;

        second.Warnings.Select(static warning => (warning.Code, warning.Severity, warning.Message))
            .ShouldBe(first.Warnings.Select(static warning => (warning.Code, warning.Severity, warning.Message)), input);

        second.Features.Select(static feature => (feature.Id, feature.Status, feature.Count))
            .ShouldBe(first.Features.Select(static feature => (feature.Id, feature.Status, feature.Count)), input);

        foreach ((FeatureEntry left, FeatureEntry right) in first.Features.Zip(second.Features))
        {
            right.Locations.Select(static location => (location.Sheet, location.Ref, location.ObjectId))
                .ShouldBe(
                    left.Locations.Select(static location => (location.Sheet, location.Ref, location.ObjectId)),
                    $"{input}:{left.Id}:{left.Status}");
        }
    }

    [Fact]
    public void The_comparison_the_determinism_sweep_rests_on_can_actually_fail()
    {
        // Without this, every Theory above would pass just as happily against a comparer that
        // returned "no difference" for everything — the self-test ValidatorSelfTests does for the
        // schema validator, for the same reason. Against a local shape rather than a model record
        // so the cases stay readable; that the walk copes with the real model's shapes is what the
        // 38-workbook sweep above demonstrates.
        var node = new Node("a", 0, [new Node("b", 1), new Node("c", 2)]);

        StructuralEquivalence.FirstDifference(node, node with { }, "same").ShouldBeNull();

        StructuralEquivalence.FirstDifference(node, node with { Name = "z" }, "renamed")
            .ShouldNotBeNull()
            .ShouldContain("Name");

        StructuralEquivalence.FirstDifference(node, node with { Index = 9 }, "reindexed")
            .ShouldNotBeNull()
            .ShouldContain("Index");

        // A list member differing only in one element — the case record equality cannot see at
        // all, which is the whole reason this helper exists.
        (node with { }).ShouldNotBe(node with { Children = [new Node("b", 1), new Node("c", 2)] });
        StructuralEquivalence.FirstDifference(
                node,
                node with { Children = [new Node("b", 1), new Node("c", 3)] },
                "child")
            .ShouldNotBeNull()
            .ShouldContain("Children[1].Index");

        StructuralEquivalence.FirstDifference(node, node with { Children = [new Node("b", 1)] }, "shorter")
            .ShouldNotBeNull()
            .ShouldContain("lengths differ");

        StructuralEquivalence.FirstDifference(node, node with { Children = null }, "absent")
            .ShouldNotBeNull()
            .ShouldContain("null");

        StructuralEquivalence.FirstDifference(node, null, "gone").ShouldNotBeNull();
        StructuralEquivalence.FirstDifference(null, null, "neither").ShouldBeNull();
    }

    [Fact]
    public void The_comparison_reaches_the_real_artifacts_own_members()
    {
        // The meta-test above proves the walk can *report* a difference — on a local record shaped
        // like the model. It cannot prove the walk *reaches* anything on the real types, and every
        // Theory in this file compares a fixture to *itself*, so a walk that resolved no members on
        // the real artifacts would report agreement for all 38 workbooks and pass green.
        //
        // Not hypothetical, and measured rather than argued: making `StructuralEquivalence.Members`
        // return `[]` for every `Rendlio.Model` type leaves all 2807 tests in this assembly
        // passing, and this file is that helper's only caller in the repo — so nothing else would
        // notice either. Each of the four artifacts the Theories compare therefore has to be shown
        // telling two genuinely different workbooks apart, one pair per artifact, chosen so the
        // difference sits in that artifact's own subject rather than being incidental.
        WorksheetRunResult cells =
            WorksheetRun.BuildFile(FrontFixtureInventory.Absolute("PARSE/cell-types-all/input.xlsx"));
        WorksheetRunResult sheets =
            WorksheetRun.BuildFile(FrontFixtureInventory.Absolute("PARSE/workbook-sheets/input.xlsx"));

        StructuralEquivalence.FirstDifference(cells.Workbook, sheets.Workbook, "WorkbookModel")
            .ShouldNotBeNull(
                "two different workbooks compared equal, so the walk is not reaching "
                + "WorkbookModel's members and the model half of the sweep asserts nothing");

        StructuralEquivalence.FirstDifference(cells.Contents, sheets.Contents, "WorksheetContent")
            .ShouldNotBeNull(
                "two different sheet sets compared equal, so the walk is not reaching "
                + "WorksheetContent's members");

        StyleRunResult flags =
            StyleRun.BuildFile(FrontFixtureInventory.Absolute("STY/xf-apply-flags/input.xlsx"));
        StyleRunResult borders =
            StyleRun.BuildFile(FrontFixtureInventory.Absolute("STY/borders-all-styles/input.xlsx"));

        StructuralEquivalence.FirstDifference(flags.Styles, borders.Styles, "StyleTable")
            .ShouldNotBeNull(
                "two different style tables compared equal, so the walk is not reaching "
                + "StyleTable's members");

        StyleRunResult tints =
            StyleRun.BuildFile(FrontFixtureInventory.Absolute("STY/theme-tints/input.xlsx"));
        StyleRunResult sysclr =
            StyleRun.BuildFile(FrontFixtureInventory.Absolute("STY/theme-sysclr-no-lastclr/input.xlsx"));

        StructuralEquivalence.FirstDifference(tints.Theme, sysclr.Theme, "ResolvedTheme")
            .ShouldNotBeNull(
                "two different themes compared equal, so the walk is not reaching "
                + "ResolvedTheme's members");
    }

    /// <summary>A record shaped like the model's — value members and a list member.</summary>
    /// <param name="Name">A value member.</param>
    /// <param name="Index">A second one, so a difference can be located.</param>
    /// <param name="Children">The list member whose elements record equality compares by reference.</param>
    private sealed record Node(string Name, int Index, IReadOnlyList<Node>? Children = null);
}
