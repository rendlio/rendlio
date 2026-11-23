using System.Globalization;
using System.Text.Json;

namespace Rendlio.Harness.Cli;

/// <summary>How a pinned competitor is distributed — FS-13 §6.3's <c>nuget|docker|msi</c>.</summary>
internal enum CompetitorDistribution
{
    /// <summary>A NuGet package; the artefact is the package file.</summary>
    NuGet,

    /// <summary>A container image; the artefact is the image, identified by digest.</summary>
    Docker,

    /// <summary>A Windows installer; the artefact is the installer file.</summary>
    Msi,
}

/// <summary>
/// One row of <c>tools/competitors.lock.json</c> — FS-13 §6.3's pin for one competitor.
/// </summary>
/// <param name="Name">
/// The competitor, as <c>--name</c> spells it and as FS-13 §3.1's <c>engine.name</c> will carry it.
/// </param>
/// <param name="Version">
/// The pinned version. FS-13 §6 rule 3 makes this the version every competitor <c>score.json</c>
/// records, and the <c>{pinned}</c> half of an HRN009.
/// </param>
/// <param name="Distribution">Which of §6.3's three shapes the artefact takes.</param>
/// <param name="ArtefactSha256">
/// The artefact's SHA-256, 64 lower-case hex characters, for a <c>nuget</c> or <c>msi</c> pin. Null
/// on a <c>docker</c> pin, which identifies its artefact by <paramref name="ImageDigest"/> instead.
/// </param>
/// <param name="ImageDigest">
/// The image digest — <c>sha256:</c> and 64 lower-case hex characters — for a <c>docker</c> pin.
/// Null otherwise.
/// </param>
/// <param name="LicenceRef">
/// Where this competitor's benchmark-publication basis is recorded. FS-13 §6.4 puts the cleared set
/// and its review record in <c>legal/benchmark-clearance.md</c>; that document is legal review's
/// output and nothing in this repository authors it, so this reader checks that the reference is
/// there and never that what it points at says anything in particular.
/// </param>
internal sealed record CompetitorPin(
    string Name,
    string Version,
    CompetitorDistribution Distribution,
    string? ArtefactSha256,
    string? ImageDigest,
    string LicenceRef)
{
    /// <summary>The artefact identity this pin carries, whichever of the two names holds it.</summary>
    /// <value>The image digest for a <c>docker</c> pin, the artefact hash otherwise.</value>
    /// <remarks>
    /// Non-null on any pin a reader hands back: <see cref="CompetitorLockReader"/> refuses a row
    /// that carries neither, and refuses one that carries both. A pin with no artefact identity is
    /// not a pin — it names a version string, and a version string is what HRN009 exists because
    /// nobody can trust.
    /// </remarks>
    internal string Artefact => ImageDigest ?? ArtefactSha256!;
}

/// <summary>
/// <c>tools/competitors.lock.json</c> — FS-13 §6.3's pin manifest, as one read produced it.
/// </summary>
/// <param name="SchemaVersion">Schema version of the file. <c>1</c>.</param>
/// <param name="Notes">
/// The file's own prose. JSON carries no comments and this is a file whose emptiness is a decision
/// rather than an oversight, so the reasons travel with the values the way
/// <c>spec/harness-config.yaml</c>'s comments do.
/// </param>
/// <param name="Competitors">The pinned competitors, in the file's order. Empty is legal.</param>
/// <param name="Example">
/// A worked row, validated exactly as a <see cref="Competitors"/> entry is and never one of them.
/// Absent is legal; present, it is documentation the schema checks.
/// </param>
internal sealed record CompetitorLock(
    int SchemaVersion,
    IReadOnlyList<string> Notes,
    IReadOnlyList<CompetitorPin> Competitors,
    CompetitorPin? Example)
{
    /// <summary>The pin of that name, or null when this file does not pin it.</summary>
    /// <param name="name">The competitor named on the command line.</param>
    /// <returns>The row, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <remarks>
    /// <see cref="Example"/> is deliberately not searched. It is the schema's own worked instance,
    /// and a lookup that found it would let a file which pins nothing run something.
    /// </remarks>
    internal CompetitorPin? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return Competitors.FirstOrDefault(pin => string.Equals(pin.Name, name, StringComparison.Ordinal));
    }
}

