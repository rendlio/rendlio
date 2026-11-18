using System.Text.Json.Nodes;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// What <c>spec/fixtures/PDF/size-budget</c>'s document does through <see cref="PdfSharpEmitter"/> —
/// the emitter the product ships — rather than through the <see cref="ContentStreamEmitter"/> test
/// double the fixture measures, and the arithmetic that decides FS-07 OPEN-18.
/// </summary>
/// <remarks>
/// <para>
/// <b>The gap this closes is a coverage one, and it is stated here rather than left as prose.</b>
/// <see cref="SizeBudgetFixtureTests"/> answers "does this engine produce a document past FS-07
/// §12's budget, and does it then say so exactly once" against the double, whose <c>EndDoc</c> hands
/// back raw operator text. Through the shipped emitter it does not answer it at all: FS-07 §8.4
/// deflates every content stream before PdfSharp sees it, so the same display list arrives at a fifth
/// of the length and raises no W7001. That is the fixture's design working as intended — its
/// exactness is the arithmetic <c>pages × (18 + ops × 65)</c> and a deflated stream is not that sum
/// — but it leaves §12 with no end-to-end arm, and an unstated gap is one that rots.
/// </para>
/// <para>
/// <b>Legible scale, because the quantity that decides the question is scale-invariant.</b> What
/// settles whether the fixture *could* cross the budget through the shipped emitter is the deflated
/// cost of one more op, and that is a difference between two emissions: the fixed cost of a PDF —
/// catalog, page tree, DocInfo, XMP packet, xref, trailer — cancels out of it. Two documents of
/// 18,000 and 36,000 ops cost under a megabyte between them and give the rate exactly, where
/// emitting 824,000 ops a second time would pay the fixture's 291 MB again for a number this
/// subtraction already has.
/// </para>
/// <para>
/// <b>The rate really is a rate, measured 2026-11-17 over seven scales</b> — 8,192 / 16,384 / 18,000
/// / 36,000 / 54,000 / 72,000 and the fixture's own 824,000 ops — on <c>net8.0</c> and
/// <c>net10.0</c>, byte-identical on both. The two points below are exactly linear with the rest:
/// the fixed part is 2,442 bytes at both, and the deflated bytes an op costs are the
/// <see cref="MarginalBytes"/> / <see cref="MarginalOps"/> pinned here. Extrapolating the rate to
/// the fixture's 824,000 ops predicts 10,328,473 bytes against the
/// <see cref="MeasuredFixtureScaleBytes"/> really emitted — 0.05% high, which is what makes the
/// extrapolation in <see cref="The_fixtures_own_document_lands_far_inside_the_budget_through_the_shipped_emitter"/>
/// an argument rather than a hope.
/// </para>
/// <para>
/// <b>Two constants, and both TFMs assert the same ones.</b> This assembly multi-targets
/// <c>net8.0</c> and <c>net10.0</c> for the reason its csproj gives — FS-07 §8.4's guarantee is a
/// claim about the bytes both halves of the shipped library emit — so a pinned length here is a
/// cross-framework pin by construction, the same shape as
/// <c>Fs07FlateDeterminismTests</c>. Nothing in the numbers is a tuning choice: the deflated length
/// of a stream is <see cref="PinnedFlate"/>'s, which is first-party and platform-invariant, and the
/// rest is PdfSharp's object and xref layer under FS-07 §2's division of labour.
/// </para>
/// <para>
/// <b>Its own class, deliberately.</b> <see cref="SizeBudgetFixtureTests"/> and
/// <c>PdfSizeBudgetTests</c> both carry a cost section measured over the tests they hold, and both
/// would have been silently falsified by tests appended to them —
/// <see cref="SizeBudgetGeneratorTests"/>' remarks say the same thing for the same reason. The two
/// emissions are a class fixture for the reason that one is: three of the four tests read them, so
/// building them per test would pay the same 54,000 op records and 3.5 MB of operator text three
/// times over. The pair holds 681,750 bytes, and xUnit drops both when the class finishes.
/// </para>
/// </remarks>
public sealed class SizeBudgetShippedEmitterTests : IClassFixture<EmittedSizeBudgetScales>
{
    /// <summary>The module FS, read for the ruling's Open-decisions row.</summary>
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>
    /// Pages both scales carry. More than one so each emission really is a document rather than a
    /// stream, and the same at both scales so the difference between them is ops and nothing else.
    /// </summary>
    internal const int ScalePages = 2;

