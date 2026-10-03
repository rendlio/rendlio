using System.Globalization;

namespace Rendlio.Tools.SecStatus;

/// <summary>
/// The one place this tool turns text into a point in time.
/// </summary>
/// <remarks>
/// <para><strong>An instant, not a wall-clock reading.</strong> This tool documents exactly two
/// inputs — the tree and <c>--now</c> — and everything else the output moves with is a hidden
/// third one. <see cref="DateTimeOffset.TryParse(string, IFormatProvider, DateTimeStyles, out DateTimeOffset)"/>
/// under <see cref="DateTimeStyles.RoundtripKind"/> is exactly such a hole: it preserves an offset
/// when the text carries one and quietly supplies <see cref="TimeZoneInfo.Local"/> when it does
/// not. So <c>2026-08-21T00:00:00</c> is not read as the instant it spells; it is read as a
/// reading taken on whoever's machine ran the tool.</para>
/// <para>That is refused here rather than guessed, because the contract is already written that
/// way: the usage line and <c>README.md</c> both call the argument an ISO-8601 <em>instant</em>,
/// and <c>SEC012</c> exists to reject a timestamp that is not one. Assuming UTC would also remove
/// the host dependency, but it would bless the mistake it is most likely to meet — a filer typing
/// their own local time into a field called <c>discoveredUtc</c>, under a 24-hour deadline, whose
/// value then silently mis-ages an FS-12 §14.5 clock by their offset. Refusing can never
/// reinterpret a clock somebody wrote; it can only ask them to say which one they meant.</para>
/// <para>Both parse sites go through this, so they cannot drift apart again — having the same
/// wrong call written out twice is how the defect reached two entry points at once.</para>
/// </remarks>
internal static class Iso8601Instant
{
    /// <summary>Why a value was not usable as an instant.</summary>
    internal enum Failure
    {
        /// <summary>It parsed and it names a point in time.</summary>
        None,

        /// <summary>Not a date-time at all.</summary>
        NotADateTime,

        /// <summary>
        /// A valid ISO-8601 <em>local</em> date-time: no <c>Z</c>, no <c>±hh:mm</c>. Reported apart
        /// from <see cref="NotADateTime"/> because the two need different advice — one is a typo,
        /// the other is a missing designator on something that otherwise looks right.
        /// </summary>
        NoOffsetDesignator,
    }

    /// <summary>Parses an ISO-8601 instant, normalised to UTC.</summary>
    /// <param name="text">The candidate text.</param>
    /// <param name="instant">The instant, in UTC, when the text names one.</param>
    /// <returns><see cref="Failure.None"/> on success, otherwise why not.</returns>
    internal static Failure TryParse(string? text, out DateTimeOffset instant)
    {
        instant = default;

        if (string.IsNullOrWhiteSpace(text))
        {
            return Failure.NotADateTime;
        }

        // Two parses, because neither answers the whole question alone. DateTimeOffset gives the
        // value but cannot say whether the text carried a designator; DateTime under RoundtripKind
        // reports that absence as DateTimeKind.Unspecified, which is the only way to see it.
        if (!DateTime.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out DateTime probe))
        {
            return Failure.NotADateTime;
        }

        if (probe.Kind == DateTimeKind.Unspecified)
        {
            return Failure.NoOffsetDesignator;
        }

        if (!DateTimeOffset.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out DateTimeOffset parsed))
        {
            return Failure.NotADateTime;
        }

        instant = parsed.ToUniversalTime();
        return Failure.None;
    }

    /// <summary>
    /// The reason clause both call sites append, so a refusal explains itself the same way
    /// wherever it is met.
    /// </summary>
    /// <param name="failure">The failure to describe.</param>
    /// <returns>A clause beginning "is not an ISO-8601 instant".</returns>
    internal static string Explain(Failure failure) =>
        failure == Failure.NoOffsetDesignator
            ? "is not an ISO-8601 instant — it carries no 'Z' and no ±hh:mm offset, so it names a "
                + "wall-clock reading rather than a point in time"
            : "is not an ISO-8601 instant";
}
