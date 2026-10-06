using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind the hand-authored FS-01 §6 style fixtures — <c>STY/theme-tints</c> and
/// <c>STY/indexed-palette</c> (§6.7), <c>STY/rowcol-precedence</c> (§6.2) and
/// <c>STY/numfmt-builtin-ids</c> (§6.3). Same contract as <see cref="ParseFixtures"/>: the
/// committed bytes are what the tests read, and this type exists so they can be rebuilt and
/// inspected rather than excavated.
/// </summary>
/// <remarks>
/// The expected colours in <see cref="ThemeTintCases"/> are <b>not</b> read back from Rendlio. They
/// were computed from FS-01 §6.7.2's four steps by an independent implementation and are recorded in
/// the fixture's <c>README.md</c>, so a test comparing the engine against them is double entry
/// rather than a tautology.
/// </remarks>
internal static class StyleFixtures
{
    /// <summary>FS-01 §6.7.2 — the <c>@theme</c> dk/lt swap and the tint algorithm.</summary>
    internal const string ThemeTints = "STY/theme-tints";

    /// <summary>FS-01 §6.7.1 — all 66 palette indices and the <c>indexedColors</c> override.</summary>
    internal const string IndexedPalette = "STY/indexed-palette";

    /// <summary>FS-01 §6.2 — <c>s(cell)</c>: cell <c>@s</c> vs row <c>@customFormat</c> vs col <c>@style</c>.</summary>
    internal const string RowColPrecedence = "STY/rowcol-precedence";

    /// <summary>FS-01 §6.3 — built-in ids 0–49 and a custom override of one of them.</summary>
    internal const string NumFmtBuiltInIds = "STY/numfmt-builtin-ids";

    /// <summary>The <c>input.xlsx</c> of a fixture directory.</summary>
    internal const string PrimaryInput = "input.xlsx";

    /// <summary>
    /// <see cref="IndexedPalette"/>'s second workbook: the same colour elements plus a partial
    /// <c>colors/indexedColors</c> list, so "override from index 0 upward, missing tail keeps the
    /// defaults" is falsifiable against the first.
    /// </summary>
    internal const string OverrideInput = "input-override.xlsx";

    /// <summary>
    /// The colour buried in the theme's <c>a:fmtScheme</c>. It is a <b>tripwire</b>: a reader that
    /// matched <c>a:srgbClr</c> by name instead of by position in the part would pick this up as a
    /// colour-scheme slot.
    /// </summary>
    internal const string FormatSchemeDecoy = "123456";

    /// <summary>
    /// The colour every slot of the theme's <c>a:extraClrSchemeLst</c> spare scheme carries — the
    /// second tripwire, for a reader that took the last <c>a:clrScheme</c> in the part rather than
    /// the one inside <c>a:themeElements</c>.
    /// </summary>
    internal const string ExtraSchemeDecoy = "FF00FF";

    /// <summary><c>a:fontScheme/a:majorFont/a:latin/@typeface</c> in <see cref="ThemeTints"/>.</summary>
    internal const string MajorLatinTypeface = "Cambria";

    /// <summary><c>a:fontScheme/a:minorFont/a:latin/@typeface</c> in <see cref="ThemeTints"/>.</summary>
    internal const string MinorLatinTypeface = "Calibri";

    /// <summary>The <c>@indexed</c> value <see cref="IndexedPalette"/> uses to reach W2005.</summary>
    internal const int OutOfPaletteIndex = 66;

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All => [ThemeTints, IndexedPalette, RowColPrecedence, NumFmtBuiltInIds];

    /// <summary>
    /// <see cref="RowColPrecedence"/>'s four <c>cellXfs</c> entries. Each marker carries its own
    /// custom <c>numFmtId</c>, so which one a cell resolved to is one unambiguous read-back rather
    /// than an inference from several attributes at once.
    /// </summary>
    internal static class PrecedenceXf
    {
        /// <summary>The schema default, and what "nothing states a format" resolves to.</summary>
        internal const int Default = 0;