/// <summary>
/// Reads <c>tools/competitors.lock.json</c>.
/// </summary>
/// <remarks>
/// <para>Strict in the shape <c>FontLockReader</c> and <c>HarnessConfigReader</c> already use:
/// undeclared keys are rejected, every field is required unless the doc comment says otherwise, and
/// a problem produces findings rather than an exception. A lock is a file where a typo is silent by
/// construction — a misspelled <c>imageDigest</c> key would leave a competitor unidentified while
/// the row still looked pinned.</para>
/// <para><strong>What it will not do is decide anything about a competitor.</strong> It checks the
/// shape of a row and the internal consistency of the pair FS-13 §6.3 writes as "artefactSha256 or
/// imageDigest". It does not resolve <c>licenceRef</c>, does not read
/// <c>legal/benchmark-clearance.md</c>, and does not know the name of any real product: FS-13
/// OPEN-6 has not been decided, and a reader carrying a candidate list would be this repository
/// holding an opinion the legal review is there to form.</para>
/// <para>Findings are plain strings rather than HRN diagnostics, for the reason
/// <c>HarnessConfigReader</c> gives: a manifest that will not read is infrastructure (FS-13 §4.2
/// exit 2), and the corpus has said nothing.</para>
/// </remarks>
internal static class CompetitorLockReader
{
    /// <summary>The manifest's repo-relative path, as FS-13 §6.3 names it.</summary>
    internal const string RelativePath = "tools/competitors.lock.json";

    /// <summary>The only schema version this reader understands.</summary>
    internal const int SupportedVersion = 1;

    /// <summary>The keys the file declares, in the order they are written.</summary>
    internal static readonly string[] TopLevelFields = ["schemaVersion", "notes", "competitors", "example"];

    /// <summary>The keys of one pin row — FS-13 §6.3's five, with the artefact name as either of two.</summary>
    internal static readonly string[] PinFields =
        ["name", "version", "distribution", "artefactSha256", "imageDigest", "licenceRef"];

    /// <summary>The <c>distribution</c> tokens FS-13 §6.3 admits, and the enum each spells.</summary>
    private static readonly (string Token, CompetitorDistribution Distribution)[] Distributions =
    [
        ("nuget", CompetitorDistribution.NuGet),
        ("docker", CompetitorDistribution.Docker),
        ("msi", CompetitorDistribution.Msi),
    ];

    /// <summary>What one read produced: a manifest, or the reasons there is not one.</summary>
    /// <param name="Lock">The manifest, or null.</param>
    /// <param name="Findings">One line per problem, each naming the file.</param>
    internal sealed record Result(CompetitorLock? Lock, IReadOnlyList<string> Findings);

    /// <summary>The <c>distribution</c> token for a value — the spelling the manifest carries.</summary>
    /// <param name="distribution">The distribution.</param>
    /// <returns>The token.</returns>
    internal static string Token(CompetitorDistribution distribution) =>
        Distributions.First(pair => pair.Distribution == distribution).Token;

    /// <summary>Loads the committed manifest.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The manifest, or the reasons it could not be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static Result Load(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        string absolute = RepoLocator.Absolute(repoRoot, RelativePath);

        string text;
        try
        {
            text = File.ReadAllText(absolute);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Result(null, [RelativePath + ": cannot be read — " + ex.Message]);
        }

