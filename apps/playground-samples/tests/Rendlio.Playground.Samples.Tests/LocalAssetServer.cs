using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// A local stand-in for the public-read <c>samples</c> container: GET only, from a directory, with
/// the content type and the long-lived cache headers FS-16 §3.3 asks that container to serve.
/// </summary>
/// <remarks>
/// <para><b>Why a socket rather than <see cref="HttpListener"/>.</b> On Windows that class is
/// backed by <c>http.sys</c> and a prefix needs a URL ACL an unelevated test process does not have,
/// so the row would pass on Linux and fail here — the platform-sensitivity class this repository
/// keeps a checklist for (docs/DEVELOPMENT.md §6). A socket needs no permission on either
/// platform and lets the response headers be asserted exactly, which is the point of the row.</para>
/// <para><b>Why a UNIX-DOMAIN socket rather than TCP loopback (RE-894).</b> Because the trace below
/// puts the failure these two rows kept reporting on the IPv4 loopback RECEIVE path, in the stack,
/// with no user-mode code consulted - so the only remedy that can reach it is one that takes the IP
/// path out of the row. <see cref="AddressFamily.Unix"/> is supported on Windows 10+ and on Linux,
/// which keeps this cross-platform, and it keeps everything the rows mean: real HTTP, a real socket,
/// the whole asset tree fetched back, and a fresh connection per request. It drops the TCP port, and
/// a transport with no IP receive path in it cannot meet a drop on one. The client reaches it
/// through <see cref="SocketsHttpHandler.ConnectCallback"/>, so the URI stays an <c>http</c> origin
/// and every response assertion in <see cref="ColdCacheRenderTests"/> is untouched.</para>
/// <para><b>Why a server at all.</b> "A cold-cache render passes" is a claim about fetching the
/// document and then every asset it names, over HTTP, with nothing warm — and the only way to make
/// that non-vacuous is to serve the tree and fetch it. Nothing here reaches a network:
/// <c>apps-ci.yml</c>'s header forbids a cloud endpoint, this listens on a path under
/// <see cref="Path.GetTempPath"/>, and <see cref="Origin"/> is a name RFC 2606 reserves as one that
/// never resolves. That last choice is deliberate rather than decorative - a connect callback
/// replaces the handler's whole connect path INCLUDING name resolution, so an origin that cannot be
/// resolved makes "no name is ever looked up" a fact the fetch would fail on rather than a claim in
/// a comment.</para>
/// <para><b>Real sockets bring real clocks with them, one at each end, and both are decisions of
/// this fixture's.</b> <see cref="RequestTimeout"/> is the client's, and it is the only clock here
/// permitted to end a request. On the server's end there is deliberately none: a connection this
/// class accepts keeps the framework's own infinite <c>ReceiveTimeout</c> and <c>SendTimeout</c>,
/// and the read of a request is bounded by nothing but <see cref="Dispose"/>. That absence is
/// load-bearing rather than an oversight - the obvious fix for a row that hangs is a read deadline
/// on the server, and a server clock inside the client's deadline reports a queued request as a
/// dead socket, which is the failure the sibling lane fixed twice (RE-483,
/// <c>PlaygroundServer.ServerIdleTimeout</c>). <see cref="ShutdownPatience"/> is the one wall-clock
/// number outside the request path. <c>LocalAssetServerGuardTests</c> holds all three, and censuses
/// <see cref="Socket"/>'s clock surface so a fourth one arriving in a later runtime fails with its
/// name rather than as a red in an unrelated class.</para>
/// <para><b>How many of these run at once is also a decision</b>, and it lives in the
/// <c>xunit.runner.json</c> beside this file: <c>maxParallelThreads</c> is <c>0.25x</c>, a quarter
/// of the box. It is a co-tenancy decision and <b>not</b> the fix for anything - say so plainly,
/// because the measurement in <see cref="RequestTimeout"/> says the same: the two rows that redden
/// under load redden capped and uncapped alike, and the deadline is what stopped them. What the cap
/// is for: xUnit's default is one collection per core, and four of this assembly's nine
/// collections generate a gallery by spawning the CLI six times - the shared one behind
/// <see cref="GeneratedGallery"/>, plus <c>CommandLineTests</c>, <c>DeterminismTests</c> and
/// <c>PlaceholderMarkingTests</c>. This project's boxes routinely run several of these suites at
/// once, one per worktree. A quarter is what the sibling lane arrived at by measurement on
/// this same box, and it is the same number here so that one number moves when the box changes. On
/// this 24-core box it takes those nine concurrent collections down to six and so changes almost
/// nothing; where it bites is a small runner, and that is the point - 4 cores resolve to 1.
/// It was NOT measured to remove a failure in this assembly, and nothing here claims it was.</para>
/// <para><b>How many COPIES of this suite may share a machine is a different number, and RE-695
/// measured it.</b> Ten arms across two cells on this 24-core box, beside 40 spinning processes
/// and one concurrent solution-wide <c>dotnet test</c>. At 1, 2, 4 and 8 concurrent test hosts the
/// two <see cref="ColdCacheRenderTests"/> rows are clean - 30 rows, not one failure, slowest row
/// 7.2 s. At SIXTEEN every arm reddens, 36 of 92 rows across three of them and 21 of 32 in the
/// worst, every one the reset described below, plus two hosts that never started a test at all
/// (<c>vstest.console process failed to connect to testhost process after 90 seconds</c> - what
/// over-subscription looks like from the runner's side rather than from a socket's). Twelve is
/// marginal rather than safe: 2 of 72 rows, in one arm of three, and RE-602 reddened at twelve on a
/// box carrying twice as many <c>dotnet</c> processes. The second cell alternates twelve and
/// sixteen, starting with twelve, so the separation is the host count and not the box tiring over a
/// descending sweep. The documented budget is therefore eight, and it counts every test host on the
/// machine rather than only this suite's; <c>apps/playground-samples/README.md</c> carries it,
/// because it is a property of the machine and nothing in this file can act on it. <b>The transport
/// change below does not retire that budget</b>: the second symptom is a host the runner never
/// connects to, which happens before any test runs and no socket of this fixture's is party
/// to.</para>
/// <para><b>The same cell says the cap above cannot be the fix for those rows, and that no conduct
/// of this server's can be.</b> <c>maxParallelThreads</c> caps concurrent COLLECTIONS, and the cell
/// that reproduces filters to <see cref="ColdCacheRenderTests"/> - one class, one collection - so
/// every reset it measures happens with the cap not in force. What the cell established about the
/// mechanism is that it is not this server's to decline: the failures arrive in BURSTS. One of
/// them ended ten rows in ten different operating-system processes within 277 ms, on rows that
/// had been running for between 53 s and 348 s; another ended five within 136 ms, on rows aged
/// 41 s to 490 s. That is measured rather than argued, and it is why the five candidates RE-571
/// and RE-602 built and rejected inside this class were always going to be rejected.</para>
/// <para><b>What the reset WAS, from the stack's own trace (RE-824).</b> Past tense because of the
/// transport above, and the trace is what chose it. An ETW session on
/// <c>Microsoft-Windows-TCPIP</c> across a reddening arm records the same four events for every
/// connection that dies and no others: five <c>retransmitting data</c> events on this machine's
/// 300 ms minimum-RTO ladder, then <c>terminating: retransmission timeout expired</c>, then
/// <c>sent RST ... Reason = Connection aborted</c>, and on the peer
/// <c>connection terminated: received RST</c> - which is the <c>IOException</c> the row reported.
/// So the reset is issued by the SENDING side's own TCP stack - the same OS process as the client,
/// since both ends of this fixture live in the test host - after it has given up retransmitting a
/// segment to a peer one loopback hop away. No user-mode code of this server's is consulted and
/// none of it has anything to decline, which is the demonstrated form of the paragraph above rather
/// than a second argument for it. Each retransmission is followed 122-321 microseconds later by
/// <c>Network layer dropped 1 packet(s) on interface 1 ... SourceAddress = 127.0.0.1 ... Reason =
/// Bad source address, Direction = Receive</c> - 49 of 52 retransmissions in an isolated repro,
/// where attribution is unambiguous because one flow is in flight at a time.</para>
/// <para><b>One field of that drop event is NOT established, and it is left open on purpose.</b>
/// The same event renders its protocol as <c>Protocol Unknown (Header corrupt / not parsed)</c>,
/// which reads like a damaged packet and may instead be a protocol classification that was simply
/// unavailable on the discard path. Nothing sources the field's meaning, and nothing above depends
/// on it: <c>Reason = Bad source address</c> carries the drop on its own. It is written down this
/// way rather than as a corrupt header because this whole chain is four rounds of prose that
/// misdirected the round after it, and "the stack says the header was corrupt" would send the next
/// one hunting a driver that mangles packets on the strength of an unsourced field.</para>
/// <para><b>And the ladder is why a burst looks instantaneous.</b> First loss to abort is
/// 18,620-18,670 ms across 24 connections in 16 processes over nine minutes: a machine constant,
/// because the minimum RTO and the retransmission count belong to the machine and not to the
/// socket. It is therefore exactly a property every process on the box shares, and it is a rigid
/// delay line - losses falling inside one window produce aborts inside a window of the same width,
/// 18.65 seconds later. Measured on one arm: eight rows in eight distinct operating-system PIDs
/// aborted within 47 ms of one another, and the losses that condemned them fell within 78 ms. Two
/// consequences worth keeping. The burst is a burst of LOSSES rather than of tear-downs, so nothing
/// that declines a tear-down can reach it. And a probe that wants the moment which mattered must
/// rewind TWO delays, not one: that ladder, and then the gap between the abort and the ROW instant
/// that reports it - which is teardown rather than the stack, and measured 1.1 s for that eight-row
/// burst against about 51 s for three other rows in the same arm. So the row instants at the head
/// of these remarks are the loosest clock here. They are right that there was a burst and can be a
/// minute out about when, which is why the instants that matter are read off ETW and not off a
/// TRX.</para>
/// <para><b>What was exposed, and why this fixture used to maximise it.</b> Four long-lived
/// loopback flows ran beside that arm in a process that is not a test host: a sender permanently
/// blocked in <c>send</c>, a continuous 64-byte trickle, an idle established connection, and the
/// blocked sender again over <c>::1</c>. Not one was ever aborted - 150 s outside the arm, 560 s
/// inside it. The only shape that died is a request/response exchange holding unacknowledged data
/// in flight while its reader is starved, which is this fixture's shape: <see cref="FetchColdAsync"/>
/// takes a FRESH connection for every request because "from a cold cache" requires one. The
/// coldness is not the defect and is not negotiable, and it is why these two rows were the only
/// ones in the assembly that met this at all. <b>Unacknowledged data in flight is a property of
/// TCP</b>, and the transport above no longer has one - so the shape survives and the exposure does
/// not.</para>
/// <para><b>The socket path is short on purpose, and every character of it is spent.</b> A
/// <see cref="UnixDomainSocketEndPoint"/> is capped at 108 bytes by the platform, which is not a
/// generous budget once <see cref="Path.GetTempPath"/> is in it: on this project's development boxes that
/// alone is 87 characters, so the whole of the rest - directory, process id, sequence - has to fit
/// in twenty. That is why the socket lives directly under a two-letter directory in the temp root
/// rather than inside a <see cref="ScratchDirectory"/>, whose own prefix would overrun the cap
/// before a file name was added. <c>LocalAssetServerGuardTests</c> holds the frugality against the
/// runtime's own limit rather than against a number spelled out here.</para>
/// </remarks>
internal sealed class LocalAssetServer : IDisposable
{
    /// <summary>
    /// The cache policy the samples container is configured with: FS-16 §3.3's "long-lived cache
    /// headers". A year, and <c>immutable</c>, which is what a release-time asset tree can promise.
    /// </summary>
    internal const string CacheControl = "public, max-age=31536000, immutable";

