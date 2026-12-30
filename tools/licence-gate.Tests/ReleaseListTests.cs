using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// The list of components of a release (README §10): <c>sbom-merge --package</c> over a tool package
/// made here. The list names what is in the package and nothing else, and says so when the two cannot
/// be brought together.
/// </summary>
public sealed class ReleaseListTests
{
    private const string Bom = "dist/rendlio.sbom.json";
    private const string Package = "dist/tool.nupkg";
    private const string Shim = "crates/contoso-shim";
    private const string Embedded = "src/Contoso/Assets/embedded.txt";
    private const string Beside = "src/Contoso/Assets/beside.txt";
    private const string TestOnly = "spec/contoso/testdata.txt";
    private const string Copy = "spec/contoso/copy.txt";
    private const string Library = "tools/net10.0/any/runtimes/linux-x64/native/libcontoso_shim.so";

    /// <summary>The bytes this test assembly embeds as <c>release-list-asset.txt</c>.</summary>
    private const string EmbeddedText = "embedded in the licence gate's test assembly\n";

    [Fact]
    public void The_list_names_what_is_in_the_package_and_nothing_else()
    {
        using TestRepo repo = Tree();

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom, "--package", Package);

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldStartWith(
            $"licence-gate: left out what {Package} does not contain: 1 package(s), 2 file(s), 1 crate(s)\n");
        References(repo).ShouldBe(
            [
                "pkg:nuget/Contoso.Used@1.0.0",
                "vendored-asset:" + Beside,
                "vendored-asset:" + Embedded,
                "native-component:contoso-shim",
                "native-rust-std:contoso-shim",
                "native-crate:contoso-shim/linked/1.0.0",
                "packaged-native:libcontoso/gcc",
                "packaged-native:libcontoso/own terms",
            ],
            ignoreOrder: true);

        // The graph beside the components may not point at what was taken out.
        JsonElement graph = Read(repo).GetProperty("dependencies").EnumerateArray().ShouldHaveSingleItem();
        graph.GetProperty("ref").GetString().ShouldBe("pkg:nuget/Contoso.Used@1.0.0");
        graph.GetProperty("dependsOn").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public void Without_a_package_the_list_covers_everything_the_repository_declares()
    {
        using TestRepo repo = Tree();

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        References(repo).Length.ShouldBe(12);
    }

    [Fact]
    public void A_licence_SPDX_has_no_id_for_is_a_name_and_one_with_an_exception_is_an_expression()
    {
        using TestRepo repo = Tree();
        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        Component(repo, "packaged-native:libcontoso/gcc").GetProperty("licenses")[0]
            .GetProperty("expression").GetString().ShouldBe("GPL-3.0-or-later WITH GCC-exception-3.1");
        Component(repo, "packaged-native:libcontoso/own terms").GetProperty("licenses")[0]
            .GetProperty("license").GetProperty("name").GetString().ShouldBe("LicenseRef-Contoso");
    }

    [Fact]
    public void What_only_one_download_carries_is_said_of_that_download()
    {
        using TestRepo repo = Tree();
        repo.Write("run/linux-x64.json", """
            { "runtimeOptions": { "includedFrameworks": [{ "name": "Microsoft.NETCore.App", "version": "10.0.16" }] } }
            """);
        repo.Write("run/image.txt", $"{Hash("library")}  ./runtimes/linux-x64/native/libcontoso_shim.so\n");
        repo.Write("run/dotnet.txt", """
            Microsoft.AspNetCore.App 10.0.18 [/usr/share/dotnet/shared/Microsoft.AspNetCore.App]
            Microsoft.NETCore.App 10.0.17 [/usr/share/dotnet/shared/Microsoft.NETCore.App]
            """);

        ToolRun run = repo.Run(
            [.. WithImage(Base), "--self-contained", "linux-x64=run/linux-x64.json"]);

        run.ExitCode.ShouldBe(0, run.Stderr);
        JsonElement archive = Component(repo, "self-contained-runtime:linux-x64");
        archive.GetProperty("purl").GetString()
            .ShouldBe("pkg:nuget/Microsoft.NETCore.App.Runtime.linux-x64@10.0.16");
        archive.GetProperty("description").GetString()
            .ShouldBe("the .NET runtime inside the self-contained archive for linux-x64");

        // The image brings its own .NET, and its version is not the archives'.
        Component(repo, "container-image:Microsoft.NETCore.App").GetProperty("purl").GetString()
            .ShouldBe("pkg:nuget/Microsoft.NETCore.App.Runtime.linux-x64@10.0.17");
        Component(repo, "container-image:Microsoft.AspNetCore.App").GetProperty("version").GetString()
            .ShouldBe("10.0.18");
        JsonElement below = Component(repo, "container-image:base");
        below.GetProperty("name").GetString().ShouldBe("registry.invalid:5000/contoso/base");
        below.GetProperty("version").GetString().ShouldBe("1.0");
        below.GetProperty("hashes")[0].GetProperty("content").GetString().ShouldBe(Digest);
        below.GetProperty("purl").GetString().ShouldBe(
            $"pkg:oci/base@sha256%3A{Digest}?repository_url=registry.invalid:5000/contoso/base&tag=1.0");
        InImage(repo).ShouldBe("linux-x64");

        repo.Write("run/image.txt", $"{Hash("something else")}  ./rendlio\n");
        repo.Run(WithImage(Base)).ExitCode.ShouldBe(0);
        InImage(repo).ShouldBeNull();
    }

