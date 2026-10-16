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

    /// <summary>The FS-16 §7 queue name. No product prefix — the name is the contract.</summary>
    internal const string DefaultEmailsQueue = "emails";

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

    /// <summary>Characters a <see cref="FromKey"/> local part may not contain.</summary>
    /// <remarks>
    /// The display-name form (<c>Rendlio &lt;playground@…&gt;</c>) and the recipient-list separators.
    /// Postmark accepts all of them; a revision setting is not the place for any of them.
    /// </remarks>
    private static readonly SearchValues<char> ForbiddenInLocalPart =
        SearchValues.Create([' ', '\t', '<', '>', ',', ';', '"', '\\']);

    private EmailJobSettings(string emailsQueue, string from, int poisonDequeues, string postmarkServerToken)
    {
        EmailsQueue = emailsQueue;
        From = from;
        PoisonDequeues = poisonDequeues;
        PostmarkServerToken = postmarkServerToken;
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

    /// <summary>Creates the settings directly. Production goes through <see cref="Read"/>.</summary>
    /// <remarks>
    /// Internal so the suite can build a settings object without an environment; every value it takes
    /// has already been validated by <see cref="Read"/> on the deployed path.
    /// </remarks>
    /// <param name="postmarkServerToken">The provider token.</param>
    /// <param name="emailsQueue">The queue to drain; the FS-16 name when omitted.</param>
    /// <param name="from">The envelope sender; <see cref="DefaultFrom"/> when omitted.</param>
    /// <param name="poisonDequeues">The retirement threshold; FS-16 §4's number when omitted.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="postmarkServerToken"/> is null.</exception>
    internal static EmailJobSettings ForTests(
        string postmarkServerToken,
        string? emailsQueue = null,
        string? from = null,
        int? poisonDequeues = null)
    {
        ArgumentNullException.ThrowIfNull(postmarkServerToken);

        return new EmailJobSettings(
            emailsQueue ?? DefaultEmailsQueue,
            from ?? DefaultFrom,
            poisonDequeues ?? DefaultPoisonDequeues,
            postmarkServerToken);
    }

    /// <summary>Reads and validates the startup settings.</summary>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The validated settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A configured value is missing or malformed.</exception>
    internal static EmailJobSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return new EmailJobSettings(
            ReadNonEmpty(configuration[EmailsQueueKey], DefaultEmailsQueue),
            ReadFrom(configuration[FromKey]),
            ReadPoisonDequeues(configuration[PoisonDequeuesKey]),
            ReadToken(configuration[PostmarkServerTokenKey]));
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

    private static InvalidOperationException Malformed(string key, string? configured, string why) =>
        new($"{key}={configured ?? "<unset>"} is not usable: {why}.");
}
