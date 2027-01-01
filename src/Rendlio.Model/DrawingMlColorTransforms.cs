namespace Rendlio.Model;

/// <summary>
/// The DrawingML colour transforms of FS-01 §6.7.2 — <c>EG_ColorTransform</c>, ECMA-376 Part 1
/// §20.1.2.3 — for a shape's, a chart's and a picture's colours.
/// </summary>
/// <remarks>
/// <para><b>Distinct from <see cref="ColorTransforms"/>.</b> SpreadsheetML's <c>@tint</c> is a
/// signed luminance transform in HSL (§6.7.2 steps 1–4); DrawingML's <c>a:tint</c> is an unsigned
/// blend towards white in linearised light. The format gives the two the same name and nothing
/// else, so they live in separate types and neither calls the other's tint.</para>
/// <para><b>Every formula here was read out of Excel's own PDF</b> (FS-01 §6.7.2): 63 chains of
/// transforms over six colours. Light is linearised by the piecewise sRGB curve and not by a power of
/// 2.2; a chain runs in the order the file wrote it; a colour between two steps keeps its fractions and
/// is held between black and white, while a saturation above 100 % is kept as it is.</para>
/// </remarks>
public static class DrawingMlColorTransforms
{
    /// <summary>
    /// The denominator of DrawingML's percentage attributes: <c>@val</c> is in thousandths of a
    /// percent, so <c>100000</c> is 100 % (ECMA-376 <c>ST_Percentage</c>).
    /// </summary>
    public const int PercentageScale = 100_000;

    /// <summary>Sixty-thousandths of a degree in a full turn of the hue.</summary>
    private const double FullTurn = 21_600_000.0;

    /// <summary>Applies an <c>a:tint</c> — a blend towards white in linearised light (§6.7.2).</summary>
    /// <param name="color">The colour to transform.</param>
    /// <param name="value">
    /// The <c>@val</c> attribute in thousandths of a percent, <c>0</c>–<see cref="PercentageScale"/>
    /// (<c>ST_PositiveFixedPercentage</c>). <see cref="PercentageScale"/> leaves the colour where
    /// it is; <c>0</c> takes it to white.
    /// </param>
    /// <returns>The transformed colour, opaque.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is outside <c>ST_PositiveFixedPercentage</c>.
    /// </exception>
    public static Rgba Tint(Rgba color, int value) =>
        Channels.Of(color).Tint(FixedPercentage(value, nameof(value))).ToRgba();

    /// <summary>Applies an <c>a:shade</c> — a scale towards black in linearised light (§6.7.2).</summary>
    /// <param name="color">The colour to transform.</param>
    /// <param name="value">
    /// The <c>@val</c> attribute in thousandths of a percent, <c>0</c>–<see cref="PercentageScale"/>
    /// (<c>ST_PositiveFixedPercentage</c>). <see cref="PercentageScale"/> leaves the colour where
    /// it is; <c>0</c> takes it to black.
    /// </param>
    /// <returns>The transformed colour, opaque.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is outside <c>ST_PositiveFixedPercentage</c>.
    /// </exception>
    public static Rgba Shade(Rgba color, int value) =>
        Channels.Of(color).Shade(FixedPercentage(value, nameof(value))).ToRgba();

    /// <summary>
    /// Applies <c>a:lumMod</c> and <c>a:lumOff</c> together: <c>L' = L·mod + off</c> on the HSL
    /// luminance (§6.7.2).
    /// </summary>
    /// <param name="color">The colour to transform.</param>
    /// <param name="luminanceModulation">
    /// <c>a:lumMod/@val</c> in thousandths of a percent, or <see langword="null"/> when the
    /// element is absent, which modulates by 100 %.
    /// </param>
    /// <param name="luminanceOffset">
    /// <c>a:lumOff/@val</c> in thousandths of a percent, or <see langword="null"/> when the
    /// element is absent, which offsets by nothing.
    /// </param>
    /// <returns>The transformed colour, opaque.</returns>
    public static Rgba LuminanceModulation(Rgba color, int? luminanceModulation, int? luminanceOffset)
    {
        double modulation = (luminanceModulation ?? PercentageScale) / (double)PercentageScale;
        double offset = (luminanceOffset ?? 0) / (double)PercentageScale;

        var hsl = ColorTransforms.ToHsl(color);
        double luminance = Math.Clamp((hsl.Luminance * modulation) + offset, 0.0, 1.0);
        return ColorTransforms.FromHsl(hsl with { Luminance = luminance });
    }

