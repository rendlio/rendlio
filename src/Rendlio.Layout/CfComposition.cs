using Rendlio.Model;
using Rendlio.NumberFormats;

namespace Rendlio.Layout;

/// <summary>
/// One cell's values for FS-04 §6's eleven facets — the cell's base resolved style before
/// conditional formatting, and the composed result after it.
/// </summary>
/// <remarks>
/// <para><b>One type for both ends of §6 step 3</b> ("apply the claimed facets over the cell's base
/// resolved style"), because the step's input and its output are the same eleven values: a base is
/// a composition no rule claimed anything from. A second record would carry the same members under
/// different names and let the two drift.</para>
/// <para><b>The members are in <see cref="CfFacet"/> order</b>, so the correspondence between §6's
/// facet list and this record is positional and checkable rather than remembered.</para>
/// <para><b>Which facets conditional formatting replaced is not a member here.</b>
/// <see cref="CfResolvedFacets.Claims"/> is that answer and every caller of
/// <see cref="CfComposition.Compose"/> is holding it — a copy on this record would be a second
/// place for it to be wrong.</para>
/// </remarks>
/// <param name="Bold"><c>font.bold</c>.</param>
/// <param name="Italic"><c>font.italic</c>.</param>
/// <param name="Strike"><c>font.strike</c>.</param>
/// <param name="Underline"><c>font.underline</c>.</param>
/// <param name="FontColor">
/// <c>font.color</c>, resolved sRGB, or <see langword="null"/> when neither the base font nor a
/// claim states one. FS-01 §6.7 rule 1's text default <c>FF000000</c> is the consumer's to apply,
/// and this record keeps FS-01's distinction between a stated colour and none.
/// </param>
/// <param name="Fill">
/// <c>fill</c> — the single opaque sRGB colour the cell's background paints, or
/// <see langword="null"/> when it paints nothing. <see langword="null"/> is a value and not an
/// absence: a <c>patternType="none"</c> fill claimed by a rule <em>clears</em> a base fill, which
/// is what §6's "claimed facets replace" means for the one facet whose value can be "no colour".
/// </param>
/// <param name="Left"><c>border.left</c> — the edge FS-03 §9.1's conflict pass ranks for this cell.</param>
/// <param name="Right"><c>border.right</c>.</param>
/// <param name="Top"><c>border.top</c>.</param>
/// <param name="Bottom"><c>border.bottom</c>.</param>
/// <param name="NumberFormatCode">
/// <c>numFmt</c> — the format code FS-02 compiles to produce the cell's display text (§6 step 3).
/// A code, never an id: FS-01 §6.3's ladder has already answered, so nothing downstream of this
/// record has to know whether the code came from the workbook's <c>numFmts</c>, from FS-02 §16's
/// built-in table or from a <c>dxf</c>'s own <c>@formatCode</c>.
/// </param>
public sealed record CfCellFormat(
    bool Bold,
    bool Italic,
    bool Strike,
    UnderlineKind Underline,
    Rgba? FontColor,
    Rgba? Fill,
    BorderEdge Left,
    BorderEdge Right,
    BorderEdge Top,
    BorderEdge Bottom,
    string NumberFormatCode);

