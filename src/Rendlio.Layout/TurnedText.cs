using Rendlio.Ir;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// A text body that is turned (FS-19 §7.5). Its letters go onto a page as outlines, because the IR has no transform, and an
/// outline takes a thousand times what the letter takes in the file: so each page is given the letters that it shows, and
/// the others are outlined nowhere.
/// </summary>
/// <remarks>
/// A line that does not wrap runs on for as long as its text is. Twenty runs of 32,766 letters, a workbook of 4 KB, were a
/// page of 295 MB, of which anybody saw 21 letters. How far the letters reach is measured here once, in sheet points, and
/// each letter of a font only the first time it stands in runs of one font and size that follow each other.
/// </remarks>
internal sealed class TurnedText
{
    /// <summary>How many letters are gone over between two looks at the run's limits (FS-12 §6).</summary>
    private const int CheckpointInterval = 1_000;

    private readonly List<Piece> _pieces = [];
    private readonly ShapeTransform _turn;
    private readonly CellFonts _fonts;
    private readonly Action? _checkpoint;
    private int _seen;

    /// <summary>Measures a body.</summary>
    /// <param name="laid">What it draws, level: <c>text</c> ops and FS-06 §8's rule <c>fillRect</c>s.</param>
    /// <param name="turn">Where the turn takes its points, in sheet points.</param>
    /// <param name="fonts">The faces of its letters, with their outlines.</param>
    /// <param name="checkpoint">Called every so many letters, now and for each page, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="laid"/> or <paramref name="fonts"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">An op is neither a <c>text</c> nor a <c>fillRect</c>.</exception>
    internal TurnedText(IReadOnlyList<IrOp> laid, ShapeTransform turn, CellFonts fonts, Action? checkpoint)
    {
        ArgumentNullException.ThrowIfNull(laid);
        ArgumentNullException.ThrowIfNull(fonts);

        _turn = turn;
        _fonts = fonts;
        _checkpoint = checkpoint;

        (int Font, double SizePt) of = default;
        Dictionary<ushort, IrRect?> boxes = [];
        foreach (IrOp op in laid)
        {
            switch (op)
            {
                case IrTextOp text:
                    if (of != (text.FontId, text.SizePt))
                    {
                        of = (text.FontId, text.SizePt);
                        boxes = [];
                    }

                    if (Measured(text, boxes) is { } run)
                    {
                        _pieces.Add(run);
                        Runs++;
                    }

                    break;

                case IrFillRectOp rule:
                    if (PathBounds.TryMeasure([.. Outlined(rule)], out IrRect ink))
                    {
                        _pieces.Add(new Piece(rule, ink, default));
                    }

                    break;

                default:
                    throw new InvalidOperationException(
                        $"Text content is text and FS-06 §8's decoration rects; {op.Op} is neither.");
            }
        }
    }

    /// <summary>How many of its text runs have ink: W4208's <c>{count}</c>, whatever pages then show them.</summary>
    internal int Runs { get; }

    /// <summary>Whether it draws nothing.</summary>
    internal bool IsEmpty => _pieces.Count == 0;

    /// <summary>How far each run and each rule reaches, in sheet points.</summary>
    internal IEnumerable<IrRect> Ink => _pieces.Select(static piece => piece.Ink);

    /// <summary>What one part of a page shows of it, in paint order.</summary>
    /// <param name="page">Sheet points → the page's points.</param>
    /// <param name="region">The part, in the page's points.</param>
    /// <returns>
    /// The outlines, in sheet points: a <c>fillPath</c> for each run and each rule that the part shows something of. Of a
    /// run those letters that come near it, whole.
    /// </returns>
    internal List<IrOp> On(FrameTransform page, IrRect region)
    {
        List<IrOp> shown = [];
        foreach (Piece piece in _pieces)
        {
            Ask();
            if (!ShapeFramePlan.IsShown(piece.Ink, page, region))
            {
                continue;
            }

            switch (piece.Op)
            {
                case IrTextOp text when Outlined(text, piece.Letter, page, region) is { Count: > 0 } letters:
                    // Nonzero because the contours come back in the order and direction of the font: an even-odd fill
                    // would hollow out every counter that overlaps its outer contour.
                    shown.Add(new IrFillPathOp(letters, text.Rgba, IrFillRule.Nonzero));
                    break;

                case IrFillRectOp rule:
                    shown.Add(new IrFillPathOp(Outlined(rule), rule.Rgba, IrFillRule.Nonzero));
                    break;

                default:
                    break;
            }
        }

        return shown;
    }

