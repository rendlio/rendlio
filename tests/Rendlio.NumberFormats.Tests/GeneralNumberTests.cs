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
    [InlineData("[Red]General", -7, 0, null)]
    [InlineData("[Red]General", -0.04, 0, "0")]
    [InlineData("@", -7, 0, "0")]
    [InlineData("[>100]\"many\"", -7, 0, null)]

    // Where the condition of the code refuses the zero, too.
    [InlineData("[<0]General", -0.04, 2, "#")]

    // What a section of the negative ones writes beside its number is wider than the column.
    [InlineData("General;\"below \"General", -7, -1, "0")]
    [InlineData("General;\"below \"General", -7, 0, "below 7")]
    [InlineData("\"below \"General", 1234, -1, null)]
    public void A_shortened_number_is_printed_by_its_code(string code, double value, int characters, string? expected)
    {
        IReadOnlyList<OutSegment>? shown = Of(code, value).ShouldNotBeNull().Within(characters);

        (shown is null ? null : Displayed.Text(shown)).ShouldBe(expected);
    }

    private static GeneralNumber? Of(string code, double value) => Engine.Format(
        CellValue.ForNumber(value),
        Engine.Compile(code, CultureSpec.EnUs, date1904: false, IndexedPalette.Default.LegacyValues)).General;
}
