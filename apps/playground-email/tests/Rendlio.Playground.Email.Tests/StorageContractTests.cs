using Azure.Core;
using Azure.Storage.Queues;
using Microsoft.Extensions.Configuration;
using Rendlio.Playground.Email.Storage;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// The two types RE-442 added, held to the contracts their own doc-comments state — and to the one
/// value the storage-backed rows cannot reach.
/// </summary>
/// <remarks>
/// <para><b>Why this file exists beside <see cref="AzureEmailQueueRoundTripTests"/>.</b> Those rows
/// drive the real thing through a real emulator, which is what makes the base64 agreement, the pop
/// receipt and the service's own <c>dequeueCount</c> facts rather than claims. But every one of them
/// arrives through the EMULATOR branch of <see cref="EmailStorageClients.Queues"/> — that is the only
/// branch a hermetic suite can point somewhere — so the branch the deployed job actually takes computes
/// a value nothing reads back. These rows are hermetic on purpose: they need no daemon, so they run in
/// <c>tools/linux-gate</c> and on a developer box whose Azurite ports are held, which is exactly where
/// the Azurite rows do not.</para>
/// <para><b>And the argument guards are a contract, not decoration.</b> Each of the four is stated as
/// an <c>&lt;exception&gt;</c> on the member that throws it, and until this file none was pinned — so a
/// guard could have been dropped, or its <c>paramName</c> silently changed, without a row noticing. The
/// visibility-timeout guard is the load-bearing one: a lease of zero would make a received message
/// visible again at once, which is the duplicate notification FS-16 §7 rules out and the reason
/// <see cref="EmailJobSettings.VisibilityTimeout"/> is derived rather than picked.</para>
/// </remarks>
public sealed class StorageContractTests
{
    /// <summary>The account name the deployed shape is asserted against; no such account exists.</summary>
    /// <remarks>
    /// Nothing here sends a request — <c>QueueServiceClient</c> resolves an endpoint at construction and
    /// contacts it on first use — so the name only has to satisfy the 3-24 lower-case grammar
    /// <c>EmailJobSettings.ReadStorage</c> enforces. It is the spelling the sibling rows use, so a reader
    /// meeting it in two files does not have to wonder whether they differ.
    /// </remarks>
    private const string AccountName = "placeholderstorage";

