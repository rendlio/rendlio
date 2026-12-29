using System.Runtime.InteropServices;

namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// FS-13 §2.2 rule 4: a workbook that reads the clock is printed with its stored values, and Excel does not
/// strike them through for it.
/// </summary>
public sealed class HeldCalculationTests
{
    private readonly Dictionary<string, object> _excel = new(StringComparer.Ordinal)
    {
        [HeldCalculation.Calculation] = PinnedExportSettings.CalculationAutomatic,
        [HeldCalculation.StaleValues] = true,
    };

    private readonly HashSet<string> _refused = new(StringComparer.Ordinal);

    [Fact]
    public void While_it_is_held_excel_neither_calculates_nor_strikes_through_and_then_all_is_as_before()
    {
        var held = new HeldCalculation(Get, Set);

        held.Hold().ShouldBeNull();

        _excel[HeldCalculation.Calculation].ShouldBe(PinnedExportSettings.CalculationManual);
        _excel[HeldCalculation.StaleValues].ShouldBe(false);

        held.Release();

        _excel[HeldCalculation.Calculation].ShouldBe(PinnedExportSettings.CalculationAutomatic);
        _excel[HeldCalculation.StaleValues].ShouldBe(true);
    }

    [Fact]
    public void Somebody_who_switched_the_lines_off_finds_them_switched_off_again()
    {
        _excel[HeldCalculation.StaleValues] = false;
        var held = new HeldCalculation(Get, Set);

        held.Hold();
        held.Release();

        _excel[HeldCalculation.StaleValues].ShouldBe(false);
    }

    [Fact]
    public void An_excel_without_the_setting_still_exports_and_the_run_says_what_may_be_on_the_page()
    {
        _refused.Add(HeldCalculation.StaleValues);
        var held = new HeldCalculation(Get, Set);

        held.Hold().ShouldNotBeNull().ShouldContain("struck through");
        _excel[HeldCalculation.Calculation].ShouldBe(PinnedExportSettings.CalculationManual);

        held.Release();
        _excel[HeldCalculation.Calculation].ShouldBe(PinnedExportSettings.CalculationAutomatic);
    }

    [Fact]
    public void An_excel_that_is_gone_does_not_hide_what_happened_to_the_file()
    {
        var held = new HeldCalculation(Get, Set);
        held.Hold();
        _refused.UnionWith(_excel.Keys);

        Should.NotThrow(held.Release);
    }

    private object? Get(string property) => _refused.Contains(property) ? throw Unknown() : _excel[property];

    private void Set(string property, object value) =>
        _excel[property] = _refused.Contains(property) ? throw Unknown() : value;

    // DISP_E_UNKNOWNNAME, which is what IDispatch answers for a member the application does not have.
    private static Exception Unknown() => Marshal.GetExceptionForHR(unchecked((int)0x80020006))!;
}
