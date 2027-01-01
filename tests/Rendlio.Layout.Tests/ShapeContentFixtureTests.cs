using Rendlio.Model;
using ModelFill = Rendlio.Model.ShapeFill;
using ModelLine = Rendlio.Model.ShapeLine;
using ModelTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19's five fixtures read back through the real parse, against the DrawingML each frame was
/// <em>declared</em> with — the second spelling <see cref="ShapeDeclarations"/> says arrives later.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this suite is and what <see cref="ShapeFixtureTests"/> is.</b> That one holds the
/// committed bytes to the frame-level facts FS-03 §14 already read — how many frames, which kind,
/// which name, which anchor. This one holds them to FS-19 §1's list: the geometry, the transform,
/// the fill, the line, the effect flags, the style references, the text body and the group members
/// that RE-1162 phase 2 landed in <c>Rendlio.Model</c>. Neither transcribes an expectation: both
/// derive it from <see cref="ShapeCatalogue"/>'s own declarations, so a fixture edit moves both
/// sides together.
/// </para>
/// <para>
/// <b>Why the declaration is a real second opinion.</b> The declarations are markup vocabulary —
/// six hex digits, EMU, 60000ths of a degree — and the model is the engine's. The mapping between
/// them is written out here, once, and it is exactly the mapping the reader implements; a reader
/// that dropped a member, resolved a colour differently or lost a group's nesting fails a row
/// below without any fixture being re-authored.
/// </para>
/// <para>
/// <b>The theme is the fixtures' own.</b> <see cref="ShapeFixtures"/> writes a complete
/// <c>a:clrScheme</c> + <c>a:fmtScheme</c>, and its <c>accent1</c> is an <c>a:sysClr</c> whose
/// <c>@lastClr</c> deliberately disagrees with its <c>@val</c> — so the style-matrix rows here also
/// hold FS-01 §6.7.2's "<c>@val</c> decides" through a second route.
/// </para>
/// </remarks>
public sealed class ShapeContentFixtureTests
{
    /// <summary>The fixture theme's <c>accent1</c> — <c>a:sysClr val="windowText"</c>.</summary>
    private static readonly Rgba Accent1 = Rgba.Black;

    /// <summary>The fixture theme's <c>lt1</c> — <c>a:sysClr val="window"</c>.</summary>
    private static readonly Rgba Light1 = Rgba.White;

    /// <summary>The width of the fixture theme's <c>a:lnStyleLst</c> entries, all three the same.</summary>
    private const long ThemeLineWidthEmu = 6350;

    /// <summary>Every shape fixture, for the theories below.</summary>
    public static TheoryData<string> Fixtures => [.. ShapeFixtures.All];

    /// <summary>
    /// Every declared frame's content element reaches a content record of the matching kind, and
    /// its <c>fPrintsWithSheet</c> flag survives (FS-19 §1, §10.2).
    /// </summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_frame_carries_the_content_record_its_element_states(string fixture)
    {
        foreach (ShapeSheet declared in ShapeFixtures.Sheets(fixture))
        {
            IReadOnlyList<DrawingFrame> parsed = Frames(fixture, declared.Name);

            for (int at = 0; at < declared.Frames.Count; at++)
            {
                ShapeFrame expected = declared.Frames[at];
                DrawingFrame actual = parsed[at];
                string where = $"{fixture}/{declared.Name}[{at}] {expected.Name}";

                actual.PrintsWithSheet.ShouldBe(expected.Anchor.PrintsWithSheet, where);

                switch (expected.Element)
                {
                    case ShapeFrameElement.Connector:
                        actual.Content.ShouldBeOfType<ConnectorContent>(where);
                        break;

                    case ShapeFrameElement.Group:
                        actual.Content.ShouldBeOfType<GroupContent>(where);
                        break;

                    default:
                        actual.Content.ShouldBeOfType<ShapeContent>(where);
                        break;
                }
            }
        }
    }

