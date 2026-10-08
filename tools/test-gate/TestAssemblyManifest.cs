using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Rendlio.Tools.TestGate;

/// <summary>
/// One row of <c>spec/test-assemblies.json</c>: an assembly the suite is expected to execute, at
/// one target framework, and the count below which the run is treated as short.
/// </summary>
/// <param name="Assembly">The test assembly's simple name, e.g. <c>Rendlio.Ooxml.Tests</c>.</param>
/// <param name="Framework">The TFM it runs under, e.g. <c>net8.0</c>.</param>
/// <param name="MinimumExecuted">
/// The floor. A run that executes fewer than this many tests for this assembly did not cover what
/// the last recorded run covered, and that is a finding whether or not anything reported a failure.
/// </param>
internal sealed record TestAssemblyRow(string Assembly, string Framework, int MinimumExecuted)
{
    /// <summary>How a finding names this row.</summary>
    internal string Subject => Assembly + " (" + Framework + ")";
}

/// <summary>
/// The committed answer to "which assemblies must a full run execute, and how many tests did each
/// of them last carry".
/// </summary>
/// <remarks>
/// <para>The set half is what makes a lost assembly visible: a crashed host in a solution-wide run
/// leaves <em>no</em> TRX behind at all, so the only way to notice is to know what should have been
/// there. The count half is the second line — it catches a run that reported for every assembly and
/// still executed fewer tests than the tree holds.</para>
/// <para>The floor is a floor, not an equality. Adding tests never needs a manifest change; removing
/// or skipping them does, which is the point — a shrinking suite should be a deliberate act with a
/// diff, not a number nobody was watching.</para>
/// </remarks>
internal sealed class TestAssemblyManifest
{
    /// <summary>Where the manifest lives, repo-relative and forward-slashed.</summary>
    internal const string RelativePath = "spec/test-assemblies.json";

    /// <summary>The only schema version this tool reads or writes.</summary>
    internal const int SchemaVersion = 1;

    private TestAssemblyManifest(IReadOnlyList<TestAssemblyRow> rows)
    {
        Rows = rows;
    }

    /// <summary>The declared assemblies, in the file's own order.</summary>
    internal IReadOnlyList<TestAssemblyRow> Rows { get; }

    /// <summary>What one load produced: a manifest, or the findings that stopped it.</summary>
    /// <param name="Manifest">The parsed manifest, or null.</param>
    /// <param name="Findings">Why it is null, or empty on success.</param>
    /// <param name="Unreadable">True when the file is absent or is not JSON, as opposed to invalid.</param>
    internal sealed record Result(TestAssemblyManifest? Manifest, IReadOnlyList<string> Findings, bool Unreadable);

