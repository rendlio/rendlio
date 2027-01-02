using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.ShapeTextMarkup;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §7's decisions that are read off the markup alone — <see cref="TextOrientation"/> and
/// <see cref="ShapeTextRules"/> — at the edges no committed workbook holds.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the model is built here.</b> <c>LAY/textbox-rich</c>, <c>LAY/shape-rotation</c> and
/// <c>LAY/group-shapes</c> hold one body per arm of §7 that Excel's own UI writes, and every one of
/// them is schema-valid. What they cannot hold without becoming a table of edge cases is the rest of
/// each vocabulary — the fifteen underline tokens FS-06 §8 has no row for, the autonumber schemes
/// this module does not write, the flips the rig never measured beside a rotation — and those are
/// the rows below.
/// </para>
/// <para>
/// <b>Every reading that goes past what FS-19 states is named by its OPEN row</b> (OPEN-42, 43, 45,
/// 46, 47, 48, 52, 53), so a rig measurement that settles one of them lands on the assertion that pins
/// the reading it replaces.
/// </para>
/// </remarks>
public sealed class ShapeTextRulesTests
{
    private const long Quarter = TextOrientation.QuarterTurn;
    private const long Half = TextOrientation.HalfTurn;

    /// <summary>
    /// FS-19 §3's flip-then-rotate for one level, as the turn a text body takes and the mirror it
    /// drops — the three matrices record §3.10 measured, and the two §7.5 composes from them.
    /// </summary>
    /// <remarks>
    /// The first three non-trivial rows are measured: <c>flipH</c> leaves the text at the identity,
    /// <c>flipV</c> turns it 180° (<c>[-1 0 0 -1]</c>), and <c>flipH</c> with <c>rot="5400000"</c>
    /// turns it 90° clockwise. Both flips together is <c>R(180°)</c> outright, so it carries no mirror
    /// at all; <c>flipV</c> beside a rotation is OPEN-43's reading.
    /// </remarks>
    [Theory]
    [InlineData(false, false, 0L, 0L, false)]
    [InlineData(true, false, 0L, 0L, true)]
    [InlineData(false, true, 0L, Half, true)]
    [InlineData(true, false, Quarter, Quarter, true)]
    [InlineData(true, true, 0L, Half, false)]
    [InlineData(false, true, Quarter, Quarter + Half, true)]
    [InlineData(false, false, -Quarter, Quarter + Half, false)]
    public void One_levels_flip_and_rotation_is_a_turn_and_whether_it_mirrors(
        bool flipH,
        bool flipV,
        long rotation,
        long angle,
        bool mirrored)
    {
        var turn = TextOrientation.Of(flipH, flipV, rotation);

        turn.Angle.ShouldBe(angle);
        turn.Mirrored.ShouldBe(mirrored);
    }

