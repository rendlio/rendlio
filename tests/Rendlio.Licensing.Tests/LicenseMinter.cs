using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// Mints compact-JWS licence texts with the FS-15 §3 rule 5 test key, and produces the tampered
/// variants the §15 vectors are made of.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Why the minter lives in the test assembly.</strong> The engine never signs — FS-15 §3
/// rule 1 puts every mint, of every tier, behind the licence service's Key Vault identity (FS-18),
/// and §11 makes "verification is pure computation over the licence text, the embedded keys and the
/// build's release date" a product promise. So signing code in <c>src/Rendlio.*</c> would be a
/// capability the shipped engine is not supposed to have. Here it is test scaffolding, and
/// RENDLIO001/002 do not reach under <c>tests/</c> (FS-12 §13).
/// </para>
/// <para>
/// <strong>Reusable on purpose.</strong> Everything a later vector needs is a payload:
/// <see cref="Mint(string)"/> takes the JSON and returns the licence. The trial, maintenance,
/// affiliates, <c>aud</c> and discovery vectors of §15 that RE-638 leaves unfiled are each
/// one call with a different payload string.
/// </para>
/// <para>
/// <strong>These bytes are not reproducible, and that is not a defect.</strong> ECDSA signing draws
/// a per-signature nonce, so minting the same payload twice produces two different — equally valid
/// — licences. The committed vectors are therefore artifacts rather than derivations: the goldens
/// pin the <em>outcome</em> each one verifies to, never its bytes. That is the opposite of the
/// workbook fixtures, whose generators are asserted byte-for-byte, and the reason is worth stating
/// once: a byte-equality test here would fail on every regeneration while proving nothing about
/// verification.
/// </para>
/// </remarks>
internal static class LicenseMinter
{
    /// <summary>
    /// The protected header of a licence signed by <paramref name="kid"/>, in FS-15 §1's field
    /// order and with no whitespace — the shape a minting service emits.
    /// </summary>
    /// <param name="kid">The logical signing-key id.</param>
    /// <returns>The header JSON.</returns>
    internal static string Header(string kid) =>
        $$"""{"alg":"{{LicenseSignatureVerifier.Algorithm}}","kid":"{{kid}}","typ":"{{LicenseSignatureVerifier.MediaType}}"}""";

    /// <summary>Signs a payload with the test key under the test kid.</summary>
    /// <param name="payloadJson">The claims, as compact JSON.</param>
    /// <returns>The compact JWS.</returns>
    internal static string Mint(string payloadJson) => Mint(TestKeys.Kid, payloadJson);

    /// <summary>Signs a payload with the test key, naming an arbitrary kid in the header.</summary>
    /// <param name="kid">The kid to write into the header.</param>
    /// <param name="payloadJson">The claims, as compact JSON.</param>
    /// <returns>The compact JWS.</returns>
    /// <remarks>
    /// The kid and the key are independent here so that the <c>unknown-kid</c> vector can carry a
    /// genuine signature: FS-15 §5 step 5 refuses on the kid alone, before step 6 looks at any
    /// signature, and a vector whose signature was also broken could not tell the two steps apart.
    /// </remarks>
    internal static string Mint(string kid, string payloadJson) => MintWithHeader(Header(kid), payloadJson);

    /// <summary>Signs an arbitrary header and payload with the test key (ES256, P1363).</summary>
    /// <param name="headerJson">The protected header, as compact JSON.</param>
    /// <param name="payloadJson">The claims, as compact JSON.</param>
    /// <returns>The compact JWS.</returns>
    internal static string MintWithHeader(string headerJson, string payloadJson)
    {
        using ECDsa signer = TestKeys.CreateSigner();
        return MintWithHeader(headerJson, payloadJson, signer);
    }

