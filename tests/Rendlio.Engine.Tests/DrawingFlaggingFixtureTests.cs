using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The four flagging fixtures through the FS-09 §5 diagnose pipeline: every construct FS-03 §14
/// and FS-01 §2.1 name reaches <c>features[]</c> with a status that is not <c>rendered</c>, at a
/// location that names the sheet.
/// </summary>
/// <remarks>
/// <para><b>Why the whole command and not <c>DrawingFrames.Report</c> directly.</b> The unit tests
/// beside the emitter (<c>Rendlio.Ooxml.Tests.DrawingFramesTests</c>) drive it over a model they
/// build, which can prove the mapping and cannot prove the wiring: a pass nobody calls maps
/// perfectly and reports nothing, and that is exactly the state RE-784 left the seven ids in. So
/// these run the same bytes a user would hand the CLI, through
/// <see cref="ConversionEngine.Convert"/>, and read the report that comes out.</para>
/// <para><b>Diagnose rather than convert</b>, because FS-09 §3's convert-mode filter drops
/// <c>rendered</c> entries and this file asserts over statuses that survive either way — so the
/// mode that lists everything is the one that can also prove nothing extra appeared.</para>
/// <para><b>The exit code is asserted per fixture, and it is the point.</b> FS-09 §4's ladder puts
/// an <c>unsupported</c> occurrence at exit 2; before this change every one of these packages
/// converted at exit 0 while losing every shape on the page, which is the silence RUBRIC §8 calls
/// a release blocker.</para>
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
    /// <c>F-IMG-picture</c> is 2 and not 1. The example that used to be here was
    /// <c>LAY/shapes-flagged</c>'s two <c>xdr:sp</c>, and it moved rather than lapsing — layer 7
    /// writes those occurrences now (FS-19 §11), so the per-frame claim about them is in
    /// <see cref="DrawnOccurrences"/> and in <c>Rendlio.Layout.Tests.ShapeRenderFixtureTests</c>.
    /// </para>
    /// <para>
    /// <b>Three of these ids moved from <c>unsupported</c> to <c>rendered</c> at RE-1162 phase
    /// 4a</b>, and that is the change rather than a relaxation: layer 7 draws an autoshape, a
    /// connector and a group now (FS-19 §11), so <c>Rendlio.Layout.ShapeFramePainter</c> writes
    /// them at the grade its own rules earn and these frames earn <c>rendered</c>. Every one of
    /// them states an <c>a:prstGeom</c> and <b>no fill, no <c>a:ln</c> and no <c>xdr:style</c></b>,
    /// so FS-19 §4's last row and §5's fourth give them no fill and no line — which is what is
    /// drawn, exactly, and therefore not a deviation. The page is unchanged and the report now says
    /// why.
    /// </para>
    /// <para>
    /// <b>The exit code is unchanged and still the point.</b> <c>LAY/shapes-flagged</c> keeps its
    /// <c>F-LAY-textbox</c> <c>unsupported</c> — §7's body is RE-1162 phase 5's — and
    /// <c>LAY/form-control-flagged</c> its <c>F-LAY-form-control</c>, so both stay at FS-09 §4's
    /// exit 2. What would have been a silence is still not one.
    /// </para>
    /// </remarks>
    public static TheoryData<string, string, FeatureStatus, int> Occurrences => new()
    {
        // Two anchored pictures, one PNG and one JPEG — the pair OPEN-38 (b) asks for. Both are
        // unsupported: §2.1 passes their bytes through verbatim, and nothing draws either.
        { AnchoredPicture, Features.F_IMG_Picture, FeatureStatus.Unsupported, 2 },

        // The text box's BODY, which §7 leaves for RE-1162 phase 5. Its outline is drawn and is in
        // DrawnOccurrences below, under `F-LAY-shape`.
        { ShapesFlagged, Features.F_LAY_Textbox, FeatureStatus.Unsupported, 1 },

        // One button is two sentences on purpose — FS-03 OPEN-53. The control is counted off its
        // ctrlProp part, by this pass; the shape is an xdr:sp like any other and is drawn.
        { FormControlFlagged, Features.F_LAY_FormControl, FeatureStatus.Unsupported, 1 },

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
    /// <c>Rendlio.Layout.Tests.ShapeRenderFixtureTests</c> is where the <c>rendered</c> grades
    /// themselves are asserted, off the builder the stage writes to.
    /// </para>
    /// <para>
    /// <b>The exit code is unchanged and still the point.</b> <c>LAY/shapes-flagged</c> keeps its
    /// <c>F-LAY-textbox</c> <c>unsupported</c> — §7's body is RE-1162 phase 5's — and
    /// <c>LAY/form-control-flagged</c> its <c>F-LAY-form-control</c>, so both stay at FS-09 §4's
    /// exit 2.
    /// </para>
    /// </remarks>
    public static TheoryData<string, string, FeatureStatus, int> DrawnOccurrences => new()
    {
        // The hidden rectangle, and the reason this fixture carries one: FS-19 §10.2 records it
        // `skipped`, which a convert-mode report keeps.
        { ShapesFlagged, Features.F_LAY_Shape, FeatureStatus.Skipped, 1 },
    };

    /// <summary>Each fixture's sheet, and the exit code FS-09 §4's ladder gives it.</summary>
    public static TheoryData<string, string> Sheets => new()
    {
        { AnchoredPicture, "Logos" },
        { ShapesFlagged, "Shapes" },
        { FormControlFlagged, "Controls" },
        { SmartArtFlagged, "Diagram" },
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
    /// A conversion rather than a diagnose, because FS-09 §5 stops a diagnose at FS-00 §3's stage 2
    /// and layer 7 is stage 5's: the pipeline that draws is the only one that can report what
    /// drawing decided. <see cref="Drawn_kinds_are_absent_from_a_diagnose"/> is the other half of
    /// that sentence and states what it costs.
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
    /// A diagnose reports none of the three kinds layer 7 took over — which is a <b>gap</b>, stated
    /// here so that a fix has an assertion to move.
    /// </summary>
    /// <remarks>
    /// <para>
    /// FS-19 §11 moves a kind out of the pre-render emitter when its rendering child lands, and
    /// RE-1162 phase 4a is that child for the three below. But FS-09 §5's diagnose runs FS-00 §3's
    /// stages 1–2 and stops, so nothing in a diagnose evaluates §2–§6: a diagnose of a workbook
    /// whose shapes carry a tier-2 preset, a gradient fill or a picture fill now says <b>nothing</b>
    /// about them, where before this phase it said <c>unsupported</c> for every one.
    /// </para>
    /// <para>
    /// <b>On these two packages the exit code does not move</b>, because each keeps an
    /// <c>unsupported</c> row of another kind — the text box's body and the form control. A package
    /// whose only drawing is a tier-2 autoshape would drop from exit 2 to exit 0 on a diagnose while
    /// its conversion still reported the loss, which is the shape of the defect. A follow-up work
    /// item carries the two candidate designs: evaluate §2–§6 without a page, or give a diagnose the
    /// layer's decisions some other way.
    /// </para>
    /// </remarks>
    [Fact]
    public void Drawn_kinds_are_absent_from_a_diagnose()
    {
        string[] drawn = [Features.F_LAY_Shape, Features.F_LAY_Connector, Features.F_LAY_GroupShape];

        Entries(ShapesFlagged)
            .Select(static entry => entry.Id)
            .Where(id => drawn.Contains(id, StringComparer.Ordinal))
            .ShouldBeEmpty("FS-09 §5's diagnose stops before layer 7, so it reports none of them");

        // The conversion does see them — and carries the ones its mode keeps. FS-09 §3 drops
        // `rendered`, so what survives here is the hidden frame's `skipped`.
        Converted(ShapesFlagged)
            .Where(entry => drawn.Contains(entry.Id, StringComparer.Ordinal))
            .Select(static entry => (entry.Id, entry.Status))
            .ShouldBe([(Features.F_LAY_Shape, FeatureStatus.Skipped)]);

        // And the loss that made this fixture worth having is still reported, by the row §7 keeps.
        Converted(ShapesFlagged)
            .Select(static entry => (entry.Id, entry.Status))
            .ShouldContain((Features.F_LAY_Textbox, FeatureStatus.Unsupported));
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
    [MemberData(nameof(Sheets))]
    public void Every_fixture_lands_on_exit_2(string fixture, string sheet)
    {
        _ = sheet;

        ConversionOutcome outcome = Inspect(fixture);

        outcome.Status.ShouldBe(ReportStatus.UnsupportedContent, fixture);
        outcome.ExitCode.ShouldBe(2, fixture);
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
        // would be invisible in a report and wrong in every one of them. A text box, because it is
        // the kind this pass still reports (FS-19 §11); the layer composes the same location for
        // the three it took over, through the same `DrawingFrames.Locate`.
        ReportLocation location = Entries(ShapesFlagged)
            .Single(static entry => entry.Id == Features.F_LAY_Textbox
                && entry.Status == FeatureStatus.Unsupported)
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
        // One media part embedded twice would be one picture to MediaParts and is two losses on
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
        // matter — a reader that ignored @hidden would put six unsupported shapes on this sheet,
        // and one that treated every frame as hidden would land the fixture on exit 0.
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
