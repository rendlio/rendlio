namespace Rendlio.Text;

/// <summary>
/// Whether one call to a per-cell front of this module is the occasion the cell's FS-06 entries are
/// recorded on — the one fact about a cell that this module cannot see and its caller can.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every entry FS-06 §6's opening paragraph lists is worded at the cell, and the pass that asks for them does not
/// run per cell.</b> FS-03 §8's cell pass runs per cell <em>and per page</em>: §6.1's repeated title
/// band lays one sheet row out again on every page that repeats it, and §8.9's merged range is drawn
/// by every page its union reaches. <see cref="TextShaper.ShapeCell"/>,
/// <see cref="TextShaper.ShapeVertical"/> and <see cref="TextDecorator.DecorateCell"/> each record
/// once per call, which is once per cell only if the caller calls once per cell — and a caller that
/// draws a title row on four pages publishes four <c>F-TXT-shaping</c> occurrences, four W5004s and
/// four <c>F-TXT-cjk</c> rows for one cell. That makes every count this module contributes to the
/// compat report a property of the paper rather than of the workbook: the same sheet at another
/// <c>@paperSize</c>, <c>@scale</c> or print area publishes different numbers for identical ink.
/// </para>
/// <para>
/// <b>The answer is the caller's because the question is the caller's.</b> §6's input is one visual
/// line segment and a location; nothing that reaches this module carries a page, a print area or a
/// title band, so a front that de-duplicated by location would be inventing a cadence for callers
/// whose unit genuinely is the page — FS-03 §11's header and footer are drawn once per page and are
/// not cells at all. So the front keeps the contract its documentation already claims, once per
/// cell, and the caller that knows how many times it is about to ask supplies which call that is.
/// FS-03 §8's pass answers it from the ledger it already holds for its own records, asked once for
/// the drawing and handed to every front the drawing reaches.
/// </para>
/// <para>
/// <b>What is gated is the report and nothing else.</b> A <see cref="Repeat"/> call shapes, decorates
/// and returns exactly what a <see cref="First"/> call returns — the page really does draw the ink
/// again — and FS-06 §11.1's glyph union is accumulated on every call either way, because a subset
/// missing the gids a later page drew is a PDF of <c>.notdef</c> boxes.
/// </para>
/// </remarks>
public enum CellOccasion
{
    /// <summary>
    /// The cell's first drawing, and so the occasion its entries are recorded on. The default for
    /// every entry point that takes one: it is the only answer a caller with no pagination can give,
    /// and it is the answer that was implied before this question was asked.
    /// </summary>
    First,

    /// <summary>
    /// A later page's drawing of a cell already recorded. The same ink, and no second entry — the
    /// page is re-executing one decision rather than taking another (FS-00 §3 R2).
    /// </summary>
    Repeat,
}