/// <summary>
/// FS-04 §6: the <em>values</em> a differential format claims, and their composition over the
/// cell's FS-01 resolved base style.
/// </summary>
/// <remarks>
/// <para><b>Which facets a rule claims is settled before this type runs.</b> §3 sorts the rules,
/// §5 matches them and §6 step 2's first-claim-wins loop produces
/// <see cref="CfResolvedFacets.Claims"/> — at most one claim per facet, in priority order. This
/// type is §6 step 3 alone: read each winning claim's value off the dxf it names, and put it over
/// the base.</para>
/// <para><b>Nothing here reports.</b> The two deviations §6 admits — a <c>gradientFill</c> folded
/// to its first stop (W2511) and dxf content outside the eleven facets (W2510) — are facts about a
/// <em>rule's dxf</em>, true before any cell is looked at, so they are raised once per rule while
/// the sheet's rules are collected (see <see cref="CfDxfReport"/>). Raising them here would
/// multiply one sentence about one dxf by the number of cells the rule covers.</para>
/// <para>Pure and deterministic: no clock, no environment, no culture (FS-00 §3 R4).</para>
/// </remarks>
public static class CfComposition
{
    /// <summary>
    /// The cell's base values for the eleven facets — FS-01 §6.2's effective format, read out one
    /// facet at a time.
    /// </summary>
    /// <param name="styles">The workbook's style table.</param>
    /// <param name="styleIndex">
    /// The cell's style index, as FS-01 §6.2's <c>s(cell)</c> selects it
    /// (<see cref="StyleTable.StyleIndexFor"/>).
    /// </param>
    /// <param name="regional">
    /// The run's <c>--regional-profile</c> composition (FS-02 §16.4), or <see langword="null"/> for
    /// FS-02 §16's pinned codes — the same value the style read resolved every referenced id through,
    /// so a cell whose <c>numFmt</c> no rule claims keeps the code it had.
    /// </param>
    /// <returns>The base format.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> is null.</exception>
    /// <remarks>
    /// An index addressing no <c>cellXfs</c> entry, and an <c>@fontId</c>, <c>@fillId</c> or
    /// <c>@borderId</c> addressing no record, each resolve to that table's own "states nothing"
    /// default — <see cref="StyleTable.Resolve(int)"/>, <see cref="StyleTable.ResolveFont"/> and
    /// <see cref="StyleTable.ResolveBorder"/> answer so, and the fill takes
    /// <see cref="Rendlio.Model.Fill.None"/> for the same reason. FS-01 assigns those cases no
    /// warning code (OPEN-28, OPEN-32), and inventing one here would put an FS-04 code on an FS-01
    /// reading.
    /// </remarks>
    public static CfCellFormat Base(StyleTable styles, int styleIndex, RegionalComposition? regional = null)
    {
        ArgumentNullException.ThrowIfNull(styles);

        CellFormat format = styles.Resolve(styleIndex);
        FontRecord font = styles.ResolveFont(format.FontId);
        BorderRecord border = styles.ResolveBorder(format.BorderId);
        Fill fill = format.FillId >= 0 && format.FillId < styles.Fills.Count
            ? styles.Fills[format.FillId]
            : Fill.None;

        return new CfCellFormat(
            font.Bold,
            font.Italic,
            font.Strike,
            font.Underline,
            font.Color,
            fill.M1Solid,
            border.Left,
            border.Right,
            border.Top,
            border.Bottom,
            BuiltInFormatCodes.Resolve(styles.NumberFormats, format.NumberFormatId, regional).Code);
    }

    /// <summary>
    /// FS-04 §6 step 3: "apply the claimed facets over the cell's base resolved style; claimed
    /// facets replace, unclaimed facets keep base values".
    /// </summary>
    /// <param name="resolved">
    /// What the sheet's rules decided for the cell — §6 steps 1 and 2, from
    /// <see cref="CfEvaluator.Evaluate(CellRef)"/>.
    /// </param>
    /// <param name="baseFormat">The cell's own resolved style, from <see cref="Base"/>.</param>
    /// <param name="styles">
    /// The workbook's style table, for the one claim whose value is not written out in the dxf: a
    /// <c>numFmt</c> stating a <c>@numFmtId</c> and no <c>@formatCode</c> resolves through FS-01
    /// §6.3's ladder, which is where the workbook's own <c>numFmts</c> table is consulted.
    /// </param>
    /// <param name="regional">
    /// The run's <c>--regional-profile</c> composition, for that same claim: FS-02 §16.3 states its
    /// rule over id → code resolution and not over one caller, so a dxf's id and a cell's own id
    /// name one code in one run.
    /// </param>
    /// <returns>The composed format.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="resolved"/>, <paramref name="baseFormat"/> or <paramref name="styles"/> is
    /// null.
    /// </exception>
    /// <remarks>
    /// <b>§5.8's colour arrives on the claim, and there is nowhere else it can come from.</b> A
    /// matched <c>colorScale</c> claims <c>fill</c> at its rule's priority (§6) and the colour is
    /// §5.8's interpolation of that rule's own thresholds against <em>this cell's</em> cached value,
    /// so <see cref="CfFacetClaim.ScaleFill"/> is the only member that can hold it and this method
    /// reads it from there. It used to arrive as a parameter of its own, because the claim could not
    /// carry a value until §5.8 landed; a parameter that outlived that would be a second source of
    /// truth for one fact, and a caller passing a colour that disagreed with the claim it was
    /// composing would be composing a cell no rule decided.
    /// </remarks>
    public static CfCellFormat Compose(
        CfResolvedFacets resolved,
        CfCellFormat baseFormat,
        StyleTable styles,
        RegionalComposition? regional = null)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(baseFormat);
        ArgumentNullException.ThrowIfNull(styles);

