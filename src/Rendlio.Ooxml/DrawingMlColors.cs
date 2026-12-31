using System.Collections.Frozen;
using System.Globalization;
using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// One DrawingML colour, as FS-01 §6.7's transform paragraph leaves it.
/// </summary>
/// <param name="Color">
/// The resolved sRGB colour — opaque but for an <c>a:alpha</c>, which is its alpha — or <see langword="null"/> when the element states no colour
/// FS-01 §6.7.2 gives a reading for — an absent theme slot, or one of the colour choices §6.7.2
/// does not name (FS-01 <b>OPEN-41</b> (c)).
/// </param>
/// <param name="UnappliedTransforms">
/// Whether a child transform was present and <em>not</em> applied: <c>a:satMod</c>, which §6.7
/// names but gives no formula for, and any transform element §6.7 does not name at all. The flag travels with the colour so the module that paints it can
/// report the deviation at the moment it paints — never a silent drop (FS-00 §3 R2). It is
/// <see langword="false"/> whenever <see cref="Color"/> is <see langword="null"/>: there is no
/// colour for a transform to have been unapplied to.
/// </param>
/// <param name="SubstitutedSystemColor">
/// Whether <see cref="Color"/> is a <em>substitution</em> rather than the colour the file states:
/// an <c>a:sysClr/@val</c> outside FS-01 §6.7.2's fourteen names, which that section resolves to
/// <c>000000</c> — "a reported deviation, never a silent one". Inside a theme slot
/// <c>ThemeReader</c> raises the <b>W2002</b> that reports it; out here §6.7.2 states nothing and
/// this module reaches no report, so the substitution travels on the flag and the module that
/// paints the colour owns the entry (FS-01 <b>OPEN-41</b> (d), FS-00 §3 R2). Never
/// <see langword="true"/> with a <see langword="null"/> <see cref="Color"/>: a substitution is a
/// colour, which is exactly what distinguishes it from the choices §6.7.2 does not name at all.
/// </param>
public readonly record struct DrawingMlColor(
    Rgba? Color,
    bool UnappliedTransforms,
    bool SubstitutedSystemColor)
{
    /// <summary>No colour: the element stated none this module has a reading for.</summary>
    public static DrawingMlColor None => default;

    /// <summary>Whether a colour resolved.</summary>
    public bool HasColor => Color is not null;
}

/// <summary>
/// FS-01 §6.7's DrawingML colour ladder: one <c>a:</c> colour choice, its child transforms, and
/// the theme slot an <c>a:schemeClr</c> addresses.
/// </summary>
/// <remarks>
/// <para><b>Kind-agnostic on purpose.</b> Nothing here knows what the colour is <em>for</em>. A
/// chart series fill, a chart axis line, a shape's outline and a text run's colour are the same
/// three elements with the same four transforms, so this type takes an <see cref="XmlReader"/>
/// positioned on a colour element (or on an element containing one) and a
/// <see cref="ResolvedTheme"/>, and returns a colour. Every consumer that needs "read a DrawingML
/// colour" uses this one rather than growing a second copy — FS-05's charts front and the shapes
/// front named in FS-03 §14 both do, and a twin would be free to disagree about the transform
/// order on exactly the files where it matters.</para>
/// <para><b>The four transforms §6.7 gives formulas for</b> are applied through
/// <see cref="DrawingMlColorTransforms"/>, which is where those formulas live (FS-01 §6.7.2's last
/// paragraph puts the helper in <c>Rendlio.Model</c>): <c>a:tint</c> and <c>a:shade</c> in
/// linearised light, <c>a:lumMod</c> and <c>a:lumOff</c> on HSL luminance as the single
/// <c>L' = L·mod + off</c> the section writes.</para>
/// <para>An <c>a:alpha</c> is the finished colour's own alpha, whatever its order among the others.</para>
/// <para><b>The one it names without a formula — <c>a:satMod</c> — is not applied and not dropped
/// either.</b> Writing a saturation formula the FS does not state would be inventing a rule
/// (CONTRIBUTING.md's hard rule), and dropping the element silently would be the deviation FS-00 §3 R2
/// forbids. So the colour comes back with <see cref="DrawingMlColor.UnappliedTransforms"/> set, and the
/// module that paints it owns the
/// report entry. The same flag covers a transform element §6.7 does not name at all
/// (<c>a:hueMod</c>, <c>a:gray</c>, <c>a:inv</c>, …) — FS-01 <b>OPEN-41</b>.</para>
/// <para><b>An <c>a:sysClr</c> name §6.7.2 does not carry is substituted, and the substitution is
/// flagged too.</b> §6.7.2 pins <c>000000</c> for it and calls that "a reported deviation, never a
/// silent one" — the report being the <b>W2002</b> <c>ThemeReader</c> raises for a theme slot. A
/// chart's or a shape's DrawingML is not a theme slot, so nothing here can raise it; the colour
/// comes back with <see cref="DrawingMlColor.SubstitutedSystemColor"/> set instead, and the
/// painter owns the entry. That is why this one case keeps a colour where <c>a:prstClr</c> and its
/// two neighbours resolve to nothing: §6.7.2 <em>names</em> a substitution for an unknown
/// <c>a:sysClr</c> and names nothing at all for those three (FS-01 <b>OPEN-41</b> (c), (d)).</para>
/// <para><b>Theme slots resolve through §6.7.2's own swap.</b> DrawingML spells the first four
/// slots <c>bg1</c>/<c>tx1</c>/<c>bg2</c>/<c>tx2</c> where the theme spells them
/// <c>lt1</c>/<c>dk1</c>/<c>lt2</c>/<c>dk2</c>; that is the same dk/lt swap §6.7.2 tabulates for
/// the SpreadsheetML <c>@theme</c> index (0 = lt1, 1 = dk1), in the other vocabulary. Both
/// spellings are accepted and map to one slot, so a file may write either.</para>
/// <para><b>A colour that resolves to nothing is not an error here.</b> §6.7 rule 5 gives the
/// <em>context</em> default, and the context is the caller's: a chart series with no usable fill
/// takes FS-05 §7's accent cycle, while a cell font takes black. So this type returns
/// <see cref="DrawingMlColor.None"/> and states nothing about what should be painted instead.</para>
/// </remarks>
public static class DrawingMlColors
{
    /// <summary><c>a:srgbClr</c> — six hex digits, FS-01 §6.7.2's literal form.</summary>
    public const string SrgbColorElement = "srgbClr";

