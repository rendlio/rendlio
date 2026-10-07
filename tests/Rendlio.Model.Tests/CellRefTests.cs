namespace Rendlio.Model.Tests;

/// <summary>
/// <see cref="CellRef.ToA1"/> as FS-01 §4.2's inverse, and as <b>public</b> surface over a struct
/// with no construction validation — so the cases the engine itself never reaches are part of the
/// contract too.
/// </summary>
public sealed class CellRefTests
{
    [Theory]

    // §4.2's bijective base-26: value(A) = 1, so Z→AA is a carry and not a digit rollover.
    [InlineData(1, 1, "A1")]
    [InlineData(1, 26, "Z1")]
    [InlineData(1, 27, "AA1")]
    [InlineData(1, 52, "AZ1")]
    [InlineData(1, 53, "BA1")]
    [InlineData(1, 702, "ZZ1")]
    [InlineData(1, 703, "AAA1")]
    [InlineData(2, 28, "AB2")]

    // The corners of the addressable grid (§4.2).
    [InlineData(1_048_576, 16_384, "XFD1048576")]
    public void An_address_spells_its_A1_reference(int row, int column, string expected)
    {
        new CellRef(row, column).ToA1().ShouldBe(expected);
    }

    [Fact]
    public void A_column_past_the_grid_is_still_spelled_in_full()
    {
        // The W1016 path formats exactly this: the column after XFD, on a cell §4.2 cannot place.
        // A formatter that refused would leave the warning with nothing to quote.
        new CellRef(9, CellRef.MaxColumn + 1).ToA1().ShouldBe("XFE9");
    }

    [Theory]

    // The boundaries of each letter width, well past anything a workbook can hold. A buffer sized
    // to the engine's own needs truncated here — silently returning a *different*, valid-looking
    // reference — which is the one failure mode a public formatter must not have.
    [InlineData(18_278, "ZZZ")]
    [InlineData(18_279, "AAAA")]
    [InlineData(475_254, "ZZZZ")]
    [InlineData(475_255, "AAAAA")]
    [InlineData(321_272_406, "ZZZZZZ")]
    [InlineData(321_272_407, "AAAAAAA")]
    [InlineData(int.MaxValue, "FXSHRXW")]
    public void A_column_no_workbook_can_hold_is_never_truncated(int column, string letters)
    {
        new CellRef(1, column).ToA1().ShouldBe(letters + "1");
    }

    [Theory]

    // A non-positive column names none, so it contributes no letters and the row stands alone.
    // Documented rather than thrown: the one internal caller formats references the grid rejects,
    // and an exception there would turn a reportable W1016 into exit 5.
    [InlineData(7, 0, "7")]
    [InlineData(7, -1, "7")]
    [InlineData(0, 0, "0")]
    public void A_column_at_or_below_zero_contributes_no_letters(int row, int column, string expected)
    {
        new CellRef(row, column).ToA1().ShouldBe(expected);
    }

    // No culture test here: this project runs under the repo-wide InvariantGlobalization, so a
    // forced ar-SA would silently be the invariant culture and the assertion would be vacuous.
    // The row is formatted through CultureInfo.InvariantCulture explicitly (FS-01 §7), and the
    // culture trap that is not vacuous lives in Rendlio.Ooxml.Tests, which opts out.

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(1_048_576, 16_384, true)]
    [InlineData(0, 1, false)]
    [InlineData(1, 0, false)]
    [InlineData(1_048_577, 1, false)]
    [InlineData(1, 16_385, false)]
    public void IsAddressable_is_section_4_2_s_range(int row, int column, bool expected)
    {
        new CellRef(row, column).IsAddressable.ShouldBe(expected);
    }
}
