using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The first <see cref="ILayoutEngine"/>: FS-03 §12's layer 1 and clip frame on every page, FS-10's
/// default sheet selection, FS-08 §3's <c>meta</c>, FS-03 §1's determinism, and FS-06 §1/§6's "one
/// instance per conversion" as the two shaping layers reach it — over models built by hand.
/// </summary>
public sealed class LayoutEngineTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    private const string Fs10 = "docs/FS/FS-10-cli.md";

    private const string Fs15 = "docs/FS/FS-15-licensing.md";

    /// <summary>
    /// FS-15 §9 step 6's fill colour — <c>rgba(200, 0, 0, 0.30)</c>, alpha byte 77, so
    /// <c>#c800004d</c> in FS-08 §4's spelling.
    /// </summary>
    /// <remarks>
    /// Transcribed rather than read off <c>EvaluationWatermark.FillRgba</c>, which is
    /// <c>internal</c> to <c>Rendlio.Text</c> and granted to that module's own suite alone. It is
    /// not thereby unanchored twice over: <c>EvaluationWatermarkTests</c> pins that constant against
    /// §9 from the other side, and the assertion using this one reads §9's own sentence beside it.
    /// </remarks>
    internal const uint EvaluationWatermarkFillRgba = 0xC800004Du;

    /// <summary>
    /// FS-10's OPEN-18 row — the two things <c>--sheets</c> did that no section stated. <b>(a)</b> is
    /// now ruled (RE-1152): a sheet named while hidden <em>is</em> printed, and the row records the
    /// closure. <b>(b)</b> is still open and still ships as "the order the names are written in is
    /// not an order".
    /// </summary>
    /// <remarks>
    /// Sliced here rather than once per class that reads it, because the two halves are pinned from
    /// two classes: (a)'s behaviour is a hand-built visibility case and lives below, beside the
    /// default-selection test it qualifies, while (b)'s is a claim about a whole run and lives in
    /// <see cref="Fs10OptionsFixtureTests"/>, over a fixture with four sheets to order. One reader
    /// keeps both citing one row, which is what <c>Fs10OpenRowTests</c> exists to protect: an
    /// <c>OPEN-n</c> is a number two branches assign independently, so a citation left behind by a
    /// renumber resolves silently to a live row about something else.
    /// </remarks>
    internal static string Fs10OpenRow18 =>
        Section(RepoPaths.Text(Fs10), "| OPEN-18 |", "| OPEN-19 |");

    /// <summary>
    /// One Han character. No bundled font covers it, so shaping it is FS-06 §10's uncovered-CJK
    /// case and raises W5006 — the one FS-06 cadence that is held on state a shaper instance owns.
    /// </summary>
    private const string UncoveredHan = "中";

    /// <summary>
    /// The engine's inputs over one run's FS-06 stage — a method rather than a static, because the
    /// stage's resolver and shaper write into the builder they were built over, its substitution
    /// rows belong in the report the run is asserted on, and its <c>IrFontId</c>s are dense per
    /// conversion (FS-08 §3): one stage shared across runs would number the second run's faces from
    /// where the first stopped.
    /// </summary>
    private static LayoutInputs Inputs(TextStage text) => new(
        Styles([Xf()]),
        MdwCalibrationTests.Font(requested: "Calibri", used: "Carlito"),
        11.0,
        text.Fonts,
        text.Shaper,
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate,
        "0.0.0",
        new string('0', 64));

    [Fact]
    public void Every_page_is_the_white_background_the_body_clip_frame_and_the_content_inside_it()
    {
        // §12: layer 1 is "explicit white fillRect covering the page (never assumed)", and layers 2–7
        // are "wrapped in save/clipRect(printable body rect)/…/restore". Layer 6 — §8's cell text —
        // is the one of those seven that is filled, so the one-cell sheet is those four frame ops
        // with a single text op between the clip and the restore.
        LayoutResult result = Layout(Model(Of([PlainRow(1, TestSheets.Text("A1", "x"))])));

        IrPage page = result.Ir.Pages.ShouldHaveSingleItem();
        page.WidthPt.ShouldBe(612.0);
        page.HeightPt.ShouldBe(792.0);
        page.Ops.Count.ShouldBe(5);
        page.Ops[0].ShouldBe(new IrFillRectOp(new IrRect(0.0, 0.0, 612.0, 792.0), Rgba.White.Value));
        page.Ops[1].ShouldBeOfType<IrSaveOp>();
        IrRect clip = page.Ops[2].ShouldBeOfType<IrClipRectOp>().Rect;
        clip.X.ShouldBe(50.4);
        clip.Y.ShouldBe(54.0);
        clip.W.ShouldBe(612.0 - 100.8, tolerance: LayoutConstants.Eps);
        clip.H.ShouldBe(792.0 - 108.0, tolerance: LayoutConstants.Eps);
        page.Ops[3].ShouldBeOfType<IrTextOp>();
        page.Ops[4].ShouldBeOfType<IrRestoreOp>();

        Rgba.White.Value.ShouldBe(0xFFFFFFFFu);
        Section(RepoPaths.Text(Fs03), "## 12. ", "## 13. ").ShouldContain("explicit white `fillRect` covering the page (never assumed)");
    }

    [Fact]
    public void The_body_layers_emit_in_section_12s_order_and_the_header_and_footer_outside_the_clip()
    {
        // The frame test above drives the engine, and on a one-cell sheet only layer 6 is ever
        // non-empty — so it cannot see the order of the rest. This asks PageAssembly directly,
        // which is where §12's order is decided, with EVERY body list non-empty and each op
        // distinguishable by reference — including layers 4 and 7. Layer 4 no workbook can fill at
        // all, FS-04's geometry having no child; layer 7 one can fill since RE-1162 phase 4a, but
        // only by anchoring a drawing part, which a hand-built page has none of — so no golden
        // pins the two of them side by side. Layer 8 is here for the half a count
        // cannot see: §12 puts the header and footer OUTSIDE the body clip, so what is asserted is
        // that layer 6 precedes the `restore` and layer 8 follows it — swap those two and every op
        // count still agrees while the header paints inside the clip that exists to keep it out.
        //
        // `LAY/assembly-order`'s golden pins the same order over a real workbook for the six layers
        // a workbook can declare. This states it for all nine, over a page nothing has to declare.
        ResolvedPageSetup setup = PageSetupRun.Resolve(PageSetupRun.Print()).Setup;
        PagePlacement placement = PageGeometry.Place(
            new PageSlice(0, 0, 0, 1, 1, 1, 1, TitleRows: false, TitleCols: false),
            setup,
            10.0,
            10.0);

        var gridline = new IrLineOp(1.0, 1.0, 2.0, 1.0, 0x808080FFu, 0.75);
        var cellFill = new IrFillRectOp(new IrRect(1.0, 1.0, 8.0, 8.0), 0xFFF2CCFFu);
        var dataBar = new IrFillRectOp(new IrRect(2.0, 2.0, 4.0, 4.0), 0x638EC6FFu);
        var border = new IrLineOp(3.0, 3.0, 4.0, 3.0, 0x000000FFu, 1.0);
        var glyph = new IrTextOp(
            0,
            11.0,
            0x000000FFu,
            5.0,
            15.0,
            IrTextDirection.Ltr,
            "x",
            [new IrGlyph(1, 5.0, 0.0, 0.0)]);
        var drawing = new IrFillRectOp(new IrRect(6.0, 6.0, 2.0, 2.0), 0x00FF00FFu);
        var headerRun = new IrTextOp(
            0,
            11.0,
            0x000000FFu,
            7.0,
            27.0,
            IrTextDirection.Ltr,
            "h",
            [new IrGlyph(2, 7.0, 0.0, 0.0)]);

        IrPage page = PageAssembly.Page(
            setup,
            placement,
            [gridline],
            [cellFill],
            [dataBar],
            [border],
            [glyph],
            [drawing],
            [headerRun],
            watermark: false);

        // Layer 1, the clip frame, the six body layers in §12's order, the restore, then layer 8.
        page.Ops.Count.ShouldBe(11);
        page.Ops[0].ShouldBeOfType<IrFillRectOp>();
        page.Ops[1].ShouldBeOfType<IrSaveOp>();
        page.Ops[2].ShouldBeOfType<IrClipRectOp>();
        page.Ops[3].ShouldBeSameAs(gridline);
        page.Ops[4].ShouldBeSameAs(cellFill);
        page.Ops[5].ShouldBeSameAs(dataBar);
        page.Ops[6].ShouldBeSameAs(border);
        page.Ops[7].ShouldBeSameAs(glyph);
        page.Ops[8].ShouldBeSameAs(drawing);
        page.Ops[9].ShouldBeOfType<IrRestoreOp>();
        page.Ops[10].ShouldBeSameAs(headerRun);

        // The two sides of the clip, stated as the relation rather than as indices: an assembly
        // that appended layer 7 after the restore, or layer 8 before it, would still emit eleven
        // ops. Both ends of the body are named, so a layer that escaped the clip at either end
        // fails here rather than only at the index it moved to.
        List<IrOp> ops = [.. page.Ops];
        int restore = ops.FindIndex(static op => op is IrRestoreOp);
        ops.IndexOf(gridline).ShouldBeLessThan(restore);
        ops.IndexOf(drawing).ShouldBeLessThan(restore);
        ops.IndexOf(headerRun).ShouldBeGreaterThan(restore);

        // Layer 9 is the same assembly's, asked for by the flag rather than by a list, and it goes
        // after layer 8 — so the same lists with the flag on are one op longer and the extra op is
        // last. Asserted against the same page so the difference is the flag and nothing else.
        IrPage watermarked = PageAssembly.Page(
            setup,
            placement,
            [gridline],
            [cellFill],
            [dataBar],
            [border],
            [glyph],
            [drawing],
            [headerRun],
            watermark: true);

        watermarked.Ops.Count.ShouldBe(page.Ops.Count + 1);
        watermarked.Ops.Take(page.Ops.Count).ShouldBe(page.Ops);
        watermarked.Ops[^1].ShouldBeOfType<IrFillPathOp>().Rgba.ShouldBe(EvaluationWatermarkFillRgba);
        RepoPaths.Text(Fs15).ShouldContain("rgba(200, 0, 0, 0.30)");
        RepoPaths.Text(Fs15).ShouldContain("Append to the END of every page's op array");

        // The order asserted above is the FS's, read from its own numbered list rather than
        // transcribed here: a §12 renumbering this code did not follow fails here too. All nine
        // rows are read, so a section that reordered two of them cannot leave this green.
        string layers = Section(RepoPaths.Text(Fs03), "## 12. ", "## 13. ");
        int[] rows =
        [
            layers.IndexOf("1. Page background", StringComparison.Ordinal),
            layers.IndexOf("2. Printed gridlines", StringComparison.Ordinal),
            layers.IndexOf("3. Cell fills", StringComparison.Ordinal),
            layers.IndexOf("4. CF fills / data bars / color scales", StringComparison.Ordinal),
            layers.IndexOf("5. Borders", StringComparison.Ordinal),
            layers.IndexOf("6. Cell content", StringComparison.Ordinal),
            // "Drawings (§14)" since RE-1163 and RE-1228 between them: §12 item 7's "images then
            // charts" became document order, and FS-08 §5 item 7 mirrors it. What this list asserts is
            // the ORDER of the nine layers, which did not change — only the wording of one row, which
            // is why the literal moved and nothing below it did.
            layers.IndexOf("7. Drawings (§14)", StringComparison.Ordinal),
            layers.IndexOf("8. Header & footer text runs", StringComparison.Ordinal),
            layers.IndexOf("9. Watermark (FS-15), if unlicensed", StringComparison.Ordinal),
        ];

        rows[0].ShouldBeGreaterThanOrEqualTo(0, "FS-03 §12 no longer opens with the page background");
        for (int layer = 1; layer < rows.Length; layer++)
        {
            rows[layer].ShouldBeGreaterThan(
                rows[layer - 1],
                $"FS-03 §12's layer {layer + 1} no longer follows layer {layer}");
        }

        layers.ShouldContain("emit outside that clip");
        layers.ShouldContain("The body layers 2–7 are wrapped in `save`/`clipRect(printable body rect)`");
    }

    [Fact]
    public void The_document_is_a_valid_IR_1_0_with_the_meta_the_inputs_and_options_state()
    {
        LayoutResult result = Layout(Model(Of([PlainRow(1, TestSheets.Text("A1", "x"))])));

        IrValidator.Validate(result.Ir).Errors.ShouldBeEmpty();
        result.Ir.IrVersion.ShouldBe(IrJson.IrVersion);
        result.Ir.Meta.ShouldBe(new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null));

        // FS-08 §3's fonts[] is "a font actually used by at least one text op", dense and in order
        // of first use — so the one-cell sheet declares the one face its cell resolved to, and
        // IrValidator above is what proves the ops' fontIds address it (FS-08 §7).
        result.Ir.Fonts.ShouldBe([new IrFont(0, "Carlito", 400, Italic: false, result.Ir.Fonts[0].SourceSha256)]);
        result.Ir.Images.ShouldBeEmpty();

        LayoutResult loose = Layout(Model(Of([PlainRow(1, TestSheets.Text("A1", "x"))])), deterministic: false);
        loose.Ir.Meta.Deterministic.ShouldBeFalse();
    }

    [Fact]
    public void Visible_sheets_are_laid_out_in_workbook_order_and_hidden_ones_are_not_considered_at_all()
    {
        // FS-03 §4.3 / FS-10: "default: all visible worksheets in workbook order". A hidden sheet is
        // outside the selection — no pages and no page map — while a visible chartsheet is inside it
        // and contributes zero pages with printed=false.
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First", index: 0),
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Hidden", index: 1) with { Visibility = SheetVisibility.Hidden },
            Of(kind: SheetKind.Chartsheet, name: "Chart", index: 2),
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "VeryHidden", index: 3) with { Visibility = SheetVisibility.VeryHidden },
            Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(60, TestSheets.Text("A60", "x"))], name: "Last", index: 4));

        LayoutResult result = Layout(model);

        result.PageMaps.ShouldBe(
        [
            new SheetPageMap(0, "First", Printed: true, PageCount: 1),
            new SheetPageMap(2, "Chart", Printed: false, PageCount: 0),
            new SheetPageMap(4, "Last", Printed: true, PageCount: 2),
        ]);
        result.Ir.Pages.Count.ShouldBe(3);
    }

    [Fact]
    public void A_hidden_sheet_named_in_the_selection_is_printed()
    {
        // FS-10 §2's ruling on OPEN-18(a), which reversed this module's earlier fallback (RE-1152).
        // §4.3's word "visible" qualifies the DEFAULT selection; a name given to --sheets selects
        // its sheet whatever the workbook's @state says, because naming a sheet is how a user asks
        // for that one sheet. The flag still changes one thing and not two — it replaces the
        // selection, it does not un-hide the workbook — which is what the row below is for.
        //
        // No warning goes with it: §2 now states the rule, so nothing is approximated, and FS-03's
        // W3xxx table has no row for a selection outcome anyway (FS-00 §15 rule 2). So the run is
        // silent as well as complete, and the fact is published through FS-09 §2's
        // sheets[].hidden instead.
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Shown", index: 0),
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Hidden", index: 1) with { Visibility = SheetVisibility.Hidden },
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "VeryHidden", index: 2) with { Visibility = SheetVisibility.VeryHidden });

        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        LayoutResult result = new LayoutEngine(Inputs(text)).Layout(model, Selecting("Hidden", "VeryHidden", "Shown"), builder);

        result.PageMaps.ShouldBe(
        [
            new SheetPageMap(0, "Shown", Printed: true, PageCount: 1),
            new SheetPageMap(1, "Hidden", Printed: true, PageCount: 1),
            new SheetPageMap(2, "VeryHidden", Printed: true, PageCount: 1),
        ]);

        result.Ir.Pages.Count.ShouldBe(3);
        LayoutReport.Seal(builder).Warnings.Select(static warning => warning.Code)
            .ShouldBe([TextWarnings.MetricCompatibleSubstitution]);

        // The workbook order survives the selection's order, which is the row's other half and is
        // still open: the list selects and never orders (OPEN-18(b)). "Hidden" was named first and
        // is second in the result, because the walk is over the workbook.
        Fs10OpenRow18.ShouldContain("Whether the order the names are written in is an order");
    }

    [Fact]
    public void A_hidden_sheet_the_selection_does_not_name_is_still_not_printed()
    {
        // The control for the row above, and the half of the ruling that did NOT move: the flag
        // selects, it does not un-hide. Without this, "a named hidden sheet prints" would also be
        // satisfied by an implementation that stopped reading @state altogether.
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Shown", index: 0),
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Hidden", index: 1) with { Visibility = SheetVisibility.Hidden });

        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        LayoutResult result = new LayoutEngine(Inputs(text)).Layout(model, Selecting("Shown"), builder);

        result.PageMaps.ShouldBe([new SheetPageMap(0, "Shown", Printed: true, PageCount: 1)]);
        result.Ir.Pages.ShouldHaveSingleItem();
    }

    [Fact]
    public void The_default_selection_still_skips_a_hidden_sheet()
    {
        // And the other control: §4.3's default is unchanged by the ruling, which is the whole of
        // what keeps "visible" in that clause true.
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Shown", index: 0),
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Hidden", index: 1) with { Visibility = SheetVisibility.Hidden },
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "VeryHidden", index: 2) with { Visibility = SheetVisibility.VeryHidden });

        Layout(model).PageMaps.ShouldBe([new SheetPageMap(0, "Shown", Printed: true, PageCount: 1)]);
    }

    [Fact]
    public void Active_sheet_selects_by_index_and_ignores_visibility_the_same_way()
    {
        // FS-10 §2's --active-sheet, as LAYOUT sees it: an index rather than a name, and explicit in
        // exactly the sense --sheets is. One reading for both flags, so a user cannot discover that
        // naming a sheet and pointing at it behave differently.
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Shown", index: 0),
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Hidden", index: 1) with { Visibility = SheetVisibility.Hidden });

        LayoutResult result = Layout(model, ActiveSheet(1));

        result.PageMaps.ShouldBe([new SheetPageMap(1, "Hidden", Printed: true, PageCount: 1)]);
        result.Ir.Pages.ShouldHaveSingleItem();
    }

    [Fact]
    public void A_selection_that_names_a_visible_chartsheet_keeps_section_4_3s_zero_pages()
    {
        // §4.3's chartsheet clause is about the selection, so it has to survive being asked for by
        // name: the sheet is considered — it has a page map, printed=false — and contributes no
        // page, exactly as it does under the default selection above.
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First", index: 0),
            Of(kind: SheetKind.Chartsheet, name: "Chart", index: 1));

        LayoutResult result = Layout(model, Selecting("Chart"));

        result.PageMaps.ShouldBe([new SheetPageMap(1, "Chart", Printed: false, PageCount: 0)]);
        result.Ir.Pages.ShouldBeEmpty();
    }

    [Fact]
    public void The_selection_is_matched_exactly_and_case_sensitively()
    {
        // FS-10 §2's row, and FS-10 OPEN-1 keeps globbing out of it until M3. A name that differs
        // only in case names no sheet, and this stage does not refuse it — the CLI already did, at
        // the point where it could name the workbook (FS-10 §2, exit 3).
        WorkbookModel model = Model(Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Summary"));

        Layout(model, Selecting("summary")).PageMaps.ShouldBeEmpty();
        Layout(model, Selecting("Summary ")).PageMaps.ShouldBeEmpty();
        Layout(model, Selecting("Summary")).PageMaps.ShouldHaveSingleItem();

        // An empty selection is a selection of nothing, which is what it says. FS-10 §2's grammar
        // cannot produce one, so this is the same class of caller error as an unknown name and gets
        // the same answer: what was asked for, and no refusal FS-03 does not state.
        Layout(model, Selecting()).PageMaps.ShouldBeEmpty();
    }

    [Fact]
    public void The_selection_matches_by_codepoint_and_not_by_the_hosts_collation()
    {
        // The other half of FS-10 §2's "exact", and the half a case pair cannot see: case is only
        // one of the things a culture-aware comparer does differently, and dropping to
        // StringComparer.CurrentCulture — still case-SENSITIVE, so every assertion above keeps
        // passing — would make the match depend on the host's collation. FS-00 §3 R4 forbids that
        // for the same reason FS-03 §2.1's calibration fold and FS-04 §5.1's are already pinned
        // against it in this suite (SheetGridTests, CfTextFoldTests).
        const string SoftHyphenated = "Sum\u00ADmary";

        // Self-check first, so the probe cannot decay into a no-op: the assertions below say which
        // comparer the stage uses only while the two comparers disagree about these two strings.
        // A soft hyphen is a default-ignorable character, so ICU's collation reads it as nothing
        // and an ordinal comparison reads it as a codepoint — which is the disagreement.
        StringComparer.Ordinal.Equals(SoftHyphenated, "Summary").ShouldBeFalse();
        StringComparer.CurrentCulture.Equals(SoftHyphenated, "Summary").ShouldBeTrue();

        WorkbookModel model = Model(Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: SoftHyphenated));

        // So the sheet is selected by the name it has and by nothing that merely collates to it.
        Layout(model, Selecting("Summary")).PageMaps.ShouldBeEmpty();
        Layout(model, Selecting(SoftHyphenated)).PageMaps.ShouldHaveSingleItem();
    }

    [Fact]
    public void The_title_the_options_carry_is_the_meta_the_document_publishes()
    {
        // FS-08 §3's meta.title and FS-07 §9's rule 1. The stage carries the request; it resolves
        // nothing, so a null stays null and is that field's "use the filename stem".
        WorkbookModel model = Model(Of([PlainRow(1, TestSheets.Text("A1", "x"))]));

        Layout(model, Titled("Q3 results")).Ir.Meta.Title.ShouldBe("Q3 results");
        Layout(model).Ir.Meta.Title.ShouldBeNull();
    }

    [Fact]
    public void Page_maps_carry_the_sheets_own_index_not_its_position_among_those_considered()
    {
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Hidden", index: 0) with { Visibility = SheetVisibility.Hidden },
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Shown", index: 1));

        Layout(model).PageMaps.ShouldHaveSingleItem().ShouldBe(new SheetPageMap(1, "Shown", Printed: true, PageCount: 1));
    }

    [Fact]
    public void A_sheet_that_prints_nothing_is_considered_and_says_so()
    {
        LayoutResult result = Layout(Model(Of([PlainRow(3, Blank("C3", 0))], name: "Empty")));

        result.PageMaps.ShouldHaveSingleItem().ShouldBe(new SheetPageMap(0, "Empty", Printed: false, PageCount: 0));
        result.Ir.Pages.ShouldBeEmpty();
    }

    [Fact]
    public void Page_size_follows_each_sheets_own_setup()
    {
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "A4", index: 0) with
            {
                Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { PaperSize = 9, Orientation = "landscape" }),
            },
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Letter", index: 1));

        LayoutResult result = Layout(model);

        Math.Round(result.Ir.Pages[0].WidthPt, 2).ShouldBe(841.89);
        Math.Round(result.Ir.Pages[0].HeightPt, 2).ShouldBe(595.28);
        result.Ir.Pages[1].WidthPt.ShouldBe(612.0);
        result.Ir.Pages[1].HeightPt.ShouldBe(792.0);
    }

    [Fact]
    public void The_report_carries_the_layout_decisions_the_run_made()
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        WorkbookModel model = Model(Of([PlainRow(1, TestSheets.Text("A1", "x"))]));

        new LayoutEngine(Inputs(text)).Layout(model, LayoutEngineRun.Options, builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        report.Feature(Features.F_LAY_Pagination, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_LAY_PageOrder, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_LAY_Paper, FeatureStatus.Rendered).ShouldNotBeNull();

        // §8's cell pass records its own decisions at the cell, and it resolves the font to do so:
        // the model's one text cell is `general`-aligned text, which is §8.2's left row, and its
        // Calibri is FS-06 §3's Carlito. Nothing else warns.
        report.Feature(Features.F_LAY_Halign, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_LAY_Valign, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Warnings.Select(static warning => warning.Code)
            .ShouldBe([TextWarnings.MetricCompatibleSubstitution]);
    }

    [Fact]
    public void Both_shaping_layers_go_through_the_conversions_own_shaper_so_one_sheet_reports_W5006_once()
    {
        // FS-06 §1/§6 is "one instance per conversion", and LayoutInputs.Shaper is where the
        // conversion hands that instance in: §11's composer and §8's cell pass shape through THAT
        // one, neither of them building a second over the same resolver.
        //
        // Nothing in the IR can see the difference — a second shaper over the same FontResolver
        // resolves the same faces, emits the same glyphs at the same pens, and every golden on this
        // branch stays green. The report can, because one of the two FS-06 cadences is held on
        // state a shaper instance OWNS rather than on the report or the resolver: §10's W5006 is
        // "once per sheet", and the ledger holding that subject is an instance field of
        // TextShaper. Rendlio.Text's own `Two_shapers_over_one_report_each_keep_their_own_cadence`
        // measures the pair from the other side — two shapers writing into one report emit W5006
        // twice — and calls the shape "not one the engine produces today". This is the assertion
        // that keeps that true, on the side that would produce it.
        //
        // So the sheet asks for both shaping sites at once: an uncovered-Han cell (layer 6) and an
        // uncovered-Han header run (layer 8), on one sheet, hence one W5006 subject. Two warnings
        // is a second shaper; none would mean neither site shaped at all, which the two band reads
        // below rule out before the count is read.
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", UncoveredHan))]) with
        {
            Print = PageSetupRun.Print() with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with
                {
                    OddHeader = "&L" + UncoveredHan,
                    OddFooter = string.Empty,
                },
            },
        };

        LayoutResult result = new LayoutEngine(Inputs(text)).Layout(Model(sheet), LayoutEngineRun.Options, builder);

        // Both sites drew, read by §12's own boundary: the cell inside the body clip, the header
        // run outside it. Without this a shaper change that stopped one of them shaping would leave
        // one W5006 and read as a pass.
        IrPage page = result.Ir.Pages.ShouldHaveSingleItem();
        page.InsideTheBodyClip().OfType<IrTextOp>().ShouldHaveSingleItem().Unicode.ShouldBe(UncoveredHan);
        page.OutsideTheBodyClip().OfType<IrTextOp>().ShouldHaveSingleItem().Unicode.ShouldBe(UncoveredHan);

        LayoutReport.Seal(builder).Warnings
            .Where(static warning => string.Equals(warning.Code, TextWarnings.CjkTextDetected, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
    }

    [Fact]
    public void A_sheet_with_conditional_formatting_is_trimmed_over_the_evaluated_facets()
    {
        // §4.2(d) is wired through CfPaintedBounds: a containsBlanks rule with a fill dxf on E6 makes
        // E6 significant, so the sheet's one area is B2:E6 and not B2:C3 — the A/B LAY/used-range-cf
        // asserts, reached through the engine.
        StyleTable styles = LayoutFixtures.Styles(LayoutFixtures.UsedRangeCf);
        Sheet sheet = LayoutFixtures.Worksheet(LayoutFixtures.UsedRangeCf);
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);

        LayoutResult result = new LayoutEngine(Inputs(text) with { Styles = styles })
            .Layout(Model(sheet), LayoutEngineRun.Options, builder);

        result.PageMaps.ShouldHaveSingleItem().PageCount.ShouldBe(1);
        LayoutReport.Seal(builder).Feature(Features.F_LAY_UsedRange, FeatureStatus.Rendered)!.Locations
            .ShouldBe([ReportLocation.ForCell(LayoutFixtures.CfUsedSheetName, "B2:E6")]);
    }

    [Fact]
    public void Two_runs_over_the_same_model_serialize_to_the_same_bytes()
    {
        // FS-03 §1 / FS-00 §3 R4: the IR is byte-identical when serialized canonically.
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(120, TestSheets.Text("J120", "x"))], name: "Grid", index: 0) with
            {
                Columns = [new ColumnSpan(1, 10, PaginationFixtures.TwentyChars, false, true, null, 0)],
            },
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Small", index: 1));

        byte[] first = IrJson.WriteUtf8(Layout(model).Ir);
        byte[] second = IrJson.WriteUtf8(Layout(model).Ir);

        first.ShouldBe(second);
        first.Length.ShouldBeGreaterThan(200);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        using var text = TextStage.Create(LayoutReport.Builder());
        LayoutInputs inputs = Inputs(text);
        var engine = new LayoutEngine(inputs);
        WorkbookModel model = Model(Of());

        Should.Throw<ArgumentNullException>(() => new LayoutEngine(null!));
        Should.Throw<ArgumentNullException>(() => new LayoutEngine(inputs with { Styles = null! }));
        Should.Throw<ArgumentNullException>(() => new LayoutEngine(inputs with { NormalFace = null! }));
        Should.Throw<ArgumentNullException>(() => new LayoutEngine(inputs with { Fonts = null! }));
        Should.Throw<ArgumentNullException>(() => new LayoutEngine(inputs with { Shaper = null! }));
        Should.Throw<ArgumentNullException>(() => new LayoutEngine(inputs with { Limits = null! }));
        Should.Throw<ArgumentNullException>(() => new LayoutEngine(inputs with { EngineVersion = null! }));
        Should.Throw<ArgumentNullException>(() => new LayoutEngine(inputs with { SourceSha256 = null! }));
        Should.Throw<ArgumentNullException>(() => engine.Layout(null!, LayoutEngineRun.Options, LayoutReport.Builder()));
        Should.Throw<ArgumentNullException>(() => engine.Layout(model, null!, LayoutReport.Builder()));
        Should.Throw<ArgumentNullException>(() => engine.Layout(model, LayoutEngineRun.Options, null!));
    }

    private static LayoutResult Layout(WorkbookModel model, bool deterministic = true) => Layout(
        model,
        deterministic ? LayoutEngineRun.Options : new RenderOptions(false, LayoutEngineRun.Options.ReferenceDateTime, LayoutEngineRun.Options.Culture, "input.xlsx"));

    private static LayoutResult Layout(WorkbookModel model, RenderOptions options)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        return new LayoutEngine(Inputs(text)).Layout(model, options, builder);
    }

    /// <summary>The standing options with FS-10's <c>--sheets</c> naming exactly these sheets.</summary>
    /// <param name="sheets">The names, in whatever order the caller wants to state them.</param>
    /// <returns>The options.</returns>
    private static RenderOptions Selecting(params string[] sheets) => new(
        LayoutEngineRun.Options.Deterministic,
        LayoutEngineRun.Options.ReferenceDateTime,
        LayoutEngineRun.Options.Culture,
        LayoutEngineRun.Options.InputFileName,
        sheets);

    /// <summary>The standing options with FS-10's <c>--active-sheet</c> already resolved.</summary>
    /// <param name="index">The sheet <c>@activeTab</c> named.</param>
    /// <returns>The options.</returns>
    private static RenderOptions ActiveSheet(int index) => new(
        LayoutEngineRun.Options.Deterministic,
        LayoutEngineRun.Options.ReferenceDateTime,
        LayoutEngineRun.Options.Culture,
        LayoutEngineRun.Options.InputFileName,
        activeSheetIndex: index);

    /// <summary>The standing options with FS-10's <c>--title</c>.</summary>
    /// <param name="title">The requested document title.</param>
    /// <returns>The options.</returns>
    private static RenderOptions Titled(string title) => new(
        LayoutEngineRun.Options.Deterministic,
        LayoutEngineRun.Options.ReferenceDateTime,
        LayoutEngineRun.Options.Culture,
        LayoutEngineRun.Options.InputFileName,
        title: title);

    private static WorkbookModel Model(params Sheet[] sheets) => new(
        DateSystem.Date1900,
        sheets,
        DefinedNames: [],
        DocProps: null,
        WorkbookDetections.None);

    private static string Section(string document, string from, string to)
    {
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
