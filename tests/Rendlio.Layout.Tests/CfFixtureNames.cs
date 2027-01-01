namespace Rendlio.Layout.Tests;

/// <summary>
/// The CF fixtures this module asserts against, and the sheet each declares.
/// </summary>
/// <remarks>
/// The workbooks themselves are built by <c>tests/Rendlio.Ooxml.Tests/CfFixtures.cs</c>, which
/// owns how a package is put together; FS-04 owns what they are for, so the expectations and these
/// names live here. The ids are spelt out rather than shared because the generator is
/// <c>internal</c> to its own assembly — and because <c>gen-features</c>' REG005 credits a fixture
/// only when the literal <c>AREA/name</c> appears in a test source file.
/// </remarks>
internal static class CfFixtureNames
{
    /// <summary>
    /// FS-04 §9's <c>line</c> fixture — the marker family and its colour ladder, the x axis over
    /// data that spans zero, and the <c>gap</c>/<c>span</c> pair over identical cells.
    /// </summary>
    internal const string SparklineLine = "CF/sparkline-line";

    /// <summary>
    /// FS-04 §9.4's <c>column</c> fixture — both sign cases at three point counts, and the exact
    /// zero that draws nothing while keeping its slot.
    /// </summary>
    internal const string SparklineColumn = "CF/sparkline-column";

    /// <summary>FS-04 §9.4's <c>stacked</c> fixture — the half-height block that ignores magnitude.</summary>
    internal const string SparklineWinLoss = "CF/sparkline-winloss";

    /// <summary>
    /// FS-04 §9.6's <c>unsupported</c> fixture — two refusals and three drawn sparklines beside
    /// them as the control.
    /// </summary>
    internal const string SparklineUnsupported = "CF/sparkline-unsupported";

    /// <summary>FS-04 §9.4's axes: shared and stated ends, dates, right to left, hidden cells.</summary>
    internal const string SparklineAxes = "CF/sparkline-axes";

    /// <summary>The sheet of <see cref="SparklineAxes"/> that has the charts.</summary>
    internal const string SparklineAxesSheet = "Axes";

    /// <summary>The sheet beside it, whose cells some of the charts read.</summary>
    internal const string SparklineAxesSecondSheet = "Elsewhere";

    /// <summary>FS-04 §5.10's icon rules of the x14 half: stars, triangles, boxes, sets put together.</summary>
    internal const string IconSetsNewer = "CF/icon-sets-newer";

    /// <summary>
    /// FS-04 §5.9 — the classic path's geometry: 10/90 bars, a negative bar, the minimum value's
    /// own bar, the 0.75 pt band, and the <c>none</c> branch's missing axis.
    /// </summary>
    internal const string DataBarClassic = "CF/data-bar-classic";

    /// <summary>
    /// FS-04 §1's classic default column — the Open 9 probe input, whose four twinless rules this
    /// module evaluates to check that they resolve those defaults and render through <c>none</c>.
    /// </summary>
    /// <remarks>
    /// Its <c>input.xlsx</c> and <see cref="DataBarClassic"/>'s are the same bytes; the two ids are
    /// two sets of assertions over one workbook, for the reason that fixture's README gives.
    /// </remarks>
    internal const string DataBarClassicDefaults = "CF/data-bar-classic-defaults";

    /// <summary>The sheet both data-bar fixtures declare.</summary>
    internal const string DataBarSheet = "Bars";

    /// <summary>
    /// FS-04 §5.9's x14 half — the <c>automatic</c>, <c>middle</c> and <c>none</c> axes over
    /// positive-only, negative-only and zero-spanning data, both gradient arms, the negative-fill
    /// and border ladders, the <c>rightToLeft</c> mirror, and §1's twin key at golden level.
    /// </summary>
    internal const string DataBarX14 = "CF/data-bar-x14";

    /// <summary>The sheet <see cref="DataBarX14"/> declares.</summary>
    internal const string DataBarX14Sheet = "X14";

    /// <summary>
    /// FS-04 §5.9's <c>automatic</c> and <c>middle</c> axes — the OPEN-6 probe input, and the only
    /// committed workbook whose x14 data bars desktop Excel has actually rendered.
    /// </summary>
    /// <remarks>
    /// Read by <c>DataBarExportTests</c>, which compares §5.9's axis with what the export measured for
    /// these very bytes.
    /// </remarks>
    internal const string DataBarAutomaticAxis = "CF/open-6-data-bar-automatic-axis";

