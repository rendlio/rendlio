using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// One cell's font as the layout stage asks FS-06 for it: the request FS-01 §6 produced, the size in
/// points, the colour the text takes when FS-02 §14 states none, and the record's own
/// <c>vertAlign</c>.
/// </summary>
/// <remarks>
/// <see cref="Color"/> is the font record's and may be absent: FS-01 §6.7 rule 1's <c>FF000000</c>
/// default "is the consumer's to apply" (FS-01's own words in its Open-decisions table), and
/// <see cref="CellFonts.TextRgba"/> is that consumer, so the default is applied in one place beside
/// the FS-02 override that outranks both.
/// </remarks>
/// <param name="Key">The family and style the run asks FS-06 §1 for.</param>
/// <param name="SizePt">The em size, in points; finite and above zero.</param>
/// <param name="Color">The record's colour as FS-01 §6.7 resolved it, or <see langword="null"/> when it wrote none.</param>
/// <param name="VertAlign">The record's <c>vertAlign</c> (FS-01 §6.4), which FS-06 §7 acts on.</param>
internal sealed record CellFont(FontKey Key, double SizePt, Rgba? Color, VertAlignKind VertAlign);

/// <summary>
/// Turns FS-01's font records and rich-run properties into what FS-06 shapes with — <see cref="FontKey"/>,
/// size, colour — and reads FS-06 §5's metrics for the faces the cells resolve to, once per face.
/// </summary>
/// <remarks>
/// <para>
/// <b>A record that states no face or no size takes the Normal style's.</b> FS-01 §6.4 stores the
/// request verbatim and states absent members as absent — "no typeface, no size, no colour" — and its
/// Open-decisions table records ("what 'default font' is") that neither is invented at the model,
/// naming physical resolution as the text module's question. FS-06 §1 resolves a family and refuses
/// an empty one, so the question lands here, with the cell that has to be drawn. The reading taken
/// is the one FS-01 §6.1 itself points at: the workbook's default font is the Normal cell style's,
/// so a record with no <c>name</c> takes the Normal record's family and, failing that, the family
/// the host resolved the Normal face for (FS-03 §2.1's input); a record with no <c>sz</c> takes the
/// Normal record's size and, failing that, the Normal size the host stated. Both fallbacks reach a
/// value the host has already committed to for the same workbook, so no face or size is invented
/// here that the run was not already drawing with.
/// </para>
/// <para>
/// <b>Rich runs override the cell font member by member</b> (FS-01 §5: "every member nullable =
/// inherit from the cell font"). A run's <c>rFont</c>, <c>b</c>, <c>i</c> and <c>sz</c> replace
/// the corresponding halves of the key and the size; its <c>color</c> replaces the font colour
/// beneath FS-02 §14's override; its <c>vertAlign</c> replaces the record's. Underline and strike
/// are not read here — FS-06 §8 draws them from what the shaper hands back, and the sibling that
/// owns decorations reads them at that seam.
/// </para>
/// <para>
/// <b>Metrics are read once per <c>IrFontId</c>.</b> <see cref="FontMeasurement.ReadMetrics"/>
/// parses a face's tables on every call, and §8.3 needs the ascent and line height of every cell's
/// font; the memo here is keyed the way <c>TextShaper</c> keys its own, on the resolver's dense id,
/// so two requests that resolved to one face read it once.
/// </para>
/// <para>
/// Not thread-safe, and not shared: one instance per conversion, used by the single-threaded layout
/// walk. Pure otherwise — no clock, no culture, no randomness.
/// </para>
/// </remarks>
internal sealed class CellFonts
{
    private readonly StyleTable _styles;
    private readonly FontResolver _fonts;
    private readonly string _normalFamily;
    private readonly double _normalSizePt;
    private readonly Dictionary<int, FontMetrics> _metrics = [];

    /// <summary>Binds the resolution to one workbook's styles and one conversion's resolver.</summary>
    /// <param name="styles">The workbook's style table.</param>
    /// <param name="fonts">The conversion's FS-06 §1 resolver.</param>
    /// <param name="normalFace">The Normal style's resolved face, as the host handed it to FS-03 §2.1.</param>
    /// <param name="normalSizePt">The Normal font record's size, as the host stated it.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="normalSizePt"/> is not finite and above zero.</exception>
    internal CellFonts(StyleTable styles, FontResolver fonts, ResolvedFont normalFace, double normalSizePt)
    {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(normalFace);
        if (!double.IsFinite(normalSizePt) || normalSizePt <= 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(normalSizePt), normalSizePt, "The Normal font size must be a finite number of points above zero.");
        }

        _styles = styles;
        _fonts = fonts;

