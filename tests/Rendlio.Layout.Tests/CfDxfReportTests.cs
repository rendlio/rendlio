using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What FS-04 §6 owes the compat report about a rule's differential format, on the shapes
/// <c>spec/fixtures/CF/dxf-merge</c> does not hold: a dxf that states nothing, a dxf on a rule kind
/// whose formatting never reads one, a <c>numFmt</c> claiming an id FS-01 §6.3's ladder substitutes
/// for, and the cadence of the four warnings.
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
    public void A_rule_whose_dxf_section_7_never_composes_is_silent_about_it(CfRuleType type)
    {
        // §7's pipeline claims dxf facets in its `default` arm alone, and a colorScale, a dataBar
        // and an iconSet each render from their own element instead — so a `@dxfId` on one of the
        // three composes nothing. Grading any of them `rendered` would vouch for a composition that
        // never happened, and warning about its ignored content would report an approximation §6
        // never made.
        //
        // **`expression` left this list when §5.11's engine seam landed.** The rule is evaluated
        // now, and §7 then takes it down the `default` arm like any other non-visual kind — so its
        // dxf IS composed and this id owes the report an entry for it. What must not be graded is a
        // rule that did not run, and that is the caller's job rather than the predicate's:
        // CfRuleCollection skips the rest of the reporting pass for a rule the preflight refused.
        CompatibilityReport report = Report(Rule(type), Everything());

        report.Features.ShouldBeEmpty();
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_kinds_section_7_never_composes_are_the_only_ones_it_skips()
    {
        // The complement, and what would catch a kind landing on the wrong side of the predicate:
        // every other type §5 disposes of is composed and graded — `expression` among them now.
        // A `[Theory]` row lost from above would pass silently; a kind wrongly added to the
        // excluded set fails here.
        CfRuleType[] silent = [CfRuleType.ColorScale, CfRuleType.DataBar, CfRuleType.IconSet];

        foreach (CfRuleType type in Enum.GetValues<CfRuleType>().Except(silent))
        {
            Report(Rule(type), DxfRecord.None with { Font = DxfFont.None with { Bold = true } })
                .Features.ShouldHaveSingleItem()
                .Status.ShouldBe(
                    FeatureStatus.Rendered,
                    customMessage: $"§7's default arm composes a dxf for {type}, so §6 owes an occurrence.");
        }
    }

    [Fact]
    public void A_dxf_whose_content_is_all_inside_the_facets_is_graded_rendered_with_no_warning()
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
        // The dxf claims no facet at all — every member it states is outside §6's facets — so there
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
    public void A_numFmt_claiming_an_id_no_table_names_raises_FS_01s_own_W2001()
    {
        // FS-01 §6.3's third arm. NumberFormatOrigin.Unknown documents the ladder's contract as
        // "the caller emits FS-01's W2001", and §6's numFmt facet is a caller: the dxf resets the
        // cell's display format to General on the strength of an id nothing declares, which is a
        // changed numeric token and the sharpest thing this front can do in silence.
        CompatibilityReport report = Report(
            Rule(CfRuleType.NotContainsBlanks),
            NumberFormat(id: 9999));

        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(ParseWarnings.UnknownNumberFormatId);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("Unknown numFmtId 9999; General used.");

        // ShouldNotBeNull() and not `Location?.Ref`: the null-conditional short-circuits the WHOLE
        // chain, so a warning raised with no location at all would skip the ShouldBe and pass this
        // line having asserted nothing. W2001's range is the one thing about it a reader acts on.
        warning.Location.ShouldNotBeNull().Ref.ShouldBe("A1:A9");

        // The composition is graded on the same fact, and against the value the cell really takes.
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_CF_Dxf);
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldBe(CfDxfReport.DeviationDetail);
        CfComposition.CodeOf(new DxfNumberFormat(Id: 9999, Code: null), StyleTable.Synthetic)
            .ShouldBe(BuiltInFormatCodes.General);
    }

    [Theory]
    [InlineData(27, "m/d/yyyy", true)]
    [InlineData(33, "h:mm:ss", true)]
    [InlineData(23, "General", false)]
    public void A_numFmt_claiming_a_reserved_built_in_id_raises_FS_02s_W2103(
        int id,
        string substituted,
        bool alsoMachineComposed)
    {
        // FS-02 §16.2's alias arm, through the same ladder: a reserved id takes the code of the
        // built-in id it aliases and owes W2103 with that code. The message is FS-02's published
        // row, so a reader sees the same sentence here as for a cellXfs id that resolved the same
        // way. Three rows, one per alias group — 27 → id 14, 33 → id 21, 23 → id 0 — because §16.2
        // resolves them to three different codes and a single row could not tell the groups apart.
        //
        // The third column is §16.3's half, and it is what makes ids 23–26 worth a row of their
        // own: they alias id 0, which no regional setting moves, so they owe W2103 and NOTHING
        // else, while the other two owe both codes. Id 41 sat in this theory until §16 pinned the
        // accounting codes; it is not aliased any more and cannot raise W2103 at all.
        CompatibilityReport report = Report(Rule(CfRuleType.NotContainsBlanks), NumberFormat(id));

        ReportWarning warning = report.Warnings[0];
        warning.Code.ShouldBe(NumberFormatWarnings.BuiltInApproximated);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe($"Built-in numFmtId {id} approximated with '{substituted}'");

        report.Warnings.Count.ShouldBe(alsoMachineComposed ? 2 : 1);
        if (alsoMachineComposed)
        {
            report.Warnings[1].Code.ShouldBe(NumberFormatWarnings.BuiltInMachineComposed);
            report.Warnings[1].Message
                .ShouldBe($"Built-in numFmtId {id} has no single code; pinned to '{substituted}'");
        }

        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Approximated);
        CfComposition.CodeOf(new DxfNumberFormat(id, Code: null), StyleTable.Synthetic)
            .ShouldBe(substituted);
    }

    [Fact]
    public void A_numFmt_claiming_a_machine_composed_id_warns_without_grading_the_composition()
    {
        // FS-02 §16.3's rule at this front, and the one place its grading differs from W2103's.
        // The dxf asked for id 14 and got id 14's code, so nothing of the dxf's own composition was
        // approximated — F-CF-dxf stays `rendered`, and the warning rides alone under §1's
        // "Status = null" shape. Grading it would put every dated CF rule in the report as an
        // approximated composition, which is a different and false claim.
        CompatibilityReport report = Report(Rule(CfRuleType.NotContainsBlanks), NumberFormat(id: 14));

        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(NumberFormatWarnings.BuiltInMachineComposed);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Built-in numFmtId 14 has no single code; pinned to 'm/d/yyyy'");

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_CF_Dxf);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Detail.ShouldBeNull();

        // The control: a pinned id that is NOT machine-composed says nothing at all, so the warning
        // above is about id 14's membership of §16.3's set and not about dxf number formats.
        Report(Rule(CfRuleType.NotContainsBlanks), NumberFormat(id: 2)).Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_ladders_two_authoritative_arms_substitute_nothing_and_are_silent()
    {
        // §6.3 step 1 and step 2. A workbook numFmts entry answering the id is the file's own word,
        // valid per ECMA-376 even where it redefines a built-in — "no warning", says §6.3 — and one
        // of FS-02 §16's 36 pinned ids is the table answering, not an alias. Reporting either would
        // put a deviation in the report that no substitution stands behind.
        //
        // Id 2 rather than id 14 for the pinned arm: id 14 is pinned AND machine-composed, so it
        // owes W2112 under §16.3 and cannot carry "the pinned arm is silent" any more. Id 2 is
        // pinned and fixed, which is the arm this test is about — the test above owns id 14.
        Report(Rule(CfRuleType.NotContainsBlanks), NumberFormat(id: 2))
            .Warnings.ShouldBeEmpty();

        Report(
                Rule(CfRuleType.NotContainsBlanks),
                NumberFormat(id: 9999),
                Redefining(9999, "0.00"))
            .Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_stated_formatCode_is_never_resolved_and_so_never_reported()
    {
        // The guard is CfComposition.CodeOf's, member for member: a stated @formatCode wins over
        // the id beside it, so the id is never put to the ladder and nothing was substituted. A
        // report that resolved it anyway would warn about an id the render never used.
        CompatibilityReport report = Report(
            Rule(CfRuleType.NotContainsBlanks),
            DxfRecord.None with { NumberFormat = new DxfNumberFormat(Id: 9999, Code: "0.00") });

        report.Warnings.ShouldBeEmpty();
        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
    }

    [Fact]
    public void Two_rules_sharing_one_dxf_each_report_the_substituted_id_at_their_own_range()
    {
        // The cadence FS-02 §5's carrier row does not give this arm: it books W2103 "once per
        // distinct numFmtId per conversion" for the style-table path, where an id has no location
        // to name. A CF rule has one, and two rules sharing a @dxfId substitute the same code over
        // different ranges — one entry between them would name one range and say nothing about the
        // other, which is why FS-04 fires W2504, W2510 and W2511 per rule too.
        var report = new ReportBuilder(CfRun.Messages);
        DxfRecord shared = NumberFormat(id: 27);

        CfDxfReport.Report(report, "S", Rule(CfRuleType.NotContainsBlanks, "A1:A9"), shared, Styles());
        CfDxfReport.Report(report, "S", Rule(CfRuleType.NotContainsBlanks, "C1:C9"), shared, Styles());

        CfRun.Seal(report).Warnings
            .Where(warning => string.Equals(
                warning.Code, NumberFormatWarnings.BuiltInApproximated, StringComparison.Ordinal))
            .Select(static warning => warning.Location?.Ref)
            .ShouldBe(["A1:A9", "C1:C9"], ignoreOrder: true);
    }

    [Fact]
    public void Two_rules_sharing_one_dxf_each_report_at_their_own_range()
    {
        // Per rule, not per dxf. Each of them formats its own cells incompletely, and one entry
        // between them would name one range and say nothing about the other — which is the same
        // reason §3 step 6 fires W2504 once per rule rather than once per dxfs slot.
        var report = new ReportBuilder(CfRun.Messages);
        DxfRecord shared = DxfRecord.None with { Fill = DxfFill.None with { Gradient = Gradient() } };

        CfDxfReport.Report(report, "S", Rule(CfRuleType.NotContainsBlanks, "A1:A9"), shared, Styles());
        CfDxfReport.Report(report, "S", Rule(CfRuleType.NotContainsBlanks, "C1:C9"), shared, Styles());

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
            Everything() with { Fill = DxfFill.None with { Gradient = Gradient() } });

        Count(report, CfWarnings.DxfFacetNotApplicable).ShouldBe(9);
        Count(report, CfWarnings.DxfGradientFillApproximated).ShouldBe(1);
        report.Features.ShouldHaveSingleItem().Count.ShouldBe(1);
    }

    [Fact]
    public void Report_refuses_a_null_accumulator_rule_or_style_table()
    {
        var report = new ReportBuilder(CfRun.Messages);

        Should.Throw<ArgumentNullException>(() =>
            CfDxfReport.Report(null!, "S", Rule(CfRuleType.NotContainsBlanks), DxfRecord.None, Styles()));
        Should.Throw<ArgumentNullException>(() =>
            CfDxfReport.Report(report, "S", null!, DxfRecord.None, Styles()));
        Should.Throw<ArgumentNullException>(() =>
            CfDxfReport.Report(report, "S", Rule(CfRuleType.NotContainsBlanks), DxfRecord.None, null!));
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

    /// <summary>A dxf claiming the numFmt facet by <c>@numFmtId</c> alone, and nothing else.</summary>
    private static DxfRecord NumberFormat(int id) =>
        DxfRecord.None with { NumberFormat = new DxfNumberFormat(id, Code: null) };

    private static int Count(CompatibilityReport report, string code) =>
        report.Warnings.Count(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));

    /// <summary>A style table with no <c>numFmts</c> of its own — §6.3's ladder starting at step 2.</summary>
    private static StyleTable Styles() => StyleTable.Synthetic;

    /// <summary>A style table whose own <c>numFmts</c> answers an id — §6.3's step 1.</summary>
    private static StyleTable Redefining(int id, string code) => new(
        cellFormats: [CellFormat.Default],
        namedFormats: [],
        namedStyles: [],
        numberFormats: new Dictionary<int, string> { [id] = code },
        fonts: [FontRecord.Default],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);

    private static CompatibilityReport Report(CfRule rule, DxfRecord? dxf) => Report(rule, dxf, Styles());

    private static CompatibilityReport Report(CfRule rule, DxfRecord? dxf, StyleTable styles)
    {
        var report = new ReportBuilder(CfRun.Messages);
        CfDxfReport.Report(report, "Sheet1", rule, dxf, styles);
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
