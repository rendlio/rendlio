using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using Azure;
using Azure.Core;
using Azure.Core.Pipeline;

namespace Rendlio.Testing;

/// <summary>What the container engine's endpoint said when it was last asked.</summary>
internal enum EngineReach
{
    /// <summary>The endpoint accepted a connection.</summary>
    Answering,

    /// <summary>The endpoint is absent, or is there and did not accept a connection.</summary>
    Silent,

    /// <summary>Nothing was measured — the endpoint is a shape this probe cannot ask.</summary>
    Unknown,
}

/// <summary>
/// The container engine, as a fact a storage failure can quote: whether its endpoint is answering
/// now, and whether it was answering earlier in this same run.
/// </summary>
/// <remarks>
/// <para><b>The class of failure this exists to name.</b> Every storage-backed row under
/// <c>apps/</c> reaches its emulator through a container engine, and when that engine goes away
/// mid-run the loss arrives wearing three different faces, none of which says what happened —
/// measured over twelve solution-wide legs and recorded in this project's test-results notes
/// (<c>docs/internal/test-results</c> — RE-550). It reads as
/// <c>Failed to connect to Docker endpoint</c> when the engine was already gone at provisioning;
/// as <c>DockerContainerNotFoundException</c> out of Testcontainers' own cleanup sidecar plus two
/// probe deadlines when the engine was still degrading; and — the one that costs the most — as
/// <c>No connection could be made because the target machine actively refused it</c> on individual
/// rows in three unrelated lanes at once, long after provisioning succeeded, where nothing in any
/// fixture is even on the stack. Three shapes, one event, and a reader who has to spend an hour
/// discovering that the code under test was never involved.</para>
/// <para><b>Why it is not five copies, and not a project either.</b> The five Azurite helpers under
/// <c>apps/</c> are deliberately separate and stay separate: two start containers through
/// Testcontainers and two take an emulator as given, because <c>tools/linux-gate</c> mounts no
/// docker socket — and consolidating them would mean overruling that. What they share is a hazard, not a design. So this is
/// the repository's existing answer to exactly that: one source file, compiled into each suite that
/// needs it through <c>&lt;Compile Include&gt;</c>, the way <c>tests/Rendlio.Harness</c> shares
/// <c>FakeTimeProvider</c> and <c>ZipBuilder</c> with four M1 suites. No new project, so no new
/// <c>packages.lock.json</c> and no new <c>spec/dependency-policy.json</c> directory rows; no new
/// <c>PackageReference</c> anywhere, because everything below is either the BCL or the
/// <c>Azure.Core</c> every one of the five already has.</para>
/// <para><b>It answers about the ENDPOINT, and says so.</b> Not "is Docker healthy" — a question
/// with no cheap honest answer — but "does the socket this run's containers were reached through
/// accept a connection". That is the observable both outages were found by: the npipe
/// <c>//./pipe/docker_engine</c> was simply absent, both WSL distributions reporting
/// <c>Stopped</c>. Where the endpoint is a shape this cannot ask, <see cref="EngineReach.Unknown"/>
/// is returned and nothing is claimed, which is the same rule the engine's own code follows about
/// Excel behaviour: an unmeasured answer is not reported as a measured one.</para>
/// <para><b>Two sentences, not one, and <see cref="Observe"/> is what earns the difference.</b> An
/// engine that never answered is a developer who has not started one — the existing advice, and
/// this must not overwrite it. An engine that answered when the suite started and does not now is
/// the outage. A helper calls <see cref="Observe"/> on the path where it first reaches the engine,
/// which latches the baseline; <see cref="Note"/> then reports which of the two it is.</para>
/// </remarks>
internal static class ContainerEngine
{
    /// <summary>The variable naming the engine's endpoint, read by Testcontainers and by this.</summary>
    internal const string HostVariable = "DOCKER_HOST";

    /// <summary>The endpoint every Windows engine on this project's boxes publishes.</summary>
    internal const string WindowsEndpoint = "npipe://./pipe/docker_engine";

    /// <summary>The endpoint a Linux engine publishes.</summary>
    internal const string UnixEndpoint = "unix:///var/run/docker.sock";

