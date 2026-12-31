namespace Rendlio.Text;

/// <summary>
/// FS-06's measurements of a resolved font, taken from the font's own tables: §4's maximum digit
/// width, §5's <see cref="FontMetrics"/>, and the default row height §5 derives from them for FS-03.
/// </summary>
public static class FontMeasurement
{
    /// <summary>Physical pixels per inch. FS-06 §4 measures MDW at 96 dpi; FS-03 converts to points.</summary>
    private const double PixelsPerInch = 96.0;

    /// <summary>Points per inch — the definition of the point this project uses everywhere (FS-00 §6).</summary>
    private const double PointsPerInch = 72.0;

    /// <summary>
    /// Points in one 96-dpi pixel, the last factor of FS-06 §5's default-row-height derivation.
    /// </summary>
    /// <remarks>
    /// The general px→pt conversion is FS-03's (FS-06 §4's closing sentence). This constant is not
    /// that conversion arriving early: it is the <c>× 0.75</c> FS-06 §5 writes into its own formula,
    /// and it is spelled as the FS spells it rather than as <c>PointsPerInch / PixelsPerInch</c> so
    /// that the three lines below can be read against the FS a character at a time.
    /// </remarks>
    private const double PointsPerPixel = 0.75;

    /// <summary>The first of the ten code points FS-06 §4 takes the maximum over: U+0030.</summary>
    private const int FirstDigit = '0';

    /// <summary>The last of them: U+0039.</summary>
    private const int LastDigit = '9';

    /// <summary>FS-06 §5's cap-height fallback, in ems, when <c>OS/2.sCapHeight</c> is zero.</summary>
    private const double FallbackCapHeightEm = 0.7;

    /// <summary>FS-06 §5's x-height fallback, in ems, when <c>OS/2.sxHeight</c> is zero.</summary>
    private const double FallbackXHeightEm = 0.5;

    /// <summary>What a shape's line gains above and below in an East Asian font, of the font's own height (FS-19 §7.6).</summary>
    private const double EastAsianLineShare = 0.15;

    /// <summary>
    /// FS-06 §5's <c>ROW_PADDING_PX</c>: the pixels of padding added to a line height to reach the
    /// default row height when <c>sheetFormatPr/@defaultRowHeight</c> is absent.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Provisional — FS-06 OPEN-2.</b> Two pixels is fitted at one point: FS-06 §5's acceptance
    /// anchor, Carlito 11 pt, where the bundled face's own <c>hhea</c> gives 18 px of line height
    /// and <c>18 + 2 = 20 px = 15.0 pt</c> exactly. Whether the padding is a <i>constant</i> at all
    /// — as opposed to a fraction of the line height, or a value that steps at some size — is what
    /// remains open, and OPEN-2's discovery task settles it: build workbooks in Excel whose Normal
    /// font is set at 8/9/10/11/12/14/18/24 pt, read the <c>defaultRowHeight</c> Excel stores in
    /// each, fit the padding rule to those eight readings, and encode the result here. That sweep is
    /// RE-479; no automated run can drive it.
    /// </para>
    /// <para>
    /// <b>It must never be tuned to make a derived number come out nicer.</b> A constant fitted to
    /// one case is a constant that is wrong everywhere else and says nothing about why — and this one
    /// seeds every row of every sheet that does not state its own height, so a change here is a change
    /// to every page break in the corpus. It reached 2 by a reconciliation of two normative texts
    /// rather than by fitting a diff: FS-03 §3.2 step 4 states the same physical padding as "1 px
    /// top + bottom" (1.5 pt = 2 px) and reproduces the 15.0 pt answer from this same line height,
    /// where FS-06 §5's earlier 5 yielded 17.25 pt for the same input. FS-06 OPEN-13 records that
    /// contradiction and the ruling under RE-392 that closed it.
    /// </para>
    /// <para>
    /// Internal, and deliberately: FS-06 §5 gives the derivation to FS-06 and the result to FS-03,
    /// which consumes <see cref="DefaultRowHeightPt"/> and never re-derives it. A public constant is
    /// an invitation to re-derive, and two derivations of one provisional number would drift the
    /// moment OPEN-2 moved it.
    /// </para>
    /// </remarks>
    internal const int RowPaddingPx = 2;

