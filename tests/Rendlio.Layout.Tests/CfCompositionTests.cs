using Rendlio.Model;
using Rendlio.NumberFormats;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §6's facet values and composition, on the shapes a committed workbook cannot hold still
/// enough to assert — a gradient whose stops are out of order, a <c>numFmt</c> that states no
/// code, a <c>colorScale</c> claim whose colour arrives from §5.8, and each of the eleven facets
/// claimed one at a time over a base that states the opposite.
/// </summary>
/// <remarks>
/// <c>spec/fixtures/CF/dxf-merge</c> is where §6 is asserted against the real parse; this class is
/// the corners beside it. Claims are built directly rather than evaluated, because what is under
/// test here is §6 step 3 — <see cref="CfComposition.Compose"/> given a claim — and routing every
/// case through a workbook would test §3's sort and §5's matchers again for no added coverage.
/// </remarks>
public sealed class CfCompositionTests
{
    /// <summary>A base that states the opposite of every claim below, so a replacement shows.</summary>
    private static readonly CfCellFormat Loud = new(
        Bold: true,
        Italic: true,
        Strike: true,
        UnderlineKind.Double,
        Rgba.FromRgb(0x00, 0x80, 0x00),
        Rgba.FromRgb(0xFF, 0xFF, 0x00),
        new BorderEdge(BorderStyle.Medium, Rgba.FromRgb(0x00, 0x00, 0xFF)),
        new BorderEdge(BorderStyle.Medium, Rgba.FromRgb(0x00, 0x00, 0xFF)),
        new BorderEdge(BorderStyle.Medium, Rgba.FromRgb(0x00, 0x00, 0xFF)),
        new BorderEdge(BorderStyle.Medium, Rgba.FromRgb(0x00, 0x00, 0xFF)),
        "0.000");

    [Fact]
    public void A_claim_on_one_facet_replaces_that_facet_and_leaves_the_other_ten()
    {
        // §6 step 3, one facet at a time and over the whole of the eleven: the facet a rule claims
        // takes the dxf's value and the record is otherwise the base, member for member. Asserting
        // the whole record rather than the one member is what catches a `with` expression that
        // writes the right value into the wrong slot — every pair of same-typed members here
        // (four booleans, four edges, two colours) is a transposition the compiler cannot see.
        foreach ((CfFacet facet, DxfRecord dxf, CfCellFormat expected) in Claims())
        {
            Compose(dxf, facet).ShouldBe(expected, facet.ToString());
        }
    }

    [Fact]
    public void The_eleven_cases_above_cover_every_facet_FS_04_6_declares()
    {
        // The loop only proves what it enumerates. This is the enumeration's own check: a facet
        // added to CfFacet without a case here would otherwise be silently untested.
        Claims().Select(static claim => claim.Facet).ShouldBe(Enum.GetValues<CfFacet>());
    }

    [Fact]
    public void A_claimed_fill_that_paints_nothing_clears_the_base_fill()
    {
        // The one facet whose value can legitimately be "no colour": FS-01 §6.5 makes
        // patternType="none" paint nothing and ignore both colours, so a rule claiming it CLEARS
        // a base fill. A composition that treated null as "the dxf said nothing" would leave the
        // base yellow standing and silently disagree with §6's "claimed facets replace".
        DxfRecord dxf = Dxf() with { Fill = Fill.None };

        Compose(dxf, CfFacet.Fill).Fill.ShouldBeNull();
        Fill.None.M1Solid.ShouldBeNull();
    }

