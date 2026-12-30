namespace Rendlio.Text;

/// <summary>
/// The measures of a font that Windows programs size a line by, as ratios of the em: what GDI answers
/// for the same file, before any hinting.
/// </summary>
/// <remarks>
/// Not <see cref="FontMetrics"/>, which takes the <c>hhea</c> pair first (FS-06 §5) and is what text is
/// drawn with. Excel sizes its rows and columns through GDI, and GDI reads the <c>OS/2</c> Windows pair.
/// </remarks>
/// <param name="MaxDigitAdvance">The widest advance of U+0030..U+0039.</param>
/// <param name="Ascent"><c>OS/2.usWinAscent</c>.</param>
/// <param name="Descent"><c>OS/2.usWinDescent</c>; positive.</param>
/// <param name="ExternalLeading">
/// <c>max(0, hhea.lineGap - ((usWinAscent + usWinDescent) - (hhea.ascender - hhea.descender)))</c>.
/// </param>
public sealed record WindowsFontMetrics(double MaxDigitAdvance, double Ascent, double Descent, double ExternalLeading);
