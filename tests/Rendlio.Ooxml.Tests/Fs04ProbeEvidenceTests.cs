using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The evidence trail behind FS-04's open decisions 1, 2, 4, 5, 6, 7 and 8.
/// <para>
/// Those seven amendments are normative FS text whose entire justification is one document —
/// the unpublished oracle-probe record FS-04-open-1-8 — recording what licensed Excel did with
/// ten committed workbooks. The driver survives, so the observations CAN be re-derived; but they
/// can only be re-derived against the bytes they were taken from. This class protects that pairing,
/// on the model <see cref="Fs04Open9ProbeEvidenceTests"/> established for open decision 9.
/// </para>
/// <para>Five kinds of drift would each leave the FS citing evidence about something else:</para>
/// <list type="bullet">
/// <item>an input regenerated or edited, so a recorded SHA-256 describes other bytes;</item>
/// <item>a constant edited in FS-04 without the record, or in the record without FS-04, so the
/// normative value and its evidence diverge silently;</item>
/// <item>an Open-decisions row struck as resolved without its evidence, or left open after being
/// settled;</item>
/// <item>a row that is <b>queued to the FS-13 rig</b> quietly acquiring a dev-box answer — the one
/// failure the RE-34 precedent exists to prevent, and the one nothing else in the tree would
/// notice;</item>
/// <item><b>FS-03 being reworded underneath §5.10's icon-clip exception</b>, which quotes it
/// verbatim to say which of two modules an implementer follows — the only drift here whose cause
/// lies in another module's document, and so the only one no edit to this front would ever
/// reveal.</item>
/// </list>
/// </summary>
public sealed class Fs04ProbeEvidenceTests
{
    // Unpublished maintainer records: this repository does not carry them, so a test that
    // reads one is skipped with this reason rather than left to fail on a missing file.
    private const string Unpublished =
        "Reads an unpublished maintainer record that this repository does not carry.";

    private const string ProbeRecord = "unpublished oracle-probe record FS-04-open-1-8";

    /// <summary>
    /// The record for the three rows that are <b>queued</b> rather than measured — RE-710's, which
    /// records why the run was refused instead of what it read.
    /// </summary>
    /// <remarks>
    /// It is part of this trail for the same reason <see cref="ProbeRecord"/> is: it identifies
    /// committed bytes by SHA-256, so a regenerated input would leave it vouching for a workbook
    /// that no longer exists. It is deliberately NOT the second element of a pair with
    /// <see cref="ProbeRecord"/> anywhere — that one carries readings and this one carries none, and
    /// an assertion that treated them alike would be asking a refusal to state a constant.
    /// </remarks>
    private const string QueuedRecord = "unpublished oracle-probe record FS-04-open-3-11-17";

    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";

    private const string Driver = "tools/oracle-probe/fs04-open-1-8.ps1";

    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";

    /// <summary>
    /// The rig's registration record and runbook — the document whose state is the entire premise of
    /// <see cref="QueuedRecord"/>. Read here, and not only cited, because a refusal is only good
    /// while the thing it refuses on is still true.
    /// </summary>
    private const string Runbook = "docs/ops/oracle-rig.md";

    /// <summary>
    /// <see cref="Runbook"/>'s status line, which <see cref="QueuedRecord"/> §1 quotes as its first
    /// source. One string for both readings, so the quote cannot drift from the original.
    /// </summary>
    private const string NotCommissioned =
        "**Status: not commissioned.** No rig has been registered.";

    /// <summary>
    /// The note <see cref="QueuedRecord"/> carries above its §1 now that FS-13 §2.1's rig exists.
    /// The refusal recorded below it was real and stays on record; what this says is that its
    /// premise is history, so a reader does not mistake a dated refusal for a standing one.
    /// </summary>
    private const string BlockerLifted = "Blocker lifted 2026-11-27 (RE-1143)";

    /// <summary>The value a late-bound PowerShell call passes for a parameter it leaves alone.</summary>
    private const string Missing = "[Type]::Missing";

    /// <summary>
    /// <c>Workbooks.Open</c>'s parameters, in declaration order, as the Excel object model on the
    /// box this probe ran on states them.
    /// </summary>
    /// <remarks>
    /// Read out of Excel itself rather than recalled — <c>IDispatch::GetTypeInfo</c> →
    /// <c>ITypeInfo::GetNames</c> against build 16.0.20326.20100, the build §1 of the record names.
    /// The reading is recorded with RE-620's test results. The tail is the whole point:
    /// <c>Local</c> is 14 and <c>CorruptLoad</c> is 15, so a call that stops at fourteen positional
    /// arguments sets <c>Local</c> with the value it means for <c>CorruptLoad</c> and never reaches
    /// <c>CorruptLoad</c> at all. Both parameters' defaults happen to be what the driver intends, so
    /// no reading moves and nothing else in the tree would ever report it.
    /// </remarks>
    private static readonly string[] WorkbooksOpenParameters =
    [
        "Filename", "UpdateLinks", "ReadOnly", "Format", "Password", "WriteResPassword",
        "IgnoreReadOnlyRecommended", "Origin", "Delimiter", "Editable", "Notify", "Converter",
        "AddToMru", "Local", "CorruptLoad",
    ];

    /// <summary>
    /// <c>Workbook.ExportAsFixedFormat</c>'s parameters, in declaration order, from the same
    /// type-library reading as <see cref="WorkbooksOpenParameters"/>. This is the geometry rows'
    /// read-out path (record §§7–8, FS-04 Opens 6 and 7), so its argument positions carry two
    /// normative constants.
    /// </summary>
    private static readonly string[] ExportAsFixedFormatParameters =
    [
        "Type", "Filename", "Quality", "IncludeDocProperties", "IgnorePrintAreas", "From", "To",
        "OpenAfterPublish", "FixedFormatExtClassPtr", "WorkIdentity",
    ];

    /// <summary>
    /// The FS-03 wording §5.10's closing paragraph rests on: the FS-03 section FS-04 names, the
    /// sentence as FS-03 writes it, and the fragment as FS-04 quotes it.
    /// </summary>
    /// <remarks>
    /// The question these four settled — Open 20, now struck — never asked what Excel does; §8.3 of
    /// the record measured that. It asked which of two FS modules an implementer follows for a glyph
    /// that overhangs its cell, and it was answered by reading FS-03's own scope clauses narrowly:
    /// all of them are about <i>text</i>, so none of them ever reached an icon. That reading is the
    /// whole justification for §5.10's closing paragraph, and it is now normative in FS-03 as well
    /// (pinned separately by
    /// <see cref="FS_03_states_the_icon_clip_exception_where_both_kinds_of_reader_arrive"/>). Reword
    /// any of these four in FS-03 and §5.10's argument silently describes a document that no longer
    /// exists, while every other assertion in this file stays green — FS-03 is another front's file
    /// and nothing on this one would be touched.
    /// <para>
    /// Both spellings are pinned because they legitimately differ: FS-04 quotes two of them
    /// mid-sentence, lower-casing an initial capital and dropping list punctuation and bold. Holding
    /// FS-04 to FS-03's exact bytes would fail on a faithful quotation; holding it to nothing would
    /// let either side drift. So each side is pinned to its own spelling, and a reword of either
    /// fails.
    /// </para>
    /// </remarks>
    private static readonly (string Section, string InFs03, string InFs04)[] Fs03Citations =
    [
        ("12", "CF icons, in row-major cell order; per-cell clip wrappers per §8.10",
            "per-cell clip wrappers per §8.10"),
        ("8.10", "text wider/taller than its allowed rect",
            "text wider/taller than its allowed rect"),
        ("8.8", "Vertically, text is always clipped to the cell rect",
            "vertically, text is always clipped to the cell rect"),
        ("8.8", "Applies only to: FS-02-classified **text**",
            "applies only to FS-02-classified text"),
    ];

