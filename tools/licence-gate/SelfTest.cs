namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// The gate's non-vacuity proof. A licence gate that never sees a bad dependency is
/// indistinguishable from a gate that cannot detect one, so <c>self-test</c> takes the REAL
/// policy and the REAL graph, injects one deliberate violation per scenario, and asserts the
/// exact DEP codes come out. It runs in CI next to <c>check</c>, so the evidence that a GPL
/// package, an iText package, a PdfPig outside the harness, a veraPDF dependency and an undeclared
/// vendored font all fail is produced on every build rather than claimed once in a PR description.
///
/// Every scenario runs through <see cref="PolicyEvaluator.Evaluate"/> — the same code path
/// <c>check</c> uses. Nothing here is a mock.
/// </summary>
internal static class SelfTest
{
    /// <summary>One deliberate violation and the codes it must produce.</summary>
    /// <param name="Name">Scenario id, printed in the run log.</param>
    /// <param name="Policy">The policy to evaluate against — usually the real one, sometimes mutated.</param>
    /// <param name="Graph">The graph to evaluate — usually the real one plus an injected package.</param>
    /// <param name="Observed">Stand-in nuspec licences, so the scenario needs no restored cache.</param>
    /// <param name="RequireNuspec">Whether the scenario runs with <c>--require-nuspec</c> semantics.</param>
    /// <param name="Vendored">The vendored-asset inventory — usually the real one, sometimes mutated.</param>
    /// <param name="Native">The native-component inventory — usually the real one, sometimes mutated.</param>
    /// <param name="ExpectedCodes">The distinct DEP codes, ordinally sorted, the scenario must produce.</param>
    internal sealed record Scenario(
        string Name,
        DependencyPolicy Policy,
        DependencyGraph Graph,
        IReadOnlyDictionary<string, NuspecLicence> Observed,
        bool RequireNuspec,
        VendoredInventory Vendored,
        NativeInventory Native,
        IReadOnlyList<string> ExpectedCodes);

    /// <summary>Runs every scenario. Returns the number that did not produce the expected codes.</summary>
    internal static int Run(
        DependencyPolicy policy,
        DependencyGraph graph,
        VendoredInventory vendored,
        NativeInventory native,
        TextWriter stdout,
        TextWriter stderr)
    {
        IReadOnlyList<Scenario> scenarios = Build(policy, graph, vendored, native);
        int failed = 0;

        foreach (Scenario scenario in scenarios)
        {
            IReadOnlyList<Finding> findings = PolicyEvaluator.Evaluate(
                scenario.Policy,
                scenario.Graph,
                scenario.Observed,
                scenario.RequireNuspec,
                scenario.Vendored,
                scenario.Native);

            string[] actual =
            [
                .. findings
                    .Select(static finding => finding.Code)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];

            bool passed = actual.SequenceEqual(scenario.ExpectedCodes, StringComparer.Ordinal);
            if (!passed)
            {
                failed++;
                foreach (Finding finding in findings)
                {
                    stderr.WriteLine(finding.Text);
                }
            }

            stdout.WriteLine(Message.SelfTestScenario(
                scenario.Name,
                passed,
                Render(scenario.ExpectedCodes),
                Render(actual)));
        }

        stdout.WriteLine(failed == 0
            ? Message.SelfTestPassed(scenarios.Count)
            : Message.SelfTestFailed(failed, scenarios.Count));
        return failed;
    }

