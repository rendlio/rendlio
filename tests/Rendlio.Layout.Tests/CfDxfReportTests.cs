using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What FS-04 §6 owes the compat report about a rule's differential format, on the shapes
/// <c>spec/fixtures/CF/dxf-merge</c> does not hold: a dxf that states nothing, a dxf on a rule kind
/// whose formatting never reads one, and the cadence of the two warnings.
/// </summary>
public sealed class CfDxfReportTests
{
    [Fact]
    public void The_ignored_names_are_the_content_FS_04_6_lists_and_are_read_by_presence()
    {
        // §6's own sentence, member for member. Presence and never value: `IgnoredBy` is the other
        // half of CfDxfFacets.Of over the same record, and a member the dxf did not state is not
        // content it ignored — which is why a dxf with a font child that claims nothing yields
        // nothing here.
        CfDxfReport.IgnoredBy(DxfRecord.None).ShouldBeEmpty();
        CfDxfReport.IgnoredBy(DxfRecord.None with { Font = DxfFont.None }).ShouldBeEmpty();
        CfDxfReport.IgnoredBy(DxfRecord.None with { Border = DxfBorder.None }).ShouldBeEmpty();

        CfDxfReport.IgnoredBy(Everything()).ShouldBe(
        [
            CfDxfReport.FontName,
            CfDxfReport.FontSize,
            CfDxfReport.FontFamily,
            CfDxfReport.FontScheme,
            CfDxfReport.FontVertAlign,
            CfDxfReport.FontCharset,
            CfDxfReport.Alignment,
            CfDxfReport.Protection,
            CfDxfReport.BorderDiagonal,
        ]);
    }

    [Fact]
    public void The_five_facets_a_dxf_font_can_claim_are_never_reported_as_ignored()
    {
        // The complement of the assertion above, and the one that would catch a name landing on
        // the wrong side of §6's line: a font claiming all five of its facets and nothing else
        // ignores nothing.
        DxfRecord dxf = DxfRecord.None with
        {
            Font = new DxfFont(
                Name: null,
                SizePt: null,
                Bold: true,
                Italic: true,
                Underline: UnderlineKind.Single,
                Strike: true,
                VertAlign: null,
                Color: Rgba.Black,
                Family: null,
                Charset: null,
                Scheme: null),
        };

        CfDxfReport.IgnoredBy(dxf).ShouldBeEmpty();
        CfDxfFacets.Of(dxf).Count().ShouldBe(5);
    }

    [Theory]
    [InlineData(true, null, null)]
    [InlineData(false, true, null)]
    [InlineData(false, null, true)]
    [InlineData(true, true, true)]
    public void A_diagonal_is_ignored_once_however_many_of_its_three_members_the_dxf_states(
        bool edge,
        bool? up,
        bool? down)
    {
        // §6 ignores "diagonal borders" as one thing, and FS-01 §6.6 makes the element and the two
        // flags one thing too — the flags state which diagonal WOULD be drawn and draw nothing on
        // their own. Three W2510s for one ignored diagonal would be three sentences about one fact.
        DxfRecord dxf = DxfRecord.None with
        {
            Border = DxfBorder.None with
            {
                Diagonal = edge ? new BorderEdge(BorderStyle.Thin, Color: null) : null,
                DiagonalUp = up,
                DiagonalDown = down,
            },
        };

        CfDxfReport.IgnoredBy(dxf).ShouldBe([CfDxfReport.BorderDiagonal]);
    }

    [Fact]
    public void A_rule_with_no_dxf_and_a_dxf_that_states_nothing_are_both_silent()
    {
        // §3 step 6's rule (its @dxfId addressed no record, already W2504) and the rule that claims
        // no dxf at all define no facet and ignore nothing. `<dxf/>` and a `<dxf><font/></dxf>`
        // override nothing either — counting them would put a number in the report that no
        // formatting stands behind.
        Report(Rule(CfRuleType.NotContainsBlanks), dxf: null).Features.ShouldBeEmpty();
        Report(Rule(CfRuleType.NotContainsBlanks), DxfRecord.None).Features.ShouldBeEmpty();

        CompatibilityReport empty = Report(
            Rule(CfRuleType.NotContainsBlanks),
            DxfRecord.None with { Font = DxfFont.None });

        empty.Features.ShouldBeEmpty();
        empty.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(CfRuleType.ColorScale)]
    [InlineData(CfRuleType.DataBar)]
    [InlineData(CfRuleType.IconSet)]
    public void A_visual_rule_carrying_a_dxf_is_silent_because_section_7_never_reads_one(CfRuleType type)
    {
        // §7's pipeline claims dxf facets in its `default` arm alone: a colorScale, a dataBar and
        // an iconSet each render from their own element. Grading such a rule `rendered` would vouch
        // for a composition that never happened, and warning about its ignored content would report
        // an approximation §6 never made.
        CompatibilityReport report = Report(Rule(type), Everything());

        report.Features.ShouldBeEmpty();
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_dxf_whose_content_is_all_inside_the_eleven_is_graded_rendered_with_no_warning()
    {
        CompatibilityReport report = Report(
            Rule(CfRuleType.NotContainsBlanks),
            DxfRecord.None with { Font = DxfFont.None with { Bold = true } });

        report.Warnings.ShouldBeEmpty();

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_CF_Dxf);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBeNull();
    }

