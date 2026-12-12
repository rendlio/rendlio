using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The evidence trail behind FS-01's OPEN-4 and OPEN-10 measurements.
/// <para>
/// This record resolved nothing into normative text when it was registered: it measured, found
/// four things FS-02 §16 says to be wrong and one thing FS-01 §4.4's comment says to be wrong, and
/// moved none of them, because correcting any of them is engine-coupled and the registering task
/// shipped no engine code. That made the trail <b>more</b> fragile than the two before it, not
/// less — a document that records "Excel does X, and we still do Y" is one careless edit away
/// from claiming either half alone. The 1904 half has since been moved (RE-778, FS-02 §10.1 rule
/// 7), so what the trail now has to hold is a document recording "Excel does X" beside two modules
/// that split X between them: FS-02 renders it and FS-01 states why its own gate did not move.
/// §16's four have since moved too (RE-777): it pins 41–44 and 37–40/47 from the oracle, aliases
/// 32–35 onto the time id, and reports the thirteen machine-composed pins as W2112.
/// </para>
/// <para>
/// The record itself is <b>not</b> edited by a correction that consumes it. It states what was
/// measured at one build on one box; the FS states what Rendlio does. Where a test below reads
/// both, it reads the record for the measurement and the FS or the fixture for the decision, and
/// the two are allowed to differ — that difference is what the OPEN rows carry.
/// </para>
/// <para>Five kinds of drift would each leave the FS citing evidence about something else:</para>
/// <list type="bullet">
/// <item>a probe input regenerated, so the recorded SHA-256s describe other bytes;</item>
/// <item>the recorded build edited in one document and not the others, so two readings taken at
/// one build read as taken at two;</item>
/// <item>the reserved-id renumbering — the sharpest single finding — restated differently in the
/// record than in the FS rows that cite it;</item>
/// <item>one module's half of the 1904 delta removed, silently turning a statement both modules
/// were required to carry into a statement one of them makes — which after the move means either
/// FS-02's rule 7 or FS-01's reason for standing still, since a gate left in place with no reason
/// beside it reads as one nobody revisited;</item>
/// <item>the regional sweep's watch list quietly gaining or losing an id, which moves the line
/// between what this run measured and what an FS row may claim it did.</item>
/// </list>
/// <para>
/// Same model as <see cref="Fs01ProbeEvidenceTests"/> and <see cref="Fs04Open9ProbeEvidenceTests"/>.
/// The renderings themselves are not re-asserted here: they belong to the fixtures that own them,
/// and this class is about whether the documents still describe the same measurement.
/// </para>
/// </summary>
public sealed class Fs01Open4And10ProbeEvidenceTests
{
    // Unpublished maintainer records: this repository does not carry them, so a test that
    // reads one is skipped with this reason rather than left to fail on a missing file.
    private const string Unpublished =
        "Reads an unpublished maintainer record that this repository does not carry.";

    private const string ProbeRecord = "unpublished oracle-probe record FS-01-open-4-10";

    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";

    private const string Fs02 = "docs/FS/FS-02-number-formats.md";

    private const string Driver = "tools/oracle-probe/fs01-open-4-10.ps1";

    private const string ProbeReadme = "tools/oracle-probe/README.md";

    /// <summary>
    /// The fixture whose cells the id sweep ran on. It is the one document in the trail that states
    /// both an oracle rendering and a pinned one in the same sentence, and it owns the golden the
    /// pinned half has to equal.
    /// </summary>
    private const string FixtureReadme = "spec/fixtures/NUM/builtins/README.md";

    /// <summary>The Excel build every reading in the probe record is stated against.</summary>
    private const string ObservedBuild = "16.0.20326.20100";

    /// <summary>
    /// Any SHA-256-shaped literal, wherever a document in the trail writes one. Lower-case only,
    /// which is the form <see cref="Sha256"/> produces and every document currently states.
    /// </summary>
    private static readonly Regex Sha256Literal = new(
        @"\b[0-9a-f]{64}\b",
        RegexOptions.None);

