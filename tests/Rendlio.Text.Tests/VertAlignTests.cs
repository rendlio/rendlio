using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §7 — superscript and subscript runs: the <c>2/3</c> effective size the glyphs are emitted
/// at, the baseline shifts taken from the <b>original</b> run size, and the pair §8 reads off the
/// shaper's own output.
/// </summary>
/// <remarks>
/// <para>
/// The three factors are provisional under FS-06 OPEN-4 and every number below is written as a
/// product of one of them, never as a decimal literal: a test that spelled <c>3.63</c> would have to
/// be edited in the same breath as the constant it is meant to hold, and the two edits are exactly
/// what "never tune the constants to make a diff look better" is about. What the arithmetic is
/// checked against instead is the *shape* of §7's rule — that the scale is applied to the glyphs and
/// the shift is not, that the shift is a fraction of the size the run asked for rather than of the
/// reduced one, and that each run in a segment takes its own size.
/// </para>
/// <para>
/// The glyph advances come from <see cref="CarlitoTables"/>, whose values were read out of the
/// vendored font's own binary tables — so an advance here has to agree with the font's <c>hmtx</c>
/// and not merely with this pipeline.
/// </para>
/// </remarks>
public sealed class VertAlignTests
{
    /// <summary>The size the single-size cases ask for — FS-06 §7's fixture size.</summary>
    private const double SizePt = TextFixtures.VertAlignSizePt;

    /// <summary>The second size the mixed-size cases ask for.</summary>
    private const double SecondSizePt = TextFixtures.VertAlignSecondSizePt;

    [Fact]
    public void The_three_factors_are_the_ones_FS_06_7_states()
    {
        // The scale as the fraction the FS writes, not as a transcription of it: 0.6667 and 0.667 are
        // both "2/3" to a reader and neither is the nearest binary64 to it.
        VertAlignGeometry.ScaleFactor.ShouldBe(2.0 / 3.0);
        VertAlignGeometry.SuperscriptShiftFactor.ShouldBe(0.33);
        VertAlignGeometry.SubscriptShiftFactor.ShouldBe(0.25);
    }

    [Fact]
    public void A_superscript_run_is_emitted_at_two_thirds_size_and_raised_off_the_baseline()
    {
        using var run = new ShaperRun(TestOptions.Default);

        IrTextOp op = run.Shape(ShapedRuns.Of("2", vertAlign: VertAlignKind.Superscript))
            .Ops.ShouldHaveSingleItem();

        op.SizePt.ShouldBe(VertAlignGeometry.ScaleFactor * SizePt);

        // Negative because the IR's y grows downwards (FS-00 §6) and a superscript is above the
        // baseline. The sign is half the claim: a shift of the right magnitude the wrong way puts the
        // exponent under the line.
        op.YBaselinePt.ShouldBe(-(VertAlignGeometry.SuperscriptShiftFactor * SizePt));
        op.YBaselinePt.ShouldBeLessThan(0.0);
    }

    [Fact]
    public void A_subscript_run_is_emitted_at_two_thirds_size_and_lowered_below_the_baseline()
    {
        using var run = new ShaperRun(TestOptions.Default);

        IrTextOp op = run.Shape(ShapedRuns.Of("2", vertAlign: VertAlignKind.Subscript))
            .Ops.ShouldHaveSingleItem();

        op.SizePt.ShouldBe(VertAlignGeometry.ScaleFactor * SizePt);
        op.YBaselinePt.ShouldBe(VertAlignGeometry.SubscriptShiftFactor * SizePt);
        op.YBaselinePt.ShouldBeGreaterThan(0.0);
    }

