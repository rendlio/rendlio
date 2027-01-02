namespace Rendlio.Sheets;

/// <summary>
/// The conversion did not finish and wrote no document. Two kinds have a type of their own:
/// <see cref="SheetsInvalidInputException"/> and <see cref="SheetsResourceLimitException"/>. Any other is a fault in the
/// library, and <see cref="Exception.InnerException"/> holds it; or, where
/// <see cref="SheetsRecalculation.Strict"/> was asked for, a workbook that cannot be calculated as Excel does it, or not
/// on this system, and <see cref="Report"/> says why.
/// </summary>
/// <remarks>
/// Content that cannot be drawn is no exception. The conversion finishes, and
/// <see cref="SheetsConversionResult.Report"/> says what is missing.
/// </remarks>
public class SheetsConversionException : Exception
{
    internal SheetsConversionException(string message, SheetsCompatibilityReport report, Exception? cause)
        : base(message, cause)
    {
        Report = report;
    }

    /// <summary>The report of the conversion, as far as it got.</summary>
    public SheetsCompatibilityReport Report { get; }
}

/// <summary>
/// The file is not a workbook that can be read, because it is damaged, protected with a password or of another
/// kind; or it has nothing to print; or it has not got what the options ask for, such as a sheet or a page.
/// </summary>
public sealed class SheetsInvalidInputException : SheetsConversionException
{
    internal SheetsInvalidInputException(string message, SheetsCompatibilityReport report, string? code, Exception? cause)
        : base(message, report, cause)
    {
        Code = code;
    }

    /// <summary>
    /// The code of the warning that says what is wrong with the file, such as <c>W1002</c> for one with a password or
    /// of the older kind <c>.xls</c>; or <see langword="null"/> when the file is fine, and has nothing to print or not
    /// what the options ask for.
    /// </summary>
    public string? Code { get; }
}

/// <summary>
/// The conversion reached a limit: its time, its memory, or a size that no ordinary workbook has.
/// </summary>
public sealed class SheetsResourceLimitException : SheetsConversionException
{
    internal SheetsResourceLimitException(string message, SheetsCompatibilityReport report, string code, Exception? cause)
        : base(message, report, cause)
    {
        Code = code;
    }

    /// <summary>
    /// The code of the warning that names the limit: <c>W8109</c> is the time, <c>W8110</c> the memory, and the others
    /// are sizes.
    /// </summary>
    public string Code { get; }
}
