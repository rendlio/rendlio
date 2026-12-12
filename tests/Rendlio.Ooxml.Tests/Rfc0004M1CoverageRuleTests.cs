using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Holds RFC-0004 and FS-13 §1.7 to <c>spec/features.yaml</c>. The RFC states FS-13 §1.7's M1
/// coverage rule is unsatisfiable (FS-13 <c>OPEN-18</c>) and asks a steward to rule on it; the
/// argument rests on two hand-transcribed lists — Appendix A's 41 feature IDs, and the subset of
/// those that have no fixture either — copied into two documents and joined to the registry by
/// nothing.
/// </summary>
/// <remarks>
/// <para>That unfixtured count is the number the ruling actually turns on, because it prices the
/// RFC's recommended shape (point the 41 at §1.1's fixture tier), and it has already been wrong
/// once: <c>OPEN-18</c> was filed claiming "39 of the 41 already have one", and §2.4 corrects it to
/// what the registry holds. A transcription that was wrong when filed and is re-derived from a
/// registry that moves every time a fixture lands is exactly the thing that should not be guarded
/// by proof-reading. This comment states no live count of its own for that reason: the three it
/// used to carry went stale the moment RE-674's fixture landed, which is the drift below.</para>
/// <para><strong>This suite does not freeze the number — it makes drift loud.</strong> Every count
/// is derived from <c>spec/features.yaml</c> at run time, so landing a fixture for one of the 41
/// reds these tests and names the id; the fix is to update both documents' lists, not the test.
/// That is the coupling the RFC asks for in its own words: §2.4 tells the steward to take a fresh
/// measurement "rather than the number printed here", which is only safe advice if a stale printed
/// number cannot survive in the tree. RE-676 is the precedent — it landed
/// <c>spec/fixtures/PDF/clip-nesting</c> and moved the count from 12 to 11 while the document was
/// in review, and nothing but proof-reading noticed.</para>
/// <para>It lives in this project for the reason <see cref="Fs13OracleRigContractTests"/> records
/// for the same choice: <see cref="RepoPaths"/> and the FS-parsing precedent are already here, and
/// <c>tests/Rendlio.Harness</c> — the topical home — runs only on a corpus checkout, so a pin
/// placed there would not run in the pre-merge suite that has to catch this.</para>
/// <para>What it deliberately does not assert: whether the M1 rule <em>should</em> be narrowed.
/// That is the steward's call under <c>docs/DEVELOPMENT.md</c> §7 and the RFC applies nothing.
/// These tests hold the evidence honest; they do not take a side on the ruling.</para>
/// </remarks>
public sealed partial class Rfc0004M1CoverageRuleTests
{
    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";
    private const string Rfc0004 = "docs/rfc/0004-fs13-m1-coverage-rule.md";
    private const string FeaturesYaml = "spec/features.yaml";
    private const string Workflows = ".github/workflows";

    private const string AppendixA = "## Appendix A";

    /// <summary>
    /// The sections that quote §2.4's count by number alone, each read by
    /// <see cref="Section(string, string)"/>: the heading text as far as is needed to find it once.
    /// </summary>
    private const string Section24 = "### 2.4";
    private const string Section31 = "### 3.1";
    private const string Section32 = "### 3.2";
    private const string Section34 = "### 3.4";
    private const string Section5 = "## 5.";
    private const string Section6 = "## 6.";
    private const string Fs13Section17 = "### 1.7";
    private const string Fs13OpenDecisions = "## Open decisions";

    /// <summary>The class prefix of Appendix A's two PDF and PNG rows, which §2.4 sizes together.</summary>
    private const string OutputSide = "Output-side";

    /// <summary>
    /// The milestone the whole of <c>OPEN-18</c> is about. <c>M1S</c> is a different population and
    /// must never be read as this one, which is why the registry regex closes on a word boundary.
    /// </summary>
    private const string M1 = "M1";

    /// <summary>
    /// U+00B7 MIDDLE DOT — Appendix A's marker for "§2.4 also finds this ID with no fixture at all".
    /// Written as a code point so that no editor or tool can silently normalise it into something
    /// that still renders the same and no longer matches.
    /// </summary>
    private const char NoFixtureMark = (char)0xB7;

    /// <summary>U+2014 EM DASH — closes FS-13 §1.7's inline list before its trailing prose.</summary>
    private const char EmDash = (char)0x2014;

    /// <summary>The phrase FS-13 §1.7 introduces its copy of the unfixtured IDs with.</summary>
    /// <remarks>
    /// The verb is deliberately not in it. The sentence reads "2 of the 41 have no fixture to be
    /// pointed at" while the count is above one and "1 of the 41 has" once it reaches one, and this
    /// suite has no business reddening on grammar — the list that follows the colon is what it reads.
    /// </remarks>
    private const string Fs13NoFixtureLead = "no fixture to be pointed at:";

    /// <summary>The harness verb FS-13 §1.7 names as the enforcement of its own rule.</summary>
    private const string CoverageVerb = "coverage";

    /// <summary>
    /// The prefix Appendix A's Class column gives its output-side rows — the PDF and PNG areas,
    /// which §2.2 holds as one class and the table splits in two. Matched by prefix so that adding
    /// a third output-side area enters the derivation instead of being silently left out of it.
    /// </summary>
    private const string OutputSideClass = "Output-side";

    /// <summary>
    /// The English cardinal §2.4 and §5 write the move count as, indexed by the number of moves
    /// §2.4's ladder records. The count only rises — a fixture that has landed for one of the 41
    /// does not un-land — so the table starts where the two sentences are already written and
    /// grows upward; a value below three needs them reworded, not a longer table.
    /// </summary>
    private static readonly string[] MoveWords =
        ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven"];

    [Fact]
    public void Every_id_Appendix_A_lists_is_an_M1_entry_in_the_feature_registry()
    {
        var registry = Registry().ToDictionary(static entry => entry.Id, StringComparer.Ordinal);

        foreach (string id in AppendixRows().SelectMany(static row => row.Ids))
        {
            registry.TryGetValue(id, out RegistryEntry? entry).ShouldBeTrue(
                $"{Rfc0004} Appendix A lists '{id}', which is not an entry in {FeaturesYaml}.");

            entry!.Milestone.ShouldBe(
                M1,
                $"{Rfc0004} Appendix A lists '{id}' among the M1 IDs, but {FeaturesYaml} "
                + $"puts it at milestone {entry.Milestone}. Appendix A is the population "
                + "FS-13 OPEN-18's second shape would be applied to.");
        }
    }

