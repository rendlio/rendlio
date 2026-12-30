using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using Rendlio.Engine;
using Rendlio.Ooxml;
using Rendlio.Render.Png;
using Rendlio.Report;

namespace Rendlio.Sheets;

// One call of the library: the workbook from a path or a stream, through the engine, to a path or a stream. It is the
// host that ConvertCommand is for the command line, and hands the engine the same things.
internal static class Conversion
{
    private const int BufferBytes = 81_920;

    // The engine writes its refusals for the command line. Here each option has the name of its property.
    private static readonly (string Flag, string Property)[] Names =
    [
        ("--split-sheets", nameof(SheetsConvertOptions.SplitSheets)),
        ("--active-sheet", nameof(SheetsConvertOptions.ActiveSheetOnly)),
        ("--png-pattern", nameof(SheetsConvertOptions.PngPattern)),
        ("--sheets", nameof(SheetsConvertOptions.Sheets)),
        ("--pages", nameof(SheetsConvertOptions.Pages)),
        ("--range", nameof(SheetsConvertOptions.PrintRanges)),
        ("--format", nameof(SheetsConvertOptions.Format)),
    ];

    internal static SheetsConversionResult Run(
        string? inputPath,
        Stream? input,
        string? outputPath,
        Stream? output,
        SheetsConvertOptions? options,
        CancellationToken cancellationToken)
    {
        // One reading of the clock, so that the date of the document and the day that counts as today are one day.
        DateTime now = DateTime.UtcNow;
        var run = CheckedOptions.From(options ?? new SheetsConvertOptions(), DateOnly.FromDateTime(now));

        using CallerStream? sink = output is null ? null : new CallerStream(output);
        ConversionDestination destination = Destination(run, outputPath, sink);
        if (input is not null)
        {
            RequireNames(run, input);
        }

        // The file the workbook is in, also when it comes as an open stream. A run may not write over it.
        string? workbook = inputPath ?? (input as FileStream)?.Name;
        if (!run.WritesASet)
        {
            RequireInputKept(workbook, outputPath);
        }

        cancellationToken.ThrowIfCancellationRequested();

        InputInfo identity;
        ConversionPipeline pipeline;
        if (inputPath is not null)
        {
            identity = Identify(inputPath);
            pipeline = WorkbookConversion.ForFile(inputPath, destination);
        }
        else
        {
            ArraySegment<byte> bytes = ReadToEnd(input!, run.Limits.MaxFileSizeBytes, cancellationToken);
            identity = new InputInfo(Hex(SHA256.HashData(bytes)), bytes.Count, FileName: null);
            pipeline = WorkbookConversion.For(
                governor => GuardedPackage.Open(View(bytes), governor),
                () => View(bytes),
                destination);
        }

        ConversionOutcome outcome = ConversionEngine.Convert(
            new ConversionRequest
            {
                Input = identity,
                Options = run.Options,
                Limits = run.Limits,
                MayEndProcess = false,
                Now = new DateTimeOffset(now, TimeSpan.Zero),
                Entropy = RandomNumberGenerator.GetBytes(ConversionRequest.EntropyLength),
            },
            (context, outputs) =>
            {
                if (workbook is not null)
                {
                    outputs.Reserve(workbook, PartialOutputScope.InputWorkbook);
                }

                return pipeline(context, outputs);
            },
            static _ => { },
            cancellationToken);

        if (outcome.Failure is null)
        {
            return new SheetsConversionResult(
                new SheetsCompatReport(outcome.Report), Array.AsReadOnly([.. outcome.Outputs]));
        }

        // What the caller's own stream threw is what the caller knows how to handle, whatever it is.
        sink?.Failure?.Throw();
        throw Failure(outcome, cancellationToken);
    }

    private static ConversionDestination Destination(CheckedOptions options, string? outputPath, Stream? output)
    {
        if (output is not null)
        {
            if (!output.CanWrite)
            {
                throw new ArgumentException("The stream cannot be written to.", nameof(output));
            }

            return options.WritesASet
                ? throw new ArgumentException(
                    $"{SeveralFiles(options)}, and a stream takes one document. Give a folder instead.",
                    nameof(options))
                : ConversionDestination.ToStream(output);
        }

        ArgumentNullException.ThrowIfNull(outputPath);
        if (options.WritesASet)
        {
            return Directory.Exists(outputPath)
                ? ConversionDestination.ToDirectory(outputPath)
                : throw new DirectoryNotFoundException(
                    $"There is no folder '{outputPath}'. {SeveralFiles(options)}, into a folder that exists.");
        }

        if (Directory.Exists(outputPath))
        {
            throw new ArgumentException($"'{outputPath}' is a folder. Name the document to write.", nameof(outputPath));
        }

        if (outputPath.EndsWith(PartialOutputScope.PartialSuffix, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"'{outputPath}' ends in {PartialOutputScope.PartialSuffix}, which marks an unfinished document.",
                nameof(outputPath));
        }

        string? folder = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        return Directory.Exists(folder)
            ? ConversionDestination.ToFile(outputPath)
            : throw new DirectoryNotFoundException($"There is no folder '{folder}' for the document '{outputPath}'.");
    }