    /// <summary>
    /// How long a fetch waits for a response before it reports the request as hung.
    /// </summary>
    /// <remarks>
    /// <para><b>Ten minutes is a decision; the 30 seconds it replaces was a guess about the
    /// box.</b> Thirty was at least chosen rather than inherited - <see cref="HttpClient"/> ships
    /// with 100 seconds - but it was chosen against the wrong thing. The client and the server here
    /// are in one process, on one machine, over a directory this process has just written, so a
    /// response that is coming at all comes in milliseconds: measured on a quiet box, the slower of
    /// the two rows that use this is <b>274 ms</b> for a document plus three assets per sample. No
    /// work this server could legitimately be doing consumes 30 seconds. The only thing that can is
    /// the scheduler, and a deadline whose sole reachable cause is "the box was busy" fails a test
    /// that was going to pass and reports the machine's load as this lane's correctness.</para>
    /// <para><b>Measured, not guessed (RE-548).</b> Five concurrent runs of this assembly on a
    /// 24-core Windows box also carrying 32 spinning processes: <b>ten failures, spread across all
    /// five runs</b>, every one of them <c>TaskCanceledException: the configured HttpClient.Timeout
    /// of 30 seconds elapsing</c>, not one of them an assertion, and every one of them one of the
    /// two rows in <see cref="ColdCacheRenderTests"/> - which were, of the 81 rows this assembly had
    /// when that was measured, the only two that made an HTTP request. (Seven do now: the guard rows
    /// below added five.) The same five runs with the spinners gone: 405 executions, no failure,
    /// slowest such row 1.9 seconds. That is the whole shape of the defect - the rows are green
    /// whenever the box is quiet, and the load is the only variable.</para>
    /// <para><b>And the load does not have to be arranged.</b> Two further cells of the same matrix
    /// reddened the same two rows with no spinners running at all, on a box that was merely busy
    /// with another solution-wide run - a single run of this assembly, alone on the command
    /// line, went red while taking 118 seconds to do 9 seconds of work. So the deadline is not
    /// reachable only under a synthetic load built to reach it; it is reachable on an ordinary
    /// working day on this box, which is what the original report said and what the six cells
    /// together confirm. Across all six, 2,430 executions produced 22 failures and every single one
    /// of them was one of these two rows.</para>
    /// <para><b>The number that settles it, and it is a GREEN row.</b> With everything in this
    /// class as it now stands, twelve concurrent runs of this assembly under 40 spinning processes
    /// are 1,056 executions with no failure - and the slowest cold-cache row among them took
    /// <b>14.8 seconds</b> and passed. That is the measurement the old deadline could not survive:
    /// a row this suite legitimately spends 14.8 seconds on had a 30-second budget, so the margin
    /// was a factor of two, on a box where the same row is 274 ms when nothing else is running.
    /// Ten minutes is 40 times that row. A deadline whose margin over the worst OBSERVED healthy
    /// case is a factor of two is not a deadline, it is a coin flip - and that, rather than any
    /// count of reds, is why 30 seconds had to go.</para>
    /// <para><b>What was NOT established, so that nobody re-runs it.</b> The mechanism is not
    /// thread-pool starvation of the accept loop, which is the first thing it looks like because
    /// that loop is queued to the pool rather than given a thread of its own. Measured: with every
    /// thread the pool will hand out without injecting already blocked, and twice that many
    /// callbacks queued behind them, this server's first answer still arrived in <b>67 ms</b>. So
    /// this number is chosen from the size of the gap between the fetch and the deadline, not from a
    /// mechanism.</para>
    /// <para><b>Why ten minutes.</b> It is the sibling lane's number, and this is the same box under
    /// the same competition (<c>PlaygroundServer.RequestTimeout</c>, RE-483). What a deadline here
    /// has to clear is not this lane's own work - that is three orders of magnitude below any
    /// candidate - but the worst stall the box can impose, and the only measurement of that on this
    /// box is already taken: a green row at <b>273 seconds</b> under three solution-wide runs on a
    /// box carrying 32 other <c>dotnet</c> processes. Ten minutes is a little over twice that.
    /// Deriving a second number for the same box would only mean two numbers to move when the box
    /// changes.</para>
    /// <para><b>This deadline alone was not the fix, and the measurement said so - twice over, in
    /// two different lanes.</b> With the client's clock moved to ten minutes and nothing else
    /// touched, a whole-solution run reddened
    /// <see cref="ColdCacheRenderTests.Every_asset_the_gallery_names_is_served_whole_from_a_cold_cache"/>
    /// again with a different message: <c>IOException: An existing connection was forcibly closed by
    /// the remote host</c>, 160 seconds in, having received no response byte. That is a reset, not a
    /// deadline, and the sibling lane hit the same wall at the same point of its own fix (RE-483).
    /// The difference is where it came from: this server has no clock to fire, so what answered for
    /// it was the shape of the accept loop and of the close - see <see cref="AnswerAsync"/> for the
    /// half-close, and <see cref="AcceptAsync"/> for the two ways one connection used to be able to
    /// end the row. Those, and not this number, are what a re-run of that shape now exercises - and
    /// across the 1,056 executions above plus a whole-solution run of <c>apps/apps.sln</c>, it has
    /// not come back. What DID come back, on sixteen concurrent hosts, is the class remarks'
    /// subject, and RE-894 took the IP path out from under it.</para>
    /// <para><b>Why not <see cref="Timeout.InfiniteTimeSpan"/>.</b> Nothing else in this assembly
    /// bounds a test: the <c>xunit.runner.json</c> beside this file caps how many collections run at
    /// once and sets no per-test timeout, and there is no <c>[Fact(Timeout = …)]</c> - so an
    /// infinite deadline would trade a flaky red for a run that never ends. What ten minutes costs
    /// is how long a genuine hang takes to report, and the cap bounds that too.</para>
    /// </remarks>
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long <see cref="Dispose"/> waits for the accept loop to notice its listener is gone.
    /// </summary>
    /// <remarks>
    /// <b>The one wall-clock number in this fixture that is not about a request, and it stays that
    /// way.</b> The accept loop ends by having its listener closed from under it, and this bounds
    /// how long the row that owned the server waits for that to happen. It cannot fail a row and it
    /// cannot end a request: <see cref="Task.Wait(TimeSpan)"/> returns <see langword="false"/> on
    /// expiry rather than throwing, so all an expiry does is let the row finish while a background
    /// loop is still unwinding - which is why five seconds is allowed to be short where
    /// <see cref="RequestTimeout"/> is not. Moving a number of this size inside the request path is
    /// the change <c>LocalAssetServerGuardTests</c> exists to refuse.
    /// </remarks>
    internal static readonly TimeSpan ShutdownPatience = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The directory every one of these servers binds its socket in.
    /// </summary>
    /// <remarks>
    /// Two letters, and the class remarks have the arithmetic: the platform caps a domain-socket
    /// path at 108 bytes and the temp root can already be 87 of them, so a longer name here is a
    /// name that stops the fixture starting on this project's own boxes.
    /// </remarks>
    private static readonly string SocketDirectory = Path.Combine(Path.GetTempPath(), "uds");

