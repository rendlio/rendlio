using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.6 steps 1 and 2 at the three cells no committed workbook holds: the one where
/// <c>wB</c>'s two candidate readings give different numbers, the one where step 1's exclusion has
/// to stop, and the one where that exclusion silences an entry a different module owns.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this adds to the fixture tests, which is a boundary rather than a case.</b>
/// <see cref="RotationFixtureTests"/> measures §8.6 over two committed workbooks, and every angled
/// cell in them is edge-aligned and states an angle. Two of the section's sentences are therefore
/// true of those workbooks for a second reason as well as the intended one, so a rule rewritten the
/// other way leaves every assertion there green — and a third thing the section decides is
/// exercised by no committed cell at all:
/// </para>
/// <list type="number">
/// <item><description><b>"<c>wB</c> = max line advance"</b>. Under every §8.2 row but <c>fill</c>,
/// the widest line's advance and the span of the block's drawn extremes are the same number — each
/// line is placed once, so the extremes are one line wide. <c>fill</c> is the row where they part:
/// it draws <em>whole copies</em> left-packed across the inner box, so the extremes span the copies
/// while the block §8.6 turns is still one line. <see cref="CellContentLayout"/> keeps its
/// <c>widestLinePt</c> beside the extremes for exactly that reason and says so at its own line; this
/// is the assertion that would notice a later reader folding the two into one.</description></item>
/// <item><description><b>"soft wrap is not applied to rotated text"</b>. Step 1's exclusion is
/// written against the <em>angled</em> arm and §8.6's stacked paragraph takes 255 out on its own
/// terms, so <see cref="CellContentLayout.WrapApplies"/> refuses both — but they are refused for
/// different reasons and only one of them has an angle, which is why
/// <see cref="CellContentLayout.AngledRotation"/> still answers <see langword="null"/> for a stacked
/// cell. A stacked cell that states <c>wrapText</c> is where the two arms are told apart, and
/// <see cref="A_stacked_cell_takes_section_8_6_s_own_branch_and_earns_no_wrap_or_rotation_entry"/>
/// is what lays it out.</description></item>
/// <item><description><b>What that exclusion does to somebody else's entry.</b> §8.5's closing
/// paragraph puts an <c>F-TXT-linebreak</c> occurrence on a cell step 2's fill divided where a
/// dictionary would not have, and the flag §8.6 step 1 clears is the same one that entry's page-side
/// arm is gated on — so an angled cell stating <c>wrapText</c> over a dictionary script reports
/// nothing under FS-06 §12's id. That is the right answer, because no fill ran over it; it is also
/// a claim neither section's own tests can make, since §8.5's cells carry no angle and §8.6's two
/// fixtures carry no Thai. The two rules were brought into one method, so they are measured
/// there.</description></item>
/// </list>
/// <para>
/// <b>At the pass's own boundary</b>, for the reason <see cref="CellContentLinesTests"/> gives: the
/// number under test — <see cref="CellContent.RotatedHeightPt"/> — is a seam the IR does not carry,
/// so no page could be asked about it.
/// </para>
/// </remarks>
public sealed class RotationCellPassTests
{
    /// <summary>A cell wide enough for several copies of a short string.</summary>
    private const double WidthPt = 60.0;

    /// <summary>Four default rows, so nothing here is clipped for being too tall.</summary>
    private const double HeightPt = 60.0;

    /// <summary>The angle these cells state — <c>@textRotation="45"</c>.</summary>
    private const int Rotation = 45;

    /// <summary>Short enough that <c>fill</c> draws several whole copies of it inside 60 pt.</summary>
    private const string ShortWord = "ab";

    /// <summary>A line no column here can hold, and that §8.5 step 2's fill divides where it runs.</summary>
    private const string LongLine = "a string much too wide for sixty points";

