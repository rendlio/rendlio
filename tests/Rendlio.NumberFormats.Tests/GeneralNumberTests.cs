using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §11 in a narrow column for a code that says more than <c>General</c>: which results carry a number that is
/// shortened, and what it becomes. What Excel prints at sixteen widths is held against the page in
/// <c>Rendlio.Layout.Tests</c>.
/// </summary>
public sealed class GeneralNumberTests
{
    private static readonly NumberFormatEngine Engine = new();

    [Theory]
    [InlineData("General", true)]
    [InlineData("GENERAL", true)]
    [InlineData("", true)]
    [InlineData("[Red]General", false)]
    [InlineData("General\" kg\"", false)]
    [InlineData("General;General", false)]
    [InlineData("@", false)]
    public void A_number_shown_as_General_says_whether_the_code_is_nothing_else(string code, bool whole) =>
        Of(code, 1234.5).ShouldNotBeNull().IsWholeCode.ShouldBe(whole);

    [Theory]
    [InlineData("0.00")]
    [InlineData("0;\"none\"")]
    [InlineData("yyyy")]

    // All the digits of a number in another language's numerals are printed, or none (measured).
    [InlineData("[DBNum1]General")]
    public void A_number_shown_otherwise_is_never_shortened(string code) => Of(code, -1234.5).ShouldBeNull();

    [Theory]
    [InlineData("General", -7, "-")]
    [InlineData("General\" kg\"", -7, "- kg")]
    [InlineData("General_)", 7, " ")]
    [InlineData("General;(General)", -7, "()")]
    [InlineData("@", -7, "-")]
    public void What_stands_beside_the_digits_is_what_the_code_writes_and_the_minus(string code, double value, string beside) =>
        Displayed.Text(Of(code, value).ShouldNotBeNull().Beside).ShouldBe(beside);

    [Theory]
    [InlineData("General\" kg\"", 1234.5678, 6, "1234.6 kg")]
    [InlineData("General;[Red](General)", -1234.5678, 6, "(1234.6)")]
    [InlineData("General\" kg\"", 123456, 4, null)]

    // A negative number that is shortened to 0 is what the code prints for a zero; a positive one stays in its section, and
    // General itself keeps the minus.
    [InlineData("General", -0.04, 2, "-0")]
    [InlineData("[Red]General", -0.04, 2, "0")]
    [InlineData("General;\"below \"General;\"none\"", -0.04, 2, "none")]
    [InlineData("General;\"below \"General;\"none\"", 0.04, 2, "0")]

    // No room for a digit beside the minus.
    [InlineData("General", -7, 0, null)]
    [InlineData("General", -0.04, 0, null)]
    [InlineData("[Red]General", -7, 0, null)]
    [InlineData("[Red]General", -0.04, 0, "0")]
    [InlineData("@", -7, 0, null)]
    [InlineData("@", -4, 0, "0")]
    [InlineData("[>100]\"many\"", -7, 0, null)]

    // Where the condition of the code refuses the zero, too.
    [InlineData("[<0]General", -0.04, 2, "#")]

    // What a section of the negative ones writes beside its number is wider than the column.
    [InlineData("General;\"below \"General", -7, -1, "0")]
    [InlineData("General;\"below \"General", -7, 0, null)]
    [InlineData("\"below \"General", 1234, -1, null)]
    public void A_shortened_number_is_printed_by_its_code(string code, double value, int characters, string? expected)
    {
        IReadOnlyList<OutSegment>? shown = Of(code, value).ShouldNotBeNull().Within(characters);

        (shown is null ? null : Displayed.Text(shown)).ShouldBe(expected);
    }

    /// <summary>
    /// Where no digit has room, a negative number comes to 0 by its size: where it is less than half of the next above it of 1,
    /// 10, 100, 1,000 and 10,000, and always where a whole character is missing even for what stands beside it. A number of five
    /// digits, and one below 0.0001, never does: a page that printed 0 for 72,500 would be read as nought (measured).
    /// </summary>
    [Theory]
    [InlineData(-0.49, 0, true)]
    [InlineData(-0.5, 0, false)]
    [InlineData(-4.9, 0, true)]
    [InlineData(-5, 0, false)]
    [InlineData(-49.99, 0, true)]
    [InlineData(-50, 0, false)]
    [InlineData(-4999, 0, true)]
    [InlineData(-5000, 0, false)]
    [InlineData(-10000, 0, false)]
    [InlineData(-0.0001, 0, true)]
    [InlineData(-0.00009, 0, false)]
    [InlineData(-7, -1, true)]
    [InlineData(-9999, -1, true)]
    [InlineData(-10000, -1, false)]
    [InlineData(-72500.5, -3, false)]
    [InlineData(-0.0001, -1, true)]
    [InlineData(-0.00009, -1, false)]
    [InlineData(4, 0, false)]
    public void A_negative_number_without_room_for_a_digit_comes_to_0_by_its_size(double value, int characters, bool isZero)
    {
        foreach (string code in (string[])["General;\"below \"General", "[Red]General", "@"])
        {
            GeneralNumber number = Of(code, value).ShouldNotBeNull();

            number.IsZeroWithin(characters).ShouldBe(isZero, code);
            if (value < 0)
            {
                (number.Within(characters) is null).ShouldBe(!isZero, code);
            }
        }

        Of("General", value).ShouldNotBeNull().IsZeroWithin(characters).ShouldBeFalse();
    }

    [Theory]
    [InlineData("[Blue]General;[Red]-General", 0x0000_FFFFu)]
    [InlineData("General;[Red]-General", null)]
    [InlineData("General;[Red]-General;[Blue]General", 0x0000_FFFFu)]
    public void A_zero_has_the_colour_of_the_section_that_prints_it(string code, uint? colour) =>
        Of(code, -0.3).ShouldNotBeNull().ZeroColor.ShouldBe(colour);

    /// <summary>
    /// The sign and the point of a shortened number are those of its format, and never those of the computer it runs on. The
    /// plain code is the empty one and <c>General</c> alike.
    /// </summary>
    [Theory]
    [InlineData("General\" kg\"", "-1234.6 kg")]
    [InlineData("General;(General)", "(1234.6)")]
    [InlineData("", "-1234.6")]
    [InlineData("@", "-1234.6")]
    public void A_shortened_number_is_the_same_on_every_computer(string code, string shown)
    {
        string Shown() => Displayed.Text(Of(code, -1234.5678).ShouldNotBeNull().Within(6).ShouldNotBeNull());

        Shown().ShouldBe(shown);
        HostileCultures.InCommaDecimalCulture(Shown).ShouldBe(shown);
        HostileCultures.InTurkishCulture(Shown).ShouldBe(shown);
    }

    private static GeneralNumber? Of(string code, double value) => Engine.Format(
        CellValue.ForNumber(value),
        Engine.Compile(code, CultureSpec.EnUs, date1904: false, IndexedPalette.Default.LegacyValues)).General;
}