    private readonly Socket _listener;
    private readonly string _socketPath;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _accepting;
    private readonly ConcurrentBag<Task> _answering = [];
    private readonly string _root;

    private LocalAssetServer(Socket listener, string socketPath, string root)
    {
        _listener = listener;
        _socketPath = socketPath;
        _root = root;
        _accepting = Task.Run(() => AcceptAsync(_stopping.Token));
    }

    /// <summary>The origin this server answers on, ending in <c>/</c>.</summary>
    /// <remarks>
    /// One origin for every server rather than one per instance, because there is no port to vary:
    /// which server a request reaches is decided by the connect callback and the socket path, not by
    /// the authority. The name is RFC 2606's reserved <c>.invalid</c> so that it cannot resolve to
    /// anything on any network - see the class remarks for why that is the honest choice here rather
    /// than a loopback address this transport no longer uses.
    /// </remarks>
    internal static Uri Origin { get; } = new("http://samples.invalid/");

    /// <summary>How many requests have been answered — the row's own non-vacuity check.</summary>
    internal int Served => _served;

    /// <summary>The path this server's listening socket is bound to. It exists while it runs.</summary>
    /// <remarks>
    /// Exposed for the two guard rows that need a peer this fixture did not create - a silent one
    /// and an unanswerable one - and for the row that holds the path's length against the platform's
    /// cap. Nothing in a cold fetch needs it: <see cref="NewColdHandler"/> closes over it.
    /// </remarks>
    internal string SocketPath => _socketPath;

