using System.Text;
using System.Text.Json.Nodes;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// An empty directory that stands in for a conversion's destination directory. Every test gets
/// its own, so "no output file exists" is a claim about the protocol and not about whatever
/// else happens to be on disk — the assertion FS-12's abort fixtures make.
/// </summary>
internal sealed class OutputDirectory : IDisposable
{
    internal OutputDirectory()
    {
        FullPath = Directory.CreateTempSubdirectory("rendlio-out-").FullName;
    }

    /// <summary>The directory itself.</summary>
    internal string FullPath { get; }

    /// <summary>A path inside the directory. The file is not created.</summary>
    /// <param name="name">File name.</param>
    /// <returns>The full path.</returns>
    internal string PathTo(string name) => Path.Combine(FullPath, name);

    /// <summary>Every file name directly in the directory, ordinally sorted.</summary>
    /// <returns>The names.</returns>
    internal IReadOnlyList<string> FileNames() =>
    [
        .. Directory.EnumerateFiles(FullPath)
            .Select(static path => Path.GetFileName(path))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>Writes a file directly, bypassing the protocol — a leftover from a prior run.</summary>
    /// <param name="name">File name.</param>
    /// <param name="content">Text content, written as UTF-8.</param>
    /// <returns>The full path written.</returns>
    internal string Plant(string name, string content)
    {
        string path = PathTo(name);
        File.WriteAllText(path, content, OutputFixtures.Utf8);
        return path;
    }

    /// <summary>
    /// Creates a directory where a file belongs — a path no rename and no delete can ever
    /// succeed against, refused identically on every platform. The permanent counterpart of the
    /// transient lock FS-12 §10's retry exists for.
    /// </summary>
    /// <param name="name">Directory name.</param>
    /// <returns>The full path created.</returns>
    internal string PlantDirectory(string name)
    {
        string path = PathTo(name);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Reads a file inside the directory as UTF-8 text.</summary>
    /// <param name="name">File name.</param>
    /// <returns>The content.</returns>
    internal string Read(string name) => File.ReadAllText(PathTo(name), OutputFixtures.Utf8);

    public void Dispose() => Directory.Delete(FullPath, recursive: true);
}

/// <summary>Shared builders, so each test states only the fact it is about.</summary>
internal static class OutputFixtures
{
    internal const string Sha256 = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    /// <summary>UTF-8 without a BOM — the canonical encoding of FS-09 §2 and FS-08 §6.</summary>
    internal static Encoding Utf8 { get; } = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// The message table a real convert path composes: FS-12 owns every code the §10 protocol
    /// can raise, so the builder has to know them for §10.4's warning to be recordable.
    /// </summary>
    internal static ReportBuilder Builder() => new(SecurityWarnings.Messages);

    /// <summary>
    /// A pre-run envelope with fixed values, so any two reports built from it are byte-comparable
    /// (<see cref="Timings.Zero"/> is the only reproducible choice — see that type's remarks).
    /// </summary>
    /// <param name="pageCount">Pages the run claims to have written.</param>
    /// <returns>The envelope.</returns>
    internal static ReportEnvelope Envelope(int pageCount = 0) => new(
        new EngineInfo("0.3.1", "2026-10-02"),
        new InputInfo(Sha256, 183422, "invoice.xlsx"),
        new JsonObject { ["out"] = "invoice.pdf", ["deterministic"] = true },
        ReportMode.Convert,
        pageCount,
        FormulaReport.None,
        Timings.Zero);

    /// <summary>A governor over the FS-12 §5 defaults, optionally adjusted.</summary>
    /// <param name="limits">The registry for the run; the §5 defaults when omitted.</param>
    /// <param name="token">The host's cancellation token.</param>
    /// <returns>The governor. The caller disposes it.</returns>
    internal static ResourceGovernor Governor(ResourceLimits? limits = null, CancellationToken token = default) =>
        new(limits ?? ResourceLimits.Defaults, token);

    /// <summary>
    /// A governor on a clock the test drives by hand, for the FS-12 §8 deadline and the backstop
    /// that trails it: both are timers, and a ten-second grace period waited out for real is a
    /// ten-second test.
    /// </summary>
    /// <param name="time">The clock. The governor's deadline and its backstop both arm on it.</param>
    /// <param name="limits">The registry for the run; the §5 defaults when omitted.</param>
    /// <param name="token">The host's cancellation token.</param>
    /// <returns>The governor. The caller disposes it.</returns>
    internal static ResourceGovernor Governor(
        TimeProvider time,
        ResourceLimits? limits = null,
        CancellationToken token = default) =>
        new(limits ?? ResourceLimits.Defaults, time, token);

    /// <summary>
    /// A governor whose memory sample and forced collection are the test's, for the FS-12 §7
    /// states a real working set cannot be put into on demand — above the 0.9 × cap threshold
    /// and below the cap, where item 2's collect-and-resample runs and the run continues.
    /// </summary>
    /// <param name="time">The clock. Also what rate-limits the forced collection (§7 item 2).</param>
    /// <param name="limits">The registry for the run.</param>
    /// <param name="sampleMemory">Stands in for <c>Environment.WorkingSet</c>.</param>
    /// <param name="collect">Stands in for the blocking compacting Gen2 collection.</param>
    /// <returns>The governor. The caller disposes it.</returns>
    internal static ResourceGovernor Governor(
        TimeProvider time,
        ResourceLimits limits,
        Func<long> sampleMemory,
        Action collect) =>
        new(limits, time, sampleMemory, collect, CancellationToken.None);

    /// <summary>Writes text as UTF-8, standing in for an emitter writing a document.</summary>
    /// <param name="text">The document's content.</param>
    /// <returns>A body for <see cref="PartialOutputScope.Write(string, Action{Stream})"/>.</returns>
    internal static Action<Stream> Document(string text) => stream =>
    {
        byte[] bytes = Utf8.GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
    };
}
