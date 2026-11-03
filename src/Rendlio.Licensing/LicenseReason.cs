using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Licensing;

/// <summary>
/// Why a licence did not come out <c>Licensed</c> — the typed reason FS-15 §5 step 9's
/// <c>Evaluation(reason)</c> and <c>Invalid(reason)</c> carry.
/// </summary>
/// <remarks>
/// <para>
/// The values are ordered the way §5 is walked: nothing found, then the source that could not be
/// read, then steps 2–6's five refusals, then step 7's claim failure, then step 8's two time
/// rules. An implementation that ran them out of order shows up in a diff of this file.
/// </para>
/// <para>
/// <strong>Not every reason has a wire spelling, and that is the point.</strong> §14 interpolates a
/// <c>{reason}</c> into exactly two templates — W9002 and W9003, both of which report a licence
/// that failed verification — so <see cref="LicenseReasons.Token"/> spells those and refuses the
/// rest. <see cref="NoLicenceFound"/>, <see cref="MaintenanceExpired"/> and
/// <see cref="TrialExpired"/> each have a warning of their own (W9001, W9006, W9005) whose template
/// states the whole story, so inventing a kebab-case token for them would be adding vocabulary the
/// specification does not have and nothing would render.
/// </para>
/// </remarks>
public enum LicenseReason
{
    /// <summary>Nothing failed: the outcome is <c>Licensed</c>.</summary>
    None,

    /// <summary>
    /// §4 item 5 / §5 step 1: discovery found no candidate at all — evaluation mode and W9001.
    /// </summary>
    NoLicenceFound,

    /// <summary>
    /// A source that <em>was</em> named could not be read — FS-15 §17 OPEN-9's documented fallback.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="NoLicenceFound"/> on purpose, and the distinction is the whole of
    /// the row: "no licence" is the unlicensed user §4 item 5 describes, while this is a user who
    /// pointed at a licence that is not there. Treating the second as the first would make
    /// <c>--license /nowhere</c> a silent evaluation run.
    /// </remarks>
    Unreadable,

    /// <summary>§5 step 2: larger than the 16 KiB §1 accepts.</summary>
    TooLarge,

    /// <summary>§5 step 3: not exactly three non-empty dot-separated segments.</summary>
    Malformed,

    /// <summary>§5 step 4: the protected header is not the one §1 requires.</summary>
    BadHeader,

    /// <summary>§5 step 5: the header's <c>kid</c> is not in this build's embedded table.</summary>
    UnknownKid,

    /// <summary>§5 step 6: the signature is not this key's over these bytes.</summary>
    BadSignature,

    /// <summary>
    /// §5 step 7: a claim of the §2 table is missing, mistyped or out of bounds. The claim's name
    /// travels beside this value — see <c>LicenseOutcome.Claim</c> — because §5 spells the reason
    /// <c>bad-claims:&lt;claim&gt;</c> and §14's W9004 renders the name on its own.
    /// </summary>
    BadClaims,

    /// <summary>
    /// §5 step 8a: this build was released after the licence's <c>maintenance_until</c>, so the
    /// licence does not cover it — evaluation mode and W9006, never <c>Invalid</c> (§7 item 3).
    /// </summary>
    MaintenanceExpired,

    /// <summary>§5 step 8b: a trial licence past <c>iat</c> + 30 days — evaluation mode and W9005.</summary>
    TrialExpired,
}

/// <summary>
/// The <c>{reason}</c> FS-15 §14 interpolates into W9002 and W9003.
/// </summary>
/// <remarks>
/// The five verification refusals delegate to <see cref="LicenseSignatureVerdicts.Reason"/> rather
/// than repeating its strings: the tokens are §5's, one module owns them, and a table written twice
/// is a table that will one day disagree with itself in a customer's log.
/// </remarks>
public static class LicenseReasons
{
    /// <summary>The token FS-15 §17 OPEN-9's fallback reports a source it could not read as.</summary>
    public const string Unreadable = "unreadable";

    /// <summary>
    /// The token a claim failure reports, before the <c>:&lt;claim&gt;</c> §5 step 7 appends.
    /// </summary>
    /// <remarks>
    /// On its own — with no claim name — it is the payload itself being unreadable: not base64url,
    /// not UTF-8, or not a JSON object. §5 step 7 owns those, and <c>LicenseSignatureResult</c>'s
    /// remarks say why they may not be reported as <c>bad-signature</c>: a licence whose signature
    /// verified has a good signature, whatever its payload turns out to hold.
    /// </remarks>
    public const string BadClaims = "bad-claims";

