using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The §8 rules a committed fixture does not reach: §8.1's hash trigger and its <c>*</c> fill
/// expansion, §5.5's <c>@errors</c> at the cell that draws, and §8.9's "values stored in non-anchor
/// members are ignored" — over models built by hand, through the real engine.
/// </summary>
/// <remarks>
/// Through <see cref="LayoutEngine"/> rather than <c>CellContentLayout</c> directly, because these
/// are page-level facts: what reaches the IR and what reaches the report. A model built here can
/// state a page setup and a column width the four committed workbooks do not, which is what lets a
/// number be put in a box it cannot fit.
/// </remarks>
public sealed class CellContentLayoutTests
{
    /// <summary>A column narrow enough that a five-digit number's formatted width exceeds it.</summary>
    private const double NarrowChars = 3.7109375;

    /// <summary>What <see cref="NarrowChars"/> resolves to at MDW 7: 26 px, 19.5 pt.</summary>
    private const double NarrowWidthPt = 19.5;

    [Fact]
    public void A_number_too_wide_for_its_box_is_replaced_by_hash_repeats_and_never_spills()
    {
        // §8.1: "numeric/date/time classified cell (FS-02), not wrapped, no shrink-that-fits, and
        // formatted width > wIn + EPS → ask FS-02 for the hash-fill string … render that instead.
        // Numbers never spill."
        (IrTextOp op, _) = OneOp(Number("A1", 123456789012345.0), Xf());

        op.Unicode.ShouldNotBeEmpty();
        op.Unicode.ShouldAllBe(static character => character == '#');

        // §8.1's count: `# repeated to max(1, Floor(wIn / adv('#')))`, so the repeats fit the box.
        double innerWidth = ContentGeometry.InnerWidth(NarrowWidthPt);
        op.Glyphs.Sum(static glyph => glyph.AdvPt).ShouldBeLessThanOrEqualTo(innerWidth + LayoutConstants.Eps);
    }

    [Fact]
    public void A_number_that_fits_is_rendered_and_not_hashed()
    {
        // The control arm: the same column, a number whose formatted width is inside the box. Without
        // it, a hash rule that fired on every numeric cell would pass the test above.
        (IrTextOp op, _) = OneOp(Number("A1", 7.0), Xf());

        op.Unicode.ShouldBe("7");
    }

    [Fact]
    public void Text_too_wide_for_its_box_is_not_hashed_and_is_clipped_instead()
    {
        // §8.1's trigger is FS-02's classification: text is not numeric, so it keeps its characters
        // and takes §8.10's wrapper. (Where it may spill to is §8.8's, and that sibling widens the
        // allowed rect; until it lands the rect is the cell's own inner box.)
        (IrTextOp op, IReadOnlyList<IrOp> ops) = OneOp(TestSheets.Text("A1", "a string far wider than the column"), Xf());

        op.Unicode.ShouldBe("a string far wider than the column");
        ops.OfType<IrClipRectOp>().Count().ShouldBe(2);
    }

    [Fact]
    public void A_wrapped_or_shrink_to_fit_cell_is_not_hashed()
    {
        // §8.1's preconditions, read off the alignment: "not wrapped, no shrink-that-fits". §8.5 and
        // §8.7 are siblings' work, and until they land such a cell renders its number and is clipped
        // — which is the honest answer, because hashing it would be this child deciding a rule that
        // depends on what those siblings do.
        CellContentLayout.HashRuleApplies(CellAlignment.Default).ShouldBeTrue();
        CellContentLayout.HashRuleApplies(CellAlignment.Default with { WrapText = true }).ShouldBeFalse();
        CellContentLayout.HashRuleApplies(CellAlignment.Default with { ShrinkToFit = true }).ShouldBeFalse();

        (IrTextOp wrapped, _) = OneOp(
            Number("A1", 123456789012345.0),
            Xf() with { Alignment = CellAlignment.Default with { WrapText = true } });

        wrapped.Unicode.ShouldNotContain("#");
    }

