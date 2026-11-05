using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The three committed LAY fixtures FS-03's fixture table names for §5 and §10:
/// <c>LAY/paper-orientation</c> ("A4 landscape pages are 841.89 × 595.28 pt; unknown code 99 →
/// Letter + W3001"), <c>LAY/scale-clamp</c> ("scale=500 → 400 + W3002") and
/// <c>LAY/background-image</c> (§10's one exception, and the sheet that must not take it).
/// </summary>
/// <remarks>
/// <para>
/// Assertions rather than a golden IR, and the READMEs say so: §5 produces a
/// <see cref="ResolvedPageSetup"/> and no IR at all, so there is nothing for the canonical serializer
/// to serialize until the §12 assembly child paginates and emits. The goldens are backfilled there.
/// </para>
/// <para>
/// What these tests add over <c>PageSetupResolutionTests</c>, which covers the same rules against
/// hand-built carriers, is the round trip: the markup has to survive FS-01's parse into the carrier
/// the resolver reads. A rule that is right in both modules and wrong at the seam between them is
/// invisible to either module's own tests.
/// </para>
/// </remarks>
public sealed class LayoutFixtureTests
{
    private const string PaperOrientation = "LAY/paper-orientation";
    private const string ScaleClamp = "LAY/scale-clamp";
    private const string BackgroundImage = "LAY/background-image";

    /// <summary>The worksheet part carrying FS-03 §10's screen-only artefacts.</summary>
    private const string ScreenOnlySheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>The worksheet part carrying §5.5's four silently-ignored attributes.</summary>
    private const string SilentlyIgnoredSheetPart = "xl/worksheets/sheet2.xml";

    /// <summary>The worksheet part of <see cref="BackgroundImage"/> that states §10's exception.</summary>
    private const string BackgroundSheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>The worksheet part of <see cref="BackgroundImage"/> that must not take it.</summary>
    private const string NoBackgroundSheetPart = "xl/worksheets/sheet2.xml";