    /// <summary>
    /// A Thai run wider than <see cref="WidthPt"/>'s box and, to UAX&#160;#14, a single break-unit.
    /// </summary>
    /// <remarks>
    /// The same six base characters <c>CellContentLayoutTests</c> builds its dictionary-script cells
    /// from — U+0E01, U+0E02, U+0E04, U+0E07, U+0E08, U+0E09, all <c>Lo</c>, so LB1 resolves each to
    /// <c>AL</c> — repeated until the run cannot fit a 60 pt column. Longer changes nothing about the
    /// breaking: Thai offers no interior opportunity at all, so the whole of it is one unit however
    /// far it runs, which is what makes it §8.5 step 2's "single break-unit … placed alone".
    /// </remarks>
    private const string DictionaryRun =
        "\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09"
        + "\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09";

    /// <summary>The UCD <c>Script</c> value <see cref="LineBreaker.DictionaryScripts"/> answers for Thai.</summary>
    private const string ThaiScript = "Thai";

    [Fact]
    public void The_block_an_angled_fill_cell_rotates_is_one_line_and_not_the_row_of_copies()
    {
        // §8.6 step 1's `wB = max line advance`, asked of the one §8.2 row where the line's advance
        // and the drawn block's extremes are different numbers: fill repeats the string across the
        // inner box, so this cell draws k copies of one line — the advance is one copy's and the
        // extremes span all k.
        Laid laid = Lay(TestSheets.Text("A1", ShortWord), Rotated(HorizontalAlignment.Fill));

        // Not vacuous: the fill really did repeat, and the copies really are copies, so reading `wB`
        // off any one of them is reading it off the line.
        laid.Content.LineCount.ShouldBe(1);
        laid.Ops.Count.ShouldBeGreaterThan(1);
        laid.Advances.Distinct().ToList().ShouldHaveSingleItem();

        double advance = laid.Advances[0];
        double span = laid.Ops.Max(static op => op.XPt + Advance(op)) - laid.Ops.Min(static op => op.XPt);
        span.ShouldBeGreaterThan(advance + LayoutConstants.Eps, "the copies span more than one line");

        // The claim: `wB` is the advance. §8.6 step 2's h′ over a block one line high, which is what
        // step 1's `hB = lines × lineHeight` makes of a cell §8.5 did not divide.
        laid.Content.RotatedHeightPt.ShouldNotBeNull();
        laid.Content.RotatedHeightPt.Value.ShouldBe(
            RotatedBlock.ContentHeightPt(advance, laid.LineHeightPt, Rotation),
            1e-9);

        // And the defect this test exists to kill, named rather than merely excluded: a pass that
        // read `wB` off the extremes would publish a taller row for the same text, and is green in
        // every other rotation assertion in this project.
        laid.Content.RotatedHeightPt.Value.ShouldNotBe(
            RotatedBlock.ContentHeightPt(span, laid.LineHeightPt, Rotation));
    }

    [Fact]
    public void An_angled_edge_aligned_cell_cannot_tell_the_two_readings_apart()
    {
        // The control that makes the assertion above a statement about `fill` rather than about
        // rotation: the same text at the same angle, left-aligned, and now the extremes ARE the
        // line. This is why every angled cell of both committed fixtures is blind to the swap.
        Laid laid = Lay(TestSheets.Text("A1", ShortWord), Rotated(HorizontalAlignment.Left));

        double advance = Advance(laid.Ops.ShouldHaveSingleItem());

        laid.Content.RotatedHeightPt.ShouldNotBeNull();
        laid.Content.RotatedHeightPt.Value.ShouldBe(
            RotatedBlock.ContentHeightPt(advance, laid.LineHeightPt, Rotation),
            1e-9);
    }

