using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §4 — "What gets printed", rule by rule, on sheets small enough that each one states a
/// single fact.
/// </summary>
/// <remarks>
/// <para>
/// The two committed fixtures (<c>LAY/used-range-trim</c>, <c>LAY/print-area-multi</c>) are the
/// end-to-end statements and have their own files. These are the paired A/Bs underneath them: for
/// every carve-out §4.2 states, a sheet that must NOT be significant beside the same sheet with the
/// same styling moved somewhere the rule does count. A one-sided assertion cannot tell a carve-out
/// that works from a predicate that never fires.
/// </para>
/// <para>
/// Nothing here re-states the FS's numbers in a helper: the expected rectangles are written as A1
/// references at the assertion, because that is how a reader checks them against §4.2.
/// </para>
/// </remarks>
public sealed class PrintRegionsTests
{
    /// <summary>The <c>cellXfs</c> index that paints a solid fill, and nothing else.</summary>
    private const int FillXf = 1;

    /// <summary>The index that draws one of §4.2(b)'s four edges, and nothing else.</summary>
    private const int BorderXf = 2;

    /// <summary>The index that draws a diagonal and none of the four.</summary>
    private const int DiagonalXf = 3;

    /// <summary>The index whose only non-default property is its font.</summary>
    private const int FontOnlyXf = 4;

    /// <summary>The index whose only non-default property is its number format.</summary>
    private const int NumberFormatOnlyXf = 5;