    /// <summary>
    /// The largest line height, in whole pixels, that FS-06 §5's derivation can carry to the end:
    /// <see cref="int.MaxValue"/> less <see cref="RowPaddingPx"/>, so the second line's addition
    /// cannot wrap.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Not a statement about how tall a row may be.</b> FS-03 §3.1 owns that and clamps stored
    /// heights to [0, 409.5] pt; this is only what the derivation's own integer arithmetic can
    /// represent. The two must not be confused: importing FS-03's clamp here would be FS-06
    /// deciding a layout question it does not own, and a row height rejected for being tall is a
    /// different event from one rejected for being unrepresentable.
    /// </para>
    /// <para>
    /// It exists because the alternative is a silent wrong answer rather than a large one. A
    /// <see langword="double"/> that exceeds <see cref="int"/> saturates to
    /// <see cref="int.MaxValue"/> when cast on this runtime, the padding then wraps in the default
    /// unchecked context, and <see cref="DefaultRowHeightPt"/> returns a large <b>negative</b>
    /// height — which FS-03 §3.1's clamp would absorb into a zero-height row, with nothing reported
    /// anywhere. CONTRIBUTING.md's "no silent approximation" rule is what forecloses that, and
    /// <see cref="SfntTable"/>'s bounds arithmetic and <see cref="SfntFont.Read"/>'s 64-bit
    /// directory check are the same discipline one layer down.
    /// </para>
    /// </remarks>
    private const int MaxLineHeightPx = int.MaxValue - RowPaddingPx;

    /// <summary>
    /// The maximum advance of U+0030..U+0039 in physical pixels at 96 dpi, ceiled to an integer —
    /// the MDW of FS-06 §4.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Per FS-06 §4, for each digit <c>d</c>:
    /// <c>pxAdvance(d) = hmtx.advance(gid(d)) / head.unitsPerEm * sizePt * 96.0 / 72.0</c>, and the
    /// result is <c>ceil(max over d)</c>. Read out of the font's <c>head</c>, <c>cmap</c>,
    /// <c>hhea</c>, <c>maxp</c> and <c>hmtx</c> tables directly, in design units, with no hinting and
    /// no intermediate rounding: the ceiling is the only rounding in the formula. A glyph-raster
    /// measurement would answer a nearby question at device resolution, and a ±1 px error here
    /// shifts every column width FS-03 §2 derives from MDW and can move a page break.
    /// </para>
    /// <para>
    /// A digit with no <c>cmap</c> entry resolves to glyph 0 and the formula applies to it as
    /// written — <c>hmtx.advance(0)</c> is a defined advance — so every font that can be read has an
    /// MDW. Whether a font covers the text at all is FS-06 §6.4's question, answered where the
    /// fallback chain and W5003/W5004 are.
    /// </para>
    /// <para>
    /// The caller passes the font FS-06 §1 <b>resolved</b>, not the one the workbook requested: FS-03
    /// computes MDW from the Normal cell style's <c>ResolvedFont</c>, so a substituted face is
    /// measured as the face that will actually be drawn. Everything downstream of this integer —
    /// the MDW pixel math and the ×0.75 px→pt conversion — is FS-03's.
    /// </para>
    /// </remarks>
    /// <param name="font">The resolved font to measure, as FS-06 §1 produced it.</param>
    /// <param name="sizePt">The font size in points; must be finite and greater than zero.</param>
    /// <returns>The MDW in whole physical pixels at 96 dpi.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="sizePt"/> is not a finite number greater than zero, or its digits are wider than
    /// <see cref="int.MaxValue"/> pixels.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="font"/> carries no font bytes.
    /// </exception>
    /// <exception cref="FormatException">
    /// The font bytes cannot be read as an sfnt — a table is absent, truncated, or declares a field
    /// the format requires to be non-zero as zero. FS-06 §1 step 1 is the boundary that turns this
    /// into W5007 and skips the file.
    /// </exception>
    public static int MeasureMaxDigitWidthPx(ResolvedFont font, double sizePt)
    {
        ArgumentNullException.ThrowIfNull(font);

        // IsFinite first: NaN is neither negative nor zero, so ThrowIfNegativeOrZero waves it
        // through and the formula would then return ceil(NaN) — 0 on this runtime, a column width
        // of nothing, and no failure anywhere.
        if (!double.IsFinite(sizePt))
        {
            throw new ArgumentOutOfRangeException(nameof(sizePt), sizePt, "The font size must be a finite number.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizePt);

        SfntFont face = ReadFace(font);
        var metrics = SfntHorizontalMetrics.Read(face);
        var characterMap = SfntCharacterMap.Read(face);
        double unitsPerEm = metrics.UnitsPerEm;

        double widestPx = 0.0;
        for (int digit = FirstDigit; digit <= LastDigit; digit++)
        {
            ushort advance = metrics.AdvanceWidth(characterMap.GlyphId(digit));

            // Written in the FS's own order. Floating-point multiplication is not associative, so
            // folding 96.0 / 72.0 into a single factor, or taking the maximum in design units and
            // converting once, can land either side of an integer boundary that the ceiling then
            // turns into a whole pixel of column width.
            double px = advance / unitsPerEm * sizePt * PixelsPerInch / PointsPerInch;
            if (px > widestPx)
            {
                widestPx = px;
            }
        }

        // Judged before it is narrowed: a double past int.MaxValue becomes int.MaxValue, a column width nobody
        // stated and no failure anywhere.
        double ceiling = Math.Ceiling(widestPx);
        if (ceiling > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sizePt),
                sizePt,
                FormattableString.Invariant($"A digit of a {sizePt} pt font is {ceiling} px wide; FS-06 §4 counts in whole pixels up to {int.MaxValue}."));
        }

        return (int)ceiling;
    }

