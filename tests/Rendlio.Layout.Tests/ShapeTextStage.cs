using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §7's <see cref="ShapeTextLayout"/> over a <see cref="TextStage"/>, for a test that plans a
/// frame outside <see cref="LayoutEngine"/>.
/// </summary>
/// <remarks>
/// The arrangement a conversion has: one resolver and one shaper over one report, the layout over
/// them, and the Normal face every LAY fixture is measured with. Disposable because the shaper is —
/// it holds one open HarfBuzz face per resolved font.
/// </remarks>
internal sealed class ShapeTextStage : IDisposable
{
    private readonly TextStage _text;

    private ShapeTextStage(TextStage text, StyleTable styles)
    {
        _text = text;
        Fonts = new CellFonts(styles, text.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);
        Layout = new ShapeTextLayout(text.Shaper, Fonts, new TextDecorator(text.Report));
    }

    /// <summary>The layout a frame's bodies are laid out through.</summary>
    internal ShapeTextLayout Layout { get; }

    /// <summary>The font seam the layout reads metrics and outlines from.</summary>
    internal CellFonts Fonts { get; }

    /// <summary>The FS-06 §1 resolver under it.</summary>
    internal FontResolver Resolver => _text.Fonts;

    /// <summary>The FS-06 §6 shaper under it.</summary>
    internal TextShaper Shaper => _text.Shaper;

    /// <summary>Builds the stage over a builder.</summary>
    /// <param name="report">The builder the resolver, the shaper and the decorator write to.</param>
    /// <param name="styles">The workbook's styles, or <see cref="StyleTable.Synthetic"/>.</param>
    /// <param name="checkpoint">What the shaper calls while it shapes (FS-12 §6), or <see langword="null"/>.</param>
    /// <returns>The stage.</returns>
    internal static ShapeTextStage Create(ReportBuilder report, StyleTable? styles = null, Action? checkpoint = null) =>
        new(TextStage.Create(report, checkpoint), styles ?? StyleTable.Synthetic);

    public void Dispose() => _text.Dispose();
}
