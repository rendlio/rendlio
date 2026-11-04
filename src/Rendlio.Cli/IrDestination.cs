using Rendlio.Engine;
using Rendlio.Ir;

namespace Rendlio.Cli;

/// <summary>
/// Where <c>--emit-ir</c> puts the canonical layout IR: FS-10 §2's "path", in the form FS-08 §8
/// fixes.
/// </summary>
/// <remarks>
/// <para>
/// One writer, and it is <see cref="OutputProtocol.WriteIrFile"/> — the IR file is written
/// temp-then-rename like every other output (FS-12 §10.4), so a reader never sees a half-written
/// one, and the canonical serializer behind it is the only one FS-08 §6 admits.
/// </para>
/// <para>
/// <b>No <c>-</c> form, and that is FS-10 §2 rather than a narrowing taken here.</b> The
/// <c>--report</c> row's cell reads "path or <c>-</c> (stderr)" and this row's reads "path"; §1
/// reserves stdout for document bytes, so there is no stream this row could name even if it wanted
/// one. A <c>--emit-ir -</c> therefore writes a file called <c>-</c>, which is what the row says and
/// what both platforms this repo gates on will do with it. Inventing a stream form here would be a
/// rule no FS states and one FS-10 §9 would then have to keep.
/// </para>
/// <para>
/// <b>Validated before the run, written after it.</b> The IR exists only once LAYOUT has run, so a
/// destination that was never going to work would otherwise throw away a display list the run had
/// already built — the same reason <see cref="ReportDestination.Refuse"/> is checked up front.
/// </para>
/// </remarks>
public static class IrDestination
{
    /// <summary>
    /// Whether an <c>--emit-ir</c> value names a destination this build cannot write, and why.
    /// </summary>
    /// <param name="destination">The <c>--emit-ir</c> value: a path.</param>
    /// <returns>The usage error, or <see langword="null"/> when the destination is usable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    public static UsageError? Refuse(string destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (destination.Length == 0)
        {
            return new UsageError($"option '{CliGrammar.EmitIrOption}' needs a path");
        }

        if (Directory.Exists(destination))
        {
            return new UsageError(
                $"'{destination}' is a directory; '{CliGrammar.EmitIrOption}' names the IR file "
                + "itself");
        }

        string? directory = SafeDirectoryOf(destination);
        if (directory is null)
        {
            return new UsageError(
                $"'{destination}' is not a usable path for '{CliGrammar.EmitIrOption}'");
        }

        if (directory.Length > 0 && !Directory.Exists(directory))
        {
            return new UsageError(
                $"no directory '{directory}' for '{CliGrammar.EmitIrOption} {destination}'; "
                + "create it, or name a path inside an existing directory");
        }

        return null;
    }

    /// <summary>
    /// Writes the canonical IR where <c>--emit-ir</c> asked, or nowhere when it was not passed.
    /// </summary>
    /// <param name="destination">The <c>--emit-ir</c> value, or <see langword="null"/>.</param>
    /// <param name="document">The display list the run produced.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document fails an FS-08 §7 check — an engine bug, exit 5, never a warning (FS-08 §7).
    /// </exception>
    /// <exception cref="IrFormatException">The document carries a non-finite coordinate or an op outside IR 1.0.</exception>
    /// <exception cref="IOException">The IR file could not be written or promoted.</exception>
    /// <exception cref="UnauthorizedAccessException">The IR path could not be written.</exception>
    /// <remarks>
    /// A null destination writes nothing at all: FS-10 §2 makes <c>--emit-ir</c> a diagnostic a run
    /// produces only when it was asked for, and FS-10 §7.1 class 2 keeps it out of the options echo
    /// for the same reason — it is an additional artifact of a run, never an input to one.
    /// </remarks>
    public static void Write(string? destination, DocumentIr document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (destination is null)
        {
            return;
        }

        OutputProtocol.WriteIrFile(destination, document);
    }

    /// <summary>
    /// Whether a failure is one of writing the IR file rather than of the run.
    /// </summary>
    /// <param name="failure">The exception.</param>
    /// <returns>Whether it names an I/O or access failure at the destination.</returns>
    /// <remarks>
    /// The two <see cref="OutputProtocol.WriteIrFile"/> can raise <em>at a destination</em>, and no
    /// wider — the same pair, and the same reasoning, as
    /// <see cref="ReportDestination.IsWriteFailure"/>. <see cref="InvalidOperationException"/> is
    /// deliberately not among them: FS-08 §7 calls an invalid display list an engine bug, exit 5,
    /// and reporting it as a bad path would hide the one failure the user cannot act on.
    /// </remarks>
    public static bool IsWriteFailure(Exception failure) =>
        failure is IOException or UnauthorizedAccessException;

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
