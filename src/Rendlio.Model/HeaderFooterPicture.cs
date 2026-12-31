namespace Rendlio.Model;

/// <summary>
/// One picture of a sheet's headers and footers: what a <c>&amp;G</c> stands for (FS-01 §4.12), read from the
/// VML part the worksheet's <c>legacyDrawingHF</c> names.
/// </summary>
/// <param name="Place">
/// The shape's id, which is all that ties a picture to its <c>&amp;G</c>: <c>L</c>, <c>C</c> or <c>R</c> for the
/// section, <c>H</c> or <c>F</c> for header or footer, then <c>EVEN</c>, <c>FIRST</c> or nothing for the odd
/// pages — <c>LH</c>, <c>CFEVEN</c>. In capitals, however the part spells it.
/// </param>
/// <param name="WidthPt">The width Excel prints it at, in points, before the sheet's scale.</param>
/// <param name="HeightPt">The height, likewise.</param>
/// <param name="Source">Where its bytes are, as for a picture on the sheet.</param>
/// <param name="ImagePartName">The media part, for <see cref="PictureSource.Embedded"/>; <see langword="null"/> otherwise.</param>
/// <param name="Crop">What the shape cuts off its source, or <see langword="null"/>. The size is what is left.</param>
/// <param name="Constructs">
/// The effects on its colours, and the markup that is not read, by name; <see langword="null"/> for a picture with neither.
/// </param>
public sealed record HeaderFooterPicture(
    string Place,
    double WidthPt,
    double HeightPt,
    PictureSource Source,
    string? ImagePartName,
    PictureCrop? Crop = null,
    PictureConstructs? Constructs = null);
