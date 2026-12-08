using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The premise every reading in <c>docs/internal/oracle-probes/FS-05-m6-families.md</c> is
/// attributed by, and the two places that premise is written down outside it.
/// </summary>
/// <remarks>
/// <para><b>What this class is for, and why it is not
/// <see cref="ChartM6FixtureTests"/>.</b> That class reads the seven M6 probe packages'
/// <c>xl/charts/chartN.xml</c> parts <em>by position</em> — <c>parts[3]</c> of
/// <c>CHT/bubble</c> is "the <c>c:sizeRepresents="w"</c> one", <c>parts[2]</c> of
/// <c>CHT/surface</c> is "the top view". Every one of those positions is a claim about which
/// SHEET the part belongs to, because the record's tables are keyed on sheet names
/// (<c>bubble-width</c>, <c>topview</c>) and the rig exported one page per sheet. Nothing asserted
/// that binding. A re-authoring that put two charts on one sheet, renamed a sheet, or numbered the
/// chart parts in any other order would leave every assertion in that class passing over markup
/// attributed to the wrong row of the record.</para>
/// <para><b>The record's own words for it</b> (§1.3): "One chart per <em>worksheet</em>, so one
/// exported page is one chart and no reading is attributed by guesswork." That sentence is the
/// premise; the first test below is it, measured.</para>
/// <para><b>Why the other two are here.</b> A probe record is only evidence while the documents
/// that cite it still quote the same numbers. Each fixture README restates its plan's sheet list
/// and its exported PDF's SHA-256, and neither restatement is derivable from the package — the PDF
/// is oracle output and is never committed (FS-13; URS SEC-07), so the hash exists in exactly two
/// files and nothing but a comparison can keep them equal. Both were checked by hand when the seven
/// landed; both are checked here from now on.</para>
/// <para>This class walks the package graph itself rather than through <c>Rendlio.Ooxml</c>: what it
/// asserts is a property of the committed bytes, and a defect in the engine's own part binding must
/// not be able to make it pass.</para>
/// </remarks>
public sealed class Fs05M6ProbeProvenanceTests
{
    /// <summary>The probe record, whose §1.4 table is one side of the hash comparison.</summary>
    private const string Record = "docs/internal/oracle-probes/FS-05-m6-families.md";

    /// <summary>The OPC relationships namespace, which every <c>.rels</c> part is in.</summary>
    private static readonly XNamespace PackageRelationships =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>The namespace of the <c>r:id</c> attribute on a <c>&lt;sheet&gt;</c>.</summary>
    private static readonly XNamespace OfficeRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>The SpreadsheetML namespace, which <c>&lt;sheets&gt;</c> is in.</summary>
    private static readonly XNamespace Spreadsheet =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// A row of the record's §1.4 export table: the plan, then its exported PDF's SHA-256.
    /// </summary>
    /// <remarks>
    /// The 64-hex group is what separates this table from the plan table above it, whose third
    /// column is a fixture path. Both are the only two-or-three-column tables in the file that key
    /// on a backticked plan name, so the digest itself does the selecting.
    /// </remarks>
    private static readonly Regex ExportRow = new(
        @"^\|\s*`(?<plan>[a-z0-9-]+)`\s*\|\s*`(?<digest>[0-9a-f]{64})`\s*\|\s*$",
        RegexOptions.Multiline);

    /// <summary>
    /// The one fenced digest a probe README ends with, under its "Do not re-pack this file" heading.
    /// </summary>
    private static readonly Regex FencedDigest = new(
        @"^```\r?\n(?<digest>[0-9a-f]{64})\r?\n```\s*$",
        RegexOptions.Multiline);

