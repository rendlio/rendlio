using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>SEC/grid-explosion</c> — FS-12 §2 T18 and §5's <c>RENDLIO_MAX_GRID_ENTRIES</c> row: the
/// generated workbook through the real FS-01 front and the real <see cref="LayoutEngine"/>, refused
/// with W8114 at exit 4 before a grid of it exists.
/// </summary>
/// <remarks>
/// The fixture's contract is the common abort contract FS-12 §Fixtures states for every hostile
/// row — the right code, the right exit code, <c>result.status = "resource-limit"</c> — and the half
/// only a layout-stage fixture can state: <em>when</em> the run stopped. The refusal is asserted to
/// have fallen after FS-03 §4 decided the union's members and before §2–§3 built the first of their
/// grids, which is the property that makes a 2.6-billion-record workbook an instant test. The FS-12
/// §10 output half — no document, no <c>.rendlio-partial</c> — is the engine's protocol, cannot be
/// asserted from this assembly, and is written out in the fixture's README rather than silently
/// dropped.
/// </remarks>
public sealed class GridExplosionFixtureTests
{
    private const string Fixture = GridExplosionFixture.Id;

    /// <summary>The entries one member's grid materialises: its rows plus its one column.</summary>
    private const long EntriesPerMember = GridExplosionFixture.AreaRows + (long)GridExplosionFixture.AreaColumns;

