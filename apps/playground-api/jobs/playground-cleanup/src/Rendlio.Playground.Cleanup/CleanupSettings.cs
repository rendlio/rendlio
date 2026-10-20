using System.Globalization;
using Azure.Core;
using Azure.Storage.Blobs;

namespace Rendlio.Playground.Cleanup;

/// <summary>
/// The job's switches, read from the environment once at start-up and validated there.
/// </summary>
/// <remarks>
/// <para>Every name is in the <c>PLAY_*</c> namespace: <c>RENDLIO_*</c> is the engine's family
/// (FS-00 §2, FS-10 §7) and this lane's operational flags are ops-internal (apps/README.md, "The
/// <c>PLAY_*</c> environment namespace"). None of them is a secret.
/// <see cref="StorageConnectionKey"/> is the one that could become one, which is why it is
/// refused outright in the deployed shape — see below.</para>
/// <para><b>Two connection shapes, exactly one of them set.</b> With
/// <see cref="StorageAccountKey"/> set, the endpoint is built from the account name and
/// authenticated with the injected <see cref="TokenCredential"/> — the job's managed identity, no
/// key anywhere, which is what FS-16 asks for and what the account's
/// <c>allowSharedKeyAccess: false</c> makes the only option. The developer loop takes the other
/// branch, Azurite over <c>UseDevelopmentStorage=true</c>. Both set, or neither, fails the start
/// rather than picking one.</para>
/// <para><b>Why the TTL has a ceiling and not only a floor.</b> FS-16 §6 states the retention as
/// "≤ 1 h" and AZURE-CI-WIRING §8 as "deleting blobs older than 60 min" — an upper bound on how
/// long an uploaded workbook may survive, not a tunable. A <c>PLAY_TTL_MINUTES</c> of 120 would
/// keep the job green while quietly doubling the window the spec promises, so it is refused at
/// start-up instead. Loud, and one edit to relax if FS-16 ever moves the bound.</para>
/// </remarks>
internal sealed class CleanupSettings
{
    /// <summary>The storage account holding the FS-16 §6 containers. The deployed shape.</summary>
    internal const string StorageAccountKey = "PLAY_STORAGE_ACCOUNT";

    /// <summary>
    /// A full storage connection string. <b>Development only</b> — Azurite's
    /// <c>UseDevelopmentStorage=true</c> and the lane's own test runs. The deployed account has
    /// no shared key to put here.
    /// </summary>
    internal const string StorageConnectionKey = "PLAY_STORAGE_CONNECTION";

    /// <summary>How old a blob must be before it is deleted, in minutes.</summary>
    internal const string TtlMinutesKey = "PLAY_TTL_MINUTES";

    /// <summary>FS-16 §6's retention window, and the Bicep seed default.</summary>
    internal const int DefaultTtlMinutes = 60;

    /// <summary>The largest window FS-16 §6's "≤ 1 h" permits.</summary>
    internal const int MaximumTtlMinutes = 60;

    /// <summary>The public cloud's Blob Storage endpoint suffix.</summary>
    private const string PublicCloudBlobSuffix = "blob.core.windows.net";

    private CleanupSettings(string? accountName, string? connectionString, TimeSpan ttl)
    {
        AccountName = accountName;
        ConnectionString = connectionString;
        Ttl = ttl;
    }

    /// <summary>The storage account name, or <see langword="null"/> on the development branch.</summary>
    internal string? AccountName { get; }

    /// <summary>The development connection string, or <see langword="null"/> on the deployed branch.</summary>
    internal string? ConnectionString { get; }

    /// <summary>How old a blob must be before this job deletes it.</summary>
    internal TimeSpan Ttl { get; }

    /// <summary>Whether the deployed, keyless branch is configured.</summary>
    internal bool UsesManagedIdentity => AccountName is not null;

    /// <summary>Reads and validates the job's settings.</summary>
    /// <param name="read">Reads one environment variable; <see langword="null"/> when unset.</param>
    /// <returns>The validated settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="read"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A value is missing, malformed or contradictory.</exception>
    internal static CleanupSettings Read(Func<string, string?> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        string? account = Trimmed(read(StorageAccountKey));
        string? connection = Trimmed(read(StorageConnectionKey));

        if (account is not null && connection is not null)
        {
            throw new InvalidOperationException(
                $"{StorageAccountKey} and {StorageConnectionKey} are both set. They are the two"
                + " connection shapes and exactly one may be configured: the account name is the"
                + " deployed, managed-identity shape; the connection string is the Azurite"
                + " developer loop.");
        }

        if (account is null && connection is null)
        {
            throw new InvalidOperationException(
                $"neither {StorageAccountKey} nor {StorageConnectionKey} is set, so there is no"
                + " storage to sweep. Set the account name in the deployed shape, or"
                + $" {StorageConnectionKey}=UseDevelopmentStorage=true against a local Azurite.");
        }

        if (account is not null)
        {
            ValidateAccountName(account);
        }

        return new CleanupSettings(account, connection, ReadTtl(read(TtlMinutesKey)));
    }

