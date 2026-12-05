using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Rendlio.Harness.Cli;

/// <summary>
/// One row of the redacted confidential index — FS-13 §1.2's four fields and nothing else.
/// </summary>
/// <param name="Id">The <c>CNF-</c> id, so coverage can count the file without holding it.</param>
/// <param name="SizeClass">The §1.4 band, which a run budget is planned from.</param>
/// <param name="Locale">BCP-47, so the locale mix of the whole corpus is knowable.</param>
/// <param name="Features">Feature ids the file exercises — what §1.7's matrix counts.</param>
/// <remarks>
/// There is deliberately no <c>title</c>, no <c>source</c>, no <c>sha256</c>, no <c>notes</c> and no
/// <c>addedDate</c>. §1.2 names the four fields the index carries "no source, no names", and every
/// field left out is a field that cannot leak: a contributor's name inside a <c>title</c> would be
/// committed to a repo that goes public, and a <c>sha256</c> identifies the exact bytes to anyone
/// who already has a copy.
/// </remarks>
internal sealed record ConfidentialIndexEntry(
    string Id,
    SizeClass SizeClass,
    string Locale,
    IReadOnlyList<string> Features);

/// <summary>
/// Reads <c>spec/corpus-confidential-index.yaml</c> — the redacted index FS-13 §1.2 commits so that
/// coverage accounting (§1.7) works without the confidential container.
/// </summary>
/// <remarks>
/// <para><strong>Why an index at all.</strong> §1.7's M1 rule has to be satisfied by the public tier
/// alone, but the corpus size counts both tiers, and the M4/M5 rows count both. A gate that could
/// only see the public tier would report a corpus smaller than it is; a gate that read the
/// confidential container would need that container's access on every runner. The index is the third
/// answer: counts, committed, redacted.</para>
/// <para><strong>The same reader discipline as the sidecars.</strong> YamlDotNet's representation
/// model, undeclared keys refused. A field nobody declared in this file is worse than in a sidecar:
/// the whole value of the index is that its shape is known to be safe, and a key that got in without
/// being declared is a key nobody decided was safe to commit.</para>
/// <para><strong>An empty index is valid, and stayed the committed state until 2026-12-04.</strong>
/// FS-13 <c>OPEN-5</c>'s storage hardening had to be signed off before the first confidential file
/// could be accepted (RE-1274 signed it off for the workstation on 2026-11-28), and the first batch
/// was taken in under RE-1275, so the committed file carries rows now. The reader's rule is
/// unchanged and is the reason this paragraph survives the batch: <c>entries: []</c> is an honest
/// state and never "not configured yet", because a reader that conflated the two would make the
/// first real entry indistinguishable from a bug — and would make the last deletion one too.</para>
/// </remarks>
internal static class ConfidentialIndex
{
    /// <summary>Where the index lives, repo-relative and forward-slashed.</summary>
    internal const string RelativePath = "spec/corpus-confidential-index.yaml";

    /// <summary>The only schema version this reader understands.</summary>
    internal const int SupportedVersion = 1;

    /// <summary>The keys the file declares at the top level.</summary>
    internal static readonly string[] TopLevelFields = ["version", "entries"];

    /// <summary>The keys one entry declares — FS-13 §1.2's four, and no others.</summary>
    internal static readonly string[] EntryFields = ["id", "sizeClass", "locale", "features"];

    private static readonly string[] NullTokens = ["", "~", "null", "Null", "NULL"];

    /// <summary>The outcome of one read: the entries, or the reasons there are none.</summary>
    /// <param name="Entries">The rows in file order, or null when the file could not be read.</param>
    /// <param name="Findings">
    /// One line per problem, each already naming the file. A malformed index is an infrastructure
    /// error (exit 2): the corpus has not been judged, and a coverage run that silently counted zero
    /// confidential files would report a gap the corpus may not have.
    /// </param>
    internal sealed record Result(IReadOnlyList<ConfidentialIndexEntry>? Entries, IReadOnlyList<string> Findings);

    /// <summary>Reads the index from the repo.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The entries, or the reasons they could not be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static Result Load(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        string path = RepoLocator.Absolute(repoRoot, RelativePath);
        if (!File.Exists(path))
        {
            return Failed("is missing, so the confidential tier cannot be counted (FS-13 §1.2)");
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException ex)
        {
            return Failed("cannot be read — " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Failed("cannot be read — " + ex.Message);
        }

        return Read(text);
    }

    /// <summary>Reads the index from its text. Exposed so the tests can drive it directly.</summary>
    /// <param name="yaml">The file's text.</param>
    /// <returns>The entries, or the reasons they could not be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="yaml"/> is null.</exception>
    internal static Result Read(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);

        YamlMappingNode root;
        try
        {
            var stream = new YamlStream();
            using var reader = new StringReader(yaml);
            stream.Load(reader);

            if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode mapping)
            {
                return Failed("is not a mapping of the documented fields");
            }

