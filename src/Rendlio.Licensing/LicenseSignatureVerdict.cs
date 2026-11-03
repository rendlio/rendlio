namespace Rendlio.Licensing;

/// <summary>
/// What FS-15 §5 steps 1–6 concluded about a licence's text and signature — one value per step
/// that can refuse, plus the verdict that means every one of them passed.
/// </summary>
/// <remarks>
/// <para>
/// The order is the algorithm's order, and that is the point of the type. §5 numbers its steps and
/// each names its own refusal, so a licence that is both oversized and unsigned is
/// <see cref="TooLarge"/> — the first step that refuses is the verdict, and nothing after it runs.
/// Ordering the values that way makes an out-of-order implementation visible in a diff rather than
/// only in a fixture.
/// </para>
/// <para>
/// Steps 7 and 8 — claim validation, the release-date rule and trial expiry — are not here. They
/// produce <c>bad-claims:&lt;claim&gt;</c>, W9005 and W9006, they need the payload parsed and (for
/// trials alone) the one clock read FS-15 §6 permits, and they land with §5 steps 7-8. What this
/// enum covers is exactly the part that is pure computation over the licence text and the embedded
/// keys.
/// </para>
/// </remarks>
internal enum LicenseSignatureVerdict
{
    /// <summary>
    /// Steps 1–6 passed: the text is a well-formed compact JWS, its header names ES256 and a kid
    /// this build trusts, and its signature verifies against that kid's public key.
    /// </summary>
    /// <remarks>
    /// This is a verdict about the signature and nothing else. It says the bytes are the ones the
    /// licence service signed; it does not say the claims inside them are valid, that the licence
    /// covers this build, or that a trial has not run out.
    /// </remarks>
    Valid,

    /// <summary>Step 2: longer than the 16 KiB §1 accepts — <c>too-large</c>.</summary>
    TooLarge,

    /// <summary>Step 3: not exactly three non-empty dot-separated segments — <c>malformed</c>.</summary>
    Malformed,

    /// <summary>
    /// Step 4: the protected header is not readable, or does not say exactly
    /// <c>alg: ES256</c>, <c>typ: rendlio-license+jws</c> and a non-empty <c>kid</c> —
    /// <c>bad-header</c>.
    /// </summary>
    /// <remarks>
    /// This is where an alg-substitution attempt stops. §1 forbids algorithm negotiation outright,
    /// so a header naming <c>HS256</c> or <c>none</c> is refused at the header check and its
    /// signature is never looked at, let alone verified under the algorithm it asked for.
    /// </remarks>
    BadHeader,

    /// <summary>Step 5: the header's <c>kid</c> is not in the embedded table — <c>unknown-kid</c>.</summary>
    /// <remarks>
    /// The verdict a licence gets after its signing key has been burned and dropped from the table
    /// (§3 rule 4). It is also what a licence minted for a different Rendlio product line would get
    /// if that line ever had its own signing key — but the audience question is a claim, not a key,
    /// and it is answered in step 7 as <c>bad-claims:aud</c>.
    /// </remarks>
    UnknownKid,

    /// <summary>
    /// Step 6: the signature segment is not 64 base64url bytes, or ECDSA P-256/SHA-256 over the
    /// signing input does not verify against the named key — <c>bad-signature</c>.
    /// </summary>
    /// <remarks>
    /// The two causes are one verdict because §5 makes them one step, and because they are the same
    /// fact from the reader's side: these bytes are not what that key signed. A licence whose
    /// payload was edited after signing lands here rather than under a tampering-specific code —
    /// the engine cannot tell an edit from a corruption and does not pretend to.
    /// </remarks>
    BadSignature,
}

/// <summary>
/// The wire spelling of a <see cref="LicenseSignatureVerdict"/> — FS-15 §5's own kebab-case tokens.
/// </summary>
/// <remarks>
/// These strings are read by people: §14's W9002 and W9003 templates interpolate one of them into
/// <c>Licence file invalid ({reason})</c>. They are kept beside the enum rather than in the warning
/// table because they are the FS's vocabulary for the algorithm's outcomes, and the warning table
/// is one of several places that will render them.
/// </remarks>
internal static class LicenseSignatureVerdicts
{
    /// <summary>
    /// The <c>{reason}</c> FS-15 §14 interpolates for a refusal.
    /// </summary>
    /// <param name="verdict">The refusal.</param>
    /// <returns>The §5 token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="verdict"/> is <see cref="LicenseSignatureVerdict.Valid"/>, which has no
    /// reason, or is not a declared value.
    /// </exception>
    /// <remarks>
    /// <see cref="LicenseSignatureVerdict.Valid"/> throws rather than returning an empty string or
    /// the word "valid": the only callers are W9002 and W9003, both of which report a licence that
    /// failed, so asking for the reason a valid licence failed is a bug in the caller and an empty
    /// <c>({reason})</c> in a customer's log is how it would otherwise surface.
    /// </remarks>
    internal static string Reason(LicenseSignatureVerdict verdict) => verdict switch
    {
        LicenseSignatureVerdict.TooLarge => "too-large",
        LicenseSignatureVerdict.Malformed => "malformed",
        LicenseSignatureVerdict.BadHeader => "bad-header",
        LicenseSignatureVerdict.UnknownKid => "unknown-kid",
        LicenseSignatureVerdict.BadSignature => "bad-signature",
        _ => throw new ArgumentOutOfRangeException(
            nameof(verdict),
            verdict,
            "FS-15 §5 names a reason for each way verification refuses; a verdict that did not "
            + "refuse has none."),
    };
}
