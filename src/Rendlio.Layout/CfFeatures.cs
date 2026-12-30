using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// Recording a feature occurrence against "the rule's own kind" — FS-04's Feature-registry table
/// read as a dispatch, so a call site that has to report a rule it refused never picks an id by
/// hand.
/// </summary>
/// <remarks>
/// <para>The table is FS-04's ("Feature registry entries"), not this file's: each row below is one
/// rule shape from it. The four rows with no <c>@type</c> of their own — <c>F-CF-cellis-expr</c>,
/// <c>F-CF-icon-custom</c>, <c>F-CF-dxf</c> and <c>F-CF-pivot</c> — are recorded by the sections
/// that detect them (§5.1's recalc operands, §5.10's <c>x14:cfIcon</c>, §6's composition and
/// §Scope's <c>@pivot</c>) rather than by a rule type, so they are not here.</para>
/// <para><b>Why a dispatch and not a <c>CfRuleType → string</c> lookup.</b> RENDLIO003 (FS-00 §9)
/// requires the id at the call site to be a <c>Features.*</c> constant or a parameter already
/// carrying <see cref="FeatureIdAttribute"/> — "a renamed registry entry must break its use sites
/// at the next build, and only a constant reference does that". A method returning a computed
/// string would satisfy neither, so the constants stay written out and the <em>status, location
/// and detail</em> travel instead.</para>
/// </remarks>
internal static class CfFeatures
{
    /// <summary>Records one occurrence against the feature FS-04's registry gives a rule type.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="type">The rule's <c>@type</c>.</param>
    /// <param name="status">The status to record.</param>
    /// <param name="location">Where the rule is.</param>
    /// <param name="detail">FS-09 §3's detail text; none for a rule that is rendered as it is stated.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="type"/> is not one of §5's eighteen values.
    /// </exception>
    internal static void Report(
        ReportBuilder report,
        CfRuleType type,
        FeatureStatus status,
        ReportLocation location,
        string? detail = null)
    {
        switch (type)
        {
            case CfRuleType.CellIs:
                Add(Features.F_CF_Cellis);
                break;

            case CfRuleType.ContainsText:
            case CfRuleType.NotContainsText:
            case CfRuleType.BeginsWith:
            case CfRuleType.EndsWith:
                Add(Features.F_CF_TextMatch);
                break;

            case CfRuleType.ContainsBlanks:
            case CfRuleType.NotContainsBlanks:
                Add(Features.F_CF_Blanks);
                break;

            case CfRuleType.ContainsErrors:
            case CfRuleType.NotContainsErrors:
                Add(Features.F_CF_Errors);
                break;

            case CfRuleType.DuplicateValues:
            case CfRuleType.UniqueValues:
                Add(Features.F_CF_DupUnique);
                break;

            case CfRuleType.Top10:
                Add(Features.F_CF_Top10);
                break;

            case CfRuleType.AboveAverage:
                Add(Features.F_CF_AboveAvg);
                break;

            case CfRuleType.TimePeriod:
                Add(Features.F_CF_TimePeriod);
                break;

            case CfRuleType.ColorScale:
                Add(Features.F_CF_ColorScale);
                break;

            case CfRuleType.DataBar:
                Add(Features.F_CF_DataBar);
                break;

            case CfRuleType.IconSet:
                Add(Features.F_CF_IconSet);
                break;

            case CfRuleType.Expression:
                Add(Features.F_CF_Expression);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "Not an FS-04 §5 rule type.");
        }

        void Add([FeatureId] string featureId) => report.Add(featureId, status, location, detail);
    }
}
