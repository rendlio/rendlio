using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/indent-units</c> — FS-03 §8.4 and the discovery grid FS-03 <b>OPEN-2</b>
/// asks for: <c>alignment/@indent</c> 1..5 at three (face, size) pairs, whose measured x-offsets are
/// what encode the width of one indent unit.
/// </summary>
/// <remarks>
/// <para>
/// <b>The constant under test is provisional and this fixture does not settle it.</b> §8.4: "1 indent
/// unit = 2 × the advance of U+0020 in the cell's font at its size … The exact Excel constant is
/// OPEN-2 (do not silently trust the provisional value: the fixture task encodes it)." So what is
/// asserted here is that the implementation applies <em>that</em> rule — the multiplier from
/// <see cref="LayoutConstants.IndentSpaceAdvances"/>, the space advance from the cell's own shaped
/// font — and that the three rows come out with three different unit widths, which is what makes the
/// grid able to discriminate the candidate hypotheses at all. The measurement that closes the row is
/// the oracle rig's; the README records the task.
/// </para>
/// <para>
/// The space advance is measured through the same shaper the layout uses rather than transcribed, so
/// this reads as "the offset is the rule" and not as a table of Carlito numbers.
/// </para>
/// </remarks>
public sealed class IndentUnitsFixtureTests
{
    private const string Fixture = AlignmentFixtures.IndentUnits;

    private const double Width = AlignmentFixtures.TwentyCharsPt;

    private const double Eps = LayoutConstants.Eps;

    [Fact]
    public void Each_cells_pen_starts_one_indent_unit_per_step_right_of_the_inner_edge()
    {
        // §8.4 over §8.2's `left` row: "left edge of inner box + indent". Indent 1..5 sit in columns
        // A..E, so the same offset rule is read five times against five different inner edges.
        var run = AlignmentRun.Of(Fixture);
        IReadOnlyList<double> spaces = SpaceAdvances();

        for (int font = 0; font < AlignmentFixtures.IndentFonts.Count; font++)
        {
            double unit = LayoutConstants.IndentSpaceAdvances * spaces[font];

            for (int indent = 1; indent <= AlignmentFixtures.IndentSteps; indent++)
            {
                // Columns A–D are the first strip and E is the second, so E's inner edge is the
                // body's own left and not four columns into it.
                int page = indent <= 4 ? 0 : 1;
                int column = indent <= 4 ? indent - 1 : 0;

                PageText cell = run.OnPage(page)
                    .Where(text => Math.Abs(text.SizePt - AlignmentFixtures.IndentFonts[font].SizePt) < Eps
                        && text.FontId == FontIdOf(run, font))
                    .ElementAt(indent <= 4 ? indent - 1 : 0);

                cell.XPt.ShouldBe(
                    AlignmentRun.InnerLeft(column, Width) + (indent * unit),
                    tolerance: Eps,
                    $"font {font} indent {indent}");
            }
        }
    }

    [Fact]
    public void The_offset_grows_by_exactly_one_unit_per_step()
    {
        // The half of §8.4 a single row cannot show: the indent is linear in the stated count. Read
        // as differences between adjacent steps in one row, so it holds whatever one unit turns out
        // to be — which is the shape OPEN-2 can close without this test changing.
        var run = AlignmentRun.Of(Fixture);
        IReadOnlyList<double> spaces = SpaceAdvances();

        for (int font = 0; font < AlignmentFixtures.IndentFonts.Count; font++)
        {
            IReadOnlyList<PageText> row = InFont(run, font, page: 0);
            row.Count.ShouldBe(4);

            for (int step = 1; step < row.Count; step++)
            {
                double offset = row[step].XPt - AlignmentRun.InnerLeft(step, Width);
                double previous = row[step - 1].XPt - AlignmentRun.InnerLeft(step - 1, Width);
                (offset - previous).ShouldBe(
                    LayoutConstants.IndentSpaceAdvances * spaces[font],
                    tolerance: Eps,
                    $"font {font} step {step}");
            }
        }
    }

