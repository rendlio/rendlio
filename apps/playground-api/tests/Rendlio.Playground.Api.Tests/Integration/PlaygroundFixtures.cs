namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// The FS-16 §13 fixture table, as identifiers this assembly can be held to.
/// </summary>
/// <remarks>
/// <para>Fifteen rows, in the order the FS lists them. The identifiers are the FS's own and are
/// <b>never</b> renamed — they are how an ops runbook, a promote gate and a test result name the same
/// thing. <c>FixtureLedgerTests</c> is what stops the list drifting: every id here has a directory under
/// <c>Integration/fixtures/</c> carrying the row quoted verbatim, and every id is claimed by at least
/// one test class in this assembly — asserted in all three directions.</para>
/// <para><b>The fixture ids carry no bytes.</b> A §13 row is a scenario — an upload, a stub hook, a
/// clock — and the bytes it needs are composed in code (<see cref="StubCliBinary"/>,
/// <see cref="ConversionHarness"/>) rather than committed as binaries. The directory holds the row's
/// text and the argument for how it is driven, which is what the lane's fixture-debt rule asks for:
/// this suite IS the lane's fixture ledger, and a row with no README is a row nobody wrote down.
/// Two rows will acquire real bytes at swap day — see <see cref="HostileZipbomb"/> and
/// <see cref="TimeoutFile"/>.</para>
/// </remarks>
internal static class PlaygroundFixtures
{
    /// <summary>
    /// The trait every row in this suite carries, so the whole suite is one <c>--filter</c>
    /// expression.
    /// </summary>
    /// <remarks>
    /// <c>dotnet test apps/apps.sln --filter "Suite=integration"</c> is the promote gate's selection:
    /// the ops workflow that moves <c>play-staging</c> to <c>play-prod</c> runs exactly these rows and
    /// nothing else. A trait rather than a separate assembly because a separate assembly under
    /// <c>apps/playground-api/</c> would be a new project directory, and every one of the 44
    /// <c>spec/dependency-policy.json</c> rows this lane's pin group serves would have to name it
    /// (<c>tools/licence-gate.Tests</c>) — an engine-tree edit this lane may not make.
    /// </remarks>
    internal const string SuiteTraitName = "Suite";

    /// <summary>The value <see cref="SuiteTraitName"/> carries.</summary>
    internal const string SuiteTraitValue = "integration";

    /// <summary>The trait naming which §13 row a class answers.</summary>
    /// <remarks>
    /// One class may carry several — the refusal rows share a ladder — and one row may be carried by
    /// several classes. What <c>FixtureLedgerTests</c> requires is only that every id is carried by at
    /// least one, because an id nothing claims is a row nothing runs.
    /// </remarks>
    internal const string RowTraitName = "Fixture";

    /// <summary>"Full happy path with a 3-page workbook".</summary>
    internal const string HappyBasic = "play-happy-basic";

    /// <summary>"Password-protected xlsx (CFB wrapper)".</summary>
    internal const string EncryptedCfb = "play-encrypted-cfb";

    /// <summary>"11 MB upload".</summary>
    internal const string Oversized11Mb = "play-oversized-11mb";

    /// <summary><c>.docx</c> bytes renamed <c>.xlsx</c>.</summary>
    internal const string RenamedZip = "play-renamed-zip";

    /// <summary>".xlsm containing vbaProject.bin".</summary>
    internal const string XlsmWithVba = "play-xlsm-with-vba";

    /// <summary>
    /// "FS-01 zip-bomb fixture" — driven by the stub hook <c>PLAY_STUB_EXIT=4</c> until swap day.
    /// </summary>
    /// <remarks>
    /// The real fixture lives in <c>spec/fixtures/SEC/</c>, which is the engine's tree and read-only
    /// to this lane (apps/README.md rule 1, and the OPEN-B ruling). Until a CLI that detects a zip
    /// bomb exists there is no binary that would make the stub exit 4 on its own merits, so the hook
    /// stands in for the file and the WORKER's half of the row — exit 4 becomes
    /// <c>failed/resource_limit</c>, the consumer survives, the tmpfs is cleaned — is asserted in
    /// full. At swap day the hook is replaced by the file and no assertion changes.
    /// </remarks>
    internal const string HostileZipbomb = "play-hostile-zipbomb";

