using System.Globalization;

namespace Rendlio.Playground.Api;

/// <summary>
/// The service's own switches, read from configuration at startup and validated there.
/// </summary>
/// <remarks>
/// <para>Every name is in the <c>PLAY_*</c> namespace: <c>RENDLIO_*</c> is the engine's family
/// (FS-00 §2, FS-10 §7) and this lane's operational flags are ops-internal (apps/README.md, "The
/// <c>PLAY_*</c> environment namespace"). None of them is a secret, and none may become one — a
/// credential belongs in Key Vault, never in a service flag.</para>
/// <para><see cref="EnabledKey"/> is deliberately NOT read here. The kill switch has to be read at
/// request time (FS-16 §8.3 gives it a 30-second bound), so it is <see cref="KillSwitch"/>'s job
/// and nothing caches it. Every setting below is the opposite kind: they shape the response
/// document, the CORS policy and the storage two features read — the FS-16 §8.2 counter table and
/// the FS-16 §6 containers the §3.2 status route serves out of — all of which are fixed for the
/// lifetime of a revision, so they are read once and a malformed value fails the boot rather than
/// the first request.</para>
/// <para><b>One storage account, one emulator string, and both features read the same pair.</b>
/// <see cref="StorageAccountKey"/> names ONE account and is validated ONCE, here; the counter table
/// and the two containers live in it together, so a second key and a second validator over the same
/// name would only make which sentence an operator gets an accident of call order.
/// <see cref="StorageEmulatorKey"/> is the local counterpart and serves both clients as well —
/// <c>TableServiceClient</c> and <c>BlobServiceClient</c> each take a connection string directly, so
/// the developer loop is one Azurite and one variable.</para>
/// <para><b>One setting fails the boot by being absent rather than malformed, and one deliberately
/// does not.</b> A storage connection that is configured twice is refused, because which shape wins
/// would then be an accident of provider order. A storage connection that is configured not at all
/// is NOT a boot failure, and it degrades along two documented paths at once: the limiter becomes an
/// <see cref="RateLimiting.UnconfiguredRateLimiter"/> that warns once and allows, and the §3.2 route
/// gets no adapter and goes on answering <c>501 not_implemented</c> for every identifier alike.
/// Refusing that boot would take the §3.3 gallery down with both — and the gallery is what the site
/// island falls back TO.</para>
/// </remarks>
internal sealed class PlaygroundSettings
{
    /// <summary>
    /// The FS-16 §3.1 kill switch. Read per request by <see cref="KillSwitch"/>, never here.
    /// </summary>
    internal const string EnabledKey = "PLAY_ENABLED";

    /// <summary>Comma-separated list of browser origins allowed to call this API.</summary>
    internal const string CorsOriginsKey = "PLAY_CORS_ORIGINS";

    /// <summary>Absolute base the FS-16 §3.3 sample asset paths are resolved against.</summary>
    internal const string SamplesBaseUrlKey = "PLAY_SAMPLES_BASE_URL";

    /// <summary>The FS-16 §8.2 counter table.</summary>
    internal const string RateLimitsTableKey = "PLAY_RATELIMITS_TABLE";

    /// <summary>The FS-16 §4 queue the accepted job is enqueued onto.</summary>
    internal const string JobsQueueKey = "PLAY_JOBS_QUEUE";

    /// <summary>The FS-16 §8.2 hour limit.</summary>
    internal const string RatePerHourKey = "PLAY_RATE_PER_HOUR";

    /// <summary>The FS-16 §8.2 UTC-day limit.</summary>
    internal const string RatePerDayKey = "PLAY_RATE_PER_DAY";

    /// <summary>The header carrying the real client address behind the edge.</summary>
    internal const string ClientIpHeaderKey = "PLAY_CLIENT_IP_HEADER";

    /// <summary>
    /// The storage account holding the FS-16 §8.2 counter table and the two FS-16 §6 containers,
    /// by name, reached by managed identity. The deployed spelling.
    /// </summary>
    internal const string StorageAccountKey = "PLAY_STORAGE_ACCOUNT";

    /// <summary>The developer loop's emulator connection string, for the table and the containers alike.</summary>
    internal const string StorageEmulatorKey = "PLAY_STORAGE_EMULATOR";

