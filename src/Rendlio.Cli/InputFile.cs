using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// The workbook a command line names by path: the FS-10 §4 exit-3 sentences for one that cannot be
/// read, and the FS-09 §2 identity of one that can. <c>convert</c> and <c>diagnose</c> both ask here,
/// so either refuses a path in the same words.
/// </summary>
internal static class InputFile
{
    /// <summary>The remedy for a path that is a folder.</summary>
    internal const string FolderRemedy =
        "Name one .xlsx or .xlsm file in it, then run the command again.";

    /// <summary>The remedy for every other input that could not be read.</summary>
    internal const string PathRemedy =
        "Check the path, and that the file exists and is readable, then run the command again.";

    /// <summary>The refusal a path earns before it is opened, or null for one that leads to a file.</summary>
    /// <param name="path">The input as it was typed.</param>
    /// <returns>The refusal, or null.</returns>
    internal static UsageError? Refuse(string path)
    {
        if (Directory.Exists(path))
        {
            return Unreadable(path, "it is a folder, not a file", FolderRemedy);
        }

        return File.Exists(path) ? null : Unreadable(path, "no such file", PathRemedy);
    }

    /// <summary>
    /// FS-09 §2's <c>input</c> block for a file: the SHA-256 of the bytes, their length, and the file
    /// name, which §2 omits only for stdin.
    /// </summary>
    /// <param name="path">The input as it was typed.</param>
    /// <param name="host">The host, for the sentence a container gets.</param>
    /// <param name="identity">The block, when the file could be read.</param>
    /// <param name="error">The refusal, when it could not.</param>
    /// <returns>Whether the file could be read.</returns>
    /// <remarks>
    /// Taken before the run, because the envelope carries it into a report FS-12 §10.4 produces however
    /// the run ends. Streamed rather than buffered: the size ceiling is enforced inside the run, so this
    /// read must stay bounded in memory for an input above it. The name and never the path, which would
    /// put the caller's directory layout in the report. The piped half of the same block is
    /// <see cref="StdinStaging.Identity"/>.
    /// </remarks>
    internal static bool TryIdentify(
        string path,
        CliHost host,
        [NotNullWhen(true)] out InputInfo? identity,
        [NotNullWhen(false)] out UsageError? error)
    {
        identity = null;
        error = Refuse(path);
        if (error is not null)
        {
            return false;
        }

        try
        {
            var file = new FileInfo(path);
            using FileStream bytes = file.OpenRead();
            identity = new InputInfo(
                Convert.ToHexStringLower(SHA256.HashData(bytes)), file.Length, file.Name);
            return true;
        }
        catch (Exception failure) when (IsUnreadable(failure))
        {
            error = Unreadable(
                path,
                failure.Message,
                PathRemedy + ContainerHint.For(failure is UnauthorizedAccessException, host));
            return false;
        }
    }

    /// <summary>
    /// Whether a failure is one of opening the input rather than of reading the workbook inside it.
    /// </summary>
    /// <param name="failure">The exception opening or reading it raised.</param>
    /// <returns>Whether it names a file this process could not open.</returns>
    /// <remarks>
    /// The two types <see cref="File.OpenRead(string)"/> raises for a file that is there: an exclusive
    /// lock and a file that went away since <see cref="Refuse(string)"/> looked are
    /// <see cref="IOException"/>, and a denied read is <see cref="UnauthorizedAccessException"/>. Named
    /// rather than written inline because no platform this repo gates on can produce every cause (an
    /// exclusive lock is advisory on Linux, and the Linux gate runs as root), so the classification is
    /// asserted on its own.
    /// </remarks>
    internal static bool IsUnreadable(Exception failure) =>
        failure is IOException or UnauthorizedAccessException;

    private static UsageError Unreadable(string path, string why, string remedy) =>
        new($"cannot read '{path}': {why}", Remedy: remedy);
}
