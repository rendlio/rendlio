using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>What one CF fixture's parse-then-evaluate produced.</summary>
/// <param name="Sheet">The sheet, as FS-01 §4.1 built it.</param>
/// <param name="Styles">The workbook's style table, which the <c>@dxfId</c>s address.</param>
/// <param name="Graph">
/// The package's FS-01 §2.2 part graph, for a fixture whose subject includes a part this runner
/// does not itself report — <see langword="null"/> for a result assembled from a synthetic
/// <see cref="Sheet"/>, which has no package behind it and so no graph to have.
/// </param>
/// <param name="Evaluator">The FS-04 §3 evaluator over that sheet.</param>
/// <param name="Report">
/// The compat report, sealed in <see cref="ReportMode.Diagnose"/> so
/// <see cref="FeatureStatus.Rendered"/> entries survive the FS-09 §3 convert-mode filter.
/// </param>
/// <param name="Builder">
/// The accumulator <see cref="Report"/> was sealed from, still open.
/// </param>
/// <remarks>
/// <para><see cref="Report"/> is sealed at the end of the parse-and-collect, so it holds everything a
/// rule decides on its own and nothing any cell decided. FS-04 §8's two per-cell caps are recorded
/// while cells are being evaluated, which is <em>after</em> that seal — so a test that drives cells
/// re-seals through <see cref="Resealed"/> rather than reading <see cref="Report"/>, which would
/// show it the report as it stood before the sweep.</para>
/// <para><b>And it holds nothing FS-01 §2.2's detect-only stage decides</b>, because
/// <see cref="CfRun.Of(byte[], ResourceLimits, ICfTwinMerge?, DateOnly?, string?, ICfExpressionEvaluator?)"/>
/// does not run that stage:
/// <c>DetectOnlyParts.Report</c> has one caller in the engine (<c>WorkbookLoading</c>) and this
/// runner stops at the worksheet. A fixture that carries a detect-only part and means something by
/// it reaches those rows through <see cref="DetectOnly"/>, which is the same call the engine makes,
/// over the same builder.</para>
/// </remarks>
internal sealed record CfRunResult(
    Sheet Sheet,
    StyleTable Styles,
    OpcPartGraph? Graph,
    CfEvaluator Evaluator,
    CompatibilityReport Report,
    ReportBuilder Builder)
{
    /// <summary>Whether <see cref="DetectOnly"/> has already run the stage over <see cref="Graph"/>.</summary>
    private bool _detected;

    /// <summary>
    /// Runs FS-01 §2.2's detect-only stage over this package and re-seals — the rows a CF fixture's
    /// own parts earn, which <see cref="Report"/> does not carry.
    /// </summary>
    /// <returns>The re-sealed report, detect-only rows included.</returns>
    /// <exception cref="InvalidOperationException">
    /// The result was assembled from a synthetic sheet, so there is no package to walk.
    /// </exception>
    /// <remarks>
    /// <c>DetectOnlyParts.Report</c> is idempotent per part but <b>not</b> per call — both of
    /// its guards are method-locals, so a second call over one graph doubles every entry, which
    /// is why the engine's pipeline calls it once. The latch below is what makes a second call
    /// here safe: the stage runs at most once per result, and every call after the first only
    /// re-seals. Re-reading the report without running anything is <see cref="Resealed"/>.
    /// </remarks>
    internal CompatibilityReport DetectOnly()
    {
        OpcPartGraph graph = Graph ?? throw new InvalidOperationException(
            "This result was built from a synthetic sheet and has no part graph.");

        if (!_detected)
        {
            _detected = true;
            DetectOnlyParts.Report(graph, Builder);
        }

        return Resealed();
    }

    /// <summary>The report as it stands now — everything recorded since the run was built.</summary>
    /// <returns>The re-sealed report.</returns>
    internal CompatibilityReport Resealed() => CfRun.Seal(Builder);

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    internal IReadOnlyList<FeatureEntry> Features => Report.Features;

    /// <summary>The sheet's rules in FS-04 §3 step 2's order.</summary>
    internal IReadOnlyList<CfRule> Rules => Evaluator.Rules;

    /// <summary>Resolved facets for one A1 address of the fixture's single sheet.</summary>
    internal CfResolvedFacets At(string reference) => Evaluator.Evaluate(A1.Parse(reference));

    /// <summary>The priorities of the rules that matched a cell, in the order they matched.</summary>
    internal IReadOnlyList<int> MatchedPriorities(string reference) =>
        [.. At(reference).Matched.Select(static rule => rule.Priority)];

    /// <summary>The facets claimed for a cell, paired with the priority that claimed each.</summary>
    internal IReadOnlyList<(CfFacet Facet, int Priority)> ClaimedBy(string reference) =>
        [.. At(reference).Claims.Select(static claim => (claim.Facet, claim.Priority))];

    /// <summary>
    /// The cell's own values for FS-04 §6's facets, before conditional formatting — its
    /// style index selected by FS-01 §6.2's own rule rather than read off the cell's <c>@s</c>.
    /// </summary>
    internal CfCellFormat BaseAt(string reference)
    {
        CellRef at = A1.Parse(reference);
        Row row = Sheet.Rows.Single(candidate => candidate.Index1 == at.Row1);
        Cell cell = row.Cells.Single(candidate => candidate.Ref == at);
        return CfComposition.Base(Styles, StyleTable.StyleIndexFor(cell, row, Sheet.Columns));
    }

    /// <summary>§6 step 3 for one cell: the claims of <see cref="At"/> over the base of <see cref="BaseAt"/>.</summary>
    internal CfCellFormat ComposedAt(string reference) =>
        CfComposition.Compose(At(reference), BaseAt(reference), Styles);

    /// <summary>
    /// FS-04 §5.8's interpolated colour for a cell, or <see langword="null"/> when no colour scale
    /// filled it.
    /// </summary>
    /// <param name="reference">The A1 address.</param>
    /// <returns>The colour, or <see langword="null"/>.</returns>
    /// <remarks>
    /// Null covers two different states on purpose — no <c>fill</c> claim at all, and a
    /// <c>fill</c> claimed from a dxf — because §5.8's own question is only whether the scale
    /// filled the cell. A test that needs to tell the two apart reads the claim itself.
    /// </remarks>
    internal Rgba? ScaleFill(string reference) => At(reference).Claim(CfFacet.Fill)?.ScaleFill;

    internal int Count(string code) =>
        Warnings.Count(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));

    /// <summary>The one warning carrying a code, failing the test when there is not exactly one.</summary>
    internal ReportWarning Warning(string code) =>
        Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>The feature entry for one id and status, failing the test when it is absent.</summary>
    internal FeatureEntry Feature(string id, FeatureStatus status) =>
        Features.Where(entry =>
                string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();

    internal bool HasFeature(string id, FeatureStatus status) =>
        Features.Any(entry =>
            string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status);
}

