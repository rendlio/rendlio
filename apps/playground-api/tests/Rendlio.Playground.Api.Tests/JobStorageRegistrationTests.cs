using System.Net;
using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// What the <c>PLAY_STORAGE_*</c> settings actually compose: which adapters the container holds,
/// which account they point at, and what a mistyped value does.
/// </summary>
/// <remarks>
/// <para>Every other test in this suite supplies the two ports through
/// <see cref="PlaygroundApiHost.Build"/>'s service seam, which leaves the deployed path — the one
/// that reads a setting and builds a client — asserted nowhere. This is that path. It boots the
/// host without starting Kestrel and asks the container what it got, so nothing here reaches a
/// network: <c>DefaultAzureCredential</c> probes on its first token request, not on construction,
/// and no request is made.</para>
/// <para>The account name below is a plausible-looking name that is nobody's. Nothing resolves it
/// and nothing tries to.</para>
/// </remarks>
public sealed class JobStorageRegistrationTests
{
    private const string Account = "placeholderstgtest";
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    [Fact]
    public void An_account_name_registers_both_adapters()
    {
        using WebApplication app = Build((PlaygroundSettings.StorageAccountKey, Account));

        app.Services.GetService<IJobStore>().ShouldBeOfType<BlobJobStore>();
        app.Services.GetService<IArtefactSasMinter>().ShouldBeOfType<UserDelegationSasMinter>();
    }

    [Fact]
    public void The_emulator_registers_both_adapters()
    {
        // The developer loop's shape, and the same ONE variable the FS-16 §8.2 counter table reads:
        // BlobServiceClient takes the connection string directly, so there is no second setting and
        // no second endpoint to keep in step. The connection string is Azurite's published
        // development account, which is the only account PlaygroundSettings lets this setting name.
        using WebApplication app = Build(
            (PlaygroundSettings.StorageEmulatorKey, "UseDevelopmentStorage=true"));

        app.Services.GetService<IJobStore>().ShouldBeOfType<BlobJobStore>();
        app.Services.GetService<IArtefactSasMinter>().ShouldBeOfType<UserDelegationSasMinter>();
    }

    [Fact]
    public async Task Neither_setting_leaves_the_route_answering_501()
    {
        // The developer loop's state, and the README's promise that nothing local touches Azure. It
        // is also what B2-09 shipped: 501 for every identifier alike, so nothing about the job-id
        // grammar can be read off the difference — asserted on a MALFORMED id for that reason.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.StorageAccountKey, string.Empty),
            (PlaygroundSettings.StorageEmulatorKey, string.Empty));

