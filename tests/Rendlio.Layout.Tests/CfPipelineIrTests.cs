using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §7 carried all the way into FS-08's IR: every committed CF fixture parsed, walked by §7's
/// pipeline, composed by §6 step 3, painted in §7's order, and then handed to the IR's own validator
/// and its own canonical writer.
/// </summary>
/// <remarks>
/// <para><b>What this adds over the per-type tests.</b> <see cref="CfCellPaintTests"/> asserts the
/// paint order and the translation for hand-built plans, and <see cref="CfSheetEvaluationTests"/>
/// asserts the walk and the emission. Neither of them ever produces an <em>artefact</em>: the ops
/// leave <see cref="CfCellPaint"/> as records and are read back as records, so nothing in the tree
/// says that what FS-04 emits is an op FS-08 admits. An op with a NaN coordinate, an unclosed path or
/// a negative stroke width is caught by <see cref="IrValidator"/> and by nothing else in this
/// assembly — and by the time an emitter meets it the answer is exit 5 (FS-08 §7: an invalid document
/// is an engine bug).</para>
/// <para><b>The geometry is injected, exactly as the cell sequence is.</b> §7's paint takes the
/// rectangles FS-03 §8 measures, and FS-03's pagination does not exist on this base — so the page and
/// the cell grid below are stated here, the same seam
/// <see cref="CfSheetEvaluation.Walk(IEnumerable{CellRef})"/> takes for
/// <c>sheet.RenderedCells</c>. Stating one is not inventing FS-03's: nothing is asserted about
/// <em>where</em> a cell is, only that what CF paints into a rectangle is a legal IR document and the
/// same one twice. The day FS-03's measurement lands, the golden <c>expected.ir.json</c> this front
/// owes replaces the grid and keeps the two claims.</para>
/// <para><b>The double-emission byte-compare (FS-07 §8) is the second test.</b> It is per CF fixture
/// and not per visual fixture, because determinism is a property of the pipeline rather than of a
/// picture — a fixture whose rules paint nothing still serialises, and a run that leaked a hash seed,
/// an ambient culture or an unordered dictionary into the ops would show up in its bytes as readily
/// as in a data bar's.</para>
/// </remarks>
public sealed class CfPipelineIrTests
{
    /// <summary>A4 in points — inside FS-08 §7's 1 pt … 14 400 pt page-side range.</summary>
    private const double PageWidthPt = 595.276;

    /// <summary>A4 in points; see <see cref="PageWidthPt"/>.</summary>
    private const double PageHeightPt = 841.89;

    /// <summary>A cell's width, in points. Any positive number does; this one is Excel's default column.</summary>
    private const double CellWidthPt = 48.0;

    /// <summary>A cell's height, in points — Excel's default row.</summary>
    private const double CellHeightPt = 14.4;

    /// <summary>
    /// The inset from the cell box to FS-03 §8.1's interior, one grid border on each side. 0.75 pt is
    /// the width FS-04 §5.9 states for the bar's own outline, reused here so the two rectangles this
    /// front takes are visibly different — a paint site that passed one for both would place the icon
    /// by this much and the assertions below would still hold, which is why
    /// <c>CfCellPaintTests.The_icon_is_placed_against_the_cell_box_and_not_the_interior</c> is the test
    /// that catches it and this one does not claim to.
    /// </summary>
    private const double BorderInsetPt = 0.75;