/// <summary>
/// Parses a committed CF fixture through the real FS-01 front and hands the sheet to FS-04 §3.
/// </summary>
/// <remarks>
/// <para>The stages are the engine's, in the engine's order (FS-00 §3): walk the container, build
/// the part graph, read the workbook, the theme, the styles and the shared strings, then stream the
/// worksheet. Nothing is hand-built — a <see cref="Sheet"/> assembled in a test would assert FS-04
/// against a model FS-01 never produced, which is the one thing a fixture exists to rule out.</para>
/// <para>A fixture of one sheet is read through its only worksheet part, under a guard that it is
/// the only one; a fixture of more names the sheet it wants, and <c>Of</c> then follows the
/// <c>r:id</c> that <c>&lt;sheet&gt;</c> binds rather than pairing by position. That second path is
/// what makes <c>CF/defined-name-today</c> readable here at all, and the positional shortcut it
/// defeats is the one <c>LayoutFixtureRun</c>, <c>Rendlio.Ooxml.Tests</c>' <c>WorksheetRun</c> and
/// <c>Rendlio.Harness.Cli.Tests</c>' <c>LayoutProbeGeometryTests.Read</c> all take, for the reason
/// FS-01 §4.1 gives: <see cref="Sheet"/> has no member for that <c>r:id</c>.</para>
/// </remarks>
internal static class CfRun
{
    /// <summary>
    /// The message tables a run of these fixtures composes: FS-12's guards, FS-01's parse and
    /// style codes, FS-02's (FS-01 §6.3 can raise W2103 on ordinary input) and FS-04's own.
    /// </summary>
    internal static WarningMessageTable Messages { get; } = SecurityWarnings.Messages
        .Combine(ParseWarnings.Messages)
        .Combine(NumberFormatMessages.Messages)
        .Combine(CfWarnings.Messages);

