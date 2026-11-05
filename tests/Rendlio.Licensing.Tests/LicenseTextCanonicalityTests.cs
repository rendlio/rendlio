namespace Rendlio.Licensing.Tests;

/// <summary>
/// One licence, one text — the consequence of <see cref="Base64UrlText"/>'s canonical-tail rule for
/// a whole licence rather than for a segment, plus the two candidate shapes FS-15 §5 step 2 leaves
/// nothing of.
/// </summary>
/// <remarks>
/// <see cref="Base64UrlTextTests"/> states the decoder's rules on their own terms; what is asserted
/// here is that they are the rules a <em>licence</em> is read by. The distinction is not academic:
/// the signature segment is the one part of a licence that the signature does not cover, so a
/// decoder swapped for a lenient one — <c>System.Buffers.Text.Base64Url</c>, say, when the net8.0
/// target is eventually dropped — would give every licence sixteen equally valid texts without
/// failing a single verdict assertion elsewhere in this suite.
/// </remarks>
public sealed class LicenseTextCanonicalityTests
{
    /// <summary>The base64url alphabet in value order (RFC 4648 §5).</summary>
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    /// <summary>The committed happy path's signature is spelled the one way it can be.</summary>
    /// <remarks>
    /// The control for the case below, and a check on the minter besides: if the fixture's signature
    /// were not canonical to begin with, the re-spelling below would be comparing two texts that are
    /// both wrong.
    /// </remarks>
    [Fact]
    public void The_committed_signature_is_spelled_canonically()
    {
        string signature = LicenseMinter.Segments(Jws())[2];

        Assert.True(Base64UrlText.TryDecode(signature, out byte[] bytes), signature);
        Assert.Equal(LicenseSignatureVerifier.SignatureBytes, bytes.Length);
        Assert.Equal(signature, LicenseMinter.Encode(bytes));
    }

    /// <summary>A licence re-spelled without changing a signature byte is a different licence.</summary>
    /// <remarks>
    /// 64 bytes is 21 base64url quanta and one byte over, so the signature segment is 86 characters
    /// of which the last carries 2 bits of signature and 4 bits that encode nothing. RFC 4648 §3.5
    /// leaves it to the decoder whether those 4 must be zero; here they must, and this is what that
    /// costs an attacker: the re-spelled text below decodes to the same 64 bytes under a lenient
    /// decoder and is refused by this one. Without the rule, one licence would have sixteen texts,
    /// and any of them would verify.
    /// </remarks>
    [Fact]
    public void A_licence_has_exactly_one_text()
    {
        string[] segments = LicenseMinter.Segments(Jws());
        int last = Alphabet.IndexOf(segments[2][^1], StringComparison.Ordinal);

        Assert.True(last >= 0, segments[2]);
        Assert.Equal(0, last & 0x0F);

        string respelled = LicenseMinter.ReplaceSignatureSegment(
            Jws(),
            segments[2][..^1] + Alphabet[last | 0x01]);

        Assert.Equal(LicenseSignatureVerdict.Valid, Verdict(Jws()));
        Assert.Equal(LicenseSignatureVerdict.BadSignature, Verdict(respelled));
    }

    /// <summary>A candidate of nothing but ASCII whitespace is <c>malformed</c>.</summary>
    /// <param name="candidate">The candidate text.</param>
    /// <remarks>
    /// The shape a truncated download or an editor's stray save leaves behind, and the one input on
    /// which FS-15 §5 step 2's trim removes everything there is. It is step 3's verdict rather than
    /// an exception or a size verdict: after the trim there is a candidate, and it is not three
    /// segments.
    /// </remarks>
    [Theory]
    [InlineData(" ")]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData(" \t\n\v\f\r ")]
    public void A_candidate_of_nothing_but_whitespace_is_malformed(string candidate) =>
        Assert.Equal(LicenseSignatureVerdict.Malformed, Verdict(candidate));

    /// <summary>A licence saved with a byte-order mark is <c>bad-header</c>.</summary>
    /// <remarks>
    /// U+FEFF is not ASCII whitespace, so FS-15 §5 step 2 does not remove it and §1's "ASCII, single
    /// line" is no longer what the file holds — it lands in segment 1, which is then not base64url.
    /// Worth pinning because it is the likeliest way a real customer's file goes wrong (an editor
    /// that adds one on save), and because the fix is a decision for whoever implements §4's
    /// discovery rather than something to quietly absorb here: <c>File.ReadAllText</c> strips a BOM
    /// on the way in, so what the verifier is asked is only ever what discovery hands it.
    /// </remarks>
    [Fact]
    public void A_candidate_carrying_a_byte_order_mark_is_bad_header() =>
        Assert.Equal(LicenseSignatureVerdict.BadHeader, Verdict('\uFEFF' + Jws()));

    /// <summary>The committed happy-path licence, trimmed to its single line.</summary>
    /// <returns>The compact JWS.</returns>
    private static string Jws() =>
        File.ReadAllText(RepoPaths.LicenceInput(LicenseVectors.ValidProfessional)).Trim();

    /// <summary>The verdict of a candidate, against the table that trusts the test key.</summary>
    /// <param name="candidate">The licence text.</param>
    /// <returns>The verdict.</returns>
    private static LicenseSignatureVerdict Verdict(string candidate) =>
        LicenseSignatureVerifier.Verify(candidate, TestKeys.Trusted).Verdict;
}
