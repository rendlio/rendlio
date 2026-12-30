using System.Text.Json;
using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// The native half of the gate (README §3, §5, §10, §11; FS-11 §5, FS-12 §15.1). Every rule is
/// pinned twice, the way the vendored half is: once on a synthetic policy through the pure
/// evaluator, so a regression says which rule broke, and once through the real readers on a temp
/// tree, so the answers being asserted are the ones the filesystem gave.
/// <para>
/// This repo declares no native component today — the first crate tree arrives with the shim
/// ADR-019 decided the engine for — so these are the tests that make the section mean something
/// before it has an occupant. The end-to-end rows below build a crate tree in a temp repo and run
/// the gate over it exactly as CI does.
/// </para>
/// </summary>
public sealed class NativeComponentTests
{
    private const string Lock = "native/contoso-shim/Cargo.lock";
    private const string Snapshot = "native/contoso-shim/cargo-licences.json";
    private const string Id = "contoso-shim";

    // ---- The rules, on a synthetic policy ----

    [Fact]
    public void A_component_whose_lock_snapshot_and_attestation_agree_produces_no_findings()
    {
        Evaluate(Policy(Component(Crate("serde", "1.0.229", "MIT"))), Clean("serde", "1.0.229", "MIT OR Apache-2.0"))
            .ShouldBeEmpty();
    }

