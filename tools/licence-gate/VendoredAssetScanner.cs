using System.Text.Json;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// The filesystem half of the vendored-asset checks, kept out of <see cref="PolicyEvaluator"/> for
/// the reason <see cref="RepoScanner"/> is: the evaluation stays pure, so <see cref="SelfTest"/>
/// can run the same rules over an inventory this tree does not have.
/// <para>
/// It answers two questions and judges neither. Which of the policy's declared paths are really
/// there — by LISTING their directories and comparing names ordinally, never by asking
/// <c>File.Exists</c>, which says yes to a differently-cased name on Windows and no on the Linux
/// runner. And which vendorable binaries exist under <c>src/</c> at all, so an undeclared one is a
/// finding rather than an omission nobody looks for.
/// </para>
/// </summary>
internal static class VendoredAssetScanner
{
    /// <summary>
    /// Extensions that only vendoring produces: a font binary or a colour profile is never
    /// generated, never restored and never authored here, so one appearing under <c>src/</c> is a
    /// third-party component that ships. Widening this list is a deliberate edit, because every
    /// extension added to it turns a class of file into a DEP015 until it is declared.
    /// </summary>
    /// <remarks>
    /// <c>.icc</c> and <c>.icm</c> — the two spellings of an ICC colour profile — were the second
    /// deliberate widening (ADR-016). Until they were here, FS-07 §7 row 3's bundled sRGB profile
    /// could have been committed under <c>src/</c> with no policy entry, no licence, no evidence
    /// and no ADR, and this gate would have stayed green: the section existed and simply could not
    /// see the file. <c>.icm</c> carries no file in the tree today and is declared anyway, because
    /// a list that covers only what has already arrived stops covering the tree on the next commit.
    /// </remarks>
    internal static readonly string[] VendorableExtensions = [".icc", ".icm", ".otf", ".ttc", ".ttf"];

    /// <summary>The directory the vendorable-binary sweep covers, repo-relative.</summary>
    private const string ShippingRoot = "src";

    /// <summary>What one scan produced.</summary>
    /// <param name="Inventory">The observed facts.</param>
    /// <param name="Findings">DEP001 findings for a manifest that could not be read.</param>
    /// <param name="Unreadable">True when a manifest the policy names could not be read at all (exit 2).</param>
    internal sealed record Result(VendoredInventory Inventory, IReadOnlyList<Finding> Findings, bool Unreadable);

    /// <summary>Scans <paramref name="repoRoot"/> for everything <paramref name="policy"/> declares.</summary>
    internal static Result Scan(string repoRoot, DependencyPolicy policy)
    {
        var findings = new List<Finding>();
        var files = new List<string>();
        var rows = new List<VendoredFile>();
        bool unreadable = false;

        foreach (string declared in policy.VendoredAssets
            .SelectMany(static asset => asset.Paths)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal))
        {
            if (Exists(repoRoot, declared))
            {
                files.Add(declared);
            }
        }

        foreach (string manifest in policy.VendoredAssets
            .Select(static asset => asset.Manifest)
            .Where(static manifest => manifest.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal))
        {
            string absolute = RepoLocator.Absolute(repoRoot, manifest);
            string text;
            try
            {
                text = File.ReadAllText(absolute);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                findings.Add(Finding.At(manifest, Message.Dep001CannotRead(manifest, ex.Message)));
                unreadable = true;
                continue;
            }

            if (!TryReadManifest(text, manifest, rows, out string? detail))
            {
                findings.Add(Finding.At(manifest, Message.Dep001ManifestShape(manifest, detail)));
                unreadable = true;
            }
        }

