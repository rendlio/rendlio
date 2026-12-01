using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="DrawingFrames"/> over models built here — FS-03 §14's frame → occurrence mapping,
/// one frame at a time.
/// </summary>
/// <remarks>
/// <para><b>What this file can prove and what it cannot.</b> Driving the pass over a model built in
/// the test settles the mapping: which id each kind earns, which status <c>@hidden</c> moves, and
/// what the location carries. It cannot settle that anything calls the pass — a mapping nobody
/// invokes is perfect and reports nothing, which is exactly the state RE-784 left the seven ids in.
/// The wiring is <c>Rendlio.Engine.Tests.DrawingFlaggingFixtureTests</c>', over committed bytes and
/// the whole command.</para>
/// <para><b>One frame per case, deliberately.</b> Over a whole model only the <em>union</em> of the
/// ids is observable, and a union cannot see two rows whose ids were swapped — the mistake a
/// seven-armed switch invites. So each arm is driven alone, which is the same reason
/// <c>Rendlio.Charts.ChartParts.Add</c> is internal rather than private.</para>
/// </remarks>
public sealed class DrawingFramesTests
{
    /// <summary>Every kind the pass reports, with the id FS-03 §14's table gives it.</summary>
    public static TheoryData<DrawingFrameKind, GraphicFrameContent, string> ReportedKinds => new()
    {
        { DrawingFrameKind.Picture, GraphicFrameContent.None, Features.F_IMG_Picture },
        { DrawingFrameKind.Shape, GraphicFrameContent.None, Features.F_LAY_Shape },
        { DrawingFrameKind.TextBox, GraphicFrameContent.None, Features.F_LAY_Textbox },
        { DrawingFrameKind.Connector, GraphicFrameContent.None, Features.F_LAY_Connector },
        { DrawingFrameKind.GroupShape, GraphicFrameContent.None, Features.F_LAY_GroupShape },
        { DrawingFrameKind.GraphicFrame, GraphicFrameContent.SmartArt, Features.F_LAY_Smartart },
    };

    /// <summary>Every kind the pass is silent about, and the section that owns each silence.</summary>
    public static TheoryData<DrawingFrameKind, GraphicFrameContent> UnreportedKinds => new()
    {
        // FS-05 §12's: already W4021 plus a per-construct entry, and a second one here would
        // double every construct's count.
        { DrawingFrameKind.GraphicFrame, GraphicFrameContent.Chart },

        // FS-03 §14: a table, an OLE object or a @uri nothing names; an ISF/ink part; and an
        // anchor whose content child the reader does not recognise. None has an F-LAY-* row, and
        // RE-1228 is the front that decides them.
        { DrawingFrameKind.GraphicFrame, GraphicFrameContent.Other },
        { DrawingFrameKind.ContentPart, GraphicFrameContent.None },
        { DrawingFrameKind.Unknown, GraphicFrameContent.None },
    };

