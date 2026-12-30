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
        { typeof(DrawingContent), ["ShapeContent", "ConnectorContent", "GroupContent", "PictureContent"] },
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
    /// A transform FS-01 §6.7.2 gives no formula is recorded rather than approximated
    /// (FS-00 §10; FS-19 §4).
    /// </summary>
    [Fact]
    public void A_transform_with_no_formula_is_recorded_and_not_applied()
    {
        var colour = ShapeColor.Resolved(
            Rgba.FromRgb(0x44_72C4u),
            [new ColorTransform("satMod", 160_000), new ColorTransform("gray", null)]);

        colour.Color.ShouldBe(Rgba.FromRgb(0x44_72C4u));
        colour.DroppedTransforms.ShouldBe(["satMod", "gray"]);
    }

    /// <summary>
    /// Several transforms on one colour compose in <b>document order</b> — FS-19 <b>OPEN-24</b>'s
    /// implemented reading, and the one case in which it is observable.
    /// </summary>
    /// <remarks>
    /// <para>OPEN-24 states the fallback as "document order … implemented in
    /// <c>Rendlio.Model.ShapeColor</c>" and names this case itself: "the orders differ for any
    /// colour carrying both a tint and a shade". The two neighbouring rows assert the two
    /// <em>exceptions</em> — the luminance pair and the alpha channel — and both of those say order
    /// does <b>not</b> matter, so without this row the only order-relevant case is unpinned and a
    /// refactor that grouped the switch by element kind would change the rendered colour of every
    /// shape whose fill states two RGB transforms while the whole suite stayed green. Stock theme
    /// fill styles routinely state two on one <c>phClr</c>.</para>
    /// <para>Both halves matter: that the two orders <em>differ</em> is what makes the claim
    /// falsifiable at all, and that the first equals <c>Shade(Tint(source))</c> is what says
    /// <em>which</em> order was taken.</para>
    /// </remarks>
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

        tintFirst.Color.ShouldBe(
            DrawingMlColorTransforms.Shade(DrawingMlColorTransforms.Tint(source, 40_000), 60_000));
        shadeFirst.Color.ShouldBe(
            DrawingMlColorTransforms.Tint(DrawingMlColorTransforms.Shade(source, 60_000), 40_000));

        tintFirst.DroppedTransforms.ShouldBeEmpty();
        shadeFirst.DroppedTransforms.ShouldBeEmpty();
    }

    /// <summary>
    /// A <c>lumMod</c>/<c>lumOff</c> pair is one formula applied once, at the position of whichever
    /// of the two the file wrote first (FS-01 §6.7.2).
    /// </summary>
    [Fact]
    public void The_luminance_pair_is_applied_once_as_one_formula()
    {
        var source = Rgba.FromRgb(0x44_72C4u);
        var pair = ShapeColor.Resolved(
            source,
            [new ColorTransform("lumMod", 60_000), new ColorTransform("lumOff", 40_000)]);

        pair.Color.ShouldBe(DrawingMlColorTransforms.LuminanceModulation(source, 60_000, 40_000));
        pair.DroppedTransforms.ShouldBeEmpty();

        // Written the other way round it is the same colour: the pair is read out before the walk,
        // so the order the two elements appear in cannot change the answer.
        var reversed = ShapeColor.Resolved(
            source,
            [new ColorTransform("lumOff", 40_000), new ColorTransform("lumMod", 60_000)]);

        reversed.Color.ShouldBe(pair.Color);
    }

    /// <summary>
    /// A luminance element that states <b>no <c>@val</c></b> is recorded as dropped rather than
    /// applied silently — the same answer a <c>a:tint</c> in that state gets.
    /// </summary>
    /// <remarks>
    /// <para>The pair's formula tolerates a null on either side — <c>mod</c> defaults to 1 and
    /// <c>off</c> to 0 — so the colour is identical either way and this is a claim about the
    /// <em>trace</em>, not the colour. It matters because <see cref="ShapeColor.DroppedTransforms"/>
    /// is what the painter spends to say a transform the file asked for was not applied
    /// (FS-00 §3 R2), and the two spellings reach the reader differently: an unreadable
    /// <c>@val</c> raises W2010 on the way in, while an absent one raises nothing at all — so
    /// without this arm a <c>&lt;a:lumMod/&gt;</c> would leave no trace anywhere.</para>
    /// <para>The second row is the one that would regress quietly: a null <c>lumMod</c> beside a
    /// stated <c>lumOff</c> must record the first and still apply the second, rather than letting
    /// the null spend the pair.</para>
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
    /// <see cref="ShapeEffects"/> is three independent flags, and <see cref="ShapeEffects.Any"/> is
    /// the one question FS-19 §6's per-frame entry asks.
    /// </summary>
    [Fact]
    public void The_effect_flags_are_independent_and_any_is_their_union()
    {
        ShapeEffects.None.Any.ShouldBeFalse();

        new ShapeEffects(true, false, false).Any.ShouldBeTrue();
        new ShapeEffects(false, true, false).Any.ShouldBeTrue();
        new ShapeEffects(false, false, true).Any.ShouldBeTrue();
        default(ShapeEffects).ShouldBe(ShapeEffects.None);
    }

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
