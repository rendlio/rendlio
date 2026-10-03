namespace Rendlio.Model;

/// <summary>
/// A hyperlink over a range of cells (FS-01 §4.8). Parsed always; at M1 it has no visual effect
/// and is reported as <c>F-PARSE-hyperlinks</c> status <c>skipped</c>, and at M4 the PDF emitter
/// turns it into a link annotation.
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
