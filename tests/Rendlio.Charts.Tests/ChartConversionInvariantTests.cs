using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The contracts the chart seam states about the documents it helps produce, over the four
/// <c>CHT/</c> render fixtures: FS-08 §7's IR contract, the one-font-table invariant FS-05 §1's seam
/// rests on, and the byte-for-byte determinism of the PDF beside the IR.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a second determinism row beside §11 S8.</b> S8 compares the canonical IR of two runs, and
/// that is the FS's own wording. RE-1163's acceptance asks for the output too: a chart that lays out
/// deterministically and is then emitted through a stage that is not — an object order, a subset tag,
/// a date — is a difference no IR comparison can see, and the PDF is what a consumer diffs.
/// </para>
/// <para>
/// <b>What the font row can and cannot witness.</b> <c>Rendlio.Engine</c>'s chart painter is handed
/// the conversion's own <c>FontResolver</c> and <c>TextShaper</c> rather than a second pair, so that
/// an <c>IrTextOp.FontId</c> a chart writes indexes the same <c>DocumentIr.Fonts</c> table the
/// sheet's cells do and so that FS-06 §11.1's subset union is accumulated once. The rows below pin
/// the observable half of that — every id resolves, and a chart drawing the theme's minor latin adds
/// no second entry for the face its cells already use. The other half, that every gid a chart draws
/// survives into the embedded subset, is visible only with the PDF parsed;
/// <c>Rendlio.Engine.Tests</c>' <c>Every_gid_a_text_op_draws_is_in_the_embedded_subset</c> is where
/// that shape of assertion lives, and it runs over a fixture with no chart in it.
/// </para>
/// </remarks>
public sealed class ChartConversionInvariantTests
{
    /// <summary>The four fixtures, as <see cref="ChartRenderFixtureTests.Fixtures"/> lists them.</summary>
    public static TheoryData<string> Fixtures => ChartRenderFixtureTests.Fixtures;

    /// <summary>FS-08 §7: the IR a chart contributes to is valid IR.</summary>
    /// <remarks>
    /// The <c>UnknownFontId</c> row is the one this is here for — an id written against a second
    /// font table would resolve against neither this document's nor any other's.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_document_a_chart_is_drawn_into_satisfies_the_IR_contract(string fixture)
    {
        IrValidationResult result = IrValidator.Validate(ChartConversionRun.Convert(fixture).Document);

        result.IsValid.ShouldBeTrue(
            $"{fixture}: " + string.Join("; ", result.Errors.Select(static error => error.ToString())));
    }

    /// <summary>Every text op the document carries indexes the one font table it declares.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_text_op_indexes_the_one_font_table(string fixture)
    {
        ChartConversion run = ChartConversionRun.Convert(fixture);

        List<IrTextOp> text = [.. run.Ops.OfType<IrTextOp>()];
        text.ShouldNotBeEmpty(fixture);

        foreach (IrTextOp op in text)
        {
            op.FontId.ShouldBeInRange(0, run.Document.Fonts.Count - 1, $"{fixture}: '{op.Unicode}'");
        }
    }

    /// <summary>
    /// The chart's text and the sheet's cells resolve to the same face, because they were resolved
    /// by the same <c>FontResolver</c>.
    /// </summary>
    /// <remarks>
    /// <c>CHT/column-clustered-basic</c> is the workbook this can be read off: its cells are styled
    /// with the workbook's default font and its chart takes §7's theme minor latin, which is the
    /// same typeface, so a resolver shared between them yields one entry and one id for both.
    /// </remarks>
    [Fact]
    public void The_chart_and_the_cells_share_one_resolved_face()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        List<IrTextOp> chart =
        [
            .. run.Ops.OfType<IrTextOp>()
                .Where(static op => op.Rgba == ChartFixtureExpectations.TextColor.Value),
        ];
        List<IrTextOp> cells =
        [
            .. run.Ops.OfType<IrTextOp>()
                .Where(static op => op.Rgba != ChartFixtureExpectations.TextColor.Value),
        ];

        chart.ShouldNotBeEmpty("§7 colours every chart string sRGB(89,89,89)");
        cells.ShouldNotBeEmpty("the fixture's sheet carries the data the chart plots");

        IReadOnlyList<int> chartFonts = [.. chart.Select(static op => op.FontId).Distinct().Order()];
        IReadOnlyList<int> cellFonts = [.. cells.Select(static op => op.FontId).Distinct().Order()];

        chartFonts.ShouldHaveSingleItem();
        cellFonts.ShouldHaveSingleItem();
        chartFonts[0].ShouldBe(cellFonts[0]);

        // And the table has that one entry and no duplicate of it: a second resolver would have
        // produced the same face from the same bytes under a second id.
        run.Document.Fonts
            .Select(static font => font.SourceSha256)
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBe(run.Document.Fonts.Count);
    }

    /// <summary>Two runs over one workbook write the same PDF, byte for byte.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Two_runs_of_one_workbook_produce_identical_PDF_bytes(string fixture)
    {
        byte[] first = ChartConversionRun.Convert(fixture).Pdf;
        byte[] second = ChartConversionRun.Convert(fixture).Pdf;

        first.ShouldNotBeEmpty(fixture);
        second.Length.ShouldBe(first.Length, fixture);
        second.ShouldBe(first, fixture);
    }
}
