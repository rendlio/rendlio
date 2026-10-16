using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Tests.Fakes;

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
        settings.HasStorage.ShouldBeFalse();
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
        settings.HasStorage.ShouldBeTrue();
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
    // A connection string pasted into the account-name setting: the mistake the row above refuses,
    // now asserted on what the refusal SAYS.
    [InlineData("DefaultEndpointsProtocol=https;AccountName=placeholderstorage;AccountKey=c2VjcmV0Cg==;")]
    // A SAS-bearing service URL, which is what an operator copies out of the portal's "connection
    // string" blade or out of Storage Explorer.
    [InlineData("https://placeholderstorage.blob.core.windows.net/?sv=2026-06-06&sig=c2VjcmV0Cg==&se=2026-08-25T13:00:00Z")]
    public void A_credential_in_the_account_setting_does_not_reach_the_boot_log(string configured)
    {
        // The account-name arm fires BEFORE the value has been validated, so what it holds may be
        // anything — and these exceptions are unhandled at Program.cs, so the string reaches stderr,
        // the revision's log stream and Log Analytics from there. A guard that rejects a credential
        // and then prints it has moved that credential somewhere more widely readable than the
        // configuration it came from. Same rule the emulator arm already followed; this is the arm
        // that did not.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read((PlaygroundSettings.StorageAccountKey, configured)));

        failure.Message.ShouldNotContain("c2VjcmV0Cg==", Case.Insensitive,
            "a boot failure that echoed the value would print the credential it is refusing");
        failure.Message.ShouldNotContain(configured, Case.Sensitive);

        // Still actionable without it: the setting is named and the sentence says what a legal
        // value is, which is everything the operator cannot already see in their own configuration.
        failure.Message.ShouldContain(PlaygroundSettings.StorageAccountKey, Case.Sensitive);
        failure.Message.ShouldContain("3-24 lower-case letters and digits", Case.Sensitive);
    }

    [Fact]
    public void Configuring_both_storage_shapes_does_not_echo_either_value()
    {
        // The other arm that fires on an unvalidated account name. It is reachable with a
        // credential in exactly the same way: an operator who pasted a connection string into
        // PLAY_STORAGE_ACCOUNT and left PLAY_STORAGE_EMULATOR set gets this arm, not the one above.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(() => Read(
            (PlaygroundSettings.StorageAccountKey,
                "DefaultEndpointsProtocol=https;AccountName=placeholderstorage;AccountKey=c2VjcmV0Cg==;"),
            (PlaygroundSettings.StorageEmulatorKey, "UseDevelopmentStorage=true")));

        failure.Message.ShouldNotContain("c2VjcmV0Cg==", Case.Insensitive,
            "a boot failure that echoed the value would print the credential it is refusing");
        failure.Message.ShouldContain(PlaygroundSettings.StorageAccountKey, Case.Sensitive);
        failure.Message.ShouldContain(PlaygroundSettings.StorageEmulatorKey, Case.Sensitive);
    }

    [Theory]
    [InlineData("UseDevelopmentStorage=true")]
    [InlineData("usedevelopmentstorage=TRUE")]
    [InlineData("UseDevelopmentStorage=true;")]
    [InlineData("UseDevelopmentStorage=true;DevelopmentStorageProxyUri=http://127.0.0.1")]
    [InlineData("AccountName=DevStoreAccount1;AccountKey=Eby8")]
    [InlineData("DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=Eby8;TableEndpoint=http://127.0.0.1:20002/devstoreaccount1;")]
    [InlineData("DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;")]
    public void The_emulator_shape_takes_the_emulator(string configured)
    {
        // The AccountName rows are the ones the local loop actually needs: Azurite on a non-default
        // port cannot be addressed by UseDevelopmentStorage=true, and the key such a string carries
        // is the published emulator credential rather than a secret. The last row is Azurite's own
        // key in full — base64, so it ends in padding, which is why the parser splits a segment on
        // its FIRST '=' and not on every one.
        PlaygroundSettings settings = Read((PlaygroundSettings.StorageEmulatorKey, configured));

        settings.StorageEmulator.ShouldBe(configured);
        settings.StorageAccount.ShouldBeNull();
        settings.HasStorage.ShouldBeTrue();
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

    [Theory]
    // Account names that CONTAIN the emulator's. Both are legal, registrable Azure storage account
    // names — 3-24 lower-case alphanumerics — so a Contains() guard would have booted either with a
    // real key attached.
    [InlineData("DefaultEndpointsProtocol=https;AccountName=devstoreaccount1prod;AccountKey=c2VjcmV0Cg==;")]
    [InlineData("DefaultEndpointsProtocol=https;AccountName=devstoreaccount123;AccountKey=c2VjcmV0Cg==;")]
    // A second account name alongside the emulator's: the string names two accounts, and which one
    // wins is the SDK's business rather than this guard's.
    [InlineData("AccountName=devstoreaccount1;AccountName=placeholderstorage;AccountKey=c2VjcmV0Cg==")]
    // The shorthand, as a substring of a setting name that is not it.
    [InlineData("XUseDevelopmentStorage=true")]
    [InlineData("UseDevelopmentStorage=true1")]
    [InlineData("UseDevelopmentStorage=false;AccountName=devstoreaccount1")]
    // A key beside the shorthand, which supplies the emulator's credential itself: the key is
    // either dead weight or one that is being smuggled past the guard.
    [InlineData("UseDevelopmentStorage=true;AccountKey=c2VjcmV0Cg==")]
    // A SAS is a credential the local loop has no use for.
    [InlineData("AccountName=devstoreaccount1;SharedAccessSignature=sv=2024-11-04&sig=c2VjcmV0Cg==")]
    // Not a connection string at all: a bare word, and a segment with no value.
    [InlineData("devstoreaccount1")]
    [InlineData("AccountName=devstoreaccount1;rubbish")]
    [InlineData("=devstoreaccount1")]
    public void An_emulator_string_that_only_looks_like_the_emulator_fails_the_boot(string configured)
    {
        // The guard compares parsed segment VALUES rather than searching the string, because the
        // rows above are what a search accepts. It is not a live exploit — every one of them needs
        // an operator to configure it — but "no storage key can arrive through a service flag" is a
        // defence-in-depth claim four doc blocks make, and a claim that holds only for the shapes
        // nobody typed is not one.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read((PlaygroundSettings.StorageEmulatorKey, configured)));

        failure.Message.ShouldNotContain("c2VjcmV0Cg==", Case.Insensitive,
            "a boot failure that echoed the value would print the key it is refusing");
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
        //
        // "Neither shape" is spelled as two EMPTY entries rather than two absent keys. Absent, the
        // environment provider underneath answers, and a developer who exported
        // PLAY_STORAGE_EMULATOR — the value this lane's own README tells them to set — gets the
        // table-backed limiter here: a red test that says nothing about the code. See
        // PlaygroundServer.ConfigurationWithoutAmbientStorage, which is the one place that decides
        // what an unnamed PLAY_STORAGE_* is worth for this whole suite.
        using WebApplication app = PlaygroundApiHost.Build(
            [],
            builder => builder.AddInMemoryCollection(PlaygroundServer.ConfigurationWithoutAmbientStorage()));

        app.Services.GetRequiredService<IRateLimiter>().ShouldBeOfType<UnconfiguredRateLimiter>();
    }

    [Fact]
    public async Task The_unconfigured_limiter_keeps_the_real_one_s_contracts()
    {
        // It stands in for the deployed limiter on every revision with no storage, which is every
        // developer's `dotnet run`. A stand-in that accepted a blank address, or that ignored a
        // cancelled request, would let a caller discover the difference only in production — where
        // the real limiter is the one answering.
        var limiter = new UnconfiguredRateLimiter(new RecordingLogger<UnconfiguredRateLimiter>());

        (await limiter.TryAcquireAsync("203.0.113.7", default)).IsAllowed.ShouldBeTrue();

        await Should.ThrowAsync<ArgumentException>(() => limiter.TryAcquireAsync(" ", default));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => limiter.TryAcquireAsync("203.0.113.7", cancelled.Token));
    }

    [Fact]
    public void The_unconfigured_limiter_says_so_once_and_names_both_settings()
    {
        // The warning is the only thing standing between "the app-layer limit is off" and nobody
        // knowing. It has to name what would turn it on, or it is a line an operator reads and
        // cannot act on.
        var logger = new RecordingLogger<UnconfiguredRateLimiter>();

        _ = new UnconfiguredRateLimiter(logger);

        logger.All.ShouldContain("Warning", Case.Sensitive);
        logger.All.ShouldContain(PlaygroundSettings.StorageAccountKey, Case.Sensitive);
        logger.All.ShouldContain(PlaygroundSettings.StorageEmulatorKey, Case.Sensitive);
    }

    [Fact]
    public void A_configured_storage_account_gets_the_table_backed_limiter()
    {
        // Masked as well, in the other direction: naming ONE storage shape leaves the other to the
        // environment provider, and both set is a boot failure by design — so with
        // PLAY_STORAGE_ACCOUNT exported this test failed on "both are set" before the mask, without
        // ever reaching the limiter it is about.
        using WebApplication app = PlaygroundApiHost.Build(
            [],
            builder => builder.AddInMemoryCollection(PlaygroundServer.ConfigurationWithoutAmbientStorage(
                (PlaygroundSettings.StorageEmulatorKey, "UseDevelopmentStorage=true"))));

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
