using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>What one run of <see cref="LayoutEngine"/> over a committed LAY fixture produced.</summary>
/// <param name="Parse">The parse the engine ran over: the model, the style table, FS-01's own report.</param>
/// <param name="Result">The engine's output — the IR and the page maps.</param>
/// <param name="Report">
/// The layout stage's report, sealed in <see cref="ReportMode.Diagnose"/> over a builder that saw
/// nothing but the layout — and the FS-06 stage it shaped through, which writes to the same builder
/// (the parse has its own — <see cref="LayoutFixtureRun"/>'s remarks say why).
/// </param>
/// <param name="Container">The committed bytes, whose digest is <c>meta.sourceSha256</c>.</param>
/// <param name="Usage">
/// FS-06 §11.1's union as the run's shaper accumulated it — <c>TextShaper.Usage</c>, read after the
/// stage has finished and after the shaper was disposed, which is the order a host reads it in
/// (FS-06 OPEN-18). It outlives the disposal because it holds no unmanaged memory; the faces close
/// and the union stays readable, which is what lets a conversion subset once at the end.
/// </param>
internal sealed record LayoutEngineRunResult(
    LayoutFixtureRunResult Parse,
    LayoutResult Result,
    CompatibilityReport Report,
    byte[] Container,
    GlyphUsage Usage)
{
    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    /// <summary>
    /// The run's warnings less FS-06 §3's metric substitution, which every LAY fixture raises exactly
    /// once now that §8's cell pass resolves fonts.
    /// </summary>
    /// <remarks>
    /// Every fixture declares Calibri, which is not bundled and which FS-06 §3's table maps to the
    /// bundled Carlito — <see cref="LayoutEngineRun.NormalFace"/> is that same pair. So one W5002
    /// <c>info</c> is the honest floor of any layout run over these workbooks, and a §4–§6 test that
    /// means "this fixture raises no warning of its own" says so through this. The exclusion is
    /// exactly one code: a W5001, a W5003 or any other FS-06 notice still fails such a test, because
    /// those would mean the fixture's fonts stopped resolving the way it was authored to.
    /// </remarks>
    internal IReadOnlyList<ReportWarning> WarningsBeyondMetricSubstitution =>
        [.. Warnings.Where(warning => !string.Equals(warning.Code, TextWarnings.MetricCompatibleSubstitution, StringComparison.Ordinal))];

    /// <summary>The one W5002 every LAY fixture's Calibri produces, failing when it is not exactly one.</summary>
    internal ReportWarning MetricSubstitution => Warning(TextWarnings.MetricCompatibleSubstitution);

    internal IReadOnlyList<FeatureEntry> Features => Report.Features;

    /// <summary>The canonical bytes of the IR (FS-08 §6) — what a golden holds.</summary>
    internal byte[] Canonical => IrJson.WriteUtf8(Result.Ir);

    /// <summary>The page map of one sheet, by name.</summary>
    internal SheetPageMap Map(string sheet) =>
        Result.PageMaps.Single(map => string.Equals(map.SheetName, sheet, StringComparison.Ordinal));

    /// <summary>Every warning carrying a code, in the report's own order.</summary>
    internal IReadOnlyList<ReportWarning> WarningsOf(string code) =>
        [.. Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))];

    /// <summary>The one warning carrying a code, failing the test when there is not exactly one.</summary>
    internal ReportWarning Warning(string code) => WarningsOf(code).ToList().ShouldHaveSingleItem();

    /// <summary>The feature entry for one id and status, failing the test when it is absent.</summary>
    internal FeatureEntry Feature(string id, FeatureStatus status) =>
        Features.Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>Whether any entry names a feature id, at any status.</summary>
    internal bool Mentions(string id) =>
        Features.Any(entry => string.Equals(entry.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// The layout-stage warnings alone — FS-03's W3xxx — with the FS-06 stage's W5xxx left out, for a
    /// fixture whose subject is what §11 decided rather than what shaping its text cost.
    /// </summary>
    internal IReadOnlyList<ReportWarning> LayoutWarnings =>
        [.. Warnings.Where(static warning => warning.Code.StartsWith("W3", StringComparison.Ordinal))];
}

/// <summary>
/// FS-06's two per-conversion objects, built over one <see cref="ReportBuilder"/> the way a host
/// builds them: the resolver first, the shaper over it.
/// </summary>
/// <remarks>
/// Disposable because <see cref="TextShaper"/> is — it holds one open HarfBuzz face per resolved
/// font — so a run that shaped a header releases its unmanaged memory when it is done. The resolver
/// takes <see cref="FontResolverOptions"/>' defaults: no fonts directory, no system fonts, FS-06 §3's
/// table, no sandbox — which is bundled fonts only, and deterministic on every machine.
/// </remarks>
internal sealed class TextStage : IDisposable
{
    private TextStage(ReportBuilder report, Action? checkpoint)
    {
        Report = report;
        Fonts = new FontResolver(new FontResolverOptions(), report);
        Shaper = new TextShaper(Fonts, report) { Checkpoint = checkpoint };
    }

    /// <summary>The FS-06 §1 resolver.</summary>
    internal FontResolver Fonts { get; }

    /// <summary>The FS-06 §6 shaper over it.</summary>
    internal TextShaper Shaper { get; }

    /// <summary>The builder both write to.</summary>
    internal ReportBuilder Report { get; }

    /// <summary>The run's governor, which whatever is painted as pixels asks first.</summary>
    internal ResourceGovernor Governor { get; } = new(ResourceLimits.Defaults, CancellationToken.None);

    /// <summary>Builds the stage over a builder, or over a fresh one carrying every table a layout run can reach.</summary>
    /// <param name="report">The builder, or <see langword="null"/> for a fresh one over <see cref="LayoutEngineRun.Messages"/>.</param>
    /// <param name="checkpoint">What the shaper calls while it shapes (FS-12 §6), or <see langword="null"/>.</param>
    /// <returns>The stage.</returns>
    internal static TextStage Create(ReportBuilder? report = null, Action? checkpoint = null) =>
        new(report ?? new ReportBuilder(LayoutEngineRun.Messages), checkpoint);

    public void Dispose()
    {
        Shaper.Dispose();
        Governor.Dispose();
    }
}

/// <summary>
/// Runs a committed LAY fixture through the real FS-01 front and then through <see cref="LayoutEngine"/>,
/// with the inputs every §6 fixture is stated under.
/// </summary>
/// <remarks>
/// <para>
/// The parse is <see cref="LayoutFixtureRun"/>'s — one runner, so that a second reader of the same
/// bytes cannot drift from the first — and this composes only what the
/// engine adds on top of a parsed workbook: the resolved Normal face (Carlito, the face FS-06 §3
/// substitutes for the Calibri every fixture declares; <see cref="GridFonts.Font"/>), the
/// FS-06 resolver and shaper §11's headers and footers go through, the FS-12 §5 defaults, the
/// deterministic reference date, and a report builder of the engine's own.
/// </para>
/// <para>
/// <b>Deterministic options, always</b> — unless a test passes its own. The goldens are canonical IR,
/// and FS-08 §3's <c>meta</c> carries <c>deterministic</c>; the engine version is pinned at
/// <c>0.0.0</c> the way every committed IR golden pins it (FS-08 OPEN-4), and the source digest is
/// the fixture's own bytes.
/// </para>
/// </remarks>
internal static class LayoutEngineRun
{
    /// <summary>FS-08 OPEN-4's pin for committed goldens.</summary>
    internal const string EngineVersion = "0.0.0";

    /// <summary>The Normal size every LAY fixture declares, in points.</summary>
    internal const double NormalSizePt = 11.0;

    /// <summary>The options every fixture is laid out under: deterministic, en-US, a fixed date.</summary>
    internal static RenderOptions Options { get; } = new(
        deterministic: true,
        referenceDateTime: new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        culture: CultureSpec.EnUs,
        inputFileName: "input.xlsx");

    /// <summary>The resolved Normal face every fixture is measured with.</summary>
    internal static ResolvedFont NormalFace => GridFonts.Font(requested: "Calibri", used: "Carlito");

    /// <summary>
    /// The five tables a layout run can write to — <see cref="LayoutStageMessages.Messages"/>, which
    /// is where the list and the reason for each of them now live.
    /// </summary>
    /// <remarks>
    /// <b>One source since RE-1073 review round 1.</b> This used to enumerate four fronts here and
    /// <c>LayoutProbe</c> spelled the same four out again — and both were short of FS-01's
    /// <c>ParseWarnings</c>, which <c>CfDxfReport</c> raises W2001 from for a CF <c>dxf</c> whose
    /// <c>numFmt</c> claims an unresolvable id. Two spellings of one table is a table a widening can
    /// reach one of, so the expression moved and this is a pointer at it. The enumeration that used
    /// to be here is deleted rather than corrected: a second list that happens to agree today is the
    /// thing that was wrong, not the number it stopped at.
    /// </remarks>
    internal static WarningMessageTable Messages => LayoutStageMessages.Messages;

    /// <summary>The inputs for one parsed fixture, over an FS-06 stage that reports into <paramref name="text"/>'s builder.</summary>
    /// <param name="parse">The parse.</param>
    /// <param name="container">The committed bytes.</param>
    /// <param name="text">The FS-06 stage.</param>
    /// <param name="chartPainter">
    /// FS-03 §12's layer 7 for a chart frame, or <see langword="null"/> — the default, and what
    /// every golden is written under. RE-1244's painter is <c>Rendlio.Engine</c>'s composition and
    /// not this assembly's, which references no chart module; a golden laid out with one would be a
    /// chart's geometry rather than this seam's. The shape, connector and group arm beside it needs
    /// no seam at all: it is composed on every run.
    /// </param>
    /// <returns>The inputs.</returns>
    internal static LayoutInputs Inputs(
        LayoutFixtureRunResult parse,
        byte[] container,
        TextStage text,
        IChartFramePainter? chartPainter = null) => new(
        parse.Styles,
        NormalFace,
        NormalSizePt,
        text.Fonts,
        text.Shaper,
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate,
        EngineVersion,
        Convert.ToHexString(SHA256.HashData(container)).ToLowerInvariant(),
        Regional: null,
        chartPainter,
        Governor: text.Governor);

    /// <summary>Parses a fixture and lays it out under <see cref="Options"/>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The outcome.</returns>
    internal static LayoutEngineRunResult Layout(string fixture) => Layout(fixture, Options);

    /// <summary>Parses a fixture and lays it out under the given options.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="options">The options — a non-deterministic run, another culture, another file name.</param>
    /// <returns>The outcome.</returns>
    /// <param name="chartPainter">
    /// FS-03 §12's layer 7 for a chart frame, or <see langword="null"/> — the default, and the one
    /// every golden is written under.
    /// </param>
    internal static LayoutEngineRunResult Layout(
        string fixture,
        RenderOptions options,
        IChartFramePainter? chartPainter = null)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        byte[] container = File.ReadAllBytes(LayoutFixtureRun.InputPath(fixture));

        // One builder for the layout and for the FS-06 stage it shapes through — the arrangement a
        // host has — so a header's font substitution and the page it was drawn on are one report.
        var builder = new ReportBuilder(Messages);
        LayoutResult result;
        GlyphUsage usage;
        using (var text = TextStage.Create(builder))
        {
            result = new LayoutEngine(Inputs(parse, container, text, chartPainter))
                .Layout(parse.Workbook, options, builder);

            // FS-06 §11.1's union, off the shaper the host built — the object a conversion hands to
            // FontSubsetter once LAYOUT has returned (OPEN-18). Captured rather than reached for
            // later only because TextStage is what owns the shaper here.
            usage = text.Shaper.Usage;
        }

        return new LayoutEngineRunResult(parse, result, builder.Build(Envelope(container, result)), container, usage);
    }

    /// <summary>Paginates one sheet of a parsed fixture on its own, for slice-level assertions.</summary>
    /// <param name="parse">The parse.</param>
    /// <param name="sheet">The sheet name.</param>
    /// <param name="report">The accumulator, or a fresh one over <see cref="Messages"/>.</param>
    /// <param name="budget">The FS-12 §5 page budget, or a fresh one at the published cap.</param>
    /// <param name="grids">The FS-12 §5 grid budget, or a fresh one at the published cap.</param>
    /// <returns>The sheet's pages.</returns>
    /// <remarks>
    /// <b>FS-03 §3.2 runs, exactly as it does in the engine.</b> Auto row height is settled while
    /// the grid is built and every page slice is cut from the grown heights, so a helper that
    /// skipped it would answer with slices <see cref="Layout(string)"/> never produces — and every
    /// caller here asserts about a committed fixture whose golden the engine wrote. That is why the
    /// FS-06 stage is built here at all: the measurement lays each candidate cell out through §8,
    /// which needs a resolver and a shaper.
    /// </remarks>
    internal static SheetPages Paginate(
        LayoutFixtureRunResult parse,
        string sheet,
        ReportBuilder? report = null,
        PageBudget? budget = null,
        GridBudget? grids = null)
    {
        Sheet target = parse.Workbook.Sheets.Single(candidate => string.Equals(candidate.Name, sheet, StringComparison.Ordinal));
        ReportBuilder builder = report ?? new ReportBuilder(Messages);

        using var text = TextStage.Create(builder);
        using var autoHeight = new AutoHeightCells(
            Inputs(parse, [], text),
            Options.Culture,
            parse.Workbook.DateSystem,
            builder);

        return SheetPaginator.Paginate(
            target,
            parse.Workbook.DefinedNames,
            parse.Styles,
            NormalFace,
            NormalSizePt,
            builder,
            budget ?? PageBudget.For(ResourceLimits.Defaults),
            grids ?? GridBudget.For(ResourceLimits.Defaults),
            autoHeight);
    }

    /// <summary>The committed golden of a fixture, if it has one.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The path of <c>expected.ir.json</c>.</returns>
    internal static string GoldenPath(string fixture) => RepoPaths.FixtureFile(fixture, "expected.ir.json");

    private static ReportEnvelope Envelope(byte[] container, LayoutResult result) => new(
        new EngineInfo(EngineVersion, "1970-01-01"),
        new InputInfo(
            Convert.ToHexString(SHA256.HashData(container)).ToLowerInvariant(),
            container.Length,
            "input.xlsx"),
        new JsonObject { ["deterministic"] = true },
        ReportMode.Diagnose,
        result.PageMaps.Sum(static map => map.PageCount),
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        TerminalCondition.None);
}