    /// <summary>Where a reader is sent for the recovery and the regime that avoids the outage.</summary>
    internal const string Guidance = "docs/DEVELOPMENT.md §6, \"When the container engine goes away\"";

    /// <summary>How long the endpoint has to accept a connection before it is called silent.</summary>
    /// <remarks>
    /// A healthy named pipe on this project's box class connects in about 115 ms — measured, and the
    /// only thing this waits for is an accept, never an API call. Two seconds is an order of
    /// magnitude of headroom for a box carrying two solution-wide runs, and it is spent only on a
    /// path that has already failed: nothing here runs while a suite is green.
    /// </remarks>
    internal static readonly TimeSpan ConnectDeadline = TimeSpan.FromSeconds(2);

    /// <summary>Set once the engine has been seen answering at any point in this process.</summary>
    private static int _answeredOnce;

    /// <summary>Set once the endpoint has been found silent, which is what <see cref="Note"/> caches.</summary>
    private static int _wentSilent;

    /// <summary>The endpoint this process's containers are reached through.</summary>
    internal static string Endpoint { get; } =
        Resolve(Environment.GetEnvironmentVariable(HostVariable), OperatingSystem.IsWindows());

    /// <summary>Whether the engine has answered at least once in this process.</summary>
    internal static bool AnsweredOnce => Volatile.Read(ref _answeredOnce) != 0;

    /// <summary>Whether the endpoint has been found silent at least once in this process.</summary>
    private static bool WentSilent => Volatile.Read(ref _wentSilent) != 0;

    /// <summary>
    /// Which endpoint a run reaches its containers through, given the environment and the platform.
    /// </summary>
    /// <remarks>
    /// <see cref="HostVariable"/> wins when it is set, which is what makes this agree with
    /// Testcontainers rather than merely resemble it: a developer who moved their engine's socket
    /// moved it for both. The two defaults are the ones the engines actually publish.
    /// </remarks>
    /// <param name="dockerHost">The value of <see cref="HostVariable"/>, or <see langword="null"/>.</param>
    /// <param name="windows">Whether this is Windows.</param>
    /// <returns>The endpoint, as a URI string.</returns>
    internal static string Resolve(string? dockerHost, bool windows) =>
        string.IsNullOrWhiteSpace(dockerHost)
            ? windows ? WindowsEndpoint : UnixEndpoint
            : dockerHost.Trim();

    /// <summary>
    /// Asks the endpoint whether it is there, and remembers a yes for the rest of the process.
    /// </summary>
    /// <remarks>
    /// Called by a helper on the path where it first reaches the engine — a fixture's start, or a
    /// discovery-time reachability probe. It is what gives <see cref="Note"/> a baseline to compare
    /// against, and so what lets an engine that WENT AWAY be told apart from one that was never
    /// there. Calling it more than once is harmless and cheap.
    /// </remarks>
    /// <returns>What the endpoint said.</returns>
    internal static EngineReach Observe()
    {
        EngineReach reach = Reach(Endpoint, ConnectDeadline);

        if (reach == EngineReach.Answering)
        {
            Volatile.Write(ref _answeredOnce, 1);
        }

        return reach;
    }

    /// <summary>
    /// One sentence naming the engine as the cause, or <see langword="null"/> when it is not.
    /// </summary>
    /// <remarks>
    /// <para>Probed rather than answered from <see cref="Observe"/>'s baseline, because the whole
    /// question is the state right now: a run that provisioned twenty minutes ago and is failing
    /// rows now is exactly the case this exists for.</para>
    /// <para>A silent answer IS cached, and only a silent one. An engine that has gone is gone —
    /// mid-run recovery is not a case worth optimising, and the sentence stays true across a
    /// recovery anyway, since what it tells the reader is to restore the engine and re-run the whole
    /// assembly. What the cache buys is the DEGRADING engine, which is one of the three measured
    /// shapes and the only expensive one: an engine still publishing its pipe and no longer
    /// accepting on it costs a full <see cref="ConnectDeadline"/> per probe, so without this a leg
    /// losing sixty rows would add two minutes to a run that is already failing. (An endpoint that
    /// is simply absent — the shape both measured outages took — is free either way, for the
    /// reason <see cref="Reach"/> gives.)</para>
    /// <para>Returns <see langword="null"/> for <see cref="EngineReach.Unknown"/> as well as for a
    /// healthy engine, and caches neither. A caller appending this is adding a fact to a report,
    /// and an unmeasured endpoint has no fact to add — the report it would have been appended to is
    /// still the one that was going to be printed.</para>
    /// </remarks>
    /// <returns>The sentence, or <see langword="null"/>.</returns>
    internal static string? Note()
    {
        if (!Owed(WentSilent, static () => Reach(Endpoint, ConnectDeadline)))
        {
            return null;
        }

        Volatile.Write(ref _wentSilent, 1);
        return Report(Endpoint, AnsweredOnce);
    }

