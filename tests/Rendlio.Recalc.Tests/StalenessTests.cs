using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// The parts of FS-11 §2.3 that do not need a container: the shape of the answer, and the
/// argument checks at the public boundary. The rule itself — which chains are inconsistent, and
/// the single W6002 — is asserted end to end over committed bytes in
/// <c>spec/fixtures/REC/stale-fullcalc</c> and <c>spec/fixtures/REC/stale-calcchain</c>, because
/// §2.3 reads a part and a hand-built model cannot supply one.
/// </summary>
public sealed class StalenessTests
{
    [Theory]

    // Either condition on its own is enough (§2.3: "when either condition holds"), and both
    // together still describe one workbook.
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void Stale_is_either_condition(bool fullCalc, bool inconsistent, bool expected)
    {
        new StalenessCheck(fullCalc, inconsistent, CalcChainChecked: true).Stale.ShouldBe(expected);
    }

    [Fact]
    public void A_skipped_check_is_not_a_clean_one()
    {
        // §2.3: "if calcChain.xml is absent the check is skipped (absence alone is not an
        // inconsistency)". The two are different answers, which is why the result carries the
        // flag rather than only a boolean verdict — the single W6002 cannot say which happened.
        var absent = new StalenessCheck(false, false, CalcChainChecked: false);
        var clean = new StalenessCheck(false, false, CalcChainChecked: true);

        absent.Stale.ShouldBeFalse();
        clean.Stale.ShouldBeFalse();
        absent.ShouldNotBe(clean);
    }

    [Fact]
    public void The_arguments_are_validated_at_the_boundary()
    {
        WorkbookModel workbook = new(DateSystem.Date1900, [], [], null, WorkbookDetections.None);
        var report = new ReportBuilder(RecalcWarnings.Messages);

        Should.Throw<ArgumentNullException>(() => Staleness.Detect(null!, null!, null!, report, workbook));
        Should.Throw<ArgumentNullException>(() => Staleness.Detect(null!, null!, null!, null!, workbook));
    }
}
