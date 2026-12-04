using Rendlio.Ir;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// Locates <c>spec/fixtures/</c> and reads the emitter fixtures this front owns.
/// </summary>
/// <remarks>
/// <para>
/// <c>PNG/dpi-scaling</c> is FS-07's worked emitter fixture: a hand-authored <c>DocumentIr</c> in
/// the canonical form of FS-08 §6, with no workbook, because §10 rasterises from a display list and
/// never from a workbook or from the PDF (<c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.5). The input
/// side of it is pinned by <c>tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs</c>, which is all
/// that could be checked before this project held code; the pixel-dimension and refusal assertions
/// of FS-07 §Fixtures are here.
/// </para>
/// <para>
/// <c>PNG/pattern-naming</c> is FS-07 §10.4's, and is a display list for the same reason plus one
/// of its own: the page count the naming rule expands against comes out of the committed document
/// rather than being retyped here as a number that could drift away from it.
/// </para>
/// <para>
/// The root recogniser is the one <c>tools/gen-features</c>, <c>tests/Rendlio.Ir.Tests/Goldens.cs</c>
/// and <c>tests/Rendlio.Render.Pdf.Tests/SpecFixtures.cs</c> all use — the directory holding
/// <c>spec/features.yaml</c> — so a moved test binary or a different output tree finds the same
/// root or none at all.
/// </para>
/// </remarks>
internal static class SpecFixtures
{
    /// <summary>The fixture directory, under <c>spec/fixtures/</c>.</summary>
    internal const string DpiScaling = "PNG/dpi-scaling";

    /// <summary>The fixture FS-07 §10.4's row names, as the registry lists it.</summary>
    internal const string PatternNaming = "PNG/pattern-naming";

    /// <summary>FS-07 §4's row: the run whose per-glyph positions the shared placement resolves.</summary>
    internal const string TextPlacement = "PNG/text-placement";

    /// <summary>
    /// FS-07's row for the one display list both back-ends draw. This project owns the raster half
    /// of it; <c>tests/Rendlio.Render.Pdf.Tests/PdfRasterAgreementFixtureTests</c> owns the vector
    /// half, and the fixture's README is the table both of them transcribe.
    /// </summary>
    internal const string RasterAgreement = "PNG/pdf-raster-agreement";

    /// <summary>Its hand-authored display list (REG004's <c>input.ir.json</c> slot).</summary>
    internal const string RasterAgreementInput = RasterAgreement + "/input.ir.json";

    /// <summary>Its README, which states which of the row's assertions are live and which are gated.</summary>
    internal const string RasterAgreementReadme = RasterAgreement + "/README.md";

    /// <summary>Its input: the multi-page display list the naming rule is asserted over.</summary>
    internal const string PatternNamingInput = PatternNaming + "/input.ir.json";

    /// <summary>
    /// FS-07 §11's <c>Image</c> row: the two pages whose payloads a decode has to separate, pinned
    /// at three resolutions on both platforms.
    /// </summary>
    internal const string ImageResample = "PNG/image-resample";

    /// <summary>Its hand-authored display list, carrying the three payloads byte for byte.</summary>
    internal const string ImageResampleInput = ImageResample + "/input.ir.json";

    /// <summary>Its README, which is the oracle for every number this front's suite transcribes.</summary>
    internal const string ImageResampleReadme = ImageResample + "/README.md";

    /// <summary>
    /// FS-08 §5's z-order fixture, which FS-07 §6 names as the one already carrying an
    /// <c>image</c> op. Its golden is the input here: an IR fixture's input <em>is</em> an IR
    /// document (FS-08 OPEN-3), so there is no <c>input.ir.json</c> beside it.
    /// </summary>
    internal const string ZOrderStandard = "IR/zorder-standard/expected.ir.json";

    /// <summary>The fixture FS-07 §10.3's row names, as the registry lists it.</summary>
    internal const string DeterministicEncode = "PNG/deterministic-encode";