    /// <summary>
    /// The flagship site, the one origin the island is served from (FS-17). Staging and preview
    /// origins are added by configuration, never by editing this default.
    /// </summary>
    internal const string DefaultCorsOrigins = "https://rendlio.com";

    /// <summary>
    /// Where the pre-converted gallery assets live. See <see cref="SamplesBaseUrl"/> for why this
    /// is a setting with a default rather than a constant.
    /// </summary>
    internal const string DefaultSamplesBaseUrl = "https://rendlio.com/samples/";

    /// <summary>The FS-16 §8.2 table name, which the ops Bicep provisions under this spelling.</summary>
    internal const string DefaultRateLimitsTable = "RateLimits";

    /// <summary>
    /// The FS-16 §4 queue name. An FS-16 [OPEN]: §4 gives the message and never names the queue it
    /// goes on, so this is the documented fallback — see <see cref="JobsQueue"/>.
    /// </summary>
    internal const string DefaultJobsQueue = "convert-jobs";

    /// <summary>FS-16 §8.2's hour limit, exactly.</summary>
    internal const int DefaultRatePerHour = 10;

    /// <summary>FS-16 §8.2's UTC-day limit, exactly.</summary>
    internal const int DefaultRatePerDay = 30;

    /// <summary>
    /// The header Cloudflare puts the originating address in — see
    /// <see cref="RateLimiting.ClientIp"/> for why this is a setting rather than a constant.
    /// </summary>
    internal const string DefaultClientIpHeader = "CF-Connecting-IP";

    /// <summary>
    /// The one account name an emulator connection string may carry. Azurite's, and a well-known
    /// value rather than a credential.
    /// </summary>
    internal const string EmulatorAccountName = "devstoreaccount1";

    /// <summary>The public cloud's blob service host — the suffix an account name is composed with.</summary>
    private const string PublicCloudBlobSuffix = ".blob.core.windows.net";

    private PlaygroundSettings(
        IReadOnlyList<string> corsOrigins,
        Uri samplesBaseUrl,
        string rateLimitsTable,
        string jobsQueue,
        int ratePerHour,
        int ratePerDay,
        string clientIpHeader,
        string? storageAccount,
        string? storageEmulator)
    {
        CorsOrigins = corsOrigins;
        SamplesBaseUrl = samplesBaseUrl;
        RateLimitsTable = rateLimitsTable;
        JobsQueue = jobsQueue;
        RatePerHour = ratePerHour;
        RatePerDay = ratePerDay;
        ClientIpHeader = clientIpHeader;
        StorageAccount = storageAccount;
        StorageEmulator = storageEmulator;

        // Composed here rather than read from a setting of its own, so the endpoint and the account
        // name cannot disagree and there is exactly one validator over the name. Safe by then: the
        // name has already passed the 3-24-lower-case-alphanumeric check, which is also exactly the
        // alphabet that cannot smuggle a port, a path or a second host into the composed URL.
        BlobServiceUri = storageAccount is null
            ? null
            : new Uri(
                Uri.UriSchemeHttps + Uri.SchemeDelimiter + storageAccount + PublicCloudBlobSuffix,
                UriKind.Absolute);
    }

    /// <summary>
    /// The browser origins allowed to call this API, in configured order.
    /// </summary>
    /// <remarks>
    /// FS-16 §6 specifies CORS for Azure Storage ("allow origin <c>https://rendlio.com</c>, method
    /// GET, for the pdf.js/report fetches") and says nothing about the API's own CORS — yet the
    /// island on <c>rendlio.com</c> calls <c>api.rendlio.com</c>, which is cross-origin by
    /// construction. Recorded as an FS-16 [OPEN]; the documented fallback until FS-16 answers is
    /// this setting, defaulting to the flagship origin alone, GET and POST, no credentials.
    /// </remarks>
    internal IReadOnlyList<string> CorsOrigins { get; }

