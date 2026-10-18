using Microsoft.Extensions.Configuration;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// The two storage settings RE-442 added, and the invariant they exist to enforce: <b>the only way
/// this job can reach a real account is an account NAME plus its managed identity.</b>
/// </summary>
/// <remarks>
/// <para>"Managed identity for storage, no key in a setting" is a claim about the code, and these rows
/// are what make it one. A connection string carrying a key for any account but the emulator's cannot
/// start this job — so there is no configuration a mistaken or hostile revision could hold that would
/// give it shared-key access to anything real.</para>
/// <para>The parser under them is rule for rule the converter worker's and the API's, which the lane
/// README records as a deliberate third copy. That is precisely why it is re-asserted here rather than
/// trusted: three copies drift, and the sibling suites cannot see this one.</para>
/// </remarks>
public sealed class StorageSettingsTests
{
    [Fact]
    public void Given_no_storage_setting_When_the_settings_are_read_Then_the_job_still_boots_with_no_queue()
    {
        // Neither set is NOT a boot failure, deliberately: a job that refused to start inside ACA would
        // bury the reason in the platform's own diagnostics, whereas one that starts says it in a line a
        // human reads. HostCompositionTests asserts the registration that follows from this.
        EmailJobSettings settings = Read(new Dictionary<string, string?>
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "token",
        });

