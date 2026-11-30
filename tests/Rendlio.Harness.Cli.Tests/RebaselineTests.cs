using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §7's <c>harness rebaseline</c>: §2.4 step 3's oracle-vs-oracle diff, the review report
/// step 4 is carried out on, and step 2's retention report.
/// </summary>
/// <remarks>
/// <para><strong>Nothing here scores a corpus file.</strong> The trees are two halves of the
/// committed <c>spec/fixtures/HARNESS/</c> pairs copied into a temp repository whose attestation is
/// true of that directory and of nothing else — the arrangement <see cref="ScoreVerbTests"/> uses,
/// and for the same reason: no corpus file has ever been scored, so this is the only view of the
/// measuring path that exists. Neither RUBRIC §12's signature (RE-1144) nor the oracle pin set at
/// the rig's commissioning (RE-1143) changed that; between them they moved which gate a corpus run
/// stops at, twice.</para>
/// <para><strong>What each row borrows.</strong> A file's band and its finding codes are already
/// derived, per pair, in that pair's own README and already held against RUBRIC by
/// <c>ScoreDocumentTests</c>. What is under test here is the <em>tree</em> layer above them: which
/// ids get compared, which get reviewed, what the report says, and what it refuses to propose.</para>
/// </remarks>
public sealed class RebaselineTests
{
    [Theory]
    [InlineData("--old", "16.0.19029.20144", RebaselineRepo.NewBuild)]
    [InlineData("--old", "MEC", RebaselineRepo.NewBuild)]
    [InlineData("--new", RebaselineRepo.OldBuild, "16.0.20228.20190-MEC-x")]
    public void A_build_that_is_not_a_build_and_channel_pair_is_an_infrastructure_error(
        string option,
        string oldBuild,
        string newBuild)
    {
        // §2.3 keys a tree on both halves and §2.4 moves them together, so a value naming only the
        // build could not name a directory. Refused before anything is read: exit 2 is "nothing was
        // judged", and a command line that does not resolve to two trees judged nothing.
        using var repo = new RebaselineRepo();

        ToolRun run = repo.Rebaseline(oldBuild, newBuild);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty();
        run.Stderr.ShouldContain(option + " '");
        run.Stderr.ShouldContain("is not a <build>-<channelCode>");
    }

    [Fact]
    public void Comparing_a_build_with_itself_is_refused_rather_than_answered_with_zero()
    {
        // "0 files changed" is exactly what a genuinely unchanged re-baseline reports, so answering
        // this that way would make the two indistinguishable in a log.
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001");

        ToolRun run = repo.Rebaseline(RebaselineRepo.OldBuild, RebaselineRepo.OldBuild);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("--old and --new are both " + RebaselineRepo.OldBuild);
    }

    [Fact]
    public void A_tree_that_is_not_there_is_an_infrastructure_error_naming_it()
    {
        using var repo = new RebaselineRepo();
        repo.WithFile(RebaselineRepo.OldBuild, "PUB-0001");

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("no oracle tree at");
        run.Stderr.ShouldContain(RebaselineRepo.NewBuild);
    }

    [Fact]
    public void Two_trees_with_no_id_in_common_compare_nothing_and_say_so()
    {
        // The rule every other verb applies to an empty input: a run that measured nothing must
        // never report that nothing changed. Both trees exist and both hold a file, so the empty
        // intersection is the only thing wrong.
        using var repo = new RebaselineRepo();
        repo.WithFile(RebaselineRepo.OldBuild, "PUB-0001").WithFile(RebaselineRepo.NewBuild, "PUB-0002");

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("there is nothing to compare");
        run.Codes.ShouldNotContain("HRN011");
    }

