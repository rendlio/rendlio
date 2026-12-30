using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The FS-02 front's closing audit: FS-02 §18's fifty worked examples read as a <em>ledger</em>
/// rather than one row at a time, the fixture directories that ledger is spread across, and the
/// staging scaffolding that had to be gone before the front could close.
/// </summary>
/// <remarks>
/// <para><b>This file asks the questions a per-row test structurally cannot.</b>
/// <see cref="Fs02WorkedExamplesTests"/> walks the claims — every case carrying a <c>row</c> is
/// checked against the FS row it names, in both directions and through the engine. That is the
/// right shape for "is this claim true" and the wrong shape for "is every row claimed": a theory
/// driven off the claims can only ever run over the rows somebody remembered to claim, so deleting
/// a case deletes its own assertion and the suite stays green. §18's header sentence — "each row
/// becomes a fixture assertion verified against real Excel" — is a statement about all fifty, and
/// the missing half of it is asserted here.</para>
/// <para><b>Five questions, each answered against a document rather than against a list kept
/// here.</b> Does §18 still print the rows this file requires a case for? Is every one of them
/// claimed? Do two cases claiming one row agree? Does each row sit in the fixture FS-02's own
/// Fixtures table gives it? And does that fixture's README record the row, which is the provenance
/// line the oracle export id will later join. A hard-coded row-to-fixture map in this file would be
/// a fourth copy of the mapping and would drift from the FS the first time a row moved; the table
/// in the FS is read instead, and the FS is normative. The first question is the same principle
/// applied to this file's own <see cref="RowCount"/>: a required set stated as a number, and
/// nothing comparing it to the section that decides it, is a ledger that cannot see a row §18
/// gained.</para>
/// <para><b>The rest is the front's closing evidence.</b> Engine-tier determinism over the whole
/// battery (two runs, byte-compared, one of them under a hostile ambient culture), the registry's
/// M1 fixture rule scoped to <c>F-NUM-*</c>, and the audit that no staging stub survives in
/// <c>src/Rendlio.NumberFormats</c> — the throw RE-125 introduced deliberately and this work item
/// owns removing.</para>
/// </remarks>
public sealed class Fs02BatteryAuditTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";
    private const string Registry = "spec/features.yaml";
    private const string Module = "src/Rendlio.NumberFormats";
    private const string Area = "NUM";

    /// <summary>How many numbered rows §18 prints.</summary>
    private const int RowCount = 50;

    /// <summary>How many fixture ids FS-02's Fixtures table ledgers.</summary>
    /// <remarks>
    /// 25 since RE-1154 added §16.4's two regional-profile fixtures. Those two carry no
    /// <c>input.xlsx</c> and no <c>expected-strings.json</c> — they are a profile, a code and a
    /// value, and their READMEs say why a workbook would need an Excel verdict this tree cannot
    /// take — so they are ledgered like every other row and claim no §18 row, which is the arm the
    /// loop below already handles for a fixture whose assertions name none.
    /// </remarks>
    private const int LedgerCount = 25;

    /// <summary>
    /// How many of those take FS-02's second fixture shape — <c>expected.json</c> and no workbook.
    /// </summary>
    /// <remarks>
    /// §16.4's two regional-profile fixtures, and nothing else. Counted rather than named so the
    /// claim is "two of the twenty-five" rather than "these two are allowed": a third appearing
    /// without a decision is what this number is here to catch.
    /// </remarks>
    private const int CodesAndValuesCount = 2;

    /// <summary>How far past a <c>§18</c> reference a README's row run may sit.</summary>
    private const int ReadmeWindow = 140;

    // Unpublished maintainer records: this repository does not carry them, so a test that
    // reads one is skipped with this reason rather than left to fail on a missing file.
    private const string Unpublished =
        "Reads an unpublished maintainer record that this repository does not carry.";

    /// <summary>
    /// The record of RE-369's refused attempt at §18's Excel half — why no row is oracle-verified,
    /// measured rather than argued. Read by
    /// <see cref="The_battery_record_reports_the_oracle_pass_unrun_exactly_while_no_row_cites_an_export_id"/>.
    /// </summary>
    private const string BatteryRecord = "unpublished oracle-probe record FS-02-S18-battery";

    /// <summary>The harness config whose unset FS-13 §2.3 pin is why that record holds no reading.</summary>
    private const string HarnessConfig = "spec/harness-config.yaml";

    /// <summary>
    /// The load-verdict ledger <c>tools/fixture-verdicts</c> owns: one row per committed workbook,
    /// carrying what desktop Excel did with those exact bytes.
    /// </summary>
    private const string VerdictLedger = "spec/excel-verdicts.json";

    /// <summary>The ledger verdict of a workbook Excel loads.</summary>
    private const string Opens = "opens";

    /// <summary>
    /// The ledger verdict of the one §18 carrier Excel will not load — seven of the fifteen error
    /// kinds FS-02 §13 requires (§13's requirement being "the full FS-01 §4.3 list") are literals it
    /// refuses from a cached <c>t="e"</c> cell, and that fixture carries them on purpose. The
    /// ledger's own <c>evidence</c> field is where that reads from, and
    /// the unpublished oracle-probe record FS-02-num-fixture-load §9.2 is the probe behind it.
    /// </summary>
    private const string RefusedVerdict = "refuses-by-design";

    /// <summary>The fixture carrying <see cref="RefusedVerdict"/>, named by the record's §8.4.</summary>
    private const string RefusedCarrier = "NUM/bool-error";

    /// <summary>The §18 rows <see cref="RefusedCarrier"/> carries, and so the ones it cannot answer.</summary>
    private static readonly int[] RefusedCarrierRows = [45, 46];

    /// <summary>
    /// The banner <see cref="BatteryRecord"/> carries while no §18 row has been read on the rig.
    /// Its presence is a claim about the battery, not a decoration.
    /// </summary>
    private const string UnrunBanner = "Status: not run";

    /// <summary>
    /// An oracle export id, as FS-13 §2.2 rule 3 keys a sidecar: the corpus id
    /// <c>CorpusValidator.IsWellFormedId</c> accepts — <c>PUB-</c> or <c>CNF-</c> and exactly four
    /// ASCII digits. Stated here rather than reached for across the harness seam, and controlled by
    /// <see cref="The_export_id_pattern_matches_a_corpus_id_and_nothing_looser"/> so that a guard
    /// which finds nothing cannot be a guard which can find nothing.
    /// </summary>
    private static readonly Regex ExportId = new(@"\b(?:PUB|CNF)-[0-9]{4}\b", RegexOptions.None);

    /// <summary>
    /// A row of the record's §8.1 staging table: the throwaway corpus id a fixture was copied to for
    /// the 2026-12-02 attempt, the fixture, the §18 rows it claims, and the SHA-256 of the bytes
    /// that were staged.
    /// </summary>
    /// <remarks>
    /// The ids in that table are a mechanism and not a provenance line — they name entries of a
    /// scratch tree that was deleted — which is why they are read from the record and never from a
    /// fixture README. <see cref="An_export_id_with_no_S18_reference_near_it_is_not_a_citation"/>
    /// draws the same boundary from the other side.
    /// </remarks>
    private static readonly Regex StagedInput = new(
        @"^\|\s*`(?<staged>(?:PUB|CNF)-[0-9]{4})`\s*\|\s*`(?<fixture>NUM/[a-z0-9-]+)`\s*\|"
            + @"\s*(?<rows>[0-9]{1,2}(?:\s*,\s*[0-9]{1,2})*)\s*\|\s*`(?<sha>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    /// <summary>
    /// The three fixture-set cardinals §8.1 states in prose, matched over whitespace-collapsed text
    /// because the record is hard-wrapped and two of the three sit across a line break.
    /// </summary>
    private static readonly Regex StagedCardinals = new(
        @"Fixtures table has \*\*(?<table>[a-z-]+)\*\* rows.*?"
            + @"\*\*(?<workbooks>[a-z-]+)\*\* of those are workbook fixtures.*?"
            + @"\*\*(?<claiming>[a-z-]+)\*\* claim one",
        RegexOptions.Singleline);

    /// <summary>A run of whitespace, for reading a hard-wrapped sentence as one line.</summary>
    private static readonly Regex WhitespaceRun = new(@"\s+", RegexOptions.None);

    /// <summary>
    /// A case's cell binding, as <see cref="ExpectedStringsCase.Cell"/> spells it — the form §8.1's
    /// closing sentence and §8.4 point 3's opening clause both describe.
    /// </summary>
    private static readonly Regex BoundCell = new(@"^Sheet1!A(?<sheetRow>[0-9]+)$", RegexOptions.None);

    /// <summary>The span of sheet rows §8.1 says the claimed cells occupy.</summary>
    private static readonly Regex BoundRowSpan = new(
        @"claimed cell is in `Sheet1` column A, at row (?<from>[0-9]+) to (?<to>[0-9]+) of the sheet",
        RegexOptions.None);

    /// <summary>§8.4 point 3's blank row — the one whose expectation prints nothing.</summary>
    private static readonly Regex BlankRowClaim =
        new(@"row (?<row>[0-9]+) prints the empty string", RegexOptions.None);

    /// <summary>§8.4 point 3's two hash-fill rows.</summary>
    private static readonly Regex HashFillRowsClaim =
        new(@"Rows (?<first>[0-9]+) and (?<second>[0-9]+) expect hash fill", RegexOptions.None);

    /// <summary>
    /// §8.4 point 3's longest expectation, with the row that carries it and the length the record
    /// counts for it. Read out rather than restated, so the string and its count are the record's.
    /// </summary>
    private static readonly Regex LongestExpectationClaim = new(
        @"row (?<row>[0-9]+)'s `(?<text>[^`]+)` is (?<chars>[0-9]+) characters",
        RegexOptions.None);

    /// <summary>
    /// §8.4 point 3's column-width sentence, whole: both cardinals, the one carrier that sets a
    /// width and the width it sets. Matched over whitespace-collapsed text because it is
    /// hard-wrapped between the first cardinal and the second.
    /// </summary>
    private static readonly Regex ColumnWidthClaim = new(
        @"default width in (?<default>[a-z-]+) of the (?<total>[a-z-]+) workbooks "
            + @"\(only `(?<carrier>NUM/[a-z0-9-]+)` sets one, `width=""(?<width>[0-9.]+)""`\)",
        RegexOptions.None);

    /// <summary>
    /// §8.4 point 2's error-kind cardinals and the literals it lists: how many of the kinds FS-02
    /// §13 requires are ones this Excel will not load, out of how many §13 requires in all, and
    /// which they are. Matched over whitespace-collapsed text because the sentence is hard-wrapped
    /// four times between the first cardinal and the closing parenthesis.
    /// </summary>
    private static readonly Regex RefusedKindsClaim = new(
        @"\*\*(?<refused>[a-z-]+) of the (?<kinds>[a-z-]+)\*\* error kinds \*\*FS-02 §13\*\* "
            + @"requires.*?cached `t=""e""` cell \((?<literals>[^)]*)\)",
        RegexOptions.Singleline);

    /// <summary>
    /// The same two cardinals where <see cref="VerdictLedger"/>'s <c>evidence</c> field states them,
    /// which is the source §8.4 point 2 transcribes. Unmarked there: a JSON string carries neither
    /// the record's bold nor its backticks.
    /// </summary>
    private static readonly Regex LedgerKindsClaim = new(
        @"(?<refused>[a-z-]+) of the (?<kinds>[a-z-]+) error kinds FS-02 §13 requires",
        RegexOptions.None);

    /// <summary>
    /// §8.4 point 2's four set cardinals: the §18 rows the ruled route reaches, the rows it does
    /// not, the carriers Excel opens, and the number of times an export would start Excel.
    /// </summary>
    private static readonly Regex RefusedReachClaim = new(
        @"(?<reachable>[0-9]+) of the (?<total>[a-z-]+) rows are reachable by the route of §4\.1 "
            + @"and \*\*(?<unreachable>[a-z-]+) are not\*\*.*?"
            + @"The other (?<opening>[a-z-]+) fixtures are `opens`.*?"
            + @"Excel has been started (?<starts>[a-z-]+) times",
        RegexOptions.Singleline);

    /// <summary>
    /// §8.4 point 2's headline sentence, which restates two of <see cref="RefusedReachClaim"/>'s
    /// cardinals in words before the paragraph argues for them.
    /// </summary>
    /// <remarks>
    /// Its count is capitalised because it opens the sentence, so it is lower-cased before
    /// <see cref="Cardinal"/>, which matches its spellings exactly.
    /// </remarks>
    private static readonly Regex RefusedHeadlineClaim = new(
        @"\*\*(?<unreachable>[A-Za-z-]+) of the (?<total>[a-z-]+) rows have no Excel-readable carrier",
        RegexOptions.None);

    /// <summary>An Excel error literal as FS-02 §13 and the record both spell one: backtick-quoted.</summary>
    /// <remarks>
    /// The terminator is optional because two of §13's fourteen carry none — <c>#N/A</c> and
    /// <c>#GETTING_DATA</c> — and a pattern that required one would silently count twelve.
    /// </remarks>
    private static readonly Regex ErrorLiteral =
        new(@"`(?<literal>#[A-Z0-9_/]+[!?]?)`", RegexOptions.None);

    /// <summary>The same literal where the ledger's evidence field states it, without backticks.</summary>
    private static readonly Regex BareErrorLiteral = new(@"#[A-Z0-9_/]+[!?]", RegexOptions.None);

    /// <summary>The cardinals below twenty, by value.</summary>
    private static readonly string[] SmallCardinals =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen",
        "nineteen",
    ];

    /// <summary>The tens, indexed by their tens digit; the first two slots have no spelling.</summary>
    private static readonly string[] TensCardinals =
        ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    /// <summary>
    /// A row of FS-02's Fixtures table: <c>| NUM/name | ids | key assertions |</c>. The same anchor
    /// <see cref="Fs02SeamContractTests"/> uses, extended to capture the third cell — which is where
    /// the table says which §18 rows the fixture carries.
    /// </summary>
    private static readonly Regex FixtureRow = new(
        @"^\|\s*(?<fixture>NUM/[a-z0-9-]+)\s*\|(?<ids>[^|]*)\|(?<assertions>.*)$",
        RegexOptions.Multiline);

    /// <summary>
    /// A numbered row of §18's own table: <c>| 17 | 12200000 | `0.00E+00` | `1.22E+07` |</c>. Its
    /// header row (<c>| # | Value | …</c>) and its separator (<c>|---|---|---|---|</c>) do not
    /// match, and §18 prints no other table.
    /// </summary>
    private static readonly Regex WorkedExampleRow = new(
        @"^\|\s*(?<row>\d{1,3})\s*\|",
        RegexOptions.Multiline);

    /// <summary>
    /// A run of §18 row numbers in prose: <c>row 42</c>, <c>rows 13–14</c>, <c>rows 25–26, 28–31 and
    /// 35</c>, <c>rows 7–9, 24, 47</c>, and the bolded and dashed spellings the fixture READMEs use
    /// (<c>§18 **row 13**</c>, <c>§18's date rows — 25, 26, …</c>).
    /// </summary>
    /// <remarks>
    /// The leading <c>\b</c> is load-bearing in the false-<em>pass</em> direction. Without it
    /// <c>narrow 24</c>, <c>throw 12</c> and <c>arrow 5</c> all read as row claims, and in
    /// <see cref="Every_fixture_that_claims_S18_rows_records_them_in_its_README"/> that means a
    /// README which never records row N still satisfies the test whenever some unrelated word ending
    /// in "row" happens to precede N inside the window. No README relied on that when the boundary
    /// was added — every claiming fixture passed under both forms — so this closes a latent hole
    /// rather than a live one, which is the only time it is cheap to close.
    /// </remarks>
    private static readonly Regex RowRun = new(
        @"\brows?\s*\*{0,2}\s*(?:[—:–-]\s*)?(?<run>(?:\d{1,2}\s*(?:[–,]|and|\*|\s)\s*)*\d{1,2})",
        RegexOptions.None);

    /// <summary>One number or inclusive range inside a <see cref="RowRun"/>.</summary>
    private static readonly Regex RowSpan = new(
        @"(?<from>\d{1,2})\s*–\s*(?<to>\d{1,2})|(?<one>\d{1,2})",
        RegexOptions.None);

    /// <summary>A flow-mapping entry of <c>spec/features.yaml</c> in the NUM area.</summary>
    private static readonly Regex NumFeature = new(
        @"^\s*-\s*\{\s*id:\s*(?<id>F-NUM-[a-z0-9-]+)\s*,(?<rest>[^}]*)\}",
        RegexOptions.Multiline);

    /// <summary>A registry entry's milestone cell.</summary>
    private static readonly Regex Milestone = new(
        @"milestone:\s*(?<milestone>[A-Za-z0-9]+)",
        RegexOptions.None);

    /// <summary>A registry entry's <c>fixtures:</c> list.</summary>
    private static readonly Regex FixtureList = new(
        @"fixtures:\s*\[(?<list>[^\]]*)\]",
        RegexOptions.None);

    /// <summary>Every fixture case that claims a §18 row.</summary>
    private static IReadOnlyList<RowClaim> Claims { get; } = ReadClaims();

    // ---- The ledger: all fifty rows, once each, in the right fixture ----

    [Fact]
    public void S18_prints_exactly_the_rows_this_audit_requires_a_case_for()
    {
        // What the fifty in RowCount is, checked against the section that decides it. Every other
        // count in this file is read off a document or held against one — LedgerCount against the
        // number of rows the Fixtures table actually has, the F-NUM total against a second and
        // deliberately different pattern — and RowCount was the one exception, a constant standing
        // for a document nothing compared it to.
        //
        // That gap is a false pass in the direction this whole file exists to close.
        // Every_S18_row_is_claimed_by_a_fixture_case compares the claimed set against 1..RowCount,
        // so a fifty-FIRST row landing in §18 with no fixture case behind it fails nothing: the
        // claimed set is still exactly 1..50, the ledger reads green, and the front carries a row
        // of fixture debt that says it carries none. A row DELETED from §18 is the same shape from
        // the other side — its orphaned case keeps claiming a row the FS no longer prints.
        // Fs02WorkedExamplesTests cannot see either one: it walks the claims, and neither a row
        // nobody claimed nor a row that stopped existing is a claim.
        //
        // Written as the whole sequence rather than a count so it also states what the numbering
        // is: 1..RowCount, ascending, no gap and no number printed twice. §18's rows are addressed
        // by number in fixture READMEs, in the Fixtures table's Key-assertions cells and in the
        // `row` field of every expected-strings case, so a duplicate or a skipped number would put
        // two different examples behind one address.
        int[] printed =
        [
            .. WorkedExampleRow.Matches(Section("## 18. Worked examples", "## Feature registry entries"))
                .Select(static row => int.Parse(row.Groups["row"].Value, CultureInfo.InvariantCulture)),
        ];

        printed.ShouldBe(
            [.. Enumerable.Range(1, RowCount)],
            customMessage: $"FS-02 §18 prints {printed.Length} numbered rows and this audit requires "
                + $"a fixture case for {RowCount}. §18 is normative and this file is not: bring "
                + "RowCount to what the FS prints, and the rows it gained then have to be claimed "
                + $"by a fixture case before {nameof(Every_S18_row_is_claimed_by_a_fixture_case)} "
                + "goes green again.");
    }

    [Fact]
    public void Every_S18_row_is_claimed_by_a_fixture_case()
    {
        // The direction Fs02WorkedExamplesTests cannot assert. Rows are reported as a set rather
        // than one Fact per row so a gap names every missing row at once — a front that lands its
        // fixtures out of order wants the whole remaining list, not the lowest one.
        int[] claimed = [.. Claims.Select(static claim => claim.Row).Distinct().Order()];

        claimed.ShouldBe(
            [.. Enumerable.Range(1, RowCount)],
            customMessage: "FS-02 §18 says each of its rows becomes a fixture assertion. "
                + $"{Describe([.. Enumerable.Range(1, RowCount).Except(claimed)])} are claimed by no "
                + "NUM fixture case. Fill a gap by adding the case to the thematic fixture FS-02's "
                + "Fixtures table already gives the row — not by a new fixture directory.");
    }

    [Fact]
    public void No_two_cases_claim_one_S18_row_with_conflicting_content()
    {
        // Duplicates are legitimate — the same row can be worth asserting under two date systems, or
        // from a workbook that reaches it a second way — but two cases that claim one row and
        // disagree about what it says mean one of them is asserting something §18 does not. Both
        // would have to be wrong about the FS in the same direction for Fs02WorkedExamplesTests to
        // miss it; this states the invariant directly, so a conflict is diagnosed as a conflict
        // rather than as two unrelated row failures.
        foreach (IGrouping<int, RowClaim> row in Claims.GroupBy(static claim => claim.Row))
        {
            string[] distinct =
            [
                .. row.Select(static claim => claim.Content)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];

            distinct.Length.ShouldBe(
                1,
                customMessage: FormattableString.Invariant($"§18 row {row.Key} is claimed by ")
                    + string.Join(", ", row.Select(static claim => claim.Where))
                    + ", and those cases state different (value, format code, expectation) triples:"
                    + Environment.NewLine
                    + string.Join(Environment.NewLine, distinct));
        }

        // Non-vacuity: the grouping has to have found the whole battery, or a Claims that silently
        // read nothing would satisfy every group above by having none.
        Claims.Select(static claim => claim.Row).Distinct().Count().ShouldBe(RowCount);
    }

    [Fact]
    public void Each_fixture_claims_exactly_the_S18_rows_FS02s_Fixtures_table_gives_it()
    {
        // Placement, read off the FS rather than off a map kept here. The Key-assertions cell opens
        // with the rows the fixture carries — "rows 10–12; empty-section hiding; …" — so the run is
        // taken from the head of the cell and stops at the first `;` or em-dash. That boundary is
        // what keeps NUM/date-tokens right: its cell continues "— row 27 is NUM/locale-lcid's,
        // because its [$-407] is a §15 modifier and not a date token", and a reader that swallowed
        // the whole cell would credit it with a row the FS explicitly gives away.
        var claimed = Claims
            .GroupBy(static claim => claim.Fixture, StringComparer.Ordinal)
            .ToDictionary(
                static group => group.Key,
                static group => group.Select(static claim => claim.Row).Distinct().Order().ToArray(),
                StringComparer.Ordinal);

        var declared = new Dictionary<string, int[]>(StringComparer.Ordinal);
        foreach (Match row in FixtureRow.Matches(Section("## Fixtures", "## Traceability")))
        {
            declared[row.Groups["fixture"].Value] = Rows(Head(row.Groups["assertions"].Value));
        }

        declared.Count.ShouldBe(LedgerCount, "rows of FS-02's Fixtures table this reader matched.");

        foreach ((string fixture, int[] rows) in declared.OrderBy(static entry => entry.Key, StringComparer.Ordinal))
        {
            claimed.GetValueOrDefault(fixture, []).ShouldBe(
                rows,
                customMessage: $"FS-02's Fixtures table gives {fixture} §18 {Describe(rows)}, and its "
                    + $"expected-strings.json claims {Describe(claimed.GetValueOrDefault(fixture, []))}. "
                    + "A row is either in the wrong thematic fixture or the table moved without the "
                    + "case following it.");
        }

        // And no fixture claims rows while sitting outside the table, which the loop cannot see.
        claimed.Keys.ShouldBeSubsetOf(declared.Keys);
    }

    [Fact]
    public void Every_fixture_that_claims_S18_rows_records_them_in_its_README()
    {
        // The provenance line the front owes each row — "FS-02 §18 row N" — which the oracle export
        // id joins once the FS-13 rig lands and the battery is verified against real Excel. Asserted
        // against the README rather than merely written into it, because a provenance convention
        // nothing enforces is one the next fixture quietly skips. The prose is deliberately not
        // pinned to one spelling: the READMEs say "§18 row 1", "§18 **row 13**", "§18's date rows —
        // 25, 26, …" and "rows 32, 33 and 36", and all four record the same fact. What is required
        // is that the number appears beside a §18 reference.
        foreach (IGrouping<string, RowClaim> fixture in Claims.GroupBy(static claim => claim.Fixture, StringComparer.Ordinal))
        {
            string readme = RepoPaths.Text($"spec/fixtures/{fixture.Key}/README.md");
            var recorded = new HashSet<int>();
            foreach (Match reference in Regex.Matches(readme, "§18"))
            {
                int from = reference.Index;
                int to = Math.Min(readme.Length, from + ReadmeWindow);
                recorded.UnionWith(Rows(readme[from..to]));
            }

            int[] missing = [.. fixture.Select(static claim => claim.Row).Distinct().Except(recorded).Order()];

            missing.ShouldBeEmpty(
                $"spec/fixtures/{fixture.Key}/README.md records no provenance line for §18 "
                + $"{Describe(missing)}, which its expected-strings.json claims.");
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_battery_record_reports_the_oracle_pass_unrun_exactly_while_no_row_cites_an_export_id()
    {
        // The other half of the provenance line above, and the half §18's header sentence is really
        // about: "verified against real Excel". RE-369's dispatch pre-check found the FS-13 rig
        // uncommissioned — docs/ops/oracle-rig.md's registration record was blank in every row,
        // HarnessConfig pinned no build, and `oracle-runner plan` exited 2 instead of producing a
        // queue — so no row was oracle-verified and no export id existed to record. BatteryRecord
        // is that refusal written down. RE-1143 registered the rig on 2026-11-27 and none of that
        // reached §18: the battery pass is still unrun, which is why this assertion still holds.
        //
        // The failure this guards is quiet and expensive: an export id appearing beside a row with
        // no reading behind it reads, to every later reader, as fifty rows checked against Excel,
        // and an unpinned answer to a settled-looking row is harder to remove later than an
        // unanswered row is to leave unanswered.
        //
        // Written as an equivalence rather than as "no README cites an id", so the run that finally
        // takes these readings does not have to delete a test: writing the ids and striking the
        // banner is one commit either way round. Doing half of it is what this catches.
        string recordText = RepoPaths.Text(BatteryRecord);

        recordText.Contains("FS-02 §18", StringComparison.Ordinal).ShouldBeTrue(
            $"{BatteryRecord} no longer names the section it records, so it is not the record this "
            + "guard reads. Re-derive both from whatever replaced it.");

        string[] cited = [.. CitedExportIds().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        bool unrun = recordText.Contains(UnrunBanner, StringComparison.Ordinal);

        (cited.Length > 0).ShouldBe(
            !unrun,
            unrun
                ? $"{BatteryRecord} says \"{UnrunBanner}\" while a §18 provenance line already cites "
                    + $"an oracle export id ({string.Join(", ", cited)}). One of the two is wrong: "
                    + "either the battery was read on the rig and the banner should be struck in the "
                    + "same commit that writes the ids, or the id names a sidecar no run produced."
                : $"{BatteryRecord} has dropped its \"{UnrunBanner}\" banner while no §18 provenance "
                    + "line cites an oracle export id. A record with no banner reads as a battery "
                    + "verified against Excel, so the ids go in with it.");

        // And the blocker itself, which no edit to either document can talk past: FS-13 §2.3 keys
        // every oracle.json to the pinned build, so while the harness pins none there is no
        // oracle/<build>-<channelCode>/ tree and no sidecar for an id to name. Asserted in that
        // direction only — a pinned build does not oblige these fifty rows to have been read, and a
        // guard that said so would red main the moment the operator commissions the rig.
        if (PinnedOracleBuild() is null)
        {
            cited.ShouldBeEmpty(
                $"{HarnessConfig} pins no oracle build, so FS-13 §2.3 has no baseline tree and no "
                + "oracle.json sidecar exists to be cited — yet a §18 provenance line names an "
                + $"export id ({string.Join(", ", cited)}). {BatteryRecord} §1 carries the runner's "
                + "refusal verbatim.");
        }
    }

    [Theory]
    [InlineData("PUB-0001", true)]
    [InlineData("CNF-4210", true)]
    [InlineData("PUB-abcd", false)]
    [InlineData("PUB-001", false)]
    [InlineData("PUB-00012", false)]
    [InlineData("NUM/fractions", false)]
    public void The_export_id_pattern_matches_a_corpus_id_and_nothing_looser(string candidate, bool matches) =>
        ExportId.IsMatch(candidate).ShouldBe(matches, candidate);

    [Theory]
    [InlineData(0, false, true)]
    [InlineData(0, true, true)]
    [InlineData(400, false, false)]
    [InlineData(400, true, false)]
    public void The_export_id_scan_reaches_both_sides_of_a_S18_reference(int gap, bool before, bool found)
    {
        // The other half of "a guard which finds nothing cannot be a guard which can find nothing":
        // the pattern above says what an id looks like, and this says where the scan will see one.
        // The `before` rows are the regression pin — the scan was forward-only from the reference, so
        // an id written ahead of the token, which is the more natural way to write the line, was
        // invisible. Synthetic text rather than a README, so no fixture has to carry a fabricated id
        // for this to be asserted.
        string filler = new(' ', gap);
        string text = before
            ? $"Oracle export PUB-0123{filler} covers FS-02 §18 row 19."
            : $"FS-02 §18 row 19 — oracle export {filler}PUB-0123.";

        // The filler has to be a non-word character, and the rows beyond the window are worthless
        // without it. It was 400 `x` characters abutting the id, so `ExportId`'s `\b` anchor had
        // nothing to anchor against and `PUB-0123xxx…` matched nothing anywhere in the string at any
        // width: both far rows asserted "the scan does not reach this" about text in which no scan
        // could reach anything, and deleting the bound outright — `from = 0`, `to = text.Length`,
        // i.e. read the whole README whenever a §18 appears in it — left this class green at 22/22.
        // So the id's findability is asserted before its position, and the window is what is left to
        // decide the answer. Spaces are one way to keep the boundary; this is what makes it the
        // property rather than the literal.
        ExportId.IsMatch(text).ShouldBeTrue(
            $"gap {gap}, id {(before ? "before" : "after")} the reference: the filler must not abut "
            + "the id with word characters, or ExportId's word boundary is destroyed and this row "
            + "asserts nothing about the window.");

        ExportIdsNear(text).Any().ShouldBe(
            found,
            $"gap {gap}, id {(before ? "before" : "after")} the reference: the scan reads "
            + $"{ReadmeWindow} characters each way from a §18 reference, so an id {gap} characters "
            + $"from it is {(found ? "inside" : "outside")} the window.");
    }

    [Fact]
    public void An_export_id_with_no_S18_reference_near_it_is_not_a_citation() =>
        // The scope the window states: what is guarded is §18's provenance line, and a corpus id
        // elsewhere in a README — spec/fixtures/HARNESS/harness-meta-invalid/README.md carries
        // PUB-0001 as its own subject — is that README's own business.
        ExportIdsNear("The intake fixture's own id is PUB-0001, which FS-13 §1.5 keys.").ShouldBeEmpty();

    [Fact(Skip = Unpublished)]
    public void The_records_staging_table_names_exactly_the_fixtures_that_claim_a_S18_row()
    {
        // §8.1 of the record is the list of what the 2026-12-02 attempt put in front of Excel, and
        // it is only worth reading if it is the whole battery. A table that had drifted from the
        // claims — a fixture added to the front and never staged, or a staged fixture whose rows
        // moved — would describe an attempt at some other set of rows while still reading as an
        // attempt at these fifty. Read as a set both ways, and per fixture down to the row numbers,
        // because "sixteen rows" is satisfied by sixteen wrong ones.
        var staged = new SortedDictionary<string, int[]>(StringComparer.Ordinal);

        foreach (Match row in StagedInput.Matches(RepoPaths.Text(BatteryRecord)))
        {
            string fixture = row.Groups["fixture"].Value;

            staged.ContainsKey(fixture).ShouldBeFalse(
                $"{BatteryRecord} §8.1 stages {fixture} twice, so two scratch entries carry one "
                + "fixture's rows and neither row of the table says which.");

            staged[fixture] =
            [
                .. row.Groups["rows"].Value
                    .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Select(static cell => int.Parse(cell, CultureInfo.InvariantCulture))
                    .Order(),
            ];
        }

        var claimed = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        foreach (IGrouping<string, RowClaim> fixture in Claims.GroupBy(static claim => claim.Fixture, StringComparer.Ordinal))
        {
            claimed[fixture.Key] = [.. fixture.Select(static claim => claim.Row).Distinct().Order()];
        }

        staged.Keys.ShouldBe(
            claimed.Keys,
            $"{BatteryRecord} §8.1's staging table and the fixtures whose "
            + $"{ExpectedStrings.FileName} claims a §18 row are different sets.");

        foreach ((string fixture, int[] rows) in claimed)
        {
            staged[fixture].ShouldBe(
                rows,
                $"{BatteryRecord} §8.1 stages {fixture} for §18 "
                + $"{Describe(staged[fixture])}, which is not what it claims.");
        }

        // Non-vacuity: a regex that matched nothing would satisfy every line above against an empty
        // battery, and the count is the one thing §18 itself fixes.
        staged.Values.Sum(static rows => rows.Length).ShouldBe(RowCount, "staged §18 rows.");
    }

    [Fact(Skip = Unpublished)]
    public void The_records_three_fixture_set_cardinals_are_the_trees()
    {
        // §8.1 states three counts in prose — the Fixtures table's rows, the workbook-bearing subset,
        // and the set that claims a §18 row — because a reader who meets only one of them cannot
        // tell which set a sentence is about. Prose cardinals in this tree go stale silently: §3 of
        // the same record said "twenty-three fixture ids" from the day it was written until
        // 2026-12-02, and it stopped being true when RE-1154 added §16.4's two regional-profile rows
        // to the table with nothing anywhere to notice. Three numbers in one paragraph is exactly
        // the shape that earns a gate rather than another proofread.
        //
        // Each is counted off the FS or the tree, never off this file's own constants: a cardinal
        // checked against RowCount or LedgerCount would pass on a tree where the FS and the constant
        // had gone stale together, which is the state this is here to find.
        string[] table = Ledger();
        int workbooks = table.Count(static fixture =>
            File.Exists(Path.Combine(RepoPaths.Fixture(fixture), NumFixtures.InputFileName)));
        int claiming = Claims.Select(static claim => claim.Fixture).Distinct(StringComparer.Ordinal).Count();

        Match stated = StagedCardinals.Match(WhitespaceRun.Replace(RepoPaths.Text(BatteryRecord), " "));

        stated.Success.ShouldBeTrue(
            $"{BatteryRecord} §8.1 no longer states its three fixture-set cardinals in the form this "
            + $"guard reads them back — pattern: {StagedCardinals}");

        Cardinal(stated.Groups["table"].Value).ShouldBe(
            table.Length,
            $"{BatteryRecord} §8.1's count of FS-02's Fixtures table rows.");

        Cardinal(stated.Groups["workbooks"].Value).ShouldBe(
            workbooks,
            $"{BatteryRecord} §8.1's count of the table's fixtures that carry an "
            + $"{NumFixtures.InputFileName}, which is the set a staging run could draw from.");

        Cardinal(stated.Groups["claiming"].Value).ShouldBe(
            claiming,
            $"{BatteryRecord} §8.1's count of the fixtures that claim a §18 row.");

        // And that the three are genuinely different questions: a paragraph whose numbers had
        // collapsed into one would satisfy every line above while telling the reader nothing.
        new[] { table.Length, workbooks, claiming }.Distinct().Count().ShouldBe(
            3,
            "the three fixture sets §8.1 distinguishes no longer have three different sizes, so the "
            + "paragraph's reason for existing has gone — re-read it before changing this.");
    }

    [Theory]
    [InlineData("sixteen", 16)]
    [InlineData("twenty", 20)]
    [InlineData("twenty-three", 23)]
    [InlineData("twenty-five", 25)]
    [InlineData("fifty", 50)]
    public void The_cardinal_reader_reads_the_spellings_this_record_uses(string word, int value) =>
        // The other half of "a guard which finds nothing cannot be a guard which can find nothing":
        // a reader that returned -1 for every word would make the three assertions above compare two
        // numbers that are never equal, which reds honestly — but one that returned the SAME wrong
        // number for two different words would not. Both the plain and the hyphenated forms, and the
        // exact tens the sets above sit at.
        Cardinal(word).ShouldBe(value, word);

    [Theory]
    [InlineData("")]
    [InlineData("-five")]
    [InlineData("hundred")]
    [InlineData("Sixteen")]
    [InlineData("sixteeen")]
    [InlineData("ten-five")]
    [InlineData("twenty-zero")]
    [InlineData("twenty-ten")]
    [InlineData("twenty-twenty")]
    public void The_cardinal_reader_refuses_a_word_it_cannot_read(string word) =>
        // The contract Cardinal's own documentation states, and the reason the guards above can
        // trust it: a reader that answered a number for a word no writer wrote would let a sentence
        // reading "twenty-frog of those are workbook fixtures" satisfy a count of twenty. The
        // dangerous leniencies are the near misses, so those are the rows — a tens word with no
        // units word after the hyphen, a units word outside 1..9 on both sides of the range, a tens
        // word where a small one belongs, a capital, and a misspelling. Not a sentinel: the failure
        // has to name this reader rather than red with a message about the document.
        Should.Throw<FormatException>(() => Cardinal(word)).Message.ShouldContain(
            "cardinal",
            Case.Sensitive,
            $"the refusal for '{word}' must say what it could not read.");

    [Fact(Skip = Unpublished)]
    public void The_records_staging_table_pins_the_committed_fixture_bytes()
    {
        // What makes the §8.1 table evidence rather than a list of names. The attempt copied the
        // committed workbooks byte for byte into a scratch tree that no longer exists, so the only
        // thing that still says WHICH bytes were put in front of Excel is this column — and a
        // fixture regenerated afterwards would leave the record describing a file that is gone,
        // with every other test here still green because they read whatever is committed.
        //
        // The same discipline spec/fixtures' other probe records keep: the FS-06 OPEN-2 sweep pins
        // its eight workbooks the same way, for the same reason.
        MatchCollection rows = StagedInput.Matches(RepoPaths.Text(BatteryRecord));

        rows.Count.ShouldBeGreaterThan(0, $"{BatteryRecord} §8.1 states no staged input at all.");

        foreach (Match row in rows)
        {
            string fixture = row.Groups["fixture"].Value;

            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(RepoPaths.FixtureInput(fixture)))).ToLowerInvariant()
                .ShouldBe(
                    row.Groups["sha"].Value,
                    $"spec/fixtures/{fixture}/{NumFixtures.InputFileName}: the committed bytes are "
                    + $"not the ones {BatteryRecord} §8.1 staged as {row.Groups["staged"].Value}.");
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_one_S18_carrier_Excel_refuses_is_the_one_the_record_names()
    {
        // §8.4 point 2: the battery is carried by sixteen workbooks and one of them is a workbook
        // desktop Excel will not load, so two of the fifty rows have no Excel-readable carrier at
        // all and the run that takes these readings owes them a second one. That is a fact about
        // the committed ledger rather than about any rig, which is why it is asserted here and not
        // left for an export to discover after Excel has been started sixteen times.
        //
        // Both directions. "bool-error refuses" alone would stay green if a second carrier started
        // refusing too, and the record's count of the reachable rows would be wrong with nothing
        // saying so.
        Dictionary<string, string> verdicts = NumVerdicts();

        string[] refused =
        [
            .. Claims
                .Select(static claim => claim.Fixture)
                .Distinct(StringComparer.Ordinal)
                .Where(fixture => !string.Equals(verdicts.GetValueOrDefault(fixture), Opens, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        refused.ShouldBe(
            [RefusedCarrier],
            $"{VerdictLedger} gives '{Opens}' to every §18 carrier except {RefusedCarrier}, which is "
            + $"what {BatteryRecord} §8.4 rests its count of unreachable rows on.");

        verdicts.GetValueOrDefault(RefusedCarrier).ShouldBe(
            RefusedVerdict,
            $"{VerdictLedger}'s verdict for {RefusedCarrier} is what makes its §18 rows unreadable "
            + "by an Excel export rather than merely unread.");

        int[] carried =
        [
            .. Claims
                .Where(static claim => string.Equals(claim.Fixture, RefusedCarrier, StringComparison.Ordinal))
                .Select(static claim => claim.Row)
                .Distinct()
                .Order(),
        ];

        carried.ShouldBe(RefusedCarrierRows, $"the §18 rows {RefusedCarrier} claims.");

        // Held to the record in both spellings, so the document and this file cannot drift apart
        // silently: the test would go on asserting a fact the record had stopped stating.
        string record = RepoPaths.Text(BatteryRecord);
        record.ShouldContain(RefusedCarrier, Case.Sensitive, $"{BatteryRecord} no longer names the carrier.");
        record.ShouldContain(RefusedVerdict, Case.Sensitive, $"{BatteryRecord} no longer names the verdict.");
    }

    [Fact(Skip = Unpublished)]
    public void The_error_kind_cardinals_the_refusal_rests_on_are_FS02_S13s()
    {
        // §8.4 point 2 is the paragraph a later run reads to decide whether it owes rows 45 and 46
        // a second carrier, and its reason is two cardinals — seven kinds out of fifteen — which are
        // unenforced prose in BOTH places they appear. tools/fixture-verdicts checks its evidence
        // field for a length and for containing a slash, and for nothing else, so the ledger's copy
        // is not gated; this record then transcribes it, making a second ungated copy of the same
        // number. What would actually move is §13's list, which gained #PYTHON! once, and neither
        // copy would notice.
        //
        // So the total is counted off FS-02 §13, the refused set is counted off the literals the
        // record itself lists, and the ledger is held to the record: three documents, one number,
        // and no restatement of it here.
        string bullet = Array.Find(
                Section("## 13. Booleans, errors, blanks", "## 14. Colour modifiers").Split('\n'),
                static line => line.StartsWith("- Error:", StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                $"{Fs02} §13 no longer opens a line with '- Error:', so the list this counts is not "
                + "where it is read from.");

        string[] required =
        [
            .. ErrorLiteral.Matches(bullet).Select(static match => match.Groups["literal"].Value),
        ];

        required.Length.ShouldBeGreaterThan(0, $"{Fs02} §13's Error bullet names no error literal.");

        bullet.ShouldContain(
            "`Unknown`",
            Case.Sensitive,
            $"{Fs02} §13's Error bullet no longer names the Unknown kind, which is the one the count "
            + "below adds to its literals to reach the record's total.");

        Match stated = RefusedKindsClaim.Match(WhitespaceRun.Replace(RepoPaths.Text(BatteryRecord), " "));

        stated.Success.ShouldBeTrue(
            $"{BatteryRecord} §8.4 point 2 no longer states its error-kind cardinals in the form "
            + $"this guard reads them back — pattern: {RefusedKindsClaim}");

        string[] refused =
        [
            .. ErrorLiteral.Matches(stated.Groups["literals"].Value)
                .Select(static match => match.Groups["literal"].Value),
        ];

        Cardinal(stated.Groups["kinds"].Value).ShouldBe(
            required.Length + 1,
            $"{BatteryRecord} §8.4 point 2's count of the error kinds {Fs02} §13 requires: that "
            + $"bullet names {required.Length} literals, and the Unknown kind is the one more.");

        Cardinal(stated.Groups["refused"].Value).ShouldBe(
            refused.Length,
            $"{BatteryRecord} §8.4 point 2 counts the kinds this Excel refuses and then lists them "
            + "in the same sentence; the count and the list no longer agree.");

        // Six of the seven are kinds §13 names; the seventh deliberately is not, because Unknown is
        // reached only by a literal no table carries. A record that had quietly swapped that one for
        // an eighth in-table literal would still count seven and would no longer exercise Unknown at
        // all — which is the half of FS-02 §13 this fixture exists to carry.
        string[] outOfTable =
        [
            .. refused.Where(literal => !required.Contains(literal, StringComparer.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        outOfTable.Length.ShouldBe(
            1,
            $"{BatteryRecord} §8.4 point 2 lists {outOfTable.Length} literals {Fs02} §13 does not "
            + $"name ({string.Join(", ", outOfTable)}); exactly one — the out-of-table literal that "
            + "exercises Unknown — is what makes its count of kinds come out.");

        stated.Groups["literals"].Value.ShouldContain(
            "Unknown",
            Case.Sensitive,
            $"{BatteryRecord} §8.4 point 2 no longer says which kind its out-of-table literal "
            + "exercises, so its count has lost the reason it is one more than the literals.");

        // And the ledger row the paragraph is transcribing still says the same thing. Either may be
        // reworded; they may not diverge, because the record cites the ledger as where it read this.
        string evidence = NumEvidence(RefusedCarrier);
        Match ledgered = LedgerKindsClaim.Match(evidence);

        ledgered.Success.ShouldBeTrue(
            $"{VerdictLedger}'s evidence for {RefusedCarrier} no longer states the two cardinals "
            + $"{BatteryRecord} §8.4 point 2 transcribes — pattern: {LedgerKindsClaim}");

        ledgered.Groups["refused"].Value.ShouldBe(
            stated.Groups["refused"].Value,
            $"{VerdictLedger}'s evidence for {RefusedCarrier} and {BatteryRecord} §8.4 point 2 no "
            + "longer count the same refused kinds.");

        ledgered.Groups["kinds"].Value.ShouldBe(
            stated.Groups["kinds"].Value,
            $"{VerdictLedger}'s evidence for {RefusedCarrier} and {BatteryRecord} §8.4 point 2 no "
            + "longer count the same required kinds.");

        string[] fromLedger =
        [
            .. BareErrorLiteral.Matches(evidence).Select(static match => match.Value)
                .Order(StringComparer.Ordinal),
        ];

        fromLedger.ShouldBe(
            [.. refused.Order(StringComparer.Ordinal)],
            $"{VerdictLedger}'s evidence for {RefusedCarrier} lists different literals from the ones "
            + $"{BatteryRecord} §8.4 point 2 reports it listing.");
    }

    [Fact(Skip = Unpublished)]
    public void The_rows_and_carriers_the_refusal_paragraph_counts_are_the_claim_sets()
    {
        // The rest of §8.4 point 2's arithmetic, and the part a run planning the export acts on: how
        // many of the fifty rows the ruled route can answer, how many it cannot, how many carriers
        // Excel opens, how many times an export would start Excel — and, in the sentence that opens
        // the point, the first two of those again in words. Six numbers in one paragraph, none of
        // them gated by the guard above or by the one that names the carrier — those settle WHICH
        // carrier refuses and which rows it holds, and would stay green with every count here wrong.
        //
        // The headline sentence is read separately rather than folded into the pattern below because
        // it is a restatement: it can be edited alone, and a paragraph whose opening claim and whose
        // arithmetic disagree is the failure this is here to catch.
        //
        // Each is derived from the claims rather than from this file's constants: RefusedCarrierRows
        // is what the paragraph is about, so a count checked against it would agree with itself.
        int[] unreachable =
        [
            .. Claims
                .Where(static claim => string.Equals(claim.Fixture, RefusedCarrier, StringComparison.Ordinal))
                .Select(static claim => claim.Row)
                .Distinct()
                .Order(),
        ];

        int rows = Claims.Select(static claim => claim.Row).Distinct().Count();
        int carriers = Claims.Select(static claim => claim.Fixture).Distinct(StringComparer.Ordinal).Count();

        string record = WhitespaceRun.Replace(RepoPaths.Text(BatteryRecord), " ");
        Match stated = RefusedReachClaim.Match(record);

        stated.Success.ShouldBeTrue(
            $"{BatteryRecord} §8.4 point 2 no longer states its reach cardinals in the form this "
            + $"guard reads them back — pattern: {RefusedReachClaim}");

        int.Parse(stated.Groups["reachable"].Value, CultureInfo.InvariantCulture).ShouldBe(
            rows - unreachable.Length,
            $"{BatteryRecord} §8.4 point 2's count of the §18 rows the route of §4.1 can answer: "
            + $"{rows} claimed, less the {Describe(unreachable)} {RefusedCarrier} carries.");

        Cardinal(stated.Groups["total"].Value).ShouldBe(
            rows,
            $"{BatteryRecord} §8.4 point 2's count of the §18 rows in all.");

        Cardinal(stated.Groups["unreachable"].Value).ShouldBe(
            unreachable.Length,
            $"{BatteryRecord} §8.4 point 2's count of the rows no Excel-readable carrier holds.");

        Cardinal(stated.Groups["opening"].Value).ShouldBe(
            carriers - 1,
            $"{BatteryRecord} §8.4 point 2's count of the §18 carriers Excel opens: {carriers} claim "
            + $"a row and {RefusedCarrier} is the one it refuses.");

        Cardinal(stated.Groups["starts"].Value).ShouldBe(
            carriers,
            $"{BatteryRecord} §8.4 point 2's count of the times an export by the route of §4.1 would "
            + "start Excel, which is one per claiming carrier.");

        Match headline = RefusedHeadlineClaim.Match(record);

        headline.Success.ShouldBeTrue(
            $"{BatteryRecord} §8.4 point 2 no longer opens with the claim the rest of it argues for, "
            + $"in the form this guard reads it back — pattern: {RefusedHeadlineClaim}");

        Cardinal(headline.Groups["unreachable"].Value.ToLowerInvariant()).ShouldBe(
            unreachable.Length,
            $"{BatteryRecord} §8.4 point 2's opening sentence counts the §18 rows left with no "
            + $"Excel-readable carrier; {RefusedCarrier} carries the {Describe(unreachable)}.");

        Cardinal(headline.Groups["total"].Value).ShouldBe(
            rows,
            $"{BatteryRecord} §8.4 point 2's opening sentence counts the §18 rows in all.");
    }

    [Fact(Skip = Unpublished)]
    public void Every_claimed_cell_sits_where_the_record_puts_it()
    {
        // §8.1's closing sentence and §8.4 point 3's opening clause are one claim: every claimed
        // cell is in Sheet1 column A, one value per sheet row, across a stated span of rows. That is
        // the whole geometric premise of the read-out path §8.6 point 3 says has to be built before
        // any row of §18 has an oracle value — "a page's text runs top to bottom in row order" is
        // true only while it holds — and it is a fact about the committed expected-strings rather
        // than about Excel, so it is checkable whatever the rig is doing.
        //
        // Nothing checked it. Every other guard in this class reads row numbers, fixture ids and
        // bytes; the cell binding is none of the three, so a case rebound to B1, or a second case
        // landing on a sheet row another already uses, leaves the record's argument false with the
        // whole class green. The span is read out of the record rather than stated here, for the
        // same reason the three cardinals above are counted off the tree.
        Match span = BoundRowSpan.Match(RepoPaths.Text(BatteryRecord));

        span.Success.ShouldBeTrue(
            $"{BatteryRecord} §8.1 no longer states the sheet rows the claimed cells occupy in the "
            + $"form this guard reads them back — pattern: {BoundRowSpan}");

        var bound = new List<(string Fixture, int Row, int SheetRow)>();
        var misbound = new List<string>();

        foreach (RowClaim claim in Claims)
        {
            Match cell = BoundCell.Match(claim.Cell ?? string.Empty);

            if (cell.Success)
            {
                bound.Add((
                    claim.Fixture,
                    claim.Row,
                    int.Parse(cell.Groups["sheetRow"].Value, CultureInfo.InvariantCulture)));
                continue;
            }

            misbound.Add(FormattableString.Invariant(
                $"§18 row {claim.Row}: {claim.Where} binds to '{claim.Cell ?? "nothing"}'"));
        }

        misbound.ShouldBeEmpty(
            $"{BatteryRecord} §8.1 says every claimed cell is in `Sheet1` column A, and §8.4 point 3 "
            + "rests a read-out in row order on it.");

        // Counted by distinct §18 row, not by case: the conflict guard above lets two cases claim
        // one row while they agree on its content, and two such cases at one cell are one value.
        string[] shared =
        [
            .. bound
                .GroupBy(static entry => (entry.Fixture, entry.SheetRow))
                .Select(static cells => (cells.Key, Rows: cells.Select(static entry => entry.Row).Distinct().Order().ToArray()))
                .Where(static cell => cell.Rows.Length > 1)
                .Select(static cell => FormattableString.Invariant(
                    $"spec/fixtures/{cell.Key.Fixture} sheet row {cell.Key.SheetRow}: §18 {Describe(cell.Rows)}"))
                .Order(StringComparer.Ordinal),
        ];

        shared.ShouldBeEmpty(
            $"{BatteryRecord} §8.4 point 3 says \"one value per sheet row\", and a read-out that "
            + "pairs text runs with cells in row order cannot tell two values on one row apart.");

        // Non-vacuity, and the span itself: a binding regex that matched nothing would leave both
        // assertions above satisfied by an empty list.
        bound.Select(static entry => entry.Row).Distinct().Count().ShouldBe(
            RowCount,
            "§18 rows bound to a `Sheet1` column-A cell.");

        bound.Min(static entry => entry.SheetRow).ShouldBe(
            int.Parse(span.Groups["from"].Value, CultureInfo.InvariantCulture),
            $"{BatteryRecord} §8.1's first sheet row.");

        bound.Max(static entry => entry.SheetRow).ShouldBe(
            int.Parse(span.Groups["to"].Value, CultureInfo.InvariantCulture),
            $"{BatteryRecord} §8.1's last sheet row.");
    }

    [Fact(Skip = Unpublished)]
    public void The_rows_the_records_read_out_argument_turns_on_are_the_ones_it_names()
    {
        // §8.4 point 3 names three rows by number and rests a different argument on each: row 12
        // prints nothing, so a read-out pairing the n-th text run with the n-th cell is off by one
        // from there; rows 36 and 39 expect §17's hash fill, so a route that cannot tell "the format
        // produced #####" from "the column was too narrow" can report neither; and row 27's
        // expectation is longer than a default column, which is the question the point leaves open
        // for the run that finally takes these readings.
        //
        // Three numbers doing three jobs, all three readable off the committed expected-strings, and
        // none of them held by anything — the class's other guards stop at which fixture claims
        // which row. Read as sets both ways, so a fourth row acquiring a hash fill is as visible as
        // row 39 losing one; and read OUT of the record, so the document and this file cannot drift
        // apart into two different true statements.
        // Keyed by row rather than by case, and tolerant of the second case the conflict guard above
        // allows on one row: two cases that agree on their content agree on their segments too,
        // because the content this file compares is built from them.
        string record = RepoPaths.Text(BatteryRecord);
        var byRow = Claims
            .GroupBy(static claim => claim.Row)
            .ToDictionary(static row => row.Key, static row => row.First());

        // Every §18 row states its segments. Without this, "prints nothing" below cannot be told
        // from "says nothing about what is printed", and the two are opposite claims.
        int[] unstated = [.. byRow.Values.Where(static claim => claim.Expect.Segments is null).Select(static claim => claim.Row).Order()];
        unstated.ShouldBeEmpty($"§18 rows whose expected-strings case states no segments: {Describe(unstated)}.");

        Match blank = BlankRowClaim.Match(record);
        blank.Success.ShouldBeTrue(
            $"{BatteryRecord} §8.4 point 3 no longer names the row that prints nothing — pattern: {BlankRowClaim}");

        int[] silent = [.. byRow.Values.Where(static claim => claim.Expect.Segments is { Length: 0 }).Select(static claim => claim.Row).Order()];
        silent.ShouldBe(
            [int.Parse(blank.Groups["row"].Value, CultureInfo.InvariantCulture)],
            $"the §18 rows whose expectation prints nothing, against {BatteryRecord} §8.4 point 3.");

        Match hashed = HashFillRowsClaim.Match(record);
        hashed.Success.ShouldBeTrue(
            $"{BatteryRecord} §8.4 point 3 no longer names the hash-fill rows — pattern: {HashFillRowsClaim}");

        int[] fills =
        [
            .. byRow.Values
                .Where(static claim => claim.Expect.Segments?.Any(static segment => segment.Fill is not null) == true)
                .Select(static claim => claim.Row)
                .Order(),
        ];

        fills.ShouldBe(
            [
                .. new[] { hashed.Groups["first"].Value, hashed.Groups["second"].Value }
                    .Select(static row => int.Parse(row, CultureInfo.InvariantCulture))
                    .Order(),
            ],
            $"the §18 rows that expect §17's hash fill, against {BatteryRecord} §8.4 point 3.");

        // The two are disjoint on purpose: a hash-filled row prints `#####`, not nothing, which is
        // exactly the distinction the point says a read-out route has to be able to draw.
        silent.Intersect(fills).ShouldBeEmpty(
            "a §18 row cannot both print nothing and print a hash fill, so one of the two readings "
            + "above has stopped meaning what §8.4 point 3 uses it for.");

        Match longest = LongestExpectationClaim.Match(record);
        longest.Success.ShouldBeTrue(
            $"{BatteryRecord} §8.4 point 3 no longer states its longest expectation with the row and "
            + $"the character count — pattern: {LongestExpectationClaim}");

        int widest = int.Parse(longest.Groups["row"].Value, CultureInfo.InvariantCulture);
        byRow.ContainsKey(widest).ShouldBeTrue($"{BatteryRecord} §8.4 point 3 names §18 row {widest}, which nothing claims.");

        Printed(byRow[widest]).ShouldBe(
            longest.Groups["text"].Value,
            $"the string §18 row {widest} expects, against the one {BatteryRecord} §8.4 point 3 prints.");

        longest.Groups["text"].Value.Length.ShouldBe(
            int.Parse(longest.Groups["chars"].Value, CultureInfo.InvariantCulture),
            $"{BatteryRecord} §8.4 point 3's character count for §18 row {widest}.");
    }

    [Fact(Skip = Unpublished)]
    public void Only_the_workbook_the_record_names_sets_a_column_width()
    {
        // The other half of §8.4 point 3, and the half that decides whether a PDF export of these
        // bytes can answer the long rows at all: the column the claimed cells sit in is the default
        // width everywhere but one workbook. That is a fact about sixteen committed files, stated in
        // prose with two cardinals in it, and the sha guard above is not a substitute for it — a
        // fixture regenerated with a <cols> entry updates its sha in the same commit, and the
        // sentence goes false with the table still true.
        //
        // Read whole out of the record: both cardinals, the carrier, and the width it sets. Each is
        // counted off the workbooks rather than off a constant here.
        Match stated = ColumnWidthClaim.Match(WhitespaceRun.Replace(RepoPaths.Text(BatteryRecord), " "));

        stated.Success.ShouldBeTrue(
            $"{BatteryRecord} §8.4 point 3 no longer states its column-width sentence in the form "
            + $"this guard reads it back — pattern: {ColumnWidthClaim}");

        string[] claiming = [.. Claims.Select(static claim => claim.Fixture).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        var widths = new SortedDictionary<string, string[]>(StringComparer.Ordinal);

        foreach (string fixture in claiming)
        {
            string[] set = [.. ColumnWidths(fixture)];
            if (set.Length > 0)
            {
                widths[fixture] = set;
            }
        }

        widths.Keys.ShouldBe(
            [stated.Groups["carrier"].Value],
            Case.Sensitive,
            $"{BatteryRecord} §8.4 point 3 says exactly one §18 carrier sets a column width.");

        widths[stated.Groups["carrier"].Value].ShouldBe(
            [stated.Groups["width"].Value],
            Case.Sensitive,
            $"the widths spec/fixtures/{stated.Groups["carrier"].Value}/{NumFixtures.InputFileName} sets.");

        Cardinal(stated.Groups["total"].Value).ShouldBe(
            claiming.Length,
            $"{BatteryRecord} §8.4 point 3's count of the workbooks it read the widths of.");

        Cardinal(stated.Groups["default"].Value).ShouldBe(
            claiming.Length - widths.Count,
            $"{BatteryRecord} §8.4 point 3's count of the §18 carriers that leave column A at the "
            + "default width.");
    }

    // ---- The ledger's other half: the twenty-three fixture directories ----

    [Fact]
    public void Every_fixture_FS02s_Fixtures_table_names_is_committed_with_its_input_readme_and_assertions()
    {
        // FS-02's Fixtures table opens with the two shapes a NUM fixture may take: a WORKBOOK
        // fixture (input.xlsx + expected-strings assertions + README.md) and a CODES-AND-VALUES
        // fixture (expected.json + README.md, no workbook), the second for a claim whose subject is
        // a format code and the value it prints. This is the front's fixture-debt line — every
        // ledgered row is a committed directory in one of those two shapes, with no row still owed.
        // Fs02SeamContractTests checks the registry link for the fixtures that exist; what it
        // cannot check is a row whose directory was never committed, because it skips exactly those.
        string[] ledger = Ledger();

        ledger.Length.ShouldBe(LedgerCount, "rows of FS-02's Fixtures table.");
        ledger.Distinct(StringComparer.Ordinal).Count().ShouldBe(ledger.Length, "a duplicate ledger row.");

        var workbookFixtures = new List<string>();

        foreach (string fixture in ledger)
        {
            string directory = RepoPaths.Fixture(fixture);

            Directory.Exists(directory).ShouldBeTrue(
                $"FS-02's Fixtures table ledgers {fixture} and spec/fixtures/{fixture}/ is not committed.");
            File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue($"{fixture} has no README.md.");

            if (File.Exists(Path.Combine(directory, NumFixtures.InputFileName)))
            {
                workbookFixtures.Add(fixture);
                File.Exists(Path.Combine(directory, ExpectedStrings.FileName)).ShouldBeTrue(
                    $"{fixture} has no {ExpectedStrings.FileName}.");

                // Present is not enough: a committed but empty assertion file is fixture debt
                // wearing a fixture's clothes.
                ExpectedStrings.Load(fixture).Cases.Length.ShouldBeGreaterThan(0, $"{fixture} asserts nothing.");
                continue;
            }

            // The other shape, and it owes an assertion file of its own — a directory carrying only
            // a README is fixture debt in the same clothes, and the test that reads expected.json
            // would skip it silently.
            File.Exists(Path.Combine(directory, "expected.json")).ShouldBeTrue(
                $"{fixture} has neither {NumFixtures.InputFileName} nor expected.json, so it "
                + "is neither of FS-02's two fixture shapes.");
        }

        // The second shape is the exception, so it is counted: a workbook fixture that quietly lost
        // its input.xlsx would otherwise pass through the branch above as a codes-and-values one.
        workbookFixtures.Count.ShouldBe(
            LedgerCount - CodesAndValuesCount,
            "workbook fixtures — FS-02's Fixtures table's first shape.");
    }

    [Fact]
    public void No_committed_NUM_fixture_is_missing_from_FS02s_Fixtures_table()
    {
        // The converse, and the reason the count above can be trusted: a directory the table does
        // not ledger is a fixture whose intent, ground truth and Excel verdict live nowhere
        // normative. REG003 catches a registry row naming a missing directory and REG006 catches a
        // directory no registry entry lists, but neither of them reads the FS.
        RepoPaths.FixturesIn(Area).ShouldBeSubsetOf(Ledger());
    }

    [Fact]
    public void Every_M1_F_NUM_entry_carries_at_least_one_committed_fixture()
    {
        // REG002 scoped to this area and asserted at the gate the front is measured at, rather than
        // at spec/gate.current — which reads `none` today, so a plain validator run cannot answer
        // this question for M1 on its own. Running it with `--gate G1` does, and this is what it
        // said: 109 findings, every one of them REG002, spread over ten areas — CF 11, CHT 14,
        // LAY 36, LIC 8, PARSE 3, PDF 11, PNG 4, REC 8, SEC 2, TXT 12 — and **not one F-NUM id
        // among them**. Those other 109 are other fronts' fixtures, not yet landed; the zero is
        // this front's, and it is what this test pins so it cannot regress silently between
        // validator runs.
        string registry = RepoPaths.Text(Registry);
        int examined = 0;

        foreach (Match entry in NumFeature.Matches(registry))
        {
            string id = entry.Groups["id"].Value;
            string rest = entry.Groups["rest"].Value;
            if (!string.Equals(Milestone.Match(rest).Groups["milestone"].Value, "M1", StringComparison.Ordinal))
            {
                continue;
            }

            Match list = FixtureList.Match(rest);
            list.Success.ShouldBeTrue(
                $"'{id}' is milestone M1 and names no fixtures; REG002 fails the build for it at gate G1.");

            string[] fixtures =
            [
                .. list.Groups["list"].Value.Split(
                    ',',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            ];

            fixtures.ShouldNotBeEmpty(id);
            foreach (string fixture in fixtures)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(
                    $"'{id}' names {fixture}, which is not committed.");
            }

            examined++;
        }

        // Non-vacuity, read off the document rather than hand-set — which is this file's own stated
        // preference everywhere else, and a hand-set floor is exactly what drifts: an earlier one
        // read 19 while the registry carried 20 M1 entries, so it would still have passed with one
        // entry no longer matching. What matters is not how many entries are M1 but that the reader
        // saw *every* F-NUM entry there is: NumFeature only matches a well-formed flow mapping, so
        // an entry reformatted across two lines would silently drop out of the loop above. Counted
        // with a deliberately different and simpler pattern, so the two would not fail together.
        int declared = Regex.Count(registry, @"id:\s*F-NUM-[a-z0-9-]+");

        NumFeature.Count(registry).ShouldBe(
            declared,
            "spec/features.yaml carries F-NUM ids this reader's flow-mapping pattern does not "
            + "match, so their M1 fixture rule went unchecked.");
        examined.ShouldBeGreaterThan(0, "M1 F-NUM entries this reader matched.");
    }

    // ---- The front's closing evidence ----

    [Fact]
    public void The_whole_S18_battery_renders_identically_across_two_runs()
    {
        // FS-00 §3 R4's determinism at engine tier, over the battery rather than over one fixture:
        // the fifty rows serialized to bytes twice and compared byte for byte. Two things vary
        // between the runs and nothing else — a cold engine against one whose §5 memo is already
        // hot, and an ambient culture whose decimal separator, group separator and signs all differ
        // from en-US's. The memo is why the first matters (an eviction or a lookup that returned a
        // different program shows up here rather than in a cache test), and the ambient culture is
        // why the second does: a ToString or a TryParse that forgot its provider prints a comma in
        // run two and the byte comparison catches it.
        //
        // This is the engine-tier half of parent criterion 6. The PDF half — byte-identical output
        // across two `--deterministic` runs — is an assertion over the whole pipeline and lives in
        // Rendlio.Cli.Tests.CacheDeterminismSweepFixtureTests (RE-370), which this project cannot
        // reach: it references the format engine and nothing downstream of it.
        // spec/fixtures/NUM/cache-determinism/README.md carries both tiers.
        byte[] cold = Serialize(static () => new NumberFormatEngine());

        var shared = new NumberFormatEngine();
        byte[] hot = Serialize(() => shared);
        byte[] hostile = HostileCultures.InCommaDecimalCulture(
            static () => Serialize(static () => new NumberFormatEngine()));

        hot.ShouldBe(cold, "the §5 memo changed a rendering between a cold and a hot engine.");
        hostile.ShouldBe(cold, "the battery's rendering followed the ambient culture.");

        // Non-vacuity, and a size floor: fifty rows each contributing one line, so a Serialize that
        // silently produced nothing could not pass.
        Encoding.UTF8.GetString(cold)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Length.ShouldBe(RowCount);
    }

    [Fact]
    public void No_staging_stub_remains_in_the_number_formats_module()
    {
        // RE-125 introduced the staged-path throws deliberately, each tagged with the FS-02 section
        // that owed its renderer, so a section kind whose work had not landed failed loudly instead
        // of rendering something invented. Every one of those sections has landed and this work item
        // owns the removal, so the module must now construct no NotImplementedException at all —
        // not in code, and not in a doc comment that would keep the idea alive.
        //
        // A source scan rather than a reflection one on purpose: the throw was unreachable from any
        // production call site long before it was removed (FS-03 has not wired the engine yet), so
        // no amount of exercising the engine could have found it. The audit the front needs is about
        // the source, and it is the source this reads.
        List<string> offenders =
        [
            .. RepoPaths.Sources(Module).SelectMany(static path => File.ReadAllLines(path)
                .Select(static (line, index) => (line, index))
                .Where(static entry => entry.line.Contains("NotImplementedException", StringComparison.Ordinal))
                .Select(entry => FormattableString.Invariant(
                    $"{RepoPaths.Relative(path)}:{entry.index + 1}: {entry.line.Trim()}"))),
        ];

        offenders.ShouldBeEmpty(
            "FS-02's staging scaffolding is retired: the module renders every section kind §6 can "
            + "select and refuses the rest with an InvalidOperationException that says so.");

        // Non-vacuity: the scan has to have read the module, not an empty directory.
        RepoPaths.Sources(Module).Count().ShouldBeGreaterThan(10, Module);
    }

    // ---- Reading ----

    /// <summary>One fixture case's claim on a §18 row.</summary>
    /// <param name="Fixture">The fixture id, e.g. <c>NUM/percent</c>.</param>
    /// <param name="Where">The case, for a failure message.</param>
    /// <param name="Row">The §18 row claimed.</param>
    /// <param name="Content">The (value, format code, expectation) triple, canonically described.</param>
    /// <param name="Cell">The <c>input.xlsx</c> cell the case is bound to, as <c>Sheet1!A1</c>, or null.</param>
    /// <param name="Expect">The expectation as stated, for the guards that read its segments.</param>
    /// <remarks>
    /// <paramref name="Content"/> collapses the expectation into one comparable string, which is
    /// what the conflict guard wants and what a guard about the shape of the printed output cannot
    /// use — "prints nothing" and "prints a hash fill" are two segment lists, not two substrings.
    /// Both views are kept off one read rather than read twice.
    /// </remarks>
    private sealed record RowClaim(
        string Fixture,
        string Where,
        int Row,
        string Content,
        string? Cell,
        ExpectedStringsExpectation Expect);

    /// <summary>Every §18 claim in the NUM fixture area.</summary>
    /// <returns>The claims.</returns>
    private static List<RowClaim> ReadClaims()
    {
        var claims = new List<RowClaim>();

        foreach (string fixture in RepoPaths.FixturesIn(Area))
        {
            if (!File.Exists(Path.Combine(RepoPaths.Fixture(fixture), ExpectedStrings.FileName)))
            {
                continue;
            }

            ExpectedStringsFile file = ExpectedStrings.Load(fixture);
            for (int index = 0; index < file.Cases.Length; index++)
            {
                ExpectedStringsCase item = file.Cases[index];
                if (item.Row is not int row)
                {
                    continue;
                }

                claims.Add(new RowClaim(
                    fixture,
                    FormattableString.Invariant($"{fixture} case {index} ({item.Cell ?? "unbound"})"),
                    row,
                    Content(file, item),
                    item.Cell,
                    item.Expect));
            }
        }

        return claims;
    }

    /// <summary>
    /// A case's (value, format code, expectation) triple as one comparable string. The expectation
    /// is the whole of what the case states — segments, class, colour override, hash eligibility and
    /// the warning multiset — because two cases that agree on the string and disagree on the colour
    /// are still two different claims about one §18 row.
    /// </summary>
    /// <param name="file">The file, for its defaults.</param>
    /// <param name="item">The case.</param>
    /// <returns>The description.</returns>
    private static string Content(ExpectedStringsFile file, ExpectedStringsCase item)
    {
        ExpectedStringsValue value = item.Value;
        string cell = value.Kind switch
        {
            "number" => "number " + (value.Number ?? 0).ToString("R", CultureInfo.InvariantCulture),
            "text" => $"text '{value.Text}'",
            "boolean" => "boolean " + (value.Value == true ? "TRUE" : "FALSE"),
            "error" => $"error {value.Error}" + (value.Text is null ? string.Empty : $" '{value.Text}'"),
            _ => value.Kind,
        };

        return string.Join(
            " | ",
            cell,
            $"code '{item.FormatCode}'",
            "culture " + (item.Culture ?? file.EngineCulture),
            "date1904 " + (item.Date1904 ?? file.Date1904).ToString(CultureInfo.InvariantCulture),
            "segments " + (item.Expect.Segments is null
                ? "(compile tier)"
                : ExpectedStrings.Describe(item.Expect.Segments)),
            "class " + (item.Expect.Class ?? "(unasserted)"),
            "colour " + (item.Expect.ColorOverrideStated
                ? item.Expect.ColorOverride ?? "none"
                : "(unasserted)"),
            "hashEligible " + (item.Expect.NumericHashEligible?.ToString(CultureInfo.InvariantCulture) ?? "(unasserted)"),
            "warnings " + string.Join(",", item.Expect.Warnings.Order(StringComparer.Ordinal)));
    }

    /// <summary>
    /// The whole battery rendered and serialized, one line per §18 row in row order, so two runs are
    /// comparable as bytes.
    /// </summary>
    /// <param name="engine">Supplies the engine — a fresh one per row, or one shared across all.</param>
    /// <returns>The UTF-8 bytes.</returns>
    private static byte[] Serialize(Func<NumberFormatEngine> engine)
    {
        var writer = new StringBuilder();

        // One case per row, chosen by row order rather than by fixture order, so the serialization
        // does not move when a fixture directory is renamed.
        foreach (RowClaim claim in Claims
            .GroupBy(static claim => claim.Row)
            .OrderBy(static group => group.Key)
            .Select(static group => group.First()))
        {
            ExpectedStringsFile file = ExpectedStrings.Load(claim.Fixture);
            ExpectedStringsCase item = file.Cases.First(candidate =>
                candidate.Row == claim.Row
                && string.Equals(Content(file, candidate), claim.Content, StringComparison.Ordinal));

            NumberFormatEngine instance = engine();
            CompiledFormat compiled = instance.Compile(
                item.FormatCode,
                ExpectedStrings.Culture(item.Culture ?? file.EngineCulture),
                item.Date1904 ?? file.Date1904,
                file.Palette is null
                    ? IndexedPalette.Default.LegacyValues
                    : [.. file.Palette.Select(ExpectedStrings.Color)]);
            FormatResult result = instance.Format(ExpectedStrings.Cell(item.Value), compiled);

            writer.Append(CultureInfo.InvariantCulture, $"{claim.Row}\t");
            writer.Append(ExpectedStrings.Describe(result.Segments)).Append('\t');
            writer.Append(result.Class.ToString()).Append('\t');
            writer.Append(result.ColorOverride?.ToString("X8", CultureInfo.InvariantCulture) ?? "-").Append('\t');
            writer.Append(result.NumericHashEligible ? '1' : '0').Append('\t');
            writer.Append(string.Join(
                ",",
                compiled.Diagnostics
                    .Concat(result.Diagnostics)
                    .Select(static entry => entry.Code)
                    .Order(StringComparer.Ordinal)));
            writer.Append('\n');
        }

        return Encoding.UTF8.GetBytes(writer.ToString());
    }

    /// <summary>Every fixture id FS-02's Fixtures table ledgers, in table order.</summary>
    /// <returns>The ids.</returns>
    private static string[] Ledger() =>
    [
        .. FixtureRow.Matches(Section("## Fixtures", "## Traceability"))
            .Select(static row => row.Groups["fixture"].Value),
    ];

    /// <summary>The head of a Key-assertions cell: what precedes its first <c>;</c> or em-dash.</summary>
    /// <param name="cell">The cell, still carrying its trailing pipe.</param>
    /// <returns>The head.</returns>
    private static string Head(string cell)
    {
        string body = cell.TrimEnd();
        body = body.EndsWith('|') ? body[..^1] : body;
        int stop = body.IndexOfAny([';', '—']);
        return (stop < 0 ? body : body[..stop]).Trim();
    }

    /// <summary>Every §18 row number a span of prose names, expanded from its runs and ranges.</summary>
    /// <param name="prose">The span.</param>
    /// <returns>The rows, ascending.</returns>
    private static int[] Rows(string prose)
    {
        var rows = new SortedSet<int>();

        foreach (Match run in RowRun.Matches(prose))
        {
            foreach (Match span in RowSpan.Matches(run.Groups["run"].Value))
            {
                if (span.Groups["one"].Success)
                {
                    rows.Add(int.Parse(span.Groups["one"].Value, CultureInfo.InvariantCulture));
                    continue;
                }

                int from = int.Parse(span.Groups["from"].Value, CultureInfo.InvariantCulture);
                int to = int.Parse(span.Groups["to"].Value, CultureInfo.InvariantCulture);
                for (int row = from; row <= to; row++)
                {
                    rows.Add(row);
                }
            }
        }

        return [.. rows];
    }

    /// <summary>
    /// Every oracle export id sitting within <see cref="ReadmeWindow"/> characters of a <c>§18</c>
    /// reference, on <em>either</em> side of it.
    /// </summary>
    /// <param name="text">A README's text.</param>
    /// <returns>The ids, one per match, in the order the text carries them.</returns>
    /// <remarks>
    /// Both sides, because the provenance line RE-369's completion bar asks for reads as naturally
    /// with the id first — "Oracle export <c>PUB-0123</c> covers FS-02 §18 rows 19–23" — as with the id
    /// last, and a forward-only window sees only the second spelling. Measured, not supposed: the
    /// first spelling appended to <c>spec/fixtures/NUM/fractions/README.md</c> left this class green
    /// at 17/17 while the id it carried named a sidecar no run produced, which is the one thing
    /// <see cref="The_battery_record_reports_the_oracle_pass_unrun_exactly_while_no_row_cites_an_export_id"/>
    /// exists to prevent. <see cref="The_export_id_scan_reaches_both_sides_of_a_S18_reference"/>
    /// holds the symmetry without needing a README to carry an id.
    /// </remarks>
    private static IEnumerable<string> ExportIdsNear(string text)
    {
        foreach (Match reference in Regex.Matches(text, "§18"))
        {
            int from = Math.Max(0, reference.Index - ReadmeWindow);
            int to = Math.Min(text.Length, reference.Index + ReadmeWindow);

            foreach (Match id in ExportId.Matches(text[from..to]))
            {
                yield return id.Value;
            }
        }
    }

    /// <summary>
    /// Every oracle export id cited in a §18 provenance window of a claiming fixture's README,
    /// tagged with the fixture that cites it.
    /// </summary>
    /// <returns>The citations, one per match, in claim order.</returns>
    /// <remarks>
    /// The same window <see cref="Every_fixture_that_claims_S18_rows_records_them_in_its_README"/>
    /// reads the row numbers out of, for the same reason: the provenance line is what is being
    /// guarded, and a corpus id elsewhere in a README is that README's own business.
    /// </remarks>
    private static IEnumerable<string> CitedExportIds()
    {
        foreach (IGrouping<string, RowClaim> fixture in Claims.GroupBy(static claim => claim.Fixture, StringComparer.Ordinal))
        {
            string readme = RepoPaths.Text($"spec/fixtures/{fixture.Key}/README.md");

            foreach (string id in ExportIdsNear(readme))
            {
                yield return $"{fixture.Key} → {id}";
            }
        }
    }

    /// <summary>The value of an English cardinal spelled as a word, below one hundred.</summary>
    /// <param name="word">The word, lowercase, hyphenated above twenty.</param>
    /// <returns>The value.</returns>
    /// <remarks>
    /// Throws rather than returning a sentinel on a word it cannot read: a cardinal guard that
    /// silently answered -1 would compare two numbers that are never equal and red with a message
    /// about the document, for a defect in this reader.
    /// </remarks>
    /// <exception cref="FormatException">The word is not a cardinal below one hundred.</exception>
    private static int Cardinal(string word)
    {
        int small = Array.IndexOf(SmallCardinals, word);
        if (small >= 0)
        {
            return small;
        }

        string[] parts = word.Split('-', 2);
        int tens = Array.IndexOf(TensCardinals, parts[0]);
        if (tens < 2)
        {
            throw new FormatException($"'{word}' is not a cardinal below one hundred.");
        }

        if (parts.Length == 1)
        {
            return tens * 10;
        }

        int units = Array.IndexOf(SmallCardinals, parts[1]);
        return units is > 0 and < 10
            ? (tens * 10) + units
            : throw new FormatException($"'{word}' is not a cardinal below one hundred.");
    }

    /// <summary>The characters a case's expectation prints — its text segments, concatenated.</summary>
    /// <param name="claim">The claim.</param>
    /// <returns>The printed string; empty for a case that prints nothing and for a hash fill.</returns>
    /// <remarks>
    /// A fill prints <em>something</em> — §17's <c>#####</c>, as wide as the column turns out to be —
    /// but not a string this file can know, so it contributes nothing here. That is why
    /// <see cref="The_rows_the_records_read_out_argument_turns_on_are_the_ones_it_names"/> separates
    /// "prints nothing" from "prints a hash fill" by the segments rather than by this.
    /// </remarks>
    private static string Printed(RowClaim claim) =>
        string.Concat((claim.Expect.Segments ?? []).Select(static segment => segment.Text ?? string.Empty));

    /// <summary>Every column width a fixture's <c>input.xlsx</c> sets, across all its sheets.</summary>
    /// <param name="fixture">The fixture id, e.g. <c>NUM/fill-skip</c>.</param>
    /// <returns>The widths, as the attribute spells them, in sheet-part then document order.</returns>
    /// <remarks>
    /// A workbook that states no <c>cols</c> leaves every column at the application default, which
    /// is the state §8.4 point 3 counts. Read straight off the committed part rather than through a
    /// reader, for the same reason the sha guard reads bytes: the question is what the file says.
    /// </remarks>
    private static IEnumerable<string> ColumnWidths(string fixture)
    {
        using ZipArchive workbook = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));

        foreach (ZipArchiveEntry sheet in workbook.Entries
            .Where(static entry => entry.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal)
                && entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
            .OrderBy(static entry => entry.FullName, StringComparer.Ordinal))
        {
            using Stream part = sheet.Open();

            foreach (XElement column in XDocument.Load(part).Descendants()
                .Where(static element => element.Name.LocalName == "col"))
            {
                if (column.Attribute("width")?.Value is string width)
                {
                    yield return width;
                }
            }
        }
    }

    /// <summary>
    /// Every NUM fixture's committed load verdict, keyed by fixture id — what desktop Excel did with
    /// those exact bytes, as <c>tools/fixture-verdicts</c> recorded it.
    /// </summary>
    /// <returns>The verdicts; a fixture with no row is absent rather than defaulted.</returns>
    private static Dictionary<string, string> NumVerdicts()
    {
        const string fixtures = "spec/fixtures/";
        const string input = "/" + NumFixtures.InputFileName;

        using var ledger = JsonDocument.Parse(RepoPaths.Text(VerdictLedger));
        var verdicts = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (JsonElement workbook in ledger.RootElement.GetProperty("workbooks").EnumerateArray())
        {
            string path = workbook.GetProperty("path").GetString() ?? string.Empty;

            if (path.StartsWith(fixtures + Area + "/", StringComparison.Ordinal)
                && path.EndsWith(input, StringComparison.Ordinal))
            {
                verdicts[path[fixtures.Length..^input.Length]] =
                    workbook.GetProperty("verdict").GetString() ?? string.Empty;
            }
        }

        verdicts.Count.ShouldBeGreaterThan(
            0,
            $"{VerdictLedger} carries no {Area} workbook row, so a verdict read from it decides "
            + "nothing.");

        return verdicts;
    }

    /// <summary>The evidence prose <see cref="VerdictLedger"/> records for a NUM fixture's workbook.</summary>
    /// <param name="fixture">The fixture id, e.g. <c>NUM/bool-error</c>.</param>
    /// <returns>The row's <c>evidence</c> field.</returns>
    /// <remarks>
    /// <c>tools/fixture-verdicts</c> validates this field for a minimum length and for containing a
    /// slash, and for nothing else, so every cardinal inside it is unenforced — which is why
    /// <see cref="The_error_kind_cardinals_the_refusal_rests_on_are_FS02_S13s"/> holds the record's
    /// transcription of it to FS-02 §13 rather than to it.
    /// </remarks>
    private static string NumEvidence(string fixture)
    {
        string path = $"spec/fixtures/{fixture}/{NumFixtures.InputFileName}";

        using var ledger = JsonDocument.Parse(RepoPaths.Text(VerdictLedger));

        foreach (JsonElement workbook in ledger.RootElement.GetProperty("workbooks").EnumerateArray())
        {
            if (string.Equals(workbook.GetProperty("path").GetString(), path, StringComparison.Ordinal))
            {
                return workbook.GetProperty("evidence").GetString() ?? string.Empty;
            }
        }

        throw new InvalidOperationException($"{VerdictLedger} carries no row for {path}.");
    }

    /// <summary>The oracle build FS-13 §2.3 pins, or null when the harness pins none.</summary>
    /// <returns>The <c>&lt;build&gt;</c> half of the pin, or null.</returns>
    /// <remarks>
    /// Read as the block it is rather than by matching <c>build:</c> anywhere in the file: the
    /// comment above the key says the word too, and the key is only the pin under <c>oracle:</c>.
    /// A YAML null is spelled <c>null</c> there today; <c>~</c> and an empty value are the other two
    /// spellings of the same thing and are read as null rather than as a build called "~".
    /// </remarks>
    private static string? PinnedOracleBuild()
    {
        string[] lines = RepoPaths.Lines(HarnessConfig);
        int block = Array.FindIndex(lines, static line => line.StartsWith("oracle:", StringComparison.Ordinal));

        block.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{HarnessConfig} has no top-level 'oracle:' block, so FS-13 §2.3's pin is not where this "
            + "guard reads it. Re-derive it from the shape that replaced it.");

        for (int index = block + 1; index < lines.Length; index++)
        {
            // A line that starts in column zero has dedented out of the block, so the pin is absent
            // rather than further down under some later key of the same name.
            if (lines[index].Length > 0 && !char.IsWhiteSpace(lines[index][0]))
            {
                break;
            }

            string trimmed = lines[index].Trim();
            if (!trimmed.StartsWith("build:", StringComparison.Ordinal))
            {
                continue;
            }

            string value = trimmed["build:".Length..].Trim();
            return value is "null" or "~" or "" ? null : value;
        }

        throw new InvalidOperationException(
            $"{HarnessConfig}'s 'oracle:' block carries no 'build:' key, which FS-13 §2.3 requires.");
    }

    /// <summary>A row set as a failure message names it.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The description.</returns>
    private static string Describe(int[] rows) =>
        rows.Length == 0
            ? "No rows"
            : (rows.Length == 1 ? "Row " : "Rows ")
                + string.Join(", ", rows.Select(static row => row.ToString(CultureInfo.InvariantCulture)));

    /// <summary>A section of FS-02, sliced off so no other section's tables can match.</summary>
    /// <param name="heading">The opening heading.</param>
    /// <param name="next">The heading that ends it.</param>
    /// <returns>The section.</returns>
    private static string Section(string heading, string next)
    {
        string document = RepoPaths.Text(Fs02);
        int start = document.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, Fs02);
        int end = document.IndexOf(next, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, Fs02);
        return document[start..end];
    }
}
