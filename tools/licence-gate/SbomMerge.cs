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
/// </summary>
internal static class SbomMerge
{
    /// <summary>
    /// The <c>bom-ref</c> prefix every component this tool writes carries. It identifies the set on
    /// re-merge and is what CI's post-merge assertion counts, so a silently dropped merge step
    /// fails the build instead of uploading a BOM that is missing the half no other tool can see.
    /// </summary>
    private const string RefPrefix = "vendored-asset:";

    private const string ComponentType = "file";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>What one merge produced.</summary>
    /// <param name="Components">How many components were written.</param>
    /// <param name="Findings">DEP001 findings for unreadable input, or the vendored-policy findings that stopped it.</param>
    /// <param name="Unreadable">True when the BOM could not be read or is not a CycloneDX document (exit 2).</param>
    internal sealed record Result(int Components, IReadOnlyList<Finding> Findings, bool Unreadable);

    /// <summary>
    /// Merges the components <paramref name="policy"/> declares into the BOM at
    /// <paramref name="sbomPath"/>, in place.
    /// </summary>
    /// <param name="policy">The parsed policy — its <c>vendoredAssets</c> entries are the components.</param>
    /// <param name="vendored">What the scanner read from those entries' manifests.</param>
    /// <param name="sbomPath">Absolute path of the CycloneDX json to rewrite.</param>
    /// <param name="displayPath">
    /// The path as the caller spelled it, used in every message. Output stays free of machine and
    /// user names for the reason every other path in this tool is repo-relative.
    /// </param>
    internal static Result Merge(
        DependencyPolicy policy,
        VendoredInventory vendored,
        string sbomPath,
        string displayPath)
    {
        // A BOM that omits, misdescribes or mislicenses a component is worse than one that never
        // claimed to cover it, so the rules run before the write rather than after it.
        IReadOnlyList<Finding> blocking = PolicyEvaluator.EvaluateVendored(policy, vendored);
        if (blocking.Count > 0)
        {
            return new Result(0, blocking, Unreadable: false);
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
                && reference.StartsWith(RefPrefix, StringComparison.Ordinal))
            {
                components.RemoveAt(i);
            }
        }

        int written = 0;
        foreach (VendoredFile row in Ordered(policy, vendored))
        {
            components.Add(Component(row));
            written++;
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

        return new Result(written, [], Unreadable: false);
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
        new(0, [Finding.At(displayPath, text)], Unreadable: true);
}
