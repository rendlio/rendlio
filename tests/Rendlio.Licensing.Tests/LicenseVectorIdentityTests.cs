using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// What each committed <c>spec/fixtures/LIC/</c> vector <em>is</em>, as distinct from the verdict it
/// reaches.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="LicenseVectorTests"/> pins every vector to the FS-15 §5 verdict it must produce, and
/// that is the acceptance criterion. But three of the five verdicts are reachable for more than one
/// reason, so a verdict alone does not say a vector is the artifact its README describes:
/// <c>bad-signature</c> and <c>tampered-payload</c> both expect
/// <see cref="LicenseSignatureVerdict.BadSignature"/>, which any corrupted text produces, and
/// <c>unknown-kid</c> refuses at step 5 whatever its signature is — a vector carrying 64 random
/// bytes would pass. A regeneration that crossed two recipes, or a copy between two directories,
/// would leave the whole suite green.
/// </para>
/// <para>
/// So each case here pins the vector's identity, and the two interesting ones do it by <em>undoing
/// the single edit that made it</em>: flipping <c>bad-signature</c>'s bit back yields a licence that
/// verifies, and putting <c>tampered-payload</c>'s original claims back does too. Both edits are
/// involutions over the committed bytes, so nothing but the described artifact can satisfy them —
/// and neither needs a second file to compare against, which is what keeps them true across a
/// regeneration that changes every signature byte (<see cref="LicenseMinter"/>'s remarks).
/// </para>
/// <para>
/// The remaining two are pinned by recomputation: <c>unknown-kid</c>'s signature is shown to be a
/// real one by verifying it against a table that binds its kid to the test key, and
/// <c>alg-substitution</c>'s MAC is recomputed here — which is what makes it the textbook forgery
/// rather than a token that merely says <c>HS256</c>.
/// </para>
/// </remarks>
public sealed class LicenseVectorIdentityTests
{
    /// <summary>FS-15, the document these vectors are fixtures for.</summary>
    private const string Fs15 = "docs/FS/FS-15-licensing.md";

    /// <summary>The heading of the section whose example payload the happy path carries.</summary>
    private const string ClaimsHeading = "## 2. Payload claims";

    /// <summary>
    /// The happy-path vector carries exactly the claims FS-15 §2 prints, member for member.
    /// </summary>
    /// <remarks>
    /// The vector's payload is a string constant in <see cref="LicenseVectors"/>, so without this
    /// the two can drift apart silently: §2's example is what the minting service (FS-18) is written
    /// against, and a fixture that stopped matching it would be the one fully-formed licence in the
    /// tree quietly ceasing to be the one the specification shows. Read out of the document rather
    /// than copied into a second constant, which is the same drift one indirection later — the shape
    /// <c>Fs15ClaimContractTests</c> already uses for §2's other restatements.
    /// </remarks>
    [Fact]
    public void The_happy_path_vector_carries_the_claims_section_2_prints()
    {
        using var printed = JsonDocument.Parse(ExamplePayload());
        using var carried = JsonDocument.Parse(PayloadOf(LicenseVectors.ValidProfessional));

        Assert.Equal(Members(printed), Members(carried));
    }

    /// <summary>
    /// The <c>bad-signature</c> vector is a valid licence with one signature bit flipped — flipping
    /// it back verifies.
    /// </summary>
    /// <remarks>
    /// The exact statement of what §15's "flipped signature bit" row means, and it cannot be
    /// satisfied by anything else: XOR is its own inverse, so a vector that had been corrupted some
    /// other way — or copied from <c>tampered-payload</c>, which expects the same verdict — would
    /// not come back to a licence that verifies.
    /// </remarks>
    [Fact]
    public void The_bad_signature_vector_is_one_flipped_bit_from_a_valid_licence()
    {
        string repaired = LicenseMinter.FlipSignatureBit(Jws(LicenseVectors.BadSignature));

        Assert.Equal(
            LicenseSignatureVerdict.Valid,
            LicenseSignatureVerifier.Verify(repaired, TestKeys.Trusted).Verdict);
    }

