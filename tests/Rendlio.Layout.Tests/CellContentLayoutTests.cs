using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;
using ModelValue = Rendlio.Model.CellValue;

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

    /// <summary>§8.1's <c>wIn</c> for that column — 16.5 pt, read off the section's own arithmetic.</summary>
    private static readonly double NarrowInnerWidth = ContentGeometry.InnerWidth(NarrowWidthPt);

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
        // the pass shapes twice is a cell FS-09 §6 counts twice. The hash path is the one that
        // measures a display it does not draw (the number the `#` repeats replaced), and it takes
        // TextShaper.Measure for it, which records no per-cell entry. A one-cell sheet is therefore
        // one occurrence whether or not the hash fired. (What a measurement *does* still record is
        // FS-06 §1's per-family resolution — pinned two tests below, and RE-970's.)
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

    [Theory]
    [InlineData(0x05D0, "W5005", Features.F_TXT_Rtl)]
    [InlineData(0x65E5, "W5006", Features.F_TXT_Cjk)]
    public void A_hashed_cell_reports_the_repeats_it_draws_and_not_the_display_they_replaced(
        int codePoint,
        string warning,
        string feature)
    {
        // The count above is not the whole of §6.7's cadence: the entries have to be *about* the
        // page. FS-02 §17 rule 4 — "the compat report is unaffected (hashing is faithful Excel
        // behaviour, not a fidelity loss)" — and TextShaper.Measure's own contract, that a character
        // "either reaches Shape in the drawn text, where §6.7 reports it once, or it is never drawn
        // and there is nothing to report". So rule 2's W is measured, and only the display the cell
        // finally draws is shaped.
        //
        // A literal in the format code is what tells the two answers apart, and one row per report
        // ShapeCell writes: U+05D0 HEBREW LETTER ALEF earns §6.3's W5005 ("rendered left-to-right")
        // and F-TXT-rtl, U+65E5 earns §10's W5006 and F-TXT-cjk, and both earn W5004 ("rendered as
        // placeholder") because no bundled face covers either. Every one of those is a claim about a
        // page, and false of a page showing `###`. Composed from the code point so that neither this
        // file's encoding nor a C# escape decides what is being tested.
        var codes = new Dictionary<int, string> { [164] = $"\"{(char)codePoint}\"#,##0" };

        // The premise: this cell really does hash, so the entries below are read off a page with
        // nothing but `#` on it.
        (IrTextOp drawn, _) = OneOp(Number("A1", 123456789012345.0), Xf(numberFormatId: 164), numberFormats: codes);
        drawn.Unicode.ShouldNotBeEmpty();
        drawn.Unicode.ShouldAllBe(static character => character == '#');

        CompatibilityReport hashed = Report(Number("A1", 123456789012345.0), Xf(numberFormatId: 164), codes: codes);
        Codes(hashed).ShouldNotContain("W5004");
        Codes(hashed).ShouldNotContain(warning);
        Status(hashed, feature).ShouldBeNull();
        Status(hashed, Features.F_TXT_Shaping).ShouldBe(FeatureStatus.Rendered);

        // The control arm, same column and same code: a number that fits draws the literal, and then
        // every one of those entries is owed — and the cell's shaping is Approximated rather than
        // Rendered. Without it the four assertions above would hold for a format code that had
        // nothing to report in the first place.
        CompatibilityReport rendered = Report(Number("A1", 7.0), Xf(numberFormatId: 164), codes: codes);
        Codes(rendered).ShouldContain("W5004");
        Codes(rendered).ShouldContain(warning);
        Status(rendered, feature).ShouldBe(FeatureStatus.Unsupported);
        Status(rendered, Features.F_TXT_Shaping).ShouldBe(FeatureStatus.Approximated);
    }

    [Theory]
    [InlineData(0x05D0)]
    [InlineData(0x65E5)]
    public void The_measurement_that_decides_the_hash_still_reports_the_families_the_page_never_shows(int codePoint)
    {
        // The residue of the test above, pinned rather than left to be rediscovered. §6.7's per-cell
        // entries are about the page — that is what the test above establishes — but FS-06 §1's
        // resolution reporting is per *family*, and it fires from TextShaper.Measure exactly as it
        // does from a drawing call. So rule 2's W, measured over a display the cell then discards,
        // resolves a fallback face for a format-code literal the page never shows, and the report
        // says so.
        //
        // That is a deviation from what §17 rule 4 asks for ("the compat report is unaffected"), and
        // it is documented as one rather than claimed away: TextShaper.Measure's and FixedWidth's
        // remarks both name it, and RE-970 owns the fix. The fix is FontResolver's rather than this
        // section's — suppressing §1's report for a measurement without also suppressing the memo
        // would lose the row for a later cell that *does* draw the family — so what this section owes
        // is that the deviation stay visible, which is what this pins.
        var literal = new Dictionary<int, string> { [164] = $"\"{(char)codePoint}\"#,##0" };
        var plain = new Dictionary<int, string> { [164] = "#,##0" };

        // The premise, and the whole force of the finding: the literal never reaches the page, so the
        // two format codes draw the same three `#`.
        string drawn = Drawn(literal);
        drawn.ShouldNotBeEmpty();
        drawn.ShouldAllBe(static character => character == '#');
        drawn.ShouldBe(Drawn(plain));

        CompatibilityReport control = Report(Wide(), Xf(numberFormatId: 164), codes: plain);
        CompatibilityReport hashed = Report(Wide(), Xf(numberFormatId: 164), codes: literal);

        // The control's one row is the metric substitution for the cell font, which W5002 reports and
        // the page earns: those `#` are Carlito standing in for Calibri.
        control.Fonts.Substitutions.ShouldHaveSingleItem().Reason.ShouldBe(FontSubstitutionReason.MetricSubstitute);
        Codes(control).ShouldNotContain("W5003");
        control.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);

        // The same page, measured through a literal no bundled face covers, earns a second
        // Calibri→Carlito row whose only new content is a reason no drawn glyph asked for, a W5003
        // ("fell back to") for a page that fell back to nothing, and one occurrence more than the
        // sheet has cells.
        hashed.Fonts.Substitutions.Select(static substitution => substitution.Reason)
            .ShouldBe([FontSubstitutionReason.MetricSubstitute, FontSubstitutionReason.Fallback]);
        hashed.Fonts.Substitutions.ShouldAllBe(static substitution =>
            string.Equals(substitution.Requested, "Calibri", StringComparison.Ordinal)
            && string.Equals(substitution.Used, "Carlito", StringComparison.Ordinal));
        Codes(hashed).ShouldContain("W5003");
        hashed.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(2);

        static Cell Wide() => Number("A1", 123456789012345.0);

        static string Drawn(IReadOnlyDictionary<int, string> codes) =>
            OneOp(Wide(), Xf(numberFormatId: 164), numberFormats: codes).Op.Unicode;
    }

    [Theory]
    [InlineData(false, 4.0, "7---")]
    [InlineData(true, 4.0, "####")]
    [InlineData(true, 0.0, "7---")]
    public void The_fill_expands_over_whatever_the_hash_rule_left(bool hashes, double hashAdvance, string expected)
    {
        // §17's own order over a display that carries both a fill and a fixed segment: rules 1–4
        // first, then the Fill paragraph (which §17 does not number — there is no rule 5). The third
        // row is the one that needs stating: rule 4 divides by adv('#'), and the hash step refuses a
        // non-positive advance rather than hand the resolver a contract violation, so it answers
        // with the display it was given — which still carries its `*` fill. `Pieces.Of` refuses an
        // unresolved fill, so that answer is only safe because the fill expands over whatever rule 4
        // left rather than as its alternative.
        //
        // Stated as arithmetic and not as a workbook because no workbook reaches the third row: `#`
        // measures 5.478 pt on Carlito and 6.809 pt on Caladea, every family resolves to one of the
        // two, and both cover it — so only a --fonts-dir face could get there. That is the premise
        // the hash step's own remarks assert, and this is where it is checked.
        IReadOnlyList<OutSegment> display = [new OutText("7"), new OutFill('-')];

        IReadOnlyList<OutSegment> resolved = CellContentLayout.WidthRules(
            display,
            hashes,
            NarrowInnerWidth,
            character => character == '#' ? hashAdvance : 4.0);

        // Nothing unresolved survives on any row, whichever way the guard went.
        resolved.ShouldNotContain(static segment => segment is OutFill);

        // `7---`: W = 4 for the digit, so floor((16.505 − 4) / 4) = 3 copies. `####`: rule 4's
        // max(1, floor(16.5 / 4)) = 4 repeats, replacing the display and its fill with it.
        string.Concat(resolved.OfType<OutText>().Select(static text => text.Text)).ShouldBe(expected);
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

    private static CompatibilityReport Report(
        Cell cell,
        CellFormat format,
        ErrorDisplay errors = ErrorDisplay.Displayed,
        IReadOnlyDictionary<int, string>? codes = null)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        new LayoutEngine(Inputs(Table(format, codes), text)).Layout(
            Workbook(Sheet(cell, errors)),
            LayoutEngineRun.Options,
            report);

        return LayoutReport.Seal(report);
    }

    /// <summary>Every warning code one conversion recorded, in the report's own order.</summary>
    private static IReadOnlyList<string> Codes(CompatibilityReport report) =>
        [.. report.Warnings.Select(static warning => warning.Code)];

    /// <summary>One feature's status in a report, or <see langword="null"/> where it has no entry.</summary>
    private static FeatureStatus? Status(CompatibilityReport report, string id) => report.Features
        .SingleOrDefault(feature => string.Equals(feature.Id, id, StringComparison.Ordinal))
        ?.Status;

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
        new(Ref(a1), new ModelValue.Error(CellError.Div0), XfIndex: 0, Formula: null);
}
