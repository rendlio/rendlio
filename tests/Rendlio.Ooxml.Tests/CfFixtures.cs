using System.Globalization;
using System.Text;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/CF/*/input.xlsx</c>. Same contract as
/// <see cref="ParseFixtures"/> and <see cref="StyleFixtures"/>: the committed bytes are what the
/// tests read, and this type exists so they can be rebuilt and inspected rather than excavated.
/// </summary>
/// <remarks>
/// <para><see cref="DataBarClassicDefaults"/> is an <b>oracle-probe input</b>, not a render
/// fixture: its job is to be opened by licensed desktop Excel and printed, so the five FS-04 §1
/// attributes that only ever get a default on the <c>x14:dataBar</c> element can be observed on a
/// classic <c>dataBar</c> that has no x14 twin. See
/// the unpublished oracle-probe record FS-04-open-9 for the run and the readings.</para>
/// <para>The other seven are <b>evaluation</b> fixtures for FS-04 §3, §5.1, §5.3 and the detection
/// rows of §5 and §Scope. Their expectations live in <c>tests/Rendlio.Layout.Tests</c>, not here —
/// FS-04 owns what these workbooks are <em>for</em>, and this project owns only how a package is put
/// together. Same split, and the same reason, as <see cref="TextFixtures"/> and
/// <c>tests/Rendlio.Text.Tests</c>.</para>
/// <para><b>One workbook per directory, with two exceptions.</b> <see cref="CellIsCellRef"/> holds
/// two, because FS-12 §5's used-range cap forbids §5.1's two wraps sharing a sheet — see
/// <see cref="CellIsRowWrapFile"/>; <see cref="ExpressionRefused"/> holds two because four of its
/// twelve causes are shapes desktop Excel will not load, and the ledger's verdict is per workbook —
/// see <see cref="ExpressionRefusedExcelRefusedFile"/>. <see cref="Files"/> is what the
/// regeneration walks; use it rather than assuming <c>input.xlsx</c>.</para>
/// <para><b>No theme part in any of them.</b> None references a theme colour or a scheme font, so a
/// theme would be a part nothing reads — and a hand-written theme is the single most expensive
/// mistake this tree has made (<c>spec/fixtures/README.md</c> §3). <see cref="DataBarClassicDefaults"/>
/// is the precedent: no theme part, opens cleanly.</para>
/// </remarks>
internal static partial class CfFixtures
{
    /// <summary>
    /// FS-04 Open 9 — four classic-only <c>dataBar</c> rules and <b>no <c>extLst</c> anywhere in
    /// the package</b>, which is the whole point: Excel writes the x14 twin by default, so the
    /// case where the five x14-only attributes have no stated classic value can only be reached
    /// by authoring the bytes.
    /// </summary>
    internal const string DataBarClassicDefaults = "CF/data-bar-classic-defaults";

    /// <summary>
    /// FS-04 §5.9's classic-path render fixture — <b>the same workbook bytes</b> as
    /// <see cref="DataBarClassicDefaults"/>, under the id FS-04's Fixtures table gives the geometry
    /// row.
    /// </summary>
    /// <remarks>
    /// <para><b>Deliberately the same bytes, not a similar file.</b> FS-04's table asks this fixture
    /// for "classic 10/90 bars, negatives, the minimum value's own bar", which is exactly the four
    /// blocks <see cref="DataBarClassicDefaults"/> already states — positive-only, spanning zero, and
    /// the same rules at two other row heights, all with no <c>extLst</c> anywhere. Authoring a
    /// second workbook would have produced a near-copy whose Excel verdict nobody has observed:
    /// <c>spec/excel-verdicts.json</c> requires a row per committed workbook and only a probe run
    /// against desktop Excel may write an observed one, so fresh bytes would ship either unprobed or
    /// undeclared. Sharing the probed bytes keeps the ledger honest and keeps the geometry
    /// assertions on a file real Excel has actually rendered — which is what lets them be compared
    /// with the widths that render produced.</para>
    /// <para>The two ids are still two fixtures: this one's assertions are FS-04 §5.9's geometry
    /// (<c>Rendlio.Layout.Tests</c>), the other's are §1's classic default column at the parse
    /// (<c>Rendlio.Ooxml.Tests</c>) and the Open 9 probe's input. <see cref="Build"/> routes both to
    /// one builder so the two directories cannot drift apart, and
    /// <c>DataBarClassicDefaultsFixtureTests</c> pins the committed bytes equal.</para>
    /// </remarks>
    internal const string DataBarClassic = "CF/data-bar-classic";

    /// <summary>The sheet name <see cref="DataBarClassicDefaults"/> declares.</summary>
    internal const string DataBarSheet = "Bars";

    /// <summary>
    /// FS-04 §5.9's x14 render fixture — the three axis positions, the negative colours, the
    /// <c>rightToLeft</c> mirror, the border ladder and both gradient arms, over fourteen columns
    /// whose <c>x14:dataBar</c> twins state them; plus §1's twin key at golden level, an
    /// <c>xm:sqref</c> spelt in two pieces and a twin that matches no rule.
    /// </summary>
    internal const string DataBarX14 = "CF/data-bar-x14";

    /// <summary>The sheet name <see cref="DataBarX14"/> declares.</summary>
    internal const string DataBarX14Sheet = "X14";

    /// <summary>
    /// FS-04 §3 — priority order across blocks, <c>stopIfTrue</c> truncation, the one-per-kind
    /// claiming of step 5, step 6's unresolvable <c>@dxfId</c>, and the merged-cell anchor.
    /// </summary>
    internal const string PriorityStop = "CF/priority-stop";

    /// <summary>The sheet name <see cref="PriorityStop"/> declares.</summary>
    internal const string PriorityStopSheet = "Rules";

    /// <summary>FS-04 §5.3 — the four blank/error rule types against every value class.</summary>
    internal const string BlanksErrors = "CF/blanks-errors";

    /// <summary>The sheet name <see cref="BlanksErrors"/> declares.</summary>
    internal const string BlanksErrorsSheet = "Cells";

    /// <summary>
    /// FS-04 §5.2 — the four text rule types: the case fold, the needle positions, the empty needle,
    /// and the cell text every value class derives, numbers through the General format.
    /// </summary>
    internal const string TextRules = "CF/text-rules";

    /// <summary>The sheet name <see cref="TextRules"/> declares.</summary>
    internal const string TextRulesSheet = "Text";

    /// <summary>
    /// FS-04 §5.4 — <c>duplicateValues</c>/<c>uniqueValues</c> over a two-range union, with the
    /// text-versus-number keying and the 15-significant-digit numeric equality.
    /// </summary>
    internal const string DupUnique = "CF/dup-unique";

    /// <summary>The sheet name <see cref="DupUnique"/> declares.</summary>
    internal const string DupUniqueSheet = "Dups";

    /// <summary>FS-04 §5 — an <c>expression</c> rule, detected and reported rather than evaluated.</summary>
    internal const string ExpressionDetect = "CF/expression-detect";

    /// <summary>The sheet name <see cref="ExpressionDetect"/> declares.</summary>
    internal const string ExpressionDetectSheet = "Expr";

    /// <summary>
    /// FS-04 §5.11's Refusal paragraph — one <c>expression</c> rule per cause on FS-11 §3.3's
    /// preflight list, each over its own row, beside the ordinary rule the list does not reach.
    /// </summary>
    internal const string ExpressionRefused = "CF/expression-refused";

    /// <summary>The sheet name <see cref="ExpressionRefused"/>'s workbooks declare.</summary>
    internal const string ExpressionRefusedSheet = "Refused";

    /// <summary>
    /// FS-04 §Scope — a <c>conditionalFormatting</c> block declaring <c>@pivot="1"</c>, whose rules
    /// are skipped and reported.
    /// </summary>
    internal const string PivotDetect = "CF/pivot-detect";

    /// <summary>The sheet name <see cref="PivotDetect"/> declares.</summary>
    internal const string PivotDetectSheet = "Pivot";

    /// <summary>
    /// FS-04 §5.1 — all eight operators against number, string and boolean literals, plus the
    /// function operand §5.1's grammar refuses whole-rule.
    /// </summary>
    internal const string CellIsOperators = "CF/cellis-operators";

    /// <summary>The sheet name <see cref="CellIsOperators"/> declares.</summary>
    internal const string CellIsOperatorsSheet = "Ops";

    /// <summary>
    /// FS-04 §5.1 — cell-reference operands: the Δ shift, the four <c>$</c> spellings, the wrap at
    /// row 1 048 576 and column XFD, and the blank- and error-referenced cells.
    /// </summary>
    internal const string CellIsCellRef = "CF/cellis-cellref";

    /// <summary>The sheet name <see cref="CellIsCellRef"/> declares.</summary>
    internal const string CellIsCellRefSheet = "Refs";

    /// <summary>FS-04 §5.1 — the mixed-class and blank-coercion matrix.</summary>
    internal const string CellIsMixedTypes = "CF/cellis-mixed-types";

    /// <summary>The sheet name <see cref="CellIsMixedTypes"/> declares.</summary>
    internal const string CellIsMixedTypesSheet = "Mixed";

    /// <summary>
    /// FS-04 §5.7 — all ten <c>timePeriod</c> windows over one column of serials chosen around
    /// <see cref="TimePeriodReference"/>.
    /// </summary>
    internal const string TimePeriod = "CF/time-period";

    /// <summary>The sheet name <see cref="TimePeriod"/> declares.</summary>
    internal const string TimePeriodSheet = "Dates";

    /// <summary>
    /// FS-04 §5.5 — <c>top10</c> across both <c>k</c> branches: rank and percent, top and bottom,
    /// the ties beyond <c>k</c>, the two degenerate <c>k</c>s, and the rule that states no
    /// <c>@rank</c> at all.
    /// </summary>
    internal const string Top10Variants = "CF/top10-variants";

    /// <summary>The sheet name <see cref="Top10Variants"/> declares.</summary>
    internal const string Top10VariantsSheet = "Ranks";

    /// <summary>
    /// FS-04 §5.6 — <c>aboveAverage</c>'s four attribute variants, its <c>@stdDev</c> 1–3 on both
    /// sides, a domain of one number and one of none, and the values Excel was asked about.
    /// </summary>
    internal const string AboveAverage = "CF/above-average";

    /// <summary>The sheet name <see cref="AboveAverage"/> declares.</summary>
    internal const string AboveAverageSheet = "Averages";

    /// <summary>
    /// FS-04 §6 — facet values, composition over a loud base style, the <c>numFmt</c> facet, a
    /// <c>gradientFill</c> dxf (W2511) and dxf content outside the facets (W2510).
    /// </summary>
    internal const string DxfMerge = "CF/dxf-merge";

    /// <summary>The sheet name <see cref="DxfMerge"/> declares.</summary>
    internal const string DxfMergeSheet = "Dxf";

    /// <summary>
    /// FS-04 §5.8 — 2- and 3-colour scales over all six <c>cfvo</c> types, the monotone clamp in
    /// both directions, the degenerate all-equal domain, and the value classes that take no fill.
    /// </summary>
    internal const string ColorScale = "CF/color-scale";

    /// <summary>The sheet name <see cref="ColorScale"/> declares.</summary>
    internal const string ColorScaleSheet = "Scale";

    /// <summary>
    /// The fill every one of the four rules states, as an ARGB <c>@rgb</c>. Pure blue is picked so
    /// the three colours the probe has to tell apart are unmistakable in a PDF content stream:
    /// the fill is <c>0 0 1 rg</c>, FS-04 §5.9's negative-bar fallback sRGB(255,0,0) is
    /// <c>1 0 0 rg</c>, and its axis-line default sRGB(0,0,0) is <c>0 G</c>.
    /// </summary>
    internal const string BarFillArgb = "FF0000FF";

    /// <summary>Column width, in Excel character units, of the four probed columns.</summary>
    /// <remarks>
    /// Wide on purpose. Every reading the probe takes is a fraction of the cell's usable width, so
    /// a wide cell turns FS-04 §5.9's <c>MinLength</c>/<c>MaxLength</c> percentages into tens of
    /// points rather than single digits, and the 10/90-versus-0/100 tripwire (§3 of the write-up)
    /// stops depending on sub-point measurement.
    /// </remarks>
    internal const double ProbeColumnWidth = 24d;

    /// <summary>Row height, in points, of the <c>tall</c> block's rows.</summary>
    internal const double TallRowHeight = 60d;

    /// <summary>Row height, in points, of the <c>short</c> block's rows.</summary>
    internal const double ShortRowHeight = 9d;

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string OfficeDocumentRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// The four blocks, in document order: <c>@sqref</c>, the first row of the block, the cached
    /// values down that column, and the row height the block's rows state (null = the sheet
    /// default).
    /// </summary>
    /// <remarks>
    /// The four cover the WI's list twice over. <c>positive-only</c> and <c>spans-zero</c> settle
    /// the axis and the negative colour at one shared geometry — they sit on the same rows, so a
    /// difference between them cannot be a row-height artefact. <c>tall</c> and <c>short</c> then
    /// vary the one dimension that can plausibly change a gradient's band count or suppress a
    /// border stroke. They are also the short columns (2 cells) against the first two's 5, so
    /// "one long column, one short" in the FS-04 Open 9 discovery task is covered on either
    /// reading of "long".
    /// </remarks>
    private static readonly (string Label, string Sqref, int FirstRow, int Column, double[] Values, double? Height)[]
        Blocks =
        [
            ("positive-only", "A2:A6", 2, 1, [0, 25, 50, 75, 100], null),
            ("spans-zero", "B2:B6", 2, 2, [-100, -50, 0, 50, 100], null),
            ("tall", "C9:C10", 9, 3, [20, 100], TallRowHeight),
            ("short", "D13:D14", 13, 4, [20, 100], ShortRowHeight),
        ];

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All =>
    [
        DataBarClassicDefaults,
        DataBarClassic,
        DataBarX14,
        PriorityStop,
        BlanksErrors,
        TextRules,
        DupUnique,
        ExpressionDetect,
        ExpressionRefused,
        PivotDetect,
        CellIsOperators,
        CellIsCellRef,
        CellIsMixedTypes,
        CellIsComputed,
        CfvoFormula,
        TimePeriod,
        Top10Variants,
        AboveAverage,
        DxfMerge,
        ColorScale,
        IconSetsAll,
        SparklineLine,
        SparklineColumn,
        SparklineWinLoss,
        SparklineUnsupported,
    ];

    /// <summary>The four blocks' labels, in document order — what the write-up's tables key on.</summary>
    internal static IReadOnlyList<string> BlockLabels => [.. Blocks.Select(static block => block.Label)];

    /// <summary>
    /// Every workbook a fixture's directory holds, by file name — one entry for all but
    /// <see cref="CellIsCellRef"/> and <see cref="ExpressionRefused"/>, which need two for the
    /// reasons <see cref="CellIsRowWrapFile"/> and <see cref="ExpressionRefusedExcelRefusedFile"/>
    /// give.
    /// </summary>
    /// <param name="fixture">The <c>AREA/name</c> id of one of <see cref="All"/>.</param>
    /// <returns>The files, in the order they are written.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<(string FileName, byte[] Bytes)> Files(string fixture) => fixture switch
    {
        CellIsCellRef =>
        [
            ("input.xlsx", Build(fixture)),
            (CellIsRowWrapFile, BuildCellIsRowWrap()),
        ],
        ExpressionRefused =>
        [
            ("input.xlsx", Build(fixture)),
            (ExpressionRefusedExcelRefusedFile, BuildExpressionRefused(ExpressionRefusedExcelRefusedCauses)),
        ],
        _ => [("input.xlsx", Build(fixture))],
    };

    /// <summary>Builds a fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id of one of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        // One builder for two ids: the render fixture is the probe input's bytes, for the reason
        // DataBarClassic's own remarks give. Routed here rather than copied on disk so that a
        // regeneration writes both directories from the same call and neither can go stale.
        DataBarClassicDefaults or DataBarClassic => BuildDataBarClassicDefaults(),
        DataBarX14 => BuildDataBarX14(),
        PriorityStop => BuildPriorityStop(),
        BlanksErrors => BuildBlanksErrors(),
        TextRules => BuildTextRules(),
        DupUnique => BuildDupUnique(),
        ExpressionDetect => BuildExpressionDetect(),
        ExpressionRefused => BuildExpressionRefused(ExpressionRefusedOpenCauses),
        PivotDetect => BuildPivotDetect(),
        CellIsOperators => BuildCellIsOperators(),
        CellIsCellRef => BuildCellIsCellRef(),
        CellIsMixedTypes => BuildCellIsMixedTypes(),

        // FS-04 §5.1's computed operands and §4's `formula` cfvos, built by the partial half of
        // this type in CfFixtures.Formula.cs — the two workbooks whose cells carry formulas.
        CellIsComputed => BuildCellIsComputed(),
        CfvoFormula => BuildCfvoFormula(),
        TimePeriod => BuildTimePeriod(),
        Top10Variants => BuildTop10Variants(),
        AboveAverage => BuildAboveAverage(),
        DxfMerge => BuildDxfMerge(),
        ColorScale => BuildColorScale(),
        IconSetsAll => BuildIconSetsAll(),

        // FS-04 §9's four, built by the partial half of this type in CfFixtures.Sparklines.cs.
        SparklineLine or SparklineColumn or SparklineWinLoss or SparklineUnsupported =>
            BuildSparkline(fixture),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown CF fixture."),
    };

    private static byte[] BuildDataBarClassicDefaults() =>
        Package(DataBarSheet, DataBarSheetXml(), MinimalStyles());

    /// <summary>
    /// The five-part package every CF fixture is: content types, package rels, a workbook naming
    /// one sheet, the workbook's rels, the sheet, and the styles part its <c>@dxfId</c>s address.
    /// </summary>
    /// <param name="sheetName">The sheet's name.</param>
    /// <param name="sheetXml">The worksheet part.</param>
    /// <param name="stylesXml">The styles part.</param>
    /// <returns>The container bytes, a function of the content alone.</returns>
    /// <remarks>
    /// Stored rather than deflated, by way of <see cref="TestPackage.Of"/>. This assembly
    /// multi-targets, so
    /// <see cref="FixtureRegeneration.The_committed_CF_bytes_are_what_the_generator_produces"/>
    /// runs under both runtimes, and <see cref="ZipBuilder.BuildStored(IReadOnlyList{ZipEntrySpec})"/> states why no single
    /// deflated file can satisfy it once a part crosses about a kilobyte of compressed output —
    /// <see cref="IconSetsAll"/> and <see cref="DataBarX14"/> both do. Every one of these
    /// fixtures' exact bytes is cited by SHA-256 in <c>spec/excel-verdicts.json</c>, so storing is
    /// what keeps that hash a fact about the fixture rather than about the runtime that last
    /// packed it.
    /// </remarks>
    private static byte[] Package(string sheetName, string sheetXml, string stylesXml) =>
        TestPackage.Of([.. Parts(sheetName, sheetXml, stylesXml)]);

    /// <summary>Those five parts, in the order they are written.</summary>
    private static (string Name, string Content)[] Parts(
        string sheetName,
        string sheetXml,
        string stylesXml) =>
        [
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/styles.xml", StylesContentType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", Workbook(sheetName)),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "styles", "styles.xml"))),
            ("xl/worksheets/sheet1.xml", sheetXml),
            ("xl/styles.xml", stylesXml),
        ];

    // TestPackage.Workbook() hard-codes the sheet name, and these workbooks are opened by hand in
    // Excel — a named sheet is what the probe's screenshots and its `oracle.json` refer to, and
    // what the evaluation fixtures' report locations are asserted against.
    private static string Workbook(string sheetName) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{sheetName}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

    private static string DataBarSheetXml()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");

        // CT_Worksheet's sequence is fixed, and this file has to satisfy desktop Excel's schema
        // check rather than only Rendlio's forward read: dimension, sheetViews, sheetFormatPr,
        // cols, sheetData, then conditionalFormatting.
        xml.Append("""<dimension ref="A2:D14"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append("""<sheetFormatPr defaultRowHeight="15"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cols><col min="1" max="4" width="{ProbeColumnWidth}" customWidth="1"/></cols>""");

        xml.Append("<sheetData>");
        foreach ((int row, double? height, (int Column, double Value)[] cells) in Rows())
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}"{RowHeight(height)}>""");
            foreach ((int column, double value) in cells)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{ColumnName(column)}{row}"><v>{value.ToString("R", CultureInfo.InvariantCulture)}</v></c>""");
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        // One block per probed column. Every attribute FS-04 §1 gives the classic `dataBar` a
        // default for — @minLength, @maxLength, @showValue — is omitted, so 10/90/1 have to be
        // produced; and there is no `extLst` on the rule, the block or the sheet, so the five
        // attributes §1 only defaults on the x14 element have no stated value at all. That
        // absence is the fixture.
        int priority = 1;
        foreach ((string _, string sqref, int _, int _, double[] _, double? _) in Blocks)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{sqref}">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="dataBar" priority="{priority}"><dataBar><cfvo type="min"/><cfvo type="max"/><color rgb="{BarFillArgb}"/></dataBar></cfRule>""");
            xml.Append("</conditionalFormatting>");
            priority++;
        }

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// A row's stated height as attribute text, or empty for the sheet default. Escaped rather
    /// than a raw string: the fragment ends on a quote character, which a single-line raw string
    /// cannot carry as content.
    /// </summary>
    private static string RowHeight(double? height) => height is double points
        ? string.Create(CultureInfo.InvariantCulture, $" ht=\"{points}\" customHeight=\"1\"")
        : string.Empty;

    /// <summary>
    /// The sheet's rows in ascending order, each with its stated height and its cells in ascending
    /// column order — which is what <c>sheetData</c> has to be for Excel to open the file at all
    /// (<c>PARSE/sheetdata-unordered</c> pins that it refuses otherwise).
    /// </summary>
    private static IEnumerable<(int Row, double? Height, (int Column, double Value)[] Cells)> Rows() =>
        Blocks
            .SelectMany(static block => block.Values.Select((value, index) => (
                Row: block.FirstRow + index,
                block.Height,
                Cell: (block.Column, value))))
            .GroupBy(static entry => entry.Row)
            .OrderBy(static group => group.Key)
            .Select(static group => (
                Row: group.Key,
                Height: SharedHeight(group.Key, group.Select(static entry => entry.Height)),
                Cells: group
                    .Select(static entry => entry.Cell)
                    .OrderBy(static cell => cell.Column)
                    .ToArray()));

    /// <summary>
    /// The one height a shared row may state. Throws rather than picking a winner: <c>ht</c> is a
    /// row attribute, so two blocks meeting on one row can only agree, and the probe's readings are
    /// keyed to specific row heights (15/60/9 pt). Silently taking the first would let a later
    /// fixture edit move a bar's band without any test noticing.
    /// </summary>
    /// <exception cref="InvalidOperationException">Two blocks state different heights for the row.</exception>
    private static double? SharedHeight(int row, IEnumerable<double?> heights)
    {
        double[] stated = [.. heights.OfType<double>().Distinct()];
        return stated.Length switch
        {
            0 => null,
            1 => stated[0],
            _ => throw new InvalidOperationException(
                $"Row {row} is shared by blocks stating different heights: {string.Join(", ", stated)}."),
        };
    }

    private static string ColumnName(int column)
    {
        var name = new StringBuilder();
        for (int remaining = column; remaining > 0; remaining = (remaining - 1) / 26)
        {
            name.Insert(0, (char)('A' + ((remaining - 1) % 26)));
        }

        return name.ToString();
    }

    /// <summary>
    /// <see cref="Styles"/> with the one General <c>cellXf</c> six of these seven fixtures need. No
    /// colour in it is referenced by anything — the bars' fill is stated on the rules as
    /// <c>@rgb</c>, so the package needs no theme part and the readings cannot depend on theme
    /// resolution.
    /// </summary>
    /// <param name="differentialFormats">The <c>dxfs</c> entries, in index order.</param>
    /// <returns>The part's text.</returns>
    private static string MinimalStyles(params string[] differentialFormats) =>
        Styles([GeneralCellXf], differentialFormats);

    /// <summary>The only <c>cellXf</c> most of these fixtures need: General, at index 0.</summary>
    private const string GeneralCellXf = """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""";

    /// <summary>
    /// A second <c>cellXf</c>, at index 1, applying built-in <c>numFmtId</c> 14 — the short date.
    /// </summary>
    /// <remarks>
    /// <see cref="TextRules"/>'s alone, and its subject: FS-04 §5.2 derives a numeric cell's text
    /// through <b>General</b>, not through the format the cell displays, so a date-formatted serial
    /// is where the two readings of FS-04 Open 3 disagree. 14 is one of FS-01 §6.3's built-in ids,
    /// so it needs no <c>numFmts</c> record of its own.
    /// </remarks>
    private const string ShortDateCellXf =
        """<xf numFmtId="14" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""";

    /// <summary>
    /// The smallest <c>styles.xml</c> desktop Excel accepts without repairing, with a chosen
    /// <c>cellXfs</c> table: one font, the two fills its writer always emits (<c>none</c> then
    /// <c>gray125</c>), one border, and the <c>Normal</c> style at <c>xfId</c> 0.
    /// </summary>
    /// <param name="cellFormats">The <c>cellXfs</c> entries, in index order.</param>
    /// <param name="differentialFormats">The <c>dxfs</c> entries, in index order.</param>
    /// <returns>The part's text.</returns>
    private static string Styles(string[] cellFormats, string[] differentialFormats)
    {
        // CT_Stylesheet's sequence puts `dxfs` after `cellStyles`, which is what a desktop Excel
        // schema check enforces and Rendlio's own depth-keyed walk does not — so the order is
        // stated here rather than left to whichever reader is looking.
        string dxfs = differentialFormats.Length == 0
            ? string.Empty
            : string.Create(
                CultureInfo.InvariantCulture,
                $"""<dxfs count="{differentialFormats.Length}">{string.Concat(differentialFormats)}</dxfs>""");

        string xfs = string.Create(
            CultureInfo.InvariantCulture,
            $"""<cellXfs count="{cellFormats.Length}">{string.Concat(cellFormats)}</cellXfs>""");

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>{xfs}<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>{dxfs}</styleSheet>""");
    }

    /// <summary>
    /// The five differential formats the evaluation fixtures claim facets through, in <c>dxfs</c>
    /// index order. Between them they cover FS-04 §6's facets, all but the fill's three once, so a
    /// claim recorded against the wrong facet cannot hide behind a second dxf that also claims it.
    /// </summary>
    /// <remarks>
    /// <c>CT_Dxf</c>'s sequence is font, numFmt, fill, alignment, border, protection — stated in
    /// that order below for the reason <see cref="MinimalStyles"/> gives.
    /// </remarks>
    private static readonly string[] FacetDxfs =
    [
        // 0 — font.bold + fill
        """<dxf><font><b/></font><fill><patternFill patternType="solid"><bgColor rgb="FFFFEB9C"/></patternFill></fill></dxf>""",

        // 1 — fill + border.left
        """<dxf><fill><patternFill patternType="solid"><bgColor rgb="FFC6EFCE"/></patternFill></fill><border><left style="thin"><color rgb="FF9C0006"/></left></border></dxf>""",

        // 2 — font.italic + font.color
        """<dxf><font><i/><color rgb="FF9C0006"/></font></dxf>""",

        // 3 — numFmt
        """<dxf><numFmt numFmtId="165" formatCode="0.00"/></dxf>""",

        // 4 — font.strike + font.underline + border.right/top/bottom
        """<dxf><font><strike/><u val="single"/></font><border><right style="thin"/><top style="thin"/><bottom style="thin"/></border></dxf>""",
    ];

    /// <summary>
    /// <see cref="PriorityStop"/> — FS-04 §3, one column per step it settles.
    /// </summary>
    /// <remarks>
    /// <para><b>A</b> is the priority column: three blocks state seven rules whose priorities
    /// interleave across them, two of them tied at 2 so the document-order tie-break of step 2 is
    /// falsifiable, and the <c>containsBlanks</c> at priority 3 carries <c>stopIfTrue</c> so a
    /// blank cell truncates while a non-blank one runs the whole list. Its <c>expression</c> rule
    /// sits at priority 1, where it would claim every facet if it matched — which is what makes
    /// "an expression rule never matches, so it never truncates" something the fixture can
    /// fail.</para>
    /// <para><b>B</b> and <b>C</b> are step 5 and §3.4: two <c>dataBar</c>s and two
    /// <c>colorScale</c>s over B, two <c>iconSet</c>s over C, each pair disagreeing about
    /// <c>@showValue</c> so which one won is visible; the second bar and the first icon set carry
    /// <c>stopIfTrue</c>, which ECMA-376 forbids there and §3.4 ignores, so the ordinary rule below
    /// each of them must still match. <b>D</b> is step 6: a matching rule whose <c>@dxfId</c>
    /// addresses no record, carrying <c>stopIfTrue</c>, so it truncates a rule that would have
    /// claimed — "still evaluated for stopIfTrue purposes but applies no formatting" in one cell.
    /// <b>F1:G1</b> is merged: G1 holds no cell of its own, so a rule evaluated against G1 rather
    /// than against the anchor would read it as blank and match the opposite rule.</para>
    /// </remarks>
    private static byte[] BuildPriorityStop()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:G6"));
        xml.Append("<sheetData>");
        xml.Append("""<row r="1"><c r="B1"><v>0</v></c><c r="C1"><v>1</v></c><c r="D1"><v>3</v></c><c r="F1"><v>7</v></c></row>""");
        xml.Append(
            """<row r="2"><c r="A2" t="inlineStr"><is><t xml:space="preserve"></t></is></c><c r="B2"><v>5</v></c><c r="C2"><v>2</v></c><c r="D2"><v>4</v></c></row>""");
        xml.Append(
            """<row r="3"><c r="A3" t="inlineStr"><is><t xml:space="preserve">   </t></is></c><c r="B3"><v>10</v></c></row>""");
        xml.Append("""<row r="4"><c r="A4" t="e"><v>#DIV/0!</v></c></row>""");
        xml.Append("""<row r="5"><c r="A5"><v>5</v></c></row>""");
        xml.Append("""<row r="6"><c r="A6" t="inlineStr"><is><t>x</t></is></c></row>""");
        xml.Append("</sheetData>");
        xml.Append("""<mergeCells count="1"><mergeCell ref="F1:G1"/></mergeCells>""");

        // Block 1 and block 3 both state a rule at priority 2; block 1's comes first in document
        // order and must therefore win every facet the two contest (§3 step 2's tie-break).
        xml.Append("""<conditionalFormatting sqref="A1:A6">""");
        xml.Append("""<cfRule type="expression" dxfId="4" priority="1"><formula>$A1&gt;0</formula></cfRule>""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="1" priority="2"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("""<cfRule type="containsErrors" dxfId="0" priority="7"><formula>ISERROR(A1)</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("""<conditionalFormatting sqref="A1:A6">""");
        xml.Append("""<cfRule type="containsBlanks" dxfId="2" priority="3" stopIfTrue="1"><formula>LEN(TRIM(A1))=0</formula></cfRule>""");
        xml.Append("""<cfRule type="notContainsErrors" dxfId="4" priority="6"><formula>NOT(ISERROR(A1))</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("""<conditionalFormatting sqref="A1:A6">""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="0" priority="2"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="3" priority="4"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("""<conditionalFormatting sqref="B1:B4">""");
        xml.Append(
            """<cfRule type="dataBar" priority="10"><dataBar showValue="0"><cfvo type="min"/><cfvo type="max"/><color rgb="FF638EC6"/></dataBar></cfRule>""");
        xml.Append(
            """<cfRule type="colorScale" priority="11"><colorScale><cfvo type="min"/><cfvo type="max"/><color rgb="FFF8696B"/><color rgb="FF63BE7B"/></colorScale></cfRule>""");
        xml.Append(
            """<cfRule type="dataBar" priority="12" stopIfTrue="1"><dataBar showValue="1"><cfvo type="min"/><cfvo type="max"/><color rgb="FFFF0000"/></dataBar></cfRule>""");
        xml.Append(
            """<cfRule type="colorScale" priority="13"><colorScale><cfvo type="min"/><cfvo type="max"/><color rgb="FFFFFFFF"/><color rgb="FF000000"/></colorScale></cfRule>""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="0" priority="14"><formula>LEN(TRIM(B1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("""<conditionalFormatting sqref="C1:C3">""");
        xml.Append(
            """<cfRule type="iconSet" priority="20" stopIfTrue="1"><iconSet showValue="1"><cfvo type="percent" val="0"/><cfvo type="percent" val="33"/><cfvo type="percent" val="67"/></iconSet></cfRule>""");
        xml.Append(
            """<cfRule type="iconSet" priority="21"><iconSet iconSet="3Flags" showValue="0"><cfvo type="percent" val="0"/><cfvo type="percent" val="33"/><cfvo type="percent" val="67"/></iconSet></cfRule>""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="3" priority="22"><formula>LEN(TRIM(C1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("""<conditionalFormatting sqref="D1:D2">""");
        xml.Append(MissingDxfRule);
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="0" priority="31"><formula>LEN(TRIM(D1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("""<conditionalFormatting sqref="F1:G1">""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="1" priority="40"><formula>LEN(TRIM(F1))&gt;0</formula></cfRule>""");
        xml.Append("""<cfRule type="containsBlanks" dxfId="2" priority="41"><formula>LEN(TRIM(F1))=0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(PriorityStopSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>
    /// The rule whose <c>@dxfId</c> addresses no <c>dxfs</c> record — <see cref="FacetDxfs"/> has
    /// five, so 99 is out of range by a margin no later edit will close.
    /// </summary>
    private const string MissingDxfRule =
        """<cfRule type="notContainsBlanks" dxfId="99" priority="30" stopIfTrue="1"><formula>LEN(TRIM(D1))&gt;0</formula></cfRule>""";

    /// <summary>
    /// <see cref="BlanksErrors"/> — FS-04 §5.3's four rule types over one column holding every
    /// value class the section distinguishes.
    /// </summary>
    /// <remarks>
    /// <para>The blank half turns on U+0020 <em>alone</em>: an empty inline string, one space and
    /// three spaces are blank; a non-breaking space (U+00A0), a tab and <c>" a "</c> are not. Those
    /// three are what separates §5.3's rule from <c>string.IsNullOrWhiteSpace</c>, which would
    /// swallow all of them.</para>
    /// <para>The error half carries all nine kinds FS-04 §2 names. Two of the nine are literals
    /// desktop Excel will not load from a cached <c>t="e"</c> cell, which is why this workbook's
    /// ledger verdict is a declared refusal rather than an accident — see its README and
    /// <c>spec/fixtures/NUM/bool-error</c>, which is the same trade made for the same reason.
    /// Dropping them would test §5.3's "any Error kind" against two thirds of the kinds.</para>
    /// <para>None of the four rules carries <c>stopIfTrue</c>, so every cell runs the whole list
    /// and the matched set is the answer to all four questions at once — which is what makes the
    /// <c>not…</c> variants testable as exact negations rather than one at a time.</para>
    /// </remarks>
    private static byte[] BuildBlanksErrors()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:A21"));
        xml.Append("<sheetData>");

        // A1 is deliberately absent: FS-01 §4.1 makes a cell that is not there Blank, and §5.3's
        // first clause is about exactly that cell.
        xml.Append("""<row r="2"><c r="A2" t="inlineStr"><is><t xml:space="preserve"></t></is></c></row>""");
        xml.Append("""<row r="3"><c r="A3" t="inlineStr"><is><t xml:space="preserve"> </t></is></c></row>""");
        xml.Append("""<row r="4"><c r="A4" t="inlineStr"><is><t xml:space="preserve">   </t></is></c></row>""");
        xml.Append("""<row r="5"><c r="A5" t="inlineStr"><is><t xml:space="preserve">&#160;</t></is></c></row>""");
        xml.Append("""<row r="6"><c r="A6" t="inlineStr"><is><t xml:space="preserve">&#9;</t></is></c></row>""");
        xml.Append("""<row r="7"><c r="A7" t="inlineStr"><is><t xml:space="preserve"> a </t></is></c></row>""");
        xml.Append("""<row r="8"><c r="A8" t="inlineStr"><is><t>a</t></is></c></row>""");
        xml.Append("""<row r="9"><c r="A9"><v>0</v></c></row>""");
        xml.Append("""<row r="10"><c r="A10"><v>5</v></c></row>""");
        xml.Append("""<row r="11"><c r="A11" t="b"><v>0</v></c></row>""");
        xml.Append("""<row r="12"><c r="A12" t="b"><v>1</v></c></row>""");

        int row = FirstErrorRow;
        foreach (string literal in ErrorLiterals)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<row r="{row}"><c r="A{row}" t="e"><v>{literal}</v></c></row>""");
            row++;
        }

        xml.Append("</sheetData>");

        // One block per type, in §5.3's own order, each at its own priority and its own dxf — so
        // the matched list for a cell reads directly as which of the four fired.
        xml.Append("""<conditionalFormatting sqref="A1:A21">""");
        xml.Append("""<cfRule type="containsBlanks" dxfId="0" priority="1"><formula>LEN(TRIM(A1))=0</formula></cfRule>""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="2" priority="2"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("""<cfRule type="containsErrors" dxfId="3" priority="3"><formula>ISERROR(A1)</formula></cfRule>""");
        xml.Append("""<cfRule type="notContainsErrors" dxfId="1" priority="4"><formula>NOT(ISERROR(A1))</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(BlanksErrorsSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>The first row of <see cref="BlanksErrors"/>'s error block.</summary>
    internal const int FirstErrorRow = 13;

    /// <summary>
    /// The nine error literals FS-04 §2 lists, in that order — the rows from
    /// <see cref="FirstErrorRow"/> down.
    /// </summary>
    internal static IReadOnlyList<string> ErrorLiterals =>
        ["#DIV/0!", "#N/A", "#NAME?", "#NULL!", "#NUM!", "#REF!", "#VALUE!", "#SPILL!", "#CALC!"];

    /// <summary>The needle the <see cref="TextRules"/> column-A block states, as <c>@text</c>.</summary>
    /// <remarks>
    /// Two characters, and chosen so that every value class §5.2 names can reach a verdict on it:
    /// <c>FALSE</c> holds it and <c>TRUE</c> does not, <c>#VALUE!</c> holds it and <c>#DIV/0!</c>
    /// does not. A needle only text cells could match would leave the Boolean and Error rows of
    /// §5.2's table asserted by a set of cells that all answer "no".
    /// </remarks>
    internal const string TextNeedle = "AL";

    /// <summary>The needle <see cref="TextRules"/>' column-B block states — FS-04 Open 3's own.</summary>
    internal const string YearNeedle = "2024";

    /// <summary>
    /// The needle <see cref="TextRules"/>' second column-B rule states: the decimal point.
    /// </summary>
    /// <remarks>
    /// §5.2's "invariant locale" in one cell. <c>B6</c> is <c>2024.5</c>, whose General rendering
    /// holds this needle under the invariant locale and does not under any comma-decimal culture —
    /// so a derivation that reached for the render culture stops matching here.
    /// </remarks>
    internal const string DecimalNeedle = "4.5";

    /// <summary>The serial <see cref="TextRules"/> puts under <see cref="ShortDateCellXf"/>.</summary>
    /// <remarks>
    /// 1 January 2024 in the 1900 date system. Its General rendering is <c>45292</c>, which does not
    /// hold <see cref="YearNeedle"/>, while the date it displays as does — which is the whole of FS-04
    /// Open 3's discovery task, in one cell.
    /// </remarks>
    internal const int DateSerial2024 = 45292;

    /// <summary>
    /// <see cref="TextRules"/> — FS-04 §5.2 in three blocks: the fold and the needle positions
    /// (column A), the General derivation of a numeric cell (column B), and the empty needle
    /// (column C).
    /// </summary>
    /// <remarks>
    /// <para><b>A</b> states all four types at priorities 1–4 over one column and <b>none of them
    /// carries <c>stopIfTrue</c></b>, so every cell runs the whole list and its matched set answers
    /// all four questions at once — the same shape, and the same reason, as
    /// <see cref="BuildBlanksErrors"/>. Its rows cover the needle at the start, at the end, in the
    /// middle and nowhere; the same needle in the other case; and every value class §5.2's table
    /// names, with a matching and a non-matching cell for the Boolean and Error rows so neither is
    /// asserted only by a "no".</para>
    /// <para><b>B</b> is the Number row on its own, because it is the row §5.2 derives rather than
    /// reads: <c>containsText "2024"</c> over plain numeric cells, and over a serial carrying
    /// <see cref="ShortDateCellXf"/> whose <em>display</em> holds the needle and whose General
    /// rendering does not (Open 3). Its second rule, <c>containsText "4.5"</c>, is the invariant
    /// locale: only <c>B6</c> can match it, and only while the decimal point is a point.</para>
    /// <para><b>C</b> is the empty needle, which §5.2 gives a sentence of its own: all four types
    /// again, each with <c>text=""</c>, over a blank, a text, a number and an error. <b>D</b> is the
    /// same without the formulas, and shows nothing.</para>
    /// </remarks>
    private static byte[] BuildTextRules()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:D13"));
        xml.Append("<sheetData>");

        // A1, C1 and D1 are absent: FS-01 §4.1 makes a cell that is not there Blank, and §5.2's
        // Blank row — "" for S, and the cell the empty needle still has to match — is about that
        // cell.
        xml.Append("""<row r="1"><c r="B1"><v>2024</v></c></row>""");
        xml.Append(
            """<row r="2"><c r="A2" t="inlineStr"><is><t>AL</t></is></c><c r="B2"><v>20241</v></c><c r="C2" t="inlineStr"><is><t>x</t></is></c><c r="D2" t="inlineStr"><is><t>x</t></is></c></row>""");
        xml.Append(
            """<row r="3"><c r="A3" t="inlineStr"><is><t>al</t></is></c><c r="B3"><v>12024</v></c><c r="C3"><v>5</v></c><c r="D3"><v>5</v></c></row>""");
        xml.Append(
            """<row r="4"><c r="A4" t="inlineStr"><is><t>ALPHA</t></is></c><c r="B4"><v>2023</v></c><c r="C4" t="e"><v>#N/A</v></c><c r="D4" t="e"><v>#N/A</v></c></row>""");

        // B5 is the Open 3 cell: a 2024 serial under the short-date cellXf. Its display holds the
        // needle; its General rendering, 45292, does not.
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<row r="5"><c r="A5" t="inlineStr"><is><t>REAL</t></is></c><c r="B5" s="1"><v>{DateSerial2024}</v></c></row>""");
        xml.Append(
            """<row r="6"><c r="A6" t="inlineStr"><is><t>hALo</t></is></c><c r="B6"><v>2024.5</v></c></row>""");
        xml.Append("""<row r="7"><c r="A7" t="inlineStr"><is><t xml:space="preserve">A L</t></is></c></row>""");
        xml.Append("""<row r="8"><c r="A8" t="inlineStr"><is><t xml:space="preserve"></t></is></c></row>""");
        xml.Append("""<row r="9"><c r="A9"><v>12</v></c></row>""");
        xml.Append("""<row r="10"><c r="A10" t="b"><v>0</v></c></row>""");
        xml.Append("""<row r="11"><c r="A11" t="b"><v>1</v></c></row>""");
        xml.Append("""<row r="12"><c r="A12" t="e"><v>#VALUE!</v></c></row>""");
        xml.Append("""<row r="13"><c r="A13" t="e"><v>#DIV/0!</v></c></row>""");
        xml.Append("</sheetData>");

        // Block A — the four types, in §5.2's own order, one priority and one dxf each.
        xml.Append("""<conditionalFormatting sqref="A1:A13">""");
        xml.Append(TextRule("containsText", TextNeedle, "A1", dxfId: 0, priority: 1));
        xml.Append(TextRule("notContainsText", TextNeedle, "A1", dxfId: 1, priority: 2));
        xml.Append(TextRule("beginsWith", TextNeedle, "A1", dxfId: 2, priority: 3));
        xml.Append(TextRule("endsWith", TextNeedle, "A1", dxfId: 4, priority: 4));
        xml.Append("</conditionalFormatting>");

        // Block B — the Number row: the year needle over plain serials and over the date-formatted
        // one, then the decimal point that only the invariant locale writes.
        xml.Append("""<conditionalFormatting sqref="B1:B6">""");
        xml.Append(TextRule("containsText", YearNeedle, "B1", dxfId: 0, priority: 10));
        xml.Append(TextRule("containsText", DecimalNeedle, "B1", dxfId: 1, priority: 11));
        xml.Append("</conditionalFormatting>");

        // Block C — the empty needle, all four types again.
        xml.Append("""<conditionalFormatting sqref="C1:C4">""");
        xml.Append(TextRule("containsText", string.Empty, "C1", dxfId: 0, priority: 20));
        xml.Append(TextRule("notContainsText", string.Empty, "C1", dxfId: 1, priority: 21));
        xml.Append(TextRule("beginsWith", string.Empty, "C1", dxfId: 2, priority: 22));
        xml.Append(TextRule("endsWith", string.Empty, "C1", dxfId: 4, priority: 23));
        xml.Append("</conditionalFormatting>");

        // Block D — the same four rules over the same values as block C, without the formula. Excel
        // writes one for every text rule it authors and applies nothing else (FS-04 §5.2), so the two
        // blocks side by side show in one glance that these four do nothing.
        xml.Append("""<conditionalFormatting sqref="D1:D4">""");
        xml.Append(TextRule("containsText", string.Empty, cell: null, dxfId: 0, priority: 30));
        xml.Append(TextRule("notContainsText", string.Empty, cell: null, dxfId: 1, priority: 31));
        xml.Append(TextRule("beginsWith", string.Empty, cell: null, dxfId: 2, priority: 32));
        xml.Append(TextRule("endsWith", string.Empty, cell: null, dxfId: 4, priority: 33));
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(TextRulesSheet, xml.ToString(), Styles([GeneralCellXf, ShortDateCellXf], FacetDxfs));
    }

    /// <summary>One §5.2 <c>cfRule</c> as Excel writes it: the needle on <c>@text</c> and in the formula.</summary>
    /// <param name="type">The <c>ST_CfType</c> value.</param>
    /// <param name="needle">The needle; the empty string writes <c>text=""</c>.</param>
    /// <param name="cell">
    /// The first cell of the rule's range, which the formula names; <see langword="null"/> for a rule
    /// without a formula.
    /// </param>
    /// <param name="dxfId">The <see cref="FacetDxfs"/> index it claims through.</param>
    /// <param name="priority">Its <c>@priority</c>.</param>
    /// <returns>The element's text.</returns>
    private static string TextRule(string type, string needle, string? cell, int dxfId, int priority)
    {
        string? formula = cell is null ? null : type switch
        {
            "containsText" => $"NOT(ISERROR(SEARCH(\"{needle}\",{cell})))",
            "notContainsText" => $"ISERROR(SEARCH(\"{needle}\",{cell}))",
            "beginsWith" => $"LEFT({cell},LEN(\"{needle}\"))=\"{needle}\"",
            _ => $"RIGHT({cell},LEN(\"{needle}\"))=\"{needle}\"",
        };

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="{type}" dxfId="{dxfId}" priority="{priority}" text="{needle}">{(formula is null ? string.Empty : "<formula>" + formula + "</formula>")}</cfRule>""");
    }

    /// <summary>
    /// The two ranges <see cref="DupUnique"/>'s first block states, as one space-separated
    /// <c>@sqref</c>.
    /// </summary>
    internal const string DupUnionSqref = "A1:A8 C1:C4";

    /// <summary>The one range <see cref="DupUnique"/>'s second block states.</summary>
    internal const string DupColumnSqref = "A1:A8";

    /// <summary>
    /// The value <see cref="DupUnique"/> writes at <c>A4</c>, as the file's <c>&lt;v&gt;</c> text —
    /// the double <c>0.1 + 0.2</c> is, round-tripped.
    /// </summary>
    /// <remarks>
    /// Written as a literal rather than computed, so the committed bytes do not depend on how a
    /// runtime formats a <c>double</c>; that it really is <c>0.1 + 0.2</c> is asserted from the
    /// parse, where a drift would be a fact about the fixture rather than about the generator.
    /// FS-04 §5.4 keys it <c>N:0.3</c> under <c>G15</c>, which is what makes it a duplicate of
    /// <c>A5</c>.
    /// </remarks>
    internal const string SumOfTenthsLiteral = "0.30000000000000004";

    /// <summary>
    /// <see cref="DupUnique"/> — FS-04 §5.4 over a two-range union, with a one-range rule beside it
    /// so the scope is per rule rather than per sheet.
    /// </summary>
    /// <remarks>
    /// <para><b>The union is the subject.</b> <c>A1</c> holds <c>alpha</c> and <c>C1</c> holds
    /// <c>ALPHA</c>: one duplicate pair that exists only because the two ranges are one scope and
    /// only because §5.4 groups case-insensitively. <c>A8</c> and <c>C3</c> are the same pair for
    /// the Boolean key, and <c>C4</c>'s <c>FALSE</c> is the unique one beside them, so
    /// <c>B:TRUE</c> and <c>B:FALSE</c> cannot both be read off one cell.</para>
    /// <para><b><c>B1</c> is outside every rule and holds <c>1</c>, which <c>A2</c> also holds.</b>
    /// A scope taken as "the sheet" rather than "the rule's range union" turns <c>A2</c> from
    /// unique into a duplicate, so the control fails the fixture in the direction a used-range
    /// optimisation would drift.</para>
    /// <para><b>The second block re-asks the first block's question with a smaller scope.</b> Its
    /// <c>duplicateValues</c> covers <c>A1:A8</c> alone, where <c>alpha</c> and <c>TRUE</c> each
    /// occur once and the two thirds do not — so <c>A1</c> and <c>A8</c> match the union's rule and
    /// not this one, which is "the rule's own range union" stated as a difference rather than as
    /// an agreement.</para>
    /// <para><b>Blank and Error are here twice over.</b> <c>A6</c> is absent and <c>A7</c>/<c>C2</c>
    /// both hold <c>#N/A</c> — the same literal in the same scope, so "never counted and never
    /// match" is falsifiable in the way that matters: a keying that counted errors would make them
    /// a duplicate pair.</para>
    /// </remarks>
    private static byte[] BuildDupUnique()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:C8"));
        xml.Append("<sheetData>");
        xml.Append(
            """<row r="1"><c r="A1" t="inlineStr"><is><t>alpha</t></is></c><c r="B1"><v>1</v></c><c r="C1" t="inlineStr"><is><t>ALPHA</t></is></c></row>""");
        xml.Append("""<row r="2"><c r="A2"><v>1</v></c><c r="C2" t="e"><v>#N/A</v></c></row>""");
        xml.Append(
            """<row r="3"><c r="A3" t="inlineStr"><is><t>1</t></is></c><c r="C3" t="b"><v>1</v></c></row>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<row r="4"><c r="A4"><v>{SumOfTenthsLiteral}</v></c><c r="C4" t="b"><v>0</v></c></row>""");
        xml.Append("""<row r="5"><c r="A5"><v>0.3</v></c></row>""");

        // Row 6 is absent altogether: A6 is §5.4's Blank cell, and FS-01 §4.1 makes an absent cell
        // and an empty one the same thing.
        xml.Append("""<row r="7"><c r="A7" t="e"><v>#N/A</v></c></row>""");
        xml.Append("""<row r="8"><c r="A8" t="b"><v>1</v></c></row>""");
        xml.Append("</sheetData>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{DupUnionSqref}">""");
        xml.Append("""<cfRule type="duplicateValues" dxfId="0" priority="1"/>""");
        xml.Append("""<cfRule type="uniqueValues" dxfId="1" priority="2"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{DupColumnSqref}">""");
        xml.Append("""<cfRule type="duplicateValues" dxfId="2" priority="3"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(DupUniqueSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>
    /// <see cref="ExpressionDetect"/> — one <c>expression</c> rule and one ordinary rule over the
    /// same cells, so "detected, reported, not applied" is separable from "the sheet's CF stopped
    /// working".
    /// </summary>
    private static byte[] BuildExpressionDetect()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:A3"));
        xml.Append(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="2"><c r="A2"><v>2</v></c></row><row r="3"><c r="A3"><v>3</v></c></row></sheetData>""");

        // Priority 1, so a matcher that evaluated the formula would claim before anything else
        // could — and priority 2's claim is what shows it did not.
        xml.Append("""<conditionalFormatting sqref="A1:A3">""");
        xml.Append("""<cfRule type="expression" dxfId="0" priority="1"><formula>$A1&gt;1</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");
        xml.Append("""<conditionalFormatting sqref="A1:A3">""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="2" priority="2"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(ExpressionDetectSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    // -------------------------------------------------------------------------------------------
    // CF/expression-refused — FS-04 §5.11's Refusal paragraph, one rule per cause.
    // -------------------------------------------------------------------------------------------

    /// <summary>
    /// One rule of <see cref="ExpressionRefused"/>: a cause on FS-11 §3.3's preflight list, and the
    /// <c>cfRule/formula</c> text that reaches it.
    /// </summary>
    /// <param name="Key">
    /// The cause's short name. The fixture's README keys its table on it and
    /// <c>ExpressionRefusedFixtureTests</c> keys its row-to-cause map on it, so a cause that moved
    /// rows moves both.
    /// </param>
    /// <param name="Formula">
    /// The formula's text, <em>unescaped</em>: every one of these carries a comparison operator and
    /// one carries an <c>&amp;</c>, so the markup is written through <see cref="Escape"/> rather
    /// than spelt with entities here, where a reader is checking the formula against FS-11's list.
    /// </param>
    /// <param name="ExcelOpens">
    /// Whether desktop Excel loads a package stating this rule and nothing else unusual —
    /// <b>observed</b>, one cause at a time, against the control package this generator produces
    /// for an empty cause list. The four that are <see langword="false"/> are why the fixture is two
    /// workbooks; <c>spec/fixtures/CF/expression-refused/README.md</c> §"Excel verdict" carries the
    /// run and <see cref="ExpressionRefusedExcelRefusedFile"/> is where they live.
    /// </param>
    internal sealed record CfRefusalCause(string Key, string Formula, bool ExcelOpens);

    /// <summary>
    /// FS-11 §3.2's structural parser limits, restated as the three formulas that pass them. The
    /// numbers are FS-11's own — length ≤ 8,192 characters, nesting depth ≤ 64, arguments per
    /// function ≤ 255 — and each formula here is exactly one past the one it names.
    /// </summary>
    /// <remarks>
    /// Written out rather than read from the document, because a generator that took its
    /// parameters from the cap it is meant to breach could not falsify it; the
    /// <em>assertion</em> side reads FS-11 and measures the committed formula against it
    /// (<c>ExpressionRefusedFixtureTests</c>), which is where the two have to agree.
    /// </remarks>
    private const int StructuralLengthTerms = 4_094;

    /// <summary>The nesting depth <see cref="NestedIfFormula"/> reaches — one past FS-11 §3.2's 64.</summary>
    private const int StructuralNestingDepth = 65;

    /// <summary>
    /// The argument count <see cref="ManyArgumentFormula"/> gives <c>CHOOSE</c> — one past FS-11
    /// §3.2's 255, counting the index argument the function takes first.
    /// </summary>
    private const int StructuralArgumentCount = 256;

    /// <summary>The defined name <see cref="ExpressionRefused"/> references and no part defines.</summary>
    internal const string UnresolvableName = "nosuchname";

    /// <summary>
    /// The three cause keys a workbook's <em>parts</em> follow: the two that need one of their own,
    /// and the one that needs a second range of cells. Named rather than spelt at the four sites
    /// that test for them, because a key typed twice is a workbook silently missing the part its
    /// cause depends on.
    /// </summary>
    internal const string ExternalReferenceCause = "external-reference";

    /// <summary><inheritdoc cref="ExternalReferenceCause" path="/summary"/></summary>
    internal const string ArrayFormulaCause = "array-formula";

    /// <summary><inheritdoc cref="ExternalReferenceCause" path="/summary"/></summary>
    internal const string StructuredReferenceCause = "structured-reference";

    /// <summary>The table <see cref="ExpressionRefused"/>'s structured reference names.</summary>
    internal const string StructuredReferenceTable = "Table1";

    /// <summary>That table's one column, and the header cell <c>D1</c> holds.</summary>
    internal const string StructuredReferenceColumn = "Col";

    /// <summary>
    /// Every cause, in the row order the workbook states them: cause <c>n</c> is the rule at
    /// priority <c>n</c> over the single cell <c>A{n}</c>.
    /// </summary>
    /// <remarks>
    /// <para>One rule per cause and one row per rule, because FS-04 §5.11 raises W2502 once per
    /// refused rule and FS-04 locates it at the rule's own ranges: rules sharing a
    /// range would produce warnings a report reader could not tell apart, and the fixture's whole
    /// subject is that <c>{reason}</c> names <em>that</em> rule's cause and no other.</para>
    /// <para>The list is FS-11 §3.3's, in its order: the profile check (step 2's
    /// <c>Used \ Profile</c>), then §3.4's excluded-by-design categories, then the five
    /// unconditional violations, then §3.2's three structural caps. <c>BAHTTEXT</c> is the one
    /// function here that is merely <em>outside</em> profile v1 rather than excluded from it by
    /// definition — the distinction §3.4's opening sentence draws.</para>
    /// </remarks>
    internal static IReadOnlyList<CfRefusalCause> ExpressionRefusedCauses { get; } =
    [
        new("out-of-profile-function", "BAHTTEXT($A1)=\"x\"", ExcelOpens: true),
        new("excluded-rng", "RAND()>0.5", ExcelOpens: true),
        new("excluded-indirect", "INDIRECT(\"A\"&ROW())>0", ExcelOpens: true),
        new("excluded-offset", "OFFSET($A$1,0,0)>0", ExcelOpens: true),
        new(ExternalReferenceCause, "[1]Sheet1!$A$1>0", ExcelOpens: true),
        new(ArrayFormulaCause, "SUM($A$1:$A$3*$B$1:$B$3)>0", ExcelOpens: true),
        new(
            StructuredReferenceCause,
            StructuredReferenceTable + "[@" + StructuredReferenceColumn + "]>0",
            ExcelOpens: false),
        new("unresolvable-name", "$A1>" + UnresolvableName, ExcelOpens: true),
        new("structural-length", LongFormula(), ExcelOpens: false),
        new("structural-nesting", NestedIfFormula(), ExcelOpens: true),
        new("structural-arguments", ManyArgumentFormula(), ExcelOpens: false),
        new("parser-rejection", "$A1>>2", ExcelOpens: false),
    ];

    /// <summary>
    /// The causes <see cref="ExpressionRefused"/>'s <c>input.xlsx</c> states — the ones desktop
    /// Excel loads, so the ordinary half of the fixture sits in an ordinary workbook.
    /// </summary>
    internal static IReadOnlyList<CfRefusalCause> ExpressionRefusedOpenCauses { get; } =
        [.. ExpressionRefusedCauses.Where(static cause => cause.ExcelOpens)];

    /// <summary>
    /// The causes <see cref="ExpressionRefusedExcelRefusedFile"/> states — the ones desktop Excel
    /// will not load, kept out of <c>input.xlsx</c> so one deliberately-refused shape cannot take
    /// the other eight down with it.
    /// </summary>
    internal static IReadOnlyList<CfRefusalCause> ExpressionRefusedExcelRefusedCauses { get; } =
        [.. ExpressionRefusedCauses.Where(static cause => !cause.ExcelOpens)];

    /// <summary>
    /// The second workbook of <see cref="ExpressionRefused"/>: the four causes Excel refuses.
    /// </summary>
    /// <remarks>
    /// Its own file for the reason <c>spec/fixtures/README.md</c> §1 gives — the ledger's question
    /// is per workbook, so a package mixing a declared refusal with eight ordinary rules can only
    /// be declared <c>refuses-by-design</c> as a whole, and the eight would then be riding on a
    /// verdict that says nothing about them. Both workbooks carry the same parts, the same cells
    /// and the same two lowest-priority rules; only the causes differ, and each cause keeps the
    /// row and the priority it has in <see cref="ExpressionRefusedCauses"/>, so the fixture reads
    /// as one table split across two files.
    /// </remarks>
    internal const string ExpressionRefusedExcelRefusedFile = "excel-refused.xlsx";

    /// <summary>
    /// The one <c>expression</c> rule of <see cref="ExpressionRefused"/> that states nothing on
    /// FS-11 §3.3's list — the same condition <see cref="ExpressionDetect"/> states.
    /// </summary>
    internal const string ExpressionRefusedEvaluableFormula = "$A1>1";

    /// <summary>
    /// <see cref="ExpressionRefused"/>'s first priority after the causes: the evaluable
    /// <c>expression</c> rule.
    /// </summary>
    internal static int ExpressionRefusedEvaluablePriority => ExpressionRefusedCauses.Count + 1;

    /// <summary>
    /// <see cref="ExpressionRefused"/>'s last priority: the <c>notContainsBlanks</c> control, which
    /// is not an <c>expression</c> rule at all and so is applied at every milestone.
    /// </summary>
    internal static int ExpressionRefusedControlPriority => ExpressionRefusedCauses.Count + 2;

    /// <summary>The <c>@sqref</c> the two lowest-priority rules cover — every row a cause sits on.</summary>
    internal static string ExpressionRefusedColumn => string.Create(
        CultureInfo.InvariantCulture,
        $"A1:A{ExpressionRefusedCauses.Count}");

    /// <summary>
    /// <see cref="ExpressionRefused"/> — one <c>expression</c> rule per cause on FS-11 §3.3's
    /// preflight list, each over its own row, under two rules that cover every one of those rows.
    /// </summary>
    /// <remarks>
    /// <para><b>Two rules under the causes, because they answer two different questions.</b> The
    /// <c>expression</c> rule at <see cref="ExpressionRefusedEvaluablePriority"/> is the one FS-04's
    /// Fixtures table calls "a rule the formatting profile does accept": its condition states
    /// nothing on §3.3's list, so it is what separates "this front refuses the rules §5.11 names"
    /// from "this front refuses every expression rule". The <c>notContainsBlanks</c> at
    /// <see cref="ExpressionRefusedControlPriority"/> is the control that is answerable <em>now</em>:
    /// it is not an <c>expression</c> rule, no milestone refuses it, and its claim on every cell is
    /// what makes "a refused rule does not take the sheet down" a fact rather than a hope. FS-11
    /// §3.3 step 3 refuses a <em>workbook</em> whose closure holds one violation; §5.11 refuses a
    /// <em>rule</em>, and these two rules are the contrast.</para>
    /// <para><b>The table and the external link are parts, not formula text</b>, and each workbook
    /// carries only the ones its own causes need. A structured reference naming no table, and an
    /// external reference with no <c>externalLinks</c> part, would each reach a preflight as
    /// something else — an unresolvable name, which row 8 already states — so the workbook holding
    /// row 7 defines <c>Table1</c> over <c>D1:D4</c> and the one holding row 5 carries an
    /// <c>externalLink</c> part. Both are detect-only parts to FS-01 §2.2 and each is reported: a
    /// table as W1026 and <c>F-PARSE-tables</c> <b><c>unsupported</c></b>, an external link as
    /// W1011 and two <c>skipped</c> occurrences. Only the first of those is an <c>unsupported</c>
    /// occurrence, and keeping it out of <c>input.xlsx</c> is why the two parts are per workbook
    /// rather than shared: FS-09 §4 reaches exit 2 on one such occurrence, so a table part beside
    /// the eight ordinary causes would make "the refusals take the run to exit 2" true whatever the
    /// CF front did with them.</para>
    /// </remarks>
    /// <param name="causes">The causes this workbook states, in priority order.</param>
    /// <returns>The container bytes.</returns>
    private static byte[] BuildExpressionRefused(IReadOnlyList<CfRefusalCause> causes)
    {
        bool table = States(causes, StructuredReferenceCause);
        bool externalLink = States(causes, ExternalReferenceCause);
        bool secondRange = States(causes, ArrayFormulaCause);
        int rows = ExpressionRefusedCauses.Count;
        string farColumn = table ? "D" : secondRange ? "B" : "A";

        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<worksheet xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="A1:{farColumn}{rows}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append("""<sheetFormatPr defaultRowHeight="15"/>""");

        xml.Append("<sheetData>");
        for (int row = 1; row <= rows; row++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}"><c r="A{row}"><v>{row}</v></c>""");

            // B1:B3 is the array-shaped formula's second range; D1:D4 is the table the structured
            // reference names, its header written inline so the package needs no sharedStrings part.
            if (secondRange && row <= 3)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<c r="B{row}"><v>{row}</v></c>""");
            }

            if (table && row == 1)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="D1" t="inlineStr"><is><t>{StructuredReferenceColumn}</t></is></c>""");
            }
            else if (table && row <= 4)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<c r="D{row}"><v>{row - 1}</v></c>""");
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        // One block per cause, each over the single cell whose row it sits on, so the report's
        // locations are what tell two refusals apart.
        foreach (CfRefusalCause cause in causes)
        {
            // Row and priority are the cause's position in the whole list, not its position in
            // this workbook's subset: the fixture is one table of twelve causes that happens to be
            // stored in two files, and a cause that changed rows when it moved file would make the
            // README's table describe neither.
            int priority = PriorityOf(cause);

            xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="A{priority}">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="expression" dxfId="0" priority="{priority}"><formula>{Escape(cause.Formula)}</formula></cfRule>""");
            xml.Append("</conditionalFormatting>");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{ExpressionRefusedColumn}">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="expression" dxfId="1" priority="{ExpressionRefusedEvaluablePriority}"><formula>{Escape(ExpressionRefusedEvaluableFormula)}</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{ExpressionRefusedColumn}">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="notContainsBlanks" dxfId="2" priority="{ExpressionRefusedControlPriority}"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        // CT_Worksheet puts tableParts after conditionalFormatting.
        if (table)
        {
            xml.Append("""<tableParts count="1"><tablePart r:id="rId1"/></tableParts>""");
        }

        xml.Append("</worksheet>");

        List<(string PartName, string Type)> types =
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

        List<(string Name, string Content)> parts = [];

        if (table)
        {
            types.Add(("/xl/tables/table1.xml", TableContentType));
            parts.Add(("xl/tables/table1.xml", StructuredReferenceTablePart()));
            parts.Add((
                "xl/worksheets/_rels/sheet1.xml.rels",
                TestPackage.Rels(Rel.Office("rId1", "table", "../tables/table1.xml"))));
        }

        if (externalLink)
        {
            types.Add(("/xl/externalLinks/externalLink1.xml", ExternalLinkContentType));
            workbookRels.Add(Rel.Office(ExternalLinkRelId, "externalLink", "externalLinks/externalLink1.xml"));
            parts.Add(("xl/externalLinks/externalLink1.xml", ExternalLinkPart()));
            parts.Add((
                "xl/externalLinks/_rels/externalLink1.xml.rels",
                TestPackage.Rels(new Rel(
                    "rId1",
                    RelationshipRegistry.OfficeDocumentPrefix + "externalLinkPath",
                    ExternalLinkTarget,
                    External: true))));
        }

        return TestPackage.Of(
        [
            ("[Content_Types].xml", TestPackage.ContentTypes([.. types])),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", ExpressionRefusedWorkbook(externalLink)),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels([.. workbookRels])),
            ("xl/worksheets/sheet1.xml", xml.ToString()),
            .. parts,
            ("xl/styles.xml", MinimalStyles(FacetDxfs)),
        ]);
    }

    /// <summary>Whether a workbook's cause list states one particular cause.</summary>
    /// <param name="causes">The causes the workbook states.</param>
    /// <param name="key">One of <see cref="ExpressionRefusedCauses"/>' keys.</param>
    /// <returns>Whether it is among them.</returns>
    private static bool States(IReadOnlyList<CfRefusalCause> causes, string key) =>
        causes.Any(cause => string.Equals(cause.Key, key, StringComparison.Ordinal));

    /// <summary>The row a cause sits on, which is also its <c>@priority</c>: its 1-based position.</summary>
    /// <param name="cause">One of <see cref="ExpressionRefusedCauses"/>.</param>
    /// <returns>The 1-based position.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The cause is not one of them.</exception>
    internal static int PriorityOf(CfRefusalCause cause)
    {
        int at = ExpressionRefusedCauses.ToList().IndexOf(cause);
        ArgumentOutOfRangeException.ThrowIfNegative(at, nameof(cause));
        return at + 1;
    }

    /// <summary>
    /// <see cref="ExpressionRefused"/>'s workbook part: the one sheet, and — for the workbook that
    /// states row 5 — the <c>externalReferences</c> entry that makes <c>[1]</c> a book rather than
    /// a typo.
    /// </summary>
    /// <param name="externalLink">Whether this workbook carries the <c>externalLink</c> part.</param>
    /// <returns>The part's text.</returns>
    /// <remarks>
    /// <c>CT_Workbook</c>'s sequence puts <c>externalReferences</c> after <c>sheets</c>, which a
    /// desktop Excel schema check enforces and Rendlio's own read does not — stated here for the
    /// reason <see cref="Styles"/> gives about <c>dxfs</c>.
    /// </remarks>
    private static string ExpressionRefusedWorkbook(bool externalLink)
    {
        string references = externalLink
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"""<externalReferences><externalReference r:id="{ExternalLinkRelId}"/></externalReferences>""")
            : string.Empty;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{ExpressionRefusedSheet}" sheetId="1" r:id="rId1"/></sheets>{references}</workbook>""");
    }

    /// <summary>The workbook <c>[1]</c> names — a relative path, never dereferenced by anything.</summary>
    internal const string ExternalLinkTarget = "Source.xlsx";

    /// <summary>
    /// The relationship id the <c>externalLink</c> part takes, and the one
    /// <c>externalReference/@r:id</c> states — the workbook's third, after the sheet and the styles.
    /// </summary>
    private const string ExternalLinkRelId = "rId3";

    private const string TableContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml";

    private const string ExternalLinkContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.externalLink+xml";

    /// <summary>
    /// The table <c>Table1[@Col]</c> resolves through: one column over <c>D1:D4</c>, its header the
    /// inline string <c>D1</c> holds.
    /// </summary>
    private static string StructuredReferenceTablePart() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><table xmlns="{Main}" id="1" name="{StructuredReferenceTable}" displayName="{StructuredReferenceTable}" ref="D1:D4" totalsRowShown="0"><autoFilter ref="D1:D4"/><tableColumns count="1"><tableColumn id="1" name="{StructuredReferenceColumn}"/></tableColumns><tableStyleInfo name="TableStyleMedium2" showFirstColumn="0" showLastColumn="0" showRowStripes="1" showColumnStripes="0"/></table>""");

    /// <summary>
    /// The external book <c>[1]</c> indexes, with one cached value so the reference is one a reader
    /// could satisfy from the package — which is what makes the refusal a decision rather than a
    /// missing cache.
    /// </summary>
    private static string ExternalLinkPart() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><externalLink xmlns="{Main}"><externalBook xmlns:r="{OfficeDocumentRelationships}" r:id="rId1"><sheetNames><sheetName val="Sheet1"/></sheetNames><sheetDataSet><sheetData sheetId="0"><row r="1"><cell r="A1"><v>1</v></cell></row></sheetData></sheetDataSet></externalBook></externalLink>""");

    /// <summary>
    /// A condition one character past FS-11 §3.2's 8,192: <c>$A1</c>, then
    /// <see cref="StructuralLengthTerms"/> additions of zero, then the comparison.
    /// </summary>
    /// <remarks>
    /// <c>+0</c> rather than a wider term so the formula breaches <em>only</em> the length cap: the
    /// nesting depth stays at zero and no function is called at all, which is what stops a reader
    /// having to decide which of the three §3.2 limits this row is about.
    /// </remarks>
    private static string LongFormula()
    {
        var formula = new StringBuilder("$A1");
        for (int term = 0; term < StructuralLengthTerms; term++)
        {
            formula.Append("+0");
        }

        return formula.Append(">0").ToString();
    }

    /// <summary>
    /// <see cref="StructuralNestingDepth"/> nested <c>IF</c>s — one past FS-11 §3.2's 64 — over a
    /// formula well inside the length cap, so this row too breaches exactly one limit.
    /// </summary>
    private static string NestedIfFormula()
    {
        var formula = new StringBuilder();
        for (int depth = 0; depth < StructuralNestingDepth; depth++)
        {
            formula.Append("IF($A1>0,");
        }

        formula.Append("TRUE");
        for (int depth = 0; depth < StructuralNestingDepth; depth++)
        {
            formula.Append(",FALSE)");
        }

        return formula.ToString();
    }

    /// <summary>
    /// <c>CHOOSE</c> with <see cref="StructuralArgumentCount"/> arguments — one past FS-11 §3.2's
    /// 255, counting the index the function takes first.
    /// </summary>
    private static string ManyArgumentFormula()
    {
        var formula = new StringBuilder("CHOOSE(1");
        for (int argument = 1; argument < StructuralArgumentCount; argument++)
        {
            formula.Append(",1");
        }

        return formula.Append(")>0").ToString();
    }

    /// <summary>
    /// XML element content for a formula this generator states unescaped, so the causes above read
    /// as FS-11 §3.3 spells them rather than as entities.
    /// </summary>
    /// <param name="text">The formula.</param>
    /// <returns>The escaped text.</returns>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);

    /// <summary>
    /// <see cref="PivotDetect"/> — a <c>@pivot="1"</c> block whose two rules are skipped, beside an
    /// ordinary block on the neighbouring column whose rule is not.
    /// </summary>
    /// <remarks>
    /// The pivot block's rules take priorities 1 and 2, ahead of the control at 3: a collector that
    /// kept them would put them first in the sorted list and first in every claim, so the control's
    /// claim is what shows the block was skipped rather than merely outranked.
    /// </remarks>
    private static byte[] BuildPivotDetect()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:B3"));
        xml.Append(
            """<sheetData><row r="1"><c r="A1"><v>1</v></c><c r="B1"><v>1</v></c></row><row r="2"><c r="A2"><v>2</v></c><c r="B2"><v>2</v></c></row><row r="3"><c r="A3"><v>3</v></c><c r="B3"><v>3</v></c></row></sheetData>""");

        xml.Append("""<conditionalFormatting pivot="1" sqref="A1:A3">""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="0" priority="1"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("""<cfRule type="containsBlanks" dxfId="2" priority="2"><formula>LEN(TRIM(A1))=0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("""<conditionalFormatting sqref="B1:B3">""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="1" priority="3"><formula>LEN(TRIM(B1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(PivotDetectSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>
    /// <see cref="CellIsOperators"/> — FS-04 §5.1's eight operators, once per operand class, plus
    /// the function operand the grammar refuses.
    /// </summary>
    /// <remarks>
    /// <para>One column per operand class and one rule per operator, none of them carrying
    /// <c>stopIfTrue</c>: every cell runs the whole block, so the list of priorities that matched
    /// it is the answer to all eight questions at once and an operator wired to its neighbour is a
    /// diff rather than eight near-misses. Priorities are blocked (1–8, 11–18, 21–28, 31–32) so a
    /// matched list names its own column.</para>
    /// <para><b>The string column carries <c>BANANA</c> beside <c>banana</c></b>, which is the
    /// case-fold evidence: §5.1 compares text "after Unicode simple case folding", so those two
    /// rows must match identically — and <c>B5</c> is an empty inline string, the smallest value
    /// the ordering operators have anything to say about.</para>
    /// <para><b>Column D is Gate G1's second criterion.</b> The <c>SUM(A1:A2)</c> operand sits at
    /// priority 31 with a dxf claiming <c>font.bold</c> and <c>fill</c>, ahead of an ordinary rule
    /// at 32 claiming <c>font.italic</c> and <c>font.color</c>. An implementation that evaluated
    /// the function would claim first and the second rule would get nothing; one that dropped the
    /// rule silently would produce this exact claim set and no warning. Both are visible.</para>
    /// </remarks>
    private static byte[] BuildCellIsOperators()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:D7"));
        xml.Append("<sheetData>");
        xml.Append(
            """<row r="1"><c r="A1"><v>1</v></c><c r="B1" t="inlineStr"><is><t>apple</t></is></c><c r="C1" t="b"><v>0</v></c><c r="D1"><v>1</v></c></row>""");
        xml.Append(
            """<row r="2"><c r="A2"><v>2</v></c><c r="B2" t="inlineStr"><is><t>banana</t></is></c><c r="C2" t="b"><v>1</v></c><c r="D2"><v>2</v></c></row>""");
        xml.Append(
            """<row r="3"><c r="A3"><v>3</v></c><c r="B3" t="inlineStr"><is><t>cherry</t></is></c><c r="D3"><v>3</v></c></row>""");
        xml.Append("""<row r="4"><c r="A4"><v>4</v></c><c r="B4" t="inlineStr"><is><t>BANANA</t></is></c></row>""");
        xml.Append(
            """<row r="5"><c r="A5"><v>5</v></c><c r="B5" t="inlineStr"><is><t xml:space="preserve"></t></is></c></row>""");
        xml.Append("""<row r="6"><c r="A6"><v>6</v></c></row>""");
        xml.Append("""<row r="7"><c r="A7"><v>7</v></c></row>""");
        xml.Append("</sheetData>");

        // Numbers: the pivot is 4, and `between`'s bounds are 3 and 5, so every operator splits
        // the column somewhere different and no two of the eight agree on all seven cells.
        xml.Append(OperatorBlock("A1:A7", 1, "4", "3", "5"));

        // Strings: `banana` and, for the pair, `apple`…`banana`. Ordinal after the fold puts
        // "" < apple < banana = BANANA < cherry.
        xml.Append(OperatorBlock("B1:B5", 11, "\"banana\"", "\"apple\"", "\"banana\""));

        // Booleans: TRUE, and FALSE…TRUE for the pair. §5.1 orders FALSE(0) < TRUE(1).
        xml.Append(OperatorBlock("C1:C2", 21, "TRUE", "FALSE", "TRUE"));

        xml.Append("""<conditionalFormatting sqref="D1:D3">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="cellIs" dxfId="0" priority="31" operator="greaterThan"><formula>{ExpressionOperand}</formula></cfRule>""");
        xml.Append(
            """<cfRule type="cellIs" dxfId="2" priority="32" operator="greaterThanOrEqual"><formula>1</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(CellIsOperatorsSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>
    /// The operand <see cref="CellIsOperators"/> uses for FS-04 §5.1's whole-rule refusal — a
    /// function, which the grammar does not admit and which W2501 quotes verbatim.
    /// </summary>
    private const string ExpressionOperand = "SUM(A1:A2)";

    /// <summary>FS-04 §5.1's eight operators, in the order the section lists them.</summary>
    /// <remarks>
    /// The XML spellings, not the enum names: <c>@operator</c> is <c>ST_ConditionalFormattingOperator</c>
    /// and a fixture that wrote a C# name would be testing the reader against itself.
    /// </remarks>
    private static IReadOnlyList<string> OperatorNames =>
    [
        "lessThan",
        "lessThanOrEqual",
        "equal",
        "notEqual",
        "greaterThanOrEqual",
        "greaterThan",
        "between",
        "notBetween",
    ];

    /// <summary>
    /// One block of eight <c>cellIs</c> rules over <paramref name="sqref"/>, priorities running up
    /// from <paramref name="firstPriority"/> in <see cref="OperatorNames"/> order.
    /// </summary>
    /// <remarks>
    /// The <c>@dxfId</c>s cycle through <see cref="FacetDxfs"/> so a block claims several facets
    /// without a sixth differential format; which one a cell ends up with is decided by §6 step 2's
    /// first-claim-wins over the matched list, which is what the assertions read.
    /// </remarks>
    private static string OperatorBlock(string sqref, int firstPriority, string operand, string low, string high)
    {
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{sqref}">""");

        for (int index = 0; index < OperatorNames.Count; index++)
        {
            string name = OperatorNames[index];
            string formulas = name is "between" or "notBetween"
                ? string.Create(CultureInfo.InvariantCulture, $"<formula>{low}</formula><formula>{high}</formula>")
                : string.Create(CultureInfo.InvariantCulture, $"<formula>{operand}</formula>");

            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="cellIs" dxfId="{index % FacetDxfs.Length}" priority="{firstPriority + index}" operator="{name}">{formulas}</cfRule>""");
        }

        xml.Append("</conditionalFormatting>");
        return xml.ToString();
    }

    /// <summary>
    /// <see cref="CellIsCellRef"/> — FS-04 §5.1's cell-reference operands: the Δ shift, the four
    /// <c>$</c> spellings, the wrap at both sheet bounds, and the two referenced-value rules.
    /// </summary>
    /// <remarks>
    /// <para>Every block is built so that the <em>wrong</em> reading is visible, not merely
    /// unasserted. The absolute-row block's second cell would resolve to an empty <c>E3</c> if the
    /// row shifted; the absolute-column block's second cell would resolve to <c>G2</c>, which holds
    /// a different number; the fully-absolute block's second row would resolve to an empty
    /// <c>J3</c>. All three therefore stop matching if the <c>$</c> markers are discarded — which
    /// is the state of the tree before this change, and the reason FS-01 §4.2 had to be
    /// amended.</para>
    /// <para><b>The column wrap is the section's arithmetic, in both directions.</b> <c>Q1</c>'s
    /// operand is the relative <c>XFD1</c> one column right, which §5.1 wraps to <c>A1</c>; without
    /// the wrap it addresses column 16 385, which no sheet holds, so the cell stops matching. The
    /// last two blocks go the other way: their <c>@sqref</c> states its two ranges backwards, so the
    /// evaluated cell sits at Δc <b>−1</b> and the relative <c>A1</c> operand addresses column 0 —
    /// which §5.1's "(mod result non-negative)" turns into XFD and C#'s own <c>%</c> would not.
    /// <c>V1</c> holds what XFD1 holds and must match; <c>X1</c> holds 0, which is what the
    /// uncorrected reading resolves to, and must not. The row wrap is the same pair of shapes at
    /// the other bound and is <see cref="CellIsRowWrapFile"/>'s, for the reason that file's own
    /// remarks give.</para>
    /// <para><b>The last two blocks are §5.1's two sentences about the referenced cell.</b>
    /// <c>R2</c>'s operand resolves to an empty <c>S2</c> — "Blank → Number 0" — and <c>R2</c>
    /// holds 0, so it matches while <c>R3</c> (holding 1 against the same 0) does not. <c>T2</c>'s
    /// resolves to a <c>#DIV/0!</c> — "Error → rule does not match C" — while <c>T3</c>, one row
    /// down, resolves to an ordinary 1 and matches. One rule, two cells, opposite answers.</para>
    /// </remarks>
    private static byte[] BuildCellIsCellRef()
    {
        var xml = new StringBuilder();

        // Four rows by the whole width, because the column-wrap operand's target is XFD.
        xml.Append(SheetOpen("A1:XFD4"));
        xml.Append("<sheetData>");
        xml.Append(
            """<row r="1"><c r="A1"><v>444</v></c><c r="P1"><v>333</v></c><c r="Q1"><v>444</v></c><c r="V1"><v>333</v></c><c r="W1"><v>444</v></c><c r="X1"><v>0</v></c><c r="Y1"><v>444</v></c><c r="XFD1"><v>333</v></c></row>""");
        xml.Append(
            """<row r="2"><c r="B2"><v>10</v></c><c r="C2"><v>10</v></c><c r="D2"><v>5</v></c><c r="E2"><v>5</v></c><c r="F2"><v>1</v></c><c r="G2"><v>2</v></c><c r="H2"><v>1</v></c><c r="I2"><v>1</v></c><c r="J2"><v>4</v></c><c r="K2"><v>4</v></c><c r="L2"><v>4</v></c><c r="R2"><v>0</v></c><c r="T2"><v>1</v></c><c r="U2" t="e"><v>#DIV/0!</v></c></row>""");
        xml.Append(
            """<row r="3"><c r="B3"><v>20</v></c><c r="C3"><v>99</v></c><c r="D3"><v>5</v></c><c r="K3"><v>4</v></c><c r="L3"><v>4</v></c><c r="R3"><v>1</v></c><c r="T3"><v>1</v></c><c r="U3"><v>1</v></c></row>""");
        xml.Append(
            """<row r="4"><c r="B4"><v>30</v></c><c r="C4"><v>30</v></c><c r="D4"><v>6</v></c></row>""");
        xml.Append("</sheetData>");
        xml.Append(EqualRules(CellRefRules));
        xml.Append("</worksheet>");
        return Package(CellIsCellRefSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>
    /// <see cref="CellIsCellRef"/>'s nine blocks: the sqref, the priority, and the operand as
    /// written — the four <c>$</c> spellings, the column wrap in both directions, and the blank and
    /// error references.
    /// </summary>
    /// <remarks>
    /// <para>The first range of each sqref is the rule's anchor (§5.1), so each block's first cell
    /// resolves at Δ 0 and its later cells are the shift.</para>
    /// <para><b>The last two sqrefs are written backwards on purpose.</b> §5.1 anchors on "the
    /// top-left cell of the <em>FIRST</em> range in sqref" and §1 makes <c>@sqref</c> a list nothing
    /// sorts, so a first range to the right of a later one gives the evaluated cell a <b>negative</b>
    /// Δ — the only way a workbook reaches the non-negative half of §5.1's mod, and the branch that
    /// distinguishes its wrap from C#'s <c>%</c>. <c>W1 V1</c> anchors at W1 and evaluates V1 at
    /// Δc −1, which sends the relative <c>A1</c> operand to XFD1; <c>Y1 X1</c> is the control that
    /// matches only if the correction is missing.</para>
    /// </remarks>
    private static readonly (string Sqref, int Priority, string Operand)[] CellRefRules =
    [
        ("B2:B4", 1, "C2"),
        ("D2:D4", 2, "E$2"),
        ("H2:I2", 3, "$F2"),
        ("K2:L3", 4, "$J$2"),
        ("P1:Q1", 5, "XFD1"),
        ("R2:R3", 6, "S2"),
        ("T2:T3", 7, "U2"),
        ("W1 V1", 8, "A1"),
        ("Y1 X1", 9, "A1"),
    ];

    /// <summary>
    /// The second workbook of <see cref="CellIsCellRef"/>: FS-04 §5.1's row wrap, at the sheet's
    /// last row.
    /// </summary>
    /// <remarks>
    /// <b>Its own file, and the reason is a product limit rather than taste.</b> FS-12 §5 caps a
    /// used range at 50 000 000 cells and the reader measures the bounding box of the cells a sheet
    /// actually states. A workbook demonstrating the column wrap holds a cell at XFD, one
    /// demonstrating the row wrap holds a cell at row 1 048 576, and one holding both spans the
    /// whole grid — 17 179 869 184 cells, three orders of magnitude over the cap, so the engine
    /// refuses the file before FS-04 sees it. Each wrap is cheap on its own (4 × 16 384 here's
    /// sibling, 1 048 576 × 6 here) and neither can be given up: §5.1 states both bounds.
    /// </remarks>
    internal const string CellIsRowWrapFile = "row-wrap.xlsx";

    /// <summary>The sheet name <see cref="CellIsRowWrapFile"/> declares.</summary>
    internal const string CellIsRowWrapSheet = "RowWrap";

    /// <summary>
    /// <see cref="CellIsRowWrapFile"/> — §5.1's row wrap at the sheet's last row, in both
    /// directions.
    /// </summary>
    /// <remarks>
    /// <para><b>Downward, past the last row.</b> Block <c>B1:B2</c> is anchored at B1 and its
    /// operand is the relative <c>A1048576</c>. B1 resolves at Δ 0 to A1048576 (111); B2 is one row
    /// further, which §5.1 wraps to A1 (222). Both cells hold what their operand resolves to, so
    /// both match — and without the wrap B2's operand addresses row 1 048 577, which no sheet
    /// holds. Block <c>C1:C2</c> is the negative control for that reading: same operand, and C2
    /// holds <b>0</b>, which is what an unwrapped, unaddressable operand would resolve to under
    /// §5.1's "Blank → Number 0". So C2 matching is the signature of a missing wrap.</para>
    /// <para><b>Upward, past the first row — the non-negative half of the mod.</b> Blocks
    /// <c>D3 D2</c> and <c>F3 F2</c> state their two ranges <em>backwards</em>: §5.1 anchors on the
    /// FIRST range's top-left and §1 makes <c>@sqref</c> a list nothing sorts, so the second range's
    /// cell is evaluated at Δr <b>−1</b>. The relative <c>E1</c> operand then addresses row 0, which
    /// §5.1's "(mod result non-negative)" turns into row 1 048 576 (777) — while C#'s own <c>%</c>
    /// would leave it at 0, an address no sheet holds. D2 holds 777 and must match; F2 holds
    /// <b>0</b> and must not, because 0 is what the uncorrected reading would resolve to. This is
    /// the only shape in which a workbook reaches that branch, and until this fixture carried it
    /// the branch had unit coverage only.</para>
    /// </remarks>
    private static byte[] BuildCellIsRowWrap()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:F1048576"));
        xml.Append("<sheetData>");
        xml.Append(
            """<row r="1"><c r="A1"><v>222</v></c><c r="B1"><v>111</v></c><c r="C1"><v>111</v></c><c r="E1"><v>555</v></c></row>""");
        xml.Append(
            """<row r="2"><c r="B2"><v>222</v></c><c r="C2"><v>0</v></c><c r="D2"><v>777</v></c><c r="F2"><v>0</v></c></row>""");
        xml.Append("""<row r="3"><c r="D3"><v>555</v></c><c r="F3"><v>555</v></c></row>""");
        xml.Append(
            """<row r="1048576"><c r="A1048576"><v>111</v></c><c r="E1048576"><v>777</v></c></row>""");
        xml.Append("</sheetData>");
        xml.Append(EqualRules(
        [
            ("B1:B2", 1, "A1048576"),
            ("C1:C2", 2, "A1048576"),
            ("D3 D2", 3, "E1"),
            ("F3 F2", 4, "E1"),
        ]));
        xml.Append("</worksheet>");
        return Package(CellIsRowWrapSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>
    /// One single-rule <c>conditionalFormatting</c> block per entry, each an <c>equal</c>
    /// <c>cellIs</c> over the stated operand.
    /// </summary>
    private static string EqualRules((string Sqref, int Priority, string Operand)[] rules)
    {
        var xml = new StringBuilder();
        foreach ((string sqref, int priority, string operand) in rules)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{sqref}">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="cellIs" dxfId="{(priority - 1) % FacetDxfs.Length}" priority="{priority}" operator="equal"><formula>{operand}</formula></cfRule>""");
            xml.Append("</conditionalFormatting>");
        }

        return xml.ToString();
    }

    /// <summary>
    /// <see cref="CellIsMixedTypes"/> — FS-04 §5.1's mixed-class row and its blank coercions, as
    /// one matrix.
    /// </summary>
    /// <remarks>
    /// <para>One column holding every value class the section distinguishes, and one block of
    /// fourteen rules over it: four operators against a Number operand, four against a Text
    /// operand, four against a Boolean operand, and the pair <c>between</c>/<c>notBetween</c> over
    /// two Numbers. None carries <c>stopIfTrue</c>, so a cell's matched priorities are its whole
    /// row of the matrix.</para>
    /// <para><b>A1 is deliberately absent.</b> It is the only cell whose class depends on the
    /// operand it is being compared with — §5.1's "Blank cell: coerces to Number 0 when b is
    /// Number; to "" when b is Text; to FALSE when b is Boolean" — so it matches the
    /// <c>lessThan</c> of all three operand classes, which no other cell here does.</para>
    /// <para><b>A8 is an error and must match nothing at all</b>, including the two
    /// <c>notEqual</c>s and the <c>notBetween</c> — "Error in cell: never matches (all operators
    /// false)" is the one rule that overrides a negation.</para>
    /// </remarks>
    private static byte[] BuildCellIsMixedTypes()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:A8"));
        xml.Append("<sheetData>");

        // A1 absent: FS-01 §4.1 makes a cell that is not there Blank.
        xml.Append("""<row r="2"><c r="A2"><v>1</v></c></row>""");
        xml.Append("""<row r="3"><c r="A3"><v>0</v></c></row>""");
        xml.Append("""<row r="4"><c r="A4" t="inlineStr"><is><t>1</t></is></c></row>""");
        xml.Append(
            """<row r="5"><c r="A5" t="inlineStr"><is><t xml:space="preserve"></t></is></c></row>""");
        xml.Append("""<row r="6"><c r="A6" t="b"><v>1</v></c></row>""");
        xml.Append("""<row r="7"><c r="A7" t="b"><v>0</v></c></row>""");
        xml.Append("""<row r="8"><c r="A8" t="e"><v>#DIV/0!</v></c></row>""");
        xml.Append("</sheetData>");

        xml.Append("""<conditionalFormatting sqref="A1:A8">""");

        // The same four operators against one operand of each class, at 1/11/21 — so a matched
        // priority's tens digit says which class the comparison was made in.
        foreach ((int first, string operand) in MixedOperands)
        {
            for (int index = 0; index < MixedOperators.Count; index++)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<cfRule type="cellIs" dxfId="{index % FacetDxfs.Length}" priority="{first + index}" operator="{MixedOperators[index]}"><formula>{operand}</formula></cfRule>""");
            }
        }

        // …and the pair, over two Numbers, so §5.1's between→false / notBetween→true cells of the
        // mixed row are reachable from a Text or Boolean cell.
        xml.Append(
            """<cfRule type="cellIs" dxfId="3" priority="31" operator="between"><formula>0</formula><formula>2</formula></cfRule>""");
        xml.Append(
            """<cfRule type="cellIs" dxfId="4" priority="32" operator="notBetween"><formula>0</formula><formula>2</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(CellIsMixedTypesSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>The four single-operand operators <see cref="CellIsMixedTypes"/> repeats per class.</summary>
    private static IReadOnlyList<string> MixedOperators => ["equal", "notEqual", "lessThan", "greaterThan"];

    /// <summary>
    /// <see cref="CellIsMixedTypes"/>' three operand classes and the first priority of each — the
    /// Number 1, the Text "1" and the Boolean TRUE, chosen so that every pair of them is a mixed
    /// comparison that a matcher comparing by *display* would call equal.
    /// </summary>
    private static readonly (int FirstPriority, string Operand)[] MixedOperands =
    [
        (1, "1"),
        (11, "\"1\""),
        (21, "TRUE"),
    ];

    /// <summary>
    /// The reference date <see cref="TimePeriod"/> is built around — FS-04 §5.7's <b>R</b>, pinned
    /// so the fixture's ten windows are fixed geometry rather than a moving target.
    /// </summary>
    /// <remarks>
    /// <para><b>Wednesday 17 January 2024.</b> Three properties earn the choice. A midweek day makes
    /// <c>weekStart(R)</c> a real subtraction — <c>dow = 3</c>, so the Sunday-start week begins on
    /// the 14th and a matcher that took Monday as the week start, or that anchored the week at the
    /// cell's own weekday, moves the boundary. January makes <c>lastMonth</c> December
    /// <em>2023</em>, so the month rows roll over a year end. And the neighbouring month is
    /// February of a leap year, which puts a real 29 February in <c>nextMonth</c>.</para>
    /// <para><b>It is not in the file.</b> §5.7 resolves R from the run's options, so the workbook
    /// carries only the serials; the tests that read this fixture pass the date in, and the
    /// fixture's README states it. That is deliberate — a fixture whose expected output depended on
    /// an unpinned R would flap between two runs on different days.</para>
    /// </remarks>
    internal static DateOnly TimePeriodReference { get; } = new(2024, 1, 17);

    /// <summary>
    /// The ten <c>@timePeriod</c> values of FS-04 §5.7's table, in the order the section lists them
    /// — which is also the order the fixture's rules take, so priority <c>n</c> is row <c>n</c> of
    /// that table.
    /// </summary>
    internal static IReadOnlyList<string> TimePeriodWindows =>
        ["today", "yesterday", "tomorrow", "last7Days", "thisWeek", "lastWeek", "nextWeek", "thisMonth", "lastMonth", "nextMonth"];

    /// <summary>
    /// The dates column A carries, one per row from row 1 — chosen so that every window in
    /// <see cref="TimePeriodWindows"/> has a cell just inside each end of it and a cell just
    /// outside.
    /// </summary>
    /// <remarks>
    /// Written as calendar dates and converted by FS-01 §4.4's own mapping rather than as serial
    /// literals, so the fixture states what it means and a reader never has to trust a hand-computed
    /// epoch. Row 11 carries a time of day as well: §5.7's <c>d = floor(serial)</c> is the only
    /// reason it lands on the same day as row 10.
    /// </remarks>
    private static readonly DateTime[] TimePeriodDates =
    [
        new(2023, 12, 1),               // 1  — lastMonth, well inside
        new(2023, 12, 31),              // 2  — lastMonth's last day
        new(2024, 1, 6),                // 3  — thisMonth only; the day before lastWeek opens
        new(2024, 1, 7),                // 4  — lastWeek's first day (a Sunday)
        new(2024, 1, 10),               // 5  — inside lastWeek, before last7Days opens
        new(2024, 1, 11),               // 6  — last7Days' first day (R − 6)
        new(2024, 1, 13),               // 7  — lastWeek's last day (a Saturday)
        new(2024, 1, 14),               // 8  — thisWeek's first day (a Sunday)
        new(2024, 1, 16),               // 9  — yesterday
        new(2024, 1, 17),               // 10 — R itself: today
        new(2024, 1, 17, 13, 45, 0),    // 11 — R with a time of day; floor(serial) is still today
        new(2024, 1, 18),               // 12 — tomorrow, and outside last7Days, which ends at R
        new(2024, 1, 20),               // 13 — thisWeek's last day (a Saturday)
        new(2024, 1, 21),               // 14 — nextWeek's first day (a Sunday)
        new(2024, 1, 27),               // 15 — nextWeek's last day (a Saturday)
        new(2024, 1, 28),               // 16 — thisMonth only; the day after nextWeek closes
        new(2024, 1, 31),               // 17 — thisMonth's last day
        new(2024, 2, 1),                // 18 — nextMonth's first day
        new(2024, 2, 29),               // 19 — a real leap day, inside nextMonth
        new(2024, 3, 1),                // 20 — past nextMonth: no window at all
    ];

    /// <summary>The first row of <see cref="TimePeriod"/>'s "no window can hold this" block.</summary>
    internal const int FirstUnwindowedRow = 21;

    /// <summary>The row of <see cref="TimePeriod"/> that carries no cell at all.</summary>
    internal const int TimePeriodBlankRow = 27;

    /// <summary>
    /// The derived formula every one of the ten rules states — the same text on all ten.
    /// </summary>
    /// <remarks>
    /// FS-04 §5: "For types other than <c>cellIs</c> and <c>expression</c>, any <c>formula</c>
    /// children … are IGNORED; semantics come from attributes only." One identical formula across
    /// all ten rules is what makes that falsifiable here: a matcher that read it would give the same
    /// answer for every rule, and the fixture's expectation is ten different answers. It is
    /// hand-authored to occupy the slot ECMA-376 admits, and is <b>not</b> a transcription of what
    /// any producer writes — nothing in this tree asserts that it is.
    /// </remarks>
    private const string TimePeriodFormula = "FLOOR(A1,1)=TODAY()";

    /// <summary>
    /// <see cref="TimePeriod"/> — FS-04 §5.7's ten windows over one column, plus the values §5.7's
    /// table can hold no answer for.
    /// </summary>
    /// <remarks>
    /// <para>Ten rules over <c>A1:A27</c>, at priorities 1–10 in §5.7's own table order and none of
    /// them carrying <c>stopIfTrue</c>. Every cell therefore runs the whole list, and the set of
    /// priorities that matched a row is the answer to all ten questions at once — the same shape,
    /// and the same reason, as <see cref="BuildBlanksErrors"/>.</para>
    /// <para>Rows 21–27 are the tail §5.7 does not reach: serial 0 and serial 60 are FS-01 §4.4's
    /// two non-Gregorian dates, −5 is its <c>InvalidDate</c>, and a text, a boolean, an error and an
    /// absent cell are the value classes §5.7's "when it is numeric" excludes. FS-04 Open 21 is the
    /// row that records what the first three answer and why.</para>
    /// </remarks>
    private static byte[] BuildTimePeriod()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:A27"));
        xml.Append("<sheetData>");

        for (int index = 0; index < TimePeriodDates.Length; index++)
        {
            DateTime date = TimePeriodDates[index];
            double serial = DateSerial.SerialFrom(date, DateSystem.Date1900)
                ?? throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{date:O} precedes the 1900 epoch and has no serial."));

            xml.Append(NumberRow(index + 1, serial));
        }

        // FS-01 §4.4's two anomalies and its InvalidDate, as raw serials — they have no calendar
        // date to be written as, which is the point of them.
        xml.Append(NumberRow(FirstUnwindowedRow, 0));
        xml.Append(NumberRow(FirstUnwindowedRow + 1, 60));
        xml.Append(NumberRow(FirstUnwindowedRow + 2, -5));

        // The non-numeric classes. The text is spelt as a date on purpose: §5.7 matches numbers, and
        // a cell a human reads as 17 January 2024 is still not one.
        xml.Append("""<row r="24"><c r="A24" t="inlineStr"><is><t>2024-01-17</t></is></c></row>""");
        xml.Append("""<row r="25"><c r="A25" t="b"><v>1</v></c></row>""");
        xml.Append("""<row r="26"><c r="A26" t="e"><v>#N/A</v></c></row>""");

        // Row 27 carries no cell: FS-01 §4.1 makes an absent cell Blank, and the rules' sqref
        // reaches it.
        xml.Append("</sheetData>");

        xml.Append("""<conditionalFormatting sqref="A1:A27">""");
        for (int index = 0; index < TimePeriodWindows.Count; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<cfRule type="timePeriod" dxfId="{index % FacetDxfs.Length}" priority="{index + 1}" timePeriod="{TimePeriodWindows[index]}"><formula>{TimePeriodFormula}</formula></cfRule>""");
        }

        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(TimePeriodSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>
    /// <see cref="Top10Variants"/> — FS-04 §5.5's two <c>k</c> branches over one column, with a
    /// second column that only a range union reaches.
    /// </summary>
    /// <remarks>
    /// <para><b>Column A is the subject and holds seven numbers</b> — <c>10 9 8 8 7 1 1</c> — chosen
    /// so that every quantity §5.5 names is separable. The pair of <c>8</c>s sits at the threshold a
    /// <c>@rank</c> of 3 selects, so "ties beyond <c>k</c> are INCLUDED" is four matching cells for
    /// <c>k = 3</c> rather than three; the pair of <c>1</c>s does the same for <c>@bottom</c> at
    /// <c>@rank</c> 1. Seven is also the <c>n</c> FS-04 Open 5's probe used, which is what lets the
    /// percent branch's <c>max(1, ·)</c> be read off this fixture in the same shape the probe
    /// measured it.</para>
    /// <para><b>Four rules exist only to separate readings of <c>k</c> that agree elsewhere.</b>
    /// <c>@rank="80" @percent="1"</c> is <c>floor(5.6) = 5</c>, where ceiling and round-to-nearest
    /// both give 6 and a different threshold — so the FS's <c>floor</c> is falsifiable rather than
    /// merely stated. <c>@rank="10" @percent="1"</c> is <c>floor(0.7) = 0</c> raised to 1: a plain
    /// floor would make it match nothing, and it matches exactly the maximum. Beside it,
    /// <c>@rank="0"</c> on each branch is Open 5's second correction — the plain one matches
    /// <b>every</b> numeric cell and the percent one matches <b>one</b>, which is the pair a
    /// substituted default would have made identical.</para>
    /// <para><b><c>B1</c> is outside every rule and holds 1000.</b> A domain read as "the sheet"
    /// rather than as the rule's own range union puts 1000 at the top of every descending sort, and
    /// the rank-1 percent rule stops matching <c>A1</c> — so the control fails the fixture in the
    /// direction an optimisation would drift. Column C, which only the union rule at priority 9 and
    /// the C-only rule at priority 10 reach, is the same question asked the other way: its
    /// <c>9.5</c> and <c>8.5</c> interleave with column A's values, so the union's threshold is one
    /// neither column produces on its own.</para>
    /// <para><b>Rows 8–11 are the classes §5.5 excludes.</b> The text is <c>12</c> — larger than
    /// every number in the column, so a matcher that coerced it would put it above every threshold
    /// — and the boolean is <c>TRUE</c>, which coerces to the <c>1</c> that ties at the bottom. Row
    /// 11 carries no cell at all, which FS-01 §4.1 makes Blank. The rule at priority 6 matches every
    /// numeric cell in scope, so those four are the only cells it can leave out.</para>
    /// <para><b>The rule at priority 11 states no <c>@rank</c></b>, which is FS-04 OPEN-26's own
    /// shape: §5.5 defines <c>k</c> as that attribute and states no rule for its absence. Excel
    /// writes no such rule, and the ten rules above it are what make its silence read as "not
    /// applied" rather than as CF having stopped working on the sheet.</para>
    /// </remarks>
    private static byte[] BuildTop10Variants()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:C10"));
        xml.Append("<sheetData>");
        xml.Append("""<row r="1"><c r="A1"><v>10</v></c><c r="B1"><v>1000</v></c><c r="C1"><v>9.5</v></c></row>""");
        xml.Append("""<row r="2"><c r="A2"><v>9</v></c><c r="C2"><v>8.5</v></c></row>""");
        xml.Append("""<row r="3"><c r="A3"><v>8</v></c><c r="C3"><v>0.5</v></c></row>""");
        xml.Append("""<row r="4"><c r="A4"><v>8</v></c><c r="C4"><v>0.5</v></c></row>""");
        xml.Append("""<row r="5"><c r="A5"><v>7</v></c></row>""");
        xml.Append("""<row r="6"><c r="A6"><v>1</v></c></row>""");
        xml.Append("""<row r="7"><c r="A7"><v>1</v></c></row>""");
        xml.Append("""<row r="8"><c r="A8" t="inlineStr"><is><t>12</t></is></c></row>""");
        xml.Append("""<row r="9"><c r="A9" t="b"><v>1</v></c></row>""");
        xml.Append("""<row r="10"><c r="A10" t="e"><v>#N/A</v></c></row>""");

        // Row 11 carries no cell: FS-01 §4.1 makes an absent cell Blank, and every rule's sqref
        // reaches it.
        xml.Append("</sheetData>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{Top10ColumnSqref}">""");
        xml.Append("""<cfRule type="top10" dxfId="0" priority="1" rank="3"/>""");
        xml.Append("""<cfRule type="top10" dxfId="0" priority="2" rank="1" bottom="1"/>""");
        xml.Append("""<cfRule type="top10" dxfId="0" priority="3" rank="80" percent="1"/>""");
        xml.Append("""<cfRule type="top10" dxfId="0" priority="4" rank="10" percent="1"/>""");
        xml.Append("""<cfRule type="top10" dxfId="0" priority="5" rank="100"/>""");
        xml.Append("""<cfRule type="top10" dxfId="0" priority="6" rank="0"/>""");
        xml.Append("""<cfRule type="top10" dxfId="0" priority="7" rank="0" percent="1"/>""");
        xml.Append("""<cfRule type="top10" dxfId="0" priority="8" rank="80" percent="1" bottom="1"/>""");
        xml.Append("""<cfRule type="top10" dxfId="0" priority="11"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{Top10UnionSqref}">""");
        xml.Append("""<cfRule type="top10" dxfId="2" priority="9" rank="3"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{Top10SecondColumnSqref}">""");
        xml.Append("""<cfRule type="top10" dxfId="2" priority="10" rank="2"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(Top10VariantsSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>The range <see cref="Top10Variants"/>'s nine single-column rules state.</summary>
    /// <remarks>
    /// It reaches <c>A11</c>, which carries no cell — §5.5's Blank is only in scope if the
    /// <c>@sqref</c> extends past the last row the sheet writes.
    /// </remarks>
    internal const string Top10ColumnSqref = "A1:A11";

    /// <summary>The two ranges <see cref="Top10Variants"/>'s union rule states.</summary>
    internal const string Top10UnionSqref = "A1:A11 C1:C4";

    /// <summary>The one range <see cref="Top10Variants"/>'s second-column rule states.</summary>
    internal const string Top10SecondColumnSqref = "C1:C4";

    /// <summary>
    /// <see cref="AboveAverage"/> — FS-04 §5.6's four attribute variants and its <c>@stdDev</c>
    /// 1–3 on both sides, over a column whose mean is exact.
    /// </summary>
    /// <remarks>
    /// <para><b>The column is the mean followed by symmetric pairs, and that is load-bearing.</b>
    /// <c>A1</c> is 10 and rows 2–17 are the pairs <c>9/11</c> four times, <c>7/13</c> twice, then
    /// <c>5/15</c> and <c>1/19</c> — seventeen values summing to 170, so <c>m = 10</c>, and
    /// <c>Σ(v−m)² = 256</c> over <c>n = 17</c>, so the standard deviation is 3.88.
    /// §4 computes the mean by a Welford pass in model order, and a pass that returns to the mean
    /// after every pair lands on <c>10.0</c> <em>exactly</em> — the ascending spelling of the same
    /// multiset gives <c>10.000000000000002</c>. That matters because <c>A1</c> holds the mean
    /// itself, and <c>@equalAverage</c> is the difference between <c>v &gt; m</c> and
    /// <c>v ≥ m</c> <em>at that cell and nowhere else</em>: a mean a fraction above 10 would make
    /// both readings exclude it and leave the attribute untestable.</para>
    /// <para><b>The <c>@stdDev</c> rules nest, on both sides</b>, and stop a row before the error of
    /// column A, which would take them out. The thresholds are 13.9, 17.8 and 21.6 above and 6.1, 2.2 and
    /// −1.6 below, so
    /// <c>@stdDev="1"</c> matches two cells, <c>"2"</c> matches one of those two, and <c>"3"</c>
    /// matches none — three different answers from three rules that differ in one digit. The
    /// eleventh rule is <c>@stdDev="1"</c> with <c>@equalAverage="1"</c> beside it, which §5.6 says
    /// is ignored when a standard deviation is present: it must match the same two cells, and an
    /// implementation that let the attribute through would answer with a fourth set.</para>
    /// <para><b>Columns C and D are the two smallest domains.</b> <c>C1:C3</c> holds one number: it is
    /// the mean and the deviation is zero, so it is on both bounds and every rule that takes a bound in
    /// matches it. <c>D1:D2</c> holds no number at all, so the mean is undefined and every variant is
    /// vacuous.</para>
    /// <para><b>Columns E and F are the ones Excel was asked about</b> (sheet <c>Average</c> of
    /// <c>tools/oracle-probe/fs04-cf-paint-author.py</c>). 19 and 61 are more than one deviation from the
    /// mean when the sum is divided by <c>n</c> and not when it is divided by <c>n − 1</c>; and the
    /// <c>#N/A</c> of column F leaves its rule without a match.</para>
    /// <para><b>Rows 18–21 and <c>B1</c> are the controls.</b> The text is <c>100</c>, which would
    /// move the mean from 10 to 15 if a matcher coerced it, and <c>B1</c>'s 1000 — outside every
    /// rule — would move it to 65: both change every one of the fourteen answers rather than an
    /// edge. The boolean and the error are the remaining classes §5.6 excludes, and row 21 carries
    /// no cell.</para>
    /// </remarks>
    private static byte[] BuildAboveAverage()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:F20"));
        xml.Append("<sheetData>");

        // A1 is the mean; the other columns open beside it, so the first rows are written by hand.
        xml.Append(
            """<row r="1"><c r="A1"><v>10</v></c><c r="B1"><v>1000</v></c><c r="C1"><v>42</v></c><c r="D1" t="inlineStr"><is><t>y</t></is></c><c r="E1"><v>10</v></c><c r="F1"><v>10</v></c></row>""");
        xml.Append(
            """<row r="2"><c r="A2"><v>9</v></c><c r="C2" t="inlineStr"><is><t>x</t></is></c><c r="D2" t="e"><v>#N/A</v></c><c r="E2"><v>19</v></c><c r="F2"><v>19</v></c></row>""");

        // Rows 3–17: columns E and F end at rows 7 and 8.
        for (int index = 2; index < AboveAverageColumn.Length; index++)
        {
            int row = index + 1;
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}"><c r="A{row}"><v>{AboveAverageColumn[index]}</v></c>""");
            if (index < AboveAverageMeasured.Length)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<c r="E{row}"><v>{AboveAverageMeasured[index]}</v></c><c r="F{row}"><v>{AboveAverageMeasured[index]}</v></c>""");
            }
            else if (index == AboveAverageMeasured.Length)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<c r="F{row}" t="e"><v>#N/A</v></c>""");
            }

            xml.Append("</row>");
        }

        xml.Append("""<row r="18"><c r="A18" t="inlineStr"><is><t>100</t></is></c></row>""");
        xml.Append("""<row r="19"><c r="A19" t="b"><v>1</v></c></row>""");
        xml.Append("""<row r="20"><c r="A20" t="e"><v>#DIV/0!</v></c></row>""");

        // Row 21 carries no cell: FS-01 §4.1 makes an absent cell Blank, and the column's rules
        // reach it.
        xml.Append("</sheetData>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{AboveAverageColumnSqref}">""");

        // The four attribute variants. The first states neither attribute, so §1's defaults —
        // @aboveAverage 1, @equalAverage 0 — are what it is read under.
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="1"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="2" equalAverage="1"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="3" aboveAverage="0"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="4" aboveAverage="0" equalAverage="1"/>""");

        xml.Append("</conditionalFormatting>");
        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{AboveAverageDeviationSqref}">""");

        // @stdDev 1–3 above the mean, then the same three below it.
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="5" stdDev="1"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="6" stdDev="2"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="7" stdDev="3"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="8" aboveAverage="0" stdDev="1"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="9" aboveAverage="0" stdDev="2"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="10" aboveAverage="0" stdDev="3"/>""");

        // §5.6: "@equalAverage is ignored" when a standard deviation is present — the same answer
        // as priority 5, from a rule that states the attribute priority 5 leaves out.
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="11" stdDev="1" equalAverage="1"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{AboveAverageSingleSqref}">""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="2" priority="12" stdDev="1"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="2" priority="13" equalAverage="1"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{AboveAverageEmptySqref}">""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="2" priority="14" equalAverage="1"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{AboveAverageMeasuredSqref}">""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="15" stdDev="1"/>""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="1" priority="16" aboveAverage="0" stdDev="1"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{AboveAverageErrorSqref}">""");
        xml.Append("""<cfRule type="aboveAverage" dxfId="0" priority="17" stdDev="1"/>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(AboveAverageSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>
    /// <see cref="AboveAverage"/>'s seventeen numbers, in the order the sheet writes them down
    /// column A: the mean, then the symmetric pairs.
    /// </summary>
    /// <remarks>
    /// The order is the fixture's subject and not a presentation choice — see
    /// <see cref="BuildAboveAverage"/>. Stated as one array so the sum, the count and the pairing
    /// are readable in one place; a value changed here changes <c>m</c> and every expectation that
    /// depends on it.
    /// </remarks>
    private static readonly double[] AboveAverageColumn =
        [10, 9, 11, 9, 11, 9, 11, 9, 11, 7, 13, 7, 13, 5, 15, 1, 19];

    /// <summary>Columns E and F of <see cref="AboveAverage"/>, as Excel was asked about them.</summary>
    private static readonly double[] AboveAverageMeasured = [10, 19, 30, 40, 50, 61, 70];

    /// <summary>The range <see cref="AboveAverage"/>'s four rules without a <c>@stdDev</c> state.</summary>
    internal const string AboveAverageColumnSqref = "A1:A21";

    /// <summary>The range of the seven with one: the same numbers, and not the error in row 20.</summary>
    internal const string AboveAverageDeviationSqref = "A1:A19";

    /// <summary>The seven values Excel was asked about.</summary>
    internal const string AboveAverageMeasuredSqref = "E1:E7";

    /// <summary>The same with an error behind them.</summary>
    internal const string AboveAverageErrorSqref = "F1:F8";

    /// <summary>The range holding one number, where the standard deviation is zero.</summary>
    internal const string AboveAverageSingleSqref = "C1:C3";

    /// <summary>The range holding no number at all, where §4's mean is undefined too.</summary>
    internal const string AboveAverageEmptySqref = "D1:D2";

    /// <summary>The <c>c0</c> of every scale in <see cref="ColorScale"/> — sRGB(255, 0, 0).</summary>
    /// <remarks>
    /// Pure single-channel primaries, so each of FS-04 §5.8's three per-channel interpolations is
    /// legible on its own in an expected value: a red→blue lerp moves R and B and holds G at zero,
    /// and a channel wired to its neighbour is a wrong number rather than a plausible one.
    /// </remarks>
    private const string ScaleLowArgb = "FFFF0000";

    /// <summary>The mid colour of every 3-colour scale in <see cref="ColorScale"/> — sRGB(0, 255, 0).</summary>
    private const string ScaleMidArgb = "FF00FF00";

    /// <summary>The <c>c(m−1)</c> of every scale in <see cref="ColorScale"/> — sRGB(0, 0, 255).</summary>
    private const string ScaleHighArgb = "FF0000FF";

    /// <summary>Column E's <c>c0</c> — sRGB(0, 0, 0).</summary>
    private const string RoundingLowArgb = "FF000000";

    /// <summary>
    /// Column E's <c>c1</c> — sRGB(253, 249, 255), the midpoint-rounding discriminator.
    /// </summary>
    /// <remarks>
    /// Against a black <c>c0</c> at <c>f = 0.5</c> the three channels land on 126.5, 124.5 and
    /// 127.5. The first two round to 127 and 125 half-away-from-zero and to 126 and 124
    /// half-to-even — .NET's <see cref="MidpointRounding"/> default, and therefore the mode a
    /// missing argument would silently pick. The third rounds to 128 under both and is the control
    /// that keeps the other two from reading as an arithmetic error. Everything else about the
    /// colour is arbitrary.
    /// </remarks>
    private const string RoundingHighArgb = "FFFDF9FF";

    /// <summary>
    /// <see cref="ColorScale"/> — FS-04 §5.8: nine colour scales, one per column, and a dxf rule
    /// under the first of them.
    /// </summary>
    /// <remarks>
    /// <para><b>One scale per column, none carrying <c>stopIfTrue</c>, priorities in column
    /// order.</b> Each rule's <c>@sqref</c> is its own column, so a rule's §4 statistics are that
    /// column's values and a threshold read off the wrong domain is a wrong colour rather than a
    /// coincidence. §3.4 ignores <c>stopIfTrue</c> on a colour scale anyway, and stating it
    /// nowhere keeps that a separate fixture's subject (<see cref="PriorityStop"/>).</para>
    /// <para><b>The six cfvo types of §4, spread so each is the only new thing in its column.</b>
    /// A and H take <c>min</c>/<c>max</c>; B, F and G <c>num</c>; C and I <c>percentile</c>; D
    /// <c>percent</c>; E a <c>formula</c> whose <c>@val</c> is a bare numeric literal, which §4
    /// resolves to that number and which is the only cfvo type reachable without either statistics
    /// or a plain <c>@val</c>.</para>
    /// <para><b>The clamp, in both directions, on <c>num</c> thresholds.</b> F states its mid
    /// (80) <em>above</em> its max (40) and G states its mid (5) <em>below</em> its min (20);
    /// §5.8's <c>t_i = clamp(t_i, t_{i−1}, t_{m−1})</c> pulls each onto an end, and both columns
    /// carry a value in the interval whose colour differs from the unclamped reading. Literal
    /// thresholds rather than resolved ones on purpose: a clamp asserted through <c>min</c>/
    /// <c>max</c> would be asserting §4 as well.</para>
    /// <para><b>H and I are the degenerate domain</b> — every value equal, so every threshold
    /// collapses onto one and both of §5.8 step 1's tests hold. FS-04 Open 8 measured the answer
    /// (the <em>maximum</em> colour) for 2- and 3-colour scales alike, which is why there are two
    /// of them.</para>
    /// <para><b>Column A carries the four value classes and a competing dxf.</b> A6–A9 are text, a
    /// boolean, an error and an absent cell; the rule at priority 20 claims <c>font.bold</c> and
    /// <c>fill</c> over the whole column. So §5.8's "only numeric cells receive a fill" is visible
    /// as a difference rather than as an absence: on A1–A5 the scale takes <c>fill</c> and the dxf
    /// is left with the bold, and on A6–A8 the dxf takes both. A9 is blank, which
    /// <c>notContainsBlanks</c> does not match either, so it ends with no claim at all.</para>
    /// </remarks>
    private static byte[] BuildColorScale()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:I8"));
        xml.Append("<sheetData>");
        xml.Append(
            """<row r="1"><c r="A1"><v>0</v></c><c r="B1"><v>0</v></c><c r="C1"><v>0</v></c><c r="D1"><v>20</v></c><c r="E1"><v>0</v></c><c r="F1"><v>0</v></c><c r="G1"><v>20</v></c><c r="H1"><v>7</v></c><c r="I1"><v>7</v></c></row>""");
        xml.Append(
            """<row r="2"><c r="A2"><v>25</v></c><c r="B2"><v>20</v></c><c r="C2"><v>10</v></c><c r="D2"><v>30</v></c><c r="E2"><v>1</v></c><c r="F2"><v>20</v></c><c r="G2"><v>40</v></c><c r="H2"><v>7</v></c><c r="I2"><v>7</v></c></row>""");
        xml.Append(
            """<row r="3"><c r="A3"><v>50</v></c><c r="B3"><v>40</v></c><c r="C3"><v>20</v></c><c r="D3"><v>40</v></c><c r="E3"><v>2</v></c><c r="F3"><v>40</v></c><c r="G3"><v>60</v></c><c r="H3"><v>7</v></c><c r="I3"><v>7</v></c></row>""");
        xml.Append(
            """<row r="4"><c r="A4"><v>75</v></c><c r="B4"><v>60</v></c><c r="C4"><v>30</v></c><c r="D4"><v>50</v></c><c r="F4"><v>60</v></c></row>""");
        xml.Append(
            """<row r="5"><c r="A5"><v>100</v></c><c r="B5"><v>80</v></c><c r="C5"><v>100</v></c><c r="D5"><v>60</v></c></row>""");

        // §5.8's three non-numeric classes, and row 9 — absent altogether — is the fourth. None of
        // them is counted by §4 either, so column A's min and max stay 0 and 100.
        xml.Append("""<row r="6"><c r="A6" t="inlineStr"><is><t>x</t></is></c></row>""");
        xml.Append("""<row r="7"><c r="A7" t="b"><v>1</v></c></row>""");
        xml.Append("""<row r="8"><c r="A8" t="e"><v>#DIV/0!</v></c></row>""");
        xml.Append("</sheetData>");

        // A — 2-colour, min/max. The sqref reaches row 9, which no cell states.
        xml.Append(ScaleBlock(
            "A1:A9",
            1,
            """<cfvo type="min"/><cfvo type="max"/>""",
            [ScaleLowArgb, ScaleHighArgb]));

        // B — 2-colour, num/num: thresholds the data does not reach at either end, so step 1's two
        // tests answer four of the five cells.
        xml.Append(ScaleBlock(
            "B1:B5",
            2,
            """<cfvo type="num" val="20"/><cfvo type="num" val="60"/>""",
            [ScaleLowArgb, ScaleHighArgb]));

        // C — 3-colour, min / percentile 50 / max. Excel's writer states the mid explicitly, which
        // is what §5.8's "mid default percentile 50" describes, so the cfvo is written out.
        xml.Append(ScaleBlock(
            "C1:C5",
            3,
            """<cfvo type="min"/><cfvo type="percentile" val="50"/><cfvo type="max"/>""",
            [ScaleLowArgb, ScaleMidArgb, ScaleHighArgb]));

        // D — 3-colour, percent. The column's min is 20, not 0, so `percent 0` resolving to the
        // minimum rather than to zero is what its first cell shows.
        xml.Append(ScaleBlock(
            "D1:D5",
            4,
            """<cfvo type="percent" val="0"/><cfvo type="percent" val="25"/><cfvo type="percent" val="100"/>""",
            [ScaleLowArgb, ScaleMidArgb, ScaleHighArgb]));

        // E — 2-colour, formula-literal / num, over the rounding discriminator's colours.
        xml.Append(ScaleBlock(
            "E1:E3",
            5,
            """<cfvo type="formula" val="0"/><cfvo type="num" val="2"/>""",
            [RoundingLowArgb, RoundingHighArgb]));

        // F — 3-colour whose mid is above its max: the clamp pulls 80 down onto 40.
        xml.Append(ScaleBlock(
            "F1:F4",
            6,
            """<cfvo type="num" val="0"/><cfvo type="num" val="80"/><cfvo type="num" val="40"/>""",
            [ScaleLowArgb, ScaleMidArgb, ScaleHighArgb]));

        // G — 3-colour whose mid is below its min: the clamp pushes 5 up onto 20.
        xml.Append(ScaleBlock(
            "G1:G3",
            7,
            """<cfvo type="num" val="20"/><cfvo type="num" val="5"/><cfvo type="num" val="60"/>""",
            [ScaleLowArgb, ScaleMidArgb, ScaleHighArgb]));

        // H and I — the degenerate domain, both arities (FS-04 Open 8).
        xml.Append(ScaleBlock(
            "H1:H3",
            8,
            """<cfvo type="min"/><cfvo type="max"/>""",
            [ScaleLowArgb, ScaleHighArgb]));
        xml.Append(ScaleBlock(
            "I1:I3",
            9,
            """<cfvo type="min"/><cfvo type="percentile" val="50"/><cfvo type="max"/>""",
            [ScaleLowArgb, ScaleMidArgb, ScaleHighArgb]));

        // The dxf that competes with column A's scale for §6's one `fill` facet. Priority 20, so
        // the scale claims first and this rule is left with the bold on every numeric cell.
        xml.Append("""<conditionalFormatting sqref="A1:A9">""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="0" priority="20"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append("</worksheet>");
        return Package(ColorScaleSheet, xml.ToString(), MinimalStyles(FacetDxfs));
    }

    /// <summary>One <c>conditionalFormatting</c> block holding a single <c>colorScale</c> rule.</summary>
    /// <param name="sqref">The block's range.</param>
    /// <param name="priority">The rule's <c>@priority</c>.</param>
    /// <param name="valueObjects">The <c>cfvo</c> children, in document order.</param>
    /// <param name="colors">The <c>@rgb</c> of each <c>color</c> child, in document order.</param>
    /// <returns>The markup.</returns>
    /// <remarks>
    /// <c>CT_ColorScale</c>'s sequence is every <c>cfvo</c> then every <c>color</c> — not pairs —
    /// which is what makes §5.8's "cfvos in XML order" and its equal-count colours two lists rather
    /// than one, and what a desktop Excel schema check enforces.
    /// </remarks>
    private static string ScaleBlock(string sqref, int priority, string valueObjects, string[] colors)
    {
        string stops = string.Concat(colors.Select(static rgb => string.Create(
            CultureInfo.InvariantCulture,
            $"""<color rgb="{rgb}"/>""")));

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="{sqref}"><cfRule type="colorScale" priority="{priority}"><colorScale>{valueObjects}{stops}</colorScale></cfRule></conditionalFormatting>""");
    }

    /// <summary>One row holding a single numeric cell in column A.</summary>
    private static string NumberRow(int row, double value) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<row r="{row}"><c r="A{row}"><v>{value.ToString("R", CultureInfo.InvariantCulture)}</v></c></row>""");

    /// <summary>
    /// The six differential formats <see cref="DxfMerge"/> claims through, in <c>dxfs</c> index
    /// order. The first three contest column A's facets; the last three each isolate one thing
    /// FS-04 §6 decides on its own.
    /// </summary>
    /// <remarks>
    /// <para><b>0, 1 and 2 overlap on purpose.</b> Between them they claim seven of the parts
    /// §6 composes, a fill counted as one, and three of the seven <em>twice</em> — <c>font.bold</c> by 0 and 1,
    /// <c>fill</c> by 1 and 2, <c>border.left</c> by 0 and 2 — at priorities that make the winner
    /// the one a "last claim wins" or an "unordered" composition would get wrong. The four facets
    /// none of them claims (<c>font.strike</c>, <c>font.underline</c>, <c>border.right</c>,
    /// <c>border.top</c>) are the other half of §6 step 3, and column A's base style states all
    /// four loudly so "unclaimed facets keep base values" is falsifiable rather than vacuous.</para>
    /// <para><b>0 claims <c>false</c>, not <c>true</c>.</b> <c>&lt;b val="0"/&gt;</c> over a base
    /// font that is bold is the shape that separates §6's "claimed facets replace" from an overlay
    /// that only ever turns properties on.</para>
    /// <para>3, 4 and 5 are the <c>numFmt</c> facet over a default base, a <c>gradientFill</c>
    /// (W2511 — its first stop is pure red, while FS-01 §6.5's midpoint of the same two stops is
    /// sRGB(128,0,128), so the two readings cannot be confused), and a dxf carrying every kind of
    /// content §6 ignores (W2510). <c>CT_Dxf</c>'s sequence is font, numFmt, fill, alignment,
    /// border, protection, stated in that order for the reason <see cref="MinimalStyles"/> gives.
    /// </para>
    /// </remarks>
    private static readonly string[] MergeDxfs =
    [
        // 0 — priority 1 over column A: font.bold (cleared) + border.left.
        """<dxf><font><b val="0"/></font><border><left style="thin"><color rgb="FFFF0000"/></left></border></dxf>""",

        // 1 — priority 2: font.bold (loses) + font.color + fill.
        """<dxf><font><b val="1"/><color rgb="FF7030A0"/></font><fill><patternFill patternType="solid"><bgColor rgb="FF00B0F0"/></patternFill></fill></dxf>""",

        // 2 — priority 3: font.italic (cleared) + numFmt + fill (loses) + border.left (loses)
        // + border.bottom.
        """<dxf><font><i val="0"/></font><numFmt numFmtId="165" formatCode="#,##0.00"/><fill><patternFill patternType="solid"><bgColor rgb="FF00FF00"/></patternFill></fill><border><left style="thick"/><bottom style="dotted"/></border></dxf>""",

        // 3 — column B: numFmt alone, over a cell whose base format is General.
        """<dxf><numFmt numFmtId="166" formatCode="0.00%"/></dxf>""",

        // 4 — column C: a gradientFill, which §6 folds to its first stop with W2511.
        """<dxf><fill><gradientFill degree="90"><stop position="0"><color rgb="FFFF0000"/></stop><stop position="1"><color rgb="FF0000FF"/></stop></gradientFill></fill></dxf>""",

        // 5 — column D: four claimed facets (font.bold, font.underline, font.color, border.left)
        // beside every kind of content §6 ignores with W2510.
        """<dxf><font><b/><u val="double"/><vertAlign val="superscript"/><sz val="14"/><color rgb="FF002060"/><name val="Arial"/><family val="2"/><charset val="1"/><scheme val="minor"/></font><alignment horizontal="center"/><border><left style="thin"/><diagonal style="thin"/></border><protection locked="0"/></dxf>""",
    ];

    /// <summary>The <c>@numFmtId</c> column A's loud base style states, and its code.</summary>
    internal const string BaseNumberFormatCode = "0.000";

    /// <summary>
    /// A <c>styles.xml</c> whose <c>cellXfs</c> entry 1 is loud in every group §6 composes over:
    /// a font that is bold, italic, struck and double-underlined in green, a solid yellow fill,
    /// four medium blue edges and a custom number format.
    /// </summary>
    /// <remarks>
    /// Loud is the whole point. §6 step 3 has two halves — claimed facets replace and unclaimed
    /// facets keep the base — and a default base makes the second half unfalsifiable: every
    /// unclaimed facet would read as its schema default whether the composition consulted the base
    /// or invented one. Entry 0 is left default so the same sheet also carries the ordinary case.
    /// <c>CT_Stylesheet</c>'s sequence is numFmts, fonts, fills, borders, cellStyleXfs, cellXfs,
    /// cellStyles, dxfs.
    /// </remarks>
    private static string DxfMergeStyles() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><numFmts count="1"><numFmt numFmtId="164" formatCode="{BaseNumberFormatCode}"/></numFmts><fonts count="2"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><b/><i/><strike/><u val="double"/><sz val="11"/><color rgb="FF008000"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFFFFF00"/></patternFill></fill></fills><borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border><left style="medium"><color rgb="FF0000FF"/></left><right style="medium"><color rgb="FF0000FF"/></right><top style="medium"><color rgb="FF0000FF"/></top><bottom style="medium"><color rgb="FF0000FF"/></bottom><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="164" fontId="1" fillId="2" borderId="1" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles><dxfs count="{MergeDxfs.Length}">{string.Concat(MergeDxfs)}</dxfs></styleSheet>""");

    /// <summary>
    /// <see cref="DxfMerge"/> — FS-04 §6, one column per thing the section decides.
    /// </summary>
    /// <remarks>
    /// <para><b>A</b> is the composition: three rules claim seven facets between them over a base
    /// style loud in every facet, so each facet of the composed cell is either a stated winner or a
    /// stated base value. Their two blocks declare them in an order that is not priority order, so
    /// a composition that walked document order would pick the wrong winner for all three contested
    /// facets at once. <b>A2</b> is styled the same way and holds no value, which
    /// <c>notContainsBlanks</c> does not match — the control that shows an unmatched cell keeps its
    /// base whole.</para>
    /// <para><b>B</b> is the <c>numFmt</c> facet over a cell whose base format is General: 1234.5
    /// renders <c>1234.5</c> before the claim and <c>123450.00%</c> after it, which is a difference
    /// no rounding or separator convention can produce by accident. <b>C</b> is the gradient dxf,
    /// <b>D</b> the ignored content — each on its own cell so its warning count is exactly the
    /// column's.</para>
    /// </remarks>
    private static byte[] BuildDxfMerge()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:D2"));
        xml.Append("<sheetData>");
        xml.Append(
            """<row r="1"><c r="A1" s="1"><v>10</v></c><c r="B1"><v>1234.5</v></c><c r="C1"><v>1</v></c><c r="D1"><v>5</v></c></row>""");
        xml.Append("""<row r="2"><c r="A2" s="1"/></row>""");
        xml.Append("</sheetData>");

        // Document order 3, 1, then 2 — so priority order and document order disagree on every
        // pair, and the tie-break of §3 step 2 is never what decides a winner here.
        xml.Append("""<conditionalFormatting sqref="A1:A2">""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="2" priority="3"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="0" priority="1"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");
        xml.Append("""<conditionalFormatting sqref="A1:A2">""");
        xml.Append("""<cfRule type="notContainsBlanks" dxfId="1" priority="2"><formula>LEN(TRIM(A1))&gt;0</formula></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(
            """<conditionalFormatting sqref="B1"><cfRule type="notContainsBlanks" dxfId="3" priority="10"><formula>LEN(TRIM(B1))&gt;0</formula></cfRule></conditionalFormatting>""");
        xml.Append(
            """<conditionalFormatting sqref="C1"><cfRule type="notContainsBlanks" dxfId="4" priority="20"><formula>LEN(TRIM(C1))&gt;0</formula></cfRule></conditionalFormatting>""");
        xml.Append(
            """<conditionalFormatting sqref="D1"><cfRule type="notContainsBlanks" dxfId="5" priority="30"><formula>LEN(TRIM(D1))&gt;0</formula></cfRule></conditionalFormatting>""");

        xml.Append("</worksheet>");
        return Package(DxfMergeSheet, xml.ToString(), DxfMergeStyles());
    }

    /// <summary>
    /// The prologue every evaluation fixture's sheet shares: the root element and the three
    /// children CT_Worksheet's sequence puts before <c>sheetData</c>.
    /// </summary>
    private static string SheetOpen(string dimension) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{Main}"><dimension ref="{dimension}"/><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="15"/>""");

    // -------------------------------------------------------------------------------------------
    // CF/data-bar-x14 — FS-04 §5.9's x14 bullets, and §1's twin key at golden level.
    // -------------------------------------------------------------------------------------------

    /// <summary>The row every <see cref="DataBarX14"/> block starts on.</summary>
    private const int X14FirstRow = 2;

    /// <summary>The negative fill the twins that state one write: magenta, sRGB(255,0,255).</summary>
    private const string BarNegativeFillArgb = "FFFF00FF";

    /// <summary>The positive border colour: green, sRGB(0,176,80).</summary>
    private const string BarBorderArgb = "FF00B050";

    /// <summary>The stated negative border colour: amber, sRGB(255,192,0).</summary>
    private const string BarNegativeBorderArgb = "FFFFC000";

    /// <summary>The stated axis colour: teal, sRGB(0,128,128) — not §5.9's black fallback.</summary>
    private const string BarAxisArgb = "FF008080";

    // The six data shapes the fourteen blocks are built from, named rather than written inline so
    // that two blocks meant to differ only in their twin visibly share one column of numbers — and
    // so §5.9's branch selectors (`barMin ≥ 0`, `barMax ≤ 0`, and neither) are readable as data.
    private static readonly double[] X14SpansZero = [-100, -50, 0, 50, 100];
    private static readonly double[] X14PositiveRamp = [0, 25, 50, 75, 100];
    private static readonly double[] X14UpToZero = [-100, -75, -50, -25, 0];
    private static readonly double[] X14AllNegative = [-100, -75, -50, -25, -10];
    private static readonly double[] X14Lopsided = [-100, -50, 0, 10, 20];
    private static readonly double[] X14SmallPositive = [10, 20, 30, 40];

    /// <summary>
    /// The fourteen blocks of <see cref="DataBarX14"/>, in document order — which is column order
    /// and priority order too, so a block's column letter, its priority and its twin's id all carry
    /// the same number and a report entry can be read back to a block without a lookup.
    /// </summary>
    /// <remarks>
    /// <para><b>A–C are <c>automatic</c>'s three arms</b>, which are the only branch selection in
    /// §5.9 that the <em>data</em> makes: A spans zero (axis Line at <c>p(0)</c>), B is
    /// positive-only (<c>barMin ≥ 0</c> → the bar is inset to <c>p(barMin)</c> and the minimum's own
    /// bar is zero-width), C runs up to zero (<c>barMax ≤ 0</c>). <b>D, E and K are
    /// <c>middle</c></b> over spanning, negative-only and positive-only data — E's
    /// <c>M = max(barMax, −barMin)</c> is 100 against a <c>barMax</c> of −10, which is the pair a
    /// reading of <c>M</c> as <c>barMax</c> alone gets wrong. <b>F, H–J, M and N are
    /// <c>none</c></b>.</para>
    /// <para><b>B and F are the two length tripwires.</b> Neither classic element states
    /// <c>@minLength</c>/<c>@maxLength</c>, so both start on §1's classic 10/90. B's twin states
    /// neither either — so the merged spec must stay 10/90, because "an attribute the x14 element
    /// omits overrides nothing" and x14's own 0/100 defaults are never materialised. F's twin states
    /// 0/100 — so the merged spec must take them. Every other block states 0/100 on the classic
    /// element, which makes a measured x directly a proportion of <c>usable</c>.</para>
    /// <para><b>G is the mirror, over deliberately lopsided data.</b> <c>rightToLeft</c> over
    /// symmetric data would put <c>p(0)</c> at half the width, where the mirror is the identity and
    /// the fixture would pass whether or not it was applied. −100…20 puts the axis at 83⅓ % instead.
    /// </para>
    /// <para><b>H, I, J and N are §5.9's border ladder</b>, one rung each: H states a
    /// <c>borderColor</c> and leaves <c>negativeBarBorderColorSameAsPositive</c> at its default 1
    /// (both outlines the stated colour); I turns it off and states a
    /// <c>negativeBorderColor</c>; J turns it off and states none, which is FS-04 Open 11's shape
    /// and takes that row's documented fallback — the negative bar's own fill; N states no
    /// <c>borderColor</c> at all, which is the bullet's other null, and outlines each bar in its own
    /// fill. <b>C is the negative-fill ladder's third rung</b>: it clears
    /// <c>negativeBarColorSameAsPositive</c> and states no <c>negativeFillColor</c>, so its bars are
    /// §5.9's hard sRGB(255,0,0).</para>
    /// <para><b>K and L are §1's twin key.</b> K's <c>xm:sqref</c> is spelt in two pieces against a
    /// classic <c>@sqref</c> of one — the range half compares as a cell set, so it merges. L's names
    /// four of the block's five rows, so it selects nothing: W2514, and the classic attributes
    /// render. L's twin asks for <c>middle</c> and a border, neither of which may reach the spec —
    /// which is why it asks for them.</para>
    /// </remarks>
    private static readonly X14Block[] X14Blocks =
    [
        new("automatic-spans-zero", 1, X14SpansZero, new X14Bar(
            "automatic",
            Gradient: true,
            NegativeFillSame: false,
            NegativeFillColor: BarNegativeFillArgb,
            AxisColor: BarAxisArgb)),

        new("automatic-positive-only", 2, X14PositiveRamp, new X14Bar("automatic", Gradient: false))
        {
            ClassicLengths = null,
        },

        new("automatic-up-to-zero", 3, X14UpToZero, new X14Bar(
            "automatic",
            Gradient: false,
            NegativeFillSame: false)),

        new("middle-spans-zero", 4, X14Lopsided, new X14Bar(
            "middle",
            Gradient: true,
            NegativeFillSame: false,
            NegativeFillColor: BarNegativeFillArgb)),

        new("middle-negative-only", 5, X14AllNegative, new X14Bar(
            "middle",
            Gradient: false,
            NegativeFillSame: false,
            NegativeFillColor: BarNegativeFillArgb,
            AxisColor: BarAxisArgb)),

        new("none-mirrored", 6, X14PositiveRamp, new X14Bar(
            "none",
            Gradient: true,
            RightToLeft: true,
            Lengths: (0, 100)))
        {
            ClassicLengths = null,
        },

        new("automatic-mirrored", 7, X14Lopsided, new X14Bar(
            "automatic",
            Gradient: false,
            RightToLeft: true,
            NegativeFillSame: false,
            NegativeFillColor: BarNegativeFillArgb,
            AxisColor: BarAxisArgb)),

        new("border-negative-same", 8, X14SpansZero, new X14Bar(
            "none",
            Gradient: false,
            Border: true,
            BorderColor: BarBorderArgb,
            NegativeFillSame: false,
            NegativeFillColor: BarNegativeFillArgb)),

        new("border-negative-stated", 9, X14SpansZero, new X14Bar(
            "none",
            Gradient: false,
            Border: true,
            BorderColor: BarBorderArgb,
            NegativeBorderSame: false,
            NegativeBorderColor: BarNegativeBorderArgb,
            NegativeFillSame: false,
            NegativeFillColor: BarNegativeFillArgb)),

        new("border-negative-absent", 10, X14SpansZero, new X14Bar(
            "none",
            Gradient: false,
            Border: true,
            BorderColor: BarBorderArgb,
            NegativeBorderSame: false,
            NegativeFillSame: false,
            NegativeFillColor: BarNegativeFillArgb)),

        new("twin-split-sqref", 11, X14SmallPositive, new X14Bar("middle", Gradient: false))
        {
            TwinSqref = "K2:K3 K4:K5",
        },

        new("twin-unmatchable", 12, X14PositiveRamp, new X14Bar(
            "middle",
            Gradient: false,
            Border: true,
            BorderColor: BarBorderArgb))
        {
            ClassicLengths = null,
            TwinSqref = "L2:L5",
        },

        new("none-negative-only", 13, X14AllNegative, new X14Bar(
            "none",
            Gradient: true,
            NegativeFillSame: false,
            NegativeFillColor: BarNegativeFillArgb)),

        new("border-no-color", 14, X14SpansZero, new X14Bar(
            "none",
            Gradient: false,
            Border: true,
            NegativeFillSame: false,
            NegativeFillColor: BarNegativeFillArgb)),
    ];

    private static byte[] BuildDataBarX14() =>
        Package(DataBarX14Sheet, DataBarX14SheetXml(), MinimalStyles());

    private static string DataBarX14SheetXml()
    {
        int lastRow = X14FirstRow + X14Blocks.Max(static block => block.Values.Length) - 1;

        var xml = new StringBuilder();
        xml.Append(SheetOpen(string.Create(
            CultureInfo.InvariantCulture,
            $"A{X14FirstRow}:{ColumnName(X14Blocks.Length)}{lastRow}")));

        // One width for every column, so §5.9's `usable` is the same number in all fourteen and a
        // difference between two blocks can only be their rules. 24 characters is the classic
        // fixture's width, which is what makes the two sets' expectations directly comparable.
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cols><col min="1" max="{X14Blocks.Length}" width="{ProbeColumnWidth}" customWidth="1"/></cols>""");

        xml.Append("<sheetData>");
        for (int row = X14FirstRow; row <= lastRow; row++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}">""");

            // Ascending column order, which is what sheetData has to be for Excel to open the file
            // at all (PARSE/sheetdata-unordered pins that it refuses otherwise). The one short block
            // simply has no cell on the last row.
            foreach (X14Block block in X14Blocks)
            {
                int offset = row - X14FirstRow;
                if (offset >= block.Values.Length)
                {
                    continue;
                }

                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{ColumnName(block.Column)}{row}"><v>{block.Values[offset].ToString("R", CultureInfo.InvariantCulture)}</v></c>""");
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        foreach (X14Block block in X14Blocks)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{X14Sqref(block)}">""");
            xml.Append(X14ClassicRule(block));
            xml.Append("</conditionalFormatting>");
        }

        // CT_Worksheet's sequence puts extLst last, and FS-04 §1 puts the x14 twins inside the
        // {78C0D931-…} ext of the SHEET's — not of a rule's, which is where the classic half's own
        // {B025F937-…} id ext lives.
        xml.Append("<extLst>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<ext uri="{ConditionalFormattingReader.X14ConditionalFormattingUri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}">""");
        xml.Append("<x14:conditionalFormattings>");

        foreach (X14Block block in X14Blocks)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<x14:conditionalFormatting xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><x14:cfRule type="dataBar" id="{X14TwinId(block.Column)}">{X14DataBar(block.Twin)}</x14:cfRule><xm:sqref>{block.TwinSqref ?? X14Sqref(block)}</xm:sqref></x14:conditionalFormatting>""");
        }

        xml.Append("</x14:conditionalFormattings></ext></extLst>");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>A block's classic <c>@sqref</c>: one range down its own column.</summary>
    private static string X14Sqref(X14Block block) => string.Create(
        CultureInfo.InvariantCulture,
        $"{ColumnName(block.Column)}{X14FirstRow}:{ColumnName(block.Column)}{X14FirstRow + block.Values.Length - 1}");

    /// <summary>
    /// A block's x14 twin id — a fixed literal keyed to its column, never generated (FS-00 §3 R4,
    /// and a fixture whose bytes changed run to run could carry no SHA-256 in a ledger).
    /// </summary>
    private static string X14TwinId(int column) => string.Create(
        CultureInfo.InvariantCulture,
        $"{{6D2E4B10-9C57-4A83-B1F0-0E5A7C3D90{column:00}}}");

    /// <summary>
    /// The classic half: the <c>dataBar</c> the file states, plus FS-04 §1's twin-key ext carrying
    /// this block's <c>x14:id</c>.
    /// </summary>
    /// <remarks>
    /// Every block carries the ext, including the one whose twin will not match: §1's key needs
    /// <em>both</em> halves to agree, so the unmatchable case this fixture states is a twin whose
    /// id is found and whose <c>xm:sqref</c> is not — which is the half a merge keyed on the GUID
    /// alone would get wrong, and the half W2514's detail has to be able to name.
    /// </remarks>
    private static string X14ClassicRule(X14Block block)
    {
        string lengths = block.ClassicLengths is (int min, int max)
            ? string.Create(CultureInfo.InvariantCulture, $" minLength=\"{min}\" maxLength=\"{max}\"")
            : string.Empty;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="dataBar" priority="{block.Column}"><dataBar{lengths}><cfvo type="min"/><cfvo type="max"/><color rgb="{BarFillArgb}"/></dataBar><extLst><ext uri="{ConditionalFormattingReader.ClassicTwinIdUri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}"><x14:id>{X14TwinId(block.Column)}</x14:id></ext></extLst></cfRule>""");
    }

    /// <summary>The x14 half: one <c>x14:dataBar</c>, stating only the attributes its block names.</summary>
    /// <remarks>
    /// <para><b>Absence is the payload.</b> An attribute this method omits is one FS-04 §1's merge
    /// must leave to the classic side, so every optional write below is conditional rather than
    /// defaulted — see <see cref="X14Bar"/>.</para>
    /// <para><b>The two cfvos are <c>min</c>/<c>max</c>, matching the classic pair</b>, and not the
    /// <c>autoMin</c>/<c>autoMax</c> Excel's own writer emits. FS-04 Open 13 leaves it unstated
    /// whether a twin's cfvos override the classic ones and the documented fallback is that they do
    /// not, so a twin stating <c>autoMin</c>/<c>autoMax</c> over data whose minimum is above zero
    /// would make Rendlio and Excel draw different bars for reasons this fixture is not about.
    /// Stating the same pair on both halves keeps the open decision invisible here.</para>
    /// <para>CT_DataBar's own child sequence is the two cfvos then the colours in border, negative
    /// fill, negative border, axis order; writing them out of it is a construct Excel may refuse.
    /// </para>
    /// </remarks>
    private static string X14DataBar(X14Bar bar)
    {
        var xml = new StringBuilder();
        xml.Append("<x14:dataBar");

        if (bar.Lengths is (int min, int max))
        {
            xml.Append(CultureInfo.InvariantCulture, $" minLength=\"{min}\" maxLength=\"{max}\"");
        }

        xml.Append(CultureInfo.InvariantCulture, $" gradient=\"{Flag(bar.Gradient)}\"");

        if (bar.Border)
        {
            xml.Append(" border=\"1\"");
        }

        if (bar.RightToLeft)
        {
            xml.Append(" direction=\"rightToLeft\"");
        }

        if (bar.NegativeFillSame is bool fillSame)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $" negativeBarColorSameAsPositive=\"{Flag(fillSame)}\"");
        }

        if (bar.NegativeBorderSame is bool borderSame)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $" negativeBarBorderColorSameAsPositive=\"{Flag(borderSame)}\"");
        }

        xml.Append(CultureInfo.InvariantCulture, $" axisPosition=\"{bar.AxisPosition}\">");
        xml.Append("""<x14:cfvo type="min"/><x14:cfvo type="max"/>""");

        Color("borderColor", bar.BorderColor);
        Color("negativeFillColor", bar.NegativeFillColor);
        Color("negativeBorderColor", bar.NegativeBorderColor);
        Color("axisColor", bar.AxisColor);

        xml.Append("</x14:dataBar>");
        return xml.ToString();

        void Color(string element, string? argb)
        {
            if (argb is not null)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<x14:{element} rgb="{argb}"/>""");
            }
        }
    }

    /// <summary>An <c>xsd:boolean</c> as the digit an OOXML writer emits.</summary>
    private static string Flag(bool value) => value ? "1" : "0";

    /// <summary>The x14 half of one <see cref="DataBarX14"/> block, as the attributes it states.</summary>
    /// <remarks>
    /// Every member that may be <see langword="null"/> is <b>omitted</b> from the element when it
    /// is. That is load-bearing rather than tidy: FS-04 §1's twin merge is keyed on which
    /// attributes the twin states, so a generator that always wrote all of them could not author
    /// this fixture's own tripwire — the block whose twin states no length and must therefore keep
    /// the classic 10/90 rather than pick up x14's 0/100.
    /// </remarks>
    /// <param name="AxisPosition">The <c>@axisPosition</c> to state; always stated.</param>
    /// <param name="Gradient">The <c>@gradient</c> to state; always stated.</param>
    /// <param name="RightToLeft">Whether to state <c>direction="rightToLeft"</c>.</param>
    /// <param name="Lengths">The <c>@minLength</c>/<c>@maxLength</c> pair, or null to omit both.</param>
    /// <param name="Border">Whether to state <c>border="1"</c>.</param>
    /// <param name="BorderColor">The <c>x14:borderColor</c>, or null to omit the element.</param>
    /// <param name="NegativeBorderSame">
    /// The <c>@negativeBarBorderColorSameAsPositive</c>, or null to omit it — which is how a block
    /// reaches §1's default of 1 for it.
    /// </param>
    /// <param name="NegativeBorderColor">The <c>x14:negativeBorderColor</c>, or null to omit it.</param>
    /// <param name="NegativeFillSame">The <c>@negativeBarColorSameAsPositive</c>, or null to omit it.</param>
    /// <param name="NegativeFillColor">The <c>x14:negativeFillColor</c>, or null to omit it.</param>
    /// <param name="AxisColor">
    /// The <c>x14:axisColor</c>, or null to omit it — which is how a block reaches §5.9's black.
    /// </param>
    private readonly record struct X14Bar(
        string AxisPosition,
        bool Gradient,
        bool RightToLeft = false,
        (int Min, int Max)? Lengths = null,
        bool Border = false,
        string? BorderColor = null,
        bool? NegativeBorderSame = null,
        string? NegativeBorderColor = null,
        bool? NegativeFillSame = null,
        string? NegativeFillColor = null,
        string? AxisColor = null);

    /// <summary>One block of <see cref="DataBarX14"/>: a column, its data and its two rule halves.</summary>
    /// <param name="Label">What the block is for, as the README and the tests name it.</param>
    /// <param name="Column">Its 1-based column, which is also its priority and its twin's id.</param>
    /// <param name="Values">The cached values down that column, from <see cref="X14FirstRow"/>.</param>
    /// <param name="Twin">The <c>x14:dataBar</c> half.</param>
    private readonly record struct X14Block(string Label, int Column, double[] Values, X14Bar Twin)
    {
        /// <summary>
        /// The classic <c>@minLength</c>/<c>@maxLength</c>, or null to omit both — which is how a
        /// block reaches FS-04 §1's classic 10/90. Initialised to 0/100 because that is what makes
        /// a measured x directly a proportion of <c>usable</c>, and cleared per block where the
        /// 10/90 default is the subject.
        /// </summary>
        internal (int Min, int Max)? ClassicLengths { get; init; } = (0, 100);

        /// <summary>
        /// The twin's <c>xm:sqref</c>, or null to use the block's own <c>@sqref</c>. Set only by the
        /// two blocks FS-04 §1's twin key is about.
        /// </summary>
        internal string? TwinSqref { get; init; }
    }

    /// <summary>
    /// <see cref="SheetOpen"/> with the two prefixes an <c>extLst</c> carrying FS-04 §1's x14 half
    /// needs bound. Declared on the root rather than on the <c>ext</c>: a prefix bound where it is
    /// used would still be legal XML, and declaring both up front is what every producer writes.
    /// </summary>
    private static string SheetOpenX14(string dimension) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{Main}" xmlns:x14="{X14Namespace}" xmlns:xm="{XmNamespace}"><dimension ref="{dimension}"/><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="15"/>""");

    private const string X14Namespace = "http://schemas.microsoft.com/office/spreadsheetml/2009/9/main";

    private const string XmNamespace = "http://schemas.microsoft.com/office/excel/2006/main";

    /// <summary>
    /// One <c>iconSet</c> rule of <see cref="IconSetsAll"/>: its row, which is also its
    /// <c>@priority</c>, and everything the element states.
    /// </summary>
    /// <param name="Row">The row the rule's block covers, <c>A{Row}:E{Row}</c>.</param>
    /// <param name="Set">
    /// <c>@iconSet</c>, or <see langword="null"/> to omit the attribute — FS-04 §1 defaults it to
    /// <c>3TrafficLights1</c>, and exactly one row here omits it so that default is exercised.
    /// </param>
    /// <param name="Thresholds">
    /// The <c>@val</c> of every cfvo <em>after</em> the first. The first is written for every rule
    /// as §5.10's <c>percent 0</c> convention, so a rule states <c>Thresholds.Length + 1</c> value
    /// objects.
    /// </param>
    /// <param name="Num">
    /// Whether the thresholds are written <c>num</c> rather than <c>percent</c>. The two
    /// <c>@gte</c> rows use <c>num</c> so the boundary they test is a literal the resolution cannot
    /// move: §4 resolves <c>percent p</c> through <c>min + p/100 × (max − min)</c>, and a test
    /// whose whole subject is <c>v = t</c> should not also be a test of that arithmetic.
    /// </param>
    /// <param name="Gte">Every threshold's <c>@gte</c>; omitted from the markup when it is the default.</param>
    /// <param name="Reverse"><c>@reverse</c>; omitted when clear, which is §1's default.</param>
    /// <param name="ShowValue"><c>@showValue</c>, or <see langword="null"/> to omit it (§1 defaults it set).</param>
    /// <param name="TwinId">
    /// The <c>x14:id</c> the rule's own <c>extLst</c> states, or <see langword="null"/> for a rule
    /// with no twin. Exactly one row states one.
    /// </param>
    private sealed record IconRule(
        int Row,
        string? Set,
        double[] Thresholds,
        bool Num = false,
        bool Gte = true,
        bool Reverse = false,
        bool? ShowValue = null,
        string? TwinId = null);

    /// <summary>
    /// FS-04 §5.10 — the whole of the section's resolver domain, its threshold walk, its two flags
    /// and the three rule shapes it declines.
    /// </summary>
    internal const string IconSetsAll = "CF/icon-sets-all";

    /// <summary>The sheet name <see cref="IconSetsAll"/> declares.</summary>
    internal const string IconSetsAllSheet = "Icons";

    /// <summary>
    /// The <c>@iconSet</c> of <see cref="IconSetsAll"/>'s W2508 row — a name outside every row of
    /// FS-04 §5.10's table, and outside <c>ST_IconSetType</c> as well.
    /// </summary>
    /// <remarks>
    /// Spelt like a set rather than like a typo (<c>7Bogus</c>, not <c>@@@</c>) on purpose: W2508's
    /// subject is a name the file could plausibly carry — a set from a later Excel, or a producer's
    /// own — and a name no schema would ever admit would let a reader believe the code is about
    /// malformed markup rather than about an unknown member of a known vocabulary.
    /// </remarks>
    internal const string UnknownIconSetName = "7Bogus";

    /// <summary>The <c>x14:cfRule/@id</c> of <see cref="IconSetsAll"/>'s custom-icon twin.</summary>
    internal const string IconCustomTwinId = "{2B7C4E10-51D6-4A9C-9B3E-0F1A6D8C4E52}";

    /// <summary>The <c>@iconSet</c> the custom-icon twin's classic half states, and so renders from.</summary>
    internal const string IconCustomBuiltInSet = "3Symbols2";

    /// <summary>
    /// The rules <see cref="IconSetsAll"/> states, in document order. The row number is the
    /// <c>@priority</c> and the block's only row, so a rule and the cells it answers for are the
    /// same number throughout — the fixture's README, its assertions and the markup all key on it.
    /// </summary>
    /// <remarks>
    /// <para>Rows 1–20 are FS-04 §5.10's table, every row of it, at three cfvo counts: eight
    /// three-icon sets, five four-icon, four five-icon, and the three x14 names spelt on a
    /// <b>classic</b> <c>@iconSet</c> — which §5.10's table admits ("the §5.10 table is the
    /// resolver domain"), so they resolve and render like any other row. Row 4 omits
    /// <c>@iconSet</c> altogether, which is the only way §1's <c>3TrafficLights1</c> default is
    /// exercised anywhere.</para>
    /// <para>The thresholds are chosen so that <em>every</em> position of every set is reached by
    /// the five values the row holds: a three-icon set lands 0,0,1,2,2 across them, a four-icon
    /// 0,1,2,3,3 and a five-icon 0,1,2,3,4. A set whose top or bottom glyph no cell selected would
    /// leave that position of §5.10's table unasserted.</para>
    /// <para>Rows 21–29 are one shape each: the <c>@gte</c> boundary set and clear over a value
    /// equal to a threshold, <c>@reverse</c>, <c>@showValue</c> clear and set, a row of the value
    /// classes §5.10 gives no icon, the unknown name of W2508, a cfvo count the set does not have, and
    /// the <c>x14:cfIcon</c> twin whose classic half still renders (W2507).</para>
    /// </remarks>
    private static readonly IconRule[] IconRules =
    [
        new(1, "3Arrows", [33, 67]),
        new(2, "3ArrowsGray", [33, 67]),
        new(3, "3Flags", [33, 67]),
        new(4, null, [33, 67]),
        new(5, "3TrafficLights2", [33, 67]),
        new(6, "3Signs", [33, 67]),
        new(7, "3Symbols", [33, 67]),
        new(8, "3Symbols2", [33, 67]),
        new(9, "4Arrows", [25, 50, 75]),
        new(10, "4ArrowsGray", [25, 50, 75]),
        new(11, "4RedToBlack", [25, 50, 75]),
        new(12, "4Rating", [25, 50, 75]),
        new(13, "4TrafficLights", [25, 50, 75]),
        new(14, "5Arrows", [20, 40, 60, 80]),
        new(15, "5ArrowsGray", [20, 40, 60, 80]),
        new(16, "5Rating", [20, 40, 60, 80]),
        new(17, "5Quarters", [20, 40, 60, 80]),
        new(18, "3Triangles", [33, 67]),
        new(19, "3Stars", [33, 67]),
        new(20, "5Boxes", [20, 40, 60, 80]),
        new(21, "3TrafficLights1", [33, 67], Num: true),
        new(22, "3TrafficLights1", [33, 67], Num: true, Gte: false),
        new(23, "3Arrows", [33, 67], Reverse: true),
        new(24, "3Flags", [33, 67], ShowValue: false),
        new(25, "3Signs", [33, 67], ShowValue: true),
        new(26, "3Symbols", [33, 67]),
        new(27, UnknownIconSetName, [33, 67]),
        new(28, "4Rating", [33, 67]),
        new(29, IconCustomBuiltInSet, [33, 67], TwinId: IconCustomTwinId),
    ];

    /// <summary>The five values every row of <see cref="IconSetsAll"/> holds, except three.</summary>
    /// <remarks>
    /// One set of values for twenty-six of the twenty-nine rows, so that §4's statistics are the
    /// same for all of them — <c>min = 0</c>, <c>max = 100</c> — and a <c>percent p</c> threshold
    /// resolves to <c>p</c>. That is what lets the README tabulate an expected <c>idx</c> per row
    /// from the thresholds alone.
    /// </remarks>
    private static readonly double[] IconValues = [0, 25, 50, 75, 100];

    /// <summary>
    /// The values the two <c>@gte</c> rows hold: three of <see cref="IconValues"/>, with the two
    /// thresholds themselves in place of 25 and 75.
    /// </summary>
    /// <remarks>
    /// <c>v = t</c> at both thresholds at once is the whole subject of those two rows, and it is
    /// the one reading <c>gte</c> changes: set, both cells step up a position; clear, neither does.
    /// </remarks>
    private static readonly double[] IconGteValues = [0, 33, 50, 67, 100];

    /// <summary>The row of <see cref="IconSetsAll"/> whose five cells are five value classes.</summary>
    internal const int IconMixedClassRow = 26;

    /// <summary>
    /// <see cref="IconSetsAll"/> — FS-04 §5.10's twenty built-in sets, its threshold walk and its
    /// two flags, beside the three rule shapes the section does not apply.
    /// </summary>
    /// <remarks>
    /// <para>Twenty-nine blocks, one per row, each stating one <c>iconSet</c> rule at a priority
    /// equal to its row. One rule per cell, so nothing here depends on §3 step 5's one-per-kind
    /// claiming — that is <see cref="PriorityStop"/>'s subject, and a fixture asserting glyph ids
    /// should not also be asserting which of two rules produced them.</para>
    /// <para>No <c>@dxfId</c> anywhere. An <c>iconSet</c> rule claims no facet in FS-04 §6, so a
    /// dxf on one would be markup nothing reads — and the fixture would then need the
    /// <c>dxfs</c> record that <c>cf-blocks-parse-refusal.md</c> §4.2 measured desktop Excel
    /// refusing a package for missing.</para>
    /// <para>The last row's <c>extLst</c> carries §1's classic twin key, and the sheet's own
    /// <c>extLst</c> the x14 half: an <c>x14:cfRule</c> holding an <c>x14:cfIcon</c>, which §1's
    /// read list does not name. That is the whole of what the row is for — the rule keeps
    /// rendering from its classic <c>@iconSet</c> and the report says so (W2507).</para>
    /// </remarks>
    private static byte[] BuildIconSetsAll()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpenX14(string.Create(CultureInfo.InvariantCulture, $"A1:E{IconRules.Length}")));
        xml.Append("<sheetData>");

        foreach (IconRule rule in IconRules)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{rule.Row}">""");

            if (rule.Row == IconMixedClassRow)
            {
                // §5.10's "non-numeric cells get no icon", with the two numeric cells that keep the
                // row's statistics the same as every other row's. The text is spelt as a number on
                // purpose: a cell a reader sees as 50 still carries no numeric value.
                xml.Append("""<c r="A26"><v>0</v></c><c r="B26"><v>100</v></c>""");
                xml.Append("""<c r="C26" t="inlineStr"><is><t>50</t></is></c>""");
                xml.Append("""<c r="D26" t="b"><v>1</v></c><c r="E26" t="e"><v>#N/A</v></c>""");
            }
            else
            {
                double[] values = rule.Num ? IconGteValues : IconValues;
                for (int column = 0; column < values.Length; column++)
                {
                    xml.Append(
                        CultureInfo.InvariantCulture,
                        $"""<c r="{ColumnName(column + 1)}{rule.Row}"><v>{values[column].ToString("R", CultureInfo.InvariantCulture)}</v></c>""");
                }
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        foreach (IconRule rule in IconRules)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<conditionalFormatting sqref="A{rule.Row}:E{rule.Row}"><cfRule type="iconSet" priority="{rule.Row}">{IconSetElement(rule)}{ClassicTwin(rule.TwinId)}</cfRule></conditionalFormatting>""");
        }

        xml.Append(IconCustomExtensionList());
        xml.Append("</worksheet>");

        return Package(IconSetsAllSheet, xml.ToString(), MinimalStyles());
    }

    /// <summary>One rule's <c>iconSet</c> child: its attributes and its <c>n</c> value objects.</summary>
    /// <remarks>
    /// Every attribute that is at its FS-04 §1 default is omitted rather than written out, which is
    /// what makes the defaults themselves part of what the fixture asserts: <c>@reverse</c> appears
    /// on one rule, <c>@showValue</c> on two, <c>@gte</c> on the two cfvo sets that clear it, and
    /// <c>@iconSet</c> on all but one.
    /// </remarks>
    private static string IconSetElement(IconRule rule)
    {
        // Escaped rather than raw strings throughout: every fragment here ends on a quote
        // character, which a single-line raw string cannot carry as content — the same reason
        // RowHeight above is written this way.
        var xml = new StringBuilder("<iconSet");

        if (rule.Set is string set)
        {
            xml.Append(CultureInfo.InvariantCulture, $" iconSet=\"{set}\"");
        }

        if (rule.ShowValue is bool showValue)
        {
            xml.Append(CultureInfo.InvariantCulture, $" showValue=\"{(showValue ? 1 : 0)}\"");
        }

        if (rule.Reverse)
        {
            xml.Append(" reverse=\"1\"");
        }

        xml.Append('>');

        // §5.10: "the first is by convention `percent 0` and is taken literally". It carries no
        // @gte, because no walk ever reads it — i == 0 answers true on its own.
        xml.Append("""<cfvo type="percent" val="0"/>""");

        string type = rule.Num ? "num" : "percent";
        string gte = rule.Gte ? string.Empty : " gte=\"0\"";
        foreach (double threshold in rule.Thresholds)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"<cfvo type=\"{type}\" val=\"{threshold.ToString("R", CultureInfo.InvariantCulture)}\"{gte}/>");
        }

        return xml.Append("</iconSet>").ToString();
    }

    /// <summary>The classic half of FS-04 §1's twin key, for the one rule that states one.</summary>
    private static string ClassicTwin(string? twinId) => twinId is null
        ? string.Empty
        : string.Create(
            CultureInfo.InvariantCulture,
            $"""<extLst><ext uri="{ConditionalFormattingReader.ClassicTwinIdUri}"><x14:id>{twinId}</x14:id></ext></extLst>""");

    /// <summary>
    /// The sheet's <c>extLst</c>: FS-04 §1's x14 carrier holding one <c>x14:cfRule</c> whose
    /// <c>x14:iconSet</c> states a per-position custom icon.
    /// </summary>
    /// <remarks>
    /// <para>The <c>x14:cfIcon</c> is the fixture's subject and the <c>x14:cfvo</c> beside it is
    /// what makes the element well-formed — <c>CT_ConditionalFormattingIconSet</c> requires its
    /// value objects before the icons. Neither is on §1's read list, so the twin merges (its id and
    /// <c>xm:sqref</c> both agree with the classic rule) and then routes its unread content to
    /// §5.10's W2507 rather than to §4's W2501.</para>
    /// <para><c>iconId="0"</c> against a different set's name is the shape a real custom list has:
    /// a position of the classic set replaced by a glyph borrowed from another one. Rendlio renders
    /// none of it — the classic <c>@iconSet</c> is what draws — and the report says which set it
    /// used.</para>
    /// </remarks>
    private static string IconCustomExtensionList() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<extLst><ext uri="{ConditionalFormattingReader.X14ConditionalFormattingUri}"><x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="iconSet" id="{IconCustomTwinId}"><x14:iconSet iconSet="{IconCustomBuiltInSet}"><x14:cfvo type="percent"><xm:f>0</xm:f></x14:cfvo><x14:cfIcon iconSet="3Symbols" iconId="0"/></x14:iconSet></x14:cfRule><xm:sqref>A29:E29</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings></ext></extLst>""");
}
