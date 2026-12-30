using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §2.4, §3.1 and §3.3 through the five committed <c>spec/fixtures/LAY/</c> workbooks — the
/// resolution orders, not the arithmetic, which is <see cref="GridMathTests"/>'s.
/// </summary>
/// <remarks>
/// <para>
/// <b>Targeted assertions rather than a golden IR — a deferral this front decided, not one the FS
/// granted.</b> FS-03's fixture table defaults to a golden <c>expected.ir.json</c> and marks none of
/// these five *assertions*; what made the golden impossible when they landed is that §2 and §3.1
/// produce a <see cref="SheetGrid"/> and no pages, so there was no display list for one to be of.
/// §6's engine now emits their pages with §12's layer 1 and an empty body clip, which pins nothing
/// about a width or a height, so §12's page-assembly child is still what backfills them. The
/// deferral is recorded in FS-03's own Fixtures section and in each fixture's
/// README, so the absence of an <c>expected.ir.json</c> is a stated decision rather than an
/// omission — but until §12 lands, nothing in the tree enforces the golden for these five.
/// </para>
/// <para>
/// <b>Each fixture is read twice.</b> First its markup is walked out of the committed bytes and
/// pinned — the widths, the flags, the elements that are deliberately absent — and only then is the
/// same input handed to the builder as a model. Without the first half the second is a test of two
/// constants agreeing with each other; the technique is
/// <c>Rendlio.Text.Tests.DefaultRowHeightTests</c>'s, for the same reason it gives.
/// </para>
/// <para>
/// The model is built here rather than parsed so that each case isolates §2/§3.1's resolution
/// orders from the parse: FS-03 consumes the model, not the file, and a hand-written
/// <see cref="Rendlio.Model.Sheet"/> is what lets a case state one input and vary one thing. That
/// is also why the markup half walks the XML directly.
/// </para>
/// <para>
/// It used to say this project could not parse, because it referenced only <c>Rendlio.Layout</c>.
/// FS-04 §3's evaluation front has since added the <c>Rendlio.Ooxml</c> edge for the CF fixtures, so
/// the composed route — committed bytes through <c>WorksheetReader</c> into the builder — is
/// reachable from here after all, and <see cref="LayFixtureGridTests"/> takes it for all five
/// fixtures. The two classes are complements: that one pins the chain, this one pins the rules.
/// </para>
/// </remarks>
public sealed class SheetGridTests
{
    /// <summary>The SpreadsheetML main namespace the fixtures' parts are written in.</summary>
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>The grid font every LAY fixture declares.</summary>
    private const string NormalFamily = "Calibri";

    /// <summary>The Normal size every LAY fixture declares.</summary>
    private const double NormalSizePt = 11.0;

    /// <summary>Excel's MDW for that font on the display every reading was taken on (FS-03 §2.1).</summary>
    private const int MdwPx = 13;

    /// <summary>
    /// §2.3 branch 2's default at MDW 13: <c>8×13+9 = 113 → 120 px → 434 printer px → 52.08 pt</c>. The
    /// width every column of every LAY fixture that states nothing takes.
    /// </summary>
    private const double DerivedDefaultWidthPt = 52.08;

    /// <summary>One row of Calibri 11 on paper: 121 printer pixels.</summary>
    private const double LinePt = 14.52;

