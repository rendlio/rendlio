using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/worksheet-stream</c> — FS-01 §3's streamed worksheet pass and §4.2's A1
/// references, asserted against the committed bytes.
/// </summary>
public sealed class WorksheetStreamFixtureTests
{
    [Fact]
    public void The_sheet_format_defaults_come_back_from_sheetFormatPr()
    {
        // §3/§4.1: defaultRowHeightPt in points (FS-00 §6), customHeight as a flag, and the two
        // widths in character units. Every member of the record, so an attribute read into the
        // wrong slot cannot hide behind a null.
        Sheet().Format.ShouldBe(new SheetFormat(
            DefaultRowHeightPt: 15.75,
            CustomHeight: true,
            BaseColumnWidth: 10,
            DefaultColumnWidthChars: 12.5));
    }

    [Fact]
    public void The_rtl_flag_is_the_only_thing_read_from_sheetViews()
    {
        // §3: "read sheetView/@rightToLeft for RTL sheet flag, rest ignored". The fixture's
        // sheetView also carries @tabSelected and @zoomScale, which have nowhere to land — the
        // assertion that they were ignored is that they raised no warning (below).
        Sheet().RightToLeft.ShouldBeTrue();
    }

    [Fact]
    public void The_column_spans_come_back_in_document_order()
    {
        Sheet().Columns.ShouldBe([
            new ColumnSpan(1, 2, WidthChars: 20.25, Hidden: false, CustomWidth: true, StyleXf: 3, OutlineLevel: 1),

            // A bare hidden span: the width and style it does not state stay null rather than
            // taking a value from the span before it.
            new ColumnSpan(4, 4, WidthChars: null, Hidden: true, CustomWidth: false, StyleXf: null, OutlineLevel: 0),
        ]);
    }

    [Fact]
    public void The_rows_come_back_sparse_and_ascending()
    {
        // §4.1: "sparse, ascending Index1". Document order was 1, implicit, 4, 3, 9 — so this is
        // both the sparseness (no rows 5..8) and §3's stable-sort normalisation.
        Sheet().Rows.Select(static row => row.Index1).ShouldBe([1, 2, 3, 4, 9]);
    }

    [Fact]
    public void An_omitted_row_r_is_the_previous_row_plus_one()
    {
        // §3: "row/@r is optional — when absent the index is previous row + 1", and the same for
        // c/@r within the row. The fixture's second row element states neither, so both rules run
        // at once: the row is 2 and its cells are A2 and B2.
        Row row = Row(2);

        row.Hidden.ShouldBeTrue();
        Cells(row).ShouldBe(["A2=21", "B2=22"]);
    }

    [Fact]
    public void Out_of_order_cells_within_a_row_are_normalised_by_a_stable_sort()
    {
        // Emitted C4, A4, B4.
        Cells(Row(4)).ShouldBe(["A4=41", "B4=42", "C4=43"]);
    }

    [Fact]
    public void The_row_attributes_come_from_the_row_element()
    {
        Row row = Row(4);

        row.HeightPt.ShouldBe(24.5);
        row.CustomHeight.ShouldBeTrue();
        row.StyleXf.ShouldBe(7);
        row.CustomFormat.ShouldBeTrue();
        row.OutlineLevel.ShouldBe(2);
    }

    [Fact]
    public void A_cell_s_is_the_cells_own_format_index()
    {
        // §6.2 owns the precedence against the row and column defaults; this reader only records
        // what the cell states, and *nothing* for a cell that states nothing — the section's
        // s(cell) is "cell.@s if present", so an absent @s has to stay distinguishable from an
        // explicit s="0" (FS-01 OPEN-28).
        Row row = Row(4);

        row.Cells.Single(static cell => cell.Ref.Col1 == 3).XfIndex.ShouldBe(5);
        row.Cells.Single(static cell => cell.Ref.Col1 == 1).XfIndex.ShouldBeNull();
    }

