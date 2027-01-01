namespace Rendlio.Sheets;

/// <summary>
/// The conversion did not finish and wrote no document. Two kinds have a type of their own:
/// <see cref="SheetsInvalidInputException"/> and <see cref="SheetsResourceLimitException"/>. Under
/// <see cref="SheetsRecalculation.StrictV1"/> this one also says that a workbook cannot be calculated as Excel does it, and
/// <see cref="Report"/> names the formula. Any other is a fault in the library, and
/// <see cref="Exception.InnerException"/> holds it.
/// </summary>
/// <remarks>
/// Content that cannot be drawn is no exception. The conversion finishes, and
/// <see cref="SheetsConversionResult.Report"/> says what is missing.
/// </remarks>
public class SheetsConversionException : Exception
{
    internal SheetsConversionException(string message, SheetsCompatReport report, Exception? cause)
        : base(message, cause)
    {
        Report = report;
    }

    /// <summary>The report of the conversion, as far as it got.</summary>
    public SheetsCompatReport Report { get; }
}

/// <summary>
/// The file is not a workbook that can be read, because it is damaged, protected with a password or of another
/// kind; or it has not got what the options ask for, such as a sheet or a page.
/// </summary>
public sealed class SheetsInvalidInputException : SheetsConversionException
{
    internal SheetsInvalidInputException(string message, SheetsCompatReport report, string? code, Exception? cause)
        : base(message, report, cause)
    {
        Code = code;
    }

    /// <summary>
    /// The code of the warning that says what is wrong with the file, or <see langword="null"/> when the file is
    /// fine and the options do not fit it.
    /// </summary>
    public string? Code { get; }
}

/// <summary>
/// The conversion reached a limit: its time, its memory, or a size that no ordinary workbook has.
/// </summary>
public sealed class SheetsResourceLimitException : SheetsConversionException
{
    internal SheetsResourceLimitException(string message, SheetsCompatReport report, string code, Exception? cause)
        : base(message, report, cause)
    {
        Code = code;
    }

    /// <summary>The code of the warning that names the limit. <c>W8109</c> is the time.</summary>
    public string Code { get; }
}
