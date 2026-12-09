using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>One <see cref="ICfExpressionEvaluator.Rule"/> call — one rule that needed the engine.</summary>
/// <param name="SheetIndex">The sheet the rule is on.</param>
/// <param name="Origin">FS-04 §5.11's origin — the first <c>@sqref</c> area's top-left cell.</param>
public sealed record CfRuleRequest(int SheetIndex, CellRef Origin);

/// <summary>One <see cref="ICfExpressionEvaluator.Prepare"/> call, as the fake saw it.</summary>
/// <param name="SheetIndex">The sheet the rule is on.</param>
/// <param name="Origin">FS-04 §5.11's origin — the first <c>@sqref</c> area's top-left cell.</param>
/// <param name="FormulaText">The formula, verbatim.</param>
public sealed record CfPrepareRequest(int SheetIndex, CellRef Origin, string FormulaText);

/// <summary>One <see cref="ICfExpressionEvaluator.Evaluate"/> call, as the fake saw it.</summary>
/// <param name="Origin">The prepared expression's origin, which every cell below is a Δ from.</param>
/// <param name="FormulaText">The formula, verbatim.</param>
/// <param name="Cells">The cells the request named, in order.</param>
/// <param name="Granted">How many units the budget hook granted for it.</param>
public sealed record CfEvaluateRequest(
    CellRef Origin,
    string FormulaText,
    IReadOnlyList<CellRef> Cells,
    int Granted);

/// <summary>One <see cref="ICfExpressionEvaluator.EvaluateAt"/> call, as the fake saw it.</summary>
/// <param name="Origin">The prepared expression's origin, which the cell below is a Δ from.</param>
/// <param name="FormulaText">The formula, verbatim.</param>
/// <param name="Cell">The one cell the ask named.</param>
/// <remarks>
/// Kept apart from <see cref="CfEvaluateRequest"/> because FS-11 §2.7 (h) rule 3's dispositions are
/// measured over the pass's cell list and these asks are not over it — which is the whole reason the
/// seam states the two as two members.
/// </remarks>
public sealed record CfEvaluateAtRequest(CellRef Origin, string FormulaText, CellRef Cell);

/// <summary>
/// An <see cref="ICfExpressionEvaluator"/> that looks values up instead of computing them — the
/// stand-in FS-04 §5.11's, §5.1's and §4's evaluated paths are asserted against in this assembly.
/// </summary>
/// <remarks>
/// <para><b>It does not parse, rewrite or compute a formula, and that is the point.</b> An
/// in-house evaluator is exactly what FS-11 §1 constraint 1 forbids this codebase, so a fake that
/// interpreted <c>=WEEKDAY(D$1,2)&gt;5</c> would be one — smuggled in under a test name. This is a
/// dictionary keyed by the verbatim formula text and the target <see cref="CellRef"/>, and every
/// value put in it comes from somewhere that is not this class: an Excel-saved helper block in the
/// fixture's own workbook, or a value the test states outright about a synthetic sheet.</para>
/// <para><b>It records the request shape, because that is the contract the native adapter has to
/// satisfy.</b> The origin, the cell list and the budget units are what FS-11 §4's member is
/// specified in terms of, so a test can hold this front to them before any engine exists — and the
/// engine that arrives is then measured against the same statements rather than against whatever
/// this front happened to do.</para>
/// <para><b>An unknown (formula, cell) throws.</b> A fake that quietly answered <c>FALSE</c> for a
/// cell nobody taught it about would turn a missing expectation into a passing assertion about an
/// empty highlight set. Use <see cref="Defaulting"/> where a test means "and nothing else
/// matches".</para>
/// </remarks>
internal sealed class CfFakeExpressionEvaluator : ICfExpressionEvaluator
{
    /// <summary>
    /// What <see cref="FaultingAt(string, CellRef, string)"/> states when a test does not: the
    /// <c>{reason}</c> <c>Rendlio.Recalc.ExpressionRefusal</c> composes for an <c>EngineFault</c>
    /// carrying no detail of its own, which is the head FS-04 §5.11 publishes for one.
    /// </summary>
    internal const string DefaultFaultReason = "engine fault";

