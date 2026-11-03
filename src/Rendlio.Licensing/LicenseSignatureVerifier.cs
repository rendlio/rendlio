using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Rendlio.Licensing;

/// <summary>
/// FS-15 §5 steps 1–6: from a candidate licence text to a verdict about its signature. Pure
/// computation over the text and the embedded key table (§3) — no clock, no filesystem, no
/// network, no state of any kind (§11).
/// </summary>
/// <remarks>
/// <para>
/// <strong>The order is the specification.</strong> §5 numbers its steps and each one names the
/// verdict it refuses with, so the sequence below is not an implementation choice that happens to
/// work — it is the contract. Two orderings in particular are load-bearing. The header check
/// (step 4) precedes the key lookup and the signature check, which is what makes
/// alg-substitution unreachable: a licence whose header says <c>HS256</c> or <c>none</c> is refused
/// before any key is fetched and before any signature is looked at, so there is no code path in
/// this file that could be persuaded to verify under an algorithm the licence chose. And the size
/// cap (step 2) precedes everything, so no attacker-controlled length reaches a parser.
/// </para>
/// <para>
/// <strong>Where this stops.</strong> At the signature verdict, on purpose. Claim validation
/// (step 7), the release-date rule and trial expiry (step 8) and the <c>Licensed</c> /
/// <c>Evaluation</c> / <c>Invalid</c> outcome (step 9) are not implemented here, and they need
/// things this one deliberately does not have: a parsed payload, this build's release-date stamp,
/// and — for trials alone — the single clock read §6 permits. <see cref="LicenseSignatureResult"/>
/// hands on the two things step 7 starts from.
/// </para>
/// <para>
/// <strong>What a duplicated header field would do, and why it is not a hole.</strong> JSON does
/// not forbid repeating a key, and <see cref="JsonDocument"/> resolves a repeat to the last
/// occurrence. It cannot change a verdict here, because there is no negotiation for a second
/// reading to win: whichever <c>alg</c> is read must be exactly <c>ES256</c> or the licence is
/// refused, the signature is always checked as ES256, and it is checked over the literal bytes of
/// the header as written — so a header carrying two <c>alg</c>s or two <c>kid</c>s can only verify
/// if the licence service signed it that way, and then it is a licence the service issued.
/// </para>
/// </remarks>
internal static class LicenseSignatureVerifier
{
    /// <summary>FS-15 §1's cap: "Maximum accepted size: 16 KiB".</summary>
    internal const int MaximumSizeBytes = 16 * 1024;

    /// <summary>The only <c>alg</c> §1 accepts. There is no second value and no negotiation.</summary>
    internal const string Algorithm = "ES256";

    /// <summary>The only <c>typ</c> §1 accepts.</summary>
    internal const string MediaType = "rendlio-license+jws";

    /// <summary>§1's signature length: <c>r || s</c>, IEEE P1363, 32 bytes each.</summary>
    internal const int SignatureBytes = 64;

    /// <summary>The length of one P-256 affine coordinate, in bytes.</summary>
    private const int CoordinateBytes = 32;

    /// <summary>
    /// The characters FS-15 §5 step 2 trims. "ASCII whitespace" names this set exactly: space, tab,
    /// line feed, vertical tab, form feed, carriage return.
    /// </summary>
    /// <remarks>
    /// Spelled out rather than reached through <see cref="string.Trim()"/>, which trims every
    /// Unicode space separator — including U+00A0 and U+3000. Those are not ASCII whitespace, they
    /// cannot appear in a conformant licence, and trimming them would quietly repair a file §1 says
    /// is malformed.
    /// </remarks>
    private const string AsciiWhitespace = " \t\n\v\f\r";

