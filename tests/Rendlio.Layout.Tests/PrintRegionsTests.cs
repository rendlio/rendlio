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
        Box(Of([PlainRow(2, Text("B2", "x"))])).ShouldBe(Range("B2", "B2"));
        Box(Of([PlainRow(2, Text("B2", "   "))])).ShouldBe(Range("B2", "B2"), "whitespace-only counts");
        Box(Of([PlainRow(2, Text("B2", string.Empty))])).ShouldBeNull("text with no characters");
        Box(Of([PlainRow(2, Blank("B2", style: null))])).ShouldBeNull("an empty c element");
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
        Box(Of([PlainRow(2, Text("B2", "x"))], merges: [Range("B2", "D4")]))
            .ShouldBe(Range("B2", "D4"));
        Box(Of([PlainRow(6, Text("A6", "x"))], merges: [Range("B2", "D4")]))
            .ShouldBe(Range("A6", "A6"));

        // A merge whose only occupant is insignificant does not qualify either — the test is
        // (a)/(b) inside the rectangle, not "the rectangle was declared".
        Box(Of([PlainRow(2, Text("B2", string.Empty)), PlainRow(6, Text("A6", "x"))], merges: [Range("B2", "D4")]))
            .ShouldBe(Range("A6", "A6"));
    }

    [Fact]
    public void A_merge_is_found_wherever_its_significant_cell_sits_inside_it()
    {
        // The scan into the merge starts from a binary search on both axes, so its edges are worth
        // stating: the first row, the last row, the first column and the last column all count.
        foreach (string reference in (string[])["B2", "D2", "B4", "D4", "C3"])
        {
            Box(Of([PlainRow(Ref(reference).Row1, Text(reference, "x"))], merges: [Range("B2", "D4")]))
                .ShouldBe(Range("B2", "D4"), reference);
        }

        // And a cell one step outside each edge is outside the merge, so the merge contributes
        // nothing and the box is the cell alone.
        foreach (string reference in (string[])["A2", "E2", "B1", "B5"])
        {
            Box(Of([PlainRow(Ref(reference).Row1, Text(reference, "x"))], merges: [Range("B2", "D4")]))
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
            PlainRow(4, Text("C4", "x")),
            PlainRow(9, Text("H9", "x")),
        ]);

        Box(sheet).ShouldBe(Range("C4", "H9"));
    }

    [Fact]
    public void A_sheet_with_no_significant_cell_emits_no_pages_and_says_so_once()
    {
        // "No significant cells → the sheet emits zero pages, sheets[].printed=false, W3021."
        ReportBuilder builder = LayoutReport.Builder();
        SheetPrintRegions regions = Run(
            Of([PlainRow(2, Blank("B2", FontOnlyXf), Text("C2", string.Empty))], name: "Empty"),
            builder);

        regions.Areas.ShouldBeEmpty();
        regions.Source.ShouldBe(PrintRegionSource.None);
        regions.Printed.ShouldBeFalse();

        CompatibilityReport report = LayoutReport.Seal(builder);
        ReportWarning warning = report.Warnings(LayoutWarnings.SheetHasNoPrintableContent).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Sheet 'Empty' has no printable content; skipped");
        warning.Location.ShouldBe(ReportLocation.ForSheet("Empty"));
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
        SheetPrintRegions regions = Run(Of([PlainRow(3, Text("C3", "x"))]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("C3", "C3")]);

        CompatibilityReport report = LayoutReport.Seal(builder);
        ReportWarning warning = report.Warnings(LayoutWarnings.PrintAreaInvalid).ShouldHaveSingleItem();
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
        SheetPrintRegions regions = Run(Of([PlainRow(3, Text("C3", "x"))]), builder, names);

        regions.Source.ShouldBe(PrintRegionSource.UsedRange);
        regions.Areas.ShouldBe([Range("C3", "C3")]);
        LayoutReport.Seal(builder).Warnings(LayoutWarnings.PrintAreaInvalid).ShouldBeEmpty();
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
        SheetPrintRegions regions = Run(Of([PlainRow(1, Text("A1", "x"))]), builder, names);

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

        SheetPrintRegions regions = Run(Of([PlainRow(1, Text("A1", "x"))]), LayoutReport.Builder(), names);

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
            Of([PlainRow(1, Text("A1", "x"))], kind: SheetKind.Chartsheet, name: "Chart1"),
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
        Sheet chart = Of([PlainRow(1, Text("A1", "x"))], kind: SheetKind.Chartsheet, name: "Chart1");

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
            SheetPrintRegions regions = Run(Of([PlainRow(1, Text("A1", "x"))], kind: kind), builder);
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
        Sheet sheet = Of([PlainRow(4, Text("C4", "x"))]);

        Box(sheet).ShouldBe(Range("C4", "C4"));
        Box(sheet, new PaintedRange(Range("A1", "A1"))).ShouldBe(Range("A1", "C4"));

        // And a sheet with nothing but a CF facet still prints — (d) is a source of significance,
        // not a modifier of one.
        Box(Of([]), new PaintedRange(Range("B2", "D5"))).ShouldBe(Range("B2", "D5"));
    }

    [Fact]
    public void A_gradient_fill_makes_its_cell_significant_and_a_stopless_one_does_not()
    {
        // FS-03 OPEN-16's implemented reading: §4.2(b) is stated over patternType and a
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
        Box(Of([PlainRow(2, Text("B2", "x", style: 99))])).ShouldBe(Range("B2", "B2"));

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
            sheet, names, LayoutFixtures.Styles(), NoConditionalFormatFacets.Instance, first);
        SheetPrintRegions two = PrintRegions.For(
            sheet, names, LayoutFixtures.Styles(), NoConditionalFormatFacets.Instance, second);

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
            PrintRegions.For(null!, [], Table, NoConditionalFormatFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, null!, Table, NoConditionalFormatFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, [], null!, NoConditionalFormatFacets.Instance, report));
        Should.Throw<ArgumentNullException>(() => PrintRegions.For(sheet, [], Table, null!, report));
        Should.Throw<ArgumentNullException>(() =>
            PrintRegions.For(sheet, [], Table, NoConditionalFormatFacets.Instance, null!));
        Should.Throw<ArgumentNullException>(() => NoConditionalFormatFacets.Instance.PaintedBounds(null!));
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
            LayoutReport.Builder());

        return regions.Areas.Count == 0 ? null : regions.Areas.ShouldHaveSingleItem();
    }

    /// <summary>The §4.2 rectangle for a sheet resolved against a table the test supplies.</summary>
    private static CellRange? Box(Sheet sheet, StyleTable styles) => Box(sheet, facets: null, styles);

    private static SheetPrintRegions Run(
        Sheet sheet,
        ReportBuilder report,
        IReadOnlyList<DefinedName>? names = null) =>
        PrintRegions.For(sheet, names ?? [], Table, NoConditionalFormatFacets.Instance, report);

    /// <summary>A conditional-formatting seam that paints one fixed rectangle.</summary>
    private sealed class PaintedRange(CellRange painted) : IConditionalFormatFacets
    {
        public CellRange? PaintedBounds(Sheet sheet)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            return painted;
        }
    }
}
