using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.4: which cells hold the same value. The pairs are the ones Excel was shown in
/// <c>tools/oracle-probe/fs04-cf-paint-author.py</c>, sheets <c>Same</c> and <c>TildeSame</c>, with its answer for each of the
/// two cells.
/// </summary>
public sealed class CfDuplicateKeysTests
{
    [Theory]
    [InlineData("#N/A", "#N/A", true, true)]
    [InlineData("#N/A", "#DIV/0!", false, false)]
    [InlineData("TRUE", "TRUE", true, true)]
    [InlineData("'TRUE", "TRUE", false, false)]
    [InlineData("'#N/A", "#N/A", false, false)]
    [InlineData("'TRUE", "'true", true, true)]
    [InlineData("'1", "1", true, true)]
    [InlineData("'01", "1", true, true)]
    [InlineData("'1.0", "1", true, true)]
    [InlineData("'1e0", "1", true, true)]
    [InlineData("'50%", "0.5", true, true)]
    [InlineData("'1,000", "1000", true, true)]
    [InlineData("'$1", "1", true, true)]
    [InlineData("'(5)", "-5", true, true)]
    [InlineData("'-0", "0", true, true)]
    [InlineData("'a ", "'a", false, false)]
    [InlineData("'a*", "'ab", true, false)]
    [InlineData("'a?", "'ab", true, false)]
    [InlineData("'a~*", "'a*", false, true)]
    [InlineData("'~10", "'~10", true, true)]
    [InlineData("'~a", "'a", false, false)]
    [InlineData("'a~", "'a~", true, true)]
    [InlineData("'~", "'~", true, true)]
    [InlineData("'a~b", "'a~b", true, true)]
    [InlineData("'a~b", "'ab", false, false)]
    [InlineData("'<5", "3", false, false)]
    [InlineData("'=a", "'a", false, false)]
    [InlineData("'", "'", true, true)]
    [InlineData("0", "", false, null)]
    [InlineData("'", "", true, null)]
    public void Two_cells_hold_the_same_value_when_Excel_says_so(string first, string second, bool one, bool? other)
    {
        CellValue upper = Of(first);
        CellValue lower = Of(second);
        List<(string, CellValue)> cells = [("A1", upper), ("A3", new CellValue.Number(77))];
        if (lower is not CellValue.Blank)
        {
            cells.Add(("A2", lower));
        }

        var keys = new CfDuplicateKeys(CfSheet.Of([.. cells]), [CfSheet.Range("A1", "A3")]);
        keys.HasAnother(upper).ShouldBe(one);
        keys.HasAnother(lower).ShouldBe(other);
    }

    [Theory]
    [InlineData("1,00")]
    [InlineData("1,0000")]
    [InlineData("1000,000")]
    [InlineData(",100")]
    [InlineData("1e999")]
    [InlineData("NaN")]
    [InlineData("0x1")]
    [InlineData("1 2")]
    [InlineData("--1")]
    [InlineData("(-1)")]
    [InlineData("%")]
    [InlineData("")]
    public void A_text_that_is_no_number_stays_a_text(string text) => CfNumberText.Read(text).ShouldBeNull();

    [Theory]

    // 0.1 + 0.2 is not 0.3 and is a duplicate of it: fifteen significant digits are compared.
    [InlineData(0.30000000000000004, 0.3, true)]
    [InlineData(1.000000000000001, 1, true)]
    [InlineData(1.00000000000001, 1, false)]
    [InlineData(-0.0, 0, true)]
    [InlineData(1e+300, 1.00000000000000001e+300, true)]
    [InlineData(double.MaxValue, 1.79769313486231e+308, false)]
    [InlineData(double.Epsilon, 0, false)]
    public void A_number_is_compared_at_fifteen_digits_in_no_culture(double one, double other, bool same)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            0.5.ToString(CultureInfo.CurrentCulture).ShouldBe("0,5");
            var keys = new CfValueKeys(CfReading.Unmetered);
            (keys.Of(new CellValue.Number(one)) == keys.Of(new CellValue.Number(other))).ShouldBe(same);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void The_kinds_of_a_value_have_keys_of_their_own_and_a_blank_has_none()
    {
        var keys = new CfValueKeys(CfReading.Unmetered);
        List<string> values = ["'TRUE", "TRUE", "'#N/A", "#N/A", "1", "'x"];
        int[] given = [.. values.Select(text => keys.Of(Of(text)))];

        given.ShouldBeUnique();
        keys.TextOf(given[0]).ShouldBe("TRUE");
        keys.TextOf(given[1]).ShouldBeNull();
        keys.Of(CellValue.Blank.Instance).ShouldBe(CfValueKeys.None);
    }

    [Fact]
    public void A_cell_the_ranges_name_twice_is_one_cell_and_a_hidden_row_counts()
    {
        Sheet plain = CfSheet.OfColumn("A", 1, 2, 2);
        Sheet hidden = plain with { Rows = [.. plain.Rows.Select(static row => row with { Hidden = true })] };
        var keys = new CfDuplicateKeys(hidden, [CfSheet.Range("A1", "A3"), CfSheet.Range("A1", "A2")]);

        keys.HasAnother(new CellValue.Number(1)).ShouldBe(false);
        keys.HasAnother(new CellValue.Number(2)).ShouldBe(true);
    }

    [Fact]
    public void Patterns_without_a_budget_are_compared_to_the_end()
    {
        // Two thousand patterns that match themselves alone, each beside as many other texts.
        CellValue[] values =
        [
            .. Enumerable.Range(1, 2_000).Select(static at =>
                new CellValue.Text(RichText.Plain("x?" + at.ToString("D8", CultureInfo.InvariantCulture)))),
        ];
        var keys = new CfDuplicateKeys(
            CfSheet.Of([.. values.Select(static (value, at) => ("A" + (at + 1).ToString(CultureInfo.InvariantCulture), value))]),
            [CfSheet.Range("A1", "A2000")]);

        values.ShouldAllBe(value => keys.HasAnother(value) == false);
    }

    private static CellValue Of(string text) => text switch
    {
        "" => CellValue.Blank.Instance,
        "TRUE" => new CellValue.Boolean(true),
        "#N/A" => new CellValue.Error(CellError.NA),
        "#DIV/0!" => new CellValue.Error(CellError.Div0),
        _ when text[0] == '\'' => new CellValue.Text(RichText.Plain(text[1..])),
        _ => new CellValue.Number(double.Parse(text, CultureInfo.InvariantCulture)),
    };
}
