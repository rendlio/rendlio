using System.Text.RegularExpressions;
using System.Xml.Linq;
using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// The wiring around the gate (FS-12 §15.3, §15.6). A gate nothing invokes, or one whose inputs
/// quietly stop covering the repo, reports clean forever — and nothing in the suite would notice.
/// These tests pin the four things that keep it honest: the CI steps that run it and produce the
/// SBOM, the pinned version of the SBOM tool, the step that merges in the components the generator
/// cannot see, and the two repo-wide preconditions that make its inputs complete (every project has
/// a committed lock file; every pin uses the attribute the reader looks at).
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
    public void Every_restore_target_in_the_build_workflow_exists()
    {
        // The Restore step is the only place engine CI names a lane solution, and a path typo
        // there fails as a restore error rather than a gate finding — seconds to catch here,
        // a red main to catch on the runner.
        string[] targets = RestoreTargets();

        targets.ShouldNotBeEmpty(
            "the Restore step names nothing to restore, so the gate below it would run on an "
            + "empty NuGet cache and report DEP013 for the whole repo");

        targets
            .Where(target => !File.Exists(Absolute(target)))
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_restore_step_warms_every_project_whose_lock_file_the_gate_reads()
    {
        // --require-nuspec turns "this package is not in the local NuGet cache" into DEP013, and a
        // CI runner's cache starts empty. So the Restore step's solution list is what makes the
        // cross-check possible at all: a project whose lock file the gate reads, but whose
        // packages nothing restored, fails the gate on the runner however green it looks on a warm
        // developer machine. apps/** is deliberately outside rendlio.sln (its CI is apps-ci.yml),
        // so each lane solution needs a restore line of its own, and this is what notices when the
        // list stops keeping up with the tree.
        //
        // Overlap is not coverage: before ADR-010 the apps/apps.sln graph happened to be a subset
        // of rendlio.sln's, so omitting its line passed — by coincidence of the two graphs, not by
        // construction, and the first lane-only package would have ended it.
        var restored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string target in RestoreTargets())
        {
            foreach (string directory in RestoredProjectDirectories(target))
            {
                restored.Add(directory);
            }
        }

        string[] unwarmed =
        [
            .. RepoScanner.FindLockFiles(RepoRoot.Path)
                .Select(ProjectDirectoryOf)
                .Where(directory => !restored.Contains(directory))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        unwarmed.ShouldBeEmpty(
            "the licence gate reads these projects' lock files, but nothing in build.yml's "
            + "Restore step restores them — on a cold runner every package they name is DEP013. "
            + "Add a `dotnet restore <their solution>` line to that step.");
    }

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
    public void The_FS_clause_that_specifies_the_sweep_names_exactly_the_extensions_it_covers()
    {
        // FS-12 §15.6 is the clause FS-00 §5 points at ("See FS-12 §15.6 and ADR-007"), and its
        // extension list was pure prose: none of the files that cite §15.6 — Program.cs,
        // LockFileReader.cs, DependencyPolicy.cs, UsageTests, this class — read it, so it could
        // quietly stop describing the sweep. It did: the list still said `*.ttf`/`*.otf`/`*.ttc`
        // for the whole commit in which ADR-016 added `.icc`/`.icm` for FS-07 §7 row 3's bundled
        // sRGB profile, and CONTRIBUTING.md rule 1 makes the FS text the requirement.
        //
        // Sorted on both sides, so reordering the prose does not red while an addition or a
        // removal on either side does. The clause's other mention of `.icc`/`.icm` is deliberately
        // written without the `*` glob: it is a historical statement about ADR-016 that stays true
        // whatever the current list is, so it is not part of what this pins.
        string item = SupplyChainItemSix();

        string[] named =
        [
            .. Regex.Matches(item, @"`\*(\.[a-z]+)`")
                .Select(match => match.Groups[1].Value)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
        string[] covered = [.. VendoredAssetScanner.VendorableExtensions.Order(StringComparer.Ordinal)];

        named.ShouldNotBeEmpty(
            "FS-12 §15.6 names no `*.ext` at all, so the DEP015 sweep it specifies is undocumented");
        named.ShouldBe(
            covered,
            "FS-12 §15.6's extension list and VendoredAssetScanner.VendorableExtensions disagree. "
            + "Whichever of the two moved, the other is now wrong — and a vendored binary the "
            + "sweep does not recognise is a component that can ship with no licence, no evidence "
            + "and no ADR while every gate stays green.");
    }

    [Fact]
    public void The_FS_clause_that_specifies_the_gate_names_the_PdfPig_scope_the_policy_enforces()
    {
        // The other enforced list in §15.6's assertion pair, and the one that had no pin. The
        // extension list above got one when it went stale; this went stale the same way and
        // nothing said so: the clause read "`tests/Rendlio.Harness`'s graph" for the whole commit
        // in which ADR-012's amendment widened the policy to the pdfium closure (RE-624), green on
        // both configurations and on Ubuntu. Narrower by four directories rather than by wording —
        // the other four are not reachable from that one in any direction "graph" carries — so it
        // documented a containment nothing held, and CONTRIBUTING.md rule 1 makes the FS text the
        // requirement.
        //
        // The prose names the FAMILY, never its members: RealRepositoryTests asserts the
        // `projects` list whole and ordinally, and a second transcription would be a second thing
        // to go stale. So what is pinned here is that the family the prose names and the family the
        // gate enforces are the same one — the stem has to be the listed directories' own common
        // prefix, neither narrower (the defect) nor wider (a `tests/*` that admits everything and
        // asserts nothing) — and that it carries the glob while the list names more than one
        // directory, because a bare directory name reads as exactly one.
        string half = PdfPigHalfOfTheGateClause();

        string[] scopes =
        [
            .. Regex.Matches(half, @"`(tests/[A-Za-z0-9.*/-]+)`")
                .Select(match => match.Groups[1].Value)
                .Distinct(StringComparer.Ordinal),
        ];

        scopes.Length.ShouldBe(
            1,
            "FS-12 §15.6's PdfPig assertion should name exactly one `tests/…` scope — the family "
            + "the gate holds the package to. It names: "
            + (scopes.Length == 0 ? "(none)" : string.Join(", ", scopes)));

        IReadOnlyList<string> projects = Policy().Find("PdfPig").ShouldNotBeNull().Projects;
        projects.ShouldNotBeEmpty(
            "the PdfPig policy row restricts the package to no project at all, so there is no "
            + "scope for the FS clause to be describing");

        string stem = scopes[0].TrimEnd('*');
        stem.ShouldBe(
            CommonPrefix(projects),
            "FS-12 §15.6's PdfPig scope and spec/dependency-policy.json's `projects` list for it "
            + "describe different families. Whichever of the two moved, the clause is now either "
            + "narrower than the gate enforces — documenting a containment nothing holds — or "
            + "wider, which asserts nothing. The FS text is the requirement, so reword the clause "
            + "to name the family the policy list forms; do not enumerate its members here.");

        if (projects.Count > 1)
        {
            scopes[0].EndsWith('*').ShouldBeTrue(
                "the policy lists more than one directory but FS-12 §15.6 names a bare one. That "
                + "is the exact shape this clause went stale in: one directory's graph does not "
                + "contain its siblings'.");
        }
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

    [Theory]
    [InlineData(BuildWorkflow, "dotnet-CycloneDX rendlio.sln")]
    [InlineData(ReleaseWorkflow, "dotnet-CycloneDX src/Rendlio.Cli/Rendlio.Cli.csproj --recursive")]
    public void Both_sbom_steps_merge_the_vendored_components_and_assert_they_landed(
        string path,
        string generator)
    {
        // The generator enumerates the NuGet graph, so a font embedded as an EmbeddedResource
        // appears in nothing it writes — ~3 MB of shipped third-party binary in no bill of
        // materials at all (ADR-011). Two things have to be true of each step and neither is
        // visible to the gate itself: that it runs the merge, and that it FAILS when the merge
        // produced nothing. A dropped merge step otherwise uploads a BOM that reads as complete.
        //
        // release.yml gets it as well as build.yml, and it matters most there: a release BOM
        // describes what ships, and these ten files do. That is also why the release reads the
        // shipped project and build.yml the whole solution.
        string step = StepBody(Read(path), "Generate CycloneDX SBOM");

        int generate = step.IndexOf(generator, StringComparison.Ordinal);
        int merge = step.IndexOf("sbom-merge --sbom", StringComparison.Ordinal);
        generate.ShouldBeGreaterThan(-1);
        merge.ShouldBeGreaterThan(
            generate,
            "the merge has to run AFTER the generator, or it splices into a file that is about to "
            + "be overwritten");

        step.ShouldContain(
            "jq -e '[.components[] | select((.\"bom-ref\" // \"\") | startswith(\"vendored-asset:\"))] | length > 0'",
            customMessage: "without this assertion a merge step that silently stopped adding "
                + "components would upload a BOM missing the half no other tool can see");
    }

    [Fact]
    public void The_release_sbom_is_merged_before_it_is_checksummed_and_signed()
    {
        // The step above pins that release.yml merges; this pins WHERE. Checksums runs
        // `sha256sum *` over artifacts/dist — the SBOM included — and cosign then signs every file
        // in that directory, SHA256SUMS.txt among them. So a merge that happened after either one
        // would publish a signed digest of the generator's intermediate next to the merged
        // document it no longer describes: a signature that does not match its artifact, on the
        // one file a consumer reads to learn what shipped. Nothing downstream would say so —
        // `jq -e` in the SBOM step passes either way, because the merge did run — and the step
        // comment claims this ordering without anything checking it. Reading the order is the only
        // way to catch it, so that is what this does.
        string[] steps = StepNames(Read(ReleaseWorkflow));

        int sbom = Array.IndexOf(steps, "Generate CycloneDX SBOM");
        int checksums = Array.IndexOf(steps, "Checksums");
        int sign = Array.IndexOf(steps, "Sign artifacts (cosign, keyless OIDC)");

        sbom.ShouldBeGreaterThan(-1, "release.yml has no SBOM step, so the release ships no bill of materials");
        checksums.ShouldBeGreaterThan(-1, $"no Checksums step in release.yml — steps are: {string.Join(", ", steps)}");
        sign.ShouldBeGreaterThan(-1, $"no cosign step in release.yml — steps are: {string.Join(", ", steps)}");

        sbom.ShouldBeLessThan(
            checksums,
            "the SBOM (and the vendored components merged into it) must exist in final form before "
            + "SHA256SUMS.txt is computed, or the published checksum is of a file nobody ships");
        checksums.ShouldBeLessThan(
            sign,
            "SHA256SUMS.txt has to exist before cosign walks artifacts/dist, or the checksum file "
            + "is the one artifact in the release that carries no signature");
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

    [Fact]
    public void No_workflow_installs_an_unpinned_dotnet_tool()
    {
        // An unpinned `dotnet tool install` runs whatever was published last — the exact hole the
        // licence gate exists to close, one layer up. release.yml is the proof it is not
        // theoretical: its unpinned install silently rotted onto a CycloneDX major that rejects the
        // flags it passed. Every workflow is read, and not a list of them, so that the next one is
        // held to the rule without anybody remembering it.
        string[] installs =
        [
            .. Directory.EnumerateFiles(Path.Combine(RepoRoot.Path, ".github", "workflows"), "*.yml")
                .SelectMany(static path => File.ReadAllLines(path)
                    .Where(static line => line.Contains("dotnet tool install", StringComparison.Ordinal)
                        && !line.TrimStart().StartsWith('#'))
                    .Select(line => Path.GetFileName(path) + ": " + line.Trim())),
        ];

        installs.Length.ShouldBeGreaterThanOrEqualTo(4, "the workflows install four tools; reading none proves nothing");
        installs.Where(static line => !line.Contains("--version ", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void The_tool_that_instruments_for_the_attack_test_is_the_version_of_its_package()
    {
        // The tool writes calls into the assemblies that the package answers, so the two are one version.
        string pinned = Regex.Match(
            Read("Directory.Packages.props"), "Include=\"SharpFuzz\" Version=\"([^\"]+)\"").Groups[1].Value;

        pinned.ShouldNotBeEmpty();
        Read(".github/workflows/fuzz-nightly.yml")
            .ShouldContain($"dotnet tool install --global SharpFuzz.CommandLine --version {pinned}\n");
    }

    [Fact]
    public void The_Rust_release_the_policy_names_is_the_one_the_libraries_are_built_with()
    {
        // The list of components names the Rust standard library, which no lock file does.
        string version = Policy().NativeComponents.ShouldHaveSingleItem().RustVersion;

        foreach (string path in new[] { BuildWorkflow, ReleaseWorkflow })
        {
            Regex.Matches(Read(path), @"rustup toolchain install (\S+)")
                .Select(static match => match.Groups[1].Value)
                .ShouldBe([version], path);
        }
    }

    [Fact]
    public void Build_ci_stays_on_linux_runners()
    {
        // The private-repo minutes budget (build.yml header) forbids a leg on another OS: a Windows
        // leg bills at 2x and a macOS one at 10x, so anything needing another OS belongs in a
        // nightly or a tag-only workflow.
        //
        // The OS is the rule; the COUNT is not, and used to be asserted only because there was one
        // job. RE-1182 added a second ubuntu leg — `native-shim` builds the Rust crate and
        // `build-test` consumes its artefact, which cannot be one job because an artefact has to
        // cross a job boundary to be downloadable — so this reads every declaration and holds each
        // to ubuntu rather than counting them. A Windows or macOS leg still fails here, which is
        // what the budget argument above is actually about.
        string[] runners =
        [
            .. Read(BuildWorkflow)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("runs-on:", StringComparison.Ordinal)),
        ];

        // Self-check: a renamed key would make the assertion below vacuously true.
        runners.ShouldNotBeEmpty();
        runners.ShouldAllBe(runner => runner == "runs-on: ubuntu-latest");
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

    /// <summary>
    /// FS-12 §15 item 6 — the clause FS-00 §5 points at ("See FS-12 §15.6 and ADR-007") — from its
    /// marker to the end of the section.
    /// </summary>
    private static string SupplyChainItemSix()
    {
        string fs12 = Read("docs/FS/FS-12-security-hostile-files.md");
        int section = fs12.IndexOf("## 15. Supply chain", StringComparison.Ordinal);
        section.ShouldBeGreaterThan(-1, "FS-12 has no '## 15. Supply chain' section");

        int clause = fs12.IndexOf("6. **Licence policy gate.**", section, StringComparison.Ordinal);
        clause.ShouldBeGreaterThan(-1, "FS-12 §15 has no item 6 — the clause that specifies this gate");

        int next = fs12.IndexOf("\n## ", clause, StringComparison.Ordinal);
        return next < 0 ? fs12[clause..] : fs12[clause..next];
    }

    /// <summary>
    /// The PdfPig side of item 6's assertion pair: from the hinge that announces the pair as
    /// executed rather than described, up to where the veraPDF side begins. Read as a half rather
    /// than whole, because the provenance sentence that follows the pair names two family members
    /// in passing — prose about how the scope moved, not a statement of what it is.
    /// </summary>
    private static string PdfPigHalfOfTheGateClause()
    {
        const string Hinge = "as graph assertions rather than describing them:";

        string item = SupplyChainItemSix();
        int hinge = item.IndexOf(Hinge, StringComparison.Ordinal);
        hinge.ShouldBeGreaterThan(
            -1,
            $"FS-12 §15.6 no longer says '{Hinge}', which is where it states the two exceptions it "
            + "executes. If the clause was reworded, re-point this test at the new wording — the "
            + "PdfPig scope it states is enforced, and has to keep agreeing with the policy.");

        int veraPdf = item.IndexOf("veraPDF", hinge, StringComparison.Ordinal);
        veraPdf.ShouldBeGreaterThan(
            -1,
            "FS-12 §15.6 states no veraPDF assertion after the PdfPig one, so the pair this reads "
            + "is not the pair the section documents");

        return item[hinge..veraPdf];
    }

    /// <summary>The longest character-wise common prefix of <paramref name="values"/>.</summary>
    private static string CommonPrefix(IReadOnlyList<string> values)
    {
        string prefix = values[0];
        foreach (string value in values)
        {
            int shared = 0;
            while (shared < prefix.Length && shared < value.Length && prefix[shared] == value[shared])
            {
                shared++;
            }

            prefix = prefix[..shared];
        }

        return prefix;
    }

    private static DependencyPolicy Policy() =>
        PolicyLoader.Load(RepoRoot.Path).Policy.ShouldNotBeNull();
    /// <summary>The workflow's step names, in file order.</summary>
    private static string[] StepNames(string workflow) =>
    [
        .. workflow
            .Split('\n')
            .Select(static line => line.TrimStart())
            .Where(static line => line.StartsWith("- name: ", StringComparison.Ordinal))
            .Select(static line => line["- name: ".Length..].Trim()),
    ];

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

    /// <summary>The targets of every <c>dotnet restore</c> line in the workflow's Restore step.</summary>
    private static string[] RestoreTargets() =>
    [
        .. Regex
            .Matches(StepBody(Read(BuildWorkflow), "Restore"), @"dotnet restore (\S+)")
            .Select(match => match.Groups[1].Value),
    ];

    /// <summary>
    /// Repo-relative directories of every project one <c>dotnet restore &lt;target&gt;</c> warms:
    /// the solution's own members plus their project-reference closure, which restore walks too —
    /// so a project that is only reachable through a <c>ProjectReference</c> counts as covered.
    /// </summary>
    private static IEnumerable<string> RestoredProjectDirectories(string target)
    {
        var pending = new Stack<string>(SolutionMembers(target));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (pending.Count > 0)
        {
            string project = pending.Pop();
            if (!seen.Add(project) || !File.Exists(project))
            {
                continue;
            }

            string directory = Path.GetDirectoryName(project)!;
            yield return Relative(directory);

            foreach (XElement reference in XDocument.Load(project).Descendants().Where(element =>
                string.Equals(element.Name.LocalName, "ProjectReference", StringComparison.Ordinal)))
            {
                if (reference.Attribute("Include")?.Value is { Length: > 0 } include)
                {
                    pending.Push(Path.GetFullPath(Path.Combine(directory, Native(include))));
                }
            }
        }
    }

    /// <summary>Absolute paths of a restore target's <c>.csproj</c> members — the target itself when it is one.</summary>
    private static string[] SolutionMembers(string target)
    {
        string absolute = Absolute(target);
        if (target.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return [absolute];
        }

        target.EndsWith(".sln", StringComparison.OrdinalIgnoreCase).ShouldBeTrue(
            $"build.yml restores '{target}', which this test can only read as a .sln or a .csproj");

        // Hand-parsed for SupplyChainWiringTests' stated reason: a solution parser would be a new
        // package reference in the project that polices package references.
        string directory = Path.GetDirectoryName(absolute)!;
        return
        [
            .. Regex
                .Matches(File.ReadAllText(absolute), @"^Project\(""\{[^}]+}""\)\s*=\s*""[^""]*"",\s*""([^""]+)""",
                    RegexOptions.Multiline)
                .Select(match => match.Groups[1].Value)
                .Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                .Select(path => Path.GetFullPath(Path.Combine(directory, Native(path)))),
        ];
    }

    /// <summary>The project directory of a repo-relative lock-file path, in <see cref="RepoScanner"/>'s form.</summary>
    private static string ProjectDirectoryOf(string lockFile)
    {
        int slash = lockFile.LastIndexOf('/');
        return slash < 0 ? "." : lockFile[..slash];
    }

    /// <summary>A solution- or csproj-authored relative path in this platform's separator form.</summary>
    private static string Native(string path) => path.Replace('\\', Path.DirectorySeparatorChar);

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
