using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The guard around this suite's own fixture: every number that decides whether a loaded box gets
/// reported as this lane's correctness is a chosen one, and stays one — and so is the transport
/// underneath them.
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
/// <para><b>And the transport itself, since RE-894.</b> The remedy for the reset the class remarks
/// describe was to stop using IP at all, and "which address family this fixture binds" is precisely
/// a decision that costs nothing on a quiet box to get wrong: TCP loopback passes every other row
/// in this assembly. So it is read off a connection the server really accepted rather than left to
/// be noticed the next time sixteen hosts share a machine.</para>
/// </remarks>
public sealed class LocalAssetServerGuardTests
{
    [Fact]
    public void The_cold_client_carries_the_chosen_deadline_and_not_the_one_it_inherits()
    {
        // Read off the client the fixture actually builds, not off the constant: what regresses is
        // the initializer, and a test that only compared the constant to itself would survive its
        // removal. The default this replaces is the one HttpClient assigns when nobody says.
        //
        // A running server for the handler to be built from, because a cold handler is a handler
        // for ONE server: its connect callback closes over that server's socket path. Nothing here
        // makes a request — this row is about a clock that is decided before any connection is.
        using var scratch = ScratchDirectory.For("guard-deadline");
        using var server = LocalAssetServer.Start(scratch.Path);

        using SocketsHttpHandler handler = server.NewColdHandler();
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
    public async Task The_transport_at_both_ends_of_this_fixture_is_a_unix_domain_socket()
    {
        // RE-894's whole subject, and the one property in this file that a green run on a quiet box
        // cannot see: TCP loopback answers every other assertion in this assembly identically. What
        // it cannot do is survive sixteen concurrent hosts, because the reset the class remarks
        // trace is issued on the IPv4 loopback RECEIVE path with no user-mode code consulted — so
        // an address family is not a detail here, it IS the remedy.
        using var scratch = ScratchDirectory.For("guard-transport");
        await File.WriteAllTextAsync(Path.Combine(scratch.Path, "a.json"), "{}");

        using var server = LocalAssetServer.Start(scratch.Path);
        (HttpResponseMessage response, byte[] body) fetched = await server.FetchColdAsync("/a.json");

        using (fetched.response)
        {
            fetched.response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                "the transport below is only the transport this row means if a real request went "
                + "over it");
            fetched.body.ShouldBe(
                Encoding.ASCII.GetBytes("{}"),
                "the fetch was answered out of the tree rather than from nowhere");
        }

        // The server's end. Read off the connection that answered the fetch above rather than off a
        // socket this row built: a listener bound to an IP endpoint cannot accept an AF_UNIX
        // connection, so this one value pins the listener as well as the peer.
        server.AcceptedFamily.ShouldBe(
            AddressFamily.Unix,
            "this fixture is back on an IP socket, which is the transport RE-824 measured the "
            + "reset on and RE-894 removed. The rows would stay green here and redden on a box "
            + "running sixteen of them.");

        // The client's end. Without a connect callback the handler resolves the authority and dials
        // it, which is the IP path again — and it would fail on this origin rather than reach the
        // server, so the callback is not an optimisation to be tidied away.
        using SocketsHttpHandler cold = server.NewColdHandler();

        cold.ConnectCallback.ShouldNotBeNull(
            "the cold handler no longer routes itself to this server's socket, so a fetch would go "
            + "wherever the request URI's authority resolves to");

        // The route out that a connect callback does NOT close: a proxy. The callback decides where
        // the bytes go, not what the request line says — a handler that consults a proxy for this
        // origin (its Proxy property, or HTTP_PROXY in the process environment when none is set)
        // hands the callback the proxy's authority and writes the request in absolute form, which
        // this server answers 404 to. The flag is read here by name; the row below holds what it is
        // for.
        cold.UseProxy.ShouldBeFalse(
            "the cold handler consults a proxy for this origin, so on a box with HTTP_PROXY set it "
            + "writes an absolute-form request line this server answers 404 to — the tree reported "
            + "as incomplete because the machine has a proxy (RE-894, review round 1)");

        // And that authority is a name RFC 2606 reserves as one that never resolves. It is what
        // makes "nothing in this suite reaches a network" a fact a fetch would fail on rather than
        // a claim in a comment: apps-ci.yml's header forbids a cloud endpoint, and a loopback
        // address in this position would satisfy that while quietly leaving DNS in the path.
        LocalAssetServer.Origin.Host.EndsWith(".invalid", StringComparison.Ordinal).ShouldBeTrue(
            $"the fixture's origin is '{LocalAssetServer.Origin}', whose host can resolve. The "
            + "connect callback makes that unreachable today; a reserved name makes it unreachable "
            + "whatever the handler is later configured with.");
    }