    /// <summary>
    /// The seven plans this run committed, each with the sheets it authored in the order
    /// <c>xl/workbook.xml</c> declares them — which is the order the record's tables read.
    /// </summary>
    /// <remarks>
    /// Forty-four sheets, the same forty-four
    /// <see cref="ChartM6FixtureTests.The_seven_probe_workbooks_hold_the_forty_four_chart_parts_the_M6_sections_were_measured_from"/>
    /// counts as chart parts — stated here as NAMES rather than as a count, because a count cannot
    /// see a rename and the names are what the record and the READMEs key their rows on. The
    /// eighth plan of the record's §1.4, <c>chartex-families</c>, is deliberately absent: it was not
    /// committed, and <c>CHT/chartex</c> (RE-1240) is the package FS-05 cites for that family.
    /// </remarks>
    private static readonly (string Fixture, string[] Sheets)[] Plans =
    [
        ("CHT/stacked-groupings", [
            "col-stacked", "col-stacked100", "bar-stacked", "bar-stacked100",
            "line-stacked", "line-stacked100", "area-stacked", "area-stacked100",
            "col-stacked-neg", "area-stacked-neg", "col-stacked-gap", "line-stacked-gap",
            "col-stacked-legend", "col-clustered-legend",
        ]),
        ("CHT/doughnut-ofpie", [
            "doughnut", "doughnut-rings", "doughnut-angle", "doughnut-hole25",
            "pieofpie", "barofpie", "pieofpie-split",
        ]),
        ("CHT/radar", ["radar", "radar-markers", "radar-filled", "radar-two"]),
        ("CHT/bubble", ["bubble", "bubble-scale50", "bubble-scale200", "bubble-width", "bubble-neg"]),
        ("CHT/stock", ["hlc", "ohlc", "vhlc", "vohlc"]),
        ("CHT/surface", ["surface", "wireframe", "topview"]),
        ("CHT/view3d", ["cube", "bar3d", "bar3d-view", "bar3d-flat", "line3d", "pie3d", "area3d"]),
    ];

    /// <summary>
    /// The record §1.3 premise: the i-th sheet a probe workbook declares owns exactly one chart,
    /// and it is <c>xl/charts/chart(i+1).xml</c> — the part
    /// <see cref="ChartM6FixtureTests"/> reads at position i.
    /// </summary>
    /// <remarks>
    /// <para>The binding is resolved the only way it is defined — worksheet relationship by
    /// <c>r:id</c>, then the worksheet's own drawing relationship, then the drawing's chart
    /// relationship. Never by position in a <c>.rels</c> part: desktop Excel states these
    /// packages' relationship ELEMENTS in an order of its own, which is why all seven are listed in
    /// <c>FixtureWorksheetOrderTests.Swapped</c>. Resolving by id is what makes that scatter
    /// irrelevant, and asserting the result is what makes it provably irrelevant here.</para>
    /// <para>Each half fails differently on purpose. Two charts on one sheet breaks the drawing
    /// count; a chart sheet breaks the <c>xl/chartsheets/</c> assertion — and it would break the
    /// rig's page attribution too, since Excel exports a chart sheet as a full page of its own.</para>
    /// </remarks>
    [Fact]
    public void Each_probe_sheet_owns_one_chart_and_the_chart_numbering_is_the_sheet_order()
    {
        int sheets = 0;

        foreach ((string fixture, string[] expected) in Plans)
        {
            using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureFile(fixture, "input.xlsx"));

            Entries(package, "xl/chartsheets/").ShouldBeEmpty($"{fixture} chart sheets");
            Entries(package, "xl/worksheets/sheet").Count.ShouldBe(expected.Length, $"{fixture} worksheets");
            Entries(package, "xl/drawings/drawing").Count.ShouldBe(expected.Length, $"{fixture} drawings");
            Entries(package, "xl/charts/chart").Count.ShouldBe(expected.Length, $"{fixture} charts");

            List<string> declared = [];
            List<string> charts = [];

            foreach (XElement sheet in Part(package, "xl/workbook.xml").Descendants(Spreadsheet + "sheet"))
            {
                declared.Add((string?)sheet.Attribute("name") ?? string.Empty);
                charts.Add(ChartOf(package, sheet));
            }

            string[] numbered =
            [
                .. Enumerable.Range(1, expected.Length).Select(static number =>
                    "xl/charts/chart" + number.ToString(CultureInfo.InvariantCulture) + ".xml"),
            ];

            // Joined rather than compared as sequences: for IEnumerable<string> Shouldly binds the
            // Case-sensitivity overload, which leaves no room for the message naming the fixture —
            // and with seven packages in one loop that name is most of the failure's value.
            string.Join(" ", declared)
                .ShouldBe(string.Join(" ", expected), $"{fixture} sheet names, in declaration order");
            string.Join(" ", charts)
                .ShouldBe(string.Join(" ", numbered), $"{fixture} chart part per declared sheet");

            sheets += declared.Count;
        }