    [Fact]
    public void Given_no_service_client_When_the_adapter_is_constructed_Then_it_is_refused()
    {
        Should.Throw<ArgumentNullException>(
                () => new AzureEmailQueue(null!, EmailJobSettings.DefaultEmailsQueue, TimeSpan.FromSeconds(90)))
            .ParamName.ShouldBe("service");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Given_no_queue_name_When_the_adapter_is_constructed_Then_it_is_refused(string? queue)
    {
        // A blank queue name is not a queue this job could drain, and the failure has to happen here
        // rather than at the first receive: the SDK builds a client for it and the refusal would
        // otherwise arrive as a 400 from the service, on an execution that had already started.
        Should.Throw<ArgumentException>(
            () => new AzureEmailQueue(EmulatorQueues(), queue!, TimeSpan.FromSeconds(90)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Given_a_lease_that_cannot_hold_a_message_When_the_adapter_is_constructed_Then_it_is_refused(
        int seconds)
    {
        // The guard with real consequences. A visibility timeout of zero makes a received message visible
        // again immediately, so a second execution takes it while the first is still at the provider —
        // the duplicate FS-16 §7's "ONE transactional email" rules out, and the exact failure the 90 s
        // derivation on EmailJobSettings.VisibilityTimeout exists to prevent. It must not be reachable by
        // handing the adapter a number.
        Should.Throw<ArgumentOutOfRangeException>(
                () => new AzureEmailQueue(
                    EmulatorQueues(),
                    EmailJobSettings.DefaultEmailsQueue,
                    TimeSpan.FromSeconds(seconds)))
            .ParamName.ShouldBe("visibilityTimeout");
    }

    [Fact]
    public async Task Given_no_lease_When_a_delete_is_asked_for_Then_it_is_refused_before_the_service_is_asked()
    {
        // Guarded rather than dereferenced, because the alternative is a NullReferenceException out of a
        // drain that has already sent the e-mail: the delete is the step AFTER the provider accepted, so
        // whatever it throws is logged as a message that was notified and not retired.
        var queue = new AzureEmailQueue(
            EmulatorQueues(),
            EmailJobSettings.DefaultEmailsQueue,
            TimeSpan.FromSeconds(90));

        // The emulator this client addresses need not be running: the guard is reached before any
        // request, which is the property being asserted. A guard that ran after the call would fail this
        // row with a connection error instead.
        (await Should.ThrowAsync<ArgumentNullException>(
                async () => await queue.DeleteAsync(null!, CancellationToken.None)))
            .ParamName.ShouldBe("lease");
    }

    [Fact]
    public void Given_a_missing_argument_When_the_client_factory_is_called_Then_it_is_refused()
    {
        var settings = EmailJobSettings.ForTests("token", storageEmulator: "UseDevelopmentStorage=true");

        Should.Throw<ArgumentNullException>(() => EmailStorageClients.Queues(null!, Unusable))
            .ParamName.ShouldBe("settings");
        Should.Throw<ArgumentNullException>(() => EmailStorageClients.Queues(settings, null!))
            .ParamName.ShouldBe("credential");
    }

    [Fact]
    public void Given_no_storage_connection_When_the_client_factory_is_called_Then_it_says_which_invariant_broke()
    {
        // The branch EmailStorageClients calls unreachable and states anyway rather than suppressing with
        // `!`. It is worth a row precisely BECAUSE it is unreachable today: the composition only asks for
        // a client when HasStorage, so what this pins is that a future third connection shape arrives as
        // a sentence naming the invariant instead of as a NullReferenceException from inside the SDK.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => EmailStorageClients.Queues(EmailJobSettings.ForTests("token"), Unusable));

        failure.ShouldNotBeOfType<NullReferenceException>();
        failure.Message.ShouldContain("no storage connection is configured");
        failure.Message.ShouldContain("EmailJobSettings.Read");
    }

    [Fact]
    public void Given_an_account_name_When_the_client_is_built_Then_it_addresses_the_public_cloud_queue_endpoint()
    {
        // The deployed branch, and the ONLY row that reads back the value it computes. Every
        // storage-backed row goes through the emulator branch, so the string concatenation that turns an
        // account NAME into an endpoint is otherwise executed by a row that asserts nothing about it —
        // a lost dot or a mistyped suffix would ship, and the failure would be a job that cannot resolve
        // its own queue in Azure while every test on the branch stayed green.
        int resolved = 0;
        QueueServiceClient client = EmailStorageClients.Queues(
            ReadWithAccount(AccountName),
            () =>
            {
                resolved++;
                return Unusable();
            });

        client.Uri.Scheme.ShouldBe(Uri.UriSchemeHttps);
        client.Uri.Host.ShouldBe(AccountName + ".queue.core.windows.net");
        client.AccountName.ShouldBe(AccountName);

        // Once, not twice: the factory is there so the emulator branch constructs none, not so the
        // deployed branch constructs one per call.
        resolved.ShouldBe(1);
    }

    [Fact]
    public void Given_the_emulator_When_the_client_is_built_Then_it_addresses_the_emulator_and_no_credential_is_made()
    {
        // The developer-loop branch. The credential factory is the shape RE-442's review round 1 asked
        // for, and this is that claim at the boundary where it would be changed —
        // HostCompositionTests asserts the same thing one level up, through the container.
        QueueServiceClient client = EmailStorageClients.Queues(
            EmailJobSettings.ForTests("token", storageEmulator: "UseDevelopmentStorage=true"),
            static () => throw new InvalidOperationException("the emulator branch constructed a credential"));

        client.AccountName.ShouldBe(EmailJobSettings.EmulatorAccountName);

        // Loopback, asserted as a property rather than as the SDK's exact expansion of the shorthand:
        // what matters is that the developer loop cannot leave the machine.
        client.Uri.IsLoopback.ShouldBeTrue();
    }

    /// <summary>
    /// Why exactly one round-trip row asks for a transport that may not repeat itself.
    /// </summary>
    /// <remarks>
    /// <para>The reasoning behind <see cref="AzuriteFixture.QueuesWithoutRetries"/> is entirely about
    /// the SDK's DEFAULTS, and nothing else in this suite reads them: a repeated receive that lands
    /// after a short lease has expired is a real second hand-out, which the service counts, so a row
    /// holding a lease shorter than the retry window can read a dequeue count it never asked for.
    /// Change the defaults — an SDK bump to <c>MaxRetries = 0</c>, or a much shorter first delay — and
    /// that reasoning stops being true while the comment stating it stays where it is. This row is
    /// what says so.</para>
    /// <para>Hermetic, like everything else in this file: <c>QueueClientOptions</c> is a plain options
    /// object and reading its defaults contacts nothing. Deliberately NOT a re-statement of the SDK's
    /// backoff arithmetic — see the floor below.</para>
    /// </remarks>
    [Fact]
    public void The_transports_default_retry_window_reaches_past_the_one_shortened_lease()
    {
        RetryOptions defaults = new QueueClientOptions().Retry;

        defaults.MaxRetries.ShouldBeGreaterThan(
            0,
            "a transport that never repeats a request cannot hand a message out a second time, and"
            + " QueuesWithoutRetries would have nothing to turn off");

        // Delay x MaxRetries is a FLOOR on the window, not the window: the mode is exponential, so
        // each successive wait is at least the one before it. Comparing the floor keeps this row off
        // the SDK's exact arithmetic — which is an implementation detail and would make it brittle —
        // while still failing if the window ever shrank inside the lease.
        defaults.Mode.ShouldBe(RetryMode.Exponential, "otherwise the product below is not a floor");

        (defaults.Delay * defaults.MaxRetries).ShouldBeGreaterThan(
            AzureEmailQueueRoundTripTests.ShortenedLease,
            "a retry window that fitted inside the lease could never land after it expired, and the"
            + " row that shortens the lease would not need a transport forbidden from repeating");

        // And the other rows' lease is the reason only one of them needs it: 90 s is more than an
        // order of magnitude past the window, so a repeat there arrives while the message is still
        // invisible and changes no count. Asserted as the relationship, because that is the claim.
        EmailJobSettings.VisibilityTimeout.ShouldBeGreaterThan(
            AzureEmailQueueRoundTripTests.ShortenedLease,
            "the shortened lease has to be the short one, or 'only here' names the wrong row");
    }

    /// <summary>A queue service client on the emulator, for the rows whose subject is a guard.</summary>
    /// <remarks>
    /// Built rather than mocked because <c>QueueServiceClient</c> is not an interface, and it costs
    /// nothing: the SDK resolves an endpoint at construction and contacts it on first use, so no row here
    /// needs an emulator to be running.
    /// </remarks>
    private static QueueServiceClient EmulatorQueues() => EmailStorageClients.Queues(
        EmailJobSettings.ForTests("token", storageEmulator: "UseDevelopmentStorage=true"),
        Unusable);

    /// <summary>
    /// Settings holding an account name, which <see cref="EmailJobSettings.ForTests"/> deliberately
    /// cannot express.
    /// </summary>
    /// <remarks>
    /// <c>ForTests</c> has no account-name parameter on purpose ("nothing in a test may reach a real
    /// account"), so the deployed shape is composed the way the job composes it — through
    /// <see cref="EmailJobSettings.Read"/> over an explicit map. The map is the whole configuration: a
    /// bare <c>ConfigurationBuilder</c> adds no environment provider, so unlike the rows that go through
    /// <c>EmailJobHost.Build</c> this needs no ambient-settings floor.
    /// </remarks>
    /// <param name="account">The account name.</param>
    /// <returns>The settings.</returns>
    private static EmailJobSettings ReadWithAccount(string account) => EmailJobSettings.Read(
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "not-a-real-token",
                [EmailJobSettings.StorageAccountKey] = account,
            })
            .Build());

    /// <summary>A credential that cannot hand out a token, so no row here could authenticate anywhere.</summary>
    /// <remarks>
    /// The deployed branch needs a credential object to build a client with and never asks it for a
    /// token, which is what makes this safe to pass: if that ever changed, the row fails here rather than
    /// signing in with whatever identity the machine running the suite happens to carry — a developer's
    /// own login, or a CI runner's. The sibling lane reached the same conclusion and its fake carries the
    /// same name (<c>Rendlio.Commerce.Tests.Fakes.UnusableCredential</c>).
    /// </remarks>
    /// <returns>The credential.</returns>
    private static TokenCredential Unusable() => new UnusableCredential();

    private sealed class UnusableCredential : TokenCredential
    {
        private const string Refusal =
            "no row in this suite may authenticate to a cloud endpoint; the deployed branch builds a"
            + " client with a credential and never asks it for a token";

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Refusal);

        public override ValueTask<AccessToken> GetTokenAsync(
            TokenRequestContext requestContext,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Refusal);
    }
}