    /// <summary>
    /// The address family of the most recently accepted connection, or <see langword="null"/> if
    /// none has been accepted yet.
    /// </summary>
    /// <remarks>
    /// The guard's proof that the transport is still the one RE-894 chose, read off a connection
    /// this server really accepted rather than off a socket the guard built for itself. A listener
    /// bound to an IP endpoint cannot accept a <see cref="AddressFamily.Unix"/> connection, so this
    /// pins both ends at once. Ordered by the fetch for the same reason
    /// <see cref="AcceptedLimits"/> is: it is assigned before the response exists.
    /// </remarks>
    internal AddressFamily? AcceptedFamily { get; private set; }

    /// <summary>
    /// The wall-clock limits the most recently accepted connection carried, or
    /// <see langword="null"/> if none has been accepted yet.
    /// </summary>
    /// <remarks>
    /// Read by <c>LocalAssetServerGuardTests</c> off a server that has really answered a request,
    /// rather than off a <see cref="Socket"/> the guard built itself: what regresses is this
    /// class assigning one of them, and a guard that inspected its own socket would survive that
    /// unchanged.
    /// <para><b>Why this one needs no <see cref="LastAnswered"/> and
    /// <see cref="HalfClosed"/> does.</b> This is assigned BEFORE the response exists, so a caller
    /// holding a response is holding proof that the assignment already happened - the fetch itself
    /// is the ordering. <see cref="HalfClosed"/> is assigned AFTER the last body byte and has no
    /// such luck; its remarks carry its own argument rather than borrowing this one. Connections are
    /// answered concurrently, so on a server that has taken more than one this is whichever landed
    /// last - which is why the row that reads it makes exactly one request.</para>
    /// </remarks>
    internal (int Receive, int Send, LingerOption? Linger)? AcceptedLimits { get; private set; }

