using System.Numerics;

namespace Rendlio.Model;

/// <summary>
/// The nineteen <c>ST_PatternType</c> values a <c>patternFill/@patternType</c> can carry — eighteen
/// patterns and <see cref="None"/> (FS-01 §6.5).
/// </summary>
/// <remarks>
/// Declared in §6.5's own table order so the enum and the section read side by side.
/// <see cref="None"/> is first, and therefore the enum's default, because §6.5 makes it the value
/// of an <em>absent</em> <c>@patternType</c>.
/// </remarks>
public enum PatternType
{
    /// <summary>No fill at all — gridlines show through, and both colours are ignored.</summary>
    None,

    /// <summary>The <c>fgColor</c> alone; <c>bgColor</c> is ignored (§6.5's <c>solid</c> rule).</summary>
    Solid,

    /// <summary><c>gray0625</c> — the foreground covers 3.125 %, half of what the name says.</summary>
    Gray0625,

    /// <summary><c>gray125</c> — the foreground covers 6.25 %, half of what the name says.</summary>
    Gray125,

    /// <summary><c>lightGray</c>.</summary>
    LightGray,

    /// <summary><c>mediumGray</c>.</summary>
    MediumGray,

    /// <summary><c>darkGray</c>.</summary>
    DarkGray,

    /// <summary><c>lightHorizontal</c>.</summary>
    LightHorizontal,

    /// <summary><c>lightVertical</c>.</summary>
    LightVertical,

    /// <summary><c>lightDown</c>.</summary>
    LightDown,

    /// <summary><c>lightUp</c>.</summary>
    LightUp,

    /// <summary><c>lightGrid</c>.</summary>
    LightGrid,

    /// <summary><c>lightTrellis</c>.</summary>
    LightTrellis,

    /// <summary><c>darkHorizontal</c>.</summary>
    DarkHorizontal,

    /// <summary><c>darkVertical</c>.</summary>
    DarkVertical,

    /// <summary><c>darkDown</c>.</summary>
    DarkDown,

    /// <summary><c>darkUp</c>.</summary>
    DarkUp,

    /// <summary><c>darkGrid</c>.</summary>
    DarkGrid,

    /// <summary><c>darkTrellis</c>.</summary>
    DarkTrellis,
}

/// <summary>The two <c>ST_GradientType</c> values a <c>gradientFill/@type</c> can carry (FS-01 §6.5).</summary>
/// <remarks><see cref="Linear"/> is first because §6.5 makes it the default when the attribute is absent.</remarks>
public enum GradientType
{
    /// <summary><c>linear</c> — a gradient along an axis at <c>@degree</c> to the horizontal.</summary>
    Linear,

    /// <summary><c>path</c> — a gradient outward from the rectangle <c>@left/@right/@top/@bottom</c> inset.</summary>
    Path,
}

/// <summary>One <c>gradientFill/stop</c> (FS-01 §6.5).</summary>
/// <param name="Position">
/// <c>@position</c>, inside §6.5's declared <c>0..1</c>. A stop whose position is absent,
/// unreadable or outside that range never reaches the model — it names no point on the axis, so the
/// reader drops it and reports (FS-01 <b>OPEN-29</b>).
/// </param>
/// <param name="Color">
/// The stop's colour, already resolved to opaque sRGB through §6.7's ladder — the model never holds
/// an unresolved colour reference.
/// </param>
public sealed record GradientStop(double Position, Rgba Color);

/// <summary>
/// One <c>fills/fill</c> record (FS-01 §6.5), as one of the two kinds <c>CT_Fill</c>'s choice
/// admits.
/// </summary>
/// <remarks>
/// <para>The hierarchy is closed — the constructor is inaccessible outside this type — the same
/// shape <see cref="CellValue"/> takes and for the same reason: §6.5's vocabulary is two elements,
/// and no later module can widen it without editing the section first.</para>
/// <para><see cref="M1Solid"/> is the whole of what this milestone paints. A pattern's exact 8 × 8
/// tiling (<c>F-STY-fills-pattern-exact</c>) and a gradient's 32 bands
/// (<c>F-STY-fills-gradient</c>) are M4, and both read the members below rather than re-parsing —
/// which is why <see cref="Gradient"/> carries the gradient geometry it cannot yet use.</para>
/// </remarks>
public abstract record Fill
{
    private protected Fill()
    {
    }

    /// <summary>
    /// The fill that <c>fillId</c> 0 is in a workbook declaring no <c>fills</c> table, and the one a
    /// <c>fill</c> element with no child states: <c>patternType="none"</c> over §6.5's two colour
    /// defaults.
    /// </summary>
    public static Pattern None { get; } = new(PatternType.None, Rgba.Black, Rgba.White);

