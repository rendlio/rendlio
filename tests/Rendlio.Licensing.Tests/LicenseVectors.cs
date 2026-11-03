using System.Text.Json;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// One <c>spec/fixtures/LIC/</c> licence vector: the committed text, the verdict FS-15 §5 steps 1–6
/// must reach on it, the outcome §5 steps 7–9 must reach on it, and the recipe that mints it.
/// </summary>
/// <param name="Fixture">The registry id, <c>LIC/&lt;name&gt;</c>.</param>
/// <param name="Expected">The steps 1–6 verdict the committed text must produce.</param>
/// <param name="Outcome">The step 9 outcome, reached from an <em>explicit</em> source.</param>
/// <param name="Reason">Why, or <see cref="LicenseReason.None"/> when the outcome is Licensed.</param>
/// <param name="Mint">Builds a fresh instance of this vector; used only by regeneration.</param>
/// <param name="Intent">One line on what the vector exercises, for assertion messages.</param>
/// <remarks>
/// <see cref="Outcome"/> is stated for an explicit source because that is the side of §5 step 9's
/// asymmetry where a failure is visible as a failure: a discovered file that fails verification
/// degrades to <see cref="LicenseOutcomeKind.Evaluation"/> whatever went wrong, so a table written
/// against the discovered side would record the same value for a broken signature and a bad
/// audience. <c>LicenseResolverTests</c> asserts the degrade separately, once, on the vector §15
/// names for it.
/// </remarks>
internal sealed record LicenseVector(
    string Fixture,
    LicenseSignatureVerdict Expected,
    LicenseOutcomeKind Outcome,
    LicenseReason Reason,
    Func<string> Mint,
    string Intent)
{
    /// <summary>
    /// The claim FS-15 §5 step 7 refuses, for the vectors whose <see cref="Reason"/> is
    /// <see cref="LicenseReason.BadClaims"/>.
    /// </summary>
    internal string? Claim { get; init; }

    /// <summary>
    /// The instant §5 step 8b reads for this vector, or <see langword="null"/> when it must not
    /// read one at all.
    /// </summary>
    /// <remarks>
    /// Null for every vector but the trial pair, and asserted as such:
    /// <c>LicenseResolverTests.No_vector_but_a_trial_reads_the_clock</c> runs each of them against
    /// a clock that throws, which is the executable form of §6's "the only thing the clock is used
    /// for is trial expiry".
    /// </remarks>
    internal DateTimeOffset? At { get; init; }
}

/// <summary>
/// The vectors of FS-15 §15 — one home for "which fixture expects which verdict and which
/// outcome", read by the assertions and by the regeneration entry point alike.
/// </summary>
/// <remarks>
/// <para>
/// The table is the reason the two can never disagree. A fixture minted to one recipe and asserted
/// against another expectation is the classic way a vector suite goes quietly green, and it is
/// available whenever the recipe and the expectation are written in different files. That is why
/// the §5 steps 7–9 outcome joined this record rather than starting a second table beside it.
/// </para>
/// <para>
/// §15's two watermark rows are still absent: they are workbook fixtures with an
/// <c>expected.ir.json</c> golden, they belong to §9 rather than §5, and they arrive with the
/// watermark emitter.
/// </para>
/// </remarks>
internal static class LicenseVectors
{
    /// <summary>
    /// FS-15 §2's example payload, compacted — the happy path's claims.
    /// </summary>
    /// <remarks>
    /// Copied from the FS rather than invented, so the one fully-formed licence in the tree is the
    /// one the specification shows. §5 step 7 validates these claims; here they are simply
    /// the bytes under the signature.
    /// </remarks>
    internal const string ProfessionalPayload =
        """{"lic":"7c9e6679-7425-40de-944b-e07fc1f90ae7","sub":"ACME Industries AG","tier":"professional","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets"}""";

    /// <summary>
    /// The same claims with <c>tier</c> raised to <c>enterprise</c> — what a tamperer would want.
    /// </summary>
    internal const string UpgradedPayload =
        """{"lic":"7c9e6679-7425-40de-944b-e07fc1f90ae7","sub":"ACME Industries AG","tier":"enterprise","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets"}""";

    /// <summary>
    /// A trial issued 2025-05-01, with an <c>email</c> — §2's "typically trial" optional claim,
    /// which step 7 carries and does not validate.
    /// </summary>
    internal const string TrialActivePayload =
        """{"lic":"1f0b3c2d-4e5a-4b6c-8d7e-9f0a1b2c3d4e","sub":"Northwind Analytics Ltd","tier":"trial","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets","email":"ops@northwind.example"}""";

