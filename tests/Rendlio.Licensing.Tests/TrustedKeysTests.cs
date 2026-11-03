using System.Security.Cryptography;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// The embedded key table of FS-15 §3, and the rotation and compromise rules that govern it.
/// </summary>
/// <remarks>
/// §3's rules 3 and 4 describe operations on this table rather than machinery inside it — rotation
/// is an append and a release, compromise is a deletion and a release — so there is no code to test
/// them against. What can be tested is the table itself: that the one kid it carries is the kid the
/// ops record says, that its coordinates really are a point on P-256, and that the two operations
/// have the consequences §3 promises when they are performed.
/// </remarks>
public sealed class TrustedKeysTests
{
    /// <summary>FS-15 §3's production kid.</summary>
    private const string ProductionKid = "2026-01";

    /// <summary>
    /// The table carries exactly the production key, with the coordinates recorded in the ops
    /// repository.
    /// </summary>
    /// <remarks>
    /// Spelled out rather than compared against the source, because that is the whole point: these
    /// coordinates are the trust root of every licence this engine will ever accept, and a change
    /// to them must be a deliberate edit in two places. The count is pinned too — a second
    /// production kid is a rotation, and a rotation is a release decision.
    /// </remarks>
    [Fact]
    public void The_table_is_the_one_production_key()
    {
        EmbeddedKey only = Assert.Single(TrustedKeys.All);

        Assert.Equal(ProductionKid, only.Kid);
        Assert.Equal("TBYBZ4mnzoDCQcuOiSSRQfBAiSnRD_1vyVl6m3pHI4g", only.X);
        Assert.Equal("1Jeshy2g8aj4FZnFyFMuA70oB2xN8_ZHGSFIrOVjzS8", only.Y);
    }

    /// <summary>
    /// Every embedded key's coordinates are a point on P-256.
    /// </summary>
    /// <remarks>
    /// The check that a transcription slip cannot ship. A wrong coordinate is not a compile error
    /// and not a test failure anywhere else — it is a build in which every licence signed by that
    /// kid throws on import, discovered by the first customer to run it. Re-deriving the point here
    /// moves that discovery into this repository.
    /// </remarks>
    [Fact]
    public void Every_embedded_key_is_a_point_on_p256()
    {
        foreach (EmbeddedKey key in TrustedKeys.All)
        {
            Assert.True(Base64UrlText.TryDecode(key.X, out byte[] x), $"{key.Kid} x");
            Assert.True(Base64UrlText.TryDecode(key.Y, out byte[] y), $"{key.Kid} y");

            var parameters = new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = x, Y = y },
            };

