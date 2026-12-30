using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §8's three hostile-file caps, metered for one sheet: how many <c>cfRule</c>s it declares,
/// how many cells one rule's statistics domain holds, and how many (rule × cell) evaluations the
/// sheet has cost so far.
/// </summary>
/// <remarks>
/// <para><b>One outcome, three meters.</b> §8 states the same consequence for all three — "exceeding
/// any cap: remaining rules are skipped, W2512 (error), affected features reported status=skipped"
/// — so the state this type holds is a single <see cref="SkipFrom"/>: an index into the sheet's
/// priority-sorted rule list past which nothing is evaluated. Each meter can only lower it, and
/// lowering it is what "the remaining rules are skipped" means. The conversion <em>continues</em>:
/// this is not FS-12's abort class, nothing is deleted, and the run goes on to the next sheet.</para>
/// <para><b>The caps are FS-12 §5's rows, not constants of this module.</b> A hard-coded 65 536
/// would be a second limits mechanism — one with no override, no single default and nothing for a
/// test to walk — so the three live in <see cref="ResourceLimitRegistry"/> beside every other
/// quantitative limit and arrive here already resolved by
/// <see cref="ResourceLimits.FromEnvironment(Func{string, string?})"/>. Nothing in this file reads
/// an environment variable; FS-00 §3 R4 keeps that at the composition root, which is also what
/// makes "raise the cap and the same file converts" testable without a process.</para>
/// <para><b>Where each is metered, and why there.</b></para>
/// <list type="bullet">
/// <item><description><b>Rule count</b> — at collection, before a cell is looked at, because the
/// number of rules is a fact about the sheet. <see cref="CfRuleCollection.Collect"/> then reports
/// nothing else about the rules past the cap: a rule that will never be evaluated is
/// <c>skipped</c>, and calling it <c>rendered</c> on the strength of its type would be this module
/// claiming it had honoured a rule it never looked at.</description></item>
/// <item><description><b>Statistics domain</b> — once per rule, immediately before that rule's
/// first match. §8's second sentence licenses percentile/top10/duplicates to buffer "at most the
/// capped domain", and every one of those buffers is built from inside
/// <see cref="CfMatcher.Matches"/>; metering here is the last moment before any of them can be
/// allocated, and the first at which the rule is known to be reachable at all. Measured through
/// <see cref="CfDomain.CellsFor"/>, which answers from the rule's ranges and the sheet's used range
/// — so the cap is decided <em>without</em> the walk it exists to prevent.</description></item>
/// <item><description><b>Evaluations</b> — a running counter over the (rule, cell) pairs the sheet
/// actually evaluates, incremented in <see cref="CfEvaluator.Evaluate(CellRef)"/>'s loop. §7's pipeline
/// takes the rules containing a cell and matches each, so a pair is counted when the rule's ranges
/// contain the cell and not for every rule of the sheet.</description></item>
/// </list>
/// <para><b>Determinism and threads.</b> The rule-count and domain meters are pure functions of the
/// file. The evaluation counter is not — it is a function of how many cells the caller has asked
/// about — so the rule the third cap trips on depends on the order cells are evaluated in. FS-04 §7
/// fixes that order (<c>for cell in sheet.RenderedCells</c>), which is what makes a capped run's
/// report identical across two runs. A caller evaluating one sheet's cells from several threads
/// would still get a correct total and a correct refusal, but the <em>index</em> it lands on is
/// then an interleaving; §7 describes no such caller. The state below is safe for that caller
/// regardless: the counter is interlocked, every transition is under one lock, and the memo that
/// keeps the domain meter to once per rule is written only after that rule has been measured and
/// has passed — so a race there can duplicate a measurement but never skip one.</para>
/// </remarks>
internal sealed class CfCaps
{
    /// <summary>FS-09 §3's detail for a rule §8's caps left unevaluated.</summary>
    /// <remarks>
    /// One wording for all three caps, because <see cref="ReportBuilder"/> keeps the first detail
    /// recorded for an aggregate and FS-09 §6 says a stage "must not vary the wording per
    /// occurrence — vary the location instead". Which cap fired is W2512's <c>{what}</c> hole, and
    /// that warning carries the measured quantity and the variable that tunes it.
    /// </remarks>
    internal const string SkippedDetail =
        "an FS-04 §8 hostile-file cap was exceeded on this sheet (W2512); this rule was not "
        + "evaluated and the conversion continued";

