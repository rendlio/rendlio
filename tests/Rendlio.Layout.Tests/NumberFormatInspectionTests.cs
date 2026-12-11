using System.Collections.Immutable;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-09 §5's fourth diagnose pass: FS-02's compile-time diagnostics over the style table's codes,
/// once per code, with no cell formatted (RE-1458).
/// </summary>
/// <remarks>
/// <para>
/// The <c>[DBNum1]</c> modifier is the vehicle throughout — FS-02's
/// <c>DiagnosticKind.CjkEraModifier</c>, which <c>CellDisplayFormatter</c> maps to
/// <c>F-NUM-cjk-era</c> <c>unsupported</c> — because it is decided while the code is
/// <em>compiled</em>. That is what makes it reachable from a run with no cell, and what the eight
/// fixtures of RE-1458 were losing.
/// </para>
/// <para>
/// The accumulator is built over FS-02's message table rather than <c>LayoutReport.Builder</c>'s,
/// since the codes this pass raises are FS-02's; the report is sealed by the same helper, which is
/// in diagnose mode as every seal in this project is.
/// </para>
/// </remarks>
public sealed class NumberFormatInspectionTests
{
    /// <summary>FS-02 §4's CJK era modifier, whose diagnostic is a property of the code alone.</summary>
    private const string CjkEraCode = "[DBNum1]0";

    /// <summary>The first id OOXML leaves to a workbook's own <c>numFmts</c> (FS-01 §6.3).</summary>
    private const int FirstCustomId = 164;

    private static readonly ReportLocation Part = ReportLocation.ForObject(null, "xl/workbook.xml");

    [Fact]
    public void A_code_a_cell_format_names_is_compiled_and_its_diagnostic_published()
    {
        CompatibilityReport built = Classify(
            codes: new Dictionary<int, string> { [FirstCustomId] = CjkEraCode },
            ids: [FirstCustomId]);

        FeatureEntry entry = built.Feature(Features.F_NUM_CjkEra, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([Part]);
    }

    /// <summary>
    /// FS-02 §5's cadence, which this pass inherits rather than restates: two <c>xf</c>s naming one
    /// id are one code, and a diagnose counts codes exactly as a conversion does.
    /// </summary>
    [Fact]
    public void One_code_reached_through_two_cell_formats_is_published_once()
    {
        CompatibilityReport built = Classify(
            codes: new Dictionary<int, string> { [FirstCustomId] = CjkEraCode },
            ids: [FirstCustomId, FirstCustomId, FirstCustomId]);

        built.Feature(Features.F_NUM_CjkEra, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    /// <summary>
    /// The narrowing FS-09 §5 states, and the one that keeps this pass from creating the
    /// disagreement it closes: a code no <c>xf</c> names is a code no conversion could compile, so a
    /// diagnose that refused a workbook for one would answer exit 2 where a conversion answers 0.
    /// </summary>
    [Fact]
    public void A_code_no_cell_format_names_is_not_compiled()
    {
        CompatibilityReport built = Classify(
            codes: new Dictionary<int, string> { [FirstCustomId] = CjkEraCode },
            ids: [0]);

        built.Feature(Features.F_NUM_CjkEra, FeatureStatus.Unsupported).ShouldBeNull();
        built.Warnings.ShouldBeEmpty();
    }

    /// <summary>The control arm: an ordinary table says nothing.</summary>
    [Fact]
    public void A_table_of_ordinary_codes_publishes_nothing()
    {
        CompatibilityReport built = Classify(codes: new Dictionary<int, string>(), ids: [0]);

        built.Features.ShouldBeEmpty();
        built.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Arguments_are_guarded()
    {
        StyleTable styles = Table(new Dictionary<int, string>(), [0]);
        var report = new ReportBuilder(NumberFormatMessages.Messages);

        Should.Throw<ArgumentNullException>(() =>
            NumberFormatInspection.Classify(null!, CultureSpec.EnUs, DateSystem.Date1900, report, Part));
        Should.Throw<ArgumentNullException>(() =>
            NumberFormatInspection.Classify(styles, null!, DateSystem.Date1900, report, Part));
        Should.Throw<ArgumentNullException>(() =>
            NumberFormatInspection.Classify(styles, CultureSpec.EnUs, DateSystem.Date1900, null!, Part));
        Should.Throw<ArgumentNullException>(() =>
            NumberFormatInspection.Classify(styles, CultureSpec.EnUs, DateSystem.Date1900, report, null!));
    }

    private static CompatibilityReport Classify(IReadOnlyDictionary<int, string> codes, IReadOnlyList<int> ids)
    {
        var report = new ReportBuilder(NumberFormatMessages.Messages);
        NumberFormatInspection.Classify(Table(codes, ids), CultureSpec.EnUs, DateSystem.Date1900, report, Part);
        return LayoutReport.Seal(report);
    }

    /// <summary>A style table whose <c>cellXfs</c> name <paramref name="ids"/> and nothing else.</summary>
    private static StyleTable Table(IReadOnlyDictionary<int, string> codes, IReadOnlyList<int> ids) => new(
        cellFormats: [.. ids.Select(id => CellFormat.Default with { NumberFormatId = id })],
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: codes.ToImmutableDictionary(),
        fonts: [FontRecord.Default],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);
}
