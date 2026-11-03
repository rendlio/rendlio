using System.Reflection;
using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §3 rule 1 and §11 from the shipped assembly's side: the engine verifies, and cannot sign.
/// </summary>
/// <remarks>
/// <para>
/// "The licence service (FS-18) is the only signer, for every tier" is a custody statement about an
/// Azure Key Vault key, and nothing in this repository can check where a private key lives. What can
/// be checked is the other half of it — that the engine has no signing capability to misuse — and
/// until now nothing did. <see cref="EmbeddedKey"/> having no field for a private key is the design
/// that makes it true; this is the measurement, and it covers the whole assembly rather than one
/// type, so a signing path added anywhere in <c>Rendlio.Licensing</c> fails here.
/// </para>
/// <para>
/// The needles are member names, which a compiled assembly stores in its metadata as UTF-8 — the
/// same property <see cref="TestKeyAbsenceTests"/> relies on, and the reason a control is
/// mandatory: an absence result is worth exactly as much as the proof that the scan can find
/// anything at all.
/// </para>
/// <para>
/// Two things this deliberately does not assert. Not <c>DateTime</c>: FS-15 §5.8b permits the engine
/// exactly one clock read, for trial expiry, and it lands in this assembly. Not <c>Sign</c> on its
/// own: it is a substring of <c>DSASignatureFormat</c> and of half the type names in this module, so
/// the needles are whole member names.
/// </para>
/// </remarks>
public sealed class EngineNeverSignsTests
{
    /// <summary>None of this theory's needles appears in the engine assembly.</summary>
    /// <param name="member">The member name that must not appear.</param>
    /// <remarks>
    /// <para>
    /// <c>SignData</c> and <c>SignHash</c> are the two ways <see cref="System.Security.Cryptography.ECDsa"/>
    /// produces a signature — and cover <c>TrySignData</c> / <c>TrySignHash</c>, which contain them.
    /// The import and export members are the ways private-key material would get in or out, and
    /// <c>GenerateKey</c> is the way one would be conjured. <c>HMACSHA256</c> is here for a different
    /// reason: it is what an <c>alg</c>-substitution forgery is verified with, and an assembly that
    /// cannot compute a MAC at all cannot be argued into checking one.
    /// </para>
    /// <para>
    /// The list is what a mint would have to reach for, not a census of everything that touches a
    /// key: <c>ECDsa.Create(ECParameters)</c> is referenced by the verifier — it has to be — and it
    /// takes a private key whenever <c>ECParameters.D</c> is set. What keeps that harmless is
    /// structural rather than textual. <see cref="EmbeddedKey"/> has no field for a private half, so
    /// nothing here can supply a <c>D</c>; and without <c>SignData</c> or <c>SignHash</c>, a key that
    /// somehow arrived could still not produce a signature.
    /// </para>
    /// </remarks>
    [Theory]
    [InlineData("SignData")]
    [InlineData("SignHash")]
    [InlineData("ImportECPrivateKey")]
    [InlineData("ImportPkcs8PrivateKey")]
    [InlineData("ImportFromPem")]
    [InlineData("ExportECPrivateKey")]
    [InlineData("ExportParameters")]
    [InlineData("GenerateKey")]
    [InlineData("HMACSHA256")]
    public void The_engine_assembly_references_no_signing_or_private_key_member(string member) =>
        Assert.False(
            Holds(member),
            $"'{member}' is referenced by {Engine.Location}. FS-15 §3 rule 1 puts every mint behind "
            + "the licence service's Key Vault identity, and §11 makes verification pure computation "
            + "over the licence text and the embedded keys — the engine has no business signing.");

    /// <summary>Control: the scan finds the member the engine does use.</summary>
    /// <remarks>
    /// Without this the theory above would pass just as well against an empty file, a path that
    /// resolved somewhere else, or an encoding the scan does not look for.
    /// </remarks>
    [Fact]
    public void The_engine_assembly_references_the_verification_member() =>
        Assert.True(Holds("VerifyData"), Engine.Location);

    /// <summary>The assembly under test.</summary>
    private static Assembly Engine => typeof(TrustedKeys).Assembly;

    /// <summary>The engine assembly's bytes, read once.</summary>
    private static class EngineBytes
    {
        internal static readonly byte[] Value = File.ReadAllBytes(Engine.Location);
    }

    /// <summary>Whether the assembly's metadata names a member.</summary>
    /// <param name="member">The member name.</param>
    /// <returns><see langword="true"/> when the name appears in the image.</returns>
    /// <remarks>
    /// UTF-8 only, unlike <see cref="TestKeyAbsenceTests"/>'s scan: a member name reaches an
    /// assembly through the metadata string heap, which is UTF-8, and never as a string literal.
    /// </remarks>
    private static bool Holds(string member) =>
        EngineBytes.Value.AsSpan().IndexOf(Encoding.UTF8.GetBytes(member)) >= 0;
}
