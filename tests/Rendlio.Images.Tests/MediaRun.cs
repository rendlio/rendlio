using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Images.Tests;

/// <summary>What one media-normalisation pass produced.</summary>
/// <param name="Report">The sealed compat report, built the way a conversion builds it.</param>
/// <param name="Diagnosis">
/// The same accumulator sealed as a <c>diagnose</c> builds it, which keeps the <c>rendered</c>
/// entries FS-09 §3 drops from a conversion's report — where a transcode that carried its whole
/// source is visible at all.
/// </param>
/// <param name="Workbook">
/// The model the pass returned, or <see langword="null"/> when a guard stopped the run.
/// </param>
/// <param name="Fault">The guard exception, or <see langword="null"/> when the run completed.</param>
internal sealed record MediaRunResult(
    CompatibilityReport Report,
    CompatibilityReport Diagnosis,
    WorkbookModel? Workbook,
    ContainerGuardException? Fault)
{
    /// <summary>The media table, which is empty rather than absent when a guard stopped the run.</summary>
    internal IReadOnlyDictionary<string, MediaImage> Media =>
        Workbook?.Media ?? new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase);

    internal IReadOnlyList<ReportWarning> Warnings => Report.Warnings;

    internal int ExitCode => Report.Result.ExitCode;

    internal string? FaultCode => Fault?.Fault.Code;

    /// <summary>How many warnings carry a code.</summary>
    internal int Count(string code) =>
        Warnings.Count(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));

    /// <summary>The single warning carrying a code, failing the test when there is not exactly one.</summary>
    internal ReportWarning Warning(string code) =>
        Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>Every warning whose code is in FS-01 §2.1's <c>W41xx</c> media band.</summary>
    internal IReadOnlyList<ReportWarning> MediaWarnings =>
        [.. Warnings.Where(warning => warning.Code.StartsWith("W41", StringComparison.Ordinal))];

    /// <summary>The single feature entry for an id and status, failing when there is not exactly one.</summary>
    internal FeatureEntry Feature(string id, FeatureStatus status) =>
        Report.Features
            .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>Whether any entry for an id and status was recorded.</summary>
    internal bool HasFeature(string id, FeatureStatus status) =>
        Report.Features.Any(entry =>
            string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status);

    /// <summary>
    /// The single <see cref="Diagnosis"/> entry for an id and status — the form a <c>rendered</c>
    /// one has to be read in — failing when there is not exactly one.
    /// </summary>
    internal FeatureEntry Diagnosed(string id, FeatureStatus status) =>
        Diagnosis.Features
            .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();
}

/// <summary>
/// Drives FS-01 §2.1's images module over a container exactly as <c>WorkbookLoading.Load</c> does:
/// the part graph, <c>MediaParts.Report</c>, the §3.1 intake, FS-03 §14's frame pass, then
/// <see cref="MediaNormalisation.Apply"/> — or, for a test that has to watch the transcode's calls,
/// <see cref="MediaNormalisation.ApplyWith"/> over seams it built.
/// </summary>
/// <remarks>
/// <para><b>The whole prefix, not just the call under test.</b> Two of this module's rules are
/// about what it does <em>not</em> say — a metafile or an unrecognised part is reported by
/// <c>MediaParts</c> and not again here, while a raster is reported here and not there; and a
/// picture frame is reported by no stage here at all: since RE-1248 its <c>F-IMG-picture</c>
/// occurrence is layer 7's picture arm's, which reads the media table this pass fills — and none of
/// that is assertable against a report that only this pass wrote into. So the rig records what the
/// stages before it record, and the counts these tests read are the counts a conversion's MODEL
/// stage produces.</para>
/// <para><b>Not through <c>WorkbookLoading</c> itself</b>, which lives in <c>Rendlio.Engine</c> —
/// one stage further down FS-00 §4's order than this assembly may reference. The two sequences are
/// held equal by <c>Rendlio.Engine.Tests.WorkbookLoadingTests</c>, which asserts the same media
/// table off the real composition.</para>
/// </remarks>
internal static class MediaRun
{
    /// <summary>
    /// The FS-12, FS-01 and FS-02 tables an engine composes before any guard can warn — the same
    /// three <c>WorkbookIntakeReader</c> composes for one FS-01 §3.1 read, which is the whole of
    /// what this rig drives. That this <c>Combine</c> does not throw is itself the "every code is
    /// registered exactly once" property under test.
    /// </summary>
    internal static WarningMessageTable Messages { get; } = ParseWarnings.Messages
        .Combine(SecurityWarnings.Messages)
        .Combine(NumberFormatMessages.Messages);

