using System.Globalization;

namespace Rendlio.Model;

/// <summary>
/// The attributes FS-01 §6.7's precedence ladder reads off one <c>color</c> element, verbatim as
/// the markup spells them.
/// </summary>
/// <param name="Auto"><c>@auto</c> — rule 1. An <c>xsd:boolean</c>.</param>
/// <param name="Rgb"><c>@rgb</c> — rule 2. Eight hex digits, ARGB, or six, <c>RRGGBB</c>.</param>
/// <param name="Theme"><c>@theme</c> — rule 3. An index into §6.7.2's slot table.</param>
/// <param name="Tint"><c>@tint</c> — rule 3's optional companion. An <c>xsd:double</c> over [−1, 1].</param>
/// <param name="Indexed"><c>@indexed</c> — rule 4. An index into §6.7.1's legacy palette.</param>
/// <remarks>
/// Raw strings rather than parsed values, because <em>which attribute is present</em> is what the
/// ladder turns on and a malformed value is a documented outcome of the ladder rather than
/// something to reject before entering it: §6.7 rule 2 sends a malformed <c>@rgb</c> to the context
/// default with <b>W2002</b> and does <em>not</em> let it fall through to <c>@theme</c>. Parsing
/// them here keeps that ordering in one place.
/// </remarks>
public readonly record struct ColorAttributes(
    string? Auto,
    string? Rgb,
    string? Theme,
    string? Tint,
    string? Indexed)
{
    /// <summary>
    /// A <c>color</c> element that is absent altogether, or present carrying none of the five
    /// attributes. Both take §6.7 rule 5 — the context default — which is also §6.5's rule for an
    /// omitted <c>fgColor</c> or <c>bgColor</c>.
    /// </summary>
    public static ColorAttributes None => default;
}

/// <summary>
/// What a colour resolution had to substitute, and therefore what the caller must report. Flags,
/// because <c>@auto</c> and <c>@tint</c> can each be malformed alongside a later problem.
/// </summary>
/// <remarks>
/// FS-01 owns the codes these map to and <c>Rendlio.Ooxml.ParseWarnings</c> registers them, which
/// is above this assembly in the dependency order — so the model layer returns the fact and the
/// reader that read the markup emits the warning at the moment of decision (FS-00 §3: no silent
/// approximation). <c>Rendlio.Ooxml.ColorReader</c> is that reader, and its mapping is the
/// normative one.
/// </remarks>
[Flags]
public enum ColorDeviations
{
    /// <summary>Nothing was substituted: the colour is what the file asked for.</summary>
    None = 0,

    /// <summary>
    /// <c>@auto</c> is outside <c>xsd:boolean</c>'s case-sensitive lexical space, so it was read as
    /// <see langword="false"/> and the ladder carried on (<b>W2010</b>, FS-01 OPEN-19's reading).
    /// </summary>
    MalformedAuto = 1 << 0,

    /// <summary>
    /// <c>@rgb</c> is not one to eight hex digits, so the context default was substituted
    /// (<b>W2002</b>, §6.7 rule 2).
    /// </summary>
    MalformedRgb = 1 << 1,

    /// <summary>
    /// <c>@theme</c> is not a non-negative integer, or addresses no slot in §6.7.2's 0–11 table, so
    /// the context default was substituted (<b>W2002</b>, FS-01 OPEN-21).
    /// </summary>
    UnreadableThemeIndex = 1 << 2,

    /// <summary>
    /// <c>@theme</c> names a slot the workbook cannot supply — there is no theme part, or the theme
    /// declares nothing usable for that slot — so §6.7 rule 5's context default was substituted
    /// (<b>W2002</b>, FS-01 OPEN-21).
    /// </summary>
    ThemeSlotUnavailable = 1 << 3,

    /// <summary>
    /// <c>@tint</c> is outside <c>xsd:double</c> or outside §6.7.2's [−1, 1] domain, so it was read
    /// as 0 — the "unchanged" value — and the theme slot resolved untinted (<b>W2010</b>, FS-01
    /// OPEN-21).
    /// </summary>
    MalformedTint = 1 << 4,

    /// <summary>
    /// <c>@indexed</c> is not a non-negative integer, so it is not an index at all and the context
    /// default was substituted (<b>W2002</b>, FS-01 OPEN-21).
    /// </summary>
    UnreadableIndexedValue = 1 << 5,

    /// <summary>
    /// <c>@indexed</c> is an integer outside §6.7.1's 0–65, so the context default was substituted
    /// (<b>W2005</b>, §6.7.1).
    /// </summary>
    IndexedOutOfPalette = 1 << 6,
}

