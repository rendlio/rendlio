namespace Rendlio.Text;

/// <summary>How high Excel makes a line of an axis's labels in one font, as ratios of the em (FS-05 §4.9).</summary>
/// <remarks>
/// Neither <see cref="FontMetrics"/>, which text is drawn with, nor <see cref="ShapeLineMetrics"/>: a chart keeps the leading
/// apart, and makes no difference between an East Asian font and any other.
/// </remarks>
/// <param name="Ascent">From the baseline to the top of the line; not negative.</param>
/// <param name="Descent">From the baseline to the bottom of the line; not negative.</param>
/// <param name="Leading">What stands between two lines of one label, and nowhere else; not negative.</param>
public sealed record ChartLineMetrics(double Ascent, double Descent, double Leading);