    /// <summary>
    /// One colour as three shares of linear light — <c>a:scrgbClr</c>'s <c>@r</c>, <c>@g</c> and
    /// <c>@b</c> — in sRGB.
    /// </summary>
    /// <param name="red">The share of red in thousandths of a percent.</param>
    /// <param name="green">The share of green.</param>
    /// <param name="blue">The share of blue.</param>
    /// <returns>The colour, opaque; a share outside 0–100 % is held at the nearer end.</returns>
    public static Rgba FromLinearLight(int red, int green, int blue) => new Channels(
        Encode(red / (double)PercentageScale),
        Encode(green / (double)PercentageScale),
        Encode(blue / (double)PercentageScale)).ToRgba();

    /// <summary>One colour as a hue, a saturation and a luminance — <c>a:hslClr</c> — in sRGB.</summary>
    /// <param name="hue">The hue in 60000ths of a degree.</param>
    /// <param name="saturation">The saturation in thousandths of a percent.</param>
    /// <param name="luminance">The luminance in thousandths of a percent.</param>
    /// <returns>The colour, opaque.</returns>
    public static Rgba FromHsl(int hue, int saturation, int luminance) => Channels.FromHsl(
        hue / FullTurn,
        Math.Clamp(saturation / (double)PercentageScale, 0.0, 1.0),
        Math.Clamp(luminance / (double)PercentageScale, 0.0, 1.0)).ToRgba();

    /// <summary>
    /// The colour between the two ends of a gradient that has no third stop (FS-19 §4): the second one's share is a
    /// normal distribution's sum with a deviation of a quarter of the band, and the two are mixed as light
    /// with an exponent of 2.2 — here not the sRGB curve.
    /// </summary>
    /// <param name="first">The colour at the beginning.</param>
    /// <param name="last">The colour at the end.</param>
    /// <param name="position">Where along the band, 0 to 1.</param>
    /// <returns>The colour, its alpha mixed by the same share.</returns>
    /// <remarks>
    /// Fitted to the 256 colours Excel writes into its PDF for each of two gradients: none is off by a whole
    /// level.
    /// </remarks>
    public static Rgba Bell(Rgba first, Rgba last, double position)
    {
        return MixedAsLight(first, last, 0.5 + (Erf((position - 0.5) * 4.0 / Math.Sqrt(2.0)) / (2.0 * Erf(Math.Sqrt(2.0)))));
    }

    /// <summary>Two colours mixed as light, with an exponent of 2.2 and not by the sRGB curve (FS-19 §4).</summary>
    /// <param name="first">The one colour.</param>
    /// <param name="last">The other.</param>
    /// <param name="share">How much of the other there is, 0 to 1.</param>
    /// <returns>The colour, its alpha mixed by the same share.</returns>
    public static Rgba MixedAsLight(Rgba first, Rgba last, double share)
    {
        const double exponent = 2.2;

        byte Mixed(byte from, byte to) => ColorTransforms.Channel(Math.Pow(
            (Math.Pow(from / 255.0, exponent) * (1.0 - share)) + (Math.Pow(to / 255.0, exponent) * share),
            1.0 / exponent));

        uint opaque = Rgba.FromRgb(Mixed(first.R, last.R), Mixed(first.G, last.G), Mixed(first.B, last.B)).Value;
        return new Rgba((opaque & 0xFFFF_FF00u) | ColorTransforms.Channel((first.A + ((last.A - first.A) * share)) / 255.0));
    }

    /// <summary>The error function by its series, which converges well within the two deviations asked of it.</summary>
    private static double Erf(double x)
    {
        double sum = x;
        double term = x;
        for (int n = 1; n < 40; n++)
        {
            term *= -x * x / n;
            sum += term / ((2 * n) + 1);
        }

        return 2.0 / Math.Sqrt(Math.PI) * sum;
    }