    /// <summary>A trial issued 2024-05-01 — a year before the pinned release date.</summary>
    internal const string TrialExpiredPayload =
        """{"lic":"2a1c4d3e-5f6b-4c7d-9e8f-0a1b2c3d4e5f","sub":"Contoso Reporting GmbH","tier":"trial","maintenance_until":"2027-05-01","iat":1714521600,"aud":"sheets"}""";

    /// <summary>Maintenance that ran out before <see cref="ReleaseDate"/> — §5 step 8a's rule.</summary>
    internal const string ExpiredMaintenancePayload =
        """{"lic":"3b2d5e4f-6a7c-4d8e-8f90-1b2c3d4e5f60","sub":"Fabrikam Systems SA","tier":"professional","maintenance_until":"2026-01-01","iat":1672531200,"aud":"sheets"}""";

    /// <summary>An <c>affiliates</c> claim on a tier §2 does not allow it on.</summary>
    internal const string AffiliatesOnProfessionalPayload =
        """{"lic":"4c3e6f50-7b8d-4e9f-90a1-2c3d4e5f6071","sub":"Tailspin Print BV","tier":"professional","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets","affiliates":["Tailspin Print Nord BV"]}""";

    /// <summary>
    /// The §15 row's three affiliates, one of which is not ASCII.
    /// </summary>
    /// <remarks>
    /// §2 calls <c>sub</c> and each affiliate an "exact legal entity name", and a great many of
    /// those are not ASCII. The licence text stays ASCII regardless — base64url of the UTF-8
    /// payload — so this costs the file format nothing and is the only vector that would notice a
    /// claim reader that had decoded the payload as anything but UTF-8.
    /// </remarks>
    internal const string EnterpriseAffiliatesPayload =
        """{"lic":"5d4f7061-8c9e-4f0a-a1b2-3d4e5f607182","sub":"Litware Holding AG","tier":"enterprise","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets","affiliates":["Litware Nord AG","Litware Süd AG","Litware Ost AG"]}""";

    /// <summary>A licence for every Rendlio engine — §2's cross-engine audience.</summary>
    internal const string AudSuitePayload =
        """{"lic":"6e508172-9daf-4a1b-b2c3-4e5f60718293","sub":"Adventure Works Group","tier":"professional","maintenance_until":"2027-05-01","iat":1746057600,"aud":"suite"}""";

    /// <summary>
    /// A genuinely signed licence for an audience this engine does not answer to.
    /// </summary>
    /// <remarks>
    /// The audience is a plausible sibling engine rather than nonsense, because that is the case
    /// §2's rule exists for: the licence is real, the signature is this key's, and the only thing
    /// wrong with it is that it was not sold for this product.
    /// </remarks>
    internal const string AudUnknownPayload =
        """{"lic":"7f619283-aeb0-4b2c-83d4-5f60718293a4","sub":"Proseware Editions","tier":"professional","maintenance_until":"2027-05-01","iat":1746057600,"aud":"words"}""";

    /// <summary>The licence §4 item 2 carries in the variable itself.</summary>
    internal const string EnvRawJwsPayload =
        """{"lic":"80728394-bfc1-4c3d-94e5-60718293a4b5","sub":"Wingtip Toys Inc","tier":"founding","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets"}""";

    /// <summary>The licence §4 item 2 reaches through a path in the variable.</summary>
    internal const string EnvPathPayload =
        """{"lic":"918394a5-c0d2-4d4e-85f6-718293a4b5c6","sub":"Woodgrove Bank NV","tier":"early_access","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets"}""";

    /// <summary>The claims under the wrong-typ header of the discovered-invalid vector.</summary>
    internal const string DiscoveredInvalidPayload =
        """{"lic":"a294a5b6-d1e3-4e5f-9607-8293a4b5c6d7","sub":"Humongous Insurance AB","tier":"professional","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets"}""";

    /// <summary>
    /// A protected header that is a JWS in every respect but its media type — <c>typ: "JWT"</c>,
    /// which §1 does not accept.
    /// </summary>
    internal const string JwtHeader =
        $$"""{"alg":"{{LicenseSignatureVerifier.Algorithm}}","kid":"{{TestKeys.Kid}}","typ":"JWT"}""";

    /// <summary>The full §15 happy path: a well-formed licence signed by a trusted kid.</summary>
    internal const string ValidProfessional = "LIC/valid-professional";

    /// <summary>A valid licence with one bit of its signature flipped.</summary>
    internal const string BadSignature = "LIC/bad-signature";

    /// <summary>A genuinely signed licence naming a kid this build does not carry.</summary>
    internal const string UnknownKid = "LIC/unknown-kid";

