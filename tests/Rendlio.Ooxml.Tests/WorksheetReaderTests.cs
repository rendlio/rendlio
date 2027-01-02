using System.Globalization;
using System.Text;
using System.Text.Json;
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
        run.Only.StatedCells.ShouldBe(0);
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
    public void A_sheet_that_writes_its_columns_in_small_letters_is_the_same_sheet()
    {
        // §4.2: in either case, wherever a reference stands.
        const string Body =
            """
            <dimension ref="B2:AB3"/><sheetData><row r="2"><c r="B2"><v>1</v></c><c r="AB2"><v>2</v></c></row></sheetData>
            <mergeCells count="1"><mergeCell ref="B2:C3"/></mergeCells>
            <hyperlinks><hyperlink ref="AB2" location="A1"/></hyperlinks>
            """;
        string small = new StringBuilder(Body).Replace("AB", "ab").Replace("B2", "b2").Replace("C3", "c3").ToString();

        Sheet capitals = Run(Body).Only.Sheet;
        WorksheetRunResult run = Run(small);

        Columns(run, 2).ShouldBe([2, 28]);
        run.Only.Sheet.Merges.ShouldBe(capitals.Merges);
        run.Only.Sheet.Merges.ShouldHaveSingleItem();
        run.Only.Sheet.Hyperlinks.ShouldBe(capitals.Hyperlinks);
        run.Only.Sheet.Hyperlinks.ShouldHaveSingleItem();
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Dollar_markers_in_a_cell_reference_are_accepted_and_discarded()
    {
        // §4.2: a cell address names a *fixed area*, and a fixed area does not move, so the
        // markers are accepted and discarded here. The section keeps them only on the one
        // reference it calls *shifted* — FS-04 §5.1's cellIs operand.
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
        // for a skipped one (FS-01 OPEN-23 (a)).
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
        // goes and its cells with it (FS-01 OPEN-23 (b)).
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
        // cells (FS-01 OPEN-23 (d)); the first element's own properties stand.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1" ht="30"><c r="A1"><v>1</v></c></row><row r="1" ht="99"><c r="B1"><v>2</v></c></row></sheetData>""");

        Row row = run.Only.Sheet.Rows.ShouldHaveSingleItem();
        row.HeightPt.ShouldBe(30);
        row.Cells.Select(static cell => cell.Ref.Col1).ShouldBe([1, 2]);
        run.Has(ParseWarnings.OutOfOrderRowsOrCells).ShouldBeFalse();

        // The second element's own @ht="99" is a declaration the file made and this sheet does not
        // apply, so FS-00 §3 wants it recorded where it was decided — and the sheet must not then
        // claim `rendered`, which FS-09 §3 keeps out of a convert-mode report altogether.
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated)
            .Locations.ShouldContain(location => location.Ref == "1:1");
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Rendered).ShouldBeFalse();
    }

    [Fact]
    public void Two_cells_in_one_column_keep_the_later_one()
    {
        // §3 states no rule and §4.1 makes a row's cells ascending, so one of the two has to go
        // and the later element is the one that stands (FS-01 OPEN-23 (d)).
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c><c r="A1"><v>2</v></c></row></sheetData>""");

        Cell cell = run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem();
        cell.Value.ShouldBe(new CellValue.Number(2));

        // A whole cell value was discarded. That is exactly the "silent approximation" CONTRIBUTING.md
        // forbids, so it is one occurrence located at the cell that lost it.
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated)
            .Locations.ShouldContain(location => location.Ref == "A1");
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Rendered).ShouldBeFalse();
    }

    [Theory]

    // A row the grid cannot hold, sitting between two elements that declare the same index. `r="0"`
    // is the cheap malformation; `r="1048577"` is the other end of §4.2's range.
    [InlineData("0")]
    [InlineData("1048577")]
    public void A_skipped_row_between_two_duplicates_does_not_hide_the_duplicate(string skipped)
    {
        // Regression guard. The merge test used to read `index == _lastRowIndex`, and once the
        // implicit-rule cursor began advancing past a skipped row the two meanings diverged: the
        // cursor held the *skipped* index, so `5, <skipped>, 5` matched neither this guard nor
        // `index < _maxRowIndex` (equal is not lower) and two rows numbered 5 reached the model —
        // breaking Sheet's own "sparse and ascending by Index1" contract, with a `rendered`
        // verdict on top. The guard now reads the model, not the cursor.
        WorksheetRunResult run = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<sheetData><row r="5" ht="30"><c r="A5"><v>1</v></c></row><row r="{skipped}"/><row r="5" ht="99"><c r="A5"><v>2</v></c></row></sheetData>"""));

        Row row = run.Only.Sheet.Rows.ShouldHaveSingleItem();
        row.Index1.ShouldBe(5);
        row.HeightPt.ShouldBe(30);
        row.Cells.ShouldHaveSingleItem().Value.ShouldBe(new CellValue.Number(2));

        // Both losses are reported, and the sheet does not claim it rendered faithfully.
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).Count.ShouldBe(2);
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Rendered).ShouldBeFalse();
    }

    [Theory]

    // Every shape that reaches the sort or the merge. The model contract is the same for all of
    // them, and it is the one a consumer indexing rows by Index1 depends on (FS-03 is that
    // consumer).
    [InlineData("""<row r="1"/><row r="1"/>""")]
    [InlineData("""<row r="5"/><row r="0"/><row r="5"/>""")]
    [InlineData("""<row r="5"/><row r="1048577"/><row r="5"/>""")]
    [InlineData("""<row r="3"/><row r="1"/><row r="3"/>""")]
    [InlineData("""<row r="2"/><row r="2"/><row r="1"/><row r="1"/>""")]
    [InlineData("""<row/><row r="1"/><row/>""")]
    public void Rows_are_strictly_ascending_whatever_the_markup_did(string rows)
    {
        // §4.1: "The rows that exist, sparse and ascending by Row.Index1". A permanent assertion
        // rather than one per shape, because this is the invariant the High regression broke and
        // the cheapest thing that would have caught it.
        IReadOnlyList<Row> model = Run(
            string.Create(CultureInfo.InvariantCulture, $"<sheetData>{rows}</sheetData>"))
            .Only.Sheet.Rows;

        model.Select(static row => row.Index1).ShouldBeUnique();
        model.Select(static row => row.Index1).ShouldBe(model.Select(static row => row.Index1).Order());
    }

    [Fact]
    public void A_merge_that_loses_nothing_reports_nothing()
    {
        // The oracle probe's own canonical shape — "two `<row r="1">` elements" — carrying nothing
        // but cells in different columns. The merge is a structural fix and every value renders
        // where its @r names, so §7's "rendered inexactly" does not apply and the run stays at
        // exit 0. Reporting it would raise a deviation that did not happen.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="1"><c r="B1"><v>2</v></c></row></sheetData>""");

        Row row = run.Only.Sheet.Rows.ShouldHaveSingleItem();
        row.HeightPt.ShouldBeNull();
        row.Cells.Select(static cell => cell.Ref.Col1).ShouldBe([1, 2]);
        row.Cells.Select(static cell => cell.Value).ShouldBe(
            [new CellValue.Number(1), new CellValue.Number(2)]);

        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Rendered).ShouldBeTrue();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Superseding_a_placeholder_cell_reports_nothing()
    {
        // The cell half of the same rule: a blank, unformatted, formula-less `c` is a placeholder,
        // so the later element replacing it loses nothing to report.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"/><c r="A1"><v>7</v></c></row></sheetData>""");

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(new CellValue.Number(7));
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).ShouldBeFalse();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Superseding_a_cell_that_states_only_a_format_is_a_loss_unless_it_is_format_0()
    {
        // OPEN-23 (d)'s rule reports what the dropped cell stated and the later one does not repeat.
        // Format 0 is what the later cell has as well, written out or not, so nothing goes with it.
        WorksheetRunResult styled = Run(
            """<sheetData><row r="1"><c r="A1" s="4"/><c r="A1"><v>7</v></c></row></sheetData>""");
        WorksheetRunResult zero = Run(
            """<sheetData><row r="1" s="4" customFormat="1"><c r="A1" s="0"/><c r="A1"><v>7</v></c></row></sheetData>""");

        foreach (WorksheetRunResult run in (WorksheetRunResult[])[styled, zero])
        {
            Cell survivor = run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem();
            survivor.Value.ShouldBe(new CellValue.Number(7));
            survivor.XfIndex.ShouldBe(0);
        }

        styled.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated)
            .Locations.ShouldHaveSingleItem().Ref.ShouldBe("A1");
        zero.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).ShouldBeFalse();
    }

    [Fact]
    public void A_cell_style_index_that_is_malformed_or_absent_is_format_0_and_only_the_first_is_W2010()
    {
        // Both have the attribute's schema default, in a row with a format of its own too (§6.2,
        // OPEN-19); only the one that cannot be read is worth a warning.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1" s="4" customFormat="1"><c r="A1" s="nope"><v>1</v></c><c r="B1"><v>2</v></c></row></sheetData>""");

        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("c/@s");

        Sheet sheet = run.Only.Sheet;
        Row row = sheet.Rows.ShouldHaveSingleItem();
        Cell malformed = row.Cells.Single(static cell => cell.Ref.Col1 == 1);
        Cell absent = row.Cells.Single(static cell => cell.Ref.Col1 == 2);

        malformed.XfIndex.ShouldBe(0);
        absent.XfIndex.ShouldBe(0);

        // And the consequence, through §6.2's own selector: neither takes the row's.
        StyleTable.StyleIndexFor(malformed, row, sheet.Columns).ShouldBe(0);
        StyleTable.StyleIndexFor(absent, row, sheet.Columns).ShouldBe(0);
    }

    [Fact]
    public void A_superseded_row_is_located_by_its_whole_row_range()
    {
        // ReportLocation.Ref is documented as "A1 cell or range", and `5:5` is A1's own spelling
        // for a row (FS-01 §4.6's rowRange production) — so a row-level location needs no new
        // vocabulary and no repurposing of objectId.
        WorksheetRunResult run = Run(
            """<sheetData><row r="5" ht="30"><c r="A5"><v>1</v></c></row><row r="5" ht="99"/></sheetData>""");

        ReportLocation location = run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated)
            .Locations.ShouldHaveSingleItem();

        location.Ref.ShouldBe("5:5");
        location.ObjectId.ShouldBeNull();
    }

    [Fact]
    public void A_duplicate_dropped_on_the_sorted_path_is_reported_too()
    {
        // The same two losses reached through Normalise() rather than through the streamed pass:
        // rows out of order, so the merge and the cell dedupe both happen after the stable sort.
        // Without this the sorted path could drop content silently while the adjacent path
        // reported it, and nothing would notice.
        WorksheetRunResult run = Run(
            """<sheetData><row r="2"><c r="A2"><v>1</v></c></row><row r="1" ht="30"><c r="A1"><v>2</v></c></row><row r="1" ht="99"><c r="A1"><v>3</v></c></row></sheetData>""");

        Row row = run.Only.Sheet.Rows.Single(static candidate => candidate.Index1 == 1);
        row.HeightPt.ShouldBe(30);
        row.Cells.ShouldHaveSingleItem().Value.ShouldBe(new CellValue.Number(3));

        FeatureEntry entry = run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated);
        entry.Locations.ShouldContain(location => location.Ref == "1:1");
        entry.Locations.ShouldContain(location => location.Ref == "A1");
    }

    [Fact]
    public void A_sheet_read_exactly_as_written_reports_rendered_and_nothing_else()
    {
        // The control for the three above: `rendered` is what a faithful read claims, and it has to
        // stay reachable or the assertions that it is absent prove nothing.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c><c r="B1"><v>2</v></c></row></sheetData>""");

        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Rendered).ShouldBeTrue();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Skipped).ShouldBeFalse();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void One_wording_serves_each_status_this_reader_records()
    {
        // ReportBuilder aggregates by (feature, status) and keeps the *first* non-null detail — "a
        // stage must not vary the wording per occurrence, vary the location instead". So a sheet
        // that reaches both statuses several ways must still produce exactly two details, and each
        // must be the shared one rather than whichever site happened to fire first.
        WorksheetRunResult run = Run(
            """<cols><col min="1" max="16385" width="9"/></cols><sheetData><row r="2"><c r="XFE2"><v>1</v></c><c r="A2"><v>2</v></c><c r="A2"><v>3</v></c></row><row r="1"><c r="A1"><v>4</v></c></row></sheetData>""");

        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Skipped).Detail.ShouldNotBeNullOrWhiteSpace();
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).Detail.ShouldNotBeNullOrWhiteSpace();

        // Two entries for this feature, not five — one per status, each carrying its own count.
        run.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_PARSE_Worksheet, StringComparison.Ordinal))
            .Count()
            .ShouldBe(2);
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
        // the occurrence records it (FS-01 OPEN-23 (e)).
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
        // §4.10: a sheet that states nothing about printing carries no PrintSettings at all, which
        // is a third fact again — not the same as a carrier whose FitToPage is null.
        Run("<sheetData/>").Only.Sheet.Print.ShouldBeNull();
        Run("""<sheetPr><pageSetUpPr fitToPage="0"/></sheetPr><sheetData/>""").FitToPage.ShouldBe(false);
    }

    /// <summary>§3's other flag: Excel prints the zeros of a sheet with two views by the first one.</summary>
    /// <param name="views">What <c>sheetViews</c> holds.</param>
    /// <param name="shown">Whether the sheet shows its zeros.</param>
    [Theory]
    [InlineData("", true)]
    [InlineData("<sheetView/>", true)]
    [InlineData("<sheetView showZeros=\"1\"/>", true)]
    [InlineData("<sheetView showZeros=\"0\"/>", false)]
    [InlineData("<sheetView showZeros=\"false\"/><sheetView/>", false)]
    [InlineData("<sheetView/><sheetView showZeros=\"0\"/>", true)]
    [InlineData("<sheetView showZeros=\"no\"/>", true)]
    public void The_first_sheetView_decides_whether_zeros_are_shown(string views, bool shown) =>
        Run($"<sheetViews>{views}</sheetViews><sheetData/>").Only.Sheet.ShowZeros.ShouldBe(shown);

    /// <summary>Which rows the window shows decides which Excel fits before it calculates (FS-03 §3.2).</summary>
    [Fact]
    public void The_first_sheetView_says_which_rows_the_window_shows()
    {
        Window(string.Empty).ShouldBe(SheetWindow.Unspecified);
        Window("<sheetView workbookViewId=\"0\"/><sheetView topLeftCell=\"A9\"/>").ShouldBe(SheetWindow.Unspecified);
        Window("<sheetView topLeftCell=\"C31\" zoomScale=\"85\" showRowColHeaders=\"0\"/>").ShouldBe(new SheetWindow(31, 85, false, null));
        Window("<sheetView showRowColHeaders=\"false\" zoomScale=\"0\"/>").ShouldBe(new SheetWindow(1, 0, false, null));

        Window("<sheetView><pane xSplit=\"2\" ySplit=\"3\" topLeftCell=\"C40\" state=\"frozen\"/><selection/></sheetView>")
            .ShouldBe(new SheetWindow(1, 100, true, new LowerPane(40, 3, 0.0)));
        Window("<sheetView topLeftCell=\"A5\"><pane ySplit=\"1\" topLeftCell=\"A6\" state=\"frozenSplit\"/></sheetView>")
            .ShouldBe(new SheetWindow(5, 100, true, new LowerPane(6, 1, 0.0)));
        Window("<sheetView><pane ySplit=\"3000\" topLeftCell=\"A30\"/></sheetView>")
            .ShouldBe(new SheetWindow(1, 100, true, new LowerPane(30, 0, 150.0)), "a length in twentieths of a point");
        Window("<sheetView><pane xSplit=\"2\" topLeftCell=\"C1\" state=\"frozen\"/></sheetView>")
            .ShouldBe(SheetWindow.Unspecified, "columns alone are divided");
    }

    /// <summary>A length of the file has a point, also where the computer's language writes a comma and groups with the point.</summary>
    [Fact]
    public void A_pane_is_read_the_same_in_every_language()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Window("<sheetView zoomScale=\"85\"><pane ySplit=\"2500.5\" topLeftCell=\"A30\"/></sheetView>")
                .ShouldBe(new SheetWindow(1, 85, true, new LowerPane(30, 0, 2500.5 / 20.0)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("topLeftCell=\"A0\"")]
    [InlineData("topLeftCell=\"A1048577\"")]
    [InlineData("topLeftCell=\"31\"")]
    [InlineData("topLeftCell=\"\"")]
    [InlineData("zoomScale=\"-1\"")]
    [InlineData("zoomScale=\"60.5\"")]
    [InlineData("zoomScale=\"99999999999\"")]
    [InlineData("showRowColHeaders=\"no\"")]
    public void A_view_of_broken_values_is_that_of_a_sheet_without_one(string attribute) =>
        Window($"<sheetView {attribute}/>").ShouldBe(SheetWindow.Unspecified);

    [Theory]
    [InlineData("ySplit=\"NaN\" state=\"frozen\"", 0, 0.0, false)]
    [InlineData("ySplit=\"-3\" state=\"frozen\"", 0, 0.0, false)]
    [InlineData("ySplit=\"0.5\" state=\"frozen\"", 0, 0.0, false)]
    [InlineData("ySplit=\"1E300\" state=\"frozen\"", CellRef.MaxRow, 0.0, true)]
    [InlineData("ySplit=\"1E300\" state=\"split\"", 0, 100_000.0, true)]
    [InlineData("ySplit=\"INF\"", 0, 0.0, false)]
    public void A_pane_of_broken_values_is_none_or_one_that_can_be(string attributes, int frozen, double splitPt, bool isPane) =>
        Window($"<sheetView><pane {attributes}/></sheetView>").Lower.ShouldBe(isPane ? new LowerPane(1, frozen, splitPt) : null);

    private static SheetWindow Window(string views) =>
        Run($"<sheetViews>{views}</sheetViews><sheetData/>").Only.Sheet.Window;

    [Fact]
    public void The_first_sheetView_decides_the_reading_direction()
    {
        // A second pane cannot re-decide the sheet's direction.
        Run("""<sheetViews><sheetView rightToLeft="1"/><sheetView/></sheetViews><sheetData/>""")
            .Only.Sheet.RightToLeft.ShouldBeTrue();
    }

    [Theory]

    // Excel counts the stated row heights of a sheet without a view in larger pixels (FS-03 §3.1).
    [InlineData("<sheetViews><sheetView workbookViewId=\"0\"/></sheetViews>", true)]
    [InlineData("<sheetViews></sheetViews>", false)]
    [InlineData("", false)]
    public void A_sheet_says_whether_it_states_a_view(string views, bool stated) =>
        Run($"{views}<sheetData/>").Only.Sheet.HasView.ShouldBe(stated);

    [Theory]
    [InlineData("", 0)]
    [InlineData("thickTop=\"1\"", 1)]
    [InlineData("thickBot=\"true\"", 1)]
    [InlineData("thickTop=\"1\" thickBot=\"1\"", 2)]
    [InlineData("thickTop=\"0\" thickBot=\"false\"", 0)]
    public void A_row_counts_the_thick_lines_above_and_below_it(string attributes, int edges) =>

        // The second row arrives first: what a row states has to survive the sorting of an unordered sheet.
        Run($"""<sheetData><row r="2" {attributes}><c r="A2"><v>2</v></c></row><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""")
            .Only.Sheet.Rows.Select(static row => row.ThickEdges).ShouldBe([0, edges]);

    [Fact]
    public void A_malformed_thick_line_is_W2010_and_none()
    {
        WorksheetRunResult run = Run("""<sheetData><row r="1" thickBot="maybe"><c r="A1"><v>1</v></c></row></sheetData>""");

        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("row/@thickBot");
        run.Only.Sheet.Rows.ShouldHaveSingleItem().ThickEdges.ShouldBe(0);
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
        // The seam's contract: an owned element's children reach its owner and never the streamed
        // pass. `mergeCells` is the case that would show a pass walking in — it would take the
        // `mergeCell` for a `row` and the @ref for a cell — and `extLst` is the same shape for an
        // element whose owner has not landed, where a stray `row` really would become the sheet's.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData><mergeCells count="1"><mergeCell ref="A1:B2"/></mergeCells><extLst><ext uri="{X}"><row r="99"/></ext></extLst>""");

        run.Only.Sheet.Rows.Select(static row => row.Index1).ShouldBe([1]);
        run.Only.Sheet.Rows[0].Cells.Select(static cell => cell.Ref.Col1).ShouldBe([1]);

        // The merge landed on the member §4.7 gives it, which is not the same as landing in the
        // grid: it is one range, not two rows and not a third cell.
        run.Only.Sheet.Merges.ShouldBe([new CellRange(new CellRef(1, 1), new CellRef(2, 2))]);
    }

    [Fact]
    public void A_stray_cell_in_the_last_row_and_column_counts_as_one_cell()
    {
        // The rectangle these two span is 17,179,869,184 cells, and one letter typed at the end of a sheet
        // cost the whole document while it was that rectangle which counted. What the file holds is two.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="1048576"><c r="XFD1048576"><v>2</v></c></row></sheetData>""");

        run.Fault.ShouldBeNull();
        run.Only.StatedCells.ShouldBe(2);
        run.Budget.Committed.ShouldBe(2);
        run.Only.Sheet.Rows[^1].Cells.ShouldHaveSingleItem().Ref
            .ShouldBe(new CellRef(CellRef.MaxRow, CellRef.MaxColumn));
    }

    [Fact]
    public void More_cells_than_the_cap_are_W8108_at_exit_4()
    {
        // The cap is lowered rather than the sheet grown: the assertion is about the accounting and not about
        // fifty million cells in a unit test.
        WorksheetRunResult run = Run(ThreeCells, Capped(2));

        run.FaultCode.ShouldBe(SecurityWarnings.UsedRangeCellsExceeded);
        run.Fault.ShouldNotBeNull().Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        run.ExitCode.ShouldBe(4);
        run.Status.ShouldBe(ReportStatus.ResourceLimit);

        // The message quotes the measured total and the cap that refused it (§10.4).
        run.Warning(SecurityWarnings.UsedRangeCellsExceeded).Message
            .ShouldBe("Cells in the file total 3; limit is 2 (RENDLIO_MAX_CELLS)");
    }

    [Fact]
    public void As_many_cells_as_the_cap_are_allowed()
    {
        // The registry row is a maximum, so the boundary belongs on the permitted side.
        WorksheetRunResult run = Run(ThreeCells, Capped(3));

        run.Fault.ShouldBeNull();
        run.Only.StatedCells.ShouldBe(3);
    }

    [Fact]
    public void The_cap_is_a_workbook_total_and_not_a_per_sheet_one()
    {
        // FS-12 §5 spells the row "cells (workbook total)": two sheets of nine cells each breach a cap of
        // twelve that neither reaches alone.
        var budget = new UsedRangeBudget(12);

        budget.Commit(9);
        Should.Throw<ResourceLimitException>(() => budget.Commit(9))
            .Kind.ShouldBe(LimitKind.UsedRangeCells);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_count_is_tested_before_the_cell_behind_it_is_read(bool inOneRow)
    {
        // A sheet that crosses the cap is refused while it is being read, not after: the breach lands on the
        // thirteenth cell of a thousand, and twelve were read. In one row as well, where @r going back and
        // forth between two columns makes a row without an end of cells, of which two are kept.
        var body = new StringBuilder(inOneRow ? """<sheetData><row r="1">""" : "<sheetData>");
        for (int cell = 1; cell <= 1000; cell++)
        {
            string number = cell.ToString(CultureInfo.InvariantCulture);
            body.Append(
                inOneRow
                    ? $"""<c r="{(cell % 2 == 0 ? "B" : "A")}1"><v>1</v></c>"""
                    : $"""<row r="{number}"><c r="A{number}"><v>1</v></c></row>""");
        }

        body.Append(inOneRow ? "</row></sheetData>" : "</sheetData>");
        var recorder = new RecordingCellValueReader();

        WorksheetRunResult run = Run(body.ToString(), Capped(12), valueReader: recorder);

        run.FaultCode.ShouldBe(SecurityWarnings.UsedRangeCellsExceeded);
        run.Warning(SecurityWarnings.UsedRangeCellsExceeded).Message.ShouldStartWith("Cells in the file total 13;");
        recorder.Locations.Count.ShouldBe(12);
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

    // §4.3's failure branches: "value becomes Text(raw)", never a guess and never a silent blank.
    [InlineData("""><v>not-a-number</v>""", "not-a-number", ParseWarnings.UnparseableNumericValue)]

    // Non-finite. `double.TryParse` matches NumberFormatInfo.InvariantInfo's NaNSymbol and
    // PositiveInfinitySymbol regardless of the NumberStyles flags, and since .NET Core 3.0 an
    // overflowing literal returns true with ±∞ instead of failing — so all four of these reach
    // the parse as successes. §4.3 asks for a *round-trip* parse, and 1e309 → +∞ is not a
    // round-trip of anything: it is the failure branch, and taking it as success would be a
    // silent approximation. Rendlio.Ir also treats non-finite as a hard error
    // (CanonicalJsonBuilder.FormatPt throws), so letting one through converts a reportable
    // warning into an exit-5 crash on a ~1 KB file.
    [InlineData("""><v>NaN</v>""", "NaN", ParseWarnings.UnparseableNumericValue)]
    [InlineData("""><v>Infinity</v>""", "Infinity", ParseWarnings.UnparseableNumericValue)]
    [InlineData("""><v>-Infinity</v>""", "-Infinity", ParseWarnings.UnparseableNumericValue)]
    [InlineData("""><v>1e309</v>""", "1e309", ParseWarnings.UnparseableNumericValue)]

    // §4.3's t="d" row: a text §4.4 has no number for is kept as Text + W1022. 1899 precedes the
    // 1900 epoch; the second carries a UTC offset; the third is not an ISO 8601 date-time at all
    // (FS-01 OPEN-30 (b)).
    [InlineData("""t="d"><v>1899-12-31</v>""", "1899-12-31", ParseWarnings.IsoDateOutOfRange)]
    [InlineData("""t="d"><v>2026-01-01T00:00:00+02:00</v>""", "2026-01-01T00:00:00+02:00", ParseWarnings.IsoDateOutOfRange)]
    [InlineData("""t="d"><v>01/01/2026</v>""", "01/01/2026", ParseWarnings.IsoDateOutOfRange)]

    // A @t outside ST_CellType — W2010 quoting the attribute value rather than the cell's, then
    // the same literal-text reading §4.3's own failure branches use (OPEN-30 (d)). The `quoted`
    // argument is what makes this row the control for every other one: an attribute's token is a
    // producer's, so it stays in the message where the cell's own value may not.
    [InlineData("""t="zzz"><v>7</v>""", "7", ParseWarnings.UnknownEnumValue, "zzz")]
    public void A_value_that_is_not_what_its_type_declares_is_kept_as_text_and_reported(
        string cell,
        string expected,
        string code,
        string? quoted = null)
    {
        // FS-00 §3: no silent approximation. The characters the file carries are what renders, and
        // the report says the cell was not read as the type it declared — one warning, one
        // approximated occurrence. Exit 1, not 2: something was rendered.
        WorksheetRunResult run = Run(
            string.Create(CultureInfo.InvariantCulture, $"""<sheetData><row r="1"><c r="A1" {cell}</c></row></sheetData>"""));

        CellText.Of(run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem())
            .ShouldBe([expected]);

        ReportWarning warning = run.Warning(code);
        if (quoted is null)
        {
            // The value is the cell's own, so the message states the rule and the location states
            // the cell — FS-09 §5 keeps cell contents out of the report and FS-01 §Warning codes
            // gives these templates no hole to carry one in. Asserted per row rather than once on
            // the template, because a template with no hole still leaks if a call site puts the
            // value in the *location* or the detail.
            warning.Message.ShouldNotContain(expected);
            warning.Location.ShouldNotBeNull().Ref.ShouldBe("A1");
        }
        else
        {
            warning.Message.ShouldContain(quoted);
        }

        run.ExitCode.ShouldBe(1);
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

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    [InlineData(" true\n", true)]
    public void A_boolean_is_one_of_four_words_and_the_blanks_around_it_are_not_part_of_it(string raw, bool expected)
    {
        WorksheetRunResult run = Run($"""<sheetData><row r="1"><c r="A1" t="b"><v>{raw}</v></c></row></sheetData>""");

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(new CellValue.Boolean(expected));
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(0);
    }

    [Theory]
    [InlineData("n")]
    [InlineData("s")]
    [InlineData("b")]
    [InlineData("e")]
    [InlineData("d")]
    public void A_v_that_holds_only_blanks_is_no_value(string type)
    {
        foreach (string v in (string[])["<v/>", "<v></v>", "<v> </v>", "<v>&#10;</v>"])
        {
            WorksheetRunResult run = Run($"""<sheetData><row r="1"><c r="A1" t="{type}">{v}</c></row></sheetData>""");

            run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
                .Value.ShouldBe(CellValue.Blank.Instance, v);
            run.Report.Warnings.ShouldBeEmpty(v);
        }
    }

    [Theory]
    [InlineData("<f>A2</f>", "  a  b ")]
    [InlineData("<f t=\"shared\" si=\"0\"/>", "  a  b ")]
    [InlineData("<f t=\"array\" ref=\"A1\">A2</f>", "  a  b ")]
    [InlineData("", "a  b")]
    public void The_text_of_a_formula_of_any_kind_keeps_the_blanks_around_it(string formula, string expected)
    {
        WorksheetRunResult run = Run(
            $"""<sheetData><row r="1"><c r="A1" t="str">{formula}<v>  a  b </v></c></row></sheetData>""");

        CellText.Of(run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()).ShouldBe([expected]);
    }

    [Fact]
    public void The_blanks_around_any_other_value_of_a_formula_are_not_part_of_it()
    {
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1" t="b"><f>TRUE()</f><v> 1 </v></c>"""
            + """<c r="B1" t="e"><f>NA()</f><v>&#10;#N/A</v></c><c r="C1"><f>2</f><v> 2 </v></c></row></sheetData>""");

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.Select(static cell => cell.Value).ShouldBe(
            [new CellValue.Boolean(true), new CellValue.Error(CellError.NA), new CellValue.Number(2)]);
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Theory]

    // xsd:boolean is case-sensitive, so an implementation that reached for bool.TryParse would
    // read this one and say nothing.
    [InlineData("TRUE")]

    // Outside the set numerically, on either side of it.
    [InlineData("2")]
    [InlineData("-1")]
    public void A_boolean_outside_the_four_words_is_false_and_reported(string raw)
    {
        // §4.3 gives the `b` row no W1xxx code for a value outside its set, so the reading is the
        // module's own W2010 — "unknown enum value, default used" — plus one approximated
        // occurrence, recorded as FS-01 OPEN-30 (a). FALSE is the default because it is the value
        // `0` names and the one a missing flag means everywhere else in the format: a cell that
        // rendered TRUE here would be inventing a value the file does not carry, and FS-00 §3's R2
        // wants the entry at the decision point rather than a silent guess.
        WorksheetRunResult run = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<sheetData><row r="1"><c r="A1" t="b"><v>{raw}</v></c></row></sheetData>"""));

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(new CellValue.Boolean(false));

        // One warning, naming the subject and the place it was read — but not the value. W2010's
        // hole is an attribute's token at every other call site and would be a *cell's* content
        // here, which FS-09 §5 forbids, so this site passes the marker and lets the `{attr}` hole
        // and the location carry the diagnosis (FS-01 §Warning codes, OPEN-30 (a)).
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(1);
        ReportWarning warning = run.Warning(ParseWarnings.UnknownEnumValue);
        warning.Message.ShouldNotContain(raw);
        warning.Message.ShouldContain(ParseWarnings.WithheldValue);
        warning.Message.ShouldContain("""c/v (@t="b")""");
        warning.Location.ShouldNotBeNull().Ref.ShouldBe("A1");

        run.Feature(Features.F_PARSE_CellValues, FeatureStatus.Approximated)
            .Locations.Select(static location => location.Ref).ShouldContain("A1");

        // Approximated, not unsupported: something rendered, so exit stays at 1 like every other
        // §4.3 failure branch.
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void No_part_of_the_report_carries_a_cells_own_text()
    {
        // FS-09 §5: a diagnose report "must not include cell contents — detail strings and
        // message templates are static text + counts + locations, plus the markup tokens a
        // producer wrote", and a cell's value is never one of them. One sentinel is driven
        // through every §4.3 branch that holds the cell's own characters at the moment it reports
        // (the five FS-01 §Warning codes names), and the *sealed* report is read back — so a call
        // site that reaches for the value again fails here whatever it puts it in, not only if it
        // puts it in a template hole.
        //
        // WorksheetRun seals in ReportMode.Diagnose, which is the mode the rule is written for and
        // the one FS-16 §3.4's privacy job runs.
        const string Sentinel = "salary-411982-Q3";

        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<sheetData><row r="1"><c r="A1"><v>{Sentinel}</v></c><c r="B1" t="s"><v>{Sentinel}</v></c><c r="C1" t="b"><v>{Sentinel}</v></c><c r="D1" t="e"><v>{Sentinel}</v></c><c r="E1" t="d"><v>{Sentinel}</v></c></row></sheetData>"""));

        // Not vacuous: each branch really fired once, so the sweep below has all five to sweep. A
        // sentinel that stopped reaching one of them — by parsing as a number, say — would
        // otherwise make this test quietly weaker rather than red.
        foreach (string code in (string[])
        [
            ParseWarnings.UnparseableNumericValue,
            ParseWarnings.SharedStringIndexOutOfRange,
            ParseWarnings.UnknownEnumValue,
            ParseWarnings.UnknownErrorLiteral,
            ParseWarnings.IsoDateOutOfRange,
        ])
        {
            run.Count(code).ShouldBe(1, customMessage: code);
        }

        // What the user actually receives, read whole: CompatibilityReportSerializer's
        // canonical text is the surface FS-09 §5 speaks about, and searching it is the only form
        // of this sweep that states the claim in the comment above. Enumerating fields by hand
        // cannot — ReportLocation alone has three components (Sheet, Ref, ObjectId), and a block
        // added to the report later would sit outside a hand-kept list from the day it landed.
        //
        // Sound only because the sentinel survives JSON escaping unchanged: one carrying a quote
        // or a backslash would be written into the report and still not be found by a literal
        // search, which would leave this sweep vacuous rather than red.
        JsonEncodedText.Encode(Sentinel).Value.ShouldBe(Sentinel);
        Leaks(CompatibilityReportSerializer.ToJson(run.Report)).ShouldBeFalse("canonical report JSON");

        // The same sweep entry by entry. The read above subsumes it; this one survives because it
        // names the code or the feature id that leaked, where the whole-document read can only say
        // that something did.
        foreach (ReportWarning warning in run.Warnings)
        {
            Leaks(warning.Message).ShouldBeFalse(warning.Code);
            LeaksLocation(warning.Location).ShouldBeFalse(warning.Code);
        }

        foreach (FeatureEntry entry in run.Features)
        {
            Leaks(entry.Detail).ShouldBeFalse(entry.Id);
            foreach (ReportLocation location in entry.Locations)
            {
                LeaksLocation(location).ShouldBeFalse(entry.Id);
            }
        }

        // And the characters did reach the *model*, which is where §4.3 puts them — A1 renders as
        // the literal text the file carries. Without this the test would pass just as well on an
        // engine that dropped the value instead of declining to publish it.
        CellText.Of(run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells[0]).ShouldBe([Sentinel]);

        // Case-insensitively, because a leak that arrived through a fold would still be the
        // workbook's data — and *ordinally*, so the comparison does not read ICU, which differs
        // between this box and the Linux runner (DEVELOPMENT §6 row 3).
        static bool Leaks(string? published) =>
            published?.Contains(Sentinel, StringComparison.OrdinalIgnoreCase) ?? false;

        // All three components, so a call site that built ReportLocation(sheet: raw, …) is caught
        // by the per-entry sweep too and not only by the whole-document one.
        static bool LeaksLocation(ReportLocation? location) =>
            Leaks(location?.Sheet) || Leaks(location?.Ref) || Leaks(location?.ObjectId);
    }

    [Theory]

    // The shape the fixture carries, so the two drives agree on it.
    [InlineData("#WHAT!")]

    // A literal that only nearly misses one of the fourteen. A case fold is a separate string under
    // the reader's ordinal lookup, and it has to survive as itself rather than being normalised
    // into the kind it resembles.
    [InlineData("#n/a")]
    [InlineData("#REF!!")]

    // Encoding, not just characters: a literal outside ASCII and one outside the BMP. The reader
    // hands the `v` text through unchanged and the record compares it ordinally, so nothing on
    // this path may normalise, fold or re-encode it — and the surrogate pair has to survive as one
    // rune rather than as two lone halves.
    [InlineData("#ФУ!")]
    [InlineData("#💥!")]
    public void An_unknown_error_literal_reaches_the_model_as_its_own_text(string literal)
    {
        // §4.3: "anything else → Unknown carrying that text on CellValue.Error.Literal, which
        // FS-02 §13 renders" — OPEN-30 (e), settled. The warning quoted the literal before this
        // member existed; what the member adds is that the characters leave the parse on the
        // *value*, where a formatter can reach them, rather than only on a diagnostics channel.
        // That is now the only place they leave it: FS-09 §5 keeps them out of the report, so the
        // carrier is what makes the loss recoverable at all rather than a convenience.
        WorksheetRunResult run = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<sheetData><row r="1"><c r="A1" t="e"><v>{literal}</v></c></row></sheetData>"""));

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(new CellValue.Error(CellError.Unknown, literal));

        // One warning naming the literal, one approximated occurrence, exit 1 — the same shape
        // every other §4.3 failure branch reports with, and unchanged by the new carrier.
        run.Count(ParseWarnings.UnknownErrorLiteral).ShouldBe(1);
        run.Feature(Features.F_PARSE_CellValues, FeatureStatus.Approximated)
            .Locations.Select(static location => location.Ref).ShouldContain("A1");
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_t_e_cell_with_no_value_is_blank_rather_than_an_empty_literal()
    {
        // The control the theory above needs: §4.3 gives an absent `v` no error at all, so this
        // cell is Blank and silent. Without it, "" and "no v" would be one case and a reader that
        // collapsed them could not be caught — and collapsing them the other way would report
        // W1018 for a cell that states no literal.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1" t="e"/></row></sheetData>""");

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(CellValue.Blank.Instance);
        run.Has(ParseWarnings.UnknownErrorLiteral).ShouldBeFalse();
    }

    [Theory]

    // The attribute half of the same defect. A non-finite row height or column width names no
    // measurable geometry, and FS-03 consumes both — so it is reported and defaulted with every
    // other value outside an attribute's declared set (W2010, FS-01 OPEN-19).
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1e309")]
    public void A_non_finite_row_height_or_column_width_is_W2010_and_defaults(string raw)
    {
        WorksheetRunResult run = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<cols><col min="1" max="1" width="{raw}"/></cols><sheetFormatPr defaultRowHeight="{raw}"/><sheetData><row r="1" ht="{raw}"><c r="A1"><v>1</v></c></row></sheetData>"""));

        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(3);
        run.Only.Sheet.Rows.ShouldHaveSingleItem().HeightPt.ShouldBeNull();
        run.Only.Sheet.Columns.ShouldHaveSingleItem().WidthChars.ShouldBeNull();
        run.Only.Sheet.Format.DefaultRowHeightPt.ShouldBeNull();
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("true", true)]
    [InlineData("0", false)]
    [InlineData(null, false)]
    public void The_zeroHeight_flag_comes_back_off_sheetFormatPr(string? stated, bool expected)
    {
        // The attribute whose whole effect is on rows that are not in the file: FS-03 §3.1 gives a
        // zeroHeight sheet's row-less rows a height of 0, so a grid builder handed the sheet
        // without this flag cannot tell one from an ordinary sheet — there is no row to look at.
        // Read here with the other four sheetFormatPr attributes; what it MEANS is FS-03's.
        WorksheetRunResult run = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<sheetFormatPr defaultRowHeight="15"{(stated is null ? "" : $""" zeroHeight="{stated}" """)}/><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>"""));

        run.Only.Sheet.Format.ZeroHeight.ShouldBe(expected);

        // The row that IS in the file is untouched by it — §3.1 scopes the rule to rows without an
        // entry, and the reader must not fold the sheet flag into the rows it read.
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Hidden.ShouldBeFalse();
    }

    [Fact]
    public void A_malformed_zeroHeight_is_W2010_and_defaults_to_false()
    {
        // xsd:boolean's lexical space, on the same terms as every other flag the pass reads
        // (W2010, FS-01 OPEN-19). False rather than true is the direction that matters: the
        // failure mode of the other reading is a sheet whose every unstated row silently
        // disappears from the page.
        WorksheetRunResult run = Run(
            """<sheetFormatPr defaultRowHeight="15" zeroHeight="maybe"/><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""");

        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(1);
        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("sheetFormatPr/@zeroHeight");
        run.Only.Sheet.Format.ZeroHeight.ShouldBeFalse();
    }

    [Fact]
    public void A_malformed_cell_ph_is_read_once_and_reported_once()
    {
        // `c/@ph` has exactly one reader. §4.3 routes the attribute to §4.9's detect-only channel
        // and the streamed pass reads it there; a second read in the value seam — which is what
        // this front originally shipped, before the FS-01 §4.3 c/@ph ruling collapsed the two —
        // parsed the same attribute twice and produced two byte-identical W2010 for one malformed
        // value. Pinned as a count, because that is the only shape the defect had.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1"><c r="A1" ph="maybe"><v>1</v></c></row></sheetData>""");

        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(1);
        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("c/@ph");

        // xsd:boolean's fallback is false, so a value outside the lexical space does not make the
        // sheet display phonetics — §4.9's escalation needs a flag that actually read true.
        run.Has(ParseWarnings.PhoneticGuidePresent).ShouldBeFalse();
        run.Only.Sheet.Detections.Phonetic.ShouldBeFalse();
    }

    [Fact]
    public void A_cell_with_no_v_is_blank_and_not_a_deviation()
    {
        WorksheetRunResult run = Run("""<sheetData><row r="1"><c r="A1"/></row></sheetData>""");

        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(CellValue.Blank.Instance);
        run.HasFeature(Features.F_PARSE_CellValues, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_CellValues, FeatureStatus.Skipped).ShouldBeFalse();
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

    [Theory]
    [InlineData(999, 0)]
    [InlineData(1000, 1)]
    [InlineData(2000, 2)]
    public void The_row_loop_takes_one_checkpoint_every_thousand_rows(int rows, int expected)
    {
        // FS-12 §6 item 2 — "every 1,000 rows inside worksheet parsing" — the one acceptance line
        // of this WI that nothing else pins. A cadence one order of magnitude off is a deadline
        // that arrives one order of magnitude late, and no other assertion would notice.
        //
        // Measured as a *difference*, not an absolute: the pass also takes one checkpoint at the
        // end of the part (so a workbook of ten thousand tiny sheets still observes cancellation),
        // and the graph walk takes its own. Only the slope is the cadence.
        var probe = new CheckpointProbe();
        using ResourceGovernor governor = probe.Governor();

        // Run 1 measures one run's fixed cost: the graph walk's parts plus the pass's
        // end-of-part checkpoint. Run 2 is the same package shape plus the rows, so subtracting
        // twice the fixed cost leaves the cadence and nothing else.
        _ = WorksheetRun.Build(Package("<sheetData/>"), governor: governor);
        int fixedCost = probe.Checkpoints;

        _ = WorksheetRun.Build(Package(Rows(rows)), governor: governor);

        (probe.Checkpoints - (2 * fixedCost)).ShouldBe(expected);
    }

    [Fact]
    public void A_sheetView_extension_list_is_not_read_as_the_sheets_own()
    {
        // `sheetViews`/`sheetView` are walked into so @rightToLeft can be read from the child, so
        // without consuming `sheetView` whole a view's own extLst reaches the dispatch seam and is
        // read as the *sheet's* — which is what FS-01 §3 scopes the row to ("x14 conditional
        // formatting … handed to CF module"). That was harmless while nothing owned extLst; now
        // it would put an x14 twin the file hung on a pane into the sheet's CF carrier.
        //
        // Both extension lists below carry the same FS-04 §1 ext uri and the same x14 rule, so
        // only their placement can distinguish them. Exactly one arrives.
        const string x14 = """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{AA}"><x14:dataBar/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>""";
        string body = string.Create(
            CultureInfo.InvariantCulture,
            $"""<sheetViews><sheetView rightToLeft="1">{Ext(x14)}</sheetView></sheetViews><sheetData/>{Ext(x14)}""");

        WorksheetRunResult run = Run(body);

        run.Only.Sheet.ConditionalFormattingExtensions.ShouldHaveSingleItem().Id.ShouldBe("{AA}");
        run.Only.Sheet.RightToLeft.ShouldBeTrue();
    }

    [Fact]
    public void The_three_grandchildren_FS_01_names_are_read_inside_their_own_parents()
    {
        // The mirror of the misplacement rule: routing on depth *and* parent must still read the
        // three elements §3 does place one level down, in any order, and alongside the siblings
        // that share their level. Written as one sheet because the parent cursor is per-element
        // state — a reset in the wrong place would show up here and nowhere else.
        WorksheetRunResult run = Run(
            """<cols><col min="1" max="2" width="7"/></cols><sheetPr><tabColor rgb="FFFF0000"/><pageSetUpPr fitToPage="1"/></sheetPr><sheetViews><sheetView rightToLeft="1"/></sheetViews><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""");

        run.FitToPage.ShouldBe(true);
        run.Only.Sheet.RightToLeft.ShouldBeTrue();
        run.Only.Sheet.Columns.ShouldHaveSingleItem().WidthChars.ShouldBe(7);
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Index1.ShouldBe(1);
        run.ExitCode.ShouldBe(0);
    }

    [Theory]

    // A grandchild's name at its parent's own level: `pageSetUpPr` is a child of `sheetPr`, so one
    // written beside it names nothing §3 places on the worksheet.
    [InlineData("""<sheetPr/><pageSetUpPr fitToPage="1"/>""")]
    [InlineData("""<sheetViews/><sheetView rightToLeft="1"/>""")]
    [InlineData("""<cols/><col min="1" max="3" width="99"/>""")]

    // And one level too deep: the intervening element is consumed whole, so its children never
    // surface at all.
    [InlineData("""<sheetPr><outlinePr><pageSetUpPr fitToPage="1"/></outlinePr></sheetPr>""")]
    [InlineData("""<sheetViews><sheetView><pane/><sheetView rightToLeft="1"/></sheetView></sheetViews>""")]
    [InlineData("""<cols><col min="1" max="1"><col min="2" max="9" width="99"/></col></cols>""")]
    public void A_grandchild_name_at_the_wrong_level_is_ignored(string body)
    {
        // The two levels the misplacement rule has to hold at besides depth 2: a grandchild's name
        // used as a sibling of its own parent, and one nested a level below where §3 puts it.
        // Neither can reach the model — the first is refused by depth, the second because nothing
        // this pass declines to own is ever walked into.
        WorksheetRunResult run = Run(
            string.Create(CultureInfo.InvariantCulture, $"{body}<sheetData/>"));

        run.FitToPage.ShouldBeNull();
        run.Only.Sheet.RightToLeft.ShouldBeFalse();
        run.Only.Sheet.Columns.Where(static span => span.WidthChars == 99).ShouldBeEmpty();
    }

    [Theory]

    // One `mc:Ignorable` wrapper between the legitimate parent and the misplaced grandchild. The
    // wrapper follows the parent it impersonates, which is what made the parent cursor go stale.
    [InlineData("""<cols><col min="1" max="2" width="7"/></cols><foo:ext><col min="5" max="9" width="99"/></foo:ext>""")]
    [InlineData("""<sheetViews/><foo:ext><sheetView rightToLeft="1"/></foo:ext>""")]
    [InlineData("""<sheetPr/><foo:ext><pageSetUpPr fitToPage="1"/></foo:ext>""")]

    // Nested two deep inside foreign markup, and after an unrelated parent — the two controls that
    // isolate the mechanism rather than the symptom.
    [InlineData("""<cols/><foo:a><foo:b><col min="5" max="9" width="99"/></foo:b></foo:a>""")]
    [InlineData("""<sheetData/><foo:ext><col min="5" max="9" width="99"/></foo:ext>""")]
    public void A_grandchild_inside_ignorable_markup_does_not_reach_the_model(string body)
    {
        // FS-01 §2.3: "mc:Ignorable attributes are honoured by ignoring unknown attributes/elements
        // in listed namespaces without warning." Walking into one and adopting its child is not
        // ignoring it — so a foreign element is consumed whole, exactly as a SpreadsheetML name this
        // pass does not own already is.
        //
        // Before that, `Run` stepped over a foreign element without consuming it, which left
        // `_openChild` naming the *previous* sibling: a `col` one level inside `<foo:ext>` then
        // passed `Inside(cols)` and landed in `Sheet.Columns`, and a `sheetView` set the sheet's
        // whole reading direction from markup the file placed elsewhere. Ordinary in-contract
        // input, not a hostile shape — `cols` followed by a producer extension is a normal layout.
        WorksheetRunResult run = Run(string.Create(CultureInfo.InvariantCulture, $"{body}<sheetData/>"));

        run.Only.Sheet.Columns.Where(static span => span.WidthChars == 99).ShouldBeEmpty();
        run.Only.Sheet.RightToLeft.ShouldBeFalse();
        run.FitToPage.ShouldBeNull();

        // §2.3 says "without warning", so ignoring it is silent — the run is as clean as the
        // control without the wrapper.
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Consuming_foreign_markup_does_not_swallow_an_alternate_content_branch()
    {
        // The one way the fix above could regress something. §2.3's filter hides
        // mc:AlternateContent / mc:Choice / mc:Fallback and splices the selected branch's *content*
        // — which is SpreadsheetML, so it must still be dispatched. If the filter ever surfaced the
        // mc: elements themselves they would now be consumed as foreign, and a whole branch of a
        // perfectly ordinary file would vanish. Asserted at both levels, because the depths the
        // routing keys on are what the filter adjusts: a spliced `sheetData` has to arrive at
        // depth 1 and a spliced `col` inside a real `cols` at depth 2.
        WorksheetRunResult run = Run(
            """<cols><mc:AlternateContent><mc:Fallback><col min="1" max="2" width="7"/></mc:Fallback></mc:AlternateContent></cols><mc:AlternateContent><mc:Fallback><sheetData><row r="1"><c r="A1"><v>5</v></c></row></sheetData></mc:Fallback></mc:AlternateContent>""");

        run.Only.Sheet.Columns.ShouldHaveSingleItem().WidthChars.ShouldBe(7);
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(new CellValue.Number(5));
    }

    [Theory]

    // The misplaced element one level down, reached through the branch: `sheetPr`, `sheetViews`
    // and `cols` are the three the pass walks into, so they are the three a wrapper can hide
    // something inside of.
    [InlineData("""<sheetPr><mc:AlternateContent><mc:Fallback><sheetData><row r="1"><c r="A1"><v>7</v></c></row></sheetData></mc:Fallback></mc:AlternateContent></sheetPr>""")]
    [InlineData("""<sheetFormatPr defaultRowHeight="15"/><cols><mc:AlternateContent><mc:Fallback><sheetFormatPr defaultRowHeight="200"/></mc:Fallback></mc:AlternateContent></cols>""")]
    [InlineData("""<sheetViews><mc:AlternateContent><mc:Fallback><drawing r:id="rIdX"/><legacyDrawing r:id="rIdY"/></mc:Fallback></mc:AlternateContent></sheetViews>""")]

    // A branch nested inside markup §2.3 says to ignore: the wrapper is consumed whole, so the
    // filter never gets to splice anything out of it.
    [InlineData("""<cols><col min="1" max="2" width="7"/></cols><foo:ext><mc:AlternateContent><mc:Fallback><col min="5" max="9" width="99"/></mc:Fallback></mc:AlternateContent></foo:ext>""")]

    // And the other direction — a branch at the top level splices a *grandchild* name up to
    // depth 1, where §3 does not place it either.
    [InlineData("""<sheetViews/><mc:AlternateContent><mc:Fallback><sheetView rightToLeft="1"/></mc:Fallback></mc:AlternateContent>""")]
    [InlineData("""<sheetPr/><mc:AlternateContent><mc:Fallback><pageSetUpPr fitToPage="1"/></mc:Fallback></mc:AlternateContent>""")]
    public void A_misplaced_element_wrapped_in_markup_compatibility_still_does_not_reach_the_model(string body)
    {
        // The obvious way to defeat routing that keys on depth: wrap the misplaced element in an
        // `mc:AlternateContent`, whose branch content the §2.3 filter re-reports two levels
        // shallower than it is written. That arithmetic is what the routing rests on, so the two
        // belong in one test rather than one each — the filter and the routing were each verified
        // alone, and this is the composition neither covers.
        //
        // Each body places its marker where the arithmetic would land it on a case arm if the
        // subtraction and the parent cursor did not agree, and nothing else in the sheet carries
        // that value: rows at all, a 99-char span, a 200pt default height, an RTL flag, a
        // fitToPage, or a drawing relationship.
        WorksheetRunResult run = Run(string.Create(CultureInfo.InvariantCulture, $"{body}<sheetData/>"));

        run.Only.Sheet.Rows.ShouldBeEmpty();
        run.Only.Sheet.Columns.Where(static span => span.WidthChars == 99).ShouldBeEmpty();
        run.Only.Sheet.Format.DefaultRowHeightPt.ShouldNotBe(200);
        run.Only.Sheet.RightToLeft.ShouldBeFalse();
        run.FitToPage.ShouldBeNull();
        run.Only.DrawingRelationshipId.ShouldBeNull();
        run.Only.LegacyDrawingRelationshipId.ShouldBeNull();

        // §3 ignores `dimension` so a file cannot state its own extent; a `sheetData` smuggled in
        // through a branch would be that door by another route.
        run.Only.StatedCells.ShouldBe(0);

        // §2.3 ignores this content "without warning", so refusing it is silent.
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Markup_compatibility_inside_sheet_data_still_yields_the_rows_and_cells_it_wraps()
    {
        // The mirror of the theory above, and the half that keeps it from being vacuous: the same
        // arithmetic has to *find* rows and cells spliced out of a branch, at the two levels
        // `sheetData` and `row` count on. Drop the filter's subtraction and the misplaced cases
        // above stay refused — they simply arrive deeper — so only this direction tells a working
        // splice from a broken one.
        WorksheetRunResult wrappedRow = Run(
            """<sheetData><mc:AlternateContent><mc:Fallback><row r="1"><c r="A1"><v>7</v></c></row></mc:Fallback></mc:AlternateContent></sheetData>""");

        wrappedRow.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(new CellValue.Number(7));
        wrappedRow.Only.StatedCells.ShouldBe(1);

        WorksheetRunResult wrappedCell = Run(
            """<sheetData><row r="1"><mc:AlternateContent><mc:Fallback><c r="A1"><v>7</v></c></mc:Fallback></mc:AlternateContent></row></sheetData>""");

        wrappedCell.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem()
            .Value.ShouldBe(new CellValue.Number(7));

        // An understood `mc:Choice` beats the `mc:Fallback` at grandchild depth too — a won Choice
        // is spliced by the same push, but only the Fallback path was pinned.
        WorksheetRunResult chosen = Run(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<cols><mc:AlternateContent><mc:Choice Requires="x14ac" xmlns:x14ac="{OoxmlNamespaces.SpreadsheetMlAc}"><col min="1" max="2" width="7"/></mc:Choice><mc:Fallback><col min="1" max="2" width="3"/></mc:Fallback></mc:AlternateContent></cols><sheetData/>"""));

        chosen.Only.Sheet.Columns.ShouldHaveSingleItem().WidthChars.ShouldBe(7);
    }

    [Theory]

    // A foreign sibling inside `sheetData` wrapping a row, and inside `row` wrapping a cell.
    // Consuming the wrapper is what drops what is inside it; the sibling after it is what shows
    // the pass carried on from the right place.
    [InlineData(
        """<sheetData><foo:ext><row r="1"><c r="A1"><v>7</v></c></row></foo:ext><row r="2"><c r="A2"><v>9</v></c></row></sheetData>""")]
    [InlineData(
        """<sheetData><row r="2"><foo:ext><c r="A1"><v>7</v></c></foo:ext><c r="A2"><v>9</v></c></row></sheetData>""")]
    public void Ignorable_markup_inside_sheet_data_is_consumed_and_the_pass_carries_on(string body)
    {
        // §2.3 at the two levels below the element dispatch. Characterisation rather than a
        // behaviour change: before these loops consumed foreign markup they stepped over it, and
        // the level guards refused what was inside either way. Pinned because the shape a future
        // refactor gets wrong is exactly the one OPEN-23 (f) came from — walking into markup §2.3
        // says to ignore, and adopting a child of it.
        WorksheetRunResult run = Run(body);

        Row row = run.Only.Sheet.Rows.ShouldHaveSingleItem();
        row.Index1.ShouldBe(2);
        Cell cell = row.Cells.ShouldHaveSingleItem();
        cell.Ref.Col1.ShouldBe(1);
        cell.Value.ShouldBe(new CellValue.Number(9));
        run.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""<cols><col min="1" max="2" width="7"/></cols><mergeCells><col min="5" max="9" width="99"/></mergeCells>""")]
    [InlineData("""<sheetViews/><extLst><sheetView rightToLeft="1"/></extLst>""")]
    [InlineData("""<sheetPr/><dataValidations><pageSetUpPr fitToPage="1"/></dataValidations>""")]
    public void A_grandchild_misplaced_inside_an_owned_element_is_not_adopted(string body)
    {
        // Each wrapper below is a worksheet child some reader owns — `mergeCells`
        // (MergedCellsReader), `extLst` (ConditionalFormattingReader), `dataValidations`
        // (DetectOnlyContent) — and each holds a grandchild the pass *does* read, one level
        // deeper than §3 puts it. What the pass may lose to that is the element's own content,
        // and nothing else.
        //
        // Two things have to hold together for that. Every owner consumes its element whole, so
        // the pass never arrives inside one; and the parent cursor is assigned for *every*
        // worksheet child, owned ones included, so a `col` or a `sheetView` that did surface
        // there matches no parent and is consumed. Move that assignment onto the arms that walk
        // into an element, or let one owner return without consuming, and this goes red while
        // every other case in the file stays green.
        WorksheetRunResult run = Run(string.Create(CultureInfo.InvariantCulture, $"{body}<sheetData/>"));

        run.Only.Sheet.Columns.Where(static span => span.WidthChars == 99).ShouldBeEmpty();
        run.Only.Sheet.RightToLeft.ShouldBeFalse();
        run.FitToPage.ShouldBeNull();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void An_element_nested_where_FS_01_does_not_put_it_is_not_claimed()
    {
        // The general form of the case above: §3's list names the worksheet's *own* children, so an
        // element is only claimed for a sibling module at that depth. Anything else is consumed
        // whole rather than walked into, so its children can never be read as the sheet's.
        //
        // Asserted through the owner's own output rather than through a recording handler: a
        // `mergeCells` inside `sheetPr` that reached §4.7's reader would put `A1:B2` on the
        // sheet, which is a range the file never declared at that depth.
        WorksheetRunResult run = Run(
            """<sheetPr><outlinePr summaryBelow="1"/><mergeCells count="1"><mergeCell ref="A1:B2"/></mergeCells></sheetPr><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData>""");

        run.Only.Sheet.Merges.ShouldBeEmpty();
        run.Only.Sheet.Rows.ShouldHaveSingleItem().Cells.ShouldHaveSingleItem();
    }

    [Fact]
    public void A_row_skipped_for_being_off_the_grid_still_moves_the_implicit_cursor()
    {
        // §3's implicit rule is "previous row + 1", and the previous row is the one just read
        // whatever became of it. Leaving the cursor behind would put the next implicit row at
        // row 1 — a place the file never named — which is relocating data rather than skipping it.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1048577"><c><v>1</v></c></row><row><c><v>2</v></c></row></sheetData>""");

        // Both rows are refused, and the second names the index the cursor produced — 1 048 578 —
        // rather than silently landing at row 1.
        run.Only.Sheet.Rows.ShouldBeEmpty();
        run.Warnings
            .Where(static warning => warning.Code == ParseWarnings.CellOutsideSheetLimits)
            .Select(static warning => warning.Message)
            .ShouldSatisfyAllConditions(
                messages => messages.Count().ShouldBe(2),
                messages => messages.Last().ShouldContain("1048578"));
    }

    [Fact]
    public void A_row_skipped_for_being_off_the_grid_does_not_make_the_sheet_unordered()
    {
        // The other half: _maxRowIndex must not advance with the cursor, or a following perfectly
        // ordered row would look like §3's out-of-order case and claim a normalisation that never
        // happened.
        WorksheetRunResult run = Run(
            """<sheetData><row r="1048577"/><row r="5"><c r="A5"><v>1</v></c></row></sheetData>""");

        run.Only.Sheet.Rows.Select(static row => row.Index1).ShouldBe([5]);
        run.Has(ParseWarnings.OutOfOrderRowsOrCells).ShouldBeFalse();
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
            ("xl/worksheets/sheet1.xml", """<?xml version="1.0"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>"""));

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

    /// <summary>Three cells that span twelve.</summary>
    private const string ThreeCells =
        """<sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="4"><c r="A4"><v>2</v></c><c r="C4"><v>3</v></c></row></sheetData>""";

    private static WorksheetRunResult Run(
        string worksheetBody,
        ResourceLimits? limits = null,
        ICellValueReader? valueReader = null) =>
        WorksheetRun.Build(Package(worksheetBody), limits, valueReader);

    /// <summary>
    /// An <c>extLst</c> holding FS-04 §1's x14 conditional-formatting <c>ext</c>. The two
    /// extension namespaces are declared on the <c>ext</c> itself, because the worksheet root
    /// <see cref="TestPackage.WithWorksheetBody"/> writes declares neither.
    /// </summary>
    /// <param name="content">The <c>ext</c>'s children.</param>
    /// <returns>The markup.</returns>
    private static string Ext(string content) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<extLst><ext uri="{ConditionalFormattingReader.X14ConditionalFormattingUri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}">{content}</ext></extLst>""");

    /// <summary>
    /// A <c>sheetData</c> of <paramref name="count"/> empty rows — one XML node each.
    /// </summary>
    /// <remarks>
    /// Empty on purpose. The row cadence is measured by counting checkpoints, and
    /// <see cref="GuardedXmlReader"/> takes its own every
    /// <see cref="ResourceGovernor.XmlNodeCheckpointInterval"/> nodes; a row carrying a cell and a
    /// value is roughly eight nodes, so a two-thousand-row sheet would cross that interval and add
    /// a checkpoint the arithmetic would blame on the row cadence.
    /// </remarks>
    private static string Rows(int count)
    {
        var body = new StringBuilder("<sheetData>");
        for (int row = 1; row <= count; row++)
        {
            body.Append(CultureInfo.InvariantCulture, $"""<row r="{row}"/>""");
        }

        return body.Append("</sheetData>").ToString();
    }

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


    /// <summary>
    /// A governor whose checkpoints can be counted. The memory probe is a checkpoint's only
    /// observable — it samples exactly once per call while the sample stays under FS-12 §7's
    /// collect threshold — so the cap is set to something no sample can reach and the probe becomes
    /// a tally.
    /// </summary>
    /// <remarks>
    /// The same rig <see cref="CheckpointCadenceTests"/> uses, kept separate rather than shared:
    /// promoting its private probe would mean editing the file that owns FS-12 §6's own coverage,
    /// and this WI's change belongs on this side of the seam.
    /// </remarks>
    private sealed class CheckpointProbe
    {
        /// <summary>
        /// A cap no sample can approach, so the memory check is reached — a checkpoint only samples
        /// when a cap is set — and returns after one sample. Not <see cref="long.MaxValue"/>: 90%
        /// of it does not survive the round trip back through <see cref="long"/>, which would force
        /// a collection and a second sample.
        /// </summary>
        private const long NonTrippingMemoryCap = 8L * 1024 * 1024 * 1024;

        internal int Checkpoints { get; private set; }

        internal ResourceGovernor Governor() => new(
            ResourceLimits.Defaults with { MaxMemoryBytes = NonTrippingMemoryCap },
            new FakeTimeProvider(),
            () =>
            {
                Checkpoints++;
                return 0L;
            },
            static () => { },
            CancellationToken.None);
    }
}
