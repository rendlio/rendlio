using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads one SpreadsheetML <c>color</c> element and reports what resolving it cost — the single
/// call site every colour in a workbook goes through (FS-01 §6.7).
/// </summary>
/// <remarks>
/// <para>The arithmetic is <see cref="ColorResolver"/>'s, in <c>Rendlio.Model</c>, which is below
/// this assembly and cannot see FS-01's warning table. So the resolver returns what it had to
/// substitute and this type turns that into report entries <em>where the markup was read</em> —
/// which is what makes FS-00 §3's "no silent approximation" a property of the code rather than a
/// habit. Every deviation the resolver can return is mapped below; there is no default arm that
/// swallows one.</para>
/// <para>Every colour element in the format goes through here: <c>font/color</c>,
/// <c>patternFill/fgColor</c> and <c>bgColor</c>, <c>gradientFill/stop/color</c>, each
/// <c>border</c> side's <c>color</c>, the <c>dxf</c> variants of all of those, and a rich run's
/// <c>rPr/color</c> (§5). The caller supplies the element's schema path for the W2002/W2010
/// message and the location for the report entry.</para>
/// </remarks>
public static class ColorReader
{
    /// <summary>
    /// The deviation wording for <c>F-STY-colors-theme</c>. One sentence for every cause, because
    /// <see cref="ReportBuilder.Add"/> keeps the first non-null detail for an aggregate and a
    /// per-occurrence wording would make which one survives depend on read order.
    /// </summary>
    internal const string ThemeColorSubstituted =
        "A theme colour did not resolve as written: an unknown a:sysClr name, an unknown @theme index, a colour "
        + "the workbook's theme does not declare, or a @tint outside [-1, 1]. A substitute is used. The warning "
        + "beside this entry names the element.";

    /// <summary>The deviation wording for <c>F-STY-colors-indexed</c>, for the same reason.</summary>
    internal const string IndexedColorSubstituted =
        "An indexed colour did not resolve as written: an @indexed value that names no colour, or one that is not an "
        + "index at all. The default colour of its place is used. The warning beside this entry names the value.";

    /// <summary>
    /// The deviations that reached the <em>resolved colour</em> — the ones FS-01 §7 calls "rendered
    /// inexactly" and therefore the ones that make a feature occurrence <c>approximated</c>.
    /// </summary>
    /// <remarks>
    /// <para>Every member of <see cref="ColorDeviations"/> is here except
    /// <see cref="ColorDeviations.MalformedAuto"/>, and that exception is the whole point of the
    /// set: a malformed <c>@auto</c> is read as the schema default (OPEN-19), the ladder carries on,
    /// and the colour that comes out is the one the file asked for. <see cref="ColorDeviations.MalformedTint"/>
    /// <em>is</em> here even though it likewise leaves the ladder standing, because there the colour
    /// genuinely renders untinted.</para>
    /// <para>The partition is pinned by
    /// <c>ColorReaderTests.Every_deviation_is_classified_as_substituting_or_not</c>, so a deviation
    /// added later cannot land in neither bucket and quietly take the wrong status.</para>
    /// </remarks>
    internal const ColorDeviations Substituted = ColorDeviations.MalformedRgb
        | ColorDeviations.UnreadableThemeIndex
        | ColorDeviations.ThemeSlotUnavailable
        | ColorDeviations.MalformedTint
        | ColorDeviations.UnreadableIndexedValue
        | ColorDeviations.IndexedOutOfPalette;

    /// <summary>
    /// Lifts FS-01 §6.7's five attributes off the element the reader is positioned on.
    /// </summary>
    /// <param name="reader">A reader positioned on a <c>color</c>, <c>fgColor</c> or <c>bgColor</c> element.</param>
    /// <returns>The attributes, each <see langword="null"/> when absent.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    /// <remarks>
    /// All five are unqualified in SpreadsheetML, so they are read by local name with no namespace.
    /// </remarks>
    public static ColorAttributes Attributes(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return new ColorAttributes(
            reader.GetAttribute("auto"),
            reader.GetAttribute("rgb"),
            reader.GetAttribute("theme"),
            reader.GetAttribute("tint"),
            reader.GetAttribute("indexed"));
    }

    /// <summary>How a font's colour is written, for what FS-01 §6.9 compares.</summary>
    /// <param name="attributes">The <c>color</c> element's attributes.</param>
    /// <returns>The kind.</returns>
    internal static FontColorKind KindOf(ColorAttributes attributes) => attributes switch
    {
        { Auto: "1" or "true" } or { Rgb: null, Theme: null, Indexed: null } => FontColorKind.Automatic,
        { Rgb: null, Theme: null, Indexed: "64" } => FontColorKind.SystemText,
        { Rgb: null, Theme: null } => FontColorKind.Indexed,
        { Rgb: null, Theme: "1", Tint: null or "0" } => FontColorKind.ThemeText,
        { Rgb: null } => FontColorKind.Theme,
        _ => FontColorKind.Stated,
    };

    /// <summary>
    /// Whether a colour is the system's background, index 65 of the palette, which Excel prints otherwise than any other
    /// white when a line has it (FS-03 §9.1).
    /// </summary>
    /// <param name="attributes">The <c>color</c> element's attributes.</param>
    /// <returns><see langword="true"/> where FS-01 §6.7's rule 4 decides and the index is 65.</returns>
    internal static bool IsSystemBackground(ColorAttributes attributes) =>
        attributes is { Auto: not ("1" or "true"), Rgb: null, Theme: null, Indexed: "65" };

