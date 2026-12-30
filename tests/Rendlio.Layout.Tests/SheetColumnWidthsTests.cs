using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="SheetColumnWidths"/> — FS-03 §2.4 over a sheet's whole column axis, held to the answer
/// a <see cref="SheetGrid"/> gives for the columns both describe.
/// </summary>
/// <remarks>
/// <para>
/// <b>The agreement is the whole contract.</b> The type exists because FS-03 §3.2's candidate set is
/// the row's cells and a row height is a sheet-level fact, so a cell outside every area still needs
/// a width; the danger in answering that separately is a second §2.4 that drifts from the one page
/// slices are cut from. Steps 2–4 are literally shared
/// (<see cref="SheetGridBuilder.ColumnMetric"/>), and these assertions are what say so from outside:
/// column for column, over a sheet that reaches all three of the step's branches and both of
/// step 1's.
/// </para>
/// </remarks>
public sealed class SheetColumnWidthsTests
{
    /// <summary>The Normal size every LAY expectation is stated under, in points.</summary>
    private const double NormalSizePt = 11.0;

    /// <summary>
    /// A sheet whose <c>cols</c> reach every branch §2.4 has: hidden, a stated width, a width
    /// written as zero, a width that converts to no pixels, two spans overlapping so step 1's
    /// tie-break decides, and columns no span covers at all.
    /// </summary>
    /// <remarks>
    /// Columns 1–8. 1 hidden; 2 stated at ten characters; 3 <c>width="0"</c>, which §2.4 step 2 calls
    /// hidden however the file spells it; 4 at 0.001 characters, which converts to 0 px and
    /// is a legitimately zero-width column rather than a hidden one; 5–7 covered twice, the second
    /// span winning by document order; 8 covered by nothing, so §2.3's default.
    /// </remarks>
    private static IReadOnlyList<ColumnSpan> Spans =>
    [
        Span(1, 1, width: null, hidden: true),
        Span(2, 2, width: 10.7109375),
        Span(3, 3, width: 0.0),
        Span(4, 4, width: 0.001),
        Span(5, 7, width: 20.7109375),
        Span(6, 6, width: 5.0),
    ];

    private static PrintedGrid Printed { get; } =
        PrintedGrid.For(GridFonts.Font(requested: "Calibri", used: "Carlito"), NormalSizePt);

    [Fact]
    public void Every_column_a_grid_describes_gets_the_grids_own_answer()
    {
        // Column for column, against the metrics SheetGridBuilder produced from the same sheet. A
        // width a row height was computed from and a width a page slice was cut from have to be the
        // same number, and this is the assertion that keeps them one.
        Sheet sheet = Of(columns: Spans);
        SheetGrid grid = Build(sheet, columns: 8);

        var widths = new SheetColumnWidths(sheet, grid, Printed);

        foreach (ColMetric expected in grid.Cols)
        {
            widths.At(expected.Index).ShouldBe(expected, $"column {expected.Index}");
        }

        // Not vacuous: the eight columns really do land on six different shapes — hidden at zero,
        // ten characters, zero points but not hidden, twenty characters, five characters, and
        // §2.3's default. A sheet whose columns all came out alike would satisfy the loop above by
        // asserting one number eight times.
        grid.Cols.Select(static col => (col.WidthPt, col.Hidden)).Distinct().Count().ShouldBe(6);
    }

    [Fact]
    public void A_column_outside_every_area_is_answered_the_same_way()
    {
        // The case the type exists for. The grid describes columns 1–2; §3.2 asks about 5, which two
        // spans cover and which no area of this sheet contains. The expectation is the grid's own,
        // taken from a second grid built over that column — so the claim is "the same §2.4" and not
        // "some number".
        Sheet sheet = Of(columns: Spans);
        SheetGrid narrow = Build(sheet, columns: 2);
        SheetGrid wide = Build(sheet, columns: 8);

        new SheetColumnWidths(sheet, narrow, Printed).At(5).ShouldBe(wide.Cols[4]);
    }

    [Fact]
    public void The_last_covering_span_in_document_order_wins()
    {
        // §2.4 step 1's tie-break, asked of a column two spans cover: 5–7 states twenty characters
        // and 6–6 states five, and 6 is the second one's. A per-column search that stopped at the
        // FIRST match would answer with the wider span and every row height over that column would
        // be measured against a box the page never draws.
        Sheet sheet = Of(columns: Spans);
        var widths = new SheetColumnWidths(sheet, Build(sheet, columns: 8), Printed);

        widths.At(6).WidthPt.ShouldBeLessThan(widths.At(5).WidthPt);
        widths.At(5).WidthPt.ShouldBe(widths.At(7).WidthPt);
    }

    [Fact]
    public void A_column_no_span_covers_takes_section_2_3s_default()
    {
        Sheet sheet = Of(columns: Spans);
        SheetGrid grid = Build(sheet, columns: 8);

        new SheetColumnWidths(sheet, grid, Printed).At(8)
            .ShouldBe(new ColMetric(8, grid.DefaultColWidthPt, Hidden: false));
    }

    [Fact]
    public void Arguments_outside_the_addressable_sheet_are_refused()
    {
        // FS-01 §4.2's bound, and the one thing a caller can get wrong that an array index would
        // otherwise answer with a stale reference or a crash inside the type.
        Sheet sheet = Of(columns: Spans);
        var widths = new SheetColumnWidths(sheet, Build(sheet, columns: 8), Printed);

        Should.Throw<ArgumentOutOfRangeException>(() => widths.At(0));
        Should.Throw<ArgumentOutOfRangeException>(() => widths.At(CellRef.MaxColumn + 1));
        widths.At(CellRef.MaxColumn).Index.ShouldBe(CellRef.MaxColumn);

        Should.Throw<ArgumentNullException>(() => new SheetColumnWidths(null!, Build(sheet, columns: 1), Printed));
        Should.Throw<ArgumentNullException>(() => new SheetColumnWidths(sheet, null!, Printed));
    }

    private static ColumnSpan Span(int min, int max, double? width, bool hidden = false) =>
        new(min, max, width, hidden, CustomWidth: width is not null, StyleXf: null, OutlineLevel: 0);

    private static SheetGrid Build(Sheet sheet, int columns) => SheetGridBuilder.Build(
        sheet,
        new CellRange(new CellRef(1, 1), new CellRef(1, columns)),
        GridFonts.Font(requested: "Calibri", used: "Carlito"),
        NormalSizePt,
        new ReportBuilder(LayoutEngineRun.Messages));
}
