using Rendlio.Model;
using Rendlio.NumberFormats;

namespace Rendlio.Layout;

/// <summary>
/// One cell's values for FS-04 §6's facets — the cell's base resolved style before
/// conditional formatting, and the composed result after it.
/// </summary>
/// <remarks>
/// <para><b>One type for both ends of §6 step 3</b> ("apply the claimed facets over the cell's base
/// resolved style"), because the step's input and its output are the same values: a base is
/// a composition no rule claimed anything from. A second record would carry the same members under
/// different names and let the two drift.</para>
/// <para><b>The members are in <see cref="CfFacet"/> order</b>, and <paramref name="Fill"/> stands for
/// the three facets of a fill, which paint one colour.</para>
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
/// <c>fill</c> — the cell's own, or what the rules make of it (<see cref="CfComposition.FillOver"/>). What
/// it paints is its <see cref="Rendlio.Model.Fill.M1Solid"/>.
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
    Fill Fill,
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
/// to its first stop (W2511) and dxf content outside the facets (W2510) — are facts about a
/// <em>rule's dxf</em>, true before any cell is looked at, so they are raised once per rule while
/// the sheet's rules are collected (see <see cref="CfDxfReport"/>). Raising them here would
/// multiply one sentence about one dxf by the number of cells the rule covers.</para>
/// <para>Pure and deterministic: no clock, no environment, no culture (FS-00 §3 R4).</para>
/// </remarks>
public static class CfComposition
{
    /// <summary>
    /// The cell's base values for the facets — FS-01 §6.2's effective format, read out one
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

        return new CfCellFormat(
            font.Bold,
            font.Italic,
            font.Strike,
            font.Underline,
            font.Color,
            format.FillId >= 0 && format.FillId < styles.Fills.Count ? styles.Fills[format.FillId] : Fill.None,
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
    /// The three facets of a fill are composed together, because what one of them paints depends on the
    /// other two; every other facet stands alone.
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

        return composed with { Fill = FillOver(baseFormat.Fill, resolved) };
    }

    /// <summary>What a cell is filled with once its rules have said what they state of a fill (§6).</summary>
    /// <param name="own">The cell's own fill; <see cref="Fill.None"/> for none.</param>
    /// <param name="resolved">What the rules decided for the cell.</param>
    /// <returns>
    /// The fill, spelled as a cell's own: a solid one is its foreground. <paramref name="own"/> itself when
    /// no rule states any part of a fill.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// <para><b>The pattern, its colour and the colour behind it are claimed one at a time</b>, and each
    /// that no rule states is the cell's own. Measured over five fills of a cell's own, thirteen spellings
    /// of a dxf's and forty-three lists of rules (build 16.0.20625, sheets <c>HatchOwn</c>,
    /// <c>HatchTwo</c>, <c>HatchMore</c> and <c>HatchNone</c>).</para>
    /// <para>Two shapes do not follow from that. A rule's <c>none</c> clears the cell, but not where another
    /// rule states the colour alone; and it does clear a colour scale, unless it states a colour of its own.
    /// And a gradient gives way to a colour scale that came before it.</para>
    /// <para>§6: "<c>gradientFill</c> in a dxf → solid fill of the <b>first</b> gradient stop, W2511" — the
    /// first <c>stop</c> child, which is not FS-01 §6.5's midpoint. A gradient without a usable stop paints
    /// nothing, as there (OPEN-29).</para>
    /// </remarks>
    internal static Fill FillOver(Fill own, CfResolvedFacets resolved)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(resolved);

        CfFacetClaim? colour = resolved.Claim(CfFacet.Fill);
        CfFacetClaim? pattern = resolved.Claim(CfFacet.FillPattern);
        CfFacetClaim? lines = resolved.Claim(CfFacet.FillPatternColor);
        if (colour is null && pattern is null && lines is null)
        {
            return own;
        }

        bool scale = colour?.ScaleFill is not null;
        DxfFill? stated = pattern?.Dxf?.Fill;
        if (stated?.Gradient is Fill.Gradient gradient)
        {
            if (!scale)
            {
                return gradient.Stops.Count == 0 ? Fill.None : Solid(gradient.Stops[0].Color);
            }

            stated = null;
        }

        if (stated?.Pattern is PatternType.None)
        {
            bool scaled = resolved.Matched.Any(static rule => rule.Type == CfRuleType.ColorScale);
            bool colourAlone = scale || colour?.Dxf?.Fill is { Pattern: null, Gradient: null };
            if (!colourAlone || (scaled && stated.Background is null))
            {
                return Fill.None;
            }

            stated = null;
        }

        // The cell's own three parts. A solid fill is its foreground, and a gradient has none of them.
        (PatternType type, Rgba line, Rgba? behind) = own switch
        {
            Fill.Pattern { Type: PatternType.None } => (PatternType.Solid, Rgba.Black, Rgba.White),
            Fill.Pattern { Type: PatternType.Solid } solid => (PatternType.Solid, Rgba.Black, solid.Foreground),
            Fill.Pattern hatch => (hatch.Type, hatch.Foreground, hatch.Background),
            _ => (PatternType.Solid, Rgba.Black, (Rgba?)null),
        };

        type = stated?.Pattern ?? type;
        line = (lines?.Dxf?.Fill is { Pattern: not PatternType.None } drawn ? drawn.Foreground : null)
            ?? (stated is null ? line : Rgba.Black);
        Rgba back = colour?.ScaleFill
            ?? colour?.Dxf?.Fill?.Background
            ?? behind
            ?? (type == PatternType.Solid ? Rgba.Black : Rgba.White);

        return type == PatternType.Solid ? Solid(back) : new Fill.Pattern(type, line, back);

        static Fill.Pattern Solid(Rgba colour) => new(PatternType.Solid, colour, Rgba.White);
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
    /// <see cref="CfFacet.NumberFormat"/> does <b>not</b> take that shape: a <c>numFmt</c> may
    /// legitimately state no code (see <see cref="CodeOf"/>).
    /// </remarks>
    private static CfCellFormat Apply(
        CfCellFormat format,
        CfFacetClaim claim,
        StyleTable styles,
        RegionalComposition? regional)
    {
        // A colour scale's claim carries no dxf, and is a fill's.
        if (claim.Dxf is not DxfRecord dxf)
        {
            return format;
        }

        return claim.Facet switch
        {
            CfFacet.FontBold => format with { Bold = dxf.Font?.Bold ?? format.Bold },
            CfFacet.FontItalic => format with { Italic = dxf.Font?.Italic ?? format.Italic },
            CfFacet.FontStrike => format with { Strike = dxf.Font?.Strike ?? format.Strike },
            CfFacet.FontUnderline => format with { Underline = dxf.Font?.Underline ?? format.Underline },
            CfFacet.FontColor => format with { FontColor = dxf.Font?.Color ?? format.FontColor },
            CfFacet.Fill or CfFacet.FillPattern or CfFacet.FillPatternColor => format,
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
