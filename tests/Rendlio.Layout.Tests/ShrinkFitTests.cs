namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.7 steps 1–4 over synthetic measurements — the shapes of "widest line at a size" a real
/// face cannot be made to produce on demand.
/// </summary>
/// <remarks>
/// <para>
/// <b>Synthetic on purpose, and it is what makes step 2's own sentence testable.</b> "Reshaping at
/// <c>sizePt × f</c> each probe (advances are <b>not</b> assumed linear)" is a claim that can only
/// fail one way — a search that scaled one measurement instead of taking new ones — and a bundled
/// face's advances are near enough to linear that both implementations would agree on it to more
/// decimal places than step 3's quantum — 1 % of the cell's own size, so 0.11 pt at the 11 pt these
/// cases start from — can see. A measurement that is deliberately <em>not</em>
/// linear separates them by points:
/// <see cref="A_search_probes_each_size_rather_than_scaling_one_measurement"/> is the assertion the
/// section's DoD asks for.
/// </para>
/// <para>
/// The delegate also counts its calls, which is how the hostile-input bound is pinned as a number
/// rather than as a claim (<see cref="Every_search_terminates_within_the_stated_probe_bound"/>).
/// </para>
/// </remarks>
public sealed class ShrinkFitTests
{
    /// <summary>The cell size every case here starts from — the Normal font's.</summary>
    private const double NaturalPt = 11.0;

    [Fact]
    public void A_widest_line_that_already_fits_is_step_1s_early_exit()
    {
        // §8.7 step 1: "Shape at natural size; if widest ≤ wIn − indent + EPS → done." One
        // measurement, no search, and the natural size back.
        var probe = new Probe(static _ => 10.0);
        ShrinkFitResult result = ShrinkFit.Search(NaturalPt, availableWidthPt: 10.0, probe.Measure);

        result.SizePt.ShouldBe(NaturalPt);
        result.Shrunk.ShouldBeFalse();
        result.Fits.ShouldBeTrue();
        result.FloorReached.ShouldBeFalse();
        probe.Calls.ShouldBe(1);
    }

    [Fact]
    public void The_early_exit_is_tolerant_by_EPS_on_the_side_section_8_7_puts_it()
    {
        // The comparison is `≤ available + EPS`, so a line whose advance lands one representation
        // step past the box is not shrunk for it — the same tolerance §8.2's fill and §8.10's
        // "provably fits" use, on the same side.
        ShrinkFit.Search(NaturalPt, 10.0, _ => 10.0 + (LayoutConstants.Eps / 2.0)).Shrunk.ShouldBeFalse();
        ShrinkFit.Search(NaturalPt, 10.0, _ => 10.0 + (LayoutConstants.Eps * 2.0)).Shrunk.ShouldBeTrue();
    }

    [Fact]
    public void A_search_probes_each_size_rather_than_scaling_one_measurement()
    {
        // The DoD's assertion. This measurement is a cliff rather than a ramp: everything from 5 pt
        // up is far too wide, everything below it fits easily. No scaling of the natural
        // measurement can find that edge — a linear model of (11 pt → 100 pt wide) says the box
        // needs 11 × 10/100 = 1.1 pt and would quantize to the floor. Probing finds the cliff.
        var probe = new Probe(static size => size >= 5.0 ? 100.0 : 1.0);
        ShrinkFitResult result = ShrinkFit.Search(NaturalPt, availableWidthPt: 10.0, probe.Measure);

        // Twenty halvings put the largest fitting scale a hair under 5/11, so the size is a hair
        // under 5 pt and step 3's quantization takes it down to the whole percent below: one percent
        // of 11 pt is 0.11, and 5/0.11 is 45.45, so 45 × 0.11 = 4.95.
        result.SizePt.ShouldBe(4.95, tolerance: LayoutConstants.Eps);
        result.Shrunk.ShouldBeTrue();
        result.Fits.ShouldBeTrue();
        result.FloorReached.ShouldBeFalse();

        // And the control that gives the number its meaning: the same cell under advances that DO
        // scale linearly lands nearly four points lower, at 11 × 10/100 = 1.1 pt — which the percent
        // step represents exactly, so it is the linear answer itself rather than a quantization of
        // it. A search that scaled one measurement would have returned this for the cliff too.
        ShrinkFit.Search(NaturalPt, 10.0, static size => 100.0 * size / NaturalPt)
            .SizePt.ShouldBe(1.1, tolerance: LayoutConstants.Eps);
    }

