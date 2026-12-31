namespace Rendlio.Text;

/// <summary>
/// How high Excel makes a line of a shape's text in one font, as ratios of the em (FS-19 §7.6).
/// </summary>
/// <remarks>
/// Neither <see cref="FontMetrics"/>, which text is drawn with, nor <see cref="WindowsFontMetrics"/>, which a cell's row
/// is sized by: a shape's text is laid out by a part of Office that has rules of its own.
/// </remarks>
/// <param name="Above">From the baseline to the top of the line, the font's leading included; not negative.</param>
/// <param name="Below">From the baseline to the bottom of the line; not negative.</param>
public sealed record ShapeLineMetrics(double Above, double Below);
