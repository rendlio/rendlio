using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// Why FS-04 §4 will not resolve one <c>cfvo</c>, and what the warning it owes says.
/// </summary>
/// <param name="Code">
/// <see cref="CfWarnings.OperandNotLiteralOrCellRef"/> (W2501) or
/// <see cref="CfWarnings.MalformedCfvo"/> (W2505) — §4 splits the two by cfvo type.
/// </param>
/// <param name="MessageArgument">
/// The single hole the row's template takes: W2501's <c>{formula}</c> or W2505's <c>{detail}</c>.
/// </param>
internal readonly record struct CfCfvoRefusal(string Code, string MessageArgument);

/// <summary>
/// FS-04 §4's cfvo resolution: which <c>cfvo</c> a rule cannot use, and what the rest resolve to
/// against the rule's own statistics.
/// </summary>
/// <remarks>
/// <para><b>Two questions, deliberately separate.</b> <see cref="Refusal"/> is a function of the
/// cfvo alone and is answered when the sheet's rules are collected — the cadence §3 step 6 already
/// uses for W2504, and the reason a rule covering ten thousand cells owes the report one entry.
/// <see cref="Resolve"/> needs the statistics and therefore waits for §7's lazy slot. Keeping them
/// apart is what lets a malformed cfvo be reported without forcing a walk of the sheet for a rule
/// that is not going to be applied.</para>
/// <para><b>The parse has already decided parseability.</b> FS-04 §2 makes <c>Cfvo.Val</c> null for
/// <c>min</c>/<c>max</c>/<c>autoMin</c>/<c>autoMax</c>, which take no value, and null on the other
/// four means "the element stated no number this reader could use". §4 splits that null by type: on
/// a <c>formula</c> it is the "not a bare numeric literal" case and the whole rule is unsupported
/// (W2501); on <c>num</c>/<c>percent</c>/<c>percentile</c> it is the "missing/non-numeric
/// <c>@val</c>" case (W2505). Nothing here re-reads the attribute text — there is none to re-read,
/// and re-deciding it would be a second grammar drifting from FS-01's.</para>
/// </remarks>
internal static class CfCfvo
{
    /// <summary>
    /// FS-09 §3 detail for a rule refused because a <c>formula</c> cfvo carries a relative reference
    /// — FS-04 §4's <b>Open 44</b> fallback, the one cfvo refusal this front still takes itself.
    /// </summary>
    internal const string FormulaDetail =
        "a formula conditional-format value object carries a relative reference, and FS-04 §4 "
        + "states no anchor for one in a threshold resolved once per rule (Open 44); the rule is "
        + "not applied";

    /// <summary>
    /// FS-09 §3 detail for a rule refused because FS-11 §2.7's preflight would not evaluate a
    /// <c>formula</c> cfvo. W2502 names the cause at the rule's own location; this sentence is the
    /// consequence, and it is one wording for every cause because FS-09 §6 forbids a stage to "vary
    /// the wording per occurrence — vary the location instead".
    /// </summary>
    internal const string FormulaRefusedDetail =
        "a formula conditional-format value object was not evaluated: FS-11 §2.7's per-rule "
        + "preflight refused it (FS-04 §4), and W2502 names the cause at the rule's own location; "
        + "the rule is not applied";

    /// <summary>
    /// FS-09 §3 detail for a rule refused because the engine <b>faulted</b> while it was resolving a
    /// <c>formula</c> cfvo — FS-11 §2.7 (g) case 2, at FS-04 §4's one evaluation.
    /// </summary>
    /// <remarks>
    /// <para><b>Not <see cref="FormulaRefusedDetail"/>'s, and not
    /// <see cref="FormulaNotNumericDetail"/>'s.</b> The first says the preflight refused the cfvo,
    /// which is false of one the preflight accepted; the second says the engine answered with
    /// something that is not a number, which is false of an engine that answered nothing at all and
    /// is a statement about the user's file rather than about the run. Both were reachable for this
    /// outcome before §4 stated it, and the second is the one the tree took.</para>
    /// <para><b>W2502 and not W2505</b>, and the cause is W2502's, stated alone: (g) case 2 makes a
    /// fault "a fact about the rule rather than about the cells it was asked about", which is
    /// §5.11's whole-rule cause. Same code, status and once-per-rule cadence as a preflight refusal
    /// — the moment differs and nothing else does.</para>
    /// </remarks>
    internal const string FormulaFaultedDetail =
        "a formula conditional-format value object was not evaluated: the external engine faulted "
        + "while it was being resolved (FS-04 §4, FS-11 §2.7 (g) case 2), and W2502 names the cause "
        + "at the rule's own location; the rule is not applied";