    /// <summary><c>a:schemeClr</c> — a theme slot, resolved through <see cref="SlotFor"/>.</summary>
    public const string SchemeColorElement = "schemeClr";

    /// <summary><c>a:sysClr</c> — §6.7.2's pinned system-colour table.</summary>
    public const string SystemColorElement = "sysClr";

    /// <summary><c>a:prstClr</c> — a preset colour name (<c>ST_PresetColorVal</c>).</summary>
    public const string PresetColorElement = "prstClr";

    /// <summary><c>a:scrgbClr</c> — three shares of linear light.</summary>
    public const string ScrgbColorElement = "scrgbClr";

    /// <summary><c>a:hslClr</c> — a hue, a saturation and a luminance.</summary>
    public const string HslColorElement = "hslClr";

    private const string ValueAttribute = "val";
    private const string TintElement = "tint";
    private const string ShadeElement = "shade";
    private const string LuminanceModulationElement = "lumMod";
    private const string LuminanceOffsetElement = "lumOff";
    private const string AlphaElement = "alpha";

    /// <summary>
    /// ECMA-376's <c>ST_SchemeColorVal</c> as FS-01 §6.7.2's twelve slots, both spellings of the
    /// first four. <c>phClr</c> is deliberately absent: it is a placeholder resolved from a style
    /// matrix this module never reads, so it addresses no slot (FS-01 <b>OPEN-41</b> (c)).
    /// </summary>
    private static readonly FrozenDictionary<string, ThemeColorSlot> SchemeSlots =
        new KeyValuePair<string, ThemeColorSlot>[]
        {
            new("dk1", ThemeColorSlot.Dark1),
            new("tx1", ThemeColorSlot.Dark1),
            new("lt1", ThemeColorSlot.Light1),
            new("bg1", ThemeColorSlot.Light1),
            new("dk2", ThemeColorSlot.Dark2),
            new("tx2", ThemeColorSlot.Dark2),
            new("lt2", ThemeColorSlot.Light2),
            new("bg2", ThemeColorSlot.Light2),
            new("accent1", ThemeColorSlot.Accent1),
            new("accent2", ThemeColorSlot.Accent2),
            new("accent3", ThemeColorSlot.Accent3),
            new("accent4", ThemeColorSlot.Accent4),
            new("accent5", ThemeColorSlot.Accent5),
            new("accent6", ThemeColorSlot.Accent6),
            new("hlink", ThemeColorSlot.Hyperlink),
            new("folHlink", ThemeColorSlot.FollowedHyperlink),
        }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The six colour choices ECMA-376's <c>EG_ColorChoice</c> admits. Three of them resolve and
    /// three do not, and both halves are here because the question this answers is "is this
    /// element a colour" — a caller that skipped the unreadable three would walk into their
    /// children looking for a colour that is not there.
    /// </summary>
    private static readonly FrozenSet<string> ColorElements = new[]
    {
        SrgbColorElement,
        SchemeColorElement,
        SystemColorElement,
        PresetColorElement,
        ScrgbColorElement,
        HslColorElement,
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Whether a DrawingML local name is one of the six colour choices.</summary>
    /// <param name="localName">The element's local name; the namespace is the caller's to check.</param>
    /// <returns>Whether the element states a colour.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is null.</exception>
    public static bool IsColorElement(string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        return ColorElements.Contains(localName);
    }

    /// <summary>
    /// Maps an <c>a:schemeClr/@val</c> to the colour-scheme slot it addresses (FS-01 §6.7.2).
    /// </summary>
    /// <param name="value">The attribute value, case-sensitive.</param>
    /// <returns>
    /// The slot, or <see langword="null"/> when the token addresses none — <c>phClr</c>, or a
    /// value outside <c>ST_SchemeColorVal</c> entirely.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public static ThemeColorSlot? SlotFor(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return SchemeSlots.TryGetValue(value, out ThemeColorSlot slot) ? slot : null;
    }

