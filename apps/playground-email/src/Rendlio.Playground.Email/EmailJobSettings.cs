using System.Buffers;
using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Rendlio.Playground.Email;

/// <summary>
/// The job's own switches, read from configuration at startup and validated there.
/// </summary>
/// <remarks>
/// <para>Every operational name is in the <c>PLAY_*</c> namespace — <c>RENDLIO_*</c> is the engine's
/// family (FS-00 §2, FS-10 §7) and this lane's flags are ops-internal (apps/README.md, "The
/// <c>PLAY_*</c> environment namespace"). The one exception is
/// <see cref="PostmarkServerTokenKey"/>, which is the provider's own name.</para>
/// <para><b>Exactly one of these is a secret, and it may only ever arrive as a Key Vault
/// reference.</b> <c>POSTMARK_SERVER_TOKEN</c> is resolved by the job's managed identity from the
/// vault secret <c>postmark-server-token</c>; it is never a literal in this repo, in CI, or in a
/// revision's configuration values. Storage access is managed identity and has no key at all.</para>
/// <para>Read once at boot and validated there, so a malformed value fails the job execution rather
/// than the first message it touches. An ACA Job that started, drained the queue and failed every
/// send would spend the poison ladder on a configuration mistake.</para>
/// </remarks>
internal sealed class EmailJobSettings
{
    /// <summary>The FS-16 §7 queue this job consumes. Default <c>emails</c>.</summary>
    /// <remarks>
    /// Same name and same default as the producer's own <c>PLAY_EMAILS_QUEUE</c> (the converter
    /// worker's <c>WorkerSettings.EmailsQueueKey</c>), because the two have to agree and a second
    /// spelling would be a second thing to keep in step. The <em>message shape</em> is the contract,
    /// not the queue's name.
    /// </remarks>
    internal const string EmailsQueueKey = "PLAY_EMAILS_QUEUE";

    /// <summary>The envelope sender. Default <see cref="DefaultFrom"/>.</summary>
    /// <remarks>
    /// Must be on <see cref="SendingDomain"/>: that is the FAMILY-CONTRACTS family-shared sending
    /// domain, and it is the domain whose DKIM and Return-Path are verified on the Postmark server
    /// (HANDOVER-M2). A <c>From</c> outside it is a deliverability failure no reader can see from
    /// configuration — Postmark refuses the send and the operator is left reading a provider error
    /// code — so <see cref="Read"/> refuses the boot instead.
    /// </remarks>
    internal const string FromKey = "PLAY_EMAIL_FROM";

    /// <summary>
    /// How many deliveries a message gets before this job retires it unsent. Default
    /// <see cref="DefaultPoisonDequeues"/>.
    /// </summary>
    /// <remarks>
    /// FS-16 §4 fixes the number for the <c>conversions</c> queue ("<c>dequeueCount &gt; 3</c>") and
    /// says nothing about <c>emails</c>; the same number is applied here so one runbook covers both
    /// queues, and it is a setting for the same reason the worker's is — <b>FS-16 OPEN-5</b> has not
    /// settled between 3 and 5. See E-OPEN-2 in this lane's README.
    /// </remarks>
    internal const string PoisonDequeuesKey = "PLAY_EMAIL_POISON_DEQUEUES";

    /// <summary>
    /// The Postmark server token. Required; no default, and never a value in this repo.
    /// </summary>
    /// <remarks>
    /// The vault secret is <c>postmark-server-token</c> and the ACA Job resource carries it as a Key
    /// Vault <em>reference</em>, resolved by the job's managed identity. Required at boot rather than
    /// at the first send: a job that ran without it would fail every message it dequeued and spend
    /// <see cref="PoisonDequeues"/> deliveries of each on a configuration mistake.
    /// </remarks>
    internal const string PostmarkServerTokenKey = "POSTMARK_SERVER_TOKEN";

    /// <summary>
    /// The storage account holding the FS-16 §7 <c>emails</c> queue, reached with the job's managed
    /// identity.
    /// </summary>
    /// <remarks>
    /// The same spelling the API and the converter worker read, because it is the same account — one
    /// queue with a producer and a consumer on it, and a second name for the account it lives in would
    /// be a second thing to keep in step. See <see cref="StorageAccount"/> for why it is a name and
    /// never a connection string.
    /// </remarks>
    internal const string StorageAccountKey = "PLAY_STORAGE_ACCOUNT";

    /// <summary>The developer loop's emulator connection string.</summary>
    internal const string StorageEmulatorKey = "PLAY_STORAGE_EMULATOR";

