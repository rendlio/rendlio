using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The managed Flate FS-07 §8.4 pins in-tree. Every stream this front compresses goes through it.
/// </summary>
/// <remarks>
/// <para>
/// Stateless and therefore safe to share; <see cref="Instance"/> is the one every caller uses. It
/// is a singleton rather than a static class so that <see cref="IFlate"/> stays substitutable — the
/// seam is the point, and a test that wants to prove a caller routes through the seam needs
/// something to substitute.
/// </para>
/// <para>
/// <b>Why this is first-party code and not a package.</b> Two candidates were available and neither
/// meets the clause. The runtime's own <c>DeflateStream</c> is native zlib-ng whose output moves
/// with the runtime and, on net8.0, with the operating system — measured, in
/// <c>docs/adr/015-in-tree-flate.md</c> §A. A third-party managed deflate would meet "managed" but
/// not "pinned in-tree": its bytes would be a property of a package version, it would enter the
/// dependency closure of a package we ship, and it would need a licence record, an SBOM component
/// and a provenance manifest for a few hundred lines of RFC 1951. §B of that ADR is the decision.
/// </para>
/// <para>
/// The encoder itself is <see cref="PinnedDeflate"/> in <c>Rendlio.Ir</c>, because an edited picture is
/// compressed with it too (ADR-015 Addendum A).
/// </para>
/// </remarks>
public sealed class PinnedFlate : IFlate
{
    private PinnedFlate()
    {
    }

    /// <summary>The shared instance. The type holds no state, so there is never a reason for another.</summary>
    public static PinnedFlate Instance { get; } = new PinnedFlate();

    /// <inheritdoc />
    public byte[] Compress(ReadOnlySpan<byte> data) => PinnedDeflate.CompressZlib(data);
}
