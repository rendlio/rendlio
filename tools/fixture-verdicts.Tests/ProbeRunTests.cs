using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>
/// The probe verb's census walk — selection, bookkeeping, and the rewrite of the ledger — driven
/// through <see cref="ProbeRun.Refresh"/> with a stub opener. Everything the driver does except the
/// COM call is reachable this way, on any machine, with no Office installed: the round-1 review
/// found a null dereference in this loop that no test could have caught, because the loop had no
/// test at all.
/// </summary>
public sealed class ProbeRunTests
{
    /// <summary>The Excel a probed row records. Stubbed, so it is a constant rather than a reading.</summary>
    private const string Build = "16.0.20326";

    /// <summary>
    /// A second workbook in the same fixture directory. Ordinal order puts it BEFORE
    /// <c>input.xlsx</c> ('-' is 0x2D, '.' is 0x2E), which is the order the ledger has to list them
    /// in. Three directories in the real tree hold two workbooks like this, so "a fixture with a
    /// sibling" is the ordinary shape, not a contrived one.
    /// </summary>
    private const string Sibling = "spec/fixtures/PARSE/thing/input-second.xlsx";

    [Fact]
    public void A_path_filtered_run_does_not_crash_on_a_workbook_that_has_no_row()
    {
        // The round-1 High. `--path` selects by path comparison alone, so every OTHER workbook takes
        // the not-selected branch — including one the ledger has never seen, whose row is null.
        using var repo = TestRepo.Clean();
        repo.WriteWorkbook(Sibling, "workbook-b");

        Probe run = Probed(repo, pathFilter: TestRepo.DefaultWorkbook);

        run.ExitCode.ShouldBe(0);
        run.HandedOver.ShouldBe([TestRepo.DefaultWorkbook]);

        // The unrowed sibling is left out rather than invented: nothing declared it, so the gate is
        // where it surfaces, with the message that tells a developer to record it.
        Rows(repo).Select(row => row.Path).ShouldBe([TestRepo.DefaultWorkbook]);
        ToolRun gate = repo.Run("check");
        gate.Codes.ShouldBe(["XLV030"]);
        gate.Stderr.ShouldContain(Sibling);
    }

