using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Rendlio.Harness.Cli;

/// <summary>
/// Turns a <c>meta.yaml</c> into a <see cref="CorpusMeta"/>, or into the reasons it is not one.
/// </summary>
/// <remarks>
/// <para>Read through YamlDotNet's representation model rather than the convenience deserializer,
/// which is the rule ADR-004 records for this repo and which earns its keep twice here: the
/// convenience deserializer discards the line marks the reasons are built from, and it silently
/// tolerates keys nobody declared.</para>
/// <para><strong>An undeclared key is a reason, not a shrug.</strong> Every field of §1.3 changes
/// what a run does — <c>smoke</c> selects the PR-time set, <c>locale</c> becomes
/// <c>--culture</c>, <c>features</c> feeds the coverage matrix — so a sidecar with <c>smokes:
/// true</c> in it is a file that silently left the smoke set. The rule is the one
/// <c>tools/gen-features</c> already applies to <c>spec/features.yaml</c>.</para>
/// </remarks>
internal static class CorpusMetaReader
{
    /// <summary>The keys FS-13 §1.3 declares at the top level, in the order the FS writes them.</summary>
    internal static readonly string[] TopLevelFields =
        ["id", "title", "source", "sha256", "sizeClass", "locale", "features", "smoke", "addedDate", "notes"];

    /// <summary>The keys FS-13 §1.3 declares under <c>source:</c>, in the order the FS writes them.</summary>
    internal static readonly string[] SourceFields = ["kind", "origin", "url", "licence", "permissionRef"];

    /// <summary>The <c>source.kind</c> tokens, in the order §1.3's comment lists them.</summary>
    private static readonly (string Token, SourceKind Kind)[] SourceKinds =
    [
        ("synthetic", SourceKind.Synthetic),
        ("public-licence", SourceKind.PublicLicence),
        ("contributed", SourceKind.Contributed),
        ("confidential", SourceKind.Confidential),
    ];

    /// <summary>The plain scalars YAML's core schema reads as null.</summary>
    private static readonly string[] NullTokens = ["", "~", "null", "Null", "NULL"];

    /// <summary>
    /// The outcome of one read. Exactly one half is populated: a sidecar either becomes a record or
    /// becomes reasons.
    /// </summary>
    /// <param name="Meta">The sidecar, or <see langword="null"/> when it is not well-formed.</param>
    /// <param name="Reasons">
    /// One clause per problem, in reading order — each becomes the <c>{reason}</c> of its own HRN005.
    /// A document that would not parse yields exactly one, because nothing after the parse failure
    /// can be read at all.
    /// </param>
    internal sealed record Result(CorpusMeta? Meta, IReadOnlyList<string> Reasons);

    /// <summary>Reads one sidecar.</summary>
    /// <param name="yaml">The file's text.</param>
    /// <returns>The record, or the reasons it is not one.</returns>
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

            if (stream.Documents.Count == 0)
            {
                return Failed("the file holds no YAML document");
            }

            if (stream.Documents[0].RootNode is not YamlMappingNode mapping)
            {
                return Failed(
                    At(stream.Documents[0].RootNode) + "the document is not a mapping of the §1.3 fields");
            }