        /// <summary>Named by <c>c/@s</c>.</summary>
        internal const int Cell = 1;

        /// <summary>Named by <c>row/@s</c> on a <c>customFormat</c> row.</summary>
        internal const int Row = 2;

        /// <summary>Named by <c>cols/col/@style</c>.</summary>
        internal const int Column = 3;
    }

    /// <summary>
    /// The <c>s(cell)</c> case matrix <see cref="RowColPrecedence"/> writes: the cell, what the
    /// markup around it states, and the <c>cellXfs</c> index §6.2 selects.
    /// </summary>
    internal static IReadOnlyList<PrecedenceCase> PrecedenceCases { get; } =
    [
        new("A1", "cell @s=1, row customFormat s=2, col style=3", PrecedenceXf.Cell),
        new("B1", "no cell @s, row customFormat s=2, col style=3", PrecedenceXf.Row),
        new("C1", "cell @s=0 written out, row customFormat s=2, col style=3", PrecedenceXf.Default),
        new("A2", "no cell @s, row s=2 but no customFormat, col style=3", PrecedenceXf.Column),
        new("D2", "no cell @s, no customFormat, covering col span states no @style", PrecedenceXf.Default),
        new("E2", "no cell @s, no customFormat, no col span covers the column", PrecedenceXf.Default),
        new("A3", "no cell @s, row states nothing, col style=3", PrecedenceXf.Column),
        new("E3", "no cell @s, row states nothing, no col span", PrecedenceXf.Default),
        new("A4", "no cell @s, row customFormat with no @s of its own, col style=3", PrecedenceXf.Default),
    ];

    /// <summary>
    /// The built-in <c>numFmtId</c>s <see cref="NumFmtBuiltInIds"/> puts on cells: FS-02 §16's
    /// implicit range, one <c>cellXfs</c> entry and one cell each.
    /// </summary>
    internal static IReadOnlyList<int> BuiltInNumberFormatIds { get; } = [.. Enumerable.Range(0, 50)];

    /// <summary>
    /// The built-in id <see cref="NumFmtBuiltInIds"/> redefines through its own <c>numFmts</c>
    /// entry — FS-01 §6.3's "custom table first", and the collision it says raises no warning.
    /// </summary>
    internal const int OverriddenBuiltInId = 5;

    /// <summary>The format code <see cref="OverriddenBuiltInId"/> is redefined to.</summary>
    /// <remarks>
    /// Nothing like FS-02 §16's <c>$#,##0_);($#,##0)</c> for that id, so a reader that fell back to
    /// the built-in table could not accidentally agree with it.
    /// </remarks>
    internal const string OverriddenFormatCode = "\"OVERRIDE\"0.000";

    /// <summary>
    /// The twelve <c>a:clrScheme</c> slots <see cref="ThemeTints"/> declares, in theme order. Every
    /// one is an <c>a:srgbClr</c>: the <c>a:sysClr</c> path is <c>STY/theme-sysclr-no-lastclr</c>'s
    /// subject, and mixing it in here would make a tint reading depend on the pinned system table.
    /// </summary>
    internal static IReadOnlyList<(string Slot, string Rgb)> ThemeTintSlots =>
    [
        ("dk1", "000000"),
        ("lt1", "FFFFFF"),
        ("dk2", "44546A"),
        ("lt2", "E7E6E6"),
        ("accent1", "4472C4"),
        ("accent2", "ED7D31"),
        ("accent3", "A5A5A5"),
        ("accent4", "FFC000"),
        ("accent5", "5B9BD5"),
        ("accent6", "70AD47"),
        ("hlink", "0563C1"),
        ("folHlink", "954F72"),
    ];

    /// <summary>
    /// The <c>(@theme, @tint)</c> pairs <see cref="ThemeTints"/> exercises, in the order its rows
    /// run: the four swap cases and the two hyperlink slots untinted, then <c>accent1</c> at tint 0
    /// as the "unchanged" control, then all six accents at ±0.25 and ±0.5.
    /// </summary>
    internal static IReadOnlyList<TintCase> ThemeTintCases { get; } = BuildTintCases();

