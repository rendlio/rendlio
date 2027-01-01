using System.Reflection;

namespace Rendlio.Model.Tests;

/// <summary>
/// FS-19 §1's record set as a published contract: the closed hierarchies, the value equality the
/// list-valued records hand-write, the <c>phClr</c> substitution FS-19 §4 states, and the nullable
/// members that keep "the file stated nothing" apart from "the file stated the default".
/// </summary>
/// <remarks>
/// <b>Why equality is a contract here and not an implementation detail.</b> FS-19 §12 states
/// determinism over the model, and a consumer asking "did these two parses agree?" asks it with
/// <c>==</c>. A positional record holding an <see cref="IReadOnlyList{T}"/> takes the compiler's
/// generated equality, which compares that member by <em>reference</em> — so two reads of the same
/// bytes would be unequal while reading as value types. Every record below that holds a list
/// answers that with its own <c>Equals</c>, and these rows are what keep the next member added to
/// one of them from quietly reintroducing the trap.
/// </remarks>
public sealed class ShapeRecordTests
{
    /// <summary>Two independently built content trees holding equal elements are equal.</summary>
    [Fact]
    public void Two_independently_built_content_trees_are_equal()
    {
        Shape().ShouldBe(Shape());
        Shape().GetHashCode().ShouldBe(Shape().GetHashCode());
    }

    /// <summary>
    /// A difference in the <b>last</b> element of a list-valued member is visible — the pair a
    /// golden comparison has to separate, and the one a prefix hash would miss.
    /// </summary>
    [Fact]
    public void A_difference_in_a_lists_last_element_is_visible()
    {
        var first = new ShapeGeometry.Preset("rect", [Guide("a"), Guide("b")]);
        var second = new ShapeGeometry.Preset("rect", [Guide("a"), Guide("c")]);

        first.ShouldNotBe(second);

        var shortened = new ShapeGeometry.Preset("rect", [Guide("a")]);
        first.ShouldNotBe(shortened);
    }

    /// <summary>
    /// An <b>absent</b> list and an <b>empty</b> one are different facts everywhere in this model.
    /// </summary>
    [Fact]
    public void An_absent_list_and_an_empty_one_are_different()
    {
        // ShapeGeometry.Custom's rectangle is the nullable member; the lists themselves are never
        // null on a record the reader built, so the distinction is carried by the members that CAN
        // be absent — and it has to survive equality.
        new ShapeGeometry.Custom([], [], null, [])
            .ShouldNotBe(new ShapeGeometry.Custom([], [], new GeometryRectangle("l", "t", "r", "b"), []));

        new ShapeLine(null, null, null, null, null, null, null, null, null, ShapeFill.Nothing)
            .ShouldNotBe(ShapeLine.Empty);
    }

    /// <summary>
    /// An <c>a:solidFill</c> whose colour named nothing is a <b>different record</b> from one over
    /// a stated black — the distinction FS-19 <b>OPEN-26</b>'s "drawn with no fill" is stated over.
    /// </summary>
    /// <remarks>
    /// Without it the two are byte-identical: <see cref="ShapeColor.Of"/> sets
    /// <see cref="ShapeColor.IsPlaceholder"/> false and an empty
    /// <see cref="ShapeColor.DroppedTransforms"/>, so a substituted black would produce exactly the
    /// record a file spelling <c>&lt;a:srgbClr val="000000"/&gt;</c> produces and no consumer could
    /// separate them. The same holds one level down, for a gradient stop.
    /// </remarks>
    [Fact]
    public void A_fill_whose_colour_named_nothing_is_not_a_fill_of_black()
    {
        new ShapeFill.Solid(null).ShouldNotBe(new ShapeFill.Solid(ShapeColor.Of(Rgba.Black)));

        new GradientStopEntry(0, null).ShouldNotBe(new GradientStopEntry(0, ShapeColor.Of(Rgba.Black)));

        // And it is not ShapeFill.NoFill either: "the element was there and named nothing" and
        // "the element said paint nothing" are two of FS-19 §4's rows, not one.
        new ShapeFill.Solid(null).ShouldNotBe((ShapeFill)ShapeFill.Nothing);
    }

