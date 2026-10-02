using System.Text.Json;

namespace Rendlio.Tools.LicenceGate;

/// <summary>
/// Reads a NuGet <c>packages.lock.json</c> into <see cref="PackageUse"/> rows. The lock file is
/// the authoritative resolved graph — direct, transitive and centrally-pinned-transitive entries
/// all appear in it, which is exactly the surface FS-12 §15.6 says the gate must cover.
/// </summary>
internal static class LockFileReader
{
    /// <summary><c>type: Project</c> entries are project references, not packages — they have no licence.</summary>
    private const string ProjectType = "Project";

    private static readonly string[] SupportedVersions = ["1", "2"];

    /// <summary>Parses one lock file. Shape problems become DEP001 findings rather than exceptions.</summary>
    /// <param name="json">The lock file's text.</param>
    /// <param name="projectDirectory">Repo-relative, forward-slashed directory holding the lock file.</param>
    /// <param name="lockFile">Repo-relative path of the lock file, for finding attribution.</param>
    /// <param name="findings">Collects DEP001 findings.</param>
    internal static IReadOnlyList<PackageUse> Read(
        string json,
        string projectDirectory,
        string lockFile,
        List<Finding> findings)
    {
        var uses = new List<PackageUse>();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            findings.Add(Finding.At(lockFile, Message.Dep001LockShape(lockFile, ex.Message)));
            return uses;
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                findings.Add(Finding.At(lockFile, Message.Dep001LockShape(lockFile, "the document root is not an object")));
                return uses;
            }

            if (!root.TryGetProperty("version", out JsonElement version))
            {
                findings.Add(Finding.At(lockFile, Message.Dep001LockShape(lockFile, "no 'version' field")));
                return uses;
            }

            string versionText = version.ValueKind == JsonValueKind.Number
                ? version.GetRawText()
                : version.ToString();
            if (!SupportedVersions.Contains(versionText, StringComparer.Ordinal))
            {
                findings.Add(Finding.At(lockFile, Message.Dep001LockVersion(lockFile, versionText)));
                return uses;
            }

            if (!root.TryGetProperty("dependencies", out JsonElement frameworks)
                || frameworks.ValueKind != JsonValueKind.Object)
            {
                findings.Add(Finding.At(lockFile, Message.Dep001LockShape(lockFile, "no 'dependencies' object")));
                return uses;
            }

            foreach (JsonProperty framework in frameworks.EnumerateObject())
            {
                if (framework.Value.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                foreach (JsonProperty package in framework.Value.EnumerateObject())
                {
                    if (package.Value.ValueKind != JsonValueKind.Object || IsProjectReference(package.Value))
                    {
                        continue;
                    }

                    uses.Add(new PackageUse(
                        projectDirectory,
                        lockFile,
                        framework.Name,
                        package.Name,
                        ReadResolved(package.Value)));
                }
            }
        }

        return uses;
    }

    private static bool IsProjectReference(JsonElement entry) =>
        entry.TryGetProperty("type", out JsonElement type)
        && type.ValueKind == JsonValueKind.String
        && string.Equals(type.GetString(), ProjectType, StringComparison.Ordinal);

    private static string ReadResolved(JsonElement entry) =>
        entry.TryGetProperty("resolved", out JsonElement resolved) && resolved.ValueKind == JsonValueKind.String
            ? resolved.GetString() ?? string.Empty
            : string.Empty;
}
