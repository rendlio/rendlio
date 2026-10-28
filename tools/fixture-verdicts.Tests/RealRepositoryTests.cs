using System.Text.RegularExpressions;
using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>
/// Runs the gate against THIS repository — the invocation CI gates on, reached through
/// <c>dotnet test rendlio.sln</c>. Every other test in this suite works on a synthetic tree on
/// purpose, which keeps them stable as fixtures land; the cost is that nothing would cover the real
/// invocation, and a ledger/tree mismatch could ship green. These tests close that hole: they fail
/// for exactly the reasons CI would.
/// </summary>
public sealed class RealRepositoryTests
{
    [Fact]
    public void Check_passes_against_the_committed_workbooks()
    {
        ToolRun run = Run("check");

        run.ExitCode.ShouldBe(
            0,
            $"fixture-verdicts check failed against the real repo — CI runs this.\n{run.Stderr}");
        run.Stdout.ShouldContain("ledger clean");
    }

    [Fact]
    public void Every_committed_workbook_under_spec_has_exactly_one_row()
    {
        IReadOnlyList<VerdictRow> rows = LoadLedger();
        IReadOnlyList<CommittedWorkbook> census = WorkbookCensus.Walk(RepoRoot.Path).Workbooks;

        census.ShouldNotBeEmpty();
        rows.Select(row => row.Path).Order(StringComparer.Ordinal)
            .ShouldBe(census.Select(workbook => workbook.Path).Order(StringComparer.Ordinal));
        rows.Select(row => row.Path).Distinct(StringComparer.Ordinal).Count().ShouldBe(rows.Count);
    }

    [Fact]
    public void Every_row_hash_matches_the_bytes_on_disk()
    {
        // The gate asserts this too; asserting it separately means a regression names the workbook
        // rather than only failing the run.
        foreach (VerdictRow row in LoadLedger())
        {
            string absolute = RepoLocator.Absolute(RepoRoot.Path, row.Path);
            File.Exists(absolute).ShouldBeTrue(row.Path);
            WorkbookCensus.HashFile(absolute).ShouldBe(row.Sha256, row.Path);
        }
    }

    [Fact]
    public void The_walk_finds_the_fuzz_seeds_as_well_as_the_fixtures()
    {
        // spec/fuzz-seeds/ is committed workbook data too, and one of its two seeds is a traversal
        // package. A walk that only looked under spec/fixtures/ would leave it unrecorded.
        IReadOnlyList<string> paths = [.. WorkbookCensus.Walk(RepoRoot.Path).Workbooks.Select(w => w.Path)];

        paths.ShouldContain("spec/fuzz-seeds/OoxmlPackage/minimal-workbook.xlsx");
        paths.ShouldContain("spec/fuzz-seeds/OoxmlPackage/traversal-part-names.xlsx");
        paths.ShouldContain("spec/fixtures/SEC/duplicate-part/input.xlsx");
    }

    [Fact]
    public void The_census_is_not_vacuous()
    {
        // A clean run over zero workbooks would prove nothing. The floor is a floor rather than an
        // equality — deliberately not the tree's current count, which moves every time a fixture
        // lands — because the per-row checks above are what catch an unrecorded workbook.
        int walked = WorkbookCensus.Walk(RepoRoot.Path).Workbooks.Count;
        ToolRun run = Run("check");

        run.ExitCode.ShouldBe(0, run.Stderr);
        walked.ShouldBeGreaterThanOrEqualTo(35);

        // The count the run PRINTS, compared against the walk. `ShouldNotContain("0 committed
        // workbooks")` stood here and was wrong in both directions: any non-zero count not ending in
        // 0 satisfies it vacuously, and EVERY count ending in 0 fails it — which is what happened
        // the day the tree reached 40 and "40 committed workbooks" contained "0 committed
        // workbooks". A digit-anchored substring cannot express "not zero"; an equality against the
        // walk can.
        run.Stdout.ShouldContain($"— {walked} committed workbooks under spec/");
    }