    /// <summary>The separator between <see cref="BadClaims"/> and the failing claim's name.</summary>
    public const char ClaimSeparator = ':';

    /// <summary>Why <see cref="Token"/> refuses the four reasons FS-15 §14 never renders.</summary>
    private const string NoToken =
        "FS-15 §14 interpolates a {reason} into W9002 and W9003 only, and both report a licence "
        + "that failed verification. This reason has a warning of its own whose template states "
        + "the whole story, so it has no token to render.";

    /// <summary>
    /// The FS-15 §5 token for a reason, as W9002 and W9003 render it.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <param name="claim">
    /// The failing claim's name for <see cref="LicenseReason.BadClaims"/>, or
    /// <see langword="null"/> when the payload itself could not be read.
    /// </param>
    /// <returns>The token, e.g. <c>bad-signature</c> or <c>bad-claims:aud</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="reason"/> has no <c>{reason}</c> hole to fill — see the type's remarks.
    /// </exception>
    /// <remarks>
    /// For a caller that names a reason the refusal is the contract: asking for the token of
    /// <see cref="LicenseReason.TrialExpired"/> is asking for a word FS-15 does not have, and an
    /// answer would be this module inventing vocabulary. A caller holding a reason it did
    /// <em>not</em> choose wants <see cref="TryGetToken"/> instead.
    /// </remarks>
    public static string Token(LicenseReason reason, string? claim = null) =>
        TryGetToken(reason, claim, out string? token)
            ? token
            : throw new ArgumentOutOfRangeException(nameof(reason), reason, NoToken);

    /// <summary>
    /// The FS-15 §5 token for a reason, for a caller that does not know whether there is one.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <param name="claim">
    /// The failing claim's name for <see cref="LicenseReason.BadClaims"/>, or
    /// <see langword="null"/> when the payload itself could not be read.
    /// </param>
    /// <param name="token">The token, or <see langword="null"/> when this reason has none.</param>
    /// <returns>Whether §14 gives this reason a <c>{reason}</c> to render.</returns>
    /// <remarks>
    /// The same table as <see cref="Token"/>, because it <em>is</em> the table — the throwing
    /// overload is written in terms of this one. Two switches over the same enum would be a table
    /// written twice, which is the thing this type's remarks refuse.
    /// </remarks>
    public static bool TryGetToken(
        LicenseReason reason,
        string? claim,
        [NotNullWhen(true)] out string? token)
    {
        token = reason switch
        {
            LicenseReason.Unreadable => Unreadable,
            LicenseReason.BadClaims => claim is null ? BadClaims : BadClaims + ClaimSeparator + claim,
            _ => Verdict(reason) is { } verdict ? LicenseSignatureVerdicts.Reason(verdict) : null,
        };

        return token is not null;
    }

    /// <summary>
    /// The reason a FS-15 §5 steps 2–6 verdict means.
    /// </summary>
    /// <param name="verdict">The verdict.</param>
    /// <returns>The matching reason.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="verdict"/> is <see cref="LicenseSignatureVerdict.Valid"/>, which is not a
    /// reason for anything, or is not a declared value.
    /// </exception>
    internal static LicenseReason Of(LicenseSignatureVerdict verdict) => verdict switch
    {
        LicenseSignatureVerdict.TooLarge => LicenseReason.TooLarge,
        LicenseSignatureVerdict.Malformed => LicenseReason.Malformed,
        LicenseSignatureVerdict.BadHeader => LicenseReason.BadHeader,
        LicenseSignatureVerdict.UnknownKid => LicenseReason.UnknownKid,
        LicenseSignatureVerdict.BadSignature => LicenseReason.BadSignature,
        _ => throw new ArgumentOutOfRangeException(
            nameof(verdict),
            verdict,
            "FS-15 §5 steps 2–6 refuse in five ways and each is a reason; a verdict that did not "
            + "refuse is not one of them."),
    };

    /// <summary>
    /// The steps 2–6 verdict a reason came from, for the tokens <see cref="LicenseSignatureVerdicts"/>
    /// owns.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The verdict, or <see langword="null"/> when the reason is not one of those five.</returns>
    private static LicenseSignatureVerdict? Verdict(LicenseReason reason) => reason switch
    {
        LicenseReason.TooLarge => LicenseSignatureVerdict.TooLarge,
        LicenseReason.Malformed => LicenseSignatureVerdict.Malformed,
        LicenseReason.BadHeader => LicenseSignatureVerdict.BadHeader,
        LicenseReason.UnknownKid => LicenseSignatureVerdict.UnknownKid,
        LicenseReason.BadSignature => LicenseSignatureVerdict.BadSignature,
        _ => null,
    };
}