    private static readonly Fill Yellow =
        new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0xFF, 0xF2, 0xCC), Rgba.White);

    private static readonly BorderRecord BottomEdge = new(
        Left: BorderEdge.None,
        Right: BorderEdge.None,
        Top: BorderEdge.None,
        Bottom: new BorderEdge(BorderStyle.Thin, Rgba.Black),
        Diagonal: BorderEdge.None,
        DiagonalUp: false,
        DiagonalDown: false);

    private static readonly BorderRecord DiagonalOnly = new(
        Left: BorderEdge.None,
        Right: BorderEdge.None,
        Top: BorderEdge.None,
        Bottom: BorderEdge.None,
        Diagonal: new BorderEdge(BorderStyle.Thin, Rgba.Black),
        DiagonalUp: false,
        DiagonalDown: true);

    /// <summary>A face that differs from the default one, so <see cref="FontOnlyXf"/> really is styled.</summary>
    private static readonly FontRecord Bold = FontRecord.Default with { Name = "Calibri", SizePt = 11, Bold = true };

    /// <summary>
    /// The table every test here resolves against: <c>xf</c> 0 paints nothing, 1 a fill, 2 one of
    /// the four edges, 3 a diagonal alone, 4 a font alone, 5 a number format alone.
    /// </summary>
    private static StyleTable Table { get; } = Styles(
        [Xf(), Xf(fillId: 1), Xf(borderId: 1), Xf(borderId: 2), Xf(fontId: 1), Xf(numberFormatId: 4)],
        [Fill.None, Yellow],
        [BorderRecord.None, BottomEdge, DiagonalOnly],
        [FontRecord.Default, Bold]);

    [Fact]
    public void A_cell_with_a_cached_value_or_characters_is_significant_and_an_empty_one_is_not()
    {
        // §4.2(a). The four kinds a `c` element can arrive as, and the two texts that separate
        // "non-empty rich text (whitespace-only counts)" from a cell holding no characters at all.
        Box(Of([PlainRow(2, Number("B2", 0))])).ShouldBe(Range("B2", "B2"));
        Box(Of([PlainRow(2, TestSheets.Text("B2", "x"))])).ShouldBe(Range("B2", "B2"));
        Box(Of([PlainRow(2, TestSheets.Text("B2", "   "))])).ShouldBe(Range("B2", "B2"), "whitespace-only counts");
        Box(Of([PlainRow(2, TestSheets.Text("B2", string.Empty))])).ShouldBeNull("text with no characters");
        Box(Of([PlainRow(2, Blank("B2", style: null))])).ShouldBeNull("an empty c element");
    }

    [Fact]
    public void Rich_text_is_non_empty_when_any_run_carries_a_character()
    {
        // §4.2(a) says "non-empty rich text", and rich text is a SEQUENCE of runs (FS-01 §5) — so
        // the predicate is over all of them, not over the first. Every other case on this class
        // spells its text with one run, which is the one length at which "read run 0", "read the
        // last run" and "read them all" are the same function.
        Box(Of([PlainRow(2, RichCell("B2", string.Empty, "x"))]))
            .ShouldBe(Range("B2", "B2"), "the characters are in a later run");
        Box(Of([PlainRow(2, RichCell("B2", "x", string.Empty))]))
            .ShouldBe(Range("B2", "B2"), "the characters are in the first run");
        Box(Of([PlainRow(2, RichCell("B2", string.Empty, " "))]))
            .ShouldBe(Range("B2", "B2"), "whitespace-only counts wherever it sits");

        // The control, without which every assertion above would pass on a predicate that says
        // "yes" to any text cell: runs are present, and not one of them has a character.
        Box(Of([PlainRow(2, RichCell("B2", string.Empty, string.Empty, string.Empty))]))
            .ShouldBeNull("no run carries a character");
    }

    [Fact]
    public void A_number_of_zero_and_a_false_boolean_are_still_cached_values()
    {
        // The two values a predicate written as "is there anything here" gets wrong: §4.2(a) asks
        // whether a cached value EXISTS, not whether it is truthy.
        Box(Of([PlainRow(2, Number("B2", 0))])).ShouldBe(Range("B2", "B2"));

        Cell falseCell = new(Ref("B2"), new CellValue.Boolean(false), XfIndex: null, Formula: null);
        Box(Of([PlainRow(2, falseCell)])).ShouldBe(Range("B2", "B2"));
    }

    [Fact]
    public void A_fill_or_one_of_the_four_edges_makes_a_styled_blank_significant()
    {
        // §4.2(b), the arm that has to fire. Same cell, same absence of a value, three styles.
        Box(Of([PlainRow(2, Blank("B2", FillXf))])).ShouldBe(Range("B2", "B2"), "a fill");
        Box(Of([PlainRow(2, Blank("B2", BorderXf))])).ShouldBe(Range("B2", "B2"), "a bottom edge");
        Box(Of([PlainRow(2, Blank("B2", 0))])).ShouldBeNull("an xf that paints nothing");
    }

    [Fact]
    public void Font_only_and_number_format_only_styling_does_not_count()
    {
        // §4.2(b)'s parenthetical, against the control: xf 4 differs from xf 0 only in its font and
        // xf 5 only in its number format, and a cell that named xf 1 in their place IS significant.
        Box(Of([PlainRow(2, Blank("B2", FontOnlyXf))])).ShouldBeNull("font-only");
        Box(Of([PlainRow(2, Blank("B2", NumberFormatOnlyXf))])).ShouldBeNull("number-format-only");
        Box(Of([PlainRow(2, Blank("B2", FillXf))])).ShouldBe(Range("B2", "B2"));

        // And the two styles really are styles — an xf equal to the default one would make the
        // assertions above pass for the wrong reason.
        Table.Resolve(FontOnlyXf).ShouldNotBe(CellFormat.Default with { StyleXfId = 0 });
        Table.Resolve(NumberFormatOnlyXf).ShouldNotBe(CellFormat.Default with { StyleXfId = 0 });
    }

    [Fact]
    public void A_diagonal_is_not_one_of_the_four_borders()
    {
        // §4.2(b) says "any of its four borders", and BorderRecord.IsDrawn counts five. The A/B is
        // the same stroke on a different edge.
        Box(Of([PlainRow(2, Blank("B2", DiagonalXf))])).ShouldBeNull();
        Box(Of([PlainRow(2, Blank("B2", BorderXf))])).ShouldBe(Range("B2", "B2"));

        // And the fifth side really is drawn — otherwise the assertion above would pass for a
        // record that states nothing at all.
        DiagonalOnly.IsDrawn.ShouldBeTrue();
    }

    [Fact]
    public void A_row_default_style_never_makes_its_cells_significant()
    {
        // §4.2's normative carve-out, and the paired control: the same painting xf, once as the
        // row's `@s` with `@customFormat="1"` and once as the cell's own.
        Box(Of([StyledRow(2, FillXf, Blank("B2", style: null))])).ShouldBeNull();
        Box(Of([StyledRow(2, FillXf, Blank("B2", FillXf))])).ShouldBe(Range("B2", "B2"));
    }

    [Fact]
    public void A_column_default_style_never_makes_its_cells_significant()
    {
        // The other half of the carve-out: `col/@style` over a cell that states no `@s`.
        Box(Of([PlainRow(2, Blank("B2", style: null))], columns: [StyledColumns(2, 2, FillXf)]))
            .ShouldBeNull();
        Box(Of([PlainRow(2, Blank("B2", FillXf))], columns: [StyledColumns(2, 2, FillXf)]))
            .ShouldBe(Range("B2", "B2"));
    }

    [Fact]
    public void A_merge_extends_the_range_only_when_it_holds_a_significant_cell()
    {
        // §4.2(c). Both sheets carry the same merge; only one of them has anything inside it.
        Box(Of([PlainRow(2, TestSheets.Text("B2", "x"))], merges: [Range("B2", "D4")]))
            .ShouldBe(Range("B2", "D4"));
        Box(Of([PlainRow(6, TestSheets.Text("A6", "x"))], merges: [Range("B2", "D4")]))
            .ShouldBe(Range("A6", "A6"));

        // A merge whose only occupant is insignificant does not qualify either — the test is
        // (a)/(b) inside the rectangle, not "the rectangle was declared".
        Box(Of([PlainRow(2, TestSheets.Text("B2", string.Empty)), PlainRow(6, TestSheets.Text("A6", "x"))], merges: [Range("B2", "D4")]))
            .ShouldBe(Range("A6", "A6"));
    }

    [Fact]
    public void A_merge_is_found_wherever_its_significant_cell_sits_inside_it()
    {
        // The scan into the merge starts from a binary search on both axes, so its edges are worth
        // stating: the first row, the last row, the first column and the last column all count.
        foreach (string reference in (string[])["B2", "D2", "B4", "D4", "C3"])
        {
            Box(Of([PlainRow(Ref(reference).Row1, TestSheets.Text(reference, "x"))], merges: [Range("B2", "D4")]))
                .ShouldBe(Range("B2", "D4"), reference);
        }

        // And a cell one step outside each edge is outside the merge, so the merge contributes
        // nothing and the box is the cell alone.
        foreach (string reference in (string[])["A2", "E2", "B1", "B5"])
        {
            Box(Of([PlainRow(Ref(reference).Row1, TestSheets.Text(reference, "x"))], merges: [Range("B2", "D4")]))
                .ShouldBe(Range(reference, reference), reference);
        }
    }

    [Fact]
    public void The_used_range_is_trimmed_on_all_four_sides()
    {
        // "the tight bounding rectangle of all significant cells (trimmed on all four sides —
        // leading empty rows/cols are excluded too)".
        Sheet sheet = Of(
        [
            PlainRow(4, TestSheets.Text("C4", "x")),
            PlainRow(9, TestSheets.Text("H9", "x")),
        ]);

        Box(sheet).ShouldBe(Range("C4", "H9"));
    }

    [Fact]
    public void A_sheet_with_no_significant_cell_emits_no_pages_and_says_so_once()
    {
        // "No significant cells → the sheet emits zero pages, sheets[].printed=false, W3021."
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of([PlainRow(2, Blank("B2", FontOnlyXf), TestSheets.Text("C2", string.Empty))], name: "Empty"),
            builder);

        regions.Areas.ShouldBeEmpty();
        regions.Source.ShouldBe(PrintRegionSource.None);
        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        ReportWarning warning = report.Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Sheet 'Empty' has no printable content; skipped");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Empty"));

        // The occurrence this arm records, and the only case that can pin it: §4.2 ran and its
        // answer was "nothing", which is `rendered` at the sheet rather than at a rectangle there
        // is none of. Every other assertion naming F_LAY_UsedRange sits on a sheet that prints, so
        // without this one the entry could be dropped or doubled with the suite still green.
        FeatureEntry entry = report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Empty")]);
    }

    [Fact]
    public void A_rectangle_whose_every_row_is_hidden_emits_no_pages_and_says_so_the_same_way()
    {
        // §4.2's second W3021 arm, measured at the FS-13 §2 rig on 2026-12-09 (RE-1455): a sheet
        // whose four cells all sit in hidden rows exported from Excel to a PDF with `/Count 0` and
        // no `/MediaBox`. Before that measurement this engine paginated it to one page carrying
        // nothing but a header and a footer, which is how PUB-0076 came to be published as a
        // C-RENDER-FAIL naming the CANDIDATE engine for a document the candidate did produce.
        //
        // The report is asserted to the same shape as the no-significant-cells arm above, and that
        // is the claim: this is not a new state with a new code, it is §4.2's own W3021 reached by
        // a second road (FS-00 §15 rule 2 — the W3xxx table has no other row and inventing one
        // would be an FS change rather than an implementation choice).
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of(
                [
                    HiddenRow(1, Number("A1", 1)),
                    HiddenRow(2, Number("A2", 2)),
                    HiddenRow(3, Number("A3", 3)),
                    HiddenRow(4, Number("A4", 4)),
                ],
                name: "Hidden"),
            builder);

        regions.Areas.ShouldBeEmpty();
        regions.Source.ShouldBe(PrintRegionSource.None);
        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        ReportWarning warning = report.Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Sheet 'Hidden' has no printable content; skipped");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Hidden"));

        FeatureEntry entry = report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Hidden")]);
    }

    [Fact]
    public void A_rectangle_whose_every_column_is_hidden_emits_no_pages_too()
    {
        // The transposed arm, measured in the same batch with cells alone — FS-03 OPEN-52's arm (i)
        // had already read the column axis, but with a picture on the sheet, and one axis is never
        // evidence for the other (CONTRIBUTING.md's clean-room rule) nor one construct for another.
        Sheet sheet = Of(
            [PlainRow(1, Number("A1", 1), Number("B1", 2), Number("C1", 3), Number("D1", 4))],
            columns: [HiddenColumns(1, 4)]);

        Box(sheet).ShouldBeNull();
    }

    [Fact]
    public void A_column_whose_stated_width_is_zero_is_hidden_for_this_rule_as_it_is_for_the_grid()
    {
        // §2.4 step 2 has TWO tests — @hidden, or a width written as zero — and the guard reads
        // both through SheetGridBuilder.ColumnIsHidden rather than restating one of them. The
        // width="0" spelling is not separately measured at the rig; it is §2.4's own definition of
        // a hidden column, so reading it here is the rule the grid already applies rather than an
        // extension of the measurement. FS-03 OPEN-58 owns the widths that merely CONVERT to zero.
        Sheet sheet = Of(
            [PlainRow(1, Number("A1", 1), Number("B1", 2))],
            columns: [ColumnsOfWidth(1, 2, 0.0)]);

        Box(sheet).ShouldBeNull();
    }

    [Fact]
    public void The_last_cols_span_in_document_order_decides_whether_the_rectangle_has_a_column()
    {
        // §2.4 step 1's tie-break is document order, so "some span covering the column hides it" is
        // a different question from the one §2.4 asks, and a later visible span un-hides an earlier
        // hidden one. Both directions, because either alone passes under the wrong reading.
        Box(Of([PlainRow(1, Number("A1", 1), Number("B1", 2))],
                columns: [HiddenColumns(1, 2), ColumnsOfWidth(1, 2, 8.43)]))
            .ShouldBe(Range("A1", "B1"), "the later span states a width and wins");
        Box(Of([PlainRow(1, Number("A1", 1), Number("B1", 2))],
                columns: [ColumnsOfWidth(1, 2, 8.43), HiddenColumns(1, 2)]))
            .ShouldBeNull("the later span hides them and wins");
    }

    [Fact]
    public void One_visible_row_is_enough_and_the_hidden_ones_stay_inside_the_rectangle()
    {
        // The rig separated the two rules that both fit "a sheet of hidden rows prints nothing",
        // and this is the cell that did it. `hidden-above-visible` — one cell in a hidden row 1,
        // one in a visible row 5, rows 2-4 visible and empty — printed its row-5 content three
        // row-heights below the top of the body on BOTH sides, so the rectangle reaches ABOVE row
        // 5. A rule that dropped a hidden cell from §4.2's significance clauses would have produced
        // A5:A5 and put that content at the top of the body, and it is falsified.
        //
        // A1:A5 rather than A2:A5 is NOT what that arm measured — row 1 is 0 pt under either, so
        // the export cannot tell them apart. It is §4.2's five clauses applied unchanged, which is
        // the point: this guard counts the rectangle's rows, it does not re-decide which cells made
        // it. The distinction ships, because the two are different `F-LAY-used-range` locations.
        Box(Of([HiddenRow(1, Number("A1", 1)), PlainRow(5, Number("A5", 5))]))
            .ShouldBe(Range("A1", "A5"), "§4.2's bounding box over both significant cells");

        // And the plain one-visible-row sheet, whose Excel answer is one page.
        Box(Of([HiddenRow(1, Number("A1", 1)), PlainRow(3, Number("A3", 3)), HiddenRow(4, Number("A4", 4))]))
            .ShouldBe(Range("A1", "A4"));
    }

    [Fact]
    public void An_explicit_print_area_over_hidden_rows_still_paginates()
    {
        // §4.1's "explicit print areas are NOT trimmed", and the measurement agrees: the same four
        // hidden rows under an `_xlnm.Print_Area` of $A$1:$A$4 printed ONE page from Excel — blank,
        // because hidden rows print nothing, but a page. So the zero-extent rule is §4.2's alone,
        // and an implementation that had put it in pagination or in the grid would contradict this
        // cell rather than merely go beyond it.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$A$4",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "A4"))]),
        ];

        SheetPrintRegions regions = Run(
            Of(
                [
                    HiddenRow(1, Number("A1", 1)),
                    HiddenRow(2, Number("A2", 2)),
                    HiddenRow(3, Number("A3", 3)),
                    HiddenRow(4, Number("A4", 4)),
                ]),
            LayoutReport.Builder(),
            names);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Areas.ShouldHaveSingleItem().ShouldBe(Range("A1", "A4"));
        regions.Printed.ShouldBeTrue();
    }

    [Fact]
    public void A_row_the_file_does_not_state_is_hidden_exactly_when_zeroHeight_is_set()
    {
        // §3.1's second hidden bullet, and the only rule whose subject is a row that is not in the
        // file at all. Rows 2-4 are unstated in both sheets and are the only thing that can carry
        // the rectangle, because rows 1 and 5 are hidden.
        //
        // The zeroHeight arm is UNMEASURED and it SUPPRESSES — FS-03 OPEN-58's first row, and the
        // one that is easy to mis-read as a conservative default. The guard reads the bullet
        // because it is §3.1's own definition of a row with no height, exactly as `width="0"` is
        // §2.4 step 2's for a column, and because both are the predicates the GRID applies; a
        // trimming that read only the two spellings the rig saw would keep a rectangle the grid
        // then gives no extent to. If Excel prints one page for this sheet, OPEN-58 narrows the
        // guard and `SheetGridBuilder.RowIsHidden` with it.
        Row[] rows = [HiddenRow(1, Number("A1", 1)), HiddenRow(5, Number("A5", 5))];

        Box(Of(rows)).ShouldBe(Range("A1", "A5"), "without zeroHeight the unstated rows have height");
        Box(Of(rows, format: SheetFormat.Unspecified with { ZeroHeight = true })).ShouldBeNull();
    }

    [Fact]
    public void A_stated_height_of_zero_is_not_hidden_so_the_rectangle_survives_it()
    {
        // FS-03 OPEN-58's implemented reading, pinned so that widening the guard to this spelling
        // is a deliberate act with a measurement behind it rather than a quiet one. §3.1 gives rows
        // no counterpart to §2.4 step 2's width="0" rule, so a row carrying ht="0" and no @hidden
        // is zero-height and NOT hidden — the owning section put it outside the four tests the
        // guard reads, and the rig was not asked about it.
        //
        // This is one of OPEN-58's two arms where "narrow is safe" is actually true: the sheet
        // still prints, so being wrong costs a blank page rather than a page Excel prints. The
        // other two arms of that row suppress, and there the asymmetry runs the other way.
        Box(Of([RowOfHeight(1, 0.0, Number("A1", 1)), RowOfHeight(2, 0.0, Number("A2", 2))]))
            .ShouldBe(Range("A1", "A2"));
    }

    [Fact]
    public void An_unresolvable_print_area_warns_once_and_falls_back_to_the_used_range()
    {
        // §4.1's last line. The name is on the model with no areas and its text intact, which is
        // what FS-01 §4.6 does with a reference union that failed the grammar (W1023 there).
        const string AreaText = "Sheet1!#REF!";
        DefinedName[] names =
        [
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, AreaText, Areas: []),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(3, TestSheets.Text("C3", "x"))]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("C3", "C3")]);

        CompatibilityReport report = LayoutReport.Seal(builder);
        ReportWarning warning = report.Warnings(LayoutWarnings.InvalidPrintArea).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe($"Print area '{AreaText}' invalid; used range substituted");

        FeatureEntry entry = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(PrintRegions.PrintAreaFallbackDetail);

        // The fallback is a used range, so it is the used-range feature that rendered.
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_workbook_scoped_print_area_is_not_this_sheets_print_area()
    {
        // FS-01 §4.6: both built-ins are "always sheet-scoped via @localSheetId", so a name with no
        // localSheetId is a name this sheet does not have — neither an area nor a W3006.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: null,
                "Sheet1!$A$1:$F$40",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "F40"))]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(3, TestSheets.Text("C3", "x"))]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("C3", "C3")]);
        LayoutReport.Seal(builder).Warnings(LayoutWarnings.InvalidPrintArea).ShouldBeEmpty();
    }

    [Fact]
    public void An_explicit_print_area_is_kept_whole_in_the_order_listed()
    {
        // §4.1: paginated "separately, in the order listed", and "not trimmed" — the sheet's only
        // content is one cell, and both rectangles survive at full extent.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$H$1:$M$40,Sheet1!$A$1:$F$40",
                [
                    new NameArea("Sheet1", NameAreaKind.Rectangle, Range("H1", "M40")),
                    new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "F40")),
                ]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Printed.ShouldBeTrue();
        regions.Areas.ShouldBe([Range("H1", "M40"), Range("A1", "F40")]);

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(2);
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldBeNull();
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_union_that_repeats_a_rectangle_keeps_both_copies()
    {
        // §4.1 paginates each range in the union separately, so two identical rectangles are two
        // runs of pages and not one. The case above lists two DIFFERENT rectangles, which a
        // collapse to a distinct set survives; this is the one shape that separates them.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$B$2,Sheet1!$A$1:$B$2",
                [
                    new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2")),
                    new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2")),
                ]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))]), builder, names);

        regions.Areas.ShouldBe([Range("A1", "B2"), Range("A1", "B2")]);

        // And the report says two as well: FS-09 §6 aggregates by (id, status) with the location
        // appended, so a rectangle counted once would show here even if the areas list did not.
        FeatureEntry entry = LayoutReport.Seal(builder)
            .Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(2);
        entry.Locations.ShouldBe(
        [
            ReportLocation.ForCell("Sheet1", "A1:B2"),
            ReportLocation.ForCell("Sheet1", "A1:B2"),
        ]);
    }

    [Fact]
    public void A_print_area_past_the_sheet_limits_is_clamped_to_them()
    {
        // "Ranges are clamped to sheet limits (XFD / 1048576)." A NameArea a parse produced is
        // already inside them; this is the clamp §4.1 asks this module for, on a range built by
        // hand the way a caller other than the parser could.
        var beyond = new CellRange(
            new CellRef(Row1: 0, Col1: 0),
            new CellRef(Row1: CellRef.MaxRow + 500, Col1: CellRef.MaxColumn + 7));

        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$XFD$1048576",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, beyond)]),
        ];

        SheetPrintRegions regions = Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))]), LayoutReport.Builder(), names);

        regions.Areas.ShouldBe(
        [
            new CellRange(
                new CellRef(1, 1),
                new CellRef(CellRef.MaxRow, CellRef.MaxColumn)),
        ]);
    }

    [Fact]
    public void A_chartsheet_prints_nothing_and_leaves_its_unsupported_flag_to_the_parse_stage()
    {
        // §4.3 at M1. The sheet carries a cell on purpose: §4.2 is not run for a chartsheet, so
        // even a populated one records no F-LAY-used-range. And §4 records nothing of its own at
        // all — the honest flag G1 criterion 2 asks for is FS-01 §4.9's occurrence, raised at parse
        // time against this same selection. The drive below shows the pair publishes exactly one.
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], kind: SheetKind.Chartsheet, name: "Chart1"),
            builder);

        regions.Areas.ShouldBeEmpty();
        regions.Source.ShouldBe(PrintRegionSource.None);
        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Features.ShouldBeEmpty();
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_parse_and_layout_stages_publish_one_chartsheet_occurrence_between_them()
    {
        // The collision neither module's own suite can see. FS-01 §4.9's site and §4.3 name the
        // same id, the same status and the same location, and each is pinned at a count of 1
        // against a builder only it ever wrote to. A run composes one accumulator for both
        // (FS-09 §6) and the feature accumulator does not dedupe, so a second Add would publish
        // `"count": 2` naming the sheet twice — and would lose its own detail, because the first
        // non-null one wins and the parse stage records first.
        Sheet chart = Of([PlainRow(1, TestSheets.Text("A1", "x"))], kind: SheetKind.Chartsheet, name: "Chart1");

        // Not LayoutReport.Builder(): W1024 is FS-01's row and this accumulator has to spell both
        // modules' codes, which is the pair of terms these two stages contribute to the run's own
        // table (Rendlio.Engine.EngineWarnings).
        var builder = new ReportBuilder(LayoutWarnings.Messages.Combine(ParseWarnings.Messages));

        // Stage order is the pipeline's (FS-00 §4): parsing is stage 1, layout stage 5. The
        // selection is §4.3's, and it is what makes §4.9's status `unsupported` rather than
        // `skipped` — a chartsheet reaches PrintRegions.For only when it is in it.
        UnrenderedSheets.Report([chart], new HashSet<int> { chart.Index }, builder);
        SheetPrintRegions regions = Run(chart, builder);

        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        FeatureEntry entry = report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Chart1")]);
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Skipped).ShouldBeNull();

        // One warning between them, and it is FS-01's: FS-03's table has no chartsheet row, and
        // W3021's template is §4.2's claim about a worksheet's contents.
        report.Warnings.Select(static warning => warning.Code).ShouldBe([ParseWarnings.SheetNotRendered]);
    }

    [Fact]
    public void A_dialog_or_macro_sheet_prints_nothing_and_records_nothing_of_this_modules_own()
    {
        // FS-01 §4.9 has already detected and reported both kinds (W1024) and FS-03 states no rule
        // for them, so this module adds neither a second entry nor W3021 — whose template is a
        // claim about a worksheet's contents.
        foreach (SheetKind kind in (SheetKind[])[SheetKind.DialogSheet, SheetKind.MacroSheet])
        {
            ReportBuilder builder = LayoutReport.Builder();
            SheetPrintRegions regions = Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))], kind: kind), builder);
            regions.Areas.ShouldBeEmpty(kind.ToString());
            regions.Source.ShouldBe(PrintRegionSource.None, kind.ToString());

            CompatibilityReport report = LayoutReport.Seal(builder);
            report.Warnings.ShouldBeEmpty(kind.ToString());
            report.Features.ShouldBeEmpty(kind.ToString());
        }
    }

    [Fact]
    public void The_conditional_formatting_seam_is_read_and_defaults_to_nothing()
    {
        // §4.2(d) ships against an empty facet set, so what has to be shown is that the seam is
        // wired rather than that it is empty: the same sheet, twice, with the only difference a
        // provider that paints one cell outside the (a)/(b) box.
        Sheet sheet = Of([PlainRow(4, TestSheets.Text("C4", "x"))]);

        Box(sheet).ShouldBe(Range("C4", "C4"));
        Box(sheet, new PaintedRange(Range("A1", "A1"))).ShouldBe(Range("A1", "C4"));

        // And a sheet with nothing but a CF facet still prints — (d) is a source of significance,
        // not a modifier of one.
        Box(Of([]), new PaintedRange(Range("B2", "D5"))).ShouldBe(Range("B2", "D5"));
    }

    [Fact]
    public void A_frame_outside_an_explicit_print_area_does_not_extend_it()
    {
        // §4.2's clauses derive a used range and §4.1 reaches them only when no print area is
        // defined, so (e)'s rectangle must not touch a declared one: an explicit area is "not
        // trimmed", and it is not grown either. Nothing else in the tree pairs a frame with a
        // print area — before §14 landed, the seam's answer was empty on every sheet and the
        // question could not be got wrong.
        //
        // Both arms, because the first alone would pass against a seam that was never wired: the
        // control is the same sheet and the same frame with the name removed, where the frame does
        // move the answer.
        var frame = new AnchoredRange(Range("D10", "F20"));
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x"))]);
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$B$2",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2"))]),
        ];

        SheetPrintRegions declared = Run(sheet, LayoutReport.Builder(), names, frame);
        declared.Source.ShouldBe(PrintRegionSource.PrintArea);
        declared.Areas.ShouldBe([Range("A1", "B2")]);

        SheetPrintRegions derived = Run(sheet, LayoutReport.Builder(), names: null, frame);
        derived.Source.ShouldBe(PrintRegionSource.UsedRange);
        derived.Areas.ShouldBe([Range("A1", "F20")]);
    }

    [Fact]
    public void A_frame_does_not_reach_a_whole_axis_areas_intersection_with_the_used_range()
    {
        // §4.1's whole-axis rule meets the filled-in axis with FS-01 §3's used range — the
        // rectangle the CELLS span, which SheetExtent's own remarks distinguish from §4.2's — and
        // (e) contributes to the second only. A picture below the last row must not page out the
        // rows between it and the cells on a sheet whose producer asked for four whole columns.
        var frame = new AnchoredRange(Range("A50", "D60"));
        Sheet sheet = Of([PlainRow(3, TestSheets.Text("B3", "x"))]);
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A:$D",
                [new NameArea("Sheet1", NameAreaKind.ColumnRange, Range("A1", "D1048576"))]),
        ];

        Run(sheet, LayoutReport.Builder(), names, frame).Areas.ShouldBe([Range("A3", "D3")]);

        // The control, for the reason the test above gives: the same frame with no area reaches
        // row 60, so the line above is about where the rectangle is allowed and not about a seam
        // that answers nothing.
        Run(sheet, LayoutReport.Builder(), names: null, frame).Areas.ShouldBe([Range("A3", "D60")]);
    }

    [Fact]
    public void A_gradient_fill_makes_its_cell_significant_and_a_stopless_one_does_not()
    {
        // FS-03 OPEN-20's implemented reading: §4.2(b) is stated over patternType and a
        // gradientFill states none, so the rule is applied as "the fill paints something at M1".
        // FS-01 §6.5 gives a gradient with no usable stop no M1Solid at all, which is the one
        // gradient that paints nothing.
        var painting = new Fill.Gradient(
            GradientType.Linear,
            Degree: 0,
            Left: 0,
            Right: 0,
            Top: 0,
            Bottom: 0,
            [new GradientStop(0.0, Rgba.Black), new GradientStop(1.0, Rgba.White)]);
        var empty = new Fill.Gradient(
            GradientType.Linear,
            Degree: 0,
            Left: 0,
            Right: 0,
            Top: 0,
            Bottom: 0,
            []);

        StyleTable table = Styles([Xf(), Xf(fillId: 1), Xf(fillId: 2)], [Fill.None, painting, empty]);

        Box(Of([PlainRow(2, Blank("B2", 1))]), table).ShouldBe(Range("B2", "B2"));
        Box(Of([PlainRow(2, Blank("B2", 2))]), table).ShouldBeNull();
    }

    [Fact]
    public void An_index_past_a_style_table_states_no_fill_and_no_border()
    {
        // Schema-invalid markup FS-01 gives no code, resolved the way the model resolves its own
        // out-of-range ids: the record that states nothing. The cell keeps whatever (a) gives it.
        //
        // Two different indices are out of range here — the cell's `@s` past `cellXfs`, which
        // StyleTable.Resolve answers, and an xf's own `@fillId` past `fills`, which this module
        // range-checks itself because StyleTable publishes no TryResolveFill.
        Box(Of([PlainRow(2, Blank("B2", 99))])).ShouldBeNull("an @s past cellXfs");
        Box(Of([PlainRow(2, TestSheets.Text("B2", "x", style: 99))])).ShouldBe(Range("B2", "B2"));

        StyleTable danglingFill = Styles([Xf(fillId: 5)], [Fill.None]);
        Box(Of([PlainRow(2, Blank("B2", 0))]), danglingFill).ShouldBeNull("a @fillId past fills");

        StyleTable danglingBorder = Styles([Xf(borderId: 5)], borders: [BorderRecord.None]);
        Box(Of([PlainRow(2, Blank("B2", 0))]), danglingBorder).ShouldBeNull("a @borderId past borders");
    }

    [Fact]
    public void Two_runs_over_one_model_agree_on_the_rectangles_and_on_the_report()
    {
        // FS-03 §1: a pure function of (model, options). The report is compared through the
        // canonical serializer rather than by record equality, because a report's collection
        // members compare by reference (FS-08 §6 carries the same caveat for DocumentIr).
        Sheet sheet = LayoutFixtures.Worksheet(LayoutFixtures.UsedRangeTrim);
        IReadOnlyList<DefinedName> names = LayoutFixtures.DefinedNames(LayoutFixtures.UsedRangeTrim);

        ReportBuilder first = LayoutReport.Builder();
        ReportBuilder second = LayoutReport.Builder();

        SheetPrintRegions one = PrintRegions.For(
            sheet, names, LayoutFixtures.Styles(), NoConditionalFormatFacets.Instance, NoDrawingFacets.Instance, first);
        SheetPrintRegions two = PrintRegions.For(
            sheet, names, LayoutFixtures.Styles(), NoConditionalFormatFacets.Instance, NoDrawingFacets.Instance, second);

        one.Areas.ShouldBe(two.Areas);
        one.Source.ShouldBe(two.Source);
        CompatibilityReportSerializer.ToJson(LayoutReport.Seal(first))
            .ShouldBe(CompatibilityReportSerializer.ToJson(LayoutReport.Seal(second)));
    }

    [Fact]
    public void Every_argument_is_guarded()
    {
        Sheet sheet = Of([]);
        ReportBuilder report = LayoutReport.Builder();

        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(null!, [], Table, NoConditionalFormatFacets.Instance, NoDrawingFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, null!, Table, NoConditionalFormatFacets.Instance, NoDrawingFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, [], null!, NoConditionalFormatFacets.Instance, NoDrawingFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() => PrintRegions.For(sheet, [], Table, null!, NoDrawingFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, [], Table, NoConditionalFormatFacets.Instance, null!, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, [], Table, NoConditionalFormatFacets.Instance, NoDrawingFacets.Instance, null!));
        Should.Throw<ArgumentNullException>(() => NoConditionalFormatFacets.Instance.PaintedBounds(null!));
        Should.Throw<ArgumentNullException>(() => NoDrawingFacets.Instance.AnchorBounds(null!));
    }

    [Fact]
    public void The_print_area_read_is_the_one_scoped_to_this_sheet()
    {
        // §4.1 selects the name "with matching @localSheetId". Every other test on this class runs
        // sheet 0, where "this sheet's name" and "the first name on the list" are the same object —
        // so none of them can tell a lookup keyed on the sheet from one keyed on nothing.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "First!$A$1:$B$2",
                [new NameArea("First", NameAreaKind.Rectangle, Range("A1", "B2"))]),
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 1,
                "Second!$D$4:$F$9",
                [new NameArea("Second", NameAreaKind.Rectangle, Range("D4", "F9"))]),
        ];

        Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First"), LayoutReport.Builder(), names)
            .Areas.ShouldBe([Range("A1", "B2")]);
        Run(Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Second", index: 1), LayoutReport.Builder(), names)
            .Areas.ShouldBe([Range("D4", "F9")]);

        // A sheet the list says nothing about does not borrow a neighbour's: it falls to §4.2.
        SheetPrintRegions third = Run(
            Of([PlainRow(3, TestSheets.Text("C3", "x"))], name: "Third", index: 2), LayoutReport.Builder(), names);
        third.Source.ShouldBe(PrintRegionSource.UsedRange);
        third.Areas.ShouldBe([Range("C3", "C3")]);
    }

    [Fact]
    public void W3006_quotes_the_declaration_of_the_sheet_it_is_raised_against()
    {
        // The {ref} hole is read back off the name list by a second walk, so it has its own chance
        // to quote the wrong name. Two sheets, each with an area Rendlio could not read — FS-01
        // §4.6 leaves such a name on the model with its text intact and no areas.
        DefinedName[] names =
        [
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, "First!#REF!", Areas: []),
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 1, "Second!$B$2:#REF!", Areas: []),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of([PlainRow(3, TestSheets.Text("C3", "x"))], name: "Second", index: 1), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);

        ReportWarning warning = LayoutReport.Seal(builder)
            .Warnings(LayoutWarnings.InvalidPrintArea).ShouldHaveSingleItem();
        warning.Message.ShouldBe("Print area 'Second!$B$2:#REF!' invalid; used range substituted");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Second"));
    }

    [Fact]
    public void Where_a_sheet_carries_two_print_areas_the_flag_and_its_text_name_the_same_one()
    {
        // "the first in document order wins" — PrintNames' rule for a sheet the format admits one
        // name on. Resolution and W3006's {ref} are two separate walks of that list, and this is
        // the shape that can tell them apart: the first name is unreadable and the second is not,
        // so a {ref} that took the last would quote a declaration that resolved perfectly well.
        DefinedName[] names =
        [
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, "Sheet1!#REF!", Areas: []),
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$B$2",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2"))]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([PlainRow(3, TestSheets.Text("C3", "x"))]), builder, names);

        // The first name won, so the sheet fell back rather than printing the second's rectangle.
        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("C3", "C3")]);

        LayoutReport.Seal(builder).Warnings(LayoutWarnings.InvalidPrintArea).ShouldHaveSingleItem()
            .Message.ShouldBe("Print area 'Sheet1!#REF!' invalid; used range substituted");
    }

    [Fact]
    public void An_explicit_area_over_a_sheet_with_nothing_on_it_still_prints()
    {
        // §4.1: "an explicit area that is mostly empty still produces its full page grid (pages may
        // be blank)", at the limit where "mostly" is "entirely". Every other §4.1 test here puts a
        // cell on the sheet, so none of them shows that §4.2's zero-page arm is never reached.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$A$1:$F$40",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "F40"))]),
        ];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Printed.ShouldBeTrue("blank pages are faithful");
        regions.Areas.ShouldBe([Range("A1", "F40")]);

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Warnings.ShouldBeEmpty("W3021 is §4.2's, and §4.2 was not reached");
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldBeNull();

        // The control: the same empty sheet with the name taken away is §4.2's zero-page arm.
        ReportBuilder bare = LayoutReport.Builder();
        Run(Of([]), bare).Printed.ShouldBeFalse();
        LayoutReport.Seal(bare).Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_whole_column_area_over_a_sheet_with_nothing_on_it_prints_nothing_and_says_so()
    {
        // §4.1's whole-axis rule at its one reporting arm (OPEN-48). A column range is met with
        // FS-01 §3's used range on its rows, and a sheet with no cell has no used range — so the
        // intersection is empty, the member yields no rectangle, and the sheet takes §4.2's own
        // zero-page path. No committed fixture reaches this: LAY/print-area-whole-column's two
        // sheets both hold cells, and a workbook that did not would have no golden to write.
        //
        // It is the exact opposite of the rectangle above, which is the point of putting the two
        // side by side: `$A$1:$F$40` over the same empty sheet prints forty blank rows, because
        // those rows are what the producer wrote. `$A:$H` over it prints nothing, because they are
        // not.
        DefinedName[] names = [WholeColumnArea("Sheet1!$A:$H", first: 1, last: 8)];

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([], name: "Bare"), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.PrintArea);
        regions.Areas.ShouldBeEmpty();
        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);

        // W3021, once, at the sheet — the state it already describes, reached because the sheet has
        // no cells for the filled-in axis to meet rather than none §4.2 counts as significant.
        ReportWarning warning = report.Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Sheet 'Bare' has no printable content; skipped");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Bare"));

        // And the occurrence, which is FS-00 §3 R2's: the file declared a printable area and the
        // page got none of it, so the deviation is recorded where it was decided. `approximated`
        // rather than `rendered`, at the SHEET rather than at a rectangle there is none of, with the
        // detail naming the row that owns the rule.
        FeatureEntry entry = report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Bare")]);
        entry.Detail.ShouldBe(PrintRegions.WholeAxisEmptyDetail);
        PrintRegions.WholeAxisEmptyDetail.ShouldContain("OPEN-48", Case.Sensitive);

        // §4.2 was not reached, so its own entry is absent: the sheet printed nothing under §4.1's
        // rule and not because a used-range trim came back empty.
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldBeNull();
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void Every_member_of_a_union_that_intersects_away_is_recorded_and_the_sheet_warns_once()
    {
        // The count is per member and the warning is per sheet, which is the pair a single-member
        // case cannot separate: a warning raised inside the loop would be three here, and an
        // occurrence raised outside it would be one.
        DefinedName name = WholeColumnArea("Sheet1!$A:$A,Sheet1!$B:$B,Sheet1!$C:$C", first: 1, last: 1) with
        {
            Areas =
            [
                new NameArea("Sheet1", NameAreaKind.ColumnRange, Range("A1", "A1048576")),
                new NameArea("Sheet1", NameAreaKind.ColumnRange, Range("B1", "B1048576")),
                new NameArea("Sheet1", NameAreaKind.RowRange, Range("A3", "XFD9")),
            ],
        };

        ReportBuilder builder = LayoutReport.Builder();
        Run(Of([], name: "Bare"), builder, [name]).Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Approximated)!.Count.ShouldBe(3);
        report.Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_surviving_member_keeps_the_sheet_printing_and_the_empty_one_still_records()
    {
        // The mixed union, which is the only shape that separates "this member printed nothing" from
        // "this sheet printed nothing". A rectangle is never met with the used range, so it survives
        // on a sheet where every whole-column member dies — and then W3021 must NOT be raised, while
        // the dead member's occurrence must still be.
        var name = new DefinedName(
            DefinedName.PrintArea,
            LocalSheetId: 0,
            "Sheet1!$A:$H,Sheet1!$A$1:$B$2",
            [
                new NameArea("Sheet1", NameAreaKind.ColumnRange, Range("A1", "H1048576")),
                new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2")),
            ]);

        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(Of([], name: "Bare"), builder, [name]);

        regions.Printed.ShouldBeTrue();
        regions.Areas.ShouldBe([Range("A1", "B2")]);

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Warnings.ShouldBeEmpty("the sheet prints, so W3021's sentence is false of it");
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Approximated)!.Count.ShouldBe(1);
        report.Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForCell("Bare", "A1:B2")]);
    }

    [Theory]
    [InlineData(1, 3, "A4:C43")]
    [InlineData(2, 2, "B4:B43")]
    [InlineData(20, 26, "T4:Z43")]
    public void A_column_ranges_own_columns_are_kept_whatever_the_used_range_holds(int first, int last, string expected)
    {
        // §4.1's "not trimmed" survives on the axis the reference states, at three positions
        // relative to the sheet's content: overlapping it, inside it, and entirely past it. The last
        // row is the one that would fail an implementation intersecting both axes — columns T to Z
        // hold nothing at all, and the area still prints them.
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of([PlainRow(4, TestSheets.Text("B4", "x")), PlainRow(43, TestSheets.Text("C43", "x"))]),
            builder,
            [WholeColumnArea("Sheet1!$A:$Z", first, last)]);

        regions.Areas.ShouldHaveSingleItem().ShouldBe(Range(expected.Split(':')[0], expected.Split(':')[1]));

        // The rows are the used range's on every row of the theory, top corner included — the
        // sheet's cells begin at row 4 and the reference began at row 1.
        regions.Areas[0].From.Row1.ShouldBe(4);
        regions.Areas[0].To.Row1.ShouldBe(43);
        LayoutReport.Seal(builder).Warnings.ShouldBeEmpty();
    }

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> of one whole-column member, as FS-01 §4.6 resolves it.</summary>
    private static DefinedName WholeColumnArea(string text, int first, int last) => new(
        DefinedName.PrintArea,
        LocalSheetId: 0,
        text,
        [
            new NameArea(
                "Sheet1",
                NameAreaKind.ColumnRange,
                new CellRange(new CellRef(1, first), new CellRef(CellRef.MaxRow, last))),
        ]);

    [Fact]
    public void A_one_cell_rectangle_is_reported_as_a_single_reference()
    {
        // FS-09 §2's `ref`: `B7` for one cell, `A1:C30` otherwise. Nothing else on this class reads
        // a location back off a one-cell rectangle, and both committed fixtures are wide — so a
        // Describe that always wrote the colon form would satisfy every other assertion we have.
        ReportBuilder one = LayoutReport.Builder();
        Run(Of([PlainRow(7, TestSheets.Text("B7", "x"))]), one);
        LayoutReport.Seal(one).Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "B7")]);

        // The A/B: one more cell, and the same helper writes the range form.
        ReportBuilder two = LayoutReport.Builder();
        Run(Of([PlainRow(7, TestSheets.Text("B7", "x")), PlainRow(9, TestSheets.Text("C9", "x"))]), two);
        LayoutReport.Seal(two).Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "B7:C9")]);

        // And a one-cell explicit area, which reaches the same helper down §4.1's arm.
        DefinedName[] names =
        [
            new DefinedName(
                DefinedName.PrintArea,
                LocalSheetId: 0,
                "Sheet1!$K$3",
                [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("K3", "K3"))]),
        ];

        ReportBuilder area = LayoutReport.Builder();
        Run(Of([PlainRow(7, TestSheets.Text("B7", "x"))]), area, names);
        LayoutReport.Seal(area).Feature(Features.F_LAY_PrintArea, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "K3")]);
    }

    [Fact]
    public void A_merge_reads_only_the_cells_inside_it_on_a_sheet_big_enough_to_search()
    {
        // §4.2(c) on the shape ContainsSignificant is written for. It enters both axes through a
        // binary search, and every other merge test here puts one cell on one row — where a search
        // over a single-element list is right whatever it does. Nine rows of nine cells, all
        // present and unstyled but one, and the merge is E5:G7.
        //
        // The two negative arms are what a search that undershoots gets wrong: it would begin the
        // scan before the merge's first row or first column, and the loop that follows bounds only
        // the far edge — so a significant cell one step OUTSIDE the rectangle would qualify it.
        Box(Of(Grid("D6"), merges: [Range("E5", "G7")]))
            .ShouldBe(Range("D6", "D6"), "one column left of the merge");
        Box(Of(Grid("F4"), merges: [Range("E5", "G7")]))
            .ShouldBe(Range("F4", "F4"), "one row above the merge");

        // The positive arm, so neither assertion above can pass on a merge that never qualifies.
        Box(Of(Grid("F6"), merges: [Range("E5", "G7")]))
            .ShouldBe(Range("E5", "G7"), "inside the merge");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Deciding_under_any_current_culture_changes_nothing(string culture)
    {
        // FS-03 §1's "no locale" (RENDLIO002), against the host rather than the clock — the sibling
        // of the double-run diff above. Both places this module turns something into a string are
        // pinned to the invariant culture at their source (CellRef.ToA1, WarningMessageTable.
        // Format), so this holds them there rather than reporting a defect: de-DE groups digits
        // with a stop, ar-SA can select Arabic-Indic ones, and tr-TR is what a name match that
        // stopped being ordinal would fail under.
        string invariant = Decide();

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Decide().ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Rows 1–9 over columns A–I, every cell present and none significant but the one named.
    /// </summary>
    /// <param name="significant">The A1 address of the one cell that carries characters.</param>
    /// <returns>The rows.</returns>
    private static List<Row> Grid(string significant)
    {
        List<Row> rows = new(9);
        for (int row1 = 1; row1 <= 9; row1++)
        {
            var cells = new Cell[9];
            for (int column1 = 1; column1 <= 9; column1++)
            {
                string a1 = new CellRef(row1, column1).ToA1();
                cells[column1 - 1] = string.Equals(a1, significant, StringComparison.Ordinal)
                    ? TestSheets.Text(a1, "x")
                    : Blank(a1, 0);
            }

            rows.Add(PlainRow(row1, cells));
        }

        return rows;
    }

    /// <summary>
    /// Every arm of §4 with something to print, as one string: the rectangles decided and the
    /// report written, over both committed fixtures and the W3006 fallback.
    /// </summary>
    /// <remarks>
    /// The last sheet is one cell at <c>XFD1048576</c> — the largest reference the grid has — so
    /// the row number the location carries is wide enough for a thousands separator to show in it.
    /// </remarks>
    /// <returns>The description.</returns>
    private static string Decide()
    {
        ReportBuilder report = LayoutReport.Builder();
        List<string> decided = [];

        foreach (string fixture in LayoutFixtures.All)
        {
            // Every sheet of every fixture, because LAY/print-area-whole-column declares two and its
            // second one is the §4.1 arm the first cannot reach — a row range, whose columns are the
            // ones the used range decides.
            foreach (Sheet sheet in LayoutFixtures.Worksheets(fixture))
            {
                SheetPrintRegions regions = PrintRegions.For(
                    sheet,
                    LayoutFixtures.DefinedNames(fixture),
                    LayoutFixtures.Styles(),
                    NoConditionalFormatFacets.Instance,
                    NoDrawingFacets.Instance,
                    report);

                decided.Add($"{fixture} {sheet.Name} {regions.Source} " + string.Join(
                    ",",
                    regions.Areas.Select(static area => area.From.ToA1() + ":" + area.To.ToA1())));
            }
        }

        DefinedName[] broken =
        [
            new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, "Sheet1!#REF!", Areas: []),
        ];

        Run(Of([PlainRow(CellRef.MaxRow, TestSheets.Text("XFD1048576", "x"))]), report, broken);

        return string.Join("\n", decided)
            + "\n"
            + CompatibilityReportSerializer.ToJson(LayoutReport.Seal(report));
    }

    /// <summary>The §4.2 rectangle for a sheet, or <see langword="null"/> when it prints nothing.</summary>
    private static CellRange? Box(
        Sheet sheet,
        IConditionalFormatFacets? facets = null,
        StyleTable? styles = null)
    {
        SheetPrintRegions regions = PrintRegions.For(
            sheet,
            [],
            styles ?? Table,
            facets ?? NoConditionalFormatFacets.Instance,
            NoDrawingFacets.Instance,
            LayoutReport.Builder());

        return regions.Areas.Count == 0 ? null : regions.Areas.ShouldHaveSingleItem();
    }

    /// <summary>The §4.2 rectangle for a sheet resolved against a table the test supplies.</summary>
    private static CellRange? Box(Sheet sheet, StyleTable styles) => Box(sheet, facets: null, styles);

    private static SheetPrintRegions Run(
        Sheet sheet,
        ReportBuilder report,
        IReadOnlyList<DefinedName>? names = null,
        IDrawingFacets? drawings = null) =>
        PrintRegions.For(
            sheet,
            names ?? [],
            Table,
            NoConditionalFormatFacets.Instance,
            drawings ?? NoDrawingFacets.Instance,
            report);

    /// <summary>A conditional-formatting seam that paints one fixed rectangle.</summary>
    private sealed class PaintedRange(CellRange painted) : IConditionalFormatFacets
    {
        public CellRange? PaintedBounds(Sheet sheet)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            return painted;
        }
    }

    /// <summary>A §4.2(e) seam that anchors one fixed rectangle.</summary>
    private sealed class AnchoredRange(CellRange anchored) : IDrawingFacets
    {
        public CellRange? AnchorBounds(Sheet sheet)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            return anchored;
        }
    }
}