    [Fact]
    public void A_row_the_path_filter_passed_over_is_not_reported_as_unsafe()
    {
        // Saying "skipped (unsafe)" about a row the operator simply did not ask about is a false
        // statement about a hazard — and on the real tree that is every row but the one named.
        using var repo = TestRepo.Clean();
        string sibling = repo.WriteWorkbook(Sibling, "workbook-b");
        string thing = WorkbookCensus.HashFile(repo.Absolute(TestRepo.DefaultWorkbook));
        repo.WriteLedger(Ledger(TestRepo.Row(Sibling, sibling), TestRepo.Row(TestRepo.DefaultWorkbook, thing)));

        Probe run = Probed(repo, pathFilter: TestRepo.DefaultWorkbook);

        run.ExitCode.ShouldBe(0);
        run.HandedOver.ShouldBe([TestRepo.DefaultWorkbook]);
        run.Stdout.ShouldNotContain("skipped (unsafe)");
        run.Stdout.ShouldContain("1 row(s) not selected by --path");
        run.Stdout.ShouldContain("0 unsafe-to-probe row(s) skipped");

        // "Leaves every other row alone" (README §2), asserted rather than assumed.
        Rows(repo).Select(row => row.Path).ShouldBe([Sibling, TestRepo.DefaultWorkbook]);
        repo.Run("check").ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_full_sweep_says_nothing_about_a_path_filter_it_was_not_given()
    {
        using var repo = TestRepo.Clean();

        Probe run = Probed(repo);

        run.Stdout.ShouldContain("1 workbook(s) probed in Excel 16.0.20326 (1 opened, 0 refused)");
        run.Stdout.ShouldNotContain("not selected");
    }

    [Fact]
    public void The_summary_counts_a_refusal_as_a_refusal_rather_than_as_an_opening()
    {
        // Round-2 finding 9. The stub opens one workbook and refuses the other, so a summary that
        // reported the total as "opened" — as it did — is caught by the numbers rather than by the
        // wording alone. Every earlier assertion on this line stubbed an opener, so it passed for
        // the wrong reason.
        using var repo = TestRepo.Clean();
        string sibling = repo.WriteWorkbook(Sibling, "workbook-b");
        string thing = WorkbookCensus.HashFile(repo.Absolute(TestRepo.DefaultWorkbook));
        repo.WriteLedger(Ledger(
            TestRepo.Row(Sibling, sibling, Verdict.RefusesByDesign),
            TestRepo.Row(TestRepo.DefaultWorkbook, thing)));

        Probe run = Probed(repo, opens: path => !string.Equals(path, Sibling, StringComparison.Ordinal));

        run.Stdout.ShouldContain("2 workbook(s) probed in Excel 16.0.20326 (1 opened, 1 refused)");
        run.Stdout.ShouldNotContain("workbook(s) opened in Excel");
    }

    [Fact]
    public void An_unsafe_row_is_declined_by_name_and_keeps_the_verdict_it_declared()
    {
        // The hash still moves: hashing is a file read, so a regenerated hazardous fixture can be
        // re-pinned without ever handing it to Office.
        using var repo = TestRepo.Clean();
        DeclareUnsafe(repo, content: "workbook-a");
        string regenerated = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a-regenerated");

        Probe run = Probed(repo);

        run.ExitCode.ShouldBe(0);
        run.HandedOver.ShouldBeEmpty();
        run.Stdout.ShouldContain("skipped (unsafe)   " + TestRepo.DefaultWorkbook);
        run.Stdout.ShouldContain("1 unsafe-to-probe row(s) skipped");

        VerdictRow row = Rows(repo).ShouldHaveSingleItem();
        row.Sha256.ShouldBe(regenerated);
        row.Verdict.ShouldBe(Verdict.RefusesByDesign);
        row.ExcelBuild.ShouldBeNull("a row that was never opened cannot start naming an Excel build");
    }

    [Fact]
    public void Include_unsafe_hands_the_hazardous_row_over_after_all()
    {
        using var repo = TestRepo.Clean();
        DeclareUnsafe(repo, content: "workbook-a");

        Probe run = Probed(repo, includeUnsafe: true);

        run.HandedOver.ShouldBe([TestRepo.DefaultWorkbook]);
        run.Stdout.ShouldContain("0 unsafe-to-probe row(s) skipped");
    }

    [Fact]
    public void A_named_path_is_its_own_opt_in_for_a_hazardous_row()
    {
        // README §2: naming a file explicitly IS the opt-in. Pinned because the alternative reading
        // — that --path also needs --include-unsafe — is just as defensible and would be a silent
        // behaviour change for the one operator command that exists for this row.
        using var repo = TestRepo.Clean();
        DeclareUnsafe(repo, content: "workbook-a");

        Probed(repo, pathFilter: TestRepo.DefaultWorkbook).HandedOver.ShouldBe([TestRepo.DefaultWorkbook]);
    }

    [Fact]
    public void A_discovered_workbook_is_added_with_the_placeholder_and_the_run_does_not_end_clean()
    {
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");

        Probe run = Probed(repo);

        run.ExitCode.ShouldBe(1, "a row nobody has declared yet is not a finished probe run");
        run.Stdout.ShouldContain("ADDED              " + TestRepo.DefaultWorkbook);
        run.Stdout.ShouldContain("spec/excel-verdicts.json rewritten");

        VerdictRow row = Rows(repo).ShouldHaveSingleItem();
        row.Sha256.ShouldBe(sha);
        row.Verdict.ShouldBe(Verdict.Opens);
        row.ExcelBuild.ShouldBe(Build);
        row.Evidence.ShouldBe(ProbeRun.EvidencePlaceholder);
    }

    [Fact]
    public void A_second_run_over_the_placeholder_it_wrote_is_idempotent_but_still_not_clean()
    {
        // Round-1 finding 2: the placeholder must not block the NEXT probe run, or a run that
        // discovered two fixtures could not be repeated until both had been hand-edited. It must
        // also not let that run look finished.
        using var repo = TestRepo.Create();
        repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        Probed(repo);

        Probe again = Probed(repo);

        again.ExitCode.ShouldBe(1);
        again.Stdout.ShouldContain("TODO evidence      " + TestRepo.DefaultWorkbook);
        again.Stdout.ShouldContain("spec/excel-verdicts.json unchanged");
        again.Stdout.ShouldNotContain("ADDED");
        Rows(repo).ShouldHaveSingleItem().Evidence.ShouldBe(ProbeRun.EvidencePlaceholder);
    }

    [Fact]
    public void The_probe_verb_reaches_its_work_with_a_placeholder_in_the_ledger()
    {
        // The same finding, asserted through the real entry point and still without Excel: an
        // unknown --path is refused INSIDE the probe verb, before the platform check and before any
        // COM call, so reaching that message proves the load did not stop at XLV023.
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, sha, evidence: ProbeRun.EvidencePlaceholder));

