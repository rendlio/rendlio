using System.IO.Compression;

namespace Rendlio.Ir.Tests;

/// <summary>
/// The three raster media parts of <c>spec/fixtures/IMG/raster-transcode</c>, read out of the
/// committed package.
/// </summary>
/// <remarks>
/// <b>Out of the ZIP and never off the generator.</b> That fixture's README says why in full: the
/// generator comparison is two-sided — edit <c>ImageFixtures</c> and regenerate, and the committed
/// bytes and the generator move together — so a decoder held to the generator would be held to
/// nothing. These bytes are the ones the fixture's Excel verdict was recorded against and the ones
/// <c>ImageMediaFormatTests</c> already holds to their own formats' internal agreements; this file
/// is where they meet the decoder that has to read them.
/// </remarks>
internal static class RasterParts
{
    /// <summary>The fixture whose package carries the three parts.</summary>
    private const string Fixture = "IMG/raster-transcode/input.xlsx";

    /// <summary>
    /// The 2 × 2 24-bit uncompressed BMP — bottom-up, top row red, bottom row blue.
    /// </summary>
    /// <returns>The part's bytes.</returns>
    internal static byte[] Bmp() => Part("xl/media/image1.bmp");

    /// <summary>The 2 × 2 GIF89a with a two-colour table and indices <c>0 1 1 0</c>.</summary>
    /// <returns>The part's bytes.</returns>
    internal static byte[] Gif() => Part("xl/media/image2.gif");

    /// <summary>The 2 × 2 8-bit greyscale TIFF whose one strip is the ramp <c>00 40 80 FF</c>.</summary>
    /// <returns>The part's bytes.</returns>
    internal static byte[] Tiff() => Part("xl/media/image3.tif");

    /// <summary>Reads one part out of the committed package.</summary>
    /// <param name="name">The OPC part name.</param>
    /// <returns>The part's bytes.</returns>
    private static byte[] Part(string name)
    {
        using ZipArchive package = ZipFile.OpenRead(Goldens.Resolve(Fixture));
        ZipArchiveEntry entry = package.GetEntry(name)
            ?? throw new InvalidOperationException($"'{Fixture}' carries no part '{name}'.");

        using Stream stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