    [Fact]
    public void ColWidthMdw_turns_the_documents_worked_example_into_60_36_points()
    {
        const string fixture = "LAY/col-width-mdw";

        // The markup half: column A states the FS's own example width, and column B states nothing
        // — so one sheet carries both of §2.4's width-producing steps.
        IReadOnlyList<XElement> spans = Columns(fixture);
        XElement span = spans.ShouldHaveSingleItem();

        span.Attribute("min")!.Value.ShouldBe("1");
        span.Attribute("max")!.Value.ShouldBe("1");
        span.Attribute("width")!.Value.ShouldBe("10.7109375");
        SheetFormatPr(fixture).Attribute("defaultColWidth").ShouldBeNull(
            $"{fixture}: column B's width must come from §2.3's derivation, not from an attribute.");

        // The expectation half.
        SheetGrid grid = Build(Sheet(
            Format(defaultRowHeightPt: 15.0),
            columns: [new ColumnSpan(1, 1, WidthChars: 10.7109375, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
            rows: [PlainRow(1)]),
            columns: 2,
            rows: 1);

        grid.MdwPx.ShouldBe(MdwPx);
        grid.Cols.ShouldBe([
            new ColMetric(1, 60.36, Hidden: false),
            new ColMetric(2, DerivedDefaultWidthPt, Hidden: false),
        ]);

        // 139 px is the number FS-03 §2.2 prints, and 60.36 is what they are on paper. Both are
        // asserted so a failure says which half moved.
        GridMath.PixelsFromCharacters(10.7109375, grid.MdwPx).ShouldBe(139.0);
        grid.DefaultColWidthPt.ShouldBe(DerivedDefaultWidthPt);
    }

    [Fact]
    public void ColDefaultBase_derives_120_pixels_from_baseColWidth_8()
    {
        const string fixture = "LAY/col-default-base";

        // The whole fixture is two absences, so both are pinned: neither attribute may appear, and
        // there may be no `cols` element to shadow the derivation either.
        XElement format = SheetFormatPr(fixture);

        format.Attribute("defaultColWidth").ShouldBeNull($"{fixture}: §2.3 branch 2 needs it absent.");
        format.Attribute("baseColWidth").ShouldBeNull($"{fixture}: the default of 8 is what is pinned.");
        Columns(fixture).ShouldBeEmpty($"{fixture}: a stated width would shadow the default.");

        SheetGrid grid = Build(
            Sheet(Format(defaultRowHeightPt: 15.0), columns: [], rows: [PlainRow(1)]),
            columns: 2,
            rows: 1);

        grid.DefaultColWidthPt.ShouldBe(DerivedDefaultWidthPt);
        grid.Cols.ShouldBe([
            new ColMetric(1, DerivedDefaultWidthPt, Hidden: false),
            new ColMetric(2, DerivedDefaultWidthPt, Hidden: false),
        ]);

        GridMath.DefaultColumnWidthPx(null, null, grid.MdwPx).ShouldBe(120.0);
    }

    [Fact]
    public void ColDefaultExplicit_takes_defaultColWidth_verbatim_through_px()
    {
        const string fixture = "LAY/col-default-explicit";

        SheetFormatPr(fixture).Attribute("defaultColWidth")!.Value.ShouldBe("10");
        Columns(fixture).ShouldBeEmpty($"{fixture}: a stated width would shadow the default.");

        SheetGrid grid = Build(
            Sheet(
                Format(defaultRowHeightPt: 15.0, defaultColumnWidthChars: 10.0),
                columns: [],
                rows: [PlainRow(1)]),
            columns: 2,
            rows: 1);

        // 130 px → 56.4 pt: no padding and no rounding to 8, which are the two things branch 2 does and
        // this branch must not.
        grid.DefaultColWidthPt.ShouldBe(56.4);
        grid.Cols.ShouldAllBe(column => column.WidthPt == 56.4);
        grid.Cols.ShouldAllBe(column => !column.Hidden);
    }

    [Fact]
    public void ColHiddenOutline_hides_the_group_members_and_leaves_the_summary_column_alone()
    {
        const string fixture = "LAY/col-hidden-outline";

        // The markup half. Excel writes a collapsed group as @hidden on the members with
        // @collapsed on the summary column beside them, and the fixture has to actually be that
        // shape or the assertion below tests nothing.
        IReadOnlyList<XElement> spans = Columns(fixture);

        spans.Count.ShouldBe(6);
        spans[1].Attribute("hidden")!.Value.ShouldBe("1");
        spans[1].Attribute("outlineLevel")!.Value.ShouldBe("1");
        spans[2].Attribute("collapsed")!.Value.ShouldBe("1");
        spans[2].Attribute("hidden").ShouldBeNull(
            $"{fixture}: @collapsed marks the summary column and hides nothing (§2.4).");
        // The overlap, whose order in the document is the whole of §2.4 step 1's tie-break. The
        // wide span covering BOTH E and F comes first, and the two narrow ones that follow it are
        // what must win — so the order below is itself the assertion.
        spans[3].Attribute("min")!.Value.ShouldBe("5");
        spans[3].Attribute("max")!.Value.ShouldBe("6");
        spans[3].Attribute("width")!.Value.ShouldBe("255");

        spans[4].Attribute("min")!.Value.ShouldBe("5");
        spans[4].Attribute("max")!.Value.ShouldBe("5");
        spans[4].Attribute("width")!.Value.ShouldBe("0");

        spans[5].Attribute("min")!.Value.ShouldBe("6");
        spans[5].Attribute("max")!.Value.ShouldBe("6");
        spans[5].Attribute("width")!.Value.ShouldBe("12");


        SheetGrid grid = Build(Sheet(
            Format(defaultRowHeightPt: 15.0),
            columns:
            [
                new ColumnSpan(1, 1, 12.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(2, 3, 12.0, Hidden: true, CustomWidth: true, StyleXf: null, OutlineLevel: 1),
                new ColumnSpan(4, 4, 12.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(5, 6, 255.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(5, 5, 0.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(6, 6, 12.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
            ],
            rows: [PlainRow(1)]),
            columns: 6,
            rows: 1);

        // 12 characters are 67.68 pt and 255 are 1438.2 pt: answers that cannot be confused.
        grid.Cols.ShouldBe([
            new ColMetric(1, 67.68, Hidden: false),
            new ColMetric(2, 0.0, Hidden: true),
            new ColMetric(3, 0.0, Hidden: true),
            new ColMetric(4, 67.68, Hidden: false),
            new ColMetric(5, 0.0, Hidden: true),
            new ColMetric(6, 67.68, Hidden: false),
        ]);

        // The tie-break, stated as the thing it is not: neither overlapped column may take the
        // width of the span that covers both of them first.
        grid.Cols.ShouldAllBe(column => column.WidthPt != 1438.2);

        // §2.4's closing paragraph, and the reason there is nothing to implement for @collapsed:
        // the model carries no such flag, so column 4 can only be wrong by the builder inventing
        // one.
        typeof(ColumnSpan).GetProperty("Collapsed").ShouldBeNull();
    }

    [Fact]
    public void RowHeights_applies_every_precedence_rule_of_section_3_1_on_one_sheet()
    {
        const string fixture = "LAY/row-heights";

        // The markup half: five rules, and the two rows that carry the last one are the two that
        // are NOT in the file.
        XElement format = SheetFormatPr(fixture);

        format.Attribute("zeroHeight")!.Value.ShouldBe("1");
        format.Attribute("defaultRowHeight")!.Value.ShouldBe("15");

        var rows = Worksheet(fixture)
            .Descendants(Main + "row")
            .ToDictionary(row => row.Attribute("r")!.Value, row => row, StringComparer.Ordinal);

        rows.Keys.Order(StringComparer.Ordinal).ShouldBe(["1", "2", "3", "5"]);
        rows["1"].Attribute("customHeight")!.Value.ShouldBe("1");
        rows["1"].Attribute("ht")!.Value.ShouldBe("30");
        rows["2"].Attribute("ht")!.Value.ShouldBe("24");
        rows["2"].Attribute("customHeight").ShouldBeNull($"{fixture}: row 2 is the growable case.");
        rows["3"].Attribute("ht").ShouldBeNull($"{fixture}: row 3 takes the sheet default.");
        rows["5"].Attribute("hidden")!.Value.ShouldBe("1");
        rows["5"].Attribute("ht")!.Value.ShouldBe(
            "40", $"{fixture}: @hidden must be seen to beat a height, not merely to fill a gap.");

        SheetGrid grid = Build(Sheet(
            Format(defaultRowHeightPt: 15.0, zeroHeight: true),
            columns: [],
            rows:
            [
                new Row(1, HeightPt: 30.0, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: []),
                new Row(2, HeightPt: 24.0, Hidden: false, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: []),
                PlainRow(3),
                new Row(5, HeightPt: 40.0, Hidden: true, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: []),
            ]),
            columns: 1,
            rows: 6);

        // The sheet states no @customHeight, so the stored 15 is not read: a row is one line of the font.
        grid.DefaultRowHeightPt.ShouldBe(LinePt);
        grid.Rows.ShouldBe([
            // @customHeight: 30 pt on the printer's own pixels, 249 of them.
            new RowMetric(1, 29.88, Hidden: false, AutoGrown: false),

            // @ht with no @customHeight: what stands until §3.2 fits the row.
            new RowMetric(2, 23.88, Hidden: false, AutoGrown: false),

            // An entry stating no height: the sheet default. Its existence is what keeps
            // @zeroHeight off it, which is the distinction rows 4 and 6 make visible.
            new RowMetric(3, LinePt, Hidden: false, AutoGrown: false),

            // No entry at all, and @zeroHeight="1": height 0, hidden (§3.1, §3.3).
            new RowMetric(4, 0.0, Hidden: true, AutoGrown: false),

            // @hidden, which beats the @ht="40" the entry also states.
            new RowMetric(5, 0.0, Hidden: true, AutoGrown: false),
            new RowMetric(6, 0.0, Hidden: true, AutoGrown: false),
        ]);

        // §3.2's seam, left open on purpose: nothing here fits a row.
        grid.Rows.ShouldAllBe(row => !row.AutoGrown);
    }

    [Fact]
    public void Without_zeroHeight_a_row_with_no_entry_takes_the_sheet_default()
    {
        // The control for the fixture above. Every one of its six rows would be right by accident
        // if @zeroHeight were simply ignored and the default happened to be what row 4 wanted — it
        // does not, but the sheet that separates the two readings is worth having: the same rows,
        // the flag cleared.
        SheetGrid grid = Build(Sheet(
            Format(defaultRowHeightPt: 15.0, zeroHeight: false),
            columns: [],
            rows: [PlainRow(3)]),
            columns: 1,
            rows: 4);

        grid.Rows.ShouldBe([
            new RowMetric(1, LinePt, Hidden: false, AutoGrown: false),
            new RowMetric(2, LinePt, Hidden: false, AutoGrown: false),
            new RowMetric(3, LinePt, Hidden: false, AutoGrown: false),
            new RowMetric(4, LinePt, Hidden: false, AutoGrown: false),
        ]);
    }

    [Fact]
    public void A_row_stating_height_zero_is_short_rather_than_hidden()
    {
        // The asymmetry between the two axes, and it is the document's: §2.4 step 2 gives columns
        // an explicit `@width="0"` → hidden rule and §3.1 gives rows no counterpart. So a
        // zero-height row keeps Hidden false — which matters because §3.3 attaches real semantics
        // to a hidden row (it never spills or receives spill) that a merely short one does not
        // have.
        SheetGrid grid = Build(Sheet(
            Format(defaultRowHeightPt: 15.0),
            columns: [],
            rows: [new Row(1, HeightPt: 0.0, Hidden: false, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: [])]),
            columns: 1,
            rows: 1);

        grid.Rows.ShouldHaveSingleItem().ShouldBe(new RowMetric(1, 0.0, Hidden: false, AutoGrown: false));

        // And the column side of the same input, which DOES hide.
        Build(Sheet(
            Format(defaultRowHeightPt: 15.0),
            columns: [new ColumnSpan(1, 1, 0.0, Hidden: false, CustomWidth: false, StyleXf: null, OutlineLevel: 0)],
            rows: []),
            columns: 1,
            rows: 1)
            .Cols.ShouldHaveSingleItem().ShouldBe(new ColMetric(1, 0.0, Hidden: true));

        // A width that merely converts to zero is the third case, and it is neither: 0.001
        // characters is 0 px but is not the width="0" §2.4 step 2 names.
        Build(Sheet(
            Format(defaultRowHeightPt: 15.0),
            columns: [new ColumnSpan(1, 1, 0.001, Hidden: false, CustomWidth: false, StyleXf: null, OutlineLevel: 0)],
            rows: []),
            columns: 1,
            rows: 1)
            .Cols.ShouldHaveSingleItem().ShouldBe(new ColMetric(1, 0.0, Hidden: false));
    }

    [Theory]

    // Without @customHeight Excel reads no default height, stated or not (§3.1, measured).
    [InlineData(null, false, LinePt)]
    [InlineData(30.0, false, LinePt)]

    // With it the default is a stated height like any other: on the printer's pixels.
    [InlineData(30.0, true, 29.88)]
    [InlineData(0.0, true, 0.0)]

    // And finite and never negative, whatever a caller builds: NaN compares false to everything, so it
    // would reach every row of the grid and make every comparison downstream quietly false.
    [InlineData(-1.0, true, 0.0)]
    [InlineData(double.NaN, true, 0.0)]
    [InlineData(double.PositiveInfinity, true, 0.0)]
    [InlineData(double.NegativeInfinity, true, 0.0)]
    [InlineData(409.5, true, 408.0)]
    [InlineData(1000.0, true, 408.0)]
    [InlineData(1e300, true, 408.0)]
    public void The_default_row_height_is_one_line_of_the_grid_font_unless_the_sheet_fixes_it(
        double? stated,
        bool customHeight,
        double expected)
    {
        SheetGrid grid = Build(
            Sheet(Format(defaultRowHeightPt: stated, customHeight: customHeight), columns: [], rows: []), columns: 1, rows: 2);

        grid.DefaultRowHeightPt.ShouldBe(expected);
        grid.Rows.ShouldAllBe(row => row.HeightPt == expected);
    }

    [Theory]

    // A row of 30 pt that is fixed, on a sheet with a view and on one without: 249 and 142 printer pixels in Excel's
    // own PDF of the two (16.0.20625).
    [InlineData(true, 249)]
    [InlineData(false, 142)]
    public void A_sheet_without_a_view_counts_its_stated_heights_in_larger_pixels(bool hasView, int printerPx)
    {
        double expected = printerPx * 72.0 / 600.0;
        Sheet sheet = Sheet(
            Format(defaultRowHeightPt: 30.0, defaultColumnWidthChars: 10.7109375, customHeight: true),
            columns: [],
            rows: [new Row(1, HeightPt: 30.0, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: [])])
            with
        { HasView = hasView };

        SheetGrid grid = Build(sheet, columns: 1, rows: 2);

        grid.Rows.Select(static row => row.HeightPt).ShouldBe([expected, expected], 1e-9);
        grid.Cols.ShouldHaveSingleItem().WidthPt.ShouldBe(60.36, 1e-9, "columns do not ask for the view");

        // The drawings stand on the same rows (FS-03 §14), and without a fixed default a row is a line of the font.
        SheetAxisMetrics.For(sheet, GridFonts.Font(NormalFamily, "Carlito"), NormalSizePt).RowOffsetPt(3).ShouldBe(2 * expected, 1e-9);
        Build(sheet with { Format = Format(defaultRowHeightPt: 30.0) }, columns: 1, rows: 2).Rows[1].HeightPt.ShouldBe(LinePt, 1e-9);
    }

    [Fact]
    public void The_last_span_in_document_order_wins_however_the_spans_overlap()
    {
        // §2.4 step 1's tie-break, over the shapes a per-column search and a stamping pass could
        // disagree on: a later span that covers strictly less than an earlier one, a later span
        // that covers strictly more, and a chain of three where only the last may be seen. The
        // widths are 12, 20 and 30 characters — 67.68, 112.8 and 169.2 pt — so no two readings
        // can produce the same answer.
        SheetGrid grid = Build(Sheet(
            Format(defaultRowHeightPt: 15.0),
            columns:
            [
                new ColumnSpan(1, 4, 12.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(2, 2, 20.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(1, 3, 30.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
            ],
            rows: []),
            columns: 5,
            rows: 1);

        grid.Cols.Select(column => column.WidthPt).ShouldBe(
        [
            169.2,                   // 1: the third span, which is last and covers it
            169.2,                   // 2: the third span again — it beats the narrower second one
            169.2,                   // 3: the third span
            67.68,                    // 4: only the first span reaches this far
            DerivedDefaultWidthPt,   // 5: no span at all
        ]);
    }

    [Fact]
    public void The_grid_is_a_pure_function_of_its_inputs()
    {
        // FS-00 §3 R4 and FS-03 §1, as the double-run diff this front's acceptance text asks for:
        // two independent builds over two independently constructed models of the same sheet have
        // to agree member for member. Record equality would compare the two lists by REFERENCE
        // (SheetGrid says so), so the comparison is over the elements — which is also what a
        // canonical-JSON diff of the IR would end up comparing.
        static Sheet Input() => Sheet(
            Format(defaultRowHeightPt: 14.6, defaultColumnWidthChars: 9.5, zeroHeight: true),
            columns:
            [
                new ColumnSpan(1, 3, 11.25, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                new ColumnSpan(2, 2, null, Hidden: true, CustomWidth: false, StyleXf: null, OutlineLevel: 1),
            ],
            rows:
            [
                new Row(2, 21.75, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: []),
                new Row(4, null, Hidden: false, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: []),
            ]);

        SheetGrid first = Build(Input(), columns: 4, rows: 6);
        SheetGrid second = Build(Input(), columns: 4, rows: 6);

        first.Cols.ShouldBe(second.Cols);
        first.Rows.ShouldBe(second.Rows);
        first.MdwPx.ShouldBe(second.MdwPx);
        first.DefaultColWidthPt.ShouldBe(second.DefaultColWidthPt);
        first.DefaultRowHeightPt.ShouldBe(second.DefaultRowHeightPt);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_grid_is_the_same_under_any_current_culture(string culture)
    {
        // The other half of determinism, and the one a comma-decimal machine finds first. Nothing
        // in the module formats a number, but the font table folds a family name — and the
        // Turkish dotted/dotless i is the pair a culture-aware comparer folds differently, which
        // would silently drop "CALIBRI" out of the table and change every column in the sheet.
        SheetGrid invariant = Build(
            Sheet(Format(defaultRowHeightPt: 15.0), [], []), columns: 2, rows: 2);

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            SheetGrid localised = SheetGridBuilder.Build(
                Sheet(Format(defaultRowHeightPt: 15.0), [], []),
                Range(2, 2),
                GridFonts.Font(requested: "CALIBRI", used: "Carlito"),
                NormalSizePt,
                Builder());

            localised.MdwPx.ShouldBe(invariant.MdwPx);
            localised.Cols.ShouldBe(invariant.Cols);
            localised.Rows.ShouldBe(invariant.Rows);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Every_decision_the_builder_makes_reaches_the_report()
    {
        // FS-00 §3 R2 and FS-03 §1: recorded at the moment of decision. All six ids are `rendered`
        // — §2 and §3 define no W3xxx row, and their two clamps are silent by specification, so
        // there is no deviation to grade. The counts are what make the entries meaningful: two
        // hidden columns and two hidden rows, not "some".
        ReportBuilder report = Builder();

        SheetGridBuilder.Build(
            Sheet(
                Format(defaultRowHeightPt: 15.0, zeroHeight: true),
                columns:
                [
                    new ColumnSpan(1, 1, 12.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0),
                    new ColumnSpan(2, 3, null, Hidden: true, CustomWidth: false, StyleXf: null, OutlineLevel: 1),
                ],
                rows: [new Row(1, 20.0, Hidden: false, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: [])]),
            Range(columns: 4, rows: 3),
            GridFonts.Font(NormalFamily, "Carlito"),
            NormalSizePt,
            report);

        var entries = Seal(report)
            .Features.ToDictionary(entry => entry.Id, entry => entry, StringComparer.Ordinal);

        entries.Keys.Order(StringComparer.Ordinal).ShouldBe(
        [
            Features.F_LAY_ColDefault,
            Features.F_LAY_ColHidden,
            Features.F_LAY_ColWidth,
            Features.F_LAY_Mdw,
            Features.F_LAY_RowHeight,
            Features.F_LAY_RowHidden,
        ]);

        entries.Values.ShouldAllBe(entry => entry.Status == FeatureStatus.Rendered);

        // Once per sheet: the MDW and the two defaults are single decisions, not per-column ones.
        entries[Features.F_LAY_Mdw].Count.ShouldBe(1);
        entries[Features.F_LAY_ColDefault].Count.ShouldBe(1);

        // Per column/row, and only for the ones the file states something about. Column 4 says
        // nothing and rows 2–3 have no entry, so neither is counted as an occurrence of a stated
        // width or height — which is what keeps the count proportional to the file rather than to
        // the range.
        entries[Features.F_LAY_ColWidth].Count.ShouldBe(1);
        entries[Features.F_LAY_ColHidden].Count.ShouldBe(2);
        entries[Features.F_LAY_RowHeight].Count.ShouldBe(1 + 1);
        entries[Features.F_LAY_RowHidden].Count.ShouldBe(2);

        // The locations name the column and the row, as ranges over the grid — a fact about a
        // whole column reported at one cell of it would be misleading — and each names the SHEET.
        // Asserted as the pair, because a location that carries only the ref reads "B1:B3" with
        // nothing saying where: two sheets hiding the same column would emit two indistinguishable
        // retained locations, and FS-09 §6 sorts an absent sheet first, ahead of every located
        // entry any other stage records.
        entries[Features.F_LAY_ColHidden].Locations.Select(where => (where.Sheet, where.Ref))
            .ShouldBe([("Grid", "B1:B3"), ("Grid", "C1:C3")]);
        entries[Features.F_LAY_RowHidden].Locations.Select(where => (where.Sheet, where.Ref))
            .ShouldBe([("Grid", "A2:D2"), ("Grid", "A3:D3")]);

        // And no entry anywhere in the report is missing one, so a call site added later cannot
        // reintroduce the hole one id at a time.
        entries.Values.SelectMany(entry => entry.Locations)
            .ShouldAllBe(where => where.Sheet == "Grid");
    }

    [Fact]
    public void Two_sheets_hiding_the_same_column_are_told_apart_in_the_report()
    {
        // The consequence the assertion above forecloses, stated as its own case: without the sheet
        // name these two occurrences are byte-identical locations, and the report would say a
        // column is hidden twice without saying where either time.
        ReportBuilder report = Builder();

        foreach (string name in (string[])["Alpha", "Beta"])
        {
            SheetGridBuilder.Build(
                new Sheet(
                    Index: 0,
                    SheetId: 1,
                    name,
                    SheetKind.Worksheet,
                    SheetVisibility.Visible,
                    RightToLeft: false,
                    Format(defaultRowHeightPt: 15.0),
                    Columns: [new ColumnSpan(1, 1, null, Hidden: true, CustomWidth: false, StyleXf: null, OutlineLevel: 0)],
                    Rows: [],
                    Merges: [],
                    Hyperlinks: [],
                    ConditionalFormatting: [],
                    ConditionalFormattingExtensions: [],
                    SparklineGroups: [],
                    Print: null,
                    SheetDetections.None,
                    Drawings: []),
                Range(columns: 1, rows: 1),
                GridFonts.Font(NormalFamily, "Carlito"),
                NormalSizePt,
                report);
        }

        FeatureEntry hidden = Seal(report).Features
            .Single(entry => entry.Id == Features.F_LAY_ColHidden);

        hidden.Count.ShouldBe(2);
        hidden.Locations.Select(where => (where.Sheet, where.Ref))
            .ShouldBe([("Alpha", "A1:A1"), ("Beta", "A1:A1")]);
    }

    [Fact]
    public void A_range_the_builder_cannot_describe_is_refused()
    {
        // Loudly rather than by clamping: a transposed rectangle is a caller's defect, and a
        // silently empty grid would move page breaks with nothing recorded anywhere.
        Sheet sheet = Sheet(Format(defaultRowHeightPt: 15.0), [], []);

        foreach (CellRange bad in (CellRange[])
        [
            new(new CellRef(1, 3), new CellRef(1, 2)),
            new(new CellRef(3, 1), new CellRef(2, 1)),
            new(new CellRef(0, 1), new CellRef(1, 1)),
            new(new CellRef(1, 1), new CellRef(CellRef.MaxRow + 1, 1)),
            new(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn + 1)),
        ])
        {
            Should.Throw<ArgumentOutOfRangeException>(
                    () => SheetGridBuilder.Build(
                        sheet, bad, GridFonts.Font(NormalFamily, "Carlito"), NormalSizePt, Builder()))
                .ParamName.ShouldBe("range");
        }
    }

    [Fact]
    public void The_grid_describes_the_range_it_is_given_rather_than_the_whole_sheet()
    {
        // §4's print areas and used-range trimming choose it, and ColMetric's Index exists because
        // of this: the first entry of a grid is not necessarily column A, so a consumer that
        // treated list position as a column number would be wrong on every print area that does
        // not start at A1.
        SheetGrid grid = SheetGridBuilder.Build(
            Sheet(
                Format(defaultRowHeightPt: 15.0),
                columns: [new ColumnSpan(3, 3, 12.0, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
                rows: [new Row(7, 33.0, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, Cells: [])]),
            new CellRange(new CellRef(6, 3), new CellRef(8, 5)),
            GridFonts.Font(NormalFamily, "Carlito"),
            NormalSizePt,
            Builder());

        grid.Cols.Select(column => column.Index).ShouldBe([3, 4, 5]);
        grid.Rows.Select(row => row.Index).ShouldBe([6, 7, 8]);
        grid.Cols[0].WidthPt.ShouldBe(67.68);
        grid.Rows[1].HeightPt.ShouldBe(32.88);
    }

    /// <summary>Builds a grid over columns <c>1..columns</c> and rows <c>1..rows</c>.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="columns">How many columns the range covers, from column 1.</param>
    /// <param name="rows">How many rows it covers, from row 1.</param>
    /// <returns>The grid.</returns>
    private static SheetGrid Build(Sheet sheet, int columns, int rows) => SheetGridBuilder.Build(
        sheet,
        Range(columns, rows),
        GridFonts.Font(requested: NormalFamily, used: "Carlito"),
        NormalSizePt,
        Builder());

    /// <summary>A range from A1 covering <paramref name="columns"/> by <paramref name="rows"/>.</summary>
    /// <param name="columns">The column count.</param>
    /// <param name="rows">The row count.</param>
    /// <returns>The range.</returns>
    private static CellRange Range(int columns, int rows) =>
        new(new CellRef(1, 1), new CellRef(rows, columns));

    /// <summary>A sheet carrying only what FS-03 §2 and §3 read.</summary>
    /// <param name="format">The <c>sheetFormatPr</c> defaults.</param>
    /// <param name="columns">The <c>cols</c> spans, in document order.</param>
    /// <param name="rows">The rows, sparse and ascending.</param>
    /// <returns>The sheet.</returns>
    private static Sheet Sheet(
        SheetFormat format,
        IReadOnlyList<ColumnSpan> columns,
        IReadOnlyList<Row> rows) => new(
        Index: 0,
        SheetId: 1,
        Name: "Grid",
        SheetKind.Worksheet,
        SheetVisibility.Visible,
        RightToLeft: false,
        format,
        columns,
        rows,
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        SheetDetections.None,
        Drawings: []);

    /// <summary>A <c>sheetFormatPr</c> as the model carries it.</summary>
    /// <param name="defaultRowHeightPt"><c>@defaultRowHeight</c>.</param>
    /// <param name="defaultColumnWidthChars"><c>@defaultColWidth</c>.</param>
    /// <param name="zeroHeight"><c>@zeroHeight</c>.</param>
    /// <param name="customHeight"><c>@customHeight</c>, which fixes the default height.</param>
    /// <returns>The format.</returns>
    private static SheetFormat Format(
        double? defaultRowHeightPt,
        double? defaultColumnWidthChars = null,
        bool zeroHeight = false,
        bool customHeight = false) => new(
        defaultRowHeightPt,
        customHeight,
        BaseColumnWidth: null,
        defaultColumnWidthChars,
        zeroHeight);

    /// <summary>A row entry stating no height of its own.</summary>
    /// <param name="index">The 1-based row number.</param>
    /// <returns>The row.</returns>
    private static Row PlainRow(int index) => new(
        index,
        HeightPt: null,
        Hidden: false,
        CustomHeight: false,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        Cells: []);

    private static ReportBuilder Builder() => new(WarningMessageTable.Empty);

    private static CompatibilityReport Seal(ReportBuilder builder) => builder.Build(new ReportEnvelope(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.xlsx"),
        [],
        ReportMode.Diagnose,
        PageCount: 0,
        FormulaReport.None,
        Timings.Zero));

    /// <summary>A committed fixture's worksheet part, as its root element.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The <c>worksheet</c> element.</returns>
    private static XElement Worksheet(string fixture)
    {
        using ZipArchive package = ZipFile.OpenRead(
            RepoPaths.File($"spec/fixtures/{fixture}/input.xlsx"));
        using Stream part = package.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        return XDocument.Load(part).Root!;
    }

    /// <summary>A fixture's <c>sheetFormatPr</c> element.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The element.</returns>
    private static XElement SheetFormatPr(string fixture) =>
        Worksheet(fixture).Elements(Main + "sheetFormatPr").Single();

    /// <summary>A fixture's <c>cols/col</c> spans, in document order.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The spans; empty when the sheet states no <c>cols</c>.</returns>
    private static IReadOnlyList<XElement> Columns(string fixture) =>
        [.. Worksheet(fixture).Elements(Main + "cols").Elements(Main + "col")];
}
