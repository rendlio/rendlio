using System.Globalization;
using System.IO.Compression;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §16 beyond the two workbooks Excel printed (<see cref="NotesFixtureTests"/>): what the report says of a note that
/// is not printed as in Excel, and what a workbook made to hurt gets.
/// </summary>
public sealed class PrintedNotesTests
{
    /// <summary>The first font is Calibri here, and Aptos Narrow in the other workbook.</summary>
    private static readonly byte[] Workbook = File.ReadAllBytes(RepoPaths.File("spec/fixtures/LAY/notes-as-displayed/input.xlsx"));

    private static readonly NoteBox Plain = new(
        Anchor(2, 1, 4, 5),
        Printed: true,
        Order: 1,
        Rgba.White,
        new NoteBoxLine(Rgba.Black, 0.75, null),
        Rgba.Black,
        Shadow: null,
        HorizontalAlignment.Left,
        VerticalAlignment.Top,
        Margins: null,
        Constructs: []);

    /// <summary>
    /// §16.1: <c>Cell:</c> and <c>Note:</c> are bold in a new workbook alone, and regular in every other one, also where
    /// its first font is bold and the texts are. Struck through they all are if that is, but the lines under it are not seen.
    /// </summary>
    /// <param name="look">What the first font states besides.</param>
    /// <param name="weight">The weight of the texts.</param>
    /// <param name="lines">How many lines there are through the four texts, or under them; the header has lines of its own.</param>
    [Theory]
    [InlineData("", 400, 0)]
    [InlineData("<b/><u/>", 700, 0)]
    [InlineData("<strike/>", 400, 4)]
    public void The_words_before_the_notes_are_regular_and_the_texts_have_the_first_font(string look, int weight, int lines)
    {
        (LayoutResult ours, _) = Lay(WithFirstFont(look), NotePrinting.AtEnd, static sheet => sheet, Note("A1", "one"));

        Texts(Last(ours)).Select(text => (text.Unicode, (int)ours.Ir.Fonts.Single(font => font.Id == text.FontId).Weight))
            .ShouldBe([("Cell:", 400), ("A1", weight), ("Note:", 400), ("one", weight)]);
        Last(ours).Ops.OfType<IrFillRectOp>().Count(static fill => fill.Rect is { H: < 2.0, Y: > 54.0 }).ShouldBe(lines);
    }

    /// <summary>
    /// §5.5: the words of a note are black on a sheet in black and white, at the end of it and in a box, with the lines
    /// under and through them. The box itself keeps its colours.
    /// </summary>
    /// <param name="blackAndWhite">Whether the sheet asks for it.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_words_of_a_note_are_black_in_black_and_white(bool blackAndWhite)
    {
        uint red = Rgba.FromRgb(255, 0, 0).Value;
        uint words = blackAndWhite ? Rgba.Black.Value : red;
        Sheet Asked(Sheet sheet) => Asking(sheet, setup => setup with { BlackAndWhite = blackAndWhite });

        (LayoutResult atEnd, _) = Lay(WithFirstFont("<strike/><color rgb=\"FFFF0000\"/>"), NotePrinting.AtEnd, Asked, Note("A1", "one"));
        Texts(Last(atEnd)).Select(static text => text.Rgba).ShouldBe([words, words, words, words]);
        Last(atEnd).Ops.OfType<IrFillRectOp>().Where(static fill => fill.Rect is { H: < 2.0, Y: > 54.0 }).Select(static fill => fill.Rgba)
            .ShouldBe([words, words, words, words]);

        NoteBox box = Plain with
        {
            Anchor = Anchor(4, 3, 6, 7),
            Fill = Rgba.FromRgb(255, 255, 0),
            Line = new NoteBoxLine(Rgba.FromRgb(0, 0, 255), 0.75, null),
            ArrowColor = Rgba.FromRgb(0, 255, 0),
            Shadow = new NoteBoxShadow(Rgba.FromRgb(0, 255, 255), 2.0, 2.0, IsObscured: false),
        };
        var underlined = new RichText(
            [new RichRun("note", new RunProperties(null, null, null, null, UnderlineKind.Single, null, null, Rgba.FromRgb(255, 0, 0), null))]);
        (LayoutResult shown, _) = Lay(NotePrinting.AsDisplayed, Asked, Note("A1", string.Empty) with { Text = underlined, Box = box });
        IrOp[] ops = [.. shown.Ir.Pages[0].Ops];
        int at = Array.FindIndex(ops, static op => op is IrTextOp { Unicode: "note" });
        ((IrTextOp)ops[at]).Rgba.ShouldBe(words);
        ops.Skip(at).OfType<IrFillRectOp>().Select(static line => line.Rgba).ShouldBe([words]);
        ops.Take(at).OfType<IrStrokePathOp>().ShouldContain(stroke => stroke.Rgba == box.Line!.Color.Value);
        uint[] filled = [.. ops.Take(at).OfType<IrFillRectOp>().Select(static fill => fill.Rgba)];
        filled.ShouldContain(box.Fill!.Value.Value);
        filled.ShouldContain(box.Shadow!.Color.Value);
        ops.Take(at).OfType<IrFillPathOp>().Select(static head => head.Rgba).ShouldContain(box.ArrowColor.Value);
    }

