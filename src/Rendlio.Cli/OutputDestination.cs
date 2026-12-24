using Rendlio.Engine;

namespace Rendlio.Cli;

/// <summary>
/// Where FS-10 §2's <c>-o</c> puts what a conversion writes: a file for <c>pdf</c> and <c>pdfa</c>,
/// a directory for <c>png</c> and for any <c>--split-sheets</c> run (<b>FS-10 OPEN-21</b>), or
/// standard output for <c>-</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Checked before the input is opened</b>, which is the precedent
/// <see cref="ReportDestination.Refuse"/> and <see cref="IrDestination.Refuse"/> set and the same
/// reason applied to the output the run exists to produce: FS-12 §10 writes the document to a temp
/// file beside its final name and promotes it at the very end, so a destination that was never going
/// to work would otherwise be discovered after a whole conversion had been spent on it. A path that
/// does not resolve is wrong whatever the input turns out to be.
/// </para>
/// <para>
/// <b>What it does not check, deliberately.</b> Whether the destination is <em>writable</em> — that
/// is a question only a write answers, and answering it here would either open a file the run has no
/// document for yet or race whatever else is in the directory. FS-12 §10's temp-then-rename is what
/// makes the failure safe when it comes: a write that never completed promotes nothing, so the
/// destination is left as it was found. What is checked here is the class of destination that cannot
/// work at all, which is the class a user can act on before the run.
/// </para>
/// <para>
/// <b>What happens to the rest.</b> A destination that passes this check and then refuses the write —
/// a folder this account may not write, a full disk, a file another program holds — ends the run at
/// exit 3 as well, through <see cref="OutputNotWritableException"/> (FS-12 §10, "An output that
/// cannot be written"). It is found out later, after the conversion, and that is the only difference.
/// </para>
/// <para>
/// <b><c>-</c> is admitted here for every format</b>, and refused for <c>png</c> one layer up:
/// <c>ConvertOptionsReader</c> owns FS-10 <b>OPEN-9</b>'s collision between <c>-o -</c> and
/// "one file per page", and it refuses the pair from argv alone before this is reached. Repeating
/// the rule here would be a second answer to it.
/// </para>
/// </remarks>
public static class OutputDestination
{
    /// <summary>
    /// Whether an <c>-o</c> value names a destination this run cannot write, and why.
    /// </summary>
    /// <param name="destination">The <c>-o</c> value: a path, or <c>-</c> for standard output.</param>
    /// <param name="format">The run's FS-10 §2 <c>--format</c>, which decides what kind of path it is.</param>
    /// <param name="splitSheets">
    /// The run's FS-10 §2 <c>--split-sheets</c>. It writes one document per selected sheet, so
    /// <c>-o</c> names a directory whatever the format — which is the same fallback
    /// <b>OPEN-21</b> already gives <c>png</c>, reaching the PDF family for the length of this
    /// flag.
    /// </param>
    /// <returns>The usage error, or <see langword="null"/> when the destination is usable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    public static UsageError? Refuse(string destination, OutputFormat format, bool splitSheets = false)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (IsStandardOutput(destination))
        {
            return null;
        }

        if (destination.Length == 0)
        {
            return new UsageError(
                $"option '{CliGrammar.OutputOption}' needs a path, or "
                + $"'{CliGrammar.StreamToken}' for standard output",
                CliGrammar.Convert);
        }