    [Fact]
    public void A_cell_without_s_takes_its_rows_format_when_the_row_is_customFormat()
    {
        // The §6.2 selection over this fixture's own markup: row 4 is customFormat="1" s="7",
        // C4 states s="5" and A4 states none, so the two resolve differently. Pinned here as well
        // as in STY/rowcol-precedence because this is the reader that has to preserve the
        // difference — a `?? 0` on c/@s would make both cells format 0 and the fixture could not
        // tell.
        Row row = Row(4);
        IReadOnlyList<ColumnSpan> columns = Sheet().Columns;

        StyleTable.StyleIndexFor(row.Cells.Single(static cell => cell.Ref.Col1 == 3), row, columns).ShouldBe(5);
        StyleTable.StyleIndexFor(row.Cells.Single(static cell => cell.Ref.Col1 == 1), row, columns).ShouldBe(7);
    }

    [Fact]
    public void A_formula_records_its_kind_and_not_its_text()
    {
        // §4.5 rule 1: every c/f becomes CellFormula(kind, hasCachedValue, null), and M1 always
        // stores null for the text. The fixture's formula carries a cached v, so the cell renders
        // from that and FS-11's W6001 has nothing to say about it.
        Cell cell = Row(3).Cells.ShouldHaveSingleItem();

        cell.Formula.ShouldBe(new CellFormula(FormulaKind.Normal, HasCachedValue: true, Text: null));
        cell.Value.ShouldBe(new CellValue.Number(32));
    }

    [Fact]
    public void Out_of_order_rows_are_normalised_and_warned_once_for_the_sheet()
    {
        WorksheetRunResult run = Run();

        // §3: W1030 "once per affected sheet" — the fixture disturbs both the row order and one
        // row's cell order, and that is still one warning, not two and not one per row.
        run.Count(ParseWarnings.OutOfOrderRowsOrCells).ShouldBe(1);
        run.Warning(ParseWarnings.OutOfOrderRowsOrCells)
            .Message.ShouldContain(ParseFixtures.WorksheetStreamSheet);

        // FS-00 §3 wants the deviation recorded where it was decided, not only warned about.
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated)
            .Detail.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_reference_outside_the_grid_is_skipped_with_W1016()
    {
        WorksheetRunResult run = Run();

        // §4.2: "a reference outside these limits → the cell is skipped with W1016". XFE is
        // column 16 385.
        run.Count(ParseWarnings.CellOutsideSheetLimits).ShouldBe(1);
        run.Warning(ParseWarnings.CellOutsideSheetLimits)
            .Message.ShouldContain(ParseFixtures.WorksheetStreamOutOfLimitsRef);

        // The cell is skipped, not the row it sits in — D9 beside it renders.
        Cells(Row(run, 9)).ShouldBe(["D9=49"]);
    }