        settings.HasStorage.ShouldBeFalse();
        settings.StorageAccount.ShouldBeNull();
        settings.StorageEmulator.ShouldBeNull();
    }

    [Fact]
    public void Given_an_account_name_When_the_settings_are_read_Then_it_is_the_deployed_shape()
    {
        EmailJobSettings settings = Read(new Dictionary<string, string?>
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "token",
            [EmailJobSettings.StorageAccountKey] = "  placeholderstorage  ",
        });

        settings.StorageAccount.ShouldBe("placeholderstorage");
        settings.HasStorage.ShouldBeTrue();
    }

    [Fact]
    public void Given_both_storage_settings_When_the_settings_are_read_Then_the_boot_is_refused()
    {
        // Which one won would be an accident of configuration-provider order rather than a decision, and
        // the two point at different accounts by construction.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(() => Read(
            new Dictionary<string, string?>
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "token",
                [EmailJobSettings.StorageAccountKey] = "placeholderstorage",
                [EmailJobSettings.StorageEmulatorKey] = "UseDevelopmentStorage=true",
            }));

        failure.Message.ShouldContain(EmailJobSettings.StorageEmulatorKey);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("thisaccountnameislongerthantwentyfour")]
    [InlineData("Rendlio")]
    [InlineData("rendlio-storage")]
    [InlineData("rendlio_storage")]
    public void Given_a_value_that_is_not_an_account_name_When_the_settings_are_read_Then_the_boot_is_refused(
        string configured)
    {
        // 3-24 lower-case letters and digits. The shape matters beyond tidiness: it is what makes it
        // impossible to smuggle a connection string — and therefore a key — through the setting that
        // reaches real accounts.
        Should.Throw<InvalidOperationException>(() => Read(new Dictionary<string, string?>
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "token",
            [EmailJobSettings.StorageAccountKey] = configured,
        }));
    }

    [Theory]
    [InlineData("UseDevelopmentStorage=true")]
    [InlineData("usedevelopmentstorage=TRUE")]
    [InlineData("AccountName=devstoreaccount1;AccountKey=Eby8vd==;QueueEndpoint=http://127.0.0.1:10001/devstoreaccount1;")]
    [InlineData("DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=Eby8vd==;QueueEndpoint=http://127.0.0.1:55001/devstoreaccount1;")]
    public void Given_an_emulator_connection_When_the_settings_are_read_Then_the_developer_loop_is_configured(
        string configured)
    {
        // The last shape is the one Testcontainers hands the fixture: a mapped port. The endpoint host is
        // deliberately unchecked, which is what makes an Azurite on any port reachable — and is not a way
        // for a key to travel, because the only credential such a string may carry is the emulator's own
        // and shared-key authentication signs the account name it was given.
        EmailJobSettings settings = Read(new Dictionary<string, string?>
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "token",
            [EmailJobSettings.StorageEmulatorKey] = configured,
        });

        settings.StorageEmulator.ShouldBe(configured);
        settings.HasStorage.ShouldBeTrue();
        settings.StorageAccount.ShouldBeNull();
    }

    [Theory]
    [InlineData("AccountName=placeholderstorage;AccountKey=Eby8vd==;")]
    [InlineData("AccountName=devstoreaccount1prod;AccountKey=Eby8vd==;")]
    [InlineData("AccountName=devstoreaccount123;AccountKey=Eby8vd==;")]
    [InlineData("XUseDevelopmentStorage=true")]
    [InlineData("UseDevelopmentStorage=false")]
    [InlineData("AccountKey=Eby8vd==;")]
    [InlineData("UseDevelopmentStorage=true;AccountKey=Eby8vd==;")]
    [InlineData("SharedAccessSignature=sv=2022-11-02&ss=q&sig=abc")]
    [InlineData("AccountName=devstoreaccount1;SharedAccessSignature=sv=2022-11-02&ss=q&sig=abc")]
    [InlineData("nonsense")]
    public void Given_a_connection_that_is_not_only_the_emulator_When_the_settings_are_read_Then_the_boot_is_refused(
        string configured)
    {
        // THE security row of this file, and the reason the guard parses rather than searches. The middle
        // three are the shapes a substring test lets through: `devstoreaccount1prod` and
        // `devstoreaccount123` are legal registrable account names that CONTAIN
        // `AccountName=devstoreaccount1`, and `XUseDevelopmentStorage=true` contains
        // `UseDevelopmentStorage=true`. Each of them would carry a real account's key into this process.
        //
        // `UseDevelopmentStorage=true;AccountKey=…` is the one the guard's `!carriesKey ||
        // namesEmulatorAccount` clause exists for, and the only shape whose refusal this file did not
        // pin: the shorthand supplies the emulator's credential itself, so a key sitting beside it is
        // either dead weight or a smuggled one — and which account it belongs to is exactly what the
        // shorthand does not say. Naming the emulator account in full is what buys a key its place.
        Should.Throw<InvalidOperationException>(() => Read(new Dictionary<string, string?>
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "token",
            [EmailJobSettings.StorageEmulatorKey] = configured,
        }));
    }

    [Fact]
    public void Given_a_connection_string_pasted_into_the_account_setting_When_the_boot_is_refused_Then_the_key_is_not_echoed()
    {
        // The converter worker's own review finding, ported with the setting that causes it rather than
        // rediscovered here. EmailJobSettings.Read runs BEFORE the host is built, and
        // EmailJobHost.RunAsync writes the refusal to standard error — which on a deployed execution is
        // the console log and whatever Log Analytics workspace is wired to it. A message that
        // interpolated this value would put a storage account key in a wider and more durable sink than
        // the config store the operator mistyped it into.
        const string Key = "Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==";
        string pasted = $"DefaultEndpointsProtocol=https;AccountName=placeholderstorage;AccountKey={Key};";

        InvalidOperationException failure = Should.Throw<InvalidOperationException>(() => Read(
            new Dictionary<string, string?>
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "token",
                [EmailJobSettings.StorageAccountKey] = pasted,
            }));

        failure.Message.ShouldNotContain(Key);
        failure.Message.ShouldNotContain("AccountKey");

        // Still actionable, which is why it is a redaction and not silence: the key is named, the rule is
        // stated, and the length says "you pasted something" without saying what.
        failure.Message.ShouldContain(EmailJobSettings.StorageAccountKey);
        failure.Message.ShouldContain("never a key");
        failure.Message.ShouldContain(pasted.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Given_a_connection_string_pasted_into_the_account_setting_beside_an_emulator_Then_the_key_is_still_not_echoed()
    {
        // The both-set check fires FIRST, before the shape check that would otherwise catch the paste —
        // which is exactly how this gap stayed invisible on the sibling until its own review round. The
        // redaction is central rather than a literal at each throw site for this reason.
        const string Key = "Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==";

        InvalidOperationException failure = Should.Throw<InvalidOperationException>(() => Read(
            new Dictionary<string, string?>
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "token",
                [EmailJobSettings.StorageAccountKey] = $"AccountName=placeholderstorage;AccountKey={Key};",
                [EmailJobSettings.StorageEmulatorKey] = "UseDevelopmentStorage=true",
            }));

        failure.Message.ShouldNotContain(Key);
    }

    [Fact]
    public void Given_a_malformed_emulator_connection_When_the_boot_is_refused_Then_the_value_is_not_echoed_at_all()
    {
        // This branch passes "<redacted>" by hand, because the value it rejected is by construction a
        // connection string and there is no length worth reporting about one.
        const string Key = "Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==";

        InvalidOperationException failure = Should.Throw<InvalidOperationException>(() => Read(
            new Dictionary<string, string?>
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "token",
                [EmailJobSettings.StorageEmulatorKey] = $"AccountName=placeholderstorage;AccountKey={Key};",
            }));

        failure.Message.ShouldNotContain(Key);
        failure.Message.ShouldNotContain("placeholderstorage");
        failure.Message.ShouldContain(EmailJobSettings.EmulatorAccountName);
    }

    [Fact]
    public void An_ordinary_typo_is_still_echoed_so_the_refusal_stays_diagnosable()
    {
        // The other half of the redaction: it is scoped to values that could not be what any setting here
        // wants, so a plain mistake reads as it always did. A rule that redacted everything would trade a
        // leak for an unfixable boot failure.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(() => Read(
            new Dictionary<string, string?>
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "token",
                [EmailJobSettings.StorageAccountKey] = "Rendlio",
            }));

        failure.Message.ShouldContain("Rendlio");
    }

    /// <summary>The lease this job holds a message under, and the bound it is derived from.</summary>
    /// <remarks>
    /// Asserted as a relationship, not as two literals: the derivation is that a lease must outlast one
    /// Postmark request plus the delete that follows, so if the send timeout ever moves without this
    /// moving with it, the row that fails should be this one and not a duplicate e-mail in production.
    /// </remarks>
    [Fact]
    public void The_visibility_timeout_outlasts_a_send_by_enough_to_delete_the_message()
    {
        EmailJobSettings.VisibilityTimeout.ShouldBe(TimeSpan.FromSeconds(90));
        EmailJobSettings.VisibilityTimeout.ShouldBeGreaterThan(
            Mail.PostmarkEmailSender.RequestTimeout,
            "a lease that expires during a send redelivers a message whose e-mail is already in flight");
    }

    /// <summary>
    /// Reads settings from an explicit map, so the developer's own environment cannot decide a row.
    /// </summary>
    /// <param name="values">The configuration.</param>
    /// <returns>The settings.</returns>
    private static EmailJobSettings Read(Dictionary<string, string?> values) =>
        EmailJobSettings.Read(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
}