    /// <summary>
    /// FS-06 §5's <see cref="FontMetrics"/> of one resolved font, read from its own tables.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The source precedence is FS-06 §5's, applied in its order, and <b><c>hhea</c> wins</b>:
    /// </para>
    /// <list type="number">
    /// <item><description>
    /// If <c>hhea.ascender &gt; 0</c> <b>and</b> <c>hhea.descender &lt; 0</c>:
    /// <c>Ascent = ascender/upem</c>, <c>Descent = −descender/upem</c>,
    /// <c>LineGap = max(0, lineGap)/upem</c>. Both conditions, not either — a font that states one
    /// of the pair and zeroes the other has no usable vertical extent from <c>hhea</c>, and half of
    /// it would be worse than the fallback.
    /// </description></item>
    /// <item><description>
    /// Otherwise <c>OS/2.usWinAscent</c>/<c>usWinDescent</c>, with <c>LineGap = 0</c> — that table
    /// states no line gap at all, so zero is what the font said rather than a default chosen here.
    /// Both fields are unsigned, so the descent arrives as the positive magnitude
    /// <see cref="FontMetrics.Descent"/> wants and is not negated.
    /// </description></item>
    /// <item><description>
    /// <c>UnderlinePos</c>/<c>UnderlineThickness</c> from <c>post</c>;
    /// <c>StrikePos</c>/<c>StrikeThickness</c> from <c>OS/2.yStrikeoutPosition</c>/<c>yStrikeoutSize</c>;
    /// <c>CapHeight</c>/<c>XHeight</c> from <c>OS/2.sCapHeight</c>/<c>sxHeight</c>, falling back to
    /// 0.7/0.5 em when zero. These three do not participate in the precedence above: they come from
    /// their own tables whichever branch supplied the ascent.
    /// </description></item>
    /// </list>
    /// <para>
    /// <b>Only zero triggers the cap- and x-height fallbacks</b>, because that is the word FS-06 §5
    /// uses. A font stating a negative <c>sCapHeight</c> is stating one, and it is passed through:
    /// inventing a second condition here would be this method's rule rather than the FS's, and a
    /// negative cap height changes no length FS-06 currently draws.
    /// </para>
    /// <para>
    /// Read from the tables in design units and divided once, with no other rounding — the same
    /// discipline FS-06 §4 states for MDW, for the same reason. These ratios reach FS-03 §3.2's row
    /// heights and FS-06 §8's underline geometry, and an error absorbed here is one nothing
    /// downstream can see.
    /// </para>
    /// </remarks>
    /// <param name="font">The resolved font to measure, as FS-06 §1 produced it.</param>
    /// <returns>The font's metrics, as ratios of the em.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> carries no font bytes.</exception>
    /// <exception cref="FormatException">
    /// The font bytes cannot be read as an sfnt — <c>head</c>, <c>hhea</c>, <c>OS/2</c> or
    /// <c>post</c> is absent or too short, or <c>unitsPerEm</c> is zero. FS-06 §1 step 1 is the
    /// boundary that turns this into W5007 and skips the file.
    /// </exception>
    public static FontMetrics ReadMetrics(ResolvedFont font)
    {
        var design = SfntDesignMetrics.Read(ReadFace(font));
        double unitsPerEm = design.UnitsPerEm;

        bool hheaWins = design.HheaAscender > 0 && design.HheaDescender < 0;

        return new FontMetrics(
            Ascent: (hheaWins ? design.HheaAscender : design.WindowsAscent) / unitsPerEm,
            Descent: (hheaWins ? -design.HheaDescender : design.WindowsDescent) / unitsPerEm,
            LineGap: hheaWins ? Math.Max((short)0, design.HheaLineGap) / unitsPerEm : 0.0,
            CapHeight: design.CapHeight != 0 ? design.CapHeight / unitsPerEm : FallbackCapHeightEm,
            XHeight: design.XHeight != 0 ? design.XHeight / unitsPerEm : FallbackXHeightEm,
            UnderlinePos: design.UnderlinePosition / unitsPerEm,
            UnderlineThickness: design.UnderlineThickness / unitsPerEm,
            StrikePos: design.StrikeoutPosition / unitsPerEm,
            StrikeThickness: design.StrikeoutSize / unitsPerEm);
    }

