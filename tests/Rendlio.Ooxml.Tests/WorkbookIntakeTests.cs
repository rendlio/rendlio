using System.Reflection;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §3.1's composed read, in both of its published forms.
/// </summary>
/// <remarks>
/// <para><strong>What is actually at risk here.</strong> The two forms run one sequence, so the
/// thing that can go wrong is that they stop doing so — a reader added to one, a pass reordered, an
/// argument defaulted — and the consequence is silent: FS-13 §3 step 4's probe would measure a
/// workbook the conversion never rendered, and every rectangle it contributed would be placed
/// against metrics from a different document. So the rows below compare the report-free form
/// against the reporting one over committed packages rather than against written-out numbers.</para>
/// <para><strong>And the failure that is not an assertion.</strong> A message table with no template
/// for a code makes <c>ReportBuilder.Warn</c> throw, so the report-free form's discarded accumulator
/// has to be wide enough for every code the sequence can raise — a shortfall surfaces as a read that
/// dies on whichever workbook first trips it, which is exactly the corpus file a harness cares
/// about. The census below is the guard, derived rather than listed for the reason it states.</para>
/// </remarks>
public sealed class WorkbookIntakeTests
{
    /// <summary>Committed packages that between them reach every reader in the sequence.</summary>
    /// <returns>Fixture ids, <c>AREA/name</c>.</returns>
    public static TheoryData<string> Workbooks() =>
    [
        // Conditional formatting and a real style table: the dxf path that reaches FS-02's rows
        // through FS-01 §6.3's id resolution.
        CfFixtures.DupUnique,

        // Shared strings, inline strings and rich runs — the RichTextReader the two passes share.
        ValueFixtures.CellTypesAll,

        // Print markup, which is what Sheet.Print carries and a probe paginates over — and the
        // only one of the three whose package has no styles.xml, so the synthetic-table arm of §6.1
        // is walked too.
        ParseFixtures.WorksheetStream,
    ];

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void The_report_free_form_reads_the_same_workbook_the_reporting_form_does(string fixture)
    {
        (WorkbookIntake reported, WorkbookIntake free) = Both(fixture);

        // Sheet for sheet, and not just the count: the per-sheet pass is what fills Sheet.Print and
        // the rows, and a form that skipped it would still return the right number of sheets.
        free.Workbook.Sheets.Count.ShouldBe(reported.Workbook.Sheets.Count);
        free.Workbook.Sheets.Count.ShouldBeGreaterThan(0, "a workbook with no sheets compares nothing");

        for (int index = 0; index < reported.Workbook.Sheets.Count; index++)
        {
            Sheet expected = reported.Workbook.Sheets[index];
            Sheet actual = free.Workbook.Sheets[index];

            actual.Name.ShouldBe(expected.Name);
            actual.Index.ShouldBe(expected.Index);
            actual.Kind.ShouldBe(expected.Kind);
            actual.Rows.Count.ShouldBe(expected.Rows.Count);
            actual.Columns.Count.ShouldBe(expected.Columns.Count);
            (actual.Print is null).ShouldBe(expected.Print is null);
            actual.Print?.PageSetup.ShouldBe(expected.Print!.PageSetup);
        }

        free.Workbook.DateSystem.ShouldBe(reported.Workbook.DateSystem);
        free.Workbook.DefinedNames.Count.ShouldBe(reported.Workbook.DefinedNames.Count);
        free.WorkbookPart.ShouldBe(reported.WorkbookPart);

        // The style table is the other half of what FS-03 §13.1's route takes, and §2.1's MDW comes
        // out of its Normal face — so the two forms agreeing about the sheets and not about the
        // styles would still paginate differently.
        free.Styles.CellFormats.Count.ShouldBe(reported.Styles.CellFormats.Count);
        free.Styles.Fonts.Count.ShouldBe(reported.Styles.Fonts.Count);
        free.Styles.Fills.Count.ShouldBe(reported.Styles.Fills.Count);
        free.Styles.Borders.Count.ShouldBe(reported.Styles.Borders.Count);
        (free.Theme is null).ShouldBe(reported.Theme is null);

        // FS-01 §6.1's synthetic table and a workbook's own are the same shape, so the counts
        // above would be satisfied by a form that always returned the synthetic one on a fixture
        // whose table happens to be the default size. Which of the two each form produced is the
        // distinction, and it has to match.
        ReferenceEquals(free.Styles, StyleTable.Synthetic)
            .ShouldBe(ReferenceEquals(reported.Styles, StyleTable.Synthetic));
    }

    [Fact]
    public void The_sheets_are_streamed_so_a_probe_has_rows_and_print_settings_to_paginate()
    {
        // FS-01 §3.1's first stated property, and the one a form assembled from workbook.xml alone
        // would fail: without the per-sheet pass every sheet is a name with no rows and no
        // PrintSettings, FS-03 §4.2 finds no significant cell, and a probe answers "this workbook
        // prints nothing" — a measurement, not a read that stopped early, which is why nothing
        // downstream could tell.
        WorkbookIntake intake = Free(ParseFixtures.WorksheetStream);

        intake.Workbook.Sheets.ShouldNotBeEmpty();
        intake.Workbook.Sheets.Count(static sheet => sheet.Rows.Count > 0).ShouldBeGreaterThan(0);
        intake.Workbook.Sheets.Count(static sheet => sheet.Print is not null).ShouldBeGreaterThan(
            0,
            "PARSE/worksheet-stream states print markup, and Sheet.Print is filled by the per-sheet "
                + "pass alone");
    }