            root = mapping;
        }
        catch (YamlException ex)
        {
            return Failed("line " + ex.Start.Line.ToString(CultureInfo.InvariantCulture) + ": " + ex.Message);
        }

        var findings = new List<string>();
        Undeclared(root, TopLevelFields, string.Empty, findings);

        ReadVersion(root, findings);
        List<ConfidentialIndexEntry> entries = ReadEntries(root, findings);

        return findings.Count > 0 ? new Result(null, findings) : new Result(entries, []);
    }

    private static Result Failed(string reason) => new(null, [Finding(reason)]);

    private static string Finding(string reason) => RelativePath + " " + reason;

    private static void ReadVersion(YamlMappingNode root, List<string> findings)
    {
        string? token = Scalar(root, "version");
        if (token is null)
        {
            findings.Add(Finding("declares no 'version'"));
            return;
        }

        if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int version))
        {
            findings.Add(Finding("has a non-numeric 'version' ('" + token + "')"));
            return;
        }

        if (version != SupportedVersion)
        {
            findings.Add(Finding(
                "declares version " + version.ToString(CultureInfo.InvariantCulture)
                    + "; this harness reads version " + SupportedVersion.ToString(CultureInfo.InvariantCulture)));
        }
    }

    private static List<ConfidentialIndexEntry> ReadEntries(YamlMappingNode root, List<string> findings)
    {
        var entries = new List<ConfidentialIndexEntry>();

        if (!TryChild(root, "entries", out YamlNode? node))
        {
            findings.Add(Finding("declares no 'entries'"));
            return entries;
        }

        // An explicit `entries: []` is a sequence with no items and is a tier with no rows. An
        // `entries:` with nothing after it is YAML's null, which says something different — "this
        // field was not filled in" — and is refused rather than read as empty.
        if (node is not YamlSequenceNode sequence)
        {
            findings.Add(Finding("has an 'entries' that is not a sequence (an empty index writes 'entries: []')"));
            return entries;
        }

        var claimed = new HashSet<string>(StringComparer.Ordinal);
        int position = 0;
        foreach (YamlNode item in sequence)
        {
            position++;
            string at = "entries[" + position.ToString(CultureInfo.InvariantCulture) + "]";

            if (item is not YamlMappingNode entry)
            {
                findings.Add(Finding("has a non-mapping " + at));
                continue;
            }

            Undeclared(entry, EntryFields, at + ".", findings);

            string? id = Scalar(entry, "id");
            if (id is null)
            {
                findings.Add(Finding("has an " + at + " with no 'id'"));
                continue;
            }

            if (!CorpusValidator.IsWellFormedId(id) || !ConfidentialIsolation.IsConfidentialId(id))
            {
                findings.Add(Finding(
                    "has an " + at + " whose id '" + id + "' is not a confidential id of the form "
                        + ConfidentialIsolation.IdPrefix + "0000"));
                continue;
            }

            if (!claimed.Add(id))
            {
                findings.Add(Finding("lists " + at + "'s id twice"));
                continue;
            }

            SizeClass? sizeClass = ReadSizeClass(entry, at, findings);
            string? locale = Scalar(entry, "locale");
            if (locale is null)
            {
                findings.Add(Finding("has an " + at + " with no 'locale'"));
            }

            IReadOnlyList<string>? features = ReadFeatures(entry, at, findings);

            if (sizeClass is not null && locale is not null && features is not null)
            {
                entries.Add(new ConfidentialIndexEntry(id, sizeClass.Value, locale, features));
            }
        }

        return entries;
    }

    private static SizeClass? ReadSizeClass(YamlMappingNode entry, string at, List<string> findings)
    {
        string? token = Scalar(entry, "sizeClass");
        if (token is null)
        {
            findings.Add(Finding("has an " + at + " with no 'sizeClass'"));
            return null;
        }

        foreach (SizeClass candidate in Enum.GetValues<SizeClass>())
        {
            if (string.Equals(token, candidate.ToString(), StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        findings.Add(Finding("has an " + at + " whose sizeClass is '" + token + "', not one of S | M | L | XL"));
        return null;
    }

    private static List<string>? ReadFeatures(YamlMappingNode entry, string at, List<string> findings)
    {
        if (!TryChild(entry, "features", out YamlNode? node))
        {
            findings.Add(Finding("has an " + at + " with no 'features'"));
            return null;
        }

        if (node is not YamlSequenceNode sequence)
        {
            findings.Add(Finding("has an " + at + " whose 'features' is not a sequence of feature ids"));
            return null;
        }

        var tags = new List<string>();
        bool sound = true;
        foreach (YamlNode item in sequence)
        {
            string? tag = Text(item);
            if (string.IsNullOrEmpty(tag))
            {
                findings.Add(Finding("has an " + at + " with an empty entry in 'features'"));
                sound = false;
                continue;
            }

            tags.Add(tag);
        }

        return sound ? tags : null;
    }

    private static void Undeclared(
        YamlMappingNode mapping,
        string[] declared,
        string prefix,
        List<string> findings)
    {
        foreach (KeyValuePair<YamlNode, YamlNode> pair in mapping)
        {
            string? key = Text(pair.Key);
            if (key is not null && !declared.Contains(key, StringComparer.Ordinal))
            {
                findings.Add(Finding(
                    "declares '" + prefix + key + "', which is not one of " + string.Join(", ", declared)
                        + " — FS-13 §1.2 keeps this file to id, sizeClass, locale and features"));
            }
        }
    }

    private static string? Scalar(YamlMappingNode mapping, string key) =>
        TryChild(mapping, key, out YamlNode? node) ? Text(node) : null;

    private static bool TryChild(YamlMappingNode mapping, string key, out YamlNode? node)
    {
        foreach (KeyValuePair<YamlNode, YamlNode> pair in mapping)
        {
            if (string.Equals(Text(pair.Key), key, StringComparison.Ordinal))
            {
                node = pair.Value;
                return true;
            }
        }

        node = null;
        return false;
    }

    private static string? Text(YamlNode? node)
    {
        if (node is not YamlScalarNode scalar)
        {
            return null;
        }

        if (scalar.Style != ScalarStyle.Plain)
        {
            return string.IsNullOrEmpty(scalar.Value) ? null : scalar.Value;
        }

        return NullTokens.Contains(scalar.Value, StringComparer.Ordinal) ? null : scalar.Value;
    }
}
