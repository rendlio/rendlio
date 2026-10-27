using System.Text.Json;

namespace Rendlio.Tools.FontProfiles;

/// <summary>An archive one or more of a profile's files are extracted from.</summary>
/// <param name="Id">The id a file row names.</param>
/// <param name="Url">The canonical URL the archive is fetched from.</param>
/// <param name="Sha256">Lower-case hex SHA-256 of the archive's bytes.</param>
/// <param name="SizeBytes">The archive's length.</param>
/// <param name="Root">The single top-level directory inside the archive.</param>
internal sealed record SourceArchive(string Id, string Url, string Sha256, long SizeBytes, string Root);

/// <summary>Where one of a profile's files comes from, and under what licence.</summary>
/// <param name="File">The file's name in the profile directory — the key into the lock.</param>
/// <param name="Licence">SPDX id, as <c>spec/dependency-policy.json</c> spells one.</param>
/// <param name="LicenceFile">Repo-relative path of the licence text that governs the file.</param>
/// <param name="Url">The canonical URL, or null when the file comes out of an archive.</param>
/// <param name="Archive">The archive's id, or null when the file has its own URL.</param>
/// <param name="Member">The path inside the archive, or null.</param>
/// <param name="UpstreamRepo">The upstream project.</param>
/// <param name="UpstreamCommit">The commit or tag commit the bytes belong to.</param>
/// <param name="UpstreamPath">The path within that upstream.</param>
internal sealed record SourceFile(
    string File,
    string Licence,
    string LicenceFile,
    string? Url,
    string? Archive,
    string? Member,
    string UpstreamRepo,
    string UpstreamCommit,
    string UpstreamPath);

/// <summary>
/// A profile's <c>sources.lock.json</c> — where every locked byte comes from.
/// </summary>
/// <param name="SchemaVersion">Schema version of the file. <c>1</c>.</param>
/// <param name="Profile">The profile.</param>
/// <param name="Archives">Archives files are extracted from.</param>
/// <param name="Files">One row per file in the profile.</param>
/// <remarks>
/// <para><strong>Why the profile has two committed records and not one.</strong>
/// <c>fonts.lock.json</c> is FS-13 §2.5's lock and answers one question — is this directory the
/// profile that was locked — which is the question a gate asks and the only one a run may proceed
/// on. This file answers a different one: where would a machine that does not have these bytes get
/// them, and under what licence. Merging them would put a URL in the gate's path, and the whole
/// point of the lock is that verifying it needs no network.</para>
/// <para><strong>One SHA-256, not two.</strong> The per-file hash lives in the lock and nowhere
/// else. This file names an archive's hash — which is a fetch-time artefact and belongs to no
/// profile file — and otherwise carries coordinates only, so there is no second copy of a hash to
/// drift. <c>Rendlio.Tools.FontProfiles.Tests</c> pins the two files to the same file set.</para>
/// </remarks>
internal sealed record SourcesLock(
    int SchemaVersion,
    string Profile,
    IReadOnlyList<SourceArchive> Archives,
    IReadOnlyList<SourceFile> Files);

/// <summary>Reads a profile's <c>sources.lock.json</c>, with the same strictness as the lock reader.</summary>
internal static class SourcesLockReader
{
    private static readonly string[] TopLevelFields = ["schemaVersion", "profile", "archives", "files"];

    private static readonly string[] ArchiveFields = ["id", "url", "sha256", "sizeBytes", "root"];

    private static readonly string[] FileFields =
    [
        "file", "licence", "licenceFile", "url", "archive", "member",
        "upstreamRepo", "upstreamCommit", "upstreamPath",
    ];

    /// <summary>What one read produced.</summary>
    /// <param name="Sources">The manifest, or null.</param>
    /// <param name="Findings">One line per problem.</param>
    internal sealed record Result(SourcesLock? Sources, IReadOnlyList<Finding> Findings);

    /// <summary>Loads the committed fetch manifest of one profile.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="profile">The profile name.</param>
    /// <returns>The manifest, or the reasons it could not be read.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Load(string repoRoot, string profile)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(profile);

        string relative = FontProfile.SourcesPath(profile);
        try
        {
            return Read(File.ReadAllText(RepoLocator.Absolute(repoRoot, relative)), relative, profile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Result(null, [Finding.Of(Message.Fnt001CannotRead(relative, ex.Message))]);
        }
    }

