using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// What the prebuilt native libraries inside NuGet packages are compiled from (README §12): the
/// schema of <c>packagedNatives</c>, the scanner over a package cache made here, and the committed
/// record over the packages this repository restored. The rules themselves are the scenarios of
/// <c>self-test</c>.
/// </summary>
public sealed class PackagedNativeTests
{
    private const string Part =
        """{ "name": "contoso", "licence": "MIT", "in": ["linux"], "probes": ["contoso text"] }""";

    [Theory]
    [InlineData("""{ "name": "a", "licence": "MIT", "in": ["linux"] }""", "missing or empty required field 'probes'")]
    [InlineData("""{ "name": "a", "licence": "MIT", "in": [], "evidence": "read" }""", "missing or empty required field 'probes'")]
    [InlineData("""{ "name": "a", "licence": "MIT", "probes": ["x"] }""", "missing or empty required field 'in'")]
    [InlineData("""{ "name": "a", "licence": "MIT", "in": ["linux-x64"], "probes": ["x"] }""", "'linux-x64' is not a platform family")]
    [InlineData("""{ "name": "a", "in": [], "probes": ["x"] }""", "missing or empty required field 'licence'")]
    public void A_part_that_claims_something_nobody_can_check_is_rejected(string part, string says) =>
        PolicyLoader.Parse(Json(part)).Findings.ShouldContain(finding =>
            finding.Text.Contains(says, StringComparison.Ordinal));

    [Fact]
    public void A_part_that_leaves_no_text_may_say_where_it_was_read_from() =>
        PolicyLoader.Parse(Json("""{ "name": "a", "licence": "MIT", "in": ["win"], "evidence": "its build files" }"""))
            .Policy.ShouldNotBeNull().PackagedNatives.ShouldHaveSingleItem().Parts.ShouldHaveSingleItem()
            .Evidence.ShouldBe("its build files");

    [Fact]
    public void A_missing_section_is_rejected() =>
        PolicyLoader.Parse(Json(Part).Replace("packagedNatives", "nativeThings", StringComparison.Ordinal))
            .Findings.ShouldContain(static finding =>
                finding.Text.Contains("missing or empty required field 'packagedNatives'", StringComparison.Ordinal));

    [Fact]
    public void The_scanner_reads_every_library_of_every_package_a_shipped_project_resolves()
    {
        using var cache = TestRepo.Create();
        cache.Write("contoso.native/1.0.0/runtimes/linux-musl-x64/native/libcontoso.so", "... contoso text ...");
        cache.Write("contoso.native/1.0.0/runtimes/win-x64/native/contoso.dll", "...");
        cache.Write("contoso.other/2.0.0/runtimes/osx/native/libother.dylib", "...");
        cache.Write("contoso.managed/3.0.0/lib/net10.0/Contoso.dll", "...");
        cache.Write("contoso.testonly/4.0.0/runtimes/linux-x64/native/libtest.so", "...");
        DependencyPolicy policy = PolicyLoader.Parse(Json(Part)).Policy.ShouldNotBeNull();
        var graph = new DependencyGraph(
            [
                Use("src/A", "Contoso.Native", "1.0.0"),
                Use("src/A", "Contoso.Other", "2.0.0"),
                Use("src/A", "Contoso.Managed", "3.0.0"),
                Use("tests/A", "Contoso.TestOnly", "4.0.0"),
            ],
            []);

        NativeInventory found = PackagedNativeScanner.Scan(cache.Root, policy, graph, NativeInventory.Empty);

        found.Packages.Select(static package => package.Id).ShouldBe(["Contoso.Native", "Contoso.Other"]);
        found.Images.Select(static image => $"{image.Family}: {image.Found.Count}").ShouldBe(["linux: 1", "win: 0"]);
        PolicyEvaluator.Evaluate(
                policy,
                DependencyGraph.Empty,
                new Dictionary<string, NuspecLicence>(StringComparer.Ordinal),
                requireNuspec: false,
                VendoredInventory.Empty,
                found)
            .ShouldHaveSingleItem().Text.ShouldStartWith(
                "DEP020: src/A/packages.lock.json: 'Contoso.Other' 2.0.0 brings a prebuilt native library");
    }

    [Fact]
    public void The_libraries_this_repository_ships_are_measured_and_hold_no_LGPL_code()
    {
        // The question RE-1127 asked. The gate's own run answers it on every build; this says that the
        // run looks at real files, all 30 of them, and that the part is recorded as absent from both.
        DependencyPolicy policy = PolicyLoader.Load(RepoRoot.Path).Policy.ShouldNotBeNull();
        NativeInventory found = PackagedNativeScanner.Scan(
            NuspecLicenceReader.PackagesRoot(),
            policy,
            RepoScanner.Scan(RepoRoot.Path).Graph,
            NativeInventory.Empty);

        found.Images.Count.ShouldBe(30);
        foreach (PackagedNative library in policy.PackagedNatives)
        {
            PackagedPart part = library.Parts.Single(static part => part.Name == "libmicrohttpd");
            part.In.ShouldBeEmpty();
            found.Images.Where(image => image.Library == library.Id)
                .ShouldAllBe(image => !part.Probes.Any(image.Found.Contains));
        }
    }

    private static PackageUse Use(string project, string id, string version) =>
        new(project, project + "/packages.lock.json", "net10.0", id, version);

    private static string Json(string part) => $$"""
        {
          "version": 1,
          "allowedLicences": ["MIT"],
          "bannedLicencePatterns": ["GPL-*"],
          "bannedPackagePatterns": ["iText*"],
          "ciOnlyTools": [
            { "id": "veraPDF", "patterns": ["*verapdf*"], "licence": "GPL-3.0-or-later", "evidence": "FS-00 §5: CI-only" }
          ],
          "vendoredAssets": [],
          "nativeComponents": [],
          "packagedNatives": [
            {
              "id": "libcontoso",
              "version": "1.0.0",
              "packages": ["Contoso.Native"],
              "parts": [{{part}}],
              "evidence": "acceptance fixture: not a real library"
            }
          ],
          "packages": []
        }
        """;
}
