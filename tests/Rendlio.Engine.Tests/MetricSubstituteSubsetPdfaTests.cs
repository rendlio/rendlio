using System.Text;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The PDF/A-2b documents <c>tools/verapdf-gate</c> validates, for the five families ADR-018
/// bundles — RE-1149's acceptance row "PDF/A-2b fixtures still pass veraPDF with the new subsets",
/// made measurable.
/// </summary>
/// <remarks>
/// <para>
/// <b>The gate was passing over documents that could not have exercised the change.</b> Every
/// document under <c>artifacts/pdf-a2b/</c> before this class came from a fixture whose text is
/// Carlito's or from a display list that draws no text at all: <c>PDF/min-text</c> and
/// <c>PDF/a2b-notdef-tofu</c> carry Carlito's own subset, <c>PDF/workbook-to-pdfa</c> asserts
/// <c>ir.Fonts</c> is the single family <c>"Carlito"</c>, and the rest draw paths. So "zero failed
/// rules" was true of the eight faces FS-06 §2 bundled before ADR-018 and said nothing whatever
/// about the eighteen it adds — a green gate with no evidence behind it for the families the change
/// is about. The three workbooks below are the ones ADR-018 committed, and converting them puts
/// Liberation Sans, Liberation Serif, Liberation Mono, Selawik and Gelasio subsets in front of the
/// same validator.
/// </para>
/// <para>
/// <b>Why the PDF side is where a substitute face can still fail on its own.</b> Subsetting the new
/// faces is covered in <c>Rendlio.Text.Tests</c>; what is not covered anywhere else is what the
/// emitter then writes around those bytes, and two properties of the new set reach it. Six of the
/// eighteen faces carry <c>numGlyphs &gt; numberOfHMetrics</c> — Liberation Mono's italic pair and
/// all four Gelasio — so their trailing advance run decides the <c>/W</c> array PDF/A-2b requires to
/// agree with the embedded program, and no bundled face had that shape before. And five of the seven
/// families now have a <b>space</b> in the name FS-06 §11.5 composes <c>/BaseFont</c> from, which
/// ISO 32000-1 §7.3.5 makes <c>#20</c>: <c>PdfEmbeddedFont.NameToken</c>'s escape branch was
/// unreachable from any conversion while the bundled families were <c>Carlito</c> and
/// <c>Caladea</c>. The needles below are that escaped spelling, read out of the produced file.
/// </para>
/// <para>
/// <b>A sibling directory, for the reason <c>WorkbookToPdfaFixtureTests</c> gives.</b>
/// <c>Fs07PdfA2bChecklistTests</c> clears <c>artifacts/pdf-a2b/&lt;tfm&gt;/</c> and asserts its
/// exact contents, and <c>WorkbookToPdfaFixtureTests</c> does the same in <c>engine-&lt;tfm&gt;/</c>;
/// both calls are top-directory-only, so a third directory can neither be emptied by them nor break
/// their equality while the three assemblies run concurrently. The gate recurses, so a document
/// written anywhere below <c>artifacts/pdf-a2b/</c> is in its input set by the act of existing.
/// </para>
/// </remarks>
public sealed class MetricSubstituteSubsetPdfaTests
{
    /// <summary>The directory under <c>artifacts/</c> the veraPDF gate recurses.</summary>
    private const string PdfA2bArtifacts = "pdf-a2b";

    /// <summary>
    /// The three committed workbooks ADR-018 added: the whole of each conversion's
    /// <c>fonts.substitutions[]</c>, and the new families its page is drawn in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every row carries a Calibri one the resolver fixtures do not, and it is a fact about
    /// whole-workbook conversion rather than noise.</b> FS-03's Normal style names Calibri, so a
    /// conversion asks for it whatever the cells are styled in; <c>Rendlio.Text.Tests</c> drives the
    /// resolver with the fixtures' own runs and therefore never sees it. The whole list is asserted
    /// rather than the new families alone so that row stays visible instead of being filtered out of
    /// the expectation.
    /// </para>
    /// <para>
    /// <b>The <c>Embedded</c> column is the narrower claim on purpose.</b> A substitution is a decision
    /// about a family; an embedded subset is a face some run was actually drawn in, and only the
    /// second is what veraPDF gets to look at. The new families are listed there because they are
    /// this class's subject — Carlito's presence or absence in these three documents is
    /// <c>PDF/min-text</c>'s business and is not asserted either way.
    /// </para>
    /// <para>
    /// Ordinal order throughout, which is FS-09 §2's order for the list and the order the
    /// assertions compare in.
    /// </para>
    /// </remarks>
    private static readonly (string Fixture, FontSubstitution[] Substitutions, string[] Embedded)[] Rows =
    [
        ("TXT/resolve-liberation",
            [
                new("Arial", "Liberation Sans", FontSubstitutionReason.MetricSubstitute),
                new("Calibri", "Carlito", FontSubstitutionReason.MetricSubstitute),
                new("Courier New", "Liberation Mono", FontSubstitutionReason.MetricSubstitute),
                new("Helvetica", "Liberation Sans", FontSubstitutionReason.MetricSubstitute),
                new("Times New Roman", "Liberation Serif", FontSubstitutionReason.MetricSubstitute),
            ],
            ["Liberation Mono", "Liberation Sans", "Liberation Serif"]),
        ("TXT/resolve-selawik-gelasio",
            [
                new("Calibri", "Carlito", FontSubstitutionReason.MetricSubstitute),
                new("Georgia", "Gelasio", FontSubstitutionReason.MetricSubstitute),
                new("Segoe UI", "Selawik", FontSubstitutionReason.MetricSubstitute),
            ],
            ["Gelasio", "Selawik"]),
        ("TXT/family-class-fallback",
            [
                new("Calibri", "Carlito", FontSubstitutionReason.MetricSubstitute),
                new("Consolas", "Liberation Mono", FontSubstitutionReason.Fallback),
                new("Garamond", "Liberation Serif", FontSubstitutionReason.Fallback),
                new("Tw Cen MT", "Carlito", FontSubstitutionReason.Fallback),
            ],
            ["Liberation Mono", "Liberation Serif"]),
    ];

