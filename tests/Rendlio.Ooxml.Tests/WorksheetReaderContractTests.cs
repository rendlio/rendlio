using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The contract around <see cref="WorksheetReader.Read"/> and <see cref="UsedRangeBudget"/> rather
/// than the FS-01 §3 rules inside them: the public entry point itself, the argument guards both
/// types document, the host cancellation <see cref="WorksheetReader.Read"/> promises to observe,
/// the ambient culture neither may read, and the one placement rule §3's element list implies.
/// </summary>
/// <remarks>
/// Companion to <see cref="WorkbookReaderContractTests"/>, and split from
/// <c>WorksheetReaderTests</c> for the same reason that file is split from the fixture tests: what
/// is asserted here is the surface a consumer of the package holds, not the parse behind it.
/// <c>WorksheetReaderTests</c> reaches the reader through <c>WorksheetReader.ReadContent</c>,
/// which is internal — so without this file the only <b>public</b> member this WI adds to
/// <c>Rendlio.Ooxml</c> would be called by nothing at all.
/// </remarks>
public sealed class WorksheetReaderContractTests
{
    [Fact]
    public void Read_rejects_null_arguments()
    {
        using var f = Fixture.Open("<sheetData/>");

        Should.Throw<ArgumentNullException>(() =>
                WorksheetReader.Read(null!, f.Graph, f.Governor, f.Report, f.Budget, f.Sheet, f.Part))
            .ParamName.ShouldBe("package");
        Should.Throw<ArgumentNullException>(() =>
                WorksheetReader.Read(f.Package, null!, f.Governor, f.Report, f.Budget, f.Sheet, f.Part))
            .ParamName.ShouldBe("graph");
        Should.Throw<ArgumentNullException>(() =>
                WorksheetReader.Read(f.Package, f.Graph, null!, f.Report, f.Budget, f.Sheet, f.Part))
            .ParamName.ShouldBe("governor");
        Should.Throw<ArgumentNullException>(() =>
                WorksheetReader.Read(f.Package, f.Graph, f.Governor, null!, f.Budget, f.Sheet, f.Part))
            .ParamName.ShouldBe("report");
        Should.Throw<ArgumentNullException>(() =>
                WorksheetReader.Read(f.Package, f.Graph, f.Governor, f.Report, null!, f.Sheet, f.Part))
            .ParamName.ShouldBe("budget");
        Should.Throw<ArgumentNullException>(() =>
                WorksheetReader.Read(f.Package, f.Graph, f.Governor, f.Report, f.Budget, null!, f.Part))
            .ParamName.ShouldBe("sheet");
        Should.Throw<ArgumentNullException>(() =>
                WorksheetReader.Read(f.Package, f.Graph, f.Governor, f.Report, f.Budget, f.Sheet, null!))
            .ParamName.ShouldBe("part");

        // Every guard refused before anything was read, so the budget is untouched.
        f.Budget.Committed.ShouldBe(0);
    }

    [Fact]
    public void The_public_read_fills_in_the_sheet_and_spends_the_workbook_budget()
    {
        // The whole of what §4.1 says this member returns — "the same sheet with its format,
        // columns, rows and RTL flag filled in" — plus the FS-12 §5 side effect that is not on the
        // return value at all. Everything else in this assembly's tests goes through the internal
        // ReadContent, so this is the only assertion that the shipped signature works.
        using var f = Fixture.Open(
            """<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr><sheetViews><sheetView rightToLeft="1"/></sheetViews><sheetFormatPr defaultRowHeight="15.75"/><cols><col min="1" max="2" width="20.25"/></cols><sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="3"><c r="B3"><v>2</v></c></row></sheetData>""");

        Sheet sheet = WorksheetReader.Read(f.Package, f.Graph, f.Governor, f.Report, f.Budget, f.Sheet, f.Part);

        sheet.Name.ShouldBe("Sheet1");
        sheet.RightToLeft.ShouldBeTrue();
        sheet.Format.DefaultRowHeightPt.ShouldBe(15.75);
        sheet.Columns.ShouldHaveSingleItem().Max.ShouldBe(2);
        sheet.Rows.Select(static row => row.Index1).ShouldBe([1, 3]);

        // A1..B3 is the extent the cells span (§3), and the budget is the workbook's, so the read
        // has to have left it spent — a Read that computed the used range and never committed it
        // would let a fifty-sheet workbook walk past the cap one sheet at a time.
        f.Budget.Committed.ShouldBe(6);
    }

