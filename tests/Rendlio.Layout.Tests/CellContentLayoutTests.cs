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

    /// <summary>The Open-decisions row §8.8's clip is recorded against.</summary>
    private const string OpenRow = "OPEN-46";

    /// <summary>A column narrow enough that a five-digit number's formatted width exceeds it.</summary>
    private const double NarrowChars = 3.7109375;

    /// <summary>What <see cref="NarrowChars"/> resolves to at MDW 7: 26 px, 19.5 pt.</summary>
    private const double NarrowWidthPt = 19.5;

    /// <summary>§8.1's <c>wIn</c> for that column — 16.5 pt, read off the section's own arithmetic.</summary>
    private static readonly double NarrowInnerWidth = ContentGeometry.InnerWidth(NarrowWidthPt);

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
    /// <see cref="SkipSubject"/> for an <c>InlineData</c> code, which has to be a constant expression
    /// — and a <c>const char</c> concatenated into a string is not one. The two are pinned equal by
    /// the theory that reads this, so they cannot drift apart.
    /// </summary>
    private const string SkipSubjectText = "W";

    /// <summary>
    /// The value the §8.7 indent pair puts in the narrow column: four digits, which do not fit it at
    /// the Normal font's size with or without an indent, so both arms of the pair are searched.
    /// </summary>
    private const double ShrinkIndentProbe = 1234.0;

    /// <summary>
    /// The value the §8.1 budget-plus-indent pair puts in the narrow column: three digits, 16.726 pt
    /// against a 16.5 pt box. That is 0.226 pt over on a 5.5752 pt digit, so §8.1's budget rescues it
    /// flush — and the same cell one indent unit in would be clipped past a whole digit, which is the
    /// pair.
    /// </summary>
    private const double BudgetIndentProbe = 123.0;

    /// <summary>
    /// The indent that pair states — <b>one</b> unit, which at 7.460 pt is already wider than the
    /// 5.5752 pt digit §8.10 would take off the leading edge, so a second unit would add nothing to
    /// what the test says.
    /// </summary>
    private const int BudgetIndentUnits = 1;

    /// <summary>
    /// A code whose display is <b>two</b> stretches of text with an FS-02 §17 skip between them — the
    /// one shape that makes §8.5 step 2 run twice on one cell.
    /// </summary>
    /// <remarks>
    /// Single letters separated by spaces, so UAX #14 gives the fill many opportunities and a break
    /// falls near the seam whatever the face's advances are; the trailing space before the skip and
    /// before the placeholder is what LB7 glues each unit to.
    /// </remarks>
    private static readonly IReadOnlyDictionary<int, string> DividedByASkip = new Dictionary<int, string>
    {
        [SkipFormatId] = "\"a b c d e f \"_" + SkipSubject + "\"g h i j k l \"0",
    };

    /// <summary>The same characters in one stretch — <see cref="DividedByASkip"/>'s control.</summary>
    private static readonly IReadOnlyDictionary<int, string> UndividedBySkip = new Dictionary<int, string>
    {
        [SkipFormatId] = "\"a b c d e f g h i j k l \"0",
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
    public void A_wrapped_cell_is_never_hashed_and_a_shrink_cell_is_hashed_only_when_no_size_fits()
    {
        // §8.1's preconditions: "not wrapped, no shrink-that-fits". The second is an answer §8.7
        // supplies and not a flag on the alignment — a cell whose number the shrink search can size
        // down is drawn small, and one whose number will not fit at any size §8.7 will draw is
        // hashed like any other. Both arms of that clause, at the seam:
        CellContentLayout.HashRuleApplies(CellAlignment.Default, shrinkThatFits: false).ShouldBeTrue();
        CellContentLayout
            .HashRuleApplies(CellAlignment.Default with { WrapText = true }, shrinkThatFits: false)
            .ShouldBeFalse();
        CellContentLayout
            .HashRuleApplies(CellAlignment.Default with { ShrinkToFit = true }, shrinkThatFits: true)
            .ShouldBeFalse();
        CellContentLayout
            .HashRuleApplies(CellAlignment.Default with { ShrinkToFit = true }, shrinkThatFits: false)
            .ShouldBeTrue();

        (IrTextOp wrapped, _) = OneOp(
            Number("A1", 123456789012345.0),
            Xf() with { Alignment = CellAlignment.Default with { WrapText = true } });

        wrapped.Unicode.ShouldNotContain("#");

        // And through the engine: the same fifteen digits in the same narrow column, now with
        // shrinkToFit. §8.7 finds a size that carries them, so the cell keeps its digits — the arm
        // that hashed before §8.7 could be asked.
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

        double innerLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt;

        (IrTextOp op, IReadOnlyList<IrOp> ops) = OneOp(
            Number("A1", 1234567890.0),
            ShrinkXf(SkipFormatId),
            numberFormats: code);

        op.XPt.ShouldBeGreaterThanOrEqualTo(innerLeft - LayoutConstants.Eps);
        Right(op).ShouldBeLessThanOrEqualTo(innerLeft + NarrowInnerWidth + LayoutConstants.Eps);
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

    [Theory]
    [InlineData(0x05D0, "Liberation Sans")]
    [InlineData(0x65E5, "Carlito")]
    public void The_measurement_that_decides_the_hash_still_reports_the_families_the_page_never_shows(
        int codePoint,
        string hopped)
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
        // the page earns: those `#` are Carlito standing in for Calibri. `rendered` per FS-06 §3.1 —
        // the substitute states Calibri's advances, so the column this cell was too narrow for is
        // the width it would have been — and therefore the control claims no deviation at all.
        control.Fonts.Substitutions.ShouldHaveSingleItem().Reason.ShouldBe(FontSubstitutionReason.MetricSubstitute);
        Codes(control).ShouldNotContain("W5003");
        control.Feature(Features.F_TXT_Resolution, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        control.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldBeNull();

        // The same page, measured through a literal the cell's own face does not cover, earns a
        // second Calibri row whose only new content is a reason no drawn glyph asked for, a W5003
        // ("fell back to") for a page that fell back to nothing, and one occurrence more than the
        // sheet has cells. Since FS-06 §3.1 grades the two reasons apart, that second row is also
        // the page's only `approximated` occurrence, standing for a drift no drawn glyph took.
        //
        // Which family §6.4 hops to is the row's parameter and not a constant, because ADR-018 gave
        // the chain somewhere to go for one of the two: Liberation Sans covers Hebrew, so the U+05D0
        // row hops there; nothing bundled covers U+65E5, so that row ends at the last resort, which
        // is the Carlito the cell was already using. The finding is the same either way — a
        // substitution row for a family the page never shows — and naming the family keeps it from
        // being satisfiable by a chain that had stopped hopping at all.
        hashed.Fonts.Substitutions.Select(static substitution => substitution.Reason)
            .ShouldBe([FontSubstitutionReason.MetricSubstitute, FontSubstitutionReason.Fallback]);
        hashed.Fonts.Substitutions.ShouldAllBe(static substitution =>
            string.Equals(substitution.Requested, "Calibri", StringComparison.Ordinal));
        hashed.Fonts.Substitutions.Select(static substitution => substitution.Used)
            .ShouldBe(["Carlito", hopped]);
        Codes(hashed).ShouldContain("W5003");
        hashed.Feature(Features.F_TXT_Resolution, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        hashed.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);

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
    public void A_hard_break_records_F_LAY_wrap_even_where_the_cell_never_asked_to_wrap()
    {
        // §8.5 is "Wrapping and line breaking" and its step 1 is the hard break, so the id covers a
        // cell divided at an LF with wrapText=0. That division is provisional under OPEN-7 and is
        // `rendered` all the same — the disposition F-LAY-indent already takes under OPEN-2, because
        // what the row leaves open is which behaviour Excel has and not whether this one is faithful.
        Status(TestSheets.Text("A1", "a\nb"), Xf(), Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);

        // The control: an undivided cell that never asked to wrap has no §8.5 decision to record.
        Status(TestSheets.Text("A1", "ab"), Xf(), Features.F_LAY_Wrap).ShouldBeNull();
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
    public void A_justify_cell_carries_its_own_M4_fallback_and_section_8_5s_entry_separately()
    {
        // §8.2's justify row implies wrap, so such a cell reaches §8.5 and is filled there — the
        // "+wrap" half of the row's documented fallback, now that the fill exists — while §8.2's own
        // M4 fallback keeps the W3010 and the `F-LAY-halign-justify` approximation the §8.1–§8.4
        // sibling records. Two decisions, two entries, one cell: the wrapping is faithful and the
        // justification is not.
        CompatibilityReport report = Report(
            TestSheets.Text("A1", "a string far wider than the column"),
            Xf() with { Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Justify } });

        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
        Status(report, Features.F_LAY_HalignJustify).ShouldBe(FeatureStatus.Approximated);
        LayoutCodes(report).ShouldBe([LayoutWarnings.AlignmentApproximated]);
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

    /// <summary>
    /// §8.4's list — "applies to <c>left</c>, <c>right</c>, and <c>distributed</c> alignments only" —
    /// over all eight of §8.2's rows, as the distance one stated indent moves the block.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The membership is the whole of the rule, and the pair that is not obvious is §8.2's M4 rows:
    /// both render as <c>left</c>, and <c>left</c> takes an indent, so the fallback alone does not
    /// say whether either keeps one. §8.4 lists <i>stated</i> alignments, so <c>distributed</c> is on
    /// it and <c>justify</c> is not — and that is the reading whose answer does not move when the
    /// §8.5 wrap sibling replaces the fallback with the real thing.
    /// </para>
    /// <para>
    /// Measured as a displacement and not against an absolute pen: one unit is read off §8.2's own
    /// <c>left</c> row ("left edge of inner box + indent"), and every other row is then held to that
    /// same number. So the theory pins §8.4's multiplier once and its membership eight times without
    /// re-spelling <see cref="LayoutConstants.IndentSpaceAdvances"/> or measuring a space itself —
    /// which is <c>IndentUnitsFixtureTests</c>' job, on a committed workbook, at three faces.
    /// </para>
    /// </remarks>
    /// <param name="horizontal">The row of §8.2's table.</param>
    /// <param name="direction">Which way the indent moves the block: +1, −1, or 0 for a row §8.4 omits.</param>
    [Theory]
    [InlineData(HorizontalAlignment.Left, 1)]
    [InlineData(HorizontalAlignment.Right, -1)]
    [InlineData(HorizontalAlignment.Distributed, 1)]
    [InlineData(HorizontalAlignment.Justify, 0)]
    [InlineData(HorizontalAlignment.General, 0)]
    [InlineData(HorizontalAlignment.Center, 0)]
    [InlineData(HorizontalAlignment.Fill, 0)]
    [InlineData(HorizontalAlignment.CenterContinuous, 0)]
    public void Only_left_right_and_distributed_are_moved_by_a_stated_indent(
        HorizontalAlignment horizontal,
        int direction)
    {
        double unit = FirstPen(HorizontalAlignment.Left, IndentUnits) - FirstPen(HorizontalAlignment.Left, indent: 0);

        // Not vacuous: §8.4's unit is two space advances, and a theory run over a unit of zero would
        // report every row as "not moved" and pass.
        unit.ShouldBeGreaterThan(0.0);

        double moved = FirstPen(horizontal, IndentUnits) - FirstPen(horizontal, indent: 0);

        moved.ShouldBe(direction * unit, LayoutConstants.Eps);

        // F-LAY-indent is recorded where an indent moved the block, so it follows the same list.
        Status(
            TestSheets.Text("A1", IndentProbe),
            Indented(horizontal, IndentUnits),
            Features.F_LAY_Indent)
            .ShouldBe(direction == 0 ? null : FeatureStatus.Rendered);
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

    [Fact]
    public void A_skip_belongs_to_the_line_the_division_left_open_and_not_to_the_whole_cell()
    {
        // §8.5 step 1's division and FS-02 §17's skip meet in one display, and the two rules have to
        // compose: nothing in §8.5 breaks at a skip, so a skip belongs to whichever line it was
        // reached on — here the second, because the code puts it after the placeholder and the
        // placeholder's own text carries the break.
        //
        // `right` is the alignment that shows it. Each line is placed on its own against the same box
        // (§8.2), so the line carrying the skip ends one subject's advance short of the right inner
        // edge while the line without it is flush against that edge. A skip credited to the cell
        // rather than to its line would hold both lines off, and one credited to the first line would
        // hold back the wrong one — three outcomes this one difference tells apart.
        var code = new Dictionary<int, string> { [SkipFormatId] = "@_" + SkipSubject };
        double subject = Advance(TestSheets.Text("A1", SkipSubject.ToString()), Xf());

        // Not vacuous: a zero-advance subject would draw the same page whichever line owned the skip.
        subject.ShouldBeGreaterThan(0.0);

        IReadOnlyList<IrTextOp> divided =
        [
            .. Ops(
                TestSheets.Text("A1", "one\ntwo"),
                Xf(numberFormatId: SkipFormatId) with
                {
                    Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Right },
                },
                numberFormats: code)
                .OfType<IrTextOp>(),
        ];

        // The skip draws nothing, so the division is the two lines the text states and no more.
        divided.Select(static op => op.Unicode).ShouldBe(["one", "two"]);

        (Right(divided[0]) - Right(divided[1])).ShouldBe(subject, LayoutConstants.Eps);
    }

    [Fact]
    public void Every_line_of_a_wrapped_display_a_skip_divides_is_drawn_inside_its_box()
    {
        // FS-02 §1 makes a display a SEQUENCE of segments, so a code with a `_x` skip between two
        // stretches of text reaches §8.5 step 2 twice — and the second stretch is handed the line
        // the first left open, because nothing in §8.5 breaks at a skip. Step 2's comparison is that
        // line's ("shaped width ≤ wIn − indentPt + EPS") and step 4's "wrapped cells never spill" is
        // that line's too, so the fill has to be told what stands on the line at both ends of the
        // stretch it divides — the pieces before it and the skip that follows it — and asked whether
        // anything of that stretch fits the line at all. On this probe the answer is that it does
        // not, so the second stretch opens the line after it.
        //
        // Measured before the fix, each stretch having been filled to a full-width line of its own
        // and the two then drawn on one: the seam line was 33.070 pt in a 16.500 pt box — 2.00× —
        // with its left edge 16.57 pt outside the cell, §8.10 clipping away what fell out, and
        // F-LAY-wrap reading `rendered` with no detail and no W3xxx to describe any of it. Counting
        // only the pieces and not the skip left it at 23.590 pt, 1.43×, still losing a character off
        // the left edge — the skip's own 9.79 pt is on that line whatever the fill decides.
        IReadOnlyList<(double Left, double Right)> lines = WrappedLines(DividedByASkip);
        double innerLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt;

        // Not vacuous: the display does not fit one line of this column, so the fill had a choice to
        // make on both sides of the skip.
        lines.Count.ShouldBeGreaterThan(2);

        foreach ((double left, double right) in lines)
        {
            left.ShouldBeGreaterThanOrEqualTo(innerLeft - LayoutConstants.Eps);
            right.ShouldBeLessThanOrEqualTo(innerLeft + NarrowInnerWidth + LayoutConstants.Eps);
        }

        // And on THIS display nothing is owed to the compat report: every line the fill produced
        // satisfies §8.5 step 2's comparison — including the last one, where the skip stands — so the
        // cell is rendered faithfully rather than approximated (FS-00 §3 R2).
        //
        // That last clause is a property of the display and NOT of the rule, which is why it is
        // asserted above as a measurement rather than assumed: the stretch ends in the one-character
        // unit `f `, so the line the skip lands on is 5.844 + 9.786 = 15.630 in a 16.500 pt box and
        // clears it by 0.870 pt. Nothing in the reservation bounds that unit's width, and a wider
        // final unit puts the line outside the box with no division able to take it back — the
        // companion theory below is that case, and it is `approximated`.
        CompatibilityReport report = Report(
            Number("A1", 7.0),
            Xf(numberFormatId: SkipFormatId) with
            {
                Alignment = CellAlignment.Default with { WrapText = true },
            },
            codes: DividedByASkip);

        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(report).ShouldBeEmpty();
    }

    [Theory]
    // Trailing — the skips glue onto the line the stretch's last break opened.
    [InlineData("\"a b c ab\"_" + SkipSubjectText + "\"g h\"0")]
    [InlineData("\"a b c d e f \"_" + SkipSubjectText + "_" + SkipSubjectText + "\"g h i j k l \"0")]
    // Leading — the skips are already on the line the stretch's first unit is placed on.
    [InlineData("_" + SkipSubjectText + "\"c\"0")]
    [InlineData("_" + SkipSubjectText + "\"a b c ab\"0")]
    public void A_skip_that_puts_the_line_it_shares_with_text_over_the_box_is_approximated(string code)
    {
        // FS-03 OPEN-41 arm (d), and the one deviation §8.5 owns. BOTH ENDS OF A STRETCH ARE HERE,
        // because they are one defect: §8.5 step 2 places a line's first break-unit UNMEASURED — the
        // step's own rule, and what stops the fill choosing the empty prefix and looping — so the line
        // a break opens is compared with nothing.
        //
        // Trailing: the width reserved for the skips after a stretch enters the comparison that
        // decides its last break, and so protects every line except the one it was reserved for.
        // Leading: the skips before a stretch narrow the fill (Consumed) but are never weighed
        // against the first unit that lands beside them — and CarriesText deliberately does not move
        // a stretch off a line carrying only skips, because a line must keep at least one unit.
        //
        // Either way the narrowest such a line can be made is `skips + one unit`, so no division of
        // the text takes it back. Forced rather than chosen is exactly what obliges the entry.
        SkipSubjectText.ShouldBe(SkipSubject.ToString());

        var codes = new Dictionary<int, string> { [SkipFormatId] = code };
        double innerLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt;

        // The defect is observable before the report is: glyphs are drawn outside the cell for §8.10
        // to clip. WHICH alignment shows them is the finding's own symmetry — `general` places a
        // numeric block from the RIGHT edge, so an overflow hangs off the left, which is where a
        // LEADING skip sits drawing nothing; `left` hangs it off the right, where a TRAILING one
        // sits. So each row spills visibly under one of the two, and it is asked of both rather than
        // mapped row by row, which would only be this comment restated as data.
        IReadOnlyList<(double Left, double Right)> spilled =
        [
            .. new[] { HorizontalAlignment.General, HorizontalAlignment.Left }
                .SelectMany(horizontal => WrappedLines(codes, horizontal))
                .Where(line =>
                    line.Left < innerLeft - LayoutConstants.Eps
                    || line.Right > innerLeft + NarrowInnerWidth + LayoutConstants.Eps),
        ];

        // And this is what separates it from §8.5 step 2's own overflow clause, which licenses "a
        // single break-unit WIDER THAN THE LINE". At least one spilled line's GLYPHS span less than
        // the box — measured from the drawn ops, not transcribed — and a §17 skip draws nothing, so
        // on that line the only thing that can have carried it out of the cell is a skip's pen
        // movement. Nothing in §8.5 licenses that.
        //
        // At least one and not every one, deliberately: a display may hold both kinds at once. The
        // last row's final line is 16.62 pt of text in a 16.50 pt box with no skip on it at all —
        // genuinely step 2's clause, genuinely `rendered`'s business — and demanding that every
        // spilled line be skip-caused would make this theory fail on a licensed overflow.
        spilled.ShouldContain(line => line.Right - line.Left < NarrowInnerWidth);

        CompatibilityReport report = Report(
            Number("A1", 7.0),
            Xf(numberFormatId: SkipFormatId) with
            {
                Alignment = CellAlignment.Default with { WrapText = true, Horizontal = HorizontalAlignment.Left },
            },
            codes: codes);

        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Approximated);
        report.Features
            .Single(static feature => string.Equals(feature.Id, Features.F_LAY_Wrap, StringComparison.Ordinal))
            .Detail.ShouldBe(CellContentLayout.WrapSkipOverflowApproximatedDetail);

        // And no warning beside it: FS-03 §16 has no row for a wrapped line that overflows, and
        // FS-00 §15 rule 2 bans inventing one — "a module whose warning table has no row for the
        // shape owes no warning". The entry is the whole of what R2 asks for.
        LayoutCodes(report).ShouldBeEmpty();

        // The entry is the LINE'S ADVANCE against `wIn − indentPt`, so §8.2's choice of where to put
        // that line cannot change it: the same cell under `general` — where, as above, the glyphs may
        // all be inside — is approximated just the same. A deviation that appeared and vanished with
        // the alignment would be a defect in this check rather than a fact about the cell.
        Status(
            Report(
                Number("A1", 7.0),
                Xf(numberFormatId: SkipFormatId) with
                {
                    Alignment = CellAlignment.Default with { WrapText = true },
                },
                codes: codes),
            Features.F_LAY_Wrap)
            .ShouldBe(FeatureStatus.Approximated);
    }

    [Fact]
    public void A_skip_behind_a_unit_already_wider_than_the_box_is_still_rendered()
    {
        // The other side of the boundary the theory above sits on, and the reason the deviation is
        // detected by TWO comparisons rather than one.
        //
        // Here the line the skip stands on is over the box already, before the skip is on it: its
        // text is one break-unit wider than any line, which is exactly what §8.5 step 2 says to place
        // "alone and overflow (clipped by §8.10)". A faithful rendering of a stated rule earns no
        // entry (FS-00 §3 R2), and the skip riding along on a line the section already licensed does
        // not turn the licence off — so this cell stays `rendered` while the theory's are not.
        var code = new Dictionary<int, string> { [SkipFormatId] = "\"elephantine\"_" + SkipSubjectText + "0" };

        // Not vacuous in either direction: the unit really is wider than the box on its own (so the
        // first comparison is what rejects it), and a skip really does follow it (so the reservation
        // is non-zero and the check is actually reached).
        Advance(TestSheets.Text("A1", "elephantine"), Xf()).ShouldBeGreaterThan(NarrowInnerWidth);
        Advance(TestSheets.Text("A1", SkipSubject.ToString()), Xf()).ShouldBeGreaterThan(0.0);

        CompatibilityReport report = Report(
            Number("A1", 7.0),
            Xf(numberFormatId: SkipFormatId) with
            {
                Alignment = CellAlignment.Default with { WrapText = true },
            },
            codes: code);

        Status(report, Features.F_LAY_Wrap).ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(report).ShouldBeEmpty();
    }

    [Fact]
    public void A_wrapped_display_that_opens_with_a_skip_gets_no_empty_line_in_front_of_it()
    {
        // The seam rule's floor. A leading skip puts width on the first line before any text is on
        // it, and a stretch whose first break-unit does not fit what is left would then be moved —
        // off a line that has nothing to keep, which is an empty line, which §8.5 step 2 never
        // produces. So the display divides where it always did and only the width narrows.
        //
        // The subject is a wide capital and the stretch is one unbreakable word far wider than the
        // room the skip leaves, so this is the arm that would produce one.
        var leading = new Dictionary<int, string> { [SkipFormatId] = "_" + SkipSubject + "\"elephantine\"0" };
        var plain = new Dictionary<int, string> { [SkipFormatId] = "\"elephantine\"0" };

        // Not vacuous: the word does not fit what the skip leaves, which is the condition the seam
        // rule fires on.
        double subject = Advance(TestSheets.Text("A1", SkipSubject.ToString()), Xf());
        double word = Advance(TestSheets.Text("A1", "elephantine"), Xf());

        word.ShouldBeGreaterThan(NarrowInnerWidth - subject);

        // `top` fixes the first line's baseline at the box's top plus the ascent whatever the line
        // count is (§8.3), so a blank line ahead of the text shows as one line height of shift and
        // nothing else can move it.
        CellFormat top = Xf(numberFormatId: SkipFormatId) with
        {
            Alignment = CellAlignment.Default with { WrapText = true, Vertical = VerticalAlignment.Top },
        };

        FirstBaseline(top, leading).ShouldBe(FirstBaseline(top, plain), LayoutConstants.Eps);
    }

    [Fact]
    public void The_skip_free_control_for_the_wrapped_skip_case_needs_no_more_lines_than_it_does()
    {
        // The pairing that gives the test above its meaning: the same characters in one stretch, so
        // one §8.5 call and no seam. A skip costs width (FS-02 §17), so the divided display can
        // never need FEWER lines than the undivided one — a count that goes DOWN is two lines' worth
        // of text drawn on one. Measured before the fix: 6 against this control's 7, which is the
        // line count §3.2 step 3 reads for the row height, and so the page count. It is 8 now: the
        // skip's width buys one more line, which is the honest count for these characters.
        IReadOnlyList<(double Left, double Right)> control = WrappedLines(UndividedBySkip);

        WrappedLines(DividedByASkip).Count.ShouldBeGreaterThanOrEqualTo(control.Count);

        // And the control is itself inside its box, so the assertion above is about the seam and not
        // about every wrapped cell of this column.
        double innerLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt;

        control.Count.ShouldBeGreaterThan(1);
        foreach ((double left, double right) in control)
        {
            left.ShouldBeGreaterThanOrEqualTo(innerLeft - LayoutConstants.Eps);
            right.ShouldBeLessThanOrEqualTo(innerLeft + NarrowInnerWidth + LayoutConstants.Eps);
        }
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

    /// <summary>
    /// §8.1's budget and §8.4's indent spend one quantity too, and the budget is bounded by what
    /// §8.10 <em>removes</em>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pair above, one rule back. §8.2 places the line against <c>wIn − indent</c> while §8.10's
    /// wrapper is the inner box and carries no indent, so the clip takes <c>W − (wIn − indent)</c> —
    /// one whole indent unit more than the <c>W − wIn</c> §8.1's trigger compares. A budget measured
    /// against <c>wIn</c> alone therefore promises what it cannot deliver as soon as a cell states an
    /// indent, and the promise is §8.1's own words: that the overhang it admits is "strictly narrower
    /// than every advance the display draws". Measured through <see cref="LayoutEngine"/> before this
    /// subtraction, <c>12345678</c> in a column whose <c>@width</c> is <b>stated</b> as 8.43 — §2.2's
    /// <c>wIn</c> 41.25 pt, and <b>not</b> the default column §2.3 derives at 64 px for <c>wIn</c>
    /// 45 pt, where the same cell is inside its box and is OPEN-39's silent case instead — at
    /// <c>right</c> with one indent unit was rescued by the budget and then clipped by 10.812 pt,
    /// the whole of its 5.5752 pt leading digit and most of the next, with a W3022 in the report and
    /// the page reading <c>345678</c>. That is the symptom class §8.1's second bound exists to
    /// remove, surviving in the one configuration the sentence stating it did not enumerate.
    /// </para>
    /// <para>
    /// Both indentable edges are run, because §8.2 puts the overhang on a different side of each —
    /// <c>right</c> ends at the inner edge minus the indent and runs off the left, <c>left</c> starts
    /// at the inner edge plus it and runs off the right. The rows §8.4 withholds the indent from are
    /// the controls, and they are
    /// <see cref="Only_left_right_and_distributed_are_moved_by_a_stated_indent"/>'s: a <c>general</c>
    /// numeric cell — which is every cell the <c>NUM</c> fixtures draw — takes no indent at all and
    /// so compares exactly as it did.
    /// </para>
    /// <para>
    /// This is <b>not</b> OPEN-39. That row is about the trigger's <c>A</c>, which stays <c>wIn</c>
    /// alone on §8.1's reading; what the subtraction moves is the width the bound is measured
    /// against, which §8.2 and §8.10 fix between them. A cell whose <c>W</c> is inside <c>wIn</c>
    /// never reaches this arm and is clipped by the indent with nothing in the report — OPEN-39's
    /// case, measured on that row and not reachable from here.
    /// </para>
    /// </remarks>
    /// <param name="horizontal">The §8.2 row — one of the two edges §8.4's list gives an indent to.</param>
    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Right)]
    public void A_numeric_cell_that_states_an_indent_is_never_rescued_into_a_clip_that_removes_a_glyph(
        HorizontalAlignment horizontal)
    {
        // The inner box's left edge and §8.4's displacement, both measured off pages this rig draws
        // rather than transcribed — the reading the §8.4 theory and the §8.7 pair above take.
        double innerLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt;
        double indentPt = FirstPen(HorizontalAlignment.Left, BudgetIndentUnits) - FirstPen(HorizontalAlignment.Left, indent: 0);

        // Not vacuous: an indent of no width leaves the two comparisons equal and the pair says nothing.
        indentPt.ShouldBeGreaterThan(0.0);

        // Flush — the control, and the half that fails if the bound is ever tightened past the arm's
        // own purpose. 0.226 pt over its box on a 5.5752 pt digit, so §8.1 rescues it, §8.10 takes a
        // quarter of a point off the leading edge, and every digit keeps ink.
        IrTextOp flush = OneOp(Number("A1", BudgetIndentProbe), Indented(horizontal, indent: 0)).Op;

        flush.Unicode.ShouldBe("123");
        Codes(Report(Number("A1", BudgetIndentProbe), Indented(horizontal, indent: 0)))
            .ShouldContain(LayoutWarnings.NumericDrawnInsideHintingBudget);
        Outside(flush, innerLeft).ShouldBeLessThan(Narrowest(flush));

        // And the reason the indented cell may not take the same arm, from the same measurement:
        // §8.10 would remove more than a whole advance of the display it drew.
        double display = flush.Glyphs.Sum(static glyph => glyph.AdvPt);
        (display - (NarrowInnerWidth - indentPt)).ShouldBeGreaterThan(Narrowest(flush));

        // So FS-02 §17 rule 4 wins instead — the outcome that at least announces itself — and the
        // cell that hashes reports nothing, which is rule 4's own sentence.
        IrTextOp indented = OneOp(Number("A1", BudgetIndentProbe), Indented(horizontal, BudgetIndentUnits)).Op;

        indented.Unicode.ShouldAllBe(static character => character == '#');
        Codes(Report(Number("A1", BudgetIndentProbe), Indented(horizontal, BudgetIndentUnits)))
            .ShouldNotContain(LayoutWarnings.NumericDrawnInsideHintingBudget);
    }

    /// <summary>
    /// §8.1's budget is offered only where the cell then draws the number it rescued — every row of
    /// §8.2 but <c>fill</c>, whose whole-copies rule draws no copy of a display wider than its box.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The promise is §8.1's: an overhang the budget admits is strictly narrower than every advance,
    /// so §8.10 cannot remove the whole of any of them. That is a sentence about a display that is
    /// <em>drawn</em>, and §8.2's <c>fill</c> row does not draw one: it repeats
    /// <c>k = Floor((wIn + EPS) / textW)</c> whole copies (OPEN-8), a display the arm rescues is wider
    /// than its box by construction, so <c>k</c> is 0. Measured through <see cref="LayoutEngine"/>
    /// before the arm declined the row, this value under <c>fill</c> drew no text op at all, while
    /// W3022 said it was drawn clipped and <c>F-NUM-hash-fill</c> recorded <c>approximated</c> — two
    /// records of a draw that never happened, and an empty box where FS-02 §17 rule 4 puts its
    /// hashes. Declined, the cell reaches rule 4, whose hashes fit the box, so the row draws them and
    /// nothing is reported, which is rule 4's own sentence.
    /// </para>
    /// <para>
    /// <b>Every row, and not only the one that failed</b>, because the promise is quantified over
    /// them and the argument for it has twice skipped one: §8.4's indent on the three rows that take
    /// one, then this. The value is the indent pair's, 0.226 pt over a 16.5 pt box on 5.5752 pt
    /// digits, so it is inside both of §8.1's bounds. <c>justify</c> and <c>distributed</c> reach the
    /// arm by the wrap they imply rather than state (the trigger reads the stated <c>wrapText</c>),
    /// and draw left. The stacked pair reads the row as the workbook <em>states</em> it: OPEN-44 draws
    /// a stacked <c>fill</c> cell as one column at its edge, which would show the digits, and it is
    /// declined all the same, because §8.1's width rules run unchanged before §8.6's branch is taken
    /// — the reading OPEN-44 states for the hash itself.
    /// </para>
    /// </remarks>
    /// <param name="horizontal">The §8.2 row the cell states.</param>
    /// <param name="stacked">Whether it states <c>@textRotation="255"</c> as well.</param>
    /// <param name="rescued">Whether §8.1's budget is offered to it.</param>
    [Theory]
    [InlineData(HorizontalAlignment.General, false, true)]
    [InlineData(HorizontalAlignment.Left, false, true)]
    [InlineData(HorizontalAlignment.Center, false, true)]
    [InlineData(HorizontalAlignment.Right, false, true)]
    [InlineData(HorizontalAlignment.Fill, false, false)]
    [InlineData(HorizontalAlignment.CenterContinuous, false, true)]
    [InlineData(HorizontalAlignment.Justify, false, true)]
    [InlineData(HorizontalAlignment.Distributed, false, true)]
    [InlineData(HorizontalAlignment.General, true, true)]
    [InlineData(HorizontalAlignment.Fill, true, false)]
    public void The_hinting_budget_is_offered_only_where_the_row_draws_the_number_it_rescues(
        HorizontalAlignment horizontal,
        bool stacked,
        bool rescued)
    {
        double innerLeft = OneOp(TestSheets.Text("A1", "x"), Xf()).Op.XPt;
        CellFormat format = Xf() with
        {
            Alignment = CellAlignment.Default with
            {
                Horizontal = horizontal,
                TextRotation = stacked ? CellAlignment.StackedRotation : 0,
            },
        };

        IReadOnlyList<IrTextOp> drawn = [.. Ops(Number("A1", BudgetIndentProbe), format).OfType<IrTextOp>()];
        CompatibilityReport report = Report(Number("A1", BudgetIndentProbe), format);
        string shown = string.Concat(drawn.Select(static op => op.Unicode));

        if (rescued)
        {
            // The number, and every advance of it with some extent inside the box §8.10 clips to.
            shown.ShouldBe("123");
            foreach (IrTextOp op in drawn)
            {
                double pen = op.XPt;
                foreach (IrGlyph glyph in op.Glyphs)
                {
                    (Math.Min(pen + glyph.AdvPt, innerLeft + NarrowInnerWidth) - Math.Max(pen, innerLeft))
                        .ShouldBeGreaterThan(0.0);
                    pen += glyph.AdvPt;
                }
            }

            Codes(report).ShouldContain(LayoutWarnings.NumericDrawnInsideHintingBudget);
            Status(report, Features.F_NUM_HashFill).ShouldBe(FeatureStatus.Approximated);
        }
        else
        {
            // Rule 4's display, `max(1, Floor(wIn / adv('#')))` hashes, drawn exactly once — they fit
            // this box, so §8.2's row repeats them once — and a report that is unaffected by it.
            shown.ShouldNotBeEmpty();
            shown.ShouldAllBe(static character => character == '#');
            shown.Length.ShouldBe(Math.Max(1, (int)Math.Floor(NarrowInnerWidth / drawn[0].Glyphs[0].AdvPt)));
            Codes(report).ShouldNotContain(LayoutWarnings.NumericDrawnInsideHintingBudget);
            Status(report, Features.F_NUM_HashFill).ShouldBeNull();
        }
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
    public void An_accounting_span_takes_the_indent_off_the_edge_section_8_2_puts_it_on()
    {
        // FS-06 §8's accounting span is "the cell inner rect minus FS-03 text insets and indent", and
        // which SIDE the indent comes off is §8.2's: `left` moves the box's left edge and `right`
        // moves its right. Both readings give the same width and different origins, so a span that
        // took the indent off the wrong edge would pass a width-only assertion.
        Cell cell = TestSheets.Text("A1", "a");

        IrFillRectOp left = Rule(cell, Decorated(Indented(HorizontalAlignment.Left, IndentUnits), UnderlineKind.SingleAccounting));
        IrFillRectOp right = Rule(cell, Decorated(Indented(HorizontalAlignment.Right, IndentUnits), UnderlineKind.SingleAccounting));

        left.Rect.W.ShouldBe(right.Rect.W, 1e-9, "the width is wIn − indent either way");
        left.Rect.W.ShouldBeLessThan(NarrowInnerWidth, "the indent came off it");

        // The left-indented box starts one indent inside the inset and ends at the inner edge; the
        // right-indented one starts on the inset and ends one indent short of it.
        left.Rect.X.ShouldBeGreaterThan(right.Rect.X);
        (left.Rect.X - right.Rect.X).ShouldBe(NarrowInnerWidth - left.Rect.W, 1e-9);

        // And a centred cell takes no indent at all (§8.4 admits left, right and distributed), so its
        // box is the whole inner width.
        Rule(cell, Decorated(Indented(HorizontalAlignment.Center, IndentUnits), UnderlineKind.SingleAccounting))
            .Rect.W.ShouldBe(NarrowInnerWidth, 1e-9);
    }

    [Fact]
    public void A_stacked_cell_whose_rich_runs_differ_is_drawn_in_the_cell_font_and_says_so()
    {
        // FS-06 §9 places a stack from a single sizePt and a single Ascent, so a stack whose runs
        // differ has no baseline the FS states. The cell is drawn in the cell font — FS-02 §12
        // rule 3's concatenated characters — and that is a deviation this pass decides, so it is an
        // entry at the decision (FS-00 §3 R2).
        Cell mixed = Runs(
            ("ab", new RunProperties(null, BigSizePt, null, null, null, null, null, null, null)),
            ("cd", null));

        CompatibilityReport report = Report(Sheet(mixed, ErrorDisplay.Displayed), StackedXf());

        Occurrence(report, Features.F_LAY_Stacked).Status.ShouldBe(FeatureStatus.Approximated);
        Occurrence(report, Features.F_LAY_Stacked).Detail
            .ShouldBe(CellContentLayout.StackedRichTextApproximatedDetail);

        // Every cluster really is at the cell font's size, which is what the entry is about.
        Body(mixed, StackedXf()).OfType<IrTextOp>()
            .ShouldAllBe(op => op.SizePt == LayoutEngineRun.NormalSizePt);

        // No W3xxx beside it: §16's table has no row for a stacked cell and none is invented.
        LayoutCodes(report).ShouldBeEmpty();

        // The control: the same cell whose runs override nothing is `rendered`. An `rPr` that states
        // no member is not a demotion, so the test is what the runs would have DRAWN and not whether
        // the cell carries rich text at all.
        Occurrence(
            Report(Sheet(Runs(("ab", Props()), ("cd", null)), ErrorDisplay.Displayed), StackedXf()),
            Features.F_LAY_Stacked)
            .Status.ShouldBe(FeatureStatus.Rendered);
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
        // §5.3: "every coordinate, font size and glyph advance is multiplied by s/100". FS-06 §8's
        // rects are derived in cell-local sheet space from the run's baseline, advance and size, so
        // they are coordinates and lengths of exactly that kind — and the page walk is the one place
        // the multiplication happens. A rect that reached the page unscaled beside a scaled run
        // would sit at the UNSCALED cell's baseline, which on a half-scale page is most of a cell
        // away, and would be twice as wide as the characters it crosses.
        //
        // The accounting kind is the subject because its rect starts at the content box's left edge
        // rather than at the run's pen, so its x is a coordinate that really differs from the run's:
        // a `single` rule shares the run's x and an unscaled x would be masked by it.
        StyleTable styles = Decorated(Indented(HorizontalAlignment.Left, IndentUnits), UnderlineKind.SingleAccounting);
        Cell cell = TestSheets.Text("A1", "ab");

        (IrTextOp naturalText, IrFillRectOp naturalRule, double naturalOriginX, double naturalOriginY) =
            Placed(cell, styles, scale: 100);
        (IrTextOp halfText, IrFillRectOp halfRule, double halfOriginX, double halfOriginY) =
            Placed(cell, styles, scale: 50);

        // §5.3 scales the content and not the margins, so A1 sits at the same page origin on both
        // pages — which is what lets every number below be read as a distance from it.
        halfOriginX.ShouldBe(naturalOriginX, 1e-9);
        halfOriginY.ShouldBe(naturalOriginY, 1e-9);

        // The run first, so the ratio the rule is held to is the one the glyphs really took.
        halfText.SizePt.ShouldBe(naturalText.SizePt / 2.0, 1e-9);
        (halfText.XPt - halfOriginX).ShouldBe((naturalText.XPt - naturalOriginX) / 2.0, 1e-9);
        (halfText.YBaselinePt - halfOriginY).ShouldBe((naturalText.YBaselinePt - naturalOriginY) / 2.0, 1e-9);

        // And the rule, by the same multiplication: its corner as a distance from the same origin,
        // and its two lengths. Each of the four is an independent way for the rect arm to be missing
        // its `scale *`, and the x is non-zero precisely because the accounting span starts at the
        // content edge (an indent inside the inset) rather than at the pen.
        (naturalRule.Rect.X - naturalOriginX).ShouldBeGreaterThan(0.0, "the accounting box starts inside the cell");
        (halfRule.Rect.X - halfOriginX).ShouldBe((naturalRule.Rect.X - naturalOriginX) / 2.0, 1e-9);
        (halfRule.Rect.Y - halfOriginY).ShouldBe((naturalRule.Rect.Y - naturalOriginY) / 2.0, 1e-9);
        halfRule.Rect.W.ShouldBe(naturalRule.Rect.W / 2.0, 1e-9);
        halfRule.Rect.H.ShouldBe(naturalRule.Rect.H / 2.0, 1e-9);

        // What the reader of a page actually sees: the rule stays the same distance below the
        // baseline in the page's own units, which is the claim §5.3's uniformity is worth.
        (halfRule.Rect.Y - halfText.YBaselinePt)
            .ShouldBe((naturalRule.Rect.Y - naturalText.YBaselinePt) / 2.0, 1e-9);
    }

    [Fact]
    public void A_stacked_cell_s_rules_scale_with_the_column_they_run_beside()
    {
        // The stacked branch reaches the page through the same one placement, and it is the path
        // where an unscaled rect would be least visible: every cluster is one narrow rule, so the
        // pitch is the only thing that would still look right. Asserted per cluster, so a rect that
        // kept the natural cell's baseline is caught at the first one rather than in aggregate.
        StyleTable styles = Decorated(StackedXf(), UnderlineKind.Single);
        Cell cell = TestSheets.Text("A1", "abc");

        List<IrOp> natural = [.. Body(Sheet(cell, scale: 100), styles)];
        List<IrOp> half = [.. Body(Sheet(cell, scale: 50), styles)];

        natural.Count.ShouldBe(6, "three clusters, each followed by its rule");
        half.Count.ShouldBe(natural.Count);

        double naturalOriginY = OriginY(cell, styles, scale: 100);
        double halfOriginY = OriginY(cell, styles, scale: 50);

        for (int index = 0; index < natural.Count; index += 2)
        {
            IrTextOp cluster = natural[index].ShouldBeOfType<IrTextOp>();
            IrFillRectOp rule = natural[index + 1].ShouldBeOfType<IrFillRectOp>();
            IrTextOp halfCluster = half[index].ShouldBeOfType<IrTextOp>();
            IrFillRectOp halfRule = half[index + 1].ShouldBeOfType<IrFillRectOp>();

            halfCluster.Unicode.ShouldBe(cluster.Unicode);
            (halfCluster.YBaselinePt - halfOriginY)
                .ShouldBe((cluster.YBaselinePt - naturalOriginY) / 2.0, 1e-9, $"cluster {index / 2}");
            (halfRule.Rect.Y - halfOriginY)
                .ShouldBe((rule.Rect.Y - naturalOriginY) / 2.0, 1e-9, $"rule {index / 2}");
            halfRule.Rect.W.ShouldBe(rule.Rect.W / 2.0, 1e-9, $"rule {index / 2} width");
        }
    }

    [Fact]
    public void An_accounting_span_in_a_cell_narrower_than_its_own_insets_draws_no_rule_at_all()
    {
        // §8.1's wIn is admitted negative (`ContentGeometry.InnerWidth` says so outright) and §8.4
        // subtracts an indent from it, so the accounting span this section computes for a sliver of
        // a column is a NEGATIVE length — and `CellContentSpan` refuses one at FS-06 §8's boundary.
        // The floor is therefore load-bearing twice over: without it the conversion ends in an
        // ArgumentOutOfRangeException rather than a page, and a span is a length either way.
        //
        // What a zero-width box draws is nothing, and nothing is reported for it. That is the FS's
        // arithmetic carried out rather than a deviation — §8's span IS `wIn − indent`, and a rule of
        // no width is what that number asks for here — but `CellContentSpan.Unavailable`'s own
        // remarks put the report entry for a missing content box on this caller, so the silence is
        // worth pinning where a later reading of that sentence would notice it.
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

    [Fact]
    public void An_accounting_span_takes_a_distributed_cells_indent_off_the_edge_it_stated()
    {
        // §8.4 admits the indent for "left, right, and distributed", and the third row is an M4
        // fallback: `distributed` is drawn as left, approximated, with W3010. §8.2's own reading is
        // that the indent follows what the WORKBOOK asked for and not what this release draws, so a
        // distributed cell keeps its indent — and the accounting span, being `wIn − indent` off the
        // edge §8.2 puts it on, has to come out the same as the `left` row's rather than the
        // indentless `justify` row's. This is the third member of that list of three; the other two
        // are pinned above.
        Cell cell = TestSheets.Text("A1", "a");

        IrFillRectOp distributed = Rule(
            cell,
            Decorated(Indented(HorizontalAlignment.Distributed, IndentUnits), UnderlineKind.SingleAccounting));
        IrFillRectOp left = Rule(
            cell,
            Decorated(Indented(HorizontalAlignment.Left, IndentUnits), UnderlineKind.SingleAccounting));

        distributed.Rect.X.ShouldBe(left.Rect.X, 1e-9);
        distributed.Rect.W.ShouldBe(left.Rect.W, 1e-9);
        distributed.Rect.W.ShouldBeLessThan(NarrowInnerWidth, "the indent came off it");

        // And `justify`, the row of the pair that §8.4 does NOT list, keeps the whole inner width —
        // so the equality above is about the indent this cell states and not about the fallback the
        // two share.
        Rule(cell, Decorated(Indented(HorizontalAlignment.Justify, IndentUnits), UnderlineKind.SingleAccounting))
            .Rect.W.ShouldBe(NarrowInnerWidth, 1e-9);
    }

    [Fact]
    public void A_stacked_number_too_wide_for_its_column_stacks_the_hash_repeats_it_was_replaced_by()
    {
        // §8.1's width rules run before §8.6's branch is taken, and FS-03 OPEN-44 states that
        // reading outright: "§8.1's width rules DO run, unchanged and before the branch is taken …
        // a stacked numeric cell too wide for its column is hashed, and the `#` repeats are then
        // stacked". Nothing about the hash trigger is worded against the rotation, so inventing an
        // exception for 255 would be the guess — and this is what the shipped reading looks like on
        // a page.
        Cell wide = Number("A1", 123456789012345.0);

        IReadOnlyList<IrTextOp> stacked = CellOps.Text(Body(wide, StackedXf()));

        stacked.Count.ShouldBeGreaterThan(1, "one op per cluster, and the display is several hashes");
        stacked.ShouldAllBe(op => op.Unicode == "#");

        // The control that makes it the HASH display and not the number's own digits: the same cell
        // unstacked draws one op of exactly those characters, so the stack above is the replacement
        // display cut into clusters rather than a coincidence of ops.
        (IrTextOp unstacked, _) = OneOp(wide, Xf());
        unstacked.Unicode.ShouldAllBe(static character => character == '#');
        unstacked.Unicode.Length.ShouldBe(stacked.Count);

        // §8.6's own id, and no §8.1 warning either way: §16's table has no row for a hashed cell
        // (FS-02 §17 rule 4's "the compat report is unaffected") nor for a stacked one.
        Status(wide, StackedXf(), Features.F_LAY_Stacked).ShouldBe(FeatureStatus.Rendered);
        LayoutCodes(Report(wide, StackedXf())).ShouldBeEmpty();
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
            frame.X,
            frame.Y);
    }

    /// <summary>The body block's top edge in page points, at a stated §5.3 scale.</summary>
    private static double OriginY(Cell cell, StyleTable styles, int scale) =>
        Ops(Sheet(cell, scale), styles).OfType<IrClipRectOp>().First().Rect.Y;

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
    public void A_cell_that_spilled_and_then_ran_out_of_print_range_earns_both_of_the_ids_statuses()
    {
        // FS-03 OPEN-46's conjunction, which no committed workbook states and which the detail
        // string and §8.8's own new sentence both claim: a walk that admits neighbours AND then runs
        // out of columns at the trimmed range's own edge is both of the things §8.8 records — a
        // neighbour took this cell's text (`rendered`), and the text was still cut at an edge §4.2
        // derived rather than one the workbook drew (`approximated`). FS-09 §6 keys an aggregate on
        // id and status, so one cell reaches two entries under one id.
        //
        // The two arms differ in ONE cell and in nothing else: which row the number sits on. On D3
        // it makes column D significant three rows below the spilling one, so the range reaches D
        // while D1 itself is empty and admits; on D1 it is the first non-admitting cell instead.
        // A number rather than a text deliberately — §8.8's first precondition excludes it, so the
        // anchor cannot spill and cannot earn an entry of its own at the same edge.
        FeatureEntry taken = Spill(RanOutOfRange(), FeatureStatus.Rendered);
        FeatureEntry cut = Spill(RanOutOfRange(), FeatureStatus.Approximated);

        taken.Count.ShouldBe(1);
        taken.Locations.ShouldHaveSingleItem().Ref.ShouldBe("A1");
        cut.Count.ShouldBe(1);
        cut.Locations.ShouldHaveSingleItem().Ref.ShouldBe("A1");
        cut.Detail.ShouldBe(CellContentLayout.SpillTrimEdgeApproximatedDetail);

        // The control, and what makes the pair above a conjunction rather than a coincidence: the
        // same overflow into the same four columns, stopped by a value instead of by the range, is
        // `rendered` alone. If the flag were "the walk reached its bound" rather than "the bound was
        // §4.2's own edge", this arm would carry the second entry too.
        CompatibilityReport refused = StoppedAtAValue();

        Spill(refused, FeatureStatus.Rendered).Count.ShouldBe(1);
        refused.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_LAY_Spill, StringComparison.Ordinal)
            && entry.Status == FeatureStatus.Approximated);

        static CompatibilityReport RanOutOfRange() => Report(
            Of(
                [PlainRow(1, TestSheets.Text("A1", SpillsPastFourColumns)), PlainRow(3, Number("D3", 1.0))],
                columns: [Narrow(1, 4)]),
            Xf());

        static CompatibilityReport StoppedAtAValue() => Report(
            Of(
                [PlainRow(1, TestSheets.Text("A1", SpillsPastFourColumns), Number("D1", 1.0))],
                columns: [Narrow(1, 4)]),
            Xf());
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
        // OPEN-46's predicate has two halves and this is the second: the walk ends at exactly the
        // trimmed edge the test above measures — column D, made significant by a number three rows
        // down — but the neighbours it admitted were enough, so the block stops inside the allowed
        // rect and that edge cost this cell no ink. §8.10 clips nothing, so there is no deviation to
        // record and §4.2's unmeasured question never arises. The cell is the one above's with a
        // shorter string and nothing else changed, which is what makes the pair a minimal one.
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
        // drew and OPEN-46 does not reach it — the FS says so in §4.2, in the row itself and in the
        // detail string. The sheet is the conjunction test's, character for character, with a
        // `_xlnm.Print_Area` over exactly the rectangle §4.2 would have trimmed to: same geometry,
        // same strip, same clip, and the only thing that moved is where the rectangle came from.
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
        // FS-03 OPEN-46 asks whether an overflowing text cell makes "the cells its overflow reaches"
        // significant for §4.2's trimming. A centred cell in column A overflows leftwards towards a
        // side that HAS no cells — column A is the grid's own first column, so §4.2 trimmed nothing
        // away there and none of the row's three candidate answers (widen to the end of the text,
        // widen to the last column touched, do not widen) can move this clip. The row's scope
        // sentence enumerates what stays silent "because each of those is an edge the workbook itself
        // drew"; this is one the FORMAT draws, and the row's question has no subject at it.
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
        // look at one. The pair with the test below is what makes this a statement about §4.2's
        // trimming rather than about the walk — the two differ in which column the cell sits in and
        // in nothing else, and only one of them is a range edge §4.2 derived by removing something.
        CompatibilityReport report = Report(
            Of(
                [PlainRow(1, TestSheets.Text("A1", SpillsPastFourColumns), Number("D1", 1.0))],
                columns: [Narrow(1, 6)]),
            Aligned(HorizontalAlignment.Right));

        NoApproximatedSpill(report);
    }

    [Fact]
    public void A_right_aligned_cell_at_a_first_column_the_trimming_did_reach_is_the_row_mirrored()
    {
        // OPEN-46's left-hand arm, and the shape the row's own probe calls its third: the same string
        // right-aligned in the range's first column, where §4.2 DID trim — "leading empty rows/cols
        // are excluded too", so columns A and B are outside a range that starts at C, and the
        // overflow reaches them. That is the row's question with a subject, and it is recorded on
        // the same terms the three shipped whole-pipeline fixtures earn it on the right.
        //
        // Sited through the whole pass and not on `CellSpill` alone, which is handed its
        // `TrimmedColumns` by a test: this pins that the leftward flag survives `PageContent`'s
        // derivation and reaches the report — the `leftLost` half of the record predicate, whose
        // rightward twin every committed fixture covers and which nothing else drives.
        CompatibilityReport report = Report(
            Of([PlainRow(1, TestSheets.Text("C1", SpillsPastFourColumns))], columns: [Narrow(1, 6)]),
            Aligned(HorizontalAlignment.Right));

        FeatureEntry cut = Spill(report, FeatureStatus.Approximated);

        cut.Count.ShouldBe(1);
        cut.Locations.ShouldHaveSingleItem().Ref.ShouldBe("C1");
        cut.Detail.ShouldBe(CellContentLayout.SpillTrimEdgeApproximatedDetail);

        // And no `rendered` beside it: the walk admitted nothing, so the only thing this cell did
        // was run out of range. Asserted because it is what tells the two statuses apart here —
        // the entry above is the clip and not an overflow some neighbour took.
        report.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_LAY_Spill, StringComparison.Ordinal)
            && entry.Status == FeatureStatus.Rendered);
    }

    [Fact]
    public void The_detail_names_the_open_row_FS_03s_table_holds_for_this_clip()
    {
        // The entry's whole job is to point at the rule nobody has measured, so the id in the
        // string and the id in the table are one fact and not two. Three ways for them to come
        // apart, all three closed here: the detail can cite a row nobody filed, the row can be
        // renumbered under a detail nobody re-read, and a renumbering can hand this id to a
        // DIFFERENT rule. None of that is hypothetical — this clip was written against OPEN-44
        // and the table moved it, so the string and the table have already disagreed once.
        CellContentLayout.SpillTrimEdgeApproximatedDetail.ShouldContain(OpenRow, Case.Sensitive);

        string filed = RepoPaths.Lines(Fs03)
            .Single(line => line.StartsWith($"| {OpenRow} |", StringComparison.Ordinal));

        // …and it is THIS rule's row: the table names the one arm a ruling moves, so the row and
        // the code point at each other rather than both at an id.
        filed.ShouldContain("LeftAtTrimEdge", Case.Sensitive);
    }

    /// <summary>An <c>xf</c> stating one <c>@horizontal</c> and nothing else (FS-01 §6.8).</summary>
    /// <param name="horizontal">The alignment §8.2 resolves and §8.8 step 1 reads a direction off.</param>
    /// <returns>The format.</returns>
    private static CellFormat Aligned(HorizontalAlignment horizontal) =>
        Xf() with { Alignment = CellAlignment.Default with { Horizontal = horizontal } };

    /// <summary>Asserts §8.8 recorded no OPEN-46 occurrence for any cell of a run.</summary>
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
        Ops(Number("A1", 7.0), format, numberFormats: code)
            .OfType<IrTextOp>()
            .First()
            .YBaselinePt;

    /// <summary>
    /// Each line a wrapped numeric cell draws in <see cref="NarrowChars"/>'s column, as the span its
    /// ops occupy — so a test can ask §8.5 step 2's question of the line and not of one piece of it.
    /// </summary>
    /// <param name="code">The code the workbook declares for <see cref="SkipFormatId"/>.</param>
    /// <param name="horizontal">
    /// The alignment the cell states. The default is <c>general</c>, which places a numeric block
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
        HorizontalAlignment horizontal = HorizontalAlignment.General) =>
    [
        .. Ops(
            Number("A1", 7.0),
            Xf(numberFormatId: SkipFormatId) with
            {
                Alignment = CellAlignment.Default with { WrapText = true, Horizontal = horizontal },
            },
            numberFormats: code)
            .OfType<IrTextOp>()
            .GroupBy(static op => op.YBaselinePt)
            .OrderBy(static line => line.Key)
            .Select(static line => (line.Min(static op => op.XPt), line.Max(Right))),
    ];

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
    /// How far outside <see cref="NarrowChars"/>' inner box an op falls, on whichever side §8.2 put
    /// the overhang — which is what §8.10's wrapper, drawn at that same box, then removes.
    /// </summary>
    /// <param name="op">The op.</param>
    /// <param name="innerLeft">The inner box's left edge in page coordinates.</param>
    /// <returns>The larger of the two sides' overhangs; negative where the op is inside at both.</returns>
    private static double Outside(IrTextOp op, double innerLeft) => Math.Max(
        innerLeft - op.XPt,
        Right(op) - (innerLeft + NarrowInnerWidth));

    /// <summary>The narrowest advance an op draws that carries extent — §8.1's second bound.</summary>
    /// <param name="op">The op.</param>
    /// <returns>The advance, in points; zero where no glyph of it has one.</returns>
    private static double Narrowest(IrTextOp op) => op.Glyphs
        .Where(static glyph => glyph.AdvPt > 0.0)
        .Select(static glyph => glyph.AdvPt)
        .DefaultIfEmpty(0.0)
        .Min();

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
            .Select(static line => (line.Min(static op => op.XPt), line.Max(Right))),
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
