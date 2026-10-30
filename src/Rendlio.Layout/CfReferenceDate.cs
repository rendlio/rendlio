using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The two per-run facts FS-04 §5.7 needs before a <c>timePeriod</c> rule can be evaluated: the
/// reference date the run resolved to, and the date system the workbook's serials count from.
/// </summary>
/// <param name="ReferenceDate">
/// §5.7's <b>R</b>, already resolved by <see cref="CfReferenceDate.Resolve"/>. Resolved rather than
/// resolvable, so nothing downstream of this type can re-derive it — and so no part of the engine
/// holds the ingredients (a flag and a host date) that would let it.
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
    /// A fixed date rather than a fixed <em>offset</em> from anything, which is what makes a
    /// deterministic run's <c>timePeriod</c> output byte-identical tomorrow (FS-00 §3 R4).
    /// </remarks>
    public static DateOnly Deterministic { get; } = new(2000, 1, 1);

    /// <summary>
    /// Which date §5.7 evaluates this run's <c>timePeriod</c> rules against.
    /// </summary>
    /// <param name="referenceDate">
    /// <c>--reference-date</c>, or <see langword="null"/> when the run did not state one.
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
    /// </remarks>
    public static DateOnly Resolve(DateOnly? referenceDate, bool deterministic, DateOnly hostTodayUtc) =>
        referenceDate ?? (deterministic ? Deterministic : hostTodayUtc);
}