    [Fact]
    public void DEP004_a_component_licence_outside_the_allowed_list_fails()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Component(Crate("serde", "1.0.229", "MIT")) with { Licence = "EPL-2.0" }),
            Clean("serde", "1.0.229", "MIT OR Apache-2.0"));

        Codes(findings).ShouldBe(["DEP004"]);
        findings[0].File.ShouldBe("spec/dependency-policy.json");
        findings[0].Text.ShouldContain($"nativeComponents '{Id}'");
    }

    [Theory]
    [InlineData("GPL-3.0-only")]
    [InlineData("LGPL-2.1-or-later")]
    [InlineData("Proprietary")]
    public void DEP005_a_component_licence_in_a_banned_family_fails(string licence)
    {
        Codes(Evaluate(
            Policy(Component(Crate("serde", "1.0.229", "MIT")) with { Licence = licence }),
            Clean("serde", "1.0.229", "MIT OR Apache-2.0"))).ShouldBe(["DEP005"]);
    }

    [Fact]
    public void DEP004_a_crate_attested_with_a_licence_outside_the_allowed_list_fails()
    {
        // The case ADR-019 §Licence measured on a real tree: `zlib-rs` is `Zlib`, a permissive
        // licence that is NOT on FS-00 §5's list, and it enters Formualizer's default feature set
        // by two routes at once. The decision turns on four cargo features being off by name, so
        // the day one of them comes back this row is what says so.
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Component(Crate("zlib-rs", "0.6.7", "Zlib"))),
            Clean("zlib-rs", "0.6.7", "Zlib"));

        Codes(findings).ShouldBe(["DEP004"]);
        findings[0].Text.ShouldContain("crate 'zlib-rs' 0.6.7");
        findings[0].Text.ShouldContain("Zlib");
    }

    [Fact]
    public void DEP005_a_crate_attested_with_a_copyleft_licence_fails_naming_the_crate()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Component(Crate("contoso-gpl", "1.0.0", "GPL-3.0-only"))),
            Clean("contoso-gpl", "1.0.0", "GPL-3.0-only"));

        Codes(findings).ShouldBe(["DEP005"]);
        findings[0].Text.ShouldContain("crate 'contoso-gpl' 1.0.0");
        findings[0].Text.ShouldContain("banned family 'GPL-*'");
    }

    [Fact]
    public void A_conjunction_of_allowed_licences_is_accepted_and_one_banned_conjunct_is_not()
    {
        // `unicode-ident` is `(MIT OR Apache-2.0) AND Unicode-3.0` and is relied on as
        // `MIT AND Unicode-3.0` — both halves allow-listed, the Unicode one by ADR-017. A
        // conjunction grants only what ALL of its parts grant, so one banned conjunct bans the row
        // rather than being outvoted by the other.
        Evaluate(
            Policy(Component(Crate("unicode-ident", "1.0.24", "MIT AND Unicode-3.0"))),
            Clean("unicode-ident", "1.0.24", "(MIT OR Apache-2.0) AND Unicode-3.0"))
            .ShouldBeEmpty();

        Codes(Evaluate(
            Policy(Component(Crate("contoso-mixed", "1.0.0", "MIT AND GPL-3.0-only"))),
            Clean("contoso-mixed", "1.0.0", "MIT AND GPL-3.0-only"))).ShouldBe(["DEP005"]);
    }

    [Fact]
    public void DEP003_a_crate_the_lock_resolves_and_nothing_attests_fails()
    {
        // Fail-closed, exactly as an unrecorded NuGet package is. A crate the lock resolves and the
        // policy does not attest is a licence nobody recorded, shipping inside a binary.
        NativeComponent component = Component(Crate("serde", "1.0.229", "MIT"));
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(component),
            new NativeInventory(
                [Locked("serde", "1.0.229"), Locked("contoso-extra", "9.9.9")],
                [Row("serde", "1.0.229", "MIT"), Row("contoso-extra", "9.9.9", "MIT")],
                [Lock]));

        Codes(findings).ShouldBe(["DEP003"]);
        findings[0].File.ShouldBe(Lock);
        findings[0].Text.ShouldContain("crate 'contoso-extra' 9.9.9");
    }

    [Fact]
    public void DEP010_a_crate_attested_that_the_lock_does_not_resolve_fails()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Component(Crate("serde", "1.0.229", "MIT"), Crate("contoso-gone", "9.9.9", "MIT"))),
            Clean("serde", "1.0.229", "MIT"));

        Codes(findings).ShouldBe(["DEP010"]);
        findings[0].File.ShouldBe("spec/dependency-policy.json");
        findings[0].Text.ShouldContain("crate 'contoso-gone' 9.9.9");
    }

    [Fact]
    public void DEP011_a_snapshot_that_disagrees_with_the_attestation_fails()
    {
        // The relicensing check, one supply chain over: the crate's own expression against what the
        // policy attests. Which of the two is wrong is not for the gate to decide; that they
        // disagree is.
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Component(Crate("serde", "1.0.229", "MIT"))),
            Clean("serde", "1.0.229", "BSD-3-Clause"));

        Codes(findings).ShouldBe(["DEP011"]);
        findings[0].File.ShouldBe(Snapshot);
        findings[0].Text.ShouldContain("records licence 'MIT'");
        findings[0].Text.ShouldContain("declares 'BSD-3-Clause'");
    }

    [Fact]
    public void DEP012_a_crate_declaring_no_licence_expression_at_all_fails()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Component(Crate("serde", "1.0.229", "MIT"))),
            Clean("serde", "1.0.229", null));

        Codes(findings).ShouldBe(["DEP012"]);
        findings[0].File.ShouldBe(Snapshot);
    }

    [Fact]
    public void DEP017_a_cargo_lock_no_entry_names_fails()
    {
        // The inverse check, and the one that keeps the section from being a place to write things
        // down: `nativeComponents` is empty in this repo today, so this is the rule that turns the
        // other three on when the first crate tree arrives.
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(),
            new NativeInventory([], [], ["native/contoso-other/Cargo.lock"]));

        Codes(findings).ShouldBe(["DEP017"]);
        findings[0].File.ShouldBe("native/contoso-other/Cargo.lock");
        findings[0].Text.ShouldContain("FS-11 §5");
    }

    [Fact]
    public void DEP018_a_locked_crate_the_snapshot_does_not_carry_fails()
    {
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Component(Crate("serde", "1.0.229", "MIT"))),
            new NativeInventory([Locked("serde", "1.0.229")], [], [Lock]));

        Codes(findings).ShouldBe(["DEP018"]);
        findings[0].File.ShouldBe(Lock);
        findings[0].Text.ShouldContain("has no row in " + Snapshot);
    }

    [Fact]
    public void DEP018_a_snapshot_row_the_lock_does_not_resolve_fails()
    {
        // The other direction. Without it a snapshot could go stale and keep cross-checking a tree
        // that is no longer the one being built, and nothing would say so.
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(Component(Crate("serde", "1.0.229", "MIT"))),
            new NativeInventory(
                [Locked("serde", "1.0.229")],
                [Row("serde", "1.0.229", "MIT"), Row("contoso-stale", "0.1.0", "MIT")],
                [Lock]));

        Codes(findings).ShouldBe(["DEP018"]);
        findings[0].File.ShouldBe(Snapshot);
        findings[0].Text.ShouldContain("crate 'contoso-stale' 0.1.0");
    }

    [Fact]
    public void The_sweep_skips_build_output_and_nothing_under_docs()
    {
        // `docs/` is swept like the rest of the tree, because a crate tree has no fixed home and
        // "it is under docs/" is not evidence that it ships nothing. Build output is skipped: a
        // lock file under `target/` is a copy with no provenance of its own.
        using TestRepo repo = Tree();
        repo.Write("docs/discovery/spike-probe/Cargo.lock", CargoLock);
        repo.Write("native/other-shim/target/debug/Cargo.lock", CargoLock);

        NativeComponentScanner.FindCargoLockFiles(repo.Root).ShouldBe(
            ["docs/discovery/spike-probe/Cargo.lock", Lock],
            ignoreOrder: false);
    }

    [Fact]
    public void A_row_belonging_to_another_components_files_is_not_this_ones()
    {
        // Rows and locked crates are matched to a component by BOTH its id and the file they were
        // read from, so two components' trees cannot satisfy each other's attestations.
        NativeComponent component = Component(Crate("serde", "1.0.229", "MIT"));
        IReadOnlyList<Finding> findings = Evaluate(
            Policy(component),
            new NativeInventory(
                [new LockedCrate("other-shim", "native/other/Cargo.lock", "serde", "1.0.229")],
                [new CrateLicenceRow("other-shim", "native/other/cargo-licences.json", "serde", "1.0.229", "MIT")],
                [Lock]));

        // The attestation has nothing of its own to stand on: the lock reads empty (DEP010) and so
        // does the snapshot. Only DEP010 is reported — the missing snapshot row is the same absence
        // seen from the other side, and the sweep list names only this component's own lock, so the
        // foreign one is not in scope here. DEP017 has its own row above.
        Codes(findings).ShouldBe(["DEP010"]);
    }

    // ---- The SPDX reader, against the expressions ADR-019's tree actually carries ----

    [Theory]
    [InlineData("MIT OR Apache-2.0", "MIT", true)]
    [InlineData("MIT OR Apache-2.0", "Apache-2.0", true)]
    [InlineData("MIT OR Apache-2.0", "BSD-3-Clause", false)]
    [InlineData("MIT/Apache-2.0", "MIT", true)]
    [InlineData("Apache-2.0/MIT", "Apache-2.0", true)]
    [InlineData("Unlicense OR MIT", "MIT", true)]
    [InlineData("Unlicense/MIT", "MIT", true)]
    [InlineData("BSD-2-Clause OR Apache-2.0 OR MIT", "BSD-2-Clause", true)]
    [InlineData("Apache-2.0 WITH LLVM-exception OR Apache-2.0 OR MIT", "Apache-2.0", true)]
    [InlineData("Apache-2.0 WITH LLVM-exception", "Apache-2.0", false)]
    [InlineData("Apache-2.0 AND MIT", "Apache-2.0 AND MIT", true)]
    [InlineData("Apache-2.0 AND MIT", "MIT", false)]
    [InlineData("(MIT OR Apache-2.0) AND Unicode-3.0", "MIT AND Unicode-3.0", true)]
    [InlineData("(MIT OR Apache-2.0) AND Unicode-3.0", "Unicode-3.0", false)]
    [InlineData("(MIT OR Apache-2.0) AND Unicode-3.0", "MIT", false)]
    [InlineData("MIT OR Apache-2.0 OR LGPL-2.1-or-later", "MIT", true)]
    [InlineData("Zlib", "MIT", false)]
    [InlineData("MIT AND (", "MIT", false)]
    [InlineData("", "MIT", false)]
    [InlineData("MIT", "", false)]
    public void The_spdx_reader_answers_whether_the_relied_on_set_satisfies_the_expression(
        string expression,
        string reliedOn,
        bool expected)
    {
        // Every row but the last three is a real declared expression from the crate tree ADR-019
        // measured. Two of the spellings are the reason this reader exists rather than a string
        // comparison: the legacy slash form, which six lexical-* crates and rustc-hash still use,
        // and unicode-ident's genuine conjunction, which is satisfied by MIT AND Unicode-3.0 and by
        // neither half alone.
        SpdxExpression.IsSatisfiedBy(expression, reliedOn).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Apache-2.0 WITH", "Apache-2.0")]
    [InlineData("MIT)", "MIT")]
    [InlineData("MIT Apache-2.0", "MIT")]
    [InlineData("MIT OR Apache-2.0 Zlib", "MIT")]
    [InlineData("()", "MIT")]
    [InlineData("mit", "MIT")]
    [InlineData("MIT", "mit")]
    [InlineData("MIT", "()")]
    [InlineData("MIT OR Apache-2.0", "MIT OR Apache-2.0")]
    public void An_expression_the_reader_cannot_fully_consume_admits_nothing(string expression, string reliedOn)
    {
        // The fail-closed posture, as rows rather than as a paragraph: an expression this reader
        // does not wholly understand must not be able to admit a crate, because the alternative is
        // a licence nobody read being accepted by a parser that gave up halfway. Each row is a
        // distinct way of not being understood — an exception with no id after it, a close with no
        // open, a token left over, a licence spelled in the wrong case — and the fourth is the one
        // that needs `ParseOr` to keep evaluating a disjunct it does not need: `MIT` satisfies the
        // expression's left half, so a reader that short-circuited would return true and never
        // notice the `Zlib` it had not consumed.
        //
        // The last two are the same rule on the other operand. An attestation that normalises to no
        // conjuncts at all grants nothing, and one that still offers a CHOICE is not an
        // attestation: the point of recording a licence is to say which alternative Rendlio took.
        SpdxExpression.IsSatisfiedBy(expression, reliedOn).ShouldBeFalse();
    }

    // ---- The policy schema ----

    [Fact]
    public void A_native_entry_loads_every_field()
    {
        DependencyPolicy policy = PolicyLoader.Parse(Json(NativeJson)).Policy.ShouldNotBeNull();

        NativeComponent component = policy.NativeComponents.ShouldHaveSingleItem();
        component.Id.ShouldBe(Id);
        component.Licence.ShouldBe("MIT");
        component.UpstreamUrl.ShouldBe("https://example.invalid/contoso");
        component.UpstreamTag.ShouldBe("v0.9.3");
        component.UpstreamCommit.ShouldBe("0123456789abcdef0123456789abcdef01234567");
        component.CargoLock.ShouldBe(Lock);
        component.CrateLicences.ShouldBe(Snapshot);
        component.Rids.ShouldBe(["linux-x64", "win-x64"]);
        component.Evidence.ShouldBe("acceptance fixture: not a real component");
        component.Why.ShouldBe("fixture");

        CrateAttestation crate = component.Crates.ShouldHaveSingleItem();
        crate.Name.ShouldBe("serde");
        crate.Version.ShouldBe("1.0.229");
        crate.Licence.ShouldBe("MIT");
    }

    [Fact]
    public void A_missing_native_components_section_is_rejected()
    {
        // Required, and allowed to be empty. A repo that ships no native library says so with `[]`;
        // the section disappearing along with the component it described must not read as a return
        // to no coverage at all.
        PolicyLoader.Result result = PolicyLoader.Parse(Json(null));

        result.Policy.ShouldBeNull();
        result.Findings.ShouldContain(finding =>
            finding.Text.Contains("missing or empty required field 'nativeComponents'", StringComparison.Ordinal));
    }

    [Fact]
    public void An_empty_native_components_section_is_accepted()
    {
        PolicyLoader.Parse(Json("")).Policy.ShouldNotBeNull().NativeComponents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("id")]
    [InlineData("licence")]
    [InlineData("upstreamUrl")]
    [InlineData("upstreamTag")]
    [InlineData("upstreamCommit")]
    [InlineData("cargoLock")]
    [InlineData("crateLicences")]
    [InlineData("rustVersion")]
    [InlineData("evidence")]
    [InlineData("rids")]
    public void A_native_entry_missing_a_mandatory_field_is_rejected(string field)
    {
        string json = Json(NativeJson.Replace($"\"{field}\":", "\"why\":", StringComparison.Ordinal));

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("nativeComponents", StringComparison.Ordinal)
            && finding.Text.Contains($"required field '{field}'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_native_entry_with_no_crates_is_rejected()
    {
        // An entry with an upstream pin and no attestation records that a crate tree is shipped and
        // says nothing about what is in it — the one state fail-closed exists to make impossible.
        string json = Json(NativeJson.Replace(
            "\"crates\": [{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"MIT\" }]",
            "\"crates\": []",
            StringComparison.Ordinal));

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("required field 'crates'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_crate_row_missing_a_field_is_rejected()
    {
        string json = Json(NativeJson.Replace(
            "{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"MIT\" }",
            "{ \"name\": \"serde\", \"version\": \"1.0.229\" }",
            StringComparison.Ordinal));

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("crate 'serde' is not an object", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("\"false\"")]
    public void A_crate_is_marked_as_not_linked_with_false_and_with_nothing_else(string value)
    {
        // The mark takes a crate out of a release's list, so a value that only looks like it is an error
        // and never a guess.
        const string Fields = "\"version\": \"1.0.229\", \"licence\": \"MIT\"";

        Findings(Json(NativeJson.Replace(Fields, $"{Fields}, \"linked\": {value}", StringComparison.Ordinal)))
            .ShouldContain(finding => finding.Text.Contains(
                $"nativeComponents '{Id}': crate 'serde': 'linked' may only be false",
                StringComparison.Ordinal));

        PolicyLoader.Parse(Json(NativeJson.Replace(Fields, $"{Fields}, \"linked\": false", StringComparison.Ordinal)))
            .Policy.ShouldNotBeNull().NativeComponents.ShouldHaveSingleItem().Crates.ShouldHaveSingleItem()
            .Linked.ShouldBeFalse();
    }

    [Fact]
    public void An_unknown_field_on_a_native_entry_is_rejected()
    {
        string json = Json(NativeJson.Replace("\"why\": \"fixture\"", "\"sha256\": \"deadbeef\"", StringComparison.Ordinal));

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains($"nativeComponents '{Id}': unknown field 'sha256'", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_and_out_of_order_native_ids_are_rejected()
    {
        Findings(Json(NativeJson + "," + NativeJson)).ShouldContain(finding =>
            finding.Text.Contains($"nativeComponents lists '{Id}' twice", StringComparison.Ordinal));

        Findings(Json(NativeJson + "," + NativeJson.Replace($"\"{Id}\"", "\"alpha-shim\"", StringComparison.Ordinal)))
            .ShouldContain(finding =>
                finding.Text.Contains("nativeComponents 'alpha-shim' is out of order", StringComparison.Ordinal));
    }

    [Fact]
    public void Out_of_order_crate_rows_are_rejected()
    {
        // Ordered on name/version so adding a crate is a one-line diff — the same rule the three
        // id-keyed sections carry, on the key a crate tree actually has.
        string json = Json(NativeJson.Replace(
            "\"crates\": [{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"MIT\" }]",
            "\"crates\": [{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"MIT\" }, "
            + "{ \"name\": \"anyhow\", \"version\": \"1.0.0\", \"licence\": \"MIT\" }]",
            StringComparison.Ordinal));

        Findings(json).ShouldContain(finding =>
            finding.Text.Contains("'anyhow/1.0.0' is out of order", StringComparison.Ordinal));
    }

    // ---- The readers, against a real tree ----

    [Fact]
    public void The_scanner_reads_the_package_blocks_of_a_cargo_lock_and_skips_its_path_members()
    {
        using TestRepo repo = Tree();

        NativeComponentScanner.Result result = NativeComponentScanner.Scan(
            repo.Root,
            Policy(Component(Crate("serde", "1.0.229", "MIT"))));

        result.Unreadable.ShouldBeFalse();
        result.Findings.ShouldBeEmpty();

        // `contoso-shim` itself is in the lock with no `source` — Cargo's own marker for a path or
        // workspace member — and is the crate being built rather than a dependency to attest. The
        // indented elements of the `dependencies = [` array are not keys and must not become crates.
        result.Inventory.LockedCrates.Select(crate => crate.Key).ShouldBe(["serde/1.0.229"]);
        result.Inventory.LicenceRows.Select(row => row.Key).ShouldBe(["serde/1.0.229"]);
        result.Inventory.LicenceRows[0].Expression.ShouldBe("MIT OR Apache-2.0");
        result.Inventory.CargoLockFiles.ShouldBe([Lock]);
    }

    [Fact]
    public void The_cargo_lock_sweep_covers_the_tree_and_skips_build_output()
    {
        // Whole-tree, because a crate tree has no fixed home the way src/ is the vendored sweep's.
        // `target/` is Cargo's build directory and is skipped for the reason bin/ and obj/ are: a
        // lock file copied in there has no provenance of its own.
        using TestRepo repo = Tree();
        repo.Write("tools/other-shim/Cargo.lock", CargoLock);
        repo.Write("native/contoso-shim/target/debug/Cargo.lock", CargoLock);
        repo.Write("artifacts/scratch/Cargo.lock", CargoLock);

        NativeComponentScanner
            .FindCargoLockFiles(repo.Root)
            .ShouldBe([Lock, "tools/other-shim/Cargo.lock"]);
    }

    [Theory]
    [InlineData("version = 4\n", "no [[package]] block at all")]
    [InlineData("[[package]]\nversion = \"1.0.0\"\n", "a [[package]] block has no name")]
    [InlineData("[[package]]\nname = \"serde\"\n", "a [[package]] block has no version")]
    public void A_malformed_cargo_lock_is_DEP001_rather_than_a_verdict(string text, string detail)
    {
        // The lock is an input, so a file the tool half-understands stops the run: the same
        // convention an unparseable packages.lock.json gets. A verdict computed from a lock it could
        // not read would report "clean" about crates it never saw.
        using TestRepo repo = Tree();
        repo.Write(Lock, text);

        NativeComponentScanner.Result result = NativeComponentScanner.Scan(
            repo.Root,
            Policy(Component(Crate("serde", "1.0.229", "MIT"))));

        result.Unreadable.ShouldBeTrue();
        result.Findings
            .ShouldHaveSingleItem()
            .Text
            .ShouldStartWith($"DEP001: {Lock}: not a Cargo lock file: {detail}");
    }

    [Fact]
    public void An_absent_cargo_lock_is_DEP001_rather_than_a_verdict()
    {
        using TestRepo repo = Tree();
        File.Delete(repo.Absolute(Lock));

        NativeComponentScanner.Result result = NativeComponentScanner.Scan(
            repo.Root,
            Policy(Component(Crate("serde", "1.0.229", "MIT"))));

        result.Unreadable.ShouldBeTrue();
        result.Findings.ShouldContain(finding => finding.Code == "DEP001");
    }

    [Theory]
    [InlineData("""{ "crates": [] }""", "the document root is not an array of crate rows")]
    [InlineData("""["serde"]""", "an element is not an object")]
    [InlineData("""[{ "name": "serde" }]""", "an element has no 'name' or no 'version'")]
    public void A_malformed_licence_snapshot_is_DEP001_rather_than_a_verdict(string text, string detail)
    {
        using TestRepo repo = Tree();
        repo.Write(Snapshot, text);

        NativeComponentScanner.Result result = NativeComponentScanner.Scan(
            repo.Root,
            Policy(Component(Crate("serde", "1.0.229", "MIT"))));

        result.Unreadable.ShouldBeTrue();
        result.Findings.ShouldContain(finding =>
            finding.Text == $"DEP001: {Snapshot}: not a crate-licence snapshot: {detail}");
    }

    [Fact]
    public void A_snapshot_row_with_a_null_licence_is_read_as_declaring_nothing()
    {
        // `cargo license --json` writes `"license": null` for a crate that carries only a
        // license-file. That is DEP012 — nothing machine-comparable to check an attestation against
        // — and it has to survive the reader as an absence rather than as an empty string that
        // happens to equal nothing.
        using TestRepo repo = Tree();
        repo.Write(Snapshot, """[{ "name": "serde", "version": "1.0.229", "license": null }]""");

        NativeComponentScanner.Result result = NativeComponentScanner.Scan(
            repo.Root,
            Policy(Component(Crate("serde", "1.0.229", "MIT"))));

        result.Unreadable.ShouldBeFalse();
        result.Inventory.LicenceRows.ShouldHaveSingleItem().DeclaresNothing.ShouldBeTrue();
    }

    // ---- End to end, the way CI runs it ----

    [Fact]
    public void An_undeclared_crate_tree_in_a_real_tree_fails_the_gate_with_exit_1()
    {
        // The DoD in one test: a crate tree entering the repo with no attestation is a red build,
        // through the same Program.Run path build.yml drives — and this is the state the FIRST
        // commit of the recalc shim passes through, which is why it is the rule that turns the
        // section on.
        using TestRepo repo = Tree(native: "");

        ToolRun run = repo.Run("check", "--no-nuspec-check");

        run.ExitCode.ShouldBe(1, run.Stderr);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith($"DEP017: {Lock}:");
        run.Stdout.ShouldBe("licence-gate: 1 error(s) — dependency policy violated\n");
    }

    [Fact]
    public void A_declared_crate_tree_in_a_real_tree_passes_the_gate_and_is_counted()
    {
        using TestRepo repo = Tree();

        ToolRun run = repo.Run("check", "--no-nuspec-check");

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldContain("1 native crates attested");
    }

    [Fact]
    public void A_copyleft_crate_in_a_real_tree_fails_the_gate_naming_the_crate()
    {
        using TestRepo repo = Tree(native: NativeJson.Replace(
            "{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"MIT\" }",
            "{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"GPL-3.0-only\" }",
            StringComparison.Ordinal));
        repo.Write(Snapshot, """[{ "name": "serde", "version": "1.0.229", "license": "GPL-3.0-only" }]""");

        ToolRun run = repo.Run("check", "--no-nuspec-check");

        run.ExitCode.ShouldBe(1, run.Stderr);
        run.Findings.ShouldHaveSingleItem().ShouldStartWith(
            $"DEP005: spec/dependency-policy.json: nativeComponents '{Id}': crate 'serde' 1.0.229");
    }

    // ---- The SBOM ----

    [Fact]
    public void The_merge_writes_the_library_and_one_component_per_crate()
    {
        using TestRepo repo = Tree();
        repo.Write(Bom, BomJson);

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldBe(
            "licence-gate: merged 0 vendored component(s), 0 file(s), 1 native component(s), "
            + $"1 crate(s), 0 part(s) of prebuilt libraries, into {Bom}\n");

        JsonElement library = Components(repo).Single(component => Ref(component) == "native-component:" + Id);
        library.GetProperty("type").GetString().ShouldBe("library");
        library.GetProperty("licenses")[0].GetProperty("license").GetProperty("id").GetString().ShouldBe("MIT");
        library.GetProperty("externalReferences")[0].GetProperty("comment").GetString()
            .ShouldBe("v0.9.3 at 0123456789abcdef0123456789abcdef01234567");
        Property(library, "rendlio:native:cargoLock").ShouldBe(Lock);
        Property(library, "rendlio:native:rids").ShouldBe("linux-x64 win-x64");

        // A crate, unlike a vendored file, has a resolvable coordinate — which is what lets a
        // consumer's scanner match it against the RustSec advisory database.
        JsonElement crate = Components(repo).Single(component => Ref(component) == $"native-crate:{Id}/serde/1.0.229");
        crate.GetProperty("purl").GetString().ShouldBe("pkg:cargo/serde@1.0.229");
        crate.GetProperty("version").GetString().ShouldBe("1.0.229");
        crate.GetProperty("licenses")[0].GetProperty("license").GetProperty("id").GetString().ShouldBe("MIT");
        Property(crate, "rendlio:native:component").ShouldBe(Id);
    }

    [Fact]
    public void A_conjunction_attestation_merges_as_an_spdx_expression_not_as_a_licence_id()
    {
        // CycloneDX's `licenses[]` element is `{"license": {"id": …}}` — ONE identifier drawn from
        // a closed SPDX enumeration — or `{"expression": …}`, and the two are mutually exclusive.
        // `MIT AND Unicode-3.0` is in no enumeration, so an attestation with more than one conjunct
        // has to take the second shape or the published BOM fails schema validation and a
        // consumer's scanner reads one licence it cannot match instead of two obligations.
        // ADR-019's measured tree carries exactly two such crates (`arrow-array`, `unicode-ident`),
        // so this is the first tree this gate will police rather than a hypothetical.
        using TestRepo repo = Tree(native: ConjunctionJson);
        repo.Write(Lock, ConjunctionLock);
        repo.Write(Snapshot, ConjunctionSnapshot);
        repo.Write(Bom, BomJson);

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(0, run.Stderr);

        JsonElement conjunction = Components(repo)
            .Single(component => Ref(component) == $"native-crate:{Id}/unicode-ident/1.0.24")
            .GetProperty("licenses")[0];
        conjunction.GetProperty("expression").GetString().ShouldBe("MIT AND Unicode-3.0");
        conjunction.TryGetProperty("license", out _).ShouldBeFalse();

        // A single id beside it keeps the id shape, which is the one a consumer's licence tables
        // match against — the expression form is the exception, not a blanket re-encoding.
        JsonElement single = Components(repo)
            .Single(component => Ref(component) == $"native-crate:{Id}/serde/1.0.229")
            .GetProperty("licenses")[0];
        single.GetProperty("license").GetProperty("id").GetString().ShouldBe("MIT");
        single.TryGetProperty("expression", out _).ShouldBeFalse();

        // The library's own licence is checked against the allow-list whole, never split, so it is
        // always a single id — the asymmetry README §11 records.
        Components(repo)
            .Single(component => Ref(component) == "native-component:" + Id)
            .GetProperty("licenses")[0]
            .GetProperty("license")
            .GetProperty("id")
            .GetString()
            .ShouldBe("MIT");
    }

    [Fact]
    public void A_non_canonical_attestation_spelling_is_normalised_by_the_merge()
    {
        // `(MIT)` is the one input that separates the SHAPE the emitter decides on from the VALUE
        // it writes. `Conjuncts` trims the parentheses, so every rule in `check` reads `MIT` and
        // accepts the row — DEP004 finds it on the allow-list, DEP011 satisfies the crate's own
        // expression with it — and the single-conjunct branch is taken. Writing the attestation
        // back as spelled would then put `(MIT)` into `license.id`, which draws from a closed SPDX
        // enumeration with no such member: the row above's defect one step narrower, and reachable
        // through a policy the gate itself calls clean.
        using TestRepo single = Tree(native: NativeJson.Replace(
            "{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"MIT\" }",
            "{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"(MIT)\" }",
            StringComparison.Ordinal));
        single.Write(Bom, BomJson);

        single.Run("check", "--no-nuspec-check").ExitCode.ShouldBe(0);
        single.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        JsonElement identifier = Components(single)
            .Single(component => Ref(component) == $"native-crate:{Id}/serde/1.0.229")
            .GetProperty("licenses")[0];
        identifier.GetProperty("license").GetProperty("id").GetString().ShouldBe("MIT");
        identifier.TryGetProperty("expression", out _).ShouldBeFalse();

        // The same normalisation on the other branch. Parentheses are legal inside an SPDX
        // expression, so this one is a tidiness rather than a malformed document — but both values
        // come off the same list, and a BOM that spelled one crate's licence two ways depending on
        // how the policy file punctuated it would be evidence nobody could diff.
        using TestRepo conjunction = Tree(native: ConjunctionJson.Replace(
            "{ \"name\": \"unicode-ident\", \"version\": \"1.0.24\", \"licence\": \"MIT AND Unicode-3.0\" }",
            "{ \"name\": \"unicode-ident\", \"version\": \"1.0.24\", \"licence\": \"(MIT) AND Unicode-3.0\" }",
            StringComparison.Ordinal));
        conjunction.Write(Lock, ConjunctionLock);
        conjunction.Write(Snapshot, ConjunctionSnapshot);
        conjunction.Write(Bom, BomJson);

        conjunction.Run("check", "--no-nuspec-check").ExitCode.ShouldBe(0);
        conjunction.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        Components(conjunction)
            .Single(component => Ref(component) == $"native-crate:{Id}/unicode-ident/1.0.24")
            .GetProperty("licenses")[0]
            .GetProperty("expression")
            .GetString()
            .ShouldBe("MIT AND Unicode-3.0");
    }

    [Fact]
    public void An_attestation_that_normalises_to_nothing_is_DEP004_and_never_reaches_the_bom()
    {
        // The other end of the normalisation the row above pins. `(MIT)` loses its punctuation and
        // stays a licence; `()` loses its punctuation and is not one. It is not blank, so the
        // loader's own blank-field rule lets it through — `IsNullOrWhiteSpace("()")` is false — and
        // everything downstream reads it through `Conjuncts`, which returns NO conjuncts for it.
        //
        // That empty list has to be a refusal rather than a vacuous pass in both of the places it
        // is read. In `check`, `conjuncts.All(...)` over an empty list is true, so the count is
        // tested first and DEP004 names the crate; DEP011 fires beside it because a crate's own
        // expression cannot be satisfied by a relied-on set with nothing in it. In `sbom-merge`,
        // `string.Join` over an empty list is `""`, which as a CycloneDX `license.id` would be a
        // schema-invalid component asserting that a crate is under no licence at all — so the
        // guard that matters is that the merge never runs. Nothing here proves itself: the BOM's
        // bytes are compared before and after.
        using TestRepo repo = Tree(native: NativeJson.Replace(
            "{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"MIT\" }",
            "{ \"name\": \"serde\", \"version\": \"1.0.229\", \"licence\": \"()\" }",
            StringComparison.Ordinal));
        repo.Write(Bom, BomJson);
        byte[] before = File.ReadAllBytes(repo.Absolute(Bom));

        ToolRun check = repo.Run("check", "--no-nuspec-check");

        check.ExitCode.ShouldBe(1, check.Stderr);
        check.Findings.ShouldContain(finding => finding.StartsWith(
            $"DEP004: spec/dependency-policy.json: nativeComponents '{Id}': crate 'serde' 1.0.229 "
            + "relies on '()', which is not in the allowed list",
            StringComparison.Ordinal));

        ToolRun merge = repo.Run("sbom-merge", "--sbom", Bom);

        merge.ExitCode.ShouldBe(1, merge.Stdout);
        File.ReadAllBytes(repo.Absolute(Bom)).ShouldBe(before);
    }

    [Fact]
    public void Two_merges_of_a_native_component_produce_the_same_bytes()
    {
        using TestRepo repo = Tree();
        repo.Write(Bom, BomJson);

        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);
        byte[] first = File.ReadAllBytes(repo.Absolute(Bom));
        repo.Run("sbom-merge", "--sbom", Bom).ExitCode.ShouldBe(0);

        File.ReadAllBytes(repo.Absolute(Bom)).ShouldBe(first);
        Components(repo).Count(component => Ref(component).StartsWith("native-", StringComparison.Ordinal))
            .ShouldBe(3, "the library, the Rust standard library and one crate");
    }

    [Fact]
    public void A_native_policy_the_gate_would_reject_stops_the_merge_and_leaves_the_bom_untouched()
    {
        using TestRepo repo = Tree(native: "");
        repo.Write(Bom, BomJson);
        byte[] before = File.ReadAllBytes(repo.Absolute(Bom));

        ToolRun run = repo.Run("sbom-merge", "--sbom", Bom);

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(finding => finding.StartsWith($"DEP017: {Lock}:", StringComparison.Ordinal));
        File.ReadAllBytes(repo.Absolute(Bom)).ShouldBe(before);
    }

    // ---- Fixtures ----

    private const string Bom = "artifacts/sbom/rendlio.sbom.json";

    private const string NativeJson = """
        {
              "id": "contoso-shim",
              "licence": "MIT",
              "upstreamUrl": "https://example.invalid/contoso",
              "upstreamTag": "v0.9.3",
              "upstreamCommit": "0123456789abcdef0123456789abcdef01234567",
              "cargoLock": "native/contoso-shim/Cargo.lock",
              "crateLicences": "native/contoso-shim/cargo-licences.json",
              "rustVersion": "1.98.0",
              "rids": ["linux-x64", "win-x64"],
              "crates": [{ "name": "serde", "version": "1.0.229", "licence": "MIT" }],
              "evidence": "acceptance fixture: not a real component",
              "why": "fixture"
            }
        """;

    /// <summary>
    /// A lock file in the shape Cargo writes one: a root member with no <c>source</c>, a registry
    /// dependency with one, and a multi-line <c>dependencies</c> array whose indented elements must
    /// not read as keys.
    /// </summary>
    private const string CargoLock = """
        # This file is automatically @generated by Cargo.
        # It is not intended for manual editing.
        version = 4

        [[package]]
        name = "contoso-shim"
        version = "0.1.0"
        dependencies = [
         "serde",
        ]

        [[package]]
        name = "serde"
        version = "1.0.229"
        source = "registry+https://github.com/rust-lang/crates.io-index"
        checksum = "0000000000000000000000000000000000000000000000000000000000000000"

        [metadata]
        name = "not-a-package"
        version = "0.0.0"
        """;

    private const string SnapshotJson = """
        [
          {
            "name": "serde",
            "version": "1.0.229",
            "authors": "Contoso",
            "repository": "https://example.invalid/serde",
            "license": "MIT OR Apache-2.0",
            "license_file": null,
            "description": "a fixture"
          }
        ]
        """;

    /// <summary>
    /// The same component with a second crate whose attestation is a conjunction — the real
    /// <c>unicode-ident</c> row ADR-019's tree carries, relied on as <c>MIT AND Unicode-3.0</c>.
    /// </summary>
    private const string ConjunctionJson = """
        {
              "id": "contoso-shim",
              "licence": "MIT",
              "upstreamUrl": "https://example.invalid/contoso",
              "upstreamTag": "v0.9.3",
              "upstreamCommit": "0123456789abcdef0123456789abcdef01234567",
              "cargoLock": "native/contoso-shim/Cargo.lock",
              "crateLicences": "native/contoso-shim/cargo-licences.json",
              "rustVersion": "1.98.0",
              "rids": ["linux-x64", "win-x64"],
              "crates": [
                { "name": "serde", "version": "1.0.229", "licence": "MIT" },
                { "name": "unicode-ident", "version": "1.0.24", "licence": "MIT AND Unicode-3.0" }
              ],
              "evidence": "acceptance fixture: not a real component",
              "why": "fixture"
            }
        """;

    private const string ConjunctionLock = """
        # This file is automatically @generated by Cargo.
        # It is not intended for manual editing.
        version = 4

        [[package]]
        name = "contoso-shim"
        version = "0.1.0"
        dependencies = [
         "serde",
         "unicode-ident",
        ]

        [[package]]
        name = "serde"
        version = "1.0.229"
        source = "registry+https://github.com/rust-lang/crates.io-index"
        checksum = "0000000000000000000000000000000000000000000000000000000000000000"

        [[package]]
        name = "unicode-ident"
        version = "1.0.24"
        source = "registry+https://github.com/rust-lang/crates.io-index"
        checksum = "1111111111111111111111111111111111111111111111111111111111111111"
        """;

    private const string ConjunctionSnapshot = """
        [
          {
            "name": "serde",
            "version": "1.0.229",
            "authors": "Contoso",
            "repository": "https://example.invalid/serde",
            "license": "MIT OR Apache-2.0",
            "license_file": null,
            "description": "a fixture"
          },
          {
            "name": "unicode-ident",
            "version": "1.0.24",
            "authors": "Contoso",
            "repository": "https://example.invalid/unicode-ident",
            "license": "(MIT OR Apache-2.0) AND Unicode-3.0",
            "license_file": null,
            "description": "a fixture"
          }
        ]
        """;

    private static string BomJson => """
        {
          "bomFormat": "CycloneDX",
          "specVersion": "1.6",
          "version": 1,
          "components": []
        }
        """;

    /// <summary>A repo holding one native component, its lock, its snapshot, and a policy for it.</summary>
    private static TestRepo Tree(string? native = NativeJson)
    {
        var repo = TestRepo.WithPolicy(Json(native));
        repo.Write(Message.PinsRelativePath, "<Project />");
        repo.Write("src/Rendlio.Text/packages.lock.json", """{ "version": 2, "dependencies": { "net10.0": {} } }""");
        repo.Write(Lock, CargoLock);
        repo.Write(Snapshot, SnapshotJson);
        return repo;
    }

    /// <summary>A policy with the given <c>nativeComponents</c> body — <see langword="null"/> omits the section.</summary>
    private static string Json(string? native) => $$"""
        {
          "version": 1,
          "allowedLicences": ["Apache-2.0", "BSD-3-Clause", "MIT", "Unicode-3.0"],
          "bannedLicencePatterns": ["AGPL-*", "GPL-*", "LGPL-*", "Proprietary"],
          "bannedPackagePatterns": ["iText*"],
          "ciOnlyTools": [
            { "id": "veraPDF", "patterns": ["*verapdf*"], "licence": "GPL-3.0-or-later", "evidence": "FS-00 §5: CI-only" }
          ],
          "vendoredAssets": [],
        {{(native is null ? "" : $"  \"nativeComponents\": [{native}],")}}
          "packagedNatives": [],
          "packages": []
        }
        """;

    private static IReadOnlyList<Finding> Evaluate(DependencyPolicy policy, NativeInventory native) =>
        PolicyEvaluator.Evaluate(
            policy,
            DependencyGraph.Empty,
            new Dictionary<string, NuspecLicence>(StringComparer.Ordinal),
            requireNuspec: false,
            VendoredInventory.Empty,
            native);

    private static IReadOnlyList<Finding> Findings(string json)
    {
        PolicyLoader.Result result = PolicyLoader.Parse(json);
        result.Policy.ShouldBeNull();
        return result.Findings;
    }

    private static string[] Codes(IEnumerable<Finding> findings) => [.. findings.Select(finding => finding.Code)];

    private static DependencyPolicy Policy(params NativeComponent[] components) =>
        new(
            ["Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "MIT", "OFL-1.1", "Unicode-3.0"],
            ["AGPL-*", "GPL-*", "LGPL-*", "Proprietary", "SSPL-*"],
            ["*GPL*", "HyperFormula*", "iText*"],
            [],
            [],
            components,
            []);

    private static NativeComponent Component(params CrateAttestation[] crates) =>
        new(
            Id,
            "MIT",
            "https://example.invalid/contoso",
            "v0.9.3",
            "0123456789abcdef0123456789abcdef01234567",
            Lock,
            Snapshot,
            ["linux-x64"],
            crates,
            "test fixture evidence",
            null);

    private static CrateAttestation Crate(string name, string version, string licence) =>
        new(name, version, licence);

    private static LockedCrate Locked(string name, string version) => new(Id, Lock, name, version);

    private static CrateLicenceRow Row(string name, string version, string? expression) =>
        new(Id, Snapshot, name, version, expression);

    /// <summary>A lock, a snapshot and a sweep that agree about exactly one crate.</summary>
    private static NativeInventory Clean(string name, string version, string? expression) =>
        new([Locked(name, version)], [Row(name, version, expression)], [Lock]);

    private static JsonElement[] Components(TestRepo repo) =>
    [
        .. JsonDocument
            .Parse(File.ReadAllBytes(repo.Absolute(Bom)))
            .RootElement
            .Clone()
            .GetProperty("components")
            .EnumerateArray(),
    ];

    private static string Ref(JsonElement component) => component.GetProperty("bom-ref").GetString()!;

    private static string? Property(JsonElement component, string name) =>
        component
            .GetProperty("properties")
            .EnumerateArray()
            .Single(property => property.GetProperty("name").GetString() == name)
            .GetProperty("value")
            .GetString();
}