    [Fact]
    public void Appendix_A_marks_exactly_the_listed_ids_the_registry_gives_no_fixture()
    {
        var registry = Registry().ToDictionary(static entry => entry.Id, StringComparer.Ordinal);
        List<AppendixRow> rows = AppendixRows();

        string[] marked = [.. rows.SelectMany(static row => row.MarkedNoFixture).Order(StringComparer.Ordinal)];
        string[] actual =
        [
            .. rows.SelectMany(static row => row.Ids)
                .Where(id => !registry[id].HasFixture)
                .Order(StringComparer.Ordinal),
        ];

        marked.ShouldBe(
            actual,
            $"{Rfc0004} Appendix A's '{NoFixtureMark}' markers no longer match the "
            + $"'fixtures:' field in {FeaturesYaml}. The marked set is what FS-13 OPEN-18 "
            + "prices its recommended shape against, so a fixture landing for one of these "
            + "IDs moves the ruling — update Appendix A, its 'No fixture' column, FS-13 §1.7's "
            + "list and OPEN-18's count, all of which this suite reads.");
    }

    [Fact]
    public void FS_13_section_1_7_lists_the_same_unfixtured_ids_as_Appendix_A()
    {
        string[] fromFs13 = [.. Ids(Fs13UnfixturedList()).Order(StringComparer.Ordinal)];
        string[] fromAppendix =
            [.. AppendixRows().SelectMany(static row => row.MarkedNoFixture).Order(StringComparer.Ordinal)];

        fromFs13.ShouldBe(
            fromAppendix,
            $"{Fs13} §1.7 and {Rfc0004} Appendix A carry two copies of the same list of "
            + "M1 IDs held by no oracle at either tier, and they have diverged.");
    }

    [Fact]
    public void Appendix_A_row_counts_and_totals_match_its_own_table()
    {
        List<AppendixRow> rows = AppendixRows();
        rows.ShouldNotBeEmpty($"{Rfc0004} Appendix A has no table rows to read.");

        foreach (AppendixRow row in rows)
        {
            row.Ids.Count.ShouldBe(
                row.DeclaredIds,
                $"{Rfc0004} Appendix A row '{row.Class}' declares ({row.DeclaredIds}) "
                + $"and writes {row.Ids.Count} IDs.");

            row.MarkedNoFixture.Count.ShouldBe(
                row.DeclaredNoFixture,
                $"{Rfc0004} Appendix A row '{row.Class}' declares {row.DeclaredNoFixture} "
                + $"in its 'No fixture' column and marks {row.MarkedNoFixture.Count}.");
        }

        int ids = rows.Sum(static row => row.Ids.Count);
        int unfixtured = rows.Sum(static row => row.MarkedNoFixture.Count);

        // The closing sentence under the table, which is the only place the two totals are
        // written together and the sentence every other document quotes.
        Section(Doc(Rfc0004), AppendixA).ShouldContain(
            $"{ids.ToString(CultureInfo.InvariantCulture)} IDs, "
            + $"{unfixtured.ToString(CultureInfo.InvariantCulture)} of them with no fixture",
            Case.Sensitive,
            $"{Rfc0004} Appendix A's closing totals disagree with its own table, which holds "
            + $"{ids} IDs and marks {unfixtured} of them.");
    }

    [Fact(Skip = "RFC-0004 is the record of a run measured while the licensing ids existed; its counts are not re-derivable from the reduced registry.")]
    public void OPEN_18_states_how_many_of_the_41_the_fixture_tier_already_holds()
    {
        List<AppendixRow> rows = AppendixRows();
        int held = rows.Sum(static row => row.Ids.Count) - rows.Sum(static row => row.MarkedNoFixture.Count);

        Match stated = OpenRowFixtureCount().Match(Doc(Fs13));
        stated.Success.ShouldBeTrue(
            $"{Fs13} OPEN-18 no longer states how many of the 41 have a fixture. That count "
            + "is what prices the row's second shape and it was wrong when the row was filed.");

        int.Parse(stated.Groups["n"].Value, CultureInfo.InvariantCulture).ShouldBe(
            held,
            $"{Fs13} OPEN-18 says {stated.Groups["n"].Value} of the 41 have a fixture; "
            + $"{FeaturesYaml} and {Rfc0004} Appendix A agree on {held}.");
    }