    [Fact]
    public void Every_verdict_the_committed_ledger_records_is_still_reachable()
    {
        // Both DECLARED verdicts are exercised by the real tree, so neither branch is dead code
        // that could rot unnoticed. `refuses-undeclared` is deliberately not asserted here:
        // spec/fixtures/README.md §3 makes it a defect whose target count is zero, so a tree that
        // no longer reaches it is the goal state and not a regression. That branch of the loader is
        // covered against a synthetic ledger instead — LedgerTests' verdict theory, all four of
        // ProbeResolutionTests' transitions and both halves of GateFailureTests' XLV017 — so
        // clearing the last row costs no coverage.
        IReadOnlyList<VerdictRow> rows = LoadLedger();

        rows.ShouldContain(row => row.Verdict == Verdict.Opens);
        rows.ShouldContain(row => row.Verdict == Verdict.RefusesByDesign);
    }

    [Fact]
    public void Every_undeclared_refusal_names_an_owner_and_is_probed()
    {
        // Each undeclared refusal is a defect in the fixture, so each must carry both the
        // observation that found it and the work item that will fix it. An EMPTY set passes, on
        // purpose: this used to assert ShouldNotBeEmpty and would then have reddened on whichever
        // work item cleared the last row — turning the goal state into a failure. What keeps this
        // honest instead is the census in spec/fixtures/README.md §3, which is a count somebody
        // has to edit, plus XLV017 in the gate, which reddens the moment a NEW undeclared refusal
        // lands without an owner.
        IReadOnlyList<VerdictRow> undeclared =
            [.. LoadLedger().Where(row => row.Verdict == Verdict.RefusesUndeclared)];

        foreach (VerdictRow row in undeclared)
        {
            row.Remediation.ShouldNotBeNullOrWhiteSpace(row.Path);
            row.ExcelBuild.ShouldNotBeNullOrWhiteSpace(row.Path);
        }
    }

    [Fact]
    public void The_committed_ledger_agrees_with_the_recorded_probe_run_for_all_nine_of_its_inputs()
    {
        // docs/internal/oracle-probes/FS-01-open-1-6-7-9.md §2 recorded nine verdicts against nine
        // SHA-256s in a separate run, on a separate driver that was then lost. Pinning them here
        // makes that record a live cross-check of this ledger rather than prose beside it: if either
        // side is edited alone, this fails.
        Dictionary<string, (string Sha, bool Opens)> recorded = new(StringComparer.Ordinal)
        {
            ["spec/fixtures/STY/xf-apply-flags/input.xlsx"] =
                ("dac0cb41d936bcec17702ede1c9e463a5b95e744f3d037330d0b71a9240225f8", true),
            ["spec/fixtures/STY/xf-apply-flags/input-loud-normal.xlsx"] =
                ("de06fd52eecf77649281923c899589e285a795a89ab9090333b868b154e519d7", true),
            ["spec/fixtures/STY/fill-color-defaults/input.xlsx"] =
                ("d28a86f128342ec85986ba38e0e29e5f8556fe41a088bba3e466ba658d5c7858", true),
            ["spec/fixtures/STY/theme-sysclr-no-lastclr/input.xlsx"] =
                ("e31654377d3d35437a1543f621ff1bcc5f2893ce32189f8365e1d344e478868d", true),
            ["spec/fixtures/STY/theme-sysclr-no-lastclr/input-rare-names.xlsx"] =
                ("478a4e1030cff3cc9998019d7688cf125f33ef7610a7772943d7177bd7bc105e", true),
            ["spec/fixtures/STY/theme-sysclr-no-lastclr/input-out-of-enum.xlsx"] =
                ("9796f6bd996736716c493956e837d8baf805003850c959588a36f063143bd952", false),
            ["spec/fixtures/PARSE/sheetdata-unordered/input.xlsx"] =
                ("75fe9965d9ce8a262eec6454df89ac1bc1c2e00a5031f3cbae1fe732a3f9b121", false),
            ["spec/fixtures/PARSE/sheetdata-unordered/input-cells-unordered.xlsx"] =
                ("e0a5b59ea9858f252052d1c75a78fd32652073c5e098f2f73fc2e97cc7f11de3", false),
            ["spec/fixtures/PARSE/sheetdata-unordered/input-implicit-r.xlsx"] =
                ("6135b9cedfb92cc71d06ab55988961d6ed28d8dc52a9dd3c7ca8784484aab1ee", true),
        };

        var ledger = LoadLedger().ToDictionary(row => row.Path, StringComparer.Ordinal);

        foreach ((string path, (string sha, bool opens)) in recorded)
        {
            ledger.ShouldContainKey(path);
            VerdictRow row = ledger[path];
            row.Sha256.ShouldBe(sha, path);
            (row.Verdict == Verdict.Opens).ShouldBe(opens, path);
        }
    }

