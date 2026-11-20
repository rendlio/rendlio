using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// A laid-out document read as the three op kinds FS-03 §8.8–§8.10 state rules about: every text op,
/// every §8.10 per-cell wrapper, and every layer-2/5 stroke, each with the page it is on.
/// </summary>
/// <remarks>
/// <para>
/// <b>The body frame is not a wrapper, and telling them apart is the whole job.</b> §12 wraps the
/// body layers in one <c>save</c>/<c>clipRect(printable body)</c>/…/<c>restore</c> and §8.10 wraps a
/// cell whose content does not provably fit in another, so a page carries clips at two nesting
/// depths. The walk counts the nesting and keeps only the inner ones, which is
/// <see cref="PageLayers"/>'s reading of the same frame and stays true of a page however many body
/// layers land later.
/// </para>
/// <para>
/// It sits behind <see cref="MergeSpillRun"/>, which reads a committed fixture, and beside
/// <see cref="MergeSpillPageWalkTests"/>, which lays out models built by hand — one reading of §12's
/// frame for both, because a second copy of that depth rule could drift from this one and no
/// assertion in either suite would say so.
/// </para>
/// </remarks>
/// <param name="Texts">Every text op of the document, page-major and then in emission order.</param>
/// <param name="Clips">Every §8.10 wrapper, without §12's body frame.</param>
/// <param name="Lines">Every <c>line</c> op — §12's layer 2 and layer 5 — with the page it is on.</param>
internal sealed record PageOpIndex(
    IReadOnlyList<PageText> Texts,
    IReadOnlyList<PageClip> Clips,
    IReadOnlyList<(int Page, IrLineOp Op)> Lines)
{
    /// <summary>Indexes one laid-out document.</summary>
    /// <param name="ir">The document.</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ir"/> is <see langword="null"/>.</exception>
    internal static PageOpIndex Of(DocumentIr ir)
    {
        ArgumentNullException.ThrowIfNull(ir);

        List<PageText> texts = [];
        List<PageClip> clips = [];
        List<(int Page, IrLineOp Op)> lines = [];

        for (int page = 0; page < ir.Pages.Count; page++)
        {
            int depth = 0;
            foreach (IrOp op in ir.Pages[page].Ops)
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

        return new PageOpIndex(texts, clips, lines);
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
    internal IReadOnlyList<IrLineOp> LinesOn(int page) =>
        [.. Lines.Where(line => line.Page == page).Select(static line => line.Op)];

    /// <summary>Every op drawing a string, in emission order.</summary>
    /// <param name="text">The characters.</param>
    /// <returns>The ops.</returns>
    internal IReadOnlyList<PageText> AllDrawing(string text) =>
        [.. Texts.Where(candidate => string.Equals(candidate.Text, text, StringComparison.Ordinal))];
}
