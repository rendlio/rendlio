using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>The notes of a sheet as a list on pages of its own, behind the pages of the sheet (FS-03 §16.1).</summary>
/// <param name="Pages">The lines of each page.</param>
/// <param name="TextXPt">Where the texts begin, from the left margin; on a sheet that is read from the right, from the right one.</param>
/// <param name="LabelXPt">Where the words before them end, likewise.</param>
/// <param name="Scale">The sheet's scale.</param>
internal sealed record NoteList(IReadOnlyList<IReadOnlyList<NoteListLine>> Pages, double TextXPt, double LabelXPt, double Scale)
{
    private const string CellLabel = "Cell:";
    private const string NoteLabel = "Note:";

    /// <summary>Divides the notes of a sheet into pages.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="setup">Its page setup, with the final scale.</param>
    /// <param name="regions">What is printed of it.</param>
    /// <param name="text">The text of the notes.</param>
    /// <param name="hasFontOfNewWorkbook">Whether the labels are bold; they are regular else (<see cref="StyleTable.HasFontOfNewWorkbook"/>).</param>
    /// <param name="budget">The pages of the document, charged as each begins.</param>
    /// <returns>The pages, or <see langword="null"/> where there is no note to print.</returns>
    /// <exception cref="ResourceLimitException">The document has too many pages (W8113, exit 4).</exception>
    internal static NoteList? Plan(
        Sheet sheet,
        ResolvedPageSetup setup,
        SheetPrintRegions regions,
        NoteText text,
        bool hasFontOfNewWorkbook,
        PageBudget budget)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(budget);

        List<SheetNote> notes = [];
        foreach (SheetNote note in PrintedNotes.AtEnd(sheet))
        {
            // Each is compared with every print area, and a sheet may hold many of both.
            text.Checkpoint();
            if (IsPrinted(note.Cell, regions))
            {
                notes.Add(note);
            }
        }

        if (notes.Count == 0)
        {
            return null;
        }

        var location = ReportLocation.ForSheet(sheet.Name);
        double scale = setup.ScalePercent / 100.0;
        CellFont normal = Plain(text.Fonts.Normal);
        CellFont label = normal with { Key = normal.Key with { Bold = hasFontOfNewWorkbook } };
        StyledRun cellLabel = CellFonts.Run(CellLabel, label, colorOverride: null, props: null);
        StyledRun noteLabel = CellFonts.Run(NoteLabel, label, colorOverride: null, props: null);
        double blankPt = text.WidthPt(noteLabel with { Text = NoteLabel + " " }, scale, location)
            - text.WidthPt(noteLabel, scale, location);
        double textX = text.WidthPt(noteLabel with { Text = NoteLabel + " " }, scale, location) * scale;
        double available = (PageGeometry.PrintableWidthPt(setup) - textX) / scale;

        // A line stands on the page when it begins above the bottom margin, and one does on every page.
        double pitch = PitchPt(text, normal, scale, location);
        int room = (int)Math.Max(1.0, Math.Ceiling((PageGeometry.PrintableHeightPt(setup) - LayoutConstants.Eps) / pitch));

        List<List<NoteListLine>> pages = [];
        foreach (SheetNote note in notes)
        {
            // An empty line between two notes, which does not begin a page.
            if (pages.Count > 0 && pages[^1].Count < room)
            {
                pages[^1].Add(NoteListLine.Empty);
            }

            var own = ReportLocation.ForCell(sheet.Name, note.Cell.ToA1());
            Entry(cellLabel, note.Cell.ToA1(), own);
            string written = string.Concat(note.Text.Runs.Select(static run => run.Text));
            if (written.Length > 0)
            {
                // The blanks a note begins with are left out, those of its other lines are not.
                Entry(noteLabel, written.TrimStart(' '), own);
            }
        }

        return new NoteList(pages, textX, textX - (blankPt * scale), scale);

        // The word before the text stands beside its first line, and alone where the margins leave the text no room.
        void Entry(StyledRun word, string written, ReportLocation where)
        {
            if (available <= 0.0)
            {
                Add(new NoteListLine(word, null), where);
                return;
            }

            StyledRun? first = word;
            foreach (NoteLine line in text.Lines(RichText.Plain(written), normal, available, scale, where))
            {
                Add(new NoteListLine(first, line.Runs.Count == 0 ? null : line), where);
                first = null;
            }
        }