    /// <summary>
    /// Ops per page at the lower scale. A multiple of the generator's 9,000-value operand cycle, so
    /// the content the encoder sees is the content it sees at fixture scale rather than a document
    /// whose <c>y</c> operand never changed.
    /// </summary>
    internal const int SmallOpsPerPage = 9_000;

    /// <summary>Ops per page at the upper scale — twice the lower, same cycle alignment.</summary>
    internal const int LargeOpsPerPage = 18_000;

    /// <summary>Bytes <c>EndDoc</c> returns for <see cref="ScalePages"/> × <see cref="SmallOpsPerPage"/>.</summary>
    private const int SmallEmittedBytes = 228_064;

    /// <summary>Bytes <c>EndDoc</c> returns for <see cref="ScalePages"/> × <see cref="LargeOpsPerPage"/>.</summary>
    private const int LargeEmittedBytes = 453_686;

    /// <summary>
    /// Bytes <c>EndDoc</c> returned for the fixture's own 8 × 103,000 document through
    /// <see cref="PdfSharpEmitter"/>, measured 2026-11-17 on both frameworks. Not re-measured by
    /// these tests — that emission is the 291 MB this class exists to avoid paying twice — but not
    /// unasserted either:
    /// <see cref="The_fixtures_own_document_lands_far_inside_the_budget_through_the_shipped_emitter"/>
    /// holds it against the rate the two live emissions below produce, so a change in what the
    /// encoder achieves moves the prediction away from this number and reddens.
    /// </summary>
    private const int MeasuredFixtureScaleBytes = 10_323_213;

    /// <summary>Ops between the two scales — the denominator of the rate.</summary>
    private const int MarginalOps = ScalePages * (LargeOpsPerPage - SmallOpsPerPage);

    /// <summary>Deflated bytes between the two scales — the numerator of the rate.</summary>
    private const int MarginalBytes = LargeEmittedBytes - SmallEmittedBytes;

    /// <summary>SHA-256 of the empty byte string: this document came from no workbook.</summary>
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    private readonly EmittedSizeBudgetScales _scales;

    /// <summary>Takes the two emissions xUnit built for this class.</summary>
    /// <param name="scales">The lower and upper scale, played through the shipped emitter.</param>
    public SizeBudgetShippedEmitterTests(EmittedSizeBudgetScales scales)
    {
        _scales = scales;
    }

    [Fact]
    public void The_shipped_emitter_deflates_a_fillRect_to_a_fifth_of_the_operator_text_it_writes()
    {
        // The measurement the rest of the class reasons from, and the one thing here that is not
        // arithmetic. Both scales are emitted through the real seam — IrPlayback.Play driving
        // PdfSharpEmitter — so the only difference from the fixture's own arm is which IPdfEmitter
        // is on the other end of it.
        byte[] small = _scales.Small;
        byte[] large = _scales.Large;

        // The rate first, because it is the falsifiable half: the fixed cost of a PDF cancels out
        // of a difference, so this number moves only when what the encoder achieves on FS-07 §4's
        // fillRect text moves. An answer that had drifted here is the reason to re-take the ruling
        // in FS-07 OPEN-18, not a constant to refresh.
        Assert.Equal(MarginalBytes, large.Length - small.Length);

        // Then the two lengths themselves, which additionally pin the fixed part — 2,442 bytes of
        // catalog, page tree, DocInfo, XMP packet, xref and trailer. Stated as two constants rather
        // than as the rate plus an overhead so that a PdfSharp bump that moved the document layer
        // reddens here, where the numbers are, instead of quietly rescaling the extrapolation.
        Assert.Equal(SmallEmittedBytes, small.Length);
        Assert.Equal(LargeEmittedBytes, large.Length);

        // What the operator text would have been: the double's arm measures exactly this, and it is
        // the comparison that makes the ratio a statement about compression rather than about size.
        // Five to one, so the deflated cost of an op is about 12.5 bytes against 65 written.
        int operatorText = SizeBudgetDocument.ExpectedByteLength(ScalePages, LargeOpsPerPage)
            - SizeBudgetDocument.ExpectedByteLength(ScalePages, SmallOpsPerPage);

        Assert.Equal(MarginalOps * SizeBudgetDocument.BytesPerFillRect, operatorText);
        Assert.True(
            MarginalBytes * 4 < operatorText,
            $"{MarginalBytes} deflated bytes per {MarginalOps} ops is not under a quarter of the "
            + $"{operatorText} of operator text — the premise of FS-07 OPEN-18 has moved");
    }

