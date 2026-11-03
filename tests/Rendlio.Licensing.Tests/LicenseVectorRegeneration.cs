using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// The regeneration entry point for <c>spec/fixtures/LIC/*/input.license</c>. It writes nothing
/// unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set, so an ordinary run can never rewrite a vector
/// underneath the assertions that read it.
/// </summary>
/// <remarks>
/// <para>Same switch as <c>tests/Rendlio.Ooxml.Tests/FixtureRegeneration.cs</c> and the NUM and
/// TXT writers, so there is one variable to remember across the repository:</para>
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Licensing.Tests --filter FullyQualifiedName~LicenseVectorRegeneration</code>
/// <para>
/// What comes back is <em>not</em> the committed bytes. ECDSA signing draws a nonce, so every mint
/// of the same payload is a different, equally valid licence — a regeneration therefore rewrites
/// all five files with a diff on every line, and that diff carries no information. Regenerate only
/// when a recipe in <see cref="LicenseVectors"/> has actually changed, and read
/// <see cref="The_recipe_still_produces_the_verdict_the_committed_vector_claims"/> as the thing
/// that would have caught the drift.
/// </para>
/// <para>
/// No <c>spec/excel-verdicts.json</c> row is owed by any of this: those rows pin workbook fixtures
/// to an Excel probe, and a licence vector has no workbook and no Excel behaviour to be faithful
/// to. Nothing here was measured from Excel because there is nothing in FS-15 that Excel does.
/// </para>
/// </remarks>
public sealed class LicenseVectorRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    /// <summary>Rewrites every vector, or — by default — checks each one is on disk.</summary>
    [Fact]
    public void Rewrites_the_LIC_vectors_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            // The default path still asserts what it can: every vector the minter knows about has a
            // directory and a licence text to be read from.
            foreach (LicenseVector vector in LicenseVectors.All)
            {
                Assert.True(Directory.Exists(RepoPaths.Fixture(vector.Fixture)), vector.Fixture);
                Assert.True(File.Exists(RepoPaths.LicenceInput(vector.Fixture)), vector.Fixture);
            }

            return;
        }

        foreach (LicenseVector vector in LicenseVectors.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(vector.Fixture));

            // ASCII bytes and a single trailing LF, written directly rather than through a text
            // writer: FS-15 §1 fixes the format as one ASCII line, and the repository is LF
            // everywhere, so neither the encoding nor the line ending is the platform's to choose.
            File.WriteAllBytes(
                RepoPaths.LicenceInput(vector.Fixture),
                Encoding.ASCII.GetBytes(vector.Mint() + "\n"));
        }
    }

    /// <summary>
    /// A freshly minted vector reaches the same verdict as the committed one.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <remarks>
    /// This is what the workbook suites get from asserting a generator byte-for-byte, in the only
    /// form available to a randomized signature. Without it a recipe could drift from the fixture
    /// it owns — <c>tampered-payload</c> quietly minting a licence that is merely unsigned, say —
    /// and the next regeneration would be the run that overwrote the evidence.
    /// </remarks>
    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void The_recipe_still_produces_the_verdict_the_committed_vector_claims(string fixture)
    {
        LicenseVector vector = LicenseVectors.Of(fixture);

        LicenseSignatureResult minted = LicenseSignatureVerifier.Verify(vector.Mint(), TestKeys.Trusted);

        Assert.True(
            minted.Verdict == vector.Expected,
            $"{fixture}: a freshly minted vector verified to {minted.Verdict}, but the committed "
            + $"one is pinned to {vector.Expected}. The recipe and the fixture have drifted.");
    }

    /// <summary>
    /// Minting the same payload twice produces two different licences, both valid.
    /// </summary>
    /// <remarks>
    /// The measured statement of why nothing here is pinned to bytes: it is this run's evidence
    /// that .NET's ECDSA draws a fresh nonce per signature, rather than an assumption the fixture
    /// suite is built on. Should a runtime ever sign deterministically — RFC 6979 derives the nonce
    /// from the key and the message, which is a perfectly sound scheme — this is the test that says
    /// so, and the vectors could then be pinned to their bytes after all.
    /// </remarks>
    [Fact]
    public void Two_mints_of_one_payload_differ_and_both_verify()
    {
        string first = LicenseMinter.Mint(LicenseVectors.ProfessionalPayload);
        string second = LicenseMinter.Mint(LicenseVectors.ProfessionalPayload);

        Assert.NotEqual(first, second);
        Assert.True(LicenseSignatureVerifier.Verify(first, TestKeys.Trusted).IsSignatureValid);
        Assert.True(LicenseSignatureVerifier.Verify(second, TestKeys.Trusted).IsSignatureValid);
    }
}
