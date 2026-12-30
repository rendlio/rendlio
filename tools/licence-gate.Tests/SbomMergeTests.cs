using System.Text.Json;
using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// The <c>sbom-merge</c> verb (README §4, §10). <c>dotnet-CycloneDX</c> enumerates the NuGet graph,
/// so a vendored font appears in nothing it writes; this is the step that puts the declared
/// components into the artifact, and these tests are what stop it from writing a BOM that says less
/// than it appears to.
/// <para>
/// Every run goes through <see cref="Program.Run"/> over a temp tree, so the argument parsing, the
/// policy load, the manifest read, the rules and the file write are all in the path — the same way
/// <c>build.yml</c> invokes it.
/// </para>
/// </summary>
public sealed class SbomMergeTests
{
    private const string Ttf = "src/Rendlio.Text/Assets/Fonts/Contoso-Regular.ttf";
    private const string Otf = "src/Rendlio.Text/Assets/Fonts/Contoso-Bold.otf";
    private const string Manifest = "src/Rendlio.Text/Assets/manifest.json";
    private const string Bom = "artifacts/sbom/rendlio.sbom.json";
    private const string Sha = "f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595";

    [Fact]
    public void Every_declared_file_becomes_a_component_carrying_the_manifests_own_hash()
    {
        using TestRepo repo = Tree();

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldBe(
            "licence-gate: merged 1 vendored component(s), 2 file(s), 0 native component(s), "
            + $"0 crate(s), 0 part(s) of prebuilt libraries, into {Bom}\n");

        JsonElement component = Vendored(repo).Single(candidate => Name(candidate) == Ttf);
        component.GetProperty("type").GetString().ShouldBe("file");
        component.GetProperty("bom-ref").GetString().ShouldBe("vendored-asset:" + Ttf);
        component.GetProperty("version").GetString().ShouldBe("1.104");
        component.GetProperty("copyright").GetString().ShouldBe("Copyright 2013 The Contoso Project Authors");
        component.GetProperty("author").GetString().ShouldBe("A Designer");
        component.GetProperty("supplier").GetProperty("name").GetString().ShouldBe("Contoso Fonts");
        component.GetProperty("licenses")[0].GetProperty("license").GetProperty("id").GetString().ShouldBe("OFL-1.1");

        // The hash is READ from the manifest, never recomputed here: one source in the repo for the
        // value a consumer verifies against the shipped bytes (ADR-011).
        JsonElement hash = component.GetProperty("hashes")[0];
        hash.GetProperty("alg").GetString().ShouldBe("SHA-256");
        hash.GetProperty("content").GetString().ShouldBe(Sha);
    }

    [Fact]
    public void The_upstream_coordinates_travel_with_the_component()
    {
        // A component with no provenance is a filename and a hash. The repository goes in
        // externalReferences and the exact commit and path in properties, which is where CycloneDX
        // puts coordinates it has no typed field for — machine-readable rather than prose.
        using TestRepo repo = Tree();

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        JsonElement component = Vendored(repo).Single(candidate => Name(candidate) == Ttf);
        JsonElement reference = component.GetProperty("externalReferences")[0];
        reference.GetProperty("type").GetString().ShouldBe("vcs");
        reference.GetProperty("url").GetString().ShouldBe("https://example.invalid/contoso");
        reference.GetProperty("comment").GetString().ShouldBe(
            "ofl/contoso/Contoso-Regular.ttf at 0123456789abcdef0123456789abcdef01234567");

        Property(component, "rendlio:vendored:component").ShouldBe("Contoso");
        Property(component, "rendlio:vendored:upstreamCommit").ShouldBe("0123456789abcdef0123456789abcdef01234567");
        Property(component, "rendlio:vendored:upstreamPath").ShouldBe("ofl/contoso/Contoso-Regular.ttf");
    }

