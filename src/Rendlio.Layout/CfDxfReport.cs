using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// What FS-04 §6 owes the compat report about one rule's differential format: the content it does
/// not compose (<b>W2510</b>), the gradient it folds to a solid (<b>W2511</b>), and the
/// <c>F-CF-dxf</c> occurrence that grades the composition.
/// </summary>
/// <remarks>
/// <para><b>Once per rule, not once per cell.</b> "This dxf carries an alignment" and "this dxf's
/// fill is a gradient" are facts about the differential format, true before any cell is looked at
/// and unable to become false at one — the same shape as §3 step 6's W2504, which FS-04 already
/// fires once per rule. A rule covering ten thousand cells owes the report one entry per ignored
/// facet, not ten thousand, and that is also what keeps the occurrence count equal to the number
/// of <em>rules</em> whose formatting deviated.</para>
/// <para><b>Per rule and not per dxf</b>, because two rules may share a <c>@dxfId</c> and each of
/// them formats cells incompletely; one entry between them would name one range and say nothing
/// about the other. Locations are what separate the occurrences (FS-09 §6), which is why the
/// <c>approximated</c> detail below is one fixed sentence rather than a per-rule summary:
/// <see cref="ReportBuilder.Add"/> keeps the first detail of an aggregate and drops the rest.</para>
/// </remarks>
internal static class CfDxfReport
{
    /// <summary>
    /// FS-09 §3 detail for a dxf whose composition deviates from the file — §6's two admitted
    /// deviations, named together because the entry aggregates over both.
    /// </summary>
    internal const string DeviationDetail =
        "conditional-format differential content FS-04 §6 does not compose faithfully: a dxf's "
        + "gradientFill is painted as the solid colour of its first stop, and dxf content outside "
        + "§6's eleven claimable facets is ignored; the W2510/W2511 warnings name which applied where";

    /// <summary>
    /// The dxf font's <c>name</c> — §6's "font name". The names are spelt the way §6 spells the
    /// eleven facets it <em>does</em> claim, dotted and group-first, so that W2510's "dxf facet
    /// '{facet}'" and §6's own facet list read in one vocabulary.
    /// </summary>
    internal const string FontName = "font.name";

    /// <summary>The dxf font's <c>sz</c> — §6's "font … size".</summary>
    internal const string FontSize = "font.size";

    /// <summary>The dxf font's <c>family</c>.</summary>
    internal const string FontFamily = "font.family";

    /// <summary>The dxf font's <c>scheme</c>.</summary>
    internal const string FontScheme = "font.scheme";

    /// <summary>The dxf font's <c>vertAlign</c> — outside §6's eleven; see the remarks on <see cref="FontName"/>.</summary>
    internal const string FontVertAlign = "font.vertAlign";

    /// <summary>The dxf font's <c>charset</c> — outside §6's eleven, likewise.</summary>
    internal const string FontCharset = "font.charset";

    /// <summary>The dxf's <c>alignment</c> child.</summary>
    internal const string Alignment = "alignment";

    /// <summary>The dxf's <c>protection</c> child.</summary>
    internal const string Protection = "protection";

    /// <summary>The dxf border's <c>diagonal</c> and its two flags.</summary>
    internal const string BorderDiagonal = "border.diagonal";

    /// <summary>
    /// The names of the content <paramref name="dxf"/> states that §6 does not compose, in §6's
    /// own order.
    /// </summary>
    /// <param name="dxf">A differential format.</param>
    /// <returns>The ignored facet names; empty for a dxf whose content is all inside the eleven.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dxf"/> is null.</exception>
    /// <remarks>
    /// <para><b>Two of these are not in §6's parenthetical, and belong here anyway.</b> The rule is
    /// "dxf content outside these is ignored with W2510"; the parenthetical that follows it — "font
    /// name/size/family/scheme, alignment, protection, diagonal borders" — enumerates the content
    /// §6.4 makes prominent rather than everything a <c>CT_Font</c> admits. A <c>vertAlign</c> and
    /// a <c>charset</c> are outside the eleven facets exactly as a <c>name</c> is, and passing over
    /// them would drop file content in silence, which FS-00 §3 R2 forbids more clearly than §6's
    /// list admits them.</para>
    /// <para><b>The diagonal is one name for three members.</b> §6 ignores "diagonal borders" as
    /// one thing, and FS-01 §6.6 makes the <c>diagonal</c> element and the <c>@diagonalUp</c> /
    /// <c>@diagonalDown</c> flags one thing too — the flags state which diagonal <em>would</em> be
    /// drawn and draw nothing on their own — so a dxf stating any of the three has its diagonal
    /// ignored once rather than up to three times.</para>
    /// <para>Presence, never value, for the reason <see cref="CfDxfFacets.Of"/> gives about the
    /// other side of the same record: a member the dxf did not state is not content it ignored.
    /// </para>
    /// </remarks>
    internal static IEnumerable<string> IgnoredBy(DxfRecord dxf)
    {
        ArgumentNullException.ThrowIfNull(dxf);

        if (dxf.Font is DxfFont font)
        {
            if (font.Name is not null)
            {
                yield return FontName;
            }

            if (font.SizePt is not null)
            {
                yield return FontSize;
            }

            if (font.Family is not null)
            {
                yield return FontFamily;
            }

            if (font.Scheme is not null)
            {
                yield return FontScheme;
            }

            if (font.VertAlign is not null)
            {
                yield return FontVertAlign;
            }

            if (font.Charset is not null)
            {
                yield return FontCharset;
            }
        }

        if (dxf.Alignment is not null)
        {
            yield return Alignment;
        }

        if (dxf.Protection is not null)
        {
            yield return Protection;
        }

        if (dxf.Border is DxfBorder border
            && (border.Diagonal is not null || border.DiagonalUp is not null || border.DiagonalDown is not null))
        {
            yield return BorderDiagonal;
        }
    }

