using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Rendlio.Playground.Worker;

/// <summary>
/// The worker's own switches, read from configuration at startup and validated there.
/// </summary>
/// <remarks>
/// <para>Every configurable name is in the <c>PLAY_*</c> namespace: <c>RENDLIO_*</c> is the
/// engine's family (FS-00 §2, FS-10 §7) and this lane's operational flags are ops-internal
/// (apps/README.md, "The <c>PLAY_*</c> environment namespace"). None of them is a secret, and none
/// may become one — storage access is managed identity, never a key in a setting.</para>
/// <para>Read once at boot rather than per message: a malformed value should fail the revision
/// rather than the first job it touches, and none of these can change while a replica lives. The
/// FS-16 §3.1 kill switch is the opposite kind and is not here — it is a request-time read in the
/// API (<c>PLAY_ENABLED</c>), and FS-16 gives the worker no equivalent.</para>
/// </remarks>
internal sealed class WorkerSettings
{
    /// <summary>The <c>convert</c> binary. FS-16 §5 step 3; default <c>rendlio</c> on <c>PATH</c>.</summary>
    /// <remarks>
    /// Split from <see cref="DiagnoseCliKey"/> for the progressive swap of CONFORMANCE.md §5:
    /// diagnose needs parsing and reporting only, so it goes real months before convert does, and
    /// the image points the two variables at different binaries for the duration. No worker code
    /// changes — that is the whole point of reading them.
    /// </remarks>
    internal const string ConvertCliKey = "PLAY_CLI_CONVERT";

    /// <summary>The <c>diagnose</c> binary. FS-16 §5 step 3; default <c>rendlio</c> on <c>PATH</c>.</summary>
    internal const string DiagnoseCliKey = "PLAY_CLI_DIAGNOSE";

    /// <summary>
    /// The FS-16 §4 poison threshold: <c>dequeueCount &gt; this</c> is poison. Default 3.
    /// </summary>
    /// <remarks>
    /// A setting rather than a constant because FS-16 OPEN-5 has not settled between 3 and 5. The
    /// FS text says 3, so 3 is what ships; the day OPEN-5 answers 5, it is a revision setting and
    /// not a release.
    /// </remarks>
    internal const string PoisonDequeuesKey = "PLAY_POISON_DEQUEUES";

    /// <summary>
    /// The FS-16 §5 step 3 hard kill, in seconds. Default 90.
    /// </summary>
    /// <remarks>
    /// Configurable for one reason only, and it is a test one: the backstop is proven by making the
    /// child outlive it (<c>PLAY_STUB_SLEEP_MS</c> greater than the kill), and a suite that had to
    /// wait 90 s to assert one branch would not be run. Ops has no reason to move it — the value is
    /// bounded above by <see cref="VisibilityTimeout"/>, and <see cref="Read"/> refuses a
    /// configuration that inverts them.
    /// </remarks>
    internal const string HardKillSecondsKey = "PLAY_HARD_KILL_SECONDS";

    /// <summary>The queue the worker consumes. FS-16 §4; default <c>conversions</c>.</summary>
    internal const string ConversionsQueueKey = "PLAY_CONVERSIONS_QUEUE";

    /// <summary>
    /// Where per-job working directories are created. FS-16 §5 step 2 names <c>/tmp/{jobId}</c>,
    /// and the container mounts <c>/tmp</c> as a 512 MiB tmpfs.
    /// </summary>
    /// <remarks>
    /// A setting so the suite can point it at a scratch directory: <c>readOnlyRootFilesystem: true</c>
    /// means the deployed worker has exactly one writable path and a test host has a different one.
    /// Ops leaves it unset and gets the FS-16 path.
    /// </remarks>
    internal const string WorkRootKey = "PLAY_WORK_ROOT";

    /// <summary>The binary name FS-10 §1 gives the CLI, and the default of both CLI settings.</summary>
    internal const string DefaultCli = "rendlio";

    /// <summary>The FS-16 §4 default queue name. No product prefix — the name is the contract.</summary>
    internal const string DefaultConversionsQueue = "conversions";

    /// <summary>The FS-16 §5 step 2 tmpfs mount.</summary>
    internal const string DefaultWorkRoot = "/tmp";

    /// <summary>The FS-16 §4 default poison threshold (OPEN-5 candidate: 5).</summary>
    internal const int DefaultPoisonDequeues = 3;

    /// <summary>The FS-16 §5 step 3 hard kill.</summary>
    internal static readonly TimeSpan DefaultHardKill = TimeSpan.FromSeconds(90);

    /// <summary>
    /// The FS-16 §4 queue visibility timeout: "Visibility timeout 120 s (&gt; 90 s worker hard kill)".
    /// </summary>
    /// <remarks>
    /// <para>Not configurable. The parenthetical is the whole reason for the number — a visibility
    /// timeout at or below the hard kill would let a message reappear while its own child process is
    /// still running, so two replicas would convert one job and race on its <c>status.json</c>. That
    /// invariant is worth more than the flexibility, so the value is a constant and <see cref="Read"/>
    /// enforces the inequality against whatever <see cref="HardKillSecondsKey"/> was set to.</para>
    /// <para>Consumed by the queue adapter (B2-04b) when it calls <c>ReceiveMessage</c>; it lives here
    /// rather than in the adapter because it is a contract value, not a client detail.</para>
    /// </remarks>
    internal static readonly TimeSpan VisibilityTimeout = TimeSpan.FromSeconds(120);