    [Fact]
    public void The_final_size_is_quantized_down_to_the_step_LayoutConstants_states()
    {
        // §8.7 step 3: "Quantize the final size down to 1 % steps of the cell's own font size."
        // Down, never to nearest — rounding up could undo the fit the search just found. The cliff
        // at 6 pt makes the exact answer a hair under 6; one percent of 11 pt is 0.11, and 6/0.11 is
        // 54.54, so the step lands on 54 × 0.11 = 5.94 and would be 6.05 if it rounded up.
        ShrinkFitResult result = ShrinkFit.Search(NaturalPt, 10.0, static size => size >= 6.0 ? 100.0 : 1.0);

        // A ratio to a whole number and not `%`: the remainder of an exact multiple is not
        // reliably zero in binary, and would make this a test of the representation.
        double steps = result.SizePt / (LayoutConstants.ShrinkToFitQuantumFraction * NaturalPt);
        result.SizePt.ShouldBe(5.94, tolerance: LayoutConstants.Eps);
        Math.Abs(steps - Math.Round(steps)).ShouldBeLessThan(1e-6);
        result.Fits.ShouldBeTrue();
    }

    [Fact]
    public void Text_no_size_carries_lands_on_the_floor_and_says_it_does_not_fit()
    {
        // §8.7 step 4's condition, both halves: the floor reached AND the text still too wide. That
        // pair is what CellContentLayout turns into W3011 and the `approximated` entry.
        ShrinkFitResult result = ShrinkFit.Search(NaturalPt, 10.0, static _ => 1000.0);

        result.SizePt.ShouldBe(LayoutConstants.ShrinkToFitFloorPt);
        result.FloorReached.ShouldBeTrue();
        result.Fits.ShouldBeFalse();
        result.Shrunk.ShouldBeTrue();
    }

    [Fact]
    public void The_shipped_floor_detail_names_the_half_of_OPEN_4_that_is_still_open()
    {
        // The sentence above is the entry's condition; this is the sentence it hands the reader,
        // and it went stale exactly once — which is why it is pinned now. The 2026-11-28 rig run
        // measured step 3's quantum and narrowed OPEN-4 to the floor, FS-03 and LayoutConstants
        // both moved, and the detail went on telling a user that "the 0.25 pt quantization
        // step" was provisional. Nothing read the literal, so the suite stayed green over a false
        // statement in the shipped compat report — the one FS-09 makes a product feature.
        CellContentLayout.ShrinkFloorApproximatedDetail
            .ShouldContain("The floor is provisional under FS-03 OPEN-4", Case.Sensitive);
        CellContentLayout.ShrinkFloorApproximatedDetail
            .ShouldContain("the quantization step is measured", Case.Sensitive);

        // …and the refuted number is gone rather than re-worded around.
        CellContentLayout.ShrinkFloorApproximatedDetail.ShouldNotContain("0.25");

        // The detail and the row it cites are one fact, not two: naming only the floor is correct
        // because OPEN-4 *is* only the floor now. A row re-widened without re-reading the string —
        // or a string narrowed ahead of the reading — fails here.
        string filed = RepoPaths.Lines("docs/FS/FS-03-layout-print.md")
            .Single(line => line.StartsWith("| OPEN-4 |", StringComparison.Ordinal));

        filed.ShouldContain("Narrowed to the floor", Case.Sensitive);
    }

    [Fact]
    public void A_cell_already_at_or_below_the_floor_is_not_searched_and_reports_the_floor()
    {
        // [fMin, 1] is empty or a point for such a cell, so there is nothing to binary-search. It is
        // drawn as it is, and the floor is "hit" in step 4's sense — the smallest size this release
        // will draw is the one the text was refused at.
        var probe = new Probe(static _ => 1000.0);
        ShrinkFitResult result = ShrinkFit.Search(0.5, 10.0, probe.Measure);

        result.SizePt.ShouldBe(0.5);
        result.FloorReached.ShouldBeTrue();
        result.Fits.ShouldBeFalse();
        result.Shrunk.ShouldBeFalse();
        probe.Calls.ShouldBe(1);
    }

    [Fact]
    public void A_cell_narrower_than_its_own_insets_is_refused_at_the_floor_rather_than_looped_on()
    {
        // §8.1's inner width goes negative for a column under 3 pt, and §8.7 is handed it as-is.
        // Nothing fits a negative box, so the answer is the floor and step 4's report — the same
        // answer as any other unfittable cell, reached without a special case.
        ShrinkFitResult result = ShrinkFit.Search(NaturalPt, availableWidthPt: -1.5, static _ => 0.0);

        result.SizePt.ShouldBe(LayoutConstants.ShrinkToFitFloorPt);
        result.FloorReached.ShouldBeTrue();
    }

    [Fact]
    public void Every_search_terminates_within_the_stated_probe_bound()
    {
        // The hostile-input duty, as a number. Whatever the measurement does — fits, never fits,
        // oscillates between the two on a schedule nothing can predict — one cell costs at most
        // step 1's probe, ShrinkFit.Iterations of the search, and step 3's re-measurement. The
        // search is over the scale and not over the characters, so a megastring costs this too.
        int bound = ShrinkFit.Iterations + 2;

        foreach (Func<double, double> measurement in Measurements())
        {
            var probe = new Probe(measurement);
            ShrinkFit.Search(NaturalPt, 10.0, probe.Measure);
            probe.Calls.ShouldBeLessThanOrEqualTo(bound);
        }
    }

