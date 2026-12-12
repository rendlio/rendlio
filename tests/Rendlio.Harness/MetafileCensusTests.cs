using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// The metafile census instrument, held to what it is documented to do — and to the numbers three
/// documents state about it.
/// </summary>
/// <remarks>
/// <para><c>tools/corpus-mirror/metafile-census.ps1</c> is the measurement RE-1227 took to decide
/// whether <c>F-IMG-metafile</c> could ever leave <b>OUT</b>. Its two neighbours in that directory
/// are pinned by <see cref="CorpusMeasurementLimitTests"/> and <see cref="PoiBatchRecordTests"/>,
/// and both stop at a census over committed text because their behavioural half needs a built CLI
/// and a staged corpus. This one needs neither: it takes <c>-Root</c> at any tree, synthesises
/// nothing and calls nothing, so its behaviour can be held here, and the tree it walks can be
/// written byte by byte a few lines above the assertion.</para>
/// <para><strong>Why the behavioural half is worth having.</strong> The instrument reads
/// third-party bytes in which every length is file-supplied — <c>nSize</c>, <c>EMR_COMMENT</c>'s
/// <c>DataSize</c>, EMF+ <c>Size</c>, WMF <c>RecordSize</c>, and the uncompressed size a package's
/// central directory declares. Under <c>$ErrorActionPreference = 'Stop'</c> an <c>[int]</c> cast of
/// an out-of-range one is a terminating error, and a census that dies on file 200 of 360 has
/// measured nothing: the run exits 1 and writes no JSON at all, so the failure costs the whole
/// population rather than the one part. Both sites that could do it — the EMF+ walk's
/// <c>DataSize</c> and the package reader's declared part length — are covered by
/// <see cref="A_declared_length_that_does_not_fit_ends_the_stream_and_not_the_run"/>, which is a
/// regression test in the strict sense: over the tree it writes, the instrument as first committed
/// exits 1 with no output, and the instrument as it stands exits 0 and reports the malformed part
/// as a note.</para>
/// <para><strong>And why a positive control sits beside it.</strong> A walker that read nothing at
/// all would satisfy "did not die" perfectly.
/// <see cref="The_three_walkers_read_the_records_that_were_written"/> is what stops that:
/// the well-formed probes carry known records in all three vocabularies — including EMF+ records
/// inside an <c>EMR_COMMENT</c>, which is the path a census walking only the outer stream would
/// miss — and the histograms have to come back as written.</para>
/// <para><strong>The census over committed text is the other half.</strong> The three record-type
/// counts are restated in three places — the script's own header table, the directory README's §5
/// table, and FS-01 §2.1's paragraph — and the corpus population FS-01 states is a fact about two
/// committed intake records. Neither set is read by anything else in this repository, and a
/// cardinal nothing reads is a cardinal that goes stale in silence.</para>
/// <para>What is <em>not</em> asserted here: that 119, 70 and 58 are the sizes [MS-EMF], [MS-WMF]
/// and [MS-EMFPLUS] actually define. That is an external oracle, and the README §5 records the
/// scrape that produced each table so it can be re-taken. What these rows hold is that the three
/// documents and the three live tables agree with each other — which is the half that drifts when
/// somebody edits one of them.</para>
/// </remarks>
/// <param name="tree">The probe tree, written and censused once for the class.</param>
public sealed class MetafileCensusTests(CensusedProbeTree tree) : IClassFixture<CensusedProbeTree>
{
    /// <summary>The instrument.</summary>
    private const string Script = "tools/corpus-mirror/metafile-census.ps1";

    /// <summary>The README whose §5 describes it.</summary>
    private const string Readme = "tools/corpus-mirror/README.md";

    /// <summary>The section that carries the decision the census fed.</summary>
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";

    /// <summary>
    /// The two intake records that are the corpus population. Both are unpublished corpus-intake
    /// records this repository does not carry.
    /// </summary>
    private static readonly string[] IntakeRecords =
    [
        "poi-batch-1.json",
        "gap-batch-2.json",
    ];

    /// <summary>The tag an entry carries when it holds a metafile part.</summary>
    private const string MetafileTag = "F-IMG-metafile";

    /// <summary>The tag FS-01's second population clause counts.</summary>
    private const string EmbeddedObjectTag = "F-PARSE-embedded-objects";

