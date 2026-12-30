using System.Text.RegularExpressions;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// The matrix invariant, stated the way FS-12 §14.1 states it: <strong>the
/// <c>fuzz-nightly.yml</c> matrix is exactly the Harness-target column of the rows whose State is
/// not <c>M1S</c></strong> — no more and no fewer.
/// </summary>
/// <remarks>
/// <para>"Whatever the harness happens to expose" is the wrong rule and this suite exists to stop
/// it being adopted by accident. A target the FS marks <c>pending</c> has no entry point, so a
/// matrix derived from the registry would silently drop it — and the coverage hole would then be
/// invisible in the one place anyone looks at fuzzing results. It belongs in the matrix, where the
/// job skips it with a warning every night. The M1S chart row is the converse case: outside the
/// programme, and it must not appear.</para>
/// <para><see cref="FuzzHarnessContractTests"/> covers the registry→matrix and registry→seeds
/// directions. This suite anchors both to the FS instead, which is what makes the FS table
/// authoritative rather than a third copy of the same list.</para>
/// </remarks>
public class FuzzNightlyMatrixTests
{
    [Fact]
    public void The_FS12_target_table_parses_into_rows_with_known_states()
    {
        // Guard against a silent regression in the reader itself: a table edit that broke the row
        // shape would empty every set below and turn the whole suite vacuous.
        string[] states = [Fs12TargetTable.Live, Fs12TargetTable.Pending, Fs12TargetTable.Stretch];

        Fs12TargetTable.Rows.Count.ShouldBeGreaterThan(1, $"No target rows parsed out of {RepoTree.SecurityFs} §14.1.");
        foreach (Fs12TargetTable.Fs12TargetRow row in Fs12TargetTable.Rows)
        {
            states.ShouldContain(
                row.State,
                $"FS-12 §14.1 row '{row.SpecName}' has State '{row.State}'. The column takes "
                    + $"'{Fs12TargetTable.Live}', '{Fs12TargetTable.Pending}' or '{Fs12TargetTable.Stretch}'.");
        }

        // No row is M1S today: fuzz-xml-chart was the one, and it went live when FS-05 §1–§2 gave
        // a chart part a parser. The state stays DEFINED rather than retired, and the rules written
        // against it are asserted in both directions whether or not a row is currently in it — the
        // same treatment `pending` gets, and for the same reason: a rule that only exists while
        // some row exercises it is a rule that disappears the moment it is needed.
        Fs12TargetTable.HarnessNamesInState(Fs12TargetTable.Stretch).ShouldBeEmpty(
            "A row is marked M1S again. That is legitimate — the matrix invariant below then "
                + "shrinks by one, and The_stretch_row_stays_out_of_the_matrix starts biting — but "
                + "it is a deliberate withdrawal rather than a drive-by edit, so it is stated here "
                + "first.");
    }

    [Fact]
    public void The_nightly_matrix_is_exactly_the_FS12_M1_target_list()
    {
        // The invariant itself, in both directions at once.
        string[] expected = [.. Fs12TargetTable.M1Rows.Select(row => row.HarnessName)];
        string[] matrix = MatrixTargets();

        matrix.Distinct(StringComparer.Ordinal).Count().ShouldBe(
            matrix.Length,
            $"The {RepoTree.NightlyWorkflow} matrix lists a target twice.");

        matrix.Order(StringComparer.Ordinal).ShouldBe(
            expected.Order(StringComparer.Ordinal),
            $"The {RepoTree.NightlyWorkflow} matrix and FS-12 §14.1's non-M1S rows have diverged. "
                + $"FS: [{string.Join(", ", expected)}]. Matrix: [{string.Join(", ", matrix)}]. "
                + "Change the FS table first — it is the authoritative list — then this matrix.");
    }

    [Fact]
    public void The_stretch_row_stays_out_of_the_matrix()
    {
        // Stated separately from the equality above because it is the half a reader is most
        // likely to "fix" by adding the missing-looking entry. Vacuous today — no row is M1S since
        // fuzz-xml-chart went live — and wired anyway, because the reason it existed still holds
        // for the next withdrawal: fuzzing a target with no parser and no seeds would burn a
        // 120-minute slot on the §4 guard other targets already cover.
        string[] matrix = MatrixTargets();

        foreach (string stretch in Fs12TargetTable.HarnessNamesInState(Fs12TargetTable.Stretch))
        {
            matrix.ShouldNotContain(
                stretch,
                $"'{stretch}' is an M1S row and must not be in the nightly matrix.");
        }
    }

    [Fact]
    public void The_harness_registry_is_exactly_the_rows_the_FS_calls_live()
    {
        // Both directions. A live row with no entry point is a job that exits 2; an entry point
        // the FS still calls pending tells the next reader the nightly is expected to skip a
        // target it is in fact fuzzing.
        string[] live = Fs12TargetTable.HarnessNamesInState(Fs12TargetTable.Live);
        string[] exposed = [.. FuzzTargets.All.Select(target => target.Name)];

        exposed.Order(StringComparer.Ordinal).ShouldBe(
            live.Order(StringComparer.Ordinal),
            $"FS-12 §14.1 calls [{string.Join(", ", live)}] live; the harness exposes "
                + $"[{string.Join(", ", exposed)}]. Move the row's State when a target lands or is "
                + "withdrawn — that column is what the nightly job's skip decision is documented "
                + "against.");
    }

