namespace Rendlio.Charts;

/// <summary>
/// One value axis's resolved scale: FS-05 §5 steps 1–8, and the mapping §3's preamble builds on it.
/// </summary>
/// <param name="Min">§5's <c>axisMin</c>.</param>
/// <param name="Max">§5's <c>axisMax</c>.</param>
/// <param name="Unit">§5's major unit — the tick pitch.</param>
/// <param name="MaxMin">
/// <c>c:orientation val="maxMin"</c>: the axis runs the other way and <see cref="Position"/> mirrors.
/// </param>
internal sealed record ValueScale(double Min, double Max, double Unit, bool MaxMin)
{
    /// <summary>The unit §5 gave the axis before its labels were thinned, which its minor marks go by; <see langword="null"/> when they were not.</summary>
    internal double? UnitBeforeThinning { get; init; }

    /// <summary>
    /// Where <paramref name="value"/> sits on this axis as a fraction of its length, 0 at the
    /// low-coordinate end and 1 at the high-coordinate end.
    /// </summary>
    /// <param name="value">A value in axis units.</param>
    /// <returns>The fraction, unclamped — a caller clamps the value, not the position (§3.1 step 4).</returns>
    /// <remarks>
    /// §3's preamble states the vertical case, <c>y(v) = P.bottom − (v − axisMin)/(axisMax − axisMin)
    /// × H</c>, and "orientation maxMin mirrors". Expressed here as a fraction so the transposed
    /// axes of a <c>barDir=bar</c> chart (§3.1's last line) are the same arithmetic read along x, and
    /// so the one place the mirror is applied is this method.
    /// </remarks>
    internal double Position(double value)
    {
        double span = Max - Min;

        // Steps 1–8 cannot produce a degenerate span — step 2 expands a single value and step 6
        // snaps outward from it — so this guard is for a caller that constructed a scale directly.
        // Half is the honest answer for an axis with no extent: every value is at the same place.
        if (span == 0.0)
        {
            return 0.5;
        }

        double fraction = (value - Min) / span;
        return MaxMin ? 1.0 - fraction : fraction;
    }

    /// <summary>The value at tick <paramref name="index"/>, counting from <see cref="Min"/>.</summary>
    /// <param name="index">The tick's index, 0 at <see cref="Min"/>.</param>
    /// <returns>§5's <c>axisMin + i·u</c>, and zero itself where that sum misses it in its last digits.</returns>
    internal double Tick(int index)
    {
        double value = Min + (index * Unit);
        return Math.Abs(value) < Unit * ChartDefaults.ZeroTickTolerance ? 0.0 : value;
    }

    /// <summary>How many major ticks the axis carries, <see cref="Min"/> and <see cref="Max"/> included.</summary>
    /// <remarks>
    /// <para>
    /// Derived by division rather than carried, because §5 step 6 defines <c>d</c> that way and step
    /// 8's explicit <c>c:majorUnit</c> may leave a unit that does not divide the span exactly. The
    /// floor is what keeps a tick off the far side of <see cref="Max"/> in that case; the tick AT
    /// <see cref="Max"/> is the <c>+ 1</c>.
    /// </para>
    /// <para>
    /// <b>Saturating, because step 8's three overrides are the file's numbers.</b> §5 steps 5–7 can
    /// only produce five to ten divisions, but step 8 replaces <c>c:min</c>, <c>c:max</c> and
    /// <c>c:majorUnit</c> with whatever the part states — and <c>majorUnit="1e-9"</c> over a span of
    /// 100 is 10<sup>11</sup> divisions, which <c>(int)</c> wraps to a large negative number. A
    /// wrapped count reached <c>new string[…]</c> and took the whole conversion out as an
    /// <c>OverflowException</c>, so the cast is clamped here rather than guarded at each of the four
    /// call sites. What a caller does with a count larger than it can draw is
    /// <see cref="ValueScaleFactory.Coarsen"/>'s business, and it is reported.
    /// </para>
    /// </remarks>
    internal int TickCount
    {
        get
        {
            double divisions = (Max - Min) / Unit;
            if (double.IsNaN(divisions) || divisions < 0.0)
            {
                return 1;
            }

            // A unit small enough to overflow the division is not "one tick" — it is more ticks than
            // an int can count, which is what the caller has to be told so it can coarsen. A
            // denormal c:majorUnit reached here and reported ONE tick, which drew a single gridline
            // at axisMin and said nothing about the millions the file had asked for.
            if (double.IsPositiveInfinity(divisions))
            {
                return int.MaxValue;
            }

            // A hair below an integer from the division above would drop the last tick, which is the
            // one at axisMax and the one a reader checks first. Nine decimal places is the same
            // shape of tolerance ValueScaleFactory.Round applies before its own floors, and far
            // below anything a division count can carry as signal.
            double rounded = Math.Floor(Math.Round(divisions, 9, MidpointRounding.ToEven)) + 1.0;
            return rounded >= int.MaxValue ? int.MaxValue : (int)rounded;
        }
    }
}

