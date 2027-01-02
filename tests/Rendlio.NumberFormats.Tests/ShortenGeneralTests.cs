using System.Globalization;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §11 in a column that holds fewer characters than the full string has:
/// <see cref="GeneralString.Within"/>, asked directly. What Excel prints at 24 widths is held against
/// the page in <c>Rendlio.Layout.Tests</c>; here are the rules and what it refuses.
/// </summary>
public sealed class ShortenGeneralTests
{
    private static readonly CultureSpec Comma = CultureSpec.EnUs with { DecimalSep = ",", GroupSep = "." };

    [Theory]

    // The point counts as a character, and so does the leading 0.
    [InlineData(0.333333333, 7, "0.33333")]
    [InlineData(1234.567, 8, "1234.567")]
    [InlineData(1234.567, 7, "1234.57")]
    [InlineData(1234.567, 6, "1234.6")]
    [InlineData(1234.567, 5, "1235")]
    [InlineData(1234.567, 4, "1235")]

    // A minus is not one of the characters.
    [InlineData(-1234.567, 6, "-1234.6")]

    // The mantissa keeps one digit at least; where the scientific form does not fit either, a number is a hash.
    [InlineData(123456.0, 6, "123456")]
    [InlineData(123456.0, 5, "1E+05")]
    [InlineData(123456.0, 4, null)]
    [InlineData(1234567890123.0, 7, "1.2E+12")]

    // A value below 1 is the 0 it rounds to instead, with its sign.
    [InlineData(0.04, 2, "0")]
    [InlineData(-0.04, 2, "-0")]
    [InlineData(0.00001, 7, "0.00001")]
    [InlineData(0.00001, 6, "1E-05")]
    [InlineData(0.00001, 4, "0")]

    // Where the decimals end before the first digit of the number, it is written with an exponent.
    [InlineData(0.00051, 6, "0.0005")]
    [InlineData(0.00051, 5, "5E-04")]
    [InlineData(0.00099, 5, "1E-03")]
    [InlineData(0.0015, 5, "0.002")]
    [InlineData(0.00051, 4, "0")]

    // A column that holds no character prints a value of one character all the same, but not every value.
    [InlineData(0.0, 0, "0")]
    [InlineData(0.1, 0, "0")]
    [InlineData(1.5, 0, "2")]
    [InlineData(12.0, 0, null)]
    [InlineData(-1.0, 0, null)]
    [InlineData(0.00001, 0, null)]
    public void A_narrower_column_spends_fewer_characters(double value, int characters, string? expected) =>
        GeneralString.Within(value, CultureSpec.EnUs, characters).ShouldBe(expected);

    [Fact]
    public void A_column_wide_enough_gives_the_string_Format_gives()
    {
        var engine = new NumberFormatEngine();
        CompiledFormat general = engine.Compile("General", CultureSpec.EnUs, date1904: false, IndexedPalette.Default.LegacyValues);

        foreach (double value in NumFixtures.General11CharValues)
        {
            string full = string.Concat(engine.Format(CellValue.ForNumber(value), general).Segments
                .OfType<OutText>().Select(static segment => segment.Text));

            GeneralString.Within(value, CultureSpec.EnUs, 11).ShouldBe(full);
            GeneralString.Within(value, CultureSpec.EnUs, int.MaxValue).ShouldBe(full);
        }
    }

    [Fact]
    public void What_comes_back_fits_the_column_it_was_asked_for()
    {
        foreach (double value in (double[])[.. NumFixtures.General11CharValues, double.MaxValue, double.Epsilon, 99999.96, 0.99996])
        {
            foreach (double signed in (double[])[value, -value])
            {
                for (int characters = 1; characters <= 11; characters++)
                {
                    string? shown = GeneralString.Within(signed, CultureSpec.EnUs, characters);

                    (shown?.TrimStart('-').Length ?? 0).ShouldBeLessThanOrEqualTo(
                        characters, string.Create(CultureInfo.InvariantCulture, $"{signed} in {characters}: {shown}"));
                }
            }
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_point_is_the_given_cultures_and_never_the_hosts(string host)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(host);

            GeneralString.Within(-1234.567, CultureSpec.EnUs, 6).ShouldBe("-1234.6");
            GeneralString.Within(-1234.567, Comma, 6).ShouldBe("-1234,6");
            GeneralString.Within(1234567890123.0, Comma, 7).ShouldBe("1,2E+12");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_count_below_zero_is_a_column_that_holds_nothing()
    {
        GeneralString.Within(1.5, CultureSpec.EnUs, -3).ShouldBe("2");
        GeneralString.Within(12.0, CultureSpec.EnUs, int.MinValue).ShouldBeNull();
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_value_that_is_no_number_is_refused(double value) =>
        Should.Throw<ArgumentOutOfRangeException>(() => GeneralString.Within(value, CultureSpec.EnUs, 5));

    [Fact]
    public void A_missing_culture_is_refused() =>
        Should.Throw<ArgumentNullException>(() => GeneralString.Within(1.0, null!, 5)).ParamName.ShouldBe("culture");
}