    /// <summary>
    /// The three vocabularies are the size the script's tables actually are, and all three
    /// documents state that size.
    /// </summary>
    /// <remarks>
    /// The oracle is the census itself: <c>recordTypesInSpec</c> is <c>$EmfNames.Count</c> and its
    /// two siblings, counted by PowerShell out of the live hashtables, so it cannot drift from the
    /// tables the walkers resolve names against. Everything else here is prose about those tables,
    /// in three files, and prose is what drifts — a table gaining a row it should have had leaves
    /// three sentences wrong and nothing to say so.
    /// </remarks>
    [Fact]
    public void The_three_vocabularies_are_the_size_every_document_states()
    {
        JsonElement summary = tree.Census.RootElement.GetProperty("summary");

        (string Key, string Table, int Count)[] vocabularies =
        [
            ("emf", "EMF", summary.GetProperty("emf").GetProperty("recordTypesInSpec").GetInt32()),
            ("wmf", "WMF", summary.GetProperty("wmf").GetProperty("recordTypesInSpec").GetInt32()),
            ("emfPlus", @"EMF\+", summary.GetProperty("emfPlus").GetProperty("recordTypesInSpec").GetInt32()),
        ];

        // Positive control: a script whose tables had been emptied would otherwise agree with three
        // documents that had been emptied with it.
        foreach ((string key, _, int count) in vocabularies)
        {
            count.ShouldBeGreaterThan(
                50,
                $"{Script}'s {key} table holds {count} names, which is not a record vocabulary. "
                    + "The tables are scraped from the specification pages — README §5 has the "
                    + "extraction — and one that has lost its rows resolves every record to "
                    + "`EMR_0x…`.");
        }

        foreach ((string key, string table, int count) in vocabularies)
        {
            foreach (string document in new[] { Script, Readme })
            {
                MarkdownTableCount(Read(document), table, $"{document}'s {key} row")
                    .ShouldBe(
                        count,
                        $"{document} states a {key} vocabulary size that {Script}'s own table "
                            + $"contradicts — the table holds {count} names. Both this row and the "
                            + "table have to move together, and FS-01 §2.1 restates the same "
                            + "number a third time.");
            }
        }

        // FS-01 binds all three to their specification names in one sentence, so it is read as one.
        Match sentence = Regex.Match(
            Read(Fs01),
            @"\[MS-EMF\], \[MS-WMF\] and \[MS-EMFPLUS\] define (?<emf>[0-9]+), (?<wmf>[0-9]+) and "
                + @"(?<emfPlus>[0-9]+) record types respectively");

        sentence.Success.ShouldBeTrue(
            $"{Fs01} no longer states the three record-type counts in the shape this census reads. "
                + "The sentence is the evidence the metafile row stays OUT on; if it was "
                + "rewritten, move this pattern with it rather than dropping the number.");

        foreach ((string key, _, int count) in vocabularies)
        {
            int stated = int.Parse(sentence.Groups[key].Value, CultureInfo.InvariantCulture);
            stated.ShouldBe(
                count,
                $"{Fs01} §2.1 says [MS-{key.ToUpperInvariant()}] defines {stated} record types and "
                    + $"{Script}'s table holds {count}. The FS sentence is the public claim; the "
                    + "table is what the instrument can actually name.");
        }
    }

