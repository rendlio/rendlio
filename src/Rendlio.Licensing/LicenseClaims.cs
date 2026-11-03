namespace Rendlio.Licensing;

/// <summary>
/// A licence's payload after FS-15 §5 step 7 has validated every claim of the §2 table.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Only step 7 builds one.</strong> The constructor is internal, so a
/// <see cref="LicenseClaims"/> in a caller's hands is always a claim set that came out of a
/// signature that verified and a validation that passed — there is no way to compose one from
/// values a file merely asserted. Same argument, and the same shape, as
/// <c>LicenseSignatureResult</c>.
/// </para>
/// <para>
/// <strong>Parsed, not echoed.</strong> <c>lic</c> arrives as a <see cref="Guid"/>,
/// <c>maintenance_until</c> as a <see cref="DateOnly"/> and <c>tier</c> as a
/// <see cref="LicenseTier"/>, because §5 step 7 has already required each to parse — carrying the
/// strings on would invite a second, laxer parse downstream. <see cref="IssuedAt"/> stays the raw
/// Unix second the claim holds, with <see cref="IssuedAtUtc"/> beside it, so the value
/// <c>license info</c> renders and the value §5 step 8b does arithmetic on are the same number.
/// </para>
/// <para>
/// <strong>What is not here.</strong> Nothing about the file this came from, and nothing about
/// whether the licence covers this build: the source is <see cref="LicenseSource"/>'s and the
/// release-date and trial rules are §5 step 8's, which produce an outcome rather than a claim.
/// This type is only what the payload said, once the payload was allowed to say it.
/// </para>
/// </remarks>
public sealed record LicenseClaims
{
    /// <summary>FS-15 §2's <c>sub</c> bound: "1–200 characters".</summary>
    public const int MaximumSubjectLength = 200;

    /// <summary>FS-15 §2's <c>affiliates</c> entry bound: each 1–200 chars.</summary>
    public const int MaximumAffiliateLength = 200;

    /// <summary>FS-15 §2's <c>affiliates</c> count bound: 1–1000 entries (§17 OPEN-4 revisits it).</summary>
    public const int MaximumAffiliates = 1000;

    /// <summary>FS-15 §8.1's trial window, in days — the one §5 step 8b measures.</summary>
    public const int TrialDays = 30;

    /// <summary>Builds a validated claim set. FS-15 §5 step 7 is the only caller.</summary>
    /// <param name="id">The <c>lic</c> claim, parsed.</param>
    /// <param name="subject">The <c>sub</c> claim, verbatim.</param>
    /// <param name="tier">The <c>tier</c> claim, parsed.</param>
    /// <param name="maintenanceUntil">The <c>maintenance_until</c> claim, parsed.</param>
    /// <param name="issuedAt">The <c>iat</c> claim, in Unix seconds.</param>
    /// <param name="audience">The <c>aud</c> claim, verbatim.</param>
    /// <param name="affiliates">The <c>affiliates</c> claim, or empty when it is absent.</param>
    /// <param name="email">The <c>email</c> claim, or <see langword="null"/> when it is absent.</param>
    internal LicenseClaims(
        Guid id,
        string subject,
        LicenseTier tier,
        DateOnly maintenanceUntil,
        long issuedAt,
        string audience,
        IReadOnlyList<string> affiliates,
        string? email)
    {
        Id = id;
        Subject = subject;
        Tier = tier;
        MaintenanceUntil = maintenanceUntil;
        IssuedAt = issuedAt;
        Audience = audience;
        Affiliates = affiliates;
        Email = email;
    }

    /// <summary>The <c>lic</c> claim: the licence id, used in support and reissue workflows.</summary>
    public Guid Id { get; }

    /// <summary>
    /// The <c>sub</c> claim: the licensee's exact legal entity name, displayed verbatim (§2, §10).
    /// </summary>
    public string Subject { get; }

    /// <summary>The <c>tier</c> claim.</summary>
    public LicenseTier Tier { get; }

    /// <summary>
    /// The <c>maintenance_until</c> claim: the last release date this licence covers (§7).
    /// </summary>
    public DateOnly MaintenanceUntil { get; }

    /// <summary>The <c>iat</c> claim: issuance, in Unix seconds.</summary>
    public long IssuedAt { get; }

    /// <summary>
    /// The <c>aud</c> claim: the product audience — <see cref="ProductAudience.Sheets"/> or
    /// <see cref="ProductAudience.Suite"/> (§2).
    /// </summary>
    /// <remarks>
    /// Carried rather than folded into a boolean, because <c>license info</c>'s <c>Product:</c>
    /// line renders it (§10) and a suite-scoped licence must not display identically to one scoped
    /// to this engine alone.
    /// </remarks>
    public string Audience { get; }

    /// <summary>
    /// The <c>affiliates</c> claim: every other legal entity this licence covers. Empty for every
    /// tier but <see cref="LicenseTier.Enterprise"/>, and possibly empty for that one too — §2
    /// makes the claim optional.
    /// </summary>
    public IReadOnlyList<string> Affiliates { get; }

    /// <summary>
    /// The <c>email</c> claim, or <see langword="null"/> when absent or not a JSON string.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The one claim §5 step 7 does not validate, and the FS says so twice over: §2's row ends
    /// "Informational only; never validated against anything", and step 7's checklist — <c>aud</c>,
    /// <c>lic</c>, <c>sub</c>, <c>tier</c>, <c>maintenance_until</c>, <c>iat</c>, <c>affiliates</c>
    /// — names every other claim and omits this one. So §2's "≤254 chars" is a bound on what the
    /// licence service mints (FS-18), not a reason for this engine to refuse a licence: enforcing
    /// it here could only ever reject a signed licence over a field nothing reads, which is the
    /// worst trade in the module.
    /// </para>
    /// <para>
    /// A member of some other JSON type reads as absent for the same reason. There is no
    /// stringification that would not be this code inventing a value the payload did not carry, and
    /// nothing downstream consults it — <c>license info</c> (§10) does not render it.
    /// </para>
    /// </remarks>
    public string? Email { get; }

    /// <summary>Issuance as an instant.</summary>
    public DateTimeOffset IssuedAtUtc => DateTimeOffset.FromUnixTimeSeconds(IssuedAt);

    /// <summary>
    /// The instant a trial licence stops being one: <c>iat</c> + 30 days (§5 step 8b, §8.1).
    /// </summary>
    /// <remarks>
    /// Computed for every tier and consulted for one. §5 step 8b guards the comparison by tier, and
    /// <c>license info</c>'s "Trial expires: {iat+30d}" line (§10) renders this — so the arithmetic
    /// lives in one place rather than being repeated by each reader with its own idea of a day.
    /// </remarks>
    public DateTimeOffset TrialExpiresAtUtc => IssuedAtUtc.AddDays(TrialDays);
}