    /// <summary>
    /// Every declared member of every declared frame round-trips: geometry, transform, fill, line,
    /// effect flags, style references, text body and — for a group — its members, recursively.
    /// </summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_declared_member_survives_the_round_trip(string fixture)
    {
        foreach (ShapeSheet declared in ShapeFixtures.Sheets(fixture))
        {
            IReadOnlyList<DrawingFrame> parsed = Frames(fixture, declared.Name);

            for (int at = 0; at < declared.Frames.Count; at++)
            {
                AssertContent(
                    declared.Frames[at],
                    parsed[at].Content,
                    $"{fixture}/{declared.Name}[{at}] {declared.Frames[at].Name}");
            }
        }
    }

    /// <summary>
    /// <c>LAY/shapes-basic</c>'s <c>Styled Only</c> frame — no fill element and no <c>a:ln</c> —
    /// takes both from the theme's <c>a:fmtScheme</c>, with <c>phClr</c> substituted (FS-19 §4, §5).
    /// </summary>
    /// <remarks>
    /// The frame is named rather than derived because it is the one frame in the tree whose whole
    /// appearance is the style matrix, and because the resolution it exercises is invisible in the
    /// declaration: <c>ShapeFill.Absent</c> and a <c>ShapeStyleRef</c> is all the fixture says, and
    /// what it must become is a solid fill the theme supplies.
    /// </remarks>
    [Fact]
    public void The_style_only_frame_takes_its_fill_and_line_from_the_format_scheme()
    {
        ShapeContent content = Content<ShapeContent>("Styled Only");

        ShapeColor filled = content.Fill.ShouldBeOfType<ModelFill.Solid>().Color.ShouldNotBeNull();
        filled.Color.ShouldBe(Accent1);
        filled.IsPlaceholder.ShouldBeFalse();

        ModelLine line = content.Line.ShouldNotBeNull();
        line.Width.ShouldBe(ThemeLineWidthEmu);
        line.Cap.ShouldBe(LineCap.Flat);
        line.Compound.ShouldBe(LineCompound.SingleLine);
        line.Alignment.ShouldBe(LineAlignment.Center);
        line.Dash.ShouldBeOfType<LineDash.Preset>().Value.ShouldBe("solid");
        line.Fill.ShouldBeOfType<ModelFill.Solid>().Color.ShouldNotBeNull().Color.ShouldBe(Accent1);

        // effectRef 0 resolves to nothing, and the theme's own entries are empty a:effectLst
        // elements — §6's "non-empty" qualifier, which is why a themed frame reports no deviation.
        content.Effects.ShouldBe(ShapeEffects.None);

        StyleMatrixReferences references = content.StyleReferences.ShouldNotBeNull();
        references.Font.ShouldNotBeNull().Index.ShouldBe(FontCollectionIndex.Minor);
        references.Font.ShouldNotBeNull().Color.ShouldNotBeNull().Color.ShouldBe(Light1);
    }

    /// <summary>
    /// <c>LAY/shapes-basic</c>'s <c>Alpha Rect</c> puts its <c>a:alpha</c> in the alpha byte
    /// (FS-19 §4).
    /// </summary>
    [Fact]
    public void The_alpha_frames_fill_carries_its_alpha_in_the_colour()
    {
        ShapeColor colour = Content<ShapeContent>("Alpha Rect")
            .Fill.ShouldBeOfType<ModelFill.Solid>().Color.ShouldNotBeNull();

        // 255 x 50000 / 100000, rounded half away from zero, over an unchanged RGB triple.
        colour.Color.A.ShouldBe((byte)128);
        colour.Color.ToOpaque().ShouldBe(Rgba.FromRgb(0x44_72C4u));
        colour.DroppedTransforms.ShouldBeEmpty();
    }

    /// <summary>
    /// <c>LAY/shapes-basic</c>'s <c>Shadowed Rect</c> is the one frame whose effect flag is set,
    /// and the other fourteen carry none (FS-19 §6).
    /// </summary>
    [Fact]
    public void Exactly_the_declared_shadowed_frame_carries_an_effect_flag()
    {
        IReadOnlyList<DrawingFrame> parsed =
            Frames(ShapeFixtures.ShapesBasic, ShapeCatalogue.BasicSheetName);

        parsed
            .Where(static frame => frame.Content is ShapeContent { Effects.HasDrawn: true })
            .Select(static frame => frame.Name)
            .ShouldBe(ShapeCatalogue.BasicSheet.Frames
                .Where(static frame => frame.OuterShadow)
                .Select(static frame => frame.Name));
    }

