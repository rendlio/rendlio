using System.Security.Cryptography;
using Rendlio.Engine;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// FS-10 §2's "A run never writes over its input": the check that no path a command line names for
/// an output is the input workbook, and that no two of them are one file.
/// </summary>
/// <remarks>
/// Answered from the command line, before the input is opened. The files of a <c>--format png</c> or
/// <c>--split-sheets</c> run have no names yet at that point, so
/// <see cref="PartialOutputScope.Reserve"/> asks the same question for each of them as it is written.
/// A workbook that is piped in has no path, so <see cref="FindPiped"/> compares its bytes instead.
/// </remarks>
internal static class PathCollision
{
    /// <summary>What the refusals call the input.</summary>
    internal const string InputWorkbook = PartialOutputScope.InputWorkbook;

    /// <summary>What <see cref="PartialOutputScope.Reserve"/>'s refusal calls the report.</summary>
    internal static string ReportFile => $"the file '{CliGrammar.ReportOption}' names";

    /// <summary>The first collision among the paths of one run, or null.</summary>
    /// <param name="input">The input path, or null when the workbook is piped.</param>
    /// <param name="outputs">Each option and the path it was given; null where that is not a file.</param>
    /// <returns>The usage error, or null when every path is its own file.</returns>
    internal static UsageError? Find(string? input, params (string Option, string? Path)[] outputs)
    {
        for (int index = 0; index < outputs.Length; index++)
        {
            (string option, string? path) = outputs[index];
            if (path is null)
            {
                continue;
            }

            if (input is not null && OutputPathIdentity.WouldReplace(path, input))
            {
                return new UsageError(
                    $"'{option} {path}' is {InputWorkbook}; name another path. Nothing was written");
            }

            foreach ((string otherOption, string? otherPath) in outputs[..index])
            {
                if (otherPath is not null && OutputPathIdentity.Same(path, otherPath))
                {
                    return new UsageError(
                        $"'{otherOption} {otherPath}' and '{option} {path}' name the same file; "
                        + "give each its own path. Nothing was written");
                }
            }
        }

        return null;
    }

    /// <summary>The first output that would replace the workbook that was piped in, or null.</summary>
    /// <param name="piped">The identity of the staged bytes.</param>
    /// <param name="ceiling">
    /// The size limit they were staged under. A pipe that held more was cut one byte past it, so such a
    /// workbook is known by its beginning only.
    /// </param>
    /// <param name="outputs">Each option and the path it was given; null where that is not a file.</param>
    /// <returns>The usage error, or null when no output holds the piped bytes.</returns>
    /// <remarks>
    /// <c>cat book.xlsx | rendlio sheets convert - -o book.xlsx</c>: nothing says where a pipe comes
    /// from, but the file that would be replaced is still there, and it holds the same bytes. A copy
    /// of the workbook is refused as well. That costs a second command, and the workbook is the
    /// user's.
    /// </remarks>
    internal static UsageError? FindPiped(
        InputInfo piped, long ceiling, params (string Option, string? Path)[] outputs)
    {
        foreach ((string option, string? path) in outputs)
        {
            if (path is not null && Holds(path, piped, ceiling))
            {
                return new UsageError(
                    $"'{option} {path}' holds the workbook that was piped in; name another path. "
                    + "Nothing was written");
            }
        }

        return null;
    }

    private static bool Holds(string path, InputInfo piped, long ceiling)
    {
        try
        {
            var file = new FileInfo(path);
            file = file.ResolveLinkTarget(returnFinalTarget: true) as FileInfo ?? file;

            // The length first, so that only a file that can be the workbook is opened. An empty pipe
            // is no workbook, and an empty file is what a script reserves its output name with.
            bool cut = piped.SizeBytes > ceiling;
            if (piped.SizeBytes == 0
                || !file.Exists
                || (cut ? file.Length < piped.SizeBytes : file.Length != piped.SizeBytes))
            {
                return false;
            }

            using FileStream bytes = file.OpenRead();
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[81_920];
            long left = piped.SizeBytes;
            while (left > 0)
            {
                int read = bytes.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                if (read == 0)
                {
                    return false;
                }

                digest.AppendData(buffer, 0, read);
                left -= read;
            }

            return string.Equals(
                Convert.ToHexStringLower(digest.GetCurrentHash()), piped.Sha256, StringComparison.Ordinal);
        }
        catch (Exception failure) when (InputFile.IsUnreadable(failure))
        {
            // It cannot be read, so it cannot be compared. Whether it can be written is the run's to
            // find out, and it says so on its own.
            return false;
        }
    }
}
