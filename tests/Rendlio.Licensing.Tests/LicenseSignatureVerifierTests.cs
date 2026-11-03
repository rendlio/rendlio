using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §5 steps 1–6, step by step and boundary by boundary.
/// </summary>
/// <remarks>
/// <para>
/// The committed vectors next door are five whole licences; this is where the edges live. It is
/// organised the way §5 is — the tests for a step sit together and say which step they are — because
/// the algorithm's value is as much in its <em>order</em> as in its checks. Two orderings are
/// asserted outright rather than left to be inferred: that the header check refuses before any key
/// is looked up or any signature verified (which is what makes alg-substitution unreachable), and
/// that the size cap applies to the file as found rather than to what is left after trimming it.
/// </para>
/// <para>
/// Every case here uses <see cref="TestKeys.Trusted"/> unless it is specifically about the shipped
/// table, so what is under test is the algorithm rather than which keys happen to be embedded.
/// </para>
/// </remarks>
public sealed class LicenseSignatureVerifierTests
{
    // ---- arguments ----

    /// <summary>A null candidate is a caller that skipped FS-15 §5 step 1, not a licence to refuse.</summary>
    /// <remarks>
    /// "No candidate" is evaluation mode and W9001 (§4 item 5) — a different outcome from every
    /// verdict this type produces, decided by discovery before verification is asked anything. A
    /// null that returned <c>malformed</c> would let a caller that never looked for a licence report
    /// that it found a broken one.
    /// </remarks>
    [Fact]
    public void A_null_candidate_throws_rather_than_being_a_verdict()
    {
        Assert.Throws<ArgumentNullException>(() => LicenseSignatureVerifier.Verify(null!));
        Assert.Throws<ArgumentNullException>(() => LicenseSignatureVerifier.Verify("x", null!));
    }

    // ---- step 2: the size cap, and the trim ----

    /// <summary>A candidate at exactly FS-15 §1's 16 KiB is not over it.</summary>
    [Fact]
    public void A_candidate_at_the_cap_is_not_too_large()
    {
        string atTheCap = new('a', LicenseSignatureVerifier.MaximumSizeBytes);

        // Malformed, not TooLarge: it is inside the cap, so step 3 gets to refuse it for having no
        // segments. Asserting the later verdict is what makes this a boundary rather than a
        // tautology.
        Assert.Equal(LicenseSignatureVerdict.Malformed, Verdict(atTheCap));
    }

    /// <summary>One byte past the cap is <c>too-large</c>.</summary>
    [Fact]
    public void A_candidate_one_byte_past_the_cap_is_too_large()
    {
        string overTheCap = new('a', LicenseSignatureVerifier.MaximumSizeBytes + 1);

        Assert.Equal(LicenseSignatureVerdict.TooLarge, Verdict(overTheCap));
    }

    /// <summary>
    /// The cap counts bytes, so a candidate inside it in characters can still be over it.
    /// </summary>
    /// <remarks>
    /// §1 states a size in KiB and §5 step 2 rejects on it, and for the ASCII single line §1 fixes
    /// the two measures coincide exactly. They part company only for input that is not that format
    /// at all — which is precisely the input a cap is for.
    /// </remarks>
    [Fact]
    public void The_cap_is_measured_in_bytes_not_characters()
    {
        // U+20AC EURO SIGN: one UTF-16 char, three UTF-8 bytes.
        string multiByte = new('€', LicenseSignatureVerifier.MaximumSizeBytes);

        Assert.Equal(LicenseSignatureVerifier.MaximumSizeBytes, multiByte.Length);
        Assert.Equal(LicenseSignatureVerdict.TooLarge, Verdict(multiByte));
    }

    /// <summary>
    /// FS-15 §5 step 2 rejects before it trims, so whitespace cannot bring an oversized file under
    /// the cap.
    /// </summary>
    /// <remarks>
    /// The pair is the whole point: the same licence padded to exactly the cap verifies, and padded
    /// one character further is refused. Trim-then-measure would accept both, and the order in §5's
    /// sentence would be decoration.
    /// </remarks>
    [Fact]
    public void Whitespace_padding_does_not_bring_an_oversized_candidate_under_the_cap()
    {
        string licence = LicenseMinter.Mint(LicenseVectors.ProfessionalPayload);

        Assert.Equal(
            LicenseSignatureVerdict.Valid,
            Verdict(licence.PadLeft(LicenseSignatureVerifier.MaximumSizeBytes)));
        Assert.Equal(
            LicenseSignatureVerdict.TooLarge,
            Verdict(licence.PadLeft(LicenseSignatureVerifier.MaximumSizeBytes + 1)));
    }

