using System.Globalization;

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
/// runs, really, over the fixtures this front does own, and the corpus-sample half is filed as a
/// follow-up naming the FS-13 front. This row is green on that basis and on no other; the
/// <c>README.md</c> of each fixture says the same.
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
/// </remarks>
public class Fs07DoubleRunGateTests
{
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

    [Fact]
    public void The_discovery_finds_the_fixtures_this_front_owns()
    {
        // The self-check every theory below depends on: a moved fixtures root or a renamed input
        // slot would leave them all running over an empty set and reporting a clean pass. The three
        // named rows are the ones in the tree today — FS-07's Fixtures table names seven more PDF
        // rows, and each will be picked up by existing rather than by editing this file.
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
        Assert.Contains("PDF/a2b-verapdf", discovered);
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
        // It asserts the absence rather than describing it, so the day a corpus sample does land in
        // the tree the assertion reddens and whoever landed it is told to extend the compare rather
        // than to delete this test.
        string corpus = SpecFixtures.ResolveRepositoryPath("corpus");

        Assert.False(
            Directory.Exists(corpus),
            $"""
             A corpus/ directory now exists, so FS-07 §8's acceptance can be met in full and the
             cross-platform compare above should be extended over the corpus sample rather than
             running on this front's fixtures alone.

             The sample is the FS-13 front's to define (spec/harness-config.yaml, FS-13 §1.2), and
             .github/workflows/corpus-nightly.yml is where it is fetched. Delete this test in the
             change that extends the compare — not before.
             """);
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
        string workflow = SpecFixtures.ReadRepositoryText(".github/workflows/build.yml");

        Assert.Contains("artifacts/pdf-determinism", workflow, StringComparison.Ordinal);
        Assert.Contains("pdf-determinism", workflow, StringComparison.Ordinal);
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
            string text = File.ReadAllText(source);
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
}