    /// <summary>
    /// Which half of the most recently answered connection was shut down before it was closed, or
    /// <see langword="null"/> if none was.
    /// </summary>
    /// <remarks>
    /// The guard's own check that the graceful shutdown in <see cref="AnswerAsync"/> is still there
    /// and still on the sending half. A deleted or misdirected <c>Shutdown</c> costs nothing on a
    /// quiet box and reappears as a reset on a loaded one, which is the shape of regression a green
    /// run cannot see - so what was actually done is recorded rather than left to be noticed.
    /// <para><b>Await <see cref="LastAnswered"/> before reading this. Nothing else orders it.</b>
    /// The assignment happens after the last body byte is on the wire, and a response carrying
    /// <c>Content-Length</c> completes on that byte - it waits for no FIN, and
    /// <c>Connection: close</c> does not make it wait either. So a fetch can return, and a row can
    /// read this, while the server's own continuation has not reached the assignment yet: the value
    /// is then <see langword="null"/> and the row reports a missing half-close that is present and
    /// correct. Measured (RE-548 review round): 3 nulls in ~2,180 reads on a quiet box, and
    /// <b>every single read</b> once any delay sits in that window - which is exactly what "the
    /// continuation waited for a pool thread" means on the box this fixture is about. That is this
    /// item's own defect with the sign flipped, so the ordering is a real
    /// <see cref="Task"/> to await and never a poll with a number in it.</para>
    /// </remarks>
    internal SocketShutdown? HalfClosed { get; private set; }

    /// <summary>
    /// The connection this server accepted most recently, as a task that completes when that
    /// connection has been answered and closed - or <see langword="null"/> if it has accepted none.
    /// </summary>
    /// <remarks>
    /// <para>The happens-before a row needs to read <see cref="HalfClosed"/>, and nothing else:
    /// awaiting a task publishes everything that task did before completing, so it is an ordering
    /// rather than a deadline and it cannot expire on a busy box.</para>
    /// <para><b>Published before the connection is served, not after.</b> This is a
    /// <see cref="TaskCompletionSource"/> stored while the accept loop still holds the connection
    /// to itself, so the assignment is strictly earlier than the first byte of any response - the
    /// same causal argument <see cref="AcceptedLimits"/> makes for itself, and the reason a row
    /// whose fetch has returned cannot read this as <see langword="null"/>. Published after the
    /// serving task had already started, it raced the response it exists to order: that is this
    /// item's own defect once more with the sign flipped, and it is measured (RE-548 review round
    /// 2) - it did not fire in 3,100 executions under load, and it failed the half-close row every
    /// time on a missing task rather than on the half-close once any delay sat between the two
    /// statements.</para>
    /// <para>Deliberately the LAST connection rather than all of them - a row may leave a peer
    /// connected on purpose (a silent one, to prove it costs only itself), and a property that
    /// waited for every connection would hang on exactly that row.</para>
    /// </remarks>
    internal Task? LastAnswered => Volatile.Read(ref _lastAnswered);

    private static int _sockets;

    private int _served;
    private Task? _lastAnswered;

    /// <summary>Starts a server over a directory.</summary>
    /// <param name="root">The directory to serve.</param>
    /// <returns>The running server.</returns>
    internal static LocalAssetServer Start(string root)
    {
        string socketPath = NextSocketPath();
        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

        try
        {
            listener.Bind(EndpointFor(socketPath));

            // The backlog TcpListener.Start() used before this transport, spelled the same way it
            // spelled it: the parameterless overload, which is the platform's own maximum rather
            // than a number chosen here. A shallow backlog would report a busy accept loop as a
            // refused connection, which is the class of failure this whole fixture is about.
            listener.Listen();
        }
        catch
        {
            listener.Dispose();
            throw;
        }

        return new LocalAssetServer(listener, socketPath, root);
    }

