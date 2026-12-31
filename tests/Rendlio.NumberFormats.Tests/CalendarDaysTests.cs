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

    /// <summary>
    /// The first days of a strict workbook (§10.1 rule 8) in the other calendars, as Excel 16.0.20625 showed them on
    /// 2026-12-31 in one it had saved itself. Each calendar counts them straight on, and the two Muslim ones have no
    /// date for the two days before 1 January 1900.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <param name="excel0">What serial 0 shows. A null is a row of <c>#</c>.</param>
    /// <param name="excel1">What serial 1 shows.</param>
    /// <param name="excel2">What serial 2 shows, 1 January 1900.</param>
    /// <param name="excel59">What serial 59 shows.</param>
    /// <param name="excel60">What serial 60 shows, 28 February 1900.</param>
    /// <param name="excel61">What serial 61 shows, from which on both forms are the same.</param>
    [Theory]
    [InlineData("[$-60409]yyyy/m/d", null, null, "1317/8/29", "1317/10/27", "1317/10/28", "1317/10/29")]
    [InlineData("[$-170409]yyyy/m/d ddd", null, null, "1317/8/29 AlEthnien", "1317/10/27 AthThulatha", "1317/10/28 AlArbia'a", "1317/10/29 AlKhamis")]
    [InlineData("B2yyyy/m/d", null, null, "1317/8/29", "1317/10/27", "1317/10/28", "1317/10/29")]
    [InlineData("B2dddd", null, null, "الإثنين", "الثلاثاء", "الأربعاء", "الخميس")]
    [InlineData("[$-411]ge-m-d", "M32-12-30", "M32-12-31", "M33-1-1", "M33-2-27", "M33-2-28", "M33-3-1")]
    [InlineData("[$-404]e/m/d", "1899/12/30", "1899/12/31", "1900/1/1", "1900/2/27", "1900/2/28", "1900/3/1")]
    [InlineData("d/m/bbbb", "30/12/2442", "31/12/2442", "1/1/2443", "27/2/2443", "28/2/2443", "1/3/2443")]
    public void A_strict_workbook_counts_its_first_days_straight_on_in_each_calendar(
        string code,
        string? excel0,
        string? excel1,
        string? excel2,
        string? excel59,
        string? excel60,
        string? excel61)
    {
        var engine = new NumberFormatEngine();
        CompiledFormat strict = engine.Compile(
            code,
            CultureSpec.EnUs,
            date1904: false,
            IndexedPalette.Default.LegacyValues,
            strictDates: true);

        foreach ((int day, string? excel) in new[]
            { (0, excel0), (1, excel1), (2, excel2), (59, excel59), (60, excel60), (61, excel61) })
        {
            FormatResult result = engine.Format(CellValue.ForNumber(day), strict);
            result.Segments.ShouldBe(excel is null ? [new OutFill('#')] : [new OutText(excel)], FormattableString.Invariant($"serial {day}"));
            result.Diagnostics.Select(static diagnostic => diagnostic.Code)
                .ShouldBe(excel is null ? [NumberFormatWarnings.DateSerialOutOfRange] : [], FormattableString.Invariant($"serial {day}"));
        }
    }
}
