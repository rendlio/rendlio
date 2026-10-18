namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// How this suite supplies <c>PLAY_*</c> configuration to a host: an in-memory map over a floor that
/// names every one of them, so the machine running the suite cannot decide a row.
/// </summary>
/// <remarks>
/// <para><b>Why a floor is needed at all.</b> <see cref="EmailJobHost.Build"/> goes through
/// <c>Host.CreateApplicationBuilder</c>, which adds the environment-variable provider before the
/// suite's own source is layered on top. A key the in-memory source does not name therefore falls
/// through to the developer's environment — and since RE-442 that is no longer a cosmetic difference:
/// <c>PLAY_STORAGE_ACCOUNT</c> and <c>PLAY_STORAGE_EMULATOR</c> decide whether
/// <see cref="Storage.IEmailQueue"/> is the Azure adapter or the throwing stub, so an export the suite
/// does not shadow changes what the rows are testing.</para>
/// <para><b>Measured, not feared.</b> With <c>PLAY_STORAGE_ACCOUNT=placeholderstorage</c> exported —
/// documented in this lane's README as a configuration knob — three rows in
/// <c>HostCompositionTests</c> and three in <c>AzureEmailQueueRoundTripTests</c> failed on this HEAD
/// before this floor existed. The sibling lane measured the same class of failure from the other
/// direction and wrote it down on
/// <c>Rendlio.Playground.Api.Tests.PlaygroundServer.ConfigurationWithoutAmbientStorage</c>; this is
/// that helper's conclusion, applied to this job's five settings.</para>
/// <para><b>It names all five, not just the two that decide a port.</b> A row that passes its own
/// dictionary loses the shadowing the default one used to provide, so an ambient
/// <c>PLAY_EMAIL_POISON_DEQUEUES</c> or <c>PLAY_EMAIL_FROM</c> that does not parse fails the boot
/// in a row whose subject is storage. The exposure is the same shape whichever key carries it, so
/// the floor is the whole set of keys <see cref="EmailJobSettings.Read"/> looks at.</para>
/// <para><b>Both storage keys, even when a caller names one of them.</b> Naming the emulator is not
/// saying the account is absent, and the pair is a boot failure ("which of the two the job would use
/// is an accident of provider order") — so a row that configured only the emulator would fail on a
/// machine exporting the account, and the reverse.</para>
/// <para><b><see cref="string.Empty"/> is how "unset" is spelled to the reader.</b> Every one of
/// these values reaches <c>string.IsNullOrWhiteSpace</c> in <see cref="EmailJobSettings.Read"/>, so a
/// floored key composes exactly what a clean machine composes: the FS-16 default, or no storage. It
/// is a floor and not a ceiling — the caller's entries are applied over it, so a row that does mean
/// to configure something still gets what it asked for, including a deliberate <see langword="null"/>
/// (which shadows the environment provider just as an empty value does).</para>
/// <para><b>The provider token is deliberately not floored.</b> Every row that builds a host already
/// names <c>POSTMARK_SERVER_TOKEN</c> — with a value, or with <see langword="null"/> in the one row
/// whose subject is a missing token — and a floor for it would make "missing" mean two things in the
/// same file.</para>
/// </remarks>
internal static class HostConfiguration
{
    /// <summary>The <c>PLAY_*</c> keys this job reads, floored so none can arrive ambiently.</summary>
    /// <param name="settings">The row's own configuration, applied over the floor.</param>
    /// <returns>The configuration to hand to <c>AddInMemoryCollection</c>.</returns>
    internal static Dictionary<string, string?> WithoutAmbientSettings(
        IEnumerable<KeyValuePair<string, string?>>? settings = null)
    {
        Dictionary<string, string?> configuration = new(StringComparer.Ordinal)
        {
            [EmailJobSettings.StorageAccountKey] = string.Empty,
            [EmailJobSettings.StorageEmulatorKey] = string.Empty,
            [EmailJobSettings.EmailsQueueKey] = string.Empty,
            [EmailJobSettings.FromKey] = string.Empty,
            [EmailJobSettings.PoisonDequeuesKey] = string.Empty,
        };

        foreach ((string key, string? value) in settings ?? [])
        {
            configuration[key] = value;
        }

        return configuration;
    }
}