    /// <summary>
    /// Applies a colour element's transforms in the order the file wrote them (FS-01 §6.7.2).
    /// </summary>
    /// <param name="color">The colour the element names, its alpha included.</param>
    /// <param name="transforms">The child elements, in document order.</param>
    /// <returns>
    /// The colour, its alpha what the alpha elements make of it; and the names of the elements that
    /// were not applied, because the element is none of <c>EG_ColorTransform</c>'s, its
    /// <c>@val</c> is absent or outside its own type, or it saturates a grey, which has no hue to
    /// saturate and for which Excel gives no colour a rule could be made of.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="transforms"/> is null.</exception>
    public static (Rgba Color, IReadOnlyList<string> NotApplied) Apply(
        Rgba color,
        IReadOnlyList<ColorTransform> transforms)
    {
        ArgumentNullException.ThrowIfNull(transforms);

        if (transforms.Count == 0)
        {
            return (color, []);
        }

        var channels = Channels.Of(color);
        double alpha = color.A / 255.0;
        List<string>? notApplied = null;

        foreach (ColorTransform transform in transforms)
        {
            if (Alpha(alpha, transform) is double changed)
            {
                alpha = Math.Clamp(changed, 0.0, 1.0);
            }
            else if (Step(channels, transform) is Channels next)
            {
                channels = next;
            }
            else
            {
                (notApplied ??= []).Add(transform.Element);
            }
        }

        return (new Rgba((channels.ToRgba().Value & 0xFFFF_FF00u) | ColorTransforms.Channel(alpha)), notApplied ?? []);
    }

    private static double? Alpha(double alpha, ColorTransform transform) => (transform.Element, Share(transform)) switch
    {
        ("alpha", { } share) when share is >= 0.0 and <= 1.0 => share,
        ("alphaMod", { } share) when share >= 0.0 => alpha * share,
        ("alphaOff", { } share) => alpha + share,
        _ => null,
    };

    private static Channels? Step(Channels at, ColorTransform transform)
    {
        switch (transform.Element)
        {
            case "gray":
                return at.Grey();
            case "comp":
                return at.Turned(0.5);
            case "inv":
                return at.InLight(static light => 1.0 - light);
            case "gamma":
                return at.Each(static value => Encode(value));
            case "invGamma":
                return at.Each(static value => Linear(value));
            default:
                break;
        }

        if (Share(transform) is not double share)
        {
            return null;
        }

        bool grey = at.IsGrey;
        return transform.Element switch
        {
            "tint" when share is >= 0.0 and <= 1.0 => at.Tint(share),
            "shade" when share is >= 0.0 and <= 1.0 => at.Shade(share),
            "lumMod" when share >= 0.0 => at.WithHsl((h, s, l) => (h, s, l * share)),
            "lumOff" => at.WithHsl((h, s, l) => (h, s, l + share)),
            "lum" when share is >= 0.0 and <= 1.0 => at.WithHsl((h, s, _) => (h, s, share)),
            "satMod" when share >= 0.0 => at.WithHsl((h, s, l) => (h, s * share, l)),
            "satOff" when !grey => at.WithHsl((h, s, l) => (h, s + share, l)),
            "sat" when !grey && share >= 0.0 => at.WithHsl((h, _, l) => (h, share, l)),
            "hueMod" when share >= 0.0 => at.WithHsl((h, s, l) => (h * share, s, l)),
            "hueOff" => at.Turned(transform.Value!.Value / FullTurn),
            "hue" when transform.Value >= 0 => at.WithHsl((_, s, l) => (transform.Value.Value / FullTurn, s, l)),
            "red" => at with { Red = Encode(share) },
            "green" => at with { Green = Encode(share) },
            "blue" => at with { Blue = Encode(share) },
            "redMod" => at with { Red = Encode(Linear(at.Red) * share) },
            "greenMod" => at with { Green = Encode(Linear(at.Green) * share) },
            "blueMod" => at with { Blue = Encode(Linear(at.Blue) * share) },
            "redOff" => at with { Red = Encode(Linear(at.Red) + share) },
            "greenOff" => at with { Green = Encode(Linear(at.Green) + share) },
            "blueOff" => at with { Blue = Encode(Linear(at.Blue) + share) },
            _ => null,
        };
    }

    private static double? Share(ColorTransform transform) => transform.Value / (double)PercentageScale;