    [Fact]
    public void Step_1_s_exclusion_is_the_angled_arm_and_not_every_rotation_the_attribute_states()
    {
        // §8.5's trigger less §8.6 step 1's exclusion, as a table. The angled half of
        // `@textRotation` is out however the cell asked to wrap — through `wrapText` or through an
        // alignment that implies it — and the four values are the two halves of §8.6's range and
        // the boundary between them, the same four the committed fixture states.
        foreach (int rotation in RotationFixtures.AngledRotations)
        {
            Wraps(rotation, CellAlignment.Default with { WrapText = true, TextRotation = rotation })
                .ShouldBeFalse($"@textRotation={rotation} with wrapText");
            Wraps(
                rotation,
                CellAlignment.Default with { Horizontal = HorizontalAlignment.Justify, TextRotation = rotation })
                .ShouldBeFalse($"@textRotation={rotation} with justify");
            Wraps(
                rotation,
                CellAlignment.Default with { Horizontal = HorizontalAlignment.Distributed, TextRotation = rotation })
                .ShouldBeFalse($"@textRotation={rotation} with distributed");
        }

        // The two values the exclusion must NOT reach. 0 is the control every wrapped cell in this
        // project already is; 255 is the one this clause could have swept up by being written
        // against the attribute instead of against the angle, and no committed workbook holds one.
        CellContentLayout.WrapApplies(CellAlignment.Default with { WrapText = true, TextRotation = 0 })
            .ShouldBeTrue("@textRotation=0 with wrapText");

        // 255 is out as well, and by the OTHER paragraph of §8.6: the stacked branch divides a cell
        // into grapheme clusters, so there are no lines for step 2's fill to fill. It is asserted
        // beside the angled arm because one attribute carries both and one clause now answers both
        // — a predicate written against the angle alone would say `true` here and the cell would
        // still not be wrapped, which is a predicate that no longer describes the cell.
        CellContentLayout.WrapApplies(Stacked(wrapText: true)).ShouldBeFalse("stacked with wrapText");
        CellContentLayout
            .WrapApplies(Stacked(wrapText: false) with { Horizontal = HorizontalAlignment.Justify })
            .ShouldBeFalse("stacked with justify");

        // And the angled arm is still read through AngleDegrees rather than through the attribute:
        // a stacked cell has no angle, so the two exclusions are told apart by what they refuse.
        CellContentLayout.AngledRotation(Stacked(wrapText: true)).ShouldBeNull();

        // Both halves of the clause refuse a missing alignment, as the pass's other predicates do:
        // a cell's format is never null, and a caller that passed one would be asking about no cell.
        Should.Throw<ArgumentNullException>(() => CellContentLayout.WrapApplies(null!));
        Should.Throw<ArgumentNullException>(() => CellContentLayout.AngledRotation(null!));

        static bool Wraps(int rotation, CellAlignment alignment)
        {
            // Read the angled arm too, so the row above is a claim about the exclusion rather than
            // about whichever of the two halves happened to answer first.
            CellContentLayout.AngledRotation(alignment).ShouldNotBeNull($"@textRotation={rotation}");
            return CellContentLayout.WrapApplies(alignment);
        }
    }