    [Fact]
    public void A_gradient_dxf_fill_is_the_first_stop_child_and_not_the_lowest_position()
    {
        // §6 says "the first gradient stop", and Fill.Gradient.Stops is documented to hold the
        // stop children in DOCUMENT order — so the answer is the first of that sequence. The two
        // readings only differ for a producer that wrote its stops descending, which is exactly
        // what this gradient is: position 1 first, position 0 second. FS-01 §6.5 sorts by position
        // for its own midpoint because "the two stops SURROUNDING position 0.5" is a question about
        // positions; "the first" is a question about the sequence.
        var descending = new Fill.Gradient(
            GradientType.Linear,
            Degree: 0,
            Left: 0,
            Right: 0,
            Top: 0,
            Bottom: 0,
            [new GradientStop(1.0, Rgba.FromRgb(0x00, 0x00, 0xFF)), new GradientStop(0.0, Rgba.FromRgb(0xFF, 0x00, 0x00))]);

        CfComposition.SolidOf(descending).ShouldBe(Rgba.FromRgb(0x00, 0x00, 0xFF));
    }

    [Fact]
    public void A_gradient_dxf_fill_with_no_usable_stop_paints_nothing()
    {
        // FS-04 §6 names a first stop and there is none. FS-01 §6.5 answers the same shape for the
        // same element — "a gradientFill with no usable stop names no colour, so there is nothing
        // to paint" (OPEN-29) — and this is that answer reached by that reasoning rather than by a
        // second rule invented here. Both readings agree, which is what the second line pins.
        var empty = new Fill.Gradient(GradientType.Linear, 0, 0, 0, 0, 0, []);

        CfComposition.SolidOf(empty).ShouldBeNull();
        empty.M1Solid.ShouldBeNull();
    }