/// <summary>What FS-05 §5 steps 1–8 decided, and whether a documented fallback was taken to get there.</summary>
/// <param name="Scale">The scale.</param>
/// <param name="SpanNotFinite">
/// Whether the bounds §5 arrived at named a span that is not a finite number, so that the scale of
/// zeros stands in their place — FS-05 <c>OPEN-32</c>(q). The factory reports nothing; this is what
/// the caller reports from.
/// </param>
internal readonly record struct ScaleDecision(ValueScale Scale, bool SpanNotFinite);

/// <summary>
/// FS-05 §5's value-axis auto scale, steps 1–8, and nothing else: it decides numbers, draws nothing
/// and reports nothing.
/// </summary>
/// <remarks>
/// <b>Every arithmetic operation here is IEEE-exact.</b> <c>floor(log10(rough))</c> and <c>10^k</c>
/// come from <see cref="ChartMath"/> rather than from the C runtime, for the reason that type's
/// remarks give: a last-place difference in <c>log10</c> moves <c>k</c> across an integer, which
/// moves the unit, which moves every gridline on the page.
/// </remarks>
internal static class ValueScaleFactory
{
    /// <summary>The ladder's mantissas, in the order §5 step 5 walks them.</summary>
    /// <remarks>
    /// §5 step 5 reads <c>u = (f ≤ 1 ? 1 : f ≤ 2 ? 2 : f ≤ 5 ? 5 : 10) × 10^k</c>, so the sequence
    /// step 7 steps along is 1, 2, 5, 10, 20, 50, … — <c>{1,2,5} × 10^k</c> with 10 being the next
    /// decade's 1. This array is the mantissa part; <see cref="Step"/> carries the decade.
    /// </remarks>
    private static readonly int[] Mantissas = [1, 2, 5];