    [Fact]
    public void Two_unchanged_trees_report_no_file_to_review()
    {
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001").WithUnchanged("PUB-0002");

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.StderrLines.ShouldContain(
            "HRN011: Re-baseline diff: 0 files changed between " + RebaselineRepo.OldBuild + " and "
                + RebaselineRepo.NewBuild + "; review required");
        run.Stdout.ShouldContain("2 files compared, 0 worse than band A");

        using var report = JsonDocument.Parse(repo.Report(RebaselineReports.JsonFileName));
        report.RootElement.GetProperty("review").GetArrayLength().ShouldBe(0);
        report.RootElement.GetProperty("unchanged").GetInt32().ShouldBe(2);
    }

    [Fact]
    public void A_drifted_file_is_the_only_row_of_the_review_list()
    {
        // FS-13 §2.4 step 3: every file worse than band A goes to review, and no others. Two
        // identical files beside the drifted one is what makes "and no others" a measurement rather
        // than an assumption.
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001").WithDrifted("PUB-0002").WithUnchanged("PUB-0003");

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.StderrLines.ShouldContain(
            "HRN011: Re-baseline diff: 1 files changed between " + RebaselineRepo.OldBuild + " and "
                + RebaselineRepo.NewBuild + "; review required");
        run.Stdout.ShouldContain("3 files compared, 1 worse than band A");
        run.Stdout.ShouldContain("PUB-0002 band B — " + FindingCodes.EdgeDrift);

        using var report = JsonDocument.Parse(repo.Report(RebaselineReports.JsonFileName));
        JsonElement review = report.RootElement.GetProperty("review");

        review.GetArrayLength().ShouldBe(1);
        review[0].GetProperty("id").GetString().ShouldBe("PUB-0002");
        review[0].GetProperty("band").GetString().ShouldBe("B");
        review[0].GetProperty("criticals").GetInt32().ShouldBe(0);
        review[0].GetProperty("majors").GetInt32().ShouldBe(1);
        review[0].GetProperty("worstFindings")
            .EnumerateArray()
            .Select(finding => finding.GetProperty("code").GetString())
            .ShouldBe([FindingCodes.EdgeDrift]);
    }

    [Fact]
    public void The_report_is_written_in_both_forms_under_the_runs_path()
    {
        // FS-13 §1.2's runs/rebaseline/<old>__<new>/. Not under an engine version, because a
        // re-baseline has no engine: both sides are Excel.
        using var repo = new RebaselineRepo();
        repo.WithDrifted("PUB-0002");

        repo.Rebaseline().ExitCode.ShouldBe(Program.ExitPass);

        File.Exists(Path.Combine(repo.ReportDirectory(), RebaselineReports.JsonFileName)).ShouldBeTrue();
        File.Exists(Path.Combine(repo.ReportDirectory(), RebaselineReports.MarkdownFileName)).ShouldBeTrue();

        string markdown = repo.Report(RebaselineReports.MarkdownFileName);
        markdown.ShouldStartWith(
            "# Re-baseline review — " + RebaselineRepo.OldBuild + " → " + RebaselineRepo.NewBuild);
        markdown.ShouldContain("| PUB-0002 | B |");
        markdown.ShouldEndWith("\n");
    }

    [Fact]
    public void The_two_step_four_classifications_are_offered_and_left_empty()
    {
        // §2.4 step 4 is a human's. The harness names the two outcomes it is choosing between and
        // fills in neither: a classification the harness wrote would be the automation the FS
        // declines to specify, wearing a reviewer's name.
        using var repo = new RebaselineRepo();
        repo.WithDrifted("PUB-0002");

        repo.Rebaseline().ExitCode.ShouldBe(Program.ExitPass);

        using var report = JsonDocument.Parse(repo.Report(RebaselineReports.JsonFileName));
        JsonElement root = report.RootElement;

        root.GetProperty("classifications")
            .EnumerateArray()
            .Select(entry => entry.GetString())
            .ShouldBe([RebaselineReports.ExcelChange, RebaselineReports.RigFault], ignoreOrder: false);
        root.GetProperty("protocol").GetString().ShouldBe(RebaselineReports.Protocol);

        JsonElement row = root.GetProperty("review")[0];
        foreach (string field in (string[])["classification", "reviewer", "classifiedOn", "note"])
        {
            row.GetProperty(field).ValueKind.ShouldBe(JsonValueKind.Null, field);
        }

        // And the reviewers' own copy has a column for each of them, or the verdicts end up in a
        // chat window.
        repo.Report(RebaselineReports.MarkdownFileName)
            .ShouldContain("| Classification | Reviewer | Classified on | Note |");
    }

