using System.Globalization;
using System.Text;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind the hand-authored FS-01 §6 style fixtures — <c>STY/theme-tints</c> and
/// <c>STY/indexed-palette</c> (§6.7), <c>STY/rowcol-precedence</c> (§6.2),
/// <c>STY/numfmt-builtin-ids</c> (§6.3), <c>STY/fonts-theme-scheme</c> (§6.4),
/// <c>STY/pattern-fills-all</c> and <c>STY/gradient-m1</c> (§6.5),
/// <c>STY/borders-all-styles</c> (§6.6), <c>STY/alignment-model</c> (§6.8) and
/// <c>STY/dxf-records</c> (§6.2's dxf tail). Same contract as
/// <see cref="ParseFixtures"/>: the committed bytes are what the tests read, and this type exists
/// so they can be rebuilt and inspected rather than excavated.
/// </summary>
/// <remarks>
/// The expected colours in <see cref="ThemeTintCases"/>, <see cref="PatternFillCases"/> and
/// <see cref="GradientCases"/> are <b>not</b> read back from Rendlio. They were computed from
/// FS-01 §6.7.2's four steps and from §6.5's blend and interpolation rules by an independent
/// implementation, and are recorded in each fixture's <c>README.md</c> — so a test comparing the
/// engine against them is double entry rather than a tautology.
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

    /// <summary>FS-01 §6.4 — the font record, and the theme <c>fontScheme</c> a <c>scheme</c> selects.</summary>
    internal const string FontsThemeScheme = "STY/fonts-theme-scheme";

    /// <summary>FS-01 §6.5 — all 19 <c>ST_PatternType</c> values and the M1 coverage blend.</summary>
    internal const string PatternFillsAll = "STY/pattern-fills-all";

    /// <summary>FS-01 §6.5 — <c>gradientFill</c> parsed in full and painted as its M1 midpoint.</summary>
    internal const string GradientM1 = "STY/gradient-m1";

    /// <summary>FS-01 §6.6 — all 14 <c>ST_BorderStyle</c> values, the five sides, the two flags.</summary>
    internal const string BordersAllStyles = "STY/borders-all-styles";

    /// <summary>FS-01 §6.8 — the alignment model contract, every enum and the rotation model.</summary>
    internal const string AlignmentModel = "STY/alignment-model";

    /// <summary>FS-01 §6.2's tail — <c>dxf</c> records as per-property nullable overrides.</summary>
    internal const string DxfRecords = "STY/dxf-records";

    /// <summary>The <c>input.xlsx</c> of a fixture directory.</summary>
    internal const string PrimaryInput = "input.xlsx";

    /// <summary>
    /// <see cref="IndexedPalette"/>'s second workbook: the same colour elements plus a partial
    /// <c>colors/indexedColors</c> list, so "override from index 0 upward, missing tail keeps the
    /// defaults" is falsifiable against the first.
    /// </summary>
    internal const string OverrideInput = "input-override.xlsx";

    /// <summary>
    /// <see cref="DxfRecords"/>' second workbook: the three <c>dxf</c> shapes <c>CT_Dxf</c> and
    /// <c>CT_NumFmt</c> forbid, which desktop Excel refuses to open. They are a workbook of their
    /// own so the fixture's main input stays an ordinary readable file — the split
    /// <c>STY/theme-sysclr-no-lastclr</c> already makes for the same reason.
    /// </summary>
    internal const string SchemaInvalidInput = "input-schema-invalid.xlsx";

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

    /// <summary>
    /// Entries per <c>a:fmtScheme</c> style list in <see cref="FontsThemeScheme"/>'s and
    /// <see cref="BordersAllStyles"/>' theme — <c>CT_StyleMatrix</c>'s <c>minOccurs</c>
    /// (ECMA-376 Part 1 §20.1.4.1.14), which desktop Excel enforces.
    /// </summary>
    internal const int StyleMatrixMinimum = 3;

    /// <summary>
    /// How many fills <see cref="AppendBaseFills"/> writes — and therefore the <c>fillId</c> of the
    /// first fill after them.
    /// </summary>
    internal const int BaseFillCount = 2;

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>
    /// The <c>fgColor</c> every colour-stating fill of <see cref="PatternFillsAll"/> declares
    /// (255, 128, 0).
    /// </summary>
    /// <remarks>
    /// Chosen with <see cref="PatternBackground"/> so the pair is far apart in every channel — a
    /// reader that swapped foreground for background would produce a wildly different colour rather
    /// than a nearly identical one — and so that the <c>c = 0.5</c> patterns land on an exact
    /// <c>x.5</c> in the red and blue channels, which is what makes §6.5's "rounded half away from
    /// zero" falsifiable from a fixture at all.
    /// </remarks>
    internal const string PatternForeground = "FFFF8000";

    /// <summary>The <c>bgColor</c> those fills declare (0, 64, 255).</summary>
    internal const string PatternBackground = "FF0040FF";

    /// <summary>
    /// <c>a:majorFont/a:latin/@typeface</c> in <see cref="FontsThemeScheme"/> — the face a
    /// <c>scheme val="major"</c> must come back holding.
    /// </summary>
    internal const string SchemeMajorLatin = "RendlioMajorLatin";

    /// <summary><c>a:minorFont/a:latin/@typeface</c> in <see cref="FontsThemeScheme"/>.</summary>
    internal const string SchemeMinorLatin = "RendlioMinorLatin";

    /// <summary>
    /// The typeface every <c>a:ea</c> and <c>a:cs</c> slot of <see cref="FontsThemeScheme"/>'s
    /// theme carries. A <b>tripwire</b>: §6.4 selects the <em>latin</em> face and leaves the
    /// east-asian and complex-script faces to the text module at M5, so this string must never
    /// reach a <see cref="FontRecord"/>.
    /// </summary>
    internal const string SchemeScriptDecoy = "RendlioScriptDecoy";

    /// <summary>
    /// The typeface a <see cref="FontsThemeScheme"/> font writes in its own <c>name/@val</c>
    /// <em>next to</em> a <c>scheme</c>. §6.4 says the scheme "replaces the typeface", so a record
    /// that comes back holding this string is a reader that did not.
    /// </summary>
    internal const string SchemeOverriddenFace = "RendlioStatedFace";

    /// <summary>
    /// How many children ECMA-376 <c>CT_StyleMatrix</c> requires in each of <c>a:fmtScheme</c>'s
    /// four style lists, and — measured, not assumed — how many desktop Excel requires before it
    /// will open the workbook at all. See
    /// the unpublished oracle-probe record RE-141-fixture-refusals §2: shortening any one of the
    /// four brings the refusal back on its own.
    /// </summary>
    private const int StyleMatrixEntries = 3;

    /// <summary>
    /// A style-matrix fill. <c>a:schemeClr</c> rather than <c>a:srgbClr</c> deliberately: these are
    /// padding, and a literal here would be a second thing in the part that looks like a colour
    /// slot without being the tripwire <see cref="FormatSchemeDecoy"/> exists to be.
    /// </summary>
    private const string StyleMatrixFill = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>""";

    /// <summary>A style-matrix line, in the shape <c>STY/theme-sysclr-no-lastclr</c> carries.</summary>
    private const string StyleMatrixLine =
        """<a:ln w="6350" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>""";

    /// <summary>A style-matrix effect style, carrying the empty effect list.</summary>
    private const string StyleMatrixEffect = """<a:effectStyle><a:effectLst/></a:effectStyle>""";

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All =>
    [
        ThemeTints,
        IndexedPalette,
        RowColPrecedence,
        NumFmtBuiltInIds,
        FontsThemeScheme,
        PatternFillsAll,
        GradientM1,
        BordersAllStyles,
        AlignmentModel,
        DxfRecords,
    ];

    /// <summary>
    /// <see cref="PatternFillsAll"/>'s nineteen fills, in the order the part writes them: FS-01
    /// §6.5's coverage table with the M1 blend each one is expected to produce, one
    /// <c>fills/fill</c> and one <c>cellXfs</c> entry each.
    /// </summary>
    /// <remarks>
    /// <para>The first two entries are <c>none</c> and <c>gray125</c> carrying <b>no colour
    /// elements</b>, which is what fills 0 and 1 of an Excel-written workbook are. That is not
    /// decoration: bare <c>gray125</c> is this fixture's <b>OPEN-7</b> case — its blend can only
    /// come from §6.5's omitted-colour defaults (opaque black over opaque white), and
    /// <c>#EFEFEF</c> is the only value those produce.</para>
    /// <para>The remaining seventeen follow §6.5's table order and each declares
    /// <see cref="PatternForeground"/> and <see cref="PatternBackground"/>. All nineteen
    /// <c>ST_PatternType</c> values appear exactly once, so <c>W2003</c> over the whole part is
    /// 19 minus the two §6.5 renders faithfully — <b>17</b>.</para>
    /// </remarks>
    internal static IReadOnlyList<PatternFillCase> PatternFillCases { get; } =
    [
        new("none", PatternType.None, 0, null) { StatesColors = false },
        new("gray125", PatternType.Gray125, 0.0625, "EFEFEF") { StatesColors = false },
        new("solid", PatternType.Solid, 1, "FF8000"),
        new("gray0625", PatternType.Gray0625, 0.03125, "0842F7"),
        new("lightGray", PatternType.LightGray, 0.125, "2048DF"),
        new("mediumGray", PatternType.MediumGray, 0.25, "4050BF"),
        new("darkGray", PatternType.DarkGray, 0.5, "806080"),
        new("lightHorizontal", PatternType.LightHorizontal, 0.25, "4050BF"),
        new("lightVertical", PatternType.LightVertical, 0.25, "4050BF"),
        new("lightDown", PatternType.LightDown, 0.25, "4050BF"),
        new("lightUp", PatternType.LightUp, 0.25, "4050BF"),
        new("lightGrid", PatternType.LightGrid, 0.4375, "705C8F"),
        new("lightTrellis", PatternType.LightTrellis, 0.4375, "705C8F"),
        new("darkHorizontal", PatternType.DarkHorizontal, 0.5, "806080"),
        new("darkVertical", PatternType.DarkVertical, 0.5, "806080"),
        new("darkDown", PatternType.DarkDown, 0.5, "806080"),
        new("darkUp", PatternType.DarkUp, 0.5, "806080"),
        new("darkGrid", PatternType.DarkGrid, 0.5, "806080"),
        new("darkTrellis", PatternType.DarkTrellis, 0.75, "BF7040"),
    ];

    /// <summary>
    /// <see cref="GradientM1"/>'s seven <c>gradientFill</c> records: the geometry §6.5 says to keep
    /// for M4, and the midpoint solid §6.5 says to paint now.
    /// </summary>
    /// <remarks>
    /// <para>Every stop position is a multiple of <c>1/8</c>, deliberately. A position like
    /// <c>0.1</c> is not exactly representable, so <c>(0.5 - 0.1) / (0.9 - 0.1)</c> evaluates to
    /// <c>0.49999999999999994</c> and a channel that should land on <c>127.5</c> lands just below
    /// it — the fixture would then pin a rounding artefact of its own positions instead of §6.5's
    /// rule. With dyadic positions the interpolation fraction is exact and a tie is a real tie.</para>
    /// <para>The seven cover: an absent <c>@type</c> (§6.5's <c>linear</c> default); a stop written
    /// exactly on 0.5; a <c>path</c> gradient with all four insets; every stop below 0.5; every stop
    /// at or above 0.5; stops written in descending order, which must give the same colour as
    /// ascending; and no stops at all, which paints nothing (FS-01 <b>OPEN-29</b>). All seven are
    /// <c>approximated</c> occurrences carrying one <c>W2004</c> each.</para>
    /// </remarks>
    internal static IReadOnlyList<GradientCase> GradientCases { get; } =
    [
        new(
            "no @type at all, two stops at 0 and 1",
            string.Empty,
            [(0.0, "FF0000FF"), (1.0, "FFFFFF00")],
            GradientType.Linear,
            "808080"),
        new(
            "linear @degree=90, three stops with the middle one exactly on 0.5",
            @"type=""linear"" degree=""90""",
            [(0.0, "FF112233"), (0.5, "FF44AA66"), (1.0, "FF998877")],
            GradientType.Linear,
            "44AA66") { ExpectedDegree = 90 },
        new(
            "path with all four insets, stops at 0.25 and 0.75",
            @"type=""path"" left=""0.25"" right=""0.5"" top=""0.75"" bottom=""0.125""",
            [(0.25, "FF102030"), (0.75, "FF90B0D0")],
            GradientType.Path,
            "506880")
        {
            ExpectedLeft = 0.25,
            ExpectedRight = 0.5,
            ExpectedTop = 0.75,
            ExpectedBottom = 0.125,
        },
        new(
            "every stop strictly below 0.5",
            @"type=""linear""",
            [(0.0, "FFFF0000"), (0.25, "FF00FF00")],
            GradientType.Linear,
            "00FF00"),
        new(
            "every stop at or above 0.5",
            @"type=""linear""",
            [(0.625, "FF0000FF"), (1.0, "FFFFFFFF")],
            GradientType.Linear,
            "0000FF"),
        new(
            "stops written in descending position order",
            @"type=""linear""",
            [(0.875, "FFFF00FF"), (0.125, "FF00FFFF")],
            GradientType.Linear,
            "8080FF"),
        new(
            "no stops at all",
            @"type=""linear""",
            [],
            GradientType.Linear,
            null),
    ];

    /// <summary>
    /// <see cref="RowColPrecedence"/>'s four <c>cellXfs</c> entries. Each marker carries its own
    /// custom <c>numFmtId</c>, so which one a cell resolved to is one unambiguous read-back rather
    /// than an inference from several attributes at once, and its own fill, which shows it on the page
    /// also where the file has no cell.
    /// </summary>
    internal static class PrecedenceXf
    {
        /// <summary>The schema default: a cell without <c>@s</c>, and a place where nothing states a format.</summary>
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
        new("B1", "cell without @s, row customFormat s=2, col style=3", PrecedenceXf.Default),
        new("C1", "cell @s=0 written out, row customFormat s=2, col style=3", PrecedenceXf.Default),
        new("D1", "no cell, row customFormat s=2, col style=3", PrecedenceXf.Row),
        new("E1", "no cell, row customFormat s=2, covering col span states no @style", PrecedenceXf.Row),
        new("A2", "cell without @s, row s=2 but no customFormat, col style=3", PrecedenceXf.Default),
        new("D2", "no cell, row s=2 but no customFormat, col style=3", PrecedenceXf.Column),
        new("E2", "no cell, no customFormat, covering col span states no @style", PrecedenceXf.Default),
        new("F2", "no cell, no customFormat, no col span covers the column", PrecedenceXf.Default),
        new("A3", "cell without @s, row states nothing, col style=3", PrecedenceXf.Default),
        new("D3", "no cell, row states nothing, col style=3", PrecedenceXf.Column),
        new("G3", "cell without @s, row states nothing, no col span", PrecedenceXf.Default),
        new("A4", "cell without @s, row customFormat with no @s of its own, col style=3", PrecedenceXf.Default),
        new("D4", "no cell, row customFormat with no @s of its own, col style=3", PrecedenceXf.Default),
    ];

    /// <summary>The cases of <see cref="PrecedenceCases"/> that ask for a place the sheet has no cell at.</summary>
    internal static IReadOnlyList<string> PrecedencePlacesWithoutACell { get; } = ["D1", "E1", "D2", "E2", "F2", "D3", "D4"];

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
        FontsThemeScheme => [(PrimaryInput, BuildFontsThemeScheme())],
        PatternFillsAll => [(PrimaryInput, BuildPatternFillsAll())],
        GradientM1 => [(PrimaryInput, BuildGradientM1())],
        BordersAllStyles => [(PrimaryInput, BuildBordersAllStyles())],
        AlignmentModel => [(PrimaryInput, BuildAlignmentModel())],
        DxfRecords =>
        [
            (PrimaryInput, BuildDxfRecords(DxfCases)),
            (SchemaInvalidInput, BuildDxfRecords(SchemaInvalidDxfCases)),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown STY fixture."),
    };

    /// <summary>One row of <see cref="PatternFillCases"/> — one <c>fills/fill</c> record.</summary>
    /// <param name="Spelling">The <c>@patternType</c> value the file writes.</param>
    /// <param name="Pattern">The <see cref="PatternType"/> §6.5 maps that spelling to.</param>
    /// <param name="Coverage">§6.5's foreground coverage <c>c</c> for the pattern.</param>
    /// <param name="ExpectedRgb">
    /// The six-hex-digit colour §6.5's M1 blend produces, computed independently of Rendlio, or
    /// <see langword="null"/> for <c>none</c>, which paints nothing.
    /// </param>
    internal sealed record PatternFillCase(
        string Spelling,
        PatternType Pattern,
        double Coverage,
        string? ExpectedRgb)
    {
        /// <summary>
        /// Whether the record writes <see cref="PatternForeground"/> and
        /// <see cref="PatternBackground"/>. <see langword="false"/> for fills 0 and 1, whose bare
        /// form is what makes them §6.5's omitted-colour (OPEN-7) case.
        /// </summary>
        internal bool StatesColors { get; init; } = true;
    }

    /// <summary>One row of <see cref="GradientCases"/> — one <c>fills/fill</c> record.</summary>
    /// <param name="Label">What the case is about, for the README table and a test message.</param>
    /// <param name="Attributes">
    /// The <c>gradientFill</c> element's own attributes, verbatim as the file writes them — empty
    /// for the case that states none.
    /// </param>
    /// <param name="Stops">
    /// The <c>stop</c> children in <b>document</b> order: position, and the 8-hex-digit ARGB its
    /// <c>color</c> child declares.
    /// </param>
    /// <param name="ExpectedType">The <see cref="GradientType"/> §6.5 resolves <c>@type</c> to.</param>
    /// <param name="ExpectedMidpointRgb">
    /// The six-hex-digit colour §6.5's M1 midpoint rule produces, computed independently of Rendlio,
    /// or <see langword="null"/> when the record declares no stop and so names no colour.
    /// </param>
    internal sealed record GradientCase(
        string Label,
        string Attributes,
        IReadOnlyList<(double Position, string Rgb)> Stops,
        GradientType ExpectedType,
        string? ExpectedMidpointRgb)
    {
        /// <summary><c>@degree</c>, or 0 when the element states none.</summary>
        internal double ExpectedDegree { get; init; }

        /// <summary><c>@left</c>, or 0 when the element states none.</summary>
        internal double ExpectedLeft { get; init; }

        /// <summary><c>@right</c>, or 0 when the element states none.</summary>
        internal double ExpectedRight { get; init; }

        /// <summary><c>@top</c>, or 0 when the element states none.</summary>
        internal double ExpectedTop { get; init; }

        /// <summary><c>@bottom</c>, or 0 when the element states none.</summary>
        internal double ExpectedBottom { get; init; }
    }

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
        foreach (string rgb in (string[])["FFFFC0C0", "FFC0FFC0", "FFC0C0FF"])
        {
            AppendSolidFill(fills, FormattableString.Invariant($"""<fgColor rgb="{rgb}"/><bgColor indexed="64"/>"""));
        }

        AppendFills(styles, fills, BaseFillCount + 3);
        AppendBorders(styles);
        AppendCellStyleXfs(styles);
        styles.Append("""<cellXfs count="4">""");
        styles.Append("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");
        for (int marker = 0; marker < 3; marker++)
        {
            styles.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="{164 + marker}" fontId="0" fillId="{BaseFillCount + marker}" borderId="0" xfId="0" """);
            styles.Append("""applyNumberFormat="1" applyFill="1"/>""");
        }

        styles.Append("</cellXfs>");
        AppendCellStyles(styles);

        var sheet = new StringBuilder();
        sheet.Append("<cols>");
        sheet.Append(
            CultureInfo.InvariantCulture,
            $"""<col min="1" max="4" width="14" customWidth="1" style="{PrecedenceXf.Column}"/>""");

        // Covers column E and states no @style: §6.2's condition is that a covering span *defines*
        // @style, so this one has to leave E2 at the default rather than end the search.
        sheet.Append("""<col min="5" max="5" width="14" customWidth="1"/>""");
        sheet.Append("</cols><sheetData>");
        sheet.Append(CultureInfo.InvariantCulture, $"""<row r="1" s="{PrecedenceXf.Row}" customFormat="1">""");
        sheet.Append(Cell("A1", PrecedenceXf.Cell));
        sheet.Append(Cell("B1", null));
        sheet.Append(Cell("C1", PrecedenceXf.Default));
        sheet.Append("</row>");
        sheet.Append(CultureInfo.InvariantCulture, $"""<row r="2" s="{PrecedenceXf.Row}">""");
        sheet.Append(Cell("A2", null));
        sheet.Append("</row>");
        sheet.Append("""<row r="3">""");
        sheet.Append(Cell("A3", null)).Append(Cell("G3", null));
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

    /// <summary>
    /// <see cref="PatternFillsAll"/>: one <c>fills/fill</c> and one <c>cellXfs</c> entry per row of
    /// <see cref="PatternFillCases"/>, so no cell shares a fill record with another.
    /// </summary>
    private static byte[] BuildPatternFillsAll()
    {
        // Font 0 only: the subject is fills, and a coloured font would put a second colour element
        // on the same cell for a reader to confuse one with the other.
        var styles = new StringBuilder();
        AppendFonts(styles, []);

        var fills = new StringBuilder();
        foreach (PatternFillCase one in PatternFillCases)
        {
            fills.Append(one.StatesColors
                ? FormattableString.Invariant(
                    $"""<fill><patternFill patternType="{one.Spelling}"><fgColor rgb="{PatternForeground}"/><bgColor rgb="{PatternBackground}"/></patternFill></fill>""")
                : FormattableString.Invariant($"""<fill><patternFill patternType="{one.Spelling}"/></fill>"""));
        }

        AppendFills(styles, fills, PatternFillCases.Count);

        List<(int FontId, int FillId)> formats =
            [.. Enumerable.Range(0, PatternFillCases.Count).Select(static fill => (0, fill))];

        return Package(
            styles: Styles(styles.ToString(), colors: null, formats),
            sheet: Sheet(formats.Count),
            theme: null);
    }

    /// <summary>
    /// <see cref="GradientM1"/>: the two conventional pattern fills, then one <c>gradientFill</c>
    /// per row of <see cref="GradientCases"/>, each named by one cell.
    /// </summary>
    private static byte[] BuildGradientM1()
    {
        var styles = new StringBuilder();
        AppendFonts(styles, []);

        var fills = new StringBuilder();
        AppendBaseFills(fills);
        foreach (GradientCase one in GradientCases)
        {
            fills.Append(GradientFill(one));
        }

        AppendFills(styles, fills, GradientCases.Count + BaseFillCount);

        List<(int FontId, int FillId)> formats =
            [.. Enumerable.Range(0, GradientCases.Count).Select(static index => (0, index + BaseFillCount))];

        return Package(
            styles: Styles(styles.ToString(), colors: null, formats),
            sheet: Sheet(formats.Count),
            theme: null);
    }

    /// <summary>One <c>fill</c> holding the <c>gradientFill</c> a case describes.</summary>
    /// <remarks>
    /// Positions are written with <c>"0.####"</c> in the invariant culture: a comma decimal
    /// separator would not be an <c>xsd:double</c>, and every position in
    /// <see cref="GradientCases"/> is a multiple of <c>1/8</c>, so four decimals is exact.
    /// </remarks>
    private static string GradientFill(GradientCase one)
    {
        var xml = new StringBuilder("<fill><gradientFill");
        if (one.Attributes.Length > 0)
        {
            xml.Append(' ').Append(one.Attributes);
        }

        if (one.Stops.Count == 0)
        {
            // The one case that has to be written as an empty element, because it declares nothing.
            return xml.Append("/></fill>").ToString();
        }

        xml.Append('>');
        foreach ((double position, string rgb) in one.Stops)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<stop position="{position.ToString("0.####", CultureInfo.InvariantCulture)}"><color rgb="{rgb}"/></stop>""");
        }

        return xml.Append("</gradientFill></fill>").ToString();
    }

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
    // every later fillId, so they are written. Both are bare, which makes fill 1 an OPEN-7 case
    // wherever it appears: its M1 blend can only come from §6.5's omitted-colour defaults.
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

        // The tripwire is the FIRST fill, because first is where a reader that matched a:srgbClr by
        // name would land. The rest of each list is padding to StyleMatrixEntries — without it
        // Excel refuses the whole workbook, which is what these bytes did until RE-141 measured why.
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<a:fillStyleLst><a:solidFill><a:srgbClr val="{FormatSchemeDecoy}"/></a:solidFill>""");
        Repeat(xml, StyleMatrixFill, StyleMatrixEntries - 1);
        xml.Append("</a:fillStyleLst>");
        xml.Append("<a:lnStyleLst>");
        Repeat(xml, StyleMatrixLine, StyleMatrixEntries);
        xml.Append("</a:lnStyleLst>");
        xml.Append("<a:effectStyleLst>");
        Repeat(xml, StyleMatrixEffect, StyleMatrixEntries);
        xml.Append("</a:effectStyleLst>");
        xml.Append("<a:bgFillStyleLst>");
        Repeat(xml, StyleMatrixFill, StyleMatrixEntries);
        xml.Append("</a:bgFillStyleLst>");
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

    /// <summary>One <c>fonts/font</c> <see cref="FontsThemeScheme"/> writes.</summary>
    /// <param name="Description">What the case is for — the README's table reads from this.</param>
    /// <param name="Markup">The <c>font</c> element, verbatim.</param>
    /// <param name="Expected">
    /// The record FS-01 §6.4 makes of it. Hand-authored from the section, never read back from
    /// Rendlio, so a test comparing the two is double entry rather than a tautology.
    /// </param>
    /// <param name="UnknownEnumAttribute">
    /// The schema path the case's <b>W2010</b> names, or <see langword="null"/> when the case
    /// warns about nothing.
    /// </param>
    internal sealed record FontCase(
        string Description,
        string Markup,
        FontRecord Expected,
        string? UnknownEnumAttribute = null);

    /// <summary>One <c>borders/border</c> <see cref="BordersAllStyles"/> writes.</summary>
    /// <param name="Description">What the case is for.</param>
    /// <param name="Markup">The <c>border</c> element, verbatim.</param>
    /// <param name="Expected">The record FS-01 §6.6 makes of it.</param>
    /// <param name="UnknownEnumAttribute">The schema path the case's <b>W2010</b> names, if any.</param>
    internal sealed record BorderCase(
        string Description,
        string Markup,
        BorderRecord Expected,
        string? UnknownEnumAttribute = null);

    /// <summary>One <c>dxfs/dxf</c> <see cref="DxfRecords"/> writes.</summary>
    /// <param name="Description">What the case is for.</param>
    /// <param name="Markup">The <c>dxf</c> element, verbatim.</param>
    /// <param name="Expected">The record FS-01 §6.2's tail makes of it.</param>
    /// <param name="UnknownEnumAttribute">The schema path the case's <b>W2010</b> names, if any.</param>
    /// <param name="InvalidColorPath">
    /// The part of the schema path the case's <b>W2002</b> names that follows the record — e.g.
    /// <c>font/color</c>, which the reader reports as <c>dxfs/dxf[n]/font/color</c> — or
    /// <see langword="null"/> when the case states no malformed colour. Relative, so the case table
    /// does not have to restate its own position.
    /// </param>
    internal sealed record DxfCase(
        string Description,
        string Markup,
        DxfRecord Expected,
        string? UnknownEnumAttribute = null,
        string? InvalidColorPath = null);

    /// <summary>One <c>xf</c> of <see cref="AlignmentModel"/>.</summary>
    /// <param name="Description">What the case is for.</param>
    /// <param name="Markup">
    /// The <c>alignment</c> element, or the empty string for an <c>xf</c> that writes none — the
    /// case that pins §6.2's "no <c>alignment</c>" schema default.
    /// </param>
    /// <param name="Expected">The record FS-01 §6.8 makes of it.</param>
    /// <param name="UnknownEnumAttribute">The schema path the case's <b>W2010</b> names, if any.</param>
    internal sealed record AlignmentCase(
        string Description,
        string Markup,
        CellAlignment Expected,
        string? UnknownEnumAttribute = null);

    /// <summary>
    /// FS-01 §6.6's fourteen <c>ST_BorderStyle</c> tokens, in the order the section lists them,
    /// paired with the model value each maps to.
    /// </summary>
    internal static IReadOnlyList<(string Token, BorderStyle Style)> BorderStyleTokens =>
    [
        ("none", BorderStyle.None),
        ("hair", BorderStyle.Hair),
        ("thin", BorderStyle.Thin),
        ("medium", BorderStyle.Medium),
        ("thick", BorderStyle.Thick),
        ("double", BorderStyle.Double),
        ("dotted", BorderStyle.Dotted),
        ("dashed", BorderStyle.Dashed),
        ("dashDot", BorderStyle.DashDot),
        ("dashDotDot", BorderStyle.DashDotDot),
        ("mediumDashed", BorderStyle.MediumDashed),
        ("mediumDashDot", BorderStyle.MediumDashDot),
        ("mediumDashDotDot", BorderStyle.MediumDashDotDot),
        ("slantDashDot", BorderStyle.SlantDashDot),
    ];

    /// <summary>The five side elements of a <c>border</c>, in the order §6.6 lists them.</summary>
    internal static IReadOnlyList<string> BorderSides => ["left", "right", "top", "bottom", "diagonal"];

    /// <summary>The font records <see cref="FontsThemeScheme"/> declares, one per <c>cellXfs</c> entry.</summary>
    internal static IReadOnlyList<FontCase> FontCases { get; } = BuildFontCases();

    /// <summary>The border records <see cref="BordersAllStyles"/> declares.</summary>
    internal static IReadOnlyList<BorderCase> BorderCases { get; } = BuildBorderCases();

    /// <summary>The alignment cases <see cref="AlignmentModel"/> declares, one per <c>cellXfs</c> entry.</summary>
    internal static IReadOnlyList<AlignmentCase> AlignmentCases { get; } = BuildAlignmentCases();

    /// <summary>
    /// The differential formats <see cref="DxfRecords"/>' <see cref="PrimaryInput"/> declares, in
    /// document order. Every one of them is markup <c>CT_Dxf</c> admits.
    /// </summary>
    internal static IReadOnlyList<DxfCase> DxfCases { get; } = BuildDxfCases();

    /// <summary>
    /// The differential formats <see cref="DxfRecords"/>' <see cref="SchemaInvalidInput"/>
    /// declares — the three shapes the schema forbids and FS-01 states no rule for.
    /// </summary>
    internal static IReadOnlyList<DxfCase> SchemaInvalidDxfCases { get; } = BuildSchemaInvalidDxfCases();

    /// <summary>
    /// The one <c>numFmts/numFmt</c> id <see cref="DxfRecords"/>' workbook table declares — and
    /// which its <c>cellXfs</c> entry names, so the table is exercised rather than merely present.
    /// </summary>
    internal const int WorkbookNumberFormatId = 170;

    /// <summary>
    /// The <c>@numFmtId</c> one of <see cref="DxfRecords"/>' dxfs claims. Deliberately <em>not</em>
    /// <see cref="WorkbookNumberFormatId"/>: a reader that read a dxf's <c>numFmt</c> into the
    /// workbook table would come back with two ids where §6.3 declares one.
    /// </summary>
    internal const int DxfNumberFormatId = 164;

    /// <summary>
    /// §6.8's <c>@textRotation</c> → signed angle mapping, hand-computed from the section's own
    /// rule ("91–180 = negative angles: <c>angle = 90 − v</c>", 255 = vertically stacked) rather
    /// than read back from <see cref="CellAlignment.AngleDegrees"/>.
    /// </summary>
    internal static IReadOnlyList<(int Rotation, int? Angle)> RotationAngles =>
    [
        (0, 0),
        (45, 45),
        (90, 90),
        (91, -1),
        (135, -45),
        (180, -90),
        (CellAlignment.StackedRotation, null),
    ];

    /// <summary>
    /// The colour side <paramref name="side"/> of <see cref="BordersAllStyles"/>' record for style
    /// <paramref name="styleIndex"/> carries, as the six <c>RRGGBB</c> digits.
    /// </summary>
    /// <remarks>
    /// Every (style, side) pair gets its own colour, which is what makes the record falsifiable: a
    /// reader that read <c>right</c> into <c>left</c>, or that shared one colour across a record,
    /// comes back with the wrong bytes rather than with the right ones by luck.
    /// </remarks>
    internal static uint BorderSideColor(int styleIndex, int side) =>
        ((uint)styleIndex << 16) | ((uint)side << 8) | 0x80u;

    private static List<FontCase> BuildFontCases() =>
    [
        new(
            "the workbook default: a face and a size, nothing else",
            """<font><sz val="11"/><name val="Calibri"/></font>""",
            Font(name: "Calibri", sizePt: 11)),
        new(
            "scheme major replaces the font's own typeface",
            $"""<font><sz val="11"/><name val="{SchemeOverriddenFace}"/><scheme val="major"/></font>""",
            Font(name: SchemeMajorLatin, sizePt: 11, scheme: FontScheme.Major)),
        new(
            "scheme minor replaces the font's own typeface",
            $"""<font><sz val="11"/><name val="{SchemeOverriddenFace}"/><scheme val="minor"/></font>""",
            Font(name: SchemeMinorLatin, sizePt: 11, scheme: FontScheme.Minor)),
        new(
            "scheme major on a font that states no typeface of its own",
            """<font><sz val="12"/><scheme val="major"/></font>""",
            Font(name: SchemeMajorLatin, sizePt: 12, scheme: FontScheme.Major)),
        new(
            "scheme none selects no theme face and leaves the typeface alone",
            $"""<font><sz val="11"/><name val="{SchemeOverriddenFace}"/><scheme val="none"/></font>""",
            Font(name: SchemeOverriddenFace, sizePt: 11)),
        new(
            "a scheme value outside ST_FontScheme",
            $"""<font><sz val="11"/><name val="{SchemeOverriddenFace}"/><scheme val="middling"/></font>""",
            Font(name: SchemeOverriddenFace, sizePt: 11),
            "font/scheme/@val"),
        new(
            "the three toggles present with no @val",
            "<font><b/><i/><strike/></font>",
            Font(bold: true, italic: true, strike: true)),
        new(
            "the three toggles switched off",
            """<font><b val="0"/><i val="false"/><strike val="0"/></font>""",
            Font()),
        new(
            "a toggle outside xsd:boolean's case-sensitive lexical space",
            """<font><b val="TRUE"/></font>""",
            Font(bold: true),
            "font/b/@val"),
        new(
            "u present with no @val is single",
            "<font><u/></font>",
            Font(underline: UnderlineKind.Single)),
        new("u none", """<font><u val="none"/></font>""", Font(underline: UnderlineKind.None)),
        new("u double", """<font><u val="double"/></font>""", Font(underline: UnderlineKind.Double)),
        new(
            "u singleAccounting",
            """<font><u val="singleAccounting"/></font>""",
            Font(underline: UnderlineKind.SingleAccounting)),
        new(
            "u doubleAccounting",
            """<font><u val="doubleAccounting"/></font>""",
            Font(underline: UnderlineKind.DoubleAccounting)),
        new(
            "an underline value outside ST_UnderlineValues",
            """<font><u val="wavy"/></font>""",
            Font(underline: UnderlineKind.Single),
            "font/u/@val"),
        new(
            "vertAlign baseline",
            """<font><vertAlign val="baseline"/></font>""",
            Font(vertAlign: VertAlignKind.Baseline)),
        new(
            "vertAlign superscript",
            """<font><vertAlign val="superscript"/></font>""",
            Font(vertAlign: VertAlignKind.Superscript)),
        new(
            "vertAlign subscript",
            """<font><vertAlign val="subscript"/></font>""",
            Font(vertAlign: VertAlignKind.Subscript)),
        new(
            "a vertAlign value outside ST_VerticalAlignRun",
            """<font><vertAlign val="middling"/></font>""",
            Font(vertAlign: VertAlignKind.Baseline),
            "font/vertAlign/@val"),
        new(
            "a literal @rgb colour (§6.7 rule 2)",
            """<font><color rgb="FF3366CC"/></font>""",
            Font(color: Rgba.FromRgb(0x3366CCu)) with { ColorKind = FontColorKind.Stated }),
        new(
            "a theme colour (§6.7 rule 3, @theme 4 = accent1 after the dk/lt swap)",
            """<font><color theme="4"/></font>""",
            Font(color: Rgba.FromRgb(0x4472C4u)) with { ColorKind = FontColorKind.Theme }),
        new(
            "a tinted theme colour (§6.7.2's HSL luminance transform at t = 0.5)",
            """<font><color theme="4" tint="0.5"/></font>""",
            Font(color: Rgba.FromRgb(0xA2B9E2u)) with { ColorKind = FontColorKind.Theme }),
        new(
            "an indexed colour (§6.7 rule 4, palette index 10)",
            """<font><color indexed="10"/></font>""",
            Font(color: Rgba.FromRgb(0xFF0000u)) with { ColorKind = FontColorKind.Indexed }),
        new(
            "an automatic colour (§6.7 rule 1, text default)",
            """<font><color auto="1"/></font>""",
            Font(color: Rgba.FromRgb(0x000000u)) with { ColorKind = FontColorKind.Automatic }),
        new(
            "family and charset kept verbatim as §6.4's fallback hints",
            """<font><family val="2"/><charset val="204"/></font>""",
            Font(family: 2, charset: 204)),
        new("a font that states nothing", "<font/>", FontRecord.Default),
        new("an empty typeface states no face", """<font><name val=""/></font>""", Font()),
        new(
            "a size that is not a positive finite number",
            """<font><sz val="0"/><name val="Calibri"/></font>""",
            Font(name: "Calibri"),
            "font/sz/@val"),
    ];

    private static List<BorderCase> BuildBorderCases()
    {
        var cases = new List<BorderCase>();
        IReadOnlyList<(string Token, BorderStyle Style)> tokens = BorderStyleTokens;
        IReadOnlyList<string> sides = BorderSides;

        // One record per ST_BorderStyle value, every side carrying that style and its own colour.
        for (int index = 0; index < tokens.Count; index++)
        {
            (string token, BorderStyle style) = tokens[index];
            var markup = new StringBuilder("<border>");
            var edges = new List<BorderEdge>(sides.Count);
            for (int side = 0; side < sides.Count; side++)
            {
                uint rgb = BorderSideColor(index, side);
                markup.Append(
                    CultureInfo.InvariantCulture,
                    $"""<{sides[side]} style="{token}"><color rgb="FF{rgb:X6}"/></{sides[side]}>""");
                edges.Add(new BorderEdge(style, Rgba.FromRgb(rgb)));
            }

            markup.Append("</border>");
            cases.Add(new BorderCase(
                FormattableString.Invariant($"every side at style '{token}', each with its own colour"),
                markup.ToString(),
                new BorderRecord(edges[0], edges[1], edges[2], edges[3], edges[4], false, false)));
        }

        cases.AddRange(
        [
            new BorderCase("a border that states nothing", "<border/>", BorderRecord.None),
            new BorderCase(
                "five sides present, none of them stating a style",
                "<border><left/><right/><top/><bottom/><diagonal/></border>",
                BorderRecord.None),
            new BorderCase(
                "diagonalUp alone",
                """<border diagonalUp="1"><diagonal style="thin"><color rgb="FF112233"/></diagonal></border>""",
                BorderRecord.None with
                {
                    Diagonal = new BorderEdge(BorderStyle.Thin, Rgba.FromRgb(0x112233u)),
                    DiagonalUp = true,
                }),
            new BorderCase(
                "diagonalDown alone, on a diagonal that states no colour",
                """<border diagonalDown="1"><diagonal style="thick"/></border>""",
                BorderRecord.None with
                {
                    Diagonal = new BorderEdge(BorderStyle.Thick, null),
                    DiagonalDown = true,
                }),
            new BorderCase(
                "both diagonals",
                """<border diagonalUp="1" diagonalDown="1"><diagonal style="medium"/></border>""",
                BorderRecord.None with
                {
                    Diagonal = new BorderEdge(BorderStyle.Medium, null),
                    DiagonalUp = true,
                    DiagonalDown = true,
                }),
            new BorderCase(
                "a diagonal flag outside xsd:boolean's case-sensitive lexical space",
                """<border diagonalUp="TRUE"><diagonal style="hair"/></border>""",
                BorderRecord.None with { Diagonal = new BorderEdge(BorderStyle.Hair, null) },
                "border/@diagonalUp"),
            new BorderCase(
                "a style token outside ST_BorderStyle, on a side that still states a colour",
                """<border><left style="squiggly"><color rgb="FF445566"/></left></border>""",
                BorderRecord.None with { Left = new BorderEdge(BorderStyle.None, Rgba.FromRgb(0x445566u)) },
                "border/left/@style"),
            new BorderCase(
                "a side stating a theme colour (§6.7 rule 3)",
                """<border><top style="thin"><color theme="4"/></top></border>""",
                BorderRecord.None with { Top = new BorderEdge(BorderStyle.Thin, Rgba.FromRgb(0x4472C4u)) }),
            new BorderCase(
                "a side stating an indexed colour (§6.7 rule 4)",
                """<border><bottom style="dashed"><color indexed="10"/></bottom></border>""",
                BorderRecord.None with { Bottom = new BorderEdge(BorderStyle.Dashed, Rgba.FromRgb(0xFF0000u)) }),
            new BorderCase(
                "a side stating an automatic colour (§6.7 rule 1, border default)",
                """<border><right style="thin"><color auto="1"/></right></border>""",
                BorderRecord.None with { Right = new BorderEdge(BorderStyle.Thin, Rgba.FromRgb(0x000000u)) }),

            // CT_Border declares `vertical` and `horizontal` too (they style the inner edges of a
            // dxf's range). §6.6 names five sides and the model carries five; a reader that took
            // any element with a @style would come back with something here.
            //
            // Why the children are in this order: CT_Border sequences them `left, right, top,
            // bottom, diagonal, vertical, horizontal`, and desktop Excel enforces the sequence —
            // `vertical, horizontal, left` refuses the whole workbook on 16.0.20326, with nothing
            // else changed. See the fixture README's §Provenance. The case is indifferent to the
            // order: what it pins is which children are READ, and `left` is read from either.
            new BorderCase(
                "sides §6.6 does not name are not read",
                """<border><left style="thin"/><vertical style="thick"/><horizontal style="thick"/></border>""",
                BorderRecord.None with { Left = new BorderEdge(BorderStyle.Thin, null) }),
        ]);

        return cases;
    }

    /// <summary>
    /// <see cref="DxfRecords"/>' differential formats: FS-01 §6.2's tail case by case, with the
    /// record each one is expected to parse to hand-authored from the section.
    /// </summary>
    /// <remarks>
    /// The expectations are written from §6.2's own words — "per-property nullable overrides …
    /// null = no override for this property" — and from the child grammars §6.4, §6.5, §6.6 and
    /// §6.2 already state, never read back from Rendlio.
    /// </remarks>
    private static List<DxfCase> BuildDxfCases() =>
    [
        new("a dxf that states nothing", "<dxf/>", DxfRecord.None),
        new(
            "a font element claiming no member — present, and still claiming nothing",
            "<dxf><font/></dxf>",
            DxfRecord.None with { Font = DxfFont.None }),
        new(
            "a font claiming bold and nothing else",
            "<dxf><font><b/></font></dxf>",
            Dxf(DxfFont.None with { Bold = true })),
        new(
            "bold switched off beside italic on — false is a claim, null is not",
            """<dxf><font><b val="0"/><i val="1"/></font></dxf>""",
            Dxf(DxfFont.None with { Bold = false, Italic = true })),
        new(
            "the other three font facets FS-04 §6 names, with a literal colour",
            """<dxf><font><i/><strike/><u val="double"/><color rgb="FF7030A0"/></font></dxf>""",
            Dxf(DxfFont.None with
            {
                Italic = true,
                Strike = true,
                Underline = UnderlineKind.Double,
                Color = Rgba.FromRgb(0x7030A0u),
            })),
        new(
            "a font colour through §6.7's indexed rung",
            """<dxf><font><color indexed="10"/></font></dxf>""",
            Dxf(DxfFont.None with { Color = Rgba.FromRgb(0xFF0000u) })),
        new(
            "a font colour through §6.7's automatic rung (text default)",
            """<dxf><font><color auto="1"/></font></dxf>""",
            Dxf(DxfFont.None with { Color = Rgba.Black })),
        new(
            "the font content FS-04 §6 ignores with W2510 is carried all the same",
            """<dxf><font><name val="Consolas"/><sz val="14"/><family val="3"/><charset val="1"/>"""
                + """<vertAlign val="superscript"/><scheme val="major"/></font></dxf>""",
            Dxf(DxfFont.None with
            {
                Name = "Consolas",
                SizePt = 14,
                VertAlign = VertAlignKind.Superscript,
                Family = 3,
                Charset = 1,
                Scheme = FontScheme.Major,
            })),
        new(
            "a numFmt claiming both halves of the pair",
            FormattableString.Invariant(
                $"""<dxf><numFmt numFmtId="{DxfNumberFormatId}" formatCode="0.00%"/></dxf>"""),
            DxfRecord.None with { NumberFormat = new DxfNumberFormat(DxfNumberFormatId, "0.00%") }),
        new(
            "a solid fill",
            """<dxf><fill><patternFill patternType="solid"><fgColor rgb="FF00B050"/></patternFill></fill></dxf>""",
            DxfRecord.None with
            {
                Fill = new DxfFill(PatternType.Solid, Rgba.FromRgb(0x00B050u), Background: null),
            }),
        new(
            "the shape a CF highlight is written as: a patternFill stating only a bgColor",
            """<dxf><fill><patternFill><bgColor rgb="FFFFC7CE"/></patternFill></fill></dxf>""",
            DxfRecord.None with
            {
                Fill = new DxfFill(Pattern: null, Foreground: null, Rgba.FromRgb(0xFFC7CEu)),
            }),
        new(
            "a non-solid pattern, which reports no M1 paint claim from here",
            """<dxf><fill><patternFill patternType="darkGrid"><fgColor rgb="FFFF8000"/>"""
                + """<bgColor rgb="FF0040FF"/></patternFill></fill></dxf>""",
            DxfRecord.None with
            {
                Fill = new DxfFill(PatternType.DarkGrid, Rgba.FromRgb(0xFF8000u), Rgba.FromRgb(0x0040FFu)),
            }),
        new(
            "one border edge claimed, the other four left alone",
            """<dxf><border><left style="thin"><color rgb="FF0000FF"/></left></border></dxf>""",
            DxfRecord.None with
            {
                Border = DxfBorder.None with { Left = new BorderEdge(BorderStyle.Thin, Rgba.FromRgb(0x0000FFu)) },
            }),
        new(
            "an edge present and claiming that no edge is drawn",
            "<dxf><border><right/></border></dxf>",
            DxfRecord.None with { Border = DxfBorder.None with { Right = BorderEdge.None } }),
        new(
            "the diagonal content FS-04 §6 ignores with W2510, and one of its flags",
            """<dxf><border diagonalUp="1"><diagonal style="thick"><color indexed="10"/></diagonal></border></dxf>""",
            DxfRecord.None with
            {
                Border = DxfBorder.None with
                {
                    Diagonal = new BorderEdge(BorderStyle.Thick, Rgba.FromRgb(0xFF0000u)),
                    DiagonalUp = true,
                },
            }),
        new(
            "a border element claiming no side",
            "<dxf><border/></dxf>",
            DxfRecord.None with { Border = DxfBorder.None }),
        new(
            "an alignment override — one property, as §6.2 lists it",
            """<dxf><alignment horizontal="center" vertical="top" wrapText="1" textRotation="45"/></dxf>""",
            DxfRecord.None with
            {
                Alignment = CellAlignment.Default with
                {
                    Horizontal = HorizontalAlignment.Center,
                    Vertical = VerticalAlignment.Top,
                    WrapText = true,
                    TextRotation = 45,
                },
            }),
        new(
            "a protection override — the child §6.2's list does not name and FS-04 §6 does",
            """<dxf><protection locked="0" hidden="1"/></dxf>""",
            DxfRecord.None with { Protection = new CellProtection(Locked: false, Hidden: true) }),
        new(
            "all six properties claimed by one dxf",
            """<dxf><font><b/><color rgb="FF9C0006"/></font><numFmt numFmtId="9" formatCode="0%"/>"""
                + """<fill><patternFill patternType="solid"><fgColor rgb="FFFFC7CE"/></patternFill></fill>"""
                + """<alignment horizontal="right"/><border><bottom style="double"/></border>"""
                + """<protection hidden="1"/></dxf>""",
            new DxfRecord(
                DxfFont.None with { Bold = true, Color = Rgba.FromRgb(0x9C0006u) },
                new DxfNumberFormat(9, "0%"),
                new DxfFill(PatternType.Solid, Rgba.FromRgb(0xFFC7CEu), Background: null),
                DxfBorder.None with { Bottom = new BorderEdge(BorderStyle.Double, null) },
                CellAlignment.Default with { Horizontal = HorizontalAlignment.Right },
                new CellProtection(Locked: true, Hidden: true))),
        new(
            "a child CT_Dxf does not declare is consumed whole, font and all",
            """<dxf><extLst><ext uri="{9260A510-F301-46a8-8635-F512D64BE5F5}"><font><b/></font></ext></extLst></dxf>""",
            DxfRecord.None),
        new(
            "an enum value outside its declared set takes the same W2010 the tables take",
            """<dxf><font><u val="wavy"/></font></dxf>""",
            Dxf(DxfFont.None with { Underline = UnderlineKind.Single }),
            UnknownEnumAttribute: "font/u/@val"),
        new(
            "a malformed colour reports under the dxf's own schema path",
            """<dxf><font><color rgb="not-a-colour"/></font></dxf>""",
            Dxf(DxfFont.None with { Color = Rgba.Black }),
            InvalidColorPath: "font/color"),
    ];

    /// <summary>A <see cref="DxfRecord"/> claiming a font and nothing else.</summary>
    private static DxfRecord Dxf(DxfFont font) => DxfRecord.None with { Font = font };

    /// <summary>
    /// <see cref="SchemaInvalidInput"/>'s three <c>dxf</c>s: markup <c>CT_Dxf</c> and
    /// <c>CT_NumFmt</c> forbid, for which FS-01 §6.2 states no rule (FS-01 <b>OPEN-33</b>).
    /// </summary>
    /// <remarks>
    /// These are the whole reason the fixture has a second workbook: each one was probed alone and
    /// desktop Excel refuses each alone, so they cannot share an input with the twenty-two shapes
    /// the schema admits without making that input unopenable too. Every reading below is
    /// <em>verbatim</em> — the record states what the element stated and nothing is invented —
    /// which is why none of the three warns.
    /// </remarks>
    private static List<DxfCase> BuildSchemaInvalidDxfCases() =>
    [
        new(
            "a numFmt claiming a code and no id (@numFmtId is schema-required)",
            """<dxf><numFmt formatCode="[Red]0.0"/></dxf>""",
            DxfRecord.None with { NumberFormat = new DxfNumberFormat(null, "[Red]0.0") }),
        new(
            "a numFmt claiming an id and no code (@formatCode is schema-required)",
            """<dxf><numFmt numFmtId="14"/></dxf>""",
            DxfRecord.None with { NumberFormat = new DxfNumberFormat(14, null) }),
        new(
            "a child written twice, which CT_Dxf declares once: the first wins",
            "<dxf><font><b/></font><font><i/></font></dxf>",
            Dxf(DxfFont.None with { Bold = true })),
    ];

    private static List<AlignmentCase> BuildAlignmentCases()
    {
        var cases = new List<AlignmentCase>
        {
            new("an xf with no alignment child at all", string.Empty, CellAlignment.Default),
            new("an alignment element stating nothing", "<alignment/>", CellAlignment.Default),
        };

        (string Token, HorizontalAlignment Value)[] horizontals =
        [
            ("general", HorizontalAlignment.General),
            ("left", HorizontalAlignment.Left),
            ("center", HorizontalAlignment.Center),
            ("right", HorizontalAlignment.Right),
            ("fill", HorizontalAlignment.Fill),
            ("justify", HorizontalAlignment.Justify),
            ("centerContinuous", HorizontalAlignment.CenterContinuous),
            ("distributed", HorizontalAlignment.Distributed),
        ];

        foreach ((string token, HorizontalAlignment value) in horizontals)
        {
            cases.Add(new AlignmentCase(
                FormattableString.Invariant($"horizontal '{token}'"),
                FormattableString.Invariant($"""<alignment horizontal="{token}"/>"""),
                CellAlignment.Default with { Horizontal = value }));
        }

        cases.Add(new AlignmentCase(
            "a horizontal value outside ST_HorizontalAlignment",
            """<alignment horizontal="middling"/>""",
            CellAlignment.Default,
            "alignment/@horizontal"));

        (string Token, VerticalAlignment Value)[] verticals =
        [
            ("top", VerticalAlignment.Top),
            ("center", VerticalAlignment.Center),
            ("bottom", VerticalAlignment.Bottom),
            ("justify", VerticalAlignment.Justify),
            ("distributed", VerticalAlignment.Distributed),
        ];

        foreach ((string token, VerticalAlignment value) in verticals)
        {
            cases.Add(new AlignmentCase(
                FormattableString.Invariant($"vertical '{token}'"),
                FormattableString.Invariant($"""<alignment vertical="{token}"/>"""),
                CellAlignment.Default with { Vertical = value }));
        }

        cases.Add(new AlignmentCase(
            "a vertical value outside ST_VerticalAlignment",
            """<alignment vertical="middling"/>""",
            CellAlignment.Default,
            "alignment/@vertical"));

        cases.AddRange(
        [
            new AlignmentCase(
                "wrapText on",
                """<alignment wrapText="1"/>""",
                CellAlignment.Default with { WrapText = true }),
            new AlignmentCase("wrapText off", """<alignment wrapText="0"/>""", CellAlignment.Default),
            new AlignmentCase(
                "wrapText outside xsd:boolean's case-sensitive lexical space",
                """<alignment wrapText="TRUE"/>""",
                CellAlignment.Default,
                "alignment/@wrapText"),
            new AlignmentCase(
                "shrinkToFit on",
                """<alignment shrinkToFit="true"/>""",
                CellAlignment.Default with { ShrinkToFit = true }),
            new AlignmentCase("indent 0", """<alignment indent="0"/>""", CellAlignment.Default),
            new AlignmentCase(
                "indent 1",
                """<alignment indent="1"/>""",
                CellAlignment.Default with { Indent = 1 }),
            new AlignmentCase(
                "indent 15",
                """<alignment indent="15"/>""",
                CellAlignment.Default with { Indent = 15 }),
            new AlignmentCase(
                "an indent that is not an unsigned integer",
                """<alignment indent="-1"/>""",
                CellAlignment.Default,
                "alignment/@indent"),
            new AlignmentCase(
                "readingOrder 0 — context",
                """<alignment readingOrder="0"/>""",
                CellAlignment.Default),
            new AlignmentCase(
                "readingOrder 1 — left to right",
                """<alignment readingOrder="1"/>""",
                CellAlignment.Default with { ReadingOrder = TextReadingOrder.LeftToRight }),
            new AlignmentCase(
                "readingOrder 2 — right to left",
                """<alignment readingOrder="2"/>""",
                CellAlignment.Default with { ReadingOrder = TextReadingOrder.RightToLeft }),
            new AlignmentCase(
                "a readingOrder outside the three §6.8 declares",
                """<alignment readingOrder="3"/>""",
                CellAlignment.Default,
                "alignment/@readingOrder"),
        ]);

        foreach ((int rotation, int? angle) in RotationAngles)
        {
            cases.Add(new AlignmentCase(
                angle is int degrees
                    ? FormattableString.Invariant($"textRotation {rotation} — {degrees}°")
                    : FormattableString.Invariant($"textRotation {rotation} — vertically stacked"),
                FormattableString.Invariant($"""<alignment textRotation="{rotation}"/>"""),
                CellAlignment.Default with { TextRotation = rotation }));
        }

        cases.AddRange(
        [
            new AlignmentCase(
                "textRotation 181 — past §6.8's 0–180 and short of 255",
                """<alignment textRotation="181"/>""",
                CellAlignment.Default,
                "alignment/@textRotation"),
            new AlignmentCase(
                "textRotation 254 — one below the stacked value",
                """<alignment textRotation="254"/>""",
                CellAlignment.Default,
                "alignment/@textRotation"),
            new AlignmentCase(
                "every attribute at once",
                """<alignment horizontal="centerContinuous" vertical="distributed" wrapText="1" """
                    + """shrinkToFit="1" indent="3" readingOrder="2" textRotation="135"/>""",
                new CellAlignment(
                    HorizontalAlignment.CenterContinuous,
                    VerticalAlignment.Distributed,
                    WrapText: true,
                    ShrinkToFit: true,
                    Indent: 3,
                    TextReadingOrder.RightToLeft,
                    TextRotation: 135)),
        ]);

        return cases;
    }

    /// <summary>A <see cref="FontRecord"/> written the way a case table reads best.</summary>
    private static FontRecord Font(
        string? name = null,
        double? sizePt = null,
        bool bold = false,
        bool italic = false,
        UnderlineKind underline = UnderlineKind.None,
        bool strike = false,
        VertAlignKind vertAlign = VertAlignKind.Baseline,
        Rgba? color = null,
        int? family = null,
        int? charset = null,
        FontScheme? scheme = null) =>
        new(name, sizePt, bold, italic, underline, strike, vertAlign, color, family, charset, scheme);

    /// <summary>
    /// <see cref="FontsThemeScheme"/>: <see cref="FontCases"/> as the <c>fonts</c> table, one
    /// <c>cellXfs</c> entry naming each, and the theme §6.4's <c>scheme</c> resolves against.
    /// </summary>
    private static byte[] BuildFontsThemeScheme()
    {
        var styles = new StringBuilder();
        styles.Append(CultureInfo.InvariantCulture, $"""<fonts count="{FontCases.Count}">""");
        foreach (FontCase one in FontCases)
        {
            styles.Append(one.Markup);
        }

        styles.Append("</fonts>");

        var fills = new StringBuilder();
        AppendBaseFills(fills);
        AppendFills(styles, fills, 2);
        AppendBorders(styles);
        AppendCellStyleXfs(styles);
        styles.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{FontCases.Count}">""");
        for (int index = 0; index < FontCases.Count; index++)
        {
            styles.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="0" fontId="{index}" fillId="0" borderId="0" xfId="0" applyFont="1"/>""");
        }

        styles.Append("</cellXfs>");
        AppendCellStyles(styles);

        return Package(StyleSheet(styles.ToString()), Sheet(FontCases.Count), RecordsTheme());
    }

    /// <summary>
    /// <see cref="BordersAllStyles"/>: <see cref="BorderCases"/> as the <c>borders</c> table, one
    /// <c>cellXfs</c> entry naming each. The same theme as the fonts fixture, because one side
    /// states a <c>@theme</c> colour and §6.7's third rung has to be reachable from a border too.
    /// </summary>
    private static byte[] BuildBordersAllStyles()
    {
        var styles = new StringBuilder();
        AppendFonts(styles, []);
        var fills = new StringBuilder();
        AppendBaseFills(fills);
        AppendFills(styles, fills, 2);
        styles.Append(CultureInfo.InvariantCulture, $"""<borders count="{BorderCases.Count}">""");
        foreach (BorderCase one in BorderCases)
        {
            styles.Append(one.Markup);
        }

        styles.Append("</borders>");
        AppendCellStyleXfs(styles);
        styles.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{BorderCases.Count}">""");
        for (int index = 0; index < BorderCases.Count; index++)
        {
            styles.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="0" fontId="0" fillId="0" borderId="{index}" xfId="0" applyBorder="1"/>""");
        }

        styles.Append("</cellXfs>");
        AppendCellStyles(styles);

        return Package(StyleSheet(styles.ToString()), Sheet(BorderCases.Count), RecordsTheme());
    }

    /// <summary>
    /// <see cref="AlignmentModel"/>: one <c>cellXfs</c> entry per <see cref="AlignmentCases"/> row,
    /// each carrying that row's <c>alignment</c> child — or none, for the row that pins §6.2's
    /// "no <c>alignment</c>" default.
    /// </summary>
    private static byte[] BuildAlignmentModel()
    {
        var styles = new StringBuilder();
        AppendFonts(styles, []);
        var fills = new StringBuilder();
        AppendBaseFills(fills);
        AppendFills(styles, fills, 2);
        AppendBorders(styles);
        AppendCellStyleXfs(styles);
        styles.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{AlignmentCases.Count}">""");
        foreach (AlignmentCase one in AlignmentCases)
        {
            const string attributes = """numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" """;
            styles.Append(one.Markup.Length == 0
                ? FormattableString.Invariant($"<xf {attributes}/>")
                : FormattableString.Invariant($"""<xf {attributes}applyAlignment="1">{one.Markup}</xf>"""));
        }

        styles.Append("</cellXfs>");
        AppendCellStyles(styles);

        return Package(StyleSheet(styles.ToString()), Sheet(AlignmentCases.Count), theme: null);
    }

    /// <summary>
    /// One of <see cref="DxfRecords"/>' two workbooks: <paramref name="cases"/> as the <c>dxfs</c>
    /// table, over a workbook whose other tables are minimal and whose <c>numFmts</c> declares one
    /// id of its own.
    /// </summary>
    /// <param name="cases">
    /// <see cref="DxfCases"/> for <see cref="PrimaryInput"/>, or
    /// <see cref="SchemaInvalidDxfCases"/> for <see cref="SchemaInvalidInput"/>. The two differ
    /// only in their <c>dxfs</c> table, so anything the readings turn on is the dxfs and not the
    /// workbook around them.
    /// </param>
    /// <remarks>
    /// <para>No <c>cellXfs</c> entry per dxf, unlike the font, border and alignment fixtures: a
    /// <c>dxf</c> is not addressed by an <c>xf</c>. What addresses one is a <c>cfRule/@dxfId</c>,
    /// which lives in a worksheet and is FS-04's; this fixture's subject is the style part, so it
    /// declares one ordinary cell and leaves the rules to the CF fixtures.</para>
    /// <para><b>The workbook <c>numFmts</c> entry is a tripwire.</b> <c>numFmt</c> is a child of
    /// <c>numFmts</c> <em>and</em> of every <c>dxf</c>, and the two mean different things (§6.3 vs
    /// §6.2). The table declares <see cref="WorkbookNumberFormatId"/> and a dxf claims
    /// <see cref="DxfNumberFormatId"/>, so a reader that confused them comes back with two ids in a
    /// table §6.3 says holds one.</para>
    /// <para><b>No theme part.</b> The <c>@theme</c> rung of §6.7 is already reachable from a font
    /// and a border side in <see cref="FontsThemeScheme"/> and <see cref="BordersAllStyles"/>, and
    /// it is the theme part those two carry that desktop Excel refuses (see their READMEs). What
    /// this fixture needs from §6.7 — that a dxf's colours go through the same ladder — is proved
    /// by its <c>@rgb</c>, <c>@indexed</c> and <c>@auto</c> cases.</para>
    /// </remarks>
    private static byte[] BuildDxfRecords(IReadOnlyList<DxfCase> cases)
    {
        var styles = new StringBuilder();
        styles.Append(
            CultureInfo.InvariantCulture,
            $"""<numFmts count="1"><numFmt numFmtId="{WorkbookNumberFormatId}" formatCode="0.000"/></numFmts>""");
        AppendFonts(styles, []);
        var fills = new StringBuilder();
        AppendBaseFills(fills);
        AppendFills(styles, fills, BaseFillCount);
        AppendBorders(styles);
        AppendCellStyleXfs(styles);
        styles.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="1"><xf numFmtId="{WorkbookNumberFormatId}" """);
        styles.Append("""fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs>""");
        styles.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");

        styles.Append(CultureInfo.InvariantCulture, $"""<dxfs count="{cases.Count}">""");
        foreach (DxfCase one in cases)
        {
            styles.Append(one.Markup);
        }

        styles.Append("</dxfs>");

        return Package(StyleSheet(styles.ToString()), Sheet(1), theme: null);
    }

    /// <summary>
    /// The theme <see cref="FontsThemeScheme"/> and <see cref="BordersAllStyles"/> share: §6.7.2's
    /// twelve slots, and an <c>a:fontScheme</c> whose east-asian and complex-script faces are
    /// tripwires — §6.4 selects the <b>latin</b> face and leaves those two to the text module.
    /// <see cref="AppendStyleMatrix"/>'s filler colour is a third tripwire, for a reader that
    /// matches <c>a:srgbClr</c> by name across the part.
    /// </summary>
    private static string RecordsTheme()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<a:theme xmlns:a="{DrawingMl}" name="RendlioRecordsFixture">""");
        xml.Append("<a:themeElements>");
        xml.Append("""<a:clrScheme name="RendlioRecordsFixture">""");
        foreach ((string slot, string rgb) in ThemeTintSlots)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<a:{slot}><a:srgbClr val="{rgb}"/></a:{slot}>""");
        }

        xml.Append("</a:clrScheme>");
        xml.Append("""<a:fontScheme name="RendlioRecordsFixture">""");
        foreach ((string element, string latin) in
            (ReadOnlySpan<(string, string)>)[("majorFont", SchemeMajorLatin), ("minorFont", SchemeMinorLatin)])
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<a:{element}><a:latin typeface="{latin}"/><a:ea typeface="{SchemeScriptDecoy}"/>"""
                    + $"""<a:cs typeface="{SchemeScriptDecoy}"/></a:{element}>""");
        }

        xml.Append("</a:fontScheme>");
        xml.Append("""<a:fmtScheme name="RendlioRecordsFixture">""");
        AppendStyleMatrix(xml);
        xml.Append("</a:fmtScheme>");
        xml.Append("</a:themeElements>");
        xml.Append("<a:objectDefaults/><a:extraClrSchemeLst/>");
        xml.Append("</a:theme>");
        return xml.ToString();
    }

    /// <summary>
    /// <see cref="RecordsTheme"/>'s four <c>a:fmtScheme</c> style lists, each carrying
    /// <see cref="StyleMatrixMinimum"/> entries.
    /// </summary>
    /// <remarks>
    /// Nothing FS-01 §6.4 or §6.6 reads comes from here; the lists are scaffolding. They are filled
    /// rather than left empty because <c>CT_StyleMatrix</c> (ECMA-376 Part 1 §20.1.4.1.14) gives
    /// each a <c>minOccurs</c> of three, and desktop Excel enforces it: the empty form was a cause
    /// of both fixtures being refused, measured one variable at a time on 16.0.20326 and recorded
    /// in each fixture's own <c>README.md</c>. The fill colour is <see cref="FormatSchemeDecoy"/>,
    /// so this theme now carries the same match-<c>a:srgbClr</c>-by-name tripwire
    /// <see cref="Theme"/> does.
    /// </remarks>
    /// <param name="xml">The theme part being built.</param>
    private static void AppendStyleMatrix(StringBuilder xml)
    {
        string fill = FormattableString.Invariant(
            $"""<a:solidFill><a:srgbClr val="{FormatSchemeDecoy}"/></a:solidFill>""");

        foreach ((string list, string entry) in (ReadOnlySpan<(string, string)>)[
            ("fillStyleLst", fill),
            ("lnStyleLst", FormattableString.Invariant($"<a:ln>{fill}</a:ln>")),
            ("effectStyleLst", "<a:effectStyle><a:effectLst/></a:effectStyle>"),
            ("bgFillStyleLst", fill)])
        {
            xml.Append(CultureInfo.InvariantCulture, $"<a:{list}>");
            for (int index = 0; index < StyleMatrixMinimum; index++)
            {
                xml.Append(entry);
            }

            xml.Append(CultureInfo.InvariantCulture, $"</a:{list}>");
        }
    }

    /// <summary>Appends <paramref name="fragment"/> <paramref name="count"/> times.</summary>
    private static void Repeat(StringBuilder xml, string fragment, int count)
    {
        for (int index = 0; index < count; index++)
        {
            xml.Append(fragment);
        }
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
