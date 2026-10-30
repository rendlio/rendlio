using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The two per-run facts FS-04 §5.7 needs before a <c>timePeriod</c> rule can be evaluated: the
/// reference date the run resolved to, and the date system the workbook's serials count from.
/// </summary>
/// <remarks>
/// <para><b>This assembly already carries a run date, and it is not this one.</b>
/// <see cref="RenderOptions.ReferenceDateTime"/> is FS-03 §11.2's <c>&amp;D</c>/<c>&amp;T</c> source
/// and FS-11's <c>TODAY()</c>/<c>NOW()</c> source, and <see cref="RenderOptions.Deterministic"/> sits
/// beside it — so the two ingredients §5.7's precedence takes <em>are</em> present in
/// <c>Rendlio.Layout</c>, and this type is a second run-date channel next to the first. That is
/// deliberate and it is not free; <b>FS-04 Open 18</b> is where the cost is recorded, and it names two
/// divergences that are real today. The short version: §5.7 wants a <see cref="DateOnly"/> resolved by
/// <em>its own</em> three-branch precedence, and <see cref="RenderOptions"/> cannot supply one —
/// FS-10 §7.1 has the host fold "stated date" and "today UTC" into <see cref="RenderOptions.ReferenceDateTime"/>
/// before the engine is called, so that one value cannot tell §5.7's first branch from its third,
/// and FS-03 §11.2 makes <see cref="RenderOptions.Deterministic"/> mean something §5.7 disagrees
/// with. Reading the options here would therefore be picking a side in an unrecorded conflict.</para>
/// <para>Whoever wires this at the §7 pipeline reads Open 18 first, not this paragraph.</para>
/// </remarks>
/// <param name="ReferenceDate">
/// §5.7's <b>R</b>, already resolved by <see cref="CfReferenceDate.Resolve"/> — resolved rather than
/// resolvable, so that nothing downstream of this type re-derives it and gets a different answer
/// from the one W2503 printed.
/// </param>
/// <param name="DateSystem">
/// The workbook's date system (FS-01 §4.4). It lives on <c>WorkbookModel</c> and not on
/// <c>Sheet</c>, so it travels here rather than being read off the sheet under evaluation; reading
/// it wrong shifts every serial in the file by 1 462 days.
/// </param>
public sealed record CfEvaluationContext(DateOnly ReferenceDate, DateSystem DateSystem)
{
    /// <summary>
    /// <see cref="ReferenceDate"/> as W2503's <c>{date}</c> hole and as FS-09 §3's detail text —
    /// ISO 8601, culture-invariant.
    /// </summary>
    /// <remarks>
    /// Formatted here rather than at the two call sites, because the ambient culture decides both
    /// the calendar and the digit shapes: under <c>ar-SA</c> a date formatted through the host's own
    /// culture comes out on the Hijri calendar, which would put a different string in the report for
    /// the same input bytes (FS-00 §3 R4). <c>Fs03SeamContractTests</c> is what keeps that culture
    /// out of this assembly at all, so <see cref="CultureInfo.InvariantCulture"/> is the only
    /// provider these files may name.
    /// </remarks>
    public string ReferenceDateText =>
        ReferenceDate.ToString(CfReferenceDate.IsoFormat, CultureInfo.InvariantCulture);
}

