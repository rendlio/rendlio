using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Every chart of every committed workbook draws from a sheet that is in its file, or the README
/// beside the workbook says why it does not.
/// </summary>
/// <remarks>
/// Nothing else notices. This engine draws a chart from the values cached in it and reads the reference
/// only where it calculated the formulas (FS-05 §2), so a chart that points nowhere has a green golden, while desktop Excel shows
/// <c>#REF!</c> and an empty plot, and a comparison with Excel's page says nothing. Four workbooks stood
/// like that until RE-1263.
/// </remarks>
public sealed partial class ChartReferenceTests
{
    private const string ChartExContentType = "application/vnd.ms-office.chartex+xml";

    /// <summary>What stands before a name of the workbook itself.</summary>
    private const string OwnWorkbook = "[0]!";

    /// <summary>The sheet a reference names, <c>'quoted''s'!</c> or <c>plain!</c>, wherever it stands in the formula.</summary>
    [GeneratedRegex("(?:'(?<name>(?:[^']|'')+)'|(?<name>[^'!,:()\\s]+))!", RegexOptions.CultureInvariant)]
    private static partial Regex SheetPrefix();

    [Fact]
    public void Every_chart_draws_from_a_sheet_of_its_own_workbook_or_the_README_says_why()
    {
        string fixtures = Path.Combine(RepoPaths.Root, "spec", "fixtures");
        List<string> lost = [];
        int references = 0;

        foreach (string path in Directory
            .EnumerateFiles(fixtures, "*.xls?", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal))
        {
            string readme = Path.Combine(Path.GetDirectoryName(path)!, "README.md");
            string words = File.Exists(readme) ? File.ReadAllText(readme) : string.Empty;

            foreach ((string part, string reference, string? missing) in References(File.ReadAllBytes(path)))
            {
                references++;
                if (missing is not null && !Explained(words, missing))
                {
                    lost.Add($"{Path.GetRelativePath(fixtures, path).Replace('\\', '/')} {part}: {reference}");
                }
            }
        }

        references.ShouldBeGreaterThan(0, "a sweep that reads no reference finds no lost one either");
        lost.ShouldBeEmpty(
            "these charts name no sheet of their own file, so desktop Excel cannot read their data. Name the "
                + "sheet that holds it, or say why it is missing in the README beside the workbook, in a line "
                + "that begins with **Not in the file: `<what is missing>`.**");
    }

