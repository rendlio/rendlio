using System.Text.RegularExpressions;
using System.Xml.Linq;
using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// The wiring around the gate (FS-12 §15.3, §15.6). A gate nothing invokes, or one whose inputs
/// quietly stop covering the repo, reports clean forever — and nothing in the suite would notice.
/// These tests pin the three things that keep it honest: the CI steps that run it and produce the
/// SBOM, the pinned version of the SBOM tool, and the two repo-wide preconditions that make its
/// inputs complete (every project has a committed lock file; every pin uses the attribute the
/// reader looks at).
/// <para>
/// The workflow files are read as text on purpose. A YAML parser would be a new package reference
/// in the very project that polices package references, and would need its own ADR under
/// FS-00 §5; <c>tests/Rendlio.Cli.Tests/RepoBuildConfigurationTests</c> hand-parses
/// <c>rendlio.sln</c> for the same reason.
/// </para>
/// </summary>
public sealed class SupplyChainWiringTests
{
    private const string BuildWorkflow = ".github/workflows/build.yml";
    private const string ReleaseWorkflow = ".github/workflows/release.yml";

    /// <summary>Directories that hold no tracked source — the same set <see cref="RepoScanner"/> skips.</summary>
    private static readonly string[] SkippedDirectories =
        ["bin", "obj", ".git", ".vs", "artifacts", "node_modules"];

    [Fact]
    public void Build_ci_runs_both_gate_verbs_before_the_build()
    {
        string workflow = Read(BuildWorkflow);

        workflow.ShouldContain(
            "dotnet run --project tools/licence-gate -c Release -- check --require-nuspec",
            customMessage: "the gate is only non-vacuous with --require-nuspec: without it, a run "
                + "that cross-checked nothing reports clean");
        workflow.ShouldContain("dotnet run --project tools/licence-gate -c Release -- self-test");

        // Before the build, so a banned dependency fails in seconds rather than after a full
        // Release build and test run.
        int gate = workflow.IndexOf("tools/licence-gate", StringComparison.Ordinal);
        int build = workflow.IndexOf("dotnet build rendlio.sln", StringComparison.Ordinal);
        gate.ShouldBeGreaterThan(-1);
        build.ShouldBeGreaterThan(-1);
        gate.ShouldBeLessThan(build);
    }

    [Fact]
    public void Build_ci_emits_a_cyclonedx_sbom_and_uploads_it_as_an_artifact()
    {
        string workflow = Read(BuildWorkflow);

        // release.yml already produced one per release; there is no M1 release, so ordinary builds
        // were producing no SBOM at all (FS-12 §15.3).
        workflow.ShouldContain("dotnet-CycloneDX rendlio.sln");
        workflow.ShouldContain("--output artifacts/sbom");
        workflow.ShouldContain("--output-format Json");

        string upload = StepBody(workflow, "Upload SBOM");
        upload.ShouldContain("uses: actions/upload-artifact@");
        upload.ShouldContain("path: artifacts/sbom");
        upload.ShouldContain(
            "if-no-files-found: error",
            customMessage: "a silently empty artifact is worse than a failed step — it reads as "
                + "evidence that an SBOM was produced");
    }

    [Fact]
    public void Every_cyclonedx_install_is_pinned_and_the_two_workflows_agree_on_the_version()
    {
        string[] versions =
        [
            .. new[] { BuildWorkflow, ReleaseWorkflow }
                .SelectMany(path => Regex
                    .Matches(Read(path), @"dotnet tool install --global CycloneDX --version (\S+)")
                    .Select(match => match.Groups[1].Value)),
        ];

        // Two SBOM generators at different versions would describe the same graph differently, and
        // the release artefact is the one a consumer audits.
        versions.Length.ShouldBe(2, "build.yml and release.yml should each install CycloneDX once");
        versions.Distinct(StringComparer.Ordinal).Count().ShouldBe(1, string.Join(" vs ", versions));
    }