/// <summary>
/// FS-04 §5.7's reference-date precedence, as a pure function of the run's options.
/// </summary>
/// <remarks>
/// <para><b>The host date arrives as an argument.</b> §5.7's last branch is "the conversion-time UTC
/// date", and FS-00 §3 R3 forbids the engine to read a clock — RENDLIO002 fails the build on the
/// ambient APIs FS-00 §9 names, and FS-00 §3 R4 would be broken by any of their neighbours. So the
/// composition root outside <c>src/Rendlio.*</c> reads today's UTC date once and hands it in; this
/// function only says which of the three candidates wins.</para>
/// <para><b>Options parsing is not here.</b> FS-10 owns <c>--reference-date</c> and
/// <c>--deterministic</c>; this takes their already-parsed values, so the precedence is testable
/// without a command line and states its rule in one place.</para>
/// <para><b>It does not read <see cref="RenderOptions"/>, and that is a recorded choice.</b> The two
/// values this function takes are already on that type —
/// <see cref="RenderOptions.ReferenceDateTime"/> and <see cref="RenderOptions.Deterministic"/> — so a
/// reader is entitled to ask why they are not simply read. Two reasons, both in
/// <b>FS-04 Open 18</b>: FS-10 §7.1 has the host fold "the stated date" and "today UTC" into that one
/// property before the engine is called, so it cannot separate §5.7's first branch from its third;
/// and FS-03 §11.2 gives <c>--deterministic</c> a meaning §5.7's precedence contradicts. Neither is
/// this front's to settle, so the conflict is filed and §5.7 is implemented verbatim.</para>
/// </remarks>
public static class CfReferenceDate
{
    /// <summary>
    /// The format FS-04 §5.7 and FS-10 write a reference date in — <c>--reference-date
    /// YYYY-MM-DD</c>, and W2503's <c>{date}</c>.
    /// </summary>
    public const string IsoFormat = "yyyy-MM-dd";

    /// <summary>
    /// §5.7's reference date in <c>--deterministic</c> mode: <b>2000-01-01</b>.
    /// </summary>
    /// <remarks>
    /// <para>A fixed date rather than a fixed <em>offset</em> from anything, which is what makes a
    /// deterministic run's <c>timePeriod</c> output byte-identical tomorrow (FS-00 §3 R4).</para>
    /// <para>Named for the date and not for the mode, because
    /// <see cref="RenderOptions.Deterministic"/> is one namespace away and is a
    /// <see cref="bool"/> — and <see cref="Resolve"/>'s body puts the two spellings on one line.</para>
    /// </remarks>
    public static DateOnly DeterministicReferenceDate { get; } = new(2000, 1, 1);

    /// <summary>
    /// Which date §5.7 evaluates this run's <c>timePeriod</c> rules against.
    /// </summary>
    /// <param name="referenceDate">
    /// <c>--reference-date</c>, or <see langword="null"/> when the run did not state one.
    /// <b>Expect it to be non-null at the real call site:</b> FS-10 §7.1 resolves that option's
    /// "default = today UTC" <em>in the host, before the engine is called</em>, and calls a null in a
    /// completed conversion's report a defect. Null is therefore the shape of a caller that has not
    /// resolved it yet, not of an ordinary run — which makes the other two branches of this function
    /// reachable mostly from tests. FS-04 Open 18 records that, because it is a fact about FS-10 and
    /// not something §5.7 says.
    /// </param>
    /// <param name="deterministic">Whether the run is in <c>--deterministic</c> mode.</param>
    /// <param name="hostTodayUtc">
    /// Today's date in UTC, read by the caller. Ignored unless both branches above decline, so a
    /// caller with no clock to read may pass any value it likes for a deterministic run — see the
    /// remarks on <see cref="CfReferenceDate"/> for why it is a parameter at all.
    /// </param>
    /// <returns>§5.7's <b>R</b>.</returns>
    /// <remarks>
    /// The order is §5.7's own and is a precedence, not a set of cases: an explicit
    /// <c>--reference-date</c> wins <em>including</em> in deterministic mode, because §5.7 puts it
    /// first and a run that pinned a date has already said what it wants to be reproducible against.
    /// FS-03 §11.2 reads <c>--deterministic</c> the other way for its own field codes — that
    /// divergence is FS-04 Open 18's first half, and it is filed rather than reconciled here.
    /// </remarks>
    public static DateOnly Resolve(DateOnly? referenceDate, bool deterministic, DateOnly hostTodayUtc) =>
        referenceDate ?? (deterministic ? DeterministicReferenceDate : hostTodayUtc);
}
