using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The two measured tables <c>spec/fixtures/PDF/size-budget/README.md</c> publishes for the shipped
/// emitter — the residual table behind "within 130 bytes", and the page-cost sweep behind "about
/// 270 bytes a page" — held against the bytes <see cref="PdfSharpEmitter"/> actually returns.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these numbers need a test and not only a measurement.</b> RE-998's ruling is an
/// extrapolation: two anchor scales define a line, and the line predicts what the fixture's 824,000
/// ops cost through the shipped emitter — which is the whole argument that FS-07 §12's end-to-end
/// arm cannot be reached by buying ops. <see cref="SizeBudgetShippedEmitterTests"/> pins the two
/// anchors and the prediction. What it does not pin is the evidence that the line is *usable* over
/// the range it is applied to: four further scales stated in the README, and a page-count term the
/// README states because the rate is fitted at two pages and applied to eight. Those eleven byte
/// counts sit in a public file with nothing holding them, and the failure mode is specific rather
/// than hypothetical — an encoder change reddens the two anchors, someone refreshes the two
/// anchors, and the tables that justify the band go quietly stale while the suite is green.
/// <c>PdfRasterAgreementFixtureTests</c> says the same thing about the same risk in its own words:
/// two copies of one set of numbers is how an oracle rots.
/// </para>
/// <para>
/// <b>Three claims, and each is checked against the thing it is a claim about.</b> The arrays below
/// are the transcription. One test holds them against bytes emitted this run, so a drift in what
/// the encoder achieves reddens; another holds them against the README's own cells, so a table
/// edited to whatever a changed implementation produced reddens too. The derived claims — the
/// 130-byte bound and the page cost — are computed from the emissions rather than from the
/// transcription, so they are statements about this run's documents and not about this file.
/// </para>
/// <para>
/// <b>Its own class, for the reason <see cref="SizeBudgetShippedEmitterTests"/> is one.</b> That
/// class's remarks state its own cost — two emissions, 682,502 bytes — and tests appended to it
/// would falsify the sentence silently. This class states its own instead: eight emissions,
/// 240,576 ops between them, and <see cref="Emit"/> returns a length rather than an array, so the
/// longest document any of them holds (905,231 bytes) is unreachable the moment it is measured. The
/// pair of anchor scales is re-emitted here rather than read across from that class, so each class
/// answers out of documents it built itself.
/// </para>
/// <para>
/// <b>Both frameworks, like everything else in this assembly.</b> The lengths are
/// <see cref="PinnedFlate"/>'s output through PdfSharp's object layer, and the csproj's comment says
/// why a pin that ran only on <c>net10.0</c> would be silent on the framework that made the pin
/// necessary. Measured identical on <c>net8.0</c> and <c>net10.0</c>.
/// </para>
/// </remarks>
public sealed class SizeBudgetShippedEmitterTableTests : IClassFixture<EmittedSizeBudgetTables>
{
    /// <summary>The fixture directory whose README carries both tables.</summary>
    private const string Readme = "spec/fixtures/" + SizeBudgetDocument.Fixture + "/README.md";

    /// <summary>
    /// Pages every row of the residual table carries. The table's own header says "total ops,
    /// 2 pages", and holding the page count fixed is what makes that column a scale sweep rather
    /// than two variables moving at once.
    /// </summary>
    private const int ResidualPages = 2;

    /// <summary>Index of the lower anchor — 18,000 total ops — in the arrays below.</summary>
    private const int LowerAnchor = 2;

    /// <summary>Index of the upper anchor — 36,000 total ops.</summary>
    private const int UpperAnchor = 3;

    /// <summary>
    /// Total ops the page sweep holds constant while the page count moves. Divisible by every page
    /// count swept, so each shape is the same op budget cut a different number of ways.
    /// </summary>
    private const int SweepOps = 18_000;

    /// <summary>
    /// The bound the README claims for the residuals — "within **130 bytes** at every scale
    /// measured". Asserted as a bound and not as four exact residuals: the four exact lengths are
    /// pinned in <see cref="ResidualBytes"/>, and a second copy of the same information subtracted
    /// differently would only be two things to refresh.
    /// </summary>
    private const int ResidualBound = 130;

    /// <summary>
    /// The per-page cost this section published before RE-690 gave every document its own
    /// `/OutputIntent`, XMP packet and DocInfo. A fact about an emitter that no longer exists, so it
    /// is written down rather than measured; the figure it moved to is computed from this run's
    /// documents in
    /// <see cref="The_page_cost_the_metadata_note_reports_is_the_one_this_run_computes"/>.
    /// </summary>
    private const int PerPageBeforeMetadata = 267;