    /// <summary>
    /// A mirroring outer level reverses the turn of the level inside it — <c>Fh·R(b) = R(−b)·Fh</c>
    /// — which is how a member's 90° reads under a <c>flipH</c> group (OPEN-43).
    /// </summary>
    [Fact]
    public void A_flipped_group_reverses_its_members_turn_and_two_mirrors_cancel()
    {
        var group = TextOrientation.Of(flipH: true, flipV: false, 0);
        var member = TextOrientation.Of(flipH: false, flipV: false, Quarter);

        TextOrientation chain = group.Then(member);
        chain.Angle.ShouldBe(3 * Quarter, "the member's quarter turn clockwise is counter-clockwise in a mirrored group");
        chain.Mirrored.ShouldBeTrue();

        // The control: the same member under a group that does not mirror keeps its own turn.
        TextOrientation.Of(false, false, Quarter).Then(member).Angle.ShouldBe(Half);

        // And a flipped member inside a flipped group is not mirrored at all.
        group.Then(TextOrientation.Of(flipH: true, flipV: false, 0)).Mirrored.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0L, 0L)]
    [InlineData(TextOrientation.FullTurn, 0L)]
    [InlineData(-1L, TextOrientation.FullTurn - 1)]
    [InlineData((2 * TextOrientation.FullTurn) + 5, 5L)]
    [InlineData(-Half, Half)]
    public void An_angle_normalises_into_one_turn(long angle, long normalised) =>
        TextOrientation.Normalised(angle).ShouldBe(normalised);

    /// <summary>
    /// FS-19 §7.5's net turn: the chain's, plus <c>a:bodyPr/@rot</c>, plus <c>@vert</c>'s quarter
    /// turns — with <c>@upright</c> cancelling the chain's turn and the body's own <c>@rot</c> together
    /// (ECMA-376 §21.1.2.1.1) and leaving <c>@vert</c>'s (OPEN-42).
    /// </summary>
    /// <remarks>
    /// The third and fourth rows are §21.1.2.1.1's own example, in a turned shape and in a level one:
    /// <c>upright="1" rot="5400000"</c> "appears as though no transform has been applied to it". The
    /// fifth is the half the standard does not state.
    /// </remarks>
    [Theory]
    [InlineData(Quarter, null, null, null, Quarter)]
    [InlineData(Quarter, true, null, null, 0L)]
    [InlineData(Quarter, true, (int)Quarter, null, 0L)]
    [InlineData(0L, true, (int)Quarter, null, 0L)]
    [InlineData(Quarter, true, (int)Quarter, TextVertical.Vertical, Quarter)]
    [InlineData(Quarter, false, (int)Quarter, null, Half)]
    [InlineData(0L, null, (int)Quarter, null, Quarter)]
    [InlineData(0L, null, null, TextVertical.Vertical, Quarter)]
    [InlineData(0L, null, null, TextVertical.Vertical270, 3 * Quarter)]
    [InlineData(0L, null, null, TextVertical.WordArtVertical, 0L)]
    [InlineData(0L, null, null, TextVertical.EastAsianVertical, Quarter)]
    [InlineData(0L, null, null, TextVertical.MongolianVertical, Quarter)]
    [InlineData(0L, null, null, TextVertical.WordArtVerticalRightToLeft, Quarter)]
    [InlineData(Quarter, null, null, TextVertical.Vertical270, 0L)]
    public void A_bodys_net_turn_sums_the_chain_its_own_rotation_and_its_vertical_type(
        long chain,
        bool? upright,
        int? rotation,
        TextVertical? vertical,
        long net)
    {
        BodyProperties properties = BodyProperties.Default with
        {
            Upright = upright,
            Rotation = rotation,
            Vertical = vertical,
        };

        ShapeTextRules.NetAngle(properties, new TextOrientation(chain, Mirrored: false)).ShouldBe(net);
    }

    /// <summary>
    /// FS-19 §7.5's own case: <c>vert270</c> inside a shape at <c>rot="5400000"</c> nets to a whole
    /// turn and is drawn level — which a matrix product of the two would reach only to a rounding.
    /// </summary>
    [Fact]
    public void Vert270_in_a_shape_turned_a_quarter_nets_to_exactly_zero()
    {
        BodyProperties vert270 = BodyProperties.Default with { Vertical = TextVertical.Vertical270 };
        var chain = TextOrientation.Of(flipH: false, flipV: false, Quarter);

        long net = ShapeTextRules.NetAngle(vert270, chain);

        net.ShouldBe(0L);
    }

    /// <summary>
    /// §7.4's <c>clipRect</c> is given wherever the text rectangle stands level or upright on the page: the chain
    /// and the body's own <c>@rot</c> turn it, together, and an upright body's is not turned at all.
    /// </summary>
    [Theory]
    [InlineData(0L, null, false, true)]
    [InlineData(Quarter, null, false, true)]
    [InlineData(Half, null, false, true)]
    [InlineData(Quarter / 3, null, false, false)]
    [InlineData(0L, (int)Quarter, false, true)]
    [InlineData(0L, (int)(Quarter / 3), false, false)]
    [InlineData(Quarter / 3, (int)(Quarter / 3 * 2), false, true)]
    [InlineData(Quarter / 3, (int)(Quarter / 3), true, true)]
    public void A_text_rectangle_at_a_quarter_turn_clips_exactly(long chain, int? own, bool upright, bool exact) =>
        ShapeTextRules.ClipsExactly(
                BodyProperties.Default with { Upright = upright, Rotation = own },
                new TextOrientation(chain, Mirrored: false))
            .ShouldBe(exact);

    [Theory]
    [InlineData(TextOverflow.Clip, null, true)]
    [InlineData(TextOverflow.Ellipsis, null, true)]
    [InlineData(null, TextOverflow.Clip, true)]
    [InlineData(TextOverflow.Overflow, TextOverflow.Overflow, false)]
    [InlineData(null, null, false)]
    public void A_body_asks_for_a_clip_on_either_axis(TextOverflow? vertical, TextOverflow? horizontal, bool asks) =>
        ShapeTextRules.AsksForClip(BodyProperties.Default with
        {
            VerticalOverflow = vertical,
            HorizontalOverflow = horizontal,
        }).ShouldBe(asks);

    /// <summary>
    /// §7: an empty body draws nothing — read as "no run carries a character" — and a run of spaces
    /// is characters.
    /// </summary>
    [Fact]
    public void A_body_draws_when_a_run_or_a_cached_field_carries_a_character_and_spaces_count()
    {
        ShapeTextRules.Draws(null).ShouldBeFalse();
        ShapeTextRules.Draws(Body()).ShouldBeFalse("no paragraph at all");
        ShapeTextRules.Draws(Body(Paragraph(null))).ShouldBeFalse("one paragraph holding no run");
        ShapeTextRules.Draws(Body(Paragraph(null, new TextRun.Break(null), new TextRun.Break(null))))
            .ShouldBeFalse("a paragraph of nothing but a:br is height and no character");
        ShapeTextRules.Draws(Body(Paragraph(null, Run(string.Empty)))).ShouldBeFalse();
        ShapeTextRules.Draws(Body(Paragraph(null, new TextRun.Field("TxLink", null, null))))
            .ShouldBeFalse("§7.3: a field with no cached text draws nothing");

        ShapeTextRules.Draws(Body(Paragraph(null, Run("   ")))).ShouldBeTrue("spaces have no ink and are still text");
        ShapeTextRules.Draws(Body(Paragraph(null, new TextRun.Field("TxLink", "42", null)))).ShouldBeTrue();
    }

    /// <summary>
    /// §7.3's colour ladder — run fill, then <c>a:fontRef</c>, then black (OPEN-13 resolved) — with a
    /// placeholder stepping past its rung rather than being painted as its carrier value.
    /// </summary>
    [Fact]
    public void The_colour_ladder_steps_past_a_rung_that_names_no_colour()
    {
        var own = ShapeColor.Of(new Rgba(0x112233FFu));
        var referenced = ShapeColor.Of(new Rgba(0xFFFFFFFFu));
        var placeholder = ShapeColor.Placeholder([]);

        ShapeTextRules.Colour(Properties(color: own), referenced).ShouldBe(own);
        ShapeTextRules.Colour(Properties(color: placeholder), referenced).ShouldBe(referenced);
        ShapeTextRules.Colour(null, referenced).ShouldBe(referenced);
        ShapeTextRules.Colour(null, placeholder).ShouldBeNull("black, the ladder's last rung");
        ShapeTextRules.Colour(null, null).ShouldBeNull();
    }

    /// <summary>
    /// An absent <c>@startAt</c> is 1, so paragraphs that state it and paragraphs that do not are one list; 3 is
    /// another (measured: 1, 2, 3, 3, 4, 1).
    /// </summary>
    [Fact]
    public void An_absent_start_and_a_stated_one_are_the_same_list()
    {
        int?[] starts = [null, 1, null, 3, 3, 1];

        ShapeTextRules.Bullets(Body(
            [
                .. starts.Select(static start => Paragraph(
                    ParagraphProperties.Inherited with { Bullet = new TextBullet.AutoNumber("arabicPeriod", start) },
                    Run("item"))),
            ]))
            .Select(static bullet => bullet!.Value.Text)
            .ShouldBe(["1.", "2.", "3.", "3.", "4.", "1."]);
    }

    /// <summary>
    /// Each level counts for itself (ECMA-376 §21.1.2.4.1, and Excel): a deeper list does not interrupt the
    /// one around it, a paragraph further out ends every list deeper than itself, and another scheme or start
    /// begins a list of its own.
    /// </summary>
    [Fact]
    public void Each_level_of_a_list_counts_for_itself()
    {
        static ParagraphProperties At(int level, string scheme = "arabicPeriod", int? start = null) =>
            ParagraphProperties.Inherited with { Level = level, Bullet = new TextBullet.AutoNumber(scheme, start) };

        Texts(At(0), At(1), At(0)).ShouldBe(["1.", "1.", "2."], "the standard's own example");
        Texts(At(0), At(1), At(1), At(2), At(1), At(0), At(1)).ShouldBe(["1.", "1.", "2.", "1.", "3.", "2.", "1."]);
        Texts(At(0), At(0, "alphaLcParenR"), At(0)).ShouldBe(["1.", "a)", "1."]);
        Texts(At(0, start: 4), At(0, start: 4), At(0, start: 7)).ShouldBe(["4.", "5.", "7."]);

        static IEnumerable<string?> Texts(params ParagraphProperties[] paragraphs) =>
            ShapeTextRules.Bullets(Body([.. paragraphs.Select(static at => Paragraph(at, Run("x")))]))
                .Select(static bullet => bullet?.Text);
    }

    /// <summary>
    /// <c>@u</c> on FS-06 §8's table: <c>sng</c> and <c>dbl</c> are its own, every other
    /// <c>ST_TextUnderlineType</c> token is its single rule and approximated (OPEN-45), and a token
    /// outside the type draws nothing.
    /// </summary>
    [Theory]
    [InlineData("sng", UnderlineKind.Single, false)]
    [InlineData("dbl", UnderlineKind.Double, false)]
    [InlineData("none", UnderlineKind.None, false)]
    [InlineData(null, UnderlineKind.None, false)]
    [InlineData("words", UnderlineKind.Single, true)]
    [InlineData("heavy", UnderlineKind.Single, true)]
    [InlineData("dotted", UnderlineKind.Single, true)]
    [InlineData("dottedHeavy", UnderlineKind.Single, true)]
    [InlineData("dash", UnderlineKind.Single, true)]
    [InlineData("dashHeavy", UnderlineKind.Single, true)]
    [InlineData("dashLong", UnderlineKind.Single, true)]
    [InlineData("dashLongHeavy", UnderlineKind.Single, true)]
    [InlineData("dotDash", UnderlineKind.Single, true)]
    [InlineData("dotDashHeavy", UnderlineKind.Single, true)]
    [InlineData("dotDotDash", UnderlineKind.Single, true)]
    [InlineData("dotDotDashHeavy", UnderlineKind.Single, true)]
    [InlineData("wavy", UnderlineKind.Single, true)]
    [InlineData("wavyHeavy", UnderlineKind.Single, true)]
    [InlineData("wavyDbl", UnderlineKind.Single, true)]
    [InlineData("single", UnderlineKind.None, false)]
    [InlineData("Sng", UnderlineKind.None, false)]
    public void An_underline_token_maps_onto_FS_06s_table(string? token, UnderlineKind kind, bool approximated)
    {
        ShapeTextRules.Underline(token, out bool reached).ShouldBe(kind);
        reached.ShouldBe(approximated);
    }

    [Theory]
    [InlineData("sngStrike", true, false)]
    [InlineData("dblStrike", true, true)]
    [InlineData("noStrike", false, false)]
    [InlineData(null, false, false)]
    public void A_strike_token_maps_onto_FS_06s_single_strike(string? token, bool strikes, bool approximated)
    {
        ShapeTextRules.Strike(token, out bool reached).ShouldBe(strikes);
        reached.ShouldBe(approximated);
    }

    /// <summary>
    /// §7.3's numbering, as Excel counts it: per level, on from paragraph to paragraph as long as the list
    /// goes on. An empty paragraph that carries the same number neither draws nor counts; a paragraph with
    /// another bullet, or none, ends the list, and the next one begins at its own <c>@startAt</c>.
    /// </summary>
    [Fact]
    public void A_bodys_autonumber_counts_on_until_another_bullet_ends_the_list()
    {
        ParagraphProperties numbered = ParagraphProperties.Inherited with
        {
            Bullet = new TextBullet.AutoNumber("arabicPeriod", StartAt: null),
        };

        ParagraphProperties dotted = ParagraphProperties.Inherited with { Bullet = new TextBullet.Character("•") };

        TextBody body = Body(
            Paragraph(numbered, Run("one")),
            Paragraph(numbered, new TextRun.Break(null)),
            Paragraph(numbered, Run("two")),
            Paragraph(dotted, Run("between")),
            Paragraph(numbered, Run("one again")),
            Paragraph(ParagraphProperties.Inherited with { Bullet = TextBullet.Nothing }, Run("none")),
            Paragraph(ParagraphProperties.Inherited with { Bullet = new TextBullet.Character(null) }, Run("no char")),
            Paragraph(numbered, Run("and again")));

        ShapeTextRules.Bullets(body).Select(static bullet => bullet?.Text)
            .ShouldBe(["1.", null, "2.", "•", "1.", null, null, "1."]);

        // @startAt is where the count begins, and it begins again in the next body.
        TextBody started = Body(
            Paragraph(ParagraphProperties.Inherited with { Bullet = new TextBullet.AutoNumber("romanUcParenR", 4) }, Run("a")),
            Paragraph(ParagraphProperties.Inherited with { Bullet = new TextBullet.AutoNumber("romanUcParenR", 4) }, Run("b")));

        ShapeTextRules.Bullets(started).Select(static bullet => bullet?.Text).ShouldBe(["IV)", "V)"]);

        // A @startAt past the schema's range is admitted by the reader, and the count it starts runs
        // past int's top without wrapping into a number: no number, and a bullet still drawn.
        ParagraphProperties huge = ParagraphProperties.Inherited with
        {
            Bullet = new TextBullet.AutoNumber("arabicPlain", int.MaxValue),
        };

        ShapeTextRules.Bullets(Body(Paragraph(huge, Run("a")), Paragraph(huge, Run("b"))))
            .ShouldBe([new ParagraphBullet(null), new ParagraphBullet(null)]);
    }

    /// <summary>
    /// The letters at the ceiling: 32767 is §21.1.2.4.1's rule run to <c>ST_TextBulletStartAtNum</c>'s
    /// end — 1260 whole passes of the alphabet and 7 into the next, so <c>g</c>, 1261 times — and the
    /// longest bullet the letters can ask for.
    /// </summary>
    [Fact]
    public void The_letters_at_the_ceiling_are_the_longest_a_bullet_can_be()
    {
        string letters = ShapeTextRules.Numeral("alphaLcPlain", ShapeTextRules.MaxNumber).ShouldNotBeNull();

        letters.Length.ShouldBe(1261);
        letters.ShouldAllBe(static letter => letter == 'g');
    }

    /// <summary>
    /// The schemes whose names state their whole rendering, over the range each numeral system has
    /// a spelling for — and nothing for the rest (OPEN-46).
    /// </summary>
    /// <remarks>
    /// The letters past 26 are ECMA-376 Part 1's own rule rather than a reading: §21.1.2.4.1 and
    /// §20.1.10.63 both give "27 … 'aa'" and "53 … 'aaa'", and those two numbers are rows here. The
    /// ceiling is <c>ST_TextBulletStartAtNum</c>'s maximum, 32767, which also bounds the letters.
    /// </remarks>
    [Theory]
    [InlineData("arabicPlain", 0, "0")]
    [InlineData("arabicPeriod", 3, "3.")]
    [InlineData("arabicParenR", 3, "3)")]
    [InlineData("arabicParenBoth", 12, "(12)")]
    [InlineData("alphaLcPeriod", 1, "a.")]
    [InlineData("alphaUcParenR", 26, "Z)")]
    [InlineData("alphaLcParenBoth", 2, "(b)")]
    [InlineData("alphaLcPeriod", 27, "aa.")]
    [InlineData("alphaLcPlain", 28, "bb")]
    [InlineData("alphaUcParenR", 52, "ZZ)")]
    [InlineData("alphaUcParenR", 53, "AAA)")]
    [InlineData("romanUcPeriod", 1994, "MCMXCIV.")]
    [InlineData("romanLcParenBoth", 4, "(iv)")]
    [InlineData("romanUcParenR", 3999, "MMMCMXCIX)")]
    [InlineData("arabicPlain", ShapeTextRules.MaxNumber, "32767")]
    [InlineData("arabicPlain", ShapeTextRules.MaxNumber + 1, null)]
    [InlineData("alphaLcPlain", ShapeTextRules.MaxNumber + 1, null)]
    [InlineData("arabicPeriod", -1, null)]
    [InlineData("alphaUcPeriod", 0, null)]
    [InlineData("romanUcPeriod", 0, null)]
    [InlineData("romanUcPeriod", 4000, null)]
    [InlineData("arabicDbPeriod", 1, null)]
    [InlineData("arabic1Minus", 1, null)]
    [InlineData("circleNumDbPlain", 1, null)]
    [InlineData("ea1ChsPeriod", 1, null)]
    [InlineData("thaiNumPeriod", 1, null)]
    [InlineData("hebrew2Minus", 1, null)]
    [InlineData(null, 1, null)]
    public void An_autonumber_is_written_in_the_schemes_it_names_and_no_others(string? scheme, int number, string? text) =>
        ShapeTextRules.Numeral(scheme, number).ShouldBe(text);

    /// <summary>
    /// Every §7 rule the markup fires, one body per rule, each beside a control that differs from it
    /// by the one attribute.
    /// </summary>
    [Fact]
    public void Each_rule_fires_on_the_attribute_that_names_it_and_not_on_its_control()
    {
        Rules(Body(Paragraph(Aligned(TextAlignment.Justify), Run("x")))).ShouldBe([ShapeTextRule.Justified]);
        Rules(Body(Paragraph(Aligned(TextAlignment.Distributed), Run("x")))).ShouldBe([ShapeTextRule.Justified]);
        Rules(Body(Paragraph(Aligned(TextAlignment.Right), Run("x")))).ShouldBeEmpty();

        Rules(Body(Paragraph(Bulleted(new TextBullet.Character("•")), Run("x"))))
            .ShouldBeEmpty("a bullet in its paragraph's own font, colour and size is Excel's");
        Rules(Body(Paragraph(Bulleted(new TextBullet.AutoNumber("arabicPeriod", null)), Run("x")))).ShouldBeEmpty();
        Rules(Body(Paragraph(Bulleted(new TextBullet.Character("•")) with { BulletHasOwnLook = true }, Run("x"))))
            .ShouldBe([ShapeTextRule.Bullet]);
        Rules(Body(Paragraph(Bulleted(new TextBullet.AutoNumber("circleNumDbPlain", null)), Run("x"))))
            .ShouldBe([ShapeTextRule.BulletUnnumbered]);
        Rules(Body(Paragraph(Bulleted(TextBullet.Nothing), Run("x")))).ShouldBeEmpty();

        Rules(Body(Paragraph(null, Run("x", Properties(underline: "wavy"))))).ShouldBe([ShapeTextRule.Decoration]);
        Rules(Body(Paragraph(null, Run("x", Properties(strike: "dblStrike"))))).ShouldBe([ShapeTextRule.Decoration]);
        Rules(Body(Paragraph(null, Run("x", Properties(underline: "sng", strike: "sngStrike"))))).ShouldBeEmpty();

        ShapeColor dropped = new(new Rgba(0x336699FFu), IsPlaceholder: false, [], ["satMod"]);
        Rules(Body(Paragraph(null, Run("x", Properties(color: dropped))))).ShouldBe([ShapeTextRule.ColorTransform]);
        Rules(Body(Paragraph(null, Run("x"))), fontColour: dropped).ShouldBe(
            [ShapeTextRule.ColorTransform],
            "the fontRef rung is the run's colour when the run states none");

        BodyProperties ellipsis = BodyProperties.Default with { VerticalOverflow = TextOverflow.Ellipsis };
        Rules(Body(ellipsis, Paragraph(null, Run("x")))).ShouldBe([ShapeTextRule.Ellipsis]);

        BodyProperties clip = BodyProperties.Default with { VerticalOverflow = TextOverflow.Clip };
        Rules(Body(clip, Paragraph(null, Run("x")))).ShouldBeEmpty("a level body is clipped exactly");
        Rules(Body(clip, Paragraph(null, Run("x"))), exactClip: false).ShouldBe([ShapeTextRule.TurnedClip]);
        Rules(Body(ellipsis, Paragraph(null, Run("x"))), exactClip: false)
            .ShouldBe([ShapeTextRule.Ellipsis, ShapeTextRule.TurnedClip]);

        foreach (TextVertical script in new[]
        {
            TextVertical.EastAsianVertical,
            TextVertical.MongolianVertical,
            TextVertical.WordArtVerticalRightToLeft,
        })
        {
            Rules(Body(BodyProperties.Default with { Vertical = script }, Paragraph(null, Run("x"))))
                .ShouldBe([ShapeTextRule.VerticalScript], script.ToString());
        }

        Rules(Body(BodyProperties.Default with { Vertical = TextVertical.Vertical }, Paragraph(null, Run("x"))))
            .ShouldBeEmpty();
    }

    /// <summary>
    /// §7.7: every warp of the standard is followed and owes no entry, and neither do the effects of a run that have a
    /// rule. What is left is a name the standard does not have, a vertical text along a path, the body's 3-D, and a run's
    /// other effects.
    /// </summary>
    [Fact]
    public void Looks_of_a_text_fire_their_rule_where_they_have_none()
    {
        static BodyProperties Warped(string name, TextVertical? vertical = null) =>
            BodyProperties.Default with { Warp = new ShapeGeometry.Preset(name, []), Vertical = vertical };
        static IEnumerable<ShapeTextRule> Of(BodyProperties body, TextRunProperties? run = null) =>
            Rules(Body(body, Paragraph(null, Run("x", run))));

        Of(Warped("textWave1")).ShouldBeEmpty();
        Of(Warped("textPlain")).ShouldBeEmpty();
        Of(Warped(ShapeTextRules.NoWarp)).ShouldBeEmpty("textNoShape: the text should not be warped (ECMA-376 §20.1.10.76)");
        Of(Warped("textOfMyOwn")).ShouldBe([ShapeTextRule.TextEffects]);
        Of(Warped("textArchUp")).ShouldBeEmpty();
        Of(Warped("textArchUp", TextVertical.Vertical)).ShouldBe([ShapeTextRule.TextEffects]);
        Of(BodyProperties.Default with { HasThreeD = true }).ShouldBe([ShapeTextRule.TextEffects]);

        TextRunProperties plain = TextRunProperties.Inherited;
        Of(BodyProperties.Default, plain with { Effects = ShapeEffects.None with { SoftEdge = 1 } }).ShouldBeEmpty();
        Of(BodyProperties.Default, plain with { Effects = ShapeEffects.None with { HasOtherEffect = true } })
            .ShouldBe([ShapeTextRule.TextEffects]);
    }

    /// <summary>
    /// §7.7: in an envelope a turned text is a level one and a stacked one stands in columns, as Excel prints them, and nothing
    /// is cut: §7.5's and §7.4's entries would say what is not so. East Asian and Mongolian text keeps its entry, as Excel
    /// lays its letters on their side there too. Along a path there is no bullet and no line is left out.
    /// </summary>
    [Fact]
    public void A_warped_text_owes_no_entry_for_what_its_warp_does_not_do()
    {
        static BodyProperties Warped(string name, TextVertical? vertical = null) => BodyProperties.Default with
        {
            Warp = new ShapeGeometry.Preset(name, []),
            Vertical = vertical,
            VerticalOverflow = TextOverflow.Ellipsis,
            HorizontalOverflow = TextOverflow.Clip,
        };
        static IEnumerable<ShapeTextRule> Of(BodyProperties body) => ShapeTextRules.Rules(
            Body(body, Paragraph(ParagraphProperties.Inherited with { Bullet = new TextBullet.AutoNumber("none", null) }, Run("x"))),
            exactClip: false,
            fontColour: null);

        Of(Warped("textWave1", TextVertical.Vertical)).ShouldBe([ShapeTextRule.BulletUnnumbered, ShapeTextRule.Ellipsis]);
        Of(Warped("textWave1", TextVertical.EastAsianVertical)).ShouldBe(
            [ShapeTextRule.BulletUnnumbered, ShapeTextRule.Ellipsis, ShapeTextRule.VerticalScript]);
        Of(Warped("textWave1", TextVertical.MongolianVertical)).ShouldBe(
            [ShapeTextRule.BulletUnnumbered, ShapeTextRule.Ellipsis, ShapeTextRule.VerticalScript]);
        Of(Warped("textWave1", TextVertical.WordArtVerticalRightToLeft)).ShouldBe([ShapeTextRule.BulletUnnumbered, ShapeTextRule.Ellipsis]);
        Of(Warped("textCircle")).ShouldBeEmpty();
        Of(Warped(ShapeTextRules.NoWarp, TextVertical.EastAsianVertical)).ShouldBe(
            [ShapeTextRule.BulletUnnumbered, ShapeTextRule.Ellipsis, ShapeTextRule.TurnedClip, ShapeTextRule.VerticalScript]);
    }

    /// <summary>
    /// OPEN-52's paint: a picture as the fill, a highlight, an underline's own style on a run that draws one, and a
    /// hyperlink — each beside the control that does not fire. A gradient, a pattern and a line around the letters are
    /// drawn (§7.7), and the two fills that print nothing in Excel are drawn as nothing.
    /// </summary>
    [Fact]
    public void A_run_paint_the_colour_ladder_does_not_draw_fires_its_rule()
    {
        static IEnumerable<ShapeTextRule> Of(TextRunProperties run) => Rules(Body(Paragraph(null, Run("x", run))));
        TextRunProperties plain = TextRunProperties.Inherited;

        Of(plain with { NonSolidFill = "blipFill" }).ShouldBe([ShapeTextRule.RunPaint]);
        Of(plain with { NonSolidFill = "pattFill", Fill = new Model.ShapeFill.Pattern("pct5", null, null) }).ShouldBeEmpty();
        Of(plain with { NonSolidFill = "noFill" }).ShouldBeEmpty("a:noFill is drawn as the standard states it, as no ink");
        Of(plain with { NonSolidFill = "grpFill" }).ShouldBeEmpty("a:grpFill prints no ink in Excel (measured)");
        Of(plain with { Outline = Model.ShapeLine.Empty with { Fill = new Model.ShapeFill.Solid(ShapeColor.Of(Rgba.Black)) } }).ShouldBeEmpty();
        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { HasHighlight = true }))))
            .ShouldBe([ShapeTextRule.RunPaint]);

        Rules(Body(Paragraph(null, Run("x", Properties(underline: "sng") with { HasUnderlineStyle = true }))))
            .ShouldBe([ShapeTextRule.RunPaint]);
        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { HasUnderlineStyle = true }))))
            .ShouldBeEmpty("a run that draws no underline has no underline to style");

        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { HasHyperlink = true }))))
            .ShouldBe([ShapeTextRule.RunPaint], "a link's colour is the application's, which is not drawn");
    }

    /// <summary>
    /// OPEN-52's typography: <c>@cap</c>, <c>@spc</c>, <c>@normalizeH</c> and <c>a:rtl</c>.
    /// </summary>
    [Fact]
    public void Run_typography_fires_on_caps_spacing_heights_and_right_to_left_runs()
    {
        foreach (string capitals in new[] { "small", "all" })
        {
            Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { Capitals = capitals }))))
                .ShouldBe([ShapeTextRule.RunTypography], capitals);
        }

        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { Capitals = "none" })))).ShouldBeEmpty();

        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { CharacterSpacing = 300 }))))
            .ShouldBe([ShapeTextRule.RunTypography]);
        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { CharacterSpacing = -100 }))))
            .ShouldBe([ShapeTextRule.RunTypography]);
        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { CharacterSpacing = 0 })))).ShouldBeEmpty();

        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { NormalizeHeight = true }))))
            .ShouldBe([ShapeTextRule.RunTypography]);
        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { NormalizeHeight = false })))).ShouldBeEmpty();

        // a:rtl's @val is false where omitted, so only a run it turns right to left fires.
        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { RightToLeft = true }))))
            .ShouldBe([ShapeTextRule.RunTypography]);
        Rules(Body(Paragraph(null, Run("x", TextRunProperties.Inherited with { RightToLeft = false })))).ShouldBeEmpty();
    }

    /// <summary>
    /// §7.3's <c>@kern</c>, as measured: text of that size and larger is kerned, the size taken as drawn;
    /// without one, or at 0, no pair is.
    /// </summary>
    [Theory]
    [InlineData(null, 24.0, false)]
    [InlineData(0, 24.0, false)]
    [InlineData(1, 10.0, true)]
    [InlineData(1100, 10.0, false)]
    [InlineData(1200, 12.0, true)]
    [InlineData(1200, 11.0, false)]
    public void Kern_names_the_smallest_size_whose_pairs_are_kerned(int? threshold, double size, bool kerned) =>
        ShapeTextRules.Kerned(TextRunProperties.Inherited with { KerningThreshold = threshold }, size).ShouldBe(kerned);

    /// <summary>
    /// OPEN-53: columns, the standard's "simplistic" line spacing, a font alignment off the common
    /// baseline, a right-to-left paragraph and two line-breaking flags against their defaults — with
    /// one column, <c>base</c>, <c>auto</c>, a left-to-right paragraph and the defaults as the controls.
    /// </summary>
    [Fact]
    public void Layout_properties_fire_on_columns_compatible_spacing_and_a_font_alignment_off_the_baseline()
    {
        Rules(Body(BodyProperties.Default with { Columns = 2 }, Paragraph(null, Run("x"))))
            .ShouldBe([ShapeTextRule.LayoutProperty]);
        Rules(Body(BodyProperties.Default with { Columns = 1 }, Paragraph(null, Run("x")))).ShouldBeEmpty();
        Rules(Body(BodyProperties.Default with { CompatibleLineSpacing = true }, Paragraph(null, Run("x"))))
            .ShouldBe([ShapeTextRule.LayoutProperty]);
        Rules(Body(BodyProperties.Default with { CompatibleLineSpacing = false }, Paragraph(null, Run("x"))))
            .ShouldBeEmpty();

        foreach (string alignment in new[] { "t", "ctr", "b" })
        {
            Rules(Body(Paragraph(ParagraphProperties.Inherited with { FontAlignment = alignment }, Run("x"))))
                .ShouldBe([ShapeTextRule.LayoutProperty], alignment);
        }

        foreach (string alignment in new[] { "base", "auto" })
        {
            Rules(Body(Paragraph(ParagraphProperties.Inherited with { FontAlignment = alignment }, Run("x"))))
                .ShouldBeEmpty(alignment);
        }

        Rules(Body(Paragraph(ParagraphProperties.Inherited with { RightToLeft = true }, Run("x"))))
            .ShouldBe([ShapeTextRule.LayoutProperty]);
        Rules(Body(Paragraph(ParagraphProperties.Inherited with { RightToLeft = false }, Run("x")))).ShouldBeEmpty();

        // The breaker's own rules are the two defaults, so only their opposites fire.
        Rules(Body(Paragraph(ParagraphProperties.Inherited with { EastAsianLineBreak = false }, Run("x"))))
            .ShouldBe([ShapeTextRule.LayoutProperty]);
        Rules(Body(Paragraph(ParagraphProperties.Inherited with { EastAsianLineBreak = true }, Run("x")))).ShouldBeEmpty();
        Rules(Body(Paragraph(ParagraphProperties.Inherited with { HangingPunctuation = true }, Run("x"))))
            .ShouldBe([ShapeTextRule.LayoutProperty]);
        Rules(Body(Paragraph(ParagraphProperties.Inherited with { HangingPunctuation = false }, Run("x")))).ShouldBeEmpty();
    }

    /// <summary>
    /// A rule is about a paragraph that draws text: one of nothing but <c>a:br</c> fires none, however
    /// its own properties read.
    /// </summary>
    [Fact]
    public void A_paragraph_that_draws_nothing_fires_no_rule()
    {
        ParagraphProperties everything = new(
            TextAlignment.Justify,
            MarginLeft: null,
            Indent: null,
            LineSpacing: null,
            SpaceBefore: null,
            SpaceAfter: null,
            new TextBullet.Character("•"));

        Rules(Body(Paragraph(everything, new TextRun.Break(Properties(underline: "wavy"))), Paragraph(null, Run("x"))))
            .ShouldBeEmpty();
    }

    /// <summary>
    /// OPEN-47: a <c>wordArtVert</c> body is drawn as one stack in one font, and Excel begins another where the
    /// body ends, so every such body is reported.
    /// </summary>
    [Fact]
    public void A_stacked_body_is_always_reported() =>
        Rules(Body(BodyProperties.Default with { Vertical = TextVertical.WordArtVertical }, Paragraph(null, Run("AB"))))
            .ShouldBe([ShapeTextRule.Stacked]);

    /// <summary>
    /// The grades and the two codes: §7.5's missing outline is the one <c>unsupported</c> and carries
    /// no W4209, a dropped colour transform carries none either, and every other rule is
    /// <c>approximated</c> with a reading of its own.
    /// </summary>
    [Fact]
    public void Every_rule_has_a_grade_a_sentence_and_a_reading_where_FS_19_gives_it_a_code()
    {
        ShapeTextRule[] rules = Enum.GetValues<ShapeTextRule>();

        foreach (ShapeTextRule rule in rules)
        {
            FeatureStatus expected = rule switch
            {
                ShapeTextRule.None => FeatureStatus.Rendered,
                _ => FeatureStatus.Approximated,
            };

            ShapeTextRules.StatusOf(rule).ShouldBe(expected, rule.ToString());
            ShapeTextRules.Sentence(rule).ShouldNotBeNullOrWhiteSpace(rule.ToString());

            if (rule is ShapeTextRule.ColorTransform or ShapeTextRule.None)
            {
                ShapeTextRules.Reading(rule).ShouldBeNull(rule.ToString());
            }
            else
            {
                ShapeTextRules.Reading(rule).ShouldNotBeNullOrWhiteSpace(rule.ToString());
            }
        }

        // One fixed sentence per rule — FS-09 §6 keeps the first detail per (id, status), so two rules
        // sharing a sentence would make the report unable to say which one fired.
        rules.Select(ShapeTextRules.Sentence).Distinct(StringComparer.Ordinal).Count().ShouldBe(rules.Length);
    }

    private static List<ShapeTextRule> Rules(TextBody body, bool exactClip = true, ShapeColor? fontColour = null) =>
        [.. ShapeTextRules.Rules(body, exactClip, fontColour)];

    private static ParagraphProperties Aligned(TextAlignment alignment) =>
        ParagraphProperties.Inherited with { Alignment = alignment };

    private static ParagraphProperties Bulleted(TextBullet bullet) =>
        ParagraphProperties.Inherited with { Bullet = bullet };
}
