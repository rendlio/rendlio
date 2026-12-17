using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>docs/ops/rebaseline-log.md</c> and the FS-13 §2.4 step 5 pin-move guard it registers.
/// </summary>
/// <remarks>
/// <para><strong>What the guard is for.</strong> §2.4 step 5 says the pin moves only after a review,
/// and a rule of that shape is worthless as an instruction: the move that breaks it is the move
/// nobody remembered was forbidden. So a pinned build cites the log entry that reviewed it, the
/// citation is resolved on every run, and every way of getting that wrong has a row here — including
/// the one a hurried edit actually makes, which is to change the build and leave the citation
/// pointing at the review before it.</para>
/// <para>The negative rows drive <see cref="HarnessConfigReader.Load"/> rather than the tool, because
/// that is where the guard lives and a finding is the whole of its output. One row drives the tool,
/// to show that a verb with nothing to do with the pin stops too.</para>
/// </remarks>
public sealed class RebaselineLogTests
{
    private const string Build = "16.0.19029.20144";
    private const string Channel = "MEC";
    private const string Pinned = Build + "-" + Channel;

    [Fact]
    public void The_committed_log_opens_with_the_commissioning_entry_and_chains_from_it()
    {
        // The state of this repository. FS-13 §2.1's rig was commissioned on 2026-11-27 (RE-1143)
        // and re-baselined onto 16.0.20326.20144-CC on 2026-12-03 (RE-1341), so the register holds
        // two rows. This is the assertion that says which state the repo is in — the counterpart of
        // ConfigTests' pinned-oracle row — and it was the empty-register form of the same test
        // until commissioning, and the single-row form until the re-baseline.
        //
        // What it asserts is the register's SHAPE rather than its length, so a third entry does not
        // have to come back here: exactly one commissioning row, first, and every row after it
        // starting at the pin the rows before it left standing. That is the property a reader of a
        // published score needs — it is what makes "which build produced this" answerable by
        // walking the register — and it is the one a row appended in the wrong place breaks. How
        // the walk carries the pin across a `rejected` row, and why that is not the same as either
        // skipping the row or counting it, is at the loop below.
        RebaselineLog.Result log = RebaselineLog.Load(TestCorpus.RepoRoot);

        log.Findings.ShouldBeEmpty();

        IReadOnlyList<RebaselineLogEntry> entries = log.Entries.ShouldNotBeNull();
        entries.ShouldNotBeEmpty(
            RebaselineLog.RelativePath + " declares no entry, so no pin can be authorised at all.");

        entries[0].FromBuild.ShouldBeNull(
            "the first row a register ever has is the commissioning entry, and nothing precedes it, "
                + "so its `From build` is the em dash this reader parses as null.");
        entries[0].Outcome.ShouldBe(
            RebaselineLog.Accepted,
            $"{RebaselineLog.RelativePath}'s first row is FS-13 §2.1's registration, not a §2.4 "
                + "review: there is no pin for step 4 (b) to leave where it was, so there is "
                + "nothing for it to reject. A rejected commissioning row would leave the rig's "
                + "first pin unauthorised with no earlier entry to fall back to.");

        // The outcome COLUMN is deliberately not asserted here, and the assertion that was is gone.
        // `RebaselineLog.Load` refuses an outcome outside `RebaselineLog.Outcomes` twice over — it
        // appends a reason and then returns null instead of a list — so a row carrying a third
        // outcome never reaches `entries` at all, and `log.Findings.ShouldBeEmpty()` above has
        // already said so. A loop here checking membership would read as the live guard replacing
        // round 1's blanket `accepted`, and would be incapable of failing. The reader owns that
        // column. What the reader does NOT own is below.

        // ONE WALK, CARRYING THE PIN, and that is the whole subtlety of this register. §3's column
        // table declares `rejected` a first-class outcome and §4 lists a pin citing one as a
        // refusal the harness raises, so a rejected row is a row this register may hold. What it
        // records is step 4 (b) — a rig fault, re-export, and THE PIN STAYS — which is a move that
        // did not happen. So a rejected row's `To build` is a build the pin never took and does not
        // become the value the next row must start from; and its own `From build` is the pin as it
        // stood, exactly as an accepted row's is. Both halves matter and each fails a different
        // way: walking every row AS IF it moved the pin reds on the first rejected entry anyone
        // appends and misdiagnoses it as a missing entry, which is worse than not checking, while
        // walking only the accepted rows leaves a rejected row's `From build` compared to nothing
        // at all — and nothing else does compare it, since the reader parses that cell and stops.
        // The register holds no rejected row today, which is why this is worth landing before one
        // arrives rather than after.
        string pinId = entries[0].Id;
        string pin = entries[0].ToBuild.Directory;

        foreach (RebaselineLogEntry entry in entries.Skip(1))
        {
            // `—` is the commissioning row's cell and says nothing precedes; a second one would
            // claim a second commissioning, and a rejected row is as much a row with a pin behind
            // it as an accepted one.
            entry.FromBuild.ShouldNotBeNull(
                    $"{RebaselineLog.RelativePath} entry '{entry.Id}' is not the first row, so a "
                        + "pin stood before it and its value is known. `—` is the commissioning "
                        + "row's cell and says nothing precedes.")
                .Directory.ShouldBe(
                    pin,
                    $"{RebaselineLog.RelativePath} entry '{entry.Id}' leaves a build that '"
                        + pinId + "' — the accepted entry before it — did not arrive at, so the "
                        + "register has a gap: some pin stood between them with no entry "
                        + "authorising it. A rejected row between the two is not the explanation "
                        + "and is not exempt either: step 4 (b) leaves the pin where it was, so a "
                        + "rejected row neither advances this value nor may start anywhere else.");

            if (entry.AuthorisesPin)
            {
                pinId = entry.Id;
                pin = entry.ToBuild.Directory;
            }
        }

        // What is deliberately NOT asserted: that no rejected row names the pinned build. §2.4
        // step 4 (b) is "fix and re-export", so the same build legitimately comes back under a
        // later accepted entry, and a register holding both rows for one build is the procedure
        // working rather than a defect. That the pin cites an ACCEPTED entry for its own build is
        // The_committed_config_cites_the_entry_that_reviewed_the_build_it_pins, and it belongs
        // there rather than here.
    }