    [Theory]
    [MemberData(nameof(ReportedKinds))]
    public void Each_reported_kind_earns_its_own_id(
        DrawingFrameKind kind,
        GraphicFrameContent graphic,
        string id)
    {
        CompatibilityReport report = Report(Frame(kind, graphic));

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(id);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [MemberData(nameof(UnreportedKinds))]
    public void Each_unreported_kind_records_nothing(DrawingFrameKind kind, GraphicFrameContent graphic) =>
        Report(Frame(kind, graphic)).Features.ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(ReportedKinds))]
    public void A_hidden_frame_of_any_kind_is_skipped_rather_than_unsupported(
        DrawingFrameKind kind,
        GraphicFrameContent graphic,
        string id)
    {
        // FS-03 OPEN-50: a hidden frame covers no cell and extends nothing, so it is not a loss.
        // Asserted for every kind rather than once, because the status is decided before the kind
        // switch and a later arm could quietly stop honouring it.
        FeatureEntry entry = Report(Frame(kind, graphic) with { Hidden = true })
            .Features
            .ShouldHaveSingleItem();

        entry.Id.ShouldBe(id);
        entry.Status.ShouldBe(FeatureStatus.Skipped);
    }

    [Fact]
    public void The_location_is_the_sheet_the_anchor_corner_and_the_frame_name()
    {
        // The markup's xdr:col/xdr:row are 0-based and the model adds one, so a frame the reader
        // hands over as (Col1 2, Row1 7) is at B7 — the conversion is the reader's and this is the
        // formatting. FS-09 §2's three components, all filled.
        ReportLocation location = Report(Frame(DrawingFrameKind.Picture, GraphicFrameContent.None))
            .Features
            .ShouldHaveSingleItem()
            .Locations
            .ShouldHaveSingleItem();

        location.Sheet.ShouldBe("Sheet1");
        location.Ref.ShouldBe("B7");
        location.ObjectId.ShouldBe("Frame");
    }

    [Fact]
    public void An_absolute_anchor_states_no_cell_and_is_given_none()
    {
        // Substituting a zero for an absent xdr:from would put the frame at A1, a position the file
        // never gave it — the same refusal DrawingAnchor's own remarks make about defaulting.
        DrawingFrame frame = Frame(DrawingFrameKind.Shape, GraphicFrameContent.None) with
        {
            Anchor = new DrawingAnchor(
                DrawingAnchorKind.Absolute,
                From: null,
                To: null,
                Position: new EmuVector(0, 3_556_000),
                Extent: new EmuVector(714_375, 508_000)),
        };

        ReportLocation location = Report(frame).Features.ShouldHaveSingleItem()
            .Locations.ShouldHaveSingleItem();

        location.Sheet.ShouldBe("Sheet1");
        location.Ref.ShouldBeNull();
        location.ObjectId.ShouldBe("Frame");
    }

    [Fact]
    public void An_unnamed_frame_is_still_reported_and_still_names_its_sheet()
    {
        // xdr:cNvPr/@name is optional, and a frame without one is still a frame the page loses.
        // ReportLocation refuses to exist with all three components null, so this is also the
        // assertion that the sheet alone is enough to build one.
        DrawingFrame unnamed = Frame(DrawingFrameKind.Connector, GraphicFrameContent.None) with
        {
            Name = null,
        };

        ReportLocation location = Report(unnamed)
            .Features
            .ShouldHaveSingleItem()
            .Locations
            .ShouldHaveSingleItem();

        location.Sheet.ShouldBe("Sheet1");
        location.ObjectId.ShouldBeNull();
    }

    [Fact]
    public void Two_frames_of_one_kind_are_two_occurrences_on_one_entry()
    {
        // Per frame, not per part and not per kind-per-sheet: two rectangles are two rectangles
        // missing from the page. The distinct locations are what make the count checkable.
        DrawingFrame first = Frame(DrawingFrameKind.Shape, GraphicFrameContent.None);
        DrawingFrame second = first with
        {
            Name = "Second",
            Anchor = first.Anchor with { From = new DrawingAnchorCell(4, 0, 9, 0) },
        };

        FeatureEntry entry = Report(first, second).Features.ShouldHaveSingleItem();

        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Ref).ShouldBe(["B7", "D9"]);
    }

    [Fact]
    public void A_sheet_with_no_drawing_records_nothing_at_all()
    {
        // The arm every ordinary workbook takes. Without it a pass that reported one occurrence per
        // SHEET rather than per frame would pass every other assertion in this file.
        Report().Features.ShouldBeEmpty();
    }

    [Fact]
    public void The_pass_is_null_checked_on_both_arguments()
    {
        var report = new ReportBuilder(GuardedRun.Messages);

        Should.Throw<ArgumentNullException>(() => DrawingFrames.Report(null!, report));
        Should.Throw<ArgumentNullException>(() => DrawingFrames.Report(Workbook(), null!));
    }

    private static DrawingFrame Frame(DrawingFrameKind kind, GraphicFrameContent graphic) => new(
        kind,
        graphic,
        new DrawingAnchor(
            DrawingAnchorKind.TwoCell,
            From: new DrawingAnchorCell(2, 0, 7, 0),
            To: new DrawingAnchorCell(5, 0, 11, 0),
            Position: null,
            Extent: null),
        Name: "Frame",
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null);

    private static CompatibilityReport Report(params DrawingFrame[] frames)
    {
        var builder = new ReportBuilder(GuardedRun.Messages);
        DrawingFrames.Report(Workbook(frames), builder);
        return GraphRun.Seal(builder);
    }

    private static WorkbookModel Workbook(params DrawingFrame[] frames) => new(
        DateSystem.Date1900,
        [
            new Sheet(
                Index: 0,
                SheetId: 1,
                Name: "Sheet1",
                SheetKind.Worksheet,
                SheetVisibility.Visible,
                RightToLeft: false,
                SheetFormat.Unspecified,
                Columns: [],
                Rows: [],
                Merges: [],
                Hyperlinks: [],
                ConditionalFormatting: [],
                ConditionalFormattingExtensions: [],
                SparklineGroups: [],
                Print: null,
                SheetDetections.None,
                Drawings: frames),
        ],
        DefinedNames: [],
        DocProps: null,
        WorkbookDetections.None);
}