    [Fact]
    public void An_id_only_one_tree_holds_is_reported_and_not_compared()
    {
        // §2.4 step 2 re-exports the FULL corpus, so a short tree is an export that has not
        // finished. Reported, and the run still reviews everything that did export: refusing outright
        // would withhold the review the operator is waiting for.
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001")
            .WithFile(RebaselineRepo.OldBuild, "PUB-0002")
            .WithFile(RebaselineRepo.NewBuild, "PUB-0003");

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("1 file compared");
        run.Stdout.ShouldContain(
            "PUB-0002 is in " + RebaselineRepo.OldBuild + " and not in " + RebaselineRepo.NewBuild);
        run.Stdout.ShouldContain(
            "PUB-0003 is in " + RebaselineRepo.NewBuild + " and not in " + RebaselineRepo.OldBuild);

        using var report = JsonDocument.Parse(repo.Report(RebaselineReports.JsonFileName));
        report.RootElement.GetProperty("filesCompared").GetInt32().ShouldBe(1);
        report.RootElement.GetProperty("unpaired")
            .EnumerateArray()
            .Select(file => file.GetProperty("id").GetString())
            .ShouldBe(["PUB-0002", "PUB-0003"], ignoreOrder: false);
    }

    [Fact]
    public void A_pdf_with_no_sidecar_is_not_an_id_of_its_tree()
    {
        // §2.2 rule 3: a PDF whose sidecar is missing cannot be tied to a build, so it is not a
        // baseline anything may be measured against — and here it would be measured against another
        // build's file of the same name, which is the one comparison a re-baseline must not make
        // silently.
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001")
            .WithFile(RebaselineRepo.OldBuild, "PUB-0002")
            .WithFile(RebaselineRepo.NewBuild, "PUB-0002", sidecar: false);

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("1 file compared");
        run.Stdout.ShouldContain(
            "PUB-0002 is in " + RebaselineRepo.OldBuild + " and not in " + RebaselineRepo.NewBuild);
    }

    [Fact]
    public void Retention_never_proposes_the_pinned_build_or_either_side_of_the_diff()
    {
        // §2.4 step 2 keeps the last 2 builds, and OracleBaseline.Retain reports what MAY go. Three
        // trees exist here and the oldest is outside the window — but it is also the pin, so the run
        // withholds it: a pinned build outside the window is a rig fault to resolve rather than a
        // tree to delete.
        using var repo = new RebaselineRepo(pinned: OlderBuild);
        repo.WithUnchanged("PUB-0001").WithFile(OlderBuild, "PUB-0001");

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitPass);

        using var report = JsonDocument.Parse(repo.Report(RebaselineReports.JsonFileName));
        JsonElement retention = report.RootElement.GetProperty("retention");

        retention.GetProperty("keep").GetInt32().ShouldBe(OracleBaseline.RetainedBuilds);
        retention.GetProperty("retained")
            .EnumerateArray()
            .Select(tree => tree.GetString())
            .ShouldBe([RebaselineRepo.NewBuild, RebaselineRepo.OldBuild], ignoreOrder: false);
        retention.GetProperty("droppable").GetArrayLength().ShouldBe(0);

        string reason = retention.GetProperty("withheld")
            .EnumerateArray()
            .Select(withheld => withheld.GetString()!)
            .ShouldHaveSingleItem();