    [Fact]
    public void Every_pending_row_is_in_the_matrix_and_has_no_entry_point()
    {
        // The pending rows are the whole reason the matrix is not derived from the registry.
        string[] matrix = MatrixTargets();

        foreach (string pending in Fs12TargetTable.HarnessNamesInState(Fs12TargetTable.Pending))
        {
            matrix.ShouldContain(
                pending,
                $"'{pending}' is a pending M1 target and must stay in the matrix, where the "
                    + "nightly job warns about it every night. Dropping it hides the coverage hole.");

            FuzzTargets.TryGet(pending, out _).ShouldBeFalse(
                $"'{pending}' has an entry point but FS-12 §14.1 still calls it pending.");
        }
    }

    [Fact]
    public void A_matrix_entry_with_no_entry_point_is_skipped_rather_than_failing_the_job()
    {
        // What makes it safe to carry a pending target in the matrix. Without this the job would
        // install AFL++, publish the harness, and exit 2 on `unknown target` — a red nightly that
        // says nothing about the engine.
        string yaml = Workflow();

        yaml.ShouldContain("id: live");
        yaml.ShouldContain("Rendlio.Fuzz.dll --list");
        yaml.ShouldContain("live=false");

        // Every step that costs runner time, and the fuzz run itself, hang off that answer.
        Regex
            .Count(yaml, @"^\s*if: \$\{\{ steps\.live\.outputs\.live == 'true' \}\}", RegexOptions.Multiline)
            .ShouldBeGreaterThanOrEqualTo(
                5,
                "The AFL++ install, the SharpFuzz CLI install, the instrumentation, the smoke test "
                    + "and the fuzz run all have to be gated on the live check.");
    }

    [Fact]
    public void A_harness_that_cannot_list_its_targets_fails_the_job_instead_of_reporting_pending()
    {
        // The other half of the step above, and the sharper failure. Written as one pipeline —
        // `if dotnet … --list | awk … | grep -qx <target>` — the `if` takes GREP's exit status, so a
        // dotnet that cannot load the assembly feeds awk nothing, grep matches nothing, and the
        // else branch fires: a BROKEN HARNESS is reported as `State: pending`, every target in the
        // matrix skips, and the nightly reports success having fuzzed nothing. `set -e` does not
        // help (an `if` condition is exempt) and `pipefail` would only route the failure to the
        // same else.
        //
        // "Cannot be trusted" and "not implemented yet" must not share the green outcome, so the
        // probe is a statement of its own and its failure is red.
        string yaml = Workflow();

        Regex
            .IsMatch(yaml, @"Rendlio\.Fuzz\.dll --list\s*\|")
            .ShouldBeFalse(
                "`--list` is piped straight into the match, so the probe's own failure is "
                    + "indistinguishable from 'this target is pending' and both resolve to a green "
                    + "skip. Capture the output first, then match it.");

        Regex
            .IsMatch(yaml, @"if ! dotnet fuzz-bin/Rendlio\.Fuzz\.dll --list")
            .ShouldBeTrue("The `--list` probe must be run and checked on its own before matching.");

        Regex
            .IsMatch(yaml, "::error::.*--list.*cannot be trusted")
            .ShouldBeTrue("A harness that cannot list its targets has to say so as an error.");
    }

    [Fact]
    public void A_publish_that_produced_no_harness_is_an_error_not_a_skip()
    {
        // The same distinction one level up. A branch predating tests/Rendlio.Fuzz has no csproj
        // and legitimately skips; a checkout that HAS the csproj and no published dll means the
        // publish silently produced nothing, which is not something to warn about and continue.
        string yaml = Workflow();

        yaml.ShouldContain("ls tests/Rendlio.Fuzz/*.csproj");
        Regex
            .IsMatch(yaml, @"::error::tests/Rendlio\.Fuzz is in this checkout")
            .ShouldBeTrue("A missing publish output must fail the job, not skip the target.");
    }

    [Fact]
    public void The_matrix_value_reaches_both_the_seed_path_and_the_command_line()
    {
        // The three-way name agreement only holds because the workflow substitutes ONE value into
        // both places. If the seed path were ever hardcoded, or the target argument spelled from a
        // different expression, the name assertions in this suite would be measuring nothing.
        string yaml = Workflow();

        yaml.ShouldContain("spec/fuzz-seeds/${{ matrix.target }}");
        yaml.ShouldContain("Rendlio.Fuzz.dll ${{ matrix.target }}");
    }

    [Fact]
    public void Every_assembly_of_ours_that_is_published_is_instrumented()
    {
        // A target whose assembly is not instrumented is fuzzed blind, and the job is green all the
        // same. A list of assemblies was wrong for four months without anybody seeing it, so there
        // must be none: the step takes what the publish made, and leaves out the harness alone.
        Workflow().ShouldContain(
            """
                      for asm in fuzz-bin/Rendlio.*.dll; do
                        if [ "$asm" != fuzz-bin/Rendlio.Fuzz.dll ]; then
                          echo "instrumenting $asm"
                          sharpfuzz "$asm"
            """);
    }