    [Fact]
    public void A_baseline_run_keeps_its_own_size_and_the_segments_own_baseline()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape(ShapedRuns.Of("2"));

        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.SizePt.ShouldBe(SizePt);
        op.YBaselinePt.ShouldBe(0.0);
        line.RunPlacements.ShouldHaveSingleItem().ShouldBe(new RunPlacement(SizePt, 0.0));
    }

    [Theory]
    [InlineData(VertAlignKind.Superscript)]
    [InlineData(VertAlignKind.Subscript)]
    public void The_shift_is_a_fraction_of_the_original_size_and_not_of_the_reduced_one(VertAlignKind vertAlign)
    {
        using var run = new ShaperRun(TestOptions.Default);

        IrTextOp op = run.Shape(ShapedRuns.Of("2", vertAlign: vertAlign)).Ops.ShouldHaveSingleItem();

        double factor = vertAlign == VertAlignKind.Superscript
            ? VertAlignGeometry.SuperscriptShiftFactor
            : VertAlignGeometry.SubscriptShiftFactor;

        // FS-06 §7: "shifts computed from the original run size". The two readings differ by exactly
        // the scale — 3.63 pt against 2.42 pt at 11 pt — and the wrong one still looks like a
        // superscript, which is why this asserts the magnitude against both candidates rather than
        // only against the one it expects.
        double fromOriginal = factor * SizePt;
        double fromReduced = factor * op.SizePt;

        Math.Abs(op.YBaselinePt).ShouldBe(fromOriginal);
        Math.Abs(op.YBaselinePt).ShouldNotBe(fromReduced);
        fromReduced.ShouldBeLessThan(fromOriginal);
    }

    [Fact]
    public void In_one_segment_each_run_takes_its_shift_from_its_own_size()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The fixture's mixed-size cell: two baseline runs at 11 pt and both shifted directions at
        // 24 pt. A shaper that read the size off the segment, the cell or the first run would give
        // both shifted runs 11 pt's shift, and every op below would still be a plausible superscript.
        ShapedLine line = run.Shape(ShapedRuns.OfCell(TextFixtures.MixedSizeCell));

        line.RunPlacements.ShouldBe(
        [
            new RunPlacement(SizePt, 0.0),
            new RunPlacement(
                VertAlignGeometry.ScaleFactor * SecondSizePt,
                -(VertAlignGeometry.SuperscriptShiftFactor * SecondSizePt)),
            new RunPlacement(SizePt, 0.0),
            new RunPlacement(
                VertAlignGeometry.ScaleFactor * SecondSizePt,
                VertAlignGeometry.SubscriptShiftFactor * SecondSizePt),
        ]);

        // And the two sizes really are different, so the assertion above cannot hold by the two
        // fractions coinciding.
        SecondSizePt.ShouldNotBe(SizePt);
    }

    [Fact]
    public void The_glyph_advances_are_the_reduced_size_conversion()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape(ShapedRuns.Of("2", vertAlign: VertAlignKind.Superscript));

        // FS-06 §6.6's formula with §7's effective size in it: the same design units out of the
        // font's hmtx, two-thirds of the points. "Shaped at the reduced size" is a claim about the
        // advances and not only about IrTextOp.SizePt — an op that carried the reduced size and
        // full-size advances would draw small digits at wide spacing.
        double reduced = VertAlignGeometry.ScaleFactor * SizePt;
        IrGlyph glyph = line.Ops.ShouldHaveSingleItem().Glyphs.ShouldHaveSingleItem();

        glyph.Gid.ShouldBe(CarlitoTables.DigitTwo);
        glyph.AdvPt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceTwo, reduced));
        glyph.AdvPt.ShouldNotBe(CarlitoTables.Pt(CarlitoTables.AdvanceTwo));
        line.RunAdvancesPt.ShouldHaveSingleItem().ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceTwo, reduced));
    }

    [Fact]
    public void A_vertAlign_run_draws_the_same_glyph_the_baseline_would()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-06 §7 states a scale and a shift; §6.5's feature set is closed and carries no `sups` or
        // `subs`. So the glyph is the ordinary DIGIT TWO, not U+00B2 and not a sups variant of it —
        // an implementation that reached for the font's own superscript forms would be inventing a
        // rule the FS does not have.
        ShapedLine line = run.Shape(
            ShapedRuns.Of("2"),
            ShapedRuns.Of("2", vertAlign: VertAlignKind.Superscript),
            ShapedRuns.Of("2", vertAlign: VertAlignKind.Subscript));

        line.Ops.Count.ShouldBe(3);
        line.Ops.ShouldAllBe(op => op.Glyphs.Count == 1);
        line.Ops.Select(static op => op.Glyphs[0].Gid).ShouldBe(
            [CarlitoTables.DigitTwo, CarlitoTables.DigitTwo, CarlitoTables.DigitTwo]);
        line.Ops.Select(static op => op.Unicode).ShouldBe(["2", "2", "2"]);
    }

    [Fact]
    public void The_pen_carries_on_horizontally_at_the_reduced_width()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // H₂O: the subscript narrows the pen's step and moves nothing else. FS-06 §7 shifts the
        // baseline only, so the run after a subscript starts where the subscript's own advance left
        // the pen and sits back on the segment baseline.
        ShapedLine line = run.Shape(ShapedRuns.OfCell(TextFixtures.SubscriptCell));

        double reduced = VertAlignGeometry.ScaleFactor * SizePt;
        double h = CarlitoTables.Pt(CarlitoTables.AdvanceH);
        double two = CarlitoTables.Pt(CarlitoTables.AdvanceTwo, reduced);
        double o = CarlitoTables.Pt(CarlitoTables.AdvanceO);

        line.Ops.Count.ShouldBe(3);
        line.Ops.Select(static op => op.XPt).ShouldBe([0.0, h, h + two]);
        line.Ops.Select(static op => op.YBaselinePt).ShouldBe(
            [0.0, VertAlignGeometry.SubscriptShiftFactor * SizePt, 0.0]);
        line.RunAdvancesPt.ShouldBe([h, two, o]);
        line.AdvancePt.ShouldBe(h + two + o);
    }

    [Fact]
    public void The_placement_of_every_styled_run_is_the_pair_its_ops_carry()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-06 §7's last bullet hands §8 "the reduced size's metrics at the shifted baseline", and
        // ShapedLine.RunPlacements is that handoff. It has to be the same two numbers the ops were
        // built from, or a decoration would be drawn for a run that was painted somewhere else.
        ShapedLine line = run.Shape(ShapedRuns.OfCell(TextFixtures.MixedSizeCell));

        // Every run of this cell is one script, one font and non-empty, so it emitted exactly one op
        // and index i of the two lists is the same run — asserted rather than assumed, because the
        // loop below leans on it.
        line.Ops.Count.ShouldBe(line.RunPlacements.Count);

        for (int index = 0; index < line.Ops.Count; index++)
        {
            RunPlacement placement = line.RunPlacements[index];
            placement.EffectiveSizePt.ShouldBe(line.Ops[index].SizePt);
            placement.YBaselinePt.ShouldBe(line.Ops[index].YBaselinePt);
        }
    }

    [Fact]
    public void A_run_that_filtering_emptied_still_carries_the_placement_it_would_have_had()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.Shape(
            ShapedRuns.Of("", vertAlign: VertAlignKind.Superscript),
            ShapedRuns.Of("2", vertAlign: VertAlignKind.Subscript));

        // Index-aligned with the styled runs, like RunAdvancesPt — a placement is a function of the
        // run's vertAlign and size alone, so the emptied run has one rather than a hole its reader
        // would have to interpret.
        line.Ops.ShouldHaveSingleItem();
        line.RunPlacements.ShouldBe(
        [
            new RunPlacement(
                VertAlignGeometry.ScaleFactor * SizePt,
                -(VertAlignGeometry.SuperscriptShiftFactor * SizePt)),
            new RunPlacement(
                VertAlignGeometry.ScaleFactor * SizePt,
                VertAlignGeometry.SubscriptShiftFactor * SizePt),
        ]);
        line.RunAdvancesPt[0].ShouldBe(0.0);
    }

    [Fact]
    public void A_cell_that_drew_a_vertAlign_run_records_the_feature_rendered()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shape(ShapedRuns.OfCell(TextFixtures.SuperscriptCell));

        // `rendered`, not `approximated`: the engine does exactly what FS-06 §7 states. That §7's
        // own factors are provisional pending OPEN-4 is a property of the specification, not a
        // deviation this conversion made — the same reading §6.5 takes with OPEN-3's feature set.
        FeatureEntry entry = run.Feature(Features.F_TXT_Vertalign, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([TestLocations.Cell]);
        entry.Detail.ShouldBeNull();

        run.Feature(Features.F_TXT_Vertalign, FeatureStatus.Approximated).ShouldBeNull();
        run.Report.Warnings.ShouldBeEmpty();
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
            (Features.F_TXT_Vertalign, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void A_cell_of_baseline_runs_records_nothing_for_vertalign()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shape(ShapedRuns.Of("H"), ShapedRuns.Of("2"), ShapedRuns.Of("O"));

        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void A_vertAlign_run_that_drew_nothing_records_nothing_for_vertalign()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Filtering emptied the only run FS-06 §7 had anything to say about, so no glyph was placed
        // anywhere and an occurrence would name a location where nothing happened.
        run.Shape(ShapedRuns.Of("", vertAlign: VertAlignKind.Superscript), ShapedRuns.Of("x"));

        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void One_occurrence_per_cell_across_the_segments_of_a_wrapped_cell()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Two segments of one cell, each carrying a shifted run. FS-09 §6 aggregates by (id, status),
        // so this is one entry with a count of one location — the cell — and not one per segment.
        run.Shaper.ShapeCell(
            [
                ShapedRuns.OfCell(TextFixtures.SuperscriptCell),
                ShapedRuns.OfCell(TextFixtures.SubscriptCell),
            ],
            TestLocations.Cell);

        FeatureEntry entry = run.Feature(Features.F_TXT_Vertalign, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([TestLocations.Cell]);
    }

    [Fact]
    public void A_second_cell_is_a_second_occurrence()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shaper.Shape(ShapedRuns.OfCell(TextFixtures.SuperscriptCell), TestLocations.Cell);
        run.Shaper.Shape(ShapedRuns.OfCell(TextFixtures.SubscriptCell), TestLocations.OtherCell);

        FeatureEntry entry = run.Feature(Features.F_TXT_Vertalign, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(2);
        entry.Locations.ShouldBe([TestLocations.Cell, TestLocations.OtherCell]);
    }

    [Fact]
    public void A_superscript_run_that_lost_its_glyph_carries_both_entries()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The two decisions are independent and each says what it did: §6.4's chain could not draw
        // U+4E2D with anything, so §6.7 reports the shaping as approximated and warns; §7 placed the
        // run exactly where the FS says, so it reports rendered. A status that collapsed the two
        // would attribute one stage's deviation to the other.
        ShapedLine line = run.Shape(ShapedRuns.Of("\u4E2D", vertAlign: VertAlignKind.Superscript));

        IrTextOp op = line.Ops.ShouldHaveSingleItem();
        op.Glyphs.ShouldHaveSingleItem().Gid.ShouldBe(CarlitoTables.Notdef);
        op.SizePt.ShouldBe(VertAlignGeometry.ScaleFactor * SizePt);
        op.YBaselinePt.ShouldBe(-(VertAlignGeometry.SuperscriptShiftFactor * SizePt));
        line.MissingGlyphCount.ShouldBe(1);

        run.Warnings(TextWarnings.MissingGlyphs).ShouldHaveSingleItem();
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Approximated),
            (Features.F_TXT_Vertalign, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void The_boundary_refuses_a_vertAlign_that_is_not_a_defined_value()
    {
        using var run = new ShaperRun(TestOptions.Default);

        Should.Throw<ArgumentOutOfRangeException>(
            () => run.Shape(ShapedRuns.Of("2", vertAlign: (VertAlignKind)99)));
    }

    [Fact]
    public void Nothing_is_shaped_when_a_vertAlign_is_refused()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The boundary check runs over every segment before the first is shaped, so an undefined
        // value late in a cell cannot leave half of it in the report (FS-00 §10).
        Should.Throw<ArgumentOutOfRangeException>(() => run.Shaper.ShapeCell(
            [[ShapedRuns.Of("x")], [ShapedRuns.Of("2", vertAlign: (VertAlignKind)99)]],
            TestLocations.Cell));

        run.Report.Features.ShouldBeEmpty();
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_geometry_refuses_an_undefined_value_for_an_internal_caller_too()
    {
        // The boundary above is what the public contract promises. This is the same refusal one step
        // in, so a future caller inside this assembly cannot get a silent baseline placement out of
        // a value that means nothing.
        Should.Throw<ArgumentOutOfRangeException>(
            () => VertAlignGeometry.PlacementOf((VertAlignKind)99, SizePt));
    }

    [Fact]
    public void Shaping_a_vertAlign_segment_twice_produces_byte_identical_canonical_IR()
    {
        // The front's standing determinism check (FS-00 §3 R4), over the runs §7 moves.
        ShapeOnce().ShouldBe(ShapeOnce());

        static byte[] ShapeOnce()
        {
            using var run = new ShaperRun(TestOptions.Default);
            return ShapedIr.Canonical(
                run.Resolver,
                run.Shape(ShapedRuns.OfCell(TextFixtures.SuperscriptCell)),
                run.Shape(ShapedRuns.OfCell(TextFixtures.SubscriptCell)),
                run.Shape(ShapedRuns.OfCell(TextFixtures.MixedSizeCell)));
        }
    }

    [Fact]
    public void What_it_emits_for_a_vertAlign_run_is_a_valid_IR_document()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-08 §7 wants a finite yBaselinePt and a sizePt that is a length; a negative baseline is
        // admissible and a negative size would not be, so the superscript exercises the one and
        // proves it did not reach the other.
        ShapedLine line = run.Shape(ShapedRuns.OfCell(TextFixtures.MixedSizeCell));

        IrValidator.Validate(ShapedIr.Document(run.Resolver, line)).Errors.ShouldBeEmpty();
        line.Ops.ShouldAllBe(op => op.SizePt > 0.0);
    }

    [Theory]
    [InlineData(TestCultures.CommaDecimal)]
    [InlineData(TestCultures.TurkishI)]
    public void The_placement_does_not_read_the_ambient_culture(string culture)
    {
        // FS-00 §3 R4: the output is a function of the input and the options. Nothing in §7 formats a
        // number, which is exactly why this is worth pinning — the cheapest way to introduce a
        // culture dependency into geometry is to route a factor through a string.
        byte[] invariant = Shape();
        byte[] localised = TestCultures.In(culture, Shape);

        localised.ShouldBe(invariant);

        static byte[] Shape()
        {
            using var run = new ShaperRun(TestOptions.Default);
            return ShapedIr.Canonical(run.Resolver, run.Shape(ShapedRuns.OfCell(TextFixtures.MixedSizeCell)));
        }
    }
}