    [Fact]
    public async Task A_proxy_configured_on_the_cold_handler_changes_neither_where_a_fetch_goes_nor_what_it_asks_for()
    {
        // The consequence the flag above is for, exercised rather than read off: put a proxy where
        // the handler would find one, fetch, and the request has to arrive on this server's socket,
        // in origin form, and be answered out of the tree. On the handler rather than in the
        // environment because HttpClient.DefaultProxy is built once per process from HTTP_PROXY and
        // cached, so a variable set by a test row would be seen by nothing — and the Proxy property
        // is what that environment feeds into anyway; UseProxy governs both.
        //
        // Without the flag this row reds on NotFound, not on a connection error: the callback dials
        // this socket whatever authority it is handed, so the request DOES arrive, as
        // "GET http://samples.invalid/a.json HTTP/1.1", and the server finds nothing of the kind
        // under its root. RE-894's review measured exactly that with HTTP_PROXY set for the whole
        // process — the cold-cache row that fetches every asset the gallery names and the transport
        // guard row red on NotFound, this row and the two "costs only itself" rows red beside them
        // once the whole assembly was run that way, and the other cold-cache row, which expects a
        // 404, green for the wrong reason — and a 404 here says "the asset tree is incomplete"
        // about a tree that is complete, which is the environment reported as this lane's
        // correctness one more time.
        using var scratch = ScratchDirectory.For("guard-proxy");
        await File.WriteAllTextAsync(Path.Combine(scratch.Path, "a.json"), "{}");

        using var server = LocalAssetServer.Start(scratch.Path);

        using SocketsHttpHandler handler = server.NewColdHandler();
        handler.Proxy = new WebProxy(new Uri("http://proxy.example.test:3128"));

        using HttpClient cold = LocalAssetServer.NewColdClient(handler);
        using HttpResponseMessage response =
            await cold.GetAsync(new Uri(LocalAssetServer.Origin, "/a.json"));

        response.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            "a proxy configured on the cold handler changed what the fetch asked this server for: "
            + "an absolute-form request line, which the server cannot find under its root. The row "
            + "is reporting the machine's proxy as a hole in the tree.");
        (await response.Content.ReadAsByteArrayAsync()).ShouldBe(
            Encoding.ASCII.GetBytes("{}"),
            "the fetch was answered out of the tree rather than from nowhere");