    [Fact]
    public void A_second_merge_of_a_release_writes_the_same_bytes_and_forgets_what_it_is_not_given()
    {
        using TestRepo repo = Tree();
        repo.Write("run/linux-x64.json", """
            { "runtimeOptions": { "includedFrameworks": [{ "name": "Microsoft.NETCore.App", "version": "10.0.16" }] } }
            """);
        repo.Write("run/image.txt", $"{Hash("library")}  ./runtimes/linux-x64/native/libcontoso_shim.so\n");
        repo.Write("run/dotnet.txt", "Microsoft.NETCore.App 10.0.17 [/usr/share/dotnet/shared/Microsoft.NETCore.App]\n");
        string[] whole = [.. WithImage(Base), "--self-contained", "linux-x64=run/linux-x64.json"];

        repo.Run(whole).ExitCode.ShouldBe(0);
        byte[] first = File.ReadAllBytes(repo.Absolute(Bom));
        repo.Run(whole).ExitCode.ShouldBe(0);

        File.ReadAllBytes(repo.Absolute(Bom)).ShouldBe(first);
        References(repo).Length.ShouldBe(11, "eight parts of the package, one runtime, one .NET and one base image");

        // Without the archive and the image, nothing of theirs may stay behind from the run before.
        repo.Run("sbom-merge", "--sbom", Bom, "--package", Package).ExitCode.ShouldBe(0);
        References(repo).Length.ShouldBe(8);
        InImage(repo).ShouldBeNull();
    }

    [Fact]
    public void A_runtime_configuration_that_brings_no_runtime_is_DEP001_and_exit_2()
    {
        // The configuration of an ordinary build has the same name one folder up, and says which .NET the
        // program ASKS for. A list made from it would give the archives a version they do not have.
        using TestRepo repo = Tree();
        byte[] before = File.ReadAllBytes(repo.Absolute(Bom));
        repo.Write("run/asks.json", """
            { "runtimeOptions": { "framework": { "name": "Microsoft.NETCore.App", "version": "10.0.0" } } }
            """);

        ToolRun run = repo.Run(
            "sbom-merge", "--sbom", Bom, "--package", Package, "--self-contained", "linux-x64=run/asks.json");

        run.ExitCode.ShouldBe(2);
        run.Findings.ShouldHaveSingleItem().ShouldContain("is not of a self-contained publish");
        File.ReadAllBytes(repo.Absolute(Bom)).ShouldBe(before);
    }

    [Theory]
    [InlineData("", "Microsoft.NETCore.App 10.0.17 [/x]", Base, "names no file")]
    [InlineData("rendlio", "", Base, "names no Microsoft.NETCore.App")]
    [InlineData("rendlio", "Microsoft.NETCore.App 10.0.17 [/x]", "", "not a name with a tag and a digest")]
    [InlineData("rendlio", "Microsoft.NETCore.App 10.0.17 [/x]", "contoso/base:1.0", "not a name with a tag and a digest")]
    public void An_image_that_answered_nothing_is_DEP001_and_exit_2(
        string file,
        string runtimes,
        string reference,
        string says)
    {
        using TestRepo repo = Tree();
        repo.Write("run/image.txt", file.Length == 0 ? "" : $"{Hash(file)}  ./{file}\n");
        repo.Write("run/dotnet.txt", runtimes);

        ToolRun run = repo.Run(WithImage(reference));

        run.ExitCode.ShouldBe(2);
        run.Findings.ShouldHaveSingleItem().ShouldContain(says);
    }

