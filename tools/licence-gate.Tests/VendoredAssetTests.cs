using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// The vendored non-NuGet half of the gate (README §3, §5, §9; <c>docs/DEVELOPMENT.md</c> §5).
/// Every rule is pinned twice: once on a synthetic policy through the pure evaluator, so a
/// regression says which rule broke, and once through the real readers on a temp tree, so the
/// scanner's answers about the filesystem are the ones being asserted.
/// </summary>
public sealed class VendoredAssetTests
{
    private const string Ttf = "src/Rendlio.Text/Assets/Fonts/Contoso-Regular.ttf";
    private const string Manifest = "src/Rendlio.Text/Assets/manifest.json";

    // ---- The rules, on a synthetic policy ----

    [Fact]
    public void A_declared_component_whose_files_and_manifest_agree_produces_no_findings()
    {
        Evaluate(Policy(Asset("Contoso", "OFL-1.1", Ttf)), Inventory([Ttf], [Row("Contoso", Ttf, "OFL-1.1")], [Ttf]))
            .ShouldBeEmpty();
    }

    [Fact]
    public void DEP004_a_vendored_licence_outside_the_allowed_list_fails()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Asset("Contoso", "EPL-2.0", Ttf)),
            Inventory([Ttf], [Row("Contoso", Ttf, "EPL-2.0")], [Ttf]));

        Codes(findings).ShouldBe(["DEP004"]);
        findings[0].File.ShouldBe("spec/dependency-policy.json");
        findings[0].Text.ShouldContain("vendoredAssets 'Contoso'");
    }

    [Theory]
    [InlineData("GPL-3.0-only")]
    [InlineData("LGPL-2.1-or-later")]
    [InlineData("Proprietary")]
    public void DEP005_a_vendored_licence_in_a_banned_family_fails(string licence)
    {
        // A font is as capable of arriving under a copyleft licence as a package is — Caladea has an
        // Apache-2.0 release still widely mirrored (ADR-011) — so the FS-00 §5 rules run over this
        // section too, banned family first so the message says why.
        Codes(Evaluate(
            Policy(Asset("Contoso", licence, Ttf)),
            Inventory([Ttf], [Row("Contoso", Ttf, licence)], [Ttf]))).ShouldBe(["DEP005"]);
    }

    [Fact]
    public void DEP011_a_manifest_row_that_disagrees_with_the_policy_fails()
    {
        // The SBOM carries the row's licence, so a policy entry saying OFL-1.1 over a manifest
        // saying Apache-2.0 would put an attestation in the bill of materials that the gate never
        // checked. Which of the two is wrong is not for the gate to decide; that they disagree is.
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Asset("Contoso", "OFL-1.1", Ttf)),
            Inventory([Ttf], [Row("Contoso", Ttf, "Apache-2.0")], [Ttf]));

        Codes(findings).ShouldBe(["DEP011"]);
        findings[0].File.ShouldBe(Manifest);
        findings[0].Text.ShouldContain("records licence 'OFL-1.1'");
        findings[0].Text.ShouldContain("declares 'Apache-2.0'");
    }

    [Fact]
    public void DEP014_a_declared_path_that_is_not_in_the_tree_fails()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Asset("Contoso", "OFL-1.1", Ttf)),
            Inventory([], [Row("Contoso", Ttf, "OFL-1.1")], []));

        Codes(findings).ShouldBe(["DEP014"]);
        findings[0].File.ShouldBe("spec/dependency-policy.json");
        findings[0].Text.ShouldContain(Ttf);
    }

    [Fact]
    public void DEP015_a_vendorable_binary_no_entry_declares_fails()
    {
        // The inverse check, and the one that keeps the section from rotting: a `vendoredAssets`
        // nobody is forced to update stops describing the tree in one commit.
        IReadOnlyList<Finding> findings = Evaluate(Policy(), Inventory([], [], [Ttf]));

        Codes(findings).ShouldBe(["DEP015"]);
        findings[0].File.ShouldBe(Ttf);

        // The message lists the sweep's extensions, and it renders them from
        // VendorableExtensions rather than from a literal — so the assertion is written that way
        // too. A hardcoded ".otf / .ttc / .ttf" here is what made widening the list to .icc
        // (ADR-016) red this test, which is right, but the *next* widening should not have to.
        findings[0].Text.ShouldContain(
            string.Join(" / ", VendoredAssetScanner.VendorableExtensions),
            Case.Sensitive);
    }

    [Fact]
    public void DEP015_covers_a_colour_profile_and_not_only_a_font()
    {
        // The widening ADR-016 made, asserted rather than assumed. FS-07 §7 row 3 vendors an .icc
        // under src/, and until the sweep recognised the extension that file could have shipped
        // with no policy entry, no licence, no evidence and no ADR while this gate printed exactly
        // what it prints for a clean tree — the same present-and-inert failure mode
        // RealRepositoryTests guards the interop ban against.
        const string Profile = "src/Rendlio.Render.Pdf/Assets/Icc/Contoso-sRGB.icc";

        IReadOnlyList<Finding> findings = Evaluate(Policy(), Inventory([], [], [Profile]));

        Codes(findings).ShouldBe(["DEP015"]);
        findings[0].File.ShouldBe(Profile);
    }

    [Fact]
    public void DEP015_does_not_fire_for_a_binary_another_component_declares()
    {
        // Declared by SOME entry is enough — the check is about coverage, not about which component
        // owns which file.
        Evaluate(
            Policy(Asset("Contoso", "OFL-1.1", Ttf), Asset("Fabrikam", "OFL-1.1", "src/Other/F.ttf")),
            Inventory(
                [Ttf, "src/Other/F.ttf"],
                [Row("Contoso", Ttf, "OFL-1.1"), Row("Fabrikam", "src/Other/F.ttf", "OFL-1.1")],
                [Ttf, "src/Other/F.ttf"]))
            .ShouldBeEmpty();
    }

    [Fact]
    public void DEP016_a_declared_path_with_no_manifest_row_fails()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Asset("Contoso", "OFL-1.1", Ttf)),
            Inventory([Ttf], [], [Ttf]));

        Codes(findings).ShouldBe(["DEP016"]);
        findings[0].File.ShouldBe("spec/dependency-policy.json");
        findings[0].Text.ShouldContain("has no row in " + Manifest);
    }

    [Fact]
    public void DEP016_a_manifest_row_the_policy_does_not_declare_fails()
    {
        // The other direction. Without it the SBOM could describe files the gate never checked, or
        // the gate could check files the SBOM never describes, and neither would be visible.
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Asset("Contoso", "OFL-1.1", Ttf)),
            Inventory([Ttf], [Row("Contoso", Ttf, "OFL-1.1"), Row("Contoso", "src/x/Extra.ttf", "OFL-1.1")], [Ttf]));

        Codes(findings).ShouldBe(["DEP016"]);
        findings[0].File.ShouldBe(Manifest);
        findings[0].Text.ShouldContain("src/x/Extra.ttf");
    }

    [Fact]
    public void A_row_belonging_to_another_component_is_not_this_entrys_row()
    {
        // Rows are matched to entries by the manifest's `name` column, which is the entry id. One
        // manifest describing several components (the committed one describes Carlito, Caladea and
        // ADR-018's LiberationBundled, Selawik and Gelasio) must not let one component's rows
        // satisfy another's declarations.
        Codes(Evaluate(
            Policy(Asset("Contoso", "OFL-1.1", Ttf)),
            Inventory([Ttf], [Row("Fabrikam", Ttf, "OFL-1.1")], [Ttf]))).ShouldBe(["DEP016", "DEP016"]);
    }

    // ---- The policy schema ----

    [Fact]
    public void A_vendored_entry_loads_every_field()
    {
        DependencyPolicy policy = PolicyLoader.Parse(Json(VendoredJson)).Policy.ShouldNotBeNull();

        VendoredAsset asset = policy.VendoredAssets.ShouldHaveSingleItem();
        asset.Id.ShouldBe("Contoso");
        asset.Licence.ShouldBe("OFL-1.1");
        asset.Manifest.ShouldBe(Manifest);
        asset.Paths.ShouldBe([Ttf]);
        asset.Evidence.ShouldBe("acceptance fixture: OFL 1.1 read from the vendored text, not a real component");
        asset.Why.ShouldBe("fixture");
    }

    [Fact]
    public void A_missing_vendored_assets_section_is_rejected()
    {
        // Required, and allowed to be empty. A repo that vendors nothing says so with `[]`; a
        // section deleted along with the components it described must not read as a return to no
        // coverage at all.
        PolicyLoader.Result result = PolicyLoader.Parse(Json(null));

        result.Policy.ShouldBeNull();
        result.Findings.ShouldContain(finding =>
            finding.Text.Contains("missing or empty required field 'vendoredAssets'", StringComparison.Ordinal));
    }

    [Fact]
    public void An_empty_vendored_assets_section_is_accepted()
    {
        DependencyPolicy policy = PolicyLoader.Parse(Json("")).Policy.ShouldNotBeNull();

        policy.VendoredAssets.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("id")]
    [InlineData("licence")]
    [InlineData("manifest")]
    [InlineData("evidence")]
    [InlineData("paths")]
    public void A_vendored_entry_missing_a_mandatory_field_is_rejected(string field)
    {
        // `evidence` is the FS-00 §5 recorded-licence-check requirement in machine form, and a font
        // file carries no SPDX expression in its bytes, so it can be admitted no other way.
        string json = Json(VendoredJson.Replace($"\"{field}\":", "\"why\":", StringComparison.Ordinal));

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains($"vendoredAssets", StringComparison.Ordinal)
            && finding.Text.Contains($"required field '{field}'", StringComparison.Ordinal));
    }

    [Fact]
    public void An_unknown_field_on_a_vendored_entry_is_rejected()
    {
        string json = Json(VendoredJson.Replace("\"why\": \"fixture\"", "\"sha256\": \"deadbeef\"", StringComparison.Ordinal));

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("vendoredAssets 'Contoso': unknown field 'sha256'", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_and_out_of_order_vendored_ids_are_rejected()
    {
        // Same rule the other two sections carry: ids in ordinal order with no duplicates, so
        // vendoring a component is a one-entry diff.
        Findings(Json(VendoredJson + "," + VendoredJson)).ShouldContain(finding =>
            finding.Text.Contains("vendoredAssets lists 'Contoso' twice", StringComparison.Ordinal));

        Findings(Json(VendoredJson + "," + VendoredJson.Replace("\"Contoso\"", "\"Alpha\"", StringComparison.Ordinal)))
            .ShouldContain(finding =>
                finding.Text.Contains("vendoredAssets 'Alpha' is out of order", StringComparison.Ordinal));
    }

    // ---- The scanner, against a real tree ----

    [Fact]
    public void The_scanner_finds_a_declared_file_and_reads_its_manifest_row()
    {
        using TestRepo repo = Tree();

        VendoredAssetScanner.Result result = VendoredAssetScanner.Scan(
            repo.Root,
            Policy(Asset("Contoso", "OFL-1.1", Ttf)));

        result.Unreadable.ShouldBeFalse();
        result.Findings.ShouldBeEmpty();
        result.Inventory.Files.ShouldBe([Ttf]);
        result.Inventory.VendorableBinaries.ShouldBe([Ttf]);

        VendoredFile row = result.Inventory.ManifestRows.ShouldHaveSingleItem();
        row.Component.ShouldBe("Contoso");
        row.Path.ShouldBe(Ttf, "a manifest row's `file` is relative to the manifest, not to the repo root");
        row.Sha256.ShouldBe("00ff");
        row.Version.ShouldBe("1.104");
    }

    [Fact]
    public void A_declared_path_whose_case_does_not_match_the_file_is_not_found()
    {
        // This is the whole reason the scanner lists directories instead of calling File.Exists.
        // On Windows File.Exists answers TRUE here and on the Linux runner FALSE, so a case-only
        // drift in the policy would pass every local gate and red CI after the merge — the
        // docs/DEVELOPMENT.md §6 row-2 failure, in the one gate that reads paths out of a
        // committed file. Comparing ordinally makes the two platforms agree, and this test asserts
        // the same thing on both.
        using TestRepo repo = Tree();
        string miscased = Ttf.Replace("Contoso-Regular", "contoso-regular", StringComparison.Ordinal);

        VendoredAssetScanner.Result result = VendoredAssetScanner.Scan(
            repo.Root,
            Policy(Asset("Contoso", "OFL-1.1", miscased)));

        result.Inventory.Files.ShouldBeEmpty();
        Codes(PolicyEvaluator.EvaluateMergeable(
            Policy(Asset("Contoso", "OFL-1.1", miscased)),
            result.Inventory,
            NativeInventory.Empty)).ShouldContain("DEP014");
    }

    [Fact]
    public void The_binary_sweep_skips_build_output_and_looks_only_under_src()
    {
        // A copy of a vendored file in bin/ is the same bytes with no provenance of its own, and
        // reporting it would make the finding depend on whether the tree had been built. A font in
        // a test fixture is out of scope for a different reason: DEP015 is about what SHIPS.
        using TestRepo repo = Tree();
        repo.Write("src/Rendlio.Text/bin/Debug/net10.0/Copied.ttf", "x");
        repo.Write("src/Rendlio.Text/obj/Debug/Staged.otf", "x");
        repo.Write("tests/Rendlio.Text.Tests/Fixture.ttf", "x");
        repo.Write("src/Rendlio.Text/Assets/Fonts/Late.OTF", "x");

        VendoredAssetScanner
            .FindVendorableBinaries(repo.Root)
            .ShouldBe([Ttf, "src/Rendlio.Text/Assets/Fonts/Late.OTF"], "a .OTF is the same undeclared component as a .otf");
    }

    [Fact]
    public void A_malformed_manifest_is_DEP001_rather_than_a_verdict()
    {
        // The manifest is an input, so a file the tool half-understands stops the run: the same
        // convention as an unparseable lock file. A verdict computed from a manifest it could not
        // read would report "clean" about files it never saw.
        using TestRepo repo = Tree();
        repo.Write(Manifest, """{ "manifestVersion": 1 }""");

        VendoredAssetScanner.Result result = VendoredAssetScanner.Scan(
            repo.Root,
            Policy(Asset("Contoso", "OFL-1.1", Ttf)));

        result.Unreadable.ShouldBeTrue();
        result.Findings.ShouldHaveSingleItem().Text.ShouldBe(
            $"DEP001: {Manifest}: not a vendored-asset manifest: no 'components' array at the document root");
    }

    [Fact]
    public void An_absent_manifest_is_DEP001_rather_than_a_verdict()
    {
        using TestRepo repo = Tree();
        File.Delete(repo.Absolute(Manifest));

        VendoredAssetScanner.Result result = VendoredAssetScanner.Scan(
            repo.Root,
            Policy(Asset("Contoso", "OFL-1.1", Ttf)));

        result.Unreadable.ShouldBeTrue();
        result.Findings.ShouldHaveSingleItem().Code.ShouldBe("DEP001");
    }

    // ---- End to end, the way CI runs it ----

    [Fact]
    public void An_undeclared_font_in_a_real_tree_fails_the_gate_with_exit_1()
    {
        // The DoD in one test: vendoring a font binary and not declaring it is a red build, through
        // the same Program.Run path build.yml drives.
        using TestRepo repo = Tree(vendored: "");

        ToolRun run = repo.Run("check", "--no-nuspec-check");

        run.ExitCode.ShouldBe(1, run.Stderr);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith($"DEP015: {Ttf}:");
        run.Stdout.ShouldBe("licence-gate: 1 error(s) — dependency policy violated\n");
    }

    [Fact]
    public void A_declared_font_in_a_real_tree_passes_the_gate()
    {
        using TestRepo repo = Tree();

        ToolRun run = repo.Run("check", "--no-nuspec-check");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldContain("1 vendored files declared");
    }

    [Fact]
    public void A_disallowed_vendored_licence_in_a_real_tree_fails_the_gate_with_exit_1()
    {
        using TestRepo repo = Tree(vendored: VendoredJson
            .Replace("\"licence\": \"OFL-1.1\"", "\"licence\": \"GPL-3.0-only\"", StringComparison.Ordinal));
        repo.Write(Manifest, ManifestJson("GPL-3.0-only"));

        ToolRun run = repo.Run("check", "--no-nuspec-check");

        run.ExitCode.ShouldBe(1, run.Stderr);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith(
            "DEP005: spec/dependency-policy.json: vendoredAssets 'Contoso': licence 'GPL-3.0-only'");
    }

    // ---- Fixtures ----

    private const string VendoredJson = """
        {
              "id": "Contoso",
              "licence": "OFL-1.1",
              "manifest": "src/Rendlio.Text/Assets/manifest.json",
              "paths": ["src/Rendlio.Text/Assets/Fonts/Contoso-Regular.ttf"],
              "evidence": "acceptance fixture: OFL 1.1 read from the vendored text, not a real component",
              "why": "fixture"
            }
        """;

    /// <summary>A repo holding one vendored font, its manifest, and a policy that declares it.</summary>
    private static TestRepo Tree(string? vendored = VendoredJson)
    {
        var repo = TestRepo.WithPolicy(Json(vendored));
        repo.Write(Message.PinsRelativePath, "<Project />");
        repo.Write("src/Rendlio.Text/packages.lock.json", """{ "version": 2, "dependencies": { "net10.0": {} } }""");
        repo.Write(Ttf, "not really a font");
        repo.Write(Manifest, ManifestJson("OFL-1.1"));
        return repo;
    }

    private static string ManifestJson(string licence) => $$"""
        {
          "manifestVersion": 1,
          "components": [
            {
              "kind": "font",
              "name": "Contoso",
              "version": "1.104",
              "licence": "{{licence}}",
              "supplier": "Contoso Fonts",
              "originator": "A Designer",
              "copyright": "Copyright 2013 The Contoso Project Authors",
              "upstreamUrl": "https://example.invalid/contoso",
              "upstreamCommit": "0123456789abcdef0123456789abcdef01234567",
              "upstreamPath": "ofl/contoso/Contoso-Regular.ttf",
              "file": "Fonts/Contoso-Regular.ttf",
              "sha256": "00ff"
            }
          ]
        }
        """;

    /// <summary>A policy with the given <c>vendoredAssets</c> body — <see langword="null"/> omits the section.</summary>
    private static string Json(string? vendored) => $$"""
        {
          "version": 1,
          "allowedLicences": ["Apache-2.0", "BSD-3-Clause", "MIT", "OFL-1.1"],
          "bannedLicencePatterns": ["AGPL-*", "GPL-*", "LGPL-*", "Proprietary"],
          "bannedPackagePatterns": ["iText*"],
          "ciOnlyTools": [
            { "id": "veraPDF", "patterns": ["*verapdf*"], "licence": "GPL-3.0-or-later", "evidence": "FS-00 §5: CI-only" }
          ],
        {{(vendored is null ? "" : $"  \"vendoredAssets\": [{vendored}],")}}
          "nativeComponents": [],
          "packagedNatives": [],
          "packages": []
        }
        """;

    private static IReadOnlyList<Finding> Evaluate(DependencyPolicy policy, VendoredInventory vendored) =>
        PolicyEvaluator.Evaluate(
            policy,
            DependencyGraph.Empty,
            new Dictionary<string, NuspecLicence>(StringComparer.Ordinal),
            requireNuspec: false,
            vendored,
            NativeInventory.Empty);

    private static IReadOnlyList<Finding> Findings(string json)
    {
        PolicyLoader.Result result = PolicyLoader.Parse(json);
        result.Policy.ShouldBeNull();
        return result.Findings;
    }

    private static string[] Codes(IEnumerable<Finding> findings) => [.. findings.Select(finding => finding.Code)];

    private static DependencyPolicy Policy(params VendoredAsset[] assets) =>
        new(
            ["Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "MIT", "OFL-1.1"],
            ["AGPL-*", "GPL-*", "LGPL-*", "Proprietary", "SSPL-*"],
            ["*GPL*", "HyperFormula*", "iText*"],
            [],
            assets,
            [],
            []);

    private static VendoredAsset Asset(string id, string licence, params string[] paths) =>
        new(id, licence, Manifest, paths, "test fixture evidence", null);

    private static VendoredInventory Inventory(
        string[] files,
        VendoredFile[] rows,
        string[] binaries) => new(files, rows, binaries);

    private static VendoredFile Row(string component, string path, string licence) =>
        new(
            component,
            Manifest,
            path,
            "1.0",
            licence,
            "Contoso Fonts",
            "A Designer",
            "Copyright",
            "https://example.invalid",
            "0",
            path,
            "00ff");
}