    /// <summary>
    /// FS-04 §5.9's <c>Border</c> bullet and OPEN-11's absent <c>x14:negativeBorderColor</c>, which
    /// is drawn as Excel draws it.
    /// </summary>
    internal const string NegativeBorderColorAbsent = "CF/open-11-negative-border-color-absent";

    /// <summary>The sheet both x14 probe workbooks declare.</summary>
    internal const string DataBarProbeSheet = "Probe";

    /// <summary>FS-04 §3 — priority, <c>stopIfTrue</c>, one-per-kind, missing dxf, merged anchor.</summary>
    internal const string PriorityStop = "CF/priority-stop";

    /// <summary>The sheet <see cref="PriorityStop"/> declares.</summary>
    internal const string PriorityStopSheet = "Rules";

    /// <summary>FS-04 §5.3 — the four blank/error rule types.</summary>
    internal const string BlanksErrors = "CF/blanks-errors";

    /// <summary>The sheet <see cref="BlanksErrors"/> declares.</summary>
    internal const string BlanksErrorsSheet = "Cells";

    /// <summary>FS-04 §5.2 — the four text rule types, the fold, the General derivation, the empty needle.</summary>
    internal const string TextRules = "CF/text-rules";

    /// <summary>The sheet <see cref="TextRules"/> declares.</summary>
    internal const string TextRulesSheet = "Text";

    /// <summary>FS-04 §5.4 — <c>duplicateValues</c>/<c>uniqueValues</c> over a two-range union.</summary>
    internal const string DupUnique = "CF/dup-unique";

    /// <summary>The sheet <see cref="DupUnique"/> declares.</summary>
    internal const string DupUniqueSheet = "Dups";

    /// <summary>FS-04 §5 — an <c>expression</c> rule, detected and reported.</summary>
    internal const string ExpressionDetect = "CF/expression-detect";

    /// <summary>The sheet <see cref="ExpressionDetect"/> declares.</summary>
    internal const string ExpressionDetectSheet = "Expr";

    /// <summary>
    /// FS-04 §5.11's Refusal paragraph — one <c>expression</c> rule per cause on FS-11 §3.3's
    /// preflight list, each over its own row, under the evaluable rule and the ordinary control.
    /// </summary>
    internal const string ExpressionRefused = "CF/expression-refused";

    /// <summary>The sheet both of <see cref="ExpressionRefused"/>'s workbooks declare.</summary>
    internal const string ExpressionRefusedSheet = "Refused";

    /// <summary>
    /// <see cref="ExpressionRefused"/>'s second workbook — the four causes desktop Excel will not
    /// load, kept out of <c>input.xlsx</c> so the ledger's verdict on the other eight is a verdict
    /// about them. Which four, and the run that measured it, are in the fixture's README.
    /// </summary>
    internal const string ExpressionRefusedExcelRefusedFile = "excel-refused.xlsx";

    /// <summary>
    /// FS-04 §5.11 over a real Gantt template — a today line, weekend shading and a bar rule at a
    /// pinned reference date, plus a rule over two areas. Excel-authored, and
    /// its helper block carries Excel's own value for every (rule, cell) pair the three rules cover.
    /// </summary>
    internal const string ExpressionGantt = "CF/expression-gantt";

    /// <summary>The sheet <see cref="ExpressionGantt"/> declares.</summary>
    internal const string ExpressionGanttSheet = "Gantt";

    /// <summary>
    /// FS-04 §5.11's <b>Defined names</b> paragraph — a workbook-scoped <c>today = TODAY()</c>, a
    /// computed <c>cellIs</c> operand, a sheet-scoped name shadowing the workbook-scoped one, and a
    /// name no formatting profile admits. Excel-authored, with a helper cell per evaluable rule.
    /// </summary>
    internal const string DefinedNameToday = "CF/defined-name-today";

    /// <summary>The sheet <see cref="DefinedNameToday"/> declares first — the workbook-scoped side.</summary>
    internal const string DefinedNameTodaySheet = "Sheet1";

    /// <summary>The second sheet of <see cref="DefinedNameToday"/> — the sheet-scoped side.</summary>
    internal const string DefinedNameTodayShadowSheet = "Sheet2";