    [Fact]
    public void A_dxf_that_only_ignores_content_is_still_one_approximated_occurrence()
    {
        // The dxf claims no facet at all — every member it states is outside §6's eleven — so there
        // is no composition to grade and there is still a deviation to report: the file said
        // something about these cells that the render does not carry.
        CompatibilityReport report = Report(Rule(CfRuleType.NotContainsBlanks), Everything());

        CfDxfFacets.Of(Everything()).ShouldBeEmpty();
        Count(report, CfWarnings.DxfFacetNotApplicable).ShouldBe(9);

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(CfDxfReport.DeviationDetail);
    }

    [Fact]
    public void Two_rules_sharing_one_dxf_each_report_at_their_own_range()
    {
        // Per rule, not per dxf. Each of them formats its own cells incompletely, and one entry
        // between them would name one range and say nothing about the other — which is the same
        // reason §3 step 6 fires W2504 once per rule rather than once per dxfs slot.
        var report = new ReportBuilder(CfRun.Messages);
        DxfRecord shared = DxfRecord.None with { Fill = Gradient() };

        CfDxfReport.Report(report, "S", Rule(CfRuleType.NotContainsBlanks, "A1:A9"), shared);
        CfDxfReport.Report(report, "S", Rule(CfRuleType.NotContainsBlanks, "C1:C9"), shared);

        CompatibilityReport built = CfRun.Seal(report);

        built.Warnings
            .Where(warning => string.Equals(
                warning.Code, CfWarnings.DxfGradientFillApproximated, StringComparison.Ordinal))
            .Select(static warning => warning.Location?.Ref)
            .ShouldBe(["A1:A9", "C1:C9"], ignoreOrder: true);

        FeatureEntry entry = built.Features.ShouldHaveSingleItem();
        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Ref).ShouldBe(["A1:A9", "C1:C9"], ignoreOrder: true);
    }

    [Fact]
    public void A_dxf_that_both_ignores_content_and_folds_a_gradient_is_one_occurrence_and_ten_warnings()
    {
        // The two deviations are separate warnings — each names what happened where — and one
        // occurrence, because the count answers "how many rules formatted these cells unfaithfully"
        // and this is one rule. The detail is a fixed sentence naming both for the reason
        // ReportBuilder.Add gives: an aggregate keeps the first detail and drops the rest, so a
        // per-rule summary would describe whichever rule happened to be reported first.
        CompatibilityReport report = Report(
            Rule(CfRuleType.NotContainsBlanks),
            Everything() with { Fill = Gradient() });

        Count(report, CfWarnings.DxfFacetNotApplicable).ShouldBe(9);
        Count(report, CfWarnings.DxfGradientFillApproximated).ShouldBe(1);
        report.Features.ShouldHaveSingleItem().Count.ShouldBe(1);
    }

    [Fact]
    public void Report_refuses_a_null_accumulator_or_rule()
    {
        var report = new ReportBuilder(CfRun.Messages);

        Should.Throw<ArgumentNullException>(() =>
            CfDxfReport.Report(null!, "S", Rule(CfRuleType.NotContainsBlanks), DxfRecord.None));
        Should.Throw<ArgumentNullException>(() => CfDxfReport.Report(report, "S", null!, DxfRecord.None));
        Should.Throw<ArgumentNullException>(() => CfDxfReport.IgnoredBy(null!).ToList());
        Should.Throw<ArgumentNullException>(() => CfDxfReport.FoldsAGradient(null!));
    }

    /// <summary>A dxf stating every kind of content §6 ignores, and nothing it claims.</summary>
    private static DxfRecord Everything() => new(
        Font: new DxfFont(
            Name: "Arial",
            SizePt: 14,
            Bold: null,
            Italic: null,
            Underline: null,
            Strike: null,
            VertAlign: VertAlignKind.Superscript,
            Color: null,
            Family: 2,
            Charset: 1,
            Scheme: FontScheme.Minor),
        NumberFormat: null,
        Fill: null,
        Border: DxfBorder.None with { Diagonal = new BorderEdge(BorderStyle.Thin, Color: null) },
        Alignment: CellAlignment.Default,
        Protection: CellProtection.Default);

    private static Fill.Gradient Gradient() => new(
        GradientType.Linear,
        Degree: 0,
        Left: 0,
        Right: 0,
        Top: 0,
        Bottom: 0,
        [new GradientStop(0.0, Rgba.Black), new GradientStop(1.0, Rgba.White)]);

    private static int Count(CompatibilityReport report, string code) =>
        report.Warnings.Count(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));

    private static CompatibilityReport Report(CfRule rule, DxfRecord? dxf)
    {
        var report = new ReportBuilder(CfRun.Messages);
        CfDxfReport.Report(report, "Sheet1", rule, dxf);
        return CfRun.Seal(report);
    }

    private static CfRule Rule(CfRuleType type, string range = "A1:A9") => new(
        Priority: 1,
        type,
        StopIfTrue: false,
        DxfId: 0,
        Ranges: [Range(range)],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: false,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);

    private static CellRange Range(string a1)
    {
        string[] corners = a1.Split(':');
        return new CellRange(A1.Parse(corners[0]), A1.Parse(corners[^1]));
    }
}