    /// <summary>The FS-16 §7 queue name. No product prefix — the name is the contract.</summary>
    internal const string DefaultEmailsQueue = "emails";

    /// <summary>The one account name a <see cref="StorageEmulatorKey"/> connection may carry.</summary>
    internal const string EmulatorAccountName = "devstoreaccount1";

    /// <summary>The shortest legal Azure storage account name.</summary>
    internal const int AccountNameMinLength = 3;

    /// <summary>The longest legal Azure storage account name.</summary>
    internal const int AccountNameMaxLength = 24;

    /// <summary>
    /// The family-shared sending domain (FAMILY-CONTRACTS), and the only domain a
    /// <see cref="FromKey"/> value may sit on.
    /// </summary>
    internal const string SendingDomain = "mail.rendlio.com";

    /// <summary>The default envelope sender: a playground sender on <see cref="SendingDomain"/>.</summary>
    /// <remarks>
    /// Postmark verifies the domain, not the mailbox, so any local part is legal. This one names the
    /// playground in a recipient's mailbox and in the provider's activity feed.
    /// </remarks>
    internal const string DefaultFrom = "playground@" + SendingDomain;

    /// <summary>FS-16 §4's threshold, applied to this queue (FS-16 OPEN-5 candidate: 5).</summary>
    internal const int DefaultPoisonDequeues = 3;

    /// <summary>
    /// How long a received <c>emails</c> message stays invisible: 90 seconds.
    /// </summary>
    /// <remarks>
    /// <para><b>Derived here, not copied from the converter worker.</b> That service's 120 s is FS-16
    /// §4's number for <c>conversions</c> and its stated reason is the 90 s child-process hard kill it
    /// has to sit above. This job spawns nothing, so that derivation says nothing about this queue and
    /// reusing the number would be borrowing an argument rather than making one.</para>
    /// <para><b>What actually bounds a lease here.</b> A message is invisible from the receive until
    /// its terminal disposition, and the only step in between that can be slow is the Postmark request
    /// — bounded at 30 s by <see cref="Mail.PostmarkEmailSender"/>'s client timeout, once per delivery,
    /// because <see cref="Jobs.EmailDrain"/> does not retry a send inside one lease (a retry is what the
    /// redelivery ladder is for). Parsing and rendering are in-process work on a four-field message; the
    /// delete is one queue round trip. So the window this has to cover is 30 s plus a round trip, and
    /// 90 s is three times the only bound that moves.</para>
    /// <para><b>Why the margin goes this way and not the other.</b> The two failures are not
    /// symmetrical. A lease shorter than a send redelivers a message whose e-mail is still in flight,
    /// and the second execution's dedupe set is empty — that is a duplicate notification in a
    /// user's inbox, which is exactly what FS-16 §7's "ONE transactional email" rules out, and
    /// nothing downstream can undo it. A lease longer than it needs to be costs one thing: after an
    /// execution dies mid-message, that message waits out the remainder before KEDA's next execution can
    /// take it. That is bounded, invisible to the recipient, and 90 s of it is a notification arriving a
    /// minute and a half late.</para>
    /// <para><b>Not configurable, for the reason the worker's own timeout is not.</b> The number only
    /// means anything beside the send timeout it is derived from, and a revision setting that could be
    /// moved below 30 s would be a way to configure the duplicate. <see cref="Storage.AzureEmailQueue"/>
    /// takes it as a constructor argument all the same, so what the deployed adapter is held to is
    /// visible at the composition — and so a test can shorten it to watch a redelivery happen in a
    /// second rather than in a minute and a half.</para>
    /// </remarks>
    internal static readonly TimeSpan VisibilityTimeout = TimeSpan.FromSeconds(90);

    /// <summary>Characters a <see cref="FromKey"/> local part may not contain.</summary>
    /// <remarks>
    /// The display-name form (<c>Rendlio &lt;playground@…&gt;</c>) and the recipient-list separators.
    /// Postmark accepts all of them; a revision setting is not the place for any of them.
    /// </remarks>
    private static readonly SearchValues<char> ForbiddenInLocalPart =
        SearchValues.Create([' ', '\t', '<', '>', ',', ';', '"', '\\']);

    /// <summary>
    /// The longest configured value <see cref="Describe"/> will echo in a boot failure.
    /// </summary>
    /// <remarks>
    /// Above the longest value any setting here legally holds — a 24-character account name, an address
    /// on <see cref="SendingDomain"/>, a number — and far below the shortest credential shape: a storage
    /// <c>AccountKey</c> is 88 base64 characters and a connection string or SAS is longer still. So an
    /// operator's typo is shown and a paste is not. Deliberately not tied to
    /// <see cref="AccountNameMaxLength"/>: that would redact a long-but-harmless
    /// <see cref="FromKey"/> value and stop it being diagnosable, which is the mistake the converter
    /// worker's own first attempt made.
    /// </remarks>
    private const int MaxEchoedLength = 48;

