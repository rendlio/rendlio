using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rendlio.Playground.Api.RateLimiting;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The FS-16 §8.2 settings at boot: the defaults, the values that fail the boot, and the one
/// absence that deliberately does not.
/// </summary>
/// <remarks>
/// These are read once per revision and shape an abuse-response control, so a malformed value is a
/// deploy mistake and belongs in the startup log rather than in the first request — the discipline
/// the README already publishes for the CORS and gallery settings, extended to these.
/// </remarks>
public sealed class RateLimitSettingsTests
{
    [Fact]
    public void The_defaults_are_the_fs16_numbers_and_the_provisioned_table()
    {
        PlaygroundSettings settings = Read();

        settings.RatePerHour.ShouldBe(10);
        settings.RatePerDay.ShouldBe(30);
        settings.RateLimitsTable.ShouldBe("RateLimits");
        settings.ClientIpHeader.ShouldBe("CF-Connecting-IP");
        settings.StorageAccount.ShouldBeNull();
        settings.StorageEmulator.ShouldBeNull();
        settings.HasRateLimitStorage.ShouldBeFalse();
    }

    [Fact]
    public void Configured_limits_replace_the_defaults()
    {
        PlaygroundSettings settings = Read(
            (PlaygroundSettings.RatePerHourKey, "3"),
            (PlaygroundSettings.RatePerDayKey, "7"));

        settings.RatePerHour.ShouldBe(3);
        settings.RatePerDay.ShouldBe(7);
    }

    [Theory]
    [InlineData("0")]        // a limit of zero would close the playground through the wrong lever
    [InlineData("-1")]
    [InlineData("+10")]      // strictly decimal: a sign is not a number of requests
    [InlineData(" 10")]
    [InlineData("10 ")]
    [InlineData("1_0")]
    [InlineData("10.0")]
    [InlineData("1e1")]
    [InlineData("ten")]
    [InlineData("99999999999999999999")]
    public void A_malformed_limit_fails_the_boot(string configured)
    {
        Should.Throw<InvalidOperationException>(() => Read((PlaygroundSettings.RatePerHourKey, configured)));
        Should.Throw<InvalidOperationException>(() => Read((PlaygroundSettings.RatePerDayKey, configured)));
    }

    [Theory]
    [InlineData("ab")]                  // too short for an Azure table name
    [InlineData("1RateLimits")]         // must start with a letter
    [InlineData("rate-limits")]         // letters and digits only
    [InlineData("rate limits")]
    [InlineData("Rate.Limits")]
    public void A_malformed_table_name_fails_the_boot(string configured)
    {
        // The service's own refusal would arrive on the first request as a 400 naming nothing an
        // operator can act on — and on a quiet revision, hours after the deploy that broke it.
        Should.Throw<InvalidOperationException>(() => Read((PlaygroundSettings.RateLimitsTableKey, configured)));
    }

    [Fact]
    public void A_blank_client_ip_header_is_a_choice_rather_than_a_default()
    {
        // "Not behind a proxy": no header to trust, so the socket address alone. Distinct from
        // unset, which is CF-Connecting-IP.
        Read((PlaygroundSettings.ClientIpHeaderKey, "")).ClientIpHeader.ShouldBe(string.Empty);
        Read((PlaygroundSettings.ClientIpHeaderKey, "X-Real-IP")).ClientIpHeader.ShouldBe("X-Real-IP");
        Read().ClientIpHeader.ShouldBe(PlaygroundSettings.DefaultClientIpHeader);
    }

    [Theory]
    [InlineData("X Real IP")]
    [InlineData("X-Real-IP:")]
    [InlineData("X-Real-IP\u0007")]   // a control character, which Trim() does not remove
    [InlineData("X-Real-IP@example")]
    public void A_header_name_that_is_not_a_token_fails_the_boot(string configured)
    {
        Should.Throw<InvalidOperationException>(() => Read((PlaygroundSettings.ClientIpHeaderKey, configured)));
    }

    [Theory]
    [InlineData(" X-Real-IP ")]
    [InlineData("X-Real-IP\n")]
    public void Whitespace_around_a_header_name_is_trimmed_rather_than_refused(string configured)
    {
        // A trailing newline is what a here-document or a copied value leaves behind, not a
        // deployment saying something. Trimmed, exactly as every other setting in this class is —
        // whereas whitespace INSIDE the name is refused above, because that cannot be an accident
        // of transport.
        Read((PlaygroundSettings.ClientIpHeaderKey, configured)).ClientIpHeader.ShouldBe("X-Real-IP");
    }