    [Fact]
    public void The_generators_own_components_are_left_alone()
    {
        // The merge adds; it is not a rewrite of the BOM. Losing the NuGet graph while gaining ten
        // fonts would be a worse artifact than the one it replaced.
        using TestRepo repo = Tree();

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        JsonElement bom = Read(repo);
        bom.GetProperty("specVersion").GetString().ShouldBe("1.6");
        bom.GetProperty("components").EnumerateArray().Count().ShouldBe(3);
        bom.GetProperty("components")[0].GetProperty("name").GetString().ShouldBe("SkiaSharp");
    }

    [Fact]
    public void Two_merges_produce_the_same_bytes()
    {
        // Idempotent by bom-ref: the second run removes what the first wrote before appending the
        // current set, so re-running the step — or running it over a BOM that already carries an
        // older declaration — converges instead of doubling.
        using TestRepo repo = Tree();

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);
        byte[] first = File.ReadAllBytes(repo.Absolute(Bom));
        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        File.ReadAllBytes(repo.Absolute(Bom)).ShouldBe(first);
        Vendored(repo).Length.ShouldBe(2);
    }

    [Fact]
    public void The_merged_document_is_utf8_with_no_bom_lf_endings_and_one_final_newline()
    {
        // Two_merges_produce_the_same_bytes cannot see any of this: both of its runs are on the
        // same machine, so a writer emitting CRLF here and LF on the runner still agrees with
        // itself. And the newline is not the writer's choice to make by default — WriteIndented
        // takes it from Environment.NewLine — so without the normalisation in SbomMerge the same
        // policy and the same manifest produce two different files on the two platforms this
        // project builds on. That matters more here than for a source file: release.yml
        // sha256sums this artifact and cosign signs the result, so its bytes ARE the attestation.
        // A leading UTF-8 BOM is the same class of drift, and it also puts three bytes in front of
        // the `{` that some jq builds refuse to parse — which would fail the SBOM step's own
        // assertion for a reason no message would explain.
        using TestRepo repo = Tree();

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        byte[] written = File.ReadAllBytes(repo.Absolute(Bom));

        written.Length.ShouldBeGreaterThan(3);
        written[0].ShouldBe((byte)'{', "the document starts with a UTF-8 BOM rather than with JSON");
        written.ShouldNotContain((byte)'\r', "the merged BOM carries CRLF, so the Linux runner and this box disagree");
        written[^1].ShouldBe((byte)'\n', "no final newline");
        written[^2].ShouldNotBe((byte)'\n', "more than one final newline");

        // Not vacuous: a single-line document would satisfy "no CR" by having no line breaks at
        // all, and the artifact a human diffs across two builds is the indented one.
        written.Count(character => character == (byte)'\n').ShouldBeGreaterThan(10);
    }

    [Fact]
    public void A_non_ascii_manifest_field_survives_the_round_trip()
    {
        // Carlito's originator in the committed manifest is "Łukasz Dziedzic", so this is the real
        // shape of the real data, not a contrived one: the merge reads a UTF-8 manifest and writes
        // a UTF-8 bill of materials, and an encoding mistake anywhere along that path turns an
        // attribution — the thing OFL §1 requires the artifact to carry — into mojibake in the
        // file a consumer audits.
        using TestRepo repo = Tree();
        repo.Write(Manifest, ManifestJson.Replace("A Designer", "Łukasz Dziedzic", StringComparison.Ordinal));

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        // Counted first: ShouldAllBe over an empty array is a pass, and a merge that wrote nothing
        // is exactly what this test would otherwise not notice.
        JsonElement[] merged = Vendored(repo);
        merged.Length.ShouldBe(2);
        merged.ShouldAllBe(component => component.GetProperty("author").GetString() == "Łukasz Dziedzic");
    }

    [Fact]
    public void A_component_the_policy_no_longer_declares_is_dropped_on_the_next_merge()
    {
        using TestRepo repo = Tree();
        repo.Write(Bom, BomJson("""
            ,
            {
              "type": "file",
              "bom-ref": "vendored-asset:src/Rendlio.Text/Assets/Fonts/Gone-Regular.ttf",
              "name": "src/Rendlio.Text/Assets/Fonts/Gone-Regular.ttf"
            }
            """));

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        Vendored(repo).Select(Name).ShouldBe([Otf, Ttf]);
    }

    [Fact]
    public void A_bom_with_no_components_array_gets_one()
    {
        using TestRepo repo = Tree();
        repo.Write(Bom, """{ "bomFormat": "CycloneDX", "specVersion": "1.6", "version": 1 }""");

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        Vendored(repo).Length.ShouldBe(2);
    }

    [Fact]
    public void The_components_are_written_in_a_deterministic_order()
    {
        // (component id, path) ordinal order. Determinism is what makes two runs of the step
        // diffable — FS-00 §3 R4 pointed at the artifact rather than at engine output.
        using TestRepo repo = Tree();

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        Vendored(repo).Select(Name).ShouldBe([Otf, Ttf]);
    }

    [Fact]
    public void A_file_that_is_not_a_cyclonedx_document_is_DEP001_and_exit_2()
    {
        // Exit 2 beats exit 1: nothing was merged, so there is no verdict to report about what the
        // BOM contains. Same convention as an unparseable lock file.
        using TestRepo repo = Tree();
        repo.Write(Bom, """{ "spdxVersion": "SPDX-2.3", "packages": [] }""");

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(2);
        run.Findings.ShouldHaveSingleItem().ShouldBe(
            $"DEP001: {Bom}: not a CycloneDX document: no \"bomFormat\": \"CycloneDX\" at the document root");
        run.Stdout.ShouldBe("licence-gate: 1 error(s) — an input could not be read, so no verdict was reached\n");
    }

    [Fact]
    public void A_bomFormat_that_is_not_a_string_is_DEP001_rather_than_a_crash()
    {
        // Every other shape error in this verb is a deliberate DEP001 naming the offending path, and
        // a key of the wrong JSON type is a malformed document like any other. Asking for it with
        // GetValue<string>() would instead throw past the verb into Program.Run's catch-all, so a bad
        // input file would come back as exit 4 and a stack trace.
        using TestRepo repo = Tree();
        repo.Write(Bom, """{ "bomFormat": 7, "components": [] }""");

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(2);
        run.Findings.ShouldHaveSingleItem().ShouldBe(
            $"DEP001: {Bom}: not a CycloneDX document: no \"bomFormat\": \"CycloneDX\" at the document root");
    }

    [Fact]
    public void A_component_whose_bom_ref_is_not_a_string_is_left_where_it_stands()
    {
        // The idempotency sweep asks every existing component whether its bom-ref is one this verb
        // wrote. One carrying a number there is not — it belongs to whoever put it in the BOM, and
        // the answer has to be "no", not an exception thrown while looking.
        using TestRepo repo = Tree();
        repo.Write(Bom, BomJson("""
            ,
            { "type": "library", "bom-ref": 7, "name": "Odd" }
            """));

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(0, run.Stderr);
        Read(repo).GetProperty("components").EnumerateArray().Select(Name).ShouldBe(["SkiaSharp", "Odd", Otf, Ttf]);
    }

    [Fact]
    public void Malformed_json_is_DEP001_and_exit_2()
    {
        using TestRepo repo = Tree();
        repo.Write(Bom, "{ not json");

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(2);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith($"DEP001: {Bom}: not a CycloneDX document:");
    }

    [Fact]
    public void A_missing_bom_is_DEP001_and_exit_2()
    {
        using TestRepo repo = Tree();
        File.Delete(repo.Absolute(Bom));

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(2);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith($"DEP001: cannot read {Bom}:");
    }

    [Fact]
    public void A_policy_the_gate_would_reject_stops_the_merge_and_leaves_the_bom_untouched()
    {
        // FS-06's hard rule pointed at the artifact: a component that cannot be represented is
        // reported, never dropped. The undeclared .otf here would be missing from the BOM, and a BOM
        // that silently omits a shipped third-party binary is worse than one that never claimed to
        // cover it.
        using TestRepo repo = Tree(declaredPaths: $"[\"{Ttf}\"]");
        byte[] before = File.ReadAllBytes(repo.Absolute(Bom));

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(finding => finding.StartsWith($"DEP015: {Otf}:", StringComparison.Ordinal));
        run.Stdout.ShouldContain("dependency policy violated");
        File.ReadAllBytes(repo.Absolute(Bom)).ShouldBe(before);
    }

    [Fact]
    public void The_merge_verb_requires_a_target()
    {
        ToolRun run = TestRepo.RunRaw(["sbom-merge", "--repo-root", RepoRoot.Path]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe(
            "usage: sbom-merge requires --sbom <path to the CycloneDX json the vendored and native "
            + "components are merged into>\n");
    }

    [Fact]
    public void A_target_without_the_merge_verb_is_rejected()
    {
        // `check --sbom …` reads as "this run also produced the artifact" when it did not.
        ToolRun run = TestRepo.RunRaw(["check", "--sbom", Bom, "--repo-root", RepoRoot.Path]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: --sbom is only meaningful with the sbom-merge verb (this run is check)\n");
    }

    [Fact]
    public void The_target_option_needs_a_value()
    {
        ToolRun run = TestRepo.RunRaw(["sbom-merge", "--sbom"]);

        run.ExitCode.ShouldBe(3);
        run.Stderr.ShouldBe("usage: --sbom requires a value\n");
    }

    [Fact]
    public void This_repositorys_own_components_merge_into_a_real_generator_output()
    {
        // The invocation build.yml runs, against the committed policy and the committed manifest —
        // over a copy of what dotnet-CycloneDX writes, since the generator itself is a CI-only tool.
        // The FS-06 §2 files and the FS-07 §7 row 3 profile are the whole point of the step, so the
        // count AND the licence set are asserted from the policy rather than written down: the
        // claim is that the merged BOM says what the policy says, and a literal here just records
        // which components happened to be vendored the day it was typed (it said ["OFL-1.1"] until
        // ADR-016 added a CC0 one).
        using var scratch = TestRepo.Create();
        scratch.Write(Bom, BomJson(""));

        ToolRun run = TestRepo.RunRaw(
            ["sbom-merge", "--sbom", scratch.Absolute(Bom), "--repo-root", RepoRoot.Path]);

        run.ExitCode.ShouldBe(0, run.Stderr);

        DependencyPolicy policy = PolicyLoader.Load(RepoRoot.Path).Policy.ShouldNotBeNull();
        int declared = policy.VendoredAssets.Sum(asset => asset.Paths.Count);
        declared.ShouldBeGreaterThan(0, "the committed policy declares no vendored files, so this asserts nothing");

        JsonElement[] merged = VendoredIn(Parse(scratch.Absolute(Bom)));
        merged.Length.ShouldBe(declared);
        merged.ShouldAllBe(component => component.GetProperty("hashes")[0].GetProperty("content").GetString()!.Length == 64);
        // The merged components must carry the policy's own SPDX ids — that agreement is DEP011's
        // whole subject. No custom message: the string-collection ShouldBe overload takes a `Case`
        // in that position, so one binds there instead and the call does not compile.
        string?[] mergedLicences =
        [
            .. merged
                .Select(component => component.GetProperty("licenses")[0].GetProperty("license").GetProperty("id").GetString())
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        mergedLicences.ShouldBe(
            [.. policy.VendoredAssets.Select(asset => asset.Licence).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
    }

    // ---- Fixtures ----

    /// <summary>A repo with one vendored component of two files, its manifest, and a generator BOM.</summary>
    private static TestRepo Tree(string? declaredPaths = null)
    {
        var repo = TestRepo.WithPolicy(PolicyJson(declaredPaths ?? $"[\"{Otf}\", \"{Ttf}\"]"));
        repo.Write(Message.PinsRelativePath, "<Project />");
        repo.Write("src/Rendlio.Text/packages.lock.json", """{ "version": 2, "dependencies": { "net10.0": {} } }""");
        repo.Write(Ttf, "not really a font");
        repo.Write(Otf, "not really a font either");
        repo.Write(Manifest, ManifestJson);
        repo.Write(Bom, BomJson(""));
        return repo;
    }

    private static string PolicyJson(string paths) => $$"""
        {
          "version": 1,
          "allowedLicences": ["Apache-2.0", "MIT", "OFL-1.1"],
          "bannedLicencePatterns": ["AGPL-*", "GPL-*", "LGPL-*"],
          "bannedPackagePatterns": ["iText*"],
          "ciOnlyTools": [
            { "id": "veraPDF", "patterns": ["*verapdf*"], "licence": "GPL-3.0-or-later", "evidence": "FS-00 §5: CI-only" }
          ],
          "vendoredAssets": [
            {
              "id": "Contoso",
              "licence": "OFL-1.1",
              "manifest": "{{Manifest}}",
              "paths": {{paths}},
              "evidence": "acceptance fixture: OFL 1.1 read from the vendored text, not a real component"
            }
          ],
          "nativeComponents": [],
          "packagedNatives": [],
          "packages": []
        }
        """;

    private static string ManifestJson => $$"""
        {
          "manifestVersion": 1,
          "components": [
            {
              "name": "Contoso",
              "version": "1.104",
              "licence": "OFL-1.1",
              "supplier": "Contoso Fonts",
              "originator": "A Designer",
              "copyright": "Copyright 2013 The Contoso Project Authors",
              "upstreamUrl": "https://example.invalid/contoso",
              "upstreamCommit": "0123456789abcdef0123456789abcdef01234567",
              "upstreamPath": "ofl/contoso/Contoso-Regular.ttf",
              "file": "Fonts/Contoso-Regular.ttf",
              "sha256": "{{Sha}}"
            },
            {
              "name": "Contoso",
              "version": "1.104",
              "licence": "OFL-1.1",
              "supplier": "Contoso Fonts",
              "originator": "A Designer",
              "copyright": "Copyright 2013 The Contoso Project Authors",
              "upstreamUrl": "https://example.invalid/contoso",
              "upstreamCommit": "0123456789abcdef0123456789abcdef01234567",
              "upstreamPath": "ofl/contoso/Contoso-Bold.otf",
              "file": "Fonts/Contoso-Bold.otf",
              "sha256": "{{Sha}}"
            }
          ]
        }
        """;

    /// <summary>A CycloneDX document shaped like what the pinned generator writes.</summary>
    private static string BomJson(string extraComponents) => $$"""
        {
          "bomFormat": "CycloneDX",
          "specVersion": "1.6",
          "serialNumber": "urn:uuid:00000000-0000-0000-0000-000000000000",
          "version": 1,
          "metadata": { "timestamp": "2026-08-25T00:00:00Z" },
          "components": [
            { "type": "library", "bom-ref": "pkg:nuget/SkiaSharp@3.119.0", "name": "SkiaSharp", "version": "3.119.0" }{{extraComponents}}
          ]
        }
        """;

    private static JsonElement Read(TestRepo repo) => Parse(repo.Absolute(Bom));

    private static JsonElement Parse(string path) =>
        JsonDocument.Parse(File.ReadAllBytes(path)).RootElement.Clone();

    private static JsonElement[] Vendored(TestRepo repo) => VendoredIn(Read(repo));

    private static JsonElement[] VendoredIn(JsonElement bom) =>
    [
        .. bom
            .GetProperty("components")
            .EnumerateArray()
            .Where(component => component.GetProperty("bom-ref").GetString()!
                .StartsWith("vendored-asset:", StringComparison.Ordinal)),
    ];

    private static string Name(JsonElement component) => component.GetProperty("name").GetString()!;

    private static string? Property(JsonElement component, string name) =>
        component
            .GetProperty("properties")
            .EnumerateArray()
            .Single(property => property.GetProperty("name").GetString() == name)
            .GetProperty("value")
            .GetString();
}
