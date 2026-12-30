using System.Text.Json;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// Reads and validates <c>spec/dependency-policy.json</c>. Strict on purpose: an unknown field
/// or a missing attestation is a DEP002 error rather than a silent default, because a policy
/// file the gate half-understands is worse than no gate at all.
/// </summary>
internal static class PolicyLoader
{
    private const int SupportedVersion = 1;

    private static readonly string[] RootFields =
    [
        "version",
        "allowedLicences",
        "bannedLicencePatterns",
        "bannedPackagePatterns",
        "ciOnlyTools",
        "vendoredAssets",
        "nativeComponents",
        "packagedNatives",
        "packages",
    ];

    private static readonly string[] PackageFields = ["id", "licence", "evidence", "restriction", "projects", "why"];

    private static readonly string[] ToolFields = ["id", "patterns", "licence", "evidence", "why"];

    private static readonly string[] VendoredFields = ["id", "licence", "manifest", "paths", "evidence", "why"];

    private static readonly string[] NativeFields =
    [
        "id",
        "licence",
        "upstreamUrl",
        "upstreamTag",
        "upstreamCommit",
        "cargoLock",
        "crateLicences",
        "rustVersion",
        "rids",
        "crates",
        "evidence",
        "why",
    ];

    private static readonly string[] CrateFields = ["name", "version", "licence", "linked"];

    private static readonly string[] PackagedFields = ["id", "version", "packages", "parts", "evidence"];

    private static readonly string[] PartFields =
        ["name", "version", "licence", "in", "probes", "evidence", "offListReason"];

    /// <summary>What one load produced: a policy, or the findings that stopped it.</summary>
    /// <param name="Policy">The parsed policy, or <see langword="null"/> when anything was wrong.</param>
    /// <param name="Findings">DEP001/DEP002 findings, in discovery order.</param>
    /// <param name="Unreadable">True when the file could not be read or parsed at all (exit 2).</param>
    internal sealed record Result(DependencyPolicy? Policy, IReadOnlyList<Finding> Findings, bool Unreadable);

