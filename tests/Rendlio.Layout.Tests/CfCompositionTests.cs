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

    /// <summary>
    /// The eleven facets as every group's "states nothing" default composes them — FS-01 §6.1's
    /// synthetic defaults read out one facet at a time.
    /// </summary>
    private static readonly CfCellFormat SchemaDefault = new(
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
        BuiltInFormatCodes.General);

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
        // FS-04 Open 25. The reading implemented is FS-01 §6.3's own effective-id ladder, which is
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
    [InlineData(33, "h:mm:ss", NumberFormatOrigin.Approximated)]
    [InlineData(23, "General", NumberFormatOrigin.Approximated)]
    [InlineData(9999, "General", NumberFormatOrigin.Unknown)]
    public void The_ladders_other_two_arms_substitute_a_code_and_are_reported_by_CfDxfReport(
        int id,
        string substituted,
        NumberFormatOrigin origin)
    {
        // The two arms that reach past §6.3's own tables: a reserved built-in id (FS-02 §16.2's
        // alias block) and an id nothing declares at all. Both hand the cell a code the file did
        // not ask for, which on the numFmt facet is a changed numeric token, so neither is silent —
        // FS-04 Open 25 says where they are reported and CfDxfReport raises FS-01's W2001 and
        // FS-02's W2103 at the rule's range. What is pinned HERE is the value, because a
        // substituted code that this method resolved differently from the reporter would put a
        // warning in the report about a code the cell never took.
        //
        // One row per alias group: 27 → id 14, 33 → id 21 (a TIME, which is what RE-34 corrected)
        // and 23 → id 0. Id 41 was a row here until §16 pinned the accounting codes, and its
        // replacement is deliberately from the group whose code changed rather than a fourth
        // spelling of `m/d/yyyy`.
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
        // The other half of Open 25, and the conservative arm: the alternative is to reset the cell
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
        // carries no dxf — §5.8's interpolation of the rule's own thresholds against the cell's
        // value is where its colour comes from, and it rides on the claim, so step 3 reads it off
        // the same object that named the facet and lands it where a dxf's fill would have gone.
        var interpolated = Rgba.FromRgb(0xF8, 0x69, 0x6B);
        var claim = new CfFacetClaim(CfFacet.Fill, Rule(), Dxf: null, interpolated);

        Compose(claim).ShouldBe(Loud with { Fill = interpolated });
    }

    [Fact]
    public void A_fill_claim_carrying_neither_a_dxf_nor_a_colour_leaves_the_base_standing()
    {
        // Unreachable from an evaluated sheet — CfEvaluator claims for a colour scale only once its
        // ramp has produced a colour — so this is the answer for a claim built by hand, and the
        // honest one: the claim is still on CfResolvedFacets.Claims, so a caller can tell "no colour
        // scale ran" from "one ran and this pass had nothing to paint".
        Compose(new CfFacetClaim(CfFacet.Fill, Rule(), Dxf: null)).ShouldBe(Loud);
    }

    [Fact]
    public void A_dxf_claim_ignores_a_colour_scale_colour_on_the_same_claim()
    {
        // ScaleFill is §5.8's member and nothing else. A winning fill claim that names a dxf takes
        // the dxf's colour — the two are exclusive by construction (CfEvaluator sets one or the
        // other), and a claim carrying both must not silently prefer the scale's.
        DxfRecord dxf = Dxf() with { Fill = new Fill.Pattern(PatternType.Solid, Rgba.Black, Rgba.White) };
        var claim = new CfFacetClaim(CfFacet.Fill, Rule(), dxf, Rgba.FromRgb(0xF8, 0x69, 0x6B));

        Compose(claim).Fill.ShouldBe(Rgba.Black);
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
        CfComposition.Base(Styles(), styleIndex: 4096).ShouldBe(SchemaDefault);
    }

    [Fact]
    public void The_base_of_a_style_whose_three_table_ids_address_nothing_is_the_schema_default_too()
    {
        // One level down from the test above, and the arm a real file reaches without an
        // out-of-range `@s`: the style index resolves and its `@fontId`, `@fillId` and `@borderId`
        // each name a record the workbook's tables do not have. FS-01's own resolvers answer for
        // the font and the border; the fills table has no resolver, so `Base` guards that index
        // itself, and it is the one of the three this front owns. The tables below each hold one
        // LOUD record at slot 0, so a read that fell back to slot 0 rather than to the group's
        // "states nothing" default fails here rather than agreeing by coincidence.
        CfComposition.Base(LoudSlotZero(Format(fontId: 7, fillId: 7, borderId: 7)), styleIndex: 0)
            .ShouldBe(SchemaDefault);

        // …and the negative direction, which is what an `@fillId="-1"` parses to and which an
        // unguarded `styles.Fills[id]` would throw on rather than degrade.
        CfComposition.Base(LoudSlotZero(Format(fontId: -1, fillId: -1, borderId: -1)), styleIndex: 0)
            .ShouldBe(SchemaDefault);
    }

    [Fact]
    public void Every_facet_contested_at_once_still_takes_its_own_first_claim()
    {
        // The eleven contests run together rather than one at a time, because `Compose` settles
        // first-claim-wins through a bit mask — `1 << (int)claim.Facet` — and a mask is only a set
        // while every facet owns a bit no other facet owns. Two facets sharing one would make the
        // second one's WINNING claim look already-applied and skip it, and no single-facet case can
        // see that: each of those only ever lights one bit. Here all eleven are lit, and every
        // facet is claimed twice.
        List<CfFacetClaim> claims =
        [
            .. Claims().Select(static claim => new CfFacetClaim(claim.Facet, Rule(), claim.Dxf)),
            .. Losers().Select(static loser => new CfFacetClaim(loser.Facet, Rule(), loser.Dxf)),
        ];

        Compose(claims).ShouldBe(new CfCellFormat(
            Bold: false,
            Italic: false,
            Strike: false,
            UnderlineKind.SingleAccounting,
            Rgba.FromRgb(0x70, 0x30, 0xA0),
            Rgba.FromRgb(0x70, 0x30, 0xA0),
            ClaimedEdge,
            ClaimedEdge,
            ClaimedEdge,
            ClaimedEdge,
            "0%"));
    }

    [Fact]
    public void Every_facet_owns_a_mask_bit_no_other_facet_owns()
    {
        // The same claim as the test above, stated over the enum rather than over one composition,
        // because that is where it can be broken without touching §6: `1 << n` masks n to its low
        // five bits, so a facet given an explicit value of 32 or more would silently share a bit
        // with the one numbered 32 lower. Eleven contiguous facets fit; the day a twelfth arrives
        // this says whether it still does.
        CfFacet[] facets = Enum.GetValues<CfFacet>();

        foreach (CfFacet facet in facets)
        {
            ((int)facet).ShouldBeGreaterThanOrEqualTo(0, facet.ToString());
            ((int)facet).ShouldBeLessThan(32, facet.ToString());
        }

        facets.Select(static facet => 1 << (int)facet).ShouldBeUnique();
    }

    [Fact]
    public void A_claim_naming_a_facet_FS_04_6_does_not_have_is_refused_rather_than_composed()
    {
        // Step 3's `_ =>` arm. Unreachable from an evaluated sheet — CfDxfFacets.Of only ever
        // yields the eleven — and reachable by a caller building a claim, where a refusal is the
        // honest answer: quietly returning the base would let a facet added to CfFacet without a
        // case beside it compose as "no claim" for as long as nobody noticed.
        var claim = new CfFacetClaim((CfFacet)Enum.GetValues<CfFacet>().Length, Rule(), DxfRecord.None);

        Should.Throw<ArgumentOutOfRangeException>(() => Compose(claim));
    }

    [Fact]
    public void Compose_refuses_a_null_argument_rather_than_composing_over_nothing()
    {
        Should.Throw<ArgumentNullException>(() => CfComposition.Compose(null!, Loud, Styles()));
        Should.Throw<ArgumentNullException>(() => CfComposition.Compose(CfResolvedFacets.None, null!, Styles()));
        Should.Throw<ArgumentNullException>(() => CfComposition.Compose(CfResolvedFacets.None, Loud, null!));
        Should.Throw<ArgumentNullException>(() => CfComposition.Base(null!, 0));
        Should.Throw<ArgumentNullException>(() => CfComposition.SolidOf(null!));
    }

    /// <summary>
    /// One claim per facet: the dxf that states it, and what <see cref="Loud"/> becomes under it.
    /// </summary>
    private static IReadOnlyList<(CfFacet Facet, DxfRecord Dxf, CfCellFormat Expected)> Claims()
    {
        BorderEdge claimed = ClaimedEdge;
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

    /// <summary>
    /// A second claim per facet, every value different from <see cref="Claims"/>'s and from
    /// <see cref="Loud"/>'s — the loser of each contest, so a winner that was skipped shows up as
    /// either this value or the base and never as the expected one.
    /// </summary>
    private static IReadOnlyList<(CfFacet Facet, DxfRecord Dxf)> Losers()
    {
        var edge = new BorderEdge(BorderStyle.Dashed, Rgba.FromRgb(0x00, 0xFF, 0xFF));
        var colour = Rgba.FromRgb(0x0A, 0x0B, 0x0C);

        return
        [
            (CfFacet.FontBold, WithFont(DxfFont.None with { Bold = true })),
            (CfFacet.FontItalic, WithFont(DxfFont.None with { Italic = true })),
            (CfFacet.FontStrike, WithFont(DxfFont.None with { Strike = true })),
            (CfFacet.FontUnderline, WithFont(DxfFont.None with { Underline = UnderlineKind.Single })),
            (CfFacet.FontColor, WithFont(DxfFont.None with { Color = colour })),
            (CfFacet.Fill, Dxf() with { Fill = new Fill.Pattern(PatternType.Solid, colour, Rgba.White) }),
            (CfFacet.BorderLeft, WithBorder(DxfBorder.None with { Left = edge })),
            (CfFacet.BorderRight, WithBorder(DxfBorder.None with { Right = edge })),
            (CfFacet.BorderTop, WithBorder(DxfBorder.None with { Top = edge })),
            (CfFacet.BorderBottom, WithBorder(DxfBorder.None with { Bottom = edge })),
            (CfFacet.NumberFormat, Dxf() with { NumberFormat = new DxfNumberFormat(Id: null, Code: "#,##0") }),
        ];
    }

    /// <summary>The edge every winning border claim of <see cref="Claims"/> states.</summary>
    private static BorderEdge ClaimedEdge => new(BorderStyle.Hair, Rgba.FromRgb(0xFF, 0x00, 0x00));

    private static DxfRecord Dxf() => DxfRecord.None;

    private static DxfRecord WithFont(DxfFont font) => DxfRecord.None with { Font = font };

    private static DxfRecord WithBorder(DxfBorder border) => DxfRecord.None with { Border = border };

    /// <summary>An <c>xf</c> naming a font, a fill and a border, and <c>General</c>.</summary>
    private static CellFormat Format(int fontId, int fillId, int borderId) => new(
        NumberFormatId: 0,
        fontId,
        fillId,
        borderId,
        CellAlignment.Default,
        CellProtection.Default,
        StyleXfId: null);

    /// <summary>
    /// A style table holding <paramref name="format"/> and, at slot 0 of each of the three
    /// sibling tables, a record that states something — so a resolution that clamped an
    /// out-of-range id to the first record is distinguishable from one that answered with the
    /// group's default.
    /// </summary>
    private static StyleTable LoudSlotZero(CellFormat format) => new(
        cellFormats: [format],
        namedFormats: [],
        namedStyles: [],
        numberFormats: new Dictionary<int, string>(),
        fonts: [FontRecord.Default with { Bold = true, Color = Rgba.White }],
        fills: [new Fill.Pattern(PatternType.Solid, Rgba.Black, Rgba.White)],
        borders:
        [
            new BorderRecord(
                ClaimedEdge, ClaimedEdge, ClaimedEdge, ClaimedEdge, BorderEdge.None, DiagonalUp: false, DiagonalDown: false),
        ],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);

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
        Compose(new CfFacetClaim(facet, Rule(), dxf));

    private static CfCellFormat Compose(CfFacetClaim claim) =>
        CfComposition.Compose(
            new CfResolvedFacets([claim.Rule], [claim], DataBar: null, Icon: null, SuppressTextOps: false),
            Loud,
            Styles());

    private static CfCellFormat Compose(IReadOnlyList<CfFacetClaim> claims) =>
        CfComposition.Compose(
            new CfResolvedFacets(
                [.. claims.Select(static claim => claim.Rule)],
                claims,
                DataBar: null,
                Icon: null,
                SuppressTextOps: false),
            Loud,
            Styles());
}
