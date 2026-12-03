using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19's five fixtures read back through the real parse: the frames
/// <c>Rendlio.Ooxml.DrawingReader</c> takes out of each committed package, against the declaration
/// <see cref="ShapeCatalogue"/> wrote them from.
/// </summary>
/// <remarks>
/// <para>
/// <b>What can be asserted at this phase, and what cannot.</b> Nothing in the tree reads a
/// <c>a:prstGeom</c>, an <c>a:solidFill</c> or an <c>xdr:txBody</c> yet — the model's shape records
/// are RE-1162 phase 2's — so these assertions are over exactly what the reader publishes today:
/// how many frames each part yields, which content element each one is, its <c>cNvPr/@name</c>, its
/// <c>@hidden</c> flag and its anchor kind. That is not a thin claim. It is the whole of FS-03 §14's
/// current reading of a drawing part, and it is what a fixture's <em>bytes</em> have to survive
/// before any later phase can assert anything richer about them.
/// </para>
/// <para>
/// <b>The declaration is the expectation, not a second transcription.</b> Every count below is
/// derived from <see cref="ShapeCatalogue"/>'s own frame lists rather than written out as a literal,
/// so a fixture that gained or lost a frame moves both sides together and this suite stays true —
/// while the checks that a literal <em>would</em> have caught are made directly instead: the
/// <c>mc:AlternateContent</c> arm, the group-as-one-frame arm, the hidden flags and the anchor-kind
/// census each name the thing they are about.
/// </para>
/// </remarks>
public sealed class ShapeFixtureTests
{
    /// <summary>Every shape fixture, for the theories below.</summary>
    public static TheoryData<string> Fixtures => [.. ShapeFixtures.All];

    /// <summary>
    /// Each part yields one frame per declared top-level frame — a group's members are not
    /// separately anchored, and an <c>mc:AlternateContent</c>'s two branches are one frame.
    /// </summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_declared_top_level_frame_arrives_as_exactly_one_frame(string fixture)
    {
        foreach (ShapeSheet declared in ShapeFixtures.Sheets(fixture))
        {
            Frames(fixture, declared.Name).Count.ShouldBe(declared.Frames.Count, $"{fixture}/{declared.Name}");
        }
    }

    /// <summary>
    /// Each frame's content element and its <c>cNvPr/@name</c>, in document order — which is the
    /// order FS-19 §10 paints them in and the order the reader publishes.
    /// </summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_frames_kind_and_name_survive_the_round_trip(string fixture)
    {
        foreach (ShapeSheet declared in ShapeFixtures.Sheets(fixture))
        {
            IReadOnlyList<DrawingFrame> parsed = Frames(fixture, declared.Name);

            for (int at = 0; at < declared.Frames.Count; at++)
            {
                ShapeFrame expected = declared.Frames[at];
                DrawingFrame actual = parsed[at];
                string where = $"{fixture}/{declared.Name}[{at}]";

                actual.Kind.ShouldBe(Expected(expected), where);
                actual.Name.ShouldBe(expected.Name, where);
                actual.Hidden.ShouldBe(expected.Hidden, where);
                actual.Graphic.ShouldBe(GraphicFrameContent.None, where);

                // None of these five fixtures carries a picture or a chart, so both part names are
                // null throughout — stated rather than left implicit, because a frame that started
                // resolving one would mean a generator that had started writing an r:embed.
                actual.ChartPartName.ShouldBeNull(where);
                actual.ImagePartName.ShouldBeNull(where);
            }
        }
    }

