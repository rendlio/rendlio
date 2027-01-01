using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-06 §6's opening paragraph where the page walk is the subject: the entries FS-06 records at a
/// cell, written by the fronts FS-03 §8's pass calls rather than by that pass itself.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="CellRecordPageWalkTests"/> asks the same question of the records §8 writes with its
/// own hand, and closed it for those and for those only. These rows are the other half — the ids
/// <c>TextShaper</c> and <c>TextDecorator</c> write from <em>inside</em> one call of that pass, at
/// the cell's location, once per call: <c>F-TXT-shaping</c> with its <b>W5004</b>,
/// <c>F-TXT-rtl</c> with its <b>W5005</b>, <c>F-TXT-cjk</c>, <c>F-TXT-vertalign</c>,
/// <c>F-TXT-vertical</c>, <c>F-TXT-underline</c> and <c>F-TXT-strike</c>. Once per call is once per
/// cell only if the caller calls once per cell, and the caller runs per cell <em>and per page</em>.
/// </para>
/// <para>
/// <b>One <see cref="ReportBuilder"/> for the layout and for the FS-06 stage, which is what makes
/// the defect visible here and invisible next door.</b> <see cref="CellRecordPageWalkTests.Lay"/>
/// and <see cref="RotationPageWalkTests"/> give the text stage a builder of its own so that the
/// W5002 every fixture's Calibri raises stays out of a §8 assertion — with that split no FS-06
/// entry lands in the report a layout row reads, and no existing layout test could see an inflated
/// <c>F-TXT-shaping</c> count at all. <c>WorkbookConversion</c> builds the shaper over the run's own
/// accumulator, so the arrangement under test here is the host's rather than the suite's, and the
/// one W5002 is asserted rather than excluded.
/// </para>
/// <para>
/// Every row states the drawing count beside the record count, because the two readings are what is
/// being told apart: the ink really is on both pages, and a row that only stated the record count
/// would pass equally on a workbook that paginated to one page. The models are
/// <see cref="CellRecordPageWalkTests"/>' — Letter portrait, every row at a fixed height so a manual
/// break and not §3.2's auto height decides where a page ends, and §6.1's title band as the cheapest
/// way to draw one sheet cell on two pages.
/// </para>
/// </remarks>
public sealed class CellFrontRecordPageWalkTests
{
    /// <summary>The height every row of these models states.</summary>
    private const double RowPt = 60.0;

    /// <summary>The <c>cellXfs</c> index of the one rotation-255 format these models declare.</summary>
    private const int VerticalXf = 1;

    /// <summary>The <c>cellXfs</c> index of a date's format.</summary>
    private const int DateXf = 2;

    /// <summary>The <c>cellXfs</c> index of a format whose truth values are check boxes.</summary>
    private const int CheckBoxXf = 3;

    /// <summary>Two Hebrew letters — strong right-to-left, which is all §6.3's M1 detection reads.</summary>
    private const string Hebrew = "\u05D0\u05D1";

    /// <summary>One Han ideograph — the marker a §9 stack can carry, its ops being one cluster each.</summary>
    private const string HanCluster = "\u4E00";

    /// <summary>Two Han ideographs, which no bundled face covers (§10, and §2's list is closed).</summary>
    private const string Han = "\u4E00\u4E8C";

