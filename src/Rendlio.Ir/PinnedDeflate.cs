namespace Rendlio.Ir;

/// <summary>
/// The engine's one compressor (ADR-015): RFC 1951 deflate in an RFC 1950 wrapper, written in this
/// repository so that the same samples give the same bytes on every machine and runtime.
/// </summary>
/// <remarks>
/// Two things use it: every stream of a PDF (<c>Rendlio.Render.Pdf.PinnedFlate</c>, FS-07 §8.4) and the
/// PNG an edited picture is written as (<see cref="PngEncoder.EncodeCompressed"/>). It stands in this
/// assembly because both may refer to it.
/// </remarks>
public static class PinnedDeflate
{
    /// <summary>Compresses bytes into a zlib stream.</summary>
    /// <param name="data">The bytes; may be empty.</param>
    /// <returns>Two header bytes, the deflate data and a big-endian Adler-32.</returns>
    public static byte[] CompressZlib(ReadOnlySpan<byte> data) => DeflateEncoder.CompressZlib(data);
}
