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
/// <para>A fill is what the file states. The dots of a pattern are <see cref="PatternFills.Tile"/>, and
/// how a gradient runs over a cell is the layout's work.</para>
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
    /// Whether the fill puts anything on the page: every one does but a pattern of
    /// <see cref="PatternType.None"/> (FS-01 §6.5).
    /// </summary>
    public abstract bool Paints { get; }

    /// <summary>A <c>patternFill</c> (FS-01 §6.5).</summary>
    /// <param name="Type"><c>@patternType</c>; <see cref="PatternType.None"/> when the attribute is absent.</param>
    /// <param name="Foreground">
    /// <c>fgColor</c> resolved through §6.7, or §6.7 rule 1's text default <c>FF000000</c> when the
    /// element is omitted (§6.5, <b>OPEN-7</b> resolved).
    /// </param>
    /// <param name="Background">
    /// <c>bgColor</c> resolved through §6.7, or §6.7 rule 1's fill-background default
    /// <c>FFFFFFFF</c> when the element is omitted (§6.5, <b>OPEN-7</b> resolved). Kept even for
    /// <see cref="PatternType.Solid"/>, where §6.5 ignores it: the model records what the file said.
    /// </param>
    /// <remarks>
    /// §6.5's trap is worth restating here: a <c>solid</c> fill carrying <b>only</b> a
    /// <c>bgColor</c> paints <b>opaque black</b>. <paramref name="Foreground"/> takes its omitted
    /// default and <paramref name="Background"/> is never substituted for it — measured out of the
    /// oracle's PDF, where Excel's print paints black while its object model reports white.
    /// </remarks>
    public sealed record Pattern(PatternType Type, Rgba Foreground, Rgba Background) : Fill
    {
        /// <inheritdoc/>
        public override bool Paints => Type != PatternType.None;
    }

    /// <summary>A <c>gradientFill</c> (FS-01 §6.5).</summary>
    /// <param name="Type"><c>@type</c>; <see cref="GradientType.Linear"/> when the attribute is absent.</param>
    /// <param name="Degree"><c>@degree</c> — the linear axis angle, clockwise; <c>0</c> when absent.</param>
    /// <param name="Left">
    /// <c>@left</c> — the left edge of the rectangle a path gradient begins at, as a share of the cell's
    /// width; <c>0</c> when absent. The other three edges are measured from the left and the top too.
    /// </param>
    /// <param name="Right"><c>@right</c>; <c>0</c> when absent.</param>
    /// <param name="Top"><c>@top</c>; <c>0</c> when absent.</param>
    /// <param name="Bottom"><c>@bottom</c>; <c>0</c> when absent.</param>
    /// <param name="Stops">
    /// The <c>stop</c> children, in document order, each colour already resolved through §6.7.
    /// </param>
    public sealed record Gradient(
        GradientType Type,
        double Degree,
        double Left,
        double Right,
        double Top,
        double Bottom,
        IReadOnlyList<GradientStop> Stops) : Fill
    {
        /// <inheritdoc/>
        /// <remarks>One without a stop paints too: Excel fills the cell with black (measured).</remarks>
        public override bool Paints => true;

        /// <summary>Whether another fill is the same gradient, stop by stop.</summary>
        /// <param name="other">The other one.</param>
        /// <returns><see langword="true"/> when the two state the same.</returns>
        public bool Equals(Gradient? other) =>
            ReferenceEquals(this, other)
            || (other is not null
                && (Type, Degree, Left, Right, Top, Bottom) == (other.Type, other.Degree, other.Left, other.Right, other.Top, other.Bottom)
                && Stops.SequenceEqual(other.Stops));

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Type, Degree, Left, Right, Top, Bottom, Stops.Count);
    }
}

/// <summary>
/// The 8 × 8 picture Excel repeats for each of the nineteen <see cref="PatternType"/> values (FS-01 §6.5).
/// </summary>
/// <remarks>
/// <para><b>Counted, not derived.</b> The pictures are the ones Excel 16.0.20625 writes into its own PDF
/// (<c>tools/oracle-probe/fs01-pattern-fills.py</c>, 2026-12-29). They are the same at every page scale and
/// for a fill that conditional formatting gives. The names do not say the share: <c>gray125</c> covers
/// 6.25 % and <c>darkGray</c> no more than <c>darkGrid</c>.</para>
/// <para>The hatches of shapes and of charts are other pictures and have tables of their own (FS-19 §4.1,
/// FS-05 §7).</para>
/// </remarks>
public static class PatternFills
{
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
}

/// <summary>The colour between two stops of a gradient (FS-01 §6.5).</summary>
public static class GradientFills
{
    /// <summary>
    /// Per-channel sRGB linear interpolation, rounded half away from zero, alpha forced <c>FF</c>.
    /// </summary>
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
