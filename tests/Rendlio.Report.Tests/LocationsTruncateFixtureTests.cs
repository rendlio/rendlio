using System.IO.Compression;
using System.Text.Json;

namespace Rendlio.Report.Tests;

/// <summary>
/// Fixture <c>PARSE/report-locations-truncate</c> — 25 occurrences of one feature, so the
/// report must say 20 locations, <c>locationsTruncated: true</c> and <c>count: 25</c>
/// (FS-09 §2, §6). The locations come out of the fixture workbook rather than being
/// hard-coded, so the assertion is about the fixture and not about this test file.
/// <para>
/// This is FS-09 OPEN-3's fixture. Its <em>ordering</em> half closed with FS-01 OPEN-36 — the
/// ordinal (sheet, ref, objectId) below is the engine's one rule — and only the retention half
/// stays open: which 20 of the 25 survive is still the order stages recorded them in.
/// </para>
/// </summary>
public sealed class LocationsTruncateFixtureTests
{
    private const string FixtureName = "PARSE/report-locations-truncate";

    [Fact]
    public void The_fixture_declares_twenty_five_occurrences()
    {
        FixtureLocations().Count.ShouldBe(25);
    }

    [Fact]
    public void Twenty_five_occurrences_report_as_twenty_locations_plus_a_truncation_flag()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.AddSheet(new SheetEntry("Truncate", 0, Printed: true));
        foreach (ReportLocation location in FixtureLocations())
        {
            builder.Add(
                Features.F_REC_MissingCache,
                FeatureStatus.Skipped,
                location,
                "Formula cell without a cached result renders empty.");
        }

        CompatibilityReport report = builder.Build(ReportFactory.Envelope(pageCount: 1));

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe("F-REC-missing-cache");
        entry.Count.ShouldBe(25);
        entry.Locations.Count.ShouldBe(20);
        entry.LocationsTruncated.ShouldBeTrue();
    }

    [Fact]
    public void The_serialized_report_stays_within_the_schema_cap()
    {
        ReportBuilder builder = ReportFactory.Builder();
        foreach (ReportLocation location in FixtureLocations())
        {
            builder.Add(Features.F_REC_MissingCache, FeatureStatus.Skipped, location);
        }

        using var document = JsonDocument.Parse(
            CompatibilityReportSerializer.ToJson(builder.Build(ReportFactory.Envelope())));

        JsonElement feature = document.RootElement.GetProperty("features")[0];
        feature.GetProperty("count").GetInt32().ShouldBe(25);
        feature.GetProperty("locations").GetArrayLength().ShouldBe(20);
        feature.GetProperty("locationsTruncated").GetBoolean().ShouldBeTrue();

        // The retained locations are ordinal-ordered by (sheet, ref, objectId), so A1 is followed
        // by A10..A19 and only then by A2. That is now a decision rather than an artefact: FS-01
        // OPEN-36 withdrew FS-01 §7's rival "(row, column)" reading, and FS-09 OPEN-3 was
        // re-scoped to its retention half alone. Spelled out in full, because the whole sequence
        // is what a consumer reads and the first element alone would not have caught a numeric
        // sort.
        feature.GetProperty("locations")
            .EnumerateArray()
            .Select(static location => location.GetProperty("ref").GetString())
            .ShouldBe(
                [
                    "A1", "A10", "A11", "A12", "A13", "A14", "A15", "A16", "A17", "A18", "A19",
                    "A2", "A20", "A3", "A4", "A5", "A6", "A7", "A8", "A9",
                ]);
    }

    [Fact]
    public void The_fixture_is_a_readable_package_with_no_cached_values()
    {
        using ZipArchive archive = ZipFile.OpenRead(Path.Combine(RepoPaths.Fixture(FixtureName), "input.xlsx"));

        archive.Entries.Select(static e => e.FullName).ShouldBe(
            [
                "[Content_Types].xml",
                "_rels/.rels",
                "xl/workbook.xml",
                "xl/_rels/workbook.xml.rels",
                "xl/worksheets/sheet1.xml",
            ],
            ignoreOrder: true);

        // No cached <v> anywhere: that is what makes every one of the 25 cells an occurrence.
        ReadSheet(archive).ShouldNotContain("<v>");
    }

    private static IReadOnlyList<ReportLocation> FixtureLocations()
    {
        using ZipArchive archive = ZipFile.OpenRead(Path.Combine(RepoPaths.Fixture(FixtureName), "input.xlsx"));
        string sheet = ReadSheet(archive);

        return
        [
            .. System.Text.RegularExpressions.Regex
                .Matches(sheet, """<c r="(?<ref>[A-Z]+[0-9]+)"><f>""")
                .Select(match => ReportLocation.ForCell("Truncate", match.Groups["ref"].Value)),
        ];
    }

    private static string ReadSheet(ZipArchive archive)
    {
        using Stream stream = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