    /// <summary>
    /// Every prose copy of the two counts, held to the registry. The tests above read three
    /// surfaces — Appendix A's table, FS-13 §1.7's ID list and <c>OPEN-18</c>'s sentence — and when
    /// RE-674's fixture moved the count all three were corrected while the prose copies of the same
    /// two numbers kept the previous value, leaving §2.4 titled "33 of the 41 have a fixture" above
    /// a body reading "9 have none". 33 + 9 is 42, and there are 41. This summary states no count of
    /// those copies: the sites are the argument list below, which is the only place that can be
    /// checked against the documents, and a cardinal here would be one more thing to keep true.
    /// </summary>
    /// <remarks>
    /// Why every match rather than the first: a <c>ShouldContain</c> for the correct sentence
    /// passes while a stale second copy of it survives three sections away, which is how these
    /// sites drifted under a suite that was already green. Each pattern is therefore required to
    /// match — a reworded sentence fails here instead of silently leaving its count unguarded —
    /// and every match it finds has to agree.
    /// </remarks>
    [Fact]
    public void Every_prose_copy_of_the_two_counts_states_what_the_registry_states()
    {
        List<AppendixRow> rows = AppendixRows();
        int unfixtured = rows.Sum(static row => row.MarkedNoFixture.Count);
        int held = rows.Sum(static row => row.Ids.Count) - unfixtured;

        string rfc = Doc(Rfc0004);
        string fs13 = Doc(Fs13);
        string none = unfixtured.ToString(CultureInfo.InvariantCulture);
        string some = held.ToString(CultureInfo.InvariantCulture);

        // The unfixtured count. NoFixtureOfThe41() is run over both documents on purpose: §1.7 and
        // §2.4 write the same sentence, and only §1.7's ID list was ever joined to the registry.
        EveryCopyReads(NoFixtureOfThe41(), rfc, none, $"{Rfc0004} '<n> of the 41 have no fixture'");
        EveryCopyReads(NoFixtureOfThe41(), fs13, none, $"{Fs13} §1.7 '<n> of the 41 have no fixture'");
        EveryCopyReads(LadderNow(), rfc, none, $"{Rfc0004} §2.4's ladder, 'and <n> now'");
        EveryCopyReads(EmptyDestination(), rfc, none, $"{Rfc0004} §3.2, 'for <n> ids the destination'");
        EveryCopyReads(StayVisible(), rfc, none, $"{Rfc0004} §3.4 rider 2, '§2.4's <n> stay visible'");
        EveryCopyReads(AskThree(), rfc, none, $"{Rfc0004} §5 ask 3, 'The <n> IDs of §2.4'");
        EveryCopyReads(DeferringFixtures(), rfc, none, $"{Rfc0004} §3.2's cost, 'deferring <n> fixtures'");

        // §2.4's own four further copies and §3.1's. Section_2_4_states_no_whole_registry_REG002_total
        // rejects a stale value in the first of these, because its whitelist is derived and a stale
        // number stops being on it — but only that one sits inside the paragraph that test slices,
        // and a failure there names "an unexpected total" rather than the sentence to fix.
        EveryCopyReads(RowsInsideThe41(), rfc, none, $"{Rfc0004} §2.4, 'These are the <n> rows that fall inside the 41'");
        EveryCopyReads(ShapeOfThe(), rfc, none, $"{Rfc0004} §2.4, 'Note the shape of the <n>'");
        EveryCopyReads(RowsAbovePrinted(), rfc, none, $"{Rfc0004} §2.4, 'the <n> rows above are printed'");
        EveryCopyReads(CoveredByNothing(), rfc, none, $"{Rfc0004} §3.1's Against bullet, '<n> of them are in fact covered by nothing'");

        // The one sentence both documents write in the same words, so one pattern over both. FS-13
        // §1.7 carries two copies of the count on a single line: this one and the '<n> of the 41
        // have no fixture' lead above it, which is why that lead is not the whole of §1.7's cover.
        EveryCopyReads(HeldByNoOracle(), rfc, none, $"{Rfc0004} §2.4, 'those <n> M1 ids are held by no oracle'");
        EveryCopyReads(HeldByNoOracle(), fs13, none, $"{Fs13} §1.7, 'those <n> M1 ids are held by no oracle'");

        // The held count: the other side of the same 41, and the number OPEN-18 was filed stating
        // wrongly. OPEN_18_states_how_many_of_the_41_the_fixture_tier_already_holds reads FS-13's
        // copy; these two are the RFC's.
        EveryCopyReads(HaveAFixture(), rfc, some, $"{Rfc0004} §2.4's heading, '<n> of the 41 have a fixture'");
        EveryCopyReads(CorrectedCount(), rfc, some, $"{Rfc0004} §6, '§2.4's corrected count of <n>'");
    }

    /// <summary>
    /// The one sentence both documents use to characterise the unfixtured set — "<c>5</c> of them
    /// are from the <c>14</c>-strong output-side class" — held to Appendix A's table.
    /// </summary>
    /// <remarks>
    /// <para>This is a third and a fourth derived number, not a restatement of the two above, and
    /// it drifts on a strictly narrower event: the pair moves only when the fixture that lands is
    /// for an output-side ID, so a change can correct the unfixtured count everywhere and leave
    /// this sentence stale in both documents with every other test in this file green.</para>
    /// <para>Both halves come off the same table the rest of the suite reads. Appendix A's class
    /// column names an area and is prefixed by class, so the output-side rows are its PDF and PNG
    /// rows — the share is their marker count and the population is their ID count. Neither is a
    /// literal here, for the same reason none of the others is.</para>
    /// </remarks>
    [Fact]
    public void Both_documents_state_the_output_side_share_Appendix_A_marks()
    {
        List<AppendixRow> outputSide =
        [
            .. AppendixRows()
                .Where(static row => row.Class.StartsWith(OutputSideClass, StringComparison.Ordinal)),
        ];

        outputSide.ShouldNotBeEmpty(
            $"{Rfc0004} Appendix A has no row whose Class column starts with '{OutputSideClass}', "
            + "so the share both documents quote cannot be derived. The class column is the basis "
            + "a corpusSelectable diff is reviewed against — re-anchor this on the new wording.");

        string share = outputSide.Sum(static row => row.MarkedNoFixture.Count)
            .ToString(CultureInfo.InvariantCulture);
        string population = outputSide.Sum(static row => row.Ids.Count)
            .ToString(CultureInfo.InvariantCulture);

        string rfc = Doc(Rfc0004);
        string fs13 = Doc(Fs13);

        EveryCopyReads(OutputSideShare(), rfc, share, $"{Rfc0004} §2.4, '<n> of them are from the 14-strong'");
        EveryCopyReads(OutputSideShare(), fs13, share, $"{Fs13} §1.7, '<n> of them from the 14-strong'");
        EveryCopyReads(OutputSidePopulation(), rfc, population, $"{Rfc0004} §2.4, 'the <n>-strong output-side class'");
        EveryCopyReads(OutputSidePopulation(), fs13, population, $"{Fs13} §1.7, 'the <n>-strong output-side class'");
    }

    /// <summary>
    /// §2.4's ladder of the count's past values, and the two sentences that summarise how many
    /// times it has moved. The summaries are a second copy of a number the ladder already states,
    /// and on RE-674's move the ladder was corrected in one place and neither summary was.
    /// </summary>
    [Fact]
    public void The_ladder_of_past_counts_ends_at_the_current_one_and_the_prose_agrees_on_the_moves()
    {
        List<AppendixRow> rows = AppendixRows();
        int unfixtured = rows.Sum(static row => row.MarkedNoFixture.Count);
        string rfc = Doc(Rfc0004);

        Match ladder = CountLadder().Match(rfc);
        ladder.Success.ShouldBeTrue(
            $"{Rfc0004} §2.4 no longer opens the count's history with 'It read '.");

        // The ladder names the changes that moved the count by tracker key, and those digits are
        // not values of it. Strip them before reading the values off.
        int[] values =
        [
            .. StandaloneNumber()
                .Matches(TrackerKey().Replace(ladder.Groups["ladder"].Value, string.Empty))
                .Select(static m => int.Parse(m.Value, CultureInfo.InvariantCulture)),
        ];

        values.Length.ShouldBeGreaterThan(
            1,
            $"{Rfc0004} §2.4's ladder states fewer than two values, so it records no move at "
            + $"all: '{ladder.Groups["ladder"].Value}'");

        values[^1].ShouldBe(
            unfixtured,
            $"{Rfc0004} §2.4's ladder ends at {values[^1]} and {FeaturesYaml} says {unfixtured}. "
            + "The last value is the count today — append the move that changed it rather than "
            + "editing the value in place, which is what the ladder is for.");

        for (int step = 1; step < values.Length; step++)
        {
            values[step].ShouldBeLessThan(
                values[step - 1],
                $"{Rfc0004} §2.4's ladder does not fall at every step: "
                + $"[{string.Join(", ", values)}]. Oldest value first, and every step is at least "
                + "one ID leaving the list.");
        }

        int moves = values.Length - 1;
        moves.ShouldBeLessThan(
            MoveWords.Length,
            $"{Rfc0004} §2.4's ladder records {moves} moves and {nameof(MoveWords)} spells out "
            + $"{MoveWords.Length - 1}. Extend the table.");

        EveryCopyReads(MovedSoFar(), rfc, MoveWords[moves], $"{Rfc0004} §2.4, 'it has now moved <n> times'");
        EveryCopyReads(MovesUnchanged(), rfc, MoveWords[moves], $"{Rfc0004} §2.4, 'changed on any of the <n>'");
        EveryCopyReads(MovedAlready(), rfc, MoveWords[moves], $"{Rfc0004} §5, 'it has already moved <n> times'");
    }

