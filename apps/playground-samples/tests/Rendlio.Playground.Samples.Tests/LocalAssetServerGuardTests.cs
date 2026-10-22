using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The guard around this suite's own fixture: every number that decides whether a loaded box gets
/// reported as this lane's correctness is a chosen one, and stays one.
/// </summary>
/// <remarks>
/// <para>Nothing here asserts anything about the gallery. It exists because the defect it pins was
/// invisible in exactly the way a missing assertion is: with a 30-second deadline in place, the two
/// rows of <see cref="ColdCacheRenderTests"/> were green whenever the box was quiet and red — never
/// on an assertion — whenever it was not, so every run reported the machine's load as this lane's
/// correctness. <see cref="LocalAssetServer.RequestTimeout"/> has the measurement (RE-548).</para>
/// <para>The regression each of these forbids is a one-token one. Put a deadline back on the
/// client, or a read timeout on the server, and every other test in this assembly still passes on a
/// quiet box — which is where the 30 seconds lived undetected in the first place. So the pin has to
/// be the fixture's own, not a side effect of somebody else's assertion.</para>
/// <para>Both ends of the socket, because fixing one end is what the sibling lane did first and it
/// moved the failure rather than removing it: the client stopped giving up and the SERVER started
/// closing the connection instead, for the same queued request, with the same absence of an
/// assertion (RE-483, <c>PlaygroundServer.ServerIdleTimeout</c>). This server's end is a decision
/// to have no clock at all, and an absence needs a guard more than a value does.</para>
/// </remarks>
public sealed class LocalAssetServerGuardTests
{
    [Fact]
    public void The_cold_client_carries_the_chosen_deadline_and_not_the_one_it_inherits()
    {
        // Read off the client the fixture actually builds, not off the constant: what regresses is
        // the initializer, and a test that only compared the constant to itself would survive its
        // removal. The default this replaces is the one HttpClient assigns when nobody says.
        using HttpClientHandler handler = LocalAssetServer.NewColdHandler();
        using HttpClient cold = LocalAssetServer.NewColdClient(handler);
        using var untouched = new HttpClient();

        cold.Timeout.ShouldBe(
            LocalAssetServer.RequestTimeout,
            "the fixture's cold client must carry the deadline this suite chose");

        cold.Timeout.ShouldNotBe(
            untouched.Timeout,
            "a deadline equal to the framework's default is a deadline nobody decided");
    }

    [Fact]
    public void The_deadline_is_headroom_over_the_default_it_replaces_and_still_a_deadline()
    {
        // Both bounds are expressed against the framework's own default rather than against 100
        // seconds spelled out, so this keeps saying what it means if a later runtime moves it.
        using var untouched = new HttpClient();

        LocalAssetServer.RequestTimeout.ShouldBeGreaterThanOrEqualTo(
            untouched.Timeout * 3,
            "a deadline this box has been measured crossing is not fixed by a nudge above it");

        LocalAssetServer.RequestTimeout.ShouldNotBe(
            Timeout.InfiniteTimeSpan,
            "nothing else in this assembly bounds a test, so an infinite deadline trades a flaky "
            + "red for a run that never ends");

        LocalAssetServer.RequestTimeout.ShouldBeLessThanOrEqualTo(
            untouched.Timeout * 10,
            "an order of magnitude past the default is where a finite deadline stops being one");
    }