    /// <summary>
    /// The absolute base the sample document's relative asset paths resolve against. Always ends
    /// in <c>/</c>, so <see cref="Uri(Uri, string)"/> appends rather than replaces the last segment.
    /// </summary>
    /// <remarks>
    /// FS-16 §3.3 says the gallery is "stored under a public-read <c>samples</c> blob container"
    /// but never names that container's public host, and inventing one in a committed file would
    /// be inventing infrastructure. Recorded as an FS-16 [OPEN]; the documented fallback is this
    /// setting, so the origin is ops' to set and the committed document carries paths only.
    /// </remarks>
    internal Uri SamplesBaseUrl { get; }

    /// <summary>
    /// The Azure Table holding the FS-16 §8.2 counters. <c>RateLimits</c> unless configured
    /// otherwise.
    /// </summary>
    /// <remarks>
    /// A setting rather than a constant for one reason: the name has to match what the ops Bicep
    /// provisions, and a mismatch is invisible — the app would create its own table beside the
    /// provisioned one and count into it forever, with nothing failing.
    /// </remarks>
    internal string RateLimitsTable { get; }

    /// <summary>
    /// The Storage queue the FS-16 §4 message goes on. <c>convert-jobs</c> unless configured
    /// otherwise.
    /// </summary>
    /// <remarks>
    /// <para><b>An FS-16 [OPEN].</b> §4 specifies the message and its base64 encoding and never
    /// names the queue; §1 names the worker on the other end but not what it listens to. The
    /// documented fallback until FS-16 answers is this setting, defaulting to the name the lane's
    /// own convention gives it.</para>
    /// <para>A setting rather than a constant for the reason <see cref="RateLimitsTable"/> gives,
    /// and it matters more here: the ops Bicep provisions the queue, and a name spelled differently
    /// is a queue this app creates for itself beside the provisioned one and writes into forever —
    /// with the worker reading an empty one, every job accepted with a 202, and nothing failing
    /// anywhere.</para>
    /// <para><b>One queue for both ladders.</b> §4's message carries a <c>mode</c> discriminator, so
    /// B2-10's diagnose ladder enqueues <c>"mode": "diagnose"</c> onto this same queue rather than
    /// bringing a second setting.</para>
    /// </remarks>
    internal string JobsQueue { get; }

    /// <summary>Requests allowed per wall-clock hour per caller. 10 unless configured otherwise.</summary>
    internal int RatePerHour { get; }

    /// <summary>Requests allowed per UTC day per caller. 30 unless configured otherwise.</summary>
    internal int RatePerDay { get; }

    /// <summary>
    /// The request header carrying the originating address, or empty to use the socket address
    /// alone. <c>CF-Connecting-IP</c> unless configured otherwise — an FS-16 [OPEN], see
    /// <see cref="RateLimiting.ClientIp"/>.
    /// </summary>
    internal string ClientIpHeader { get; }

    /// <summary>
    /// The storage account holding <see cref="RateLimitsTable"/>, reached with the app's managed
    /// identity. Null when the developer loop's emulator is configured instead, or when neither is.
    /// </summary>
    /// <remarks>
    /// <para>An account NAME and never a connection string, so no storage key exists to leak or to
    /// be pasted into a service flag. Named generically rather than after the rate limiter because
    /// B2-09's uploads and B2-10's job records live in the same account — and they do:
    /// <see cref="BlobServiceUri"/> is a projection of this name and nothing else.</para>
    /// <para><b>The FS-16 [OPEN] here is settled, and this is what it settled to.</b> §8.2 says the
    /// counters are in an Azure Table and leaves how the service reaches one unstated, so the
    /// spelling was this lane's to choose; the choice is decided rather than proposed, and it is
    /// TWO storage settings and no third — this one and <see cref="StorageEmulator"/>, with both
    /// features reading the same pair and the §6 endpoint composed rather than configured. Settling
    /// it does not amend §8.2: writing these two names into FS-16's own table is the ops repo's edit
    /// and is still owed. The lane README's <c>[OPEN]</c> 6 is the record, and
    /// <c>LaneDocumentationTests</c> is what stops a third spelling arriving quietly.</para>
    /// </remarks>
    internal string? StorageAccount { get; }

