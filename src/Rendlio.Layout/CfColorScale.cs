using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.8's colour ramp for one <c>colorScale</c> rule: the thresholds its <c>cfvo</c>s resolve
/// to, clamped monotone, and the colour any numeric cell of the rule's range takes from them.
/// </summary>
/// <remarks>
/// <para><b>Built per rule, read per cell.</b> The thresholds are a function of the rule's
/// <c>cfvo</c>s and its §4 statistics and of nothing about the cell, so they are resolved once —
/// <see cref="CfCompiledRule.Scale"/> is the slot, beside §5.4's key index and §7's lazy statistics
/// — and every cell of the rule's range reads the same array. A ramp built per cell would resolve a
/// <c>percentile</c> against the same sorted buffer once for every cell of a domain §8 admits four
/// million of.</para>
/// <para><b>Only numeric cells reach it.</b> §5.8: "Only numeric cells receive a fill" — the
/// predicate <see cref="CfMatcher.MatchesVisual"/> has already applied, so <see cref="ColorFor"/>
/// takes a <see langword="double"/> and states no case for a value that is not one.</para>
/// <para><b>No theme, no tint, no colour space.</b> §1 resolves every <c>colorScale</c>
/// <c>&lt;color&gt;</c> to opaque sRGB before this module runs, and §5.8 interpolates "per channel
/// in 8-bit sRGB space" — so the endpoints are FS-01 §6.7's resolved colours unchanged and the
/// interpolation converts nothing.</para>
/// </remarks>
internal sealed class CfColorScaleRamp
{
    /// <summary>FS-09 §3 detail for a <c>colorScale</c> §5.8 has no <c>m</c> for (FS-04 OPEN-30).</summary>
    internal const string ArityDetail =
        "a colorScale states a cfvo/colour count outside FS-04 §1's 2-3, or counts that differ from "
        + "each other, and FS-04 §5.8 defines its thresholds only for m = 2 or 3 (OPEN-30); the "
        + "rule is not applied";

    private readonly double[] _thresholds;
    private readonly IReadOnlyList<Rgba> _colors;

    private CfColorScaleRamp(double[] thresholds, IReadOnlyList<Rgba> colors)
    {
        _thresholds = thresholds;
        _colors = colors;
    }

    /// <summary>
    /// §5.8's <c>t0..t(m−1)</c> — resolved through §4 and clamped monotone, in the order the rule's
    /// <c>cfvo</c>s state them.
    /// </summary>
    internal IReadOnlyList<double> Thresholds => _thresholds;

    /// <summary>
    /// Whether §5.8 can build a ramp from the rule's <c>colorScale</c> at all: it states 2 or 3
    /// value objects and one colour for each.
    /// </summary>
    /// <param name="scale">The rule's <c>colorScale</c> child, or <see langword="null"/> when it
    /// states none.</param>
    /// <returns>Whether §5.8's <c>m</c> is defined for it.</returns>
    /// <remarks>
    /// <para><b>Why this is §5.8's decision and not the parse's.</b> FS-01's reader deliberately
    /// keeps a <c>colorScale</c> whose counts are outside §1's "2–3 <c>cfvo</c> + equal count
    /// <c>color</c>": <see cref="ColorScaleSpec"/> holds lists, so the markup round-trips and — in
    /// that reader's own words — "§5.8, which reads <c>m</c> off the count, keeps the decision".
    /// This is that decision.</para>
    /// <para><b>Refused rather than guessed — FS-04 OPEN-30.</b> §5.8 states <c>m = 2 or 3</c> and
    /// the cfvo-to-colour pairing that goes with each, and says nothing whatever about a fourth
    /// stop, a lone one, or three <c>cfvo</c>s against two colours. Every way of proceeding is an
    /// invention: dropping the surplus picks an end to drop, and pairing what there is of each
    /// paints a scale the file does not state. The documented fallback is the row's — the rule is
    /// not applied, counted <c>unsupported</c> against <c>F-CF-color-scale</c> with
    /// <see cref="ArityDetail"/> when the sheet's rules are collected. No warning code: FS-04's
    /// table has none for this shape and inventing a <c>W25xx</c> is banned, which is the same
    /// disposition, for the same reason, that Open 16 has on §5.1's arity
    /// (<see cref="CfCellIs.IsApplicable"/>).</para>
    /// </remarks>
    internal static bool IsApplicable(ColorScaleSpec? scale) =>
        scale is not null
        && scale.Cfvos.Count is 2 or 3
        && scale.Colors.Count == scale.Cfvos.Count;

