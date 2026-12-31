using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §13.1's probe surface over hand-built models: the page numbering across the sheets a run
/// skips, FS-10's <c>--sheets</c>, and FS-12 §5's caps.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why not over the committed fixtures.</b> <see cref="LayoutProbeTests"/> covers five of them and
/// says in as many words that none hides a sheet or narrows the selection — so nothing there can tell
/// a probe that numbers the pages it emitted from one that numbers the sheets it was handed, and
/// nothing there is ever refused. Those are the two claims §13.1 and <c>LayoutProbe.Pages</c>' own
/// documentation make that a fixture run cannot reach, and a hand-built model reaches both cheaply.
/// </para>
/// <para>
/// <b>The control conversion resolves its Normal face the way the probe does.</b> Every other class
/// in this suite hands <see cref="LayoutInputs"/> the Calibri→Carlito pair the fixtures declare;
/// <c>LayoutProbe.Pages</c> instead asks <see cref="NormalFont"/> of the style table it was given.
/// Composing the control the same way is what makes an inequality below a fact about the probe rather
/// than about two different faces measuring §2.1's MDW.
/// </para>
/// </remarks>
public sealed class LayoutProbeSelectionTests
{
    /// <summary>The style table both the probe and the control conversion measure through.</summary>
    private static readonly StyleTable Styling = Styles([Xf()]);

    /// <summary>A worksheet stating <c>defaultRowHeight="15"</c>, so every default row is exactly 15 pt.</summary>
    /// <remarks>
    /// Only the cap cases need it, and they need it for the reason <c>PageCapTests</c> does: which of
    /// FS-12 §5's two caps a full-sheet print area reaches first is a function of the row height, so
    /// the sheet states one rather than inheriting whatever the unspecified default resolves to.
    /// </remarks>
    private static readonly SheetFormat FifteenPointRows = new(
        DefaultRowHeightPt: 15.0,
        CustomHeight: false,
        BaseColumnWidth: null,
        DefaultColumnWidthChars: null,
        ZeroHeight: false);

    [Fact]
    public void The_probe_numbers_its_pages_by_the_document_across_the_sheets_a_run_skips()
    {
        // FS-03 §13.1 property 1 — "PageNumber is the IR's page index plus one" — on the branch the
        // fixtures cannot reach. Four sheets between the two that print are skipped, each for its own
        // reason: FS-10's default selection drops the hidden and the very-hidden ones outright, §4.3
        // gives the chartsheet a page map and no pages, and §4.2's used-range trim leaves the blank
        // one with nothing to print. Every one of them would shift the numbering of everything after
        // it, and LayoutProbe.Flatten's claim is that none of them consumes a number.
        WorkbookModel model = Model(
            [],
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First", index: 0),
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Hidden", index: 1) with { Visibility = SheetVisibility.Hidden },
            Of(kind: SheetKind.Chartsheet, name: "Chart", index: 2),
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "VeryHidden", index: 3) with { Visibility = SheetVisibility.VeryHidden },
            Of([PlainRow(3, Blank("C3", 0))], name: "Empty", index: 4),
            TwoPages("Last", 5));

        LayoutResult converted = Layout(model);

        // The control, and it is load-bearing: the assertion after it is only about a skipped sheet
        // while the run really did skip four, and only about a page index that disagrees with a sheet
        // position while the document really does emit three pages from six sheets.
        converted.PageMaps.ShouldBe(
        [
            new SheetPageMap(0, "First", Printed: true, PageCount: 1),
            new SheetPageMap(2, "Chart", Printed: false, PageCount: 0),
            new SheetPageMap(4, "Empty", Printed: false, PageCount: 0),
            new SheetPageMap(5, "Last", Printed: true, PageCount: 2),
        ]);
        converted.Ir.Pages.Count.ShouldBe(3);