    /// <summary>
    /// The <c>@indexed</c> values <see cref="IndexedPalette"/> writes as font colours: all 66 that
    /// §6.7.1 addresses, then <see cref="OutOfPaletteIndex"/>, which addresses nothing.
    /// </summary>
    internal static IReadOnlyList<int> IndexedFontCases { get; } =
        [.. Enumerable.Range(0, OutOfPaletteIndex + 1)];

    /// <summary>
    /// The two indices <see cref="IndexedPalette"/> also writes as a <c>bgColor</c>, where §6.7.1
    /// moves index 64 from black to white.
    /// </summary>
    internal static IReadOnlyList<int> IndexedBackgroundCases { get; } = [64, 65];

    /// <summary>
    /// The <c>rgbColor</c> entries <see cref="OverrideInput"/> declares, in file order — eight, so
    /// the 56 tail entries §6.7.1 leaves alone are falsifiable. Written as the 8-hex-digit ARGB the
    /// element takes; the alpha nibble pair is ignored at resolution (§6.7).
    /// </summary>
    internal static IReadOnlyList<string> PaletteOverride { get; } =
    [
        "FF102030",
        "FF203040",
        "FF304050",
        "FF405060",
        "FF506070",
        "FF607080",
        "FF708090",
        "FF8090A0",
    ];

    /// <summary>The files of one fixture directory, in the order they are written.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>File name relative to the fixture directory, and the bytes.</returns>
    internal static IReadOnlyList<(string FileName, byte[] Bytes)> Files(string fixture) => fixture switch
    {
        ThemeTints => [(PrimaryInput, BuildThemeTints())],
        IndexedPalette =>
        [
            (PrimaryInput, BuildIndexedPalette(withOverride: false)),
            (OverrideInput, BuildIndexedPalette(withOverride: true)),
        ],
        RowColPrecedence => [(PrimaryInput, BuildRowColPrecedence())],
        NumFmtBuiltInIds => [(PrimaryInput, BuildNumFmtBuiltInIds())],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown STY fixture."),
    };

    /// <summary>One row of <see cref="PrecedenceCases"/>.</summary>
    /// <param name="Reference">The cell, in A1 notation.</param>
    /// <param name="Markup">What the cell, its row and its column state — for the README's table.</param>
    /// <param name="ExpectedXf">The <c>cellXfs</c> index FS-01 §6.2's <c>s(cell)</c> selects.</param>
    internal sealed record PrecedenceCase(string Reference, string Markup, int ExpectedXf);

    /// <summary>One <c>(@theme, @tint)</c> pair and the colour FS-01 §6.7.2 computes for it.</summary>
    /// <param name="ThemeIndex">The <c>@theme</c> attribute value.</param>
    /// <param name="Slot">The slot it addresses after §6.7.2's dk/lt swap, for the README's table.</param>
    /// <param name="Tint">The <c>@tint</c> attribute value, or null to omit the attribute.</param>
    /// <param name="ExpectedRgb">The resolved colour as six hex digits, independently computed.</param>
    internal sealed record TintCase(int ThemeIndex, string Slot, double? Tint, string ExpectedRgb);

