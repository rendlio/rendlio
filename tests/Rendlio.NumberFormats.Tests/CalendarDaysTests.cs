using System.Security.Cryptography;
using System.Text;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>FS-02 §10.7's calendars, day by day.</summary>
public sealed class CalendarDaysTests
{
    private const int FirstOfSome = 110_000;
    private const int Step = 97;
    private const int LastDay = 2_958_405;

    // The day no calendar but ours has.
    private const int NoDay = 60;

    /// <summary>
    /// The dates of each day from 0 to 109,999 and of every 97th from there to the end of the year 9999, one in a
    /// line, as the SHA-256 of what Excel 16.0.20625 gave for <c>TEXT(day, code)</c> on 2026-12-30: 139,365 dates in
    /// each calendar, which no row of the stored strings could hold.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="excel">The SHA-256 of Excel's lines, joined with a line feed, in UTF-8.</param>
    [Theory]
    [InlineData("[$-60409]yyyy/m/d", "0541BDE9BA5AF974AA34EF4C162B664313BD4A954CACAB05546D5CE71B44F571")]
    [InlineData("B2yyyy/m/d", "0541BDE9BA5AF974AA34EF4C162B664313BD4A954CACAB05546D5CE71B44F571")]
    [InlineData("[$-170409]yyyy/m/d", "3CF7A08338642B67B2DA08202265A66478BD0188433778ED0FC084CB7D305C3A")]
    [InlineData("[$-411]ge/m/d", "7F7FFF0DBF09039DEC6C1AD0FA0B0E8310BF401A9B385D4F18295391E43D8F3A")]
    public void Each_day_has_the_date_Excel_gives_it(string code, string excel)
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            code,
            CultureSpec.EnUs,
            date1904: false,
            IndexedPalette.Default.LegacyValues);

        IEnumerable<string> dates = Enumerable.Range(0, LastDay + 1)
            .Where(static day => (day < FirstOfSome || (day - FirstOfSome) % Step == 0) && day != NoDay)
            .Select(day => string.Concat(
                engine.Format(CellValue.ForNumber(day), compiled).Segments.OfType<OutText>().Select(static run => run.Text)));

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', dates)))).ShouldBe(excel);
    }
}