/// <summary>Which rung of FS-01 §6.7's ladder a colour element stopped on.</summary>
/// <remarks>
/// The rung the element <em>claimed</em>, not the one that succeeded: a malformed <c>@rgb</c> is
/// still <see cref="Literal"/>, because §6.7 rule 2 does not let it fall through to <c>@theme</c>.
/// A caller uses this to decide which feature the occurrence belongs to — <c>F-STY-colors-theme</c>
/// or <c>F-STY-colors-indexed</c> — which cannot be read off the attributes alone once rule 1 or
/// rule 2 has won.
/// </remarks>
public enum ColorRule
{
    /// <summary>Rule 5 — no attribute the ladder reads was present.</summary>
    ContextDefault,

    /// <summary>Rule 1 — <c>@auto="1"</c>.</summary>
    Auto,

    /// <summary>Rule 2 — <c>@rgb</c>.</summary>
    Literal,

    /// <summary>Rule 3 — <c>@theme</c>, optionally tinted (§6.7.2).</summary>
    Theme,

    /// <summary>Rule 4 — <c>@indexed</c> (§6.7.1).</summary>
    Indexed,
}

/// <summary>One colour element resolved (FS-01 §6.7).</summary>
/// <param name="Color">The colour, always opaque.</param>
/// <param name="Rule">Which rung of the ladder the element stopped on.</param>
/// <param name="Deviations">What had to be substituted, for the caller to report.</param>
public readonly record struct ResolvedColor(Rgba Color, ColorRule Rule, ColorDeviations Deviations)
{
    /// <summary>Whether the colour is what the file asked for, with nothing substituted.</summary>
    public bool IsFaithful => Deviations == ColorDeviations.None;
}

/// <summary>
/// FS-01 §6.7's colour-resolution ladder: one <c>color</c> element plus its context becomes one
/// opaque sRGB value, and nothing downstream of the model stage ever sees a theme reference or a
/// palette index again (FS-00 §6).
/// </summary>
/// <remarks>
/// <para>Pure, deterministic and culture-free: no clock, no environment, no
/// <see cref="System.Globalization.CultureInfo.CurrentCulture"/>. Both numeric reads name
/// <see cref="CultureInfo.InvariantCulture"/> explicitly, so a <c>tr-TR</c> or <c>de-DE</c> host
/// resolves the same bytes (FS-01 §7).</para>
/// <para>Every deviation is returned rather than reported. The codes belong to FS-01's table, which
/// <c>Rendlio.Ooxml.ParseWarnings</c> registers — above this assembly in the dependency order — so
/// the reader that read the markup emits them where it read it. Because the deviation travels in
/// the return value it cannot be dropped by forgetting to look for it.</para>
/// </remarks>
public static class ColorResolver
{
    /// <summary>The context default of §6.7 rule 1 — what rules 1 and 5 both resolve to.</summary>
    /// <param name="context">Where the colour element sits.</param>
    /// <returns>Opaque black for text and borders, opaque white for a fill background.</returns>
    public static Rgba DefaultFor(ColorContext context) =>
        context == ColorContext.FillBackground ? Rgba.White : Rgba.Black;

    /// <summary>Resolves one <c>color</c> element (FS-01 §6.7, first present attribute wins).</summary>
    /// <param name="attributes">The element's attributes, or <see cref="ColorAttributes.None"/> when it is absent.</param>
    /// <param name="context">Which default applies when the ladder resolves to nothing.</param>
    /// <param name="theme">
    /// The workbook's theme, or <see langword="null"/> when the package has no usable theme part.
    /// </param>
    /// <param name="palette">
    /// The workbook's legacy palette — <see cref="IndexedPalette.Default"/> when <c>styles.xml</c>
    /// declares no <c>indexedColors</c>, or declares none because it is absent (§6.1).
    /// </param>
    /// <returns>The opaque colour, and what had to be substituted to reach it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="palette"/> is null.</exception>
    public static ResolvedColor Resolve(
        ColorAttributes attributes,
        ColorContext context,
        ResolvedTheme? theme,
        IndexedPalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);

        ColorDeviations deviations = ColorDeviations.None;

        // Rule 1 — @auto="1" is the context default. @auto="0" is not a colour, so the ladder
        // carries on; a value that is not a boolean at all does the same and is reported.
        if (attributes.Auto is { } auto)
        {
            switch (ReadBoolean(auto))
            {
                case true:
                    return new ResolvedColor(DefaultFor(context), ColorRule.Auto, deviations);

                case null:
                    deviations |= ColorDeviations.MalformedAuto;
                    break;

                default:
                    break;
            }
        }