    /// <summary>
    /// Runs §5 steps 1–8 over one axis's plotted data.
    /// </summary>
    /// <param name="data">
    /// The union of the numbers on this axis (§5's <c>dMin</c>/<c>dMax</c>), or <see langword="null"/>
    /// when there is not one among its series' points — §5 step 1.
    /// </param>
    /// <param name="scaling">
    /// <c>c:scaling</c> as the file states it — step 8's <c>c:min</c>, <c>c:max</c> and
    /// <c>c:orientation</c>. <c>c:logBase</c> is the caller's to report (W4016); this method uses a
    /// linear scale whatever it says, which is what §5 step 8 states.
    /// </param>
    /// <param name="majorUnit">Step 8's explicit <c>c:majorUnit</c>, or <see langword="null"/>.</param>
    /// <param name="maxDivisions">
    /// §5 step 7's ceiling on the parts the padded data are cut into: ten, or fewer on an axis too short to keep
    /// that many labels apart.
    /// </param>
    /// <param name="scatter">Whether the axis is one of a scatter's two, which step 3 treats apart.</param>
    /// <param name="shares">Whether the data are shares of a whole: step 4 pads them no further than the whole.</param>
    /// <param name="radar">Whether the axis is a radar's, which ends at its data: step 4 leaves them no room (§3.8).</param>
    /// <param name="digits">
    /// For an axis along the plot, how many digits stand beside each other on it: step 7 leaves each part room for those of
    /// the greatest value. Endless for one up the plot, whose room is counted in lines.
    /// </param>
    /// <returns>The scale, and whether a documented fallback was taken to reach it.</returns>
    internal static ScaleDecision Create(
        ValueRange? data,
        AxisScaling? scaling,
        double? majorUnit,
        int maxDivisions = ChartDefaults.MaxDivisions,
        bool scatter = false,
        bool shares = false,
        bool radar = false,
        double digits = double.PositiveInfinity)
    {
        bool maxMin = scaling?.MaxMin ?? false;
        double? statedMin = scaling?.Min is { } low && double.IsFinite(low) ? low : null;
        double? statedMax = scaling?.Max is { } high && double.IsFinite(high) ? high : null;
        double? statedUnit = majorUnit is { } unit && double.IsFinite(unit) && unit > 0.0 ? unit : null;

        // Step 1. Without a number the axis is that of 0 … 1, padded on a radar too; under a greatest value the file states that of the one below
        // it, padded as 0 … 1 is; and over a least one there is nothing, as over zeros (measured).
        ValueRange range = data ?? (statedMin, statedMax) switch
        {
            (null, { } top) => new ValueRange(top == 1.0 ? 0.0 : top - 1.0 - ChartDefaults.PadFraction, top),
            ({ }, null) => new ValueRange(0.0, 0.0),
            _ => new ValueRange(ChartDefaults.EmptyAxisMin, ChartDefaults.EmptyAxisMax),
        };

        bool spanNotFinite = false;
        ValueScale computed;
        ValueRange padded;
        if (Bare(range, statedMin, statedMax, statedUnit) is { } bare)
        {
            if (!IsFiniteSpan(bare.Min, bare.Max))
            {
                return new ScaleDecision(Empty(maxMin), SpanNotFinite: true);
            }

            padded = bare;
            computed = Cut(bare, maxDivisions, digits, maxMin);
        }
        else
        {
            computed = Computed(range, scaling, maxDivisions, scatter, shares, radar && data is not null, digits, out spanNotFinite, out padded);
        }

        ValueScale scale = Override(computed, padded, statedMin, statedMax, statedUnit, maxDivisions, digits);

        // Step 8's three overrides are the file's own numbers and each is tested for finiteness on
        // its own above — but a c:min of −1e308 beside a c:max of 1e308 is a pair of ordinary
        // doubles whose DIFFERENCE is not one, and the span is what §3's y(v) divides by and what
        // §5's ladder walks the decades of. The pair is dropped whole rather than in half: half of a
        // pair the file stated together is a scale it asked for no more than the whole.
        if (IsFiniteSpan(scale.Min, scale.Max))
        {
            return new ScaleDecision(scale, spanNotFinite);
        }

        return new ScaleDecision(Empty(maxMin), SpanNotFinite: true);
    }

    /// <summary>
    /// §5 step 2's axis with nothing on it: every number on the far side of the one end the file states, or nothing but
    /// zeros. It is as long as that end is far from zero, 1 at zero, and is not padded (measured: 5 … 10 over a
    /// <c>c:min</c> of 5, −6 … −3 under a <c>c:max</c> of −3). A stated unit makes it one unit long, 20 … 25 over 20 by 5;
    /// towards zero half a unit more, 6 … 10 under 10 by 2, or down to zero where step 3 would take it there.
    /// </summary>
    /// <param name="range">The data.</param>
    /// <param name="statedMin">The file's <c>c:min</c>.</param>
    /// <param name="statedMax">The file's <c>c:max</c>.</param>
    /// <param name="unit">The file's <c>c:majorUnit</c>.</param>
    /// <returns>Its ends, or <see langword="null"/> for an axis with something on it or with both ends stated.</returns>
    private static ValueRange? Bare(ValueRange range, double? statedMin, double? statedMax, double? unit)
    {
        return (statedMin, statedMax) switch
        {
            ({ } low, null) when range.Max <= low => new ValueRange(low, low + Length(low)),
            (null, { } high) when range.Min >= high => new ValueRange(high - Length(high), high),
            (null, null) when range is { Min: 0.0, Max: 0.0 } => new ValueRange(ChartDefaults.EmptyAxisMin, ChartDefaults.EmptyAxisMax),
            _ => null,
        };

        double Length(double end)
        {
            double whole = end == 0.0 ? ChartDefaults.EmptyAxisMax : Math.Abs(end);
            bool towardsZero = statedMax is null ? end < 0.0 : end > 0.0;
            return unit is not { } one ? whole
                : !towardsZero ? one
                : one * ChartDefaults.ClearOfZeroFactor <= whole ? 1.5 * one : whole;
        }
    }

    /// <summary>What an axis whose ends make no scale at all is given (<c>OPEN-32</c>(q)): zeros' 0 … 1 by 0.1.</summary>
    /// <param name="maxMin"><c>c:orientation</c>, which is about the axis's direction and not its extent.</param>
    /// <returns>The scale.</returns>
    internal static ValueScale Empty(bool maxMin) => new(
        ChartDefaults.EmptyAxisMin,
        ChartDefaults.EmptyAxisMax,
        ChartDefaults.EmptyAxisUnit,
        maxMin);

