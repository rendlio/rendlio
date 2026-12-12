using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The guard around this suite's own fixture: every number that decides whether a loaded box gets
/// reported as this lane's correctness is a chosen one, and stays one.
/// </summary>
/// <remarks>
/// <para>Nothing here asserts anything about the service. It exists because the defect it pins was
/// invisible in exactly the way a missing assertion is: with the framework's 100-second default in
/// place the suite was green whenever the box was quiet and red — in a different set of tests each
/// time, never on an assertion — whenever it was not, so every run reported the machine's load as
/// this lane's correctness. <see cref="PlaygroundServer.RequestTimeout"/> has the measurement
/// (RE-483).</para>
/// <para>The regression this forbids is a one-token one. Delete an initializer and every other test
/// in this assembly still passes on a quiet box, which is where each of these values was found
/// missing in the first place — so the pin has to be the fixture's own, not a side effect of
/// somebody else's assertion.</para>
/// <para>Both ends, because fixing one end is what this suite did first and it moved the failure
/// rather than removing it: the client stopped giving up at 100 seconds and the SERVER started
/// closing the connection at 130 instead, for the same queued request, with the same
/// one-per-class shape and the same absence of an assertion.
/// <see cref="PlaygroundServer.ServerIdleTimeout"/> has that measurement.</para>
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

    [Fact]
    public async Task A_booted_server_polices_its_client_on_no_clock_of_its_own()
    {
        // Read off the options the running host resolved, not off a KestrelServerOptions this test
        // configured itself: what regresses is the wiring in StartAsync, and a test that built its
        // own options would survive its removal.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        KestrelServerLimits limits = RunningLimits(server);

        limits.KeepAliveTimeout.ShouldBe(
            PlaygroundServer.ServerIdleTimeout,
            "the server's wait for a request is a decision of this fixture's, not Kestrel's default");
        limits.RequestHeadersTimeout.ShouldBe(
            PlaygroundServer.ServerIdleTimeout,
            "the server's wait for the rest of a request is the same decision");
        limits.MinRequestBodyDataRate.ShouldBeNull(
            "a starved test thread uploading its own body is not a slow client to be dropped");
        limits.MinResponseDataRate.ShouldBeNull(
            "a starved test thread reading its own response is not a slow client to be dropped");
    }

    [Fact]
    public async Task The_only_clock_that_may_end_a_request_in_this_fixture_is_the_clients()
    {
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        KestrelServerLimits limits = RunningLimits(server);
        KestrelServerLimits inherited = new KestrelServerOptions().Limits;

        // The invariant. Read off the running server and the client it was handed with, so this
        // says what it means however the two constants are later spelled.
        limits.KeepAliveTimeout.ShouldBeGreaterThan(
            server.Client.Timeout,
            "a server clock inside the client's deadline reports a queued request as a dead socket");
        limits.RequestHeadersTimeout.ShouldBeGreaterThan(
            server.Client.Timeout,
            "a server clock inside the client's deadline reports a queued request as a dead socket");

        // And that the four above are a departure rather than a coincidence — expressed against the
        // framework's own defaults rather than against 130 seconds spelled out, so this keeps
        // saying what it means if a later runtime moves them.
        inherited.KeepAliveTimeout.ShouldBeLessThan(
            server.Client.Timeout,
            "the default this replaces sat inside the client's deadline, which was the whole defect");
        inherited.RequestHeadersTimeout.ShouldBeLessThan(
            server.Client.Timeout,
            "the default this replaces sat inside the client's deadline, which was the whole defect");
        inherited.MinRequestBodyDataRate.ShouldNotBeNull(
            "if the framework stopped shipping this rate there would be nothing here to turn off");
        inherited.MinResponseDataRate.ShouldNotBeNull(
            "if the framework stopped shipping this rate there would be nothing here to turn off");
    }

    [Fact]
    public void The_clients_connection_pool_lets_go_of_a_socket_before_the_server_does()
    {
        // The third clock, and the only one neither constant names. HttpClient POOLS connections,
        // so between two requests a socket sits idle with a timer at each end — and if the server's
        // fires first the next request is written into a connection that is already gone, which
        // arrives as a transport error on a test that never reached the service. That is not a
        // hypothetical: with only the client's deadline moved and the server still on Kestrel's
        // 130-second default, this suite's reds turned into exactly that, 45 of them
        // (the project's unpublished test-results notes, RE-483). ServerIdleTimeout is what closed the window, and
        // this is the statement that it stays closed.
        //
        // Read off the framework's own default rather than a literal, the way the tests above read
        // HttpClient.Timeout: the fixture builds its client without a handler, so this default IS
        // the fixture's pool policy, and this keeps saying what it means if a later runtime moves
        // it.
        using var inherited = new SocketsHttpHandler();

        inherited.PooledConnectionIdleTimeout.ShouldBeLessThan(
            PlaygroundServer.ServerIdleTimeout,
            "the client has to drop an idle socket before the server closes it, or the fixture "
            + "presents a connection the server has already forgotten");
    }

    [Fact]
    public void The_wall_clock_limits_this_fixture_decides_are_every_one_kestrel_has()
    {
        // A census rather than a list. Four is the whole of KestrelServerLimits' wall-clock surface
        // today and the fixture sets all four; if a later runtime adds a fifth, this fails with its
        // name in the message and somebody decides what it should be here. Without this, the way
        // that arrives is a red in an unrelated class on a loaded box, which is what RE-483 cost
        // twice — once per end of the socket.
        string[] clocks =
        [
            .. typeof(KestrelServerLimits)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(static property =>
                    property.PropertyType == typeof(TimeSpan)
                    || property.PropertyType == typeof(MinDataRate))
                .Select(static property => property.Name)
                .Order(StringComparer.Ordinal),
        ];

        clocks.ShouldBe(
            [
                "KeepAliveTimeout",
                "MinRequestBodyDataRate",
                "MinResponseDataRate",
                "RequestHeadersTimeout",
            ],
            "every wall-clock limit Kestrel exposes has to be a decision in PlaygroundServer, "
            + "because on a contended box the scheduler alone can reach any of them");
    }

    [Fact]
    public void The_runner_config_beside_the_assembly_caps_how_much_of_the_box_this_suite_takes()
    {
        // xUnit reads this file from beside the ASSEMBLY, so that is where this test reads it: a
        // copy that exists only in the project directory is a cap that is not in force, and no
        // other test in a green run would notice. To see the number xUnit resolves it to on the box
        // in front of you, run this project with --logger "console;verbosity=detailed" and read
        // "parallel test collections = on [N threads]" — 24 cores gives 6, 8 gives 2, 4 gives 1.
        string path = Path.Combine(AppContext.BaseDirectory, "xunit.runner.json");

        File.Exists(path).ShouldBeTrue(
            $"xUnit takes its configuration from beside the assembly and there is none at {path}");

        using var config = JsonDocument.Parse(File.ReadAllText(path));

        config.RootElement.TryGetProperty("maxParallelThreads", out JsonElement cap).ShouldBeTrue(
            "without this key the suite runs one collection per core, which is how it came to boot "
            + "24 Kestrels at once on a box already running four other test hosts");
        cap.GetString().ShouldBe(
            "0.25x",
            "a quarter of the box, so four runs of this suite still fit on one — measured: five at "
            + "once took 4 minutes to answer a class's first request at one collection per core, "
            + "and 21 seconds at a quarter of them");
    }

    private static KestrelServerLimits RunningLimits(PlaygroundServer server) =>
        server.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Limits;
}
