using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 5 run twice, and run under an ambient culture that spells numbers differently.
/// </summary>
/// <remarks>
/// <para>Two properties the rest of the step-5 suite asserts nowhere, and the reason they belong
/// together: every number step 5 <em>reports</em> is formatted, and every number it
/// <em>measures</em> was parsed out of a PDF by a third-party reader. A culture reaches both — a
/// detail written through <see cref="System.Globalization.CultureInfo.CurrentCulture"/> spells a
/// 5.5 pt drift <c>5,5</c> on a German machine and <c>5.5</c> on the Linux runner, and a reader that
/// parsed <c>72.25</c> against the ambient culture would put a token somewhere else entirely. Both
/// are silent: the codes and the band do not move, so no existing row reddens.</para>
/// <para><strong>Why this project can be caught by it at all.</strong> The rest of the tree runs
/// under <c>InvariantGlobalization=true</c>, where a culture cannot vary; this assembly opts out
/// (its csproj says why — FS-13 §3 step 5a asks for Unicode NFC, which invariant mode does not
/// perform), so the ambient culture here is live and CA1304/1305/1307/1309/1310/1311 are live with
/// it. <see cref="HostileNumberCulture"/> is the repo's own hostility helper and self-checks that
/// it is still hostile before the body runs.</para>
/// <para><strong>Every row below is written so that it cannot pass vacuously.</strong> The
/// synthetic pair puts its column at <c>x = 72.25 pt</c> and drifts it by <c>5.5 pt</c> rather than
/// at the round numbers every committed fixture uses, because a detail reading <c>72</c> and
/// <c>5</c> is spelled identically by every culture there is — and
/// <see cref="Some_detail_carries_a_fractional_number_or_these_rows_prove_nothing"/> is the row
/// that fails if that ever stops being true.</para>
/// </remarks>
public sealed class TextLayerCultureTests
{
    /// <summary>The synthetic pages' media box.</summary>
    private const double WidthPt = 612.0;

    /// <summary>The same.</summary>
    private const double HeightPt = 792.0;

    /// <summary>Where the synthetic column sits — deliberately not a whole number of points.</summary>
    private const double ColumnLeftPt = 72.25;

    /// <summary>How far the candidate drew the column to the right: past RUBRIC §3.2 M1's 4.0 pt.</summary>
    private const double DriftPt = 5.5;

    /// <summary>
    /// Step 5 reports the same findings, word for word, whatever the ambient culture is.
    /// </summary>
    /// <remarks>
    /// The findings are compared whole — code, page and detail — because the detail is the half a
    /// culture moves and the half RUBRIC §1.3 makes load-bearing: a finding a reader cannot
    /// reproduce from is not a citation. <see cref="PipelineFinding"/> is a record, so this is an
    /// exact comparison of every field rather than of the codes with the prose waved through.
    /// </remarks>
    [Fact]
    public void Step_5_reports_the_same_findings_under_a_hostile_culture()
    {
        (byte[] oracle, byte[] candidate) = Drifted();

        IReadOnlyList<PipelineFinding> invariant = Diff(oracle, candidate).Findings;
        IReadOnlyList<PipelineFinding> hostile = HostileNumberCulture.Run(
            () => Diff(oracle, candidate).Findings);

        // The pair is built to produce both a measured number (step 5e's drift, formatted twice
        // over -- the value and the edge's name) and a token's coordinates (step 5c's detail).
        invariant.Select(static finding => finding.Code)
            .ShouldBe([FindingCodes.TextMissing, FindingCodes.EdgeDrift], Describe(invariant));

        hostile.ShouldBe(invariant, Describe(hostile));
    }

    /// <summary>
    /// The row above and the two below are only a test while some reported number has a fraction.
    /// </summary>
    /// <remarks>
    /// A comma-decimal culture and the invariant one spell <c>72</c> and <c>5</c> the same way, so
    /// a hostile-culture comparison over a page whose geometry is whole points would pass however
    /// the details were formatted. This row holds the premise: at least one detail carries a digit,
    /// a decimal point and a digit. If the synthetic pair's geometry is ever rounded off, this
    /// fails here rather than leaving the rows above green and empty.
    /// </remarks>
    [Fact]
    public void Some_detail_carries_a_fractional_number_or_these_rows_prove_nothing()
    {
        (byte[] oracle, byte[] candidate) = Drifted();

        IReadOnlyList<PipelineFinding> findings = Diff(oracle, candidate).Findings;

        findings.ShouldContain(
            finding => HasFraction(finding.Detail),
            Describe(findings));

        // And the same claim about the geometry the details are formatted from, so that a change
        // which merely stopped PRINTING the fraction is visible here too.
        DocumentText text = TextLayer.Extract(oracle);
        text.Pages[0].Tokens.ShouldContain(token => token.LeftPt != Math.Floor(token.LeftPt));
    }