    [Fact]
    public void A_host_cancellation_is_observed_inside_the_read()
    {
        // FS-12 §9, and the <exception> Read documents. The package is opened under a live
        // governor and only the read is handed the cancelled one, so the throw cannot come from
        // the container walk or the graph build.
        //
        // What it pins, stated exactly: that *some* checkpoint inside the pass observes the host
        // token, not which one. Measured by mutation — with both the row cadence and the
        // end-of-part checkpoint removed this goes red, so nothing PartReader or GuardedXml does
        // on this path would have caught it; with only the row cadence removed it still passes,
        // because the end-of-part checkpoint is the backstop the pass keeps for a workbook of ten
        // thousand tiny sheets. The cadence's own positions are
        // WorksheetReaderTests.The_row_loop_takes_one_checkpoint_every_thousand_rows.
        using var f = Fixture.Open(Rows(2 * ResourceGovernor.RowCheckpointInterval));
        using var cancellation = new CancellationTokenSource();
        using var cancelled = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);
        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() =>
            WorksheetReader.Read(f.Package, f.Graph, cancelled, f.Report, f.Budget, f.Sheet, f.Part));

        // And nothing was committed: a run the host stopped must not leave the workbook total
        // holding a sheet that was never finished.
        f.Budget.Committed.ShouldBe(0);
    }

    [Fact]
    public void The_budget_refuses_a_negative_limit_and_a_negative_spend()
    {
        // The three guards UsedRangeBudget documents. A negative anywhere in this accounting is a
        // caller bug that would otherwise buy back cap the workbook has already spent.
        Should.Throw<ArgumentOutOfRangeException>(static () => new UsedRangeBudget(-1))
            .ParamName.ShouldBe("limit");
        Should.Throw<ArgumentNullException>(static () => UsedRangeBudget.For(null!))
            .ParamName.ShouldBe("limits");

        var budget = new UsedRangeBudget(10);
        Should.Throw<ArgumentOutOfRangeException>(() => budget.Verify(-1)).ParamName.ShouldBe("cells");
        Should.Throw<ArgumentOutOfRangeException>(() => budget.Commit(-1)).ParamName.ShouldBe("cells");
        Should.Throw<ArgumentOutOfRangeException>(static () => UsedRangeBudget.Extent(-1, 1))
            .ParamName.ShouldBe("rows");
        Should.Throw<ArgumentOutOfRangeException>(static () => UsedRangeBudget.Extent(1, -1))
            .ParamName.ShouldBe("columns");

        budget.Committed.ShouldBe(0);
        budget.Limit.ShouldBe(10);
    }

    [Fact]
    public void The_extent_widens_to_long_before_it_multiplies()
    {
        // The whole grid is 2^34 cells — four bits past an int — so a multiply done in int would
        // wrap to 0 and hand the largest possible sheet an empty bill. The type's own remark says
        // this; nothing measured it.
        UsedRangeBudget.Extent(CellRef.MaxRow, CellRef.MaxColumn).ShouldBe(17_179_869_184L);
        UsedRangeBudget.Extent(0, 0).ShouldBe(0);
        UsedRangeBudget.Extent(1, 1).ShouldBe(1);
    }

    [Fact]
    public void A_cell_reference_whose_row_disagrees_with_its_row_element_keeps_the_row_element()
    {
        // FS-01 OPEN-23 (c), pinned rather than endorsed. §3 nests cells inside a `row`, so the
        // row index is the parent's and only the column comes from `c/@r`; a `c r="B7"` inside
        // `<row r="3">` therefore lands at B3. The alternative — trusting the cell's own row —
        // moves data into a row the file never opened, and Row.Index1 would stop meaning what
        // §4.1 says it means. Settling OPEN-23 (c) has to change this test on purpose.
        WorksheetRunResult run = Run("""<sheetData><row r="3"><c r="B7"><v>1</v></c></row></sheetData>""");

        Row row = run.Only.Sheet.Rows.ShouldHaveSingleItem();
        row.Index1.ShouldBe(3);
        row.Cells.ShouldHaveSingleItem().Ref.ShouldBe(new CellRef(3, 2));

        // Silent, deliberately: the cell renders, at the only address §3's nesting gives it.
        run.Has(ParseWarnings.CellOutsideSheetLimits).ShouldBeFalse();
        run.Has(ParseWarnings.OutOfOrderRowsOrCells).ShouldBeFalse();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_whole_report_reads_the_same_under_a_hostile_culture(string culture)
    {
        // FS-00 §3 R4 and FS-01 §7: parsing is a pure function of the input bytes, and the ambient
        // culture is not one of them. WorksheetStreamFixtureTests already compares the *model*
        // across cultures; this is the other half — every warning message, every feature location
        // and the exit code — which is where this reader does its own formatting: the A1 reference
        // W1016 quotes for a cell the file never spelled, the `N:N` a superseded row is located by,
        // and FS-12's "Used range totals {0} cells" total.
        //
        // The body reaches all of them at once: an out-of-grid row (W1016), a malformed attribute
        // (W2010), out-of-order rows (W1030 + approximated), a superseded row declaration, and an
        // implicit column counter that runs off the grid.
        string invariant = Report(HostileBody);
        InCulture(culture, () => Report(HostileBody).ShouldBe(invariant));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_used_range_refusal_quotes_its_totals_without_the_ambient_separators(string culture)
    {
        // Two things, and the first is the one with teeth today. `A_used_range_past_the_cap_is_W8108_at_exit_4`
        // asserts the message `ShouldContain("12")` and `ShouldContain("11")` — both of which the
        // single substring "12000" satisfies on its own, so the measured total and the cap that
        // refused it are not actually pinned apart. This spells the whole message, which is FS-12
        // §10.4's contract.
        //
        // The culture half is honestly a net rather than a trap: `WarningMessageTable.Format`
        // already composes through `CultureInfo.InvariantCulture`, and a `long` written with the
        // default "G" format carries no group separator under any culture, so nothing here can go
        // red today. It goes red the day an argument is pre-formatted by its caller, or a template
        // gains an "N0" — which is exactly when a machine-readable report would start saying
        // "12.000".
        const string Body =
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="4000"><c r="C4000"><v>2</v></c></row></sheetData>""";

        string Message() => Run(Body, ResourceLimits.Defaults with { MaxUsedRangeCells = 11 })
            .Warning(SecurityWarnings.UsedRangeCellsExceeded).Message;

        Message().ShouldBe("Used range totals 12000 cells; limit is 11 (RENDLIO_MAX_CELLS)");
        InCulture(culture, () => Message().ShouldBe("Used range totals 12000 cells; limit is 11 (RENDLIO_MAX_CELLS)"));
    }

    [Theory]

    // Every element below is one FS-01 §3 lists as a child of `worksheet`, written instead as a
    // child of one of the three elements the pass walks into — `sheetPr`, `sheetViews`, `cols`.
    // The names are the case labels of WorksheetReader.Dispatch's own switch.
    [InlineData("sheetPr", "sheetData", """<sheetPr><sheetData><row r="1"><c r="A1"><v>7</v></c></row></sheetData></sheetPr>""")]
    [InlineData("cols", "sheetData", """<cols><sheetData><row r="1"><c r="A1"><v>7</v></c></row></sheetData></cols>""")]
    [InlineData("sheetViews", "col", """<sheetViews><col min="1" max="3" width="99"/></sheetViews>""")]
    [InlineData("cols", "sheetFormatPr", """<sheetFormatPr defaultRowHeight="15"/><cols><sheetFormatPr defaultRowHeight="200"/></cols>""")]
    [InlineData("cols", "pageSetUpPr", """<cols><pageSetUpPr fitToPage="1"/></cols>""")]
    [InlineData("sheetViews", "drawing", """<sheetViews><drawing r:id="rIdX"/></sheetViews>""")]
    [InlineData("sheetViews", "legacyDrawing", """<sheetViews><legacyDrawing r:id="rIdX"/></sheetViews>""")]
    public void An_element_FS_01_places_on_the_worksheet_is_not_read_from_inside_another_element(
        string parent,
        string element,
        string body)
    {
        // The rule the pass states for itself, applied to the pass's own elements. `Dispatch`'s
        // default arm reads: "§3's document-order list is a list of the worksheet's *own*
        // children, so an element is only claimed for a sibling module at that depth … Everything
        // else … is consumed whole rather than walked into, so its children can never be read as
        // the sheet's." That guard is on the default arm only, so the named cases above still
        // match on local name at any depth — and `sheetPr`, `sheetViews` and `cols` are walked
        // into (they must be: `pageSetUpPr`, `sheetView` and `col` are their children), so
        // anything nested in one of them reaches `Dispatch` at depth 2 and is taken as the
        // sheet's own.
        //
        // The half the round-2 review closed was the mirror image of this one — a `sheetView`'s
        // `extLst` handed to the *sibling* module that owns the sheet's `extLst`. That one is
        // latent, because no owner acts on it yet. This one is not: the sheet's rows, column
        // spans, format defaults, print flag and drawing relationship all come back changed by
        // markup §3 does not put there, and FS-03 §14 and FS-05 consume the last of those.
        //
        // Depths are what a fix would key on and they hold through the §2.3 filter at both
        // levels — measured on the MC-filtered reader: an `mc:Fallback/sheetData` at the top level
        // reports depth 1, and a `cols/mc:Fallback/col` or `sheetViews/mc:Fallback/sheetView`
        // reports depth 2, exactly as the unwrapped markup does.
        WorksheetRunResult run = Run(body + "<sheetData/>");
        WorksheetContent content = run.Only;

        string read = string.Join(
            ", ",
            new[]
            {
                content.Sheet.Rows.Count > 0 ? $"{content.Sheet.Rows.Count} row(s)" : null,
                content.Sheet.Columns.Count > 0 ? $"{content.Sheet.Columns.Count} column span(s)" : null,
                content.Sheet.Format.DefaultRowHeightPt is 200 ? "defaultRowHeight 200" : null,
                content.Sheet.Print is { FitToPage: not null } print ? $"fitToPage {print.FitToPage}" : null,
                content.Sheet.Merges.Count > 0 ? $"{content.Sheet.Merges.Count} merge(s)" : null,
                content.DrawingRelationshipId is not null ? $"drawing {content.DrawingRelationshipId}" : null,
                content.LegacyDrawingRelationshipId is not null
                    ? $"legacyDrawing {content.LegacyDrawingRelationshipId}"
                    : null,
            }.OfType<string>());

        read.ShouldBeEmpty($"a <{element}> written inside <{parent}> was read as the sheet's own: {read}");
    }

    /// <summary>
    /// A body reaching every report line this reader formats a number or a reference into, and
    /// every place it parses one.
    /// </summary>
    /// <remarks>
    /// The decimals are what make the culture pass a trap rather than a net. Both double parses
    /// on this path — <c>XmlAttributes.ReadDouble</c> for <c>@ht</c> / <c>@width</c> /
    /// <c>@defaultRowHeight</c>, and <c>TypedCellValueReader.Numeric</c> for <c>v</c> — ask for
    /// <see cref="System.Globalization.NumberStyles.Float"/>, which admits no group separator; so
    /// on a host whose decimal separator is a comma, one reading the ambient culture does not
    /// merely mis-scale <c>15.75</c>, it fails to parse it — and the failure is visible in the
    /// report as a W2010 for the attributes and, for the cell value, a W1019 with the number
    /// rendered as text (§4.3's failure branch), neither of which the invariant read produces.
    /// Verified by mutation: pointing either parse at <c>CultureInfo.CurrentCulture</c> turns
    /// this theory red on de-DE.
    /// </remarks>
    private const string HostileBody =
        """<sheetFormatPr defaultRowHeight="15.75"/><cols><col min="1" max="2" width="20.25"/><col min="9" max="3"/></cols><sheetData><row r="1048577"><c><v>1</v></c></row><row r="5" ht="30.5"><c r="A5"><v>1.25</v></c></row><row r="2"><c r="B2"><v>2</v></c><c r="A2"><v>3</v></c></row><row r="5" ht="99"><c r="A5"><v>4</v></c></row></sheetData>""";

    private static WorksheetRunResult Run(string worksheetBody, ResourceLimits? limits = null) =>
        WorksheetRun.Build(TestPackage.WithWorksheetBody(worksheetBody), limits);

    /// <summary>Every report line one read produced, as canonical JSON.</summary>
    private static string Report(string worksheetBody)
    {
        WorksheetRunResult run = Run(worksheetBody);
        return CompatibilityReportSerializer.ToJson(run.Report)
            + "\nexit "
            + run.ExitCode.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A <c>sheetData</c> of <paramref name="count"/> empty rows.</summary>
    private static string Rows(int count)
    {
        var body = new System.Text.StringBuilder("<sheetData>");
        for (int row = 1; row <= count; row++)
        {
            body.Append(CultureInfo.InvariantCulture, $"""<row r="{row}"/>""");
        }

        return body.Append("</sheetData>").ToString();
    }

    /// <summary>Runs <paramref name="body"/> under a named culture, then restores the ambient one.</summary>
    /// <param name="culture">The culture's name.</param>
    /// <param name="body">The work to run.</param>
    /// <remarks>
    /// A real culture rather than <see cref="WorkbookReaderContractTests"/>'s hand-built clone:
    /// this project sets <c>InvariantGlobalization=false</c> precisely so the established trio
    /// (de-DE's separators, tr-TR's dotless i, ar-SA's digits) is constructible here.
    /// </remarks>
    private static void InCulture(string culture, Action body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// A package opened to the point <see cref="WorksheetReader.Read"/> is called, so the public
    /// signature can be exercised with one argument at a time replaced by <see langword="null"/>.
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        private readonly MemoryStream _stream;

        private Fixture(
            MemoryStream stream,
            ResourceGovernor governor,
            GuardedPackage package,
            OpcPartGraph graph,
            ReportBuilder report,
            Sheet sheet,
            OpcPart part)
        {
            _stream = stream;
            Governor = governor;
            Package = package;
            Graph = graph;
            Report = report;
            Sheet = sheet;
            Part = part;
        }

        internal ResourceGovernor Governor { get; }

        internal GuardedPackage Package { get; }

        internal OpcPartGraph Graph { get; }

        internal ReportBuilder Report { get; }

        internal Sheet Sheet { get; }

        internal OpcPart Part { get; }

        internal UsedRangeBudget Budget { get; } = UsedRangeBudget.For(ResourceLimits.Defaults);

        internal static Fixture Open(string worksheetBody)
        {
            var stream = new MemoryStream(TestPackage.WithWorksheetBody(worksheetBody), writable: false);
            ResourceGovernor governor = GuardedRun.Governor();
            var package = GuardedPackage.Open(stream, governor);
            var report = new ReportBuilder(GuardedRun.Messages);
            var graph = OpcPartGraph.Build(package, governor, report);
            WorkbookModel workbook = WorkbookReader.Read(package, graph, governor, report);
            OpcPart part = graph.OfRole(PartRole.Worksheet)
                .Select(static candidate => candidate.Part)
                .OfType<OpcPart>()
                .First();

            return new Fixture(stream, governor, package, graph, report, workbook.Sheets[0], part);
        }

        public void Dispose()
        {
            Package.Dispose();
            Governor.Dispose();
            _stream.Dispose();
        }
    }
}