    /// <summary>
    /// The developer loop's storage connection string. Null in every deployed shape.
    /// </summary>
    /// <remarks>
    /// Restricted to the emulator — <c>UseDevelopmentStorage=true</c>, or a connection string whose
    /// <c>AccountName</c> is <see cref="EmulatorAccountName"/> — and a boot failure otherwise. The
    /// account name is compared as a whole value rather than searched for, so a near miss such as
    /// <c>devstoreaccount1prod</c> is refused like any other account; see
    /// <see cref="IsEmulatorConnection"/> for the rule in full. That restriction is what makes
    /// "managed identity for table access, no secrets in config" a property of the code: a
    /// connection string carrying a key for any account but the emulator's cannot start the app, so
    /// the only way to reach a real account is <see cref="StorageAccount"/>.
    /// <para>Both clients take it: the counter table's <c>TableServiceClient</c> and — since the
    /// FS-16 §3.2 adapters landed — the <c>BlobServiceClient</c> behind
    /// <see cref="Jobs.IJobStore"/>. One Azurite, one variable, whichever port it was started on.</para>
    /// </remarks>
    internal string? StorageEmulator { get; }

    /// <summary>
    /// Whether a storage connection is configured at all, and therefore whether the FS-16 §8.2
    /// limiter, the §3.1 step 10 upload and the §3.1 step 11 enqueue can run.
    /// </summary>
    /// <remarks>
    /// One flag for all three because they share one account (see <see cref="StorageAccount"/>).
    /// What each of them DOES in its absence is not the same, and is decided where it is registered:
    /// the limiter allows and warns (§8.1's edge rule is the authoritative layer), while the
    /// conversion ladder answers <c>501 not_implemented</c>, because a service with nowhere to put
    /// an upload cannot honestly accept one.
    /// </remarks>
    internal bool HasStorage => StorageAccount is not null || StorageEmulator is not null;

    /// <summary>
    /// The blob service the FS-16 §6 containers live in, composed from <see cref="StorageAccount"/>,
    /// or <see langword="null"/> when no cloud account is configured.
    /// </summary>
    /// <remarks>
    /// <para><b>A projection, not a setting.</b> There is no <c>PLAY_*</c> variable for an endpoint:
    /// the account name is validated once and the public cloud's host is composed from it, so the
    /// two cannot disagree and an operator has one name to get right rather than two spellings of
    /// it. An account the public-cloud suffix cannot address — a sovereign cloud, a private
    /// endpoint — is therefore not reachable through configuration today; that is a deliberate
    /// narrowing of the surface, and widening it is a new setting with its own decision, not a
    /// second reader bolted onto this one.</para>
    /// <para><b>Null is a supported state, and it is the one the developer loop is in.</b> Null here
    /// registers no adapter and <c>GET /v1/conversions/{jobId}</c> goes on answering
    /// <c>501 not_implemented</c> for every identifier alike — exactly the state B2-09 shipped.
    /// Null does NOT mean "no blobs at all": <see cref="StorageEmulator"/> yields a client of its
    /// own, which is what makes the local loop one Azurite and one variable. A <em>malformed</em>
    /// account name is the opposite case and fails the boot, because it is a deploy mistake — a
    /// revision answering 501 over a mistyped name would be indistinguishable from one that was
    /// never given a storage account at all.</para>
    /// <para><b>No key and no connection string in the deployed spelling.</b> FS-16 §6 mints a
    /// user-delegation SAS with the app's managed identity, so this service holds no storage
    /// credential at all; an account name is a public fact about where the data is, not authority
    /// over it. <c>LaneCredentialTests</c> is what keeps that true of the whole lane rather than
    /// only of this class.</para>
    /// </remarks>
    internal Uri? BlobServiceUri { get; }

    /// <summary>Reads and validates the startup settings.</summary>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The validated settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A configured value is malformed.</exception>
    internal static PlaygroundSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        (string? storageAccount, string? storageEmulator) = ReadStorage(
            configuration[StorageAccountKey],
            configuration[StorageEmulatorKey]);

