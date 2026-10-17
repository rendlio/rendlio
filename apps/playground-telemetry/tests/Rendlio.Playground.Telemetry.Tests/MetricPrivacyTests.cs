using System.Text.Json;

namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>
/// FS-16 §9's hard rule, held against what the recorder would actually publish: "Counts and
/// durations only — NEVER file names, content, hashes, IPs, or emails".
/// </summary>
/// <remarks>
/// <para><b>Driven from a report document, not from method calls with tidy arguments.</b> The path a
/// leak would actually take is <c>report.json</c> → the worker's reader → these labels, and the
/// document below carries exactly the strings FS-09 puts in a report and §9 forbids in a metric:
/// sheet names, a cell reference, a user's file name, an address, a hash. Every one of them is
/// in a field the reader is documented not to read, and this row is what says so out loud.</para>
/// <para>PLAY-30 and SEC-04 are the same rule from the product side.</para>
/// </remarks>
public sealed class MetricPrivacyTests
{
    /// <summary>The strings that must not survive into a metric name, a label name or a value.</summary>
    /// <remarks>
    /// Each is content of a different kind, because they leak through different fields: a workbook
    /// file name, a sheet name, a cell reference, an address, a content hash, and a warning message
    /// that names a chart.
    /// </remarks>
    private static readonly string[] Sentinels =
    [
        "Q3 Revenue Forecast FINAL.xlsx",
        "Payroll 2026",
        "B7",
        "someone@example.invalid",
        "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08",
        "the chart 'Headcount by Region' uses an unsupported axis",
    ];

    /// <summary>
    /// A schema-shaped report whose every optional field carries a sentinel.
    /// </summary>
    private const string HostileReport = """
        {
          "result": { "status": "warnings", "exitCode": 1 },
          "input": { "fileName": "Q3 Revenue Forecast FINAL.xlsx", "sha256": "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08" },
          "pages": { "count": 12 },
          "features": [
            {
              "id": "F-CHT-bar",
              "status": "approximated",
              "count": 3,
              "detail": "Payroll 2026",
              "locations": [ { "sheet": "Payroll 2026", "ref": "B7" } ]
            },
            {
              "id": "F-PARSE-workbook",
              "status": "rendered",
              "count": 1
            }
          ],
          "warnings": [
            {
              "code": "W5001",
              "severity": "warn",
              "message": "the chart 'Headcount by Region' uses an unsupported axis",
              "location": { "sheet": "Payroll 2026", "ref": "B7" }
            }
          ]
        }
        """;

    [Fact]
    public void Given_a_report_full_of_content_When_its_aggregates_are_counted_Then_no_sentinel_reaches_a_metric()
    {
        using var fixture = new MeterFixture();

        Emit(fixture.Meter, HostileReport);
        fixture.Collect();

        fixture.All.ShouldNotBeEmpty("the fixture no longer bites: nothing was recorded at all");

        foreach (RecordedMeasurement measurement in fixture.All)
        {
            foreach (string sentinel in Sentinels)
            {
                measurement.Instrument.ShouldNotContain(sentinel, Case.Insensitive);

                foreach (KeyValuePair<string, string> tag in measurement.Tags)
                {
                    tag.Key.ShouldNotContain(sentinel, Case.Insensitive);
                    tag.Value.ShouldNotContain(sentinel, Case.Insensitive);
                }
            }
        }
    }

    [Fact]
    public void Given_a_report_full_of_content_When_its_aggregates_are_counted_Then_only_ids_and_codes_are_labels()
    {
        // The other direction, and the stronger one: rather than listing what must not appear, this
        // enumerates what did and requires every value to be a constant of this assembly, a
        // registry-shaped id or a W-code. A sentinel nobody thought to add to the list above fails
        // here.
        using var fixture = new MeterFixture();

        Emit(fixture.Meter, HostileReport);
        fixture.Collect();

        string[] known =
        [
            .. UploadOutcomes.All,
            .. UploadRejectionReasons.All,
            .. ConversionStatuses.All,
            .. FeatureStatuses.All,
            .. EngineExitCodes.All,
        ];

        foreach (RecordedMeasurement measurement in fixture.All)
        {
            PlaygroundMetricNames.All.ShouldContain(measurement.Instrument);

            foreach (KeyValuePair<string, string> tag in measurement.Tags)
            {
                bool acceptable =
                    known.Contains(tag.Value, StringComparer.Ordinal)
                    || PlaygroundLabelValues.IsFeatureId(tag.Value)
                    || PlaygroundLabelValues.IsWarningCode(tag.Value);

                acceptable.ShouldBeTrue(
                    $"{measurement.Instrument} published {tag.Key}='{tag.Value}', which is neither an "
                    + "FS-16 §9 constant, a registry id nor a W-code");
            }
        }
    }