        void Add(NoteListLine line, ReportLocation where)
        {
            if (pages.Count == 0 || pages[^1].Count == room)
            {
                budget.Commit(1, where);
                pages.Add([]);
            }

            pages[^1].Add(line);
        }
    }

    /// <summary>One page of the list, as it is placed: it shows no cell, so its slice is empty.</summary>
    /// <param name="setup">The sheet's page setup.</param>
    /// <returns>The placement.</returns>
    internal static PagePlacement Placement(ResolvedPageSetup setup)
    {
        IrRect body = PageGeometry.BodyRect(setup);
        return new PagePlacement(
            new PageSlice(AreaIndex: 0, RowBand: 0, ColStrip: 0, R1: 1, R2: 0, C1: 1, C2: 0, TitleRows: false, TitleCols: false),
            ScaleFactor: setup.ScalePercent / 100.0,
            BlockWidthPt: body.W,
            BlockHeightPt: body.H,
            OriginXPt: body.X,
            OriginYPt: body.Y);
    }

    /// <summary>Draws one page of the list.</summary>
    /// <param name="page">The page, counted from 0.</param>
    /// <param name="sheet">The sheet.</param>
    /// <param name="setup">Its page setup.</param>
    /// <param name="text">The text of the notes.</param>
    /// <returns>The ops, in page coordinates.</returns>
    internal IReadOnlyList<IrOp> Page(int page, Sheet sheet, ResolvedPageSetup setup, NoteText text)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(text);

        var location = ReportLocation.ForSheet(sheet.Name);
        CellFont normal = Plain(text.Fonts.Normal);
        double pitch = PitchPt(text, normal, Scale, location);
        double ascent = AscentPt(text, normal, Scale, location);
        IReadOnlyList<NoteListLine> lines = Pages[page];
        bool mirrored = sheet.RightToLeft;

        List<NoteLine> labels = [];
        List<NoteLine> texts = [];
        List<int> labelled = [];
        List<int> written = [];
        for (int at = 0; at < lines.Count; at++)
        {
            if (lines[at].Label is { } label)
            {
                labels.Add(new NoteLine([label], [CellFonts.Decoration(normal, props: null)], label));
                labelled.Add(at);
            }

            if (lines[at].Text is { } line)
            {
                texts.Add(line);
                written.Add(at);
            }
        }

        // Line by line, the word before the text first, as it is read.
        var rows = new IReadOnlyList<IrOp>?[2 * lines.Count];
        Place(labels, labelled, before: 0, mirrored ? ContentEdge.Left : ContentEdge.Right, LabelXPt, toRight: mirrored);
        Place(texts, written, before: 1, mirrored ? ContentEdge.Right : ContentEdge.Left, TextXPt, toRight: !mirrored);
        return [.. rows.SelectMany(static row => row ?? [])];

        // A text runs away from its edge: to the right of it, or to the left.
        void Place(List<NoteLine> some, List<int> at, int before, ContentEdge edge, double fromMargin, bool toRight)
        {
            if (some.Count == 0)
            {
                return;
            }

            IReadOnlyList<DrawnLine> drawn = text.Draw(some, edge, Scale, location, page == 0 ? CellOccasion.First : CellOccasion.Repeat);
            double x = mirrored ? setup.PaperWPt - setup.Margins.Right - fromMargin : setup.Margins.Left + fromMargin;
            for (int one = 0; one < drawn.Count; one++)
            {
                double pen = toRight ? x : x - (drawn[one].WidthPt * Scale);
                double baseline = setup.Margins.Top + ascent + (at[one] * pitch);
                rows[(2 * at[one]) + before] =
                [
                    .. drawn[one].Ops
                        .Select(op => PageContent.Place(op, pen, baseline, Scale))
                        .Select(op => sheet.InBlackAndWhite ? BlackAndWhite.Ink(op) : op),
                ];
            }
        }
    }

    /// <summary>§16.1: with a print area only the notes of its cells, and without one all of them.</summary>
    /// <remarks>
    /// The area as the file states it: one of whole columns prints the notes below its content too, and one without
    /// any content prints them alone.
    /// </remarks>
    internal static bool IsPrinted(CellRef cell, SheetPrintRegions regions) =>
        regions.Stated.Count == 0
        || regions.Stated.Any(area => cell.Row1 >= area.From.Row1 && cell.Row1 <= area.To.Row1
            && cell.Col1 >= area.From.Col1 && cell.Col1 <= area.To.Col1);

    // The list is written in the Normal style's font. Struck through it is so here too, but the lines under it Excel
    // paints white.
    private static CellFont Plain(CellFont normal) =>
        normal with { VertAlign = VertAlignKind.Baseline, Underline = UnderlineKind.None };

    private static double PitchPt(NoteText text, CellFont font, double scale, ReportLocation location) =>
        Measures(text, font, location).PrintedLinePx(font.SizePt * scale) * PrintedGrid.PrinterPixelPt;

    private static double AscentPt(NoteText text, CellFont font, double scale, ReportLocation location) =>
        (Measures(text, font, location).PrintedUpPx(font.SizePt * scale) - LineReach.PaddingPx) * PrintedGrid.PrinterPixelPt;

    private static ExcelFont Measures(NoteText text, CellFont font, ReportLocation location) =>
        text.Measures(CellFonts.Run(string.Empty, font, colorOverride: null, props: null), location);
}

/// <summary>One line of the list.</summary>
/// <param name="Label">The word before the text, or <see langword="null"/>.</param>
/// <param name="Text">The text, or <see langword="null"/>.</param>
internal sealed record NoteListLine(StyledRun? Label, NoteLine? Text)
{
    /// <summary>The line between two notes.</summary>
    internal static NoteListLine Empty { get; } = new(null, null);
}
