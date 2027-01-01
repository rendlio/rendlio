using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Reads a committed LAY fixture the way the engine will — container guards, part graph, workbook
/// model — and then resolves each of its sheets through FS-03 §5.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two report builders, and that is the point.</b> The parse gets one and the resolution gets
/// another, so an assertion about what §5 contributed cannot be satisfied — or spoiled — by an entry
/// FS-01 recorded for the same workbook. Several of these tests assert <em>silence</em> (§5.5's four
/// ignored attributes, §10's whole list), and a shared accumulator would make every one of them read
/// the parse's faithful entries as their own.
/// </para>
/// <para>
/// The parse is asserted too, but only for what it has to be for the layout claims to mean anything:
/// the model has to have been built, and the fixture has to be ordinary input rather than one whose
/// bytes the guards refused.
/// </para>
/// </remarks>
internal sealed record LayoutFixtureRunResult(
    WorkbookModel Workbook,
    CompatibilityReport ParseReport,
    IReadOnlyList<PageSetupRunResult> Sheets,
    StyleTable Styles,
    ResolvedTheme? Theme)
{
    /// <summary>One sheet's resolution, by the name the workbook gives it.</summary>
    /// <param name="name">The sheet name.</param>
    /// <returns>The outcome.</returns>
    internal PageSetupRunResult Sheet(string name)
    {
        int index = Enumerable.Range(0, Workbook.Sheets.Count)
            .Single(candidate => string.Equals(Workbook.Sheets[candidate].Name, name, StringComparison.Ordinal));

        return Sheets[index];
    }
}

/// <summary>Runs a committed LAY fixture end to end, from container bytes to resolved page setups.</summary>
internal static class LayoutFixtureRun
{
    /// <summary>
    /// The warning tables a run of one of these workbooks can need: FS-12's guards, FS-01's parse and
    /// styles, FS-02's number formats, and FS-03's own. FS-11's is absent because nothing in the
    /// parse can raise a W6xxx — <c>Rendlio.Ooxml</c> does not reference <c>Rendlio.Recalc</c> at all
    /// — and a table carrying a code no code path emits would say nothing.
    /// </summary>
    internal static WarningMessageTable ParseMessages { get; } = SecurityWarnings.Messages
        .Combine(ParseWarnings.Messages)
        .Combine(NumberFormatMessages.Messages);

    /// <summary>The absolute path of a fixture's committed <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The path.</returns>
    internal static string InputPath(string fixture) => Path.Combine(
        RepoPaths.Root,
        "spec",
        "fixtures",
        fixture.Replace('/', Path.DirectorySeparatorChar),
        "input.xlsx");

    /// <summary>One part of a fixture's container, as text.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="part">The entry name, e.g. <c>xl/worksheets/sheet1.xml</c>.</param>
    /// <returns>The part's content.</returns>
    /// <remarks>
    /// Reading the bytes directly, beside the parse rather than through it, is what makes a silence
    /// assertion non-vacuous: "this attribute produced no report entry" says nothing unless the file
    /// is known to state the attribute in the first place.
    /// </remarks>
    internal static string Part(string fixture, string part)
    {
        using ZipArchive archive = ZipFile.OpenRead(InputPath(fixture));
        ZipArchiveEntry entry = archive.GetEntry(part).ShouldNotBeNull($"{fixture} has no part '{part}'");

        using Stream bytes = entry.Open();
        using var text = new StreamReader(bytes, Encoding.UTF8);
        return text.ReadToEnd();
    }

    /// <summary>Reads a fixture and resolves every sheet in it.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id, e.g. <c>LAY/paper-orientation</c>.</param>
    /// <returns>The outcome.</returns>
    internal static LayoutFixtureRunResult Read(string fixture)
    {
        string path = InputPath(fixture);

        File.Exists(path).ShouldBeTrue(path);

        return Parse(File.ReadAllBytes(path));
    }

    /// <summary>
    /// Parses a workbook this assembly holds in memory and resolves every sheet in it — the entry
    /// point a generated fixture takes.
    /// </summary>
    /// <param name="container">The <c>.xlsx</c> bytes.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="container"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The same stages in the same order as <see cref="Read"/>, off a <see cref="MemoryStream"/>
    /// rather than a file: a generated fixture has no bytes in the tree (its <c>gen.json</c> is the
    /// fixture), and writing them to a temp file to read them straight back would add a failure mode
    /// the assertion is not about. <b>The container guards are the real ones</b> — a fixture that
    /// tripped an FS-12 §5 parse-time limit is refused here rather than reaching the layout stage
    /// under false colours, which is what lets a layout-stage fixture claim it is hostile in exactly
    /// one way.
    /// </remarks>
    internal static LayoutFixtureRunResult Parse(byte[] container)
    {
        ArgumentNullException.ThrowIfNull(container);

        var parse = new ReportBuilder(ParseMessages);
        WorkbookModel workbook;
        StyleTable styles;
        ResolvedTheme? theme;

        using (var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None))
        using (var bytes = new MemoryStream(container, writable: false))
        using (var package = GuardedPackage.Open(bytes, governor))
        {
            var graph = OpcPartGraph.Build(package, governor, parse);
            WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, parse);
            workbook = read.Workbook;