    /// <summary>§5 steps 2–7: everything the plotted data decides, before step 8's overrides.</summary>
    /// <param name="range">§5's <c>dMin</c>/<c>dMax</c>, or what step 1 puts in their place.</param>
    /// <param name="scaling">Step 8's: a stated end stands in the place of the data's own from step 2 on (measured).</param>
    /// <param name="maxDivisions">§5 step 7's ceiling.</param>
    /// <param name="scatter">Whether the axis is one of a scatter's two.</param>
    /// <param name="shares">Whether the data are shares of a whole.</param>
    /// <param name="radar">Whether the axis is a radar's.</param>
    /// <param name="digits">§5 step 7's room along the plot.</param>
    /// <param name="spanNotFinite">
    /// Whether the bounds steps 2–4 arrived at name a span that is not a finite number, so that
    /// <see cref="Empty"/> was used in their place.
    /// </param>
    /// <param name="padded">
    /// The data bounds step 4 left — <c>dMin</c>/<c>dMax</c> after the include-zero and the pad — or
    /// 0 … 1 where they make no scale. Step 8 recomputes around them.
    /// </param>
    /// <returns>The computed scale.</returns>
    private static ValueScale Computed(
        ValueRange range,
        AxisScaling? scaling,
        int maxDivisions,
        bool scatter,
        bool shares,
        bool radar,
        double digits,
        out bool spanNotFinite,
        out ValueRange padded)
    {
        bool maxMin = scaling?.MaxMin ?? false;
        spanNotFinite = false;
        padded = new ValueRange(ChartDefaults.EmptyAxisMin, ChartDefaults.EmptyAxisMax);

        double min = range.Min;
        double max = range.Max;
        double? statedMin = scaling?.Min is { } low && double.IsFinite(low) && low < max ? low : null;
        min = statedMin ?? min;
        double? statedMax = scaling?.Max is { } high && double.IsFinite(high) && high > min ? high : null;
        max = statedMax ?? max;

        // Step 2. A single value, expanded TO ZERO rather than symmetrically about itself:
        // dMin = min(0, v), dMax = max(0, v). Measured on the rig — 7 gives 0 … 8 at unit 1, 1500
        // gives 0 … 1600 at 200, 42 gives 0 … 45 at 5 — and the symmetric reading this step used to
        // carry reproduces none of the three.
        if (min == max)
        {
            // Zeros leave no span for steps 4–7 to walk. Bare answers them except where the file states both
            // ends, which then stand as they are. The later IsFiniteSpan guard would not catch it
            // — zero is a perfectly finite span — and FirstUnit's own zero arm would leave step 6
            // snapping 0 to 0 for a scale with no extent at all.
            if (min == 0.0)
            {
                return Empty(maxMin);
            }

            min = statedMin ?? Math.Min(0.0, min);
            max = statedMax ?? Math.Max(0.0, max);
        }

        // Step 3. Include zero, on every family — unless the data stands so far from it that a sixth of
        // the larger end already holds the whole span. Measured over 56 ranges: 833 … 1000 is drawn from
        // zero and 834 … 1000 is not, 41 … 50 is and 42 … 50 is not, and 125 … 150, exactly a sixth, is
        // not. There the axis starts half the data's span below the lowest point — a column or a line
        // needs room to stand in — and a scatter's, on both of its axes, only step 4's pad below it.
        double far = Math.Max(Math.Abs(min), Math.Abs(max));
        bool clear = (min > 0.0 || max < 0.0) && (max - min) * ChartDefaults.ClearOfZeroFactor <= far;
        double room = clear && !scatter ? (max - min) / 2.0 : 0.0;
        bool above = min > 0.0;
        if (room > 0.0)
        {
            (min, max) = above ? (statedMin ?? (min - room), max) : (min, statedMax ?? (max + room));
        }
        else if (!clear)
        {
            min = statedMin ?? Math.Min(0.0, min);
            max = statedMax ?? Math.Max(0.0, max);
        }

        // Step 4. Pad by the span step 3 leaves — and only an end the file does not state, that is not already zero,
        // which is what keeps step 3's baseline exactly on the zero line, and that has not got its room there.
        double pad = radar ? 0.0 : ChartDefaults.PadFraction * (max - min);
        min -= statedMin is null && min != 0.0 && !(room > 0.0 && above) ? pad : 0.0;
        max += statedMax is null && max != 0.0 && !(room > 0.0 && !above) ? pad : 0.0;

        if (shares)
        {
            min = Math.Max(min, -1.0);
            max = Math.Min(max, 1.0);
        }

        // Steps 5–7 divide by the span, walk its decades and take floor(log10()) of a fifth of it;
        // §3's y(v) divides by it again. A span that is not a finite number is not a scale, and two
        // ordinary finite cached values make one — 1e308 and −1e308 are doubles a cache can state
        // and their difference is not — as can step 4's pad at the top of the range. Measured before
        // this guard: the ladder walked ~920 rungs to an infinite unit, the division count went NaN,
        // and the walk back down called FloorLog10(∞), which throws by contract and ended the
        // conversion at exit 5 with no report. FS-05 states no rule for it (OPEN-32(q)); the scale
        // of zeros is this module's own answer to "nothing this axis can be scaled to", and the
        // caller reports the fallback rather than swallowing it.
        if (!IsFiniteSpan(min, max))
        {
            spanNotFinite = true;
            return Empty(maxMin);
        }

        // Numbers so small that a tenth of their span is none — 5e-324 is one a cache can state — are as good as
        // zeros, and have a zero's axis.
        if ((max - min) / ChartDefaults.DivisionTarget >= ChartDefaults.LeastUnit)
        {
            padded = new ValueRange(min, max);
        }

        return Cut(padded, maxDivisions, digits, maxMin);
    }

