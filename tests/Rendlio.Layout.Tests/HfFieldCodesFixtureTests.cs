using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/hf-field-codes</c> — FS-03 §11.1–§11.2 over one committed workbook: every M1
/// field code expanded on every page of a three-page sheet and a one-page sheet, <c>&amp;&amp;</c>
/// literal, sizes and fonts, the seven toggles, a colour, a line break, and the three reported gaps.
/// </summary>
public sealed class HfFieldCodesFixtureTests
{
    private const string Fixture = HeaderFooterFixtures.FieldCodes;

    [Fact]
    public void The_job_is_four_pages_and_every_page_carries_layer_8()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Result.PageMaps.Select(static map => (map.SheetName, map.PageCount)).ShouldBe([("Codes", 3), ("Second", 1)]);
        run.Result.Ir.Pages.Count.ShouldBe(4);
        run.Result.Ir.Pages.ShouldAllBe(static page => page.Ops.Count > PageAssembly.FrameOpCount);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Every_M1_code_expands_on_the_first_page_in_string_order()
    {
        // The fixture table's row: "every M1 code expands; && literal; &12 sizes; toggles nest". The
        // ops are in §11.4's order — header L, C, R, then footer L, C, R — and each section's runs
        // are the string's runs after §11.1's state and §11.2's expansion.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        Text(run.Result.Ir.Pages[0]).Select(static op => op.Unicode).ShouldBe(
        [
            // Header, left: a Cambria Bold 14 run, then the default face at 11 with each toggle on
            // for one character.
            "Serif 14", " ", "B", "I",

            // Header, center: &P of &N (&P+1/&P-10) on logical page 1 of a physical four.
            "1 of 4 (2/-9)",

            // Header, right: &D &T under --deterministic.
            "1/1/2000 00:00:00",

            // Footer, left: two && pairs and a line break.
            "&&literal", "second line",

            // Footer, center: &U, &E, &S, then &X and &Y, each around one character.
            "U", " ", "E", " ", "S", " ", "2", "2",

            // Footer, right: a red run, then black — the unparseable &K01+000 literal minus its
            // ampersand, the lenient &Q, the file name, the tab name, and nothing for &Z and &G.
            "red", " K01+000 Qq input.xlsx Codes",
        ]);
    }

    [Fact]
    public void The_page_fields_follow_the_page_and_the_second_sheet_sees_the_documents_total()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        Center(run.Result.Ir.Pages[1]).ShouldBe("2 of 4 (3/-8)");
        Center(run.Result.Ir.Pages[2]).ShouldBe("3 of 4 (4/-7)");
        Text(run.Result.Ir.Pages[3]).Select(static op => op.Unicode).ShouldBe(["Sheet Second page 4 of 4"]);
    }

    [Fact]
    public void Sizes_fonts_and_toggles_reach_the_runs()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        IReadOnlyList<IrFont> fonts = run.Result.Ir.Fonts;
        IrTextOp[] ops = Text(run.Result.Ir.Pages[0]);

        // &"Cambria,Bold"&14 → Caladea Bold at 14 (FS-06 §3); &"-,Regular"&11 → the default face at 11.
        ops[0].SizePt.ShouldBe(14.0);
        (fonts[ops[0].FontId].Family, fonts[ops[0].FontId].Weight).ShouldBe(("Caladea", 700));
        ops[1].SizePt.ShouldBe(11.0);
        (fonts[ops[1].FontId].Family, fonts[ops[1].FontId].Weight, fonts[ops[1].FontId].Italic).ShouldBe(("Carlito", 400, false));
        (fonts[ops[2].FontId].Weight, fonts[ops[2].FontId].Italic).ShouldBe((700, false));
        (fonts[ops[3].FontId].Weight, fonts[ops[3].FontId].Italic).ShouldBe((400, true));

        // fonts[] is dense in first-use order (FS-08 §3), and the first use is no longer a header
        // run: §12 paints layer 6 before the §11 composer, so the plain Carlito this workbook's cell
        // labels resolve to is id 0 and the Caladea the first header run asks for is id 1. Before
        // RE-622 the order was Caladea first. Every read above is by `ops[i].FontId` and so is
        // indifferent to it; this row is the one that states the order, which is why it moved.
        fonts.Select(static font => (font.Family, font.Weight, font.Italic))
            .ShouldBe([("Carlito", 400, false), ("Caladea", 700, false), ("Carlito", 700, false), ("Carlito", 400, true)]);

        // &X and &Y: FS-06 §7's 2/3 size, one above and one below the baseline they share.
        IrTextOp superscript = ops[14];
        IrTextOp subscript = ops[15];
        superscript.SizePt.ShouldBe(11.0 * 2.0 / 3.0, tolerance: 1e-9);
        subscript.SizePt.ShouldBe(11.0 * 2.0 / 3.0, tolerance: 1e-9);
        superscript.YBaselinePt.ShouldBeLessThan(ops[13].YBaselinePt);
        subscript.YBaselinePt.ShouldBeGreaterThan(ops[13].YBaselinePt);

        // &KFF0000 then &K000000.
        ops[16].Rgba.ShouldBe(Rgba.FromRgb(0xFF, 0x00, 0x00).Value);
        ops[17].Rgba.ShouldBe(Rgba.Black.Value);

        // &U, &E and &S draw FS-06 §8's rules: one, two and one rectangles after their runs.
        run.Result.Ir.Pages[0].OutsideTheBodyClip().OfType<IrFillRectOp>().Count().ShouldBe(4);
    }

    [Fact]
    public void The_three_gaps_are_reported_once_per_sheet_and_the_faithful_rest_once_per_sheet()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        var codes = ReportLocation.ForSheet("Codes");

        // §11.1 rule 6 (OPEN-14), §11.2's &Z and &G — each decided when the string was tokenised,
        // once for the sheet, not once per page.
        run.LayoutWarnings.Select(static warning => (warning.Code, warning.Message, warning.Location)).ShouldBe(
        [
            (LayoutWarnings.HeaderFooterPictureNotRendered, "Header/footer picture (&G) not rendered until M4", codes),
            (LayoutWarnings.UnparseableHeaderFooterSequence, "Unparseable header/footer sequence '&K01+000' rendered literally", codes),
            (LayoutWarnings.PathFieldEmpty, "&Z path field rendered empty until M4", codes),
        ]);

        FeatureEntry rendered = run.Feature(Features.F_LAY_Hf, FeatureStatus.Rendered);
        rendered.Count.ShouldBe(2);
        rendered.Locations.ShouldBe([codes, ReportLocation.ForSheet("Second")]);

        FeatureEntry approximated = run.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated);
        approximated.Count.ShouldBe(1);
        approximated.Detail.ShouldBe(HeaderFooterTokenizer.UnparseableSequenceDetail);

        run.Feature(Features.F_LAY_HfPath, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Feature(Features.F_LAY_HfPicture, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.Mentions(Features.F_LAY_HfVariants).ShouldBeFalse();

        // FS-06 §3's substitutions are in the same report, as the shaping stage wrote them.
        run.Mentions(Features.F_TXT_MetricSubst).ShouldBeTrue();
    }

    [Fact]
    public void A_non_deterministic_run_prints_the_injected_timestamp_and_is_itself_repeatable()
    {
        // The DONE WHEN clause: the double-run diff, in non-deterministic mode with one injected
        // timestamp, is what shows no ambient clock reached the page.
        var options = new RenderOptions(
            deterministic: false,
            referenceDateTime: new DateTime(2026, 8, 19, 13, 5, 9, DateTimeKind.Utc),
            LayoutEngineRun.Options.Culture,
            "quarterly.xlsx");

        LayoutEngineRunResult first = LayoutEngineRun.Layout(Fixture, options);
        LayoutEngineRunResult second = LayoutEngineRun.Layout(Fixture, options);

        first.Canonical.ShouldBe(second.Canonical);
        first.Result.Ir.Meta.Deterministic.ShouldBeFalse();
        Text(first.Result.Ir.Pages[0])[5].Unicode.ShouldBe("8/19/2026 13:05:09");
        Text(first.Result.Ir.Pages[0])[17].Unicode.ShouldBe(" K01+000 Qq quarterly.xlsx Codes");
    }

    [Fact]
    public void A_withheld_file_name_renders_an_empty_ampersand_F_and_nothing_in_its_place()
    {
        // FS-03 §11.2's row: `&F` is "file name (FS-09 `input.fileName`; empty if withheld)", and
        // FS-09 §2 omits the field for a stdin run — so the host passes the empty string and §11.2
        // is satisfied by the field expanding to nothing. The run above is the same footer with
        // `quarterly.xlsx`; the only difference here is the option, so what the field contributes
        // is exactly the difference between the two strings.
        var withheld = new RenderOptions(
            deterministic: false,
            referenceDateTime: new DateTime(2026, 8, 19, 13, 5, 9, DateTimeKind.Utc),
            LayoutEngineRun.Options.Culture,
            inputFileName: string.Empty);

        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture, withheld);

        // `&F &A&Z&G` with no file name: the space the footer states between the two fields
        // survives, and nothing stands where the name would have been. Not trimmed and not elided —
        // §11.2 makes the FIELD empty, not the literal text around it.
        Text(run.Result.Ir.Pages[0])[17].Unicode.ShouldBe(" K01+000 Qq  Codes");

        // An empty name is a value and not a missing one, so nothing is reported for it: the two
        // gaps this footer does report — `&Z` and `&G` — are unchanged, and no third joins them.
        run.LayoutWarnings.Select(static warning => warning.Code).ShouldBe(
        [
            LayoutWarnings.HeaderFooterPictureNotRendered,
            LayoutWarnings.UnparseableHeaderFooterSequence,
            LayoutWarnings.PathFieldEmpty,
        ]);

        RepoPaths.Text("docs/FS/FS-03-layout-print.md").ShouldContain("empty if withheld");
    }

    private static string Center(IrPage page) => Text(page)[4].Unicode;

    /// <summary>The page's layer-8 text ops, in paint order — the band outside §12's body clip.</summary>
    private static IrTextOp[] Text(IrPage page) => [.. page.OutsideTheBodyClip().OfType<IrTextOp>()];
}