        // Rule 2 — @rgb wins over @theme and @indexed even when it is malformed: §6.7 sends a
        // malformed value to the context default, not to the next rung.
        if (attributes.Rgb is { } rgb)
        {
            return Rgba.TryParseArgb(rgb, out Rgba literal)
                ? new ResolvedColor(literal, ColorRule.Literal, deviations)
                : new ResolvedColor(
                    DefaultFor(context),
                    ColorRule.Literal,
                    deviations | ColorDeviations.MalformedRgb);
        }

        // Rule 3 — a theme slot, with the dk/lt swap, then §6.7.2's tint.
        if (attributes.Theme is { } themeText)
        {
            if (ReadIndex(themeText) is not int themeIndex
                || ThemeColors.SlotFor(themeIndex) is not ThemeColorSlot slot)
            {
                return new ResolvedColor(
                    DefaultFor(context),
                    ColorRule.Theme,
                    deviations | ColorDeviations.UnreadableThemeIndex);
            }

            // A theme-referencing colour in a workbook with no theme part resolves via the
            // precedence ladder's "context default" rule (FS-01 §6.7 rule 5). §6.7.2 states no
            // default clrScheme, so there is nothing for rule 3 to resolve to and the ladder's
            // last rung is what remains. The same holds for a theme that parsed but declares
            // nothing usable for this slot.
            if (theme?.Color(slot) is not Rgba slotColor)
            {
                return new ResolvedColor(
                    DefaultFor(context),
                    ColorRule.Theme,
                    deviations | ColorDeviations.ThemeSlotUnavailable);
            }

            double tint = 0.0;
            if (attributes.Tint is { } tintText)
            {
                if (ReadTint(tintText) is double declaredTint)
                {
                    tint = declaredTint;
                }
                else
                {
                    deviations |= ColorDeviations.MalformedTint;
                }
            }

            return new ResolvedColor(
                ColorTransforms.ApplyTint(slotColor, tint),
                ColorRule.Theme,
                deviations);
        }

        // Rule 4 — the legacy palette. @tint is not read here: §6.7 attaches it to rule 3 only,
        // and applying it to an indexed colour would be a rule the FS does not state.
        if (attributes.Indexed is { } indexedText)
        {
            if (ReadIndex(indexedText) is not int index)
            {
                return new ResolvedColor(
                    DefaultFor(context),
                    ColorRule.Indexed,
                    deviations | ColorDeviations.UnreadableIndexedValue);
            }

            return palette.TryGetColor(index, context, out Rgba indexed)
                ? new ResolvedColor(indexed, ColorRule.Indexed, deviations)
                : new ResolvedColor(
                    DefaultFor(context),
                    ColorRule.Indexed,
                    deviations | ColorDeviations.IndexedOutOfPalette);
        }

        // Rule 5 — none of the above.
        return new ResolvedColor(DefaultFor(context), ColorRule.ContextDefault, deviations);
    }

    // xsd:boolean's lexical space is true|false|1|0 and it is CASE-SENSITIVE (XML Schema Part 2
    // §3.2.2), so "True" is not a truth value. null means "outside the lexical space", which is
    // FS-01 OPEN-19's reported-fallback path and the same reading Rendlio.Ooxml.XmlAttributes
    // applies to every other boolean in the format.
    private static bool? ReadBoolean(string value) => value switch
    {
        "1" or "true" => true,
        "0" or "false" => false,
        _ => null,
    };

    // NumberStyles.None: no sign, no separators, no whitespace — the lexical space of the
    // unsigned integer both @theme and @indexed are declared as. A value above int.MaxValue
    // indexes nothing and is refused with the rest.
    private static int? ReadIndex(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            ? index
            : null;

    // @tint is an xsd:double whose declared domain is [-1, 1] (§6.7.2). Whitespace is excluded
    // for the reason above; the invariant culture is named so a comma-decimal host cannot read
    // "0.5" as 5 or refuse it (FS-01 §7). A value outside the domain is refused rather than
    // clamped: §6.7.2 gives the algorithm only over [-1, 1], and clamping would invent the
    // behaviour of a value the FS does not describe.
    private static double? ReadTint(string value) =>
        double.TryParse(
            value,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture,
            out double tint)
        && tint >= -1.0
        && tint <= 1.0
            ? tint
            : null;
}