    private static List<TintCase> BuildTintCases()
    {
        var cases = new List<TintCase>
        {
            // The swap: @theme 0 is lt1 and 1 is dk1, 2 is lt2 and 3 is dk2 — the reverse of the
            // theme's own order, which is the single most load-bearing line of §6.7.2's table.
            new(0, "lt1", null, "FFFFFF"),
            new(1, "dk1", null, "000000"),
            new(2, "lt2", null, "E7E6E6"),
            new(3, "dk2", null, "44546A"),
            new(10, "hlink", null, "0563C1"),
            new(11, "folHlink", null, "954F72"),

            // §6.7.2 step 2's t = 0 arm, spelled out rather than omitted.
            new(4, "accent1", 0.0, "4472C4"),
        };

        (string Slot, string Minus50, string Minus25, string Plus25, string Plus50)[] accents =
        [
            ("accent1", "203864", "2F5597", "7395D3", "A2B9E2"),
            ("accent2", "843C0B", "C55A11", "F29E65", "F6BE98"),
            ("accent3", "535353", "7C7C7C", "BCBCBC", "D2D2D2"),
            ("accent4", "806000", "BF9000", "FFD040", "FFE080"),
            ("accent5", "1F4E79", "2E75B6", "84B4E0", "ADCDEA"),
            ("accent6", "385724", "548235", "93C572", "B7D8A1"),
        ];

        for (int accent = 0; accent < accents.Length; accent++)
        {
            (string slot, string minus50, string minus25, string plus25, string plus50) = accents[accent];
            int themeIndex = 4 + accent;
            cases.Add(new TintCase(themeIndex, slot, -0.5, minus50));
            cases.Add(new TintCase(themeIndex, slot, -0.25, minus25));
            cases.Add(new TintCase(themeIndex, slot, 0.25, plus25));
            cases.Add(new TintCase(themeIndex, slot, 0.5, plus50));
        }

        return cases;
    }

    private static byte[] BuildThemeTints()
    {
        IReadOnlyList<TintCase> cases = ThemeTintCases;
        var styles = new StringBuilder();
        AppendFonts(styles, [.. cases.Select(static one => ThemeColor("color", one.ThemeIndex, one.Tint))]);

        var fills = new StringBuilder();
        AppendBaseFills(fills);
        foreach (TintCase one in cases)
        {
            AppendSolidFill(fills, ThemeColor("fgColor", one.ThemeIndex, one.Tint));
        }

        AppendFills(styles, fills, cases.Count + 2);

        return Package(
            styles: Styles(styles.ToString(), colors: null, PairedFormats(cases.Count)),
            sheet: Sheet(cases.Count),
            theme: Theme());
    }

    /// <summary>
    /// <see cref="RowColPrecedence"/>: four distinguishable cell formats, one <c>cols</c> list with
    /// a styled span and an unstyled one, and the nine <c>s(cell)</c> cases of
    /// <see cref="PrecedenceCases"/>.
    /// </summary>
    /// <remarks>
    /// Rows and cells are written in ascending order and every <c>@r</c> is spelled, so §3's
    /// normalisation never runs and a W1030 in the report would be this generator's bug rather than
    /// the subject under test.
    /// </remarks>
    private static byte[] BuildRowColPrecedence()
    {
        var styles = new StringBuilder();
        styles.Append("""<numFmts count="3">""");
        styles.Append("""<numFmt numFmtId="164" formatCode="&quot;CELL&quot;0.0"/>""");
        styles.Append("""<numFmt numFmtId="165" formatCode="&quot;ROW&quot;0.0"/>""");
        styles.Append("""<numFmt numFmtId="166" formatCode="&quot;COL&quot;0.0"/>""");
        styles.Append("</numFmts>");
        AppendFonts(styles, []);
        var fills = new StringBuilder();
        AppendBaseFills(fills);
        AppendFills(styles, fills, 2);
        AppendBorders(styles);
        AppendCellStyleXfs(styles);
        styles.Append("""<cellXfs count="4">""");
        styles.Append("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");
        foreach (int id in (int[])[164, 165, 166])
        {
            styles.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="{id}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""");
        }

        styles.Append("</cellXfs>");
        AppendCellStyles(styles);

        var sheet = new StringBuilder();
        sheet.Append("<cols>");
        sheet.Append(
            CultureInfo.InvariantCulture,
            $"""<col min="1" max="3" width="14" customWidth="1" style="{PrecedenceXf.Column}"/>""");