    /// <summary>
    /// Runs FS-15 §5 steps 2–6 against the production key table.
    /// </summary>
    /// <param name="candidate">The licence text discovery produced (§5 step 1).</param>
    /// <returns>The verdict, with the header and payload segment when the signature verified.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="candidate"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The kid named by the licence resolves to an embedded key that cannot be imported — a defect
    /// in this build's table rather than in the licence. See the key-table overload.
    /// </exception>
    /// <remarks>
    /// Step 1 is discovery's, not this method's: "no candidate" is evaluation mode and W9001 (§4
    /// item 5), which is a different outcome from every verdict here, so a null candidate is a
    /// caller that skipped a step rather than a licence to refuse.
    /// </remarks>
    internal static LicenseSignatureResult Verify(string candidate) => Verify(candidate, TrustedKeys.All);

    /// <summary>
    /// Runs FS-15 §5 steps 2–6 against a supplied key table — the §3 rule 5 test hook.
    /// </summary>
    /// <param name="candidate">The licence text discovery produced (§5 step 1).</param>
    /// <param name="trustedKeys">The keys to trust for this call.</param>
    /// <returns>The verdict, with the header and payload segment when the signature verified.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The kid named by the licence resolves to an entry whose coordinates are not a point on
    /// P-256. That is a defect in the table, not in the licence — see the remarks.
    /// </exception>
    /// <remarks>
    /// <para>
    /// This overload is how §3 rule 5's test key reaches the algorithm, and passing the table as an
    /// argument is what keeps the key out of every build of this assembly: <c>test-0000</c>'s
    /// coordinates live in <c>Rendlio.Licensing.Tests</c> and travel in, so there is nothing for a
    /// release build to omit. The alternative — a conditionally-compiled table — would put the key
    /// in the Debug bytes and leave the CI assertion true only of one configuration.
    /// </para>
    /// <para>
    /// It also lets the suite state the rotation and compromise rules of §3.3/§3.4 as executed
    /// facts: a kid removed from the table produces <see cref="LicenseSignatureVerdict.UnknownKid"/>
    /// for licences it signed, and a kid added does not disturb the ones already there.
    /// </para>
    /// </remarks>
    internal static LicenseSignatureResult Verify(string candidate, IReadOnlyList<EmbeddedKey> trustedKeys)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(trustedKeys);

        // Step 2, in §5's order: the cap applies to the candidate as found, before the trim, so
        // padding a file past the limit with whitespace cannot smuggle it under the cap.
        //
        // The length test comes first and is not merely an optimisation: UTF-8 never encodes a
        // character in fewer than one byte, so a candidate longer than the cap in characters is
        // already over it in bytes, and this bounds the work GetByteCount does to 16 KiB no matter
        // how large the string is. The byte count is then §1's own measure — "Maximum accepted
        // size: 16 KiB" is a size in bytes — and for the ASCII single line §1 fixes, the two
        // measures are the same number.
        if (candidate.Length > MaximumSizeBytes || Encoding.UTF8.GetByteCount(candidate) > MaximumSizeBytes)
        {
            return LicenseSignatureResult.Refused(LicenseSignatureVerdict.TooLarge);
        }

        ReadOnlySpan<char> licence = candidate.AsSpan().Trim(AsciiWhitespace);

        // Step 3: exactly three non-empty segments. Exactly three segments means exactly two dots,
        // and the two dots a split would find are the first and the last — so the check is that
        // they are distinct, that nothing between them is a third, and that none of the three
        // pieces they cut is empty.
        int firstDot = licence.IndexOf('.');
        int lastDot = licence.LastIndexOf('.');
        if (firstDot <= 0
            || lastDot <= firstDot + 1
            || lastDot >= licence.Length - 1
            || licence[(firstDot + 1)..lastDot].IndexOf('.') >= 0)
        {
            return LicenseSignatureResult.Refused(LicenseSignatureVerdict.Malformed);
        }

        ReadOnlySpan<char> headerSegment = licence[..firstDot];
        ReadOnlySpan<char> payloadSegment = licence[(firstDot + 1)..lastDot];
        ReadOnlySpan<char> signatureSegment = licence[(lastDot + 1)..];

