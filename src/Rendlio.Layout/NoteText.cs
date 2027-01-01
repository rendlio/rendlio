using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// The text of the notes (FS-03 §16): divided into lines as the text of a cell is, and drawn with the widths Excel
/// gives its letters.
/// </summary>
/// <remarks>One instance per conversion, like the shaper it writes through.</remarks>
internal sealed class NoteText
{
    private readonly TextShaper _shaper;
    private readonly ExcelTextWidths _widths;
    private readonly TextDecorator _decorator;
    private readonly ResourceGovernor? _governor;

    /// <summary>Binds the text to a conversion.</summary>
    /// <param name="inputs">The conversion's inputs.</param>
    /// <param name="fonts">The workbook's fonts.</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal NoteText(LayoutInputs inputs, CellFonts fonts, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(report);

        Fonts = fonts;
        _shaper = inputs.Shaper;
        _widths = new ExcelTextWidths(fonts, _shaper);
        _decorator = new TextDecorator(report);
        _governor = inputs.Governor;
    }

    /// <summary>The workbook's fonts.</summary>
    internal CellFonts Fonts { get; }

    /// <summary>Divides a text into lines.</summary>
    /// <param name="text">The text; a line feed ends a line.</param>
    /// <param name="font">The font of a run that states none.</param>
    /// <param name="availablePt">How wide a line may be, in points at 100 %.</param>
    /// <param name="scale">The scale the letters are measured at.</param>
    /// <param name="location">The cell of the note.</param>
    /// <returns>The lines, at least one; a line may be empty.</returns>
    internal IReadOnlyList<NoteLine> Lines(RichText text, CellFont font, double availablePt, double scale, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);

        // A sheet may hold a hundred thousand notes.
        Checkpoint();
        PrintedText printed = Printed(scale, location);
        List<StyledRun> runs = [.. text.Runs.Select(run => CellFonts.Run(run.Text, font, colorOverride: null, run.Props))];
        List<List<StyledRun>> divided = CellLines.Lines(
            runs,
            new LineFill(availablePt, line => printed.WidthPt(line) + printed.HiddenPt(line), Cell: true),
            LineShare.None,
            out _,
            out List<List<int>> sources,
            out List<StyledRun?> feeds);

        List<NoteLine> lines = new(divided.Count);
        StyledRun before = runs.Count > 0 ? runs[0] : CellFonts.Run(string.Empty, font, colorOverride: null, props: null);
        for (int at = 0; at < divided.Count; at++)
        {
            List<int> from = sources[at];
            IReadOnlyList<StyledRun> shown = PrintedText.TabsApart(
                [.. divided[at].Select(static run => run with { Text = run.Text.Replace(CellLines.SoftHyphen, '-') })],
                out IReadOnlyList<int> cut);
            before = feeds[at] ?? (shown.Count > 0 ? shown[^1] : before);
            lines.Add(new NoteLine(
                shown,
                [.. cut.Select(run => CellFonts.Decoration(font, text.Runs[from[run]].Props))],
                before));
        }

        return lines;
    }

    /// <summary>Asks whether the conversion may go on.</summary>
    /// <exception cref="ResourceLimitException">It has used up its time or its memory.</exception>
    /// <exception cref="OperationCanceledException">It was called off.</exception>
    internal void Checkpoint() => _governor?.Checkpoint(PipelineStage.Layout);

    /// <summary>The width of a text in one line, in points at 100 %.</summary>
    /// <param name="run">The text.</param>
    /// <param name="scale">The scale the letters are measured at.</param>
    /// <param name="location">Where it stands.</param>
    /// <returns>The width.</returns>
    internal double WidthPt(StyledRun run, double scale, ReportLocation location) => Printed(scale, location).WidthPt([run]);

    /// <summary>The ops of some lines, each with its pen at the origin and its baseline at nought.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="edge">Where they are aligned.</param>
    /// <param name="scale">The scale the letters are measured at.</param>
    /// <param name="location">The cell of the note, or the sheet.</param>
    /// <param name="occasion">Whether they are drawn for the first time.</param>
    /// <returns>Each line's ops and its width, in points at 100 %.</returns>
    internal IReadOnlyList<DrawnLine> Draw(
        IReadOnlyList<NoteLine> lines,
        ContentEdge edge,
        double scale,
        ReportLocation location,
        CellOccasion occasion)
    {
        ArgumentNullException.ThrowIfNull(lines);

        PrintedText printed = Printed(scale, location);
        ShapedCell shaped = printed.Shape([.. lines.Select(static line => line.Runs)], occasion, edge);
        if (!lines.Any(static line => line.Decorations.Any(static decoration => decoration.Draws)))
        {
            return [.. shaped.Lines.Select((line, at) => new DrawnLine(line.Ops, line.AdvancePt, BlanksPt(lines[at].Runs)))];
        }

        IReadOnlyList<IReadOnlyList<IrOp>> decorated = _decorator.DecorateCell(
            [.. lines.Select((line, at) => new DecoratedSegment(shaped.Lines[at], line.Decorations, CellContentSpan.Unavailable))],
            location,
            occasion);
        return [.. decorated.Select((ops, at) => new DrawnLine(ops, shaped.Lines[at].AdvancePt, BlanksPt(lines[at].Runs)))];

        double BlanksPt(IReadOnlyList<StyledRun> line)
        {
            double width = 0.0;
            for (int run = line.Count - 1; run >= 0; run--)
            {
                string kept = line[run].Text.TrimEnd(' ');
                if (kept.Length < line[run].Text.Length)
                {
                    width += printed.WidthPt([line[run]]) - printed.WidthPt([line[run] with { Text = kept }]);
                }

                if (kept.Length > 0)
                {
                    break;
                }
            }

            return width;
        }
    }

    /// <summary>A run's font as Excel measures it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="location">Where it stands.</param>
    /// <returns>Its measures.</returns>
    internal ExcelFont Measures(StyledRun run, ReportLocation location) => Fonts.ExcelOf(Fonts.Resolve(run.Font, location));

    private PrintedText Printed(double scale, ReportLocation location) => new(_shaper, Fonts, _widths, scale, location);
}

/// <summary>One line of a note.</summary>
/// <param name="Runs">Its runs; none for an empty line.</param>
/// <param name="Decorations">What each run asks for below and through it.</param>
/// <param name="End">What the line ends with: its line feed, else its last run. An empty line is as high as that.</param>
internal sealed record NoteLine(IReadOnlyList<StyledRun> Runs, IReadOnlyList<RunDecoration> Decorations, StyledRun End);

/// <summary>A line as it is drawn.</summary>
/// <param name="Ops">Its ops, the pen at the origin and the baseline at nought.</param>
/// <param name="WidthPt">Its width, in points at 100 %.</param>
/// <param name="BlanksPt">What of it the blanks at its end take.</param>
internal sealed record DrawnLine(IReadOnlyList<IrOp> Ops, double WidthPt, double BlanksPt);
