using System.Buffers;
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

    /// <summary>The queue FS-16 §5 step 8 enqueues on. FS-16 §7; default <c>emails</c>.</summary>
    /// <remarks>
    /// A setting for the same reason <see cref="ConversionsQueueKey"/> is one and not a constant: the
    /// adapter (B2-04b) needs a name from somewhere, and a queue name is the kind of thing an ops
    /// rename should not require a release for. The <em>message shape</em> is the contract, not the
    /// queue's name — see <see cref="Outputs.EmailMessage"/>.
    /// </remarks>
    internal const string EmailsQueueKey = "PLAY_EMAILS_QUEUE";

    /// <summary>
    /// The FS-16 §5 step 5 <c>--pages</c> selection. Default <c>1-3</c>.
    /// </summary>
    /// <remarks>
    /// A setting because FS-16 OPEN-2 has not settled the thumbnail count. The FS text says <c>1-3</c>,
    /// so <c>1-3</c> ships; the day OPEN-2 answers differently it is a revision setting and not a
    /// release. Validated by <see cref="Read"/> so a malformed value fails the revision rather than
    /// turning every thumbnail run into an FS-10 exit 3 — and validated more strictly than FS-10 §2's
    /// grammar, because the count is consumed as a range rather than as a set. See
    /// <see cref="ReadThumbnailPages"/>.
    /// </remarks>
    internal const string ThumbnailPagesKey = "PLAY_THUMB_PAGES";

    /// <summary>The FS-16 §5 step 5 <c>--dpi</c>. Default 96; FS-10 §2 allows 96…600.</summary>
    /// <remarks>Same FS-16 OPEN-2 reason as <see cref="ThumbnailPagesKey"/>.</remarks>
    internal const string ThumbnailDpiKey = "PLAY_THUMB_DPI";

    /// <summary>
    /// Whether the FS-16 §3.1 corpus copy is performed at all. Default <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// <b>B2-OPEN-1 is open</b>: §3.1 fixes the container name and the path but not which storage
    /// account hosts it, which component copies, or whether failed conversions are copied. The
    /// proposed default while it is open — "worker copies after terminal status, playground account,
    /// successes only" — is what is implemented, and this flag is what keeps it inert until the
    /// container exists. Off means nothing here can write to a store that accumulates indefinitely,
    /// which is the safe direction for the one FS-16 store that is never wiped.
    /// </remarks>
    internal const string CorpusInboxEnabledKey = "PLAY_CORPUS_INBOX_ENABLED";

    /// <summary>
    /// Whether a <em>failed</em> conversion's workbook is also copied to the corpus inbox. Default
    /// <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// The other half of B2-OPEN-1, and the half its own text calls "arguably the most valuable ones".
    /// The proposed default is successes only, so that is what ships — as a flag, so the decision C1
    /// (the corpus owner) returns is a configuration flip rather than a code change.
    /// </remarks>
    internal const string CorpusCopyFailedKey = "PLAY_CORPUS_COPY_FAILED";

    /// <summary>
    /// The storage account holding the FS-16 §4 queue and the §6 containers, reached with the app's
    /// managed identity.
    /// </summary>
    /// <remarks>
    /// The same spelling the API reads, because it is the same account. See
    /// <see cref="StorageAccount"/> for why it is a name and never a connection string.
    /// </remarks>
    internal const string StorageAccountKey = "PLAY_STORAGE_ACCOUNT";

    /// <summary>The developer loop's emulator connection string.</summary>
    internal const string StorageEmulatorKey = "PLAY_STORAGE_EMULATOR";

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

    /// <summary>The FS-16 §7 default queue name. Same rule: no prefix.</summary>
    internal const string DefaultEmailsQueue = "emails";

    /// <summary>The FS-16 §5 step 5 <c>--pages</c> value (OPEN-2 candidate: fewer, or more).</summary>
    internal const string DefaultThumbnailPages = "1-3";

    /// <summary>The FS-16 §5 step 5 <c>--dpi</c> value (OPEN-2 candidate: higher).</summary>
    internal const int DefaultThumbnailDpi = 96;

    /// <summary>The lowest <c>--dpi</c> FS-10 §2 accepts.</summary>
    internal const int MinimumDpi = 96;

    /// <summary>The highest <c>--dpi</c> FS-10 §2 accepts.</summary>
    internal const int MaximumDpi = 600;

    /// <summary>The FS-16 §5 step 2 tmpfs mount.</summary>
    internal const string DefaultWorkRoot = "/tmp";

    /// <summary>
    /// The one account name an emulator connection string may carry. Azurite's, and a well-known
    /// value rather than a credential.
    /// </summary>
    internal const string EmulatorAccountName = "devstoreaccount1";

    /// <summary>The shortest legal storage account name.</summary>
    internal const int AccountNameMinLength = 3;

    /// <summary>The longest legal storage account name.</summary>
    /// <remarks>
    /// Deliberately NOT the bound <see cref="Describe"/> echoes up to — see
    /// <see cref="MaxEchoedLength"/> for why tying the two together was wrong.
    /// </remarks>
    internal const int AccountNameMaxLength = 24;

    /// <summary>
    /// The longest a configured value may be and still be echoed in a boot failure.
    /// </summary>
    /// <remarks>
    /// <para>Above the longest value any setting here legally holds — a 24-character account name, a
    /// page range, a number — and far below the shortest credential shape: a storage <c>AccountKey</c>
    /// is 88 base64 characters and a connection string or SAS is longer still. So an operator's typo is
    /// shown and a paste is not. See <see cref="Describe"/>.</para>
    /// <para><b>Not tied to <see cref="AccountNameMaxLength"/>, though the first attempt was.</b> That
    /// made the bound 24, which redacted values other settings legitimately report — B2-05's
    /// <c>PLAY_THUMB_PAGES</c> rows assert the message names the value, and a long-but-harmless page
    /// range would have stopped being diagnosable.</para>
    /// </remarks>
    private const int MaxEchoedLength = 48;

    /// <summary>
    /// Characters that stop a configured value from being echoed in a boot failure: connection-string
    /// and base64 punctuation (<c>= ; / \ " '</c>).
    /// </summary>
    /// <remarks>
    /// <para>Not a list of dangerous characters — a list of characters that cannot appear in any value
    /// these settings accept, so a value carrying one is by definition not the thing the operator meant
    /// to set and might be a credential. See <see cref="Describe"/>.</para>
    /// <para><b>Whitespace is deliberately NOT here, though the first attempt included it.</b> No
    /// credential shape contains a space, and legitimately-malformed values do: it made
    /// <c>PLAY_THUMB_PAGES=first three</c> unreadable, which B2-05's own row caught. A member that
    /// excludes diagnostics without excluding any credential is the wrong member.</para>
    /// </remarks>
    private static readonly SearchValues<char> Unechoable = SearchValues.Create("=;/\\\"'");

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
    /// <param name="emailsQueue">The FS-16 §7 queue; the FS-16 name when omitted.</param>
    /// <param name="thumbnailPages">The step 5 <c>--pages</c>; the FS-16 value when omitted.</param>
    /// <param name="thumbnailDpi">The step 5 <c>--dpi</c>; the FS-16 value when omitted.</param>
    /// <param name="corpusInboxEnabled">Whether the FS-16 §3.1 corpus copy runs at all.</param>
    /// <param name="corpusCopyFailed">Whether it also runs for a failed conversion.</param>
    /// <param name="storageAccount">The account name, or null when it is not the configured shape.</param>
    /// <param name="storageEmulator">The emulator connection, or null.</param>
    internal WorkerSettings(
        string convertCli,
        string diagnoseCli,
        string conversionsQueue,
        string workRoot,
        int poisonDequeues,
        TimeSpan hardKill,
        TimeSpan? cliTimeout = null,
        string? emailsQueue = null,
        string? thumbnailPages = null,
        int? thumbnailDpi = null,
        bool corpusInboxEnabled = false,
        bool corpusCopyFailed = false,
        string? storageAccount = null,
        string? storageEmulator = null)
    {
        ConvertCli = convertCli;
        DiagnoseCli = diagnoseCli;
        ConversionsQueue = conversionsQueue;
        WorkRoot = workRoot;
        PoisonDequeues = poisonDequeues;
        HardKill = hardKill;
        CliTimeout = cliTimeout ?? Cli.CliInvocation.DefaultTimeout;
        EmailsQueue = emailsQueue ?? DefaultEmailsQueue;
        ThumbnailPages = thumbnailPages ?? DefaultThumbnailPages;
        ThumbnailDpi = thumbnailDpi ?? DefaultThumbnailDpi;
        CorpusInboxEnabled = corpusInboxEnabled;
        CorpusCopyFailed = corpusCopyFailed;
        StorageAccount = storageAccount;
        StorageEmulator = storageEmulator;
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

    /// <summary>The queue FS-16 §5 step 8 enqueues the notification on (FS-16 §7).</summary>
    internal string EmailsQueue { get; }

    /// <summary>The FS-16 §5 step 5 <c>--pages</c> selection.</summary>
    internal string ThumbnailPages { get; }

    /// <summary>The FS-16 §5 step 5 <c>--dpi</c>.</summary>
    internal int ThumbnailDpi { get; }

    /// <summary>Whether the FS-16 §3.1 corpus copy runs at all (B2-OPEN-1).</summary>
    internal bool CorpusInboxEnabled { get; }

    /// <summary>Whether the corpus copy also runs for a failed conversion (B2-OPEN-1).</summary>
    internal bool CorpusCopyFailed { get; }

    /// <summary>
    /// How long the FS-16 §5 step 5 thumbnail child may live: whatever the visibility timeout has
    /// left after <see cref="HardKill"/>. 30 s at the FS-16 defaults.
    /// </summary>
    /// <remarks>
    /// <para><b>[OPEN] — W-OPEN-4, and the reason this is derived rather than configured.</b> FS-16
    /// bounds the <em>conversion</em> child at 90 s and pins the visibility timeout at 120 s so a
    /// message cannot reappear while its own child is alive. Step 5 adds a <em>second</em> child to the
    /// same lease and FS-16 does not bound it: the C3 line carries no <c>--timeout</c>, so the CLI's own
    /// FS-10 §2 default of 300 s applies, and two runs held to <see cref="HardKill"/> each would take
    /// 180 s against a 120 s lease — exactly the two-replicas-one-job race
    /// <see cref="VisibilityTimeout"/> exists to prevent.</para>
    /// <para>The documented fallback is to spend the lease rather than exceed it: the conversion keeps
    /// its full FS-16 budget and the thumbnails get the remainder, so total child time stays inside the
    /// lease by construction whatever <c>PLAY_HARD_KILL_SECONDS</c> is set to (<see cref="Read"/>
    /// already refuses a hard kill at or above the timeout, so this is always positive). Not a flag on
    /// the invocation: the C3 vector is frozen (CONFORMANCE.md §1) and an ops-settable
    /// <c>--timeout</c> is the drift that suite exists to prevent. A thumbnail run that runs out of
    /// budget is a thumbnail failure, which FS-16 makes non-fatal — <c>done</c> with
    /// <c>"thumbnails": 0</c>.</para>
    /// </remarks>
    internal TimeSpan ThumbnailHardKill => VisibilityTimeout - HardKill;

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

    /// <summary>
    /// The storage account holding the FS-16 §4 queue and the §6 containers, reached with the app's
    /// managed identity. Null when the developer loop's emulator is configured instead, or when
    /// neither is.
    /// </summary>
    /// <remarks>
    /// An account NAME and never a connection string, so no storage key exists to leak or to be
    /// pasted into a revision flag — the same shape, and the same guard, as the API's
    /// <c>PLAY_STORAGE_ACCOUNT</c>. FS-16 §4/§6 do not name this setting; they say the queue and the
    /// containers are in Azure Storage and leave how a service reaches one unstated, so the spelling
    /// is an FS-16 [OPEN] settled by matching the sibling service rather than by inventing a second
    /// convention for one account. <b>The sibling's own shape is settled as of RE-408</b> — two
    /// storage settings there and no third, the account name carrying the endpoint by projection —
    /// so matching it is matching a decided contract rather than a fallback that may move. What is
    /// still owed either way is the FS-16 amendment naming these variables, which is the ops repo's
    /// edit; see <c>apps/playground-api/README.md</c>, <c>[OPEN]</c> 6.
    /// </remarks>
    internal string? StorageAccount { get; }

    /// <summary>
    /// The developer loop's storage connection string. Null in every deployed shape.
    /// </summary>
    /// <remarks>
    /// Restricted to the emulator — <c>UseDevelopmentStorage=true</c>, or a connection string whose
    /// <c>AccountName</c> is <see cref="EmulatorAccountName"/> — and a boot failure otherwise. That
    /// restriction is what makes "managed identity for storage, no secrets in config" a property of
    /// the code rather than a promise about it: a connection string carrying a key for any account
    /// but the emulator's cannot start the worker, so the only way to reach a real account is
    /// <see cref="StorageAccount"/>. Azurite's own key is a published development value, and it lives
    /// in test code and in the lane README, never in a default here.
    /// </remarks>
    internal string? StorageEmulator { get; }

    /// <summary>
    /// Whether a storage connection is configured at all, and therefore whether the FS-16 §4
    /// consumer and the §5 blob steps can run.
    /// </summary>
    /// <remarks>
    /// <para>One flag for both, because they share one account. Neither being set is not a boot
    /// failure: the host composes, starts, and registers <see cref="Storage.UnconfiguredStorage"/>,
    /// which fails the first call with the reason. That direction is deliberate and it is the
    /// opposite of the API's for the upload ladder — a service with no queue to read cannot do
    /// anything useful, but it CAN say so once per call in a log a human reads, whereas refusing to
    /// boot in Azure Container Apps produces a crash-looping revision whose reason is buried in the
    /// platform's own diagnostics.</para>
    /// </remarks>
    internal bool HasStorage => StorageAccount is not null || StorageEmulator is not null;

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

        (string? storageAccount, string? storageEmulator) = ReadStorage(
            configuration[StorageAccountKey],
            configuration[StorageEmulatorKey]);

        return new WorkerSettings(
            ReadNonEmpty(configuration[ConvertCliKey], DefaultCli),
            ReadNonEmpty(configuration[DiagnoseCliKey], DefaultCli),
            ReadNonEmpty(configuration[ConversionsQueueKey], DefaultConversionsQueue),
            ReadNonEmpty(configuration[WorkRootKey], DefaultWorkRoot),
            ReadPoisonDequeues(configuration[PoisonDequeuesKey]),
            hardKill,
            cliTimeout: null,
            ReadNonEmpty(configuration[EmailsQueueKey], DefaultEmailsQueue),
            ReadThumbnailPages(configuration[ThumbnailPagesKey]),
            ReadThumbnailDpi(configuration[ThumbnailDpiKey]),
            ReadFlag(CorpusInboxEnabledKey, configuration[CorpusInboxEnabledKey]),
            ReadFlag(CorpusCopyFailedKey, configuration[CorpusCopyFailedKey]),
            storageAccount,
            storageEmulator);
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

    private static int ReadThumbnailDpi(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return DefaultThumbnailDpi;
        }

        if (!int.TryParse(configured.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int dpi)
            || dpi < MinimumDpi
            || dpi > MaximumDpi)
        {
            // FS-10 §2's own range. Outside it the CLI answers exit 3, which would turn every
            // thumbnail run into a logged failure and every done document into "thumbnails": 0.
            throw Malformed(
                ThumbnailDpiKey,
                configured,
                $"expected a whole number between {MinimumDpi.ToString(CultureInfo.InvariantCulture)} "
                + $"and {MaximumDpi.ToString(CultureInfo.InvariantCulture)} (FS-10 §2)");
        }

        return dpi;
    }

    /// <summary>
    /// Validates a <c>--pages</c> selection: <c>all</c>, or a <b>leading contiguous</b> range from 1.
    /// </summary>
    /// <remarks>
    /// <para>Validated here rather than left to the CLI for the same reason every other value is: the
    /// CLI's answer to a malformed selection is exit 3 on every job, silently reported as zero
    /// thumbnails. Not <em>interpreted</em> here, though — how many pages <c>1-3</c> selects from a
    /// 2-page document is the CLI's business, and the worker counts the files that appeared.</para>
    /// <para><b>Stricter than FS-10 §2, on purpose.</b> The grammar there allows gaps (<c>1,4-5</c>),
    /// and this refuses them, because the count this setting produces is consumed as a <em>range</em>:
    /// the FS-16 §3.2 <c>done</c> response mints one SAS URL per page from 1 to the <c>thumbnails</c>
    /// count, so <c>1,4-5</c> would advertise three thumbnails of which two were never produced. The
    /// coupling is real either way; the choice is between enforcing it at boot and documenting it in
    /// prose, and this file's own doctrine is that a malformed value should fail the revision rather
    /// than every job it touches.</para>
    /// </remarks>
    private static string ReadThumbnailPages(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return DefaultThumbnailPages;
        }

        string pages = configured.Trim();
        if (pages == Cli.CliInvocation.AllPages)
        {
            return pages;
        }

        // The selection has to cover 1..N with no gap, so `expected` walks up from 1 and every token
        // has to continue it. That is stricter than FS-10 §2's grammar and deliberately so — see the
        // remark above.
        int expected = 1;
        foreach (string token in pages.Split(','))
        {
            string[] bounds = token.Split('-');
            int? first = bounds.Length is 1 or 2 ? Page(bounds[0]) : null;
            int? last = bounds.Length == 2 ? Page(bounds[1]) : first;

            if (first != expected || last is not { } end || end < expected)
            {
                throw Malformed(
                    ThumbnailPagesKey,
                    configured,
                    "expected 'all', or a leading contiguous page range starting at 1 — '1', '1-3' or "
                    + "'1,2,3'. FS-10 §2 also allows gaps ('1,4-5'), but the FS-16 §3.2 `done` response "
                    + "mints one URL per page from 1 to the thumbnail COUNT, so a gap would advertise "
                    + "artefacts that were never produced");
            }

            expected = end + 1;
        }

        return pages;

        static int? Page(string value) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int page) && page >= 1
                ? page
                : null;
    }

    /// <summary>
    /// Reads a boolean flag. Strict: only <c>true</c> and <c>false</c>, in any casing.
    /// </summary>
    /// <remarks>
    /// A revision that wrote <c>1</c>, <c>yes</c> or <c>True </c> meaning "on" and silently got "off"
    /// would, for <see cref="CorpusInboxEnabledKey"/>, be the difference between honouring a
    /// submitter's opt-in and dropping it. Refusing the boot is the visible failure.
    /// </remarks>
    private static bool ReadFlag(string key, string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return false;
        }

        return bool.TryParse(configured.Trim(), out bool value)
            ? value
            : throw Malformed(key, configured, "expected 'true' or 'false'");
    }
    /// <summary>
    /// Settles which storage connection is in force, and refuses the two shapes that are not a
    /// decision.
    /// </summary>
    /// <remarks>
    /// <para>Both set is a boot failure: which one wins would be an accident of provider order rather
    /// than a choice, and the two point at different accounts by construction.</para>
    /// <para>Neither set is NOT a boot failure — see <see cref="HasStorage"/>.</para>
    /// <para>An emulator connection string that is not the emulator's is a boot failure, and that is
    /// the guard that keeps a storage key out of configuration: the only shape that reaches a real
    /// account is <see cref="StorageAccount"/>, which is a name and carries no credential. The guard
    /// compares parsed values rather than searching the string — see
    /// <see cref="IsEmulatorConnection"/>.</para>
    /// <para>This is the API's <c>PlaygroundSettings.ReadStorage</c>, rule for rule. The duplication is
    /// the same trade its own remarks record: two ACA apps, no shared library, and the invariant
    /// ("no key for any account but the emulator's may start the process") has to hold in each
    /// process that opens a client rather than in a place both happen to call.</para>
    /// </remarks>
    private static (string? Account, string? Emulator) ReadStorage(string? account, string? emulator)
    {
        string? trimmedAccount = string.IsNullOrWhiteSpace(account) ? null : account.Trim();
        string? trimmedEmulator = string.IsNullOrWhiteSpace(emulator) ? null : emulator.Trim();

        if (trimmedAccount is not null && trimmedEmulator is not null)
        {
            throw Malformed(
                StorageAccountKey,
                account,
                $"'{StorageEmulatorKey}' is set as well, and which of the two the worker would use is"
                + " then an accident of provider order rather than a decision");
        }

        if (trimmedAccount is not null
            && (trimmedAccount.Length < AccountNameMinLength
                || trimmedAccount.Length > AccountNameMaxLength
                || !trimmedAccount.All(IsLowerAlphanumeric)))
        {
            throw Malformed(
                StorageAccountKey,
                account,
                $"a storage account name is {AccountNameMinLength}-{AccountNameMaxLength} lower-case"
                + " letters and digits — a name, never a connection string and never a key");
        }

        if (trimmedEmulator is not null && !IsEmulatorConnection(trimmedEmulator))
        {
            throw Malformed(
                StorageEmulatorKey,
                "<redacted>",
                $"this setting takes the emulator only — 'UseDevelopmentStorage=true' or a connection"
                + $" string for account '{EmulatorAccountName}'. A real account is reached through"
                + $" '{StorageAccountKey}' and the app's managed identity, so no storage key is ever a"
                + " revision flag");
        }

        return (trimmedAccount, trimmedEmulator);
    }

    /// <summary>Whether a connection string names nothing but the storage emulator.</summary>
    /// <remarks>
    /// <para><b>Parsed, never searched.</b> A substring test passes strings that name something else
    /// entirely: <c>AccountName=devstoreaccount1prod</c> and <c>AccountName=devstoreaccount123</c> are
    /// both legal, registrable account names that contain <c>AccountName=devstoreaccount1</c>, and
    /// <c>XUseDevelopmentStorage=true</c> contains <c>UseDevelopmentStorage=true</c>. So the string is
    /// split into its <c>key=value</c> segments and the segment VALUES are compared — on the first
    /// <c>=</c> only, because an <c>AccountKey</c> is base64 and ends in padding.</para>
    /// <para><b>What is accepted, exactly.</b> Every segment must parse as <c>key=value</c>; the
    /// connection must name the emulator, as <c>UseDevelopmentStorage=true</c> or as
    /// <c>AccountName=</c><see cref="EmulatorAccountName"/>; no <c>AccountName</c> may name any other
    /// account; and an <c>AccountKey</c> may appear only beside the emulator account named in full,
    /// because Azurite's key is a published development value whereas a key sitting beside the
    /// <c>UseDevelopmentStorage=true</c> shorthand — which supplies that credential itself — is either
    /// dead weight or a smuggled one. A <c>SharedAccessSignature</c> is refused outright: the local
    /// loop has no use for one.</para>
    /// <para><b>What this does not check is the endpoint host.</b> A string may point
    /// <c>QueueEndpoint</c> or <c>BlobEndpoint</c> anywhere, which is what makes an Azurite on a
    /// non-default port reachable at all — and what lets the suite point at a container-mapped one.
    /// That is not a way for a key to travel: the only credential such a string may carry is the
    /// emulator's own, and shared-key authentication signs the account name it was given, so a real
    /// service rejects it.</para>
    /// </remarks>
    private static bool IsEmulatorConnection(string connectionString)
    {
        bool namesEmulatorAccount = false;
        bool usesShorthand = false;
        bool carriesKey = false;

        foreach (string segment in connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = segment.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            int separator = trimmed.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                return false;
            }

            string name = trimmed[..separator].TrimEnd();
            string value = trimmed[(separator + 1)..].Trim();

            if (name.Equals("UseDevelopmentStorage", StringComparison.OrdinalIgnoreCase))
            {
                if (!value.Equals("true", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                usesShorthand = true;
            }
            else if (name.Equals("AccountName", StringComparison.OrdinalIgnoreCase))
            {
                if (!value.Equals(EmulatorAccountName, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                namesEmulatorAccount = true;
            }
            else if (name.Equals("AccountKey", StringComparison.OrdinalIgnoreCase))
            {
                carriesKey = true;
            }
            else if (name.Equals("SharedAccessSignature", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return (namesEmulatorAccount || usesShorthand) && (!carriesKey || namesEmulatorAccount);
    }

    private static bool IsLowerAlphanumeric(char character) =>
        char.IsAsciiDigit(character) || char.IsAsciiLetterLower(character);

    private static string Seconds(TimeSpan value) =>
        value.TotalSeconds.ToString(CultureInfo.InvariantCulture);

    private static InvalidOperationException Malformed(string key, string? configured, string why) =>
        new($"{key}={Describe(configured)} is not usable: {why}.");

    /// <summary>
    /// A configured value as it may appear in a boot failure: itself when it cannot be carrying a
    /// credential, and a length otherwise.
    /// </summary>
    /// <remarks>
    /// <para><b>Review round 1 [High].</b> This used to interpolate the raw value, and
    /// <see cref="Read"/> runs before <c>builder.Build()</c> — so a connection string pasted into
    /// <see cref="StorageAccountKey"/> threw out of <c>Program</c> unhandled with the account key on
    /// stderr, into the ACA revision's console log and whatever Log Analytics workspace is wired to it:
    /// a wider and more durable sink than the config store the operator mistyped it into. Measured on
    /// this branch, both on the shape check and — worse — on the both-set check, which fires FIRST and
    /// so never reaches the shape check that would have caught the paste.</para>
    /// <para><b>Central rather than two literals at the two throw sites.</b> The sibling
    /// <see cref="StorageEmulatorKey"/> branch already passed <c>"&lt;redacted&gt;"</c> by hand, which
    /// is exactly why the gap was invisible: the fix looked done. Doing it here means the next
    /// <c>PLAY_*</c> setting someone adds cannot reintroduce it, and there is a row that says so.</para>
    /// <para><b>Why a length and not silence.</b> A boot failure has to be actionable. "24 characters"
    /// against a rule that says 3-24 is diagnosable; the value itself is not needed to fix a paste. And
    /// a value SHORT enough to be a plausible account name is still echoed, so an ordinary typo reads
    /// as it always did — the redaction is scoped to values that could not be what the setting wants.
    /// </para>
    /// </remarks>
    private static string Describe(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return "<unset>";
        }

        // Longer than any value these settings legally hold, or carrying connection-string punctuation.
        // Both are "this is not an account name, a page range or a number", and a thing that is none of
        // those may be a credential.
        if (configured.Length > MaxEchoedLength
            || configured.AsSpan().IndexOfAny(Unechoable) >= 0)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"<redacted> ({configured.Length} characters)");
        }

        return configured;
    }
}
