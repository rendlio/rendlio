namespace Rendlio.NumberFormats;

/// <summary>
/// One piece of a formatted cell's display (FS-02 §1). The engine emits glyph runs plus the two
/// width-dependent markers it cannot resolve itself: layout knows the cell width and the cell
/// font, so it expands fills and advances skips (§17).
/// </summary>
/// <remarks>
/// The hierarchy is closed — the constructor is inaccessible outside this file — so the three
/// records below are the whole vocabulary FS-03 has to switch over.
/// </remarks>
public abstract record OutSegment
{
    private protected OutSegment()
    {
    }
}

/// <summary>A literal glyph run (§1).</summary>
/// <param name="Text">The characters to draw. Adjacent runs are coalesced before comparison (§18).</param>
public sealed record OutText(string Text) : OutSegment;

/// <summary>
/// A <c>*x</c> fill (§1, §17): repeat <paramref name="Ch"/> to fill the remaining cell width.
/// Layout resolves the count as <c>floor(remainingCellWidth / advance(Ch))</c>, minimum 0.
/// </summary>
/// <param name="Ch">The character to repeat.</param>
public sealed record OutFill(char Ch) : OutSegment;

/// <summary>
/// A <c>_x</c> skip (§1, §17): advance by the width of <paramref name="Ch"/> in the cell font,
/// drawing nothing. This is how accounting formats keep <c>()</c> columns aligned.
/// </summary>
/// <param name="Ch">The character whose advance is consumed.</param>
public sealed record OutSkip(char Ch) : OutSegment;
