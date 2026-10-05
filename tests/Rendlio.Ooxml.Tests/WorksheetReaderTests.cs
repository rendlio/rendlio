using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §3's streamed worksheet pass and §4.2's A1 rules, one rule per case, against packages
/// built for the rule rather than against a committed fixture.
/// </summary>
public sealed class WorksheetReaderTests
{
    [Fact]
    public void An_empty_sheetData_yields_no_rows_and_spends_no_budget()
    {
        WorksheetRunResult run = Run("<sheetData/>");

        run.Only.Sheet.Rows.ShouldBeEmpty();
        run.Only.UsedRangeCells.ShouldBe(0);
        run.Budget.Committed.ShouldBe(0);
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_sheet_with_no_worksheet_elements_at_all_reads_clean()
    {
        // A worksheet part is allowed to be almost empty, and §4.1's defaults have to hold: no
        // format, no columns, no rows, not right-to-left.
        Sheet sheet = Run("<sheetData/>").Only.Sheet;

        sheet.Format.ShouldBe(SheetFormat.Unspecified);
        sheet.Columns.ShouldBeEmpty();
        sheet.RightToLeft.ShouldBeFalse();
    }

    [Fact]
    public void A_missing_row_r_counts_from_the_previous_row()
    {
        // §3: "when absent the index is previous row + 1" — measured from the previous row's own
        // index, so an explicit jump moves the implicit rows after it too.
        WorksheetRunResult run = Run(
            """<sheetData><row r="5"><c r="A5"><v>1</v></c></row><row><c r="A6"><v>2</v></c></row></sheetData>""");

        run.Only.Sheet.Rows.Select(static row => row.Index1).ShouldBe([5, 6]);
        run.Has(ParseWarnings.OutOfOrderRowsOrCells).ShouldBeFalse();
    }

    [Fact]
    public void A_missing_cell_r_counts_from_the_previous_cell_in_the_row()
    {
        // §3: "when absent the column is previous cell + 1 in the current row" — again from the
        // previous cell's own column, so a gap declared explicitly is kept.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="C1"><v>1</v></c><c><v>2</v></c></row></sheetData>""");

        Columns(run, 1).ShouldBe([3, 4]);
        run.Has(ParseWarnings.OutOfOrderRowsOrCells).ShouldBeFalse();
    }

    [Fact]
    public void Dollar_markers_in_a_cell_reference_are_accepted_and_discarded()
    {
        // §4.2: "$ markers are accepted and discarded (absoluteness is irrelevant to cached
        // rendering)".
        WorksheetRunResult run = Run("""<sheetData><row r="2"><c r="$B$2"><v>1</v></c></row></sheetData>""");

        Columns(run, 2).ShouldBe([2]);
        run.Has(ParseWarnings.CellOutsideSheetLimits).ShouldBeFalse();
    }

    [Theory]

    // §4.2: col = Σ (value(Li) × 26^(n−i)) with value(A) = 1 — bijective, not positional.
    [InlineData("A1", 1)]
    [InlineData("Z1", 26)]
    [InlineData("AA1", 27)]
    [InlineData("AZ1", 52)]
    [InlineData("BA1", 53)]
    [InlineData("XFD1", 16_384)]
    public void The_column_algorithm_is_bijective_base_26(string reference, int expected)
    {
        WorksheetRunResult run = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<sheetData><row r="1"><c r="{reference}"><v>1</v></c></row></sheetData>"""));

        Columns(run, 1).ShouldBe([expected]);
        run.Has(ParseWarnings.CellOutsideSheetLimits).ShouldBeFalse();
    }

    [Theory]

    // One past XFD, one past the last row, four letters, and two shapes that are not A1 tokens.
    [InlineData("XFE1")]
    [InlineData("A1048577")]
    [InlineData("AAAA1")]
    [InlineData("1A")]
    [InlineData("A")]
    public void A_reference_that_names_no_cell_is_skipped_with_W1016(string reference)
    {
        // §4.2 states the rule for a reference "outside these limits"; a token that is not a
        // well-formed A1 cell reference names no cell either, and W1016 is the module's only code
        // for a skipped one (FS-01 OPEN-22 (a)).
        WorksheetRunResult run = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<sheetData><row r="1"><c r="{reference}"><v>1</v></c></row></sheetData>"""));

        run.Warning(ParseWarnings.CellOutsideSheetLimits).Message.ShouldContain(reference);
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldBeEmpty();