    /// <summary>
    /// The sentence each FS-03 section must state for §5.10's "FS-03 now states the same rule" to be
    /// true, and the sentence FS-04 §5.10 must state for an FS-03 reader sent here to find it.
    /// </summary>
    /// <remarks>
    /// <see cref="Fs03Citations"/> pins the four quotations the <i>argument</i> is built from; this
    /// pins the <i>conclusion</i>. They fail apart, which is why both exist: FS-03's scope clauses
    /// could survive verbatim while the exception paragraph that acts on them was reworded away, and
    /// §5.10 would go on claiming a reconciliation that no longer exists in the other module. That is
    /// the shape Open 20 was filed for in the first place — a decision recorded in one module and
    /// invisible in the other — so the guard that closed it has to hold both ends.
    /// </remarks>
    private static readonly (string Document, string Section, string Sentence)[] IconClipException =
    [
        (Fs03, "8.10", "A CF icon is never wrapped and is never clipped to the cell rect"),
        (Fs03, "8.10", "the wrapper is text-only"),
        (Fs03, "12", "a CF icon is listed here for its z-order and is never wrapped"),
        (Fs04, "5.10", "a CF icon is an explicit exception it does not cover"),
    ];

    /// <summary>The Excel build every reading in the probe record is stated against.</summary>
    private const string ObservedBuild = "16.0.20326.20100";

    /// <summary>
    /// The open rows this probe settled, and for each the constants its amendment turns on. Both
    /// sides of a pair are asserted against one literal, in the FS section that states it and in
    /// the record section that measured it, so editing either alone fails.
    /// </summary>
    /// <remarks>
    /// Two rows carry two constants, because the probe settled two things about each. Row 5's
    /// workbook cannot ask the rounding question without stating a rank of zero, so it measured the
    /// <c>k ≤ 0</c> clause whether or not the row asked; row 7's two surviving constants turn out
    /// not to fit inside a short row, which is a rule about clipping and not a detail about either
    /// constant. A row whose second reading went unpinned is a reading with nothing holding it to
    /// its evidence — which is the failure this whole class exists to prevent.
    /// </remarks>
    private static readonly (string Row, string Section, string[] Constants)[] Settled =
    [
        ("1", "3", ["Number < Text < Boolean"]),
        ("2", "4", ["normalises a reversed pair"]),
        ("4", "5", ["parses as a number under the invariant culture"]),
        ("5", "6", ["max(1, floor(n × rank / 100))", "matches every numeric cell in scope"]),
        ("6", "7", ["99.02 %"]),
        ("7", "8", ["min(12 pt, cellHeight − 0.72 pt)", "0.36 pt above the cell's top edge"]),
        ("8", "9", ["the **maximum** colour"]),
    ];

    /// <summary>
    /// A SHA-256-shaped literal, wherever a document in this trail writes one. Lower-case only,
    /// which is the form <see cref="Sha256"/> produces and every document here states.
    /// </summary>
    private static readonly Regex Sha256Literal = new(@"\b[0-9a-f]{64}\b", RegexOptions.None);