    [Fact]
    public void The_committed_ledger_agrees_with_the_cf_blocks_parse_probe_record()
    {
        // docs/internal/oracle-probes/cf-blocks-parse-refusal.md bisected one package to four
        // independent refusals, had it regenerated, and §5 records the verdict the committed driver
        // then read off the new bytes. Pinned here for the same reason the nine above are: the
        // record is prose, and prose does not fail when the bytes move under it. If this reddens,
        // the bytes changed without a re-probe — go and re-probe, do not paste a new hash.
        VerdictRow row = LoadLedger()
            .Single(row => row.Path == "spec/fixtures/PARSE/cf-blocks-parse/input.xlsx");

        // Moved once since: RE-629 added the other three `$` spellings of the fixture's cellIs
        // reference operand, and the package was re-probed rather than re-hashed — `opens`, same
        // build, recorded in §5.1 of that document.
        row.Sha256.ShouldBe("fb2147a060a1630cee243931df7fe9607de693e1c5b09365bacaf7cc5e038793");
        row.Verdict.ShouldBe(Verdict.Opens);
        row.ExcelBuild.ShouldBe("16.0.20326");
        row.Remediation.ShouldBeNull("a row that behaves as declared owns no fix (XLV018)");
    }

    [Fact]
    public void The_two_STY_rows_still_carry_the_verdict_re_measured_on_exactly_these_bytes()
    {
        // The pair RE-173 settled, and the same cross-check as the nine inputs above, for the same
        // reason: an Excel observation is only ever about the bytes it was made on. Both rows were
        // re-measured on desktop Excel 16.0.20326 — the build they name — against the SHA-256s
        // below. STY/borders-all-styles opened; STY/fonts-theme-scheme refused, and the boundedness
        // its declaration rests on held too: correcting its four declared fonts/font constructs and
        // nothing else opens the package, while restoring any single one of the four puts it back to
        // refusing, so there is no fifth cause behind them.
        //
        // Why the SHA belongs in the pin rather than left to the gate. `check` compares each row's
        // hash to the bytes on disk, so the two always agree — but the probe verb re-hashes EVERY
        // row while opening only the ones --path selects. An unrelated StyleFixtures edit, then
        // RENDLIO_WRITE_FIXTURES=1, then any probe run at all, moves these bytes and leaves both
        // verdicts standing on a package Excel never saw, with the gate still clean. This failing
        // means re-probe these two paths; it does not mean edit the expectation.
        Dictionary<string, (string Sha, string Verdict)> recorded = new(StringComparer.Ordinal)
        {
            ["spec/fixtures/STY/fonts-theme-scheme/input.xlsx"] =
                ("3f48c859a5778d8c26f8c7690622cf98ccdc85effa259d24c06642b073149481", Verdict.RefusesByDesign),
            ["spec/fixtures/STY/borders-all-styles/input.xlsx"] =
                ("2314c706c40e2c9d1cc4ece5fa446f039e6563197adf9064cf70bd2e52ea8013", Verdict.Opens),
        };

        var ledger = LoadLedger().ToDictionary(row => row.Path, StringComparer.Ordinal);

        foreach ((string path, (string sha, string verdict)) in recorded)
        {
            ledger.ShouldContainKey(path);
            VerdictRow row = ledger[path];
            row.Sha256.ShouldBe(sha, path);
            row.Verdict.ShouldBe(verdict, path);
            row.ExcelBuild.ShouldBe("16.0.20326", path);
        }
    }