    private readonly Dictionary<string, CfExpressionRefusal> _refusals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CellValue> _origins = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Formula, CellRef Cell), CellValue> _values = [];
    private readonly List<CfRuleRequest> _rules = [];
    private readonly List<CfPrepareRequest> _prepares = [];
    private readonly List<CfEvaluateRequest> _evaluations = [];
    private readonly List<CfEvaluateAtRequest> _singleAsks = [];
    private readonly Dictionary<(string Formula, CellRef Cell), string> _faults = [];

    private CfExpressionRefusal? _refuseEverything;
    private CellValue? _default;
    private int _answeredSingly;

    /// <summary>Every <see cref="Rule"/> call, in order — one per rule that needed the engine.</summary>
    /// <remarks>
    /// FS-11 §2.7 (h) rule 3's counts are per rule, so a rule stating two computed operands or
    /// three <c>formula</c> thresholds must open exactly one of these however many of its formulas
    /// are prepared. A test asserts that here rather than having to read the report.
    /// </remarks>
    internal IReadOnlyList<CfRuleRequest> Rules => _rules;

    /// <summary>Every <see cref="Prepare"/> call, in order.</summary>
    internal IReadOnlyList<CfPrepareRequest> Prepares => _prepares;

    /// <summary>Every <see cref="Evaluate"/> call, in order.</summary>
    internal IReadOnlyList<CfEvaluateRequest> Evaluations => _evaluations;

    /// <summary>Every <see cref="EvaluateAt"/> call, in order — FS-03 §4.2(d)'s sweep's asks.</summary>
    internal IReadOnlyList<CfEvaluateAtRequest> SingleAsks => _singleAsks;

    /// <summary>
    /// How many (expression, cell) pairs the fake actually answered, through either member.
    /// </summary>
    /// <remarks>
    /// FS-04 §8 charges the pair once however it was asked for — a batch of (b)'s pass or a single
    /// ask of FS-03 §4.2(d)'s sweep — so the quantity the cap counts is one number across both, and
    /// a test comparing it with <c>CfCaps.Evaluations</c> has to read it as one.
    /// </remarks>
    internal int AnsweredPairs => _evaluations.Sum(static request => request.Granted) + _answeredSingly;

    /// <summary>
    /// FS-11 §2.7 (g) case 1 under a stated detail: every formula refused, the cause belonging to
    /// the rule as a whole.
    /// </summary>
    /// <param name="reason">W2502's <c>{reason}</c>, whole.</param>
    /// <returns>This fake.</returns>
    internal CfFakeExpressionEvaluator RefusingEverything(string reason)
    {
        _refuseEverything = new CfExpressionRefusal(reason, BelongsToTheWholeRule: true);
        return this;
    }

    /// <summary>One formula the preflight refuses, with the cause it names (FS-04 §5.11).</summary>
    /// <param name="formulaText">The formula, verbatim.</param>
    /// <param name="reason">The cause half of <c>{reason}</c>.</param>
    /// <param name="belongsToTheWholeRule">
    /// Whether §5.11 states the cause alone rather than after the construct that carried it.
    /// </param>
    /// <returns>This fake.</returns>
    internal CfFakeExpressionEvaluator Refusing(
        string formulaText,
        string reason,
        bool belongsToTheWholeRule = false)
    {
        _refusals[formulaText] = new CfExpressionRefusal(reason, belongsToTheWholeRule);
        return this;
    }

    /// <summary>One (formula, cell) pair's answer.</summary>
    /// <param name="formulaText">The formula, verbatim.</param>
    /// <param name="cell">The cell the rule is being evaluated at.</param>
    /// <param name="value">What the engine answers there.</param>
    /// <returns>This fake.</returns>
    internal CfFakeExpressionEvaluator Answering(string formulaText, CellRef cell, CellValue value)
    {
        _values[(formulaText, cell)] = value;
        return this;
    }

    /// <summary>
    /// One formula's answer at its own origin — FS-04 §4's <c>formula</c> cfvo, evaluated once.
    /// </summary>
    /// <param name="formulaText">The formula, verbatim.</param>
    /// <param name="value">What the engine answers.</param>
    /// <returns>This fake.</returns>
    /// <remarks>
    /// Keyed on the formula alone, because §4 evaluates a threshold at one address and a test
    /// stating a cfvo's value should not have to restate the rule's anchor to say so. The origin the
    /// request actually carried is still recorded in <see cref="Evaluations"/>, so a test that cares
    /// asserts it there.
    /// </remarks>
    internal CfFakeExpressionEvaluator AnsweringAtOrigin(string formulaText, CellValue value)
    {
        _origins[formulaText] = value;
        return this;
    }

    /// <summary>
    /// One (formula, cell) pair the engine <b>faults</b> on — FS-11 §2.7 (g) case 2, reached through
    /// either evaluating member.
    /// </summary>
    /// <param name="formulaText">The formula, verbatim.</param>
    /// <param name="cell">
    /// The cell the ask names. <see cref="EvaluateAt"/> faults when that one cell is this one;
    /// <see cref="Evaluate"/> faults when this cell is among the ones its budget let it reach, which
    /// is how a test drives a fault into FS-11 §2.7 (b)'s pass and into §4's single resolution at a
    /// rule's origin.
    /// </param>
    /// <param name="reason">
    /// The cause the adapter would construct from the fault detail ((g) case 2), which FS-04 §5.11
    /// spends on W2502's <c>{reason}</c>. Defaulted to the shape
    /// <c>Rendlio.Recalc.ExpressionRefusal.Reason</c> composes for an <c>EngineFault</c>, so a test
    /// that does not care still drives the wording the real adapter hands over.
    /// </param>
    /// <returns>This fake.</returns>
    internal CfFakeExpressionEvaluator FaultingAt(
        string formulaText,
        CellRef cell,
        string reason = DefaultFaultReason)
    {
        _faults[(formulaText, cell)] = reason;
        return this;
    }

    /// <summary>What the fake answers for a pair no test taught it about.</summary>
    /// <param name="value">The answer.</param>
    /// <returns>This fake.</returns>
    internal CfFakeExpressionEvaluator Defaulting(CellValue value)
    {
        _default = value;
        return this;
    }

    /// <inheritdoc />
    public CfExpressionAsk Rule(int sheetIndex, CellRef origin)
    {
        var ask = new Ask(this, sheetIndex, origin);
        _rules.Add(new CfRuleRequest(sheetIndex, origin));
        return ask;
    }

    /// <inheritdoc />
    public CfPreparedExpression? Prepare(
        CfExpressionAsk rule,
        string formulaText,
        out CfExpressionRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(formulaText);

        Ask ask = Mine(rule);
        _prepares.Add(new CfPrepareRequest(ask.SheetIndex, ask.Origin, formulaText));

        if (_refuseEverything is { } everything)
        {
            refusal = everything;
            return null;
        }

        if (_refusals.TryGetValue(formulaText, out CfExpressionRefusal? stated))
        {
            refusal = stated;
            return null;
        }

        refusal = null;
        return new Expression(ask, formulaText);
    }

    /// <inheritdoc />
    public IReadOnlyList<CellValue> Evaluate(
        CfPreparedExpression expression,
        IReadOnlyList<CellRef> cells,
        Func<int, bool> spend,
        CancellationToken cancellationToken,
        out CfExpressionRefusal? ruleRefusal)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(spend);

        if (expression is not Expression mine || !ReferenceEquals(mine.Fake, this))
        {
            throw new ArgumentException(
                "The prepared expression came from another evaluator.",
                nameof(expression));
        }

        // FS-11 §2.7 (f): the budget is asked before a request is issued, one unit at a time, so the
        // engine learns the remainder without a second member and never issues a request larger than
        // it. The real adapter does this inside FormattingEvaluation; the fake does it here so a test
        // can hold FS-04 §8's "one unit per (rule, cell) pair" to the same shape.
        int granted = 0;
        while (granted < cells.Count && spend(1))
        {
            granted++;
        }

        _evaluations.Add(new CfEvaluateRequest(expression.Origin, expression.FormulaText, [.. cells], granted));

        for (int at = 0; at < granted; at++)
        {
            if (!_faults.TryGetValue((expression.FormulaText, cells[at]), out string? faulted))
            {
                continue;
            }

            // FS-11 §2.7 (g) case 2 through the pass's member, as `FormattingEvaluation.Evaluate`
            // answers it: the refusal, and NO values — "a fault keeps nothing", the first batch's
            // answers included. Returning the cells before the fault would be half a painted range,
            // which is the shape (g) case 2 exists to forbid.
            ruleRefusal = new CfExpressionRefusal(faulted, BelongsToTheWholeRule: true);
            return [];
        }

        ruleRefusal = null;

        List<CellValue> answered = new(granted);
        for (int at = 0; at < granted; at++)
        {
            answered.Add(Answer(expression, cells[at]));
        }

        return answered;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Recorded in <see cref="SingleAsks"/> rather than in <see cref="Evaluations"/>, because the two
    /// are different contracts and a test that means "the pass asked for this list" must not be
    /// satisfiable by FS-03 §4.2(d)'s sweep asking for one of its cells.
    /// </remarks>
    public CellValue? EvaluateAt(
        CfPreparedExpression expression,
        CellRef cell,
        out CfExpressionRefusal? ruleRefusal)
    {
        ArgumentNullException.ThrowIfNull(expression);

        if (expression is not Expression mine || !ReferenceEquals(mine.Fake, this))
        {
            throw new ArgumentException(
                "The prepared expression came from another evaluator.",
                nameof(expression));
        }

        _singleAsks.Add(new CfEvaluateAtRequest(expression.Origin, expression.FormulaText, cell));

        if (_faults.TryGetValue((expression.FormulaText, cell), out string? reason))
        {
            // BelongsToTheWholeRule, as FS-11 §2.7 (g) case 2 makes a fault and as
            // Rendlio.Recalc.ExpressionRefusal answers for an EngineFault.
            ruleRefusal = new CfExpressionRefusal(reason, BelongsToTheWholeRule: true);
            return null;
        }

        ruleRefusal = null;
        _answeredSingly++;
        return Answer(expression, cell);
    }

    /// <summary>This fake's own handle, or a throw naming which side is at fault.</summary>
    private Ask Mine(CfExpressionAsk rule) =>
        rule is Ask mine && ReferenceEquals(mine.Fake, this)
            ? mine
            : throw new ArgumentException("The rule handle came from another evaluator.", nameof(rule));

    /// <summary>The stated answer for one pair, or the failure a missing one has to be.</summary>
    private CellValue Answer(CfPreparedExpression expression, CellRef cell)
    {
        if (_values.TryGetValue((expression.FormulaText, cell), out CellValue? stated))
        {
            return stated;
        }

        if (cell == expression.Origin && _origins.TryGetValue(expression.FormulaText, out CellValue? atOrigin))
        {
            return atOrigin;
        }

        return _default ?? throw new InvalidOperationException(
            $"This fake was not taught what '{expression.FormulaText}' answers at "
            + $"R{cell.Row1}C{cell.Col1}. Teach it with Answering(...), or state Defaulting(...) "
            + "where the test means 'and nothing else matches' — answering FALSE by default would "
            + "turn a missing expectation into a passing assertion about an empty highlight set.");
    }

    /// <summary>One rule's handle, carrying nothing but the fake that opened it.</summary>
    private sealed class Ask(CfFakeExpressionEvaluator fake, int sheetIndex, CellRef origin)
        : CfExpressionAsk(sheetIndex, origin)
    {
        internal CfFakeExpressionEvaluator Fake { get; } = fake;
    }

    /// <summary>One prepared formula, bound to the handle its rule opened.</summary>
    private sealed class Expression(Ask ask, string formulaText) : CfPreparedExpression(ask, formulaText)
    {
        internal CfFakeExpressionEvaluator Fake => ask.Fake;
    }
}
