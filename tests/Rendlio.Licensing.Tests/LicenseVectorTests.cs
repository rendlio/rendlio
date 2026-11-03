using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// The committed <c>spec/fixtures/LIC/</c> vectors, run through FS-15 §5 steps 1–6.
/// </summary>
/// <remarks>
/// <para>
/// These are RE-638's acceptance tests: five licence texts on disk, each one a
/// specific way a licence can be right or wrong, each pinned to the verdict §5 says it gets. The
/// unit tests next door reach the same steps with in-memory strings and cover far more of the
/// boundary; what the vectors add is that the algorithm has been run against artifacts a human
/// reviewed and a diff can show, rather than only against strings the same test built.
/// </para>
/// <para>
/// Every assertion is about an <em>outcome</em>. None is about the bytes of a signature, and none
/// can be: ECDSA draws a nonce per signature, so regenerating a vector produces different bytes
/// that verify exactly as well. <see cref="LicenseMinter"/>'s remarks carry the argument.
/// </para>
/// </remarks>
public sealed class LicenseVectorTests
{
    /// <summary>
    /// Each committed vector reaches the verdict FS-15 §5 says it should, on a build that trusts
    /// the §3 rule 5 test key.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void Each_vector_reaches_its_declared_verdict(string fixture)
    {
        LicenseVector vector = LicenseVectors.Of(fixture);

        LicenseSignatureResult result = LicenseSignatureVerifier.Verify(Text(fixture), TestKeys.Trusted);

        Assert.True(
            result.Verdict == vector.Expected,
            $"{fixture} ({vector.Intent}) verified to {result.Verdict}, expected {vector.Expected}.");
    }

    /// <summary>
    /// No vector is accepted by a build carrying only the production table — the executable half of
    /// FS-15 §3 rule 5's "release builds MUST NOT contain the test key".
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <remarks>
    /// <see cref="TestKeyAbsenceTests"/> shows the key material is not in the shipped bytes; this
    /// shows what that means for a licence. Both are needed: an assembly could be free of the
    /// coordinates and still trust the kid by some other route, and a table could hold the kid
    /// while the scan found nothing because the scan was broken.
    /// </remarks>
    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void No_vector_is_accepted_by_the_production_key_table(string fixture)
    {
        LicenseSignatureResult result = LicenseSignatureVerifier.Verify(Text(fixture));

        Assert.True(
            result.Verdict != LicenseSignatureVerdict.Valid,
            $"{fixture} was accepted by the production key table. Every vector is signed by the "
            + "test key, so a shipped build must refuse all five.");
    }

    /// <summary>
    /// The happy-path licence — the one a test build accepts — is <c>unknown-kid</c> on a shipped
    /// build, for the one reason that matters: <c>test-0000</c> is not in the table.
    /// </summary>
    [Fact]
    public void The_happy_path_vector_is_unknown_kid_on_a_shipped_build()
    {
        LicenseSignatureResult result = LicenseSignatureVerifier.Verify(Text(LicenseVectors.ValidProfessional));

        Assert.Equal(LicenseSignatureVerdict.UnknownKid, result.Verdict);
    }

    /// <summary>
    /// The verified happy path hands on exactly what FS-15 §5 step 7 starts from: the header it
    /// checked, and segment 2 still encoded.
    /// </summary>
    [Fact]
    public void The_happy_path_vector_exposes_its_header_and_payload()
    {
        LicenseSignatureResult result = LicenseSignatureVerifier.Verify(
            Text(LicenseVectors.ValidProfessional),
            TestKeys.Trusted);

        Assert.Equal(LicenseSignatureVerdict.Valid, result.Verdict);
        Assert.True(result.IsSignatureValid);
        Assert.NotNull(result.Header);
        Assert.Equal(LicenseSignatureVerifier.Algorithm, result.Header.Alg);
        Assert.Equal(LicenseSignatureVerifier.MediaType, result.Header.Typ);
        Assert.Equal(TestKeys.Kid, result.Header.Kid);

        Assert.NotNull(result.PayloadSegment);
        Assert.True(Base64UrlText.TryDecode(result.PayloadSegment, out byte[] payload));
        Assert.Equal(LicenseVectors.ProfessionalPayload, Encoding.UTF8.GetString(payload));
    }

    /// <summary>
    /// A refused vector exposes nothing — FS-15 §5 step 9's <c>Invalid</c> carries a reason and no
    /// licence content.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <remarks>
    /// Sweeping every vector rather than one, because the four refusals stop at four different
    /// steps and two of them (<c>bad-signature</c>, <c>tampered-payload</c>) have read a header by
    /// the time they refuse. Those are precisely the ones where a diagnostic could leak
    /// attacker-controlled text.
    /// </remarks>
    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void A_refused_vector_exposes_no_licence_content(string fixture)
    {
        LicenseSignatureResult result = LicenseSignatureVerifier.Verify(Text(fixture), TestKeys.Trusted);
        if (result.IsSignatureValid)
        {
            return;
        }

        Assert.Null(result.Header);
        Assert.Null(result.PayloadSegment);
    }

    /// <summary>
    /// Every committed vector is the file format FS-15 §1 fixes: ASCII, one line, under 16 KiB.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <remarks>
    /// A vector that had picked up a BOM, a CRLF in the middle, or a non-ASCII character would
    /// still reach its declared verdict — <c>bad-header</c> and <c>malformed</c> absorb a great
    /// deal — and would then be pinning the wrong thing entirely. The trailing newline is the
    /// repository's file convention and is what §5 step 2's trim exists for, so it is trimmed here
    /// before the single-line check rather than banned.
    /// </remarks>
    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void Each_vector_is_a_single_ascii_line_within_the_size_cap(string fixture)
    {
        byte[] bytes = File.ReadAllBytes(RepoPaths.LicenceInput(fixture));

        Assert.True(bytes.Length <= LicenseSignatureVerifier.MaximumSizeBytes, $"{fixture} is {bytes.Length} bytes");
        Assert.False(bytes.Any(static value => value > 0x7F), $"{fixture} holds a non-ASCII byte");

        string trimmed = Encoding.ASCII.GetString(bytes).Trim();
        Assert.False(trimmed.Any(char.IsWhiteSpace), $"{fixture} is not a single line");
        Assert.Equal(2, trimmed.Count(static character => character == '.'));
    }

    /// <summary>
    /// Every vector directory carries the two files its fixture kind owes — the input slot and the
    /// README (docs/FEATURE-REGISTRY-TOOLING.md §6.5, REG004).
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <remarks>
    /// <c>gen-features validate</c> is the gate for this and runs in CI; asserting it here as well
    /// means a vector added to <see cref="LicenseVectors"/> without a directory fails in the suite
    /// that owns it, naming the fixture, instead of in a tool run that names a path.
    /// </remarks>
    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void Each_vector_directory_is_complete(string fixture)
    {
        Assert.True(Directory.Exists(RepoPaths.Fixture(fixture)), fixture);
        Assert.True(File.Exists(RepoPaths.LicenceInput(fixture)), $"{fixture}/input.license");
        Assert.True(File.Exists(Path.Combine(RepoPaths.Fixture(fixture), "README.md")), $"{fixture}/README.md");
    }

    /// <summary>The committed licence text of a vector.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The file's text, exactly as stored.</returns>
    private static string Text(string fixture) => File.ReadAllText(RepoPaths.LicenceInput(fixture));
}
