using System.Collections.Frozen;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// How high Excel makes a line of a shape's text in the font the file names, whatever font is drawn in its place
/// (FS-19 §7.6).
/// </summary>
/// <remarks>
/// <para>
/// Most fonts have in a shape the numbers they have in a cell (<see cref="ExcelFonts"/>). <see cref="Rows"/> holds the
/// ones that differ, and fonts nobody has asked about in a cell. Every number in it is what
/// <see cref="FontMeasurement.ReadShapeLineMetrics"/> reads out of the font's own file, and each was held against
/// Excel's page: within 0.2 pt at 24 pt (Excel 16.0 build 20625, 31 December 2026,
/// <c>tools/oracle-probe/fs19-shapes.py</c>, book "faces").
/// </para>
/// <para>
/// A row has the numbers of the regular style. The bold and the italic of nearly all of them have the same; those of
/// Ebrima, Goudy Old Style, Calisto MT and Bell MT differ by up to 0.07 em.
/// </para>
/// <para>
/// A name that Windows does not know is Calibri in a shape, where a cell takes Arial.
/// </para>
/// </remarks>
internal static class ShapeLines
{
    /// <summary>What a font takes above and below the baseline, in 1/2048 em, and the families that take it.</summary>
    private static readonly (int Above, int Below, string Families)[] Rows =
    [
        (1923, 577, "Aptos, Aptos Display, Aptos Narrow"),

        // As in the files that are bundled here. The cells' table has the numbers of another version of both.
        (1843, 512, "Caladea"),
        (1900, 700, "Gelasio"),

        // The East Asian ones, three tenths higher than their files say.
        (2067, 595, "MS Gothic, MS PGothic, MS UI Gothic, MS Mincho, MS PMincho, SimHei, SimSun, NSimSun, SimSun-ExtB, KaiTi, FangSong"),
        (2065, 597, "Batang, Dotum, Gulim"),
        (1947, 715, "MingLiU, PMingLiU"),
        (1979, 795, "DengXian"),
        (2638, 904, "Malgun Gothic, Malgun Gothic Semilight"),
        (2612, 930, "Microsoft JhengHei"),
        (2572, 941, "Microsoft YaHei"),
        (2470, 911, "Microsoft YaHei UI"),
        (2632, 1362, "Meiryo"),
        (2412, 1014, "Yu Gothic"),
        (2421, 1005, "Yu Gothic Light"),
        (2619, 923, "Yu Gothic UI"),
        (2433, 993, "Yu Mincho"),

        // Fonts that come with Windows and Office.
        (2210, 514, "Segoe UI Semilight, Segoe UI Black, Segoe UI Symbol, Segoe UI Emoji, Segoe UI Variable, Nirmala UI, Leelawadee UI"),
        (2601, 1014, "Segoe Print"),
        (2230, 1014, "Segoe Script"),
        (2181, 578, "Segoe Pro Semibold"),
        (1950, 550, "Candara Light, Corbel Light"),
        (1900, 480, "Cascadia Code, Cascadia Mono"),
        (1946, 455, "Cambria Math"),
        (1938, 432, "Arial Rounded MT Bold"),
        (1972, 512, "Avenir Next LT Pro"),
        (2036, 422, "Bahnschrift"),
        (1731, 546, "Bell MT"),
        (1878, 578, "Bodoni MT"),
        (1894, 470, "Calisto MT"),
        (2020, 442, "Century Schoolbook"),
        (2267, 514, "Ebrima"),
        (1877, 445, "Franklin Gothic Book"),
        (1972, 486, "Goudy Old Style"),
        (2021, 436, "Lato"),
        (1980, 432, "Lucida Bright"),
        (1678, 620, "Monotype Corsiva"),
        (2059, 430, "MS Reference Sans Serif"),
        (2189, 600, "Noto Sans, Open Sans"),
        (2155, 1068, "Papyrus"),
        (1679, 668, "Perpetua"),
        (1946, 512, "Roboto"),
        (2063, 498, "Sitka Text"),
        (2062, 635, "Sylfaen"),
        (1753, 477, "Tw Cen MT"),
        (1694, 494, "Tw Cen MT Condensed"),
        (2025, 512, "Univers"),

        // Names of other systems and other times, for which Office has a font of its own choice: Arial, Times New
        // Roman, Courier New, Palatino Linotype and Microsoft Sans Serif.
        (1921, 434, "Helvetica, Helvetica Neue, Helv, Geneva, Arial Unicode MS"),
        (1912, 443, "Times, Tms Rmn, New York"),
        (1705, 615, "Courier"),
        (2150, 613, "Palatino"),
        (1888, 430, "MS Sans Serif"),
    ];

    /// <summary>Calibri's, which Excel takes for a name that is on no list.</summary>
    private static readonly ShapeLineMetrics Unknown = Line(1950, 550);

    private static readonly FrozenDictionary<string, ShapeLineMetrics> Measured = Rows
        .SelectMany(static row => row.Families.Split(", ").Select(family => (family, Line(row.Above, row.Below))))
        .ToFrozenDictionary(static row => row.family, static row => row.Item2, StringComparer.OrdinalIgnoreCase);

    /// <summary>The height of a line in the font a text names.</summary>
    /// <param name="face">The face that is drawn, with the request it was resolved for.</param>
    /// <param name="known">
    /// Whether that is the height of the font itself: <see langword="false"/> where a font that Excel may have, and
    /// this engine does not know, is taken to be Calibri.
    /// </param>
    /// <returns>The two parts of the line, as ratios of the em.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    internal static ShapeLineMetrics Of(ResolvedFont face, out bool known)
    {
        ArgumentNullException.ThrowIfNull(face);

        if (string.Equals(face.UsedFamily, face.Requested.Family.Trim(), StringComparison.OrdinalIgnoreCase)
            && face.FontBytes is { Length: > 0 })
        {
            known = true;
            return FontMeasurement.ReadShapeLineMetrics(face);
        }

        known = TryGet(face.Requested, out ShapeLineMetrics? line);
        return line ?? Unknown;
    }

    /// <summary>The height of a line in a font by its name alone.</summary>
    /// <param name="key">The family and the two toggles.</param>
    /// <param name="line">The two parts of the line, where the tables have the font.</param>
    /// <returns><see langword="true"/> when they have it.</returns>
    internal static bool TryGet(FontKey key, out ShapeLineMetrics? line)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (!Measured.TryGetValue(ExcelFonts.NameOf(key.Family), out line)
            && ExcelFonts.TryGet(key, out ExcelFont? font))
        {
            line = new ShapeLineMetrics(font!.Ascent + font.Leading, font.Descent);
        }

        return line is not null;
    }

    private static ShapeLineMetrics Line(int above, int below) => new(above / ExcelFonts.DesignUnits, below / ExcelFonts.DesignUnits);
}
