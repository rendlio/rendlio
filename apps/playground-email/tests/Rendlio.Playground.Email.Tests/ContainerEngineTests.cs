using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using Azure;
using Azure.Storage.Queues;
using Rendlio.Testing;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// <see cref="ContainerEngine"/> — the shared diagnostic that lets a red name a container engine
/// which went away, instead of presenting as three unrelated failures.
/// </summary>
/// <remarks>
/// <para><b>Hermetic, and that is what makes them rows at all.</b> The event this diagnostic exists
/// for cannot be asked for: a container engine dying twenty minutes into a loaded run is not a test
/// input. What a test CAN pin is every piece the sentence is assembled from — which endpoint a run
/// resolves, what an absent one answers, which exceptions count as a lost transport and which do
/// not, and that the two wordings differ. So none of these rows carries the <c>Storage</c> trait,
/// none needs a daemon, and all of them run inside <c>tools/linux-gate</c>.</para>
/// <para><b>The file is shared source, so these rows cover four other suites too.</b>
/// <c>apps/testing/ContainerEngine.cs</c> is compiled into all five Lane B suites through
/// <c>&lt;Compile Include&gt;</c>; it is pinned once, here, rather than five times.</para>
/// <para><b>What they deliberately do not assert: that the engine is up or down.</b> Every row
/// either drives a pure function or builds its own listener, because an assertion keyed on this
/// box's engine would be a row that means one thing on a developer machine, another in
/// <c>apps-ci</c>, and a third inside the Linux gate — which has no docker socket at all.</para>
/// </remarks>
public sealed class ContainerEngineTests
{
    /// <summary>How long the socket rows give a loopback connect. Generous: they are not timing rows.</summary>
    private static readonly TimeSpan Promptly = TimeSpan.FromSeconds(5);

    [Fact]
    public void Given_no_DOCKER_HOST_When_the_endpoint_is_resolved_Then_it_is_the_platform_default()
    {
        ContainerEngine.Resolve(null, windows: true).ShouldBe(ContainerEngine.WindowsEndpoint);
        ContainerEngine.Resolve(null, windows: false).ShouldBe(ContainerEngine.UnixEndpoint);

        // Whitespace is the shape an exported-but-empty variable takes, and it must fall back rather
        // than resolve to an endpoint nothing can parse.
        ContainerEngine.Resolve("   ", windows: true).ShouldBe(ContainerEngine.WindowsEndpoint);
        ContainerEngine.Resolve(string.Empty, windows: false).ShouldBe(ContainerEngine.UnixEndpoint);
    }

    [Fact]
    public void Given_a_DOCKER_HOST_When_the_endpoint_is_resolved_Then_it_wins_on_both_platforms()
    {
        // The property that matters is agreement with Testcontainers, which reads the same variable:
        // a developer who moved their engine's socket moved it for the probe as well.
        ContainerEngine.Resolve("tcp://127.0.0.1:2375", windows: true).ShouldBe("tcp://127.0.0.1:2375");
        ContainerEngine.Resolve("  unix:///tmp/rendlio.sock  ", windows: false)
            .ShouldBe("unix:///tmp/rendlio.sock");
    }

    [Fact]
    public void Given_a_string_that_is_not_an_endpoint_When_it_is_reached_Then_nothing_is_claimed()
    {
        // Unknown, never Silent. An unmeasured endpoint has no fact to contribute, and reporting one
        // as "the engine is not answering" would be the diagnostic inventing the thing it exists to
        // replace.
        ContainerEngine.Reach("not an endpoint at all", Promptly).ShouldBe(EngineReach.Unknown);
        ContainerEngine.Reach("ssh://a-host/engine", Promptly).ShouldBe(EngineReach.Unknown);
    }

    [Fact]
    public void Given_an_endpoint_this_platform_cannot_publish_When_it_is_reached_Then_nothing_is_claimed()
    {
        // The other half of the same rule, and the one docs/DEVELOPMENT.md §6 row 2 is about: a
        // named pipe is a Windows object and a Unix socket path is not, so each platform can only
        // answer about its own. Both branches are exercised — this box runs the first, the Linux gate
        // runs the second.
        string foreign = OperatingSystem.IsWindows()
            ? ContainerEngine.UnixEndpoint
            : ContainerEngine.WindowsEndpoint;

        ContainerEngine.Reach(foreign, Promptly).ShouldBe(EngineReach.Unknown);
    }