    /// <summary>
    /// <c>LAY/textbox-rich</c>'s <c>Theme Fonts</c> box resolves <c>+mn-lt</c> and <c>+mj-lt</c> to
    /// the theme's own faces, so nothing downstream of MODEL holds a theme reference
    /// (FS-00 §6; FS-19 §7.3).
    /// </summary>
    [Fact]
    public void The_theme_font_box_resolves_both_scheme_faces()
    {
        IReadOnlyList<TextParagraph> paragraphs =
            Content<ShapeContent>("Theme Fonts", ShapeFixtures.TextboxRich, ShapeCatalogue.TextSheetName)
                .Text.ShouldNotBeNull()
                .Paragraphs;

        Face(paragraphs[0]).ShouldBe(("Calibri", FontScheme.Minor));
        Face(paragraphs[1]).ShouldBe(("Calibri Light", FontScheme.Major));
    }

    /// <summary>
    /// <c>LAY/connectors</c>' <c>Attached Connector</c> records both attachments, which FS-19 §8
    /// keeps and never spends on placement.
    /// </summary>
    [Fact]
    public void The_attached_connector_records_both_of_its_connection_sites()
    {
        ShapeFrame declared = ShapeCatalogue.ConnectorSheet.Frames
            .Single(static frame => string.Equals(frame.Name, "Attached Connector", StringComparison.Ordinal));

        ConnectorContent content =
            Content<ConnectorContent>("Attached Connector", ShapeFixtures.Connectors, ShapeCatalogue.ConnectorSheetName);

        content.StartConnection.ShouldBe(
            new ShapeConnection(declared.StartConnection!.Value.Id, declared.StartConnection!.Value.Index));
        content.EndConnection.ShouldBe(
            new ShapeConnection(declared.EndConnection!.Value.Id, declared.EndConnection!.Value.Index));
    }

    /// <summary>
    /// Two independent parses of the same committed bytes produce <b>equal records</b> — model
    /// equality over the whole content tree, not a projection of it (FS-00 §3 R4; FS-19 §12).
    /// </summary>
    /// <remarks>
    /// <see cref="ShapeFixtureTests"/> already compares a projection of each frame; this row is the
    /// one that would fail if a list-valued record took the compiler's generated equality, which
    /// compares an <c>IReadOnlyList</c> by reference and would call two parses of one file unequal.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Two_parses_of_one_package_produce_equal_content_records(string fixture)
    {
        foreach (ShapeSheet declared in ShapeFixtures.Sheets(fixture))
        {
            IReadOnlyList<DrawingFrame> first = Frames(fixture, declared.Name);
            IReadOnlyList<DrawingFrame> second = Frames(fixture, declared.Name);

            first.Count.ShouldBe(second.Count, fixture);
            for (int at = 0; at < first.Count; at++)
            {
                first[at].ShouldBe(second[at], $"{fixture}/{declared.Name}[{at}]");
                first[at].GetHashCode().ShouldBe(
                    second[at].GetHashCode(),
                    $"{fixture}/{declared.Name}[{at}]");
            }
        }
    }

    // ---- the declaration → model mapping ---------------------------------------------------

    private static void AssertContent(ShapeFrame declared, DrawingContent? content, string where)
    {
        if (declared.Element == ShapeFrameElement.Group)
        {
            AssertGroup(declared, content.ShouldBeOfType<GroupContent>(where), where);
            return;
        }

        if (declared.Element == ShapeFrameElement.Connector)
        {
            ConnectorContent connector = content.ShouldBeOfType<ConnectorContent>(where);
            AssertGeometry(declared, connector.Geometry, where);
            AssertTransform(declared.Transform, connector.Transform, where);
            AssertFill(declared, connector.Fill, where);
            AssertLine(declared.Line, connector.Line, where);
            AssertStyle(declared.Style, connector.StyleReferences, where);
            connector.Effects.HasDrawn.ShouldBe(declared.OuterShadow, where);
            return;
        }

        ShapeContent shape = content.ShouldBeOfType<ShapeContent>(where);
        AssertGeometry(declared, shape.Geometry, where);
        AssertTransform(declared.Transform, shape.Transform, where);
        AssertFill(declared, shape.Fill, where);
        AssertLine(declared.Line, shape.Line, where);
        AssertStyle(declared.Style, shape.StyleReferences, where);
        shape.Effects.HasDrawn.ShouldBe(declared.OuterShadow, where);
        AssertText(declared.Text, shape.Text, where);
    }

