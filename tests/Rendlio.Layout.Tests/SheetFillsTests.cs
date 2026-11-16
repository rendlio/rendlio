using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §7's rule-(b) resolver on its own: which cells have an effective fill, and which of them
/// paint.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two questions, and the class answers them at once.</b> <em>Which</em> style index applies is
/// FS-01 §6.2's ladder (<see cref="CellStyleLadder"/>), and <em>whether</em> the fill it names puts
/// ink on the page is <see cref="PrintRegions.StatesAFill"/> — the predicate §4.2(b) already asks,
/// shared so that a ruling on FS-03 <b>OPEN-20</b> cannot move one section and leave the other
/// behind. Both are exercised here from a table, because through <see cref="GridlineLayer"/> the
/// two are only ever visible as an edge that is or is not drawn.
/// </para>
/// <para>
/// <b>The ladder is where §7 and §4.2(b) part company.</b> §4.2(b)'s carve-out is normative — "row/
/// column default styles do NOT make their cells significant" — and §7 has none, because it asks
/// about ink rather than about the printed rectangle. So the row and column rungs below are the
/// assertion that this resolver is not <see cref="PrintRegions"/>' one under another name.
/// </para>
/// </remarks>
public sealed class SheetFillsTests
{
    /// <summary>A solid green — <c>fills</c> index 1 in every rig below.</summary>
    private static readonly Fill Solid = new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0x00FF00), Rgba.White);

    [Fact]
    public void A_fill_on_the_cells_own_style_is_an_effective_fill()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1), Blank("B1", 0))]);
        var fills = new SheetFills(sheet, Styles([Xf(), Xf(fillId: 1)], fills: [Fill.None, Solid]));

        fills.At(Ref("A1")).ShouldBeTrue();
        fills.At(Ref("B1")).ShouldBeFalse();
    }

    [Fact]
    public void A_fill_the_row_or_the_column_declares_is_an_effective_fill()
    {
        // FS-01 §6.2's second and third rungs. A cell that states no @s of its own takes the row's
        // when the row carries @customFormat, else a covering `cols/col`'s @style — and either one
        // paints over the gridline exactly like a fill on the cell itself.
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: [Fill.None, Solid]);

        new SheetFills(Of([StyledRow(1, 1, Blank("A1", null))]), styles).At(Ref("A1")).ShouldBeTrue();
        new SheetFills(Of([PlainRow(1, Blank("A1", null))], columns: [StyledColumns(1, 1, 1)]), styles)
            .At(Ref("A1")).ShouldBeTrue();

        // The rung above wins: a cell that states its own unfilled @s is not filled by its row.
        new SheetFills(Of([StyledRow(1, 1, Blank("A1", 0))]), styles).At(Ref("A1")).ShouldBeFalse();
    }

    [Fact]
    public void A_row_that_does_not_carry_customFormat_does_not_reach_its_style()
    {
        // FS-01 §6.2's condition on the second rung, verbatim: the row's @s applies only when the
        // row carries @customFormat="1". PlainRow states a style index of 0 and no flag.
        Sheet sheet = Of([new Row(1, null, false, false, StyleXf: 1, CustomFormat: false, 0, [Blank("A1", null)])]);

        new SheetFills(sheet, Styles([Xf(), Xf(fillId: 1)], fills: [Fill.None, Solid]))
            .At(Ref("A1")).ShouldBeFalse();
    }

    [Fact]
    public void A_cell_the_sheet_states_nothing_for_takes_the_column_or_the_default()
    {
        // The ladder reaches cells that have no `c` element at all — selecting a whole column in
        // Excel and filling it writes `cols/col/@style` and no cells — which is the case a resolver
        // walking stated cells alone would miss entirely.
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: [Fill.None, Solid]);

        new SheetFills(Of(columns: [StyledColumns(2, 4, 1)]), styles).At(Ref("C7")).ShouldBeTrue();
        new SheetFills(Of(columns: [StyledColumns(2, 4, 1)]), styles).At(Ref("E7")).ShouldBeFalse();
        new SheetFills(Of(), styles).At(Ref("C7")).ShouldBeFalse();
    }

    /// <summary>Whether the fill paints is FS-01 §6.5's, through the predicate §4.2(b) shares.</summary>
    /// <remarks>
    /// <c>none</c> paints nothing and is §6.5's "gridlines show through" in so many words; every
    /// other pattern paints, <c>gray125</c> included, which is why the fixtures leave that slot
    /// unreferenced. The gradient arm is FS-03 <b>OPEN-20</b>'s implemented reading — a gradient
    /// with a usable stop paints — and a ruling on that row moves this and §4.2(b) together.
    /// </remarks>
    [Theory]
    [InlineData(PatternType.None, false)]
    [InlineData(PatternType.Solid, true)]
    [InlineData(PatternType.Gray125, true)]
    [InlineData(PatternType.DarkHorizontal, true)]
    public void A_pattern_paints_unless_it_is_none(PatternType pattern, bool paints)
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);
        StyleTable styles = Styles(
            [Xf(), Xf(fillId: 1)],
            fills: [Fill.None, new Fill.Pattern(pattern, Rgba.FromRgb(0x00FF00), Rgba.White)]);

        new SheetFills(sheet, styles).At(Ref("A1")).ShouldBe(paints);
    }

    [Fact]
    public void A_fill_id_past_the_table_names_no_fill()
    {
        // FS-01 §6.5 gives that case no warning code and the conservative reading is the record that
        // states nothing — so the cell has no effective fill and §7 draws its edges.
        Sheet sheet = Of([PlainRow(1, Blank("A1", 1))]);

        new SheetFills(sheet, Styles([Xf(), Xf(fillId: 9)], fills: [Fill.None, Solid]))
            .At(Ref("A1")).ShouldBeFalse();
    }

    [Fact]
    public void A_reference_outside_the_addressable_grid_fills_nothing()
    {
        // FS-01 §4.2's grid. §7's caller never asks — GridlinePage tests the page slice first, and a
        // slice is inside the area — but the resolver is total, on the same terms SheetBorders is.
        Sheet sheet = Of(columns: [StyledColumns(1, 16384, 1)]);
        var fills = new SheetFills(sheet, Styles([Xf(), Xf(fillId: 1)], fills: [Fill.None, Solid]));

        fills.At(new CellRef(1, 1)).ShouldBeTrue();
        fills.At(new CellRef(0, 1)).ShouldBeFalse();
        fills.At(new CellRef(1, 0)).ShouldBeFalse();
    }

    [Fact]
    public void Arguments_are_guarded()
    {
        Should.Throw<ArgumentNullException>(() => new SheetFills(null!, Styles([Xf()])));
        Should.Throw<ArgumentNullException>(() => new SheetFills(Of(), null!));
        Should.Throw<ArgumentNullException>(() => new CellStyleLadder(null!));
    }
}
