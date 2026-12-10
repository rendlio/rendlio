using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §8's acceptance paragraph: "every fixture is emitted twice in CI and byte-compared; the
/// corpus sample is emitted on linux-x64 and win-x64 (osx-arm64 added M4) and cross-compared."
/// </summary>
/// <remarks>
/// <para>
/// <b>The fixture set is discovered, not listed.</b> A set that has to be extended by hand is a set
/// that will be short, and §8's acceptance is about <em>every</em> fixture. The kind is keyed on the
/// filename — <c>input.ir.json</c>, REG004's slot for an emitter fixture — which is the same
/// recogniser <c>Rendlio.Ir.Tests.EmitterFixtureInputTests</c> uses, so a new
/// <c>spec/fixtures/PDF/…</c> directory is covered by the act of existing.
/// <see cref="The_discovery_finds_the_fixtures_this_front_owns"/> is what stops the discovery from
/// quietly finding nothing.
/// </para>
/// <para>
/// <b>The cross-platform half is over this front's own fixtures, and that is stated rather than
/// implied.</b> §8's acceptance names the corpus sample; the corpus is not in this repository and
/// cannot be — <c>.github/workflows/corpus-nightly.yml</c>'s header says why, and the sample is
/// FS-13's front to produce. Wiring nothing until it lands would leave the standing scoreboard row
/// unmeasured for the whole of M1, and stubbing it would be worse than either. So the cross-compare
/// runs, really, over the fixtures this front does own, and the corpus-sample half was filed as a
/// follow-up naming the FS-13 front — RE-906, which found no sample to emit and landed the
/// definition gap as FS-13 OPEN-20 together with the guards this class now carries. This row is
/// green on that basis and on no other; the <c>README.md</c> of each fixture says the same.
/// </para>
/// <para>
/// <b>How a "cross-OS compare" is a single-machine test.</b> It is not two runs compared with each
/// other — two runs that each regenerate their own expectation agree with themselves and prove
/// nothing about the pair. It is one committed constant per fixture, in the fixture's own
/// <c>expected.pdf.sha256</c>, that the Windows run and the Ubuntu run assert against
/// <em>identically</em>. That is this front's standing pattern:
/// <c>spec/fixtures/TXT/subset-determinism</c>'s README states the reasoning and
/// <see cref="Fs07FlateDeterminismTests"/> is the same shape one layer down. The Linux leg is
/// <c>tools/linux-gate/linux-gate.ps1 engine</c> and <c>build.yml</c>'s <c>build-test</c> job.
/// </para>
/// <para>
/// <b>The artefact.</b> §8's evidence-pack bar is "green on two consecutive clean nightly runs in
/// the final week", which needs something a run can be pointed at. Every emission below is written
/// to <c>artifacts/pdf-determinism/&lt;tfm&gt;/</c> with its digest beside it — git-ignored, so
/// nothing reaches a commit — and <c>build.yml</c> uploads the directory. It is also what a human
/// opens to look at a produced page.
/// </para>
/// <para>
/// <b>The corpus half, and which of the two halves is still open.</b> FS-07 §8 and §7 both consume
/// "the corpus sample" and neither defined it; FS-13 <c>OPEN-20</c> held that gap — the selection
/// basis, the file it would be written in, and the FS-13 §1.6 question of whether a digest of a
/// confidential render may be committed at all. <strong>It is ruled (RE-1155) and the two halves
/// have since parted (RE-980).</strong> §7's veraPDF row is claimed: <c>harness pdfa-sample</c>
/// renders the sample under <see cref="PdfProfile.PdfA2b"/> and
/// <c>.github/workflows/corpus-nightly.yml</c> hands the documents to <c>tools/verapdf-gate</c> at
/// that row's zero-failed-rules bar — written, and unexecuted while that job stays disabled, which
/// FS-07 §7 states in those words. <strong>§8's half — this class's own acceptance sentence — is
/// still owed</strong>, and RE-906 is that work: nothing renders the sample on linux-x64 and
/// win-x64 and cross-compares the bytes. Two tests here keep the distinction honest:
/// <see cref="The_harness_config_names_no_corpus_sample"/> over <c>spec/harness-config.yaml</c>'s
/// keys, and <see cref="The_corpus_sample_half_of_the_row_is_not_claimed"/> over the committed
/// entries of <c>spec/</c> and the declaration's own contents. Neither watches the git-ignored
/// <c>corpus/</c> mirror: it is a local checkout CONTRIBUTING.md tells a reader to make, so its presence
/// is not a landing, and a red keyed on it is a red on the operator's own rig with no diff behind it
/// — RE-689's review said so of this class, and RE-906's remarks recorded the same cost from the
/// other side of the trade. Neither is keyed on a workflow MENTIONING the declaration either, and
/// that is RE-980's measurement rather than a preference: the arm that was, stayed green across the
/// very change it was written to announce, because the consumer is the verb.
/// </para>
/// <para>
/// <b>What this class replaced.</b> RE-906 landed a class of this name that pinned FS-07 §8's
/// acceptance as unclaimed on both halves — no committed document digest, no workflow artefact, no
/// sample key, no reachable corpus — each tripwire naming the compare that would replace it. The
/// first two replacements are the theories and the workflow pin above
/// (<see cref="Emission_matches_the_committed_cross_platform_digest"/>,
/// <see cref="The_committed_digest_file_is_one_line_of_lower_case_hex"/> and
/// <see cref="The_double_run_gate_is_named_by_the_workflow_that_archives_it"/>), so those two
/// tripwires went with the change that made them false, as their own messages asked. The two that
/// guard the corpus half are carried here — one of them re-keyed off the mirror and onto committed
/// content — and RE-906's pin on the two FS-07 sentences this class is written against is carried as
/// <see cref="The_acceptance_rows_this_gate_serves_are_still_what_fs07_says"/>.
/// </para>
/// </remarks>
public class Fs07DoubleRunGateTests
{
    /// <summary>The module whose §7 and §8 rows this class is written against.</summary>
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>The committed pins a harness run may not choose for itself — FS-13 §1.2's file.</summary>
    private const string HarnessConfig = "spec/harness-config.yaml";

