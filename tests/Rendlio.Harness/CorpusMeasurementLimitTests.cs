using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// The two things this corpus's measurement cannot say, held to the documents that say so.
/// </summary>
/// <remarks>
/// <para>Both are limits rather than results, and both live only in prose today. RUBRIC §8 has two
/// requirements and <c>tools/corpus-mirror/flagging-probe.ps1</c> measures one of them, because the
/// other needs a render in the <c>ofl-only</c> profile: <c>sheets convert</c> has no font-profile
/// selector (FS-10 §2) and that profile's faces are fetched into a git-ignored directory (ADR-014).
/// <c>convert</c> itself paginates and emits PDF and PNG today — the older reading here, that it
/// "has no layout stage and no output stage in this build", was RE-886's line and was corrected by
/// RE-1157. And <c>F-REC-missing-cache</c> is an M1 feature whose specified behaviour is to differ from
/// its own oracle, so the files carrying it score a standing CRITICAL for behaviour FS-11 asked
/// for — FS-13 <c>OPEN-19</c>.</para>
/// <para><strong>Why prose is not enough.</strong> A limit that is only written down goes stale
/// silently: the probe could grow a <c>convert</c> mode and leave three documents describing a
/// diagnose-only reading, or a later batch could admit a fifth file carrying the tag and leave
/// <c>OPEN-19</c> saying four. That second one is not hypothetical — the count these assertions pin
/// was itself a correction, from three to four, and the document it corrected had stated three since
/// the batch landed. Nothing in this repository reads either number: <c>harness validate</c> checks
/// an entry's id, hash, size class, locale, tags and permission reference, and no gate reads the
/// probe's report at all.</para>
/// <para>The behavioural half — running the probe and the rebuild and asserting on what they
/// write — needs a PowerShell harness, a built CLI and a staged corpus, and is tracked separately.
/// These are censuses over committed text and the corpus-intake records, which is what can be held
/// without any of that. The sibling suite <see cref="PoiBatchRecordTests"/> covers the batch record
/// itself.</para>
/// <para>The corpus-intake records and the batch summary are unpublished and this repository does not
/// carry them, so every census here that reads one is skipped; the probe-script census still runs.
/// </para>
/// </remarks>
public sealed class CorpusMeasurementLimitTests
{
    private const string Probe = "tools/corpus-mirror/flagging-probe.ps1";
    private const string ProbeReadme = "tools/corpus-mirror/README.md";
    private const string Reading = "gap-batch-2-flagging.json";
    private const string Summary = "gap-batch-2.md";
    private const string PoiRecord = "poi-batch-1.json";
    private const string GapRecord = "gap-batch-2.json";

    /// <summary>
    /// The readings §3.1 presents as current, each measured over a mirror no checkout holds.
    /// </summary>
    /// <remarks>
    /// The first two are the probe's own output — whole mirror and POI half — and the third is the
    /// <c>convert</c> cross-check that tests what an <c>unreported</c> classification is worth.
    /// <see cref="Reading"/> is deliberately not among them: it is the superseded 2026-10-30 artifact,
    /// kept exactly as it was taken, and <see cref="The_committed_reading_carries_neither_scope_field_nor_the_absence_split"/>
    /// is what holds it to that.
    /// </remarks>
    private static string[] CurrentReadings { get; } =
    [
        "mirror-360-flagging.json",
        "poi-batch-1-flagging.json",
        "absence-convert-crosscheck.json",
    ];

    /// <summary>The feature whose specified behaviour differs from its own oracle (FS-11).</summary>
    private const string SpecifiedMismatch = "F-REC-missing-cache";

    /// <summary>
    /// The subject of §8's unmeasured half: the <c>ofl-only</c> profile's substituted-font list.
    /// </summary>
    /// <remarks>
    /// Named rather than paraphrased because it is the thing that distinguishes the two halves. A
    /// probe that measured it would stop saying this, which is the signal these assertions carry.
    /// </remarks>
    private const string UnmeasuredSubject = "fonts.substitutions";

    /// <summary>
    /// The absent tag every document naming the split uses as its <c>unreported</c> example.
    /// </summary>
    private const string StandingUnreported = "F-LAY-halign-justify";

