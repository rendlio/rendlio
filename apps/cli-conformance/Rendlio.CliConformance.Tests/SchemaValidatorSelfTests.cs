using System.Text.Json;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The non-vacuity proof for <see cref="JsonSchemaValidator"/>. "Every emitted report validates
/// against the schema" is worth exactly as much as the validator's ability to reject one that does
/// not — a validator that passes everything would make every §2 row green while the reports were
/// malformed, and nothing else in this suite would notice.
/// </summary>
/// <remarks>
/// Each case is the report the command really wrote for row T1, with one deliberate mutation. Starting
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

    [Fact]
    public void The_schema_asks_for_no_keyword_the_validator_would_silently_ignore()
    {
        // The failure mode the mutation theory below cannot reach. Every case there breaks a
        // keyword the validator already implements; none of them can notice a keyword it does
        // not. JsonSchemaValidator walks a fixed vocabulary and ignores anything outside it in
        // silence — so the day the engine lane adds `minItems`, `oneOf` or `dependentRequired` to
        // schemas/compat-report.v1.schema.json, that part of the report stops being checked here
        // with every row still green, and CONFORMANCE.md §1 assertion 1 quietly means less than it
        // says. The validator's own remarks ask for this ("Keep the two in step when the schema's
        // vocabulary grows"); until now nothing held anyone to it.
        string[] found = [.. Keywords().Select(static keyword => keyword.Key).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        // Non-vacuity, and specifically of the descent rather than of the read: `$ref` and
        // `maxItems` occur only under features.items.properties.locations, and `minProperties`
        // only inside $defs. A walker that stopped at the envelope would miss all three and this
        // fact would then hold for any vocabulary at all.
        string[] onlyReachableByDescending = ["$ref", "maxItems", "minProperties"];
        foreach (string deep in onlyReachableByDescending)
        {
            found.ShouldContain(
                deep,
                $"The schema walk found no '{deep}', which the committed schema does use — so the "
                + "walk is not reaching the nested subschemas and this comparison proves nothing.");
        }

        string[] ignored =
        [
            .. found.Where(static keyword =>
                !Implemented.Contains(keyword, StringComparer.Ordinal)
                && !Annotations.Contains(keyword, StringComparer.Ordinal)),
        ];

        ignored.ShouldBeEmpty(
            "schemas/compat-report.v1.schema.json uses JSON Schema keywords JsonSchemaValidator "
            + "does not implement, so it ignores them: a report breaking one of them would validate "
            + "here and every CONFORMANCE.md §1 assertion-1 claim about it would be vacuous. "
            + $"Implement the keyword (and a mutation case for it), or — if it constrains nothing "
            + $"this suite needs — add it to {nameof(Annotations)} with a note saying why. The "
            + "schema is the engine lane's file and is consumed verbatim; this suite's job is to "
            + "notice when it grows past the validator copied beside it.");
    }

    [Fact]
    public void The_schema_uses_format_and_additionalProperties_only_in_the_forms_the_validator_acts_on()
    {
        // Two keywords the validator implements by *value* rather than by name, so the fact above
        // cannot see them going out of range:
        //
        //   `format` — only `date` is checked; every other value falls through the `if` and is
        //   ignored. `format: "uri"` would read as enforced and be nothing.
        //
        //   `additionalProperties` — only the literal `false` closes an object. Given a subschema
        //   (`additionalProperties: { "type": "string" }`) the validator both allows the unknown
        //   member AND never applies the subschema to it, which is the exact opposite of the
        //   intent. CONFORMANCE.md §1 assertion 1 names this keyword by hand ("additionalProperties
        //   enforced"), so it is the one least affordable to have silently off.
        foreach ((string keyword, JsonElement value) in Keywords())
        {
            switch (keyword)
            {
                case "format":
                    value.GetString().ShouldBe(
                        "date",
                        "JsonSchemaValidator checks `format: date` and ignores every other format, "
                        + "so any other value in the schema is an annotation this suite would read "
                        + "as a constraint.");
                    break;

                case "additionalProperties":
                    value.ValueKind.ShouldBe(
                        JsonValueKind.False,
                        "JsonSchemaValidator treats anything but the literal `false` as "
                        + "\"additional members allowed\", and never applies a subschema given "
                        + "here. CONFORMANCE.md §1 assertion 1 requires additionalProperties "
                        + "enforced.");
                    break;

                default:
                    break;
            }
        }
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
            { "unknown top-level member", Insert(valid, "\"unknownMember\": \"abc\",") },
            // enum on result.status. Targeted through the checked Replace below, not
            // string.Replace: a mutation that silently matches nothing leaves a VALID document,
            // and the case would then pass or fail for reasons having nothing to do with the
            // keyword it is named after. (Measured: an earlier revision anchored on "\n" and
            // matched nothing, because the writer indents with Environment.NewLine.)
            { "status outside the ladder", Replace(valid, "\"status\": \"success\"", "\"status\": \"nearly-fine\"", 1) },
            // pattern on input.sha256.
            { "sha256 that is not 64 hex", Replace(valid, "\"sha256\": \"", "\"sha256\": \"nothex", 1) },
            // maximum on result.exitCode.
            { "exit code above 5", Replace(valid, "\"exitCode\": 0", "\"exitCode\": 9", 1) },
            // type: integer on pages.count.
            { "page count as a string", Replace(valid, "\"count\": 2", "\"count\": \"3\"", 1) },
            // format: date on engine.releaseDate.
            { "release date that is not a date", Replace(valid, "\"releaseDate\": \"", "\"releaseDate\": \"last ", 1) },
            // pattern on warnings[].code. The list has one entry already: the font that is substituted.
            { "warning code that is not WNNNN", Replace(valid, "\"warnings\": [", "\"warnings\": [{ \"code\": \"OOPS\", \"severity\": \"warn\", \"message\": \"m\" },", 1) },
            // const on engine.name.
            { "engine name that is not Rendlio Sheets", Replace(valid, "\"name\": \"Rendlio Sheets\"", "\"name\": \"Someone Else\"", 1) },
        };

        return data;
    }

    /// <summary>
    /// The keywords <see cref="JsonSchemaValidator"/> actually implements — its own summary list,
    /// as one array so a test can compare against it.
    /// </summary>
    /// <remarks>
    /// <c>format</c> and <c>additionalProperties</c> are here because the validator reads them, and
    /// are pinned by <em>value</em> as well in
    /// <see cref="The_schema_uses_format_and_additionalProperties_only_in_the_forms_the_validator_acts_on"/>:
    /// only <c>format: date</c> and <c>additionalProperties: false</c> do anything.
    /// </remarks>
    private static readonly string[] Implemented =
    [
        "$ref", "type", "required", "properties", "additionalProperties", "items", "enum", "const",
        "pattern", "minimum", "maximum", "maxItems", "minProperties", "format",
    ];

    /// <summary>
    /// Keywords that constrain no instance, so a validator ignoring them ignores nothing. Anything
    /// added here needs a reason: the point of the list it is subtracted from is that silence about
    /// a keyword is indistinguishable from enforcement of it.
    /// </summary>
    /// <remarks>
    /// <c>$defs</c> is an annotation in this sense — it holds subschemas, and what enforces them is
    /// the <c>$ref</c> that reaches one. The walk descends into it all the same, so the keywords
    /// inside a definition are collected whether or not anything references it yet.
    /// </remarks>
    private static readonly string[] Annotations =
    [
        "$schema", "$id", "$comment", "$defs", "title", "description", "default", "examples",
        "deprecated",
    ];

    /// <summary>
    /// Every keyword the committed schema uses, with the value it was given, in document order and
    /// with repeats — one entry per occurrence, because the value matters at each of them.
    /// </summary>
    /// <returns>Keyword name and value, per occurrence.</returns>
    private static List<KeyValuePair<string, JsonElement>> Keywords()
    {
        var found = new List<KeyValuePair<string, JsonElement>>();
        Walk(CompatReport.Schema, found);
        return found;
    }

    /// <summary>
    /// Collects the keywords of one subschema and descends into the subschemas it contains.
    /// </summary>
    /// <remarks>
    /// The descent has to know which members are subschemas and which are instance data, because
    /// the names under <c>properties</c> and <c>$defs</c> are the report's own member names — a
    /// naive recursion would collect <c>sheets</c> and <c>timings</c> as JSON Schema keywords and
    /// report them as unimplemented. The applicator keywords the validator does <em>not</em>
    /// implement (<c>allOf</c>, <c>oneOf</c>, <c>not</c>, …) are descended into anyway: the
    /// keyword itself is already recorded as unimplemented, and descending means the failure names
    /// every keyword underneath it rather than only the outermost one.
    /// </remarks>
    /// <param name="schema">A subschema. Anything that is not an object is a leaf.</param>
    /// <param name="found">The accumulator.</param>
    private static void Walk(JsonElement schema, List<KeyValuePair<string, JsonElement>> found)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonProperty member in schema.EnumerateObject())
        {
            found.Add(new KeyValuePair<string, JsonElement>(member.Name, member.Value));

            switch (member.Name)
            {
                // A map of name to subschema, where the names are the instance's, not ours.
                case "properties":
                case "$defs":
                case "patternProperties":
                    foreach (JsonProperty child in member.Value.EnumerateObject())
                    {
                        Walk(child.Value, found);
                    }

                    break;

                // One subschema. `additionalProperties: false` lands here and returns above.
                case "items":
                case "additionalProperties":
                case "propertyNames":
                case "not":
                case "if":
                case "then":
                case "else":
                case "contains":
                    Walk(member.Value, found);
                    break;

                // A list of subschemas.
                case "allOf":
                case "anyOf":
                case "oneOf":
                case "prefixItems":
                    foreach (JsonElement child in member.Value.EnumerateArray())
                    {
                        Walk(child, found);
                    }

                    break;

                default:
                    break;
            }
        }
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

        run.ExitCode.ShouldBe(0, run.StdErr);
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