    [Theory]
    [InlineData("Revenue!$B$2:$B$5", null)]
    [InlineData("'Kim''s data'!$B$2:$B$5", null)]
    [InlineData("_xlchart.v1.0", null)]
    [InlineData("Data!$B$2:$B$5", "Data")]
    [InlineData("(Revenue!$B$2,'Old data'!$B$4)", "Old data")]
    [InlineData("_xlchart.v1.1", "Data")]
    [InlineData("Revenue!#REF!", "#REF")]
    [InlineData("$B$1:$B$3", "$B$1:$B$3")]
    [InlineData("[0]!_xlchart.v1.0", null)]
    [InlineData("[0]!_xlchart.v1.1", "Data")]
    [InlineData("[0]!OfAName", null)]
    [InlineData("[0]!Nobody", "Nobody")]
    [InlineData("Orders[Amount]", null)]
    [InlineData("Others[Amount]", "Others[Amount]")]
    public void A_reference_is_lost_when_no_sheet_of_the_file_has_the_name_it_states(string reference, string? missing)
    {
        byte[] workbook = ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text(
                "[Content_Types].xml",
                $"""<Types xmlns="{OoxmlNamespaces.ContentTypes}"><Override PartName="/xl/charts/chart1.xml" ContentType="{ChartFixtures.ChartContentType}"/></Types>"""),
            ZipEntrySpec.Text(
                "xl/workbook.xml",
                $"""<workbook xmlns="{OoxmlNamespaces.SpreadsheetMl}"><sheets><sheet name="Revenue"/><sheet name="Kim's data"/></sheets><definedNames><definedName name="_xlchart.v1.0">Revenue!$A$1</definedName><definedName name="_xlchart.v1.1">Data!$A$1</definedName><definedName name="OfAName">OFFSET(_xlchart.v1.0,1,0)</definedName></definedNames></workbook>"""),
            ZipEntrySpec.Text("xl/tables/table1.xml", $"""<table xmlns="{OoxmlNamespaces.SpreadsheetMl}" displayName="Orders"/>"""),
            ZipEntrySpec.Text(
                "xl/charts/chart1.xml",
                $"""<c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:f>{reference}</c:f></c:chartSpace>"""),
        ]);

        References(workbook).ShouldBe([("xl/charts/chart1.xml", reference, missing)]);
    }

    [Theory]
    [InlineData("# A workbook\n\n**Not in the file: `Data`.** Its chart is about a lost sheet.\n", true)]
    [InlineData("# A workbook\r\n\r\n**Not in the file: `Data`.** Its chart is about a lost sheet.\r\n", true)]
    [InlineData("**Not in the file: `Data`.**\n\nNo reason stands beside it.\n", false)]
    [InlineData("**Not in the file: `Old data`.** That is another sheet.\n", false)]
    [InlineData("Its chart reads `Data`.\n", false)]
    public void A_README_says_why_only_where_it_names_the_sheet_and_gives_a_reason(string readme, bool explained) =>
        Explained(readme, "Data").ShouldBe(explained);

    private static bool Explained(string readme, string missing)
    {
        string opening = $"**Not in the file: `{missing}`.**";
        return readme.Split('\n').Any(line =>
            line.StartsWith(opening, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(line[opening.Length..]));
    }

    /// <summary>
    /// What the charts of one workbook point to: the part, the reference, and the first thing it names
    /// that is not in the file, which for a reference without any sheet is the reference itself.
    /// </summary>
    /// <remarks>
    /// A chart of Excel 2016's newer families refers to a hidden defined name, and the name to the
    /// cells, so a name is followed to what it stands for. So is <c>[0]!Name</c>, and a table is in the file where a part is.
    /// </remarks>
    private static List<(string Part, string Reference, string? Missing)> References(byte[] workbook)
    {
        List<(string, string, string?)> found = [];
        using var bytes = new MemoryStream(workbook);
        using ZipArchive? package = Open(bytes);
        string[] charts =
        [
            .. Elements(package?.GetEntry("[Content_Types].xml"), "Override")
                .Where(static part => (string?)part.Attribute("ContentType") is ChartFixtures.ChartContentType or ChartExContentType)
                .Select(static part => ((string)part.Attribute("PartName")!).TrimStart('/')),
        ];

        if (charts.Length == 0)
        {
            return found;
        }

        List<XElement> declared = Elements(package!.GetEntry("xl/workbook.xml"), "sheet", "definedName");
        HashSet<string> sheets =
        [
            .. declared.Where(static one => one.Name.LocalName == "sheet").Select(static one => (string)one.Attribute("name")!),
        ];
        ILookup<string, string> names = declared
            .Where(static one => one.Name.LocalName == "definedName")
            .ToLookup(static one => (string)one.Attribute("name")!, static one => one.Value, StringComparer.Ordinal);

        string[] tables =
        [
            .. package.Entries.Where(static entry => entry.FullName.StartsWith("xl/tables/", StringComparison.Ordinal))
                .SelectMany(static entry => Elements(entry, "table")).Select(static table => $"{(string?)table.Attribute("displayName")}["),
        ];
        foreach (string part in charts)
        {
            foreach (string reference in Elements(package.GetEntry(part), "f").Select(static one => one.Value))
            {
                string name = reference.StartsWith(OwnWorkbook, StringComparison.Ordinal) ? reference[OwnWorkbook.Length..] : reference;

                // The formula of a name can be made of another name, OFFSET(Months,0,1).
                string[] stated = names.Contains(name)
                    ? [.. names[name].Where(one => !names.Any(other => one.Contains(other.Key, StringComparison.Ordinal)))]
                    : [name];
                found.Add((part, reference, stated
                    .Where(one => !tables.Any(table => one.StartsWith(table, StringComparison.Ordinal)))
                    .Select(one => Missing(one, sheets)).FirstOrDefault(static one => one is not null)));
            }
        }

        return found;
    }

    private static string? Missing(string formula, HashSet<string> sheets)
    {
        string[] named =
        [
            .. SheetPrefix().Matches(formula)
                .Select(static match => match.Groups["name"].Value.Replace("''", "'", StringComparison.Ordinal)),
        ];

        return named.Length == 0 ? formula : named.FirstOrDefault(name => !sheets.Contains(name));
    }

    /// <summary>The file as a package, or <see langword="null"/>: some fixtures are no zip at all, on purpose.</summary>
    private static ZipArchive? Open(Stream bytes)
    {
        try
        {
            return new ZipArchive(bytes, ZipArchiveMode.Read);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// The elements of one part with these local names, up to the end of the part or to the place where
    /// it is broken off, as <c>CHT/detect-families/malformed.xlsx</c> is on purpose.
    /// </summary>
    private static List<XElement> Elements(ZipArchiveEntry? part, params string[] localNames)
    {
        List<XElement> found = [];
        if (part is null)
        {
            return found;
        }

        using Stream content = part.Open();
        using var reader = XmlReader.Create(content);
        try
        {
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element && localNames.Contains(reader.LocalName))
                {
                    found.Add((XElement)XNode.ReadFrom(reader));
                }
                else
                {
                    reader.Read();
                }
            }
        }
        catch (XmlException)
        {
            // What stands before the break counts.
        }

        return found;
    }
}