    /// <summary>Ops per page for each row of the README's residual table, in the table's order.</summary>
    private static readonly int[] ResidualOpsPerPage = [4_096, 8_192, 9_000, 18_000, 27_000, 36_000];

    /// <summary>That table's <c>EndDoc</c> column, transcribed.</summary>
    private static readonly int[] ResidualBytes = [105_630, 208_282, 228_440, 454_062, 679_776, 905_231];

    /// <summary>
    /// Page counts of the sweep's two published endpoints. The README states these two in prose —
    /// "228,215 bytes on one page and 230,092 on eight" — and the intermediate shapes it does not
    /// state are left unemitted: what the extrapolation needs is the endpoints, because the per-page
    /// cost and the eight-page under-count are both differences between them.
    /// </summary>
    private static readonly int[] SweepPages = [1, 8];

    /// <summary>The bytes those two return, transcribed.</summary>
    private static readonly int[] SweepBytes = [228_215, 230_092];

    private readonly EmittedSizeBudgetTables _tables;

    /// <summary>Takes the eight emissions xUnit built for this class.</summary>
    /// <param name="tables">The measured lengths, in the order of the two arrays above.</param>
    public SizeBudgetShippedEmitterTableTests(EmittedSizeBudgetTables tables)
    {
        _tables = tables;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Every_scale_the_residual_table_publishes_emits_the_bytes_it_publishes(int k)
    {
        // The transcription against the implementation. Two of these six are the anchors
        // SizeBudgetShippedEmitterTests already pins — deliberately, because a row of this table
        // that disagreed with that class's constant would mean the two files describe different
        // documents, and the cheapest place to find that out is here.
        Assert.Equal(ResidualBytes[k], _tables.Residual[k]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Every_row_of_the_residual_table_is_the_row_the_README_publishes(int k)
    {
        // The transcription against the README. Without this the arrays above are an oracle that
        // gates nothing in the public file: the table could be edited to whatever a changed
        // encoder produced and every assertion in this class would stay green.
        //
        // The row is located by its first cell and its first three cells are checked as one
        // string, so numbers that appear elsewhere in the file cannot satisfy it while describing
        // a pairing that is wrong. The fourth column — "off by" — is arithmetic over the second and
        // the third and is deliberately not pinned: it carries a U+2212 for the negative row and an
        // em dash for the two anchors, and pinning punctuation the README never promised is how a
        // contract test starts reddening on a reformat.
        long totalOps = (long)ResidualPages * ResidualOpsPerPage[k];
        string cell = FormattableString.Invariant($"| {totalOps:N0} |");
        string row = Assert.Single(
            ReadmeLines(),
            line => line.StartsWith(cell, StringComparison.Ordinal));

        Assert.StartsWith(
            FormattableString.Invariant($"| {totalOps:N0} | {ResidualBytes[k]:N0} | {TranscribedModel(totalOps):N0} |"),
            row,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_line_the_README_states_is_the_line_the_two_anchors_measure()
    {
        // The README's model column is headed `2,818 + 225,622 × ops ÷ 18,000`, which is a claim
        // about two numbers the README states nowhere else. Both are read here as differences of
        // bytes emitted this run: the marginal cost is the gap between the anchors, and the fixed
        // part is what is left of the lower anchor once its own ops are paid for.
        //
        // SizeBudgetShippedEmitterTests names both as constants — MarginalBytes and
        // TwoPageFixedBytes — and that is not this test's job made redundant but its other half:
        // those pin what the emitter does, this pins that the public file says the same thing. A
        // README refreshed to a changed implementation reddens here and nowhere there.
        long marginal = _tables.Residual[UpperAnchor] - _tables.Residual[LowerAnchor];
        long fixedPart = _tables.Residual[LowerAnchor] - marginal;

        string readme = SpecFixtures.ReadRepositoryText(Readme);

        Assert.Contains(
            FormattableString.Invariant($"{fixedPart:N0} fixed bytes plus {marginal:N0} deflated bytes per {AnchorOps:N0} ops"),
            readme,
            StringComparison.Ordinal);

        // And the header of the column the row test reads, so the model those rows are checked
        // against is the model the README says it is publishing.
        Assert.Contains(
            FormattableString.Invariant($"`{fixedPart:N0} + {marginal:N0} × ops ÷ {AnchorOps:N0}`"),
            readme,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_four_unanchored_scales_sit_within_the_bound_the_README_claims()
    {
        // The claim the residual table exists to support, computed entirely from this run's
        // documents: the anchors define the line and the other four are measured off it. This is
        // what makes the ±1% band in SizeBudgetShippedEmitterTests a sized band rather than a hope
        // — an encoder whose curvature over this range had grown would redden here first, at four
        // scales, before the fixture-scale prediction drifted far enough to leave that band.
        long marginal = _tables.Residual[UpperAnchor] - _tables.Residual[LowerAnchor];
        long fixedPart = _tables.Residual[LowerAnchor] - marginal;

        for (int k = 0; k < ResidualOpsPerPage.Length; k++)
        {
            long totalOps = (long)ResidualPages * ResidualOpsPerPage[k];
            long residual = _tables.Residual[k] - (fixedPart + (marginal * totalOps / AnchorOps));

            // The anchors lie on the line by construction and say nothing; asserting it anyway is
            // what keeps "by construction" a checked statement rather than a remark.
            long allowed = k is LowerAnchor or UpperAnchor ? 0 : ResidualBound;

            // Composed in two invariant pieces rather than one interpolated string spanning two
            // source lines: `$"a" + $"b"` is a plain concatenation, and the culture that formats
            // the separators would be the host's.
            string measured = FormattableString.Invariant(
                $"{totalOps:N0} ops emits {_tables.Residual[k]:N0} bytes, {residual:N0} off the line the anchors define");

            Assert.True(
                Math.Abs(residual) <= allowed,
                measured + FormattableString.Invariant($" — past the {allowed:N0} bytes this scale is allowed"));
        }

        Assert.Contains(
            FormattableString.Invariant($"{ResidualBound:N0} bytes"),
            SpecFixtures.ReadRepositoryText(Readme),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Both_endpoints_of_the_page_sweep_emit_the_bytes_the_README_publishes(int k)
    {
        // The same two-sided check as the residual table, for the sweep the README states in prose:
        // emitted against transcribed, and transcribed against the file.
        Assert.Equal(SweepBytes[k], _tables.Sweep[k]);

        Assert.Contains(
            FormattableString.Invariant($"{SweepBytes[k]:N0}"),
            SpecFixtures.ReadRepositoryText(Readme),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_costs_what_the_README_says_and_the_two_page_intercept_undercounts_eight()
    {
        // The correction the extrapolation is not told about, measured rather than assumed: the
        // rate is fitted on two-page documents and applied to the fixture's eight, and a page costs
        // bytes of its own — its own deflate stream as well as its own object pair.
        //
        // Both numbers are differences between documents carrying the SAME op count, so the
        // marginal rate cancels out of each and neither depends on the line above. That is why this
        // test needs only the endpoints: the per-page cost is the gap between one page and eight
        // spread over the seven added, and the under-count is what an eight-page document costs
        // over the two-page one the intercept was read from.
        long perPage = (_tables.Sweep[1] - _tables.Sweep[0]) / (SweepPages[1] - SweepPages[0]);
        long undercount = _tables.Sweep[1] - _tables.Residual[LowerAnchor];

        Assert.InRange(perPage, 260, 280);
        Assert.InRange(undercount, 1_600, 1_700);

        string readme = SpecFixtures.ReadRepositoryText(Readme);

        Assert.Contains("270 bytes a page", readme, StringComparison.Ordinal);
        Assert.Contains("roughly 1,650", readme, StringComparison.Ordinal);
    }

    [Fact]
    public void The_page_cost_the_metadata_note_reports_is_the_one_this_run_computes()
    {
        // The one live number in §"The fixed term moved once, and this is what moved it". That
        // section attributes the rise object by object and then names each derived figure that did
        // NOT move — the rate, the four residuals, the under-count — because the rise cancels out of
        // a difference between two documents that both paid it. The per-page cost is the exception
        // it reports, and it is the exception because its two operands rose by different amounts:
        // 372 on the one-page sweep endpoint against 376 everywhere else.
        //
        // Held here and not in A_page_costs_what_the_README_says…, which reads the rounded "270
        // bytes a page" the ruling rests on: 267 and 268 both sit inside that band, so the band
        // cannot see this number, and a figure published to the byte with nothing holding it is the
        // failure mode this class exists for.
        long perPage = (_tables.Sweep[1] - _tables.Sweep[0]) / (SweepPages[1] - SweepPages[0]);

        // The section spells the pair "(267 → 268)", and the comparison is Ordinal, so that arrow
        // is U+2192 and not the ASCII "->" a later hand might reach for — the two are one glyph
        // apart in a diff and would part this assertion from the file without either number
        // changing.
        Assert.Contains(
            FormattableString.Invariant($"({PerPageBeforeMetadata:N0} → {perPage:N0})"),
            SpecFixtures.ReadRepositoryText(Readme),
            StringComparison.Ordinal);
    }

    /// <summary>The lower anchor's own op count, which is also the gap between the two anchors.</summary>
    private static long AnchorOps => (long)ResidualPages * ResidualOpsPerPage[LowerAnchor];

    /// <summary>
    /// The README's model column, evaluated from the <em>transcribed</em> anchors.
    /// </summary>
    /// <param name="totalOps">The scale to evaluate at.</param>
    /// <returns>The modelled length in bytes.</returns>
    /// <remarks>
    /// Transcribed and not measured, on purpose: this feeds the test that holds the arrays against
    /// the README, and a README check that read live bytes would go green on a stale table whenever
    /// the encoder happened to move to meet it. The live form of the same arithmetic is in
    /// <see cref="The_four_unanchored_scales_sit_within_the_bound_the_README_claims"/>, and
    /// <see cref="Every_scale_the_residual_table_publishes_emits_the_bytes_it_publishes"/> is what
    /// ties the two together.
    /// </remarks>
    private static long TranscribedModel(long totalOps)
    {
        long marginal = ResidualBytes[UpperAnchor] - ResidualBytes[LowerAnchor];

        return (ResidualBytes[LowerAnchor] - marginal) + (marginal * totalOps / AnchorOps);
    }

    /// <summary>
    /// The README's lines, endings normalised first — the convention the FS readers in this
    /// assembly follow, and load-bearing here because the row assertions are prefix matches on a
    /// line a stray CR would still start correctly but end wrong.
    /// </summary>
    /// <returns>The lines.</returns>
    private static string[] ReadmeLines() =>
        SpecFixtures.ReadRepositoryText(Readme).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    /// <summary>
    /// Plays the generator at one shape through the shipped emitter and returns only how long the
    /// document was.
    /// </summary>
    /// <param name="pages">Pages to build.</param>
    /// <param name="fillRectsPerPage">Ops on each of them.</param>
    /// <returns>The length of the bytes <see cref="IPdfEmitter.EndDoc"/> handed back.</returns>
    /// <remarks>
    /// The same seam <c>EmittedSizeBudgetDocument</c> uses with the emitter swapped, and the same
    /// constant metadata, so a length here is not a function of a clock or a digest. It takes a page
    /// count where <c>SizeBudgetShippedEmitterTests.Emit</c> fixes one, because the sweep is
    /// precisely the measurement that class holds constant.
    /// </remarks>
    internal static int Emit(int pages, int fillRectsPerPage)
    {
        DocumentIr document = SizeBudgetDocument.Build(pages, fillRectsPerPage);
        using var emitter = new PdfSharpEmitter(document);

        return IrPlayback.Play(
            document,
            emitter,
            SizeBudgetFixtureTests.Meta(),
            PdfProfile.Pdf17,
            new Dictionary<int, PdfFontPayload>()).Length;
    }

    /// <summary>Emits every shape both tables name, in their published order.</summary>
    /// <returns>The residual table's six lengths and the page sweep's two.</returns>
    internal static (int[] Residual, int[] Sweep) EmitBothTables()
    {
        int[] residual = new int[ResidualOpsPerPage.Length];
        for (int k = 0; k < residual.Length; k++)
        {
            residual[k] = Emit(ResidualPages, ResidualOpsPerPage[k]);
        }

        int[] sweep = new int[SweepPages.Length];
        for (int k = 0; k < sweep.Length; k++)
        {
            sweep[k] = Emit(SweepPages[k], SweepOps / SweepPages[k]);
        }

        return (residual, sweep);
    }
}

/// <summary>
/// The eight documents <see cref="SizeBudgetShippedEmitterTableTests"/> reads, emitted once for the
/// class through <see cref="PdfSharpEmitter"/>.
/// </summary>
/// <remarks>
/// A class fixture for the reason the other two in this directory are: every test in the class reads
/// these lengths, so emitting per test would build the same 240,576 op records nine times over for
/// answers that cannot differ. Only the lengths survive the constructor — the documents themselves
/// are unreachable as soon as each is measured — so what the class holds is sixteen integers.
/// </remarks>
public sealed class EmittedSizeBudgetTables
{
    /// <summary>Emits both of the README's tables.</summary>
    public EmittedSizeBudgetTables()
    {
        (int[] residual, int[] sweep) = SizeBudgetShippedEmitterTableTests.EmitBothTables();

        Residual = residual;
        Sweep = sweep;
    }

    /// <summary>The residual table's six lengths, in the README's order.</summary>
    public IReadOnlyList<int> Residual { get; }

    /// <summary>The page sweep's two endpoint lengths, in the README's order.</summary>
    public IReadOnlyList<int> Sweep { get; }
}