    /// <summary>The measures GDI answers for one resolved font, read from its own tables.</summary>
    /// <param name="font">The resolved font to measure, as FS-06 §1 produced it.</param>
    /// <returns>The measures, as ratios of the em.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> carries no font bytes.</exception>
    /// <exception cref="FormatException">The font bytes cannot be read as an sfnt.</exception>
    public static WindowsFontMetrics ReadWindowsMetrics(ResolvedFont font)
    {
        SfntFont face = ReadFace(font);
        var design = SfntDesignMetrics.Read(face);
        var widths = SfntHorizontalMetrics.Read(face);
        var characterMap = SfntCharacterMap.Read(face);
        double unitsPerEm = design.UnitsPerEm;

        int widest = 0;
        for (int digit = FirstDigit; digit <= LastDigit; digit++)
        {
            widest = Math.Max(widest, widths.AdvanceWidth(characterMap.GlyphId(digit)));
        }

        return new WindowsFontMetrics(
            widest / unitsPerEm,
            design.WindowsAscent / unitsPerEm,
            design.WindowsDescent / unitsPerEm,
            ExternalLeading(design) / unitsPerEm);
    }

    /// <summary>How high Excel makes a line of a shape's text in one resolved font, read from its own tables (FS-19 §7.6).</summary>
    /// <param name="font">The resolved font to measure, as FS-06 §1 produced it.</param>
    /// <returns>The two parts of the line, as ratios of the em.</returns>
    /// <remarks>
    /// Measured: the Windows pair with the leading that GDI derives, or the typographic three where the font asks for
    /// them, as Aptos and Cambria Math do. An East Asian font's line has no leading and is three tenths higher, half of
    /// that above and half below.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> carries no font bytes.</exception>
    /// <exception cref="FormatException">The font bytes cannot be read as an sfnt.</exception>
    public static ShapeLineMetrics ReadShapeLineMetrics(ResolvedFont font)
    {
        var design = SfntDesignMetrics.Read(ReadFace(font));
        (int ascent, int descent, int leading) =
            Typographic(design) ?? (design.WindowsAscent, design.WindowsDescent, ExternalLeading(design));
        double unitsPerEm = design.UnitsPerEm;
        if (design.IsEastAsian)
        {
            double more = EastAsianLineShare * (ascent + descent);
            return new ShapeLineMetrics((ascent + more) / unitsPerEm, (descent + more) / unitsPerEm);
        }

        return new ShapeLineMetrics((ascent + leading) / unitsPerEm, descent / unitsPerEm);
    }

