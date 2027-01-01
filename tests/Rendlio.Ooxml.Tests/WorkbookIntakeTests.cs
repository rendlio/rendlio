using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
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
        free.Theme.Slots.ShouldBe(reported.Theme.Slots);
        free.Theme.MajorLatinTypeface.ShouldBe(reported.Theme.MajorLatinTypeface);
        free.Theme.MinorLatinTypeface.ShouldBe(reported.Theme.MinorLatinTypeface);

        // §6.1's defaults and a workbook's own table can be the same shape, so the counts above would be
        // satisfied by a form that always returned the defaults on a fixture whose table happens to be that
        // size. The fonts tell the two apart: the defaults hold the one the theme gives (§6.4).
        free.Styles.Fonts.ShouldBe(reported.Styles.Fonts);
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
        // that answered §6.1's defaults for every workbook would satisfy it. FS-01 §6.1's
        // table is what a package with NO styles.xml has, and the Normal face a real one carries is
        // what decides FS-03 §2.1's MDW and through it every column width.
        WorkbookIntake real = Free(CfFixtures.DupUnique);
        WorkbookIntake none = Free(ParseFixtures.WorksheetStream);

        real.Styles.ResolveFont(0).Name.ShouldBe("Calibri", "CF/dup-unique's package carries xl/styles.xml");
        none.Styles.Fonts.ShouldHaveSingleItem().Name.ShouldBe(
            "Aptos Narrow",
            "PARSE/worksheet-stream's does not, and §6.1 is what it gets");
    }

    [Theory]
    [InlineData("version-2007.xlsx", "Calibri", 0x4F_81BDu)]
    [InlineData("part.xlsx", "Georgia", 0xC0_0001u)]
    [InlineData("input.xlsx", "Aptos Narrow", 0x15_6082u)]
    public void The_theme_is_the_one_the_workbook_states_by_its_version(string workbook, string body, uint accent)
    {
        // §6.7.3: the version stands in the workbook part and the theme is another reader's, so the intake is what
        // brings the two together. The first of these holds a theme part with Georgia too, which its version overrules.
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Path.Combine(RepoPaths.Fixture("STY/workbook-themes"), workbook), governor);

        WorkbookIntake intake = WorkbookIntakeReader.ReadWithoutReport(package, governor);

        intake.Theme.MinorLatinTypeface.ShouldBe(body);
        intake.Theme.Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(accent));
        intake.Styles.ResolveFont(StyleTable.DefaultFontId).Name.ShouldBe(body);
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
    public void A_host_cancelling_mid_read_ends_both_forms_rather_than_returning_a_partial_model()
    {
        // FS-12 §9, and the <exception> tag on each form claims it. Nothing else asserts it, and an
        // unasserted exception tag is a promise with no guard: FS-13 §3 step 4's probe runs its
        // governor under the scoring run's token, so a read that ignored cancellation would keep
        // parsing a corpus entry after the run was told to stop — and, worse, could return a model
        // built from a half-read package rather than throwing.
        //
        // Cancelled AFTER the container is opened, so what is measured is the READ observing the
        // token and not GuardedPackage.Open refusing to open under a dead one.
        using var cts = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cts.Token);
        using var package = GuardedPackage.Open(RepoPaths.FixtureInput(CfFixtures.DupUnique), governor);

        cts.Cancel();

        Should.Throw<OperationCanceledException>(
            () => WorkbookIntakeReader.ReadWithoutReport(package, governor));

        // The reporting form too, on its own pair — a governor is not reusable once its token is
        // dead, and the graph this one needs has to be built before the cancellation.
        using var live = new CancellationTokenSource();
        using var reporting = new ResourceGovernor(ResourceLimits.Defaults, live.Token);
        using var second = GuardedPackage.Open(RepoPaths.FixtureInput(CfFixtures.DupUnique), reporting);

        var report = new ReportBuilder(IntakeMessages.Messages);
        var graph = OpcPartGraph.Build(second, reporting, report);

        live.Cancel();

        Should.Throw<OperationCanceledException>(
            () => WorkbookIntakeReader.Read(second, graph, reporting, report));

        // The control, without which both throws above would also be what a form that refused this
        // fixture outright looks like.
        Free(CfFixtures.DupUnique).Workbook.Sheets.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_report_free_read_produces_the_same_model_under_any_current_culture(string culture)
    {
        // de-DE swaps the decimal and group separators, so a `width="8.43"` or a `<v>1234.5</v>`
        // parsed through the ambient culture reads as a different number — or fails to parse and is
        // dropped. tr-TR has the dotless-i casing rule, which moves any element or attribute name
        // compared with an ambient-culture ToUpper/ToLower. Either one silently changes FS-03 §2.1's
        // MDW and through it every column width and every page boundary, so FS-13 §3 step 4's probe
        // would measure a document the render never produced — on that machine only.
        //
        // This project sets InvariantGlobalization=false (see its csproj), so the cultures below are
        // real and the assertion is not vacuous.
        CultureInfo previous = CultureInfo.CurrentCulture;

        string invariant = Digest(Free(ValueFixtures.CellTypesAll));

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            Digest(Free(ValueFixtures.CellTypesAll)).ShouldBe(
                invariant,
                $"FS-01 §3.1's read is a pure function of the package (FS-00 §3 R4); under "
                    + $"{culture} it produced a different model");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        // The digest is only evidence if it actually carries the culture-sensitive numbers, so this
        // pins that it reached some: a digest of nothing would compare equal to a digest of nothing.
        invariant.ShouldContain(".", Case.Sensitive);
        invariant.Length.ShouldBeGreaterThan(200);
    }

    /// <summary>
    /// One intake as a culture-independent string — every number FS-01 §3.1's read parses out of
    /// the package that a later stage measures with.
    /// </summary>
    /// <param name="intake">The read.</param>
    /// <returns>The digest.</returns>
    /// <remarks>
    /// Formatted through <see cref="CultureInfo.InvariantCulture"/> so that the COMPARISON is not
    /// itself culture-dependent: two models differing only in how this method rendered them would
    /// read as a divergence, which is the opposite of what the theory concludes.
    /// </remarks>
    private static string Digest(WorkbookIntake intake)
    {
        var digest = new StringBuilder();

        foreach (Sheet sheet in intake.Workbook.Sheets)
        {
            digest.Append(sheet.Index).Append('|').Append(sheet.Name).AppendLine();

            foreach (ColumnSpan column in sheet.Columns)
            {
                digest.Append(column.Min).Append(':').Append(column.Max).Append(':')
                    .Append(column.WidthChars?.ToString("R", CultureInfo.InvariantCulture) ?? "-")
                    .AppendLine();
            }

            foreach (Row row in sheet.Rows)
            {
                digest.Append(row.Index1).Append(':')
                    .Append(row.HeightPt?.ToString("R", CultureInfo.InvariantCulture) ?? "-")
                    .AppendLine();

                foreach (Cell cell in row.Cells)
                {
                    digest.Append(cell.XfIndex?.ToString(CultureInfo.InvariantCulture) ?? "-").Append(':');

                    // The numbers a later stage measures with, and the text that decides how wide a
                    // column has to be — both parsed out of the package by this read.
                    digest.Append(cell.Value switch
                    {
                        Rendlio.Model.CellValue.Number number => number.Value.ToString("R", CultureInfo.InvariantCulture),
                        Rendlio.Model.CellValue.Text text => text.Value.ToString(),
                        Rendlio.Model.CellValue.Boolean boolean => boolean.Value ? "true" : "false",
                        _ => cell.Value.GetType().Name,
                    }).AppendLine();
                }
            }

            digest.Append(sheet.Print?.PageSetup?.ToString() ?? "-").AppendLine();
        }

        return digest.ToString();
    }

    [Fact]
    public void Phonetic_guides_of_the_strings_are_said_once_and_take_nothing_from_a_page()
    {
        // The guides stand in the strings of the workbook, and no cell or column of a sheet asks for them.
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureInput("PARSE/rich-text-escapes"), governor);
        var report = new ReportBuilder(IntakeMessages.Messages);

        WorkbookIntakeReader.Read(package, OpcPartGraph.Build(package, governor, report), governor, report);

        CompatibilityReport sealedReport = GraphRun.Seal(report);
        ReportWarning warning = sealedReport.Warnings.Single(
            static one => string.Equals(one.Code, ParseWarnings.PhoneticGuidePresent, StringComparison.Ordinal));
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Phonetic guide text present.");
        sealedReport.Features.Single(static one => string.Equals(one.Id, Features.F_PARSE_Phonetic, StringComparison.Ordinal))
            .Status.ShouldBe(FeatureStatus.Skipped);
    }

    [Fact]
    public void Guides_that_a_cell_asks_for_are_said_of_its_sheet_and_not_again_of_the_strings()
    {
        // The same workbook with one cell that shows its guide: a second entry would say that nothing is missing.
        using var workbook = new MemoryStream();
        workbook.Write(File.ReadAllBytes(RepoPaths.FixtureInput("PARSE/rich-text-escapes")));
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry("xl/worksheets/sheet1.xml").ShouldNotBeNull();
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            xml.ShouldContain("<c r=\"A1\" ", Case.Sensitive);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(entry.FullName).Open());
            writer.Write(xml.Replace("<c r=\"A1\" ", "<c r=\"A1\" ph=\"1\" ", StringComparison.Ordinal));
        }

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(workbook, governor);
        var report = new ReportBuilder(IntakeMessages.Messages);

        WorkbookIntakeReader.Read(package, OpcPartGraph.Build(package, governor, report), governor, report);

        CompatibilityReport sealedReport = GraphRun.Seal(report);
        sealedReport.Warnings.Single(static one => one.Code == ParseWarnings.PhoneticGuidePresent)
            .Severity.ShouldBe(WarningSeverity.Warn);
        sealedReport.Features.Single(static one => one.Id == Features.F_PARSE_Phonetic)
            .Status.ShouldBe(FeatureStatus.Unsupported);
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

    [Fact]
    public void The_report_free_read_of_every_workbook_this_repo_commits_records_or_refuses()
    {
        // WHAT THIS CATCHES THAT THE CENSUS ABOVE CANNOT, which is the reason it is a second row and
        // not more of the same. That one asks whether IntakeMessages can SPELL every code this
        // module's sources NAME: it sweeps identifiers, and its own comment calls itself an
        // over-approximation. Three shortfalls are invisible to it: a code raised through this
        // accumulator from below these readers, whose constant no source here names; a template
        // whose placeholders do not match the arguments its call site passes, which
        // WarningMessageTable.Format raises as a FormatException rather than the ArgumentException
        // the census's failure mode is; and — the one no census over IntakeMessages could ever see
        // — a table ReadWithoutReport itself passes that is narrower than the one being inspected.
        // ReportBuilder.Warn formats eagerly, so each of the three ends the read on whichever
        // workbook first diagnoses something, which for a harness is whichever corpus entry it
        // happens to be handed.
        //
        // So this is the same claim as behaviour, over every package the repo commits. Measured
        // 2026-11-22 on this tip: 184 workbooks, 166 read and 18 refused — 16
        // InvalidContainerException (the four CLI stubs, encrypted-cfb, legacy-xls-cfb, the XLSB
        // refusal and SEC's hostile bytes) and 2 ResourceLimitException (SEC/deep-xml,
        // SEC/ratio-bomb). Nothing else, on either form.
        List<string> undocumented = [];
        int read = 0;

        foreach (string workbook in CommittedWorkbooks)
        {
            Exception? failure = Record.Exception(
                () => FreeAt(FrontFixtureInventory.Absolute(workbook)));

            if (failure is null)
            {
                read++;
            }
            else if (failure is not ContainerGuardException)
            {
                undocumented.Add($"{workbook} -> {failure.GetType().Name}: {failure.Message}");
            }
        }

        // The claim, and FIRST because Shouldly stops at the first failing assertion: a table one
        // row short reddens the floors below too — it turns reads into refusals, so `read` drops —
        // and a run that reported "133 read, expected >150" would say nothing about which workbook
        // died of what. This assertion names every one of them.
        undocumented.ShouldBeEmpty(
            "FS-01 §3.1's report-free read owes its caller the refusals its own <exception> tags "
                + "name and nothing else. An ArgumentException here is a code IntakeMessages cannot "
                + "spell or a template it cannot fill, which ends FS-13 §3 step 4's probe on a "
                + "corpus entry instead of measuring it: "
                + string.Join(", ", undocumented));

        // Then the floors, and the second is the one that matters: a walk that reached only PARSE/
        // would sweep the front FS-01 commits under and miss the area the historical instance of
        // this defect was on. Deliberately under the measured numbers, so a fixture retired
        // elsewhere does not redden a row about message tables.
        CommittedWorkbooks.Count.ShouldBeGreaterThan(170, "184 workbooks were committed when this was written");
        CommittedWorkbooks
            .Select(static id => id.Split('/')[0])
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBeGreaterThan(10, "thirteen fixture areas commit a workbook");
        read.ShouldBeGreaterThan(150, "166 of them read on 2026-11-22; a sweep whose every row was "
            + "refused would satisfy the assertion above having read nothing at all");
    }

    [Theory]
    [MemberData(nameof(WarningWorkbooks))]
    public void A_table_short_of_a_code_the_read_raises_ends_it_naming_that_code(string fixture, string code)
    {
        // The floor under both rows above, because a sweep that comes back green over 184 workbooks
        // proves nothing until the failure it looked for is known to be reachable. Three committed
        // packages each drive an entry through the accumulator from a different reader of §3.1's
        // order, and against WarningMessageTable.Empty each read dies rather than dropping it.
        //
        // Measured shape, 2026-11-22:
        //   System.ArgumentException: Warning code 'W1017' has no message template. Add it to the
        //   owning FS module's code table. (Parameter 'code')
        //     at Rendlio.Report.WarningMessageTable.Format
        //     at Rendlio.Report.ReportBuilder.Warn
        //     at Rendlio.Ooxml.TypedCellValueReader.SharedString
        IntakeMessages.Messages.Contains(code).ShouldBeTrue(
            "this row's premise is that the module's own table carries the code; a code it does "
                + "not carry would make the throw below the census's failure, not this one's");

        ArgumentException died = Should.Throw<ArgumentException>(
            () => Reported(fixture, WarningMessageTable.Empty));

        // The code and not the sentence: which code was missing is the diagnostic's substance, and
        // pinning the wording would redden this row for a rephrasing that changed nothing.
        died.Message.ShouldContain(code);

        // And the control, which is what makes the throw attributable: the same read, the same
        // fixture, this module's own table — it records the entry and returns a model.
        Reported(fixture, IntakeMessages.Messages).Workbook.Sheets.ShouldNotBeEmpty();
    }

    /// <summary>
    /// Three committed workbooks that each drive an entry through the read, with the code each
    /// raises first — one per reader, so a table short for either side of the MODEL checkpoint is
    /// caught.
    /// </summary>
    /// <remarks>
    /// Discovered by reading, not chosen: each was measured to throw against
    /// <see cref="WarningMessageTable.Empty"/> and to read clean against
    /// <see cref="IntakeMessages.Messages"/>. <c>CF/dup-unique</c>, the fixture the parity theory
    /// above leads with, raises <b>no</b> entry at all — which is why that theory cannot stand in
    /// for this one.
    /// </remarks>
    public static TheoryData<string, string> WarningWorkbooks => new()
    {
        // TypedCellValueReader.SharedString, inside the per-sheet pass — after the checkpoint.
        { ValueFixtures.CellTypesAll, ParseWarnings.SharedStringIndexOutOfRange },

        // WorksheetReader's own cell pass, one frame out from the same walk.
        { ParseFixtures.WorksheetStream, ParseWarnings.CellOutsideSheetLimits },

        // StyleTableReader, which runs BEFORE the checkpoint — the front a table assembled for the
        // sheets alone would be short of.
        { StyleFixtures.AlignmentModel, ParseWarnings.UnknownEnumValue },
    };

    /// <summary>
    /// Every workbook the fixture tree commits, as <c>AREA/name/file.xlsx</c> ids in ordinal order.
    /// </summary>
    /// <remarks>
    /// <para><strong>Every area, and not <see cref="FrontFixtureInventory.Areas"/>' two.</strong>
    /// That inventory is FS-01's own front, and it is the right scope for an audit that reads a
    /// model member back against the generator beside it. It is the wrong scope for a message
    /// table: RE-1073's probe table was short of FS-01's <c>W2001</c> and the read it fed died on
    /// <c>CF/</c> workbooks, an area FS-01's front commits nothing under. A table is short for the
    /// whole tree at once or not at all, so the sweep is the whole tree.</para>
    /// <para><c>SEC/</c> is in deliberately. Its bytes are hostile and most are refused before a
    /// sheet is reached, which is the arm no well-formed workbook exercises: what the report-free
    /// form discards is the report, never the guards.</para>
    /// </remarks>
    private static List<string> CommittedWorkbooks { get; } = DiscoverWorkbooks();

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
    private static WorkbookIntake Free(string fixture) =>
        FreeAt(RepoPaths.FixtureInput(fixture));

    /// <summary>One workbook read through the report-free form, by path.</summary>
    /// <param name="path">The package.</param>
    /// <returns>The intake.</returns>
    /// <remarks>
    /// Taken by path rather than by fixture id because the sweep walks the tree and reaches a
    /// fixture's second and third workbooks, which <c>RepoPaths.FixtureInput</c> cannot name. A
    /// governor and a package per read, for the reason <see cref="Both"/>'s remarks give.
    /// </remarks>
    private static WorkbookIntake FreeAt(string path)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(path, governor);

        return WorkbookIntakeReader.ReadWithoutReport(package, governor);
    }

    /// <summary>One fixture read through the reporting form, against a table the caller chooses.</summary>
    /// <param name="fixture">The fixture id, <c>AREA/name</c>.</param>
    /// <param name="messages">The table the read's accumulator formats through.</param>
    /// <returns>The intake.</returns>
    /// <remarks>
    /// The <b>graph</b> is built against this module's own table whatever
    /// <paramref name="messages"/> is, so a narrowed one can only fail inside §3.1's read:
    /// <see cref="OpcPartGraph.Build"/> is FS-12 §3's walk and belongs to the caller, not to the
    /// sequence under test.
    /// </remarks>
    private static WorkbookIntake Reported(string fixture, WarningMessageTable messages)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureInput(fixture), governor);

        var graph = OpcPartGraph.Build(
            package,
            governor,
            new ReportBuilder(IntakeMessages.Messages));

        return WorkbookIntakeReader.Read(package, graph, governor, new ReportBuilder(messages));
    }

    /// <summary>Walks the fixture tree for <see cref="CommittedWorkbooks"/>.</summary>
    /// <returns>The ids, ordinal-sorted.</returns>
    private static List<string> DiscoverWorkbooks()
    {
        string fixtures = Path.Combine(RepoPaths.Root, "spec", "fixtures");
        List<string> inputs = [];

        foreach (string area in Directory.EnumerateDirectories(fixtures))
        {
            foreach (string directory in Directory.EnumerateDirectories(area))
            {
                // `input*` and the .xlsb exclusion are both FrontFixtureInventory's convention: a
                // fixture directory also holds its README and may hold an expected.ir.json, a
                // fixture whose subject is a second workbook names it `input-<what-it-varies>.xlsx`,
                // and a file actually named .xlsb is FS-01 §1.1 refusal bytes rather than a package
                // to read.
                foreach (string file in Directory
                    .EnumerateFiles(directory, "input*.xls*")
                    .Where(static path => !path.EndsWith(".xlsb", StringComparison.OrdinalIgnoreCase)))
                {
                    inputs.Add(
                        $"{Path.GetFileName(area)}/{Path.GetFileName(directory)}/{Path.GetFileName(file)}");
                }
            }
        }

        inputs.Sort(StringComparer.Ordinal);
        return inputs;
    }
}