    /// <summary>Runs the pass over container bytes.</summary>
    /// <param name="container">The container bytes.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <param name="seams">
    /// The transcode's registration and decoders, built over the run's governor — or
    /// <see langword="null"/> for the conversion's own (<see cref="MediaNormalisation.Apply"/>).
    /// </param>
    /// <param name="change">What is changed in the model that was read, or <see langword="null"/>.</param>
    /// <param name="chartPictures">The image parts a chart part is filled with, or <see langword="null"/>.</param>
    /// <returns>The outcome.</returns>
    internal static MediaRunResult Of(
        byte[] container,
        ResourceLimits? limits = null,
        Func<ResourceGovernor, TranscodeSeams>? seams = null,
        Func<WorkbookModel, WorkbookModel>? change = null,
        Func<string, IReadOnlyList<string>>? chartPictures = null)
    {
        ArgumentNullException.ThrowIfNull(container);

        var builder = new ReportBuilder(Messages);
        WorkbookModel? workbook = null;
        ContainerGuardException? fault = null;

        using var governor = new ResourceGovernor(limits ?? ResourceLimits.Defaults, CancellationToken.None);
        try
        {
            using var stream = new MemoryStream(container, writable: false);
            using var package = GuardedPackage.Open(stream, governor);
            var graph = OpcPartGraph.Build(package, governor, builder);

            MediaParts.Report(graph, builder);
            WorkbookIntake intake = WorkbookIntakeReader.Read(package, graph, governor, builder);
            DrawingFrames.Report(intake.Workbook, builder);
            WorkbookModel read = change is null ? intake.Workbook : change(intake.Workbook);
            workbook = seams is null
                ? MediaNormalisation.Apply(package, graph, governor, builder, read, chartPictures)
                : MediaNormalisation.ApplyWith(package, graph, governor, builder, read, seams(governor), chartPictures);
        }
        catch (ContainerGuardException exception)
        {
            fault = exception;
            fault.Fault.Report(builder);
        }

        ReportEnvelope envelope = Envelope(container, fault);
        return new MediaRunResult(
            builder.Build(envelope),
            builder.Build(envelope with { Mode = ReportMode.Diagnose }),
            workbook,
            fault);
    }

    /// <summary>Runs the pass over a committed fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The fixture, named <c>AREA/name</c>.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <param name="seams">The transcode's seams, or <see langword="null"/> for the conversion's own.</param>
    /// <returns>The outcome.</returns>
    internal static MediaRunResult OfFixture(
        string fixture,
        ResourceLimits? limits = null,
        Func<ResourceGovernor, TranscodeSeams>? seams = null) =>
        Of(File.ReadAllBytes(RepoPaths.FixtureInput(fixture)), limits, seams);

    /// <summary>The SHA-256 of a payload, lower-case hex — the form the report's own hashes take.</summary>
    /// <param name="bytes">The payload.</param>
    /// <returns>The digest.</returns>
    internal static string Sha256(ReadOnlyMemory<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes.Span)).ToLowerInvariant();

    private static ReportEnvelope Envelope(byte[] container, ContainerGuardException? fault) => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(Sha256(container), container.Length, "input.xlsx"),
        new JsonObject { ["deterministic"] = true },
        ReportMode.Convert,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        fault?.Fault.Terminal ?? TerminalCondition.None);
}