    /// <summary>A valid licence whose payload was edited after signing.</summary>
    internal const string TamperedPayload = "LIC/tampered-payload";

    /// <summary>An HS256 forgery keyed with the verifier's own public point.</summary>
    internal const string AlgSubstitution = "LIC/alg-substitution";

    /// <summary>A trial licence read at the last instant §5 step 8b still calls current.</summary>
    internal const string TrialActive = "LIC/trial-active";

    /// <summary>A trial licence read one second past §5 step 8b's boundary.</summary>
    internal const string TrialExpired = "LIC/trial-expired";

    /// <summary>A licence whose maintenance window closed before this build was released.</summary>
    internal const string ExpiredMaintenance = "LIC/expired-maintenance";

    /// <summary>An <c>affiliates</c> claim on a professional licence.</summary>
    internal const string AffiliatesOnProfessional = "LIC/affiliates-on-professional";

    /// <summary>An enterprise licence covering three named entities.</summary>
    internal const string EnterpriseAffiliates = "LIC/enterprise-affiliates";

    /// <summary>A suite-scoped licence — <c>aud: "suite"</c>.</summary>
    internal const string AudSuite = "LIC/aud-suite";

    /// <summary>A licence for an audience this engine does not answer to.</summary>
    internal const string AudUnknown = "LIC/aud-unknown";

    /// <summary>A broken <c>Rendlio.Sheets.license</c>, for the §5 step 9 degrade.</summary>
    internal const string DiscoveredInvalidFile = "LIC/discovered-invalid-file";

    /// <summary>A licence carried in <c>RENDLIO_LICENSE</c> itself.</summary>
    internal const string EnvRawJws = "LIC/env-raw-jws";

    /// <summary>A licence reached through a path in <c>RENDLIO_LICENSE</c>.</summary>
    internal const string EnvPath = "LIC/env-path";

    /// <summary>
    /// The release date every outcome in this table is stated against — FS-15 §7 item 1's own
    /// example.
    /// </summary>
    /// <remarks>
    /// Not <c>RendlioBuild.DevelopmentReleaseDate</c>, which is what the suite's own build carries:
    /// <c>1970-01-01</c> is before every <c>maintenance_until</c> that will ever be minted, so §5
    /// step 8a's branch is unreachable on a development build and <see cref="ExpiredMaintenance"/>
    /// could not be a vector at all. That is §7 item 4 working as designed, and it is why
    /// <c>LicenseResolver.Resolve</c>'s internal overload takes the date.
    /// </remarks>
    internal static DateOnly ReleaseDate { get; } = new(2026, 8, 19);