    /// <summary>
    /// §2.4's REG002 paragraph states no whole-registry total, and may not regain one.
    /// </summary>
    /// <remarks>
    /// <para>The two counts the tests above hold are scoped to Appendix A's 41, so only a fixture
    /// for one of <em>those</em> ids moves them. The REG002 run is not: it covers every
    /// engine-scoped id the gate requires a fixture from, so <em>any</em> front landing
    /// <em>any</em> fixture moves its row count. The paragraph used to print that total, and it was
    /// wrong twice — 61 while the document said 61, then 59 after RE-865 fixtured 14 M1S chart ids
    /// and the true figure became 45.</para>
    /// <para><strong>The fix was to delete the number, not to correct it.</strong> Pinning it here
    /// would red this suite every time an unrelated front landed a fixture — a gate that fires on
    /// other people's correct work — and correcting it without a pin just re-arms the trap. So the
    /// assertion is the absence: inside that paragraph the only standalone numbers allowed are the
    /// two this suite already derives from Appendix A, its unfixtured count and its population.
    /// Both bounds come from the table rather than from a literal, so neither can drift into
    /// whitelisting a total.</para>
    /// </remarks>
    [Fact(Skip = "RFC-0004 is the record of a run measured while the licensing ids existed; its counts are not re-derivable from the reduced registry.")]
    public void Section_2_4_states_no_whole_registry_REG002_total()
    {
        List<AppendixRow> rows = AppendixRows();
        string unfixtured = rows.Sum(static row => row.MarkedNoFixture.Count)
            .ToString(CultureInfo.InvariantCulture);
        string population = rows.Sum(static row => row.Ids.Count)
            .ToString(CultureInfo.InvariantCulture);

        string paragraph = Reg002Paragraph(Doc(Rfc0004));

        List<string> totals = [.. StandaloneNumber()
            .Matches(paragraph)
            .Select(static match => match.Value)
            .Where(value => !string.Equals(value, unfixtured, StringComparison.Ordinal)
                && !string.Equals(value, population, StringComparison.Ordinal))];

        totals.ShouldBeEmpty(
            $"{Rfc0004} §2.4's REG002 paragraph carries the number(s) {string.Join(", ", totals)}, "
            + $"where only '{unfixtured}' (the unfixtured count) and '{population}' (Appendix A's "
            + "population) belong. A whole-registry REG002 total does not survive here: it moves "
            + "whenever any front lands any fixture for any id, which is why the paragraph says to "
            + "re-measure with 'gen-features validate --gate G1' instead of quoting a figure. If "
            + "the paragraph genuinely needs a new derived number, derive it here too.");
    }

    /// <summary>
    /// FS-13 §1.7's second finding, as this section's recommendation once it is carried out
    /// (RE-650): the verb is a step in the nightly corpus workflow, after <c>validate</c>, and in no
    /// other workflow.
    /// </summary>
    /// <remarks>
    /// <para>Until RE-650 this row asserted the opposite — that no workflow invoked the verb at all —
    /// as a tripwire that would red the day the schedule landed and point at the two paragraphs that
    /// then stopped being true. It has fired and both were amended, so what it holds now is the shape
    /// §4 recommended rather than the absence it recorded.</para>
    /// <para><strong>Three claims, and the third is the one worth having.</strong> A second scheduled
    /// workflow would have to duplicate the OIDC login and the two-container fetch to obtain the same
    /// corpus, and would inherit the same preconditions — so "nowhere else" is §4's recommendation
    /// and not a stylistic preference.</para>
    /// </remarks>
    [Fact]
    public void The_coverage_verb_is_a_step_of_the_nightly_workflow_and_of_no_other()
    {
        string[] files = [.. Directory.EnumerateFiles(
            Path.Combine(RepoPaths.Root, Workflows.Replace('/', Path.DirectorySeparatorChar)),
            "*.yml")];
        files.ShouldNotBeEmpty($"No workflows found under {Workflows}/ to scan.");

        string nightlyPath = files.Single(static path =>
            Path.GetFileName(path).Equals("corpus-nightly.yml", StringComparison.Ordinal));
        string nightly = File.ReadAllText(nightlyPath);

        // Positive control, kept from the tripwire this row replaces: a detector that had stopped
        // matching anything would satisfy the "nowhere else" half by finding nothing anywhere.
        foreach (string control in new[] { "validate", "run" })
        {
            Invocations(nightly, control).ShouldNotBeEmpty(
                $"The verb detector no longer finds '{control}' in corpus-nightly.yml, so its "
                + $"verdict on '{CoverageVerb}' is worth nothing. Fix the detector, not the count.");
        }

        Invocations(nightly, CoverageVerb).ShouldNotBeEmpty(
            $"corpus-nightly.yml no longer invokes 'harness {CoverageVerb}'. {Fs13} §1.7 and "
            + $"{Rfc0004} §4 both state that it does, and §1.7 names that check as the enforcement "
            + "of its own rule.");

        // After `validate`, which is where §4's recommendation puts it: the coverage matrix is
        // computed from the sidecars, so a tree whose metadata does not describe it produces a gap
        // report attributed to ids nobody can trust.
        nightly.IndexOf("validate", StringComparison.Ordinal).ShouldBeLessThan(
            nightly.IndexOf(CoverageVerb, StringComparison.Ordinal),
            $"{Rfc0004} §4 puts the coverage step after `validate`.");

        foreach (string path in files.Where(path => !string.Equals(path, nightlyPath, StringComparison.Ordinal)))
        {
            Invocations(File.ReadAllText(path), CoverageVerb).ShouldBeEmpty(
                $"{Path.GetFileName(path)} invokes 'harness {CoverageVerb}'. {Rfc0004} §4 puts that "
                + "step in corpus-nightly.yml and nowhere else: a second scheduled workflow would "
                + "duplicate the OIDC login and the two-container fetch to obtain the same corpus.");
        }
    }

