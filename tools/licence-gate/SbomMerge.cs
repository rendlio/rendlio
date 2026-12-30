using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// Splices the policy's vendored non-NuGet components into a CycloneDX BOM.
/// <para>
/// <c>dotnet-CycloneDX rendlio.sln</c> enumerates the NuGet package graph, so a font embedded as an
/// <c>EmbeddedResource</c> appears in nothing it writes — which is how ~3 MB of shipped third-party
/// binary came to be in no bill of materials at all (ADR-011). This is the other half of
/// <c>docs/DEVELOPMENT.md</c> §5's "record it in an ADR + SBOM": the ADR and the manifest exist,
/// and this puts the same components into the artifact a consumer audits.
/// </para>
/// <para>
/// Every field comes from the component's provenance manifest, never from a re-derivation here: the
/// SHA-256 a consumer verifies against the shipped bytes has exactly one source in this repo, and
/// the manifest is the file the owning project's own tests hash those bytes against. The merge is
/// idempotent — it removes every component it previously wrote before appending the current set —
/// so re-running it, or running it on a BOM that already carries an older declaration, converges.
/// </para>
/// <para>
/// For a release it is given the finished files too (<see cref="ReleaseContents"/>), and then the list
/// names what is in them and nothing else: a package that was resolved and left no file, a licence text
/// of a font that only the tests use and a crate for another platform are left out.
/// </para>
/// </summary>
internal static class SbomMerge
{
    /// <summary>
    /// The <c>bom-ref</c> prefix every vendored-file component this tool writes carries. It
    /// identifies the set on re-merge and is what CI's post-merge assertion counts, so a silently
    /// dropped merge step fails the build instead of uploading a BOM that is missing the half no
    /// other tool can see.
    /// </summary>
    private const string RefPrefix = "vendored-asset:";

    /// <summary>The <c>bom-ref</c> prefix of a native library this repo builds and ships.</summary>
    private const string NativeRefPrefix = "native-component:";

    /// <summary>The <c>bom-ref</c> prefix of one crate linked into such a library.</summary>
    private const string CrateRefPrefix = "native-crate:";

    /// <summary>Every prefix the merge owns — removed wholesale before the current set is appended.</summary>
    private static readonly string[] OwnedPrefixes =
    [
        RefPrefix,
        NativeRefPrefix,
        CrateRefPrefix,
        RustRefPrefix,
        PartRefPrefix,
        RuntimeRefPrefix,
        ImageRefPrefix,
    ];

    /// <summary>The <c>bom-ref</c> prefix of the Rust standard library inside such a library.</summary>
    private const string RustRefPrefix = "native-rust-std:";

    /// <summary>The <c>bom-ref</c> prefix of one project inside a prebuilt library from a package.</summary>
    private const string PartRefPrefix = "packaged-native:";

    /// <summary>The <c>bom-ref</c> prefix of the .NET runtime inside one self-contained archive.</summary>
    private const string RuntimeRefPrefix = "self-contained-runtime:";

    /// <summary>The <c>bom-ref</c> prefix of what only the container image brings.</summary>
    private const string ImageRefPrefix = "container-image:";

    /// <summary>What the generator's own components are called.</summary>
    private const string NuGetRefPrefix = "pkg:nuget/";

    private const string ComponentType = "file";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>What one merge produced.</summary>
    /// <param name="Components">How many vendored-file components were written.</param>
    /// <param name="NativeComponents">How many native-library components were written.</param>
    /// <param name="Crates">How many crate components were written.</param>
    /// <param name="Findings">DEP001 findings for unreadable input, or the policy findings that stopped it.</param>
    /// <param name="Unreadable">True when the BOM could not be read or is not a CycloneDX document (exit 2).</param>
    internal sealed record Result(
        int Components,
        int NativeComponents,
        int Crates,
        IReadOnlyList<Finding> Findings,
        bool Unreadable)
    {
        /// <summary>How many vendored components those files belong to.</summary>
        internal int Assets { get; init; }

        /// <summary>How many projects inside prebuilt libraries were written.</summary>
        internal int Parts { get; init; }

        /// <summary>
        /// What was left out because the release does not contain it: packages, vendored files, crates.
        /// Null when no release was given.
        /// </summary>
        internal (int Packages, int Files, int Crates)? LeftOut { get; init; }
    }