        foreach (string jobId in new[] { JobIdentifier, "not-a-job-id" })
        {
            using HttpResponseMessage response = await server.Client.GetAsync(
                new Uri(PlaygroundEndpoints.ConversionsPath + "/" + jobId, UriKind.Relative));

            response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented, jobId);
        }
    }

    [Fact]
    public async Task A_test_that_names_no_storage_gets_none_whatever_the_machine_exports()
    {
        // The shared fixture writes both storage keys whether a test names them or not, and this is
        // that mask asserted where it is observable rather than where it is written. Deterministic
        // on any machine: drop the mask and this reads null on a clean shell and the developer's own
        // value on a dirty one, and neither is the empty string.
        //
        // Why it matters here rather than in PlaygroundServer's own file: before this work item no
        // PLAY_* setting could add a service, so an unnamed key was free. These two compose the
        // FS-16 §3.2 ports, so an unnamed one is the difference between testing the 501 and testing
        // a real adapter against whatever storage the shell happens to point at.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        server.Configuration[PlaygroundSettings.StorageAccountKey].ShouldBe(string.Empty);
        server.Configuration[PlaygroundSettings.StorageEmulatorKey].ShouldBe(string.Empty);

        server.Services.GetService<IJobStore>().ShouldBeNull();
        server.Services.GetService<IArtefactSasMinter>().ShouldBeNull();
    }

    [Fact]
    public void An_ambient_storage_setting_cannot_reach_the_composition()
    {
        // What the mask has to actually beat, and the one claim the two tests either side of this
        // one take on trust: that an empty in-memory entry OUTRANKS a provider underneath it. An
        // AddInMemoryCollection that skipped empty values, or a mask added before the environment
        // rather than after, would leave both of them green and this red.
        //
        // The ambient environment is modelled by a lower-precedence provider rather than set for
        // real: Environment.SetEnvironmentVariable is process-global and xUnit runs these classes in
        // parallel, so touching PLAY_STORAGE_EMULATOR itself would race every other class in the
        // assembly — which is why HostConfigurationTests probes under a name of its own. Precedence
        // is what is under test, and the environment provider WebApplication.CreateBuilder installs
        // is exactly a provider that `configure` is invoked after.
        using WebApplication app = PlaygroundApiHost.Build(
            [],
            builder =>
            {
                builder.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    [PlaygroundSettings.StorageEmulatorKey] = "UseDevelopmentStorage=true",
                });

                builder.AddInMemoryCollection(PlaygroundServer.ConfigurationWithoutAmbientStorage());
            });

        app.Services.GetService<IJobStore>().ShouldBeNull(
            "a developer's own shell must not decide which ports this suite composes");
        app.Services.GetService<IArtefactSasMinter>().ShouldBeNull();
    }

    [Fact]
    public void A_storage_setting_a_test_does_name_still_wins_over_the_mask()
    {
        // The mask is a floor and not a ceiling: it goes into the dictionary BEFORE the entries a
        // test named. Seeded after them instead, this fixture would compose no storage however
        // loudly a test asked for it — and nothing else in the suite would notice, because every
        // other test wants exactly the mask.
        //
        // Asserted on the dictionary and then on the container, and NOT through a started server.
        // The first draft booted one on `UseDevelopmentStorage=true` to watch the adapter arrive,
        // which points a live host — Kestrel, the §8.2 sweep, a real table client — at whatever
        // happens to hold ports 10000-10002 on the machine running the suite. That is the one thing
        // this class's remarks promise it does not do, and it is not worth doing for an assertion
        // the container answers directly. Build without StartAsync is the class's own idiom, for
        // the reason those remarks give: the credential probes on its first token request, and
        // nothing here makes one.
        Dictionary<string, string?> configuration = PlaygroundServer.ConfigurationWithoutAmbientStorage(
            (PlaygroundSettings.StorageAccountKey, Account));

        configuration[PlaygroundSettings.StorageAccountKey].ShouldBe(Account);
        configuration[PlaygroundSettings.StorageEmulatorKey].ShouldBe(string.Empty);

        using WebApplication app = PlaygroundApiHost.Build(
            [],
            builder => builder.AddInMemoryCollection(configuration));

        app.Services.GetService<IJobStore>().ShouldBeOfType<BlobJobStore>();
    }

    [Fact]
    public void A_test_supplied_port_still_displaces_the_real_adapter()
    {
        // The ordering that keeps the composition under test and the deployed composition one piece
        // of code: the Azure adapters register BEFORE the service seam, so a fake registered through
        // it wins. Reverse the two and every fixture in this suite would silently be driving a
        // client pointed at a storage account.
        using WebApplication app = PlaygroundApiHost.Build(
            [],
            builder => builder.AddInMemoryCollection(Settings((PlaygroundSettings.StorageAccountKey, Account))),
            configureRoutes: null,
            services =>
            {
                services.AddSingleton<IJobStore>(new InMemoryJobStore());
                services.AddSingleton<IArtefactSasMinter>(new RecordingSasMinter());
            });

        app.Services.GetService<IJobStore>().ShouldBeOfType<InMemoryJobStore>();
        app.Services.GetService<IArtefactSasMinter>().ShouldBeOfType<RecordingSasMinter>();
    }

    [Fact]
    public void Both_settings_at_once_fail_the_boot_without_echoing_either()
    {
        // Which one won would otherwise be a property of the provider's order rather than of the
        // configuration. The value is NOT echoed: this arm fires before the account name has been
        // validated, so what it holds may be anything an operator pasted — and a boot failure
        // reaches stderr, the revision's log stream and Log Analytics from there.
        InvalidOperationException thrown = Should.Throw<InvalidOperationException>(() => Build(
            (PlaygroundSettings.StorageAccountKey, Account),
            (PlaygroundSettings.StorageEmulatorKey, "UseDevelopmentStorage=true")));

        thrown.Message.ShouldContain(PlaygroundSettings.StorageAccountKey, Case.Sensitive);
        thrown.Message.ShouldContain(PlaygroundSettings.StorageEmulatorKey, Case.Sensitive);
        thrown.Message.ShouldNotContain(Account, Case.Sensitive);
    }

    [Theory]
    [InlineData("ab")]                             // under the 3-character floor
    [InlineData("abcdefghijklmnopqrstuvwxy")]      // over the 24-character ceiling
    [InlineData("Placeholderstg")]                     // upper case: not a storage account name
    [InlineData("rendlio-stg")]                    // hyphens are not either
    [InlineData("placeholderstg.blob.core.windows.net")]
    [InlineData("https://placeholderstg.blob.core.windows.net")]
    [InlineData("placeholderstg/results")]
    [InlineData("placeholderstg:10000")]
    public void A_value_that_is_not_an_account_name_fails_the_boot(string configured)
    {
        // The name is concatenated into a host, so an unchecked one is a DNS failure on the first
        // poll instead of a sentence at boot. The last four rows are the ones that matter most:
        // each would compose a URL that is syntactically fine and points somewhere else.
        InvalidOperationException thrown = Should.Throw<InvalidOperationException>(
            () => Build((PlaygroundSettings.StorageAccountKey, configured)));

        thrown.Message.ShouldContain(PlaygroundSettings.StorageAccountKey, Case.Sensitive);

        // The redaction marker rather than ShouldNotContain(configured): a two-character row such as
        // "ab" is a substring of the sentence itself ("not us-ab-le"), so the absence of the value
        // cannot be asserted that way for every row. What the value-bearing rows would leak is
        // pinned with distinctive content in RateLimitSettingsTests
        // .A_credential_in_the_account_setting_does_not_reach_the_boot_log.
        thrown.Message.ShouldContain(PlaygroundSettings.StorageAccountKey + "=<redacted>", Case.Sensitive,
            "this arm fires before the value has been validated, so whatever was pasted into the"
            + " setting — a connection string, a SAS URL — must not reach the boot log");
    }

    [Theory]
    [InlineData("/mnt/storage")]
    [InlineData(@"\\storage\blobs")]
    [InlineData("C:/storage")]
    public void A_path_like_account_is_refused_with_the_same_reason_on_every_platform(string configured)
    {
        // Each value is an absolute `file:` URI on exactly ONE of the two platforms — a rooted POSIX
        // path on Unix, a UNC or drive-letter path on Windows. The reader must therefore have no arm
        // that parses a URI: one that did would answer down a different branch depending on where
        // the service runs, which is b156759c next door in the sample gallery — two arms, two
        // messages, and only the Linux CI leg ever saw the second one, three pushes after it landed.
        // The whole sentence is asserted, so a split is a red test on exactly one platform.
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(Settings((PlaygroundSettings.StorageAccountKey, configured)))
            .Build();

        Should.Throw<InvalidOperationException>(() => PlaygroundSettings.Read(configuration))
            .Message
            .ShouldBe(
                $"{PlaygroundSettings.StorageAccountKey}=<redacted> is not usable: a storage account"
                + " name is 3-24 lower-case letters and digits — a name, never a connection string"
                + " and never a key.");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(Account, "https://" + Account + ".blob.core.windows.net/")]
    [InlineData("  " + Account + "  ", "https://" + Account + ".blob.core.windows.net/")]
    public void The_account_name_composes_the_endpoint_rather_than_naming_it(string? account, string? expected)
    {
        // There is no endpoint setting: the name is validated once and the public cloud's host is
        // composed from it, so §6's containers and §8.2's table cannot address different accounts.
        // https by construction — there is no value an operator can set that makes it anything else.
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(Settings((PlaygroundSettings.StorageAccountKey, account)))
            .Build();

        PlaygroundSettings.Read(configuration).BlobServiceUri?.AbsoluteUri.ShouldBe(expected);
    }

    [Theory]
    [InlineData("abc")]                          // exactly the 3-character floor
    [InlineData("abcdefghijklmnopqrstuvwx")]     // exactly the 24-character ceiling
    [InlineData("placeholder2stg9")]                 // digits, which the rule admits beside letters
    public void The_settled_account_rule_admits_its_own_edges(string configured)
    {
        // The REFUSING side of "3-24 lower-case letters and digits" is pinned row by row above; the
        // admitting side was pinned nowhere, and every accepted name in this suite is a 14-character
        // all-letter one. So `is < 3 or > 24` could tighten to `< 4 or > 23`, or the alphabet could
        // drop `IsAsciiDigit`, with the whole suite still green — and the sentence the boot throws
        // and the README's settled `[OPEN]` 6 both quietly no longer true. The rows are the
        // boundaries exactly, not near-misses: 25 characters is already covered as a refusal, so 24
        // is the one length that tells the two readings apart.
        //
        // Asserted through the composition rather than by "it did not throw", because a name that
        // passes the validator but composes no endpoint would satisfy the weaker claim: null here
        // is a §6 blob adapter the deployed path never registers.
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(Settings((PlaygroundSettings.StorageAccountKey, configured)))
            .Build();

        PlaygroundSettings.Read(configuration)
            .BlobServiceUri
            .ShouldNotBeNull()
            .AbsoluteUri
            .ShouldBe($"https://{configured}.blob.core.windows.net/");
    }

    [Fact]
    public void The_emulator_yields_no_composed_endpoint()
    {
        // BlobServiceUri is the CLOUD spelling's projection and nothing else. Null here does not
        // mean "no blobs": the emulator's client is built from the connection string instead, which
        // is what The_emulator_registers_both_adapters asserts from the container's side.
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(Settings(
                (PlaygroundSettings.StorageEmulatorKey, "UseDevelopmentStorage=true")))
            .Build();

        var settings = PlaygroundSettings.Read(configuration);

        settings.BlobServiceUri.ShouldBeNull();
        settings.StorageEmulator.ShouldBe("UseDevelopmentStorage=true");
    }

    [Fact]
    public void The_client_both_adapters_share_speaks_the_pinned_wire_version()
    {
        // One client, so one token cache and one connection pool for the account — and the version
        // is the store's, because a client built on the SDK default 400s against every released
        // emulator and would change protocol on the next package bump.
        BlobServiceClient client = JobStorageRegistration.CreateClient(
            new Uri("https://" + Account + ".blob.core.windows.net"));

        client.AccountName.ShouldBe(Account);
        client.Uri.AbsoluteUri.ShouldBe("https://" + Account + ".blob.core.windows.net/");
        client.CanGenerateAccountSasUri.ShouldBeFalse(
            "a client that could sign from an account key would be a client holding one");
    }

    [Fact]
    public void The_emulator_client_speaks_the_same_pinned_wire_version()
    {
        // The local loop and the deployed revision must not differ in protocol version, or a bug
        // reproduced against Azurite says nothing about the account. The emulator's own account
        // name — Azurite's published development one — is what the client reports.
        BlobServiceClient client = JobStorageRegistration.CreateEmulatorClient("UseDevelopmentStorage=true");

        client.AccountName.ShouldBe(PlaygroundSettings.EmulatorAccountName);
        client.CanGenerateAccountSasUri.ShouldBeTrue(
            "the emulator connection string carries Azurite's published key, which is the one"
            + " shared-key shape this service accepts and the reason PlaygroundSettings refuses"
            + " every other account in that setting");
    }

    private static WebApplication Build(params (string Key, string? Value)[] settings) =>
        PlaygroundApiHost.Build([], builder => builder.AddInMemoryCollection(Settings(settings)));

    /// <summary>
    /// The settings as a configuration dictionary, with both storage keys always present.
    /// </summary>
    /// <remarks>
    /// The mask is <see cref="PlaygroundServer.ConfigurationWithoutAmbientStorage"/>'s, so ONE
    /// place decides what an unnamed <c>PLAY_STORAGE_*</c> is worth and both fixtures compose the
    /// same way. The null rule below is this class's own and differs on purpose:
    /// <see cref="The_account_name_composes_the_endpoint_rather_than_naming_it"/> has null as a
    /// VALUE under test, so a null named here has to reach the reader as an empty entry rather than
    /// leave the key absent for the environment provider to answer.
    /// </remarks>
    private static Dictionary<string, string?> Settings(params (string Key, string? Value)[] settings)
    {
        Dictionary<string, string?> configuration = PlaygroundServer.ConfigurationWithoutAmbientStorage();

        foreach ((string key, string? value) in settings)
        {
            configuration[key] = value ?? string.Empty;
        }

        return configuration;
    }
}
