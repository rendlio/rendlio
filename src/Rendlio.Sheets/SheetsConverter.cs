namespace Rendlio.Sheets;

/// <summary>
/// Converts an Excel workbook (<c>.xlsx</c> or <c>.xlsm</c>) to PDF, PDF/A-2b or PNG, without Excel. The result is
/// the one the command <c>rendlio sheets convert</c> gives for the same workbook and the same options.
/// </summary>
/// <remarks>
/// <para>
/// Any number of conversions can run at the same time. They share nothing, and each takes one thread: the one that
/// calls.
/// </para>
/// <para>
/// A conversion is computing and not waiting, so there is no asynchronous method. Streams are read and written
/// synchronously, which ASP.NET Core does not allow for the body of a request or a response: convert into a
/// <see cref="MemoryStream"/> and return that.
/// </para>
/// <para>
/// A conversion writes everything or nothing. Files get their names when all of them are finished, and a stream
/// receives its first byte when the document is complete.
/// </para>
/// <para>
/// What the document lacks is no exception. It is in the report of the result.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using Rendlio.Sheets;
///
/// SheetsConversionResult result = SheetsConverter.Convert("invoice.xlsx", "invoice.pdf");
/// int pages = result.PageCount;
/// </code>
/// </example>
public static class SheetsConverter
{
    /// <summary>Converts a workbook file into a file.</summary>
    /// <param name="inputPath">The workbook.</param>
    /// <param name="outputPath">
    /// The document to write. An older file of that name is replaced; its folder has to exist. For PNG pages, and
    /// with <see cref="SheetsConversionOptions.SplitSheets"/>, an existing folder to write the files into.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">
    /// Stops the conversion at the next step of its work, usually within a fraction of a second. Nothing is written
    /// then.
    /// </param>
    /// <returns>The report, and the files that were written.</returns>
    /// <exception cref="ArgumentException">A path or an option is not allowed.</exception>
    /// <exception cref="FileNotFoundException">There is no such workbook.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder of the workbook or of the output does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">The workbook may not be read, or the output not written.</exception>
    /// <exception cref="IOException">The workbook is in use, or the output cannot be written.</exception>
    /// <exception cref="SheetsInvalidInputException">
    /// The file is not a workbook that can be read, has nothing to print, or has not got what the options ask for.
    /// </exception>
    /// <exception cref="SheetsResourceLimitException">The time, the memory or a size reached its limit.</exception>
    /// <exception cref="SheetsConversionException">
    /// The library has a fault, or the workbook cannot be calculated as <see cref="SheetsRecalculation.Strict"/> asks.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// An environment variable refuses an option (<c>RENDLIO_SANDBOX=1</c>), or sets a limit that cannot be read.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static SheetsConversionResult Convert(
        string inputPath,
        string outputPath,
        SheetsConversionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        return Conversion.Run(inputPath, null, outputPath, null, options, cancellationToken);
    }

    /// <summary>Converts a workbook file and writes the document to a stream.</summary>
    /// <param name="inputPath">The workbook.</param>
    /// <param name="output">
    /// Where the document goes, from the stream's current position on. The stream does not have to be able to seek.
    /// It stays open, and stands behind the document afterwards: set its <see cref="Stream.Position"/> to 0 to read
    /// what was written. PNG pages and the documents of <see cref="SheetsConversionOptions.SplitSheets"/> are
    /// several files and need a folder instead.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">
    /// Stops the conversion at the next step of its work, usually within a fraction of a second. Nothing is written
    /// then.
    /// </param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentException">The path, the stream or an option is not allowed.</exception>
    /// <exception cref="FileNotFoundException">There is no such workbook.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder of the workbook does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">The workbook may not be read.</exception>
    /// <exception cref="IOException">The workbook is in use.</exception>
    /// <exception cref="SheetsInvalidInputException">
    /// The file is not a workbook that can be read, has nothing to print, or has not got what the options ask for.
    /// </exception>
    /// <exception cref="SheetsResourceLimitException">The time, the memory or a size reached its limit.</exception>
    /// <exception cref="SheetsConversionException">
    /// The library has a fault, or the workbook cannot be calculated as <see cref="SheetsRecalculation.Strict"/> asks.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// An environment variable refuses an option (<c>RENDLIO_SANDBOX=1</c>), or sets a limit that cannot be read.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static SheetsConversionResult Convert(
        string inputPath,
        Stream output,
        SheetsConversionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentNullException.ThrowIfNull(output);
        return Conversion.Run(inputPath, null, null, output, options, cancellationToken);
    }

    /// <summary>Converts a workbook from a stream into a file.</summary>
    /// <param name="input">
    /// The workbook, read into memory from the stream's current position to its end. The stream does not have to be
    /// able to seek. It stays open, and stands at its end afterwards.
    /// </param>
    /// <param name="outputPath">
    /// The document to write. An older file of that name is replaced; its folder has to exist. For PNG pages an
    /// existing folder to write the files into.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">
    /// Stops the conversion at the next step of its work, usually within a fraction of a second. Nothing is written
    /// then.
    /// </param>
    /// <returns>The report, and the files that were written.</returns>
    /// <exception cref="ArgumentException">
    /// The stream, the path or an option is not allowed, or the stream stands at its end.
    /// </exception>
    /// <exception cref="DirectoryNotFoundException">The folder of the output does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">The output may not be written.</exception>
    /// <exception cref="IOException">The output cannot be written.</exception>
    /// <exception cref="SheetsInvalidInputException">
    /// The stream is not a workbook that can be read, has nothing to print, or has not got what the options ask for.
    /// </exception>
    /// <exception cref="SheetsResourceLimitException">The time, the memory or a size reached its limit.</exception>
    /// <exception cref="SheetsConversionException">
    /// The library has a fault, or the workbook cannot be calculated as <see cref="SheetsRecalculation.Strict"/> asks.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// An environment variable refuses an option (<c>RENDLIO_SANDBOX=1</c>), or sets a limit that cannot be read.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static SheetsConversionResult Convert(
        Stream input,
        string outputPath,
        SheetsConversionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        return Conversion.Run(null, input, outputPath, null, options, cancellationToken);
    }

    /// <summary>Converts a workbook from a stream and writes the document to a stream.</summary>
    /// <param name="input">
    /// The workbook, read into memory from the stream's current position to its end. The stream does not have to be
    /// able to seek. It stays open, and stands at its end afterwards.
    /// </param>
    /// <param name="output">
    /// Where the document goes, from the stream's current position on. The stream does not have to be able to seek.
    /// It stays open, and stands behind the document afterwards: set its <see cref="Stream.Position"/> to 0 to read
    /// what was written. PNG pages are several files and need a folder instead.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">
    /// Stops the conversion at the next step of its work, usually within a fraction of a second. Nothing is written
    /// then.
    /// </param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentException">A stream or an option is not allowed, or the input stands at its end.</exception>
    /// <exception cref="SheetsInvalidInputException">
    /// The stream is not a workbook that can be read, has nothing to print, or has not got what the options ask for.
    /// </exception>
    /// <exception cref="SheetsResourceLimitException">The time, the memory or a size reached its limit.</exception>
    /// <exception cref="SheetsConversionException">
    /// The library has a fault, or the workbook cannot be calculated as <see cref="SheetsRecalculation.Strict"/> asks.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// An environment variable refuses an option (<c>RENDLIO_SANDBOX=1</c>), or sets a limit that cannot be read.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static SheetsConversionResult Convert(
        Stream input,
        Stream output,
        SheetsConversionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        return Conversion.Run(null, input, null, output, options, cancellationToken);
    }
}
