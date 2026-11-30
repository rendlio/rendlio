using System.Text.Json;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// The filesystem half of the native-component checks, kept out of <see cref="PolicyEvaluator"/>
/// for the reason <see cref="VendoredAssetScanner"/> is: the evaluation stays pure, so
/// <see cref="SelfTest"/> can run the same rules over a crate tree this repo does not have.
/// <para>
/// It answers three questions, and the only thing it judges is scope. Which crates each declared
/// <c>Cargo.lock</c> resolves; what each declared licence snapshot says those crates declare about
/// themselves; and which <c>Cargo.lock</c> files exist in the tree at all, so one that no entry
/// names is a finding rather than an omission nobody looks for. The third carries the judgment:
/// <see cref="ProbeRoot"/> is not swept, so a lock there is not a fact this scanner reports and
/// DEP017 cannot be raised over it. What a reported fact then MEANS stays
/// <see cref="PolicyEvaluator"/>'s.
/// </para>
/// </summary>
internal static class NativeComponentScanner
{
    /// <summary>The lock file Cargo writes, and the file the inverse sweep looks for.</summary>
    internal const string CargoLockName = "Cargo.lock";

    /// <summary>
    /// The one subtree the sweep does not enter, as a repo-relative forward-slashed path. It holds
    /// the discovery memos' measurement inputs — the spike probe crates ADR-019 §Decision 7 tells a
    /// future version bump to RE-RUN — and a lock file is what running one produces. Nothing under
    /// <c>docs/</c> reaches a shipped artifact, so a probe's resolve graph is evidence about an
    /// upstream rather than a tree this repo builds and ships; DEP017 would name a remedy
    /// (declare a <c>nativeComponents</c> entry) that is wrong for it in both directions, since the
    /// entry would attest a component that ships nothing. The probes' locks are gitignored besides,
    /// so this carve-out only ever covers a developer's own scratch.
    /// </summary>
    internal const string ProbeRoot = "docs/internal/discovery";

    /// <summary>What one scan produced.</summary>
    /// <param name="Inventory">The observed facts.</param>
    /// <param name="Findings">DEP001 findings for an input that could not be read.</param>
    /// <param name="Unreadable">True when a file the policy names could not be read at all (exit 2).</param>
    internal sealed record Result(NativeInventory Inventory, IReadOnlyList<Finding> Findings, bool Unreadable);

    /// <summary>Scans <paramref name="repoRoot"/> for everything <paramref name="policy"/> declares.</summary>
    internal static Result Scan(string repoRoot, DependencyPolicy policy)
    {
        var findings = new List<Finding>();
        var crates = new List<LockedCrate>();
        var rows = new List<CrateLicenceRow>();
        bool unreadable = false;

        foreach (NativeComponent component in policy.NativeComponents
            .OrderBy(static component => component.Id, StringComparer.Ordinal))
        {
            unreadable |= !ReadLock(repoRoot, component, crates, findings);
            unreadable |= !ReadSnapshot(repoRoot, component, rows, findings);
        }

        return new Result(new NativeInventory(crates, rows, FindCargoLockFiles(repoRoot)), findings, unreadable);
    }