    private static string SeveralFiles(CheckedOptions options) => options.Options.SplitSheets
        ? $"{nameof(SheetsConvertOptions.SplitSheets)} writes one document for each sheet"
        : $"{nameof(SheetsConvertOptions.Format)} {nameof(SheetsOutputFormat.Png)} writes one file for each page";

    // The files of a set are named after the workbook, and a stream has no name.
    private static void RequireNames(CheckedOptions options, Stream input)
    {
        if (!input.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(input));
        }

        if (options.Options.SplitSheets)
        {
            throw new ArgumentException(
                $"{nameof(SheetsConvertOptions.SplitSheets)} names the documents after the workbook, and a stream has "
                + "no name. Convert from a path.",
                nameof(options));
        }

        if (options.Options.Format == OutputFormat.Png
            && options.Options.PngPattern.Contains(PngNamePattern.StemToken, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"{nameof(SheetsConvertOptions.PngPattern)} '{options.Options.PngPattern}' has "
                + $"{PngNamePattern.StemToken}, the name of the workbook, and a stream has no name. Write one such as "
                + $"page-{PngNamePattern.PageToken}.png.",
                nameof(options));
        }
    }

    // The files of a set get their names inside the run, which looks at each of them.
    private static void RequireInputKept(string? inputPath, string? outputPath)
    {
        if (inputPath is not null && outputPath is not null && OutputPathIdentity.WouldReplace(outputPath, inputPath))
        {
            throw new ArgumentException($"'{outputPath}' is the workbook itself. Name another file.", nameof(outputPath));
        }
    }

    private static InputInfo Identify(string path)
    {
        if (Directory.Exists(path))
        {
            throw new FileNotFoundException($"'{path}' is a folder, not a workbook.", path);
        }

        using FileStream bytes = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return new InputInfo(Hex(SHA256.HashData(bytes)), bytes.Length, Path.GetFileName(path));
    }

    // The whole stream, or one byte more than the largest workbook that is read: the run then refuses it by its size.
    private static ArraySegment<byte> ReadToEnd(Stream input, long largest, CancellationToken cancellationToken)
    {
        long stop = Math.Min(largest, Array.MaxLength - 1L) + 1;
        using MemoryStream all = new();
        byte[] buffer = new byte[BufferBytes];
        int read;
        while (all.Length < stop && (read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, stop - all.Length))) > 0)
        {
            all.Write(buffer, 0, read);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return new ArraySegment<byte>(all.GetBuffer(), 0, (int)all.Length);
    }

    private static MemoryStream View(ArraySegment<byte> bytes) => new(bytes.Array!, bytes.Offset, bytes.Count, writable: false);

    // Convert.ToHexStringLower is not in .NET 8.
    private static string Hex(byte[] digest) => System.Convert.ToHexString(digest).ToLowerInvariant();

    private static Exception Failure(ConversionOutcome outcome, CancellationToken cancellationToken)
    {
        Exception failure = outcome.Failure!;
        if (outcome.FailureCode == SecurityWarnings.Cancelled)
        {
            return new OperationCanceledException("The conversion was cancelled.", failure, cancellationToken);
        }

        if (failure is OutputNotWritableException unwritable)
        {
            return Unwritable(unwritable);
        }

        if (failure is ReservedOutputPathException)
        {
            return new IOException(InWords(failure.Message), failure);
        }

        SheetsCompatReport report = new(outcome.Report);
        string? why = outcome.FailureCode is { } code
            ? outcome.Report.Warnings.FirstOrDefault(warning => warning.Code == code)?.Message
            : null;

        return outcome.Status switch
        {
            ReportStatus.InvalidInput => new SheetsInvalidInputException(
                InWords(why ?? failure.Message), report, outcome.FailureCode, failure),
            ReportStatus.ResourceLimit => new SheetsResourceLimitException(
                InWords(why ?? failure.Message), report, outcome.FailureCode!, failure),
            _ => new SheetsConversionException(
                $"The conversion failed: {failure.Message} This is a fault in Rendlio Sheets and not in the workbook. "
                + "Please report it at https://github.com/rendlio/rendlio/issues.",
                report,
                failure),
        };
    }

    private static Exception Unwritable(OutputNotWritableException failure)
    {
        string message = InWords(failure.Message);
        return failure.IsAccessDenied
            ? new UnauthorizedAccessException(message, failure)
            : new IOException(message, failure);
    }

    private static string InWords(string message)
    {
        foreach ((string flag, string property) in Names)
        {
            message = message.Replace(flag, property, StringComparison.Ordinal);
        }

        return char.ToUpperInvariant(message[0]) + message[1..].TrimEnd('.') + ".";
    }

    // The caller's output stream, which remembers what it threw. The engine knows a disk that is full from a fault of
    // its own by the kind of the exception, and a stream of the caller may throw any kind: a web server's throws an
    // InvalidOperationException when it is written to synchronously.
    private sealed class CallerStream(Stream inner) : Stream
    {
        internal ExceptionDispatchInfo? Failure { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => inner.CanWrite;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            try
            {
                inner.Write(buffer);
            }
            catch (Exception exception)
            {
                Failure = ExceptionDispatchInfo.Capture(exception);
                throw;
            }
        }

        // Left to the caller, who knows whether more is to follow.
        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
