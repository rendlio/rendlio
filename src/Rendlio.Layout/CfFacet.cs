using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The eleven properties a conditional-format rule may claim from a cell (FS-04 §6). dxf content
/// outside this list — font name, size, family and scheme, alignment, protection, the diagonal
/// border — is ignored with FS-04's W2510, which is the §6 composition child's to raise.
/// </summary>
/// <remarks>
/// A facet is claimed <em>whole</em>: §6's composition records the value of the first rule to
/// claim it and leaves every later rule's value for that facet unused. The list is per-property
/// and per-edge rather than "font" and "border", because that is exactly the granularity §6
/// spends — a rule making a cell bold must not clear its italic, and a rule stating a left edge
/// must not clear its right.
/// </remarks>
public enum CfFacet
{
    /// <summary><c>font.bold</c> — the dxf's <c>font/b</c>.</summary>
    FontBold,

    /// <summary><c>font.italic</c> — the dxf's <c>font/i</c>.</summary>
    FontItalic,

    /// <summary><c>font.strike</c> — the dxf's <c>font/strike</c>.</summary>
    FontStrike,

    /// <summary><c>font.underline</c> — the dxf's <c>font/u</c>.</summary>
    FontUnderline,

    /// <summary><c>font.color</c> — the dxf's <c>font/color</c>, already resolved to sRGB.</summary>
    FontColor,

    /// <summary>
    /// <c>fill</c> — the dxf's <c>fill</c>, or the interpolated colour of a matched
    /// <c>colorScale</c>: §6's "a matched colorScale claims the <c>fill</c> facet at its rule's
    /// priority", which is why the two sources compete for one facet rather than for two.
    /// </summary>
    Fill,

    /// <summary><c>border.left</c> — the dxf's <c>border/left</c>.</summary>
    BorderLeft,

    /// <summary><c>border.right</c> — the dxf's <c>border/right</c>.</summary>
    BorderRight,

    /// <summary><c>border.top</c> — the dxf's <c>border/top</c>.</summary>
    BorderTop,

    /// <summary><c>border.bottom</c> — the dxf's <c>border/bottom</c>.</summary>
    BorderBottom,

    /// <summary>
    /// <c>numFmt</c> — the dxf's <c>numFmt</c>, which replaces the format code FS-02 uses to
    /// produce the cell's display text (§6 step 3).
    /// </summary>
    NumberFormat,
}

/// <summary>
/// One facet claimed for one cell, and the rule that claimed it — FS-04 §6 step 2's
/// <c>claimed</c> set, recorded rather than applied.
/// </summary>
/// <param name="Facet">Which of §6's eleven properties this claim covers.</param>
/// <param name="Rule">
/// The rule that claimed it: the first matching rule in priority order that defines the facet, so
/// <see cref="CfRule.Priority"/> is §6's "at its rule's priority" and the record needs no separate
/// member for it.
/// </param>
/// <param name="Dxf">
/// The differential format the value is read from, or <see langword="null"/> when the claim came
/// from a matched <c>colorScale</c> and the colour is §5.8's interpolation rather than a dxf's.
/// Null is therefore a statement about the <em>source</em>, not a missing value.
/// </param>
/// <remarks>
/// <para><b>The claim carries no value.</b> §3 settles <em>which</em> rule owns a facet, and §6
/// settles what that facet's value is — reading a <c>font/u</c> into an underline kind, folding a
/// <c>gradientFill</c> to its first stop (W2511), ignoring the dxf content outside the eleven
/// (W2510) and composing the result over the cell's own resolved style. This record is §3's half:
/// it names the facet, the winning rule and where its value will be read from, which is everything
/// §6 needs and nothing it has not decided yet.</para>
/// <para>Value extraction is deliberately not anticipated with a nullable "value" member either —
/// an always-null member on every claim this front produces would be a shape consumers compile
/// against and then have to have broken to correct.</para>
/// </remarks>
public sealed record CfFacetClaim(CfFacet Facet, CfRule Rule, DxfRecord? Dxf)
{
    /// <summary>The priority the facet was claimed at — §6's "at its rule's priority".</summary>
    public int Priority => Rule.Priority;
}

/// <summary>
/// Which facets a differential format defines (FS-04 §6 step 2's "for each facet its dxf
/// defines"), read off FS-01's record by presence.
/// </summary>
internal static class CfDxfFacets
{
    /// <summary>
    /// The facets <paramref name="dxf"/> claims, in <see cref="CfFacet"/> order.
    /// </summary>
    /// <param name="dxf">A differential format.</param>
    /// <returns>The facets it defines; empty for a dxf that overrides nothing.</returns>
    /// <remarks>
    /// Presence, never value: FS-01's <see cref="DxfFont"/> and <see cref="DxfBorder"/> are
    /// per-property nullable precisely so that <c>&lt;font&gt;&lt;b/&gt;&lt;/font&gt;</c> claims
    /// bold and says nothing whatever about italic. A <see cref="DxfFont.None"/> — the reading of
    /// <c>&lt;font/&gt;</c> — is an element the file wrote that claims no facet, and it comes back
    /// empty here for that reason rather than by accident.
    /// </remarks>
    internal static IEnumerable<CfFacet> Of(DxfRecord dxf)
    {
        ArgumentNullException.ThrowIfNull(dxf);

        if (dxf.Font is DxfFont font)
        {
            if (font.Bold is not null)
            {
                yield return CfFacet.FontBold;
            }

            if (font.Italic is not null)
            {
                yield return CfFacet.FontItalic;
            }

            if (font.Strike is not null)
            {
                yield return CfFacet.FontStrike;
            }

            if (font.Underline is not null)
            {
                yield return CfFacet.FontUnderline;
            }

            if (font.Color is not null)
            {
                yield return CfFacet.FontColor;
            }
        }

        if (dxf.Fill is not null)
        {
            yield return CfFacet.Fill;
        }

        if (dxf.Border is DxfBorder border)
        {
            if (border.Left is not null)
            {
                yield return CfFacet.BorderLeft;
            }

            if (border.Right is not null)
            {
                yield return CfFacet.BorderRight;
            }

            if (border.Top is not null)
            {
                yield return CfFacet.BorderTop;
            }

            if (border.Bottom is not null)
            {
                yield return CfFacet.BorderBottom;
            }
        }

        if (dxf.NumberFormat is not null)
        {
            yield return CfFacet.NumberFormat;
        }
    }
}
