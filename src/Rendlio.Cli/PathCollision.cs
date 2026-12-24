using Rendlio.Engine;

namespace Rendlio.Cli;

/// <summary>
/// FS-10 §2's "A run never writes over its input": the check that no path a command line names for
/// an output is the input workbook, and that no two of them are one file.
/// </summary>
/// <remarks>
/// Answered from the command line, before the input is opened. The files of a <c>--format png</c> or
/// <c>--split-sheets</c> run have no names yet at that point, so
/// <see cref="PartialOutputScope.Reserve"/> asks the same question for each of them as it is written.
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
}
