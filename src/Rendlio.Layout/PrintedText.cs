using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>Shapes the text of a cell, with every word as wide as Excel prints it.</summary>
/// <remarks>
/// Excel counts the advance of a character in whole printer pixels, of the font the cell names. A word drawn as wide as
/// its own face makes it would end somewhere else, and in a face that only stands in for the named one that is up to
/// a third of its length: a number Excel fits into its column would then be cut off here
/// (<see cref="ExcelTextWidths.Follows"/> says for which faces).
/// </remarks>
/// <param name="shaper">FS-06 §6's shaper.</param>
/// <param name="fonts">The conversion's fonts.</param>
/// <param name="widths">Excel's advances.</param>
/// <param name="scale">The page's scale; 1 for a cell that is laid out at full size.</param>
/// <param name="location">The cell, for what the shaping reports.</param>
internal sealed class PrintedText(TextShaper shaper, CellFonts fonts, ExcelTextWidths widths, double scale, ReportLocation location)
{
    /// <summary>The advance of some runs on one line, in points.</summary>
    /// <param name="runs">The runs.</param>
    /// <returns>The advance.</returns>
    internal double WidthPt(IReadOnlyList<StyledRun> runs)
    {
        IReadOnlyList<StyledRun> apart = TabsApart(runs, out _);
        return Fitted(apart, shaper.Measure(apart, location), before: 0.0).AdvancePt;
    }

    /// <summary>What the tabs of a line take of its room although the text behind them does not move, in points.</summary>
    /// <param name="runs">The line, with a tab for each line feed of a cell that does not wrap.</param>
    /// <returns>The width, which stands behind the last word.</returns>
    /// <remarks>
    /// Excel counts each as a character the font does not have and moves nothing: <c>one[tab]two</c> prints as
    /// <c>onetwo</c>, and on the right it ends that much before the edge (measured in three fonts). For a tab it also
    /// prints the sign of the missing character, over the letter behind it, and that is the entry a cell with a tab has.
    /// </remarks>
    internal double HiddenPt(IReadOnlyList<StyledRun> runs)
    {
        int pixels = 0;
        foreach (StyledRun run in runs)
        {
            int tabs = run.Text.Count(static character => character == CellLines.Tab);
            pixels += tabs == 0 ? 0 : widths.PrintedPx(run with { Text = new string(CellLines.Tab, tabs), SizePt = run.SizePt * scale }, location);
        }

        return pixels * PrintedGrid.PrinterPixelPt / scale;
    }

    /// <summary>The same runs with every stretch of tabs a run of its own: such a run has no width.</summary>
    /// <param name="runs">The runs.</param>
    /// <param name="sources">The index in <paramref name="runs"/> each run comes from.</param>
    /// <returns>The runs; <paramref name="runs"/> where there is no tab.</returns>
    /// <remarks>
    /// It is written as a blank, so that the words stand apart in the text of the PDF, as in Excel's. What stands beside it
    /// in the same run is kerned by it all the same (<see cref="CellLines.KerningMarkText"/>).
    /// </remarks>
    internal static IReadOnlyList<StyledRun> TabsApart(IReadOnlyList<StyledRun> runs, out IReadOnlyList<int> sources)
    {
        if (!runs.Any(static run => run.Text.Contains(CellLines.Tab, StringComparison.Ordinal)))
        {
            sources = [.. Enumerable.Range(0, runs.Count)];
            return runs;
        }

        List<StyledRun> apart = [];
        List<int> from = [];
        for (int run = 0; run < runs.Count; run++)
        {
            string text = runs[run].Text;
            for (int start = 0; start < text.Length;)
            {
                bool tab = text[start] == CellLines.Tab;
                int end = start + 1;
                while (end < text.Length && text[end] == CellLines.Tab == tab)
                {
                    end++;
                }

                string part = text[start..end];
                if (!tab)
                {
                    part = (start > 0 ? CellLines.KerningMarkText : "") + part + (end < text.Length ? CellLines.KerningMarkText : "");
                }

                apart.Add(runs[run] with { Text = part });
                from.Add(run);
                start = end;
            }
        }

        sources = from;
        return apart;
    }

    /// <summary>Shapes what the page draws of a cell.</summary>
    /// <param name="segments">The text segments of its lines.</param>
    /// <param name="occasion">Whether the cell is drawn for the first time.</param>
    /// <param name="edge">The edge the lines are set against: a word drawn narrower than Excel's stands on that side of its place.</param>
    /// <returns>One line per segment.</returns>
    internal ShapedCell Shape(IReadOnlyList<IReadOnlyList<StyledRun>> segments, CellOccasion occasion, ContentEdge edge)
    {
        double before = edge switch
        {
            ContentEdge.Left => 0.0,
            ContentEdge.Center => 0.5,
            _ => 1.0,
        };
        return shaper.ShapeCell(segments, location, occasion).WithLines((index, line) => Fitted(segments[index], line, before));
    }

    private ShapedLine Fitted(IReadOnlyList<StyledRun> runs, ShapedLine line, double before) =>
        line.WithWordWidths((run, face, word) => WordPt(runs[run], face, word), before, run => GoesOn(runs, run));

    /// <summary>Whether a run and the one behind it were one until a tab was cut out of it (<see cref="TabsApart"/>).</summary>
    private static bool GoesOn(IReadOnlyList<StyledRun> runs, int run) =>
        run + 1 < runs.Count
        && (runs[run].Text is [CellLines.Tab, ..]
            ? runs[run + 1].Text.StartsWith(CellLines.KerningMarkText, StringComparison.Ordinal)
            : runs[run + 1].Text is [CellLines.Tab, ..] && runs[run].Text.EndsWith(CellLines.KerningMarkText, StringComparison.Ordinal));

    private double? WordPt(StyledRun run, int face, string word)
    {
        if (run.Text[0] == CellLines.Tab)
        {
            return 0.0;
        }

        foreach (char character in word)
        {
            if (!IsPlain(character))
            {
                return null;
            }
        }

        // A face that stands in for some characters alone, or for a font nobody measured, keeps its own advances.
        ResolvedFont own = fonts.Resolve(run.Font, location);
        return own.IrFontId == face && widths.Follows(own)
            ? widths.PrintedPx(run with { Text = word, SizePt = run.SizePt * scale }, location) * PrintedGrid.PrinterPixelPt / scale
            : null;
    }

    /// <summary>Letters, digits and signs that stand one behind the other: no marks, and none of the scripts that join.</summary>
    private static bool IsPlain(char character) =>
        (int)character is < 0x0300 or (>= 0x0370 and < 0x0483) or (>= 0x048A and < 0x0590) or (>= 0x1E00 and < 0x200B) or (>= 0x2010 and < 0x2028) or (>= 0x2030 and < 0x2060) or (>= 0x20A0 and < 0x20D0) or (>= 0x2100 and < 0x2E80);
}
