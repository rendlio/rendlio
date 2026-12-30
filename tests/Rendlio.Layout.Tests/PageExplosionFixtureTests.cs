using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>SEC/page-explosion</c> — FS-12 §2 T17 and §5's <c>RENDLIO_MAX_PAGES</c> row: the generated
/// workbook through the real FS-01 front and the real <see cref="LayoutEngine"/>, refused with
/// W8113 at exit 4 before a page of it exists.
/// </summary>
/// <remarks>
/// The fixture's contract is the common abort contract FS-12 §Fixtures states for every hostile
/// row — the right code, the right exit code, <c>result.status = "resource-limit"</c> — and the
/// half no parse-time fixture can state: <em>when</em> the run stopped. The refusal is asserted to
/// have fallen after FS-03 §4 decided the area and before §6.4 emitted a page of it, which is the
/// property that makes a 38-million-page workbook a sub-second test. The FS-12 §10 output half —
/// no document, no <c>.rendlio-partial</c> — is the engine's protocol, cannot be asserted from this
/// assembly, and is written out in the fixture's README rather than silently dropped.
/// </remarks>
public sealed class PageExplosionFixtureTests
{
    private const string Fixture = PageExplosionFixture.Id;

    /// <summary>
    /// FS-03 §5.1's default paper (Letter portrait, 612 × 792 pt) with §5.4's default margins (0.7 in
    /// left and right, 0.75 in top and bottom): the printable body <c>LayoutEngineTests</c> pins at
    /// (50.4, 54.0).
    /// </summary>
    private const double PrintableWidthPt = 612.0 - (2 * 50.4) - OnPaper.ReservePt;

    private const double PrintableHeightPt = 792.0 - (2 * 54.0) - OnPaper.ReservePt;

    /// <summary>
    /// FS-03 §2.3: what a sheet stating neither <c>defaultColWidth</c> nor <c>baseColWidth</c> gets
    /// (<c>LAY/col-default-base</c>).
    /// </summary>
    private const double DefaultColumnWidthPt = OnPaper.DefaultColumnPt;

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
        // it names rather than left as a literal — the discipline CapFixtureTests applies to the CF
        // cap fixtures and ScaleFixtureTests to the SEC scale fixtures.
        JsonObject gen = GenJson();

        gen["generator"]!.GetValue<string>().ShouldBe(typeof(PageExplosionFixture).FullName);
        gen["fixture"]!.GetValue<string>().ShouldBe(Fixture);
        gen["limit"]!.GetValue<string>()
            .ShouldBe(ResourceLimitRegistry.For(LimitKind.Pages).EnvironmentVariable);
        gen["warning"]!.GetValue<string>().ShouldBe(SecurityWarnings.PagesExceeded);

        JsonObject parameters = gen["parameters"]!.AsObject();
        parameters.Select(static pair => pair.Key).Order(StringComparer.Ordinal)
            .ShouldBe(["defaultRowHeightPt", "printArea", "printAreaColumns", "printAreaRows"]);
        parameters["printArea"]!.GetValue<string>().ShouldBe(PageExplosionFixture.PrintArea);
        parameters["printAreaColumns"]!.GetValue<int>().ShouldBe(PageExplosionFixture.PrintAreaColumns);
        parameters["printAreaRows"]!.GetValue<int>().ShouldBe(PageExplosionFixture.PrintAreaRows);
        parameters["defaultRowHeightPt"]!.GetValue<double>().ShouldBe(PageExplosionFixture.DefaultRowHeightPt);

        // The two extents are ECMA-376's, which is what "the whole addressable sheet" means.
        PageExplosionFixture.PrintAreaColumns.ShouldBe(CellRef.MaxColumn);
        PageExplosionFixture.PrintAreaRows.ShouldBe(CellRef.MaxRow);