    /// <summary><see cref="Rows"/> as the theory's cases.</summary>
    public static TheoryData<string> Workbooks
    {
        get
        {
            TheoryData<string> data = [];
            foreach ((string fixture, _, _) in Rows)
            {
                data.Add(fixture);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void Each_workbook_embeds_the_substitute_faces_it_resolved_to(string fixtureId)
    {
        (string Fixture, FontSubstitution[] Substitutions, string[] Embedded) row = Row(fixtureId);

        using ConversionRunResult run = Pdfa(fixtureId);

        // The premise, and it has to be asserted here rather than taken from the sibling assembly:
        // a change that stopped substituting would emit a Carlito-only document, veraPDF would pass
        // it, and the gate below would go on reporting zero failed rules over evidence that had
        // quietly stopped being about these families. `--use-system-fonts` is off by default, so
        // this holds on a host that has Arial and Georgia installed.
        run.Report.Fonts.Substitutions.ShouldBe(row.Substitutions, fixtureId);

        // And the document really carries each of the new faces. FS-06 §11.5's /BaseFont is
        // `TAG+Family` with ISO 32000-1 §7.3.5's escapes, so a family with a space in it reaches the
        // file as `Liberation#20Sans` — the spelling a reader has to decode back, and the one
        // nothing in this tree produced before ADR-018.
        string document = Encoding.Latin1.GetString(run.Pdf);

        foreach (string family in row.Embedded)
        {
            string baseFont = "+" + family.Replace(" ", "#20", StringComparison.Ordinal);

            document.Contains(baseFont, StringComparison.Ordinal).ShouldBeTrue(
                $"{fixtureId} resolved to {family}, so a subset is embedded as /BaseFont {baseFont}.");
        }
    }

    [Fact]
    public void The_documents_the_veraPDF_gate_validates_include_the_new_substitute_subsets()
    {
        string directory = ArtifactDirectory();

        // Materialised before the first delete for the reason PdfEmission.ClearArtifacts gives:
        // EnumerateFiles is lazy over FindNextFile, and deleting out of a directory still being
        // walked is implementation-defined. Cleared at all because nothing between two runs clears
        // artifacts/ — a renamed fixture would otherwise leave a document the gate kept validating.
        foreach (string stale in Directory.EnumerateFiles(directory, "*.pdf").ToArray())
        {
            File.Delete(stale);
        }

        string root = Path.Combine(RepoPaths.Root, "artifacts", PdfA2bArtifacts);

        foreach ((string Fixture, FontSubstitution[] Substitutions, string[] Embedded) row in Rows)
        {
            string fixtureId = row.Fixture;
            using ConversionRunResult run = Pdfa(fixtureId);

            run.Pdf.Length.ShouldBeGreaterThan(0, fixtureId);

            string path = Path.Combine(directory, fixtureId.Replace('/', '-') + ".pdf");
            File.WriteAllBytes(path, run.Pdf);

            // Asserted through the gate's OWN discovery rule rather than by trusting the path: a
            // recursive sweep for *.pdf under artifacts/pdf-a2b is what verapdf-gate.ps1 does, so
            // this fails if the sibling-directory arrangement above ever stops holding.
            Directory.EnumerateFiles(root, "*.pdf", SearchOption.AllDirectories)
                .ShouldContain(path);
            new FileInfo(path).Length.ShouldBe(run.Pdf.Length, fixtureId);
        }
    }

    /// <summary>One row of <see cref="Rows"/>, by fixture id.</summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <returns>The row.</returns>
    private static (string Fixture, FontSubstitution[] Substitutions, string[] Embedded) Row(string fixtureId) =>
        Rows.Single(row => string.Equals(row.Fixture, fixtureId, StringComparison.Ordinal));

    /// <summary>One deterministic PDF/A-2b run of a committed workbook.</summary>
    /// <param name="fixtureId">The fixture whose <c>input.xlsx</c> is converted.</param>
    /// <returns>The run. The caller disposes it.</returns>
    private static ConversionRunResult Pdfa(string fixtureId) =>
        ConversionRun.Run(
            ConversionRun.Options(format: OutputFormat.PdfA),
            emitIr: false,
            path: Path.Combine(RepoPaths.Fixture(fixtureId), "input.xlsx"));

    /// <summary>
    /// This class's directory under <c>artifacts/pdf-a2b/</c>, created — a sibling of the
    /// per-framework ones <c>PdfEmission.ArtifactDirectory</c> writes and of
    /// <c>WorkbookToPdfaFixtureTests</c>', never one of them.
    /// </summary>
    /// <returns>The directory, created.</returns>
    /// <remarks>
    /// The framework segment comes off <see cref="AppContext.BaseDirectory"/>'s last component,
    /// which is the target framework because FS-00 §5 pins <c>Platform</c> to <c>AnyCPU</c> and the
    /// output tree is therefore always <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/</c>.
    /// </remarks>
    private static string ArtifactDirectory()
    {
        string framework = Path.GetFileName(
            Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));

        string directory = Path.Combine(
            RepoPaths.Root,
            "artifacts",
            PdfA2bArtifacts,
            "substitutes-" + framework);

        Directory.CreateDirectory(directory);
        return directory;
    }
}
