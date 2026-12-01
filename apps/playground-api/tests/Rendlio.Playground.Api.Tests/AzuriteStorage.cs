using System.Net.Sockets;
using Azure;
using Azure.Storage.Blobs;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Testing;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The storage emulator the FS-16 §6 read tests run against, and the one decision about it: when a
/// missing emulator is a skip and when it is a failure.
/// </summary>
/// <remarks>
/// <para><b>Why the reads are tested against a real emulator at all.</b> Everything else in this
/// suite drives <see cref="IJobStore"/> through a dictionary, which pins the resolution but says
/// nothing about the half <see cref="BlobJobStore"/> owns: that a missing blob is
/// <see langword="null"/> and a missing container is not, that a 404's <c>x-ms-error-code</c> is
/// what tells those two apart, and that the pinned service version is one an emulator answers on at
/// all. Those are statements about Azure Blob Storage's wire behaviour, and the only honest way to
/// make them is to ask a blob service.</para>
/// <para><b>Why a skip here at all.</b> The converter worker's <c>AzuriteFixture</c> fails loudly
/// and never skips, and its argument is right: a storage test that quietly does not run reports on
/// nothing. The difference is what a hard failure would cost on THIS lane. `apps/**` is the one tree whose diffs must go through
/// <c>tools/linux-gate/linux-gate.ps1 apps</c> before they are handed on (CONTRIBUTING.md,
/// "Platform-sensitivity gate"), and that container runs no emulator — so a hard failure would
/// paint every future playground and conformance work item's mandatory gate red for a reason none
/// of them caused, and a permanently red gate is one nobody reads.</para>
/// <para><b>So the skip is bounded to exactly the place it costs nothing.</b> Under
/// <c>GITHUB_ACTIONS</c> — where <c>apps-ci.yml</c>'s <c>playground</c> job runs Azurite as a
/// service container — <see cref="SkipReason"/> is always <see langword="null"/>, so an emulator
/// that failed to start is a red suite and never a green one with holes in it.
/// <see cref="AzuriteGuardTests"/> is what holds that property, and it is not itself skippable.
/// </para>
/// </remarks>
internal static class AzuriteStorage
{
    /// <summary>
    /// Points the suite at an emulator that is not on Azurite's default ports.
    /// </summary>
    /// <remarks>
    /// Deliberately outside the <c>PLAY_*</c> namespace, which is the service's own and is held to
    /// the README by <see cref="LaneDocumentationTests"/>: this is a property of the machine the
    /// tests run on, not a switch the deployed service reads. Same reasoning, and the same shape,
    /// as the conformance suite's <c>CLI_UNDER_TEST</c> and this suite's own
    /// <c>PLAYGROUND_API_TEST_ENV_PROBE</c>.
    /// </remarks>
    internal const string OverrideVariable = "PLAYGROUND_API_TEST_STORAGE";

    /// <summary>Azurite's own well-known development connection token. Not a secret, and not a key.</summary>
    internal const string DevelopmentConnection = "UseDevelopmentStorage=true";

    /// <summary>
    /// The variable the GitHub Actions runtime sets, which is all this suite asks of it: "a runner
    /// is running us", so a missing emulator is a failure and not a skip. It is <em>not</em> the
    /// locked-restore switch — that is <c>RENDLIO_LOCKED_RESTORE</c>, which the workflows declare
    /// and <c>Directory.Build.props</c> conditions on. Locked mode stopped keying on this one
    /// precisely because the runtime sets it inside Dependabot's updater container too, where a
    /// bump's restore has to be free to regenerate the lock files it just invalidated (RE-1288).
    /// </summary>
    internal const string CiVariable = "GITHUB_ACTIONS";

    /// <summary>What a skipped storage test says, including the command that unskips it.</summary>
    internal const string Unavailable =
        "no blob emulator answered, so the FS-16 §6 read tests have nothing to read. They are NOT"
        + " skipped in CI — apps-ci.yml's playground job runs Azurite as a service container and"
        + " AzuriteGuardTests fails if this reason is ever produced there. To run them here:\n"
        + "    azurite-blob --silent --location ./artifacts/azurite\n"
        + "  or, with Docker:\n"
        + "    docker run --rm -p 10000-10002:10000-10002 mcr.microsoft.com/azure-storage/azurite:3.34.0\n"
        + "  or point " + OverrideVariable + " at an emulator that is already running.";