        return new Result(
            new VendoredInventory(files, rows, FindVendorableBinaries(repoRoot)),
            findings,
            unreadable);
    }

    /// <summary>
    /// Every vendorable binary under <c>src/</c>, as repo-relative forward-slashed paths in ordinal
    /// order. Build output is skipped for the reason <see cref="RepoScanner"/> skips it: a copy of a
    /// vendored file in <c>bin/</c> is the same bytes with no provenance of its own, and reporting
    /// it would make the finding depend on whether the tree had been built.
    /// </summary>
    internal static IReadOnlyList<string> FindVendorableBinaries(string repoRoot)
    {
        var found = new List<string>();
        string root = RepoLocator.Absolute(repoRoot, ShippingRoot);
        if (Directory.Exists(root))
        {
            Walk(repoRoot, root, found);
        }

        found.Sort(StringComparer.Ordinal);
        return found;
    }

    /// <summary>
    /// Whether <paramref name="relativePath"/> is in the tree, decided by listing its parent
    /// directory and comparing the leaf name ORDINALLY. <c>File.Exists</c> would answer this
    /// question differently on the two platforms the project builds on
    /// (<c>docs/DEVELOPMENT.md</c> §6, row 2), so the one gate that reads a path out of a
    /// committed file and looks for it on disk does not ask it that way.
    /// </summary>
    private static bool Exists(string repoRoot, string relativePath)
    {
        int slash = relativePath.LastIndexOf('/');
        string directory = slash < 0 ? "." : relativePath[..slash];
        string leaf = slash < 0 ? relativePath : relativePath[(slash + 1)..];
        if (leaf.Length == 0)
        {
            return false;
        }

        string absolute = RepoLocator.Absolute(repoRoot, directory);
        try
        {
            return Directory.Exists(absolute)
                && Directory
                    .EnumerateFiles(absolute)
                    .Select(Path.GetFileName)
                    .Contains(leaf, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void Walk(string repoRoot, string directory, List<string> found)
    {
        IEnumerable<string> files;
        IEnumerable<string> children;
        try
        {
            files = Directory.EnumerateFiles(directory);
            children = Directory.EnumerateDirectories(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (string file in files)
        {
            // Case-insensitively, because the finding is about the bytes: a face committed as
            // .TTF is the same undeclared component as one committed as .ttf.
            if (VendorableExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            {
                found.Add(RepoLocator.Relative(repoRoot, file));
            }
        }

        foreach (string child in children)
        {
            if (!RepoScanner.SkippedDirectories.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
            {
                Walk(repoRoot, child, found);
            }
        }
    }

    /// <summary>
    /// Reads a provenance manifest into <paramref name="rows"/>. Exposed shape rules only: every
    /// row's own consistency with its bytes is the owning project's test, and its agreement with
    /// the policy is DEP011/DEP016.
    /// </summary>
    private static bool TryReadManifest(
        string json,
        string manifestPath,
        List<VendoredFile> rows,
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
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("components", out JsonElement components)
                || components.ValueKind != JsonValueKind.Array)
            {
                detail = "no 'components' array at the document root";
                return false;
            }

            int slash = manifestPath.LastIndexOf('/');
            string directory = slash < 0 ? string.Empty : manifestPath[..(slash + 1)];
            var read = new List<VendoredFile>();

            foreach (JsonElement component in components.EnumerateArray())
            {
                if (component.ValueKind != JsonValueKind.Object)
                {
                    detail = "a 'components' element is not an object";
                    return false;
                }

                string file = Text(component, "file");
                string name = Text(component, "name");
                if (file.Length == 0 || name.Length == 0)
                {
                    detail = "a 'components' element has no 'name' or no 'file'";
                    return false;
                }

                read.Add(new VendoredFile(
                    name,
                    manifestPath,
                    directory + file,
                    Text(component, "version"),
                    Text(component, "licence"),
                    Text(component, "supplier"),
                    Text(component, "originator"),
                    Text(component, "copyright"),
                    Text(component, "upstreamUrl"),
                    Text(component, "upstreamCommit"),
                    Text(component, "upstreamPath"),
                    Text(component, "sha256")));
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