    /// <summary>How many look-ups a sheet has for each evaluation §8's third cap allows.</summary>
    /// <remarks>
    /// <para>What an evaluation needs around it is not an evaluation, so §8's counter does not see it, and
    /// a rule list can be written whose cost is all there: many ranges round every cell, patterns that are
    /// compared for minutes, one id on every rule and every twin. All of it is charged to this one budget
    /// of the sheet, in a unit that takes about a tenth of a microsecond: a range read to find the rules
    /// of a cell or to compare two unions, a cell read into a rule's statistics,
    /// <see cref="StepsPerLookUp"/> steps of a pattern, <see cref="CharactersPerLookUp"/> characters of a
    /// long text.</para>
    /// </remarks>
    internal const int LookUpsPerEvaluation = 5;

    /// <summary>How many steps of a pattern along a text cost one look-up.</summary>
    internal const int StepsPerLookUp = 32;

    /// <summary>How many characters of a text cost one look-up when a rule reads it from end to end.</summary>
    internal const int CharactersPerLookUp = 256;

    private readonly ResourceLimits _limits;
    private readonly ReportBuilder _report;
    private readonly string _sheetName;
    private readonly CfDomain _domain;
    private readonly HashSet<LimitKind> _reported = [];
    private readonly object _gate = new();

    private IReadOnlyList<CfCompiledRule> _rules = [];
    private bool[] _domainMetered = [];
    private bool[] _walked = [];
    private bool _bound;
    private long _evaluations;
    private long _lookUps;
    private int _skipFrom = int.MaxValue;

    /// <summary>Binds the caps to one sheet.</summary>
    /// <param name="limits">The FS-12 §5 registry, already resolved for the run.</param>
    /// <param name="report">The run accumulator; W2512 and the <c>skipped</c> occurrences land here.</param>
    /// <param name="sheetName">The sheet, for the locations both of those carry.</param>
    /// <param name="domain">
    /// The sheet's §4 domain — the same instance the rules' statistics slots close over, so the
    /// used range a cap is measured against is the one a walk would use.
    /// </param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal CfCaps(ResourceLimits limits, ReportBuilder report, string sheetName, CfDomain domain)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(sheetName);
        ArgumentNullException.ThrowIfNull(domain);

