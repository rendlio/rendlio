using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The four flagging fixtures through the FS-09 §5 diagnose pipeline: every construct FS-03 §14
/// and FS-01 §2.1 name reaches <c>features[]</c> at the grade its own rules earn — never by
/// silence — at a location that names the sheet.
/// </summary>
/// <remarks>
/// <para><b>Why the whole command and not <c>DrawingFrames.Report</c> directly.</b> The unit tests
/// beside the emitter (<c>Rendlio.Ooxml.Tests.DrawingFramesTests</c>) drive it over a model they
/// build, which can prove the mapping and cannot prove the wiring: a pass nobody calls maps
/// perfectly and reports nothing, and that is exactly the state RE-784 left the seven ids in. So
/// these run the same bytes a user would hand the CLI, through
/// <see cref="ConversionEngine.Convert"/>, and read the report that comes out.</para>
/// <para><b>Diagnose rather than convert</b>, because FS-09 §3's convert-mode filter drops
/// <c>rendered</c> entries — and the frames layer 7 draws faithfully are <c>rendered</c>, which a
/// diagnose grades too since RE-1434 — so the mode that lists everything is the one that can also
/// prove nothing extra appeared. A conversion is run beside it where the claim is about what the
/// drawing pipeline itself reports.</para>
/// <para><b>The exit code is asserted per fixture, and it is the point.</b> FS-09 §4's ladder puts
/// an <c>unsupported</c> occurrence at exit 2; before this change every one of these packages
/// converted at exit 0 while losing every shape on the page, which is the silence RUBRIC §8 calls
/// a release blocker. Two of them still land there. <c>IMG/anchored-picture-png-jpeg</c> has since
/// left exit 2 the honest way: RE-1248's layer-7 picture arm draws both of its pictures, so its
/// diagnose is exit 0 because nothing on its page is lost — and that is asserted too, as the other
/// half of the same claim. <c>LAY/shapes-flagged</c> is back at exit 0 since RE-1162 phase 5, and
/// for the opposite reason: layer 7 draws every frame in it now, the text box's body included, and
/// the one frame nothing draws is hidden — <c>skipped</c>, which FS-03 OPEN-50 says is not a
/// fidelity loss. A 0 that hid six lost frames was the defect; a 0 over a page that loses none is
/// the grade.</para>
/// </remarks>
public sealed class DrawingFlaggingFixtureTests
{
    /// <summary>FS-01 §2.1's pass-through pair, anchored (OPEN-38 (b)'s fixture).</summary>
    private const string AnchoredPicture = "IMG/anchored-picture-png-jpeg";

    /// <summary>FS-03 §14's DrawingML constructs, plus a hidden one.</summary>
    private const string ShapesFlagged = "LAY/shapes-flagged";

    /// <summary>FS-03 §14's native form control.</summary>
    private const string FormControlFlagged = "LAY/form-control-flagged";

    /// <summary>FS-03 §14's SmartArt frame.</summary>
    private const string SmartArtFlagged = "LAY/smartart-flagged";

