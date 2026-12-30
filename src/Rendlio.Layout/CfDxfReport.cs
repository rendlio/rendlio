using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// What FS-04 §6 owes the compat report about one rule's differential format: the content it does
/// not compose (<b>W2510</b>), the gradient it folds to a solid (<b>W2511</b>), the hatch it blends to one
/// colour (FS-01's <b>W2003</b>), what FS-01 §6.3's
/// ladder made of a format code it claims by <c>@numFmtId</c> alone (<b>W2001</b> / <b>W2103</b> /
/// <b>W2112</b> / <b>W2113</b>), and the <c>F-CF-dxf</c> occurrence that grades the composition.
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
/// <para><b>Some of the codes are not FS-04's.</b> A <c>numFmt</c> claiming a facet by
/// <c>@numFmtId</c> alone is resolved through FS-01 §6.3's ladder (see
/// <see cref="CfComposition.CodeOf"/>), and that ladder's own reporting arms are FS-01's
/// <b>W2001</b>, FS-02 §16's <b>W2103</b> and FS-02 §16.3's <b>W2112</b> — what
/// <see cref="NumberFormatOrigin"/> and <see cref="EffectiveNumberFormat.MachineComposed"/> between
/// them name as "what the caller owes". FS-04's table has no row for a substituted format code and
/// inventing one would be a second code for one fact; see
/// <see cref="WarnReportableNumberFormat"/> for why this front is the caller that pays, and
/// <see cref="ReportableNumberFormat"/> for why only the first two of the three also grade
/// <c>F-CF-dxf</c>.</para>
/// </remarks>
internal static class CfDxfReport
{
    /// <summary>
    /// FS-09 §3 detail for a dxf whose composition deviates from the file — §6's three admitted
    /// deviations, which their warnings name one by one because the entry aggregates over all of
    /// them.
    /// </summary>
    internal const string DeviationDetail =
        "a part of the format a conditional-formatting rule sets is not drawn as the file states it; "
        + "the W2003/W2510/W2511/W2001/W2103 warnings name the parts (FS-04 §6)";

    /// <summary>
    /// The dxf font's <c>name</c> — §6's "font name". The names are spelt the way §6 spells the
    /// facets it <em>does</em> claim, dotted and group-first, so that W2510's "dxf facet
    /// '{facet}'" and §6's own facet list read in one vocabulary.
    /// </summary>
    internal const string FontName = "font.name";

    /// <summary>The dxf font's <c>sz</c> — §6's "font … size".</summary>
    internal const string FontSize = "font.size";

    /// <summary>The dxf font's <c>family</c>.</summary>
    internal const string FontFamily = "font.family";

    /// <summary>The dxf font's <c>scheme</c>.</summary>
    internal const string FontScheme = "font.scheme";

    /// <summary>The dxf font's <c>vertAlign</c> — outside §6's facets; see the remarks on <see cref="FontName"/>.</summary>
    internal const string FontVertAlign = "font.vertAlign";

