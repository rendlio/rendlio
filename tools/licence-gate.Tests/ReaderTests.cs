using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// The two input readers. Between them they decide what "a dependency" means, so the shapes
/// NuGet actually emits — transitive entries, project references, multiple frameworks, a lock
/// file with no <c>resolved</c> — are pinned here rather than assumed.
/// </summary>
public sealed class ReaderTests
{
    [Fact]
    public void Every_dependency_type_except_project_counts_as_a_package()
    {
        IReadOnlyList<PackageUse> uses = ReadLock("""
            {
              "version": 2,
              "dependencies": {
                "net10.0": {
                  "Direct.Package":     { "type": "Direct", "requested": "[1.0.0, )", "resolved": "1.0.0" },
                  "Transitive.Package": { "type": "Transitive", "resolved": "2.0.0" },
                  "Central.Package":    { "type": "CentralTransitive", "requested": "[3.0.0, )", "resolved": "3.0.0" },
                  "rendlio.report":     { "type": "Project" }
                }
              }
            }
            """);

        uses.Select(use => use.Id).ShouldBe(["Direct.Package", "Transitive.Package", "Central.Package"]);
        uses.Select(use => use.Version).ShouldBe(["1.0.0", "2.0.0", "3.0.0"]);
        uses.ShouldAllBe(use => use.ProjectDirectory == "src/Rendlio.Ooxml");
    }

    [Fact]
    public void A_multi_targeted_project_contributes_one_row_per_framework()
    {
        IReadOnlyList<PackageUse> uses = ReadLock("""
            {
              "version": 2,
              "dependencies": {
                "net10.0": { "Contoso.Lib": { "type": "Direct", "resolved": "1.0.0" } },
                "net8.0":  { "Contoso.Lib": { "type": "Direct", "resolved": "1.0.0" } }
              }
            }
            """);

        uses.Select(use => use.TargetFramework).ShouldBe(["net10.0", "net8.0"]);
    }

    [Fact]
    public void A_lock_file_with_no_resolved_version_still_yields_the_package()
    {
        IReadOnlyList<PackageUse> uses = ReadLock("""
            { "version": 2, "dependencies": { "net10.0": { "Contoso.Lib": { "type": "Direct" } } } }
            """);

        uses[0].Version.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("{ \"dependencies\": {} }", "no 'version' field")]
    [InlineData("{ \"version\": 2 }", "no 'dependencies' object")]
    [InlineData("[]", "the document root is not an object")]
    public void A_lock_file_of_the_wrong_shape_reports_DEP001(string json, string detail)
    {
        var findings = new List<Finding>();

        LockFileReader.Read(json, "src/Rendlio.Ooxml", "src/Rendlio.Ooxml/packages.lock.json", findings);

        findings[0].Code.ShouldBe("DEP001");
        findings[0].Text.ShouldContain(detail);
    }

    [Fact]
    public void An_unsupported_lock_file_version_reports_DEP001()
    {
        var findings = new List<Finding>();

        LockFileReader.Read(
            """{ "version": 99, "dependencies": {} }""",
            "src/Rendlio.Ooxml",
            "src/Rendlio.Ooxml/packages.lock.json",
            findings);

        findings[0].Text.ShouldContain("lock file version 99 is unsupported");
    }

    [Fact]
    public void Package_version_pins_are_read_from_the_props_file()
    {
        var findings = new List<Finding>();

        IReadOnlyList<PinnedPackage> pins = PinReader.Read(
            """
            <Project>
              <ItemGroup Label="Engine">
                <!-- MIT -->
                <PackageVersion Include="SkiaSharp" Version="3.119.0" />
                <PackageVersion Include="PdfPig" Version="0.1.15" />
              </ItemGroup>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
              </PropertyGroup>
            </Project>
            """,
            findings);

        findings.ShouldBeEmpty();
        pins.ShouldBe([new PinnedPackage("SkiaSharp", "3.119.0"), new PinnedPackage("PdfPig", "0.1.15")]);
    }

    [Fact]
    public void A_malformed_props_file_reports_DEP001()
    {
        var findings = new List<Finding>();

        PinReader.Read("<Project><ItemGroup>", findings);

        findings[0].Code.ShouldBe("DEP001");
        findings[0].File.ShouldBe("Directory.Packages.props");
    }

    [Fact]
    public void The_lock_file_walk_skips_build_output()
    {
        using var repo = TestRepo.Create();
        repo.Write("src/Rendlio.Ooxml/packages.lock.json", Empty);
        repo.Write("src/Rendlio.Ooxml/obj/packages.lock.json", Empty);
        repo.Write("src/Rendlio.Ooxml/bin/Release/packages.lock.json", Empty);
        repo.Write("artifacts/packages.lock.json", Empty);

        RepoScanner.FindLockFiles(repo.Root).ShouldBe(["src/Rendlio.Ooxml/packages.lock.json"]);
    }

    [Fact]
    public void A_repo_with_no_lock_file_at_all_is_reported_rather_than_passing_vacuously()
    {
        using var repo = TestRepo.Create();

        RepoScanner.Result result = RepoScanner.Scan(repo.Root);

        result.Unreadable.ShouldBeTrue();
        result.Findings[0].Code.ShouldBe("DEP001");
        result.Findings[0].Text.ShouldContain("the gate would be vacuous");
    }

    [Fact]
    public void A_missing_pins_file_is_reported_rather_than_silently_yielding_no_pins()
    {
        // Fail-open on this input would be invisible: the gate would report clean having never
        // seen the pin surface at all.
        using var repo = TestRepo.Create();
        repo.Write("src/Rendlio.Ooxml/packages.lock.json", Empty);

        RepoScanner.Result result = RepoScanner.Scan(repo.Root);

        result.Findings.ShouldContain(finding =>
            finding.Code == "DEP001" && finding.File == "Directory.Packages.props");
    }

    [Fact]
    public void An_unreadable_input_exits_2_rather_than_reporting_a_verdict()
    {
        // A verdict computed from lock files the gate only half-read is worse than no verdict, so
        // an input it could not parse stops the run before either verb evaluates anything.
        using var repo = TestRepo.Create();
        repo.Write(Message.PolicyRelativePath, EmptyPolicy);
        repo.Write(Message.PinsRelativePath, "<Project />");
        repo.Write("src/Rendlio.Ooxml/packages.lock.json", """{ "version": 2 }""");

        ToolRun check = repo.Run("check");
        ToolRun selfTest = repo.Run("self-test");

        check.ExitCode.ShouldBe(2);
        check.Findings[0].ShouldStartWith("DEP001:");
        check.Stdout.ShouldBe("licence-gate: 1 error(s) — an input could not be read, so no verdict was reached\n");
        selfTest.ExitCode.ShouldBe(2, "a partial graph must not let the self-test report green either");
    }

    private const string Empty = """{ "version": 2, "dependencies": { "net10.0": {} } }""";

    private const string EmptyPolicy = """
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
          "packagedNatives": [],
          "packages": []
        }
        """;

    private static IReadOnlyList<PackageUse> ReadLock(string json)
    {
        var findings = new List<Finding>();
        IReadOnlyList<PackageUse> uses = LockFileReader.Read(
            json,
            "src/Rendlio.Ooxml",
            "src/Rendlio.Ooxml/packages.lock.json",
            findings);

        findings.ShouldBeEmpty();
        return uses;
    }
}
