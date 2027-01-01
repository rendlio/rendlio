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

    /// <summary>The number format of a cell, and General for one that is not there.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The code.</returns>
    internal string FormatOf(Cell? cell)
    {
        int id = cell?.XfIndex is { } index && index >= 0 && index < styles.CellFormats.Count
            ? styles.CellFormats[index].NumberFormatId
            : 0;
        return BuiltInFormatCodes.Resolve(styles.NumberFormats, id, regional).Code;
    }

    /// <summary>What a cell shows where it is as wide as it needs to be.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="noDay">What stands for a day that is none.</param>
    /// <returns>The text, empty for a cell that shows nothing.</returns>
    internal string Of(Cell cell, string noDay = NoDay)
    {
        CompiledFormat format = _engine.Compile(
            FormatOf(cell), culture, workbook.DateSystem == DateSystem.Date1904, styles.Palette.LegacyValues);
        FormatResult result = _engine.Format(Compose(cell.Value), format);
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

    private static FormatValue Compose(ModelValue value) => value switch
    {
        ModelValue.Number number => FormatValue.ForNumber(number.Value),
        ModelValue.Text text => FormatValue.ForText(string.Concat(text.Value.Runs.Select(static run => run.Text))),
        ModelValue.Boolean truth => FormatValue.ForBoolean(truth.Value),
        ModelValue.Error error => FormatValue.ForError((ExcelError)(int)error.Value, error.Literal),
        _ => FormatValue.Blank,
    };
}