    /// <summary>
    /// The client one cold fetch is made on, carrying this fixture's only deadline.
    /// </summary>
    /// <remarks>
    /// <para>A factory rather than a shared client, and that is the row's meaning rather than
    /// tidiness: "from a cold cache" is a claim about a first-time visitor, so nothing a previous
    /// response carried - a connection, a cached entry, a cookie - may be what makes the next
    /// request succeed.</para>
    /// <para><b>The caller owns the handler, and only the caller.</b> <see cref="HttpClient"/>'s
    /// one-argument constructor would dispose it too, so this passes <c>disposeHandler: false</c>
    /// and there is exactly one owner rather than two disposals that happen to be idempotent. Why
    /// the handler is a separate factory at all: <see cref="NewColdHandler"/>.</para>
    /// <para><b>It is also what closes the third clock</b>, the one neither
    /// <see cref="RequestTimeout"/> nor <see cref="ShutdownPatience"/> names.
    /// <see cref="HttpClient"/> pools connections, so between two requests on one client a socket
    /// sits idle with a timer at each end - <c>PooledConnectionIdleTimeout</c> on the client's, and
    /// on a server that kept its connections open, one of its own. If the server's fires first the
    /// next request is written into a connection that is already gone, which arrives as a transport
    /// error on a test that never reached the service; that is 45 of the sibling lane's reds
    /// (RE-483). This fixture has no such socket to lose: a fresh pool per request, and every
    /// response carries <c>Connection: close</c>. Both halves are load-bearing, and
    /// <c>LocalAssetServerGuardTests</c> holds both.</para>
    /// </remarks>
    /// <param name="handler">The handler from <see cref="NewColdHandler"/>.</param>
    /// <returns>The client, to be disposed by the caller.</returns>
    internal static HttpClient NewColdClient(SocketsHttpHandler handler) =>
        new(handler, disposeHandler: false) { Timeout = RequestTimeout };

