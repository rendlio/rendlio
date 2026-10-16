using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The two storage connection shapes: what boots, what refuses, and what the host then registers.
/// </summary>
/// <remarks>
/// <para>These rows are the reason "managed identity for storage, no secrets in config" is a property
/// of the code rather than a promise about it. The only shape that reaches a real account is
/// <c>PLAY_STORAGE_ACCOUNT</c>, which is a NAME and carries no credential; the only shape that carries
/// a key at all is <c>PLAY_STORAGE_EMULATOR</c>, and it may name nothing but the emulator.</para>
/// <para>Every key here is checked through <see cref="WorkerHost.Build"/> or
/// <see cref="WorkerSettings.Read"/> rather than through a constructor, because what matters is that a
/// malformed revision fails at BOOT — before the first message — which is the whole reason
/// <c>WorkerSettings.Read</c> runs ahead of <c>builder.Build()</c>.</para>
/// </remarks>
public sealed class StorageSettingsTests
{
    /// <summary>Azurite's published development key. Not a secret, and it lives only in test code.</summary>
    private const string EmulatorKey = "Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==";

    [Fact]
    public void Given_no_storage_setting_When_the_host_is_built_Then_it_boots_and_the_ports_explain_themselves()
    {
        // Neither set is NOT a boot failure, and the direction is deliberate: refusing to boot in Azure
        // Container Apps produces a crash-looping revision whose reason is buried in the platform's own
        // diagnostics, while this starts and says what is missing at the first call.
        using IHost host = WorkerHost.Build([]);

        host.Services.GetRequiredService<WorkerSettings>().HasStorage.ShouldBeFalse();

        IJobQueue queue = host.Services.GetRequiredService<IJobQueue>();
        IJobBlobStore blobs = host.Services.GetRequiredService<IJobBlobStore>();

        queue.ShouldBeOfType<UnconfiguredStorage>();
        blobs.ShouldBeSameAs(queue);

        NotSupportedException failure = Should.Throw<NotSupportedException>(
            () => queue.ReceiveAsync(CancellationToken.None));

        // The two settings that fix it, named in the message. An "unable to resolve service" would not
        // have said which.
        failure.Message.ShouldContain(WorkerSettings.StorageAccountKey);
        failure.Message.ShouldContain(WorkerSettings.StorageEmulatorKey);
    }

    [Fact]
    public void Given_an_account_name_When_the_host_is_built_Then_the_Azure_adapters_are_what_resolve()
    {
        // The deployed shape. No credential is exercised — DefaultAzureCredential is registered lazily
        // and neither adapter authenticates until it is called — so this row asserts the wiring, which
        // is the half that a rename or a swapped registration would break silently.
        using IHost host = BuildWith((WorkerSettings.StorageAccountKey, "placeholderstorage"));

        WorkerSettings settings = host.Services.GetRequiredService<WorkerSettings>();
        settings.StorageAccount.ShouldBe("placeholderstorage");
        settings.StorageEmulator.ShouldBeNull();
        settings.HasStorage.ShouldBeTrue();

        host.Services.GetRequiredService<IJobQueue>().ShouldBeOfType<AzureJobQueue>();
        host.Services.GetRequiredService<IJobBlobStore>().ShouldBeOfType<AzureJobBlobStore>();
    }

    [Fact]
    public void Given_an_emulator_connection_When_the_host_is_built_Then_the_Azure_adapters_are_what_resolve()
    {
        using IHost host = BuildWith((WorkerSettings.StorageEmulatorKey, "UseDevelopmentStorage=true"));

        host.Services.GetRequiredService<WorkerSettings>().StorageAccount.ShouldBeNull();
        host.Services.GetRequiredService<IJobQueue>().ShouldBeOfType<AzureJobQueue>();
        host.Services.GetRequiredService<IJobBlobStore>().ShouldBeOfType<AzureJobBlobStore>();
    }