    [Fact]
    public void Given_an_endpoint_of_this_platforms_own_kind_that_is_absent_When_it_is_reached_Then_it_is_silent()
    {
        // Absent is the shape both measured outages took: the npipe was simply gone and both WSL
        // distributions reported Stopped. A name no engine could be publishing stands in for it.
        string absent = OperatingSystem.IsWindows()
            ? "npipe://./pipe/rendlio-no-such-engine-" + Guid.NewGuid().ToString("N")
            : "unix:///tmp/rendlio-no-such-engine-" + Guid.NewGuid().ToString("N") + ".sock";

        ContainerEngine.Reach(absent, Promptly).ShouldBe(EngineReach.Silent);
    }

    [Fact]
    public void Given_an_endpoint_of_this_platforms_own_kind_that_answers_When_it_is_reached_Then_it_says_so()
    {
        // The mirror of the row above, and the arm with the most riding on it: the npipe is the only
        // endpoint a Windows engine publishes, and every one of the twelve measured legs reached its
        // containers through it. Nothing else here covers that arm ANSWERING — the tcp rows below
        // stand in for a DOCKER_HOST naming a socket, which is not the default on any box this runs
        // on.
        //
        // Wrong in this direction is the expensive one. A Reach() that reported Silent for an engine
        // which is up loses no row; it puts "THE CONTAINER ENGINE STOPPED ANSWERING DURING THIS RUN"
        // on top of every ordinary storage red in the run — an emulator nobody started, a port
        // already held, an image that will not pull — which is this change's own failure mode
        // pointing backwards.
        if (OperatingSystem.IsWindows())
        {
            string name = UnusedPipeName();

            Ask(name, "npipe://./pipe/" + name).ShouldBe(EngineReach.Answering);
        }
        else
        {
            string path = UnusedSocketPath();

            try
            {
                using var listening = new Socket(
                    AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

                listening.Bind(new UnixDomainSocketEndPoint(path));
                listening.Listen(backlog: 4);

                ContainerEngine.Reach("unix://" + path, Promptly).ShouldBe(EngineReach.Answering);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void Given_the_two_spellings_of_one_npipe_endpoint_When_they_are_reached_Then_they_agree()
    {
        // Pipe() takes the pipe's name from the LAST URI segment, on the ground that the two
        // spellings of an npipe endpoint parse to different hosts and different paths and to the
        // same final segment. Measured, because it is not obvious: `npipe://./pipe/docker_engine`
        // parses to host "." and path "/pipe/docker_engine", `npipe:////./pipe/docker_engine` to
        // host "" and path "//pipe/docker_engine". Both are spellings a DOCKER_HOST can carry, and
        // a probe that resolved either of them to the wrong name would report Silent for a live
        // engine — see the row above for what that costs.
        if (OperatingSystem.IsWindows())
        {
            string name = UnusedPipeName();

            Ask(name, "npipe://./pipe/" + name).ShouldBe(EngineReach.Answering);
            Ask(name, "npipe:////./pipe/" + name).ShouldBe(EngineReach.Answering);
        }
        else
        {
            // Off Windows the agreement is on the other value, and that is the half worth pinning
            // here: a named pipe is a Windows object, so neither spelling may be answered about at
            // all. This is the arm tools/linux-gate runs.
            ContainerEngine.Reach("npipe://./pipe/docker_engine", Promptly).ShouldBe(EngineReach.Unknown);
            ContainerEngine.Reach("npipe:////./pipe/docker_engine", Promptly).ShouldBe(EngineReach.Unknown);
        }
    }

    [Fact]
    public void Given_a_tcp_endpoint_with_a_listener_When_it_is_reached_Then_it_is_answering()
    {
        // The one arm that can be stood up honestly without an engine, and it is worth standing up:
        // DOCKER_HOST=tcp://... is how a remote or WSL-published engine is reached, and a probe that
        // reported Silent for a healthy one would put a false sentence on every red in the run.
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();

        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            ContainerEngine.Reach(Loopback(port), Promptly).ShouldBe(EngineReach.Answering);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void Given_a_tcp_endpoint_whose_listener_has_gone_When_it_is_reached_Then_it_is_silent()
    {
        // The same port, one line later, with nothing behind it — which is the engine going away,
        // played on the one transport a test can take away by hand.
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        ContainerEngine.Reach(Loopback(port), Promptly).ShouldBe(EngineReach.Silent);
    }

    [Fact]
    public void Given_an_engine_that_answered_earlier_When_it_is_reported_Then_the_sentence_says_it_stopped()
    {
        string report = ContainerEngine.Report(ContainerEngine.WindowsEndpoint, answeredOnce: true);

        report.ShouldContain("STOPPED ANSWERING DURING THIS RUN");
        report.ShouldContain(ContainerEngine.WindowsEndpoint);
        report.ShouldContain(ContainerEngine.Guidance);

        // The remedy for a missing engine must NOT lead here: there was one, and telling the reader
        // to start another is the mistake that cost the triage this whole diagnostic came out of.
        report.ShouldNotContain("never there");
    }

    [Fact]
    public void Given_an_engine_that_never_answered_When_it_is_reported_Then_the_sentence_says_so_instead()
    {
        string report = ContainerEngine.Report(ContainerEngine.UnixEndpoint, answeredOnce: false);

        report.ShouldContain("has not answered at any point in this run");
        report.ShouldContain(ContainerEngine.UnixEndpoint);
        report.ShouldContain(ContainerEngine.Guidance);

        // The two wordings send a reader to two different places, which is the entire reason there
        // are two of them rather than one that covers both.
        report.ShouldNotContain("STOPPED ANSWERING DURING THIS RUN");
        ContainerEngine.Report(ContainerEngine.UnixEndpoint, answeredOnce: true).ShouldNotBe(report);
    }

    [Fact]
    public void Given_a_silence_already_measured_When_the_note_is_asked_again_Then_the_endpoint_is_not_asked()
    {
        // ROUND 1 [Medium]: the cache Note()'s remarks describe, which it did not have. The absent
        // endpoint both measured outages took is free to ask about — it is a file-system question —
        // but the DEGRADING one is not: an engine still publishing its pipe and no longer accepting
        // on it costs the full ConnectDeadline every time, so a leg losing sixty rows paid two
        // minutes of probes on top of a run that was already failing.
        int asked = 0;

        EngineReach Ask()
        {
            asked++;
            return EngineReach.Silent;
        }

        ContainerEngine.Owed(cached: true, Ask).ShouldBeTrue();
        asked.ShouldBe(0);

        // And the first time, which is the one that must cost a probe: the whole question is the
        // state right now, and a run that provisioned twenty minutes ago has nothing to say about it.
        ContainerEngine.Owed(cached: false, Ask).ShouldBeTrue();
        asked.ShouldBe(1);
    }

    [Fact]
    public void Given_an_endpoint_that_is_not_silent_When_the_note_is_asked_Then_nothing_is_owed()
    {
        // Answering and Unknown are both "no sentence", and for different reasons: one is an engine
        // with nothing to answer for, the other is an endpoint nothing was measured about. Returning
        // false for either is also what keeps them OUT of the cache, since Note() writes the latch
        // only after this has said yes.
        ContainerEngine.Owed(cached: false, () => EngineReach.Answering).ShouldBeFalse();
        ContainerEngine.Owed(cached: false, () => EngineReach.Unknown).ShouldBeFalse();
    }

    [Fact]
    public void Given_the_engine_is_observed_When_it_answers_Then_the_yes_is_remembered()
    {
        // Observe()'s only job, and the one thing about it that is not a fact about this box: a yes
        // has to be LATCHED. That latch is the entire difference between Report()'s two wordings, so
        // an Observe() that probed and forgot would report every real outage as an engine that was
        // never there — sending the reader to start one instead of to restore the one they had, which
        // is the mistake the triage behind this whole diagnostic actually made.
        //
        // One direction only, deliberately. This assembly configures no CollectionBehavior, so xUnit
        // runs its collections in parallel, and AzuriteFixture.InitializeAsync calls Observe() as
        // well; the latch is process-wide by design. A concurrent latch can only turn the flag ON, so
        // "it answered, therefore it is latched" and "it was latched, therefore it still is" are both
        // race-free — while "it did not answer, therefore nothing is latched" is not a claim this row
        // could make honestly, and a row that made it would be red on any box with a live engine.
        bool latchedBefore = ContainerEngine.AnsweredOnce;

        EngineReach reach = ContainerEngine.Observe();

        if (latchedBefore || reach == EngineReach.Answering)
        {
            ContainerEngine.AnsweredOnce.ShouldBeTrue(
                "the engine answered, or had already answered earlier in this process, so the"
                + " baseline Report() picks its wording from has to be set — Observe() said " + reach);
        }
    }

    [Fact]
    public void Given_a_service_that_answered_When_the_failure_is_classified_Then_it_is_not_a_lost_transport()
    {
        // A status is the service talking. A row asserting on a 404 or a 409 must keep seeing exactly
        // what it saw, and the engine has nothing to say about a request that got a reply.
        ContainerEngine.LostTheTransport(new RequestFailedException(404, "BlobNotFound")).ShouldBeFalse();
        ContainerEngine.LostTheTransport(new RequestFailedException(409, "ContainerAlreadyExists"))
            .ShouldBeFalse();
        ContainerEngine.LostTheTransport(
            new AggregateException(new RequestFailedException(400, "InvalidHeaderValue"))).ShouldBeFalse();
    }

    [Fact]
    public void Given_a_connection_that_was_never_made_When_the_failure_is_classified_Then_it_is_a_lost_transport()
    {
        // BOTH shapes, and deliberately: which of the two arrives is a property of an SDK version.
        // Azure.Core's transport wraps the HttpRequestException in a RequestFailedException whose
        // Status is 0; other call sites hand a caller the socket failure unwrapped.
        var refused = new SocketException((int)SocketError.ConnectionRefused);

        ContainerEngine.LostTheTransport(refused).ShouldBeTrue();
        ContainerEngine.LostTheTransport(new HttpRequestException("no connection could be made", refused))
            .ShouldBeTrue();
        ContainerEngine.LostTheTransport(
            new RequestFailedException("An error occurred while sending the request.", refused))
            .ShouldBeTrue();
        ContainerEngine.LostTheTransport(new AggregateException(refused)).ShouldBeTrue();
    }

    [Fact]
    public void Given_a_connection_that_broke_after_it_was_made_When_the_failure_is_classified_Then_it_is_one_too()
    {
        // The third member of the recognised set, which no row above reaches: a connection that WAS
        // made and then went away underneath the response. A call already in flight when the engine
        // takes its WSL network with it fails this way rather than with a refusal, and both are the
        // SAME event — so the classifier has to see both, or one outage puts the sentence on some of
        // the rows it killed and not the others, which is the split this exists to end.
        var reset = new IOException("The response ended prematurely.");

        ContainerEngine.LostTheTransport(reset).ShouldBeTrue();
        ContainerEngine.LostTheTransport(
            new RequestFailedException("An error occurred while sending the request.", reset))
            .ShouldBeTrue();
        ContainerEngine.LostTheTransport(new AggregateException(reset)).ShouldBeTrue();
    }

    [Fact]
    public void Given_a_deadline_or_a_bug_When_the_failure_is_classified_Then_it_is_not_a_lost_transport()
    {
        // The distinction the converter worker's fixture already draws between TooSlow and NoEmulator,
        // kept: a deadline against something that IS accepting connections says the opposite thing
        // about where to look, and an HttpClient timeout arrives as exactly this pair.
        ContainerEngine.LostTheTransport(new OperationCanceledException()).ShouldBeFalse();
        ContainerEngine.LostTheTransport(new TaskCanceledException("timed out", new TimeoutException()))
            .ShouldBeFalse();
        ContainerEngine.LostTheTransport(new InvalidOperationException("a fixture bug")).ShouldBeFalse();
    }

    [Fact]
    public async Task Given_a_storage_call_that_loses_its_transport_When_the_policy_is_on_it_Then_the_type_survives()
    {
        // The safety property the whole policy rests on, and the only one that can be asserted on a
        // box whose engine state is not a test input: whatever the engine says, what comes out of a
        // watched client is still a RequestFailedException. That is what keeps a teardown that
        // swallows one still swallowing it, and a row that asserts on one still seeing it.
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var options = new QueueClientOptions();
        options.Retry.MaxRetries = 0;
        ContainerEnginePolicy.AddTo(options);

        var queues = new QueueServiceClient(
            new Uri(Loopback(port).Replace("tcp://", "http://", StringComparison.Ordinal)),
            options);

        RequestFailedException thrown =
            await Should.ThrowAsync<RequestFailedException>(async () => await queues.GetPropertiesAsync());

        // And the other half, which is what makes this an end-to-end row rather than a type check: the
        // failure the SDK actually produces for a port with nothing behind it has to be one the
        // classifier RECOGNISES. If it were not, the policy would silently never fire and every row
        // above would still be green — the mechanism would be dead and nothing would say so.
        ContainerEngine.LostTheTransport(thrown).ShouldBeTrue(
            "the SDK's own connection-refused failure must be classifiable as a lost transport, or"
            + " ContainerEnginePolicy never fires: " + thrown.GetType().Name + " / status "
            + thrown.Status.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " / inner " + (thrown.InnerException?.GetType().Name ?? "none"));
    }

    [Fact]
    public void Given_the_same_call_made_synchronously_When_the_policy_is_on_it_Then_the_type_survives_there_too()
    {
        // The other override, which is not the same code: HttpPipelinePolicy has a sync Process and
        // an async ProcessAsync, each carrying its own try/catch and its own call to Explain, and a
        // client built from these options takes whichever path the ROW called. The row above covers
        // ProcessAsync only. The Api lane's BlobServiceClient is reached by both kinds of caller, so
        // a sync half that wrapped the wrong type — or threw out of Explain — would be a live defect
        // no test here would have seen.
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var options = new QueueClientOptions();
        options.Retry.MaxRetries = 0;
        ContainerEnginePolicy.AddTo(options);

        var queues = new QueueServiceClient(
            new Uri(Loopback(port).Replace("tcp://", "http://", StringComparison.Ordinal)),
            options);

        RequestFailedException thrown = Should.Throw<RequestFailedException>(() => queues.GetProperties());

        ContainerEngine.LostTheTransport(thrown).ShouldBeTrue(
            "the SDK's synchronous connection-refused failure must be classifiable as well, or the"
            + " sync half of the policy is dead code and nothing says so: " + thrown.GetType().Name
            + " / status " + thrown.Status.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " / inner " + (thrown.InnerException?.GetType().Name ?? "none"));
    }

    [Fact]
    public void Given_no_argument_When_a_member_is_called_Then_it_refuses_rather_than_reports()
    {
        // A diagnostic that threw its own exception on a failure path would replace the report it was
        // appended to, so the guards are on the public boundary where a caller can still see them.
        Should.Throw<ArgumentException>(() => ContainerEngine.Reach(" ", Promptly));
        Should.Throw<ArgumentException>(() => ContainerEngine.Report(string.Empty, answeredOnce: true));
        Should.Throw<ArgumentNullException>(() => ContainerEngine.LostTheTransport(null!));
        Should.Throw<ArgumentNullException>(() => ContainerEnginePolicy.AddTo(null!));

        // cached: true, so the guard is reached even though the argument would never be called. A
        // guard that only fired on the path that uses its argument is one a caller finds later.
        Should.Throw<ArgumentNullException>(() => ContainerEngine.Owed(cached: true, null!));
    }

    private static string Loopback(int port) =>
        "tcp://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>How many pipe instances one <see cref="ContainerEngine.Reach"/> costs, plus one.</summary>
    /// <remarks>
    /// <para>Measured, not defensive, and it is the trap in <c>Pipe()</c> a later reader would fall
    /// into: <b>one probe spends the pipe twice.</b> <c>File.Exists</c> on a <c>\\.\pipe\</c> path is
    /// not a metadata read — the named-pipe filesystem answers it by opening the pipe, which spends
    /// an instance — and the connect that follows needs another. Each
    /// <see cref="NamedPipeServerStream"/> object is exactly ONE instance no matter what maximum it
    /// declares, so the count here is a count of objects.</para>
    /// <para>Timed on this box: one instance probed by <c>Reach</c> is a full
    /// <see cref="ContainerEngine.ConnectDeadline"/> and reports Silent, while the same instance
    /// probed by a bare connect answers in 0 ms — which is exactly how a server built for a test
    /// differs from an engine. Two instances answer in 3 ms; three is one spare. A real engine never
    /// meets this because it re-arms after every accept: three back-to-back <c>Reach</c> calls
    /// against the live <c>docker_engine</c> pipe, all three Answering.</para>
    /// </remarks>
    private const int PipeInstances = 3;

    /// <summary>A pipe name no engine could be publishing, so the row owns what answers on it.</summary>
    /// <returns>The name.</returns>
    private static string UnusedPipeName() => "rendlio-engine-probe-" + Guid.NewGuid().ToString("N");

    /// <summary>
    /// A socket path no engine could be publishing, short enough for the <c>AF_UNIX</c> path cap.
    /// </summary>
    /// <returns>The path.</returns>
    private static string UnusedSocketPath() =>
        Path.Combine(Path.GetTempPath(), "rd-" + Guid.NewGuid().ToString("N")[..12] + ".sock");

    /// <summary>Publishes a named pipe, asks one spelling of it, and takes it down again.</summary>
    /// <remarks>
    /// Fresh instances per call, because a probe consumes them — see <see cref="PipeInstances"/>. So
    /// a row may ask twice without the second answer being a consequence of the first.
    /// </remarks>
    /// <param name="name">The pipe name to publish.</param>
    /// <param name="spelling">The endpoint string to probe it with.</param>
    /// <returns>What the probe said.</returns>
    private static EngineReach Ask(string name, string spelling)
    {
        List<NamedPipeServerStream> instances = [];

        try
        {
            while (instances.Count < PipeInstances)
            {
                instances.Add(new NamedPipeServerStream(name, PipeDirection.InOut, PipeInstances));
            }

            return ContainerEngine.Reach(spelling, Promptly);
        }
        finally
        {
            foreach (NamedPipeServerStream instance in instances)
            {
                instance.Dispose();
            }
        }
    }
}