    /// <summary>
    /// The single opaque sRGB colour this fill paints at M1, or <see langword="null"/> when it
    /// paints nothing (FS-01 §6.5).
    /// </summary>
    /// <remarks>
    /// Milestone-named deliberately: for <see cref="PatternType.None"/> and
    /// <see cref="PatternType.Solid"/> it is what Rendlio paints at every milestone, but for the
    /// other seventeen patterns and for every gradient it is the <em>M1 approximation</em> that
    /// W2003/W2004 report — so a consumer reading it after M4 lands would be reading the wrong
    /// thing, and the name says so.
    /// </remarks>
    public abstract Rgba? M1Solid { get; }

    /// <summary>A <c>patternFill</c> (FS-01 §6.5).</summary>
    /// <param name="Type"><c>@patternType</c>; <see cref="PatternType.None"/> when the attribute is absent.</param>
    /// <param name="Foreground">
    /// <c>fgColor</c> resolved through §6.7, or §6.7 rule 1's text default <c>FF000000</c> when the
    /// element is omitted (§6.5, <b>OPEN-7</b> resolved).
    /// </param>
    /// <param name="Background">
    /// <c>bgColor</c> resolved through §6.7, or §6.7 rule 1's fill-background default
    /// <c>FFFFFFFF</c> when the element is omitted (§6.5, <b>OPEN-7</b> resolved). Kept even for
    /// <see cref="PatternType.Solid"/>, where §6.5 ignores it: the model records what the file said
    /// and <see cref="M1Solid"/> applies the rule.
    /// </param>
    /// <remarks>
    /// §6.5's trap is worth restating here: a <c>solid</c> fill carrying <b>only</b> a
    /// <c>bgColor</c> paints <b>opaque black</b>. <paramref name="Foreground"/> takes its omitted
    /// default and <paramref name="Background"/> is never substituted for it — measured out of the
    /// oracle's PDF, where Excel's print paints black while its object model reports white.
    /// </remarks>
    public sealed record Pattern(PatternType Type, Rgba Foreground, Rgba Background) : Fill
    {
        /// <summary>
        /// §6.5's M1 treatment: nothing for <see cref="PatternType.None"/>, the foreground for
        /// <see cref="PatternType.Solid"/>, and <see cref="PatternFills.Blend"/>'s coverage blend
        /// for the other seventeen.
        /// </summary>
        public override Rgba? M1Solid { get; } = PatternFills.Blend(Type, Foreground, Background);
    }

    /// <summary>A <c>gradientFill</c> (FS-01 §6.5). Banded rendering is M4; M1 paints the midpoint.</summary>
    /// <param name="Type"><c>@type</c>; <see cref="GradientType.Linear"/> when the attribute is absent.</param>
    /// <param name="Degree"><c>@degree</c> — the linear axis angle; <c>0</c> when absent.</param>
    /// <param name="Left"><c>@left</c> — the path gradient's inset rectangle; <c>0</c> when absent.</param>
    /// <param name="Right"><c>@right</c>; <c>0</c> when absent.</param>
    /// <param name="Top"><c>@top</c>; <c>0</c> when absent.</param>
    /// <param name="Bottom"><c>@bottom</c>; <c>0</c> when absent.</param>
    /// <param name="Stops">
    /// The <c>stop</c> children, in document order, each colour already resolved through §6.7.
    /// </param>
    /// <remarks>
    /// <para>Every member except <paramref name="Stops"/> is dead at M1 and parsed anyway, because
    /// §6.5's M4 rule needs all of it and the front that lands the bands must not have to re-read
    /// <c>styles.xml</c> to get it.</para>
    /// <para>§6.5 states no default for the five numeric attributes, so the <c>0</c> the reader
    /// substitutes for an absent or unreadable one is a documented reading rather than a quotation
    /// (FS-01 <b>OPEN-29</b>): an absent inset is no inset, and an absent <c>@degree</c> leaves the
    /// axis horizontal. Nothing renders differently at M1 either way.</para>
    /// </remarks>
    public sealed record Gradient(
        GradientType Type,
        double Degree,
        double Left,
        double Right,
        double Top,
        double Bottom,
        IReadOnlyList<GradientStop> Stops) : Fill
    {
        /// <summary>
        /// §6.5's M1 treatment: <see cref="GradientFills.MidpointSolid"/> — the sRGB interpolation
        /// of the two stops surrounding position 0.5, or <see langword="null"/> when the element
        /// declares no usable stop and therefore names no colour.
        /// </summary>
        /// <remarks>
        /// Computed once, in the constructor, rather than on each read: it makes the argument check
        /// on the stop list happen where the list was supplied instead of surfacing as a null
        /// dereference inside a property getter three stages downstream.
        /// </remarks>
        public override Rgba? M1Solid { get; } = GradientFills.MidpointSolid(Stops);
    }
}