    /// <summary>
    /// The FS-04 §5.7 context a test that is not about <c>timePeriod</c> evaluates under: the
    /// reference date a <c>--deterministic</c> run resolves to, and the 1900 date system every
    /// committed CF workbook declares by saying nothing.
    /// </summary>
    /// <remarks>
    /// Shared so those tests state it once and none of them has to invent a date; a test that
    /// <em>is</em> about §5.7 pins its own and says which.
    /// </remarks>
    internal static CfEvaluationContext Context { get; } =
        new(CfReferenceDate.DeterministicReferenceDate, DateSystem.Date1900);

    /// <summary>
    /// FS-12 §5's registry as an unconfigured run resolves it — the table's Default column, with no
    /// environment override and no flag anywhere.
    /// </summary>
    /// <remarks>
    /// FS-04 §8's three caps ride on this record, so every evaluator built here is built against
    /// the published caps. A test that <em>is</em> about §8 states its own (<c>Limits with { … }</c>)
    /// and says which cap it moved; every other test states this one, and none of them invents a
    /// number.
    /// </remarks>
    internal static ResourceLimits Limits => ResourceLimits.Defaults;

    /// <summary>Parses a fixture and builds its evaluator.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="twinMerge">FS-04 §1's pre-pass; <see cref="CfTwinMerge"/> when omitted.</param>
    /// <param name="file">
    /// The workbook inside the fixture's directory. <c>input.xlsx</c> for all but
    /// <c>CF/cellis-cellref</c>, which holds a second one because a sheet with both of §5.1's
    /// wraps would print tens of millions of pages.
    /// </param>
    /// <param name="referenceDate">
    /// FS-04 §5.7's <b>R</b>. Omitted takes <see cref="CfReferenceDate.DeterministicReferenceDate"/>, which is
    /// what §5.7 gives a <c>--deterministic</c> run — the mode this runner's envelope already
    /// declares. Only the <c>timePeriod</c> fixture cares, and it states its own.
    /// </param>
    /// <param name="sheetName">
    /// The sheet to evaluate. Omitted takes <see cref="CfFixtureNames.EvaluatedSheetOf"/>'s answer
    /// for the fixture, which is <see langword="null"/> for every workbook whose callers want its
    /// only sheet and the rule sheet's name for <c>CF/cellis-computed</c> — so a caller that does
    /// not care gets the right sheet, a workbook that grew a second one by accident still fails,
    /// and <c>CF/defined-name-today</c>, whose tests each name the sheet they mean, is unaffected.
    /// </param>
    /// <param name="expressions">
    /// FS-04 §5.11's engine seam (FS-11 §2.7); omitted is §2.7 (g) case 1. See the overload below.
    /// </param>
    /// <returns>The outcome.</returns>
    internal static CfRunResult Of(
        string fixture,
        ICfTwinMerge? twinMerge = null,
        string file = "input.xlsx",
        DateOnly? referenceDate = null,
        string? sheetName = null,
        ICfExpressionEvaluator? expressions = null) =>
        Of(
            File.ReadAllBytes(LayoutRepoPaths.FixtureFile(fixture, file)),
            Limits,
            twinMerge,
            referenceDate,
            sheetName ?? CfFixtureNames.EvaluatedSheetOf(fixture),
            expressions);

    /// <summary>
    /// Parses a workbook this assembly holds in memory and builds its evaluator — the entry point
    /// FS-04 §8's generated cap fixtures take.
    /// </summary>
    /// <param name="container">The <c>.xlsx</c> bytes.</param>
    /// <param name="limits">
    /// The FS-12 §5 registry for the run. <see cref="Limits"/> is the published table; a §8 test
    /// hands in that record with one cap moved, which is how "raise the cap and the same file
    /// converts" is asserted without a process environment.
    /// </param>
    /// <param name="twinMerge">FS-04 §1's pre-pass; <see cref="CfTwinMerge"/> when omitted.</param>
    /// <param name="referenceDate">FS-04 §5.7's <b>R</b>; see the overload above.</param>
    /// <param name="sheetName">The sheet to evaluate; see the overload above.</param>
    /// <param name="expressions">
    /// FS-04 §5.11's engine seam (FS-11 §2.7). Omitted is §2.7 (g) case 1 — no engine — which is
    /// what every fixture whose subject is the refusal states. It is the same <em>disposition</em>
    /// the real conversion path reaches on a build carrying no shim and not the same
    /// <c>{detail}</c>: since RE-1460 that path composes FS-11 §4's adapter and reports what its
    /// probe looked for, where omitting the seam here reports that nothing was composed at all. A
    /// test whose subject is an evaluated condition injects
    /// <see cref="CfFakeExpressionEvaluator"/>.
    /// </param>
    /// <returns>The outcome.</returns>
    /// <remarks>
    /// The same stages in the same order as the committed-fixture path, off a
    /// <see cref="MemoryStream"/> rather than a file: a generated fixture has no bytes in the tree
    /// (its <c>gen.json</c> is the fixture), and writing one to a temp file to read it straight
    /// back would add a failure mode the assertion is not about. <b>The container guards are the
    /// real ones</b> — a cap fixture that tripped an FS-12 §5 limit on the way in would never reach
    /// FS-04 §8, and this is what makes that visible rather than assumed.
    /// </remarks>
    internal static CfRunResult Of(
        byte[] container,
        ResourceLimits limits,
        ICfTwinMerge? twinMerge = null,
        DateOnly? referenceDate = null,
        string? sheetName = null,
        ICfExpressionEvaluator? expressions = null)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(limits);

