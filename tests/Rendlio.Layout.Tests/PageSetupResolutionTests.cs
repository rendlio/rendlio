using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §5 as behaviour: what one sheet's <c>PrintSettings</c> resolves to, and exactly which
/// report entries the resolution raises — including the rows whose whole content is that it raises
/// none.
/// </summary>
/// <remarks>
/// <para>
/// The silences are asserted as hard as the entries. §5.5 gives four attributes the disposition
/// "ignored silently" and §10 gives a whole list of screen-only artefacts the same, and both rules
/// are the kind that decays into a warning nobody meant to add — so the tests below check
/// <see cref="PageSetupRunResult.Warnings"/> and <see cref="PageSetupRunResult.Features"/> as sets,
/// not just for the entry they are about.
/// </para>
/// <para>
/// Each block reads the FS sentence it is about, so an FS edit that moves a rule fails here rather
/// than leaving the code implementing a document nobody publishes any more.
/// </para>
/// </remarks>
public sealed class PageSetupResolutionTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <summary>FS-03 §1's tolerance, for the two comparisons that need one.</summary>
    private const double Eps = LayoutConstants.Eps;

    [Fact]
    public void A_sheet_that_states_nothing_about_printing_resolves_to_section_5s_defaults()
    {
        // Every default §5 owns, in one place: Letter portrait at 100%, the Normal margin preset,
        // downThenOver, no centering, no gridlines, no headings, `displayed` errors, page 1, and
        // §11.1's header/footer defaults. A sheet with no print markup at all is the most common
        // input there is, so this is the answer the whole front inherits.
        PageSetupRunResult run = PageSetupRun.Resolve(print: null);

        run.Setup.ShouldBe(new ResolvedPageSetup(
            PaperWPt: 612.0,
            PaperHPt: 792.0,
            Landscape: false,
            ScalePercent: 100,
            FitToWidth: null,
            FitToHeight: null,
            Margins: new MarginsPt(50.4, 50.4, 54.0, 54.0, 21.6, 21.6),
            HCenter: false,
            VCenter: false,
            Order: PageOrder.DownThenOver,
            PrintGridlines: false,
            PrintHeadings: false,
            Errors: ErrorDisplay.Displayed,
            FirstPageNumber: 1,
            UseFirstPageNumber: false,
            Hf: HeaderFooterSpec.Defaults));

        // Nothing about a defaulted page setup is a deviation.
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void An_unknown_paper_size_substitutes_Letter_with_W3001()
    {
        // §5.1's own sentence, and the fixture row FS-03 lists for it ("unknown code 99 → Letter +
        // W3001"). The occurrence is `approximated` because the page really is the wrong size.
        Section("### 5.1 ", "### 5.2 ")
            .ShouldContain("Unknown code without explicit dimensions → Letter + `W3001`");

        PageSetupRunResult run = Resolve(setup => setup with { PaperSize = 99 });

        run.Setup.PaperWPt.ShouldBe(612.0);
        run.Setup.PaperHPt.ShouldBe(792.0);

        run.Warning(LayoutWarnings.UnknownPaperSize).Message.ShouldBe("Unknown paperSize 99; Letter substituted");
        run.Warning(LayoutWarnings.UnknownPaperSize).Severity.ShouldBe(WarningSeverity.Warn);
        run.Warning(LayoutWarnings.UnknownPaperSize).Location!.Sheet.ShouldBe(PageSetupRun.SheetName);

        run.Feature(Features.F_LAY_Paper, FeatureStatus.Approximated).Count.ShouldBe(1);
        run.Feature(Features.F_LAY_Paper, FeatureStatus.Approximated).Detail
            .ShouldBe(PageSetupResolver.UnknownPaperSizeDetail);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_known_paper_size_records_a_rendered_occurrence_and_no_warning()
    {
        PageSetupRunResult run = Resolve(setup => setup with { PaperSize = 9 });

        run.Setup.PaperWPt.ShouldBe(210.0 * 72.0 / 25.4, tolerance: Eps);
        run.Setup.PaperHPt.ShouldBe(297.0 * 72.0 / 25.4, tolerance: Eps);
        run.Feature(Features.F_LAY_Paper, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Both_explicit_dimensions_override_the_code_and_silence_W3001()
    {
        // "If @paperWidth/@paperHeight are BOTH present … they override the code." The code here is
        // one §5.1 does not tabulate, so a resolver that consulted the table first would substitute
        // Letter and warn — which is exactly the failure this pins.
        PageSetupRunResult run = Resolve(setup => setup with
        {
            PaperSize = 99,
            PaperWidth = "210mm",
            PaperHeight = "297mm",
        });

        run.Setup.PaperWPt.ShouldBe(210.0 * 72.0 / 25.4, tolerance: Eps);
        run.Setup.PaperHPt.ShouldBe(297.0 * 72.0 / 25.4, tolerance: Eps);
        run.Warnings.ShouldBeEmpty();
        run.Feature(Features.F_LAY_Paper, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("210mm", null)]
    [InlineData(null, "297mm")]
    [InlineData("210mm", "297xx")]
    [InlineData("210", "297")]

    // Sheets no PDF can have: 14400 pt is 5080 mm.
    [InlineData("1000000000mm", "1000000000mm")]
    [InlineData("210mm", "5081mm")]
    [InlineData("0.9pt", "297mm")]
    [InlineData("0mm", "297mm")]
    public void A_pair_that_is_half_stated_or_unreadable_leaves_the_code_in_charge(string? width, string? height)
    {
        // OPEN-16's implemented fallback. The code here is A4, which is NOT what any of these
        // dimension pairs would give if one of them were honoured on its own — so the assertion
        // distinguishes "fell back to the code" from "happened to agree".
        PageSetupRunResult run = Resolve(setup => setup with
        {
            PaperSize = 9,
            PaperWidth = width,
            PaperHeight = height,
        });

        run.Setup.PaperWPt.ShouldBe(210.0 * 72.0 / 25.4, tolerance: Eps);
        run.Setup.PaperHPt.ShouldBe(297.0 * 72.0 / 25.4, tolerance: Eps);
        run.Warnings.ShouldBeEmpty();

        // And when the code is unknown too, §5.1's own branch still fires — the fallback does not
        // swallow the warning, it hands the decision back.
        PageSetupRunResult unknown = Resolve(setup => setup with
        {
            PaperSize = 99,
            PaperWidth = width,
            PaperHeight = height,
        });

        unknown.Setup.PaperWPt.ShouldBe(612.0);
        unknown.Count(LayoutWarnings.UnknownPaperSize).ShouldBe(1);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, null)]
    [InlineData(null, "210mm")]
    [InlineData(0, "210mm")]
    public void A_sheet_that_names_no_paper_prints_on_the_default_paper(int? code, string? width)
    {
        // §5.1: no attribute, or code 0, which Excel 16.0.20625 prints on the printer's paper as it does a
        // sheet without a pageSetup. A width without its height is no paper either (OPEN-16).
        PageSetup setup = PageSetupRun.EmptyPageSetup with { PaperSize = code, PaperWidth = width };

        PageSetupRunResult asItIs = PageSetupRun.Resolve(PageSetupRun.Print(setup));
        (asItIs.Setup.PaperWPt, asItIs.Setup.PaperHPt).ShouldBe((612.0, 792.0));

        PageSetupRunResult onA4 = PageSetupRun.Resolve(PageSetupRun.Print(setup), DefaultPaper.A4);
        onA4.Setup.PaperWPt.ShouldBe(210.0 * 72.0 / 25.4, tolerance: Eps);
        onA4.Setup.PaperHPt.ShouldBe(297.0 * 72.0 / 25.4, tolerance: Eps);

        // Nothing is approximated, so nothing is said: code 0 used to be W3001.
        foreach (PageSetupRunResult run in new[] { asItIs, onA4 })
        {
            run.Warnings.ShouldBeEmpty();
            run.Feature(Features.F_LAY_Paper, FeatureStatus.Rendered).Count.ShouldBe(1);
        }
    }

    [Fact]
    public void A_sheet_without_print_markup_takes_the_default_paper_turned_only_when_it_asks()
    {
        PageSetupRunResult portrait = PageSetupRun.Resolve(print: null, DefaultPaper.A4);
        portrait.Setup.PaperWPt.ShouldBe(210.0 * 72.0 / 25.4, tolerance: Eps);

        PageSetupRunResult landscape = PageSetupRun.Resolve(
            PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Orientation = "landscape" }),
            DefaultPaper.A4);
        landscape.Setup.PaperWPt.ShouldBe(297.0 * 72.0 / 25.4, tolerance: Eps);
        landscape.Setup.PaperHPt.ShouldBe(210.0 * 72.0 / 25.4, tolerance: Eps);
    }

    [Fact]
    public void A_sheet_that_names_a_paper_keeps_it_whatever_the_default_paper()
    {
        static PageSetupRunResult On(PageSetup setup) =>
            PageSetupRun.Resolve(PageSetupRun.Print(setup), DefaultPaper.A4);

        PageSetup empty = PageSetupRun.EmptyPageSetup;
        On(empty with { PaperSize = 1 }).Setup.PaperHPt.ShouldBe(792.0);
        On(empty with { PaperSize = 5 }).Setup.PaperHPt.ShouldBe(1008.0);
        On(empty with { PaperWidth = "8.5in", PaperHeight = "11in" }).Setup.PaperHPt.ShouldBe(792.0);

        // An unknown code is a name too, only not one §5.1 knows: Letter, and it is said.
        PageSetupRunResult unknown = On(empty with { PaperSize = 99 });
        unknown.Setup.PaperHPt.ShouldBe(792.0);
        unknown.Count(LayoutWarnings.UnknownPaperSize).ShouldBe(1);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("default", false)]
    [InlineData("portrait", false)]
    [InlineData("landscape", true)]
    [InlineData("Landscape", false)]
    [InlineData("sideways", false)]
    public void Orientation_is_landscape_only_for_the_one_spelling_section_5_2_names(
        string? orientation,
        bool expected)
    {
        // §5.2: "@orientation ∈ {default, portrait, landscape}; `default` = portrait". The
        // case-varied and out-of-set rows are OPEN-17's implemented fallback — the schema's own
        // default, silently, because the value names no behaviour to approximate and FS-03's table
        // has no code for it.
        Section("### 5.2 ", "### 5.3 ").ShouldContain("`default` = portrait");

        PageSetupRunResult run = Resolve(setup => setup with { PaperSize = 9, Orientation = orientation });

        run.Setup.Landscape.ShouldBe(expected);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Landscape_swaps_the_resolved_size_whether_it_came_from_the_table_or_the_attributes()
    {
        // FS-03's own fixture row: "A4 landscape pages are 841.89 × 595.28 pt". And §5.2's rule is
        // stated against "the resolved paper size" with no qualification, so an explicit
        // paperWidth/paperHeight pair swaps too.
        PageSetupRunResult table = Resolve(setup => setup with { PaperSize = 9, Orientation = "landscape" });

        Math.Round(table.Setup.PaperWPt, 2).ShouldBe(841.89, tolerance: 1e-9);
        Math.Round(table.Setup.PaperHPt, 2).ShouldBe(595.28, tolerance: 1e-9);
        table.Setup.Landscape.ShouldBeTrue();

        PageSetupRunResult explicitly = Resolve(setup => setup with
        {
            Orientation = "landscape",
            PaperWidth = "4in",
            PaperHeight = "9in",
        });

        explicitly.Setup.PaperWPt.ShouldBe(648.0);
        explicitly.Setup.PaperHPt.ShouldBe(288.0);
    }

    [Fact]
    public void An_absent_scale_is_a_hundred_percent_and_records_a_rendered_occurrence()
    {
        PageSetupRunResult run = PageSetupRun.Resolve(PageSetupRun.Print(PageSetupRun.EmptyPageSetup));

        run.Setup.ScalePercent.ShouldBe(100);
        run.Setup.FitToWidth.ShouldBeNull();
        run.Setup.FitToHeight.ShouldBeNull();
        run.Feature(Features.F_LAY_Scale, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(500, 400)]
    [InlineData(401, 400)]
    [InlineData(9, 10)]
    [InlineData(0, 10)]
    public void A_scale_outside_ten_to_four_hundred_clamps_with_W3002(int stated, int clamped)
    {
        // §5.3 step 1, and FS-03's fixture row for it ("scale=500 → 400 + W3002"). Info severity,
        // per FS-03's own table — and therefore exit 0 since RE-1148: a scale brought inside the
        // range Excel itself enforces is the file's own number, not a deviation, and FS-09 §4's
        // floor is what stops it charging one.
        Section("### 5.3 ", "### 5.4 ").ShouldContain("s = clamp(pageSetup/@scale default 100, 10, 400)");

        PageSetupRunResult run = Resolve(setup => setup with { Scale = stated });

        run.Setup.ScalePercent.ShouldBe(clamped);
        run.Warning(LayoutWarnings.ScaleClamped).Message
            .ShouldBe($"scale {stated} outside 10–400; clamped to {clamped}");
        run.Warning(LayoutWarnings.ScaleClamped).Severity.ShouldBe(WarningSeverity.Info);
        run.Feature(Features.F_LAY_Scale, FeatureStatus.Approximated).Detail
            .ShouldBe(PageSetupResolver.ScaleClampedDetail);
        run.ExitCode.ShouldBe(1);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(250)]
    [InlineData(400)]
    public void A_scale_inside_the_range_passes_through_untouched(int stated)
    {
        // The bounds are inclusive, which is what makes 10 and 400 worth their own rows: a clamp
        // written with the wrong comparison would warn on the two values that need no warning.
        PageSetupRunResult run = Resolve(setup => setup with { Scale = stated });

        run.Setup.ScalePercent.ShouldBe(stated);
        run.Warnings.ShouldBeEmpty();
        run.Feature(Features.F_LAY_Scale, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void Fit_mode_settles_the_two_targets_and_leaves_the_scale_to_the_search()
    {
        // §5.3 step 1 is the ONLY step this child implements, and the seam it leaves is the pair:
        // ScalePercent is final iff FitToWidth is null. In fit mode @scale has no meaning at all —
        // step 1 is the only step that reads it — so a 500 here must NOT clamp and must NOT warn.
        PageSetupRunResult run = PageSetupRun.Resolve(PageSetupRun.Print(
            PageSetupRun.EmptyPageSetup with { Scale = 500, FitToWidth = 2, FitToHeight = 0 },
            fitToPage: true));

        run.Setup.FitToWidth.ShouldBe(2);
        run.Setup.FitToHeight.ShouldBe(0);
        run.Setup.ScalePercent.ShouldBe(100);

        run.Warnings.ShouldBeEmpty();
        run.Mentions(Features.F_LAY_Scale).ShouldBeFalse();
    }

    [Fact]
    public void Fit_mode_applies_step_2s_default_of_one_to_an_absent_target()
    {
        // "fw = @fitToWidth (default 1), fh = @fitToHeight (default 1)". The default is 1 and not 0,
        // and the difference is the whole axis: 0 means unconstrained.
        Section("### 5.3 ", "### 5.4 ").ShouldContain("`0` means that axis is unconstrained");

        PageSetupRunResult run = PageSetupRun.Resolve(
            PageSetupRun.Print(PageSetupRun.EmptyPageSetup, fitToPage: true));

        run.Setup.FitToWidth.ShouldBe(1);
        run.Setup.FitToHeight.ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void Fit_to_page_that_is_not_true_takes_the_fixed_branch(bool? fitToPage)
    {
        // "If sheetPr/pageSetUpPr/@fitToPage ≠ true" — which an absent pageSetUpPr and a stated
        // `0` both are. A resolver keying on `is not null` would put a fitToPage="0" sheet into the
        // fit search, where its @scale would be ignored.
        PageSetupRunResult run = PageSetupRun.Resolve(PageSetupRun.Print(
            PageSetupRun.EmptyPageSetup with { Scale = 250, FitToWidth = 3 },
            fitToPage));

        run.Setup.ScalePercent.ShouldBe(250);
        run.Setup.FitToWidth.ShouldBeNull();
        run.Setup.FitToHeight.ShouldBeNull();
    }

    [Fact]
    public void An_absent_pageMargins_takes_the_Normal_preset_in_both_of_the_units_section_5_4_prints()
    {
        // §5.4 states the preset twice, once in inches and once in points, and the two spellings are
        // not interchangeable in binary floating point — 0.3 × 72 is not the double nearest 21.6. So
        // the code holds the point figures and this is the double entry: the inch figures FS-03
        // prints have to land within EPS of them.
        string margins = Section("### 5.4 ", "### 5.5 ");
        margins.ShouldContain("left/right 0.7″ (50.4 pt), top/bottom 0.75″ (54 pt), header/footer 0.3″ (21.6 pt)");

        PageSetupRunResult run = PageSetupRun.Resolve(PageSetupRun.Print());

        run.Setup.Margins.ShouldBe(new MarginsPt(50.4, 50.4, 54.0, 54.0, 21.6, 21.6));

        (0.7 * 72.0).ShouldBe(PageSetupResolver.NormalLeftRightPt, tolerance: Eps);
        (0.75 * 72.0).ShouldBe(PageSetupResolver.NormalTopBottomPt, tolerance: Eps);
        (0.3 * 72.0).ShouldBe(PageSetupResolver.NormalHeaderFooterPt, tolerance: Eps);

        // And why the constants are the point figures rather than the multiplication: two of the
        // three products land on the double the FS's point figure spells, and the third does not.
        // 0.3 × 72 is 21.599999999999998, one representation step below it. Nothing renders
        // differently — the gap is 1.8e-15 pt — but a preset written as `0.3 * 72.0` would make two
        // sheets stating the same margin compare unequal, and a `with`-based fixture golden would
        // then encode whichever spelling was written first.
        (0.7 * 72.0).ShouldBe(PageSetupResolver.NormalLeftRightPt);
        (0.75 * 72.0).ShouldBe(PageSetupResolver.NormalTopBottomPt);
        (0.3 * 72.0).ShouldNotBe(PageSetupResolver.NormalHeaderFooterPt);
    }

    [Fact]
    public void Stated_margins_are_inches_times_seventy_two()
    {
        // Six different values, so a slot swap is a failure rather than a coincidence.
        Section("### 5.4 ", "### 5.5 ").ShouldContain("are **inches**; × 72 → pt");

        PageSetupRunResult run = PageSetupRun.Resolve(new PrintSettings(
            null,
            null,
            null,
            new PageMargins(0.25, 0.5, 1.0, 1.25, 0.125, 0.375),
            null,
            [],
            []));

        run.Setup.Margins.ShouldBe(new MarginsPt(18.0, 36.0, 72.0, 90.0, 9.0, 27.0));
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_margin_wider_than_any_paper_is_held_to_the_widest()
    {
        PageSetupRunResult run = PageSetupRun.Resolve(new PrintSettings(
            null,
            null,
            null,
            new PageMargins(1e300, 200.0, 201.0, -1e300, 1e30, 0.3),
            null,
            [],
            []));

        run.Setup.Margins.ShouldBe(new MarginsPt(14400.0, 14400.0, 14400.0, -14400.0, 14400.0, 0.3 * 72.0));
    }

    [Fact]
    public void A_partly_stated_pageMargins_takes_the_preset_for_each_attribute_it_omits()
    {
        // OPEN-18's implemented reading. The shape is out of contract — all six attributes are
        // required, and Excel refuses a file missing one — but the carrier can express it, so this
        // module has to answer for it rather than dereferencing a null.
        PageSetupRunResult run = PageSetupRun.Resolve(new PrintSettings(
            null,
            null,
            null,
            PageSetupRun.EmptyPageMargins with { Left = 1.0 },
            null,
            [],
            []));

        run.Setup.Margins.ShouldBe(new MarginsPt(72.0, 50.4, 54.0, 54.0, 21.6, 21.6));
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_printable_body_rect_is_the_one_section_5_4_states()
    {
        // §5.4's geometry, computed off the record the way every consumer will: the body is
        // [left, pageW − right] × [top, pageH − bottom], and the header/footer bands do not move it.
        Section("### 5.4 ", "### 5.5 ").ShouldContain("`x ∈ [left, pageW − right]`, `y ∈ [top, pageH − bottom]`");

        PageSetupRunResult run = Resolve(setup => setup with { PaperSize = 1 });
        MarginsPt margins = run.Setup.Margins;

        (run.Setup.PaperWPt - margins.Left - margins.Right).ShouldBe(612.0 - 100.8, tolerance: Eps);
        (run.Setup.PaperHPt - margins.Top - margins.Bottom).ShouldBe(792.0 - 108.0, tolerance: Eps);
    }

    [Fact]
    public void A_header_band_at_or_past_the_top_margin_overlaps_the_body_and_raises_nothing()
    {
        // §5.4's own words: "if `header ≥ top` the header can overlap body content; render both, no
        // warning (matches the format's semantics)". The body must not be pushed down, and the
        // module must not editorialise about it.
        Section("### 5.4 ", "### 5.5 ")
            .ShouldContain("if `header ≥ top` the header can overlap body content; render both, no warning");

        PageSetupRunResult run = PageSetupRun.Resolve(new PrintSettings(
            null,
            null,
            null,
            new PageMargins(0.7, 0.7, 0.5, 0.75, 1.0, 1.5),
            null,
            [],
            []));

        run.Setup.Margins.Header.ShouldBe(72.0);
        run.Setup.Margins.Top.ShouldBe(36.0);
        run.Setup.Margins.Header.ShouldBeGreaterThan(run.Setup.Margins.Top);

        // The body still starts at `top`, unmoved, and nothing was reported.
        run.Warnings.ShouldBeEmpty();
        run.Features.Select(static entry => entry.Status).ShouldAllBe(static status => status == FeatureStatus.Rendered);
    }

    [Theory]
    [InlineData(null, ErrorDisplay.Displayed)]
    [InlineData("displayed", ErrorDisplay.Displayed)]
    [InlineData("blank", ErrorDisplay.Blank)]
    [InlineData("dash", ErrorDisplay.Dash)]
    [InlineData("NA", ErrorDisplay.NA)]
    [InlineData("na", ErrorDisplay.Displayed)]
    [InlineData("hidden", ErrorDisplay.Displayed)]
    public void The_errors_attribute_resolves_and_is_carried_with_no_entry_of_its_own(
        string? errors,
        ErrorDisplay expected)
    {
        // §5.5's row maps the four ST_PrintError values onto four display texts, and §5.5 is where
        // the mapping happens; the APPLICATION is the §8 cell-content child's, which is why no
        // F-LAY-print-errors occurrence is recorded here. An occurrence of that feature is an error
        // cell displayed under the rule, and this stage never sees a cell.
        Section("### 5.5 ", "## 6. ")
            .ShouldContain("`displayed` → FS-02 string as-is; `blank` → empty; `dash` → `--`; `NA` → `#N/A`");

        PageSetupRunResult run = Resolve(setup => setup with { Errors = errors });

        run.Setup.Errors.ShouldBe(expected);
        run.Warnings.ShouldBeEmpty();
        run.Mentions(Features.F_LAY_PrintErrors).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 2)]
    public void blackAndWhite_and_draft_each_raise_W3018_and_one_occurrence(
        bool blackAndWhite,
        bool draft,
        int expected)
    {
        // §5.5: "ignored with W3018 info; grayscale/skip-drawings at M5". One warning per option
        // because the template has an {option} hole, and one occurrence per option because a sheet
        // setting both has asked for two things it did not get.
        Section("### 5.5 ", "## 6. ").ShouldContain("ignored with `W3018` info");

        PageSetupRunResult run = Resolve(setup => setup with
        {
            BlackAndWhite = blackAndWhite,
            Draft = draft,
        });

        run.Count(LayoutWarnings.PrintOptionIgnored).ShouldBe(expected);
        run.Warnings.Select(static warning => warning.Message)
            .Where(static message => message.EndsWith("print option ignored until M5", StringComparison.Ordinal))
            .ShouldBe(
                (blackAndWhite ? (string[])["blackAndWhite print option ignored until M5"] : [])
                    .Concat(draft ? (string[])["draft print option ignored until M5"] : []),
                ignoreOrder: true);

        run.Warnings.ShouldAllBe(static warning => warning.Severity == WarningSeverity.Info);

        FeatureEntry entry = run.Feature(Features.F_LAY_BwDraft, FeatureStatus.Approximated);
        entry.Count.ShouldBe(expected);
        entry.Detail.ShouldBe(PageSetupResolver.BlackAndWhiteOrDraftDetail);

        // approximated, not unsupported: OPEN-19's reading, and the exit code that turns on it.
        run.ExitCode.ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void An_unset_blackAndWhite_or_draft_produces_nothing(bool? unset)
    {
        PageSetupRunResult run = Resolve(setup => setup with { BlackAndWhite = unset, Draft = unset });

        run.Warnings.ShouldBeEmpty();
        run.Mentions(Features.F_LAY_BwDraft).ShouldBeFalse();
    }

    [Theory]
    [InlineData("asDisplayed")]
    [InlineData("atEnd")]
    [InlineData("somethingElse")]
    public void cellComments_other_than_none_is_W3016_and_an_unsupported_occurrence(string comments)
    {
        // §5.5 names both halves of this row outright — the code and the status — which is why it is
        // the one §5.5 row that needed no reading. FS-01's own DetectOnlyParts records `skipped` on
        // the same id when a comments PART is present, and its comment there says why the two
        // statuses split: nothing is printed either way, but only this branch was ASKED to print.
        Section("### 5.5 ", "## 6. ")
            .ShouldContain("detect → `W3016`, feature `F-LAY-comments-print` `unsupported`");

        PageSetupRunResult run = Resolve(setup => setup with { CellComments = comments });

        run.Warning(LayoutWarnings.CellCommentsNotSupported).Message
            .ShouldBe($"cellComments='{comments}' not supported until M6; comments not printed");
        run.Warning(LayoutWarnings.CellCommentsNotSupported).Severity.ShouldBe(WarningSeverity.Warn);

        run.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Unsupported).Detail
            .ShouldBe(PageSetupResolver.CellCommentsDetail);

        // FS-09 §4: any unsupported occurrence is exit 2, whatever the warning's severity.
        run.ExitCode.ShouldBe(2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("none")]
    public void cellComments_that_asks_for_nothing_produces_nothing(string? comments)
    {
        PageSetupRunResult run = Resolve(setup => setup with { CellComments = comments });

        run.Warnings.ShouldBeEmpty();
        run.Mentions(Features.F_LAY_CommentsPrint).ShouldBeFalse();
    }

    [Fact]
    public void The_attributes_section_5_5_ignores_silently_have_nowhere_to_arrive_and_nothing_to_report()
    {
        // "no PDF semantics; PNG dpi comes from FS-10 options; ignored silently". The silence is
        // structural rather than a branch that could rot: FS-01 §4.10 does not carry these four at
        // all, so this asserts the absence at the type level as well as in the report.
        Section("### 5.5 ", "## 6. ").ShouldContain("ignored silently");

        string[] members =
        [
            .. typeof(PageSetup).GetConstructors().Single().GetParameters()
                .Select(static parameter => parameter.Name!),
        ];

        foreach (string ignored in (string[])
            ["HorizontalDpi", "VerticalDpi", "Copies", "UsePrinterDefaults", "UseprinterDefaults"])
        {
            members.ShouldNotContain(ignored, StringComparer.OrdinalIgnoreCase);
        }

        // And the resolution of a sheet that states everything else stays free of them either way.
        PageSetupRunResult run = Resolve(setup => setup with { PaperSize = 9, Scale = 100 });

        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Every_attribute_section_5_5_hands_on_reaches_the_resolved_setup()
    {
        // The rows §5.5 dispositions as "see §6.4 / §6.5 / §7 / §11.3": each is CARRIED and nothing
        // more, because the child that owns the section is the one that can report on it. A value
        // dropped here is a warning a sibling cannot raise, which is the failure ResolvedPageSetup's
        // own remarks warn about for @headings.
        PageSetupRunResult run = PageSetupRun.Resolve(new PrintSettings(
            null,
            PageSetupRun.EmptyPageSetup with
            {
                FirstPageNumber = 7,
                UseFirstPageNumber = true,
                PageOrder = "overThenDown",
            },
            new PrintOptions(HorizontalCentered: true, VerticalCentered: true, Gridlines: true, Headings: true),
            null,
            null,
            [],
            []));

        run.Setup.FirstPageNumber.ShouldBe(7);
        run.Setup.UseFirstPageNumber.ShouldBeTrue();
        run.Setup.Order.ShouldBe(PageOrder.OverThenDown);
        run.Setup.HCenter.ShouldBeTrue();
        run.Setup.VCenter.ShouldBeTrue();
        run.Setup.PrintGridlines.ShouldBeTrue();
        run.Setup.PrintHeadings.ShouldBeTrue();

        // None of them is this child's to report on — §7 raises W3007 for the headings, §6.5 and
        // §11.3 emit nothing at all — so the resolution itself stays silent.
        run.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, PageOrder.DownThenOver)]
    [InlineData("downThenOver", PageOrder.DownThenOver)]
    [InlineData("overThenDown", PageOrder.OverThenDown)]
    [InlineData("OverThenDown", PageOrder.DownThenOver)]
    [InlineData("sideways", PageOrder.DownThenOver)]
    public void The_page_order_outside_its_set_is_the_default_section_6_4_names(string? order, PageOrder expected)
    {
        // OPEN-17 again, on the third of its three attributes. §6.4 spells its default in words.
        Section("### 6.4 ", "### 6.5 ").ShouldContain("downThenOver (default)");

        PageSetupRunResult run = Resolve(setup => setup with { PageOrder = order });

        run.Setup.Order.ShouldBe(expected);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_absent_headerFooter_takes_section_11_1s_defaults_and_a_stated_one_is_resolved()
    {
        // §11.1's four attribute defaults are not the schema's zero for two of them, which is the
        // whole reason Rendlio.Model leaves them null. Resolving them is §5's job because
        // ResolvedPageSetup carries the spec, and §11 reads a spec whose members are never null.
        PageSetupRun.Resolve(PageSetupRun.Print()).Setup.Hf.ShouldBeSameAs(HeaderFooterSpec.Defaults);

        PageSetupRunResult stated = PageSetupRun.Resolve(new PrintSettings(
            null,
            null,
            null,
            null,
            PageSetupRun.EmptyHeaderFooter with { OddHeader = "&LQ3", ScaleWithDoc = false },
            [],
            []));

        stated.Setup.Hf.OddHeader.ShouldBe("&LQ3");
        stated.Setup.Hf.OddFooter.ShouldBeEmpty();
        stated.Setup.Hf.ScaleWithDoc.ShouldBeFalse();
        stated.Setup.Hf.AlignWithMargins.ShouldBeTrue();
        stated.Setup.Hf.DifferentFirst.ShouldBeFalse();
    }

    [Fact]
    public void The_screen_only_artefacts_of_section_10_produce_no_occurrence_and_no_warning()
    {
        // §10's *list* has no member this resolver could read even if it wanted to: panes,
        // selection, zoom, topLeftCell, the view type and showGridLines never reach the model at
        // all, and sheetPr/@tabColor is read-and-discarded by FS-01 §3. (§10's one exception, the
        // sheet background, is a member of SheetDetections and is the test below's.) What CAN be
        // asserted here is that a fully-stated model with every FS-01 fact a sheet carries still
        // produces nothing beyond §5's own three faithful entries — the workbook-level half is
        // LAY/paper-orientation's.
        Section("## 10. ", "## 11. ")
            .ShouldContain("these produce no feature occurrence and no warning");

        Sheet sheet = PageSetupRun.Sheet(PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { PaperSize = 9 }))
            with
        {
            RightToLeft = true,
            Format = new SheetFormat(20.0, true, 8, 12.0, ZeroHeight: true),
        };

        PageSetupRunResult run = PageSetupRun.Resolve(sheet);

        run.Warnings.ShouldBeEmpty();
        run.Features.Select(static entry => (entry.Id, entry.Status)).Order().ShouldBe(
        [
            (Features.F_LAY_Margins, FeatureStatus.Rendered),
            (Features.F_LAY_Paper, FeatureStatus.Rendered),
            (Features.F_LAY_Scale, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void A_sheet_background_is_section_10s_one_exception_and_takes_skipped()
    {
        // §10's exception, read off the document first so the assertion is about what the FS says
        // and not about what this file remembers: one W3015, info, and one occurrence at
        // `skipped` — the status §10 now states outright rather than leaving to the resolver.
        string section = Section("## 10. ", "## 11. ");
        section.ShouldContain("W3015");
        section.ShouldContain("`skipped`");

        Sheet sheet = PageSetupRun.Sheet(null) with
        {
            Detections = SheetDetections.None with { Background = true },
        };

        PageSetupRunResult run = PageSetupRun.Resolve(sheet);

        ReportWarning warning = run.Warning(LayoutWarnings.BackgroundImageNotPrinted);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Sheet background image not printed (matches Excel)");
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe(PageSetupRun.SheetName);

        FeatureEntry entry = run.Feature(Features.F_LAY_Background, FeatureStatus.Skipped);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(PageSetupResolver.BackgroundImageDetail);

        // `skipped` never reaches FS-10 §4's exit-2 ladder — the whole reason §10 chose it over
        // `unsupported` for a construct that changes no pixel. And exit 0, not 1: §10's own
        // message says the omission *matches Excel*, so there is no deviation here for a verdict
        // to report, and FS-09 §4's severity floor lets the `info` through. The two halves of
        // §10's choice now agree — a construct that changes no pixel costs neither the status nor
        // the exit code.
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_sheet_background_reports_with_no_print_markup_at_all_and_only_once()
    {
        // The structural half, and the reason the emit is not inside ReportDispositions: that
        // method returns early on a null `pageSetup`, and a sheet may state a background and no
        // print markup whatever — which is the commonest shape there is. Asserted against the
        // sheet's WHOLE report, so a second W3015 or a stray occurrence would show.
        PageSetupRunResult stated = PageSetupRun.Resolve(
            PageSetupRun.Sheet(null) with { Detections = SheetDetections.None with { Background = true } });

        stated.Warnings.Select(static warning => warning.Code)
            .ShouldBe([LayoutWarnings.BackgroundImageNotPrinted]);
        stated.Features.Select(static entry => (entry.Id, entry.Status)).Order().ShouldBe(
        [
            (Features.F_LAY_Background, FeatureStatus.Skipped),
            (Features.F_LAY_Margins, FeatureStatus.Rendered),
            (Features.F_LAY_Paper, FeatureStatus.Rendered),
            (Features.F_LAY_Scale, FeatureStatus.Rendered),
        ]);

        // The control arm: the same sheet with the flag clear owes neither entry. Without it a
        // resolver that reported unconditionally would satisfy everything above.
        PageSetupRunResult clear = PageSetupRun.Resolve(PageSetupRun.Sheet(null));

        clear.Warnings.ShouldBeEmpty();
        clear.Mentions(Features.F_LAY_Background).ShouldBeFalse();
        clear.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Resolving_the_same_sheet_twice_yields_the_same_setup_and_the_same_report()
    {
        // FS-03 §1 and FS-00 §3 R4: a pure function of (model, options). The two runs use separate
        // report builders, so this covers the accumulator's ordering as well as the resolution —
        // which is what a --deterministic double-run IR diff will lean on once §12 emits one.
        PrintSettings print = new(
            FitToPage: null,
            PageSetup: PageSetupRun.EmptyPageSetup with
            {
                PaperSize = 99,
                Scale = 500,
                Orientation = "landscape",
                BlackAndWhite = true,
                Draft = true,
                CellComments = "asDisplayed",
                Errors = "dash",
            },
            PrintOptions: new PrintOptions(true, false, true, false),
            PageMargins: new PageMargins(0.25, 0.5, 1.0, 1.25, 0.125, 0.375),
            HeaderFooter: PageSetupRun.EmptyHeaderFooter with { OddFooter = "&CPage &P" },
            RowBreaks: [],
            ColumnBreaks: []);

        PageSetupRunResult first = PageSetupRun.Resolve(print);
        PageSetupRunResult second = PageSetupRun.Resolve(print);

        first.Setup.ShouldBe(second.Setup);
        first.Warnings.Select(static warning => (warning.Code, warning.Severity, warning.Message))
            .ShouldBe(second.Warnings.Select(static warning => (warning.Code, warning.Severity, warning.Message)));
        first.Features.Select(static entry => (entry.Id, entry.Status, entry.Count, entry.Detail))
            .ShouldBe(second.Features.Select(static entry => (entry.Id, entry.Status, entry.Count, entry.Detail)));
        first.ExitCode.ShouldBe(second.ExitCode);
    }

    [Fact]
    public void The_resolver_refuses_a_null_sheet_or_a_null_report()
    {
        Should.Throw<ArgumentNullException>(() =>
                PageSetupResolver.Resolve(null!, new ReportBuilder(LayoutWarnings.Messages)))
            .ParamName.ShouldBe("sheet");

        Should.Throw<ArgumentNullException>(() =>
                PageSetupResolver.Resolve(PageSetupRun.Sheet(null), null!))
            .ParamName.ShouldBe("report");
    }

    /// <summary>Resolves a sheet whose only markup is one <c>pageSetup</c>, narrowed by the caller.</summary>
    /// <param name="narrow">What the case states on top of an all-absent <c>pageSetup</c>.</param>
    /// <returns>The outcome.</returns>
    private static PageSetupRunResult Resolve(Func<PageSetup, PageSetup> narrow) =>
        PageSetupRun.Resolve(PageSetupRun.Print(narrow(PageSetupRun.EmptyPageSetup)));

    private static string Section(string from, string to)
    {
        string document = RepoPaths.Text(Fs03);
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, to);
        return document[start..end];
    }
}