    /// <summary>Every fixture FS-04's evaluation front asserts against.</summary>
    public static TheoryData<string, string?> Fixtures
    {
        get
        {
            // CF/defined-name-today and CF/cellis-computed each declare two sheets and every other
            // fixture declares one, so the sweep unit is a (fixture, sheet) pair rather than an id —
            // CfFixtureNames.AllSheets's own remarks say why. A null sheet does NOT mean "the only
            // one there is": it means "not named here", and CfRun.Of resolves it through
            // CfFixtureNames.EvaluatedSheetOf, which names CF/cellis-computed's rule sheet.
            TheoryData<string, string?> data = [];
            foreach ((string fixture, string? sheet) in CfFixtureNames.AllSheets)
            {
                data.Add(fixture, sheet);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_op_section_7s_paint_produces_is_one_FS_08_admits(string fixture, string? sheet)
    {
        // FS-08 §7's whole check table, over what FS-04 actually emits for a real workbook. The
        // findings are printed rather than counted: IrValidationError.ToString is `path: message`,
        // so a failure names the op index and the member, which is the difference between "the IR is
        // invalid" and a diagnosis.
        DocumentIr document = Paint(fixture, sheet);

        IrValidator.Validate(document).Errors
            .Select(static error => error.ToString())
            .ShouldBeEmpty(fixture);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_painted_document_survives_the_canonical_form_unchanged(string fixture, string? sheet)
    {
        // FS-08 §6's canonical serializer is the only spelling a golden `expected.ir.json` may be
        // written in (CONTRIBUTING.md, FS-08 §6), so the ops this front produces have to make the round
        // trip through it without moving. It is a real check and not a tautology about the writer:
        // a double that only survives as `1.0000000000000002` at full precision, or a path argument
        // the reader folds, comes back different here — and the golden IRs this front still owes are
        // written by exactly this route.
        DocumentIr document = Paint(fixture, sheet);
        string written = IrJson.Write(document);

        IrJson.Write(IrJson.Read(written)).ShouldBe(written, fixture);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Two_runs_over_one_fixture_emit_byte_identical_canonical_IR(string fixture, string? sheet)
    {
        // FS-07 §8's double-emission compare, at the layer this front owns: two independent parses,
        // two pipelines, two paint passes, and the canonical bytes of each compared. FS-00 §3 R4 is
        // the requirement and `CF/time-period` is the one fixture that would fail it for a reason
        // that is not a bug — §5.7's reference date — so it runs against the date its own fixture
        // pins rather than against a clock (Reference below).
        //
        // Two parses rather than two writes of one document: a determinism test over one object
        // graph asserts that the WRITER is a function, which Rendlio.Ir.Tests already owns. What is
        // in question here is the pipeline, and only a second parse re-runs it.
        byte[] first = Bytes(fixture, sheet);
        byte[] second = Bytes(fixture, sheet);

        // The text first, so a difference is readable — a byte[] mismatch on a hundred kilobytes
        // reports an index and nothing a reader can act on.
        IrJson.Write(Paint(fixture, sheet)).ShouldBe(IrJson.Write(Paint(fixture, sheet)), fixture);

        // Then the bytes, which is the claim FS-07 §8 makes: the encoding is part of the artefact
        // (FS-08 §6 — UTF-8, no BOM), so equal text over unequal bytes is still a drift.
        second.Length.ShouldBe(first.Length, fixture);
        second.ShouldBe(first, fixture);
    }

    [Theory]
    [InlineData(CfFixtureNames.ColorScale)]
    [InlineData(CfFixtureNames.DataBarClassic)]
    [InlineData(CfFixtureNames.DataBarX14)]
    [InlineData(CfFixtureNames.IconSetsAll)]
    [InlineData(CfFixtureNames.DxfMerge)]
    [InlineData(CfFixtureNames.PriorityStop)]
    public void The_six_visual_fixtures_each_paint_something(string fixture)
    {
        // Non-vacuity for the three theories above, and the only place it can be stated: an empty
        // document is valid IR, round-trips exactly, and is byte-identical to itself — so a paint
        // pass that emitted nothing at all would pass every assertion in this class. These six are
        // the fixtures the front's own plan calls visual, which is to say the ones whose rules claim
        // a fill, a bar or an icon; the other fourteen are matcher and refusal fixtures, and several
        // of them legitimately paint nothing.
        IReadOnlyList<IrOp> ops = Paint(fixture).Pages.ShouldHaveSingleItem().Ops;

        ops.ShouldNotBeEmpty(fixture);

        // And the ops are the kinds §7's first three items produce and no others — text is FS-03
        // §8's and is deliberately not here (CfCellLayers' own remarks), so a text op turning up
        // would mean this module had started shaping glyphs. Filtered rather than asserted with a
        // predicate so that a failure names the op that does not belong.
        ops.Where(static op => op is not (IrFillRectOp or IrStrokePathOp or IrLineOp or IrFillPathOp))
            .Select(static op => op.GetType().Name)
            .ShouldBeEmpty(fixture);
    }

    /// <summary>
    /// One fixture's ops as the canonical bytes FS-08 §6 defines — the artefact a golden
    /// <c>expected.ir.json</c> is, produced by the only writer allowed to produce one.
    /// </summary>
    private static byte[] Bytes(string fixture, string? sheet = null) =>
        IrJson.WriteUtf8(Paint(fixture, sheet));

    /// <summary>
    /// FS-04 §7 end to end for one fixture: parse, <c>EvaluateSheet</c>, §6 step 3's composition and
    /// §7's paint order, gathered into one page.
    /// </summary>
    /// <remarks>
    /// The whole sheet's cells are handed to <see cref="CfSheetEvaluation.Walk(IEnumerable{CellRef})"/>
    /// in document order, uncovered ones included, so the walk's own <c>if cand.IsEmpty: continue</c>
    /// runs here rather than being pre-empted by a filter in the test. What comes back is what §7
    /// hands <c>EmitResolved</c>, and each record is composed and painted exactly as FS-03's cell pass
    /// will compose and paint it.
    /// </remarks>
    private static DocumentIr Paint(string fixture, string? sheet = null)
    {
        DateOnly? reference = Reference(fixture);
        CfRunResult run = CfRun.Of(fixture, referenceDate: reference, sheetName: sheet);

        // The pipeline's own accumulator. Not the parse's: this is the report §7's pass writes into,
        // and sharing one would leave the ops depending on whether the parse had already run.
        var report = new ReportBuilder(CfRun.Messages);
        var pipeline = CfSheetEvaluation.Create(
            run.Sheet,
            run.Styles,
            report,
            new CfEvaluationContext(
                reference ?? CfReferenceDate.DeterministicReferenceDate,
                DateSystem.Date1900),
            CfRun.Limits);

        List<IrOp> ops = [];
        foreach (CfResolvedCell resolved in pipeline.Walk(Addresses(run.Sheet)))
        {
            IrRect cell = Box(resolved.Cell);

            ops.AddRange(CfCellPaint.Build(
                cell,
                Interior(cell),
                CfComposition.Compose(resolved.Facets, run.BaseAt(resolved.Cell.ToA1()), run.Styles),

                resolved.Facets,

                // One alignment for every cell, because §5.10 places the icon by it and this class
                // asserts nothing about where the glyph lands — CfIconBoxTests owns that, per value
                // of FS-01 §6.8's five. A test that varied it here would be re-asserting §5.10
                // through a page whose rectangles it invented.
                VerticalAlignment.Bottom).InPaintOrder);
        }

        return new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            [],
            [],
            [new IrPage(PageWidthPt, PageHeightPt, ops)]);
    }

    /// <summary>
    /// FS-04 §5.7's <b>R</b> for a fixture — the date <c>CF/time-period</c>'s own assertions pin, and
    /// nothing for every other fixture, which then takes the date a <c>--deterministic</c> run
    /// resolves to.
    /// </summary>
    /// <remarks>
    /// The one fixture whose emission moves with the date. Left to the deterministic default it would
    /// still be reproducible — that default is a constant, not a clock — but it would exercise §5.7's
    /// second branch for a fixture written against its third, and the ops would be those of a
    /// workbook nobody measured.
    /// </remarks>
    private static DateOnly? Reference(string fixture) =>
        string.Equals(fixture, CfFixtureNames.TimePeriod, StringComparison.Ordinal)
            ? CfFixtureNames.TimePeriodReference
            : null;

    /// <summary>The sheet's own cells, in the order FS-01 §3 wrote them.</summary>
    /// <remarks>
    /// The stand-in for <c>sheet.RenderedCells</c>, and the widest one available: FS-03 §4.2(a) makes
    /// every cell the sheet holds significant, so any rendered-cell set FS-03 could produce is a
    /// subset of this. Handing the walk a superset is the safe direction for the two claims here —
    /// more ops to validate, and more of the pipeline exercised twice.
    /// </remarks>
    private static IEnumerable<CellRef> Addresses(Sheet sheet) =>
        sheet.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.Ref);

    /// <summary>
    /// A cell's rectangle on the injected grid: a pure function of the address, top-left origin,
    /// points (FS-00 §6).
    /// </summary>
    /// <remarks>
    /// A function and not a table, so the grid cannot go stale when a fixture gains a row. It is also
    /// why the double-emission compare is meaningful: two runs of one fixture reach the same address
    /// and therefore the same rectangle, so any difference in the bytes came from the pipeline.
    /// </remarks>
    private static IrRect Box(CellRef cell) => new(
        (cell.Col1 - 1) * CellWidthPt,
        (cell.Row1 - 1) * CellHeightPt,
        CellWidthPt,
        CellHeightPt);

    /// <summary>FS-03 §8.1's interior of a cell box — inside the grid borders on all four sides.</summary>
    private static IrRect Interior(IrRect cell) => new(
        cell.X + BorderInsetPt,
        cell.Y + BorderInsetPt,
        cell.W - (2 * BorderInsetPt),
        cell.H - (2 * BorderInsetPt));
}
