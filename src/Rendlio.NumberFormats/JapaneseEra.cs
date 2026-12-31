namespace Rendlio.NumberFormats;

/// <summary>An era of Japan as Excel names and counts it (FS-02 §10.7).</summary>
/// <param name="Name">The name <c>ggg</c> prints. Its first sign is <c>gg</c>.</param>
/// <param name="Letter">The letter <c>g</c> prints.</param>
/// <param name="FirstYear">The year the era began in.</param>
/// <param name="FirstMonth">The month it began in.</param>
/// <param name="FirstDay">The day it began on.</param>
internal sealed record JapaneseEra(string Name, char Letter, int FirstYear, int FirstMonth, int FirstDay)
{
    /// <summary>What <c>x-gannen</c> prints for the first year of an era.</summary>
    internal const string FirstYearSign = "元";

    // Meiji began in 1868, and the first date Excel has lies in its thirty-third year.
    private static readonly JapaneseEra[] LatestFirst =
    [
        new("令和", 'R', 2019, 5, 1),
        new("平成", 'H', 1989, 1, 8),
        new("昭和", 'S', 1926, 12, 25),
        new("大正", 'T', 1912, 7, 30),
        new("明治", 'M', 1868, 1, 1),
    ];

    /// <summary>The era of a date.</summary>
    /// <param name="date">The date, in our calendar.</param>
    /// <returns>The era.</returns>
    internal static JapaneseEra Of(DateParts date) => Array.Find(
        LatestFirst,
        era => (date.Year, date.Month, date.Day).CompareTo((era.FirstYear, era.FirstMonth, era.FirstDay)) >= 0)
        ?? LatestFirst[^1];

    /// <summary>The year of the era a date lies in, from 1 on.</summary>
    /// <param name="date">The date, in our calendar.</param>
    /// <returns>The year.</returns>
    internal int YearOf(DateParts date) => date.Year - FirstYear + 1;

    /// <summary>What a run of <c>g</c> prints.</summary>
    /// <param name="length">The length of the run.</param>
    /// <returns>The letter, the first sign or the name.</returns>
    internal string Written(int length) => length switch
    {
        1 => Letter.ToString(),
        2 => Name[..1],
        _ => Name,
    };
}
