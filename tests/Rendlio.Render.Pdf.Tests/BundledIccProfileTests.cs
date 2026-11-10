using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The vendored half of FS-07 §7 row 3: that the bytes in the assembly are the bytes
/// <c>Assets/manifest.json</c> claims, and that the claim and the record agree in both directions.
/// </summary>
/// <remarks>
/// <para>
/// This is the arrangement <c>tests/Rendlio.Text.Tests/BundledAssetsTests.cs</c> uses for the FS-06
/// §2 faces and the one <c>tools/licence-gate/README.md</c> §9 deliberately leaves to the owning
/// project: "the gate never hashes anything … re-deriving a hash here would give one claim two
/// sources". So the gate checks that the component is declared, licensed and in the bill of
/// materials, and this file checks that the declaration describes the bytes.
/// </para>
/// <para>
/// Both directions matter and for different reasons. Re-vendoring the profile without moving its
/// row would leave the SBOM stating a hash of bytes nobody ships; adding a row without the file
/// would put a component in the SBOM that does not exist; and an <c>EmbeddedResource</c> item
/// dropped from the csproj is the failure mode ADR-011 names as the one this project class has
/// that a compile cannot catch.
/// </para>
/// </remarks>
public sealed class BundledIccProfileTests
{
    /// <summary>The three resources the csproj embeds, and the only ones this assembly should have.</summary>
    private static readonly string[] ExpectedResources =
    [
        BundledIccProfile.ManifestResourceName,
        BundledIccProfile.ProfileResourceName,
        BundledIccProfile.LicenceResourceName,
    ];

