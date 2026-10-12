using System.Text.Json;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The non-vacuity proof for <see cref="JsonSchemaValidator"/>. "Every emitted report validates
/// against the schema" is worth exactly as much as the validator's ability to reject one that does
/// not — a validator that passes everything would make all seventeen rows green while the reports
/// were malformed, and nothing else in this suite would notice.
/// </summary>
/// <remarks>
/// Each case is the report the stub really wrote for row T1, with one deliberate mutation. Starting
/// from a genuine document rather than a hand-written one is the point: it proves the mutation is
/// what fails, not some other difference between a synthetic sample and a real report.
/// </remarks>
[Trait("Row", "selftest")]
public sealed class SchemaValidatorSelfTests
{
    [Fact]
    public void The_schema_is_the_committed_draft_2020_12_document()
    {
        // If the file moved or was replaced, every "validates against the schema" claim in this
        // suite would be validating against something else.
        File.Exists(RepoPaths.ReportSchema).ShouldBeTrue(RepoPaths.ReportSchema);

        JsonElement schema = CompatReport.Schema;
        schema.GetProperty("$schema").GetString()
            .ShouldBe("https://json-schema.org/draft/2020-12/schema");
        schema.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse(
            "additionalProperties is enforced (CONFORMANCE.md §1 assertion 1).");
    }

    [Fact]
    public void The_FS09_ladder_covers_exactly_the_statuses_the_schema_enumerates()
    {
        // Fs09Ladder is the table standing assertion 2 looks up, and it is hand-transcribed from
        // FS-09 §4's pseudocode. A status the schema allows but the ladder does not know would make
        // every report carrying it fail assertion 2 for the wrong reason; one the ladder knows but
        // the schema forbids would be a row that can never pass. The schema is the artefact both
        // lanes share, so it is the side to check against.
        string[] schemaStatuses =
            [.. CompatReport.Schema
                .GetProperty("properties").GetProperty("result")
                .GetProperty("properties").GetProperty("status")
                .GetProperty("enum")
                .EnumerateArray()
                .Select(static status => status.GetString()!)
                .Order(StringComparer.Ordinal)];

        Fs09Ladder.StatusByCode.Values.Order(StringComparer.Ordinal).ShouldBe(schemaStatuses);

        // And the codes are the FS-10 §4 table's, contiguous from 0.
        Fs09Ladder.StatusByCode.Keys.Order().ShouldBe([0, 1, 2, 3, 4, 5]);
    }

    [Fact]
    public void A_report_the_binary_under_test_really_wrote_validates()
    {
        JsonSchemaValidator.Validate(CompatReport.Schema, RealReport().Root).ShouldBeEmpty();
    }

    [Theory]
    // DisableDiscoveryEnumeration for the reason spelled out on the same attribute in
    // StandingAssertionsSelfTests: this factory drives a real C1 convert, and a [MemberData]
    // factory runs at discovery, before --filter — so a leg that excludes `Row=selftest` would
    // convert anyway and swallow the failure when it could not.
    [MemberData(nameof(BrokenReports), DisableDiscoveryEnumeration = true)]
    public void A_deliberately_broken_report_fails_validation(string mutation, string json)
    {
        IReadOnlyList<string> errors =
            JsonSchemaValidator.Validate(CompatReport.Schema, CompatReport.Parse(json).Root);

        errors.ShouldNotBeEmpty(
            $"The validator accepted a report whose '{mutation}' is invalid, so it cannot be "
            + "evidence that the valid ones are valid.");
    }

    /// <summary>One mutation per schema keyword the report actually depends on.</summary>
    /// <returns>Mutation name and mutated document.</returns>
    public static TheoryData<string, string> BrokenReports()
    {
        string valid = RealReport().Json;
        var data = new TheoryData<string, string>
        {
            // required: drop a mandatory envelope member.
            { "missing warnings[]", Without(valid, "warnings") },
            // additionalProperties: false — an unknown member is a schema break, which is what
            // stops a service quietly extending the family envelope (FS-09 §2.1).
            { "unknown top-level member", Insert(valid, "\"playgroundJobId\": \"abc\",") },
            // enum on result.status. Targeted through the checked Replace below, not
            // string.Replace: a mutation that silently matches nothing leaves a VALID document,
            // and the case would then pass or fail for reasons having nothing to do with the
            // keyword it is named after. (Measured: an earlier revision anchored on "\n" and
            // matched nothing, because the writer indents with Environment.NewLine.)
            { "status outside the ladder", Replace(valid, "\"status\": \"warnings\"", "\"status\": \"nearly-fine\"", 1) },
            // pattern on input.sha256.
            { "sha256 that is not 64 hex", Replace(valid, "\"sha256\": \"", "\"sha256\": \"nothex", 1) },
            // maximum on result.exitCode.
            { "exit code above 5", Replace(valid, "\"exitCode\": 1", "\"exitCode\": 9", 1) },
            // type: integer on pages.count.
            { "page count as a string", Replace(valid, "\"count\": 3", "\"count\": \"3\"", 1) },
            // format: date on engine.releaseDate.
            { "release date that is not a date", Replace(valid, "\"releaseDate\": \"2026-10-07\"", "\"releaseDate\": \"last Tuesday\"", 1) },
            // pattern on warnings[].code.
            { "warning code that is not WNNNN", Replace(valid, "\"W9001\"", "\"OOPS\"", 1) },
            // const on engine.name.
            { "engine name that is not Rendlio", Replace(valid, "\"name\": \"Rendlio\"", "\"name\": \"Someone Else\"", 1) },
        };

        return data;
    }

    /// <summary>
    /// A real T1 report, produced by the binary under test. Cached per run: nine mutation cases
    /// would otherwise be nine identical conversions.
    /// </summary>
    private static readonly Lazy<CompatReport> LazyRealReport = new(static () =>
    {
        using var scratch = ScratchDirectory.ForRow("selftest");
        string reportPath = scratch.File("report.json");
        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), scratch.File("out.pdf"), reportPath));

        run.ExitCode.ShouldBe(1, run.StdErr);
        return CompatReport.Parse(File.ReadAllText(reportPath));
    });

    private static CompatReport RealReport() => LazyRealReport.Value;

    /// <summary>Removes a top-level member and its value from the document text.</summary>
    private static string Without(string json, string member)
    {
        using var document = JsonDocument.Parse(json);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (!string.Equals(property.Name, member, StringComparison.Ordinal))
                {
                    property.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Inserts a raw member line straight after the opening brace.</summary>
    private static string Insert(string json, string memberLine) =>
        json.Insert(json.IndexOf('{') + 1, $"\n  {memberLine}");

    private static string Replace(string json, string find, string replacement, int occurrences)
    {
        int at = json.IndexOf(find, StringComparison.Ordinal);
        at.ShouldBeGreaterThan(
            -1,
            $"The real report does not contain '{find}', so this mutation would be a no-op and the "
            + "case would prove nothing.");

        for (int done = 0; done < occurrences && at >= 0; done++)
        {
            json = string.Concat(json.AsSpan(0, at), replacement, json.AsSpan(at + find.Length));
            at = json.IndexOf(find, at + replacement.Length, StringComparison.Ordinal);
        }

        return json;
    }
}