    /// <summary>One sRGB channel, 0 to 1, as linear light: the piecewise curve of IEC 61966-2-1.</summary>
    private static double Linear(double value) =>
        value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    /// <summary>Linear light as an sRGB channel, 0 to 1.</summary>
    private static double Encode(double light)
    {
        double held = Math.Clamp(light, 0.0, 1.0);
        return held <= 0.0031308 ? held * 12.92 : (1.055 * Math.Pow(held, 1.0 / 2.4)) - 0.055;
    }

    private static double FixedPercentage(int value, string parameterName)
    {
        if (value is < 0 or > PercentageScale)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                value,
                $"ST_PositiveFixedPercentage runs 0-{PercentageScale} (FS-01 §6.7.2).");
        }

        return value / (double)PercentageScale;
    }

    /// <summary>A colour between two steps of a chain: three sRGB channels, 0 to 1, with their fractions.</summary>
    private readonly record struct Channels(double Red, double Green, double Blue)
    {
        internal static Channels Of(Rgba color) => new(color.R / 255.0, color.G / 255.0, color.B / 255.0);

        internal bool IsGrey => Red == Green && Green == Blue;

        internal Rgba ToRgba() => Rgba.FromRgb(
            ColorTransforms.Channel(Red),
            ColorTransforms.Channel(Green),
            ColorTransforms.Channel(Blue));

        internal Channels Each(Func<double, double> change) => new(change(Red), change(Green), change(Blue));

        internal Channels InLight(Func<double, double> change) => Each(value => Encode(change(Linear(value))));

        internal Channels Tint(double share) => InLight(light => (light * share) + (1.0 - share));

        internal Channels Shade(double share) => InLight(light => light * share);

        internal Channels Turned(double turns) => WithHsl((h, s, l) => (h + turns, s, l));

        // The weights of Rec. 709 on the encoded channels, not on their light.
        internal Channels Grey()
        {
            double luma = (0.2126 * Red) + (0.7152 * Green) + (0.0722 * Blue);
            return new Channels(luma, luma, luma);
        }

        internal Channels WithHsl(Func<double, double, double, (double Hue, double Saturation, double Luminance)> change)
        {
            double most = Math.Max(Red, Math.Max(Green, Blue));
            double least = Math.Min(Red, Math.Min(Green, Blue));
            double chroma = most - least;
            double luminance = (most + least) / 2.0;
            double hue = 0.0;
            double saturation = 0.0;

            if (chroma > 0.0)
            {
                saturation = chroma / (1.0 - Math.Abs((2.0 * luminance) - 1.0));
                hue = most == Red ? ((Green - Blue) / chroma) / 6.0
                    : most == Green ? (((Blue - Red) / chroma) + 2.0) / 6.0
                    : (((Red - Green) / chroma) + 4.0) / 6.0;
                hue -= Math.Floor(hue);
            }

            (hue, saturation, luminance) = change(hue, saturation, luminance);
            return FromHsl(hue, Math.Max(0.0, saturation), Math.Clamp(luminance, 0.0, 1.0));
        }

        /// <summary>
        /// A hue in turns, a saturation and a luminance as channels. A saturation above 1 is let through
        /// and only the channels are held: a strong <c>a:satMod</c> moves the hue of what comes out,
        /// and does in Excel.
        /// </summary>
        internal static Channels FromHsl(double hue, double saturation, double luminance)
        {
            double chroma = (1.0 - Math.Abs((2.0 * luminance) - 1.0)) * saturation;
            double least = luminance - (chroma / 2.0);
            double sextant = (hue - Math.Floor(hue)) * 6.0;
            double second = chroma * (1.0 - Math.Abs((sextant % 2.0) - 1.0));

            (double red, double green, double blue) = (int)sextant switch
            {
                0 => (chroma, second, 0.0),
                1 => (second, chroma, 0.0),
                2 => (0.0, chroma, second),
                3 => (0.0, second, chroma),
                4 => (second, 0.0, chroma),
                _ => (chroma, 0.0, second),
            };

            return new Channels(Held(red + least), Held(green + least), Held(blue + least));
        }

        private static double Held(double value) => Math.Clamp(value, 0.0, 1.0);
    }
}
