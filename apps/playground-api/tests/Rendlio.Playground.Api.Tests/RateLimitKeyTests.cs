using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Playground.Api.RateLimiting;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §8.2's key, character by character: <c>SHA-256(clientIp + UTC-date salt)</c>, lower-case
/// hex, and nothing of the address left in it.
/// </summary>
/// <remarks>
/// This is the type the "never raw IPs" rule rests on, so the tests are about the two properties
/// that make it worth having: the address does not survive it, and the date does — so two days of
/// the table cannot be joined on a key.
/// </remarks>
public sealed class RateLimitKeyTests
{
    private const string Address = "203.0.113.7";

    [Fact]
    public void The_key_is_sha256_of_the_address_the_separator_and_the_utc_date()
    {
        // The digest spelled out independently: the FS names an algorithm and an input, and a test
        // that only compared Compute to itself would pass on any hash of anything.
        var window = RateLimitWindow.Day(At("2026-08-24T13:20:00Z"));

        string expected = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes("203.0.113.7|2026-08-24")));

        RateLimitKey.Compute(Address, window).ShouldBe(expected);
    }

    [Fact]
    public void The_hour_and_the_day_window_of_one_date_share_a_key()
    {
        // Which is what puts a caller's two counters in one partition — two point reads, no
        // cross-partition query — and is why the salt is the DATE rather than the window.
        DateTimeOffset now = At("2026-08-24T13:20:00Z");

        RateLimitKey.Compute(Address, RateLimitWindow.Hour(now))
            .ShouldBe(RateLimitKey.Compute(Address, RateLimitWindow.Day(now)));
    }

    [Fact]
    public void The_same_address_hashes_differently_on_the_next_utc_day()
    {
        // The unlinkability the date salt buys: without it, every row a caller ever produced would
        // share one key and the 48-hour purge would be a tidying job rather than a boundary.
        string monday = RateLimitKey.Compute(Address, RateLimitWindow.Day(At("2026-08-24T23:59:59Z")));
        string tuesday = RateLimitKey.Compute(Address, RateLimitWindow.Day(At("2026-08-25T00:00:00Z")));

        monday.ShouldNotBe(tuesday);
    }

    [Fact]
    public void Two_addresses_on_one_date_hash_differently()
    {
        var window = RateLimitWindow.Day(At("2026-08-24T13:20:00Z"));

        RateLimitKey.Compute("203.0.113.7", window)
            .ShouldNotBe(RateLimitKey.Compute("203.0.113.8", window));
    }

    [Fact]
    public void The_separator_stops_a_shifted_address_and_date_colliding()
    {
        // Without a separator the material would be concatenation, and "10.0.0.1" + "2026-08-24"
        // is the same string as "10.0.0.12" + "026-08-24". The second is not a date this code can
        // produce, but the property is the reason the separator is there and is worth pinning
        // rather than rediscovering.
        var window = RateLimitWindow.Day(At("2026-08-24T00:00:00Z"));

        string separated = RateLimitKey.Compute("10.0.0.1", window);
        string concatenated = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes("10.0.0.12026-08-24")));

        separated.ShouldNotBe(concatenated);
    }

    [Fact]
    public void The_key_is_sixty_four_lower_case_hex_characters()
    {
        // Lower case is the FS's spelling and it is also what makes the key stable: table keys
        // compare ordinally, so a digest rendered in upper case one day would be a different
        // partition from the same digest rendered in lower case the next.
        string key = RateLimitKey.Compute(Address, RateLimitWindow.Day(At("2026-08-24T13:20:00Z")));

        key.Length.ShouldBe(64);
        key.All(character => char.IsAsciiDigit(character) || (character >= 'a' && character <= 'f'))
            .ShouldBeTrue(key + " is not lower-case hex");
    }

    [Theory]
    [InlineData("203.0.113.7")]
    [InlineData("2001:db8::dead:beef")]
    [InlineData("unattributed")]
    public void The_key_carries_no_rendering_of_the_address(string address)
    {
        // The whole point, stated as a test. Checked two ways, because "the address is not a
        // substring" alone would still pass on a key that held it in pieces: the key must also
        // hold no '.' and no ':' at all, and every rendering of an address this service can
        // produce contains one or the other. Hex cannot.
        string key = RateLimitKey.Compute(address, RateLimitWindow.Day(At("2026-08-24T13:20:00Z")));

        key.ShouldNotContain(address, Case.Insensitive);
        key.ShouldNotContain(".", Case.Sensitive);
        key.ShouldNotContain(":", Case.Sensitive);
    }

    [Fact]
    public void The_key_is_a_legal_azure_table_partition_key()
    {
        // Table Storage rejects '/', '\', '#', '?' and the control ranges in a key, because a key
        // is part of the request URI. Hex cannot produce any of them — asserted rather than assumed,
        // because a future change to the rendering would break every write with a 400 at run time.
        string key = RateLimitKey.Compute(Address, RateLimitWindow.Day(At("2026-08-24T13:20:00Z")));

        key.IndexOfAny(['/', '\\', '#', '?']).ShouldBe(-1);
        key.Any(char.IsControl).ShouldBeFalse();
        key.Length.ShouldBeLessThan(1024);
    }

    [Fact]
    public void A_blank_address_is_a_programming_error()
    {
        // ClientIp.Resolve never returns one — it answers "unattributed" instead — so a blank here
        // is a caller that skipped it, and hashing "" would put every such request in one bucket by
        // accident rather than by decision.
        var window = RateLimitWindow.Day(At("2026-08-24T13:20:00Z"));

        Should.Throw<ArgumentException>(() => RateLimitKey.Compute(null!, window));
        Should.Throw<ArgumentException>(() => RateLimitKey.Compute(string.Empty, window));
        Should.Throw<ArgumentException>(() => RateLimitKey.Compute("  ", window));
    }

    private static DateTimeOffset At(string iso8601) => DateTimeOffset.Parse(
        iso8601,
        CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