    /// <summary>
    /// The handler a cold fetch goes through: nothing kept between requests, nowhere else to follow,
    /// and one route out - this server's socket.
    /// </summary>
    /// <remarks>
    /// <para>Separate from <see cref="NewColdClient"/> so that each is disposed by its own
    /// <c>using</c> at the call site, which is what the two of them looked like before the deadline
    /// became a decision worth naming, and what CA2000 asks for rather than a handover it cannot
    /// see. The call site's <c>using</c> is the ONLY disposal of the handler - that is what
    /// <see cref="NewColdClient"/>'s <c>disposeHandler: false</c> is for. The first two flags are
    /// what make the coldness explicit instead of incidental: this server sets no cookie and answers
    /// no redirect, so a client that would follow either is a client whose result does not depend
    /// on the tree being complete.</para>
    /// <para><b>An instance member rather than a static one, because a handler built here can only
    /// reach this server.</b> <see cref="SocketsHttpHandler.ConnectCallback"/> replaces the whole
    /// of the handler's connect path - name resolution included - with the socket below, so the
    /// authority in the request URI decides nothing and the path this closes over decides
    /// everything. A fresh <see cref="Socket"/> per connection, handed to the
    /// <see cref="NetworkStream"/> that returns it, which is what disposes it: on the failure path
    /// there is no stream to do that, so the <c>catch</c> does.</para>
    /// <para><b>The third flag is what makes that callback the ONLY route out rather than nearly
    /// the only one.</b> A connect callback decides where the bytes go; it does not decide what the
    /// request line says. With <see cref="SocketsHttpHandler.UseProxy"/> left at its default the
    /// handler still resolves a proxy for the origin - from <see cref="SocketsHttpHandler.Proxy"/>,
    /// or with none set from <see cref="HttpClient.DefaultProxy"/>, which is built once per process
    /// out of <c>HTTP_PROXY</c> and its siblings - and where it finds one it hands the callback the
    /// PROXY's authority and writes the request in absolute form,
    /// <c>GET http://samples.invalid/a.json HTTP/1.1</c>. The callback dials this socket whatever
    /// authority it is handed, so the request still arrives here, where <c>RespondAsync</c> takes
    /// that whole URI as the path, finds nothing of the kind under its root, and answers 404: "the
    /// asset tree is incomplete", about a tree that is complete, on a box whose only fault is a
    /// proxy setting. Measured in RE-894's review with <c>HTTP_PROXY</c> set for the process and
    /// this flag absent: the cold-cache row that fetches every asset the gallery names and the
    /// transport guard row red on <c>NotFound</c>, while the other cold-cache row, which expects a
    /// 404, stayed green for the wrong reason; the whole assembly run the same way had exactly
    /// those two, the proxy row and the two "costs only itself" rows red, every one at a fetch's
    /// status - OK expected, <c>NotFound</c> returned. With the flag, every row green under the
    /// same variable. That is the shape this chain of items exists to stop producing - a fact about
    /// the machine reported as this lane's correctness - so <c>LocalAssetServerGuardTests</c> pins
    /// the flag by name and pins its consequence: a proxy set on this handler changes neither where
    /// a fetch goes nor what it asks for.</para>
    /// </remarks>
    /// <returns>The handler, to be disposed by the caller.</returns>
    internal SocketsHttpHandler NewColdHandler()
    {
        string socketPath = _socketPath;

        return new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectCallback = async (_, cancellationToken) =>
            {
                var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

                try
                {
                    await socket.ConnectAsync(EndpointFor(socketPath), cancellationToken)
                        .ConfigureAwait(false);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };
    }

    /// <summary>
    /// One request on a client that has never made another, and the whole of its body.
    /// </summary>
    /// <param name="path">The path to fetch, rooted.</param>
    /// <returns>The response and its body.</returns>
    internal async Task<(HttpResponseMessage Response, byte[] Body)> FetchColdAsync(string path)
    {
        using SocketsHttpHandler handler = NewColdHandler();
        using HttpClient client = NewColdClient(handler);

        HttpResponseMessage response = await client.GetAsync(new Uri(Origin, path)).ConfigureAwait(false);
        return (response, await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
    }

    /// <summary>The content type the samples container serves each asset kind as.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The media type.</returns>
    internal static string ContentTypeOf(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".json" => "application/json",
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            _ => "application/octet-stream",
        };

    /// <inheritdoc/>
    public void Dispose()
    {
        _stopping.Cancel();
        _listener.Dispose();
        // Two waits, two catches, deliberately: the accept loop ends by having its listener closed
        // from under it, and a connection still being answered ends by having its socket closed from
        // under it - both are exit paths rather than failures, but a fault carried by the first must
        // not stop the second from being observed at all.
        try
        {
            _accepting.Wait(ShutdownPatience);
        }
        catch (AggregateException)
        {
        }

        try
        {
            Task.WaitAll([.. _answering], ShutdownPatience);
        }
        catch (AggregateException)
        {
        }

        // Unlink, and it is not symmetrical across the two platforms this lane runs on: Windows
        // removes the entry when the listening socket closes, and Linux leaves it behind for the
        // process that bound it to delete. So this line does nothing on one of them and is the only
        // cleanup there is on the other - which is exactly the shape docs/DEVELOPMENT.md §6 asks
        // to be run on both legs rather than reasoned about on one.
        try
        {
            File.Delete(_socketPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A socket file this run cannot remove is not worth failing a green row over; the next
            // server that draws the same name deletes it in NextSocketPath below.
        }

        _stopping.Dispose();
    }

    /// <summary>The path the next server in this process binds, with any stale entry removed.</summary>
    /// <returns>An absolute path inside <see cref="SocketDirectory"/>.</returns>
    /// <remarks>
    /// The process id keeps concurrent <c>dotnet test</c> runs on one machine apart - the co-tenancy
    /// budget in the class remarks is eight of them - and the counter keeps concurrent rows in one
    /// run apart, the same division <see cref="ScratchDirectory"/> makes for directories. Both are
    /// spelled as short as they can be said; the class remarks have why.
    /// <para>Anything already at the name is a leftover from a dead process that once had this id: a
    /// live process id is unique, and only the owner of a bound socket holds its name. Binding onto
    /// an existing entry is <see cref="SocketError.AddressAlreadyInUse"/> on both platforms, so this
    /// is what stops a Linux run inheriting a crashed run's path.</para>
    /// </remarks>
    private static string NextSocketPath()
    {
        Directory.CreateDirectory(SocketDirectory);

        string path = Path.Combine(
            SocketDirectory,
            string.Create(
                CultureInfo.InvariantCulture,
                $"rs{Environment.ProcessId}-{Interlocked.Increment(ref _sockets)}"));

        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return path;
    }

    /// <summary>The endpoint for a socket path, or a failure that says why there is none.</summary>
    /// <param name="path">The socket path.</param>
    /// <returns>The endpoint.</returns>
    /// <remarks>
    /// The platform's 108-byte cap arrives as an <see cref="ArgumentOutOfRangeException"/> naming a
    /// parameter, which in a fetch reads as a bug in this fixture rather than as what it is: a temp
    /// directory too deep to hold a domain socket. So it is re-thrown with the arithmetic and the
    /// one thing the reader can do about it.
    /// </remarks>
    private static UnixDomainSocketEndPoint EndpointFor(string path)
    {
        try
        {
            return new UnixDomainSocketEndPoint(path);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new InvalidOperationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"This suite serves its cold-cache rows over a Unix domain socket, and the "
                    + $"platform caps such a path at 108 bytes. '{path}' is {path.Length} "
                    + $"characters, of which {Path.GetTempPath().Length} are the temp directory "
                    + $"this machine reports. Point TMP at a shorter directory and run again."),
                exception);
        }
    }

    private async Task AcceptAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Socket peer;
            try
            {
                peer = await _listener.AcceptAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            // One task per connection, rather than answering them one at a time in this loop. Two
            // things used to be able to end a row from here, and both of them are the row's own
            // next request paying for a connection that is not it. First, nothing bounds the read
            // of a request - deliberately, RequestTimeout has why - so a peer that connected and
            // then said nothing held this loop for as long as it liked, and every later fetch sat
            // unaccepted in the backlog until the client's deadline. Second, an exception
            // AnswerAsync did not expect left through this loop and ENDED it, so one bad connection
            // retired the server for the remaining eighteen fetches of a row that had already
            // passed seventeen. A task boundary settles both: a connection can now only cost
            // itself.
            //
            // The task a row awaits is published BEFORE this connection is served, never after. A
            // fetch cannot return until this server has written a response, and nothing is written
            // until the serving task runs, so an assignment made here is strictly earlier than
            // anything a row can observe - the same causal argument AcceptedLimits makes for
            // itself. Made after the work had started it raced the response instead of ordering it,
            // and a row then failed on the missing task rather than on the half-close it exists to
            // assert. A TaskCompletionSource rather than the serving task, which does not exist yet
            // here and which ServeAsync cannot name from inside itself; its continuations run
            // asynchronously so that awaiting this cannot resume a row on a connection's thread.
            // Volatile because this write and the read in LastAnswered are on different threads with
            // no await between them to order the reference itself - unlike everything the connection
            // DID, which awaiting the task publishes.
            var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            Volatile.Write(ref _lastAnswered, answered.Task);

            var answering = Task.Run(
                async () =>
                {
                    try
                    {
                        await ServeAsync(peer, cancellationToken).ConfigureAwait(false);
                    }
                    finally
                    {
                        // Completed after ServeAsync's task is, so after AnswerAsync's finally has
                        // assigned HalfClosed and the using has closed the socket: awaiting it
                        // publishes both. In a finally rather than after the await so a connection
                        // that faulted still releases the row - the fault itself stays on the task
                        // Dispose waits for.
                        answered.SetResult();
                    }
                },
                CancellationToken.None);

            _answering.Add(answering);
        }
    }

