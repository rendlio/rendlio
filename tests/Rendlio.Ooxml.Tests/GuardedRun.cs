using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Xml;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>What one guarded walk produced: the fault, if any, and the report it becomes.</summary>
/// <param name="Report">The compat report, built exactly as the engine will build it.</param>
/// <param name="Fault">The guard exception, or <see langword="null"/> when the walk completed.</param>
/// <param name="PartsRead">Names of the parts that were fully read before the walk stopped.</param>
internal sealed record GuardedRunResult(
    CompatibilityReport Report,
    ContainerGuardException? Fault,
    IReadOnlyList<string> PartsRead)
{
    internal int ExitCode => Report.Result.ExitCode;

    internal ReportStatus Status => Report.Result.Status;

    internal string? WarningCode => Fault?.Fault.Code;

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;
}

/// <summary>
/// The smallest thing that can honestly be called a run at PR-3: walk the container, read
/// every part through the guarded reader, and turn whatever stops it into a compat report.
/// The engine (FS-00 §3) will wrap far more around this, but the part these tests assert —
/// a guard fires, the report names it, the exit code follows FS-00 §8 — is already whole.
/// </summary>
/// <remarks>
/// <b>Every part, not every reachable part — and the pipeline does the latter.</b> FS-12 §3.1
/// step 5 inflates "for each part, on demand" and FS-01 §2 decides which parts exist by following
/// relationships, so a container's unreferenced entries are invisible to the product and visible
/// here. Reading everything is the right shape for a rig whose subject is the guard itself: it
/// puts the guard in front of bytes without needing a package that reaches them. It is the wrong
/// shape for asserting what a *file* does, and asserting one there cost RE-194 three SEC fixtures
/// that promised refusals the assembled pipeline never produced. Use <see cref="WorksheetRun"/>
/// for that — <c>SecFixtureTests.The_fixture_is_refused_the_same_way_through_the_part_graph</c>
/// is the pairing.
/// </remarks>
internal static class GuardedRun
{
    /// <summary>
    /// The FS-12, FS-01, FS-11 and FS-02 tables an engine composes before any guard can warn.
    /// FS-11's is here because off mode is part of every run (FS-11 §2): W6001 and W6002 fire on
    /// ordinary input, so a table without them would turn a reportable finding into an exception.
    /// FS-02's is here for the same reason: FS-01 §6.3's id → code resolution raises <b>W2103</b>
    /// on any workbook that names one of FS-02 §16's fallback ids, which is ordinary input too.
    /// </summary>
    internal static WarningMessageTable Messages { get; } = SecurityWarnings.Messages
        .Combine(ParseWarnings.Messages)
        .Combine(RecalcWarnings.Messages)
        .Combine(NumberFormatMessages.Messages);

    /// <summary>Walks a container from bytes.</summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The run's outcome.</returns>
    internal static GuardedRunResult Walk(byte[] container, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(container, writable: false);
        return Walk(governor => GuardedPackage.Open(stream, governor), container, limits);
    }

    /// <summary>Walks a container from a file, the way the CLI will.</summary>
    /// <param name="path">Path to the container.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The run's outcome.</returns>
    internal static GuardedRunResult WalkFile(string path, ResourceLimits? limits = null) =>
        Walk(governor => GuardedPackage.Open(path, governor), File.ReadAllBytes(path), limits);

    internal static ResourceGovernor Governor(ResourceLimits? limits = null) =>
        new(limits ?? ResourceLimits.Defaults, CancellationToken.None);

    private static GuardedRunResult Walk(
        Func<ResourceGovernor, GuardedPackage> open,
        byte[] container,
        ResourceLimits? limits)
    {
        var builder = new ReportBuilder(Messages);
        var partsRead = new List<string>();
        ContainerGuardException? fault = null;

        // One governor for the whole run, as FS-12 §6 requires: the caps are measured against
        // the conversion, not against whichever call happens to notice first.
        using ResourceGovernor governor = Governor(limits);

        try
        {
            using GuardedPackage package = open(governor);
            foreach (OpcPart part in package.Parts)
            {
                using MemoryStream bytes = package.OpenPart(part, builder);
                if (part.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                    || part.Name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                {
                    using XmlReader reader = GuardedXml.CreateReader(bytes, governor, part.Name);
                    while (reader.Read())
                    {
                    }
                }

                partsRead.Add(part.Name);
            }
        }
        catch (ContainerGuardException exception)
        {
            fault = exception;
            fault.Fault.Report(builder);
        }

        CompatibilityReport report = builder.Build(
            Envelope(container, fault?.Fault.Terminal ?? TerminalCondition.None));
        return new GuardedRunResult(report, fault, partsRead);
    }

    /// <summary>The envelope a run of these bytes ends with, given how it ended.</summary>
    /// <param name="container">The container bytes, whether or not the run got as far as reading them.</param>
    /// <param name="terminal">The terminal condition the run observed.</param>
    /// <returns>The envelope to build the report from.</returns>
    internal static ReportEnvelope Envelope(byte[] container, TerminalCondition terminal) => new(
        // Qualified: FS-11 §4 names the external engine's identity record `EngineInfo` too, and
        // this file imports both namespaces — `Rendlio.Recalc` for `RecalcWarnings.Messages`
        // above. The two are different things — Rendlio Sheets' own identity in the report
        // envelope, and the third-party engine's — so the report's is spelled out here.
        new Rendlio.Report.EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(Convert.ToHexString(SHA256.HashData(container)).ToLowerInvariant(), container.Length, "input.xlsx"),
        new JsonObject { ["deterministic"] = true },
        ReportMode.Convert,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        terminal);
}
