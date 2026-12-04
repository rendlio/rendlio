using Rendlio.Model;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// <see cref="FormattingEvaluation.Prepare"/> for a rule stating exactly <b>one</b> formula — the
/// shape every assertion in this assembly is about.
/// </summary>
/// <remarks>
/// <para><b>Why the helper exists rather than the overload.</b> FS-11 §2.7 (h) rule 3's counts are
/// dispositions of a <em>rule</em>, so the class takes a <see cref="PreparedRule"/> handle and every
/// formula of one rule goes through it: an FS-04 §5.1 <c>between</c> rule states two computed
/// operands and a §4 colour scale up to three <c>formula</c> thresholds, and counting those per call
/// would put one rule in <c>prepared</c> five times. An instance overload that opened a handle of
/// its own would make the wrong shape the convenient one, so the convenience lives here, in the
/// assembly whose rules genuinely state one formula each.</para>
/// <para>It opens the handle and prepares through it, so what these tests measure is unchanged:
/// one call is one rule, which is exactly what the counts said before the handle existed.</para>
/// </remarks>
internal static class OneFormulaRule
{
    /// <summary>Prepares a one-formula rule at <paramref name="origin"/> on <paramref name="sheetIndex"/>.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="sheetIndex">The sheet the rule is on.</param>
    /// <param name="origin">The rule's anchor (FS-04 §5.1).</param>
    /// <param name="formulaText">The expression, verbatim.</param>
    /// <param name="refusal">Why it was refused, when the return is null.</param>
    /// <returns>The prepared expression, or null when the rule is refused.</returns>
    internal static PreparedRuleExpression? Prepare(
        this FormattingEvaluation evaluation,
        int sheetIndex,
        CellRef origin,
        string formulaText,
        out ExpressionRefusal? refusal) =>
        evaluation.Prepare(evaluation.Rule(sheetIndex, origin), formulaText, out refusal);
}
