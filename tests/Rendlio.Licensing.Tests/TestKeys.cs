using System.Security.Cryptography;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §3 rule 5's test key — <c>kid: "test-0000"</c> — and the key table that trusts it.
/// </summary>
/// <remarks>
/// <para>
/// No private key material is kept in the repository. The signing pair is generated once per test
/// run, and <see cref="Public"/>, <see cref="Trusted"/> and <see cref="CreateSigner"/> all use that
/// pair, so a licence minted in a run verifies in the same run. No build of
/// <c>Rendlio.Licensing</c> trusts <c>test-0000</c>: <see cref="TrustedKeys.All"/> does not contain
/// it, and the only way it reaches the algorithm is a key table supplied from this assembly.
/// </para>
/// <para>
/// <see cref="X"/>, <see cref="Y"/> and <see cref="D"/> stay constants, for the tests that only need
/// fixed text to look for in a shipped build. <see cref="X"/> and <see cref="Y"/> are public
/// coordinates; <see cref="D"/> is a placeholder, not a key.
/// </para>
/// </remarks>
internal static class TestKeys
{
    /// <summary>FS-15 §3 rule 5's test kid.</summary>
    internal const string Kid = "test-0000";

    /// <summary>A kid no table trusts, for the <c>unknown-kid</c> vector.</summary>
    internal const string UntrustedKid = "2027-01";

    /// <summary>Placeholder text in the place of the private scalar, which is not kept here.</summary>
    internal const string D = "test-0000-private-scalar-not-in-repository";

    /// <summary>Base64url of a public X coordinate.</summary>
    internal const string X = "l96-PjSWBRD-J27sHOXyN-F4ifV9Fsu1WiY4rRjFfkM";

    /// <summary>Base64url of a public Y coordinate.</summary>
    internal const string Y = "DF6EIpWiOYetO82IC8i-IAdHA7nD4VgB6dwxeOFMgr0";

    private static readonly ECParameters Pair = GeneratePair();

    /// <summary>The run's test key as the embedded table would carry it.</summary>
    internal static EmbeddedKey Public { get; } = new(Kid, Encode(Pair.Q.X!), Encode(Pair.Q.Y!));

    /// <summary>The production table plus the test key.</summary>
    internal static IReadOnlyList<EmbeddedKey> Trusted { get; } = [.. TrustedKeys.All, Public];

    /// <summary>An <see cref="ECDsa"/> holding the run's test key pair, for minting.</summary>
    /// <returns>The signer; the caller disposes it.</returns>
    internal static ECDsa CreateSigner() => ECDsa.Create(Pair);

    private static ECParameters GeneratePair()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportParameters(includePrivateParameters: true);
    }

    private static string Encode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