        sheets.ShouldBe(44, "sheets over the seven committed plans");
    }

    /// <summary>
    /// Every sheet a probe workbook declares is named in that fixture's own README, backticked —
    /// so the README's per-sheet table cannot drift away from the package it describes.
    /// </summary>
    /// <remarks>
    /// The weakest useful form of the claim, and deliberately so: a README is prose and the order
    /// and shape of its table are its author's business, but a sheet the package holds and the
    /// README never mentions is a measurement nobody can find, and a name the README mentions after
    /// a rename is a row pointing at nothing. Occurrence in both directions catches both.
    /// </remarks>
    [Fact]
    public void Every_probe_sheet_is_named_in_its_own_README()
    {
        foreach ((string fixture, string[] sheets) in Plans)
        {
            string readme = RepoPaths.Text($"spec/fixtures/{fixture}/README.md");

            foreach (string sheet in sheets)
            {
                readme.Contains($"`{sheet}`", StringComparison.Ordinal)
                    .ShouldBeTrue($"{fixture}/README.md names `{sheet}`");
            }
        }
    }

    /// <summary>
    /// Each probe README quotes the exported PDF's SHA-256 that the record's §1.4 table gives for
    /// the same plan.
    /// </summary>
    /// <remarks>
    /// <para>The digest is the one number in this set that <b>cannot</b> be re-derived from
    /// anything in the repository: the PDF it names is oracle output, never committed (FS-13;
    /// URS SEC-07). It exists in exactly two files, and a re-baseline that updates one and not the
    /// other leaves a README promising a hash the record denies — with nothing on either side able
    /// to notice. So the comparison is the whole of the guarantee.</para>
    /// <para>The record's table carries eight rows, one more than there are committed fixtures:
    /// <c>chartex-families</c> was exported and measured but not committed. That count is asserted
    /// too, so a row that disappears is a failure rather than a silently smaller loop.</para>
    /// </remarks>
    [Fact]
    public void Every_probe_README_quotes_the_export_digest_the_record_tabulates()
    {
        var tabulated = ExportRow
            .Matches(RepoPaths.Text(Record))
            .ToDictionary(
                static match => match.Groups["plan"].Value,
                static match => match.Groups["digest"].Value,
                StringComparer.Ordinal);

        tabulated.Count.ShouldBe(8, "rows in the record's export-digest table");
        tabulated.ShouldContainKey("chartex-families");

        foreach ((string fixture, _) in Plans)
        {
            string plan = fixture["CHT/".Length..];
            MatchCollection fenced = FencedDigest.Matches(RepoPaths.Text($"spec/fixtures/{fixture}/README.md"));

            fenced.Count.ShouldBe(1, $"{fixture}/README.md fenced digests");
            tabulated.ShouldContainKey(plan);
            fenced[0].Groups["digest"].Value.ShouldBe(tabulated[plan], $"{fixture}/README.md export digest");
        }
    }

    /// <summary>The part a sheet's drawing's chart relationship resolves to.</summary>
    /// <param name="package">The workbook package.</param>
    /// <param name="sheet">One <c>&lt;sheet&gt;</c> of <c>xl/workbook.xml</c>.</param>
    /// <returns>The chart part's name, forward-slashed from the package root.</returns>
    private static string ChartOf(ZipArchive package, XElement sheet)
    {
        string worksheet = Resolve(
            package,
            "xl/workbook.xml",
            (string?)sheet.Attribute(OfficeRelationships + "id") ?? string.Empty);

        return Sole(package, Sole(package, worksheet, "/drawing"), "/chart");
    }

    /// <summary>
    /// The part a named part's one relationship of a kind resolves to, failing when there is not
    /// exactly one.
    /// </summary>
    /// <param name="package">The workbook package.</param>
    /// <param name="part">The source part's name.</param>
    /// <param name="suffix">The relationship type's last segment, with its slash.</param>
    /// <returns>The target part's name, forward-slashed from the package root.</returns>
    private static string Sole(ZipArchive package, string part, string suffix)
    {
        List<XElement> matching =
        [
            .. Relationships(package, part)
                .Where(relationship =>
                    ((string?)relationship.Attribute("Type") ?? string.Empty)
                        .EndsWith(suffix, StringComparison.Ordinal)),
        ];

        matching.Count.ShouldBe(1, $"{part} relationships of kind {suffix}");

        return Target(part, (string?)matching[0].Attribute("Target") ?? string.Empty);
    }

    /// <summary>The part a named part's relationship of a given id resolves to.</summary>
    /// <param name="package">The workbook package.</param>
    /// <param name="part">The source part's name.</param>
    /// <param name="id">The relationship id.</param>
    /// <returns>The target part's name, forward-slashed from the package root.</returns>
    private static string Resolve(ZipArchive package, string part, string id)
    {
        XElement relationship = Relationships(package, part)
            .Single(candidate => (string?)candidate.Attribute("Id") == id);

        return Target(part, (string?)relationship.Attribute("Target") ?? string.Empty);
    }

    /// <summary>A part's relationship elements, in the order the <c>.rels</c> part states them.</summary>
    /// <param name="package">The workbook package.</param>
    /// <param name="part">The part whose relationships are wanted.</param>
    /// <returns>Its <c>Relationship</c> elements.</returns>
    private static IEnumerable<XElement> Relationships(ZipArchive package, string part)
    {
        int slash = part.LastIndexOf('/');

        return Part(package, $"{part[..slash]}/_rels{part[slash..]}.rels")
            .Elements(PackageRelationships + "Relationship");
    }

    /// <summary>A relationship target, resolved against the source part's directory.</summary>
    /// <param name="part">The source part's name.</param>
    /// <param name="target">The relationship's <c>Target</c>.</param>
    /// <returns>The target part's name, forward-slashed from the package root.</returns>
    /// <remarks>
    /// Only the three forms these packages use: absolute, parent-relative and sibling. A target of
    /// any other shape would resolve to a part name that does not exist, which
    /// <see cref="Part"/> then reports by name.
    /// </remarks>
    private static string Target(string part, string target)
    {
        if (target.StartsWith('/'))
        {
            return target[1..];
        }

        string directory = part[..part.LastIndexOf('/')];

        return target.StartsWith("../", StringComparison.Ordinal)
            ? $"{directory[..directory.LastIndexOf('/')]}/{target["../".Length..]}"
            : $"{directory}/{target}";
    }

    /// <summary>The entries of a package whose names start with a prefix.</summary>
    /// <param name="package">The workbook package.</param>
    /// <param name="prefix">The prefix, forward-slashed from the package root.</param>
    /// <returns>Their names.</returns>
    private static IReadOnlyList<string> Entries(ZipArchive package, string prefix) =>
    [
        .. package.Entries
            .Select(static entry => entry.FullName)
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal)
                && !name.Contains("/_rels/", StringComparison.Ordinal)),
    ];

    /// <summary>One part of a package, parsed.</summary>
    /// <param name="package">The workbook package.</param>
    /// <param name="name">The part's name, forward-slashed from the package root.</param>
    /// <returns>Its root element.</returns>
    private static XElement Part(ZipArchive package, string name)
    {
        ZipArchiveEntry entry = package.GetEntry(name)
            ?? throw new InvalidOperationException($"The package has no part '{name}'.");

        using Stream content = entry.Open();

        return XElement.Load(content);
    }
}