    /// <summary>
    /// Merges the components <paramref name="policy"/> declares into the BOM at
    /// <paramref name="sbomPath"/>, in place.
    /// </summary>
    /// <param name="policy">
    /// The parsed policy — its <c>vendoredAssets</c> and <c>nativeComponents</c> entries are the
    /// components.
    /// </param>
    /// <param name="vendored">What the scanner read from those entries' manifests.</param>
    /// <param name="native">What the scanner read from the native components' lock files.</param>
    /// <param name="sbomPath">Absolute path of the CycloneDX json to rewrite.</param>
    /// <param name="displayPath">
    /// The path as the caller spelled it, used in every message. Output stays free of machine and
    /// user names for the reason every other path in this tool is repo-relative.
    /// </param>
    /// <param name="release">
    /// The finished release, and then only what is in it is named; or null, and then everything the
    /// repository resolves and declares is.
    /// </param>
    internal static Result Merge(
        DependencyPolicy policy,
        VendoredInventory vendored,
        NativeInventory native,
        string sbomPath,
        string displayPath,
        ReleaseContents? release = null)
    {
        // A BOM that omits, misdescribes or mislicenses a component is worse than one that never
        // claimed to cover it, so the rules run before the write rather than after it.
        IReadOnlyList<Finding> blocking = PolicyEvaluator.EvaluateMergeable(policy, vendored, native);
        if (blocking.Count > 0)
        {
            return new Result(0, 0, 0, blocking, Unreadable: false);
        }

        string text;
        try
        {
            text = File.ReadAllText(sbomPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fatal(displayPath, Message.Dep001CannotRead(displayPath, ex.Message));
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text);
        }
        catch (JsonException ex)
        {
            return Fatal(displayPath, Message.Dep001SbomShape(displayPath, ex.Message));
        }

        if (root is not JsonObject bom)
        {
            return Fatal(displayPath, Message.Dep001SbomShape(displayPath, "the document root is not an object"));
        }

        if (StringValue(bom, "bomFormat") is not "CycloneDX")
        {
            return Fatal(
                displayPath,
                Message.Dep001SbomShape(displayPath, "no \"bomFormat\": \"CycloneDX\" at the document root"));
        }

        JsonArray components = Components(bom);
        for (int i = components.Count - 1; i >= 0; i--)
        {
            if (components[i] is JsonObject existing
                && StringValue(existing, "bom-ref") is { } reference
                && OwnedPrefixes.Any(prefix => reference.StartsWith(prefix, StringComparison.Ordinal)))
            {
                components.RemoveAt(i);
            }
        }

        List<VendoredFile> files = Ordered(policy, vendored);
        int packagesLeftOut = 0;
        int filesLeftOut = 0;
        if (release is not null)
        {
            var disagreements = new List<Finding>();
            packagesLeftOut = KeepShippedPackages(bom, components, release, displayPath, disagreements);
            filesLeftOut = KeepShippedFiles(files, release, displayPath, disagreements);
            CheckLibraries(policy, release, displayPath, disagreements);
            if (disagreements.Count > 0)
            {
                return new Result(
                    0,
                    0,
                    0,
                    [.. disagreements.Order(FindingComparer.Instance)],
                    Unreadable: false);
            }
        }

        foreach (VendoredFile row in files)
        {
            components.Add(Component(row));
        }

        int nativeWritten = 0;
        int crates = 0;
        int cratesLeftOut = 0;
        foreach (NativeComponent component in policy.NativeComponents
            .OrderBy(static component => component.Id, StringComparer.Ordinal))
        {
            components.Add(NativeLibrary(component, release));
            components.Add(RustStandardLibrary(component));
            nativeWritten++;

            foreach (CrateAttestation crate in component.Crates
                .OrderBy(static crate => crate.Key, StringComparer.Ordinal))
            {
                if (release is not null && !crate.Linked)
                {
                    cratesLeftOut++;
                    continue;
                }

                components.Add(Crate(component, crate));
                crates++;
            }
        }

        int parts = 0;
        foreach (PackagedNative library in policy.PackagedNatives)
        {
            foreach (PackagedPart part in library.Parts.Where(static part => part.In.Count > 0))
            {
                components.Add(Part(library, part));
                parts++;
            }
        }

        foreach ((string rid, string version) in release?.Runtimes ?? [])
        {
            components.Add(Runtime(rid, version));
        }

        if (release?.Image is { } image)
        {
            foreach ((string name, string version) in image.Frameworks)
            {
                components.Add(ImageFramework(name, version));
            }

            components.Add(BaseImage(image));
        }

        try
        {
            // ReplaceLineEndings rather than trusting the writer's: the artifact is produced on
            // Linux CI and inspected on Windows, and one newline convention is one fewer difference
            // between two runs of the same step.
            File.WriteAllBytes(
                sbomPath,
                Utf8NoBom.GetBytes(
                    bom.ToJsonString(new JsonSerializerOptions { WriteIndented = true })
                        .ReplaceLineEndings("\n") + "\n"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fatal(displayPath, Message.Dep001CannotWrite(displayPath, ex.Message));
        }

        return new Result(files.Count, nativeWritten, crates, [], Unreadable: false)
        {
            Assets = files.Select(static row => row.Component).Distinct(StringComparer.Ordinal).Count(),
            Parts = parts,
            LeftOut = release is null ? null : (packagesLeftOut, filesLeftOut, cratesLeftOut),
        };
    }

    /// <summary>
    /// Takes out every NuGet package that left no file in the release, from the components and from the
    /// dependency graph beside them, and reports a package that did and is not listed.
    /// </summary>
    /// <returns>How many were taken out.</returns>
    private static int KeepShippedPackages(
        JsonObject bom,
        JsonArray components,
        ReleaseContents release,
        string displayPath,
        List<Finding> findings)
    {
        var listed = new HashSet<string>(StringComparer.Ordinal);
        var removed = new HashSet<string>(StringComparer.Ordinal);
        for (int i = components.Count - 1; i >= 0; i--)
        {
            if (components[i] is not JsonObject component
                || StringValue(component, "bom-ref") is not { } reference
                || !reference.StartsWith(NuGetRefPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            string package = reference[NuGetRefPrefix.Length..].Replace('@', '/').ToLowerInvariant();
            listed.Add(package);
            if (!release.Packages.Contains(package))
            {
                removed.Add(reference);
                components.RemoveAt(i);
            }
        }

        foreach (string package in release.Packages.Except(listed).Order(StringComparer.Ordinal))
        {
            findings.Add(Finding.At(displayPath, Message.Dep019Package(displayPath, package, release.Display)));
        }

        if (bom["dependencies"] is JsonArray graph)
        {
            RemoveWhere(graph, node => node is JsonObject row && removed.Contains(StringValue(row, "ref") ?? ""));
            foreach (JsonArray edges in graph.OfType<JsonObject>().Select(static row => row["dependsOn"]).OfType<JsonArray>())
            {
                RemoveWhere(edges, node => node is JsonValue value
                    && value.TryGetValue(out string? reference)
                    && removed.Contains(reference));
            }
        }

        return removed.Count;
    }

    /// <summary>
    /// Takes out every vendored file whose bytes are nowhere in the release. One under <c>src/</c> is
    /// there to ship, so its absence is reported instead; one elsewhere that has the bytes of a shipped
    /// one is a second copy of it and is not named twice.
    /// </summary>
    /// <returns>How many were taken out.</returns>
    private static int KeepShippedFiles(
        List<VendoredFile> files,
        ReleaseContents release,
        string displayPath,
        List<Finding> findings)
    {
        VendoredFile[] toShip = [.. files.Where(static row => row.Path.StartsWith("src/", StringComparison.Ordinal))];
        findings.AddRange(toShip
            .Where(row => !release.Hashes.Contains(row.Sha256))
            .Select(row => Finding.At(displayPath, Message.Dep019Asset(displayPath, row.Path, release.Display))));

        var shipped = new HashSet<string>(toShip.Select(static row => row.Sha256), StringComparer.Ordinal);
        return files.RemoveAll(row => !toShip.Contains(row)
            && (shipped.Contains(row.Sha256) || !release.Hashes.Contains(row.Sha256)));
    }

    /// <summary>
    /// Every library this repository builds is in the release for every platform it is declared for, and
    /// none of them names the source of a crate that is marked as not linked.
    /// </summary>
    private static void CheckLibraries(
        DependencyPolicy policy,
        ReleaseContents release,
        string displayPath,
        List<Finding> findings)
    {
        foreach (NativeComponent component in policy.NativeComponents)
        {
            foreach (string rid in component.Rids)
            {
                ReleaseLibrary? library = release.Libraries.FirstOrDefault(library =>
                    library.Rid == rid && library.IsBuiltFrom(component.Id));
                if (library is null)
                {
                    findings.Add(Finding.At(
                        displayPath,
                        Message.Dep019Library(displayPath, component.Id, rid, release.Display)));
                    continue;
                }

                findings.AddRange(component.Crates
                    .Where(crate => !crate.Linked && library.NamesSourceOf(crate))
                    .Select(crate => Finding.At(
                        displayPath,
                        Message.Dep019Crate(displayPath, component.Id, crate.Key, rid))));
            }
        }
    }

    private static void RemoveWhere(JsonArray array, Func<JsonNode?, bool> gone)
    {
        for (int i = array.Count - 1; i >= 0; i--)
        {
            if (gone(array[i]))
            {
                array.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// The manifest rows the policy declares, in (component id, path) ordinal order — so two runs
    /// over the same tree append the same components in the same order.
    /// </summary>
    private static List<VendoredFile> Ordered(DependencyPolicy policy, VendoredInventory vendored)
    {
        var declared = new List<VendoredFile>();
        foreach (VendoredAsset asset in policy.VendoredAssets.OrderBy(static asset => asset.Id, StringComparer.Ordinal))
        {
            declared.AddRange(vendored.ManifestRows
                .Where(row => string.Equals(row.Component, asset.Id, StringComparison.Ordinal))
                .Where(row => string.Equals(row.Manifest, asset.Manifest, StringComparison.Ordinal))
                .Where(row => asset.Paths.Contains(row.Path, StringComparer.Ordinal))
                .OrderBy(static row => row.Path, StringComparer.Ordinal));
        }

        return declared;
    }

    /// <summary>
    /// One CycloneDX component. <c>type: file</c> because that is what it is — a file that ships
    /// inside the assembly, not a resolvable package — so <c>name</c> is its repo-relative path and
    /// there is no <c>purl</c> to give. The upstream coordinates go where CycloneDX puts
    /// coordinates it has no typed field for: an <c>externalReferences</c> entry for the repository
    /// and <c>properties</c> for the exact commit and path, which keeps them machine-readable
    /// instead of buried in the description.
    /// </summary>
    private static JsonObject Component(VendoredFile row)
    {
        var component = new JsonObject
        {
            ["type"] = ComponentType,
            ["bom-ref"] = RefPrefix + row.Path,
            ["name"] = row.Path,
        };

        Set(component, "version", row.Version);
        component["description"] = row.UpstreamPath.Length > 0
            ? $"{row.Component} {row.Version}, vendored from {row.UpstreamPath}"
            : $"{row.Component} {row.Version}, vendored";
        component["scope"] = "required";
        Set(component, "author", row.Originator);

        if (row.Supplier.Length > 0)
        {
            var supplier = new JsonObject { ["name"] = row.Supplier };
            if (row.UpstreamUrl.Length > 0)
            {
                supplier["url"] = new JsonArray { row.UpstreamUrl };
            }

            component["supplier"] = supplier;
        }

        Set(component, "copyright", row.Copyright);

        if (row.Licence.Length > 0)
        {
            component["licenses"] = new JsonArray
            {
                new JsonObject { ["license"] = new JsonObject { ["id"] = row.Licence } },
            };
        }

        if (row.Sha256.Length > 0)
        {
            component["hashes"] = new JsonArray
            {
                new JsonObject { ["alg"] = "SHA-256", ["content"] = row.Sha256 },
            };
        }

        if (row.UpstreamUrl.Length > 0)
        {
            var reference = new JsonObject { ["type"] = "vcs", ["url"] = row.UpstreamUrl };
            if (row.UpstreamPath.Length > 0 && row.UpstreamCommit.Length > 0)
            {
                reference["comment"] = $"{row.UpstreamPath} at {row.UpstreamCommit}";
            }

            component["externalReferences"] = new JsonArray { reference };
        }

        var properties = new JsonArray();
        Property(properties, "rendlio:vendored:component", row.Component);
        Property(properties, "rendlio:vendored:upstreamCommit", row.UpstreamCommit);
        Property(properties, "rendlio:vendored:upstreamPath", row.UpstreamPath);
        if (properties.Count > 0)
        {
            component["properties"] = properties;
        }

        return component;
    }

    /// <summary>
    /// One CycloneDX component for a native library this repo builds. <c>type: library</c> and no
    /// <c>purl</c>: the artifact ships inside the package under <c>runtimes/&lt;rid&gt;/native/</c>
    /// (FS-11 §5.3) and is resolvable from no registry. The pin the licence was read at — the
    /// upstream repository, its tag and the commit that tag resolved to — travels with it, because
    /// a native binary whose provenance is not in the BOM is the one component a consumer cannot
    /// re-derive for themselves.
    /// </summary>
    private static JsonObject NativeLibrary(NativeComponent component, ReleaseContents? release)
    {
        var library = new JsonObject
        {
            ["type"] = "library",
            ["bom-ref"] = NativeRefPrefix + component.Id,
            ["name"] = component.Id,
            ["description"] =
                $"native library built from {component.UpstreamUrl} at {component.UpstreamTag}, "
                + $"shipping for {string.Join(", ", component.Rids)}",
            ["scope"] = "required",
        };

        if (component.Licence.Length > 0)
        {
            library["licenses"] = new JsonArray
            {
                new JsonObject { ["license"] = new JsonObject { ["id"] = component.Licence } },
            };
        }

        if (component.UpstreamUrl.Length > 0)
        {
            library["externalReferences"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "vcs",
                    ["url"] = component.UpstreamUrl,
                    ["comment"] = $"{component.UpstreamTag} at {component.UpstreamCommit}",
                },
            };
        }

        var properties = new JsonArray();
        Property(properties, "rendlio:native:upstreamTag", component.UpstreamTag);
        Property(properties, "rendlio:native:upstreamCommit", component.UpstreamCommit);
        Property(properties, "rendlio:native:cargoLock", component.CargoLock);
        Property(properties, "rendlio:native:rids", string.Join(" ", component.Rids));

        // Which of them the container image holds, read out of the image: it is a build of its own, and
        // 1.0.2's did not have this library.
        Property(
            properties,
            "rendlio:native:containerImage",
            string.Join(
                " ",
                release?.Libraries
                    .Where(library => library.IsBuiltFrom(component.Id)
                        && release.Image?.Hashes.Contains(library.Hash) == true)
                    .Select(static library => library.Rid) ?? []));
        if (properties.Count > 0)
        {
            library["properties"] = properties;
        }

        return library;
    }

    /// <summary>
    /// One CycloneDX component for a crate linked into a native library. Unlike a vendored file
    /// this one DOES have a resolvable coordinate — <c>pkg:cargo/name@version</c> — so it carries a
    /// <c>purl</c>, which is what lets a consumer's vulnerability scanner match it against the
    /// RustSec advisory database. The licence is the policy's attestation rather than the crate's
    /// raw expression, because the attestation is the alternative Rendlio relies on and the two
    /// have been checked against each other (DEP011) before this line is reached.
    /// <para>
    /// A crate attestation — alone among the three kinds of component this file writes — may be a
    /// CONJUNCTION (<c>MIT AND Unicode-3.0</c>), because <see cref="PolicyEvaluator"/> checks a
    /// crate row conjunct by conjunct while a vendored asset's and a native library's own licence
    /// are matched against the allow-list whole. CycloneDX encodes the two cases differently, and
    /// the difference is not cosmetic: <c>license.id</c> admits one SPDX identifier from a closed
    /// enumeration, so a conjunction written there is a schema-invalid BOM and a licence no
    /// consumer's scanner can match. <see cref="Licences"/> is where that choice is made.
    /// </para>
    /// </summary>
    private static JsonObject Crate(NativeComponent component, CrateAttestation crate)
    {
        var library = new JsonObject
        {
            ["type"] = "library",
            ["bom-ref"] = $"{CrateRefPrefix}{component.Id}/{crate.Key}",
            ["name"] = crate.Name,
            ["version"] = crate.Version,
            ["purl"] = $"pkg:cargo/{crate.Name}@{crate.Version}",
            ["scope"] = "required",
            ["licenses"] = Licences(crate.Licence),
        };

        var properties = new JsonArray();
        Property(properties, "rendlio:native:component", component.Id);
        if (properties.Count > 0)
        {
            library["properties"] = properties;
        }

        return library;
    }

    /// <summary>
    /// The Rust standard library, which is compiled into every such library and which no lock file
    /// names. MIT is the alternative relied on, out of <c>MIT OR Apache-2.0</c>.
    /// </summary>
    private static JsonObject RustStandardLibrary(NativeComponent component) => new()
    {
        ["type"] = "library",
        ["bom-ref"] = RustRefPrefix + component.Id,
        ["name"] = "rust-std",
        ["version"] = component.RustVersion,
        ["description"] = $"the Rust standard library, compiled into {component.Id}",
        ["purl"] = $"pkg:github/rust-lang/rust@{component.RustVersion}",
        ["scope"] = "required",
        ["licenses"] = Licences("MIT"),
    };

    /// <summary>
    /// One project that is compiled into a prebuilt library from a package. The generator names the
    /// package, and the package's licence is that of its wrapper.
    /// </summary>
    private static JsonObject Part(PackagedNative library, PackagedPart part)
    {
        var component = new JsonObject
        {
            ["type"] = "library",
            ["bom-ref"] = $"{PartRefPrefix}{library.Id}/{part.Name}",
            ["name"] = part.Name,
        };

        Set(component, "version", part.Version);
        component["description"] =
            $"compiled into {library.Id} of {string.Join(", ", library.Packages)} {library.Version}";
        component["scope"] = "required";
        component["licenses"] = Licences(part.Licence);
        component["properties"] = new JsonArray
        {
            new JsonObject { ["name"] = "rendlio:packaged:library", ["value"] = library.Id },
            new JsonObject { ["name"] = "rendlio:packaged:platforms", ["value"] = string.Join(" ", part.In) },
        };
        return component;
    }

    /// <summary>The .NET runtime inside one self-contained archive, by the package it is published from.</summary>
    private static JsonObject Runtime(string rid, string version) => new()
    {
        ["type"] = "framework",
        ["bom-ref"] = RuntimeRefPrefix + rid,
        ["name"] = "Microsoft.NETCore.App.Runtime." + rid,
        ["version"] = version,
        ["description"] = $"the .NET runtime inside the self-contained archive for {rid}",
        ["purl"] = $"pkg:nuget/Microsoft.NETCore.App.Runtime.{rid}@{version}",
        ["scope"] = "required",
        ["licenses"] = Licences("MIT"),
    };

    /// <summary>One shared framework of the .NET inside the container image.</summary>
    private static JsonObject ImageFramework(string name, string version) => new()
    {
        ["type"] = "framework",
        ["bom-ref"] = ImageRefPrefix + name,
        ["name"] = $"{name}.Runtime.{ReleaseImage.Rid}",
        ["version"] = version,
        ["description"] = $"{name} of the .NET inside the container image",
        ["purl"] = $"pkg:nuget/{name}.Runtime.{ReleaseImage.Rid}@{version}",
        ["scope"] = "required",
        ["licenses"] = Licences("MIT"),
    };

    /// <summary>
    /// What the container image is built on. Its Linux packages are not ours to list one by one, and the
    /// entry says that they are there and are not listed; the digest is what a scanner looks them up by.
    /// It carries no licence, because it has as many as it has packages.
    /// </summary>
    private static JsonObject BaseImage(ReleaseImage image) => new()
    {
        ["type"] = "container",
        ["bom-ref"] = ImageRefPrefix + "base",
        ["name"] = image.BaseName,
        ["version"] = image.BaseTag,
        ["description"] =
            "what the container image is built on. The packages of its Linux system are in the image and are "
            + "not listed here one by one",
        ["hashes"] = new JsonArray { new JsonObject { ["alg"] = "SHA-256", ["content"] = image.BaseDigest } },
        ["purl"] = $"pkg:oci/{image.BaseName.Split('/')[^1]}@sha256%3A{image.BaseDigest}"
            + $"?repository_url={image.BaseName}&tag={image.BaseTag}",
        ["scope"] = "required",
    };

    /// <summary>
    /// One CycloneDX <c>licenses</c> array for an attested licence, in whichever of the format's
    /// two mutually exclusive shapes the attestation actually is.
    /// <para>
    /// A <c>licenses[]</c> element is <c>{"license": {"id": …}}</c> — one identifier drawn from
    /// CycloneDX's SPDX enumeration — OR <c>{"expression": …}</c>, an SPDX expression. A single id
    /// takes the first shape, because that is the one a consumer's tooling matches against its
    /// licence tables. Anything with more than one conjunct takes the second: <c>MIT AND
    /// Unicode-3.0</c> is in no enumeration, so writing it as an <c>id</c> produces a document that
    /// fails schema validation and a licence field that reads as an unknown single licence rather
    /// than as the two obligations it is. ADR-019's measured tree contains two such crates
    /// (<c>arrow-array</c>, <c>unicode-ident</c>), so this is the first tree the gate will police,
    /// not a hypothetical.
    /// </para>
    /// <para>
    /// Both the shape and the value are read off <see cref="SpdxExpression.Conjuncts"/>, never off
    /// the attestation as spelled. A single id written with redundant parentheses or padding —
    /// <c>(MIT)</c> — normalises to one conjunct, so every rule in <c>check</c> accepts it, and
    /// writing that spelling back out would put into <c>license.id</c> exactly what an <c>id</c>
    /// may not be: a string the enumeration does not carry. Emitting the conjuncts closes both
    /// branches, since <c>(MIT) AND Unicode-3.0</c> has the same spelling problem in an
    /// <c>expression</c> that merely happens to be legal there.
    /// </para>
    /// <para>
    /// Two more shapes come with the prebuilt libraries. A licence with an exception is an expression,
    /// however short; and one that SPDX does not know (<c>LicenseRef-…</c>) goes into
    /// <c>license.name</c>, because the enumeration has no place for it.
    /// </para>
    /// </summary>
    private static JsonArray Licences(string licence)
    {
        IReadOnlyList<string> conjuncts = SpdxExpression.Conjuncts(licence);
        string spdx = string.Join(" AND ", conjuncts);
        return conjuncts.Count > 1 || spdx.Contains(" WITH ", StringComparison.Ordinal)
            ? [new JsonObject { ["expression"] = spdx }]
            : [new JsonObject
            {
                ["license"] = new JsonObject
                {
                    [spdx.StartsWith("LicenseRef-", StringComparison.Ordinal) ? "name" : "id"] = spdx,
                },
            }];
    }

    /// <summary>
    /// The value of <paramref name="name"/> if it is a JSON string, otherwise null. Every other
    /// shape error in this file is a deliberate DEP001, and <c>GetValue&lt;string&gt;()</c> would
    /// break that: on a node holding a number, an object or an array it throws
    /// <see cref="InvalidOperationException"/>, which reaches the catch-all as exit 4 and a stack
    /// trace. A key of the wrong type is a malformed document, not a crash.
    /// </summary>
    private static string? StringValue(JsonObject owner, string name) =>
        owner[name] is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    /// <summary>The BOM's <c>components</c> array, added when the generator wrote none.</summary>
    private static JsonArray Components(JsonObject bom)
    {
        if (bom["components"] is JsonArray existing)
        {
            return existing;
        }

        var components = new JsonArray();
        bom["components"] = components;
        return components;
    }

    private static void Set(JsonObject component, string name, string value)
    {
        if (value.Length > 0)
        {
            component[name] = value;
        }
    }

    private static void Property(JsonArray properties, string name, string value)
    {
        if (value.Length > 0)
        {
            properties.Add(new JsonObject { ["name"] = name, ["value"] = value });
        }
    }

    private static Result Fatal(string displayPath, string text) =>
        new(0, 0, 0, [Finding.At(displayPath, text)], Unreadable: true);
}
