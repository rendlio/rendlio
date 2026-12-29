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

    /// <summary>The two lines that say what the file is. A code may itself start with a <c>#</c>.</summary>
    private const int HeaderLines = 2;

    /// <summary>
    /// The cells that differ and are not reported. Most are times that end on exactly half of the last
    /// unit shown, where Excel's floating-point error decides which way it rounds.
    /// </summary>
    private static readonly string[] Known =
    [
        // Excel looks at the rounded value again: a small negative prints as zero, and zero belongs
        // to another section than the one its condition chose.
        "[>=5]\"A\"0;[>=0]\"B\"0;\"C\"0",
        "\"A\"0.0;[>=0]\"B\"0.0;\"C\"0.0",

        // A zero that stands in for a missing fraction keeps its ASCII digit.
        "[$-2000000]# ?/?",

        // Serbian without a script: Excel takes its newer Latin names, `jan` for `jan.`.
        "[$-sr-RS]mmm",

        "h:mm:ss", "s", "[h]:mm:ss", "[h]:mm", "[h]", "[m]", "[s]", "[mm]:ss", "h:mm:ss.00", "h:mm:ss.000", "mm:ss",
    ];

    [Fact]
    public void The_engine_prints_what_Excel_prints_or_reports_the_difference()
    {
        var engine = new NumberFormatEngine();
        IReadOnlyList<uint> palette = IndexedPalette.Default.LegacyValues;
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
                if (printed == parts[index + 1])
                {
                    continue;
                }

                if (format.Diagnostics.Count + result.Diagnostics.Count > 0)
                {
                    reported.Add(code);
                }
                else if (!Known.Contains(code, StringComparer.Ordinal))
                {
                    silent.Add($"{code} ({parts[1]}) on {parts[index]}: Excel '{parts[index + 1]}', engine '{printed}'");
                }
            }
        }

        silent.ShouldBeEmpty();
        cells.ShouldBeGreaterThan(10_000);

        // Era names, CJK numerals, other calendars, and codes whose Excel rendering makes no sense
        // (`d [h]`). A rule that started to reject ordinary codes would report them too, and show here.
        reported.Count.ShouldBeLessThanOrEqualTo(MostReportedCodes);
    }

    /// <summary>How many codes print something else than Excel and say so.</summary>
    private const int MostReportedCodes = 130;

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