    /// <summary>
    /// The three anchor kinds resolve to the three anchor elements, and <c>shapes-basic</c> carries
    /// one of each.
    /// </summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_frames_anchor_kind_and_corners_survive_the_round_trip(string fixture)
    {
        foreach (ShapeSheet declared in ShapeFixtures.Sheets(fixture))
        {
            IReadOnlyList<DrawingFrame> parsed = Frames(fixture, declared.Name);

            for (int at = 0; at < declared.Frames.Count; at++)
            {
                ShapeAnchor expected = declared.Frames[at].Anchor;
                DrawingAnchor actual = parsed[at].Anchor;
                string where = $"{fixture}/{declared.Name}[{at}]";

                actual.Kind.ShouldBe(Expected(expected.Kind), where);

                if (expected.From is ShapeCorner from)
                {
                    actual.From.ShouldNotBeNull(where);
                    actual.From!.Value.Col1.ShouldBe(from.Col1, where);
                    actual.From!.Value.Row1.ShouldBe(from.Row1, where);
                }

                if (expected.To is ShapeCorner to)
                {
                    actual.To.ShouldNotBeNull(where);
                    actual.To!.Value.Col1.ShouldBe(to.Col1, where);
                    actual.To!.Value.Row1.ShouldBe(to.Row1, where);
                }

                if (expected.Position is ShapeEmu position)
                {
                    actual.Position.ShouldBe(new EmuVector(position.XEmu, position.YEmu), where);
                }

                if (expected.Extent is ShapeEmu extent)
                {
                    actual.Extent.ShouldBe(new EmuVector(extent.XEmu, extent.YEmu), where);
                }
            }
        }
    }

    /// <summary>
    /// <c>LAY/shapes-basic</c> states one of each anchor element, so §14's three bullets are each
    /// reached by a real frame rather than by two frames and an argument.
    /// </summary>
    [Fact]
    public void Shapes_basic_carries_one_frame_of_each_anchor_kind()
    {
        IReadOnlyList<DrawingFrame> frames =
            Frames(ShapeFixtures.ShapesBasic, ShapeCatalogue.BasicSheetName);

        frames.Count(static frame => frame.Anchor.Kind == DrawingAnchorKind.OneCell).ShouldBe(1);
        frames.Count(static frame => frame.Anchor.Kind == DrawingAnchorKind.Absolute).ShouldBe(1);
        frames.Count(static frame => frame.Anchor.Kind == DrawingAnchorKind.TwoCell)
            .ShouldBe(frames.Count - 2);
    }

    /// <summary>
    /// The <c>mc:AlternateContent</c> shape arrives once, and it is the <c>mc:Fallback</c> branch.
    /// </summary>
    /// <remarks>
    /// The Choice requires <c>a14</c> — Office 2010 DrawingML — which is outside
    /// <c>OoxmlNamespaces.Understood</c>, so FS-01 §2.3 rejects it. The two branches carry different
    /// <c>cNvPr/@name</c> values, so which one was taken is visible in the answer and not only in
    /// the count: a reader that took the Choice would give <c>Alternate Rect (a14)</c>, and one that
    /// read past the wrapper entirely would give both.
    /// </remarks>
    [Fact]
    public void The_alternate_content_shape_arrives_as_one_frame_from_the_fallback()
    {
        IReadOnlyList<DrawingFrame> frames =
            Frames(ShapeFixtures.ShapesBasic, ShapeCatalogue.BasicSheetName);

        frames.Count(static frame => frame.Name is not null
            && frame.Name.StartsWith("Alternate Rect", StringComparison.Ordinal))
            .ShouldBe(1);

        frames.Select(static frame => frame.Name).ShouldContain("Alternate Rect");
        frames.Select(static frame => frame.Name).ShouldNotContain("Alternate Rect (a14)");
    }