    /// <summary>How high Excel makes a line of an axis's labels in one resolved font, read from its own tables (FS-05 §4.9).</summary>
    /// <param name="font">The resolved font to measure, as FS-06 §1 produced it.</param>
    /// <returns>The line, as ratios of the em.</returns>
    /// <remarks>
    /// Measured in some forty fonts: the Windows pair, with the leading that GDI derives between two lines alone. Where the
    /// font asks for its typographic three, the gap among them is a part of every line's ascent.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> carries no font bytes.</exception>
    /// <exception cref="FormatException">The font bytes cannot be read as an sfnt.</exception>
    public static ChartLineMetrics ReadChartLineMetrics(ResolvedFont font)
    {
        var design = SfntDesignMetrics.Read(ReadFace(font));
        double unitsPerEm = design.UnitsPerEm;
        return Typographic(design) is var (ascent, descent, gap)
            ? new ChartLineMetrics((ascent + gap) / unitsPerEm, descent / unitsPerEm, 0.0)
            : new ChartLineMetrics(design.WindowsAscent / unitsPerEm, design.WindowsDescent / unitsPerEm, ExternalLeading(design) / unitsPerEm);
    }

    /// <summary>
    /// The typographic three of a font that asks for them, or <see langword="null"/>. They are signed: where no line can be
    /// made of them, the unsigned Windows pair is what counts.
    /// </summary>
    private static (int Ascent, int Descent, int Gap)? Typographic(SfntDesignMetrics design) =>
        design is { UsesTypographic: true, TypographicAscender: > 0, TypographicDescender: <= 0 }
            ? (design.TypographicAscender, -design.TypographicDescender, Math.Max(0, (int)design.TypographicLineGap))
            : null;

    /// <summary>The external leading GDI derives, in design units.</summary>
    private static int ExternalLeading(SfntDesignMetrics design) =>
        Math.Max(0, design.HheaLineGap - (design.WindowsAscent + design.WindowsDescent - (design.HheaAscender - design.HheaDescender)));