    [Theory]
    [InlineData(BuildWorkflow)]
    [InlineData(ReleaseWorkflow)]
    public void The_supply_chain_workflows_install_no_unpinned_dotnet_tool(string path)
    {
        // An unpinned `dotnet tool install` in a supply-chain step runs whatever was published
        // last — the exact hole the licence gate exists to close, one layer up. release.yml is the
        // proof it is not theoretical: its unpinned install silently rotted onto a CycloneDX major
        // that rejects the flags it passed.
        //
        // Scoped to the two workflows this gate runs in. fuzz-nightly.yml has the same pattern
        // (`dotnet tool install --global SharpFuzz.CommandLine`, no --version) and IS now a live
        // harness — RE-54 landed it — so the original "its harness does not exist yet" is no
        // longer the reason. It is scheduled and `if:`-gated rather than on the PR path, so it is
        // tracked as a separate tier-2 item (WI 01c0f1c7) instead of widening this WI.
        string[] unpinned =
        [
            .. Read(path)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line =>
                    line.StartsWith("dotnet tool install", StringComparison.Ordinal)
                    && !line.Contains("--version", StringComparison.Ordinal)),
        ];

        unpinned.ShouldBeEmpty();
    }

    [Fact]
    public void Build_ci_stays_on_one_linux_runner()
    {
        // The private-repo minutes budget (build.yml header) forbids a second leg; a Windows leg
        // bills at 2x. Anything needing another OS belongs in a nightly workflow.
        string[] runners =
        [
            .. Read(BuildWorkflow)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("runs-on:", StringComparison.Ordinal)),
        ];

        runners.ShouldBe(["runs-on: ubuntu-latest"]);
    }

    [Fact]
    public void Every_project_has_a_committed_lock_file_so_the_gate_sees_the_whole_repo()
    {
        // RestorePackagesWithLockFile is repo-wide (Directory.Build.props), so a project without a
        // lock file is not a project with no dependencies — it is a project whose dependencies the
        // gate cannot see. That project's packages would never be licence-checked.
        string[] withoutLockFile =
        [
            .. ProjectFiles()
                .Where(project => !File.Exists(
                    Path.Combine(Path.GetDirectoryName(project)!, "packages.lock.json")))
                .Select(Relative)
                .Order(StringComparer.Ordinal),
        ];

        withoutLockFile.ShouldBeEmpty();
    }

    [Fact]
    public void The_lock_file_walk_finds_exactly_the_committed_lock_files()
    {
        // The other half: a walk that missed a lock file would leave that project's graph
        // unpoliced just as effectively as a missing file.
        string[] onDisk =
        [
            .. ProjectFiles()
                .Select(project => Path.Combine(Path.GetDirectoryName(project)!, "packages.lock.json"))
                .Where(File.Exists)
                .Select(Relative)
                .Order(StringComparer.Ordinal),
        ];

        onDisk.ShouldNotBeEmpty();
        RepoScanner.FindLockFiles(RepoRoot.Path).ShouldBe(onDisk);
    }

    [Fact]
    public void Every_package_version_pin_uses_the_attribute_the_gate_reads()
    {
        // PinReader only reads `Include`. A pin written as `Update` or `Remove` is a legal MSBuild
        // form that would be invisible to the gate, so the assumption is asserted rather than left
        // implicit — and the reader is cross-checked against an independent parse of the same file.
        var pins = XDocument.Load(Absolute(Message.PinsRelativePath));
        XElement[] elements =
        [
            .. pins.Descendants().Where(element =>
                string.Equals(element.Name.LocalName, "PackageVersion", StringComparison.Ordinal)),
        ];

        elements.ShouldNotBeEmpty();
        elements
            .Where(element => element.Attribute("Include") is null)
            .Select(element => element.ToString())
            .ShouldBeEmpty();

        var findings = new List<Finding>();
        IReadOnlyList<PinnedPackage> read = PinReader.Read(
            File.ReadAllText(Absolute(Message.PinsRelativePath)),
            findings);

        findings.ShouldBeEmpty();
        read.Select(pin => pin.Id).Order(StringComparer.Ordinal)
            .ShouldBe(elements
                .Select(element => element.Attribute("Include")!.Value)
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_repo_has_exactly_one_pins_file()
    {
        // The gate reads the root Directory.Packages.props and only that one. A nested props file
        // would add pins it never sees.
        Walk(RepoRoot.Path, "Directory.Packages.props")
            .Select(Relative)
            .ShouldBe(["Directory.Packages.props"]);
    }

    [Fact]
    public void The_gate_takes_no_package_dependencies_of_its_own()
    {
        // ADR-007's central claim: a tool that polices the dependency graph must not widen it.
        var project = XDocument.Load(Absolute("tools/licence-gate/licence-gate.csproj"));

        project.Descendants()
            .Where(element =>
                string.Equals(element.Name.LocalName, "PackageReference", StringComparison.Ordinal))
            .ShouldBeEmpty();

        var findings = new List<Finding>();
        LockFileReader.Read(
            File.ReadAllText(Absolute("tools/licence-gate/packages.lock.json")),
            "tools/licence-gate",
            "tools/licence-gate/packages.lock.json",
            findings).ShouldBeEmpty();
        findings.ShouldBeEmpty();
    }

    [Fact]
    public void No_shipping_project_references_the_gate()
    {
        // The gate is CI-only tooling. A reference from src/ would drag it into the product and
        // put a filesystem-walking tool behind the RENDLIO001-005 determinism analyzers it does
        // not run under.
        string[] offenders =
        [
            .. ProjectFiles()
                .Where(project => Relative(project).StartsWith("src/", StringComparison.Ordinal))
                .Where(project => File.ReadAllText(project)
                    .Contains("licence-gate", StringComparison.OrdinalIgnoreCase))
                .Select(Relative),
        ];

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Two_runs_of_the_gate_produce_identical_output()
    {
        // Determinism is a product feature (FS-00 §3 R4) and it is what makes a CI log diffable.
        ToolRun first = TestRepo.RunRaw(["check", "--repo-root", RepoRoot.Path]);
        ToolRun second = TestRepo.RunRaw(["check", "--repo-root", RepoRoot.Path]);

        second.ExitCode.ShouldBe(first.ExitCode);
        second.Stdout.ShouldBe(first.Stdout);
        second.Stderr.ShouldBe(first.Stderr);
    }

    /// <summary>The body of one named workflow step, up to the next step at the same indent.</summary>
    private static string StepBody(string workflow, string stepName)
    {
        string[] lines = workflow.Split('\n');
        int start = Array.FindIndex(
            lines,
            line => line.TrimStart().StartsWith("- name: " + stepName, StringComparison.Ordinal));
        start.ShouldBeGreaterThan(-1, $"no step named '{stepName}' in the workflow");

        int end = Array.FindIndex(
            lines,
            start + 1,
            line => line.TrimStart().StartsWith("- name:", StringComparison.Ordinal));
        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    /// <summary>Every tracked <c>*.csproj</c>, build output excluded.</summary>
    private static List<string> ProjectFiles() => Walk(RepoRoot.Path, "*.csproj");

    private static List<string> Walk(string directory, string pattern)
    {
        var found = new List<string>(Directory.EnumerateFiles(directory, pattern));
        foreach (string child in Directory.EnumerateDirectories(directory))
        {
            if (!SkippedDirectories.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
            {
                found.AddRange(Walk(child, pattern));
            }
        }

        return found;
    }

    private static string Absolute(string relativePath) =>
        Path.Combine(RepoRoot.Path, relativePath.Replace('/', Path.DirectorySeparatorChar));

    private static string Relative(string absolutePath) =>
        Path.GetRelativePath(RepoRoot.Path, absolutePath).Replace(Path.DirectorySeparatorChar, '/');

    private static string Read(string relativePath) =>
        File.ReadAllText(Absolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);
}