    [Fact]
    public void The_identity_shape_is_an_account_name_and_nothing_else()
    {
        PlaygroundSettings settings = Read((PlaygroundSettings.StorageAccountKey, "placeholderstorage"));

        settings.StorageAccount.ShouldBe("placeholderstorage");
        settings.StorageEmulator.ShouldBeNull();
        settings.HasRateLimitStorage.ShouldBeTrue();
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("Rendlio")]                            // storage account names are lower case
    [InlineData("rendlio-storage")]
    [InlineData("averyveryverylongaccountname12345")]
    [InlineData("DefaultEndpointsProtocol=https;AccountName=x;AccountKey=k")]
    public void An_account_name_that_is_not_one_fails_the_boot(string configured)
    {
        // The last row is the one that matters: a connection string in the account-name setting is
        // how a storage key would arrive in configuration, and the shape check refuses it before it
        // can be read as a name.
        Should.Throw<InvalidOperationException>(() => Read((PlaygroundSettings.StorageAccountKey, configured)));
    }

    [Theory]
    [InlineData("UseDevelopmentStorage=true")]
    [InlineData("usedevelopmentstorage=TRUE")]
    [InlineData("DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=Eby8;TableEndpoint=http://127.0.0.1:20002/devstoreaccount1;")]
    public void The_emulator_shape_takes_the_emulator(string configured)
    {
        // The third row is the one the local loop actually needs: Azurite on a non-default port
        // cannot be addressed by UseDevelopmentStorage=true, and the key it carries is the
        // published emulator credential rather than a secret.
        PlaygroundSettings settings = Read((PlaygroundSettings.StorageEmulatorKey, configured));

        settings.StorageEmulator.ShouldBe(configured);
        settings.StorageAccount.ShouldBeNull();
        settings.HasRateLimitStorage.ShouldBeTrue();
    }

    [Fact]
    public void A_real_account_key_in_the_emulator_setting_fails_the_boot()
    {
        // This is what makes "managed identity for table access, no secrets in config" a property
        // of the code rather than of everyone's diligence: the only shape that reaches a real
        // account is PLAY_STORAGE_ACCOUNT, which is a name and carries no credential.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read((
                PlaygroundSettings.StorageEmulatorKey,
                "DefaultEndpointsProtocol=https;AccountName=placeholderstorage;AccountKey=c2VjcmV0Cg==;")));

        failure.Message.ShouldNotContain("c2VjcmV0Cg==", Case.Insensitive,
            "a boot failure that echoed the value would print the key it is refusing");
        failure.Message.ShouldContain(PlaygroundSettings.StorageAccountKey, Case.Sensitive);
    }

    [Fact]
    public void Configuring_both_storage_shapes_fails_the_boot()
    {
        // Which one wins would otherwise be an accident of provider order, and the two point at
        // different accounts by construction.
        Should.Throw<InvalidOperationException>(() => Read(
            (PlaygroundSettings.StorageAccountKey, "placeholderstorage"),
            (PlaygroundSettings.StorageEmulatorKey, "UseDevelopmentStorage=true")));
    }

    [Fact]
    public void Configuring_neither_storage_shape_boots_with_a_limiter_that_allows()
    {
        // Deliberately NOT a boot failure: refusing to start would make one missing environment
        // variable take down GET /v1/samples too, and that gallery is what the site island falls
        // back TO. FS-16 §8.1 ranks the layers — Cloudflare's rule is the authoritative one.
        using WebApplication app = PlaygroundApiHost.Build([]);

        app.Services.GetRequiredService<IRateLimiter>().ShouldBeOfType<UnconfiguredRateLimiter>();
    }

    [Fact]
    public void A_configured_storage_account_gets_the_table_backed_limiter()
    {
        using WebApplication app = PlaygroundApiHost.Build(
            [],
            builder => builder.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [PlaygroundSettings.StorageEmulatorKey] = "UseDevelopmentStorage=true",
            }));

        // Resolving the limiter builds the TableServiceClient and nothing else — no round trip, so
        // this test needs no emulator running.
        app.Services.GetRequiredService<IRateLimiter>().ShouldBeOfType<FixedWindowRateLimiter>();
        app.Services.GetRequiredService<IRateLimitCounterStore>().ShouldBeOfType<TableRateLimitCounterStore>();
    }

    private static PlaygroundSettings Read(params (string Key, string? Value)[] settings) =>
        PlaygroundSettings.Read(new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(
                setting => setting.Key,
                setting => setting.Value,
                StringComparer.Ordinal))
            .Build());
}
