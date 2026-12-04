using System.Xml.Linq;
using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// Runs the gate against THIS repository — the invocation CI gates on. Every other test in this
/// suite works on a synthetic graph on purpose, which keeps them stable as the dependency graph
/// grows; the cost is that nothing would cover the real invocation, and a policy/graph mismatch
/// could ship green. These tests close that hole: they fail for exactly the reasons CI would.
/// </summary>
public sealed class RealRepositoryTests
{
    /// <summary>
    /// The Office interop glob ADR-013 adds. Named once because two assertions read it — the
    /// policy has to carry it, and an ADR has to still argue it.
    /// </summary>
    private const string InteropBan = "Microsoft.Office.Interop.*";

    /// <summary>
    /// The primary interop assembly ADR-013 declines to take, and the id the ban above exists to
    /// catch. Spelled out rather than derived from the pattern: a glob checked against a string
    /// built from the same glob would agree with itself whatever either said.
    /// </summary>
    private const string Pia = "Microsoft.Office.Interop.Excel";

    [Fact]
    public void Check_passes_against_the_committed_dependency_graph()
    {
        ToolRun run = Run("check", "--require-nuspec");

        run.ExitCode.ShouldBe(
            0,
            $"licence-gate check failed against the real repo — CI runs this.\n{run.Stderr}");
        run.Stdout.ShouldContain("dependency policy clean");
    }

    [Fact]
    public void Self_test_passes_against_the_committed_policy()
    {
        ToolRun run = Run("self-test");

        run.ExitCode.ShouldBe(
            0,
            $"licence-gate self-test failed — CI runs this.\n{run.Stdout}\n{run.Stderr}");
        run.Stdout.ShouldContain("self-test passed");
    }

    [Fact]
    public void The_nuspec_cross_check_is_not_vacuous()
    {
        // A clean run that cross-checked zero licences would prove nothing. --require-nuspec makes
        // a missing cache entry a DEP013 failure, so a passing run means every resolved package's
        // own nuspec was compared against the policy's attestation.
        //
        // The count is READ rather than substring-matched. A ShouldNotContain("0 nuspec licences
        // cross-checked") reads as "not zero" and is not: it also fires on 10, 20, 90 — any count
        // whose last digit is 0. That is not hypothetical, it is what this assertion did the first
        // time the graph reached 90 packages, and the failure named a real run that had cross-checked
        // all ninety.
        ToolRun run = Run("check", "--require-nuspec");

        run.ExitCode.ShouldBe(0, run.Stderr);
        CrossCheckedCount(run.Stdout).ShouldBeGreaterThan(0);
    }

