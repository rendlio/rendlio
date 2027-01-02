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
/// <param name="Underline">The record's <c>u</c> (FS-01 §6.4), which FS-06 §8 draws from.</param>
/// <param name="Strike">The record's <c>strike</c> (FS-01 §6.4), which FS-06 §8 draws from.</param>
/// <remarks>
/// <see cref="Underline"/> and <see cref="Strike"/> are carried beside the shaping members rather
/// than folded into <see cref="Key"/>: FS-06 §6 places glyphs and needs neither, and §8 is a second
/// stage over what §6 handed back (<see cref="RunDecoration"/>). Putting them in the key would also
/// make an underlined and a plain run of one face two faces to FS-06 §1's resolver.
/// </remarks>
internal sealed record CellFont(
    FontKey Key,
    double SizePt,
    Rgba? Color,
    VertAlignKind VertAlign,
    UnderlineKind Underline,
    bool Strike);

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
/// beneath FS-02 §14's override; its <c>vertAlign</c> replaces the record's; its <c>u</c> and
/// <c>strike</c> replace the record's pair, which is what <see cref="Decoration"/> answers with. The
/// pair travels beside the <see cref="StyledRun"/> rather than inside it, because FS-06 §6 places
/// glyphs without reading either and §8 is a second stage over its output — so <see cref="Run"/>
/// and <see cref="Decoration"/> are two answers about one run, built from one set of overrides and
/// index-aligned by their caller.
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
    private readonly Dictionary<int, GlyphOutlineSource> _outlines = [];
    private readonly Dictionary<FontKey, ExcelFont> _excel = [];
    private readonly PrintedGrid _printed;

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

        // The record's own statements first, the host's resolution of it second: the host's NormalFace is
        // that record already resolved, so the two agree wherever it states a value.
        FontRecord normal = styles.ResolveFont(StyleTable.DefaultFontId);
        _normalFamily = NonBlank(normal.Name) ?? normalFace.Requested.Family;
        _normalSizePt = Size(normal.SizePt) ?? normalSizePt;
        _printed = PrintedGrid.For(normalFace, normalSizePt);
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
            record.VertAlign,
            record.Underline,
            record.Strike);
    }

    /// <summary>The workbook's own font (<see cref="StyleTable.DefaultFontId"/>), as a cell font.</summary>
    /// <remarks>
    /// FS-03 §8.4's indent unit is measured on this font and not on the cell's — the OPEN-2 rig run
    /// of 2026-11-28 held the cell font fixed and varied only the <c>Normal</c> style, and the unit
    /// moved with it (the unpublished oracle-probe record <c>FS-03-open-2-3-4-5</c> §2.2). It is
    /// the same font §2.1's MDW is measured on.
    /// </remarks>
    internal CellFont Normal => Of(StyleTable.DefaultFontId);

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
            return new StyledRun(text, font.Key, font.SizePt, TextRgba(font, colorOverride, null), font.VertAlign) { Underline = font.Underline };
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
            props.VertAlign ?? font.VertAlign)
        {
            Underline = props.Underline ?? font.Underline,
        };
    }

    /// <summary>
    /// What FS-06 §8 is to draw over one run: the cell font's <c>u</c> and <c>strike</c> with a rich
    /// run's overrides applied — the decoration half of <see cref="Run"/>, for the same run.
    /// </summary>
    /// <param name="font">The cell font.</param>
    /// <param name="props">The rich run's properties, or <see langword="null"/> for a plain run.</param>
    /// <returns>What the run asks for.</returns>
    /// <remarks>
    /// <para>
    /// FS-01 §5's inheritance, member by member and in the same shape <see cref="Run"/> applies it
    /// to the family, the size, the colour and the <c>vertAlign</c>: a <see cref="RunProperties"/>
    /// states each member nullably and a stated one replaces the cell font's. So a rich run that
    /// writes <c>u="none"</c> inside an underlined cell font draws no rule — <see cref="UnderlineKind.None"/>
    /// is "definitely not underlined" and a null is "inherit" (<c>FontEnums.cs</c>) — while a run
    /// that writes no <c>u</c> at all takes the cell's.
    /// </para>
    /// <para>
    /// <b>An accounting underline belongs to the cell and not to a run</b> (measured): Excel draws nothing for a run that
    /// asks for one, and the cell font's goes across the cell whatever its runs say, but not under a run that is
    /// underlined in its own way.
    /// </para>
    /// <para>
    /// <b>Split from <see cref="Run"/> rather than returned beside it</b>, because the two answers
    /// have different lifetimes: FS-02 §17's replacements build runs the cell font alone styles (a
    /// <c>#</c> repeat, a fill's copies) and FS-02 §12 rule 3 re-applies the rich runs only for the
    /// display that is exactly their concatenation. Both callers ask this the same way, with the
    /// <see cref="RunProperties"/> they gave <see cref="Run"/> or with none.
    /// </para>
    /// <para>
    /// FS-02 §14's colour override is deliberately absent: it moves the glyphs' colour and §8 takes
    /// its rects' rgba from the op the shaper emitted, so the override reaches the rules through the
    /// run rather than through this.
    /// </para>
    /// </remarks>
    internal static RunDecoration Decoration(CellFont font, RunProperties? props)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (props is null)
        {
            return new RunDecoration(font.Underline, font.Strike);
        }

        UnderlineKind asked = props.Underline ?? font.Underline;
        return new RunDecoration(
            asked is UnderlineKind.Single or UnderlineKind.Double ? asked
                : font.Underline is UnderlineKind.SingleAccounting or UnderlineKind.DoubleAccounting ? font.Underline
                : UnderlineKind.None,
            props.Strike ?? font.Strike);
    }

    /// <summary>§8.3: where a bottom-aligned line of a font stands in a row that holds nothing deeper but the grid font.</summary>
    /// <param name="font">The font.</param>
    /// <returns>The height above the foot of the row, in points.</returns>
    internal double BaselinePt(CellFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        return _printed.BaselinePt(Math.Max(ExcelFonts.Of(font.Key).Line(font.SizePt, font.VertAlign, font.Underline).DescentPx, _printed.DisplayDescentPx));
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

    /// <summary>The face behind an <c>IrTextOp.FontId</c> — FS-06 §1's <c>FontResolver.GetFace</c>.</summary>
    /// <param name="irFontId">The id the shaper wrote into the op.</param>
    /// <returns>The face.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No face carries that id yet.</exception>
    /// <remarks>
    /// For a report that has to name the face a run was drawn in — FS-19 §7.5's turned body whose
    /// face has no outline records <c>unsupported</c> "with a detail naming the face".
    /// </remarks>
    internal ResolvedFont FaceOf(int irFontId) => _fonts.GetFace(irFontId);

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

    /// <summary>The font as Excel measures it (<see cref="ExcelFonts.Of(ResolvedFont)"/>), read once per request.</summary>
    /// <param name="face">The face, with the request it was resolved for.</param>
    /// <returns>Its measures.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    internal ExcelFont ExcelOf(ResolvedFont face)
    {
        ArgumentNullException.ThrowIfNull(face);

        if (!_excel.TryGetValue(face.Requested, out ExcelFont? font))
        {
            font = ExcelFonts.Of(face);
            _excel.Add(face.Requested, font);
        }

        return font;
    }

    /// <summary>
    /// FS-06 §13's outline service for the face behind an <c>IrTextOp.FontId</c>, opened once per
    /// <c>IrFontId</c> — §8.6 step 5's producer.
    /// </summary>
    /// <param name="irFontId">The id the shaper wrote into the op.</param>
    /// <returns>The service. Every face has outlines: FS-06 §1 resolves to no other.</returns>
    /// <remarks>
    /// <para>
    /// <b>Memoised for the same reason <see cref="MetricsOf"/> is</b>, and it matters more here:
    /// opening a source parses the face's directory and the whole of its <c>loca</c> index, and an
    /// angled cell asks per <em>run</em>. <see cref="GlyphOutlineSource"/>'s own remarks say to hold
    /// one per font id rather than one per glyph, and this is that holding — keyed on the resolver's
    /// dense id, so two requests that resolved to one face open it once.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">No face carries that id yet.</exception>
    /// <exception cref="InvalidOperationException">
    /// The face has no outlines, which FS-06 §1 refuses at the door: a wiring fault and not a font's.
    /// </exception>
    internal GlyphOutlineSource OutlinesOf(int irFontId)
    {
        if (_outlines.TryGetValue(irFontId, out GlyphOutlineSource? cached))
        {
            return cached;
        }

        ResolvedFont face = _fonts.GetFace(irFontId);
        if (!GlyphOutlineSource.TryOpen(face, out GlyphOutlineSource? outlines))
        {
            throw new InvalidOperationException(
                $"The face '{face.UsedFamily}' carries no glyph outlines, and FS-06 §1 resolves to no such face.");
        }

        _outlines.Add(irFontId, outlines);
        return outlines;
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
