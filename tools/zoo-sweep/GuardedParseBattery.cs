using System.Diagnostics;
using System.Text.Json.Nodes;
using Rendlio.Charts;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// Runs one file through the guarded parse and says what happened.
/// </summary>
/// <remarks>
/// <para>The stages are the ones an engine runs back to back through the front this milestone
/// reaches: the FS-12 §3 container walk, the FS-01 §2 part graph, the §2.2 detect-only report,
/// <c>xl/workbook.xml</c>, the theme, and each worksheet streamed in sheet order. Nothing here is
/// a copy of engine code — a crash this battery finds is a crash in <c>src/</c> or it is a crash
/// in this file, and the signature says which.</para>
/// <para><b>Why the OPEN-9 census gets its own package and governor.</b> The census re-reads the
/// worksheet parts, and the FS-12 §5 counters it would spend doing so — <c>MaxUncompressedTotal</c>
/// above all — are run-scoped. Sharing the parse's governor would let the measurement trip a limit
/// the conversion itself never reaches, turning a clean file into a fabricated W8003. A second
/// package over the same bytes costs one more inflate per worksheet and keeps the two numbers
/// independent, which is the only way either is worth reporting.</para>
/// </remarks>
internal static class GuardedParseBattery
{
    /// <summary>
    /// The FS-12, FS-01 and FS-05 tables an engine composes before any guard can warn. FS-05's
    /// joined the set with its §12 detection stage below: <see cref="ReportBuilder.Warn"/> throws on
    /// a code its table does not know, so a stage added without its table is a crash this battery
    /// would report as an engine defect.
    /// </summary>
    internal static WarningMessageTable Messages { get; } = SecurityWarnings.Messages
        .Combine(ParseWarnings.Messages)
        .Combine(ChartWarnings.Messages);

