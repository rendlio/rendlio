namespace GenFeatures.Tests;

/// <summary>
/// AT-02 — the golden file is a compiled source of this project, so <c>dotnet build</c>
/// already proved the emitted shape is valid C#. These asserts additionally exercise the
/// generated members, which is what downstream engine code will actually call.
/// </summary>
public sealed class GoldenCompilesTests
{
    [Fact]
    public void AT02_golden_exposes_three_ids()
    {
        Rendlio.Report.Features.All.Count.ShouldBe(3);
        Rendlio.Report.Features.All.ShouldContain("F-LAY-fit");
        Rendlio.Report.Features.All.ShouldContain("F-PDF-17");
        Rendlio.Report.Features.All.ShouldContain("F-STY-xf-resolution");
    }

    [Fact]
    public void AT02_golden_maps_milestones() =>
        Rendlio.Report.Features.MilestoneOf(Rendlio.Report.Features.F_PDF_17).ShouldBe("M1");

    [Fact]
    public void AT02_golden_rejects_unregistered_ids()
    {
        Rendlio.Report.Features.IsRegistered("F-LAY-no-such").ShouldBeFalse(); // registry:ignore
        Should.Throw<ArgumentException>(() => Rendlio.Report.Features.MilestoneOf("F-LAY-no-such")); // registry:ignore
    }
}