        JsonObject expect = gen["expect"]!.AsObject();
        expect["warning"]!.GetValue<string>().ShouldBe(SecurityWarnings.PagesExceeded);
        expect["status"]!.GetValue<string>().ShouldBe("resource-limit");
        expect["exitCode"]!.GetValue<int>().ShouldBe(4);
    }

    [Fact]
    public void The_generated_workbook_parses_clean_and_its_print_area_is_the_whole_sheet()
    {
        // Hostile in exactly one way. Every FS-12 §5 parse-time guard passed — the parse returned a
        // model rather than a ResourceLimitException — and nothing about the package earned a
        // warning of any severity, so what the layout stage refuses it for is the only thing wrong
        // with it.
        byte[] container = PageExplosionFixture.Workbook();
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);

        parse.ParseReport.Warnings.ShouldBeEmpty();

        Sheet sheet = parse.Workbook.Sheets.ShouldHaveSingleItem();
        sheet.Name.ShouldBe(PageExplosionFixture.SheetName);
        sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem().Ref.ShouldBe(new CellRef(1, 1));
        sheet.Format.DefaultRowHeightPt.ShouldBe(PageExplosionFixture.DefaultRowHeightPt);

        DefinedName name = parse.Workbook.DefinedNames.ShouldHaveSingleItem();
        name.Name.ShouldBe(DefinedName.PrintArea);
        name.LocalSheetId.ShouldBe(0);
        name.Text.ShouldBe(PageExplosionFixture.PrintAreaText);
        name.IsReferenceUnion.ShouldBeTrue();

        NameArea area = name.Areas.ShouldHaveSingleItem();
        area.Kind.ShouldBe(NameAreaKind.Rectangle);
        area.Range.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, CellRef.MaxColumn)));
    }

    [Fact]
    public void The_fixture_is_refused_with_W8113_at_exit_4_before_a_page_exists()
    {
        byte[] container = PageExplosionFixture.Workbook();
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(container);
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(() =>
            new LayoutEngine(LayoutEngineRun.Inputs(parse, container, text))
                .Layout(parse.Workbook, LayoutEngineRun.Options, builder));

        refusal.Kind.ShouldBe(LimitKind.Pages);
        refusal.Fault.Code.ShouldBe(SecurityWarnings.PagesExceeded);
        refusal.Fault.Code.ShouldBe(ResourceLimitRegistry.For(LimitKind.Pages).WarningCode);
        refusal.Fault.Severity.ShouldBe(WarningSeverity.Error);
        refusal.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        refusal.Fault.ExitCode.ShouldBe(4);

        // The count quoted is the cross product §6.3 would have emitted, derived here from FS-03's
        // own defaults rather than read back from the engine: ten 48-pt columns to a strip and
        // forty-five 15-pt rows to a band on Letter, over the whole addressable sheet.
        long expected = ExpectedPages();
        expected.ShouldBe(40_628_331L);
        refusal.Message.ShouldBe(string.Create(
            CultureInfo.InvariantCulture,
            $"W8113: Pagination reached {expected} pages; limit is {ResourceLimits.Defaults.MaxPages} (RENDLIO_MAX_PAGES)"));

        // The refusal fell between §6.3 and §6.4: §4's decision is on the record and §6's emission
        // is not, so nothing claims pages that were never built.
        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForCell(PageExplosionFixture.SheetName, "A1:XFD1048576")]);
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

        json.ShouldContain("\"code\": \"W8113\"");
        json.ShouldContain("\"severity\": \"error\"");
        json.ShouldContain("\"status\": \"resource-limit\"");
        json.ShouldContain("\"exitCode\": 4");
        json.ShouldContain("Pagination reached 40628331 pages; limit is 10000 (RENDLIO_MAX_PAGES)");
    }

    [Fact]
    public void A_raised_cap_the_fixture_still_breaches_is_the_cap_the_message_names()
    {
        // The override path: the meter reads the record the engine was built over, so the number the
        // message quotes moves with the row. Raised to a value the workbook is still far past —
        // raising it past 38 million would allocate the pages this fixture exists to refuse.
        Refuse(ResourceLimits.Defaults with { MaxPages = 1_000_000 })
            .Message.ShouldEndWith("; limit is 1000000 (RENDLIO_MAX_PAGES)");
    }

    [Fact]
    public void The_generator_is_deterministic_small_and_packs_stored()
    {
        byte[] first = PageExplosionFixture.Workbook();

        // The same parameters produce the same bytes on any machine.
        first.ShouldBe(PageExplosionFixture.Workbook());

        // Small enough to commit, and generated anyway: the argument is the README's, and it is the
        // one SEC/cells-cap makes — the parameter is the fixture.
        first.Length.ShouldBeLessThan(8 * 1024);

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
        // The three places a reader arrives from: FS-12's registry, its warning table and its
        // fixture table, and FS-03 §6.3, whose algorithm the cap bounds. A row present in the code
        // and absent from any of them is a limit nobody can look up.
        string fs12 = RepoPaths.Text("docs/FS/FS-12-security-hostile-files.md");
        fs12.ShouldContain("| `RENDLIO_MAX_PAGES` |");
        fs12.ShouldContain("| W8113 | error | \"Pagination reached {n} pages; limit is {max} (RENDLIO_MAX_PAGES)\" |");
        fs12.ShouldContain("| SEC-page-explosion (generated) |");
        fs12.ShouldContain("| T17 | Page-count explosion |");

        string fs03 = RepoPaths.Text("docs/FS/FS-03-layout-print.md");
        int start = fs03.IndexOf("### 6.3 Automatic pagination algorithm", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0);
        int end = fs03.IndexOf("### 6.4 ", start, StringComparison.Ordinal);
        string section = fs03[start..end];
        section.ShouldContain("`RENDLIO_MAX_PAGES`");
        section.ShouldContain("W8113");
    }

    /// <summary>
    /// The pages FS-03 §6.3 cuts the fixture's area into: <c>ceil(columns / columnsPerStrip) ×
    /// ceil(rows / rowsPerBand)</c>, each divisor the largest count of default-sized entries whose
    /// extents fit the printable body (steps 2–3, 6).
    /// </summary>
    private static long ExpectedPages()
    {
        int columnsPerStrip = (int)Math.Floor(PrintableWidthPt / DefaultColumnWidthPt);
        int rowsPerBand = (int)Math.Floor(PrintableHeightPt / OnPaper.LinePt);

        columnsPerStrip.ShouldBe(9);
        rowsPerBand.ShouldBe(47);

        long strips = CeilingDivide(PageExplosionFixture.PrintAreaColumns, columnsPerStrip);
        long bands = CeilingDivide(PageExplosionFixture.PrintAreaRows, rowsPerBand);

        strips.ShouldBe(1_821L);
        bands.ShouldBe(22_311L);
        return strips * bands;
    }

    private static long CeilingDivide(long numerator, long denominator) =>
        (numerator + denominator - 1) / denominator;

    private static ResourceLimitException Refuse(ResourceLimits limits)
    {
        byte[] container = PageExplosionFixture.Workbook();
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