    /// <summary>
    /// Reads the colour element the reader is positioned on, leaving the reader on that element's
    /// end tag.
    /// </summary>
    /// <param name="reader">
    /// A reader positioned on one of the six <see cref="IsColorElement"/> elements. Already
    /// hardened (FS-12 §4) — nothing here creates a reader (RENDLIO005).
    /// </param>
    /// <param name="theme">
    /// The workbook's resolved theme, or <see langword="null"/> when the package holds none — in
    /// which case an <c>a:schemeClr</c> resolves to nothing and the caller applies its own context
    /// default (FS-01 §6.7 rule 5).
    /// </param>
    /// <returns>
    /// The colour, whether a transform was carried rather than applied, and whether the colour is
    /// §6.7.2's substitution for an <c>a:sysClr</c> name it does not carry.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    public static DrawingMlColor Read(XmlReader reader, ResolvedTheme? theme)
    {
        ArgumentNullException.ThrowIfNull(reader);

        (Rgba? based, bool substituted) = Base(reader, theme);
        return Transform(reader, based, substituted);
    }

    /// <summary>
    /// Reads the first colour the element the reader is positioned on contains, leaving the reader
    /// on that element's end tag.
    /// </summary>
    /// <param name="reader">
    /// A reader positioned on any DrawingML element — <c>a:solidFill</c>, <c>a:gs</c>,
    /// <c>a:fgClr</c>, a line's <c>a:ln</c>. The element itself may be the colour.
    /// </param>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <returns>
    /// The first colour in document order, or <see cref="DrawingMlColor.None"/> when the element
    /// contains none.
    /// </returns>
    /// <remarks>
    /// <b>First in document order, and the rest of the element is still consumed.</b> The wrappers
    /// this is called for hold exactly one colour in every schema that declares them
    /// (<c>CT_SolidColorFillProperties</c>, <c>CT_GradientStop</c>), so "the first" and "the only"
    /// coincide on valid markup; on markup that declares two, taking the first is the same rule
    /// <c>ThemeReader</c> applies to a <c>CT_Color</c> and for the same reason — it makes the
    /// reading a decision rather than an accident of which child the loop saw last. <b>The first
    /// colour <em>element</em></b>, at that: one that resolves to nothing is still the colour the
    /// wrapper states, and the search stops there rather than running on to a later sibling.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    public static DrawingMlColor ReadFirst(XmlReader reader, ResolvedTheme? theme)
    {
        ArgumentNullException.ThrowIfNull(reader);

        if (IsDrawingMlColor(reader))
        {
            return Read(reader, theme);
        }

        if (reader.IsEmptyElement)
        {
            return DrawingMlColor.None;
        }

        DrawingMlColor found = DrawingMlColor.None;

        // "A colour element was seen" rather than "a colour resolved": an a:prstClr IS the
        // element's colour choice, and it is the one §6.7.2 gives no reading for (OPEN-41 (c)).
        // Reading past it to a later sibling would make which colour a wrapper states depend on
        // which of them this module happens to resolve.
        bool taken = false;
        int depth = reader.Depth;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || taken || !IsDrawingMlColor(reader))
            {
                continue;
            }