    /// <summary>The probe record's §2 input rows: repo-relative path, then the hash it was read at.</summary>
    private static readonly Regex HashRow = new(
        @"^\|[^|]*\|\s*`(?<path>spec/fixtures/[^`]+\.xlsx)`\s*\|\s*`(?<sha>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    /// <summary>The driver's <c>ValidateSet</c>, which is the only place its verbs are declared.</summary>
    private static readonly Regex ValidateSet = new(
        @"\[ValidateSet\((?<verbs>[^)]*)\)\]",
        RegexOptions.None);

    /// <summary>Any run of whitespace, for <see cref="Prose"/>.</summary>
    private static readonly Regex WhitespaceRun = new(@"\s+", RegexOptions.None);

    /// <summary>
    /// The reserved-id renumbering §4 of the record read out of Excel's own saved file: each group
    /// of reserved ids, and the built-in id Excel rewrote it to. The id is spelled with whatever
    /// emphasis the three documents give it — bolded for 0 and 14, plain for 21 — because the
    /// assertion runs over raw markdown and a bare digit would match far too much.
    /// </summary>
    private static readonly (string Group, string Id)[] Renumbering =
    [
        ("23–26", "**0**"),
        ("27–31/36/50", "**14**"),
        ("32–35", "21"),
    ];

    /// <summary>
    /// A row of the record's §6 lever sweep: the watched id, the code it carried in pass 1, and —
    /// after the pass-2 cell, which is not read here — whether the lever moved it.
    /// </summary>
    private static readonly Regex SweepRow = new(
        @"^\|\s*(?<id>[0-9]+)\s*\|\s*`(?<pass1>[^`]*)`\s*\|[^|]*\|(?<moved>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>
    /// §3.1's row for ids 32–35: the effective code Excel reported for them, and what it rendered.
    /// </summary>
    private static readonly Regex ReservedTimeRow = new(
        @"^\|\s*\*\*32–35\*\*\s*\|[^|]*\|\s*\*\*`(?<observed>[^`]*)`\*\*\s*\|",
        RegexOptions.Multiline);

    /// <summary>
    /// The same §3.1 row read to its last column — what those ids actually <i>printed</i>, as
    /// against <see cref="ReservedTimeRow"/>'s code. The fixture README quotes this string, so the
    /// two documents have to agree on it.
    /// </summary>
    private static readonly Regex ReservedRenderedRow = new(
        @"^\|\s*\*\*32–35\*\*\s*\|[^|]*\|[^|]*\|[^|]*\|\s*`(?<value>[^`]*)`\s*\|",
        RegexOptions.Multiline);

    /// <summary>The fixture README's claim about what Excel printed for the reserved time ids.</summary>
    private static readonly Regex OracleRendering = new(
        @"where Excel prints the time `(?<value>[^`]*)`",
        RegexOptions.None);

    /// <summary>…and its claim about what §16's pinned code renders instead.</summary>
    private static readonly Regex PinnedRendering = new(
        @"`(?<value>[^`]*)` is what §16's \*pinned\* `h:mm:ss` for id 21 renders",
        RegexOptions.None);

    /// <summary>
    /// …and the date this fixture asserted for those four ids <b>before</b> RE-777, which is the
    /// other half of the contrast and is now the golden of the cells around them rather than of
    /// theirs.
    /// </summary>
    private static readonly Regex FallbackRendering = new(
        @"asserted the date `(?<value>[^`]*)` for them",
        RegexOptions.None);

    /// <summary>
    /// The ids the record's §6 lever sweep watches — its own prose's "every one of the 24 watched
    /// ids", made checkable. 32–35 are absent on purpose; the test that reads this says why.
    /// </summary>
    private static readonly int[] WatchedIds =
    [
        5, 6, 7, 8,
        14, 15, 16, 17, 18, 19, 20, 21, 22,
        37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47,
    ];

    /// <summary>
    /// The two committed workbooks the probe ran on, as the record's §2 names them.
    /// </summary>
    private static readonly string[] Inputs =
    [
        "spec/fixtures/NUM/builtins/input.xlsx",
        "spec/fixtures/NUM/date1904/input.xlsx",
    ];

    [Fact(Skip = Unpublished)]
    public void The_probe_records_hashes_are_the_committed_inputs_hashes()
    {
        // The one thing that makes a re-run meaningful. Both inputs are shared fixtures with their
        // own generator, so either can be regenerated by a change that has nothing to do with this
        // record — and nothing else would notice, because each fixture's own regeneration test
        // would still pass against the new bytes.
        Dictionary<string, string> recorded = RecordedHashes();

        recorded.Keys.Order(StringComparer.Ordinal).ShouldBe(Inputs.Order(StringComparer.Ordinal));
        foreach ((string relative, string expected) in recorded)
        {
            Sha256(RepoFile(relative)).ShouldBe(expected, relative);
        }
    }

    [Fact(Skip = Unpublished)]
    public void No_document_in_the_trail_carries_a_stale_hash()
    {
        // Every SHA-256-shaped literal anywhere in the trail has to be one of the two inputs', so a
        // hash copied into a second document — or left behind after a regeneration — is caught by
        // the same rule rather than needing a new one.
        string[] committed = [.. Inputs.Select(static input => Sha256(RepoFile(input)))];
        int seen = 0;

        foreach (string document in (string[])[ProbeRecord, Fs01, Fs02, Driver, ProbeReadme])
        {
            foreach (Match literal in Sha256Literal.Matches(Doc(document)))
            {
                committed.ShouldContain(
                    literal.Value,
                    $"{document} states a hash that is neither probe input's");
                seen++;
            }
        }

        // Non-vacuity: the loop passes trivially if the documents stopped stating a hash at all,
        // which is the evidence trail coming apart rather than staying intact.
        seen.ShouldBe(2);
    }

    [Fact(Skip = Unpublished)]
    public void Every_document_that_cites_the_probe_states_the_build_it_was_read_at()
    {
        // These were taken with no pinned rig in the tree, and the rig registered on 2026-11-27
        // (RE-1143), re-baselined 2026-12-03 (RE-1341), pins 16.0.20326.20144-CC — a different
        // build from the one below, as its predecessor pin was — so the
        // build is still the ONLY thing identifying what produced these numbers. A citation
        // without it is a claim about Excel in general, which is exactly what the record declines
        // to make. This bites in practice: the FS-01 OPEN-1/6/7/9 record states 16.0.20228.20190
        // on this same machine, and Current Channel moved the box to a different build without
        // anyone choosing that.
        foreach (string document in (string[])[Fs01, Fs02])
        {
            string text = Prose(document);
            text.ShouldContain(ProbeRecord, Case.Sensitive, $"{document} no longer cites the record");
            text.ShouldContain(ObservedBuild, Case.Sensitive, $"{document} cites the record without a build");
        }

        // The record states it once for itself, in §1, where the deviation is declared. It is not
        // asked to cite its own path.
        Prose(ProbeRecord).ShouldContain(ObservedBuild, Case.Sensitive);
    }

    [Fact(Skip = Unpublished)]
    public void The_reserved_id_renumbering_is_stated_the_same_way_wherever_it_appears()
    {
        // The sharpest finding in the record, and the one most likely to be paraphrased into
        // something weaker: Excel's own writer renumbers the reserved ids onto three built-in ones,
        // and 32-35 land on a TIME id where FS-02 §16 still says the whole 27-36 block is dates.
        // Stated in three documents; all three have to say the same three groups.
        //
        // Asserted as a PAIRING, not as five substrings. Five independent ShouldContains would hold
        // every token this claim is made of and still pass with the groups permuted — swap which
        // group lands on id 0 and which on id 14 and the document says the opposite thing out of
        // exactly the same words. What has to survive an edit is group -> id, so that is what each
        // regex spells.
        foreach (string document in (string[])[ProbeRecord, Fs01, Fs02])
        {
            string text = Prose(document);

            foreach ((string group, string id) in Renumbering)
            {
                // The two connectors the three documents use — FS-01's OPEN-4 row writes "→" and
                // FS-02, FS-01's OPEN-37 and the record write "onto". Both are the same claim, and
                // pinning one spelling would make a reflow into a failure.
                var pairing = new Regex(
                    $@"{Regex.Escape(group)}\s*(?:→|onto)\s*id {Regex.Escape(id)}");

                pairing.IsMatch(text).ShouldBeTrue(
                    $"{document} no longer pairs {group} with id {id.Replace("*", "", StringComparison.Ordinal)}. "
                        + "Either the group moved to another id, or the sentence was reworded past "
                        + "the point where it still says which id this group lands on.");
            }
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_regional_sweep_never_watched_32_to_35_and_the_record_still_says_so()
    {
        // Where this run's evidence stops — a line an FS row has already been widened past once.
        // §6's lever is the only thing separating "§16 pins one machine's answer" from "§16
        // disagrees with Excel outright", and it swept 24 ids, of which 32-35 are none. What
        // settles 32-35 is §4 instead: Excel's own writer renumbering them onto id 21. That fixes
        // their KIND — a time, not a date — and settles nothing about the string, because the
        // string they produced is id 21's machine-composed pass-1 value and id 21 is one of the
        // ids the lever DOES move. FS-02 OPEN-25 (c) turns on exactly that, and an implementer who
        // reads it as settled pins four more of the silent strings its own (a) exists to remove.
        //
        // Three separate ways to lose the reading, so three assertions: the sweep grows a row for
        // 32-35 that no pass produced; id 21 stops being recorded as moving; or §8's statement of
        // the gap goes while the sweep still lacks them.
        Dictionary<int, string> pass1 = [];
        Dictionary<int, string> moved = [];
        foreach (Match row in SweepRow.Matches(Section("## 6. OPEN-4 (d)", "### 6.1 ")))
        {
            int id = int.Parse(row.Groups["id"].Value, CultureInfo.InvariantCulture);
            pass1.Add(id, row.Groups["pass1"].Value);
            moved.Add(id, row.Groups["moved"].Value);
        }

        // Joined rather than compared as sets, so a failure prints both watch lists side by side
        // and the reader can see which id appeared or vanished without opening the record.
        Ids(pass1.Keys.Order()).ShouldBe(
            Ids(WatchedIds),
            "§6's lever sweep no longer watches the 24 ids its own prose counts. If 32–35 were "
                + "added to it, the run behind this record did not produce those rows — §8 and "
                + "FS-02 OPEN-25 both state the gap, and both would now be wrong.");

        // The coincidence the finding turns on, read off the two tables rather than restated as a
        // literal: what §3.1 observed for 32-35 IS id 21's pass-1 code, and id 21 moves.
        Match reserved = ReservedTimeRow.Match(Section("### 3.1 ", "### 3.2 "));
        reserved.Success.ShouldBeTrue("§3.1 no longer carries a row for ids 32–35");
        reserved.Groups["observed"].Value.ShouldBe(
            pass1[21],
            "§3.1's effective code for 32–35 is no longer id 21's §6 pass-1 value. The two being "
                + "the same string is what makes 32–35's only measured code an alias of a "
                + "machine-composed one rather than a code of their own, which is the whole "
                + "reason OPEN-25 (c) may not pin it.");
        moved[21].ShouldContain(
            "yes",
            Case.Sensitive,
            "§6 no longer records id 21 as moving under the lever — the other half of the same "
                + "claim. An id that does not move could be pinned, and 32–35 pinned with it.");

        // …and the gap is stated where a re-run would go looking for it.
        Prose(ProbeRecord).ShouldContain(
            "32–35 are not among them",
            Case.Sensitive,
            "§8 no longer records that the regional sweep never covered ids 32–35");
    }

    [Fact(Skip = Unpublished)]
    public void The_fixture_readme_quotes_each_rendering_from_the_source_it_claims()
    {
        // One sentence in the fixture README states an oracle rendering and a pinned one, and the
        // whole finding lives in the difference between them: `08:42:27` is what id 21's
        // MACHINE-COMPOSED code printed on the probe box, which is what the record measured for
        // 32-35; `8:42:27` is what §16's PINNED `h:mm:ss` renders, and is this fixture's own golden
        // for A22. Drop the leading zero and the sentence says the oracle agreed with the pinned
        // string — the opposite of the finding, and the erasure of the only visible evidence in
        // this file that 32-35's code is machine-composed.
        //
        // That is not hypothetical: it is exactly what this README said until the missing zero was
        // caught by eye, and the whole solution — 29 assemblies — passes with the zero removed
        // again. Nothing else in the tree reads this paragraph.
        //
        // A ShouldContain cannot hold it. Since the correction the README states `08:42:27` TWICE,
        // so losing it from the first quotation leaves the second satisfying any substring check.
        // What has to survive is each quotation still matching the source it claims to come from,
        // so each is read from that source rather than restated here: the oracle string from the
        // record's §3.1 row, the pinned string and the fallback date from this README's own golden
        // table.
        string readme = Prose(FixtureReadme);

        Match rendered = ReservedRenderedRow.Match(Section("### 3.1 ", "### 3.2 "));
        rendered.Success.ShouldBeTrue($"{ProbeRecord} §3.1 no longer carries a rendering for ids 32–35");

        Quoted(readme, OracleRendering, "what Excel printed").ShouldBe(
            rendered.Groups["value"].Value,
            "the README quotes a different string for what Excel printed than the record measured "
                + "for ids 32–35. The leading zero is the evidence, not a typo: `8:42:27` is §16's "
                + "pinned code rendering, `08:42:27` is the machine-composed one the probe box "
                + "produced, and OPEN-25 (c) turns on their being different.");

        // The pinned string is now the golden of TWO cell ranges — id 21's own cell and the four
        // reserved ids that alias it — and both are read. That pairing is the whole of RE-777's
        // correction expressed as fixture data: before it, A33–A36's golden was the date below.
        Quoted(readme, PinnedRendering, "what §16's pinned code renders").ShouldBe(
            Golden(readme, "`A22`"),
            "the README's pinned-code rendering is no longer its own golden for A22 — which is what "
                + "makes that string the pinned one rather than a second measured one.");

        Quoted(readme, PinnedRendering, "what §16's pinned code renders").ShouldBe(
            Golden(readme, "`A33`–`A36`"),
            "ids 32–35 no longer render id 21's pinned code. §16.2 aliases them onto id 21, so "
                + "their golden and A22's are the same string by construction — if they have "
                + "diverged, either the alias was respelled as a code of its own or the four were "
                + "moved back onto the reserved DATE block, which is the error RE-34 measured.");

        Quoted(readme, FallbackRendering, "the date this fixture asserted before the correction")
            .ShouldBe(
                Golden(readme, "`A28`–`A32`"),
                "the README's pre-correction date is no longer its own golden for A28–A32, so the "
                    + "date-versus-time contrast is drawn against a string this fixture does not "
                    + "emit. Those five cells are 32–35's block neighbours and still render it, "
                    + "which is what makes the contrast readable at all.");

        // Non-vacuity, and the reason the paragraph exists: the two time strings are not the same
        // string. An edit that reconciles them leaves every assertion above still parsing a
        // sentence that has stopped saying anything.
        Quoted(readme, OracleRendering, "what Excel printed").ShouldNotBe(
            Quoted(readme, PinnedRendering, "what §16's pinned code renders"),
            "the README's oracle rendering and its pinned rendering are now the same string, which "
                + "is the contrast this paragraph is made of collapsing.");
    }

    [Fact]
    public void Both_modules_state_the_1904_delta_and_the_move_it_implied_has_been_made()
    {
        // OPEN-10's task required a contradiction of FS-01 §4.4's boundary to be stated for BOTH
        // modules rather than silently moved. It was stated, and RE-778 then moved it. This test
        // is still the only thing holding the two halves together; what changed is which half each
        // module carries, and the pair is asserted rather than each half alone because the move is
        // only coherent as a pair.
        string fs01 = Prose(Fs01);
        string fs02 = Prose(Fs02);

        // Half one, unchanged: each module states the measurement, in the form the other can be
        // checked against — the printed string Excel actually produced.
        fs01.ShouldContain("-1/2/1904", Case.Sensitive, "FS-01 no longer states the measured 1904 rendering");
        fs02.ShouldContain("-1/2/1904", Case.Sensitive, "FS-02 no longer states the measured 1904 rendering");

        // Half two: FS-02 moved. Rule 6's hash-fill clause for the 1904 negative is gone, and rule
        // 7 words the rendering in its place — both asserted, because deleting the clause without
        // adding the rule leaves the case unworded, which is what §10.1 rule 6 existed to prevent.
        fs02.ShouldNotContain(
            "a negative serial under **1904** in a date section — render as hash fill, **W2111**",
            Case.Sensitive,
            "FS-02 §10.1 rule 6 still lists the 1904 negative as a hash fill, which RE-34 measured "
                + "and Excel contradicts");
        fs02.ShouldContain(
            "**1904 only: a negative serial renders behind a leading `-`, in a date section as in "
                + "an elapsed one.**",
            Case.Sensitive,
            "FS-02 §10.1 rule 7 no longer words the signed rendering");

        // Half three, and the half a well-meant edit would break in the other direction: FS-01's
        // gate did NOT move, and that is now an answer rather than a deferral. Rule 7 reaches §4.4
        // through |S|, so what a negative serial *means* on a calendar is untouched — and the CF
        // module consumes the same function, so narrowing the gate would have changed `timePeriod`
        // matching on no evidence at all. Both the gate and the reason are pinned: the gate alone
        // would keep passing against a §4.4 that had quietly gone back to citing hash fill.
        fs01.ShouldContain("if S < 0: return InvalidDate", Case.Sensitive, "FS-01 §4.4's gate moved");
        fs01.ShouldContain(
            "This function is unmoved because rule 7 asks it about `|S|`",
            Case.Sensitive,
            "FS-01 §4.4 no longer says why its gate stayed once the measurement moved FS-02");
        fs01.ShouldContain(
            "timePeriod",
            Case.Sensitive,
            "FS-01 §4.4 no longer names the CF consumer whose check settled the gate");
    }

    [Fact(Skip = Unpublished)]
    public void The_driver_declares_exactly_the_verbs_the_record_and_the_readme_name()
    {
        // The record and the README each list the verbs in prose; the script declares them in one
        // ValidateSet. A verb renamed in the script leaves both documents telling a reader to run
        // something that no longer parses, and `tools/oracle-probe` is outside `rendlio.sln` so no
        // build covers it.
        Match declared = ValidateSet.Match(Doc(Driver));
        declared.Success.ShouldBeTrue($"{Driver} declares no ValidateSet");

        string[] verbs =
        [
            .. declared.Groups["verbs"].Value
                .Split(',')
                .Select(static verb => verb.Trim().Trim('\''))
                .Where(static verb => verb.Length > 0 && verb != "all"),
        ];

        verbs.Order(StringComparer.Ordinal)
            .ShouldBe(["builtins", "codes", "regional", "resave", "serials"]);

        string record = Prose(ProbeRecord);
        string readme = Prose(ProbeReadme);
        foreach (string verb in verbs)
        {
            // Backticked on both sides. A bare `verb` is near-vacuous for "codes", which both
            // documents contain as an ordinary English word for unrelated reasons — so the plain
            // form would keep passing after that verb had been renamed out of the script.
            record.ShouldContain($"`{verb}`", Case.Sensitive, $"the record does not name the {verb} verb");
            readme.ShouldContain($"`{verb}`", Case.Sensitive, $"the README does not name the {verb} verb");
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_record_declares_the_rig_deviation_that_makes_every_reading_provisional()
    {
        // The FS-13 §2 deviation is not a footnote here — it is the reason each resolution is
        // phrased as observed-at-a-build. Two facts carry it, and a re-run on the registered rig
        // is what removes them: no rig was registered when these were read, and the box has no
        // ja-JP pack — still true after the 2026-11-27 commissioning, and `docs/ops/oracle-rig.md`
        // §1 now records it — which is what splits the CJK half out instead of resolving it.
        string record = Prose(ProbeRecord);

        record.ShouldContain("not commissioned", Case.Sensitive);
        record.ShouldContain("ja-JP", Case.Sensitive);

        // The split has to exist on the FS side, or the unmeasured half has no home and OPEN-4
        // reads as a complete answer.
        Doc(Fs01).ShouldContain("| OPEN-37 |", Case.Sensitive, "FS-01 has no row carrying the unmeasured CJK half");
    }

    // ---- helpers ----

    /// <summary>
    /// A document with every whitespace run collapsed to one space, which is what the prose
    /// assertions above read. Markdown re-wraps, so a sentence two documents state identically can
    /// still be broken across a line at a different word in each — and a raw <c>Contains</c> would
    /// then fail for a reflow rather than for a changed claim. The one assertion that wants a real
    /// line, the <c>| OPEN-37 |</c> row, uses <see cref="Doc"/> directly.
    /// </summary>
    private static string Prose(string relative) =>
        WhitespaceRun.Replace(Doc(relative), " ");

    /// <summary>
    /// One backticked value the fixture README quotes, by the claim it attaches it to. The claim is
    /// matched rather than the value, so a reworded sentence fails here — loudly, naming which
    /// claim went missing — instead of silently taking a different string from further along.
    /// </summary>
    private static string Quoted(string readme, Regex claim, string what)
    {
        Match match = claim.Match(readme);
        match.Success.ShouldBeTrue(
            $"{FixtureReadme} no longer states {what} in a form this test can read. The claim was "
                + "reworded; re-point the regex at it rather than deleting the assertion.");

        return match.Groups["value"].Value;
    }

    /// <summary>
    /// The rendering the fixture README's own cell table gives for a cell or cell range — the
    /// golden this fixture asserts, which is what makes a string quoted in its prose "pinned"
    /// rather than measured.
    /// </summary>
    private static string Golden(string readme, string cells)
    {
        var row = new Regex(
            @"\| " + Regex.Escape(cells) + @" \|[^|]*\|[^|]*\|[^|]*\| `(?<value>[^`]*)` \|");

        Match match = row.Match(readme);
        match.Success.ShouldBeTrue($"{FixtureReadme} has no golden row for {cells}");

        return match.Groups["value"].Value;
    }

    /// <summary>A list of built-in ids as one comparable, readable string.</summary>
    private static string Ids(IEnumerable<int> ids) =>
        string.Join(", ", ids.Select(static id => id.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// One span of the record, from one heading to the next named one. Both ends are given rather
    /// than derived, and that is load-bearing: §3.1's table and §6's have the same row shape and
    /// answer different questions — §3.1 reports what an id resolved to, §6 whether a setting moved
    /// it — so a regex run over the whole document would read one as the other and never say so.
    /// </summary>
    private static string Section(string from, string to)
    {
        string record = Doc(ProbeRecord);
        int start = record.IndexOf(from, StringComparison.Ordinal);
        start.ShouldNotBe(-1, $"{ProbeRecord} no longer carries the heading '{from}'");

        int end = record.IndexOf(to, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, $"{ProbeRecord} no longer carries '{to}' after '{from}'");

        return record[start..end];
    }

    private static Dictionary<string, string> RecordedHashes()
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match row in HashRow.Matches(Doc(ProbeRecord)))
        {
            hashes.Add(row.Groups["path"].Value, row.Groups["sha"].Value);
        }

        return hashes;
    }

    private static string RepoFile(string relative) =>
        Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static string Doc(string relative) => File.ReadAllText(RepoFile(relative));

    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