    [Fact]
    public void The_three_rows_measure_three_different_units_so_the_grid_can_discriminate()
    {
        // OPEN-2's row lists three competing hypotheses — 2× space advance, 3× space advance, and an
        // MDW-based unit — and a grid whose rows all had the same unit could not tell a per-font rule
        // from a per-workbook one. Two faces and two sizes give three distinct advances; that they
        // are distinct is the property the discovery task needs and is asserted rather than assumed.
        IReadOnlyList<double> spaces = SpaceAdvances();

        spaces.Count.ShouldBe(3);
        spaces.Select(static space => Math.Round(space, 4)).Distinct().Count().ShouldBe(3);

        // Two of the three are the same face at two sizes, so their advances are in the ratio of the
        // sizes — which is what makes the third, a different face at the first size, the one that
        // could distinguish a font-shaped rule from a size-shaped one.
        (spaces[1] / spaces[0]).ShouldBe(18.0 / 11.0, tolerance: 1e-6);
    }

    [Fact]
    public void The_indent_is_recorded_once_per_cell_that_it_moved()
    {
        // §8.4 has its own feature id, and every cell here states a non-zero indent, so all fifteen
        // are occurrences. A cell whose indent was zero — or whose alignment does not admit one —
        // records nothing, which is what makes the count meaningful.
        var run = AlignmentRun.Of(Fixture);

        FeatureEntry indent = run.Run.Feature(Features.F_LAY_Indent, FeatureStatus.Rendered);
        indent.Count.ShouldBe(AlignmentFixtures.IndentSteps * AlignmentFixtures.IndentFonts.Count);

        run.Run.Feature(Features.F_LAY_Halign, FeatureStatus.Rendered).Count.ShouldBe(indent.Count);
        run.Run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
        run.Run.Parse.ParseReport.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_two_faces_the_three_fonts_resolve_to_are_the_documents_fonts()
    {
        // Calibri and Cambria are two families and three requests; FS-06 §1 keys a face on family and
        // style rather than size, so the document declares two faces and the 11 pt and 18 pt Calibri
        // cells share one — which is what the IR's dense fontIds mean (FS-08 §3).
        var run = AlignmentRun.Of(Fixture);

        run.Run.Result.Ir.Fonts.Select(static font => font.Family).ShouldBe(["Carlito", "Caladea"]);
        run.Texts.Select(static text => text.FontId).Distinct().Order().ShouldBe([0, 1]);
    }

    /// <summary>The shaped advance of U+0020 in each of the fixture's three (face, size) pairs.</summary>
    /// <remarks>
    /// Measured through <see cref="TextShaper"/> — the route <c>CellContentLayout</c> itself measures
    /// through — over a resolver of this test's own, so nothing here reads a number the layout wrote.
    /// </remarks>
    private static IReadOnlyList<double> SpaceAdvances()
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);

        return
        [
            .. AlignmentFixtures.IndentFonts.Select(font => text.Shaper.Measure(
                [new StyledRun(" ", new FontKey(font.Family, Bold: false, Italic: false), font.SizePt, 0xFF)],
                ReportLocation.ForCell("Indent", "A1")).AdvancePt),
        ];
    }

    /// <summary>The <c>fonts[]</c> id the <paramref name="font"/>th (face, size) pair resolved to.</summary>
    private static int FontIdOf(AlignmentRun run, int font) =>
        run.Run.Result.Ir.Fonts
            .Single(entry => string.Equals(
                entry.Family,
                string.Equals(AlignmentFixtures.IndentFonts[font].Family, "Cambria", StringComparison.Ordinal) ? "Caladea" : "Carlito",
                StringComparison.Ordinal))
            .Id;

    /// <summary>One (face, size) pair's cells on a page, in emission order.</summary>
    private static IReadOnlyList<PageText> InFont(AlignmentRun run, int font, int page) =>
        [
            .. run.OnPage(page).Where(text =>
                Math.Abs(text.SizePt - AlignmentFixtures.IndentFonts[font].SizePt) < Eps
                && text.FontId == FontIdOf(run, font)),
        ];
}