    /// <summary>
    /// The probe's report declares which half of RUBRIC §8 the numbers in it cover.
    /// </summary>
    /// <remarks>
    /// §8 asks two things: that every tag in O(f) appear in <c>features[]</c> with a non-rendered
    /// status and a count of at least one, and that in the <c>ofl-only</c> profile every substituted
    /// font also appear in <c>fonts.substitutions</c>. Only the first is observable through
    /// <c>diagnose</c>. So for as long as the probe's <c>mode</c> is <c>diagnose</c> its report has to
    /// say that in the artifact, where a reader of the numbers is, rather than only in a paragraph
    /// they would have to go and find. Teaching the probe <c>convert</c> changes <c>mode</c>, and the
    /// rule below lifts with it.
    /// </remarks>
    [Fact]
    public void The_probe_report_declares_which_half_of_rubric_8_it_measured()
    {
        Dictionary<string, string> document = ProbeDocument();

        // Positive control: the block is parsed out of the script, so a rename would otherwise
        // leave every assertion below reading an empty dictionary.
        document.Keys.ShouldContain("schemaVersion", $"{Probe} writes no schemaVersion");
        document.Keys.ShouldContain("rows", $"{Probe} writes no rows");

        document["mode"].ShouldBe(
            "'diagnose'",
            $"{Probe}'s mode changed. If it now runs convert, RUBRIC §8's second half became "
                + "measurable — re-run it, and move the three documents that call this reading "
                + "diagnose-only.");

        document.Keys.ShouldContain(
            "measured",
            $"{Probe} states no `measured`, so its report does not say what its numbers cover");
        document.Keys.ShouldContain(
            "notMeasured",
            $"{Probe} runs diagnose and states no `notMeasured`. §8's {UnmeasuredSubject} half is "
                + "not a half that came out clean; it is a half nobody has looked at, and a report "
                + "that does not say so reads as §8 having been checked.");

        document["notMeasured"].ShouldContain(
            UnmeasuredSubject,
            Case.Sensitive,
            $"{Probe}'s notMeasured does not name {UnmeasuredSubject}, which is the half a "
                + "diagnose-only run cannot see");
    }

    /// <summary>
    /// The two documents describing the probe state the schema version the probe writes, and the
    /// one the committed reading carries.
    /// </summary>
    /// <remarks>
    /// Both numbers are load-bearing: the reading committed on 2026-10-30 predates the
    /// <c>absence</c> split and the two scope fields, so a reader has to be told that the artifact
    /// in the tree is not the shape the script now writes. Two documents agreeing with the script is
    /// what makes either number evidence rather than a digit in a file.
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void The_documents_state_the_probe_schema_the_script_writes_and_the_reading_carries()
    {
        string written = ProbeDocument()["schemaVersion"];
        string carried = ReadingSchemaVersion().ToString(System.Globalization.CultureInfo.InvariantCulture);

        foreach (string path in new[] { ProbeReadme, Summary })
        {
            string[] stated =
            [
                .. Regex.Matches(Read(path), @"`schemaVersion` (?<version>[0-9]+)")
                    .Select(match => match.Groups["version"].Value)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];

            // Positive control: a document that stopped mentioning the schema at all would
            // otherwise satisfy the subset check below by saying nothing.
            stated.ShouldNotBeEmpty($"{path} no longer states a schemaVersion for the probe");

            string[] strangers = [.. stated.Where(version =>
                !string.Equals(version, written, StringComparison.Ordinal)
                && !string.Equals(version, carried, StringComparison.Ordinal))];

            strangers.ShouldBeEmpty(
                $"{path} states schemaVersion {string.Join(", ", strangers)}, and the only two live "
                    + $"values are {written} (what {Probe} writes) and {carried} (what {Reading} "
                    + "carries). A third is a cardinal nobody moved.");
        }
    }