    [Fact]
    public void The_fixtures_own_document_lands_far_inside_the_budget_through_the_shipped_emitter()
    {
        // §12's question asked of the shipped emitter, answered by the rate rather than by emitting
        // 824,000 ops a second time. The two numbers hold each other: the prediction is live
        // arithmetic over two emissions taken this run, and MeasuredFixtureScaleBytes is what the
        // fixture-scale emission really returned, so neither can drift alone.
        long predicted = (long)MarginalBytes * SizeBudgetDocument.TotalOps / MarginalOps;

        Assert.InRange(
            predicted,
            MeasuredFixtureScaleBytes - (MeasuredFixtureScaleBytes / 100),
            MeasuredFixtureScaleBytes + (MeasuredFixtureScaleBytes / 100));

        // And the answer: about a fifth of the budget, so this is not a document that is nearly
        // there. 51 MB of operator text, 10 MB of PDF, and no W7001 anywhere in it.
        Assert.True(
            MeasuredFixtureScaleBytes < PdfSizeBudget.BudgetBytes / 5,
            $"the fixture emits {MeasuredFixtureScaleBytes} bytes through the shipped emitter, "
            + $"which is no longer a fifth of the {PdfSizeBudget.BudgetBytes}-byte budget");

        // The control, on bytes the shipped emitter really produced: the same rule that raises the
        // warning over the double's 53,560,144 says nothing at all over these. Without it the
        // paragraph above would be an argument about lengths rather than about FS-07 §12.
        CompatibilityReport report = Record(_scales.Large);

        Assert.Empty(report.Warnings);
        Assert.Empty(report.Features);
    }

    [Fact]
    public void Crossing_the_budget_this_way_would_take_about_five_times_the_fixtures_ops()
    {
        // The costing behind FS-07 OPEN-18's ruling, kept where it can fail. If the encoder ever
        // achieved much less on this content the op count below would fall, and a fixture that had
        // become affordable is exactly the news the row is waiting for.
        long opsNeeded = (long)PdfSizeBudget.BudgetBytes * MarginalOps / MarginalBytes;

        Assert.InRange(opsNeeded, 4_100_000, 4_300_000);
        Assert.True(
            opsNeeded > 5 * (long)SizeBudgetDocument.TotalOps,
            $"{opsNeeded} ops is no longer five times the fixture's {SizeBudgetDocument.TotalOps}");

        // And what that costs before a byte is compressed: a quarter of a gigabyte of operator text,
        // against the 53,560,144 the fixture already accumulates for a 291 MB peak. The number is
        // the reason the ruling is "wait for incompressible input" rather than "buy the ops".
        long operatorText = opsNeeded * SizeBudgetDocument.BytesPerFillRect;

        Assert.True(
            operatorText > 250L * PdfSizeBudget.BytesPerMegabyte,
            $"{operatorText} bytes of operator text is under the quarter-gigabyte the ruling costs it at");
    }

