using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rendlio.Report.Tests;

/// <summary>FS-09 §2 — the canonical JSON form: key order, framing, omissions, determinism.</summary>
public sealed class SerializerTests
{
    [Fact]
    public void Top_level_keys_are_written_in_the_declared_order()
    {
        using var document = JsonDocument.Parse(Json());

        document.RootElement.EnumerateObject().Select(static p => p.Name).ShouldBe(
        [
            "schemaVersion", "engine", "input", "options", "mode", "result", "pages",
            "sheets", "features", "fonts", "formulas", "warnings", "timings",
        ]);
    }

    [Fact]
    public void The_canonical_form_is_lf_two_space_indented_and_newline_terminated()
    {
        string json = Json();

        json.ShouldNotContain("\r");
        json.ShouldEndWith("\n");
        json.ShouldContain("\n  \"engine\": {");

        // The engine name comes from the const rather than a literal: this test is about the
        // indentation of a nested member, and pinning the product name here too would make a
        // rename fail a test that says nothing about naming. EngineInfo.Name is guarded against
        // the schema's `const` by the report's own validator tests.
        json.ShouldContain($"\n    \"name\": \"{EngineInfo.Name}\"");
    }

    [Fact]
    public void The_stream_overload_writes_utf8_without_a_bom()
    {
        using var buffer = new MemoryStream();

        CompatibilityReportSerializer.Write(buffer, Report());

        byte[] bytes = buffer.ToArray();
        bytes.Take(3).ShouldNotBe(new byte[] { 0xEF, 0xBB, 0xBF });
        Encoding.UTF8.GetString(bytes).ShouldBe(Json());
    }

    [Fact]
    public void Identical_input_serializes_to_identical_bytes()
    {
        Json().ShouldBe(Json());
    }

    [Fact]
    public void Host_culture_does_not_change_the_output()
    {
        string invariant = WithCulture(CultureInfo.InvariantCulture, Json);
        string german = WithCulture(new CultureInfo("de-DE"), Json);

        // de-DE would render 3.5 as "3,5" if any number went through the current culture.
        german.ShouldBe(invariant);
        german.ShouldContain("\"parseMs\": 41.5");
    }

