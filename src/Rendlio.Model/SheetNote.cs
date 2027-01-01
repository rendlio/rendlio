namespace Rendlio.Model;

/// <summary>
/// One note of a sheet (FS-01 §4.14), read only where the sheet's print settings ask for its notes
/// (<see cref="PageSetup.Notes"/>).
/// </summary>
/// <param name="Cell">The cell the note belongs to.</param>
/// <param name="Text">
/// Its text. The properties of its runs are read only for a sheet that prints its notes as displayed: at the end of a
/// sheet they do not count.
/// </param>
/// <param name="IsThreaded">
/// Whether it only stands for a threaded comment, which Excel prints with its author and its time and never
/// shows on the sheet.
/// </param>
/// <param name="Box">The box it is shown in, or <see langword="null"/> when the workbook states none.</param>
public sealed record SheetNote(CellRef Cell, RichText Text, bool IsThreaded, NoteBox? Box);

/// <summary>The box of a note, as the sheet's legacy drawing states it.</summary>
/// <param name="Anchor">Where it stands, or <see langword="null"/> when its anchor is no eight numbers.</param>
/// <param name="Printed">Whether it is printed where the notes are printed as displayed: it is shown, and not set not to print.</param>
/// <param name="Order">Its <c>z-index</c>: of two boxes the one with the larger number is drawn over the other.</param>
/// <param name="Fill">Its colour, with the share of it that is seen, or <see langword="null"/> for none.</param>
/// <param name="Line">Its outline, or <see langword="null"/> for none.</param>
/// <param name="ArrowColor">The colour of the line and the arrow that point at the cell, which it has without an outline too.</param>
/// <param name="Shadow">Its shadow, or <see langword="null"/> for none.</param>
/// <param name="Horizontal">How its lines are aligned.</param>
/// <param name="Vertical">Where its lines stand in it.</param>
/// <param name="Margins">What it keeps free around its text, or <see langword="null"/> where that is left to Excel.</param>
/// <param name="Constructs">What it states beyond these and is not drawn, by the names the markup gives them.</param>
public sealed record NoteBox(
    DrawingAnchor? Anchor,
    bool Printed,
    int Order,
    Rgba? Fill,
    NoteBoxLine? Line,
    Rgba ArrowColor,
    NoteBoxShadow? Shadow,
    HorizontalAlignment Horizontal,
    VerticalAlignment Vertical,
    NoteBoxMargins? Margins,
    IReadOnlyList<string> Constructs);

/// <summary>The margins of a note's text, inside the outline of its box, in points.</summary>
/// <param name="LeftPt">At the left.</param>
/// <param name="TopPt">Above.</param>
/// <param name="RightPt">At the right.</param>
/// <param name="BottomPt">Below.</param>
public sealed record NoteBoxMargins(double LeftPt, double TopPt, double RightPt, double BottomPt);

/// <summary>The outline of a note's box.</summary>
/// <param name="Color">Its colour.</param>
/// <param name="WidthPt">Its width, in points.</param>
/// <param name="Dash">Lines and gaps in turn, in widths of the line; <see langword="null"/> for a solid one.</param>
public sealed record NoteBoxLine(Rgba Color, double WidthPt, IReadOnlyList<double>? Dash);

/// <summary>The shadow of a note's box: the box once more, in one colour, beside it and under it.</summary>
/// <param name="Color">Its colour, with the share of it that is seen.</param>
/// <param name="RightPt">How far right of the box it stands, in points.</param>
/// <param name="DownPt">How far below it.</param>
/// <param name="IsObscured">Whether the box hides it where it covers it, also one without a fill or with one that lets see through it.</param>
public sealed record NoteBoxShadow(Rgba Color, double RightPt, double DownPt, bool IsObscured);
