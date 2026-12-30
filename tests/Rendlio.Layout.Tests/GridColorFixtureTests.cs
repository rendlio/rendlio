using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/grid-color</c> — FS-03 <b>OPEN-5</b>'s discovery vehicle: the workbook whose
/// Excel print is sampled for the printed gridline's RGB and stroke width.
/// </summary>
/// <remarks>
/// <para>
/// <b>A probe fixture, so its expectation is not a golden.</b> The row's ground truth is a
/// measurement of Excel's own PDF, which no run of this engine can produce; an
/// <c>expected.ir.json</c> here would pin the provisional constant to itself and would agree with
/// any change to it. What is pinned instead is (i) that the workbook is still the one the rig needs
/// — one sheet, gridlines on, nothing that could paint over or suppress a gridline — and (ii) that
/// the strokes it produces are <see cref="LayoutConstants.GridlineRgba"/> and
/// <see cref="LayoutConstants.GridlineWidthPt"/> and no other value, so the day the rig reports, the
/// only edit is the constant.
/// </para>
/// <para>
/// It is also this fixture's REG005 reference: <c>gen-features validate</c> asks a gate-required
/// entry's fixture for a golden <em>or</em> a test that names it, and the id is spelled in
/// <see cref="GridlineFixtures.GridColor"/> and in <see cref="Fixture"/> below.
/// </para>
/// </remarks>
public sealed class GridColorFixtureTests
{
    private const string Fixture = "LAY/grid-color";

    /// <summary>The workbook is the shape OPEN-5's rig asks for.</summary>
    /// <remarks>
    /// Everything the sampling needs is a negative: nothing that paints over a gridline and nothing
    /// that suppresses one, so every edge of the block comes out as one stroke and the PDF's
    /// stroke-colour and line-width objects have exactly one value each to read.
    /// </remarks>
    [Fact]
    public void Is_one_sheet_of_plain_cells_with_gridlines_on()
    {
        GridlineFixtures.GridColor.ShouldBe(Fixture);

        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(Fixture);
        Sheet sheet = parse.Workbook.Sheets.ShouldHaveSingleItem();

        sheet.Name.ShouldBe(GridlineFixtures.GridColorSheet);
        sheet.Print!.PrintOptions!.Gridlines.ShouldBe(true);
        sheet.Print!.PrintOptions!.Headings.ShouldBeNull();
        sheet.Merges.ShouldBeEmpty();
        sheet.Columns.ShouldBeEmpty();

        // No cell states a fill or a border: every cell of the block carries the plain xf.
        sheet.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.XfIndex)
            .ShouldAllBe(index => index == GridlineFixtures.PlainXf);
        sheet.Rows.Select(static row => row.Index1).ShouldBe([1, 2, 3]);
        sheet.Rows.ShouldAllBe(row => row.Cells.Count == GridlineFixtures.GridColorLastColumn);
    }

    /// <summary>Every stroke the fixture produces is the provisional pair, and nothing else is.</summary>
    /// <remarks>
    /// A 3 × 3 block has 4 × 3 horizontal edges and 3 × 4 vertical ones, so 24 <c>line</c> ops, and then the four
    /// of the outline —
    /// stated as a number because a fixture that silently stopped drawing would otherwise satisfy
    /// "every stroke is the constant" vacuously.
    /// </remarks>
    [Fact]
    public void Draws_every_gridline_at_the_provisional_colour_and_width()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        IrPage page = run.Result.Ir.Pages.ShouldHaveSingleItem();

        List<IrLineOp> lines = [.. page.Ops.OfType<IrLineOp>()];
        lines.Count.ShouldBe(24 + 4);
        lines.ShouldAllBe(line => line.Rgba == LayoutConstants.GridlineRgba.Value);
        lines.Take(24).ShouldAllBe(line => line.WidthPt == LayoutConstants.GridlineWidthPt);
        lines.ShouldAllBe(line => line.Dash == null);

        FeatureEntry gridlines = run.Feature(Features.F_LAY_Gridlines, FeatureStatus.Rendered);
        gridlines.Count.ShouldBe(1);
        gridlines.Locations.ShouldBe([ReportLocation.ForSheet(GridlineFixtures.GridColorSheet)]);
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }

    /// <summary>The README records the discovery task and the fallback that ships until it reports.</summary>
    /// <remarks>
    /// A probe fixture's README <em>is</em> its expectation, so the sentences that say what is to be
    /// measured and what ships meanwhile are load-bearing in a way a prose file usually is not. The
    /// numbers are read off <see cref="LayoutConstants"/> rather than typed here, so a constant that
    /// moved without the README following fails this rather than passing quietly.
    /// </remarks>
    [Fact]
    public void README_states_the_OPEN_5_task_and_the_shipped_fallback()
    {
        string readme = File.ReadAllText(RepoPaths.FixtureFile(Fixture, "README.md"));

        readme.ShouldContain("OPEN-5");
        readme.ShouldContain("print to PDF");
        readme.ShouldContain("LayoutConstants.GridlineRgba");
        readme.ShouldContain("0, 0, 0");
        readme.ShouldContain(
            LayoutConstants.GridlineWidthPt.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
            + " pt");
        readme.ShouldContain("no golden");
    }
}
