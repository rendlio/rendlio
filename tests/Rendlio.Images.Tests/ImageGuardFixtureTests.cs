using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Ooxml;

namespace Rendlio.Images.Tests;

/// <summary>
/// The two FS-12 §11 fixture directories as artefacts: the committed bytes are what the generator
/// writes, the generated one declares its parameters, and both are what FS-12 §16's rows say they
/// are.
/// </summary>
/// <remarks>
/// A fixture nobody checks is a fixture that drifts. These assertions are about the
/// <em>directory</em> — its files, its bytes and its <c>gen.json</c> — and
/// <see cref="MediaNormalisationTests"/> is about what a reader does with them; the split is the
/// one <c>ImageFixtureTests</c> already draws for <c>IMG/</c>.
/// </remarks>
public sealed class ImageGuardFixtureTests
{
    /// <summary>The regeneration entry point, which writes nothing unless it is asked.</summary>
    /// <remarks>
    /// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Images.Tests --filter FullyQualifiedName~Rewrites</code>
    /// then review the diff and commit the bytes. Guarded by an opt-in for the reason
    /// <c>Rendlio.Ooxml.Tests.FixtureRegeneration</c> gives: a self-updating oracle proves nothing.
    /// </remarks>
    [Fact]
    public void Rewrites_the_SEC_image_fixtures_only_when_asked()
    {
        foreach (string fixture in ImageGuardFixtures.All)
        {
            Directory.Exists(RepoPaths.Fixture(fixture))
                .ShouldBeTrue($"{fixture} has no directory in spec/fixtures/.");
        }

        if (!string.Equals(Environment.GetEnvironmentVariable("RENDLIO_WRITE_FIXTURES"), "1", StringComparison.Ordinal))
        {
            return;
        }

        // Only the committed kind is rewritten. A generated fixture's directory holds README.md +
        // gen.json and its input is produced at test run (FS-12 §Fixtures), so writing one here
        // would commit the hundreds of kilobytes that kind exists to keep out of the tree.
        foreach (string fixture in ImageGuardFixtures.CommittedFixtures)
        {
            File.WriteAllBytes(RepoPaths.FixtureInput(fixture), ImageGuardFixtures.Build(fixture));
        }
    }

    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in ImageGuardFixtures.CommittedFixtures)
        {
            File.ReadAllBytes(RepoPaths.FixtureInput(fixture))
                .ShouldBe(ImageGuardFixtures.Build(fixture), fixture);
        }
    }

    /// <summary>
    /// The generated fixture carries no <c>input.xlsx</c> and the committed one does — the two
    /// kinds <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.5 distinguishes, each with the file that
    /// fills its input slot.
    /// </summary>
    [Fact]
    public void Each_fixture_carries_the_files_its_kind_requires()
    {
        foreach (string fixture in ImageGuardFixtures.All)
        {
            string directory = RepoPaths.Fixture(fixture);
            File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue(fixture);

            bool committed = ImageGuardFixtures.CommittedFixtures.Contains(fixture, StringComparer.Ordinal);
            File.Exists(Path.Combine(directory, "input.xlsx")).ShouldBe(committed, fixture);
            File.Exists(Path.Combine(directory, "gen.json")).ShouldBe(!committed, fixture);
        }
    }

    /// <summary>
    /// <c>SEC/images-count</c>'s <c>gen.json</c> states the parameters this generator actually
    /// uses, so a reader who cannot open the workbook — there is none in the tree — still knows
    /// what it contains.
    /// </summary>
    [Fact]
    public void The_generated_fixture_declares_the_parameters_it_is_built_with()
    {
        using var document = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(RepoPaths.Fixture(ImageGuardFixtures.ImageCount), "gen.json")));
        JsonElement root = document.RootElement;

        root.GetProperty("generator").GetString().ShouldBe(typeof(ImageGuardFixtures).FullName);
        root.GetProperty("fixture").GetString().ShouldBe(ImageGuardFixtures.ImageCount);
        root.GetProperty("limit").GetString()
            .ShouldBe(ResourceLimitRegistry.For(LimitKind.ImagesPerSheet).EnvironmentVariable);
        root.GetProperty("warning").GetString().ShouldBe(SecurityWarnings.ImagesPerSheetExceeded);
        root.GetProperty("parameters").GetProperty("anchors").GetInt32()
            .ShouldBe(ImageGuardFixtures.CountAnchors);
        root.GetProperty("parameters").GetProperty("mediaParts").GetInt32().ShouldBe(1);
        root.GetProperty("expect").GetProperty("exitCode").GetInt32().ShouldBe(4);
    }

    /// <summary>
    /// Both workbooks really are hostile against the caps <em>as they stand</em>, rather than
    /// against numbers this suite wrote down: a default that moved would make the fixtures inert,
    /// and this is where that is noticed.
    /// </summary>
    [Fact]
    public void Both_fixtures_are_past_the_caps_they_are_aimed_at()
    {
        ((long)ImageGuardFixtures.BombEdge * ImageGuardFixtures.BombEdge)
            .ShouldBeGreaterThan(ResourceLimits.Defaults.MaxImagePixels);

        ImageGuardFixtures.CountAnchors.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxImagesPerSheet);
    }

    /// <summary>
    /// The 100 MP fixture's whole claim: its header says 144 MP and its bytes are two kilobytes.
    /// If that ever stopped being true the fixture would be measuring a decoder rather than a
    /// header read.
    /// </summary>
    [Fact]
    public void The_pixel_bomb_claims_144_megapixels_in_two_kilobytes()
    {
        byte[] png = ImageGuardFixtures.Png(ImageGuardFixtures.BombEdge, ImageGuardFixtures.BombEdge);

        ImageHeader.TryRead(png, out ImageHeader header).ShouldBeTrue();
        header.Codec.ShouldBe(ImageCodec.Png);
        header.Width.ShouldBe(ImageGuardFixtures.BombEdge);
        header.Height.ShouldBe(ImageGuardFixtures.BombEdge);

        png.Length.ShouldBeLessThan(200);

        // The workbook around it is nine stored entries of boilerplate, so the ceiling here is
        // about the package rather than about the payload: what matters is that it is kilobytes
        // and not the four hundred megabytes its header claims to describe.
        File.ReadAllBytes(RepoPaths.FixtureInput(ImageGuardFixtures.ImagePixels)).Length
            .ShouldBeLessThan(8_192);
    }

    /// <summary>
    /// The generated fixture is the size its README says it is, which is why it is generated:
    /// past <c>spec/fixtures/README.md</c>'s 200 KB ceiling for a committed input.
    /// </summary>
    [Fact]
    public void The_generated_fixture_is_past_the_committed_size_ceiling()
    {
        const int ceilingBytes = 200 * 1024;
        ImageGuardFixtures.Build(ImageGuardFixtures.ImageCount).Length.ShouldBeGreaterThan(ceilingBytes);
    }

    /// <summary>
    /// Both packages are packed <b>stored</b>, so their bytes are a function of the generator and
    /// not of the .NET runtime that ran it (<c>spec/fixtures/README.md</c>).
    /// </summary>
    [Theory]
    [InlineData(ImageGuardFixtures.ImagePixels)]
    [InlineData(ImageGuardFixtures.ImageCount)]
    public void Every_entry_is_stored(string fixture)
    {
        using var stream = new MemoryStream(ImageGuardFixtures.Build(fixture), writable: false);
        using var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read);

        foreach (System.IO.Compression.ZipArchiveEntry entry in archive.Entries)
        {
            entry.CompressedLength.ShouldBe(
                entry.Length,
                string.Create(CultureInfo.InvariantCulture, $"{fixture}: '{entry.FullName}' is deflated."));
        }
    }
}
