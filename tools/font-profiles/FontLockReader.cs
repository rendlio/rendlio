using System.Text.Json;

namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Reads a profile's <c>fonts.lock.json</c>.
/// </summary>
/// <remarks>
/// <para>Strict on purpose, and in the same shape as <c>HarnessConfigReader</c>: undeclared fields
/// are rejected, every field is required unless the doc comment says otherwise, and a problem
/// produces findings rather than an exception. A lock is a file where a typo is silent by
/// construction — a misspelled <c>sha256</c> key would leave the row unhashed and the profile
/// "verified".</para>
/// <para>Hashes are compared and stored lower-case. The reader does not fold case for the caller:
/// it rejects a row whose hash is not already 64 lower-case hex characters, because a lock is
/// written by <see cref="FontLockWriter"/> and a hand-edit that changed the case is a hand-edit
/// worth seeing.</para>
/// </remarks>
internal static class FontLockReader
{
    private static readonly string[] TopLevelFields =
        ["schemaVersion", "profile", "state", "requiredFamilies", "fonts"];

    private static readonly string[] EntryFields =
        ["family", "file", "sha256", "sizeBytes", "collectionFamilies"];

    /// <summary>The <c>state</c> tokens, and the enum each spells.</summary>
    private static readonly (string Token, FontProfileState State)[] States =
        [("locked", FontProfileState.Locked), ("unregistered", FontProfileState.Unregistered)];

    /// <summary>What one read produced: a lock, or the reasons there is not one.</summary>
    /// <param name="Lock">The lock, or null.</param>
    /// <param name="Findings">One line per problem, each naming the file.</param>
    internal sealed record Result(FontLock? Lock, IReadOnlyList<Finding> Findings);

    /// <summary>The <c>state</c> token for a state — the spelling <see cref="FontLockWriter"/> emits.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The token.</returns>
    internal static string Token(FontProfileState state) =>
        States.First(pair => pair.State == state).Token;

    /// <summary>Loads the committed lock of one profile.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="profile">The profile name.</param>
    /// <returns>The lock, or the reasons it could not be read.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Load(string repoRoot, string profile)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(profile);

        string relative = FontProfile.LockPath(profile);
        string absolute = RepoLocator.Absolute(repoRoot, relative);

        string text;
        try
        {
            text = File.ReadAllText(absolute);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Result(null, [Finding.Of(Message.Fnt001CannotRead(relative, ex.Message))]);
        }