    /// <summary>The scenario matrix. Exposed so the test suite can assert its coverage.</summary>
    internal static IReadOnlyList<Scenario> Build(
        DependencyPolicy policy,
        DependencyGraph graph,
        VendoredInventory vendored,
        NativeInventory native)
    {
        Dictionary<string, NuspecLicence> observed = ObservedFromPolicy(policy, graph);

        // A real entry with restriction not-in-src, and the real harness-only exception. Taking
        // them from the policy rather than hardcoding names keeps the matrix honest if the
        // policy is edited.
        string testOnly = FirstWithRestriction(policy, Restriction.NotInSrc);
        PolicyPackage harnessOnly = policy.Packages.First(static entry =>
            entry.Restriction == Restriction.ProjectsOnly
            && !entry.Projects.Any(static project => project.StartsWith("src/", StringComparison.Ordinal)));
        PackageUse sample = PolicyEvaluator.DistinctPackages(graph)[0];

        // One vendored component to mutate, and one file it declares. Read from the policy for the
        // same reason the package fixtures above are: a matrix that hardcoded "Carlito" would keep
        // passing after the entry it describes was renamed or removed. A policy that declares NONE
        // gets a synthetic one the way Entry() synthesises a package, so the matrix is the same
        // size, and covers the same codes, in a repo that has not vendored anything yet.
        (DependencyPolicy vendoredPolicy, VendoredInventory vendoredBase, VendoredAsset asset) =
            VendoredFixture(policy, vendored);
        string vendoredPath = asset.Paths[0];

        // And one native component to mutate, synthesised on the same terms: this repo declares
        // none today — the first crate tree arrives with the shim FS-11 §5.1 specifies — so without
        // a fixture the six native scenarios below would drop out of the matrix silently, which is
        // precisely the state a self-test exists to make impossible.
        (DependencyPolicy nativePolicy, NativeInventory nativeBase, NativeComponent component) =
            NativeFixture(policy, native);
        CrateAttestation crate = component.Crates[0];

        // And one prebuilt library, with files that hold exactly what the policy records for it. The
        // files are made here, because this verb reads no package cache.
        (DependencyPolicy packagedPolicy, NativeInventory packagedBase, PackagedNative library) =
            PackagedFixture(policy, native);
        PackagedPart present = library.Parts.First(static part => part.In.Count > 0 && part.Probes.Count > 0);
        PackagedPart absent = library.Parts.First(static part => part.In.Count == 0);

        return
        [
            new Scenario(
                "clean-repository",
                policy,
                graph,
                observed,
                RequireNuspec: true,
                vendored,
                native,
                []),

            new Scenario(
                "unrecorded-package",
                policy,
                graph.With(Use("src/Rendlio.Ooxml", "Contoso.Unrecorded", "1.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP003"]),

            new Scenario(
                "gpl-licence-recorded",
                policy.With(Entry("Contoso.Copyleft", "GPL-3.0-only")),
                graph.With(Use("src/Rendlio.Ooxml", "Contoso.Copyleft", "1.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP005"]),

            new Scenario(
                "licence-outside-allow-list",
                policy.With(Entry("Contoso.Weak", "EPL-2.0")),
                graph.With(Use("src/Rendlio.Ooxml", "Contoso.Weak", "1.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP004"]),

            // The pin surface needs its own licence scenarios, not just the id one below: a pin
            // appears in no lock file, so nothing in the resolved-graph path can reach it. Round-1
            // review proved this exact case passed the gate before CheckPins ran the licence rules.
            new Scenario(
                "gpl-licence-recorded-on-a-pin-nothing-references",
                policy.With(Entry("Contoso.Copyleft.Pinned", "GPL-3.0-only")),
                graph.WithPins(new PinnedPackage("Contoso.Copyleft.Pinned", "1.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP005"]),

            new Scenario(
                "licence-outside-allow-list-on-a-pin-nothing-references",
                policy.With(Entry("Contoso.Weak.Pinned", "EPL-2.0")),
                graph.WithPins(new PinnedPackage("Contoso.Weak.Pinned", "1.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP004"]),

            new Scenario(
                "allow-list-widened-to-copyleft",
                policy with { AllowedLicences = [.. policy.AllowedLicences, "LGPL-2.1-only"] },
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP005"]),

            new Scenario(
                "banned-id-itext",
                policy,
                graph.With(Use("src/Rendlio.Render.Pdf", "iText7", "8.0.5")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP003", "DEP006"]),

            new Scenario(
                "banned-id-hyperformula-pinned",
                policy,
                graph.WithPins(new PinnedPackage("HyperFormula", "3.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP003", "DEP006"]),

            new Scenario(
                "banned-id-gpl-in-the-name",
                policy,
                graph.With(Use("tests/Rendlio.Harness", "Contoso.GPL.Bindings", "1.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP003", "DEP006"]),

            new Scenario(
                "test-only-package-in-src",
                policy,
                graph.With(Use("src/Rendlio.Engine", testOnly, "1.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP007"]),

            new Scenario(
                "harness-only-package-in-src",
                policy,
                graph.With(Use("src/Rendlio.Render.Pdf", harnessOnly.Id, "0.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP008"]),

            new Scenario(
                "harness-only-package-in-another-test-project",
                policy,
                graph.With(Use("tests/Rendlio.Ooxml.Tests", harnessOnly.Id, "0.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP008"]),

            new Scenario(
                "harness-only-package-in-the-harness",
                policy,
                graph.With(Use(harnessOnly.Projects[0], harnessOnly.Id, "0.0.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                []),

            new Scenario(
                "ci-only-verapdf-as-a-src-dependency",
                policy,
                graph.With(Use("src/Rendlio.Engine", "org.verapdf.verapdf", "1.26.2")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP009"]),

            new Scenario(
                "ci-only-verapdf-as-a-test-dependency",
                policy,
                graph.With(Use("tests/Rendlio.Harness", "veraPDF.Cli", "1.26.2")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP009"]),

            new Scenario(
                "ci-only-cyclonedx-as-a-tool-dependency",
                policy,
                graph.With(Use("tools/gen-features", "CycloneDX", "6.2.0")),
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP009"]),

            new Scenario(
                "ci-only-tool-listed-as-a-package",
                policy.With(Entry("veraPDF.Validator", "Apache-2.0")),
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP009", "DEP010"]),

            new Scenario(
                "package-relicensed-under-gpl",
                policy,
                graph,
                Override(observed, sample.CacheKey, new NuspecLicence("GPL-3.0-only", DeclaresNothing: false)),
                RequireNuspec: false,
                vendored,
                native,
                ["DEP011"]),

            new Scenario(
                "package-declares-no-licence-at-all",
                policy,
                graph,
                Override(observed, sample.CacheKey, new NuspecLicence(null, DeclaresNothing: true)),
                RequireNuspec: false,
                vendored,
                native,
                ["DEP012"]),

            new Scenario(
                "package-not-restored-so-not-cross-checked",
                policy,
                graph,
                Without(observed, sample.CacheKey),
                RequireNuspec: true,
                vendored,
                native,
                ["DEP013"]),

            new Scenario(
                "stale-policy-entry",
                policy.With(Entry("Contoso.Removed", "MIT")),
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                native,
                ["DEP010"]),

            // The vendored non-NuGet half (docs/DEVELOPMENT.md §5). Same construction as
            // everything above: the REAL policy and the REAL inventory, plus one deliberate
            // difference. The last of the six is the one that matters most — an undeclared font
            // binary is what the section exists to notice, and a section nobody is forced to update
            // stops describing the tree in one commit.
            new Scenario(
                "vendored-licence-outside-allow-list",
                Relicensed(vendoredPolicy, asset.Id, "EPL-2.0"),
                graph,
                observed,
                RequireNuspec: false,
                Relicensed(vendoredBase, asset.Id, "EPL-2.0"),
                native,
                ["DEP004"]),

            new Scenario(
                "vendored-licence-in-a-banned-family",
                Relicensed(vendoredPolicy, asset.Id, "GPL-3.0-only"),
                graph,
                observed,
                RequireNuspec: false,
                Relicensed(vendoredBase, asset.Id, "GPL-3.0-only"),
                native,
                ["DEP005"]),

            new Scenario(
                "vendored-component-relicensed-in-its-own-manifest",
                vendoredPolicy,
                graph,
                observed,
                RequireNuspec: false,
                Relicensed(vendoredBase, asset.Id, "BSD-3-Clause"),
                native,
                ["DEP011"]),

            new Scenario(
                "vendored-file-declared-but-not-in-the-tree",
                Declaring(vendoredPolicy, asset.Id, Missing(vendoredPath)),
                graph,
                observed,
                RequireNuspec: false,
                vendoredBase.WithRows(Row(asset, Missing(vendoredPath))),
                native,
                ["DEP014"]),

            new Scenario(
                "vendored-file-in-the-tree-that-its-manifest-does-not-record",
                Declaring(vendoredPolicy, asset.Id, Missing(vendoredPath)),
                graph,
                observed,
                RequireNuspec: false,
                vendoredBase with { Files = [.. vendoredBase.Files, Missing(vendoredPath)] },
                native,
                ["DEP016"]),

            new Scenario(
                "vendored-manifest-row-the-policy-does-not-declare",
                vendoredPolicy,
                graph,
                observed,
                RequireNuspec: false,
                vendoredBase.WithRows(Row(asset, Missing(vendoredPath))),
                native,
                ["DEP016"]),

            new Scenario(
                "undeclared-font-binary-under-src",
                vendoredPolicy,
                graph,
                observed,
                RequireNuspec: false,
                vendoredBase.WithBinaries("src/Rendlio.Text/Assets/Fonts/Contoso-Regular.ttf"),
                native,
                ["DEP015"]),

            // The native half (FS-11 §5, FS-12 §15.1) — the crate trees behind the libraries this
            // repo builds. Same construction again: a component and an inventory that are clean
            // about each other, plus one deliberate difference. The last of the nine is the one
            // that makes the other eight reachable at all, because until a native library ships
            // they are asserting rules nothing in the tree exercises: a Cargo.lock no entry names
            // is a crate tree nothing has attested, and that is the state the FIRST commit of a
            // native component passes through.
            new Scenario(
                "native-component-licence-in-a-banned-family",
                RelicensedNative(nativePolicy, component.Id, "GPL-3.0-only"),
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                nativeBase,
                ["DEP005"]),

            new Scenario(
                "native-crate-licence-outside-allow-list",
                RelicensedCrate(nativePolicy, component.Id, crate.Key, "EPL-2.0"),
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                RelicensedRow(nativeBase, component.Id, crate.Key, "EPL-2.0"),
                ["DEP004"]),

            new Scenario(
                "native-crate-relicensed-in-its-own-snapshot",
                nativePolicy,
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                RelicensedRow(nativeBase, component.Id, crate.Key, "BSD-3-Clause"),
                ["DEP011"]),

            new Scenario(
                "native-crate-declaring-no-licence-at-all",
                nativePolicy,
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                RelicensedRow(nativeBase, component.Id, crate.Key, null),
                ["DEP012"]),

            new Scenario(
                "native-crate-in-the-lock-with-no-attestation",
                nativePolicy,
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                nativeBase
                    .WithCrates(Locked(component, Extra, "9.9.9"))
                    .WithRows(Row(component, Extra, "9.9.9", component.Licence)),
                ["DEP003"]),

            new Scenario(
                "native-crate-attested-but-not-in-the-lock",
                Attesting(nativePolicy, component.Id, new CrateAttestation(Extra, "9.9.9", component.Licence)),
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                nativeBase,
                ["DEP010"]),

            new Scenario(
                "native-crate-the-licence-snapshot-does-not-carry",
                Attesting(nativePolicy, component.Id, new CrateAttestation(Extra, "9.9.9", component.Licence)),
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                nativeBase.WithCrates(Locked(component, Extra, "9.9.9")),
                ["DEP018"]),

            new Scenario(
                "native-licence-snapshot-row-the-lock-does-not-resolve",
                nativePolicy,
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                nativeBase.WithRows(Row(component, Extra, "9.9.9", component.Licence)),
                ["DEP018"]),

            new Scenario(
                "undeclared-cargo-lock-in-the-tree",
                nativePolicy,
                graph,
                observed,
                RequireNuspec: false,
                vendored,
                nativeBase.WithLockFiles("native/contoso-undeclared/Cargo.lock"),
                ["DEP017"]),

            Packaged("prebuilt-library-as-recorded", packagedPolicy, packagedBase),

            Packaged(
                "prebuilt-library-holds-a-banned-licence-family",
                Changing(packagedPolicy, library, present with { Licence = "LGPL-2.1-or-later", OffListReason = "said" }),
                packagedBase,
                "DEP005"),

            Packaged(
                "prebuilt-library-holds-an-unlisted-licence-and-no-word-why",
                Changing(packagedPolicy, library, present with { Licence = "EPL-2.0", OffListReason = "" }),
                packagedBase,
                "DEP004"),

            Packaged(
                "prebuilt-library-holds-what-is-recorded-as-absent",
                packagedPolicy,
                packagedBase with
                {
                    Images =
                    [
                        .. packagedBase.Images.Skip(1),
                        packagedBase.Images[0] with
                        {
                            Found = new HashSet<string>(packagedBase.Images[0].Found, StringComparer.Ordinal)
                            {
                                absent.Probes[0],
                            },
                        },
                    ],
                },
                "DEP019"),

            Packaged(
                "prebuilt-library-lost-what-is-recorded-as-present",
                packagedPolicy,
                packagedBase with
                {
                    Images =
                    [
                        .. packagedBase.Images.Select(image => image with
                        {
                            Found = new HashSet<string>(image.Found.Except(present.Probes), StringComparer.Ordinal),
                        }),
                    ],
                },
                "DEP019"),

            Packaged(
                "prebuilt-library-nobody-measured",
                packagedPolicy,
                packagedBase with { Packages = [.. packagedBase.Packages, new("Contoso.Native", "1.0.0", CliLock)] },
                "DEP020"),

            Packaged(
                "prebuilt-library-at-a-version-nobody-measured",
                packagedPolicy,
                packagedBase with { Packages = [packagedBase.Packages[0] with { Version = "999.0.0" }] },
                "DEP020"),
        ];

        Scenario Packaged(string name, DependencyPolicy changed, NativeInventory inventory, params string[] codes) =>
            new(name, changed, graph, observed, RequireNuspec: false, vendored, inventory, codes);
    }

    /// <summary>The lock file the packages of a prebuilt library are found through.</summary>
    private const string CliLock = "src/Rendlio.Cli/packages.lock.json";

    /// <summary>
    /// A prebuilt library to mutate: the policy's first, or a made-up one where the policy has none, with
    /// one file per platform family that contains the probes the policy records for it.
    /// </summary>
    private static (DependencyPolicy Policy, NativeInventory Native, PackagedNative Library) PackagedFixture(
        DependencyPolicy policy,
        NativeInventory native)
    {
        PackagedNative library = policy.PackagedNatives.Count > 0
            ? policy.PackagedNatives[0]
            : new PackagedNative(
                "libContoso",
                "1.0.0",
                ["Contoso.NativeAssets"],
                [
                    new PackagedPart("contoso", "", policy.AllowedLicences[0], ["linux"], ["contoso text"], "", ""),
                    new PackagedPart("fabrikam", "", "LGPL-2.1-or-later", [], ["fabrikam text"], "", ""),
                ],
                "deliberate self-test fixture — not a real library");

        return (
            policy with { PackagedNatives = [library, .. policy.PackagedNatives.Skip(1)] },
            native with
            {
                Packages = [.. library.Packages.Select(id => new NativePackage(id, library.Version, CliLock))],
                Images =
                [
                    .. library.Parts.SelectMany(static part => part.In).Distinct(StringComparer.Ordinal)
                        .Select(family => new NativeImage(
                            library.Id,
                            family,
                            $"{library.Packages[0]} {library.Version}: runtimes/{family}/native/{library.Id}",
                            new HashSet<string>(
                                library.Parts
                                    .Where(part => part.In.Contains(family, StringComparer.Ordinal))
                                    .SelectMany(static part => part.Probes),
                                StringComparer.Ordinal))),
                ],
            },
            library);
    }

    /// <summary>The policy with one part of one prebuilt library replaced by <paramref name="part"/>.</summary>
    private static DependencyPolicy Changing(DependencyPolicy policy, PackagedNative library, PackagedPart part) =>
        policy with
        {
            PackagedNatives =
            [
                .. policy.PackagedNatives.Select(entry => ReferenceEquals(entry, library)
                    ? entry with { Parts = [.. entry.Parts.Select(old => old.Name == part.Name ? part : old)] }
                    : entry),
            ],
        };

    /// <summary>A crate name no attestation, lock file or snapshot in this repo carries.</summary>
    private const string Extra = "contoso-unattested-crate";

    private static string FirstWithRestriction(DependencyPolicy policy, Restriction restriction) =>
        policy.Packages.First(entry => entry.Restriction == restriction).Id;

    /// <summary>A path next to a real declared one that no vendored component claims.</summary>
    private static string Missing(string declaredPath) => declaredPath + ".not-vendored";

    /// <summary>
    /// A vendored component to mutate, with a policy and an inventory that are clean about it. The
    /// real policy's first entry when there is one; otherwise a synthetic component, so the six
    /// vendored scenarios below assert the same rules against a policy that declares nothing yet
    /// rather than silently dropping out of the matrix.
    /// </summary>
    private static (DependencyPolicy Policy, VendoredInventory Vendored, VendoredAsset Asset) VendoredFixture(
        DependencyPolicy policy,
        VendoredInventory vendored)
    {
        if (policy.VendoredAssets.Count > 0)
        {
            return (policy, vendored, policy.VendoredAssets[0]);
        }

        var asset = new VendoredAsset(
            "Contoso.Vendored",
            policy.AllowedLicences[0],
            "spec/contoso/manifest.json",
            ["spec/contoso/Contoso-Regular.ttf"],
            "deliberate self-test fixture — not a real component",
            null);

        return (
            policy with { VendoredAssets = [asset] },
            new VendoredInventory([asset.Paths[0]], [Row(asset, asset.Paths[0])], []),
            asset);
    }

    /// <summary>
    /// A native component to mutate, with a policy and an inventory that are clean about it. The
    /// real policy's first entry when there is one; otherwise a synthetic component whose lock
    /// file, snapshot row and attestation agree — so the nine native scenarios assert the same
    /// rules against a repo that ships no native library, which is every state this repo was in
    /// until <c>d9d93c1ad</c> brought the recalc shim's crate tree and its entry. The real entry is
    /// the one taken now; the synthetic fallback keeps the nine scenarios meaningful if the
    /// register is ever emptied again.
    /// </summary>
    private static (DependencyPolicy Policy, NativeInventory Native, NativeComponent Component) NativeFixture(
        DependencyPolicy policy,
        NativeInventory native)
    {
        if (policy.NativeComponents.Count > 0)
        {
            return (policy, native, policy.NativeComponents[0]);
        }

        string licence = policy.AllowedLicences[0];
        var component = new NativeComponent(
            "contoso-native-shim",
            licence,
            "https://example.invalid/contoso",
            "v0.0.0",
            "0000000000000000000000000000000000000000",
            "native/contoso-native-shim/Cargo.lock",
            "native/contoso-native-shim/cargo-licences.json",
            ["linux-x64"],
            [new CrateAttestation("contoso-crate", "1.0.0", licence)],
            "deliberate self-test fixture — not a real component",
            null);

        return (
            policy with { NativeComponents = [component] },
            new NativeInventory(
                [Locked(component, "contoso-crate", "1.0.0")],
                [Row(component, "contoso-crate", "1.0.0", licence)],
                [component.CargoLock]),
            component);
    }

    /// <summary>The policy with one native component's own recorded licence replaced.</summary>
    private static DependencyPolicy RelicensedNative(DependencyPolicy policy, string id, string licence) =>
        policy with
        {
            NativeComponents =
            [
                .. policy.NativeComponents.Select(component =>
                    string.Equals(component.Id, id, StringComparison.Ordinal)
                        ? component with { Licence = licence }
                        : component),
            ],
        };

    /// <summary>The policy with one attested crate's recorded licence replaced.</summary>
    private static DependencyPolicy RelicensedCrate(
        DependencyPolicy policy,
        string id,
        string crateKey,
        string licence) =>
        policy with
        {
            NativeComponents =
            [
                .. policy.NativeComponents.Select(component =>
                    string.Equals(component.Id, id, StringComparison.Ordinal)
                        ? component with
                        {
                            Crates =
                            [
                                .. component.Crates.Select(crate =>
                                    string.Equals(crate.Key, crateKey, StringComparison.Ordinal)
                                        ? crate with { Licence = licence }
                                        : crate),
                            ],
                        }
                        : component),
            ],
        };

    /// <summary>The policy with one extra crate attested against a native component.</summary>
    private static DependencyPolicy Attesting(DependencyPolicy policy, string id, CrateAttestation crate) =>
        policy with
        {
            NativeComponents =
            [
                .. policy.NativeComponents.Select(component =>
                    string.Equals(component.Id, id, StringComparison.Ordinal)
                        ? component with { Crates = [.. component.Crates, crate] }
                        : component),
            ],
        };

    /// <summary>
    /// The inventory with one crate's SNAPSHOT row rewritten — what the crate says about itself, as
    /// opposed to what the policy attests. <see langword="null"/> is the crate that declares no
    /// licence at all.
    /// </summary>
    private static NativeInventory RelicensedRow(
        NativeInventory native,
        string id,
        string crateKey,
        string? expression) =>
        native with
        {
            LicenceRows =
            [
                .. native.LicenceRows.Select(row =>
                    string.Equals(row.Component, id, StringComparison.Ordinal)
                    && string.Equals(row.Key, crateKey, StringComparison.Ordinal)
                        ? row with { Expression = expression }
                        : row),
            ],
        };

    /// <summary>One crate as a component's lock file would resolve it.</summary>
    private static LockedCrate Locked(NativeComponent component, string name, string version) =>
        new(component.Id, component.CargoLock, name, version);

    /// <summary>One crate as a component's licence snapshot would record it.</summary>
    private static CrateLicenceRow Row(
        NativeComponent component,
        string name,
        string version,
        string? expression) =>
        new(component.Id, component.CrateLicences, name, version, expression);

    /// <summary>The policy with one vendored component's recorded licence replaced.</summary>
    private static DependencyPolicy Relicensed(DependencyPolicy policy, string id, string licence) =>
        policy with
        {
            VendoredAssets =
            [
                .. policy.VendoredAssets.Select(asset =>
                    string.Equals(asset.Id, id, StringComparison.Ordinal) ? asset with { Licence = licence } : asset),
            ],
        };

    /// <summary>The inventory with one component's manifest rows relicensed.</summary>
    private static VendoredInventory Relicensed(VendoredInventory vendored, string id, string licence) =>
        vendored with
        {
            ManifestRows =
            [
                .. vendored.ManifestRows.Select(row =>
                    string.Equals(row.Component, id, StringComparison.Ordinal) ? row with { Licence = licence } : row),
            ],
        };

    /// <summary>The policy with one extra path declared against a vendored component.</summary>
    private static DependencyPolicy Declaring(DependencyPolicy policy, string id, string path) =>
        policy with
        {
            VendoredAssets =
            [
                .. policy.VendoredAssets.Select(asset => string.Equals(asset.Id, id, StringComparison.Ordinal)
                    ? asset with { Paths = [.. asset.Paths, path] }
                    : asset),
            ],
        };

    /// <summary>A manifest row for <paramref name="path"/>, carrying the component's own licence.</summary>
    private static VendoredFile Row(VendoredAsset asset, string path) =>
        new(asset.Id, asset.Manifest, path, "0.0", asset.Licence, "", "", "", "", "", "", "");

    private static PolicyPackage Entry(string id, string licence) =>
        new(id, licence, "deliberate self-test fixture — not a real dependency", Restriction.None, [], null);

    private static PackageUse Use(string projectDirectory, string id, string version) =>
        new(projectDirectory, $"{projectDirectory}/packages.lock.json", "net10.0", id, version);

    private static Dictionary<string, NuspecLicence> ObservedFromPolicy(
        DependencyPolicy policy,
        DependencyGraph graph)
    {
        var map = new Dictionary<string, NuspecLicence>(StringComparer.Ordinal);
        foreach (PackageUse use in PolicyEvaluator.DistinctPackages(graph))
        {
            if (policy.Find(use.Id) is { } entry)
            {
                map[use.CacheKey] = new NuspecLicence(entry.Licence, DeclaresNothing: false);
            }
        }

        return map;
    }

    private static Dictionary<string, NuspecLicence> Override(
        IReadOnlyDictionary<string, NuspecLicence> observed,
        string key,
        NuspecLicence licence)
    {
        var copy = new Dictionary<string, NuspecLicence>(observed, StringComparer.Ordinal)
        {
            [key] = licence,
        };
        return copy;
    }

    private static Dictionary<string, NuspecLicence> Without(
        IReadOnlyDictionary<string, NuspecLicence> observed,
        string key)
    {
        var copy = new Dictionary<string, NuspecLicence>(observed, StringComparer.Ordinal);
        copy.Remove(key);
        return copy;
    }

    private static string Render(IReadOnlyList<string> codes) =>
        codes.Count == 0 ? "(no findings)" : string.Join(", ", codes);
}