    [Fact]
    public void A_stacked_cell_takes_section_8_6_s_own_branch_and_earns_no_wrap_or_rotation_entry()
    {
        // The table above, through the pass. A stacked cell stating `wrapText` is NOT a §8.5 step 2
        // occurrence: §8.6's stacked paragraph divides it into grapheme clusters instead, so the
        // fill never runs and the entry a wrapped cell earns would be a claim about a division
        // nothing made. What the cell earns instead is this section's own id.
        Laid stacked = Lay(TestSheets.Text("A1", LongLine), Xf() with { Alignment = Stacked(wrapText: true) });

        Entries(stacked, Features.F_LAY_Wrap).ShouldBeEmpty();
        stacked.Report.Feature(Features.F_LAY_Stacked, FeatureStatus.Rendered).ShouldNotBeNull();

        // The division really did happen on clusters and not on the width: `LongLine` is far wider
        // than the cell, and every one of its characters is its own op on its own baseline.
        stacked.Ops.Count.ShouldBe(LongLine.Length);
        stacked.Content.LineCount.ShouldBe(LongLine.Length);

        // And §8.6's angled rules did not reach it: no h′ was published for a cell that has no
        // angle, and nothing was recorded under `F-LAY-rotation` — that id is the angled child's,
        // and a stacked cell filed under it would be this pass claiming a decision it did not make.
        // The stacked branch publishes its own §3.2 number instead.
        stacked.Content.RotatedHeightPt.ShouldBeNull();
        stacked.Content.StackedHeightPt.ShouldNotBeNull();
        stacked.Content.StackedHeightPt.Value.ShouldBe(LongLine.Length * stacked.LineHeightPt, 1e-9);
        Entries(stacked, Features.F_LAY_Rotation).ShouldBeEmpty();

        // The control: the same text and the same wrap at an ANGLE loses the wrap entry and earns
        // the rotation one. The difference between the two cells is the value of `@textRotation`.
        // `LongLine` carries no hard break, so the emptiness below is a statement about the SOFT
        // fill alone and must not be read as a general rule about angled cells. One that step 1 DID
        // divide still earns the entry — RotationFixtureTests
        // .An_angled_cell_divided_by_a_hard_break_still_earns_the_wrap_entry is where that is held.
        Laid angled = Lay(TestSheets.Text("A1", LongLine), Rotated(HorizontalAlignment.General, wrapText: true));

        Entries(angled, Features.F_LAY_Wrap).ShouldBeEmpty();
        angled.Report.Feature(Features.F_LAY_Rotation, FeatureStatus.Unsupported).ShouldNotBeNull();
        angled.Content.RotatedHeightPt.ShouldNotBeNull();
    }

    [Fact]
    public void An_angled_cell_that_asked_to_wrap_owes_no_dictionary_script_entry_and_its_upright_control_does()
    {
        // Step 1's exclusion and FS-06 §12's entry are settled in one method by one flag: the
        // `wraps` §8.6 takes off an angled cell is the same `wraps` that gates the page-side arm
        // ReportLineBreak is answered from. So the exclusion does not only suppress the fill — it
        // also silences an entry a DIFFERENT module owns, on the one cell shape both rules describe.
        // Neither side's tests could hold that: §8.5's closing paragraph has no angled cell and this
        // section's fixtures hold no dictionary script.
        //
        // Both halves of that entry's trigger are satisfied here, and each is measured rather than
        // assumed, so the emptiness below is the exclusion and not a cell that never qualified.
        LineBreaker.Segment(DictionaryRun).Count.ShouldBe(1, "the run offers no interior opportunity");
        LineBreaker.DictionaryScripts(DictionaryRun).ShouldBe([ThaiScript]);

        Laid angled = Lay(
            TestSheets.Text("A1", DictionaryRun),
            Rotated(HorizontalAlignment.General, wrapText: true));

        // The page's half: the drawn line really is over `wIn`, which is the comparison
        // `loneUnitSpill` is the complement of. Only the `wraps` gate stands between this cell and
        // the entry — take it out and the cell reports a break decision no fill of it ever made.
        Advance(angled.Ops.ShouldHaveSingleItem())
            .ShouldBeGreaterThan(ContentGeometry.InnerWidth(WidthPt) + LayoutConstants.Eps);

        // The claim: step 2 never ran over this text, so nothing about how it would have been
        // divided is owed — the same reading `A_cell_that_does_not_wrap_reaches_no_step_2_and_so
        // _owes_nothing` holds for an unwrapped cell, reached here through §8.6 instead.
        Entries(angled, Features.F_TXT_Linebreak).ShouldBeEmpty();

        // And what the cell IS owed, so the emptiness is not this pass falling silent about it: the
        // clipping a reader might mistake for an unreported break is §8.6's, and it is recorded.
        angled.Report.Feature(Features.F_LAY_Rotation, FeatureStatus.Unsupported).ShouldNotBeNull();

        // The control, and it carries the verdict. Same text, same `wrapText`, same box, angle
        // taken off — and the entry appears. Without this arm the assertion above would hold just
        // as well over a rig that cannot produce an `F-TXT-linebreak` occurrence at all.
        Laid upright = Lay(
            TestSheets.Text("A1", DictionaryRun),
            Xf() with { Alignment = CellAlignment.Default with { WrapText = true } });

        Entries(upright, Features.F_TXT_Linebreak)
            .ShouldHaveSingleItem()
            .Status.ShouldBe(FeatureStatus.Approximated);
        Entries(upright, Features.F_LAY_Rotation).ShouldBeEmpty();
    }