    private static void AssertGroup(ShapeFrame declared, GroupContent group, string where)
    {
        AssertTransform(declared.Transform, group.Transform, where);
        AssertFill(declared, group.Fill, where);

        IReadOnlyList<ShapeFrame> members = declared.Members ?? [];
        group.Members.Count.ShouldBe(members.Count, where);

        for (int at = 0; at < members.Count; at++)
        {
            GroupMember member = group.Members[at];
            string inner = $"{where}/{members[at].Name}";

            member.Name.ShouldBe(members[at].Name, inner);
            member.Hidden.ShouldBe(members[at].Hidden, inner);
            member.Kind.ShouldBe(Expected(members[at]), inner);
            AssertContent(members[at], member.Content, inner);
        }
    }

    private static void AssertGeometry(ShapeFrame declared, ShapeGeometry? geometry, string where)
    {
        if (declared.Preset is null)
        {
            geometry.ShouldBeNull(where);
            return;
        }

        ShapeGeometry.Preset preset = geometry.ShouldBeOfType<ShapeGeometry.Preset>(where);
        preset.Name.ShouldBe(declared.Preset, where);

        // The generator writes `fmla="val N"` for every adjust, and the reader keeps the whole
        // string: FS-19 §2.3's language is the evaluator's, so `val 30000` is a formula here.
        preset.Adjustments.ShouldBe(
            (declared.Adjusts ?? []).Select(static adjust =>
                new GeometryGuide(
                    adjust.Name,
                    string.Create(System.Globalization.CultureInfo.InvariantCulture, $"val {adjust.Value}"))),
            where);
    }

    private static void AssertTransform(ShapeTransform? declared, ModelTransform? transform, string where)
    {
        if (declared is null)
        {
            transform.ShouldBeNull(where);
            return;
        }

        ModelTransform actual = transform.ShouldNotBeNull(where);
        actual.Offset.ShouldBe(new EmuVector(declared.Offset.XEmu, declared.Offset.YEmu), where);
        actual.Extent.ShouldBe(new EmuVector(declared.Extent.XEmu, declared.Extent.YEmu), where);

        // Zero writes no @rot, so the model carries null — "the file stated no rotation" rather
        // than "the file stated zero" (FS-19 §3, OPEN-2).
        actual.Rotation.ShouldBe(declared.Rotation == 0 ? null : declared.Rotation, where);
        actual.FlipHorizontal.ShouldBe(declared.FlipH ? true : null, where);
        actual.FlipVertical.ShouldBe(declared.FlipV ? true : null, where);

        actual.ChildOffset.ShouldBe(
            declared.ChildOffset is ShapeEmu childOffset
                ? new EmuVector(childOffset.XEmu, childOffset.YEmu)
                : null,
            where);
        actual.ChildExtent.ShouldBe(
            declared.ChildExtent is ShapeEmu childExtent
                ? new EmuVector(childExtent.XEmu, childExtent.YEmu)
                : null,
            where);
    }

