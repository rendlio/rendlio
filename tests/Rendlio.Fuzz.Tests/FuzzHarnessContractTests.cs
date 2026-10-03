using System.Text.RegularExpressions;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// The three-way name agreement FS-12 §14 depends on: the harness registry, the
/// <c>fuzz-nightly.yml</c> matrix, and <c>spec/fuzz-seeds/&lt;Target&gt;/</c>. The nightly job is
/// armed by a repo variable, so nothing else in CI would notice these drifting apart — and the
/// failure mode is silent: the workflow substitutes an unknown matrix value straight into the
/// command line, and a missing seed directory only errors at 21:00 UTC on whatever night the
/// job is finally switched on.
/// </summary>
public class FuzzHarnessContractTests
{
    [Fact]
    public void Every_target_has_a_distinct_name_and_a_distinct_fs12_row()
    {
        string[] names = [.. FuzzTargets.All.Select(target => target.Name)];
        string[] specNames = [.. FuzzTargets.All.Select(target => target.SpecName)];

        FuzzTargets.All.ShouldNotBeEmpty();
        names.Distinct(StringComparer.Ordinal).Count().ShouldBe(names.Length);
        specNames.Distinct(StringComparer.Ordinal).Count().ShouldBe(specNames.Length);
        FuzzTargets.All.ShouldAllBe(target => target.Summary.Length > 0);
    }

    [Fact]
    public void Every_target_names_a_row_that_exists_in_the_FS12_target_table()
    {
        // FS-12 §14.1 is the authoritative list; the harness names are ours. Pinning the mapping
        // is what stops a target from being invented outside the spec, and what stops a spec row
        // from quietly losing the only implementation that referenced it.
        Fs12TargetTable.Rows.ShouldNotBeEmpty();

        foreach (FuzzTarget target in FuzzTargets.All)
        {
            Fs12TargetTable.Fs12TargetRow? row = Fs12TargetTable.Rows.FirstOrDefault(
                candidate => string.Equals(candidate.SpecName, target.SpecName, StringComparison.Ordinal));

            row.ShouldNotBeNull(
                $"Target '{target.Name}' claims FS-12 §14.1 row '{target.SpecName}', which that table does not list.");

            // Both halves of the row, not just its existence: the Harness-target cell is what the
            // nightly matrix and spec/fuzz-seeds/<name>/ are checked against, so a row pointing at
            // the wrong name would leave every other assertion here agreeing with itself.
            row.HarnessName.ShouldBe(
                target.Name,
                $"FS-12 §14.1 row '{target.SpecName}' names harness target '{row.HarnessName}', "
                    + $"but the registry exposes it as '{target.Name}'.");
        }
    }

    [Fact]
    public void Every_target_is_in_the_nightly_matrix()
    {
        string[] matrix = NightlyMatrixTargets();

        matrix.ShouldNotBeEmpty();
        foreach (FuzzTarget target in FuzzTargets.All)
        {
            matrix.ShouldContain(
                target.Name,
                $"'{target.Name}' is exposed by the harness but absent from the {RepoTree.NightlyWorkflow} "
                    + "matrix, so the nightly job would never fuzz it.");
        }
    }

    [Fact]
    public void Every_target_has_at_least_one_committed_seed()
    {
        foreach (FuzzTarget target in FuzzTargets.All)
        {
            IReadOnlyList<string> seeds = RepoTree.Seeds(target.Name);

            seeds.ShouldNotBeEmpty(
                $"{RepoTree.SeedsDirectory}/{target.Name}/ holds no seed. The nightly workflow "
                    + "fails the job outright when a target's seed directory is missing or empty.");
            seeds.ShouldAllBe(seed => new FileInfo(seed).Length > 0);
        }
    }

    [Fact]
    public void Every_seed_directory_belongs_to_a_target()
    {
        // The other direction: a directory left behind by a renamed target is dead weight that
        // reads like coverage. Everything under the seeds root is either a target directory or
        // the README that explains the layout.
        string root = RepoTree.Absolute(RepoTree.SeedsDirectory);
        string[] names = [.. FuzzTargets.All.Select(target => target.Name)];

        foreach (string directory in Directory.EnumerateDirectories(root))
        {
            names.ShouldContain(
                Path.GetFileName(directory),
                $"'{Path.GetFileName(directory)}' has seeds but no target in FuzzTargets.All.");
        }

        foreach (string file in Directory.EnumerateFiles(root))
        {
            // afl-fuzz treats every file under -i as a seed, so a stray file at the seeds root
            // is harmless — but one inside a target directory would silently become an input.
            Path.GetFileName(file).ShouldBe("README.md");
        }
    }

    [Fact]
    public void The_minimised_crash_corpus_root_is_committed()
    {
        // FS-12 §14.2: crashes are minimised and committed here as regression seeds. The root
        // exists from the start so the first crash has an obvious home and the replay test below
        // has something to walk.
        Directory.Exists(RepoTree.Absolute(RepoTree.CorpusDirectory)).ShouldBeTrue();
        File.Exists(RepoTree.Absolute(RepoTree.CorpusDirectory + "/README.md")).ShouldBeTrue();
    }

    /// <summary>The <c>target:</c> matrix values in the nightly workflow.</summary>
    private static string[] NightlyMatrixTargets()
    {
        string yaml = File.ReadAllText(RepoTree.Absolute(RepoTree.NightlyWorkflow));
        Match match = Regex.Match(yaml, @"^\s*target:\s*\[(?<values>[^\]]*)\]", RegexOptions.Multiline);

        match.Success.ShouldBeTrue($"No `target: [...]` matrix line in {RepoTree.NightlyWorkflow}.");
        return [.. match.Groups["values"].Value
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    }
}
