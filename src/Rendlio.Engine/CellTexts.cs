using System.Text;
using Rendlio.Model;
using Rendlio.NumberFormats;
using FormatValue = Rendlio.NumberFormats.CellValue;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Engine;

/// <summary>
/// What the cells of a workbook show, as texts without a cell around them (FS-02): what Excel writes into a
/// chart that names itself after one, and into a shape that is linked to one.
/// </summary>
/// <param name="workbook">The workbook, for its date system.</param>
/// <param name="styles">Its styles, for the formats.</param>
/// <param name="regional">The run's regional settings, for the formats that take their form from them.</param>
/// <param name="culture">What the run writes numbers and dates in.</param>
internal sealed class CellTexts(WorkbookModel workbook, StyleTable styles, RegionalComposition? regional, CultureSpec culture)
{
    /// <summary>What stands for a day that is none. A cell is full of them, however wide it is.</summary>
    private const string NoDay = "#######";

    private readonly NumberFormatEngine _engine = new();

    /// <summary>The number format of a cell.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The code.</returns>
    internal string FormatOf(Cell cell) => FormatOf(cell.XfIndex ?? StyleTable.DefaultStyleIndex);

    /// <summary>The number format of a cell format, and General for one that is not there.</summary>
    /// <param name="style">Its index.</param>
    /// <returns>The code.</returns>
    internal string FormatOf(int style)
    {
        int id = style >= 0 && style < styles.CellFormats.Count ? styles.CellFormats[style].NumberFormatId : 0;
        return BuiltInFormatCodes.Resolve(styles.NumberFormats, id, regional).Code;
    }

    /// <summary>Whether a format writes a day, a month or a year in one of its sections, which makes a number a date for Excel.</summary>
    /// <param name="format">The code.</param>
    internal bool WritesDays(string format) =>
        Compiled(format).Sections.Any(static section => section.Tokens.Any(static token =>
            token is DateToken
            {
                Field: not (DateField.Hour or DateField.Minute or DateField.Second or DateField.SubSecond
                or DateField.AmPm or DateField.ApShort
                or DateField.ElapsedHour or DateField.ElapsedMinute or DateField.ElapsedSecond)
            }));

    /// <summary>What a cell shows where it is as wide as it needs to be.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="noDay">What stands for a day that is none.</param>
    /// <returns>The text, empty for a cell that shows nothing.</returns>
    internal string Of(Cell cell, string noDay = NoDay) => Of(cell.Value, FormatOf(cell), noDay);

    /// <summary>
    /// What a cell shows in a shape that is linked to it: a number in the cell's format, and a text, a truth value and an
    /// error as they are, whatever the format makes of texts (2027-01-02, some 120 shapes).
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <param name="noDay">What stands for a day that is none.</param>
    /// <returns>The text, empty for a cell that shows nothing.</returns>
    internal string InAShape(Cell cell, string noDay) =>
        Of(cell.Value, cell.Value is ModelValue.Number ? FormatOf(cell) : BuiltInFormatCodes.General, noDay);

    private string Of(ModelValue value, string format, string noDay)
    {
        // An error, which a cell shows whatever its format says, goes through the part for texts here (2027-01-02).
        FormatResult result = _engine.Format(
            value is ModelValue.Error ? FormatValue.ForText(Joined(_engine.Format(Compose(value), Compiled(format)))) : Compose(value),
            Compiled(format));
        bool isNoDay = result.Segments is [OutFill { Ch: '#' }] || result.Diagnostics.Any(static one =>
            one.Kind is DiagnosticKind.NegativeDateUnder1900 or DiagnosticKind.DateSerialOutOfRange);
        return isNoDay ? noDay : Joined(result);
    }

    /// <summary>
    /// A written value as one text. A space stands for the width of a character that <c>_x</c> leaves out, and
    /// nothing for what <c>*x</c> would fill.
    /// </summary>
    /// <param name="result">What the engine wrote.</param>
    /// <returns>The text.</returns>
    internal static string Joined(FormatResult result)
    {
        var text = new StringBuilder();
        foreach (OutSegment segment in result.Segments)
        {
            text.Append(segment switch
            {
                OutText run => run.Text,
                OutSkip => " ",
                _ => string.Empty,
            });
        }

        return text.ToString();
    }

    private CompiledFormat Compiled(string format) =>
        _engine.Compile(format, culture, workbook.DateSystem == DateSystem.Date1904, styles.Palette.LegacyValues);

    private static FormatValue Compose(ModelValue value) => value switch
    {
        ModelValue.Number number => FormatValue.ForNumber(number.Value),
        ModelValue.Text text => FormatValue.ForText(string.Concat(text.Value.Runs.Select(static run => run.Text))),
        ModelValue.Boolean truth => FormatValue.ForBoolean(truth.Value),
        ModelValue.Error error => FormatValue.ForError((ExcelError)(int)error.Value, error.Literal),
        _ => FormatValue.Blank,
    };
}
