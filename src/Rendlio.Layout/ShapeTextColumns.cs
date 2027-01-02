using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <content>FS-19 §7.7: a stacked text that a warp bends.</content>
internal sealed partial class ShapeTextLayout
{
    /// <summary>How much of a stacked text one letter takes of its column, of what its font reaches above and below its baseline.</summary>
    private const double StackedCell = 1.155;

    /// <summary>How much of that lies above what the font reaches above the baseline: all that is more than the font reaches.</summary>
    private const double StackedLead = StackedCell - 1.0;

    /// <summary>How wide a column is, of the same.</summary>
    private const double StackedColumn = 1.165;

    /// <summary>The size of a raised or a lowered run, of its own (FS-06 §7).</summary>
    private const double RaisedShare = 2.0 / 3.0;

    /// <summary>What the fonts of the columns met so far reach above and below their baseline, of one point.</summary>
    private readonly Dictionary<FontKey, (double Ascent, double Descent)> _reaches = [];

    /// <summary>
    /// A stacked text inside an envelope (§7.7, measured): every line of it is a column, its letters upright and one below the
    /// other. A column ends where the height of the body rect does, as a line ends at the width.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="box">The body rect.</param>
    /// <param name="style">Its runs' fonts.</param>
    /// <param name="reduction">What its autofit takes from the line spacing.</param>
    /// <param name="wraps">Whether the columns end at the height.</param>
    /// <param name="leftwards">Whether the next column stands to the left.</param>
    /// <param name="location">Where the report says it is.</param>
    /// <param name="letters">What takes the columns, as an envelope reads lines: lying on their sides.</param>
    /// <returns>The ops. Nothing but where they stand to each other counts: an envelope takes them wherever they are.</returns>
    private List<IrOp> Columns(
        TextBody body,
        IrRect box,
        RunStyle style,
        double reduction,
        bool wraps,
        bool leftwards,
        ReportLocation location,
        List<LetterLine> letters)
    {
        IReadOnlyList<ParagraphBullet?> bullets = ShapeTextRules.Bullets(body, Count);
        List<IrOp> ops = [];
        double edge = 0.0;

        // §7.4: a column that does not fit whole into the body rect is left out, and every one after it. The first one stays
        // in any case (measured at fifteen widths).
        bool leavesOut = ShapeTextRules.LeavesLinesOut(body.Properties);
        for (int at = 0; at < body.Paragraphs.Count; at++)
        {
            Count(letters: 0);
            TextParagraph paragraph = body.Paragraphs[at];
            ParagraphProperties? properties = paragraph.Properties;
            double margin = (properties?.MarginLeft ?? 0) / EmuPerPoint;
            double begins = margin + ((properties?.Indent ?? 0) / EmuPerPoint);
            double behind = (properties?.MarginRight ?? 0) / EmuPerPoint;
            double opens = begins;
            StyledRun? mark = null;
            if (bullets[at] is { Text: string glyph })
            {
                mark = style.Run(glyph, FirstTextProperties(paragraph), shifts: false);
                begins = Math.Max(margin, begins + Length([mark]));
            }

            LineFill? fill = wraps ? new LineFill(box.H - margin - behind, Length, Shape: true, Checkpoint: _shaper.Checkpoint) : null;
            List<HardSegment> hard = Hard(paragraph, style);
            for (int segment = 0; segment < hard.Count; segment++)
            {
                List<List<StyledRun>> divided = CellLines.Lines(
                    hard[segment].Runs, fill, segment == 0 ? new LineShare(begins - margin) : LineShare.None, out _, out List<List<int>> sources);
                for (int line = 0; line < divided.Count; line++)
                {
                    List<StyledRun> runs = divided[line];
                    bool first = segment == 0 && line == 0;

                    // What a spacing adds stands to the right of the letters, whichever way the columns go. Of what it takes away
                    // a quarter goes to their left (measured at 25, 50 and 80 %).
                    double natural = StackedColumn * (runs.Count > 0
                        ? runs.Max(run => Reach(run.Font) * run.SizePt)
                        : Empty(paragraph, hard[segment], style) is var empty ? Reach(empty.Key) * empty.SizePt : 0.0);
                    double width = Pitch(properties?.LineSpacing, reduction, natural);
                    if (leavesOut && letters.Count > 0 && Math.Abs(edge) + Math.Min(width, natural) > box.W + FitTolerancePt)
                    {
                        return ops;
                    }

                    double left = leftwards ? edge - width : edge;
                    double axis = left + (natural / 2.0) + (Math.Min(0.0, width - natural) / 4.0);
                    edge = leftwards ? left : left + width;

                    double lineBegins = first ? begins : margin;
                    double length = Length(wraps ? WithoutLastSpaces(runs) : runs);
                    double top = ContentGeometry.HorizontalStart(
                        Edge(properties?.Alignment ?? TextAlignment.Left), lineBegins, box.H - behind - lineBegins, length, indentPt: 0.0);
                    int bullet = ops.Count;
                    if (first && mark is not null)
                    {
                        Stand(mark, RunDecoration.None, axis, opens);
                    }

                    int letter = ops.Count;
                    double y = top;
                    for (int run = 0; run < runs.Count; run++)
                    {
                        y = Stand(runs[run], hard[segment].Decorations[sources[line][run]], axis, y);
                    }

                    // Blanks at either end count with the letters across the columns and not along them, and a column without a
                    // letter counts as wide as it is, and so does one that cuts a word behind its first letter (measured).
                    bool blank = runs.TrueForAll(static run => run.Text.All(IsBlank));
                    bool room = IsCutBehindOneLetter(divided, line);
                    (double near, double far) = leftwards ? (-left - width, -left) : (-left, -left - width);
                    letters.Add(new LetterLine(
                        bullet,
                        letter,
                        ops.Count,
                        top,
                        length,
                        -left,
                        width,
                        0.0,
                        -left - width,
                        -left,
                        properties?.Alignment ?? TextAlignment.Left,
                        lineBegins,
                        behind,
                        blank || room ? top : null,
                        room ? top + length : null,
                        room || (!blank && IsBlank(runs[0].Text[0])) ? near : null,
                        room || (!blank && IsBlank(runs[^1].Text[^1])) ? far : null));
                }
            }
        }

        return ops;

        // The measures by which Windows sizes a line, of the font that the file names: a face that stands in for it can have others,
        // and so can its own letters (measured: Calibri's do).
        (double Ascent, double Descent) Reached(FontKey font)
        {
            if (!_reaches.TryGetValue(font, out (double Ascent, double Descent) reach))
            {
                ExcelFont named = ExcelFonts.Of(_fonts.Resolve(font, location));
                reach = (named.Ascent, named.Descent);
                _reaches.Add(font, reach);
            }

            return reach;
        }

        double Reach(FontKey font) => Reached(font) is var reach ? reach.Ascent + reach.Descent : 0.0;

        double Length(IReadOnlyList<StyledRun> runs) => runs.Sum(run =>
            StackedCell * Reach(run.Font) * Size(run) * StringInfo.ParseCombiningCharacters(run.Text).Length);

        // A raised or a lowered run is smaller, and so are the cells of its letters (measured).
        static double Size(StyledRun run) => run.VertAlign == VertAlignKind.Baseline ? run.SizePt : run.SizePt * RaisedShare;

        // The letters of a run in a column, and where the next one begins. What raises a run moves it to the right (measured).
        double Stand(StyledRun run, RunDecoration decoration, double axis, double top)
        {
            double size = Size(run);
            double ascent = _fonts.MetricsOf(_fonts.Resolve(run.Font, location)).Ascent * size;
            double reach = Reach(run.Font);
            ShapedVerticalText stack = _shaper.ShapeVertical(
                run.Text, run.Font, size, run.Rgba, new VerticalStackOrigin(StackTopPt: 0.0, AxisXPt: axis + ((run.Raise ?? 0.0) * run.SizePt)), location);
            IReadOnlyList<IrOp> standing = decoration.Draws
                ? _decorator.DecorateStack(stack, decoration, CellContentSpan.Unavailable, location)
                : stack.Ops;

            // The stack is one of a cell, whose letters stand closer (FS-06 §9): each is moved to its own place here.
            double cell = StackedCell * reach * size;
            double lead = (StackedLead * reach * size) + (Reached(run.Font).Ascent * size) - ascent;
            int letter = 0;
            foreach (IrOp op in standing)
            {
                if (op is IrTextOp text && stack.PitchPt > 0.0)
                {
                    letter = (int)Math.Round((text.YBaselinePt - ascent) / stack.PitchPt);
                }

                if (Inked(op))
                {
                    ops.Add(ContentGeometry.Translate(op, 0.0, top + (letter * (cell - stack.PitchPt)) + lead));
                }
            }

            return top + (stack.Clusters.Count * cell);
        }
    }
}
