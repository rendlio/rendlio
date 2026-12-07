using System.Globalization;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// A temporary repo root carrying the COMMITTED configuration — <c>spec/harness-config.yaml</c> with
/// <c>paths.corpus</c> rewritten, plus the real <c>spec/features.yaml</c> and the real
/// <c>docs/ops/rebaseline-log.md</c> beside it. What stands at the corpus path is the caller's to
/// choose; the default leaves nothing there.
/// </summary>
/// <remarks>
/// <para><strong>Why a copy rather than this checkout.</strong> Passing <c>--repo-root</c> the real
/// repo root makes the outcome depend on whether the machine happens to have a <c>corpus/</c>
/// directory, and the absence that a fresh checkout shows is not a tree state anything guarantees:
/// the oracle rig fetches one (FS-13 §1.1), and the <c>tools/oracle-probe</c> drivers that write at
/// §1.2's probe tier leave one behind — <c>fs02-probe-inputs.ps1</c> and <c>fs19-open-rows.ps1</c>
/// today. A test that read the real root passed on one box and failed on the next for a reason
/// outside its own subject. A temp tree carries the committed config with one value replaced,
/// so the pin, the registry and the §2.4 step 5 citation are still the committed ones and the schema
/// cannot drift out from under the test, while the corpus is a tree state the test owns.</para>
/// <para><strong>What the default gives you.</strong> <see cref="CommittedCorpusPath"/> makes the
/// rewrite a no-op, so the configuration is the committed file byte for byte and the tree is the one
/// a fresh checkout is in: a configured corpus path with nothing at it. Pass another path to measure
/// how a different <c>paths.corpus</c> resolves.</para>
/// <para>This writes only what a verb reads BEFORE it reaches the corpus. A verb that came to need
/// more of the repo would stop here with a different message, which is a visible failure rather than
/// a quiet one.</para>
/// </remarks>
internal sealed class CommittedConfigRepo : IDisposable
{
    /// <summary>The value <c>paths.corpus</c> carries in the committed configuration.</summary>
    internal const string CommittedCorpusPath = "corpus";

    /// <summary>The line of the committed config this class rewrites.</summary>
    private const string CommittedCorpusLine = "  corpus: " + CommittedCorpusPath;

    /// <param name="corpusPath">
    /// The value to write as <c>paths.corpus</c>. Relative paths resolve against this temporary root
    /// — which holds no corpus — so the default names a tree that is not there.
    /// </param>
    internal CommittedConfigRepo(string corpusPath = CommittedCorpusPath)
    {
        Root = Path.Combine(
            Path.GetTempPath(),
            "rh-repo-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(Path.Combine(Root, "spec"));

        File.Copy(
            Path.Combine(TestCorpus.RepoRoot, "spec", "features.yaml"),
            Path.Combine(Root, "spec", "features.yaml"));

        // The re-baseline log travels with the config, because since the rig was commissioned
        // (RE-1143) the config pins a build and cites the entry that reviewed it — and the
        // reader resolves that citation on every run (FS-13 §2.4 step 5). A repo carrying the
        // pin without the register is a pin whose entry is missing, which stops every verb with
        // exit 2 before it reaches the corpus path these tests are about.
        Directory.CreateDirectory(Path.Combine(Root, "docs", "ops"));
        File.Copy(
            Path.Combine(TestCorpus.RepoRoot, "docs", "ops", "rebaseline-log.md"),
            Path.Combine(Root, "docs", "ops", "rebaseline-log.md"));

        string committed = File.ReadAllText(
            Path.Combine(TestCorpus.RepoRoot, "spec", "harness-config.yaml"));

        // Self-check: a committed config that no longer writes the line this replaces would leave
        // the original value in place. That matters twice over for the default caller, whose repo
        // would then carry whatever the committed file had come to say — including, on a box that
        // has fetched or probed one, a path at which a corpus really is.
        committed.ShouldContain(
            CommittedCorpusLine,
            customMessage: "spec/harness-config.yaml no longer writes paths.corpus the way this "
                + "helper rewrites it.");

        File.WriteAllText(
            Path.Combine(Root, "spec", "harness-config.yaml"),
            committed.Replace(
                CommittedCorpusLine,
                "  corpus: " + corpusPath.Replace('\\', '/'),
                StringComparison.Ordinal));
    }

    /// <summary>The temporary repo root, to pass as <c>--repo-root</c>.</summary>
    internal string Root { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Same reasoning as TestCorpus.Dispose: a leaked handle on a temp tree is not worth
            // failing a suite over.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