    /// <summary>Whether §6 folds this dxf's fill to a first stop, which is W2511's subject.</summary>
    /// <param name="dxf">A differential format.</param>
    /// <returns>Whether its <c>fill</c> is a <c>gradientFill</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dxf"/> is null.</exception>
    internal static bool FoldsAGradient(DxfRecord dxf)
    {
        ArgumentNullException.ThrowIfNull(dxf);
        return dxf.Fill is Fill.Gradient;
    }

    /// <summary>
    /// Reports one rule's differential format: W2510 per ignored facet, W2511 for a gradient fill,
    /// and the <c>F-CF-dxf</c> occurrence that says whether §6 composed it faithfully.
    /// </summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="sheetName">The sheet the rule is on.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="dxf">
    /// The format its <c>@dxfId</c> resolved to, or <see langword="null"/> when the rule claims
    /// none or the index addressed no record (§3 step 6, already W2504).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> or <paramref name="rule"/> is null.</exception>
    /// <remarks>
    /// <para><b>Only for the rule kinds whose dxf is read.</b> §7's pipeline claims dxf facets in
    /// its <c>default</c> arm alone: a <c>colorScale</c>, a <c>dataBar</c> and an <c>iconSet</c>
    /// each render from their own element and never consult a differential format, so a
    /// <c>@dxfId</c> on one of them composes nothing and there is nothing for §6 to have
    /// approximated. Grading such a rule <c>rendered</c> would vouch for a composition that never
    /// happened.</para>
    /// <para><b>A dxf that states nothing is not an occurrence.</b> <c>&lt;dxf/&gt;</c>, and a
    /// <c>&lt;dxf&gt;&lt;font/&gt;&lt;/dxf&gt;</c> whose font claims no member, override nothing
    /// and ignore nothing; counting them would put a number in the report that no formatting
    /// stands behind. The test is content rather than <see cref="DxfRecord.ClaimsNothing"/>, which
    /// answers about the five child elements and not about what they said.</para>
    /// </remarks>
    internal static void Report(ReportBuilder report, string sheetName, CfRule rule, DxfRecord? dxf)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(rule);

        if (dxf is null || !ComposesADxf(rule.Type))
        {
            return;
        }

        ReportLocation location = CfRanges.Locate(sheetName, rule.Ranges);
        bool deviates = false;

        foreach (string facet in IgnoredBy(dxf))
        {
            CfWarnings.Warn(report, CfWarnings.DxfFacetNotApplicable, [facet], location);
            deviates = true;
        }

        if (FoldsAGradient(dxf))
        {
            CfWarnings.Warn(report, CfWarnings.DxfGradientFillApproximated, [], location);
            deviates = true;
        }

        if (!deviates && !CfDxfFacets.Of(dxf).Any())
        {
            return;
        }

        // FS-09 §3: `approximated` is "rendered, but a documented deviation applies", which is what
        // W2510 and W2511 each are — the dxf's own content did not reach the cell as written. A
        // composition with neither is faithful per §6, so it is `rendered` and carries no detail.
        report.Add(
            Features.F_CF_Dxf,
            deviates ? FeatureStatus.Approximated : FeatureStatus.Rendered,
            location,
            deviates ? DeviationDetail : null);
    }

    /// <summary>Whether §7's pipeline claims dxf facets for a rule of this kind.</summary>
    private static bool ComposesADxf(CfRuleType type) =>
        type is not (CfRuleType.ColorScale or CfRuleType.DataBar or CfRuleType.IconSet);
}
