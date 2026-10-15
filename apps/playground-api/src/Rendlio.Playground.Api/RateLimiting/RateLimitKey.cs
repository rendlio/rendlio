using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>
/// The FS-16 §8.2 counter key: <c>SHA-256(clientIp + UTC-date salt)</c>, lower-case hex.
/// </summary>
/// <remarks>
/// <para><b>The digest is the whole point.</b> §8.2 stores "only counts … never raw IPs", so the
/// address never reaches a row, a column, a log line or a metric — the partition key is this digest
/// and nothing else derives from the address at all. A row therefore says how many requests some
/// caller made in some window, and nothing about who.</para>
/// <para><b>Why the date is in the material.</b> The salt is the UTC date of the window being
/// counted, so the same address hashes to a different key tomorrow. Two days of the table cannot be
/// joined on the key: "this counter and that counter are the same caller" stops being answerable
/// the moment the date rolls, which is what makes the 48-hour purge a retention boundary rather
/// than a tidying job.</para>
/// <para><b>What it is not.</b> A digest is not an encryption of the address. IPv4 is a 32-bit
/// space and the salt is a value an attacker with the table already knows, so somebody holding a
/// dump could enumerate candidate addresses against a key. The mitigation FS-16 §8.2 chose is
/// retention — the rows are gone in 48 hours — not secrecy of the digest, and this implementation
/// is the FS's rule rather than a stronger one invented here. See the README, "What the hash does
/// and does not do".</para>
/// <para><b>The separator.</b> The material is <c>clientIp + "|" + yyyy-MM-dd</c>. A separator that
/// cannot appear in either half is what stops two different pairs sharing a key: without it
/// <c>10.0.0.1</c> on <c>2026-10-08</c> and <c>10.0.0.12</c> on <c>026-08-24</c> would be the same
/// string. <c>|</c> is legal in neither an <see cref="System.Net.IPAddress"/> rendering nor an ISO
/// date.</para>
/// </remarks>
internal static class RateLimitKey
{
    /// <summary>The date format of the salt — the UTC calendar date, ISO 8601.</summary>
    internal const string SaltFormat = "yyyy-MM-dd";

    /// <summary>The separator between the address and the salt.</summary>
    private const string Separator = "|";

    /// <summary>
    /// The counter key for <paramref name="clientIp"/> on the UTC date of
    /// <paramref name="window"/>.
    /// </summary>
    /// <param name="clientIp">
    /// The caller's address, as <see cref="ClientIp.Resolve"/> normalised it. Never stored, never
    /// logged, and not recoverable from the return value without a search of the address space.
    /// </param>
    /// <param name="window">
    /// The window being counted. Only its UTC date is used, so the hour and day counters of one
    /// caller on one date share a key — and therefore a partition, which is what lets them be read
    /// without a cross-partition query.
    /// </param>
    /// <returns>64 lower-case hex characters. Always a legal Azure Table <c>PartitionKey</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="clientIp"/> is null or blank.</exception>
    internal static string Compute(string clientIp, RateLimitWindow window)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientIp);

        string material = string.Concat(
            clientIp,
            Separator,
            window.Start.ToString(SaltFormat, CultureInfo.InvariantCulture));

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }
}