    [Fact]
    public void Given_both_shapes_When_the_host_is_built_Then_the_boot_fails()
    {
        // Which one wins would be an accident of provider order rather than a decision, and the two
        // point at different accounts by construction.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(() => BuildWith(
            (WorkerSettings.StorageAccountKey, "placeholderstorage"),
            (WorkerSettings.StorageEmulatorKey, "UseDevelopmentStorage=true")));

        failure.Message.ShouldContain(WorkerSettings.StorageEmulatorKey);
    }

    [Theory]
    [InlineData("UseDevelopmentStorage=true")]
    [InlineData("UseDevelopmentStorage=true;")]
    [InlineData("AccountName=devstoreaccount1;AccountKey=" + EmulatorKey)]
    [InlineData("DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=" + EmulatorKey
        + ";BlobEndpoint=http://127.0.0.1:20000/devstoreaccount1;QueueEndpoint=http://127.0.0.1:20001/devstoreaccount1")]
    public void Given_an_emulator_connection_string_When_it_is_read_Then_it_is_accepted(string connection)
    {
        // The last row is the shape Testcontainers hands out and the shape a developer whose default
        // ports are taken has to use — which is why the endpoint HOST is deliberately unchecked. It is
        // not a way for a key to travel: the only credential such a string may carry is the emulator's
        // own, and shared-key authentication signs the account name it was given, so a real service
        // rejects it.
        WorkerSettings settings = Read((WorkerSettings.StorageEmulatorKey, connection));

        settings.StorageEmulator.ShouldBe(connection);
        settings.HasStorage.ShouldBeTrue();
    }

    [Theory]
    [InlineData("AccountName=placeholderstorage;AccountKey=" + EmulatorKey)]  // a real account, with a key
    [InlineData("AccountName=devstoreaccount1prod")]                      // a legal, registrable name
    [InlineData("AccountName=devstoreaccount123")]                        // ditto
    [InlineData("XUseDevelopmentStorage=true")]                           // contains the shorthand
    [InlineData("UseDevelopmentStorage=true1")]                           // and so does this
    [InlineData("UseDevelopmentStorage=false;AccountName=devstoreaccount1")]
    [InlineData("UseDevelopmentStorage=true;AccountKey=" + EmulatorKey)]  // a key with nothing to sign
    [InlineData("SharedAccessSignature=sv=2025-05-05&sig=x")]
    [InlineData("not-a-connection-string")]
    public void Given_a_connection_string_that_is_not_the_emulators_When_it_is_read_Then_the_boot_fails(string connection)
    {
        // Parsed, never searched — every row above passes a substring test and must still be refused.
        // This is the guard that keeps a storage key out of configuration.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read((WorkerSettings.StorageEmulatorKey, connection)));

        // And the refusal does not echo the value, because the value is the thing that might be a key.
        failure.Message.ShouldNotContain(EmulatorKey);
        failure.Message.ShouldContain("<redacted>");
    }

    [Theory]
    [InlineData("ab")]                          // shorter than 3
    [InlineData("abcdefghijklmnopqrstuvwxy")]   // longer than 24
    [InlineData("Placeholderstorage")]              // upper case
    [InlineData("rendlio-storage")]             // a dash
    [InlineData("DefaultEndpointsProtocol=https;AccountName=x;AccountKey=" + EmulatorKey)]
    public void Given_something_that_is_not_an_account_name_When_it_is_read_Then_the_boot_fails(string account)
    {
        // The last row is the one that matters: a connection string pasted into the account-name
        // setting is how a production key would arrive if this were unchecked.
        Should.Throw<InvalidOperationException>(() => Read((WorkerSettings.StorageAccountKey, account)));
    }

    [Fact]
    public void Given_an_account_name_with_surrounding_space_When_it_is_read_Then_it_is_trimmed()
    {
        // A revision value copied out of a portal field. Trimmed rather than refused, because the same
        // ReadNonEmpty discipline already applies to every other PLAY_* string here.
        Read((WorkerSettings.StorageAccountKey, "  placeholderstorage  ")).StorageAccount.ShouldBe("placeholderstorage");
    }

    private static WorkerSettings Read(params (string Key, string? Value)[] settings) =>
        WorkerSettings.Read(new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build());

    private static IHost BuildWith(params (string Key, string? Value)[] settings) =>
        WorkerHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(
                settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value))));
}