        return Read(text, relative, profile);
    }

    /// <summary>Reads a lock from its text. Exposed so the tests can drive it without a tree.</summary>
    /// <param name="json">The file's text.</param>
    /// <param name="displayPath">How the file is named in findings.</param>
    /// <param name="expectedProfile">
    /// The profile whose directory the file was read from, cross-checked against the
    /// <c>profile</c> field, or null when there is nothing to cross-check against.
    /// </param>
    /// <returns>The lock, or the reasons it could not be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> or <paramref name="displayPath"/> is null.</exception>
    internal static Result Read(string json, string displayPath, string? expectedProfile)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(displayPath);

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

            int version = ReadVersion(root, displayPath, findings);
            string profile = ReadProfile(root, displayPath, expectedProfile, findings);
            FontProfileState state = ReadState(root, displayPath, findings);
            IReadOnlyList<string> required = ReadStrings(root, "requiredFamilies", displayPath, findings);
            IReadOnlyList<FontLockEntry> fonts = ReadFonts(root, displayPath, findings);

            if (findings.Count > 0)
            {
                return new Result(null, findings);
            }

            return new Result(new FontLock(version, profile, state, required, fonts), []);
        }
    }

    private static int ReadVersion(JsonElement root, string path, List<Finding> findings)
    {
        if (!root.TryGetProperty("schemaVersion", out JsonElement element)
            || element.ValueKind != JsonValueKind.Number
            || !element.TryGetInt32(out int version))
        {
            findings.Add(Finding.Of(Message.Fnt002Field(path, "'schemaVersion' is missing or not an integer")));
            return 0;
        }

        if (version != FontLock.SupportedSchemaVersion)
        {
            findings.Add(Finding.Of(Message.Fnt002Version(path, version)));
        }

        return version;
    }

    private static string ReadProfile(
        JsonElement root,
        string path,
        string? expected,
        List<Finding> findings)
    {
        string? declared = Text(root, "profile");
        if (declared is null)
        {
            findings.Add(Finding.Of(Message.Fnt002Field(path, "'profile' is missing or not a non-empty string")));
            return string.Empty;
        }

        if (!FontProfile.IsKnown(declared))
        {
            findings.Add(Finding.Of(Message.Fnt008UnknownProfile(declared)));
            return declared;
        }

        if (expected is not null && !string.Equals(declared, expected, StringComparison.Ordinal))
        {
            findings.Add(Finding.Of(Message.Fnt002ProfileMismatch(path, declared, expected)));
        }

        return declared;
    }

    private static FontProfileState ReadState(JsonElement root, string path, List<Finding> findings)
    {
        string? token = Text(root, "state");
        foreach ((string candidate, FontProfileState state) in States)
        {
            if (string.Equals(candidate, token, StringComparison.Ordinal))
            {
                return state;
            }
        }

        findings.Add(Finding.Of(Message.Fnt002Field(
            path,
            $"'state' is '{token ?? "(missing)"}', not one of {string.Join(", ", States.Select(static pair => pair.Token))}")));
        return FontProfileState.Unregistered;
    }

    private static List<string> ReadStrings(
        JsonElement root,
        string field,
        string path,
        List<Finding> findings)
    {
        if (!root.TryGetProperty(field, out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Finding.Of(Message.Fnt002Field(path, $"'{field}' is missing or not an array")));
            return [];
        }

        var values = new List<string>();
        foreach (JsonElement element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.String || element.GetString() is not { Length: > 0 } value)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(path, $"'{field}' holds an entry that is not a non-empty string")));
                continue;
            }

            values.Add(value);
        }

        return values;
    }

    private static List<FontLockEntry> ReadFonts(JsonElement root, string path, List<Finding> findings)
    {
        if (!root.TryGetProperty("fonts", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(Finding.Of(Message.Fnt002Field(path, "'fonts' is missing or not an array")));
            return [];
        }

        var entries = new List<FontLockEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(path, "a 'fonts' element is not an object")));
                continue;
            }

            RejectUnknown(element, EntryFields, path, "fonts[].", findings);

            string? family = Text(element, "family");
            string? file = Text(element, "file");
            string? sha = Text(element, "sha256");

            if (family is null || file is null)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(path, "a 'fonts' element has no 'family' or no 'file'")));
                continue;
            }

            // A lock row names a file INSIDE the profile directory. A row carrying a directory
            // part — or worse, `..` — would make the verifier read a file outside the closed set
            // and call the profile verified, so the shape is refused rather than resolved.
            if (file.Contains('/', StringComparison.Ordinal)
                || file.Contains('\\', StringComparison.Ordinal)
                || file is "." or "..")
            {
                findings.Add(Finding.Of(Message.Fnt002Field(
                    path,
                    $"'{file}' is not a plain file name; a lock row names a file inside the profile directory")));
                continue;
            }

            if (sha is null || !IsSha256(sha))
            {
                findings.Add(Finding.Of(Message.Fnt002Field(
                    path,
                    $"'{file}' has no 'sha256' of 64 lower-case hex characters")));
                continue;
            }

            if (!element.TryGetProperty("sizeBytes", out JsonElement size)
                || size.ValueKind != JsonValueKind.Number
                || !size.TryGetInt64(out long sizeBytes)
                || sizeBytes < 0)
            {
                findings.Add(Finding.Of(Message.Fnt002Field(path, $"'{file}' has no non-negative 'sizeBytes'")));
                continue;
            }

            if (!seen.Add(file))
            {
                findings.Add(Finding.Of(Message.Fnt002Field(path, $"'{file}' is locked twice")));
                continue;
            }

            IReadOnlyList<string> collection = element.TryGetProperty("collectionFamilies", out _)
                ? ReadStrings(element, "collectionFamilies", path, findings)
                : [];

            entries.Add(new FontLockEntry(family, file, sha, sizeBytes, collection));
        }

        return entries;
    }

    /// <summary>Whether a token is 64 lower-case hex characters.</summary>
    /// <param name="value">The candidate.</param>
    /// <returns><see langword="true"/> when it is a SHA-256 in this repo's spelling.</returns>
    internal static bool IsSha256(string value) =>
        value.Length == 64 && value.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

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