/// <summary>
/// FS-01 §6.5's pattern-fill arithmetic: the 8 × 8 picture Excel repeats for each of the nineteen
/// <see cref="PatternType"/> values, the share of it the foreground covers, and the M1 coverage blend.
/// </summary>
/// <remarks>
/// <para><b>Counted, not derived.</b> The pictures are the ones Excel 16.0.20625 writes into its own PDF
/// (<c>tools/oracle-probe/fs01-pattern-fills.py</c>, 2026-12-29). They are the same at every page scale and
/// for a fill that conditional formatting gives. The names do not say the share: <c>gray125</c> covers
/// 6.25 % and <c>darkGray</c> no more than <c>darkGrid</c>.</para>
/// <para>The share is counted from the picture, so the two cannot disagree. The hatches of shapes are
/// other pictures with other shares and have a table of their own (FS-19 §4.1).</para>
/// <para>Pure, deterministic and culture-free — no clock, no environment, no
/// <see cref="System.Globalization.CultureInfo.CurrentCulture"/>. Reporting the approximation is
/// the reader's job (<c>Rendlio.Ooxml.FillReader</c>, W2003), because <c>Rendlio.Report</c> is
/// above this assembly.</para>
/// </remarks>
public static class PatternFills
{
    private const int TileDots = 64;

    /// <summary>
    /// The 8 × 8 picture Excel repeats for a pattern: one bit per dot, set where the <c>fgColor</c> is
    /// and clear where the <c>bgColor</c> is.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns>
    /// The dots, eight to a byte: the highest byte is the top row, and the highest bit of a byte is its
    /// leftmost dot. No dot is set for <see cref="PatternType.None"/>, every dot for
    /// <see cref="PatternType.Solid"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="pattern"/> is not one of §6.5's nineteen values. Not reachable from a parse
    /// — the reader maps only the nineteen spellings — so this is the guard that keeps the table
    /// total rather than a case a workbook can trigger.
    /// </exception>
    /// <remarks>§6.5 says how large the dots are on paper and where the first picture begins.</remarks>
    public static ulong Tile(PatternType pattern) => pattern switch
    {
        PatternType.None => 0,
        PatternType.Solid => ulong.MaxValue,
        PatternType.Gray0625 => 0x80_00_00_00_08_00_00_00,
        PatternType.Gray125 => 0x80_00_08_00_80_00_08_00,
        PatternType.LightGray => 0x88_00_22_00_88_00_22_00,
        PatternType.MediumGray => 0x88_22_88_22_88_22_88_22,
        PatternType.DarkGray => 0xAA_55_AA_55_AA_55_AA_55,
        PatternType.LightHorizontal => 0xFF_FF_00_00_00_00_00_00,
        PatternType.LightVertical => 0xC0_C0_C0_C0_C0_C0_C0_C0,
        PatternType.LightDown => 0xC0_60_30_18_0C_06_03_81,
        PatternType.LightUp => 0x18_30_60_C0_81_03_06_0C,
        PatternType.LightGrid => 0xFF_FF_C0_C0_C0_C0_C0_C0,
        PatternType.LightTrellis => 0xD8_70_70_D8_8D_07_07_8D,
        PatternType.DarkHorizontal => 0xFF_FF_FF_FF_00_00_00_00,
        PatternType.DarkVertical => 0xF0_F0_F0_F0_F0_F0_F0_F0,
        PatternType.DarkDown => 0xF0_78_3C_1E_0F_87_C3_E1,
        PatternType.DarkUp => 0x3C_78_F0_E1_C3_87_0F_1E,
        PatternType.DarkGrid => 0xF0_F0_F0_F0_0F_0F_0F_0F,
        PatternType.DarkTrellis => 0xFF_7E_3C_7E_FF_E7_C3_E7,
        _ => throw new ArgumentOutOfRangeException(
            nameof(pattern),
            pattern,
            "Not one of FS-01 §6.5's nineteen ST_PatternType values."),
    };

    /// <summary>
    /// §6.5's foreground coverage <c>c</c> for a pattern: the share of its <see cref="Tile"/> the
    /// <c>fgColor</c> covers, 0 for <see cref="PatternType.None"/> and 1 for
    /// <see cref="PatternType.Solid"/>.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns>The coverage, in <c>[0, 1]</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="pattern"/> is not one of §6.5's nineteen values.
    /// </exception>
    /// <remarks>
    /// Every value is a multiple of <c>1/64</c>, which is what makes <see cref="Blend"/> exact; see
    /// its remarks.
    /// </remarks>
    public static double Coverage(PatternType pattern) =>
        BitOperations.PopCount(Tile(pattern)) / (double)TileDots;