        _limits = limits;
        _report = report;
        _sheetName = sheetName;
        _domain = domain;
    }

    /// <summary>
    /// The first index of the priority-sorted rule list that §8 skips, or
    /// <see cref="int.MaxValue"/> while no cap has been passed.
    /// </summary>
    internal int SkipFrom => Volatile.Read(ref _skipFrom);

    /// <summary>How many (rule × cell) evaluations this sheet has cost so far.</summary>
    internal long Evaluations => Interlocked.Read(ref _evaluations);

    /// <summary>How many look-ups this sheet has cost so far.</summary>
    internal long LookUps => Interlocked.Read(ref _lookUps);

    /// <summary>How many steps along a pattern the sheet still has.</summary>
    internal long StepsLeft => Math.Max(0L, MaxLookUps - LookUps) * StepsPerLookUp;

    /// <summary>Whether the sheet's look-ups are spent, so that not even a cell's rules are looked for.</summary>
    internal bool LookUpsSpent => LookUps > MaxLookUps;

    /// <summary>
    /// How many look-ups the sheet may cost: enough for a small sheet however low the cap is set, and
    /// a number that <see cref="StepsLeft"/> can multiply however high.
    /// </summary>
    private long MaxLookUps =>
        Math.Clamp(_limits.MaxCfEvaluations, 200L, long.MaxValue / LookUpsPerEvaluation / StepsPerLookUp) * LookUpsPerEvaluation;

    /// <summary>Whether a cap was passed at all — the fact a fixture asserts and a test reads.</summary>
    internal bool Tripped => SkipFrom != int.MaxValue;

    /// <summary>
    /// Whether §8's evaluation budget for this sheet is spent, so no further (rule, cell) pair can
    /// be evaluated whatever its index.
    /// </summary>
    /// <remarks>
    /// The third cap is the one that outlives <see cref="SkipFrom"/>: the other two lower the index
    /// and leave every rule above it live, while a spent budget refuses <see cref="MayEvaluate"/>
    /// for all of them. "Some rules are still live" is a reason to keep walking and "the budget is gone" is
    /// the end of the sheet. Derived rather than stored: the counter is the state, and a second
    /// flag beside it could disagree with it.
    /// </remarks>
    internal bool Exhausted => Evaluations > _limits.MaxCfEvaluations;

    /// <summary>
    /// Hands the sheet's rules to the meters and applies §8's rule-count cap.
    /// </summary>
    /// <param name="rules">
    /// The rules in §3 step 2's order. Held by reference: <see cref="CfRuleCollection.Collect"/>
    /// still has refusals to record against them, and the meters must see the same list the
    /// evaluator will walk.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="rules"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Called a second time.</exception>
    internal void Bind(IReadOnlyList<CfCompiledRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        if (_bound)
        {
            throw new InvalidOperationException("A CfCaps is bound to one sheet's rules, once.");
        }

        _bound = true;
        _rules = rules;
        _domainMetered = new bool[rules.Count];
        _walked = new bool[rules.Count];

        // §8's first cap, decided here because the count is a fact about the sheet: `at` is the cap
        // itself, so the rules kept are exactly the first `cap` of the priority order and the rest
        // are skipped without ever being looked at.
        if (rules.Count > _limits.MaxCfRulesPerSheet)
        {
            Trip(LimitKind.CfRulesPerSheet, rules.Count, _limits.MaxCfRulesPerSheet);
        }

        // Spent while the twins were merged, when there was no list to skip yet.
        if (rules.Count > 0 && LookUpsSpent)
        {
            TripLookUps();
        }
    }

    /// <summary>
    /// Whether §8 lets the rule at <paramref name="at"/> be matched against one more cell — and
    /// meters the two caps that are decided at the match rather than at collection.
    /// </summary>
    /// <param name="at">The rule's index in §3 step 2's order.</param>
    /// <returns>
    /// <see langword="true"/> when the rule may be evaluated. <see langword="false"/> when a cap
    /// was passed, in which case this rule and every rule below it are skipped for the rest of the
    /// sheet and the caller stops walking.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="at"/> is not a bound rule's index.</exception>
    internal bool MayEvaluate(int at)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(at);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(at, _rules.Count);

        if (!MeterDomain(at))
        {
            return false;
        }

        // §8's third cap. The breaching evaluation is the one past the cap, so the count is taken
        // first and the pair is refused when it is the (cap + 1)th — which is also the number
        // W2512 quotes.
        long evaluations = Interlocked.Increment(ref _evaluations);
        if (evaluations > _limits.MaxCfEvaluations)
        {
            Trip(LimitKind.CfEvaluations, evaluations, at);
            return false;
        }

        return true;
    }

    /// <summary>How many evaluations the sheet's budget still holds; negative once it is passed.</summary>
    internal long Room => _limits.MaxCfEvaluations - Evaluations;

    /// <summary>
    /// Charges look-ups to the sheet (<see cref="LookUpsPerEvaluation"/>): whether it may go on.
    /// </summary>
    /// <param name="read">How many.</param>
    /// <returns>
    /// Whether the sheet is within its budget. When it is not, the whole priority order is skipped and
    /// W2512 says so: at once, or, while the twins are merged, when the rules are bound.
    /// </returns>
    internal bool MayLookUp(long read)
    {
        if (read > 0 && Interlocked.Add(ref _lookUps, read) > MaxLookUps)
        {
            if (_bound)
            {
                TripLookUps();
            }

            return false;
        }

        return SkipFrom > 0;
    }

    /// <summary>Charges steps along a pattern to the sheet.</summary>
    /// <param name="steps">How many (<see cref="CfWildcard.Matches"/>).</param>
    /// <returns>As <see cref="MayLookUp"/>.</returns>
    internal bool MayStep(long steps) => MayLookUp((steps + StepsPerLookUp - 1) / StepsPerLookUp);

    /// <summary>
    /// Whether §8 lets a rule read the cells of its statistics domain. It reads them once, and once for
    /// each rule: a list may name the same four million cells in all of them.
    /// </summary>
    /// <param name="at">The rule's index in §3 step 2's order.</param>
    /// <returns>Whether it may. The domain is charged at the first call.</returns>
    internal bool MayWalk(int at)
    {
        if (!MeterDomain(at))
        {
            return false;
        }

        if (_walked[at])
        {
            return true;
        }

        _walked[at] = true;
        return MayLookUp(_domain.CellsFor(_rules[at].Rule.Ranges));
    }

    /// <summary>
    /// Whether §8 lets the rule at <paramref name="at"/> have its statistics domain read at all —
    /// the second cap on its own, measured once per rule.
    /// </summary>
    /// <param name="at">The rule's index in §3 step 2's order.</param>
    /// <returns>
    /// <see langword="true"/> when the rule's domain is inside the cap, or when a cap already
    /// skipped it before this one could measure it — <see langword="false"/> only when the rule is
    /// out of the run.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="at"/> is not a bound rule's index.</exception>
    /// <remarks>
    /// Split out of <see cref="MayEvaluate"/> because <see cref="CfEvaluator.StatisticsFor"/> is
    /// the other way into §7's slot, and a caller reaching it directly must not be able to buy the
    /// four-million-cell walk this cap exists to refuse. It is <em>not</em> an evaluation, so it
    /// does not touch the third cap's counter.
    /// </remarks>
    internal bool MeterDomain(int at)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(at);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(at, _rules.Count);

        if (at >= SkipFrom)
        {
            return false;
        }

        // Once per rule, and the memo is written last: a rule is remembered as metered only after
        // it has been measured *and* passed. The flag is written without a lock, so a race can only
        // measure the same rule twice — CellsFor is a pure function of the file, so both readings
        // agree, and a duplicate breach is folded by Trip. Setting it any earlier would add an
        // interleaving with no such folding: a thread that saw the flag set by a thread still
        // inside CellsFor, or still inside Trip, would return true having measured nothing and buy
        // the multi-million-cell buffer this cap exists to refuse.
        if (_domainMetered[at])
        {
            return true;
        }

        long cells = _domain.CellsFor(_rules[at].Rule.Ranges);
        if (cells > _limits.MaxCfStatsDomainCells)
        {
            Trip(LimitKind.CfStatsDomainCells, cells, at);
            return false;
        }

        _domainMetered[at] = true;
        return true;
    }

    /// <summary>
    /// Records one cap's breach: W2512 once per cap, and one <c>skipped</c> occurrence for every
    /// rule the breach takes out of the run.
    /// </summary>
    /// <remarks>
    /// <para><b>W2512 once per cap, not once per skipped rule.</b> The breach is a fact about the
    /// sheet and its template says so in the singular — "CF limit exceeded ({what}); remaining
    /// rules skipped" — so a sheet that passes one cap owes the report one warning however many
    /// rules that costs. The cadence FS-04 already uses for W2504 and W2502, one level up.</para>
    /// <para><b>One <c>skipped</c> occurrence per skipped rule.</b> §8 says "affected features
    /// reported status=skipped" and states no cadence; per rule is the cadence every other
    /// rule-level row of FS-04 uses, and <see cref="ReportBuilder"/> aggregates by
    /// <c>(id, status)</c> — so the entry's <c>count</c> is the number of rules that did not run,
    /// which is the number a reader wants, and 65 536 of them is still one entry with twenty
    /// locations. <b>FS-04 Open 29</b> records what §8 leaves unsaid here, including the one case
    /// this cadence does not settle: a rule the third cap cuts <em>mid-sheet</em> has already been
    /// reported by its own type, so it carries that occurrence as well as this one — truthfully, it
    /// ran for the cells before the breach and not for the cells after.</para>
    /// <para><b>The status word is filed for ruling, and this line is the one that would move.</b>
    /// <c>docs/rfc/0003-cf-cap-status-fs04-vs-fs09.md</c> (RE-797) puts that row's exit-code half in
    /// front of the FS-09 owner and recommends that §8's status become <c>unsupported</c>: FS-01 §7's
    /// status policy sends "anything that would change printed output and is not rendered" there, and
    /// this is the only <see cref="FeatureStatus.Skipped"/> in the CF front against seventeen
    /// <see cref="FeatureStatus.Unsupported"/> sites for a rule that did not run. Nothing is applied
    /// until the ruling lands; if it lands that way, this call and
    /// <see cref="SkippedDetail"/> are edit (d) of that document's §2.7.</para>
    /// </remarks>
    private void Trip(LimitKind kind, long measured, int at) => Trip(kind, What(kind, measured), at);

    /// <summary>The look-ups are spent: no rule of the sheet is looked for any more, so none is evaluated.</summary>
    private void TripLookUps() => Trip(
        LimitKind.CfEvaluations,
        string.Create(
            CultureInfo.InvariantCulture,
            $"{LookUps} look-ups of rules, ranges and texts on the sheet; limit is {MaxLookUps}, {LookUpsPerEvaluation} for each evaluation ({ResourceLimitRegistry.For(LimitKind.CfEvaluations).EnvironmentVariable} is {_limits.MaxCfEvaluations})"),
        0);

    private void Trip(LimitKind kind, string what, int at)
    {
        lock (_gate)
        {
            if (_reported.Add(kind))
            {
                CfWarnings.Warn(_report, CfWarnings.LimitExceeded, [what], LocationOf(at));
            }

            if (at >= _skipFrom)
            {
                return;
            }

            int previous = _skipFrom;
            Volatile.Write(ref _skipFrom, at);

            for (int index = at; index < previous && index < _rules.Count; index++)
            {
                CfRule rule = _rules[index].Rule;
                CfFeatures.Report(
                    _report,
                    rule.Type,
                    FeatureStatus.Skipped,
                    CfRanges.Locate(_sheetName, rule.Ranges),
                    SkippedDetail);
            }
        }
    }

    /// <summary>
    /// W2512's <c>{what}</c> hole: the measured quantity, the configured cap and the variable that
    /// tunes it — FS-12 §10.4's rule, because "limit exceeded" with no knob to turn is not
    /// actionable.
    /// </summary>
    /// <remarks>
    /// Invariant culture, like every other number the report carries: a group separator here would
    /// make the same input produce a different report on a German machine (FS-09 §6, FS-00 §3 R4).
    /// </remarks>
    private string What(LimitKind kind, long measured) => string.Create(
        CultureInfo.InvariantCulture,
        $"{measured} {Quantity(kind)}; limit is {_limits.Value(kind)} ({ResourceLimitRegistry.For(kind).EnvironmentVariable})");

    /// <summary>What §8's cap counts, as W2512's message names it.</summary>
    private static string Quantity(LimitKind kind) => kind switch
    {
        LimitKind.CfRulesPerSheet => "cfRules on the sheet",
        LimitKind.CfStatsDomainCells => "cells in one rule's statistics domain",
        LimitKind.CfEvaluations => "rule-by-cell evaluations on the sheet",
        _ => throw new ArgumentOutOfRangeException(
            nameof(kind),
            kind,
            "FS-04 §8 states three caps, and W2512 is raised for those three only."),
    };

    /// <summary>
    /// Where a breach is reported: the first rule it skips.
    /// </summary>
    /// <remarks>
    /// The rule that could not be evaluated is the one an operator can act on — narrow a
    /// <c>@sqref</c>, delete a rule, or raise the cap — and for all three caps it is the rule at
    /// the skip point. A workbook-level warning would say only that the sheet was too big.
    /// </remarks>
    private ReportLocation LocationOf(int at) => CfRanges.Locate(
        _sheetName,
        _rules[Math.Min(at, _rules.Count - 1)].Rule.Ranges);
}