    [Fact]
    public void A_pattern_dxf_fill_takes_FS_01s_own_M1_reading_of_the_same_element()
    {
        // Only the gradient arm departs from FS-01 §6.5. A patternFill inside a dxf is the fills
        // table's element read by the same reader, so §6.5's M1 treatment — the foreground for
        // `solid`, the coverage blend for the other seventeen — is the value, and duplicating that
        // arithmetic here would be a second copy of a table FS-01 OPEN-2 still owns.
        var solid = new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0x12, 0x34, 0x56), Rgba.White);
        var trellis = new Fill.Pattern(PatternType.DarkTrellis, Rgba.Black, Rgba.White);

        CfComposition.SolidOf(solid).ShouldBe(solid.M1Solid);
        CfComposition.SolidOf(trellis).ShouldBe(trellis.M1Solid);
    }

    [Fact]
    public void A_numFmt_stating_only_an_id_resolves_through_FS_01_6_3s_ladder()
    {
        // FS-04 §6 names the facet and never says what a numFmt without a @formatCode claims —
        // FS-04 Open 17. The reading implemented is FS-01 §6.3's own effective-id ladder, which is
        // the section that turns a numFmtId into a code and whose id space this is: 14 is FS-02
        // §16's pinned m/d/yyyy.
        CfComposition.CodeOf(new DxfNumberFormat(Id: 14, Code: null), Styles())
            .ShouldBe(BuiltInFormatCodes.Resolve(customFormats: null, 14).Code);

        // The whole ladder and not just its second step: a workbook numFmts entry redefining the
        // same id wins, silently, which is §6.3's step 1. A composition that reached straight for
        // FS-02 §16's pinned table would pass the line above and fail this one.
        CfComposition.CodeOf(
                new DxfNumberFormat(Id: 14, Code: null),
                StylesRedefining(14, @"yyyy\-mm\-dd"))
            .ShouldBe(@"yyyy\-mm\-dd");
    }

    [Theory]
    [InlineData(27, "m/d/yyyy", NumberFormatOrigin.Approximated)]
    [InlineData(23, "General", NumberFormatOrigin.Approximated)]
    [InlineData(41, "General", NumberFormatOrigin.Approximated)]
    [InlineData(9999, "General", NumberFormatOrigin.Unknown)]
    public void The_ladders_other_two_arms_substitute_a_code_and_are_reported_by_CfDxfReport(
        int id,
        string substituted,
        NumberFormatOrigin origin)
    {
        // The two arms that reach past §6.3's own tables: a reserved or unpinned built-in id
        // (FS-02 §16's two fallback blocks) and an id nothing declares at all. Both hand the cell a
        // code the file did not ask for, which on the numFmt facet is a changed numeric token, so
        // neither is silent — FS-04 Open 17 says where they are reported and CfDxfReport raises
        // FS-01's W2001 and FS-02's W2103 at the rule's range. What is pinned HERE is the value,
        // because a substituted code that this method resolved differently from the reporter would
        // put a warning in the report about a code the cell never took.
        BuiltInFormatCodes.Resolve(customFormats: null, id).Origin.ShouldBe(origin);
        CfComposition.CodeOf(new DxfNumberFormat(id, Code: null), Styles()).ShouldBe(substituted);

        // …and step 1 still wins over both of them, which is the arm that stays warning-free.
        CfComposition.CodeOf(new DxfNumberFormat(id, Code: null), StylesRedefining(id, "0.0"))
            .ShouldBe("0.0");
    }

    [Fact]
    public void A_numFmt_stating_a_code_takes_it_verbatim_even_where_an_id_is_beside_it()
    {
        // The shape every producer writes. The @formatCode is the claim; the @numFmtId beside it is
        // the dxf's own slot number and resolving through it would let a workbook numFmts entry
        // that happens to share the id override what the dxf actually said.
        CfComposition.CodeOf(new DxfNumberFormat(Id: 14, Code: "#,##0.00"), Styles()).ShouldBe("#,##0.00");
        CfComposition.CodeOf(new DxfNumberFormat(Id: null, Code: "0%"), Styles()).ShouldBe("0%");

        // An empty @formatCode is a code a file can legitimately write — it renders nothing — so it
        // is taken as stated rather than treated as an absent attribute.
        CfComposition.CodeOf(new DxfNumberFormat(Id: null, Code: string.Empty), Styles()).ShouldBe(string.Empty);
    }

    [Fact]
    public void A_numFmt_stating_neither_half_claims_no_code_and_the_base_format_stands()
    {
        // The other half of Open 17, and the conservative arm: the alternative is to reset the cell
        // to General on the strength of an element that named nothing. The claim is still on the
        // resolved facets — a later rule's numFmt does not get the slot — which is §6 step 2's
        // decision and not this one's.
        DxfRecord dxf = Dxf() with { NumberFormat = new DxfNumberFormat(Id: null, Code: null) };

        CfComposition.CodeOf(dxf.NumberFormat, Styles()).ShouldBeNull();
        Compose(dxf, CfFacet.NumberFormat).ShouldBe(Loud);
    }

    [Fact]
    public void A_colorScale_claim_takes_the_colour_section_5_8_interpolated()
    {
        // §6: "a matched colorScale claims the fill facet at its rule's priority". Such a claim
        // carries no dxf — the foundation child records the slot and §5.8 produces the value — so
        // the colour arrives through Compose's own parameter and lands on the same facet a dxf's
        // fill would have claimed.
        var claim = new CfFacetClaim(CfFacet.Fill, Rule(), Dxf: null);
        var interpolated = Rgba.FromRgb(0xF8, 0x69, 0x6B);

        Compose(claim, interpolated).ShouldBe(Loud with { Fill = interpolated });
    }

    [Fact]
    public void A_colorScale_claim_with_no_colour_supplied_leaves_the_base_fill_standing()
    {
        // §5.8 is a sibling front. Until its value is threaded in, the honest answer is the base —
        // the claim is still on CfResolvedFacets.Claims, so a caller can always tell "no colour
        // scale ran" from "a colour scale ran and its colour has not been computed here".
        Compose(new CfFacetClaim(CfFacet.Fill, Rule(), Dxf: null), colorScaleFill: null).ShouldBe(Loud);
    }

    [Fact]
    public void A_dxf_claim_ignores_the_colour_scale_parameter_entirely()
    {
        // The parameter is §5.8's channel and nothing else. A cell whose winning fill claim came
        // from a dxf must take the dxf's colour even where a lower-priority colorScale also matched
        // and its interpolation was passed in.
        DxfRecord dxf = Dxf() with { Fill = new Fill.Pattern(PatternType.Solid, Rgba.Black, Rgba.White) };
        var claim = new CfFacetClaim(CfFacet.Fill, Rule(), dxf);

        Compose(claim, Rgba.FromRgb(0xF8, 0x69, 0x6B)).Fill.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void Two_claims_on_one_facet_are_settled_first_wins_and_not_last_wins()
    {
        // §6 step 2's "if facet ∉ claimed" already leaves at most one claim per facet, so this
        // cannot arise from an evaluated sheet — and a fold over a list is LAST-wins, which is the
        // opposite of §6's rule, so a step 3 that did not settle it itself would silently invert
        // the section for anything that ever handed it two. The first claim in the list is the one
        // at the lower priority (CfEvaluator walks the rules in priority order), so first-wins here
        // and first-wins there are the same sentence.
        CfFacetClaim first = new(CfFacet.FontColor, Rule(), WithFont(DxfFont.None with { Color = Rgba.Black }));
        CfFacetClaim second = new(CfFacet.FontColor, Rule(), WithFont(DxfFont.None with { Color = Rgba.White }));

        CfComposition.Compose(
                new CfResolvedFacets(
                    [first.Rule, second.Rule],
                    [first, second],
                    DataBar: null,
                    Icon: null,
                    SuppressTextOps: false),
                Loud,
                Styles())
            .FontColor.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void Composing_no_claims_at_all_returns_the_base_unchanged()
    {
        // The cell no rule covered, and the cell every candidate declined. `Base` and `Compose`
        // agreeing here is what lets a caller compose unconditionally instead of branching on
        // CfResolvedFacets.IsEmpty.
        CfComposition.Compose(CfResolvedFacets.None, Loud, Styles()).ShouldBe(Loud);
    }

    [Fact]
    public void A_claim_whose_dxf_states_no_value_for_its_facet_leaves_the_base()
    {
        // Unreachable from an evaluated sheet — CfDxfFacets.Of yields a facet exactly when the
        // member holding its value is non-null — and reachable by a caller building a claim, which
        // is why the arms have a documented answer rather than a null dereference. `Fill` and
        // `numFmt` are covered separately above, because their values may legitimately be absent.
        foreach (CfFacet facet in Enum.GetValues<CfFacet>())
        {
            Compose(DxfRecord.None, facet).ShouldBe(Loud, facet.ToString());
        }
    }

    [Fact]
    public void The_base_of_a_cell_whose_style_index_addresses_nothing_is_the_schema_default()
    {
        // FS-01 §6.2's OPEN-28 arm, and the three sibling tables' OPEN-32 arm beneath it: an index
        // past cellXfs resolves to CellFormat.Default, whose ids all address slot 0 of tables this
        // style table does not have either. FS-01 assigns those cases no warning code, so this
        // front records none — putting an FS-04 code on an FS-01 reading is what is being ruled out.
        CfCellFormat @base = CfComposition.Base(Styles(), styleIndex: 4096);

        @base.ShouldBe(new CfCellFormat(
            Bold: false,
            Italic: false,
            Strike: false,
            UnderlineKind.None,
            FontColor: null,
            Fill: null,
            BorderEdge.None,
            BorderEdge.None,
            BorderEdge.None,
            BorderEdge.None,
            BuiltInFormatCodes.General));
    }

    [Fact]
    public void Compose_refuses_a_null_argument_rather_than_composing_over_nothing()
    {
        Should.Throw<ArgumentNullException>(() => CfComposition.Compose(null!, Loud, Styles()));
        Should.Throw<ArgumentNullException>(() => CfComposition.Compose(CfResolvedFacets.None, null!, Styles()));
        Should.Throw<ArgumentNullException>(() => CfComposition.Compose(CfResolvedFacets.None, Loud, null!));
        Should.Throw<ArgumentNullException>(() => CfComposition.Base(null!, 0));
    }

    /// <summary>
    /// One claim per facet: the dxf that states it, and what <see cref="Loud"/> becomes under it.
    /// </summary>
    private static IReadOnlyList<(CfFacet Facet, DxfRecord Dxf, CfCellFormat Expected)> Claims()
    {
        var claimed = new BorderEdge(BorderStyle.Hair, Rgba.FromRgb(0xFF, 0x00, 0x00));
        var colour = Rgba.FromRgb(0x70, 0x30, 0xA0);

        return
        [
            (CfFacet.FontBold, WithFont(DxfFont.None with { Bold = false }), Loud with { Bold = false }),
            (CfFacet.FontItalic, WithFont(DxfFont.None with { Italic = false }), Loud with { Italic = false }),
            (CfFacet.FontStrike, WithFont(DxfFont.None with { Strike = false }), Loud with { Strike = false }),
            (CfFacet.FontUnderline,
                WithFont(DxfFont.None with { Underline = UnderlineKind.SingleAccounting }),
                Loud with { Underline = UnderlineKind.SingleAccounting }),
            (CfFacet.FontColor, WithFont(DxfFont.None with { Color = colour }), Loud with { FontColor = colour }),
            (CfFacet.Fill,
                Dxf() with { Fill = new Fill.Pattern(PatternType.Solid, colour, Rgba.White) },
                Loud with { Fill = colour }),
            (CfFacet.BorderLeft, WithBorder(DxfBorder.None with { Left = claimed }), Loud with { Left = claimed }),
            (CfFacet.BorderRight, WithBorder(DxfBorder.None with { Right = claimed }), Loud with { Right = claimed }),
            (CfFacet.BorderTop, WithBorder(DxfBorder.None with { Top = claimed }), Loud with { Top = claimed }),
            (CfFacet.BorderBottom, WithBorder(DxfBorder.None with { Bottom = claimed }), Loud with { Bottom = claimed }),
            (CfFacet.NumberFormat,
                Dxf() with { NumberFormat = new DxfNumberFormat(Id: 165, Code: "0%") },
                Loud with { NumberFormatCode = "0%" }),
        ];
    }

    private static DxfRecord Dxf() => DxfRecord.None;

    private static DxfRecord WithFont(DxfFont font) => DxfRecord.None with { Font = font };

    private static DxfRecord WithBorder(DxfBorder border) => DxfRecord.None with { Border = border };

    /// <summary>A rule of the shape a facet claim carries — only its priority is read.</summary>
    private static CfRule Rule() => new(
        Priority: 1,
        CfRuleType.NotContainsBlanks,
        StopIfTrue: false,
        DxfId: 0,
        Ranges: [],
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

    /// <summary>
    /// FS-01 §6.1's synthetic defaults — one <c>xf</c>, one font, one fill, one border and no
    /// <c>numFmts</c> of its own. All the composition ever reads from a style table is FS-01
    /// §6.3's ladder, and <see cref="Loud"/> supplies the base.
    /// </summary>
    private static StyleTable Styles() => StyleTable.Synthetic;

    /// <summary>
    /// A style table whose own <c>numFmts</c> redefines a built-in id — FS-01 §6.3's step 1, which
    /// "overrides the built-in table on collision (valid per ECMA-376; no warning)".
    /// </summary>
    private static StyleTable StylesRedefining(int id, string code) => new(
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

    private static CfCellFormat Compose(DxfRecord dxf, CfFacet facet) =>
        Compose(new CfFacetClaim(facet, Rule(), dxf), colorScaleFill: null);

    private static CfCellFormat Compose(CfFacetClaim claim, Rgba? colorScaleFill) =>
        CfComposition.Compose(
            new CfResolvedFacets([claim.Rule], [claim], DataBar: null, Icon: null, SuppressTextOps: false),
            Loud,
            Styles(),
            colorScaleFill);
}