    /// <summary>
    /// Whether §6.5 renders a pattern faithfully at M1 — <see cref="PatternType.None"/> and
    /// <see cref="PatternType.Solid"/> — or as the coverage blend the other seventeen report with
    /// <b>W2003</b>.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns>
    /// <see langword="true"/> when the pattern is one of the seventeen §6.5 approximates. The
    /// question is asked here rather than spelled as a comparison at the call site so the reader's
    /// warning and the report status cannot disagree about which patterns those are.
    /// </returns>
    public static bool IsApproximated(PatternType pattern) =>
        pattern is not (PatternType.None or PatternType.Solid);

    /// <summary>
    /// §6.5's M1 blend: <c>out = fg×c + bg×(1−c)</c> per sRGB channel, rounded half away from zero,
    /// alpha forced <c>FF</c>.
    /// </summary>
    /// <param name="pattern">The pattern, whose <see cref="Coverage"/> is <c>c</c>.</param>
    /// <param name="foreground">The resolved <c>fgColor</c>.</param>
    /// <param name="background">The resolved <c>bgColor</c>.</param>
    /// <returns>
    /// The colour to paint: <see langword="null"/> for <see cref="PatternType.None"/> (§6.5 paints
    /// nothing and ignores both colours), <paramref name="foreground"/> for
    /// <see cref="PatternType.Solid"/> (<paramref name="background"/> ignored), else the blend.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pattern"/> is not one of the nineteen.</exception>
    /// <remarks>
    /// <b>The arithmetic is exact, not merely close.</b> Every <c>c</c> is a count of dots over 64,
    /// so <c>c</c> and <c>1−c</c> are both exact binary fractions; a channel is at most 255, so each
    /// product has denominator 64 and magnitude below 256 and is exactly representable in a
    /// <see cref="double"/>, as is their sum. The rounding is therefore applied to the true value
    /// rather than to a drifted one, and <see cref="MidpointRounding.AwayFromZero"/> is §6.5's
    /// "rounded half away from zero" verbatim.
    /// </remarks>
    public static Rgba? Blend(PatternType pattern, Rgba foreground, Rgba background)
    {
        double coverage = Coverage(pattern);
        return pattern switch
        {
            // §6.5: "none | 0 | no fill (gridlines show through)". Both colours are ignored — which
            // is why this arm is null rather than the blend the coverage 0 would produce, since
            // that would be an opaque bgColor painted over the gridlines.
            PatternType.None => null,

            // §6.5's solid rule, stated separately from the blend because bgColor is ignored rather
            // than weighted: coverage 1 would give the same bytes, but only while the omitted-bg
            // default is opaque, and the section states the rule rather than the arithmetic.
            PatternType.Solid => foreground.ToOpaque(),

            _ => Rgba.FromRgb(
                Channel(foreground.R, background.R, coverage),
                Channel(foreground.G, background.G, coverage),
                Channel(foreground.B, background.B, coverage)),
        };
    }

    private static byte Channel(byte foreground, byte background, double coverage) =>
        (byte)Math.Round(
            (foreground * coverage) + (background * (1.0 - coverage)),
            MidpointRounding.AwayFromZero);
}

/// <summary>
/// FS-01 §6.5's gradient-fill arithmetic: the M1 midpoint solid, and the per-channel sRGB
/// interpolation both it and the M4 bands are built on.
/// </summary>
/// <remarks>
/// Pure, deterministic and culture-free. Reporting the approximation is the reader's job
/// (<c>Rendlio.Ooxml.FillReader</c>, W2004).
/// </remarks>
public static class GradientFills
{
    /// <summary>The position §6.5's M1 rule interpolates at.</summary>
    public const double Midpoint = 0.5;

