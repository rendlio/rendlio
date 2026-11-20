using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// One <c>clipRect</c> of a laid-out page — FS-03 §8.10's per-cell wrapper, with its four edges as
/// the numbers §8.8 step 3 and §8.9 state rules about.
/// </summary>
/// <param name="Page">Which page of the document it is on, 0-based.</param>
/// <param name="XPt">Its left edge, in points on the page.</param>
/// <param name="YPt">Its top edge (FS-00 §6: +y down).</param>
/// <param name="WidthPt">Its width.</param>
/// <param name="HeightPt">Its height.</param>
internal sealed record PageClip(int Page, double XPt, double YPt, double WidthPt, double HeightPt)
{
    /// <summary>The rect's right edge.</summary>
    internal double RightPt => XPt + WidthPt;

    /// <summary>The rect's bottom edge.</summary>
    internal double BottomPt => YPt + HeightPt;
}

/// <summary>
/// The FS-03 §8.8–§8.10 view of a laid-out LAY fixture: every text op, every §8.10 wrapper and every
/// layer-2/5 stroke of every page, with the page geometry those rules are read against.
/// </summary>
/// <remarks>
/// <para>
/// <b>The body frame is not a wrapper, and telling them apart is the whole job.</b> §12 wraps the
/// body layers in one <c>save</c>/<c>clipRect(printable body)</c>/…/<c>restore</c> and §8.10 wraps a
/// cell whose content does not provably fit in another, so a page carries clips at two nesting
/// depths. <see cref="Of"/> counts the nesting and keeps only the inner ones, which is
/// <see cref="PageLayers"/>'s reading of the same frame and is true of a page however many body
/// layers land later.
/// </para>
/// <para>
/// <b>Advances are read off the run</b> — <see cref="PageText.AdvancePt"/> is the sum of the op's own
/// glyph advances — so an assertion can say "this block is wider than its box" without transcribing
/// a Carlito metric, which belongs to FS-06 and would fail these fixtures on a font update for a
/// reason that has nothing to do with §8. The geometry that is written down is FS-03's own
/// arithmetic over <see cref="MergeSpillFixtures"/>'s stated widths.
/// </para>
/// </remarks>
internal sealed class MergeSpillRun
{
    private MergeSpillRun(
        LayoutEngineRunResult run,
        IReadOnlyList<PageText> texts,
        IReadOnlyList<PageClip> clips,
        IReadOnlyList<(int Page, IrLineOp Op)> lines)
    {
        Run = run;
        Texts = texts;
        Clips = clips;
        Lines = lines;
    }

    /// <summary>The A4 portrait left margin every LAY fixture states — the body's left edge.</summary>
    internal const double BodyLeftPt = 50.4;

    /// <summary>The A4 portrait top margin — the body's top edge.</summary>
    internal const double BodyTopPt = 54.0;

    /// <summary>The whole engine run, for its report and its page maps.</summary>
    internal LayoutEngineRunResult Run { get; }

    /// <summary>Every text op of the document, page-major and then in emission order.</summary>
    internal IReadOnlyList<PageText> Texts { get; }

    /// <summary>Every §8.10 wrapper of the document, without §12's body frame.</summary>
    internal IReadOnlyList<PageClip> Clips { get; }

    /// <summary>Every <c>line</c> op — §12's layer 2 and layer 5 — with the page it is on.</summary>
    internal IReadOnlyList<(int Page, IrLineOp Op)> Lines { get; }

    /// <summary>Lays out one of <see cref="MergeSpillFixtures.All"/> and indexes its ops.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The run.</returns>
    internal static MergeSpillRun Of(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);

        List<PageText> texts = [];
        List<PageClip> clips = [];
        List<(int Page, IrLineOp Op)> lines = [];

        for (int page = 0; page < run.Result.Ir.Pages.Count; page++)
        {
            int depth = 0;
            foreach (IrOp op in run.Result.Ir.Pages[page].Ops)
            {
                switch (op)
                {
                    case IrSaveOp:
                        depth++;
                        break;

                    case IrRestoreOp:
                        depth--;
                        break;

                    case IrClipRectOp clip when depth > 1:
                        clips.Add(new PageClip(page, clip.Rect.X, clip.Rect.Y, clip.Rect.W, clip.Rect.H));
                        break;

                    case IrTextOp text:
                        texts.Add(new PageText(
                            page,
                            text.Unicode,
                            text.XPt,
                            text.YBaselinePt,
                            text.Glyphs.Sum(static glyph => glyph.AdvPt),
                            text.SizePt,
                            text.FontId));
                        break;

                    case IrLineOp line:
                        lines.Add((page, line));
                        break;

                    default:
                        break;
                }
            }
        }

        return new MergeSpillRun(run, texts, clips, lines);
    }

    /// <summary>The text ops of one page, in emission order.</summary>
    /// <param name="page">The 0-based page index.</param>
    /// <returns>The ops.</returns>
    internal IReadOnlyList<PageText> OnPage(int page) => [.. Texts.Where(text => text.Page == page)];

    /// <summary>The §8.10 wrappers of one page, in emission order.</summary>
    /// <param name="page">The 0-based page index.</param>
    /// <returns>The rects.</returns>
    internal IReadOnlyList<PageClip> ClipsOn(int page) => [.. Clips.Where(clip => clip.Page == page)];

    /// <summary>The <c>line</c> ops of one page, in emission order.</summary>
    /// <param name="page">The 0-based page index.</param>
    /// <returns>The ops.</returns>
    internal IReadOnlyList<IrLineOp> LinesOn(int page) => [.. Lines.Where(line => line.Page == page).Select(static line => line.Op)];

    /// <summary>The one op drawing a string, failing the test when there is not exactly one.</summary>
    /// <param name="text">The characters.</param>
    /// <returns>The op.</returns>
    internal PageText Drawing(string text) =>
        Texts.Where(candidate => string.Equals(candidate.Text, text, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>Every op drawing a string, in emission order.</summary>
    /// <param name="text">The characters.</param>
    /// <returns>The ops.</returns>
    internal IReadOnlyList<PageText> AllDrawing(string text) =>
        [.. Texts.Where(candidate => string.Equals(candidate.Text, text, StringComparison.Ordinal))];

    /// <summary>The left edge of the <paramref name="column"/>th column of a page, counting from 0.</summary>
    /// <param name="column">How many whole columns precede it on the page.</param>
    /// <returns>The x the cell rect starts at.</returns>
    internal static double ColumnLeft(int column) => BodyLeftPt + (column * MergeSpillFixtures.TenCharsPt);

    /// <summary>The left inner edge of that column — §8.1's <c>wIn</c> start.</summary>
    /// <param name="column">How many whole columns precede it on the page.</param>
    /// <returns>The x.</returns>
    internal static double InnerLeft(int column) => ColumnLeft(column) + LayoutConstants.HorizontalTextInsetPt;

    /// <summary>§8.1's <c>wIn</c> for a run of whole columns: their total width less the two insets.</summary>
    /// <param name="columns">How many columns the box spans.</param>
    /// <returns>The inner width.</returns>
    internal static double InnerWidth(int columns) =>
        (columns * MergeSpillFixtures.TenCharsPt) - (2.0 * LayoutConstants.HorizontalTextInsetPt);

    /// <summary>The top edge of the <paramref name="row"/>th row of a page, counting from 0.</summary>
    /// <param name="row">How many whole rows precede it on the page.</param>
    /// <returns>The y.</returns>
    internal static double RowTop(int row) => BodyTopPt + (row * MergeSpillFixtures.DefaultRowHeightPt);
}