        // The Normal record's own statements first, the host's resolution of it second: FS-01 §6.1
        // names the Normal cell style as the workbook default font, and the host's NormalFace is that
        // style already resolved, so the two agree wherever the record states a value.
        FontRecord normal = styles.ResolveFont(styles.DefaultFontId);
        _normalFamily = NonBlank(normal.Name) ?? normalFace.Requested.Family;
        _normalSizePt = Size(normal.SizePt) ?? normalSizePt;
    }

    /// <summary>The cell font an <c>xf</c>'s <c>@fontId</c> names.</summary>
    /// <param name="fontId">The id, as <see cref="CellFormat.FontId"/> carries it.</param>
    /// <returns>The font.</returns>
    /// <remarks>
    /// An id that addresses no record resolves to <see cref="FontRecord.Default"/> — the reading
    /// <see cref="StyleTable.TryResolveFont"/> takes and FS-01's Open-decisions table records for the
    /// shape. FS-01 assigns the case no warning code and FS-03's table has none either, so nothing
    /// is reported here and nothing may be invented (CONTRIBUTING.md's warning-codes rule); a code for it
    /// is an FS change, on the disposition FS-03 OPEN-17 takes for its own silences.
    /// </remarks>
    internal CellFont Of(int fontId)
    {
        _styles.TryResolveFont(fontId, out FontRecord record);
        return new CellFont(
            new FontKey(NonBlank(record.Name) ?? _normalFamily, record.Bold, record.Italic),
            Size(record.SizePt) ?? _normalSizePt,
            record.Color,
            record.VertAlign);
    }

    /// <summary>One styled run for FS-06 §6: the cell font with a rich run's overrides applied.</summary>
    /// <param name="text">The run's text, as stored.</param>
    /// <param name="font">The cell font.</param>
    /// <param name="colorOverride">FS-02 §14's section colour, or <see langword="null"/>.</param>
    /// <param name="props">The rich run's properties, or <see langword="null"/> for a plain run.</param>
    /// <returns>The run.</returns>
    internal static StyledRun Run(string text, CellFont font, uint? colorOverride, RunProperties? props)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);

        if (props is null)
        {
            return new StyledRun(text, font.Key, font.SizePt, TextRgba(font, colorOverride, null), font.VertAlign);
        }

        var key = new FontKey(
            NonBlank(props.FontName) ?? font.Key.Family,
            props.Bold ?? font.Key.Bold,
            props.Italic ?? font.Key.Italic);

        return new StyledRun(
            text,
            key,
            Size(props.SizePt) ?? font.SizePt,
            TextRgba(font, colorOverride, props.Color),
            props.VertAlign ?? font.VertAlign);
    }

    /// <summary>
    /// The colour a run's glyphs take: FS-02 §14's override over the whole cell, else the run's own,
    /// else the font record's, else FS-01 §6.7 rule 1's <c>FF000000</c>.
    /// </summary>
    /// <param name="font">The cell font.</param>
    /// <param name="colorOverride">FS-02 §14's section colour, or <see langword="null"/>.</param>
    /// <param name="runColor">The rich run's colour, or <see langword="null"/>.</param>
    /// <returns>The colour as <c>0xRRGGBBAA</c> (FS-08 §4).</returns>
    /// <remarks>
    /// FS-02 §1: "layout writes <c>TextRun.rgba = ColorOverride ?? fontColor</c>", and §14 makes the
    /// override cover "the whole cell text" — so it outranks a rich run's own colour too, which is
    /// what puts it first. Black is FS-01 §6.7 rule 1's default and is applied here because FS-01
    /// keeps a record that wrote no <c>color</c> distinct from one that wrote an automatic one, and
    /// says the default is the consumer's to apply.
    /// </remarks>
    internal static uint TextRgba(CellFont font, uint? colorOverride, Rgba? runColor)
    {
        ArgumentNullException.ThrowIfNull(font);
        return colorOverride ?? (runColor ?? font.Color ?? Rgba.Black).Value;
    }

    /// <summary>The face FS-06 §1 resolves a key to, memoised by the resolver.</summary>
    /// <param name="key">The request.</param>
    /// <param name="location">The cell, for FS-06 §1's first-resolution reporting.</param>
    /// <returns>The face.</returns>
    internal ResolvedFont Resolve(FontKey key, ReportLocation location) => _fonts.Resolve(key, location);

    /// <summary>FS-06 §5's metrics of a face, read once per <c>IrFontId</c>.</summary>
    /// <param name="face">The face.</param>
    /// <returns>Its metrics, as em ratios.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    internal FontMetrics MetricsOf(ResolvedFont face)
    {
        ArgumentNullException.ThrowIfNull(face);

        if (!_metrics.TryGetValue(face.IrFontId, out FontMetrics? metrics))
        {
            metrics = FontMeasurement.ReadMetrics(face);
            _metrics.Add(face.IrFontId, metrics);
        }

        return metrics;
    }

    /// <summary>A stated family, or <see langword="null"/> for one FS-06 §1 would refuse as empty.</summary>
    /// <param name="family">The record's or run's <c>name</c>.</param>
    /// <returns>The family, or <see langword="null"/>.</returns>
    /// <remarks>
    /// Internal rather than private because <see cref="NormalFont"/> asks the same question of the
    /// Normal record for the host that composes <see cref="LayoutInputs"/>, and the whole point of
    /// that type is that the host does not spell this test a second time.
    /// </remarks>
    internal static string? NonBlank(string? family) => string.IsNullOrWhiteSpace(family) ? null : family;

    /// <summary>A stated size, or <see langword="null"/> for one FS-06 §6 would refuse as not a size.</summary>
    /// <remarks>
    /// FS-01 §6.4 already drops a <c>sz</c> that is not a positive finite number (W2010) and stores
    /// none, so this guard is reached only by a <see cref="FontRecord"/> a caller built by hand — but
    /// <c>Rendlio.Model</c> is public API and one can be built, and the shaper's refusal would
    /// otherwise name a run rather than the record that produced it.
    /// </remarks>
    /// <param name="sizePt">The record's or run's <c>sz</c>.</param>
    /// <returns>The size in points, or <see langword="null"/>.</returns>
    internal static double? Size(double? sizePt) =>
        sizePt is double size && double.IsFinite(size) && size > 0.0 ? size : null;
}