    /// <summary>
    /// §6.5's M1 treatment: "the sRGB linear interpolation of the two stops surrounding position
    /// 0.5".
    /// </summary>
    /// <param name="stops">The <c>stop</c> children, in document order.</param>
    /// <returns>
    /// The colour, or <see langword="null"/> when <paramref name="stops"/> is empty — a
    /// <c>gradientFill</c> with no usable stop names no colour, so there is nothing to paint
    /// (FS-01 <b>OPEN-29</b>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is null.</exception>
    /// <remarks>
    /// <para>§6.5 says "the two stops surrounding position 0.5" and leaves three shapes without a
    /// rule, all recorded as FS-01 <b>OPEN-29</b> and each settled so that the answer is
    /// independent of how a producer ordered its markup:</para>
    /// <list type="bullet">
    /// <item><description>Stops are taken in ascending <see cref="GradientStop.Position"/> order,
    /// ties in document order (a stable sort), because §6.5 declares no ordering for the
    /// <c>stop</c> children and reading them positionally would make the midpoint depend on the
    /// order rather than on the positions.</description></item>
    /// <item><description>The upper stop is the <em>first</em> at or above 0.5 and the lower is the
    /// <em>last strictly below</em> it. So a stop sitting exactly on 0.5 is the answer outright,
    /// duplicate positions cannot produce a zero denominator, and the interpolation only ever runs
    /// with <c>upper.Position &gt; lower.Position</c>.</description></item>
    /// <item><description>When every stop is on one side of 0.5 the nearest end stop is the whole
    /// colour — the standard reading of a gradient outside its own stop range, and the degenerate
    /// case of "the two stops surrounding 0.5" when only one of the two
    /// exists.</description></item>
    /// </list>
    /// </remarks>
    public static Rgba? MidpointSolid(IReadOnlyList<GradientStop> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);

        if (stops.Count == 0)
        {
            return null;
        }

        // OrderBy is a stable sort, so equal positions keep document order — which is what makes
        // the index arithmetic below deterministic for a producer that wrote two stops at one
        // position.
        List<GradientStop> ordered = [.. stops.OrderBy(static stop => stop.Position)];

        int upper = -1;
        for (int index = 0; index < ordered.Count; index++)
        {
            if (ordered[index].Position >= Midpoint)
            {
                upper = index;
                break;
            }
        }

        if (upper < 0)
        {
            // Every stop is strictly below 0.5; the last of them is the nearest.
            return ordered[^1].Color;
        }

        if (upper == 0)
        {
            // No stop is below 0.5, so the first is the nearest. A stop written exactly on 0.5
            // reaches this arm only when nothing sits below it; with a lower stop present it takes
            // the interpolation below instead, where `fraction` comes out exactly 1.0 and yields the
            // same colour. Either way the stop on 0.5 wins outright.
            return ordered[0].Color;
        }

        // `upper` is the FIRST index at or above 0.5, so its predecessor is strictly below it and
        // the span is strictly positive.
        GradientStop below = ordered[upper - 1];
        GradientStop above = ordered[upper];
        double span = above.Position - below.Position;
        return Interpolate(below.Color, above.Color, (Midpoint - below.Position) / span);
    }

    /// <summary>
    /// Per-channel sRGB linear interpolation, rounded half away from zero, alpha forced <c>FF</c> —
    /// §6.5's "band colours = per-channel sRGB interpolation between stops", of which the M1
    /// midpoint is the single-band case.
    /// </summary>
    /// <remarks>
    /// <b>The rounding mode is a documented reading, not a quotation.</b> §6.5 states "rounded half
    /// away from zero" for the <em>pattern</em> blend and says only "sRGB linear interpolation" for
    /// the gradient, so the mode here was chosen rather than read off the section — and it is
    /// byte-visible, since a channel landing on an odd <c>x.5</c> differs from
    /// <see cref="MidpointRounding.ToEven"/> by one. Matching the blend is the reading implemented,
    /// because two rounding modes for the same kind of arithmetic in the same section would be the
    /// stranger answer; it is recorded as FS-01 <b>OPEN-29 (j)</b> and pinned by a test whose
    /// expected byte the two modes disagree about.
    /// </remarks>
    /// <param name="from">The colour at <paramref name="fraction"/> 0.</param>
    /// <param name="to">The colour at <paramref name="fraction"/> 1.</param>
    /// <param name="fraction">Where between them, in <c>[0, 1]</c>.</param>
    /// <returns>The opaque interpolated colour.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="fraction"/> is outside <c>[0, 1]</c> or is not finite. Both are unreachable
    /// from a parse — a stop's position is inside §6.5's <c>0..1</c> before it reaches the model —
    /// so this refuses a programming error rather than a document.
    /// </exception>
    public static Rgba Interpolate(Rgba from, Rgba to, double fraction)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(fraction, 0.0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fraction, 1.0);

        return Rgba.FromRgb(
            Channel(from.R, to.R, fraction),
            Channel(from.G, to.G, fraction),
            Channel(from.B, to.B, fraction));
    }

    private static byte Channel(byte from, byte to, double fraction) =>
        (byte)Math.Round(from + ((to - from) * fraction), MidpointRounding.AwayFromZero);
}