        // The withholding, and then the REASON for it. Two branches withhold a tree and only one is
        // right here — this one is the pin and is not a side of the diff — so a run that withheld it
        // with the other branch's sentence would send the operator to a review report instead of to
        // the configuration. An assertion that only looked for the tree's name would stay green
        // through exactly that, and through the two branches collapsing into one message.
        reason.ShouldStartWith(OlderBuild);
        reason.ShouldContain(RepoLocator.ConfigRelativePath);
        reason.ShouldContain("rig fault");
        reason.ShouldNotContain("side of this diff");
    }

    [Fact]
    public void A_tree_outside_the_window_that_nothing_needs_may_be_pruned()
    {
        // The other side of the row above: with no pin and four trees, the two oldest are outside
        // the window and neither is a side of this diff, so both are proposed. Without this the
        // withholding above would be satisfied by a run that never proposes anything.
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001")
            .WithFile("16.0.18000.10000-MEC", "PUB-0001")
            .WithFile("16.0.17000.10000-MEC", "PUB-0001");

        repo.Rebaseline().ExitCode.ShouldBe(Program.ExitPass);

        using var report = JsonDocument.Parse(repo.Report(RebaselineReports.JsonFileName));
        JsonElement retention = report.RootElement.GetProperty("retention");

        retention.GetProperty("droppable")
            .EnumerateArray()
            .Select(tree => tree.GetString())
            .ShouldBe(["16.0.18000.10000-MEC", "16.0.17000.10000-MEC"], ignoreOrder: false);
        retention.GetProperty("withheld").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public void An_unsigned_rubric_refuses_before_a_tree_is_read_and_writes_nothing()
    {
        // An oracle-vs-oracle diff over corpus trees is scoring output — the bands are RUBRIC §6's —
        // so an unsigned RUBRIC §12 stops it, with nothing written. A refusal that arrived after the
        // report had been written would be a refusal to publish. Driven on a synthetic UNSIGNED
        // repository because the committed configuration is signed (RE-1144): that is the only way
        // this arm is still reachable, and the gate re-arms if the date goes back to null.
        using var repo = new RebaselineRepo(signed: false);
        repo.WithUnchanged("PUB-0001").WithDrifted("PUB-0002");

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty();
        run.Stderr.ShouldContain("RUBRIC §12");
        run.Stderr.ShouldContain("rubric.signedDate");
        run.Codes.ShouldNotContain("HRN011");
        Directory.Exists(Path.Combine(repo.Root, "runs")).ShouldBeFalse();
    }

    [Fact]
    public void An_attestation_for_a_version_the_document_does_not_state_is_refused()
    {
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001");

        string config = Path.Combine(repo.Root, "spec", "harness-config.yaml");
        File.WriteAllText(
            config,
            File.ReadAllText(config).Replace(
                "  version: " + repo.RubricVersion,
                "  version: 9.9.9",
                StringComparison.Ordinal));

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("9.9.9");
        run.Stderr.ShouldContain(repo.RubricVersion);
    }

    [Fact]
    public void Two_runs_over_one_pair_of_trees_write_identical_bytes()
    {
        // Determinism is a product feature (FS-00 §3 R4) and this project carries no clock, so a
        // reviewer can diff a re-run against the run they were reading. The report has no timestamp
        // for exactly that reason.
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001").WithDrifted("PUB-0002");

        repo.Rebaseline().ExitCode.ShouldBe(Program.ExitPass);
        string first = repo.Report(RebaselineReports.JsonFileName);
        string firstMarkdown = repo.Report(RebaselineReports.MarkdownFileName);

        ToolRun second = repo.Rebaseline();

        second.ExitCode.ShouldBe(Program.ExitPass);
        repo.Report(RebaselineReports.JsonFileName).ShouldBe(first);
        repo.Report(RebaselineReports.MarkdownFileName).ShouldBe(firstMarkdown);
    }

    [Fact]
    public void The_report_names_the_pin_move_the_review_authorises()
    {
        // §2.4 step 5 is an edit a person makes, so the report says which edit — and says that the
        // configuration will refuse it without the log entry. An operator who reads "review complete"
        // and nothing else edits one of the two files.
        using var repo = new RebaselineRepo();
        repo.WithDrifted("PUB-0002");

        ToolRun run = repo.Rebaseline();

        foreach (string expected in (string[])
            [
                "FS-13 §2.4 step 5",
                RebaselineLog.RelativePath,
                RebaselineRepo.NewBuild,
                RebaselineLog.ConfigKey,
            ])
        {
            run.Stdout.ShouldContain(expected);
            repo.Report(RebaselineReports.MarkdownFileName).ShouldContain(expected);
        }
    }

    /// <summary>The build older than <see cref="RebaselineRepo.OldBuild"/> the retention rows use.</summary>
    private const string OlderBuild = "16.0.18000.10000-MEC";

    /// <summary>The oldest, so that four trees put two of them outside §2.4 step 2's window.</summary>
    private const string OldestBuild = "16.0.17000.10000-MEC";

    /// <summary>A document pdfium refuses, from <c>DiffPipelineTests</c>' own step-2 failure row.</summary>
    private static readonly byte[] Unrasterisable = "%PDF-1.7 and then nothing that parses"u8.ToArray();

    [Fact]
    public void Both_sides_of_the_diff_are_withheld_when_the_window_has_moved_past_them()
    {
        // The other branch of the withholding above, which the pinned row cannot reach: for a SIDE
        // of the diff to fall outside §2.4 step 2's window there have to be two NEWER trees than it.
        // Four trees and a review of the two oldest is that shape — re-reading an older re-baseline
        // after two builds have landed since — and neither side may be proposed, because the review
        // being written is read from both. Nothing is pinned here, so the pin's reason cannot be what
        // withholds them.
        using var repo = new RebaselineRepo();
        repo.WithFile(OldestBuild, "PUB-0001")
            .WithFile(OlderBuild, "PUB-0001")
            .WithFile(RebaselineRepo.OldBuild, "PUB-0001")
            .WithFile(RebaselineRepo.NewBuild, "PUB-0001");

        ToolRun run = repo.Rebaseline(OldestBuild, OlderBuild);

        run.ExitCode.ShouldBe(Program.ExitPass);

        string json = repo.Report(RebaselineReports.JsonFileName, OldestBuild, OlderBuild);
        using var report = JsonDocument.Parse(json);
        JsonElement retention = report.RootElement.GetProperty("retention");

        retention.GetProperty("retained")
            .EnumerateArray()
            .Select(tree => tree.GetString())
            .ShouldBe([RebaselineRepo.NewBuild, RebaselineRepo.OldBuild], ignoreOrder: false);
        retention.GetProperty("droppable").GetArrayLength().ShouldBe(0);

        string[] withheld =
        [
            .. retention.GetProperty("withheld").EnumerateArray().Select(reason => reason.GetString()!),
        ];

        withheld.Length.ShouldBe(2, json);

        foreach (string side in (string[])[OldestBuild, OlderBuild])
        {
            withheld.ShouldContain(
                reason => reason.StartsWith(side, StringComparison.Ordinal)
                    && reason.Contains("side of this diff", StringComparison.Ordinal),
                side + " is a side of this diff and outside the window, so it must be withheld");
        }

        // And the reviewers' copy says so, rather than leaving a silent gap between what is kept and
        // what may go.
        string markdown = repo.Report(RebaselineReports.MarkdownFileName, OldestBuild, OlderBuild);
        markdown.ShouldContain("May be pruned: none.");
        markdown.ShouldContain("Not proposed: " + OldestBuild);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_document_the_rasteriser_refuses_is_exit_one_and_still_reviewed(bool onTheNewSide)
    {
        // FS-13 §7's amendment reserves exit 1 for an error-severity HRN and names this case first —
        // "a tree that would not rasterise" — and §3 step 2 makes that HRN004, band D and a
        // C-RENDER-FAIL. Either side of the diff, because a re-baseline's "oracle" is only the
        // retiring export: a tree that will not rasterise is a fault whichever build produced it, and
        // an exit code that depended on which side it was on would be one nobody could act on.
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001")
            .WithFile(onTheNewSide ? RebaselineRepo.OldBuild : RebaselineRepo.NewBuild, "PUB-0002")
            .WithFile(
                onTheNewSide ? RebaselineRepo.NewBuild : RebaselineRepo.OldBuild,
                "PUB-0002",
                pdfBytes: Unrasterisable);

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN004");

        // Measured and reported all the same: exit 1 says one file could not be judged, not that the
        // review of the others is withheld.
        run.StderrLines.ShouldContain(
            "HRN011: Re-baseline diff: 1 files changed between " + RebaselineRepo.OldBuild + " and "
                + RebaselineRepo.NewBuild + "; review required");

        using var report = JsonDocument.Parse(repo.Report(RebaselineReports.JsonFileName));
        JsonElement row = report.RootElement.GetProperty("review").EnumerateArray().Single();

        row.GetProperty("id").GetString().ShouldBe("PUB-0002");
        row.GetProperty("band").GetString().ShouldBe("D");
        row.GetProperty("criticals").GetInt32().ShouldBe(1);
        row.GetProperty("worstFindings")
            .EnumerateArray()
            .Select(finding => finding.GetProperty("code").GetString())
            .ShouldBe([FindingCodes.RenderFail]);
    }

    [Fact]
    public async Task The_run_refuses_a_null_argument_and_observes_an_already_cancelled_token()
    {
        // Both are documented contracts of RebaselineRun.ExecuteAsync and neither is expressible from
        // a command line, so this row drives it directly. The token matters beyond the formality: a
        // run that stopped part way through a tree must leave no report, because a review report is
        // read as a statement about every id both trees hold.
        using var repo = new RebaselineRepo();
        repo.WithUnchanged("PUB-0001").WithDrifted("PUB-0002");

        HarnessConfig config = repo.Config();
        var options = new RebaselineRun.Options(RebaselineRepo.OldBuild, RebaselineRepo.NewBuild);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        await Should.ThrowAsync<ArgumentNullException>(
            () => RebaselineRun.ExecuteAsync(null!, config, options, stdout, stderr));
        await Should.ThrowAsync<ArgumentNullException>(
            () => RebaselineRun.ExecuteAsync(repo.Root, null!, options, stdout, stderr));
        await Should.ThrowAsync<ArgumentNullException>(
            () => RebaselineRun.ExecuteAsync(repo.Root, config, null!, stdout, stderr));
        await Should.ThrowAsync<ArgumentNullException>(
            () => RebaselineRun.ExecuteAsync(repo.Root, config, options, null!, stderr));
        await Should.ThrowAsync<ArgumentNullException>(
            () => RebaselineRun.ExecuteAsync(repo.Root, config, options, stdout, null!));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => RebaselineRun.ExecuteAsync(
                repo.Root,
                config,
                options,
                stdout,
                stderr,
                cancelled.Token));

        Directory.Exists(Path.Combine(repo.Root, "runs")).ShouldBeFalse();
    }

    [Fact]
    public void The_report_writers_refuse_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(
            () => RebaselineReports.Directory(null!, RebaselineRepo.OldBuild, RebaselineRepo.NewBuild));
        Should.Throw<ArgumentNullException>(
            () => RebaselineReports.Directory("runs", null!, RebaselineRepo.NewBuild));
        Should.Throw<ArgumentNullException>(
            () => RebaselineReports.Directory("runs", RebaselineRepo.OldBuild, null!));
        Should.Throw<ArgumentNullException>(() => RebaselineReports.RenderJson(null!));
        Should.Throw<ArgumentNullException>(() => RebaselineReports.RenderMarkdown(null!));
    }
}
