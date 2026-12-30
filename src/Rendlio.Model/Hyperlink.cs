namespace Rendlio.Model;

/// <summary>
/// A hyperlink over a range of cells (FS-01 §4.8). It changes nothing that is drawn; the layout makes a
/// clickable area of it (FS-03 §15).
/// </summary>
/// <param name="Range">The <c>@ref</c> range the link covers.</param>
/// <param name="ExternalUri">
/// The target from the sheet's relationships (<c>TargetMode="External"</c>), or
/// <see langword="null"/> for an internal link. Recorded verbatim and never dereferenced.
/// </param>
/// <param name="Location">The <c>@location</c> anchor within the workbook, or <see langword="null"/>.</param>
/// <param name="Tooltip">The <c>@tooltip</c>, or <see langword="null"/>.</param>
public sealed record Hyperlink(
    CellRange Range,
    string? ExternalUri,
    string? Location,
    string? Tooltip);

/// <summary>
/// A cell whose formula calls <c>HYPERLINK</c>, which makes a link of it as a <see cref="Hyperlink"/> does
/// (FS-01 §4.8). The text is kept as it was written; what address it gives is the layout's to find out.
/// </summary>
/// <param name="Cell">The cell.</param>
/// <param name="Text">The formula, without the equals sign.</param>
/// <param name="WrittenFor">
/// The cell the text was written for. It is <paramref name="Cell"/> itself except for a formula that was
/// filled into several cells: the file has the text once, and each relative reference in it moves by as
/// much as the cell does.
/// </param>
public sealed record LinkFormula(CellRef Cell, string Text, CellRef WrittenFor);