    [Fact]
    public void Every_manifest_row_matches_the_resource_it_names()
    {
        Assembly assembly = typeof(BundledIccProfile).Assembly;

        foreach (JsonElement row in Rows())
        {
            string resource = Text(row, "resource");
            byte[] bytes = ReadResource(assembly, resource);

            Assert.Equal(row.GetProperty("sizeBytes").GetInt64(), bytes.LongLength);
            Assert.Equal(Text(row, "sha256"), Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
        }
    }

    [Fact]
    public void The_assembly_embeds_exactly_the_resources_the_manifest_names()
    {
        // Both directions, plus the resource-name constants BundledIccProfile states. A csproj that
        // dropped an EmbeddedResource item, a manifest row added without its file, and a fourth
        // asset embedded without a row are three different edits and all three land here.
        string[] embedded = [.. typeof(BundledIccProfile).Assembly.GetManifestResourceNames().Order(StringComparer.Ordinal)];
        string[] declared = [.. Rows().Select(row => Text(row, "resource")).Append(BundledIccProfile.ManifestResourceName).Order(StringComparer.Ordinal)];

        Assert.Equal(declared, embedded);
        Assert.Equal([.. ExpectedResources.Order(StringComparer.Ordinal)], embedded);
    }

    [Fact]
    public void The_embedded_profile_is_the_file_committed_under_src()
    {
        // The embedded copy and the working-tree copy are the same file to MSBuild and two
        // different things to a reader of this repository: a `git checkout` that mangled the .icc
        // would change what ships and nothing else in the tree would notice, because every other
        // assertion here reads the embedded copy.
        Assert.Equal(
            SpecFixtures.ReadRepositoryBytes(SpecFixtures.BundledIccProfilePath),
            BundledIccProfile.Bytes.ToArray());
    }

    [Fact]
    public void The_bundled_profile_is_the_v2_sRGB_profile_the_manifest_records()
    {
        // The header facts, read out of the manifest's own columns rather than restated, so the
        // record and the bytes cannot drift apart in the one direction a hash does not cover:
        // swapping in a *different* profile and updating the hash to match.
        JsonElement profile = Rows().Single(row => Text(row, "kind") == "iccProfile");
        IccProfileHeader header = BundledIccProfile.Header;

        Assert.Equal(Text(profile, "iccVersion"), header.VersionText);
        Assert.Equal(Text(profile, "deviceClass"), header.DeviceClass);
        Assert.Equal(Text(profile, "colourSpace"), header.DataColourSpace);
        Assert.Equal(profile.GetProperty("sizeBytes").GetInt64(), header.DeclaredSize);

        // And the two absolute facts ADR-016 turns on: ICC v2, so the profile is legal in every
        // part of ISO 19005 rather than only the ones that took ICC v4; and RGB, which is what
        // makes FS-07 §5's DeviceRGB operands the thing this profile characterises.
        Assert.Equal("2.1.0", header.VersionText);
        Assert.Equal("RGB ", header.DataColourSpace);
        Assert.Equal(3, header.ComponentCount);
    }

    [Fact]
    public void Every_manifest_row_is_licensed_CC0_1_0()
    {
        // FS-00 §5's allow-list admits CC0-1.0, and this is the component the widening was argued
        // for (ADR-016; FS-18 §7 rule 4c's vendored list is the other one claiming it). The
        // dependency policy's own entry is asserted by tools/licence-gate.Tests. This is the
        // manifest side of DEP011: the SBOM carries the row's licence, so a row that said anything
        // else would put an unchecked attestation into the artifact.
        Assert.NotEmpty(Rows());

        foreach (JsonElement row in Rows())
        {
            Assert.Equal("CC0-1.0", Text(row, "licence"));
            Assert.Equal("Licenses/CompactIccProfiles-CC0.txt", Text(row, "licenceFile"));
        }
    }

    [Fact]
    public void The_bundled_licence_text_is_the_CC0_1_0_dedication()
    {
        // A public-domain dedication is the one licence class where getting the wrong text is
        // invisible at run time: nothing depends on its contents, so only an assertion says the
        // file that ships beside the profile is the licence the ADR verified.
        string text = BundledIccProfile.ReadLicenceText();

        Assert.StartsWith("CC0 1.0 Universal", text, StringComparison.Ordinal);
        Assert.Contains("Statement of Purpose", text, StringComparison.Ordinal);
        Assert.Contains("permanently relinquish those rights", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_licence_text_ships_beside_the_assembly()
    {
        // The csproj embeds the CC0 text *and* copies it to `licenses/` in the build output, and
        // argues for the second: a distribution whose `licenses/` directory enumerates some of its
        // third-party components and not others is worse than one that enumerates all of them.
        // Every other assertion in this file reads the embedded copy, so that
        // `None`/`CopyToOutputDirectory` item is the one part of the block an MSBuild edit can drop
        // in silence — the profile would still be embedded, the output intent would still carry it,
        // and only the record of the terms would have gone missing. Same assertion and same failure
        // mode as `Rendlio.Text.Tests.BundledAssetsTests.The_licence_texts_ship_beside_the_assembly`
        // for FS-06 §2's OFL texts, which is what puts the `licenses/` directory there at all;
        // CC0 1.0 attaches no notice obligation, so here it is the enumeration argument rather than
        // a licence condition being discharged.
        string fileName = Path.GetFileName(LicencePath);
        string shipped = Path.Combine(AppContext.BaseDirectory, "licenses", fileName);

        Assert.True(
            File.Exists(shipped),
            $"'licenses/{fileName}' is not in the build output at '{shipped}'. Rendlio.Render.Pdf's "
                + "csproj copies it there for every project that references it (ADR-016).");

        // And byte for byte the committed file the manifest hashes, so a reader of the shipped copy
        // is reading the text ADR-016 verified rather than a re-encoded or line-ending-rewritten one.
        Assert.Equal(SpecFixtures.ReadRepositoryBytes(LicencePath), File.ReadAllBytes(shipped));
    }

    [Fact]
    public void The_ADR_records_the_upstream_pin_the_manifest_carries()
    {
        // FS-00 §5 puts the licence check in an ADR, and tools/licence-gate reads the `evidence`
        // string as opaque — so nothing else asserts that the document actually states the pin the
        // manifest was built from. Without this, re-vendoring at a new commit could update every
        // hash in the manifest and leave the ADR describing bytes the repo no longer has.
        string adr = SpecFixtures.ReadRepositoryText(SpecFixtures.BundledIccAdrPath);

        foreach (JsonElement row in Rows())
        {
            Assert.Contains(Text(row, "upstreamCommit"), adr, StringComparison.Ordinal);
            Assert.Contains(Text(row, "sha256"), adr, StringComparison.Ordinal);
            Assert.Contains(Text(row, "upstreamBlobSha1"), adr, StringComparison.Ordinal);
            Assert.Contains(Text(row, "upstreamPath"), adr, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_manifest_and_the_licence_text_are_committed_with_LF_endings_and_no_BOM()
    {
        // Both are hash-pinned above, so a checkout that rewrote their line endings would redden
        // this suite over a diff nobody can see — the reason .gitattributes marks Assets/Licenses/**
        // as -text. The .icc is `binary` and needs no such check.
        foreach (string path in new[] { SpecFixtures.BundledIccManifestPath, LicencePath })
        {
            byte[] bytes = SpecFixtures.ReadRepositoryBytes(path);

            Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, path);
            Assert.DoesNotContain((byte)'\r', bytes);
        }

        // The manifest is authored here, so the repo's own final-newline rule applies to it.
        Assert.Equal((byte)'\n', SpecFixtures.ReadRepositoryBytes(SpecFixtures.BundledIccManifestPath)[^1]);

        // The licence text is NOT held to it, and that is the point rather than an exemption
        // granted for convenience: it is upstream's file byte for byte — its last three bytes are
        // `.0/`, the tail of the deed's URL, with no terminator — and the SHA-256 and the git blob
        // SHA-1 in its manifest row are what tie those bytes to upstream's history (ADR-016).
        // "Add a trailing newline" would break both hashes and cost the provenance, to satisfy a
        // rule about files this repository writes.
        Assert.EndsWith(".0/", BundledIccProfile.ReadLicenceText(), StringComparison.Ordinal);
    }

    /// <summary>The licence text as committed, beside the profile.</summary>
    private const string LicencePath =
        "src/Rendlio.Render.Pdf/Assets/Licenses/CompactIccProfiles-CC0.txt";

    /// <summary>The manifest's <c>components</c> rows, read from the embedded copy.</summary>
    /// <returns>The rows, in manifest order.</returns>
    private static JsonElement[] Rows()
    {
        using var document = JsonDocument.Parse(BundledIccProfile.ReadManifestJson());
        return [.. document.RootElement.GetProperty("components").EnumerateArray().Select(static row => row.Clone())];
    }

    private static string Text(JsonElement row, string name) => row.GetProperty(name).GetString()!;

    private static byte[] ReadResource(Assembly assembly, string resourceName)
    {
        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"No embedded resource '{resourceName}'.");

        byte[] buffer = new byte[stream.Length];
        stream.ReadExactly(buffer);
        return buffer;
    }
}
