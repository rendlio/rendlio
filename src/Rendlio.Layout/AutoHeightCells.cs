using System.Text;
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
/// resolver is the conversion's, so the faces keep one numbering.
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
    private readonly Dictionary<int, (WindowsTextWidths Text, double Digit)> _widths = [];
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
        _cells = new CellContentLayout(_shaper, _fonts, _display, inputs.Styles, measured);
        _checkpoints = inputs.Governor is { } governor
            ? CheckpointCounter.PerRow(governor, PipelineStage.Layout)
            : null;
        _printed = PrintedGrid.For(inputs.NormalFace, inputs.NormalSizePt);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// By the family's name and without resolving it: an empty cell's font decides a row height too, and a
    /// face resolved for it would stand in the document's <c>fonts[]</c> with nothing drawn in it.
    /// </remarks>
    public ExcelLine? Line(int fontId)
    {
        CellFont font = _fonts.Of(fontId);
        return LineOf(font.Key, font.SizePt, font.VertAlign);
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
            // Of everything that is no text, only what is turned asks for more than a line of its font.
            string shown = alignment.TextRotation == 0 ? string.Empty : Shown(site);
            if (shown.Length == 0)
            {
                return null;
            }

            text = RichText.Plain(shown);
        }

        CellFont font = _fonts.Of(site.Format.FontId);
        bool wraps = CellContentLayout.WrapApplies(alignment);

        // The tallest font of each stretch between two line feeds; without wrapping there is one stretch.
        List<ExcelLine> stretches = Stretches(text, font, wraps);
        ExcelLine tallest = stretches.MaxBy(static line => line.HeightPx);

        if (alignment.TextRotation != 0)
        {
            return Turned(site, font, text, stretches.Count, tallest);
        }

        // A column with no width divides nothing: only the text's own line feeds count there.
        int lines = wraps && site.WidthPt > 0.0
            ? Math.Max(stretches.Count, _cells.Layout(Fitting(site))?.LineCount ?? 1)
            : stretches.Count;

        return new AutoHeightCell(
            stretches.Sum(static line => line.HeightPx) + ((lines - stretches.Count) * tallest.HeightPx),
            stretches.Max(static line => line.DescentPx),
            OnBaseline: alignment.Vertical == VerticalAlignment.Bottom);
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
                runs => runs.Sum(run => WidthPx(run, location)),
                Cell: true),
        };
    }

    /// <summary>
    /// A run's width as Excel counts it on the display: the advance of each character in whole pixels, one
    /// after the other.
    /// </summary>
    /// <remarks>
    /// The advances are the named font's (<see cref="ExcelFont.AdvancePx"/>), whatever font is drawn, so that the
    /// row gets the lines Excel gives it. A character outside the table is taken from the drawn font, in the size
    /// at which its digits are as wide as the named font's.
    /// </remarks>
    private double WidthPx(StyledRun run, ReportLocation location)
    {
        ResolvedFont face = _fonts.Resolve(run.Font, location);
        ExcelFont named = ExcelFonts.Of(face);
        if (!_widths.TryGetValue(face.IrFontId, out (WindowsTextWidths Text, double Digit) drawn))
        {
            drawn = (WindowsTextWidths.Read(face), FontMeasurement.ReadWindowsMetrics(face).MaxDigitAdvance);
            _widths.Add(face.IrFontId, drawn);
        }

        double em = ExcelFont.EmPx(run.SizePt, PrintedGrid.DisplayDpi);
        double scaled = drawn.Digit > 0.0 ? em * named.Digit / drawn.Digit : em;
        int width = 0;
        foreach (Rune character in run.Text.EnumerateRunes())
        {
            width += named.AdvancePx(character.Value, run.SizePt) ?? drawn.Text.AdvancePx(character.Value, scaled);
        }

        return width;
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
                width = (part == 0 ? width : 0.0) + WidthPx(CellFonts.Run(parts[part], font, null, run.Props), location);
                widest = Math.Max(widest, width);
            }
        }

        double radians = Math.Abs(angle) * Math.PI / 180.0;
        double heightPx = (widest * Math.Sin(radians))
            + (lines * (ExcelFont.EmPx(font.SizePt, PrintedGrid.DisplayDpi) + 1) * Math.Cos(radians))
            + TurnedPaddingPx;
        return new AutoHeightCell((int)Math.Min(int.MaxValue, Math.Floor(heightPx + 0.5)), 0, OnBaseline: false);
    }

    private static List<ExcelLine> Stretches(RichText text, CellFont font, bool wraps)
    {
        ExcelLine own = LineOf(font.Key, font.SizePt, font.VertAlign);
        List<ExcelLine> stretches = [own];
        foreach (RichRun run in text.Runs)
        {
            ExcelLine line = run.Props is null ? own : LineOf(run, font);
            string[] parts = wraps ? run.Text.Split(CellLines.HardBreak) : [run.Text];
            for (int part = 0; part < parts.Length; part++)
            {
                if (part > 0)
                {
                    stretches.Add(own);
                }

                if (parts[part].Length > 0 && line.HeightPx > stretches[^1].HeightPx)
                {
                    stretches[^1] = line;
                }
            }
        }

        return stretches;
    }

    private static ExcelLine LineOf(RichRun run, CellFont font)
    {
        StyledRun styled = CellFonts.Run(run.Text, font, null, run.Props);
        return LineOf(styled.Font, styled.SizePt, styled.VertAlign);
    }

    /// <summary>One line of a font; raised text makes it higher and lowered text deeper.</summary>
    /// <remarks>The two shares of the em are within a pixel or two of Excel over eight fonts and sizes.</remarks>
    private static ExcelLine LineOf(FontKey key, double sizePt, VertAlignKind raised)
    {
        ExcelLine line = ExcelFonts.Of(key).Line(sizePt);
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