    /// <summary>§5 steps 5–7: the unit for two ends, and the ends snapped to it.</summary>
    /// <remarks>
    /// The ladder is walked UP until the span is cut into no more parts than the axis has room for, and then the ends are
    /// snapped. It is the span that is counted and not what snapping makes of it: −3 … 86 is drawn from −10 to 100 in
    /// eleven divisions (measured). There is no walk down: step 5 leaves u below 2.5 × rough, so span/u &gt; 4 and hence
    /// d ≥ 5 before any snap widens it.
    /// </remarks>
    private static ValueScale Cut(ValueRange padded, int maxDivisions, double digits, bool maxMin)
    {
        double unit = Fitted(FirstUnit(padded.Max - padded.Min), padded.Min, padded.Max, maxDivisions, digits);
        (double min, double max) = Snap(padded.Min, padded.Max, unit);
        return new ValueScale(min, max, unit, maxMin);
    }

    /// <summary>§5 step 7's count: into how many parts a unit cuts a span, the last of them begun counting whole.</summary>
    private static double Parts(double low, double high, double unit) => Math.Ceiling(Round((high - low) / unit));

    /// <summary>
    /// Whether two bounds name a span the rest of §5 — and §3's <c>y(v)</c> — can divide by.
    /// </summary>
    /// <param name="min">The lower bound.</param>
    /// <param name="max">The upper bound.</param>
    /// <returns>Whether the span is a finite number.</returns>
    /// <remarks>
    /// One test rather than three: the difference of two doubles is finite only when both of them
    /// are, so this covers a non-finite bound and a finite pair whose difference overflows alike.
    /// </remarks>
    private static bool IsFiniteSpan(double min, double max) => double.IsFinite(max - min);

    /// <summary>§5 step 5, on its own: the first unit the ladder offers for a span.</summary>
    private static double FirstUnit(double span)
    {
        // Steps 2 and 4 leave a positive span for every reachable input; a caller that produced
        // none would divide by zero below and end with a NaN axis rather than an exception.
        if (!double.IsFinite(span) || span <= 0.0)
        {
            return ChartDefaults.EmptyAxisUnit;
        }

        double rough = span / ChartDefaults.DivisionTarget;
        if (rough < ChartDefaults.LeastUnit)
        {
            return ChartDefaults.EmptyAxisUnit;
        }

        int decade = ChartMath.FloorLog10(rough);
        double power = ChartMath.Pow10(decade);
        double mantissa = rough / power;

        double chosen = mantissa <= 1.0 ? 1.0
            : mantissa <= 2.0 ? 2.0
            : mantissa <= 5.0 ? 5.0
            : 10.0;

        return chosen * power;
    }