    /// <summary>
    /// FS-09 §3 detail for a rule refused because a <c>formula</c> cfvo evaluated to something that
    /// is not a number (FS-04 §4, W2505).
    /// </summary>
    internal const string FormulaNotNumericDetail =
        "a formula conditional-format value object evaluated to a value that is not a number, and "
        + "FS-04 §4 resolves a threshold from a Number alone; the rule is not applied";

    /// <summary>W2505's <c>{detail}</c> tail for a formula cfvo whose result is not a Number.</summary>
    /// <remarks>FS-04 §4, verbatim: "<c>{detail}</c> naming the cfvo as below and then
    /// <c>formula result is not a number</c>".</remarks>
    internal const string NotNumericArgument = "formula result is not a number";

    /// <summary>FS-09 §3 detail for a rule refused because a cfvo states no usable number.</summary>
    internal const string MalformedDetail =
        "a conditional-format value object states no usable @val (FS-04 §4); the rule is not applied";

    /// <summary>
    /// The <c>cfvo</c> a rule states, in document order — the order §5.8, §5.9 and §5.10 read them
    /// in, and the order the 1-based position in a warning message counts.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Its value objects. Empty for every type that states none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
    internal static IReadOnlyList<Cfvo> Of(CfRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        // A rule of one of the three visual kinds whose child element is absent altogether states
        // no cfvo rather than a malformed one: FS-04 §1 has the parse drop a dataBar missing one of
        // its two cfvo, and a rule with nothing to resolve has nothing to refuse.
        return rule.Type switch
        {
            CfRuleType.ColorScale => rule.ColorScale?.Cfvos ?? [],
            CfRuleType.DataBar => rule.DataBar is DataBarSpec bar ? [bar.Min, bar.Max] : [],
            CfRuleType.IconSet => rule.IconSet?.Cfvos ?? [],
            _ => [],
        };
    }

    /// <summary>
    /// Whether §4 resolves this value object through the external engine (FS-11 §2.7) rather than
    /// off its own attributes.
    /// </summary>
    /// <param name="cfvo">The value object.</param>
    /// <returns>Whether it states a formula this module has to hand over.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cfvo"/> is null.</exception>
    /// <remarks>
    /// §4: "Text that parses as a bare numeric literal is that number and nothing is evaluated …
    /// Anything else is a formula: §2's <see cref="Cfvo.Formula"/> carries it, and this module
    /// prepares it once per rule and evaluates it once, at §5.11's origin." So the three conditions
    /// are the type, a <see cref="Cfvo.Val"/> the parse could not read as a literal, and text to
    /// hand over — a <c>formula</c> cfvo stating neither is the "missing <c>@val</c>" shape
    /// <see cref="Refusal"/> still owns.
    /// </remarks>
    internal static bool NeedsEngine(Cfvo cfvo)
    {
        ArgumentNullException.ThrowIfNull(cfvo);

        return cfvo.Type == CfvoType.Formula && cfvo.Val is null && cfvo.Formula is not null;
    }