        // Nothing that could ever have printed was dropped, so §7 keeps this at exit 1.
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Skipped).ShouldBeTrue();
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_row_outside_the_grid_is_skipped_with_W1016()
    {
        // §4.2's row range applied to the row element: no cell in it can be addressed, so the row
        // goes and its cells with it (FS-01 OPEN-22 (b)).
        WorksheetRunResult run = Run(
            """<sheetData><row r="1048577"><c><v>1</v></c></row><row r="1"><c r="A1"><v>2</v></c></row></sheetData>""");

        run.Warning(ParseWarnings.CellOutsideSheetLimits).Message.ShouldContain("1048577");
        run.Only.Sheet.Rows.Select(static row => row.Index1).ShouldBe([1]);
    }

    [Fact]
    public void A_row_r_outside_the_lexical_space_is_W2010_and_falls_back_to_the_implicit_rule()
    {
        // FS-01 OPEN-19's rule, composed with §3's: a value outside the attribute's declared set
        // is reported and defaulted, and @r's absence means "previous row + 1". The row still
        // renders — silently dropping it would lose a row the file plainly holds.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="two"><c r="A2"><v>2</v></c></row></sheetData>""");

        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("row/@r");
        run.Only.Sheet.Rows.Select(static row => row.Index1).ShouldBe([1, 2]);
    }

    [Fact]
    public void An_implicit_column_past_XFD_is_skipped_with_W1016()
    {
        // Reachable only from the implicit rule: an explicit @r past XFD cannot parse as a cell
        // token at all. The message names the reference the file never spelled.
        var body = new StringBuilder("""<sheetData><row r="1">""");
        for (int at = 0; at <= CellRef.MaxColumn; at++)
        {
            body.Append("<c><v>1</v></c>");
        }

        body.Append("</row></sheetData>");
        WorksheetRunResult run = Run(body.ToString());

        run.Warning(ParseWarnings.CellOutsideSheetLimits).Message.ShouldContain("XFE1");
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.Count.ShouldBe(CellRef.MaxColumn);
    }

    [Fact]
    public void A_row_whose_implicit_columns_run_off_the_grid_warns_once_and_stops()
    {
        // Every cell after the counter passes XFD is outside §4.2's range too, so repeating W1016
        // for each would add nothing but entries: a single row of a million `c` elements would
        // grow the report's warning list by a million, and FS-12 wants a hostile file refused
        // gracefully. Warning once and ending the row loses no cell that could have been placed.
        var body = new StringBuilder("<sheetData><row r=\"1\">");
        for (int at = 0; at < CellRef.MaxColumn + 500; at++)
        {
            body.Append("<c><v>1</v></c>");
        }

        body.Append("</row></sheetData>");
        WorksheetRunResult run = Run(body.ToString());

        run.Count(ParseWarnings.CellOutsideSheetLimits).ShouldBe(1);
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.Count.ShouldBe(CellRef.MaxColumn);
    }

    [Fact]
    public void Each_explicit_reference_outside_the_grid_is_warned_for_itself()
    {
        // The counterpart to the case above: an explicit @r is a reference the file spelled, so
        // the next one may be perfectly addressable and the row must keep going.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="XFE1"><v>1</v></c><c r="XFF1"><v>2</v></c><c r="A1"><v>3</v></c></row></sheetData>""");

        run.Count(ParseWarnings.CellOutsideSheetLimits).ShouldBe(2);
        Columns(run, 1).ShouldBe([1]);
    }

    [Fact]
    public void Two_row_elements_with_the_same_index_merge_without_W1030()
    {
        // §3's out-of-order rule is "a row/@r lower than a preceding row's", and equal is not
        // lower. The probe recorded Excel accepting such a file and merging the two elements'
        // cells (FS-01 OPEN-22 (d)); the first element's own properties stand.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1" ht="30"><c r="A1"><v>1</v></c></row><row r="1" ht="99"><c r="B1"><v>2</v></c></row></sheetData>""");

        Row row = run.Only.Sheet.Rows.ShouldHaveSingleItem();
        row.HeightPt.ShouldBe(30);
        row.Cells.Select(static cell => cell.Ref.Col1).ShouldBe([1, 2]);
        run.Has(ParseWarnings.OutOfOrderRowsOrCells).ShouldBeFalse();
    }

    [Fact]
    public void Two_cells_in_one_column_keep_the_later_one()
    {
        // §3 states no rule and §4.1 makes a row's cells ascending, so one of the two has to go
        // and the later element is the one that stands (FS-01 OPEN-22 (d)).
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c><c r="A1"><v>2</v></c></row></sheetData>""");

        Cell cell = run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem();
        cell.Value.ShouldBe(new CellValue.Number(2));
    }

    [Fact]
    public void A_merge_that_leaves_cells_unordered_is_still_normalised()
    {
        // Neither row element is internally unordered, so only the merge can produce the
        // disorder — and it must still be repaired, because §4.1's contract is on the model and
        // not on each element.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="C1"><v>3</v></c></row><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""");

        Columns(run, 1).ShouldBe([1, 3]);
    }

    [Fact]
    public void A_col_span_outside_the_grid_is_dropped_and_reported()
    {
        // Clamping would silently widen or narrow a width the file states, so the span goes and
        // the occurrence records it (FS-01 OPEN-22 (e)).
        WorksheetRunResult run = Run(
            """<cols><col min="1" max="16385" width="9"/><col min="2" max="3" width="8"/></cols><sheetData/>""");

        run.Only.Sheet.Columns.Select(static span => (span.Min, span.Max)).ShouldBe([(2, 3)]);
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Skipped).Detail.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_col_without_min_and_max_is_dropped()
    {
        WorksheetRunResult run = Run("""<cols><col width="9"/></cols><sheetData/>""");

        run.Only.Sheet.Columns.ShouldBeEmpty();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Skipped).ShouldBeTrue();
    }

    [Fact]
    public void An_absent_pageSetUpPr_is_a_different_fact_from_fitToPage_zero()
    {
        Run("<sheetData/>").Only.FitToPage.ShouldBeNull();
        Run("""<sheetPr><pageSetUpPr fitToPage="0"/></sheetPr><sheetData/>""").Only.FitToPage.ShouldBe(false);
    }

    [Fact]
    public void The_first_sheetView_decides_the_reading_direction()
    {
        // §3 names one flag on one element. A second pane cannot re-decide the sheet's direction.
        Run("""<sheetViews><sheetView rightToLeft="1"/><sheetView/></sheetViews><sheetData/>""")
            .Only.Sheet.RightToLeft.ShouldBeTrue();
    }

    [Fact]
    public void A_drawing_without_a_resolvable_relationship_records_the_id_and_no_part()
    {
        // The id is what §3 asks to be recorded. A relationship the package cannot satisfy is the
        // graph's business, not a reason to lose the id — and not a reason to fault, because a
        // drawing is Optional (§2.1) and the grid still renders.
        WorksheetContent content = Run("""<sheetData/><drawing r:id="rIdMissing"/>""").Only;

        content.DrawingRelationshipId.ShouldBe("rIdMissing");
        content.Drawing.ShouldBeNull();
    }

    [Fact]
    public void Elements_owned_by_sibling_modules_are_consumed_whole()
    {
        // The seam's contract: a deferred element's children must never reach the streamed pass.
        // `mergeCells` holding a `mergeCell` whose @ref looks like a cell reference is the case
        // that would show a reader walking in — it would take the ref for a cell.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData><mergeCells count="1"><mergeCell ref="A1:B2"/></mergeCells><extLst><ext uri="{X}"><row r="99"/></ext></extLst>""");

        run.Only.Sheet.Rows.Select(static row => row.Index1).ShouldBe([1]);
        run.Only.Sheet.Merges.ShouldBeEmpty();
    }

    [Fact]
    public void The_used_range_is_the_extent_the_cells_span_not_their_count()
    {
        // §3: "used range computed from actual cells" — and FS-12's threat T9 is precisely a
        // sparse sheet whose *extent* is enormous. Two cells, 3 × 3 of budget.
        WorksheetRunResult run = Run(
            """<sheetData><row r="2"><c r="B2"><v>1</v></c></row><row r="4"><c r="D4"><v>2</v></c></row></sheetData>""");

        run.Only.UsedRangeCells.ShouldBe(9);
    }

    [Fact]
    public void A_used_range_past_the_cap_is_W8108_at_exit_4()
    {
        // FS-12 §5's W8108 — "dimension accounting during parse". The cap is lowered rather than
        // the sheet grown, so the assertion is about the accounting and not about allocating
        // sixty million cells in a unit test.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="4"><c r="C4"><v>2</v></c></row></sheetData>""",
            Capped(11));

        run.FaultCode.ShouldBe(SecurityWarnings.UsedRangeCellsExceeded);
        run.Fault.ShouldNotBeNull().Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        run.ExitCode.ShouldBe(4);
        run.Status.ShouldBe(ReportStatus.ResourceLimit);

        // The message quotes the measured total and the cap that refused it (§10.4).
        string message = run.Warning(SecurityWarnings.UsedRangeCellsExceeded).Message;
        message.ShouldContain("12");
        message.ShouldContain("11");
        message.ShouldContain("RENDLIO_MAX_CELLS");
    }

    [Fact]
    public void A_used_range_exactly_at_the_cap_is_allowed()
    {
        // The registry row is a maximum, so the boundary belongs on the permitted side.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="4"><c r="C4"><v>2</v></c></row></sheetData>""",
            Capped(12));

        run.Fault.ShouldBeNull();
        run.Only.UsedRangeCells.ShouldBe(12);
    }

    [Fact]
    public void The_cap_is_a_workbook_total_and_not_a_per_sheet_one()
    {
        // FS-12 §5 spells the row "used-range cells (workbook total)": two sheets of nine cells
        // each breach a cap of twelve that neither reaches alone.
        var budget = new UsedRangeBudget(12);

        budget.Commit(9);
        Should.Throw<ResourceLimitException>(() => budget.Commit(9))
            .Kind.ShouldBe(LimitKind.UsedRangeCells);
    }

    [Fact]
    public void The_running_extent_is_tested_before_the_cells_behind_it_are_read()
    {
        // The graceful half of FS-12's requirement: a sheet that crosses the cap must be refused
        // while it is being read, not after. Asserted by the row count the reader got through —
        // the breach lands on row 13 of a thousand, so it cannot have read the rest.
        var body = new StringBuilder("<sheetData>");
        for (int row = 1; row <= 1000; row++)
        {
            body.Append(CultureInfo.InvariantCulture, $"""<row r="{row}"><c r="A{row}"><v>1</v></c></row>""");
        }

        body.Append("</sheetData>");

        WorksheetRunResult run = Run(body.ToString(), Capped(12));

        run.FaultCode.ShouldBe(SecurityWarnings.UsedRangeCellsExceeded);
        run.Warning(SecurityWarnings.UsedRangeCellsExceeded).Message.ShouldContain("13");
    }

    [Fact]
    public void The_cell_value_seam_is_what_reads_a_cell()
    {
        // The seam exists so FS-01 §4.3–§4.5 can be replaced without touching §3's pass. This
        // asserts the pass really goes through it, and that it is handed the cell's own location.
        var recorder = new RecordingCellValueReader();
        WorksheetRunResult run = Run(
            """<sheetData><row r="2"><c r="B2" t="s"><v>0</v></c><c r="C2"><v>1</v></c></row></sheetData>""",
            valueReader: recorder);

        recorder.Locations.ShouldBe(["B2", "C2"]);
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.Count.ShouldBe(2);
    }

    [Theory]

    // Everything outside §4.3's first table row: this milestone's seam reports rather than guesses.
    [InlineData("""t="s"><v>0</v>""")]
    [InlineData("""t="inlineStr"><is><t>x</t></is>""")]
    [InlineData("""t="b"><v>1</v>""")]
    [InlineData("""t="e"><v>#REF!</v>""")]
    [InlineData("""t="d"><v>2026-01-01</v>""")]
    [InlineData("""><v>not-a-number</v>""")]
    public void A_value_this_milestone_cannot_read_is_reported_rather_than_guessed(string cell)
    {
        // FS-00 §3: no silent approximation. The cell is blank and the report says why, so the run
        // exits 2 rather than quietly printing an empty cell.
        WorksheetRunResult run = Run(
            string.Create(CultureInfo.InvariantCulture, $"""<sheetData><row r="1"><c r="A1" {cell}</c></row></sheetData>"""));

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(CellValue.Blank.Instance);
        run.Feature(Features.F_PARSE_CellValues, FeatureStatus.Unsupported)
            .Detail.ShouldBe(NumericCellValueReader.OutOfScopeDetail);
        run.ExitCode.ShouldBe(2);
    }

    [Theory]

    // §4.3's numeric row: "v parsed as double, invariant culture, round-trip".
    [InlineData("0", 0d)]
    [InlineData("-3", -3d)]
    [InlineData("1.5", 1.5d)]
    [InlineData("1.0E+3", 1000d)]
    [InlineData(" 42 ", 42d)]
    [InlineData("0.1", 0.1d)]
    public void A_numeric_value_round_trips_through_the_invariant_culture(string raw, double expected)
    {
        WorksheetRunResult run = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<sheetData><row r="1"><c r="A1"><v>{raw}</v></c></row></sheetData>"""));

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(new CellValue.Number(expected));
    }

    [Fact]
    public void A_cell_with_no_v_is_blank_and_not_a_deviation()
    {
        WorksheetRunResult run = Run("""<sheetData><row r="1"><c r="A1"/></row></sheetData>""");

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(CellValue.Blank.Instance);
        run.HasFeature(Features.F_PARSE_CellValues, FeatureStatus.Unsupported).ShouldBeFalse();
        run.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("shared", FormulaKind.Shared)]
    [InlineData("array", FormulaKind.Array)]
    [InlineData("dataTable", FormulaKind.DataTable)]
    [InlineData("normal", FormulaKind.Normal)]
    public void A_formula_kind_comes_from_f_t(string type, FormulaKind expected)
    {
        // §4.5 rule 1's four kinds, including "otherwise Normal".
        WorksheetRunResult run = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<sheetData><row r="1"><c r="A1"><f t="{type}" si="0" ref="A1:B2">SUM(B1:B2)</f><v>3</v></c></row></sheetData>"""));

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Formula.ShouldBe(new CellFormula(expected, HasCachedValue: true, Text: null));
    }

    [Fact]
    public void A_formula_with_no_cached_value_says_so()
    {
        // §4.5 rule 3: the value is Blank and HasCachedValue is false, so FS-11 §2.2 can raise its
        // own W6001 once per sheet. This reader raises nothing — W6001 is not its code.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><f>SUM(B1:B2)</f></c></row></sheetData>""");

        Cell cell = run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem();
        cell.Value.ShouldBe(CellValue.Blank.Instance);
        cell.Formula.ShouldBe(new CellFormula(FormulaKind.Normal, HasCachedValue: false, Text: null));
    }

    [Fact]
    public void A_malformed_worksheet_part_is_W1004_at_exit_3()
    {
        // §1.4: a worksheet is RequiredWhenReferenced, so a malformed one ends the run rather than
        // being skipped like an optional part.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            (
                "xl/_rels/workbook.xml.rels",
                TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
            ("xl/worksheets/sheet1.xml", """<?xml version="1.0"?><worksheet><sheetData>"""));

        WorksheetRunResult run = WorksheetRun.Build(container);

        run.FaultCode.ShouldBe(ParseWarnings.MalformedRequiredPart);
        run.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void Reading_the_same_bytes_twice_produces_the_same_report()
    {
        // FS-01 §7. Run against the shapes that take the anomalous paths, because those are the
        // ones with a sort and a dictionary anywhere near them.
        byte[] container = Package(
            """<cols><col min="3" max="4" width="7"/></cols><sheetData><row r="3"><c r="B3"><v>1</v></c><c r="A3"><v>2</v></c></row><row r="1"><c r="A1"><v>3</v></c></row></sheetData>""");

        string first = CompatibilityReportSerializer.ToJson(WorksheetRun.Build(container).Report);
        CompatibilityReportSerializer.ToJson(WorksheetRun.Build(container).Report).ShouldBe(first);
    }

    private static ResourceLimits Capped(long cells) =>
        ResourceLimits.Defaults with { MaxUsedRangeCells = cells };

    private static byte[] Package(string worksheetBody) => TestPackage.WithWorksheetBody(worksheetBody);

    private static WorksheetRunResult Run(
        string worksheetBody,
        ResourceLimits? limits = null,
        ICellValueReader? valueReader = null) =>
        WorksheetRun.Build(Package(worksheetBody), limits, valueReader);

    private static IEnumerable<int> Columns(WorksheetRunResult run, int row) =>
        run.Only.Sheet.Rows.Single(candidate => candidate.Index1 == row)
            .Cells.Select(static cell => cell.Ref.Col1);

    /// <summary>
    /// A seam implementation that records where it was called, so the pass's own contract — one
    /// call per <c>c</c> element, located by the cell it resolved — can be asserted without
    /// reading the values back out of the model.
    /// </summary>
    private sealed class RecordingCellValueReader : ICellValueReader
    {
        internal List<string?> Locations { get; } = [];

        public CellContent Read(System.Xml.XmlReader reader, ReportLocation location)
        {
            Locations.Add(location.Ref);
            XmlSubtree.Skip(reader);
            return new CellContent(CellValue.Blank.Instance, null);
        }
    }
}