    /// <summary>FS-04 §Scope — a <c>@pivot="1"</c> block, whose rules are drawn as every other.</summary>
    internal const string PivotDetect = "CF/pivot-detect";

    /// <summary>The sheet <see cref="PivotDetect"/> declares.</summary>
    internal const string PivotDetectSheet = "Pivot";

    /// <summary>FS-04 §5.1 — the eight operators over number, string and boolean literals.</summary>
    internal const string CellIsOperators = "CF/cellis-operators";

    /// <summary>The sheet <see cref="CellIsOperators"/> declares.</summary>
    internal const string CellIsOperatorsSheet = "Ops";

    /// <summary>FS-04 §5.1 — cell-reference operands: the Δ shift, the four `$` shapes, the wrap.</summary>
    internal const string CellIsCellRef = "CF/cellis-cellref";

    /// <summary>The sheet <see cref="CellIsCellRef"/> declares.</summary>
    internal const string CellIsCellRefSheet = "Refs";

    /// <summary>
    /// The second workbook of <see cref="CellIsCellRef"/>, holding §5.1's row wrap.
    /// </summary>
    /// <remarks>
    /// Its own file because a sheet prints as far as its last cell: one holding both the column wrap's
    /// cell at XFD and the row wrap's at row 1 048 576 asks for tens of millions of pages, which
    /// FS-12 §5 refuses. Neither bound can be given up — §5.1 states both.
    /// </remarks>
    internal const string CellIsRowWrapFile = "row-wrap.xlsx";

    /// <summary>FS-04 §5.1 — the mixed-class and blank-coercion matrix.</summary>
    internal const string CellIsMixedTypes = "CF/cellis-mixed-types";

    /// <summary>The sheet <see cref="CellIsMixedTypes"/> declares.</summary>
    internal const string CellIsMixedTypesSheet = "Mixed";

    /// <summary>
    /// FS-04 §5.1's **computed operands** — absolute and relative arithmetic, the clock binding, a
    /// Boolean-valued operand, a sheet-qualified reference, <c>between</c> with one literal and one
    /// computed operand, and one operand the formatting profile refuses.
    /// </summary>
    internal const string CellIsComputed = "CF/cellis-computed";

    /// <summary>The sheet <see cref="CellIsComputed"/>'s rules live on.</summary>
    internal const string CellIsComputedSheet = "Computed";

    /// <summary>
    /// The second sheet <see cref="CellIsComputed"/> declares — one of the two CF fixtures that
    /// declare one, <see cref="DefinedNameToday"/> being the other. §5.1's sheet-qualified operand
    /// names a sheet, and a workbook stating one sheet would give it nothing to name.
    /// </summary>
    internal const string CellIsComputedSecondSheet = "Sheet2";

    /// <summary>
    /// FS-04 §5.7's <b>R</b> for <see cref="CellIsComputed"/>: <b>2026-09-11</b>, whose 1900-system
    /// serial is 46276 — so <c>TODAY()+7</c> is 46283, the value its helper block records as
    /// <c>DATE(2026,9,18)</c>.
    /// </summary>
    /// <remarks>
    /// Restated here rather than shared with the generator, which is <c>internal</c> to its own
    /// assembly, and stated as a literal rather than derived from anything — the whole point is that
    /// R is pinned. §5.7 resolves R from the run's options, so it is not in the workbook.
    /// </remarks>
    internal static DateOnly CellIsComputedReference { get; } = new(2026, 9, 11);

    /// <summary>Excel's 1900-system serial for <c>DATE(2026,9,18)</c>, the reference date plus seven.</summary>
    internal const int CellIsComputedTodayPlusSeven = 46283;

    /// <summary>
    /// FS-04 §4's <c>formula</c> cfvo on each of the three rule types that reads a threshold, the
    /// x14 <c>xm:f</c> twin Excel writes beside the classic carrier, and Open 44's relative
    /// reference.
    /// </summary>
    internal const string CfvoFormula = "CF/cfvo-formula";

    /// <summary>The sheet <see cref="CfvoFormula"/> declares.</summary>
    internal const string CfvoFormulaSheet = "Thresholds";