    private static void AssertFill(ShapeFrame declared, ModelFill? fill, string where)
    {
        switch (declared.Fill?.Kind)
        {
            case null:
                fill.ShouldBeNull(where);
                return;

            case ShapeFillKind.Absent:
                // FS-19 §4's last row: the style matrix decides, so a frame with no fill element
                // carries whatever its a:fillRef resolved to — a solid for an index the fixture
                // theme declares, and nothing at all for a frame that states no xdr:style.
                if (declared.Style is { FillIndex: >= 1 and <= 3 })
                {
                    fill.ShouldBeOfType<ModelFill.Solid>(where).Color.ShouldNotBeNull(where)
                        .Color.ShouldBe(Accent1, where);
                }
                else
                {
                    fill.ShouldBeNull(where);
                }

                return;

            case ShapeFillKind.None:
                fill.ShouldBeOfType<ModelFill.NoFill>(where);
                return;

            case ShapeFillKind.Group:
                // The inheritance is NOT resolved into the member: §4 gives an inherited fill and a
                // restated one different rows, and only the unresolved record keeps them apart.
                fill.ShouldBeOfType<ModelFill.Group>(where);
                return;

            case ShapeFillKind.Solid:
                // Every declared solid fill states a colour this module resolves, so a null
                // here would be the reader having refused one the fixture spells in hex.
                ShapeColor solid = fill.ShouldBeOfType<ModelFill.Solid>(where).Color.ShouldNotBeNull(where);
                solid.Color.ToOpaque().ShouldBe(Rgb(declared.Fill.Rgb!), where);
                solid.Color.A.ShouldBe(
                    declared.Fill.AlphaPercentThousandths is int alpha ? Channel(alpha) : (byte)0xFF,
                    where);
                return;

            case ShapeFillKind.Gradient:
                ModelFill.Gradient gradient = fill.ShouldBeOfType<ModelFill.Gradient>(where);
                gradient.Stops.Select(static stop => stop.Position).ShouldBe([0, 100_000], where);
                gradient.Stops[0].Color.ShouldNotBeNull(where).Color.ShouldBe(Rgb(declared.Fill.Rgb!), where);
                gradient.Stops[1].Color.ShouldNotBeNull(where).Color.ShouldBe(Rgb(declared.Fill.SecondRgb!), where);
                gradient.Shading.ShouldBeOfType<GradientShading.Linear>(where)
                    .Angle.ShouldBe(declared.Fill.AngleUnits, where);
                return;

            default:
                ModelFill.Pattern pattern = fill.ShouldBeOfType<ModelFill.Pattern>(where);
                pattern.Preset.ShouldBe(declared.Fill.PatternPreset, where);
                pattern.Foreground.ShouldNotBeNull(where).Color.ShouldBe(Rgb(declared.Fill.Rgb!), where);
                pattern.Background.ShouldNotBeNull(where).Color.ShouldBe(Rgb(declared.Fill.SecondRgb!), where);
                return;
        }
    }

    private static void AssertLine(ShapeLine? declared, ModelLine? line, string where)
    {
        if (declared is null)
        {
            // A frame with no a:ln takes its lnRef's line, which only `Styled Only` states — and
            // that frame is asserted whole by its own row above.
            return;
        }

        ModelLine actual = line.ShouldNotBeNull(where);
        actual.Width.ShouldBe(declared.WidthEmu, where);
        actual.Cap.ShouldBe(Cap(declared.Cap), where);
        actual.Compound.ShouldBe(Compound(declared.Compound), where);
        actual.Alignment.ShouldBe(Alignment(declared.Alignment), where);

        if (declared.NoFill)
        {
            actual.Fill.ShouldBeOfType<ModelFill.NoFill>(where);
        }
        else if (declared.Rgb is not null)
        {
            actual.Fill.ShouldBeOfType<ModelFill.Solid>(where)
                .Color.ShouldNotBeNull(where)
                .Color.ShouldBe(Rgb(declared.Rgb), where);
        }
        else
        {
            actual.Fill.ShouldBeNull(where);
        }

        if (declared.PresetDash is not null)
        {
            actual.Dash.ShouldBeOfType<LineDash.Preset>(where).Value.ShouldBe(declared.PresetDash, where);
        }
        else if (declared.CustomDash is { Count: > 0 } stops)
        {
            actual.Dash.ShouldBeOfType<LineDash.Custom>(where).Stops
                .ShouldBe(stops.Select(static stop => new DashStop(stop.D, stop.Sp)), where);
        }
        else
        {
            actual.Dash.ShouldBeNull(where);
        }

        actual.Head.ShouldBe(End(declared.Head), where);
        actual.Tail.ShouldBe(End(declared.Tail), where);
    }