    /// <summary>
    /// Neither document still records the absence the row above used to assert.
    /// </summary>
    /// <remarks>
    /// The half a wiring change gets wrong: the step lands, the tripwire is inverted, and two
    /// paragraphs go on saying no workflow runs the verb. Both sentences are load-bearing — §1.7's is
    /// the reason its own rule has never been enforced, and §4's is the whole of Ask B — so a stale
    /// one is not a stale aside.
    /// </remarks>
    [Fact]
    public void Neither_document_still_says_no_workflow_runs_the_verb()
    {
        Doc(Fs13).ShouldNotContain(
            "No workflow runs it",
            customMessage: $"{Fs13} §1.7 still records that no workflow runs `harness "
                + $"{CoverageVerb}`; corpus-nightly.yml does.");

        Doc(Rfc0004).ShouldNotContain(
            "**No workflow in the tree invokes the verb.**",
            customMessage: $"{Rfc0004} §4 still records Ask B's finding as live; the step exists.");
    }

    /// <summary>
    /// Self-check for the registry reader: every entry line must be understood, because each of
    /// the tests above answers "no disagreement" for an ID the reader silently dropped.
    /// </summary>
    [Fact]
    public void The_registry_reader_understands_every_entry_line()
    {
        int lines = Doc(FeaturesYaml)
            .Split('\n')
            .Count(static line => EntryLine().IsMatch(line));

        Registry().Count.ShouldBe(lines, $"The reader dropped entry lines of {FeaturesYaml}.");
        Registry().ShouldAllBe(static entry => entry.Milestone.Length > 0);
    }

    /// <summary>
    /// Self-check for the marker: <see cref="BacktickedId"/> carries U+00B7 as a literal, and a
    /// literal that had been normalised into a look-alike would match nothing — which
    /// <see cref="Appendix_A_marks_exactly_the_listed_ids_the_registry_gives_no_fixture"/> would
    /// report as "the table marks no IDs" rather than as a broken pattern. The sample is built
    /// from a registry ID at run time so that this file holds no feature ID of its own.
    /// </summary>
    [Fact]
    public void The_no_fixture_marker_this_suite_matches_is_the_one_the_table_uses()
    {
        Section(Doc(Rfc0004), AppendixA).ShouldContain(
            NoFixtureMark.ToString(),
            Case.Sensitive,
            $"{Rfc0004} Appendix A no longer marks its unfixtured IDs with U+00B7.");

        string sample = $"`{Registry()[0].Id}`";

        MarkedIds($"{sample} {NoFixtureMark}").ShouldHaveSingleItem();
        MarkedIds(sample).ShouldBeEmpty();
        Ids(sample).ShouldHaveSingleItem();
    }

    /// <summary>
    /// The count §2.4 measures is quoted by number alone at sites the two lists this suite reads do
    /// not reach: the options in §3, the asks in §5, the filing note in §6, the sentences around
    /// FS-13 §1.7's own list and <c>OPEN-18</c>'s closing clause. RE-677 re-measured Appendix A and
    /// both lists after two fixtures landed and left six of those sites reading the count before,
    /// and nothing here noticed — a stale cardinal one sentence further from the table than the
    /// list it paraphrases. Each row is one sentence, anchored to its section and matched exactly
    /// once, so a sentence reworded out of its pattern reds by name rather than passing by absence.
    /// <para>
    /// <b>Several patterns carry an alternation, and it is grammar rather than slack.</b> The count
    /// reached one when RE-644 landed <c>spec/fixtures/LAY/spill</c>, and "the 2 rows above are
    /// printed" had to become "the 1 row above is printed" — a sentence reworded out of its pattern
    /// reds by name, so the pattern moved with it. Each alternation admits the singular and the plural
    /// of one sentence and nothing else, so a sentence that says something different still reds.
    /// </para>
    /// </summary>
    [Theory]
    [InlineData(Rfc0004, Section24, @"\*\*(?<n>\d+) of the 41 (?:have|has) no fixture at all\.\*\*")]
    [InlineData(Rfc0004, Section24, @"(?:These are the (?<n>\d+) rows that fall|This is the (?<n>\d+) row that falls) inside the 41")]
    [InlineData(Rfc0004, Section24, @"landed, and (?<n>\d+) now\.")]
    [InlineData(Rfc0004, Section24, @"Note the shape of the (?<n>\d+):")]
    [InlineData(Rfc0004, Section24, @"so the (?<n>\d+) rows? above (?:are|is) printed")]
    [InlineData(Rfc0004, Section24, @"(?:those (?<n>\d+) M1 ids are|that (?<n>\d+) M1 id is) held by no oracle")]
    [InlineData(Rfc0004, Section31, @"(?<n>\d+) of them (?:are|is) in fact covered by nothing already")]
    [InlineData(Rfc0004, Section32, @"for (?<n>\d+) ids? the destination is currently empty")]
    [InlineData(Rfc0004, Section32, @"deferring (?<n>\d+) fixtures?")]
    [InlineData(Rfc0004, Section34, @"§2\.4's (?<n>\d+) stays? visible")]
    [InlineData(Rfc0004, Section5, @"The (?<n>\d+) IDs? of §2\.4")]
    [InlineData(Rfc0004, Section6, @"that (?<n>\d+) of the 41 (?:have|has) no fixture \(§2\.4")]
    [InlineData(Fs13, Fs13Section17, @"(?<n>\d+) of the 41 (?:have|has) no fixture to be pointed at")]
    [InlineData(Fs13, Fs13Section17, @"(?:those (?<n>\d+) M1 ids are|that (?<n>\d+) M1 id is) held by no oracle")]
    [InlineData(Fs13, Fs13OpenDecisions, @"the remaining (?<n>\d+) (?:are|is) listed in §1\.7")]
    public void Every_sentence_quoting_the_no_fixture_count_reads_what_Appendix_A_marks(
        string doc, string heading, string sentence)
    {
        int marked = AppendixRows().Sum(static row => row.MarkedNoFixture.Count);

        Cardinal(doc, heading, sentence).ShouldBe(
            marked,
            $"{doc} '{heading}' quotes §2.4's no-fixture count and {Rfc0004} Appendix A marks "
            + $"{marked} IDs. Re-measure with `gen-features validate --gate G1` and move every "
            + "sentence this theory names in the same change as the two lists.");
    }

