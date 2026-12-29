using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>
/// How much is in a workbook, counted in its parts, and what Excel has to be told before it prints it.
/// </summary>
/// <param name="Cells">Cells with a value.</param>
/// <param name="Formulas">Cells with a formula.</param>
/// <param name="Sheets">Worksheets.</param>
/// <param name="Features">Which of <see cref="All"/> are in it.</param>
/// <param name="StoredValues">
/// Whether a formula reads the clock or draws a random number. Excel calculates such a cell anew whenever it
/// opens the file, so it prints another value than the one that is stored; these workbooks are opened with
/// calculation held.
/// </param>
/// <param name="LetterSheets">
/// The sheets, counted from 1, that name no paper. Excel prints them on whatever the default printer holds;
/// they are given Letter, which is the file format's own default.
/// </param>
internal sealed partial record Census(
    int Cells,
    int Formulas,
    int Sheets,
    IReadOnlyList<string> Features,
    bool StoredValues,
    IReadOnlyList<int> LetterSheets)
{
    internal const string Chart = "chart";

    internal const string Pivot = "pivot table";

    internal const string Picture = "picture";

    internal const string Conditional = "conditional formatting";

    internal static readonly string[] All = [Chart, Pivot, Picture, Conditional];

    /// <summary>What a package that cannot be read counts as.</summary>
    internal static Census Unreadable { get; } = new(0, 0, 0, [], false, []);

    /// <summary>
    /// The rule for the public test workbooks: 1,000 filled cells, or 50 and one of <see cref="All"/>.
    /// </summary>
    internal bool IsReal => Cells >= 1000 || (Cells >= 50 && Features.Count > 0);

    internal static Census Of(string path)
    {
        try
        {
            using ZipArchive package = ZipFile.OpenRead(path);
            return Of(package);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            return Unreadable;
        }
    }

    private static Census Of(ZipArchive package)
    {
        int cells = 0;
        int formulas = 0;
        int sheets = 0;
        bool stored = false;
        var features = new HashSet<string>(StringComparer.Ordinal);
        var unstated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string workbook = string.Empty;
        string relations = string.Empty;

        foreach (ZipArchiveEntry entry in package.Entries)
        {
            string name = entry.FullName.Replace('\\', '/').TrimStart('/');
            if (ChartPart().IsMatch(name))
            {
                features.Add(Chart);
            }
            else if (name.Contains("pivotTables/", StringComparison.OrdinalIgnoreCase))
            {
                features.Add(Pivot);
            }
            else if (name.Contains("/media/", StringComparison.OrdinalIgnoreCase))
            {
                features.Add(Picture);
            }
            else if (name.EndsWith("workbook.xml", StringComparison.OrdinalIgnoreCase))
            {
                workbook = ReadText(entry);
                stored |= Clock().IsMatch(workbook);
            }
            else if (name.EndsWith("workbook.xml.rels", StringComparison.OrdinalIgnoreCase))
            {
                relations = ReadText(entry);
            }
            else if (SheetPart().IsMatch(name))
            {
                sheets++;
                string text = ReadText(entry);
                (int filled, int calculated) = Count(text);
                cells += filled;
                formulas += calculated;
                stored |= calculated > 0
                    && Formula().Matches(text).Any(static match => Clock().IsMatch(match.Value));
                if (text.Contains("conditionalFormatting", StringComparison.Ordinal))
                {
                    features.Add(Conditional);
                }

                Match paper = Paper().Match(text);
                if (!paper.Success || int.Parse(paper.Groups[1].Value, CultureInfo.InvariantCulture) is 0 or 1)
                {
                    unstated.Add(PartName(name));
                }
            }
        }

        return new Census(
            cells,
            formulas,
            sheets,
            [.. All.Where(features.Contains)],
            stored,
            Ordinals(workbook, relations, unstated));
    }

    // One pass over the tags: the largest sheet among these workbooks is 60 MB of XML.
    private static (int Cells, int Formulas) Count(string text)
    {
        int cells = 0;
        int formulas = 0;
        bool counted = true;
        foreach (ValueMatch tag in CellTag().EnumerateMatches(text))
        {
            ReadOnlySpan<char> name = text.AsSpan(tag.Index + 1, tag.Length - 1);
            switch (name[name.IndexOf(':') + 1])
            {
                case 'c':
                    counted = false;
                    break;
                case 'f':
                    formulas++;
                    break;
                default:
                    cells += counted ? 0 : 1;
                    counted = true;
                    break;
            }
        }

        return (cells, formulas);
    }

    private static List<int> Ordinals(string workbook, string relations, HashSet<string> parts)
    {
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match relation in RelationTag().Matches(relations))
        {
            targets[Attribute(relation.Value, "Id")] = PartName(Attribute(relation.Value, "Target"));
        }

        var ordinals = new List<int>();
        int ordinal = 0;
        foreach (Match sheet in SheetTag().Matches(workbook))
        {
            ordinal++;
            if (targets.TryGetValue(sheet.Groups[1].Value, out string? part) && parts.Contains(part))
            {
                ordinals.Add(ordinal);
            }
        }

        return ordinals;
    }

    private static string Attribute(string tag, string name)
    {
        string opening = " " + name + "=\"";
        int from = tag.IndexOf(opening, StringComparison.Ordinal);
        if (from < 0)
        {
            return string.Empty;
        }

        from += opening.Length;
        int to = tag.IndexOf('"', from);
        return to < 0 ? string.Empty : tag[from..to];
    }

    // The folder counts: a chart sheet is a sheet1.xml too, in another one.
    private static string PartName(string path) => string.Join('/', path.Split('/').TakeLast(2));

    private static string ReadText(ZipArchiveEntry entry)
    {
        try
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (InvalidDataException)
        {
            // One damaged part does not make the others unreadable. What to think of the file is Excel's
            // to say.
            return string.Empty;
        }
    }

    [GeneratedRegex(@"charts?/chart(?:Ex)?[0-9]*\.xml$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChartPart();

    [GeneratedRegex(@"worksheets/[^/]+\.xml$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SheetPart();

    [GeneratedRegex(@"<(?:\w+:)?(?:c|v|is|f)(?=[\s>])", RegexOptions.CultureInvariant)]
    private static partial Regex CellTag();

    [GeneratedRegex(@"<(?:\w+:)?f(?:\s[^>]*)?>[^<]*<", RegexOptions.CultureInvariant)]
    private static partial Regex Formula();

    [GeneratedRegex(@"\b(?:TODAY|NOW|RAND|RANDBETWEEN|RANDARRAY)\(", RegexOptions.CultureInvariant)]
    private static partial Regex Clock();

    [GeneratedRegex("<(?:\\w+:)?pageSetup\\s[^>]*?\\bpaperSize=\"([0-9]{1,9})\"", RegexOptions.CultureInvariant)]
    private static partial Regex Paper();

    [GeneratedRegex("<(?:\\w+:)?sheet\\s[^>]*?\\b\\w+:id=\"([^\"]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex SheetTag();

    [GeneratedRegex("<(?:\\w+:)?Relationship\\s[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex RelationTag();
}
