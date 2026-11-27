using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// Where a run looks for the corpus when the command line does not say — <c>paths.corpus</c> of
/// <c>spec/harness-config.yaml</c>, resolved against the repo root (FS-13 §1.2).
/// </summary>
/// <remarks>
/// <para>Every other test in this suite passes <c>--corpus</c>, because a test needs a tree it wrote
/// itself. That leaves the default path — the one <c>harness run --nightly</c> will take, and the one
/// the config file exists for — resolved by code no test executes. A <c>paths.corpus</c> that reached
/// nothing would be found by the first person to run a verb without the override.</para>
/// <para>The repo root is a temporary tree here rather than this checkout: pointing at the real repo
/// would make the outcome depend on whether the machine happens to have fetched a corpus into
/// <c>corpus/</c>, which the oracle rig does and no other machine does. A temp tree carries the
/// committed config with one value replaced, so the schema cannot drift out from under the test.</para>
/// </remarks>
public sealed class CorpusPathResolutionTests
{
    private static readonly byte[] Workbook = Encoding.UTF8.GetBytes("synthetic workbook bytes");

    [Fact]
    public void A_rooted_corpus_path_is_taken_as_it_stands()
    {
        // "Repo-relative unless rooted", as spec/harness-config.yaml documents the three paths. An
        // operator with the corpus on another volume writes it rooted, and that is deliberately NOT
        // the treatment source.permissionRef gets (FS-13 OPEN-11): a path in a committed config is
        // an operator's own setting, while a path in a sidecar is a claim under review.
        using var corpus = new TestCorpus();
        WriteValidEntry(corpus.Root, "PUB-0001");

        using var repo = new TempRepo(corpus.Root);
        ToolRun run = TestCorpus.Run("validate", "--repo-root", repo.Root);

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("1 corpus entry validated");
    }

    [Fact]
    public void A_relative_corpus_path_is_resolved_against_the_repo_root()
    {
        // Against the repo root and not the working directory: a nightly job runs from the workspace
        // root and a developer runs from wherever they are, and the two must look at one tree. The
        // path is forward-slashed in the config the way every path in this repo's spec files is,
        // which is also the assertion that it is separator-translated rather than concatenated.
        using var repo = new TempRepo("fetched/corpus-mirror");
        WriteValidEntry(Path.Combine(repo.Root, "fetched", "corpus-mirror"), "PUB-0001");

        ToolRun run = TestCorpus.Run("validate", "--repo-root", repo.Root);

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("1 corpus entry validated");
    }

    [Fact]
    public void A_missing_corpus_is_named_by_the_configured_path_and_not_by_a_machine_path()
    {
        // The corpus is absent on every machine that has not fetched it, so this is the message an
        // operator meets first. It names the path the config wrote, because a diagnostic carrying an
        // absolute path is one that reads differently in a CI log than on the box it is reproduced
        // on — and, on a self-hosted runner, one that leaks a directory layout into a public log.
        using var repo = new TempRepo("not-fetched-yet");

        ToolRun run = TestCorpus.Run("validate", "--repo-root", repo.Root);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("no corpus at 'not-fetched-yet'");

        // The temp root's own marker rather than repo.Root itself: an absolute path that leaked
        // through Display would arrive forward-slashed and so would not contain the backslashed
        // spelling of the same directory, and the assertion would pass over the leak it is for.
        run.Stderr.ShouldNotContain("rh-repo-");
        run.Stdout.ShouldBeEmpty();
    }

    /// <summary>Writes one entry that satisfies every §1.3 rule against <see cref="Workbook"/>.</summary>
    private static void WriteValidEntry(string corpusRoot, string id)
    {
        string directory = Path.Combine(corpusRoot, CorpusScanner.PublicTierDirectory, id);
        Directory.CreateDirectory(directory);

        File.WriteAllBytes(Path.Combine(directory, CorpusScanner.WorkbookFileName), Workbook);
        File.WriteAllBytes(
            Path.Combine(directory, CorpusScanner.SidecarFileName),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(TestCorpus.ValidSidecar(id, TestCorpus.Hash(Workbook))));
    }

    /// <summary>
    /// A temporary repo root: the committed configuration with <c>paths.corpus</c> replaced, and the
    /// real <c>spec/features.yaml</c> beside it so rule 3 checks tags against the registry a run
    /// would really read.
    /// </summary>
    private sealed class TempRepo : IDisposable
    {
        /// <summary>The line of the committed config this class rewrites.</summary>
        private const string CommittedCorpusLine = "  corpus: corpus";

        internal TempRepo(string corpusPath)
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

            // Self-check: a committed config that no longer writes the line this replaces would
            // leave the original value in place, and every test here would then measure the real
            // `corpus` path instead of the one it set.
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
}
