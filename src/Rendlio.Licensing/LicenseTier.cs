namespace Rendlio.Licensing;

/// <summary>
/// The six tiers a licence's <c>tier</c> claim may name (FS-15 §2, §8).
/// </summary>
/// <remarks>
/// <para>
/// Declared in FS-15 §2's own order rather than alphabetically or by tier rank, so the enum reads as
/// the row it transcribes. Only two members carry a rule beyond display:
/// <see cref="Community"/> records W9007 (§8's self-certification note) and <see cref="Trial"/> is
/// the one tier §5 step 8b's clock read applies to.
/// </para>
/// <para>
/// <strong>No tier restricts features.</strong> §8 is explicit: "Evaluation mode never restricts
/// features — output fidelity is identical; only the watermark and W9xxx warnings differ. There is
/// deliberately no feature-crippled tier." Nothing in this module may grow a switch over these
/// values that changes what is rendered.
/// </para>
/// </remarks>
public enum LicenseTier
{
    /// <summary>
    /// Free, self-certified eligibility. Records W9007 (§8, §14).
    /// </summary>
    Community,

    /// <summary>Time-boxed: valid 30 days from <c>iat</c> (§8.1, checked at §5 step 8b).</summary>
    Trial,

    /// <summary>Founding-customer tier, minted by the licence service (FS-18).</summary>
    Founding,

    /// <summary>Early-access tier, minted by the licence service (FS-18).</summary>
    EarlyAccess,

    /// <summary>The standard paid tier.</summary>
    Professional,

    /// <summary>The only tier an <c>affiliates</c> claim may accompany (§2, §8).</summary>
    Enterprise,
}

/// <summary>
/// The wire spelling of a <see cref="LicenseTier"/> — FS-15 §2's own tokens.
/// </summary>
/// <remarks>
/// Kept beside the enum for the reason <c>LicenseSignatureVerdicts</c> gives for the §5 refusal
/// tokens: these strings are the specification's vocabulary rather than any one renderer's, and
/// several places will render them — <c>license info</c>'s <c>Tier:</c> line (§10) and FS-09's
/// <c>licenseMode: "licensed:&lt;tier&gt;"</c> echo (§12) among them.
/// </remarks>
public static class LicenseTiers
{
    /// <summary>FS-15 §2's token for <see cref="LicenseTier.Community"/>.</summary>
    public const string Community = "community";

    /// <summary>FS-15 §2's token for <see cref="LicenseTier.Trial"/>.</summary>
    public const string Trial = "trial";

    /// <summary>FS-15 §2's token for <see cref="LicenseTier.Founding"/>.</summary>
    public const string Founding = "founding";

    /// <summary>FS-15 §2's token for <see cref="LicenseTier.EarlyAccess"/>.</summary>
    public const string EarlyAccess = "early_access";

    /// <summary>FS-15 §2's token for <see cref="LicenseTier.Professional"/>.</summary>
    public const string Professional = "professional";

    /// <summary>FS-15 §2's token for <see cref="LicenseTier.Enterprise"/>.</summary>
    public const string Enterprise = "enterprise";

    /// <summary>Every token FS-15 §2's <c>tier</c> row admits, in that row's order.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Community, Trial, Founding, EarlyAccess, Professional, Enterprise];

    /// <summary>
    /// Reads a <c>tier</c> claim (FS-15 §5 step 7's "<c>tier</c> enum").
    /// </summary>
    /// <param name="token">The claim's value.</param>
    /// <param name="tier">The tier, when the token is one §2 declares.</param>
    /// <returns><see langword="true"/> when the token is one of the six.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is null.</exception>
    /// <remarks>
    /// Ordinal and exact — never <see cref="Enum.TryParse{TEnum}(string, bool, out TEnum)"/>, which
    /// would accept <c>EarlyAccess</c>, <c>5</c> and every casing of every member, none of which is
    /// a value §2 defines. The mapping is written out so the token set is visible in one place and
    /// a member added without a spelling fails to compile.
    /// </remarks>
    public static bool TryParse(string token, out LicenseTier tier)
    {
        ArgumentNullException.ThrowIfNull(token);

        switch (token)
        {
            case Community:
                tier = LicenseTier.Community;
                return true;
            case Trial:
                tier = LicenseTier.Trial;
                return true;
            case Founding:
                tier = LicenseTier.Founding;
                return true;
            case EarlyAccess:
                tier = LicenseTier.EarlyAccess;
                return true;
            case Professional:
                tier = LicenseTier.Professional;
                return true;
            case Enterprise:
                tier = LicenseTier.Enterprise;
                return true;
            default:
                tier = default;
                return false;
        }
    }

    /// <summary>
    /// The FS-15 §2 token for a tier.
    /// </summary>
    /// <param name="tier">The tier.</param>
    /// <returns>The token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tier"/> is not a declared value.</exception>
    public static string Token(LicenseTier tier) => tier switch
    {
        LicenseTier.Community => Community,
        LicenseTier.Trial => Trial,
        LicenseTier.Founding => Founding,
        LicenseTier.EarlyAccess => EarlyAccess,
        LicenseTier.Professional => Professional,
        LicenseTier.Enterprise => Enterprise,
        _ => throw new ArgumentOutOfRangeException(
            nameof(tier),
            tier,
            "FS-15 §2's tier row names six tiers and each has a token; this value is none of them."),
    };
}