    /// <summary>
    /// The committed reading is the older shape the documents call it — no scope fields, and no
    /// per-tag <c>absence</c>.
    /// </summary>
    /// <remarks>
    /// The probe writes over its report in place, so a re-run against a corpus staged today would
    /// replace this artifact with a <c>schemaVersion</c> 2 one and leave two documents describing a
    /// file that no longer exists. <c>corpus/</c> is git-ignored, the report is not, and nothing
    /// else in the repository reads it — so this census is the only thing that would notice.
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void The_committed_reading_carries_neither_scope_field_nor_the_absence_split()
    {
        using var reading = JsonDocument.Parse(File.ReadAllBytes(Absolute(Reading)));
        JsonElement root = reading.RootElement;

        JsonElement[] rows = [.. root.GetProperty("rows").EnumerateArray()];

        // Positive control: an empty report satisfies every "no tag carries" below.
        rows.Length.ShouldBeGreaterThan(0, $"{Reading} holds no rows, so this census read nothing");
        rows.Length.ShouldBe(
            root.GetProperty("files").GetInt32(),
            $"{Reading} disagrees with itself about how many files it measured");

        ReadingSchemaVersion().ShouldBe(
            1,
            $"{Reading} is no longer the 2026-10-30 reading. If the probe was re-run, say so in "
                + $"{ProbeReadme} and in {Summary} §3.1 — both call this artifact the older shape.");

        foreach (string field in new[] { "measured", "notMeasured" })
        {
            root.TryGetProperty(field, out _).ShouldBeFalse(
                $"{Reading} carries `{field}`, so it is not the schemaVersion 1 reading "
                    + $"{ProbeReadme} describes");
        }

        string[] withAbsence =
        [
            .. rows
                .Where(row => row.GetProperty("tags").EnumerateArray()
                    .Any(tag => tag.TryGetProperty("absence", out _)))
                .Select(row => row.GetProperty("id").GetString() ?? "(no id)")
                .Order(StringComparer.Ordinal),
        ];

        withAbsence.ShouldBeEmpty(
            $"{Reading} carries the absence split, which arrived after it. {Summary} §3.1 says the "
                + "chart and image reading in its table was made by hand against a report that has "
                + "no such field.");
    }

    /// <summary>
    /// Every id the current readings measure is still beyond the release under test, so the
    /// populations they report are the populations this tree would produce.
    /// </summary>
    /// <remarks>
    /// <para><strong>What goes stale, and why nothing else sees it.</strong> The probe's population
    /// is one line — <c>$milestones[$_] -ne 'M1'</c> in <see cref="Probe"/> — so a file's <em>O(f)</em>
    /// is whatever of its sidecar tags <c>spec/features.yaml</c> still puts beyond M1. Promote an id
    /// to M1 and every row carrying it leaves the population silently: the artifact on disk keeps
    /// them, the prose keeps counting them, and the reading stops being one this tree can reproduce.
    /// No other census can catch it. <see cref="The_absent_tag_the_documents_call_unreported_is_referenced_by_a_front"/>
    /// reads §3.1's <em>tables</em>, and an id that leaves the population is usually named in prose;
    /// the probe itself needs a <c>corpus/</c> mirror, which FS-13 §1.1 keeps out of git, so it runs
    /// on no gate. These two files are committed, which is what makes the question answerable here.
    /// </para>
    /// <para><strong>This is not hypothetical.</strong> It is the defect that reached the suite:
    /// <c>F-SEC-image-guard</c> was M1S when the readings were taken and is M1 on the base they were
    /// committed onto, so the artifacts' 21 <c>unreferenced</c> absences are 0 on this tree and the
    /// eight always-absent ids §3.1 lists are seven. A promotion is a legitimate thing for another
    /// change to do — the fix is to re-run the probe and re-take the paragraphs, never to hold an id
    /// back.</para>
    /// <para><strong>Deliberately the probe's own rule and not a copy of its result.</strong> This
    /// asserts nothing about which ids should be in the population, only that the registry and the
    /// committed readings still agree about the population's boundary. A reading re-taken after a
    /// promotion passes with a different id set, which is the point.</para>
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void Every_id_the_current_readings_measure_is_still_beyond_the_release_under_test()
    {
        Dictionary<string, string> milestones = Milestones();

        foreach (string reading in CurrentReadings)
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(Absolute(reading)));

            string[] measured =
            [
                .. document.RootElement.GetProperty("rows").EnumerateArray()
                    .SelectMany(static IEnumerable<JsonElement> (row) =>
                        row.TryGetProperty("tags", out JsonElement tags)
                            ? tags.EnumerateArray()
                            : [row])
                    .Select(static tag => tag.GetProperty("featureId").GetString() ?? string.Empty)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];

            // Positive control: an artifact this census read nothing out of satisfies every rule below.
            measured.Length.ShouldBeGreaterThan(
                0,
                $"{reading} names no feature id, so this census read nothing out of it");