    /// <summary>
    /// The corpus sample FS-07 §7 and §8 consume, defined by FS-13 <c>OPEN-20</c>'s ruling.
    /// </summary>
    /// <remarks>
    /// Ruled 2026-12-04 (RE-1155) at the first ≥ 100-file intake, which is the trigger the row named:
    /// the sample is the <c>smoke: true</c> set of FS-13 §4.1, thirty-one public entries, written as
    /// an explicit id list because FS-07 §8 cross-compares it on two operating systems and a
    /// derivation that moved as the corpus grew would not be a constant. This class asserts that the
    /// declaration is here and nowhere else. Emitting it for §7's veraPDF row is done (RE-980,
    /// <c>harness pdfa-sample</c>); emitting it for §8's cross-OS compare is still owed (RE-906).
    /// </remarks>
    private const string CorpusSample = "spec/corpus-sample.json";

    /// <summary>
    /// Every top-level key <see cref="HarnessConfig"/> declares today — the whole set, not a
    /// selection. FS-13 §1.2 annotates the file with the same list in prose.
    /// </summary>
    /// <remarks>
    /// <c>release</c> joined the set in RE-640: RUBRIC §8's release under test, which decides which
    /// of a corpus file's tags its compat report has to have flagged. It is not the corpus sample —
    /// it names a milestone, not a set of files — which is what the assertion below asks of any key
    /// added here.
    /// </remarks>
    private static readonly string[] ConfigPins =
    [
        "version",
        "oracle",
        "fontProfiles",
        "paths",
        "referenceDate",
        "release",
        "rubric",

        // `confidentialRunner` joined the set in RE-1274: FS-13 §1.6's registered store, the machine
        // that is it and the rooted path it lives at. It is not the corpus sample either — the block
        // names no file and selects none; it says which machine may read the confidential tier at
        // all, which is the third layer of the question OPEN-20's own row already asks about a
        // sampled file's digest.
        "confidentialRunner",
    ];

    /// <summary>
    /// What a corpus subset would be called: FS-07 §8 says <em>sample</em> and RE-906's task description said
    /// <em>subset</em>; both are matched at any depth, and neither list can be complete, which is
    /// why <see cref="The_harness_config_names_no_corpus_sample"/> pins the top level as a set too.
    /// </summary>
    private static readonly string[] SampleWords = ["sample", "subset"];

    /// <summary>
    /// The two rows of FS-07 this class serves, quoted from the module rather than paraphrased. Both
    /// consume "the corpus sample"; neither defines it, which is what FS-13 OPEN-20 records.
    /// </summary>
    private static readonly (string Section, string Sentence)[] AcceptanceRows =
    [
        (
            "## 8. Determinism",
            "Acceptance: every fixture is emitted twice in CI and byte-compared; the corpus sample "
            + "is emitted on linux-x64 and win-x64 (osx-arm64 added M4) and cross-compared."),
        (
            "## 7. PDF/A-2b conformance checklist",
            "runs on every PdfA2b fixture and on the corpus sample"),
    ];

    /// <summary>The fixtures, discovered.</summary>
    public static TheoryData<string> Fixtures
    {
        get
        {
            TheoryData<string> data = [];
            foreach (string fixture in PdfEmission.DiscoverFixtures())
            {
                data.Add(fixture);
            }

            return data;
        }
    }

    /// <summary>The fixtures that also commit a golden content stream, discovered like the rest.</summary>
    public static TheoryData<string> FixturesWithGolden
    {
        get
        {
            TheoryData<string> data = [];
            foreach (string fixture in PdfEmission.DiscoverFixtures().Where(PdfEmission.HasGolden))
            {
                data.Add(fixture);
            }

            return data;
        }
    }

