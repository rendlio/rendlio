using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §1.6's isolation: a <c>CNF-</c> id or a <c>confidential/</c> path may not reach a verdict or
/// an artefact, and the attempt aborts the run under HRN008.
/// </summary>
/// <remarks>
/// <para>Everything here is driven with <strong>synthetic</strong> ids in a temp tree, and a suite
/// that reached for a real confidential file to prove the guard would be committing the breach it is
/// asserting. Since RE-1274 that is a rule rather than a description of an empty world: FS-13
/// <c>OPEN-5</c> is signed off for the operator's workstation, so a real confidential corpus can now
/// exist — in the registered store, which is outside every checkout and on one machine. This suite
/// reads none of it. Every case below names no machine, which is a PUBLIC run on every box
/// including the registered one, so these assertions are the same assertions on Linux CI and on the
/// store machine; the store-mode arm of each is
/// <see cref="ConfidentialStoreTests"/>.</para>
/// <para>The one case deliberately <em>not</em> guarded is a diagnostic on stderr. FS-13 §1.3
/// requires a failing sidecar to be named, including one in the confidential tier, which is the only
/// way a broken confidential entry can be fixed at all — and HRN008's own message template names the
/// offending id. That split is FS-13 <c>OPEN-15</c> and it is asserted below, so a later change that
/// tightened or loosened it has to say so.</para>
/// </remarks>
public sealed class ConfidentialIsolationTests
{
    [Fact]
    public void An_intake_run_over_a_tree_with_a_confidential_entry_aborts_under_hrn008()
    {
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001", HostileFileFactory.BuildBenign());
        byte[] workbook = Encoding.UTF8.GetBytes("a synthetic confidential workbook");
        corpus.Write(
            CorpusScanner.ConfidentialTierDirectory,
            "CNF-0001",
            TestCorpus.ValidSidecar("CNF-0001", TestCorpus.Hash(workbook)),
            workbook);

        ToolRun run = corpus.Intake();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN008");
        run.Stderr.ShouldContain("Confidential file CNF-0001 referenced outside confidential runner paths");

        // Nothing written, not even the rows that came before the offending one: the whole verdict is
        // checked before any of it goes out.
        run.Stdout.ShouldBeEmpty();
    }

    [Fact]
    public void The_abort_names_where_the_reference_was_about_to_go()
    {
        using var corpus = new TestCorpus();
        byte[] workbook = Encoding.UTF8.GetBytes("a synthetic confidential workbook");
        corpus.Write(
            CorpusScanner.ConfidentialTierDirectory,
            "CNF-0001",
            TestCorpus.ValidSidecar("CNF-0001", TestCorpus.Hash(workbook)),
            workbook);

        ToolRun run = corpus.Intake("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("the run stopped before writing " + ConfidentialIsolation.Verdict);
        File.Exists(corpus.ReportPath).ShouldBeFalse(
            "the run stopped at the verdict, so no artefact should exist either.");
    }

    [Fact]
    public void A_would_be_public_artefact_carrying_a_confidential_id_is_never_written()
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            "rh-report-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".json");

        ConfidentialIsolationException thrown = Should.Throw<ConfidentialIsolationException>(
            () => HarnessReports.Write(path, "{ \"corpusId\": \"CNF-0042\" }\n"));

        thrown.Reference.ShouldBe("CNF-0042");
        thrown.Destination.ShouldContain("the report at ");
        File.Exists(path).ShouldBeFalse("the guard runs before a byte reaches the disk.");
    }

    [Theory]
    [InlineData("CNF-0001", "CNF-0001")]
    [InlineData("scored CNF-9999 at band A", "CNF-9999")]
    [InlineData("runs/1.0.0/ms-fonts/CNF-0007/score.json", "CNF-0007")]
    [InlineData("confidential/CNF-0001", "CNF-0001")]
    [InlineData("confidential/stray-notes.txt", "confidential/")]
    [InlineData("confidential\\stray-notes.txt", "confidential/")]
    public void A_confidential_reference_is_found_by_shape(string text, string expected)
    {
        // By shape and not by a list of known ids: the harness has no list — that is what the
        // redacted index is for — and a guard that had to be told which ids are confidential would
        // fail open on the first one nobody told it about.
        ConfidentialIsolation.Find(text).ShouldBe(expected);
    }