    /// <summary>Its input: the two pages §10.3's encode is pinned over.</summary>
    internal const string DeterministicEncodeInput = DeterministicEncode + "/input.ir.json";

    /// <summary>Its README, which is where OPEN-2's provisional answer is recorded.</summary>
    internal const string DeterministicEncodeReadme = DeterministicEncode + "/README.md";

    private static readonly string RepositoryRoot = LocateRepositoryRoot();

    private static readonly string FixturesRoot = Path.Combine(RepositoryRoot, "spec", "fixtures");

    /// <summary>Reads a fixture file exactly as committed.</summary>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>, forward-slashed.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] ReadAllBytes(string relativePath) =>
        File.ReadAllBytes(Path.Combine(FixturesRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>Reads a fixture file as text.</summary>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>, forward-slashed.</param>
    /// <returns>The file text.</returns>
    internal static string ReadText(string relativePath) =>
        System.Text.Encoding.UTF8.GetString(ReadAllBytes(relativePath));

    /// <summary>Resolves a path relative to the repository root.</summary>
    /// <param name="relativePath">Path under the repository root, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string RepositoryPath(string relativePath) =>
        Path.Combine(RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Reads a repository file as text.</summary>
    /// <param name="relativePath">Path under the repository root, forward-slashed.</param>
    /// <returns>The file text.</returns>
    internal static string ReadRepositoryText(string relativePath) =>
        File.ReadAllText(RepositoryPath(relativePath));

    /// <summary>The <c>PNG/dpi-scaling</c> input, read through the canonical reader.</summary>
    /// <returns>The parsed display list.</returns>
    internal static DocumentIr DpiScalingInput() =>
        IrJson.ReadUtf8(ReadAllBytes(DpiScaling + "/input.ir.json"));

    /// <summary>The <c>PNG/pattern-naming</c> document, read through the canonical reader.</summary>
    /// <returns>The parsed document.</returns>
    internal static DocumentIr PatternNamingDocument() => IrJson.ReadUtf8(ReadAllBytes(PatternNamingInput));

    /// <summary>The <c>PNG/deterministic-encode</c> document, read through the canonical reader.</summary>
    /// <returns>The parsed document.</returns>
    internal static DocumentIr DeterministicEncodeDocument() => IrJson.ReadUtf8(ReadAllBytes(DeterministicEncodeInput));

    /// <summary>The <c>PNG/text-placement</c> input, read through the canonical reader.</summary>
    /// <returns>The parsed display list.</returns>
    internal static DocumentIr TextPlacementInput() =>
        IrJson.ReadUtf8(ReadAllBytes(TextPlacement + "/input.ir.json"));

    /// <summary>The <c>PNG/pdf-raster-agreement</c> input, read through the canonical reader.</summary>
    /// <returns>The parsed display list.</returns>
    internal static DocumentIr RasterAgreementInputDocument() =>
        IrJson.ReadUtf8(ReadAllBytes(RasterAgreementInput));

    /// <summary>The <c>PNG/image-resample</c> input, read through the canonical reader.</summary>
    /// <returns>The parsed display list.</returns>
    internal static DocumentIr ImageResampleDocument() => IrJson.ReadUtf8(ReadAllBytes(ImageResampleInput));

    /// <summary>The <c>IR/zorder-standard</c> golden, read through the canonical reader.</summary>
    /// <returns>The parsed display list.</returns>
    internal static DocumentIr ZOrderStandardDocument() => IrJson.ReadUtf8(ReadAllBytes(ZOrderStandard));

    private static string LocateRepositoryRoot()
    {
        // The repository root is the directory holding spec/features.yaml — the same recogniser
        // tools/gen-features, tests/Rendlio.Ir.Tests/Goldens.cs and the PDF front's own SpecFixtures
        // use, so a moved test binary or a different output tree finds the same root or none at all.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "spec", "features.yaml")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "Could not locate the repository root: no spec/features.yaml above "
            + AppContext.BaseDirectory + ".");
    }
}