            using var imported = ECDsa.Create(parameters);
            Assert.Equal(256, imported.KeySize);
        }
    }

    /// <summary>No kid appears twice.</summary>
    /// <remarks>
    /// §3 rule 2 makes a kid a logical identifier the licence service sets explicitly, and §5
    /// step 5 resolves one to exactly one key. Two entries sharing a kid would make the lookup's
    /// answer depend on the order somebody happened to append them in.
    /// </remarks>
    [Fact]
    public void No_kid_appears_twice() =>
        Assert.Equal(
            TrustedKeys.All.Count,
            TrustedKeys.All.Select(static key => key.Kid).Distinct(StringComparer.Ordinal).Count());

    /// <summary>The shipped table does not carry the test key — FS-15 §3 rule 5.</summary>
    [Fact]
    public void The_table_does_not_carry_the_test_kid() =>
        Assert.DoesNotContain(TrustedKeys.All, key => string.Equals(key.Kid, TestKeys.Kid, StringComparison.Ordinal));

    /// <summary>The lookup finds a kid that is there.</summary>
    [Fact]
    public void The_lookup_finds_an_embedded_kid()
    {
        Assert.True(TrustedKeys.TryFind(TrustedKeys.All, ProductionKid, out EmbeddedKey key));
        Assert.Equal(ProductionKid, key.Kid);
    }

    /// <summary>The lookup is ordinal — nothing but an exact match counts.</summary>
    /// <param name="kid">A kid that is not in the table.</param>
    [Theory]
    [InlineData("2026-02")]
    [InlineData("2026-1")]
    [InlineData(" 2026-01")]
    [InlineData("2026-01 ")]
    [InlineData("")]
    [InlineData("test-0000")]
    public void The_lookup_refuses_anything_but_an_exact_match(string kid) =>
        Assert.False(TrustedKeys.TryFind(TrustedKeys.All, kid, out _));

    /// <summary>
    /// An embedded key whose coordinates are not two 32-byte values raises rather than refusing the
    /// licence.
    /// </summary>
    /// <remarks>
    /// A defect in the compiled-in table is a fact about the build, not about the licence in front
    /// of it. Answering <c>bad-signature</c> would blame the customer's file for something no file
    /// could fix, and would do it silently for every licence that key ever signed.
    /// </remarks>
    [Fact]
    public void A_key_whose_coordinates_are_the_wrong_length_raises()
    {
        const string Kid = "broken-length";
        IReadOnlyList<EmbeddedKey> table = [new EmbeddedKey(Kid, "AAAA", "AAAA")];
        string licence = LicenseMinter.Mint(Kid, LicenseVectors.ProfessionalPayload);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => LicenseSignatureVerifier.Verify(licence, table));

        Assert.Contains(Kid, error.Message, StringComparison.Ordinal);
    }

    /// <summary>An embedded key that is not on the curve raises for the same reason.</summary>
    /// <remarks>
    /// <para>
    /// The origin is the shortest thing that is 32 bytes twice over and is not a point on P-256:
    /// the curve equation at <c>x = 0</c> gives <c>y² = b</c>, and <c>b</c> is not a square in this
    /// field. The two failures are separate cases because they are caught in separate places — one
    /// by this repository's decoder, one by the platform's key import.
    /// </para>
    /// <para>
    /// This one is also a platform-divergence guard, and it earned that role by catching one.
    /// Windows CNG raises <see cref="PlatformNotSupportedException"/> here — "the specified curve
    /// 'nistP256' or its parameters are not valid for this platform" — which is neither true nor
    /// what another platform says, and which is not a <see cref="CryptographicException"/> or an
    /// <see cref="ArgumentException"/> either. The verifier wraps all three families so that the
    /// diagnostic is one sentence this repository controls; without that, the same defect would
    /// surface as a different exception type and a misleading message per operating system.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_key_that_is_not_on_the_curve_raises()
    {
        const string Kid = "broken-point";
        string zero = new('A', 43);
        IReadOnlyList<EmbeddedKey> table = [new EmbeddedKey(Kid, zero, zero)];
        string licence = LicenseMinter.Mint(Kid, LicenseVectors.ProfessionalPayload);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => LicenseSignatureVerifier.Verify(licence, table));

        Assert.Contains(Kid, error.Message, StringComparison.Ordinal);
        Assert.NotNull(error.InnerException);
    }

    /// <summary>
    /// A licence signed by a kid that has been dropped from the table is <c>unknown-kid</c> — the
    /// whole of §3 rule 4's compromise handling.
    /// </summary>
    /// <remarks>
    /// The vector for it is <c>LIC/unknown-kid</c>; this states the rule from the table's side
    /// instead, by removing an entry that was there a moment ago. There is no revocation list to
    /// consult and no burned-key flag to set: removal is the mechanism, and its whole observable
    /// effect is this verdict.
    /// </remarks>
    [Fact]
    public void Dropping_a_kid_refuses_the_licences_it_signed()
    {
        string licence = LicenseMinter.Mint(LicenseVectors.ProfessionalPayload);

        Assert.Equal(
            LicenseSignatureVerdict.Valid,
            LicenseSignatureVerifier.Verify(licence, TestKeys.Trusted).Verdict);

        IReadOnlyList<EmbeddedKey> burned =
        [
            .. TestKeys.Trusted.Where(key => !string.Equals(key.Kid, TestKeys.Kid, StringComparison.Ordinal)),
        ];

        Assert.Equal(
            LicenseSignatureVerdict.UnknownKid,
            LicenseSignatureVerifier.Verify(licence, burned).Verdict);
    }
}