    [Theory]
    [InlineData("package", "carries files of 'contoso.unlisted/3.0.0', which the list does not name")]
    [InlineData("asset", $"'{Beside}' lies under src/ and is nowhere in {Package}")]
    [InlineData("library", $"{Package} has no 'contoso-shim' library for linux-x64")]
    [InlineData("crate", "crate 'elsewhere/1.0.0' is marked as not linked")]
    public void Where_the_list_and_the_package_disagree_nothing_is_written(string what, string says)
    {
        using TestRepo repo = Tree(what);
        byte[] before = File.ReadAllBytes(repo.Absolute(Bom));

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom, "--package", Package);

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith($"DEP019: {Bom}: ");
        run.Findings[0].ShouldContain(says);
        File.ReadAllBytes(repo.Absolute(Bom)).ShouldBe(before);
    }

    [Fact]
    public void A_package_that_cannot_be_read_is_DEP001_and_exit_2()
    {
        using TestRepo repo = Tree();
        repo.Write(Package, "not a package");

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom, "--package", Package);

        run.ExitCode.ShouldBe(2);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith($"DEP001: cannot read {Package}:");
    }

    [Theory]
    [InlineData("check", "--package", "a.nupkg")]
    [InlineData("sbom-merge", "--sbom", "a.json", "--image-files", "a.txt")]
    [InlineData("sbom-merge", "--sbom", "a.json", "--package", "a.nupkg", "--image-files", "a.txt")]
    [InlineData("sbom-merge", "--sbom", "a.json", "--package", "a.nupkg", "--self-contained", "linux-x64")]
    public void The_release_options_are_refused_where_they_mean_nothing(params string[] arguments)
    {
        ToolRun run = TestRepo.RunRaw([.. arguments, "--repo-root", RepoRoot.Path]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldStartWith("usage: ");
    }

    // ---- Fixtures ----

    private const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Base = "registry.invalid:5000/contoso/base:1.0@sha256:" + Digest;

    private static string[] WithImage(string reference) =>
    [
        "sbom-merge", "--sbom", Bom, "--package", Package,
        "--image-files", "run/image.txt", "--image-runtimes", "run/dotnet.txt", "--image-base", reference,
    ];

    /// <summary>
    /// A repository that resolves two packages, vendors four files and builds one library of two crates,
    /// and a tool package that holds one package, two of the files and the library with one crate.
    /// </summary>
    /// <param name="wrong">Which one thing the two disagree about, or null.</param>
    private static TestRepo Tree(string? wrong = null)
    {
        var repo = TestRepo.WithPolicy(Policy);
        repo.Write(Message.PinsRelativePath, "<Project />");
        repo.Write("src/Contoso/packages.lock.json", """{ "version": 2, "dependencies": { "net10.0": {} } }""");
        repo.Write(Shim + "/Cargo.lock", """
            version = 4

            [[package]]
            name = "elsewhere"
            version = "1.0.0"
            source = "registry+https://example.invalid/index"

            [[package]]
            name = "linked"
            version = "1.0.0"
            source = "registry+https://example.invalid/index"
            """);
        repo.Write(Shim + "/licences.json", """
            [
              { "name": "elsewhere", "version": "1.0.0", "license": "MIT" },
              { "name": "linked", "version": "1.0.0", "license": "MIT" }
            ]
            """);
        repo.Write(Embedded, EmbeddedText);
        repo.Write(Beside, "beside");
        repo.Write(TestOnly, "test data");
        repo.Write(Copy, "beside");
        repo.Write("src/Contoso/Assets/manifest.json", Manifest(("embedded.txt", EmbeddedText), ("beside.txt", "beside")));
        repo.Write("spec/contoso/manifest.json", Manifest(("testdata.txt", "test data"), ("copy.txt", "beside")));
        repo.Write(Bom, """
            {
              "bomFormat": "CycloneDX",
              "specVersion": "1.6",
              "components": [
                { "type": "library", "bom-ref": "pkg:nuget/Contoso.Used@1.0.0", "name": "Contoso.Used" },
                { "type": "library", "bom-ref": "pkg:nuget/Contoso.Unused@2.0.0", "name": "Contoso.Unused" }
              ],
              "dependencies": [
                { "ref": "pkg:nuget/Contoso.Used@1.0.0", "dependsOn": ["pkg:nuget/Contoso.Unused@2.0.0"] },
                { "ref": "pkg:nuget/Contoso.Unused@2.0.0", "dependsOn": [] }
              ]
            }
            """);
        WritePackage(repo.Absolute(Package), wrong);
        return repo;
    }

    private static void WritePackage(string path, string? wrong)
    {
        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Create);
        Add(package, "tools/net10.0/any/Contoso.deps.json", Encoding.UTF8.GetBytes($$"""
            {
              "targets": { "net10.0": {
                "Contoso/1.0.0": { "runtime": { "Contoso.dll": {} } },
                "Contoso.Used/1.0.0": { "runtime": { "lib/net8.0/Contoso.Used.dll": {} } },
                "Contoso.Unused/2.0.0": { "dependencies": { "Contoso.Used": "1.0.0" } }
                {{(wrong == "package" ? """, "Contoso.Unlisted/3.0.0": { "native": { "a.so": {} } }""" : "")}}
              } },
              "libraries": {
                "Contoso/1.0.0": { "type": "project" },
                "Contoso.Used/1.0.0": { "type": "package" },
                "Contoso.Unused/2.0.0": { "type": "package" },
                "Contoso.Unlisted/3.0.0": { "type": "package" }
              }
            }
            """));
        Add(package, "tools/net10.0/any/Contoso.dll", File.ReadAllBytes(typeof(ReleaseListTests).Assembly.Location));
        if (wrong != "asset")
        {
            Add(package, "tools/net10.0/any/licenses/beside.txt", "beside"u8.ToArray());
        }

        if (wrong != "library")
        {
            Add(package, Library, Encoding.UTF8.GetBytes(
                wrong == "crate" ? "/registry/src/index/elsewhere-1.0.0/src/lib.rs" : "library"));
        }
    }

    private static void Add(ZipArchive package, string name, byte[] bytes)
    {
        using Stream entry = package.CreateEntry(name).Open();
        entry.Write(bytes);
    }

    private static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string Manifest(params (string File, string Text)[] files) =>
        JsonSerializer.Serialize(new
        {
            manifestVersion = 1,
            components = files.Select(static file => new
            {
                name = file.File is "embedded.txt" or "beside.txt" ? "Contoso" : "ContosoTests",
                version = "1.0",
                licence = "MIT",
                supplier = "Contoso",
                originator = "Contoso",
                copyright = "Copyright Contoso",
                upstreamUrl = "https://example.invalid/contoso",
                upstreamCommit = "0123456789abcdef0123456789abcdef01234567",
                upstreamPath = file.File,
                file = file.File,
                sha256 = Hash(file.Text),
            }),
        });

    private static string[] References(TestRepo repo) =>
    [
        .. Read(repo).GetProperty("components").EnumerateArray()
            .Select(static component => component.GetProperty("bom-ref").GetString()!),
    ];

    private static JsonElement Component(TestRepo repo, string reference) =>
        Read(repo).GetProperty("components").EnumerateArray()
            .Single(component => component.GetProperty("bom-ref").GetString() == reference);

    private static string? InImage(TestRepo repo) =>
        Component(repo, "native-component:contoso-shim").GetProperty("properties").EnumerateArray()
            .Where(static property => property.GetProperty("name").GetString() == "rendlio:native:containerImage")
            .Select(static property => property.GetProperty("value").GetString())
            .SingleOrDefault();

    private static JsonElement Read(TestRepo repo) =>
        JsonDocument.Parse(File.ReadAllBytes(repo.Absolute(Bom))).RootElement.Clone();

    private const string Policy = $$"""
        {
          "version": 1,
          "allowedLicences": ["MIT"],
          "bannedLicencePatterns": ["GPL-*"],
          "bannedPackagePatterns": ["iText*"],
          "ciOnlyTools": [
            { "id": "veraPDF", "patterns": ["*verapdf*"], "licence": "GPL-3.0-or-later", "evidence": "FS-00 §5: CI-only" }
          ],
          "vendoredAssets": [
            {
              "id": "Contoso", "licence": "MIT", "manifest": "src/Contoso/Assets/manifest.json",
              "paths": ["{{Beside}}", "{{Embedded}}"], "evidence": "acceptance fixture"
            },
            {
              "id": "ContosoTests", "licence": "MIT", "manifest": "spec/contoso/manifest.json",
              "paths": ["{{Copy}}", "{{TestOnly}}"], "evidence": "acceptance fixture"
            }
          ],
          "nativeComponents": [
            {
              "id": "contoso-shim", "licence": "MIT",
              "upstreamUrl": "https://example.invalid/shim", "upstreamTag": "v1", "upstreamCommit": "0123",
              "cargoLock": "{{Shim}}/Cargo.lock", "crateLicences": "{{Shim}}/licences.json", "rustVersion": "1.98.0",
              "rids": ["linux-x64"],
              "crates": [
                { "name": "elsewhere", "version": "1.0.0", "licence": "MIT", "linked": false },
                { "name": "linked", "version": "1.0.0", "licence": "MIT" }
              ],
              "evidence": "acceptance fixture"
            }
          ],
          "packagedNatives": [
            {
              "id": "libcontoso", "version": "1.0.0", "packages": ["Contoso.Used"],
              "parts": [
                { "name": "absent", "licence": "GPL-3.0-only", "in": [], "probes": ["x"] },
                {
                  "name": "gcc", "licence": "GPL-3.0-or-later WITH GCC-exception-3.1", "in": ["linux"],
                  "probes": ["y"], "offListReason": "acceptance fixture"
                },
                {
                  "name": "own terms", "licence": "LicenseRef-Contoso", "in": ["linux"],
                  "probes": ["z"], "offListReason": "acceptance fixture"
                }
              ],
              "evidence": "acceptance fixture"
            }
          ],
          "packages": []
        }
        """;
}
