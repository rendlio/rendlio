using System.Text;
using Rendlio.Engine;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// Where <c>--report</c> puts the FS-09 JSON: "path or <c>-</c> (stderr)", per FS-10 §2's row —
/// the row §3 also gives <c>diagnose</c>.
/// </summary>
/// <remarks>
/// <para>
/// One writer, and it is <see cref="OutputProtocol.WriteReportFile"/>: a report file is written
/// temp-then-rename like every other output (FS-12 §10.4), so a reader never sees a half-written
/// one, and the convert path will use the same call when it lands.
/// </para>
/// <para>
/// <c>-</c> is <b>stderr</b> and not stdout, which is FS-10 §2's own reading of the token for this
/// row — the table says so in the cell — and it is the only place it could go: FS-10 §1 reserves
/// stdout for document bytes.
/// </para>
/// </remarks>
public static class ReportDestination
{
    /// <summary>
    /// Whether a <c>--report</c> value names a destination this build cannot write, and why.
    /// </summary>
    /// <param name="destination">The <c>--report</c> value: a path, or <c>-</c> for stderr.</param>
    /// <returns>The usage error, or <see langword="null"/> when the destination is usable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    /// <remarks>
    /// Checked before the run rather than discovered during it, because the report is emitted at
    /// the very end (FS-12 §10.4) and a destination that was never going to work would otherwise
    /// throw away a verdict the run had already reached.
    /// </remarks>
    public static UsageError? Refuse(string destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (IsStandardError(destination))
        {
            return null;
        }

        if (destination.Length == 0)
        {
            return new UsageError(
                $"option '{CliGrammar.ReportOption}' needs a path, or "
                + $"'{CliGrammar.StreamToken}' for stderr");
        }

        if (Directory.Exists(destination))
        {
            return new UsageError(
                $"'{destination}' is a directory; '{CliGrammar.ReportOption}' names the report "
                + "file itself");
        }

        string? directory = SafeDirectoryOf(destination);
        if (directory is null)
        {
            return new UsageError(
                $"'{destination}' is not a usable path for '{CliGrammar.ReportOption}'");
        }

        if (directory.Length > 0 && !Directory.Exists(directory))
        {
            return new UsageError(
                $"no directory '{directory}' for '{CliGrammar.ReportOption} {destination}'; "
                + "create it, or name a report path inside an existing directory");
        }

        return null;
    }

    /// <summary>
    /// Writes the report where <c>--report</c> asked, or nowhere when it was not passed.
    /// </summary>
    /// <param name="diagnostics">Where human text goes — and where <c>-</c> sends the report.</param>
    /// <param name="destination">The <c>--report</c> value, or <see langword="null"/>.</param>
    /// <param name="report">The sealed report.</param>
    /// <param name="input">The workbook the run read, or <see langword="null"/> for a piped one.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="diagnostics"/> or <paramref name="report"/> is null.
    /// </exception>
    /// <exception cref="ReservedOutputPathException">The destination is the workbook.</exception>
    /// <exception cref="IOException">The report file could not be written or promoted.</exception>
    /// <exception cref="UnauthorizedAccessException">The report path could not be written.</exception>
    public static void Write(
        TextWriter diagnostics, string? destination, CompatibilityReport report, string? input = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(report);

        switch (destination)
        {
            case null:
                // FS-10 §3: "writes no file unless --report". The stderr summary is the whole of
                // what a default diagnose produces.
                return;

            case var stream when IsStandardError(stream):
                using (var buffer = new MemoryStream())
                {
                    CompatibilityReportSerializer.Write(buffer, report);
                    diagnostics.WriteLine(Utf8.GetString(buffer.ToArray()));
                }

                return;

            default:
                OutputProtocol.WriteReportFile(destination, report, input);
                return;
        }
    }

    /// <summary>
    /// What the FS-10 §6 summary calls the destination, or <see langword="null"/> when there is no
    /// file to name.
    /// </summary>
    /// <param name="destination">The <c>--report</c> value, or <see langword="null"/>.</param>
    /// <returns>The path, or null.</returns>
    public static string? Names(string? destination) =>
        destination is null || IsStandardError(destination) ? null : destination;

    /// <summary>
    /// Whether a failure is one of writing the report rather than of the run.
    /// </summary>
    /// <param name="failure">The exception.</param>
    /// <returns>Whether it names an I/O or access failure at the destination.</returns>
    /// <remarks>
    /// The three <see cref="OutputProtocol.WriteReportFile"/> can raise <em>at a destination</em>, and
    /// no wider. <c>ArgumentException</c> is deliberately not among them although that method
    /// documents it for an unusable path: <see cref="Refuse"/> has already rejected those, and the
    /// type is what <c>ConversionEngine.Convert</c> raises for an undeclared format and what
    /// <c>OutputProtocol.Run</c> re-raises for a W-code its message table cannot spell. Catching it
    /// here would report either of those as "the report could not be written to ''" — a bug
    /// disguised as a bad path, with a null destination in the message.
    /// </remarks>
    public static bool IsWriteFailure(Exception failure) =>
        failure is IOException or UnauthorizedAccessException or ReservedOutputPathException;

    /// <summary>UTF-8 without a BOM — how the serializer wrote the bytes being decoded back.</summary>
    private static UTF8Encoding Utf8 { get; } = new(encoderShouldEmitUTF8Identifier: false);

    private static bool IsStandardError(string destination) =>
        string.Equals(destination, CliGrammar.StreamToken, StringComparison.Ordinal);

    /// <summary>
    /// The directory part of a path, or <see langword="null"/> when the path is not one this host
    /// can express.
    /// </summary>
    /// <remarks>
    /// <see cref="Path.GetDirectoryName(string)"/> throws on a path with an invalid character on
    /// some hosts and returns a value on others (<c>docs/DEVELOPMENT.md</c> §6), so the failure
    /// is caught and turned into the same usage error on both rather than crashing on one.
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
