using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The evidence trail behind FS-04's open decisions 1, 2, 4, 5, 6, 7 and 8.
/// <para>
/// Those seven amendments are normative FS text whose entire justification is one document —
/// the unpublished oracle-probe record FS-04-open-1-8 — recording what licensed Excel did with
/// nine committed workbooks. The driver survives, so the observations CAN be re-derived; but they
/// can only be re-derived against the bytes they were taken from. This class protects that pairing,
/// on the model <see cref="Fs04Open9ProbeEvidenceTests"/> established for open decision 9.
/// </para>
/// <para>Four kinds of drift would each leave the FS citing evidence about something else:</para>
/// <list type="bullet">
/// <item>an input regenerated or edited, so a recorded SHA-256 describes other bytes;</item>
/// <item>a constant edited in FS-04 without the record, or in the record without FS-04, so the
/// normative value and its evidence diverge silently;</item>
/// <item>an Open-decisions row struck as resolved without its evidence, or left open after being
/// settled;</item>
/// <item>a row that is <b>queued to the FS-13 rig</b> quietly acquiring a dev-box answer — the one
/// failure the RE-34 precedent exists to prevent, and the one nothing else in the tree would
/// notice.</item>
/// </list>
/// </summary>
public sealed class Fs04ProbeEvidenceTests
{
    private const string ProbeRecord = "docs/internal/oracle-probes/FS-04-open-1-8.md";

    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";