    [Fact]
    public async Task The_only_clock_that_may_end_a_fetch_in_this_fixture_is_the_clients()
    {
        // Read off a server that has really answered a request, not off a TcpClient this test
        // built: what regresses is LocalAssetServer assigning one of these, and a guard that
        // inspected its own socket would survive that unchanged.
        using var scratch = ScratchDirectory.For("guard-clocks");
        await File.WriteAllTextAsync(Path.Combine(scratch.Path, "a.json"), "{}");

        using var server = LocalAssetServer.Start(scratch.Path);
        (HttpResponseMessage response, byte[] _) fetched = await server.FetchColdAsync("/a.json");
        fetched.response.Dispose();

        (int Receive, int Send, LingerOption? Linger) limits = server.AcceptedLimits.ShouldNotBeNull(
            "the server answered the fetch above, so it accepted a connection to snapshot");

        // Expressed against the framework's own defaults rather than against 0 spelled out: if a
        // later runtime started shipping a finite default here, this fixture would acquire a clock
        // inside the client's deadline without anybody deciding it, and that is the whole defect.
        using var inherited = new TcpClient();

        limits.Receive.ShouldBe(
            inherited.ReceiveTimeout,
            "a read deadline on this server would report a queued request as a dead socket");
        limits.Send.ShouldBe(
            inherited.SendTimeout,
            "a write deadline on this server would report a queued response as a dead socket");
        limits.Receive.ShouldBe(0, "0 is how a Socket spells no receive deadline at all");
        limits.Send.ShouldBe(0, "0 is how a Socket spells no send deadline at all");
        limits.Linger.ShouldNotBeNull().Enabled.ShouldBeFalse(
            "a linger clock would bound the close this server does after every response");

        // And the number that IS on the server side stays off the request path. It is allowed to be
        // short precisely because it can only end a teardown, never a fetch.
        LocalAssetServer.ShutdownPatience.ShouldBeLessThan(
            LocalAssetServer.RequestTimeout,
            "ShutdownPatience is a teardown bound; if it ever ends a request it is the wrong size");
    }

    [Fact]
    public void Every_wall_clock_an_accepted_connection_has_is_one_this_fixture_leaves_alone()
    {
        // A census rather than a list. These three are the whole of TcpClient's wall-clock surface
        // today and the row above reads all three; if a later runtime adds a fourth, this fails
        // with its name in the message and somebody decides what it should be here. Without it, the
        // way that arrives is a red in an unrelated class on a loaded box, which is what RE-483
        // cost the sibling lane twice — once per end of the socket.
        string[] clocks =
        [
            .. typeof(TcpClient)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(static property =>
                    property.Name.EndsWith("Timeout", StringComparison.Ordinal)
                    || property.PropertyType == typeof(LingerOption))
                .Select(static property => property.Name)
                .Order(StringComparer.Ordinal),
        ];

        clocks.ShouldBe(
            ["LingerState", "ReceiveTimeout", "SendTimeout"],
            "every wall-clock limit an accepted connection carries has to be a decision in "
            + "LocalAssetServer, because on a contended box the scheduler alone can reach any of "
            + "them");
    }

    [Fact]
    public async Task A_response_never_leaves_a_socket_for_the_next_request_to_find()
    {
        // The third clock, and the only one neither constant names. HttpClient POOLS connections,
        // so between two requests on one client a socket sits idle with a timer at each end — and
        // if the server's fires first the next request is written into a connection that is already
        // gone, which arrives as a transport error on a test that never reached the service. That
        // is 45 of the sibling lane's reds (RE-483). This fixture has no such socket to lose, and
        // this is the statement that it stays that way: a fresh pool per fetch, and a server that
        // closes every connection it answers on.
        using var scratch = ScratchDirectory.For("guard-pooling");
        await File.WriteAllTextAsync(Path.Combine(scratch.Path, "a.json"), "{}");

        using var server = LocalAssetServer.Start(scratch.Path);
        (HttpResponseMessage response, byte[] _) fetched = await server.FetchColdAsync("/a.json");

        using (fetched.response)
        {
            fetched.response.Headers.ConnectionClose.ShouldBe(
                true,
                "the server closes every connection it answers on, so none is left idle to expire");
        }

        // And that the close was announced rather than raced. A socket closed with anything still
        // unread is a reset, which the peer meets as "forcibly closed by the remote host" while it
        // is reading a response the server had already written — 160 seconds into a whole-solution
        // run, once (LocalAssetServer.RequestTimeout has it). Deleting the Shutdown call costs
        // nothing on a quiet box, which is exactly why it is recorded.
        //
        // Wait for the connection FIRST, and note that this is an ordering and not a deadline. The
        // half-close happens after the last body byte, and a Content-Length response completes on
        // that byte — so the fetch above can return while the server's continuation is still short
        // of the assignment, and reading it here without this await reports a missing half-close
        // that is present and correct. That failure is this row's own subject with the sign
        // flipped, and it is measured: LocalAssetServer.HalfClosed has the numbers. The task to
        // await is itself published before the connection is served rather than after, so a fetch
        // that has returned makes the null below unreachable rather than merely unlikely —
        // LocalAssetServer.LastAnswered carries that argument and what it cost to learn it.
        Task answered = server.LastAnswered.ShouldNotBeNull(
            "the server answered the fetch above, so it accepted a connection to wait for");

        await answered;

        server.HalfClosed.ShouldBe(
            SocketShutdown.Send,
            "the connection that served the fetch above was closed without its sending half being "
            + "shut down first, so its end-of-stream raced the close instead of preceding it");

        // Read off the framework's own default rather than a literal: NewColdClient builds its
        // client on a handler it makes itself, so this default IS the fixture's pool policy for the
        // life of one fetch, and there is only ever one request on it.
        using var pooling = new SocketsHttpHandler();

        pooling.PooledConnectionIdleTimeout.ShouldBeLessThan(
            LocalAssetServer.RequestTimeout,
            "if this were ever longer than a fetch's deadline there would be nothing here to "
            + "close, and the per-fetch handler would be tidiness rather than the fix it is");
    }

