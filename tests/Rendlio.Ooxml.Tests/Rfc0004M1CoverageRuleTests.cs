using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Holds RFC-0004 and FS-13 §1.7 to <c>spec/features.yaml</c>. The RFC states FS-13 §1.7's M1
/// coverage rule is unsatisfiable (FS-13 <c>OPEN-18</c>) and asks a steward to rule on it; the
/// argument rests on two hand-transcribed lists — Appendix A's 41 feature IDs, and the 10 of those
/// that have no fixture either — copied into two documents and joined to the registry by nothing.
/// </summary>
/// <remarks>
/// <para>The no-fixture count is the number the ruling actually turns on, because it prices the
/// RFC's recommended shape (point the 41 at §1.1's fixture tier), and it has already been wrong
/// once: <c>OPEN-18</c> was filed claiming "39 of the 41 already have one", and §2.4 corrects that
/// to the value measured on the day — which is why no number is written down here.
/// A transcription that was wrong when filed and is re-derived from a registry that moves every
/// time a fixture lands is exactly the thing that should not be guarded by proof-reading.</para>
/// <para><strong>This suite does not freeze the number — it makes drift loud.</strong> Every count
/// is derived from <c>spec/features.yaml</c> at run time, so landing a fixture for one of the 41
/// reds these tests and names the id; the fix is to update both documents' lists, not the test.
/// That is the coupling the RFC asks for in its own words: §2.4 tells the steward to take a fresh
/// measurement "rather than the number printed here", which is only safe advice if a stale printed
/// number cannot survive in the tree. RE-676 is the precedent — it landed
/// <c>spec/fixtures/PDF/clip-nesting</c> and moved the count from 12 to 11 while the document was
/// in review, and nothing but a reviewer noticed.</para>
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
    private const string Fs13NoFixtureLead = "have no fixture to be pointed at:";

    /// <summary>The harness verb FS-13 §1.7 names as the enforcement of its own rule.</summary>
    private const string CoverageVerb = "coverage";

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

    [Fact]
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
    /// FS-13 §1.7's second finding, as a tripwire rather than as an audit: the section names
    /// <c>harness coverage</c> as what enforces its own rule, and no workflow runs it. The RFC §4
    /// asks for the schedule to land with whatever settles <c>OPEN-18</c>, so the day it is wired
    /// this test reds and points at the two paragraphs that then stop being true.
    /// </summary>
    [Fact]
    public void No_workflow_invokes_the_harness_coverage_verb()
    {
        string[] files = [.. Directory.EnumerateFiles(
            Path.Combine(RepoPaths.Root, Workflows.Replace('/', Path.DirectorySeparatorChar)),
            "*.yml")];
        files.ShouldNotBeEmpty($"No workflows found under {Workflows}/ to scan.");

        // Positive control. The detector reads a verb the way corpus-nightly.yml writes one, and a
        // detector that has stopped matching anything would pass this test by finding nothing.
        string nightly = File.ReadAllText(files.Single(static path =>
            Path.GetFileName(path).Equals("corpus-nightly.yml", StringComparison.Ordinal)));

        foreach (string control in new[] { "validate", "run" })
        {
            Invocations(nightly, control).ShouldNotBeEmpty(
                $"The verb detector no longer finds '{control}' in corpus-nightly.yml, so its "
                + $"verdict on '{CoverageVerb}' is worth nothing. Fix the detector, not the count.");
        }

        foreach (string path in files)
        {
            Invocations(File.ReadAllText(path), CoverageVerb).ShouldBeEmpty(
                $"{Path.GetFileName(path)} now invokes 'harness {CoverageVerb}'. {Fs13} §1.7 "
                + $"and {Rfc0004} §4 both state that no workflow does — update them in the "
                + "change that wires it, which is the change RFC-0004 §4 asks for.");
        }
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
    /// </summary>
    [Theory]
    [InlineData(Rfc0004, Section24, @"\*\*(?<n>\d+) of the 41 have no fixture at all\.\*\*")]
    [InlineData(Rfc0004, Section24, @"these are the (?<n>\d+) that fall inside the 41")]
    [InlineData(Rfc0004, Section24, @"It reads (?<n>\d+) as of RE-\d+")]
    [InlineData(Rfc0004, Section24, @"Note the shape of the (?<n>\d+):")]
    [InlineData(Rfc0004, Section24, @"so the (?<n>\d+) rows above are printed")]
    [InlineData(Rfc0004, Section24, @"those (?<n>\d+) M1 ids are held by no oracle")]
    [InlineData(Rfc0004, Section31, @"(?<n>\d+) of them are in fact covered by nothing already")]
    [InlineData(Rfc0004, Section32, @"for (?<n>\d+) ids the destination is currently empty")]
    [InlineData(Rfc0004, Section32, @"deferring (?<n>\d+) fixtures")]
    [InlineData(Rfc0004, Section34, @"§2\.4's (?<n>\d+) stay visible")]
    [InlineData(Rfc0004, Section5, @"The (?<n>\d+) IDs of §2\.4")]
    [InlineData(Rfc0004, Section6, @"that (?<n>\d+) of the 41 have no fixture \(§2\.4")]
    [InlineData(Fs13, Fs13Section17, @"(?<n>\d+) of the 41 have no fixture to be pointed at")]
    [InlineData(Fs13, Fs13Section17, @"those (?<n>\d+) M1 ids are held by no oracle")]
    [InlineData(Fs13, Fs13OpenDecisions, @"the remaining (?<n>\d+) are listed in §1\.7")]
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
    [InlineData(Rfc0004, Section24, @"\*\*(?<n>\d+)\*\* of the 41 have a fixture, not 39")]
    [InlineData(Rfc0004, Section6, @"the corrected (?<n>\d+)-not-39")]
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

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));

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
}
