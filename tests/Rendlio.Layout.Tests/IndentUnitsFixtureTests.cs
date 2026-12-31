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
/// <b>The constant under test is measured, and this fixture is where the rig read it.</b> §8.4 now
/// states "1 indent unit = 3 × the advance of U+0020 in the workbook's Normal font at the Normal
/// font's size", and OPEN-2's run of 2026-11-28 settled both halves of that sentence against these
/// committed bytes (the unpublished oracle-probe record FS-03-open-2-3-4-5 §2). So what is
/// asserted here is that the implementation applies <em>that</em> rule — the multiplier from
/// <see cref="LayoutConstants.IndentSpaceAdvances"/>, the space advance from the <b>Normal</b> font.
/// </para>
/// <para>
/// <b>The grid discriminates by coming out the SAME, which is the opposite of what it used to do.</b>
/// Its three rows hold three distinct space advances — two faces at two sizes — so under the old
/// per-cell-font reading they predicted three different unit widths, and that was the property the
/// fixture existed for. The rig measured one unit across all three, and across nine wider cells
/// besides; so the assertion that carries the finding is now that the three rows agree, and the three
/// advances being distinct is what stops that agreement being trivially true.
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
        double unit = LayoutConstants.IndentSpaceAdvances * InPixels(NormalSpaceAdvance());

        for (int font = 0; font < AlignmentFixtures.IndentFonts.Count; font++)
        {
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
                    AlignmentRun.InnerLeft(column, Width) - OnPaper.TextInsetPt + Margins[font] + (indent * unit),
                    tolerance: Eps,
                    $"font {font} indent {indent}");
            }
        }
    }

    /// <summary>What a text leaves free on the left in each of the fixture's three fonts (§8.1).</summary>
    private static readonly double[] Margins = [OnPaper.TextInsetPt, 2.76, 2.04];

    /// <summary>The advance as Excel counts it: whole pixels of the printer (§8.4).</summary>
    private static double InPixels(double advancePt) =>
        Math.Round(advancePt / PrintedGrid.PrinterPixelPt) * PrintedGrid.PrinterPixelPt;

    [Fact]
    public void The_offset_grows_by_exactly_one_unit_per_step()
    {
        // The half of §8.4 a single row cannot show: the indent is linear in the stated count. Read
        // as differences between adjacent steps in one row, so it holds whatever one unit turns out
        // to be — which is the shape OPEN-2 can close without this test changing.
        var run = AlignmentRun.Of(Fixture);
        double unit = LayoutConstants.IndentSpaceAdvances * InPixels(NormalSpaceAdvance());

        for (int font = 0; font < AlignmentFixtures.IndentFonts.Count; font++)
        {
            IReadOnlyList<PageText> row = InFont(run, font, page: 0);
            row.Count.ShouldBe(4);

            for (int step = 1; step < row.Count; step++)
            {
                double offset = row[step].XPt - AlignmentRun.InnerLeft(step, Width);
                double previous = row[step - 1].XPt - AlignmentRun.InnerLeft(step - 1, Width);
                (offset - previous).ShouldBe(unit, tolerance: Eps, $"font {font} step {step}");
            }
        }
    }

    [Fact]
    public void The_three_rows_measure_ONE_unit_although_their_three_advances_differ()
    {
        // What OPEN-2's rig run found, asserted here as the shape of the implementation: the unit is
        // a property of the WORKBOOK (its Normal font), not of the cell, so a grid built to produce
        // three different units produces one. Both halves are needed. That the three cell advances
        // are distinct is what stops the agreement being trivial — a grid whose rows shared an
        // advance could not tell a per-cell rule from a per-workbook one — and that the rendered
        // offsets nonetheless agree is the reading.
        IReadOnlyList<double> spaces = SpaceAdvances();

        spaces.Count.ShouldBe(3);
        spaces.Select(static space => Math.Round(space, 4)).Distinct().Count().ShouldBe(3);

        // Two of the three are the same face at two sizes, so their advances are in the ratio of the
        // sizes; the third is a different face at the first size. Under the old per-cell reading
        // those three advances were three different units.
        (spaces[1] / spaces[0]).ShouldBe(18.0 / 11.0, tolerance: 1e-6);

        var run = AlignmentRun.Of(Fixture);
        double unit = LayoutConstants.IndentSpaceAdvances * InPixels(NormalSpaceAdvance());

        double[] measured =
        [
            .. Enumerable.Range(0, AlignmentFixtures.IndentFonts.Count)
                .Select(font => InFont(run, font, page: 0)[0].XPt - AlignmentRun.InnerLeft(0, Width) + OnPaper.TextInsetPt - Margins[font]),
        ];

        measured.ShouldAllBe(offset => Math.Abs(offset - unit) < Eps);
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

    /// <summary>
    /// The shaped advance of U+0020 in the workbook's <c>Normal</c> font — the one §8.4's unit is
    /// measured on since OPEN-2 reported.
    /// </summary>
    /// <remarks>
    /// This fixture states <c>Normal</c> = Calibri 11, which is also its first (face, size) pair, so
    /// the Normal advance is <see cref="SpaceAdvances"/>'s first entry. Taken by index rather than
    /// re-measured, so that the two can never disagree about which face this is.
    /// </remarks>
    private static double NormalSpaceAdvance() => SpaceAdvances()[0];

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