    /// <summary>Creates the settings directly. Production goes through <see cref="Read"/>.</summary>
    /// <remarks>
    /// Internal rather than private so the suite can vary <paramref name="cliTimeout"/>, which
    /// deliberately has no configuration key: see <see cref="CliTimeout"/>.
    /// </remarks>
    /// <param name="convertCli">The <c>convert</c> binary.</param>
    /// <param name="diagnoseCli">The <c>diagnose</c> binary.</param>
    /// <param name="conversionsQueue">The queue to consume.</param>
    /// <param name="workRoot">Where per-job directories are created.</param>
    /// <param name="poisonDequeues">The FS-16 §4 poison threshold.</param>
    /// <param name="hardKill">The FS-16 §5 step 3 backstop.</param>
    /// <param name="cliTimeout">The CLI's own <c>--timeout</c>; the FS-16 value when omitted.</param>
    internal WorkerSettings(
        string convertCli,
        string diagnoseCli,
        string conversionsQueue,
        string workRoot,
        int poisonDequeues,
        TimeSpan hardKill,
        TimeSpan? cliTimeout = null)
    {
        ConvertCli = convertCli;
        DiagnoseCli = diagnoseCli;
        ConversionsQueue = conversionsQueue;
        WorkRoot = workRoot;
        PoisonDequeues = poisonDequeues;
        HardKill = hardKill;
        CliTimeout = cliTimeout ?? Cli.CliInvocation.DefaultTimeout;
    }

    /// <summary>The binary run for <c>mode: "convert"</c>.</summary>
    internal string ConvertCli { get; }

    /// <summary>The binary run for <c>mode: "diagnose"</c>.</summary>
    internal string DiagnoseCli { get; }

    /// <summary>The queue the consumer reads.</summary>
    internal string ConversionsQueue { get; }

    /// <summary>The parent of every per-job working directory.</summary>
    internal string WorkRoot { get; }

    /// <summary>A message is poison once its <c>dequeueCount</c> exceeds this (FS-16 §4).</summary>
    internal int PoisonDequeues { get; }

    /// <summary>How long a child process may live before the worker kills it (FS-16 §5 step 3).</summary>
    internal TimeSpan HardKill { get; }

    /// <summary>
    /// The value passed as the CLI's own <c>--timeout</c>. 60 s, per the FS-16 §5 invocation line.
    /// </summary>
    /// <remarks>
    /// <b>Deliberately not a configuration key.</b> The invocation line is frozen (CONFORMANCE.md §1
    /// row C1), so no environment variable may move it — an ops-settable <c>--timeout</c> is exactly
    /// the drift the conformance suite exists to prevent. It is a settings property only so the suite
    /// can build the C1-with-<c>--timeout 1</c> shape that CONFORMANCE.md row T9 already defines, and
    /// thereby exercise the FS-16 §5 step 4 <c>W8109</c> discriminator in under two seconds instead of
    /// over sixty.
    /// </remarks>
    internal TimeSpan CliTimeout { get; }

    /// <summary>Reads and validates the startup settings.</summary>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The validated settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A configured value is malformed.</exception>
    internal static WorkerSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        TimeSpan hardKill = ReadHardKill(configuration[HardKillSecondsKey]);

        // FS-16 §4's parenthetical, enforced rather than trusted. See VisibilityTimeout.
        if (hardKill >= VisibilityTimeout)
        {
            throw Malformed(
                HardKillSecondsKey,
                configuration[HardKillSecondsKey],
                "the hard kill must be strictly below the FS-16 §4 visibility timeout of "
                + Seconds(VisibilityTimeout)
                + " s, or a message reappears while its own child is still running");
        }

        return new WorkerSettings(
            ReadNonEmpty(configuration[ConvertCliKey], DefaultCli),
            ReadNonEmpty(configuration[DiagnoseCliKey], DefaultCli),
            ReadNonEmpty(configuration[ConversionsQueueKey], DefaultConversionsQueue),
            ReadNonEmpty(configuration[WorkRootKey], DefaultWorkRoot),
            ReadPoisonDequeues(configuration[PoisonDequeuesKey]),
            hardKill);
    }

    private static string ReadNonEmpty(string? configured, string fallback) =>
        string.IsNullOrWhiteSpace(configured) ? fallback : configured.Trim();

    private static int ReadPoisonDequeues(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return DefaultPoisonDequeues;
        }

        if (!int.TryParse(configured.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int dequeues)
            || dequeues < 1)
        {
            throw Malformed(PoisonDequeuesKey, configured, "expected a whole number of attempts, at least 1");
        }

        return dequeues;
    }

    private static TimeSpan ReadHardKill(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return DefaultHardKill;
        }

        if (!int.TryParse(configured.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
            || seconds < 1)
        {
            throw Malformed(HardKillSecondsKey, configured, "expected a whole number of seconds, at least 1");
        }

        return TimeSpan.FromSeconds(seconds);
    }

    private static string Seconds(TimeSpan value) =>
        value.TotalSeconds.ToString(CultureInfo.InvariantCulture);

    private static InvalidOperationException Malformed(string key, string? configured, string why) =>
        new($"{key}={configured ?? "<unset>"} is not usable: {why}.");
}
