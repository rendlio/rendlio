using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// What a whole conversion says of each family of chart, over workbooks Excel itself saved: a doughnut, a radar and a stock
/// chart are drawn and nothing is missed, and every family that is not drawn is named on its own id.
/// </summary>
/// <remarks>
/// <b>A conversion, because the two halves of the rule are two parts of the engine.</b> A chart nothing draws is reported
/// by FS-05 §12, and a plot that is left out of a chart that is drawn by the renderer; only a conversion runs both. And a
/// convert report leaves out what is <c>rendered</c> (FS-09 §6), so a family that is drawn is one the report does not name.
/// </remarks>
public sealed class ChartFamilyIdTests
{
    /// <summary>Every family id: the three that are drawn, and the five of FS-05 §3.10.</summary>
    private static readonly string[] FamilyIds =
    [
        Features.F_CHT_Doughnut,
        Features.F_CHT_Radar,
        Features.F_CHT_Stock,
        Features.F_CHT_Ofpie,
        Features.F_CHT_Bubble,
        Features.F_CHT_Surface,
        Features.F_CHT_3d,
        Features.F_CHT_Chartex,
        Features.F_CHT_Other,
    ];

    /// <summary>Each workbook whose charts are of a family that is not drawn, that family's id, and how many there are.</summary>
    public static TheoryData<string, string, int> Undrawn => new()
    {
        { "CHT/doughnut-ofpie", Features.F_CHT_Ofpie, 3 },
        { "CHT/bubble", Features.F_CHT_Bubble, 5 },
        { "CHT/surface", Features.F_CHT_Surface, 3 },
        { "CHT/chartex", Features.F_CHT_Chartex, 2 },
    };

    /// <summary>A family that is not drawn is one entry with the number of its charts, beside no other family's.</summary>
    [Theory]
    [MemberData(nameof(Undrawn))]
    public void A_family_that_is_not_drawn_is_named_once_and_on_its_own_id(string fixture, string id, int charts)
    {
        ChartConversion run = ChartConversionRun.Cached(fixture);

        FeatureEntry entry = run.Feature(id);
        entry.Status.ShouldBe(FeatureStatus.Unsupported, fixture);
        entry.Count.ShouldBe(charts, fixture);
        Families(run).ShouldBe([id], fixture);
        run.All(ChartWarnings.ChartNotRendered).Count.ShouldBe(charts, fixture);
        run.Report.Result.ExitCode.ShouldBe(2, fixture);
    }

    /// <summary>
    /// Of the seven 3-D charts six are not drawn; the pie is drawn flat, which the same entry says, and both are on one id.
    /// </summary>
    [Fact]
    public void The_3_D_charts_are_named_on_one_id()
    {
        ChartConversion run = ChartConversionRun.Cached("CHT/view3d");

        Families(run).Distinct().ShouldBe([Features.F_CHT_3d]);
        run.Report.Features.Where(static entry => entry.Id == Features.F_CHT_3d).Sum(static entry => entry.Count).ShouldBe(7);
        run.All(ChartWarnings.ChartNotRendered).Count.ShouldBe(6);
    }

    /// <summary>A workbook of radars or of stock charts is drawn, its volume's second pair of axes included.</summary>
    [Theory]
    [InlineData("CHT/radar")]
    [InlineData("CHT/stock")]
    public void A_workbook_of_radars_or_stock_charts_misses_nothing(string fixture)
    {
        ChartConversion run = ChartConversionRun.Cached(fixture);

        Families(run).ShouldBeEmpty(fixture);
        run.Report.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported, fixture);
        run.Report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal), fixture);
        run.Report.Result.ExitCode.ShouldBeLessThanOrEqualTo(1, fixture);
    }

    private static string[] Families(ChartConversion run) =>
        [.. run.Report.Features.Select(static entry => entry.Id).Where(static id => FamilyIds.Contains(id, StringComparer.Ordinal))];
}