    /// <summary>
    /// Every occurrence the four fixtures are built to record: the fixture, the id, the status and
    /// the count.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The counts are per <em>frame</em> and not per part, which is what separates this pass from
    /// <c>MediaParts</c>: <c>IMG/anchored-picture-png-jpeg</c> anchors two pictures, so
    /// <c>F-IMG-picture</c> is 2 and not 1, and <c>LAY/shapes-flagged</c>'s two rectangles and its
    /// text box's outline are three <c>F-LAY-shape</c> occurrences and not one.
    /// </para>
    /// <para>
    /// <b>Three of these ids moved from <c>unsupported</c> to <c>rendered</c> at RE-1162 phase
    /// 4a</b>, and that is the change rather than a relaxation: layer 7 draws an autoshape, a
    /// connector and a group now (FS-19 §11), so <c>Rendlio.Layout.ShapeFramePainter</c> writes
    /// them at the grade its own rules earn and these frames earn <c>rendered</c>. Every one of
    /// them states an <c>a:prstGeom</c> and <b>no fill, no <c>a:ln</c> and no <c>xdr:style</c></b>,
    /// so FS-19 §4's last row and §5's fourth give them no fill and no line — which is what is
    /// drawn, exactly, and therefore not a deviation. The page is unchanged and the report now says
    /// why. <b>They are rows here again since RE-1434</b>, because a diagnose grades every frame
    /// layer 7 draws without a page (FS-09 §5) — and a diagnose is the one mode whose report keeps a
    /// <c>rendered</c> row (FS-09 §3), so this is the only place their counts can be read off a run.
    /// </para>
    /// <para>
    /// <b>The fourth moved at RE-1162 phase 5.</b> <c>LAY/shapes-flagged</c>'s <c>F-LAY-textbox</c>
    /// was <c>unsupported</c> until FS-19 §7 laid the body out; it states one run of plain text in
    /// the default insets and nothing §7's rules approximate, so it is <c>rendered</c> now and the
    /// package's exit code follows it to 0 (<see cref="ExitCodes"/>).
    /// <c>LAY/form-control-flagged</c> keeps its <c>F-LAY-form-control</c> and stays at FS-09 §4's
    /// exit 2. What would have been a silence is still not one.
    /// </para>
    /// </remarks>
    public static TheoryData<string, string, FeatureStatus, int> Occurrences => new()
    {
        // Two anchored pictures, one PNG and one JPEG — the pair OPEN-38 (b) asks for. Both are
        // rendered: §2.1 passes their bytes through verbatim, and FS-03 §14.1's arm (RE-1248) draws
        // each as one image op at its anchor rectangle — neither states a construct it cannot apply.
        { AnchoredPicture, Features.F_IMG_Picture, FeatureStatus.Rendered, 2 },

        // The text box's BODY, laid out by §7 since RE-1162 phase 5. Its outline is drawn and is
        // one of the three `F-LAY-shape` occurrences below — §11's two sentences about one object.
        { ShapesFlagged, Features.F_LAY_Textbox, FeatureStatus.Rendered, 1 },

        // Layer 7's grades, through the diagnose's classification (RE-1434): two rectangles and the
        // text box's outline, the connector, the group as ONE occurrence however many members it
        // holds, and the hidden rectangle FS-19 §10.2 records `skipped`.
        { ShapesFlagged, Features.F_LAY_Shape, FeatureStatus.Rendered, 3 },
        { ShapesFlagged, Features.F_LAY_Connector, FeatureStatus.Rendered, 1 },
        { ShapesFlagged, Features.F_LAY_GroupShape, FeatureStatus.Rendered, 1 },
        { ShapesFlagged, Features.F_LAY_Shape, FeatureStatus.Skipped, 1 },

        // One button is two sentences on purpose — FS-03 OPEN-53. The control is counted off its
        // ctrlProp part, by this pass; the shape is an xdr:sp like any other and is drawn, and the
        // second row is that shape's own, asserted rather than tolerated.
        { FormControlFlagged, Features.F_LAY_FormControl, FeatureStatus.Unsupported, 1 },
        { FormControlFlagged, Features.F_LAY_Shape, FeatureStatus.Rendered, 1 },

        { SmartArtFlagged, Features.F_LAY_Smartart, FeatureStatus.Unsupported, 1 },
    };

    /// <summary>
    /// The occurrences RE-1162 phase 4a's layer 7 writes that a <b>conversion's</b> report carries.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>One row, because FS-09 §3 drops <c>rendered</c> from a convert-mode report and every
    /// frame in these two packages is drawn faithfully.</b> Each of them states an
    /// <c>a:prstGeom</c> and <b>no fill, no <c>a:ln</c> and no <c>xdr:style</c></b>, so FS-19 §4's
    /// last row and §5's fourth give it no fill and no line — which is exactly what is drawn, and
    /// therefore not a deviation. That is the change and not a relaxation: before RE-1162 phase 4a
    /// these frames were `unsupported` because nothing drew them, and the page is unchanged.
    /// The <c>rendered</c> grades themselves are asserted through the diagnose, in
    /// <see cref="Occurrences"/>, and off the builder the stage writes to in
    /// <c>Rendlio.Layout.Tests.ShapeRenderFixtureTests</c>.
    /// </para>
    /// <para>
    /// <b>The text box's body joined them at RE-1162 phase 5</b>: FS-19 §7 lays it out at
    /// <c>rendered</c>, so it is not a row here either.
    /// </para>
    /// </remarks>
    public static TheoryData<string, string, FeatureStatus, int> DrawnOccurrences => new()
    {
        // The hidden rectangle, and the reason this fixture carries one: FS-19 §10.2 records it
        // `skipped`, which a convert-mode report keeps.
        { ShapesFlagged, Features.F_LAY_Shape, FeatureStatus.Skipped, 1 },
    };

    /// <summary>Each fixture's sheet.</summary>
    public static TheoryData<string, string> Sheets => new()
    {
        { AnchoredPicture, "Logos" },
        { ShapesFlagged, "Shapes" },
        { FormControlFlagged, "Controls" },
        { SmartArtFlagged, "Diagram" },
    };