        // Step 4. Everything this step can fail on is one verdict, because §5 makes the step the
        // unit: a segment that is not base64url, bytes that are not JSON, JSON that is not an
        // object, and an object whose three required fields are wrong are all "the protected
        // header does not say what §1 requires".
        if (!Base64UrlText.TryDecode(headerSegment, out byte[] headerBytes)
            || !TryReadHeader(headerBytes, out LicenseHeader? header))
        {
            return LicenseSignatureResult.Refused(LicenseSignatureVerdict.BadHeader);
        }

        // Step 5.
        if (!TrustedKeys.TryFind(trustedKeys, header.Kid, out EmbeddedKey embedded))
        {
            return LicenseSignatureResult.Refused(LicenseSignatureVerdict.UnknownKid);
        }

        // Step 6. The signing input is `segment1 + "." + segment2`, which — because step 3 has
        // established there are exactly two dots — is the licence text up to the last one,
        // character for character as the file spells it.
        ReadOnlySpan<char> signingInput = licence[..lastDot];
        if (!Base64UrlText.TryDecode(signatureSegment, out byte[] signature)
            || signature.Length != SignatureBytes
            || !Ascii.IsValid(signingInput)
            || !VerifiesAgainst(embedded, signingInput, signature))
        {
            return LicenseSignatureResult.Refused(LicenseSignatureVerdict.BadSignature);
        }