        var builder = new ReportBuilder(Messages);

        using var governor = new ResourceGovernor(limits, CancellationToken.None);
        using var bytes = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(bytes, governor);

        var graph = OpcPartGraph.Build(package, governor, builder);
        WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, builder);
        WorkbookModel workbook = read.Workbook;
        ResolvedTheme theme = ThemeReader.Read(package, graph, governor, builder, read.DefaultThemeVersion);
        StyleTable styles = StyleTableReader.Read(package, graph, governor, builder, theme);

        var strings = new RichTextReader(builder, theme, IndexedPalette.Default);
        IReadOnlyList<RichText> table = SharedStringReader.Read(package, graph, governor, builder, strings);

        // A caller that named no sheet gets CfFixtureNames.EvaluatedSheetOf's answer, which is
        // null for every fixture read through its only sheet and so keeps the one-sheet rule as a
        // guard: one that grew a second sheet by accident fails here rather than being evaluated
        // on whichever part came first. A sheet that IS named — by the caller, or by
        // EvaluatedSheetOf on its behalf — belongs to a fixture whose second sheet is the point.
        // CF/defined-name-today's sheet-scoped `today` cannot exist without a second sheet to
        // scope it to, and CF/cellis-computed's `=Sheet2!$A$1` operand cannot exist without a
        // second sheet to reference.
        //
        // Named, and never positional. LayoutFixtureRun, Rendlio.Ooxml.Tests' WorksheetRun and
        // Rendlio.Harness.Cli.Tests' LayoutProbeGeometryTests.Read each pair the n-th sheet with the
        // n-th worksheet relationship, which is sound while a workbook's `sheets` order and its
        // worksheet relationships agree — true of every generator-written package in this tree and
        // false of this one, which desktop Excel saved. Of this one: no rule about Excel's saves as
        // a class is stated here, and none has been measured.
        // Measured on CF/defined-name-today: its `sheets` element states Sheet1=rId1 then
        // Sheet2=rId2, and Excel's own `xl/_rels/workbook.xml.rels` lists rId2 BEFORE rId1 — so the
        // positional pairing evaluates each sheet's rules against the other sheet's cells,
        // silently, with the sheet name in the report still reading right. The r:id is followed
        // here instead; LayoutFixtureRun's own remarks name this fixture as the exception its
        // pairing gets wrong, and FixtureWorksheetOrderTests holds that it is still the only
        // committed fixture whose two orders differ.
        Sheet declared;
        OpcPart part;
        if (sheetName is null)
        {
            part = graph.OfRole(PartRole.Worksheet)
                .Select(static entry => entry.Part)
                .OfType<OpcPart>()
                .ToList()
                .ShouldHaveSingleItem();
            declared = workbook.Sheets.ToList().ShouldHaveSingleItem();
        }
        else
        {
            declared = workbook.Sheets.Single(candidate =>
                string.Equals(candidate.Name, sheetName, StringComparison.Ordinal));

            string relationship = WorksheetRelationshipId(container, sheetName);
            part = graph.OfRole(PartRole.Worksheet)
                .Where(entry => string.Equals(entry.RelationshipId, relationship, StringComparison.Ordinal))
                .Select(static entry => entry.Part)
                .OfType<OpcPart>()
                .ToList()
                .ShouldHaveSingleItem();
        }

        Sheet sheet = WorksheetReader.Read(
            package,
            graph,
            governor,
            builder,
            UsedRangeBudget.For(limits),
            declared,
            part,
            theme,
            palette: null,
            table,
            strings,
            workbook.DateSystem);

        // §5.7's context: the reference date the caller pinned, and the date system the workbook
        // itself declares — read off WorkbookModel rather than assumed, so a 1904 fixture would be
        // evaluated as one.
        var context = new CfEvaluationContext(
            referenceDate ?? CfReferenceDate.DeterministicReferenceDate,
            workbook.DateSystem);

        var evaluator = CfEvaluator.Create(sheet, styles, builder, context, limits, twinMerge, expressions);
        return new CfRunResult(sheet, styles, graph, evaluator, builder.Build(Envelope(container)), builder);
    }

    /// <summary>The relationship id <c>xl/workbook.xml</c> binds one sheet name to.</summary>
    /// <param name="container">The <c>.xlsx</c> bytes.</param>
    /// <param name="sheetName">The sheet as <c>workbook.xml</c> spells it.</param>
    /// <returns>The <c>r:id</c> of that sheet's worksheet relationship.</returns>
    /// <remarks>
    /// Read straight out of the container rather than off <see cref="WorkbookModel"/>, because
    /// FS-01 §4.1's <see cref="Sheet"/> has no member for the <c>r:id</c> — the engine never needs
    /// one, and a test that has to name a sheet does. Only the id is read here; the
    /// <em>worksheet</em> part it names is still located by <b>role</b> through the graph, as
    /// FS-01 §2 requires. The workbook part is the one convention this helper does lean on —
    /// <c>xl/workbook.xml</c>, which every Excel and generator save in this tree writes, and the
    /// throw below names it when it misses.
    /// </remarks>
    private static string WorksheetRelationshipId(byte[] container, string sheetName)
    {
        using var bytes = new MemoryStream(container, writable: false);
        using var archive = new ZipArchive(bytes, ZipArchiveMode.Read);

        ZipArchiveEntry entry = archive.GetEntry("xl/workbook.xml")
            ?? throw new InvalidOperationException("the fixture carries no xl/workbook.xml");

        using Stream content = entry.Open();
        XNamespace relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        return XElement.Load(content)
            .Descendants()
            .Where(element => element.Name.LocalName == "sheet"
                && string.Equals((string?)element.Attribute("name"), sheetName, StringComparison.Ordinal))
            .Select(element => (string?)element.Attribute(relationships + "id"))
            .OfType<string>()
            .ToList()
            .ShouldHaveSingleItem();
    }

    /// <summary>
    /// Seals a builder no fixture filled — for a test that calls one stage of the front directly
    /// and wants the warnings it recorded, in the order <see cref="ReportBuilder"/> publishes them.
    /// </summary>
    /// <param name="report">The accumulator.</param>
    /// <returns>The sealed report.</returns>
    internal static CompatibilityReport Seal(ReportBuilder report) => report.Build(new ReportEnvelope(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.xlsx"),
        new JsonObject(),
        ReportMode.Diagnose,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        TerminalCondition.None));

    private static ReportEnvelope Envelope(byte[] container) => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(
            Convert.ToHexString(SHA256.HashData(container)).ToLowerInvariant(),
            container.Length,
            "input.xlsx"),
        new JsonObject { ["deterministic"] = true },

        // Diagnose, so FS-09 §3's convert-mode filter does not drop `rendered` entries a later
        // child of the FS-04 front may add. Same envelope choice as WorksheetRun's, for the same
        // reason.
        ReportMode.Diagnose,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        TerminalCondition.None);
}

/// <summary>Parsing an A1 address, so an assertion can say <c>"B7"</c> and not two ints.</summary>
internal static class A1
{
    /// <summary>The address an A1 reference names.</summary>
    /// <param name="reference">Column letters then a row number, e.g. <c>AA12</c>.</param>
    /// <returns>The address.</returns>
    /// <exception cref="FormatException">The text is not a bare A1 reference.</exception>
    internal static CellRef Parse(string reference)
    {
        int at = 0;
        int column = 0;
        while (at < reference.Length && char.IsAsciiLetterUpper(reference[at]))
        {
            column = (column * 26) + (reference[at] - 'A' + 1);
            at++;
        }

        if (at == 0 || at == reference.Length)
        {
            throw new FormatException($"'{reference}' is not an A1 reference.");
        }

        return new CellRef(int.Parse(reference[at..], System.Globalization.CultureInfo.InvariantCulture), column);
    }
}
