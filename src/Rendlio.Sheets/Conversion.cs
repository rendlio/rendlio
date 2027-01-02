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
    // The engine writes its refusals and its warnings for the command line. Here each option has the name of its property.
    private static readonly (string Flag, string Property)[] Names =
    [
        ("--split-sheets", nameof(SheetsConversionOptions.SplitSheets)),
        ("--active-sheet", nameof(SheetsConversionOptions.ActiveSheetOnly)),
        ("--png-pattern", nameof(SheetsConversionOptions.PngFileNamePattern)),
        ("--sheets", nameof(SheetsConversionOptions.Sheets)),
        ("--pages", nameof(SheetsConversionOptions.Pages)),
        ("--range", nameof(SheetsConversionOptions.PrintAreas)),
        ("--format", nameof(SheetsConversionOptions.Format)),
        ("--dpi", nameof(SheetsConversionOptions.Dpi)),
        ("--fonts-dir", nameof(SheetsConversionOptions.FontDirectories)),
        ("--use-system-fonts", nameof(SheetsConversionOptions.UseSystemFonts)),
    ];

    internal static SheetsConversionResult Run(
        string? inputPath,
        Stream? input,
        string? outputPath,
        Stream? output,
        SheetsConversionOptions? options,
        CancellationToken cancellationToken)
    {
        // One reading of the clock, so that the date of the document and the day that counts as today are one day.
        DateTime now = DateTime.UtcNow;
        var run = CheckedOptions.From(options ?? new SheetsConversionOptions(), DateOnly.FromDateTime(now));

        using CallerStream? sink = output is null ? null : new CallerStream(output);
        ConversionDestination destination = Destination(run, outputPath, sink);
        if (input is not null)
        {
            RequireReadable(input);
            RequireNames(run);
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
            if (Directory.Exists(inputPath))
            {
                throw new FileNotFoundException($"'{inputPath}' is a folder, not a workbook.", inputPath);
            }

            identity = InputIdentity.OfFile(inputPath, run.Limits.MaxFileSizeBytes, cancellationToken);
            pipeline = WorkbookConversion.ForFile(inputPath, destination);
        }
        else
        {
            // The whole stream, or one byte more than the largest workbook that is read: the run then refuses it by
            // its size.
            using MemoryStream copy = new();
            identity = InputIdentity.OfStream(input!, run.Limits.MaxFileSizeBytes, copy, cancellationToken);
            byte[] bytes = copy.GetBuffer();
            int length = (int)copy.Length;
            pipeline = WorkbookConversion.For(
                governor => GuardedPackage.Open(new MemoryStream(bytes, 0, length, writable: false), governor),
                () => new MemoryStream(bytes, 0, length, writable: false),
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
                new SheetsCompatibilityReport(outcome.Report), Array.AsReadOnly([.. outcome.Outputs]));
        }

        // What the caller's own stream threw is what the caller knows how to handle, whatever it is.
        sink?.Failure?.Throw();
        throw Failure(outcome, input is null ? "file" : "stream", cancellationToken);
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
        ? $"{nameof(SheetsConversionOptions.SplitSheets)} writes one document for each sheet"
        : $"{nameof(SheetsConversionOptions.Format)} {nameof(SheetsOutputFormat.Png)} writes one file for each page";

    private static void RequireReadable(Stream input)
    {
        if (!input.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(input));
        }

        // Another library saved the workbook into this stream, and nobody went back to its beginning. Without this the
        // answer is that the workbook is damaged. A stream with nothing in it is another matter, and is read.
        if (input.CanSeek && input.Length > 0 && input.Position >= input.Length)
        {
            throw new ArgumentException(
                "The stream stands at its end, so there is nothing to read. Set its Position to 0 first.", nameof(input));
        }
    }

    // The files of a set are named after the workbook, and a stream has no name.
    private static void RequireNames(CheckedOptions options)
    {
        if (options.Options.SplitSheets)
        {
            throw new ArgumentException(
                $"{nameof(SheetsConversionOptions.SplitSheets)} names the documents after the workbook, and a stream has "
                + "no name. Convert from a path.",
                nameof(options));
        }

        if (options.Options.Format == OutputFormat.Png
            && options.Options.PngPattern.Contains(PngNamePattern.StemToken, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"{nameof(SheetsConversionOptions.PngFileNamePattern)} '{options.Options.PngPattern}' has "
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

    private static Exception Failure(ConversionOutcome outcome, string source, CancellationToken cancellationToken)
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

        SheetsCompatibilityReport report = new(outcome.Report);
        if (failure is FormulasRefusedException)
        {
            return new SheetsConversionException(InWords(failure.Message), report, failure);
        }

        string? why = outcome.FailureCode switch
        {
            null => null,
            // A form without a file, a library that never saved. That it is no ZIP archive helps nobody.
            ParseWarnings.NotAZipArchive when outcome.Report.Input.SizeBytes == 0 => $"The {source} is empty",
            { } code => outcome.Report.Warnings.FirstOrDefault(warning => warning.Code == code)?.Message,
        };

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
        message = WithProperties(message);
        return char.ToUpperInvariant(message[0]) + message[1..].TrimEnd('.') + ".";
    }

    // A message of the engine with the properties of the options in the place of the command's flags.
    internal static string WithProperties(string message)
    {
        foreach ((string flag, string property) in Names)
        {
            message = message.Replace(flag, property, StringComparison.Ordinal);
        }

        return message;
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
