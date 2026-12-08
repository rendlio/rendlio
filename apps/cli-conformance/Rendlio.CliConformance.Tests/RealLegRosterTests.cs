using System.Reflection;
using System.Text.RegularExpressions;
using Xunit.Sdk;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The roster of tests that do not run against the real CLI, pinned. Which contracts a leg
/// <em>declines</em> to check is itself a contract, and this is where it is written down.
/// </summary>
/// <remarks>
/// <para>A skipped contract reads as a kept one — that is the whole hazard of the skip mechanism
/// this suite needs in order to be binary-agnostic (CONFORMANCE.md gives rows T8–T10 a stub-only
/// trigger, and the <c>PLAY_*</c> hooks have no subject on the real binary at all). Without a
/// roster, a red row on the real leg could be quieted by adding an attribute, and swap day would be
/// proven by a suite that had stopped asserting the thing that failed.</para>
/// <para>So the exemption list is data, in one place, and the tests below hold it from both
/// sides: nothing may be exempt that is not on this list, and every entry must still exist. Adding
/// a skip means editing a list a reviewer reads, which is the point. The <c>Row</c> trait
/// vocabulary below is the same argument for the other list this class owns — which rows exist at
/// all — and is held the same way.</para>
/// <para>Reflection rather than a hand-kept count: a new stub-only test in any class lands here
/// whether or not its author thought about the real leg.</para>
/// </remarks>
[Trait("Row", "roster")]
public sealed class RealLegRosterTests
{
    /// <summary>
    /// Every test in this assembly that does not run against the real CLI, and the reason it
    /// claims. Grouped by the document that owes the answer; both sides are sorted before
    /// comparison, so the order below is for reading rather than for the assertion.
    /// </summary>
    private static readonly (string Test, string Reason)[] Roster =
    [
        // CONFORMANCE.md §2 — the three rows whose real trigger the table leaves open.
        ($"{nameof(ContractMatrixTests)}.T10_an_internal_error_exits_5_and_asks_for_an_issue",
            RealLegGaps.OpenB),
        ($"{nameof(ContractMatrixTests)}.T8_a_resource_limit_deletes_the_output_and_reports_resource_limit",
            RealLegGaps.OpenBZipBombFixture),
        ($"{nameof(ContractMatrixTests)}.T9_a_timeout_reports_resource_limit_and_carries_W8109",
            RealLegGaps.OpenB),

        // CONFORMANCE.md §4's other two open rows, added when the progressive leg was armed
        // (2026-11-12). Neither is a missing trigger: both rows run on the real binary and get an
        // answer a second normative text disagrees with, which is what the RFC is for. These are
        // the two entries whose deletion the leg is waiting on — OPEN-A and OPEN-C answered means
        // T12 and assertion 6 come back, on the same leg, in the diff that applies the ruling.
        ($"{nameof(ContractMatrixTests)}.T12_diagnose_on_a_vba_file_reports_the_vba_contract_and_still_writes_no_document",
            RealLegGaps.OpenA),
        ($"{nameof(FileNamePrivacyTests)}.A_worker_shaped_invocation_writes_no_input_fileName",
            RealLegGaps.OpenC),
        ($"{nameof(ContractMatrixTests)}.T5_the_message_names_the_remedy_for_a_password_protected_container",
            RealLegGaps.OpenD),

        // CONFORMANCE.md §2's stub sandbox/limit fidelity notes, plus the environment scrub, whose
        // only observable channel is the same stub-only acknowledgement.
        ($"{nameof(StubFidelityTests)}.An_inherited_engine_variable_does_not_reach_the_binary_under_test",
            RealLegGaps.StubFidelityNotes),
        ($"{nameof(StubFidelityTests)}.The_forced_resource_limit_reports_W8110_with_the_FS12_byte_template",
            RealLegGaps.StubFidelityNotes),
        ($"{nameof(StubFidelityTests)}.The_sandbox_acknowledgement_is_caused_by_the_env_var_and_not_a_constant",
            RealLegGaps.StubFidelityNotes),
        ($"{nameof(StubFidelityTests)}.The_sandbox_refuses_the_font_options_with_the_W8112_wording",
            RealLegGaps.StubFidelityNotes),

        // CONFORMANCE.md §3 — the two hooks no §2 row reaches.
        ($"{nameof(StubHookTests)}.PLAY_STUB_EXIT_0_simulates_a_licensed_clean_run_with_no_watermark_warning",
            RealLegGaps.PlayHooks),
        ($"{nameof(StubHookTests)}.PLAY_STUB_EXIT_2_forces_one_unsupported_feature_entry",
            RealLegGaps.PlayHooks),
    ];

