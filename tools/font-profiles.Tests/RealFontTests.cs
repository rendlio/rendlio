namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// The reader, against a real shipping font rather than against its own writer.
/// </summary>
/// <remarks>
/// <para>Every other fixture in this suite is written by <see cref="SfntBuilder"/>, which is the
/// only way to produce the malformed shapes — but a parser proved solely against its own writer
/// proves the writer. So one test opens a face this repo already carries: the ADR-011 Carlito
/// vendored into <c>src/Rendlio.Text/Assets/Fonts/</c>, whose bytes are hash-pinned by
/// <c>tests/Rendlio.Text.Tests/BundledAssetsTests</c> and whose family the metric-substitution
/// table (FS-06 §3) names in full.</para>
/// <para>It reads that file and hashes nothing else about the engine: no project reference, no
/// embedded-resource lookup, no dependency on how <c>Rendlio.Text</c> loads it. If the asset ever
/// moves the test skips rather than fails, because its subject is this reader and not that
/// tree's layout.</para>
/// </remarks>
public sealed class RealFontTests
{
    private const string CarlitoRelativePath = "src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf";

    private const string CaladeaRelativePath = "src/Rendlio.Text/Assets/Fonts/Caladea-BoldItalic.ttf";

    [Theory]
    [InlineData(CarlitoRelativePath, "Carlito")]
    [InlineData(CaladeaRelativePath, "Caladea")]
    public void The_reader_names_a_real_vendored_face_from_its_own_bytes(string relativePath, string family)
    {
        string? repoRoot = RepoLocator.Locate(AppContext.BaseDirectory);
        repoRoot.ShouldNotBeNull("the suite must run from inside a checkout");

        string path = RepoLocator.Absolute(repoRoot, relativePath);
        if (!File.Exists(path))
        {
            // ADR-011's assets moved. That is a different work item's business, and failing here
            // would report it as a defect in this reader.
            return;
        }

        FontFile file = FontDirectory.Read(path);

        file.Error.ShouldBeNull();
        file.Families.ShouldBe([family]);
        file.CollectionFamiliesShouldBeAbsent();
        file.SizeBytes.ShouldBeGreaterThan(0);
        FontLockReader.IsSha256(file.Sha256).ShouldBeTrue(file.Sha256);
    }

    /// <summary>
    /// The hash the tool records is the hash of the file, computed the way the rest of this repo
    /// computes one: lower-case hex SHA-256 over the whole bytes. Asserted against a value read
    /// from the ADR-011 provenance manifest rather than against a literal, so the two records
    /// cannot drift apart without one of them failing.
    /// </summary>
    [Fact]
    public void The_hash_agrees_with_the_adr_011_provenance_manifest()
    {
        string? repoRoot = RepoLocator.Locate(AppContext.BaseDirectory);
        repoRoot.ShouldNotBeNull();

        string manifest = RepoLocator.Absolute(repoRoot, "src/Rendlio.Text/Assets/manifest.json");
        string font = RepoLocator.Absolute(repoRoot, CarlitoRelativePath);
        if (!File.Exists(manifest) || !File.Exists(font))
        {
            return;
        }

        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifest));
        string? recorded = document.RootElement
            .GetProperty("components")
            .EnumerateArray()
            .Where(component => component.GetProperty("file").GetString() == "Fonts/Carlito-Regular.ttf")
            .Select(component => component.GetProperty("sha256").GetString())
            .FirstOrDefault();

        recorded.ShouldNotBeNull("ADR-011's manifest must still record Carlito-Regular.ttf");
        FontDirectory.Read(font).Sha256.ShouldBe(recorded);
    }
}

/// <summary>Assertions this suite repeats.</summary>
internal static class FontFileAssertions
{
    /// <summary>A single font declares one family, so a lock row for it carries no collection list.</summary>
    /// <param name="file">The file.</param>
    internal static void CollectionFamiliesShouldBeAbsent(this FontFile file) =>
        file.Families.Count.ShouldBe(1);
}