    /// <summary>What every member resolves to: rows 1 to 1 048 576 of column A.</summary>
    private static readonly CellRange MemberRange = new(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 1));

    [Fact]
    public void The_fixture_directory_carries_the_generated_shape()
    {
        // FS-00 §11's layout for a generated fixture, the shape SEC/cells-cap set: a README and a
        // gen.json naming the parameters, and no input.xlsx — there are no bytes in the tree to keep
        // in step with anything.
        string directory = LayoutRepoPaths.Fixture(Fixture);

        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue();
        File.Exists(Path.Combine(directory, "gen.json")).ShouldBeTrue();
        File.Exists(LayoutRepoPaths.FixtureInput(Fixture)).ShouldBeFalse();
    }

    [Fact]
    public void The_gen_json_describes_the_fixture_the_generator_writes()
    {
        // For a generated fixture the gen.json *is* the fixture, so every field is held to the thing
        // it names rather than left as a literal — the discipline PageExplosionFixtureTests applies to
        // its sibling and CapFixtureTests to the CF cap fixtures.
        JsonObject gen = GenJson();

        gen["generator"]!.GetValue<string>().ShouldBe(typeof(GridExplosionFixture).FullName);
        gen["fixture"]!.GetValue<string>().ShouldBe(Fixture);
        gen["limit"]!.GetValue<string>()
            .ShouldBe(ResourceLimitRegistry.For(LimitKind.GridEntries).EnvironmentVariable);
        gen["warning"]!.GetValue<string>().ShouldBe(SecurityWarnings.GridEntriesExceeded);

        JsonObject parameters = gen["parameters"]!.AsObject();
        parameters.Select(static pair => pair.Key).Order(StringComparer.Ordinal)
            .ShouldBe(
            [
                "areaColumns", "areaCount", "areaRows", "defaultRowHeightPt", "lastUsedRow",
                "printArea", "zeroHeight",
            ]);
        parameters["printArea"]!.GetValue<string>().ShouldBe(GridExplosionFixture.Area);
        parameters["areaCount"]!.GetValue<int>().ShouldBe(GridExplosionFixture.AreaCount);
        parameters["areaRows"]!.GetValue<int>().ShouldBe(GridExplosionFixture.AreaRows);
        parameters["areaColumns"]!.GetValue<int>().ShouldBe(GridExplosionFixture.AreaColumns);
        parameters["lastUsedRow"]!.GetValue<int>().ShouldBe(GridExplosionFixture.LastUsedRow);
        parameters["zeroHeight"]!.GetValue<bool>().ShouldBeTrue();
        parameters["defaultRowHeightPt"]!.GetValue<double>().ShouldBe(GridExplosionFixture.DefaultRowHeightPt);

        // The member's extent is ECMA-376's, which is what "a whole column" means; the member count is
        // what the string cap admits, rounded down — one more member would still fit, but 2 500 is the
        // round number T18 states and the count the README derives its totals from.
        GridExplosionFixture.AreaRows.ShouldBe(CellRef.MaxRow);
        int textLength = (GridExplosionFixture.AreaCount * (GridExplosionFixture.AreaText.Length + 1)) - 1;
        textLength.ShouldBeLessThanOrEqualTo(ResourceLimits.Defaults.MaxStringLength);

        JsonObject expect = gen["expect"]!.AsObject();
        expect["warning"]!.GetValue<string>().ShouldBe(SecurityWarnings.GridEntriesExceeded);
        expect["status"]!.GetValue<string>().ShouldBe("resource-limit");
        expect["exitCode"]!.GetValue<int>().ShouldBe(4);
    }

    [Fact]
    public void The_generated_workbook_parses_clean_and_its_print_area_is_the_union()
    {
        // Hostile in exactly one way. Every FS-12 §5 parse-time guard passed — the string cap
        // included, which is the one bound the name's text is under — and nothing about the package
        // earned a warning of any severity, so what the layout stage refuses it for is the only thing
        // wrong with it.
        byte[] container = GridExplosionFixture.Workbook();
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);

        parse.ParseReport.Warnings.ShouldBeEmpty();

        Sheet sheet = parse.Workbook.Sheets.ShouldHaveSingleItem();
        sheet.Name.ShouldBe(GridExplosionFixture.SheetName);

        // Two cells, at the two ends of column A — the shape RE-1146 made load-bearing. FS-01 §3's
        // used range is therefore the whole column, which is what leaves FS-03 §4.1's whole-axis clip
        // nothing to take off a member. On the one-cell sheet this fixture used to carry, every member
        // would clip to A1:A1 and the union would cost 5 000 grid entries instead of 2.6 billion.
        sheet.Rows.Select(static row => row.Cells.ShouldHaveSingleItem().Ref)
            .ShouldBe([new CellRef(1, 1), new CellRef(CellRef.MaxRow, 1)]);
        SheetExtent.Of(sheet).ShouldBe(MemberRange);
        sheet.Format.ZeroHeight.ShouldBeTrue();
        sheet.Format.DefaultRowHeightPt.ShouldBe(GridExplosionFixture.DefaultRowHeightPt);

        DefinedName name = parse.Workbook.DefinedNames.ShouldHaveSingleItem();
        name.Name.ShouldBe(DefinedName.PrintArea);
        name.LocalSheetId.ShouldBe(0);
        name.Text.ShouldBe(GridExplosionFixture.PrintAreaText);
        name.Text.Length.ShouldBe(32_499);
        name.Text.Length.ShouldBeLessThanOrEqualTo(ResourceLimits.Defaults.MaxStringLength);
        name.IsReferenceUnion.ShouldBeTrue();

        name.Areas.Count.ShouldBe(GridExplosionFixture.AreaCount);
        name.Areas.ShouldAllBe(static area => area.Kind == NameAreaKind.ColumnRange && area.Range == MemberRange);
    }

    [Fact]
    public void One_member_alone_is_one_page_so_the_page_cap_admits_the_whole_union()
    {
        // The premise, measured on the real parse: FS-03 §3.1 hides every row the file does not
        // state, so §6.3 never closes a band and one member is one page — behind which the grid
        // carried a million hidden rows. 2 500 members are 2 500 pages, inside RENDLIO_MAX_PAGES,
        // which is what makes T18 a different threat from T17 and this fixture a different fixture.
        byte[] container = GridExplosionFixture.Workbook();
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);
        DefinedName union = parse.Workbook.DefinedNames.Single();
        WorkbookModel oneMember = parse.Workbook with
        {
            DefinedNames = [union with { Text = GridExplosionFixture.AreaText, Areas = [union.Areas[0]] }],
        };
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);

        LayoutResult result = new LayoutEngine(LayoutEngineRun.Inputs(parse, container, text))
            .Layout(oneMember, LayoutEngineRun.Options, builder);

        result.Ir.Pages.Count.ShouldBe(1);
        result.PageMaps.ShouldBe([new SheetPageMap(0, GridExplosionFixture.SheetName, Printed: true, PageCount: 1)]);
        LayoutReport.Seal(builder).Feature(Features.F_LAY_RowHidden, FeatureStatus.Rendered)!.Count
            .ShouldBe(GridExplosionFixture.AreaRows - 2);

        (GridExplosionFixture.AreaCount * result.Ir.Pages.Count)
            .ShouldBeLessThanOrEqualTo(ResourceLimits.Defaults.MaxPages);
    }

    [Fact]
    public void The_fixture_is_refused_with_W8114_at_exit_4_before_a_grid_exists()
    {
        byte[] container = GridExplosionFixture.Workbook();
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(() =>
            new LayoutEngine(LayoutEngineRun.Inputs(parse, container, text))
                .Layout(parse.Workbook, LayoutEngineRun.Options, builder));

        refusal.Kind.ShouldBe(LimitKind.GridEntries);
        refusal.Fault.Code.ShouldBe(SecurityWarnings.GridEntriesExceeded);
        refusal.Fault.Code.ShouldBe(ResourceLimitRegistry.For(LimitKind.GridEntries).WarningCode);
        refusal.Fault.Severity.ShouldBe(WarningSeverity.Error);
        refusal.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        refusal.Fault.ExitCode.ShouldBe(4);

        // The total quoted is what the union's grids would have materialised, derived here from the
        // generator's own constants rather than read back from the engine: one record per row and
        // one per column of every member. It is past int.MaxValue, which is the arithmetic the budget
        // exists to get right.
        long expected = GridExplosionFixture.AreaCount * EntriesPerMember;
        expected.ShouldBe(2_621_442_500L);
        expected.ShouldBeGreaterThan(int.MaxValue);
        refusal.Message.ShouldBe(string.Create(
            CultureInfo.InvariantCulture,
            $"W8114: Print-area grids total {expected} rows and columns; limit is {ResourceLimits.Defaults.MaxGridEntries} (RENDLIO_MAX_GRID_ENTRIES)"));

        // The refusal fell between §4 and §2–§3: every member's rectangle is on the record, and no
        // grid was built — SheetGridBuilder records one hidden-row occurrence per hidden row of a grid
        // it builds, and there is none — so nothing claims work the run did not do.
        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry decided = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!;
        decided.Count.ShouldBe(GridExplosionFixture.AreaCount);
        decided.Locations.Distinct().ShouldBe([ReportLocation.ForCell(GridExplosionFixture.SheetName, "A1:A1048576")]);
        report.Feature(Features.F_LAY_RowHidden, FeatureStatus.Rendered).ShouldBeNull();
        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered).ShouldBeNull();
        report.Feature(Features.F_LAY_PageOrder, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void The_report_an_operator_reads_names_the_code_the_count_and_the_knob()
    {
        // FS-12 §10.4: the report survives the refusal and names the limit, its configured value and
        // the measured one. The engine's protocol records the fault the exception carries; this is
        // what that record reads as on the serialised form an operator or a machine consumer sees.
        ResourceLimitException refusal = Refuse(ResourceLimits.Defaults);

        var builder = new ReportBuilder(SecurityWarnings.Messages);
        refusal.Fault.Report(builder);
        string json = CompatibilityReportSerializer.ToJson(builder.Build(Envelope(TerminalCondition.ResourceLimit)));

        json.ShouldContain("\"code\": \"W8114\"");
        json.ShouldContain("\"severity\": \"error\"");
        json.ShouldContain("\"status\": \"resource-limit\"");
        json.ShouldContain("\"exitCode\": 4");
        json.ShouldContain("Print-area grids total 2621442500 rows and columns; limit is 10000000 (RENDLIO_MAX_GRID_ENTRIES)");
    }

    [Fact]
    public void A_raised_cap_the_fixture_still_breaches_is_the_cap_the_message_names()
    {
        // The override path: the meter reads the record the engine was built over, so the number the
        // message quotes moves with the row. Raised to a value the workbook is still far past —
        // raising it past 2.6 billion would build the grids this fixture exists to refuse.
        Refuse(ResourceLimits.Defaults with { MaxGridEntries = 1_000_000_000L })
            .Message.ShouldEndWith("; limit is 1000000000 (RENDLIO_MAX_GRID_ENTRIES)");
    }

    [Fact]
    public void The_generator_is_deterministic_small_and_packs_stored()
    {
        byte[] first = GridExplosionFixture.Workbook();

        // The same parameters produce the same bytes on any machine.
        first.ShouldBe(GridExplosionFixture.Workbook());

        // Small enough to commit — the defined name is 32 KB of the package — and generated anyway:
        // the argument is the README's, and it is the one SEC/page-explosion makes.
        first.Length.ShouldBeLessThan(64 * 1024);

        // Packed stored (spec/fixtures/README.md): every local file header declares method 0, so the
        // bytes are a function of their content and not of the runtime that packed them.
        int headers = 0;
        for (int at = 0; at + 10 <= first.Length; at++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(first.AsSpan(at, 4)) == 0x04034B50)
            {
                BinaryPrimitives.ReadUInt16LittleEndian(first.AsSpan(at + 8, 2)).ShouldBe((ushort)0);
                headers++;
            }
        }

        headers.ShouldBe(6);
    }

    [Fact]
    public void FS_12_and_FS_03_publish_the_row_this_fixture_exercises()
    {
        // The places a reader arrives from: FS-12's threat model, registry, warning table and fixture
        // table, and the two FS-03 sections the vector runs through — §4.1, which admits the union,
        // and §6.3, whose grid the cap bounds. A row present in the code and absent from any of them
        // is a limit nobody can look up.
        string fs12 = RepoPaths.Text("docs/FS/FS-12-security-hostile-files.md");
        fs12.ShouldContain("| `RENDLIO_MAX_GRID_ENTRIES` |");
        fs12.ShouldContain(
            "| W8114 | error | \"Print-area grids total {n} rows and columns; limit is {max} (RENDLIO_MAX_GRID_ENTRIES)\" |");
        fs12.ShouldContain("| SEC-grid-explosion (generated) |");
        fs12.ShouldContain("| T18 | Grid explosion |");

        string fs03 = RepoPaths.Text("docs/FS/FS-03-layout-print.md");
        string pagination = Section(fs03, "### 6.3 Automatic pagination algorithm", "### 6.4 ");
        pagination.ShouldContain("`RENDLIO_MAX_GRID_ENTRIES`");
        pagination.ShouldContain("W8114");
        Section(fs03, "### 4.1 Print areas", "### 4.2 ").ShouldContain("`RENDLIO_MAX_GRID_ENTRIES`");
    }

    private static string Section(string document, string heading, string nextHeading)
    {
        int start = document.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);
        int end = document.IndexOf(nextHeading, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, nextHeading);
        return document[start..end];
    }

    private static ResourceLimitException Refuse(ResourceLimits limits)
    {
        byte[] container = GridExplosionFixture.Workbook();
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);

        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        return Should.Throw<ResourceLimitException>(() =>
            new LayoutEngine(LayoutEngineRun.Inputs(parse, container, text) with { Limits = limits })
                .Layout(parse.Workbook, LayoutEngineRun.Options, builder));
    }

    private static JsonObject GenJson()
    {
        using FileStream stream = File.OpenRead(Path.Combine(LayoutRepoPaths.Fixture(Fixture), "gen.json"));
        return JsonNode.Parse(stream)!.AsObject();
    }

    private static ReportEnvelope Envelope(TerminalCondition terminal) => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.xlsx"),
        new JsonObject(),
        ReportMode.Convert,
        0,
        FormulaReport.None,
        Timings.Zero,
        terminal);
}