    /// <summary>How a warning names one cfvo: its place among the rule's, and its type (§4).</summary>
    /// <param name="cfvo">The value object.</param>
    /// <param name="position">Its 1-based place among the rule's.</param>
    /// <returns>e.g. <c>cfvo 2 (formula)</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cfvo"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is below 1.</exception>
    /// <remarks>
    /// §4 fixes this spelling for all three holes that identify a threshold — W2501's
    /// <c>{formula}</c>, W2505's <c>{detail}</c> and W2502's <c>{reason}</c> "when the construct
    /// refused is a cfvo" — so the three cannot spell one position three ways.
    /// </remarks>
    internal static string Identify(Cfvo cfvo, int position)
    {
        ArgumentNullException.ThrowIfNull(cfvo);
        ArgumentOutOfRangeException.ThrowIfLessThan(position, 1);

        return Describe(cfvo, position);
    }

    /// <summary>
    /// Whether §4 refuses one <c>cfvo</c>, and with which code.
    /// </summary>
    /// <param name="cfvo">The value object.</param>
    /// <param name="position">Its 1-based place among the rule's, for the message.</param>
    /// <returns>The refusal, or <see langword="null"/> when §4 can resolve it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cfvo"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is below 1.</exception>
    /// <remarks>
    /// <para>W2501's hole is <c>{formula}</c> and the hole carries what <em>identifies</em> the
    /// refused operand rather than quoting it: its place among the rule's value objects and its
    /// type. That was once forced — §2's <see cref="Cfvo"/> held the type and the parsed number
    /// and nothing else, so there was no text to quote — and since RE-1177 put the text on
    /// <see cref="Cfvo.Formula"/> it is a choice. FS-04 §4 keeps it and states the convention here
    /// rather than leaving it to this call site: "a threshold is identified by where it sits in the
    /// rule, the refusal above is a statement about that position rather than about the characters
    /// in it, and a cfvo formula is the one construct here that has no operand-shaped
    /// spelling".</para>
    /// <para>A <c>percentile</c> whose <c>@val</c> is outside 0–100 is refused here as well.
    /// §4's <c>percentile(V, p)</c> is defined by an index into the sorted values and steps off the
    /// array on either side of that range; the FS states no clamp, and clamping would be this
    /// module inventing a threshold the file does not state. Recorded as FS-04 <b>OPEN-24</b>, with
    /// W2505 — the row whose template already says "malformed cfvo … rule not applied" — as the
    /// documented fallback until an oracle probe says what Excel does with one.</para>
    /// </remarks>
    internal static CfCfvoRefusal? Refusal(Cfvo cfvo, int position)
    {
        ArgumentNullException.ThrowIfNull(cfvo);
        ArgumentOutOfRangeException.ThrowIfLessThan(position, 1);

        // §2: "Val=null for min/max/autoMin/autoMax". They resolve off the statistics and state no
        // number of their own, so a null is the shape of the file rather than a fault in it.
        if (cfvo.Type is CfvoType.Min or CfvoType.Max or CfvoType.AutoMin or CfvoType.AutoMax)
        {
            return null;
        }

        if (cfvo.Val is not double value)
        {
            return cfvo.Type == CfvoType.Formula
                ? new CfCfvoRefusal(CfWarnings.OperandNotLiteralOrCellRef, Describe(cfvo, position))
                : new CfCfvoRefusal(
                    CfWarnings.MalformedCfvo,
                    Describe(cfvo, position) + " states no numeric @val");
        }

        if (cfvo.Type == CfvoType.Percentile && (value < 0 || value > 100))
        {
            return new CfCfvoRefusal(
                CfWarnings.MalformedCfvo,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Describe(cfvo, position)} states @val {value:R}, outside 0-100"));
        }

        return null;
    }