        // Covers column D and states no @style: §6.2's condition is that a covering span *defines*
        // @style, so this one has to leave D2 at the default rather than end the search.
        sheet.Append("""<col min="4" max="4" width="14" customWidth="1"/>""");
        sheet.Append("</cols><sheetData>");
        sheet.Append(CultureInfo.InvariantCulture, $"""<row r="1" s="{PrecedenceXf.Row}" customFormat="1">""");
        sheet.Append(Cell("A1", PrecedenceXf.Cell));
        sheet.Append(Cell("B1", null));
        sheet.Append(Cell("C1", PrecedenceXf.Default));
        sheet.Append("</row>");
        sheet.Append(CultureInfo.InvariantCulture, $"""<row r="2" s="{PrecedenceXf.Row}">""");
        sheet.Append(Cell("A2", null)).Append(Cell("D2", null)).Append(Cell("E2", null));
        sheet.Append("</row>");
        sheet.Append("""<row r="3">""");
        sheet.Append(Cell("A3", null)).Append(Cell("E3", null));
        sheet.Append("</row>");
        sheet.Append("""<row r="4" customFormat="1">""");
        sheet.Append(Cell("A4", null));
        sheet.Append("</row></sheetData>");

        return Package(StyleSheet(styles.ToString()), Worksheet(sheet.ToString()), theme: null);
    }

    /// <summary>
    /// <see cref="NumFmtBuiltInIds"/>: one <c>cellXfs</c> entry per built-in id 0–49, one cell each,
    /// and a <c>numFmts</c> entry redefining <see cref="OverriddenBuiltInId"/>.
    /// </summary>
    private static byte[] BuildNumFmtBuiltInIds()
    {
        var styles = new StringBuilder();
        styles.Append("""<numFmts count="1">""");
        styles.Append(
            CultureInfo.InvariantCulture,
            $"""<numFmt numFmtId="{OverriddenBuiltInId}" formatCode="{Escape(OverriddenFormatCode)}"/>""");
        styles.Append("</numFmts>");
        AppendFonts(styles, []);
        var fills = new StringBuilder();
        AppendBaseFills(fills);
        AppendFills(styles, fills, 2);
        AppendBorders(styles);
        AppendCellStyleXfs(styles);
        styles.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{BuiltInNumberFormatIds.Count}">""");
        foreach (int id in BuiltInNumberFormatIds)
        {
            styles.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="{id}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""");
        }

        styles.Append("</cellXfs>");
        AppendCellStyles(styles);

        var sheet = new StringBuilder("<sheetData>");
        for (int index = 0; index < BuiltInNumberFormatIds.Count; index++)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}">""");
            sheet.Append(Cell(FormattableString.Invariant($"A{index + 1}"), index));
            sheet.Append("</row>");
        }

        sheet.Append("</sheetData>");

        return Package(StyleSheet(styles.ToString()), Worksheet(sheet.ToString()), theme: null);
    }

    /// <summary>One numeric cell, with <c>@s</c> written only when <paramref name="styleXf"/> is given.</summary>
    private static string Cell(string reference, int? styleXf) => styleXf is int xf
        ? FormattableString.Invariant($"""<c r="{reference}" s="{xf}"><v>1.5</v></c>""")
        : FormattableString.Invariant($"""<c r="{reference}"><v>1.5</v></c>""");

    private static void AppendBorders(StringBuilder styles) => styles.Append(
        """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");

    private static void AppendCellStyleXfs(StringBuilder styles) => styles.Append(
        """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");

    private static void AppendCellStyles(StringBuilder styles)
    {
        styles.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        styles.Append("""<dxfs count="0"/>""");
    }

    private static string StyleSheet(string body) => FormattableString.Invariant(
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}">{body}</styleSheet>""");

    private static string Worksheet(string body) => FormattableString.Invariant(
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{Main}">{body}</worksheet>""");

    private static string Escape(string text) => text.Replace("\"", "&quot;", StringComparison.Ordinal);

    private static byte[] BuildIndexedPalette(bool withOverride)
    {
        IReadOnlyList<int> indices = IndexedFontCases;
        var styles = new StringBuilder();
        AppendFonts(styles, [.. indices.Select(static index => IndexedColor("color", index))]);

        var fills = new StringBuilder();
        AppendBaseFills(fills);
        foreach (int index in indices)
        {
            AppendSolidFill(fills, IndexedColor("fgColor", index));
        }

        // §6.7.1 resolves index 64 to black everywhere except as a fill bgColor, where it is white.
        // A non-solid pattern is used so bgColor is not ignored (§6.5).
        foreach (int index in IndexedBackgroundCases)
        {
            fills.Append(
                CultureInfo.InvariantCulture,
                $"""<fill><patternFill patternType="lightGray">{IndexedColor("fgColor", 8)}{IndexedColor("bgColor", index)}</patternFill></fill>""");
        }

        int fillCount = indices.Count + IndexedBackgroundCases.Count + 2;
        AppendFills(styles, fills, fillCount);

        string? colors = withOverride
            ? "<colors><indexedColors>"
                + string.Concat(PaletteOverride.Select(static rgb => $"""<rgbColor rgb="{rgb}"/>"""))
                + "</indexedColors></colors>"
            : null;

        // The two background fills sit after the solid ones, so they need cell formats of their own
        // or nothing in the workbook would reference them.
        List<(int FontId, int FillId)> formats = PairedFormats(indices.Count);
        for (int background = 0; background < IndexedBackgroundCases.Count; background++)
        {
            formats.Add((1, indices.Count + 2 + background));
        }

        return Package(
            styles: Styles(styles.ToString(), colors, formats),
            sheet: Sheet(formats.Count),
            theme: null);
    }

    // cellXfs entry n pairs font n+1 with fill n+2, so cell n names colour element n twice — once as
    // text and once as a fill — and the styles-core child can assert the two agree.
    private static List<(int FontId, int FillId)> PairedFormats(int count) =>
        [.. Enumerable.Range(0, count).Select(static index => (index + 1, index + 2))];

    private static string ThemeColor(string element, int themeIndex, double? tint)
    {
        // "0.#####" and the invariant culture: a comma decimal separator would not be an xsd:double,
        // and the fixture must read the same on every host.
        string tintAttribute = tint is double value
            ? FormattableString.Invariant($" tint=\"{value.ToString("0.#####", CultureInfo.InvariantCulture)}\"")
            : string.Empty;

        return FormattableString.Invariant($"<{element} theme=\"{themeIndex}\"{tintAttribute}/>");
    }

    private static string IndexedColor(string element, int index) =>
        FormattableString.Invariant($"<{element} indexed=\"{index}\"/>");

    private static void AppendFonts(StringBuilder styles, IReadOnlyList<string> colors)
    {
        // Font 0 is the workbook default and carries no colour of its own, so the colour under test
        // is never font 0 — which is what lets a later assertion tell "resolved" from "defaulted".
        var fonts = new StringBuilder("""<font><sz val="11"/><name val="Calibri"/></font>""");
        foreach (string color in colors)
        {
            fonts.Append(CultureInfo.InvariantCulture, $"""<font><sz val="11"/><name val="Calibri"/>{color}</font>""");
        }

        styles.Append(CultureInfo.InvariantCulture, $"""<fonts count="{colors.Count + 1}">{fonts}</fonts>""");
    }

    // Fills 0 and 1 are the two every Excel workbook opens with; a producer that omits them shifts
    // every later fillId, so they are written.
    private static void AppendBaseFills(StringBuilder fills) => fills.Append(
        """<fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>""");

    private static void AppendSolidFill(StringBuilder fills, string foreground) => fills.Append(
        CultureInfo.InvariantCulture,
        $"""<fill><patternFill patternType="solid">{foreground}</patternFill></fill>""");

    private static void AppendFills(StringBuilder styles, StringBuilder fills, int count) => styles.Append(
        CultureInfo.InvariantCulture,
        $"""<fills count="{count}">{fills}</fills>""");

    private static string Styles(
        string fontsAndFills,
        string? colors,
        List<(int FontId, int FillId)> cellFormats)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        xml.Append(fontsAndFills);
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{cellFormats.Count}">""");
        foreach ((int fontId, int fillId) in cellFormats)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="0" fontId="{fontId}" fillId="{fillId}" borderId="0" xfId="0" applyFont="1" applyFill="1"/>""");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("""<dxfs count="0"/>""");
        if (colors is not null)
        {
            // `colors` is the LAST child of styleSheet in CT_Stylesheet's sequence.
            xml.Append(colors);
        }

        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    private static string Sheet(int rows)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}"><sheetData>""");
        for (int index = 0; index < rows; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<row r="{index + 1}"><c r="A{index + 1}" s="{index}" t="inlineStr"><is><t>{index}</t></is></c></row>""");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The theme part of <see cref="ThemeTints"/>: the twelve slots under test, the font scheme §6.4
    /// reads, and two tripwires — an <c>a:srgbClr</c> inside <c>a:fmtScheme</c> and a whole spare
    /// <c>a:clrScheme</c> inside <c>a:extraClrSchemeLst</c>, neither of which may be read.
    /// </summary>
    private static string Theme()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<a:theme xmlns:a="{DrawingMl}" name="RendlioTintFixture">""");
        xml.Append("<a:themeElements>");
        xml.Append("""<a:clrScheme name="RendlioTintFixture">""");
        foreach ((string slot, string rgb) in ThemeTintSlots)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:{slot}><a:srgbClr val="{rgb}"/></a:{slot}>""");
        }

        xml.Append("</a:clrScheme>");
        xml.Append("""<a:fontScheme name="RendlioTintFixture">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<a:majorFont><a:latin typeface="{MajorLatinTypeface}"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<a:minorFont><a:latin typeface="{MinorLatinTypeface}"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont>""");
        xml.Append("</a:fontScheme>");
        xml.Append("""<a:fmtScheme name="RendlioTintFixture">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<a:fillStyleLst><a:solidFill><a:srgbClr val="{FormatSchemeDecoy}"/></a:solidFill></a:fillStyleLst>""");
        xml.Append("<a:lnStyleLst/><a:effectStyleLst/><a:bgFillStyleLst/>");
        xml.Append("</a:fmtScheme>");
        xml.Append("</a:themeElements>");
        xml.Append("<a:objectDefaults/>");
        xml.Append("""<a:extraClrSchemeLst><a:extraClrScheme><a:clrScheme name="Decoy">""");
        foreach ((string slot, string _) in ThemeTintSlots)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:{slot}><a:srgbClr val="{ExtraSchemeDecoy}"/></a:{slot}>""");
        }

        xml.Append("</a:clrScheme></a:extraClrScheme></a:extraClrSchemeLst>");
        xml.Append("</a:theme>");
        return xml.ToString();
    }

    private static byte[] Package(string styles, string sheet, string? theme)
    {
        List<(string PartName, string Type)> overrides =
        [
            ("/xl/workbook.xml", TestPackage.WorkbookType),
            ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
            ("/xl/styles.xml", StylesContentType),
        ];

        List<Rel> workbookRels =
        [
            Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
            Rel.Office("rId2", "styles", "styles.xml"),
        ];

        if (theme is not null)
        {
            overrides.Add(("/xl/theme/theme1.xml", ThemeContentType));
            workbookRels.Add(Rel.Office("rId3", "theme", "theme/theme1.xml"));
        }

        List<(string Name, string Content)> parts =
        [
            ("[Content_Types].xml", TestPackage.ContentTypes([.. overrides])),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels([.. workbookRels])),
            ("xl/worksheets/sheet1.xml", sheet),
            ("xl/styles.xml", styles),
        ];

        if (theme is not null)
        {
            parts.Add(("xl/theme/theme1.xml", theme));
        }

        return TestPackage.Of([.. parts]);
    }
}