    [Fact]
    public void The_schedule_runs_weekly_on_a_hosted_machine_and_reads_only()
    {
        // FS-12 §14.4. The job runs this repository's code on hostile input for hours, so it holds
        // no more than read access and never runs on a machine of our own.
        string yaml = Workflow();

        yaml.ShouldContain("- cron: '0 21 * * 6'");
        yaml.ShouldContain("runs-on: ubuntu-latest");
        yaml.ShouldNotContain("self-hosted");
        yaml.ShouldNotContain(": write");
        yaml.ShouldNotContain("secrets.");
    }

    /// <summary>
    /// The workflow's own prose about the matrix counts the matrix, and its liveness claim survives
    /// a <c>pending</c> row.
    /// </summary>
    /// <remarks>
    /// Two sentences in <c>fuzz-nightly.yml</c> state a cardinal — the MATRIX INVARIANT in the
    /// header and the note above <c>target:</c> — and both were written when every row was live.
    /// Adding a row moves the <c>target:</c> list and FS-12 §14.1, both of which are asserted
    /// above; the sentences counting them are YAML comments that nothing read, so they stayed
    /// behind saying "the eight M1 targets ... all eight are live today" beside a nine-entry
    /// matrix whose ninth row is pending. A comment is the only documentation a reader of this
    /// file has, so it is held to the same list the job runs on.
    /// </remarks>
    [Fact]
    public void The_workflows_own_prose_counts_the_matrix_it_sits_above()
    {
        string yaml = Workflow();
        int targets = MatrixTargets().Length;
        string[] pending = Fs12TargetTable.HarnessNamesInState(Fs12TargetTable.Pending);

        string spelled = Spelled(targets);
        yaml.ShouldContain(
            $"the {spelled} M1 targets, no more and no fewer",
            Case.Sensitive,
            $"The MATRIX INVARIANT comment counts the matrix, which now has {targets} entries. It "
                + "is the same sentence FS-12 §14.1 states, and the two have to spell the same "
                + "number.");

        // The liveness half. A matrix carrying a pending row may not say every row is live — that
        // is precisely the coverage hole the pending State exists to keep visible.
        if (pending.Length == 0)
        {
            yaml.ShouldNotContain(
                "is FS-12 §14.1's one `pending` row",
                Case.Sensitive,
                "No row is pending any more, so the note above `target:` describes a skip that no "
                    + "longer happens. Say that every row is live instead.");
            return;
        }

        yaml.ShouldContain(
            $"{Spelled(targets - pending.Length)} of the {spelled} are live today",
            Case.Sensitive,
            $"FS-12 §14.1 calls [{string.Join(", ", pending)}] pending, so the note above `target:` "
                + $"may not claim all {targets} are live — the nightly skips the pending ones and "
                + "the comment is where a reader learns why.");

        foreach (string name in pending)
        {
            yaml.ShouldContain(
                $"`{name}`",
                Case.Sensitive,
                $"'{name}' is pending and the comment above `target:` names the pending rows, so a "
                    + "reader can tell which entry the nightly is expected to skip.");
        }
    }

    /// <summary>
    /// The workflow's comments spell their counts as words. Spelled from the matrix rather than
    /// hard-coded, so the assertion above moves with the list it reads.
    /// </summary>
    /// <param name="value">The count to spell.</param>
    /// <returns>The English word for <paramref name="value"/>.</returns>
    private static string Spelled(int value)
    {
        string[] words =
        [
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
            "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen",
            "seventeen", "eighteen", "nineteen", "twenty", "twenty-one", "twenty-two",
        ];

        value.ShouldBeInRange(
            0,
            words.Length - 1,
            $"The {RepoTree.NightlyWorkflow} matrix has grown past the spelled range; extend it.");
        return words[value];
    }

    [Fact]
    public void The_nightly_budget_still_fits_inside_the_FS12_ceiling()
    {
        // FS-12 §14.4 commits to a 4-hour total. The targets run in parallel, so the binding
        // number is the per-job timeout, and 235 minutes is what leaves room under it.
        string yaml = Workflow();

        yaml.ShouldContain("timeout-minutes: 235");
        yaml.ShouldContain("BUDGET_MINUTES");
    }

    /// <summary>The workflow text.</summary>
    /// <returns>The file contents.</returns>
    private static string Workflow() => File.ReadAllText(RepoTree.Absolute(RepoTree.NightlyWorkflow));

    /// <summary>The <c>target:</c> matrix values.</summary>
    /// <returns>The entries, in declaration order.</returns>
    private static string[] MatrixTargets()
    {
        Match match = Regex.Match(Workflow(), @"^\s*target:\s*\[(?<values>[^\]]*)\]", RegexOptions.Multiline);

        match.Success.ShouldBeTrue($"No `target: [...]` matrix line in {RepoTree.NightlyWorkflow}.");
        return [.. match.Groups["values"].Value
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    }
}