    [Fact]
    public void Exactly_the_rostered_tests_are_stub_only_and_each_claims_the_rostered_reason()
    {
        StubOnlyTests().ShouldBe(
            [.. Roster.OrderBy(entry => entry.Test, StringComparer.Ordinal)],
            "The set of tests that skip against the real CLI has changed. Every one of them is a "
            + "contract this suite declines to check at swap day, so the list belongs in a diff: "
            + "add the entry to RealLegRosterTests.Roster, or take the attribute off.");
    }

    /// <summary>
    /// The <c>Row</c> trait vocabulary. The <c>T</c>-prefixed entries are CONFORMANCE.md §2's row
    /// ids and the array below is their whole extent — the third row named in the remarks holds
    /// them to §2's own list, so this sentence does not have to count them; the rest name the
    /// things this suite asserts that §2 does not have a row for.
    /// </summary>
    /// <remarks>
    /// Held from three sides, because a vocabulary checked in one direction only is a list that can
    /// shrink: every test claims an entry
    /// (<see cref="Every_test_carries_exactly_one_known_Row_trait"/>), every entry is claimed by a
    /// test (<see cref="Every_known_Row_trait_is_carried_by_at_least_one_test"/>), and the row-id
    /// half is CONFORMANCE.md §2's own
    /// (<see cref="The_row_id_vocabulary_is_exactly_the_one_CONFORMANCE_md_section_2_declares"/>).
    /// </remarks>
    private static readonly string[] KnownRowTraits =
    [
        "T1", "T2", "T3", "T4", "T5", "T6", "T7", "T8", "T9", "T10", "T11", "T12", "T13", "T14",
        "T15", "T16",
        // Which binary, and that it answers at all — every leg runs these whatever else it selects.
        "seam",
        // The suite's own non-vacuity proofs: the fixtures' byte properties, the schema validator,
        // the standing assertions, the version announcement, the PDF reader, this roster, and
        // CONFORMANCE.md §4's own cross-references. The middle four are `selftest`.
        "fixtures", "selftest", "roster", "doc",
        // Properties that hold across rows rather than within one.
        "determinism",
        // Standing assertion 6 stated as its own subject, because it is the one standing assertion
        // whose answer differs by binary and the only one §4 gives an open row (OPEN-C). Its own
        // trait rather than a row id: it is not a §2 input class, and the progressive leg has to be
        // able to select it so the decline appears in that leg's results.
        "privacy",
        // FS-10 §6's human summary line — the one stream §2's rows read for shape but never for
        // what it says (CONFORMANCE.md header: the FS governs the CLI contract).
        "summary",
        // The stub-only ground of CONFORMANCE.md §3 and §2's fidelity notes.
        "hook", "fidelity",
    ];

    [Fact]
    public void Every_test_carries_exactly_one_known_Row_trait()
    {
        // A leg selects rows with `--filter Row=…` (CONFORMANCE.md §5's progressive leg is "rows
        // T4-T6, T11-T13"), so a test with no Row trait is one no filtered leg can ever run — it
        // would sit in the assembly looking like coverage. A misspelt value is the same failure
        // with a plausible-looking cause.
        string[] wrong =
        [
            .. TestMethods()
                .Select(static method => (Method: method, Traits: RowTraits(method)))
                .Where(static pair =>
                    pair.Traits.Length != 1 || !KnownRowTraits.Contains(pair.Traits[0], StringComparer.Ordinal))
                .Select(static pair => $"{Name(pair.Method)} -> [{string.Join(", ", pair.Traits)}]")
                .Order(StringComparer.Ordinal),
        ];

        wrong.ShouldBeEmpty(
            "Each test needs exactly one [Trait(\"Row\", …)] — on the method, or once on its class — "
            + $"with a value from RealLegRosterTests.KnownRowTraits ({string.Join(", ", KnownRowTraits)}).");
    }

