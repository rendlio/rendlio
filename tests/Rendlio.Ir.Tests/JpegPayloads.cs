namespace Rendlio.Ir.Tests;

/// <summary>
/// The committed JPEG bytes this suite decodes: the two hand-assembled payloads inside
/// <c>spec/fixtures/PDF/image-jpeg-passthrough</c>, and the case corpus under
/// <c>spec/jpeg-cases/</c>.
/// </summary>
/// <remarks>
/// <b>Out of the committed files and never off a generator.</b> The same rule
/// <see cref="RasterParts"/> states for the three raster media parts: a decoder held to bytes a
/// generator in this repository produced would be held to nothing, because editing the generator
/// moves both sides at once. The fixture payloads were hand-assembled from ITU-T T.81 and read
/// back by Pillow; the corpus was produced once outside the tree by a named encoder at named
/// settings and its bytes are committed (<c>spec/jpeg-cases/README.md</c>).
/// </remarks>
internal static class JpegPayloads
{
    /// <summary>Where the case corpus lives, relative to the repository root.</summary>
    internal const string CaseDirectory = "spec/jpeg-cases";

    /// <summary>The emitter fixture whose <c>images[]</c> carries the two hand-assembled payloads.</summary>
    private const string JpegFixture = "PDF/image-jpeg-passthrough/input.ir.json";

    /// <summary>
    /// The 8 × 8 greyscale baseline JPEG of FS-07 §6 row 1 — one DC-only block, so every sample is
    /// the level shift alone.
    /// </summary>
    /// <returns>The payload's bytes.</returns>
    internal static byte[] DcOnlyGrey() => FixtureImage(0);

    /// <summary>
    /// The 8 × 8 four-component JPEG of FS-07 §6 row 2 — an Adobe <c>APP14</c> with
    /// <c>transform = 0</c> and four DC-only blocks.
    /// </summary>
    /// <returns>The payload's bytes.</returns>
    internal static byte[] DcOnlyCmyk() => FixtureImage(1);

    /// <summary>Reads one file of the case corpus.</summary>
    /// <param name="name">The file name, without a directory.</param>
    /// <returns>The committed bytes.</returns>
    internal static byte[] Case(string name) =>
        File.ReadAllBytes(Goldens.ResolveRepositoryPath(CaseDirectory + "/" + name));

    /// <summary>Every JPEG in the case corpus, in ordinal name order.</summary>
    /// <returns>The file names, without directories.</returns>
    internal static IReadOnlyList<string> CaseNames() =>
    [
        .. Directory
            .EnumerateFiles(Goldens.ResolveRepositoryPath(CaseDirectory), "*.jpg")
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>Reads one <c>images[]</c> entry out of the emitter fixture's display list.</summary>
    /// <param name="id">The image id, which is also its index (FS-08 §3 makes the ids dense).</param>
    /// <returns>The payload's bytes.</returns>
    private static byte[] FixtureImage(int id)
    {
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes(JpegFixture));
        IrImage image = document.Images.Single(candidate => candidate.Id == id);
        return image.Bytes;
    }
}