        Probe(model).Select(static page => (page.PageNumber, page.SheetIndex, page.SheetName))
            .ShouldBe([(1, 0, "First"), (2, 5, "Last"), (3, 5, "Last")]);
    }

    [Fact]
    public void A_narrowed_selection_renumbers_the_probe_the_way_it_renumbers_the_document()
    {
        // The other half of the same property. FS-10's --sheets is applied inside the pass the probe
        // and the conversion share, so a probe that ignored it would answer about pages the document
        // does not carry — and it would do so silently, because the records it returned would each be
        // internally consistent. The numbering restarting at 1 is the visible part: page 1 of this run
        // is a sheet that was page 2 of the unnarrowed one.
        WorkbookModel model = Model(
            [],
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First", index: 0),
            TwoPages("Last", 1));

        RenderOptions narrowed = Selecting("Last");

        Layout(model, narrowed).PageMaps.ShouldBe([new SheetPageMap(1, "Last", Printed: true, PageCount: 2)]);

        Probe(model, narrowed).Select(static page => (page.PageNumber, page.SheetName))
            .ShouldBe([(1, "Last"), (2, "Last")]);

        // And the unnarrowed run is the control: without it the pair above could as easily be a probe
        // that had returned the first two pages of a three-page document.
        Probe(model).Select(static page => (page.PageNumber, page.SheetName))
            .ShouldBe([(1, "First"), (2, "Last"), (3, "Last")]);
    }

    [Fact]
    public void A_workbook_the_conversion_refuses_at_a_cap_is_one_the_probe_refuses_the_same_way()
    {
        // LayoutProbe.Pages documents this exception — "a probe is charged the same budgets by the
        // same code, so a workbook a conversion refuses is a workbook a probe refuses" — and it is
        // the only documented outcome of the published surface that nothing reached. FS-12 §2 T17's
        // name over a one-cell sheet: `_xlnm.Print_Area` at $A$1:$XFC$1048575, which FS-03 §4.1
        // prints untrimmed, so §6.3 passes W8113's published cap long before a page is built.
        WorkbookModel model = Model([FullSheetPrintArea(sheetIndex: 0)], OneCell("Sheet1", 0));

        ResourceLimitException refused = Should.Throw<ResourceLimitException>(() => Probe(model));

        refused.Kind.ShouldBe(LimitKind.Pages);
        refused.Fault.ExitCode.ShouldBe(4);

        // Parity, stated against the conversion seam rather than against a transcribed message: the
        // point of the sentence being tested is that the two paths are charged by the same code.
        ResourceLimitException conversion = Should.Throw<ResourceLimitException>(() => Layout(model));

        conversion.Kind.ShouldBe(refused.Kind);
        conversion.Message.ShouldBe(refused.Message);
    }

    [Fact]
    public void The_probe_is_charged_against_the_registry_it_was_handed_and_not_the_defaults()
    {
        // The half the refusal above cannot see. `limits` is one of the six parameters, and a probe
        // that ignored it and reached for ResourceLimits.Defaults internally would still refuse T17's
        // full-sheet area and still pass every other test here — so the guard is a workbook that is
        // fine under the defaults and refused under a registry that is not them.
        WorkbookModel model = Model([], TwoPages("Only", 0));

        Probe(model).Count.ShouldBe(2);

        ResourceLimitException refused = Should.Throw<ResourceLimitException>(
            () => Probe(model, limits: ResourceLimits.Defaults with { MaxPages = 1 }));

        refused.Kind.ShouldBe(LimitKind.Pages);
    }

    /// <summary>
    /// Two pages: rows 1 and 60 populated, so the used range is 60 default rows and Letter's 684 pt
    /// printable body (FS-03 §5.4, §6.3) holds the first 45 of them and no more.
    /// </summary>
    /// <param name="name">The sheet name.</param>
    /// <param name="index">The 0-based position in workbook order.</param>
    /// <returns>The sheet.</returns>
    private static Sheet TwoPages(string name, int index) => Of(
        [PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(60, TestSheets.Text("A60", "x"))],
        name: name,
        index: index);

    /// <summary>One populated cell, over rows the sheet states a height for.</summary>
    /// <param name="name">The sheet name.</param>
    /// <param name="index">The 0-based position in workbook order.</param>
    /// <returns>The sheet.</returns>
    private static Sheet OneCell(string name, int index) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: name, index: index) with { Format = FifteenPointRows };

    /// <summary>FS-12 §2 T17's name: <c>_xlnm.Print_Area</c> over the whole addressable sheet, already resolved as FS-01 §4.6 resolves it.</summary>
    /// <param name="sheetIndex">The <c>@localSheetId</c> the name is scoped to.</param>
    /// <returns>The defined name.</returns>
    private static DefinedName FullSheetPrintArea(int sheetIndex) => new(
        DefinedName.PrintArea,
        sheetIndex,
        "Sheet1!$A$1:$XFC$1048575",
        [
            new NameArea(
                "Sheet1",
                NameAreaKind.Rectangle,
                new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow - 1, CellRef.MaxColumn - 1))),
        ]);

    private static WorkbookModel Model(IReadOnlyList<DefinedName> names, params Sheet[] sheets) => new(
        DateSystem.Date1900,
        sheets,
        names,
        DocProps: null,
        WorkbookDetections.None);

    /// <summary>The standing options with FS-10's <c>--sheets</c> naming exactly these sheets.</summary>
    /// <param name="sheets">The names.</param>
    /// <returns>The options.</returns>
    private static RenderOptions Selecting(params string[] sheets) => new(
        LayoutEngineRun.Options.Deterministic,
        LayoutEngineRun.Options.ReferenceDateTime,
        LayoutEngineRun.Options.Culture,
        LayoutEngineRun.Options.InputFileName,
        sheets);

    /// <summary>The published probe route over a hand-built model.</summary>
    /// <param name="model">The workbook.</param>
    /// <param name="options">The options, or the standing ones.</param>
    /// <param name="limits">The FS-12 §5 registry, or the published caps.</param>
    /// <returns>The probe's pages.</returns>
    private static IReadOnlyList<ProbePage> Probe(
        WorkbookModel model,
        RenderOptions? options = null,
        ResourceLimits? limits = null) => LayoutProbe.Pages(
        model,
        options ?? LayoutEngineRun.Options,
        Styling,
        new FontResolverOptions(),
        limits ?? ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate);

    /// <summary>The conversion seam over the same model, composed as the probe composes itself.</summary>
    /// <param name="model">The workbook.</param>
    /// <param name="options">The options, or the standing ones.</param>
    /// <returns>The document and its page maps.</returns>
    private static LayoutResult Layout(WorkbookModel model, RenderOptions? options = null)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);

        var inputs = new LayoutInputs(
            Styling,
            text.Fonts.Resolve(NormalFont.KeyOf(Styling), ReportLocation.ForObject(null, "xl/styles.xml")),
            NormalFont.SizePtOf(Styling),
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));

        return new LayoutEngine(inputs).Layout(model, options ?? LayoutEngineRun.Options, builder);
    }
}
