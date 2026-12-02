namespace Rendlio.Ir.Tests;

/// <summary>
/// The golden-file oracle for <c>spec/fixtures/IR/*</c> (FS-00 §11, FS-08 "Fixtures"). The goldens
/// are authored from FS-08 §6, not captured from this code: if the serializer drifts, these tests
/// fail rather than the goldens silently changing.
/// </summary>
public class IrGoldenFixtureTests
{
    [Fact]
    public void RoundtripMinimal_SerializesToItsGolden()
    {
        byte[] golden = Goldens.ReadAllBytes("IR/roundtrip-minimal/expected.ir.json");

        byte[] actual = IrJson.WriteUtf8(IrFixtures.RoundtripMinimal());

        Goldens.AssertBytesEqual(golden, actual, "IR/roundtrip-minimal");
    }

    [Fact]
    public void ZOrderStandard_SerializesToItsGolden()
    {
        byte[] golden = Goldens.ReadAllBytes("IR/zorder-standard/expected.ir.json");

        byte[] actual = IrJson.WriteUtf8(IrFixtures.ZOrderStandard());

        Goldens.AssertBytesEqual(golden, actual, "IR/zorder-standard");
    }

    [Theory]
    [InlineData("IR/roundtrip-minimal/expected.ir.json")]
    [InlineData("IR/zorder-standard/expected.ir.json")]
    public void Golden_IsItsOwnCanonicalForm(string fixturePath)
    {
        byte[] golden = Goldens.ReadAllBytes(fixturePath);

        byte[] rewritten = IrJson.WriteUtf8(IrJson.ReadUtf8(golden));

        Goldens.AssertBytesEqual(golden, rewritten, fixturePath);
    }

    [Theory]
    [InlineData("IR/roundtrip-minimal/expected.ir.json")]
    [InlineData("IR/zorder-standard/expected.ir.json")]
    public void Golden_PassesValidation(string fixturePath)
    {
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes(fixturePath));

        IrValidationResult result = IrValidator.Validate(document);

        Assert.True(result.IsValid, string.Join('\n', result.Errors));
    }

    [Theory]
    [InlineData("IR/roundtrip-minimal/expected.ir.json")]
    [InlineData("IR/zorder-standard/expected.ir.json")]
    [InlineData("IR/roundtrip-minimal/input.noncanonical.ir.json")]
    public void Fixture_IsCommittedWithLfEndingsAndNoBom(string fixturePath)
    {
        byte[] bytes = Goldens.ReadAllBytes(fixturePath);

        Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.DoesNotContain<byte>((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);
    }

    [Fact]
    public void ZOrderStandard_OpOrderFollowsTheZOrderContract()
    {
        // FS-08 §5, layer by layer: background, gridlines, cell fills, CF, borders, content text
        // and CF icon, then layer 7's drawing frames in the drawing part's document order — here a
        // clipped image followed by a chart — and the footer.
        string[] expected =
        [
            IrOpNames.FillRect,   // 1. page background
            IrOpNames.Line,       // 2. printed gridlines
            IrOpNames.Line,
            IrOpNames.FillRect,   // 3. cell fills, row-major
            IrOpNames.FillRect,
            IrOpNames.FillRect,   // 4. CF data bar
            IrOpNames.Line,       // 5. borders
            IrOpNames.Line,
            IrOpNames.Text,       // 6. cell content, then the CF icon
            IrOpNames.FillPath,
            IrOpNames.Save,       // 7. drawing frames, in document order
            IrOpNames.ClipRect,
            IrOpNames.Image,
            IrOpNames.Restore,
            IrOpNames.StrokePath,
            IrOpNames.Text,       // 8. headers/footers
        ];

        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes("IR/zorder-standard/expected.ir.json"));

        Assert.Equal(expected, document.Pages[0].Ops.Select(op => op.Op));
    }

    [Fact]
    public void ZOrderStandard_CoversEveryOpOfTheTable()
    {
        string[] table =
        [
            IrOpNames.Save,
            IrOpNames.Restore,
            IrOpNames.ClipRect,
            IrOpNames.FillRect,
            IrOpNames.Line,
            IrOpNames.FillPath,
            IrOpNames.StrokePath,
            IrOpNames.Text,
            IrOpNames.Image,
        ];

        DocumentIr document = IrFixtures.ZOrderStandard();
        HashSet<string> used = [.. document.Pages[0].Ops.Select(op => op.Op)];

        Assert.Equal(table.Order(StringComparer.Ordinal), used.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ZOrderStandard_ImageBytesAreTheCommittedPixels()
    {
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes("IR/zorder-standard/expected.ir.json"));

        IrImage image = document.Images[0];

        Assert.Equal("png", image.Codec);
        Assert.Equal(Convert.FromBase64String(IrFixtures.OnePixelPngBase64), image.Bytes);
        Assert.Equal(IrFixtures.OnePixelPngSha256, Sha256Hex(image.Bytes));
        Assert.Equal(image.Sha256, Sha256Hex(image.Bytes));
    }

    [Fact]
    public void FeatureRegistry_NamesBothIrFixtures_AndEachOneExists()
    {
        // Definition of done ties the feature entry to real fixture directories, and the CI
        // registry gate that would enforce it (tools/gen-features --check) does not ship until
        // PR-2. Until then this is the only thing standing between a renamed fixture directory
        // and a registry entry that quietly points nowhere.
        string[] registry = File.ReadAllLines(Goldens.ResolveRepositoryPath("spec/features.yaml"));
        string entry = Array.Find(
            registry,
            line => line.Contains("id: F-PDF-ir-emit,", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("spec/features.yaml has no F-PDF-ir-emit entry.");

        Assert.Contains("fs: FS-08", entry, StringComparison.Ordinal);

        string[] claimed = ["IR/roundtrip-minimal", "IR/zorder-standard"];
        foreach (string fixture in claimed)
        {
            Assert.Contains(fixture, entry, StringComparison.Ordinal);
            Assert.True(
                File.Exists(Goldens.Resolve(fixture + "/expected.ir.json")),
                fixture + " is claimed by F-PDF-ir-emit but has no expected.ir.json.");
            Assert.True(
                File.Exists(Goldens.Resolve(fixture + "/README.md")),
                fixture + " is claimed by F-PDF-ir-emit but has no README.md (FS-00 §11).");
        }
    }

    private static string Sha256Hex(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
}
