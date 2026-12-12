using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The eight FS-02 open decisions queued to the FS-13 §2 oracle rig, held to the record of why
/// their probe run was refused.
/// <para>
/// RE-128 was dispatched at OPEN-1, 2, 3, 5, 6, 7, 8 and 9 behind a dependency edge whose premise
/// was that a pinned rig exists by then. It did not: FS-13 §2.1's rig was not commissioned until
/// 2026-11-27 (RE-1143), so none of the eight could be run and all eight stay open — the rig
/// exists now, and what the eight wait on is a run that has not been taken. The reason lives in
/// <see cref="Record"/>, and these assertions are what stop it rotting — nothing else in the suite
/// reads that file. It states no measured constant, which is what a refusal is; the double-entry
/// checks it does admit are against the tree and against <see cref="Ledger"/>, and §4.2's audit of
/// which rows have a probe input at all is held to both here — and OPEN-7's class, which turned on
/// what one workbook's cells carry rather than on a directory or a verdict, is held to the bytes of
/// every workbook the ledger says opens.
/// </para>
/// <para>
/// The failure this class exists for is specific and has a precedent. Desktop Excel <b>is</b>
/// installed on the machines these tests run on, so the tempting move at every one of these rows
/// is a dev-box reading — which FS-13 §2.3 makes <c>HRN003</c> and which the RE-34 ruling refused in
/// terms. An unpinned answer landing on a settled-looking row is harder to remove later than an
/// open row is to leave open, and the same trap caught the FS-04 front first
/// (the unpublished oracle-probe record FS-04-open-3-11-17). So each row is held to saying it is
/// queued <em>and</em> citing the refusal, and the refusal is held to staying one.
/// </para>
/// <para>
/// Two facts face the other way — at this class's own reader, and at the index the record is filed
/// in. The reader is held to the eight designator cells <c>NUM/date-tokens</c> commits, under the
/// host culture and a hostile one, because OPEN-7's class reads <c>variant</c> whether the halves
/// it computes are right or wrong; and <c>tools/oracle-probe/README.md</c>'s count of the records
/// that measure nothing is held to the directory, because a sibling front's refusal lands there
/// without touching this branch.
/// </para>
/// <para>
/// Deliberately <b>not</b> a pair with the FS-02 records that carry readings
/// (<c>FS-02-num-fixture-load.md</c>, <c>FS-02-era-fixture-load.md</c>): those state constants and
/// this one states none, and an assertion treating them alike would be asking a refusal to produce
/// a measurement.
/// </para>
/// </summary>
public sealed class Fs02QueuedOpenRowsTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";

    // Unpublished maintainer records: this repository does not carry them, so a test that
    // reads one is skipped with this reason rather than left to fail on a missing file.
    private const string Unpublished =
        "Reads an unpublished maintainer record that this repository does not carry.";

    /// <summary>The record of the refused run — this class's subject.</summary>
    private const string Record = "unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9";

    /// <summary>
    /// The per-workbook load ledger §4.2's audit rests on. A `refuses-by-design` row there means
    /// desktop Excel will not open the file, so nothing in it can be printed — which is what parts
    /// "the code is committed somewhere" from "the row has a probe input".
    /// </summary>
    private const string Ledger = "spec/excel-verdicts.json";

    /// <summary>An audit cell with nothing behind it, as §4.2 spells it.</summary>
    private const string NoCell = "—";

    /// <summary>The <c>Follow-up</c> value that means the row's task needs no input edit.</summary>
    private const string NoFollowUp = "none";

    /// <summary>The <c>Follow-up</c> value for a row that needs a workbook that does not exist.</summary>
    private const string NewWorkbook = "new workbook";

    /// <summary>
    /// The <c>Follow-up</c> value for a row a committed, loadable workbook nearly covers — one cell,
    /// one width or one font short.
    /// </summary>
    private const string Variant = "variant";

    /// <summary>
    /// The four designator spellings FS-02 §10.4 names and OPEN-7's task asks for, as a format code
    /// spells them. The lowercase pair is the row's whole subject; the other three are its controls.
    /// </summary>
    private static readonly string[] DesignatorSpellings = ["AM/PM", "am/pm", "A/P", "a/p"];

    /// <summary>The ledger verdict under which a workbook's cells can be printed at all.</summary>
    private const string Opens = "opens";

    /// <summary>The half of the day a designator prints before noon, as §4.2's audit words it.</summary>
    private const string Am = "AM";

    /// <summary>The half of the day a designator prints from noon on, as §4.2's audit words it.</summary>
    private const string Pm = "PM";

    /// <summary>
    /// A quoted run inside a format code, blanked before a designator is looked for: it is §4's
    /// literal text rather than a token, so <c>"AM/PM"</c> switches nothing.
    /// </summary>
    private static readonly Regex QuotedLiteral = new("\"[^\"]*\"", RegexOptions.None);

    /// <summary>The FS-04 front's refusal, which <see cref="Record"/> cites as its precedent.</summary>
    private const string Fs04Refusal = "FS-04-open-3-11-17.md";

    /// <summary>
    /// The FS-04 probe that <em>did</em> measure, cited for the one finding that transfers: §8.4's
    /// device-pixel snapping, which is why five of these eight rows cannot be answered by an
    /// unpinned export.
    /// </summary>
    private const string Fs04Measured = "FS-04-open-1-8.md";

    /// <summary>
    /// The clause each queued row carries. Spelled once here so a row and the record cannot drift
    /// into describing different states of the same run.
    /// </summary>
    private const string RefusalClause = "**Queued to the FS-13 §2 rig and refused**";

    /// <summary>
    /// The eight rows this front owns, in the order the FS lists them. OPEN-4 and OPEN-10 are
    /// absent on purpose — RE-34 owns that joint probe and this front was told not to touch it.
    /// </summary>
    private static readonly string[] Queued = ["1", "2", "3", "5", "6", "7", "8", "9"];

    /// <summary>The two rows RE-34 owns, asserted to have stayed outside this front's set.</summary>
    private static readonly string[] RE34Rows = ["4", "10"];

    /// <summary>
    /// The index of what has been measured, which every record that measured nothing has to appear
    /// in as well — by link, and in its count of them.
    /// </summary>
    private const string ProbeIndex = "tools/oracle-probe/README.md";

    /// <summary>The directory the probe records live in.</summary>
    private const string Records = "unpublished oracle-probe records";

    /// <summary>
    /// The marker a record that measured nothing carries in its heading. This record's, the FS-04
    /// front's and RE-369's all spell it, and no record of a measurement does.
    /// </summary>
    private const string RefusalTitle = "**not run**";

    /// <summary>
    /// RE-369's refusal of §18's battery pass, which this record was written beside and, until that
    /// front merged, described as unmerged — a sentence with a shelf life the tree decides.
    /// </summary>
    private const string Sibling = "FS-02-S18-battery.md";

    /// <summary>
    /// The three ways this record describes <see cref="Sibling"/> as unmerged, matched against the
    /// record with its whitespace collapsed: the record is hard-wrapped, and the middle spelling sits
    /// across a line break in it, where a raw-text match would never fire.
    /// </summary>
    private static readonly string[] UnmergedSpellings =
        ["is **not merged**", "absent from `main` and from this tree", "(unmerged)"];

    /// <summary>The index's stated count of the records here that measure nothing.</summary>
    private static readonly Regex IndexedRefusalCount = new(
        @"Those (?<word>[A-Za-z]+) are the records here that measure nothing",
        RegexOptions.None);

    /// <summary>
    /// The header of the record's §2 table — one row per front the dependency edge released into a
    /// tree with no rig, in dispatch order. The two cardinals below are counted off it.
    /// </summary>
    private const string DispatchTableHeader = "| Dispatched | Front | Rows | Outcome |";

    /// <summary>
    /// One row of that table: a dispatch date, then the front and the edge it was dispatched
    /// behind. Anything else between the header and the table's end is a row this test cannot
    /// count, and says so rather than counting it.
    /// </summary>
    private static readonly Regex DispatchedFront = new(
        @"^\|\s*(?<date>[0-9]{4}-[0-9]{2}-[0-9]{2})\s*\|\s*(?<front>RE-[0-9]+), behind RE-[0-9]+\s*\|",
        RegexOptions.None);

    /// <summary>
    /// The record's count of how many times the edge has released a front early — spelled in the
    /// introduction and again in §2's heading, and moved from "three" to "four" by hand when the
    /// sibling's row was added. Matched over collapsed whitespace, like every cardinal here.
    /// </summary>
    private static readonly Regex TimesReleased = new(
        @"why that is now (?<word>[A-Za-z]+) times",
        RegexOptions.None);

    /// <summary>
    /// The introduction's count of the fronts released <em>since</em> the mechanism was installed —
    /// the table less its first row, which is the front whose ruling installed it.
    /// </summary>
    private static readonly Regex FrontsReleasedSince = new(
        @"has since released (?<word>[A-Za-z]+) more fronts into a tree with no rig",
        RegexOptions.None);

    /// <summary>An Open-decisions row by number, whole-line: the cells may carry pipes of their own.</summary>
    private static readonly Regex OpenLine = new(@"^\|\s*OPEN-(?<number>[0-9]+)\s*\|", RegexOptions.None);

    /// <summary>
    /// The row naming its interim treatment. A whole word, because the substring is carried by
    /// words that are not this claim — six of the eight rows say "ships meanwhile" and the other two
    /// spell it their own way, so the phrase cannot be pinned, but the verb can.
    /// </summary>
    private static readonly Regex ShipsAFallback = new(@"\bships\b", RegexOptions.None);

    /// <summary>Any repo-relative path the record cites, by the four top-level trees it may name.</summary>
    private static readonly Regex Citation = new(
        @"(?:spec|docs|tools|tests)/[A-Za-z0-9._/-]+",
        RegexOptions.None);

    /// <summary>
    /// The record's §4.1 table: an input id the FS's own tasks name, and the state the record
    /// claims for it — <c>absent</c> from <c>spec/fixtures/NUM/</c>, or <c>present</c> since the
    /// front that promoted it. Anything after the state word is the row's own gloss, which is
    /// fenced off the line ends as well as the cell pipe: a negated class admits <c>\n</c>, so a
    /// row that lost its trailing pipe would otherwise hand this group the rows below it, and the
    /// gloss is read to decide something about the row it sits on.
    /// </summary>
    private static readonly Regex NamedInput = new(
        @"^\|\s*`NUM/(?<id>[a-z0-9-]+)`\s*\|[^|]*\|\s*\**(?<state>absent|present)\b(?<gloss>[^|\r\n]*)",
        RegexOptions.Multiline);

    /// <summary>The record's count of the fixture directories the NUM area holds.</summary>
    private static readonly Regex StatedFixtureCount = new(
        @"`spec/fixtures/NUM/` holds \*\*(?<count>[0-9]+)\*\* fixture directories",
        RegexOptions.None);

    /// <summary>
    /// One row of §4.2's audit table: the decision, the construct a committed workbook carries for
    /// it, the load verdict claimed for that workbook, what its task still lacks, and the follow-up
    /// class. §4.1's table cannot match this — its rows open with an input id, not with
    /// <c>OPEN-n</c>.
    /// </summary>
    private static readonly Regex AuditRow = new(
        @"^\|\s*OPEN-(?<number>[0-9]+)\s*\|(?<carried>[^|]*)\|(?<verdict>[^|]*)\|(?<missing>[^|]*)\|(?<followUp>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>A fixture id inside one audit cell.</summary>
    private static readonly Regex CarriedFixture = new(@"`(?<id>NUM/[a-z0-9-]+)`", RegexOptions.None);

    /// <summary>A decision reference inside one of §4.2's stated cardinals.</summary>
    private static readonly Regex OpenReference = new(@"OPEN-[0-9]+", RegexOptions.None);

    /// <summary>
    /// A run of whitespace, collapsed before the cardinals are read: the record is hard-wrapped, so
    /// every sentence below is broken across lines at a column the prose chose and this test must
    /// not depend on.
    /// </summary>
    private static readonly Regex WhitespaceRun = new(@"\s+", RegexOptions.None);

    /// <summary>Number words as §4.2 spells them, over the range a count of the eight can take.</summary>
    private static readonly string[] Cardinals =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight"];

    /// <summary>
    /// §4.2's stated cardinals, each paired with the <c>Follow-up</c> class it counts — <c>null</c>
    /// for "every row that needs any input edit at all". Both the number word and the row list are
    /// read back against the table, which is the check this section did not have: its heading said
    /// five where its own enumeration said seven, and neither number was what an audit against
    /// <see cref="Ledger"/> gives. The five had already been copied into a Ready follow-up's title
    /// by then, which is how a prose cardinal with nothing behind it leaves the document it is
    /// wrong in.
    /// </summary>
    private static readonly (string? FollowUp, Regex Claim)[] StatedCardinals =
    [
        (null, new Regex(
            @"\*\*(?<word>[A-Za-z]+)\*\* of the eight need an input edit before their task can be "
                + @"run as written: (?<rows>[^.]+)\.",
            RegexOptions.None)),
        (NewWorkbook, new Regex(
            @"\*\*(?<word>[A-Za-z]+)\*\* of them need a workbook that does not exist yet: "
                + @"(?<rows>[^.]+)\.",
            RegexOptions.None)),
        (Variant, new Regex(
            @"The other \*\*(?<word>[A-Za-z]+)\*\* are one cell, one width or one font away from a "
                + @"workbook this ledger already records as opening: (?<rows>[^.]+)\.",
            RegexOptions.None)),
    ];

    [Fact]
    public void The_eight_queued_rows_stay_open_say_they_are_queued_and_cite_the_refusal()
    {
        foreach (string number in Queued)
        {
            string row = Row(number);

            // Open, not settled. A rig run that closes one of these has to delete the clause, at
            // which point this assertion is the thing that sends it to the record as well.
            row.ShouldNotContain(
                "**Resolved**",
                Case.Sensitive,
                $"OPEN-{number} is queued to the rig, not settled.");

            row.ShouldContain(
                RefusalClause,
                Case.Sensitive,
                $"OPEN-{number} must say it is queued to the FS-13 rig AND that the run was "
                    + "refused. 'Queued' alone leaves the next contributor to re-derive the blocker from "
                    + "four scattered places, and the third one to do so answers it on a dev box "
                    + "for want of knowing why the first two did not.");

            row.ShouldContain(
                Record,
                Case.Sensitive,
                $"OPEN-{number} must cite the record of why its run was refused, not only the "
                    + "queue it is in.");

            // The done-bar this front was held to: no silent rows. Every one of the eight ships a
            // documented fallback while it waits, and the row is where a reader looks for it — a
            // row that states a question and no interim treatment reads as an unreported
            // approximation, which FS-00 §3 forbids outright.
            ShipsAFallback.IsMatch(row).ShouldBeTrue(
                $"OPEN-{number} must name the fallback that ships while it stays open. Matched as "
                    + "a whole word, not a substring: 'airships' is not a fallback.");
        }
    }

    [Fact]
    public void The_two_rows_RE_34_owns_are_not_claimed_by_this_front()
    {
        // The exclusion is load-bearing in both directions. RE-128's scope named OPEN-4 and OPEN-10
        // as explicitly excluded because RE-34 owns the joint probe, so a refusal clause appearing
        // on either row means this front's record has been widened to cover a run it never
        // attempted — and the FS would then cite it for two rows it says nothing about.
        foreach (string number in RE34Rows)
        {
            Row(number).ShouldNotContain(
                Record,
                Case.Sensitive,
                $"OPEN-{number} belongs to RE-34's joint probe. {Record} covers eight rows and "
                    + "neither of these two; a citation here would make it vouch for a row it "
                    + "does not discuss.");
        }

        // The same boundary from the other side, over the whole table rather than the two rows
        // named above: the eight are held to citing the record, so without this the rows that are
        // neither the eight nor RE-34's two could acquire a refusal clause unnoticed — a record
        // covering eight rows vouching for OPEN-11 or OPEN-21 by a copy-paste.
        string[] citing = [.. RepoPaths.Lines(Fs02)
            .Where(line => line.Contains(Record, StringComparison.Ordinal))];

        foreach (string line in citing)
        {
            OpenLine.IsMatch(line).ShouldBeTrue(
                $"{Fs02} cites {Record} outside the Open-decisions table: '{Truncate(line)}'. This "
                    + "class holds the eight rows to that citation and nothing else to it.");
        }

        string[] rows = [.. citing.Select(line => OpenLine.Match(line).Groups["number"].Value)
            .Order(StringComparer.Ordinal)];

        rows.ShouldBe(
            Queued,
            $"{Record} is cited by rows [{string.Join(", ", rows)}]; it covers "
                + $"[{string.Join(", ", Queued)}] and discusses no others.");
    }

    [Fact(Skip = Unpublished)]
    public void The_refusal_stays_a_refusal()
    {
        // Nothing else in the tree would notice a reading landing in this file later. It carries no
        // constants, so no double-entry assertion reaches it, and a record that quietly acquired
        // one would be the dev-box answer arriving by another route — with every other test green.
        string record = RepoPaths.Text(Record);

        record.ShouldContain(
            "**Status: none of the eight was run. All eight rows stay open.**",
            Case.Sensitive,
            $"{Record} is the record of a refused run; its status line is what says so.");

        record.ShouldContain(
            "No Excel process was started for it.",
            Case.Sensitive,
            $"{Record} must keep stating that no reading was taken.");

        // The blocker itself, named where a reader can act on it. The rig having been
        // uncommissioned is the whole reason these eight rows are open rather than measured, and
        // the record is the only place in the tree that ties the eight to that cause. The
        // sentence is quoted out of §1, which the record's 2026-11-27 banner (RE-1143) marks as
        // the history it is: it stays because the refusal it records happened, not because the
        // rig is still missing.
        record.ShouldContain(
            "has never been commissioned",
            Case.Sensitive,
            $"{Record} must keep naming the blocker.");

        // Every row the record claims to cover, it has to actually discuss — otherwise the FS's
        // eight citations point at a document that answers fewer.
        foreach (string number in Queued)
        {
            record.ShouldContain(
                $"OPEN-{number} —",
                Case.Sensitive,
                $"{Record} carries no §3 entry for OPEN-{number}, which cites it.");
        }
    }

    [Fact(Skip = Unpublished)]
    public void Every_repo_path_the_record_cites_exists()
    {
        // A refusal's value is entirely in its citations: it proves nothing itself and instead
        // points at the four places that establish the blocker and at the FS rows that wait on it.
        // A path that has moved turns the record from evidence into a dead end.
        string record = RepoPaths.Text(Record);

        foreach (Match citation in Citation.Matches(record))
        {
            string cited = citation.Value.TrimEnd('.', ',', ';', ':', ')');
            string absolute = RepoPaths.File(cited);

            (File.Exists(absolute) || Directory.Exists(absolute)).ShouldBeTrue(
                $"{Record} cites '{cited}', which does not exist.");
        }

        // The two sibling records are cited by relative link rather than by repo-relative path, so
        // the sweep above cannot see them. They are the precedent this record rests on and the
        // measurement its §3 borrows, so both are named here.
        foreach (string sibling in (string[])[Fs04Refusal, Fs04Measured])
        {
            record.ShouldContain(
                sibling,
                Case.Sensitive,
                $"{Record} must keep citing {sibling}.");

            File.Exists(RepoPaths.File($"{Records}/{sibling}")).ShouldBeTrue(
                $"{Record} links {sibling}, which is not in the oracle-probes directory.");
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_records_claim_about_the_missing_probe_inputs_is_still_true()
    {
        // §4.1 is stated as a fact about the tree rather than as a plan: of the three input ids the
        // FS's own Discovery tasks name, two do not exist under spec/fixtures/NUM/ and one does —
        // NUM/ampm-case, promoted by RE-925 because it is also a gating assertion. The moment a
        // state changes, §4.1 is stale — and §4.2's audit of that row with it — so the authoring
        // commit has to come back here and say so. What §4.1 does NOT say is that the absent rows
        // have no probe input; that is §4.2's and §4.4's question, it has a different answer (both
        // live in the probe tier), and the fact below is deliberately not asked it.
        string record = RepoPaths.Text(Record);

        MatchCollection named = NamedInput.Matches(record);

        // Read before it is used: a table this regex could not parse would make the loops below
        // pass vacuously, which is the one failure this test cannot afford.
        named.Count.ShouldBe(
            3,
            $"{Record} §4.1 should name three inputs; the table parsed as {named.Count}.");

        string[] absentIds = [.. States(named, "absent")];
        string[] presentIds = [.. States(named, "present")];

        absentIds.Length.ShouldBe(
            2,
            $"{Record} §4.1 should call two of the three absent; it calls "
                + $"[{string.Join(", ", absentIds)}] absent. A state changed without this test moving "
                + "with it.");

        Dictionary<string, string> ledger = Verdicts();

        foreach (Match input in InState(named, "absent"))
        {
            string id = "NUM/" + input.Groups["id"].Value;

            Directory.Exists(RepoPaths.Fixture(id)).ShouldBeFalse(
                $"{Record} §4.1 says {id} is absent, but it now exists. Promoting it is the tier "
                    + "decision §4.2 describes — update §4.1, that row's line in §4.2 and §4.4, and "
                    + "its own clause in FS-02, all in the same commit.");

            // Absent from the fixture tree is not absent altogether: §4.4 puts every one of these
            // in the probe tier, so the row has to say where the input lives instead. Read out of
            // the row's OWN gloss rather than the whole record: §4.4's table names all seven probe
            // paths in full, so a whole-document form of this assertion holds however §4.1 reads —
            // measured on RE-925, where deleting this very path from §4.1's row left the check
            // green — and NumProbeInputTests already pins the record as a whole to those names.
            input.Groups["gloss"].Value.ShouldContain(
                $"`corpus/probe/FS-02/{id["NUM/".Length..]}/`",
                Case.Sensitive,
                $"{Record} §4.1's own row for {id} calls it absent from spec/fixtures/NUM/ without "
                    + "naming the probe-tier input that carries it instead.");
        }

        foreach (string id in presentIds)
        {
            Directory.Exists(RepoPaths.Fixture(id)).ShouldBeTrue(
                $"{Record} §4.1 says {id} is present, and spec/fixtures/{id}/ is not there.");

            // A promoted probe input Excel refuses would be no input at all — OPEN-8's own lesson.
            ledger.ShouldContainKeyAndValue(
                id,
                Opens,
                $"{Record} §4.1 calls {id} a present probe input, which needs {Ledger} to record "
                    + "it as opening.");
        }

        // The two inputs §3 and §4 rely on existing, which is the other half of the same claim:
        // OPEN-7's fallback is pinned at NUM/date-tokens A30, and OPEN-9's task re-points
        // NUM/locale-lcid's four system-format cases once a measurement exists.
        foreach (string present in (string[])["NUM/date-tokens", "NUM/locale-lcid"])
        {
            Directory.Exists(RepoPaths.Fixture(present)).ShouldBeTrue(
                $"{Record} relies on {present} existing.");
        }

        // And the cardinal, held to the tree rather than to a second copy of itself. FS-02 §18's
        // ledger is censused elsewhere; this is the same number written down again in a document
        // nothing else reads, and the copy is always what drifts.
        Match stated = StatedFixtureCount.Match(record);

        stated.Success.ShouldBeTrue(
            $"{Record} §4.1 no longer states how many fixture directories the NUM area holds.");

        int.Parse(stated.Groups["count"].Value, System.Globalization.CultureInfo.InvariantCulture)
            .ShouldBe(
                RepoPaths.FixturesIn("NUM").Count(),
                $"{Record} §4.1's fixture-directory count disagrees with spec/fixtures/NUM/.");
    }

    [Fact(Skip = Unpublished)]
    public void The_records_input_audit_agrees_with_the_verdict_ledger_and_its_own_cardinals()
    {
        // §4.2 is the half of this front's work that is not blocked on the rig, and it is what the
        // follow-up reads to learn what to author. Its claim per row is not "an id is absent" —
        // that is §4.1's, and reading the two as one is how this section first stated a count that
        // matched neither of its own enumerations. The claim here is that a COMMITTED workbook
        // desktop Excel OPENS carries the row's construct, and both halves of that are checkable:
        // the directory against the tree, the verdict against spec/excel-verdicts.json.
        string record = RepoPaths.Text(Record);

        MatchCollection rows = AuditRow.Matches(AuditSection(record));

        // Read before it is used, exactly as §4.1's table is: a table this regex could not parse
        // would make every loop below pass vacuously.
        string[] audited = [.. rows.Select(row => row.Groups["number"].Value)];

        audited.ShouldBe(
            Queued,
            $"{Record} §4.2 should audit this front's eight rows in the FS's order; it parsed as "
                + $"[{string.Join(", ", audited)}].");

        Dictionary<string, string> ledger = Verdicts();

        foreach (Match row in rows)
        {
            string number = row.Groups["number"].Value;
            string carried = row.Groups["carried"].Value.Trim();
            string verdict = row.Groups["verdict"].Value.Trim();
            string followUp = row.Groups["followUp"].Value.Trim();

            ((string[])[NewWorkbook, Variant, NoFollowUp]).ShouldContain(
                followUp,
                $"OPEN-{number}'s follow-up cell reads '{followUp}'. §4.2's cardinals are counted "
                    + "off this column, so a fourth value would go uncounted.");

            string[] fixtures = [.. CarriedFixture.Matches(carried).Select(match => match.Groups["id"].Value)];

            if (carried == NoCell)
            {
                // Nothing carries the construct, so there is no verdict to state and no reuse to
                // find. OPEN-2 is the only row in this state today.
                fixtures.ShouldBeEmpty(
                    $"OPEN-{number}'s audit row is empty but names {string.Join(", ", fixtures)}.");

                verdict.ShouldBe(
                    NoCell,
                    $"OPEN-{number} has no workbook behind it, so its verdict cell cannot state "
                        + $"one; it reads '{verdict}'.");

                continue;
            }

            fixtures.ShouldNotBeEmpty(
                $"OPEN-{number}'s audit row claims a construct is carried today ('{carried}') but "
                    + "names no fixture, so nothing in it can be checked against the tree.");

            foreach (string id in fixtures)
            {
                Directory.Exists(RepoPaths.Fixture(id)).ShouldBeTrue(
                    $"{Record} §4.2 says OPEN-{number}'s construct is carried by {id}, which is "
                        + "not in spec/fixtures/.");

                ledger.TryGetValue(id, out string? recorded).ShouldBeTrue(
                    $"{Ledger} has no row for {id}, which {Record} §4.2 cites for OPEN-{number}. "
                        + "Every committed workbook carries one.");

                recorded.ShouldBe(
                    verdict,
                    $"{Record} §4.2 states '{verdict}' for {id} on OPEN-{number}'s row while "
                        + $"{Ledger} records '{recorded}'. This is the cell that decides whether "
                        + "the row can be probed at all: a printed observation needs a workbook "
                        + "Excel opens, and a refusal cannot be printed however many of the row's "
                        + "codes it carries.");
            }
        }

        // The refusal the audit turns on, held from both ends. OPEN-8's `*x0*y` IS committed — in a
        // workbook whose subject is that Excel rejects it — so this one ledger row is the whole
        // reason that row still needs an input, and a later verdict flip has to reach §4.2.
        ledger.ShouldContainKeyAndValue(
            "NUM/invalid-formats",
            "refuses-by-design",
            $"{Record} §4.2 rests on NUM/invalid-formats being unopenable; {Ledger} now says "
                + "otherwise, which would make OPEN-8's input exist.");

        record.ShouldContain(
            "`refuses-by-design`",
            Case.Sensitive,
            $"{Record} §4.2 must keep naming the verdict that makes OPEN-8's committed `*x0*y` "
                + "unprintable, rather than only asserting the row needs an input.");

        // And the cardinals, each derived from the table rather than trusted beside it.
        string prose = WhitespaceRun.Replace(record, " ");

        foreach ((string? followUp, Regex claim) in StatedCardinals)
        {
            Match stated = claim.Match(prose);

            stated.Success.ShouldBeTrue(
                $"{Record} §4.2 no longer states the '{followUp ?? "any"}' cardinal in the form "
                    + $"this test reads it back — pattern: {claim}");

            string[] expected =
            [
                .. rows
                    .Where(row => followUp is null
                        ? row.Groups["followUp"].Value.Trim() != NoFollowUp
                        : row.Groups["followUp"].Value.Trim() == followUp)
                    .Select(row => "OPEN-" + row.Groups["number"].Value),
            ];

            Cardinal(stated.Groups["word"].Value).ShouldBe(
                expected.Length,
                $"{Record} §4.2 says '{stated.Groups["word"].Value}' where its own table gives "
                    + $"{expected.Length} rows in class '{followUp ?? "any"}'. The number and the "
                    + "table have to agree, and the table is the one audited against the tree.");

            string[] listed = [.. OpenReference.Matches(stated.Groups["rows"].Value).Select(match => match.Value)];

            listed.ShouldBe(
                expected,
                $"{Record} §4.2 enumerates [{string.Join(", ", listed)}] for class "
                    + $"'{followUp ?? "any"}' where its table gives "
                    + $"[{string.Join(", ", expected)}].");
        }
    }

    [Fact(Skip = Unpublished)]
    public void OPEN_7s_follow_up_class_is_read_off_the_designator_cells_the_opening_workbooks_carry()
    {
        // §4.2's OPEN-7 cell is the one row whose class turned on what a workbook's CELLS carry
        // rather than on a directory or a ledger verdict, and the second draft of that cell stated
        // the fact wrong — "each at an AM and a PM hour", where the lowercase spelling, the row's
        // whole subject, has one cell, at a PM hour. The sixth fact could not see it: it derives the
        // cardinals FROM the Follow-up column, so a wrong class is copied into the counts rather
        // than caught by them. This reads the designator cells out of the committed bytes of every
        // NUM workbook the ledger says Excel opens — a refusal cannot be printed however many
        // designators it carries, which is OPEN-8's own lesson — and holds the class to them.
        Dictionary<string, SortedSet<string>> halves = DesignatorSpellings.ToDictionary(
            static spelling => spelling,
            static _ => new SortedSet<string>(StringComparer.Ordinal),
            StringComparer.Ordinal);
        List<string> found = [];
        int resolved = 0;

        foreach ((string id, string verdict) in Verdicts().OrderBy(static entry => entry.Key, StringComparer.Ordinal))
        {
            if (!string.Equals(verdict, Opens, StringComparison.Ordinal))
            {
                continue;
            }

            (int read, List<DesignatorCell> designators) = DesignatorCells(id);
            resolved += read;

            foreach (DesignatorCell cell in designators)
            {
                halves[cell.Spelling].Add(cell.Half);
                found.Add($"{id} {cell.Cell} `{cell.Code}` on {cell.Serial} → {cell.Half}");
            }
        }

        // Read before it is used, as every table in this class is. The guard is on cells the reader
        // RESOLVED to a code, not on designators found: "nothing carried" is itself one of the three
        // classes below, so an empty designator list is a fact about the fixtures, and only a reader
        // that joins no cell to any code at all is a broken one.
        resolved.ShouldBeGreaterThan(
            0,
            "this reader resolved no numeric cell of any NUM workbook the ledger records as opening to "
                + "a format code; the fixtures carry hundreds, so the reader is broken and the class "
                + "below would be decided by a parser defect rather than by the bytes.");

        string carried = string.Join("; ", DesignatorSpellings.Select(spelling =>
            $"{spelling}: {(halves[spelling].Count == 0 ? "no cell" : string.Join(" and ", halves[spelling]))}"));

        // The table's own vocabulary, decided by the bytes: every spelling at both hours is a row
        // whose task can run as written; anything carried at all is a workbook one cell short of
        // that; nothing carried is a workbook that does not exist.
        string expected = halves.Values.All(static hours => hours.Count == 2) ? NoFollowUp
            : halves.Values.Any(static hours => hours.Count > 0) ? Variant
            : NewWorkbook;

        AuditFollowUp("7").ShouldBe(
            expected,
            $"OPEN-7's follow-up cell should read '{expected}': in the NUM workbooks {Ledger} records "
                + $"as opening, the designator spellings sit at — {carried}. Cells: "
                + $"{string.Join(", ", found)}. A class that disagreed with the bytes was this "
                + "table's second defect. If the lowercase spelling has gained its AM cell the row is "
                + "'none', and the cardinals under the table, §3.6, §5 and RE-925's scope move with "
                + "it; if it has not, the row is 'variant' whatever a README says the fixture carries.");
    }

    [Fact]
    public void The_reader_behind_OPEN_7s_class_reads_NUM_date_tokens_designator_cells_as_the_bytes_have_them()
    {
        // The fact above decides OPEN-7's class from what DesignatorCells reads, and since
        // NUM/ampm-case landed the committed tree reaches the 'none' branch: all four spellings at
        // both halves, across the workbooks the ledger records as opening. A reader that LOSES a
        // cell reddens that fact rather than passing it — 'variant' would not match the table's
        // 'none' — but it reddens it with the wrong reason, and a reader that finds a half no cell
        // carries keeps 'none' true for a cell that is not there. Either way the class is then a
        // coincidence, so the reader's output is held here, cell by cell, to the workbook the
        // audit names —
        // the code joined through cellXfs, the serial, the spelling and the half — with the
        // expectation read from the committed bytes rather than from the audit's prose. The prose
        // names A24–A30 and is right about them; A2 is §18 row 26's `m/d/yy h:mm AM/PM`, a
        // designator cell at a PM hour outside that range, which moves no half.
        const string id = "NUM/date-tokens";

        string[] expected =
        [
            "A2 `m/d/yy h:mm AM/PM` on 44927.75 → AM/PM PM",
            "A24 `h:mm AM/PM` on 44927 → AM/PM AM",
            "A25 `h:mm AM/PM` on 44927.5 → AM/PM PM",
            "A26 `hh:mm A/P` on 44927.25 → A/P AM",
            "A27 `hh:mm A/P` on 44927.75 → A/P PM",
            "A28 `hh:mm a/p` on 44927.25 → a/p AM",
            "A29 `hh:mm a/p` on 44927.75 → a/p PM",
            "A30 `h:mm am/pm` on 44927.75 → am/pm PM",
        ];

        (int read, List<DesignatorCell> designators) = DesignatorCells(id);

        // Every case in the fixture's own ledger is a numeric cell wearing a custom code, so the
        // reader has to resolve exactly that many — a sheet part skipped, or a cell whose xf points
        // at a code the styles part does not declare, shows here before it can hide a designator.
        read.ShouldBe(
            ExpectedStrings.Load(id).Cases.Length,
            $"the reader resolved {read} numeric cells of {id} to a format code where its "
                + $"{ExpectedStrings.FileName} has one case per cell.");

        string[] found = [.. designators.Select(Describe)];

        found.ShouldBe(
            expected,
            $"the designator cells the reader finds in {id} are not the ones its bytes carry. "
                + "OPEN-7's class is read off this list, and 'variant' is what it reads whether "
                + "the halves are right or every cell is PM — this is the fact that says they are "
                + "right.");

        // The serial is parsed out of XML text and the half is decided on its day fraction, so
        // the reader is run once more under a comma-decimal ambient culture and held to the same
        // list. A parse that lost its provider would read 44927.75 as something else — or throw —
        // here and nowhere else, since every other comparison in this class is ordinal.
        (int hostileRead, List<DesignatorCell> hostileDesignators) =
            HostileCultures.InCommaDecimalCulture(() => DesignatorCells(id));
        string[] hostileFound = [.. hostileDesignators.Select(Describe)];

        hostileRead.ShouldBe(
            read,
            $"under a comma-decimal ambient culture the reader resolved {hostileRead} cells of {id} "
                + $"where the reading above resolved {read}.");

        hostileFound.ShouldBe(
            expected,
            $"under a comma-decimal ambient culture the reader reads {id} differently from the "
                + "reading above, so a serial or a half depends on the host.");

        // And the reading a workbook with no designator gets: cells resolved, nothing found — the
        // 'new workbook' class's own evidence, told apart from a reader that sees nothing, which is
        // the distinction the vacuity guard above rests on. NUM/fractions is the control because
        // every code it carries has a slash beside a placeholder, the nearest thing a NUM fixture
        // has to a false `a/p`.
        (int controlRead, List<DesignatorCell> control) = DesignatorCells("NUM/fractions");

        controlRead.ShouldBeGreaterThan(0, "the reader resolved no cell of NUM/fractions to a code.");

        control.ShouldBeEmpty(
            "NUM/fractions carries no designator, but the reader found "
                + $"{string.Join(", ", control.Select(Describe))}.");
    }

    [Fact(Skip = Unpublished)]
    public void The_probe_index_names_every_record_that_measures_nothing_and_counts_them_right()
    {
        // tools/oracle-probe/README.md is the index of what has been measured, and since this front
        // it also says which records measured nothing — by count and by link. That is a statement a
        // sibling front falsifies without touching this branch: RE-369's refusal of §18's battery
        // pass landed on main while RE-128 was under test, and it landed without indexing itself.
        // So the count and the links are held to the directory, not to the two records that were
        // true when the sentence was written.
        string[] refusals = [.. Directory.EnumerateFiles(RepoPaths.File(Records), "*.md")
            .Where(static path => File.ReadLines(path).First().Contains(RefusalTitle, StringComparison.Ordinal))
            .Select(static path => Path.GetFileName(path))
            .Order(StringComparer.Ordinal)];

        // Read before it is used: this record's own heading spells the marker, so a reader that
        // finds no refusal record is a broken reader rather than a directory with none.
        refusals.ShouldContain(
            Path.GetFileName(Record),
            $"{Record}'s heading no longer carries '{RefusalTitle}', so the refusal records cannot be "
                + "told from the measurements by their headings any more.");

        string index = RepoPaths.Text(ProbeIndex);

        foreach (string refusal in refusals)
        {
            index.ShouldContain(
                $"{Records}/{refusal}",
                Case.Sensitive,
                $"{ProbeIndex} is the index of what has been measured, and {Records}/{refusal} "
                    + "measured nothing without being listed there — a reader of the index cannot "
                    + "learn that the rows it refused are refused rather than unmeasured. Link it "
                    + "beside the other refusals and restate their count.");
        }

        Match stated = IndexedRefusalCount.Match(WhitespaceRun.Replace(index, " "));

        stated.Success.ShouldBeTrue(
            $"{ProbeIndex} no longer says how many of its records measure nothing in the form this "
                + $"test reads it back — pattern: {IndexedRefusalCount}");

        Cardinal(stated.Groups["word"].Value).ShouldBe(
            refusals.Length,
            $"{ProbeIndex} says '{stated.Groups["word"].Value}' records here measure nothing where "
                + $"{Records} holds {refusals.Length}: {string.Join(", ", refusals)}.");

        // This record was written while RE-369's record was on a branch, says so, and tells whoever
        // lands second to reconcile the two. Once the sibling is in the directory the record may not
        // keep calling it unmerged. Collapsed first, as the cardinals are: one of the three spellings
        // is broken across a line in the record as written, and against the raw text that assertion
        // was a guard that could not fire.
        if (refusals.Contains(Sibling, StringComparer.Ordinal))
        {
            string record = WhitespaceRun.Replace(RepoPaths.Text(Record), " ");

            foreach (string spelling in UnmergedSpellings)
            {
                record.ShouldNotContain(
                    spelling,
                    Case.Sensitive,
                    $"{Record} still says '{spelling}' of RE-369's {Sibling}, which is now in "
                        + $"{Records} beside it. Reconcile the two records' §1s as this record's own "
                        + "introduction asks, and restate §2's table row for RE-369 as merged.");
            }
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_records_count_of_fronts_the_edge_released_is_read_off_its_own_table()
    {
        // §2's finding is a count: the dependency edge has released this many fronts into a tree
        // with no rig. The record spells that count three times in prose — "now four times" in the
        // introduction and in §2's heading, "three more fronts" beside it — and lists the fronts in
        // a table under the heading. When the sibling merged, the table gained a row and all three
        // words were moved by hand. The next refusal record's author appends a row and moves them
        // again, or does not; nothing else reads them, and this record has already carried a heading
        // cardinal its own enumeration contradicted once (§4's "five"). So the words are held to the
        // table, and the table is held to the shape this test can count.
        string[] lines = RepoPaths.Lines(Record);

        int header = Array.FindIndex(lines, static line =>
            string.Equals(line.Trim(), DispatchTableHeader, StringComparison.Ordinal));

        header.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Record} §2 no longer carries the table headed '{DispatchTableHeader}', which is what "
                + "its count of released fronts is read off.");

        // The header, its separator, then rows until the first non-table line.
        string[] rows = [.. lines.Skip(header + 2).TakeWhile(static line => line.StartsWith('|'))];

        foreach (string row in rows)
        {
            DispatchedFront.IsMatch(row).ShouldBeTrue(
                $"{Record} §2's table has a row this test cannot count as a released front: "
                    + $"'{Truncate(row)}'. Every row is a date, then 'RE-n, behind RE-m'.");
        }

        string[] fronts = [.. rows.Select(static row => DispatchedFront.Match(row).Groups["front"].Value)];

        // Read before it is used: this front is one of the released ones and its row says so, so
        // a table without it is a table this test parsed wrong rather than a shorter history.
        fronts.ShouldContain(
            "RE-128",
            $"{Record} §2's table does not list RE-128 among the fronts the edge released; it "
                + $"parsed as [{string.Join(", ", fronts)}].");

        string[] dates = [.. rows.Select(static row => DispatchedFront.Match(row).Groups["date"].Value)];

        string[] ordered = [.. dates.Order(StringComparer.Ordinal)];

        dates.ShouldBe(
            ordered,
            $"{Record} §2's table is in dispatch order, and its dates read "
                + $"[{string.Join(", ", dates)}].");

        string prose = WhitespaceRun.Replace(RepoPaths.Text(Record), " ");

        MatchCollection times = TimesReleased.Matches(prose);

        times.Count.ShouldBeGreaterThan(
            0,
            $"{Record} no longer says how many times the edge has released a front early in the "
                + $"form this test reads it back — pattern: {TimesReleased}");

        foreach (Match stated in times)
        {
            Cardinal(stated.Groups["word"].Value).ShouldBe(
                rows.Length,
                $"{Record} says the edge has done this '{stated.Groups["word"].Value}' times where "
                    + $"its own §2 table lists {rows.Length} fronts: {string.Join(", ", fronts)}. "
                    + "The word and the table have to agree, in the introduction and in §2's heading "
                    + "both.");
        }

        Match since = FrontsReleasedSince.Match(prose);

        since.Success.ShouldBeTrue(
            $"{Record} no longer says how many fronts the mechanism has released since it was "
                + $"installed in the form this test reads it back — pattern: {FrontsReleasedSince}");

        Cardinal(since.Groups["word"].Value).ShouldBe(
            rows.Length - 1,
            $"{Record} says the mechanism has since released '{since.Groups["word"].Value}' more "
                + $"fronts where its §2 table lists {rows.Length}, the first of them {fronts[0]}'s "
                + "own — the front whose ruling installed the mechanism, so every later row is one "
                + "it released.");
    }

    // ---- helpers ----

    /// <summary>The whole Open-decisions line for one row number.</summary>
    private static string Row(string number)
    {
        string[] rows = [.. RepoPaths.Lines(Fs02)
            .Where(line => OpenLine.Match(line) is { Success: true } match
                && string.Equals(match.Groups["number"].Value, number, StringComparison.Ordinal))];

        return rows.ShouldHaveSingleItem($"FS-02 has no single OPEN-{number} row.");
    }

    /// <summary>
    /// Every NUM workbook's load verdict, keyed by fixture id, from the ledger §4.2 audits against.
    /// </summary>
    private static Dictionary<string, string> Verdicts()
    {
        const string area = "spec/fixtures/";
        const string input = "/" + NumFixtures.InputFileName;

        using var ledger = JsonDocument.Parse(RepoPaths.Text(Ledger));
        Dictionary<string, string> verdicts = new(StringComparer.Ordinal);

        foreach (JsonElement workbook in ledger.RootElement.GetProperty("workbooks").EnumerateArray())
        {
            string path = workbook.GetProperty("path").GetString() ?? string.Empty;

            if (path.StartsWith(area + "NUM/", StringComparison.Ordinal)
                && path.EndsWith(input, StringComparison.Ordinal))
            {
                verdicts[path[area.Length..^input.Length]] =
                    workbook.GetProperty("verdict").GetString() ?? string.Empty;
            }
        }

        return verdicts;
    }

    /// <summary>§4.1's own rows for the inputs it puts in one state.</summary>
    private static IEnumerable<Match> InState(MatchCollection named, string state) =>
        named.Where(input => string.Equals(input.Groups["state"].Value, state, StringComparison.Ordinal));

    /// <summary>The fixture ids §4.1's table puts in one state.</summary>
    private static IEnumerable<string> States(MatchCollection named, string state) =>
        InState(named, state).Select(static input => "NUM/" + input.Groups["id"].Value);

    /// <summary>
    /// §4.2 of the record, which is the only section the audit rows are read out of. §4.4's table
    /// of authored inputs leads with the input and not with <c>OPEN-n</c>, but scoping the reader
    /// is what stops a later five-cell table led by a row number elsewhere in the record from being
    /// counted as a second audit.
    /// </summary>
    private static string AuditSection(string record)
    {
        int start = record.IndexOf("### 4.2 ", StringComparison.Ordinal);
        int end = record.IndexOf("### 4.3 ", StringComparison.Ordinal);

        (start >= 0 && end > start).ShouldBeTrue(
            $"{Record} no longer has a §4.2 followed by a §4.3 for the audit table to be read out of.");

        return record[start..end];
    }

    /// <summary>OPEN-n's <c>Follow-up</c> cell in §4.2's audit table.</summary>
    private static string AuditFollowUp(string number)
    {
        string[] followUps = [.. AuditRow.Matches(AuditSection(RepoPaths.Text(Record)))
            .Where(row => string.Equals(row.Groups["number"].Value, number, StringComparison.Ordinal))
            .Select(static row => row.Groups["followUp"].Value.Trim())];

        return followUps.ShouldHaveSingleItem($"{Record} §4.2 has no single audit row for OPEN-{number}.");
    }

    /// <summary>One designator-bearing numeric cell of a committed NUM workbook.</summary>
    private sealed record DesignatorCell(string Cell, string Code, string Serial, string Spelling, string Half);

    /// <summary>
    /// Every numeric cell of a fixture's <c>input.xlsx</c> whose format code spells one of
    /// <see cref="DesignatorSpellings"/> outside a quoted literal, with the half of the day its
    /// serial falls in — and, beside them, how many numeric cells the reader resolved to a code at
    /// all, which is what tells a workbook with no designator from a reader that sees nothing. Read
    /// from the bytes: the styles part's <c>numFmt</c> codes joined to the cells through
    /// <c>cellXfs</c>, the way any reader of the workbook has to join them. A built-in
    /// <c>numFmtId</c> has no <c>numFmt</c> element and contributes nothing — FS-02 §16 spells every
    /// built-in designator uppercase, so none of them is the lowercase spelling. A negative serial is
    /// skipped: §10.1 rule 1 hash-fills it and no designator is printed.
    /// </summary>
    private static (int Read, List<DesignatorCell> Designators) DesignatorCells(string id)
    {
        List<DesignatorCell> cells = [];
        int read = 0;

        using ZipArchive workbook = ZipFile.OpenRead(RepoPaths.FixtureInput(id));
        XDocument styles = Part(workbook, "xl/styles.xml");

        var codes = styles.Descendants()
            .Where(static element => element.Name.LocalName == "numFmt")
            .ToDictionary(
                static element => AttributeValue(element, "numFmtId"),
                static element => AttributeValue(element, "formatCode"),
                StringComparer.Ordinal);

        string[] xfs = [.. styles.Descendants()
            .Where(static element => element.Name.LocalName == "cellXfs")
            .Elements()
            .Select(static element => AttributeValue(element, "numFmtId"))];

        foreach (ZipArchiveEntry sheet in workbook.Entries.Where(static entry =>
            entry.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal)
                && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using Stream part = sheet.Open();

            foreach (XElement cell in XDocument.Load(part).Descendants().Where(static element => element.Name.LocalName == "c"))
            {
                string type = AttributeValue(cell, "t");
                string style = AttributeValue(cell, "s");
                string? serial = cell.Elements().FirstOrDefault(static element => element.Name.LocalName == "v")?.Value;

                if (type is not ("" or "n") || style.Length == 0 || serial is null)
                {
                    continue;
                }

                int xf = int.Parse(style, CultureInfo.InvariantCulture);
                if (xf >= xfs.Length || !codes.TryGetValue(xfs[xf], out string? code))
                {
                    continue;
                }

                read++;

                double value = double.Parse(serial, CultureInfo.InvariantCulture);
                if (value < 0)
                {
                    continue;
                }

                string bare = QuotedLiteral.Replace(code, string.Empty);
                string half = value - Math.Floor(value) >= 0.5 ? Pm : Am;

                foreach (string spelling in DesignatorSpellings.Where(spelling => bare.Contains(spelling, StringComparison.Ordinal)))
                {
                    cells.Add(new DesignatorCell(AttributeValue(cell, "r"), code, serial, spelling, half));
                }
            }
        }

        return (read, cells);
    }

    /// <summary>A part of a committed workbook, as XML.</summary>
    private static XDocument Part(ZipArchive workbook, string name)
    {
        ZipArchiveEntry entry = workbook.GetEntry(name)
            ?? throw new InvalidOperationException($"The workbook has no '{name}' part to read designators from.");

        using Stream part = entry.Open();
        return XDocument.Load(part);
    }

    /// <summary>An attribute's value, or empty when the element does not carry it.</summary>
    private static string AttributeValue(XElement element, string name) =>
        element.Attribute(name)?.Value ?? string.Empty;

    /// <summary>One designator cell, as the reader's own pin and its messages spell it.</summary>
    private static string Describe(DesignatorCell cell) =>
        $"{cell.Cell} `{cell.Code}` on {cell.Serial} → {cell.Spelling} {cell.Half}";

    /// <summary>The head of a line, for a message that must not carry a whole FS-02 row.</summary>
    private static string Truncate(string line) =>
        line.Length <= 80 ? line : string.Concat(line.AsSpan(0, 80), "…");

    /// <summary>The number a cardinal word spells, or −1 when it spells none.</summary>
    private static int Cardinal(string word) =>
        Array.FindIndex(Cardinals, spelling => string.Equals(spelling, word, StringComparison.OrdinalIgnoreCase));
}