    /// <summary>§16.2: a draft leaves the boxes out, and their pages stay: one behind the cells, and the only one of a sheet.</summary>
    [Fact]
    public void A_box_left_out_of_a_draft_keeps_its_page()
    {
        static Sheet Draft(Sheet sheet) => Asking(sheet, static setup => setup with { Draft = true });
        static Sheet Empty(Sheet sheet) => Draft(sheet) with { Rows = [] };
        SheetNote far = Note("A1", "far") with { Box = Plain with { Anchor = Anchor(2, 200, 4, 204) } };

        (LayoutResult drawn, _) = Lay(NotePrinting.AsDisplayed, far);
        (LayoutResult draft, CompatibilityReport said) = Lay(NotePrinting.AsDisplayed, Draft, far);

        drawn.PageMaps[0].PageCount.ShouldBeGreaterThan(1);
        draft.PageMaps[0].PageCount.ShouldBe(drawn.PageMaps[0].PageCount);
        draft.Ir.Pages.Take(draft.PageMaps[0].PageCount).SelectMany(static page => page.Ops.OfType<IrTextOp>()).ShouldNotContain(static text => text.Unicode == "far");
        said.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.CellCommentsNotSupported);

        (LayoutResult alone, said) = Lay(NotePrinting.AsDisplayed, Empty, far with { Box = Plain });
        alone.PageMaps[0].PageCount.ShouldBe(1);
        alone.Ir.Pages[0].Ops.OfType<IrStrokePathOp>().ShouldBeEmpty();
        said.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.SheetHasNoPrintableContent);
    }

    /// <summary>§12: the header lies under the box of a note, and the footer over it, as the sheet's cells and the box do.</summary>
    [Fact]
    public void A_box_lies_over_the_header_and_the_cells_and_under_the_footer()
    {
        (LayoutResult ours, _) = Lay(
            NotePrinting.AsDisplayed,
            static sheet => sheet with
            {
                Print = sheet.Print! with { HeaderFooter = new HeaderFooter(null, null, null, null, "&Lheader", "&Lfooter", null, null, null, null) },
            },
            Note("A1", "note") with { Box = Plain });

        IrOp[] ops = [.. ours.Ir.Pages[0].Ops];
        int At(string text) => Array.FindIndex(ops, op => op is IrTextOp written && written.Unicode == text);
        int box = Array.FindIndex(ops, static op => op is IrStrokePathOp);
        int lastCell = Array.FindLastIndex(ops, static op => op is IrTextOp { Unicode: not ("note" or "footer") });

        At("header").ShouldBeInRange(0, lastCell - 1);
        lastCell.ShouldBeLessThan(box);
        box.ShouldBeLessThan(At("note"));
        At("note").ShouldBeLessThan(At("footer"));

        // Outside the clip of the sheet: a box is cut by the paper alone.
        ops.Take(box).Count(static op => op is IrSaveOp).ShouldBe(ops.Take(box).Count(static op => op is IrRestoreOp));
    }

    /// <summary>
    /// A sheet with a hundred thousand notes ends at the deadline, and not when all of them are divided into lines or, one
    /// by one, compared with a thousand print areas.
    /// </summary>
    [Fact]
    public void Every_note_asks_the_deadline_before_it_costs_time()
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Parse(Workbook);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var stage = TextStage.Create(report);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults with { Timeout = TimeSpan.FromTicks(1) }, CancellationToken.None);
        LayoutInputs inputs = LayoutEngineRun.Inputs(parse, Workbook, stage) with { Governor = governor };
        var fonts = new CellFonts(inputs.Styles, inputs.Fonts, inputs.NormalFace, inputs.NormalSizePt);
        var text = new NoteText(inputs, fonts, report);

        Should.Throw<ResourceLimitException>(() => text.Lines(RichText.Plain("a"), fonts.Normal, 100.0, 1.0, ReportLocation.ForSheet("sides")));

        Sheet sheet = Ask(parse.Workbook.Sheets[0], NotePrinting.AtEnd, [Note("B2", "outside the print area")]);
        SheetPrintRegions regions = SheetPrintRegions.None with { Stated = [new CellRange(new CellRef(4, 4), new CellRef(5, 5))] };
        Should.Throw<ResourceLimitException>(() =>
            NoteList.Plan(sheet, PageSetupResolver.Resolve(sheet, report), regions, text, hasFontOfNewWorkbook: false, new PageBudget(10)));
    }

    /// <summary>§16: Excel prints a threaded comment with names and the time of this computer, and never as displayed.</summary>
    [Fact]
    public void A_threaded_comment_is_reported_at_the_end_and_is_nothing_as_displayed()
    {
        SheetNote threaded = Note("B2", "[Threaded comment]") with { IsThreaded = true, Box = Plain };

        (LayoutResult atEnd, CompatibilityReport said) = Lay(NotePrinting.AtEnd, threaded, Note("A1", "a note"));
        FeatureEntry entry = said.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(PageSetupResolver.ThreadedCommentDetail);
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe("B2");
        said.Warnings.Count(static warning => warning.Code == LayoutWarnings.CellCommentsNotSupported).ShouldBe(1);
        Texts(Last(atEnd)).Select(static text => text.Unicode).ShouldBe(["Cell:", "A1", "Note:", "a note"]);

        (LayoutResult shown, CompatibilityReport silent) = Lay(NotePrinting.AsDisplayed, threaded);
        silent.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Unsupported).ShouldBeNull();
        silent.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.CellCommentsNotSupported);
        shown.Ir.Pages[0].Ops.OfType<IrStrokePathOp>().ShouldBeEmpty();
    }

    /// <summary>§16.2: a box whose place the file does not state is not printed, and one that states more than is drawn is reported.</summary>
    [Fact]
    public void A_box_that_is_not_drawn_as_in_Excel_is_said_at_its_cell()
    {
        (LayoutResult ours, CompatibilityReport said) = Lay(
            NotePrinting.AsDisplayed,
            Note("B2", "nowhere") with { Box = Plain with { Anchor = null } },
            Note("C3", "an oval") with { Box = Plain with { Constructs = ["oval", "x:TextHAlign"] } },
            Note("D4", "an oval that is not shown") with { Box = Plain with { Printed = false, Constructs = ["oval"] } });

        FeatureEntry lost = said.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Unsupported).ShouldNotBeNull();
        (lost.Count, lost.Detail).ShouldBe((1, PageSetupResolver.NoteWithoutPlaceDetail));
        lost.Locations.ShouldHaveSingleItem().Ref.ShouldBe("B2");
        FeatureEntry other = said.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Approximated).ShouldNotBeNull();
        (other.Count, other.Detail).ShouldBe((1, PageSetupResolver.NoteBoxDetail + "oval, x:TextHAlign"));
        other.Locations.ShouldHaveSingleItem().Ref.ShouldBe("C3");
        said.Warnings.Single(static warning => warning.Code == LayoutWarnings.CellCommentsNotSupported).Message
            .ShouldBe("cellComments='asDisplayed': not every note is printed as in Excel");
        ours.Ir.Pages[0].Ops.OfType<IrStrokePathOp>().Count().ShouldBe(1);
    }

    /// <summary>§16.2: a box whose margins leave its text no room is printed without the text (measured).</summary>
    [Theory]
    [InlineData(40.0, 20.0, true)]
    [InlineData(60.0, 0.0, false)]
    [InlineData(0.0, 40.0, false)]
    public void A_box_prints_its_text_only_where_its_margins_leave_room(double beside, double above, bool printed)
    {
        (LayoutResult ours, _) = Lay(
            NotePrinting.AsDisplayed, Note("B2", "i") with { Box = Plain with { Margins = new NoteBoxMargins(beside, above, beside, above) } });

        IrPage page = ours.Ir.Pages[0];
        page.Ops.OfType<IrStrokePathOp>().Count().ShouldBe(1);
        Texts(page).Any(static text => text.Unicode == "i").ShouldBe(printed);
    }

    /// <summary>
    /// §16.2: a box stands on the pages of which it takes a cell, a hidden one too, and the row or the column at whose edge
    /// it ends is none of them. One whose corners stand the wrong way round is not printed. Each case but
    /// the last, which lies behind the end of a sheet, was printed by Excel, in rows and in columns. The page ends behind the
    /// fourth.
    /// </summary>
    /// <param name="from">The row, or the column, in which the box begins.</param>
    /// <param name="into">How many pixels into it.</param>
    /// <param name="to">The one in which it ends.</param>
    /// <param name="beyond">How many pixels into that.</param>
    /// <param name="hidden">The first that is hidden; 0 for none.</param>
    /// <param name="last">The last that is.</param>
    /// <param name="first">Whether the box stands on the first page.</param>
    /// <param name="second">Whether it stands on the second.</param>
    [Theory]
    [InlineData(2, 0, 5, 0, 0, 0, true, false)]
    [InlineData(5, 0, 7, 0, 0, 0, false, true)]
    [InlineData(4, 900, 7, 0, 0, 0, true, true)]
    [InlineData(4, 5, 7, 0, 4, 4, true, true)]
    [InlineData(4, 0, 7, 0, 4, 4, true, true)]
    [InlineData(2, 0, 4, 5, 4, 4, true, false)]
    [InlineData(2, 0, 5, 5, 5, 6, true, true)]
    [InlineData(2, 0, 5, 0, 5, 6, true, false)]
    [InlineData(2, 0, 6, 0, 5, 6, true, true)]
    [InlineData(7, 0, 2, 0, 0, 0, false, false)]
    [InlineData(2_000_000, 0, 2_000_000, 900, 0, 0, false, false)]
    public void A_box_stands_on_the_pages_whose_cells_it_takes(int from, int into, int to, int beyond, int hidden, int last, bool first, bool second)
    {
        foreach (bool across in new[] { false, true })
        {
            const int Pixel = 9_525;
            DrawingAnchorCell begin = across ? new(from, into * Pixel, 2, 0) : new(2, 0, from, into * Pixel);
            DrawingAnchorCell end = across ? new(to, beyond * Pixel, 4, 0) : new(4, 0, to, beyond * Pixel);
            PageBreak[] after = [new PageBreak(Id: 4, Min: 0, Max: 16383, Manual: true)];

            (LayoutResult ours, _) = Lay(
                NotePrinting.AsDisplayed,
                sheet => sheet with
                {
                    Columns = across && hidden > 0 ? [new ColumnSpan(hidden, last, 9.0, Hidden: true, CustomWidth: true, StyleXf: null, OutlineLevel: 0)] : [],
                    Rows = across || hidden == 0 ? sheet.Rows :
                    [
                        .. sheet.Rows.Where(row => row.Index1 < hidden || row.Index1 > last),
                        .. Enumerable.Range(hidden, last - hidden + 1).Select(static row => new Row(row, null, Hidden: true, false, 0, false, 0, [])),
                    ],
                    Print = sheet.Print! with { RowBreaks = across ? [] : after, ColumnBreaks = across ? after : [] },
                },
                Note("A1", "i") with { Box = Plain with { Anchor = Anchor(1, 1, 1, 1) with { From = begin, To = end } } });

            ours.Ir.Pages.Take(2).Select(static page => page.Ops.OfType<IrStrokePathOp>().Count()).ShouldBe([first ? 1 : 0, second ? 1 : 0], $"across: {across}");
        }
    }

    /// <summary>§16.1: a sheet with nothing but a threaded comment prints nothing here, and says that it has no page.</summary>
    [Fact]
    public void A_sheet_has_pages_for_the_notes_that_are_printed_and_for_no_other()
    {
        static Sheet Empty(Sheet sheet) => sheet with { Rows = [] };
        SheetNote note = Note("B2", "alone");

        (LayoutResult ours, CompatibilityReport said) = Lay(NotePrinting.AtEnd, Empty, note);
        ours.PageMaps[0].PageCount.ShouldBe(1);
        said.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.SheetHasNoPrintableContent);

        (ours, said) = Lay(NotePrinting.AtEnd, Empty, note with { IsThreaded = true });
        ours.PageMaps[0].PageCount.ShouldBe(0);
        said.Warnings.ShouldContain(static warning => warning.Code == LayoutWarnings.SheetHasNoPrintableContent);
    }

    /// <summary>
    /// The pages of the notes count against the pages a document may have, before their lines are kept: a note may have as
    /// many lines as letters.
    /// </summary>
    [Fact]
    public void The_pages_of_the_notes_count_against_the_limit()
    {
        SheetNote[] notes = [.. Enumerable.Range(1, 40).Select(static row => Note($"A{row}", new string('\n', 32_000)))];

        Should.Throw<ResourceLimitException>(() => Lay(NotePrinting.AtEnd, notes)).Kind.ShouldBe(LimitKind.Pages);
    }

    /// <summary>Numbers out of a file that was made to hurt: the pages come out, and none of their numbers is infinite.</summary>
    [Theory]
    [InlineData(1, 1, 300, 3_000, 0.75, 2.0)]
    [InlineData(1, 1, 1, 1, 0.75, 2.0)]
    [InlineData(4, 5, 2, 1, 0.75, 2.0)]
    [InlineData(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, 0.75, 2.0)]
    [InlineData(2, 1, 4, 5, 1_000_000.0, 1_000_000.0)]
    [InlineData(2, 1, 4, 5, 0.0, -1_000_000.0)]
    public void A_box_of_any_size_ends_in_a_page_of_finite_numbers(int left, int top, int right, int bottom, double width, double shadow)
    {
        NoteBox box = Plain with
        {
            Anchor = Anchor(left, top, right, bottom),
            Line = new NoteBoxLine(Rgba.Black, width, [100.0, 1.0]),
            Shadow = new NoteBoxShadow(Rgba.Black, shadow, shadow, IsObscured: true),
        };

        (LayoutResult ours, _) = Lay(
            NotePrinting.AsDisplayed,
            static sheet => sheet with { Print = sheet.Print! with { FitToPage = true, PageSetup = sheet.Print.PageSetup! with { FitToWidth = 1, FitToHeight = 1 } } },
            Note("B2", string.Concat(Enumerable.Repeat("words ", 1_000))) with { Box = box });

        ours.Ir.Pages.SelectMany(static page => page.Ops).ShouldAllBe(static op => IsFinite(op));
    }

    [Theory]
    [InlineData(8.0, 8.0, 0.75, 0.75)]
    [InlineData(0.7, 0.7, 11.0, 11.0)]
    public void Margins_that_leave_no_room_leave_the_notes_a_line_a_page_at_least(double left, double right, double top, double bottom)
    {
        (LayoutResult ours, _) = Lay(
            NotePrinting.AtEnd,
            sheet => sheet with { Rows = [], Print = sheet.Print! with { PageMargins = sheet.Print.PageMargins! with { Left = left, Right = right, Top = top, Bottom = bottom } } },
            Note("B2", "one"));

        ours.PageMaps[0].PageCount.ShouldBeInRange(0, 2);
        ours.Ir.Pages.SelectMany(static page => page.Ops).ShouldAllBe(static op => IsFinite(op));
    }

    private static bool IsFinite(IrOp op) => op switch
    {
        IrTextOp text => double.IsFinite(text.XPt) && double.IsFinite(text.YBaselinePt) && double.IsFinite(text.SizePt),
        IrFillRectOp fill => double.IsFinite(fill.Rect.X + fill.Rect.Y + fill.Rect.W + fill.Rect.H),
        IrClipRectOp clip => double.IsFinite(clip.Rect.X + clip.Rect.Y + clip.Rect.W + clip.Rect.H) && clip.Rect is { W: >= 0.0, H: >= 0.0 },
        IrLineOp line => double.IsFinite(line.X1 + line.Y1 + line.X2 + line.Y2),
        IrFillPathOp path => path.Path.All(static segment => segment.Args.All(double.IsFinite)),
        IrStrokePathOp path => double.IsFinite(path.WidthPt) && path.Path.All(static segment => segment.Args.All(double.IsFinite)),
        _ => true,
    };

    /// <summary>The last page of the first sheet, on which its notes stand.</summary>
    private static IrPage Last(LayoutResult ours) => ours.Ir.Pages[ours.PageMaps[0].PageCount - 1];

    private static IEnumerable<IrTextOp> Texts(IrPage page) =>
        page.Ops.OfType<IrTextOp>().Where(static text => !text.Unicode.Contains('/', StringComparison.Ordinal));

    private static DrawingAnchor Anchor(int left, int top, int right, int bottom) => new(
        DrawingAnchorKind.TwoCell,
        new DrawingAnchorCell(left, 0, top, 0),
        new DrawingAnchorCell(right, 0, bottom, 0),
        Position: null,
        Extent: null);

    private static SheetNote Note(string cell, string text) => new(
        new CellRef(int.Parse(cell[1..], CultureInfo.InvariantCulture), cell[0] - 'A' + 1), RichText.Plain(text), IsThreaded: false, Box: null);

    private static Sheet Asking(Func<Sheet, Sheet> change, NotePrinting mode, SheetNote[] notes)
    {
        Sheet sheet = LayoutFixtureRun.Parse(Workbook).Workbook.Sheets[0];
        return change(Ask(sheet, mode, notes));
    }

    private static Sheet Asking(Sheet sheet, Func<PageSetup, PageSetup> change) =>
        sheet with { Print = sheet.Print! with { PageSetup = change(sheet.Print.PageSetup!) } };

    private static Sheet Ask(Sheet sheet, NotePrinting mode, SheetNote[] notes) => sheet with
    {
        Notes = notes,
        Print = sheet.Print! with
        {
            PageSetup = sheet.Print.PageSetup! with
            {
                CellComments = mode switch { NotePrinting.AtEnd => "atEnd", NotePrinting.AsDisplayed => "asDisplayed", _ => null },
            },
        },
    };

    private static (LayoutResult Ours, CompatibilityReport Report) Lay(NotePrinting mode, params SheetNote[] notes) =>
        Lay(mode, static sheet => sheet, notes);

    /// <summary>The first sheet of the workbook with other notes, and what the report says of all its sheets.</summary>
    private static (LayoutResult Ours, CompatibilityReport Report) Lay(NotePrinting mode, Func<Sheet, Sheet> change, params SheetNote[] notes) =>
        Lay(Workbook, mode, change, notes);

    private static (LayoutResult Ours, CompatibilityReport Report) Lay(
        byte[] workbook, NotePrinting mode, Func<Sheet, Sheet> change, params SheetNote[] notes)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        LayoutResult ours = PrintedGridFixtureTests.Lay(workbook, report, sheet => change(Ask(sheet, mode, notes)));
        return (ours, LayoutReport.Seal(report));
    }

    /// <summary>The workbook, whose first font states something more.</summary>
    private static byte[] WithFirstFont(string look)
    {
        using var copy = new MemoryStream();
        copy.Write(Workbook);
        using (var package = new ZipArchive(copy, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry part = package.GetEntry("xl/styles.xml").ShouldNotBeNull();
            string styles;
            using (var reader = new StreamReader(part.Open()))
            {
                styles = reader.ReadToEnd();
            }

            part.Delete();
            int first = styles.IndexOf("<font>", StringComparison.Ordinal) + "<font>".Length;
            using var writer = new StreamWriter(package.CreateEntry("xl/styles.xml").Open());
            writer.Write(styles.Insert(first, look));
        }

        return copy.ToArray();
    }
}
