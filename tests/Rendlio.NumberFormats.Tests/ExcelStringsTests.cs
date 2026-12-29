using System.Globalization;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The engine against Excel, cell by cell: <c>spec/excel-strings/number-formats.tsv</c> holds what
/// Excel printed for the whole list of number formats, and this asks the engine for the same.
/// </summary>
/// <remarks>
/// A cell that reads differently must say so in the report. <see cref="Known"/> is the whole list of
/// the ones that do not, and what stands in the file is never edited: it is written again by
/// <c>tools/oracle-probe/fs02_number_formats.py</c>.
/// </remarks>
public sealed class ExcelStringsTests
{
    private const string Cells = "spec/excel-strings/number-formats.tsv";

    /// <summary>The columns of the sitting, in characters: a longer number was a cell full of <c>#</c> there.</summary>
    private const int ColumnWidth = 150;

    /// <summary>The two lines that say what the file is. A code may itself start with a <c>#</c>.</summary>
    private const int HeaderLines = 2;

    /// <summary>
    /// The cells that differ and are not reported, code and value. Most are times that end on exactly half
    /// of the last unit shown, where Excel's floating-point error decides which way it rounds.
    /// </summary>
    private static readonly string[] Known =
    [
        // Excel looks at the rounded value again: a small negative prints as zero, and zero belongs
        // to another section than the one its condition chose.
        "\"A\"0.0;[>=0]\"B\"0.0;\"C\"0.0 on -0.004",
        "[>=5]\"A\"0;[>=0]\"B\"0;\"C\"0 on -0.04",
        "[>=5]\"A\"0;[>=0]\"B\"0;\"C\"0 on -0.4",

        // A zero that stands in for a missing fraction keeps its ASCII digit.
        "[$-2000000]# ?/? on 0",

        // Serbian without a script: Excel takes its newer Latin names, `jan` for `jan.`.
        "[$-sr-RS]mmm on 0",

        // Half of the last unit.
        "[h] on 44927.04166087963",
        "[h]:mm on 44927.04166087963",
        "[h]:mm:ss on 2.8935185185185186e-05",
        "[h]:mm:ss on 44927.00001736111",
        "[h]:mm:ss on 44927.04166087963",
        "[m] on 0.0006886574074074074",
        "[m] on 44927.000688657405",
        "[m] on 44927.04166087963",
        "[mm]:ss on 0.0006886574074074074",
        "[mm]:ss on 2.8935185185185186e-05",
        "[mm]:ss on 44927.00001736111",
        "[mm]:ss on 44927.000688657405",
        "[mm]:ss on 44927.04166087963",
        "[s] on 0.0006886574074074074",
        "[s] on 44927.000005787035",
        "[s] on 44927.00001736111",
        "[s] on 44927.000688657405",
        "[s] on 44927.04166087963",
        "h:mm:ss on 2.8935185185185186e-05",
        "h:mm:ss on 44927.00001736111",
        "h:mm:ss.00 on 44927.99999994213",
        "h:mm:ss.000 on 1.736111111111111e-08",
        "mm:ss on 2.8935185185185186e-05",
        "mm:ss on 44927.00001736111",
        "s on 2.8935185185185186e-05",
        "s on 44927.00001736111",
    ];

    [Fact]
    public void The_engine_prints_what_Excel_prints_or_reports_the_difference()
    {
        var engine = new NumberFormatEngine();
        IReadOnlyList<uint> palette = IndexedPalette.Default.LegacyValues;
        HashSet<string> known = [.. Known];
        var silent = new List<string>();
        var reported = new HashSet<string>(StringComparer.Ordinal);
        int cells = 0;
        foreach (string line in RepoPaths.Lines(Cells).Skip(HeaderLines))
        {
            if (line.Length == 0)
            {
                continue;
            }

            string[] parts = line.Split('\t');
            string code = parts[0];
            CompiledFormat format = engine.Compile(
                Implicit(code) is int id ? BuiltInFormatCodes.Resolve(null, id).Code : code,
                CultureSpec.EnUs,
                date1904: parts[1] == "1904",
                palette);
            for (int index = 2; index < parts.Length; index += 2)
            {
                cells++;
                FormatResult result = engine.Format(Value(parts[index]), format);
                string printed = Displayed.Text(result.Segments);
                if (printed == parts[index + 1]
                    || (parts[index + 1] == "#" && result.NumericHashEligible && printed.Length > ColumnWidth))
                {
                    continue;
                }

                if (format.Diagnostics.Count + result.Diagnostics.Count > 0)
                {
                    reported.Add(code);
                }
                else if (!known.Remove(code + " on " + parts[index]))
                {
                    silent.Add($"{code} ({parts[1]}) on {parts[index]}: Excel '{parts[index + 1]}', engine '{printed}'");
                }
            }
        }

        silent.ShouldBeEmpty();
        known.ShouldBeEmpty("these cells read as in Excel now, or are no longer in the file");
        cells.ShouldBeGreaterThan(10_000);

        // Era names, CJK numerals, other calendars, and codes whose Excel rendering makes no sense
        // (`d [h]`). A rule that started to reject ordinary codes would report them too, and show here.
        reported.Count.ShouldBeLessThanOrEqualTo(MostReportedCodes);
    }

    /// <summary>How many codes print something else than Excel and say so.</summary>
    private const int MostReportedCodes = 135;

    /// <summary>A built-in id the workbook names without a code, spelled <c>#14</c> in the file.</summary>
    private static int? Implicit(string code) =>
        code.Length > 1 && code[0] == '#' && code.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0
            ? int.Parse(code.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture)
            : null;

    private static CellValue Value(string cell) => cell.Split(':', 2) switch
    {
        ["s", string text] => CellValue.ForText(text),
        ["b", string flag] => CellValue.ForBoolean(flag == "1"),
        ["e", string error] => CellValue.ForError(ExcelError.Unknown, error),
        _ => CellValue.ForNumber(double.Parse(cell, CultureInfo.InvariantCulture)),
    };
}