    [Fact]
    public void A_star_fill_expands_to_the_copies_the_box_admits()
    {
        // §8.1: "The number-format `*` fill marker (FS-02 hands layout an OutFill(char) segment,
        // FS-02 §17) expands here: copies = max(0, Floor((wIn − otherContentW + EPS) / adv(char)))."
        // A code of `*-0` puts a run of dashes before the digit, and the whole display fills the box.
        (IrTextOp op, _) = OneOp(
            Number("A1", 7.0),
            Xf(numberFormatId: 164),
            numberFormats: new Dictionary<int, string> { [164] = "*-0" });

        op.Unicode.ShouldEndWith("7");
        op.Unicode.TrimEnd('7').ShouldAllBe(static character => character == '-');
        op.Unicode.Length.ShouldBeGreaterThan(2);

        // The expansion stops inside the box: the fill is what makes the display as wide as the cell
        // admits and not wider, so nothing here needs §8.10's wrapper.
        op.Glyphs.Sum(static glyph => glyph.AdvPt)
            .ShouldBeLessThanOrEqualTo(ContentGeometry.InnerWidth(NarrowWidthPt) + LayoutConstants.Eps);
    }

    [Fact]
    public void A_zero_advance_character_anywhere_in_a_filled_display_drops_the_fill_and_does_not_throw()
    {
        // SegmentFillResolver.Resolve measures every character of every OutText and every OutSkip as
        // well as the fill's — its rule 2 sum — and refuses an advance that is not finite and
        // positive. A shaped advance is legitimately zero for a character that occupies no width, and
        // a format code may carry one as an ordinary literal, so a guard that covered only the fill
        // character left the conversion ending in ArgumentOutOfRangeException for a workbook that is
        // in contract. The disposition is §8.1's own for the fill character: drop the fill.
        //
        // U+00AD SOFT HYPHEN is the case, in each of the three places FS-02 §4 lets a character into
        // a display beside the fill: quoted, backslash-escaped, and as a `_` skip's subject. The
        // character is composed rather than written, so neither this file's encoding nor a C# escape
        // decides what is being tested.
        string shy = ((char)0x00AD).ToString();

        string[] drawn =
        [
            .. ((string[])[$"\"{shy}\"*-0", $"\\{shy}*-0", $"_{shy}*-0"]).Select(code => Drawn(code)),
        ];

        // The first two put the soft hyphen in the display and it survives — dropping the fill is not
        // dropping the display. The third is a skip, which advances a pen and draws nothing, so only
        // the digit reaches the page. In none of the three do the fill's dashes appear, and in none of
        // the three does the conversion throw, which is the whole of the finding.
        drawn.ShouldBe([shy + "7", shy + "7", "7"]);
    }

    [Fact]
    public void One_cell_is_shaped_once_however_many_widths_the_pass_needed()
    {
        // FS-06 §6.7's entries are per cell, and `ShapeCell` writes them on every call — so a cell
        // the pass shapes twice is a cell FS-09 §6 counts twice. The hash path is the one that has a
        // second display to measure (the `#` repeats that replaced the number), and it takes
        // TextShaper.Measure for it, which records nothing. A one-cell sheet is therefore one
        // occurrence whether or not the hash fired.
        foreach (Cell cell in (Cell[])[Number("A1", 123456789012345.0), Number("A1", 7.0), TestSheets.Text("A1", "x")])
        {
            CompatibilityReport report = Report(cell, Xf(), ErrorDisplay.Displayed);

            report.Features
                .Where(feature => string.Equals(feature.Id, Features.F_TXT_Shaping, StringComparison.Ordinal))
                .ToList()
                .ShouldHaveSingleItem()
                .Count.ShouldBe(1, cell.Value.GetType().Name);
        }
    }

    [Fact]
    public void A_zero_advance_character_is_measured_as_zero_which_is_what_makes_dropping_the_fill_exact()
    {
        // The premise the arm above rests on, measured rather than assumed: these characters really
        // do shape to a zero advance in the cell font, so they contribute 0 to FS-02 §17 rule 2's W
        // and the copy count is the same whether the fill is expanded or dropped. If a future face
        // gave them a width, this fails here rather than making the guard silently unreachable.
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);

        // SOFT HYPHEN, ZERO WIDTH SPACE, ZERO WIDTH JOINER, COMBINING ACUTE — a format character and
        // a mark, which is the class. Composed from their code points for the reason above.
        foreach (int codePoint in (int[])[0x00AD, 0x200B, 0x200D, 0x0301])
        {
            text.Shaper.Measure(
                [new StyledRun(((char)codePoint).ToString(), new FontKey("Calibri", Bold: false, Italic: false), 11.0, 0xFF)],
                ReportLocation.ForCell("Sheet1", "A1")).AdvancePt.ShouldBe(0.0, $"U+{codePoint:X4}");
        }

