namespace Rendlio.Licensing;

/// <summary>
/// One trusted signing key, as FS-15 §3 declares it: a logical <c>kid</c> and the base64url
/// 32-byte affine coordinates of its P-256 public point.
/// </summary>
/// <param name="Kid">
/// The logical key identifier a licence's JWS header names — <c>"2026-01"</c>, never the Key Vault
/// key-version GUID (§3 rule 2).
/// </param>
/// <param name="X">Base64url of the 32-byte X coordinate, unpadded.</param>
/// <param name="Y">Base64url of the 32-byte Y coordinate, unpadded.</param>
/// <remarks>
/// <para>
/// Public coordinates only, and that is not an oversight to be corrected later: §3 rule 1 states
/// one custody scheme, in which the private half is created non-exportable inside Azure Key Vault
/// and never leaves it. There is no field on this type that a private key could go in, so a
/// well-meaning change that tried to make the engine sign would have to widen the type first.
/// </para>
/// <para>
/// The coordinates are kept as text rather than bytes because that is the form they are published,
/// reviewed and diffed in — the same base64url that appears in the JWK ops records the ceremony
/// writes. <see cref="LicenseSignatureVerifier"/> decodes them with the strict decoder it uses on
/// the licence itself, so a coordinate that was transcribed wrongly fails loudly rather than
/// silently refusing every licence signed by that key.
/// </para>
/// </remarks>
internal readonly record struct EmbeddedKey(string Kid, string X, string Y);
