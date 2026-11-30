using System.Reflection;
using System.Text;
using System.Text.Json;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <see cref="RegionalProfileSchema"/>: the shipped schema as the thing that decides what a profile
/// document may say, and the gate that keeps it from quietly deciding less than it states.
/// </summary>
/// <remarks>
/// <para><b>What this file holds that the refusal sweep does not.</b>
/// <see cref="RegionalProfileSchemaRefusalTests"/> generates one row per schema rule and asserts
/// exit 3 for each — the user-visible half. Three things it leaves open are asserted here: that the
/// document being enforced is the committed one rather than a copy, that a keyword nobody
/// implemented is a broken build rather than an unenforced rule, and that a refusal names the field
/// and the rule rather than only the file. The <c>maxLength</c> class the sweep leaves out — because
/// an over-long value can be refused by the composition instead, which would make the row pass for
/// the wrong reason — is asserted here against the validator, where nothing else can answer for it,
/// and once end to end for the exit code.</para>
/// <para><b>Why the gate deserves its own rows.</b> The whole argument for reading the schema rather
/// than restating it is that a rule added there is enforced without an edit. That argument holds
/// only for the vocabulary this validator implements: a schema that grew an <c>enum</c> would
/// otherwise ship a rule the loader silently ignores, which is the defect this type was written
/// against, one level up. The rows below are that argument's teeth, and they are written against a
/// minimal schema of their own rather than against edits to the shipped one — with the control
/// beside them, each row's refusal is attributable to the one keyword it adds.</para>
/// </remarks>
public sealed class RegionalProfileSchemaTests : IDisposable
{
    /// <summary>A cell on every built-in id 0–49, as the other command-level files use.</summary>
    private const string Fixture = "STY/numfmt-builtin-ids";

    /// <summary>The preset every document below starts from — the one the catalogue tests validate.</summary>
    private const string BasePreset = "en-US";