    /// <summary>
    /// The corpus population FS-01 §2.1 states is the one the committed intake records hold.
    /// </summary>
    /// <remarks>
    /// <para>"Nine entries in 360, seven of which also carry an embedded object" is the frequency
    /// half of the argument for leaving <c>F-IMG-metafile</c> OUT — the half that would change if a
    /// later batch admitted a run of metafile carriers. Nothing else reads it:
    /// <c>harness validate</c> checks an entry's id, hash, size class, locale, tags and permission
    /// reference, and no gate counts a tag across the population.</para>
    /// <para>Counted from the records rather than from a mirror on purpose. FS-13 §1.1 keeps
    /// <c>corpus/</c> out of git, so the workbooks themselves are absent from a fresh checkout and
    /// the intake records are the only committed statement of what is in the corpus.</para>
    /// </remarks>
    [Fact(Skip = HarnessFixturePaths.UnpublishedCorpusRecordSkip)]
    public void The_population_cardinals_fs01_states_are_the_ones_the_intake_records_hold()
    {
        Match sentence = Regex.Match(
            Read(Fs01),
            @"a corpus population of (?<carriers>[a-z]+) entries in (?<total>[0-9]+) carrying a "
                + @"metafile part, (?<both>[a-z]+) of which also carry an embedded object");

        sentence.Success.ShouldBeTrue(
            $"{Fs01} no longer states the metafile population in the shape this census reads. It is "
                + "the frequency half of the evidence the row stays OUT on — move the pattern with "
                + "the sentence rather than leaving the count unread.");

        List<JsonElement> entries = [];
        foreach (string record in IntakeRecords)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(HarnessFixturePaths.CorpusIntakeRecord(record)));
            entries.AddRange(document.RootElement.GetProperty("entries").EnumerateArray().Select(Clone));
        }

        int carriers = entries.Count(entry => HasTag(entry, MetafileTag));
        int both = entries.Count(entry => HasTag(entry, MetafileTag) && HasTag(entry, EmbeddedObjectTag));

        int statedTotal = int.Parse(sentence.Groups["total"].Value, CultureInfo.InvariantCulture);
        statedTotal.ShouldBe(
            entries.Count,
            $"{Fs01} §2.1 measures the metafile population against {statedTotal} corpus entries and "
                + $"the records hold {entries.Count} ({string.Join(" + ", IntakeRecords)}). A batch "
                + "landed or was withdrawn without the sentence moving.");

        Cardinal(sentence.Groups["carriers"].Value, $"{Fs01} §2.1's carrier count")
            .ShouldBe(
                carriers,
                $"{Fs01} §2.1 states a metafile-carrier count the intake records contradict: "
                    + $"{carriers} of the {entries.Count} entries carry {MetafileTag}. The "
                    + "frequency argument for leaving the row OUT rests on this number.");

        Cardinal(sentence.Groups["both"].Value, $"{Fs01} §2.1's embedded-object count")
            .ShouldBe(
                both,
                $"{Fs01} §2.1 states how many metafile carriers also hold an embedded object and "
                    + $"the records hold {both} ({MetafileTag} and {EmbeddedObjectTag} together).");
    }

    /// <summary>
    /// A length the file declares and the bytes do not support ends that stream, and nothing else.
    /// </summary>
    /// <remarks>
    /// <para>This is the regression. Over the tree the fixture writes, the instrument as first
    /// committed exits 1 and writes no JSON — once on <c>overrun.emf</c>'s
    /// <c>New-Object byte[]</c>-equivalent cast of a <c>DataSize</c> near <c>UInt32.MaxValue</c>,
    /// and once on <c>liar.xlsx</c>'s <c>New-Object byte[] $e.Length</c> against a central
    /// directory declaring 4 294 967 040 bytes for a ten-byte part. Two sites, two casts, one
    /// outcome: the whole census lost to one malformed part.</para>
    /// <para>So the assertions are about what survived, not only about the exit code. The
    /// malformed EMF's <em>other</em> records still have to be counted — a stream abandoned at the
    /// bad record is the documented behaviour, an empty histogram is not — and the lying package's
    /// part has to report the length that was <em>measured</em>, because a reader that echoed the
    /// declaration would be repeating the file's claim as a finding.</para>
    /// </remarks>
    [Fact]
    public void A_declared_length_that_does_not_fit_ends_the_stream_and_not_the_run()
    {
        tree.ExitCode.ShouldBe(
            0,
            $"{Script} exited {tree.ExitCode} over a tree holding two parts with malformed declared "
                + "lengths. It is a measurement, not a gate: a part that cannot be read is a note "
                + $"on that part.\nstdout: {tree.StandardOutput}\nstderr: {tree.StandardError}");

        JsonElement root = tree.Census.RootElement;
        root.GetProperty("carrierFiles").GetInt32().ShouldBe(
            CensusedProbeTree.CarrierCount,
            $"{Script} reported a different number of carriers than the tree holds, so a malformed "
                + "part cost more than itself.");

        JsonElement overrun = Part(root, CensusedProbeTree.OverrunEmf);
        Notes(overrun).ShouldContain(
            note => note.Contains("overruns its nSize", StringComparison.Ordinal),
            $"{CensusedProbeTree.OverrunEmf} declares an EMR_COMMENT DataSize of 0xFFFFFFF0 inside "
                + "an nSize of 24 and the part carries no note saying so. A clamp nobody is told "
                + "about is a silent approximation of the file's own claim.");

        Records(overrun, "emfRecords").Keys.ShouldBe(
            CensusedProbeTree.OverrunEmfRecords,
            ignoreOrder: true,
            $"{CensusedProbeTree.OverrunEmf}'s records either side of the malformed one were lost. "
                + "The documented behaviour is that the EMF+ walk is clamped to the record; the "
                + "outer stream carries on.");

        JsonElement liar = Part(root, CensusedProbeTree.LiarPart);
        liar.GetProperty("bytes").GetInt32().ShouldBe(
            CensusedProbeTree.LiarPartBytes,
            $"{Script} reported the length {CensusedProbeTree.LiarWorkbook}'s central directory "
                + "DECLARES rather than the one it measured. The declaration is file-supplied and "
                + "this part holds ten bytes.");

        liar.GetProperty("declaredContentType").GetString().ShouldBe(
            "image/x-emf",
            "the part is identified from its declaration, which is what FS-01 §2.1 does; a census "
                + "that fell back to the extension here would not be measuring the same thing.");

        Notes(liar).Count.ShouldBeGreaterThanOrEqualTo(
            2,
            $"{CensusedProbeTree.LiarWorkbook} declares 4 294 967 040 bytes for a ten-byte part and "
                + "reports fewer than two notes about it. Over the cap and short of the "
                + "declaration are two different facts and a reader needs both.");
    }

    /// <summary>
    /// The three walkers read the records that were written, including the EMF+ stream carried
    /// inside an <c>EMR_COMMENT</c>.
    /// </summary>
    /// <remarks>
    /// The positive control for the row above, and the one assertion that would catch a walker
    /// which had stopped walking. The EMF+ half is the one worth spelling out: EMF+ is not a third
    /// file extension but a second record stream riding inside an EMF's comment records, so a
    /// census that walked only the outer stream would report this probe as
    /// <c>EMR_HEADER, EMR_COMMENT, EMR_EOF</c> and conclude it draws nothing — green, and wrong by
    /// the whole of the sizing question RE-1227 asked. The unknown-id probe is here for the same
    /// reason in the other direction: an id the table does not know is reported, not dropped, and
    /// its value survives being above <c>Int32.MaxValue</c>.
    /// </remarks>
    [Fact]
    public void The_three_walkers_read_the_records_that_were_written()
    {
        JsonElement root = tree.Census.RootElement;

        JsonElement emf = Part(root, CensusedProbeTree.GoodEmf);
        emf.GetProperty("format").GetString().ShouldBe(
            "emf+emfplus",
            $"{CensusedProbeTree.GoodEmf} carries EMF+ records inside an EMR_COMMENT and was "
                + "reported as plain EMF, so the inner stream was not found.");

        Records(emf, "emfRecords").Keys.ShouldBe(
            CensusedProbeTree.GoodEmfRecords,
            ignoreOrder: true,
            $"{CensusedProbeTree.GoodEmf}'s outer EMF stream did not come back as written.");

        Records(emf, "emfPlusRecords").Keys.ShouldBe(
            CensusedProbeTree.GoodEmfPlusRecords,
            ignoreOrder: true,
            $"{CensusedProbeTree.GoodEmf}'s EMF+ stream did not come back as written. It rides in "
                + "the EMR_COMMENT whose data opens with the 0x2B464D45 signature.");

        JsonElement wmf = Part(root, CensusedProbeTree.GoodWmf);
        wmf.GetProperty("placeable").GetBoolean().ShouldBeTrue(
            $"{CensusedProbeTree.GoodWmf} opens with the 22-byte Aldus placeable header and was not "
                + "recognised as placeable. The key 0x9AC6CDD7 is a NEGATIVE Int32 to PowerShell's "
                + "parser, so the comparison needs the L suffix the script's own header documents.");

        Records(wmf, "wmfRecords").Keys.ShouldBe(
            CensusedProbeTree.GoodWmfRecords,
            ignoreOrder: true,
            $"{CensusedProbeTree.GoodWmf}'s record stream did not come back as written. An Aldus "
                + "header is 22 bytes and a METAHEADER is 18; a walk that starts at the wrong "
                + "offset decodes garbage rather than failing.");

        JsonElement unknown = Part(root, CensusedProbeTree.UnknownEmf);
        Records(unknown, "emfRecords").Keys.ShouldContain(
            "EMR_0x80000001",
            $"{CensusedProbeTree.UnknownEmf} holds a record type the table does not know and it was "
                + "not reported under its own id. A census whose unknowns vanish cannot tell "
                + "\"nothing exotic here\" from \"this script cannot see it\".");

        unknown.GetProperty("unknownEmfTypes").EnumerateArray().Select(value => value.GetInt64())
            .ShouldContain(
                0x80000001L,
                "the unknown id is above Int32.MaxValue and has to survive being reported. A record "
                    + "type is a UInt32 read off the file, so the value is reachable.");
    }

    /// <summary>A root that is not there is reported, and is not a finding about the population.</summary>
    /// <remarks>
    /// FS-13 §1.1 keeps <c>corpus/</c> out of git, so the default root is absent from every fresh
    /// checkout and from every worktree that has not rebuilt its mirror. Exiting non-zero
    /// there would make "this checkout has no mirror" indistinguishable from "this instrument
    /// broke", and reporting an empty population would make it indistinguishable from "no corpus
    /// file carries a metafile" — which is the very question the census exists to answer.
    /// </remarks>
    [Fact]
    public void An_absent_root_is_reported_rather_than_censused_as_empty()
    {
        string absent = Path.Combine(tree.Directory, "no-mirror-here");
        string json = Path.Combine(tree.Directory, "absent.json");

        (int exitCode, string stdout, string stderr) = CensusedProbeTree.RunCensus(absent, json);

        exitCode.ShouldBe(
            0,
            $"{Script} exited {exitCode} over a root that does not exist. An absent mirror is a "
                + $"fact about the checkout, not a finding.\nstdout: {stdout}\nstderr: {stderr}");

        stdout.ShouldContain(
            "does not exist",
            Case.Sensitive,
            $"{Script} said nothing about the missing root, so a reader cannot tell an absent "
                + "mirror from an empty one.");

        stdout.ShouldContain(
            "FS-13",
            Case.Sensitive,
            $"{Script}'s missing-root message no longer names the rule that explains the absence, "
                + "which is the sentence that tells a reader what to do about it.");

        File.Exists(json).ShouldBeFalse(
            $"{Script} wrote a census for a root it never walked. An empty reading on disk is the "
                + "one artefact that could be mistaken for a measured population of zero.");
    }

    /// <summary>Two runs over one tree write byte-identical JSON.</summary>
    /// <remarks>
    /// The instrument's header claims no network, no clock and no randomness, which is FS-00 §3 R4
    /// applied to a research tool rather than to the engine. It matters here for a narrow reason:
    /// this census is evidence in a decision record, and a reading that does not reproduce is not
    /// evidence. Ordering is the live hazard — the walk sorts its workbooks, its bare files and its
    /// parts, and a histogram built in hash order would differ run to run while every count in it
    /// stayed right.
    /// </remarks>
    [Fact]
    public void Two_runs_over_one_tree_write_byte_identical_json()
    {
        tree.SecondRun.ShouldBe(
            tree.FirstRun,
            $"two runs of {Script} over one unchanged tree wrote different bytes. The header claims "
                + "determinism, and a census that does not reproduce cannot be cited as evidence.");
    }

    /// <summary>The part census for one part of one carrier, by the name the walk gave it.</summary>
    /// <param name="root">The census document's root.</param>
    /// <param name="part">The part name, as <c>parts[].part</c> spells it.</param>
    /// <returns>The part's census object.</returns>
    private static JsonElement Part(JsonElement root, string part)
    {
        foreach (JsonElement carrier in root.GetProperty("carriers").EnumerateArray())
        {
            foreach (JsonElement candidate in carrier.GetProperty("parts").EnumerateArray())
            {
                if (string.Equals(candidate.GetProperty("part").GetString(), part, StringComparison.Ordinal))
                {
                    return candidate;
                }
            }
        }

        throw new ShouldAssertException(
            $"{Script} reported no part named '{part}'. The fixture wrote it, so either the walk "
                + "did not find it or the tree was not the one censused.");
    }

    /// <summary>One part's record histogram, as a dictionary.</summary>
    /// <param name="part">The part's census object.</param>
    /// <param name="property">Which of the three histograms to read.</param>
    /// <returns>Record name to count.</returns>
    private static Dictionary<string, int> Records(JsonElement part, string property)
    {
        Dictionary<string, int> records = new(StringComparer.Ordinal);
        if (part.TryGetProperty(property, out JsonElement histogram))
        {
            foreach (JsonProperty entry in histogram.EnumerateObject())
            {
                records[entry.Name] = entry.Value.GetInt32();
            }
        }

        return records;
    }

    /// <summary>One part's notes.</summary>
    /// <param name="part">The part's census object.</param>
    /// <returns>Every note the walk recorded against it.</returns>
    private static List<string> Notes(JsonElement part) =>
        [.. part.GetProperty("notes").EnumerateArray().Select(note => note.GetString() ?? string.Empty)];

    /// <summary>Whether an intake entry carries a feature tag.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="tag">The feature id.</param>
    /// <returns><see langword="true"/> when the entry's <c>features</c> list holds it.</returns>
    private static bool HasTag(JsonElement entry, string tag) =>
        entry.GetProperty("features").EnumerateArray()
            .Any(feature => string.Equals(feature.GetString(), tag, StringComparison.Ordinal));

    /// <summary>
    /// The count cell of a markdown table row whose first cell is <paramref name="format"/>.
    /// </summary>
    /// <param name="text">The document.</param>
    /// <param name="format">The format name, as a regex fragment — <c>EMF+</c> needs escaping.</param>
    /// <param name="where">What to name in the failure.</param>
    /// <returns>The number in the row's last cell.</returns>
    private static int MarkdownTableCount(string text, string format, string where)
    {
        Match row = Regex.Match(
            text,
            @"^\s*\|\s*" + format + @"\s*\|[^\n]*\|\s*(?<count>[0-9]+)\s*\|\s*$",
            RegexOptions.Multiline);

        row.Success.ShouldBeTrue(
            $"{where} is gone: no table row whose first cell is '{format}' ends in a count. Both "
                + "tables are the reader's map from a format to the size of its vocabulary.");

        return int.Parse(row.Groups["count"].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>Reads a spelled-out cardinal, the way FS prose spells one.</summary>
    /// <param name="word">The word.</param>
    /// <param name="where">What to name in the failure.</param>
    /// <returns>The number it spells.</returns>
    private static int Cardinal(string word, string where)
    {
        string[] cardinals =
        [
            "zero", "one", "two", "three", "four", "five",
            "six", "seven", "eight", "nine", "ten",
        ];

        int value = Array.IndexOf(cardinals, word.ToLowerInvariant());
        value.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{where} spells '{word}', which is not a cardinal this census can read. Past ten, "
                + "write the digits and widen this helper.");

        return value;
    }

    /// <summary>Detaches an element from the document it was parsed out of.</summary>
    /// <param name="element">The element.</param>
    /// <returns>A copy that outlives the <see cref="JsonDocument"/>.</returns>
    private static JsonElement Clone(JsonElement element) => element.Clone();

    private static string Read(string relativePath) =>
        File.ReadAllText(
            Path.Combine(
                HarnessFixturePaths.Root,
                relativePath.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
}

/// <summary>
/// A tree of synthetic metafiles, written and then censused by the shipped instrument.
/// </summary>
/// <remarks>
/// <para>Built once for the class because the walk spawns a PowerShell child, and written here
/// rather than committed as fixtures for the reason <c>HostileFileFactory</c> and
/// <c>NumFixtures</c> are written rather than committed: bytes whose shape is the thing under test
/// belong next to the assertion that reads them, where the offsets are visible.</para>
/// <para>Two of the five probes are deliberately malformed, and both are malformed in the one way
/// that is hard to reach by accident — a declared length far larger than the bytes behind it. The
/// generator hits the same trap the instrument's own header documents: PowerShell parses a bare
/// <c>0xFFFFFFF0</c> as a negative <c>Int32</c>, so the record that probes an out-of-range length
/// could not be written in PowerShell without the <c>L</c> suffix. In C# the literal is unambiguous,
/// which is the incidental reason this generator lives on this side of the process boundary.</para>
/// </remarks>
public sealed class CensusedProbeTree : IDisposable
{
    /// <summary>A well-formed EMF whose EMR_COMMENT carries an EMF+ record stream.</summary>
    public const string GoodEmf = "good.emf";

    /// <summary>A well-formed WMF behind a 22-byte Aldus placeable header.</summary>
    public const string GoodWmf = "good.wmf";

    /// <summary>An EMF whose EMR_COMMENT declares a DataSize of 0xFFFFFFF0 inside an nSize of 24.</summary>
    public const string OverrunEmf = "overrun.emf";

    /// <summary>An EMF carrying a record type above <c>Int32.MaxValue</c>.</summary>
    public const string UnknownEmf = "unknown.emf";

    /// <summary>A package whose central directory lies about one part's uncompressed size.</summary>
    public const string LiarWorkbook = "liar.xlsx";

    /// <summary>The metafile part inside <see cref="LiarWorkbook"/>.</summary>
    public const string LiarPart = "xl/media/image1.emf";

    /// <summary>What that part actually holds, against the 4 294 967 040 bytes it declares.</summary>
    public const int LiarPartBytes = 10;

    /// <summary>Every probe carries a metafile, so every one of them is a carrier.</summary>
    public const int CarrierCount = 5;

    /// <summary>The records <see cref="GoodEmf"/>'s outer stream holds.</summary>
    public static readonly string[] GoodEmfRecords =
    [
        "EMR_HEADER", "EMR_POLYGON", "EMR_RECTANGLE", "EMR_STRETCHDIBITS", "EMR_COMMENT", "EMR_EOF",
    ];

    /// <summary>The records its inner EMF+ stream holds.</summary>
    public static readonly string[] GoodEmfPlusRecords =
    [
        "EmfPlusHeader", "EmfPlusFillRects", "EmfPlusDrawPath", "EmfPlusEndOfFile",
    ];

    /// <summary>The records <see cref="GoodWmf"/> holds.</summary>
    public static readonly string[] GoodWmfRecords =
    [
        "META_SETMAPMODE", "META_SETWINDOWORG", "META_POLYGON",
        "META_POLYLINE", "META_RECTANGLE", "META_ELLIPSE", "META_EOF",
    ];

    /// <summary>
    /// What survives <see cref="OverrunEmf"/>: the malformed EMR_COMMENT is counted and its inner
    /// walk clamped, and the records either side of it are untouched.
    /// </summary>
    public static readonly string[] OverrunEmfRecords = ["EMR_HEADER", "EMR_COMMENT", "EMR_EOF"];

    /// <summary>
    /// How long the child may take before it is a hang rather than a slow box. The walk is five
    /// files totalling under a kilobyte, so the ceiling is a diagnosis rather than a measurement —
    /// and it is bounded at all because a child that never returns takes the TEST HOST with it, and
    /// a stopped host is a whole-solution re-run that carries no verdict.
    /// </summary>
    private const int PatienceMilliseconds = 120_000;

    private readonly JsonDocument _census;

    /// <summary>Writes the probe tree and censuses it twice.</summary>
    /// <remarks>
    /// Everything after the directory is created is wrapped, because <see cref="Dispose"/> is the
    /// only thing that removes the tree and xUnit never calls it on a fixture whose constructor
    /// threw. Unwrapped, the one run that leaves a tree behind is the run that failed — which is
    /// both the run somebody is debugging and, for a class whose whole subject is a census that
    /// must not die on one malformed part, an ungraceful thing to leak.
    /// </remarks>
    public CensusedProbeTree()
    {
        Directory = Path.Combine(
            Path.GetTempPath(),
            "rendlio-metafile-census-" + Guid.NewGuid().ToString("N"));
        Root = Path.Combine(Directory, "probe");
        System.IO.Directory.CreateDirectory(Root);

        try
        {
            WriteProbes(Root);

            string first = Path.Combine(Directory, "first.json");
            string second = Path.Combine(Directory, "second.json");

            (ExitCode, StandardOutput, StandardError) = RunCensus(Root, first);

            if (!File.Exists(first))
            {
                throw new InvalidOperationException(
                    $"tools/corpus-mirror/metafile-census.ps1 wrote no census over the probe tree "
                        + $"(exit {ExitCode}). Every row in this class reads that file.\n"
                        + $"stdout: {StandardOutput}\nstderr: {StandardError}");
            }

            RunCensus(Root, second);

            FirstRun = File.ReadAllBytes(first);
            SecondRun = File.ReadAllBytes(second);
            _census = JsonDocument.Parse(FirstRun);
        }
        catch
        {
            System.IO.Directory.Delete(Directory, recursive: true);
            throw;
        }
    }

    /// <summary>The temp directory holding the tree and the two readings.</summary>
    public string Directory { get; }

    /// <summary>The tree the census walked.</summary>
    public string Root { get; }

    /// <summary>What the census exited with.</summary>
    public int ExitCode { get; }

    /// <summary>What it printed.</summary>
    public string StandardOutput { get; }

    /// <summary>What it printed to stderr — empty on a run that went as documented.</summary>
    public string StandardError { get; }

    /// <summary>The first reading's bytes.</summary>
    public byte[] FirstRun { get; }

    /// <summary>The second reading's bytes, for the determinism row.</summary>
    public byte[] SecondRun { get; }

    /// <summary>The first reading, parsed.</summary>
    public JsonDocument Census => _census;

    /// <summary>Runs the shipped instrument over a root, and returns what it said.</summary>
    /// <param name="root">The tree to walk — it need not exist.</param>
    /// <param name="json">Where the census should be written.</param>
    /// <returns>The child's exit code and both output streams.</returns>
    public static (int ExitCode, string StandardOutput, string StandardError) RunCensus(
        string root,
        string json)
    {
        var startInfo = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = HarnessFixturePaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(
            Path.Combine(HarnessFixturePaths.Root, "tools", "corpus-mirror", "metafile-census.ps1"));
        startInfo.ArgumentList.Add("-Root");
        startInfo.ArgumentList.Add(root);
        startInfo.ArgumentList.Add("-Json");
        startInfo.ArgumentList.Add(json);

        Process process;
        try
        {
            process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not start 'pwsh'.");
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new InvalidOperationException(
                "pwsh is not on PATH, so the metafile census cannot be run here. Both platforms "
                    + "this suite is gated on have PowerShell 7 — install it rather than deleting "
                    + "these rows.",
                exception);
        }

        using (process)
        {
            // Both pipes are drained BEFORE the wait. Reading stdout to the end and only then
            // reading stderr is the redirect-deadlock shape: a child filling the stderr pipe while
            // this thread sits in stdout's read never exits, so neither read ever returns.
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(PatienceMilliseconds))
            {
                process.Kill(entireProcessTree: true);
                throw new InvalidOperationException(
                    "tools/corpus-mirror/metafile-census.ps1 did not exit within "
                        + PatienceMilliseconds.ToString(CultureInfo.InvariantCulture)
                        + " ms over a tree of five files under a kilobyte, and was killed. "
                        + "-MaxRecords bounds every walk, so this is a wedged child rather than a "
                        + "long census.");
            }

            return (process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
        }
    }

    /// <summary>Removes the tree and both readings.</summary>
    public void Dispose()
    {
        _census.Dispose();
        System.IO.Directory.Delete(Directory, recursive: true);
    }

    /// <summary>Writes the five probes.</summary>
    /// <param name="root">The directory to write them into.</param>
    private static void WriteProbes(string root)
    {
        File.WriteAllBytes(Path.Combine(root, GoodEmf), BuildGoodEmf());
        File.WriteAllBytes(Path.Combine(root, GoodWmf), BuildGoodWmf());
        File.WriteAllBytes(Path.Combine(root, OverrunEmf), BuildOverrunEmf());
        File.WriteAllBytes(Path.Combine(root, UnknownEmf), BuildUnknownEmf());
        File.WriteAllBytes(Path.Combine(root, LiarWorkbook), BuildLiarWorkbook());
    }

    /// <summary>
    /// An EMF whose EMR_COMMENT carries four EMF+ records — [MS-EMF] §2.3.3.2's
    /// EMR_COMMENT_EMFPLUS, whose comment data opens with the "EMF+" signature.
    /// </summary>
    /// <returns>The file's bytes.</returns>
    private static byte[] BuildGoodEmf()
    {
        List<byte> plus = [];
        foreach (ushort type in (ushort[])[0x4001, 0x400A, 0x4015, 0x4002])
        {
            // EMF+ record header: Type, Flags, Size, DataSize — 12 bytes, and Size covers all of it.
            U16(plus, type);
            U16(plus, 0);
            U32(plus, 12);
            U32(plus, 0);
        }

        List<byte> emf = [];
        Record(emf, 1);     // EMR_HEADER
        Record(emf, 3);     // EMR_POLYGON
        Record(emf, 43);    // EMR_RECTANGLE
        Record(emf, 81);    // EMR_STRETCHDIBITS

        // EMR_COMMENT: Type, nSize, DataSize, signature, then the EMF+ stream. nSize covers the
        // whole record; DataSize covers the comment data, which starts at the signature.
        U32(emf, 70);
        U32(emf, (uint)(16 + plus.Count));
        U32(emf, (uint)(4 + plus.Count));
        U32(emf, 0x2B464D45);
        emf.AddRange(plus);

        Record(emf, 14);    // EMR_EOF
        return [.. emf];
    }

    /// <summary>
    /// An EMF whose EMR_COMMENT declares a DataSize of 0xFFFFFFF0 inside an nSize of 24 — the
    /// declared length that cost the first committed instrument its whole run.
    /// </summary>
    /// <returns>The file's bytes.</returns>
    private static byte[] BuildOverrunEmf()
    {
        List<byte> emf = [];
        Record(emf, 1);     // EMR_HEADER

        U32(emf, 70);
        U32(emf, 24);
        U32(emf, 0xFFFFFFF0);
        U32(emf, 0x2B464D45);
        U32(emf, 0);        // eight bytes of comment data, so nSize 24 is honest about itself
        U32(emf, 0);

        Record(emf, 14);    // EMR_EOF
        return [.. emf];
    }

    /// <summary>An EMF holding a record type the table cannot know, above <c>Int32.MaxValue</c>.</summary>
    /// <returns>The file's bytes.</returns>
    private static byte[] BuildUnknownEmf()
    {
        List<byte> emf = [];
        Record(emf, 1);
        Record(emf, 0x80000001);
        Record(emf, 14);
        return [.. emf];
    }

    /// <summary>
    /// A placeable WMF: [MS-WMF] §2.3.2.3's 22-byte Aldus header, then §2.3.2.2's 18-byte
    /// METAHEADER, then seven records.
    /// </summary>
    /// <remarks>
    /// The header is 22 bytes and not 20 — <c>Reserved</c> is a <c>UInt32</c>, and a generator that
    /// writes eight <c>UInt16</c>s after the key puts the first record two bytes early, where it
    /// decodes as garbage rather than failing.
    /// </remarks>
    /// <returns>The file's bytes.</returns>
    private static byte[] BuildGoodWmf()
    {
        List<byte> wmf = [];

        U32(wmf, 0x9AC6CDD7);       // Key
        U16(wmf, 0);                // HWmf
        for (int corner = 0; corner < 4; corner++)
        {
            U16(wmf, 0);            // BoundingBox
        }

        U16(wmf, 1440);             // Inch
        U32(wmf, 0);                // Reserved
        U16(wmf, 0);                // Checksum

        U16(wmf, 1);                // Type: METAFILE_MEMORY
        U16(wmf, 9);                // HeaderSize, in words
        U16(wmf, 0x0300);           // Version
        U16(wmf, 0);                // SizeLow
        U16(wmf, 0);                // SizeHigh
        U16(wmf, 0);                // NumberOfObjects
        U32(wmf, 0);                // MaxRecord
        U16(wmf, 0);                // NumberOfMembers

        foreach (ushort function in (ushort[])[0x0103, 0x020B, 0x0324, 0x0325, 0x041B, 0x0418])
        {
            U32(wmf, 3);            // RecordSize, in words: header only
            U16(wmf, function);
        }

        U32(wmf, 3);
        U16(wmf, 0);                // META_EOF

        return [.. wmf];
    }

    /// <summary>
    /// A package declaring 4 294 967 040 bytes for a ten-byte metafile part — the second of the two
    /// file-supplied lengths that ended the first committed instrument's run.
    /// </summary>
    /// <remarks>
    /// Only the CENTRAL DIRECTORY's uncompressed size is patched. The compressed size is left
    /// truthful, so the entry still opens and the reader still gets its ten bytes: what is under
    /// test is a length a reader might size a buffer from, not a corrupt archive.
    /// </remarks>
    /// <returns>The package's bytes.</returns>
    private static byte[] BuildLiarWorkbook()
    {
        byte[] package;
        using (var buffer = new MemoryStream())
        {
            using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            {
                Put(
                    archive,
                    "[Content_Types].xml",
                    Encoding.UTF8.GetBytes(
                        "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/"
                            + "package/2006/content-types\">"
                            + "<Default Extension=\"emf\" ContentType=\"image/x-emf\"/></Types>"));

                Put(archive, LiarPart, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
            }

            package = buffer.ToArray();
        }

        ReadOnlySpan<byte> signature = [0x50, 0x4B, 0x01, 0x02];   // central directory file header
        byte[] name = Encoding.UTF8.GetBytes(LiarPart);
        bool patched = false;

        for (int offset = 0; offset + 46 + name.Length <= package.Length; offset++)
        {
            if (!package.AsSpan(offset, 4).SequenceEqual(signature))
            {
                continue;
            }

            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(package.AsSpan(offset + 28, 2));
            if (nameLength != name.Length
                || !package.AsSpan(offset + 46, nameLength).SequenceEqual(name))
            {
                continue;
            }

            BinaryPrimitives.WriteUInt32LittleEndian(package.AsSpan(offset + 24, 4), 0xFFFFFF00);
            patched = true;
        }

        if (!patched)
        {
            throw new InvalidOperationException(
                $"No central-directory header for '{LiarPart}' was found in the package this "
                    + "fixture just wrote, so the declared length it is built to probe is not in "
                    + "it. The entry is stored uncompressed and the name is written as-is.");
        }

        return package;
    }

    /// <summary>Adds one stored entry.</summary>
    /// <param name="archive">The archive.</param>
    /// <param name="name">The part name.</param>
    /// <param name="bytes">Its bytes.</param>
    private static void Put(ZipArchive archive, string name, byte[] bytes)
    {
        using Stream entry = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
        entry.Write(bytes, 0, bytes.Length);
    }

    /// <summary>Appends an eight-byte EMF record: a type and the minimum legal nSize.</summary>
    /// <param name="buffer">The file being built.</param>
    /// <param name="type">The record type.</param>
    private static void Record(List<byte> buffer, uint type)
    {
        U32(buffer, type);
        U32(buffer, 8);
    }

    /// <summary>Appends a little-endian <c>UInt32</c>, explicitly rather than by host order.</summary>
    /// <param name="buffer">The file being built.</param>
    /// <param name="value">The value.</param>
    private static void U32(List<byte> buffer, uint value)
    {
        byte[] scratch = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(scratch, value);
        buffer.AddRange(scratch);
    }

    /// <summary>Appends a little-endian <c>UInt16</c>.</summary>
    /// <param name="buffer">The file being built.</param>
    /// <param name="value">The value.</param>
    private static void U16(List<byte> buffer, ushort value)
    {
        byte[] scratch = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(scratch, value);
        buffer.AddRange(scratch);
    }
}