        return new PlaygroundSettings(
            ReadCorsOrigins(configuration[CorsOriginsKey]),
            ReadSamplesBaseUrl(configuration[SamplesBaseUrlKey]),
            ReadTableName(configuration[RateLimitsTableKey]),
            ReadQueueName(configuration[JobsQueueKey]),
            ReadLimit(RatePerHourKey, configuration[RatePerHourKey], DefaultRatePerHour),
            ReadLimit(RatePerDayKey, configuration[RatePerDayKey], DefaultRatePerDay),
            ReadClientIpHeader(configuration[ClientIpHeaderKey]),
            storageAccount,
            storageEmulator);
    }

    /// <summary>
    /// Splits and validates the origin list. An entry must be a bare scheme-and-authority — that
    /// is what a browser puts in an <c>Origin</c> header, and an entry carrying a path would
    /// silently match nothing.
    /// </summary>
    private static string[] ReadCorsOrigins(string? configured)
    {
        string[] origins = (string.IsNullOrWhiteSpace(configured) ? DefaultCorsOrigins : configured)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (origins.Length == 0)
        {
            throw Malformed(CorsOriginsKey, configured, "the list is empty");
        }

        string[] canonical = new string[origins.Length];
        for (int i = 0; i < origins.Length; i++)
        {
            string origin = origins[i];
            if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? parsed)
                || (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp))
            {
                throw Malformed(CorsOriginsKey, configured, origin + " is not an absolute http(s) URL");
            }

            if (parsed.AbsolutePath != "/" || !string.IsNullOrEmpty(parsed.Query) || !string.IsNullOrEmpty(parsed.Fragment))
            {
                throw Malformed(CorsOriginsKey, configured, origin + " carries a path, query or fragment; an origin is scheme://host[:port]");
            }

            // Re-serialised the way a browser serialises an Origin header, because that is the
            // string the CORS middleware compares against — ordinally. Written as configured,
            // `https://rendlio.com/` (trailing slash), `https://Rendlio.com` (upper case) and
            // `https://rendlio.com:443` (default port) would each pass every check above and then
            // match nothing at all, which surfaces as "CORS is broken in production" rather than as
            // a bad setting. Uri.Authority lower-cases the host and drops a default port.
            canonical[i] = parsed.Scheme + Uri.SchemeDelimiter + parsed.Authority;
        }

        return canonical;
    }

    /// <summary>
    /// Validates the sample asset base. HTTPS only — the assets are fetched by a browser on a
    /// secure page, so a plain-http base would be blocked as mixed content rather than merely
    /// insecure.
    /// </summary>
    private static Uri ReadSamplesBaseUrl(string? configured)
    {
        string value = string.IsNullOrWhiteSpace(configured) ? DefaultSamplesBaseUrl : configured.Trim();

        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            throw Malformed(SamplesBaseUrlKey, configured, "not an absolute https URL");
        }

        if (!string.IsNullOrEmpty(parsed.Query) || !string.IsNullOrEmpty(parsed.Fragment))
        {
            throw Malformed(SamplesBaseUrlKey, configured, "a base carries no query or fragment");
        }

        // Uri(Uri, string) replaces the last segment of a base that does not end in '/', which
        // would quietly drop the container name from every asset URL.
        if (!value.EndsWith('/'))
        {
            throw Malformed(SamplesBaseUrlKey, configured, "must end in '/' so asset paths append rather than replace the last segment");
        }

        return parsed;
    }

    /// <summary>
    /// Validates the counter table's name against Azure Table Storage's own rule: a letter, then
    /// letters and digits, 3 to 63 characters.
    /// </summary>
    /// <remarks>
    /// Checked here rather than left to the service, whose refusal arrives on the first request as
    /// a 400 naming nothing an operator can act on — and only on the first request, which on a
    /// quiet revision can be hours after the deploy that broke it.
    /// </remarks>
    private static string ReadTableName(string? configured)
    {
        string value = string.IsNullOrWhiteSpace(configured) ? DefaultRateLimitsTable : configured.Trim();

        if (value.Length is < 3 or > 63 || !char.IsAsciiLetter(value[0]) || !value.All(char.IsAsciiLetterOrDigit))
        {
            throw Malformed(
                RateLimitsTableKey,
                configured,
                "an Azure Table name is 3-63 characters, starts with a letter and holds only letters and digits");
        }

        return value;
    }

    /// <summary>
    /// Validates the job queue's name against Azure Queue Storage's own rule: 3 to 63 characters of
    /// lower-case letters, digits and hyphens, starting and ending on a letter or digit, with no
    /// two hyphens in a row.
    /// </summary>
    /// <remarks>
    /// Checked here for the same reason the table name is, and with more at stake: an illegal queue
    /// name surfaces on the first ACCEPTED upload rather than on the first request — a 500 after the
    /// blob has already been written, at whatever hour the first real caller arrives.
    /// </remarks>
    private static string ReadQueueName(string? configured)
    {
        string value = string.IsNullOrWhiteSpace(configured) ? DefaultJobsQueue : configured.Trim();

        bool legal = value.Length is >= 3 and <= 63
            && IsLowerAlphanumeric(value[0])
            && IsLowerAlphanumeric(value[^1])
            && value.All(character => IsLowerAlphanumeric(character) || character == '-')
            && !value.Contains("--", StringComparison.Ordinal);

        if (!legal)
        {
            throw Malformed(
                JobsQueueKey,
                configured,
                "an Azure Queue name is 3-63 characters of lower-case letters, digits and hyphens,"
                + " starts and ends alphanumeric, and holds no two hyphens in a row");
        }

        return value;
    }

    /// <summary>
    /// Reads one of the two FS-16 §8.2 limits. Strictly decimal and strictly positive.
    /// </summary>
    /// <remarks>
    /// <para><see cref="NumberStyles.None"/> rather than the default: it refuses a sign, surrounding
    /// whitespace and thousands separators, so <c>" 10"</c> and <c>"+10"</c> fail the boot instead
    /// of silently meaning ten. A limit is an abuse-response number and reading one leniently is how
    /// a typo becomes a quota nobody chose.</para>
    /// <para>Zero is refused rather than read as "refuse everything". A limit of zero would close
    /// the playground through a knob that is not the kill switch, and FS-16 §3.1 has a kill switch
    /// (with its own body, its own status code and its own §8.3 procedure) precisely so closing the
    /// playground is one documented lever.</para>
    /// </remarks>
    private static int ReadLimit(string key, string? configured, int fallback)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return fallback;
        }

        if (!int.TryParse(configured, NumberStyles.None, CultureInfo.InvariantCulture, out int limit) || limit < 1)
        {
            throw Malformed(key, configured, "a limit is a positive whole number of requests");
        }

        return limit;
    }

    /// <summary>
    /// Validates the client-address header's name — a header name, or empty for "socket address
    /// only".
    /// </summary>
    /// <remarks>
    /// Empty is a real choice rather than an accident: a deployment that is not behind a proxy has
    /// no header to trust, and trusting one there would let any caller pick their own rate-limit
    /// bucket. The characters allowed are RFC 9110's token set, which is what a header name is.
    /// </remarks>
    private static string ReadClientIpHeader(string? configured)
    {
        if (configured is null)
        {
            return DefaultClientIpHeader;
        }

        string value = configured.Trim();
        if (value.Length == 0)
        {
            return string.Empty;
        }

        if (!value.All(IsTokenCharacter))
        {
            throw Malformed(ClientIpHeaderKey, configured, "a header name is an RFC 9110 token");
        }

        return value;
    }

    /// <summary>
    /// Settles which storage connection is in force, and refuses the two shapes that are not a
    /// decision.
    /// </summary>
    /// <remarks>
    /// <para>Both set is a boot failure: which one wins would be an accident of provider order
    /// rather than a choice, and the two point at different accounts by construction.</para>
    /// <para>Neither set is NOT a boot failure — see the type's remarks. It yields
    /// <see cref="RateLimiting.UnconfiguredRateLimiter"/> for the counters and no adapter at all for
    /// the §3.2 route, which then answers <c>501</c>.</para>
    /// <para><b>Not one of these three sentences echoes the value it is refusing.</b> Every arm
    /// passes <c>&lt;redacted&gt;</c> to <see cref="Malformed"/>, because every arm fires on a value
    /// that has NOT been validated yet — and the one thing an operator plausibly pastes into either
    /// setting by mistake is a connection string carrying an <c>AccountKey</c>. These exceptions are
    /// unhandled at <c>Program.cs</c>, so the string reaches stderr, the revision's log stream and
    /// Log Analytics from there: a guard that rejects a credential and then prints it has moved the
    /// credential somewhere more widely readable than the configuration it came from. The message
    /// stays actionable without the value — it names the setting and says what a legal value is, and
    /// the operator can already see what they typed.</para>
    /// <para>An emulator connection string that is not the emulator's is a boot failure, and that is
    /// the guard that keeps a storage key out of configuration: the only shape that reaches a real
    /// account is <see cref="StorageAccount"/>, which is a name and carries no credential. The
    /// guard compares parsed values rather than searching the string —
    /// <see cref="IsEmulatorConnection"/> says exactly what it accepts and what it deliberately
    /// leaves unchecked.</para>
    /// </remarks>
    private static (string? Account, string? Emulator) ReadStorage(string? account, string? emulator)
    {
        string? trimmedAccount = string.IsNullOrWhiteSpace(account) ? null : account.Trim();
        string? trimmedEmulator = string.IsNullOrWhiteSpace(emulator) ? null : emulator.Trim();

        if (trimmedAccount is not null && trimmedEmulator is not null)
        {
            throw Malformed(
                StorageAccountKey,
                "<redacted>",
                $"'{StorageEmulatorKey}' is set as well, and which of the two the app would use is"
                + " then an accident of provider order rather than a decision");
        }

        if (trimmedAccount is not null
            && (trimmedAccount.Length is < 3 or > 24 || !trimmedAccount.All(IsLowerAlphanumeric)))
        {
            throw Malformed(
                StorageAccountKey,
                "<redacted>",
                "a storage account name is 3-24 lower-case letters and digits — a name, never a"
                + " connection string and never a key");
        }

        if (trimmedEmulator is not null && !IsEmulatorConnection(trimmedEmulator))
        {
            throw Malformed(
                StorageEmulatorKey,
                "<redacted>",
                $"this setting takes the emulator only — 'UseDevelopmentStorage=true' or a"
                + $" connection string for account '{EmulatorAccountName}'. A real account is"
                + $" reached through '{StorageAccountKey}' and the app's managed identity, so no"
                + " storage key is ever a service flag");
        }

        return (trimmedAccount, trimmedEmulator);
    }

    /// <summary>Whether a connection string names nothing but the storage emulator.</summary>
    /// <remarks>
    /// <para><b>Parsed, never searched.</b> A substring test passes strings that name something
    /// else entirely: <c>AccountName=devstoreaccount1prod</c> and <c>AccountName=devstoreaccount123</c>
    /// are both legal, registrable account names that contain
    /// <c>AccountName=devstoreaccount1</c>, and <c>XUseDevelopmentStorage=true</c> contains
    /// <c>UseDevelopmentStorage=true</c>. So the string is split into its <c>key=value</c> segments
    /// and the segment VALUES are compared — on the first <c>=</c> only, because an
    /// <c>AccountKey</c> is base64 and ends in padding.</para>
    /// <para><b>What is accepted, exactly.</b> Every segment must parse as <c>key=value</c>; the
    /// connection must name the emulator, as <c>UseDevelopmentStorage=true</c> or as
    /// <c>AccountName=</c><see cref="EmulatorAccountName"/>; no <c>AccountName</c> may name any
    /// other account; and an <c>AccountKey</c> may appear only beside the emulator account named in
    /// full, because Azurite's key is a published development value whereas a key sitting beside
    /// the <c>UseDevelopmentStorage=true</c> shorthand — which supplies that credential itself — is
    /// either dead weight or a smuggled one. A <c>SharedAccessSignature</c> is refused outright:
    /// the local loop has no use for one.</para>
    /// <para><b>What this does not check is the endpoint host.</b> A string may point
    /// <c>TableEndpoint</c> anywhere, which is what makes an Azurite on a non-default port
    /// reachable at all. That is not a way for a key to travel: the only credential such a string
    /// may carry is the emulator's own, and shared-key authentication signs the account name it was
    /// given, so a real service rejects it.</para>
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

            int separator = trimmed.IndexOf('=');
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

    /// <summary>The RFC 9110 <c>token</c> characters a header name is made of.</summary>
    private static bool IsTokenCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || "!#$%&'*+-.^_`|~".Contains(character, StringComparison.Ordinal);

    private static InvalidOperationException Malformed(string key, string? configured, string why) =>
        new($"{key}={configured ?? "<unset>"} is not usable: {why}.");
}