    /// <summary>Answers one connection and closes it.</summary>
    /// <param name="peer">The accepted connection. Owned by this method.</param>
    /// <param name="cancellationToken">Cancelled when the server is disposed.</param>
    /// <returns>A task that completes when the connection is done with.</returns>
    private async Task ServeAsync(Socket peer, CancellationToken cancellationToken)
    {
        using (peer)
        {
            // Snapshot before answering: these are the framework's own defaults, because this
            // class deliberately assigns none of them. RequestTimeout has why. The family goes with
            // them because it is the property the transport change has to keep, and this is the one
            // place a row can read it off a connection rather than off a socket of its own.
            AcceptedFamily = peer.AddressFamily;
            AcceptedLimits = (peer.ReceiveTimeout, peer.SendTimeout, peer.LingerState);

            try
            {
                await AnswerAsync(peer, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
            {
                // A client that hung up mid-response, and the three shapes a socket takes when the
                // server is disposed from under it, are not this server's problem to report.
            }
        }
    }

    private async Task AnswerAsync(Socket peer, CancellationToken cancellationToken)
    {
        using var stream = new NetworkStream(peer, ownsSocket: false);

        try
        {
            await RespondAsync(stream, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // FIN before the close, on every one of the three ways out above.
            //
            // ServeAsync's `using` closes this socket the instant this method returns - and a close
            // is only graceful if there is nothing left unread. Anything at all in the receive
            // buffer turns it into a reset, which the peer meets as "An existing connection was
            // forcibly closed by the remote host" while it is reading a response the server had
            // already written. That is the message a whole-solution run produced 160 seconds into a
            // row here (RequestTimeout has the measurement), and shutting the sending half down
            // first is what makes the response's own end-of-stream arrive ahead of the close rather
            // than racing it.
            //
            // The stream does not own the socket, so that ordering is ServeAsync's `using` and not
            // this one: a NetworkStream that owned it would close it here, before this finally has
            // run, which is the race this block exists to remove.
            try
            {
                const SocketShutdown sendingHalf = SocketShutdown.Send;

                peer.Shutdown(sendingHalf);
                HalfClosed = sendingHalf;
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                // A peer that is already gone cannot be told about it politely.
            }
        }
    }

    private async Task RespondAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);

        string? requestLine = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (requestLine is null)
        {
            return;
        }

        // Drain the headers. Not parsed: this server exists to answer a plain GET, and a request
        // whose headers changed the answer would be a cache the row is meant to be doing without.
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { Length: > 0 })
        {
        }

        string[] parts = requestLine.Split(' ');
        if (parts.Length < 2 || !string.Equals(parts[0], "GET", StringComparison.Ordinal))
        {
            await WriteAsync(stream, 405, "text/plain", [], cancellationToken).ConfigureAwait(false);
            return;
        }

        string path = Uri.UnescapeDataString(parts[1].Split('?')[0]).TrimStart('/');
        string file = Path.GetFullPath(Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar)));

        // The traversal guard the real container gets for free from blob naming. Cheap here, and a
        // row that could read outside its own tree would be asserting nothing about the tree.
        if (!file.StartsWith(Path.GetFullPath(_root) + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || !File.Exists(file))
        {
            await WriteAsync(stream, 404, "text/plain", [], cancellationToken).ConfigureAwait(false);
            return;
        }

        Interlocked.Increment(ref _served);
        await WriteAsync(
            stream,
            200,
            ContentTypeOf(file),
            await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The reason phrase for the three statuses this server answers with.</summary>
    private static string Reason(int status) => status switch
    {
        200 => " OK",
        404 => " Not Found",
        _ => " Method Not Allowed",
    };

    private static async Task WriteAsync(
        Stream stream,
        int status,
        string contentType,
        byte[] body,
        CancellationToken cancellationToken)
    {
        // Concatenated rather than interpolated: an interpolated-string handler needs one literal,
        // and the two numbers here have to be formatted invariantly whatever the host's culture.
        string head =
            "HTTP/1.1 " + status.ToString(CultureInfo.InvariantCulture) + Reason(status) + "\r\n"
            + "Content-Type: " + contentType + "\r\n"
            + "Content-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n"
            + "Cache-Control: " + CacheControl + "\r\n"
            + "Connection: close\r\n\r\n";

        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
