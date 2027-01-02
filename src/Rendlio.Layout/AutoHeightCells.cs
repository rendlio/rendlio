using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §3.2's measurement over the workbook's own fonts and over the §8 cell pass: how high one line of
/// a font is, and how many lines a cell's text is divided into.
/// </summary>
/// <remarks>
/// <para>
/// <b>The lines are §8's and the heights are Excel's.</b> The division into lines comes from
/// <see cref="CellContentLayout"/>, the pass that draws the cell, so a row and the text in it cannot
/// disagree about the number of lines. A line's height comes from <see cref="ExcelFonts"/>, in whole pixels
/// of the display Excel fitted the row on.
/// </para>
/// <para>
/// <b>Its own accumulator and its own shaper.</b> Every cell measured here is laid out again on its page, on
/// the run's own report; the entries of the measurement are dropped, or each would be there twice. The
/// resolver is the conversion's, so the faces keep one numbering. It writes to the run's report, so this
/// pass says that it draws nothing, and a character that goes to another font (FS-06 §6.4) is counted where
/// it is drawn and not here as well. What may not print at all goes through <see cref="Unreported"/>, whose
/// resolver is its own.
/// </para>
/// <para>
/// Disposable, because the shaper holds HarfBuzz faces. One instance per <see cref="ILayoutEngine.Layout"/>.
/// </para>
/// </remarks>
internal sealed class AutoHeightCells : IAutoHeightCells, IDisposable
{
    /// <summary>What Excel adds besides for a number at a slant, and not for a date, in display pixels (measured in 16 fonts and sizes).</summary>
    private const int SlantedNumberPx = 2;

    /// <summary>What Excel adds to the height of stacked text, in display pixels.</summary>
    private const int StackedPaddingPx = 2;

    /// <summary>What a turned text needs at its end at least, and a stacked one beside its columns, in display pixels.</summary>
    private const int LineEndPx = 2;

    private readonly TextShaper _shaper;
    private readonly CellFonts _fonts;
    private readonly CellDisplayFormatter _display;
    private readonly CellContentLayout _cells;
    private readonly CheckpointCounter? _checkpoints;
    private readonly PrintedGrid _printed;
    private readonly ExcelTextWidths _widths;
    private readonly Func<AutoHeightCells> _another;
    private AutoHeightCells? _unreported;
    private bool _disposed;

    /// <summary>Builds the seam over one conversion's inputs, culture and date system.</summary>
    /// <param name="inputs">The engine's inputs: styles, the grid font, and the FS-06 §1 resolver.</param>
    /// <param name="culture">The render culture (<see cref="RenderOptions.Culture"/>).</param>
    /// <param name="dateSystem">The workbook's date system.</param>
    /// <param name="report">The run's accumulator; read for its <see cref="ReportBuilder.Messages"/> and never written to.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal AutoHeightCells(
        LayoutInputs inputs,
        CultureSpec culture,
        DateSystem dateSystem,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(report);