    /// <summary>
    /// Every closed hierarchy FS-19 §1 lands is closed, and its vocabulary is the one the section
    /// states — both halves, because either alone leaks: a further kind inside this assembly needs
    /// no accessible constructor, and an accessible one lets a consumer's own assembly add another.
    /// </summary>
    /// <param name="root">The hierarchy's base.</param>
    /// <param name="kinds">Every kind the section admits, as the runtime names them.</param>
    [Theory]
    [MemberData(nameof(Hierarchies))]
    public void Every_shape_hierarchy_is_closed_to_the_kinds_its_section_states(Type root, string[] kinds)
    {
        root.IsAbstract.ShouldBeTrue(root.Name);

        root.Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(root))
            .Select(static type => type.Name)
            .ShouldBe(kinds, ignoreOrder: true, root.Name);

        root.GetConstructors(BindingFlags.Public | BindingFlags.Instance).ShouldBeEmpty(root.Name);
    }

    /// <summary>The seven closed hierarchies FS-19 §1 lands, with the kinds each admits.</summary>
    public static TheoryData<Type, string[]> Hierarchies => new()
    {
        // §2: EG_Geometry's two elements.
        { typeof(ShapeGeometry), ["Preset", "Custom"] },

        // §4's table: one row per element EG_FillProperties admits.
        { typeof(ShapeFill), ["NoFill", "Solid", "Gradient", "Pattern", "Blip", "Group"] },

        // §4: EG_ShadeProperties' two.
        { typeof(GradientShading), ["Linear", "Path"] },

        // §5: EG_LineDashProperties' two.
        { typeof(LineDash), ["Preset", "Custom"] },

        // §7.3: EG_TextBullet's three, with an absent bullet the fourth answer and not a kind.
        { typeof(TextBullet), ["NoBullet", "Character", "AutoNumber"] },

        // §7.3: EG_TextRun's three.
        { typeof(TextRun), ["Text", "Field", "Break"] },

        // §1: the three content elements this module reads, and a picture standing in a group (§9.3).
        // An anchored picture, a graphic frame and a content part carry no record at all.
        { typeof(DrawingContent), ["ShapeContent", "ConnectorContent", "GroupContent", "PictureContent", "DiagramContent"] },
    };

    /// <summary>
    /// FS-19 §4's <c>phClr</c> substitution: the reference's colour arrives, the placeholder's own
    /// transforms are applied to it, and the result is no longer a placeholder.
    /// </summary>
    [Fact]
    public void A_placeholder_takes_the_references_colour_and_keeps_its_own_transforms()
    {
        var placeholder = ShapeColor.Placeholder([new ColorTransform("shade", 50_000)]);
        placeholder.IsPlaceholder.ShouldBeTrue();

        ShapeColor substituted = placeholder.Substituted(ShapeColor.Of(Rgba.White));

        substituted.IsPlaceholder.ShouldBeFalse();
        substituted.PendingTransforms.ShouldBeEmpty();

        // a:shade halves the linear light of each channel and re-encodes, so the result is neither
        // white nor black: what is asserted is that the TRANSFORM was applied to the SUPPLIED
        // colour rather than to the placeholder's carrier value.
        substituted.Color.ShouldNotBe(Rgba.White);
        substituted.Color.ShouldBe(DrawingMlColorTransforms.Shade(Rgba.White, 50_000));
    }

    /// <summary>
    /// A reference that supplies no colour, and one whose own colour is a placeholder, leave the
    /// placeholder standing — nothing is invented for either (FS-19 §4).
    /// </summary>
    [Fact]
    public void A_placeholder_with_nothing_to_substitute_stays_a_placeholder()
    {
        var placeholder = ShapeColor.Placeholder([]);

        placeholder.Substituted(null).ShouldBe(placeholder);
        placeholder.Substituted(ShapeColor.Placeholder([])).ShouldBe(placeholder);
    }

    /// <summary>
    /// A colour that is not a placeholder is unchanged by a substitution — a frame's own stated
    /// colour is never overwritten by a style reference.
    /// </summary>
    [Fact]
    public void A_stated_colour_is_unchanged_by_a_substitution()
    {
        var stated = ShapeColor.Of(Rgba.FromRgb(0x44_72C4u));

        stated.Substituted(ShapeColor.Of(Rgba.White)).ShouldBe(stated);
    }

    /// <summary>
    /// A transform with no value, or one no rule is known for, is recorded rather than approximated
    /// (FS-00 §10; FS-01 §6.7.2).
    /// </summary>
    [Fact]
    public void A_transform_with_no_rule_is_recorded_and_not_applied()
    {
        var colour = ShapeColor.Resolved(
            Rgba.FromRgb(0x44_72C4u),
            [new ColorTransform("satMod", null), new ColorTransform("glow", 50_000)]);

        colour.Color.ShouldBe(Rgba.FromRgb(0x44_72C4u));
        colour.DroppedTransforms.ShouldBe(["satMod", "glow"]);
    }

    /// <summary>
    /// Several transforms on one colour compose in <b>document order</b>, as measured (FS-01 §6.7.2), and
    /// what one leaves over is not rounded away before the next.
    /// </summary>
    [Fact]
    public void Several_transforms_compose_in_document_order()
    {
        var source = Rgba.FromRgb(0x44_72C4u);

        var tintFirst = ShapeColor.Resolved(
            source,
            [new ColorTransform("tint", 40_000), new ColorTransform("shade", 60_000)]);
        var shadeFirst = ShapeColor.Resolved(
            source,
            [new ColorTransform("shade", 60_000), new ColorTransform("tint", 40_000)]);

        tintFirst.Color.ShouldNotBe(shadeFirst.Color);

        // Excel's own two: 60 % of the way to white and then 60 % of that light, and the other way round.
        tintFirst.Color.ShouldBe(Rgba.FromRgb(0xA5_AABAu));
        shadeFirst.Color.ShouldBe(Rgba.FromRgb(0xCE_D1DEu));

        tintFirst.DroppedTransforms.ShouldBeEmpty();
        shadeFirst.DroppedTransforms.ShouldBeEmpty();
    }

    /// <summary>
    /// <c>lumMod</c> and <c>lumOff</c> are two steps like any other pair (FS-01 §6.7.2): the file's usual
    /// order is the palette's "Lighter 40 %", and the other way round Excel paints another colour.
    /// </summary>
    [Fact]
    public void The_luminance_pair_is_two_steps()
    {
        var source = Rgba.FromRgb(0x44_72C4u);

        var pair = ShapeColor.Resolved(
            source,
            [new ColorTransform("lumMod", 60_000), new ColorTransform("lumOff", 40_000)]);
        pair.Color.ShouldBe(Rgba.FromRgb(0x8F_AADCu));
        pair.DroppedTransforms.ShouldBeEmpty();

        ShapeColor.Resolved(source, [new ColorTransform("lumOff", 40_000), new ColorTransform("lumMod", 60_000)])
            .Color.ShouldBe(Rgba.FromRgb(0x51_7CC8u));
    }

    /// <summary>
    /// A luminance element that states <b>no <c>@val</c></b> is recorded as dropped rather than
    /// applied silently — the same answer a <c>a:tint</c> in that state gets.
    /// </summary>
    /// <remarks>
    /// <see cref="ShapeColor.DroppedTransforms"/> is what the painter spends to say a transform the file
    /// asked for was not applied (FS-00 §3 R2). An unreadable <c>@val</c> raises W2010 on the way in, while
    /// an absent one raises nothing at all, so without this arm a <c>&lt;a:lumMod/&gt;</c> would leave no
    /// trace anywhere. A stated <c>lumOff</c> beside it is still applied.
    /// </remarks>
    [Fact]
    public void A_luminance_transform_with_no_value_is_recorded_rather_than_applied_silently()
    {
        var source = Rgba.FromRgb(0x44_72C4u);

        var both = ShapeColor.Resolved(
            source,
            [new ColorTransform("lumMod", null), new ColorTransform("lumOff", null)]);

        both.Color.ShouldBe(source);
        both.DroppedTransforms.ShouldBe(["lumMod", "lumOff"]);

        var half = ShapeColor.Resolved(
            source,
            [new ColorTransform("lumMod", null), new ColorTransform("lumOff", 40_000)]);

        half.DroppedTransforms.ShouldBe(["lumMod"]);
        half.Color.ShouldBe(DrawingMlColorTransforms.LuminanceModulation(source, null, 40_000));

        // The control: a stated pair is applied and nothing is recorded, so the rows above are
        // about the absent @val and not about the element.
        var stated = ShapeColor.Resolved(
            source,
            [new ColorTransform("lumMod", 60_000), new ColorTransform("lumOff", 40_000)]);

        stated.DroppedTransforms.ShouldBeEmpty();
        stated.Color.ShouldBe(DrawingMlColorTransforms.LuminanceModulation(source, 60_000, 40_000));
    }

    /// <summary>
    /// <c>a:alpha</c> is a channel rather than a step, so where it sits among the other transforms
    /// cannot change the answer.
    /// </summary>
    [Fact]
    public void The_alpha_transform_is_a_channel_and_not_a_step()
    {
        var source = Rgba.FromRgb(0x44_72C4u);
        var first = ShapeColor.Resolved(
            source,
            [new ColorTransform("alpha", 50_000), new ColorTransform("shade", 50_000)]);
        var last = ShapeColor.Resolved(
            source,
            [new ColorTransform("shade", 50_000), new ColorTransform("alpha", 50_000)]);

        first.ShouldBe(last);
        first.Color.A.ShouldBe((byte)128);
    }

    /// <summary>
    /// A <c>@val</c> outside <c>ST_PositiveFixedPercentage</c> is a transform with no factor to
    /// apply, so it is dropped with the ones that have no formula at all — never clamped.
    /// </summary>
    [Fact]
    public void A_percentage_outside_its_range_is_dropped_rather_than_clamped()
    {
        var source = Rgba.FromRgb(0x44_72C4u);

        var colour = ShapeColor.Resolved(
            source,
            [new ColorTransform("tint", 200_000), new ColorTransform("shade", -1)]);

        colour.Color.ShouldBe(source);
        colour.DroppedTransforms.ShouldBe(["tint", "shade"]);
    }

    /// <summary>
    /// FS-19 §6 asks a frame's effects two questions: whether one of them is drawn, and whether one is not.
    /// </summary>
    [Fact]
    public void What_is_drawn_of_the_effects_and_what_is_not_are_two_questions()
    {
        (ShapeEffects.None.HasDrawn, ShapeEffects.None.HasUndrawn).ShouldBe((false, false));
        default(ShapeEffects).ShouldBe(ShapeEffects.None);

        ShapeEffects[] undrawn = [new(true, false, false), new(false, true, false), new(false, false, true)];
        undrawn.ShouldAllBe(static effects => effects.HasUndrawn && !effects.HasDrawn);

        var shadow = new ShapeShadow(ShapeColor.Of(Rgba.Black), BlurRadius: 0, Distance: 0, Direction: 0);
        ShapeEffects[] drawn =
        [
            ShapeEffects.None with { Shadow = shadow },
            ShapeEffects.None with { InnerShadow = shadow },
            ShapeEffects.None with { Glow = new ShapeGlow(ShapeColor.Of(Rgba.Black), 12_700) },
            ShapeEffects.None with { SoftEdge = 12_700 },
            ShapeEffects.None with { Reflection = Reflection(0, 100_000) },
        ];
        drawn.ShouldAllBe(static effects => effects.HasDrawn && !effects.HasUndrawn);
    }

    /// <summary>
    /// FS-19 §6: a reflection is even up to its first position and from its second on, and changes on a line
    /// between the two; positions that stand the wrong way round leave no line, and no number that is none.
    /// </summary>
    /// <param name="start">Where it begins to fade, in thousandths of a percent.</param>
    /// <param name="end">Where it ends to.</param>
    /// <param name="position">The place asked.</param>
    /// <param name="strength">Its strength there.</param>
    [Theory]
    [InlineData(0, 100_000, 0.0, 0.8)]
    [InlineData(0, 100_000, 0.5, 0.5)]
    [InlineData(0, 100_000, 1.0, 0.2)]
    [InlineData(20_000, 60_000, 0.1, 0.8)]
    [InlineData(20_000, 60_000, 0.4, 0.5)]
    [InlineData(20_000, 60_000, 0.9, 0.2)]
    [InlineData(50_000, 50_000, 0.6, 0.2)]
    [InlineData(80_000, 20_000, 0.5, 0.8)]
    public void A_reflection_fades_between_its_two_positions(int start, int end, double position, double strength) =>
        Reflection(start, end).StrengthAt(position).ShouldBe(strength, 1e-9);

    private static ShapeReflection Reflection(int start, int end) => new(
        BlurRadius: 0,
        StartAlpha: 80_000,
        start,
        EndAlpha: 20_000,
        end,
        Distance: 0,
        Direction: 0,
        ScaleY: -100_000,
        RectangleAlignment.BottomLeft,
        RotatesWithShape: false);

    /// <summary>
    /// A <c>a:fmtScheme</c> compares by its four lists' contents, and an entry added to any of them
    /// is visible.
    /// </summary>
    [Fact]
    public void A_format_scheme_compares_by_the_contents_of_its_four_lists()
    {
        FormatScheme Scheme() => new(
            [ShapeFill.Nothing, new ShapeFill.Solid(ShapeColor.Of(Rgba.White))],
            [ShapeLine.Empty],
            [new ShapeEffects(true, false, false)],
            [ShapeFill.Nothing]);

        Scheme().ShouldBe(Scheme());
        Scheme().GetHashCode().ShouldBe(Scheme().GetHashCode());

        FormatScheme.Empty.ShouldNotBe(Scheme());
        (Scheme() with { LineStyles = [] }).ShouldNotBe(Scheme());
    }

    /// <summary>
    /// A theme declaring no <c>a:fmtScheme</c> carries <see langword="null"/>, which is a different
    /// fact from one declaring an empty scheme (FS-19 §4).
    /// </summary>
    [Fact]
    public void A_theme_with_no_format_scheme_carries_null_rather_than_an_empty_one()
    {
        var absent = new ResolvedTheme(new Rgba?[ResolvedTheme.SlotCount], null, null);
        var empty = new ResolvedTheme(new Rgba?[ResolvedTheme.SlotCount], null, null, FormatScheme.Empty);

        absent.FormatScheme.ShouldBeNull();
        empty.FormatScheme.ShouldBe(FormatScheme.Empty);
    }

    /// <summary>
    /// The two "stated nothing" sentinels collapse the way the readers rely on: a properties record
    /// equal to them is one the file said nothing this module reads about.
    /// </summary>
    [Fact]
    public void The_inherited_sentinels_are_the_all_null_records()
    {
        TextRunProperties.Inherited.ShouldBe(
            new TextRunProperties(null, null, null, null, null, null, null, null, null));
        ParagraphProperties.Inherited.ShouldBe(
            new ParagraphProperties(null, null, null, null, null, null, null));
        BodyProperties.Default.ShouldBe(
            new BodyProperties(null, null, null, null, null, null, null, null, null, null, null, null, null));
        ShapeTransform.Empty.ShouldBe(new ShapeTransform(null, null, null, null, null, null, null));
    }

    /// <summary>
    /// <see cref="TextRun.RunProperties"/> reads the <c>a:rPr</c> off whichever kind the run is,
    /// so a consumer does not have to switch to ask the question every kind answers.
    /// </summary>
    [Fact]
    public void Every_run_kind_answers_the_run_properties_question()
    {
        TextRunProperties properties = TextRunProperties.Inherited with { Bold = true };

        new TextRun.Text("x", properties).RunProperties.ShouldBe(properties);
        new TextRun.Field("TxLink", "x", properties).RunProperties.ShouldBe(properties);
        new TextRun.Break(properties).RunProperties.ShouldBe(properties);
        new TextRun.Text("x", null).RunProperties.ShouldBeNull();
    }

    /// <summary>
    /// A text body compares by its paragraphs' contents, and a body of paragraphs compares by its
    /// runs' — the whole tree, because FS-19 §12's determinism claim is about the whole tree.
    /// </summary>
    [Fact]
    public void A_text_body_compares_by_its_whole_paragraph_and_run_tree()
    {
        TextBody Body(string last) => new(
            BodyProperties.Default with { Wrap = TextWrap.Square },
            [
                new TextParagraph(null, [new TextRun.Text("One", null)], null),
                new TextParagraph(null, [new TextRun.Text(last, null)], null),
            ]);

        Body("Two").ShouldBe(Body("Two"));
        Body("Two").GetHashCode().ShouldBe(Body("Two").GetHashCode());
        Body("Two").ShouldNotBe(Body("Three"));
    }

    /// <summary>
    /// A group's members compare recursively, so a change inside a nested group is visible at the
    /// top (FS-19 §9.1).
    /// </summary>
    [Fact]
    public void A_groups_members_compare_recursively()
    {
        GroupContent Group(string leaf) => new(
            null,
            null,
            ShapeEffects.None,
            [
                new GroupMember(
                    DrawingFrameKind.GroupShape,
                    GraphicFrameContent.None,
                    "Inner",
                    Hidden: false,
                    new GroupContent(
                        null,
                        null,
                        ShapeEffects.None,
                        [
                            new GroupMember(
                                DrawingFrameKind.Shape,
                                GraphicFrameContent.None,
                                leaf,
                                Hidden: false,
                                null,
                                null,
                                null,
                                PictureSource.None),
                        ]),
                    null,
                    null,
                    PictureSource.None),
            ]);

        Group("Leaf").ShouldBe(Group("Leaf"));
        Group("Leaf").GetHashCode().ShouldBe(Group("Leaf").GetHashCode());
        Group("Leaf").ShouldNotBe(Group("Other"));
    }

    private static GeometryGuide Guide(string name) => new(name, "val 1");

    /// <summary>
    /// One content record holding every list-valued member this model has, built fresh each call so
    /// no two results share an instance.
    /// </summary>
    private static ShapeContent Shape() => new(
        new ShapeGeometry.Custom(
            [Guide("adj")],
            [Guide("x1")],
            new GeometryRectangle("l", "t", "r", "b"),
            [
                new GeometryPath(
                    100,
                    200,
                    PathFillMode.Normal,
                    Stroke: true,
                    ExtrusionOk: false,
                    [new PathCommand(PathCommandKind.MoveTo, "moveTo", ["0", "0"])]),
            ]),
        new ShapeTransform(new EmuVector(1, 2), new EmuVector(3, 4), null, null, 900_000, true, null),
        new ShapeFill.Gradient(
            [
                new GradientStopEntry(0, ShapeColor.Of(Rgba.White)),
                new GradientStopEntry(100_000, ShapeColor.Of(Rgba.Black)),
            ],
            new GradientShading.Linear(5_400_000, Scaled: false),
            RotateWithShape: true,
            null),
        new ShapeLine(
            9525,
            LineCap.Flat,
            LineCompound.SingleLine,
            LineAlignment.Center,
            new LineDash.Custom([new DashStop(1, 2)]),
            LineJoinKind.Miter,
            800_000,
            new LineEnd(LineEndType.Oval, LineEndSize.Small, null),
            null,
            ShapeFill.Nothing),
        new ShapeEffects(true, false, true),
        new StyleMatrixReferences(
            new StyleReference(2, ShapeColor.Of(Rgba.Black)),
            new StyleReference(3, null),
            null,
            new FontReference(FontCollectionIndex.Minor, null)),
        new TextBody(
            BodyProperties.Default with { Anchor = TextAnchor.Center },
            [
                new TextParagraph(
                    ParagraphProperties.Inherited with { Alignment = TextAlignment.Center },
                    [new TextRun.Text("Alpha", TextRunProperties.Inherited with { Bold = true })],
                    null),
            ]));
}