    /// <summary>
    /// §5.8's first sentence: resolve the rule's <c>cfvo</c>s through §4, then clamp them monotone.
    /// </summary>
    /// <param name="scale">The rule's <c>colorScale</c> child.</param>
    /// <param name="statistics">The rule's §4 statistics, over its own range union.</param>
    /// <returns>
    /// The ramp, or <see langword="null"/> when §5.8 states no ramp for the element —
    /// <see cref="IsApplicable"/> is false, or a threshold has no §4 value.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// <para><b>The second null is a rule that fills no cell.</b> §4's resolution has no value when
    /// the domain holds no number, and <see cref="CfCfvo.Resolve"/> says why that cannot become a
    /// silent wrong colour: a colour scale fills numeric cells only, and a numeric cell the rule
    /// covers is inside the rule's own domain by construction. So a ramp that will not build is one
    /// no cell was going to read.</para>
    /// <para><b>The clamp is written as §5.8 writes it</b> — <c>t_i = clamp(t_i, t_{i−1},
    /// t_{m−1})</c>, in ascending <c>i</c>, over the whole range the formula is stated for. Its last
    /// iteration is an identity (<c>min(max(t, prev), t)</c> is <c>t</c>), and stopping the loop one
    /// short to skip it would be this file's arithmetic standing in for the section's. What the
    /// clamp actually moves is the 3-colour mid: a 2-colour scale has no <c>i</c> between 1 and
    /// <c>m−1</c> that is not <c>m−1</c>, so the clamp cannot change it.</para>
    /// <para><b><see cref="Math.Clamp(double, double, double)"/> is not used</b>, and not as a
    /// stylistic choice: it throws when its low bound exceeds its high one, which is exactly the
    /// reversed-scale case this expression has to survive — a file may state <c>t0</c> above
    /// <c>t(m−1)</c>, and <c>min(max(…))</c> is the total reading of "clamp" that leaves the mid on
    /// the last threshold there.</para>
    /// </remarks>
    /// <param name="prepared">
    /// The rule's §4 <c>formula</c> thresholds, resolved once through the external engine and
    /// positional against <paramref name="scale"/>'s cfvos. <see langword="null"/> for a caller
    /// holding no compiled rule; a scale stating no <c>formula</c> cfvo never reads it.
    /// </param>
    internal static CfColorScaleRamp? Build(
        ColorScaleSpec scale,
        CfRangeStatistics statistics,
        CfPreparedRule? prepared = null)
    {
        ArgumentNullException.ThrowIfNull(scale);
        ArgumentNullException.ThrowIfNull(statistics);

        if (!IsApplicable(scale))
        {
            return null;
        }

        double[] thresholds = new double[scale.Cfvos.Count];
        for (int at = 0; at < thresholds.Length; at++)
        {
            if (CfCfvo.Resolve(scale.Cfvos[at], statistics, prepared?.ThresholdAt(at)) is not double threshold)
            {
                return null;
            }

            thresholds[at] = threshold;
        }

        int last = thresholds.Length - 1;
        for (int at = 1; at <= last; at++)
        {
            thresholds[at] = Math.Min(Math.Max(thresholds[at], thresholds[at - 1]), thresholds[last]);
        }

        return new CfColorScaleRamp(thresholds, scale.Colors);
    }

    /// <summary>§5.8's value → colour: the fill one numeric cell of the rule's range takes.</summary>
    /// <param name="value">The cell's cached numeric value — §5.8's <c>v</c>.</param>
    /// <returns>The colour, alpha 255.</returns>
    /// <remarks>
    /// <para><b>Step 1's two tests are in the order §5.8 states, and that order is normative.</b>
    /// "<c>v ≥ t(m−1)</c> → colour <c>c(m−1)</c>; else <c>v ≤ t0</c> → colour <c>c0</c>" — when
    /// every value in scope is equal the clamp collapses every threshold onto one and both tests
    /// hold, and the measured answer is the <em>maximum</em> colour (FS-04 Open 8, resolved;
    /// evidence <c>docs/internal/oracle-probes/FS-04-open-1-8.md</c> §9). Swapping the two lines
    /// below is not a refactor: it is the reading the probe falsified, for 2- and 3-colour scales
    /// alike.</para>
    /// <para><b>Step 2's equal-threshold guard is stated and is unreachable from here</b>, which is
    /// a property of step 1 rather than of the file. Past step 1, <c>t0 &lt; v &lt; t(m−1)</c>; the
    /// interval this walk selects is <c>[t_i, t_{i+1}]</c> with <c>t_i &lt; v ≤ t_{i+1}</c>, so its
    /// two ends differ whatever the rule stated. It is written out anyway because §5.8 writes it,
    /// and because a section that changed step 1's order — the exact thing Open 8 changed once
    /// already — would need it. <see cref="Between"/> is the seam that lets it be exercised rather
    /// than argued about.</para>
    /// <para><b>The endpoint colours are returned as the file resolved them.</b> §5.8 attaches its
    /// "alpha 255" to the interpolation, and steps 1 and 2 say "use <c>c_i</c>"; FS-01 §6.7 has
    /// already made every one of them opaque, so the two readings cannot differ and forcing the
    /// channel here would only hide it if they ever did.</para>
    /// </remarks>
    internal Rgba ColorFor(double value)
    {
        int last = _thresholds.Length - 1;

        // §5.8 step 1, in the order the section calls normative. The maximum test FIRST.
        if (value >= _thresholds[last])
        {
            return _colors[last];
        }

        if (value <= _thresholds[0])
        {
            return _colors[0];
        }

        // §5.8 step 2: "find i with t_i ≤ v ≤ t_{i+1}". The walk stops one short of the last
        // threshold, which step 1 has already answered for, so `i + 1` is always an index.
        int lower = 0;
        while (lower + 1 < last && value > _thresholds[lower + 1])
        {
            lower++;
        }

        return Between(lower, value);
    }

