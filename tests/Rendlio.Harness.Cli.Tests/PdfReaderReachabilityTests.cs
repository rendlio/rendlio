namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §3 step 4's and step 5's PDF reader is reachable from the binary FS-13 §7 runs — the one
/// claim the ADR-012 amendment of 2026-11-21 and <c>spec/dependency-policy.json</c>'s widened
/// <c>PdfPig</c> row are both arguments for.
/// </summary>
/// <remarks>
/// <para><strong>What the two rows below are for.</strong> FS-13 §3 step 4 builds its text-region
/// masks from "oracle word bounding boxes" and its table masks "via PdfPig path enumeration", step 5
/// extracts the text layer of both documents with it, and §7 says the <c>harness score</c> verb runs
/// "Steps 1-6". Since the FS-13 §3 pipeline was lifted into <c>tests/Rendlio.Harness.Pipeline</c>,
/// this binary reaches step code through that library and through nothing else — so a reader sited
/// anywhere the library does not reach, or one whose package cannot be resolved from here at run
/// time, leaves steps 4-5 inert in every real run while looking implemented in every source
/// file.</para>
/// <para><strong>Why the whole rest of the tree cannot see it.</strong> The re-home is invisible to
/// the compiler: <c>tests/Rendlio.Harness</c> declares <c>PdfPig</c> itself (three of its rows bind
/// the reader directly), so a reader moved back into that xUnit assembly compiles, and every suite
/// that exercises step 4 today runs *inside* that assembly and would keep passing.
/// <c>tests/Rendlio.Cli.Tests/Adr012RasteriserPinTests</c> asserts the policy list equals the
/// pdfium closure, which is a property of the reference graph and unchanged by where the reader
/// sits; <c>tools/licence-gate</c>'s DEP008 is silent inside that list; and asset flow is not a
/// reference at all.</para>
/// <para><strong>That last one stopped being hypothetical (RE-1099).</strong> The library's own
/// <c>PdfPig</c> reference IS <c>PrivateAssets="all"</c> now — deliberately, because
/// <c>tests/Rendlio.Render.Png.Tests</c> needs the FS-13 §3 step 2 rasteriser and FS-12 §15.6
/// contains the *reader* to the <c>tests/Rendlio.Harness*</c> family, so the two packages had to
/// stop sharing a scope. <c>PrivateAssets="all"</c> withholds the runtime asset along with the
/// compile one, so what puts <c>UglyToad.*</c> in this binary's output is
/// <c>tests/Rendlio.Harness.Cli</c>'s own <c>PackageReference</c> and nothing else. The second row
/// below is therefore no longer a guard against a change nobody has made: it is the row that holds
/// the arrangement the tree runs on. Measured — with that declaration removed, it fails
/// <c>FileNotFoundException: Could not load file or assembly 'UglyToad.PdfPig'</c> while the build
/// stays clean at 0 warnings, which is exactly the shape this class was written for and is now
/// evidence rather than argument.</para>
/// <para>Asserted from this suite because of what its csproj says it is: it reaches the pipeline
/// "through the tool's own <c>ProjectReference</c>, so this suite sees exactly what <c>harness</c>
/// sees". A run-time claim about the binary's graph has to be made from inside that graph.</para>
/// </remarks>
public sealed class PdfReaderReachabilityTests
{
    /// <summary>The library the lift put the §3 steps in, and the only one this binary references.</summary>
    private const string Pipeline = "Rendlio.Harness.Pipeline";

    /// <summary>The xUnit assembly the reader used to live in, which this binary does not reference.</summary>
    private const string Suite = "Rendlio.Harness";

    /// <summary>FS-13 §Fixtures row 1's oracle — a prepared page with a text layer.</summary>
    private const string Oracle = "spec/fixtures/HARNESS/harness-identical-pair/oracle.pdf";