    private static void AssertStyle(ShapeStyleRef? declared, StyleMatrixReferences? references, string where)
    {
        if (declared is null)
        {
            references.ShouldBeNull(where);
            return;
        }

        StyleMatrixReferences actual = references.ShouldNotBeNull(where);
        actual.Line.ShouldNotBeNull(where).Index.ShouldBe(declared.LineIndex, where);
        actual.Fill.ShouldNotBeNull(where).Index.ShouldBe(declared.FillIndex, where);
        actual.Effect.ShouldNotBeNull(where).Index.ShouldBe(declared.EffectIndex, where);
        actual.Font.ShouldNotBeNull(where).Index.ShouldBe(
            declared.FontScheme switch
            {
                "major" => FontCollectionIndex.Major,
                "minor" => FontCollectionIndex.Minor,
                _ => FontCollectionIndex.None,
            },
            where);
    }

    private static void AssertText(ShapeText? declared, TextBody? body, string where)
    {
        if (declared is null)
        {
            body.ShouldBeNull(where);
            return;
        }

        TextBody actual = body.ShouldNotBeNull(where);
        BodyProperties properties = actual.Properties;

        properties.LeftInset.ShouldBe(declared.LeftInsetEmu, where);
        properties.TopInset.ShouldBe(declared.TopInsetEmu, where);
        properties.RightInset.ShouldBe(declared.RightInsetEmu, where);
        properties.BottomInset.ShouldBe(declared.BottomInsetEmu, where);
        properties.Wrap.ShouldBe(Wrap(declared.Wrap), where);
        properties.Anchor.ShouldBe(Anchor(declared.Anchor), where);
        properties.AnchorCenter.ShouldBe(declared.AnchorCentre ? true : null, where);
        properties.Vertical.ShouldBe(Vertical(declared.Vertical), where);
        properties.Rotation.ShouldBe(declared.Rotation == 0 ? null : declared.Rotation, where);
        properties.Upright.ShouldBe(declared.Upright, where);
        properties.VerticalOverflow.ShouldBe(Overflow(declared.VerticalOverflow), where);
        properties.HorizontalOverflow.ShouldBe(Overflow(declared.HorizontalOverflow), where);
        properties.Autofit.ShouldBe(Autofit(declared), where);

        // A body declaring no paragraphs is written as ONE paragraph holding only an
        // a:endParaRPr — which is what a producer writes for an empty text box, and which the
        // reader keeps as a paragraph with no runs.
        IReadOnlyList<ShapeParagraph> paragraphs = declared.Paragraphs;
        actual.Paragraphs.Count.ShouldBe(Math.Max(paragraphs.Count, 1), where);

        for (int at = 0; at < paragraphs.Count; at++)
        {
            AssertParagraph(paragraphs[at], actual.Paragraphs[at], $"{where}/p[{at}]");
        }
    }

    private static void AssertParagraph(ShapeParagraph declared, TextParagraph paragraph, string where)
    {
        if (declared.Alignment is null
            && declared.MarginLeft is null
            && declared.Indent is null
            && declared.LineSpacingPercent is null
            && declared.SpaceBeforePoints is null
            && declared.SpaceAfterPoints is null
            && declared.BulletChar is null
            && declared.BulletAutoNumber is null)
        {
            // The generator writes no a:pPr at all, and an a:pPr that said nothing would collapse
            // to the same null — which is the point of the collapse.
            paragraph.Properties.ShouldBeNull(where);
        }
        else
        {
            ParagraphProperties properties = paragraph.Properties.ShouldNotBeNull(where);
            properties.Alignment.ShouldBe(ParagraphAlignment(declared.Alignment), where);
            properties.MarginLeft.ShouldBe(declared.MarginLeft, where);
            properties.Indent.ShouldBe(declared.Indent, where);
            properties.LineSpacing.ShouldBe(
                declared.LineSpacingPercent is int percent
                    ? new TextSpacing(TextSpacingUnit.Percent, percent)
                    : null,
                where);
            properties.SpaceBefore.ShouldBe(
                declared.SpaceBeforePoints is int before
                    ? new TextSpacing(TextSpacingUnit.Points, before)
                    : null,
                where);
            properties.SpaceAfter.ShouldBe(
                declared.SpaceAfterPoints is int after
                    ? new TextSpacing(TextSpacingUnit.Points, after)
                    : null,
                where);

            if (declared.BulletChar is { } glyph)
            {
                properties.Bullet.ShouldBeOfType<TextBullet.Character>(where).Glyph.ShouldBe(glyph, where);
            }
            else if (declared.BulletAutoNumber is { } scheme)
            {
                properties.Bullet.ShouldBeOfType<TextBullet.AutoNumber>(where).Scheme.ShouldBe(scheme, where);
            }
            else
            {
                properties.Bullet.ShouldBeNull(where);
            }
        }

        paragraph.Runs.Count.ShouldBe(declared.Runs.Count, where);
        for (int at = 0; at < declared.Runs.Count; at++)
        {
            AssertRun(declared.Runs[at], paragraph.Runs[at], $"{where}/r[{at}]");
        }
    }

