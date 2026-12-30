using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §6 against <c>spec/fixtures/CF/dxf-merge</c>: the values a dxf claims, their composition
/// over the cell's FS-01 resolved base style, and the two deviations §6 admits.
/// </summary>
/// <remarks>
/// <para>The fixture's own README states the expected winner for every one of §6's facets
/// and why each is falsifiable; this class is that table, asserted. The composition is read through
/// the real parse — <see cref="CfRun"/> builds the model FS-01 §3 produces and the style table the
/// <c>@dxfId</c>s address — so nothing here asserts FS-04 against a <see cref="Sheet"/> the reader
/// never made.</para>
/// <para>The <c>numFmt</c> facet is asserted twice over, and deliberately: once as the code on the
/// composed record, and once as the <em>display string</em> that code produces for the cell's own
/// cached value through <c>Rendlio.NumberFormats</c>. A claim that reached the record and not the
/// format engine would pass the first and fail the second, and it is the second that decides
/// whether a numeric token is right (C-TEXT-NUM) and how wide the cell measures.</para>
/// </remarks>
public sealed class DxfMergeFixtureTests
{
    /// <summary>The base style's custom number-format code, as the fixture's <c>numFmts</c> states it.</summary>
    private const string BaseNumberFormatCode = "0.000";

    /// <summary>The base style's own colours, as <c>styles.xml</c> states them.</summary>
    private static readonly Rgba BaseFontColor = Rgba.FromRgb(0x00, 0x80, 0x00);