    [Fact]
    public void FS_07_records_the_ruling_as_an_open_decision_the_images_row_wakes()
    {
        // The ruling is a decision this front took and did not implement, which is what the Open
        // table is for — the same shape as OPEN-3, dormant "while images are out of M1". Read by
        // subject rather than by number so that a row renumbered under a rebase still satisfies it;
        // Fs07CrossFrontTests is what holds the numbering contiguous.
        string row = Assert.Single(
            SpecFixtures.ReadRepositoryText(Fs07).Split('\n'),
            line => line.StartsWith("| OPEN-", StringComparison.Ordinal)
                && line.Contains("end-to-end arm", StringComparison.Ordinal));

        // The three things the row has to carry for it to be findable from the work that closes it:
        // what wakes it, what the fallback is, and where the fallback's bytes come from.
        Assert.Contains("F-PDF-images", row, StringComparison.Ordinal);
        Assert.Contains(SizeBudgetDocument.Fixture, row, StringComparison.Ordinal);
        Assert.Contains("ContentStreamEmitter", row, StringComparison.Ordinal);
    }

    /// <summary>
    /// Plays the generator at one scale through the shipped emitter.
    /// </summary>
    /// <param name="fillRectsPerPage">Ops per page; the page count is <see cref="ScalePages"/>.</param>
    /// <returns>The bytes <see cref="IPdfEmitter.EndDoc"/> handed back.</returns>
    /// <remarks>
    /// The same call <c>EmittedSizeBudgetDocument</c> makes, with <see cref="PdfSharpEmitter"/> in
    /// place of <see cref="ContentStreamEmitter"/> and the same metadata — every field a constant, so
    /// the pinned lengths are not a function of a clock or a digest.
    /// </remarks>
    internal static byte[] Emit(int fillRectsPerPage)
    {
        DocumentIr document = SizeBudgetDocument.Build(ScalePages, fillRectsPerPage);
        using var emitter = new PdfSharpEmitter(document);

        return IrPlayback.Play(
            document,
            emitter,
            SizeBudgetFixtureTests.Meta(),
            PdfProfile.Pdf17,
            new Dictionary<int, PdfFontPayload>());
    }

    /// <summary>Applies FS-07 §12 to one document and seals the report in diagnose mode.</summary>
    /// <param name="pdf">The bytes to measure.</param>
    /// <returns>The report, with the <c>rendered</c> occurrence visible.</returns>
    private static CompatibilityReport Record(byte[] pdf)
    {
        var builder = new ReportBuilder(PdfWarnings.Messages);
        PdfSizeBudget.Record(pdf, builder);

        return builder.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(EmptySha256, 0, "input.xlsx"),
            new JsonObject(),
            ReportMode.Diagnose,
            ScalePages,
            FormulaReport.None,
            Timings.Zero));
    }
}

/// <summary>
/// The two legible-scale documents <see cref="SizeBudgetShippedEmitterTests"/> reads, played once
/// for the class through <see cref="PdfSharpEmitter"/>.
/// </summary>
/// <remarks>
/// A class fixture for the reason <c>EmittedSizeBudgetDocument</c> is one: three of the four tests
/// read these bytes, so emitting per test would build the same 54,000 op records three times over
/// for two answers that cannot differ. The pair holds 681,750 bytes and xUnit drops it when the
/// class finishes.
/// </remarks>
public sealed class EmittedSizeBudgetScales
{
    /// <summary>Plays both scales through the shipped emitter.</summary>
    public EmittedSizeBudgetScales()
    {
        Small = SizeBudgetShippedEmitterTests.Emit(SizeBudgetShippedEmitterTests.SmallOpsPerPage);
        Large = SizeBudgetShippedEmitterTests.Emit(SizeBudgetShippedEmitterTests.LargeOpsPerPage);
    }

    /// <summary>The lower scale's document.</summary>
    public byte[] Small { get; }

    /// <summary>The upper scale's document.</summary>
    public byte[] Large { get; }
}
