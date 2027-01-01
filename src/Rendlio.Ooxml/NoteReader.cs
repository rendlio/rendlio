using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the notes of a sheet that prints them (FS-01 §4.14): the texts out of its comments part, the box of each
/// out of its legacy drawing.
/// </summary>
/// <remarks>
/// A sheet whose <c>pageSetup/@cellComments</c> asks for none is never read: its parts stay unopened, as
/// <see cref="DetectOnlyParts"/> says of them. A part that cannot be read costs the page its notes and nothing else.
/// </remarks>
internal static class NoteReader
{
    private const string Threads = "http://schemas.microsoft.com/office/spreadsheetml/2018/threadedcomments";

    /// <summary>Reads the notes of one worksheet.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator; W1005 lands here.</param>
    /// <param name="budget">The cells of the workbook: a note counts as one.</param>
    /// <param name="texts">The reader of the workbook's strings.</param>
    /// <param name="sheetName">The sheet, for the report's locations.</param>
    /// <param name="worksheetPart">The name of the worksheet part.</param>
    /// <param name="plain">Whether they print in one font whatever their runs state, as they do at the end of a sheet.</param>
    /// <param name="boxes">The boxes of the sheet's legacy drawing by the cell each belongs to.</param>
    /// <returns>The notes by row and then by column, one for each cell: the first that names it.</returns>
    internal static IReadOnlyList<SheetNote> Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        UsedRangeBudget budget,
        RichTextReader texts,
        string sheetName,
        string worksheetPart,
        bool plain,
        IReadOnlyDictionary<CellRef, NoteBox> boxes)
    {
        var notes = new SortedDictionary<(int Row, int Column), RichText>();
        var threads = new HashSet<CellRef>();
        foreach (GraphPart one in graph.OfRole(PartRole.Comments))
        {
            if (one.Part is not { } part || !OpcPartName.Comparer.Equals(one.Source, worksheetPart))
            {
                continue;
            }

            Func<XmlReader, object?> parse = one.Type.EndsWith("/threadedComment", StringComparison.Ordinal)
                ? reader => ReadThreads(reader, governor, threads)
                : reader => ReadNotes(reader, budget, texts, sheetName, plain, notes);
            try
            {
                _ = PartReader.Read(package, governor, report, part, PartRequirement.Optional, parse);
            }
            catch (InvalidContainerException refused) when (refused.Fault.Code == ParseWarnings.MalformedRequiredPart)
            {
                // An encoding §1.4 does not honour ends the run for every other part. A note is not worth a workbook.
                report.Warn(ParseWarnings.MalformedOptionalPart, WarningSeverity.Warn, [part.Name]);
            }
        }

        return
        [
            .. notes.Select(note =>
            {
                var cell = new CellRef(note.Key.Row, note.Key.Column);
                return new SheetNote(cell, note.Value, threads.Contains(cell), boxes.GetValueOrDefault(cell));
            }),
        ];
    }

    private static SortedDictionary<(int Row, int Column), RichText>? ReadNotes(
        XmlReader reader,
        UsedRangeBudget budget,
        RichTextReader texts,
        string sheetName,
        bool plain,
        SortedDictionary<(int Row, int Column), RichText> notes)
    {
        if (!XmlChildren.MoveToRoot(reader, "comments"))
        {
            return null;
        }

        XmlChildren.Each(reader, list =>
        {
            if (list == "commentList")
            {
                XmlChildren.Each(reader, comment =>
                {
                    if (comment == "comment" && reader.GetAttribute("ref") is { } reference)
                    {
                        ReadNote(reader, reference);
                    }
                });
            }
        });
        return notes;

        void ReadNote(XmlReader note, string reference)
        {
            if (!TryCell(reference, out CellRef cell))
            {
                return;
            }

            budget.Commit(1);
            RichText text = RichText.Empty;
            XmlChildren.Each(note, child =>
            {
                if (child == "text")
                {
                    text = texts.ReadNote(note, plain, () => ReportLocation.ForCell(sheetName, cell.ToA1()));
                }
            });
            notes.TryAdd((cell.Row1, cell.Col1), Lines(text));
        }
    }

    /// <summary>The cells that have a threaded comment. For another program the sheet has a note there too, which says so.</summary>
    private static HashSet<CellRef> ReadThreads(XmlReader reader, ResourceGovernor governor, HashSet<CellRef> cells)
    {
        var entries = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && reader.LocalName == "threadedComment"
                && reader.NamespaceURI == Threads
                && TryCell(reader.GetAttribute("ref"), out CellRef cell))
            {
                entries.Advance();
                cells.Add(cell);
            }
        }

        return cells;
    }

    private static bool TryCell(string? reference, out CellRef cell)
    {
        cell = default;
        if (reference is null || A1Reference.TryParse(reference, out int column, out int row) != A1TokenKind.Cell)
        {
            return false;
        }

        cell = new CellRef(row, column);
        return true;
    }

    /// <summary>
    /// The text with one sign for the end of a line. In a cell the first of a carriage return and a line feed is a
    /// sign that nothing shows; in a note it ends the line too, alone and before a line feed (measured).
    /// </summary>
    private static RichText Lines(RichText text)
    {
        if (!text.Runs.Any(static run => run.Text.Contains('\r')))
        {
            return text;
        }

        var runs = new List<RichRun>(text.Runs.Count);
        bool returned = false;
        foreach (RichRun run in text.Runs)
        {
            // A run may end between the two.
            string rest = returned && run.Text.StartsWith('\n') ? run.Text[1..] : run.Text;
            returned = run.Text.Length > 0 ? run.Text.EndsWith('\r') : returned;
            runs.Add(run with { Text = rest.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n') });
        }

        return new RichText(runs);
    }
}