    private List<IrPathSeg> Outlined(IrFillRectOp rule) => RotatedRuns.Quadrilateral(rule.Rect, new ShapeTextFrame(_turn));

    private List<IrPathSeg> Outlined(IrTextOp text, IrRect letter, FrameTransform page, IrRect region)
    {
        GlyphOutlineSource outlines = _fonts.OutlinesOf(text.FontId);
        double lean = Lean(text);
        var frame = new ShapeTextFrame(_turn);
        List<IrPathSeg> path = [];
        GlyphOrigin[] origins = GlyphPlacement.Resolve(text);
        for (int at = 0; at < origins.Length; at++)
        {
            Ask();
            if (ShapeFramePlan.IsShown(Placed(letter, origins[at]), page, region))
            {
                RotatedRuns.Add(path, outlines.Outline(text.Glyphs[at].Gid, text.SizePt), origins[at], frame, lean);
            }
        }

        return path;
    }

    /// <summary>How far a run reaches, or <see langword="null"/> where none of its letters has ink.</summary>
    /// <param name="text">The run.</param>
    /// <param name="boxes">The letters met so far in its font and size: each about its own origin, turned.</param>
    private Piece? Measured(IrTextOp text, Dictionary<ushort, IrRect?> boxes)
    {
        GlyphOutlineSource outlines = _fonts.OutlinesOf(text.FontId);
        double lean = Lean(text);
        var about = new ShapeTextFrame(_turn with { E = 0.0, F = 0.0 });
        IrRect? ink = null;
        IrRect? letter = null;
        GlyphOrigin[] origins = GlyphPlacement.Resolve(text);
        for (int at = 0; at < origins.Length; at++)
        {
            Ask();
            ushort gid = text.Glyphs[at].Gid;
            if (!boxes.TryGetValue(gid, out IrRect? box))
            {
                List<IrPathSeg> path = [];
                RotatedRuns.Add(path, outlines.Outline(gid, text.SizePt), default, about, lean);
                box = PathBounds.TryMeasure([.. path], out IrRect measured) ? measured : null;
                boxes.Add(gid, box);
            }

            if (box is { } own)
            {
                letter = Around(letter, own);
                ink = Around(ink, Placed(own, origins[at]));
            }
        }

        return ink is { } reached && letter is { } largest ? new Piece(text, reached, largest) : null;
    }

    private double Lean(IrTextOp text) => ShapeTextRules.Slant(_fonts.FaceOf(text.FontId));

    /// <summary>A box about a letter's origin, where the letter stands on the sheet.</summary>
    private IrRect Placed(IrRect box, GlyphOrigin origin)
    {
        (double x, double y) = _turn.Apply(origin.XPt, origin.YPt);
        return box with { X = box.X + x, Y = box.Y + y };
    }

    private static IrRect Around(IrRect? one, IrRect other)
    {
        if (one is not { } first)
        {
            return other;
        }

        double left = Math.Min(first.X, other.X);
        double top = Math.Min(first.Y, other.Y);
        return new IrRect(
            left,
            top,
            Math.Max(first.X + first.W, other.X + other.W) - left,
            Math.Max(first.Y + first.H, other.Y + other.H) - top);
    }

    private void Ask()
    {
        if (++_seen >= CheckpointInterval)
        {
            _seen = 0;
            _checkpoint?.Invoke();
        }
    }

    /// <summary>A run or a rule, as it stands before the turn.</summary>
    /// <param name="Op">The <c>text</c> or the <c>fillRect</c>.</param>
    /// <param name="Ink">How far it reaches, turned, in sheet points.</param>
    /// <param name="Letter">How far the letters of a run reach about their origins, all laid over each other, turned.</param>
    private readonly record struct Piece(IrOp Op, IrRect Ink, IrRect Letter);
}