    [Fact]
    public void The_committed_config_cites_the_entry_that_reviewed_the_build_it_pins()
    {
        // FS-13 §2.4 step 5 made mechanical: the pin and its authorisation move in one commit or
        // not at all. So the committed config's citation has to resolve, in the committed register,
        // to an accepted entry FOR THE BUILD THE CONFIG PINS — which is the one relation a pin move
        // that forgot its citation would break, and the reason the reader resolves it on every run.
        HarnessConfigReader.Result loaded = HarnessConfigReader.Load(TestCorpus.RepoRoot);

        loaded.Findings.ShouldBeEmpty();

        HarnessConfig config = loaded.Config.ShouldNotBeNull();
        string cited = config.Oracle.ReviewRef.ShouldNotBeNull(
            "the committed config pins a build, and a pinned build with no "
                + RebaselineLog.ConfigKey + " is refused (FS-13 §2.4 step 5).");

        RebaselineLogEntry entry = RebaselineLog.Load(TestCorpus.RepoRoot)
            .Entries.ShouldNotBeNull()
            .Where(candidate => string.Equals(candidate.Id, cited, StringComparison.Ordinal))
            .ToArray()
            .ShouldHaveSingleItem(
                $"{RebaselineLog.RelativePath} does not declare exactly one entry '{cited}', which "
                    + $"is what {RepoLocator.ConfigRelativePath} cites.");

        entry.ToBuild.Directory.ShouldBe(
            config.Oracle.BaselineDirectory,
            $"entry '{cited}' reviewed a different build from the one the config pins — the "
                + "commonest silent move, where the build is edited and the citation is left "
                + "pointing at the review before it.");
        entry.Outcome.ShouldBe(RebaselineLog.Accepted);
    }

