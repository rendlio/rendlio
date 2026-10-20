using System.Text.Json;

namespace Rendlio.Report.Tests;

/// <summary>
/// Proves <see cref="JsonSchemaValidator"/> actually rejects things. Without this, a
/// validator that returned no errors for every document would make every conformance test
/// pass vacuously — the exact failure mode a hand-written validator invites.
/// </summary>
public sealed class ValidatorSelfTests
{
    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

    [Theory]
    [InlineData("""{}""", "missing required property 'schemaVersion'")]
    [InlineData("""{"schemaVersion": "2.0"}""", "does not match pattern")]
    [InlineData("""{"schemaVersion": 1}""", "expected type string")]
    [InlineData("""{"engine": {"name": "NotRendlio", "version": "1", "releaseDate": "2026-01-01"}}""", "is not the const")]
    [InlineData("""{"engine": {"name": "Rendlio Sheets", "version": "1", "releaseDate": "yesterday"}}""", "is not a yyyy-MM-dd date")]
    [InlineData("""{"engine": {"name": "Rendlio Sheets", "version": "1", "releaseDate": "2026-01-01", "extra": 1}}""", "is not allowed")]
    [InlineData("""{"mode": "inspect"}""", "is not one of the enum values")]
    [InlineData("""{"result": {"status": "success", "exitCode": 9}}""", "is above the maximum")]
    [InlineData("""{"pages": {"count": -1}}""", "is below the minimum")]
    [InlineData("""{"input": {"sha256": "nope", "sizeBytes": 1}}""", "does not match pattern")]
    [InlineData("""{"input": {"sha256": "nope", "sizeBytes": 1.5}}""", "expected type integer")]
    public void A_malformed_document_is_reported(string json, string expectedFragment)
    {
        using var document = JsonDocument.Parse(json);

        IReadOnlyList<string> errors = JsonSchemaValidator.Validate(Schema.RootElement, document.RootElement);

        errors.ShouldContain(error => error.Contains(expectedFragment, StringComparison.Ordinal));
    }

    [Fact]
    public void Too_many_locations_are_reported()
    {
        string locations = string.Join(",", Enumerable.Repeat("""{"sheet":"S"}""", 21));
        using var document = JsonDocument.Parse(
            $$"""{"features": [{"id": "F-CHT-stacked", "status": "unsupported", "count": 1, "locations": [{{locations}}]}]}""");

        JsonSchemaValidator.Validate(Schema.RootElement, document.RootElement)
            .ShouldContain(error => error.Contains("more than the allowed 20", StringComparison.Ordinal));
    }

    [Fact]
    public void An_empty_location_is_reported()
    {
        using var document = JsonDocument.Parse(
            """{"features": [{"id": "F-CHT-stacked", "status": "unsupported", "count": 1, "locations": [{}]}]}""");

        JsonSchemaValidator.Validate(Schema.RootElement, document.RootElement)
            .ShouldContain(error => error.Contains("fewer than the required 1", StringComparison.Ordinal));
    }

    [Fact]
    public void A_nullable_field_accepts_both_shapes()
    {
        foreach (string closureSize in new[] { "null", "12" })
        {
            using var document = JsonDocument.Parse(
                $$$"""{"formulas": {"cellsTotal": 1, "cachedMissing": 0, "recalcMode": "off", "closureSize": {{{closureSize}}}}}""");

            JsonSchemaValidator.Validate(Schema.RootElement, document.RootElement)
                .ShouldNotContain(error => error.StartsWith("$.formulas", StringComparison.Ordinal));
        }
    }
}