    /// <summary>
    /// §4's resolution of one <c>cfvo</c> against a rule's statistics.
    /// </summary>
    /// <param name="cfvo">The value object, one <see cref="Refusal"/> has already passed.</param>
    /// <param name="statistics">The rule's statistics (§4, §7's lazy slot).</param>
    /// <param name="formulaValue">
    /// What the external engine resolved a <c>formula</c> cfvo to, once per rule at §5.11's origin
    /// (FS-04 §4) — <see langword="null"/> for every other type, and for a <c>formula</c> whose
    /// <c>@val</c> already parsed as a bare numeric literal, which is "that number and nothing is
    /// evaluated". Never consulted for a rule this front refused: that rule is not applied at all.
    /// </param>
    /// <returns>
    /// The threshold, or <see langword="null"/> where §4's definition has no value — a domain
    /// holding no number, which leaves <c>min(V)</c> and <c>max(V)</c> undefined.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cfvo"/> has no §4 rule.</exception>
    /// <remarks>
    /// <para>The null is not a silent failure and cannot become one: §5.8, §5.9 and §5.10 each
    /// apply only to a numeric cell, and any numeric cell a rule covers is inside its own statistics
    /// domain — the domain is the range union intersected with the used range, and a cell holding a
    /// cached value is inside the used range by construction. So a null threshold belongs to a rule
    /// that formats no cell, and no rendering decision is taken from it.</para>
    /// <para>A refused cfvo (see <see cref="Refusal"/>) resolves to null as well, which is the
    /// caller's guard rather than a second one here: the rule it belongs to is not applied at all.
    /// </para>
    /// </remarks>
    internal static double? Resolve(Cfvo cfvo, CfRangeStatistics statistics, double? formulaValue = null)
    {
        ArgumentNullException.ThrowIfNull(cfvo);
        ArgumentNullException.ThrowIfNull(statistics);

        return cfvo.Type switch
        {
            CfvoType.Min => statistics.Min,
            CfvoType.Max => statistics.Max,

            // "autoMin→min(0, min(V)); autoMax→max(0, max(V))" — the x14 pair, which anchor a data
            // bar's axis at zero for data that does not span it.
            CfvoType.AutoMin => statistics.Min is double low ? Math.Min(0d, low) : null,
            CfvoType.AutoMax => statistics.Max is double high ? Math.Max(0d, high) : null,

            // "num→literal @val (invariant double)", and a formula whose @val parsed as a bare
            // numeric literal is "that number" — the same literal, reached through FS-01's parse.
            CfvoType.Num => cfvo.Val,

            // §4: "The engine's typed result then enters the resolution above exactly as a `num`
            // cfvo of that value would." The literal is preferred where the parse read one, because
            // that is the branch on which nothing was evaluated and no engine was asked.
            CfvoType.Formula => cfvo.Val ?? formulaValue,

            // "percent p→min(V) + p/100 × (max(V) − min(V))". Total for any p, so unlike percentile
            // it needs no domain check: the expression interpolates or extrapolates the span and
            // never indexes anything.
            CfvoType.Percent => cfvo.Val is double percent
                && statistics.Min is double from
                && statistics.Max is double to
                    // The two can lie further apart than a double can hold, and 0 % is the lowest value all the same.
                    ? percent == 0d ? from : from + (percent / 100d * (to - from))
                    : null,

            CfvoType.Percentile => cfvo.Val is double percentile && percentile >= 0 && percentile <= 100
                ? statistics.Percentile(percentile)
                : null,

            _ => throw new ArgumentOutOfRangeException(
                nameof(cfvo),
                cfvo.Type,
                "Not a cfvo type FS-04 §4 states a resolution for."),
        };
    }

    /// <summary>How a warning names one cfvo: its place among the rule's, and its type.</summary>
    private static string Describe(Cfvo cfvo, int position) => string.Create(
        CultureInfo.InvariantCulture,
        $"cfvo {position} ({Spelling(cfvo.Type)})");

    /// <summary>A cfvo type as the file spells it, which is what a report should quote.</summary>
    private static string Spelling(CfvoType type) => type switch
    {
        CfvoType.Min => "min",
        CfvoType.Max => "max",
        CfvoType.Num => "num",
        CfvoType.Percent => "percent",
        CfvoType.Percentile => "percentile",
        CfvoType.Formula => "formula",
        CfvoType.AutoMin => "autoMin",
        CfvoType.AutoMax => "autoMax",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not an FS-04 §1 cfvo type."),
    };
}
