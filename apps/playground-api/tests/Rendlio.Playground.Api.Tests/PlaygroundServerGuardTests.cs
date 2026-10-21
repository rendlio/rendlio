namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The guard around this suite's own fixture: the deadline its client drives the server with is a
/// chosen number, and stays one.
/// </summary>
/// <remarks>
/// <para>Nothing here asserts anything about the service. It exists because the defect it pins was
/// invisible in exactly the way a missing assertion is: with the framework's 100-second default in
/// place the suite was green whenever the box was quiet and red — in a different set of tests each
/// time, never on an assertion — whenever it was not, so every run reported the machine's load as
/// this lane's correctness. <see cref="PlaygroundServer.RequestTimeout"/> has the measurement
/// (RE-483).</para>
/// <para>The regression this forbids is a one-token one. Delete the initializer and every other
/// test in this assembly still passes on a quiet box, which is where the value was found missing in
/// the first place — so the pin has to be the fixture's own, not a side effect of somebody else's
/// assertion.</para>
/// </remarks>
public sealed class PlaygroundServerGuardTests
{
    [Fact]
    public async Task A_booted_server_hands_back_a_client_carrying_the_chosen_deadline()
    {
        // Read off the client the fixture actually built, not off the constant: what regresses is
        // the initializer, and a test that only compared the constant to itself would survive its
        // removal. The default this replaces is the one HttpClient assigns when nobody says.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        server.Client.Timeout.ShouldBe(
            PlaygroundServer.RequestTimeout,
            "the fixture's client must carry the deadline this suite chose, not the one it inherits");
    }

    [Fact]
    public void The_deadline_is_headroom_over_the_default_it_replaces_and_still_a_deadline()
    {
        // Both bounds are expressed against the framework's own default rather than against 100
        // seconds spelled out, so this keeps saying what it means if a later runtime moves it.
        using var untouched = new HttpClient();

        PlaygroundServer.RequestTimeout.ShouldBeGreaterThanOrEqualTo(
            untouched.Timeout * 3,
            "the default was breached under load, so replacing it with a nudge above it is no fix");

        PlaygroundServer.RequestTimeout.ShouldNotBe(
            Timeout.InfiniteTimeSpan,
            "nothing else in this assembly bounds a test, so an infinite deadline trades a flaky "
            + "red for a run that never ends");

        PlaygroundServer.RequestTimeout.ShouldBeLessThanOrEqualTo(
            untouched.Timeout * 10,
            "an order of magnitude past the default is where a finite deadline stops being one");
    }
}