    /// <summary>
    /// The blob service client for the configured shape, on a pinned service API version.
    /// </summary>
    /// <param name="credential">
    /// The credential the deployed shape authenticates with. Never touched on the connection-string
    /// path, so a developer loop needs no resolvable credential.
    /// </param>
    /// <returns>The client.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="credential"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The configured connection string is not one the storage SDK can parse. Thrown as the same
    /// type <see cref="Read"/> throws, because it is the same kind of failure: a setting the job
    /// cannot start on, decided before any request leaves the process.
    /// </exception>
    internal BlobServiceClient CreateClient(TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);

        BlobClientOptions options = new(BlobTtlCleaner.ServiceVersion);

        // A shorter retry train than the SDK's default (5 retries, up to a 60-second delay), and the
        // reason is the schedule: the next run is fifteen minutes away and will sweep exactly the
        // same blobs, so a job that spends ninety seconds insisting on a storage account that is
        // down has bought nothing and only made its own failure slower to see. Three attempts absorb
        // a transient 503; anything longer-lived is the next run's problem.
        options.Retry.MaxRetries = 3;
        options.Retry.Delay = TimeSpan.FromMilliseconds(500);
        options.Retry.MaxDelay = TimeSpan.FromSeconds(4);

        if (UsesManagedIdentity)
        {
            // ValidateAccountName already ran, in Read, so the endpoint below is well-formed by
            // construction and this branch has nothing left to refuse.
            return new BlobServiceClient(
                new Uri(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "https://{0}.{1}",
                        AccountName,
                        PublicCloudBlobSuffix)),
                credential,
                options);
        }

        try
        {
            return new BlobServiceClient(ConnectionString, options);
        }
        catch (FormatException unparsable)
        {
            throw Unparsable(unparsable);
        }
        catch (ArgumentException unparsable)
        {
            throw Unparsable(unparsable);
        }
    }

    /// <summary>Whitespace-only and unset are the same thing: not configured.</summary>
    private static string? Trimmed(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static TimeSpan ReadTtl(string? configured)
    {
        string value = Trimmed(configured) ?? DefaultTtlMinutes.ToString(CultureInfo.InvariantCulture);

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes))
        {
            throw Malformed(TtlMinutesKey, configured, "not a whole number of minutes");
        }

        if (minutes <= 0)
        {
            // Zero would delete a blob the instant it was listed, which is not a shorter retention
            // but a race with every conversion in flight.
            throw Malformed(TtlMinutesKey, configured, "must be at least 1 minute");
        }

        if (minutes > MaximumTtlMinutes)
        {
            throw Malformed(
                TtlMinutesKey,
                configured,
                $"must be at most {MaximumTtlMinutes} minutes — FS-16 §6 states the retention as"
                + " an upper bound ('≤ 1 h'), so a longer window is a change to the spec rather"
                + " than to this setting");
        }

        return TimeSpan.FromMinutes(minutes);
    }

    /// <summary>
    /// A storage account name is 3–24 characters, lower-case letters and digits only. Checked here
    /// so a typo fails the start-up rather than producing a plausible endpoint that resolves to
    /// somebody else's account.
    /// </summary>
    private static void ValidateAccountName(string account)
    {
        if (account.Length is < 3 or > 24)
        {
            throw Malformed(StorageAccountKey, account, "a storage account name is 3-24 characters");
        }

        foreach (char character in account)
        {
            if (character is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                continue;
            }

            throw Malformed(
                StorageAccountKey,
                account,
                "a storage account name is lower-case letters and digits only");
        }
    }

    /// <summary>
    /// The one refusal that names no value.
    /// </summary>
    /// <remarks>
    /// <para>A connection string is the single <c>PLAY_*</c> setting that can carry a key, so unlike
    /// every other refusal in this file it is reported by the <em>kind</em> of failure and the key it
    /// came from — never by what was configured. The SDK's own message is not repeated either, for
    /// the same reason: it is free to quote the input it was handed.</para>
    /// <para>The types are measured against <c>Azure.Storage.Blobs</c> 12.29.1, not assumed. A value
    /// that is not a settings list at all, and one that is but names no usable combination —
    /// <c>UseDevelopmentStorage=ture</c>, an ordinary typo, is the second — arrive as
    /// <see cref="FormatException"/>; an empty account name arrives as
    /// <see cref="ArgumentNullException"/>. A well-formed string whose key is wrong throws nothing
    /// here and fails later as a storage error, which is the correct side of the line: that one
    /// needs a request to find out.</para>
    /// </remarks>
    private static InvalidOperationException Unparsable(Exception cause) =>
        new(
            $"{StorageConnectionKey} is not a connection string the storage SDK can parse"
            + $" ({cause.GetType().Name}). The value is deliberately not repeated here: it is the"
            + " one setting that can carry a key.",
            cause);

    private static InvalidOperationException Malformed(string key, string? configured, string why) =>
        new($"{key}={configured ?? "<unset>"} is not usable: {why}.");
}
