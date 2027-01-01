using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// What a chart's <c>c:style</c> — one of Excel 2007's forty-eight — gives everything the part states
/// nothing for (FS-05 §7).
/// </summary>
/// <remarks>
/// <para>
/// <b>Six looks by eight colourings.</b> The styles are six rows of eight. The row is the look: how wide a
/// series' line is, whether a bar has an outline, what the plot area is filled with, and — in the last —
/// a black chart. The column is the colouring: greys, the accents one after the other, or one accent in
/// shades. Style 2, which is what a part without a <c>c:style</c> has, is the accents in the first look.
/// </para>
/// <para>
/// <b>Three of the six are gradients and shadows</b> (17 to 32 and 41 to 48). Their colours are measured
/// like the others' and are drawn flat; <see cref="IsSimplified"/> says that the report owes an entry.
/// </para>
/// <para>
/// <b>A part with a chart-style part of its own takes none of this</b> but the second style: Excel 2013 and
/// later write what they mean into the part and leave <c>c:style</c> at 2.
/// </para>
/// </remarks>
internal sealed class ChartStyleLook
{
    /// <summary>The style of a part that states none.</summary>
    private const int DefaultStyle = 2;

    /// <summary>How many colourings one look comes in.</summary>
    private const int Colourings = 8;

    /// <summary>The greys of a look's first colouring: the tint of the theme's dk1, in thousandths of a percent.</summary>
    private static readonly int[] Greys = [88_500, 55_000, 78_000, 92_500, 70_000, 30_000];

    /// <summary>The same on the black chart, where two of them would not be seen.</summary>
    private static readonly int[] GreysOnBlack = [5_000, 55_000, 78_000, 15_000, 70_000, 30_000];

    /// <summary>A series line's width by look, as a multiple of the theme's first line style.</summary>
    private static readonly double[] LineFactors = [3.0, 5.0, 5.0, 7.0, 5.0, 5.0];

    private readonly ResolvedTheme _theme;
    private readonly bool _stylePart;
    private readonly bool _isBlackAndWhite;
    private readonly int _look;
    private readonly int _colouring;
    private readonly Rgba _dark;
    private readonly Rgba _light;

    /// <summary>Reads the look off a chart.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="theme">The theme its colours come from.</param>
    /// <param name="isBlackAndWhite">Whether the sheet prints in black and white (§7.2).</param>
    internal ChartStyleLook(ChartSpace chart, ResolvedTheme theme, bool isBlackAndWhite = false)
    {
        _theme = theme;
        _isBlackAndWhite = isBlackAndWhite;
        _stylePart = chart.HasStylePart;
        int style = (chart.HasStylePart ? DefaultStyle : chart.Style ?? DefaultStyle) - 1;
        _look = style / Colourings;
        _colouring = style % Colourings;
        _dark = theme.Color(ThemeColorSlot.Dark1) ?? Rgba.Black;
        _light = theme.Color(ThemeColorSlot.Light1) ?? Rgba.White;
    }

    /// <summary>Whether the look's fills are gradients or its shapes have shadows, which are drawn flat.</summary>
    internal bool IsSimplified => _look is 2 or 3 or 5;

    private bool IsBlack => _look == 5;

    /// <summary>The colour of text that states none.</summary>
    internal Rgba Text => IsBlack ? _light : _dark;

    /// <summary>The colour of an axis or a border before it is tinted.</summary>
    internal Rgba Dark => _dark;

    /// <summary>The chart area's fill when it states none.</summary>
    internal Rgba AreaFill => IsBlack ? _dark : _light;

    /// <summary>Whether the chart area has a border when it states none.</summary>
    internal bool HasBorder => !IsBlack;

    /// <summary>The fill of a plot area with axes when it states none.</summary>
    internal Rgba PlotFill => _look switch
    {
        4 when _colouring > 1 => SeriesPalette.Accent(_colouring - 2, _theme),
        4 => DrawingMlColorTransforms.Tint(_dark, 20_000),
        5 => DrawingMlColorTransforms.Tint(_dark, 95_000),
        _ => _light,
    };

    /// <summary>A series line's width when it states none, as a multiple of the theme's first line style.</summary>
    internal double SeriesLineFactor => LineFactors[_look];

    /// <summary>§7's colour at one step of the cycle.</summary>
    /// <param name="index">§7's <c>j</c>: the series, or the point where colours vary.</param>
    /// <param name="count">How many of them the chart has.</param>
    internal Rgba Color(int index, int count)
    {
        if (_isBlackAndWhite)
        {
            return ChartBlackAndWhite.Paint(index);
        }

        if (_stylePart)
        {
            return SeriesPalette.Color(index, _theme);
        }

        return _colouring switch
        {
            0 => SeriesPalette.Step(Grey(index), index / ChartDefaults.AccentCount, count / ChartDefaults.AccentCount),
            1 => SeriesPalette.Color(index, count, _theme),

            // One accent, from dark to light over all of them.
            _ => SeriesPalette.Shaded(
                SeriesPalette.Accent(_colouring - 2, _theme),
                SeriesPalette.Reach(Math.Min(index, count - 1), count - 1)),
        };
    }

    /// <summary>The colour of the outline a bar, an area or a slice has when it states none, or <see langword="null"/> for no outline.</summary>
    /// <param name="index">As for <see cref="Color"/>.</param>
    internal Rgba? Outline(int index) => _look switch
    {
        _ when _isBlackAndWhite => Rgba.Black,
        1 => _light,
        4 => DrawingMlColorTransforms.Shade(
            _colouring switch
            {
                0 => _dark,
                1 => SeriesPalette.Accent(index, _theme),
                _ => SeriesPalette.Accent(_colouring - 2, _theme),
            },
            50_000),
        _ => null,
    };

    /// <summary>The fill of an up bar when it states none (§3.9).</summary>
    internal Rgba UpBar => _look == 4 ? _light : UpDown(greys: 25_000, accents: 5_000, accent => DrawingMlColorTransforms.Tint(accent, 25_000));

    /// <summary>The fill of a down bar when it states none (§3.9).</summary>
    internal Rgba DownBar => UpDown(greys: 85_000, accents: 95_000, accent => DrawingMlColorTransforms.Shade(accent, 50_000));

    /// <summary>The colour of an up or a down bar's outline when it states none, or <see langword="null"/> for no outline (§3.9).</summary>
    internal Rgba? UpDownOutline => _look switch
    {
        0 or 1 => _dark,
        4 => _colouring < 2 ? _dark : DrawingMlColorTransforms.Shade(SeriesPalette.Accent(_colouring - 2, _theme), 50_000),
        _ => null,
    };

    /// <summary>The theme's dark colour in one of two tints for the first two colourings, and the accent for the others.</summary>
    private Rgba UpDown(int greys, int accents, Func<Rgba, Rgba> one) => _colouring switch
    {
        0 => DrawingMlColorTransforms.Tint(_dark, greys),
        1 => DrawingMlColorTransforms.Tint(_dark, accents),
        _ => one(SeriesPalette.Accent(_colouring - 2, _theme)),
    };

    /// <summary>Whether the look itself has that outline, which is then as wide as the theme's first line style.</summary>
    internal bool OutlinesByTheme => _look is 1 or 4;

    private Rgba Grey(int index)
    {
        int[] greys = IsBlack ? GreysOnBlack : Greys;
        return DrawingMlColorTransforms.Tint(_dark, greys[index % greys.Length]);
    }
}