    /// <summary>
    /// The <c>tampered-payload</c> vector is that same licence with <c>enterprise</c> claims pasted
    /// over the signed ones — putting the signed ones back verifies.
    /// </summary>
    /// <remarks>
    /// Two facts in one case, and both are needed. The first assertion says the edit is the one the
    /// README claims (the tier raised, which is the edit with a motive); the second says everything
    /// else about the file is a genuine licence, so §5 step 6 is what refuses it rather than a
    /// header or a signature that was never right.
    /// </remarks>
    [Fact]
    public void The_tampered_payload_vector_is_a_signed_licence_with_enterprise_claims_pasted_in()
    {
        Assert.Equal(LicenseVectors.UpgradedPayload, PayloadOf(LicenseVectors.TamperedPayload));

        string restored = LicenseMinter.ReplacePayload(
            Jws(LicenseVectors.TamperedPayload),
            LicenseVectors.ProfessionalPayload);

        Assert.Equal(
            LicenseSignatureVerdict.Valid,
            LicenseSignatureVerifier.Verify(restored, TestKeys.Trusted).Verdict);
    }

    /// <summary>
    /// The <c>unknown-kid</c> vector carries a real signature, so FS-15 §5 step 5 is what refuses it.
    /// </summary>
    /// <remarks>
    /// Step 5 refuses on the kid alone and never reaches the signature, so this vector is the one
    /// whose signature no other assertion can see. Verified here against a table that binds its kid
    /// to the test key's coordinates — the licence unchanged, the trust decision changed — which is
    /// also §3 rule 3's rotation from the other side: the same file that a build without the kid
    /// refuses is accepted by a build that has it.
    /// </remarks>
    [Fact]
    public void The_unknown_kid_vector_carries_a_genuine_signature()
    {
        IReadOnlyList<EmbeddedKey> pretending = [new EmbeddedKey(TestKeys.UntrustedKid, TestKeys.X, TestKeys.Y)];

        Assert.Equal(TestKeys.UntrustedKid, HeaderMember(LicenseVectors.UnknownKid, "kid"));
        Assert.Equal(
            LicenseSignatureVerdict.Valid,
            LicenseSignatureVerifier.Verify(Text(LicenseVectors.UnknownKid), pretending).Verdict);
    }

    /// <summary>
    /// The <c>alg-substitution</c> vector is a correct HS256 token keyed with the verifier's own
    /// public point.
    /// </summary>
    /// <remarks>
    /// Recomputed rather than assumed, because the whole value of the vector is that a verifier
    /// which honoured <c>alg</c> would <em>accept</em> it: the attacker's secret is the public key,
    /// which is public. A file that merely said <c>HS256</c> over a random third segment would reach
    /// the same <c>bad-header</c> verdict while demonstrating nothing, and nothing else in the suite
    /// would notice the difference.
    /// </remarks>
    [Fact]
    public void The_alg_substitution_vector_is_a_real_hs256_forgery()
    {
        string[] segments = LicenseMinter.Segments(Jws(LicenseVectors.AlgSubstitution));

        Assert.Equal("HS256", HeaderMember(LicenseVectors.AlgSubstitution, "alg"));
        Assert.Equal(LicenseSignatureVerifier.MediaType, HeaderMember(LicenseVectors.AlgSubstitution, "typ"));
        Assert.Equal(TestKeys.Kid, HeaderMember(LicenseVectors.AlgSubstitution, "kid"));

        byte[] secret = [.. Decode(TestKeys.X), .. Decode(TestKeys.Y)];
        byte[] recomputed = HMACSHA256.HashData(
            secret,
            Encoding.ASCII.GetBytes(segments[0] + "." + segments[1]));

        Assert.Equal(recomputed, Decode(segments[2]));
    }