    /// <summary>
    /// Step 5a extracts one document, whatever the ambient culture is and however often it is run.
    /// </summary>
    /// <remarks>
    /// <para>The tokens are compared as records, so this is every field: the normalised text, the
    /// line the baseline grouping put it on, the pen origin, the baseline and the glyph box. A
    /// reader that parsed a PDF real against the ambient culture would move every coordinate on the
    /// page and change no token's text, which is a drift measurement that is silently wrong rather
    /// than a run that fails.</para>
    /// <para>The second invariant run is the determinism half (FS-00 §3 R4). Step 5b's tie-breaking
    /// is pinned in <c>TokenAlignmentTests</c>; what is pinned here is the extraction the whole step
    /// is a function of, and the fixture chosen is the one whose amount arrives through a no-break
    /// space — the token split that step 5a performs rather than the reader.</para>
    /// </remarks>
    [Fact]
    public void Step_5a_extracts_one_document_on_a_second_run_and_under_a_hostile_culture()
    {
        byte[] pdf = HarnessPairs.OracleBytes(HarnessPairs.NumberTypo);

        DocumentText first = TextLayer.Extract(pdf);
        DocumentText second = TextLayer.Extract(pdf);
        DocumentText hostile = HostileNumberCulture.Run(() => TextLayer.Extract(pdf));

        first.Pages.ShouldHaveSingleItem().Tokens.ShouldNotBeEmpty();
        first.Pages[0].Texts.ShouldContain("234,56");

        second.Pages[0].Tokens.ShouldBe(first.Pages[0].Tokens);
        hostile.Pages[0].Tokens.ShouldBe(first.Pages[0].Tokens);
        hostile.Anomalies.ShouldBe(first.Anomalies);
    }