    /// <summary>
    /// A group is one frame, whatever it holds — including the group that holds another group.
    /// </summary>
    /// <remarks>
    /// <c>LAY/group-shapes</c> declares five top-level groups holding fourteen members between
    /// them — thirteen leaves and one group, nested inside <c>Nested Outer</c>. So a reader that
    /// descended every subtree would publish nineteen frames and one that descended a single level
    /// and stopped would publish seventeen, against the five this fixture is. The numbers here are
    /// prose; each of the three readings is derived from the declarations below and compared, so a
    /// fixture edit moves the assertions with it and only this sentence goes stale.
    /// </remarks>
    [Fact]
    public void A_group_is_one_frame_however_deeply_it_nests()
    {
        IReadOnlyList<ShapeFrame> declared = ShapeCatalogue.GroupSheet.Frames;
        IReadOnlyList<DrawingFrame> parsed =
            Frames(ShapeFixtures.GroupShapes, ShapeCatalogue.GroupSheetName);

        parsed.Count.ShouldBe(declared.Count);
        parsed.ShouldAllBe(frame => frame.Kind == DrawingFrameKind.GroupShape);

        int members = declared.Sum(Members);
        int direct = declared.Sum(static frame => frame.Members?.Count ?? 0);
        members.ShouldBeGreaterThan(declared.Count, "the fixture would not separate the two readings");
        members.ShouldBeGreaterThan(direct, "the nested group would not separate a full descent from a shallow one");
        parsed.Count.ShouldNotBe(declared.Count + members);
        parsed.Count.ShouldNotBe(declared.Count + direct);

        // The nested group is the member that makes the recursion observable rather than incidental.
        declared.SelectMany(static frame => frame.Members ?? [])
            .Count(static member => member.Element == ShapeFrameElement.Group)
            .ShouldBe(1);
    }

    /// <summary>
    /// A hidden member of a group does not become a frame of its own, and a hidden top-level frame
    /// does — carrying its flag.
    /// </summary>
    [Fact]
    public void The_hidden_flag_is_read_at_the_frames_own_depth()
    {
        Frames(ShapeFixtures.ShapesBasic, ShapeCatalogue.BasicSheetName)
            .Where(static frame => frame.Hidden)
            .Select(static frame => frame.Name)
            .ShouldBe(["Hidden Rect"]);

        // The group fixture's hidden member is inside `Filled Group`, so no frame of that part is
        // hidden: the group itself is not, and the member is not a frame. That is the same rule
        // `DrawingReader` states for a group's cNvPr — the first one inside the subtree is the
        // group's own — asserted from the other side.
        Frames(ShapeFixtures.GroupShapes, ShapeCatalogue.GroupSheetName)
            .ShouldAllBe(frame => !frame.Hidden);

        ShapeCatalogue.GroupSheet.Frames
            .SelectMany(static frame => frame.Members ?? [])
            .Count(static member => member.Hidden)
            .ShouldBe(1);
    }

    /// <summary>
    /// Two independent parses of the same committed bytes produce the same frames (FS-00 §3 R4).
    /// </summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Two_parses_of_one_package_produce_the_same_frames(string fixture)
    {
        foreach (ShapeSheet declared in ShapeFixtures.Sheets(fixture))
        {
            IReadOnlyList<DrawingFrame> first = Frames(fixture, declared.Name);
            IReadOnlyList<DrawingFrame> second = Frames(fixture, declared.Name);

            first.Select(static frame => $"{frame.Kind}|{frame.Name}|{frame.Hidden}|{frame.Anchor.Kind}")
                .ShouldBe(
                    second.Select(static frame => $"{frame.Kind}|{frame.Name}|{frame.Hidden}|{frame.Anchor.Kind}"),
                    $"{fixture}/{declared.Name}");
        }
    }

    /// <summary>
    /// The packages parse cleanly: no drawing-part warning, and every sheet the declaration names is
    /// in the model.
    /// </summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_shape_fixture_parses_without_a_drawing_warning(string fixture)
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(fixture);

        run.Workbook.Sheets.Select(static sheet => sheet.Name)
            .ShouldBe(ShapeFixtures.Sheets(fixture).Select(static sheet => sheet.Name), fixture);