        // The control: an ordinary character does have a width, so the guard is a guard and not a
        // predicate that happens to be false for everything.
        text.Shaper.Measure(
            [new StyledRun("0", new FontKey("Calibri", Bold: false, Italic: false), 11.0, 0xFF)],
            ReportLocation.ForCell("Sheet1", "A1")).AdvancePt.ShouldBeGreaterThan(0.0);
    }

    /// <summary>Every character one cell draws under a stated format code, on the narrow column.</summary>
    /// <param name="code">The format code the cell's <c>xf</c> names.</param>
    /// <returns>The text ops' characters, concatenated in paint order.</returns>
    /// <remarks>
    /// Not <see cref="OneOp"/>: a display divides into one shaped segment per <c>OutText</c>, so a
    /// literal beside a fill is two ops once the fill is resolved or dropped — which is faithful, and
    /// what this reads over.
    /// </remarks>
    private static string Drawn(string code) => string.Concat(
        Ops(Number("A1", 7.0), Xf(numberFormatId: 164), numberFormats: new Dictionary<int, string> { [164] = code })
            .OfType<IrTextOp>()
            .Select(static op => op.Unicode));

    [Theory]
    [InlineData(ErrorDisplay.Displayed, "#DIV/0!")]
    [InlineData(ErrorDisplay.Dash, "--")]
    [InlineData(ErrorDisplay.NA, "#N/A")]
    public void An_error_cell_shows_what_page_setup_errors_says(ErrorDisplay errors, string expected)
    {
        // §5.5's application point is here, at the cell that draws — the resolved attribute reaches
        // the cell pass and replaces the display FS-02 rendered.
        (IrTextOp op, _) = OneOp(Error("A1"), Xf(), errors: errors);

        op.Unicode.ShouldBe(expected);
    }

    [Fact]
    public void The_blank_error_display_draws_nothing_at_all()
    {
        // Not an empty run: no text op, because a display with no characters puts nothing on the page
        // and an op with no glyphs would be an op the IR carries for nothing.
        IReadOnlyList<IrOp> ops = Ops(Error("A1"), Xf(), errors: ErrorDisplay.Blank);

        ops.OfType<IrTextOp>().ShouldBeEmpty();
    }

    [Fact]
    public void A_stated_non_default_errors_value_is_recorded_once_per_error_cell()
    {
        // The occurrence is the cell laid out under a stated non-default value — `blank` included,
        // whose whole effect is that nothing was drawn, which is exactly the kind of deviation a
        // compat report exists to carry.
        foreach (ErrorDisplay errors in (ErrorDisplay[])[ErrorDisplay.Blank, ErrorDisplay.Dash, ErrorDisplay.NA])
        {
            CompatibilityReport report = Report(Error("A1"), Xf(), errors);
            FeatureEntry entry = report.Features
                .Where(feature => string.Equals(feature.Id, Features.F_LAY_PrintErrors, StringComparison.Ordinal))
                .ToList()
                .ShouldHaveSingleItem();

            entry.Status.ShouldBe(FeatureStatus.Rendered);
            entry.Count.ShouldBe(1, errors.ToString());
        }

        // The default is not an occurrence — it is what every workbook that says nothing gets.
        Report(Error("A1"), Xf(), ErrorDisplay.Displayed).Features
            .Any(feature => string.Equals(feature.Id, Features.F_LAY_PrintErrors, StringComparison.Ordinal))
            .ShouldBeFalse();
    }

    [Fact]
    public void A_value_stored_in_a_non_anchor_merge_member_is_not_drawn()
    {
        // §8.9: "values stored in non-anchor members are ignored". The union rect and the anchor's
        // layout over it are the merge sibling's; this sentence is faithful now and costs a lookup.
        Sheet sheet = Of(
            [PlainRow(1, TestSheets.Text("A1", "anchor"), TestSheets.Text("B1", "ignored"))],
            merges: [Range("A1", "B1")],
            columns: [Narrow(1, 2)]);

        IReadOnlyList<IrTextOp> drawn = [.. Ops(sheet, Styles([Xf()])).OfType<IrTextOp>()];

        drawn.ShouldHaveSingleItem().Unicode.ShouldBe("anchor");
    }

    [Fact]
    public void A_blank_cell_draws_nothing_and_a_cell_of_only_spaces_does_draw()
    {
        // FS-02 §13 renders a blank as nothing whatever the code, so no op and no font resolution.
        // Whitespace is characters and is drawn — it advances a pen, and it is what a spill or a wrap
        // sibling would have to account for.
        //
        // Each probe sits beside a cell that does have content, because a sheet whose only cell is
        // blank prints nothing at all (§4.2) and has no page for the probe to be absent from.
        Drawn(Blank("A1", style: 0)).ShouldBe(["anchor"]);
        Drawn(TestSheets.Text("A1", string.Empty)).ShouldBe(["anchor"]);
        Drawn(TestSheets.Text("A1", "   ")).ShouldBe(["   ", "anchor"]);
    }

    /// <summary>What a one-page sheet draws, with the probe cell in A1 and an anchor in A3.</summary>
    private static IReadOnlyList<string> Drawn(Cell probe)
    {
        Sheet sheet = Of([PlainRow(1, probe), PlainRow(3, TestSheets.Text("A3", "anchor"))], columns: [Narrow(1, 1)]);

        return [.. Ops(sheet, Table(Xf(), numberFormats: null)).OfType<IrTextOp>().Select(static op => op.Unicode)];
    }

    /// <summary>The one text op a one-cell sheet emits, and the page's ops around it.</summary>
    private static (IrTextOp Op, IReadOnlyList<IrOp> Ops) OneOp(
        Cell cell,
        CellFormat format,
        ErrorDisplay errors = ErrorDisplay.Displayed,
        IReadOnlyDictionary<int, string>? numberFormats = null)
    {
        IReadOnlyList<IrOp> ops = Ops(cell, format, errors, numberFormats);
        return (ops.OfType<IrTextOp>().ToList().ShouldHaveSingleItem(), ops);
    }

    private static IReadOnlyList<IrOp> Ops(
        Cell cell,
        CellFormat format,
        ErrorDisplay errors = ErrorDisplay.Displayed,
        IReadOnlyDictionary<int, string>? numberFormats = null) =>
        Ops(Sheet(cell, errors), Table(format, numberFormats));

    private static IReadOnlyList<IrOp> Ops(Sheet sheet, StyleTable styles)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutResult result = new LayoutEngine(Inputs(styles, text)).Layout(
            Workbook(sheet),
            LayoutEngineRun.Options,
            report);

        return result.Ir.Pages.ShouldHaveSingleItem().Ops;
    }

    private static CompatibilityReport Report(Cell cell, CellFormat format, ErrorDisplay errors)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        new LayoutEngine(Inputs(Table(format, numberFormats: null), text)).Layout(
            Workbook(Sheet(cell, errors)),
            LayoutEngineRun.Options,
            report);

        return LayoutReport.Seal(report);
    }

    /// <summary>A one-cell sheet on a narrow column, with a stated <c>pageSetup/@errors</c>.</summary>
    private static Sheet Sheet(Cell cell, ErrorDisplay errors) =>
        Of([PlainRow(1, cell)], columns: [Narrow(1, 1)]) with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Errors = Token(errors) }),
        };

    /// <summary>The <c>pageSetup/@errors</c> token FS-03 §5.5 names for a resolved value.</summary>
    private static string? Token(ErrorDisplay errors) => errors switch
    {
        ErrorDisplay.Displayed => null,
        ErrorDisplay.Blank => "blank",
        ErrorDisplay.Dash => "dash",
        ErrorDisplay.NA => "NA",
        _ => throw new ArgumentOutOfRangeException(nameof(errors), errors, "FS-03 §5.5 names four."),
    };

    private static StyleTable Table(CellFormat format, IReadOnlyDictionary<int, string>? numberFormats) => new(
        [format],
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: numberFormats ?? new Dictionary<int, string>(),
        fonts: [FontRecord.Default],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);

    private static WorkbookModel Workbook(Sheet sheet) => new(
        DateSystem.Date1900,
        [sheet],
        DefinedNames: [],
        DocProps: null,
        WorkbookDetections.None);

    /// <summary>A stated-width column span over <see cref="NarrowChars"/>.</summary>
    private static ColumnSpan Narrow(int min, int max) => new(
        min,
        max,
        NarrowChars,
        Hidden: false,
        CustomWidth: true,
        StyleXf: null,
        OutlineLevel: 0);

    private static LayoutInputs Inputs(StyleTable styles, TextStage text) => new(
        styles,
        LayoutEngineRun.NormalFace,
        LayoutEngineRun.NormalSizePt,
        text.Fonts,
        text.Shaper,
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate,
        LayoutEngineRun.EngineVersion,
        new string('0', 64));

    private static Cell Error(string a1) =>
        new(Ref(a1), new CellValue.Error(CellError.Div0), XfIndex: 0, Formula: null);
}