    [Fact]
    public void The_committed_ledger_agrees_with_the_RE_141_probe_record()
    {
        // Same contract as the Fact above, for the second probe record in the tree.
        // docs/internal/oracle-probes/RE-141-fixture-refusals.md calls itself a companion to
        // FS-01-open-1-6-7-9.md, its §5 records three (path, sha256, verdict) triples after
        // remediation, and its §6 invites the next reader to re-run the driver against them — so it
        // needs the same pin, or a byte change plus a `probe` refresh would leave §5 holding three
        // dead hashes with nothing failing. These literals ARE §5's table: change one, change both.
        Dictionary<string, (string Sha, string Verdict)> recorded = new(StringComparer.Ordinal)
        {
            ["spec/fixtures/STY/theme-tints/input.xlsx"] =
                ("c2a32ff4d5052e2a6ef4713056262eb87bb7080213c3801025f9d45e8231a718", Verdict.Opens),
            ["spec/fixtures/PARSE/defined-names-print/input.xlsx"] =
                ("b231a0e0b3551ad8a8e676af674be89d3f29bab11937afc0bcb1b0c58ae7b0b6", Verdict.Opens),
            ["spec/fixtures/PARSE/workbook-sheets/input.xlsx"] =
                ("fc2c056f548f0c009983aa76f4b053917ddd9faab3e518a71f3019d530fc92a7", Verdict.RefusesByDesign),
        };

        var ledger = LoadLedger().ToDictionary(row => row.Path, StringComparer.Ordinal);

        foreach ((string path, (string sha, string verdict)) in recorded)
        {
            ledger.ShouldContainKey(path);
            VerdictRow row = ledger[path];
            row.Sha256.ShouldBe(sha, path);
            row.Verdict.ShouldBe(verdict, path);
        }
    }

    [Fact]
    public void The_RE_141_probe_record_names_the_rows_that_still_carry_the_undeclared_verdict()
    {
        // The Fact above pins §5's TABLE — the three rows that work item remediated. This pins §5's
        // closing paragraph, which accounts for the rows it did not: "The other three
        // refuses-undeclared rows … were not touched and keep their rows", each named with its owner.
        //
        // That paragraph is an ownership site rather than commentary, and this repository already
        // treats it as one: RE-141's round-1 review closed its first Medium only once "all three
        // prose sites agree — probe record §5, spec/fixtures/README.md, and the row itself", and its
        // round-4 review reopened the same class in the sibling record
        // (docs/internal/oracle-probes/excel-refusals-style-fixtures.md, four stale sites) after a
        // rebase moved the cohort out from under it. Nothing gated §5 through that same rebase.
        //
        // Both directions, as Fs01ProbeEvidenceTests does for its own record: a row §5 names that no
        // longer carries the verdict is a dead ownership pointer, and a row carrying the verdict that
        // §5 never names is a refusal the record silently stopped accounting for.
        string section = Section(
            "docs/internal/oracle-probes/RE-141-fixture-refusals.md",
            "## 5. ",
            "## 6. ");

        // Bare `AREA/name` in backticks — the spelling the paragraph names owned fixtures with. The
        // §5 table's own rows are `spec/fixtures/…/input.xlsx` and do not match, nor does the bare
        // `SEC/` the last sentence uses to say no threat fixture was altered.
        IEnumerable<string> named = Regex.Matches(section, "`([A-Z]+/[a-z0-9-]+)`")
            .Select(match => $"spec/fixtures/{match.Groups[1].Value}/input.xlsx");

        IEnumerable<string> undeclared = LoadLedger()
            .Where(row => row.Verdict == Verdict.RefusesUndeclared)
            .Select(row => row.Path);

        // The two differences separately rather than one set equality, so a failure says which
        // direction broke — the two need different fixes.
        named.Except(undeclared, StringComparer.Ordinal).ShouldBeEmpty(
            "RE-141-fixture-refusals.md §5 names these as rows that still carry refuses-undeclared, "
                + "but the ledger does not — dead ownership pointers, repoint §5 at the live rows");

        undeclared.Except(named, StringComparer.Ordinal).ShouldBeEmpty(
            "the ledger carries these as refuses-undeclared and §5's ownership paragraph never "
                + "accounts for them");
    }