        CfCellFormat composed = baseFormat;

        // §6 step 2 already produced at most one claim per facet, and this is step 3 answering
        // "first-claim-wins" on its own anyway: a fold over a list is last-wins, which is the
        // OPPOSITE of §6's rule, so a duplicated facet would silently invert the section rather
        // than merely repeating work. Eleven facets fit a mask, so it costs an int and no
        // allocation on a path that runs once per rendered cell.
        int applied = 0;
        foreach (CfFacetClaim claim in resolved.Claims)
        {
            int facet = 1 << (int)claim.Facet;
            if ((applied & facet) != 0)
            {
                continue;
            }

            applied |= facet;
            composed = Apply(composed, claim, styles, regional);
        }

        return composed;
    }

    /// <summary>
    /// The colour a dxf's <c>fill</c> paints under §6 — which is <b>not</b> FS-01 §6.5's reading of
    /// the same element when it is a gradient or a solid pattern.
    /// </summary>
    /// <param name="fill">The dxf's fill.</param>
    /// <returns>The colour, or <see langword="null"/> when the fill paints nothing.</returns>
    /// <remarks>
    /// <para>§6: "<c>gradientFill</c> in a dxf → solid fill of the <b>first</b> gradient stop,
    /// W2511". FS-01 §6.5's <see cref="Fill.M1Solid"/> gives the same element its own M1 treatment
    /// — the interpolation of the two stops surrounding position 0.5 — so the two sections answer
    /// differently for every gradient whose first stop is not its midpoint, and this method exists
    /// to keep §6's answer out of §6.5's property.</para>
    /// <para><b>"First" is the first <c>stop</c> child</b>, which is the order
    /// <see cref="Fill.Gradient.Stops"/> is documented to hold. FS-01 §6.5 sorts by position for
    /// its midpoint because "the two stops surrounding position 0.5" is a question about positions;
    /// "the first gradient stop" is a question about the sequence, and answering it by position
    /// would make a producer that wrote its stops descending get a colour §6 does not name. The two
    /// readings agree for every ascending gradient, which is every gradient a producer writes.</para>
    /// <para><b>A solid pattern in a dxf is its <c>bgColor</c></b>, and white when it states none —
    /// the other way round from a cell's own fill, which paints its <c>fgColor</c>. Measured on seven
    /// spellings: Excel paints a dxf that states both colours in the second, and one that states only
    /// <c>fgColor</c> white. Every other pattern blends the two as §6.5 does.</para>
    /// <para>A gradient with no usable stop names no colour and so paints nothing — FS-01 §6.5's
    /// own answer for the same shape (OPEN-29), reached here by the same reasoning rather than by a
    /// separate rule.</para>
    /// </remarks>
    internal static Rgba? SolidOf(Fill fill)
    {
        ArgumentNullException.ThrowIfNull(fill);

        return fill switch
        {
            Fill.Gradient gradient => gradient.Stops.Count == 0 ? null : gradient.Stops[0].Color,
            Fill.Pattern { Type: PatternType.Solid } solid => solid.Background,
            _ => fill.M1Solid,
        };
    }

    /// <summary>The colour a claim on the <c>fill</c> facet gives a cell, or <see langword="null"/> when it clears it.</summary>
    /// <param name="claim">A claim on <see cref="CfFacet.Fill"/>.</param>
    /// <returns>§5.8's colour for a colour scale, else the dxf's fill as <see cref="SolidOf"/> reads it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="claim"/> is null.</exception>
    /// <remarks>
    /// The one facet a layer asks for without the other ten: a page asks every cell for its fill, and
    /// composing the font and the number format of each to answer would cost a page its walk again.
    /// </remarks>
    internal static Rgba? FillOf(CfFacetClaim claim)
    {
        ArgumentNullException.ThrowIfNull(claim);
        return claim.ScaleFill ?? (claim.Dxf?.Fill is Fill fill ? SolidOf(fill) : null);
    }

    /// <summary>
    /// The format code a dxf's <c>numFmt</c> claims, or <see langword="null"/> when it states none.
    /// </summary>
    /// <param name="numberFormat">The dxf's <c>numFmt</c>, or null when it states no such child.</param>
    /// <param name="styles">The workbook's style table, for FS-01 §6.3's ladder.</param>
    /// <param name="regional">The run's regional composition, for the ladder's built-in arm.</param>
    /// <returns>The code, or <see langword="null"/>.</returns>
    /// <remarks>
    /// <b>FS-04 §6 names the facet and never says what a <c>numFmt</c> without a
    /// <c>@formatCode</c> claims</b> — recorded as FS-04 <b>Open 25</b>, with these two readings
    /// implemented meanwhile. A stated <c>@formatCode</c> is the code, verbatim and including the
    /// empty string, because that is a code a file can legitimately write. A <c>numFmt</c> stating
    /// only a <c>@numFmtId</c> resolves through FS-01 §6.3's effective-id ladder, which is the one
    /// section that turns a <c>numFmtId</c> into a code and whose id space this is. A
    /// <c>numFmt</c> stating neither claims no code at all and the base format stands — the
    /// conservative arm, since the alternative is to reset a cell to <c>General</c> on the strength
    /// of an element that named nothing.
    /// </remarks>
    internal static string? CodeOf(
        DxfNumberFormat? numberFormat,
        StyleTable styles,
        RegionalComposition? regional = null)
    {
        ArgumentNullException.ThrowIfNull(styles);

        if (numberFormat is null)
        {
            return null;
        }

        return numberFormat.Code
            ?? (numberFormat.Id is int id
                ? BuiltInFormatCodes.Resolve(styles.NumberFormats, id, regional).Code
                : null);
    }

    /// <summary>One claim over a format — §6 step 3 for a single facet.</summary>
    /// <remarks>
    /// The <c>?? format.X</c> arms are the reading for a claim whose dxf states no value for the
    /// facet it claims: the base stands. <see cref="CfDxfFacets.Of"/> cannot produce such a claim —
    /// it yields a facet exactly when the member holding its value is non-null — so they are
    /// unreachable from an evaluated sheet and are the right answer for a claim built by hand.
    /// <see cref="CfFacet.Fill"/> and <see cref="CfFacet.NumberFormat"/> are the two that do
    /// <b>not</b> take that shape: a fill's value may legitimately be "no colour", which must
    /// replace a base fill rather than fall back to it, and a <c>numFmt</c>'s may legitimately be
    /// absent (see <see cref="CodeOf"/>).
    /// </remarks>
    private static CfCellFormat Apply(
        CfCellFormat format,
        CfFacetClaim claim,
        StyleTable styles,
        RegionalComposition? regional)
    {
        // §6: "a matched colorScale claims the fill facet at its rule's priority". Such a claim
        // carries no dxf — its colour is §5.8's interpolation of the rule's own cfvos against the
        // cell's value — so this is the one claim that reads its value off itself.
        //
        // A `fill` claim with no dxf AND no colour leaves the base standing. That shape cannot come
        // out of CfEvaluator, which claims for a colour scale only once its ramp has produced a
        // colour, so it is the answer for a claim built by hand rather than a state this pass has
        // to recover from.
        if (claim.Dxf is not DxfRecord dxf)
        {
            return claim is { Facet: CfFacet.Fill, ScaleFill: Rgba scale }
                ? format with { Fill = scale }
                : format;
        }

        return claim.Facet switch
        {
            CfFacet.FontBold => format with { Bold = dxf.Font?.Bold ?? format.Bold },
            CfFacet.FontItalic => format with { Italic = dxf.Font?.Italic ?? format.Italic },
            CfFacet.FontStrike => format with { Strike = dxf.Font?.Strike ?? format.Strike },
            CfFacet.FontUnderline => format with { Underline = dxf.Font?.Underline ?? format.Underline },
            CfFacet.FontColor => format with { FontColor = dxf.Font?.Color ?? format.FontColor },
            CfFacet.Fill => dxf.Fill is Fill fill ? format with { Fill = SolidOf(fill) } : format,
            CfFacet.BorderLeft => format with { Left = dxf.Border?.Left ?? format.Left },
            CfFacet.BorderRight => format with { Right = dxf.Border?.Right ?? format.Right },
            CfFacet.BorderTop => format with { Top = dxf.Border?.Top ?? format.Top },
            CfFacet.BorderBottom => format with { Bottom = dxf.Border?.Bottom ?? format.Bottom },
            CfFacet.NumberFormat => CodeOf(dxf.NumberFormat, styles, regional) is string code
                ? format with { NumberFormatCode = code }
                : format,
            _ => throw new ArgumentOutOfRangeException(nameof(claim), claim.Facet, "Not an FS-04 §6 facet."),
        };
    }
}