    private static readonly Lazy<bool> Probe = new(Reach, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// How long <see cref="Reach"/> waits for a blob service to answer before it reports the
    /// emulator as absent and every storage row in this assembly skips.
    /// </summary>
    /// <remarks>
    /// <para><b>Measured, on this assembly, twice over.</b> The twenty seconds this replaces was
    /// nobody's decision. On a whole-solution <c>dotnet test apps/apps.sln</c> — six other test
    /// assemblies running beside this one, several of them against the same emulator — it lapsed and
    /// <b>sixteen</b> FS-16 §6 read rows reported <c>NotExecuted</c> while the emulator was up and
    /// answering: <c>ServiceEmulator</c>'s wider probe, on a longer clock, succeeded in the
    /// same process minutes later and all thirty-seven §13 rows ran. A first request against a cold
    /// emulator was separately clocked at seven seconds on an idle box, so twenty is not the margin
    /// it looks like.</para>
    /// <para><b>What a longer deadline does not cost.</b> RE-540 took this decision for the worker
    /// lane and the argument transfers whole (<c>AzuriteFixture.ProbeDeadline</c>): the common
    /// failure — no emulator at all — never reaches this clock, because nothing is listening, the
    /// connection is refused, and the SDK gives up on its own retry policy in seconds. The only case
    /// a deadline decides is the one where something ACCEPTS the connection and then never answers,
    /// which is pathological rather than what a developer hits. So the number is chosen against the
    /// load, not against the failure — and it is paid at most once, because the answer is a
    /// <see cref="Lazy{T}"/> asked once for the process.</para>
    /// <para><b>That last property is why the old number was worse than its size suggests.</b> One
    /// unlucky twenty-second window did not cost twenty seconds: it disabled every storage row for
    /// the rest of the process, and the run still exited 0.</para>
    /// </remarks>
    internal static readonly TimeSpan ProbeDeadline = TimeSpan.FromMinutes(5);

    /// <summary>The connection this suite would use — the override, or Azurite's default.</summary>
    internal static string ConnectionString { get; } =
        Environment.GetEnvironmentVariable(OverrideVariable) is { Length: > 0 } configured
            ? configured
            : DevelopmentConnection;

    /// <summary>Whether this process is one of <c>apps-ci.yml</c>'s runs.</summary>
    internal static bool RunsInCi =>
        string.Equals(Environment.GetEnvironmentVariable(CiVariable), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a blob service answered, asked once for the life of the process.</summary>
    internal static bool IsReachable => Probe.Value;

    /// <summary>
    /// Why a storage test should not run, or <see langword="null"/> when it must.
    /// </summary>
    /// <remarks>
    /// Read at discovery by <see cref="AzuriteFactAttribute"/>, which is the only place xUnit v2
    /// lets a skip reason be computed — the same mechanism, for the same reason, as the conformance
    /// suite's <c>StubOnlyFactAttribute</c>.
    /// </remarks>
    /// <remarks>
    /// <see cref="RunsInCi"/> is read FIRST so the short circuit skips the probe entirely there: in
    /// CI the answer cannot depend on it, and evaluating it would spend up to
    /// <see cref="ProbeDeadline"/> of discovery on a question with no bearing on the outcome — an
    /// ordering that matters more now that the deadline is five minutes rather than twenty seconds.
    /// <see cref="AzuriteGuardTests"/> pins
    /// this against <see cref="SkipReasonFor"/> so the two spellings of the rule cannot drift.
    /// </remarks>
    internal static string? SkipReason => RunsInCi || IsReachable ? null : Unavailable;

    /// <summary>The skip decision, as a function of its two inputs.</summary>
    /// <param name="reachable">Whether a blob service answered.</param>
    /// <param name="runsInCi">Whether this is one of <c>apps-ci.yml</c>'s runs.</param>
    /// <returns>Why the test should not run, or <see langword="null"/> when it must.</returns>
    /// <remarks>
    /// Separated from <see cref="SkipReason"/> so <see cref="AzuriteGuardTests"/> can pin "CI never
    /// skips" without mutating a process-global environment variable that xUnit's parallel classes
    /// would race on — which would make the guard less trustworthy than the thing it guards.
    /// </remarks>
    internal static string? SkipReasonFor(bool reachable, bool runsInCi) =>
        reachable || runsInCi ? null : Unavailable;

    /// <summary>
    /// A blob service client on the emulator, at the API version the production store speaks.
    /// </summary>
    /// <remarks>
    /// <para><see cref="BlobJobStore.ServiceVersion"/> rather than a version of the suite's own: the
    /// SDK default is ahead of every released Azurite, so a client built without it 400s — and a
    /// fixture pinning its own would be reading over a protocol the production store does not
    /// speak.</para>
    /// <para><b>The connection is a shared key, and the production one is a managed identity.</b>
    /// That difference is deliberate and is the whole of what these tests do not cover: reaching
    /// Azurite as a token holder means OAuth mode, which it serves over HTTPS against a bearer
    /// token carrying <c>oid</c> and <c>tid</c>. <see cref="BlobJobStore"/> never sees a credential
    /// — it takes an already-authenticated client — so what is under test here is the blob
    /// semantics, which are the same either way, and the credential is proved by the staging leg
    /// (B2-18/B2-20) along with the signature.</para>
    /// </remarks>
    /// <returns>The client. One for the process — the SDK's clients are thread-safe, and a second
    /// one would only be a second connection pool against the same emulator.</returns>
    internal static BlobServiceClient Service() => Client.Value;

    private static readonly Lazy<BlobServiceClient> Client = new(
        Build,
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The one client, with the policy that names a lost container engine on it.</summary>
    /// <remarks>
    /// <para><b>The failure shape the skip decision above cannot reach.</b> <see cref="SkipReason"/>
    /// is computed once, at discovery, and it was right at the time: an emulator answered, so the
    /// storage rows ran. Measured on a box whose container engine then died mid-run, that is exactly
    /// how this lane loses rows — the emulator's published port goes away underneath tests that
    /// already started, they fail their assertions, and nothing on the stack is a fixture. The
    /// policy is what puts the engine's own state on that red.</para>
    /// <para>Nothing about the skip rule changes, deliberately: <see cref="SkipReasonFor"/> stays a
    /// function of its two inputs and <c>AzuriteGuardTests</c> keeps pinning it in the shape it
    /// already does. An engine that was absent from the start is what that message is already about,
    /// and this is about one that was not.</para>
    /// </remarks>
    /// <returns>The client.</returns>
    private static BlobServiceClient Build()
    {
        var options = new BlobClientOptions(BlobJobStore.ServiceVersion);
        ContainerEnginePolicy.AddTo(options);
        return new BlobServiceClient(ConnectionString, options);
    }

    private static bool Reach()
    {
        // Latches whether the container engine was answering when this suite reached storage.
        // Without a baseline, an engine that goes away mid-run cannot be told from one that was
        // never there, and this lane's emulator is normally a container.
        ContainerEngine.Observe();

        using var timeout = new CancellationTokenSource(ProbeDeadline);

        try
        {
            // Sync-over-async, at discovery: xUnit v2 computes a skip reason in an attribute
            // constructor, and there is no asynchronous seam there. Discovery carries no
            // synchronisation context, so this cannot deadlock, and the Lazy makes it one probe for
            // the whole process rather than one per test.
            Service().GetPropertiesAsync(timeout.Token).GetAwaiter().GetResult();
            return true;
        }
        catch (Exception failure) when (failure
            is RequestFailedException
            or OperationCanceledException
            or AggregateException
            or HttpRequestException
            or SocketException
            or IOException)
        {
            // A malformed override is deliberately NOT caught: a developer who mistyped
            // PLAYGROUND_API_TEST_STORAGE wants to hear about it, not to watch the storage tests
            // quietly disappear.
            return false;
        }
    }
}

/// <summary>
/// A <see cref="FactAttribute"/> that skips its test when no blob emulator answered — never in CI.
/// </summary>
/// <remarks>
/// The reason is computed in the constructor, which runs at discovery: <c>FactAttribute.Skip</c> is
/// a settable property and xUnit v2 offers no other seam. No new package — <c>xunit</c> 2.9.3 is
/// what the root <c>Directory.Packages.props</c> pins, and a skippable-fact package would be an
/// M1-queue item first (apps/README.md, "Dependencies").
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class AzuriteFactAttribute : FactAttribute
{
    /// <summary>Initialises the attribute, reading the probe once for the process.</summary>
    public AzuriteFactAttribute()
    {
        Skip = AzuriteStorage.SkipReason;
    }
}
