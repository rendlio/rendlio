using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// One text op of a laid-out page, with the numbers FS-03 §8 states rules about already summed: its
/// pen position, its baseline, and the advance width of its glyphs.
/// </summary>
/// <param name="Page">Which page of the document it is on, 0-based.</param>
/// <param name="Text">The characters it draws — <see cref="IrTextOp.Unicode"/>.</param>
/// <param name="XPt">Its pen's x, in points on the page.</param>
/// <param name="BaselinePt">Its baseline's y, in points on the page (FS-00 §6).</param>
/// <param name="AdvancePt">The sum of its glyphs' advances — the block width §8.2 aligns.</param>
/// <param name="SizePt">The em size it was emitted at.</param>
/// <param name="FontId">The <c>fonts[]</c> entry it draws with (FS-08 §3).</param>
internal sealed record PageText(
    int Page,
    string Text,
    double XPt,
    double BaselinePt,
    double AdvancePt,
    double SizePt,
    int FontId)
{
    /// <summary>The right edge of the block: the pen plus its advance.</summary>
    internal double RightPt => XPt + AdvancePt;
}

/// <summary>
/// The FS-03 §8 view of a laid-out LAY fixture: every text op of every page, in emission order, and
/// the page geometry the alignment rules are read against.
/// </summary>
/// <remarks>
/// <para>
/// The §8 fixtures assert positions, and a position is only meaningful beside the inner box it was
/// measured from — so this type carries the page origin and the §8.1 insets as named numbers rather
/// than letting each test respell <c>50.4 + 1.5</c>. Every geometric expectation below is FS-03's
/// own arithmetic over <see cref="AlignmentFixtures"/>'s stated widths; nothing here is a measured
/// Carlito metric, because a shaped advance belongs to FS-06 and a fixture that transcribed one
/// would fail on a font update for a reason that has nothing to do with §8.
/// </para>
/// <para>
/// <b>The advances that do appear are read off the run itself</b> — <see cref="PageText.AdvancePt"/>
/// is the sum of the op's own glyph advances — so an assertion can say "centred in this box" without
/// knowing how wide the string is, which is the only way to state §8.2's rules as the FS states them.
/// </para>
/// </remarks>
internal sealed class AlignmentRun
{
    private AlignmentRun(LayoutEngineRunResult run, IReadOnlyList<PageText> texts)
    {
        Run = run;
        Texts = texts;
    }

    /// <summary>The whole engine run, for its report and its page maps.</summary>
    internal LayoutEngineRunResult Run { get; }

    /// <summary>Every text op of the document, page-major and then in emission order.</summary>
    internal IReadOnlyList<PageText> Texts { get; }

    /// <summary>The A4 portrait left margin every alignment fixture states — the body's left edge.</summary>
    internal const double BodyLeftPt = 50.4 + OnPaper.InsetPt;

    /// <summary>The A4 portrait top margin — the body's top edge.</summary>
    internal const double BodyTopPt = 54.0 + OnPaper.InsetPt;

    /// <summary>Lays out one of <see cref="AlignmentFixtures.All"/> and indexes its text ops.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The run.</returns>
    internal static AlignmentRun Of(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);

        List<PageText> texts = [];
        for (int page = 0; page < run.Result.Ir.Pages.Count; page++)
        {
            foreach (IrOp op in run.Result.Ir.Pages[page].Ops)
            {
                if (op is IrTextOp text)
                {
                    texts.Add(new PageText(
                        page,
                        text.Unicode,
                        text.XPt,
                        text.YBaselinePt,
                        text.Glyphs.Sum(static glyph => glyph.AdvPt),
                        text.SizePt,
                        text.FontId));
                }
            }
        }

        return new AlignmentRun(run, texts);
    }

    /// <summary>The text ops of one page, in emission order.</summary>
    /// <param name="page">The 0-based page index.</param>
    /// <returns>The ops.</returns>
    internal IReadOnlyList<PageText> OnPage(int page) => [.. Texts.Where(text => text.Page == page)];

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

    /// <summary>
    /// The left inner edge of a cell whose column is the <paramref name="column"/>th on its page,
    /// counting from 0, when every column of the page is <paramref name="widthPt"/> wide.
    /// </summary>
    /// <param name="column">How many whole columns precede it on the page.</param>
    /// <param name="widthPt">Each column's width.</param>
    /// <returns>The x §8.1's <c>wIn</c> starts at.</returns>
    internal static double InnerLeft(int column, double widthPt) =>
        BodyLeftPt + (column * widthPt) + LayoutConstants.HorizontalTextInsetPt;

    /// <summary>§8.1's <c>wIn</c> for a run of whole columns: their total width less the two insets.</summary>
    /// <param name="columns">How many columns the box spans.</param>
    /// <param name="widthPt">Each column's width.</param>
    /// <returns>The inner width.</returns>
    internal static double InnerWidth(int columns, double widthPt) =>
        (columns * widthPt) - (2.0 * LayoutConstants.HorizontalTextInsetPt);
}
