using System.Diagnostics;
using System.Globalization;

namespace Rendlio.Harness.Cli;

/// <summary>
/// The two quantities FS-13 makes a harness run <em>read</em> a clock for, and the only two.
/// </summary>
/// <remarks>
/// <para><strong>This is a named carve-out from "no clock", not a drift into one.</strong> Every
/// other verb of FS-13 §7 is a pure function of committed inputs, and this project's csproj and
/// README say so; the one date a scoring run needs — the <c>--reference-date</c> a candidate render
/// is anchored to — is data in <c>spec/harness-config.yaml</c> precisely so that no clock is
/// involved. FS-13 §4 asks for two things that cannot be data:</para>
/// <list type="bullet">
/// <item><description>§4.1's smoke budget is "budget &lt; 10 minutes", which is elapsed wall-clock by
/// definition. A budget measured against anything else would not be a budget.</description></item>
/// <item><description>§4.2's waivers carry an expiry date and "expired waivers fail the run again",
/// which is a comparison against the day the run executes. A gate that could not tell what day it
/// was could not expire anything.</description></item>
/// </list>
/// <para><strong>What the carve-out costs, exactly.</strong> Two runs of <c>harness run</c> over one
/// corpus on one UTC day reach the same verdict and write the same artefacts: <see cref="Today"/> is
/// a date and not a timestamp, and no DOCUMENT the run writes carries an elapsed time — not the gate
/// verdict, not the summary, not the freeze marker, not the baseline. The elapsed time reaches
/// exactly two places, both of them a run's own stdout: the smoke verdict's last line, which is the
/// only warning anybody gets that the set is creeping toward ten minutes, and the <c>HRN018</c> on a
/// run that spent it. Across a day boundary a verdict may legitimately differ, and that is the rule
/// working — an expiry date whose crossing changed nothing would be decoration. Every other verb is
/// untouched.</para>
/// <para><strong>One interface, one production implementation.</strong> Everything else takes an
/// <see cref="IRunClock"/>, so the places a clock is read are the places this type is passed to, and
/// a suite can drive the whole of §4.1 and §4.2 without waiting ten minutes or waiting for midnight.
/// </para>
/// <para><strong>The two clocks this is not, and neither is a reading.</strong>
/// <c>intake</c>'s guarded parse meets FS-12 §8's
/// wall-clock deadline, which is the <em>engine's</em> clock inside the limit set the screen runs
/// under and is recorded as a <c>W8109</c> like any other limit trip. It is not reached through this
/// interface, it produces no verdict of this project's, and it predates this carve-out. FS-13 §3's
/// per-file budget (<see cref="RunBudget.PerFile"/>, added 2026-12-04 for <c>OPEN-37</c>) is the
/// second: a scoring run <em>waits</em> the budget out rather than asking what time it is, so there
/// is no quantity for an <see cref="IRunClock"/> to return and nothing a fixed clock could drive.
/// What it costs the determinism above is stated where it is enforced and is real — a corpus file
/// close to the budget can be measured on one run and abandoned on the next — which is why the
/// budget is set far above anything a healthy file takes and why <c>HRN024</c>'s message carries the
/// budget rather than the elapsed time.</para>
/// </remarks>
internal interface IRunClock
{
    /// <summary>The UTC day the run is executing on — what FS-13 §4.2 measures waiver expiry against.</summary>
    public DateOnly Today { get; }

    /// <summary>How long the run has been going — what FS-13 §4.1 measures its budget against.</summary>
    public TimeSpan Elapsed { get; }
}

/// <summary>The real clock: UTC today, and a stopwatch started when the run began.</summary>
/// <remarks>
/// Deliberately the only type in this project that reads <see cref="DateTime.UtcNow"/> or starts a
/// <see cref="Stopwatch"/>. UTC and not local time, so a run at 01:00 in Zurich and the same run on a
/// UTC runner expire the same waivers.
/// </remarks>
internal sealed class SystemRunClock : IRunClock
{
    private readonly long _started = Stopwatch.GetTimestamp();

    /// <inheritdoc/>
    public DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <inheritdoc/>
    public TimeSpan Elapsed => Stopwatch.GetElapsedTime(_started);
}

/// <summary>FS-13's two budgets — §4.1's for the PR-time smoke set and §3's per corpus file — and
/// how a verdict spells a duration.</summary>
internal static class RunBudget
{
    /// <summary>FS-13 §4.1 rule 2: "budget &lt; 10 minutes".</summary>
    internal static readonly TimeSpan Smoke = TimeSpan.FromMinutes(10);

    /// <summary>FS-13 §3's per-file budget: the wall-clock one corpus file may spend in steps 1–6.</summary>
    /// <remarks>
    /// <para><strong>Fifteen minutes, and the number is an apparatus decision rather than a
    /// measurement</strong> — FS-13 <c>OPEN-37</c> carries what would settle it. Three readings
    /// stand behind the choice, all from the 360-entry public mirror on 2026-12-04. A pass that
    /// capped each file at <strong>420 s</strong> cut off three ids; two of those three
    /// (<c>PUB-0059</c>, <c>PUB-0255</c>) then scored cleanly on a quieter machine, so 420 s is
    /// below what a scoreable file can need under load and a budget there would convert a busy box
    /// into unmeasured corpus. The third never terminated at all. §2.2 rule 1's <strong>300 s</strong>
    /// is the only other per-file number in FS-13 and is deliberately not reused: it budgets one
    /// Excel export, while this budgets a render plus two rasterisations plus a window walk plus two
    /// text extractions plus a score — strictly more work over the same document.</para>
    /// <para><strong>What it is not:</strong> a claim about any file. A budget this far above the
    /// corpus's own distribution is a bound on how long a run will wait before it says so, which is
    /// the only property that makes the nightly terminate. Lowering it to something closer to the
    /// distribution needs the distribution measured first, which is <c>OPEN-37</c>'s task.</para>
    /// </remarks>
    internal static readonly TimeSpan PerFile = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Whether an elapsed time has spent the budget.
    /// </summary>
    /// <param name="elapsed">What the run took.</param>
    /// <param name="budget">The budget it was given.</param>
    /// <returns><see langword="true"/> when the run is over budget.</returns>
    /// <remarks>
    /// Strict: §4.1 writes "budget &lt; 10 minutes", so exactly ten minutes is already outside it.
    /// A boundary chosen the other way would let the one run that lands on the second pass, and the
    /// difference between the two readings is a coin toss nobody could reproduce.
    /// </remarks>
    internal static bool Exceeded(TimeSpan elapsed, TimeSpan budget) => elapsed >= budget;

    /// <summary>A duration as every message in this verb spells one: whole seconds, invariant.</summary>
    /// <param name="span">The duration.</param>
    /// <returns>E.g. <c>612 s</c>.</returns>
    /// <remarks>
    /// Whole seconds because the quantity is a ten-minute budget and a millisecond in the message
    /// would be precision nobody can act on — and because a rounded figure is the same figure on two
    /// machines that took the same time.
    /// </remarks>
    internal static string Spell(TimeSpan span) =>
        ((long)Math.Round(span.TotalSeconds, MidpointRounding.AwayFromZero))
            .ToString(CultureInfo.InvariantCulture) + " s";
}
