using System.Text.RegularExpressions;

namespace Rendlio.Tools.GenFeatures;

/// <summary>One parsed row of an FS module's "Feature registry entries" table.</summary>
internal sealed record FsTableRow(string Id, string Title, string Milestone, int Line, string? ConsumedOwner)
{
    /// <summary>A row annotated "owned by FS-NN" is a cross-reference, not an ownership claim.</summary>
    internal bool IsConsumed => ConsumedOwner is not null;
}

/// <summary>
/// Extracts the registry table out of a `docs/FS/FS-NN-*.md` module
/// (docs/FEATURE-REGISTRY-TOOLING.md §6.6). Deliberately tolerant about everything the
/// spec does not pin down: only the heading form, the three column names and the
/// consumed-row annotation are load-bearing.
/// </summary>
internal static partial class FsModuleTable
{
    [GeneratedRegex(@"^(?<hashes>#+)\s+(?:\d+\.\s+)?Feature registry entries\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex SectionHeading();

    [GeneratedRegex(@"^(?<hashes>#+)\s+\S", RegexOptions.CultureInvariant)]
    private static partial Regex AnyHeading();

    [GeneratedRegex(@"owned by (FS-[0-9]{2})", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ConsumedOwner();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRun();

    /// <summary>Result of parsing one module: its rows plus any REG016 findings.</summary>
    internal sealed record Parsed(IReadOnlyList<FsTableRow> Rows, IReadOnlyList<Finding> Findings);

    /// <summary>Parses the registry table of one FS module. A module without the section yields no rows.</summary>
    internal static Parsed Parse(string fsFileRelativePath, IReadOnlyList<string> lines)
    {
        var rows = new List<FsTableRow>();
        var findings = new List<Finding>();

        int start = -1;
        int headingLevel = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            Match match = SectionHeading().Match(lines[i]);
            if (match.Success)
            {
                start = i + 1;
                headingLevel = match.Groups["hashes"].Value.Length;
                break;
            }
        }

        if (start < 0)
        {
            return new Parsed(rows, findings);
        }

        int end = lines.Count;
        for (int i = start; i < lines.Count; i++)
        {
            Match heading = AnyHeading().Match(lines[i]);
            if (heading.Success && heading.Groups["hashes"].Value.Length <= headingLevel)
            {
                end = i;
                break;
            }
        }

        ParseTables(fsFileRelativePath, lines, start, end, rows, findings);
        return new Parsed(rows, findings);
    }

    private static void ParseTables(
        string fsFileRelativePath,
        IReadOnlyList<string> lines,
        int start,
        int end,
        List<FsTableRow> rows,
        List<Finding> findings)
    {
        int index = start;
        while (index < end)
        {
            if (!IsTableRow(lines[index]))
            {
                index++;
                continue;
            }

            // A markdown table is a header row, a delimiter row, then body rows.
            int headerLine = index;
            string[] headers = SplitRow(lines[headerLine]);
            index++;
            if (index >= end || !IsDelimiterRow(lines[index]))
            {
                continue;
            }

            index++;
            int idColumn = IndexOfColumn(headers, "id");
            int titleColumn = IndexOfColumn(headers, "title");
            int milestoneColumn = IndexOfColumn(headers, "milestone");
            bool usable = idColumn >= 0 && titleColumn >= 0 && milestoneColumn >= 0;
            if (!usable)
            {
                findings.Add(new Finding(
                    "REG016",
                    fsFileRelativePath,
                    headerLine + 1,
                    Message.Reg016(fsFileRelativePath, headerLine + 1, string.Join(", ", headers))));
            }

            while (index < end && IsTableRow(lines[index]))
            {
                if (usable)
                {
                    AddRow(SplitRow(lines[index]), idColumn, titleColumn, milestoneColumn, index + 1, rows);
                }

                index++;
            }
        }
    }

    private static void AddRow(
        string[] cells,
        int idColumn,
        int titleColumn,
        int milestoneColumn,
        int line,
        List<FsTableRow> rows)
    {
        if (cells.Length <= Math.Max(idColumn, Math.Max(titleColumn, milestoneColumn)))
        {
            return;
        }

        string id = Clean(cells[idColumn]);
        if (!RegistryAreas.FeatureId().IsMatch(id))
        {
            // Not an F-id row — FS-13's H-* harness rows and prose rows land here by construction.
            return;
        }

        // Both cells are kept verbatim so REG009/REG010 quote the module's own wording;
        // normalisation happens only inside the comparisons below.
        string title = cells[titleColumn].Trim();
        string milestone = cells[milestoneColumn].Trim();
        Match consumed = ConsumedOwner().Match(title);
        rows.Add(new FsTableRow(id, title, milestone, line, consumed.Success ? consumed.Groups[1].Value : null));
    }

    /// <summary>
    /// REG010 title comparison: trim, drop markdown code-span backticks, collapse whitespace
    /// runs, compare ordinal case-insensitively. Backticks are table formatting rather than
    /// title text — a registry title must never have to carry markdown to satisfy the check.
    /// </summary>
    internal static bool TitlesMatch(string tableTitle, string yamlTitle) =>
        string.Equals(NormalizeTitle(tableTitle), NormalizeTitle(yamlTitle), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// REG009 milestone comparison: the leading token of the cell. A module may annotate the
    /// cell (`M4 (pending OPEN-8)`, `M5 (detected+reported from M1)`) — the annotation is
    /// prose for readers, and the yaml could not hold it anyway (GEN008 rejects it).
    /// </summary>
    internal static string MilestoneToken(string cell)
    {
        string stripped = StripBackticks(cell).Trim();
        int space = stripped.IndexOf(' ', StringComparison.Ordinal);
        return space < 0 ? stripped : stripped[..space];
    }

    private static string NormalizeTitle(string title) =>
        WhitespaceRun().Replace(StripBackticks(title).Trim(), " ");

    private static string StripBackticks(string text) => text.Replace("`", string.Empty, StringComparison.Ordinal);

    private static bool IsTableRow(string line) => line.TrimStart().StartsWith('|');

    private static bool IsDelimiterRow(string line) =>
        IsTableRow(line) && SplitRow(line).All(static c => c.Length > 0 && c.Trim('-', ':', ' ').Length == 0);

    private static string[] SplitRow(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        string[] cells = trimmed.Split('|');
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i] = cells[i].Trim();
        }

        return cells;
    }

    private static int IndexOfColumn(string[] headers, string name)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            if (string.Equals(Clean(headers[i]), name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static string Clean(string cell) => cell.Trim().Trim('`').Trim();
}
