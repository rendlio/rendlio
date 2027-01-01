using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The managed Flate FS-07 §8.4 pins in-tree. Every stream this front compresses goes through it.
/// </summary>
/// <remarks>
/// <para>
/// Stateless and therefore safe to share; <see cref="Instance"/> is the one a caller without limits
/// uses. It is an object rather than a static class so that <see cref="IFlate"/> stays substitutable
/// — the seam is the point, and a test that wants to prove a caller routes through the seam needs
/// something to substitute.
/// </para>
/// <para>
/// A conversion takes one of its own from <see cref="Asking"/>: the content of one page can be
/// hundreds of megabytes, and packing them takes longer than a run may be over its time
/// (FS-12 §6). The bytes are the same from either.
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
    private readonly Action? _checkpoint;

    private PinnedFlate(Action? checkpoint)
    {
        _checkpoint = checkpoint;
    }

    /// <summary>The shared instance, which asks nobody.</summary>
    public static PinnedFlate Instance { get; } = new PinnedFlate(checkpoint: null);

    /// <summary>One that looks at a run's limits while it compresses; its bytes are those of <see cref="Instance"/>.</summary>
    /// <param name="checkpoint">
    /// Called after every megabyte of what is compressed, so that a host can end it by throwing. What it throws leaves
    /// <see cref="Compress"/>, and no stream comes of that call.
    /// </param>
    /// <returns>The compressor.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="checkpoint"/> is <see langword="null"/>.</exception>
    public static PinnedFlate Asking(Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);

        return new PinnedFlate(checkpoint);
    }

    /// <inheritdoc />
    public byte[] Compress(ReadOnlySpan<byte> data) => PinnedDeflate.CompressZlib(data, _checkpoint);
}