    private static readonly Fill BaseFill = new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0xFF, 0xFF, 0x00), Rgba.White);

    private static readonly Rgba BaseBorderColor = Rgba.FromRgb(0x00, 0x00, 0xFF);

    /// <summary>The base edge all four sides of the loud style carry.</summary>
    private static readonly BorderEdge BaseEdge = new(BorderStyle.Medium, BaseBorderColor);

    [Fact]
    public void The_loud_base_style_states_every_facet_so_composition_over_it_is_falsifiable()
    {
        // Asserted before any composition, because every "keeps its base value" claim below is
        // vacuous against a default style: an unclaimed facet would read as its schema default
        // whether the composition consulted the base or invented one.
        CfCellFormat @base = Run().BaseAt("A1");

        @base.ShouldBe(new CfCellFormat(
            Bold: true,
            Italic: true,
            Strike: true,
            UnderlineKind.Double,
            BaseFontColor,
            BaseFill,
            BaseEdge,
            BaseEdge,
            BaseEdge,
            BaseEdge,
            BaseNumberFormatCode));
    }

    [Fact]
    public void Every_facet_of_the_composed_cell_is_the_claim_FS_04_6_picks_or_the_base()
    {
        // §6 step 3 whole, in one assertion: the seven facets a rule claimed take the claim of the
        // FIRST rule in priority order that defined them, and the four nobody claimed keep the
        // base. Three of the seven are contested — font.bold, fill and border.left — and for each
        // the winner is the lower priority rather than the later document position.
        CfCellFormat composed = Run().ComposedAt("A1");

        composed.ShouldBe(new CfCellFormat(
            // priority 1 claims `false` over a base that is bold — "claimed facets replace",
            // not "claimed facets turn on".
            Bold: false,

            // priority 3, the only rule that claims it.
            Italic: false,

            // Unclaimed: the base font is struck and double-underlined and stays so.
            Strike: true,
            UnderlineKind.Double,

            // priority 2.
            Rgba.FromRgb(0x70, 0x30, 0xA0),

            // priority 2 wins the fill over priority 3's green.
            new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0x00, 0xB0, 0xF0), Rgba.White),

            // priority 1 wins the left edge over priority 3's `thick`.
            new BorderEdge(BorderStyle.Thin, Rgba.FromRgb(0xFF, 0x00, 0x00)),

            // Unclaimed on both sides.
            BaseEdge,
            BaseEdge,

            // priority 3. The side states no `color` element, so FS-01 §6.6 leaves the colour null
            // and FS-03 §9's paint applies §6.7 rule 1's border default.
            new BorderEdge(BorderStyle.Dotted, Color: null),

            // priority 3, replacing the base style's own custom code.
            "#,##0.00"));
    }

    [Fact]
    public void A_cell_no_rule_matched_keeps_its_base_style_whole()
    {
        // A2 carries the same loud style and holds no value, which `notContainsBlanks` does not
        // match. The control for the assertion above: a composition that applied claims to the
        // wrong cell, or that rebuilt the base from defaults, differs here and nowhere else.
        CfRunResult run = Run();

        run.At("A2").Claims.ShouldBeEmpty();
        run.ComposedAt("A2").ShouldBe(run.BaseAt("A2"));
    }

    [Fact]
    public void The_numFmt_facet_replaces_the_code_FS_02_compiles_for_the_cell()
    {
        // §6 step 3: "numFmt replaces the format code used by FS-02 to produce the cell's display
        // text". B1's base format is General; the rule claims 0.00%.
        CfRunResult run = Run();

        run.BaseAt("B1").NumberFormatCode.ShouldBe("General");
        run.ComposedAt("B1").NumberFormatCode.ShouldBe("0.00%");
    }

    [Fact]
    public void The_claimed_numFmt_changes_the_cells_display_string_through_the_format_engine()
    {
        // The half a code comparison cannot reach. Both codes are compiled and both are used to
        // format B1's own cached value, so what is asserted is the text FS-02 would print — the
        // thing a wrong claim turns into a wrong numeric token, a wrong measured width and, through
        // row heights, a wrong page count.
        CfRunResult run = Run();
        var value = Rendlio.NumberFormats.CellValue.ForNumber(CachedValueOf(run, "B1"));

        Render(run.BaseAt("B1").NumberFormatCode, value).ShouldBe("1234.5");
        Render(run.ComposedAt("B1").NumberFormatCode, value).ShouldBe("123450.00%");
    }

    [Fact]
    public void A_gradient_dxf_fill_is_its_first_stop_and_not_FS_01s_midpoint_of_the_same_stops()
    {
        // §6: "gradientFill in a dxf → solid fill of the first gradient stop". The fixture's stops
        // are pure red then pure blue, whose FS-01 §6.5 M1 midpoint is sRGB(128,0,128) — asserted
        // here as the value §6 must NOT produce, so a composition that reached for Fill.M1Solid
        // fails rather than merely painting an odd colour.
        CfRunResult run = Run();

        run.ComposedAt("C1").Fill.M1Solid.ShouldBe(Rgba.FromRgb(0xFF, 0x00, 0x00));
        GradientOfTheRuleOver(run, "C1").M1Solid.ShouldBe(Rgba.FromRgb(0x80, 0x00, 0x80));
    }

    [Fact]
    public void The_gradient_dxf_reports_W2511_once_for_the_rule_that_carries_it()
    {
        // Once per rule, not once per cell it covers: "this dxf's fill is a gradient" is true
        // before any cell is looked at. FS-04's table gives the row severity `info` and a template
        // with no hole, both of which come from CfWarnings rather than from the call site.
        CfRunResult run = Run();
        ReportWarning warning = run.Warning(CfWarnings.DxfGradientFillApproximated);

        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("dxf gradient fill drawn in the colour of its first stop");

        ReportLocation location = warning.Location.ShouldNotBeNull();
        location.Ref.ShouldBe("C1");
        location.Sheet.ShouldBe(CfFixtureNames.DxfMergeSheet);
    }

    [Fact]
    public void Every_kind_of_dxf_content_outside_the_facets_reports_W2510_by_name()
    {
        // §6: "dxf content outside these (font name/size/family/scheme, alignment, protection,
        // diagonal borders) is ignored with W2510". The fixture's D-column dxf states all of them
        // plus the vertAlign and charset a CT_Font also admits, which are outside them for
        // the same reason and which §6's parenthetical does not enumerate.
        CfRunResult run = Run();

        run.Warnings
            .Where(warning => string.Equals(
                warning.Code, CfWarnings.DxfFacetNotApplicable, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "dxf facet 'font.name' of a conditional format not drawn",
                "dxf facet 'font.size' of a conditional format not drawn",
                "dxf facet 'font.family' of a conditional format not drawn",
                "dxf facet 'font.scheme' of a conditional format not drawn",
                "dxf facet 'font.vertAlign' of a conditional format not drawn",
                "dxf facet 'font.charset' of a conditional format not drawn",
                "dxf facet 'alignment' of a conditional format not drawn",
                "dxf facet 'protection' of a conditional format not drawn",
                "dxf facet 'border.diagonal' of a conditional format not drawn",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void The_ignoring_rules_own_claimed_facets_are_still_applied()
    {
        // "Ignored with W2510" is about the content outside the facets and nothing else: the same
        // dxf claims font.bold, font.underline, font.color and border.left, and a composition that
        // refused the whole record on meeting an alignment would drop all four in silence.
        CfCellFormat composed = Run().ComposedAt("D1");

        composed.Bold.ShouldBeTrue();
        composed.Underline.ShouldBe(UnderlineKind.Double);
        composed.FontColor.ShouldBe(Rgba.FromRgb(0x00, 0x20, 0x60));
        composed.Left.ShouldBe(new BorderEdge(BorderStyle.Thin, Color: null));

        // ... and nothing the ignored content named reached the cell. D1's base is the default
        // style, so a `sz` or a `name` that had been composed would have to show up somewhere —
        // there is nowhere on this record for it to be, which is the point of the
        // shape and is asserted as the four untouched facets.
        composed.Italic.ShouldBeFalse();
        composed.Strike.ShouldBeFalse();
        composed.Fill.ShouldBe(Fill.None);
        composed.NumberFormatCode.ShouldBe("General");
    }

    [Fact]
    public void F_CF_dxf_is_graded_once_per_rule_rendered_for_the_faithful_and_approximated_for_the_two()
    {
        // FS-09 §3: `approximated` is "rendered, but a documented deviation applies". Four of the
        // fixture's six rules compose their dxf as written; the gradient rule and the ignoring rule
        // do not, and each is one occurrence rather than one per ignored facet — the count is the
        // number of RULES whose formatting deviated, which is the number a reader can act on.
        CfRunResult run = Run();

        run.Feature(Features.F_CF_Dxf, FeatureStatus.Rendered).Count.ShouldBe(4);

        FeatureEntry approximated = run.Feature(Features.F_CF_Dxf, FeatureStatus.Approximated);
        approximated.Count.ShouldBe(2);
        approximated.Detail.ShouldNotBeNullOrWhiteSpace();
        approximated.Locations.Select(static location => location.Ref).ShouldBe(["C1", "D1"], ignoreOrder: true);

        // A `rendered` occurrence carries no detail: FS-09 §3 spends `detail` on saying which
        // documented deviation applied, and nothing deviated.
        run.Feature(Features.F_CF_Dxf, FeatureStatus.Rendered).Detail.ShouldBeNull();
    }

    [Fact]
    public void The_composition_is_the_same_on_a_second_run_of_the_same_bytes()
    {
        // DEVELOPMENT §2.4's double run, over the whole of what this front produces: the eleven
        // composed values for every cell of the fixture, and the report's warnings in the order it
        // publishes them. FS-00 §3 R4 makes determinism a product feature, and a composition that
        // walked a hash set would pass every assertion above and fail here.
        CfRunResult first = Run();
        CfRunResult second = Run();

        foreach (string reference in (string[])["A1", "A2", "B1", "C1", "D1"])
        {
            second.ComposedAt(reference).ShouldBe(first.ComposedAt(reference), reference);
        }

        second.Warnings.Select(static warning => (warning.Code, warning.Message, warning.Location?.Ref))
            .ShouldBe(first.Warnings.Select(static warning => (warning.Code, warning.Message, warning.Location?.Ref)));
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.DxfMerge);

    /// <summary>The cached number a cell holds.</summary>
    private static double CachedValueOf(CfRunResult run, string reference)
    {
        CellRef at = A1.Parse(reference);
        Cell cell = run.Sheet.Rows.Single(row => row.Index1 == at.Row1).Cells.Single(candidate => candidate.Ref == at);
        return ((Rendlio.Model.CellValue.Number)cell.Value).Value;
    }

    /// <summary>The gradient fill of the one rule whose range covers a cell.</summary>
    private static Fill.Gradient GradientOfTheRuleOver(CfRunResult run, string reference)
    {
        CfFacetClaim claim = run.At(reference).Claim(CfFacet.Fill).ShouldNotBeNull();
        return claim.Dxf.ShouldNotBeNull().Fill.ShouldNotBeNull().Gradient.ShouldNotBeNull();
    }

    /// <summary>
    /// A format code and a value through the real FS-02 engine, as its display string.
    /// </summary>
    private static string Render(string code, in Rendlio.NumberFormats.CellValue value)
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            code,
            CultureSpec.EnUs,
            date1904: false,
            IndexedPalette.Default.LegacyValues);

        compiled.Diagnostics.ShouldBeEmpty(code);
        return string.Concat(engine.Format(value, compiled).Segments
            .OfType<OutText>()
            .Select(static segment => segment.Text));
    }
}