        // W2010 is the one code DrawingReader raises — a coordinate outside its lexical space. A
        // fixture that raised one would be a fixture whose anchors are not the ones it declares.
        run.ParseReport.Warnings
            .Where(static warning => string.Equals(warning.Code, "W2010", StringComparison.Ordinal))
            .ShouldBeEmpty(fixture);
    }

    /// <summary>
    /// Every frame earns the occurrence FS-03 §14's pass gives its kind today — <c>unsupported</c>,
    /// or <c>skipped</c> for a hidden one — and FS-19 §11 is what replaces that pass when layer 7
    /// paints.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This is the fixtures' report-side baseline, and it is deliberately the current engine's.</b>
    /// Nothing draws a frame yet, so what these five workbooks are worth at this milestone is the
    /// honest flag: fifteen shapes, eighteen text boxes, forty-two lines and connectors, five groups
    /// and nine rotated frames, every one of them named in the report with the sheet it sits on and
    /// its own <c>cNvPr/@name</c>. A rendering phase that starts drawing them moves these entries
    /// from <c>unsupported</c> to <c>rendered</c>, and this is the row it moves from.
    /// </para>
    /// <para>
    /// <b>The expectation is the declaration, again.</b> Each id's count is derived from
    /// <see cref="ShapeCatalogue"/>'s own frame list rather than written out, so a fixture that gains
    /// a frame moves both sides. What is written out is the <em>rule</em> — which kind earns which
    /// id, and that <c>@hidden</c> is the only thing that moves a frame off <c>unsupported</c>.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_frame_earns_the_occurrence_its_kind_gives_it_today(string fixture)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        var builder = new ReportBuilder(LayoutFixtureRun.ParseMessages);
        DrawingFrames.Report(parse.Workbook, builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        IReadOnlyList<ShapeFrame> declared =
            [.. ShapeFixtures.Sheets(fixture).SelectMany(static sheet => sheet.Frames)];

        foreach (IGrouping<string, ShapeFrame> byId in declared.GroupBy(Id, StringComparer.Ordinal))
        {
            foreach (IGrouping<FeatureStatus, ShapeFrame> byStatus in byId.GroupBy(Status))
            {
                report.Features
                    .Single(entry => string.Equals(entry.Id, byId.Key, StringComparison.Ordinal)
                        && entry.Status == byStatus.Key)
                    .Count
                    .ShouldBe(byStatus.Count(), $"{fixture}: {byId.Key} {byStatus.Key}");
            }
        }

        // No id beyond the ones the declaration accounts for: a frame kind this generator does not
        // write — a picture, a chart, a SmartArt frame — would add one, and none of these five
        // carries any.
        report.Features.Select(static entry => entry.Id)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(declared.Select(Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), fixture);
    }

    /// <summary>The registry id FS-03 §14's table gives a declared frame's kind.</summary>
    private static string Id(ShapeFrame frame) => Expected(frame) switch
    {
        DrawingFrameKind.TextBox => Features.F_LAY_Textbox,
        DrawingFrameKind.Connector => Features.F_LAY_Connector,
        DrawingFrameKind.GroupShape => Features.F_LAY_GroupShape,
        _ => Features.F_LAY_Shape,
    };

    /// <summary>
    /// The status FS-03 §14 gives a frame at this milestone: <c>skipped</c> for a hidden one,
    /// <c>unsupported</c> for every other, because nothing draws it.
    /// </summary>
    private static FeatureStatus Status(ShapeFrame frame) =>
        frame.Hidden ? FeatureStatus.Skipped : FeatureStatus.Unsupported;

    private static int Members(ShapeFrame frame) =>
        frame.Members is null ? 0 : frame.Members.Sum(static member => 1 + Members(member));

    private static DrawingFrameKind Expected(ShapeFrame frame) => frame.Element switch
    {
        ShapeFrameElement.Connector => DrawingFrameKind.Connector,
        ShapeFrameElement.Group => DrawingFrameKind.GroupShape,
        _ => frame.TextBox ? DrawingFrameKind.TextBox : DrawingFrameKind.Shape,
    };

    private static DrawingAnchorKind Expected(ShapeAnchorKind kind) => kind switch
    {
        ShapeAnchorKind.OneCell => DrawingAnchorKind.OneCell,
        ShapeAnchorKind.Absolute => DrawingAnchorKind.Absolute,
        _ => DrawingAnchorKind.TwoCell,
    };

    private static IReadOnlyList<DrawingFrame> Frames(string fixture, string sheet)
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(fixture);
        return run.Workbook.Sheets
            .Single(candidate => string.Equals(candidate.Name, sheet, StringComparison.Ordinal))
            .Drawings;
    }
}