    [Fact]
    public void The_shaper_records_a_repeated_title_cells_entries_once_however_many_pages_draw_it()
    {
        // A1 is in §6.1's band, so it is shaped once per page; A2..A5 are body cells shaped once
        // each. Five cells, six drawings — and A1 is the one carrying every trigger, so each id
        // below is a count of one.
        Run run = Lay(Titles(Loud("A1")));

        run.Pages.ShouldBe(2);

        // The precondition every claim below rests on: A1's ink really is on both pages. By the
        // characters only A1 holds, because an op is a run and A1 draws four of them.
        run.TextsAt(0, Han).ShouldNotBeEmpty();
        run.TextsAt(1, Han).ShouldNotBeEmpty();

        // §6.7 and §6.3 and §7 and §10, each once for the cell rather than once per drawing. The
        // number a per-call count produces is 2 for each, which is what these rows tell apart.
        run.Count(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldBe(1);
        run.Count(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldBe(1);
        run.Count(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldBe(1);
        run.Count(Features.F_TXT_Vertalign, FeatureStatus.Rendered).ShouldBe(1);

        // §8's two, which ride the second front and are gated through the same one answer.
        run.Count(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldBe(1);
        run.Count(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldBe(1);

        // The `rendered` arm of §6.7 is the census row: every cell that shapes cleanly earns one, so
        // the expected number is a cell count of the sheet and no shape can record nothing here.
        // Four body cells, not the five drawings they cost.
        run.Count(Features.F_TXT_Shaping, FeatureStatus.Rendered).ShouldBe(4);

        // FS-09 §6 carries the locations beside the count, and a second entry for one cell would put
        // its reference in twice — the half of the defect a reader sees rather than counts.
        run.Locations(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldBe(["Sheet1!A1"]);

        // The warnings the two entries are paired with. W5004 and W5005 are worded per cell in
        // §6.7 and §6.3; W5006 is worded per SHEET and was already right, so it is asserted beside
        // them as the control that says this gate did not simply silence the front.
        run.WarningsOf(TextWarnings.MissingGlyphs).Count.ShouldBe(1);
        run.WarningsOf(TextWarnings.RightToLeftDetected).Count.ShouldBe(1);
        run.WarningsOf(TextWarnings.CjkTextDetected).Count.ShouldBe(1);
    }

    [Fact]
    public void A_header_says_what_its_text_has_to_say_once_for_each_section_and_not_for_each_page()
    {
        // Two sections of the header and one of the footer hold Han that no bundled face covers, and both pages print
        // all three.
        Sheet sheet = Titles(TestSheets.Text("A1", "body"));
        PrintSettings print = sheet.Print!;
        Run run = Lay(sheet with
        {
            Print = print with
            {
                HeaderFooter = new HeaderFooter(
                    DifferentFirst: null,
                    DifferentOddEven: null,
                    ScaleWithDoc: null,
                    AlignWithMargins: null,
                    OddHeader: $"&L{Han}&C&U{Han}",
                    OddFooter: $"{Han} &P",
                    EvenHeader: null,
                    EvenFooter: null,
                    FirstHeader: null,
                    FirstFooter: null),
            },
        });

        run.Pages.ShouldBe(2);
        run.TextsAt(0, Han).Count.ShouldBe(3);
        run.TextsAt(1, Han).Count.ShouldBe(3);
        run.WarningsOf(TextWarnings.MissingGlyphs).Count.ShouldBe(3);
        run.Count(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldBe(3);
        run.Count(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldBe(1);
    }

    [Fact]
    public void What_a_repeated_cells_value_has_to_say_is_said_once()
    {
        // A date before the first one under a date's code: W2106 belongs to the value, and the cell stands on both pages.
        Run run = Lay(Titles(TestSheets.Number("A1", -1.0, DateXf)));

        run.Pages.ShouldBe(2);
        run.WarningsOf(NumberFormatWarnings.NegativeDateUnder1900).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(null, 0)]
    public void A_check_box_in_a_cell_is_named_once_where_a_truth_value_stands(bool? ticked, int reported)
    {
        // Excel prints the box for TRUE and for FALSE. A number in a cell of the same format prints as ever.
        Run run = Lay(Titles(new Cell(
            TestSheets.Ref("A1"),
            ticked is bool value ? new ModelValue.Boolean(value) : new ModelValue.Number(1.0),
            XfIndex: CheckBoxXf,
            Formula: null)));

        run.Pages.ShouldBe(2);
        run.Count(Features.F_PARSE_RichValues, FeatureStatus.Unsupported).ShouldBe(reported);
        if (reported > 0)
        {
            run.Locations(Features.F_PARSE_RichValues, FeatureStatus.Unsupported).ShouldBe(["Sheet1!A1"]);
        }
    }

    [Fact]
    public void A_stacked_title_cell_records_section_9s_entry_once_however_many_pages_draw_it()
    {
        // §9's own entry takes the other shaping entry point — ShapeVertical — and the other
        // decorating one, DecorateStack. One rotation-255 cell in the band, drawn twice.
        Run run = Lay(Titles(Stacked("A1")));

        run.Pages.ShouldBe(2);

        // §9 emits one TextRun per cluster, so the marker an op can carry is one character.
        run.TextsAt(0, HanCluster).ShouldNotBeEmpty();
        run.TextsAt(1, HanCluster).ShouldNotBeEmpty();

        run.Count(Features.F_TXT_Vertical, FeatureStatus.Rendered).ShouldBe(1);
        run.Count(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldBe(1);
        run.Count(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldBe(1);
        run.Count(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldBe(1);
        run.Count(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldBe(1);
    }

    [Fact]
    public void One_a1_reference_on_two_sheets_is_two_cells_to_the_fronts_as_it_is_to_the_pass()
    {
        // The other direction, and the one a gate keyed on a bare reference would get wrong: an A1
        // on the second sheet is a different cell and owes its own entries. Neither sheet
        // paginates, so a per-drawing count and a per-cell count agree — which is the point. This
        // row fails only on an over-eager gate.
        Run run = Lay(
            TestSheets.Of([Row(1, Loud("A1"))], columns: Columns()) with { Print = null },
            Second(TestSheets.Of([Row(1, Loud("A1"))], columns: Columns()) with { Print = null }));

        run.Pages.ShouldBe(2);

        run.Count(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldBe(2);
        run.Count(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldBe(2);
        run.Count(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldBe(2);
        run.Locations(Features.F_TXT_Shaping, FeatureStatus.Approximated)
            .ShouldBe(["Sheet1!A1", "Sheet2!A1"]);
    }

    [Fact]
    public void The_pass_hands_every_recording_front_the_drawings_own_answer()
    {
        // The census RE-1401's own last row is, one seam over. Those rows can assert the counts
        // above and cannot assert that a NEW call into a recording front carries the answer — a
        // front added beside these four would write per-drawing entries and pass every row above,
        // because no id it wrote would be in their lists.
        //
        // Pinned by shape rather than by a phrase: the two fronts are reached through exactly these
        // handles, and every call on them that can record is listed with the argument it passes. A
        // line appearing here is not a failure to fix by editing the list — it is the cadence
        // question being asked again, and it wants the answer written in FS-06 §6 before the list
        // grows.
        string[] code =
        [
            .. RepoPaths.Lines(Pass).Select(static line =>
            {
                int comment = line.IndexOf("//", StringComparison.Ordinal);
                return comment < 0 ? line : line[..comment];
            }),
        ];

        code.Where(static line =>
                line.Contains("_shaper.", StringComparison.Ordinal)
                || line.Contains("_decorator.", StringComparison.Ordinal))
            .Select(static line => line.Trim())
            .ShouldBe(
                [
                    "ShapedVerticalText stack = _shaper.ShapeVertical(",
                    "? _decorator.DecorateStack(",
                    "IReadOnlyList<IReadOnlyList<IrOp>> painted = _decorator.DecorateCell(decorated, location, occasion);",
                ],
                "This pass reaches FS-06's fronts somewhere new, or one of the reaches changed shape. "
                + "Three of them record per-cell entries at the cell's location and each must be "
                + "handed this drawing's answer (`CellRecord.Occasion`) — FS-06 §6's opening "
                + "paragraph, and FS-03 §8's, for why: the pass runs per cell AND per page, and an "
                + "entry taken per call is a count of pages. `Measure` records nothing per cell and "
                + "takes none. A fourth recording reach needs FS-06 §6 to say what its cadence is "
                + "before it is added here.");

        // The two multi-line calls above, whose argument the shape assertion cannot reach — it reads
        // one line at a time and each of those two opens on one. Read out of the file with its
        // whitespace collapsed rather than restated, so the pin is the source and not its layout:
        // an argument list this file rewraps is the same call and must not red here.
        string source = string.Join(
            ' ',
            RepoPaths.Text(Pass).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        source.ShouldContain(
            "new VerticalStackOrigin(0.0, 0.0), location, record.Occasion);",
            customMessage: "`ShapeVertical` writes §9's entry and §6.7's beside it; it is called "
                + "once per drawing and must carry this drawing's answer.");
        source.ShouldContain(
            "new CellContentSpan(content.LeftPt - axisXPt, content.WidthPt), location, record.Occasion)",
            customMessage: "`DecorateStack` writes §8's two entries for a rotation-255 cell and "
                + "must carry this drawing's answer.");
    }

    /// <summary>The pass whose reaches into FS-06's fronts the census row above reads.</summary>
    private const string Pass = "src/Rendlio.Layout/CellContentLayout.cs";

    /// <summary>
    /// A cell carrying one trigger for each per-cell entry FS-06 §6's paragraph lists: a struck and
    /// underlined run (§8), a superscript run (§7), strong right-to-left characters (§6.3) and Han
    /// no bundled face covers (§10, which drags §6.7's missing-glyph count with it).
    /// </summary>
    /// <param name="a1">Where it is.</param>
    /// <returns>The cell.</returns>
    private static Cell Loud(string a1) => new(
        TestSheets.Ref(a1),
        new ModelValue.Text(new RichText(
        [
            new RichRun("ab", Decorated()),
            new RichRun("2", Raised()),
            new RichRun(Hebrew, null),
            new RichRun(Han, null),
        ])),
        XfIndex: null,
        Formula: null);

    /// <summary>The same cell for a rotation-255 format, which §9 stacks and §8 rules one run of.</summary>
    /// <param name="a1">Where it is.</param>
    /// <returns>The cell.</returns>
    /// <remarks>
    /// One run rather than <see cref="Loud"/>'s four: FS-06 §9 is written over text at one size in
    /// one font, so the stack takes the cell font's decoration and the right-to-left detection is
    /// left to the horizontal row above. The Han is what earns §6.7's and §10's entries here.
    /// </remarks>
    private static Cell Stacked(string a1) => new(
        TestSheets.Ref(a1),
        new ModelValue.Text(RichText.Plain(Han)),
        XfIndex: VerticalXf,
        Formula: null);

    /// <summary>What a run asks for to earn both of §8's entries.</summary>
    private static RunProperties Decorated() => new(
        FontName: null,
        SizePt: null,
        Bold: null,
        Italic: null,
        UnderlineKind.Single,
        Strike: true,
        VertAlign: null,
        Color: null,
        Scheme: null);

    /// <summary>What a run asks for to earn §7's.</summary>
    private static RunProperties Raised() => new(
        FontName: null,
        SizePt: null,
        Bold: null,
        Italic: null,
        Underline: null,
        Strike: null,
        VertAlignKind.Superscript,
        Color: null,
        Scheme: null);

    /// <summary>The five-row sheet whose first row §6.1 repeats, with one cell of the caller's in it.</summary>
    /// <param name="first">The cell row 1 carries.</param>
    /// <returns>The sheet, with the manual break that cuts it into two pages.</returns>
    private static Sheet Titles(Cell first) => TestSheets.Of(
        [
            Row(1, first),
            Row(2, TestSheets.Text("A2", "body")),
            Row(3, TestSheets.Text("A3", "body")),
            Row(4, TestSheets.Text("A4", "body")),
            Row(5, TestSheets.Text("A5", "body")),
        ],
        columns: Columns()) with
    {
        Print = Breaks(rowsAfter: 3),
    };

    /// <summary>The second sheet of the two-sheet row, named so that one A1 is two cells.</summary>
    /// <param name="sheet">The sheet as <c>TestSheets</c> built it, under its default name.</param>
    /// <returns>The same sheet called <c>Sheet2</c>.</returns>
    private static Sheet Second(Sheet sheet) => sheet with { Name = "Sheet2" };

    /// <summary>Uniform columns of the width the pagination fixtures state.</summary>
    private static IReadOnlyList<ColumnSpan> Columns() =>
        [new ColumnSpan(1, 2, PaginationFixtures.TenChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)];

    /// <summary>A row stating a fixed height — what keeps §3.2's auto height out of the page count.</summary>
    private static Row Row(int index1, params Cell[] cells) => new(
        index1,
        RowPt,
        Hidden: false,
        CustomHeight: true,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    /// <summary>§6.1's row band over row 1, as a defined name states it.</summary>
    private static DefinedName TitleRows() => new(
        DefinedName.PrintTitles,
        LocalSheetId: 0,
        "Sheet1!$1:$1",
        [new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)))]);

    /// <summary>Print markup stating one manual row break and nothing else (§6.2).</summary>
    private static PrintSettings Breaks(int rowsAfter) => new(
        FitToPage: null,
        PageSetupRun.EmptyPageSetup,
        PrintOptions: null,
        PageMargins: null,
        HeaderFooter: null,
        [new PageBreak(Id: rowsAfter, Min: 0, Max: CellRef.MaxColumn - 1, Manual: true)],
        ColumnBreaks: []);

    /// <summary>An <c>xf</c> asking for §8.6's rotation 255, which FS-06 §9 stacks.</summary>
    private static CellFormat Vertical() => new(
        NumberFormatId: 0,
        FontId: 1,
        FillId: 0,
        BorderId: 0,
        CellAlignment.Default with { TextRotation = 255 },
        CellProtection.Default,
        StyleXfId: 0);

    /// <summary>The cell font every model here states, underlined and struck for the stacked row.</summary>
    /// <remarks>
    /// <see cref="Stacked"/>'s cell states no <c>rPr</c>, so §8's two entries there can only come
    /// from the cell font — which is the shape §9 is written for, one font for the whole stack.
    /// </remarks>
    private static FontRecord Ruled() => FontRecord.Default with
    {
        Underline = UnderlineKind.Single,
        Strike = true,
    };

    /// <summary>One laid-out hand-built workbook: the document and the one report both stages wrote.</summary>
    /// <param name="Ir">The document.</param>
    /// <param name="Report">The run's report, sealed — the layout stage's and FS-06's together.</param>
    private sealed record Run(DocumentIr Ir, CompatibilityReport Report)
    {
        /// <summary>How many pages the document holds.</summary>
        internal int Pages => Ir.Pages.Count;

        /// <summary>The <c>text</c> ops on one page.</summary>
        /// <param name="page">The 0-based page index.</param>
        /// <returns>The ops.</returns>
        internal IReadOnlyList<IrTextOp> Texts(int page) => [.. Ir.Pages[page].Ops.OfType<IrTextOp>()];

        /// <summary>The <c>text</c> ops one page drew that carry a marker only one cell holds.</summary>
        /// <param name="page">The 0-based page index.</param>
        /// <param name="marker">Characters no other cell of the model carries.</param>
        /// <returns>The ops.</returns>
        /// <remarks>
        /// By the drawn <c>unicode</c> rather than by a count, because what a row needs to know is
        /// that <em>this</em> cell is on both pages — a count alone is satisfied by the body cells
        /// the page also draws. <see cref="Han"/> is the marker in both models: no body cell holds
        /// it, and it survives §6.4's fallback walk into the last-resort face because FS-06 §6.6
        /// keeps each run's original characters on the op.
        /// </remarks>
        internal IReadOnlyList<IrTextOp> TextsAt(int page, string marker) =>
            [.. Texts(page).Where(op => op.Unicode.Contains(marker, StringComparison.Ordinal))];

        /// <summary>How many occurrences one feature id and status was recorded for.</summary>
        /// <param name="featureId">A generated <see cref="Features"/> constant.</param>
        /// <param name="status">The status.</param>
        /// <returns>The count, or <c>0</c> where the pair has no entry at all.</returns>
        internal int Count([FeatureId] string featureId, FeatureStatus status) =>
            Report.Features
                .SingleOrDefault(entry =>
                    string.Equals(entry.Id, featureId, StringComparison.Ordinal) && entry.Status == status)
                ?.Count ?? 0;

        /// <summary>The locations one entry carries, in the report's own order.</summary>
        /// <param name="featureId">A generated <see cref="Features"/> constant.</param>
        /// <param name="status">The status.</param>
        /// <returns>The locations, rendered as the report renders them.</returns>
        internal IReadOnlyList<string> Locations([FeatureId] string featureId, FeatureStatus status) =>
        [
            .. Report.Features
                .Single(entry =>
                    string.Equals(entry.Id, featureId, StringComparison.Ordinal) && entry.Status == status)
                .Locations
                .Select(static location => $"{location.Sheet}!{location.Ref}"),
        ];

        /// <summary>Every warning carrying a code.</summary>
        /// <param name="code">The W5xxx code.</param>
        /// <returns>The warnings.</returns>
        internal IReadOnlyList<ReportWarning> WarningsOf(string code) =>
            [.. Report.Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))];
    }

    /// <summary>
    /// Lays a workbook out through the real engine, over ONE accumulator for both stages.
    /// </summary>
    /// <param name="sheets">The sheets, in workbook order.</param>
    /// <returns>The run.</returns>
    /// <remarks>
    /// The shared builder is the whole point — see this class's remarks. It is
    /// <c>WorkbookConversion</c>'s arrangement and not this suite's usual one, so every FS-06 entry
    /// a cell earns lands where a §8 assertion can read it.
    /// </remarks>
    private static Run Lay(params Sheet[] sheets)
    {
        var model = new WorkbookModel(
            DateSystem.Date1900,
            sheets,
            [TitleRows()],
            DocProps: null,
            WorkbookDetections.None);

        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        LayoutResult result = new LayoutEngine(new LayoutInputs(
            TestSheets.Styles(
                [
                    TestSheets.Xf(),
                    Vertical(),
                    CellFormat.Default with { NumberFormatId = 14 },
                    CellFormat.Default with { IsCheckBox = true },
                ],
                fonts: [FontRecord.Default, Ruled()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64))).Layout(model, LayoutEngineRun.Options, builder);

        return new Run(result.Ir, LayoutReport.Seal(builder));
    }
}