    /// <summary>
    /// §5.8 steps 2 and 3 over one interval: the equal-threshold answer, or the per-channel
    /// interpolation between the interval's two colours.
    /// </summary>
    /// <param name="lower">The interval's lower index <c>i</c>.</param>
    /// <param name="value">§5.8's <c>v</c>, inside <c>[t_i, t_{i+1}]</c>.</param>
    /// <returns>The colour, alpha 255.</returns>
    /// <remarks>
    /// Split out of <see cref="ColorFor"/> so §5.8's <c>t_{i+1} == t_i</c> guard can be exercised
    /// directly: step 1 answers every value that would otherwise reach it, so a test driving the
    /// public path alone could only argue that the guard is right and never show it.
    /// </remarks>
    internal Rgba Between(int lower, double value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lower);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lower, _thresholds.Length - 2);

        double from = _thresholds[lower];
        double to = _thresholds[lower + 1];

        // §5.8 step 2: "If t_{i+1} == t_i → use c_{i+1}". Also what keeps step 3's f finite.
        if (to == from)
        {
            return _colors[lower + 1];
        }

        // §5.8 step 3: f = (v − t_i)/(t_{i+1} − t_i), then one lerp per channel in 8-bit sRGB.
        double fraction = (value - from) / (to - from);
        Rgba low = _colors[lower];
        Rgba high = _colors[lower + 1];

        // FromRgb sets alpha 0xFF, which is §5.8's "alpha 255" — stated by the section for this
        // branch and not left to the endpoints' own channel.
        return Rgba.FromRgb(
            Channel(low.R, high.R, fraction),
            Channel(low.G, high.G, fraction),
            Channel(low.B, high.B, fraction));
    }

    /// <summary>
    /// §5.8's <c>out.ch = round(c_i.ch + f × (c_{i+1}.ch − c_i.ch))</c> for one channel.
    /// </summary>
    /// <param name="from">The interval's low colour's channel.</param>
    /// <param name="to">The interval's high colour's channel.</param>
    /// <param name="fraction">§5.8's <c>f</c>, in 0–1.</param>
    /// <returns>The interpolated channel.</returns>
    /// <remarks>
    /// <para><b>The midpoint mode is stated by §5.8 as this module implements it.</b> The section
    /// says "round" and, until the clarification this child landed, said nothing about a value
    /// landing exactly on a half. The two candidates differ by one 8-bit step on such a value and
    /// on nothing else, which is inside FS-13's colour tolerance by two orders of magnitude — so it
    /// is a precision of the FS's own formula and not a reading of Excel. The measurement that
    /// confirmed §5.8's arithmetic to the channel does not separate them either: probe §9.2's one
    /// half-value, 127.5, rounds to 128 under both. <see cref="MidpointRounding.AwayFromZero"/> is
    /// the mode; .NET's default is <see cref="MidpointRounding.ToEven"/>, so the argument is
    /// written out rather than left off.</para>
    /// <para><b>No clamp back into 0–255, because the arithmetic cannot leave it.</b> <c>f</c> is
    /// in 0–1 — <see cref="ColorFor"/> reaches this only for <c>t_i &lt; v ≤ t_{i+1}</c> — and IEEE
    /// subtraction is monotonic, so <c>from + f × (to − from)</c> lies between the two channels
    /// inclusive and rounds inside them. A clamp here would be dead code that quietly licensed a
    /// caller to pass an <c>f</c> the section does not produce.</para>
    /// </remarks>
    private static byte Channel(byte from, byte to, double fraction) =>
        (byte)Math.Round(from + (fraction * (to - from)), MidpointRounding.AwayFromZero);
}