    /// <summary>Signs an arbitrary header and payload with a supplied key (ES256, P1363).</summary>
    /// <param name="headerJson">The protected header, as compact JSON.</param>
    /// <param name="payloadJson">The claims, as compact JSON.</param>
    /// <param name="signer">The key to sign with.</param>
    /// <returns>The compact JWS.</returns>
    /// <remarks>
    /// The key is separable from the kid so a test can mint a licence that names a trusted kid and
    /// is signed by something else — the substitution FS-15 §5 step 6 is there to catch, and the
    /// only way to show that the kid→key binding of step 5 is actually used rather than decorative.
    /// </remarks>
    internal static string MintWithHeader(string headerJson, string payloadJson, ECDsa signer)
    {
        ArgumentNullException.ThrowIfNull(signer);

        string signingInput = EncodeText(headerJson) + "." + EncodeText(payloadJson);

        byte[] signature = signer.SignData(
            Encoding.ASCII.GetBytes(signingInput),
            HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return signingInput + "." + Encode(signature);
    }

    /// <summary>
    /// The alg-substitution forgery: an HS256 token whose MAC key is the verifier's own public
    /// point.
    /// </summary>
    /// <param name="kid">The kid to write into the header.</param>
    /// <param name="payloadJson">The claims, as compact JSON.</param>
    /// <returns>The compact JWS.</returns>
    /// <remarks>
    /// This is the attack FS-15 §1's "no other algorithm is ever accepted; there is no algorithm
    /// negotiation" exists to stop, in its textbook form: a verifier that took <c>alg</c> as an
    /// instruction would fetch the named key, find it is a public key, and use those bytes as an
    /// HMAC secret — which the attacker also has, because a public key is public. The token this
    /// builds is a correct HS256 JWS. It is refused for being HS256, at the header check, and its
    /// MAC is never computed.
    /// </remarks>
    internal static string ForgeHs256(string kid, string payloadJson)
    {
        string headerJson = $$"""{"alg":"HS256","kid":"{{kid}}","typ":"{{LicenseSignatureVerifier.MediaType}}"}""";
        string signingInput = EncodeText(headerJson) + "." + EncodeText(payloadJson);

        byte[] secret = [.. Decode(TestKeys.X), .. Decode(TestKeys.Y)];
        byte[] mac = HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes(signingInput));

        return signingInput + "." + Encode(mac);
    }

    /// <summary>
    /// Flips the lowest bit of the first signature byte, leaving everything else untouched.
    /// </summary>
    /// <param name="jws">A compact JWS.</param>
    /// <returns>The same licence with a one-bit-different signature.</returns>
    /// <remarks>
    /// One bit rather than a scribble, because the point of the vector is that ECDSA verification
    /// is not approximate: the smallest possible difference is as fatal as the largest, and a
    /// vector that corrupted the segment wholesale would also have passed a verifier that only
    /// checked the signature's length.
    /// </remarks>
    internal static string FlipSignatureBit(string jws)
    {
        string[] segments = Segments(jws);
        Assert.True(Base64UrlText.TryDecode(segments[2], out byte[] signature), segments[2]);

        signature[0] ^= 0x01;
        return segments[0] + "." + segments[1] + "." + Encode(signature);
    }

    /// <summary>
    /// Replaces the payload of an already-signed licence, keeping its header and signature.
    /// </summary>
    /// <param name="jws">A compact JWS.</param>
    /// <param name="payloadJson">The claims to substitute, as compact JSON.</param>
    /// <returns>The edited licence.</returns>
    internal static string ReplacePayload(string jws, string payloadJson)
    {
        string[] segments = Segments(jws);
        return segments[0] + "." + EncodeText(payloadJson) + "." + segments[2];
    }

    /// <summary>Replaces the signature segment of a licence with verbatim text.</summary>
    /// <param name="jws">A compact JWS.</param>
    /// <param name="signatureSegment">The replacement segment.</param>
    /// <returns>The edited licence.</returns>
    internal static string ReplaceSignatureSegment(string jws, string signatureSegment)
    {
        string[] segments = Segments(jws);
        return segments[0] + "." + segments[1] + "." + signatureSegment;
    }

    /// <summary>The three dot-separated segments of a compact JWS.</summary>
    /// <param name="jws">The licence text.</param>
    /// <returns>Header, payload and signature segments.</returns>
    internal static string[] Segments(string jws)
    {
        string[] segments = jws.Split('.');
        Assert.Equal(3, segments.Length);
        return segments;
    }

    /// <summary>Base64url-encodes bytes, unpadded — the encoding RFC 7515 compact serialization uses.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The encoded text.</returns>
    internal static string Encode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Base64url-encodes the UTF-8 bytes of text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The encoded text.</returns>
    internal static string EncodeText(string text) => Encode(Encoding.UTF8.GetBytes(text));

    /// <summary>Decodes base64url, failing the test when it is not.</summary>
    /// <param name="base64Url">The encoded text.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Decode(string base64Url)
    {
        Assert.True(Base64UrlText.TryDecode(base64Url, out byte[] bytes), base64Url);
        return bytes;
    }
}
