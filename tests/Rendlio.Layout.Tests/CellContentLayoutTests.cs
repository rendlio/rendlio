using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The §8 rules a committed fixture does not reach: §8.1's hash trigger and its <c>*</c> fill
/// expansion, §5.5's <c>@errors</c> at the cell that draws, §8.9's "values stored in non-anchor
/// members are ignored", §8.4's three-alignment list over all eight of §8.2's rows, and the two
/// shapes of display no fixture's number format produces — FS-02 §12 rule 3's rich runs and §17's
/// skip — over models built by hand, through the real engine.
/// </summary>
/// <remarks>
/// Through <see cref="LayoutEngine"/> rather than <c>CellContentLayout</c> directly, because these
/// are page-level facts: what reaches the IR and what reaches the report. A model built here can
/// state a page setup and a column width the four committed workbooks do not, which is what lets a
/// number be put in a box it cannot fit.
/// </remarks>
public sealed class CellContentLayoutTests
{
    /// <summary>The one normative copy of the section these rows read (FS-00 §15).</summary>
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <summary>A column narrow enough that a five-digit number's formatted width exceeds it.</summary>
    private const double NarrowChars = 3.45;

    /// <summary>What <see cref="NarrowChars"/> resolves to at MDW 7: 26 px, 19.5 pt.</summary>
    private const double NarrowWidthPt = 19.56;

    /// <summary>§8.1's <c>wIn</c> for that column — 16.5 pt, read off the section's own arithmetic.</summary>
    private static readonly double NarrowInnerWidth = ContentGeometry.InnerWidth(NarrowWidthPt);

    /// <summary>What an accounting underline has of that column (FS-06 §8), without an indent.</summary>
    private const double NarrowRuleWidth = NarrowWidthPt - (2.0 * OnPaper.TextInsetPt) + 0.72;

    /// <summary>The indent every row of the §8.4 theory states — two units, which fit the box at every edge.</summary>
    private const int IndentUnits = 2;

    /// <summary>
    /// The indent the shrink-plus-indent theory states — <b>one</b> unit, where the §8.4 theory above
    /// states two.
    /// </summary>
    /// <remarks>
    /// Not an inconsistency: that theory runs in a normal column and this one in
    /// <see cref="NarrowWidthPt"/>'s 19.5 pt. Since OPEN-2 reported, one unit is 3 × the Normal
    /// font's space advance rather than 2 × the cell's, which is about 7.5 pt for a Calibri 11
    /// Normal — so two units leave under 2 pt of a 16.5 pt inner box, no size fits, and §8.1's hash
    /// replaces the digits before §8.7 is reached. The pair below needs a cell that is searched and
    /// drawn, not one that is hashed, so the knob moves with the measurement it depends on.
    /// </remarks>
    private const int ShrinkIndentUnits = 1;

    /// <summary>The §8.4 theory's cell text: one narrow character, so a <c>fill</c> row draws copies.</summary>
    private const string IndentProbe = "n";

    /// <summary>
    /// A text wider than four <see cref="NarrowChars"/> columns together, so a cell that spills over
    /// all of them is still cut by §8.10 at whatever stopped the walk.
    /// </summary>
    private const string SpillsPastFourColumns = "far too wide for even the neighbours this cell was allowed";

    /// <summary>
    /// A text wider than one <see cref="NarrowChars"/> column — so §8.8's seventh precondition holds
    /// and the cell spills — and narrower than four of them together, so what the walk admitted is
    /// enough and §8.10 clips nothing.
    /// </summary>
    private const string FitsInsideFourColumns = "spills a bit";

    /// <summary>The size the second rich run states — far enough from the cell font's to be unmistakable.</summary>
    private const double BigSizePt = 20.0;

    /// <summary>A <c>numFmtId</c> for a code that puts a literal beside the text placeholder.</summary>
    private const int LiteralTextFormatId = 164;

    /// <summary>A <c>numFmtId</c> for a code whose only content is a skip and a digit.</summary>
    private const int SkipFormatId = 165;

    /// <summary>A <c>numFmtId</c> for a code so wide no size §8.7 will draw carries its display.</summary>
    private const int WideNumberFormatId = 166;

    /// <summary>A text code with a literal beside the placeholder, so the display is not the runs' characters.</summary>
    private const string LiteralTextCode = "\"<\"@";

    /// <summary>The skip's subject — a wide capital, so its advance cannot be mistaken for nothing.</summary>
    private const char SkipSubject = 'W';

    /// <summary>
    /// The value the §8.7 indent pair puts in the narrow column: four digits, which do not fit it at
    /// the Normal font's size with or without an indent, so both arms of the pair are searched.
    /// </summary>
    private const double ShrinkIndentProbe = 1234.0;

    /// <summary>A code whose display is two stretches of text with an FS-02 §17 skip between them, in which a line can end in many places.</summary>
    private static readonly IReadOnlyDictionary<int, string> DividedByASkip = new Dictionary<int, string>
    {
        [SkipFormatId] = "\"a b c d e f\"_" + SkipSubject + "\"g h i j k l \"@",
    };

    /// <summary>The same characters with a blank in the skip's place.</summary>
    private static readonly IReadOnlyDictionary<int, string> DividedByABlank = new Dictionary<int, string>
    {
        [SkipFormatId] = "\"a b c d e f g h i j k l \"@",
    };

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
    public void Text_too_wide_for_its_box_is_not_hashed_and_runs_over_the_empty_columns()
    {
        // §8.1's trigger is FS-02's classification: text is not numeric, so it keeps its characters. It runs over
        // the empty columns beside it (§8.8), which the range takes in (§4.2), so nothing of it is clipped.
        (IrTextOp op, IReadOnlyList<IrOp> ops) = OneOp(TestSheets.Text("A1", "a string far wider than the column"), Xf());

        op.Unicode.ShouldBe("a string far wider than the column");
        ops.OfType<IrClipRectOp>().Last().Rect.W.ShouldBeGreaterThan(op.Glyphs.Sum(static glyph => glyph.AdvPt));
    }

    [Fact]
    public void A_wrapped_number_is_hashed_like_any_other_and_a_shrunk_one_is_not()
    {
        // Measured: Excel divides no number, and one too wide for a wrapping cell prints as hashes.
        (IrTextOp wrapped, _) = OneOp(
            Number("A1", 123456789012345.0),
            Xf() with { Alignment = CellAlignment.Default with { WrapText = true } });

        wrapped.Unicode.ShouldAllBe(static character => character == '#');

        // The same fifteen digits in the same narrow column, now with shrinkToFit. §8.7 finds a size
        // that carries them, so the cell keeps its digits.
        (IrTextOp shrunk, _) = OneOp(Number("A1", 123456789012345.0), ShrinkXf());

        shrunk.Unicode.ShouldNotContain("#");
        shrunk.SizePt.ShouldBeLessThan(LayoutEngineRun.NormalSizePt);
        shrunk.Glyphs.Sum(static glyph => glyph.AdvPt)
            .ShouldBeLessThanOrEqualTo(NarrowInnerWidth + LayoutConstants.Eps);
    }

    [Fact]
    public void A_shrink_to_fit_cell_whose_code_carries_a_skip_is_drawn_inside_its_box()
    {
        // §8.7's search and the page must spend ONE arithmetic for an FS-02 §17 skip. A skip is a pen
        // movement of one character's advance, so it shrinks with the text around it; a search that
        // measured it at the probe's size while the page drew it at the cell font's would converge on
        // a size whose line the page then draws wider than the box — and ShrinkFitResult.Fits, which
        // is measured through the same walk, would still say the block fitted.
        //
        // The shape that shows it is an accounting-style code — a TRAILING `_x`. `general` puts a
        // number's block against the right inner edge, so the extra width falls off the LEFT and takes
        // the leading digits with it. Measured before the fix: the digits spanned [44.676, 58.614] in
        // a box starting at 51.9, so about five of the ten were cut, §8.10's wrapper was emitted for a
        // cell that was reported as fitting, and no W3011 was raised.
        var code = new Dictionary<int, string> { [SkipFormatId] = "0000000000_" + SkipSubject };

        // The inner box's left edge in page coordinates: a left-aligned text cell in this same column
        // starts exactly there (§8.2 `general` over text), so nothing here transcribes a page origin.
        double innerLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt;

        (IrTextOp op, IReadOnlyList<IrOp> ops) = OneOp(
            Number("A1", 1234567890.0),
            ShrinkXf(SkipFormatId),
            numberFormats: code);

        op.Unicode.ShouldBe("1234567890");
        op.SizePt.ShouldBeLessThan(LayoutEngineRun.NormalSizePt);

        // The whole block — digits plus the trailing skip — is inside the inner box, so no digit is
        // lost off either edge. The left edge is the assertion the defect failed.
        op.XPt.ShouldBeGreaterThanOrEqualTo(innerLeft - LayoutConstants.Eps);
        Right(op).ShouldBeLessThanOrEqualTo(innerLeft + NarrowInnerWidth + LayoutConstants.Eps);

        // And §8.10 skips the wrapper, because the content now provably fits — the second half of
        // what the disagreement broke.
        ops.OfType<IrClipRectOp>().Count().ShouldBe(1);
    }

    [Fact]
    public void The_skip_free_control_for_the_shrink_skip_case_is_laid_out_the_same_way()
    {
        // The pairing that gives the test above its meaning: the same number, the same column, the
        // same shrinkToFit, under a code with no skip in it. Both fit their box and neither is
        // clipped — so the assertion above is about the skip's width and not about the shrink search
        // being wrong for every numeric cell.
        var code = new Dictionary<int, string> { [SkipFormatId] = "0000000000" };

        double cellLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt - OnPaper.TextInsetPt;

        (IrTextOp op, IReadOnlyList<IrOp> ops) = OneOp(
            Number("A1", 1234567890.0),
            ShrinkXf(SkipFormatId),
            numberFormats: code);

        op.XPt.ShouldBeGreaterThanOrEqualTo(cellLeft);
        Right(op).ShouldBeLessThanOrEqualTo(cellLeft + NarrowWidthPt);
        ops.OfType<IrClipRectOp>().Count().ShouldBe(1);

        // The skip costs width, so the code that carries one is drawn no larger than the one that
        // does not — the direct statement that the skip reaches §8.7's search at all.
        double withSkip = OneOp(
            Number("A1", 1234567890.0),
            ShrinkXf(SkipFormatId),
            numberFormats: new Dictionary<int, string> { [SkipFormatId] = "0000000000_" + SkipSubject }).Op.SizePt;

        withSkip.ShouldBeLessThan(op.SizePt);
    }

    [Fact]
    public void A_shrink_to_fit_number_no_size_carries_is_hashed_after_all()
    {
        // The clause's other arm, which only §8.7 can reach: sixty digits do not fit the 16.5 pt box
        // even at LayoutConstants.ShrinkToFitFloorPt, so ShrinkFit.AnyFittingSize answers "no", §8.1's
        // "no shrink-that-fits" holds, and §17 rule 4's repeats replace the number.
        var wide = new Dictionary<int, string> { [WideNumberFormatId] = new string('0', 60) };

        (IrTextOp hashed, _) = OneOp(
            Number("A1", 123456789012345.0),
            ShrinkXf(WideNumberFormatId),
            numberFormats: wide);

        hashed.Unicode.ShouldNotBeEmpty();
        hashed.Unicode.ShouldAllBe(static character => character == '#');

        // The control: the same sixty-digit display in the same box without shrinkToFit hashes too,
        // so the assertion above is about the shrink failing and not about the code being wide.
        (IrTextOp plain, _) = OneOp(
            Number("A1", 123456789012345.0),
            Xf(numberFormatId: WideNumberFormatId),
            numberFormats: wide);

        plain.Unicode.ShouldAllBe(static character => character == '#');
    }

    [Fact]
    public void A_star_fill_expands_to_the_copies_the_box_admits()
    {
        // §8.1: "The number-format `*` fill marker (FS-02 hands layout an OutFill(char) segment,
        // FS-02 §17) expands here: copies = max(0, Floor((wIn − otherContentW + EPS) / adv(char)))."
        // A code of `*-0` puts a run of dashes before the digit, and the whole display fills the box.
        // What is left over stands between the last dash and the digit, so the digit ends at the margin (measured).
        IReadOnlyList<IrTextOp> ops =
        [
            .. Ops(
                Number("A1", 7.0),
                Xf(numberFormatId: 164),
                ErrorDisplay.Displayed,
                new Dictionary<int, string> { [164] = "*-0" }).OfType<IrTextOp>(),
        ];

        ops.Count.ShouldBe(2);
        ops[0].Unicode.ShouldAllBe(static character => character == '-');
        ops[1].Unicode.ShouldBe("7");

        double cellLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt - OnPaper.TextInsetPt;
        ops[0].XPt.ShouldBe(cellLeft + OnPaper.TextInsetPt, 1e-9);
        Right(ops[1]).ShouldBe(cellLeft + NarrowWidthPt - OnPaper.TextInsetPt, 1e-9);

        // No dash more would have had room.
        double gap = ops[1].XPt - Right(ops[0]);
        gap.ShouldBeInRange(0.0, ops[0].Glyphs[0].AdvPt);
    }

    [Fact]
    public void A_character_without_a_width_takes_no_room_beside_a_fill_and_fills_nothing_itself()
    {
        // U+0301, an accent, in each of the four places FS-02 §4 lets a character into a display with a fill: quoted,
        // escaped, as a skip's subject, and as the fill. Beside the fill it takes no room; as the fill it leaves the number
        // as it would stand without one, on the right (measured, RE-1966). The accent is composed rather than written, so
        // that neither this file's encoding nor an escape decides what is tested.
        string accent = ((char)0x0301).ToString();

        string[] drawn =
        [
            .. ((string[])[$"\"{accent}\"*-0", $"\\{accent}*-0", $"_{accent}*-0", $"*{accent}0"]).Select(code => Drawn(code)),
        ];

        drawn.ShouldBe([accent + "---7", accent + "---7", "---7", "7"]);

        Right(Ops(Number("A1", 7.0), Xf(numberFormatId: 164), ErrorDisplay.Displayed, new Dictionary<int, string> { [164] = $"*{accent}0" })
            .OfType<IrTextOp>().ShouldHaveSingleItem())
            .ShouldBe(Right(Ops(Number("A1", 7.0), Xf()).OfType<IrTextOp>().ShouldHaveSingleItem()), 1e-9);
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
    [InlineData(0x05D0, "W5005", Features.F_TXT_Rtl, false)]
    [InlineData(0x65E5, "W5006", Features.F_TXT_Cjk, true)]
    public void A_hashed_cell_reports_the_repeats_it_draws_and_not_the_display_they_replaced(
        int codePoint,
        string warning,
        string feature,
        bool drawsAsPlaceholder)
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
        // and F-TXT-rtl, U+65E5 earns §10's W5006 and F-TXT-cjk. Every one of those is a claim about
        // a page, and false of a page showing `###`. Composed from the code point so that neither
        // this file's encoding nor a C# escape decides what is being tested.
        //
        // W5004 ("rendered as placeholder") is the fourth row and it is now the CJK case's alone:
        // ADR-018 bundled Liberation Sans, which covers Hebrew, so §6.4's chain finds a face for
        // U+05D0 and nothing is left for §6.7 to count. It is carried as a per-row expectation
        // rather than dropped, because "the entries are about the page" is what this test is for and
        // a code that is absent for the wrong reason would satisfy it silently.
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
        if (drawsAsPlaceholder)
        {
            Codes(rendered).ShouldContain("W5004");
        }
        else
        {
            Codes(rendered).ShouldNotContain("W5004");
        }

        Codes(rendered).ShouldContain(warning);
        Status(rendered, feature).ShouldBe(FeatureStatus.Unsupported);

        // §6.7's approximation is the placeholder's, so it travels with W5004 rather than with the
        // detection: the CJK row draws gid 0 and is approximated, the Hebrew row draws real glyphs
        // out of Liberation Sans and is rendered. F-TXT-rtl `unsupported` above is unmoved by that
        // — a Hebrew glyph drawn in logical order is a detected right-to-left run all the same.
        Status(rendered, Features.F_TXT_Shaping)
            .ShouldBe(drawsAsPlaceholder ? FeatureStatus.Approximated : FeatureStatus.Rendered);
    }

    [Fact]
    public void The_measurement_that_decides_the_hash_names_no_font_the_page_never_shows()
    {
        // The other half of the test above. Rule 2's W is measured over a display the cell then discards, and
        // here that display has a letter the cell's font lacks. The page shows three `#`, so FS-02 §17 rule
        // 4's "the compat report is unaffected" is owed by FS-06 §1's rows too (RE-970).
        var literal = new Dictionary<int, string> { [164] = "\"א\"#,##0" };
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
        // the page earns: those `#` are Carlito standing in for Calibri. `rendered` per FS-06 §3.1 —
        // the substitute states Calibri's advances, so the column this cell was too narrow for is
        // the width it would have been — and therefore the control claims no deviation at all.
        control.Fonts.Substitutions.ShouldHaveSingleItem().Reason.ShouldBe(FontSubstitutionReason.MetricSubstitute);
        Codes(control).ShouldNotContain("W5010");
        control.Feature(Features.F_TXT_Resolution, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        control.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldBeNull();

        // The same page, the same report.
        hashed.Fonts.Substitutions.ShouldBe(control.Fonts.Substitutions);
        Codes(hashed).ShouldBe(Codes(control));
        hashed.Feature(Features.F_TXT_Resolution, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        hashed.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldBeNull();

        // And where the letter is drawn it is said. A Hebrew one, because a hop is reported only where a font
        // has the character (FS-06 §1), and Liberation Sans has it.
        CompatibilityReport drawnLetter = Report(Number("A1", 7.0), Xf(numberFormatId: 164), codes: literal);
        drawnLetter.Fonts.Substitutions.Select(static substitution => (substitution.Requested, substitution.Used, substitution.Reason))
            .ShouldBe(
            [
                ("Calibri", "Carlito", FontSubstitutionReason.MetricSubstitute),
                ("Calibri", "Liberation Sans", FontSubstitutionReason.Fallback),
            ]);
        Codes(drawnLetter).ShouldContain("W5010");
        drawnLetter.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);

        static Cell Wide() => Number("A1", 123456789012345.0);

        static string Drawn(IReadOnlyDictionary<int, string> codes) =>
            OneOp(Wide(), Xf(numberFormatId: 164), numberFormats: codes).Op.Unicode;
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
        Sheet wide = Of([PlainRow(1, Error("A1"))]) with { Print = Sheet(Error("A1"), errors).Print };

        Ops(wide, Table(Xf(), numberFormats: null)).OfType<IrTextOp>().ShouldHaveSingleItem().Unicode.ShouldBe(expected);
    }

    [Fact]
    public void An_error_and_a_boolean_too_wide_for_their_column_are_hashed_like_a_number()
    {
        // FS-02 §17 rule 1: Excel prints `##` for #DIV/0! and for TRUE in a column of three characters.
        OneOp(Error("A1"), Xf()).Op.Unicode.ShouldBe("##");
        OneOp(new Cell(Ref("A1"), new ModelValue.Boolean(true), XfIndex: 0, Formula: null), Xf()).Op.Unicode.ShouldBe("##");
    }

    [Theory]
    [InlineData(45)]
    [InlineData(90)]
    public void A_turned_number_in_a_row_without_a_height_is_printed_in_full(int rotation)
    {
        // The whole way, in a narrow column: the row grows, and the number stands in it, at 45° over the cell beside it.
        CellFormat format = Xf() with
        {
            Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Left, TextRotation = rotation },
        };

        Height(Number("A1", 1234567)).ShouldBe(Height(TestSheets.Text("A1", "1234567")), 1e-9);
        Status(Number("A1", 1234567), format, Features.F_NUM_HashFill).ShouldBeNull();

        double Height(Cell cell) => CellOps.Bounds([.. Ops(cell, format).OfType<IrFillPathOp>()]).H;
    }

    [Fact]
    public void A_wrapped_cell_whose_lines_fit_records_F_LAY_wrap_rendered()
    {
        // §8.5's feature entry at the decision. The cell asked to wrap and every line is inside the
        // box, so nothing was left undone — `rendered`, and no warning.
        CompatibilityReport report = Report(
            TestSheets.Text("A1", "ab"),
            Xf() with { Alignment = CellAlignment.Default with { WrapText = true } });

        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(report).ShouldBeEmpty();
    }

    [Fact]
    public void A_hard_break_in_a_cell_that_does_not_wrap_is_nothing()
    {
        // Measured: it ends no line and prints nothing (§8.5), so there is no decision to record.
        Ops(TestSheets.Text("A1", "a\nb"), Xf(), ErrorDisplay.Displayed, numberFormats: null).OfType<IrTextOp>()
            .Select(static op => op.Unicode).ShouldBe(["a", " ", "b"]);
        Status(TestSheets.Text("A1", "a\nb"), Xf(), Features.F_LAY_Wrap).ShouldBeNull();
    }

    [Fact]
    public void A_line_a_soft_break_divides_is_rendered_with_no_detail_and_no_warning()
    {
        // §8.5 step 2 is applied, so a wrapped cell wider than its box is broken at UAX #14
        // opportunities and every line of it is faithful. Nothing deviated, so nothing is recorded
        // beyond the one `rendered` entry the cell earns for having been wrapped (FS-00 §3 R2), and
        // the detail that named step 2's absence is gone with the branch that raised it.
        CompatibilityReport report = Report(
            TestSheets.Text("A1", "a string far wider than the column"),
            Xf() with { Alignment = CellAlignment.Default with { WrapText = true } });

        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(report).ShouldBeEmpty();

        report.Features
            .Single(static feature => string.Equals(feature.Id, Features.F_LAY_Wrap, StringComparison.Ordinal))
            .Detail.ShouldBeNull();
    }

    [Fact]
    public void A_single_break_unit_wider_than_the_line_is_still_rendered_because_section_8_5_says_so()
    {
        // The one line the fill cannot narrow. §8.5 step 2's own sentence is that such a unit "is
        // placed alone and overflows (clipped by §8.10)", so drawing it whole IS the rule and not a
        // deviation from it — no `unsupported`, no `approximated`, no W3xxx.
        CompatibilityReport report = Report(
            TestSheets.Text("A1", "astringfarwiderthanthecolumnwithnobreakopportunityinit"),
            Xf() with { Alignment = CellAlignment.Default with { WrapText = true } });

        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(report).ShouldBeEmpty();
    }