    /// <summary>Every entry one feature id carries in a sealed report, at any status.</summary>
    private static IReadOnlyList<FeatureEntry> Entries(Laid laid, string id) =>
    [
        .. laid.Report.Features.Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal)),
    ];

    /// <summary>An op's advance width — what the cell font made of its text at the size it drew.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>An alignment stating the stacked 255, and nothing else but the wrap under test.</summary>
    private static CellAlignment Stacked(bool wrapText) =>
        CellAlignment.Default with { WrapText = wrapText, TextRotation = CellAlignment.StackedRotation };

    /// <summary>An <c>xf</c> stating <see cref="Rotation"/> and one of §8.2's rows.</summary>
    private static CellFormat Rotated(HorizontalAlignment horizontal, bool wrapText = false) =>
        Xf() with
        {
            Alignment = CellAlignment.Default with
            {
                Horizontal = horizontal,
                WrapText = wrapText,
                TextRotation = Rotation,
            },
        };

    /// <summary>Lays one cell out at a stated rect, through <see cref="CellContentLayout"/> itself.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="format">Its <c>xf</c> — the only one in the table, so the cell takes index 0.</param>
    /// <returns>What the pass produced, the report it wrote, and the line height it drew at.</returns>
    /// <remarks>
    /// The same arrangement <see cref="CellContentLinesTests"/> uses, stated again rather than
    /// shared: that helper is private to a class about §8.5 and §8.7, and this one seals the report
    /// as well, which those assertions have no use for.
    /// </remarks>
    private static Laid Lay(Cell cell, CellFormat format)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);

        StyleTable styles = Styles([format]);
        var fonts = new CellFonts(styles, text.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);
        var pass = new CellContentLayout(
            text.Shaper,
            fonts,
            new CellDisplayFormatter(styles, CultureSpec.EnUs, DateSystem.Date1900, report),
            styles,
            report);

        Sheet sheet = Of([PlainRow(1, cell)], columns: []);
        CellContent content = pass.Layout(new CellSite(
            sheet,
            sheet.Rows[0],
            cell,
            format,
            WidthPt,
            HeightPt,
            FirstColumn: 1,
            LastColumn: 1,
            new SheetGrid(
                [new ColMetric(1, WidthPt, Hidden: false)],
                [new RowMetric(1, HeightPt, false, false)],
                WidthPt,
                HeightPt,
                7),
            new MergeIndex(sheet.Merges),
            ErrorDisplay.Displayed))!;

        content.ShouldNotBeNull();

        CellFont font = fonts.Of(format.FontId);
        FontMetrics metrics = fonts.MetricsOf(fonts.Resolve(font.Key, ReportLocation.ForSheet(sheet.Name)));

        return new Laid(content, LayoutReport.Seal(report), metrics.LineHeightPt(font.SizePt));
    }

    /// <summary>One cell laid out at the pass's boundary, with the report it wrote and its line height.</summary>
    /// <param name="Content">What the pass produced.</param>
    /// <param name="Report">The sealed report of that one cell.</param>
    /// <param name="LineHeightPt">The cell font's line height at the size it drew, in points.</param>
    private sealed record Laid(CellContent Content, CompatibilityReport Report, double LineHeightPt)
    {
        internal IReadOnlyList<IrTextOp> Ops => CellOps.Text(Content);

        internal IReadOnlyList<double> Advances => [.. Ops.Select(Advance)];
    }
}