    [Fact]
    public async Task A_connection_that_says_nothing_costs_only_itself()
    {
        // The other end of the socket, and the reason the deadline alone was not the fix. Nothing
        // bounds this server's read of a request — deliberately, LocalAssetServer.RequestTimeout has
        // why — so a peer that connects and then says nothing never finishes being answered. A
        // server that answered its connections one at a time would therefore never get to the fetch
        // below, and a row that had already passed seventeen fetches would fail on its eighteenth
        // for a connection that was not its own.
        using var scratch = ScratchDirectory.For("guard-wedge");
        await File.WriteAllTextAsync(Path.Combine(scratch.Path, "a.json"), "{}");

        using var server = LocalAssetServer.Start(scratch.Path);

        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, server.Origin.Port);

        (HttpResponseMessage response, byte[] _) fetched = await server.FetchColdAsync("/a.json");

        using (fetched.response)
        {
            fetched.response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                "a silent peer held the connection this server was answering, so the fetch that "
                + "followed it was never accepted");
        }

        // And that the silent peer was still being held — without this the row would pass in the
        // one case it exists to exclude. Give the server a read deadline (the regression
        // The_only_clock_that_may_end_a_fetch_in_this_fixture_is_the_clients forbids) and it closes
        // the silent connection when that fires; a serial loop then reaches the fetch, the
        // assertion above passes, and the two guard rows cover for each other.
        //
        // Poll rather than TcpClient.Connected, which is a flag cached as of the last I/O on the
        // socket: no I/O ever happens on this one after ConnectAsync, so Connected reads true
        // whatever the server has since done to the connection. SelectRead goes to the socket and
        // is true when there is data OR an end-of-stream pending, so false is the actual claim here
        // — nothing sent, and nothing closed from the other end.
        silent.Client.Poll(0, SelectMode.SelectRead).ShouldBeFalse(
            "the server closed the silent peer instead of holding it, so this row proves nothing "
            + "about a connection costing only itself");
        silent.Client.Available.ShouldBe(0, "the silent peer was sent something, so it is not silent");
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
            "without this key the suite runs one collection per core, and four of its collections "
            + "generate a gallery by spawning the CLI six times");
        cap.GetString().ShouldBe(
            "0.25x",
            "a quarter of the box, so four runs of this suite still fit on one — the sibling lane's "
            + "measured number on this same box, adopted rather than re-derived. It is a co-tenancy "
            + "decision and not the fix for the deadline; LocalAssetServer.RequestTimeout says so.");
    }
}
