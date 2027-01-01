using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §6: what a cell is filled with once its rules have said what they state of a fill. Every row is
/// one Excel was shown in <c>tools/oracle-probe/fs04-cf-paint-author.py</c>, sheets <c>HatchOwn</c>,
/// <c>HatchTwo</c>, <c>HatchMore</c> and <c>HatchNone</c>, with what its page has (build 16.0.20625).
/// </summary>
/// <remarks>
/// A rule is written as its pattern and then its colours, <c>R</c> for a red <c>fgColor</c> and <c>Y</c>
/// or <c>B</c> for a yellow or blue <c>bgColor</c>; several rules stand in priority order. An answer is the
/// pattern, its lines and what is behind them, or the one colour. The four cells have no fill of their
/// own (N), a solid one (S), a hatch (H) and a gradient (G); a <c>K</c> is black, a <c>W</c> white, an
/// <c>O</c> the orange behind the hatch, <c>V</c> its green lines, and <c>P</c> the gradient of a rule.
/// </remarks>
public sealed class CfFillOverTests
{
    private static readonly Dictionary<char, Rgba> Colours = new()
    {
        ['K'] = Rgba.Black,
        ['W'] = Rgba.White,
        ['R'] = Rgba.FromRgb(0xFF0000u),
        ['Y'] = Rgba.FromRgb(0xFFFF00u),
        ['B'] = Rgba.FromRgb(0x0000FFu),
        ['C'] = Rgba.FromRgb(0x00B0F0u),
        ['O'] = Rgba.FromRgb(0xFFC000u),
        ['V'] = Rgba.FromRgb(0x00B050u),
        ['P'] = Rgba.FromRgb(0xFF99CCu),
    };

    [Theory]
    [InlineData("LightUp", "LightUp KW", "LightUp KC", "LightUp KO", "LightUp KW")]
    [InlineData("LightUp R", "LightUp RW", "LightUp RC", "LightUp RO", "LightUp RW")]
    [InlineData("LightUp Y", "LightUp KY", "LightUp KY", "LightUp KY", "LightUp KY")]
    [InlineData("LightUp RY", "LightUp RY", "LightUp RY", "LightUp RY", "LightUp RY")]
    [InlineData("DarkGray", "DarkGray KW", "DarkGray KC", "DarkGray KO", "DarkGray KW")]
    [InlineData("Solid", "W", "C", "O", "K")]
    [InlineData("Solid R", "W", "C", "O", "K")]
    [InlineData("Solid Y", "Y", "Y", "Y", "Y")]
    [InlineData("- R", "W", "C", "LightVertical RO", "K")]
    [InlineData("- Y", "Y", "Y", "LightVertical VY", "Y")]
    [InlineData("None", "", "", "", "")]
    [InlineData("None Y", "", "", "", "")]
    public void What_a_rule_leaves_out_of_a_fill_is_the_cells_own(string rule, string none, string solid, string hatch, string gradient)
    {
        Over('N', rule).ShouldBe(none);
        Over('S', rule).ShouldBe(solid);
        Over('H', rule).ShouldBe(hatch);
        Over('G', rule).ShouldBe(gradient);
    }

    [Theory]
    [InlineData("LightUp|- Y", "LightUp KY")]
    [InlineData("- Y|LightUp R", "LightUp RY")]
    [InlineData("LightUp R|- Y", "LightUp RY")]
    [InlineData("- R|LightUp", "LightUp RW")]
    [InlineData("LightUp|DarkGrid RY", "LightUp KY")]
    [InlineData("Solid|LightUp RY", "Y")]
    [InlineData("- Y|DarkGrid RB", "DarkGrid RY")]
    [InlineData("LightUp|scale", "LightUp KY")]
    [InlineData("scale|LightUp", "LightUp KY")]
    public void Two_rules_give_a_cell_a_part_of_its_fill_each(string rules, string expected) =>
        Over('N', rules).ShouldBe(expected);

    [Theory]
    [InlineData("scale", "Y", "Y", "LightVertical VY")]
    [InlineData("scale|- B", "Y", "Y", "LightVertical VY")]
    [InlineData("scale|Solid B", "Y", "Y", "Y")]
    [InlineData("- B|scale", "B", "B", "LightVertical VB")]
    [InlineData("Solid|scale", "Y", "Y", "Y")]
    [InlineData("- Y|Solid", "Y", "Y", "Y")]
    [InlineData("- Y|Solid B", "Y", "Y", "Y")]
    [InlineData("gradient", "P", "P", "P")]
    [InlineData("gradient|LightUp", "P", "P", "P")]
    [InlineData("gradient|- Y", "P", "P", "P")]
    [InlineData("gradient|scale", "P", "P", "P")]
    [InlineData("- Y|gradient", "P", "P", "P")]
    [InlineData("LightUp|gradient", "LightUp KW", "LightUp KC", "LightUp KO")]
    [InlineData("scale|gradient", "Y", "Y", "LightVertical VY")]
    public void The_first_rule_that_states_a_part_has_it(string rules, string none, string solid, string hatch)
    {
        Over('N', rules).ShouldBe(none);
        Over('S', rules).ShouldBe(solid);
        Over('H', rules).ShouldBe(hatch);
    }