    /// <summary>
    /// Every <c>Cargo.lock</c> present in the working tree, as repo-relative forward-slashed paths
    /// in ordinal order. Whole-tree rather than scoped to one root, because a crate tree has no
    /// fixed home the way <c>src/</c> is the vendored sweep's: FS-11 §5 puts the built library in
    /// <c>runtimes/&lt;rid&gt;/native/</c> and says nothing about where its sources live. Build
    /// output and VCS state are skipped for the reason <see cref="RepoScanner"/> skips them — a
    /// lock file under <c>target/</c> or <c>artifacts/</c> is a copy with no provenance of its own
    /// — and <see cref="ProbeRoot"/> is skipped for a reason of its own.
    /// <para>
    /// It reads the FILESYSTEM, not the index: an uncommitted lock counts. That is the direction
    /// that makes DEP017 worth having, because the commit that first brings a crate tree into the
    /// repo is exactly the one that has not declared it yet — and the developer running the gate
    /// before that commit is who the finding is for.
    /// </para>
    /// </summary>
    internal static IReadOnlyList<string> FindCargoLockFiles(string repoRoot)
    {
        var found = new List<string>();
        Walk(repoRoot, repoRoot, found);
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    private static void Walk(string repoRoot, string directory, List<string> found)
    {
        string candidate = Path.Combine(directory, CargoLockName);
        if (File.Exists(candidate))
        {
            found.Add(RepoLocator.Relative(repoRoot, candidate));
        }

        IEnumerable<string> children;
        try
        {
            children = Directory.EnumerateDirectories(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (string child in children)
        {
            string name = Path.GetFileName(child);
            if (RepoScanner.SkippedDirectories.Contains(name, StringComparer.OrdinalIgnoreCase)
                || string.Equals(name, "target", StringComparison.OrdinalIgnoreCase)
                || string.Equals(RepoLocator.Relative(repoRoot, child), ProbeRoot, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Walk(repoRoot, child, found);
        }
    }

    private static bool ReadLock(
        string repoRoot,
        NativeComponent component,
        List<LockedCrate> crates,
        List<Finding> findings)
    {
        if (!TryRead(repoRoot, component.CargoLock, findings, out string? text))
        {
            return false;
        }

        if (!TryParseCargoLock(text, component, crates, out string detail))
        {
            findings.Add(Finding.At(
                component.CargoLock,
                Message.Dep001CargoLockShape(component.CargoLock, detail)));
            return false;
        }

        return true;
    }

    private static bool ReadSnapshot(
        string repoRoot,
        NativeComponent component,
        List<CrateLicenceRow> rows,
        List<Finding> findings)
    {
        if (!TryRead(repoRoot, component.CrateLicences, findings, out string? text))
        {
            return false;
        }

        if (!TryParseSnapshot(text, component, rows, out string detail))
        {
            findings.Add(Finding.At(
                component.CrateLicences,
                Message.Dep001CrateLicencesShape(component.CrateLicences, detail)));
            return false;
        }

        return true;
    }

    private static bool TryRead(string repoRoot, string relativePath, List<Finding> findings, out string text)
    {
        text = string.Empty;
        if (relativePath.Length == 0)
        {
            // A blank path is a DEP002 the loader already reported; do not report it twice as a
            // read failure of the repo root.
            return false;
        }

        try
        {
            text = File.ReadAllText(RepoLocator.Absolute(repoRoot, relativePath));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            findings.Add(Finding.At(relativePath, Message.Dep001CannotRead(relativePath, ex.Message)));
            return false;
        }
    }

    /// <summary>
    /// Reads the <c>[[package]]</c> blocks of a <c>Cargo.lock</c> into
    /// <paramref name="crates"/>.
    /// <para>
    /// Deliberately a line reader over the subset Cargo writes rather than a TOML parser: the tool
    /// takes no package dependencies (ADR-007 — a gate that decides which dependencies may enter
    /// must not widen the graph it polices), and the file is machine-generated in one shape. What
    /// it understands is a <c>[[package]]</c> header followed by unindented <c>key = "value"</c>
    /// lines; any other line beginning <c>[</c> ends the block, so <c>[[patch.unused]]</c> and
    /// <c>[metadata]</c> contribute nothing, and the indented elements of a <c>dependencies = [</c>
    /// array are not keys and are skipped. A block whose <c>name</c> or <c>version</c> is missing
    /// is a shape error rather than a silently dropped crate.
    /// </para>
    /// <para>
    /// A <c>[[package]]</c> with no <c>source</c> is a path or workspace member — the shim's own
    /// crate — and is NOT a third-party dependency to attest. That is Cargo's own distinction:
    /// everything resolved from a registry or a git remote carries <c>source</c>.
    /// </para>
    /// </summary>
    private static bool TryParseCargoLock(
        string text,
        NativeComponent component,
        List<LockedCrate> crates,
        out string detail)
    {
        var read = new List<LockedCrate>();
        bool inPackage = false;
        string? name = null;
        string? version = null;
        bool hasSource = false;
        int blocks = 0;

        bool CloseBlock(out string error)
        {
            error = string.Empty;
            if (!inPackage)
            {
                return true;
            }

            blocks++;
            if (name is null || version is null)
            {
                error = $"a [[package]] block has no {(name is null ? "name" : "version")}";
                return false;
            }

            if (hasSource)
            {
                read.Add(new LockedCrate(component.Id, component.CargoLock, name, version));
            }

            inPackage = false;
            name = null;
            version = null;
            hasSource = false;
            return true;
        }

        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith('[') && !CloseBlock(out detail))
            {
                return false;
            }

            if (string.Equals(line.Trim(), "[[package]]", StringComparison.Ordinal))
            {
                inPackage = true;
                continue;
            }

            if (!inPackage)
            {
                continue;
            }

            if (Value(line, "name") is { } crateName)
            {
                name = crateName;
            }
            else if (Value(line, "version") is { } crateVersion)
            {
                version = crateVersion;
            }
            else if (Value(line, "source") is not null)
            {
                hasSource = true;
            }
        }

        if (!CloseBlock(out detail))
        {
            return false;
        }

        if (blocks == 0)
        {
            detail = "no [[package]] block at all — a lock file that resolves nothing cannot be the "
                + "record of a crate tree";
            return false;
        }

        crates.AddRange(read);
        detail = string.Empty;
        return true;
    }

    /// <summary>
    /// The value of an unindented <c>key = "value"</c> line, or <see langword="null"/>. Unindented
    /// on purpose: inside <c>dependencies = [</c> the array elements are quoted strings on indented
    /// lines, and one of them reading as a key would invent a crate.
    /// </summary>
    private static string? Value(string line, string key)
    {
        if (!line.StartsWith(key, StringComparison.Ordinal))
        {
            return null;
        }

        string rest = line[key.Length..].TrimStart();
        if (!rest.StartsWith('='))
        {
            return null;
        }

        rest = rest[1..].Trim();
        int first = rest.IndexOf('"');
        int last = rest.LastIndexOf('"');
        return first >= 0 && last > first ? rest[(first + 1)..last] : null;
    }

    /// <summary>
    /// Reads a crate-licence snapshot — the shape <c>cargo license --json</c> writes — into
    /// <paramref name="rows"/>: a JSON array whose elements carry <c>name</c>, <c>version</c> and
    /// the crate's own <c>license</c> expression. Extra fields are ignored rather than rejected,
    /// because this file is a tool's output rather than a record a reviewer writes: the strict
    /// unknown-field rule belongs to <c>spec/dependency-policy.json</c>, where an unrecognised key
    /// means a reviewer's intent went unread.
    /// </summary>
    private static bool TryParseSnapshot(
        string json,
        NativeComponent component,
        List<CrateLicenceRow> rows,
        out string detail)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            detail = ex.Message;
            return false;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                detail = "the document root is not an array of crate rows";
                return false;
            }

            var read = new List<CrateLicenceRow>();
            foreach (JsonElement element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    detail = "an element is not an object";
                    return false;
                }

                string name = Text(element, "name");
                string version = Text(element, "version");
                if (name.Length == 0 || version.Length == 0)
                {
                    detail = "an element has no 'name' or no 'version'";
                    return false;
                }

                string licence = Text(element, "license");
                read.Add(new CrateLicenceRow(
                    component.Id,
                    component.CrateLicences,
                    name,
                    version,
                    licence.Length == 0 ? null : licence));
            }

            rows.AddRange(read);
            detail = string.Empty;
            return true;
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