        ToolRun run = repo.Run("probe", "--path", "spec/fixtures/PARSE/nope/input.xlsx");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("is not a committed workbook under spec/");
        run.Codes.ShouldBeEmpty("the load must not have stopped at XLV023");

        // And the gate still refuses to ship it, which is the half that must not weaken.
        repo.Run("check").Codes.ShouldBe(["XLV023"]);
    }

    [Fact]
    public void A_second_run_over_the_undeclared_refusal_it_wrote_still_reaches_excel()
    {
        // Round-2 finding 8, the second instance of the same defect: a workbook Excel refuses and
        // nothing declares gets a row with no remediation — the probe writes exactly that — and the
        // loader used to reject it, so the run that FOUND the bad fixture could not be repeated
        // until somebody hand-edited the file it had just written.
        using var repo = TestRepo.Create();
        repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        Probed(repo, opens: _ => false).ExitCode.ShouldBe(1);
        Rows(repo).ShouldHaveSingleItem().Verdict.ShouldBe(Verdict.RefusesUndeclared);
        Rows(repo).ShouldHaveSingleItem().Remediation.ShouldBeNull();

        Probe again = Probed(repo, opens: _ => false);

        // Handed to Excel, not merely loaded: the whole failure was that the second run never got
        // this far.
        again.HandedOver.ShouldBe([TestRepo.DefaultWorkbook]);
        again.Stdout.ShouldContain("spec/excel-verdicts.json unchanged");
        again.ExitCode.ShouldBe(1, "the row still has no owner, so the run is still not finished");
    }

    [Fact]
    public void The_probe_verb_reaches_its_work_with_an_unowned_refusal_in_the_ledger()
    {
        // The same finding through the real entry point: reaching the --path usage refusal, which
        // lives INSIDE the probe verb, proves Program.Dispatch got past the load.
        using var repo = TestRepo.Create();
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");
        repo.WriteLedger(TestRepo.Row(TestRepo.DefaultWorkbook, sha, Verdict.RefusesUndeclared));

        ToolRun run = repo.Run("probe", "--path", "spec/fixtures/PARSE/nope/input.xlsx");

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldContain("is not a committed workbook under spec/");
        run.Codes.ShouldBeEmpty("the load must not have stopped at XLV017");

        // And the gate still refuses to ship it.
        ToolRun gate = repo.Run("check");
        gate.Codes.ShouldBe(["XLV017"]);
        gate.Stderr.ShouldContain("must name the open work item that owns fixing it");
    }

    [Fact]
    public void A_row_whose_workbook_is_gone_is_dropped_and_reported()
    {
        using var repo = TestRepo.Clean();
        repo.Delete(TestRepo.DefaultWorkbook);

        Probe run = Probed(repo);

        run.ExitCode.ShouldBe(1);
        run.HandedOver.ShouldBeEmpty();
        run.Stdout.ShouldContain("DROPPED            " + TestRepo.DefaultWorkbook);
        Rows(repo).ShouldBeEmpty();
    }

    [Fact]
    public void A_workbook_that_stopped_opening_becomes_an_undeclared_refusal_the_gate_will_not_pass()
    {
        // The whole point of the mechanism, end to end: an accidentally-invalid workbook cannot come
        // out of a probe run looking fine. XLV100 on stderr for the human, and a row that fails the
        // gate until somebody owns it.
        using var repo = TestRepo.Clean();

        Probe run = Probed(repo, opens: _ => false);

        run.ExitCode.ShouldBe(1);
        run.Stderr.ShouldContain("XLV100: " + TestRepo.DefaultWorkbook);
        run.Stderr.ShouldContain("recorded verdict was opens, desktop Excel now says refuses-undeclared");
        run.Stdout.ShouldContain("refuses            " + TestRepo.DefaultWorkbook);

        ToolRun gate = repo.Run("check");
        gate.ExitCode.ShouldBe(1);
        gate.Codes.ShouldBe(["XLV017"]);
    }

    [Fact]
    public void A_declared_refusal_that_refuses_again_leaves_the_ledger_untouched()
    {
        using var repo = TestRepo.Clean(Verdict.RefusesByDesign);

        Probe run = Probed(repo, opens: _ => false);

        run.ExitCode.ShouldBe(0);
        run.Stderr.ShouldBeEmpty("a refusal that was declared is not news");
        Rows(repo).ShouldHaveSingleItem().Verdict.ShouldBe(Verdict.RefusesByDesign);

        // And again, now that the file on disk is the renderer's own output: no diff at all. That is
        // the idempotence the contract promises, minus the Excel half.
        Probed(repo, opens: _ => false).Stdout.ShouldContain("spec/excel-verdicts.json unchanged");
    }

    [Fact]
    public void A_remediation_pointer_is_dropped_when_the_row_stops_being_a_defect()
    {
        // Otherwise a fixed fixture would need a second hand-edit to pass the gate (XLV018).
        using var repo = TestRepo.Clean();
        string sha = WorkbookCensus.HashFile(repo.Absolute(TestRepo.DefaultWorkbook));
        repo.WriteLedger(TestRepo.Row(
            TestRepo.DefaultWorkbook,
            sha,
            Verdict.RefusesUndeclared,
            remediation: "8dea97f773c14662bcfc5429bdbdb873 — Bug: something owns this"));

        Probed(repo).ExitCode.ShouldBe(1, "the verdict moved, so a human is told");

        VerdictRow row = Rows(repo).ShouldHaveSingleItem();
        row.Verdict.ShouldBe(Verdict.Opens);
        row.Remediation.ShouldBeNull();
        repo.Run("check").ExitCode.ShouldBe(0);
    }

    /// <summary>What one stubbed probe run produced.</summary>
    /// <param name="ExitCode">The tool exit code.</param>
    /// <param name="Stdout">The per-workbook log, LF-normalised.</param>
    /// <param name="Stderr">The divergence notices, LF-normalised.</param>
    /// <param name="HandedOver">Repo-relative paths handed to the opener, in order — NOT the ones that opened.</param>
    private sealed record Probe(int ExitCode, string Stdout, string Stderr, IReadOnlyList<string> HandedOver);

    /// <summary>
    /// Runs the census walk against a temp repo with a stub opener in place of Excel.
    /// </summary>
    /// <param name="repo">The tree to walk.</param>
    /// <param name="pathFilter">The <c>--path</c> value, or null for a full sweep.</param>
    /// <param name="includeUnsafe">Whether hazardous rows are handed over.</param>
    /// <param name="opens">
    /// What the stub Excel says about each workbook, by repo-relative path; null means every one of
    /// them loads. A predicate rather than one flag so a run can mix outcomes, which is what the
    /// summary counts have to be asserted against.
    /// </param>
    /// <returns>The run.</returns>
    private static Probe Probed(
        TestRepo repo,
        string? pathFilter = null,
        bool includeUnsafe = false,
        Func<string, bool>? opens = null)
    {
        VerdictLedger.Result loaded = VerdictLedger.Load(repo.Root);
        IReadOnlyList<VerdictRow> rows = loaded.Rows.ShouldNotBeNull(string.Join('\n', loaded.Findings));
        WorkbookCensus.Result census = WorkbookCensus.Walk(repo.Root);
        census.Findings.ShouldBeEmpty();

        var handedOver = new List<string>();
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = ProbeRun.Refresh(
            repo.Root,
            rows,
            census.Workbooks,
            includeUnsafe,
            pathFilter,
            Build,
            absolute =>
            {
                string relative = RepoLocator.Relative(repo.Root, absolute);
                handedOver.Add(relative);
                bool loads = opens is null || opens(relative);
                return new OpenOutcome(loads, loads ? "" : "Open method of Workbooks class failed");
            },
            stdout,
            stderr);

        return new Probe(exit, Normalise(stdout.ToString()), Normalise(stderr.ToString()), handedOver);
    }

    /// <summary>The ledger as it stands on disk after a run.</summary>
    /// <param name="repo">The tree.</param>
    /// <returns>The rows.</returns>
    private static IReadOnlyList<VerdictRow> Rows(TestRepo repo)
    {
        VerdictLedger.Result loaded = VerdictLedger.Load(repo.Root);
        return loaded.Rows.ShouldNotBeNull(string.Join('\n', loaded.Findings));
    }

    /// <summary>Rewrites the tree's one row as an unsafe-to-probe by-design refusal.</summary>
    /// <param name="repo">The tree.</param>
    /// <param name="content">The bytes to give the workbook.</param>
    private static void DeclareUnsafe(TestRepo repo, string content)
    {
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, content);
        repo.WriteLedger(TestRepo.Row(
            TestRepo.DefaultWorkbook,
            sha,
            Verdict.RefusesByDesign,
            excelBuild: null,
            unsafeToProbe: true));
    }

    /// <summary>Joins several one-row arrays into one, in the order given.</summary>
    /// <param name="rows">One-element JSON arrays from <see cref="TestRepo.Row"/>.</param>
    /// <returns>A JSON array of all the rows.</returns>
    private static string Ledger(params string[] rows) =>
        "[" + string.Join(", ", rows.Select(static row => row[1..^1])) + "]";

    private static string Normalise(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
