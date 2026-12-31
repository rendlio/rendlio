namespace Rendlio.Model;

/// <summary>How a font's colour was written, where that decides more than the colour itself (FS-01 §6.9).</summary>
/// <remarks>
/// Excel gives a cell the text colour of its table's style only as long as the cell's own is the one of the Normal
/// font, and it compares what was written and not what it comes to: a cell in <c>rgb="FF000000"</c> stays black under
/// a style with white headings, one in <c>theme="1"</c> does not (measured, sheet <c>Loud</c> of
/// <c>tools/oracle-probe/fs01-table-paint.py</c>).
/// </remarks>
public enum FontColorKind
{
    /// <summary>A colour like any other: two of them are the same when they come to the same colour.</summary>
    Stated,

    /// <summary><c>auto</c>, or the palette's 64, which is the same: the colour of the system's text.</summary>
    Automatic,

    /// <summary><c>theme="1"</c> without a tint: the theme's own text colour, which Excel gives to new workbooks.</summary>
    ThemeText,
}