    [Theory]
    [InlineData("PUB-0001")]
    [InlineData("CNF-abc1")]
    [InlineData("CNF-")]
    [InlineData("CNF-12")]
    [InlineData("a confidentiality notice")]
    [InlineData("")]
    public void Text_that_carries_no_confidential_reference_passes(string text)
    {
        ConfidentialIsolation.Find(text).ShouldBeNull();
        Should.NotThrow(() => ConfidentialIsolation.Assert(text, "somewhere"));
    }

    [Fact]
    public void A_diagnostic_may_still_name_a_confidential_entry()
    {
        // FS-13 OPEN-15's documented fallback, asserted so that changing it is a decision rather than
        // a side effect: §1.3 requires the failing entry to be named, and this is the only route by
        // which a broken confidential sidecar can be fixed.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");
        corpus.Write(CorpusScanner.ConfidentialTierDirectory, "CNF-0001", sidecar: null, workbook: [1, 2, 3]);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Stderr.ShouldContain("confidential/CNF-0001");
        run.Codes.ShouldNotContain("HRN008");
    }

    [Fact]
    public void The_committed_index_reads_clean_loses_no_row_and_tags_every_one()
    {
        // The index was empty until the first batch was taken into the registered store on
        // 2026-12-04 (RE-1275), and no row count is pinned here: `entries: []` is an honest state
        // (the class docs say why) and a literal would red on the next batch while saying nothing
        // about the file.
        //
        // WHERE THE GUARDS ACTUALLY ARE, because this test is not most of them. `ReadEntries`
        // refuses a non-CNF- id and a duplicate id BEFORE either can reach `Entries` — each adds a
        // finding and `continue`s — so `Findings.ShouldBeEmpty()` below is what a `PUB-` row or a
        // repeated row reddens, and re-asserting those two predicates over `Entries` could not
        // fail. They are therefore asserted over the FILE'S OWN `- id:` lines instead, which is a
        // statement about the committed bytes rather than a restatement of the line above it.
        //
        // The row count is the one thing neither side covers on its own. Every path that drops a
        // row today also records a finding, so the two agree — but that is the conjunction of five
        // separate `findings.Add` calls rather than one rule, and a reader that lost a row quietly
        // would leave `harness coverage` counting a smaller tier than the file describes with
        // nothing objecting. Comparing the parsed count with the file's own row count closes that.
        string path = Path.Combine(
            TestCorpus.RepoRoot,
            ConfidentialIndex.RelativePath.Replace('/', Path.DirectorySeparatorChar));

        // A committed row is written `  - id: ` plus the id, at exactly that indent; the schema
        // sketch in the file's header carries the same text behind a `#`, and matching on the
        // prefix rather than on a substring is what keeps the comment out of the count.
        const string RowPrefix = "  - id: ";
        string[] declared =
        [
            .. File.ReadAllLines(path)
                .Where(line => line.StartsWith(RowPrefix, StringComparison.Ordinal))
                .Select(line => line[RowPrefix.Length..].Trim()),
        ];

        ConfidentialIndex.Result index = ConfidentialIndex.Load(TestCorpus.RepoRoot);

        index.Findings.ShouldBeEmpty();
        IReadOnlyList<ConfidentialIndexEntry> entries = index.Entries.ShouldNotBeNull();

        foreach (string id in declared)
        {
            (CorpusValidator.IsWellFormedId(id) && ConfidentialIsolation.IsConfidentialId(id))
                .ShouldBeTrue(
                    "spec/corpus-confidential-index.yaml describes the confidential tier and "
                        + "nothing else; a row that is not CNF- plus four digits is a file counted "
                        + "where no public gate looks. Offending row: '" + id + "'");
        }

        declared.Distinct(StringComparer.Ordinal).Count().ShouldBe(
            declared.Length,
            "FS-13 §1.3 rule 1: ids are unique across both tiers, and a row written twice would "
                + "double-count one file in every corpus-size number the scoreboard prints.");

        entries.Count.ShouldBe(
            declared.Length,
            "the reader yielded a different number of entries than the file declares rows, so a "
                + "row was dropped or invented without a finding to say so — and every count the "
                + "scoreboard prints for this tier comes from the entries, not from the file.");

        foreach (ConfidentialIndexEntry entry in entries)
        {
            // The one assertion here that the reader does not already make: `ReadFeatures` admits
            // an empty sequence with no finding, so a tagless row would otherwise pass.
            entry.Features.ShouldNotBeEmpty(
                entry.Id + " carries no feature tag, so it contributes to the corpus size and to "
                    + "no coverage row — which is the one thing FS-13 §1.7 asks this file for.");
        }
    }

