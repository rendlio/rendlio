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
    /// <summary>What <c>[Content_Types].xml</c> calls a <c>ctrlProp</c> part.</summary>
    private const string ControlPropertiesType = "application/vnd.ms-excel.controlproperties+xml";

    /// <summary>
    /// One control's properties part. Never opened (FS-01 §2.4), so its content only has to be
    /// well formed — it is here because a package that declares a part and omits it is a different
    /// test's subject.
    /// </summary>
    private const string ControlProperties =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><formControlPr xmlns="http://schemas.microsoft.com/office/spreadsheetml/2009/9/main" objectType="Button" lockText="1"/>""";

    /// <summary>Every kind the pass reports, with the id FS-03 §14's table gives it.</summary>
    public static TheoryData<DrawingFrameKind, GraphicFrameContent, string> ReportedKinds => new()
    {
        { DrawingFrameKind.GraphicFrame, GraphicFrameContent.SmartArt, Features.F_LAY_Smartart },

        // FS-03 §14: an @uri nothing names, and a drawing by hand.
        { DrawingFrameKind.GraphicFrame, GraphicFrameContent.Other, Features.F_LAY_Shape },
        { DrawingFrameKind.ContentPart, GraphicFrameContent.None, Features.F_LAY_Shape },
    };

    /// <summary>Every kind the pass is silent about, and the section that owns each silence.</summary>
    public static TheoryData<DrawingFrameKind, GraphicFrameContent> UnreportedKinds => new()
    {
        // FS-19 §11's split, from the side that gave the rows up: "a frame kind layer 7 draws is
        // reported by the layer at the moment of drawing; the pre-render emitter reports only the
        // kinds it does not yet draw, and stops reporting a kind when its rendering child lands."
        // RE-1162 phase 4a is that child for these four kinds' outlines and phase 5 for a text
        // box's body, and `Rendlio.Layout.ShapeFramePainter` records `F-LAY-shape`,
        // `F-LAY-textbox`, `F-LAY-connector` and `F-LAY-group-shape` at the grade each frame's own
        // rules earn — a text box being §11's "two true sentences about one object", both the
        // layer's.
        { DrawingFrameKind.Shape, GraphicFrameContent.None },
        { DrawingFrameKind.TextBox, GraphicFrameContent.None },
        { DrawingFrameKind.Connector, GraphicFrameContent.None },
        { DrawingFrameKind.GroupShape, GraphicFrameContent.None },

        // The same rule from RE-1248, the child that made a picture draw: FS-03 §14.1's arm,
        // `Rendlio.Layout.PictureFramePainter`, records every picture's F-IMG-picture — drawn,
        // approximated, unprinted, hidden or byteless — so this pass records none of them.
        { DrawingFrameKind.Picture, GraphicFrameContent.None },

        // And for FS-03 §14.2's arm, `Rendlio.Layout.SlicerFrames`, which draws a slicer and a timeline.
        { DrawingFrameKind.GraphicFrame, GraphicFrameContent.Slicer },
        { DrawingFrameKind.GraphicFrame, GraphicFrameContent.Timeline },

        // FS-05 §12's: already W4021 plus a per-construct entry, and a second one here would
        // double every construct's count.
        { DrawingFrameKind.GraphicFrame, GraphicFrameContent.Chart },
        { DrawingFrameKind.GraphicFrame, GraphicFrameContent.NewerChart },

        // FS-03 §14.3's: layer 7 records an object when it draws it.
        { DrawingFrameKind.EmbeddedObject, GraphicFrameContent.None },

        // An anchor whose content child the schema does not know holds nothing that Excel draws.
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

    /// <summary>
    /// A hidden frame's <c>detail</c> is FS-03 OPEN-50's sentence about the flag, not the sentence
    /// its kind earns when Excel does show it.
    /// </summary>
    /// <remarks>
    /// The status and the detail are settled in two different places — the status above the kind
    /// switch, the sentence inside <c>Detail</c> — so the Fact above cannot see a pass that grades
    /// a hidden frame <c>skipped</c> and then hands its reader the kind's own "nothing is drawn for
    /// it at this milestone" sentence, which is a statement about a frame Excel shows and a
    /// milestone this one would have outlived. Both halves are asserted, because either alone is
    /// weak: that the flag is named at all, and that the sentence is <em>not</em> the one the same
    /// frame earns visible — the second is what fails if the two ever collapse into one string.
    /// <para><b>Over every reported kind, because only one of them was ever held on its own.</b> A
    /// picture's hidden sentence was pinned for its three byte sources while a text box and a
    /// SmartArt diagram had nothing; pictures and text boxes have since left this pass (RE-1248 and
    /// RE-1162 phase 5 — the picture arm's and the shape painter's own tests hold theirs), and
    /// reading <see cref="ReportedKinds"/> rather than listing the kinds is what keeps that gap from
    /// reopening for the next kind added to it.</para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(ReportedKinds))]
    public void A_hidden_frames_detail_is_the_flags_sentence_and_not_its_kinds(
        DrawingFrameKind kind,
        GraphicFrameContent graphic,
        string id)
    {
        string? shown = Report(Frame(kind, graphic)).Features.ShouldHaveSingleItem().Detail;

        FeatureEntry hidden = Report(Frame(kind, graphic) with { Hidden = true })
            .Features
            .ShouldHaveSingleItem();

        hidden.Id.ShouldBe(id);
        hidden.Detail.ShouldNotBeNull().ShouldContain("xdr:cNvPr/@hidden");
        hidden.Detail.ShouldNotBe(shown);
    }

    [Fact]
    public void The_location_is_the_sheet_the_anchor_corner_and_the_frame_name()
    {
        // The markup's xdr:col/xdr:row are 0-based and the model adds one, so a frame the reader
        // hands over as (Col1 2, Row1 7) is at B7 — the conversion is the reader's and this is the
        // formatting. FS-09 §2's three components, all filled.
        ReportLocation location = Report(Frame(DrawingFrameKind.GraphicFrame, GraphicFrameContent.SmartArt))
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
        DrawingFrame frame = Frame(DrawingFrameKind.GraphicFrame, GraphicFrameContent.SmartArt) with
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
        DrawingFrame unnamed = Frame(DrawingFrameKind.GraphicFrame, GraphicFrameContent.SmartArt) with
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
        // Per frame, not per part and not per kind-per-sheet: two diagrams are two diagrams missing
        // from the page. The distinct locations are what make the count checkable.
        DrawingFrame first = Frame(DrawingFrameKind.GraphicFrame, GraphicFrameContent.SmartArt);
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

    /// <summary>
    /// <see cref="DrawingFrames.Locate"/> — public surface since FS-03 §12's layer 7 composes it too
    /// — answers with exactly the location this pass publishes for the same frame.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The reason the member is public at all is that two callers must agree: a frame the report
    /// flags and the same frame a painter draws have to name one place, or one frame carries two
    /// identities in one report. That is a claim about the pair, so it is asserted against the pass's
    /// own output rather than against a literal — a change to the composition that moved both would
    /// still be caught by the components below, and a change that moved one would be caught here.
    /// </para>
    /// <para>
    /// An <c>xdr:absoluteAnchor</c> is the arm the cell-anchored fixtures cannot reach: it states no
    /// corner, and the <c>ref</c> is left out rather than given <c>A1</c>.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_public_locate_answers_exactly_what_the_pass_publishes()
    {
        // A SmartArt diagram, because it is a kind this pass still reports (FS-19 §11) and the claim
        // is about `Locate`, which every kind goes through — including the five the layer took over,
        // whose own occurrences are written at exactly this location.
        DrawingFrame frame = Frame(DrawingFrameKind.GraphicFrame, GraphicFrameContent.SmartArt);
        Sheet sheet = Workbook(frame).Sheets.ShouldHaveSingleItem();
        ReportLocation published = Report(frame).Features.ShouldHaveSingleItem().Locations.ShouldHaveSingleItem();

        DrawingFrames.Locate(sheet, frame).ShouldBe(published);
        published.Sheet.ShouldBe("Sheet1");
        published.Ref.ShouldBe("B7");
        published.ObjectId.ShouldBe("Frame");

        ReportLocation absolute = DrawingFrames.Locate(sheet, frame with { Anchor = frame.Anchor with { From = null } });

        absolute.Ref.ShouldBeNull();
        absolute.Sheet.ShouldBe("Sheet1");
        absolute.ObjectId.ShouldBe("Frame");

        Should.Throw<ArgumentNullException>(() => DrawingFrames.Locate(null!, frame));
        Should.Throw<ArgumentNullException>(() => DrawingFrames.Locate(sheet, null!));
    }

    [Fact]
    public void A_form_control_is_attributed_to_the_sheet_whose_part_declared_it()
    {
        // The one claim the committed fixture cannot make: LAY/form-control-flagged has a single
        // sheet, so a pass that reported EVERY ctrlProp in the package on EVERY sheet it read would
        // satisfy it exactly. Two sheets are what tell the two apart — without the part.Source
        // filter this package's two controls become four occurrences, two of them on a sheet that
        // declares none.
        FeatureEntry entry = Controls().Features
            .Where(static entry => entry.Id == Features.F_LAY_FormControl)
            .ToList()
            .ShouldHaveSingleItem();

        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(2);

        entry.Locations.Select(static location => (location.Sheet, location.ObjectId)).ShouldBe(
            [("Sheet1", "xl/ctrlProps/ctrlProp1.xml"), ("Sheet1", "xl/ctrlProps/ctrlProp2.xml")],
            ignoreOrder: true);
    }

    [Fact]
    public void A_sheet_that_declares_no_control_records_none_of_the_packages_controls()
    {
        // The control arm of the assertion above, stated on its own because it is the half that is
        // wrong rather than merely miscounted: Sheet2 of that package declares no ctrlProp
        // relationship at all, and an occurrence on it would name a sheet the file never put a
        // control on. Scoped to this id — Sheet2 is an ordinary empty worksheet and other FS-01
        // entries locate themselves on it, which is not what this claim is about.
        Controls().Features
            .Where(static entry => entry.Id == Features.F_LAY_FormControl)
            .SelectMany(static entry => entry.Locations)
            .Where(static location => string.Equals(location.Sheet, "Sheet2", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    [Fact]
    public void Two_controls_on_one_sheet_are_two_occurrences_and_not_one()
    {
        // One part per control is FS-03 §14's rule, so Sheet1's second ctrlProp is a second
        // sentence at a second location. A pass that reported once per sheet-with-controls would
        // still satisfy both assertions above if they had been written over one control.
        Controls().Features
            .Where(static entry => entry.Id == Features.F_LAY_FormControl)
            .ToList()
            .ShouldHaveSingleItem()
            .Locations
            .Select(static location => location.ObjectId)
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBe(2);
    }

    /// <summary>
    /// The shapes of the legacy drawing are the controls, and the <c>ctrlProp</c> parts of the same sheet are
    /// not counted beside them.
    /// </summary>
    [Fact]
    public void A_control_with_a_shape_in_the_legacy_drawing_is_counted_once()
    {
        OpcPartGraph graph = GraphRun.Build(ControlPackage()).Graph.ShouldNotBeNull();
        var report = new ReportBuilder(GuardedRun.Messages);

        DrawingFrames.ReportFormControls(
            graph,
            "xl/worksheets/sheet1.xml",
            "Sheet1",
            [new LegacyForm("_x0000_s1025", Printed: true), new LegacyForm("_x0000_s1026", Printed: false)],
            report);

        report.Build(GuardedRun.Envelope([], TerminalCondition.None)).Features
            .Select(static entry => (entry.Id, entry.Status, entry.Count))
            .ShouldBe([(Features.F_LAY_FormControl, FeatureStatus.Skipped, 1), (Features.F_LAY_FormControl, FeatureStatus.Unsupported, 1)], ignoreOrder: true);
    }

    [Fact]
    public void The_form_control_pass_is_argument_checked_on_all_four()
    {
        // Public surface with four documented <exception> rows and no test until this one. The
        // sheet name is the argument that cannot be empty either: the location is built from it,
        // and an empty one would put an occurrence nowhere rather than somewhere.
        OpcPartGraph graph = GraphRun.Build(ControlPackage()).Graph.ShouldNotBeNull();
        var report = new ReportBuilder(GuardedRun.Messages);

        Should.Throw<ArgumentNullException>(() =>
            DrawingFrames.ReportFormControls(null!, "xl/worksheets/sheet1.xml", "Sheet1", report));
        Should.Throw<ArgumentNullException>(() =>
            DrawingFrames.ReportFormControls(graph, null!, "Sheet1", report));
        Should.Throw<ArgumentNullException>(() =>
            DrawingFrames.ReportFormControls(graph, "xl/worksheets/sheet1.xml", null!, report));
        Should.Throw<ArgumentException>(() =>
            DrawingFrames.ReportFormControls(graph, "xl/worksheets/sheet1.xml", string.Empty, report));
        Should.Throw<ArgumentNullException>(() =>
            DrawingFrames.ReportFormControls(graph, "xl/worksheets/sheet1.xml", "Sheet1", null!));
    }

    /// <summary>The report of a two-sheet package whose FIRST sheet alone declares two controls.</summary>
    /// <remarks>
    /// <see cref="WorksheetRun"/> rather than this file's other runs, because the pass under test
    /// is the one <see cref="WorksheetReader"/> calls: nothing in that run calls
    /// <see cref="DrawingFrames.Report"/>, so every occurrence it produces came from the part graph
    /// — which is what makes the count above readable as one.
    /// </remarks>
    private static CompatibilityReport Controls() => WorksheetRun.Build(ControlPackage()).Report;

    /// <summary>
    /// Two worksheets, two <c>ctrlProp</c> parts, and both relationships declared by
    /// <c>sheet1.xml</c> — the shape <c>LAY/form-control-flagged</c> cannot have, a one-sheet
    /// package being unable to state which sheet an occurrence belongs to.
    /// </summary>
    /// <remarks>
    /// The <c>controls/control</c> elements are written the way the fixture generator writes them,
    /// so the package is one a producer would emit rather than a relationship in isolation; what
    /// the assertions read is still the relationship, because that is what FS-03 §14 counts.
    /// </remarks>
    private static byte[] ControlPackage() => TestPackage.Of(
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/worksheets/sheet2.xml", TestPackage.WorksheetType),
                ("/xl/ctrlProps/ctrlProp1.xml", ControlPropertiesType),
                ("/xl/ctrlProps/ctrlProp2.xml", ControlPropertiesType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        (
            "xl/workbook.xml",
            """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/><sheet name="Sheet2" sheetId="2" r:id="rId2"/></sheets></workbook>"""),
        (
            "xl/_rels/workbook.xml.rels",
            TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "worksheet", "worksheets/sheet2.xml"))),
        (
            "xl/worksheets/sheet1.xml",
            Worksheet(
                """<controls><control shapeId="1025" r:id="rId1" name="Button 1"/><control shapeId="1026" r:id="rId2" name="Check Box 1"/></controls>""")),
        (
            "xl/worksheets/_rels/sheet1.xml.rels",
            TestPackage.Rels(
                Rel.Office("rId1", "ctrlProp", "../ctrlProps/ctrlProp1.xml"),
                Rel.Office("rId2", "ctrlProp", "../ctrlProps/ctrlProp2.xml"))),
        ("xl/worksheets/sheet2.xml", Worksheet(string.Empty)),
        ("xl/ctrlProps/ctrlProp1.xml", ControlProperties),
        ("xl/ctrlProps/ctrlProp2.xml", ControlProperties));

    private static string Worksheet(string tail) =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheetData/>"""
        + tail
        + "</worksheet>";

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
        ImagePartName: null,
        // No a:blip at all, which is what a frame of every other kind also is. A picture with an
        // embedded, a dangling or a linked blip earns a different detail, and those three are
        // driven by DrawingSourceDetailTests rather than from this helper.
        Source: PictureSource.None,
        Content: null,
        PrintsWithSheet: true);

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