    // The encoder is as much of the canonical form as the indent and the key order: it decides
    // the bytes for every sheet name, file name and warning message a workbook can produce.
    // Pinned rather than inherited — a framework default that started emitting raw UTF-8 would
    // change every golden report without changing a line of Rendlio.
    [Fact]
    public void The_encoder_escapes_markup_quotes_and_all_non_ascii()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.AddSheet(new SheetEntry("売上 & <b> Ünïcode's", 0, Printed: true));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("Лист1"));

        string json = CompatibilityReportSerializer.ToJson(
            builder.Build(ReportFactory.Envelope(fileName: "Kalkül.xlsx")));

        // Markup and quotes: the playground renders reports (FS-16), so these never go out raw.
        json.ShouldContain(@"""name"": ""\u58F2\u4E0A \u0026 \u003Cb\u003E \u00DCn\u00EFcode\u0027s""");
        // Non-ASCII too — the whole document is ASCII bytes, which is what makes it byte-stable
        // regardless of the host's encoding, and legible only after a JSON decode.
        json.ShouldContain(@"""fileName"": ""Kalk\u00FCl.xlsx""");
        json.ShouldContain(@"""sheet"": ""\u041B\u0438\u0441\u04421""");
        json.ShouldAllBe(static c => c < 128);

        // Escaped, not lost: a decode restores exactly what the workbook said.
        using var document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("sheets")[0].GetProperty("name").GetString()
            .ShouldBe("売上 & <b> Ünïcode's");
    }

    [Fact]
    public void Absent_optional_fields_are_omitted_rather_than_written_null()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_PARSE_Macros, FeatureStatus.Skipped, ReportLocation.ForSheet("Summary"));
        builder.Warn("W1011", WarningSeverity.Info, []);

        string json = CompatibilityReportSerializer.ToJson(builder.Build(ReportFactory.Envelope(fileName: null)));

        json.ShouldNotContain("fileName");
        json.ShouldNotContain("\"detail\"");
        json.ShouldNotContain("\"location\"");
        json.ShouldNotContain("\"ref\": null");
        json.ShouldNotContain("\"objectId\": null");
    }

    [Fact]
    public void A_location_writes_only_its_non_null_components()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForObject(null, "chart2"));

        using var document = JsonDocument.Parse(
            CompatibilityReportSerializer.ToJson(builder.Build(ReportFactory.Envelope())));

        JsonElement location = document.RootElement
            .GetProperty("features")[0].GetProperty("locations")[0];
        location.EnumerateObject().Select(static p => p.Name).ShouldBe(["objectId"]);
    }

    [Fact]
    public void The_options_echo_is_canonicalized_with_ordinal_sorted_keys()
    {
        var options = new JsonObject
        {
            ["zebra"] = 1,
            ["Alpha"] = new JsonObject { ["nested"] = true, ["Nested"] = false },
            ["beta"] = new JsonArray("keep", "this", "order"),
        };

        using var document = JsonDocument.Parse(
            CompatibilityReportSerializer.ToJson(
                ReportFactory.Builder().Build(ReportFactory.Envelope(options: options))));

        JsonElement echoed = document.RootElement.GetProperty("options");
        echoed.EnumerateObject().Select(static p => p.Name).ShouldBe(["Alpha", "beta", "zebra"]);
        echoed.GetProperty("Alpha").EnumerateObject().Select(static p => p.Name).ShouldBe(["Nested", "nested"]);
        echoed.GetProperty("beta").EnumerateArray().Select(static e => e.GetString()).ShouldBe(["keep", "this", "order"]);
    }

    [Fact]
    public void Mutating_the_options_object_after_building_does_not_change_the_report()
    {
        var options = new JsonObject { ["dpi"] = 300 };
        CompatibilityReport report = ReportFactory.Builder().Build(ReportFactory.Envelope(options: options));

        options["dpi"] = 96;

        CompatibilityReportSerializer.ToJson(report).ShouldContain("\"dpi\": 300");
    }

    [Fact]
    public void Enum_values_are_written_as_their_schema_tokens()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));
        builder.AddFontSubstitution(new FontSubstitution("Calibri", "Carlito", FontSubstitutionReason.MetricSubstitute));

        string json = CompatibilityReportSerializer.ToJson(builder.Build(ReportFactory.Envelope(
            ReportMode.Diagnose,
            formulas: new FormulaReport(1, 0, RecalcMode.StrictV1, 3))));

        json.ShouldContain("\"mode\": \"diagnose\"");
        json.ShouldContain("\"status\": \"unsupported-content\"");
        json.ShouldContain("\"reason\": \"metric-substitute\"");
        json.ShouldContain("\"recalcMode\": \"strict-v1\"");
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        using var buffer = new MemoryStream();

        Should.Throw<ArgumentNullException>(() => CompatibilityReportSerializer.ToJson(null!));
        Should.Throw<ArgumentNullException>(() => CompatibilityReportSerializer.Write(null!, Report()));
        Should.Throw<ArgumentNullException>(() => CompatibilityReportSerializer.Write(buffer, null!));
    }

    private static CompatibilityReport Report()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.AddSheet(new SheetEntry("Summary", 0, Printed: true));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForObject("Summary", "chart2"), "not rendered");
        builder.Warn("W5001", WarningSeverity.Warn, ["Aptos Narrow", "Carlito"]);

        return builder.Build(new ReportEnvelope(
            new EngineInfo("0.3.1", "2026-10-01"),
            new InputInfo(ReportFactory.Sha256, 183422, "invoice.xlsx"),
            ReportFactory.Options(),
            ReportMode.Convert,
            7,
            new FormulaReport(1420, 12, RecalcMode.Off, null),
            new Timings(41.5, 118, 96, 262)));
    }

    private static string Json() => CompatibilityReportSerializer.ToJson(Report());

    private static string WithCulture(CultureInfo culture, Func<string> action)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