    /// <summary>
    /// The index's own header paragraph counts the batch below it, and those counts are re-derived
    /// here from the rows themselves.
    /// </summary>
    /// <remarks>
    /// <para>The case above compares the parsed entries with the file's own <c>- id:</c> lines,
    /// which catches a reader that drops a row. It cannot catch the FILE losing one: both sides of
    /// that equality move together, so deleting a whole block leaves the assembly green — measured,
    /// by deleting the last row's ten lines and re-running the assembly whole, in which nothing
    /// failed. What a shortened tier does contradict is the header, which says how many rows
    /// are underneath and what they hold, so holding the prose to the rows is what makes the
    /// loss loud.</para>
    /// <para><strong>No cardinal is pinned in this file.</strong> Every number below is read out of
    /// the paragraph and compared with the same number computed off the entries, so the next batch
    /// reds here only if it rewrites the rows without rewriting the paragraph that describes them.
    /// An <c>entries: []</c> index stays an honest state for the reason
    /// <see cref="ConfidentialIndex"/> gives in its own remarks — a file with no rows is held to
    /// claiming none, not to claiming the batch that used to be in it.</para>
    /// </remarks>
    [Fact]
    public void The_headers_counts_describe_the_rows_underneath_it()
    {
        // The paragraph's shape, held as ONE match rather than nine: a rewrite that drops a count
        // then fails here with the form quoted, instead of quietly taking this gate down to
        // whichever cardinals it still happens to mention.
        const string Counted =
            @"(?<entries>\d+) entries, every one locale (?<locale>[^,]+), (?<small>\d+) of size "
                + @"class S and (?<medium>\d+) of size class M, carrying (?<tags>\d+) feature-tag "
                + @"rows drawn from (?<distinct>\d+) distinct ids — between (?<least>\d+) and "
                + @"(?<most>\d+) tags per entry";

        string path = Path.Combine(
            TestCorpus.RepoRoot,
            ConfidentialIndex.RelativePath.Replace('/', Path.DirectorySeparatorChar));

        // De-hashed and reflowed onto one line: the sentence wraps four times in the file and every
        // count in it is one claim. The commented schema sketch joins in as ordinary words, which
        // is harmless — both anchors below are phrases it does not contain.
        string header = Regex.Replace(
            string.Join(
                ' ',
                File.ReadAllLines(path)
                    .Where(line => line.StartsWith('#'))
                    .Select(line => line[1..])),
            @"\s+",
            " ");

        IReadOnlyList<ConfidentialIndexEntry> entries =
            ConfidentialIndex.Load(TestCorpus.RepoRoot).Entries.ShouldNotBeNull(
                "the committed index has to read before its header can be held to it.");

        Match stated = Regex.Match(header, @"(?<rows>\d+) ROWS, AND THEY ARE COUNTS");

        if (entries.Count == 0)
        {
            // An empty tier is valid, and the only thing owed then is that the header stops
            // counting a batch that is gone.
            stated.Success.ShouldBeFalse(
                "the index holds no row, so its header may not open by counting some: an "
                    + "`entries: []` file whose prose still describes a batch is exactly what makes "
                    + "the last deletion look like a bug.");
            return;
        }

        stated.Success.ShouldBeTrue(
            "spec/corpus-confidential-index.yaml holds rows, so its header has to open by saying "
                + "how many — '<n> ROWS, AND THEY ARE COUNTS'. Nothing else in the tree reads that "
                + "number, which is why it is read here.");

        Number(stated, "rows").ShouldBe(
            entries.Count,
            "the header's row count and the rows disagree, so the file describes a tier it does "
                + "not hold: `harness coverage` counts the entries and every reader counts the "
                + "paragraph.");

        Match counted = Regex.Match(header, Counted);
        counted.Success.ShouldBeTrue(
            "the header has to state the batch it carries in the form '<n> entries, every one "
                + "locale <tag>, <n> of size class S and <n> of size class M, carrying <n> "
                + "feature-tag rows drawn from <n> distinct ids — between <n> and <n> tags per "
                + "entry'. If those cardinals are going rather than moving, take this case with "
                + "them — a gate left matching nothing is worse than no gate.");

        Number(counted, "entries").ShouldBe(
            entries.Count,
            "the header's two row counts have to agree with each other and with the rows.");

        string locale = counted.Groups["locale"].Value;
        foreach (ConfidentialIndexEntry entry in entries)
        {
            entry.Locale.ShouldBe(
                locale,
                entry.Id + "'s locale is not the one the header claims for every row — FS-13 §1.2 "
                    + "carries `locale` so the corpus's locale mix is knowable from this file "
                    + "alone.");
        }

        int small = entries.Count(entry => entry.SizeClass == SizeClass.S);
        int medium = entries.Count(entry => entry.SizeClass == SizeClass.M);

        Number(counted, "small").ShouldBe(small, "the header's size-class S count is not the rows'.");
        Number(counted, "medium").ShouldBe(medium, "the header's size-class M count is not the rows'.");

        (small + medium).ShouldBe(
            entries.Count,
            "the header splits this tier over S and M only, so a row of size class L or XL is a row "
                + "no sentence in the file accounts for — and §1.4's bands are what a run budget is "
                + "planned from.");

        Number(counted, "tags").ShouldBe(
            entries.Sum(entry => entry.Features.Count),
            "the header's feature-tag row count is not the rows'.");

        Number(counted, "distinct").ShouldBe(
            entries.SelectMany(entry => entry.Features).Distinct(StringComparer.Ordinal).Count(),
            "the header's distinct-id count is not the rows' — that is the number §1.7's matrix "
                + "draws on, so it is the one a reader of this file is most likely to act on.");

        Number(counted, "least").ShouldBe(
            entries.Min(entry => entry.Features.Count),
            "the header's smallest tag count per entry is not the rows'.");

        Number(counted, "most").ShouldBe(
            entries.Max(entry => entry.Features.Count),
            "the header's largest tag count per entry is not the rows'.");

        static int Number(Match match, string group) =>
            int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
    }