    /// <summary>
    /// Characters that stop a configured value from being echoed in a boot failure: connection-string
    /// and base64 punctuation (<c>= ; / \ " '</c>).
    /// </summary>
    /// <remarks>
    /// Not a list of dangerous characters — a list of characters that cannot appear in any value these
    /// settings accept, so a value carrying one is by definition not the thing the operator meant to set
    /// and might be a credential. Whitespace is deliberately absent: no credential shape contains a
    /// space and legitimately-malformed values do, so including it would cost diagnosability and buy
    /// nothing.
    /// </remarks>
    private static readonly SearchValues<char> Unechoable = SearchValues.Create("=;/\\\"'");

    private EmailJobSettings(
        string emailsQueue,
        string from,
        int poisonDequeues,
        string postmarkServerToken,
        string? storageAccount,
        string? storageEmulator)
    {
        EmailsQueue = emailsQueue;
        From = from;
        PoisonDequeues = poisonDequeues;
        PostmarkServerToken = postmarkServerToken;
        StorageAccount = storageAccount;
        StorageEmulator = storageEmulator;
    }

    /// <summary>The queue this job drains.</summary>
    internal string EmailsQueue { get; }

    /// <summary>The envelope sender, on <see cref="SendingDomain"/>.</summary>
    internal string From { get; }

    /// <summary>A message is retired unsent once its <c>dequeueCount</c> exceeds this.</summary>
    internal int PoisonDequeues { get; }

    /// <summary>
    /// The Postmark server token. Never logged, never in an exception message, never a metric
    /// dimension.
    /// </summary>
    internal string PostmarkServerToken { get; }

    /// <summary>
    /// The storage account holding the FS-16 §7 queue, reached with the job's managed identity. Null
    /// when the developer loop's emulator is configured instead, or when neither is.
    /// </summary>
    /// <remarks>
    /// An account NAME and never a connection string, so no storage key exists to leak or to be pasted
    /// into a revision flag — the same shape, and the same guard, as the two sibling services. FS-16
    /// does not name this setting; it says the queue is in Azure Storage and leaves how a service
    /// reaches one unstated, so the spelling is settled by matching the services already on this
    /// account rather than by inventing a third convention for it. See
    /// <c>apps/playground-api/README.md</c> <c>[OPEN]</c> 6 for the FS-16 amendment that is still owed
    /// either way.
    /// </remarks>
    internal string? StorageAccount { get; }

    /// <summary>The developer loop's storage connection string. Null in every deployed shape.</summary>
    /// <remarks>
    /// Restricted to the emulator — <c>UseDevelopmentStorage=true</c>, or a connection string whose
    /// <c>AccountName</c> is <see cref="EmulatorAccountName"/> — and a boot failure otherwise. That
    /// restriction is what makes "managed identity for storage, no key in a setting" a property of this
    /// code rather than a promise about it: a connection string carrying a key for any account but the
    /// emulator's cannot start the job, so the only way to reach a real account is
    /// <see cref="StorageAccount"/>. Azurite's own key is a published development value and lives in
    /// test code and in the lane README, never in a default here.
    /// </remarks>
    internal string? StorageEmulator { get; }

    /// <summary>
    /// Whether a storage connection is configured at all, and therefore whether the FS-16 §7 queue can
    /// be drained.
    /// </summary>
    /// <remarks>
    /// Neither being set is NOT a boot failure: the host composes, starts, and registers
    /// <see cref="Storage.UnconfiguredEmailQueue"/>, which fails the first receive with the reason. The
    /// direction matches the converter worker's and is deliberate — a job with no queue to read cannot
    /// do anything useful, but it CAN say so in a log a human reads, whereas refusing to boot inside
    /// Azure Container Apps produces a failed execution whose reason is buried in the platform's own
    /// diagnostics. It is the opposite call from <see cref="PostmarkServerTokenKey"/>, and for a reason
    /// that survives inspection: a missing token would let the drain dequeue every message and spend a
    /// delivery of each on the mistake, whereas a missing queue consumes nothing.
    /// </remarks>
    internal bool HasStorage => StorageAccount is not null || StorageEmulator is not null;