    /// <summary>The record's §2 table: one row per input, path then hash.</summary>
    private static readonly Regex HashRow = new(
        @"^\|[^|]*\|\s*`(?<path>spec/fixtures/[^`]+\.xlsx)`\s*\|\s*`(?<sha>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    /// <summary>Citations this trail makes to repo artefacts, excluding gitignored oracle output.</summary>
    private static readonly Regex Citation = new(
        @"spec/fixtures/[A-Za-z0-9._/-]+\.(?:xlsx|md)|tools/oracle-probe/[A-Za-z0-9._-]+\.(?:ps1|md)",
        RegexOptions.None);

    [Fact(Skip = Unpublished)]
    public void The_records_hashes_are_the_committed_inputs_hashes()
    {
        // The one thing that makes a re-run meaningful. If the generator changes and these are not
        // updated in the same commit, six FS-04 sections cite measurements of bytes that no longer
        // exist — and nothing else would notice, because CfProbeFixtureTests' generator check would
        // still pass against the new bytes.
        Dictionary<string, string> recorded = RecordedHashes();

        recorded.Count.ShouldBe(CfProbeFixtures.All.Count);
        foreach ((string relative, string expected) in recorded)
        {
            Sha256(RepoFile(relative)).ShouldBe(expected, relative);
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_record_names_exactly_the_ten_committed_probe_inputs()
    {
        // Guards the other direction: an input added to the family and probed without being
        // recorded, or a recorded path that no longer exists. The three queued inputs are in the
        // table too — their bytes still have to be the bytes the rig will run.
        //
        // It was called `The_record_names_exactly_the_nine_committed_probe_inputs` until RE-1179
        // authored Open 13's, and the assertion below never said nine: a cardinal in a name has no
        // reader that can fail it, which is the same class `The_three_queued_rows_…` carries in its
        // own remark. Named rather than located: a positional locator in a comment decays on the
        // next method inserted between them, which is how the first draft of this line came to say
        // "two methods down" about a method seven below it.
        RecordedHashes().Keys.Order(StringComparer.Ordinal).ShouldBe(
            CfProbeFixtures.All.Select(static fixture => $"spec/fixtures/{fixture}/input.xlsx")
                .Order(StringComparer.Ordinal));
    }

    [Fact(Skip = Unpublished)]
    public void No_document_in_the_trail_carries_a_stale_hash()
    {
        // The record's table is not the only place a hash is written down: each fixture README
        // states its own, in prose, where `HashRow` never sees it. Regenerate an input, update the
        // record, and that README keeps vouching for bytes that no longer exist with every other
        // test here green. So every SHA-256-shaped literal anywhere in the trail is held to a
        // committed input's, and a hash added to any of these documents is caught by the same rule.
        var committed = CfProbeFixtures.All.ToDictionary(
            static fixture => fixture,
            static fixture => Sha256(RepoPaths.FixtureInput(fixture)),
            StringComparer.Ordinal);

        foreach (string fixture in CfProbeFixtures.All)
        {
            string readme = $"spec/fixtures/{fixture}/README.md";
            string[] stated = [.. Sha256Literal.Matches(Doc(readme)).Select(static match => match.Value)];

            // Exactly one, and it is this fixture's. A README quoting a sibling's hash would be a
            // true statement about the tree and a false one about itself.
            stated.ShouldHaveSingleItem(readme).ShouldBe(committed[fixture], readme);
        }

        // And nothing anywhere in either record that is not one of the ten. The queued record is
        // held to the same rule for the same reason: it names the two inputs its own rows have
        // (Open 3's and Open 11's — Open 13 is queued to the same rig but is not one of its rows)
        // and Open 4's by SHA-256 to say which bytes are waiting on the rig, and a regenerated
        // input would leave it describing a workbook that no longer exists — with every other
        // assertion here green, because nothing else reads it.
        foreach (string record in new[] { ProbeRecord, QueuedRecord })
        {
            foreach (Match literal in Sha256Literal.Matches(Doc(record)))
            {
                committed.Values.ShouldContain(literal.Value, $"{record} states an unknown hash");
            }
        }
    }

    [Fact]
    public void FS_04_carries_no_hash_at_all()
    {
        // Deliberate, and the reason every hash above lives in the record and the READMEs instead.
        // FS-04 is normative prose read by implementers; a hash there would have to be updated by
        // anyone regenerating any of eleven CF inputs, and `Fs04Open9ProbeEvidenceTests` already
        // holds every SHA-shaped literal in this file to open decision 9's input. Two probes cannot
        // both satisfy that rule, so this one states none.
        Sha256Literal.Matches(Doc(Fs04)).ShouldBeEmpty();
        Sha256Literal.Matches(Doc("tools/oracle-probe/README.md")).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(SettledRows))]
    public void Every_settled_row_is_struck_through_and_keeps_its_evidence(string row)
    {
        // Struck rather than deleted, on the precedent open decision 9 set: five of the constants
        // these rows moved were shipped wrong before the probe, and a reader of the FS should be
        // able to see that without going through git history.
        string text = Row(row);

        text.ShouldContain("~~", Case.Sensitive);
        text.ShouldContain("**Resolved**", Case.Sensitive);
        text.ShouldContain(ProbeRecord, Case.Sensitive);
        text.ShouldContain(ObservedBuild, Case.Sensitive);

        // Every resolved row states what it does NOT cover. An amendment with no residual is
        // over-claiming on a single unpinned build. Matched without the closing colon: two of the
        // seven qualify the word ("Residual, and a real one", "Residual, carried forward as Open
        // 13") and flattening that to make an assertion simpler would cost the reader the
        // distinction.
        text.ShouldContain("**Residual", Case.Sensitive);
    }

    [Theory(Skip = Unpublished)]
    [MemberData(nameof(SettledRows))]
    public void Every_settled_rows_constant_is_stated_by_both_the_FS_and_the_record(string row)
    {
        // The double entry. Neither document is the source of truth on its own: the FS is what an
        // implementer reads, the record is the only reason it says what it says, and a constant
        // that appears in one and not the other is a value with no evidence or evidence with no
        // value.
        (string _, string section, string[] constants) =
            Array.Find(Settled, entry => entry.Row == row);

        // Scoped to the record section this row's evidence lives in, because the message promises
        // that and a whole-document match does not deliver it: a constant that drifted into a
        // neighbouring section would keep this green under a message naming §{section}.
        string next = (int.Parse(section, CultureInfo.InvariantCulture) + 1)
            .ToString(CultureInfo.InvariantCulture);
        string evidence = Flat(Section(Doc(ProbeRecord), $"## {section}. ", $"## {next}. "));
        string specification = Flat(Doc(Fs04));

        foreach (string constant in constants)
        {
            specification.ShouldContain(
                constant, Case.Sensitive, $"FS-04 must state row {row}'s constant: {constant}");
            evidence.ShouldContain(
                constant,
                Case.Sensitive,
                $"the record's §{section} must state row {row}'s constant: {constant}");
        }
    }

    /// <summary>
    /// The same constant again, in the FS text an implementer follows — not only in the struck row
    /// that reports it was measured.
    /// </summary>
    /// <remarks>
    /// Five of the nine constants are written twice in FS-04: once in the section that states the
    /// rule, and once inside the Open-decisions row recording the amendment. A whole-document match
    /// is satisfied by either copy, so an edit to the normative section alone leaves the rest of
    /// this trail green while FS-04 and the record disagree — the second of the four drifts this
    /// class names, and the one its other assertions turn out not to cover. Measured rather than
    /// supposed: rewriting §5.10's <c>0.36 pt above the cell's top edge</c> to <c>0.99</c> and
    /// leaving Open 20's copy of the phrase alone passes every other test in this file.
    /// </remarks>
    [Theory]
    [MemberData(nameof(SettledRows))]
    public void Every_settled_rows_constant_is_stated_outside_the_open_decisions_table(string row)
    {
        (string _, string _, string[] constants) = Array.Find(Settled, entry => entry.Row == row);

        string normative = NormativeProse(Doc(Fs04));

        foreach (string constant in constants)
        {
            normative.ShouldContain(
                constant,
                Case.Sensitive,
                $"FS-04 must state row {row}'s constant in the section that owns the rule, "
                    + $"not only in its Open-decisions row: {constant}");
        }
    }

    [Theory]
    [MemberData(nameof(Fs03CitationRows))]
    public void Every_FS_03_wording_the_icon_clip_exception_rests_on_is_still_FS_03s_wording(
        string section, string inFs03, string inFs04)
    {
        // Scoped to the cited section, not the whole document, for the reason
        // `Every_settled_rows_constant_is_stated_by_both_the_FS_and_the_record` scopes to the
        // record's §N: "FS-03 §12 lists CF icons in layer 6" is a claim about WHERE, and a sentence
        // that survived a reorganisation into a neighbouring section would keep a whole-document
        // match green while the citation an implementer follows pointed at the wrong place.
        NumberedSection(Doc(Fs03), section).ShouldContain(
            inFs03,
            Case.Sensitive,
            $"FS-04 §5.10 quotes this out of FS-03 §{section}; FS-03 no longer says it there, so "
                + "the reconciliation §5.10 states is now about a document that does not exist. "
                + "Re-read FS-03 and restate both sides — do not edit this table to match.");

        // Asserted on the prose with the Open-decisions table removed, so the struck row 20 — which
        // records the same reconciliation for a reader of the table — cannot satisfy it on §5.10's
        // behalf. A whole-document match would be satisfied by either copy alone, which is the same
        // defect `Every_settled_rows_constant_is_stated_outside_the_open_decisions_table` exists to
        // cover for the constants; measured on this test's first draft, when the row was still open:
        // rewriting only §5.10's copy left all 34 tests in this file green.
        NormativeProse(Doc(Fs04)).ShouldContain(
            inFs04,
            Case.Sensitive,
            $"FS-04 §5.10 must keep quoting FS-03 §{section} in the prose an implementer follows, "
                + $"not only in the struck row that records the decision: {inFs04}");
    }

    /// <summary>
    /// The other end of the same reconciliation: FS-03 states the exception in both sections a
    /// reader can arrive from, and FS-04 §5.10 states the conclusion those two now agree on.
    /// </summary>
    [Fact]
    public void FS_03_states_the_icon_clip_exception_where_both_kinds_of_reader_arrive()
    {
        // Open 20's actual failure mode, and the reason its resolution is asserted in two places
        // rather than one. The row was not "which behaviour is right" — §8.3 measured that — it was
        // that FS-03 and FS-04 could each be internally coherent while telling an implementer
        // opposite things, because neither module's text mentioned the other's. Restoring that state
        // needs no contradiction: deleting §8.10's scope paragraph is enough, and every quotation
        // `Every_FS_03_wording_the_icon_clip_exception_rests_on_is_still_FS_03s_wording` pins would
        // still be present, verbatim, in the sections it reads.
        foreach ((string document, string section, string sentence) in IconClipException)
        {
            NumberedSection(Doc(document), section).ShouldContain(
                sentence,
                Case.Sensitive,
                $"{document} §{section} must state the icon-clip exception in its own words — a "
                    + "decision recorded in one module is a decision the other module's reader "
                    + $"never sees (FS-00 §15, rule 3): {sentence}");
        }

        // The row is settled, and settled rows in this table are struck rather than removed: the ids
        // are asserted gapless 1..n by `Every_open_decision_row_states_an_id_no_other_row_states`, so
        // deleting a row that is not the last renumbers every row above it — which is exactly how
        // this row came to be numbered 20 after being filed as 15.
        string row = Flat(Row("20"));
        row.ShouldContain("~~20~~", Case.Sensitive, "Open 20 is settled and must read as struck.");
        row.ShouldContain(
            "**Resolved**",
            Case.Sensitive,
            "row 20 records a reconciliation that landed; it must say so where the open rows are read.");
    }

    /// <summary>
    /// The three rows queued to the FS-13 rig stay open, say so, and say where.
    /// </summary>
    /// <remarks>
    /// Named for three since RE-710. It iterated three rows from the moment the spelling-matrix row
    /// joined and was called <c>The_two_queued_rows_…</c> for four bases after that, because three
    /// rows of a mutation matrix in the RE-620 record name the method as a re-runnable instruction
    /// and renaming it would have stranded them. Those citations move with this rename.
    /// </remarks>
    [Fact(Skip = Unpublished)]
    public void The_three_queued_rows_stay_open_and_say_where_they_are_queued_to()
    {
        // The failure this class exists for. A dev-box answer quietly landing on a locale-variant
        // or pinned-provenance row is exactly what the RE-34 precedent forbids, and nothing else in
        // the tree would see it: two of these rows have workbooks, a driver that can open them, and
        // six sibling rows that were settled the same afternoon.
        //
        // Row 17 is here even though it has no workbook of its own — none has ever been authored —
        // because it is a rig row for the same reason rows 3 and 11 are, and a row nobody guards is
        // the one a later probe answers on a dev box without noticing. It read "it extends Open 4's"
        // until RE-710, which is the instruction FS-04 row 17 now retracts in terms: a second
        // workbook in that directory fails
        // `CfProbeFixtureTests.No_probe_input_carries_an_expectation_it_would_have_to_earn`, and
        // editing Open 4's `input.xlsx` in place would make §5.4's settled constant cite bytes that
        // no longer exist. FS-04 asks for a sibling `CF/open-*` input instead; RE-836 carries it.
        //
        // The remaining rows this front knows about are deliberately NOT here, and each for a reason
        // that is not "nobody got to it": 18 and 19 are dev-box-eligible CF questions, so settling
        // either the way this probe settled 1-8 is correct rather than a violation; 20 was a
        // reconciliation between two FS modules that its own row said needed no oracle probe, and is
        // now struck — its outcome is pinned by
        // `FS_03_states_the_icon_clip_exception_where_both_kinds_of_reader_arrive`; 12 belongs to another
        // front (the §5.1/§5.2/§5.4 case-folding divergence) and is guarded by its own owner's test
        // in `Rendlio.Layout.Tests`; 16 is §5.1's arity gap, which landed on the base while this
        // branch was in flight and is guarded by its own front's row test there; 13 and 14 are
        // §1's twin-merge front's, landed while this branch was in flight and theirs to guard; 15
        // is the glyph asset's own, raised by the front that authored it and worded to join Open 7
        // on the rig, not as a row queued in its own right. Enumerated rather than left implicit
        // because this list is the only place the exclusions are justified, and a row that quietly
        // joins the table with no entry here reads exactly like one that was considered.
        foreach (string row in new[] { "3", "11", "17" })
        {
            string text = Row(row);

            text.ShouldNotContain("**Resolved**", Case.Sensitive, $"row {row} is queued, not settled");
            text.ShouldContain("queued", Case.Insensitive, $"row {row} must say it is queued");
            text.ShouldContain("FS-13", Case.Sensitive);

            // RE-710 dispatched all three and could run none of them: FS-13 §2.1's rig has never
            // been commissioned. A row that says only "queued" leaves the next contributor to re-derive
            // that from four scattered places, and the third one to do so would settle it on a dev
            // box for want of knowing why the first two did not. So each row cites the refusal.
            text.ShouldContain(
                QueuedRecord,
                Case.Sensitive,
                $"row {row} must cite the record of why its run was refused, not only the queue");
        }

        // And the refusal has to keep saying it measured nothing. Both halves below are narrow, and
        // saying which is which is the point: the two substring pins catch the STATUS LINE being
        // quietly rewritten — the cheap way a refusal turns into a claim — and nothing more, because
        // a whole-file `ShouldContain` is satisfied by a file that also says the opposite further
        // down. What reaches an appended reading is the section list: this record's whole design is
        // six sections, and a §7 of dev-box readings is the shape that arrival actually takes.
        //
        // Neither is the guard that keeps such a reading out of anything NORMATIVE. That is the
        // per-row `ShouldNotContain("**Resolved**")` above, which fires wherever the reading came
        // from. Written down because the first draft of this comment claimed these two pins did that
        // job, and they do not.
        string refused = Doc(QueuedRecord);

        refused.ShouldContain("**Status: none of the three was run.", Case.Sensitive);
        refused.ShouldContain("No Excel process was started for it.", Case.Sensitive);

        string[] sections =
        [
            .. refused.Split('\n')
                .Where(static line => HeadingLevel(line) == 2)
                .Select(static line => line[3..].Trim()),
        ];

        sections.ShouldBe(
            [
                "1. The blocker: FS-13 §2.1's rig has never been commissioned",
                "2. Why RE-608 merging did not unblock these rows",
                "3. The three rows",
                "4. Open 17's discovery task cannot be executed as written",
                "5. What was deliberately not done",
                "6. What unblocks this",
            ],
            $"{QueuedRecord} is a record of a run that was refused. A section appended to it is how "
                + "a later reading would arrive, and a restructure of it is a deliberate act that "
                + "should be reviewed rather than absorbed.");

        // The generator and the FS have to agree on WHICH rows are queued, or one could be queued in
        // prose while its probe runs anyway. Three INPUTS here against the three queued ROWS the
        // loop above reads, and the two sets are NOT the same three — which is a fact about the
        // tree rather than an oversight, and is the reason this pin is a list and not a count:
        //
        //   * row 17 is queued in FS-04 and has no workbook at all — see the note above the loop —
        //     so it is absent from the generator until RE-836 authors one;
        //   * row 13 has a workbook (RE-1179 authored it) and is queued to the same rig, but its
        //     run was never dispatched and so never refused, so it cites no `QueuedRecord` and is
        //     correctly outside the loop above, which reads that citation from every row it visits.
        //
        // What the three share, and all this list claims, is that no dev-box run may answer them:
        // that is what `CfProbeFixtures.QueuedToRig` means and what the driver check below enforces.
        CfProbeFixtures.QueuedToRig.ShouldBe(
        [
            CfProbeFixtures.TextRuleNumericSerialization,
            CfProbeFixtures.NegativeBorderColorAbsent,
            CfProbeFixtures.X14CfvoTwin,
        ]);

        // The driver is the enforcement: its display/export verbs must not name them. Asserted on
        // the script text because there is no other gate on a dev-box run.
        string driver = Doc(Driver);
        foreach (string fixture in CfProbeFixtures.QueuedToRig)
        {
            driver.ShouldContain($"Fixture = '{fixture}'; Kind = 'queued'", Case.Sensitive);
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_record_says_the_blocker_lifted_rather_than_reading_as_a_standing_refusal()
    {
        // The one drift on this front that every assertion above is blind to, by construction. They
        // hold the three rows to SAYING they are queued and to citing the refusal; not one of them
        // asks whether the refusal is still WARRANTED. Its whole premise is a fact about another
        // document — FS-13 §2.1's rig has never been commissioned — and the event this front's
        // dependency edge was drawn for is precisely that fact changing. On the day it does, the
        // rows still read "refused, 2026-11-02", this class is still green, and the next contributor reads
        // a dated refusal as a standing one. That is the "sit forever" the queue exists to prevent,
        // arriving through the record written to prevent it.
        // It DID change, on 2026-11-27: the rig was commissioned (RE-1143). So the assertion is
        // inverted rather than deleted — it now holds the record to saying so. The drift it guards
        // against is the same one in the opposite direction: a record whose §1 reads as a live
        // blocker while the thing it blocks on exists, which is how a dated refusal becomes a
        // standing one.
        Doc(Runbook).ShouldNotContain(
            NotCommissioned,
            Case.Sensitive,
            $"{Runbook} carries its uncommissioned banner again, so the rig was de-registered or "
                + "the record was reverted. Re-derive this front's state from the runbook rather "
                + "than from this assertion.");

        string record = Doc(QueuedRecord);

        record.ShouldContain(
            BlockerLifted,
            Case.Sensitive,
            $"{QueuedRecord} does not record that the rig was commissioned, so its §1 still reads "
                + "as a live blocker. FS-04 Opens 3, 11 and 17 are RUNNABLE now — take them on the "
                + "rig (Open 17 needs its §4 defect fixed and its input authored first), then "
                + "strike the rows and this assertion together. Do not settle any of the three on "
                + "a dev box: that is the RE-34 precedent, and it is unchanged by there being a "
                + "registered rig.");

        // And §1 is marked as the history it now is. Quoting the old banner is still correct there —
        // that is what the runbook said — but a reader arriving at §1 has to be told so before the
        // four sources, not after them.
        record.ShouldContain(
            NotCommissioned,
            Case.Sensitive,
            $"{QueuedRecord} §1 no longer quotes the status line {Runbook} carried when the attempt "
                + "was refused, so the record of the refusal has lost the thing it rested on.");

        record.IndexOf("## 1.", StringComparison.Ordinal).ShouldBeGreaterThan(
            record.IndexOf(BlockerLifted, StringComparison.Ordinal),
            $"{QueuedRecord} records the lift below §1, so a reader meets the four blocker sources "
                + "before they are told the blocker is gone.");
    }

    [Fact(Skip = Unpublished)]
    public void The_refusals_transcription_of_the_rig_doc_is_still_true()
    {
        // §1 of the refusal does not only cite the runbook, it TRANSCRIBES two counts out of it:
        // every field row of the registration table blank, every item of the commissioning checklist
        // unticked. A count is the part of a citation that rots without ever looking wrong.
        //
        // The shape this catches is a rig HALF commissioned — rows filled or items ticked while the
        // banner stays up — which is a state the refusal's four sources do not cover between them.
        // `Fs13OracleRigContractTests.The_registration_record_is_blank_exactly_while_it_says_it_is_not_commissioned`
        // is the closest, and it holds blankness and banner to EACH OTHER: equally green either way
        // round, and silent about the checklist entirely.
        string runbook = Doc(Runbook);

        string[] rows =
        [
            .. NumberedSection(runbook, "1").Split('\n')
                .Where(static line => line.StartsWith("| ", StringComparison.Ordinal)),
        ];

        rows.Length.ShouldBeGreaterThan(1, $"{Runbook} §1 has lost its registration table");
        rows[0].ShouldContain("| Field |", Case.Sensitive, $"{Runbook} §1's table header has moved");

        string[] items =
        [
            .. NumberedSection(runbook, "3").Split('\n')
                .Where(static line => line.StartsWith("- [", StringComparison.Ordinal)),
        ];

        string[] ticked =
        [
            .. items.Where(static item => !item.StartsWith("- [ ]", StringComparison.Ordinal)),
        ];

        // Commissioning HAS started — it happened on 2026-11-27 — so this no longer asserts that
        // nothing is ticked. What it asserts instead is that the record says so where a reader will
        // meet it: §1's transcription is of a state that has moved, and a transcription of a moved
        // state is only safe while it is labelled as history.
        ticked.ShouldNotBeEmpty(
            $"{Runbook} §3 has no ticked commissioning item, so the rig is back to uncommissioned "
                + $"and {QueuedRecord} §1's transcription is live again rather than history.");

        string refused = Doc(QueuedRecord);

        refused.ShouldContain(
            BlockerLifted,
            Case.Sensitive,
            $"{Runbook} §3 has ticked commissioning items while {QueuedRecord} does not record that "
                + "the rig was commissioned. Its §1 then reads as a live count of a blank record, "
                + "and the three queued rows are closer to runnable than it says.");

        refused.ShouldContain(
            $"**{Cardinal(rows.Length - 1)}** field rows",
            Case.Sensitive,
            $"{QueuedRecord} §1 miscounts {Runbook} §1's registration fields");

        refused.ShouldContain(
            $"all **{Cardinal(items.Length)}** items",
            Case.Sensitive,
            $"{QueuedRecord} §1 miscounts {Runbook} §3's commissioning checklist");
    }

    [Fact]
    public void Every_open_decision_row_states_an_id_no_other_row_states()
    {
        // The failure mode this table has, three times on this branch alone: two fronts each take
        // "the next number", their rows are not adjacent, and git merges both with no conflict at
        // all. Nothing reported it — every assertion here resolves a row through `Row`, which takes
        // the FIRST line whose id matches, so a duplicate silently rebinds this file's questions to
        // another front's. It was caught by hand each time, which is not a gate.
        //
        // Gaplessness is asserted with uniqueness because they fail together: the repair for a
        // collision is a renumber, and a renumber that misses a citation leaves a hole where the
        // moved row used to be.
        string[] ids =
        [
            .. Doc(Fs04).Split('\n')
                .Select(static line => OpenDecisionId.Match(line))
                .Where(static match => match.Success)
                .Select(static match => match.Groups["id"].Value),
        ];

        ids.ShouldNotBeEmpty("FS-04's Open-decisions table no longer has rows this can read.");

        string[] repeated = [.. ids.GroupBy(static id => id, StringComparer.Ordinal)
            .Where(static group => group.Count() > 1)
            .Select(static group => group.Key)];

        repeated.ShouldBeEmpty(
            $"FS-04 states {string.Join(", ", repeated)} more than once. Two fronts each took the "
                + "next free number and the merge was clean, which is what this looks like every "
                + "time. Renumber the later arrival — in the table, in the record that cites it, "
                + "and in this file's row lists.");

        ids.Select(static id => int.Parse(id, CultureInfo.InvariantCulture)).Order().ShouldBe(
            Enumerable.Range(1, ids.Length),
            "FS-04's Open-decision ids must run 1..n with no gap.");
    }

    [Fact]
    public void The_record_states_the_same_observed_build_as_every_document_that_cites_it()
    {
        // No pinned-channel re-baseline has been run (FS-13 §2.4), so every claim here is
        // build-scoped. A document that dropped or changed the build would be over-claiming.
        // The probe record itself is unpublished; the FS is the document in the tree that cites it.
        Doc(Fs04).ShouldContain(ObservedBuild, Case.Sensitive);
    }

    [Fact]
    public void The_trail_cross_references_resolve_to_files_that_exist()
    {
        // A citation to a moved or renamed artefact is how an evidence trail rots quietly. The two
        // probe records are unpublished, so only the documents in the tree are scanned.
        string[] documents =
        [
            Fs04,
            "tools/oracle-probe/README.md",
            .. CfProbeFixtures.All.Select(static fixture => $"spec/fixtures/{fixture}/README.md"),
        ];

        foreach (string document in documents)
        {
            foreach (Match citation in Citation.Matches(Doc(document)))
            {
                File.Exists(RepoFile(citation.Value)).ShouldBeTrue($"{document} cites {citation.Value}");
            }
        }

        // Named rather than pattern-matched: the whole point of committing the driver is that the
        // record's reproduction section is runnable, so its absence must fail loudly.
        File.Exists(RepoFile(Driver)).ShouldBeTrue(Driver);
    }

    [Fact]
    public void The_driver_opens_its_inputs_with_no_setting_FS_13_does_not_pin()
    {
        // The record's rig table says the settings are "FS-13 §2.2 verbatim, in the script rather
        // than paraphrased here", which makes the script the claim and §2.2 the standard. Nothing
        // held either side: the script's call is late-bound and POSITIONAL, so a value lands in
        // whichever parameter the argument COUNT puts it in, and a parameter whose default happens
        // to be what was meant leaves no trace of the difference anywhere.
        AssertDriverSettingsAreAllPinned("Workbooks.Open", WorkbooksOpenParameters, "Filename");
    }

    [Fact]
    public void The_driver_exports_with_no_setting_FS_13_does_not_pin()
    {
        // The same pin on the other read-out path, and it is the one FS-04 has normative constants
        // riding on: §§7–8 of the record measured Opens 6 and 7 off this PDF. Green when written —
        // included because a rule that only ever fires on the broken call cannot show whether it is
        // the rule or the call that is doing the work.
        AssertDriverSettingsAreAllPinned("ExportAsFixedFormat", ExportAsFixedFormatParameters, "Filename");
    }

    [Fact(Skip = Unpublished)]
    public void The_driver_says_out_loud_which_inputs_it_did_not_measure()
    {
        // An omission is not a statement. `display` and `export` filter the queued inputs out by
        // Kind, so a transcript of either shows seven inputs measured out of ten with nothing in it
        // saying the other three were skipped on purpose — and the transcript is what gets pasted
        // into a record. The note that says so is worth only as much as its reach: every verb that
        // skips them has to print it, and the record it points a reader at has to exist. It is PRINTED,
        // not linked, so no markdown check and no assertion above would see that path go dead.
        string driver = Code(Doc(Driver));

        foreach (string verb in new[] { "display", "export", "all" })
        {
            Arm(driver, verb).ShouldContain(
                "Show-Queued",
                Case.Sensitive,
                $"the '{verb}' verb skips the inputs queued to the rig without saying so");
        }

        // And `verdicts` must not: it opens all ten, so nothing is omitted there and a note about
        // skipped inputs would be a false statement rather than a missing one.
        Arm(driver, "verdicts").ShouldNotContain(
            "Show-Queued",
            Case.Sensitive,
            "the 'verdicts' verb measures every input, so it omits nothing to explain");

        // Counted, not written down: RE-836 authoring Open 17's input turns three queued inputs
        // into four — RE-1179 already took it from two to three — and a cardinal spelled into the
        // string would then be wrong in every transcript.
        driver.ShouldContain(
            "$($queued.Count) input(s) queued",
            Case.Sensitive,
            $"{Driver} must derive the count of skipped inputs from the table it skipped them from");

        // Resolution before presence, deliberately: a mistyped path fails here, naming the dead path
        // it printed, rather than through the pin below, which can only report that some path is
        // missing.
        foreach (Match citation in Citation.Matches(driver))
        {
            File.Exists(RepoFile(citation.Value)).ShouldBeTrue($"{Driver} prints {citation.Value}");
        }

        driver.ShouldContain(
            QueuedRecord,
            Case.Sensitive,
            $"{Driver} must send a reader of its transcript to the refusal and its blocker");
    }

    [Fact(Skip = Unpublished)]
    public void The_records_rig_table_claims_exactly_the_settings_the_run_made()
    {
        // Hard rule 2 of this front, in a test: a probe record states what the run did, not what it
        // was meant to do. A setting restated by hand into a table reads exactly like one that was
        // observed, and a reader of an evidence trail has no way to tell them apart.
        string settings = SettingsRow();
        string exportRunner = NumberedSection(Doc(Fs13), "2.2");

        settings.ShouldContain(
            "FS-13 §2.2 verbatim",
            Case.Sensitive,
            "the rig table's settings row is what pins this probe's method to the rig's; drop the "
                + "claim and the record describes settings nothing holds it to.");

        Dictionary<string, string> claimed = NamedArguments(settings, "Workbooks.Open");
        Dictionary<string, string> made = DriverSettings("Workbooks.Open", WorkbooksOpenParameters);
        made.Remove("Filename");

        claimed.Keys.Order().ShouldBe(
            made.Keys.Order(),
            "the record's settings row must name exactly the settings the driver makes — a setting "
                + "§2.2 pins that the run could not make is a residual to state, not a row to claim "
                + $"it in. Record: {string.Join(", ", claimed.Keys.Order())}. Driver: "
                + $"{string.Join(", ", made.Keys.Order())}.");

        foreach ((string parameter, string value) in claimed)
        {
            Enumerated(value).ToUpperInvariant().ShouldBe(
                made[parameter].TrimStart('$').ToUpperInvariant(),
                $"the record states {parameter}: {value}; the driver passes {made[parameter]}.");
        }

        // The three Application-level settings, which are assignments rather than arguments and so
        // cannot be read out of a call. All three have to be in all three places for the row's
        // "verbatim" to mean anything.
        foreach (string setting in new[] { "AutomationSecurity", "DisplayAlerts", "AskToUpdateLinks" })
        {
            settings.ShouldContain(setting, Case.Sensitive, "the record's settings row must name it");
            exportRunner.ShouldContain($"excel.{setting} =", Case.Sensitive, "FS-13 §2.2 must pin it");
            Doc(Driver).ShouldContain($"$excel.{setting} =", Case.Sensitive, "the driver must set it");
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_record_claims_exactly_the_two_read_out_paths_it_has()
    {
        // The count is the shape of claim `Fs04Open9ProbeEvidenceTests` was written to protect
        // after RE-119 found that record claiming three paths when the third produced blank
        // images. The artefacts live under gitignored `oracle-output/`, so no gate can ever see
        // them; pinning the number is what can be gated.
        string record = Doc(ProbeRecord);

        record.ShouldContain("### 1.1 The two read-out paths", Case.Sensitive);
        record.ShouldNotContain("three read-out paths", Case.Insensitive);

        // §1.1's numbered list IS the enumeration, so it has to be exactly as long as the claim.
        NumberedPath.Count(Section(record, "### 1.1 The two read-out paths", "Path 2 is preferred"))
            .ShouldBe(2, "§1.1 must enumerate exactly the paths it claims.");

        // And the concrete thing that went wrong last time: no reading here rests on a raster.
        record.ShouldContain("was not attempted and nothing here rests on one", Case.Sensitive);
    }

    [Fact(Skip = Unpublished)]
    public void Every_incidental_finding_is_recorded_rather_than_folded_into_an_amendment()
    {
        // Open decision 9's §6 set the precedent and this probe found two more. They are outside
        // the rows it was run for, so an amendment carrying them would be a change nobody reviewed
        // against a question anybody asked. The section has to keep saying so.
        string incidental = Section(Doc(ProbeRecord), "## 10. Incidental findings", "## 11.");

        incidental.ShouldContain("not** acted on here", Case.Sensitive);
        Regex.Count(incidental, @"(?m)^\d+\. \*\*").ShouldBe(2);
    }

    public static TheoryData<string> SettledRows => [.. Settled.Select(static entry => entry.Row)];

    public static TheoryData<string, string, string> Fs03CitationRows
    {
        get
        {
            TheoryData<string, string, string> rows = [];
            foreach ((string section, string inFs03, string inFs04) in Fs03Citations)
            {
                rows.Add(section, inFs03, inFs04);
            }

            return rows;
        }
    }

    /// <summary>A top-level numbered list item — one read-out path in the record's §1.1.</summary>
    private static readonly Regex NumberedPath = new(@"^\d+\. \*\*", RegexOptions.Multiline);

    /// <summary>
    /// Any row of the Open-decisions table, open (<c>| 3 |</c>) or struck (<c>| ~~3~~ |</c>) —
    /// deliberately broader than <see cref="Row"/>, which resolves one row by its number.
    /// </summary>
    private static readonly Regex OpenDecisionRow = new(@"^\|\s*(?:~~)?\d+(?:~~)?\s*\|", RegexOptions.None);

    /// <summary>
    /// The same row, with its id captured. Kept beside <see cref="OpenDecisionRow"/> rather than
    /// replacing it: the two are used for opposite purposes — one to remove rows from the prose, one
    /// to enumerate them — and a single regex serving both is one edit away from making the removal
    /// and the enumeration disagree about what a row is.
    /// </summary>
    private static readonly Regex OpenDecisionId = new(@"^\|\s*(?:~~)?(?<id>\d+)(?:~~)?\s*\|", RegexOptions.None);

    /// <summary>
    /// One row of FS-04's Open-decisions table, by its number. Matches both the open spelling
    /// (<c>| 3 |</c>) and the struck one (<c>| ~~3~~ |</c>), and throws when neither is present so
    /// a renumbered table fails loudly instead of making every assertion over it vacuous.
    /// </summary>
    /// <exception cref="InvalidOperationException">The table has no such row.</exception>
    private static string Row(string number) =>
        Array.Find(
            Doc(Fs04).Split('\n'),
            line => line.StartsWith($"| {number} |", StringComparison.Ordinal)
                || line.StartsWith($"| ~~{number}~~ |", StringComparison.Ordinal))
        ?? throw new InvalidOperationException($"FS-04 has no open-decision row {number}.");

    /// <summary>
    /// The slice of a document between two markers. Both must be present and in order, so a renamed
    /// heading fails loudly instead of silently matching an empty span — which would make every
    /// "does not contain" assertion over it vacuous.
    /// </summary>
    private static string Section(string document, string from, string to)
    {
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, $"marker not found: {from}");
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, $"marker not found after '{from}': {to}");
        return document[start..end];
    }

    /// <summary>
    /// A document with its Open-decisions table removed, so what is left is the prose the rules are
    /// stated in. Shared by the two assertions that need it, because they need the SAME rule: a
    /// phrase written both in a normative section and in the row reporting it is pinned by neither
    /// if the two tests disagree about what counts as a row.
    /// </summary>
    private static string NormativeProse(string document) => Flat(string.Join(
        '\n',
        document.Split('\n').Where(static line => !OpenDecisionRow.IsMatch(line))));

    /// <summary>
    /// The body of one numbered FS section — its heading, and everything up to the next heading at
    /// the same or a shallower level. Sliced by heading level rather than by a named "next" marker
    /// like <see cref="Section"/>, because FS-03 §8.8 and §12 are cited here at two different depths
    /// and a section that gains a subsection must not silently truncate the span; and it throws on a
    /// missing heading so a renumbered FS-03 fails loudly rather than making the assertion vacuous.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document has no such numbered heading.</exception>
    private static string NumberedSection(string document, string number)
    {
        string[] lines = document.Split('\n');
        int start = Array.FindIndex(lines, line => IsHeadingFor(line, number));
        if (start < 0)
        {
            throw new InvalidOperationException($"no section {number} — its heading is gone.");
        }

        int level = HeadingLevel(lines[start]);
        int end = Array.FindIndex(
            lines, start + 1, line => HeadingLevel(line) is > 0 and int found && found <= level);

        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    /// <summary>
    /// The <c>#</c> depth of an ATX heading, or 0 for any other line. The trailing space is required,
    /// so a numbered list item (<c>6. Cell content…</c>) is never mistaken for a heading.
    /// </summary>
    private static int HeadingLevel(string line)
    {
        int hashes = 0;
        while (hashes < line.Length && line[hashes] == '#')
        {
            hashes++;
        }

        return hashes > 0 && hashes < line.Length && line[hashes] == ' ' ? hashes : 0;
    }

    /// <summary>
    /// Whether a line is the heading for <paramref name="number"/>. Both FS spellings count — the
    /// top-level <c>## 12. Title</c> and the subsection <c>### 8.8 Title</c> — and the trailing
    /// separator is what keeps <c>8.1</c> from matching <c>8.10</c>.
    /// </summary>
    private static bool IsHeadingFor(string line, string number)
    {
        int level = HeadingLevel(line);
        if (level == 0)
        {
            return false;
        }

        string title = line[(level + 1)..];
        return title.StartsWith($"{number} ", StringComparison.Ordinal)
            || title.StartsWith($"{number}. ", StringComparison.Ordinal);
    }

    /// <summary>Any run of whitespace, including the newlines Markdown wraps prose at.</summary>
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.None);

    /// <summary>
    /// A document with every run of whitespace collapsed to a single space. The two documents in
    /// this trail wrap at different widths — FS-04 puts a whole section on one line, the record
    /// wraps at the column — so a phrase both must state is one line in one and two in the other.
    /// Matching the raw text would make a pin on the phrase a pin on the line width instead.
    /// </summary>
    private static string Flat(string document) => Whitespace.Replace(document, " ");

    private static Dictionary<string, string> RecordedHashes()
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match row in HashRow.Matches(Doc(ProbeRecord)))
        {
            hashes.Add(row.Groups["path"].Value, row.Groups["sha"].Value);
        }

        return hashes;
    }

    /// <summary>
    /// Asserts every setting the driver's call to <paramref name="member"/> makes is one FS-13 §2.2
    /// pins, carrying the value §2.2 pins for it.
    /// </summary>
    /// <remarks>
    /// A subset rule, deliberately, and not an equality one. A late-bound PowerShell call cannot
    /// always reach every parameter §2.2 names — measured on this member, and recorded with RE-620's
    /// test results — so a setting §2.2 pins that the driver
    /// cannot make is a residual for the record to state rather than a failure here. A setting in a
    /// parameter §2.2 does <b>not</b> pin is the opposite: nothing asked for it, and the commonest
    /// way to acquire one is an argument list that stops one parameter short of the one it means.
    /// </remarks>
    /// <param name="member">The COM member both documents state the call on.</param>
    /// <param name="parameters">That member's parameters, in the object model's declaration order.</param>
    /// <param name="input">
    /// The parameter carrying the file itself. It is an input, not a setting — the driver reads a
    /// local there and FS-13 a parameter of its own runner — so only its presence is asserted.
    /// </param>
    private static void AssertDriverSettingsAreAllPinned(string member, string[] parameters, string input)
    {
        Dictionary<string, string> pinned = NamedArguments(NumberedSection(Doc(Fs13), "2.2"), member);
        pinned.ShouldNotBeEmpty($"FS-13 §2.2 no longer pins any setting on {member}.");

        Dictionary<string, string> made = DriverSettings(member, parameters);
        made.ShouldNotBeEmpty($"{Driver} no longer makes any setting on {member}.");

        made.ShouldContainKey(input, $"{Driver} must pass {member} the file it reads or writes.");

        foreach ((string parameter, string value) in made)
        {
            if (parameter == input)
            {
                continue;
            }

            pinned.ShouldContainKey(
                parameter,
                $"{Driver} passes '{value}' as {member}'s '{parameter}' — parameter "
                    + $"{Array.IndexOf(parameters, parameter) + 1} of {parameters.Length}, which "
                    + "FS-13 §2.2 does not pin. A setting in an unpinned parameter is one the "
                    + "record's rig table cannot be describing, and a positional call acquires one "
                    + "by stopping short of the parameter it means.");

            value.ShouldBe(
                Spelling(pinned[parameter]),
                $"FS-13 §2.2 pins {member}'s {parameter}: {pinned[parameter]}.");
        }
    }

    /// <summary>
    /// The settings the driver's call to <paramref name="member"/> actually makes, by parameter
    /// name. All three shapes a late-bound PowerShell call can take are read: a bare positional
    /// argument list, an <c>InvokeMember</c> passing one positionally — both mapped through
    /// <paramref name="parameters"/> by ordinal — and an <c>InvokeMember</c> carrying its own names.
    /// An argument left as <see cref="Missing"/> is not a setting — it is the parameter being left
    /// alone, which is what "§2.2 does not pin it" looks like inside a positional call.
    /// </summary>
    /// <remarks>
    /// The ordinal mapping is the same one in both positional shapes, on purpose: mis-slotting is
    /// the defect this whole pin exists for, so the reader must reproduce the binder's own rule
    /// rather than a friendlier one. What the driver's choice of shape changes is which parameters
    /// it can reach at all — PowerShell's COM adapter refuses a fifteen-argument
    /// <c>Workbooks.Open</c>, so <c>CorruptLoad</c> is reachable only through
    /// <c>Type.InvokeMember</c> — and not which settings count as made.
    /// </remarks>
    private static Dictionary<string, string> DriverSettings(string member, string[] parameters)
    {
        string driver = Code(Doc(Driver));

        // An InvokeMember call is looked for FIRST, because it is the only route to a parameter
        // this binder refuses to reach through a bare `Workbooks.Open` call.
        // InvokeMember names the method alone, where a positional call spells the object with it.
        string method = member[(member.LastIndexOf('.') + 1)..];
        foreach (string[] invoke in Calls(driver, "InvokeMember"))
        {
            if (invoke.Length < 5 || invoke[0].Trim('\'') != method)
            {
                continue;
            }

            // Its arguments are the reflection call's own: the values are the fifth. An eighth
            // array literal is the optional namedParameters, which lines up with the values element
            // for element; without one the values are ordinal, exactly like the bare call below.
            string[] values = Elements(invoke[4]);
            if (invoke.Length < 8 || !invoke[7].StartsWith('@'))
            {
                return Mapped(values, parameters);
            }

            string[] names = Elements(invoke[7]);
            names.Length.ShouldBe(
                values.Length,
                $"{Driver} names {names.Length} of the {values.Length} arguments it passes to "
                    + $"{member}; a named call whose arrays differ in length is one whose settings "
                    + "cannot be read off it.");

            return Mapped(values, [.. names.Select(static name => name.Trim('\''))]);
        }

        return Mapped(Arguments(driver, member), parameters);

        Dictionary<string, string> Mapped(string[] values, string[] names)
        {
            values.Length.ShouldBeLessThanOrEqualTo(
                names.Length,
                $"{Driver} passes more arguments to {member} than the object model declares.");

            var settings = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int position = 0; position < values.Length; position++)
            {
                if (values[position] != Missing)
                {
                    settings.Add(names[position], values[position]);
                }
            }

            return settings;
        }
    }

    /// <summary>The elements of a PowerShell array literal, <c>@(a, b, c)</c>.</summary>
    private static string[] Elements(string literal) => Arguments(literal, "@");

    /// <summary>
    /// The arguments of the first call to <paramref name="member"/>, in order, each flattened onto
    /// one line. Read to the matching close parenthesis with a depth counter, so a bracketed value
    /// (<c>[Type]::Missing</c>) or a nested call cannot truncate the list; and it throws when the
    /// call is absent, because assertions over an empty list would pass for a driver that no longer
    /// opens anything at all.
    /// </summary>
    /// <exception cref="InvalidOperationException">The text has no such call, or it is unclosed.</exception>
    private static string[] Arguments(string text, string member)
    {
        int start = text.IndexOf($"{member}(", StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidOperationException($"no call to {member}( — what this rests on is gone.");
        }

        return ArgumentsAt(text, member, start);
    }

    /// <summary>Every call to <paramref name="member"/> in <paramref name="text"/>, in order.</summary>
    private static IEnumerable<string[]> Calls(string text, string member)
    {
        int cursor = 0;
        while (true)
        {
            int start = text.IndexOf($"{member}(", cursor, StringComparison.Ordinal);
            if (start < 0)
            {
                yield break;
            }

            yield return ArgumentsAt(text, member, start);
            cursor = start + member.Length + 1;
        }
    }

    /// <summary>
    /// The arguments of the call to <paramref name="member"/> beginning at <paramref name="start"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The call is never closed.</exception>
    private static string[] ArgumentsAt(string text, string member, int start)
    {
        var arguments = new List<string>();
        var current = new StringBuilder();
        int depth = 1;
        int cursor = start + member.Length + 1;
        while (cursor < text.Length && depth > 0)
        {
            char character = text[cursor++];
            switch (character)
            {
                case '(' or '[':
                    depth++;
                    current.Append(character);
                    break;
                case ')' or ']':
                    depth--;
                    if (depth > 0)
                    {
                        current.Append(character);
                    }

                    break;
                case ',' when depth == 1:
                    arguments.Add(Flat(current.ToString()).Trim());
                    current.Clear();
                    break;
                default:
                    current.Append(character);
                    break;
            }
        }

        if (depth > 0)
        {
            throw new InvalidOperationException($"the call to {member}( is never closed.");
        }

        arguments.Add(Flat(current.ToString()).Trim());
        return [.. arguments];
    }

    /// <summary>
    /// The <c>Name: value</c> arguments of a call, by parameter name. Positional arguments are
    /// skipped — FS-13 §2.2 passes the path that way, and the file a call opens is not a setting.
    /// </summary>
    private static Dictionary<string, string> NamedArguments(string text, string member)
    {
        var named = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string argument in Arguments(text, member))
        {
            int colon = argument.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && !argument.Contains("::", StringComparison.Ordinal))
            {
                named.Add(argument[..colon].Trim(), argument[(colon + 1)..].Trim());
            }
        }