            string[] strangers = [.. measured.Where(id => !milestones.ContainsKey(id))];
            strangers.ShouldBeEmpty(
                $"{reading} measures {string.Join(", ", strangers)}, which spec/features.yaml does "
                    + "not declare. An id the registry dropped cannot be in any O(f) either.");

            string[] promoted = [.. measured.Where(id => milestones[id] == "M1")];
            promoted.ShouldBeEmpty(
                $"{reading} measures {string.Join(", ", promoted)}, which spec/features.yaml now "
                    + $"puts at M1. {Probe} builds its population from the tags a file carries whose "
                    + "milestone is not M1, so those rows are no longer in O(f) and this reading is "
                    + $"not one this tree reproduces. Re-run the probe over a rebuilt mirror and "
                    + $"re-take {Summary} §3.1 and {ProbeReadme} §2 from the run — the per-tag "
                    + "absence totals and the always-absent id list both move with it.");
        }
    }

    /// <summary>
    /// The tag the documents call the standing <c>unreported</c> example really is referenced by a
    /// front, so the probe's absence split lands it on that side.
    /// </summary>
    /// <remarks>
    /// <para>This is the one assertion here that holds a claim about the product rather than about
    /// two documents agreeing. The split exists because <c>absent</c> was two findings read as one:
    /// <c>unreferenced</c> means no front names the id, so nothing detects the construct and no
    /// stage of any build would report it — a gap against "no silent approximation".
    /// <c>unreported</c> means a front does name it and <c>diagnose</c> did not reach that stage,
    /// which is a statement about the measurement instead.</para>
    /// <para>Three documents — the probe's own header, <c>tools/corpus-mirror/README.md</c> §2 and
    /// <c>gap-batch-2.md</c> §3.1 — name <see cref="StandingUnreported"/> as the example of the
    /// second, on the strength of <c>Rendlio.Layout</c>'s cell-content pass emitting it
    /// <c>approximated</c> at LAYOUT. Remove that reference and all three become wrong while the
    /// split still looks like it works, because every absence would simply classify the other way.
    /// The example was <c>F-LAY-bw-draft</c>, on <c>PageSetupResolver</c>'s strength, until RE-1458
    /// gave <c>diagnose</c> the print-settings classification that reports it; the 2026-10-11
    /// re-take (RE-1253) found it reported on both its carriers and moved all three documents to
    /// the one absent row whose class is still the measurement's.</para>
    /// <para><strong>Deliberately not pinned:</strong> which of the other absent tags is
    /// <c>unreferenced</c>. §3.1's table found no <c>F-CHT-*</c> or <c>F-IMG-*</c> id referenced
    /// anywhere, and that was a product gap filed against the owning fronts — when one lands, the
    /// table is what should be re-measured, not this test.</para>
    /// <para><strong>They have all landed (re-measured 2026-11-12, RE-622).</strong> The charts
    /// front, the media front and FS-03 §8's cell-content pass each referenced one of the three, and
    /// §8 was the last: <em>every</em> tag §3.1 tables now classifies <c>unreported</c>. So the split
    /// can no longer be exercised in both directions <em>by that table</em>, and pinning that it is
    /// would be pinning a product gap open. The two directions are pinned where they still hold —
    /// on the classifier itself, over the registry, which is what the table was ever standing in for.
    /// The table's own assertion now records the fact that closed the gap.</para>
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void The_absent_tag_the_documents_call_unreported_is_referenced_by_a_front()
    {
        Dictionary<string, string> constants = FeatureConstants.Value;
        HashSet<string> referenced = ReferencedConstants.Value;

        // The probe's own two positive controls, which is why they are these numbers: a constant
        // map or a reference scan that read nothing would call every absence a product gap.
        constants.Count.ShouldBeGreaterThan(100, "src/Rendlio.Report/Features.g.cs did not read");
        referenced.Count.ShouldBeGreaterThan(20, "no Features.* reference was found under src/");

        Absence(StandingUnreported).ShouldBe(
            "unreported",
            $"no file under src/ references {StandingUnreported}'s Features constant, so the probe "
                + $"would call it unreferenced — a product gap. {Probe}, {ProbeReadme} §2 and "
                + $"{Summary} §3.1 all name it as the example of the other case.");

        string[] tabled = AbsentTagsInSummary();

        // Positive control: the §3.1 table is read out of the summary, so a table that moved would
        // otherwise leave the split below asserted over an empty set.
        tabled.ShouldNotBeEmpty($"{Summary} §3.1 no longer tables the absent tags");
        tabled.ShouldContain(
            StandingUnreported,
            $"{Summary} §3.1's absent table no longer names {StandingUnreported}");

        string[] strangers = [.. tabled.Where(id => !constants.ContainsKey(id)).Order(StringComparer.Ordinal)];
        strangers.ShouldBeEmpty(
            $"{Summary} §3.1 tables {string.Join(", ", strangers)}, which spec/features.yaml does "
                + "not declare — a mistyped id in a finding reads as a real one");

        // The split still has to be able to produce both answers, or it is not drawing a line. It is
        // asserted over the registry rather than over §3.1's table, because every tag that table
        // holds is referenced now — see the remarks. The registry is where an id no front names
        // still exists, and there is no need to say which: naming one would pin a front open.
        string[] registry = [.. constants.Keys.Select(Absence).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        registry.ShouldBe(
            ["unreferenced", "unreported"],
            ignoreOrder: true,
            customMessage: $"every id in spec/features.yaml classifies {string.Join("/", registry)}. "
                + "The split's whole point is that it is two findings, and one that only ever "
                + "produces one side is not drawing the line it claims to.");

        // And the table's own reading, which the fronts landing is what changed: none of its tags is
        // the "nothing detects it" gap any more. A tag falling back to `unreferenced` here would mean
        // a front stopped naming an id it names today — a regression, not a re-measurement.
        string[] classes = [.. tabled.Select(Absence).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        classes.ShouldBe(
            ["unreported"],
            customMessage: $"{Summary} §3.1's absent tags classify {string.Join("/", classes)}. Every "
                + "one of them is referenced by a front as of RE-622, which is what the table's "
                + "re-measurement note records; an `unreferenced` here is a front that stopped "
                + "naming an id, and the table should not be re-measured to accommodate it.");
    }

    /// <summary>
    /// The entries carrying the specified mismatch are the four <c>OPEN-19</c> names, and the
    /// feature is still the M1 that puts the case outside RUBRIC §8.
    /// </summary>
    /// <remarks>
    /// <c>OPEN-19</c>'s argument turns on the milestone: §8 is about tags <em>beyond</em> the release
    /// under test, so an M1 tag is outside it, and §11.3 is about a difference no rule captures,
    /// which C2 and C4 do capture. Retier the feature and §8 reaches the case and the row's reasoning
    /// dissolves. The four ids are the population that reasoning is about.
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void The_specified_mismatch_is_carried_by_the_four_entries_open_19_names()
    {
        Milestones().TryGetValue(SpecifiedMismatch, out string? milestone).ShouldBeTrue(
            $"spec/features.yaml no longer declares {SpecifiedMismatch}");
        milestone.ShouldBe(
            "M1",
            $"{SpecifiedMismatch} is now {milestone}. FS-13 OPEN-19 exists because an M1 tag is "
                + "outside RUBRIC §8's 'beyond the release under test' scope; beyond M1, §8 reaches "
                + "the case and the row's reasoning has to be rewritten.");

        JsonElement[] entries = AllEntries();

        // Positive control: both batch records are read, so a path that stopped resolving would
        // otherwise make the carrier set trivially empty.
        entries.Length.ShouldBe(360, "the two committed records hold the 360-file public mirror");

        string[] carriers = [.. entries.Where(Carries).Select(Id).Order(StringComparer.Ordinal)];

        carriers.ShouldBe(
            ["PUB-0254", "PUB-0338", "PUB-0339", "PUB-0340"],
            ignoreOrder: false,
            customMessage: $"{SpecifiedMismatch} is carried by {carriers.Length} entries "
                + $"({string.Join(", ", carriers)}). FS-13 OPEN-19 and {Summary} §6.2 both state the "
                + "population by name and by count; a batch that admits another one has to move "
                + "them. Only this batch's own files were opened in desktop Excel, so a new "
                + "carrier's difference is expected rather than measured.");
    }

    /// <summary>
    /// None of the four carries a tag beyond this release, so RUBRIC §7.3 rule 3 excludes none of
    /// them and all four sit in the G1 denominator.
    /// </summary>
    /// <remarks>
    /// This is the half of <c>OPEN-19</c> that makes it a standing cost rather than a curiosity. §7.3
    /// keeps stretch content out of the denominator; a file whose only non-M1 tag were this one
    /// would be excluded by that rule and score nothing. All four are M1 throughout, so each scores
    /// the CRITICAL on every run, attributed to the engine, for behaviour FS-11 specifies.
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void No_entry_carrying_the_specified_mismatch_is_excluded_from_the_denominator()
    {
        Dictionary<string, string> milestones = Milestones();
        JsonElement[] carriers = [.. AllEntries().Where(Carries)];

        carriers.Length.ShouldBe(4, "the carrier set is pinned by name in the sibling assertion");

        foreach (JsonElement entry in carriers)
        {
            string[] tags = Tags(entry);
            tags.ShouldNotBeEmpty($"{Id(entry)} states no features");

            string[] strangers = [.. tags.Where(tag => !milestones.ContainsKey(tag)).Order(StringComparer.Ordinal)];
            strangers.ShouldBeEmpty(
                $"{Id(entry)} is tagged {string.Join(", ", strangers)}, which spec/features.yaml "
                    + "does not declare");

            string[] beyond =
            [
                .. tags
                    .Where(tag => !string.Equals(milestones[tag], "M1", StringComparison.Ordinal))
                    .Order(StringComparer.Ordinal),
            ];

            beyond.ShouldBeEmpty(
                $"{Id(entry)} now carries {string.Join(", ", beyond)} beyond M1, so RUBRIC §7.3 "
                    + "rule 3 excludes it from the G1 denominator. FS-13 OPEN-19 states that none "
                    + "of the four is excluded, which is what makes the CRITICAL a standing cost.");
        }
    }

    /// <summary>
    /// FS-13 <c>OPEN-19</c> and the batch summary state the count the records actually carry.
    /// </summary>
    /// <remarks>
    /// Both documents spell the number as an English cardinal, which no schema and no gate reads.
    /// The one they spell today is itself a correction — the summary said three from the batch
    /// landing until the fourth carrier was counted — so this is the assertion that would have
    /// caught the original.
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void The_open_row_and_the_summary_spell_the_carrier_count_the_records_hold()
    {
        int measured = AllEntries().Count(Carries);
        string[] carriers = [.. AllEntries().Where(Carries).Select(Id)];

        string row = OpenRow("OPEN-19");
        Cardinal(row, @"\*\*(?<word>[A-Za-z]+)\*\* entries", $"FS-13 OPEN-19").ShouldBe(
            measured,
            $"FS-13 OPEN-19 states a carrier count the records do not: {measured} entries carry "
                + $"{SpecifiedMismatch}");

        string[] named =
        [
            .. Regex.Matches(row, @"PUB-[0-9]{4}")
                .Select(match => match.Value)
                .Distinct(StringComparer.Ordinal)
                .Where(id => !carriers.Contains(id, StringComparer.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        named.ShouldBeEmpty(
            $"FS-13 OPEN-19 names {string.Join(", ", named)}, which does not carry "
                + $"{SpecifiedMismatch} in either committed record");

        Cardinal(Read(Summary), @"there are (?<word>[a-z]+)\.", $"{Summary} §6.2").ShouldBe(
            measured,
            $"{Summary} §6.2's correction states a count the records do not");
    }

    /// <summary>The <c>$document</c> the probe writes its report from, as key to unparsed value.</summary>
    /// <returns>The ordered hashtable's entries, in the order the script lists them.</returns>
    /// <remarks>
    /// Read out of the script's text rather than by running it: this project references nothing and
    /// a run needs a built CLI and a staged corpus. Anchored on <c>$document</c> because the script
    /// builds several other <c>[ordered]@{}</c> literals for the per-tag verdicts.
    /// </remarks>
    private static Dictionary<string, string> ProbeDocument()
    {
        Match block = Regex.Match(
            Read(Probe),
            @"^\$document = \[ordered\]@\{\n(?<body>.*?)^\}",
            RegexOptions.Multiline | RegexOptions.Singleline);

        block.Success.ShouldBeTrue($"{Probe} builds no $document, so this census read nothing");

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in block.Groups["body"].Value.Split('\n'))
        {
            Match field = Regex.Match(line, @"^\s+(?<key>[A-Za-z][A-Za-z0-9]*)\s+=\s+(?<value>.+?)\s*$");
            if (field.Success)
            {
                fields[field.Groups["key"].Value] = field.Groups["value"].Value;
            }
        }

        return fields;
    }

    /// <summary>The schema version the committed reading declares.</summary>
    /// <returns>The value of its <c>schemaVersion</c>.</returns>
    private static int ReadingSchemaVersion()
    {
        using var reading = JsonDocument.Parse(File.ReadAllBytes(Absolute(Reading)));
        return reading.RootElement.GetProperty("schemaVersion").GetInt32();
    }

    /// <summary>Every feature id §3.1's absent-tag table names.</summary>
    /// <returns>The ids, deduplicated, in document order.</returns>
    /// <remarks>
    /// Scoped to §3's section so a backticked id elsewhere in the summary cannot join the set. The
    /// table's first cell is the only one holding ids; the milestone and count cells hold neither.
    /// </remarks>
    private static string[] AbsentTagsInSummary()
    {
        string[] lines = Read(Summary).Split('\n');

        int start = Array.FindIndex(
            lines,
            static line => line.StartsWith("## 3. The honest-flagging population", StringComparison.Ordinal));
        start.ShouldBeGreaterThanOrEqualTo(0, $"{Summary} has no section 3 heading");

        int end = Array.FindIndex(lines, start + 1, static line => line.StartsWith("## ", StringComparison.Ordinal));
        if (end < 0)
        {
            end = lines.Length;
        }

        return
        [
            .. lines[start..end]
                .Where(static line => line.StartsWith("| `F-", StringComparison.Ordinal))
                .SelectMany(static line => Regex.Matches(line.Split('|')[1], @"F-[A-Za-z0-9-]+")
                    .Select(static match => match.Value))
                .Distinct(StringComparer.Ordinal),
        ];
    }

    /// <summary>Which side of the probe's absence split an id falls on.</summary>
    /// <param name="featureId">A feature id.</param>
    /// <returns><c>unreported</c> when a front names its constant, else <c>unreferenced</c>.</returns>
    private static string Absence(string featureId) =>
        FeatureConstants.Value.TryGetValue(featureId, out string? constant)
            && ReferencedConstants.Value.Contains(constant)
                ? "unreported"
                : "unreferenced";

    /// <summary>Every feature id paired with the generated constant that carries it.</summary>
    private static Lazy<Dictionary<string, string>> FeatureConstants { get; } = new(() =>
    {
        var constants = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(Absolute(GeneratedConstants)))
        {
            Match declaration = Regex.Match(
                line,
                @"public const string\s+(?<name>F_[A-Za-z0-9_]+)\s*=\s*""(?<id>F-[A-Za-z0-9-]+)""\s*;");
            if (declaration.Success)
            {
                constants[declaration.Groups["id"].Value] = declaration.Groups["name"].Value;
            }
        }

        return constants;
    });

    /// <summary>Every generated constant some front under <c>src/</c> references.</summary>
    /// <remarks>
    /// CONTRIBUTING.md makes the generated <c>Features.*</c> constants the only route to a feature id in
    /// engine code, so the qualified constant name is the whole question. The generated file is
    /// excluded: its own declarations are not a front referencing anything.
    /// </remarks>
    private static Lazy<HashSet<string>> ReferencedConstants { get; } = new(() =>
    {
        string generated = Absolute(GeneratedConstants);
        var referenced = new HashSet<string>(StringComparer.Ordinal);

        foreach (string file in Directory.EnumerateFiles(
            Path.Combine(HarnessFixturePaths.Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (string.Equals(file, generated, StringComparison.OrdinalIgnoreCase)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match reference in Regex.Matches(File.ReadAllText(file), @"Features\.(?<name>F_[A-Za-z0-9_]+)"))
            {
                referenced.Add(reference.Groups["name"].Value);
            }
        }

        return referenced;
    });

    private const string GeneratedConstants = "src/Rendlio.Report/Features.g.cs";

    /// <summary>Every registry id paired with its milestone, read from the committed YAML.</summary>
    /// <returns>Id to milestone.</returns>
    /// <remarks>Same line shape <see cref="CorpusSmokeSetTests"/> reads the area with.</remarks>
    private static Dictionary<string, string> Milestones()
    {
        var milestones = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string line in File.ReadAllLines(Path.Combine(HarnessFixturePaths.Root, "spec", "features.yaml")))
        {
            Match match = Regex.Match(
                line,
                @"^\s*-\s*\{\s*id:\s*(?<id>F-[A-Za-z0-9-]+)\s*,.*?milestone:\s*(?<milestone>[A-Za-z0-9]+)\s*,");
            if (match.Success)
            {
                milestones[match.Groups["id"].Value] = match.Groups["milestone"].Value;
            }
        }

        milestones.Count.ShouldBeGreaterThan(100, "spec/features.yaml did not read");
        return milestones;
    }

    /// <summary>Both batch records' entries, which together are the public mirror.</summary>
    /// <returns>Every entry of both committed records.</returns>
    private static JsonElement[] AllEntries() =>
        [.. Entries(PoiRecord), .. Entries(GapRecord)];

    /// <summary>One record's entries.</summary>
    /// <param name="relativePath">The record's file name.</param>
    /// <returns>Its <c>entries</c> array, detached from the document.</returns>
    private static JsonElement[] Entries(string relativePath)
    {
        using var record = JsonDocument.Parse(File.ReadAllBytes(Absolute(relativePath)));
        return [.. record.RootElement.GetProperty("entries").EnumerateArray().Select(entry => entry.Clone())];
    }

    /// <summary>Whether the entry's sidecar carries the specified-mismatch tag.</summary>
    /// <param name="entry">A record entry.</param>
    /// <returns><c>true</c> when its features hold it.</returns>
    private static bool Carries(JsonElement entry) =>
        Tags(entry).Contains(SpecifiedMismatch, StringComparer.Ordinal);

    /// <summary>The entry's sidecar tags.</summary>
    /// <param name="entry">A record entry.</param>
    /// <returns>Its <c>features</c> list, or empty when it states none.</returns>
    private static string[] Tags(JsonElement entry) =>
        entry.TryGetProperty("features", out JsonElement features) && features.ValueKind == JsonValueKind.Array
            ? [.. features.EnumerateArray().Select(feature => feature.GetString() ?? string.Empty)]
            : [];

    /// <summary>The entry's id.</summary>
    /// <param name="entry">A record entry.</param>
    /// <returns>Its id, or a placeholder when it states none.</returns>
    private static string Id(JsonElement entry) =>
        entry.TryGetProperty("id", out JsonElement id) ? id.GetString() ?? "(no id)" : "(no id)";

    /// <summary>One row of FS-13's Open-decisions table.</summary>
    /// <param name="openId">The row's id, e.g. <c>OPEN-19</c>.</param>
    /// <returns>The whole row line.</returns>
    private static string OpenRow(string openId)
    {
        string[] rows =
        [
            .. File.ReadAllLines(HarnessFixturePaths.Fs13)
                .Where(line => line.StartsWith($"| {openId} |", StringComparison.Ordinal)),
        ];

        rows.Length.ShouldBe(
            1,
            $"FS-13 states {rows.Length} rows for {openId}. The table's ids are its keys, and two "
                + "rows sharing one is what a clean auto-merge of two branches each adding a row "
                + "produces.");

        return rows[0];
    }

    /// <summary>An English cardinal a document spells, as a number.</summary>
    /// <param name="text">The document text.</param>
    /// <param name="pattern">A regex with a <c>word</c> group around the cardinal.</param>
    /// <param name="where">What to name in the failure, for a reader who has to go and find it.</param>
    /// <returns>The number the cardinal spells.</returns>
    private static int Cardinal(string text, string pattern, string where)
    {
        Match match = Regex.Match(text, pattern);
        match.Success.ShouldBeTrue($"{where} spells no cardinal matching /{pattern}/");

        string word = match.Groups["word"].Value.ToLowerInvariant();
        string[] cardinals = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"];

        int value = Array.IndexOf(cardinals, word);
        value.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{where} spells '{word}', which is not a cardinal this census can read");

        return value;
    }

    private static string Read(string relativePath) =>
        File.ReadAllText(Absolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// A repo-relative path, or — for a bare file name — an unpublished corpus-intake record.
    /// </summary>
    private static string Absolute(string relativePath) =>
        relativePath.Contains('/', StringComparison.Ordinal)
            ? Path.Combine(HarnessFixturePaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar))
            : HarnessFixturePaths.CorpusIntakeRecord(relativePath);
}