    [Fact]
    public void The_discovery_finds_the_fixtures_this_front_owns()
    {
        // The self-check every theory below depends on: a moved fixtures root or a renamed input
        // slot would leave them all running over an empty set and reporting a clean pass. The two
        // named rows are the ones this front owns; every other PDF fixture in the tree — the rest
        // of the rows FS-07's Fixtures table names, and any sibling's that is already there — is
        // picked up by existing rather than by being named here. Naming one of those would couple
        // this suite to a directory another front is free to rename, for no assertion it does not
        // already make: the two own rows prove the walk reaches the fixtures root and reads the
        // input slot, and a third name tests the same walk a third time.
        //
        // No COUNT is asserted, deliberately, and PDF/a2b-verapdf is why the distinction is worth
        // stating: it landed from another front three hours before this suite did, so the discovery
        // found it on its first run and the digest theory below reddened on it until its pin was
        // committed. That red IS the mechanism — "covered by the act of existing" means a fixture
        // arrives already inside FS-07 §8's acceptance, and the row that tells you so is a failing
        // assertion with the remedy in its message. A count here would have added a second red
        // saying the same thing one turn earlier, at the price of a list to maintain.
        IReadOnlyList<string> discovered = PdfEmission.DiscoverFixtures();

        Assert.NotEmpty(discovered);
        Assert.Contains("PDF/clip-nesting", discovered);
        Assert.Contains("PDF/deterministic-double-run", discovered);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Two_emissions_are_byte_identical(string fixtureId)
    {
        // §8's first acceptance clause, and the one ADR-001 swap criterion 2 is measured by. Two
        // separate emitters, two separate PdfSharp documents, one display list.
        byte[] first = PdfEmission.Emit(fixtureId);
        byte[] second = PdfEmission.Emit(fixtureId);

        PdfEmission.WriteArtifact(fixtureId, first);

        Assert.Equal(first.Length, second.Length);
        Assert.Equal(PdfEmission.Sha256(first), PdfEmission.Sha256(second));
        Assert.Equal(first, second);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Emission_matches_the_committed_cross_platform_digest(string fixtureId)
    {
        // §8's second acceptance clause. The digest is committed beside the fixture, and the Windows
        // run and the Ubuntu run assert against the same file — see this class's remarks for why
        // that, rather than a comparison of two runs, is what a cross-OS compare has to be.
        string? pinned = PdfEmission.PinnedDigest(fixtureId);

        Assert.True(
            pinned is not null,
            $"""
             {fixtureId} has no {PdfEmission.DigestFileName}, so nothing about its bytes is pinned
             across operating systems — FS-07 §8's acceptance is that every fixture is compared, and
             a fixture that opts out by omission is the short list this discovery exists to avoid.

             Add the file with the digest of the emission (one line, lower-case hex, LF), take the
             value from a clean run of this suite, and re-run tools/linux-gate/linux-gate.ps1 engine
             before believing it.
             """);

        byte[] pdf = PdfEmission.Emit(fixtureId);

        Assert.Equal(
            pinned,
            PdfEmission.Sha256(pdf));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_committed_digest_file_is_one_line_of_lower_case_hex(string fixtureId)
    {
        // A digest file with CRLF endings, a BOM, or upper-case hex would match on one checkout and
        // fail on another, in a file the repo-wide format gate does not read — the same trap
        // PDF/clip-nesting's golden carries a test for.
        string path = SpecFixtures.ResolveRepositoryPath(
            "spec/fixtures/" + fixtureId + "/" + PdfEmission.DigestFileName);

        Assert.True(File.Exists(path), path + " does not exist");
        byte[] bytes = File.ReadAllBytes(path);

        Assert.False(
            bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
            "the digest file starts with a UTF-8 BOM");
        Assert.DoesNotContain<byte>((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);

        string text = System.Text.Encoding.UTF8.GetString(bytes);
        Assert.Equal(text.TrimEnd('\n'), text.Trim());
        Assert.Matches("^[0-9a-f]{64}$", text.Trim());
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_emission_is_a_PDF_a_reader_can_walk(string fixtureId)
    {
        // Not a determinism assertion, and deliberately in this file: the double-run comparison
        // above would pass just as happily over two identical corrupt files. FS-07's acceptance
        // paragraph says the produced PDF opens in a viewer, and the machine-checkable half of that
        // is that the structure a reader needs is all present and self-consistent — the header, one
        // xref whose every offset lands on its own object header, a trailer with /Root and /Info,
        // and a page count matching the display list. PdfFile asserts the offsets while reading.
        //
        // The half a test cannot make is whether the page LOOKS right. That is the artefact this
        // suite writes, opened by a person, and the record of having done so is the change's own.
        byte[] pdf = PdfEmission.Emit(fixtureId);
        var file = new PdfFile(pdf);

        Assert.StartsWith("%PDF-1.", file.Header, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF", System.Text.Encoding.Latin1.GetString(pdf).TrimEnd('\r', '\n', ' '), StringComparison.Ordinal);
        Assert.Equal(1, file.XrefSections);
        Assert.NotEmpty(file.Objects);
        Assert.Equal("Catalog", file.Catalog.Type);

        int pages = file.Objects.Count(o => string.Equals(o.Type, "Page", StringComparison.Ordinal));
        Assert.Equal(PdfEmission.Input(fixtureId).Pages.Count, pages);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_metadata_packet_of_the_emission_is_well_formed_XML(string fixtureId)
    {
        // FS-07 §7 row 1 makes the XMP packet a required artefact and row 2 makes it agree with
        // DocInfo, and ISO 19005-2 §6.6.2 requires it to be well-formed — so this is the same kind
        // of claim as the row above: not a determinism assertion, and here because the double-run
        // comparison would pass just as happily over two identical ill-formed packets.
        //
        // It is over the DISCOVERED set for the reason the digest theory is: a fixture arrives
        // inside FS-07 §8's acceptance by existing, and this front's answer to a title that could
        // break the packet must not depend on which fixture directory happens to carry one.
        // PDF/metadata-xml-escape is the fixture whose title carries all three characters this
        // clause turns on (RE-943), and PdfSharp's raw echo of a DocInfo string is what made the
        // packet ill-formed before then; the packet is this front's own from RE-690 and escapes
        // every value it writes.
        //
        // The parser is one this repository did not write, which is what makes it an oracle:
        // ADR-001 Addendum A §A.6 instruction 8 forbids settling a question about the bytes by
        // asking the writer to read them.
        var file = new PdfFile(PdfEmission.Emit(fixtureId));
        PdfObject metadata = Assert.IsType<PdfObject>(file.XmpMetadata);
        string packet = System.Text.Encoding.UTF8.GetString(PdfStreams.StreamBytes(file, metadata));

        var parsed = XDocument.Parse(packet);

        // Parsing is the assertion; reading the Title back out of it is the corroboration that what
        // parsed is the packet rather than something the reader happened to accept.
        //
        // The Title has two arms and the absent one is not "empty": FS-07 §9 omits the element when
        // the IR carries no Title, and an empty `dc:title` is an element that IS emitted — the same
        // distinction §9's never-emitted row draws for `dc:creator`, `dc:description` and
        // `pdf:Keywords`, and one of the four things replacing PdfSharp's packet met by
        // construction (ADR-001 §A.5). Four of the ten fixtures are in the null arm, so a test
        // that asserted a single empty element would have been asserting PdfSharp's old shape.
        Assert.Equal("xmpmeta", parsed.Root?.Name.LocalName);

        var dcTitle = XName.Get("title", "http://purl.org/dc/elements/1.1/");
        string? title = PdfEmission.Input(fixtureId).Meta.Title;

        if (title is null)
        {
            Assert.Empty(parsed.Descendants(dcTitle));
        }
        else
        {
            Assert.Equal(title, Assert.Single(parsed.Descendants(dcTitle)).Value);
        }
    }

    [Fact]
    public void The_discovery_finds_the_goldens_the_stream_theory_reads()
    {
        // The firing control for the theory below: PDF/clip-nesting and PDF/dash-strokes each commit
        // an expected.content.txt, so a discovery that found no golden — a renamed slot, a moved
        // fixtures root — would otherwise be a theory over nothing, reporting green.
        IReadOnlyList<string> discovered = [.. PdfEmission.DiscoverFixtures().Where(PdfEmission.HasGolden)];

        Assert.Contains("PDF/clip-nesting", discovered);
        Assert.Contains("PDF/dash-strokes", discovered);
    }

    [Theory]
    [MemberData(nameof(FixturesWithGolden))]
    public void The_page_stream_inflates_to_the_fixtures_own_golden(string fixtureId)
    {
        // The tie between the document layer and the operator text FS-07 §2 makes ours. Byte
        // identity and a pinned digest say the bytes do not move; they would say the same of two
        // documents that both routed an op to the wrong row of §4. This reads what is inside the
        // page's stream object — inflated with a decoder this repository did not write — and compares
        // it with the golden the fixture's owner derived from §4's table, so PdfSharpEmitter's route
        // from the seam to PdfContentWriter is asserted against text neither type produced.
        // PDF/dash-strokes is the fixture that made this necessary: its FillPath, StrokePath and Line
        // rows landed on the writer after this emitter did, and reached a whole document only once
        // the emitter routed them instead of throwing.
        DocumentIr document = PdfEmission.Input(fixtureId);
        var file = new PdfFile(PdfEmission.Emit(fixtureId));

        // The committed goldens are one page each and the golden format has no page separator. A
        // fixture that grows a second page defines one in the same change, or pins its streams the
        // way PDF/deterministic-double-run does — per page, against PdfContentWriter's own text.
        Assert.True(
            document.Pages.Count == 1,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{fixtureId} has {document.Pages.Count} pages and one golden content stream; the golden format is single-page."));

        // The stream is the one the page object names, not "the object with a stream and no /Type":
        // an ICC profile stream has no /Type either, and a2b-verapdf's would be picked up the day it
        // committed a golden.
        PdfObject page = Assert.Single(file.Objects, o => string.Equals(o.Type, "Page", StringComparison.Ordinal));
        Match contents = Regex.Match(page.Body, @"/Contents\s*\[?\s*(\d+)\s+0\s+R", RegexOptions.None);
        Assert.True(contents.Success, "the page object names no content stream.");

        PdfObject stream = file.Object(int.Parse(contents.Groups[1].Value, CultureInfo.InvariantCulture));
        Assert.Equal("FlateDecode", stream.Name("/Filter"));

        string golden = System.Text.Encoding.UTF8.GetString(
            SpecFixtures.ReadAllBytes(fixtureId + "/" + PdfEmission.GoldenFileName));

        Assert.Equal(golden, PdfStreams.InflateToText(PdfStreams.StreamBytes(file, stream)));
    }

    [Fact]
    public void The_artefact_directory_holds_one_PDF_per_fixture()
    {
        // What the workflow uploads, asserted rather than assumed: a step that archives an empty
        // directory is a green row with no evidence behind it. The emissions happen here rather than
        // relying on the theory above having run first — xUnit gives no ordering, and a filtered run
        // would leave the directory stale.
        //
        // Cleared before the sweep, because nothing else clears it: `dotnet test` adds to
        // artifacts/, so a renamed or deleted fixture would leave its PDF behind for every later run
        // — reddening this row for a reason that has nothing to do with the change that renamed it,
        // and putting a file describing no fixture into the archived evidence.
        string directory = PdfEmission.ClearArtifacts();
        IReadOnlyList<string> fixtures = PdfEmission.DiscoverFixtures();

        foreach (string fixture in fixtures)
        {
            string path = PdfEmission.WriteArtifact(fixture, PdfEmission.Emit(fixture));

            Assert.True(File.Exists(path), path + " was not written");
            Assert.True(new FileInfo(path).Length > 0, path + " is empty");
            Assert.True(
                File.Exists(Path.ChangeExtension(path, ".sha256")),
                "the digest beside " + path + " was not written");
        }

        // The set and not the count: two equal counts over the wrong names is the one failure a
        // count cannot see, and it is what a rename produces.
        string[] expected =
        [
            .. fixtures
                .Select(fixture => fixture.Replace('/', '-') + ".pdf")
                .OrderBy(name => name, StringComparer.Ordinal),
        ];
        string[] present =
        [
            .. Directory.GetFiles(directory, "*.pdf")
                .Select(path => new FileInfo(path).Name)
                .OrderBy(name => name, StringComparer.Ordinal),
        ];

        Assert.Equal(expected, present);
    }

    [Fact]
    public void The_corpus_sample_half_of_the_row_is_not_claimed()
    {
        // The honest half. FS-07 §8's acceptance names the corpus sample, the corpus is not in this
        // repository, and this front cannot produce one — so the row above is green over the
        // fixtures and NOT over the corpus, and this test is what stops that distinction from being
        // lost the next time someone reads the acceptance paragraph and sees a passing suite.
        //
        // RE-1155 MOVED THE HALF THIS TEST WATCHES, and did not close it. FS-13 OPEN-20 is ruled:
        // the sample is the `smoke: true` set, thirty-one public entries, committed as an explicit
        // id list at spec/corpus-sample.json. So the thing this test used to assert — that nothing
        // in the tree declares a sample — is false now, deliberately, and asserting it would redden
        // on the landing it was written to announce.
        //
        // RE-980 MOVED IT AGAIN, and this time the two halves parted. FS-07 §7's veraPDF row and
        // §8's cross-OS compare consume one phrase, and until now they were owed together. §7's
        // half is owed no longer: `harness pdfa-sample` renders the sample under PdfProfile.PdfA2b
        // and corpus-nightly.yml hands the documents to tools/verapdf-gate at §7's
        // zero-failed-rules bar (FS-13 §7, amended 2026-12-09). §8's half IS still owed — nothing
        // renders the sample on linux-x64 and win-x64 and cross-compares the bytes, and RE-906 is
        // that work.
        //
        // WHY THIS TEST'S NAME STILL READS AS IT DOES. It was named for a row that was unclaimed on
        // both halves, and renaming it would move a reader's citation for a distinction that is
        // still half true. What it guards now is stated arm by arm below: ONE declaration of the
        // set (OPEN-20's ruling, which §7's emission consumes and must not fork), and NO committed
        // digest for it (§8's mechanism, which is what would make its compare real). Delete it in
        // the change that extends the compare over the sample, and not before.
        //
        // The needle is re-aimed rather than removed, exactly as the old message asked of whoever
        // landed something that was not the compare: a SECOND definition — a sample key in
        // spec/harness-config.yaml, or a second sample-shaped file under spec/ — reddens, because
        // two definitions of a set two FS-07 rows consume is the gap this row held reopened under
        // another name.
        //
        // The mirror is still not read: corpus/ is the git-ignored local checkout CONTRIBUTING.md tells a
        // reader to make, and its presence is not the sample landing.
        string config = SpecFixtures.ReadRepositoryText(HarnessConfig);

        // The absence is policy rather than accident, and it is what makes committed content the
        // right key: the mirror never lands in a commit while this rule stands. Matched as a whole
        // line, because `corpus/` also occurs in that file as prose (the block comment naming
        // corpus/public, the fuzzing block naming spec/fuzz-corpus/), so a substring test would be
        // satisfied by prose and stay green with the rule itself deleted.
        string[] ignoreRules =
        [
            .. SpecFixtures.ReadRepositoryText(".gitignore").Split('\n').Select(line => line.TrimEnd('\r')),
        ];

        Assert.True(
            ignoreRules.Contains("corpus/", StringComparer.Ordinal),
            ".gitignore no longer carries `corpus/` as a rule of its own — the other mentions of those "
            + "characters in that file are prose. Either the corpus tier moved (FS-13 §1.1 keeps it in "
            + "a private Azure Blob container and out of git), or a rule was dropped and a corpus tree "
            + "can now be committed, which is a landing this test's committed-content key would not see.");

        // The firing control for a negative: the file has to be the one FS-13 §1.2 describes and the
        // key scan has to be reading keys, or "no sample key" is true of a moved file and of an empty
        // one. paths: / corpus: is the pair the mirror's own location is declared by.
        string[] keys = [.. KeyNames(config)];
        Assert.Contains("paths", keys);
        Assert.Contains("corpus", keys);

        string[] sampleKeys =
        [
            .. keys.Where(key => SampleWords.Any(word => key.Contains(word, StringComparison.OrdinalIgnoreCase))),
        ];
        string[] samplePaths =
        [
            .. Directory.EnumerateFileSystemEntries(SpecFixtures.ResolveRepositoryPath("spec"))
                .Select(path => Path.GetFileName(path))
                .Where(name => SampleWords.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .Select(name => "spec/" + name)
                .OrderBy(name => name, StringComparer.Ordinal),
        ];

        Assert.Equal([CorpusSample], samplePaths);

        // The definition is a file of its own, so the pins file still names no sample — and that is
        // the ruling rather than an accident, which is why it is asserted here beside the file that
        // does carry it. A key appearing there later would be a second definition.
        Assert.True(
            sampleKeys.Length == 0,
            $"""
             {HarnessConfig} now declares sample-shaped key(s) [{string.Join(", ", sampleKeys)}] beside the
             committed {CorpusSample}. FS-13 OPEN-20 was ruled with the definition in ONE place (RE-1155):
             the `smoke: true` set, as an explicit id list in that file, because this file's own header
             calls every value in it a pin whose movement is a reviewed procedure and a thirty-one-id list
             is not one. Two declarations of a set FS-07 §7 and §8 both consume is the gap that row held,
             reopened under another name — fold the key into {CorpusSample}, or move the definition there
             wholesale and re-aim this assertion in the same change.
             """);

        // §7's HALF IS CLAIMED NOW; §8's IS NOT, and that split is the whole of what is left to
        // guard here. The arm that used to stand in this place could not express it: it asked
        // whether any workflow named the sample file on a non-comment line, and RE-980 landed §7's
        // half without one — `.github/workflows/corpus-nightly.yml` runs `harness pdfa-sample`, and
        // the VERB reads the declaration. Measured rather than reasoned about: that arm was still
        // GREEN on the branch that wired the emission, which is a tripwire blind to the landing it
        // was written to announce. A textual proxy for "somebody consumes this file" does not
        // survive the consumer moving one level down, so this arm is keyed on the MECHANISM §8
        // needs instead of on a mention of the file.
        //
        // What §8 needs, in this class's own words above: "one committed constant per fixture ...
        // that the Windows run and the Ubuntu run assert against identically". For the corpus
        // sample that is a committed digest per id, and OPEN-20 ruled the declaration to be IDS
        // ONLY. So a digest appearing inside it — or in a companion beside it — is §8's compare
        // landing, and is the change that replaces this test. Nothing in RE-980 writes one:
        // `harness pdfa-sample` renders into a git-ignored artefacts directory and veraPDF's report
        // is an uploaded artefact, not a commit.
        string declaration = SpecFixtures.ReadRepositoryText(CorpusSample);

        // Firing control first, for the two negatives below: a reader handed an empty or moved file
        // would satisfy both without having read anything.
        Assert.Contains("\"ids\"", declaration, StringComparison.Ordinal);

        Assert.DoesNotContain("sha256", declaration, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("digest", declaration, StringComparison.OrdinalIgnoreCase);

        // TWO ARMS, AND THIS ONE IS THE NARROWER — stated rather than left implicit, because an
        // unstated proxy is exactly what went blind here before. The two above key on CONTENT and
        // cover the shape OPEN-20's "ids only" ruling makes most likely: a digest inside the
        // declaration itself. This one keys on a file NAME. It SEES a companion whose name carries
        // `corpus-sample` — `spec/corpus-sample.sha256.json` and its kind. It does NOT see a digest
        // landing as `spec/corpus-digests.json`, as a `sha256:` column in
        // `spec/harness-config.yaml`, or as per-id files under some other name. That is a narrowing
        // and not a hole: all three still put §8's constant somewhere under `spec/`, which is where
        // the FS-13 §1 ruling puts the declaration, and RE-906 is the change that deletes this test
        // whichever shape it picks.
        string[] companions =
        [
            .. Directory.EnumerateFiles(
                    SpecFixtures.ResolveRepositoryPath("spec"), "*", SearchOption.AllDirectories)
                .Select(path => Path.GetFileName(path))
                .Where(name => name.Contains("corpus-sample", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(name, Path.GetFileName(CorpusSample), StringComparison.Ordinal))
                .OrderBy(name => name, StringComparer.Ordinal),
        ];

        Assert.True(
            companions.Length == 0,
            $"""
             {CorpusSample} has grown a companion — [{string.Join(", ", companions)}]. FS-13 OPEN-20 ruled
             the declaration to be one file of ids and nothing else, and what FS-07 §8 is still missing is a
             committed constant per id: the sample emitted on linux-x64 and win-x64 and the bytes
             cross-compared, which is the shape the fixture half of this class already runs in. So this is
             §8's corpus half landing — extend the cross-platform theories above over the sample and delete
             this test, which is RE-906's work.

             §7's half is NOT what this guards and is claimed already: RE-980 wired `harness pdfa-sample`
             and tools/verapdf-gate into corpus-nightly.yml, and NightlyWorkflowTests pins that command
             line against this project's own parser. FS-13 §1.6 is why the sample is public-tier only, so
             every id in it may carry a committed digest when §8's half comes.
             """);
    }

    /// <summary>
    /// A named subset in FS-13 §1.2's committed pins file has not been written. Reddens on any
    /// top-level key the file does not already pin, and on a sample-shaped key at any depth.
    /// </summary>
    /// <remarks>
    /// RE-906's guard, carried into this class when it replaced RE-906's. The top-level arm is a
    /// <em>set</em> rather than a search for a word, because the word is not knowable in advance:
    /// <c>subset</c>, <c>determinismSet</c> and <c>crossOsSet</c> are all the same work under another
    /// name, and a tripwire the natural implementation walks past has failed at its one job. Pinning
    /// the whole set is what the file's own header argues for — "every value below is a pin whose
    /// movement is a reviewed procedure" — and it costs an unrelated key one line here, in the change
    /// that adds it. The nesting arm is the weaker half by necessity: a <c>sample:</c> under
    /// <c>paths:</c> is invisible to a top-level set, so it is caught by name, and by name only.
    /// <para><strong>Its reason moved on 2026-12-04 and its assertion did not.</strong> This test
    /// was written while FS-13 <c>OPEN-20</c> held the definition open, so "no sample key here"
    /// meant "no sample anywhere". The row is ruled now (RE-1155) and the sample IS defined — as
    /// <see cref="CorpusSample"/>, a committed file of its own — so what this test still guards is
    /// narrower and worth stating: the pins file is where a sample must NOT be declared, because
    /// the ruling put the definition in exactly one place and a second one would make "the corpus
    /// sample" ambiguous for the two FS-07 rows that consume it. The messages below are written
    /// for that reading; <see cref="The_corpus_sample_half_of_the_row_is_not_claimed"/> is the test
    /// that now holds the definition itself.</para>
    /// </remarks>
    [Fact]
    public void The_harness_config_names_no_corpus_sample()
    {
        string yaml = SpecFixtures.ReadRepositoryText(HarnessConfig);
        IReadOnlyList<string> keys = TopLevelKeys(yaml);

        // Control: the reader understood the file that is actually there. "No sample key" is also
        // what a reader that found no keys at all — moved file, changed indentation, a comment
        // character this scanner does not know — would report.
        foreach (string pin in ConfigPins)
        {
            Assert.True(
                keys.Contains(pin, StringComparer.Ordinal),
                $"{HarnessConfig} no longer declares a top-level '{pin}'. This scanner has stopped "
                + "reading the file, so its verdict on a sample key is worth nothing — fix the "
                + $"reader, not the count. Keys seen: {string.Join(", ", keys)}");
        }

        string[] added = [.. keys.Except(ConfigPins, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        Assert.True(
            added.Length == 0,
            $"{HarnessConfig} declares top-level keys this file does not pin: {string.Join(", ", added)}. "
            + "If one of them is the corpus sample, it is a SECOND definition: FS-13 OPEN-20 was ruled "
            + $"on 2026-12-04 (RE-1155) with the sample in one committed file, {CorpusSample}, and FS-07 "
            + "§8's acceptance and §7's veraPDF CI gate both consume that one set — two declarations of "
            + "it is the ambiguity that row existed to prevent. Fold it into that file instead. If it is "
            + "something else, add it to this pin in the same change, so what is left here still means "
            + "what it says.");

        string? nested = KeyNames(yaml).FirstOrDefault(key =>
            SampleWords.Any(word => key.Contains(word, StringComparison.OrdinalIgnoreCase)));

        Assert.True(
            nested is null,
            $"{HarnessConfig} declares '{nested}' somewhere below the top level. Nested or not, that "
            + "is a second declaration of the set FS-07 §8's acceptance emits on linux-x64 and win-x64 "
            + $"and cross-compares — FS-13 OPEN-20 ruled it to be {CorpusSample} and nothing else "
            + "(RE-1155). Fold it into that file, or move the definition here wholesale and re-aim both "
            + "this test and The_corpus_sample_half_of_the_row_is_not_claimed in the same change.");
    }

    /// <summary>
    /// The requirement itself is still the one this class transcribes: FS-07 §8's acceptance
    /// sentence, and §7's veraPDF row, each still in the section the class cites it from.
    /// </summary>
    /// <remarks>
    /// <para>
    /// RE-906's pin, carried. Every other assertion here is about the <em>tree</em> — bytes emitted,
    /// digests committed, an artefact archived, a sample absent. This one pins the
    /// <em>requirement</em>, and without it the rest are anchored to a sentence nothing re-reads: the
    /// corpus half could be reworded, narrowed or struck from FS-07 and every corpus guard would stay
    /// green while the thing it guards had changed underneath it. RE-906 measured that before the
    /// test existed — replacing "the corpus sample is emitted on linux-x64 and win-x64" left its
    /// class green.
    /// </para>
    /// <para>
    /// Matched inside the section rather than anywhere in the file, because the point is that the
    /// sentence is still <em>that row's</em>: a quotation of §8 surviving in a §12 aside or in an
    /// Open-decisions row would be the citation going stale in the way it reads as holding.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_acceptance_rows_this_gate_serves_are_still_what_fs07_says()
    {
        string[] lines = [.. SpecFixtures.ReadRepositoryText(Fs07).Split('\n').Select(line => line.TrimEnd('\r'))];

        foreach ((string section, string sentence) in AcceptanceRows)
        {
            string[] body = [.. Section(lines, section)];

            // Control: the section was found and has prose in it. A heading rename would otherwise
            // report the sentence missing for a reason that has nothing to do with the sentence.
            Assert.True(
                body.Length > 0,
                $"{Fs07} has no '{section}' section, so this test cannot say whether the row it "
                + "holds still reads as this class claims. Fix the slice, not the quotation.");

            Assert.True(
                body.Any(line => line.Contains(sentence, StringComparison.Ordinal)),
                $"{Fs07}'s '{section}' no longer contains: \"{sentence}\". This class — its remarks, "
                + "its double-run and digest theories, its corpus-sample guards and FS-13 OPEN-20, "
                + "which cites both rows — is written against that wording. If the corpus half was "
                + "reworded, re-quote it here and in the remarks in the same change. If it was struck, "
                + "the corpus guards are guarding a requirement that no longer exists and belong deleted "
                + "with it, not re-pointed.");
        }
    }

    [Fact]
    public void Every_discovered_fixture_is_registered_against_a_feature()
    {
        // FS-00 §11 and the registry's REG004: a fixture directory that no spec/features.yaml row
        // names is a fixture nothing accounts for, and the double-run gate above would still emit it
        // twice and report green. Read out of the registry text rather than through the generated
        // constants, because the constants are generated FROM it.
        string registry = SpecFixtures.ReadRepositoryText("spec/features.yaml");

        foreach (string fixture in PdfEmission.DiscoverFixtures())
        {
            Assert.Contains(fixture, registry, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_double_run_gate_is_named_by_the_workflow_that_archives_it()
    {
        // §8's evidence-pack bar needs a workflow step that a nightly run can be pointed at, and a
        // test suite cannot assert its own CI wiring by running. What it can assert is that the
        // wiring still names it: build.yml uploads the artefact directory this file writes, and a
        // renamed directory or a deleted step would leave the row green locally and unarchived in
        // CI.
        //
        // The directory is DERIVED from the one the suite writes to, not re-spelled: two literals
        // that are never compared catch a rename on the workflow side and miss one on the code
        // side, which is the side that decides where the files go — rename PdfEmission's directory
        // and the upload step, under if-no-files-found: warn, archives nothing on a green build.
        // The repository-relative parent of ArtifactDirectory() is what the step has to name, so a
        // rename on either side now reds this row.
        string written = PdfEmission.ArtifactDirectory();
        string root = SpecFixtures.ResolveRepositoryPath(string.Empty);
        string archived = Path.GetRelativePath(root, Path.GetDirectoryName(written)!)
            .Replace(Path.DirectorySeparatorChar, '/');

        // Under artifacts/, which .gitignore ignores: the evidence is archived by CI and never
        // committed, and a directory that moved out from under that rule would be committed bytes.
        Assert.StartsWith("artifacts/", archived, StringComparison.Ordinal);

        string[] workflow = SpecFixtures.ReadRepositoryText(".github/workflows/build.yml").Split('\n');
        int[] pathLines = [.. Enumerable.Range(0, workflow.Length).Where(index => workflow[index].Trim() == "path: " + archived)];
        Assert.True(
            pathLines.Length == 1,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{pathLines.Length} steps of .github/workflows/build.yml upload '{archived}', the directory PdfEmission writes FS-07 §8's evidence to; exactly one has to — none means the step was deleted or its path re-spelled, and a nightly run has nothing to be pointed at."));
        int pathLine = pathLines[0];

        // The step is the lines from its own `- name:` to the next one; what has to be true of it is
        // read out of that block rather than out of the whole file, so a `name:` or an `if:`
        // elsewhere cannot satisfy an assertion about this step.
        int stepStart = Array.FindLastIndex(workflow, pathLine, line => line.TrimStart().StartsWith("- name:", StringComparison.Ordinal));
        int stepEnd = Array.FindIndex(workflow, pathLine, line => line.TrimStart().StartsWith("- name:", StringComparison.Ordinal));
        Assert.True(stepStart >= 0, "the upload path sits in no named step.");
        string[] step = workflow[stepStart..(stepEnd < 0 ? workflow.Length : stepEnd)];

        Assert.True(
            step.Count(line => line.TrimStart().StartsWith("uses: actions/upload-artifact@", StringComparison.Ordinal)) == 1,
            "the step naming the evidence directory is not an upload-artifact step.");

        // Runs on failure too: a determinism red is exactly the run whose bytes are worth having,
        // and an artefact that exists only on green runs cannot be pointed at when it matters.
        Assert.True(
            step.Any(line => line.Trim() == "if: always()"),
            "the evidence upload does not run on a failed build, so the one run whose bytes matter archives nothing.");

        // The artefact NAME is the handle a person types, and it is the second thing that has to be
        // pinned — the path above satisfies a bare "pdf-determinism" needle on its own, so the name
        // could change with the path intact and a nightly run would stop being pointable at it. The
        // convention, stated once: the artefact is named after the directory it archives.
        string indent = workflow[pathLine][..(workflow[pathLine].Length - workflow[pathLine].TrimStart().Length)];
        string artefact = Path.GetFileName(archived);
        string[] names = [.. step.Where(line => line.StartsWith(indent + "name:", StringComparison.Ordinal)).Select(line => line.Trim())];
        Assert.True(
            names.Length == 1 && names[0] == "name: " + artefact,
            $"the upload step for '{archived}' has to name its artefact '{artefact}', after the directory it archives, so a run can be pointed at it; it names [{string.Join(", ", names)}].");

        // And the workflow's own header, which is where a reader is told what to download, names
        // the same artefact.
        Assert.True(
            workflow.Any(line => line.StartsWith('#') && line.Contains("`" + artefact + "` artifact", StringComparison.Ordinal)),
            $"build.yml's header no longer tells a reader that the evidence is the `{artefact}` artifact.");
    }

    [Fact]
    public void An_emission_writes_no_file_of_its_own()
    {
        // FS-07 §10's rule, which this change is the first to be able to break: EndDoc returns
        // byte[] and FS-12 §10 makes PartialOutputScope/OutputProtocol in Rendlio.Engine the single
        // write site, with the temp-then-rename protocol. No emitter opens a FileStream. Asserted by
        // reading the assembly rather than by inspection — a FileStream constructed anywhere in it
        // would be a reference in its metadata.
        //
        // The artefact this test class writes is a TEST writing files, which is a different thing
        // and is why the scan is scoped to the emitter's own project.
        string[] sources =
        [
            .. Directory.EnumerateFiles(
                SpecFixtures.ResolveRepositoryPath("src/Rendlio.Render.Pdf"),
                "*.cs",
                SearchOption.AllDirectories),
        ];

        // Without this the loop below would pass over a moved project directory by iterating
        // nothing.
        Assert.NotEmpty(sources);

        foreach (string source in sources)
        {
            // Code only: a remark saying "no File.Open here" is the sentence this rule wants
            // written, not a violation of it.
            string text = CSharpComments.Strip(File.ReadAllText(source));
            foreach (string banned in new[] { "new FileStream", "File.WriteAll", "File.Create", "File.Open" })
            {
                Assert.False(
                    text.Contains(banned, StringComparison.Ordinal),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{Path.GetFileName(source)} names '{banned}'. FS-07 §10 and FS-12 §10 make Rendlio.Engine's PartialOutputScope the single write site; an emitter that wrote its own pages would defeat the temp-then-rename protocol exactly."));
            }
        }
    }

    /// <summary>
    /// The body of a markdown section: the lines between a <c>##</c> heading and the next one.
    /// </summary>
    /// <param name="lines">The document's lines.</param>
    /// <param name="heading">The heading line, matched whole.</param>
    /// <returns>The lines under it, empty when the heading is not there.</returns>
    private static IEnumerable<string> Section(string[] lines, string heading)
    {
        int start = Array.FindIndex(lines, line => string.Equals(line, heading, StringComparison.Ordinal));
        if (start < 0)
        {
            yield break;
        }

        for (int index = start + 1; index < lines.Length; index++)
        {
            if (lines[index].StartsWith("## ", StringComparison.Ordinal))
            {
                yield break;
            }

            yield return lines[index];
        }
    }

    /// <summary>
    /// Top-level keys of a YAML document — the lines that start in column 0 and carry a colon.
    /// </summary>
    /// <remarks>
    /// Deliberately not a YAML parser, and RE-906's scanner rather than a second one. Nothing here
    /// needs values; what the assertions need is whether a key was declared at the document's top
    /// level, and a hand-written scanner over a hand-written pins file keeps this assembly free of a
    /// parser dependency it has no other use for. The control in each caller is what catches the
    /// scanner going blind.
    /// </remarks>
    /// <param name="yaml">The document text.</param>
    /// <returns>The key names, in file order.</returns>
    private static List<string> TopLevelKeys(string yaml)
    {
        List<string> keys = [];

        foreach (string raw in yaml.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || char.IsWhiteSpace(line[0]) || line[0] is '#' or '-')
            {
                continue;
            }

            int colon = line.IndexOf(':');
            if (colon > 0)
            {
                keys.Add(line[..colon]);
            }
        }

        return keys;
    }

    /// <summary>
    /// Every key name in a YAML document, at any indent — the token before the first colon on any
    /// line that is not blank, a comment or a scalar sequence entry.
    /// </summary>
    /// <remarks>
    /// The same hand-written scanner as <see cref="TopLevelKeys"/>, with the column-0 condition
    /// dropped, and with the same limits: it does not know a block scalar from a mapping, so a colon
    /// inside a multi-line string value would read as a key. <c>harness-config.yaml</c> contains
    /// none, and a false positive here is a red that names the line rather than a silence.
    /// </remarks>
    /// <param name="yaml">The document text.</param>
    /// <returns>The key names, in file order, including nested ones.</returns>
    private static List<string> KeyNames(string yaml)
    {
        List<string> keys = [];

        foreach (string raw in yaml.Split('\n'))
        {
            string line = raw.TrimEnd('\r').Trim();

            // A sequence entry can itself be a mapping — `- sample: PUB-0001` declares `sample` —
            // so the dash is stripped rather than used to skip the line. RE-906 measured that shape
            // before it was handled: it was invisible to both arms of the caller, and a list of file
            // ids under an already-pinned block is the most natural way to write the very thing this
            // watches for. A scalar entry (`- ms-fonts`) still carries no colon and still adds nothing.
            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                line = line[2..];
            }

            if (line.Length == 0 || line[0] is '#' or '-')
            {
                continue;
            }

            int colon = line.IndexOf(':');
            if (colon > 0)
            {
                keys.Add(line[..colon]);
            }
        }

        return keys;
    }
}