    /// <summary>Whether a sentence is owed, given what is cached and what the endpoint says.</summary>
    /// <remarks>
    /// Separated from <see cref="Note"/> for the reason <see cref="Report"/> is: the property worth
    /// pinning — that a cached silence costs no second probe — cannot be observed through the real
    /// endpoint, because a box whose engine answers never caches anything and a box whose engine is
    /// gone would need it back to show the difference.
    /// </remarks>
    /// <param name="cached">Whether the endpoint has already been found silent.</param>
    /// <param name="ask">What to ask when it has not.</param>
    /// <returns>Whether the endpoint counts as silent.</returns>
    internal static bool Owed(bool cached, Func<EngineReach> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);

        return cached || ask() == EngineReach.Silent;
    }

    /// <summary>The sentence itself, as a function of what was measured.</summary>
    /// <remarks>
    /// Separated from <see cref="Note"/> so both wordings can be pinned without an engine to stop —
    /// the same split <c>AzuriteStorage.SkipReasonFor</c> makes for the same reason. The two say
    /// opposite things about what to go and look at, which is why they are two.
    /// </remarks>
    /// <param name="endpoint">The endpoint that did not answer.</param>
    /// <param name="answeredOnce">Whether it answered earlier in this run.</param>
    /// <returns>The sentence.</returns>
    internal static string Report(string endpoint, bool answeredOnce)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);

        return answeredOnce
            ? "  THE CONTAINER ENGINE STOPPED ANSWERING DURING THIS RUN. The endpoint "
                + endpoint
                + " answered when this suite reached it and does not now, so every storage failure"
                + " in this run is that event — a provisioning failure, a container that vanished"
                + " mid-readiness and an emulator port that refuses connections are three faces of"
                + " it. Nothing here is a verdict on the code under test: restore the engine and"
                + " re-run the whole assembly. See "
                + Guidance
                + ".\n"
            : "  THE CONTAINER ENGINE IS NOT ANSWERING, and it has not answered at any point in"
                + " this run. The endpoint "
                + endpoint
                + " is absent or refusing, so this is an engine that was never there rather than"
                + " one that went away — the remedy below is the one to follow. See "
                + Guidance
                + ".\n";
    }

    /// <summary>Asks one endpoint whether it accepts a connection.</summary>
    /// <remarks>
    /// <para>Deliberately no Docker client and no HTTP request. This has to compile into five
    /// suites, three of which own no Docker dependency at all and two of which must keep it a test
    /// dependency — and an accept is the whole of what the two measured outages turned on. It also
    /// means the common answer is instant: an absent pipe or socket is a file-system question, and
    /// only an endpoint that EXISTS costs the connect.</para>
    /// <para>Every shape this cannot ask returns <see cref="EngineReach.Unknown"/> rather than a
    /// guess: an npipe endpoint off Windows, a Unix socket on Windows, a scheme that is none of the
    /// three, or a string that is not a URI at all.</para>
    /// </remarks>
    /// <param name="endpoint">The endpoint, from <see cref="Resolve"/>.</param>
    /// <param name="within">How long the endpoint has to accept.</param>
    /// <returns>What it said.</returns>
    internal static EngineReach Reach(string endpoint, TimeSpan within)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? parsed))
        {
            return EngineReach.Unknown;
        }

        try
        {
            return parsed.Scheme switch
            {
                "npipe" => OperatingSystem.IsWindows() ? Pipe(parsed, within) : EngineReach.Unknown,
                "unix" => OperatingSystem.IsWindows() ? EngineReach.Unknown : Unix(parsed, within),
                "tcp" or "http" or "https" => Tcp(parsed, within),
                _ => EngineReach.Unknown,
            };
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // Any failure to connect IS the answer — a timeout, a refusal, a socket the process may
            // not open. This runs on a path that is already reporting a failure, so it must never
            // become the failure: a probe that threw would replace the report it was appended to.
            return EngineReach.Silent;
        }
    }

    /// <summary>
    /// Whether an exception is the emulator's transport going away rather than the service
    /// answering.
    /// </summary>
    /// <remarks>
    /// <para>The distinction the third failure shape turns on. A service that ANSWERED — a 404, a
    /// 409, a 400 over a version it does not speak — is a fact about the request, and a row
    /// asserting on it must keep seeing exactly what it saw. A connection that was refused, reset
    /// or never made is a fact about whether there is anything there at all, and that is the only
    /// case worth asking the engine about.</para>
    /// <para>The chain is walked rather than the outermost type matched, and both shapes are
    /// covered on purpose: <c>Azure.Core</c>'s transport wraps a <see cref="HttpRequestException"/>
    /// in a <see cref="RequestFailedException"/> whose <c>Status</c> is 0, and a raw
    /// <see cref="SocketException"/> reaches a caller unwrapped from other call sites. Which of the
    /// two arrives is a property of an SDK version, so this recognises both instead of depending on
    /// one.</para>
    /// </remarks>
    /// <param name="failure">The failure to classify.</param>
    /// <returns>Whether the transport, rather than a service, is what failed.</returns>
    internal static bool LostTheTransport(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);

        for (Exception? link = failure; link is not null; link = link.InnerException)
        {
            if (link is AggregateException group)
            {
                foreach (Exception inner in group.InnerExceptions)
                {
                    if (LostTheTransport(inner))
                    {
                        return true;
                    }
                }

                continue;
            }

            // RequestFailedException with a status is the service answering, and is not this.
            if (link is RequestFailedException { Status: not 0 })
            {
                return false;
            }

            if (link is SocketException or HttpRequestException or IOException)
            {
                return true;
            }
        }

        return false;
    }

    private static EngineReach Pipe(Uri endpoint, TimeSpan within)
    {
        // The last segment is the pipe name in every npipe spelling — measured against
        // `npipe://./pipe/docker_engine` and `npipe:////./pipe/docker_engine`, which parse to
        // different hosts and paths and to the same final segment.
        string name = endpoint.Segments[^1].TrimEnd('/');
        if (name.Length == 0)
        {
            return EngineReach.Unknown;
        }

        string server = endpoint.Host.Length == 0 ? "." : endpoint.Host;

        // Absent is the shape both measured outages took, and it is free: no connect, no deadline.
        if (!File.Exists(@"\\" + server + @"\pipe\" + name))
        {
            return EngineReach.Silent;
        }

        using var pipe = new NamedPipeClientStream(server, name, PipeDirection.InOut);
        pipe.Connect((int)within.TotalMilliseconds);
        return EngineReach.Answering;
    }

    private static EngineReach Unix(Uri endpoint, TimeSpan within)
    {
        string path = endpoint.LocalPath;
        if (path.Length == 0 || !File.Exists(path))
        {
            return EngineReach.Silent;
        }

        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        return Connected(socket, new UnixDomainSocketEndPoint(path), within);
    }

    private static EngineReach Tcp(Uri endpoint, TimeSpan within)
    {
        // Docker's own default when a tcp endpoint names no port. A wrong guess here reports Silent
        // for an engine that is up, which is why it is the documented number and not an invention.
        int port = endpoint.Port < 0 ? 2375 : endpoint.Port;

        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        return Connected(socket, new DnsEndPoint(endpoint.Host, port), within);
    }

    private static EngineReach Connected(Socket socket, EndPoint endpoint, TimeSpan within)
    {
        using var deadline = new CancellationTokenSource(within);

        // Sync-over-async, and safe here for the reason AzuriteStorage.Reach gives for its own: the
        // callers are xUnit discovery and failure paths, neither of which carries a synchronisation
        // context, and the token bounds it either way.
        socket.ConnectAsync(endpoint, deadline.Token).AsTask().GetAwaiter().GetResult();
        return EngineReach.Answering;
    }
}

/// <summary>
/// An <c>Azure.Core</c> policy that makes a storage call which lost its transport say whether the
/// container engine is still there.
/// </summary>
/// <remarks>
/// <para><b>This is the seam the third failure shape needs, and the only one there is.</b> The
/// other two shapes belong to a fixture: something in provisioning failed, and the fixture owns the
/// report. The third does not — the fixture provisioned perfectly, minutes passed, and then the
/// emulator's published port went away underneath rows in three lanes at once, with nothing but the
/// Azure SDK on the stack. Every one of those rows reaches storage through a client its helper
/// built, so the client's own pipeline is where a sentence can still be attached to the row that
/// failed.</para>
/// <para><b>It re-throws the same type, deliberately.</b> A
/// <see cref="RequestFailedException"/> in, a <see cref="RequestFailedException"/> out, with the
/// original as its inner exception — so a row asserting on the type still sees it, and a teardown
/// that swallows one still swallows it. Only the message changes, and the message is the entire
/// deliverable: the reader of a red gets told, on the first line, that the engine went away.</para>
/// <para><b>And it fires on almost nothing.</b> <see cref="ContainerEngine.LostTheTransport"/> has
/// to be true — a refused, reset or unmade connection, never a service that answered — and the
/// engine has to actually be silent when asked. A run whose emulator is up and whose engine is up
/// never reaches the probe at all, because there is no exception to classify.</para>
/// </remarks>
internal sealed class ContainerEnginePolicy : HttpPipelinePolicy
{
    /// <summary>The instance to add. Stateless, so one serves every client in a process.</summary>
    internal static readonly ContainerEnginePolicy Instance = new();

    private ContainerEnginePolicy()
    {
    }

    /// <summary>Adds this policy to a client's options, per call rather than per retry.</summary>
    /// <remarks>
    /// Per call is what puts it OUTSIDE the retry policy, so it sees the failure the SDK finally
    /// gave up with rather than each attempt underneath it — one probe and one report per logical
    /// call, which is also what keeps a lost emulator from costing one engine probe per retry.
    /// </remarks>
    /// <param name="options">The client options to add it to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    internal static void AddTo(ClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.AddPolicy(Instance, HttpPipelinePosition.PerCall);
    }

    /// <inheritdoc/>
    public override void Process(HttpMessage message, ReadOnlyMemory<HttpPipelinePolicy> pipeline)
    {
        try
        {
            ProcessNext(message, pipeline);
        }
        catch (Exception failure) when (ContainerEngine.LostTheTransport(failure))
        {
            Explain(failure);
            throw;
        }
    }

    /// <inheritdoc/>
    public override async ValueTask ProcessAsync(HttpMessage message, ReadOnlyMemory<HttpPipelinePolicy> pipeline)
    {
        try
        {
            await ProcessNextAsync(message, pipeline).ConfigureAwait(false);
        }
        catch (Exception failure) when (ContainerEngine.LostTheTransport(failure))
        {
            Explain(failure);
            throw;
        }
    }

    /// <summary>
    /// Throws the same failure with the engine named, or returns and lets the original stand.
    /// </summary>
    /// <remarks>
    /// It returns rather than re-throwing on the second path so the caller can use a bare
    /// <c>throw;</c>, which is the one form that leaves the original's stack exactly as it was.
    /// That path is the common one: an emulator somebody stopped, or a port nothing is on, with a
    /// perfectly healthy engine — there is nothing to add, and adding a frame would be all this
    /// policy did.
    /// </remarks>
    /// <param name="failure">The transport failure.</param>
    /// <exception cref="RequestFailedException">The engine is not answering.</exception>
    private static void Explain(Exception failure)
    {
        if (ContainerEngine.Note() is not { } note)
        {
            return;
        }

        throw new RequestFailedException(
            "a storage call lost its transport.\n"
                + note
                + "  The call itself failed with: "
                + failure.Message,
            failure);
    }
}