    /// <summary>Every ASCII whitespace character is trimmed from both ends.</summary>
    [Fact]
    public void Ascii_whitespace_is_trimmed_from_both_ends()
    {
        const string Padding = " \t\n\v\f\r";
        string licence = LicenseMinter.Mint(LicenseVectors.ProfessionalPayload);

        Assert.Equal(LicenseSignatureVerdict.Valid, Verdict(Padding + licence + Padding));
    }

    /// <summary>Whitespace that is not ASCII is not trimmed — it is part of the licence text.</summary>
    /// <param name="separator">A Unicode space that is not ASCII whitespace.</param>
    /// <remarks>
    /// <see cref="string.Trim()"/> would remove all of these. §5 step 2 says ASCII whitespace, and
    /// §1 says the file is ASCII, so a leading U+00A0 is a file that is not a licence rather than a
    /// licence that needs tidying — and quietly repairing it would mean accepting a text no signer
    /// produced.
    /// </remarks>
    [Theory]
    [InlineData(' ')]
    [InlineData(' ')]
    [InlineData('　')]
    public void Non_ascii_whitespace_is_not_trimmed(char separator)
    {
        string licence = separator + LicenseMinter.Mint(LicenseVectors.ProfessionalPayload);

        // It lands in segment 1, which is then not base64url — step 4's verdict.
        Assert.Equal(LicenseSignatureVerdict.BadHeader, Verdict(licence));
    }

    // ---- step 3: exactly three non-empty segments ----

    /// <summary>Anything that is not three non-empty dot-separated segments is <c>malformed</c>.</summary>
    /// <param name="candidate">The candidate text.</param>
    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a")]
    [InlineData("a.b")]
    [InlineData("a.b.c.d")]
    [InlineData(".b.c")]
    [InlineData("a..c")]
    [InlineData("a.b.")]
    [InlineData("...")]
    public void A_candidate_that_is_not_three_non_empty_segments_is_malformed(string candidate) =>
        Assert.Equal(LicenseSignatureVerdict.Malformed, Verdict(candidate));

    /// <summary>A valid licence with a fourth segment appended is <c>malformed</c>.</summary>
    /// <remarks>
    /// The realistic shape of the case: a JWS with an extra part is a general-JWS or JWE
    /// serialization, and §1 accepts compact serialization only.
    /// </remarks>
    [Fact]
    public void A_fourth_segment_makes_a_valid_licence_malformed()
    {
        string licence = LicenseMinter.Mint(LicenseVectors.ProfessionalPayload);

        Assert.Equal(LicenseSignatureVerdict.Malformed, Verdict(licence + ".extra"));
    }

    // ---- step 4: the protected header ----

    /// <summary>A header that does not say exactly what FS-15 §1 requires is <c>bad-header</c>.</summary>
    /// <param name="headerJson">The protected header to mint with.</param>
    /// <param name="because">What is wrong with it.</param>
    [Theory]
    [InlineData("""{"alg":"HS256","kid":"test-0000","typ":"rendlio-license+jws"}""", "alg is HS256")]
    [InlineData("""{"alg":"none","kid":"test-0000","typ":"rendlio-license+jws"}""", "alg is none")]
    [InlineData("""{"alg":"ES384","kid":"test-0000","typ":"rendlio-license+jws"}""", "alg is a stronger curve")]
    [InlineData("""{"alg":"es256","kid":"test-0000","typ":"rendlio-license+jws"}""", "alg differs in case")]
    [InlineData("""{"alg":"ES256 ","kid":"test-0000","typ":"rendlio-license+jws"}""", "alg has a trailing space")]
    [InlineData("""{"kid":"test-0000","typ":"rendlio-license+jws"}""", "alg is absent")]
    [InlineData("""{"alg":"ES256","kid":"test-0000","typ":"JWT"}""", "typ is JWT")]
    [InlineData("""{"alg":"ES256","kid":"test-0000","typ":"rendlio-license+JWS"}""", "typ differs in case")]
    [InlineData("""{"alg":"ES256","kid":"test-0000"}""", "typ is absent")]
    [InlineData("""{"alg":"ES256","typ":"rendlio-license+jws"}""", "kid is absent")]
    [InlineData("""{"alg":"ES256","kid":"","typ":"rendlio-license+jws"}""", "kid is empty")]
    [InlineData("""{"alg":"ES256","kid":2026,"typ":"rendlio-license+jws"}""", "kid is a number")]
    [InlineData("""{"alg":"ES256","kid":null,"typ":"rendlio-license+jws"}""", "kid is null")]
    [InlineData("""{"alg":["ES256"],"kid":"test-0000","typ":"rendlio-license+jws"}""", "alg is an array")]
    [InlineData("""["ES256","test-0000"]""", "the header is an array")]
    [InlineData("\"ES256\"", "the header is a bare string")]
    [InlineData("not json at all", "the header is not JSON")]
    public void A_header_that_is_not_exactly_section_1s_is_bad_header(string headerJson, string because)
    {
        string licence = LicenseMinter.MintWithHeader(headerJson, LicenseVectors.ProfessionalPayload);

        Assert.True(Verdict(licence) == LicenseSignatureVerdict.BadHeader, because);
    }