    [Fact]
    public void The_paper_fixture_holds_the_four_sheets_its_README_describes()
    {
        // Read before anything is asserted about a sheet by name: a workbook that lost a sheet would
        // otherwise fail somewhere downstream with a message about a page size.
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(PaperOrientation);

        run.Workbook.Sheets.Select(static sheet => sheet.Name)
            .ShouldBe(["A4Landscape", "UnknownCode", "ExplicitDimensions", "Default"]);

        // The parse itself has nothing to say about this workbook: it is ordinary, in-contract input.
        run.ParseReport.Warnings.ShouldBeEmpty();
        run.ParseReport.Result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A4_landscape_pages_are_the_size_FS03s_fixture_row_states()
    {
        // The row, verbatim: "A4 landscape pages are 841.89 × 595.28 pt". Rounded to the two decimals
        // FS-03 prints, because the module holds the full 841.8897637795276 by design.
        PageSetupRunResult sheet = LayoutFixtureRun.Read(PaperOrientation).Sheet("A4Landscape");

        Math.Round(sheet.Setup.PaperWPt, 2).ShouldBe(841.89, tolerance: 1e-9);
        Math.Round(sheet.Setup.PaperHPt, 2).ShouldBe(595.28, tolerance: 1e-9);
        sheet.Setup.Landscape.ShouldBeTrue();
        sheet.Setup.ScalePercent.ShouldBe(100);
        sheet.Warnings.ShouldBeEmpty();

        // §5.4's × 72 over the six inch values this sheet states, which happen to be the Normal
        // preset's own — compared within EPS rather than by record equality, because they are not the
        // same doubles: 0.7 × 72 and 0.75 × 72 land exactly on 50.4 and 54, and 0.3 × 72 lands on
        // 21.599999999999998, which is one representation step below the double nearest 21.6. That is
        // precisely why the preset is held in points rather than as inches-times-72.
        ShouldBeMargins(sheet.Setup.Margins, 50.4, 50.4, 54.0, 54.0, 21.6, 21.6);
        sheet.Setup.Margins.Header.ShouldNotBe(21.6);
    }

    [Fact]
    public void An_unknown_code_gives_Letter_and_the_one_warning_FS03s_fixture_row_states()
    {
        // "unknown code 99 → Letter + W3001", and nothing else — which is the assertion that carries
        // §5.5's silently-ignored row, because this sheet also states all four of its attributes.
        PageSetupRunResult sheet = LayoutFixtureRun.Read(PaperOrientation).Sheet("UnknownCode");

        sheet.Setup.PaperWPt.ShouldBe(612.0);
        sheet.Setup.PaperHPt.ShouldBe(792.0);
        sheet.Setup.Landscape.ShouldBeFalse();

        sheet.Warnings.Select(static warning => warning.Code).ShouldBe([LayoutWarnings.UnknownPaperSize]);
        sheet.Warning(LayoutWarnings.UnknownPaperSize).Message.ShouldBe("Unknown paperSize 99; Letter substituted");
        sheet.Feature(Features.F_LAY_Paper, FeatureStatus.Approximated).Count.ShouldBe(1);
    }

    [Fact]
    public void The_four_attributes_section_5_5_ignores_silently_are_in_the_file_and_in_no_entry()
    {
        // Non-vacuity first: a silence assertion says nothing unless the file is known to state the
        // attributes. So the bytes are read beside the parse rather than through it.
        string markup = LayoutFixtureRun.Part(PaperOrientation, SilentlyIgnoredSheetPart);

        foreach (string attribute in (string[])
            ["horizontalDpi=\"600\"", "verticalDpi=\"600\"", "copies=\"3\"", "usePrinterDefaults=\"0\""])
        {
            markup.ShouldContain(attribute);
        }

        LayoutFixtureRunResult run = LayoutFixtureRun.Read(PaperOrientation);
        PageSetupRunResult sheet = run.Sheet("UnknownCode");

        // The sheet's whole §5 contribution is W3001 and the three per-sheet occurrences — no fifth
        // entry, no second warning. The parse said nothing about them either.
        sheet.Warnings.Count.ShouldBe(1);
        sheet.Features.Select(static entry => (entry.Id, entry.Status)).Order().ShouldBe(
        [
            (Features.F_LAY_Margins, FeatureStatus.Rendered),
            (Features.F_LAY_Paper, FeatureStatus.Approximated),
            (Features.F_LAY_Scale, FeatureStatus.Rendered),
        ]);
        run.ParseReport.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_screen_only_artefacts_of_section_10_are_in_the_file_and_produce_nothing()
    {
        // Same shape, for §10's list: the markup is asserted present, then the sheet's report is
        // asserted to be exactly what a plain A4 landscape sheet's would be. A tab colour, frozen
        // panes, a selection, a zoom, a topLeftCell, a view type and the SCREEN gridline toggle —
        // "a no-op is not a deviation", so not one of them may appear.
        string markup = LayoutFixtureRun.Part(PaperOrientation, ScreenOnlySheetPart);

        foreach (string artefact in (string[])
        [
            "<tabColor rgb=\"FFFF0000\"/>",
            "showGridLines=\"0\"",
            "zoomScale=\"145\"",
            "topLeftCell=\"B2\"",
            "view=\"pageBreakPreview\"",
            "<pane ",
            "<selection ",
        ])
        {
            markup.ShouldContain(artefact);
        }

        LayoutFixtureRunResult run = LayoutFixtureRun.Read(PaperOrientation);
        PageSetupRunResult sheet = run.Sheet("A4Landscape");

        sheet.Warnings.ShouldBeEmpty();
        sheet.Features.Select(static entry => (entry.Id, entry.Status)).Order().ShouldBe(
        [
            (Features.F_LAY_Margins, FeatureStatus.Rendered),
            (Features.F_LAY_Paper, FeatureStatus.Rendered),
            (Features.F_LAY_Scale, FeatureStatus.Rendered),
        ]);

        // The screen gridline toggle is cleared on this sheet and printOptions/@gridLines is absent,
        // so §7's flag has to be false for the reason §10 gives — not because the screen said so.
        sheet.Setup.PrintGridlines.ShouldBeFalse();
        run.ParseReport.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Explicit_dimensions_in_the_file_override_the_code_and_a_bare_sheet_takes_the_defaults()
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(PaperOrientation);

        LayoutFixtureRun.Part(PaperOrientation, "xl/worksheets/sheet3.xml")
            .ShouldContain("paperWidth=\"210mm\" paperHeight=\"297mm\"");

        PageSetupRunResult explicitly = run.Sheet("ExplicitDimensions");
        Math.Round(explicitly.Setup.PaperWPt, 2).ShouldBe(595.28, tolerance: 1e-9);
        Math.Round(explicitly.Setup.PaperHPt, 2).ShouldBe(841.89, tolerance: 1e-9);
        explicitly.Warnings.ShouldBeEmpty();

        // A sheet with no print markup at all: the Print carrier is null and §5's defaults stand.
        run.Workbook.Sheets[3].Print.ShouldBeNull();

        PageSetupRunResult bare = run.Sheet("Default");
        bare.Setup.PaperWPt.ShouldBe(612.0);
        bare.Setup.PaperHPt.ShouldBe(792.0);
        bare.Warnings.ShouldBeEmpty();

        // No pageMargins element at all, so this sheet takes §5.4's preset as written — exactly, and
        // not through a multiplication. Record equality is the right comparison here and the wrong
        // one on the A4Landscape sheet above, which is the whole point of holding the preset in
        // points.
        bare.Setup.Margins.ShouldBe(new MarginsPt(50.4, 50.4, 54.0, 54.0, 21.6, 21.6));
    }

    [Fact]
    public void The_paper_fixture_raises_exactly_one_warning_across_all_four_sheets()
    {
        // The workbook-level claim its README makes, and the one a per-sheet assertion cannot make:
        // four sheets between them contribute one W3001 and nothing else at all.
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(PaperOrientation);

        run.Sheets.SelectMany(static sheet => sheet.Warnings).Select(static warning => warning.Code)
            .ShouldBe([LayoutWarnings.UnknownPaperSize]);

        run.Sheets.Count(static sheet => sheet.Mentions(Features.F_LAY_Paper)).ShouldBe(4);
        run.Sheets.Count(static sheet => sheet.Mentions(Features.F_LAY_Margins)).ShouldBe(4);
        run.Sheets.Count(static sheet => sheet.Mentions(Features.F_LAY_Scale)).ShouldBe(4);
    }

    [Fact]
    public void The_scale_fixture_holds_the_four_sheets_its_README_describes()
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(ScaleClamp);

        run.Workbook.Sheets.Select(static sheet => sheet.Name)
            .ShouldBe(["TooLarge", "TooSmall", "InRange", "FitMode"]);
        run.ParseReport.Warnings.ShouldBeEmpty();
        run.ParseReport.Result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_scale_of_five_hundred_clamps_to_four_hundred_as_FS03s_fixture_row_states()
    {
        // The row, verbatim: "scale=500 → 400 + W3002".
        PageSetupRunResult sheet = LayoutFixtureRun.Read(ScaleClamp).Sheet("TooLarge");

        sheet.Setup.ScalePercent.ShouldBe(400);
        sheet.Setup.FitToWidth.ShouldBeNull();
        sheet.Warning(LayoutWarnings.ScaleClamped).Message.ShouldBe("scale 500 outside 10–400; clamped to 400");
        sheet.Warning(LayoutWarnings.ScaleClamped).Severity.ShouldBe(WarningSeverity.Info);
        sheet.Feature(Features.F_LAY_Scale, FeatureStatus.Approximated).Count.ShouldBe(1);
    }

    [Fact]
    public void A_scale_below_the_floor_clamps_up_and_one_inside_the_range_is_untouched()
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(ScaleClamp);

        PageSetupRunResult small = run.Sheet("TooSmall");
        small.Setup.ScalePercent.ShouldBe(10);
        small.Warning(LayoutWarnings.ScaleClamped).Message.ShouldBe("scale 5 outside 10–400; clamped to 10");

        PageSetupRunResult inRange = run.Sheet("InRange");
        inRange.Setup.ScalePercent.ShouldBe(250);
        inRange.Warnings.ShouldBeEmpty();
        inRange.Feature(Features.F_LAY_Scale, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void The_fit_mode_sheet_skips_step_1_entirely_and_leaves_the_scale_to_the_search()
    {
        // The sheet's file states scale="500" — the same value that clamps on the three sheets before
        // it — and fitToPage="1". §5.3 step 1 is the only step that reads @scale, so this sheet must
        // neither clamp nor warn, and its ScalePercent must stay the fit search's own ceiling.
        LayoutFixtureRun.Part(ScaleClamp, "xl/worksheets/sheet4.xml")
            .ShouldContain("<pageSetup scale=\"500\" fitToWidth=\"2\" fitToHeight=\"0\"/>");

        PageSetupRunResult sheet = LayoutFixtureRun.Read(ScaleClamp).Sheet("FitMode");

        sheet.Setup.FitToWidth.ShouldBe(2);
        sheet.Setup.FitToHeight.ShouldBe(0);
        sheet.Setup.ScalePercent.ShouldBe(100);
        sheet.Warnings.ShouldBeEmpty();
        sheet.Mentions(Features.F_LAY_Scale).ShouldBeFalse();
    }

    [Fact]
    public void The_scale_fixture_raises_exactly_two_warnings_across_all_four_sheets()
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(ScaleClamp);

        run.Sheets.SelectMany(static sheet => sheet.Warnings).Select(static warning => warning.Code)
            .ShouldBe([LayoutWarnings.ScaleClamped, LayoutWarnings.ScaleClamped]);
    }

    [Fact]
    public void The_background_fixture_holds_the_two_sheets_its_README_describes()
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(BackgroundImage);

        run.Workbook.Sheets.Select(static sheet => sheet.Name).ShouldBe(["Background", "NoBackground"]);

        // Ordinary, in-contract input: the `image` relationship is one FS-01 §2.1's table names, so
        // the media part is recorded rather than met with a W1009, and nothing else in the package
        // is remarkable. A parse warning here would mean this fixture's §10 claim was being made
        // about a file the reader was already unhappy with.
        run.ParseReport.Warnings.ShouldBeEmpty();
        run.ParseReport.Result.ExitCode.ShouldBe(0);

        // The flag FS-01 §3's `picture` row sets is the resolver's whole input, so it is asserted
        // here as the seam between the two fronts rather than inferred from the entries below.
        run.Workbook.Sheets.Select(static sheet => sheet.Detections.Background).ShouldBe([true, false]);
    }

    [Fact]
    public void The_background_sheet_states_a_picture_and_the_control_sheet_does_not()
    {
        // Non-vacuity, the same way §5.5's and §10's silences get it: the bytes are read beside the
        // parse. "This sheet produced a W3015" says nothing unless the file is known to state the
        // element, and "that one did not" says nothing unless it is known not to.
        LayoutFixtureRun.Part(BackgroundImage, BackgroundSheetPart)
            .ShouldContain("""<picture r:id="rId1"/>""");
        LayoutFixtureRun.Part(BackgroundImage, NoBackgroundSheetPart)
            .ShouldNotContain("<picture");

        // And the relationship the element names is really in the package, resolving to a real
        // image part — so "the r:id is never followed" is a claim about a target that exists.
        LayoutFixtureRun.Part(BackgroundImage, "xl/worksheets/_rels/sheet1.xml.rels")
            .ShouldContain(
                "Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" "
                + "Target=\"../media/image1.png\"");
    }

    [Fact]
    public void A_sheet_background_produces_one_W3015_and_one_occurrence_and_a_sheet_without_one_neither()
    {
        // FS-03's fixture row, verbatim: a sheet stating `picture` → exactly one W3015 (info) plus
        // one F-LAY-background (`skipped`); a sheet stating none → neither. Both sheets' reports are
        // asserted whole, so a second entry on either side fails here.
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(BackgroundImage);

        PageSetupRunResult background = run.Sheet("Background");

        background.Warnings.Select(static warning => warning.Code)
            .ShouldBe([LayoutWarnings.BackgroundImageNotPrinted]);
        background.Warning(LayoutWarnings.BackgroundImageNotPrinted).Severity.ShouldBe(WarningSeverity.Info);
        background.Warning(LayoutWarnings.BackgroundImageNotPrinted).Message
            .ShouldBe("Sheet background image not printed (matches Excel)");
        background.Feature(Features.F_LAY_Background, FeatureStatus.Skipped).Count.ShouldBe(1);
        background.Features.Select(static entry => (entry.Id, entry.Status)).Order().ShouldBe(
        [
            (Features.F_LAY_Background, FeatureStatus.Skipped),
            (Features.F_LAY_Margins, FeatureStatus.Rendered),
            (Features.F_LAY_Paper, FeatureStatus.Rendered),
            (Features.F_LAY_Scale, FeatureStatus.Rendered),
        ]);

        PageSetupRunResult control = run.Sheet("NoBackground");

        control.Warnings.ShouldBeEmpty();
        control.Mentions(Features.F_LAY_Background).ShouldBeFalse();
        control.Features.Select(static entry => (entry.Id, entry.Status)).Order().ShouldBe(
        [
            (Features.F_LAY_Margins, FeatureStatus.Rendered),
            (Features.F_LAY_Paper, FeatureStatus.Rendered),
            (Features.F_LAY_Scale, FeatureStatus.Rendered),
        ]);

        // The workbook-level claim, which neither per-sheet assertion can make: one W3015 across
        // the whole file and no other warning anywhere.
        run.Sheets.SelectMany(static sheet => sheet.Warnings).Select(static warning => warning.Code)
            .ShouldBe([LayoutWarnings.BackgroundImageNotPrinted]);
    }

    [Theory]
    [InlineData(PaperOrientation)]
    [InlineData(ScaleClamp)]
    [InlineData(BackgroundImage)]
    public void Reading_a_fixture_twice_yields_the_same_page_setups_and_the_same_report(string fixture)
    {
        // FS-03 §1's determinism contract over the whole path this front owns so far — parse, model,
        // §5 — which is the double-run diff the IR-level one will extend once §12 emits a document.
        LayoutFixtureRunResult first = LayoutFixtureRun.Read(fixture);
        LayoutFixtureRunResult second = LayoutFixtureRun.Read(fixture);

        first.Sheets.Select(static sheet => sheet.Setup)
            .ShouldBe(second.Sheets.Select(static sheet => sheet.Setup));

        first.Sheets.SelectMany(static sheet => sheet.Warnings)
            .Select(static warning => (warning.Code, warning.Severity, warning.Message, warning.Location?.Sheet))
            .ShouldBe(second.Sheets.SelectMany(static sheet => sheet.Warnings)
                .Select(static warning => (warning.Code, warning.Severity, warning.Message, warning.Location?.Sheet)));

        first.Sheets.SelectMany(static sheet => sheet.Features)
            .Select(static entry => (entry.Id, entry.Status, entry.Count, entry.Detail))
            .ShouldBe(second.Sheets.SelectMany(static sheet => sheet.Features)
                .Select(static entry => (entry.Id, entry.Status, entry.Count, entry.Detail)));
    }

    /// <summary>Asserts six margins within FS-03 §1's EPS, naming the one that differs.</summary>
    /// <param name="margins">The resolved margins.</param>
    /// <param name="left">Expected left, in points.</param>
    /// <param name="right">Expected right.</param>
    /// <param name="top">Expected top.</param>
    /// <param name="bottom">Expected bottom.</param>
    /// <param name="header">Expected header offset.</param>
    /// <param name="footer">Expected footer offset.</param>
    private static void ShouldBeMargins(
        MarginsPt margins,
        double left,
        double right,
        double top,
        double bottom,
        double header,
        double footer)
    {
        margins.Left.ShouldBe(left, tolerance: LayoutConstants.Eps, customMessage: nameof(margins.Left));
        margins.Right.ShouldBe(right, tolerance: LayoutConstants.Eps, customMessage: nameof(margins.Right));
        margins.Top.ShouldBe(top, tolerance: LayoutConstants.Eps, customMessage: nameof(margins.Top));
        margins.Bottom.ShouldBe(bottom, tolerance: LayoutConstants.Eps, customMessage: nameof(margins.Bottom));
        margins.Header.ShouldBe(header, tolerance: LayoutConstants.Eps, customMessage: nameof(margins.Header));
        margins.Footer.ShouldBe(footer, tolerance: LayoutConstants.Eps, customMessage: nameof(margins.Footer));
    }

    [Theory]
    [InlineData(PaperOrientation)]
    [InlineData(ScaleClamp)]
    [InlineData(BackgroundImage)]
    public void Every_warning_a_fixture_raises_names_the_sheet_that_caused_it(string fixture)
    {
        // FS-09 §2: a report entry without a location tells the user nothing actionable, and a
        // per-sheet decision that reported at workbook level would be indistinguishable across four
        // sheets stating four different things.
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(fixture);

        for (int index = 0; index < run.Sheets.Count; index++)
        {
            string name = run.Workbook.Sheets[index].Name;
            foreach (ReportWarning warning in run.Sheets[index].Warnings)
            {
                warning.Location.ShouldNotBeNull(warning.Code);
                warning.Location!.Sheet.ShouldBe(name);
            }
        }
    }
}
