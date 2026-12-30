using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Every data bar of the five committed data-bar workbooks against the rectangle Excel printed for the
/// same bytes (build 16.0.20625, read out of the exported PDF).
/// </summary>
/// <remarks>
/// A bar is stated as <c>cell:from-to:colour</c>, its ends as parts of the cell's room — the cell less
/// 1.44 pt on either side — and its colour at the end it grows from. A cell with a number that is not
/// listed shows no bar.
/// </remarks>
public sealed class DataBarExportTests
{
    /// <summary>Half of Excel's own resolution, 0.12 pt, and the third decimal of the ends below.</summary>
    private const double TolerancePt = 0.12 + 0.06;

    [Theory]
    [InlineData(
        CfFixtureNames.DataBarClassic,
        24,
        "A2:0-0.1:0000FF B2:0-0.1:0000FF A3:0-0.3:0000FF B3:0-0.3:0000FF A4:0-0.5:0000FF B4:0-0.5:0000FF A5:0-0.7:0000FF "
        + "B5:0-0.7:0000FF A6:0-0.9:0000FF B6:0-0.9:0000FF C9:0-0.1:0000FF C10:0-0.9:0000FF D13:0-0.1:0000FF D14:0-0.9:0000FF")]
    [InlineData(
        CfFixtureNames.DataBarX14,
        24,
        "A2:0-0.496:FF00FF B2:0-0.05:0000FF C2:0-1:FFFFFF A3:0.246-0.496:FF00FF B3:0-0.25:0000FF C3:0.25-1:FFFFFF "
        + "B4:0-0.45:0000FF C4:0.5-1:FFFFFF A5:0.504-0.754:0000FF B5:0-0.651:0000FF C5:0.75-1:FFFFFF A6:0.504-1:0000FF "
        + "B6:0-0.85:0000FF D2:0-0.496:FF00FF E2:0-0.497:FF00FF D3:0.246-0.496:FF00FF E3:0.122-0.497:FF00FF "
        + "F3:0.75-1:0000FF E4:0.247-0.497:FF00FF F4:0.5-1:0000FF D5:0.504-0.553:0000FF E5:0.372-0.497:FF00FF "
        + "F5:0.25-1:0000FF D6:0.504-0.603:0000FF E6:0.447-0.497:FF00FF F6:0-1:0000FF G2:0.168-1:FF00FF "
        + "G3:0.168-0.584:FF00FF H3:0-0.25:FF00FF I3:0-0.25:FF00FF H4:0-0.5:0000FF I4:0-0.5:0000FF G5:0.077-0.161:0000FF "
        + "H5:0-0.75:0000FF I5:0-0.75:0000FF G6:0-0.161:0000FF H6:0-1:0000FF I6:0-1:0000FF K2:0.504-0.629:0000FF "
        + "L2:0.504-0.554:0000FF J3:0-0.25:FF00FF K3:0.504-0.754:0000FF L3:0.504-0.654:0000FF J4:0-0.5:0000FF "
        + "K4:0.504-0.879:0000FF L4:0.504-0.754:0000FF J5:0-0.75:0000FF K5:0.504-1:0000FF L5:0.504-0.854:0000FF "
        + "J6:0-1:0000FF L6:0.504-0.954:0000FF M3:0-0.278:FF00FF N3:0-0.25:FFFFFF M4:0-0.555:FF00FF N4:0-0.5:0000FF "
        + "M5:0-0.833:FF00FF N5:0-0.75:0000FF M6:0-1:FF00FF N6:0-1:0000FF")]
    [InlineData(
        CfFixtureNames.DataBarAutomaticAxis,
        18,
        "A2:0-0.99:FF00FF B2:0-0.495:FF00FF C2:0-0.495:FF00FF A3:0.495-0.99:FF00FF B3:0.245-0.495:FF00FF "
        + "C3:0.245-0.495:FF00FF A5:1-1:0000FF A6:1-1:0000FF B5:0.505-0.756:0000FF B6:0.505-1:0000FF C5:0.505-0.508:0000FF "
        + "C6:0.505-0.51:0000FF")]
    [InlineData(
        CfFixtureNames.NegativeBorderColorAbsent,
        18,
        "A2:0-0.495:FF00FF B2:0-0.495:FF00FF A3:0.245-0.495:FF00FF B3:0.245-0.495:FF00FF A5:0.505-0.756:0000FF "
        + "B5:0.505-0.756:0000FF A6:0.505-1:0000FF B6:0.505-1:0000FF")]
    [InlineData(
        CfFixtureNames.X14CfvoTwin,
        18,
        "A2:0-0.2:0000FF B2:0-0.495:FF00FF C2:0-1:FF00FF A3:0-0.4:0000FF B3:0.245-0.495:FF00FF C3:0.2-1:FF00FF "
        + "A4:0-0.6:0000FF C4:0.4-1:FF00FF A5:0-0.8:0000FF B5:0.505-0.756:0000FF C5:0.6-1:FF00FF A6:0-1:0000FF "
        + "B6:0.505-1:0000FF C6:0.8-1:FF00FF")]
    public void Every_bar_lands_where_Excel_printed_it(string fixture, double columnChars, string printed)
    {
        // Excel prints a column 5.64 pt wide for every character of its width in this font.
        double width = columnChars * 5.6405;
        double room = width - (2 * CfDataBar.InsetPt);
        CfRunResult run = CfRun.Of(fixture, sheetName: fixture == CfFixtureNames.X14CfvoTwin ? "Probe" : null);
        var bars = printed.Split(' ').Select(static bar => bar.Split(':')).ToDictionary(static bar => bar[0]);

        foreach (Cell cell in run.Sheet.Rows.SelectMany(static row => row.Cells))
        {
            string reference = cell.Ref.ToA1();
            CfDataBarGeometry? bar = run.At(reference).DataBar is CfDataBarPlan plan ? CfDataBar.Build(plan, width, 15) : null;
            if (!bars.Remove(reference, out string[]? expected))
            {
                (bar?.Bands.Count ?? 0).ShouldBe(0, reference);
                continue;
            }

            bar.ShouldNotBeNull(reference);
            double[] ends = [.. expected[1].Split('-').Select(static end => double.Parse(end, CultureInfo.InvariantCulture))];
            bar.Start.ShouldBe(CfDataBar.InsetPt + (ends[0] * room), TolerancePt, reference);
            bar.End.ShouldBe(CfDataBar.InsetPt + (ends[1] * room), TolerancePt, reference);
            if (bar.Bands.Count > 0)
            {
                bar.Bands[0].Fill.ShouldBe(Rgba.FromRgb(Convert.ToUInt32(expected[2], 16)), reference);
            }
        }

        bars.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("A3", null, "008080")]
    [InlineData("D3", null, "FFFFFF")]
    [InlineData("G3", null, "008080")]
    [InlineData("H3", "00B050", null)]
    [InlineData("I3", "FFC000", null)]
    [InlineData("J3", "FFFFFF", null)]
    [InlineData("J4", "00B050", null)]
    [InlineData("K3", null, "FFFFFF")]
    [InlineData("N3", "FF00FF", null)]
    [InlineData("N4", "FF00FF", null)]
    public void The_outline_and_the_axis_have_the_colours_Excel_printed(string reference, string? outline, string? axis)
    {
        // N states a negative fill and no border colour: Excel takes the first colour there is for the
        // border and paints the negative bar white.
        CfDataBarGeometry bar = CfDataBar.Build(
            CfRun.Of(CfFixtureNames.DataBarX14).At(reference).DataBar.ShouldNotBeNull(), 135, 15);

        bar.Outline.ShouldBe(Color(outline));
        (bar.Axis?.Color).ShouldBe(Color(axis));

        static Rgba? Color(string? rgb) => rgb is null ? null : Rgba.FromRgb(Convert.ToUInt32(rgb, 16));
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarClassic, 4, 0)]
    [InlineData(CfFixtureNames.DataBarX14, 4, 10)]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, 0, 3)]
    public void A_rule_with_a_gradient_is_reported_and_one_without_is_rendered(string fixture, int gradients, int solids)
    {
        CompatibilityReport report = CfRun.Of(fixture).Report;

        report.Warnings.Count(static warning => warning.Code == CfWarnings.GradientBarBanded).ShouldBe(gradients);
        Count(FeatureStatus.Approximated).ShouldBe(gradients);
        Count(FeatureStatus.Rendered).ShouldBe(solids);

        int Count(FeatureStatus status) =>
            report.Features.SingleOrDefault(entry => entry.Id == Features.F_CF_DataBar && entry.Status == status)?.Count ?? 0;
    }
}