    [Fact]
    public void Every_known_Row_trait_is_carried_by_at_least_one_test()
    {
        // The other direction, and the one that was missing. The test above proves every *test*
        // claims a known row; nothing proved every *row* is claimed by a test — so a row's method
        // could be deleted or renamed with nothing in the repo turning red. The stub leg would
        // simply count one lower (this assembly has no test-gate floor; spec/test-assemblies.json
        // is the engine manifest and does not cover apps/), the real leg selects by trait rather
        // than by name, and the roster above pins method names for T8–T10 only.
        //
        // Equality rather than containment, so it holds both ways: a row that loses its last test
        // is a contract nothing checks, and a trait retired from the vocabulary must lose its tests
        // in the same edit. Same shape as FixtureIntegrityTests' both-directions check on the
        // fixture set, for the same reason.
        TraitsInUse().ShouldBe(
            [.. KnownRowTraits.Order(StringComparer.Ordinal)],
            "The Row trait vocabulary and the traits the tests actually carry have diverged. A "
            + "CONFORMANCE.md §2 row with no test is a contract nothing checks — the seam is a test "
            + "suite, not folklore — and a vocabulary entry with no test is that one step earlier.");
    }

    [Fact]
    public void The_row_id_vocabulary_is_exactly_the_one_CONFORMANCE_md_section_2_declares()
    {
        // What anchors the fact above to something outside the suite. On its own, retiring a row is
        // two deletions inside this assembly — the method and the vocabulary entry — and §2 goes on
        // claiming the row. With this, the authority is the normative table itself: a row leaves the
        // suite only when it leaves the document that defines the seam, in a diff that says so.
        string[] declared =
            [.. ConformanceDocument.ContractTableRowIds().Order(StringComparer.Ordinal)];

        declared.ShouldNotBeEmpty(
            "§2's contract table parsed to no row ids at all, so this comparison would hold for any "
            + "vocabulary. Check the table's shape before trusting a green here.");

        KnownRowIds().ShouldBe(
            declared,
            "CONFORMANCE.md §2's row ids and RealLegRosterTests.KnownRowTraits have diverged. A row "
            + "added to the table needs a test carrying its id; a row deleted from the table needs "
            + "its test and its vocabulary entry to go with it.");
    }