        return Read(text, RelativePath);
    }

    /// <summary>Reads a manifest from its text. Exposed so the tests can drive it without a tree.</summary>
    /// <param name="json">The file's text.</param>
    /// <param name="displayPath">How the file is named in findings.</param>
    /// <returns>The manifest, or the reasons it could not be read.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Read(string json, string displayPath)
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
            return new Result(null, [displayPath + ": is not JSON — " + ex.Message]);
        }

        using (document)
        {
            var findings = new List<string>();
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new Result(null, [displayPath + ": the document root is not an object"]);
            }

            RejectUnknown(root, TopLevelFields, displayPath, string.Empty, findings);

            int version = ReadVersion(root, displayPath, findings);
            IReadOnlyList<string> notes = ReadNotes(root, displayPath, findings);
            IReadOnlyList<CompetitorPin> pins = ReadPins(root, displayPath, findings);
            CompetitorPin? example = ReadExample(root, displayPath, findings);

            return findings.Count > 0
                ? new Result(null, findings)
                : new Result(new CompetitorLock(version, notes, pins, example), []);
        }
    }

    private static int ReadVersion(JsonElement root, string path, List<string> findings)
    {
        if (!root.TryGetProperty("schemaVersion", out JsonElement element)
            || element.ValueKind != JsonValueKind.Number
            || !element.TryGetInt32(out int version))
        {
            findings.Add(path + ": 'schemaVersion' is missing or not an integer");
            return 0;
        }

        if (version != SupportedVersion)
        {
            findings.Add(
                path + ": 'schemaVersion' is " + version.ToString(CultureInfo.InvariantCulture)
                    + ", and this build reads " + SupportedVersion.ToString(CultureInfo.InvariantCulture));
        }

        return version;
    }

    private static List<string> ReadNotes(JsonElement root, string path, List<string> findings)
    {
        if (!root.TryGetProperty("notes", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(path + ": 'notes' is missing or not an array");
            return [];
        }

        var notes = new List<string>();
        foreach (JsonElement element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.String || element.GetString() is not { Length: > 0 } note)
            {
                findings.Add(path + ": 'notes' holds an entry that is not a non-empty string");
                continue;
            }

            notes.Add(note);
        }

        return notes;
    }

    private static List<CompetitorPin> ReadPins(JsonElement root, string path, List<string> findings)
    {
        if (!root.TryGetProperty("competitors", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            findings.Add(path + ": 'competitors' is missing or not an array");
            return [];
        }

        var pins = new List<CompetitorPin>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (JsonElement element in array.EnumerateArray())
        {
            if (Pin(element, path, "competitors[].", findings) is not { } pin)
            {
                continue;
            }

            if (!seen.Add(pin.Name))
            {
                // Two rows for one name: --name would pick one of them, and which one would depend
                // on the file's order. A manifest cannot pin a competitor twice.
                findings.Add(path + ": '" + pin.Name + "' is pinned twice");
                continue;
            }

            pins.Add(pin);
        }

        return pins;
    }

    private static CompetitorPin? ReadExample(JsonElement root, string path, List<string> findings) =>
        root.TryGetProperty("example", out JsonElement element)
            ? Pin(element, path, "example.", findings)
            : null;

    /// <summary>One pin row, or null with the reasons recorded.</summary>
    private static CompetitorPin? Pin(
        JsonElement element,
        string path,
        string prefix,
        List<string> findings)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            findings.Add(path + ": '" + prefix.TrimEnd('.') + "' is not an object");
            return null;
        }

        RejectUnknown(element, PinFields, path, prefix, findings);

        string? name = Text(element, "name");
        string? version = Text(element, "version");
        string? licenceRef = Text(element, "licenceRef");
        string? distributionToken = Text(element, "distribution");

        if (name is null || version is null || licenceRef is null)
        {
            findings.Add(path + ": a pin row needs a non-empty 'name', 'version' and 'licenceRef'");
            return null;
        }

        CompetitorDistribution? distribution = null;
        foreach ((string token, CompetitorDistribution candidate) in Distributions)
        {
            if (string.Equals(token, distributionToken, StringComparison.Ordinal))
            {
                distribution = candidate;
            }
        }

        if (distribution is not { } shape)
        {
            findings.Add(
                path + ": '" + name + "' has distribution '" + (distributionToken ?? "(missing)")
                    + "', not one of " + string.Join(", ", Distributions.Select(static pair => pair.Token)));
            return null;
        }

        string? artefact = Text(element, "artefactSha256");
        string? image = Text(element, "imageDigest");

        // FS-13 §6.3 writes "artefactSha256 or imageDigest", and the amendment of 2026-11-22 says
        // which goes with which. Both at once is a row naming two artefacts and neither is a row
        // naming none — either way the pin does not identify a build, which is the whole of what a
        // pin is for.
        bool wantsImage = shape == CompetitorDistribution.Docker;
        string wanted = wantsImage ? "imageDigest" : "artefactSha256";
        string unwanted = wantsImage ? "artefactSha256" : "imageDigest";

        if ((wantsImage ? image : artefact) is null)
        {
            findings.Add(path + ": '" + name + "' is a " + Token(shape) + " pin and carries no '" + wanted + "'");
            return null;
        }

        if ((wantsImage ? artefact : image) is not null)
        {
            findings.Add(
                path + ": '" + name + "' is a " + Token(shape) + " pin and carries '" + unwanted
                    + "' as well as '" + wanted + "'; a row identifies one artefact");
            return null;
        }

        if (wantsImage && !IsImageDigest(image!))
        {
            findings.Add(path + ": '" + name + "' has an 'imageDigest' that is not sha256: plus 64 lower-case hex characters");
            return null;
        }

        if (!wantsImage && !IsSha256(artefact!))
        {
            findings.Add(path + ": '" + name + "' has an 'artefactSha256' that is not 64 lower-case hex characters");
            return null;
        }

        return new CompetitorPin(name, version, shape, artefact, image, licenceRef);
    }

    /// <summary>The <c>sha256:</c> prefix an OCI image digest carries.</summary>
    private const string DigestPrefix = "sha256:";

    /// <summary>Whether a token is an OCI image digest in this manifest's spelling.</summary>
    /// <param name="value">The candidate.</param>
    /// <returns><see langword="true"/> when it is <c>sha256:</c> and 64 lower-case hex characters.</returns>
    internal static bool IsImageDigest(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value.StartsWith(DigestPrefix, StringComparison.Ordinal)
            && IsSha256(value[DigestPrefix.Length..]);
    }

    /// <summary>Whether a token is 64 lower-case hex characters — this repo's spelling of a SHA-256.</summary>
    /// <param name="value">The candidate.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal static bool IsSha256(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value.Length == 64 && value.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    }

    private static void RejectUnknown(
        JsonElement element,
        string[] declared,
        string path,
        string prefix,
        List<string> findings)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!declared.Contains(property.Name, StringComparer.Ordinal))
            {
                findings.Add(
                    path + ": '" + prefix + property.Name + "' is not one of " + string.Join(", ", declared));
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