    /// <summary>Creates the settings directly. Production goes through <see cref="Read"/>.</summary>
    /// <remarks>
    /// Internal so the suite can build a settings object without an environment; every value it takes
    /// has already been validated by <see cref="Read"/> on the deployed path.
    /// </remarks>
    /// <param name="postmarkServerToken">The provider token.</param>
    /// <param name="emailsQueue">The queue to drain; the FS-16 name when omitted.</param>
    /// <param name="from">The envelope sender; <see cref="DefaultFrom"/> when omitted.</param>
    /// <param name="poisonDequeues">The retirement threshold; FS-16 §4's number when omitted.</param>
    /// <param name="storageEmulator">
    /// The emulator connection the storage-backed rows run against; none when omitted. There is no
    /// account-name parameter, deliberately: nothing in a test may reach a real account.
    /// </param>
    /// <returns>The settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="postmarkServerToken"/> is null.</exception>
    internal static EmailJobSettings ForTests(
        string postmarkServerToken,
        string? emailsQueue = null,
        string? from = null,
        int? poisonDequeues = null,
        string? storageEmulator = null)
    {
        ArgumentNullException.ThrowIfNull(postmarkServerToken);

        return new EmailJobSettings(
            emailsQueue ?? DefaultEmailsQueue,
            from ?? DefaultFrom,
            poisonDequeues ?? DefaultPoisonDequeues,
            postmarkServerToken,
            storageAccount: null,
            storageEmulator);
    }

    /// <summary>Reads and validates the startup settings.</summary>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The validated settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A configured value is missing or malformed.</exception>
    internal static EmailJobSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        (string? account, string? emulator) = ReadStorage(
            configuration[StorageAccountKey],
            configuration[StorageEmulatorKey]);