    [Fact]
    public void A_skipped_cell_is_reported_as_skipped_rather_than_unsupported()
    {
        // §7's status policy: nothing that would have printed is lost, because no workbook can
        // address column 16 385 — so the occurrence stays at exit 1 rather than escalating to
        // `unsupported` and exit 2.
        WorksheetRunResult run = Run();

        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Skipped).ShouldBeTrue();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported).ShouldBeFalse();
        run.ExitCode.ShouldBe(1);
        run.Status.ShouldBe(ReportStatus.Warnings);
    }

    [Fact]
    public void The_drawing_and_legacy_drawing_relationships_are_recorded()
    {
        // §3's last two rows: "drawing/legacyDrawing (r:id recorded)". Recorded on this reader's
        // own per-sheet result, because §4.1's Sheet has no member for them — FS-01 OPEN-22.
        WorksheetContent content = Run().Only;

        content.DrawingRelationshipId.ShouldBe(ParseFixtures.WorksheetStreamDrawingId);
        content.LegacyDrawingRelationshipId.ShouldBe(ParseFixtures.WorksheetStreamLegacyDrawingId);

        // Resolved against the part graph's already-recorded parts rather than by a second
        // lookup, so the sheet and the images pipeline cannot disagree about which part they mean.
        content.Drawing.ShouldNotBeNull().Part.ShouldNotBeNull()
            .Name.ShouldBe(ParseFixtures.WorksheetStreamDrawingPart);
        content.LegacyDrawing.ShouldNotBeNull().Part.ShouldNotBeNull()
            .Name.ShouldBe(ParseFixtures.WorksheetStreamLegacyDrawingPart);
    }

    [Fact]
    public void Recording_the_legacy_drawing_raises_exactly_one_W1013()
    {
        // The vmlDrawing *part* detection and its W1013 belong to DetectOnlyParts, and the sheet
        // reader records the r:id without warning. Both run in this pipeline, so the fact reaches
        // the report once — two readers emitting one code would be two entries for one fact.
        WorksheetRunResult run = Run();

        run.Count(ParseWarnings.CommentsPresent).ShouldBe(1);
        run.Warning(ParseWarnings.CommentsPresent).Severity.ShouldBe(WarningSeverity.Info);

        // Located on the part, which is where §2.2 puts the detection — not on the sheet, which
        // is where the r:id was read.
        run.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Skipped)
            .Locations
            .ShouldHaveSingleItem()
            .ObjectId
            .ShouldBe(ParseFixtures.WorksheetStreamLegacyDrawingPart);
    }

    [Fact]
    public void The_fit_to_page_flag_reaches_the_print_carrier()
    {
        // §3: "pageSetUpPr/@fitToPage stored for print module" — and §4.10 is where it is stored,
        // even though the flag is a grandchild of `sheetPr` while the print elements are siblings.
        // Null would mean the sheet stated no pageSetUpPr at all, a different fact from
        // fitToPage="0".
        Run().FitToPage.ShouldBe(true);
    }

    [Fact]
    public void The_tab_colour_is_read_and_ignored()
    {
        // §3: "read tabColor ignored". Nothing on the model can hold it, so the assertion is that
        // reading it neither warned nor produced a feature occurrence of its own — the sheet's
        // only entries are the two the other tests name.
        WorksheetRunResult run = Run();

        run.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_PARSE_Worksheet, StringComparison.Ordinal))
            .Select(static entry => entry.Status)
            .OrderBy(static status => status)
            .ShouldBe([FeatureStatus.Approximated, FeatureStatus.Skipped]);
    }

    [Fact]
    public void The_merge_and_the_print_elements_are_parsed_where_they_sit()
    {
        // The three sibling-owned elements the fixture carries all sit in the document-order tail
        // after `sheetData`, so this is what proves the streamed pass reached them at all — a pass
        // that stopped at the last row would leave every one of them empty and no other assertion
        // in this file would notice.
        Sheet sheet = Sheet();

        sheet.Merges.ShouldBe([new CellRange(new CellRef(1, 1), new CellRef(1, 2))]);

        PrintSettings print = sheet.Print.ShouldNotBeNull();
        print.PageMargins.ShouldBe(new PageMargins(0.7, 0.7, 0.75, 0.75, 0.3, 0.3));
        print.PageSetup.ShouldNotBeNull().PaperSize.ShouldBe(9);
        print.PageSetup.Orientation.ShouldBe("landscape");

        // The elements the fixture does not carry stay absent, so a carrier fabricated out of
        // nothing would show up here.
        print.PrintOptions.ShouldBeNull();
        print.HeaderFooter.ShouldBeNull();
        print.RowBreaks.ShouldBeEmpty();
        print.ColumnBreaks.ShouldBeEmpty();
    }

    [Fact]
    public void The_detect_only_content_the_sheet_does_not_declare_stays_empty()
    {
        Sheet sheet = Sheet();

        // The sheet declares no hyperlinks, no validations, no tableParts and no phonetic markup.
        // Comments is true and is not this reader's doing: the sheet's own rels name a vmlDrawing,
        // which §2.2 counts among the note parts (W1013). The merge the sheet *does* declare is the
        // previous test's subject.
        sheet.Hyperlinks.ShouldBeEmpty();
        sheet.Detections.ShouldBe(SheetDetections.None with { Comments = true });
    }

    [Fact]
    public void The_used_range_is_computed_from_the_cells_and_not_from_dimension()
    {
        // §3: "dimension (ignored; used range computed from actual cells)". The fixture declares
        // A1:XFD9 — 147 456 cells — while its cells span A1:D9. Trusting the element is half of
        // FS-12's threat T9, so the number that reaches the W8108 budget has to be the small one.
        WorksheetRunResult run = Run();

        run.Only.UsedRangeCells.ShouldBe(36);
        run.Budget.Committed.ShouldBe(36);
    }

    [Fact]
    public void Every_cell_value_is_the_number_the_file_states()
    {
        // The whole grid in one assertion, so a value landing in the wrong cell cannot pass by
        // agreeing with a per-row expectation.
        Sheet().Rows.SelectMany(Cells).ShouldBe([
            "A1=11", "B1=12",
            "A2=21", "B2=22",
            "A3=32",
            "A4=41", "B4=42", "C4=43",
            "D9=49",
        ]);
    }

    [Fact]
    public void Reading_the_fixture_twice_yields_deep_equal_models_and_identical_reports()
    {
        // FS-01 §7: "parsing is a pure function of input bytes + options". The report's canonical
        // JSON compares the warnings, their order and the feature occurrences together; the model
        // is compared through a flattened description, because a record's generated Equals
        // compares its IReadOnlyList members by reference.
        WorksheetRunResult first = Run();
        WorksheetRunResult second = Run();

        Describe(second.Only).ShouldBe(Describe(first.Only));
        CompatibilityReportSerializer.ToJson(second.Report)
            .ShouldBe(CompatibilityReportSerializer.ToJson(first.Report));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Reading_the_fixture_under_any_current_culture_changes_nothing(string culture)
    {
        // §7: "no locale reads (invariant culture everywhere)". de-DE swaps the decimal
        // separator, so @defaultRowHeight="15.75" read through the ambient culture would become
        // 1 575 points and every cell value would shift with it; ar-SA can select Arabic-Indic
        // digits, and tr-TR's dotless-i changes how an attribute name compares under a
        // culture-sensitive Equals.
        string invariant = Describe(Run().Only);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Describe(Run().Only).ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static WorksheetRunResult Run() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.WorksheetStream));

    private static Sheet Sheet() => Run().Only.Sheet;

    private static Row Row(int index1) => Row(Run(), index1);

    private static Row Row(WorksheetRunResult run, int index1) =>
        run.Only.Sheet.Rows.Single(row => row.Index1 == index1);

    /// <summary>One cell per entry, as <c>A1=11</c>, so a misplaced value reads as a diff.</summary>
    private static IEnumerable<string> Cells(Row row) => row.Cells.Select(static cell => string.Format(
        CultureInfo.InvariantCulture,
        "{0}{1}={2}",
        Column(cell.Ref.Col1),
        cell.Ref.Row1,
        Value(cell.Value)));

    private static string Column(int column)
    {
        var letters = new StringBuilder();
        for (int remaining = column; remaining > 0; remaining = (remaining - 1) / 26)
        {
            letters.Insert(0, (char)('A' + ((remaining - 1) % 26)));
        }

        return letters.ToString();
    }

    /// <summary>
    /// Everything one parse produced, flattened to text. Used for the determinism and culture
    /// assertions, where the comparison has to reach inside the record's list members — a record's
    /// generated <c>Equals</c> compares an <c>IReadOnlyList</c> by reference.
    /// </summary>
    /// <remarks>
    /// Every number is written through <see cref="CultureInfo.InvariantCulture"/> by hand rather
    /// than through a record's <c>ToString()</c>, which formats its <c>double</c> members through
    /// the <em>ambient</em> culture. Leaving that in would make the culture test assert that this
    /// method reads the current culture, not that the reader does not.
    /// </remarks>
    private static string Describe(WorksheetContent content)
    {
        var text = new StringBuilder();
        Sheet sheet = content.Sheet;
        SheetFormat format = sheet.Format;

        text.Append(CultureInfo.InvariantCulture, $"sheet {sheet.Index} '{sheet.Name}' rtl={sheet.RightToLeft}\n");
        text.Append(CultureInfo.InvariantCulture, $"format ht={Number(format.DefaultRowHeightPt)} ");
        text.Append(CultureInfo.InvariantCulture, $"customHeight={format.CustomHeight} ");
        text.Append(CultureInfo.InvariantCulture, $"base={format.BaseColumnWidth} ");
        text.Append(CultureInfo.InvariantCulture, $"width={Number(format.DefaultColumnWidthChars)}\n");

        foreach (ColumnSpan span in sheet.Columns)
        {
            text.Append(CultureInfo.InvariantCulture, $"col {span.Min}..{span.Max} w={Number(span.WidthChars)} ");
            text.Append(CultureInfo.InvariantCulture, $"hidden={span.Hidden} custom={span.CustomWidth} ");
            text.Append(CultureInfo.InvariantCulture, $"style={span.StyleXf} outline={span.OutlineLevel}\n");
        }

        foreach (Row row in sheet.Rows)
        {
            text.Append(CultureInfo.InvariantCulture, $"row {row.Index1} ht={Number(row.HeightPt)} ");
            text.Append(CultureInfo.InvariantCulture, $"hidden={row.Hidden} customHeight={row.CustomHeight} ");
            text.Append(CultureInfo.InvariantCulture, $"s={row.StyleXf} customFormat={row.CustomFormat} ");
            text.Append(CultureInfo.InvariantCulture, $"outline={row.OutlineLevel}\n");
            foreach (Cell cell in row.Cells)
            {
                text.Append(CultureInfo.InvariantCulture, $"  cell {Column(cell.Ref.Col1)}{cell.Ref.Row1} ");
                text.Append(CultureInfo.InvariantCulture, $"value={Value(cell.Value)} xf={Index(cell.XfIndex)} ");
                text.Append(CultureInfo.InvariantCulture, $"formula={cell.Formula}\n");
            }
        }

        foreach (CellRange merge in sheet.Merges)
        {
            text.Append(CultureInfo.InvariantCulture, $"merge {Column(merge.From.Col1)}{merge.From.Row1}");
            text.Append(CultureInfo.InvariantCulture, $":{Column(merge.To.Col1)}{merge.To.Row1}\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"print {Describe(sheet.Print)}\n");
        text.Append(CultureInfo.InvariantCulture, $"drawing={content.DrawingRelationshipId} ");
        text.Append(CultureInfo.InvariantCulture, $"-> {content.Drawing?.Part?.Name}\n");
        text.Append(CultureInfo.InvariantCulture, $"legacyDrawing={content.LegacyDrawingRelationshipId} ");
        text.Append(CultureInfo.InvariantCulture, $"-> {content.LegacyDrawing?.Part?.Name}\n");
        text.Append(CultureInfo.InvariantCulture, $"usedRange={content.UsedRangeCells}\n");
        return text.ToString();
    }

    // An absent @s and an explicit s="0" are different documents (§6.2), so the dump has to spell
    // them differently or the determinism comparison above would not see one turn into the other.
    private static string Index(int? value) =>
        value?.ToString(CultureInfo.InvariantCulture) ?? "-";

    /// <summary>
    /// The print carrier flattened to text, margins included — the culture assertion's real target
    /// on this record, because <c>@left="0.7"</c> read through a de-DE ambient culture would become
    /// 7 inches.
    /// </summary>
    private static string Describe(PrintSettings? print)
    {
        if (print is null)
        {
            return "-";
        }

        PageSetup? setup = print.PageSetup;
        PageMargins? margins = print.PageMargins;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"fitToPage={print.FitToPage} paper={setup?.PaperSize} orientation={setup?.Orientation} "
            + $"margins={Number(margins?.Left)},{Number(margins?.Right)},{Number(margins?.Top)},"
            + $"{Number(margins?.Bottom)},{Number(margins?.Header)},{Number(margins?.Footer)} "
            + $"options={print.PrintOptions} hf={print.HeaderFooter} "
            + $"breaks={print.RowBreaks.Count}/{print.ColumnBreaks.Count}");
    }

    private static string Number(double? value) =>
        value?.ToString("R", CultureInfo.InvariantCulture) ?? "-";

    private static string Value(CellValue value) => value switch
    {
        CellValue.Number number => number.Value.ToString("R", CultureInfo.InvariantCulture),
        _ => value.GetType().Name,
    };
}