    private static void AssertRun(ShapeRun declared, TextRun run, string where)
    {
        if (declared.Break)
        {
            run.ShouldBeOfType<TextRun.Break>(where);
            return;
        }

        if (declared.FieldType is { } type)
        {
            TextRun.Field field = run.ShouldBeOfType<TextRun.Field>(where);
            field.FieldType.ShouldBe(type, where);
            field.Characters.ShouldBe(declared.Text, where);
        }
        else
        {
            run.ShouldBeOfType<TextRun.Text>(where).Characters.ShouldBe(declared.Text, where);
        }

        if (declared is
            {
                Bold: false,
                Italic: false,
                Underline: null,
                Strike: null,
                Baseline: null,
                SizeHundredths: null,
                Rgb: null,
                Typeface: null,
            })
        {
            // The a:rPr the generator writes for such a run carries only @lang, which FS-19 §7.3
            // does not read — so it collapses to null and "the run carries properties" keeps
            // meaning "the file said something this module reads".
            run.RunProperties.ShouldBeNull(where);
            return;
        }

        TextRunProperties properties = run.RunProperties.ShouldNotBeNull(where);
        properties.Bold.ShouldBe(declared.Bold ? true : null, where);
        properties.Italic.ShouldBe(declared.Italic ? true : null, where);
        properties.Underline.ShouldBe(declared.Underline, where);
        properties.Strike.ShouldBe(declared.Strike, where);
        properties.Baseline.ShouldBe(declared.Baseline, where);
        properties.SizeHundredths.ShouldBe(declared.SizeHundredths, where);

        if (declared.Rgb is { } rgb)
        {
            properties.Color.ShouldNotBeNull(where).Color.ShouldBe(Rgb(rgb), where);
        }
        else
        {
            properties.Color.ShouldBeNull(where);
        }

        // The two theme tokens FS-19 §7.3 names are resolved by the reader against the fixture
        // theme's own a:fontScheme; every other face is the string the file wrote.
        (string? Typeface, FontScheme? Scheme) face = declared.Typeface switch
        {
            "+mn-lt" => ("Calibri", FontScheme.Minor),
            "+mj-lt" => ("Calibri Light", FontScheme.Major),
            _ => (declared.Typeface, null),
        };

        properties.Typeface.ShouldBe(face.Typeface, where);
        properties.TypefaceScheme.ShouldBe(face.Scheme, where);
    }

    // ---- small mappings ---------------------------------------------------------------------

    private static Rgba Rgb(string hex) =>
        Rgba.TryParseRgb(hex, out Rgba colour) ? colour : throw new ArgumentException(hex, nameof(hex));

    private static byte Channel(int percentThousandths) => (byte)Math.Round(
        255.0 * percentThousandths / 100_000,
        MidpointRounding.AwayFromZero);

    private static LineCap? Cap(string? value) => value switch
    {
        "flat" => LineCap.Flat,
        "rnd" => LineCap.Round,
        "sq" => LineCap.Square,
        _ => null,
    };

    private static LineCompound? Compound(string? value) => value switch
    {
        "sng" => LineCompound.SingleLine,
        "dbl" => LineCompound.DoubleLine,
        "thickThin" => LineCompound.ThickThin,
        "thinThick" => LineCompound.ThinThick,
        "tri" => LineCompound.Triple,
        _ => null,
    };