    [Fact]
    public void A_justified_cell_is_recorded_for_its_lines_and_for_its_words()
    {
        // §8.2's justify row implies wrap, so such a cell reaches §8.5 and is filled there. Two rules, two entries, one
        // cell, and nothing to warn of.
        CompatibilityReport report = Report(
            TestSheets.Text("A1", "a string far wider than the column"),
            Xf() with { Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Justify } });

        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_LAY_HalignJustify).ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(report).ShouldBeEmpty();
    }

    [Fact]
    public void A_shrink_that_found_a_size_records_F_LAY_shrink_rendered_with_no_warning()
    {
        // §8.7 applied and the text carried: nothing deviated, so the entry is `rendered` and W3011
        // is not raised. The provisional floor and quantum (OPEN-4) do not make it an approximation
        // — a provisional constant faithfully applied is the disposition this front already takes.
        CompatibilityReport report = Report(Number("A1", 123456789012345.0), ShrinkXf());

        Status(report, Features.F_LAY_Shrink).ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(report).ShouldBeEmpty();
    }

    [Fact]
    public void The_floor_reached_with_the_text_still_too_wide_is_approximated_and_W3011()
    {
        // §8.7 step 4, exactly: "render at floor, clip, W3011 info". Two hundred wide glyphs do not
        // fit 16.5 pt even at 1 pt, so the search lands on the floor and the cell is clipped there.
        CompatibilityReport report = Report(TestSheets.Text("A1", new string('m', 200)), ShrinkXf());

        Status(report, Features.F_LAY_Shrink).ShouldBe(FeatureStatus.Approximated);
        LayoutCodes(report).ShouldBe([LayoutWarnings.ShrinkToFitFloorReached]);
        report.Warnings
            .Single(static warning => string.Equals(warning.Code, LayoutWarnings.ShrinkToFitFloorReached, StringComparison.Ordinal))
            .Message.ShouldBe("Shrink-to-fit floor reached in A1; text clipped");

        // And the cell is drawn at the floor rather than dropped.
        OneOp(TestSheets.Text("A1", new string('m', 200)), ShrinkXf())
            .Op.SizePt.ShouldBe(LayoutConstants.ShrinkToFitFloorPt);
    }

    [Fact]
    public void A_cell_section_8_7s_preconditions_exclude_records_nothing_for_it()
    {
        // §8.7 excluding a cell is not this module approximating one: the section says it does not
        // apply, so there is no decision to record and no size to change.
        CompatibilityReport report = Report(
            TestSheets.Text("A1", new string('m', 200)),
            Xf() with { Alignment = CellAlignment.Default with { ShrinkToFit = true, WrapText = true } });

        Status(report, Features.F_LAY_Shrink).ShouldBeNull();
        LayoutCodes(report).ShouldBeEmpty();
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

    /// <summary>§8.4 over all eight of §8.2's rows, as the distance one stated indent moves the block.</summary>
    /// <remarks>
    /// Measured as a displacement and not against an absolute pen: one unit is read off §8.2's own <c>left</c> row, and
    /// every other row is then held to that same number. A distributed text keeps the indent free on both sides, so a
    /// single word stays in the middle.
    /// </remarks>
    /// <param name="horizontal">The row of §8.2's table.</param>
    /// <param name="direction">Which way the indent moves the block: +1, −1, or 0 for a row that is left where it is.</param>
    [Theory]
    [InlineData(HorizontalAlignment.Left, 1)]
    [InlineData(HorizontalAlignment.Right, -1)]
    [InlineData(HorizontalAlignment.Distributed, 0)]
    [InlineData(HorizontalAlignment.Justify, 1)]
    [InlineData(HorizontalAlignment.General, 1)]
    [InlineData(HorizontalAlignment.Center, 0)]
    [InlineData(HorizontalAlignment.Fill, 0)]
    [InlineData(HorizontalAlignment.CenterContinuous, 0)]
    public void Only_text_at_an_edge_is_moved_by_a_stated_indent(
        HorizontalAlignment horizontal,
        int direction)
    {
        double unit = FirstPen(HorizontalAlignment.Left, IndentUnits) - FirstPen(HorizontalAlignment.Left, indent: 0);

        // Not vacuous: §8.4's unit is two space advances, and a theory run over a unit of zero would
        // report every row as "not moved" and pass.
        unit.ShouldBeGreaterThan(0.0);

        double moved = FirstPen(horizontal, IndentUnits) - FirstPen(horizontal, indent: 0);

        moved.ShouldBe(direction * unit, LayoutConstants.Eps);

        // Excel moves a centred and a repeated text too, by rules this release does not follow, and the report says so.
        Status(
            TestSheets.Text("A1", IndentProbe),
            Indented(horizontal, IndentUnits),
            Features.F_LAY_Indent)
            .ShouldBe(
                horizontal is HorizontalAlignment.Center or HorizontalAlignment.Fill or HorizontalAlignment.CenterContinuous
                    ? FeatureStatus.Approximated
                    : FeatureStatus.Rendered);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(45)]
    [InlineData(135)]
    [InlineData(89)]
    [InlineData(20)]
    public void A_filling_number_format_fills_a_turned_cell_along_the_text(int rotation)
    {
        // The dash fills the row of 150 points at every angle, as in Excel.
        var codes = new Dictionary<int, string> { [SkipFormatId] = "*-0" };
        CellFormat format = Xf(numberFormatId: SkipFormatId) with { Alignment = CellAlignment.Default with { TextRotation = rotation } };
        Sheet sheet = Of([RowOfHeight(1, 150.0, Number("A1", 1234))], columns: [TestSheets.ColumnsOfWidth(1, 1, 100)]) with
        {
            // A3 on its side: only what the page shows is drawn.
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { PaperSize = 8, Orientation = "landscape" }),
        };

        CellOps.Bounds([.. Ops(sheet, Table(format, codes)).OfType<IrFillPathOp>()]).H.ShouldBeInRange(130.0, 150.0);
        Report(sheet, Table(format, codes)).Feature(Features.F_NUM_FillSkip, FeatureStatus.Approximated).ShouldBeNull();
    }

    private const string LongHeading = "a heading that is longer than its row is high";

    [Theory]
    [InlineData(90, false, 8, LongHeading, 1)]
    [InlineData(90, true, 8, LongHeading, 3)]
    [InlineData(45, false, 8, LongHeading, 1)]
    [InlineData(0, true, 8, LongHeading, 5)]
    [InlineData(90, false, 1, "Tally", 1)]
    [InlineData(180, true, 1, "Tally", 1)]
    [InlineData(90, true, 2, "one\ntwo\nthree", 1)]
    [InlineData(45, true, 2, "one\ntwo\nthree", 3)]
    public void A_turned_text_is_divided_by_its_row_and_nothing_is_said_of_what_Excel_cuts_too(
        int rotation, bool wraps, int width, string text, int lines)
    {
        // A row of 60 points divides a long text that wraps and cuts one that does not. A slanted one Excel prints on over
        // the next column, and at 90 degrees one line in a column that is too narrow for it; of several lines it prints
        // there the first ones only.
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = rotation, WrapText = wraps } };
        Sheet sheet = Of(
            [RowOfHeight(1, 60.0, TestSheets.Text("A1", text))],
            columns: [TestSheets.ColumnsOfWidth(1, 1, width)]);

        IReadOnlyList<IrOp> ops = Ops(sheet, Table(format, numberFormats: null));
        CompatibilityReport report = Report(sheet, Table(format, numberFormats: null));

        ops.Count(static op => op is IrFillPathOp or IrTextOp).ShouldBe(lines);
        Status(report, Features.F_LAY_Wrap).ShouldBe(wraps ? FeatureStatus.Rendered : null);
        Status(report, Features.F_LAY_Rotation).ShouldBe(rotation == 0 ? null : FeatureStatus.Rendered);
        report.Features.ShouldNotContain(static feature =>
            feature.Status == FeatureStatus.Approximated && feature.Id.StartsWith("F-LAY-", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("A1", "B1", 20, false)]
    [InlineData("A1", "A2", 45, false)]
    [InlineData("A1", "A2", 135, false)]
    [InlineData("A1", "A24", 90, false)]
    [InlineData("A1", "A24", 90, true)]
    [InlineData("A1", "P1", 45, false)]
    [InlineData("A1", "T1", 90, true, "one\ntwo\nthree")]
    public void A_turned_text_in_a_merged_range_is_cut_where_Excel_cuts_it(string from, string to, int rotation, bool wraps, string text = LongHeading)
    {
        // At the edges of the whole range, and nowhere where it fits the range and only a page ends (measured).
        CellAlignment alignment = CellAlignment.Default with
        {
            TextRotation = rotation,
            WrapText = wraps,
            Horizontal = HorizontalAlignment.Center,
            Vertical = VerticalAlignment.Center,
        };
        Sheet cells = Of(
            [RowOfHeight(1, 60.0, TestSheets.Text("A1", text)), .. Enumerable.Range(2, 23).Select(static row => RowOfHeight(row, 60.0))],
            columns: [TestSheets.ColumnsOfWidth(1, 20, 8)]);
        Sheet sheet = cells with { Merges = [Range(from, to)] };

        CompatibilityReport report = Report(sheet, Table(Xf() with { Alignment = alignment }, numberFormats: null));

        report.Feature(Features.F_LAY_Rotation, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_LAY_Rotation, FeatureStatus.Approximated).ShouldBeNull();
        report.Feature(Features.F_LAY_Wrap, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Fact]
    public void Of_several_lines_a_narrow_merged_range_shows_the_first_ones()
    {
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = 90, WrapText = true } };
        Sheet cells = Of(
            [RowOfHeight(1, 60.0, TestSheets.Text("A1", "one\ntwo\nthree")), RowOfHeight(2, 60.0)],
            columns: [TestSheets.ColumnsOfWidth(1, 1, 2)]);
        Sheet sheet = cells with { Merges = [Range("A1", "A2")] };

        Ops(sheet, Table(format, numberFormats: null)).OfType<IrFillPathOp>().ShouldHaveSingleItem("the column has room for one");
        Report(sheet, Table(format, numberFormats: null)).Feature(Features.F_LAY_Wrap, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Theory]
    [InlineData(90, 70, "Old town steps", true)]
    [InlineData(90, 80, "Old town steps", false)]
    [InlineData(180, 90, "Sunday and holidays", true)]
    [InlineData(180, 100, "Sunday and holidays", false)]
    [InlineData(45, 60, "Old town steps", true)]
    [InlineData(45, 70, "Old town steps", false)]
    [InlineData(20, 40, "Sunday and holidays", true)]
    [InlineData(20, 50, "Sunday and holidays", false)]
    [InlineData(110, 40, "Old town steps", false)]
    [InlineData(45, 14, "A", false)]
    public void A_turned_text_is_divided_where_Excel_divides_it(int rotation, double heightPt, string text, bool divided)
    {
        // Excel's answers; the column has room for all of it.
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = rotation, WrapText = true } };
        Sheet sheet = Of([RowOfHeight(1, heightPt, TestSheets.Text("A1", text))], columns: [TestSheets.ColumnsOfWidth(1, 1, 22)]);

        (Ops(sheet, Table(format, numberFormats: null)).OfType<IrFillPathOp>().Count() > 1).ShouldBe(divided);
        Report(sheet, Table(format, numberFormats: null)).Features.ShouldAllBe(static feature => feature.Status == FeatureStatus.Rendered);
    }

    [Theory]
    [InlineData(180, VerticalAlignment.Bottom, 1.0, true)]
    [InlineData(180, VerticalAlignment.Bottom, 2.5, true)]
    [InlineData(90, VerticalAlignment.Top, 1.0, true)]
    [InlineData(90, VerticalAlignment.Top, 2.5, true)]
    [InlineData(180, VerticalAlignment.Bottom, -1.0, false)]
    [InlineData(90, VerticalAlignment.Top, -1.0, false)]
    public void A_heading_at_a_right_angle_that_is_hardly_shorter_than_its_row_ends_beyond_it_and_is_not_cut(
        int rotation, VerticalAlignment vertical, double sparePt, bool whole)
    {
        // Excel cuts a text at the edge of its row only where it is longer than the row is high.
        Sheet sheet = HeadingBetween(rotation, vertical, sparePt, out double topPt, out double heightPt);

        IReadOnlyList<IrOp> ops = Ops(sheet, Heading(rotation, vertical));
        IrRect drawn = CellOps.Bounds([.. ops.OfType<IrFillPathOp>()]);

        ops.OfType<IrClipRectOp>().Count().ShouldBe(whole ? 1 : 2, "the page's own, and the cell's where the row cuts the text");
        (rotation == 90 ? topPt - drawn.Y : drawn.Y + drawn.H - topPt - heightPt).ShouldBeGreaterThan(0.3);
    }

    [Theory]
    [InlineData(180, VerticalAlignment.Bottom, 1, 2)]
    [InlineData(90, VerticalAlignment.Top, 2, 3)]
    public void At_the_edge_of_the_rows_a_page_shows_such_a_heading_is_cut(int rotation, VerticalAlignment vertical, int first, int last)
    {
        // In the last row of a page or in the first one, by a print area here: Excel prints nothing beyond its rows.
        Sheet sheet = HeadingBetween(rotation, vertical, 1.0, out _, out double heightPt);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        IReadOnlyList<IrOp> ops = new LayoutEngine(Inputs(Heading(rotation, vertical), text))
            .Layout(Workbook(sheet, [PrintArea($"A{first}", $"A{last}")]), LayoutEngineRun.Options, report)
            .Ir.Pages.ShouldHaveSingleItem().Ops;

        IrRect page = ops.OfType<IrClipRectOp>().First().Rect;
        IrRect cell = ops.OfType<IrClipRectOp>().Skip(1).ShouldHaveSingleItem().Rect;
        (rotation == 90 ? cell.Y : cell.Y + cell.H).ShouldBe(page.Y + (rotation == 90 ? 0.0 : 20.0 + heightPt), 0.6);
    }

    [Theory]
    [InlineData(180, VerticalAlignment.Bottom)]
    [InlineData(90, VerticalAlignment.Top)]
    public void In_a_merged_range_such_a_heading_ends_with_the_range(int rotation, VerticalAlignment vertical)
    {
        Sheet sheet = HeadingBetween(rotation, vertical, 1.0, out double topPt, out double heightPt) with { Merges = [Range("A2", "B2")] };

        IrRect cell = Ops(sheet, Heading(rotation, vertical)).OfType<IrClipRectOp>().Skip(1).ShouldHaveSingleItem().Rect;

        cell.Y.ShouldBe(topPt, 0.6);
        cell.H.ShouldBe(heightPt, 0.6);
    }

    [Theory]
    [InlineData(90, 4, "Comments", false)]
    [InlineData(180, 5, "Comments", false)]
    [InlineData(90, 2, "Comments", true)]
    [InlineData(90, 9, "Comments", true)]
    [InlineData(180, 9, "Comments", true)]
    [InlineData(90, 9, "Q1", true)]
    [InlineData(90, 9, "A", false)]
    [InlineData(90, 8, "one\ntwo", false)]
    [InlineData(90, 5, "one\ntwo", true)]
    [InlineData(90, 16, "one\ntwo", true)]
    public void A_turned_text_that_wraps_in_a_row_that_fits_itself_is_divided_where_Excel_divides_it(int rotation, int width, string text, bool divided)
    {
        // Excel's answers: where the column has room for more lines than the text has, or not for all of those.
        ArgumentNullException.ThrowIfNull(text);
        double undividedPt = text.Split('\n').Max(static line => Advance(TestSheets.Text("A1", line), Xf()));

        Along(rotation, width, TestSheets.Text("A1", text)).ShouldBeInRange(divided ? 0.0 : undividedPt - 1.5, divided ? undividedPt - 3.0 : undividedPt + 1.5);
    }

    [Theory]
    [InlineData("Comments, one and all", null, false)]
    [InlineData("Comment", null, true)]
    [InlineData("Comments, one and all", 12.0, false)]
    [InlineData("Comment", 12.0, true)]
    public void Beside_a_heading_that_makes_room_for_it_such_a_text_is_not_divided(string beside, double? storedPt, bool divided)
    {
        double undividedPt = Advance(TestSheets.Text("A1", "Comments"), Xf());

        Along(90, 9, storedPt, TestSheets.Text("A1", "Comments"), TestSheets.Text("B1", beside, style: 1))
            .ShouldBeInRange(divided ? 0.0 : undividedPt - 1.5, divided ? undividedPt - 3.0 : undividedPt + 1.5);
    }

    [Theory]
    [InlineData(45, null, false)]
    [InlineData(45, 12.0, false)]
    [InlineData(45, 24.0, false)]
    [InlineData(45, 30.0, true)]
    [InlineData(45, 39.0, true)]
    [InlineData(45, 130.0, true)]
    [InlineData(30, 21.0, false)]
    [InlineData(30, 27.0, true)]
    [InlineData(135, 24.0, false)]
    [InlineData(135, 39.0, true)]
    [InlineData(90, 12.0, true)]
    public void A_year_that_is_turned_and_wraps_is_whole_where_the_height_its_row_stores_has_room_for_it(int rotation, double? storedPt, bool whole)
    {
        // The height is stored and not fixed: Excel writes it for a row that it fitted itself. It lays a slanted cell out in it,
        // and fits the row afterwards.
        Sheet sheet = Of(
            [PlainRow(1, Number("A1", 2019)) with { HeightPt = storedPt }, PlainRow(2, TestSheets.Text("A2", "o", style: 1))],
            columns: [TestSheets.ColumnsOfWidth(1, 1, 9)]);
        IReadOnlyList<IrOp> wraps = Ops(sheet, Styles([Leaning(rotation, wraps: true), Xf()]));
        IReadOnlyList<IrOp> plain = Ops(sheet, Styles([Leaning(rotation, wraps: false), Xf()]));
        double[] low = Baselines(Ops(Of([PlainRow(1, TestSheets.Text("A1", "o")), PlainRow(2, TestSheets.Text("A2", "o"))]), Styles([Xf()])));
        double Height(IReadOnlyList<IrOp> ops) => Baselines(ops)[^1] - low[0];

        (Drawn(wraps) == Drawn(plain)).ShouldBe(whole, "like a cell that does not wrap, or as hashes");
        Height(wraps).ShouldBe(whole ? Height(plain) : Math.Max(storedPt ?? 0.0, low[1] - low[0]), 0.2, "the row of hashes stays as high as it is stored");

        static IrRect Drawn(IReadOnlyList<IrOp> ops) => CellOps.Bounds([.. ops.OfType<IrFillPathOp>()]);
        static double[] Baselines(IReadOnlyList<IrOp> ops) => [.. ops.OfType<IrTextOp>().Select(static op => op.YBaselinePt)];
    }

    /// <summary>
    /// FS-03 §8.2: the side a turned word, number or date without an alignment stands at is that of its angle also in a cell that
    /// wraps or is justified from head to foot.
    /// </summary>
    [Theory]
    [InlineData(90, HorizontalAlignment.Right)]
    [InlineData(45, HorizontalAlignment.Left)]
    [InlineData(135, HorizontalAlignment.Right)]
    [InlineData(180, HorizontalAlignment.Left)]
    public void What_states_no_alignment_stands_at_the_side_of_its_angle_also_where_it_asks_for_lines(int rotation, HorizontalAlignment side)
    {
        // As Excel prints them in rows whose height is fixed, stored or not stated (2027-01-01, build 16.0.20625: 384 cells).
        CellAlignment turned = CellAlignment.Default with { TextRotation = rotation };
        CellAlignment[] asking =
        [
            turned with { WrapText = true },
            turned with { Vertical = VerticalAlignment.Justify },
            turned with { Vertical = VerticalAlignment.Distributed },
        ];
        (Cell Cell, int Format)[] values = [(TestSheets.Text("A1", "Tally"), 0), (Number("A1", 2019), 0), (Number("A1", 45000), 17)];

        foreach (CellAlignment alignment in asking)
        {
            foreach ((Cell cell, int format) in values)
            {
                Drawn(alignment).ShouldBe(Drawn(alignment with { Horizontal = side }), $"{cell.Value}, {alignment}");

                IrRect Drawn(CellAlignment stated) => CellOps.Bounds([Ops(
                    Of([RowOfHeight(1, 65.0, cell)], columns: [TestSheets.ColumnsOfWidth(1, 1, 20)]),
                    Table(Xf() with { Alignment = stated, NumberFormatId = format }, numberFormats: null)).OfType<IrFillPathOp>().ShouldHaveSingleItem()]);
            }
        }
    }

    /// <summary>FS-03 §8.1: from which height of its row on Excel prints 1234.5 in Calibri 11 whole, in steps of 0.75 points.</summary>
    [Theory]
    [InlineData(90, "0.0", 34.5)]
    [InlineData(90, "0.0_W", 37.5)]
    [InlineData(90, "_W0.0", 37.5)]
    [InlineData(90, "0.0_W_W", 39.75)]
    [InlineData(180, "0.0_W_W", 39.75)]
    [InlineData(45, "0.0", 33.0)]
    [InlineData(45, "0.0_W", 34.5)]
    [InlineData(45, "_W0.0", 34.5)]
    [InlineData(45, "0.0_W_W", 36.0)]
    public void A_skip_takes_the_room_of_one_blank_from_a_turned_number(int rotation, string code, double fromPt)
    {
        foreach (bool wraps in new[] { false, true })
        {
            int whole = Strokes(60.0);
            Strokes(fromPt).ShouldBe(whole, $"{fromPt} points, wraps: {wraps}");
            Strokes(fromPt - 0.75).ShouldNotBe(whole, $"{fromPt - 0.75} points, wraps: {wraps}");

            int Strokes(double heightPt) => TurnedInks(rotation, code, Number("A1", 1234.5), heightPt, wraps).Sum(static op => op.Path.Count);
        }
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    public void Nobody_calls_a_number_at_a_right_angle_divided(int rotation)
    {
        // Right at the limit, where Excel divides a text, a number is whole or hashes. In small letters it has room in a row that is
        // hardly higher than it is long.
        StyleTable styles = Styles([Leaning(rotation, wraps: true)], fonts: [FontRecord.Default with { SizePt = 6.0 }]);
        for (double heightPt = 14.0; heightPt < 24.0; heightPt += 0.25)
        {
            Divided(Number("A1", 1234.5)).ShouldBeFalse($"{heightPt} points");

            bool Divided(Cell cell) => Report(Of([RowOfHeight(1, heightPt, cell)], columns: [TestSheets.ColumnsOfWidth(1, 1, 20)]), styles)
                .Feature(Features.F_LAY_Wrap, FeatureStatus.Approximated) is not null;
        }
    }

    /// <summary>FS-03 §3.2 step 3: how high Excel makes a row without a height for 2019 or for a heading that is turned in it.</summary>
    [Theory]
    [InlineData(90, 18.0, true, "General", null, 42.2)]
    [InlineData(90, 11.0, false, Accounting, null, 54.2)]
    [InlineData(45, 11.0, false, Accounting, null, 47.5)]
    [InlineData(90, 11.0, false, "General", "Heading", 41.8)]
    [InlineData(90, 11.0, false, Accounting, "Heading", 47.0)]
    [InlineData(180, 11.0, false, Accounting, "Heading", 47.0)]
    [InlineData(90, 11.0, false, "@_W_W", "Heading", 47.0)]
    [InlineData(90, 11.0, false, "General", "Heading  ", 47.0)]
    [InlineData(90, 11.0, false, ";;;", "Heading", 14.5)]
    [InlineData(90, 11.0, false, Accounting, TooLong, 14.5)]
    [InlineData(45, 11.0, false, "General", "Heading", 39.7)]
    [InlineData(45, 11.0, false, Accounting, "Heading", 41.3)]
    [InlineData(45, 11.0, false, "@_W_W", "Heading", 39.7)]
    [InlineData(45, 11.0, false, "General", "Heading  ", 39.7)]
    public void A_row_is_as_high_as_Excel_makes_it_for_what_is_turned(
        int rotation, double sizePt, bool bold, string code, string? text, double heightPt)
    {
        // The blanks at the end count at a right angle and not at a slant.
        Cell cell = text is null ? Number("A1", 2019) : TestSheets.Text("A1", text);
        StyleTable styles = Styles(
            [Leaning(rotation, wraps: false) with { NumberFormatId = SkipFormatId }, Xf(fontId: 1)],
            fonts: [FontRecord.Default with { SizePt = sizePt, Bold = bold }, FontRecord.Default],
            numberFormats: new Dictionary<int, string> { [SkipFormatId] = code });

        // Within a pixel of the display, which has 168 to the inch.
        (NextBaseline(PlainRow(1, cell)) - NextBaseline(RowOfHeight(1, 60.0, cell)) + 60.0).ShouldBe(heightPt, 0.6);

        double NextBaseline(Row first) => Ops(
            Of([first, PlainRow(2, TestSheets.Text("A2", "o", style: 1))], columns: [TestSheets.ColumnsOfWidth(1, 1, 12)]),
            styles).OfType<IrTextOp>().Last().YBaselinePt;
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(45)]
    [InlineData(135)]
    public void A_turned_cell_draws_a_skip_as_a_blank_and_stands_where_it_would_without_the_blanks_at_its_end(int rotation)
    {
        foreach (VerticalAlignment vertical in new[] { VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom })
        {
            OfNumber("_W_W0.0").ShouldBe(OfNumber("\"  \"0.0"));
            OfNumber("0.0_W_W").ShouldBe(OfNumber("0.0"));
            OfNumber("0.0\"  \"").ShouldBe(OfNumber("0.0"));
            OfText("Heading", "_W@_W").ShouldBe(OfText(" Heading", "General"));
            OfText("Heading  ", "General").ShouldBe(OfText("Heading", "General"));

            IrRect OfNumber(string code) => Box(Number("A1", 1234.5), code);
            IrRect OfText(string text, string code) => Box(TestSheets.Text("A1", text), code);
            IrRect Box(Cell cell, string code)
            {
                IrRect box = CellOps.Bounds([TurnedInk(rotation, code, cell, 60.0, vertical: vertical)]);
                return new IrRect(Math.Round(box.X, 3), Math.Round(box.Y, 3), Math.Round(box.W, 3), Math.Round(box.H, 3));
            }
        }
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    public void Hashes_in_place_of_a_turned_number_leave_none_out_for_a_skip(int rotation)
    {
        // Excel prints four in a row of 30 points, whatever the format.
        int four = Strokes("0.0");
        Strokes("_W_W0.0").ShouldBe(four);
        Strokes(Accounting).ShouldBe(four);

        int Strokes(string code) => TurnedInk(rotation, code, Number("A1", 1234.5), 30.0).Path.Count;
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    public void The_fill_of_a_turned_amount_is_as_long_as_the_room_that_decides_on_its_hashes(int rotation)
    {
        // In a row of 60 points Excel prints 1,234.50 at the bottom 4.8 points lower than at the top: so much the fill leaves free.
        (HeadPt(VerticalAlignment.Bottom) - HeadPt(VerticalAlignment.Top)).ShouldBe(4.8, 0.6);

        double HeadPt(VerticalAlignment vertical) =>
            CellOps.Bounds([TurnedInk(rotation, "_(* #,##0.00_)", Number("A1", 1234.5), 60.0, vertical: vertical)]).Y;
    }

    [Theory]
    [InlineData(45, 47.5)]
    [InlineData(-45, 47.5)]
    [InlineData(30, 39.0)]
    [InlineData(45, null)]
    public void An_amount_at_a_slant_in_the_row_that_Excel_makes_for_it_is_whole_and_nobody_calls_it_divided(int degrees, double? storedPt)
    {
        int rotation = degrees < 0 ? 90 - degrees : degrees;
        StyleTable styles = Table(
            Leaning(rotation, wraps: storedPt is not null) with { NumberFormatId = SkipFormatId },
            new Dictionary<int, string> { [SkipFormatId] = Accounting });
        Sheet sheet = Of(
            [PlainRow(1, Number("A1", 2019)) with { HeightPt = storedPt }], columns: [TestSheets.ColumnsOfWidth(1, 1, 20)]);

        IReadOnlyList<IrOp> ops = Ops(sheet, styles);
        Strokes(ops).ShouldBe(Strokes(Ops(Of([RowOfHeight(1, 90.0, Number("A1", 2019))], columns: sheet.Columns), styles)), "the same digits as in a high row");
        IrRect drawn = CellOps.Bounds([.. ops.OfType<IrFillPathOp>()]);
        ops.OfType<IrClipRectOp>().Select(static clip => clip.Rect).ShouldAllBe(
            clip => drawn.Y >= clip.Y && drawn.Y + drawn.H <= clip.Y + clip.H && drawn.X >= clip.X && drawn.X + drawn.W <= clip.X + clip.W);
        CompatibilityReport report = Report(sheet, styles);
        report.Feature(Features.F_LAY_Wrap, FeatureStatus.Approximated).ShouldBeNull();
        report.Feature(Features.F_NUM_FillSkip, FeatureStatus.Approximated).ShouldBeNull("the fill is as long as Excel's");

        static int Strokes(IReadOnlyList<IrOp> ops) => ops.OfType<IrFillPathOp>().Sum(static op => op.Path.Count);
    }

    /// <summary>The format Excel calls Accounting, number 44.</summary>
    private const string Accounting = "_(\"$\"* #,##0.00_);_(\"$\"* \\(#,##0.00\\);_(\"$\"* \"-\"??_);_(@_)";

    /// <summary>256 characters, one more than a number format prints.</summary>
    private const string TooLong = Characters64 + Characters64 + Characters64 + Characters64;
    private const string Characters64 = "a heading that is a good deal longer than any row of a page is  ";

    /// <summary>The letters of one turned cell in a row of a fixed height.</summary>
    private static IrFillPathOp TurnedInk(
        int rotation, string code, Cell cell, double heightPt, VerticalAlignment vertical = VerticalAlignment.Bottom) =>
        TurnedInks(rotation, code, cell, heightPt, vertical: vertical).ShouldHaveSingleItem();

    /// <summary>The same, one piece of ink for each line.</summary>
    private static IReadOnlyList<IrFillPathOp> TurnedInks(
        int rotation, string code, Cell cell, double heightPt, bool wraps = false, VerticalAlignment vertical = VerticalAlignment.Bottom)
    {
        CellFormat format = Leaning(rotation, wraps) with { NumberFormatId = SkipFormatId };
        return
        [
            .. Ops(
                Of([RowOfHeight(1, heightPt, cell)], columns: [TestSheets.ColumnsOfWidth(1, 1, 20)]),
                Table(
                    format with { Alignment = format.Alignment with { Vertical = vertical } },
                    new Dictionary<int, string> { [SkipFormatId] = code })).OfType<IrFillPathOp>(),
        ];
    }

    [Theory]
    [InlineData("a\nb\nc", 0, 12.0, true)]
    [InlineData("a\nb\nc", 0, null, true)]
    [InlineData("Total amount", 45, 12.0, true)]
    [InlineData("a", 0, 12.0, false)]
    public void Such_a_year_is_whole_too_where_another_cell_makes_the_row_high_enough(string beside, int turned, double? storedPt, bool whole)
    {
        Sheet sheet = Of(
            [PlainRow(1, Number("A1", 2019), TestSheets.Text("B1", beside, style: 1)) with { HeightPt = storedPt }],
            columns: [TestSheets.ColumnsOfWidth(1, 2, 9)]);
        CellFormat upright = Leaning(turned, wraps: turned == 0);

        FirstCell(Leaning(45, wraps: true)).Equals(FirstCell(Leaning(45, wraps: false))).ShouldBe(whole);

        IrRect FirstCell(CellFormat format) =>
            CellOps.Bounds([Ops(sheet, Styles([format, upright])).OfType<IrFillPathOp>().First()]);
    }

    [Fact]
    public void In_a_merged_range_such_a_year_has_the_height_of_the_range()
    {
        // Also in a row that stores a height for another heading.
        Sheet sheet = Of(
            [
                PlainRow(1, Number("A1", 2019), TestSheets.Text("B1", "Region")) with { HeightPt = 20.0 },
                RowOfHeight(2, 40.0),
            ],
            columns: [TestSheets.ColumnsOfWidth(1, 2, 9)],
            merges: [Range("A1", "A2")]);

        Year(wraps: true).ShouldBe(Year(wraps: false));

        IrRect Year(bool wraps) =>
            CellOps.Bounds([Ops(sheet, Styles([Leaning(45, wraps)])).OfType<IrFillPathOp>().First()]) with { Y = 0.0 };
    }

    [Theory]
    [InlineData(45, null, true)]
    [InlineData(45, 60.0, false)]
    [InlineData(90, null, false)]
    public void Such_a_year_beside_a_heading_that_Excel_divides_has_the_height_the_row_stores(int heading, double? storedPt, bool hashes)
    {
        // At a slant the row stays as low as it is, although here it is as high as the heading is long. How high the lines of a
        // heading at a right angle make the row is not known, and the year stays.
        Sheet sheet = Of(
            [PlainRow(1, Number("A1", 2019), TestSheets.Text("B1", "a longer heading that wraps", style: 1)) with { HeightPt = storedPt }],
            columns: [TestSheets.ColumnsOfWidth(1, 2, 9)]);

        (Year(wraps: true) != Year(wraps: false)).ShouldBe(hashes);

        // In the low row the heading takes so many lines that the last of them stand on a second page.
        IrRect Year(bool wraps) => CellOps.Bounds(
            [PageOps(sheet, Styles([Leaning(45, wraps), Leaning(heading, wraps: true)]))[0].OfType<IrFillPathOp>().First()]);
    }

    [Theory]
    [InlineData(45, "Region", 33.0, true)]
    [InlineData(45, "Region", 36.0, false)]
    [InlineData(30, "Total amount", 40.0, true)]
    [InlineData(30, "Total amount", 45.0, false)]
    [InlineData(135, "Total amount", 55.0, true)]
    [InlineData(135, "Total amount", 60.0, false)]
    [InlineData(90, "Region", 12.0, true)]
    [InlineData(90, "Region", 30.0, true)]
    [InlineData(90, "Region", 36.0, false)]
    [InlineData(180, "Total amount", 60.0, true)]
    [InlineData(180, "Total amount", 70.0, false)]
    public void A_turned_text_that_wraps_is_reported_where_the_height_its_row_stores_has_no_room_for_it(int rotation, string text, double storedPt, bool divided)
    {
        IsDivided(rotation, PlainRow(1, TestSheets.Text("A1", text)) with { HeightPt = storedPt }).ShouldBe(divided);
    }

    [Theory]
    [InlineData(90, null, null, true)]
    [InlineData(90, null, 15.0, true)]
    [InlineData(90, null, 20.0, false)]
    [InlineData(180, null, 20.0, false)]
    [InlineData(90, 15.0, 20.0, false)]
    [InlineData(90, 15.0, null, true)]
    [InlineData(90, 12.0, 20.0, true)]
    [InlineData(45, null, 20.0, true)]
    public void At_a_right_angle_a_row_without_a_height_has_room_as_soon_as_another_row_stores_one(int rotation, double? ownPt, double? otherPt, bool divided)
    {
        // A height other than the sheet's default one, in an empty row too, and whether or not it is fixed.
        foreach (bool isFixed in new[] { false, true })
        {
            IsDivided(
                rotation,
                PlainRow(1, TestSheets.Text("A1", "Comments")) with { HeightPt = ownPt },
                PlainRow(2) with { HeightPt = otherPt, CustomHeight = isFixed }).ShouldBe(divided);
        }
    }

    private static bool IsDivided(int rotation, params Row[] rows)
    {
        Sheet sheet = Of(rows, columns: [TestSheets.ColumnsOfWidth(1, 1, 9)], format: SheetFormat.Unspecified with { DefaultRowHeightPt = 15.0 });
        return IsDivided(sheet, Leaning(rotation, wraps: true));
    }

    /// <summary>Whether the turned text of the first cell stands in several lines: then it is another drawing than on one line in a high row.</summary>
    private static bool IsDivided(Sheet sheet, CellFormat format)
    {
        return Strokes(sheet) < Strokes(sheet with { Rows = [sheet.Rows[0] with { HeightPt = 300.0, CustomHeight = true }, .. sheet.Rows.Skip(1)] })
            || Along(sheet) < Along(sheet with { Rows = [sheet.Rows[0] with { HeightPt = 300.0, CustomHeight = true }, .. sheet.Rows.Skip(1)] }) - 3.0;

        int Strokes(Sheet one) => Ink(one).Sum(static op => op.Path.Count);
        double Along(Sheet one) => Ink(one) is { Length: > 0 } ink && CellOps.Bounds(ink) is IrRect box ? double.Hypot(box.W, box.H) : 0.0;
        IrFillPathOp[] Ink(Sheet one) => [.. Ops(one, Table(format, numberFormats: null)).OfType<IrFillPathOp>().Take(1)];
    }

    [Theory]
    [InlineData(90, 9)]
    [InlineData(180, 9)]
    [InlineData(90, 2)]
    public void A_number_at_a_right_angle_is_not_divided_in_a_cell_that_wraps(int rotation, int width)
    {
        for (double heightPt = 12.0; heightPt < 60.0; heightPt += 0.75)
        {
            Report(
                Of([RowOfHeight(1, heightPt, Number("A1", 1234567))], columns: [TestSheets.ColumnsOfWidth(1, 1, width)]),
                Table(Leaning(rotation, wraps: true), numberFormats: null))
                .Feature(Features.F_LAY_Wrap, FeatureStatus.Approximated).ShouldBeNull($"a row of {heightPt} pt");
        }

        // A row that fits itself grows to the number.
        CompatibilityReport report = Report(
            Of([PlainRow(1, Number("A1", 1234567))], columns: [TestSheets.ColumnsOfWidth(1, 1, width)]),
            Table(Leaning(rotation, wraps: true), numberFormats: null));

        report.Feature(Features.F_LAY_Wrap, FeatureStatus.Approximated).ShouldBeNull();
        report.Feature(Features.F_NUM_HashFill, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Theory]
    [InlineData(90, HorizontalAlignment.Justify, VerticalAlignment.Bottom)]
    [InlineData(90, HorizontalAlignment.Distributed, VerticalAlignment.Bottom)]
    [InlineData(180, HorizontalAlignment.General, VerticalAlignment.Justify)]
    [InlineData(45, HorizontalAlignment.General, VerticalAlignment.Distributed)]
    public void Justified_and_distributed_a_turned_text_is_divided_like_one_that_wraps(int rotation, HorizontalAlignment horizontal, VerticalAlignment vertical)
    {
        CellFormat stated = Xf() with
        {
            Alignment = CellAlignment.Default with { TextRotation = rotation, Horizontal = horizontal, Vertical = vertical },
        };
        ColumnSpan[] columns = [TestSheets.ColumnsOfWidth(1, 1, 9)];

        Divided(PlainRow(1, TestSheets.Text("A1", "Comments"))).ShouldBeTrue();
        Divided(RowOfHeight(1, 24.0, TestSheets.Text("A1", "Comments"))).ShouldBeTrue();
        Divided(RowOfHeight(1, 100.0, TestSheets.Text("A1", "Comments"))).ShouldBeFalse();
        High("Comments\nComments").ShouldBeLessThan(1.5 * High("Comments"), "a line feed ends a line");

        bool Divided(Row row) => IsDivided(Of([row], columns: columns), stated);

        double High(string text) => CellOps.Bounds(
            [.. Ops(Of([RowOfHeight(1, 100.0, TestSheets.Text("A1", text))], columns: columns), Table(stated, numberFormats: null)).OfType<IrFillPathOp>()]).H;
    }

    /// <summary>How long the first cell's turned text is along its row, which fits itself.</summary>
    private static double Along(int rotation, int width, params Cell[] cells) => Along(rotation, width, storedPt: null, cells);

    private static double Along(int rotation, int width, double? storedPt, params Cell[] cells) => CellOps.Bounds(
        [
            .. Ops(
                Of([PlainRow(1, cells) with { HeightPt = storedPt }], columns: [TestSheets.ColumnsOfWidth(1, 2, width)]),
                Styles([Leaning(rotation, wraps: true), Leaning(rotation, wraps: false)])).OfType<IrFillPathOp>().Take(1),
        ]).H;

    private static CellFormat Leaning(int rotation, bool wraps) =>
        Xf() with { Alignment = CellAlignment.Default with { TextRotation = rotation, WrapText = wraps } };

    /// <summary>A turned heading in the second of three rows, which is higher than the heading is long by a stated amount.</summary>
    private static Sheet HeadingBetween(int rotation, VerticalAlignment vertical, double sparePt, out double topPt, out double heightPt)
    {
        const string Words = "Customer number";
        heightPt = Advance(TestSheets.Text("A1", Words), Xf()) + sparePt;
        Sheet sheet = Of(
            [
                RowOfHeight(1, 20.0, TestSheets.Text("A1", "o")),
                RowOfHeight(2, heightPt, TestSheets.Text("A2", Words, style: 1)),
                RowOfHeight(3, 20.0, TestSheets.Text("A3", "o")),
            ],
            columns: [TestSheets.ColumnsOfWidth(1, 2, 9)]);
        topPt = Ops(sheet, Heading(rotation, vertical)).OfType<IrClipRectOp>().First().Rect.Y + 20.0;
        return sheet;
    }

    private static StyleTable Heading(int rotation, VerticalAlignment vertical) => Styles(
        [Xf(), Xf() with { Alignment = CellAlignment.Default with { TextRotation = rotation, Vertical = vertical } }]);

    [Theory]
    [InlineData(90, 50, VerticalAlignment.Bottom, 48.8)]
    [InlineData(90, 50, VerticalAlignment.Center, 46.8)]
    [InlineData(90, 50, VerticalAlignment.Top, 44.6)]
    [InlineData(90, 38, VerticalAlignment.Top, 32.6)]
    [InlineData(90, 66, VerticalAlignment.Top, 63.4)]
    [InlineData(45, 50, VerticalAlignment.Bottom, 47.8)]
    [InlineData(45, 50, VerticalAlignment.Center, 52.4)]
    [InlineData(45, 50, VerticalAlignment.Top, 57.1)]
    [InlineData(180, 50, VerticalAlignment.Bottom, 6.4)]
    [InlineData(180, 50, VerticalAlignment.Center, 4.3)]
    [InlineData(180, 50, VerticalAlignment.Top, 2.1)]
    public void A_turned_text_that_is_too_long_for_its_row_begins_where_Excel_begins_it(
        int rotation, double heightPt, VerticalAlignment vertical, double startsAtPt)
    {
        // Its first letter in Excel's print, from the top of the row. As many letters as have room stand where the
        // alignment says, and the others follow them over the edge.
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = rotation, Vertical = vertical } };
        Sheet sheet = Of(
            [RowOfHeight(1, heightPt, TestSheets.Text("A1", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmno"))],
            columns: [TestSheets.ColumnsOfWidth(1, 1, 24)]);

        IReadOnlyList<IrOp> ops = Ops(sheet, Table(format, numberFormats: null));
        IrRect drawn = CellOps.Bounds([.. ops.OfType<IrFillPathOp>()]);
        double rowTopPt = ops.OfType<IrClipRectOp>().First().Rect.Y;

        ((rotation > 90 ? drawn.Y : drawn.Y + drawn.H) - rowTopPt).ShouldBe(startsAtPt, 2.5);
    }

    [Theory]
    [InlineData(45, 29.7)]
    [InlineData(52, 22.4)]
    [InlineData(66, 5.4)]
    public void A_text_that_is_slanted_downwards_and_too_long_for_its_row_begins_where_Excel_begins_it(double heightPt, double startsAtPt)
    {
        // Its first letter in Excel's print, from the left edge of the column: the letters that have room end at the right.
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = 135, Vertical = VerticalAlignment.Top } };
        Sheet sheet = Of(
            [RowOfHeight(1, heightPt, TestSheets.Text("A1", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmno"))],
            columns: [TestSheets.ColumnsOfWidth(1, 1, 14)]);

        IReadOnlyList<IrOp> ops = Ops(sheet, Table(format, numberFormats: null));

        (CellOps.Bounds([.. ops.OfType<IrFillPathOp>()]).X - ops.OfType<IrClipRectOp>().First().Rect.X).ShouldBe(startsAtPt, 2.5);
    }

    [Theory]
    [InlineData(VerticalAlignment.Bottom, 1.0)]
    [InlineData(VerticalAlignment.Center, 0.5)]
    [InlineData(VerticalAlignment.Top, 0.0)]
    public void A_short_line_beside_one_that_is_too_long_for_its_row_stays_where_the_alignment_puts_it(VerticalAlignment vertical, double share)
    {
        // The first line of two; that the second one is too long moves it by nothing.
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = 90, WrapText = true, Vertical = vertical } };
        Sheet sheet = Of(
            [RowOfHeight(1, 60.0, TestSheets.Text("A1", "HHH\nABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmno"))],
            columns: [TestSheets.ColumnsOfWidth(1, 1, 24)]);

        IReadOnlyList<IrOp> ops = Ops(sheet, Table(format, numberFormats: null));

        IrRect first = CellOps.Bounds([ops.OfType<IrFillPathOp>().First()]);
        IrRect cell = ops.OfType<IrClipRectOp>().First().Rect;
        (first.Y + (first.H * share)).ShouldBe(cell.Y + (60.0 * share), 3.5);
    }

    [Fact]
    public void A_slanted_text_of_two_lines_centred_over_no_other_column_stands_as_a_centred_one()
    {
        Sheet sheet = Of(
            [RowOfHeight(1, 60.0, TestSheets.Text("A1", "HHH\nABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmno"))],
            columns: [TestSheets.ColumnsOfWidth(1, 1, 60)]);

        IrRect First(HorizontalAlignment horizontal) => CellOps.Bounds([Ops(
            sheet,
            Table(Xf() with { Alignment = CellAlignment.Default with { TextRotation = 45, WrapText = true, Horizontal = horizontal } }, numberFormats: null))
            .OfType<IrFillPathOp>().First()]);

        First(HorizontalAlignment.CenterContinuous).X.ShouldBe(First(HorizontalAlignment.Center).X, 0.01);
    }

    [Theory]
    [InlineData(90, 20)]
    [InlineData(90, 60)]
    [InlineData(180, 60)]
    [InlineData(45, 60)]
    [InlineData(165, 60)]
    public void An_accounting_underline_of_a_turned_text_is_as_long_as_the_text(int rotation, int width)
    {
        // However wide the column is: at a right angle the line runs along the row, and would go on through the rows above. The
        // indent is at the side.
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = rotation, Indent = IndentUnits } };
        Sheet sheet = Of([RowOfHeight(1, 60.0, TestSheets.Text("A1", "heading"))], columns: [TestSheets.ColumnsOfWidth(1, 1, width)]);

        IrRect accounting = Line(UnderlineKind.SingleAccounting);
        IrRect usual = Line(UnderlineKind.Single);

        // It is a fifth of a point thinner than the usual one, and lies where the letters of the font end, two points further
        // from the right edge (its room).
        accounting.W.ShouldBe(usual.W, 0.4);
        accounting.H.ShouldBe(usual.H, 0.4);
        accounting.X.ShouldBe(usual.X, 4.5);
        accounting.Y.ShouldBe(usual.Y, 3.5);

        IrRect Line(UnderlineKind kind)
        {
            List<IrFillPathOp> drawn = [.. Ops(sheet, Decorated(format, kind)).OfType<IrFillPathOp>()];
            drawn.Count.ShouldBe(2, "the letters and the line");
            return CellOps.Bounds([drawn[1]]);
        }
    }

    [Fact]
    public void A_turned_fill_in_a_range_of_many_rows_is_as_long_as_the_range_or_as_a_format_makes_a_value()
    {
        // No value that a format writes has more than 255 characters: thirty thousand rows do not make a million dashes.
        var codes = new Dictionary<int, string> { [SkipFormatId] = "*-0" };
        CellFormat format = Xf(numberFormatId: SkipFormatId) with { Alignment = CellAlignment.Default with { TextRotation = 90, Vertical = VerticalAlignment.Top } };

        Sheet sheet = Of([PlainRow(1, Number("A1", 1))], format: SheetFormat.Unspecified with { DefaultRowHeightPt = 15.0 }) with
        {
            Merges = [Range("A1", "A30000")],
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = 50 }),
        };
        var report = new ReportBuilder(LayoutEngineRun.Messages);

        StyleTable styles = Table(format, codes);
        using var text = TextStage.Create(report);

        IReadOnlyList<IrPage> pages = new LayoutEngine(Inputs(styles, text)).Layout(Workbook(sheet), LayoutEngineRun.Options, report).Ir.Pages;

        CellOps.Bounds([.. pages[0].Ops.OfType<IrFillPathOp>()]).H.ShouldBeInRange(400.0, 460.0);
        pages[1].Ops.OfType<IrFillPathOp>().ShouldBeEmpty();
        LayoutReport.Seal(report).Feature(Features.F_NUM_FillSkip, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Theory]
    [InlineData(VerticalAlignment.Top, 1)]
    [InlineData(VerticalAlignment.Center, 0)]
    [InlineData(VerticalAlignment.Bottom, -1)]
    public void An_indent_moves_stacked_text_along_its_letters(VerticalAlignment vertical, int direction)
    {
        // Measured, with a text, a number and TRUE, and under each horizontal alignment.
        foreach (HorizontalAlignment horizontal in (HorizontalAlignment[])[HorizontalAlignment.General, HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right])
        {
            IrTextOp First(int indent) => Ops(TestSheets.Text("A1", IndentProbe), Xf() with
            {
                Alignment = CellAlignment.Default with
                {
                    Horizontal = horizontal,
                    Vertical = vertical,
                    Indent = indent,
                    TextRotation = CellAlignment.StackedRotation,
                },
            }).OfType<IrTextOp>().First();

            First(IndentUnits).XPt.ShouldBe(First(indent: 0).XPt, 1e-9);
            (First(IndentUnits).YBaselinePt - First(indent: 0).YBaselinePt)
                .ShouldBe(direction * IndentUnits * 3 * 21 * PrintedGrid.PrinterPixelPt, 1e-9, horizontal.ToString());
        }
    }

    [Fact]
    public void A_centred_value_is_as_Excel_prints_it_where_the_indent_does_nothing()
    {
        // No indent, one that Excel keeps as 0, a turned value, and hashes: nothing to report.
        CellFormat centred = Indented(HorizontalAlignment.Center, IndentUnits);
        CellFormat turned = centred with { Alignment = centred.Alignment with { TextRotation = 90 } };

        Status(TestSheets.Text("A1", IndentProbe), Indented(HorizontalAlignment.Center, 0), Features.F_LAY_Indent).ShouldBeNull();
        Status(TestSheets.Text("A1", IndentProbe), Indented(HorizontalAlignment.Center, 256), Features.F_LAY_Indent).ShouldBeNull();
        Status(TestSheets.Text("A1", IndentProbe), turned, Features.F_LAY_Indent).ShouldBeNull();
        Status(TestSheets.Text("A1", IndentProbe), turned with { Alignment = turned.Alignment with { Horizontal = HorizontalAlignment.Fill } }, Features.F_LAY_Indent)
            .ShouldBe(FeatureStatus.Approximated, "Excel moves this one");
        Status(
            TestSheets.Text("A1", IndentProbe),
            centred with { Alignment = centred.Alignment with { Horizontal = HorizontalAlignment.Fill, TextRotation = CellAlignment.StackedRotation } },
            Features.F_LAY_Indent)
            .ShouldBe(FeatureStatus.Rendered, "along its letters, as here");
        Status(new Cell(Ref("A1"), new ModelValue.Boolean(true), XfIndex: 0, Formula: null), centred, Features.F_LAY_Indent).ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void A_slanted_number_is_printed_in_full_however_far_its_indent_moves_it(int indent)
    {
        // 77 points of column, 60 of them indent: Excel prints the digits on over the cell beside it.
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = 45, Indent = indent } };
        Sheet sheet = Of([RowOfHeight(1, 150.0, Number("A1", 1234), TestSheets.Text("B1", "x"))], columns: [TestSheets.ColumnsOfWidth(1, 2, 14)]);

        Status(Report(sheet, Table(format, numberFormats: null)), Features.F_NUM_HashFill).ShouldBeNull();
        IReadOnlyList<IrOp> ops = Ops(sheet, Table(format, numberFormats: null));
        ops.OfType<IrClipRectOp>().ShouldHaveSingleItem("the page's own, and none for the cell");
        CellOps.Bounds([ops.OfType<IrFillPathOp>().First()]).W.ShouldBeInRange(18.0, 30.0);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(75)]
    [InlineData(180)]
    public void A_turned_number_without_room_in_its_row_is_hashed_also_in_a_cell_that_wraps(int rotation)
    {
        // Excel divides text only: of 1234567890 in a row of 30 points it prints four hashes, and never a part of the digits.
        IrRect Drawn(bool wraps)
        {
            CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = rotation, WrapText = wraps } };
            Sheet sheet = Of([RowOfHeight(1, 30.0, Number("A1", 1234567890))], columns: [TestSheets.ColumnsOfWidth(1, 1, 14)]);
            Status(Report(sheet, Table(format, numberFormats: null)), Features.F_LAY_Wrap).ShouldBeNull();
            return CellOps.Bounds([.. Ops(sheet, Table(format, numberFormats: null)).OfType<IrFillPathOp>()]);
        }

        Drawn(wraps: true).ShouldBe(Drawn(wraps: false));
        Drawn(wraps: true).H.ShouldBeLessThan(30.0);
    }

    [Fact]
    public void Rich_runs_keep_their_own_font_only_where_the_display_is_exactly_their_characters()
    {
        // FS-02 §12 rule 3: the engine renders the concatenated characters, and layout re-applies the
        // runs when the display is exactly that text. A `sz` on the second run is the half of the
        // re-application a text op records without any decoration — FS-06 §8's underline and strike
        // are a sibling's and are deliberately not in play here.
        Cell cell = Runs(
            ("ab", null),
            ("cd", new RunProperties(null, BigSizePt, null, null, null, null, null, null, null)));

        IReadOnlyList<IrTextOp> reapplied = [.. Ops(cell, Xf()).OfType<IrTextOp>()];

        string.Concat(reapplied.Select(static op => op.Unicode)).ShouldBe("abcd");
        reapplied.Select(static op => op.SizePt).Distinct().Order().ShouldBe([LayoutEngineRun.NormalSizePt, BigSizePt]);

        // The other arm of rule 3's condition, which is what makes the first a rule rather than a
        // habit: a code that puts a literal beside the `@` makes the display something other than the
        // runs' characters, and the whole cell demotes to the cell font. Same runs, same stated size.
        IReadOnlyList<IrTextOp> demoted =
        [
            .. Ops(
                cell,
                Xf(numberFormatId: LiteralTextFormatId),
                numberFormats: new Dictionary<int, string> { [LiteralTextFormatId] = LiteralTextCode })
                .OfType<IrTextOp>(),
        ];

        string.Concat(demoted.Select(static op => op.Unicode)).ShouldBe("<abcd");
        demoted.Select(static op => op.SizePt).Distinct().ShouldHaveSingleItem().ShouldBe(LayoutEngineRun.NormalSizePt);
    }

    [Fact]
    public void A_skip_moves_the_pen_by_its_subjects_advance_and_is_part_of_the_block_it_is_in()
    {
        // FS-02 §17 "Skip": `_x` advances the pen by the width of `x` and draws nothing. Both halves
        // of that sentence reach the page, and each is visible at a different edge of the box — the
        // pen it moves shows on a `left` cell, and the width it contributes to the block §8.2 places
        // shows on a `right` one, where a skip counted at nothing would push the digit past the box.
        //
        // Each arm is a pair against the same code without the skip, because a page op's `x` carries
        // §5's margin and §6.5's centering as well as §8.2's placement, and the difference between
        // two cells of one page is the only part of it §8 owns. The skip is put on the side of the
        // digit the arm's alignment measures from, because a skip on the far side is invisible: a
        // leading skip in a `right` block is absorbed by the same block moving left, and the two
        // pages then agree whether or not either half of the rule is implemented.
        var leading = new Dictionary<int, string> { [SkipFormatId] = "_" + SkipSubject + "0" };
        var trailing = new Dictionary<int, string> { [SkipFormatId] = "0_" + SkipSubject };
        var plain = new Dictionary<int, string> { [SkipFormatId] = "0" };
        double subject = Advance(TestSheets.Text("A1", SkipSubject.ToString()), Xf());

        // Not vacuous: a skip over a zero-advance character would satisfy both arms by drawing the
        // same page as no skip at all.
        subject.ShouldBeGreaterThan(0.0);

        IrTextOp left = Skipped(HorizontalAlignment.Left, leading);
        IrTextOp leftPlain = Skipped(HorizontalAlignment.Left, plain);
        IrTextOp right = Skipped(HorizontalAlignment.Right, trailing);
        IrTextOp rightPlain = Skipped(HorizontalAlignment.Right, plain);

        // The skip draws nothing: all four cells put the same one digit on the page.
        new[] { left, leftPlain, right, rightPlain }
            .Select(static op => op.Unicode)
            .ShouldAllBe(static drawn => drawn == "7");

        // §8.2's `left` row starts the block at the inner edge, and the leading skip is the first
        // thing in it — so the digit begins one subject's advance further right than it does without
        // one. This is the pen half of §17's sentence.
        (left.XPt - leftPlain.XPt).ShouldBe(subject, LayoutConstants.Eps);

        // §8.2's `right` row measures from the right inner edge, so a trailing skip holds the digit
        // one subject's advance off it. This is the width half: the skip is inside the block width
        // the row subtracts, though it puts no glyph there.
        (Right(rightPlain) - Right(right)).ShouldBe(subject, LayoutConstants.Eps);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left, false)]
    [InlineData(HorizontalAlignment.Left, true)]
    [InlineData(HorizontalAlignment.Right, true)]
    [InlineData(HorizontalAlignment.Justify, false)]
    public void A_skip_between_two_words_is_one_blank_where_the_cell_divides_its_text(HorizontalAlignment horizontal, bool wraps)
    {
        // FS-03 §8.1, measured: on one level line a skip is as wide as its character, in a cell that divides its text it is
        // a blank like any other, and the two words are one text.
        IReadOnlyDictionary<int, string> code = new Dictionary<int, string> { [SkipFormatId] = "\"i\"_" + SkipSubject + "\"l\"" };
        IReadOnlyList<IrTextOp> ops =
        [
            .. Ops(
                Number("A1", 7.0),
                Xf(numberFormatId: SkipFormatId) with
                {
                    Alignment = CellAlignment.Default with { Horizontal = horizontal, WrapText = wraps },
                },
                numberFormats: code)
                .OfType<IrTextOp>(),
        ];

        bool divides = wraps || horizontal == HorizontalAlignment.Justify;
        ops.Select(static op => op.Unicode).ShouldBe(divides ? ["i l"] : ["i", "l"]);
        if (!divides)
        {
            double subject = Advance(TestSheets.Text("A1", SkipSubject.ToString()), Xf());
            (ops[1].XPt - Right(ops[0])).ShouldBe(subject, LayoutConstants.Eps);
        }
    }

    [Fact]
    public void A_skip_in_a_cell_that_wraps_is_a_blank_and_belongs_to_its_own_line()
    {
        // §8.5: there Excel has a blank in the place of every skip, whatever the skip names, and a blank at the end of a
        // line hangs over the edge (measured, RE-1966). The code puts one before each text and one behind it, and the
        // text carries the break: the first line begins a blank further right than the second, and both end at the margin.
        var code = new Dictionary<int, string> { [SkipFormatId] = $"_{SkipSubject}@_{SkipSubject}" };
        double blank = Advance(TestSheets.Text("A1", "a b"), Xf()) - Advance(TestSheets.Text("A1", "ab"), Xf());

        blank.ShouldBeGreaterThan(0.0);
        blank.ShouldBeLessThan(Advance(TestSheets.Text("A1", SkipSubject.ToString()), Xf()));

        IReadOnlyList<IrTextOp> left = Divided(HorizontalAlignment.Left);
        IReadOnlyList<IrTextOp> right = Divided(HorizontalAlignment.Right);

        left.Select(static op => op.Unicode).ShouldBe([" a", "b "]);
        left[0].Glyphs[0].AdvPt.ShouldBe(blank, LayoutConstants.Eps);
        left[0].XPt.ShouldBe(left[1].XPt, LayoutConstants.Eps);
        VisibleRight(right[0]).ShouldBe(VisibleRight(right[1]), LayoutConstants.Eps);

        IReadOnlyList<IrTextOp> Divided(HorizontalAlignment horizontal) =>
        [
            .. Ops(
                TestSheets.Text("A1", "a\nb"),
                Xf(numberFormatId: SkipFormatId) with
                {
                    Alignment = CellAlignment.Default with { Horizontal = horizontal, WrapText = true },
                },
                numberFormats: code)
                .OfType<IrTextOp>(),
        ];
    }

    [Fact]
    public void A_display_with_a_skip_is_divided_like_the_same_text_with_a_blank()
    {
        // FS-02 §1 makes a display a SEQUENCE of segments, and in a cell that wraps Excel divides it as one text with a
        // blank in the place of the skip (measured, RE-1966): no line of it is longer than the box because of a seam.
        IReadOnlyList<(double Left, double Right)> lines = WrappedLines(DividedByASkip);
        double innerLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt;

        lines.Count.ShouldBeGreaterThan(2, "the text does not fit one line of this column");
        lines.ShouldBe(WrappedLines(DividedByABlank));
        foreach ((double left, double right) in lines)
        {
            left.ShouldBeGreaterThanOrEqualTo(innerLeft - LayoutConstants.Eps);
            right.ShouldBeLessThanOrEqualTo(innerLeft + NarrowInnerWidth + LayoutConstants.Eps);
        }

        // Nothing is owed to the compat report but the wrap itself (FS-00 §3 R2).
        CompatibilityReport report = Report(
            TestSheets.Text("A1", "7"),
            Xf(numberFormatId: SkipFormatId) with { Alignment = CellAlignment.Default with { WrapText = true } },
            codes: DividedByASkip);

        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(report).ShouldBeEmpty();
    }

    [Fact]
    public void A_wrapped_display_that_opens_with_a_skip_gets_no_empty_line_in_front_of_it()
    {
        // One word that is longer than the line, behind a blank: the blank takes no line of its own.
        var leading = new Dictionary<int, string> { [SkipFormatId] = "_" + SkipSubject + "\"elephantine\"@" };
        var plain = new Dictionary<int, string> { [SkipFormatId] = "\"elephantine\"@" };

        Advance(TestSheets.Text("A1", "elephantine"), Xf()).ShouldBeGreaterThan(NarrowInnerWidth);

        CellFormat top = Xf(numberFormatId: SkipFormatId) with
        {
            Alignment = CellAlignment.Default with { WrapText = true, Vertical = VerticalAlignment.Top },
        };

        FirstBaseline(top, leading).ShouldBe(FirstBaseline(top, plain), LayoutConstants.Eps);
    }

    [Fact]
    public void A_dictionary_script_run_no_line_could_hold_is_approximated_for_F_TXT_linebreak()
    {
        // FS-03 §8.5's closing paragraph, second arm — and the cell the entry exists for. UAX #14
        // gives Thai class SA and leaves its breaking to a dictionary; this engine has none, so LB1's
        // stated default applies and the whole run comes back as ONE break-unit. Step 2 then places
        // it alone and lets it overflow, where Excel — which ships a dictionary — very likely wraps.
        //
        // NEEDED, not took: nothing here was broken, and a trigger asking whether a soft break was
        // TAKEN would pass in silence over the one cell the entry exists for.
        LineBreaker.Segment(DictionaryRun).Count.ShouldBe(1, "the run offers no interior opportunity");
        Advance(TestSheets.Text("A1", DictionaryRun), Xf()).ShouldBeGreaterThan(NarrowInnerWidth);

        CompatibilityReport report = Report(TestSheets.Text("A1", DictionaryRun), Wrapped());
        FeatureEntry entry = Occurrence(report, Features.F_TXT_Linebreak);

        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldBe(CellContentLayout.DictionaryScriptDetail([ThaiScript]));
        entry.Detail.ShouldNotBeNull().ShouldContain(ThaiScript);
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe("A1");

        // No warning code beside it: FS-00 §8 closes the W5xxx set that would own this one and FS-03
        // §16 has no row for it, so FS-00 §15 rule 2 bans inventing one.
        LayoutCodes(report).ShouldBeEmpty();

        // And F-LAY-wrap is untouched. Step 2 SAYS to place a lone unit alone and let it overflow, so
        // §8.5's own faithfulness is not in question — what is approximated is the breaking, which is
        // FS-06 §12's deviation recorded at its point of use.
        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
    }

    [Fact]
    public void A_dictionary_script_cell_the_fill_did_divide_is_approximated_too()
    {
        // The first arm. These words fit their column and the fill breaks between them, so nothing
        // overflows and the page looks right — but the division is only at the spaces, because no
        // opportunity exists inside a Thai word. Excel would break inside them.
        //
        // This is why the trigger is not "a line overflowed": a Thai cell can wrap perfectly tidily
        // and still be divided in the wrong places.
        LineBreaker.Segment(DictionaryWords).Count.ShouldBe(3, "one unit per space-separated word");

        IReadOnlyList<(double Left, double Right)> lines = WrappedText(DictionaryWords);
        lines.Count.ShouldBeGreaterThan(1, "the fill divided the cell");
        foreach ((double left, double right) in lines)
        {
            (right - left).ShouldBeLessThanOrEqualTo(NarrowInnerWidth + LayoutConstants.Eps);
        }

        CompatibilityReport report = Report(TestSheets.Text("A1", DictionaryWords), Wrapped());

        Occurrence(report, Features.F_TXT_Linebreak).Status.ShouldBe(FeatureStatus.Approximated);
        LayoutCodes(report).ShouldBeEmpty();
    }

    [Fact]
    public void A_dictionary_script_cell_that_fitted_its_column_owes_nothing()
    {
        // The other side of "needed". §8.5 is explicit: "a cell whose every segment fits on one line
        // took none and needed none, and reports nothing". This cell holds the same script as the two
        // above and was rendered faithfully — every character is where a dictionary would have put
        // it, because no line had to be divided at all.
        Advance(TestSheets.Text("A1", DictionaryShort), Xf()).ShouldBeLessThan(NarrowInnerWidth);
        LineBreaker.DictionaryScripts(DictionaryShort).ShouldBe([ThaiScript]);

        Status(Report(TestSheets.Text("A1", DictionaryShort), Wrapped()), Features.F_TXT_Linebreak)
            .ShouldBeNull();
    }

    [Fact]
    public void A_cell_that_does_not_wrap_reaches_no_step_2_and_so_owes_nothing()
    {
        // The trigger is step 2's, and step 2 runs only where §8.5's own trigger fired. An unwrapped
        // cell is divided by nothing, so it neither took a break nor needed one — it spills or is
        // clipped by rules §8.8 and §8.10 own, and what a dictionary would have done to it never
        // arose. The same characters WITH the flag set are the first test above.
        Advance(TestSheets.Text("A1", DictionaryRun), Xf()).ShouldBeGreaterThan(NarrowInnerWidth);

        Status(Report(TestSheets.Text("A1", DictionaryRun), Xf()), Features.F_TXT_Linebreak)
            .ShouldBeNull();
    }

    [Fact]
    public void An_ordinary_wrapped_cell_records_nothing_however_far_it_overflows()
    {
        // The ordinary case, and the half of the predicate that keeps this entry off every wrapped
        // cell of every workbook: LineBreaker.DictionaryScripts is empty for text this engine breaks
        // correctly. Both arms are exercised — a word no line can hold, and a cell the fill divided —
        // so this is the control for BOTH of the two tests above and not for one of them.
        foreach (string latin in new[] { "elephantine", "a b c ab cd ef" })
        {
            LineBreaker.DictionaryScripts(latin).ShouldBeEmpty();

            CompatibilityReport report = Report(TestSheets.Text("A1", latin), Wrapped());
            Status(report, Features.F_TXT_Linebreak).ShouldBeNull();
            Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
        }
    }

    [Fact]
    public void The_detail_names_every_dictionary_script_the_cell_carries_in_first_appearance_order()
    {
        // A cell holding two of them is ordinary in a glossary, and a detail naming one would be true
        // and incomplete. The order is the text's and not an alphabetical one — so the pair is asked
        // in BOTH orders, which is the only way to tell "first appearance" from "sorted": Khmer sorts
        // before Thai, so a Thai-first row alone would pass a sorted implementation by accident.
        foreach ((string text, string[] expected) in new[]
        {
            (DictionaryRun + " " + KhmerRun, new[] { ThaiScript, KhmerScript }),
            (KhmerRun + " " + DictionaryRun, new[] { KhmerScript, ThaiScript }),
        })
        {
            FeatureEntry entry = Occurrence(
                Report(TestSheets.Text("A1", text), Wrapped()),
                Features.F_TXT_Linebreak);

            entry.Status.ShouldBe(FeatureStatus.Approximated);
            entry.Detail.ShouldBe(CellContentLayout.DictionaryScriptDetail(expected));
            entry.Detail.ShouldNotBeNull().ShouldContain(string.Join(", ", expected));
        }
    }

    /// <summary>
    /// The entry says of a script what Excel does with it: Thai, Lao and Khmer it divides between two words; Burmese, Tai Le
    /// and New Tai Lue it cuts where the line is full, as here, so nothing is owed; the other three were not asked.
    /// </summary>
    /// <param name="letters">One letter of each script the cell holds.</param>
    /// <param name="divided">What the entry says Excel divides between two words.</param>
    /// <param name="unmeasured">What the entry says nobody has asked Excel about.</param>
    [Theory]
    [InlineData("\u0E01", "Thai", null)]
    [InlineData("\u0E81", "Lao", null)]
    [InlineData("\u1780", "Khmer", null)]
    [InlineData("\u1000", null, null)]
    [InlineData("\u1950", null, null)]
    [InlineData("\u1980", null, null)]
    [InlineData("\u1A20", null, "Tai_Tham")]
    [InlineData("\uAA80", null, "Tai_Viet")]
    [InlineData("\U00011700", null, "Ahom")]
    [InlineData("\u1000 \u0E01", "Thai", null)]
    [InlineData("\u1A20 \u0E01", "Thai", "Tai_Tham")]
    public void The_entry_of_a_dictionary_script_says_what_Excel_does_with_it(string letters, string? divided, string? unmeasured)
    {
        string text = string.Join(' ', letters.Split(' ').Select(static letter => string.Concat(Enumerable.Repeat(letter, 12))));
        WrappedText(text).Count.ShouldBeGreaterThan(1, "a line had to be divided");

        FeatureEntry? entry = Report(TestSheets.Text("A1", text), Wrapped()).Feature(Features.F_TXT_Linebreak, FeatureStatus.Approximated);

        (entry is null).ShouldBe(divided is null && unmeasured is null);
        string detail = entry?.Detail ?? string.Empty;
        detail.Contains("between two words", StringComparison.Ordinal).ShouldBe(divided is not null);
        detail.Contains($"a line of {divided} between two words", StringComparison.Ordinal).ShouldBe(divided is not null);
        detail.Contains("not measured", StringComparison.Ordinal).ShouldBe(unmeasured is not null);
        detail.Contains($"a line of {unmeasured} is not measured", StringComparison.Ordinal).ShouldBe(unmeasured is not null);
        detail.ShouldNotContain("Myanmar");
    }

    [Fact]
    public void A_dictionary_script_cell_divided_only_by_a_hard_break_owes_nothing()
    {
        // Step 1 is not step 2, and the trigger names step 2. This cell's halves each fit their line,
        // so it was divided by a character the workbook stores rather than by a fill that chose — the
        // same division an unwrapped cell gets under §8.5's closing OPEN-7 sentence — and the
        // dictionary never came into it. This is the cell a `LineCount > 1` trigger would report and
        // the division's own flag does not.
        string text = DictionaryShort + HardBreak + DictionaryShort;

        WrappedText(text).Count.ShouldBe(2, "step 1 divided it and step 2 did not");

        Status(Report(TestSheets.Text("A1", text), Wrapped()), Features.F_TXT_Linebreak).ShouldBeNull();
    }

    [Fact]
    public void The_conjunction_is_the_cells_and_not_the_broken_lines_so_a_passenger_script_reports()
    {
        // FS-03 §8.5's closing paragraph puts BOTH halves of its trigger on the cell: "a cell that
        // needed a soft break … and whose text carries an `SA`-derived character". Not the line, and
        // not the unit — the cell. This is that reading, over the one shape that can tell it apart
        // from a narrower one.
        //
        // The latin is what forced the break; the Thai word is a passenger that fitted its line whole
        // and was placed exactly where a dictionary would have left it. The cell still records,
        // because the engine cannot say the division it chose is the one a dictionary would have —
        // and FS-00 §3 R2 has it report rather than decide that for itself.
        //
        // Every other test on this entry asks a cell whose dictionary run is ITSELF what broke or
        // overflowed, so an implementation asking `DictionaryScripts` of only the lines step 2 chose,
        // or of only the unit that spilled, passes all of them. This is the one that fails it.
        string text = "ab cd " + DictionaryShort;

        IReadOnlyList<string> lines = WrappedLinesOf(text);
        lines.Count.ShouldBeGreaterThan(1, "the latin forced step 2 to divide the cell");
        lines.ShouldContain(DictionaryShort, "the Thai word was placed whole, on a line of its own");

        // And nothing overflowed, so the OTHER arm never fired: what is reported here is arm (i)
        // alone, taken over a break the dictionary script had no part in.
        foreach ((double left, double right) in WrappedText(text))
        {
            (right - left).ShouldBeLessThanOrEqualTo(NarrowInnerWidth + LayoutConstants.Eps);
        }

        CompatibilityReport report = Report(TestSheets.Text("A1", text), Wrapped());
        FeatureEntry entry = Occurrence(report, Features.F_TXT_Linebreak);

        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldBe(CellContentLayout.DictionaryScriptDetail([ThaiScript]));
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe("A1");
        LayoutCodes(report).ShouldBeEmpty();
    }

    [Fact]
    public void The_aggregate_keeps_every_cell_and_takes_its_detail_from_the_first_of_them()
    {
        // What a reader of the report actually gets when a workbook holds more than one such cell,
        // and the fact DictionaryScriptDetail's own remarks assert about FS-09 §6: ONE aggregate,
        // every location on it, and the detail of the FIRST cell only. So the detail is not a summary
        // of the conversion — a Khmer cell is in the count and in the locations while the sentence
        // beside them says Thai — and it is the occurrence list, not the detail, that says which
        // cells there were.
        //
        // Two cells rather than one: the single-cell test above pins that a cell carrying two scripts
        // names both, which is a different claim and cannot see this one.
        string khmer = KhmerRun + KhmerRun;

        Sheet sheet = Of(
            [PlainRow(1, TestSheets.Text("A1", DictionaryRun)), PlainRow(3, TestSheets.Text("A3", khmer))],
            columns: [Narrow(1, 1)]);

        Advance(TestSheets.Text("A1", khmer), Xf()).ShouldBeGreaterThan(NarrowInnerWidth);
        LineBreaker.DictionaryScripts(khmer).ShouldBe([KhmerScript]);

        CompatibilityReport report = Report(sheet, Wrapped());
        FeatureEntry entry = Occurrence(report, Features.F_TXT_Linebreak);

        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Ref).ShouldBe(["A1", "A3"]);

        entry.Detail.ShouldBe(CellContentLayout.DictionaryScriptDetail([ThaiScript]));
        entry.Detail.ShouldNotBeNull().ShouldNotContain(KhmerScript);
    }

    /// <summary>
    /// §8.4's indent and §8.7's search spend one quantity, at both edges §8.4 admits.
    /// </summary>
    /// <remarks>
    /// The shape the skip defect came in, one rule over: §8.4 says an indent "reduces wIn for
    /// wrapping and shrink-to-fit purposes", so §8.7 searches against <c>wIn − indent</c> while §8.2
    /// draws the block from an edge that same indent moved. A search that sized the text to the whole
    /// box while the page drew it inside the indented one would push an indent's worth of glyphs out
    /// of the cell, and <see cref="ShrinkFitResult.Fits"/> — asked of the search's own width — would
    /// still say the block fitted, so no <b>W3011</b> would be raised and <c>F-LAY-shrink</c> would
    /// be reported <c>rendered</c>. Both indentable edges are run, because the overflow falls on a
    /// different side of each: <c>left</c> starts at the inner edge plus the indent and would run off
    /// the right, <c>right</c> ends at the inner edge minus it and would run off the left.
    /// </remarks>
    /// <param name="horizontal">The §8.2 row — one of the two edges §8.4's list gives an indent to.</param>
    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Right)]
    public void A_shrink_to_fit_cell_that_states_an_indent_is_sized_to_the_box_the_indent_left(
        HorizontalAlignment horizontal)
    {
        // The inner box's left edge in page coordinates, and §8.4's displacement, both measured off
        // pages this rig draws rather than transcribed: a left-aligned text cell in this column starts
        // at the inner edge (§8.2 `general` over text), and the indent is the distance a stated one
        // moves that same start — which is how the §8.4 theory above reads it too.
        double innerLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt;
        double indentPt = FirstPen(HorizontalAlignment.Left, ShrinkIndentUnits) - FirstPen(HorizontalAlignment.Left, indent: 0);

        // Not vacuous: an indent of no width leaves the two boxes equal and the pair says nothing.
        indentPt.ShouldBeGreaterThan(0.0);

        (IrTextOp indented, IReadOnlyList<IrOp> ops) =
            OneOp(Number("A1", ShrinkIndentProbe), ShrinkIndented(horizontal, ShrinkIndentUnits));
        IrTextOp flush = OneOp(Number("A1", ShrinkIndentProbe), ShrinkIndented(horizontal, indent: 0)).Op;

        // Both arms carry the same digits and both were searched — the cell is too narrow for the
        // number at the Normal font's size whether or not an indent narrows it further.
        indented.Unicode.ShouldBe(flush.Unicode);
        flush.SizePt.ShouldBeLessThan(LayoutEngineRun.NormalSizePt);

        // The indent reached §8.7's search: a narrower box takes a smaller size. This is the half that
        // fails if `wIn − indent` is ever replaced by `wIn` in the search.
        indented.SizePt.ShouldBeLessThan(flush.SizePt);

        // And the block the search sized is inside the box the page drew it in, at both edges. This is
        // the half that fails if the indent is ever dropped from the drawing instead.
        indented.XPt.ShouldBeGreaterThanOrEqualTo(innerLeft - LayoutConstants.Eps);
        Right(indented).ShouldBeLessThanOrEqualTo(innerLeft + NarrowInnerWidth + LayoutConstants.Eps);

        // §8.10 skips the wrapper for a cell whose content provably fits, so the page's only clip is
        // §12's page-body frame — the second thing either divergence would break.
        ops.OfType<IrClipRectOp>().Count().ShouldBe(1);
    }

    [Fact]
    public void A_cell_no_run_of_which_asks_for_a_rule_draws_text_alone_and_reports_neither_id()
    {
        // FS-06 §8's report is about what was drawn, and a cell that asked for nothing drew nothing.
        // This is also the control the shortcut in `Paint` rests on: the pass skips the decorator
        // entirely for such a cell, and what that has to leave unchanged is the op list and the
        // report. `TextDecorator`'s own tests hold the other half — that an all-`None` segment comes
        // back as exactly the shaped run's ops with nothing recorded.
        IReadOnlyList<IrOp> ops = Ops(TestSheets.Text("A1", "ab"), Xf());

        ops.OfType<IrFillRectOp>().Count().ShouldBe(1, "the page background is layer 1's, and there is no other rect");

        CompatibilityReport report = Report(TestSheets.Text("A1", "ab"), Xf());
        Status(report, Features.F_TXT_Underline).ShouldBeNull();
        Status(report, Features.F_TXT_Strike).ShouldBeNull();
    }

    [Fact]
    public void An_underlined_cell_draws_its_rule_after_the_run_and_records_the_id_once()
    {
        // The plain §8.2/§8.3 path, which no committed LAY workbook other than `rotation-stacked`
        // reaches: the cell font carries `u`, so every run of the cell asks for one rule.
        IReadOnlyList<IrOp> ops = Body(TestSheets.Text("A1", "ab"), Decorated(Xf(), UnderlineKind.Single));

        IrTextOp text = ops[0].ShouldBeOfType<IrTextOp>();
        IrFillRectOp rule = ops[1].ShouldBeOfType<IrFillRectOp>();

        rule.Rect.X.ShouldBe(text.XPt, 1e-9);
        rule.Rect.W.ShouldBe(text.Glyphs.Sum(static glyph => glyph.AdvPt), 1e-9);
        rule.Rect.Y.ShouldBeGreaterThan(text.YBaselinePt);
        rule.Rgba.ShouldBe(text.Rgba);

        Occurrence(
            Report(Sheet(TestSheets.Text("A1", "ab"), ErrorDisplay.Displayed), Decorated(Xf(), UnderlineKind.Single)),
            Features.F_TXT_Underline)
            .Count.ShouldBe(1);
    }

    [Fact]
    public void A_shrunk_cell_s_rule_is_drawn_at_the_size_section_8_7_chose()
    {
        // §8.7 searches for a size and everything after it is measured at that size — including
        // FS-06 §8's `pos` and `t`, which are ratios of `sizePt`. A rule built from the cell font's
        // stated size instead would sit below a shrunk run's glyphs by the ratio of the two sizes,
        // and would be wider than them; both are visible against the unshrunk control below.
        Cell wide = TestSheets.Text("A1", "a string far wider than the column");

        IReadOnlyList<IrOp> shrunk = Body(wide, Decorated(ShrinkXf(), UnderlineKind.Single));
        IrTextOp shrunkText = shrunk[0].ShouldBeOfType<IrTextOp>();
        IrFillRectOp shrunkRule = shrunk[1].ShouldBeOfType<IrFillRectOp>();

        shrunkText.SizePt.ShouldBeLessThan(LayoutEngineRun.NormalSizePt, "§8.7 chose a smaller size");
        shrunkRule.Rect.W.ShouldBe(shrunkText.Glyphs.Sum(static glyph => glyph.AdvPt), 1e-9);

        // The offset below the baseline is a ratio of the drawn size, so the shrunk cell's is
        // strictly smaller than the same face's at the natural size.
        IReadOnlyList<IrOp> natural = Body(wide, Decorated(Xf(), UnderlineKind.Single));
        IrTextOp naturalText = natural[0].ShouldBeOfType<IrTextOp>();
        IrFillRectOp naturalRule = natural[1].ShouldBeOfType<IrFillRectOp>();

        naturalText.SizePt.ShouldBe(LayoutEngineRun.NormalSizePt);
        (shrunkRule.Rect.Y - shrunkText.YBaselinePt)
            .ShouldBeLessThan(naturalRule.Rect.Y - naturalText.YBaselinePt);
        shrunkRule.Rect.H.ShouldBeLessThanOrEqualTo(naturalRule.Rect.H);
    }

    [Fact]
    public void Each_run_of_a_wrapped_rich_cell_keeps_its_own_decoration_across_the_division()
    {
        // The shape that would fail silently if the decoration list were re-derived from the divided
        // lines rather than carried out of the division: §8.5 cuts a rich run across lines and a
        // slice carries no trace of the run it came from, so a mapping recovered by walking text
        // lengths has to reproduce step 1's own LF handling. Here the first run is underlined and
        // the second is not, and the fill puts them on different lines.
        // "aa" and "bb" each fit the narrow column and "aa bb" does not, so the fill really cuts the
        // first run in two and the second run lands beside its tail.
        Cell mixed = Runs(
            ("aa bb ", Props(UnderlineKind.Single)),
            ("cc", Props(UnderlineKind.None)));

        IReadOnlyList<IrOp> ops = Body(mixed, Decorated(Wrapped(), UnderlineKind.None));

        // The division happened: more than one baseline, which is what makes the mapping below a
        // claim about slices rather than about whole runs.
        ops.OfType<IrTextOp>().Select(static op => op.YBaselinePt).Distinct().Count()
            .ShouldBeGreaterThan(1, "the fill divided the underlined run");

        // Every rect is preceded by the run it decorates, and the run that asked for nothing carries
        // none — so each slice of the underlined stretch kept the `u` of the run it was cut from,
        // and `cc` did not inherit it by sitting on the same line.
        IReadOnlyList<string> underlined = [.. Decorated(ops).Select(static op => op.Unicode)];
        underlined.Count.ShouldBeGreaterThan(1, "the divided run is several slices, each with a rule");
        string.Concat(underlined).Replace(" ", string.Empty, StringComparison.Ordinal)
            .ShouldBe("aabb");

        // The control, on the same division: the same characters whose runs all decline draw no rect
        // at all, so the rects above are the first run's `u` and not an artefact of the wrap.
        Body(Runs(("aa bb ", Props(UnderlineKind.None)), ("cc", Props(UnderlineKind.None))), Wrapped())
            .OfType<IrFillRectOp>()
            .ShouldBeEmpty();
    }

    [Fact]
    public void An_accounting_underline_of_a_text_is_as_long_with_an_indent_as_without_one()
    {
        // Measured in Excel: one and three units, left, right, centred, justified and distributed, in cells that wrap and in
        // cells that do not. It is the text alone that an indent moves.
        Cell cell = TestSheets.Text("A1", "a");
        IrRect plain = Rule(cell, Decorated(Xf(), UnderlineKind.SingleAccounting)).Rect;
        plain.W.ShouldBe(NarrowRuleWidth, 1e-9);

        foreach (HorizontalAlignment alignment in (HorizontalAlignment[])[
            HorizontalAlignment.Left, HorizontalAlignment.Right, HorizontalAlignment.Center, HorizontalAlignment.Justify, HorizontalAlignment.Distributed])
        {
            Rule(cell, Decorated(Indented(alignment, IndentUnits), UnderlineKind.SingleAccounting)).Rect.ShouldBe(plain, alignment.ToString());
        }

        // A number's goes with its digits.
        Cell number = TestSheets.Number("A1", 7);
        Rule(number, Decorated(Indented(HorizontalAlignment.Left, 1), UnderlineKind.SingleAccounting)).Rect.X
            .ShouldBe(Rule(number, Decorated(Indented(HorizontalAlignment.Left, 0), UnderlineKind.SingleAccounting)).Rect.X + 7.56, 1e-9);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left, 0)]
    [InlineData(HorizontalAlignment.Right, 1)]
    [InlineData(HorizontalAlignment.Center, 1)]
    public void An_accounting_underline_begins_in_the_first_cell_that_its_text_runs_over_on_the_left(HorizontalAlignment alignment, int before)
    {
        // Measured in Excel: it goes on to the end of its own cell, and the cells the text runs over on the right have none.
        Sheet sheet = Of(
            [PlainRow(1, TestSheets.Text("B1", "a heading that is longer than its column"))],
            columns: [TestSheets.ColumnsOfWidth(1, 3, 20)]);
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { Horizontal = alignment } };

        IReadOnlyList<IrOp> ops = Body(sheet, Decorated(format, UnderlineKind.SingleAccounting));
        IrRect rule = ops.OfType<IrFillRectOp>().ShouldHaveSingleItem().Rect;

        double column = OnPaper.Column(20);
        rule.X.ShouldBe(AlignmentRun.BodyLeftPt + ((1 - before) * column) + OnPaper.TextInsetPt, 0.13);
        (rule.X + rule.W).ShouldBe(AlignmentRun.BodyLeftPt + (2 * column) - OnPaper.TextInsetPt + 0.72, 0.13);
    }

    [Fact]
    public void Each_letter_of_a_stack_is_drawn_in_the_format_of_its_run()
    {
        // As Excel prints it: every letter as large as its run states, and as far from the next as a line of its own font.
        Cell mixed = Runs(
            ("ab", new RunProperties(null, BigSizePt, null, null, null, null, null, null, null)),
            ("cd", null));

        CompatibilityReport report = Report(Sheet(mixed, ErrorDisplay.Displayed), StackedXf());
        Occurrence(report, Features.F_LAY_Stacked).Status.ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(report).ShouldBeEmpty();

        IrTextOp[] letters = [.. Body(mixed, StackedXf()).OfType<IrTextOp>()];
        letters.Select(static op => op.Unicode).ShouldBe(["a", "b", "c", "d"]);
        letters.Select(static op => op.SizePt)
            .ShouldBe([BigSizePt, BigSizePt, LayoutEngineRun.NormalSizePt, LayoutEngineRun.NormalSizePt]);
        (letters[1].YBaselinePt - letters[0].YBaselinePt).ShouldBeGreaterThan(letters[3].YBaselinePt - letters[2].YBaselinePt);
    }

    [Fact]
    public void A_stacked_cell_whose_text_filters_away_still_reports_the_alignment_it_stated()
    {
        // The reachable shape: U+000A is the one C0 control an inline string admits, `IsVisible` is
        // true for any OutText with characters in it, and FS-06 §6.1 drops C0 before §9 cuts
        // anything — so a 255 cell whose text is nothing but hard breaks shapes to no cluster.
        Cell breaks = TestSheets.Text("A1", HardBreak + HardBreak);

        Body(breaks, StackedXf()).OfType<IrTextOp>().ShouldBeEmpty("§6.1 filtered every character");

        CompatibilityReport stacked = Report(Sheet(breaks, ErrorDisplay.Displayed), StackedXf());

        // §8.2 and §8.3 resolved this cell's alignment and §8.6 took its branch, and each is a
        // decision the section made whether or not a glyph survived. The control is what makes that a
        // rule rather than an accident: the SAME cell without the rotation records the same three
        // ids, because the line-block path's Report call is unconditional too.
        CompatibilityReport upright = Report(Sheet(breaks, ErrorDisplay.Displayed), Xf());

        Status(stacked, Features.F_LAY_Halign).ShouldBe(Status(upright, Features.F_LAY_Halign));
        Status(stacked, Features.F_LAY_Valign).ShouldBe(Status(upright, Features.F_LAY_Valign));
        Status(stacked, Features.F_LAY_Halign).ShouldBe(FeatureStatus.Rendered);
        Status(stacked, Features.F_LAY_Stacked).ShouldBe(FeatureStatus.Rendered);

        // FS-06 §9's own id is the one that stays silent, and that asymmetry is the FS's: an entry
        // there is about what was drawn, and nothing was. A test that asserted all four alike would
        // be asserting this module's stance over the other front's.
        Status(stacked, Features.F_TXT_Vertical).ShouldBeNull();

        // Nothing drawn, nothing clipped, no warning either way.
        LayoutCodes(stacked).ShouldBeEmpty();
    }

    [Fact]
    public void Section_5_3_s_scale_reaches_a_rule_by_the_same_multiplication_as_its_run()
    {
        // §5.3 makes the size, the row and the rule half as large. What stands free beside the text is counted in
        // pixels of the page and is not half as wide (§8.1, §8.4): 16 of them for Calibri 11 and 10 for the half of
        // it, and an indent of 63 on both pages.
        StyleTable styles = Decorated(Indented(HorizontalAlignment.Left, ShrinkIndentUnits), UnderlineKind.SingleAccounting);
        Cell cell = TestSheets.Text("A1", "ab");

        (IrTextOp naturalText, IrFillRectOp naturalRule, double naturalOriginX, double naturalOriginY) =
            Placed(cell, styles, scale: 100);
        (IrTextOp halfText, IrFillRectOp halfRule, double halfOriginX, double halfOriginY) =
            Placed(cell, styles, scale: 50);

        halfOriginX.ShouldBe(naturalOriginX, 1e-9);
        halfOriginY.ShouldBe(naturalOriginY, 1e-9);

        halfText.SizePt.ShouldBe(naturalText.SizePt / 2.0, 1e-9);
        (naturalText.XPt - naturalOriginX).ShouldBe((16 + 63) * PrintedGrid.PrinterPixelPt, 1e-9);
        (halfText.XPt - halfOriginX).ShouldBe((10 + 63) * PrintedGrid.PrinterPixelPt, 1e-9);

        // The rule begins where a text without an indent begins and ends six pixels past where it may end.
        naturalRule.Rect.X.ShouldBe(naturalText.XPt - (63 * PrintedGrid.PrinterPixelPt), 1e-9);
        halfRule.Rect.X.ShouldBe(halfText.XPt - (63 * PrintedGrid.PrinterPixelPt), 1e-9);
        naturalRule.Rect.W.ShouldBe(NarrowWidthPt - ((32 - 6) * PrintedGrid.PrinterPixelPt), 1e-9);
        halfRule.Rect.W.ShouldBe(OnPaper.At(NarrowWidthPt, 50) - ((20 - 6) * PrintedGrid.PrinterPixelPt), 1e-9);

        // As far below its text, and as thick, as Excel makes it for that size in whole pixels of the printer: 25 and 6 of
        // them at 11 pt, 12 and 3 at the half of it.
        (naturalRule.Rect.Y - naturalText.YBaselinePt).ShouldBe(25 * PrintedGrid.PrinterPixelPt, 1e-9);
        naturalRule.Rect.H.ShouldBe(6 * PrintedGrid.PrinterPixelPt, 1e-9);
        (halfRule.Rect.Y - halfText.YBaselinePt).ShouldBe(12 * PrintedGrid.PrinterPixelPt, 1e-9);
        halfRule.Rect.H.ShouldBe(3 * PrintedGrid.PrinterPixelPt, 1e-9);
    }

    [Fact]
    public void The_lines_through_stacked_letters_scale_with_them()
    {
        // The stacked branch reaches the page through the same one placement, and it is the path
        // where an unscaled rect would be least visible: every cluster is one narrow rule, so the
        // pitch is the only thing that would still look right. Asserted per cluster, so a rect that
        // kept the natural cell's baseline is caught at the first one rather than in aggregate.
        StyleTable styles = Decorated(StackedXf(), UnderlineKind.None, strike: true);
        Cell cell = TestSheets.Text("A1", "abc");

        List<IrOp> natural = [.. Body(Sheet(cell, scale: 100), styles)];
        List<IrOp> half = [.. Body(Sheet(cell, scale: 50), styles)];

        natural.Count.ShouldBe(6, "three clusters, each followed by its rule");
        half.Count.ShouldBe(natural.Count);
        double pitch = natural[2].ShouldBeOfType<IrTextOp>().YBaselinePt - natural[0].ShouldBeOfType<IrTextOp>().YBaselinePt;

        for (int index = 0; index < natural.Count; index += 2)
        {
            IrTextOp cluster = natural[index].ShouldBeOfType<IrTextOp>();
            IrFillRectOp rule = natural[index + 1].ShouldBeOfType<IrFillRectOp>();
            IrTextOp halfCluster = half[index].ShouldBeOfType<IrTextOp>();
            IrFillRectOp halfRule = half[index + 1].ShouldBeOfType<IrFillRectOp>();

            halfCluster.Unicode.ShouldBe(cluster.Unicode);
            (halfRule.Rect.Y - halfCluster.YBaselinePt)
                .ShouldBe((rule.Rect.Y - cluster.YBaselinePt) / 2.0, 1e-9, $"rule {index / 2}");
            halfRule.Rect.W.ShouldBe(rule.Rect.W / 2.0, 1e-9, $"rule {index / 2} width");

            // Excel sets the letters apart by the line of the size they are printed in: a whole number of pixels, and more
            // than half of them.
            double down = halfCluster.YBaselinePt - half[0].ShouldBeOfType<IrTextOp>().YBaselinePt;
            down.ShouldBeInRange(index / 2 * pitch * 0.5, index / 2 * pitch * 0.55, $"cluster {index / 2}");
        }
    }

    [Theory]
    [InlineData(UnderlineKind.Single)]
    [InlineData(UnderlineKind.Double)]
    [InlineData(UnderlineKind.SingleAccounting)]
    [InlineData(UnderlineKind.DoubleAccounting)]
    public void No_line_is_drawn_under_stacked_letters(UnderlineKind underline)
    {
        // Excel draws none of the four; for the accounting ones it sets the letters further apart, and so does this pass.
        StyleTable styles = Decorated(StackedXf(), underline);
        Sheet sheet = Sheet(TestSheets.Text("A1", "abc"), ErrorDisplay.Displayed);

        Body(sheet, styles).ShouldAllBe(static op => op is IrTextOp);
        Report(sheet, styles).Features.ShouldNotContain(static entry => entry.Id == Features.F_TXT_Underline);
    }

    [Fact]
    public void An_accounting_span_in_a_cell_narrower_than_its_own_insets_draws_no_rule_at_all()
    {
        // §8.1's wIn is admitted negative (`ContentGeometry.InnerWidth` says so outright) and §8.4
        // subtracts an indent from it, so the accounting span this section computes for a sliver of
        // a column is a NEGATIVE length — and `CellUnderline` refuses one at FS-06 §8's boundary.
        // The floor is therefore load-bearing twice over: without it the conversion ends in an
        // ArgumentOutOfRangeException rather than a page, and a span is a length either way.
        //
        // What a zero-width box draws is nothing, and nothing is reported for it.
        Cell cell = TestSheets.Text("A1", "ab");
        Sheet sliver = Of([PlainRow(1, cell)], columns: [Sliver(1, 1)]);

        IReadOnlyList<IrOp> accounting =
            Body(sliver, Decorated(Xf(), UnderlineKind.SingleAccounting));

        accounting.OfType<IrTextOp>().ShouldNotBeEmpty("the characters are drawn and §8.10 clips them");
        accounting.OfType<IrFillRectOp>().ShouldBeEmpty("a content box of no width has no rule in it");

        Status(Report(sliver, Decorated(Xf(), UnderlineKind.SingleAccounting)), Features.F_TXT_Underline)
            .ShouldBeNull("the entry is about what was drawn");

        // The control, and the whole reason the assertion above is about the SPAN rather than about
        // decorations having stopped working in a narrow cell: the same sliver under `single` spans
        // the run instead of the box, and the run has an advance whatever the column does.
        Body(sliver, Decorated(Xf(), UnderlineKind.Single))
            .OfType<IrFillRectOp>()
            .ToList()
            .ShouldHaveSingleItem()
            .Rect.W.ShouldBeGreaterThan(0.0);
    }

    /// <summary>
    /// Under <c>General</c> a number gives up decimals and then turns to a shorter scientific form before it prints as
    /// hashes. Each answer is Excel's, from <c>spec/excel-strings/narrow-columns.tsv</c>.
    /// </summary>
    [Fact]
    public void A_general_number_is_shortened_to_its_column_as_Excel_does_it()
    {
        string[][] table = [.. File.ReadLines(RepoPaths.File("spec/excel-strings/narrow-columns.tsv"))
            .Where(static line => !line.StartsWith('#'))
            .Select(static line => line.Split('	'))];
        (double Value, string[] Shown)[] numbers = [.. table
            .Where(static line => line[0] == "General" && !line[1].Contains(':', StringComparison.Ordinal))
            .Select(static line => (double.Parse(line[1], CultureInfo.InvariantCulture), line[2..]))];
        numbers.Length.ShouldBeGreaterThan(35);

        var wrong = new List<string>();
        for (int width = 0; width < table[0].Length - 2; width++)
        {
            Sheet sheet = Of(
                [.. numbers.Select(static (number, index) => PlainRow(index + 1, Number($"A{index + 1}", number.Value)))],
                columns: [TestSheets.ColumnsOfWidth(1, 1, double.Parse(table[0][width + 2], CultureInfo.InvariantCulture))]);
            string[] drawn = [.. Ops(sheet, Table(Xf(), numberFormats: null)).OfType<IrTextOp>().Select(static op => op.Unicode)];
            drawn.Length.ShouldBe(numbers.Length);
            wrong.AddRange(numbers.Zip(drawn)
                .Where(pair => pair.First.Shown[width] != pair.Second)
                .Select(pair => FormattableString.Invariant($"{pair.First.Value} at {table[0][width + 2]}: {pair.Second} for {pair.First.Shown[width]}")));
        }

        wrong.ShouldBeEmpty();
    }

    /// <summary>
    /// A workbook that states an empty code for the format of a cell prints it as <c>General</c>, whatever its id is:
    /// numbers, a text and a TRUE, in wide columns and narrow ones (measured). ClosedXML writes one for id 0.
    /// </summary>
    /// <param name="id">The id the empty code stands under.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(14)]
    [InlineData(49)]
    [InlineData(164)]
    public void An_empty_code_prints_what_General_prints(int id)
    {
        Sheet[] sheets = [.. new[] { 0.5, 1.7, 3.1, 5.2, 9.140625, 11, 24 }.Select(static width => Of(
            [
                .. new[] { 1.0 / 3, 1234.56789, -5715.0464, 12345678901.5, 0.00001234, -0.04, 7, 0 }
                    .Select(static (value, index) => PlainRow(index + 1, Number($"A{index + 1}", value))),
                PlainRow(9, TestSheets.Text("A9", "a text that is long")),
                PlainRow(10, new Cell(new CellRef(10, 1), new CellValue.Boolean(true), null, Formula: null)),
            ],
            columns: [TestSheets.ColumnsOfWidth(1, 1, width)]))];

        foreach (Sheet sheet in sheets)
        {
            Drawn(sheet, new Dictionary<int, string> { [id] = string.Empty }).ShouldBe(Drawn(sheet, new Dictionary<int, string> { [id] = "General" }));
        }

        Drawn(sheets[4], new Dictionary<int, string> { [id] = string.Empty })[..2].ShouldBe(["0.333333", "1234.568"]);

        string[] Drawn(Sheet sheet, IReadOnlyDictionary<int, string> codes) =>
            [.. Ops(sheet, Table(Xf(numberFormatId: id), codes)).OfType<IrTextOp>().Select(static op => op.Unicode)];
    }

    /// <summary>
    /// A code that says more than <c>General</c> has its number shortened too, into the digits that have room beside what the
    /// code writes. Each answer was read off Excel's page (16.0.20625, 2 January 2027; Calibri 11): blanks are left out, and a
    /// full stop is an empty cell.
    /// </summary>
    [Fact]
    public void A_general_number_in_a_longer_code_is_shortened_beside_what_the_code_writes()
    {
        double[] widths = [1.7, 2.4, 3.1, 3.8, 4.5, 5.2, 5.9, 6.6, 7.3, 8, 8.7, 9.4, 10.1, 10.8, 11.5, 12.9];
        const string Measured = """
            [Red]General | -5715.0464 | # # ## ### ### -5715 -5715 -5715 -5715 -5715 -5715.05 -5715.046 -5715.046 -5715.0464 -5715.0464 -5715.0464
            [Red]General | -0.333333333333333 | 0 0 0 0 -0.3 -0.33 -0.33 -0.333 -0.3333 -0.3333 -0.33333 -0.333333 -0.333333 -0.3333333 -0.33333333 -0.333333333
            General" kg" | 1234.56789 | # # ## ### ### #### ##### ###### 1235kg 1235kg 1235kg 1234.6kg 1234.57kg 1234.57kg 1234.568kg 1234.56789kg
            General" kg" | -7 | # # ## ### -7kg -7kg -7kg -7kg -7kg -7kg -7kg -7kg -7kg -7kg -7kg -7kg
            "Qty: "General | -5715.0464 | # # ## ### ### #### ##### ###### ###### ####### ######## -Qty:5715 -Qty:5715 -Qty:5715 -Qty:5715 -Qty:5715.05
            "Qty: "General | -0.333333333333333 | # # ## ### ### #### Qty:0 Qty:0 Qty:0 Qty:0 -Qty:0.3 -Qty:0.33 -Qty:0.333 -Qty:0.333 -Qty:0.3333 -Qty:0.33333
            General_)_) | 0.00001234 | # # 0 0 0 0 0 0 1E-05 1E-05 1E-05 1.2E-05 1.23E-05 1.23E-05 1.234E-05 0.00001234
            General_)_) | -7 | # # ## -7 -7 -7 -7 -7 -7 -7 -7 -7 -7 -7 -7 -7
            "$"General | -5715.0464 | # # ## ### ### #### ##### -$5715 -$5715 -$5715 -$5715 -$5715.05 -$5715.05 -$5715.046 -$5715.0464 -$5715.0464
            "$"General | 0.123456789012 | # # $0 $0 $0 $0.1 $0.12 $0.123 $0.123 $0.1235 $0.12346 $0.12346 $0.123457 $0.1234568 $0.1234568 $0.123456789
            General%% | -0.333333333333333 | # # ## ### 0%% 0%% 0%% 0%% -0.3%% -0.33%% -0.33%% -0.333%% -0.3333%% -0.3333%% -0.33333%% -0.333333%%
            General%% | 7 | # # ## ### 7%% 7%% 7%% 7%% 7%% 7%% 7%% 7%% 7%% 7%% 7%% 7%%
            General;"minus "General | -5715.0464 | 0 0 0 0 0 #### ##### ###### ###### ####### ######## ######## minus5715 minus5715 minus5715 minus5715.05
            General;"minus "General | -0.333333333333333 | 0 0 0 0 0 0 0 0 0 0 0 minus0.3 minus0.33 minus0.33 minus0.333 minus0.33333
            _-General_- | 1234.56789 | . . # ## ## ### 1235 1235 1235 1234.6 1234.6 1234.57 1234.568 1234.568 1234.5679 1234.56789
            _-General_- | -5715.0464 | # # # ## ## ### #### -5715 -5715 -5715 -5715 -5715.05 -5715.05 -5715.046 -5715.0464 -5715.0464
            _-General_- | -0.333333333333333 | . . 0 0 0 0 -0.3 -0.33 -0.33 -0.333 -0.3333 -0.33333 -0.33333 -0.333333 -0.3333333 -0.33333333
            General;-General | -5715.0464 | # # ## ### ### -5715 -5715 -5715 -5715 -5715 -5715.05 -5715.046 -5715.046 -5715.0464 -5715.0464 -5715.0464
            -General | 0.123456789012 | # -0 -0 -0 -0.1 -0.12 -0.12 -0.123 -0.1235 -0.1235 -0.12346 -0.123457 -0.123457 -0.1234568 -0.12345679 -0.123456789
            * General"x" | -5715.0464 | # # ## ### ### #### ##### -5715x -5715x -5715x -5715x -5715.05x -5715.046x -5715.046x -5715.0464x -5715.0464x
            General* "x" | 0.123456789012 | # # 0x 0x 0.1x 0.1x 0.12x 0.123x 0.123x 0.1235x 0.12346x 0.12346x 0.123457x 0.1234568x 0.12345679x 0.123456789x
            [>1000]General"x";General | 1234.56789 | # # ## ### ### #### 1235x 1235x 1235x 1234.6x 1234.57x 1234.57x 1234.568x 1234.5679x 1234.56789x 1234.56789x
            [>1000]General"x";General | -5715.0464 | # # ## ### ### -5715 -5715 -5715 -5715 -5715 -5715.05 -5715.046 -5715.046 -5715.0464 -5715.0464 -5715.0464
            [$€-2] General | -5715.0464 | # # ## ### ### #### ##### ###### -€5715 -€5715 -€5715 -€5715 -€5715.05 -€5715.046 -€5715.046 -€5715.0464
            [$€-2] General | -0.333333333333333 | # # €0 €0 €0 €0 -€0.3 -€0.3 -€0.33 -€0.333 -€0.3333 -€0.3333 -€0.33333 -€0.333333 -€0.333333 -€0.33333333
            General;[Red](General) | -5715.0464 | # # ## ### ### #### (5715) (5715) (5715) (5715) (5715) (5715.05) (5715.046) (5715.046) (5715.0464) (5715.0464)
            General;[Red](General) | -0.333333333333333 | 0 0 0 0 0 (0.3) (0.33) (0.33) (0.333) (0.3333) (0.3333) (0.33333) (0.333333) (0.333333) (0.3333333) (0.333333333)
            """;

        ShouldPrintAsMeasured(widths, Measured);
    }

    /// <summary>
    /// A negative number in a column without room for a digit beside what its code writes: where it prints as a zero and where as
    /// hashes depends on its size. Read off Excel's pages like the table above.
    /// </summary>
    [Fact]
    public void A_negative_number_without_room_for_a_digit_is_0_or_hashes_by_its_size()
    {
        double[] widths = [1.3, 1.7, 2.1, 2.4, 2.9, 3.4, 3.8, 4.3, 4.8, 5.2, 5.7, 6.1, 6.6];
        const string Measured = """
            General" kg" | -3250.5 | . # # # ## ## ### 0kg #### #### ##### ##### ######
            General" kg" | -7250.5 | . # # # ## ## ### ### #### #### ##### ##### ######
            General" kg" | -32500.5 | . # # # ## ## ### ### #### #### ##### ##### ######
            General;"minus "General | -3250.5 | . 0 0 0 0 0 0 0 0 0 0 0 0
            General;"minus "General | -7250.5 | . 0 0 0 0 0 0 0 0 #### ##### ##### ######
            General;"minus "General | -32500.5 | . # # # ## ## ### ### #### #### ##### ##### ######
            General;"minus "General | -0.0003 | . 0 0 0 0 0 0 0 0 0 0 0 0
            General;"minus "General | -0.00003 | . # # # ## ## ### ### #### #### ##### ##### ######
            General;"minus "General | -0.49 | . 0 0 0 0 0 0 0 0 0 0 0 0
            General;"minus "General | -0.5 | . 0 0 0 0 0 0 0 0 #### ##### ##### ######
            General;"minus "General | -49.99 | . 0 0 0 0 0 0 0 0 0 0 0 0
            General;"minus "General | -50 | . 0 0 0 0 0 0 0 0 #### ##### ##### ######
            @ | -4.9 | . 0 0 -5 -5 -5 -5 -4.9 -4.9 -4.9 -4.9 -4.9 -4.9
            @ | -5 | . # # -5 -5 -5 -5 -5 -5 -5 -5 -5 -5
            @ | -4999.9 | . 0 0 # ## ## ### ### #### -5000 -5000 -5000 -5000
            @ | -5000 | . # # # ## ## ### ### #### -5000 -5000 -5000 -5000
            @ | -10000 | . # # # ## ## ### ### #### #### ##### ##### -10000
            @ | -0.0001 | . 0 0 0 0 0 0 0 0 0 0 0 -1E-04
            @ | -0.000099 | . # # 0 0 0 0 0 0 0 0 0 -1E-04
            """;

        ShouldPrintAsMeasured(widths, Measured);
    }

    /// <summary>
    /// A negative number that comes to 0 is printed by the section for zeros and in its colour; where that states none, in the
    /// colour of the section for negative numbers (measured).
    /// </summary>
    [Theory]
    [InlineData("[Blue]General;[Red]-General", "0", 0x00_00FFu)]
    [InlineData("General;[Red]-General", "0", 0xFF_0000u)]
    [InlineData("General;[Red]-General;[Blue]\"z\"", "z", 0x00_00FFu)]
    public void A_negative_number_that_comes_to_0_has_the_colour_of_a_zero(string code, string shown, uint colour)
    {
        Sheet sheet = Of([PlainRow(1, Number("A1", -0.3))], columns: [TestSheets.ColumnsOfWidth(1, 1, 2.4)]);

        IrTextOp drawn = Ops(sheet, Table(Xf(numberFormatId: 164), new Dictionary<int, string> { [164] = code })).OfType<IrTextOp>().ShouldHaveSingleItem();

        drawn.Unicode.ShouldBe(shown);
        drawn.Rgba.ShouldBe(Rgba.FromRgb(colour).Value);
    }

    /// <summary>
    /// A shortened number that does not come to 0 keeps the colour of its own section, whatever the section for zeros states
    /// (Excel 16.0.20625, 2 January 2027; Calibri 11).
    /// </summary>
    [Theory]
    [InlineData("[Color10]\\(General;[Red]General_)", -0.616689115749654, 4.3, "0.6", 0xFF_0000u)]
    [InlineData("[Color10]-General_-;\"-\";[Red]General;@", 103.96, 5.2, "-104", 0x00_8000u)]
    [InlineData("[Color10]_(General\"°\";[Red]\\ General\\ \"m2\";[Blue]\"nil\";@", -39.634844742, 6.6, "40m2", 0xFF_0000u)]
    public void A_shortened_number_that_does_not_come_to_0_keeps_its_own_colour(string code, double value, double width, string shown, uint colour)
    {
        Sheet sheet = Of([PlainRow(1, Number("A1", value))], columns: [TestSheets.ColumnsOfWidth(1, 1, width)]);

        IrTextOp[] drawn = [.. Ops(sheet, Table(Xf(numberFormatId: 164), new Dictionary<int, string> { [164] = code })).OfType<IrTextOp>()];

        string.Concat(drawn.OrderBy(static op => op.XPt).Select(static op => op.Unicode)).Replace(" ", string.Empty, StringComparison.Ordinal).ShouldBe(shown);
        drawn.Select(static op => op.Rgba).Distinct().ShouldBe([Rgba.FromRgb(colour).Value]);
    }

    private static void ShouldPrintAsMeasured(double[] widths, string measured)
    {
        var wrong = new List<string>();
        foreach (string[] line in measured.Split('\n').Select(static line => line.Trim().Split(" | ")))
        {
            double value = double.Parse(line[1], CultureInfo.InvariantCulture);
            string[] shown = line[2].Split(' ');
            shown.Length.ShouldBe(widths.Length, line[0]);
            wrong.AddRange(widths.Zip(shown, (width, text) => (width, text, Drawn: Drawn(line[0], value, width)))
                .Where(static cell => cell.Drawn != cell.text)
                .Select(cell => FormattableString.Invariant($"{line[0]}, {line[1]} at {cell.width}: {cell.Drawn} for {cell.text}")));
        }

        wrong.ShouldBeEmpty();

        static string Drawn(string code, double value, double width)
        {
            Sheet sheet = Of([PlainRow(1, Number("A1", value))], columns: [TestSheets.ColumnsOfWidth(1, 1, width)]);
            string drawn = string.Concat(Ops(sheet, Table(Xf(numberFormatId: 164), new Dictionary<int, string> { [164] = code }))
                .OfType<IrTextOp>()
                .OrderBy(static op => op.XPt)
                .Select(static op => op.Unicode));
            return drawn.Replace(" ", string.Empty, StringComparison.Ordinal) is { Length: > 0 } text ? text : ".";
        }
    }

    /// <summary>
    /// The room a format leaves for a sign is a blank in a cell that wraps (FS-02 §17), so more digits stand beside it there; and
    /// a cell that shrinks its text prints the whole number, however it is counted (measured).
    /// </summary>
    [Theory]
    [InlineData("General_)", 5.7109375, false, false, "#####")]
    [InlineData("General_)", 5.7109375, true, false, "-5715")]
    [InlineData("General_)", 9.7109375, false, false, "-5715.05")]
    [InlineData("General_)", 9.7109375, true, false, "-5715.046")]
    [InlineData("General", 9.7109375, false, false, "-5715.046")]
    [InlineData("General", 9.7109375, false, true, "-5715.0464")]
    [InlineData("[Red]General", 9.7109375, false, true, "-5715.0464")]
    public void A_shortened_number_goes_by_how_its_cell_wraps_and_shrinks(string code, double width, bool wraps, bool shrinks, string shown)
    {
        Sheet sheet = Of([PlainRow(1, Number("A1", -5715.0464))], columns: [TestSheets.ColumnsOfWidth(1, 1, width)]);
        CellFormat format = Xf(numberFormatId: 164) with { Alignment = CellAlignment.Default with { WrapText = wraps, ShrinkToFit = shrinks } };

        string drawn = string.Concat(Ops(sheet, Table(format, new Dictionary<int, string> { [164] = code })).OfType<IrTextOp>().Select(static op => op.Unicode));
        drawn.Trim().ShouldBe(shown);
    }

    /// <summary>
    /// A number keeps the form it has in the column without an indent; where that form and the indent do not fit
    /// together, Excel prints hashes. Stated <c>right</c> and stated nothing alike.
    /// </summary>
    /// <param name="width">The width of the column, in characters.</param>
    /// <param name="indent">The indent.</param>
    /// <param name="value">The number, under <c>General</c>.</param>
    /// <param name="shown">What Excel prints.</param>
    [Theory]
    [InlineData(6, 1, 1234.5, "1235")]
    [InlineData(6.7, 1, 1234.5, "######")]
    [InlineData(7.4, 1, 1234.5, "######")]
    [InlineData(8.1, 1, 1234.5, "1234.5")]
    [InlineData(8.8, 2, 1234.5, "1234.5")]
    [InlineData(9.5, 3, 1234.5, "#########")]
    [InlineData(10.2, 3, 1234.5, "1234.5")]
    [InlineData(9.5, 1, 0.3333333333, "0.333333")]
    [InlineData(12.3, 1, 0.3333333333, "###########")]
    [InlineData(13, 1, 0.3333333333, "0.333333333")]
    [InlineData(7.4, 1, 12345678901, "1E+10")]
    [InlineData(6.7, 1, -1234.5, "-1235")]
    [InlineData(7.4, 1, -1234.5, "######")]
    public void An_indented_number_is_not_shortened_for_its_indent(double width, int indent, double value, string shown)
    {
        foreach (HorizontalAlignment horizontal in (HorizontalAlignment[])[HorizontalAlignment.Right, HorizontalAlignment.General])
        {
            Sheet sheet = Of([PlainRow(1, Number("A1", value))], columns: [TestSheets.ColumnsOfWidth(1, 1, width)]);

            Ops(sheet, Table(Indented(horizontal, indent), numberFormats: null)).OfType<IrTextOp>().Single().Unicode
                .ShouldBe(shown, horizontal.ToString());
        }
    }

    [Fact]
    public void A_stacked_number_is_drawn_in_full_however_narrow_its_column_is()
    {
        // Measured: the width of the column decides for an upright number alone.
        Cell wide = Number("A1", 123456789012345.0);
        CellFormat format = Xf() with { Alignment = CellAlignment.Default with { TextRotation = CellAlignment.StackedRotation } };

        Ops(wide, format).OfType<IrTextOp>().ShouldNotContain(static op => op.Unicode.Contains('#', StringComparison.Ordinal));
        Ops(wide, format).Count.ShouldBeGreaterThan(Ops(TestSheets.Text("A1", "1"), format).Count);
        OneOp(wide, Xf()).Op.Unicode.ShouldAllBe(static character => character == '#');
    }

    /// <summary>Rich-run properties that override the cell font in at most one member (FS-01 §5).</summary>
    /// <param name="underline">The run's <c>u</c>, or <see langword="null"/> to inherit.</param>
    /// <returns>The properties.</returns>
    /// <remarks>
    /// All-null is a stated <c>rPr</c> that overrides nothing, which is a real shape in a workbook
    /// and the control for every test whose subject is what a run <em>changed</em>.
    /// </remarks>
    private static RunProperties Props(UnderlineKind? underline = null) =>
        new(null, null, null, null, underline, null, null, null, null);

    /// <summary>An xf whose alignment is <c>@textRotation="255"</c> and nothing else.</summary>
    private static CellFormat StackedXf() =>
        Xf() with { Alignment = CellAlignment.Default with { TextRotation = CellAlignment.StackedRotation } };

    /// <summary>The style table a format resolves under, with a cell font FS-06 §8 reads.</summary>
    /// <param name="format">The cell's effective format.</param>
    /// <param name="underline">What its font's <c>u</c> states.</param>
    /// <param name="strike">Whether its font states <c>strike</c>.</param>
    /// <returns>The table.</returns>
    private static StyleTable Decorated(CellFormat format, UnderlineKind underline, bool strike = false) => new(
        [format],
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: new Dictionary<int, string>(),
        fonts: [FontRecord.Default with { Underline = underline, Strike = strike }],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);

    /// <summary>The style table a format resolves under with the plain Normal font.</summary>
    private static StyleTable Decorated(CellFormat format) => Table(format, numberFormats: null);

    /// <summary>
    /// One cell's layer-6 ops in paint order — everything inside §12's body clip frame, which is
    /// where a rule's position relative to its run can be read.
    /// </summary>
    private static IReadOnlyList<IrOp> Body(Cell cell, StyleTable styles) =>
        Body(Sheet(cell, ErrorDisplay.Displayed), styles);

    /// <summary>One sheet's layer-6 ops in paint order.</summary>
    /// <param name="sheet">The sheet — a stated column width or a stated §5.3 scale.</param>
    /// <param name="styles">The table its cells resolve through.</param>
    /// <returns>The ops inside §12's body clip frame, in paint order.</returns>
    private static IReadOnlyList<IrOp> Body(Sheet sheet, StyleTable styles)
    {
        IReadOnlyList<IrOp> ops = Ops(sheet, styles);

        int open = 0;
        while (ops[open] is not IrClipRectOp)
        {
            open++;
        }

        return [.. ops.Skip(open + 1).Where(static op => op is IrTextOp or IrFillRectOp)];
    }

    /// <summary>One cell's layer-6 ops under a format with the plain Normal font.</summary>
    private static IReadOnlyList<IrOp> Body(Cell cell, CellFormat format) => Body(cell, Decorated(format));

    /// <summary>The one decoration rect a cell draws.</summary>
    private static IrFillRectOp Rule(Cell cell, StyleTable styles) =>
        Body(cell, styles).OfType<IrFillRectOp>().ToList().ShouldHaveSingleItem();

    /// <summary>
    /// One cell's run, its one rule, and the page origin its cell rect starts at — the three numbers
    /// a §5.3 assertion needs, off a page laid out at a stated scale.
    /// </summary>
    /// <param name="cell">The cell, in A1.</param>
    /// <param name="styles">The table it resolves through.</param>
    /// <param name="scale"><c>pageSetup/@scale</c>, a percentage in §5.3's 10–400.</param>
    /// <returns>The run, the rule, and the body block's top-left corner in page points.</returns>
    /// <remarks>
    /// The origin is read off §12's clip frame rather than recomputed from the margins, so the
    /// distances every assertion is stated in are the page's own and not a second reading of §6.5.
    /// A1 is the first cell of the block, so its cell rect's corner IS that origin — <c>columnX</c>
    /// and <c>rowY</c> are both zero, which is also why the origin does not move with the scale.
    /// </remarks>
    private static (IrTextOp Text, IrFillRectOp Rule, double OriginXPt, double OriginYPt) Placed(
        Cell cell,
        StyleTable styles,
        int scale)
    {
        Sheet sheet = Sheet(cell, scale);
        IReadOnlyList<IrOp> ops = Ops(sheet, styles);
        IrRect frame = ops.OfType<IrClipRectOp>().First().Rect;

        return (
            ops.OfType<IrTextOp>().ToList().ShouldHaveSingleItem(),
            Body(sheet, styles).OfType<IrFillRectOp>().ToList().ShouldHaveSingleItem(),
            frame.X + OnPaper.InsetPt,
            frame.Y + OnPaper.InsetPt);
    }

    /// <summary>The body block's top edge in page points, at a stated §5.3 scale.</summary>
    private static double OriginY(Cell cell, StyleTable styles, int scale) =>
        Ops(Sheet(cell, scale), styles).OfType<IrClipRectOp>().First().Rect.Y + OnPaper.InsetPt;

    /// <summary>The text ops a rule was emitted for — each rect's immediate predecessor.</summary>
    /// <param name="ops">One cell's layer-6 ops, in paint order.</param>
    /// <returns>The decorated runs, in paint order.</returns>
    /// <remarks>
    /// FS-06 §8 emits a run's rules directly after that run's ops, so the op before a rect is the
    /// run it belongs to — which is the whole of what "after the corresponding TextRun" means for a
    /// list the IR paints in order (FS-08 §3.1).
    /// </remarks>
    private static List<IrTextOp> Decorated(IReadOnlyList<IrOp> ops)
    {
        List<IrTextOp> runs = [];
        for (int index = 1; index < ops.Count; index++)
        {
            if (ops[index] is IrFillRectOp && ops[index - 1] is IrTextOp run)
            {
                runs.Add(run);
            }
        }

        return runs;
    }

    [Fact]
    public void A_text_drawn_wider_than_Excel_counts_it_can_still_be_cut_at_the_edge_of_the_range()
    {
        // The automatic range reaches to the last column the text touches in the width Excel gives it (§4.2), so a
        // text is cut there only where it is drawn wider. Arial Narrow is such a font: none of the bundled ones is
        // as narrow. The text spilled and was cut, and FS-09 §6 keeps the two as two entries of one id.
        CompatibilityReport narrow = Report(
            Of(
                [PlainRow(1, Runs((SpillsPastFourColumns, new RunProperties("Arial Narrow", null, null, null, null, null, null, null, null))))],
                columns: [Narrow(1, 40)]),
            Xf());

        Spill(narrow, FeatureStatus.Rendered).Locations.ShouldHaveSingleItem().Ref.ShouldBe("A1");
        FeatureEntry cut = Spill(narrow, FeatureStatus.Approximated);
        cut.Locations.ShouldHaveSingleItem().Ref.ShouldBe("A1");
        cut.Detail.ShouldBe(CellContentLayout.SpillApproximatedDetail);

        // The same text in the workbook's own font reaches the end of the range and loses nothing.
        CompatibilityReport whole = Report(
            Of([PlainRow(1, TestSheets.Text("A1", SpillsPastFourColumns))], columns: [Narrow(1, 40)]), Xf());
        Spill(whole, FeatureStatus.Rendered).Count.ShouldBe(1);
        NoApproximatedSpill(whole);
    }

    /// <summary><c>F-LAY-spill</c>'s entry for one status, failing the test when it has none.</summary>
    /// <param name="report">The sealed report.</param>
    /// <param name="status">The status — §8.8 records two, and they are separate aggregates.</param>
    /// <returns>The entry.</returns>
    private static FeatureEntry Spill(CompatibilityReport report, FeatureStatus status) => report.Features
        .Where(entry =>
            string.Equals(entry.Id, Features.F_LAY_Spill, StringComparison.Ordinal) && entry.Status == status)
        .ToList()
        .ShouldHaveSingleItem();

    [Fact]
    public void A_walk_that_ran_out_of_range_without_losing_ink_records_only_that_it_spilled()
    {
        // The walk ends at the end of the automatic range — column D, there for the number three rows
        // down — but the neighbours it admitted were enough, so that edge cost this cell no ink.
        // §8.10 clips nothing, so there is no deviation to record.
        CompatibilityReport report = Report(
            Of(
                [PlainRow(1, TestSheets.Text("A1", FitsInsideFourColumns)), PlainRow(3, Number("D3", 1.0))],
                columns: [Narrow(1, 4)]),
            Xf());

        // The control, and it has to come first: a text that never spilled at all would satisfy the
        // assertion below for the wrong reason. This one reached a neighbour and is recorded for it.
        Spill(report, FeatureStatus.Rendered).Count.ShouldBe(1);

        NoApproximatedSpill(report);
    }

    [Fact]
    public void A_print_area_the_workbook_stated_reaches_no_trimmed_edge_through_the_whole_pass()
    {
        // §4.1's rectangle came from the file, so the edge the walk stopped at is one the workbook
        // drew, and a text cut there is cut in Excel too (§4.2).
        //
        // Sited here and not only on `CellSpill`, whose own test hands `TrimmedColumns` a null:
        // that pins what the walk does when it is TOLD the range was stated, and this pins that the
        // pass tells it so. `PrintRegions.Source` is the one expression between the two, and it is
        // load-bearing for every workbook that declares a print area.
        CompatibilityReport report = Report(
            Of(
                [PlainRow(1, TestSheets.Text("A1", SpillsPastFourColumns)), PlainRow(3, Number("D3", 1.0))],
                columns: [Narrow(1, 4)]),
            Xf(),
            definedNames: [PrintArea("A1", "D3")]);

        // The same control: this text does overflow past D, so the run really did reach the shape
        // the row is about and is silent because of §4.1 rather than because nothing happened.
        Spill(report, FeatureStatus.Rendered).Count.ShouldBe(1);

        NoApproximatedSpill(report);
    }

    [Fact]
    public void A_centred_cell_that_ran_out_at_the_grids_own_first_column_records_only_that_it_spilled()
    {
        // A centred cell in column A overflows leftwards towards a side that has no cells: column A is
        // the grid's own first column, an edge the format draws and Excel cuts at as well.
        //
        // The rightward half of the same cell is the control, and it is why this shape is the one
        // worth siting the claim on: B and C admit, D holds a number and refuses, so §8.8 demonstrably
        // ran and a neighbour demonstrably took this cell's text. A silent `approximated` here
        // therefore cannot be silence because the section was never reached.
        CompatibilityReport report = Report(
            Of(
                [PlainRow(1, TestSheets.Text("A1", SpillsPastFourColumns), Number("D1", 1.0))],
                columns: [Narrow(1, 6)]),
            Aligned(HorizontalAlignment.Center));

        Spill(report, FeatureStatus.Rendered).Count.ShouldBe(1);

        NoApproximatedSpill(report);
    }

    [Fact]
    public void A_right_aligned_cell_in_the_grids_own_first_column_records_nothing()
    {
        // The same question with nothing admitted on either side: §8.8 step 1 gives a right-aligned
        // cell one direction, leftwards, and in column A that walk runs out of columns before it can
        // look at one.
        CompatibilityReport report = Report(
            Of(
                [PlainRow(1, TestSheets.Text("A1", SpillsPastFourColumns), Number("D1", 1.0))],
                columns: [Narrow(1, 6)]),
            Aligned(HorizontalAlignment.Right));

        NoApproximatedSpill(report);
    }

    /// <summary>
    /// Excel prints a page as a window on the sheet: a text that runs over the edge of one goes on on the next, to both
    /// sides, and one that begins outside the print area runs into it. Read off its pages.
    /// </summary>
    [Fact]
    public void A_text_goes_on_from_page_to_page()
    {
        string words = string.Join(' ', Enumerable.Range(1, 30).Select(static n => FormattableString.Invariant($"w{n:000}")));

        // Nine default columns of 52.08 pt stand on a page: A to I, J to R.
        double page = 9 * OnPaper.DefaultColumnPt;
        List<double?> left = TextOnPages([TestSheets.Text("B1", words)], HorizontalAlignment.General);
        left.Count.ShouldBe(2);
        left[1].ShouldNotBeNull().ShouldBe(left[0].ShouldNotBeNull() - page, 1e-6);

        List<double?> right = TextOnPages([TestSheets.Text("L1", words)], HorizontalAlignment.Right);
        right.Count.ShouldBe(2);
        right[0].ShouldNotBeNull().ShouldBe(right[1].ShouldNotBeNull() + page, 1e-6);

        List<double?> centred = TextOnPages([TestSheets.Text("J1", words)], HorizontalAlignment.Center);
        centred[0].ShouldNotBeNull().ShouldBe(centred[1].ShouldNotBeNull() + page, 1e-6);

        // Into an area that begins behind the text; and no further than a cell with a value, which an empty text is too.
        TextOnPages([TestSheets.Text("A1", words)], HorizontalAlignment.General, PrintArea("C1", "N1"))
            .ShouldAllBe(static x => x < 0.0);
        TextOnPages([TestSheets.Text("A1", words), TestSheets.Text("C1", string.Empty)], HorizontalAlignment.General, PrintArea("C1", "N1"))
            .ShouldAllBe(static x => x == null);

        // A text that ends before the page is not on it.
        TextOnPages([TestSheets.Text("H1", "short"), Number("T1", 1.0)], HorizontalAlignment.General)[1].ShouldBeNull();
    }

    /// <summary>
    /// A text is measured by the first page beside it, and the pages behind take its length from there. Each shows what it
    /// shows printed alone, where nothing is known from a page before.
    /// </summary>
    [Theory]
    [InlineData("General")]
    [InlineData("@")]
    [InlineData("\"before \"@\" and behind\"")]
    public void A_text_goes_on_over_the_pages_as_over_each_of_them_alone(string code)
    {
        // Eleven pages of nine default columns. The two texts in the middle of a row are of another length in each, so that
        // they end in every part of a page. A value in the first column of each page lets them go on there (§8.2).
        string numbers = string.Join(' ', Enumerable.Range(100, 60));
        Sheet sheet = Of(
        [
            .. Enumerable.Range(1, 40).Select(row => PlainRow(
                row,
                TestSheets.Text(FormattableString.Invariant($"A{row}"), "one"),
                TestSheets.Text(FormattableString.Invariant($"AD{row}"), numbers[..(70 + (4 * row))]),
                TestSheets.Text(FormattableString.Invariant($"BK{row}"), numbers[..(231 - (4 * row))]),
                TestSheets.Text(FormattableString.Invariant($"CQ{row}"), "two"))),
            PlainRow(41, [.. Enumerable.Range(0, 11).Select(static page => Number(new CellRef(41, (9 * page) + 1).ToA1(), 1.0))]),
        ]);
        foreach (HorizontalAlignment alignment in new[] { HorizontalAlignment.General, HorizontalAlignment.Right, HorizontalAlignment.Center })
        {
            StyleTable styles = Table(
                Xf(numberFormatId: 164) with { Alignment = CellAlignment.Default with { Horizontal = alignment } },
                new Dictionary<int, string> { [164] = code });

            string[][] together = [.. Pages(sheet, styles).Select(Texts)];

            together.Length.ShouldBe(11);
            together.Count(static page => page.Length > 30).ShouldBeGreaterThan(5, "the texts are on many pages");
            for (int page = 0; page < together.Length; page++)
            {
                DefinedName area = PrintArea(new CellRef(1, (9 * page) + 1).ToA1(), new CellRef(41, (9 * page) + 9).ToA1());
                together[page].ShouldBe(Texts(Pages(sheet, styles, area).ShouldHaveSingleItem()), $"page {page + 1}, {alignment}");
            }
        }

        static string[] Texts(IrPage page) =>
            [.. page.Ops.OfType<IrTextOp>().Select(static text => FormattableString.Invariant($"{text.XPt:F3} {text.YBaselinePt:F3} {text.Unicode}"))];
    }

    /// <summary>
    /// The length of a text is that of one cell of one sheet: the same cell of the next sheet, over a narrower column, goes on
    /// on the page behind although the one before it ended in its own.
    /// </summary>
    [Fact]
    public void A_text_is_as_long_on_a_sheet_as_when_that_sheet_is_printed_alone()
    {
        const string Long = "a text that runs on and on over the page";
        Sheet wide = Of(Filled(), columns: [TestSheets.ColumnsOfWidth(1, 7, 3.0), TestSheets.ColumnsOfWidth(8, 8, 55.0)]);
        Sheet narrow = Of(Filled(), name: "Sheet2", index: 1);
        StyleTable styles = Table(Xf(numberFormatId: 49), numberFormats: null);

        string[] ofWide = Texts([wide]);
        string[] ofNarrow = Texts([narrow]);

        ofWide.ShouldBe([Long, "next", "last"]);
        ofNarrow.ShouldBe([Long, Long, "next", "last"]);
        Texts([wide, narrow]).ShouldBe([.. ofWide, .. ofNarrow]);
        Texts([narrow, wide]).ShouldBe([.. ofNarrow, .. ofWide]);

        static Row[] Filled() => [PlainRow(1, TestSheets.Text("H1", Long), TestSheets.Text("T1", "last")), PlainRow(2, TestSheets.Text("J2", "next"))];

        string[] Texts(Sheet[] sheets)
        {
            var report = new ReportBuilder(LayoutEngineRun.Messages);
            using var text = TextStage.Create(report);
            return [.. new LayoutEngine(Inputs(styles, text))
                .Layout(Workbook(sheets[0]) with { Sheets = sheets }, LayoutEngineRun.Options, report).Ir.Pages
                .SelectMany(static page => page.Ops.OfType<IrTextOp>()).Select(static op => op.Unicode)];
        }
    }

    /// <summary>
    /// A short text and one value far to the right of it: the pages between show nothing of the text, whatever its format,
    /// and cost no more than under General. Laid out for each of them, the time grew with the square of the columns.
    /// </summary>
    /// <param name="titles">Whether the page repeats columns, which ask about a text beside them as well.</param>
    /// <param name="alignment">Its alignment; a right-aligned one runs to the left, and the value is there.</param>
    /// <param name="first">The first column of every row that holds a text.</param>
    /// <param name="second">The second one.</param>
    [Theory]
    [InlineData(false, HorizontalAlignment.General, "A", "B")]
    [InlineData(false, HorizontalAlignment.Right, "ZY", "ZZ")]
    [InlineData(false, HorizontalAlignment.Center, "A", "ZZ")]
    [InlineData(false, HorizontalAlignment.CenterContinuous, "A", "ZZ")]
    [InlineData(true, HorizontalAlignment.Right, "K", "ZZ")]
    public void A_page_that_a_text_does_not_reach_costs_nothing_under_any_format(
        bool titles, HorizontalAlignment alignment, string first, string second)
    {
        DefinedName[] names = titles ? [TitleColumns("A", "B")] : [];
        Sheet sheet = Of(
        [
            PlainRow(1, Number("A1", 1.0), Number("ZZ1", 1.0)),
            .. Enumerable.Range(2, 20).Select(row => PlainRow(
                row,
                TestSheets.Text(FormattableString.Invariant($"{first}{row}"), "wider than its column"),
                TestSheets.Text(FormattableString.Invariant($"{second}{row}"), "wider than its column"))),
        ]);

        Bytes(numberFormatId: 0);
        long general = Bytes(numberFormatId: 0);

        Bytes(numberFormatId: 49).ShouldBeLessThan(general + (general / 4));

        long Bytes(int numberFormatId)
        {
            CellFormat format = Xf(numberFormatId: numberFormatId) with { Alignment = CellAlignment.Default with { Horizontal = alignment } };
            long before = GC.GetAllocatedBytesForCurrentThread();
            Pages(sheet, format, names).Count.ShouldBeGreaterThan(70);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    /// <summary>A range is laid out over the columns and rows outside the print area too. Read off Excel's pages.</summary>
    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void A_merged_title_keeps_its_place_where_only_a_part_of_it_is_printed(HorizontalAlignment alignment)
    {
        string words = new('x', 60);
        double whole = Only(PrintArea("A1", "H1"));

        Only(PrintArea("C1", "H1")).ShouldBe(whole - (2.0 * OnPaper.DefaultColumnPt), 1e-6);
        Only(PrintArea("A1", "F1")).ShouldBe(whole, 1e-6);

        double Only(DefinedName area) =>
            Pages(Of([PlainRow(1, TestSheets.Text("A1", words))], merges: [Range("A1", "H1")]), Aligned(alignment), area)
                .ShouldHaveSingleItem().Ops.OfType<IrTextOp>().ShouldHaveSingleItem().XPt;
    }

    /// <summary>The same down the sheet: of a text at the foot of a range nothing is to be seen where the area ends above it.</summary>
    [Fact]
    public void A_merged_text_at_the_foot_of_its_range_stays_there_where_the_print_area_ends_above()
    {
        double whole = Only(PrintArea("A1", "A9"));

        Only(PrintArea("A1", "A4")).ShouldBe(whole, 1e-6);
        (whole - Only(PrintArea("A4", "A9"))).ShouldBe(3.0 * SheetGridBuilder.DefaultRowHeightPt(
            Of().Format, PrintedGrid.For(LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt)), 1e-6);

        double Only(DefinedName area) =>
            Pages(Of([PlainRow(1, TestSheets.Text("A1", "Foot"))], merges: [Range("A1", "A9")]), Xf(), area)
                .ShouldHaveSingleItem().Ops.OfType<IrTextOp>().ShouldHaveSingleItem().YBaselinePt;
    }

    [Fact]
    public void A_gridline_a_text_runs_over_is_left_out_in_that_row()
    {
        // Excel draws no line through a text. Row 1 holds one that ends in C; row 2 fills four columns.
        Sheet sheet = Of(
        [
            PlainRow(1, TestSheets.Text("A1", new string('x', 24))),
            PlainRow(2, TestSheets.Text("A2", "x"), Number("D2", 1.0)),
        ]) with
        { Print = PageSetupRun.Print() with { PrintOptions = new PrintOptions(null, null, Gridlines: true, Headings: null) } };
        IrLineOp[] lines = [.. Ops(sheet, Table(Xf(), numberFormats: null)).OfType<IrLineOp>()
            .Where(static line => line.X1 == line.X2 && line.WidthPt == LayoutConstants.GridlineWidthPt)];
        double top = lines.Min(static line => line.Y1);

        lines.Count(line => line.Y1 > top).ShouldBe(5);
        lines.Count(line => line.Y1 == top).ShouldBe(3, "the two between A, B and C are under the text");
    }

    /// <summary>
    /// Of a text that stands on one line Excel prints the first 1,024 characters, and as many pages as those need: the
    /// numbers 0000 to 0204 of each of these, five characters to a number (measured, build 16.0.20625).
    /// </summary>
    /// <param name="cell">The cell of the text.</param>
    /// <param name="horizontal">Its alignment.</param>
    /// <param name="length">Its length.</param>
    /// <param name="pages">How many pages Excel prints.</param>
    /// <param name="last">The last number on them.</param>
    [Theory]
    [InlineData("A1", HorizontalAlignment.General, 1020, 11, "0203")]
    [InlineData("A1", HorizontalAlignment.General, 1024, 11, "0204")]
    [InlineData("A1", HorizontalAlignment.General, 3000, 11, "0204")]
    [InlineData("C1", HorizontalAlignment.Center, 3000, 6, "0204")]
    public void A_text_on_one_line_ends_after_1024_characters(
        string cell, HorizontalAlignment horizontal, int length, int pages, string last)
    {
        string numbers = string.Concat(Enumerable.Range(0, length).Select(static n => n.ToString("0000 ", CultureInfo.InvariantCulture)))[..length];

        IReadOnlyList<IrPage> printed = Pages([TestSheets.Text(cell, numbers)], Aligned(horizontal));

        printed.Count.ShouldBe(pages);
        string.Concat(printed[^1].Ops.OfType<IrTextOp>().Select(static op => op.Unicode)).TrimEnd().ShouldEndWith(last);
    }

    [Fact]
    public void A_wrapped_text_is_printed_past_1024_characters()
    {
        string numbers = string.Concat(Enumerable.Range(0, 400).Select(static n => n.ToString("0000 ", CultureInfo.InvariantCulture)));

        // In a column so wide that all its lines have room in the highest row there is.
        IReadOnlyList<IrOp> printed = Ops(
            Of([PlainRow(1, TestSheets.Text("A1", numbers))], columns: [Sliver(1, 1) with { WidthChars = 85.0 }]),
            Decorated(Xf() with { Alignment = CellAlignment.Default with { WrapText = true, Vertical = VerticalAlignment.Bottom } }));

        string.Concat(printed.OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldContain("0399");
    }

    /// <summary>
    /// How many pages Excel prints for one letter behind an indent. It keeps the indent in a byte: 300 is 44, 1000 is
    /// 232 and 100000 is 160 (measured, build 16.0.20625).
    /// </summary>
    /// <param name="indent">The indent the file states.</param>
    /// <param name="pages">How many pages Excel prints.</param>
    [Theory]
    [InlineData(15, 1)]
    [InlineData(250, 5)]
    [InlineData(255, 5)]
    [InlineData(256, 1)]
    [InlineData(300, 1)]
    [InlineData(1000, 4)]
    [InlineData(100000, 3)]
    public void An_indent_takes_no_more_pages_than_in_Excel(int indent, int pages) =>
        Pages(
            [TestSheets.Text("A1", "x")],
            Xf() with { Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Left, Indent = indent } })
            .Count.ShouldBe(pages);

    /// <summary>
    /// A text ends with its last character, also where that shows nothing: a database fills a column of a fixed width
    /// up with blanks, and Excel prints the pages they reach (measured, build 16.0.20625).
    /// </summary>
    /// <param name="shown">What can be seen of the text.</param>
    /// <param name="filler">The character behind it.</param>
    /// <param name="count">How many of them.</param>
    /// <param name="pages">How many pages Excel prints.</param>
    [Theory]
    [InlineData("Name", ' ', 100, 1)]
    [InlineData("Name", ' ', 200, 2)]
    [InlineData("Name", ' ', 1000, 6)]
    [InlineData("", ' ', 250, 2)]
    [InlineData("", ' ', 3000, 6)]
    [InlineData("Name", ' ', 250, 2)]
    [InlineData("x", '\t', 300, 4)]
    public void Blanks_at_the_end_of_a_text_take_the_pages_they_take_in_Excel(string shown, char filler, int count, int pages) =>
        Pages([TestSheets.Text("A1", shown + new string(filler, count))], Xf()).Count.ShouldBe(pages);

    /// <summary>Where the one text of a row begins on each page, or <see langword="null"/> where it does not stand.</summary>
    private static List<double?> TextOnPages(Cell[] cells, HorizontalAlignment horizontal, params DefinedName[] names) =>
        [.. Pages(cells, Aligned(horizontal), names).Select(static page => page.Ops.OfType<IrTextOp>()
            .Where(static op => op.Unicode.Length > 1).Select(static op => (double?)op.XPt).SingleOrDefault())];

    /// <summary>The pages of a sheet that holds one row, every cell in one format.</summary>
    private static IReadOnlyList<IrPage> Pages(Cell[] cells, CellFormat format, params DefinedName[] names) =>
        Pages(Of([PlainRow(1, cells)]), format, names);

    private static IReadOnlyList<IrPage> Pages(Sheet sheet, CellFormat format, params DefinedName[] names) =>
        Pages(sheet, Table(format, numberFormats: null), names);

    private static IReadOnlyList<IrPage> Pages(Sheet sheet, StyleTable styles, params DefinedName[] names)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        return new LayoutEngine(Inputs(styles, text)).Layout(
            Workbook(sheet, names),
            LayoutEngineRun.Options,
            report).Ir.Pages;
    }

    [Fact]
    public void A_right_aligned_first_cell_spills_into_the_empty_columns_before_it()
    {
        // The printed range begins at A1 (FS-03 §4.2), so the empty columns before a sheet's first cell
        // are on the page and take its text, as they do in Excel. The text is still wider than the two of
        // them, and that clip is at column A: an edge the format draws.
        CompatibilityReport report = Report(
            Of([PlainRow(1, TestSheets.Text("C1", SpillsPastFourColumns))], columns: [Narrow(1, 6)]),
            Aligned(HorizontalAlignment.Right));

        FeatureEntry spilled = Spill(report, FeatureStatus.Rendered);
        spilled.Count.ShouldBe(1);
        spilled.Locations.ShouldHaveSingleItem().Ref.ShouldBe("C1");

        NoApproximatedSpill(report);
    }

    /// <summary>An <c>xf</c> stating one <c>@horizontal</c> and nothing else (FS-01 §6.8).</summary>
    /// <param name="horizontal">The alignment §8.2 resolves and §8.8 step 1 reads a direction off.</param>
    /// <returns>The format.</returns>
    private static CellFormat Aligned(HorizontalAlignment horizontal) =>
        Xf() with { Alignment = CellAlignment.Default with { Horizontal = horizontal } };

    /// <summary>Asserts that no cell of a run records a text lost at the end of the range.</summary>
    /// <param name="report">The sealed report.</param>
    private static void NoApproximatedSpill(CompatibilityReport report) => report.Features.ShouldNotContain(
        entry => string.Equals(entry.Id, Features.F_LAY_Spill, StringComparison.Ordinal)
            && entry.Status == FeatureStatus.Approximated);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> over one rectangle (FS-03 §4.1).</summary>
    /// <param name="from">The top-left cell.</param>
    /// <param name="to">The bottom-right cell.</param>
    /// <returns>The name, on the sheet <see cref="TestSheets.Of"/> builds.</returns>
    private static DefinedName PrintArea(string from, string to) => new(
        DefinedName.PrintArea,
        LocalSheetId: 0,
        "Sheet1!$" + from + ":$" + to,
        [new NameArea("Sheet1", NameAreaKind.Rectangle, TestSheets.Range(from, to))]);

    /// <summary>The columns every page of the sheet repeats (FS-03 §6.1).</summary>
    private static DefinedName TitleColumns(string from, string to) => new(
        DefinedName.PrintTitles,
        LocalSheetId: 0,
        "Sheet1!$" + from + ":$" + to,
        [new NameArea("Sheet1", NameAreaKind.ColumnRange, TestSheets.Range(from + "1", to + CellRef.MaxRow.ToString(CultureInfo.InvariantCulture)))]);

    /// <summary>A cell whose text is several runs, each with its own overrides (FS-01 §5).</summary>
    /// <param name="runs">The runs' characters and what each overrides on the cell font.</param>
    /// <returns>The cell, stating no <c>@s</c> of its own.</returns>
    private static Cell Runs(params (string Text, RunProperties? Props)[] runs) => new(
        Ref("A1"),
        new ModelValue.Text(new RichText([.. runs.Select(static run => new RichRun(run.Text, run.Props))])),
        XfIndex: null,
        Formula: null);

    /// <summary>Where the first text op of a one-cell sheet starts, under one alignment and indent.</summary>
    /// <remarks>
    /// The first and not the only one: §8.2's <c>fill</c> row draws several copies, and the leftmost
    /// is the one its "left-packed from the left inner edge" places.
    /// </remarks>
    /// <param name="horizontal">The alignment the cell states.</param>
    /// <param name="indent">The <c>alignment/@indent</c> it states.</param>
    /// <returns>The pen's <c>x</c>, in points.</returns>
    private static double FirstPen(HorizontalAlignment horizontal, int indent) =>
        Ops(TestSheets.Text("A1", IndentProbe), Indented(horizontal, indent))
            .OfType<IrTextOp>()
            .First()
            .XPt;

    /// <summary>The advance width of the one op a cell draws — what the cell font makes of its text.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="format">Its effective format.</param>
    /// <returns>The advance, in points.</returns>
    private static double Advance(Cell cell, CellFormat format) =>
        OneOp(cell, format).Op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>Where the first line a wrapped cell draws sits, in the page's points.</summary>
    /// <param name="format">The cell's effective format.</param>
    /// <param name="code">The code the workbook declares for <see cref="SkipFormatId"/>.</param>
    /// <returns>The first text op's baseline.</returns>
    /// <remarks>
    /// The first op in the IR's own order is the first line's: <c>Pieces.Place</c> is called per
    /// line, in order, and a line that draws nothing contributes no op — which is exactly what makes
    /// this able to see a blank line ahead of the text.
    /// </remarks>
    private static double FirstBaseline(CellFormat format, IReadOnlyDictionary<int, string> code) =>
        Ops(TestSheets.Text("A1", "7"), format, numberFormats: code)
            .OfType<IrTextOp>()
            .First()
            .YBaselinePt;

    /// <summary>
    /// Each line a wrapped text cell draws in <see cref="NarrowChars"/>'s column, as the span its
    /// ops occupy — so a test can ask §8.5 step 2's question of the line and not of one piece of it.
    /// </summary>
    /// <param name="code">The code the workbook declares for <see cref="SkipFormatId"/>.</param>
    /// <param name="horizontal">
    /// The alignment the cell states. The default is <c>right</c>, which places a block
    /// from the cell's RIGHT edge — so a line wider than the box hangs off the <b>left</b>, and a
    /// leading FS-02 §17 skip's overflow then falls where the skip draws nothing and no glyph is
    /// outside. Pass <c>left</c> to see that arm.
    /// </param>
    /// <returns>The lines, top to bottom, each as its leftmost pen and its rightmost glyph's end.</returns>
    /// <remarks>
    /// Grouped by baseline, because that is what makes a line one: §8.2 places each of §8.5's lines
    /// separately but every op of one line is drawn on the single <c>y</c> §8.3 gave it, and a line
    /// a skip divides is more than one op.
    /// </remarks>
    private static IReadOnlyList<(double Left, double Right)> WrappedLines(
        IReadOnlyDictionary<int, string> code,
        HorizontalAlignment horizontal = HorizontalAlignment.Right) =>
    [
        .. Ops(
            TestSheets.Text("A1", "7"),
            Xf(numberFormatId: SkipFormatId) with
            {
                Alignment = CellAlignment.Default with { WrapText = true, Horizontal = horizontal },
            },
            numberFormats: code)
            .OfType<IrTextOp>()
            .GroupBy(static op => op.YBaselinePt)
            .OrderBy(static line => line.Key)
            .Select(static line => (line.Min(static op => op.XPt), line.Max(VisibleRight))),
    ];

    /// <summary>Where the visible text of an op ends: the space a line is broken at hangs over the edge (§8.5).</summary>
    private static double VisibleRight(IrTextOp op) =>
        Right(op) - op.Glyphs.TakeLast(op.Unicode.Length - op.Unicode.TrimEnd(' ').Length).Sum(static glyph => glyph.AdvPt);

    /// <summary>An xf that meets §8.7's three preconditions and states nothing else.</summary>
    /// <param name="numberFormatId">The <c>@numFmtId</c>, for a display wider than the default code's.</param>
    /// <returns>The format.</returns>
    private static CellFormat ShrinkXf(int numberFormatId = 0) =>
        Xf(numberFormatId: numberFormatId) with { Alignment = CellAlignment.Default with { ShrinkToFit = true } };

    /// <summary>An xf stating a horizontal alignment and an indent, and nothing else.</summary>
    /// <param name="horizontal">The alignment.</param>
    /// <param name="indent">The indent count.</param>
    /// <returns>The format.</returns>
    private static CellFormat Indented(HorizontalAlignment horizontal, int indent) =>
        Xf() with { Alignment = CellAlignment.Default with { Horizontal = horizontal, Indent = indent } };

    /// <summary>An xf that meets §8.7's three preconditions and states one of §8.4's indentable rows.</summary>
    /// <param name="horizontal">The alignment the cell states.</param>
    /// <param name="indent">The <c>alignment/@indent</c> it states.</param>
    /// <returns>The format.</returns>
    private static CellFormat ShrinkIndented(HorizontalAlignment horizontal, int indent) =>
        Xf() with
        {
            Alignment = CellAlignment.Default with
            {
                Horizontal = horizontal,
                Indent = indent,
                ShrinkToFit = true,
            },
        };

    /// <summary>The one op a numeric cell draws under one alignment and one <see cref="SkipFormatId"/> code.</summary>
    /// <param name="horizontal">The alignment the cell states.</param>
    /// <param name="code">The code the workbook declares for <see cref="SkipFormatId"/>.</param>
    /// <returns>The text op.</returns>
    private static IrTextOp Skipped(HorizontalAlignment horizontal, IReadOnlyDictionary<int, string> code) =>
        OneOp(
            Number("A1", 7.0),
            Xf(numberFormatId: SkipFormatId) with { Alignment = CellAlignment.Default with { Horizontal = horizontal } },
            numberFormats: code).Op;

    /// <summary>Where an op's last glyph ends — its pen plus every advance it carries.</summary>
    /// <param name="op">The op.</param>
    /// <returns>The right edge, in the page's points.</returns>
    private static double Right(IrTextOp op) => op.XPt + op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>
    /// A Thai run with no space in it — one UAX #14 break-unit however long it grows, because the
    /// annex leaves the interior opportunities to a dictionary (FS-06 §12).
    /// </summary>
    /// <remarks>
    /// Declared as escapes rather than as the characters, for the reason <c>TXT/linebreak-uax14</c>
    /// declares its no-break space that way: what a test means has to be a property of its
    /// declaration and not of what a font drew in someone's terminal. These are the Thai consonants
    /// U+0E01, U+0E02, U+0E04, U+0E07, U+0E08 and U+0E09 — all <c>Lo</c>, so LB1 resolves each to
    /// <c>AL</c> rather than to the <c>CM</c> a Thai vowel sign would take, and each is a base
    /// character the script question is asked of directly.
    /// </remarks>
    private const string DictionaryRun = "\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09";

    /// <summary>Three space-separated Thai words, each narrow enough for the column.</summary>
    private const string DictionaryWords = "\u0E01\u0E02 \u0E04\u0E07 \u0E08\u0E09";

    /// <summary>One Thai word that fits <see cref="NarrowInnerWidth"/> whole.</summary>
    private const string DictionaryShort = "\u0E01\u0E02";

    /// <summary>A Khmer run — the second dictionary script, for the detail's list.</summary>
    private const string KhmerRun = "\u1780\u1781\u1782";

    /// <summary>The UCD <c>Script</c> value <see cref="LineBreaker.DictionaryScripts"/> answers for Thai.</summary>
    private const string ThaiScript = "Thai";

    /// <summary>The same for Khmer.</summary>
    private const string KhmerScript = "Khmer";

    /// <summary>§8.5 step 1's break character — "literal LF (U+000A) … always ends a line".</summary>
    private const string HardBreak = "\u000A";

    /// <summary>An xf that states nothing but §8.5's own trigger.</summary>
    /// <returns>The format.</returns>
    private static CellFormat Wrapped() =>
        Xf() with { Alignment = CellAlignment.Default with { WrapText = true } };

    /// <summary>
    /// Each line a wrapped text cell draws in <see cref="NarrowChars"/>'s column, as the span its ops
    /// occupy — <see cref="WrappedLines"/>'s question for a cell whose display is one stretch.
    /// </summary>
    /// <param name="text">The cell's text.</param>
    /// <returns>The lines, top to bottom, each as its leftmost pen and its rightmost glyph's end.</returns>
    private static IReadOnlyList<(double Left, double Right)> WrappedText(string text) =>
    [
        .. Ops(TestSheets.Text("A1", text), Wrapped())
            .OfType<IrTextOp>()
            .GroupBy(static op => op.YBaselinePt)
            .OrderBy(static line => line.Key)
            .Select(static line => (line.Min(static op => op.XPt), line.Max(VisibleRight))),
    ];

    /// <summary>
    /// The text each line a wrapped cell draws carries, top to bottom — <see cref="WrappedText"/>'s
    /// question asked of the characters instead of the geometry.
    /// </summary>
    /// <param name="text">The cell's text.</param>
    /// <returns>One string per drawn line, in paint order.</returns>
    /// <remarks>
    /// A line's ops are concatenated rather than taken one to a line: a line whose runs differ in
    /// style is several ops, and WHERE step 2 divided is a fact about the line and not about how many
    /// pieces the shaper made of it.
    /// </remarks>
    private static IReadOnlyList<string> WrappedLinesOf(string text) =>
    [
        .. Ops(TestSheets.Text("A1", text), Wrapped())
            .OfType<IrTextOp>()
            .GroupBy(static op => op.YBaselinePt)
            .OrderBy(static line => line.Key)
            .Select(static line => string.Concat(line.OrderBy(static op => op.XPt).Select(static op => op.Unicode))),
    ];

    /// <summary>The one aggregate a feature has in a report.</summary>
    /// <param name="report">The sealed report.</param>
    /// <param name="featureId">The feature id.</param>
    /// <returns>Its entry.</returns>
    private static FeatureEntry Occurrence(CompatibilityReport report, string featureId) =>
        report.Features
            .Where(entry => string.Equals(entry.Id, featureId, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>One feature's status in the report one cell produces, or <see langword="null"/>.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="format">Its effective format.</param>
    /// <param name="id">The feature id.</param>
    /// <returns>The status, or <see langword="null"/> where the run recorded no entry for it.</returns>
    private static FeatureStatus? Status(Cell cell, CellFormat format, string id) =>
        Status(Report(cell, format), id);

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

    private static IReadOnlyList<IrOp> Ops(Sheet sheet, StyleTable styles) => PageOps(sheet, styles).ShouldHaveSingleItem();

    /// <summary>What a sheet draws, page by page.</summary>
    private static IReadOnlyList<IReadOnlyList<IrOp>> PageOps(Sheet sheet, StyleTable styles)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutResult result = new LayoutEngine(Inputs(styles, text)).Layout(
            Workbook(sheet),
            LayoutEngineRun.Options,
            report);

        return [.. result.Ir.Pages.Select(static page => page.Ops)];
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

    /// <summary>The report a sheet of more than one cell produces, under one xf.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="format">The format every cell of it resolves to.</param>
    /// <param name="definedNames">
    /// The workbook's <c>definedNames</c> — FS-03 §4.1's <c>_xlnm.Print_Area</c> among them; none
    /// when omitted, which is the §4.2 used-range route.
    /// </param>
    /// <returns>The sealed report.</returns>
    /// <remarks>
    /// The one-cell overload above cannot see an aggregate: FS-09 §6 aggregates occurrences by
    /// (id, status) across the conversion, so what a second cell does to the first one's entry is a
    /// fact only a sheet can state.
    /// </remarks>
    private static CompatibilityReport Report(
        Sheet sheet,
        CellFormat format,
        IReadOnlyList<DefinedName>? definedNames = null)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        new LayoutEngine(Inputs(Table(format, numberFormats: null), text)).Layout(
            Workbook(sheet, definedNames),
            LayoutEngineRun.Options,
            report);

        return LayoutReport.Seal(report);
    }

    /// <summary>The report a sheet produces under a stated style table — one with a decorated font.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The table its cells resolve through.</param>
    /// <returns>The sealed report.</returns>
    private static CompatibilityReport Report(Sheet sheet, StyleTable styles)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        new LayoutEngine(Inputs(styles, text)).Layout(
            Workbook(sheet),
            LayoutEngineRun.Options,
            report);

        return LayoutReport.Seal(report);
    }

    /// <summary>Every warning code one conversion recorded, in the report's own order.</summary>
    private static IReadOnlyList<string> Codes(CompatibilityReport report) =>
        [.. report.Warnings.Select(static warning => warning.Code)];

    /// <summary>
    /// The <b>W3xxx</b> codes a conversion recorded — the range FS-00 §8 gives FS-03 — so an
    /// assertion can be exact about this module without restating FS-06's.
    /// </summary>
    /// <remarks>
    /// Every run through this rig carries FS-06 §3's W5002: the Normal font is Calibri and the
    /// bundled metric-compatible face is Carlito, so the substitution is announced once per
    /// conversion whatever the cell does. Asserting `ShouldBeEmpty` over all codes would therefore
    /// pin that unrelated fact into six §8 tests, and any FS-06 row added later would red them.
    /// </remarks>
    private static IReadOnlyList<string> LayoutCodes(CompatibilityReport report) =>
        [.. Codes(report).Where(static code => code.StartsWith("W3", StringComparison.Ordinal))];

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

    /// <summary>A one-cell sheet on a narrow column, at a stated <c>pageSetup/@scale</c>.</summary>
    /// <param name="cell">The cell, in A1.</param>
    /// <param name="scale">The percentage, inside §5.3's 10–400 so that nothing is clamped.</param>
    /// <returns>The sheet.</returns>
    private static Sheet Sheet(Cell cell, int scale) =>
        Of([PlainRow(1, cell)], columns: [Narrow(1, 1)]) with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = scale }),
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

    private static WorkbookModel Workbook(Sheet sheet, IReadOnlyList<DefinedName>? definedNames = null) => new(
        DateSystem.Date1900,
        [sheet],
        DefinedNames: definedNames ?? [],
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

    /// <summary>
    /// A column narrower than §8.1's own insets, so that <c>wIn</c> is negative — the one width at
    /// which a span computed as <c>wIn − indent</c> is not a length.
    /// </summary>
    /// <param name="min">The first column of the span.</param>
    /// <param name="max">The last.</param>
    /// <returns>The span.</returns>
    /// <remarks>
    /// Not hidden and not width 0: §2.4's hidden column and its zero-width neighbour are skipped
    /// before §8 is asked anything, so neither reaches this arm. A stated width this small resolves
    /// through §2.2's own formula to a column of a single 96-dpi pixel — 0.75 pt, against 3 pt of
    /// insets — which is a column a person really can drag a boundary to.
    /// </remarks>
    private static ColumnSpan Sliver(int min, int max) => new(
        min,
        max,
        0.1,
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
