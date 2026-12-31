namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.2's <c>$</c> markers as the grammar now reports them — the five-out
/// <see cref="A1Reference.TryParse(ReadOnlySpan{char}, out int, out int, out bool, out bool)"/>,
/// which exists because §4.2 keeps the markers on the one reference it calls <em>shifted</em>:
/// FS-04 §5.1's <c>cellIs</c> operand.
/// </summary>
/// <remarks>
/// The rest of the grammar is exercised through the readers that use it — this class covers only
/// what the amendment added, and the cases the CF operand path cannot reach on its own (a bare
/// column, a bare row, and a refused token).
/// </remarks>
public sealed class A1ReferenceAbsolutenessTests
{
    [Theory]
    [InlineData("B7", false, false)]
    [InlineData("$B7", true, false)]
    [InlineData("B$7", false, true)]
    [InlineData("$B$7", true, true)]
    [InlineData("b7", false, false)]
    [InlineData("$b$7", true, true)]
    public void A_cell_token_reports_a_marker_per_part(string token, bool column, bool row)
    {
        A1Reference.TryParse(token, out int columnIndex, out int rowIndex, out bool columnAbs, out bool rowAbs)
            .ShouldBe(A1TokenKind.Cell, token);

        columnIndex.ShouldBe(2);
        rowIndex.ShouldBe(7);
        columnAbs.ShouldBe(column);
        rowAbs.ShouldBe(row);
    }

    [Theory]
    [InlineData("B", false)]
    [InlineData("$B", true)]
    public void A_bare_column_reports_only_its_own_marker(string token, bool column)
    {
        A1Reference.TryParse(token, out _, out _, out bool columnAbs, out bool rowAbs)
            .ShouldBe(A1TokenKind.Column, token);

        columnAbs.ShouldBe(column);

        // There is no row part, so there is no marker on one — reporting `true` here would let a
        // consumer hold fixed a part the token never named.
        rowAbs.ShouldBeFalse();
    }

    [Theory]
    [InlineData("7", false)]
    [InlineData("$7", true)]
    public void A_bare_row_reports_only_its_own_marker(string token, bool row)
    {
        // The case that separates the flags from the scanner's two positions: "$7" leaves its only
        // `$` in the *letters* slot, because there are no letters for it to precede, and it is
        // still an absolute row.
        A1Reference.TryParse(token, out _, out _, out bool columnAbs, out bool rowAbs)
            .ShouldBe(A1TokenKind.Row, token);

        rowAbs.ShouldBe(row);
        columnAbs.ShouldBeFalse();
    }

    [Theory]

    // A `$` introducing nothing.
    [InlineData("$B$")]
    [InlineData("$$7")]

    // Outside the addressable grid (§4.2), which this overload refuses like the three-out one.
    [InlineData("$XFE$1")]
    [InlineData("$B$1048577")]

    // Not the grammar at all.
    [InlineData("$SUM(A1)")]
    [InlineData("")]
    public void A_refused_token_reports_no_markers(string token)
    {
        // Both flags are cleared on a refusal, so a caller that ignored the return value cannot
        // read absoluteness out of a reference that was never parsed.
        A1Reference.TryParse(token, out _, out _, out bool columnAbs, out bool rowAbs)
            .ShouldBe(A1TokenKind.None, token);

        columnAbs.ShouldBeFalse(token);
        rowAbs.ShouldBeFalse(token);
    }

    [Theory]
    [InlineData("$B$7")]
    [InlineData("$B")]
    [InlineData("$7")]
    [InlineData("$B$")]
    public void The_three_out_overload_answers_exactly_as_it_did(string token)
    {
        // Everything §4.2 calls a *fixed area* still takes the marker-blind overload and still
        // reads the same shape and the same address — the amendment widened what the grammar can
        // report, not what it admits.
        A1Reference.TryParse(token, out int column, out int row)
            .ShouldBe(A1Reference.TryParse(token, out _, out _, out _, out _), token);

        A1Reference.TryParse(token, out int columnAgain, out int rowAgain, out _, out _);
        columnAgain.ShouldBe(column, token);
        rowAgain.ShouldBe(row, token);
    }
}