    /// <summary>Unknown extra header fields are ignored — FS-15 §1, forward compatibility.</summary>
    /// <remarks>
    /// The positive half of the case above, and it has to be asserted separately: a header check
    /// tightened into an exact-field-set check would pass every row of that theory and quietly
    /// break every licence a future minting service issues with a field this build has not heard of.
    /// The extra field stays inside the signed bytes, so the licence still verifies as written.
    /// </remarks>
    [Fact]
    public void An_unknown_extra_header_field_is_ignored()
    {
        const string Header =
            """{"alg":"ES256","kid":"test-0000","typ":"rendlio-license+jws","cty":"application/json","x5t":"unused"}""";

        Assert.Equal(
            LicenseSignatureVerdict.Valid,
            Verdict(LicenseMinter.MintWithHeader(Header, LicenseVectors.ProfessionalPayload)));
    }

    /// <summary>A header segment carrying a character outside the alphabet is <c>bad-header</c>.</summary>
    /// <param name="intruder">The character substituted into an otherwise valid segment.</param>
    /// <remarks>
    /// Substituted into a real segment rather than tested on a short string of its own, so the
    /// segment's length stays exactly what it was: a shorter one would be refused for its length
    /// and the case would prove nothing about the alphabet. <c>+</c> and <c>/</c> are standard
    /// base64's two extra characters and <c>=</c> is its padding — the three ways a token minted by
    /// a library that reached for the wrong encoder would differ.
    /// </remarks>
    [Theory]
    [InlineData('+')]
    [InlineData('/')]
    [InlineData('=')]
    [InlineData(' ')]
    public void A_header_segment_outside_the_base64url_alphabet_is_bad_header(char intruder)
    {
        string[] segments = LicenseMinter.Segments(LicenseMinter.Mint(LicenseVectors.ProfessionalPayload));
        string headerSegment = intruder + segments[0][1..];

        Assert.Equal(
            LicenseSignatureVerdict.BadHeader,
            Verdict(headerSegment + "." + segments[1] + "." + segments[2]));
    }

    /// <summary>A header segment of one base64url character encodes no byte and is <c>bad-header</c>.</summary>
    [Fact]
    public void A_one_character_header_segment_is_bad_header()
    {
        string[] segments = LicenseMinter.Segments(LicenseMinter.Mint(LicenseVectors.ProfessionalPayload));

        Assert.Equal(
            LicenseSignatureVerdict.BadHeader,
            Verdict("e." + segments[1] + "." + segments[2]));
    }

    /// <summary>
    /// The header check refuses before the key lookup and before any signature is verified.
    /// </summary>
    /// <remarks>
    /// FS-15 §1's "there is no algorithm negotiation (prevents alg-substitution attacks)" is an
    /// ordering claim, and this is the measurement of it. The token here is a correct HS256 JWS
    /// whose MAC key is the verifier's own public point — the textbook forgery — carrying a
    /// signature segment padded to the 64 bytes step 6 wants, so no length check could be what
    /// refuses it. It is <c>bad-header</c>, which only step 4 produces.
    /// </remarks>
    [Fact]
    public void An_hs256_forgery_is_refused_at_the_header_not_at_the_signature()
    {
        string forgery = LicenseMinter.ForgeHs256(TestKeys.Kid, LicenseVectors.ProfessionalPayload);
        string padded = LicenseMinter.ReplaceSignatureSegment(
            forgery,
            LicenseMinter.Encode(new byte[LicenseSignatureVerifier.SignatureBytes]));

        Assert.Equal(LicenseSignatureVerdict.BadHeader, Verdict(forgery));
        Assert.Equal(LicenseSignatureVerdict.BadHeader, Verdict(padded));
    }