        // Exactly one request was served, and it was this one: Served counts 200s only, so an
        // absolute-form request the server turned away would leave it at zero.
        server.Served.ShouldBe(
            1,
            "the fetch above was not the request this server served, or it served none");
    }

    [Fact]
    public void The_socket_path_this_fixture_spends_stays_inside_the_platforms_cap()
    {
        // A domain-socket path is capped by the platform at 108 bytes — 104 on macOS — and the
        // temp directory is inside that budget, not beside it. On this project's development boxes
        // Path.GetTempPath() alone is 87 characters, which leaves twenty for everything the fixture
        // adds: the directory, the process id that separates concurrent test hosts, and the counter
        // that separates concurrent rows. That is why the socket does NOT live under a
        // ScratchDirectory, whose own prefix would overrun the cap before a file name was added.
        //
        // The server below started, so the runtime accepted the path it built; what this row holds
        // is the headroom, because the way a longer name arrives otherwise is an
        // ArgumentOutOfRangeException out of a cold fetch on somebody else's machine.
        using var scratch = ScratchDirectory.For("guard-socket-path");
        using var server = LocalAssetServer.Start(scratch.Path);

        string temp = Path.GetTempPath();

        server.SocketPath.StartsWith(temp, StringComparison.Ordinal).ShouldBeTrue(
            $"the fixture binds at '{server.SocketPath}', outside the temp directory '{temp}' this "
            + "machine reports — so the budget below is being measured against the wrong root");

        (server.SocketPath.Length - temp.Length).ShouldBeLessThanOrEqualTo(
            20,
            $"the fixture spends {server.SocketPath.Length - temp.Length} characters beyond the "
            + $"temp root '{temp}'. Twenty is what a 108-byte platform cap leaves once an 87-"
            + "character temp directory is in it, and this project has such boxes.");
    }

    [Fact]
    public void The_socket_file_a_server_binds_is_gone_once_that_server_is_disposed()
    {
        // A domain socket is a file, and the two platforms this lane runs on do NOT agree about who
        // removes it: Windows drops the entry when the listening socket closes, Linux leaves it for
        // the process that bound it. So the fixture unlinks, that line is dead code on one leg and
        // the only cleanup there is on the other, and a green Windows run says nothing about it.
        // Left undone it is one file per server per run in the temp directory — the co-tenancy
        // budget is eight hosts, each starting several — which is exactly the kind of leak nobody
        // notices until a box is out of somewhere to put things.
        using var scratch = ScratchDirectory.For("guard-unlink");
        string socketPath;

        using (var server = LocalAssetServer.Start(scratch.Path))
        {
            socketPath = server.SocketPath;

            File.Exists(socketPath).ShouldBeTrue(
                $"a running server has no socket at '{socketPath}', so the check below would pass "
                + "on a file that was never there");
        }

        File.Exists(socketPath).ShouldBeFalse(
            $"'{socketPath}' outlived the server that bound it. On Windows the listener closing "
            + "removes it; on Linux only LocalAssetServer.Dispose does, and this row is the only "
            + "thing that would notice it stopping.");
    }

    [Fact]
    public async Task The_only_clock_that_may_end_a_fetch_in_this_fixture_is_the_clients()
    {
        // Read off a server that has really answered a request, not off a Socket this test built:
        // what regresses is LocalAssetServer assigning one of these, and a guard that inspected its
        // own socket would survive that unchanged.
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
        // The comparison socket is the same address family the fixture accepts on, so a default
        // that differed BY family would still be the default this fixture inherits.
        using var inherited = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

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
        // A census rather than a list. These three are the whole of Socket's wall-clock surface
        // today and the row above reads all three; if a later runtime adds a fourth, this fails
        // with its name in the message and somebody decides what it should be here. Without it, the
        // way that arrives is a red in an unrelated class on a loaded box, which is what RE-483
        // cost the sibling lane twice — once per end of the socket.
        //
        // Socket rather than TcpClient since RE-894: the fixture accepts a raw Socket now, and a
        // census of a type it no longer touches would be a guard that passes whatever this class
        // does.
        string[] clocks =
        [
            .. typeof(Socket)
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

        // Read off the framework's own default rather than a literal: NewColdHandler builds the
        // handler this fixture fetches on, so this default IS the fixture's pool policy for the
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

        // A peer of the fixture's own family, dialled at the path it published. This is the one
        // thing the transport change costs these two rows: there is no port to connect to, so the
        // socket path is the address.
        using var silent = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await silent.ConnectAsync(new UnixDomainSocketEndPoint(server.SocketPath));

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
        // Poll rather than Socket.Connected, which is a flag cached as of the last I/O on the
        // socket: no I/O ever happens on this one after ConnectAsync, so Connected reads true
        // whatever the server has since done to the connection. SelectRead goes to the socket and
        // is true when there is data OR an end-of-stream pending, so false is the actual claim here
        // — nothing sent, and nothing closed from the other end.
        silent.Poll(0, SelectMode.SelectRead).ShouldBeFalse(
            "the server closed the silent peer instead of holding it, so this row proves nothing "
            + "about a connection costing only itself");
        silent.Available.ShouldBe(0, "the silent peer was sent something, so it is not silent");
    }

    [Fact]
    public async Task A_connection_the_server_cannot_answer_costs_only_itself()
    {
        // The OTHER way one connection used to be able to end a row, and the one no row above
        // reaches. A_connection_that_says_nothing_costs_only_itself covers the accept loop being
        // HELD; this covers it being ENDED. Before RE-548 that loop answered connections inline and
        // caught IOException alone, so an exception of any other shape unwound out of the loop
        // itself and retired the server for every later fetch of a row that had already passed its
        // earlier ones — seventeen assets in, on a row that fetches fifty-eight.
        //
        // "%00" is such a shape and it arrives from the wire: LocalAssetServer unescapes the
        // request path before combining it with the root, and Path.GetFullPath refuses a path
        // carrying a null character with an ArgumentException. ServeAsync's catch does not name
        // that type and does not have to — the task boundary is what contains it, which is the
        // point of the row.
        using var scratch = ScratchDirectory.For("guard-fault");
        await File.WriteAllTextAsync(Path.Combine(scratch.Path, "a.json"), "{}");

        using var server = LocalAssetServer.Start(scratch.Path);

        using var unanswerable = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await unanswerable.ConnectAsync(new UnixDomainSocketEndPoint(server.SocketPath));

        // The stream does not own the socket: the `using` above does, and one owner is the same
        // rule this fixture's own AnswerAsync follows.
        using var wire = new NetworkStream(unanswerable, ownsSocket: false);
        await wire.WriteAsync(Encoding.ASCII.GetBytes(
            "GET /%00 HTTP/1.1\r\nHost: " + LocalAssetServer.Origin.Host + "\r\n\r\n"));
        await wire.FlushAsync();

        // The row's own premise, measured rather than assumed. This request has to be one the
        // server FAULTS on; if a later change answers it — a 404, a 400, anything with a status
        // line — the shape is no longer exercised and a row that stayed green on that would be
        // pinning nothing. That is the trap RE-548 was caught by twice, so the premise gets an
        // assertion of its own rather than a comment.
        string answer = await WhateverArrivesAsync(wire);

        answer.StartsWith("HTTP/", StringComparison.Ordinal).ShouldBeFalse(
            "this request is answered rather than faulted on, so it no longer exercises an "
            + "exception leaving a connection — give this row one that does, or delete it");

        // And the server is still the row's server, with this end of the faulted connection still
        // open: it accepts, reads, finds and serves.
        (HttpResponseMessage response, byte[] body) fetched = await server.FetchColdAsync("/a.json");

        using (fetched.response)
        {
            fetched.response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                "a connection this server could not answer ended its accept loop, so the fetch "
                + "after it was never accepted and waited out the client's deadline");
            fetched.body.ShouldBe(
                Encoding.ASCII.GetBytes("{}"),
                "the fetch after the fault was answered out of the tree rather than from nowhere");
        }

        server.Served.ShouldBe(
            1,
            "exactly the healthy fetch was served — the faulted connection never reached a body");
    }

    [Fact]
    public async Task Two_servers_alive_at_once_are_told_apart_by_socket_path_and_not_by_the_origin_they_share()
    {
        // The one thing the shared origin costs, and no single-server row can see it. Before RE-894
        // every server had a port of its own and the request URI carried it, so a fetch could not
        // reach the wrong server: the authority routed it. Now every server answers on the same
        // LocalAssetServer.Origin, and the ONLY thing that decides which one a fetch reaches is the
        // socket path the cold handler closes over. A handler that dialled whichever socket this
        // process bound LAST would pass every other row in this file, because every other row has
        // exactly one server alive — and two servers alive at once is not a contrived state, it is
        // how this assembly runs: the guard rows and the gallery rows are different collections, so
        // on a real run a guard server and a gallery server can be bound in the same process at
        // the same time. Two trees with the same file name and different bytes, one server on each,
        // and each server has to answer out of its own — both ways round, so that the order the
        // servers started in is not what the row is measuring.
        using var first = ScratchDirectory.For("guard-routing-first");
        using var second = ScratchDirectory.For("guard-routing-second");
        await File.WriteAllTextAsync(Path.Combine(first.Path, "a.json"), "{\"tree\":\"first\"}");
        await File.WriteAllTextAsync(Path.Combine(second.Path, "a.json"), "{\"tree\":\"second\"}");

        using var earlier = LocalAssetServer.Start(first.Path);
        using var later = LocalAssetServer.Start(second.Path);

        earlier.SocketPath.ShouldNotBe(
            later.SocketPath,
            "two live servers drew the same socket path, so the second bind should have failed with "
            + "AddressAlreadyInUse — and if it did not, one of them is answering for the other");

        (HttpResponseMessage response, byte[] body) fromEarlier = await earlier.FetchColdAsync("/a.json");
        (HttpResponseMessage response, byte[] body) fromLater = await later.FetchColdAsync("/a.json");

        using (fromEarlier.response)
        using (fromLater.response)
        {
            fromEarlier.response.StatusCode.ShouldBe(HttpStatusCode.OK, "the fetch on the earlier server");
            fromLater.response.StatusCode.ShouldBe(HttpStatusCode.OK, "the fetch on the later server");
        }

        Encoding.ASCII.GetString(fromEarlier.body).ShouldBe(
            "{\"tree\":\"first\"}",
            "a fetch made on the earlier server was answered out of another server's tree: its cold "
            + "handler dialled a socket other than the one this server bound, and with one origin for "
            + "every server the socket path is the only thing that routes a fetch");
        Encoding.ASCII.GetString(fromLater.body).ShouldBe(
            "{\"tree\":\"second\"}",
            "a fetch made on the later server was answered out of another server's tree: its cold "
            + "handler dialled a socket other than the one this server bound");

        // And the count says the same from the servers' side: each answered exactly the one fetch
        // made on it. A server that answered its neighbour's fetch as well would read two here, and
        // the neighbour zero.
        earlier.Served.ShouldBe(
            1,
            "the earlier server answered some number of requests other than the one fetch made on it");
        later.Served.ShouldBe(
            1,
            "the later server answered some number of requests other than the one fetch made on it");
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
            "a quarter of the box — the sibling lane's measured number on this same box, adopted "
            + "rather than re-derived. It is a co-tenancy decision and not the fix for the "
            + "deadline (LocalAssetServer.RequestTimeout says so), and RE-695 measured that it is "
            + "not the fix for the reset either: the cell that reproduces the reset filters to one "
            + "collection, so the cap is not in force while the reset happens. How many concurrent "
            + "RUNS of this suite a machine takes is a different number, it WAS measured, and it "
            + "is in apps/playground-samples/README.md — not here, this key cannot bound it.");
    }

    /// <summary>
    /// Whatever the server puts on a connection before it lets go of it, or nothing.
    /// </summary>
    /// <remarks>
    /// Bounded by the fixture's own deadline rather than by a number invented here, which is the
    /// whole subject of RE-548: a fresh wall-clock constant next to a socket is how a busy box gets
    /// reported as this lane's correctness. Cancellation is deliberately NOT caught — a read that
    /// waits out that deadline means the server neither answered nor let go, and that is a red with
    /// a cause rather than an absence of response.
    /// </remarks>
    /// <param name="wire">The connection to read.</param>
    /// <returns>The first bytes the server sent, decoded, or the empty string.</returns>
    private static async Task<string> WhateverArrivesAsync(Stream wire)
    {
        using var bound = new CancellationTokenSource(LocalAssetServer.RequestTimeout);

        byte[] buffer = new byte[64];

        try
        {
            int got = await wire.ReadAsync(buffer, bound.Token);
            return Encoding.ASCII.GetString(buffer, 0, got);
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            // The server letting go reaches this end as an end-of-stream when nothing of the
            // request is unread and as a reset when something is. Neither is a response, which is
            // the only thing this read is asked.
            return string.Empty;
        }
    }
}