        return LicenseSignatureResult.Verified(header, payloadSegment.ToString());
    }

    /// <summary>
    /// FS-15 §5 step 4's reading of the protected header.
    /// </summary>
    /// <param name="headerBytes">The decoded segment 1.</param>
    /// <param name="header">The header, when it says exactly what §1 requires.</param>
    /// <returns><see langword="true"/> when the header passes.</returns>
    private static bool TryReadHeader(byte[] headerBytes, [NotNullWhen(true)] out LicenseHeader? header)
    {
        header = null;

        try
        {
            using var document = JsonDocument.Parse(headerBytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (!TryReadString(document.RootElement, "alg", out string? alg)
                || !TryReadString(document.RootElement, "typ", out string? typ)
                || !TryReadString(document.RootElement, "kid", out string? kid))
            {
                return false;
            }

            // §1: `alg` MUST be exactly ES256, `typ` MUST be exactly rendlio-license+jws, `kid`
            // MUST be present. Ordinal because all three are machine tokens — a case-insensitive
            // or culture-aware comparison here would accept "es256" from a file that no library
            // in the world would emit, and under tr-TR it would not even be the same question.
            if (!string.Equals(alg, Algorithm, StringComparison.Ordinal)
                || !string.Equals(typ, MediaType, StringComparison.Ordinal)
                || kid.Length == 0)
            {
                return false;
            }

            header = new LicenseHeader(alg, typ, kid);
            return true;
        }
        catch (JsonException)
        {
            // Not JSON, or not UTF-8 — JsonDocument reports both this way. Step 4's verdict either
            // way, and nothing is logged: the bytes are attacker-controlled and unverified.
            return false;
        }
    }

    /// <summary>
    /// Reads a JSON string member.
    /// </summary>
    /// <param name="element">The header object.</param>
    /// <param name="name">The member name.</param>
    /// <param name="value">The member's value, when it is present and a string.</param>
    /// <returns><see langword="true"/> when the member is present and a string.</returns>
    /// <remarks>
    /// A member that is present but not a string fails rather than being coerced. §1 fixes all
    /// three as strings, and a numeric or null <c>kid</c> that stringified to something would be
    /// this code inventing a value the file did not contain.
    /// </remarks>
    private static bool TryReadString(JsonElement element, string name, [NotNullWhen(true)] out string? value)
    {
        if (element.TryGetProperty(name, out JsonElement member) && member.ValueKind == JsonValueKind.String)
        {
            value = member.GetString();
            return value is not null;
        }

        value = null;
        return false;
    }

    /// <summary>
    /// FS-15 §5 step 6's ECDSA check: P-256 over SHA-256, IEEE P1363 signature, against one
    /// embedded key.
    /// </summary>
    /// <param name="embedded">The key the header's kid resolved to.</param>
    /// <param name="signingInput">The ASCII characters of <c>segment1 + "." + segment2</c>.</param>
    /// <param name="signature">The 64 decoded signature bytes.</param>
    /// <returns><see langword="true"/> when the signature is this key's over these bytes.</returns>
    /// <exception cref="InvalidOperationException">The embedded key's coordinates are not usable.</exception>
    private static bool VerifiesAgainst(EmbeddedKey embedded, ReadOnlySpan<char> signingInput, byte[] signature)
    {
        // Caller has established the input is ASCII, so one byte per character exactly.
        byte[] signed = new byte[signingInput.Length];
        Encoding.ASCII.GetBytes(signingInput, signed);

        using ECDsa key = ImportPublicKey(embedded);
        return key.VerifyData(
            signed,
            signature,
            HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    /// <summary>
    /// Turns an <see cref="EmbeddedKey"/> into a verifier.
    /// </summary>
    /// <param name="embedded">The table entry.</param>
    /// <returns>An <see cref="ECDsa"/> holding the public key; the caller disposes it.</returns>
    /// <exception cref="InvalidOperationException">
    /// The coordinates are not two 32-byte base64url values, or are not a point on P-256.
    /// </exception>
    /// <remarks>
    /// It throws rather than answering <see cref="LicenseSignatureVerdict.BadSignature"/>, and the
    /// distinction matters: a bad entry in the table is a defect in this build, not a fact about
    /// the licence in front of it, and answering "bad signature" would refuse every licence that
    /// key ever signed while looking like the customer's problem. Same argument, and the same
    /// choice, as <c>RendlioBuild.ReadReleaseDate</c> makes for a missing release stamp.
    /// <c>TrustedKeysTests</c> imports every production entry so the branch cannot first be
    /// reached in the field.
    /// </remarks>
    private static ECDsa ImportPublicKey(EmbeddedKey embedded)
    {
        if (!Base64UrlText.TryDecode(embedded.X, out byte[] x)
            || !Base64UrlText.TryDecode(embedded.Y, out byte[] y)
            || x.Length != CoordinateBytes
            || y.Length != CoordinateBytes)
        {
            throw new InvalidOperationException(
                $"Embedded key '{embedded.Kid}' does not carry two {CoordinateBytes}-byte base64url "
                + "coordinates (FS-15 §3). The table is compiled in, so this is a build defect: no "
                + "licence signed by that kid can verify until it is corrected.");
        }

        var parameters = new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = x, Y = y },
        };

        try
        {
            return ECDsa.Create(parameters);
        }
        catch (Exception error) when (error is CryptographicException or ArgumentException or NotSupportedException)
        {
            // Three families, because the platforms disagree about how to say the same thing.
            // Measured on this repository's own suite: Windows CNG reports a point that is not on
            // the curve as PlatformNotSupportedException("The specified curve 'nistP256' or its
            // parameters are not valid for this platform"), wrapping a CryptographicException.
            // That message is actively misleading — the platform supports P-256 perfectly well; it
            // is the coordinates that are wrong — and it is not the message another platform gives.
            // Wrapping all three is what makes the diagnostic one sentence this repository controls,
            // identical everywhere, with the platform's own words preserved underneath.
            throw new InvalidOperationException(KeyRejected(embedded), error);
        }
    }

    /// <summary>The message for an embedded key the platform will not import.</summary>
    /// <param name="embedded">The table entry.</param>
    /// <returns>The message.</returns>
    private static string KeyRejected(EmbeddedKey embedded) =>
        $"Embedded key '{embedded.Kid}' could not be imported as a P-256 public key (FS-15 §3) — "
        + "its coordinates are almost certainly not a point on that curve. The table is compiled "
        + "in, so this is a build defect: the coordinates were transcribed wrongly, or they belong "
        + "to another curve. The inner exception carries what the platform said.";
}