    /// <summary>Loads the policy from the repo root.</summary>
    internal static Result Load(string repoRoot)
    {
        string path = RepoLocator.Absolute(repoRoot, Message.PolicyRelativePath);
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fatal(Message.Dep001CannotRead(Message.PolicyRelativePath, ex.Message));
        }
    }

    /// <summary>Parses policy JSON. Exposed so the tests can drive malformed input without a temp tree.</summary>
    internal static Result Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return Fatal(Message.Dep002Json(ex.Message));
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Fatal(Message.Dep002Json("the document root is not an object"));
            }

            var findings = new List<Finding>();
            RejectUnknownFields(
                root,
                RootFields,
                findings,
                static field => Message.Dep002UnknownField(field, string.Join(", ", RootFields)));

            if (!root.TryGetProperty("version", out JsonElement version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out int parsed)
                || parsed != SupportedVersion)
            {
                findings.Add(Policy(Message.Dep002Version(
                    root.TryGetProperty("version", out JsonElement raw) ? raw.ToString() : "(absent)")));
                return new Result(null, findings, Unreadable: false);
            }

            IReadOnlyList<string> allowed = ReadStrings(root, "allowedLicences", findings, required: true);
            IReadOnlyList<string> bannedLicences = ReadStrings(root, "bannedLicencePatterns", findings, required: true);
            IReadOnlyList<string> bannedPackages = ReadStrings(root, "bannedPackagePatterns", findings, required: true);
            IReadOnlyList<CiOnlyTool> tools = ReadTools(root, findings);
            IReadOnlyList<VendoredAsset> vendored = ReadVendoredAssets(root, findings);
            IReadOnlyList<NativeComponent> native = ReadNativeComponents(root, findings);
            IReadOnlyList<PackagedNative> packaged = ReadPackagedNatives(root, findings);
            IReadOnlyList<PolicyPackage> packages = ReadPackages(root, findings);

            return findings.Count > 0
                ? new Result(null, findings, Unreadable: false)
                : new Result(
                    new DependencyPolicy(
                        allowed,
                        bannedLicences,
                        bannedPackages,
                        tools,
                        vendored,
                        native,
                        packages)
                    {
                        PackagedNatives = packaged,
                    },
                    findings,
                    Unreadable: false);
        }
    }

    private static List<CiOnlyTool> ReadTools(JsonElement root, List<Finding> findings)
    {
        var tools = new List<CiOnlyTool>();
        if (!root.TryGetProperty("ciOnlyTools", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Policy(Message.Dep002MissingField("ciOnlyTools")));
            return tools;
        }

        foreach (JsonElement element in array.EnumerateArray())
        {
            string? id = ReadString(element, "id");
            string label = id ?? "(unnamed)";
            RejectUnknownFields(element, ToolFields, findings, field => Message.Dep002EntryUnknownField(
                "ciOnlyTools", label, field, string.Join(", ", ToolFields)));

            string? licence = ReadString(element, "licence");
            string? evidence = ReadString(element, "evidence");
            List<string> patterns = ReadStrings(element, "patterns", findings, required: false);
            ReportMissing("ciOnlyTools", label, findings, ("id", id), ("licence", licence), ("evidence", evidence));
            if (patterns.Count == 0)
            {
                findings.Add(Policy(Message.Dep002EntryMissingField("ciOnlyTools", label, "patterns")));
            }

            tools.Add(new CiOnlyTool(label, patterns, licence ?? "", evidence ?? "", ReadString(element, "why")));
        }

        CheckOrderAndDuplicates("ciOnlyTools", [.. tools.Select(static tool => tool.Id)], findings);
        return tools;
    }

    /// <summary>
    /// The <c>vendoredAssets</c> section. Required, and allowed to be empty: a repo that vendors
    /// nothing says so, and a section deleted along with the components it described is a DEP002
    /// rather than a silent return to no coverage at all.
    /// </summary>
    private static List<VendoredAsset> ReadVendoredAssets(JsonElement root, List<Finding> findings)
    {
        var assets = new List<VendoredAsset>();
        if (!root.TryGetProperty(Message.VendoredSection, out JsonElement array)
            || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Policy(Message.Dep002MissingField(Message.VendoredSection)));
            return assets;
        }

        foreach (JsonElement element in array.EnumerateArray())
        {
            string? id = ReadString(element, "id");
            string label = id ?? "(unnamed)";
            RejectUnknownFields(element, VendoredFields, findings, field => Message.Dep002EntryUnknownField(
                Message.VendoredSection, label, field, string.Join(", ", VendoredFields)));

            string? licence = ReadString(element, "licence");
            string? manifest = ReadString(element, "manifest");
            string? evidence = ReadString(element, "evidence");
            List<string> paths = ReadStrings(element, "paths", findings, required: false);
            ReportMissing(
                Message.VendoredSection,
                label,
                findings,
                ("id", id),
                ("licence", licence),
                ("manifest", manifest),
                ("evidence", evidence));
            if (paths.Count == 0)
            {
                findings.Add(Policy(Message.Dep002EntryMissingField(Message.VendoredSection, label, "paths")));
            }

            assets.Add(new VendoredAsset(
                label,
                licence ?? "",
                manifest ?? "",
                paths,
                evidence ?? "",
                ReadString(element, "why")));
        }

        CheckOrderAndDuplicates(
            Message.VendoredSection,
            [.. assets.Select(static asset => asset.Id)],
            findings);
        return assets;
    }

    /// <summary>
    /// The <c>nativeComponents</c> section — the crate trees behind the native libraries this repo
    /// builds (FS-11 §5, FS-12 §15.1). Required, and allowed to be empty for the same reason
    /// <c>vendoredAssets</c> is: a repo that ships no native library says so, and the section
    /// disappearing along with the component it described must be a DEP002 rather than a silent
    /// return to no coverage. While it IS empty the gate still watches the tree — a
    /// <c>Cargo.lock</c> no entry names is DEP017, anywhere in the
    /// tree — so the first commit that adds a crate tree
    /// turns the section on whether or not it remembers to declare itself.
    /// </summary>
    private static List<NativeComponent> ReadNativeComponents(JsonElement root, List<Finding> findings)
    {
        var components = new List<NativeComponent>();
        if (!root.TryGetProperty(Message.NativeSection, out JsonElement array)
            || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Policy(Message.Dep002MissingField(Message.NativeSection)));
            return components;
        }

        foreach (JsonElement element in array.EnumerateArray())
        {
            string? id = ReadString(element, "id");
            string label = id ?? "(unnamed)";
            RejectUnknownFields(element, NativeFields, findings, field => Message.Dep002EntryUnknownField(
                Message.NativeSection, label, field, string.Join(", ", NativeFields)));

            string? licence = ReadString(element, "licence");
            string? upstreamUrl = ReadString(element, "upstreamUrl");
            string? upstreamTag = ReadString(element, "upstreamTag");
            string? upstreamCommit = ReadString(element, "upstreamCommit");
            string? cargoLock = ReadString(element, "cargoLock");
            string? crateLicences = ReadString(element, "crateLicences");
            string? rustVersion = ReadString(element, "rustVersion");
            string? evidence = ReadString(element, "evidence");
            List<string> rids = ReadStrings(element, "rids", findings, required: false);
            ReportMissing(
                Message.NativeSection,
                label,
                findings,
                ("id", id),
                ("licence", licence),
                ("upstreamUrl", upstreamUrl),
                ("upstreamTag", upstreamTag),
                ("upstreamCommit", upstreamCommit),
                ("cargoLock", cargoLock),
                ("crateLicences", crateLicences),
                ("rustVersion", rustVersion),
                ("evidence", evidence));
            if (rids.Count == 0)
            {
                findings.Add(Policy(Message.Dep002EntryMissingField(Message.NativeSection, label, "rids")));
            }

            components.Add(new NativeComponent(
                label,
                licence ?? "",
                upstreamUrl ?? "",
                upstreamTag ?? "",
                upstreamCommit ?? "",
                cargoLock ?? "",
                crateLicences ?? "",
                rids,
                ReadCrates(element, label, findings),
                evidence ?? "",
                ReadString(element, "why"))
            {
                RustVersion = rustVersion ?? "",
            });
        }

        CheckOrderAndDuplicates(
            Message.NativeSection,
            [.. components.Select(static component => component.Id)],
            findings);
        return components;
    }

    /// <summary>
    /// One native component's <c>crates</c> attestation. Rows are ordered and duplicate-free on
    /// <c>name/version</c> rather than on name alone: a crate tree legitimately carries one crate
    /// at two versions (<c>getrandom</c>, <c>hashbrown</c> and <c>syn</c> all do in the tree
    /// ADR-019 measured), and collapsing them would attest one version's licence for both.
    /// </summary>
    private static List<CrateAttestation> ReadCrates(JsonElement element, string label, List<Finding> findings)
    {
        var crates = new List<CrateAttestation>();
        if (!element.TryGetProperty("crates", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Policy(Message.Dep002EntryMissingField(Message.NativeSection, label, "crates")));
            return crates;
        }

        bool any = false;
        foreach (JsonElement crate in array.EnumerateArray())
        {
            any = true;
            if (crate.ValueKind != JsonValueKind.Object)
            {
                findings.Add(Policy(Message.Dep002BadCrate(label, "(not an object)")));
                continue;
            }

            string? name = ReadString(crate, "name");
            string? version = ReadString(crate, "version");
            string? licence = ReadString(crate, "licence");
            RejectUnknownFields(crate, CrateFields, findings, field => Message.Dep002EntryUnknownField(
                Message.NativeSection, $"{label}/{name ?? "(unnamed)"}", field, string.Join(", ", CrateFields)));

            if (string.IsNullOrWhiteSpace(name)
                || string.IsNullOrWhiteSpace(version)
                || string.IsNullOrWhiteSpace(licence))
            {
                // Blank counts as absent, the way ReportMissing treats every other mandatory field:
                // a crate attested with an empty licence would otherwise reach the evaluator and be
                // reported as a licence that is not on the allow list, which names the wrong defect.
                findings.Add(Policy(Message.Dep002BadCrate(label, name ?? "(unnamed)")));
                continue;
            }

            bool marked = crate.TryGetProperty("linked", out JsonElement linked);
            if (marked && linked.ValueKind != JsonValueKind.False)
            {
                // Only the exception is written down. A crate nobody marked is one that ships.
                findings.Add(Policy(Message.Dep002BadLinked(label, name)));
                continue;
            }

            crates.Add(new CrateAttestation(name, version, licence) { Linked = !marked });
        }

        if (!any)
        {
            findings.Add(Policy(Message.Dep002EntryMissingField(Message.NativeSection, label, "crates")));
        }

        CheckOrderAndDuplicates(
            $"{Message.NativeSection} '{label}' crates",
            [.. crates.Select(static crate => crate.Key)],
            findings);
        return crates;
    }

    /// <summary>
    /// The <c>packagedNatives</c> section: what the prebuilt native libraries inside NuGet packages are
    /// compiled from. Required, and allowed to be empty, as the other sections are.
    /// </summary>
    private static List<PackagedNative> ReadPackagedNatives(JsonElement root, List<Finding> findings)
    {
        var entries = new List<PackagedNative>();
        if (!root.TryGetProperty(Message.PackagedSection, out JsonElement array)
            || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Policy(Message.Dep002MissingField(Message.PackagedSection)));
            return entries;
        }

        foreach (JsonElement element in array.EnumerateArray())
        {
            string? id = ReadString(element, "id");
            string label = id ?? "(unnamed)";
            RejectUnknownFields(element, PackagedFields, findings, field => Message.Dep002EntryUnknownField(
                Message.PackagedSection, label, field, string.Join(", ", PackagedFields)));

            string? version = ReadString(element, "version");
            string? evidence = ReadString(element, "evidence");
            List<string> packages = ReadStrings(element, "packages", findings, required: false);
            List<PackagedPart> parts = ReadParts(element, label, findings);
            ReportMissing(
                Message.PackagedSection,
                label,
                findings,
                ("id", id),
                ("version", version),
                ("packages", packages.Count == 0 ? null : "present"),
                ("parts", parts.Count == 0 ? null : "present"),
                ("evidence", evidence));

            entries.Add(new PackagedNative(label, version ?? "", packages, parts, evidence ?? ""));
        }

        CheckOrderAndDuplicates(Message.PackagedSection, [.. entries.Select(static entry => entry.Id)], findings);
        return entries;
    }

    private static List<PackagedPart> ReadParts(JsonElement element, string label, List<Finding> findings)
    {
        var parts = new List<PackagedPart>();
        if (!element.TryGetProperty("parts", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            return parts;
        }

        foreach (JsonElement part in array.EnumerateArray())
        {
            string? name = ReadString(part, "name");
            string partLabel = $"{label}/{name ?? "(unnamed)"}";
            RejectUnknownFields(part, PartFields, findings, field => Message.Dep002EntryUnknownField(
                Message.PackagedSection, partLabel, field, string.Join(", ", PartFields)));

            string? licence = ReadString(part, "licence");
            string? evidence = ReadString(part, "evidence");
            List<string> families = ReadStrings(part, "in", findings, required: false);
            List<string> probes = ReadStrings(part, "probes", findings, required: false);
            ReportMissing(
                Message.PackagedSection,
                partLabel,
                findings,
                ("name", name),
                ("licence", licence),
                ("in", part.TryGetProperty("in", out _) ? "present" : null),
                ("probes", probes.Count > 0 || (families.Count > 0 && evidence is not null) ? "present" : null));
            foreach (string family in families
                .Where(static family => !PackagedNative.Families.Contains(family, StringComparer.Ordinal)))
            {
                findings.Add(Policy(Message.Dep002BadFamily(partLabel, family)));
            }

            parts.Add(new PackagedPart(
                name ?? "",
                ReadString(part, "version") ?? "",
                licence ?? "",
                families,
                probes,
                evidence ?? "",
                ReadString(part, "offListReason") ?? ""));
        }

        CheckOrderAndDuplicates(
            $"{Message.PackagedSection} '{label}' parts",
            [.. parts.Select(static part => part.Name)],
            findings);
        return parts;
    }

    private static List<PolicyPackage> ReadPackages(JsonElement root, List<Finding> findings)
    {
        var packages = new List<PolicyPackage>();
        if (!root.TryGetProperty("packages", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Policy(Message.Dep002MissingField("packages")));
            return packages;
        }

        foreach (JsonElement element in array.EnumerateArray())
        {
            string? id = ReadString(element, "id");
            string label = id ?? "(unnamed)";
            RejectUnknownFields(element, PackageFields, findings, field => Message.Dep002EntryUnknownField(
                "packages", label, field, string.Join(", ", PackageFields)));

            string? licence = ReadString(element, "licence");
            string? evidence = ReadString(element, "evidence");
            string? token = ReadString(element, "restriction");
            ReportMissing(
                "packages",
                label,
                findings,
                ("id", id),
                ("licence", licence),
                ("evidence", evidence),
                ("restriction", token));

            Restriction restriction = Restriction.None;
            if (token is not null && !TryParseRestriction(token, out restriction))
            {
                findings.Add(Policy(Message.Dep002Restriction(label, token)));
            }

            List<string> projects = ReadStrings(element, "projects", findings, required: false);
            var package = new PolicyPackage(
                label,
                licence ?? "",
                evidence ?? "",
                restriction,
                projects,
                ReadString(element, "why"));

            if (restriction == Restriction.ProjectsOnly && projects.Count == 0)
            {
                findings.Add(Policy(Message.Dep002ProjectsRequired(label)));
            }
            else if (restriction != Restriction.ProjectsOnly && projects.Count > 0)
            {
                findings.Add(Policy(Message.Dep002ProjectsUnexpected(label, package.RestrictionToken)));
            }

            packages.Add(package);
        }

        CheckOrderAndDuplicates("packages", [.. packages.Select(static package => package.Id)], findings);
        return packages;
    }

    /// <summary>
    /// Ids are listed in ordinal order with no duplicates, so a review diff shows exactly one
    /// added line per new dependency.
    /// </summary>
    private static void CheckOrderAndDuplicates(string section, IReadOnlyList<string> ids, List<Finding> findings)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < ids.Count; i++)
        {
            string id = ids[i];
            if (!seen.Add(id))
            {
                if (reported.Add(id))
                {
                    findings.Add(Policy(Message.Dep002Duplicate(section, id)));
                }

                continue;
            }

            if (i > 0
                && string.CompareOrdinal(ids[i - 1], id) > 0
                && !string.Equals(ids[i - 1], id, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(Policy(Message.Dep002OutOfOrder(section, id, ids[i - 1])));
            }
        }
    }

    private static bool TryParseRestriction(string token, out Restriction restriction)
    {
        switch (token)
        {
            case "none":
                restriction = Restriction.None;
                return true;
            case "not-in-src":
                restriction = Restriction.NotInSrc;
                return true;
            case "projects-only":
                restriction = Restriction.ProjectsOnly;
                return true;
            default:
                restriction = Restriction.None;
                return false;
        }
    }

    private static void ReportMissing(
        string section,
        string label,
        List<Finding> findings,
        params (string Field, string? Value)[] fields)
    {
        foreach ((string field, string? value) in fields)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                findings.Add(Policy(Message.Dep002EntryMissingField(section, label, field)));
            }
        }
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static List<string> ReadStrings(
        JsonElement element,
        string name,
        List<Finding> findings,
        bool required)
    {
        if (!element.TryGetProperty(name, out JsonElement array))
        {
            if (required)
            {
                findings.Add(Policy(Message.Dep002MissingField(name)));
            }

            return [];
        }

        if (array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Policy(Message.Dep002BadList(name)));
            return [];
        }

        var values = new List<string>();
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } text)
            {
                values.Add(text);
            }
            else
            {
                findings.Add(Policy(Message.Dep002BadList(name)));
            }
        }

        if (required && values.Count == 0)
        {
            findings.Add(Policy(Message.Dep002MissingField(name)));
        }

        return values;
    }

    private static void RejectUnknownFields(
        JsonElement element,
        string[] known,
        List<Finding> findings,
        Func<string, string> message)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!known.Contains(property.Name, StringComparer.Ordinal))
            {
                findings.Add(Policy(message(property.Name)));
            }
        }
    }

    private static Finding Policy(string text) => Finding.At(Message.PolicyRelativePath, text);

    private static Result Fatal(string text) => new(null, [Policy(text)], Unreadable: true);
}