    [Fact]
    public void A_pinned_build_that_cites_no_review_is_refused()
    {
        using var repo = new PinnedRepo(reviewRef: null);

        Findings(repo).ShouldContain(finding =>
            finding.Contains("carries no " + RebaselineLog.ConfigKey, StringComparison.Ordinal)
            && finding.Contains("§2.4 step 5", StringComparison.Ordinal));
    }

    [Fact]
    public void A_review_reference_naming_no_entry_is_refused()
    {
        using var repo = new PinnedRepo(reviewRef: "RB-0009");

        Findings(repo).ShouldContain(finding =>
            finding.Contains("'RB-0009', which " + RebaselineLog.RelativePath + " does not declare",
                StringComparison.Ordinal));
    }

    [Fact]
    public void A_citation_left_pointing_at_the_previous_builds_review_is_refused()
    {
        // The silent move this guard exists for: the build is edited and the citation is not, so the
        // pin claims a review of a tree it is no longer on.
        using var repo = new PinnedRepo(log: TestCorpus.RebaselineLogText("16.0.18000.10000-MEC"));

        Findings(repo).ShouldContain(finding =>
            finding.Contains("cites " + TestCorpus.ReviewEntry, StringComparison.Ordinal)
            && finding.Contains("which reviewed 16.0.18000.10000-MEC", StringComparison.Ordinal));
    }

