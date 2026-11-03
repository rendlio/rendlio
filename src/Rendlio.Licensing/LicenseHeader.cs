namespace Rendlio.Licensing;

/// <summary>
/// A licence's JWS protected header, after FS-15 §5 step 4 has read it and found the three fields
/// §1 fixes.
/// </summary>
/// <param name="Alg">The signature algorithm. Always <c>ES256</c> — see the remarks.</param>
/// <param name="Typ">The media type. Always <c>rendlio-license+jws</c> — see the remarks.</param>
/// <param name="Kid">The logical signing-key identifier, non-empty and found in the key table.</param>
/// <remarks>
/// <para>
/// <see cref="Alg"/> and <see cref="Typ"/> can only ever hold the one value each, which looks
/// redundant and is deliberate. §1 says both MUST be exactly those strings and that there is no
/// algorithm negotiation, so the header is not a place a reader learns what to do next — it is a
/// place a reader checks two constants. Keeping the fields carries that: the values came out of the
/// signed bytes, they were compared, and a future field that *does* vary has an obvious home.
/// </para>
/// <para>
/// Unknown extra fields are not here either, and §1 says why: they are ignored, for forward
/// compatibility. They stay in the signed bytes, so a header that carries one still verifies
/// against exactly the text it was signed as.
/// </para>
/// </remarks>
internal sealed record LicenseHeader(string Alg, string Typ, string Kid);