    /// <summary>Parses one file and classifies the outcome.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="limits">
    /// The FS-12 §5 registry for the run: the defaults, with <see cref="ResourceLimits.Timeout"/>
    /// tightened to the sweep's per-file budget.
    /// </param>
    /// <returns>What happened, including the OPEN-9 counters when the parse got far enough to take them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> or <paramref name="limits"/> is null.</exception>
    internal static FileOutcome Run(byte[] bytes, ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(limits);

        var parseTime = Stopwatch.StartNew();
        var builder = new ReportBuilder(Messages);
        List<string> worksheetParts = [];
        OutcomeKind kind;
        string? code = null;
        string? signature = null;
        string? detail = null;

        try
        {
            worksheetParts = Parse(bytes, limits, builder);
            kind = OutcomeKind.ParseOk;
        }
        catch (ResourceLimitException limit)
        {
            // The deadline is a limit like any other in the registry, and it is the one this
            // sweep tightened — so it gets its own bucket rather than sitting among the caps the
            // operator did not change.
            kind = limit.Kind == LimitKind.Timeout ? OutcomeKind.Timeout : OutcomeKind.LimitTrip;
            code = limit.Fault.Code;
            detail = limit.Message;
        }
        catch (InvalidContainerException invalid)
        {
            kind = OutcomeKind.Refused;
            code = invalid.Fault.Code;
            detail = invalid.Message;
        }
#pragma warning disable CA1031 // The whole point of the battery is to catch what FS-12 §1.4 says cannot escape.
        catch (Exception crash)
#pragma warning restore CA1031
        {
            kind = OutcomeKind.Crash;
            signature = ExceptionSignature.Of(crash);
            detail = ExceptionSignature.Unwrap(crash).Message;
        }

        parseTime.Stop();

        // Timed apart from the parse, not folded into it: the census costs another inflate per
        // worksheet, and the slowest-file table exists to find a slow *parse*.
        var censusTime = new Stopwatch();
        OrderCensus census = OrderCensus.Empty;
        if (kind == OutcomeKind.ParseOk)
        {
            censusTime.Start();
            try
            {
                census = Census(bytes, limits, worksheetParts);
            }
#pragma warning disable CA1031 // Same contract as the parse: OpenPart and GuardedXml are engine code.
            catch (Exception crash)
#pragma warning restore CA1031
            {
                // The census drives OpenPart and GuardedXml, so an undeclared exception here is
                // the same class of defect as one out of the parse and the file is reclassified.
                // The signature names the frame, which is also how a crash in the scanner itself
                // — Rendlio.Tools.ZooSweep.SheetOrderScanner — is told from one in the engine.
                kind = OutcomeKind.Crash;
                signature = ExceptionSignature.Of(crash);
                detail = "OPEN-9 census: " + ExceptionSignature.Unwrap(crash).Message;
            }

            censusTime.Stop();
        }

        return new FileOutcome(
            kind,
            code,
            signature,
            detail,
            WarningCodes(builder, bytes.LongLength),
            census,
            parseTime.Elapsed.TotalMilliseconds,
            censusTime.Elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// The five stages, in the order the engine runs them. Returns the names of the worksheet
    /// parts that were read, so the census can find the same ones through its own package.
    /// </summary>
    private static List<string> Parse(byte[] bytes, ResourceLimits limits, ReportBuilder builder)
    {
        // One governor for the whole parse, as FS-12 §6 requires. No host token: the deadline is
        // the only cancellation this sweep arms, so an OperationCanceledException escaping would
        // itself be the finding rather than an expected refusal.
        using var governor = new ResourceGovernor(limits, CancellationToken.None);
        using var stream = new MemoryStream(bytes, writable: false);
        using var package = GuardedPackage.Open(stream, governor);

        var graph = OpcPartGraph.Build(package, governor, builder);
        DetectOnlyParts.Report(graph, builder);
        MediaParts.Report(graph, builder);
        ChartParts.DetectParts(package, graph, governor, builder).ReportUnfinished(builder);

        WorkbookParts loaded = WorkbookReader.ReadWithParts(package, graph, governor, builder);
        WorkbookModel workbook = loaded.Workbook;
        ResolvedTheme theme = ThemeReader.Read(package, graph, governor, builder, loaded.DefaultThemeVersion);

        var budget = UsedRangeBudget.For(limits);
        List<OpcPart> parts = [.. graph.OfRole(PartRole.Worksheet)
            .Where(static part => part.Part is not null)
            .Select(static part => part.Part!)];

        // FS-01 §3: worksheets are parsed in workbook sheet order. Sheets are matched to parts by
        // position among the worksheet relationships — the same shortcut the Rendlio.Ooxml.Tests
        // helper takes, and for the same reason: Sheet carries no member for the r:id that binds
        // them. It is sound wherever the two orders agree, and where they do not the battery has
        // still handed every worksheet part to the reader, which is what it is measuring.
        var read = new List<string>(parts.Count);
        int at = 0;
        foreach (Sheet sheet in workbook.Sheets)
        {
            if (sheet.Kind != SheetKind.Worksheet || at >= parts.Count)
            {
                continue;
            }

            OpcPart part = parts[at++];
            WorksheetReader.Read(package, graph, governor, builder, budget, sheet, part, theme);
            read.Add(part.Name);
        }

        // Only the parts the conversion actually read. A workbook can hold more worksheet
        // relationships than `sheets` entries, and censusing the surplus would put rows into the
        // OPEN-9 counters that no conversion ever sees — and would make the W1030 cross-check in
        // the aggregate compare two different populations.
        return read;
    }

    /// <summary>
    /// The OPEN-9 pass. A guard refusal here leaves the counters at whatever was already read and
    /// is not a defect — the parse the sweep classified already completed. Anything else
    /// propagates, because <c>OpenPart</c> and <c>GuardedXml</c> are engine code and a crash in
    /// either is exactly what this tool exists to surface.
    /// </summary>
    private static OrderCensus Census(byte[] bytes, ResourceLimits limits, List<string> worksheetParts)
    {
        if (worksheetParts.Count == 0)
        {
            return OrderCensus.Empty;
        }

        OrderCensus census = OrderCensus.Empty;
        using var governor = new ResourceGovernor(limits, CancellationToken.None);
        using var stream = new MemoryStream(bytes, writable: false);
        using var package = GuardedPackage.Open(stream, governor);

        foreach (string name in worksheetParts)
        {
            if (!package.TryGetPart(name, out OpcPart? part))
            {
                continue;
            }

            try
            {
                census += SheetOrderScanner.Scan(package, governor, part);
            }
            catch (ContainerGuardException)
            {
                // A limit the census spent that the parse did not, or a part that will not
                // inflate twice. Either way the sheet contributes nothing and the rest continue.
                break;
            }
            catch (System.Xml.XmlException)
            {
                // Malformed XML is FS-01 §1.4's W1004, which the parse already reported through
                // its own reader. The census has no part to count and moves on.
            }
        }

        return census;
    }

    /// <summary>
    /// The non-terminal warning codes the report accumulated, with their counts. The envelope is
    /// the smallest one <c>ReportBuilder.Build</c> accepts: the sweep reads only
    /// <see cref="CompatibilityReport.Warnings"/>, and nothing downstream sees the envelope.
    /// </summary>
    private static Dictionary<string, int> WarningCodes(ReportBuilder builder, long sizeBytes)
    {
        CompatibilityReport report = builder.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), sizeBytes, null),
            new JsonObject(),
            ReportMode.Diagnose,
            PageCount: 0,
            FormulaReport.None,
            Timings.Zero));

        var codes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ReportWarning warning in report.Warnings)
        {
            codes[warning.Code] = codes.TryGetValue(warning.Code, out int count) ? count + 1 : 1;
        }

        return codes;
    }
}