        return new EmailJobSettings(
            ReadNonEmpty(configuration[EmailsQueueKey], DefaultEmailsQueue),
            ReadFrom(configuration[FromKey]),
            ReadPoisonDequeues(configuration[PoisonDequeuesKey]),
            ReadToken(configuration[PostmarkServerTokenKey]),
            account,
            emulator);
    }

    private static string ReadNonEmpty(string? configured, string fallback) =>
        string.IsNullOrWhiteSpace(configured) ? fallback : configured.Trim();

    /// <summary>
    /// Validates the envelope sender: a single address whose domain is <see cref="SendingDomain"/>.
    /// </summary>
    /// <remarks>
    /// Checked by hand rather than with <c>MailAddress</c>, which accepts display names, angle
    /// brackets and comments — every one of which Postmark would take and none of which belongs in a
    /// revision setting. What is wanted here is the narrow thing: one local part, one <c>@</c>, and
    /// the verified domain.
    /// </remarks>
    private static string ReadFrom(string? configured)
    {
        string from = ReadNonEmpty(configured, DefaultFrom);
        int at = from.IndexOf('@', StringComparison.Ordinal);

        if (at <= 0
            || from.IndexOf('@', at + 1) >= 0
            || !from.AsSpan(at + 1).Equals(SendingDomain, StringComparison.Ordinal)
            || from.AsSpan(0, at).IndexOfAny(ForbiddenInLocalPart) >= 0)
        {
            throw Malformed(
                FromKey,
                from,
                $"expected one address on the verified sending domain '{SendingDomain}' — a local "
                + "part, one '@', and that domain and nothing else. The domain's DKIM and "
                + "Return-Path are what make the send deliverable (FAMILY-CONTRACTS), so an address "
                + "off it is refused here rather than by the provider on every message");
        }

        return from;
    }

    private static int ReadPoisonDequeues(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return DefaultPoisonDequeues;
        }

        if (!int.TryParse(configured.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int dequeues)
            || dequeues < 1)
        {
            throw Malformed(PoisonDequeuesKey, configured, "expected a whole number of deliveries, at least 1");
        }

        return dequeues;
    }

    /// <summary>Reads the provider token, refusing what cannot be sent as a header value.</summary>
    /// <remarks>
    /// <para>Not trimmed, and not echoed. A secret is whatever the vault holds, and quietly
    /// authenticating with a different string would make the rejection that followed unexplainable;
    /// echoing it would put it in a log line, which is the one place it must never reach. So the
    /// message names the key and the shape of the problem and nothing else. Also, nothing in
    /// <c>HttpRequestMessage.Headers.TryAddWithoutValidation</c> or in the socket handler beneath it
    /// looks at a header's VALUE, so a control character would go to the wire as a truncated
    /// credential or as a header the operator never wrote.</para>
    /// </remarks>
    private static string ReadToken(string? configured)
    {
        if (string.IsNullOrEmpty(configured))
        {
            throw new InvalidOperationException(
                $"{PostmarkServerTokenKey} is unset, so no message can be sent. It reaches this job "
                + "as a Key Vault reference to the secret 'postmark-server-token', resolved by the "
                + "job's managed identity — never as a literal configuration value. Refused at boot "
                + "rather than at the first send, because a run without it would dequeue every "
                + "message and spend its deliveries on a configuration mistake.");
        }

        foreach (char character in configured)
        {
            if (char.IsControl(character))
            {
                throw new InvalidOperationException(
                    $"{PostmarkServerTokenKey} contains a control character, so it cannot be sent as "
                    + "an HTTP header value: the request would carry a truncated credential, or a "
                    + "header the operator never wrote. Neither the value nor the character is "
                    + "echoed — this message reaches the log.");
            }
        }

        return configured;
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
    /// account is <see cref="StorageAccountKey"/>, which is a name and carries no credential. The guard
    /// compares parsed values rather than searching the string — see
    /// <see cref="IsEmulatorConnection"/>.</para>
    /// <para><b>This is the converter worker's <c>ReadStorage</c>, rule for rule, and the third copy of
    /// it in this repository.</b> The duplication is the trade both siblings' own remarks record and it
    /// is made again here for the same reason: three ACA workloads, no shared library between them, and
    /// an invariant phrased as "no key for any account but the emulator's may start this process" has
    /// to hold in each process that opens a client rather than in a place all three happen to call. The
    /// cost is that a fix to the parser is three edits, and the lane README says so where a reader will
    /// meet it.</para>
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
                $"'{StorageEmulatorKey}' is set as well, and which of the two the job would use is then"
                + " an accident of provider order rather than a decision");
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
                "this setting takes the emulator only — 'UseDevelopmentStorage=true' or a connection"
                + $" string for account '{EmulatorAccountName}'. A real account is reached through"
                + $" '{StorageAccountKey}' and the job's managed identity, so no storage key is ever a"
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
    /// <c>QueueEndpoint</c> anywhere, which is what makes an Azurite on a non-default port reachable at
    /// all — and what lets the suite point at a container-mapped one. That is not a way for a key to
    /// travel: the only credential such a string may carry is the emulator's own, and shared-key
    /// authentication signs the account name it was given, so a real service rejects it.</para>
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

    private static InvalidOperationException Malformed(string key, string? configured, string why) =>
        new($"{key}={Describe(configured)} is not usable: {why}.");

    /// <summary>
    /// A configured value as it may appear in a boot failure: itself when it cannot be carrying a
    /// credential, and a length otherwise.
    /// </summary>
    /// <remarks>
    /// <para><b>Here because <see cref="StorageAccountKey"/> is here.</b> Until this change every value
    /// these settings hold was harmless to echo, and <see cref="Malformed"/> interpolated the raw one.
    /// An account-name setting changes that: <see cref="Read"/> runs before <c>builder.Build()</c>, so a
    /// connection string pasted into it would throw out of <c>EmailJobHost.Build</c> with the account
    /// key in the message — and <see cref="EmailJobHost.RunAsync(string[])"/> writes that message to
    /// standard error, which on a deployed execution is the console log and whatever Log Analytics
    /// workspace is wired to it. A wider and more durable sink than the config store the operator
    /// mistyped it into. This is the converter worker's own review finding, ported with the setting that
    /// caused it rather than rediscovered here.</para>
    /// <para><b>Central rather than a literal at the throw site.</b> The
    /// <see cref="StorageEmulatorKey"/> branch above passes <c>"&lt;redacted&gt;"</c> by hand, which is
    /// exactly how the gap stays invisible on the sibling — the fix looks done. Doing it here means the
    /// next <c>PLAY_*</c> setting added to this file cannot reintroduce it.</para>
    /// <para><b>Why a length and not silence.</b> A boot failure has to be actionable. "24 characters"
    /// against a rule that says 3-24 is diagnosable; the value itself is not needed to fix a paste. And
    /// a value short enough to be a plausible account name is still echoed, so an ordinary typo — a
    /// misspelt <see cref="FromKey"/>, a non-numeric <see cref="PoisonDequeuesKey"/> — reads as it
    /// always did. The redaction is scoped to values that could not be what any setting here wants.
    /// </para>
    /// </remarks>
    /// <param name="configured">The raw configured value.</param>
    /// <returns>The value, or a redaction.</returns>
    private static string Describe(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return "<unset>";
        }

        // Longer than any value these settings legally hold, or carrying connection-string punctuation.
        // Both are "this is not an account name, an address or a number", and a thing that is none of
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