    /// <summary>No two vectors are the same text.</summary>
    /// <remarks>
    /// The cheapest guard against the failure the cases above are shaped around: a directory whose
    /// licence file was copied from a sibling. Every vector is minted separately — even
    /// <c>bad-signature</c> and <c>tampered-payload</c>, which describe edits to "a valid licence",
    /// are each a fresh mint — so no two of them share bytes for any legitimate reason.
    /// </remarks>
    [Fact]
    public void No_two_vectors_share_a_text()
    {
        string[] texts = [.. LicenseVectors.All.Select(vector => Jws(vector.Fixture))];

        Assert.Equal(texts.Length, texts.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>The committed licence text of a vector, exactly as stored.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The file's text.</returns>
    private static string Text(string fixture) => File.ReadAllText(RepoPaths.LicenceInput(fixture));

    /// <summary>
    /// The committed text with its trailing newline removed, for the cases that take it apart.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The compact JWS on its own.</returns>
    /// <remarks>
    /// FS-15 §5 step 2 does this trim for the verifier; <see cref="LicenseMinter.Segments"/> does
    /// not, and would hand a signature segment with a newline on the end to a decoder that correctly
    /// refuses it.
    /// </remarks>
    private static string Jws(string fixture) => Text(fixture).Trim();

    /// <summary>The decoded payload of a vector.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>Segment 2's UTF-8 text.</returns>
    private static string PayloadOf(string fixture) =>
        Encoding.UTF8.GetString(Decode(LicenseMinter.Segments(Jws(fixture))[1]));

    /// <summary>One string member of a vector's protected header.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The member's value.</returns>
    private static string HeaderMember(string fixture, string name)
    {
        using var header = JsonDocument.Parse(Decode(LicenseMinter.Segments(Jws(fixture))[0]));

        return header.RootElement.GetProperty(name).GetString()
            ?? throw new InvalidOperationException($"{fixture}'s header member '{name}' is null.");
    }

    /// <summary>Decodes base64url, failing the test when it is not.</summary>
    /// <param name="base64Url">The encoded text.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Decode(string base64Url)
    {
        Assert.True(Base64UrlText.TryDecode(base64Url, out byte[] bytes), base64Url);
        return bytes;
    }

    /// <summary>The JSON payload FS-15 §2 prints as its example.</summary>
    /// <returns>The fenced block's text.</returns>
    private static string ExamplePayload()
    {
        string markdown = File.ReadAllText(
            Path.Combine(RepoPaths.Root, Fs15.Replace('/', Path.DirectorySeparatorChar)));

        int section = markdown.IndexOf(ClaimsHeading, StringComparison.Ordinal);
        Assert.True(section >= 0, $"{Fs15} has no section '{ClaimsHeading}'.");

        int fence = markdown.IndexOf("```json", section, StringComparison.Ordinal);
        Assert.True(fence >= 0, $"{ClaimsHeading} has no example payload.");

        int open = markdown.IndexOf('\n', fence) + 1;
        int close = markdown.IndexOf("```", open, StringComparison.Ordinal);
        Assert.True(close > open, $"{ClaimsHeading}'s example payload is not closed.");

        return markdown[open..close];
    }

    /// <summary>A JSON object's members as sorted <c>name=value</c> text.</summary>
    /// <param name="document">The object.</param>
    /// <returns>One entry per member, ordinal-sorted.</returns>
    /// <remarks>
    /// Sorted so that member order — which JSON does not fix and the FS example does not share with
    /// the compact payload — is not what the comparison turns on, and raw rather than parsed so a
    /// string claim and a numeric one are told apart: <c>"iat": 1746057600</c> and
    /// <c>"iat": "1746057600"</c> are different claims and §2 fixes which.
    /// </remarks>
    private static List<string> Members(JsonDocument document) =>
    [
        .. document.RootElement.EnumerateObject()
            .Select(member => member.Name + "=" + member.Value.GetRawText())
            .Order(StringComparer.Ordinal),
    ];
}