    /// <summary>
    /// An <c>alg: "none"</c> token in its canonical form — with no signature at all — is
    /// <c>malformed</c>, a step earlier still.
    /// </summary>
    /// <remarks>
    /// The reason <c>LIC/alg-substitution</c> is committed as the <c>HS256</c> half of FS-15 §15's
    /// "<c>HS256</c>/<c>none</c>" row rather than the <c>none</c> half: an unsecured JWS carries an
    /// empty third segment, so §5 step 3's three-non-empty-segments rule refuses it before step 4
    /// reads a header. Both spellings are refused; they are simply refused by different steps, and
    /// a fixture can only pin one verdict.
    /// </remarks>
    [Fact]
    public void An_unsecured_token_is_malformed_before_its_header_is_read()
    {
        const string Header = """{"alg":"none","kid":"test-0000","typ":"rendlio-license+jws"}""";
        string unsecured = LicenseMinter.EncodeText(Header)
            + "."
            + LicenseMinter.EncodeText(LicenseVectors.ProfessionalPayload)
            + ".";

        Assert.Equal(LicenseSignatureVerdict.Malformed, Verdict(unsecured));
    }

    // ---- step 5: the embedded key table ----

    /// <summary>A kid the table does not carry is <c>unknown-kid</c>.</summary>
    [Fact]
    public void A_kid_outside_the_table_is_unknown_kid()
    {
        string licence = LicenseMinter.Mint(TestKeys.UntrustedKid, LicenseVectors.ProfessionalPayload);

        Assert.Equal(LicenseSignatureVerdict.UnknownKid, Verdict(licence));
    }

    /// <summary>The kid match is ordinal — a kid differing only in case is not the same kid.</summary>
    [Fact]
    public void The_kid_match_is_case_sensitive()
    {
        string licence = LicenseMinter.Mint("TEST-0000", LicenseVectors.ProfessionalPayload);

        Assert.Equal(LicenseSignatureVerdict.UnknownKid, Verdict(licence));
    }

    /// <summary>The key lookup refuses before the signature is verified.</summary>
    /// <remarks>
    /// A licence that is wrong in two ways at once reports the earlier step, which is what makes
    /// §5's numbering a contract rather than a description. It also keeps the reason honest: a
    /// build that has dropped a burned kid (§3 rule 4) should tell its licensee the key is gone,
    /// not that their file is corrupt.
    /// </remarks>
    [Fact]
    public void An_unknown_kid_refuses_before_a_broken_signature_does()
    {
        string licence = LicenseMinter.FlipSignatureBit(
            LicenseMinter.Mint(TestKeys.UntrustedKid, LicenseVectors.ProfessionalPayload));

        Assert.Equal(LicenseSignatureVerdict.UnknownKid, Verdict(licence));
    }

    /// <summary>
    /// Adding a kid to the table leaves the ones already there alone — FS-15 §3 rule 3's rotation
    /// promise, stated as an executed fact.
    /// </summary>
    /// <remarks>
    /// The test key IS the added kid: <see cref="TestKeys.Trusted"/> is the production table with
    /// one entry appended, and the whole vector suite verifies against it while every production
    /// entry stays intact. Removal is the other half — §3 rule 4's compromise path — and it is what
    /// <see cref="A_kid_outside_the_table_is_unknown_kid"/> measures from the licence's side.
    /// </remarks>
    [Fact]
    public void A_rotation_appends_without_disturbing_the_existing_kids()
    {
        Assert.Equal(TrustedKeys.All.Count + 1, TestKeys.Trusted.Count);
        foreach (EmbeddedKey production in TrustedKeys.All)
        {
            Assert.Contains(production, TestKeys.Trusted);
        }
    }

    // ---- step 6: the signature ----

    /// <summary>One flipped signature bit is <c>bad-signature</c>.</summary>
    [Fact]
    public void A_flipped_signature_bit_is_bad_signature()
    {
        string licence = LicenseMinter.FlipSignatureBit(LicenseMinter.Mint(LicenseVectors.ProfessionalPayload));

        Assert.Equal(LicenseSignatureVerdict.BadSignature, Verdict(licence));
    }

