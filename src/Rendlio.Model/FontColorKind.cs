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
    /// <summary>No colour, or <c>auto</c>, which is the same.</summary>
    Automatic,

    /// <summary>The palette's 64, the colour of the system's text: not the same as <see cref="Automatic"/>.</summary>
    SystemText,

    /// <summary><c>theme="1"</c> without a tint: the theme's own text colour, which Excel gives to new workbooks.</summary>
    ThemeText,

    /// <summary>Another colour of the theme.</summary>
    Theme,

    /// <summary>Another colour of the palette.</summary>
    Indexed,

    /// <summary>A colour by its three parts.</summary>
    Stated,
}