        var measured = new ReportBuilder(report.Messages);
        _shaper = new TextShaper(inputs.Fonts, measured) { Checkpoint = inputs.Shaper.Checkpoint };
        _fonts = new CellFonts(inputs.Styles, inputs.Fonts, inputs.NormalFace, inputs.NormalSizePt);
        _display = new CellDisplayFormatter(inputs.Styles, culture, dateSystem, measured, inputs.Regional);
        _cells = new CellContentLayout(_shaper, _fonts, _display, inputs.Styles, measured, draws: false);
        _checkpoints = inputs.Governor is { } governor
            ? CheckpointCounter.PerRow(governor, PipelineStage.Layout)
            : null;
        _printed = PrintedGrid.For(inputs.NormalFace, inputs.NormalSizePt);
        _widths = new ExcelTextWidths(_fonts, _shaper);
        _another = () => new AutoHeightCells(inputs with { Fonts = inputs.Fonts.ReportingTo(measured) }, culture, dateSystem, measured);
    }

    /// <inheritdoc/>
    public IAutoHeightCells Unreported
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _unreported ??= _another();
        }
    }

    /// <inheritdoc/>
    public ExcelLine? Line(int fontId, ReportLocation? drawnAt)
    {
        CellFont font = _fonts.Of(fontId);
        return FontOf(font.Key, drawnAt).Line(font.SizePt, font.VertAlign, font.Underline);
    }

    /// <inheritdoc/>
    public AutoHeightCell? Of(CellSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _checkpoints?.Advance();

        CellAlignment alignment = site.Format.Alignment;
        bool isNumber = false;
        if ((site.Cell.Value as CellValue.Text)?.Value is not RichText text)
        {
            // Of everything that is no text, only what is turned asks for more than a line of its font. A check box never turns.
            if (alignment.TextRotation == 0 || (site.Format.CheckBox && site.Cell.Value is CellValue.Boolean))
            {
                return null;
            }

            CellDisplay display = Display(site);
            string shown = Turned(display);
            if (shown.Length == 0)
            {
                return null;
            }

            text = RichText.Plain(shown);
            isNumber = display.Class == ValueClass.Number;
        }
        else if (CellContentLayout.AngledRotation(alignment) is not null)
        {
            // A format with a section for texts puts blanks or characters round one, in the font of the cell (FS-02 §12). One that
            // it hides asks for nothing, nor one that is too long for it and prints as hashes (measured).
            CellDisplay display = Display(site);
            string shown = Turned(display);
            if (shown.Length == 0 || display.NumericHashEligible)
            {
                return null;
            }

            text = shown == CfCellText.Flatten(text) ? text : RichText.Plain(shown);
        }

        CellFont font = _fonts.Of(site.Format.FontId);
        var location = ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1());
        bool wraps = CellContentLayout.WrapApplies(alignment);
        List<StyledRun> runs = [.. text.Runs.Select(run => CellFonts.Run(run.Text, font, colorOverride: null, run.Props))];
        if (alignment.TextRotation != 0)
        {
            ExcelLine highest = runs.Select(run => LineOf(run, location)).Append(LineOf(font, location)).MaxBy(static line => line.HeightPx);

            if (!CellContentLayout.TurnsIntoLines(alignment, site.Cell.Value))
            {
                return alignment.IsStacked ? Stacked(runs, location) : Turned(site, font, text, isNumber);
            }

            // At a slant what has no room in the height that the row stores asks for nothing: a text is divided and a value
            // becomes hashes there, whatever the text and however large its letters are; and so do blanks (measured).
            return !CellContentLayout.IsSlanted(alignment) ? Divided(site, font, runs, highest)
                : runs.Any(static run => run.Text.Any(static character => character != ' '))
                    && _cells.Layout(site with { AsksForRoom = true }) is { FitsItsRow: true } ? Turned(site, font, text, isNumber)
                : AutoHeightCell.Nothing;
        }

        // A column with no width divides nothing: only the text's own line feeds count there.
        IReadOnlyList<CellLine> lines = wraps && site.WidthPt > 0.0 && _cells.Layout(Fitting(site)) is { Lines.Count: > 0 } divided
            ? divided.Lines
            : wraps ? CellLines.Hard(runs) : [new CellLine(runs, Feed: null)];

        // Every line holds what stands highest on it and what reaches deepest, the line feed that ends it included; an empty
        // last line is as high as the line feed before it. At the top or in the middle of a cell that does not wrap each part of
        // the text asks for itself, like a cell beside the others (measured).
        bool stands = alignment.Vertical == VerticalAlignment.Bottom;
        int height = 0;
        ExcelLine last = LineOf(font, location);
        foreach (CellLine line in lines)
        {
            ExcelLine whole = default;
            foreach (StyledRun run in line.Feed is StyledRun feed ? line.Runs.Append(feed) : line.Runs)
            {
                ExcelLine own = LineOf(run, location);
                whole = wraps || stands ? whole.With(own) : own.HeightPx > whole.HeightPx ? own : whole;
            }

            last = whole.HeightPx > 0 ? whole : last;
            height = Math.Min(RowAutoHeight.MaxRowPx, height + last.HeightPx);
        }

        return new AutoHeightCell(height, last.DescentPx, OnBaseline: stands);
    }

    private CellDisplay Display(CellSite site) => _display.Display(
        site.Cell.Value,
        site.Format,
        site.Errors,
        ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1()),
        site.Sheet.ShowZeros);

    /// <summary>The characters by which Excel measures a turned cell for the height of its row: a skip is a blank, a fill nothing.</summary>
    private static string Turned(CellDisplay display) =>
        string.Concat(display.Segments.Select(static segment => segment switch
        {
            OutText { Text: string text } => text,
            OutSkip => " ",
            _ => string.Empty,
        }));

    /// <summary>The cell with the fill Excel divides its text by when it fits the row.</summary>
    private CellSite Fitting(CellSite site)
    {
        var location = ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1());
        CellFont font = _fonts.Of(site.Format.FontId);
        int digitPx = FontOf(font.Key, location).DigitPx(RunPlacement.Of(font.VertAlign, font.SizePt).EffectiveSizePt);
        return site with
        {
            DisplayFill = new LineFill(
                _printed.FittingWidthPx(
                    site.Grid.Cols.Sum(column => _printed.ColumnPx(column.WidthPt)), digitPx, IndentPx(site.Format.Alignment, location)),
                runs => runs.Sum(run => _widths.DisplayPx(run, location)),
                Cell: true),
        };
    }

    /// <summary>
    /// What a text at a right angle or in a stack asks for that wraps (§3.2): as much as the longest of its lines, divided in
    /// the height the row stores; where the column has no room for so many, the lowest row in which they have room.
    /// </summary>
    /// <remarks>
    /// A column sets no such bound where it is too narrow for one line, or for the lines that the line feeds alone make; where no
    /// row of the sheet stores a height, the text asks for nothing there, and a stacked one for one letter (measured in seven
    /// widths, and at five sizes in three fonts).
    /// </remarks>
    private AutoHeightCell Divided(CellSite site, CellFont font, List<StyledRun> runs, ExcelLine line)
    {
        var location = ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1());
        bool stacked = site.Format.Alignment.IsStacked;
        ExcelFont excel = FontOf(font.Key, location);
        int padding = TurnedPaddingPx(excel, font.SizePt);
        int free = _printed.ColumnPx(site.WidthPt) - padding - (stacked ? LineEndPx : 0);
        int besidePx = padding + (stacked ? 0 : 2 * OverhangPx(font));
        int most = Math.Max(0, free / Math.Max(1, line.HeightPx));
        if (CellLines.HardLines(runs).Count > most)
        {
            most = 0;
        }

        Func<IReadOnlyList<StyledRun>, double> length = stacked
            ? static part => Letters(part)
            : part => part.Sum(run => _widths.DisplayPx(run, location));
        int height = _printed.RowPx(site.HeightPt);
        int room = stacked ? (height - StackedPaddingPx) / Math.Max(1, line.HeightPx) : LongestLineIn(height - besidePx);
        if (room > 0 && LinesIn(room) is { } lines && (most == 0 || lines.Count <= most))
        {
            return Asked(lines.Max(own => length(WithoutBlanksAtItsEnd(own))));
        }

        if (most == 0)
        {
            return stacked ? Stacked(1, line) : AutoHeightCell.Nothing;
        }

        int low = 1;
        int high = (int)Math.Clamp(length(runs), 1.0, RowAutoHeight.MaxRowPx * 2.0);
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (LinesIn(middle).Count <= most)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return Asked(low);

        List<List<StyledRun>> LinesIn(int lengthPx) =>
            CellLines.Lines(runs, new LineFill(lengthPx, length, Cell: true), LineShare.None);

        AutoHeightCell Asked(double longest) => stacked
            ? Stacked((int)longest, line)
            : new AutoHeightCell((int)Math.Ceiling(longest) + besidePx + LineEndOf(longest), 0, OnBaseline: false);
    }

    /// <summary>
    /// What an italic text needs for its last letter, in display pixels: once at a slant, and at a right angle at either end
    /// (measured in Calibri 11).
    /// </summary>
    private static int OverhangPx(CellFont font) =>
        font.Key.Italic ? NumberRoom.ItalicOverhangPx(ExcelFont.EmPx(font.SizePt, PrintedGrid.DisplayDpi)) : 0;

    /// <summary>
    /// What a line at a right angle needs beyond its own length: one display pixel for every four digits of the grid's font that
    /// it is long, and two at least (measured in four fonts under five grid fonts).
    /// </summary>
    private int LineEndOf(double lengthPx) => (int)Math.Max(LineEndPx, Math.Floor(lengthPx / (4 * _printed.DisplayDigitPx)));

    /// <summary>The longest line that stands in a height together with its <see cref="LineEndOf"/>, in whole pixels.</summary>
    /// <remarks>Measured pixel by pixel round the height of five headings under two grid fonts.</remarks>
    private int LongestLineIn(int heightPx) => heightPx - Math.Max(LineEndPx, (heightPx + 1) / ((4 * _printed.DisplayDigitPx) + 1));

    private static List<StyledRun> WithoutBlanksAtItsEnd(List<StyledRun> line)
    {
        List<StyledRun> kept = [.. line];
        while (kept.Count > 0 && kept[^1].Text.EndsWith(' '))
        {
            StyledRun last = kept[^1] with { Text = kept[^1].Text.TrimEnd(' ') };
            kept.RemoveAt(kept.Count - 1);
            if (last.Text.Length > 0)
            {
                kept.Add(last);
            }
        }

        return kept;
    }

    /// <summary>
    /// What a turned text leaves free at its ends, and a stacked one beside its columns, in display pixels: it goes by the
    /// digit of the cell's own font (measured in 70 widths and four fonts, and at five sizes in three).
    /// </summary>
    private static int TurnedPaddingPx(ExcelFont font, double sizePt) =>
        GridMath.ColumnPaddingPx(Math.Max(1, font.DigitPx(sizePt)));

    /// <summary>What stacked letters ask for that are not divided: a line of its own run for each (measured).</summary>
    private AutoHeightCell Stacked(List<StyledRun> runs, ReportLocation location)
    {
        long height = runs.Sum(run => (long)CellContentLayout.LettersOf(run.Text) * LineOf(run, location).HeightPx);
        return new AutoHeightCell((int)Math.Min(int.MaxValue, height + StackedPaddingPx), 0, OnBaseline: false);
    }

    /// <summary>What a column of stacked letters asks for: a line for each.</summary>
    private static AutoHeightCell Stacked(int letters, ExcelLine line) =>
        new((int)Math.Min(int.MaxValue, ((long)letters * line.HeightPx) + StackedPaddingPx), 0, OnBaseline: false);

    private static int Letters(IReadOnlyList<StyledRun> runs) => runs.Sum(static run => CellContentLayout.LettersOf(run.Text));

    /// <summary>What the indent takes of a line when Excel fits a row: on both sides where the text has no side of its own.</summary>
    private int IndentPx(CellAlignment alignment, ReportLocation location)
    {
        if (alignment.Indent <= 0)
        {
            return 0;
        }

        int sides = alignment.Horizontal is HorizontalAlignment.Justify or HorizontalAlignment.Distributed
            or HorizontalAlignment.Center or HorizontalAlignment.CenterContinuous ? 2 : 1;
        int blankPx = _widths.DisplayPx(CellFonts.Run(" ", _fonts.Normal, colorOverride: null, props: null), location);
        return sides * (int)ContentGeometry.Indent(alignment.Indent, blankPx);
    }

    /// <summary>Angled text on one line, by the box around it.</summary>
    private AutoHeightCell? Turned(CellSite site, CellFont font, RichText text, bool isNumber)
    {
        if (CellContentLayout.AngledRotation(site.Format.Alignment) is not int angle)
        {
            return null;
        }

        // The longest stretch between two line feeds. The blanks it ends in count at a right angle and not at a slant (measured).
        var location = ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1());
        bool isUpright = angle is 90 or -90;
        double widest = 0.0;
        double width = 0.0;
        foreach (RichRun run in text.Runs)
        {
            string[] parts = run.Text.Split(CellLines.HardBreak);
            for (int part = 0; part < parts.Length; part++)
            {
                double before = part == 0 ? width : 0.0;
                string counted = isUpright ? parts[part] : parts[part].TrimEnd(' ');
                width = before + Advance(parts[part]);
                widest = counted.Length == 0 ? widest : Math.Max(widest, counted.Length == parts[part].Length ? width : before + Advance(counted));

                double Advance(string characters) => _widths.DisplayPx(CellFonts.Run(characters, font, null, run.Props), location);
            }
        }

        double indentPx = isUpright ? IndentPx(site, location) : 0.0;
        // The room of an accounting underline makes the box higher, as it does a level line (measured in three fonts).
        double radians = Math.Abs(angle) * Math.PI / 180.0;
        ExcelFont excel = FontOf(font.Key, location);
        int room = excel.Line(font.SizePt, VertAlignKind.Baseline, font.Underline).HeightPx - excel.Line(font.SizePt).HeightPx;
        double heightPx = ((widest + ((isUpright ? 2 : 1) * OverhangPx(font))) * Math.Sin(radians))
            + ((ExcelFont.EmPx(font.SizePt, PrintedGrid.DisplayDpi) + 1 + room) * Math.Cos(radians))
            + TurnedPaddingPx(excel, font.SizePt)
            + indentPx
            + (isUpright ? LineEndOf(widest + indentPx) : LineEndPx + (isNumber ? SlantedNumberPx : 0));
        return new AutoHeightCell((int)Math.Min(int.MaxValue, Math.Floor(heightPx + 0.5)), 0, OnBaseline: false);
    }

    /// <summary>
    /// What an indent adds to a line at a right angle, in display pixels: three blanks of the workbook's own font for each step,
    /// and as much again at its other end where the value stands in the middle of its cell (measured under five such fonts).
    /// </summary>
    private double IndentPx(CellSite site, ReportLocation location)
    {
        CellAlignment alignment = site.Format.Alignment;
        bool isCentred = alignment.Horizontal is HorizontalAlignment.Center or HorizontalAlignment.Distributed
            || (alignment.Horizontal == HorizontalAlignment.General && site.Cell.Value is CellValue.Boolean or CellValue.Error);
        int blankPx = _widths.DisplayPx(CellFonts.Run(" ", _fonts.Normal, colorOverride: null, props: null), location);
        return (isCentred ? 2 : 1) * ContentGeometry.Indent(alignment.Indent, blankPx);
    }

    private ExcelLine LineOf(CellFont font, ReportLocation location) =>
        FontOf(font.Key, location).Line(font.SizePt, font.VertAlign, font.Underline);

    private ExcelLine LineOf(StyledRun run, ReportLocation location) =>
        FontOf(run.Font, location).Line(run.SizePt, run.VertAlign, run.Underline);

    private ExcelFont FontOf(FontKey key, ReportLocation? drawnAt) => drawnAt is not null && !ExcelFonts.TryGet(key, out _)
        ? _fonts.ExcelOf(_fonts.Resolve(key, drawnAt))
        : ExcelFonts.Of(key);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _unreported?.Dispose();
        _shaper.Dispose();
    }
}