    [Theory]
    [InlineData(Rfc0004, Section24, @"\*\*(?<n>\d+)\*\* of the 41 have a fixture")]
    [InlineData(Rfc0004, Section6, @"§2\.4's corrected count of (?<n>\d+)")]
    public void Every_sentence_quoting_the_fixtured_count_reads_the_41_less_what_Appendix_A_marks(
        string doc, string heading, string sentence)
    {
        List<AppendixRow> rows = AppendixRows();
        int held = rows.Sum(static row => row.Ids.Count) - rows.Sum(static row => row.MarkedNoFixture.Count);

        Cardinal(doc, heading, sentence).ShouldBe(
            held,
            $"{doc} '{heading}' quotes how many of the 41 have a fixture, and {Rfc0004} Appendix A "
            + $"holds {held} unmarked IDs.");
    }

    /// <summary>
    /// The "shape of the 8" both documents draw: how many of the unfixtured IDs sit in Appendix A's
    /// output-side rows, out of how many IDs those rows hold. Both numbers are read from the table.
    /// </summary>
    [Theory]
    [InlineData(Rfc0004, Section24, @"\*\*(?<n>\d+) of them are from the (?<of>\d+)-strong output-side class\*\*")]
    [InlineData(Fs13, Fs13Section17, @"(?<n>\d+) of them from the (?<of>\d+)-strong output-side class")]
    public void Every_sentence_quoting_the_output_side_share_reads_Appendix_A_s_output_side_rows(
        string doc, string heading, string sentence)
    {
        List<AppendixRow> outputSide =
            [.. AppendixRows().Where(static row => row.Class.StartsWith(OutputSide, StringComparison.Ordinal))];
        outputSide.ShouldNotBeEmpty(
            $"{Rfc0004} Appendix A has no row whose class starts with '{OutputSide}', so the "
            + "output-side share has nothing to be measured against. Fix the detector, not the prose.");

        Match found = Sentence(doc, heading, sentence);

        int.Parse(found.Groups["n"].Value, CultureInfo.InvariantCulture).ShouldBe(
            outputSide.Sum(static row => row.MarkedNoFixture.Count),
            $"{doc} '{heading}' says how many of the unfixtured IDs are output-side; {Rfc0004} "
            + "Appendix A's output-side rows mark a different number.");

        int.Parse(found.Groups["of"].Value, CultureInfo.InvariantCulture).ShouldBe(
            outputSide.Sum(static row => row.Ids.Count),
            $"{doc} '{heading}' sizes the output-side class; {Rfc0004} Appendix A's output-side "
            + "rows hold a different number of IDs.");
    }

    /// <summary>
    /// §2.4 carries a third copy of the list — the REG002 rows it quotes from the tool's output —
    /// and the two list tests above hold only the other two copies together.
    /// </summary>
    [Fact]
    public void Section_2_4_quotes_a_REG002_row_for_exactly_the_ids_Appendix_A_marks()
    {
        string[] quoted =
        [
            .. Reg002Row().Matches(Section(Doc(Rfc0004), Section24))
                .Select(static m => m.Groups["id"].Value)
                .Order(StringComparer.Ordinal),
        ];
        string[] marked =
            [.. AppendixRows().SelectMany(static row => row.MarkedNoFixture).Order(StringComparer.Ordinal)];

        quoted.ShouldBe(
            marked,
            $"{Rfc0004} §2.4's quoted REG002 rows and Appendix A's '{NoFixtureMark}' markers are "
            + "two copies of the same list, and they have diverged.");
    }

    /// <summary>
    /// §5's third ask tells the steward how often the count has moved by quoting §2.4, and it went
    /// on reading "twice" after §2.4 had recorded four moves. The two are words, so they are held
    /// equal rather than counted.
    /// </summary>
    [Fact]
    public void Section_5_quotes_the_number_of_moves_section_2_4_records()
    {
        string recorded = Sentence(Rfc0004, Section24, @"has now moved (?<w>twice|[a-z]+ times)").Groups["w"].Value;
        string quoted = Sentence(Rfc0004, Section5, @"has already moved (?<w>twice|[a-z]+ times)").Groups["w"].Value;

        quoted.ShouldBe(
            recorded,
            $"{Rfc0004} §5 says the no-fixture count has moved {quoted}; §2.4 records that it "
            + $"moved {recorded}.");
    }

    private sealed record RegistryEntry(string Id, string Milestone, bool HasFixture);

    private sealed record AppendixRow(
        string Class,
        int DeclaredIds,
        int DeclaredNoFixture,
        IReadOnlyList<string> Ids,
        IReadOnlyList<string> MarkedNoFixture);

    private static List<RegistryEntry> Registry()
    {
        List<RegistryEntry> entries = [];

        foreach (string line in Doc(FeaturesYaml).Split('\n'))
        {
            Match entry = EntryLine().Match(line);
            if (!entry.Success)
            {
                continue;
            }

            // Drop the quoted title first: it is the one free-text field on the line, and a title
            // that happened to contain "milestone:" would otherwise be read as the key.
            string keys = QuotedTitle().Replace(line, string.Empty);

            Match milestone = MilestoneKey().Match(keys);
            milestone.Success.ShouldBeTrue($"{FeaturesYaml} entry has no milestone: {line}");

            entries.Add(new RegistryEntry(
                entry.Groups["id"].Value,
                milestone.Groups["m"].Value,
                FixturesKey().IsMatch(keys)));
        }

        return entries;
    }

    private static List<AppendixRow> AppendixRows()
    {
        List<AppendixRow> rows = [];

        foreach (string line in Section(Doc(Rfc0004), AppendixA).Split('\n'))
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith('|'))
            {
                continue;
            }

            string[] cells = trimmed.Split('|');
            if (cells.Length < 4 || !cells[2].Contains('`', StringComparison.Ordinal))
            {
                continue;   // the header row and the --- separator
            }

            Match declared = DeclaredCount().Match(cells[1]);
            declared.Success.ShouldBeTrue(
                $"{Rfc0004} Appendix A row '{cells[1].Trim()}' does not declare an ID count.");

