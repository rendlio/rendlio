using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>Which notes of a sheet are printed, and how (FS-03 §16).</summary>
internal static class PrintedNotes
{
    /// <summary>What the sheet's page setup asks for.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>The mode.</returns>
    internal static NotePrinting Mode(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return sheet.Print?.PageSetup?.Notes ?? NotePrinting.None;
    }

    /// <summary>§16.1: the notes for the pages at the end, before the print areas are asked.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>
    /// Every note, hidden ones and those of hidden cells too, but for the threaded comments: Excel prints those with the
    /// name of who wrote them and the local time.
    /// </returns>
    internal static IEnumerable<SheetNote> AtEnd(Sheet sheet) => Mode(sheet) == NotePrinting.AtEnd
        ? sheet.Notes.Where(static note => !note.IsThreaded)
        : [];

    /// <summary>§16.2: the notes that are shown on the sheet and print there, each with its box, the lowest first.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>The notes; none in a draft (§5.5), and never a threaded comment, which Excel does not show on a sheet.</returns>
    internal static IReadOnlyList<ShownNote> Shown(Sheet sheet) => sheet.PrintsDrawings ? Placed(sheet) : [];

    /// <summary>§16.2: the notes whose boxes widen the printed range: those of <see cref="Shown"/>, and the same in a draft.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>The notes, as <see cref="Shown"/> has them.</returns>
    internal static IReadOnlyList<ShownNote> Placed(Sheet sheet) =>
        Mode(sheet) == NotePrinting.AsDisplayed
            ?
            [
                .. sheet.Notes
                    .Where(static note => !note.IsThreaded && note.Box is { Printed: true, Anchor: not null })
                    .Select(static note => new ShownNote(note, note.Box!, note.Box!.Anchor!))
                    .OrderBy(static note => note.Box.Order),
            ]
            : [];
}

/// <summary>A note that is printed where it stands on the sheet.</summary>
/// <param name="Note">The note.</param>
/// <param name="Box">Its box.</param>
/// <param name="Anchor">Where the box stands.</param>
internal sealed record ShownNote(SheetNote Note, NoteBox Box, DrawingAnchor Anchor);
