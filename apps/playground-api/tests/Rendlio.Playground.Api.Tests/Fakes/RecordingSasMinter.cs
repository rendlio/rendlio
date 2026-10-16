using System.Globalization;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// A minter that signs nothing and remembers everything it was asked for.
/// </summary>
/// <remarks>
/// <para>This is where the SAS <em>policy</em> becomes an assertion at the ENDPOINT's level: what it
/// asks for — which container, which single blob, and until when. The signer's own half is asserted
/// in <c>UserDelegationSasTests</c>, on the query string a fabricated delegation key produces; what
/// neither can reach is whether Azure accepts the signature, because the lane's emulator implements
/// <c>getUserDelegationKey</c> only in OAuth mode, over HTTPS, against a bearer token carrying
/// <c>oid</c>/<c>tid</c>. That is the staging leg's (B2-18/B2-20).</para>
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