    [Fact]
    public void A_workbook_with_a_style_part_gets_its_own_table_and_not_the_synthetic_one()
    {
        // The floor under the parity check above, which only asks the two forms to agree: a route
        // that answered StyleTable.Synthetic for every workbook would satisfy it. FS-01 §6.1's
        // table is what a package with NO styles.xml has, and the Normal face a real one carries is
        // what decides FS-03 §2.1's MDW and through it every column width.
        WorkbookIntake real = Free(CfFixtures.DupUnique);
        WorkbookIntake none = Free(ParseFixtures.WorksheetStream);

        ReferenceEquals(real.Styles, StyleTable.Synthetic).ShouldBeFalse(
            "CF/dup-unique's package carries xl/styles.xml");
        ReferenceEquals(none.Styles, StyleTable.Synthetic).ShouldBeTrue(
            "PARSE/worksheet-stream's does not, and §6.1 is what it gets");
    }

    [Fact]
    public void A_workbook_the_guards_refuse_is_refused_by_the_report_free_form_too()
    {
        // The report-free form must not become a quieter way to open a hostile container: the
        // accumulator it discards is the report, not the guards. FS-12 §5's caps and FS-01 §1.4's
        // structural refusals are exceptions and reach the caller either way.
        using var governor = new ResourceGovernor(
            ResourceLimits.Defaults with { MaxSheets = 0 },
            CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureInput(CfFixtures.DupUnique), governor);

        ResourceLimitException refused = Should.Throw<ResourceLimitException>(
            () => WorkbookIntakeReader.ReadWithoutReport(package, governor));

        refused.Kind.ShouldBe(LimitKind.Sheets);

        // The control: the same package under the registry's own defaults reads, so the refusal
        // above is the cap and not a form that cannot read this fixture at all.
        Free(CfFixtures.DupUnique).Workbook.Sheets.ShouldNotBeEmpty();
    }