    /// <summary>Reads a fetch manifest from its text.</summary>
    /// <param name="json">The file's text.</param>
    /// <param name="displayPath">How the file is named in findings.</param>
    /// <param name="expectedProfile">The profile the file was read for.</param>
    /// <returns>The manifest, or the reasons it could not be read.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Read(string json, string displayPath, string expectedProfile)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(displayPath);
        ArgumentNullException.ThrowIfNull(expectedProfile);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return new Result(null, [Finding.Of(Message.Fnt001NotJson(displayPath, ex.Message))]);
        }

        using (document)
        {
            var findings = new List<Finding>();
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new Result(
                    null,
                    [Finding.Of(Message.Fnt001NotJson(displayPath, "the document root is not an object"))]);
            }

            RejectUnknown(root, TopLevelFields, displayPath, string.Empty, findings);

            if (!root.TryGetProperty("schemaVersion", out JsonElement version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out int schemaVersion)
                || schemaVersion != FontLock.SupportedSchemaVersion)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(displayPath, "'schemaVersion' is missing or unsupported")));
                schemaVersion = 0;
            }

            string profile = Text(root, "profile") ?? string.Empty;
            if (!string.Equals(profile, expectedProfile, StringComparison.Ordinal))
            {
                findings.Add(Finding.Of(Message.Fnt002ProfileMismatch(displayPath, profile, expectedProfile)));
            }

            List<SourceArchive> archives = ReadArchives(root, displayPath, findings);
            List<SourceFile> files = ReadFiles(root, displayPath, archives, findings);

            return findings.Count > 0
                ? new Result(null, findings)
                : new Result(new SourcesLock(schemaVersion, profile, archives, files), []);
        }
    }

    private static List<SourceArchive> ReadArchives(JsonElement root, string path, List<Finding> findings)
    {
        var archives = new List<SourceArchive>();
        if (!root.TryGetProperty("archives", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Finding.Of(Message.Fnt002Field(path, "'archives' is missing or not an array")));
            return archives;
        }

        foreach (JsonElement element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(path, "an 'archives' element is not an object")));
                continue;
            }

            RejectUnknown(element, ArchiveFields, path, "archives[].", findings);

            string? id = Text(element, "id");
            string? url = Text(element, "url");
            string? sha = Text(element, "sha256");
            string? root2 = Text(element, "root");
            if (id is null || url is null || root2 is null || sha is null || !FontLockReader.IsSha256(sha))
            {
                findings.Add(Finding.Of(Message.Fnt002Field(
                    path,
                    $"archive '{id ?? "(unnamed)"}' needs id, url, root and a lower-case hex sha256")));
                continue;
            }

            long size = element.TryGetProperty("sizeBytes", out JsonElement bytes)
                && bytes.ValueKind == JsonValueKind.Number
                && bytes.TryGetInt64(out long value)
                    ? value
                    : -1;
            if (size < 0)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(path, $"archive '{id}' has no non-negative 'sizeBytes'")));
                continue;
            }

            archives.Add(new SourceArchive(id, url, sha, size, root2));
        }

        return archives;
    }

    private static List<SourceFile> ReadFiles(
        JsonElement root,
        string path,
        List<SourceArchive> archives,
        List<Finding> findings)
    {
        var files = new List<SourceFile>();
        if (!root.TryGetProperty("files", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Finding.Of(Message.Fnt002Field(path, "'files' is missing or not an array")));
            return files;
        }

        foreach (JsonElement element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(path, "a 'files' element is not an object")));
                continue;
            }

            RejectUnknown(element, FileFields, path, "files[].", findings);

            string? file = Text(element, "file");
            string? licence = Text(element, "licence");
            string? licenceFile = Text(element, "licenceFile");
            string? url = Text(element, "url");
            string? archive = Text(element, "archive");
            string? member = Text(element, "member");

            if (file is null || licence is null || licenceFile is null)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(
                    path,
                    $"'{file ?? "(unnamed)"}' needs file, licence and licenceFile")));
                continue;
            }

            // Exactly one route to the bytes. A row carrying both would leave the fetcher to pick,
            // and a row carrying neither is a file nothing can produce — either way the manifest
            // would describe a profile that cannot be materialised from it.
            bool hasUrl = url is not null;
            bool hasArchive = archive is not null && member is not null;
            if (hasUrl == hasArchive)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(
                    path,
                    $"'{file}' must name exactly one of 'url' or 'archive' + 'member'")));
                continue;
            }

            if (hasArchive && !archives.Any(candidate => string.Equals(candidate.Id, archive, StringComparison.Ordinal)))
            {
                findings.Add(Finding.Of(Message.Fnt002Field(
                    path,
                    $"'{file}' names archive '{archive}', which 'archives' does not declare")));
                continue;
            }

            files.Add(new SourceFile(
                file,
                licence,
                licenceFile,
                url,
                archive,
                member,
                Text(element, "upstreamRepo") ?? string.Empty,
                Text(element, "upstreamCommit") ?? string.Empty,
                Text(element, "upstreamPath") ?? string.Empty));
        }

        return files;
    }

    private static void RejectUnknown(
        JsonElement element,
        string[] declared,
        string path,
        string prefix,
        List<Finding> findings)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!declared.Contains(property.Name, StringComparer.Ordinal))
            {
                findings.Add(Finding.Of(Message.Fnt002Field(
                    path,
                    $"'{prefix}{property.Name}' is not one of {string.Join(", ", declared)}")));
            }
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text
            ? text
            : null;
}
