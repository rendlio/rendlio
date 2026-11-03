namespace Rendlio.Licensing;

/// <summary>
/// The compiled-in table of trusted P-256 public keys — FS-15 §3. Every licence this build will
/// ever accept was signed by one of these, and the table is the only thing standing between a
/// licence file and the verdict, because there is no other trust input: no network, no
/// configuration file, no environment override (§11).
/// </summary>
/// <remarks>
/// <para>
/// <strong>Rotation (§3 rule 3) is an append.</strong> A new signing key means a new Key Vault key,
/// its public coordinates added here as a new kid, and the licence service switched to sign with
/// it. Nothing is removed: a kid that leaves this table takes every licence ever signed by it with
/// it, and §3 rule 3's promise is that a licence keeps verifying on every future build. So an entry
/// here is append-only in ordinary operation, and <c>TrustedKeysTests</c> pins the one kid that
/// exists so a rewrite has to be a deliberate edit to a test as well as to this list.
/// </para>
/// <para>
/// <strong>Compromise (§3 rule 4) is the one deletion.</strong> A burned kid is removed in the next
/// release; licences it signed then fail <see cref="LicenseSignatureVerdict.UnknownKid"/> on
/// updated builds and the affected licensees are reissued free of charge (ops runbook
/// <c>ops/runbooks/key-compromise.md</c>). That is the whole mechanism — deliberately. There is no
/// revocation list, no expiry on a key, no "burned" flag to consult, because any of those would be
/// state the engine has to fetch or trust, and the engine fetches nothing.
/// </para>
/// <para>
/// <strong>No test key, in any configuration.</strong> §3 rule 5 requires that release builds not
/// contain the <c>test-0000</c> key. This assembly satisfies it the strong way rather than with a
/// <c>#if</c>: the test key's material lives in <c>Rendlio.Licensing.Tests</c> and reaches the
/// algorithm only through <see cref="LicenseSignatureVerifier.Verify(string, IReadOnlyList{EmbeddedKey})"/>,
/// so no build of this assembly — Debug or Release — has ever held it. A conditional table would
/// have put it in the Debug bytes and made the CI assertion configuration-dependent, which is the
/// shape of assertion that passes for the wrong reason.
/// </para>
/// </remarks>
internal static class TrustedKeys
{
    /// <summary>
    /// Every kid this build trusts, in the order they were issued.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>2026-01</c> is the production signing key, and it signs all tiers: §3 rule 1 replaced the
    /// per-tier custody split (§17 OPEN-1, OPEN-2) with a single non-exportable Key Vault key, so a
    /// second production kid means rotation, never a second audience.
    /// </para>
    /// <para>
    /// The coordinates are the non-secret half of that key, recorded in the ops repository's
    /// <c>docs/SETUP-STATUS.md</c> §1 as <c>crv: P-256</c> with these exact <c>x</c> and <c>y</c>.
    /// Nothing about them is confidential — a public key is published by definition — and
    /// <c>TrustedKeysTests</c> re-derives that the pair is a point on P-256, so a transcription
    /// slip fails in this repository rather than at a customer's first conversion.
    /// </para>
    /// <para>
    /// <see cref="IReadOnlyList{T}"/> rather than §3's illustrative <c>EmbeddedKey[]</c>: the FS
    /// sketch is about what the table holds, and an array field would let any code in this assembly
    /// replace an element of the trust root in place.
    /// </para>
    /// </remarks>
    internal static readonly IReadOnlyList<EmbeddedKey> All =
    [
        new(
            "2026-01",
            "TBYBZ4mnzoDCQcuOiSSRQfBAiSnRD_1vyVl6m3pHI4g",
            "1Jeshy2g8aj4FZnFyFMuA70oB2xN8_ZHGSFIrOVjzS8"),
    ];

    /// <summary>
    /// FS-15 §5 step 5's lookup: the entry whose <see cref="EmbeddedKey.Kid"/> is exactly
    /// <paramref name="kid"/>.
    /// </summary>
    /// <param name="keys">The table to search — <see cref="All"/>, or the test table of §3 rule 5.</param>
    /// <param name="kid">The <c>kid</c> read off the licence's protected header.</param>
    /// <param name="key">The matching entry, when there is one.</param>
    /// <returns><see langword="true"/> when the kid is trusted by this build.</returns>
    /// <remarks>
    /// Ordinal and case-sensitive. A kid is an opaque identifier chosen by the licence service, not
    /// a word in any language, so a case-insensitive match would trust a kid nobody issued — and
    /// the first thing it would do is send a licence to be verified against the wrong public key.
    /// A linear scan because the table has one entry and will have a handful after a decade of
    /// rotations; anything else would be a data structure standing in for a comment.
    /// </remarks>
    internal static bool TryFind(IReadOnlyList<EmbeddedKey> keys, string kid, out EmbeddedKey key)
    {
        ArgumentNullException.ThrowIfNull(keys);

        for (int at = 0; at < keys.Count; at++)
        {
            if (string.Equals(keys[at].Kid, kid, StringComparison.Ordinal))
            {
                key = keys[at];
                return true;
            }
        }

        key = default;
        return false;
    }
}