    [Fact]
    public void The_two_fuzz_seeds_still_share_their_source_fixtures_bytes()
    {
        // spec/fuzz-seeds/README.md claims both seeds are byte-for-byte copies of a fixture. If that
        // ever stopped being true, the seeds' evidence pointers would be citing the wrong file.
        var ledger = LoadLedger().ToDictionary(row => row.Path, StringComparer.Ordinal);

        ledger["spec/fuzz-seeds/OoxmlPackage/minimal-workbook.xlsx"].Sha256
            .ShouldBe(ledger["spec/fixtures/PARSE/report-locations-truncate/input.xlsx"].Sha256);
        ledger["spec/fuzz-seeds/OoxmlPackage/traversal-part-names.xlsx"].Sha256
            .ShouldBe(ledger["spec/fixtures/SEC/zip-slip/input.xlsx"].Sha256);
    }

    [Fact]
    public void The_only_workbook_kept_out_of_excel_is_the_one_that_could_exhaust_the_machine()
    {
        // unsafeToProbe suppresses an observation, so it has to stay rare and justified. Today
        // exactly one workbook earns it: the billion-laughs expansion. Everything else in the tree —
        // including every other SEC threat — is handed to Excel on a normal probe run.
        IReadOnlyList<VerdictRow> skipped = [.. LoadLedger().Where(row => row.UnsafeToProbe)];

        skipped.Select(row => row.Path).ShouldBe(["spec/fixtures/SEC/billion-laughs/input.xlsx"]);
        skipped[0].ExcelBuild.ShouldBeNull("a row that is never opened cannot name an Excel build");
    }

    [Fact]
    public void The_taxonomy_the_findings_point_at_exists()
    {
        // Several messages tell a developer to read spec/fixtures/README.md. A dangling pointer in a
        // failure message is worse than no pointer.
        File.Exists(RepoLocator.Absolute(RepoRoot.Path, Message.TaxonomyPath)).ShouldBeTrue();
    }

    /// <summary>
    /// The text of a repository markdown file between two headings, <paramref name="start"/>
    /// included and <paramref name="end"/> excluded.
    /// </summary>
    private static string Section(string path, string start, string end)
    {
        string text = File.ReadAllText(RepoLocator.Absolute(RepoRoot.Path, path));

        int from = text.IndexOf(start, StringComparison.Ordinal);
        from.ShouldBeGreaterThanOrEqualTo(0, $"{path} has no '{start}' heading");

        int to = text.IndexOf(end, from, StringComparison.Ordinal);
        to.ShouldBeGreaterThan(from, $"{path} has no '{end}' heading after '{start}'");

        return text[from..to];
    }

    private static IReadOnlyList<VerdictRow> LoadLedger()
    {
        VerdictLedger.Result loaded = VerdictLedger.Load(RepoRoot.Path);
        loaded.Findings.ShouldBeEmpty();
        return loaded.Rows.ShouldNotBeNull();
    }

    private static ToolRun Run(params string[] args) => TestRepo.RunRaw([.. args, "--repo-root", RepoRoot.Path]);
}