    /// <summary>A payload edited after signing is <c>bad-signature</c>.</summary>
    [Fact]
    public void A_payload_edited_after_signing_is_bad_signature()
    {
        string licence = LicenseMinter.ReplacePayload(
            LicenseMinter.Mint(LicenseVectors.ProfessionalPayload),
            LicenseVectors.UpgradedPayload);

        Assert.Equal(LicenseSignatureVerdict.BadSignature, Verdict(licence));
    }

    /// <summary>A signature that is not exactly 64 bytes is <c>bad-signature</c>.</summary>
    /// <param name="length">The signature length to substitute.</param>
    /// <remarks>
    /// 71 is what a DER-encoded ECDSA signature typically measures. §1 fixes the encoding as
    /// IEEE P1363 <c>r || s</c>, and a verifier that accepted DER as well would be doing exactly
    /// the format negotiation §1 refuses to do for algorithms.
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(32)]
    [InlineData(63)]
    [InlineData(65)]
    [InlineData(71)]
    public void A_signature_that_is_not_64_bytes_is_bad_signature(int length)
    {
        string licence = LicenseMinter.ReplaceSignatureSegment(
            LicenseMinter.Mint(LicenseVectors.ProfessionalPayload),
            LicenseMinter.Encode(new byte[length]));

        Assert.Equal(LicenseSignatureVerdict.BadSignature, Verdict(licence));
    }

    /// <summary>A DER-encoded signature of the right licence is still <c>bad-signature</c>.</summary>
    /// <remarks>
    /// The same key, the same bytes, the same hash — only the signature encoding differs. Worth its
    /// own case because it is the one wrong signature that a well-meaning verifier might be talked
    /// into accepting: <c>ECDsa.VerifyData</c>'s default overload reads DER, so reaching for the
    /// obvious call rather than naming <c>IeeeP1363FixedFieldConcatenation</c> inverts this test.
    /// </remarks>
    [Fact]
    public void A_der_encoded_signature_is_bad_signature()
    {
        string signingInput = LicenseMinter.EncodeText(LicenseMinter.Header(TestKeys.Kid))
            + "."
            + LicenseMinter.EncodeText(LicenseVectors.ProfessionalPayload);

        using ECDsa signer = TestKeys.CreateSigner();
        byte[] der = signer.SignData(
            Encoding.ASCII.GetBytes(signingInput),
            HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence);

        Assert.Equal(
            LicenseSignatureVerdict.BadSignature,
            Verdict(signingInput + "." + LicenseMinter.Encode(der)));
    }

    /// <summary>
    /// A signature segment carrying a character outside the alphabet is <c>bad-signature</c>.
    /// </summary>
    /// <param name="intruder">The character substituted into an otherwise valid segment.</param>
    /// <remarks>
    /// Substituted rather than appended so the segment still decodes to 64 bytes' worth of
    /// characters — the length check is not what refuses it. The padding row is the one that
    /// matters most here: <c>=</c> is what a decoder that tolerated standard base64 would accept,
    /// and tolerating it would make the same 64 signature bytes spellable more than one way.
    /// </remarks>
    [Theory]
    [InlineData('+')]
    [InlineData('/')]
    [InlineData('=')]
    [InlineData(' ')]
    public void A_signature_segment_outside_the_base64url_alphabet_is_bad_signature(char intruder)
    {
        string[] segments = LicenseMinter.Segments(LicenseMinter.Mint(LicenseVectors.ProfessionalPayload));
        string licence = LicenseMinter.ReplaceSignatureSegment(
            segments[0] + "." + segments[1] + "." + segments[2],
            intruder + segments[2][1..]);

        Assert.Equal(LicenseSignatureVerdict.BadSignature, Verdict(licence));
    }

    /// <summary>
    /// A licence naming a trusted kid but signed by another key is <c>bad-signature</c>.
    /// </summary>
    /// <remarks>
    /// The check that the kid→key binding of step 5 is load-bearing. A verifier that looked the kid
    /// up and then verified against something else — the first key in the table, a key parsed out
    /// of the header — would pass every other case here and fail this one.
    /// </remarks>
    [Fact]
    public void A_trusted_kid_signed_by_a_different_key_is_bad_signature()
    {
        using var impostor = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string licence = LicenseMinter.MintWithHeader(
            LicenseMinter.Header(TestKeys.Kid),
            LicenseVectors.ProfessionalPayload,
            impostor);

        Assert.Equal(LicenseSignatureVerdict.BadSignature, Verdict(licence));
    }

    /// <summary>
    /// A non-ASCII character in the payload segment is <c>bad-signature</c>.
    /// </summary>
    /// <remarks>
    /// §5 step 6 signs "the ASCII bytes of <c>segment1 + "." + segment2</c>", and a character
    /// outside ASCII has none — so the licence is not the format §1 fixes and cannot be what any key
    /// signed. It is refused explicitly rather than by encoding it to a replacement character and
    /// letting the arithmetic fail, so the reason is a decision rather than a side effect.
    /// </remarks>
    [Fact]
    public void A_non_ascii_payload_segment_is_bad_signature()
    {
        string[] segments = LicenseMinter.Segments(LicenseMinter.Mint(LicenseVectors.ProfessionalPayload));

        Assert.Equal(
            LicenseSignatureVerdict.BadSignature,
            Verdict(segments[0] + ".abéc." + segments[2]));
    }

    // ---- the production entry point ----

    /// <summary>
    /// The single-argument entry point verifies against the shipped table, which does not trust the
    /// test key.
    /// </summary>
    [Fact]
    public void The_production_entry_point_uses_the_embedded_table()
    {
        string licence = LicenseMinter.Mint(LicenseVectors.ProfessionalPayload);

        Assert.Equal(LicenseSignatureVerdict.Valid, Verdict(licence));
        Assert.Equal(LicenseSignatureVerdict.UnknownKid, LicenseSignatureVerifier.Verify(licence).Verdict);
    }

    // ---- the reason tokens FS-15 §14 renders ----

    /// <summary>Each refusal renders the token FS-15 §5 names it by.</summary>
    /// <remarks>
    /// One body rather than a theory row per token, because a theory would have to take a
    /// <see cref="LicenseSignatureVerdict"/> parameter and xUnit needs its test methods public,
    /// which an internal enum cannot travel through.
    /// </remarks>
    [Fact]
    public void Each_refusal_renders_its_section_5_token()
    {
        Assert.Equal("too-large", LicenseSignatureVerdicts.Reason(LicenseSignatureVerdict.TooLarge));
        Assert.Equal("malformed", LicenseSignatureVerdicts.Reason(LicenseSignatureVerdict.Malformed));
        Assert.Equal("bad-header", LicenseSignatureVerdicts.Reason(LicenseSignatureVerdict.BadHeader));
        Assert.Equal("unknown-kid", LicenseSignatureVerdicts.Reason(LicenseSignatureVerdict.UnknownKid));
        Assert.Equal("bad-signature", LicenseSignatureVerdicts.Reason(LicenseSignatureVerdict.BadSignature));
    }

    /// <summary>Every verdict but <c>Valid</c> renders a kebab-case token.</summary>
    /// <remarks>
    /// The sweep the case above cannot be: a sixth verdict added without a token would pass every
    /// named assertion and throw the first time a W9002 tried to render it, which is a customer's
    /// log rather than a test run. Kebab-case because that is the shape §5's five tokens share and
    /// §14 interpolates them into prose.
    /// </remarks>
    [Fact]
    public void Every_refusal_has_a_token()
    {
        foreach (LicenseSignatureVerdict verdict in Enum.GetValues<LicenseSignatureVerdict>())
        {
            if (verdict == LicenseSignatureVerdict.Valid)
            {
                continue;
            }

            string reason = LicenseSignatureVerdicts.Reason(verdict);

            Assert.NotEmpty(reason);
            Assert.True(
                reason.All(static character => char.IsAsciiLetterLower(character) || character == '-'),
                $"{verdict} renders '{reason}'");
        }
    }

    /// <summary>A verdict that did not refuse has no reason to render.</summary>
    [Fact]
    public void A_valid_verdict_has_no_reason() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => LicenseSignatureVerdicts.Reason(LicenseSignatureVerdict.Valid));

    /// <summary>A refusal cannot be built without naming the step that refused.</summary>
    [Fact]
    public void A_refusal_must_name_a_step() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => LicenseSignatureResult.Refused(LicenseSignatureVerdict.Valid));

    /// <summary>The verdict of a candidate, against the table that trusts the test key.</summary>
    /// <param name="candidate">The licence text.</param>
    /// <returns>The verdict.</returns>
    private static LicenseSignatureVerdict Verdict(string candidate) =>
        LicenseSignatureVerifier.Verify(candidate, TestKeys.Trusted).Verdict;
}