    private static LineAlignment? Alignment(string? value) => value switch
    {
        "ctr" => LineAlignment.Center,
        "in" => LineAlignment.Inset,
        _ => null,
    };

    private static LineEnd? End(ShapeLineEnd? declared) => declared is not ShapeLineEnd end
        ? null
        : new LineEnd(
            end.Type switch
            {
                "triangle" => LineEndType.Triangle,
                "stealth" => LineEndType.Stealth,
                "diamond" => LineEndType.Diamond,
                "oval" => LineEndType.Oval,
                "arrow" => LineEndType.Arrow,
                _ => LineEndType.None,
            },
            Size(end.Width),
            Size(end.Length));

    private static LineEndSize? Size(string? value) => value switch
    {
        "sm" => LineEndSize.Small,
        "med" => LineEndSize.Medium,
        "lg" => LineEndSize.Large,
        _ => null,
    };

    private static TextWrap? Wrap(string? value) => value switch
    {
        "square" => TextWrap.Square,
        "none" => TextWrap.None,
        _ => null,
    };

    private static TextAnchor? Anchor(string? value) => value switch
    {
        "t" => TextAnchor.Top,
        "ctr" => TextAnchor.Center,
        "b" => TextAnchor.Bottom,
        _ => null,
    };

    private static TextVertical? Vertical(string? value) => value switch
    {
        "horz" => TextVertical.Horizontal,
        "vert" => TextVertical.Vertical,
        "vert270" => TextVertical.Vertical270,
        "wordArtVert" => TextVertical.WordArtVertical,
        "eaVert" => TextVertical.EastAsianVertical,
        "mongolianVert" => TextVertical.MongolianVertical,
        "wordArtVertRtl" => TextVertical.WordArtVerticalRightToLeft,
        _ => null,
    };

    private static TextOverflow? Overflow(string? value) => value switch
    {
        "overflow" => TextOverflow.Overflow,
        "clip" => TextOverflow.Clip,
        "ellipsis" => TextOverflow.Ellipsis,
        _ => null,
    };

    private static TextAlignment? ParagraphAlignment(string? value) => value switch
    {
        "l" => TextAlignment.Left,
        "ctr" => TextAlignment.Center,
        "r" => TextAlignment.Right,
        "just" => TextAlignment.Justify,
        "dist" => TextAlignment.Distributed,
        _ => null,
    };

    private static TextAutofit? Autofit(ShapeText declared) => declared.Autofit switch
    {
        ShapeAutofit.None => new TextAutofit(TextAutofitKind.None, null, null),
        ShapeAutofit.Normal => new TextAutofit(TextAutofitKind.Normal, declared.FontScale, null),
        ShapeAutofit.Shape => new TextAutofit(TextAutofitKind.Shape, null, null),
        _ => null,
    };

    private static DrawingFrameKind Expected(ShapeFrame frame) => frame.Element switch
    {
        ShapeFrameElement.Connector => DrawingFrameKind.Connector,
        ShapeFrameElement.Group => DrawingFrameKind.GroupShape,
        _ => frame.TextBox ? DrawingFrameKind.TextBox : DrawingFrameKind.Shape,
    };

    private static (string? Typeface, FontScheme? Scheme) Face(TextParagraph paragraph)
    {
        TextRunProperties properties = paragraph.Runs.ShouldHaveSingleItem()
            .RunProperties.ShouldNotBeNull();
        return (properties.Typeface, properties.TypefaceScheme);
    }

    private static T Content<T>(
        string name,
        string fixture = ShapeFixtures.ShapesBasic,
        string sheet = ShapeCatalogue.BasicSheetName)
        where T : DrawingContent =>
        Frames(fixture, sheet)
            .Single(frame => string.Equals(frame.Name, name, StringComparison.Ordinal))
            .Content
            .ShouldBeOfType<T>(name);

    private static IReadOnlyList<DrawingFrame> Frames(string fixture, string sheet)
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(fixture);
        return run.Workbook.Sheets
            .Single(candidate => string.Equals(candidate.Name, sheet, StringComparison.Ordinal))
            .Drawings;
    }
}