        return named;
    }

    /// <summary>The record's rig table row stating the settings the probe ran under.</summary>
    /// <exception cref="InvalidOperationException">The rig table has no settings row.</exception>
    private static string SettingsRow() =>
        Array.Find(
            Doc(ProbeRecord).Split('\n'),
            line => line.StartsWith("| Settings |", StringComparison.Ordinal))
        ?? throw new InvalidOperationException("the record's §1 rig table no longer states its settings.");

    /// <summary>
    /// An enumeration constant without its type, so FS-13's C# <c>XlCorruptLoad.xlNormalLoad</c> and
    /// the record's prose <c>xlNormalLoad</c> compare as the one value they both mean.
    /// </summary>
    private static string Enumerated(string value) => value[(value.LastIndexOf('.') + 1)..];

    /// <summary>
    /// How FS-13 §2.2's C# spelling of a pinned value reads in the driver's late-bound PowerShell.
    /// A spelling this table does not have throws rather than passing: a setting §2.2 starts pinning
    /// that nothing here can read is a new pin nothing checks, which is the state this test exists
    /// to end.
    /// </summary>
    /// <exception cref="InvalidOperationException">FS-13 pins a value with no spelling here.</exception>
    private static string Spelling(string csharp) => csharp switch
    {
        "0" => "0",
        "true" => "$true",
        "false" => "$false",
        "XlCorruptLoad.xlNormalLoad" => "$XlNormalLoad",
        "XlFixedFormatType.xlTypePDF" => "$XlTypePDF",
        "XlFixedFormatQuality.xlQualityStandard" => "$XlQualityStandard",
        _ => throw new InvalidOperationException(
            $"FS-13 §2.2 pins a value this test cannot read in PowerShell: {csharp}."),
    };

    private static string RepoFile(string relative) =>
        Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static string Doc(string relative) => File.ReadAllText(RepoFile(relative));

    /// <summary>
    /// A PowerShell script with its comments removed, so that a call spelled in prose beside the
    /// code can never be read as the call.
    /// </summary>
    /// <remarks>
    /// Measured, not precautionary. The driver comments the ordinal list and names the shape it does
    /// <b>not</b> use, and reading the raw file made
    /// <see cref="The_driver_opens_its_inputs_with_no_setting_FS_13_does_not_pin"/> pass against the
    /// real fourteen-argument defect: with no <c>InvokeMember</c> in the file the reader fell back to
    /// the first <c>Workbooks.Open(</c> in it, which was the one in the comment, whose sole "argument"
    /// is an ellipsis and reads as the filename. Only whole-line comments and <c>&lt;# … #&gt;</c>
    /// blocks go: a trailing <c>#</c> cannot be stripped safely, because this driver's own output
    /// strings spell colours as <c>#RRGGBB</c>.
    /// </remarks>
    private static string Code(string powershell) =>
        WholeLineComment.Replace(BlockComment.Replace(powershell, string.Empty), string.Empty);

    /// <summary>
    /// The body of one arm of the driver's <c>switch ($Verb)</c>.
    /// </summary>
    /// <remarks>
    /// Matched on the brace that follows the verb literal, which is what keeps the <c>ValidateSet</c>
    /// at the top of the script, the parameter's default, and the two <c>Kind -eq '…'</c> filters —
    /// the same four literals, none of them followed by a brace — out of the reading. Throws through
    /// Shouldly rather than returning empty, so a restructured <c>switch</c> fails loudly instead of
    /// making every assertion over an arm vacuous.
    /// </remarks>
    private static string Arm(string driver, string verb)
    {
        Match arm = Regex.Match(driver, $@"'{verb}'\s*\{{(?<body>[^}}]*)\}}", RegexOptions.None);
        arm.Success.ShouldBeTrue($"{Driver} has no '{verb}' arm in its switch ($Verb)");
        return arm.Groups["body"].Value;
    }

    /// <summary>
    /// Cardinals as this trail's prose spells them, indexed by value. Documents here write counts as
    /// words, so a count read off a document has to be compared as one.
    /// </summary>
    private static readonly string[] Cardinals =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen",
        "nineteen", "twenty", "twenty-one", "twenty-two", "twenty-three", "twenty-four",
        "twenty-five",
    ];

    /// <summary>
    /// <paramref name="value"/> spelled as <see cref="Cardinals"/> spells it, failing rather than
    /// throwing an index error when a table grows past what this list can say.
    /// </summary>
    private static string Cardinal(int value)
    {
        value.ShouldBeInRange(
            0,
            Cardinals.Length - 1,
            $"{Runbook} states a count this test cannot spell as a word: {value}");

        return Cardinals[value];
    }

    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    /// <summary>A PowerShell block comment, <c>&lt;# … #&gt;</c>.</summary>
    private static readonly Regex BlockComment = new("<#.*?#>", RegexOptions.Singleline);

    /// <summary>A line that is nothing but a PowerShell comment.</summary>
    private static readonly Regex WholeLineComment = new(@"^[ \t]*#.*$", RegexOptions.Multiline);
}
