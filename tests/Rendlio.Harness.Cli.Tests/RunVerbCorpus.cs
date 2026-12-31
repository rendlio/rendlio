using System.Text;
using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>The ids, the marked files and the documents that the tests of <c>harness run</c> share.</summary>
internal static class RunVerbCorpus
{
    internal const string Smoke = "PUB-0001";

    internal const string NotSmoke = "PUB-0002";

    /// <summary>The id whose render throws, for the rows that drive the crash class.</summary>
    /// <remarks>
    /// Ahead of <see cref="Trailing"/> in id order, because the corpus is walked in that order and
    /// the whole point of the id after it is that a run which died here never reaches it.
    /// </remarks>
    internal const string Crashing = "PUB-0003";

    /// <summary>The id after <see cref="Crashing"/> — the proof the loop carried on.</summary>
    internal const string Trailing = "PUB-0004";

    /// <summary>
    /// The id whose render blocks past FS-13 §3's budget, for the rows that drive the timeout class.
    /// </summary>
    /// <remarks>
    /// Shares <see cref="Crashing"/>'s position in id order and for its reason: the row that uses it
    /// still needs an id after it, and <see cref="Trailing"/> is that id in both cases. The two
    /// cannot appear in one corpus, which no row needs — they are two reasons for one outcome, and a
    /// corpus carrying both would assert nothing the two rows do not assert apart.
    /// </remarks>
    internal const string Blocking = "PUB-0003";

    /// <summary>Rewrites one entry's sidecar so FS-13 §4.1's selection picks it up.</summary>
    internal static void MarkSmoke(SyntheticRepo repo, string id)
    {
        string sidecar = Path.Combine(
            repo.CorpusRoot,
            CorpusScanner.PublicTierDirectory,
            id,
            CorpusScanner.SidecarFileName);

        File.WriteAllBytes(
            sidecar,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(
                File.ReadAllText(sidecar).Replace("smoke: false", "smoke: true", StringComparison.Ordinal)));
    }

    /// <summary>Puts a repository into a freeze held by a confidential count and no named pair.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="count">How many confidential-tier regressions a previous run recorded.</param>
    internal static void FrozenOnConfidential(SyntheticRepo repo, int count) =>
        Write(
            repo,
            new MergeFreezeDocument(
                MergeFreeze.SupportedVersion,
                Frozen: true,
                Since: new DateOnly(2026, 1, 1),
                Reason: "confidential-tier regressions a previous run recorded",
                Files: [],
                ConfidentialFiles: count));

    /// <summary>Puts a repository into the frozen state a previous nightly would have left.</summary>
    internal static void Frozen(SyntheticRepo repo, params MergeFreezeEntry[] files) =>
        Write(
            repo,
            new MergeFreezeDocument(
                MergeFreeze.SupportedVersion,
                Frozen: true,
                Since: new DateOnly(2026, 1, 1),
                Reason: "a regression a previous run recorded",
                Files: [.. files],
                ConfidentialFiles: 0));

    /// <summary>Writes a marker into a repository, the way a previous run's commit would have.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="marker">The state to leave it in.</param>
    internal static void Write(SyntheticRepo repo, MergeFreezeDocument marker) =>
        File.WriteAllBytes(
            Path.Combine(repo.Root, MergeFreeze.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(MergeFreeze.Render(marker)));

    /// <summary>A verdict's lines, less the one whose prefix is given.</summary>
    /// <param name="verdict">The whole of stdout.</param>
    /// <param name="prefix">The prefix of the line to drop, after trimming.</param>
    /// <returns>Every other line.</returns>
    internal static string[] Lines(string verdict, string prefix) =>
    [
        .. verdict
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith(prefix, StringComparison.Ordinal)),
    ];

    /// <summary>Every document one gate mode left behind, in a fixed order.</summary>
    internal static string[] Documents(SyntheticRepo repo, RunMode mode) =>
    [
        .. new[] { NightlyRun.GateFileName, NightlyRun.SummaryFileName, NightlyRun.IssueFileName }
            .Where(name => File.Exists(repo.GateFile(mode, name)))
            .Select(name => repo.ReadGate(mode, name)),
    ];

    /// <summary>The per-file rows of one gate report.</summary>
    internal static JsonElement[] Rows(SyntheticRepo repo, RunMode mode)
    {
        using var gate = JsonDocument.Parse(repo.ReadGate(mode, NightlyRun.GateFileName));
        return [.. gate.RootElement.GetProperty("rows").EnumerateArray().Select(row => row.Clone())];
    }
}
