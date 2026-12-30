namespace Rendlio.Sheets;

/// <summary>What a finished conversion wrote, and what it has to say about it.</summary>
public sealed class SheetsConversionResult
{
    internal SheetsConversionResult(SheetsCompatReport report, IReadOnlyList<string> files)
    {
        Report = report;
        Files = files;
    }

    /// <summary>
    /// The compatibility report: every place where the document may differ from what Excel prints.
    /// </summary>
    public SheetsCompatReport Report { get; }

    /// <summary>
    /// The full paths of the files that were written, in the order of the pages. Empty when the document went to
    /// a stream.
    /// </summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>How many pages were written.</summary>
    public int PageCount => Report.PageCount;

    /// <summary>
    /// The verdict: <see cref="SheetsConversionStatus.Success"/>, <see cref="SheetsConversionStatus.Warnings"/>
    /// or <see cref="SheetsConversionStatus.UnsupportedContent"/>. The document was written in all three.
    /// </summary>
    public SheetsConversionStatus Status => Report.Status;
}