    [Fact]
    public void The_real_leg_s_row_filter_names_only_traits_this_suite_carries()
    {
        // The third way a contract vanishes quietly, and the only one that leaves no trace in this
        // assembly at all: the real leg selects its rows with `--filter "Row=…|Row=…"` in
        // apps-ci.yml, and that expression is a hand-kept copy of the vocabulary above with nothing
        // comparing the two. Retire or rename a trait and the facts above force the suite to stay
        // consistent with itself — while the workflow goes on naming a value no test carries, VSTest
        // matches nothing for it, and the leg reports green over a smaller set of rows than the one
        // whoever flipped `if: false` believes they enabled. The engine lane holds fuzz-nightly.yml
        // to FS-12 §14.1 the same way, for the same reason.
        string[] expressions = RealLegRowFilters();

        // Zero is not a failure: an unfiltered leg runs every row, which is what B2-20 is for and
        // is more coverage rather than less. What would be a failure is a filter this test could no
        // longer see, so the slice it was read from is checked instead.
        foreach (string expression in expressions)
        {
            string[] tokens =
                [.. expression.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

            tokens.ShouldNotBeEmpty($"'{expression}' in {RealLegJobHeader} selects nothing.");

            string[] notRowTraits =
                [.. tokens.Where(static token => !token.StartsWith(RowTraitPrefix, StringComparison.Ordinal))];

            notRowTraits.ShouldBeEmpty(
                $"The real leg's filter '{expression}' has a clause that is not a `Row` trait. The "
                + "row subset is selected through that trait and nothing else (CONFORMANCE.md §5), "
                + "so a clause on any other property is one this test cannot hold to the "
                + "vocabulary.");

            string[] values = [.. tokens.Select(static token => token[RowTraitPrefix.Length..])];

            string[] unknown =
                [.. values.Where(static value => !KnownRowTraits.Contains(value, StringComparer.Ordinal))
                    .Order(StringComparer.Ordinal)];

            unknown.ShouldBeEmpty(
                $"{RepoPaths.AppsWorkflow} selects rows by `Row` trait values this suite does not "
                + "carry, so VSTest matches nothing for them and the real leg silently runs a "
                + "smaller set than it appears to. Either the trait was renamed here and not there, "
                + "or the filter has a typo. The vocabulary is "
                + $"[{string.Join(", ", KnownRowTraits)}].");

            // And the row-id half against §2 itself, the same authority the vocabulary is anchored
            // to above — so a filter naming a row the table no longer declares is caught even if
            // the vocabulary entry outlived it.
            string[] declared = ConformanceDocument.ContractTableRowIds();
            string[] retired =
                [.. values.Where(ConformanceDocument.IsRowId)
                    .Where(value => !declared.Contains(value, StringComparer.Ordinal))
                    .Order(StringComparer.Ordinal)];

            retired.ShouldBeEmpty(
                $"{RepoPaths.AppsWorkflow} selects rows CONFORMANCE.md §2 no longer declares.");

            // The groups the workflow's own comment calls "the trait groups every leg needs".
            // Without `seam` the leg would not check which binary it is even testing; without
            // `roster` it would not check which contracts it is declining to check; without
            // `fixtures` the rows it does run could be asserting a different input class than they
            // name; without `privacy` standing assertion 6 would be declined with nothing in the
            // results saying so. Each is cheap and each is the reason the others can be trusted.
            foreach (string group in AlwaysSelected)
            {
                values.ShouldContain(
                    group,
                    $"The real leg's filter drops `Row={group}`. CONFORMANCE.md §5 narrows the leg "
                    + "by input-class row, not by the checks that say the leg ran against the right "
                    + "binary over the right fixtures and declined only the rostered rows.");
            }
        }
    }

    [Fact]
    public void The_cardinal_section_5_states_is_the_one_the_real_leg_s_filter_selects()
    {
        // What CONFORMANCE.md §5 tells a reader a green real leg means: so many cases keeping a
        // contract, so many declining one, out of a run count that is neither. It is the one claim
        // in that section a reader cannot check by reading, and it has rotted once already —
        // written 29 kept / 3 declined / 32 selected, it became 30/3/33 the day `Row=roster`
        // gained a fact, and stayed wrong until somebody ran the leg. Nothing in it needs the
        // binary: the filter is in apps-ci.yml, the traits are attributes, and which of the
        // selected cases decline is the Roster above. So it is derived here, and §5 is held to the
        // arithmetic and never to the sentence — ConformanceDocument.RealLegCardinal reads a code
        // span, so rewording the paragraph around it stays free.
        //
        // WHY HERE, and not in ConformanceDocumentTests where a `Row=doc` fact would leave the
        // count unmoved by its own existence: every input is already in this class and read
        // exactly once — the leg's filter through the same RealLegRowFilters() the fact above
        // uses, the traits through the same reflection, the declines through the same Roster. The
        // other home has none of the three, so it would need a second reading of the same YAML and
        // of the same attributes, and this file treats a second reading of that workflow as the
        // hazard rather than the cost (JobSlice: "a second reading of the same YAML is how the two
        // would come to disagree about where a job ends"). Two spellings disagreeing about what
        // the leg selects is the drift this number is being pinned against.
        //
        // The price of that choice, written down because it is not self-evident: this fact is
        // itself `Row=roster`, so the leg selects it and the total it pins counts it. §5's cardinal
        // moved by one in the commit that added this test. That is honest rather than circular —
        // the leg really does run one more case now — but a reader holding the number against the
        // 2026-11-12 measurement should know where the extra case came from.
        ConformanceDocument.LegCardinal stated = ConformanceDocument.RealLegCardinal();
        (int selected, int declined) = RealLegCaseCounts();

        // Non-vacuity, the premise all three comparisons take: a filter that matched no test, or a
        // reflection pass that found none, would let any three numbers through.
        selected.ShouldBeGreaterThan(
            0,
            "The real leg's filter selects no test case in this assembly, so the comparisons below "
            + "would hold for whatever §5 happens to say.");

        stated.Selected.ShouldBe(
            selected,
            $"CONFORMANCE.md §5 states {stated.Selected} selected cases and the leg's filter "
            + $"selects {selected}. The number moves whenever a test joins one of the "
            + "always-selected trait groups or one of the row ids §5 gives the leg — correct the "
            + "span, never the filter.");

        stated.Declined.ShouldBe(
            declined,
            $"CONFORMANCE.md §5 states {stated.Declined} declined cases and {declined} of the "
            + "selected ones skip on a rostered open row. A decline appearing or disappearing is "
            + "an open row opening or closing, so read §4 before editing the span.");

        stated.Kept.ShouldBe(
            selected - declined,
            $"CONFORMANCE.md §5 states {stated.Kept} cases kept. The leg selects {selected} and "
            + $"{declined} of those decline, so {selected - declined} are kept.");
    }

    [Fact]
    public void The_stub_leg_runs_the_whole_suite_rather_than_a_row_subset()
    {
        // The same hazard as the fact above, on the leg that carries this WI's acceptance criterion
        // ("suite green vs stub in CI on every PR"). The stub is the binary every row was written
        // for, so — in the stub leg's own words — "a row this leg does not run is a row nothing
        // runs". That was a comment, and until now only a comment: measured, adding
        // `--filter "Row=T1"` to the stub leg leaves all 74 tests green and nothing in the repo
        // says the other thirteen rows stopped being CI's business.
        //
        // Not symmetric with the real leg, and deliberately so. There a filter is CONFORMANCE.md
        // §5's progressive slice and the check is that its clauses name traits that exist; here any
        // filter at all is the finding.
        string job = JobSlice(StubLegJobHeader);

        job.ShouldContain(
            $"CLI_UNDER_TEST_KIND: {CliUnderTest.StubKind}",
            Case.Sensitive,
            $"The '{StubLegJobHeader.Trim()}' slice does not set CLI_UNDER_TEST_KIND=stub, so it is "
            + "not the leg this test is about.");
        job.ShouldContain("dotnet test", Case.Sensitive);

        string[] filters =
            [.. Regex.Matches(job, RowFilterPattern).Select(static match => match.Groups["expression"].Value)];

        filters.ShouldBeEmpty(
            $"{RepoPaths.AppsWorkflow}'s stub leg has acquired a --filter. It is the only leg that "
            + "runs on every PR, and a filtered one reports green over a subset while every row "
            + "outside it stops being checked anywhere — including, if the filter excludes "
            + "`Row=roster`, this test. Scope with --filter locally; leave the leg whole.");
    }

    [Fact]
    public void Neither_leg_is_switched_off_by_a_job_level_condition()
    {
        // The way a contract vanishes that every fact above is blind to: not the row, not the
        // trait, not the filter — the JOB. `playground-real-cli` spent its first life as
        // `if: false`, "present and skipped", with the workflow's own box calling that line "THE
        // ONE LINE THAT ENABLES IT"; RE-255 removed it. Every other fact in this class reads the
        // job's TEXT, so all of them were green across that whole period: the filter named traits
        // that existed, the roster matched the attributes, and the leg asserted nothing whatsoever
        // against a real binary. Measured before this test existed — putting `if: false` back on
        // either job leaves the suite green.
        //
        // Job level, not step level, and the indentation is the whole distinction. A step's `if:`
        // sits at eight spaces and both legs use one (`if: always()`, so a red run still uploads
        // its results); a job's own condition sits at four, which is where `if: false` sat. Making
        // a leg conditional on purpose stays possible — it just has to be a diff that edits this
        // test too, which is the same discipline the roster and the row vocabulary already impose.
        foreach (string jobHeader in new[] { RealLegJobHeader, StubLegJobHeader })
        {
            string job = JobSlice(jobHeader);

            // Non-vacuity, the premise both facts above take of the same slice: one that no longer
            // carries the leg's own test step is one this fact would pass over in silence.
            job.ShouldContain(
                "dotnet test",
                Case.Sensitive,
                $"The '{jobHeader.Trim()}' slice runs no `dotnet test`, so it is not the leg this "
                + "test is about and nothing was checked about it.");

            string[] conditions =
            [
                .. job.Split('\n')
                    .Where(static line => line.StartsWith(JobLevelCondition, StringComparison.Ordinal)),
            ];

            conditions.ShouldBeEmpty(
                $"'{jobHeader.Trim()}' in {RepoPaths.AppsWorkflow} has acquired a job-level "
                + "condition, so CI may decline to run the leg at all. Both legs run on every "
                + "trigger — the stub leg because it is the one that proves the suite, the real "
                + "leg since CONFORMANCE.md §5's progressive integration armed it — and a leg that "
                + "does not run asserts nothing while every other fact in this class goes on "
                + "reading its text and passing.");
        }
    }

    [Fact]
    public void No_test_in_this_suite_is_skipped_unconditionally()
    {
        // The other way to make a contract vanish quietly: `[Fact(Skip = "...")]`. A skip that is
        // not conditioned on the binary under test is a row nobody runs on either leg.
        string[] unconditional =
        [
            .. TestMethods()
                .Select(static method => (Method: method, Fact: method.GetCustomAttribute<FactAttribute>()))
                .Where(static pair =>
                    pair.Fact?.Skip is not null
                    && pair.Fact is not StubOnlyFactAttribute
                    && pair.Fact is not StubOnlyTheoryAttribute)
                .Select(static pair => Name(pair.Method))
                .Order(StringComparer.Ordinal),
        ];

        unconditional.ShouldBeEmpty(
            "Use [StubOnlyFact]/[StubOnlyTheory] with a RealLegGaps reason, which skips only "
            + "against the real binary and is rostered above.");
    }

    [Fact]
    public void Nothing_is_skipped_when_the_binary_under_test_is_the_stub()
    {
        // The stub leg is the one CI runs on every PR, and it is the leg that proves the suite. If
        // a stub-only attribute could skip there too, the acceptance criterion "suite green vs stub"
        // would be satisfiable by skipping everything.
        if (!string.Equals(CliUnderTest.Kind, CliUnderTest.StubKind, StringComparison.Ordinal))
        {
            RealLegGaps.SkipWhenTheBinaryIsReal(RealLegGaps.PlayHooks).ShouldNotBeNull(
                $"CLI_UNDER_TEST_KIND is '{CliUnderTest.Kind}', so a stub-only test must carry a "
                + "skip reason.");
            return;
        }

        string[] skipped =
        [
            .. TestMethods()
                .Where(static method => method.GetCustomAttribute<FactAttribute>()?.Skip is not null)
                .Select(Name)
                .Order(StringComparer.Ordinal),
        ];

        skipped.ShouldBeEmpty(
            "CLI_UNDER_TEST_KIND=stub is the leg every row was written for, so no row may skip on "
            + "it.");
    }

    /// <summary>The <c>--filter</c> clause prefix that selects on the <c>Row</c> trait.</summary>
    private const string RowTraitPrefix = "Row=";

    /// <summary>
    /// A job's OWN <c>if:</c>, at the indentation a job's properties take — two levels in, where
    /// <c>runs-on</c> and <c>timeout-minutes</c> sit. A step's condition is four spaces deeper and
    /// is not this.
    /// </summary>
    private const string JobLevelCondition = "    if:";

    /// <summary>The real leg's job header in <c>apps-ci.yml</c>, at YAML job indentation.</summary>
    private const string RealLegJobHeader = "  playground-real-cli:";

    /// <summary>The stub leg's job header — the one CI runs on every PR.</summary>
    private const string StubLegJobHeader = "  playground:";

    /// <summary>A quoted VSTest <c>--filter</c> expression.</summary>
    private const string RowFilterPattern = @"--filter\s+""(?<expression>[^""]*)""";

    /// <summary>
    /// The trait groups the real leg selects whatever row subset CONFORMANCE.md §5 gives it — the
    /// four the workflow's own comment names.
    /// </summary>
    /// <remarks>
    /// <c>privacy</c> joined the other three when the progressive leg was armed, and it is the one
    /// whose absence would be silent rather than obvious. The other three make the leg's own
    /// verdict readable; this one is the only place the leg says out loud that standing assertion 6
    /// is not being held against the real binary. <see cref="CompatReport"/> declines that
    /// assertion whether or not the filter selects the row that carries the decline, so dropping
    /// `Row=privacy` would leave the leg green over rows the assertion had quietly stopped
    /// applying to, with no skip anywhere in the results saying so — the "a skipped contract reads
    /// as a kept one" failure this whole class exists to make impossible.
    /// </remarks>
    private static readonly string[] AlwaysSelected = ["seam", "fixtures", "roster", "privacy"];

    /// <summary>
    /// Every <c>--filter</c> expression inside the real-CLI job of <c>apps-ci.yml</c>.
    /// </summary>
    /// <remarks>
    /// Scoped to that job on purpose: the stub leg deliberately runs unfiltered ("a row this leg
    /// does not run is a row nothing runs"), which is a different question and has its own fact in
    /// <see cref="The_stub_leg_runs_the_whole_suite_rather_than_a_row_subset"/>.
    /// </remarks>
    /// <returns>The quoted expressions, in file order; empty when the leg is unfiltered.</returns>
    private static string[] RealLegRowFilters()
    {
        string job = JobSlice(RealLegJobHeader);

        // Non-vacuity: prove the slice is the real leg and that it still runs the suite, so a
        // reformatted workflow cannot leave this test quietly reading an empty string.
        job.ShouldContain(
            $"CLI_UNDER_TEST_KIND: {CliUnderTest.RealKind}",
            Case.Sensitive,
            $"The '{RealLegJobHeader.Trim()}' slice does not set CLI_UNDER_TEST_KIND=real, so it is "
            + "not the leg this test is about.");
        job.ShouldContain("dotnet test", Case.Sensitive);

        return
            [.. Regex.Matches(job, RowFilterPattern)
                .Select(static match => match.Groups["expression"].Value)];
    }

    /// <summary>
    /// One job's body in <c>apps-ci.yml</c>, from the line after its header to the next job at the
    /// same indentation (or the end of the file).
    /// </summary>
    /// <remarks>
    /// Shared by both legs' facts: the two ask opposite questions of the same file — the real leg's
    /// filter must name traits that exist, the stub leg must have no filter — and a second reading
    /// of the same YAML is how the two would come to disagree about where a job ends. The header
    /// match includes the leading newline and the trailing colon, so <c>playground:</c> cannot
    /// match <c>playground-real-cli:</c>.
    /// </remarks>
    /// <param name="jobHeader">The job's header line, at YAML job indentation.</param>
    /// <returns>The job body.</returns>
    private static string JobSlice(string jobHeader)
    {
        string workflow = File.ReadAllText(RepoPaths.AppsWorkflow);

        int header = workflow.IndexOf($"\n{jobHeader}", StringComparison.Ordinal);
        header.ShouldBeGreaterThan(
            -1,
            $"{RepoPaths.AppsWorkflow} has no '{jobHeader.Trim()}' job. It is one of this suite's "
            + "two legs (CONFORMANCE.md §5); renaming it is fine, but leaving this test reading "
            + "nothing is how what it checks stops being checked.");

        int body = workflow.IndexOf('\n', header + 1) + 1;
        Match next = Regex.Match(
            workflow[body..],
            @"^  [A-Za-z][A-Za-z0-9_.-]*:",
            RegexOptions.Multiline);

        return next.Success ? workflow[body..(body + next.Index)] : workflow[body..];
    }

    /// <summary>
    /// What the real leg actually runs: how many test cases its row filter selects, and how many
    /// of those decline their contract by skipping on a rostered open row.
    /// </summary>
    /// <remarks>
    /// <para>Cases and not methods, because the number CONFORMANCE.md §5 states is the one the
    /// leg's own run reports, and a <c>[Theory]</c> reports one line per arm — row T13 alone is
    /// four of them.</para>
    /// <para>Arms are counted from the <c>[InlineData]</c> attributes rather than by asking xUnit
    /// for a theory's data: a <c>[MemberData]</c> factory has to be RUN to be counted, and running
    /// one outside a test is not free in this suite — the <c>selftest</c> factories convert, which
    /// is why they carry <c>DisableDiscoveryEnumeration</c> and why the real leg's step comment in
    /// <c>apps-ci.yml</c> says its own exclusion of them depends on that flag. So a selected method
    /// carrying any other data attribute fails <see cref="Cases"/> rather than being guessed at.</para>
    /// </remarks>
    /// <returns>The selected case count, and the declined subset of it.</returns>
    private static (int Selected, int Declined) RealLegCaseCounts()
    {
        string[] selectedTraits = RealLegSelectedTraits();

        MethodInfo[] selected =
        [
            .. TestMethods()
                .Where(method => RowTraits(method)
                    .Any(trait => selectedTraits.Contains(trait, StringComparer.Ordinal))),
        ];

        return (
            selected.Sum(Cases),
            selected.Where(static method => StubOnlyReason(method) is not null).Sum(Cases));
    }

    /// <summary>
    /// The <c>Row</c> trait values the real leg selects — every value its filter names, or the
    /// whole vocabulary when it has no filter.
    /// </summary>
    /// <remarks>
    /// The unfiltered case is B2-20's, and it is not "selects nothing": a leg without a
    /// <c>--filter</c> runs every row, so reading zero filters as zero rows would collapse the
    /// cardinal to nought on the day the leg widens to the whole suite — the one day the number
    /// most needs to be right. <see cref="The_real_leg_s_row_filter_names_only_traits_this_suite_carries"/>
    /// is what keeps the filtered case honest, by holding every value the filter names to
    /// <see cref="KnownRowTraits"/>.
    /// </remarks>
    /// <returns>The values, deduplicated.</returns>
    private static string[] RealLegSelectedTraits()
    {
        string[] expressions = RealLegRowFilters();

        return expressions.Length == 0
            ? KnownRowTraits
            :
            [
                .. expressions
                    .SelectMany(static expression => expression.Split(
                        '|',
                        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    .Where(static token => token.StartsWith(RowTraitPrefix, StringComparison.Ordinal))
                    .Select(static token => token[RowTraitPrefix.Length..])
                    .Distinct(StringComparer.Ordinal),
            ];
    }

    /// <summary>How many test cases one method contributes to a run.</summary>
    /// <param name="method">A test method the real leg selects.</param>
    /// <returns>One for a <c>[Fact]</c>; the arm count for an <c>[InlineData]</c> theory.</returns>
    private static int Cases(MethodInfo method)
    {
        DataAttribute[] data = [.. method.GetCustomAttributes<DataAttribute>()];
        if (data.Length == 0)
        {
            return 1;
        }

        string[] uncountable =
        [
            .. data.Where(static attribute => attribute is not InlineDataAttribute)
                .Select(static attribute => attribute.GetType().Name)
                .Order(StringComparer.Ordinal),
        ];

        uncountable.ShouldBeEmpty(
            $"{Name(method)} is selected by the real leg and carries "
            + $"[{string.Join(", ", uncountable)}], whose arms cannot be counted without running "
            + "the factory. Give the theory [InlineData] arms, or teach "
            + $"{nameof(RealLegRosterTests)}.{nameof(Cases)} to count this one — guessing would "
            + "put a wrong number in CONFORMANCE.md §5 and call it asserted.");

        return data.Length;
    }

    /// <summary>The stub-only tests and the reason each claims, ordered by name.</summary>
    /// <returns>Class-qualified method name and reason.</returns>
    private static (string Test, string Reason)[] StubOnlyTests() =>
        [.. TestMethods()
            .Select(static method => (Method: method, Reason: StubOnlyReason(method)))
            .Where(static pair => pair.Reason is not null)
            .Select(static pair => (Name(pair.Method), pair.Reason!))
            .OrderBy(static entry => entry.Item1, StringComparer.Ordinal)];

    /// <summary>The distinct <c>Row</c> trait values the assembly's tests actually carry.</summary>
    /// <returns>The values, ordered.</returns>
    private static string[] TraitsInUse() =>
        [.. TestMethods()
            .SelectMany(RowTraits)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>
    /// The row-id half of <see cref="KnownRowTraits"/> — the entries that name a CONFORMANCE.md §2
    /// row rather than something the suite asserts on its own account.
    /// </summary>
    /// <returns>The ids, ordered.</returns>
    private static string[] KnownRowIds() =>
        [.. KnownRowTraits.Where(ConformanceDocument.IsRowId).Order(StringComparer.Ordinal)];

    /// <summary>The reason a method claims, or <see langword="null"/> if it is not stub-only.</summary>
    private static string? StubOnlyReason(MethodInfo method) =>
        method.GetCustomAttribute<StubOnlyFactAttribute>()?.Reason
        ?? method.GetCustomAttribute<StubOnlyTheoryAttribute>()?.Reason;

    /// <summary>
    /// The <c>Row</c> trait values in force for a test — its own and its class's.
    /// </summary>
    /// <remarks>
    /// Read from <see cref="CustomAttributeData"/> rather than from a <c>TraitAttribute</c>
    /// instance: xUnit's attribute discards its constructor arguments (the values reach the runner
    /// through a discoverer), so there is no <c>Name</c> or <c>Value</c> property to read.
    /// </remarks>
    /// <param name="method">The test method.</param>
    /// <returns>The values, in declaration order.</returns>
    private static string[] RowTraits(MethodInfo method) =>
        [.. method.GetCustomAttributesData()
            .Concat(method.DeclaringType!.GetCustomAttributesData())
            .Where(static data => data.AttributeType == typeof(TraitAttribute))
            .Where(static data =>
                data.ConstructorArguments.Count == 2
                && string.Equals(data.ConstructorArguments[0].Value as string, "Row", StringComparison.Ordinal))
            .Select(static data => (string)data.ConstructorArguments[1].Value!)];

    /// <summary>
    /// Every test method in the assembly. <c>[Theory]</c> derives from <c>[Fact]</c>, so one lookup
    /// finds both.
    /// </summary>
    /// <returns>The methods.</returns>
    private static IEnumerable<MethodInfo> TestMethods() =>
        typeof(RealLegRosterTests).Assembly
            .GetTypes()
            .SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(static method => method.GetCustomAttribute<FactAttribute>() is not null);

    private static string Name(MethodInfo method) =>
        $"{method.DeclaringType!.Name}.{method.Name}";
}