    /// <summary>The dxf font's <c>charset</c> — outside §6's facets, likewise.</summary>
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
    /// <returns>The ignored facet names; empty for a dxf whose content is all inside the facets.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dxf"/> is null.</exception>
    /// <remarks>
    /// <para><b>Two of these are not in §6's parenthetical, and belong here anyway.</b> The rule is
    /// "dxf content outside these is ignored with W2510"; the parenthetical that follows it — "font
    /// name/size/family/scheme, alignment, protection, diagonal borders" — enumerates the content
    /// §6.4 makes prominent rather than everything a <c>CT_Font</c> admits. A <c>vertAlign</c> and
    /// a <c>charset</c> are outside the facets exactly as a <c>name</c> is, and passing over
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
        return dxf.Fill?.Gradient is not null;
    }

    /// <summary>
    /// The <c>@patternType</c> of a dxf's hatched fill, which FS-01 §6.5 blends to one colour, or
    /// <see langword="null"/> when its fill is solid, none or a gradient.
    /// </summary>
    /// <param name="dxf">A differential format.</param>
    /// <returns>The type as the file spells it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dxf"/> is null.</exception>
    /// <remarks>
    /// The same hatch as a cell's own is the reader's W2003. A dxf's is said here, for the reason the
    /// gradient's is: only this front knows that a rule reaches it.
    /// </remarks>
    internal static string? HatchOf(DxfRecord dxf)
    {
        ArgumentNullException.ThrowIfNull(dxf);
        return dxf.Fill?.Pattern is PatternType type && PatternFills.IsApproximated(type)
            ? char.ToLowerInvariant(type.ToString()[0]) + type.ToString()[1..]
            : null;
    }

    /// <summary>
    /// Reports one rule's differential format: W2510 per ignored facet, W2511 for a gradient fill, W2003
    /// for a hatched one,
    /// W2001 or W2103 for a format code §6.3's ladder substituted, and the <c>F-CF-dxf</c>
    /// occurrence that says whether §6 composed it faithfully.
    /// </summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="sheetName">The sheet the rule is on.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="dxf">
    /// The format its <c>@dxfId</c> resolved to, or <see langword="null"/> when the rule claims
    /// none or the index addressed no record (§3 step 6, already W2504).
    /// </param>
    /// <param name="styles">
    /// The workbook's style table, for the <c>numFmts</c> half of FS-01 §6.3's ladder — the same
    /// table, and so the same answer, <see cref="CfComposition.CodeOf"/> takes the value from.
    /// </param>
    /// <param name="regional">
    /// The run's <c>--regional-profile</c> composition (FS-02 §16.4): the ladder's other input, and
    /// the same value <see cref="CfComposition.CodeOf"/> is given.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="report"/>, <paramref name="rule"/> or <paramref name="styles"/> is null.
    /// </exception>
    /// <remarks>
    /// <para><b>Only for the rule kinds whose dxf §7 composes.</b> §7's pipeline claims dxf facets
    /// in its <c>default</c> arm alone, and a <c>colorScale</c>, a <c>dataBar</c> and an
    /// <c>iconSet</c> each render from their own element and never consult a differential format —
    /// so a <c>@dxfId</c> on one of those three composes nothing and there is nothing for §6 to have
    /// approximated. Grading it <c>rendered</c> would vouch for a composition that never
    /// happened.</para>
    /// <para><b>An <c>expression</c> rule is <em>not</em> one of them, and that is this front's
    /// change.</b> §5.11 evaluates the rule through the external engine and §7 then takes it down the
    /// <c>default</c> arm like any other non-visual kind, so its dxf is composed and this id owes the
    /// report an entry for it. What must not happen is grading a rule that did <em>not</em> run, and
    /// the caller is what stops it: <see cref="CfRuleCollection"/> skips the rest of the reporting
    /// pass for a rule the preflight refused, so a dxf beside an <c>F-CF-expression</c>
    /// <c>unsupported</c> is still never graded.</para>
    /// <para><b>The test is the kind, and the per-rule refusals are the caller's.</b> §5.1's and
    /// §5.4's per-<em>rule</em> refusals (W2501, W2505 and W2502's three constructs) do
    /// not belong in a predicate over kinds — a <c>cellIs</c> whose operand the preflight refused is
    /// withheld while its neighbour of the same kind is applied — so they are settled on the rule's
    /// own resolution before this is called, not here.</para>
    /// <para><b>A dxf that states nothing is not an occurrence.</b> <c>&lt;dxf/&gt;</c>, and a
    /// <c>&lt;dxf&gt;&lt;font/&gt;&lt;/dxf&gt;</c> whose font claims no member, override nothing
    /// and ignore nothing; counting them would put a number in the report that no formatting
    /// stands behind. The test is content rather than <see cref="DxfRecord.ClaimsNothing"/>, which
    /// answers about the five child elements and not about what they said.</para>
    /// </remarks>
    internal static void Report(
        ReportBuilder report,
        string sheetName,
        CfRule rule,
        DxfRecord? dxf,
        StyleTable styles,
        RegionalComposition? regional = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(styles);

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

        if (HatchOf(dxf) is string hatch)
        {
            report.Warn(ParseWarnings.PatternFillApproximated, WarningSeverity.Info, [hatch], location);
            deviates = true;
        }

        if (ReportableNumberFormat(dxf, styles, regional) is EffectiveNumberFormat reportable)
        {
            WarnReportableNumberFormat(report, reportable, location);

            // A machine-composed pin is NOT a deviation of this dxf's composition and must not
            // grade F-CF-dxf: the dxf asked for an id and got that id's code, so nothing of its own
            // content failed to reach the cell. FS-02 §16.3 calls the pin no approximation anywhere,
            // so W2112 rides alone here as it does for a cell — FS-02 §1's "Status = null, and the
            // warning alone, which is still a ReportBuilder entry at the decision point". Grading it
            // would put every dated CF rule in the report as an approximated *composition*, which is
            // a different and false claim.
            deviates |= reportable.Origin
                is NumberFormatOrigin.Approximated or NumberFormatOrigin.Unknown;
        }

        if (!deviates && !CfDxfFacets.Of(dxf).Any())
        {
            return;
        }

        // FS-09 §3: `approximated` is "rendered, but a documented deviation applies", which is what
        // each of the three is — the dxf's own content did not reach the cell as written. A
        // composition with none of them is faithful per §6, so it is `rendered` and carries no
        // detail.
        report.Add(
            Features.F_CF_Dxf,
            deviates ? FeatureStatus.Approximated : FeatureStatus.Rendered,
            location,
            deviates ? DeviationDetail : null);
    }

    /// <summary>Whether §7's pipeline composes a dxf for a rule of this kind.</summary>
    private static bool ComposesADxf(CfRuleType type) =>
        type is not (CfRuleType.ColorScale
            or CfRuleType.DataBar
            or CfRuleType.IconSet);

    /// <summary>
    /// The effective format for a <c>numFmt</c> claiming its code by <c>@numFmtId</c> alone, when
    /// FS-01 §6.3's ladder answered with something this front must report — or
    /// <see langword="null"/> when it answered silently.
    /// </summary>
    /// <param name="dxf">A differential format.</param>
    /// <param name="styles">The workbook's style table.</param>
    /// <param name="regional">The run's regional composition.</param>
    /// <returns>The reportable resolution, or <see langword="null"/>.</returns>
    /// <remarks>
    /// <para>The guard is <see cref="CfComposition.CodeOf"/>'s, member for member: a stated
    /// <c>@formatCode</c> wins over the id beside it, so an id the ladder would have answered for
    /// is not consulted and there is nothing to report.</para>
    /// <para><b>Two unlike reasons reach the non-null return, and conflating them is the mistake
    /// this wording exists to prevent.</b> Either the ladder <em>substituted</em> a code the file
    /// did not ask for — <see cref="NumberFormatOrigin.Unknown"/>, no table naming the id, and
    /// <see cref="NumberFormatOrigin.Approximated"/>, a reserved id taking the code of the id FS-02
    /// §16.2 aliases it onto — or it answered with §16's pinned code and that code is
    /// machine-composed, where nothing was substituted for want of data and one of several equally
    /// real answers was chosen (§16.3). <see cref="WarnReportableNumberFormat"/> decides which
    /// codes each earns; <see cref="Report"/> grades <c>F-CF-dxf</c> for the substituting reasons
    /// only, because only those are a deviation of this dxf's own composition.</para>
    /// <para>So <see cref="NumberFormatOrigin.BuiltIn"/> is no longer wholly silent — it is silent
    /// exactly when its pinned code is not machine-composed. The one arm that is always silent is
    /// <see cref="NumberFormatOrigin.Custom"/>: the workbook's own table answering (§6.3 step 1,
    /// valid per ECMA-376 and warning-free even where it redefines a built-in id).</para>
    /// </remarks>
    private static EffectiveNumberFormat? ReportableNumberFormat(
        DxfRecord dxf,
        StyleTable styles,
        RegionalComposition? regional)
    {
        if (dxf.NumberFormat is not DxfNumberFormat numberFormat
            || numberFormat.Code is not null
            || numberFormat.Id is not int id)
        {
            return null;
        }

        EffectiveNumberFormat effective = BuiltInFormatCodes.Resolve(styles.NumberFormats, id, regional);

        return effective.Origin is NumberFormatOrigin.Approximated or NumberFormatOrigin.Unknown
            || effective.MachineComposed
                ? effective
                : null;
    }

    /// <summary>Raises the ladder's own codes for a reportable <c>@numFmtId</c>.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="effective">A resolution the ladder substituted for, composed from the machine,
    /// or both.</param>
    /// <param name="location">The rule's range.</param>
    /// <remarks>
    /// <para><b>Why this front pays a debt FS-02 §5's carrier table books elsewhere.</b> That row
    /// puts W2103's reserved-id half in <c>Rendlio.Ooxml</c>, "once per distinct
    /// <c>numFmtId</c> per conversion", and <c>StyleTableReader</c> does exactly that — for the
    /// ids <c>cellXfs</c> references. A dxf's id is not one of them and cannot become one: the
    /// style read cannot tell a dxf a CF rule uses from a dxf a table style uses, and recording
    /// every dxf's id there would warn about substitutions that never reach a cell, which is the
    /// same argument that keeps <c>cellStyleXfs</c> out of that set. Only §6 knows, so §6 pays.
    /// Recorded as FS-04 <b>Open 25</b>.</para>
    /// <para><b>Per rule, which is the cadence that row does not give.</b> Two rules may share a
    /// <c>@dxfId</c>, and each substitutes the same code over a different range; one entry between
    /// them would name one range and say nothing about the other — the argument this type's own
    /// remarks give for W2510 and W2511, and the reason a CF-side "once per id" would report less
    /// than the style-table side does, not more.</para>
    /// <para>The codes, the wording and the severities are the publishing modules' own —
    /// <c>ParseWarnings</c> for FS-01's row and <c>NumberFormatMessages</c> for FS-02's — so this
    /// call site holds no second copy of either table. W2001's severity is spelt here for the one
    /// reason <c>StyleTableReader</c> spells it: FS-01's table is a document, not a type.</para>
    /// </remarks>
    private static void WarnReportableNumberFormat(
        ReportBuilder report,
        EffectiveNumberFormat effective,
        ReportLocation location)
    {
        if (effective.Origin == NumberFormatOrigin.Unknown)
        {
            report.Warn(ParseWarnings.UnknownNumberFormatId, WarningSeverity.Warn, [effective.Id], location);
            return;
        }

        if (effective.Origin == NumberFormatOrigin.Approximated)
        {
            report.Warn(
                NumberFormatWarnings.BuiltInApproximated,
                NumberFormatMessages.Severity(NumberFormatWarnings.BuiltInApproximated),
                [effective.Id, effective.Code],
                location);
        }

        // Not an `else`: FS-02 §16.3 makes the two independent, and a reserved id that aliases a
        // machine-composed one earns both. This front resolves ids the style read cannot reach
        // (see the remarks above), so leaving W2112 out here would make §16.3's rule — stated over
        // id → code resolution, not over one caller — false about a dxf's numFmtId.
        //
        // §16.4 answers the same question the other way when the run states a profile: the code came
        // from the profile, W2113 says so and names it, and W2112 — which says a pin was taken for
        // want of the machine's answer — would be false. The two are exclusive (FS-02 §5).
        if (effective.ComposedFrom is string profile)
        {
            report.Warn(
                NumberFormatWarnings.BuiltInProfileComposed,
                NumberFormatMessages.Severity(NumberFormatWarnings.BuiltInProfileComposed),
                [effective.Id, profile, effective.Code],
                location);
        }
        else if (effective.MachineComposed)
        {
            report.Warn(
                NumberFormatWarnings.BuiltInMachineComposed,
                NumberFormatMessages.Severity(NumberFormatWarnings.BuiltInMachineComposed),
                [effective.Id, effective.Code],
                location);
        }
    }
}
