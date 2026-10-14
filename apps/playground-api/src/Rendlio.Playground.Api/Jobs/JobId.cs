namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// The job identifier grammar: a lowercase hyphenated GUID, and nothing else.
/// </summary>
/// <remarks>
/// <para><b>An identifier outside the grammar is a 404, never a 400.</b> A 400 would tell a caller
/// probing <c>GET /v1/conversions/{jobId}</c> that its guess was the wrong <em>shape</em> — which is
/// the one hint that turns an unguessable 122-bit token into a search. FS-16 §3.2 already makes the
/// unknown and the expired job indistinguishable; the malformed one joins them, on the same status,
/// the same body and without a storage round trip that could be timed apart from a hit.</para>
/// <para><b>Why not <see cref="Guid.TryParseExact(string, string, out Guid)"/> with <c>"D"</c>.</b>
/// It accepts upper-case hex, so <c>2F681B04-…</c> and <c>2f681b04-…</c> would both parse and both
/// address the same job — but the blob path is built from the string a caller sent, and blob names
/// are case-sensitive. Two spellings of one job would be two different lookups, one of which always
/// misses. The canonical lower-case form is the only one this API accepts, so the identifier it
/// issues is the identifier it answers to.</para>
/// </remarks>
internal static class JobId
{
    /// <summary>Length of the canonical form: 32 hex digits and four hyphens.</summary>
    internal const int Length = 36;

    /// <summary>The offsets the four hyphens sit at, in <c>8-4-4-4-12</c>.</summary>
    private static readonly int[] HyphenOffsets = [8, 13, 18, 23];

    /// <summary>Whether <paramref name="value"/> is a lowercase hyphenated GUID.</summary>
    /// <param name="value">The candidate, as it arrived on the route.</param>
    /// <returns><see langword="true"/> when the value is in the canonical form.</returns>
    internal static bool IsWellFormed(string? value)
    {
        if (value is null || value.Length != Length)
        {
            return false;
        }

        for (int i = 0; i < Length; i++)
        {
            char character = value[i];
            bool expectHyphen = Array.IndexOf(HyphenOffsets, i) >= 0;

            // Explicit ASCII ranges, not char.IsDigit / char.IsAsciiLetterLower composition: the
            // Unicode-aware predicates would admit digits outside ASCII, which is not what a GUID
            // is and not what a blob path may carry.
            bool ok = expectHyphen
                ? character == '-'
                : character is (>= '0' and <= '9') or (>= 'a' and <= 'f');

            if (!ok)
            {
                return false;
            }
        }

        return true;
    }
}