    /// <summary>The <c>{n} nuspec licences cross-checked</c> count out of a clean summary line.</summary>
    /// <param name="stdout">The tool's standard output.</param>
    /// <returns>How many nuspecs the run compared.</returns>
    private static int CrossCheckedCount(string stdout)
    {
        const string Suffix = " nuspec licences cross-checked";

        int end = stdout.IndexOf(Suffix, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(
            -1,
            $"no '{Suffix.Trim()}' in the summary line, so the count could not be read:\n{stdout}");

        int start = end;
        while (start > 0 && char.IsAsciiDigit(stdout[start - 1]))
        {
            start--;
        }

        start.ShouldBeLessThan(end, $"the count before '{Suffix.Trim()}' is not a number:\n{stdout}");
        return int.Parse(stdout[start..end], System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void Every_lock_file_in_the_repo_is_scanned()
    {
        // RestorePackagesWithLockFile is repo-wide (Directory.Build.props), so a project the walk
        // misses is a hole in the gate rather than a project with no dependencies.
        IReadOnlyList<string> scanned = RepoScanner.FindLockFiles(RepoRoot.Path);

        scanned.ShouldNotBeEmpty();
        scanned.ShouldAllBe(path => path.EndsWith("packages.lock.json", StringComparison.Ordinal));
        scanned.ShouldContain("tools/licence-gate/packages.lock.json");
        scanned.ShouldContain("tests/Rendlio.Harness/packages.lock.json");
        scanned.Count.ShouldBe(scanned.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void The_committed_policy_encodes_the_two_documented_FS_00_exceptions()
    {
        DependencyPolicy policy = LoadPolicy();

        // PdfPig: harness-only, and the allowed project list actually names the harness family.
        // Six directories rather than one since the FS-13 §3 step 4/5 PDF reader moved into
        // tests/Rendlio.Harness.Pipeline — the library FS-13 §7's `score` verb reaches step code
        // through — which is ADR-012's closure and its amendment of 2026-11-21. The list is
        // asserted whole, ordinally: FS-00 §5's exception is the *scope*, so a seventh directory
        // arriving without an argument is what this row exists to catch.
        //
        // These six stopped being ADR-012's whole closure on 2026-11-23 (RE-1099): the pdfium row
        // is seven now, because tests/Rendlio.Render.Png.Tests references the pipeline for FS-07's
        // PNG/pdf-raster-agreement rasteriser. The reader did NOT follow it — the pipeline's
        // PdfPig reference is PrivateAssets="all" — which is exactly what keeps FS-12 §15.6's
        // `tests/Rendlio.Harness*` true and keeps this literal unchanged through that change.
        PolicyPackage pdfPig = policy.Find("PdfPig").ShouldNotBeNull();
        pdfPig.Restriction.ShouldBe(Restriction.ProjectsOnly);
        pdfPig.Projects.ShouldBe([
            "tests/Rendlio.Harness",
            "tests/Rendlio.Harness.Cli",
            "tests/Rendlio.Harness.Cli.Tests",
            "tests/Rendlio.Harness.OracleRunner",
            "tests/Rendlio.Harness.OracleRunner.Tests",
            "tests/Rendlio.Harness.Pipeline",
        ]);

        // veraPDF: CI-only, so it is not a package entry at all — it is an assertion that the id
        // never appears as a dependency anywhere.
        policy.Find("veraPDF").ShouldBeNull();
        policy.CiOnlyTools.ShouldContain(tool => tool.Id == "veraPDF");
    }

    [Fact]
    public void The_committed_policy_bans_what_FS_00_bans()
    {
        DependencyPolicy policy = LoadPolicy();

        // The whole list, ordinally, rather than a ShouldContain per entry: FS-00 §5 is an
        // allow-list, so what matters is that nothing has been *added* to it without an argument.
        // Two additions to date, each with its own ADR. CC0-1.0 (ADR-016): a public-domain
        // dedication attaches no condition to redistribution, so it grants strictly more than the
        // four originals. Unicode-3.0 (ADR-017): the Unicode Character Database, whose only
        // condition is notice retention — strictly less than OFL-1.1's, and not share-alike — and
        // which is where the engine's Line_Break and Bidi_Class tables come from, the alternatives
        // being a property .NET does not expose and the host's ICU. An eighth cannot arrive without
        // this line changing.
        policy.AllowedLicences.ShouldBe(
            ["Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "CC0-1.0", "MIT", "OFL-1.1", "Unicode-3.0"]);

        // And the reciprocal creative-commons family stays out, which is the distinction the
        // addition above turns on: CC0 waives, CC-BY-SA obliges. Without this the allow-list looks
        // like it admitted "creative commons".
        policy.BannedLicencePatterns.ShouldContain("CC-BY-SA-*");
        policy.BannedPackagePatterns.ShouldContain("iText*");
        policy.BannedPackagePatterns.ShouldContain("HyperFormula*");
        policy.BannedLicencePatterns.ShouldContain("GPL-*");
        policy.BannedLicencePatterns.ShouldContain("LGPL-*");
        policy.BannedLicencePatterns.ShouldContain("AGPL-*");
    }

    [Fact]
    public void The_committed_policy_still_bans_the_interop_package_an_ADR_declined_to_take()
    {
        // ADR-013 decides that the Excel oracle runner reaches Excel over late-bound COM and takes
        // no Office interop package, and it stakes that decision on exactly this glob: "Without
        // it, this decision is prose that a later change can contradict silently; with it, adding
        // the PIA is DEP006 in seconds, before the build."
        //
        // Nothing in the tree matches the pattern today. That is the point of it and also the
        // hazard — a banned pattern that fires on nothing looks like a dead row, the gate runs
        // clean whether or not it is there, and the whole enforcement mechanism the ADR relies on
        // can be deleted without a single command changing its output. Only this assertion sees it.
        DependencyPolicy policy = LoadPolicy();

        policy.BannedPackagePatterns.ShouldContain(
            InteropBan,
            $"spec/dependency-policy.json no longer bans '{InteropBan}'. That pattern is how an "
                + "ADR's decision not to take an interop package is enforced rather than merely "
                + "written down: the package's licence is outside the FS-00 §5 allow-list, so "
                + "adding it has to be a DEP006 at the gate and not a quiet PackageReference.");

        // And the ban keeps an author. An allow-list exception is argued in an ADR, so a banned
        // pattern whose record has gone is a rule nobody can look up the reason for — and the next
        // person to meet it at a red gate has no way to tell a decision from an accident.
        string[] recordedIn =
        [
            .. Directory.EnumerateFiles(Path.Combine(RepoRoot.Path, "docs", "adr"), "*.md")
                .Where(static adr => File.ReadAllText(adr).Contains(InteropBan, StringComparison.Ordinal)),
        ];

        recordedIn.ShouldNotBeEmpty(
            $"no document under docs/adr/ states the banned pattern '{InteropBan}'. FS-00 §5 puts "
                + "the licence reasoning in an ADR; a ban with no ADR behind it is a gate failure "
                + "no one can act on.");
    }

    [Fact]
    public void The_interop_ban_actually_fires_on_the_package_it_was_written_against()
    {
        // The test above pins the pattern's presence. Presence is not enforcement, and this is the
        // one banned pattern in the committed policy where the difference can be observed: the
        // other three match packages the graph would plausibly acquire, so a mistake in them
        // surfaces the first time someone adds iText. This one matches nothing today and is meant
        // to — ADR-013 stakes its whole decision on it ("adding the PIA is DEP006 in seconds,
        // before the build"). A glob that quietly failed to match `Microsoft.Office.Interop.Excel`
        // would leave every command in the repo printing exactly what it prints now, this suite
        // included, right up until the day the package landed clean.
        //
        // So the committed policy is run through the real rule rather than inspected. Nothing is
        // written to the repo: the graph is synthetic and the evaluator is pure.
        DependencyPolicy policy = LoadPolicy();

        var use = new PackageUse(
            "tests/Rendlio.Harness.OracleRunner",
            "tests/Rendlio.Harness.OracleRunner/packages.lock.json",
            "net10.0",
            Pia,
            "15.0.4795.1001");

        IReadOnlyList<Finding> findings = PolicyEvaluator.Evaluate(
            policy,
            new DependencyGraph([use], []),
            new Dictionary<string, NuspecLicence>(StringComparer.Ordinal),
            requireNuspec: false,
            VendoredInventory.Empty,
            NativeInventory.Empty);

        Finding[] banned = [.. findings.Where(static finding => finding.Code == "DEP006")];

        banned.ShouldHaveSingleItem(
            $"the committed policy does not raise DEP006 for '{Pia}'. The pattern is in the file — "
                + "the test above proves that — so it is present and inert, which is the one state "
                + $"nothing else in the repo can distinguish: '{InteropBan}' matches no package in "
                + "the tree today, so the gate's output is identical either way. ADR-013's "
                + "decision not to take the interop package is enforced by this match and by "
                + "nothing else.")
            .Text.ShouldContain(
                InteropBan,
                Case.Sensitive,
                $"DEP006 fired for '{Pia}' but names a different pattern, so the ban that caught "
                    + "it is not the one ADR-013 argues. The message is what sends the next person "
                    + "to that record.");
    }

    [Fact]
    public void Every_policy_entry_records_its_licence_evidence()
    {
        // The evidence field is the FS-00 §5 "licence check recorded" requirement in machine form.
        // A blank one would let a package in on nothing but a reviewer's memory.
        DependencyPolicy policy = LoadPolicy();

        policy.Packages.ShouldAllBe(entry => entry.Evidence.Length > 10);
        policy.CiOnlyTools.ShouldAllBe(tool => tool.Evidence.Length > 10);
        policy.VendoredAssets.ShouldAllBe(asset => asset.Evidence.Length > 10);
        policy.NativeComponents.ShouldAllBe(component => component.Evidence.Length > 10);
    }

    [Fact]
    public void The_committed_policy_declares_every_crate_tree_in_this_repo()
    {
        // The native analogue of the vendored census below, read from the tree rather than from a
        // list: FS-11 §5.1 puts a Rust cdylib between Rendlio and the external formula engine, and
        // FS-12 §15.1 requires its Cargo.lock to be checked in — so a lock file here is a
        // dependency graph of its own, and one no entry names is ninety-odd crates under no
        // attestation.
        //
        // The register was EMPTY until d9d93c1ad (RE-1182), and that was the state this asserted
        // rather than tolerated: the shim's first commit brought a Cargo.lock, and it would have
        // landed red here until it brought a nativeComponents entry with it. It brought both, so
        // the register now carries rendlio-recalc-shim and this reads the tree against one entry.
        DependencyPolicy policy = LoadPolicy();

        var named = new HashSet<string>(
            policy.NativeComponents.Select(component => component.CargoLock),
            StringComparer.Ordinal);

        NativeComponentScanner
            .FindCargoLockFiles(RepoRoot.Path)
            .Where(lockFile => !named.Contains(lockFile))
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty();

        policy.NativeComponents.ShouldAllBe(component =>
            DocumentIn(component.Evidence).StartsWith("docs/adr/", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_attested_crate_tree_is_watched_by_the_cargo_ecosystem()
    {
        // FS-12 §15.2 asks for weekly Cargo update PRs, and .github/dependabot.yml carries the
        // ecosystem — but `directory:` is a path Dependabot resolves and nothing else does. A shim
        // that landed anywhere other than ADR-019 decision 10's path would red the updater's own
        // job once a week, which is measured rather than predicted: three consecutive "Dependabot
        // Updates" cargo runs failed with "/native/rendlio-recalc-shim/Cargo.toml not found" while
        // that directory was absent (34895955352, 2026-11-29; the comment above the `cargo` row in
        // .github/dependabot.yml carries all three and what they cost).
        //
        // That weekly red is NOT a substitute for this assertion: "Dependabot Updates" is GitHub's
        // own dynamic job, none of the workflows under .github/workflows/, and no gate and no test
        // in this repository reads its conclusion — so from inside the tree a watched crate tree
        // and an unwatched one still look identical. The two files are therefore required to agree,
        // here, rather than from either one's prose.
        //
        // It was vacuous while the register was `[]` — as
        // The_committed_policy_declares_every_crate_tree_in_this_repo was — and turned on with the
        // same commit DEP017 did: the one that brought the shim.
        DependencyPolicy policy = LoadPolicy();

        List<string> watched = CargoDirectories();

        // Asserted whole rather than as "not empty", because the loop below is vacuous for an
        // empty register and a reader that silently parsed nothing would read the same as a
        // config with nothing in it. This is also the pin on ADR-019 decision 10's path: moving the
        // crate tree is an edit to that decision, not to this file alone.
        watched.ShouldBe(
            ["/native/rendlio-recalc-shim"],
            "the `cargo` ecosystem in .github/dependabot.yml no longer watches ADR-019 decision "
            + "10's path. FS-12 §15.2 requires the ecosystem, and decision 10 fixes where the "
            + "shim's crate sources live — change both together or neither.");

        // The lock's directory is what Dependabot is pointed at — it resolves the manifest beside
        // it — and `directory:` is repo-absolute, so the leading slash is the file's own spelling.
        foreach (NativeComponent component in policy.NativeComponents)
        {
            int slash = component.CargoLock.LastIndexOf('/');
            string directory = "/" + (slash < 0 ? string.Empty : component.CargoLock[..slash]);

            watched.ShouldContain(
                directory,
                $"nativeComponents '{component.Id}' attests a crate tree at '{component.CargoLock}' "
                + "that no `cargo` ecosystem in .github/dependabot.yml watches, so its upstreams "
                + $"are never bumped. Add a `- package-ecosystem: \"cargo\"` block with `directory: "
                + $"\"{directory}\"`, or move the crate to a directory one already names.");
        }
    }

    /// <summary>
    /// Every <c>cargo</c> ecosystem's <c>directory:</c> in the committed Dependabot config. Read
    /// with a line reader rather than a YAML parser for the reason the tool has no
    /// <c>PackageReference</c> at all (ADR-007): this file is hand-maintained in one shape, two
    /// keys of one block sequence, and a parser is a dependency the gate's own suite would have to
    /// justify.
    /// </summary>
    private static List<string> CargoDirectories()
    {
        var found = new List<string>();
        bool cargo = false;

        foreach (string raw in File.ReadAllLines(Path.Combine(RepoRoot.Path, ".github", "dependabot.yml")))
        {
            string line = raw.Trim();
            if (line.StartsWith("- package-ecosystem:", StringComparison.Ordinal))
            {
                cargo = line.Contains("\"cargo\"", StringComparison.Ordinal);
            }
            else if (cargo && line.StartsWith("directory:", StringComparison.Ordinal))
            {
                found.Add(line["directory:".Length..].Trim().Trim('"'));
            }
        }

        return found;
    }

    [Fact]
    public void The_native_sweep_actually_fires_on_a_crate_tree_the_policy_does_not_name()
    {
        // The rule that makes a `nativeComponents` list mean anything is DEP017: a crate tree the
        // policy does not name must be refused rather than ignored. A sweep that quietly matched
        // nothing would leave every command in this repo printing exactly what it prints now, right
        // up until the day an unattested Cargo.lock landed clean.
        //
        // The path below has to be one the committed policy DOES NOT name, and that is the half
        // that moved: until RE-1182 the repo had no crate tree at all, so the shim's own path was
        // the natural "unnamed" one. It is named now — `spec/dependency-policy.json` attests it,
        // crate by crate — so using it here would assert the opposite of this test's point and pass
        // only while the attestation was missing. A second, absent tree keeps the question the same
        // one.
        //
        // The committed policy is run through the real rule rather than inspected. Nothing is
        // written to the repo: the inventory is synthetic and the evaluator is pure.
        IReadOnlyList<Finding> findings = PolicyEvaluator.Evaluate(
            LoadPolicy(),
            DependencyGraph.Empty,
            new Dictionary<string, NuspecLicence>(StringComparer.Ordinal),
            requireNuspec: false,
            VendoredInventory.Empty,
            new NativeInventory([], [], ["native/unattested-crate-tree/Cargo.lock"]));

        findings
            .Where(finding => finding.Code == "DEP017")
            .ShouldHaveSingleItem(
                "the committed policy does not raise DEP017 for a Cargo.lock it does not name. The "
                + "section is in the file — the test above proves that — so it is present and "
                + "inert, which is the one state nothing else in this repo can distinguish: the "
                + "one crate tree that exists IS attested, so the gate's output is identical "
                + "either way.")
            .Text.ShouldContain("FS-11 §5", Case.Sensitive);
    }

    [Fact]
    public void The_committed_policy_declares_the_vendored_component_set_the_gate_cannot_infer()
    {
        // docs/DEVELOPMENT.md §5 requires vendored permissively-licensed OSS to be recorded "in
        // an ADR + SBOM". The gate enforces the second half once the components are declared; that
        // they ARE declared is what this asserts, from the tree rather than from a list: every
        // vendorable binary the scanner can see must be covered, and so must the licence text that
        // travels with each component (OFL §1's first obligation, ADR-011; MIT's notice condition,
        // ADR-009; a record of the terms, ADR-016).
        DependencyPolicy policy = LoadPolicy();

        policy.VendoredAssets.ShouldNotBeEmpty(
            "the repo vendors third-party binaries under src/, so the policy has to declare them");

        // The census, not a per-entry predicate. Three licence families are vendored today and each
        // was argued in its own ADR — OFL-1.1 for the FS-06 §2 faces (ADR-011), CC0-1.0 for the
        // FS-07 §7 row 3 sRGB profile (ADR-016), Unicode-3.0 for FS-06 §12's UAX #14 conformance
        // data (ADR-017) — so a fourth arriving without one shows up here rather than passing an
        // `is it in allowedLicences` check the gate already makes.
        policy.VendoredAssets
            .Select(asset => asset.Licence)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["CC0-1.0", "MIT", "OFL-1.1", "Unicode-3.0"]);

        var declared = new HashSet<string>(
            policy.VendoredAssets.SelectMany(asset => asset.Paths),
            StringComparer.Ordinal);

        string[] undeclared =
        [
            .. VendoredAssetScanner
                .FindVendorableBinaries(RepoRoot.Path)
                .Where(binary => !declared.Contains(binary))
                .Order(StringComparer.Ordinal),
        ];

        undeclared.ShouldBeEmpty("these binaries ship and no vendoredAssets entry declares them");

        // Every entry ships its own licence text, and the count is per entry rather than per
        // family so that adding an entry without one fails. The three families are here for three
        // different reasons and only one of them is an obligation to redistribute the text: FS-06
        // §2 and OFL §1 oblige the font entries, MIT's notice condition obliges the FS-18 §7 rule
        // 4b list (ADR-009), and CC0 obliges nothing at all — those texts are vendored so
        // `evidence` points into this tree rather than at a URL that can rot (ADR-016, ADR-009).
        // The OFL clause below is therefore kept scoped to the OFL entries.
        declared
            .Count(path => LicenceTextNames.Any(name => path.EndsWith(name, StringComparison.Ordinal)))
            .ShouldBe(
                policy.VendoredAssets.Count,
                "each vendored component declares exactly one licence text alongside its binaries");

        declared
            .Count(path => path.EndsWith("-OFL.txt", StringComparison.Ordinal))
            .ShouldBe(
                policy.VendoredAssets.Count(asset => asset.Licence == "OFL-1.1"),
                "each vendored OFL family ships its own full OFL 1.1 text (FS-06 §2), so each such "
                + "entry declares one alongside its faces");
    }

    /// <summary>
    /// The licence-text filename suffixes a vendored entry may declare. Listed rather than matched
    /// on a <c>licenses/</c> directory segment because the components live in differently-cased
    /// directories (<c>Assets/Licenses/</c>, <c>font-profiles/*/licenses/</c>) or in none at all
    /// (the UAX #14 data keeps its licence text beside the data), and a case-insensitive path
    /// match is exactly what <c>docs/DEVELOPMENT.md</c> §6 row 2 warns about.
    /// </summary>
    private static readonly string[] LicenceTextNames = ["-CC0.txt", "-OFL.txt", ".LICENSE.md", ".LICENSE.txt"];

    [Fact]
    public void Every_vendored_entry_points_at_documents_that_exist()
    {
        // The gate reads `evidence` as an opaque attestation and `manifest` only to parse it, so
        // neither notices a pointer into `docs/` that no longer resolves — and an evidence string
        // naming a deleted ADR is the FS-00 §5 licence check reduced back to a reviewer's memory.
        DependencyPolicy policy = LoadPolicy();

        string[] missing =
        [
            .. policy.VendoredAssets
                .SelectMany(asset => new[] { asset.Manifest, DocumentIn(asset.Evidence) })
                .Where(path => path.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Where(path => !File.Exists(Path.Combine(RepoRoot.Path, path.Replace('/', Path.DirectorySeparatorChar))))
                .Order(StringComparer.Ordinal),
        ];

        missing.ShouldBeEmpty("a vendoredAssets entry names these files and the repo does not have them");
        policy.VendoredAssets.ShouldAllBe(asset => DocumentIn(asset.Evidence).StartsWith("docs/adr/", StringComparison.Ordinal));
    }

    /// <summary>The leading <c>docs/…</c> path an evidence string cites, or the empty string.</summary>
    private static string DocumentIn(string evidence)
    {
        int end = evidence.IndexOfAny([' ', ':', ',']);
        string head = end < 0 ? evidence : evidence[..end];
        return head.StartsWith("docs/", StringComparison.Ordinal) ? head : string.Empty;
    }

    [Fact]
    public void Every_apps_only_pin_is_scoped_to_the_lane_directories_that_may_use_it()
    {
        // ADR-009 and ADR-010 pin the lane services' Azure / OpenTelemetry / Testcontainers sets,
        // and most of ADR-010's 44 are pinned before a lane project references them — so no lock
        // file names them and the graph checks have nothing to fire on yet. What decides whether
        // they ever CAN fire is each entry's `restriction`: DEP007 and DEP008 are both
        // restriction-driven, so `none` — the value the M4
        // Microsoft.CodeAnalysis.PublicApiAnalyzers pin legitimately carries — would let an Azure
        // data-plane client or a container-orchestration library into a src/ graph in silence.
        // FS-00 §9 is that the engine reaches no network and spawns nothing, so that is a defect
        // by construction whatever it was added for.
        //
        // `projects-only` and not merely `not-in-src`: ADR-010's 44 carried the weaker form only
        // while the playground project directories did not exist, and `not-in-src` still admits a
        // lane package into a tests/** or tools/** graph unnoticed. Both lane ADRs now name their
        // directories, so the containment is exact and this asserts the exact form.
        DependencyPolicy policy = LoadPolicy();

        string[] uncontained =
        [
            .. AppsOnlyPins()
                .Where(id => (policy.Find(id)?.Restriction ?? Restriction.None) != Restriction.ProjectsOnly)
                .Order(StringComparer.Ordinal),
        ];

        uncontained.ShouldBeEmpty(
            "every apps/-only pin needs a spec/dependency-policy.json entry with restriction "
            + "projects-only naming the lane project directories that may resolve it");
    }

    [Fact]
    public void Every_projects_only_entry_names_a_directory_the_gate_can_see()
    {
        // The gate has no staleness check on a `projects` entry. DEP008 fires on a project OUTSIDE
        // the list, so a path matching nothing simply never participates: the row reads as scoped
        // to a lane while scoping the package to nothing at all, and it fails silent in the
        // direction that loosens. The gate cannot make this check itself — it sees a project only
        // through that project's committed lock file, which is exactly what makes a directory real
        // here.
        DependencyPolicy policy = LoadPolicy();

        var visible = new HashSet<string>(
            RepoScanner.FindLockFiles(RepoRoot.Path).Select(ProjectDirectoryOf),
            StringComparer.Ordinal);

        (string Id, string Project)[] scoped =
        [
            .. policy.Packages.SelectMany(
                entry => entry.Projects,
                (entry, project) => (entry.Id, Project: project)),
        ];

        scoped.ShouldNotBeEmpty("no policy entry names a project directory, so this asserts nothing");

        string[] unseen =
        [
            .. scoped
                .Where(pair => !visible.Contains(pair.Project))
                .Select(pair => $"{pair.Id} -> {pair.Project}")
                .Order(StringComparer.Ordinal),
        ];

        unseen.ShouldBeEmpty(
            "these spec/dependency-policy.json `projects` entries name a directory with no "
            + "committed packages.lock.json — the gate never matches them, so the row scopes "
            + "its package to nothing");
    }

    [Fact]
    public void No_apps_only_pin_is_scoped_to_an_engine_directory()
    {
        // The tightening this repo just made — ADR-010's Lane B rows from `not-in-src` to
        // `projects-only` — gives up a structural floor for an exact list, and the floor has to be
        // re-asserted here or the tightening is a loosening in one direction. DEP007 fires on
        // ProjectDirectory.StartsWith("src/") and consults no list at all, so `not-in-src` CANNOT
        // admit a package into an engine src/ graph however the row is edited. DEP008 has no such
        // floor: it fires only when the directory is OUTSIDE `projects`, so a row that names an
        // engine directory makes the gate silent about exactly the thing ADR-009 §Containment
        // calls the mechanism rather than the convention. An Azure data-plane client or a
        // container-orchestration library in src/Rendlio.Engine's graph is an FS-00 §9 breach
        // (the engine reaches no network and spawns nothing) whatever it was added for.
        //
        // Every path here is asserted against the pins file's own labels rather than a literal
        // list, so a further lane directory needs no edit and an engine one fails on arrival.
        DependencyPolicy policy = LoadPolicy();

        (string Id, string Project)[] scoped =
        [
            .. AppsOnlyPins()
                .Select(id => policy.Find(id))
                .Where(entry => entry is not null)
                .SelectMany(entry => entry!.Projects, (entry, project) => (entry!.Id, Project: project)),
        ];

        scoped.ShouldNotBeEmpty(
            "no apps/-only pin names a project directory, so this asserts nothing — the pins file's "
            + "apps/ groups or the policy rows behind them moved");

        string[] outsideTheLanes =
        [
            .. scoped
                .Where(pair => !pair.Project.StartsWith("apps/", StringComparison.Ordinal))
                .Select(pair => $"{pair.Id} -> {pair.Project}")
                .Order(StringComparer.Ordinal),
        ];

        outsideTheLanes.ShouldBeEmpty(
            "these spec/dependency-policy.json rows scope a Lane B package to a directory outside "
            + "apps/ — projects-only makes DEP008 silent inside the list, so naming an engine "
            + "directory admits the package the restriction exists to keep out");
    }

    [Fact]
    public void Every_apps_only_pin_names_every_lane_project_directory_its_group_serves()
    {
        // The widening is the half of `projects-only` no other assertion here reaches. Its siblings
        // check the restriction's *form* — projects-only rather than not-in-src, every named path
        // under apps/, every named path visible to the walk — and all three still pass on a row
        // that names its lane's OTHER service and not the one whose group pins it. That row is
        // silent until the lane's first restore resolves the id, and then it is DEP008 on the
        // engine's CI rather than on the lane PR that caused it: the failing gate runs in a repo
        // whose diff contains nothing to explain it.
        //
        // So it is asserted from the two sides that cannot drift apart without one of them being
        // wrong. The pins file labels each apps/ group with the lane roots it serves, and a lane
        // root's project directories are whatever under it has a lock file — the same strings
        // DEP008 compares. A root that does not exist yet contributes nothing, which is why
        // apps/converter-worker costs nothing today and reds this test the day B2 scaffolds it
        // without widening these rows. That is the reminder ADR-010 §Containment promises in prose.
        DependencyPolicy policy = LoadPolicy();

        string[] projectDirectories =
        [
            .. RepoScanner.FindLockFiles(RepoRoot.Path).Select(ProjectDirectoryOf),
        ];

        var covered = new List<string>();
        var unwidened = new List<string>();

        foreach (XElement group in AppsOnlyPinGroups())
        {
            string[] roots =
            [
                .. (group.Attribute("Label")?.Value ?? string.Empty)
                    .Split(' ')
                    .Select(token => token.TrimEnd(','))
                    .Where(token => token.StartsWith("apps/", StringComparison.Ordinal)),
            ];

            roots.ShouldNotBeEmpty(
                "an apps/ pin group's Label names the lane roots it serves, and this one names none");

            string[] laneDirectories =
            [
                .. projectDirectories
                    .Where(directory => roots.Any(root =>
                        directory.Equals(root, StringComparison.Ordinal)
                        || directory.StartsWith(root + "/", StringComparison.Ordinal)))
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];

            foreach (string id in PinnedIdsOf(group))
            {
                IReadOnlyList<string> scopedTo = policy.Find(id)?.Projects ?? [];

                foreach (string directory in laneDirectories)
                {
                    covered.Add($"{id} -> {directory}");
                    if (!scopedTo.Contains(directory, StringComparer.Ordinal))
                    {
                        unwidened.Add($"{id} -> {directory}");
                    }
                }
            }
        }

        covered.ShouldNotBeEmpty(
            "no apps/ pin group has a lane project directory with a lock file, so this asserts "
            + "nothing — the pins file's group labels or the lane scaffolds moved");

        unwidened.Order(StringComparer.Ordinal).ShouldBeEmpty(
            "these spec/dependency-policy.json rows do not name a project directory of the very "
            + "lane whose Directory.Packages.props group pins them — projects-only fires DEP008 on "
            + "every project outside the list, so the lane's first restore of the id fails the "
            + "engine's gate");
    }

    /// <summary>
    /// The <c>Directory.Packages.props</c> group ADR-001 Addendum A §A.7 created for the pins that
    /// left the two <c>apps/</c> groups. Its label deliberately does NOT start with <c>apps/</c>:
    /// <see cref="AppsOnlyPinGroups"/> selects on that prefix and
    /// <see cref="No_apps_only_pin_is_scoped_to_an_engine_directory"/> forbids an engine directory
    /// on anything it selects, so taking these ids out of that selection is the whole mechanical
    /// content of the ruling. The three assertions below are what stands in its place for them.
    /// </summary>
    private const string SharedTransitiveGroupLabel = "PdfSharp's mandatory transitives";

    /// <summary>
    /// The six <c>Microsoft.Extensions.*</c> ids PdfSharp 6.2.0's nuspec forces into the engine
    /// graph — ADR-001 §A.7 closing note item 2, the same six its re-measurement saw DEP008 fire on
    /// 36 times — each with the <c>apps/</c> lane roots of the group that used to pin it.
    ///
    /// The ids are spelled out rather than read from the pins file because three of them are pinned
    /// NOWHERE: they are ADR-010's NU1004 set, recorded rather than pinnable, reaching every graph
    /// that needs them transitively, and their policy rows are the whole of their containment.
    /// Those three carry no lane roots for the same reason — they never sat in a group whose label
    /// named any, so there is no former footprint to hold them to.
    /// <see cref="The_moved_PdfSharp_transitive_pins_are_the_three_the_ruling_names"/> holds the
    /// other three against the pins file, so this table cannot drift away from it in silence.
    /// </summary>
    private static readonly (string Id, string[] FormerLaneRoots)[] SharedPdfSharpTransitives =
    [
        ("Microsoft.Extensions.DependencyInjection", ["apps/playground-api", "apps/converter-worker"]),
        ("Microsoft.Extensions.DependencyInjection.Abstractions", []),
        ("Microsoft.Extensions.Logging", ["apps/playground-api", "apps/converter-worker"]),
        ("Microsoft.Extensions.Logging.Abstractions", ["apps/licence-service"]),
        ("Microsoft.Extensions.Options", []),
        ("Microsoft.Extensions.Primitives", []),
    ];

    /// <summary>
    /// The engine project directories that resolve PdfSharp's forced transitives the moment
    /// <c>src/Rendlio.Render.Pdf</c> takes the reference — ADR-001 §A.7's re-measurement found
    /// DEP008 on six of these, and RE-976 added <c>tests/Rendlio.Render.Png.Tests</c> as the
    /// seventh on 2026-11-23, when FS-07's <c>PNG/pdf-raster-agreement</c> diff took a reference
    /// on the emitter to rasterise what it writes. §A.7 landed the pins and the rows ahead of the
    /// reference on purpose; the reference landed with RE-689, so committed lock files name them
    /// now and this list is the lower bound the rows are held to. <c>tools/cli-spec</c> reaches the
    /// closure as well (2026-11-12) and is named in the rows and not here: it is a build tool, not
    /// an engine directory, and §A.7's closing note records both admissions.
    /// </summary>
    private static readonly string[] EngineDirectoriesForcedOntoPdfSharp =
    [
        "src/Rendlio.Cli",
        "src/Rendlio.Engine",
        "src/Rendlio.Render.Pdf",
        "tests/Rendlio.Cli.Tests",
        "tests/Rendlio.Engine.Tests",
        "tests/Rendlio.Render.Pdf.Tests",
        "tests/Rendlio.Render.Png.Tests",
    ];

    [Fact]
    public void Every_shared_PdfSharp_transitive_is_still_projects_only()
    {
        // ADR-001 §A.7 closing note item 2 and ADR-009 §Containment both promise this in prose —
        // "they stay projects-only: a seventh engine project that reaches PdfSharp is still DEP008,
        // which is the containment the ruling keeps rather than gives up". Three of the six were
        // covered by Every_apps_only_pin_is_scoped_to_the_lane_directories_that_may_use_it until
        // §A.7 moved their pins out of the apps/ groups it reads; the other three were never in a
        // group and so were never covered at all. This asserts the value for all six.
        //
        // `none` is the loosening that matters. DEP007 and DEP008 are both restriction-driven, so at
        // `none` the id is unrestricted repo-wide and the gate goes silent about any graph that
        // takes it — the FS-00 §9 breach RealRepositoryTests:295 spells out, one edit away from a
        // green suite.
        //
        // Selected by id, never by restriction: a row flipped to `none` has to RED this, not drop
        // out of the selection and leave it vacuously green.
        DependencyPolicy policy = LoadPolicy();

        SharedPdfSharpTransitives.ShouldNotBeEmpty();

        string[] loosened =
        [
            .. SharedPdfSharpTransitives
                .Select(shared => (shared.Id, Entry: policy.Find(shared.Id)))
                .Where(pair => pair.Entry?.Restriction != Restriction.ProjectsOnly)
                .Select(pair => $"{pair.Id} -> {pair.Entry?.RestrictionToken ?? "(no policy row)"}")
                .Order(StringComparer.Ordinal),
        ];

        loosened.ShouldBeEmpty(
            "PdfSharp's forced Microsoft.Extensions.* transitives are restriction projects-only in "
            + "spec/dependency-policy.json — ADR-001 §A.7 kept that containment when it moved the "
            + "pins, and DEP008 is silent at any other value");
    }

    [Fact]
    public void Every_shared_PdfSharp_transitive_names_every_directory_that_resolves_it()
    {
        // The widening half, and the other assertion §A.7's pin move took out of reach: for the
        // three that moved, Every_apps_only_pin_names_every_lane_project_directory_its_group_serves
        // derived the lane directories from their group's label, and they have no such group any
        // more. projects-only fires DEP008 on every project OUTSIDE the list, so a dropped
        // directory does not fail here — it fails on the first restore that resolves the id, and
        // for five of the six lane directories those two rows name that restore has not happened
        // yet (only apps/converter-worker/tests resolves them today). A silent narrowing now is
        // DEP008 on some later lane PR, in a repo whose diff contains nothing to explain it.
        //
        // Two sources, both real: the lane half is every directory under the former group's roots
        // that has a lock file — the same derivation and the same strings DEP008 compares, so a new
        // project scaffolded under apps/converter-worker reds this until the rows widen — and the
        // engine half is §A.7's admitted set of engine directories. The check is a lower bound,
        // exactly as its apps/-group sibling is: extra directories are fine, and four of these
        // rows carry an apps/playground-email one that no group label ever named.
        DependencyPolicy policy = LoadPolicy();

        string[] projectDirectories =
        [
            .. RepoScanner.FindLockFiles(RepoRoot.Path).Select(ProjectDirectoryOf),
        ];

        var rootless = new List<string>();
        var unnamed = new List<string>();

        foreach ((string id, string[] formerLaneRoots) in SharedPdfSharpTransitives)
        {
            string[] laneDirectories =
            [
                .. projectDirectories
                    .Where(directory => formerLaneRoots.Any(root =>
                        directory.Equals(root, StringComparison.Ordinal)
                        || directory.StartsWith(root + "/", StringComparison.Ordinal)))
                    .Distinct(StringComparer.Ordinal),
            ];

            if (formerLaneRoots.Length > 0 && laneDirectories.Length == 0)
            {
                rootless.Add($"{id} -> {string.Join(", ", formerLaneRoots)}");
            }

            IReadOnlyList<string> scopedTo = policy.Find(id)?.Projects ?? [];

            foreach (string directory in laneDirectories.Concat(EngineDirectoriesForcedOntoPdfSharp))
            {
                if (!scopedTo.Contains(directory, StringComparer.Ordinal))
                {
                    unnamed.Add($"{id} -> {directory}");
                }
            }
        }

        rootless.ShouldBeEmpty(
            "these table rows name an apps/ lane root with no committed packages.lock.json under it, "
            + "so the lane half of this test silently asserts nothing for them — the root was "
            + "renamed, or mistyped when the row was written");

        unnamed.Order(StringComparer.Ordinal).ShouldBeEmpty(
            "these spec/dependency-policy.json rows stopped naming a project directory that resolves "
            + "PdfSharp's forced transitives — one of the engine directories ADR-001 §A.7 admits, "
            + "or a project directory of the lane whose Directory.Packages.props group used to pin "
            + "the id");
    }

    [Fact]
    public void The_moved_PdfSharp_transitive_pins_are_the_three_the_ruling_names()
    {
        // Ties the hand-written table above back to the pins file, in the one direction the file can
        // still speak about: the ids that left the apps/ groups are pinned in the group §A.7 made
        // for them. Without this, a fourth Microsoft.Extensions.* pin arriving in that group would
        // be unasserted by both of the tests above and by the apps/-group pair as well — the exact
        // gap §A.7 opened, reopened one pin at a time.
        string[] pinnedHere =
        [
            .. XDocument
                .Load(Path.Combine(RepoRoot.Path, Message.PinsRelativePath))
                .Descendants()
                .Where(element =>
                    string.Equals(element.Name.LocalName, "ItemGroup", StringComparison.Ordinal)
                    && element.Attribute("Label")?.Value
                        .StartsWith(SharedTransitiveGroupLabel, StringComparison.Ordinal) == true)
                .SelectMany(PinnedIdsOf)
                .Where(id => id.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        pinnedHere.ShouldNotBeEmpty(
            $"Directory.Packages.props has no ItemGroup labelled '{SharedTransitiveGroupLabel}…' "
            + "pinning a Microsoft.Extensions.* id — ADR-001 §A.7's pin move was undone or "
            + "relabelled, and the apps/-group assertions do not cover these ids");

        string[] expected =
        [
            .. SharedPdfSharpTransitives
                .Where(shared => shared.FormerLaneRoots.Length > 0)
                .Select(shared => shared.Id)
                .Order(StringComparer.Ordinal),
        ];

        pinnedHere.ShouldBe(
            expected,
            "the Microsoft.Extensions.* ids pinned in ADR-001 §A.7's group are the ones that left an "
            + "apps/-labelled group, and every one of them needs a row in the table this test guards "
            + "— otherwise it is scoped by nothing but prose");
    }

    /// <summary>
    /// The rest of PdfSharp's forced closure: the two non-<c>Microsoft.Extensions.*</c> ids ADR-001
    /// §A.7 closing note item 3 added rows for. They are the half of the ruling
    /// <see cref="SharedPdfSharpTransitives"/> does not reach — <c>restriction: none</c> with no
    /// <c>projects</c> list, matching <c>PDFsharp</c> itself, so neither the restriction assertion
    /// nor the directory one has anything to say about them.
    /// </summary>
    private static readonly string[] ForcedPdfSharpSystemTransitives =
    [
        "System.Diagnostics.DiagnosticSource",
        "System.Security.Cryptography.Pkcs",
    ];

    [Fact]
    public void Every_System_transitive_PdfSharp_forces_is_pinned_with_a_policy_row()
    {
        // These two rows are the whole of definition-of-done step 3. DEP003 fires on a PINNED id
        // with no row and DEP010 on a row that matches no pin, so pin and row hold each other up —
        // and they used to fall together in SILENCE, which is the reason this test was written.
        //
        // That silence is gone. Two measurements, kept apart because they are two different trees
        // and neither is the other's number:
        //
        // WHEN THIS WAS WRITTEN, nothing in the tree referenced PdfSharp. With the
        // System.Security.Cryptography.Pkcs pin AND its row removed, `check --require-nuspec`
        // reported `clean — 132 packages across 52 projects … 0 errors` and this suite was 205/205.
        // No graph missed the package, so the red was going to arrive on the emitter child's first
        // restore, as DEP003 in a repo whose diff contained nothing to explain it — the blocked-arc
        // state §A.7 exists to have cleared.
        //
        // RE-MEASURED ON THIS TREE (RE-996), after RE-689 took the reference in
        // src/Rendlio.Render.Pdf. The same removal is now loud: Pkcs resolves as CentralTransitive
        // in seven lock files, so `check --require-nuspec` reports `DEP003:
        // src/Rendlio.Cli/packages.lock.json: 'System.Security.Cryptography.Pkcs' 8.0.1 has no
        // entry in spec/dependency-policy.json` and exits 1, and this suite goes to 203/208 — five
        // failures, this test among them. Control arm, pin and row back in place: `clean — 135
        // packages across 54 projects … 0 errors`, exit 0. So the prediction above resolved the way
        // it was written, and the arc stayed clear only because the pin was already there when the
        // reference landed — which is what this test keeps true.
        //
        // Asserted from both sides for the same reason its Microsoft.Extensions.* siblings are: the
        // pin is what makes the row obligatory, and the row is what makes the reference landable.
        // Neither the restriction nor the `projects` list is pinned here — `none` matching PDFsharp,
        // SkiaSharp and HarfBuzzSharp is deliberate (§A.7 closing note item 3), and a later
        // tightening to projects-only naming those engine directories would be a legitimate one to
        // allow.
        DependencyPolicy policy = LoadPolicy();

        ForcedPdfSharpSystemTransitives.ShouldNotBeEmpty();

        var pinned = new HashSet<string>(
            XDocument
                .Load(Path.Combine(RepoRoot.Path, Message.PinsRelativePath))
                .Descendants()
                .Where(element =>
                    string.Equals(element.Name.LocalName, "PackageVersion", StringComparison.Ordinal))
                .Select(element => element.Attribute("Include")?.Value ?? string.Empty),
            StringComparer.Ordinal);

        pinned.ShouldNotBeEmpty("the root pins file declares no PackageVersion, so this asserts nothing");

        string[] unheld =
        [
            .. ForcedPdfSharpSystemTransitives
                .Select(id => (Id: id, Pinned: pinned.Contains(id), Row: policy.Find(id)))
                .Where(held => !held.Pinned || held.Row is null)
                .Select(held => $"{held.Id} -> pinned={held.Pinned}, policy row={held.Row is not null}")
                .Order(StringComparer.Ordinal),
        ];

        unheld.ShouldBeEmpty(
            "PdfSharp 6.2.0 declares System.Security.Cryptography.Pkcs in all three of its nuspec "
            + "dependency groups and System.Diagnostics.DiagnosticSource arrives one level down under "
            + "Microsoft.Extensions.Logging.Abstractions on net8.0, so each needs a "
            + "Directory.Packages.props pin AND a spec/dependency-policy.json row before the FS-07 "
            + "emitter can take the reference — ADR-001 §A.7 landed both ahead of that consumer, and "
            + "dropping a pin and its row together is clean to the gate and red on the emitter branch");
    }

    [Fact]
    public void The_licence_services_domain_project_resolves_no_Functions_host_package()
    {
        // The other half of the widening the assertion above forces, and the reason that widening
        // costs nothing.
        //
        // B3-09's Microsoft.Azure.Functions.Worker.Extensions.Storage.Queues row named two
        // directories on purpose — the Functions project and the lane's tests — so that DEP008
        // fired the day the domain layer resolved a host package. That form is red against the
        // assertion above, which requires an apps/ pin to name every lane project directory its
        // group serves, so the row names Rendlio.Commerce.Core as well and the gate is deliberately
        // silent there.
        //
        // The containment did not go away, it moved into the graph: ADR-009 §Containment rests it
        // on Core carrying no Azure Functions package at all, which is true because the project
        // reference was never added rather than because a policy row withholds one. Until this
        // test that sentence was prose. A [QueueTrigger] moved into the domain layer — the change
        // the two-directory row would have caught on the next restore — passes the policy, passes
        // the gate and passes the lane's own suite; this is the assertion it fails.
        const string Domain = "apps/licence-service/src/Rendlio.Commerce.Core";
        const string Host = "apps/licence-service/src/Rendlio.Commerce.Functions";

        IReadOnlyList<PackageUse> uses = RepoScanner.Scan(RepoRoot.Path).Graph.Uses;

        uses.ShouldContain(
            use => use.ProjectDirectory.Equals(Domain, StringComparison.Ordinal),
            $"no resolved package is attributed to {Domain}, so the assertion below measures an "
            + "empty graph — the domain project moved or lost its lock file");

        HostPackagesOf(uses, Host).ShouldNotBeEmpty(
            $"{Host} resolves none of the host packages this test recognises, so the domain "
            + "assertion would hold against a set that is empty everywhere — the worker package "
            + "family was renamed and the boundary is no longer being measured");

        HostPackagesOf(uses, Domain).ShouldBeEmpty(
            "these Azure Functions host packages are in the licence service's DOMAIN graph. FS-18's "
            + "email-jobs pipeline lives in Rendlio.Commerce.Core as plain .NET so it is testable "
            + "without a host, and the [QueueTrigger] adapter lives in Rendlio.Commerce.Functions; "
            + "a host package here means that split is gone, and spec/dependency-policy.json no "
            + "longer notices because its row names this directory");
    }

    /// <summary>
    /// The Azure Functions host packages one project resolves, matched by the worker family's id
    /// prefix.
    /// </summary>
    /// <param name="uses">The whole repo's resolved graph.</param>
    /// <param name="projectDirectory">Repo-relative project directory to filter to.</param>
    /// <returns>The distinct ids, in ordinal order.</returns>
    private static string[] HostPackagesOf(IReadOnlyList<PackageUse> uses, string projectDirectory)
    {
        // The three Azure Storage ids the queue extension brings with it — Azure.Storage.Queues,
        // Azure.Storage.Common, System.IO.Hashing — were matched here too, as a second signal that
        // a [QueueTrigger] had reached the domain layer. All three have stopped discriminating, and
        // by the same route: Rendlio.Commerce.Core references the storage clients itself. RE-265's
        // FS-18 §6 blob store brought Common and Hashing in through Azure.Storage.Blobs, and
        // RE-264's mint-jobs producer brings Queues in on a PackageReference of Core's own —
        // measured on `main`, whose Core lock file carries all three with no Azure Functions package
        // anywhere in it. Matching them would red this test for a direct reference the lane is
        // entitled to while blaming a queue trigger that is not there.
        //
        // The worker family by prefix is therefore the whole assertion, and it is the half that was
        // always load-bearing: the change this test exists to catch — a [QueueTrigger] moving into
        // the domain layer — needs Microsoft.Azure.Functions.Worker.Extensions.Storage.Queues in
        // Core's graph, which this prefix matches and which no direct storage reference produces.
        return
        [
            .. uses
                .Where(use => use.ProjectDirectory.Equals(projectDirectory, StringComparison.Ordinal))
                .Select(use => use.Id)
                .Where(id => id.StartsWith("Microsoft.Azure.Functions", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// The project directory a lock file belongs to — the same derivation
    /// <see cref="RepoScanner"/> uses when it builds the graph, so the two agree on the strings
    /// DEP008 compares.
    /// </summary>
    private static string ProjectDirectoryOf(string lockFile)
    {
        int slash = lockFile.LastIndexOf('/');
        return slash < 0 ? "." : lockFile[..slash];
    }

    /// <summary>
    /// The ids pinned in the root pins file's <c>apps/</c> item groups, which that file labels by
    /// the lane directory they serve.
    /// </summary>
    private static string[] AppsOnlyPins()
    {
        string[] ids = [.. AppsOnlyPinGroups().SelectMany(PinnedIdsOf)];

        ids.ShouldNotBeEmpty();
        ids.ShouldAllBe(id => id.Length > 0);
        return ids;
    }

    /// <summary>
    /// The root pins file's <c>apps/</c> item groups. The lookup asserts it found a non-empty set,
    /// so a relabelled group fails here rather than quietly leaving its pins unasserted.
    /// </summary>
    private static XElement[] AppsOnlyPinGroups()
    {
        XElement[] groups =
        [
            .. XDocument
                .Load(Path.Combine(RepoRoot.Path, Message.PinsRelativePath))
                .Descendants()
                .Where(element =>
                    string.Equals(element.Name.LocalName, "ItemGroup", StringComparison.Ordinal)
                    && element.Attribute("Label")?.Value
                        .StartsWith("apps/", StringComparison.Ordinal) == true),
        ];

        groups.ShouldNotBeEmpty("the apps/ pin groups are identified by an ItemGroup Label starting 'apps/'");
        return groups;
    }

    private static IEnumerable<string> PinnedIdsOf(XElement group) =>
        group
            .Descendants()
            .Where(element =>
                string.Equals(element.Name.LocalName, "PackageVersion", StringComparison.Ordinal))
            .Select(element => element.Attribute("Include")?.Value ?? string.Empty);

    private static DependencyPolicy LoadPolicy() =>
        PolicyLoader.Load(RepoRoot.Path).Policy.ShouldNotBeNull();

    private static ToolRun Run(params string[] args) => TestRepo.RunRaw([.. args, "--repo-root", RepoRoot.Path]);
}