    /// <summary>
    /// FS-04 Open 13's probe input — a classic <c>dataBar</c> twinned to an <c>x14:dataBar</c>
    /// stating <c>autoMin</c>/<c>autoMax</c>, and a second sheet carrying the same row's
    /// <c>xm:f</c> shape.
    /// </summary>
    /// <remarks>
    /// Deliberately <b>not</b> in <see cref="All"/>: it is a probe input, so this module asserts
    /// nothing about what Rendlio draws for it. Its markup is pinned in
    /// <c>CfProbeFixtureTests</c>, where its generator lives.
    /// </remarks>
    internal const string X14CfvoTwin = "CF/open-13-x14-cfvo-twin";

    /// <summary>FS-04 §5.7 — all ten <c>timePeriod</c> windows against a pinned reference date.</summary>
    internal const string TimePeriod = "CF/time-period";

    /// <summary>The sheet <see cref="TimePeriod"/> declares.</summary>
    internal const string TimePeriodSheet = "Dates";

    /// <summary>
    /// FS-04 §5.5 — <c>top10</c>'s two <c>k</c> branches, both sort directions, the ties beyond
    /// <c>k</c>, the degenerate <c>k</c>s, and OPEN-26's rule that states no <c>@rank</c>.
    /// </summary>
    internal const string Top10Variants = "CF/top10-variants";

    /// <summary>The sheet <see cref="Top10Variants"/> declares.</summary>
    internal const string Top10VariantsSheet = "Ranks";

    /// <summary>
    /// FS-04 §5.6 — <c>aboveAverage</c>'s four attribute variants, <c>@stdDev</c> 1–3 on both
    /// sides, a domain of one number and one of none, and the values Excel was asked about.
    /// </summary>
    internal const string AboveAverage = "CF/above-average";

    /// <summary>The sheet <see cref="AboveAverage"/> declares.</summary>
    internal const string AboveAverageSheet = "Averages";

    /// <summary>
    /// FS-04 §5.8 — 2- and 3-colour scales over all six <c>cfvo</c> types, the monotone clamp in
    /// both directions, the degenerate all-equal domain, and the classes that take no fill.
    /// </summary>
    internal const string ColorScale = "CF/color-scale";

    /// <summary>The sheet <see cref="ColorScale"/> declares.</summary>
    internal const string ColorScaleSheet = "Scale";

    /// <summary>
    /// FS-04 §5.7's <b>R</b> for <see cref="TimePeriod"/>: <b>2024-01-17</b>, a Wednesday.
    /// </summary>
    /// <remarks>
    /// <para>Restated here rather than shared with the generator, which is <c>internal</c> to its own
    /// assembly — and stated as a literal rather than derived from anything, because the whole point
    /// of the fixture is that R is pinned. §5.7 resolves R from the run's options, so it is not in
    /// the workbook: every test that reads this fixture passes it in, and a test that forgot to
    /// would silently be asserting against <see cref="CfReferenceDate.DeterministicReferenceDate"/>.</para>
    /// <para>Its three properties, and why each one is load-bearing, are in the fixture's README and
    /// in the generator's own remarks.</para>
    /// </remarks>
    internal static DateOnly TimePeriodReference { get; } = new(2024, 1, 17);

    /// <summary>
    /// FS-04 §6 — facet values, composition over a loud base style, the <c>numFmt</c> facet, a
    /// gradient dxf (W2511) and dxf content outside the facets (W2510).
    /// </summary>
    internal const string DxfMerge = "CF/dxf-merge";

    /// <summary>The sheet <see cref="DxfMerge"/> declares.</summary>
    internal const string DxfMergeSheet = "Dxf";

    /// <summary>
    /// FS-04 §5.10 — the twenty built-in sets, the threshold walk, <c>@gte</c>, <c>@reverse</c>,
    /// <c>@showValue</c>, and the three rule shapes the section does not apply.
    /// </summary>
    internal const string IconSetsAll = "CF/icon-sets-all";

    /// <summary>The sheet <see cref="IconSetsAll"/> declares.</summary>
    internal const string IconSetsAllSheet = "Icons";

    /// <summary>
    /// The <c>@iconSet</c> of <see cref="IconSetsAll"/>'s W2508 row — a name outside FS-04 §5.10's
    /// table. Restated here rather than shared with the generator, which is <c>internal</c> to its
    /// own assembly.
    /// </summary>
    internal const string UnknownIconSetName = "7Bogus";