    /// <summary>§5 step 6: snap the padded bounds outward to whole units.</summary>
    private static (double Min, double Max) Snap(double min, double max, double unit) =>
        (Math.Floor(Round(min / unit)) * unit, Math.Ceiling(Round(max / unit)) * unit);

    /// <summary>
    /// The neighbouring rung of the <c>{1,2,5} × 10^k</c> sequence §5 step 7 walks.
    /// </summary>
    /// <param name="unit">The current unit.</param>
    /// <param name="up">Up the ladder (a coarser unit) or down it (a finer one).</param>
    /// <returns>The next unit.</returns>
    private static double Step(double unit, bool up)
    {
        int decade = ChartMath.FloorLog10(unit);
        double power = ChartMath.Pow10(decade);
        double mantissa = Round(unit / power);

        // Which rung the current unit sits on. A unit that is not a ladder value — which step 8's
        // explicit c:majorUnit can produce and step 5 cannot — is moved to the nearest rung in the
        // asked-for direction rather than refused, so that a ladder walk always terminates.
        int rung = 0;
        while (rung < Mantissas.Length && Mantissas[rung] < mantissa)
        {
            rung++;
        }

        if (up)
        {
            return rung + 1 < Mantissas.Length
                ? Mantissas[rung + 1] * power
                : Mantissas[0] * ChartMath.Pow10(decade + 1);
        }

        return rung - 1 >= 0
            ? Mantissas[rung - 1] * power
            : Mantissas[^1] * ChartMath.Pow10(decade - 1);
    }

    /// <summary>
    /// Steps the unit up §5's <c>{1,2,5} × 10^k</c> ladder until the axis carries no more ticks than
    /// <paramref name="maxTicks"/>.
    /// </summary>
    /// <param name="scale">The scale steps 1–8 produced.</param>
    /// <param name="maxTicks">
    /// The most ticks the caller can draw apart — for <c>ChartPlanBuilder</c>, one per point of the
    /// frame's longer side, because two ticks closer than a point are one tick.
    /// </param>
    /// <returns>
    /// The same scale when it already fits, and otherwise one whose unit is the first ladder rung
    /// above it that does. <see cref="ValueScale.Min"/> and <see cref="ValueScale.Max"/> are NOT
    /// re-snapped: §5 step 8's bounds are the file's where it stated them, and coarsening the unit
    /// is the smallest thing that can be done to a scale the frame cannot show.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="scale"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxTicks"/> is below 2.</exception>
    /// <remarks>
    /// <b>FS-05 states no bound on <c>c:majorUnit</c>, and this is <c>OPEN-32</c>(m)'s documented
    /// fallback.</b> A <c>c:majorUnit</c> of <c>1e-9</c> over a span of 100 asks for a hundred
    /// billion gridlines; a <c>c:min</c>/<c>c:max</c> pair can ask for as many with the computed
    /// unit. Neither is drawable and both are a few bytes of markup, so the renderer coarsens and
    /// reports rather than allocating. The walk terminates because each rung is at least twice the
    /// last, so the count at least halves per step.
    /// <para>
    /// <b>For a span that is finite it always fits, and that is the bound every tick loop in the
    /// plan stands on.</b> The decade jump below lands the unit within a factor of ten of
    /// <c>span/maxTicks</c>, so the walk that follows takes at most a few rungs to reach it — and
    /// <see cref="Create"/> is what guarantees the span is finite, by refusing to return a scale
    /// whose span is not. The escape below is therefore not a second bound but the end of the ladder:
    /// reaching it needs a unit near the top of the double range, and no finite span holds more than
    /// two ticks of one that large. <c>ValueScaleTests</c> pins the property over the extremes rather
    /// than leaving it to this paragraph.
    /// </para>
    /// </remarks>
    internal static ValueScale Coarsen(ValueScale scale, int maxTicks)
    {
        ArgumentNullException.ThrowIfNull(scale);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTicks, 2);

        if (scale.TickCount <= maxTicks)
        {
            return scale;
        }

        // Enter the ladder at the decade the count itself names rather than walking up to it one
        // rung at a time: a denormal c:majorUnit is nine hundred rungs below a drawable one, and
        // each rung costs a FloorLog10 of its own. The unit has to be at least span/maxTicks, so the
        // power of ten at or below that is where the walk starts and the loop then takes at most two
        // more steps. Measured: the denormal row of
        // ChartRendererTests.An_explicit_major_unit_below_what_the_frame_can_draw... went from ten
        // seconds to none.
        double unit = scale.Unit;
        double needed = (scale.Max - scale.Min) / maxTicks;
        if (double.IsFinite(needed) && needed > 0.0 && needed > unit)
        {
            unit = ChartMath.Pow10(ChartMath.FloorLog10(needed));
        }

