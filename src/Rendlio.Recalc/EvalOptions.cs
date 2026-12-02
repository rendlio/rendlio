using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Recalc;

/// <summary>
/// The frozen parameters every evaluating call is made with (FS-11 §4, §3.5) — identical in both
/// modes, independent of <c>--deterministic</c>.
/// </summary>
/// <param name="FrozenNow">
/// <paramref name="ReferenceDate"/> at <c>00:00:00Z</c>. <b>Derived, never stated</b> — see the
/// remarks.
/// </param>
/// <param name="TimeZoneId">Always <c>UTC</c> (§3.5).</param>
/// <param name="RandSeed">Always <c>0</c> (§3.5).</param>
/// <param name="MaxEvalMs">
/// The wall-clock budget in milliseconds, from FS-12 §5's timeout row (<c>RENDLIO_TIMEOUT</c>,
/// W8109). No new registry row: an evaluation is work the run's own deadline already bounds.
/// </param>
/// <param name="MaxEvalCells">
/// The cell budget, from FS-12 §5's <c>RENDLIO_MAX_CF_EVALUATIONS</c> row (FS-04 §8, W2512) — the
/// same per-sheet cap FS-11 §2.7 (f) meters a (rule, cell) pair against. One budget, two callers;
/// a second meter for it would be a second limits mechanism over one quantity.
/// </param>
/// <param name="ReferenceDate">
/// <b>R</b> — FS-04 §5.7's three-branch precedence ("<c>--reference-date YYYY-MM-DD</c> if given;
/// else in <c>--deterministic</c> mode 2000-01-01; else the conversion-time UTC date"), resolved by
/// <c>Rendlio.Layout.CfReferenceDate.Resolve</c> before engine code is entered, because FS-00 §3 R4
/// forbids engine code to read a clock. The adapter passes it on rather than re-deriving it from
/// any option.
/// </param>
/// <param name="DateSystem">
/// The workbook's date system (FS-01 §4.4) — what turns <paramref name="ReferenceDate"/> into the
/// serial the expression compares against. A 1904 workbook and a 1900 workbook receive different
/// numbers for the same day.
/// </param>
/// <remarks>
/// <para><b>Rendlio hands over a date and a date system, never a serial it computed.</b> FS-11 §1
/// constraint 1 leaves every formula semantic to the engine, so the serial <c>TODAY()</c> and
/// <c>NOW()</c> evaluate to is the engine's arithmetic over these two members. <c>NOW()</c> takes
/// the same serial with no fractional part, which is what a date-only flag denotes (FS-10 OPEN-20)
/// and what a <c>--deterministic</c> run's <c>&amp;T</c> already prints.</para>
/// <para><b><see cref="FrozenNow"/> and <see cref="ReferenceDate"/> can never disagree</b>, which
/// FS-11 §4 rule 3 asks of the adapter and this record enforces rather than documents: the
/// constructor refuses a <see cref="FrozenNow"/> that is not <see cref="ReferenceDate"/> at
/// midnight UTC, and both members are declared read-only so that no <c>with</c> expression can
/// move one of them past that check — see the remarks on <see cref="ReferenceDate"/>. Two members
/// standing for one date is exactly the shape that puts a third date on the page (§3.5). Use
/// <see cref="For"/> and the question does not arise.</para>
/// <para><b>Both members are read by both modes</b> (§4 rule 3): one clock, one binding,
/// <see cref="IRecalcEngine.EvaluateClosure"/> and <see cref="IRecalcEngine.EvaluateExpressions"/>
/// alike. <see cref="TimeZoneId"/> and <see cref="RandSeed"/> stay defence-in-depth — FS-11 §3.4's
/// list excludes the RNG and environment rows, so no profile function can observe either —
/// while <see cref="FrozenNow"/> is an input with an observable result, which is why R is resolved
/// before the engine is called rather than invented here.</para>
/// </remarks>
public sealed record EvalOptions(
    DateTimeOffset FrozenNow,
    string TimeZoneId,
    int RandSeed,
    int MaxEvalMs,
    long MaxEvalCells,
    DateOnly ReferenceDate,
    DateSystem DateSystem)
{
    /// <summary>FS-11 §3.5's time zone: evaluation is UTC in both modes.</summary>
    public const string UtcTimeZoneId = "UTC";

    /// <summary>FS-11 §3.5's RNG seed. Defence-in-depth — §3.4 excludes every RNG function.</summary>
    public const int FrozenRandSeed = 0;

    /// <summary>
    /// <see cref="FrozenNow"/> derived from <see cref="ReferenceDate"/>, which is the only way the
    /// two are allowed to relate (§4 rule 3).
    /// </summary>
    public DateTimeOffset FrozenNow { get; } = FrozenNow == MidnightUtc(ReferenceDate)
        ? FrozenNow
        : throw new ArgumentException(Disagreement(FrozenNow, ReferenceDate), nameof(FrozenNow));

    /// <summary>
    /// <b>R</b> — see the parameter documentation. Declared here, rather than left as the
    /// positional parameter's own property, so that it carries no <c>init</c> accessor.
    /// </summary>
    /// <remarks>
    /// A record's copy constructor copies backing fields and does <em>not</em> re-run the
    /// initialiser above, so an <c>init</c> accessor on either member would let
    /// <c>options with { ReferenceDate = … }</c> move one of the pair and leave the other where it
    /// was — the two members disagreeing, which is the one thing §4 rule 3 asks the adapter to
    /// make impossible. With both declared read-only the only way to build the record is the
    /// constructor that checks them, and a <c>with</c> that names either is a compile error rather
    /// than a second date in front of the engine.
    /// </remarks>
    public DateOnly ReferenceDate { get; } = ReferenceDate;

    /// <summary>
    /// The options FS-11 §3.5 fixes, for a run that resolved <paramref name="referenceDate"/> and a
    /// workbook counting serials from <paramref name="dateSystem"/>.
    /// </summary>
    /// <param name="referenceDate">
    /// <b>R</b>, already resolved by FS-04 §5.7's precedence — resolved rather than resolvable, so
    /// that nothing downstream re-derives it and gets a different answer.
    /// </param>
    /// <param name="dateSystem">The workbook's date system (FS-01 §4.4).</param>
    /// <param name="limits">The FS-12 §5 registry, already resolved for the run.</param>
    /// <returns>The record, with <see cref="FrozenNow"/> derived and the other three fixed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is null.</exception>
    public static EvalOptions For(DateOnly referenceDate, DateSystem dateSystem, ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);

        // FS-12 §5's timeout row admits values beyond int.MaxValue milliseconds
        // (ResourceLimits.MaxTimeoutSeconds is ~49.7 days), and MaxEvalMs is an int in FS-11 §4's
        // sketch. Saturating is the only reading that keeps the budget a bound rather than an
        // overflow: a run allowed 50 days is allowed the 24.9 the int can express, and the run's
        // own governor still holds the real deadline.
        double milliseconds = limits.Timeout.TotalMilliseconds;
        int maxEvalMs = milliseconds >= int.MaxValue ? int.MaxValue : (int)milliseconds;

        return new EvalOptions(
            MidnightUtc(referenceDate),
            UtcTimeZoneId,
            FrozenRandSeed,
            maxEvalMs,
            limits.MaxCfEvaluations,
            referenceDate,
            dateSystem);
    }

    private static DateTimeOffset MidnightUtc(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

    private static string Disagreement(DateTimeOffset frozenNow, DateOnly referenceDate) =>
        "FS-11 §4 rule 3 derives FrozenNow from ReferenceDate — that date at 00:00:00Z — and has "
        + "the adapter construct the record so the two can never disagree. FrozenNow is "
        + frozenNow.ToString("O", CultureInfo.InvariantCulture)
        + " and ReferenceDate is "
        + referenceDate.ToString("O", CultureInfo.InvariantCulture)
        + ", which would put a second date in front of the engine. Build it with EvalOptions.For.";
}