    /// <summary>Every vector §15 names for the verification path, in the order §15 lists them.</summary>
    internal static IReadOnlyList<LicenseVector> All { get; } =
    [
        new(
            ValidProfessional,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Licensed,
            LicenseReason.None,
            static () => LicenseMinter.Mint(ProfessionalPayload),
            "FS-15 §2's example claims, signed by the §3 rule 5 test key"),
        new(
            TrialActive,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Licensed,
            LicenseReason.None,
            static () => LicenseMinter.Mint(TrialActivePayload),
            "a trial at exactly iat+30d — §5 step 8b's boundary, on the current side")
        {
            At = TrialBoundary(TrialActivePayload),
        },
        new(
            TrialExpired,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Evaluation,
            LicenseReason.TrialExpired,
            static () => LicenseMinter.Mint(TrialExpiredPayload),
            "a trial one second past iat+30d — §5 step 8b refuses")
        {
            At = TrialBoundary(TrialExpiredPayload).AddSeconds(1),
        },
        new(
            ExpiredMaintenance,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Evaluation,
            LicenseReason.MaintenanceExpired,
            static () => LicenseMinter.Mint(ExpiredMaintenancePayload),
            "maintenance_until before this build's release date — §5 step 8a, never Invalid"),
        new(
            BadSignature,
            LicenseSignatureVerdict.BadSignature,
            LicenseOutcomeKind.Invalid,
            LicenseReason.BadSignature,
            static () => LicenseMinter.FlipSignatureBit(LicenseMinter.Mint(ProfessionalPayload)),
            "one flipped signature bit — §5 step 6 refuses"),
        new(
            UnknownKid,
            LicenseSignatureVerdict.UnknownKid,
            LicenseOutcomeKind.Invalid,
            LicenseReason.UnknownKid,
            static () => LicenseMinter.Mint(TestKeys.UntrustedKid, ProfessionalPayload),
            "a real signature under a kid the table does not carry — §5 step 5 refuses first"),
        new(
            TamperedPayload,
            LicenseSignatureVerdict.BadSignature,
            LicenseOutcomeKind.Invalid,
            LicenseReason.BadSignature,
            static () => LicenseMinter.ReplacePayload(
                LicenseMinter.Mint(ProfessionalPayload),
                UpgradedPayload),
            "tier raised to enterprise after signing — §5 step 6 refuses"),
        new(
            AlgSubstitution,
            LicenseSignatureVerdict.BadHeader,
            LicenseOutcomeKind.Invalid,
            LicenseReason.BadHeader,
            static () => LicenseMinter.ForgeHs256(TestKeys.Kid, ProfessionalPayload),
            "an HS256 forgery — §5 step 4 refuses before any signature is looked at"),
        new(
            AffiliatesOnProfessional,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Invalid,
            LicenseReason.BadClaims,
            static () => LicenseMinter.Mint(AffiliatesOnProfessionalPayload),
            "affiliates on a tier §2 forbids them on — bad-claims:affiliates")
        {
            Claim = LicenseClaimsReader.Affiliates,
        },
        new(
            EnterpriseAffiliates,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Licensed,
            LicenseReason.None,
            static () => LicenseMinter.Mint(EnterpriseAffiliatesPayload),
            "three affiliates on the one tier §2 allows them on"),
        new(
            AudSuite,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Licensed,
            LicenseReason.None,
            static () => LicenseMinter.Mint(AudSuitePayload),
            "aud: suite — the cross-engine audience §2 says a verifier accepts"),
        new(
            AudUnknown,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Invalid,
            LicenseReason.BadClaims,
            static () => LicenseMinter.Mint(AudUnknownPayload),
            "an audience this engine does not answer to — bad-claims:aud")
        {
            Claim = LicenseClaimsReader.Audience,
        },
        new(
            DiscoveredInvalidFile,
            LicenseSignatureVerdict.BadHeader,
            LicenseOutcomeKind.Invalid,
            LicenseReason.BadHeader,
            static () => LicenseMinter.MintWithHeader(JwtHeader, DiscoveredInvalidPayload),
            "a JWT saved as a licence — broken in the ordinary way a discovered file is"),
        new(
            EnvRawJws,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Licensed,
            LicenseReason.None,
            static () => LicenseMinter.Mint(EnvRawJwsPayload),
            "the licence RENDLIO_LICENSE carries in the variable itself (§4 item 2)"),
        new(
            EnvPath,
            LicenseSignatureVerdict.Valid,
            LicenseOutcomeKind.Licensed,
            LicenseReason.None,
            static () => LicenseMinter.Mint(EnvPathPayload),
            "the licence RENDLIO_LICENSE reaches through a path (§4 item 2)"),
    ];

    /// <summary>The vectors as xUnit theory data.</summary>
    /// <returns>One row per vector, carrying its fixture id.</returns>
    /// <remarks>
    /// The id rather than the record, so a failing row names <c>LIC/tampered-payload</c> in the
    /// runner instead of a type name, and so the theory's own data is something REG005's scan can
    /// see. <see cref="Of"/> resolves it back.
    /// </remarks>
    public static TheoryData<string> Fixtures()
    {
        TheoryData<string> data = [];
        foreach (LicenseVector vector in All)
        {
            data.Add(vector.Fixture);
        }

        return data;
    }

    /// <summary>The vector with this fixture id.</summary>
    /// <param name="fixture">The registry id.</param>
    /// <returns>The vector.</returns>
    internal static LicenseVector Of(string fixture) =>
        All.Single(vector => string.Equals(vector.Fixture, fixture, StringComparison.Ordinal));

    /// <summary>
    /// The instant FS-15 §5 step 8b calls the last current one for a trial payload: <c>iat</c> plus
    /// 30 days, computed from the payload rather than written out beside it.
    /// </summary>
    /// <param name="payload">The trial's claims, as compact JSON.</param>
    /// <returns>The boundary instant.</returns>
    /// <remarks>
    /// Derived, so the pair of vectors cannot drift from the <c>iat</c> they are minted with — a
    /// hand-written instant is exactly the second copy of one fact this whole table exists to
    /// avoid. It reads the claim out of the payload string for the same reason the vector's own
    /// text is read off disk rather than assumed.
    /// </remarks>
    private static DateTimeOffset TrialBoundary(string payload)
    {
        using var claims = JsonDocument.Parse(payload);

        return DateTimeOffset
            .FromUnixTimeSeconds(claims.RootElement.GetProperty(LicenseClaimsReader.IssuedAt).GetInt64())
            .AddDays(LicenseClaims.TrialDays);
    }
}