    /// <summary>Each fixture's FS-09 §4 rung on a diagnose, and the exit code it maps to.</summary>
    /// <remarks>
    /// Both columns, so neither can be satisfied by the other sliding: the rung is the ladder's
    /// claim about the file and the number is what a caller's script reads.
    /// </remarks>
    public static TheoryData<string, ReportStatus, int> ExitCodes => new()
    {
        { AnchoredPicture, ReportStatus.Success, 0 },
        { ShapesFlagged, ReportStatus.Success, 0 },
        { FormControlFlagged, ReportStatus.UnsupportedContent, 2 },
        { SmartArtFlagged, ReportStatus.UnsupportedContent, 2 },
    };

    [Theory]
    [MemberData(nameof(Occurrences))]
    public void Each_fixture_records_the_occurrences_it_was_built_for(
        string fixture,
        string id,
        FeatureStatus status,
        int count)
    {
        FeatureEntry entry = Entries(fixture)
            .SingleOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal)
                && entry.Status == status)
            .ShouldNotBeNull($"{fixture} should record {id} {status}.");

        entry.Count.ShouldBe(count, $"{fixture}/{id}/{status}");
        entry.Detail.ShouldNotBeNullOrWhiteSpace($"{fixture}/{id}/{status}");
    }

    /// <summary>
    /// The occurrences layer 7 writes are on the <b>conversion's</b> report, at the grade FS-19
    /// §2–§6's rules give each frame.
    /// </summary>
    /// <remarks>
    /// The conversion's half of the claim; <see cref="Occurrences"/> holds the diagnose's, and
    /// <see cref="Drawn_kinds_are_graded_by_a_diagnose_as_a_conversion_grades_them"/> ties the two
    /// together row by row.
    /// </remarks>
    [Theory]
    [MemberData(nameof(DrawnOccurrences))]
    public void Each_fixture_records_the_occurrences_layer_7_draws_for_it(
        string fixture,
        string id,
        FeatureStatus status,
        int count)
    {
        FeatureEntry entry = Converted(fixture)
            .SingleOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal)
                && entry.Status == status)
            .ShouldNotBeNull($"{fixture} should record {id} {status} on a conversion.");

        entry.Count.ShouldBe(count, $"{fixture}/{id}/{status}");
        entry.Detail.ShouldNotBeNullOrWhiteSpace($"{fixture}/{id}/{status}");
    }

    /// <summary>
    /// A diagnose grades the four kinds layer 7 took over exactly as a conversion grades them —
    /// the assertion that used to pin the gap, moved to pin its closing (RE-1434).
    /// </summary>
    /// <remarks>
    /// <para>
    /// FS-19 §11 moves a kind out of the pre-render emitter when its rendering child lands, and
    /// RE-1162 phase 4a is that child for three of the four below and phase 5 for the text box's
    /// body. FS-09 §5's diagnose runs no LAYOUT stage, so from phase 4a until RE-1434 nothing in a
    /// diagnose evaluated §2–§6 and a diagnose of this package reported none of the three kinds. It
    /// now grades every frame layer 7 draws without a page, and §7's body from its markup, and what
    /// that must produce is the conversion's own rows — no fewer and no others.
    /// </para>
    /// <para>
    /// <b>Two modes, one difference.</b> Every row of the four ids a conversion's report keeps, the
    /// diagnose's keeps with the same count, locations and detail; and every row the diagnose has
    /// beyond those is <c>rendered</c>, which FS-09 §3 drops from a convert-mode report and nothing
    /// else does. That now includes the text box's body, which is why this package's exit code
    /// moved to 0 at phase 5; <c>LAY/shapes-basic</c> is the package where RE-1434 moved it the
    /// other way, and <c>WorkbookInspectionTests</c> pins that one.
    /// </para>
    /// </remarks>
    [Fact]
    public void Drawn_kinds_are_graded_by_a_diagnose_as_a_conversion_grades_them()
    {
        string[] drawn =
            [Features.F_LAY_Shape, Features.F_LAY_Textbox, Features.F_LAY_Connector, Features.F_LAY_GroupShape];

        IReadOnlyList<FeatureEntry> diagnosed =
            [.. Entries(ShapesFlagged).Where(entry => drawn.Contains(entry.Id, StringComparer.Ordinal))];
        IReadOnlyList<FeatureEntry> converted =
            [.. Converted(ShapesFlagged).Where(entry => drawn.Contains(entry.Id, StringComparer.Ordinal))];

        // The conversion carries the one its mode keeps: the hidden frame's `skipped`. The text
        // box's body is not on it — §7 draws it at `rendered`, which a convert-mode report drops.
        converted.Select(static entry => (entry.Id, entry.Status))
            .ShouldBe([(Features.F_LAY_Shape, FeatureStatus.Skipped)]);

        foreach (FeatureEntry expected in converted)
        {
            FeatureEntry actual = diagnosed
                .Where(entry => entry.Id == expected.Id && entry.Status == expected.Status)
                .ToList()
                .ShouldHaveSingleItem($"{expected.Id} {expected.Status}");

            actual.Count.ShouldBe(expected.Count);
            actual.Detail.ShouldBe(expected.Detail);
            actual.Locations.ShouldBe(expected.Locations);
        }

        // And the diagnose's rows beyond those are the `rendered` ones, and only those.
        diagnosed.Where(entry => !converted.Any(kept => kept.Id == entry.Id && kept.Status == entry.Status))
            .ShouldAllBe(entry => entry.Status == FeatureStatus.Rendered);

        diagnosed.Select(static entry => entry.Id).Distinct().Order(StringComparer.Ordinal)
            .ShouldBe(drawn.Order(StringComparer.Ordinal), "all four kinds are graded, not merely one");
    }

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_occurrence_names_the_sheet_it_is_on(string fixture, string sheet)
    {
        // The whole reason this pass runs after MODEL rather than beside MediaParts. A part-graph
        // stage can say "this package contains a picture"; only a model stage can say which sheet.
        IReadOnlyList<ReportLocation> locations =
        [
            .. from entry in Entries(fixture)
               where entry.Id.StartsWith("F-LAY-", StringComparison.Ordinal)
                  || string.Equals(entry.Id, Features.F_IMG_Picture, StringComparison.Ordinal)
               from location in entry.Locations
               select location,
        ];

        locations.ShouldNotBeEmpty(fixture);
        locations.ShouldAllBe(location => location.Sheet == sheet, fixture);
    }

    [Theory]
    [MemberData(nameof(ExitCodes))]
    public void Every_fixture_lands_on_the_exit_code_its_grades_earn(string fixture, ReportStatus status, int exitCode)
    {
        ConversionOutcome outcome = Inspect(fixture);

        outcome.Status.ShouldBe(status, fixture);
        outcome.ExitCode.ShouldBe(exitCode, fixture);
    }

    [Fact]
    public void The_pass_through_pair_is_drawn_so_its_diagnose_lands_on_exit_0()
    {
        // The rung moved because the page stopped losing anything, and the report says so: both
        // pictures are FS-03 §14.1 `rendered`, no occurrence of any id is approximated or
        // unsupported, and a conversion of the same bytes carries no picture row at all — FS-09
        // §3 drops `rendered` from it, and nothing else is there to report.
        ConversionOutcome outcome = Inspect(AnchoredPicture);

        outcome.Report.Features
            .Where(static entry => entry.Status is FeatureStatus.Approximated or FeatureStatus.Unsupported)
            .ShouldBeEmpty();
        outcome.Status.ShouldBe(ReportStatus.Success);
        outcome.ExitCode.ShouldBe(0);

        Converted(AnchoredPicture).ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
    }

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Two_conversions_of_one_fixture_serialize_to_the_same_report(string fixture, string sheet)
    {
        _ = sheet;

        // FS-01 §7's first bullet, over the stage Fs01DeterminismTests cannot reach: that suite's
        // two legs are WorksheetRun and StyleRun, neither of which calls DrawingFrames.Report, so
        // nothing until this asserted that the occurrences this change adds come out in the same
        // order twice. Serialized rather than compared entry by entry because the order is the
        // claim — an entry list compared as a set would pass whatever order it came in.
        //
        // Timings zeroed, and only timings: they are the one part of a report that varies between
        // runs of one input by design (Timings' own remarks say so, and name Timings.Zero as what
        // a caller needing byte-identical reports supplies). Everything else — every occurrence,
        // count, location and warning — is compared as written.
        string first = Canonical(Inspect(fixture).Report);

        Canonical(Inspect(fixture).Report).ShouldBe(first, fixture);
    }

    [Fact]
    public void A_frames_location_carries_the_anchor_cell_and_the_frame_name()
    {
        // FS-09 §2's three components, all filled from one frame: the sheet, xdr:from in A1, and
        // xdr:cNvPr/@name. The text box of LAY/shapes-flagged is anchored at col=9,row=1
        // zero-based, which is J2 — asserted rather than described, because an off-by-one here
        // would be invisible in a report and wrong in every one of them. Its body's row is layer
        // 7's since RE-1162 phase 5 (FS-19 §11) and is written at the frame's own location, which
        // the layer composes through the same `DrawingFrames.Locate` the pre-render pass still
        // calls for the kinds it reports.
        ReportLocation location = Entries(ShapesFlagged)
            .Single(static entry => entry.Id == Features.F_LAY_Textbox
                && entry.Status == FeatureStatus.Rendered)
            .Locations[0];

        location.Sheet.ShouldBe("Shapes");
        location.Ref.ShouldBe("J2");
        location.ObjectId.ShouldBe("TextBox 3");
    }

    [Fact]
    public void The_form_controls_occurrence_names_its_ctrlProp_part()
    {
        // A control has no frame of its own that this engine can identify (FS-03 OPEN-53), so its
        // objectId is the part FS-01 §2.4 hands to this layer — and the sheet is still named,
        // which is the half a part-graph stage could not have supplied.
        ReportLocation location = Entries(FormControlFlagged)
            .Single(static entry => entry.Id == Features.F_LAY_FormControl)
            .Locations
            .ShouldHaveSingleItem();

        location.Sheet.ShouldBe("Controls");
        location.ObjectId.ShouldBe("xl/ctrlProps/ctrlProp1.xml");
    }

    [Fact]
    public void The_pass_through_pair_is_reported_once_each_and_not_as_a_codec_gap()
    {
        // The boundary FS-01 §2.1 draws between a picture's PRESENCE and its PAYLOAD. A JPEG and a
        // PNG need no codec, so neither IMG codec row may fire for them; what fires is the frame's
        // own sentence. A run that closed OPEN-38 (b) by widening F-IMG-transcode instead would
        // pass the count assertion above and fail this one.
        IReadOnlyList<string> ids = [.. Entries(AnchoredPicture).Select(static entry => entry.Id)];

        ids.ShouldContain(Features.F_IMG_Picture);
        ids.ShouldNotContain(Features.F_IMG_Transcode);
        ids.ShouldNotContain(Features.F_IMG_Metafile);
    }

    [Fact]
    public void The_two_pictures_are_two_occurrences_at_two_different_cells()
    {
        // One media part embedded twice would be one picture to MediaParts and is two frames on
        // the page. These are two parts, but the claim under test is the location: a pass that
        // reported per PART could not have produced two different refs.
        IReadOnlyList<ReportLocation> locations = Entries(AnchoredPicture)
            .Single(static entry => entry.Id == Features.F_IMG_Picture)
            .Locations;

        locations.Select(static location => location.Ref).ShouldBe(["A1", "C1"]);
        locations.Select(static location => location.ObjectId).ShouldBe(["Logo PNG", "Logo JPEG"]);
    }

    [Fact]
    public void The_hidden_frame_is_the_only_skipped_one_and_it_is_the_last_frame()
    {
        // FS-03 OPEN-50 in one assertion: @hidden moves the status and nothing else. Both halves
        // matter — a reader that ignored @hidden would draw the rectangle and leave no `skipped`
        // row at all, and one that treated every frame as hidden would put one under every id.
        // The exit code cannot tell that second reader from the truth since RE-1162 phase 5 —
        // every other frame here is drawn faithfully, so both land on 0 — and this is what can.
        IReadOnlyList<FeatureEntry> skipped =
            [.. Converted(ShapesFlagged).Where(static entry => entry.Status == FeatureStatus.Skipped)];

        FeatureEntry entry = skipped.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_LAY_Shape);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Rectangle 8");
    }

    /// <summary>One report as bytes, with the stage timings zeroed.</summary>
    private static string Canonical(CompatibilityReport report) =>
        CompatibilityReportSerializer.ToJson(report with { Timings = Timings.Zero });

    private static IReadOnlyList<FeatureEntry> Entries(string fixture) => Inspect(fixture).Report.Features;

    /// <summary>One fixture's features as a <em>conversion</em> reports them — layer 7 included.</summary>
    private static IReadOnlyList<FeatureEntry> Converted(string fixture)
    {
        using var run = new ConversionRunResult(path: Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));
        return run.Report.Features;
    }

    private static ConversionOutcome Inspect(string fixture)
    {
        string input = Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");
        return ConversionEngine.Convert(
            new ConversionRequest
            {
                Input = new InputInfo(
                    new string('0', 64),
                    new FileInfo(input).Length,
                    Path.GetFileName(input)),
                Mode = ReportMode.Diagnose,

                // FS-04 §5.7's date, required of a diagnose's host since RE-1360 gave the pipeline
                // FS-04 §3's rule collection. Stated rather than defaulted for the reason the
                // pipeline refuses to default it: a date nobody resolved is one W2503 would print
                // as though a run had established it.
                Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
            },
            WorkbookInspection.ForFile(input, RecalcEngineSources.None),
            static _ => { });
    }
}
