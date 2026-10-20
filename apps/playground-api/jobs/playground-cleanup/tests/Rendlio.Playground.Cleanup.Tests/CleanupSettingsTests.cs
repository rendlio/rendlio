using System.Globalization;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// The job's start-up contract: which settings it reads, and which values it refuses.
/// </summary>
/// <remarks>
/// A cron job's configuration is only ever wrong at 02:15 on a Sunday, so every refusal below names
/// the key and the value in its message. None of these rows touches storage.
/// </remarks>
public sealed class CleanupSettingsTests
{
    [Fact]
    public void An_unset_ttl_is_the_FS16_section_6_hour()
    {
        CleanupSettings settings = Read(account: "playstore");

        settings.Ttl.ShouldBe(TimeSpan.FromMinutes(60));
        CleanupSettings.DefaultTtlMinutes.ShouldBe(60);
    }

    [Fact]
    public void A_configured_ttl_is_read_in_minutes()
    {
        Read(account: "playstore", ttl: "15").Ttl.ShouldBe(TimeSpan.FromMinutes(15));
    }

    [Fact]
    public void An_account_name_selects_the_keyless_shape()
    {
        CleanupSettings settings = Read(account: "playstore");

        settings.UsesManagedIdentity.ShouldBeTrue();
        settings.AccountName.ShouldBe("playstore");
        settings.ConnectionString.ShouldBeNull();
    }

    [Fact]
    public void A_connection_string_selects_the_development_shape()
    {
        CleanupSettings settings = Read(connection: Azurite.DevelopmentConnection);

        settings.UsesManagedIdentity.ShouldBeFalse();
        settings.ConnectionString.ShouldBe(Azurite.DevelopmentConnection);
        settings.AccountName.ShouldBeNull();
    }

    [Fact]
    public void Both_connection_shapes_at_once_is_refused()
    {
        // Not "prefer the account name": a deployment that carries both has one of them by mistake,
        // and guessing which would decide silently whether a key is in play.
        Should.Throw<InvalidOperationException>(() => Read(account: "playstore", connection: Azurite.DevelopmentConnection))
            .Message.ShouldContain(CleanupSettings.StorageConnectionKey, Case.Sensitive);
    }

    [Fact]
    public void Neither_connection_shape_is_refused()
    {
        Should.Throw<InvalidOperationException>(() => Read())
            .Message.ShouldContain(CleanupSettings.StorageAccountKey, Case.Sensitive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_setting_is_the_same_as_an_unset_one(string blank)
    {
        // Container Apps hands an unset environment variable through as an empty string often
        // enough that "set to nothing" has to mean "not set" rather than "set to a malformed
        // value".
        Read(account: "playstore", connection: blank, ttl: blank).Ttl.ShouldBe(TimeSpan.FromMinutes(60));
    }

    [Theory]
    [InlineData("sixty")]
    [InlineData("60.5")]
    [InlineData("1e2")]
    [InlineData("60 minutes")]
    public void A_ttl_that_is_not_a_whole_number_of_minutes_is_refused(string ttl)
    {
        Should.Throw<InvalidOperationException>(() => Read(account: "playstore", ttl: ttl))
            .Message.ShouldContain(CleanupSettings.TtlMinutesKey, Case.Sensitive);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void A_ttl_of_zero_or_less_is_refused(string ttl)
    {
        // Zero is not a shorter retention; it is a race with every conversion in flight.
        Should.Throw<InvalidOperationException>(() => Read(account: "playstore", ttl: ttl))
            .Message.ShouldContain("at least 1 minute", Case.Sensitive);
    }

    [Fact]
    public void A_ttl_longer_than_the_FS16_section_6_hour_is_refused()
    {
        // The one refusal that is a reading of the spec rather than of the value: FS-16 §6 states
        // the retention as "<= 1 h", so 61 is not a longer window but a different promise.
        Should.Throw<InvalidOperationException>(
                () => Read(account: "playstore", ttl: (CleanupSettings.MaximumTtlMinutes + 1).ToString(CultureInfo.InvariantCulture)))
            .Message.ShouldContain("FS-16", Case.Sensitive);

        Read(account: "playstore", ttl: CleanupSettings.MaximumTtlMinutes.ToString(CultureInfo.InvariantCulture))
            .Ttl.ShouldBe(TimeSpan.FromMinutes(CleanupSettings.MaximumTtlMinutes));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("thisaccountnameisfartoolongforazure")]
    [InlineData("Playstore")]
    [InlineData("play-store")]
    [InlineData("play store")]
    public void An_account_name_no_storage_account_could_have_is_refused(string account)
    {
        // A typo that reached the endpoint builder would produce a plausible URL pointing at
        // somebody else's account, which fails later and less clearly than here.
        Should.Throw<InvalidOperationException>(() => Read(account: account))
            .Message.ShouldContain(CleanupSettings.StorageAccountKey, Case.Sensitive);
    }

    [Fact]
    public void Every_setting_is_in_the_PLAY_namespace()
    {
        // RENDLIO_* is the engine's family (FS-00 §2); this lane's switches are PLAY_*
        // (apps/README.md). A collision would be an operator setting one service's flag on another.
        foreach (string key in new[]
        {
            CleanupSettings.StorageAccountKey,
            CleanupSettings.StorageConnectionKey,
            CleanupSettings.TtlMinutesKey,
        })
        {
            key.ShouldStartWith("PLAY_", Case.Sensitive);
        }
    }

    [Fact]
    public void Reading_from_a_null_reader_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => CleanupSettings.Read(null!));
    }

    private static CleanupSettings Read(string? account = null, string? connection = null, string? ttl = null) =>
        CleanupSettings.Read(key => key switch
        {
            CleanupSettings.StorageAccountKey => account,
            CleanupSettings.StorageConnectionKey => connection,
            CleanupSettings.TtlMinutesKey => ttl,
            _ => null,
        });
}