    /// <summary>Reads and validates <c>spec/test-assemblies.json</c>.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The manifest, or the findings that stopped it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static Result Load(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        string path = RepoLocator.Absolute(repoRoot, RelativePath);
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException ex)
        {
            return new Result(null, [Message.UnreadableManifest(ex.Message)], Unreadable: true);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new Result(null, [Message.UnreadableManifest(ex.Message)], Unreadable: true);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException ex)
        {
            return new Result(null, [Message.UnreadableManifest(ex.Message)], Unreadable: true);
        }

        using (document)
        {
            return Parse(document.RootElement);
        }
    }

    private static Result Parse(JsonElement root)
    {
        var findings = new List<string>();

        if (root.ValueKind is not JsonValueKind.Object)
        {
            return new Result(null, [Message.InvalidManifest("the document is not a JSON object")], Unreadable: true);
        }

        // TryGetInt32, not GetInt32: a schemaVersion that is a JSON number but not an Int32 — `1.5`
        // is the obvious hand edit — would throw FormatException out into Program's catch-all and
        // exit 4, which the README documents as "unforeseen". A bad manifest is very much foreseen.
        if (!root.TryGetProperty("schemaVersion", out JsonElement version)
            || version.ValueKind is not JsonValueKind.Number
            || !version.TryGetInt32(out int declared)
            || declared != SchemaVersion)
        {
            findings.Add(Message.InvalidManifest(
                "schemaVersion must be " + SchemaVersion.ToString(CultureInfo.InvariantCulture)));
        }

        if (!root.TryGetProperty("assemblies", out JsonElement assemblies)
            || assemblies.ValueKind is not JsonValueKind.Array)
        {
            findings.Add(Message.InvalidManifest("'assemblies' must be an array"));
            return new Result(null, findings, Unreadable: false);
        }

        var rows = new List<TestAssemblyRow>();
        int position = -1;
        foreach (JsonElement element in assemblies.EnumerateArray())
        {
            // The array position, not rows.Count. Counting accepted rows made every index after the
            // first rejection too low, and two bad rows could be reported as the same "row 1".
            position++;
            string index = position.ToString(CultureInfo.InvariantCulture);
            string? assembly = Text(element, "assembly");
            string? framework = Text(element, "framework");
            int? minimum = Number(element, "minimumExecuted");

            if (string.IsNullOrWhiteSpace(assembly) || string.IsNullOrWhiteSpace(framework) || minimum is null)
            {
                findings.Add(Message.InvalidManifest(
                    "row " + index + " needs a non-empty 'assembly', a non-empty 'framework' and a 'minimumExecuted'"));
                continue;
            }

            if (minimum < 0)
            {
                findings.Add(Message.InvalidManifest("row " + index + " has a negative 'minimumExecuted'"));
                continue;
            }

            rows.Add(new TestAssemblyRow(assembly, framework, minimum.Value));
        }

        foreach (IGrouping<string, TestAssemblyRow> duplicate in rows
            .GroupBy(row => row.Subject, StringComparer.Ordinal)
            .Where(group => group.Count() > 1))
        {
            // Two rows for one assembly means one of the two floors is silently unenforced, and
            // which one depends on iteration order. Refuse rather than pick.
            findings.Add(Message.InvalidManifest("'" + duplicate.Key + "' is declared more than once"));
        }

        if (rows.Count == 0 && findings.Count == 0)
        {
            // A manifest declaring nothing would make the gate pass for a run that executed
            // nothing. That is the exact failure this tool exists to refuse.
            findings.Add(Message.InvalidManifest("'assemblies' is empty"));
        }

        if (!rows.SequenceEqual(Sorted(rows)))
        {
            // Sorted so the file diffs cleanly and `update` never reorders a hand edit into noise.
            findings.Add(Message.InvalidManifest("rows must be sorted by assembly then framework, ordinal"));
        }

        return findings.Count > 0 ? new Result(null, findings, Unreadable: false) : new Result(new TestAssemblyManifest(rows), [], Unreadable: false);
    }

    /// <summary>Rows in the order the file must hold them.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>A sorted copy.</returns>
    internal static IReadOnlyList<TestAssemblyRow> Sorted(IEnumerable<TestAssemblyRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return
        [
            .. rows
                .OrderBy(row => row.Assembly, StringComparer.Ordinal)
                .ThenBy(row => row.Framework, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// Serializes rows exactly as the committed file holds them: two-space indent, LF endings, one
    /// trailing newline, sorted.
    /// </summary>
    /// <param name="rows">The rows to write.</param>
    /// <returns>The file's text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is null.</exception>
    internal static string Render(IEnumerable<TestAssemblyRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // Hand-rendered rather than serialized. System.Text.Json's indented writer takes its line
        // ending from the platform, so an artifact produced on Windows would not be byte-identical
        // to the same artifact produced in CI, and this file is committed and diffed.
        var builder = new StringBuilder();
        builder.Append("{\n  \"schemaVersion\": ")
            .Append(SchemaVersion.ToString(CultureInfo.InvariantCulture))
            .Append(",\n  \"assemblies\": [\n");

        IReadOnlyList<TestAssemblyRow> sorted = Sorted(rows);
        for (int index = 0; index < sorted.Count; index++)
        {
            TestAssemblyRow row = sorted[index];
            builder.Append("    { \"assembly\": ")
                .Append(JsonSerializer.Serialize(row.Assembly))
                .Append(", \"framework\": ")
                .Append(JsonSerializer.Serialize(row.Framework))
                .Append(", \"minimumExecuted\": ")
                .Append(row.MinimumExecuted.ToString(CultureInfo.InvariantCulture))
                .Append(" }")
                .Append(index == sorted.Count - 1 ? "\n" : ",\n");
        }

        return builder.Append("  ]\n}\n").ToString();
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind is JsonValueKind.Object
            && element.TryGetProperty(name, out JsonElement value)
            && value.ValueKind is JsonValueKind.String
                ? value.GetString()
                : null;

    private static int? Number(JsonElement element, string name) =>
        element.ValueKind is JsonValueKind.Object
            && element.TryGetProperty(name, out JsonElement value)
            && value.ValueKind is JsonValueKind.Number
            && value.TryGetInt32(out int parsed)
                ? parsed
                : null;
}
