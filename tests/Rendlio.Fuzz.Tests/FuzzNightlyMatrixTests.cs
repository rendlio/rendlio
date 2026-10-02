using System.Text.RegularExpressions;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// The matrix-to-registry direction <see cref="FuzzHarnessContractTests"/> does not cover.
/// </summary>
/// <remarks>
/// <para>That suite asserts every harness target appears in the nightly matrix, which catches a
/// target that would never be fuzzed. This one asserts the converse: every matrix entry either
/// resolves to a live target or is one the workflow itself declares as not-yet-implemented. The
/// two failures are different. A matrix entry with no target is a job that dies on
/// <c>unknown target</c> after installing AFL++ and publishing the harness — and while the
/// workflow deliberately carries two such entries today (<c>NumberFormatParser</c> and
/// <c>DrawingXml</c> land with the follow-up child), it must carry no OTHERS, because an
/// unannounced one is indistinguishable from a typo.</para>
/// <para>It also closes the loop when a target lands: the follow-up child cannot add
/// <c>NumberFormatParser</c> to the registry and leave the "still needs its entry point" note
/// standing, because the note would then contradict the matrix and this fails.</para>
/// </remarks>
public class FuzzNightlyMatrixTests
{
    [Fact]
    public void Every_matrix_entry_is_either_a_live_target_or_declared_pending()
    {
        string yaml = File.ReadAllText(RepoTree.Absolute(RepoTree.NightlyWorkflow));
        string[] live = [.. FuzzTargets.All.Select(target => target.Name)];

        foreach (string entry in MatrixTargets(yaml))
        {
            if (live.Contains(entry, StringComparer.Ordinal))
            {
                continue;
            }

            PendingTargets(yaml).ShouldContain(
                entry,
                $"'{entry}' is in the {RepoTree.NightlyWorkflow} matrix but no target exposes it, "
                    + "and the workflow does not list it as still needing an entry point. Either "
                    + "add the target, name it in the pending note, or remove the matrix entry — "
                    + "as written its job installs AFL++, publishes the harness, and then exits 2.");
        }
    }

    [Fact]
    public void No_target_the_harness_exposes_is_still_described_as_pending()
    {
        // The other half of the same sentence. A live target left in the pending note tells the
        // next reader the nightly job is expected to fail when it is not.
        string yaml = File.ReadAllText(RepoTree.Absolute(RepoTree.NightlyWorkflow));
        string[] pending = PendingTargets(yaml);

        foreach (FuzzTarget target in FuzzTargets.All)
        {
            pending.ShouldNotContain(
                target.Name,
                $"'{target.Name}' is a live target but {RepoTree.NightlyWorkflow} still calls it "
                    + "pending. Update the comment above the matrix.");
        }
    }

    [Fact]
    public void The_matrix_value_reaches_both_the_seed_path_and_the_command_line()
    {
        // The three-way name agreement only holds because the workflow substitutes ONE value into
        // both places. If the seed path were ever hardcoded, or the target argument spelled from a
        // different expression, the name assertions in this suite would be measuring nothing.
        string yaml = File.ReadAllText(RepoTree.Absolute(RepoTree.NightlyWorkflow));

        yaml.ShouldContain("spec/fuzz-seeds/${{ matrix.target }}");
        yaml.ShouldContain("Rendlio.Fuzz.dll ${{ matrix.target }}");
    }

    [Fact]
    public void The_nightly_schedule_is_still_armed_only_by_the_repo_variable()
    {
        // This work item explicitly does NOT enable the nightly run — that is the follow-up child.
        // Adding WorkbookXml to the matrix was safe precisely because the job is disarmed, so the
        // guard that made it safe is worth pinning alongside it.
        string yaml = File.ReadAllText(RepoTree.Absolute(RepoTree.NightlyWorkflow));

        yaml.ShouldContain("vars.NIGHTLY_ENABLED == 'true'");
    }

    /// <summary>The <c>target:</c> matrix values.</summary>
    /// <param name="yaml">The workflow text.</param>
    /// <returns>The entries, in declaration order.</returns>
    private static string[] MatrixTargets(string yaml)
    {
        Match match = Regex.Match(yaml, @"^\s*target:\s*\[(?<values>[^\]]*)\]", RegexOptions.Multiline);

        match.Success.ShouldBeTrue($"No `target: [...]` matrix line in {RepoTree.NightlyWorkflow}.");
        return [.. match.Groups["values"].Value
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    }

    /// <summary>
    /// The targets the workflow's own comment declares as not yet implemented. Read from the
    /// comment rather than from a list here, so the workflow stays the single place the pending set
    /// is written down.
    /// </summary>
    /// <param name="yaml">The workflow text.</param>
    /// <returns>The names it lists as needing an entry point.</returns>
    private static string[] PendingTargets(string yaml)
    {
        // "# NumberFormatParser and DrawingXml still need their entry point and their seeds; …"
        Match match = Regex.Match(
            yaml,
            @"^\s*#\s*(?<names>[A-Za-z0-9, ]+?)\s+still needs? their entry point",
            RegexOptions.Multiline);

        match.Success.ShouldBeTrue(
            $"{RepoTree.NightlyWorkflow} no longer says which matrix entries are still waiting for "
                + "an entry point. That sentence is the only record of why some of its jobs are "
                + "expected to fail; keep it, or empty the matrix of unimplemented targets.");

        return [.. match.Groups["names"].Value
            .Replace(" and ", ",", StringComparison.Ordinal)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    }
}