    /// <summary>
    /// Resolves a colour element and records every substitution it took (FS-01 §6.7).
    /// </summary>
    /// <param name="attributes">
    /// The element's attributes, or <see cref="ColorAttributes.None"/> when the element is absent —
    /// which resolves to the context default, §6.5's rule for an omitted <c>fgColor</c>/<c>bgColor</c>.
    /// </param>
    /// <param name="context">Which default applies when the ladder resolves to nothing.</param>
    /// <param name="theme">The workbook's theme, or <see langword="null"/> when the caller has none.</param>
    /// <param name="palette">The workbook's legacy palette (<see cref="IndexedPalette.Default"/> when unoverridden).</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="element">
    /// The element's schema path for the W2002/W2010 message — <c>rPr/color</c>,
    /// <c>patternFill/bgColor</c>, <c>fonts/font[3]/color</c>. FS-09 §5 forbids quoting the
    /// offending markup, so this names the place and never the value. A caller whose
    /// <paramref name="location"/> cannot separate two occurrences must make the path do it: a
    /// style record has no sheet, row or cell, so <see cref="StyleTableReader"/> indexes the record
    /// the way it indexes a palette entry, while a rich run and a CF rule each pass a location of
    /// their own.
    /// </param>
    /// <param name="location">
    /// Where the element was, for the report entry. A style record has no sheet or cell, so a caller
    /// reading <c>styles.xml</c> carries the part name in <c>objectId</c> — the spelling FS-01
    /// OPEN-12 records and <see cref="WorkbookReader"/> already uses.
    /// </param>
    /// <returns>The opaque resolved colour.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    public static Rgba Read(
        ColorAttributes attributes,
        ColorContext context,
        ResolvedTheme? theme,
        IndexedPalette palette,
        ReportBuilder report,
        string element,
        ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(location);

        ResolvedColor resolved = ColorResolver.Resolve(attributes, context, theme, palette);
        if (!resolved.IsFaithful)
        {
            ReportDeviations(attributes, resolved.Deviations, report, element, location);
        }

        // Rules 1, 2 and 5 belong to neither colour feature: an @auto flag, a literal @rgb and an
        // absent colour are not the palette or the theme, and recording them under either would
        // inflate a count the compat report publishes.
        //
        // The two Add calls are spelled out rather than routed through one helper because analyzer
        // RENDLIO003 requires the feature id at the call site to be a generated Features.* member —
        // passing it through a string parameter is exactly the indirection the rule exists to
        // refuse (FS-00 §9).
        //
        // The status turns on Substituted and NOT on IsFaithful. §7's status policy demotes an
        // occurrence for being "rendered inexactly", and a malformed @auto beside a clean @indexed
        // or @theme renders exactly: OPEN-19's reading takes the schema default (false), the ladder
        // carries on, and the colour is the one the file asked for. Demoting it would also attach
        // one of the details below, which would then say a colour "did not resolve as written" when
        // it did — a false sentence in the compat report, which FS-09 makes a product defect rather
        // than a cosmetic one. The malformed @auto is still reported, by its own W2010, which names
        // the attribute that was actually wrong.
        bool substituted = (resolved.Deviations & Substituted) != ColorDeviations.None;
        FeatureStatus status = substituted ? FeatureStatus.Approximated : FeatureStatus.Rendered;
        switch (resolved.Rule)
        {
            case ColorRule.Theme:
                report.Add(
                    Features.F_STY_ColorsTheme,
                    status,
                    location,
                    substituted ? ThemeColorSubstituted : null);
                break;

            case ColorRule.Indexed:
                report.Add(
                    Features.F_STY_ColorsIndexed,
                    status,
                    location,
                    substituted ? IndexedColorSubstituted : null);
                break;

            default:
                break;
        }

        return resolved.Color;
    }

    private static void ReportDeviations(
        ColorAttributes attributes,
        ColorDeviations deviations,
        ReportBuilder report,
        string element,
        ReportLocation location)
    {
        // W2010, FS-01 OPEN-19's reading: a value outside an attribute's declared set is reported
        // and the schema default used. The two attributes below leave the rest of the ladder
        // standing, so they are additive rather than terminal — which is why they are flags and
        // why both can fire alongside a W2002.
        if (deviations.HasFlag(ColorDeviations.MalformedAuto))
        {
            UnknownEnumValue(report, attributes.Auto, element + "/@auto", location);
        }

        if (deviations.HasFlag(ColorDeviations.MalformedTint))
        {
            UnknownEnumValue(report, attributes.Tint, element + "/@tint", location);
        }

        // W2005 — §6.7.1 names this one itself: "Index out of 0-65 → W2005 + context default."
        if (deviations.HasFlag(ColorDeviations.IndexedOutOfPalette))
        {
            report.Warn(
                ParseWarnings.IndexedColourOutOfPalette,
                WarningSeverity.Warn,
                [attributes.Indexed],
                location);
        }

        // W2002 — the four terminal deviations. At most one can be set: each of them ends the
        // ladder, so the substitution they report is one substitution and one warning.
        const ColorDeviations invalid = ColorDeviations.MalformedRgb
            | ColorDeviations.UnreadableThemeIndex
            | ColorDeviations.ThemeSlotUnavailable
            | ColorDeviations.UnreadableIndexedValue;

        if ((deviations & invalid) != ColorDeviations.None)
        {
            report.Warn(ParseWarnings.InvalidColour, WarningSeverity.Warn, [element], location);
        }
    }

    private static void UnknownEnumValue(
        ReportBuilder report,
        string? value,
        string attribute,
        ReportLocation location) =>
        report.Warn(
            ParseWarnings.UnknownEnumValue,
            WarningSeverity.Warn,
            [value, attribute],
            location);
}