    [Fact]
    public void Given_a_feature_id_that_is_content_When_it_is_recorded_Then_it_is_dropped_and_reported()
    {
        // The pattern earning its keep. A CLI bug — or a hostile workbook that reached a report field
        // it should not have — is the only way a sheet name gets this far, and the recorder is the
        // last place that can refuse it.
        var logger = new RecordingLogger();
        using var fixture = new MeterFixture(logger);

        fixture.Meter.ReportFeature("Payroll 2026", FeatureStatuses.Rendered);
        fixture.Meter.ReportFeature("F-PARSE-workbook", "Payroll 2026");
        fixture.Meter.ReportWarning("Payroll 2026");
        fixture.Meter.EmailSent("someone@example.invalid");

        fixture.All.ShouldBeEmpty();

        // One line per metric and reason, and never the value: the value is the one thing here that
        // might be content, so a log that echoed it would move the leak rather than stop it.
        logger.Lines.Count.ShouldBe(4);
        foreach (string line in logger.Lines)
        {
            line.ShouldNotContain("Payroll", Case.Insensitive);
            line.ShouldNotContain("example.invalid", Case.Insensitive);
        }
    }

    [Fact]
    public void Given_the_same_refusal_many_times_When_it_is_logged_Then_it_is_logged_once()
    {
        // A report is an input, and an input can be broken a thousand entries in a row. A line per
        // entry would be a log-flooding primitive reachable from an uploaded file.
        var logger = new RecordingLogger();
        using var fixture = new MeterFixture(logger);

        for (int i = 0; i < 50; i++)
        {
            fixture.Meter.ReportWarning("not-a-code");
        }

        logger.Lines.ShouldHaveSingleItem();
    }

    [Fact]
    public void The_label_patterns_are_the_compat_report_schemas_own()
    {
        // Copied verbatim, and this row is what keeps them copied. If the schema tightens its id
        // vocabulary — a new AREA, a different slug shape — a pattern that quietly disagreed would
        // start dropping legitimate ids and the fidelity board would lose a feature with no failure
        // anywhere.
        string schema = RepoFiles.ReadText(RepoFiles.CompatReportSchema);

        schema.ShouldContain("^F-(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC)-[a-z0-9-]+$");
        schema.ShouldContain("^W[0-9]{4}$");

        using var document = JsonDocument.Parse(File.ReadAllText(
            RepoFiles.Absolute(RepoFiles.CompatReportSchema)));
        JsonElement properties = document.RootElement.GetProperty("properties");

        properties.GetProperty("features").GetProperty("items").GetProperty("properties")
            .GetProperty("status").GetProperty("enum").EnumerateArray()
            .Select(value => value.GetString())
            .ShouldBe([.. FeatureStatuses.All]);
    }

    /// <summary>
    /// Emits the FS-16 §5 step 7 metrics for one report, reading only the fields the worker reads.
    /// </summary>
    /// <remarks>
    /// A local reader rather than a reference to the worker's: this project is shared by three
    /// services and must not depend on any of them. What it has to match is the FIELD SET, and the
    /// case above is written so that reading one field more would fail it.
    /// </remarks>
    private static void Emit(PlaygroundMeter metrics, string report)
    {
        using var document = JsonDocument.Parse(report);
        JsonElement root = document.RootElement;

        metrics.ConversionCompleted(ConversionStatuses.Done);
        metrics.ConversionDuration(TimeSpan.FromSeconds(4));
        metrics.EngineExited(root.GetProperty("result").GetProperty("exitCode").GetInt32());
        metrics.ObserveQueueDepth(2);

        foreach (JsonElement feature in root.GetProperty("features").EnumerateArray())
        {
            metrics.ReportFeature(
                feature.GetProperty("id").GetString(),
                feature.GetProperty("status").GetString());
        }

        foreach (JsonElement warning in root.GetProperty("warnings").EnumerateArray())
        {
            metrics.ReportWarning(warning.GetProperty("code").GetString());
        }
    }
}