    [Fact]
    public void An_unbreakable_megastring_is_measured_the_same_number_of_times_as_one_glyph()
    {
        // The claim the bound above rests on, stated the way the hostile-input criterion asks: the
        // cost is a function of the search and not of the input. A million characters and one
        // character take the same probes; only each probe's own measurement is longer.
        var mega = new Probe(static size => 1_000_000.0 * size);
        var single = new Probe(static size => 100.0 * size);

        ShrinkFit.Search(NaturalPt, 10.0, mega.Measure);
        ShrinkFit.Search(NaturalPt, 10.0, single.Measure);

        mega.Calls.ShouldBe(single.Calls);
    }

    [Fact]
    public void AnyFittingSize_asks_once_at_the_floor_and_answers_section_8_1s_clause()
    {
        // §8.1's "no shrink-that-fits", which only §8.7 can answer. One probe, at the smallest size
        // the section will draw: if that does not fit, nothing in [fMin, 1] does — the same
        // monotonicity step 2's binary search already rests on, made once instead of twenty times.
        var carried = new Probe(static size => size <= LayoutConstants.ShrinkToFitFloorPt ? 1.0 : 1000.0);
        ShrinkFit.AnyFittingSize(NaturalPt, 10.0, carried.Measure).ShouldBeTrue();
        carried.Calls.ShouldBe(1);
        carried.Sizes.ShouldHaveSingleItem().ShouldBe(LayoutConstants.ShrinkToFitFloorPt);

        ShrinkFit.AnyFittingSize(NaturalPt, 10.0, static _ => 1000.0).ShouldBeFalse();

        // A natural size already below the floor is probed at itself, which is the only size it has.
        var tiny = new Probe(static _ => 1000.0);
        ShrinkFit.AnyFittingSize(0.5, 10.0, tiny.Measure).ShouldBeFalse();
        tiny.Sizes.ShouldHaveSingleItem().ShouldBe(0.5);
    }

    [Fact]
    public void The_search_refuses_a_size_that_is_not_a_size_and_a_measurement_that_is_not_there()
    {
        // The public boundary of an internal seam six children reach: a NaN size would make every
        // probe NaN and land a non-finite advance in the IR from a stage that had already returned.
        Should.Throw<ArgumentOutOfRangeException>(() => ShrinkFit.Search(double.NaN, 10.0, static _ => 0.0));
        Should.Throw<ArgumentOutOfRangeException>(() => ShrinkFit.Search(0.0, 10.0, static _ => 0.0));
        Should.Throw<ArgumentNullException>(() => ShrinkFit.Search(NaturalPt, 10.0, null!));
        Should.Throw<ArgumentNullException>(() => ShrinkFit.AnyFittingSize(NaturalPt, 10.0, null!));
    }

    [Fact]
    public void Two_searches_over_one_measurement_agree()
    {
        // FS-03 §1's determinism at this seam: the search carries no state between calls, so the
        // same measurement gives the same size — including the probe sizes, in the same order.
        var first = new Probe(static size => size >= 5.0 ? 100.0 : 1.0);
        var second = new Probe(static size => size >= 5.0 ? 100.0 : 1.0);

        ShrinkFit.Search(NaturalPt, 10.0, first.Measure).ShouldBe(ShrinkFit.Search(NaturalPt, 10.0, second.Measure));
        first.Sizes.ShouldBe(second.Sizes);
    }

    /// <summary>Measurements whose shape the search must survive, none of them a real face's.</summary>
    private static IEnumerable<Func<double, double>> Measurements()
    {
        yield return static _ => 1000.0;
        yield return static _ => 0.0;
        yield return static size => 1_000_000.0 * size;
        yield return static size => size >= 5.0 ? 100.0 : 1.0;
        yield return static size => size <= 5.0 ? 100.0 : 1.0;
        yield return static size => double.IsEvenInteger(Math.Floor(size * 1e6)) ? 1.0 : 1000.0;
    }

    /// <summary>A measurement that records what it was asked, so a bound can be a number.</summary>
    private sealed class Probe(Func<double, double> measurement)
    {
        private readonly List<double> _sizes = [];

        /// <summary>How many times the search measured.</summary>
        internal int Calls => _sizes.Count;

        /// <summary>The sizes it measured at, in order.</summary>
        internal IReadOnlyList<double> Sizes => _sizes;

        /// <summary>The delegate to hand <see cref="ShrinkFit.Search"/>.</summary>
        internal double Measure(double sizePt)
        {
            _sizes.Add(sizePt);
            return measurement(sizePt);
        }
    }
}