    /// <summary>
    /// "Pathological layout file" — driven by <c>PLAY_STUB_SLEEP_MS</c> against a shortened
    /// <c>--timeout</c> until swap day.
    /// </summary>
    /// <remarks>
    /// Same standing as <see cref="HostileZipbomb"/>. The 90-second hard kill the row names is
    /// asserted as the deployed default rather than waited out — see the row's own README.
    /// </remarks>
    internal const string TimeoutFile = "play-timeout-file";

    /// <summary>"Bad token (mocked siteverify)".</summary>
    internal const string TurnstileInvalid = "play-turnstile-invalid";

    /// <summary>"11th POST in one hour from one IP".</summary>
    internal const string RateLimit11Th = "play-rate-limit-11th";

    /// <summary>"Worker crash injection ×4 dequeues".</summary>
    internal const string PoisonMessage = "play-poison-message";

    /// <summary>"Blobs aged &gt; 60 min".</summary>
    internal const string TtlCleanup = "play-ttl-cleanup";

    /// <summary>"done + email option (Postmark mocked)".</summary>
    internal const string EmailFlow = "play-email-flow";

    /// <summary>"GET /v1/samples, incl. with <c>PLAY_ENABLED=false</c>".</summary>
    internal const string SamplesGallery = "play-samples-gallery";

    /// <summary>"POST /v1/diagnose happy path".</summary>
    internal const string DiagnosePrivacy = "play-diagnose-privacy";

    /// <summary>"POST with <c>PLAY_ENABLED=false</c>".</summary>
    internal const string KillswitchBody = "play-killswitch-body";

    /// <summary>Where the row directories live, relative to the lane root.</summary>
    internal const string RelativeRoot = "tests/Rendlio.Playground.Api.Tests/Integration/fixtures";

    /// <summary>The row every fixture directory's README opens with.</summary>
    internal const string ReadmeHeading = "# FS-16 §13 fixture ";

    /// <summary>The fifteen ids, in the order FS-16 §13 lists them.</summary>
    /// <remarks>
    /// Ordered rather than a set, because the ledger's README is generated against this order and a
    /// reader comparing the two documents should not have to sort.
    /// </remarks>
    internal static readonly IReadOnlyList<string> All =
    [
        HappyBasic,
        EncryptedCfb,
        Oversized11Mb,
        RenamedZip,
        XlsmWithVba,
        HostileZipbomb,
        TimeoutFile,
        TurnstileInvalid,
        RateLimit11Th,
        PoisonMessage,
        TtlCleanup,
        EmailFlow,
        SamplesGallery,
        DiagnosePrivacy,
        KillswitchBody,
    ];

    /// <summary>The two rows a stub hook stands in for until swap day.</summary>
    /// <remarks>
    /// Named as a set so the README's swap-day paragraph and the ledger assertion that checks it
    /// cannot name different rows.
    /// </remarks>
    internal static readonly IReadOnlyList<string> StubHookRows = [HostileZipbomb, TimeoutFile];

    /// <summary>The fixture tree's absolute path.</summary>
    internal static string Root { get; } = LaneFiles.Absolute(RelativeRoot);

    /// <summary>One row's directory.</summary>
    /// <param name="id">A member of <see cref="All"/>.</param>
    /// <returns>The absolute path, which may not exist.</returns>
    internal static string DirectoryOf(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return Path.Combine(Root, id);
    }

    /// <summary>One row's README, newlines normalised to <c>\n</c>.</summary>
    /// <param name="id">A member of <see cref="All"/>.</param>
    /// <returns>The text.</returns>
    /// <exception cref="FileNotFoundException">The row has no README.</exception>
    internal static string ReadmeOf(string id) =>
        File.ReadAllText(Path.Combine(DirectoryOf(id), "README.md"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
}