        ValueScale coarsened = scale with { Unit = Math.Max(unit, scale.Unit) };
        while (coarsened.TickCount > maxTicks)
        {
            double next = Step(coarsened.Unit, up: true);

            // A unit that cannot grow — non-finite, or at the top of the double range — would spin
            // here. There is nothing further to coarsen to, so the caller gets the scale it has.
            // Note what this does NOT promise: a scale returned here can still name more ticks than
            // maxTicks, and TickCount's clamp bounds that count at int.MaxValue and not at anything
            // drawable. What keeps the plan's tick loops bounded is the finite span Create
            // guarantees, under which this line is the end of a ladder nothing walks to.
            if (!double.IsFinite(next) || next <= coarsened.Unit)
            {
                return coarsened;
            }

            coarsened = coarsened with { Unit = next };
        }

        return coarsened;
    }

    /// <summary>
    /// §5 step 8: <c>c:min</c>, <c>c:max</c> and <c>c:majorUnit</c> each replace their computed
    /// value, and the others are recomputed around them.
    /// </summary>
    /// <param name="scale">Steps 1–7's scale.</param>
    /// <param name="padded">The data bounds step 4 left, which steps 5–7 snapped.</param>
    /// <param name="explicitMin">The file's <c>c:min</c>.</param>
    /// <param name="explicitMax">The file's <c>c:max</c>.</param>
    /// <param name="explicitUnit">The file's <c>c:majorUnit</c>.</param>
    /// <param name="maxDivisions">§5 step 7's ceiling.</param>
    /// <param name="digits">§5 step 7's room along the plot.</param>
    /// <returns>The scale.</returns>
    /// <remarks>
    /// <para>
    /// <b>"Recomputed" is steps 5–7 run again with the stated values held.</b> §5 states no other
    /// procedure for it, and those three steps are the ones whose inputs an explicit value changes:
    /// an explicit bound replaces the padded data bound it stands for and is used as stated rather
    /// than snapped; a unit the file does not state comes out of step 5 over the span the bounds now
    /// make, with step 7's walk; and a bound the file does not state is snapped by step 6 to whichever
    /// unit that is. Steps 1–4 are the data's and do not move, so step 4's pad is the one taken over
    /// the data's own span — the reading FS-05 <c>OPEN-36</c>(a) records. Measured before this: a
    /// <c>c:max</c> of 200 over data of 20 … 80 kept the data's unit of 10 and drew twenty-one
    /// labels, and a <c>c:majorUnit</c> of 25 kept the data's 0 … 90, whose top is no tick of 25
    /// (<c>CHT/axis-explicit</c>).
    /// </para>
    /// <para>
    /// <b>When the two explicit bounds cross</b> the scale is used as stated rather than reordered:
    /// reordering would draw an axis the file did not ask for, and <see cref="ValueScale.Position"/>
    /// answers a zero-or-negative span without producing NaN coordinates.
    /// </para>
    /// </remarks>
    private static ValueScale Override(
        ValueScale scale,
        ValueRange padded,
        double? explicitMin,
        double? explicitMax,
        double? explicitUnit,
        int maxDivisions,
        double digits)
    {
        if (explicitMin is null && explicitMax is null && explicitUnit is null)
        {
            return scale;
        }

        double low = explicitMin ?? padded.Min;
        double high = explicitMax ?? padded.Max;

        // A pair whose difference is not a finite number is no span to recompute around. It is
        // returned as stated, and Create's own guard drops it whole for the empty scale
        // (OPEN-32(q)) rather than this method walking a ladder towards an infinite unit.
        if (!IsFiniteSpan(low, high))
        {
            return scale with
            {
                Min = explicitMin ?? scale.Min,
                Max = explicitMax ?? scale.Max,
                Unit = explicitUnit ?? scale.Unit,
            };
        }

        // Step 5 over the span the stated bounds make, and step 7's walk — unless the unit is stated too: that one is the
        // file's and is not stepped; what the frame can draw of it is ChartPlanBuilder's coarsening (OPEN-32(m)).
        double recomputed = explicitUnit ?? Fitted(FirstUnit(high - low), low, high, maxDivisions, digits);
        return Around(low, high, recomputed, explicitMin, explicitMax, scale);
    }

    /// <summary>
    /// §5 step 7: the first rung from <paramref name="unit"/> up that cuts the span into no more parts than there is room
    /// for — and the last that is a number: a small chart of 1.7e308 has room for fewer than the largest leaves.
    /// </summary>
    /// <remarks>
    /// Along the plot a part needs room for as many digits as the greatest value has before its point, six at least, whatever
    /// the numbers' format adds to them and however long those below zero are (measured).
    /// </remarks>
    private static double Fitted(double unit, double low, double high, int maxDivisions, double digits)
    {
        int each = Math.Max(ChartDefaults.LeastDigitsAPart, ChartMath.DigitsBeforePoint(high));
        int most = (int)Math.Clamp(Math.Floor(digits / each), 1.0, maxDivisions);
        while (Parts(low, high, unit) > most && Step(unit, up: true) is var next && double.IsFinite(next))
        {
            unit = next;
        }

        return unit;
    }

    /// <summary>
    /// Step 6 for step 8: snap each bound the file did not state to <paramref name="unit"/>, and keep
    /// each one it did. One stated end is where the units are counted from, so the other is a whole number of
    /// them away (measured: 20 … 60 on an axis to 70 by 20 is drawn from −10, and one from 5 by 10 ends at 65).
    /// </summary>
    /// <remarks>
    /// A unit small enough that a bound divided by it is not a finite number — a denormal
    /// <c>c:majorUnit</c> — cannot be snapped to, so that bound keeps steps 1–7's value and the
    /// coarsening that follows is what draws it.
    /// </remarks>
    private static ValueScale Around(
        double low,
        double high,
        double unit,
        double? explicitMin,
        double? explicitMax,
        ValueScale scale)
    {
        double min = explicitMin ?? Snapped(Math.Floor, low, explicitMax ?? 0.0, scale.Min);
        double max = explicitMax ?? Snapped(Math.Ceiling, high, explicitMin ?? 0.0, scale.Max);
        return scale with { Min = min, Max = max, Unit = unit };

        double Snapped(Func<double, double> round, double bound, double from, double fallback)
        {
            // 1.2 less six times 0.2 is not nothing in this arithmetic, and the page would say so.
            double snapped = from + (round(Round((bound - from) / unit)) * unit);
            return !double.IsFinite(snapped) ? fallback : Math.Abs(snapped) < unit * ChartDefaults.ZeroTickTolerance ? 0.0 : snapped;
        }
    }

    /// <summary>
    /// The one rounding this file applies, and only to a quotient that a snap or a rung test is
    /// about to floor.
    /// </summary>
    /// <remarks>
    /// <c>0.3 / 0.1</c> is 2.9999999999999996 in IEEE double, and <c>floor</c> of that is 2 where
    /// the axis wants 3 — a gridline missing from the top of the plot. Twelve significant places is
    /// far below anything §5's arithmetic can carry as signal and far above anything a double's
    /// last-place error reaches. <see cref="Math.Round(double, int, MidpointRounding)"/> is exact
    /// selection, not a transcendental, so it is deterministic across platforms.
    /// </remarks>
    private static double Round(double value) =>
        double.IsFinite(value) ? Math.Round(value, 12, MidpointRounding.ToEven) : value;
}

/// <summary>The closed interval one axis's plotted data spans — §5's <c>dMin</c>, <c>dMax</c>.</summary>
/// <param name="Min">The least plotted value.</param>
/// <param name="Max">The greatest.</param>
internal readonly record struct ValueRange(double Min, double Max)
{
    /// <summary>The range over <paramref name="values"/>, or <see langword="null"/> when there are none.</summary>
    /// <param name="values">The plotted numeric values, blanks already removed (§6).</param>
    /// <returns>The range, or <see langword="null"/>.</returns>
    internal static ValueRange? Of(IEnumerable<double> values)
    {
        double min = double.PositiveInfinity;
        double max = double.NegativeInfinity;
        bool any = false;

        foreach (double value in values)
        {
            // A non-finite cached value is not a number the axis can be scaled to. §6's last
            // sentence makes an error cached value a blank point, and an infinity is the same
            // shape of input: it says nothing about where the axis should end.
            if (!double.IsFinite(value))
            {
                continue;
            }

            any = true;
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }

        return any ? new ValueRange(min, max) : null;
    }
}