    [Fact]
    public void Both_forms_guard_their_arguments()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureInput(CfFixtures.DupUnique), governor);

        var report = new ReportBuilder(ParseWarnings.Messages);
        var graph = OpcPartGraph.Build(package, governor, report);

        Should.Throw<ArgumentNullException>(
            () => WorkbookIntakeReader.Read(null!, graph, governor, report));
        Should.Throw<ArgumentNullException>(
            () => WorkbookIntakeReader.Read(package, null!, governor, report));
        Should.Throw<ArgumentNullException>(
            () => WorkbookIntakeReader.Read(package, graph, null!, report));
        Should.Throw<ArgumentNullException>(
            () => WorkbookIntakeReader.Read(package, graph, governor, null!));

        Should.Throw<ArgumentNullException>(
            () => WorkbookIntakeReader.ReadWithoutReport(null!, governor));
        Should.Throw<ArgumentNullException>(
            () => WorkbookIntakeReader.ReadWithoutReport(package, null!));
    }

    [Fact]
    public void Nothing_the_report_free_route_publishes_obliges_a_caller_to_name_a_report_type()
    {
        // The whole point of the second form, asserted over the signature rather than over a
        // comment. FS-13 §3 step 4's probe host may bind no Rendlio.Report type at all
        // (HrnTableTests.The_tool_cannot_reach_a_compat_report, measured red on 2026-11-22 by one
        // ReportBuilder in that project), and a route whose parameter list is clean while its
        // RETURN carries an accumulator would put one there just the same.
        MethodInfo route = typeof(WorkbookIntakeReader)
            .GetMethod(nameof(WorkbookIntakeReader.ReadWithoutReport), BindingFlags.Public | BindingFlags.Static)!;

        Assembly reports = typeof(ReportBuilder).Assembly;

        Type[] surface =
        [
            route.ReturnType,
            .. route.GetParameters().Select(static parameter => parameter.ParameterType),

            // Every member of the returned record too: a report type on one of them is a report
            // type the caller has to name to read the result.
            .. typeof(WorkbookIntake)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(static property => property.PropertyType),
        ];

        // Self-check: a sweep over an empty list would assert nothing, and the reporting overload is
        // the positive control — it DOES name one, so the predicate can tell the two apart.
        surface.Length.ShouldBeGreaterThan(4);
        typeof(WorkbookIntakeReader)
            .GetMethod(nameof(WorkbookIntakeReader.Read), BindingFlags.Public | BindingFlags.Static)
            .ShouldNotBeNull()
            .GetParameters()
            .Select(static parameter => parameter.ParameterType.Assembly)
            .ShouldContain(reports);

        surface
            .Where(type => type.Assembly == reports)
            .Select(static type => type.FullName)
            .ShouldBeEmpty("FS-01 §3.1's report-free form names no Rendlio.Report type on any of "
                + "its parameters, its return type, or that return type's members");
    }

    [Fact]
    public void The_discarded_accumulator_spells_every_code_this_module_can_raise()
    {
        // The failure this guards is not an assertion but an ArgumentException from inside
        // WarningMessageTable.Format, raised by a code the discarded builder has no template for —
        // a read that throws on whichever workbook first diagnoses something. Rendlio.Layout's
        // LayoutProbeTests carries the same census one stage on, and its history is the argument
        // for deriving the expectation: the first version there enumerated the fronts by hand and
        // shipped one short.
        //
        // Keyed on the code being NAMED in this module rather than on call-shape parsing: a `.Warn(`
        // first argument is spread over two lines at many sites here, so a regex over call sites
        // would have to be right about all of that. A constant appearing as `Type.Member` anywhere
        // in these sources is the honest over-approximation, and it errs in the safe direction.
        var declared = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory
            .EnumerateFiles(AppContext.BaseDirectory, "Rendlio.*.dll")
            .OrderBy(static path => path, StringComparer.Ordinal))
        {
            foreach (Type type in Assembly.LoadFrom(path).GetExportedTypes())
            {
                foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (field.IsLiteral
                        && field.FieldType == typeof(string)
                        && field.GetRawConstantValue() is string code
                        && WarningMessageTable.CodePattern().IsMatch(code))
                    {
                        declared[$"{type.Name}.{field.Name}"] = code;
                    }
                }
            }
        }

        string sources = string.Concat(
            Directory
                .EnumerateFiles(Path.Combine(RepoPaths.Root, "src", "Rendlio.Ooxml"), "*.cs", SearchOption.AllDirectories)
                .OrderBy(static path => path, StringComparer.Ordinal)
                .Select(File.ReadAllText));

        (string Token, string Code)[] named =
        [
            .. declared
                .Where(entry => sources.Contains(entry.Key, StringComparison.Ordinal))
                .Select(static entry => (entry.Key, entry.Value)),
        ];

        // Floors, because a sweep that reached nothing would satisfy the census having asserted
        // nothing — and the second names the front that is NOT this module's own, which is the one
        // a hand-written list would have left out.
        named.Select(static entry => entry.Token).ShouldContain(
            $"{nameof(SecurityWarnings)}.{nameof(SecurityWarnings.SheetsExceeded)}",
            "FS-12's W8xxx are raised by the guards every reader below charges.");
        named.Select(static entry => entry.Token).ShouldContain(
            $"{nameof(NumberFormatWarnings)}.{nameof(NumberFormatWarnings.BuiltInApproximated)}",
            "StyleTableReader raises FS-02's W2103 at FS-01 §6.3's id resolution; a sweep that "
                + "stopped finding it would stop guarding the front this module does not own.");
        named.Length.ShouldBeGreaterThan(50, "this module names well over fifty codes.");

        string[] unspellable =
        [
            .. named
                .Where(static entry => !IntakeMessages.Messages.Contains(entry.Code))
                .Select(static entry => $"{entry.Code} ({entry.Token})"),
        ];

        unspellable.ShouldBeEmpty(
            "every code src/Rendlio.Ooxml names has to be one FS-01 §3.1's composed table can spell, "
                + "or the first Warn reaching it throws instead of recording: "
                + string.Join(", ", unspellable));
    }

    /// <summary>One fixture read through both published forms.</summary>
    /// <param name="fixture">The fixture id, <c>AREA/name</c>.</param>
    /// <returns>The reporting form's result, then the report-free form's.</returns>
    /// <remarks>
    /// <strong>A governor and a package per read, not one pair for both.</strong> An FS-12 governor
    /// accumulates: two reads sharing one would charge the second on top of the first, and
    /// <see cref="WorkbookIntakeReader.ReadWithoutReport"/> additionally builds its own graph and
    /// takes a second <c>PipelineStage.Model</c> checkpoint on it. Harmless on these three fixtures
    /// and it passed either way, but it makes the comparison a function of the order the two reads
    /// happen to run in — so the next fixture large enough to approach a cap would fail the second
    /// read and read as a divergence between the forms, which is exactly the conclusion this theory
    /// exists to draw.
    /// </remarks>
    private static (WorkbookIntake Reported, WorkbookIntake Free) Both(string fixture)
    {
        WorkbookIntake reported;

        using (var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None))
        using (var package = GuardedPackage.Open(RepoPaths.FixtureInput(fixture), governor))
        {
            var report = new ReportBuilder(ParseWarnings.Messages.Combine(NumberFormatMessages.Messages));

            reported = WorkbookIntakeReader.Read(
                package,
                OpcPartGraph.Build(package, governor, report),
                governor,
                report);
        }

        return (reported, Free(fixture));
    }

    /// <summary>One fixture read through the report-free form alone.</summary>
    /// <param name="fixture">The fixture id, <c>AREA/name</c>.</param>
    /// <returns>The intake.</returns>
    private static WorkbookIntake Free(string fixture)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureInput(fixture), governor);

        return WorkbookIntakeReader.ReadWithoutReport(package, governor);
    }
}