    [Fact]
    public void A_rejected_review_does_not_authorise_its_own_build()
    {
        // §2.4 step 4 (b): a rig fault is fixed and re-exported, and the pin stays where it was. The
        // entry is a completed record — it just is not one the pin may cite.
        using var repo = new PinnedRepo(
            log: TestCorpus.RebaselineLogText(Pinned, outcome: RebaselineLog.Rejected));

        Findings(repo).ShouldContain(finding =>
            finding.Contains("whose outcome is 'rejected'", StringComparison.Ordinal)
            && finding.Contains("§2.4 step 4 (b)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_review_reference_with_no_pin_records_a_move_that_did_not_happen()
    {
        using var repo = new PinnedRepo(build: null, channel: null, reviewRef: TestCorpus.ReviewEntry);

        Findings(repo).ShouldContain(finding =>
            finding.Contains("with no oracle build pinned", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pin_whose_log_is_missing_says_so_rather_than_that_the_entry_is_unknown()
    {
        // Two different problems with two different fixes: an operator told "RB-0001 is not declared"
        // goes looking for a row in a file that is not there.
        using var repo = new PinnedRepo(log: null);

        IReadOnlyList<string> findings = Findings(repo);

        findings.ShouldContain(finding =>
            finding.Contains("cannot be resolved", StringComparison.Ordinal));
        findings.ShouldContain(finding =>
            finding.Contains(RebaselineLog.RelativePath + " is missing", StringComparison.Ordinal));
    }

    [Fact]
    public void A_reviewed_pin_loads()
    {
        // The positive control. Without it every row above is satisfied by a guard that refuses
        // everything.
        using var repo = new PinnedRepo();

        HarnessConfigReader.Result loaded = HarnessConfigReader.Load(repo.Root);

        loaded.Findings.ShouldBeEmpty();
        OraclePin pin = loaded.Config.ShouldNotBeNull().Oracle;
        pin.BaselineDirectory.ShouldBe(Pinned);
        pin.ReviewRef.ShouldBe(TestCorpus.ReviewEntry);
    }

    [Fact]
    public void The_commissioning_row_carries_no_previous_build()
    {
        // The first pin a rig ever has is not a §2.4 re-baseline — nothing precedes it. It still gets
        // an entry, which is what makes the guard total rather than blind to the first move.
        RebaselineLog.Result log = RebaselineLog.Read(TestCorpus.RebaselineLogText(Pinned));

        RebaselineLogEntry entry = log.Entries.ShouldNotBeNull().ShouldHaveSingleItem();
        entry.FromBuild.ShouldBeNull();
        entry.ToBuild.Directory.ShouldBe(Pinned);
        entry.AuthorisesPin.ShouldBeTrue();
        entry.Date.ShouldBe(new DateOnly(2026, 3, 1));
    }

    [Fact]
    public void A_re_baseline_row_carries_the_build_the_pin_left()
    {
        RebaselineLog.Result log = RebaselineLog.Read(
            TestCorpus.RebaselineLogText(Pinned, fromBuild: "16.0.18000.10000-MEC"));

        log.Entries.ShouldNotBeNull().ShouldHaveSingleItem()
            .FromBuild.ShouldNotBeNull().Directory.ShouldBe("16.0.18000.10000-MEC");
    }

    [Theory]
    [InlineData("| RB-1 | 2026-03-01 | — | " + Pinned + " | 0 | accepted | a | RE-646 |", "not RB-nnnn")]
    [InlineData("| RB-0001 | 01/03/2026 | — | " + Pinned + " | 0 | accepted | a | RE-646 |", "not an ISO")]
    [InlineData("| RB-0001 | 2026-03-01 | 16.0 | " + Pinned + " | 0 | accepted | a | RE-646 |", "'From build'")]
    [InlineData("| RB-0001 | 2026-03-01 | — | MEC | 0 | accepted | a | RE-646 |", "'To build'")]
    [InlineData("| RB-0001 | 2026-03-01 | — | " + Pinned + " | many | accepted | a | RE-646 |", "not a count")]
    [InlineData("| RB-0001 | 2026-03-01 | — | " + Pinned + " | 0 | pending | a | RE-646 |", "outcome 'pending'")]
    [InlineData("| RB-0001 | 2026-03-01 | — | " + Pinned + " | 0 | accepted |  | RE-646 |", "names no reviewer")]
    [InlineData("| RB-0001 | 2026-03-01 | — | " + Pinned + " | 0 | accepted | a |  |", "names no tracker")]
    [InlineData("| RB-0001 | 2026-03-01 | — | " + Pinned + " | 0 | accepted |", "columns, not 8")]
    public void A_malformed_entry_is_a_finding_rather_than_a_skipped_row(string row, string expected)
    {
        // Skipping it would answer a citation of that entry with "no such entry", which reads as an
        // unreviewed pin and sends the operator to fix the config rather than the record.
        RebaselineLog.Result log = RebaselineLog.Read(Document(row));

        log.Entries.ShouldBeNull();
        log.Findings.ShouldContain(finding => finding.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Two_rows_with_one_id_are_refused_rather_than_resolved_to_the_first()
    {
        // A citation that resolves to two different reviews cannot be resolved at all, and whichever
        // one a reader picked would be the one nobody meant.
        RebaselineLog.Result log = RebaselineLog.Read(
            Document(
                "| RB-0001 | 2026-03-01 | — | " + Pinned + " | 0 | accepted | a | RE-646 |",
                "| RB-0001 | 2026-04-01 | " + Pinned + " | 16.0.20228.20190-MEC | 3 | rejected | b | RE-646 |"));

        log.Entries.ShouldBeNull();
        log.Findings.ShouldContain(finding =>
            finding.Contains("declares entry 'RB-0001' twice", StringComparison.Ordinal));
    }

    [Fact]
    public void A_document_with_no_entries_heading_can_carry_no_citation()
    {
        RebaselineLog.Result log = RebaselineLog.Read("# Not the log\n\n## Something else\n");

        log.Entries.ShouldBeNull();
        log.Findings.ShouldContain(finding =>
            finding.Contains("has no '" + RebaselineLog.EntriesHeading + "' heading", StringComparison.Ordinal));
    }

    [Fact]
    public void A_row_outside_the_entries_section_is_not_an_entry()
    {
        // §3 of the committed document has a table of its own describing the columns, and §Reviews
        // will grow prose tables per entry. Neither is the register, so the reader is scoped to the
        // one heading rather than to "any row starting RB-".
        RebaselineLog.Result log = RebaselineLog.Read(
            "## How to write one\n\n"
                + "| RB-0001 | 2026-03-01 | — | " + Pinned + " | 0 | accepted | a | RE-646 |\n\n"
                + RebaselineLog.EntriesHeading + "\n\n"
                + "| Entry | Date | From build | To build | Files reviewed | Outcome | Reviewers | Tracker |\n"
                + "|---|---|---|---|---|---|---|---|\n");

        log.Findings.ShouldBeEmpty();
        log.Entries.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    public void The_text_reader_checks_the_shape_of_a_citation_and_not_its_resolution()
    {
        // HarnessConfigReader.Read is handed text and the log is a second document, so the split is
        // structural. What Read can still say is that `oracle.reviewRef: yesterday` is not an id.
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(
            Config(Build, Channel, "yesterday"));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding =>
            finding.Contains("is not a " + RebaselineLog.RelativePath + " entry id", StringComparison.Ordinal));
    }

    [Fact]
    public void An_unauthorised_pin_stops_a_verb_that_never_reads_the_pin()
    {
        // The guard is in the configuration reader and not in one verb, because the tree a pin names
        // is what `score` measures against, what `oracle-export` exports into, and what the
        // scoreboard records beside every published number. `validate` reads none of that and stops
        // anyway: a pin nobody reviewed must not be usable at all.
        using var repo = new PinnedRepo(reviewRef: null);
        using var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");

        ToolRun run = TestCorpus.Run(
            "validate", "--corpus", corpus.Root, "--repo-root", repo.Root);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty();
        run.Stderr.ShouldContain(RebaselineLog.ConfigKey);
    }

    /// <summary>
    /// The entry table's eight columns in the order <see cref="RebaselineLog"/> reads them by
    /// position, each with a value no other cell of the row could be mistaken for.
    /// </summary>
    private static readonly (string Column, string Value)[] EntryColumns =
    [
        ("Entry", "RB-0007"),
        ("Date", "2026-05-04"),
        ("From build", "16.0.18000.10000-MEC"),
        ("To build", "16.0.20228.20190-MEC"),
        ("Files reviewed", "42"),
        ("Outcome", RebaselineLog.Accepted),
        ("Reviewers", "one synthetic reviewer"),
        ("Tracker", "RE-646"),
    ];

    [Fact]
    public void The_committed_log_declares_the_columns_the_reader_takes_by_position()
    {
        // RebaselineLog.Entry reads cells 1 to 8 by ORDINAL POSITION, and the order is declared
        // nowhere but docs/ops/rebaseline-log.md — twice, in §3's column table and in the §Entries
        // header. A reorder there is read silently: `From build` and `To build` swapped is the one
        // with consequences, and it refuses a correct pin with a message about the wrong build. Held
        // the way HrnTableTests holds FS-13's HRN table against Hrn.cs, because the document is the
        // contract and the parser must not quietly become it.
        string[] declared = Cells(TableRowsUnder(RebaselineLog.EntriesHeading)[0]);

        declared.ShouldBe(
            [.. EntryColumns.Select(column => column.Column)],
            ignoreOrder: false,
            RebaselineLog.RelativePath + " §Entries declares its columns in another order than "
                + "RebaselineLog.Entry reads them");

        // §3 is the second declaration, so the two cannot drift apart unnoticed either.
        TableRowsUnder("## 3. Writing an entry")
            .Skip(2)
            .Select(row => Cells(row)[0].Trim('`'))
            .ShouldBe([.. EntryColumns.Select(column => column.Column)], ignoreOrder: false);

        // And the order is the reader's, not this test's transcription of it: a row laid out in the
        // order the COMMITTED document declares parses into the matching fields. Swap two columns in
        // the document and the values swap with them, so the assertions below fail rather than the
        // parser silently reading a date as a build.
        string row = "| " + string.Join(
            " | ",
            declared.Select(column => EntryColumns.Single(cell => cell.Column == column).Value))
            + " |";

        RebaselineLogEntry entry = RebaselineLog
            .Read(
                RebaselineLog.EntriesHeading + "\n\n"
                    + "| " + string.Join(" | ", declared) + " |\n"
                    + "|" + string.Concat(declared.Select(_ => "---|")) + "\n"
                    + row + "\n")
            .Entries.ShouldNotBeNull()
            .ShouldHaveSingleItem();

        entry.Id.ShouldBe("RB-0007");
        entry.Date.ShouldBe(new DateOnly(2026, 5, 4));
        entry.FromBuild.ShouldNotBeNull().Directory.ShouldBe("16.0.18000.10000-MEC");
        entry.ToBuild.Directory.ShouldBe("16.0.20228.20190-MEC");
        entry.FilesReviewed.ShouldBe(42);
        entry.Outcome.ShouldBe(RebaselineLog.Accepted);
        entry.Reviewers.ShouldBe("one synthetic reviewer");
        entry.Tracker.ShouldBe("RE-646");
    }

    [Theory]
    [InlineData("th-TH")]
    [InlineData("fa-IR")]
    public void An_entry_date_is_read_by_the_iso_calendar_and_not_the_machines(string culture)
    {
        // The one culture-sensitive path this register has, and the one the repo's usual synthetic
        // hostile culture cannot reach: in the custom format `yyyy-MM-dd` the dashes are literals and
        // the digits come from the culture's CALENDAR, and a clone of the invariant culture has only
        // the Gregorian one. Both cultures below have another, so a parse that read CurrentCulture
        // would put an entry written 2026-05-04 in a different year — and the pin's authorisation
        // would then be dated to a review nobody wrote.
        var hostile = CultureInfo.GetCultureInfo(culture);

        // Self-check: without it a runner whose ICU data is missing would make the row vacuous.
        hostile.DateTimeFormat.Calendar
            .GetYear(new DateTime(2026, 5, 4, 0, 0, 0, DateTimeKind.Utc))
            .ShouldNotBe(
                2026,
                culture + " reads 2026 as 2026 here, so this row cannot see a calendar-sensitive parse");

        RebaselineLog.Result log = WithCulture(
            hostile,
            () => RebaselineLog.Read(Document(
                "| RB-0001 | 2026-05-04 | — | " + Pinned + " | 0 | accepted | a | RE-646 |")));

        log.Findings.ShouldBeEmpty();
        log.Entries.ShouldNotBeNull().ShouldHaveSingleItem().Date.ShouldBe(new DateOnly(2026, 5, 4));
    }

    [Fact]
    public void The_register_and_the_guard_refuse_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(() => RebaselineLog.Load(null!));
        Should.Throw<ArgumentNullException>(() => RebaselineLog.Read(null!));
        Should.Throw<ArgumentNullException>(() => RebaselineLog.IsEntryId(null!));
        Should.Throw<ArgumentNullException>(
            () => RebaselineLog.Authorise(null!, new OraclePin(Build, Channel, TestCorpus.ReviewEntry)));
        Should.Throw<ArgumentNullException>(
            () => RebaselineLog.Authorise(TestCorpus.RepoRoot, null!));
        Should.Throw<ArgumentNullException>(() => Hrn.RebaselineDiff(1, null!, Pinned));
        Should.Throw<ArgumentNullException>(() => Hrn.RebaselineDiff(1, Pinned, null!));
    }

    /// <summary>The committed log's lines, LF-normalised.</summary>
    private static string[] CommittedLines() =>
        [
            .. File.ReadAllText(RepoLocator.Absolute(TestCorpus.RepoRoot, RebaselineLog.RelativePath))
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Split('\n'),
        ];

    /// <summary>The rows of the first table under one of the committed log's headings.</summary>
    /// <remarks>
    /// Row 0 is the header and row 1 the delimiter, which is the shape a GFM table has and the shape
    /// the two callers above index into.
    /// </remarks>
    private static string[] TableRowsUnder(string heading)
    {
        string[] lines = CommittedLines();
        int at = Array.FindIndex(lines, line => string.Equals(line.Trim(), heading, StringComparison.Ordinal));

        at.ShouldBeGreaterThan(
            -1,
            RebaselineLog.RelativePath + " has no '" + heading + "' heading, so nothing declares the "
                + "columns RebaselineLog.Entry reads by position");

        return
        [
            .. lines
                .Skip(at + 1)
                .SkipWhile(line => !line.TrimStart().StartsWith('|'))
                .TakeWhile(line => line.TrimStart().StartsWith('|')),
        ];
    }

    /// <summary>One table row's cells, the outer pipes dropped.</summary>
    private static string[] Cells(string row) =>
        [.. row.Trim().Trim('|').Split('|').Select(cell => cell.Trim())];

    /// <summary>Runs one read with the ambient culture replaced, and puts it back.</summary>
    private static T WithCulture<T>(CultureInfo culture, Func<T> read)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            return read();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>The findings loading a repository's configuration produced.</summary>
    private static IReadOnlyList<string> Findings(PinnedRepo repo)
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Load(repo.Root);

        loaded.Config.ShouldBeNull("the pin is not authorised, so the configuration may not load");
        return loaded.Findings;
    }

    /// <summary>A log document holding the given entry rows.</summary>
    private static string Document(params string[] rows) =>
        RebaselineLog.EntriesHeading + "\n\n"
            + "| Entry | Date | From build | To build | Files reviewed | Outcome | Reviewers | Tracker |\n"
            + "|---|---|---|---|---|---|---|---|\n"
            + string.Join("\n", rows) + "\n";

    private static string Config(string? build, string? channel, string? reviewRef) =>
        "version: 1\n"
            + "oracle:\n"
            + "  build: " + (build ?? "null") + "\n"
            + "  channel: " + (channel ?? "null") + "\n"
            + "  reviewRef: " + (reviewRef ?? "null") + "\n"
            + "fontProfiles:\n"
            + "  - ms-fonts\n"
            + "  - ofl-only\n"
            + "paths:\n"
            + "  corpus: corpus\n"
            + "  oracle: oracle\n"
            + "  runs: runs\n"
            + "  fonts: fonts\n"
            + "referenceDate: 2000-01-01\n"
            // Required since RE-640; inert here, as `rebaseline` runs no RUBRIC §8 test.
            + "release: M1\n"
            + "rubric:\n"
            + "  version: 1.0.0\n"
            + "  signedDate: null\n";

    /// <summary>A repository whose configuration pins a build, with or without a log to cite.</summary>
    private sealed class PinnedRepo : IDisposable
    {
        internal PinnedRepo(
            string? build = Build,
            string? channel = Channel,
            string? reviewRef = TestCorpus.ReviewEntry,
            string? log = "")
        {
            Root = Path.Combine(
                Path.GetTempPath(),
                "rh-log-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

            Write(Path.Combine(Root, "rendlio.sln"), "Microsoft Visual Studio Solution File\n");
            Write(Path.Combine(Root, "spec", "harness-config.yaml"), Config(build, channel, reviewRef));

            // "" means the default log, which authorises the pinned build; null means no log at all.
            if (log is not null)
            {
                Write(
                    Path.Combine(Root, RebaselineLog.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
                    log.Length == 0 ? TestCorpus.RebaselineLogText(Pinned) : log);
            }
        }

        internal string Root { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(
                path,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                    .GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal)));
        }
    }
}