    /// <summary>
    /// The sheet a fixture's CF assertions are made against when its caller names none —
    /// <see cref="CellIsComputed"/>'s rule sheet, the sheet with the charts of <see cref="SparklineAxes"/>, and
    /// <see langword="null"/> for every other id.
    /// </summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The sheet name, or <see langword="null"/> to take the workbook's only sheet.</returns>
    /// <remarks>
    /// <para><b>Two fixtures answer non-null</b>, and it is not a convenience: FS-04 §5.1's
    /// sheet-qualified operand names a sheet, and §9.4 has a rule for values that stand on another one, so a
    /// workbook stating one sheet would give them nothing to name. Both are read through the sheet their
    /// rules or charts live on whether or not the caller knows there are two.</para>
    /// <para><b>Three CF workbooks declare a second sheet; one does not default through here.</b>
    /// <see cref="DefinedNameToday"/> declares two as well — a sheet-scoped defined name cannot
    /// exist without a sheet to scope it to — but neither of its sheets is <em>the</em> one to
    /// evaluate: the shadowing across the pair is what that fixture is about, so both are visited
    /// and <see cref="AllSheets"/> names them outright rather than defaulting through here. Every
    /// CF workbook other than those three states exactly one sheet and <c>CfRun</c> asserts so, which
    /// is what keeps a second appearing by accident from silently making an assertion about an
    /// arbitrary half of a workbook.</para>
    /// <para>Read by <c>CfRun.Of</c> as the default, so the whole-set walks —
    /// <c>CfEvaluatorTests</c> and <c>CfCompositionCultureInvarianceTests</c> —
    /// evaluate this fixture's rule sheet without each of them having to know it has two.</para>
    /// </remarks>
    internal static string? EvaluatedSheetOf(string fixture) =>
        string.Equals(fixture, CellIsComputed, StringComparison.Ordinal) ? CellIsComputedSheet
        : string.Equals(fixture, SparklineAxes, StringComparison.Ordinal) ? SparklineAxesSheet
        : null;

    /// <summary>Every fixture FS-04's evaluation front asserts against.</summary>
    internal static IReadOnlyList<string> All =>
    [
        DataBarClassic,
        DataBarClassicDefaults,
        DataBarX14,
        DataBarAutomaticAxis,
        NegativeBorderColorAbsent,
        PriorityStop,
        BlanksErrors,
        TextRules,
        DupUnique,
        ExpressionDetect,
        ExpressionRefused,
        ExpressionGantt,
        DefinedNameToday,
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
    ];

    /// <summary>Every (fixture, sheet) pair a sweep that actually <em>evaluates</em> has to visit.</summary>
    /// <remarks>
    /// <para><see cref="All"/> is a list of fixture ids, and every entry of it but <b>two</b>
    /// declares a single sheet — which is what <c>CfRun.Of</c>'s one-sheet guard is for.
    /// <see cref="DefinedNameToday"/> declares two, because a sheet-scoped defined name cannot exist
    /// without a sheet to scope it to, and <see cref="CellIsComputed"/> declares two, because FS-04
    /// §5.1's sheet-qualified operand has to have a sheet to name; a sweep that iterates
    /// <see cref="All"/> and evaluates each id reaches one of their two sheets at best and trips
    /// that guard at worst. This is the unit such a sweep iterates: the fixture id, and the sheet to
    /// evaluate.</para>
    /// <para><b><see langword="null"/> here does not mean "the only sheet there is".</b> It means
    /// "not named at this level", and <c>CfRun.Of</c> resolves it through
    /// <see cref="EvaluatedSheetOf"/> — which answers <see cref="CellIsComputedSheet"/> for
    /// <see cref="CellIsComputed"/> and <see langword="null"/> for every other id, so the one-sheet
    /// guard still does its job for all of them. <see cref="DefinedNameToday"/> is the one fixture
    /// named outright here, and named twice, because both of its sheets have to be visited.</para>
    /// <para>A sweep that only reads a fixture's files (its README, its ledger row) wants
    /// <see cref="All"/> instead; a directory has one of each however many sheets it holds.</para>
    /// </remarks>
    internal static IReadOnlyList<(string Fixture, string? Sheet)> AllSheets =>
    [
        .. All.Select(static fixture => fixture == DefinedNameToday
            ? (fixture, (string?)DefinedNameTodaySheet)
            : (fixture, (string?)null)),
        (DefinedNameToday, DefinedNameTodayShadowSheet),
    ];
}