            root = mapping;
        }
        catch (YamlException ex)
        {
            // The scanner's own message, plus its line: a truncated quote or a bad indent is far
            // easier to fix from "line 5: while scanning a quoted scalar…" than from "invalid".
            return Failed(
                "line " + ex.Start.Line.ToString(CultureInfo.InvariantCulture) + ": " + ex.Message);
        }

        var reasons = new List<string>();
        Undeclared(root, TopLevelFields, string.Empty, reasons);

        string? id = RequiredText(root, "id", reasons);
        string? title = RequiredText(root, "title", reasons);
        CorpusSource? source = ReadSource(root, reasons);
        string? sha256 = RequiredText(root, "sha256", reasons);
        SizeClass? sizeClass = ReadSizeClass(root, reasons);
        string? locale = RequiredText(root, "locale", reasons);
        IReadOnlyList<string>? features = ReadFeatures(root, reasons);
        bool? smoke = ReadBool(root, "smoke", reasons);
        DateOnly? addedDate = ReadDate(root, "addedDate", reasons);
        string? notes = OptionalText(root, "notes", reasons);

        if (reasons.Count > 0
            || id is null
            || title is null
            || source is null
            || sha256 is null
            || sizeClass is null
            || locale is null
            || features is null
            || smoke is null
            || addedDate is null)
        {
            // Belt and braces: a null with an empty reason list would be a bug in this reader, and
            // returning it would make the entry vanish from the run rather than fail it.
            return new Result(
                null,
                reasons.Count > 0 ? reasons : ["the sidecar is not a complete §1.3 record"]);
        }

        return new Result(
            new CorpusMeta(
                id,
                title,
                source,
                sha256,
                sizeClass.Value,
                locale,
                features,
                smoke.Value,
                addedDate.Value,
                notes),
            []);
    }

    private static Result Failed(string reason) => new(null, [reason]);

    private static CorpusSource? ReadSource(YamlMappingNode root, List<string> reasons)
    {
        if (!TryChild(root, "source", out YamlNode? node))
        {
            reasons.Add("required field 'source' is missing");
            return null;
        }

        if (node is not YamlMappingNode mapping)
        {
            reasons.Add(At(node) + "'source' is not a mapping");
            return null;
        }

        Undeclared(mapping, SourceFields, "source.", reasons);

        SourceKind? kind = ReadSourceKind(mapping, reasons);
        string? origin = OptionalText(mapping, "origin", reasons, "source.");
        string? url = OptionalText(mapping, "url", reasons, "source.");
        string? licence = OptionalText(mapping, "licence", reasons, "source.");
        string? permissionRef = OptionalText(mapping, "permissionRef", reasons, "source.");

        return kind is null ? null : new CorpusSource(kind.Value, origin, url, licence, permissionRef);
    }

    private static SourceKind? ReadSourceKind(YamlMappingNode source, List<string> reasons)
    {
        if (!TryChild(source, "kind", out YamlNode? node))
        {
            reasons.Add("required field 'source.kind' is missing");
            return null;
        }

        string? token = Text(node);
        foreach ((string candidate, SourceKind kind) in SourceKinds)
        {
            if (string.Equals(token, candidate, StringComparison.Ordinal))
            {
                return kind;
            }
        }

        reasons.Add(
            At(node) + "'source.kind' is '" + (token ?? "null") + "', not one of "
                + string.Join(" | ", SourceKinds.Select(entry => entry.Token)));
        return null;
    }

    private static SizeClass? ReadSizeClass(YamlMappingNode root, List<string> reasons)
    {
        if (!TryChild(root, "sizeClass", out YamlNode? node))
        {
            reasons.Add("required field 'sizeClass' is missing");
            return null;
        }

        string? token = Text(node);

        // Ordinal and case-sensitive: §1.4 writes the four bands in upper case, and `s` for S is a
        // typo worth catching rather than a spelling worth accepting.
        foreach (SizeClass candidate in Enum.GetValues<SizeClass>())
        {
            if (string.Equals(token, candidate.ToString(), StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        reasons.Add(
            At(node) + "'sizeClass' is '" + (token ?? "null") + "', not one of S | M | L | XL");
        return null;
    }

    private static List<string>? ReadFeatures(YamlMappingNode root, List<string> reasons)
    {
        if (!TryChild(root, "features", out YamlNode? node))
        {
            reasons.Add("required field 'features' is missing");
            return null;
        }

        if (node is not YamlSequenceNode sequence)
        {
            reasons.Add(At(node) + "'features' is not a sequence of feature ids");
            return null;
        }

        var tags = new List<string>();
        bool sound = true;
        foreach (YamlNode entry in sequence)
        {
            string? tag = Text(entry);
            if (string.IsNullOrEmpty(tag))
            {
                reasons.Add(At(entry) + "'features' holds an empty entry");
                sound = false;
                continue;
            }

            tags.Add(tag);
        }

        return sound ? tags : null;
    }

    private static bool? ReadBool(YamlMappingNode root, string field, List<string> reasons)
    {
        if (!TryChild(root, field, out YamlNode? node))
        {
            reasons.Add("required field '" + field + "' is missing");
            return null;
        }

        string? token = Text(node);
        if (string.Equals(token, "true", StringComparison.Ordinal))
        {
            return true;
        }

        if (string.Equals(token, "false", StringComparison.Ordinal))
        {
            return false;
        }

        reasons.Add(At(node) + "'" + field + "' is '" + (token ?? "null") + "', not true or false");
        return null;
    }

    private static DateOnly? ReadDate(YamlMappingNode root, string field, List<string> reasons)
    {
        if (!TryChild(root, field, out YamlNode? node))
        {
            reasons.Add("required field '" + field + "' is missing");
            return null;
        }

        string? token = Text(node);
        if (token is not null
            && DateOnly.TryParseExact(
                token,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly value))
        {
            return value;
        }

        reasons.Add(At(node) + "'" + field + "' is '" + (token ?? "null") + "', not an ISO yyyy-MM-dd date");
        return null;
    }

    private static string? RequiredText(YamlMappingNode root, string field, List<string> reasons)
    {
        if (!TryChild(root, field, out YamlNode? node))
        {
            reasons.Add("required field '" + field + "' is missing");
            return null;
        }

        string? text = Text(node);
        if (string.IsNullOrEmpty(text))
        {
            reasons.Add(At(node) + "'" + field + "' is empty");
            return null;
        }

        return text;
    }

    private static string? OptionalText(
        YamlMappingNode root,
        string field,
        List<string> reasons,
        string prefix = "")
    {
        if (!TryChild(root, field, out YamlNode? node))
        {
            return null;
        }

        if (node is YamlScalarNode)
        {
            // An explicit empty string is not the same statement as an absent field, but nothing in
            // §1.3 distinguishes them and every consumer here treats both as "not stated", so they
            // collapse to null rather than to a value no rule can use.
            string? text = Text(node);
            return string.IsNullOrEmpty(text) ? null : text;
        }

        reasons.Add(At(node) + "'" + prefix + field + "' is not a scalar");
        return null;
    }

    /// <summary>Reports every key the FS does not declare, in document order.</summary>
    private static void Undeclared(
        YamlMappingNode mapping,
        string[] declared,
        string prefix,
        List<string> reasons)
    {
        foreach (KeyValuePair<YamlNode, YamlNode> pair in mapping)
        {
            string? key = Text(pair.Key);
            if (key is not null && !declared.Contains(key, StringComparer.Ordinal))
            {
                reasons.Add(
                    At(pair.Key) + "'" + prefix + key + "' is not a field FS-13 §1.3 declares (expected "
                        + string.Join(", ", declared) + ")");
            }
        }
    }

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

    /// <summary>The scalar's text, with YAML's null spellings collapsed to <see langword="null"/>.</summary>
    private static string? Text(YamlNode? node)
    {
        if (node is not YamlScalarNode scalar)
        {
            return null;
        }

        // A quoted empty string is a value; a bare one, a `~` or a `null` is YAML's null. Style is
        // the only thing that separates them, which is why the representation model is used here.
        if (scalar.Style != ScalarStyle.Plain)
        {
            return scalar.Value;
        }

        return NullTokens.Contains(scalar.Value, StringComparer.Ordinal) ? null : scalar.Value;
    }

    /// <summary>A <c>line N: </c> prefix for a reason, when the node carries a position.</summary>
    private static string At(YamlNode? node) =>
        node is null || node.Start.Line == 0
            ? string.Empty
            : "line " + node.Start.Line.ToString(CultureInfo.InvariantCulture) + ": ";
}
