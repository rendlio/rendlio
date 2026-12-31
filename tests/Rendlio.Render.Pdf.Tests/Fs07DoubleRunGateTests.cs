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
}