    /// <summary>
    /// RUBRIC §1.3's stored extraction is the same bytes on a second run and under a hostile culture.
    /// </summary>
    /// <remarks>
    /// The stored document is what a finding is meant to be reproducible <em>from</em>, so it is
    /// the artefact this step produces and the one the determinism rule is about: the same pair of
    /// PDFs must persist byte-identical JSON twice. Compared as bytes rather than as parsed JSON
    /// because a number written through the ambient culture would still parse — as a different
    /// number, or as a string — and the point is that nothing about the file moves.
    /// </remarks>
    [Fact]
    public void The_stored_extraction_is_byte_identical_on_a_second_run_and_under_a_hostile_culture()
    {
        (byte[] oracle, byte[] candidate) = Drifted();
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-culture-");
        try
        {
            (byte[] OracleSide, byte[] CandidateSide) first = Stored(temp, "first", oracle, candidate);
            (byte[] OracleSide, byte[] CandidateSide) second = Stored(temp, "second", oracle, candidate);
            (byte[] OracleSide, byte[] CandidateSide) hostile = HostileNumberCulture.Run(
                () => Stored(temp, "hostile", oracle, candidate));

            // Non-vacuity: a stored document with no fractional coordinate in it would be spelled
            // the same way by every culture there is, and the two comparisons below would hold
            // however the numbers were written.
            HasFraction(Encoding.UTF8.GetString(first.OracleSide))
                .ShouldBeTrue("the stored extraction carries no fractional coordinate");

            second.OracleSide.ShouldBe(first.OracleSide);
            second.CandidateSide.ShouldBe(first.CandidateSide);
            hostile.OracleSide.ShouldBe(first.OracleSide);
            hostile.CandidateSide.ShouldBe(first.CandidateSide);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>A token spells itself for a diagnostic in one language, whatever the culture is.</summary>
    /// <remarks>
    /// <see cref="NormalisedToken.ToString"/> is what a failed assertion in every step-5 suite
    /// prints, so a coordinate spelled two ways is two different reports of one measurement.
    /// </remarks>
    [Fact]
    public void A_tokens_diagnostic_spelling_does_not_follow_the_ambient_culture()
    {
        var token = new NormalisedToken(1, 0, "Delta", ColumnLeftPt, 96.5, new RectPt(72.5, 88.5, 30.0, 10.0));

        string invariant = token.ToString();
        string hostile = HostileNumberCulture.Run(token.ToString);

        invariant.ShouldContain("72.25", Case.Sensitive);
        invariant.ShouldContain("96.5", Case.Sensitive);
        hostile.ShouldBe(invariant);
    }

    /// <summary>Whether a string carries a digit, a decimal point and a digit, in that order.</summary>
    /// <param name="text">The string.</param>
    /// <returns>Whether it does.</returns>
    private static bool HasFraction(string text)
    {
        for (int index = 1; index + 1 < text.Length; index++)
        {
            if (text[index] == '.' && char.IsAsciiDigit(text[index - 1]) && char.IsAsciiDigit(text[index + 1]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>One step-5 run whose extraction is persisted, and the two files it wrote.</summary>
    /// <param name="root">The temporary directory the run's store lives under.</param>
    /// <param name="name">A name for this run's store root, so three runs do not overwrite one file.</param>
    /// <param name="oracle">The oracle's bytes.</param>
    /// <param name="candidate">The candidate's bytes.</param>
    /// <returns>The two stored documents, as bytes.</returns>
    private static (byte[] OracleSide, byte[] CandidateSide) Stored(
        DirectoryInfo root,
        string name,
        byte[] oracle,
        byte[] candidate)
    {
        var store = new TextExtractionStore(Path.Combine(root.FullName, name));
        TextLayerDiffResult result = Diff(oracle, candidate, store);

        return (
            File.ReadAllBytes(result.OracleExtractionPath.ShouldNotBeNull()),
            File.ReadAllBytes(result.CandidateExtractionPath.ShouldNotBeNull()));
    }

    /// <summary>Every finding on one line, for an assertion's message.</summary>
    /// <param name="findings">The run's findings.</param>
    /// <returns>The line.</returns>
    private static string Describe(IReadOnlyList<PipelineFinding> findings) =>
        string.Join("; ", findings.Select(static finding => finding.Code + " " + finding.Detail));

    /// <summary>Step 5 alone over two synthetic documents, with no media-box delta to speak of.</summary>
    /// <param name="oracle">The oracle's bytes.</param>
    /// <param name="candidate">The candidate's bytes.</param>
    /// <param name="store">Where to persist the extraction, or null.</param>
    /// <returns>The step's measurements.</returns>
    private static TextLayerDiffResult Diff(byte[] oracle, byte[] candidate, TextExtractionStore? store = null) =>
        TextLayerDiff.Run("synthetic-culture", oracle, candidate, [new MediaBoxDelta(1, 0.0, 0.0)], [], store);

    /// <summary>
    /// A one-page pair whose column moved 5.5 pt sideways and whose last word also changed.
    /// </summary>
    /// <returns>The two documents.</returns>
    /// <remarks>
    /// Four words in one column at <see cref="ColumnLeftPt"/>, which is a four-word cluster and
    /// therefore a shared edge grid line (RUBRIC §2); the candidate draws all four
    /// <see cref="DriftPt"/> to the right, which is the MAJOR side of RUBRIC §3.2 M1. The fourth
    /// word is misspelled in the candidate so that step 5c's <c>Changed</c> arm — the one whose
    /// detail carries a token's own coordinates — fires as well. Three matched pairs remain in the
    /// four-word cluster, which is what the cluster's median is taken over.
    /// </remarks>
    private static (byte[] Oracle, byte[] Candidate) Drifted()
    {
        (string Text, double BaselineTopPt)[] rows =
        [
            ("Alpha", 96.5),
            ("Beta", 116.5),
            ("Gamma", 136.5),
            ("Delta", 156.5),
        ];

        return (
            Write(MinimalPdfPage.OfText(
                [.. rows.Select(static row => new MinimalPdfText(row.Text, ColumnLeftPt, row.BaselineTopPt))])),
            Write(MinimalPdfPage.OfText(
                [
                    .. rows.Select(static row => new MinimalPdfText(
                        string.Equals(row.Text, "Delta", StringComparison.Ordinal) ? "Delto" : row.Text,
                        ColumnLeftPt + DriftPt,
                        row.BaselineTopPt)),
                ])));
    }

    /// <summary>Writes a document over the plain Helvetica resource.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Write(params MinimalPdfPage[] pages) => MinimalPdf.Write(
        new MinimalPdfDocument(WidthPt, HeightPt, [new MinimalPdfFont("F1", "Helvetica", [])], pages));
}
