using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The public sample workbooks are still the workbooks the gallery claims to be showing.
/// </summary>
/// <remarks>
/// A gallery entry's title is a claim about its workbook — "Invoice (3 pages)", "Budget with
/// charts", "Wide timesheet" — and a fixture that rotted into something else would go on producing
/// a green pipeline and a wrong gallery. So each claim is a property asserted here, and this file
/// is also the machine-readable half of <c>fixtures/README.md</c>.
/// </remarks>
public sealed class FixtureIntegrityTests
{
    private static readonly byte[] ZipLocalFileHeader = [0x50, 0x4B, 0x03, 0x04];

    /// <summary>
    /// A ceiling on a committed fixture, and a low one on purpose: these are published to a
    /// public-read container and cloned by everyone who clones the repository.
    /// </summary>
    private const int SizeCeilingBytes = 64 * 1024;

    [Fact]
    public void Every_sample_in_the_set_has_a_committed_workbook_and_nothing_else_is_committed()
    {
        string[] declared = [.. SampleSet.All.Select(sample => sample.FixtureFileName)];

        foreach (string name in declared)
        {
            File.Exists(Path.Combine(LaneFiles.Fixtures, name)).ShouldBeTrue(
                $"{name} is missing. A sample whose workbook is not committed converts nothing.");
        }

        // The other direction: an unreferenced workbook is either dead weight or a sample nobody
        // finished, and both are worth noticing while the set is three files long.
        Directory.EnumerateFiles(LaneFiles.Fixtures)
            .Select(Path.GetFileName)
            .Where(name => !string.Equals(name, "README.md", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ShouldBe([.. declared.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void Every_id_is_a_unique_url_safe_slug()
    {
        // The id reaches a URL — the asset paths are built from it — and keys the island's list.
        string[] ids = [.. SampleSet.All.Select(sample => sample.Id)];

        ids.Distinct(StringComparer.Ordinal).Count().ShouldBe(ids.Length);
        foreach (string id in ids)
        {
            id.ShouldNotBeNullOrWhiteSpace();
            id.All(character =>
                    char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-')
                .ShouldBeTrue(id + " is not a lowercase slug");
        }
    }

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void Every_workbook_is_a_small_zip_with_no_macro_project(string name)
    {
        string path = Path.Combine(LaneFiles.Fixtures, name);

        File.ReadAllBytes(path).Take(4).ShouldBe(ZipLocalFileHeader, $"{name} is not a ZIP container");
        new FileInfo(path).Length.ShouldBeLessThan(
            SizeCeilingBytes,
            $"{name} is larger than the ceiling a committed, publicly served fixture gets.");

        using ZipArchive package = Open(name);
        package.GetEntry("xl/workbook.xml").ShouldNotBeNull($"{name} declares no workbook part");
        package.GetEntry("xl/vbaProject.bin").ShouldBeNull(
            $"{name} carries a VBA project. A public sample ships no executable content, and a macro "
            + "part would also put the conversion on the FS-09 unsupported ladder (exit 2).");
    }

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void Every_part_is_well_formed_xml_and_declared_in_the_content_types(string name)
    {
        using ZipArchive package = Open(name);

        var declared = new HashSet<string>(StringComparer.Ordinal);
        var defaults = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        XElement types = Parse(package, "[Content_Types].xml");
        foreach (XElement element in types.Elements())
        {
            if (element.Name.LocalName == "Override")
            {
                declared.Add(element.Attribute("PartName")!.Value);
            }
            else if (element.Name.LocalName == "Default")
            {
                defaults.Add(element.Attribute("Extension")!.Value);
            }
        }

        foreach (ZipArchiveEntry entry in package.Entries)
        {
            if (string.Equals(entry.FullName, "[Content_Types].xml", StringComparison.Ordinal))
            {
                continue;
            }

            // Every part in this package is XML, so parsing each one is both the well-formedness
            // check and the proof that nothing binary crept in.
            Parse(package, entry.FullName);

            string extension = Path.GetExtension(entry.FullName).TrimStart('.');
            bool covered = declared.Contains("/" + entry.FullName) || defaults.Contains(extension);
            covered.ShouldBeTrue(
                $"{name}: no content type covers '{entry.FullName}'. A part a reader cannot type is "
                + "a part it may refuse.");
        }
    }

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void Every_relationship_points_at_a_part_that_is_in_the_package(string name)
    {
        using ZipArchive package = Open(name);
        var parts = new HashSet<string>(
            package.Entries.Select(entry => entry.FullName),
            StringComparer.Ordinal);

        int checkedTargets = 0;
        foreach (ZipArchiveEntry entry in package.Entries.Where(IsRelationshipPart))
        {
            string baseDirectory = RelationshipBase(entry.FullName);
            foreach (XElement relationship in Parse(package, entry.FullName).Elements())
            {
                string target = relationship.Attribute("Target")!.Value;
                string resolved = Normalise(baseDirectory, target);
                parts.ShouldContain(
                    resolved,
                    $"{name}: '{entry.FullName}' points at '{target}', which resolves to "
                    + $"'{resolved}' and is not in the package.");
                checkedTargets++;
            }
        }

        // Self-check: a package whose relationship parts this walk did not recognise would make
        // every assertion above vacuous.
        checkedTargets.ShouldBeGreaterThanOrEqualTo(
            4,
            $"{name}: only {checkedTargets} relationship target(s) were checked, so the walk found "
            + "almost nothing to check.");
    }

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void The_shared_string_table_counts_references_and_unique_entries_separately(string name)
    {
        // ECMA-376 gives the two attributes different meanings: `count` is the number of string-cell
        // REFERENCES in the workbook, `uniqueCount` the number of `si` entries. Writing one value
        // into both is the easy mistake, and it is invisible — both attributes are optional, so
        // nothing refuses the file, and the number is simply wrong to anyone who reads it.
        using ZipArchive package = Open(name);

        XElement table = Parse(package, "xl/sharedStrings.xml");
        XElement sheet = Parse(package, "xl/worksheets/sheet1.xml");

        int entries = table.Elements().Count(element => element.Name.LocalName == "si");
        int references = sheet.Elements()
            .Single(element => element.Name.LocalName == "sheetData")
            .Elements()
            .SelectMany(row => row.Elements())
            .Count(cell => cell.Attribute("t")?.Value == "s");

        entries.ShouldBeGreaterThan(0, $"{name} has an empty shared-string table");
        table.Attribute("uniqueCount")!.Value.ShouldBe(
            entries.ToString(CultureInfo.InvariantCulture),
            $"{name}: uniqueCount is not the number of si entries");
        table.Attribute("count")!.Value.ShouldBe(
            references.ToString(CultureInfo.InvariantCulture),
            $"{name}: count is not the number of string-cell references");
    }

    [Fact]
    public void At_least_one_workbook_reuses_a_shared_string_so_the_two_counts_differ()
    {
        // What makes the row above non-vacuous. `count` and `uniqueCount` are equal in a workbook
        // where every string is used once — `budget-charts` is one — so asserting them per workbook
        // would be satisfied by writing a single number into both attributes unless SOME workbook in
        // the set distinguishes them. Two do: the invoice cycles seven line-item descriptions across
        // forty rows, and the timesheet five roles across twenty-two.
        string[] differing =
        [
            .. SampleSet.All
                .Select(sample => sample.FixtureFileName)
                .Where(SharedStringCountsDiffer),
        ];

        differing.ShouldNotBeEmpty(
            "no committed workbook reuses a shared string, so nothing in this suite would notice "
            + "count and uniqueCount being written as one number again");
    }

    [Fact]
    public void The_invoice_carries_the_two_manual_page_breaks_its_title_depends_on()
    {
        // "Invoice (3 pages)" is a claim in the gallery. Two full-width manual row breaks are what
        // make it a property of the workbook rather than of a renderer's row-height arithmetic.
        using ZipArchive package = Open("invoice-3p.xlsx");
        XElement sheet = Parse(package, "xl/worksheets/sheet1.xml");

        XElement breaks = sheet.Elements().Single(element => element.Name.LocalName == "rowBreaks");
        breaks.Attribute("manualBreakCount")!.Value.ShouldBe("2");
        breaks.Elements().Count(element => element.Name.LocalName == "brk").ShouldBe(2);

        foreach (XElement brk in breaks.Elements())
        {
            brk.Attribute("man")!.Value.ShouldBe("1");
        }
    }

    [Fact]
    public void The_budget_carries_a_real_chart_part_reached_through_a_drawing()
    {
        // "Budget with charts". A picture of a chart would satisfy a reader glancing at the sample
        // and nothing else; what the gallery is showing off is a DrawingML chart the engine has to
        // lay out (FS-05).
        using ZipArchive package = Open("budget-charts.xlsx");

        package.GetEntry("xl/charts/chart1.xml").ShouldNotBeNull();
        package.GetEntry("xl/drawings/drawing1.xml").ShouldNotBeNull();

        XElement sheet = Parse(package, "xl/worksheets/sheet1.xml");
        sheet.Elements().Any(element => element.Name.LocalName == "drawing").ShouldBeTrue(
            "the sheet does not reference its drawing, so nothing anchors the chart to it");

        XElement chart = Parse(package, "xl/charts/chart1.xml");
        chart.Descendants().Count(element => element.Name.LocalName == "ser").ShouldBe(
            2,
            "the chart plots planned against actual, which is two series");
        chart.Descendants().Any(element => element.Name.LocalName == "barChart").ShouldBeTrue();
    }

    [Fact]
    public void The_timesheet_is_wide_and_says_so_in_its_page_setup()
    {
        // "Wide timesheet". Fourteen columns and a landscape sheet fitted to one page across —
        // otherwise the sample is a portrait page with half its columns on page two, which is the
        // opposite of what it is there to show.
        using ZipArchive package = Open("timesheet-wide.xlsx");
        XElement sheet = Parse(package, "xl/worksheets/sheet1.xml");

        XElement setup = sheet.Elements().Single(element => element.Name.LocalName == "pageSetup");
        setup.Attribute("orientation")!.Value.ShouldBe("landscape");
        setup.Attribute("fitToWidth")!.Value.ShouldBe("1");

        XElement data = sheet.Elements().Single(element => element.Name.LocalName == "sheetData");
        XElement header = data.Elements().Single(row => row.Attribute("r")!.Value == "3");
        header.Elements().Count().ShouldBe(14, "the header row is what makes the sheet fourteen wide");
    }

    [Fact]
    public void Regenerating_the_fixtures_reproduces_the_committed_packages()
    {
        // The reproducibility claim in fixtures/README.md, executed. Compared ENTRY BY ENTRY rather
        // than byte-for-byte on the whole file: the compressed stream is the runtime's deflate
        // implementation, which is free to retune between .NET versions and would then fail this
        // row for a reason that says nothing about the workbooks. What has to hold is that the
        // recipe still produces the same parts, in the same order, with the same bytes and the same
        // fixed timestamp — and that IS what makes the packages reproducible.
        foreach ((string fileName, byte[] content) in SampleWorkbooks.BuildAll())
        {
            using var rebuilt = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
            using ZipArchive committed = Open(fileName);

            rebuilt.Entries.Select(entry => entry.FullName)
                .ShouldBe(
                    [.. committed.Entries.Select(entry => entry.FullName)],
                    $"{fileName}: the recipe produces a different set or order of parts");

            foreach (ZipArchiveEntry entry in rebuilt.Entries)
            {
                ZipArchiveEntry other = committed.GetEntry(entry.FullName)!;
                entry.LastWriteTime.ShouldBe(
                    other.LastWriteTime,
                    $"{fileName}: '{entry.FullName}' carries a different timestamp, so the package "
                    + "is not reproducible.");
                Bytes(entry).ShouldBe(
                    Bytes(other),
                    $"{fileName}: '{entry.FullName}' differs from the committed part.");
            }
        }
    }

    [Fact]
    public void The_fixtures_readme_names_every_committed_workbook()
    {
        // The recipe is prose plus a verb (`fixtures`); the table is what a reader consults to know
        // what each workbook is FOR. A file the README does not mention is a file nobody can
        // account for.
        string readme = LaneFiles.ReadText(LaneFiles.FixturesReadme);

        foreach (SampleSet.Sample sample in SampleSet.All)
        {
            readme.ShouldContain(sample.FixtureFileName, Case.Sensitive);
            readme.ShouldContain(sample.Id, Case.Sensitive);
        }
    }

    /// <summary>Whether one workbook's <c>count</c> and <c>uniqueCount</c> are different numbers.</summary>
    private static bool SharedStringCountsDiffer(string name)
    {
        using ZipArchive package = Open(name);
        XElement table = Parse(package, "xl/sharedStrings.xml");

        return table.Attribute("count")!.Value != table.Attribute("uniqueCount")!.Value;
    }

    /// <summary>The committed workbook names, as theory data.</summary>
    /// <returns>One row per sample.</returns>
    public static TheoryData<string> FixtureNames()
    {
        var data = new TheoryData<string>();
        foreach (SampleSet.Sample sample in SampleSet.All)
        {
            data.Add(sample.FixtureFileName);
        }

        return data;
    }

    private static ZipArchive Open(string name) =>
        ZipFile.OpenRead(Path.Combine(LaneFiles.Fixtures, name));

    private static XElement Parse(ZipArchive package, string part)
    {
        using Stream stream = package.GetEntry(part).ShouldNotBeNull($"'{part}' is not in the package").Open();

        // DtdProcessing.Prohibit: a fixture is data, and a DTD in one would be a fixture that could
        // ask a reader to fetch something.
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        return XElement.Load(reader);
    }

    private static bool IsRelationshipPart(ZipArchiveEntry entry) =>
        entry.FullName.EndsWith(".rels", StringComparison.Ordinal);

    /// <summary>The directory a <c>.rels</c> part's targets are relative to.</summary>
    /// <remarks>
    /// OPC puts a part's relationships in <c>&lt;dir&gt;/_rels/&lt;name&gt;.rels</c> and resolves
    /// their targets against <c>&lt;dir&gt;</c> — so the base is the relationship part's
    /// grandparent, not its parent.
    /// </remarks>
    private static string RelationshipBase(string relationshipPart)
    {
        int rels = relationshipPart.LastIndexOf("_rels/", StringComparison.Ordinal);
        return rels <= 0 ? string.Empty : relationshipPart[..rels];
    }

    /// <summary>Resolves a relationship target against its base, collapsing <c>../</c>.</summary>
    private static string Normalise(string baseDirectory, string target)
    {
        var segments = new List<string>(
            baseDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries));

        foreach (string segment in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(segment, "..", StringComparison.Ordinal))
            {
                segments.RemoveAt(segments.Count - 1);
            }
            else if (!string.Equals(segment, ".", StringComparison.Ordinal))
            {
                segments.Add(segment);
            }
        }

        return string.Join('/', segments);
    }

    private static byte[] Bytes(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