            // The style table is read beside the workbook because FS-03 §4.2(b) and §6 consume it and
            // WorkbookModel does not carry one (FS-01 §4.1 lists the member and the model omits it
            // until the styles front lands it). The same two calls CfRun makes, in the same order.
            theme = ThemeReader.Read(package, graph, governor, parse, read.DefaultThemeVersion);
            styles = StyleTableReader.Read(package, graph, governor, parse, theme);

            // workbook.xml names the sheets; the print markup lives in each worksheet part, so the
            // sheets have to be streamed as well or Sheet.Print is null for every one of them. Parts
            // are matched to sheets by position among the worksheet relationships, the shortcut
            // Rendlio.Ooxml.Tests' own WorksheetRun and Rendlio.Harness.Cli.Tests'
            // LayoutProbeGeometryTests.Read take as well, and for the same reason: FS-01 §4.1 has no
            // member for the r:id that binds them.
            //
            // Sound only while a workbook states its worksheets in the order its workbook part
            // states their relationships — a property of the bytes in this tree, not of the format,
            // and one this helper does NOT hold for every fixture it walks. CF/defined-name-today is
            // the exception: desktop Excel saved it with rId2 before rId1, so the loop below gives
            // each of its two sheets the other's part, silently, with the sheet names still reading
            // right. FixtureWorksheetOrderTests measures the whole set of such fixtures — this one
            // and RE-1163's six chart probes, which this helper does not walk — so this paragraph
            // reds rather than rots when the next Excel-authored fixture lands.
            //
            // The one row that reaches that fixture through here is LayoutProbeTests' CF theory,
            // whose claim — a probe returns pages rather than throwing — is true of either
            // assembly. Every assertion about which rules sit on which sheet goes through CfRun.Of
            // instead, which follows the r:id.
            var budget = UsedRangeBudget.For(ResourceLimits.Defaults);
            var strings = new RichTextReader(parse, theme, styles.Palette, styles.ResolveFont(0));
            List<OpcPart> parts =
            [
                .. graph.OfRole(PartRole.Worksheet)
                    .Where(static part => part.Part is not null)
                    .Select(static part => part.Part!),
            ];

            int at = 0;
            List<Sheet> sheets = [];
            foreach (Sheet sheet in workbook.Sheets)
            {
                // The theme goes in, exactly as WorkbookIntake hands it to the same method and as
                // CfRun does: a sheet's inline strings resolve their @theme colours and `scheme`
                // typefaces through it (FS-01 §6.7.2, §6.4), and since RE-1162 phase 2 its
                // a:clrScheme, a:fmtScheme and a:fontScheme are what a drawing part's shapes
                // resolve against (FS-19 §4, §7.3). A read that omitted it produced a model whose
                // themed shapes carried no fill and no face, which is not what this engine does.
                // A chartsheet goes through its own reader, bound to its part by its own r:id — the
                // binding WorkbookIntake makes — because a chartsheet is not among the worksheet
                // relationships the positional pairing above walks (RE-1941).
                if (sheet.Kind == SheetKind.Chartsheet && read.SheetParts.TryGetValue(sheet.Index, out OpcPart? chartsheet))
                {
                    sheets.Add(ChartsheetReader.Read(package, graph, governor, parse, sheet, chartsheet, theme));
                    continue;
                }

                sheets.Add(sheet.Kind == SheetKind.Worksheet && at < parts.Count
                    ? WorksheetReader.Read(package, graph, governor, parse, budget, sheet, parts[at++], theme, strings: strings)
                    : sheet);
            }

            workbook = workbook with { Sheets = sheets };
        }

        return new LayoutFixtureRunResult(
            workbook,
            parse.Build(Envelope(container)),
            [.. workbook.Sheets.Select(static sheet => PageSetupRun.Resolve(sheet))],
            styles,
            theme);
    }

    /// <summary>
    /// The same of a workbook that Excel wrote: read as a conversion reads it, each sheet from the part its <c>r:id</c>
    /// names and its texts from the shared strings, which <see cref="Parse"/> leaves out.
    /// </summary>
    /// <param name="container">The <c>.xlsx</c> bytes.</param>
    /// <returns>The outcome.</returns>
    internal static LayoutFixtureRunResult ParseWhole(byte[] container)
    {
        ArgumentNullException.ThrowIfNull(container);

        var parse = new ReportBuilder(ParseMessages);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(bytes, governor);
        WorkbookIntake intake = WorkbookIntakeReader.Read(package, OpcPartGraph.Build(package, governor, parse), governor, parse);
        return new LayoutFixtureRunResult(
            intake.Workbook,
            parse.Build(Envelope(container)),
            [.. intake.Workbook.Sheets.Select(static sheet => PageSetupRun.Resolve(sheet))],
            intake.Styles,
            intake.Theme);
    }

    private static ReportEnvelope Envelope(byte[] container) => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), container.Length, "input.xlsx"),
        new JsonObject { ["deterministic"] = true },
        ReportMode.Diagnose,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero);
}