            rows.Add(new AppendixRow(
                cells[1].Trim(),
                int.Parse(declared.Groups["n"].Value, CultureInfo.InvariantCulture),
                int.Parse(cells[3].Trim(), CultureInfo.InvariantCulture),
                [.. Ids(cells[2])],
                [.. MarkedIds(cells[2])]));
        }

        return rows;
    }

    /// <summary>FS-13 §1.7's inline copy of the unfixtured IDs, cut before its trailing prose.</summary>
    private static string Fs13UnfixturedList()
    {
        string fs13 = Doc(Fs13);

        int lead = fs13.IndexOf(Fs13NoFixtureLead, StringComparison.Ordinal);
        lead.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Fs13} §1.7 no longer introduces its unfixtured-ID list with "
            + $"'{Fs13NoFixtureLead}'.");

        int from = lead + Fs13NoFixtureLead.Length;
        int end = fs13.IndexOf(EmDash, from);
        end.ShouldBeGreaterThan(from, $"{Fs13} §1.7's unfixtured-ID list is not closed.");

        return fs13[from..end];
    }

    private static IEnumerable<string> Ids(string text) =>
        BacktickedId().Matches(text).Select(static m => m.Groups["id"].Value);

    private static IEnumerable<string> MarkedIds(string text) =>
        BacktickedId().Matches(text)
            .Where(static m => m.Groups["mark"].Success)
            .Select(static m => m.Groups["id"].Value);

    /// <summary>
    /// Every line of <paramref name="yaml"/> that invokes <paramref name="verb"/> as a command
    /// word — the shape corpus-nightly.yml writes its own verbs in, either alone on a continued
    /// line or straight after the <c>--</c> that ends dotnet's own arguments. Comments are skipped:
    /// several workflows discuss "coverage" in prose, and none of that is an invocation.
    /// </summary>
    private static List<string> Invocations(string yaml, string verb)
    {
        List<string> found = [];

        foreach (string line in yaml.Split('\n'))
        {
            string trimmed = line.Trim().TrimEnd('\r').TrimEnd('\\').TrimEnd();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            if (trimmed.Equals(verb, StringComparison.Ordinal)
                || trimmed.StartsWith(verb + " ", StringComparison.Ordinal)
                || trimmed.Contains("-- " + verb, StringComparison.Ordinal))
            {
                found.Add(trimmed);
            }
        }

        return found;
    }

    /// <summary>
    /// Asserts that <paramref name="pattern"/> matches <paramref name="text"/> at least once and
    /// that every match's <c>n</c> group reads <paramref name="expected"/>. Matching nothing is a
    /// failure and not a pass: the sentence the pattern anchors on has been reworded, and the
    /// number it carried is loose in the tree again.
    /// </summary>
    private static void EveryCopyReads(Regex pattern, string text, string expected, string where)
    {
        MatchCollection matches = pattern.Matches(text);

        matches.Count.ShouldBeGreaterThan(
            0,
            $"{where} is no longer written the way this suite reads it, so the count it carries "
            + $"is no longer held to {FeaturesYaml}. Re-anchor the pattern on the new wording, in "
            + "the change that rewords the sentence.");

        foreach (Match match in matches)
        {
            match.Groups["n"].Value.ShouldBe(
                expected,
                $"{where} reads '{match.Groups["n"].Value}' where {FeaturesYaml} and {Rfc0004} "
                + $"Appendix A give '{expected}'. This number moves whenever a fixture lands for "
                + "one of the 41, and it is written out in both documents in more places than the "
                + "one this failure names — fix all of them.");
        }
    }

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>
    /// §2.4's prose about the REG002 run: from the "&lt;n&gt; of the 41 have no fixture" lead this
    /// suite already anchors on, up to the fenced block of rows that follows it. The fence is the
    /// close because the rows inside it are tool output quoted verbatim — they carry milestone
    /// names and gate tokens, and one of them would otherwise be read as a total.
    /// </summary>
    private static string Reg002Paragraph(string rfc)
    {
        string section = Section(rfc, Section24);

        Match lead = NoFixtureOfThe41().Match(section);
        lead.Success.ShouldBeTrue(
            $"{Rfc0004} {Section24} no longer carries the '<n> of the 41 have no fixture' lead "
            + "this paragraph is sliced from. Re-anchor it in the change that rewords the sentence.");

        int fence = section.IndexOf("\n```", lead.Index, StringComparison.Ordinal);
        fence.ShouldBeGreaterThan(
            lead.Index,
            $"{Rfc0004} {Section24} no longer closes that lead with a fenced block of REG002 rows, "
            + "so there is no end to the paragraph this test reads.");

        return section[lead.Index..fence];
    }

    /// <summary>One <c>##</c> section, sliced by heading and closed by the next heading of any level.</summary>
    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);

        int end = markdown.IndexOf("\n#", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }

    /// <summary>
    /// The one sentence in <paramref name="heading"/>'s section of <paramref name="doc"/> that
    /// matches <paramref name="pattern"/>. Exactly one, so that a sentence reworded out of its
    /// pattern and a sentence copied twice both name their section instead of passing by absence.
    /// A space in the pattern matches any run of whitespace: the documents are wrapped by hand, and
    /// a line break moving through a sentence must not move this verdict.
    /// </summary>
    private static Match Sentence(string doc, string heading, string pattern)
    {
        MatchCollection found = Regex.Matches(
            Section(Doc(doc), heading),
            pattern.Replace(" ", @"\s+", StringComparison.Ordinal),
            RegexOptions.ExplicitCapture);

        found.Count.ShouldBe(
            1,
            $"{doc} '{heading}' was expected to carry exactly one sentence matching /{pattern}/ "
            + $"and carries {found.Count}. If the sentence was reworded, move the pattern with it.");

        return found[0];
    }

    /// <summary>The number the <c>n</c> group of <see cref="Sentence"/>'s match reads.</summary>
    private static int Cardinal(string doc, string heading, string pattern) =>
        int.Parse(Sentence(doc, heading, pattern).Groups["n"].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\s*- \{ id: (?<id>F-[A-Za-z0-9-]+),", RegexOptions.ExplicitCapture)]
    private static partial Regex EntryLine();

    [GeneratedRegex(@"title: ""(?:[^""\\]|\\.)*""", RegexOptions.ExplicitCapture)]
    private static partial Regex QuotedTitle();

    [GeneratedRegex(@"milestone:\s*(?<m>[A-Za-z0-9]+)", RegexOptions.ExplicitCapture)]
    private static partial Regex MilestoneKey();

    [GeneratedRegex(@"fixtures:\s*\[", RegexOptions.ExplicitCapture)]
    private static partial Regex FixturesKey();

    /// <summary>
    /// A backticked feature ID, and whether Appendix A's <see cref="NoFixtureMark"/> follows it.
    /// The marker appears here as a literal U+00B7; <see cref="NoFixtureMark"/> is the same
    /// character written as a code point, and
    /// <see cref="The_no_fixture_marker_this_suite_matches_is_the_one_the_table_uses"/> holds the
    /// two together so that a normalised look-alike in either place cannot pass unnoticed.
    /// </summary>
    [GeneratedRegex(@"`(?<id>F-[A-Za-z0-9-]+)`\s*(?<mark>·)?", RegexOptions.ExplicitCapture)]
    private static partial Regex BacktickedId();

    [GeneratedRegex(@"\((?<n>\d+)\)\s*$", RegexOptions.ExplicitCapture)]
    private static partial Regex DeclaredCount();

    [GeneratedRegex(@"(?<n>\d+) of the 41 have one", RegexOptions.ExplicitCapture)]
    private static partial Regex OpenRowFixtureCount();

    /// <summary>One REG002 row as §2.4 quotes it from <c>gen-features validate --gate G1</c>.</summary>
    [GeneratedRegex(@"^REG002: '(?<id>F-[A-Za-z0-9-]+)'", RegexOptions.ExplicitCapture | RegexOptions.Multiline)]
    private static partial Regex Reg002Row();

    // The prose copies of the two counts. One pattern per sentence, anchored on enough of the
    // wording that it cannot drift onto a different number, and every one of them required to
    // match by EveryCopyReads.

    [GeneratedRegex(@"(?<n>\d+) of the 41 (?:have|has) no fixture", RegexOptions.ExplicitCapture)]
    private static partial Regex NoFixtureOfThe41();

    [GeneratedRegex(@"and (?<n>\d+) now", RegexOptions.ExplicitCapture)]
    private static partial Regex LadderNow();

    /// <summary>§3.2's "Against" bullet, which wraps between the number and its noun.</summary>
    [GeneratedRegex(@"for (?<n>\d+)\s+ids? the destination", RegexOptions.ExplicitCapture)]
    private static partial Regex EmptyDestination();

    [GeneratedRegex(@"§2\.4's (?<n>\d+) stays? visible", RegexOptions.ExplicitCapture)]
    private static partial Regex StayVisible();

    [GeneratedRegex(@"The (?<n>\d+) IDs? of §2\.4", RegexOptions.ExplicitCapture)]
    private static partial Regex AskThree();

    [GeneratedRegex(@"deferring (?<n>\d+) fixtures?", RegexOptions.ExplicitCapture)]
    private static partial Regex DeferringFixtures();

    /// <summary>§2.4's own heading, where the number is bold.</summary>
    [GeneratedRegex(@"(?<n>\d+)(?:\*\*)? of the 41 have a fixture", RegexOptions.ExplicitCapture)]
    private static partial Regex HaveAFixture();

    [GeneratedRegex(@"§2\.4's corrected count of (?<n>\d+)", RegexOptions.ExplicitCapture)]
    private static partial Regex CorrectedCount();

    /// <summary>
    /// §2.4's history of the count, from "It read " to the end of that sentence. The values are
    /// read off it rather than transcribed, so the move count cannot disagree with the ladder.
    /// </summary>
    [GeneratedRegex(@"It read (?<ladder>[^.]+)\.", RegexOptions.ExplicitCapture)]
    private static partial Regex CountLadder();

    [GeneratedRegex(@"RE-\d+", RegexOptions.ExplicitCapture)]
    private static partial Regex TrackerKey();

    /// <summary>
    /// A number that is a number, and not the digits inside a commit SHA. The ladder cites
    /// <c>83c880a2d</c>, whose leading "83" a bare <c>\d+</c> would read as a value of the count.
    /// </summary>
    [GeneratedRegex(@"(?<![\w-])\d+(?![\w-])", RegexOptions.ExplicitCapture)]
    private static partial Regex StandaloneNumber();

    [GeneratedRegex(@"it has now moved (?<n>\w+) times", RegexOptions.ExplicitCapture)]
    private static partial Regex MovedSoFar();

    [GeneratedRegex(@"changed on any of the (?<n>\w+)", RegexOptions.ExplicitCapture)]
    private static partial Regex MovesUnchanged();

    [GeneratedRegex(@"it has already moved (?<n>\w+) times", RegexOptions.ExplicitCapture)]
    private static partial Regex MovedAlready();

    // §2.4's remaining copies, §3.1's, and the one FS-13 §1.7 writes in the same words as §2.4.
    // Each was measured to survive a wrong value with the rest of this file green.

    /// <summary>§2.4's lead-in to the fenced REG002 rows, inside the sliced paragraph.</summary>
    [GeneratedRegex(@"(?:These are the (?<n>\d+) rows that fall|This is the (?<n>\d+) row that falls) inside the 41", RegexOptions.ExplicitCapture)]
    private static partial Regex RowsInsideThe41();

    [GeneratedRegex(@"shape of the (?<n>\d+)", RegexOptions.ExplicitCapture)]
    private static partial Regex ShapeOfThe();

    [GeneratedRegex(@"the (?<n>\d+) rows? above (?:are|is) printed", RegexOptions.ExplicitCapture)]
    private static partial Regex RowsAbovePrinted();

    /// <summary>§3.1's "Against" bullet, which wraps between the number and its verb.</summary>
    [GeneratedRegex(@"(?<n>\d+) of them (?:are|is) in fact covered by nothing", RegexOptions.ExplicitCapture)]
    private static partial Regex CoveredByNothing();

    /// <summary>Written identically in both documents, so this runs over each of them.</summary>
    [GeneratedRegex(@"(?:those (?<n>\d+) M1 ids are|that (?<n>\d+) M1 id is) held by no oracle", RegexOptions.ExplicitCapture)]
    private static partial Regex HeldByNoOracle();

    // The output-side share. Two patterns over one sentence because EveryCopyReads holds a single
    // group: the RFC writes "are from", FS-13 writes "from", and the optional verb covers both.

    [GeneratedRegex(@"(?<n>\d+) of them (?:are )?from the \d+-strong output-side class", RegexOptions.ExplicitCapture)]
    private static partial Regex OutputSideShare();

    [GeneratedRegex(@"\d+ of them (?:are )?from the (?<n>\d+)-strong output-side class", RegexOptions.ExplicitCapture)]
    private static partial Regex OutputSidePopulation();
}
