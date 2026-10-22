using Azure;
using Azure.Storage.Queues;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// <see cref="AzuriteFixture.DisposeAsync"/> against a real emulator: what a run registered is what a
/// run removes.
/// </summary>
/// <remarks>
/// <para><b>The one path in this fixture a container hides.</b> When the fixture started its own
/// Azurite, disposing the container takes the queues and the blobs with it and the per-object cleanup
/// above it is redundant — so a defect in that cleanup is invisible on the default path and shows up
/// only on the other one, where <see cref="AzuriteFixture.ConnectionVariable"/> names an emulator this
/// process did not start and must not remove. That is the path these rows drive: a second fixture
/// pointed at the collection's own connection, which therefore starts nothing and disposes nothing but
/// what it made.</para>
/// <para><b>What went wrong, and why a row for it.</b> The queue half of that teardown built its
/// client as <c>new QueueServiceClient(ConnectionString)</c> — unpinned, so it sent the SDK's newest
/// API version, which no released Azurite answers. The service replied 400 <c>InvalidHeaderValue</c>,
/// the <see cref="RequestFailedException"/> catch beside it swallowed that as best-effort, and nothing
/// was ever deleted: every run against an ambient emulator left its <c>conv-…</c> queue behind. Both
/// halves were silent and the blob half worked, which is what made the asymmetry survive. Neither half
/// had a row, so the fix would not have been noticed if it were reverted either.</para>
/// <para><b>Setting the process-wide variable is safe here</b> for the reason
/// <see cref="AzuriteFixtureReportTests"/> gives for the same move: this assembly is serial by
/// <c>AssemblyInfo</c>, and two rows in it already do this to prove the worker's child environment is
/// built rather than inherited. It is restored in a <c>finally</c> either way, because the collection
/// fixture reads that same variable.</para>
/// <para><b>These rows need the emulator</b>, so unlike the fixture's other guards they carry the
/// trait and join the collection — <c>tools/linux-gate</c> excludes them with everything else that
/// asks the service.</para>
/// </remarks>
[Collection(AzuriteSuite.Name)]
[Trait(AzuriteRows.Name, AzuriteRows.Trait)]
public sealed class AzuriteFixtureTeardownTests
{
    private readonly AzuriteFixture _azurite;

    /// <summary>Creates the fixture-bound rows.</summary>
    /// <param name="azurite">The collection's emulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="azurite"/> is null.</exception>
    public AzuriteFixtureTeardownTests(AzuriteFixture azurite)
    {
        ArgumentNullException.ThrowIfNull(azurite);
        _azurite = azurite;
    }

    [Fact]
    public async Task Given_a_run_on_an_ambient_emulator_When_it_disposes_Then_the_queue_and_the_blob_it_made_are_gone()
    {
        // The regression row for the teardown, driven end to end: a second fixture takes the ambient
        // path, makes one queue and one blob through its own API, and disposes. Asserted through the
        // COLLECTION's clients, not the disposed fixture's, so the check cannot be answered by the same
        // object that was supposed to do the deleting.
        string? original = Environment.GetEnvironmentVariable(AzuriteFixture.ConnectionVariable);

        try
        {
            Environment.SetEnvironmentVariable(
                AzuriteFixture.ConnectionVariable, _azurite.ConnectionString);

            AzuriteFixture run = new();

            // The ambient arm: the variable is set, so this probes and starts no container. That is
            // also what makes DisposeAsync below reach the per-object cleanup at all.
            await run.InitializeAsync();
            run.ConnectionString.ShouldBe(_azurite.ConnectionString);

            string queue = run.QueueName(
                nameof(Given_a_run_on_an_ambient_emulator_When_it_disposes_Then_the_queue_and_the_blob_it_made_are_gone));
            await run.Queues().GetQueueClient(queue).CreateAsync();

            string blob = await run.PutInputAsync(AzuriteFixture.JobId(), [0x50, 0x4B, 0x03, 0x04]);

            // The fixture bites: both really are there before the teardown, so a green below cannot be
            // a queue that was never created and a blob that was never uploaded.
            QueueClient observer = _azurite.Queues().GetQueueClient(queue);
            (await observer.ExistsAsync()).Value.ShouldBeTrue(queue);
            (await _azurite.ReadAsync(blob)).HasValue.ShouldBeTrue(blob);

            await run.DisposeAsync();

            (await observer.ExistsAsync()).Value.ShouldBeFalse(
                $"AzuriteFixture.DisposeAsync left '{queue}' behind on the ambient-emulator path. That "
                + "is the shape of the defect the pinned Queues() client fixed: an unpinned "
                + "QueueServiceClient is answered 400 by every released Azurite and the "
                + "RequestFailedException catch swallows it, so the delete never happens and the "
                + "teardown reports nothing.");
            (await _azurite.ReadAsync(blob)).HasValue.ShouldBeFalse(blob);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AzuriteFixture.ConnectionVariable, original);
        }
    }

    [Fact]
    public async Task Given_an_unpinned_queue_client_When_it_asks_this_emulator_Then_it_is_refused_as_the_fixture_records()
    {
        // Why the row above is a real guard and not a tautology: the client the teardown used to build
        // is refused by the emulator the suite actually runs against. Both AzuriteFixture and
        // StorageClients record that as a measured fact and neither had anything holding it, so an
        // Azurite that started accepting the SDK default would leave two files arguing for a pin
        // nothing needed any more — and this row is where that would be found.
        string queue = _azurite.QueueName(
            nameof(Given_an_unpinned_queue_client_When_it_asks_this_emulator_Then_it_is_refused_as_the_fixture_records));

        RequestFailedException refused = await Should.ThrowAsync<RequestFailedException>(
            async () => await new QueueServiceClient(_azurite.ConnectionString)
                .GetQueueClient(queue)
                .CreateAsync());

        refused.Status.ShouldBe(400);

        // And the pinned one, on the same emulator and the same name, is not.
        await _azurite.Queues().GetQueueClient(queue).CreateAsync();
        await _azurite.Queues().GetQueueClient(queue).DeleteAsync();
    }
}
