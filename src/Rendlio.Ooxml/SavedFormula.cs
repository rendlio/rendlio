using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>What the text of a formula says about the value that was saved with it (FS-11 §2.4).</summary>
[Flags]
internal enum SavedFormulaTraits
{
    /// <summary>Nothing to say: the value changes with the cells of the workbook alone.</summary>
    None = 0,

    /// <summary>The formula calls one of <see cref="SavedFormula.Functions"/>.</summary>
    DependsOnMore = 1,

    /// <summary>The formula refers to another workbook.</summary>
    AnotherWorkbook = 2,
}

/// <summary>
/// FS-11 §2.4: reads a formula's text for the two things its saved value depends on beyond the cells of the
/// workbook, and says so at the cell. Nothing is calculated, and no grammar is asked: one walk over the characters.
/// </summary>
internal static class SavedFormula
{
    /// <summary>The detail of a cell whose formula calls one of <see cref="Functions"/>.</summary>
    internal const string DependsOnMoreDetail =
        "The cell's formula calls a function whose value depends on the moment or on something that no reference "
        + "names, such as TODAY, RAND or INDIRECT. The page shows the value saved in the file. Excel may calculate it "
        + "again when it opens the workbook.";

    /// <summary>The detail of a cell whose formula refers to another workbook.</summary>
    internal const string AnotherWorkbookDetail =
        "The cell's formula refers to another workbook, which is never opened. The page shows the value saved in the "
        + "file.";

    /// <summary>
    /// The functions of FS-11 §3.4, which no recalculation will ever evaluate, and the two that read the clock.
    /// Held to the published profile by a test, because this assembly does not know the profile.
    /// </summary>
    internal static readonly string[] Functions =
    [
        "TODAY", "NOW", "RAND", "RANDBETWEEN", "RANDARRAY", "INDIRECT", "OFFSET", "CELL", "INFO", "RTD",
        "WEBSERVICE", "GETPIVOTDATA", "CUBEVALUE", "CUBEMEMBER", "CUBEMEMBERPROPERTY", "CUBERANKEDMEMBER", "CUBESET",
        "CUBESETCOUNT", "CUBEKPIMEMBER",
    ];

    /// <summary>Reads a formula as the file has it, without the equals sign.</summary>
    /// <param name="formula">The text of the <c>f</c> element.</param>
    /// <returns>What the saved value depends on.</returns>
    internal static SavedFormulaTraits Read(string formula)
    {
        SavedFormulaTraits found = SavedFormulaTraits.None;
        int brackets = 0;
        for (int at = 0; at < formula.Length; at++)
        {
            switch (formula[at])
            {
                // A text. A doubled mark ends it and begins the next one, which comes to the same.
                case '"' when brackets == 0:
                    at = Closing(formula, at);
                    break;

                // The name of a sheet, with that of its workbook in front: '[1]My sheet'!A1.
                case '\'' when brackets == 0:
                    found |= NamesAWorkbook(formula, at + 1);
                    at = Closing(formula, at);
                    break;

                // In the name of a column an apostrophe takes its meaning from the character behind it.
                case '\'':
                    at++;
                    break;

                // [1]Sheet1!A1 is another workbook, Table1[1] the column of a table.
                case '[':
                    if (brackets == 0 && (at == 0 || !BelongsToAName(formula[at - 1])))
                    {
                        found |= NamesAWorkbook(formula, at);
                    }

                    brackets++;
                    break;

                case ']' when brackets > 0:
                    brackets--;
                    break;

                case '(' when brackets == 0 && IsListed(formula.AsSpan(0, at)):
                    found |= SavedFormulaTraits.DependsOnMore;
                    break;
            }
        }

        return found;
    }

    /// <summary>Says at a cell what its saved value depends on.</summary>
    /// <param name="found">What <see cref="Read"/> found.</param>
    /// <param name="cell">The cell.</param>
    /// <param name="report">The run accumulator.</param>
    internal static void Report(SavedFormulaTraits found, ReportLocation cell, ReportBuilder report)
    {
        if (found.HasFlag(SavedFormulaTraits.DependsOnMore))
        {
            report.Add(Features.F_REC_Volatile, FeatureStatus.Skipped, cell, DependsOnMoreDetail);
        }

        if (found.HasFlag(SavedFormulaTraits.AnotherWorkbook))
        {
            report.Add(Features.F_REC_ExternalRef, FeatureStatus.Skipped, cell, AnotherWorkbookDetail);
        }
    }

    private static int Closing(string formula, int opening)
    {
        int at = formula.IndexOf(formula[opening], opening + 1);
        return at < 0 ? formula.Length : at;
    }

    // [1] is the first link of the workbook. [0] is the workbook itself, in front of a name of its own.
    private static SavedFormulaTraits NamesAWorkbook(string formula, int at)
    {
        if (at >= formula.Length || formula[at] != '[')
        {
            return SavedFormulaTraits.None;
        }

        bool counts = false;
        for (int digit = at + 1; digit < formula.Length; digit++)
        {
            if (formula[digit] == ']')
            {
                return counts ? SavedFormulaTraits.AnotherWorkbook : SavedFormulaTraits.None;
            }

            if (!char.IsAsciiDigit(formula[digit]))
            {
                break;
            }

            counts |= formula[digit] != '0';
        }

        return SavedFormulaTraits.None;
    }

    private static bool IsListed(ReadOnlySpan<char> before)
    {
        foreach (string function in Functions)
        {
            if (before.EndsWith(function, StringComparison.OrdinalIgnoreCase))
            {
                // Excel marks a function that is younger than the file format. MYRAND( and X.RAND( are other ones.
                ReadOnlySpan<char> rest = before[..^function.Length];
                if (rest.IsEmpty
                    || !BelongsToAName(rest[^1])
                    || rest.EndsWith("_xlfn.", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool BelongsToAName(char character) =>
        character is '_' or '.' or '\\' || char.IsLetterOrDigit(character);
}
