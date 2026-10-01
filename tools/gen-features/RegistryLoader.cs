using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// Reads spec/features.yaml through YamlDotNet's representation model — the convenience
/// deserializer would discard the line marks the failure messages are built from — and
/// applies the structural invariants I1–I11 (GEN001–GEN014). Every verb runs these, and
/// nothing is generated or cross-checked while any of them fails.
/// </summary>
internal static class RegistryLoader
{
    private static readonly string[] AllowedFields =
        ["id", "area", "title", "milestone", "fs", "fixtures", "scope"];

    /// <summary>
    /// Outcome of a load. <paramref name="Unreadable"/> separates GEN001/GEN002 (exit 2 —
    /// the input could not be read at all) from ordinary structural findings (exit 1).
    /// </summary>
    internal sealed record Result(Registry? Registry, IReadOnlyList<Finding> Findings, bool Unreadable);

    internal static Result Load(string repoRoot)
    {
        string path = RepoLocator.Absolute(repoRoot, RepoLocator.RegistryRelativePath);
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException ex)
        {
            return Unreadable(ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unreadable(ex.Message);
        }

        YamlDocument? document;
        try
        {
            var stream = new YamlStream();
            using var reader = new StringReader(text);
            stream.Load(reader);
            document = stream.Documents.Count > 0 ? stream.Documents[0] : null;
        }
        catch (YamlException ex)
        {
            return new Result(
                null,
                [Finding.AtFile("GEN002", RepoLocator.RegistryRelativePath, Message.Gen002((int)ex.Start.Line, ex.Message))],
                Unreadable: true);
        }

        var findings = new List<Finding>();
        if (document?.RootNode is not YamlMappingNode root)
        {
            findings.Add(Missing(1, "#0", "features"));
            return new Result(null, findings, Unreadable: false);
        }

        CheckVersion(root, findings);
        List<RegistryEntry>? entries = ReadEntries(root, findings);
        if (entries is null)
        {
            return new Result(null, findings, Unreadable: false);
        }

        CheckDuplicateIds(entries, findings);
        CheckIdentifierCollisions(entries, findings);
        return new Result(findings.Count == 0 ? new Registry(entries) : null, findings, Unreadable: false);
    }

    private static Result Unreadable(string osError) =>
        new(
            null,
            [Finding.AtFile(
                "GEN001",
                RepoLocator.RegistryRelativePath,
                Message.Gen001(RepoLocator.RegistryRelativePath, osError))],
            Unreadable: true);

    private static void CheckVersion(YamlMappingNode root, List<Finding> findings)
    {
        string? value = (Child(root, "version") as YamlScalarNode)?.Value;
        if (value is null || !string.Equals(value.Trim(), "1", StringComparison.Ordinal))
        {
            findings.Add(Finding.AtFile(
                "GEN003",
                RepoLocator.RegistryRelativePath,
                Message.Gen003(value ?? "<missing>")));
        }
    }

    private static List<RegistryEntry>? ReadEntries(YamlMappingNode root, List<Finding> findings)
    {
        if (Child(root, "features") is not YamlSequenceNode sequence || sequence.Children.Count == 0)
        {
            findings.Add(Missing((int)root.Start.Line, "#0", "features"));
            return null;
        }

        var entries = new List<RegistryEntry>(sequence.Children.Count);
        for (int index = 0; index < sequence.Children.Count; index++)
        {
            YamlNode node = sequence.Children[index];
            if (node is not YamlMappingNode entry)
            {
                findings.Add(Missing((int)node.Start.Line, Index(index), "id"));
                continue;
            }

            RegistryEntry? parsed = ReadEntry(entry, index, (int)node.Start.Line, findings);
            if (parsed is not null)
            {
                entries.Add(parsed);
            }
        }

        return entries;
    }