            found = Read(reader, theme);
            taken = true;
        }

        return found;
    }

    private static bool IsDrawingMlColor(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.DrawingMl, StringComparison.Ordinal)
        && ColorElements.Contains(reader.LocalName);

    /// <summary>
    /// The colour before its transforms: §6.7.2's three readable choices, and nothing for the
    /// three it does not name — with whether the colour returned is the section's substitution
    /// for a name it does not carry rather than the colour the file states.
    /// </summary>
    private static (Rgba? Color, bool Substituted) Base(XmlReader reader, ResolvedTheme? theme)
    {
        string value = reader.GetAttribute(ValueAttribute) ?? string.Empty;

        return reader.LocalName switch
        {
            // A slot the theme leaves unset resolves to nothing, which is §6.7 rule 5's context
            // default at the caller rather than a guess here.
            SchemeColorElement => (SlotFor(value) is { } slot ? theme?.Color(slot) : null, false),

            // @val decides and @lastClr is ignored, even when present and disagreeing (FS-01
            // OPEN-6, resolved). A name outside §6.7.2's fourteen takes that section's own
            // substitution — 000000, which it calls "a reported deviation, never a silent one" —
            // and the *reported* half is what this arm carries: §6.7.2 pins the W2002 for a theme
            // slot, where ThemeReader raises it, and states nothing for one out here, where no
            // code of this module's reaches the file. So the substitution rides the flag to
            // whoever paints it rather than passing for the colour the file stated (OPEN-41 (d)).
            SystemColorElement => ThemeColors.TryGetSystemColor(value, out Rgba system)
                ? (system, false)
                : (system, true),

            _ => (Literal(reader), false),
        };
    }

    /// <summary>
    /// The colour an element states by itself, whatever the theme is: <c>a:srgbClr</c>,
    /// <c>a:scrgbClr</c>, <c>a:hslClr</c> or <c>a:prstClr</c>, before its transforms.
    /// </summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The colour, or <see langword="null"/> for a value outside the element's own type.</returns>
    /// <remarks>
    /// Read out of Excel's own PDF (FS-01 §6.7.2): shares of light go through the sRGB curve, and the
    /// 187 preset names are the web's colours, with <c>dk</c>, <c>lt</c> and <c>med</c> short for
    /// <c>dark</c>, <c>light</c> and <c>medium</c>.
    /// </remarks>
    internal static Rgba? Literal(XmlReader reader)
    {
        string value = reader.GetAttribute(ValueAttribute) ?? string.Empty;
        return reader.LocalName switch
        {
            SrgbColorElement => Rgba.TryParseRgb(value, out Rgba literal) ? literal : null,
            ScrgbColorElement => Percentage(reader.GetAttribute("r")) is { } red
                && Percentage(reader.GetAttribute("g")) is { } green
                && Percentage(reader.GetAttribute("b")) is { } blue
                    ? DrawingMlColorTransforms.FromLinearLight(red, green, blue)
                    : null,
            HslColorElement => Percentage(reader.GetAttribute("hue")) is { } hue
                && Percentage(reader.GetAttribute("sat")) is { } saturation
                && Percentage(reader.GetAttribute("lum")) is { } luminance
                    ? DrawingMlColorTransforms.FromHsl(hue, saturation, luminance)
                    : null,
            PresetColorElement => Preset(value),
            _ => null,
        };
    }

    private static Rgba? Preset(string name)
    {
        string whole = name.Replace("rey", "ray", StringComparison.Ordinal);
        foreach ((string shortened, string full) in (ReadOnlySpan<(string, string)>)[("dk", "dark"), ("lt", "light"), ("med", "medium")])
        {
            if (whole.Length > shortened.Length
                && whole.StartsWith(shortened, StringComparison.Ordinal)
                && char.IsAsciiLetterUpper(whole[shortened.Length]))
            {
                whole = string.Concat(full, whole.AsSpan(shortened.Length));
                break;
            }
        }

        // The framework's named colours are the web's; the names of the desktop's parts are its own.
        var known = System.Drawing.Color.FromName(whole);
        return known is { IsKnownColor: true, IsSystemColor: false, A: byte.MaxValue }
            ? Rgba.FromRgb(known.R, known.G, known.B)
            : null;
    }

    /// <summary>
    /// Applies the child transforms in <b>document order</b>, leaving the reader on the colour
    /// element's end tag.
    /// </summary>
    /// <remarks>
    /// §6.7 states a formula per transform and no composition order for a colour carrying several
    /// (FS-01 <b>OPEN-41</b> (b)); document order is the only order the file itself offers, so it
    /// is the order used. <c>a:lumMod</c> and <c>a:lumOff</c> are one transform rather than two —
    /// §6.7.2 writes them as the single <c>L' = L·mod + off</c> — so they are applied together, at
    /// the position of whichever of the two comes first.
    /// </remarks>
    private static DrawingMlColor Transform(XmlReader reader, Rgba? based, bool substituted)
    {
        if (reader.IsEmptyElement)
        {
            return new DrawingMlColor(based, false, substituted);
        }

        Rgba? color = based;
        bool unapplied = false;
        int depth = reader.Depth;

        // The luminance pair, held until the element that closes it or until the colour ends: both
        // halves feed one formula, and applying lumMod alone and then lumOff alone would run
        // §6.7.2's HSL round trip twice over an intermediate colour the section never names.
        int? luminanceModulation = null;
        int? luminanceOffset = null;
        bool luminancePending = false;
        byte alpha = 0xFF;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1)
            {
                continue;
            }

            if (!string.Equals(reader.NamespaceURI, OoxmlNamespaces.DrawingMl, StringComparison.Ordinal))
            {
                continue;
            }

            string name = reader.LocalName;
            int? percentage = Percentage(reader.GetAttribute(ValueAttribute));

            switch (name)
            {
                case LuminanceModulationElement:
                case LuminanceOffsetElement:
                    if (percentage is null)
                    {
                        // A @val outside ST_Percentage states no factor. The element is still a
                        // transform the file asked for and this module did not apply.
                        unapplied = true;
                        break;
                    }

                    if (string.Equals(name, LuminanceModulationElement, StringComparison.Ordinal))
                    {
                        luminanceModulation = percentage;
                    }
                    else
                    {
                        luminanceOffset = percentage;
                    }

                    luminancePending = true;
                    break;

                case TintElement:
                case ShadeElement:
                    (color, luminanceModulation, luminanceOffset, luminancePending) =
                        (Luminance(color, luminanceModulation, luminanceOffset, luminancePending), null, null, false);

                    if (percentage is null or < 0 or > DrawingMlColorTransforms.PercentageScale)
                    {
                        // Outside ST_PositiveFixedPercentage, which is the domain the helper
                        // throws on. Carried rather than clamped: a clamp would paint a colour the
                        // file did not ask for and say nothing.
                        unapplied = true;
                        break;
                    }

                    color = color is { } value
                        ? string.Equals(name, TintElement, StringComparison.Ordinal)
                            ? DrawingMlColorTransforms.Tint(value, percentage.Value)
                            : DrawingMlColorTransforms.Shade(value, percentage.Value)
                        : color;
                    break;

                // The share of the paint that is there: it changes no channel and composes with nothing, so
                // it is kept aside and put on the finished colour.
                case AlphaElement when percentage is >= 0 and <= DrawingMlColorTransforms.PercentageScale:
                    alpha = (byte)Math.Round(255.0 * percentage.Value / DrawingMlColorTransforms.PercentageScale, MidpointRounding.AwayFromZero);
                    break;

                default:
                    // a:satMod — named by §6.7 with no formula — an a:alpha that is no share, and every
                    // transform element §6.7 does not name at all. Carried on the flag, never applied and
                    // never silently dropped (FS-01 OPEN-41 (a)).
                    unapplied = true;
                    break;
            }
        }

        color = Luminance(color, luminanceModulation, luminanceOffset, luminancePending);

        // A colour that resolved to nothing has nothing for a transform to have been unapplied to,
        // and a caller reaching for either flag on an absent colour would be reading a claim about
        // a colour that is not there.
        return color is { } resolved
            ? new DrawingMlColor(new Rgba((resolved.Value & 0xFFFF_FF00u) | alpha), unapplied, substituted)
            : DrawingMlColor.None;
    }

    private static Rgba? Luminance(Rgba? color, int? modulation, int? offset, bool pending) =>
        pending && color is { } value
            ? DrawingMlColorTransforms.LuminanceModulation(value, modulation, offset)
            : color;

    /// <summary>
    /// A <c>ST_Percentage</c> attribute in thousandths of a percent, or <see langword="null"/>
    /// when the value is outside the type's lexical space.
    /// </summary>
    /// <remarks>
    /// Integer-only and invariant, the reading <c>XmlAttributes.ReadIndex</c> takes: ECMA-376's
    /// transitional <c>ST_Percentage</c> is an integer, and reading <c>40%</c> — the strict
    /// spelling — as a number here would make the same file resolve differently in the two
    /// dialects FS-01 §2.3 keeps apart.
    /// </remarks>
    private static int? Percentage(string? value) =>
        value is not null
        && int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int percentage)
            ? percentage
            : null;
}