    /// <summary>
    /// The first line of FS-06 §5's default-row-height derivation:
    /// <c>lineHeightPx = ceil(lineHeightPt(normalFontSizePt) × 96 / 72)</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Whole 96-dpi pixels, ceiled — the same rounding discipline as FS-06 §4's MDW, and the only
    /// rounding in the line. Internal because FS-03 consumes the point-valued
    /// <see cref="DefaultRowHeightPt"/> and nothing outside this assembly has a use for the
    /// intermediate; FS-03 §3.2's own per-cell line height is <see cref="FontMetrics.LineHeightPt"/>,
    /// in points, and never this.
    /// </para>
    /// <para>
    /// <b>This is where the whole derivation's arguments are checked</b>, including the size, and
    /// the size is checked against <em>this method's</em> parameter name rather than being left to
    /// <see cref="FontMetrics.LineHeightPt"/>'s. Delegating read tidier and was wrong on the one
    /// point a caller can act on: the <see cref="ArgumentOutOfRangeException"/> reaching a consumer
    /// of <see cref="DefaultRowHeightPt"/> carried <c>ParamName</c> <c>sizePt</c>, which is not a
    /// parameter of the method they called, so <c>when (e.ParamName == "normalFontSizePt")</c> —
    /// the name their call site and the IntelliSense both show — silently did not match. The
    /// sibling <see cref="MeasureMaxDigitWidthPx"/> validates its own <c>sizePt</c> inline for the
    /// same reason; this now matches it.
    /// </para>
    /// <para>
    /// The result is then checked before it is narrowed. Neither argument is out of range on its
    /// own in the case that matters — a plausible font size over metrics a caller built by hand,
    /// or a workbook whose Normal font states <c>sz="1e30"</c>, which FS-01 §6.4 (OPEN-32 (b))
    /// admits because it is a positive finite <c>xsd:double</c> and nothing on the path clamps —
    /// so it is the product that has to be judged. See <see cref="MaxLineHeightPx"/> for what
    /// casting it unchecked would have returned instead.
    /// </para>
    /// </remarks>
    /// <param name="metrics">The Normal-style font's metrics.</param>
    /// <param name="normalFontSizePt">The Normal style's font size in points.</param>
    /// <returns>The line height in whole physical pixels at 96 dpi.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metrics"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="normalFontSizePt"/> is not a finite number greater than zero, or the line
    /// height it derives over <paramref name="metrics"/> is not a whole number of pixels between
    /// zero and <see cref="MaxLineHeightPx"/>. Both carry <c>ParamName</c>
    /// <c>normalFontSizePt</c>; the message names both operands, because in the second case either
    /// one can be the extreme half.
    /// </exception>
    internal static int LineHeightPx(FontMetrics metrics, double normalFontSizePt)
    {
        ArgumentNullException.ThrowIfNull(metrics);

        // IsFinite first, for the reason MeasureMaxDigitWidthPx states: NaN is neither negative nor
        // zero, so ThrowIfNegativeOrZero waves it through.
        if (!double.IsFinite(normalFontSizePt))
        {
            throw new ArgumentOutOfRangeException(
                nameof(normalFontSizePt), normalFontSizePt, "The font size must be a finite number.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(normalFontSizePt);

        double lineHeightPx = Math.Ceiling(metrics.LineHeightPt(normalFontSizePt) * PixelsPerInch / PointsPerInch);

        // Written as a negated range rather than as two rejections, because NaN compares false to
        // everything: `lineHeightPx > MaxLineHeightPx` alone would wave a NaN through, and casting
        // one to int yields 0 on this runtime — a zero-height row for every row in the sheet, with
        // nothing reported. FontMetrics validates and normalises nothing by design, so a NaN or a
        // negative ratio reaches here from any caller that builds one.
        if (!(lineHeightPx >= 0.0 && lineHeightPx <= MaxLineHeightPx))
        {
            // Invariant, because the message carries three doubles and an exception a consumer
            // reads must not spell them differently on a comma-decimal host (FS-00 §3 R4).
            double summedExtentEm = metrics.Ascent + metrics.Descent + metrics.LineGap;

            throw new ArgumentOutOfRangeException(
                nameof(normalFontSizePt),
                normalFontSizePt,
                FormattableString.Invariant(
                    $"A Normal-style font size of {normalFontSizePt} pt over metrics summing to {summedExtentEm} em derives a line height of {lineHeightPx} px; FS-06 §5's derivation carries a whole number of pixels from 0 to {MaxLineHeightPx}."));
        }

        return (int)lineHeightPx;
    }

    /// <summary>
    /// The second line of FS-06 §5's derivation:
    /// <c>defaultRowHeightPx = lineHeightPx + ROW_PADDING_PX</c>.
    /// </summary>
    /// <remarks>
    /// The padding is <see cref="RowPaddingPx"/>, which is provisional under FS-06 OPEN-2 and must
    /// not be tuned. See that constant's own remarks, and FS-06 OPEN-13 for how it reached the value
    /// that reproduces §5's acceptance anchor.
    /// </remarks>
    /// <param name="metrics">The Normal-style font's metrics.</param>
    /// <param name="normalFontSizePt">The Normal style's font size in points.</param>
    /// <returns>The default row height in whole physical pixels at 96 dpi.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metrics"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="normalFontSizePt"/> is not a finite number greater than zero, or the line
    /// height it derives over <paramref name="metrics"/> is outside the range
    /// <see cref="LineHeightPx"/> accepts.
    /// </exception>
    internal static int DefaultRowHeightPx(FontMetrics metrics, double normalFontSizePt) =>
        // Cannot overflow: LineHeightPx refuses anything above MaxLineHeightPx, which is
        // int.MaxValue less exactly this addend.
        LineHeightPx(metrics, normalFontSizePt) + RowPaddingPx;

    /// <summary>
    /// FS-06 §5's default row height in points — what FS-03 §3.1 uses when
    /// <c>sheetFormatPr/@defaultRowHeight</c> is absent and <c>@customHeight</c> is not set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The whole derivation, in FS-06 §5's three lines:
    /// </para>
    /// <code>
    /// lineHeightPx       = ceil(lineHeightPt(normalFontSizePt) * 96 / 72)
    /// defaultRowHeightPx = lineHeightPx + ROW_PADDING_PX
    /// defaultRowHeightPt = defaultRowHeightPx * 0.75
    /// </code>
    /// <para>
    /// <b>This is the whole of FS-03's access to it.</b> FS-06 §5 owns the derivation and
    /// <see cref="RowPaddingPx"/>; FS-03 consumes this method and never re-derives, so that when
    /// OPEN-2's rig moves the padding there is one place it moves. What a row does with the height
    /// afterwards — the base-height precedence of FS-03 §3.1, the auto-height growth of §3.2,
    /// baseline placement inside a cell — is all FS-03's.
    /// </para>
    /// <para>
    /// The result is an exact multiple of 0.75 pt by construction, because the pixel count it scales
    /// is a whole number. That is a property of the formula, not a rounding applied to it.
    /// </para>
    /// </remarks>
    /// <param name="metrics">
    /// Metrics of the workbook's <b>resolved</b> Normal-style font — the face FS-06 §1 returned, not
    /// the one the workbook requested, so a substituted face is measured as the face that will be
    /// drawn. Same rule as FS-06 §4's MDW.
    /// </param>
    /// <param name="normalFontSizePt">The Normal style's font size in points; finite and above zero.</param>
    /// <returns>The default row height in points.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metrics"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="normalFontSizePt"/> is not a finite number greater than zero, or the line
    /// height it derives over <paramref name="metrics"/> is too large for the derivation to carry.
    /// The exception carries <c>ParamName</c> <c>normalFontSizePt</c> — the name this method
    /// declares — so <c>catch (ArgumentOutOfRangeException e) when (e.ParamName ==
    /// nameof(normalFontSizePt))</c> matches. <see cref="FontMetrics"/> validates nothing, so
    /// extreme ratios reach the second case with an ordinary size; the message names both operands.
    /// </exception>
    public static double DefaultRowHeightPt(FontMetrics metrics, double normalFontSizePt) =>
        DefaultRowHeightPx(metrics, normalFontSizePt) * PointsPerPixel;

    /// <summary>
    /// Validates a resolved font and reads its table directory.
    /// </summary>
    /// <remarks>
    /// Shared by both public measurements so that a caller's defect is named the same way whichever
    /// it called. <c>ResolvedFont</c> documents that it validates none of its members, so its
    /// <c>FontBytes</c> can be null or empty however non-nullable the declaration is — and that is
    /// distinguished from a malformed font on purpose: no bytes at all is the caller's defect, and
    /// naming the parameter says so, while bytes that are not an sfnt are the file's and become
    /// W5007 at FS-06 §1 step 1.
    /// </remarks>
    /// <param name="font">The resolved font.</param>
    /// <returns>The parsed table directory.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> carries no font bytes.</exception>
    /// <exception cref="FormatException">The bytes cannot be read as an sfnt.</exception>
    internal static SfntFont ReadFace(ResolvedFont font)
    {
        ArgumentNullException.ThrowIfNull(font);

        if (font.FontBytes is not { Length: > 0 })
        {
            throw new ArgumentException(
                "The resolved font carries no font bytes to measure.", nameof(font));
        }

        return SfntFont.Read(font.FontBytes);
    }
}