    private static RegistryEntry? ReadEntry(YamlMappingNode entry, int index, int line, List<Finding> findings)
    {
        string? id = Scalar(entry, "id");
        string label = id ?? Index(index);
        int before = findings.Count;

        foreach (KeyValuePair<YamlNode, YamlNode> pair in entry.Children)
        {
            string key = (pair.Key as YamlScalarNode)?.Value ?? string.Empty;
            if (!AllowedFields.Contains(key, StringComparer.Ordinal))
            {
                findings.Add(Reg("GEN005", line, Message.Gen005(line, label, key)));
            }
        }

        string? area = Scalar(entry, "area");
        string? title = Scalar(entry, "title");
        string? milestone = Scalar(entry, "milestone");
        string? fs = Scalar(entry, "fs");

        foreach ((string field, string? value) in
            new[] { ("id", id), ("area", area), ("title", title), ("milestone", milestone), ("fs", fs) })
        {
            if (value is null)
            {
                findings.Add(Missing(line, label, field));
            }
        }

        bool idWellFormed = id is not null
            && RegistryAreas.FeatureId().IsMatch(id)
            && id.Length <= RegistryAreas.MaxIdLength;
        if (id is not null && !idWellFormed)
        {
            findings.Add(Reg("GEN006", line, Message.Gen006(line, id)));
        }

        if (idWellFormed && area is not null)
        {
            string segment = id!.Split('-')[1];
            if (!string.Equals(area, segment, StringComparison.Ordinal))
            {
                findings.Add(Reg("GEN007", line, Message.Gen007(line, id, area, segment)));
            }
        }

        if (milestone is not null && !RegistryAreas.MilestoneSet.Contains(milestone))
        {
            findings.Add(Reg("GEN008", line, Message.Gen008(line, label, milestone)));
        }

        if (fs is not null && !RegistryAreas.FsToken().IsMatch(fs))
        {
            findings.Add(Reg("GEN009", line, Message.Gen009(line, label, fs)));
        }

        if (title is not null && !IsValidTitle(title))
        {
            findings.Add(Reg("GEN012", line, Message.Gen012(line, label)));
        }

        List<string> fixtures = ReadFixtures(entry, label, line, findings);

        string scope = Scalar(entry, "scope") ?? RegistryEntry.EngineScope;
        if (!string.Equals(scope, RegistryEntry.EngineScope, StringComparison.Ordinal)
            && !string.Equals(scope, RegistryEntry.ServiceScope, StringComparison.Ordinal))
        {
            findings.Add(Reg("GEN014", line, Message.Gen014(line, label, scope)));
        }

        return findings.Count != before
            ? null
            : new RegistryEntry(id!, area!, title!, milestone!, fs!, fixtures, scope, line);
    }

    private static List<string> ReadFixtures(YamlMappingNode entry, string label, int line, List<Finding> findings)
    {
        var fixtures = new List<string>();
        YamlNode? node = Child(entry, "fixtures");
        if (node is null)
        {
            return fixtures;
        }

        if (node is not YamlSequenceNode sequence)
        {
            findings.Add(Reg("GEN013", line, Message.Gen013(line, label, (node as YamlScalarNode)?.Value ?? string.Empty)));
            return fixtures;
        }

        foreach (YamlNode element in sequence.Children)
        {
            string value = (element as YamlScalarNode)?.Value ?? string.Empty;
            if (!RegistryAreas.FixturePath().IsMatch(value) || fixtures.Contains(value, StringComparer.Ordinal))
            {
                findings.Add(Reg("GEN013", line, Message.Gen013(line, label, value)));
                continue;
            }

            fixtures.Add(value);
        }

        return fixtures;
    }

    private static bool IsValidTitle(string title) =>
        title.Trim().Length > 0
        && title.Length <= RegistryAreas.MaxTitleLength
        && !title.Contains('\n', StringComparison.Ordinal)
        && !title.Contains('\r', StringComparison.Ordinal);

    private static void CheckDuplicateIds(List<RegistryEntry> entries, List<Finding> findings)
    {
        var seen = new Dictionary<string, RegistryEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (RegistryEntry entry in entries)
        {
            if (seen.TryGetValue(entry.Id, out RegistryEntry? first))
            {
                findings.Add(Reg("GEN010", entry.Line, Message.Gen010(entry.Line, entry.Id, first.Line)));
                continue;
            }

            seen.Add(entry.Id, entry);
        }
    }

    private static void CheckIdentifierCollisions(List<RegistryEntry> entries, List<Finding> findings)
    {
        var seen = new Dictionary<string, RegistryEntry>(StringComparer.Ordinal);
        foreach (RegistryEntry entry in entries)
        {
            if (!entry.IsEngineScoped)
            {
                continue;
            }

            string identifier = entry.Identifier;
            if (seen.TryGetValue(identifier, out RegistryEntry? first))
            {
                findings.Add(Reg("GEN011", entry.Line, Message.Gen011(first.Id, entry.Id, identifier)));
                continue;
            }

            seen.Add(identifier, entry);
        }
    }

    private static string Index(int index) => "#" + index.ToString(CultureInfo.InvariantCulture);

    private static Finding Missing(int line, string label, string field) =>
        Reg("GEN004", line, Message.Gen004(line, label, field));

    private static Finding Reg(string code, int line, string text) =>
        new(code, RepoLocator.RegistryRelativePath, line, text);

    private static YamlNode? Child(YamlMappingNode mapping, string key) =>
        mapping.Children.TryGetValue(new YamlScalarNode(key), out YamlNode? value) ? value : null;

    private static string? Scalar(YamlMappingNode mapping, string key) =>
        (Child(mapping, key) as YamlScalarNode)?.Value;
}