    private const string Driver = "tools/oracle-probe/fs04-open-1-8.ps1";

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
        @"spec/fixtures/[A-Za-z0-9._/-]+\.(?:xlsx|md)|docs/internal/oracle-probes/[A-Za-z0-9._-]+\.md|tools/oracle-probe/[A-Za-z0-9._-]+\.(?:ps1|md)",
        RegexOptions.None);

    [Fact]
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

    [Fact]
    public void The_record_names_exactly_the_nine_committed_probe_inputs()
    {
        // Guards the other direction: an input added to the family and probed without being
        // recorded, or a recorded path that no longer exists. The two queued inputs are in the
        // table too — their bytes still have to be the bytes the rig will run.
        RecordedHashes().Keys.Order(StringComparer.Ordinal).ShouldBe(
            CfProbeFixtures.All.Select(static fixture => $"spec/fixtures/{fixture}/input.xlsx")
                .Order(StringComparer.Ordinal));
    }

    [Fact]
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

        // And nothing anywhere in the record that is not one of the nine.
        foreach (Match literal in Sha256Literal.Matches(Doc(ProbeRecord)))
        {
            committed.Values.ShouldContain(literal.Value, $"{ProbeRecord} states an unknown hash");
        }
    }

    [Fact]
    public void FS_04_carries_no_hash_at_all()
    {
        // Deliberate, and the reason every hash above lives in the record and the READMEs instead.
        // FS-04 is normative prose read by implementers; a hash there would have to be updated by
        // anyone regenerating any of ten CF inputs, and `Fs04Open9ProbeEvidenceTests` already holds
        // every SHA-shaped literal in this file to open decision 9's input. Two probes cannot both
        // satisfy that rule, so this one states none.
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

    [Theory]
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
    /// leaving Open 15's copy of the phrase alone passes every other test in this file.
    /// </remarks>
    [Theory]
    [MemberData(nameof(SettledRows))]
    public void Every_settled_rows_constant_is_stated_outside_the_open_decisions_table(string row)
    {
        (string _, string _, string[] constants) = Array.Find(Settled, entry => entry.Row == row);

        // The Open-decisions table removed, so what is left is the prose the rule is stated in.
        string normative = Flat(string.Join(
            '\n',
            Doc(Fs04).Split('\n').Where(static line => !OpenDecisionRow.IsMatch(line))));

        foreach (string constant in constants)
        {
            normative.ShouldContain(
                constant,
                Case.Sensitive,
                $"FS-04 must state row {row}'s constant in the section that owns the rule, "
                    + $"not only in its Open-decisions row: {constant}");
        }
    }

    [Fact]
    public void The_two_queued_rows_stay_open_and_say_where_they_are_queued_to()
    {
        // The failure this class exists for. A dev-box answer quietly landing on a locale-variant
        // or pinned-provenance row is exactly what the RE-34 precedent forbids, and nothing else in
        // the tree would see it: two of these rows have workbooks, a driver that can open them, and
        // six sibling rows that were settled the same afternoon.
        //
        // Row 12 is here even though it has no workbook of its own — it extends Open 4's — because
        // it is a rig row for the same reason rows 3 and 11 are, and a row nobody guards is the one
        // a later probe answers on a dev box without noticing. Rows 13 and 14 are open too and are
        // deliberately NOT here: both are dev-box-eligible, so settling either the way this probe
        // settled 1-8 is correct rather than a violation.
        foreach (string row in new[] { "3", "11", "12" })
        {
            string text = Row(row);

            text.ShouldNotContain("**Resolved**", Case.Sensitive, $"row {row} is queued, not settled");
            text.ShouldContain("queued", Case.Insensitive, $"row {row} must say it is queued");
            text.ShouldContain("FS-13", Case.Sensitive);
        }

        // The generator and the FS have to agree on WHICH two, or a third row could be queued in
        // prose while its probe runs anyway.
        CfProbeFixtures.QueuedToRig.ShouldBe(
        [
            CfProbeFixtures.TextRuleNumericSerialization,
            CfProbeFixtures.NegativeBorderColorAbsent,
        ]);

        // The driver is the enforcement: its display/export verbs must not name them. Asserted on
        // the script text because there is no other gate on a dev-box run.
        string driver = Doc(Driver);
        foreach (string fixture in CfProbeFixtures.QueuedToRig)
        {
            driver.ShouldContain($"Fixture = '{fixture}'; Kind = 'queued'", Case.Sensitive);
        }
    }

    [Fact]
    public void The_record_states_the_same_observed_build_as_every_document_that_cites_it()
    {
        // No pinned-channel re-baseline has been run (FS-13 §2.4), so every claim here is
        // build-scoped. A document that dropped or changed the build would be over-claiming.
        Doc(ProbeRecord).ShouldContain(ObservedBuild, Case.Sensitive);
        Doc(Fs04).ShouldContain(ObservedBuild, Case.Sensitive);
        Doc(ProbeRecord).ShouldContain("No pinned rig exists yet", Case.Sensitive);
    }

    [Fact]
    public void The_trail_cross_references_resolve_to_files_that_exist()
    {
        // A citation to a moved or renamed artefact is how an evidence trail rots quietly.
        string[] documents =
        [
            ProbeRecord,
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
        Doc(ProbeRecord).ShouldContain(Driver, Case.Sensitive);
    }

    [Fact]
    public void The_record_claims_exactly_the_two_read_out_paths_it_has()
    {
        // The count is the shape of claim `Fs04Open9ProbeEvidenceTests` was written to protect
        // after a review found that record claiming three paths when the third produced blank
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

    [Fact]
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

    /// <summary>A top-level numbered list item — one read-out path in the record's §1.1.</summary>
    private static readonly Regex NumberedPath = new(@"^\d+\. \*\*", RegexOptions.Multiline);

    /// <summary>
    /// Any row of the Open-decisions table, open (<c>| 3 |</c>) or struck (<c>| ~~3~~ |</c>) —
    /// deliberately broader than <see cref="Row"/>, which resolves one row by its number.
    /// </summary>
    private static readonly Regex OpenDecisionRow = new(@"^\|\s*(?:~~)?\d+(?:~~)?\s*\|", RegexOptions.None);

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

    private static string RepoFile(string relative) =>
        Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static string Doc(string relative) => File.ReadAllText(RepoFile(relative));

    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
