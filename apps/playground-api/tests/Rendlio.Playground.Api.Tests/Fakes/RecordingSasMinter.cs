using System.Globalization;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// A minter that signs nothing and remembers everything it was asked for.
/// </summary>
/// <remarks>
/// <para>This is where the SAS <em>policy</em> becomes an assertion. Signing needs a storage account
/// — Azurite implements <c>getUserDelegationKey</c> but only in OAuth mode, over HTTPS, against a
/// bearer token carrying <c>oid</c>/<c>tid</c>, and this lane's CI runs no emulator for this service
/// — so the staging leg (B2-18/B2-20) is what proves the signature. What is decidable here, and is
/// the part a code change could silently get wrong, is what the endpoint ASKS for: which container,
/// which single blob, and until when. Those are the recorded grants.</para>
/// <para>The URL it hands back is deliberately not a plausible SAS. A stub that looked like the real
/// thing would invite an assertion on its query string, and that assertion would be about this
/// class rather than about the service.</para>
/// </remarks>
internal sealed class RecordingSasMinter : IArtefactSasMinter
{
    private readonly List<ArtefactGrant> _grants = [];

    /// <summary>Every grant asked for, in the order it was asked for.</summary>
    internal IReadOnlyList<ArtefactGrant> Grants => _grants;

    /// <inheritdoc />
    public ValueTask<Uri> MintReadOnlyAsync(ArtefactGrant grant, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(grant.Container);
        ArgumentException.ThrowIfNullOrWhiteSpace(grant.BlobName);
        cancellationToken.ThrowIfCancellationRequested();

        _grants.Add(grant);

        return ValueTask.FromResult(new Uri(
            "https://stub.invalid/"
            + grant.Container
            + "/"
            + grant.BlobName
            + "?stub-expiry="
            + Uri.EscapeDataString(grant.ExpiresAt.ToString("O", CultureInfo.InvariantCulture)),
            UriKind.Absolute));
    }
}
