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
/// it is drawn and not here as well.
/// </para>
/// <para>
/// Disposable, because the shaper holds HarfBuzz faces. One instance per <see cref="ILayoutEngine.Layout"/>.
/// </para>
/// </remarks>
internal sealed class AutoHeightCells : IAutoHeightCells, IDisposable
{
    /// <summary>What Excel adds to the height of text turned by an angle, in display pixels.</summary>
    private const int TurnedPaddingPx = 11;

    /// <summary>What Excel adds to the height of stacked text, in display pixels.</summary>
    private const int StackedPaddingPx = 2;

    private readonly TextShaper _shaper;
    private readonly CellFonts _fonts;
    private readonly CellDisplayFormatter _display;
    private readonly CellContentLayout _cells;
    private readonly CheckpointCounter? _checkpoints;
    private readonly PrintedGrid _printed;
    private readonly ExcelTextWidths _widths;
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
        _shaper = new TextShaper(inputs.Fonts, measured);
        _fonts = new CellFonts(inputs.Styles, inputs.Fonts, inputs.NormalFace, inputs.NormalSizePt);
        _display = new CellDisplayFormatter(inputs.Styles, culture, dateSystem, measured, inputs.Regional);
        _cells = new CellContentLayout(_shaper, _fonts, _display, inputs.Styles, measured, draws: false);
        _checkpoints = inputs.Governor is { } governor
            ? CheckpointCounter.PerRow(governor, PipelineStage.Layout)
            : null;
        _printed = PrintedGrid.For(inputs.NormalFace, inputs.NormalSizePt);
        _widths = new ExcelTextWidths(_fonts);
    }

    /// <inheritdoc/>
    public ExcelLine? Line(int fontId, ReportLocation? drawnAt)
    {
        CellFont font = _fonts.Of(fontId);
        return LineOf(font.Key, font.SizePt, font.VertAlign, drawnAt);
    }

    /// <inheritdoc/>
    public AutoHeightCell? Of(CellSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _checkpoints?.Advance();

        CellAlignment alignment = site.Format.Alignment;
        if ((site.Cell.Value as CellValue.Text)?.Value is not RichText text)
        {
            // Of everything that is no text, only what is turned asks for more than a line of its font. At a slant in a cell
            // that wraps it asks for nothing where it has no room in the height the row has without it: it becomes hashes
            // there (measured). A check box never turns.
            if (alignment.TextRotation == 0
                || (site.Format.CheckBox && site.Cell.Value is CellValue.Boolean)
                || (CellContentLayout.WrapsAtASlant(alignment) && _cells.Layout(site) is not { FitsItsRow: true })
                || Shown(site) is not { Length: > 0 } shown)
            {
                return null;
            }

            text = RichText.Plain(shown);
        }

        CellFont font = _fonts.Of(site.Format.FontId);
        var location = ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1());
        bool wraps = CellContentLayout.WrapApplies(alignment);
        List<StyledRun> runs = [.. text.Runs.Select(run => CellFonts.Run(run.Text, font, colorOverride: null, run.Props))];
        if (alignment.TextRotation != 0)
        {
            return Turned(site, font, text, CellLines.HardLines(runs).Count, runs.Select(run => LineOf(run, location)).Append(LineOf(font, location)).MaxBy(static line => line.HeightPx));
        }

        // A column with no width divides nothing: only the text's own line feeds count there.
        IReadOnlyList<CellLine> lines = wraps && site.WidthPt > 0.0 && _cells.Layout(Fitting(site)) is { Lines.Count: > 0 } divided
            ? divided.Lines
            : wraps ? CellLines.Hard(runs) : [new CellLine(runs, Feed: null)];

        // Every line is as high as the highest font on it, the line feed that ends it included; an empty last line is as
        // high as the line feed before it.
        int height = 0;
        ExcelLine last = LineOf(font, location);
        foreach (CellLine line in lines)
        {
            ExcelLine highest = default;
            foreach (StyledRun run in line.Feed is StyledRun feed ? line.Runs.Append(feed) : line.Runs)
            {
                ExcelLine own = LineOf(run, location);
                highest = own.HeightPx > highest.HeightPx ? own : highest;
            }

            last = highest.HeightPx > 0 ? highest : last;
            height = Math.Min(RowAutoHeight.MaxRowPx, height + last.HeightPx);
        }

        return new AutoHeightCell(height, last.DescentPx, OnBaseline: alignment.Vertical == VerticalAlignment.Bottom);
    }

    /// <summary>The characters a number, a date, a boolean or an error shows.</summary>
    private string Shown(CellSite site)
    {
        CellDisplay display = _display.Display(
            site.Cell.Value,
            site.Format,
            site.Errors,
            ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1()),
            site.Sheet.ShowZeros);
        return string.Concat(display.Segments.OfType<OutText>().Select(static segment => segment.Text));
    }

    /// <summary>The cell with the fill Excel divides its text by when it fits the row.</summary>
    private CellSite Fitting(CellSite site)
    {
        var location = ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1());
        return site with
        {
            DisplayFill = new LineFill(
                _printed.FittingWidthPx(site.WidthPt),
                runs => runs.Sum(run => _widths.DisplayPx(run, location)),
                Cell: true),
        };
    }

    /// <summary>Angled text by the box around it, stacked text by the number of its characters.</summary>
    private AutoHeightCell? Turned(CellSite site, CellFont font, RichText text, int lines, ExcelLine line)
    {
        if (CellContentLayout.AngledRotation(site.Format.Alignment) is not int angle)
        {
            return _cells.Layout(site) is { StackedHeightPt: not null } stacked
                ? new AutoHeightCell((stacked.LineCount * line.HeightPx) + StackedPaddingPx, 0, OnBaseline: false)
                : null;
        }

        // The longest stretch between two line feeds; an angled cell is divided nowhere else (§8.6 step 1).
        var location = ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1());
        double widest = 0.0;
        double width = 0.0;
        foreach (RichRun run in text.Runs)
        {
            string[] parts = run.Text.Split(CellLines.HardBreak);
            for (int part = 0; part < parts.Length; part++)
            {
                width = (part == 0 ? width : 0.0) + _widths.DisplayPx(CellFonts.Run(parts[part], font, null, run.Props), location);
                widest = Math.Max(widest, width);
            }
        }

        double radians = Math.Abs(angle) * Math.PI / 180.0;
        double heightPx = (widest * Math.Sin(radians))
            + ((ExcelFont.EmPx(font.SizePt, PrintedGrid.DisplayDpi) + 1) * Math.Cos(radians))
            + TurnedPaddingPx;

        // Rather than make the row as high as the text is long Excel divides one that wraps and has no room in the height the
        // row has without it, at a right angle where its column has room for more lines than the text has, or not for all of
        // those (250 of 257 widths in nine fonts and sizes).
        bool divided = CellContentLayout.TurnsIntoLines(site.Format.Alignment, site.Cell.Value)
            && (angle is not (90 or -90) || _printed.InnerWidthPx(site.WidthPt) / line.HeightPx != lines)
            && _cells.Layout(site) is { FitsItsRow: false };
        return new AutoHeightCell((int)Math.Min(int.MaxValue, Math.Floor(heightPx + 0.5)), 0, OnBaseline: false, divided);
    }

    private ExcelLine LineOf(CellFont font, ReportLocation location) => LineOf(font.Key, font.SizePt, font.VertAlign, location);

    private ExcelLine LineOf(StyledRun run, ReportLocation location) => LineOf(run.Font, run.SizePt, run.VertAlign, location);

    /// <summary>One line of a font; raised text makes it higher and lowered text deeper.</summary>
    /// <remarks>The two shares of the em are within a pixel or two of Excel over eight fonts and sizes.</remarks>
    private ExcelLine LineOf(FontKey key, double sizePt, VertAlignKind raised, ReportLocation? drawnAt)
    {
        ExcelFont font = drawnAt is not null && !ExcelFonts.TryGet(key, out _)
            ? _fonts.ExcelOf(_fonts.Resolve(key, drawnAt))
            : ExcelFonts.Of(key);
        ExcelLine line = font.Line(sizePt);
        int em = ExcelFont.EmPx(sizePt, PrintedGrid.DisplayDpi);
        return raised switch
        {
            VertAlignKind.Superscript => line with { HeightPx = line.HeightPx + (int)Math.Floor((em * 0.17) + 0.5) },
            VertAlignKind.Subscript => Lower(line, (int)Math.Floor((em * 0.21) + 0.5)),
            _ => line,
        };

        static ExcelLine Lower(ExcelLine line, int px) => new(line.HeightPx + px, line.DescentPx + px);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _shaper.Dispose();
    }
}