        return WritesASet(format, splitSheets)
            ? RefuseDirectory(destination, splitSheets)
            : RefuseFile(destination);
    }

    /// <summary>
    /// Whether the run writes several files, and so whether <c>-o</c> names the directory they go
    /// into rather than one of them.
    /// </summary>
    /// <param name="format">The run's <c>--format</c>.</param>
    /// <param name="splitSheets">The run's <c>--split-sheets</c>.</param>
    /// <returns>Whether <c>-o</c> is a directory for this run.</returns>
    /// <remarks>
    /// Two flags and one question, asked in one place so this front and
    /// <see cref="ConvertCommand"/>'s choice of <see cref="ConversionDestination"/> cannot answer it
    /// differently — a pre-flight that demanded a directory and a run that then built a file
    /// destination would refuse one set of paths and write to another.
    /// </remarks>
    public static bool WritesASet(OutputFormat format, bool splitSheets) =>
        splitSheets || format == OutputFormat.Png;

    /// <summary>Whether an <c>-o</c> value is FS-10 §2's standard-output token.</summary>
    /// <param name="destination">The <c>-o</c> value.</param>
    /// <returns>Whether the run writes its document to a stream.</returns>
    public static bool IsStandardOutput(string? destination) =>
        string.Equals(destination, CliGrammar.StreamToken, StringComparison.Ordinal);

    /// <summary>
    /// FS-07 §10's one-file-per-printed-page set: <b>FS-10 OPEN-21</b>'s documented fallback makes
    /// <c>-o</c> the directory those files are written into, and it must already exist.
    /// </summary>
    /// <remarks>
    /// Creating it is not this command's to decide — FS-10 §2 says nothing about creating anything,
    /// and a run that made a directory tree the user did not ask for would leave it behind on a
    /// failure that promoted no page. The same standing <see cref="ConversionDestination.ToDirectory"/>
    /// records from the engine's side.
    /// </remarks>
    private static UsageError? RefuseDirectory(string destination, bool splitSheets)
    {
        if (Directory.Exists(destination))
        {
            return null;
        }

        // Which flag made this a directory is what the message has to name, because it is what the
        // user would change: a `--split-sheets` run told about `--format png` would go looking for
        // a flag it did not pass.
        string because = splitSheets
            ? $"'{CliGrammar.SplitSheetsOption}' writes one document per selected sheet into a "
                + "directory"
            : $"'{CliGrammar.FormatOption} {OutputFormat.Png.ToToken()}' writes one file per "
                + "printed page into a directory";

        return new UsageError(
            File.Exists(destination)
                ? $"'{destination}' is a file, and {because}"
                : $"no directory '{destination}' for "
                    + $"'{CliGrammar.ShortOutputOption} {destination}', and {because}; create it, "
                    + "or name one that exists",
            CliGrammar.Convert);
    }

    /// <summary>A single document's path: FS-07 §1's one file, under a directory that exists.</summary>
    private static UsageError? RefuseFile(string destination)
    {
        if (Directory.Exists(destination))
        {
            return new UsageError(
                $"'{destination}' is a directory; "
                + $"'{CliGrammar.ShortOutputOption}' names the document itself",
                CliGrammar.Convert);
        }

        if (destination.EndsWith(PartialOutputScope.PartialSuffix, StringComparison.Ordinal))
        {
            // FS-12 §10.1 writes the document to `<path>.rendlio-partial` and renames it on the
            // commit, and it deletes a leftover of that name before it starts. A destination already
            // carrying the suffix would therefore name its own temp file: the write would delete
            // what it was about to produce, and any file already there — the user's — with it. The
            // same refusal OutputProtocol.WriteReportFile's path check makes for the report.
            return new UsageError(
                $"'{destination}' ends in '{PartialOutputScope.PartialSuffix}', which is the "
                + "suffix a run writes its own unfinished output under. Name the document "
                + "something else",
                CliGrammar.Convert);
        }

        string? directory = SafeDirectoryOf(destination);
        if (directory is null)
        {
            return new UsageError(
                $"'{destination}' is not a usable path for '{CliGrammar.ShortOutputOption}'",
                CliGrammar.Convert);
        }

        if (directory.Length > 0 && !Directory.Exists(directory))
        {
            return new UsageError(
                $"no directory '{directory}' for "
                + $"'{CliGrammar.ShortOutputOption} {destination}'; create it, or name a path "
                + "inside an existing directory",
                CliGrammar.Convert);
        }

        return null;
    }

    /// <summary>
    /// The directory part of a path, or <see langword="null"/> when the path is not one this host
    /// can express.
    /// </summary>
    /// <remarks>
    /// <see cref="Path.GetDirectoryName(string)"/> throws on a path with an invalid character on
    /// some hosts and returns a value on others (<c>docs/DEVELOPMENT.md</c> §6), so the failure
    /// is caught and turned into the same usage error on both rather than crashing on one — the
    /// spelling <see cref="ReportDestination"/> and <see cref="IrDestination"/> already carry.
    /// </remarks>
    private static string? SafeDirectoryOf(string destination)
    {
        try
        {
            return Path.GetDirectoryName(destination);
        }
        catch (Exception failure) when (failure is ArgumentException or PathTooLongException)
        {
            return null;
        }
    }
}