    [Fact]
    public void The_index_reads_the_four_fields_fs13_allows_it()
    {
        ConfidentialIndex.Result index = ConfidentialIndex.Read(
            """
            version: 1
            entries:
              - id: CNF-0001
                sizeClass: L
                locale: ja-JP
                features:
                  - F-NUM-locale
                  - F-LAY-titles
            """);

        index.Findings.ShouldBeEmpty();
        index.Entries.ShouldNotBeNull();
        ConfidentialIndexEntry entry = index.Entries.ShouldHaveSingleItem();
        entry.Id.ShouldBe("CNF-0001");
        entry.SizeClass.ShouldBe(SizeClass.L);
        entry.Locale.ShouldBe("ja-JP");
        entry.Features.ShouldBe(["F-NUM-locale", "F-LAY-titles"]);
    }

    [Theory]
    [InlineData("title: quarterly-invoice", "declares 'entries[1].title'")]
    [InlineData("sha256: deadbeef", "declares 'entries[1].sha256'")]
    [InlineData("source: contributed", "declares 'entries[1].source'")]
    public void A_field_fs13_does_not_allow_the_index_is_refused(string extra, string expected)
    {
        // The whole value of this file is that its shape is known to be safe. A key that got in
        // without being declared is a key nobody decided was safe to commit — a contributor's name in a
        // title, or a hash that identifies the exact bytes to anyone who already holds a copy.
        ConfidentialIndex.Result index = ConfidentialIndex.Read(
            "version: 1\nentries:\n  - id: CNF-0001\n    sizeClass: S\n    locale: en-GB\n"
                + "    features: []\n    " + extra + "\n");

        index.Entries.ShouldBeNull();
        index.Findings.ShouldContain(finding => finding.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void A_public_id_in_the_confidential_index_is_refused()
    {
        ConfidentialIndex.Result index = ConfidentialIndex.Read(
            "version: 1\nentries:\n  - id: PUB-0001\n    sizeClass: S\n    locale: en-GB\n"
                + "    features: []\n");

        index.Entries.ShouldBeNull();
        index.Findings.ShouldContain(finding =>
            finding.Contains("is not a confidential id", StringComparison.Ordinal));
    }

    [Fact]
    public void An_index_that_declares_no_entries_is_refused_rather_than_read_as_empty()
    {
        // `entries:` with nothing after it is YAML's null, which says "this field was not filled in"
        // — a different statement from `entries: []`, and one a coverage run must not silently read
        // as "the confidential tier is empty".
        ConfidentialIndex.Result index = ConfidentialIndex.Read("version: 1\nentries:\n");

        index.Entries.ShouldBeNull();
        index.Findings.ShouldContain(finding =>
            finding.Contains("an empty index writes 'entries: []'", StringComparison.Ordinal));
    }

    [Fact]
    public void An_index_of_another_schema_version_is_refused()
    {
        ConfidentialIndex.Read("version: 2\nentries: []\n").Entries.ShouldBeNull();
    }

    [Fact]
    public void An_id_that_reaches_only_the_artefact_is_caught_by_the_artefact_guard()
    {
        // The two guards do not cover the same text. A stdout row names the candidate by its path;
        // the report names it by its declared id as well. A public-tier directory whose sidecar
        // claims a CNF- id is the case where only the second one can fire — so this is what makes
        // §1.6's "artefacts" clause load-bearing rather than a restatement of the verdict check.
        using var corpus = new TestCorpus();
        byte[] workbook = HostileFileFactory.BuildBenign();
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0001",
            TestCorpus.ValidSidecar("CNF-0001", TestCorpus.Hash(workbook)),
            workbook);

        ToolRun run = corpus.Intake("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN008");
        run.Stderr.ShouldContain("Confidential file CNF-0001 referenced outside confidential runner paths");
        run.Stderr.ShouldContain("the run stopped before writing the report at ");
        File.Exists(corpus.ReportPath).ShouldBeFalse(
            "no byte of an artefact naming a confidential id may reach the disk.");

        // The verdict had already gone out, and carried nothing confidential — which is precisely
        // why the artefact guard is the one that had to catch this.
        run.Stdout.ShouldContain("public/PUB-0001");
        run.Stdout.ShouldNotContain(ConfidentialIsolation.IdPrefix);
    }

    [Fact]
    public void A_staged_file_named_after_a_confidential_id_aborts_the_sweep()
    {
        // The guard is on the way out of the process, not on which directories a verb may read, so
        // it has to hold over the staging tree as well: an operator naming a file for the id they
        // mean to give it is one keystroke away, and §1.6 does not care where the string came from.
        using var corpus = new TestCorpus();
        corpus.Stage("CNF-0001.xlsx", HostileFileFactory.BuildBenign());
        corpus.StageNotes(
            "## CNF-0001.xlsx\norigin: the operator's own copy\npermissionRef:"
                + " legal/permissions/README.md\npublishable: yes\nlocale: en-GB\n");

        ToolRun run = corpus.Sweep("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN008");
        run.Stdout.ShouldBeEmpty("all of the verdict is checked before any of it is written.");
        File.Exists(corpus.ReportPath).ShouldBeFalse();
    }

    [Fact]
    public void Coverage_counts_the_confidential_tier_and_writes_an_artefact_naming_none_of_it()
    {
        // §1.6 lets an aggregate carry confidential files "only as counts inside aggregate
        // percentages, never per-file rows", and the committed index is empty at M1 and stays empty
        // — so without a substituted repo root the verb's confidential half never runs at all. With
        // rows in the index it must do BOTH things: count them into the verdict and the report, and
        // name none of them. Getting the second half wrong does not corrupt the artefact, it aborts
        // the run under HRN008; getting the first half wrong is silent. This asserts both.
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");
        using var repo = new TempRepoWithIndex(
            """
            version: 1
            entries:
              - id: CNF-9001
                sizeClass: M
                locale: de-DE
                features:
                  - F-NUM-locale
              - id: CNF-9002
                sizeClass: L
                locale: ja-JP
                features:
                  - F-NUM-locale
                  - F-BOGUS-nope
            """);

        ToolRun run = TestCorpus.Run(
            "coverage",
            "--corpus",
            corpus.Root,
            "--repo-root",
            repo.Root,
            "--report",
            corpus.ReportPath);

        // A one-file public tier leaves gaps, so the verdict is a gate failure — but it is a verdict
        // the run reached, not an abort: the artefact exists.
        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldNotContain("HRN008");
        run.Stdout.ShouldContain("over 1 public and 2 confidential");

        // HRN006 on stderr may name the entry that carried the tag — that split is OPEN-15.
        run.Codes.ShouldContain("HRN006");
        run.Stderr.ShouldContain("F-BOGUS-nope");

        // Read back through the same source-generated contract that wrote it. A substring assertion
        // over an indented document cannot tell one row's numbers from another's, and the row's two
        // counts are the whole point of holding an index at all.
        CoverageReport written = JsonSerializer
            .Deserialize(corpus.Report(), HarnessReportJson.Context.CoverageReport)
            .ShouldNotBeNull();

        written.PublicFiles.ShouldBe(1);
        written.ConfidentialFiles.ShouldBe(2);
        written.UnknownTags.ShouldBe(["F-BOGUS-nope"], ignoreOrder: false);

        CoverageReportRow row = written.Rows.Single(candidate =>
            string.Equals(candidate.FeatureId, "F-NUM-locale", StringComparison.Ordinal));

        row.PublicFiles.ShouldBe(1);
        row.ConfidentialFiles.ShouldBe(2);
        row.Satisfied.ShouldBeFalse("§1.7's M1 rule is judged on the public tier alone.");

        corpus.Report().ShouldNotContain(ConfidentialIsolation.IdPrefix);
    }

    /// <summary>
    /// A temporary repo root carrying a populated redacted index.
    /// </summary>
    /// <remarks>
    /// The committed <c>spec/features.yaml</c> and <c>spec/harness-config.yaml</c> are copied rather
    /// than stood in for, so a run here reads the same registry and the same pins a real one would;
    /// only the index differs. <c>--corpus</c> is passed explicitly, so <c>paths.corpus</c> needs no
    /// rewriting.
    /// </remarks>
    private sealed class TempRepoWithIndex : IDisposable
    {
        internal TempRepoWithIndex(string index)
        {
            Root = Path.Combine(
                Path.GetTempPath(),
                "rh-repo-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(Path.Combine(Root, "spec"));

            foreach (string name in new[] { "features.yaml", "harness-config.yaml" })
            {
                File.Copy(
                    Path.Combine(TestCorpus.RepoRoot, "spec", name),
                    Path.Combine(Root, "spec", name));
            }

            // And the re-baseline log with them: since the rig was commissioned (RE-1143) the
            // committed config pins a build and cites the entry that reviewed it, which the reader
            // resolves on every run (FS-13 §2.4 step 5). Copying the config without its register
            // would refuse every verb before the index this fixture exists to exercise is read.
            Directory.CreateDirectory(Path.Combine(Root, "docs", "ops"));
            File.Copy(
                Path.Combine(TestCorpus.RepoRoot, "docs", "ops", "rebaseline-log.md"),
                Path.Combine(Root, "docs", "ops", "rebaseline-log.md"));

            File.WriteAllBytes(
                Path.Combine(Root, "spec", "corpus-confidential-index.yaml"),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                    .GetBytes(index.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n"));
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
