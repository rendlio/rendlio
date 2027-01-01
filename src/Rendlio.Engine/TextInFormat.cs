using System.Text;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Recalc;
using FormatValue = Rendlio.NumberFormats.CellValue;

namespace Rendlio.Engine;

/// <summary>
/// The worksheet function <c>TEXT</c>: what a value looks like in a number format, as a text (FS-11 §3.4).
/// </summary>
/// <remarks>
/// It is the writing of the cells (FS-02) without a cell around it. A space stands for the width of a
/// character that <c>_x</c> leaves out, and nothing for what <c>*x</c> would fill.
/// </remarks>
internal sealed class TextInFormat
{
    /// <summary>A text has no colour, whatever the format names.</summary>
    private static readonly uint[] Palette = new uint[NumberFormatLimits.LegacyPaletteSize];

    private readonly NumberFormatEngine _engine = new();
    private readonly bool _date1904;

    /// <summary>For the formulas of one workbook.</summary>
    /// <param name="workbook">The workbook, for its date system.</param>
    internal TextInFormat(WorkbookModel workbook)
    {
        _date1904 = workbook.DateSystem == DateSystem.Date1904;
    }

    /// <summary>The result of <c>TEXT</c>, as <see cref="TextFunction"/> wants it.</summary>
    /// <param name="value">A number, or a text that is none.</param>
    /// <param name="format">The format.</param>
    /// <returns>The text or the error, or <see langword="null"/> where Excel's result is not known.</returns>
    internal EngineValue? Write(EngineValue value, string format)
    {
        if (format.Length == 0)
        {
            // Of a number nothing but the sign.
            return EngineValue.OfText(value.Text ?? (value.Number < 0 ? "-" : string.Empty));
        }

        CompiledFormat compiled = _engine.Compile(format, CultureSpec.EnUs, _date1904, Palette);
        if (compiled.Diagnostics.Count > 0 || HasTimeWithoutOne(format) || compiled.Sections.Any(IsBrokenFraction))
        {
            return null;
        }

        FormatResult result = _engine.Format(
            value.Kind == EngineValueKind.Text ? FormatValue.ForText(value.Text!) : FormatValue.ForNumber(value.Number),
            compiled);
        bool isNoDay = result.Diagnostics.Any(static one =>
            one.Kind is DiagnosticKind.NegativeDateUnder1900 or DiagnosticKind.DateSerialOutOfRange);
        if (isNoDay || result is { Diagnostics.Count: 0, Segments: [OutFill { Ch: '#' }] })
        {
            // A cell is full of # then.
            return EngineValue.OfError(CellError.Value);
        }

        if (result.Diagnostics.Count > 0)
        {
            return null;
        }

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

        return EngineValue.OfText(text.ToString());
    }

    /// <summary>
    /// Whether a fraction has anything but blanks between its digits. What it leaves out then is not known.
    /// </summary>
    private static bool IsBrokenFraction(FormatSection section)
    {
        if (section.Kind != SectionKind.Fraction)
        {
            return false;
        }

        int first = Array.FindIndex(section.Tokens, static token => token is DigitToken);
        int last = Array.FindLastIndex(section.Tokens, static token => token is DigitToken);
        return section.Tokens.Take(last).Skip(first).Any(static token =>
            token is not (DigitToken or FractionSlashToken or LiteralToken { Text: " " }));
    }

    /// <summary>
    /// Whether a section has the colon of a time and nothing of a time: <c>00:00</c>, which cells take and
    /// <c>TEXT</c> does not.
    /// </summary>
    private static bool HasTimeWithoutOne(string format)
    {
        bool hasColon = false;
        bool hasTime = false;
        for (int i = 0; i < format.Length; i++)
        {
            char c = format[i];
            switch (c)
            {
                case '"':
                    int end = format.IndexOf('"', i + 1);
                    i = end < 0 ? format.Length : end;
                    break;

                case '\\' or '_' or '*':
                    i++;
                    break;

                case ';' when hasColon && !hasTime:
                    return true;

                case ';':
                    (hasColon, hasTime) = (false, false);
                    break;

                case ':':
                    hasColon = true;
                    break;

                default:
                    hasTime |= "dmyhsDMYHS".Contains(c, StringComparison.Ordinal);
                    break;
            }
        }

        return hasColon && !hasTime;
    }
}