    /// <summary>
    /// The smallest schema this validator enforces in full: the control the gate's rows perturb.
    /// </summary>
    private const string Minimal = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "required": ["name", "lcid"],
          "properties": {
            "name": { "type": "string", "minLength": 1, "maxLength": 64 },
            "lcid": { "type": "integer", "minimum": 0, "maximum": 65535 }
          }
        }
        """;

    /// <summary>
    /// A schema whose patterned field states no length rule — the shape the quoted-value bound
    /// exists for, and the one the shipped document is not.
    /// </summary>
    private const string Unbounded = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "required": ["name"],
          "properties": {
            "name": { "type": "string", "pattern": "^[a-z]+$" }
          }
        }
        """;

    private readonly string _scratch;

    public RegionalProfileSchemaTests()
    {
        _scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-cli-profile-schema-unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);
    }

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    private static string SchemaPath => Path.Combine(
        CliTestPaths.Root,
        RegionalProfileSchema.SourcePath.Replace('/', Path.DirectorySeparatorChar));

    private static string PresetDirectory => Path.Combine(
        CliTestPaths.Root,
        RegionalProfiles.SourceDirectory.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// The schema the CLI enforces is the committed document, byte for byte.
    /// </summary>
    /// <remarks>
    /// The one failure a validator that reads its own rules cannot survive is a second copy. The
    /// project file embeds <c>schemas/regional-profile.v1.schema.json</c> from where it is
    /// committed, so the assertion is equality rather than a spot check — a copy taken under
    /// <c>src/</c> to "keep the build simple" would still parse, still validate, and still be the
    /// wrong contract, while FS-10 §2 and the public page went on naming the committed one.
    /// </remarks>
    [Fact]
    public void The_schema_enforced_at_run_time_is_the_committed_document()
    {
        Assembly self = typeof(RegionalProfiles).Assembly;

        self.GetManifestResourceNames().ShouldContain(RegionalProfileSchema.ResourceName);

        using Stream stream = self.GetManifestResourceStream(RegionalProfileSchema.ResourceName)!;
        byte[] embedded = new byte[stream.Length];
        stream.ReadExactly(embedded);

        embedded.ShouldBe(
            File.ReadAllBytes(SchemaPath),
            "the embedded schema is not the committed one — the project file's EmbeddedResource "
                + "item no longer points at it, or something copied it.");
    }

    /// <summary>
    /// The shipped schema parses under the keyword gate, and into the shape the presets are held to.
    /// </summary>
    /// <remarks>
    /// Reading <see cref="RegionalProfileSchema.Shipped"/> at all is half the assertion: the gate
    /// throws for a keyword, a type or a rule placement it cannot enforce, so a schema this
    /// validator has fallen behind reddens here before any document is read. The counts are the same
    /// eighteen fields the catalogue and the refusal sweep each take from the document
    /// independently — restated against the <em>parsed</em> rules, which is where a keyword the
    /// parser dropped on the floor would show up.
    /// </remarks>
    [Fact]
    public void The_shipped_schema_is_one_this_validator_enforces_in_full()
    {
        RegionalProfileSchema schema = RegionalProfileSchema.Shipped;

        schema.Fields.Count.ShouldBe(18);
        schema.Required.Count.ShouldBe(18);
        schema.Required.ShouldBe([.. schema.Fields.Select(static field => field.Name)]);

        schema.Fields.Count(static field => field.IsText).ShouldBe(14);
        schema.Fields.Count(static field => field.MinLength is not null).ShouldBe(11);
        schema.Fields.Count(static field => field.MaxLength is not null).ShouldBe(14);
        schema.Fields.Count(static field => field.Pattern is not null).ShouldBe(1);
        schema.Fields.Count(static field => field.Minimum is not null && field.Maximum is not null).ShouldBe(4);
    }

    /// <summary>
    /// Every shipped preset goes through the validator, so the catalogue cannot hold a document the
    /// schema rejects.
    /// </summary>
    /// <remarks>
    /// A statement about the loader rather than about the files: the presets are read through
    /// <see cref="RegionalProfiles.TryParse"/>, which now validates, and
    /// <c>RegionalProfileCatalogueTests</c> walks the committed documents with its own reading of
    /// the schema as the second opinion. A preset that broke a rule would reach neither of them — it
    /// throws out of the embedded read as a broken build, which is the treatment a file this
    /// repository ships deserves and a user's file does not.
    /// </remarks>
    [Fact]
    public void The_embedded_presets_are_parsed_through_the_validator()
    {
        RegionalProfiles.Presets.Count.ShouldBe(13);

        foreach (string name in RegionalProfiles.PresetNames)
        {
            RegionalProfileSchema.Shipped
                .TryValidate(Document(name, field: null, json: null), name, out string? why)
                .ShouldBeTrue(why);
        }
    }

    /// <summary>
    /// The control the gate's rows perturb: a schema stating only what this validator implements is
    /// accepted, and enforces what it states.
    /// </summary>
    /// <remarks>
    /// Without it every row below could throw for a reason that has nothing to do with the keyword
    /// it adds — a stray comma, a rule the parser never reached — and the theory would be green
    /// while the gate was a comment.
    /// </remarks>
    [Fact]
    public void The_minimal_schema_the_gate_rows_start_from_is_accepted()
    {
        var schema = RegionalProfileSchema.Parse(Encoding.UTF8.GetBytes(Minimal));

        schema.Fields.Count.ShouldBe(2);
        schema.Required.ShouldBe(["name", "lcid"]);

        using var accepted = JsonDocument.Parse("""{ "name": "x", "lcid": 1033 }""");
        schema.TryValidate(accepted.RootElement, "probe.json", out string? why).ShouldBeTrue(why);

        using var refused = JsonDocument.Parse("""{ "name": "", "lcid": 1033 }""");
        schema.TryValidate(refused.RootElement, "probe.json", out _).ShouldBeFalse();
    }

    /// <summary>
    /// One row per way a schema can state a rule this validator would not enforce.
    /// </summary>
    /// <remarks>
    /// Each is <see cref="Minimal"/> with one edit, and each edit is the smallest thing that would
    /// leave a rule unchecked if it were accepted: a keyword at the root or on a field that nothing
    /// reads, a type nothing implements, a length rule on an integer, an open document, and a
    /// <c>required</c> naming a field the closed schema does not declare — which no document could
    /// satisfy at all. The <c>pattern</c> row is the one that would leave a rule <em>differently</em>
    /// checked rather than unchecked: <c>\d</c> is a class ECMA-262 and .NET do not agree on, so
    /// enforcing it as written would hold a document to a rule the schema does not state.
    /// <see cref="EcmaPatternTests"/> carries which constructs those are; this row is that
    /// refusal's route to a broken build.
    /// </remarks>
    public static TheoryData<string, string, string> Unenforceable()
    {
        var rows = new TheoryData<string, string, string>
        {
            {
                "a keyword at the root",
                Minimal.Replace("\"type\": \"object\",", "\"$defs\": {},\n  \"type\": \"object\",", StringComparison.Ordinal),
                "$defs"
            },
            {
                "a keyword on a field",
                Minimal.Replace("\"name\": { \"type\": \"string\"", "\"name\": { \"enum\": [\"x\"], \"type\": \"string\"", StringComparison.Ordinal),
                "enum"
            },
            {
                "a type nothing implements",
                Minimal.Replace("\"lcid\": { \"type\": \"integer\"", "\"lcid\": { \"type\": \"number\"", StringComparison.Ordinal),
                "number"
            },
            {
                "a length rule on an integer",
                Minimal.Replace("\"lcid\": { \"type\": \"integer\",", "\"lcid\": { \"type\": \"integer\", \"minLength\": 1,", StringComparison.Ordinal),
                "minLength"
            },
            {
                "a bound on a string",
                Minimal.Replace("\"name\": { \"type\": \"string\",", "\"name\": { \"type\": \"string\", \"minimum\": 1,", StringComparison.Ordinal),
                "minimum"
            },
            {
                "a pattern stating a construct the declared dialect and .NET read differently",
                Minimal.Replace(
                    "\"name\": { \"type\": \"string\",",
                    "\"name\": { \"type\": \"string\", \"pattern\": \"^\\\\d+$\",",
                    StringComparison.Ordinal),
                "\\d"
            },
            {
                "an open document",
                Minimal.Replace("\"additionalProperties\": false", "\"additionalProperties\": true", StringComparison.Ordinal),
                "additionalProperties"
            },
            {
                "a required field the schema does not declare",
                Minimal.Replace("\"required\": [\"name\", \"lcid\"]", "\"required\": [\"name\", \"lcid\", \"sCurrency\"]", StringComparison.Ordinal),
                "sCurrency"
            },
            {
                "a document that is not a schema",
                "[]",
                "not a JSON object"
            },
        };

        return rows;
    }

    [Theory]
    [MemberData(nameof(Unenforceable))]
    public void A_schema_this_validator_cannot_enforce_in_full_is_a_broken_build(
        string label,
        string schema,
        string named)
    {
        // The edit has to have landed, or the row asserts nothing about the gate: an anchor that
        // moved would hand Parse the control, which passes.
        schema.ShouldNotBe(Minimal, $"{label}: the text this row edits has moved.");

        InvalidOperationException refused = Should.Throw<InvalidOperationException>(
            () => RegionalProfileSchema.Parse(Encoding.UTF8.GetBytes(schema)),
            $"{label} leaves a rule in the schema that nothing checks — the defect "
                + "RegionalProfileSchema exists to make impossible, one level up.");

        refused.Message.ShouldContain(named);
        refused.Message.ShouldContain(RegionalProfileSchema.SourcePath);
    }

    /// <summary>
    /// Every rule class refuses, and the refusal names the field and the rule that rejected it.
    /// </summary>
    /// <remarks>
    /// <para>FS-10 §2 asks for exit 3 "naming the value"; the refusals this branch already ships
    /// name the <em>field</em> as well, which is what a user needs to fix a file of eighteen of
    /// them. The rows below are that message contract, one per rule class the schema states —
    /// including <c>maxLength</c>, which is the one class no other file asserts at all.</para>
    /// <para>Taken against the validator rather than through a run because a message is not an exit
    /// code: the sweep next door proves the exit code for every rule the schema states, and driving
    /// the converter once per row here would assert the same thing far more slowly.</para>
    /// </remarks>
    [Theory]
    [InlineData("shortDate", "\"\"", "shortDate", "minLength")]
    [InlineData("name", "\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"", "name", "maxLength")]
    [InlineData("name", "\"a@b\"", "name", "pattern")]
    [InlineData("lcid", "-1", "lcid", "minimum")]
    [InlineData("lcid", "65536", "lcid", "maximum")]
    [InlineData("lcid", "\"1033\"", "lcid", "an integer")]
    [InlineData("shortDate", "14", "shortDate", "a string")]
    [InlineData("sCurrency", "\"ZZZ\"", "sCurrency", "does not declare")]
    public void A_broken_rule_is_named_with_the_field_that_broke_it(
        string field,
        string json,
        string named,
        string rule)
    {
        RegionalProfileSchema.Shipped
            .TryValidate(Document(BasePreset, field, json), "probe.json", out string? why)
            .ShouldBeFalse($"'{field}': {json} breaks the schema's {rule} rule.");

        why.ShouldNotBeNull();
        why.ShouldContain("probe.json");
        why.ShouldContain(named);
        why.ShouldContain(rule);
        why.ShouldContain(RegionalProfileSchema.SourcePath);
    }

    /// <summary>
    /// A field the schema requires and the document omits is refused by name.
    /// </summary>
    /// <remarks>
    /// The one rule class the theory above cannot express as a replacement — the row is a field
    /// taken out rather than changed. It is also the one violation the loader caught before this
    /// type existed, with the field-by-field read <see cref="RegionalProfiles.TryParse"/> gave up
    /// when the schema took the job over, so the row is here to show the handover lost nothing.
    /// </remarks>
    [Fact]
    public void A_required_field_the_document_omits_is_refused_by_name()
    {
        RegionalProfileSchema.Shipped
            .TryValidate(Document(BasePreset, "currencySymbol", json: null), "probe.json", out string? why)
            .ShouldBeFalse();

        why.ShouldNotBeNull();
        why.ShouldContain("currencySymbol");
        why.ShouldContain("requires it");
    }

    /// <summary>
    /// The <c>maxLength</c> class reaches the exit code, once, end to end.
    /// </summary>
    /// <remarks>
    /// The sweep next door leaves this class out on purpose — an over-long value for a field that
    /// reaches <c>BuiltInFormatCodes.Compose</c> could be refused by the composition instead, and a
    /// row that passes for the wrong reason is worse than an absent one. <c>name</c> is the field
    /// that closes the hole: it composes nothing, so nothing but the length rule can refuse it, and
    /// the run below is exit 3 for exactly one reason.
    /// </remarks>
    [Fact]
    public void An_over_long_value_is_exit_3_like_every_other_broken_rule()
    {
        string path = Path.Combine(_scratch, "over-long.json");
        File.WriteAllText(path, Text(BasePreset, "name", "\"" + new string('x', 65) + "\""));

        string input = Path.Combine(_scratch, "input.xlsx");
        File.Copy(CliTestPaths.FixtureInput(Fixture), input, overwrite: true);

        var run = CliRun.Of(
            "sheets",
            "convert",
            input,
            "-o",
            Path.Combine(_scratch, "over-long.pdf"),
            CliGrammar.RegionalProfileOption,
            path);

        run.ExitCode.ShouldBe(
            ReportStatus.InvalidInput.ToExitCode(),
            "a name 65 characters long breaks the schema's maxLength of 64, and FS-10 §2 makes a "
                + "malformed profile file exit 3 rather than a value the run composes from.");
        run.Diagnostics.ShouldContain(CliGrammar.RegionalProfileOption);
        run.Diagnostics.ShouldContain("maxLength");
    }

    /// <summary>
    /// One row per way a quoted value can overrun the bound the message keeps it inside.
    /// </summary>
    /// <remarks>
    /// Both are unreachable under the shipped schema and that is the point: <c>name</c> is its only
    /// patterned field, its <c>maxLength</c> is the same 64, and the length rules run first, so the
    /// bound exists for <see cref="Unbounded"/> — "the schema this validator may be handed rather
    /// than the one it ships with", where a <c>pattern</c> stands beside no length rule at all and
    /// the value comes from a user's file. The second row is where the arithmetic is subtle: a
    /// value whose 64th character opens a surrogate pair is cut before it, so a message cannot
    /// carry half of one.
    /// </remarks>
    public static TheoryData<string, string, string> Truncations()
    {
        string pair = char.ConvertFromUtf32(0x1F600);

        return new TheoryData<string, string, string>
        {
            { "a value past the bound", new string('A', 70), new string('A', 64) + "…" },
            { "a value whose 64th character opens a surrogate pair", new string('a', 63) + pair, new string('a', 63) + "…" },
        };
    }

    [Theory]
    [MemberData(nameof(Truncations))]
    public void A_quoted_value_is_bounded_and_never_split_through_a_surrogate_pair(
        string label,
        string value,
        string quoted)
    {
        var schema = RegionalProfileSchema.Parse(Encoding.UTF8.GetBytes(Unbounded));

        using var document = JsonDocument.Parse($$"""{ "name": {{JsonSerializer.Serialize(value)}} }""");

        schema.TryValidate(document.RootElement, "probe.json", out string? why)
            .ShouldBeFalse($"{label}: the value is not what the pattern admits.");

        why.ShouldNotBeNull();
        why.ShouldContain("'" + quoted + "'");
        why.ShouldNotContain(value);
    }

    /// <summary>
    /// A preset's document with one field replaced, added or removed.
    /// </summary>
    /// <param name="preset">The preset to start from — a document the schema accepts.</param>
    /// <param name="field">The field to change, or <see langword="null"/> for the preset unchanged.</param>
    /// <param name="json">The replacement as a JSON fragment, or <see langword="null"/> to drop it.</param>
    /// <returns>The document's root, detached from the reader that produced it.</returns>
    private static JsonElement Document(string preset, string? field, string? json)
    {
        using var document = JsonDocument.Parse(Text(preset, field, json));
        return document.RootElement.Clone();
    }

    private static string Text(string preset, string? field, string? json)
    {
        using var document = JsonDocument.Parse(
            File.ReadAllBytes(Path.Combine(PresetDirectory, preset + ".json")));

        var body = new List<string>();
        bool found = false;

        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            bool target = field is not null
                && string.Equals(property.Name, field, StringComparison.Ordinal);
            found |= target;

            if (target && json is null)
            {
                continue;
            }

            body.Add($"  {JsonSerializer.Serialize(property.Name)}: "
                + (target ? json : property.Value.GetRawText()));
        }

        // A field the schema does not declare has nothing to replace, so it is appended — and a
        // field name a row got wrong would otherwise be written as a silent no-op row.
        if (field is not null && !found)
        {
            json.ShouldNotBeNull($"'{field}' is not in the {preset} preset, so there is nothing to drop.");
            body.Add($"  {JsonSerializer.Serialize(field)}: {json}");
        }

        return "{\n" + string.Join(",\n", body) + "\n}\n";
    }
}