    /// <summary>
    /// The reader is in the library, and the library is what this binary references.
    /// </summary>
    /// <remarks>
    /// <para>Structural, and it pins which assembly the reader's <em>type</em> lands in — not which
    /// file it is written in, so a <c>&lt;Compile Include&gt;</c> link is correctly invisible here.
    /// Every subject is named through its own <c>typeof</c> rather than by string, so the assertion
    /// cannot outlive the types it is about.</para>
    /// <para>A move all the way back into <c>tests/Rendlio.Harness</c> would not reach this row at
    /// all: the library's own <c>OracleRegionMasks</c> calls the reader, this project may take no
    /// <c>ProjectReference</c> out of itself, and this file's <c>typeof</c> would not bind either —
    /// so that one is a build failure, which is a better outcome than a test failure. What this row
    /// is for is the move that <em>compiles</em>: the reader re-sited in some third assembly, or the
    /// pipeline's own identity changed under it, either of which leaves the FS-13 §7 verbs reaching
    /// step code that no longer contains the reader.</para>
    /// </remarks>
    [Fact]
    public void The_step_4_and_5_pdf_reader_lives_in_the_library_this_binary_references()
    {
        string[] referenced =
        [
            .. typeof(Program).Assembly
                .GetReferencedAssemblies()
                .Select(static assembly => assembly.Name ?? string.Empty)
                .Order(StringComparer.Ordinal),
        ];

        referenced.ShouldContain(Pipeline);
        referenced.ShouldNotContain(
            Suite,
            "tests/Rendlio.Harness is an xUnit assembly with a test floor of its own; the tool "
                + "reaches no code in it, so a reader sited there is a reader `harness score` "
                + "cannot call");

        typeof(PdfTextExtraction).Assembly.GetName().Name.ShouldBe(
            Pipeline,
            "FS-13 §3 step 4's masks and step 5's text diff are reached by the FS-13 §7 verbs, and "
                + "this binary reaches step code only through the pipeline library");

        // The mask source and the seam that consumes it travel with the reader or the move was half
        // done: OracleRegionMasks is what turns an extraction into FS-13 §3 step 4's regions.
        typeof(OracleRegionMasks).Assembly.ShouldBeSameAs(typeof(PdfTextExtraction).Assembly);
        typeof(RegionAnalysis).Assembly.ShouldBeSameAs(typeof(PdfTextExtraction).Assembly);
    }

    /// <summary>
    /// And the reader's package resolves at run time here, not only at compile time over there.
    /// </summary>
    /// <remarks>
    /// <para>The extraction is driven for real rather than reflected over, because the failure this
    /// row exists for is a resolution failure and nothing about the source or the reference graph
    /// shows it. Since RE-1099 <c>PdfPig</c> reaches this assembly's output through
    /// <c>tests/Rendlio.Harness.Cli</c>'s own <c>PackageReference</c> — <c>Direct</c> in that
    /// project's <c>packages.lock.json</c> and in <c>harness.deps.json</c> — and no longer
    /// transitively from the library, whose reference is <c>PrivateAssets="all"</c>. Cut that
    /// declaration and the call below throws before it reaches its own <c>try</c>:
    /// <see cref="PdfTextExtraction.Extract"/> deliberately does not catch a missing assembly,
    /// because "the apparatus failing must not be reported as a property of the file".</para>
    /// <para>Asserted on the words rather than on a count so that the row is about the reader and
    /// not about the fixture's layout, which <c>tests/Rendlio.Harness/HarnessFixtureManifestTests</c>
    /// owns. The three are the header of the table
    /// <c>spec/fixtures/HARNESS/harness-identical-pair/README.md</c> tabulates.</para>
    /// </remarks>
    [Fact]
    public void The_reader_resolves_at_run_time_in_this_binarys_graph()
    {
        byte[] pdf = File.ReadAllBytes(
            Path.Combine(TestCorpus.RepoRoot, Oracle.Replace('/', Path.DirectorySeparatorChar)));

        PdfTextResult result = PdfTextExtraction.Extract(pdf);

        result.FailureReason.ShouldBeNull();
        PdfTextDocument document = result.Document.ShouldNotBeNull();

        document.Pages.Count.ShouldBe(1);

        string[] words = [.. document.Pages[0].Words.Select(static word => word.Text)];

        words.ShouldContain("Region");
        words.ShouldContain("Period");
        words.ShouldContain("Amount");
    }
}