    [Theory]
    [InlineData("- Y|None")]
    [InlineData("- Y|None RB")]
    [InlineData("None|- Y")]
    [InlineData("scale|None Y")]
    public void A_none_does_not_clear_a_colour_that_another_rule_states_alone(string rules)
    {
        Over('N', rules).ShouldBe("Y");
        Over('S', rules).ShouldBe("Y");
        Over('H', rules).ShouldBe("LightVertical VY");
    }

    [Theory]
    [InlineData("None|LightUp")]
    [InlineData("None|LightUp RY")]
    [InlineData("None|LightUp R")]
    [InlineData("None|- R")]
    [InlineData("None|Solid B")]
    [InlineData("None|Solid")]
    [InlineData("None|gradient")]
    [InlineData("- R|None")]
    [InlineData("None B|- Y")]
    [InlineData("scale|None")]
    [InlineData("None|scale")]
    [InlineData("scale|None|- B")]
    [InlineData("None|scale|- B")]
    [InlineData("- B|None|scale")]
    public void Everything_else_a_none_clears(string rules)
    {
        Over('N', rules).ShouldBe(string.Empty);
        Over('S', rules).ShouldBe(string.Empty);
        Over('H', rules).ShouldBe(string.Empty);
    }

    [Fact]
    public void A_rule_that_states_no_part_of_a_fill_leaves_the_cells_own_record()
    {
        Fill own = Own('H');
        CfComposition.FillOver(own, CfResolvedFacets.None).ShouldBeSameAs(own);
        CfDxfFacets.Of(DxfRecord.None with { Fill = DxfFill.None }).ShouldBeEmpty();
    }

    [Fact]
    public void A_rules_gradient_is_the_cells_gradient_with_all_its_stops()
    {
        Fill.Gradient Of(params GradientStop[] stops) => new(GradientType.Linear, 45, 0, 0, 0, 0, stops);
        Fill Painted(Fill.Gradient gradient) =>
            CfComposition.FillOver(Own('S'), Resolved([(CfRuleType.CellIs, DxfFill.None with { Gradient = gradient })]));

        Fill.Gradient two = Of(new GradientStop(1, Colours['B']), new GradientStop(0, Colours['R']));
        Painted(two).ShouldBeSameAs(two);

        Fill.Gradient none = Of();
        Painted(none).ShouldBeSameAs(none);
    }

    private static string Over(char own, string rules)
    {
        Fill fill = CfComposition.FillOver(Own(own), Resolved([.. rules.Split('|').Select(Rule)]));
        return fill switch
        {
            Fill.Pattern { Type: PatternType.None } => string.Empty,
            Fill.Pattern { Type: PatternType.Solid } solid => Name(solid.Foreground),
            Fill.Pattern hatch => hatch.Type + " " + Name(hatch.Foreground) + Name(hatch.Background),
            Fill.Gradient gradient => Name(gradient.Stops[0].Color),
            _ => "?",
        };

        static string Name(Rgba colour) => Colours.Single(entry => entry.Value == colour).Key.ToString();
    }

    private static Fill Own(char own) => own switch
    {
        'N' => Fill.None,
        'S' => new Fill.Pattern(PatternType.Solid, Colours['C'], Colours['O']),
        'H' => new Fill.Pattern(PatternType.LightVertical, Colours['V'], Colours['O']),
        _ => new Fill.Gradient(GradientType.Linear, 0, 0, 0, 0, 0, [new GradientStop(0, Colours['C']), new GradientStop(1, Colours['V'])]),
    };

    private static (CfRuleType Type, DxfFill? Fill) Rule(string text)
    {
        if (text == "scale")
        {
            return (CfRuleType.ColorScale, null);
        }

        if (text == "gradient")
        {
            return (CfRuleType.CellIs, DxfFill.None with
            {
                Gradient = new Fill.Gradient(GradientType.Linear, 0, 0, 0, 0, 0, [new GradientStop(0, Colours['P'])]),
            });
        }

        string[] parts = text.Split(' ');
        string colours = parts.Length > 1 ? parts[1] : string.Empty;
        char behind = colours.FirstOrDefault(static colour => colour is 'Y' or 'B');
        return (CfRuleType.CellIs, new DxfFill(
            parts[0] == "-" ? null : Enum.Parse<PatternType>(parts[0]),
            colours.Contains('R', StringComparison.Ordinal) ? Colours['R'] : null,
            behind == default ? null : Colours[behind]));
    }

    /// <summary>The rules' claims as the evaluator makes them: the first rule that states a facet has it.</summary>
    private static CfResolvedFacets Resolved((CfRuleType Type, DxfFill? Fill)[] rules)
    {
        var matched = new List<CfRule>();
        var claims = new List<CfFacetClaim>();
        foreach ((CfRuleType type, DxfFill? fill) in rules)
        {
            CfRule rule = CfTestRules.Rule(type, "A1", "A1");
            matched.Add(rule);
            DxfRecord? dxf = fill is null ? null : DxfRecord.None with { Fill = fill };
            foreach (CfFacet facet in dxf is null ? [CfFacet.Fill] : CfDxfFacets.Of(dxf))
            {
                if (claims.All(claim => claim.Facet != facet))
                {
                    claims.Add(new CfFacetClaim(facet, rule, dxf, dxf is null ? Colours['Y'] : null));
                }
            }
        }

        return new CfResolvedFacets(matched, claims, DataBar: null, Icon: null, SuppressTextOps: false);
    }
}
