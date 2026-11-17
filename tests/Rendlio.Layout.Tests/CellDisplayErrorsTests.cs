using Rendlio.NumberFormats;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §5.5's <c>pageSetup/@errors</c> row: the display text an error cell takes under each of the
/// four values, applied at §8's cell pass.
/// </summary>
/// <remarks>
/// §5.5, verbatim: "error-cell display text: <c>displayed</c> → FS-02 string as-is; <c>blank</c> →
/// empty; <c>dash</c> → <c>--</c>; <c>NA</c> → <c>#N/A</c>". Four values and four rows; the FS text
/// is read here too, so a change to the table that nobody implemented fails rather than passing.
/// </remarks>
public sealed class CellDisplayErrorsTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    [Fact]
    public void Displayed_keeps_the_string_FS02_rendered()
    {
        IReadOnlyList<OutSegment> rendered = [new OutText("#DIV/0!")];

        CellDisplayFormatter.ApplyErrorDisplay(rendered, ErrorDisplay.Displayed).ShouldBeSameAs(rendered);
    }

    [Fact]
    public void Blank_empties_the_display_entirely()
    {
        // Not an empty string in one segment: no segments at all, so CellDisplay.IsVisible is false
        // and the cell pass returns before it shapes anything or places a block.
        CellDisplayFormatter.ApplyErrorDisplay([new OutText("#DIV/0!")], ErrorDisplay.Blank).ShouldBeEmpty();
    }

    [Fact]
    public void Dash_and_NA_replace_the_whole_display_with_their_own_literal()
    {
        CellDisplayFormatter.ApplyErrorDisplay([new OutText("#DIV/0!")], ErrorDisplay.Dash)
            .ShouldBe([new OutText(CellDisplayFormatter.DashDisplay)]);
        CellDisplayFormatter.ApplyErrorDisplay([new OutText("#REF!")], ErrorDisplay.NA)
            .ShouldBe([new OutText(CellDisplayFormatter.NotAvailableDisplay)]);

        CellDisplayFormatter.DashDisplay.ShouldBe("--");
        CellDisplayFormatter.NotAvailableDisplay.ShouldBe("#N/A");
    }

    [Fact]
    public void The_replacement_covers_a_display_of_several_segments()
    {
        // §5.5 is about the cell's display text and not about one segment of it: a format code that
        // put a literal beside the error's own string still shows `--` and nothing else.
        CellDisplayFormatter.ApplyErrorDisplay(
            [new OutText("("), new OutText("#DIV/0!"), new OutText(")")],
            ErrorDisplay.Dash)
            .ShouldBe([new OutText(CellDisplayFormatter.DashDisplay)]);
    }

    [Fact]
    public void The_four_rows_are_the_four_the_FS_states()
    {
        // The table has four values; a fifth reaching the switch is an enum that grew without §5.5
        // growing, which is a hard failure rather than a silently displayed error string.
        Enum.GetValues<ErrorDisplay>().Length.ShouldBe(4);
        Should.Throw<ArgumentOutOfRangeException>(
            () => CellDisplayFormatter.ApplyErrorDisplay([new OutText("#N/A")], (ErrorDisplay)9));

        string fs = RepoPaths.Text(Fs03);
        fs.ShouldContain("`displayed` → FS-02 string as-is; `blank` → empty; `dash` → `--`; `NA` → `#N/A`");
    }

    [Fact]
    public void Null_segments_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => CellDisplayFormatter.ApplyErrorDisplay(null!, ErrorDisplay.Dash));
    }
}
