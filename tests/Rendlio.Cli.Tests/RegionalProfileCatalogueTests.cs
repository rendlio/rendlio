using System.Text.Json;
using Rendlio.NumberFormats;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The shipped preset catalogue: what is committed under <c>spec/regional-profiles/</c>, what is
/// embedded in this assembly, and whether the two agree with
/// <c>schemas/regional-profile.v1.schema.json</c>.
/// </summary>
/// <remarks>
/// <para><b>Three things can drift here and each has an assertion.</b> A file can be added to the
/// directory and not embedded (the csproj's glob is a build input, not a contract); a file can
/// carry a field the schema does not admit, or miss one it requires; and a preset's <c>name</c> can
/// stop matching its file stem, which would make <c>--regional-profile de-CH</c> resolve something
/// called something else and echo it under that other name.</para>
/// <para><b>The schema is read rather than restated.</b> Every property name, type and
/// <c>required</c> entry below comes out of the schema document, so a field added to the schema and
/// not to the presets reddens, and so does the reverse. That is a real validation of the contract
/// without a JSON-Schema package: the vocabulary these documents use is <c>type</c>,
/// <c>required</c>, <c>additionalProperties: false</c> and the numeric bounds, and all four are
/// checked.</para>
/// </remarks>
public sealed class RegionalProfileCatalogueTests
{
    private static string Directory => Path.Combine(
        CliTestPaths.Root,
        RegionalProfiles.SourceDirectory.Replace('/', Path.DirectorySeparatorChar));

    private static string SchemaPath => Path.Combine(
        CliTestPaths.Root,
        "schemas",
        "regional-profile.v1.schema.json");

    public static TheoryData<string> Presets()
    {
        var names = new TheoryData<string>();
        foreach (string name in RegionalProfiles.PresetNames)
        {
            names.Add(name);
        }

        return names;
    }

    /// <summary>
    /// FS-02 §16.4's shipped set, spelled out — thirteen presets, twelve locales and the operator's
    /// own machine.
    /// </summary>
    /// <remarks>
    /// An exact list rather than a count: a preset silently disappearing from the embed glob is the
    /// failure this is written against, and a count would still pass if one arrived as another
    /// left.
    /// </remarks>
    [Fact]
    public void The_shipped_presets_are_the_set_the_readme_names()
    {
        RegionalProfiles.PresetNames.ShouldBe(
            [
                "de-CH", "de-DE", "en-GB", "en-US", "en-US-dash", "es-ES", "fr-CH",
                "fr-FR", "it-IT", "ja-JP", "nl-NL", "ro-RO", "zh-CN",
            ]);
    }

    /// <summary>
    /// Every committed file is embedded and every embedded preset is a committed file.
    /// </summary>
    [Fact]
    public void The_committed_directory_and_the_embedded_catalogue_are_the_same_set()
    {
        IReadOnlyList<string> committed =
        [
            .. System.IO.Directory.EnumerateFiles(Directory, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Select(static stem => stem!)
                .Order(StringComparer.Ordinal),
        ];

        committed.ShouldNotBeEmpty();
        RegionalProfiles.PresetNames.ShouldBe(committed);
    }

    /// <summary>
    /// A preset's <c>name</c> is its file stem, which is what <c>--regional-profile</c> resolves by
    /// and what FS-10 §7.1's echo carries.
    /// </summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void A_presets_name_is_its_file_stem(string name)
    {
        File.Exists(Path.Combine(Directory, name + ".json")).ShouldBeTrue(name);
        RegionalProfiles.Presets[name].Name.ShouldBe(name);
    }

    /// <summary>
    /// Every committed preset satisfies <c>schemas/regional-profile.v1.schema.json</c>.
    /// </summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void A_preset_validates_against_its_schema(string name)
    {
        using var schema = JsonDocument.Parse(File.ReadAllBytes(SchemaPath));
        using var preset = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Directory, name + ".json")));

        JsonElement properties = schema.RootElement.GetProperty("properties");
        string[] required =
        [
            .. schema.RootElement.GetProperty("required").EnumerateArray()
                .Select(static entry => entry.GetString()!),
        ];

        // Read before it is used for anything: a schema this parser found no properties in would
        // make every check below vacuous.
        required.Length.ShouldBe(18);
        properties.EnumerateObject().Count().ShouldBe(required.Length);
        schema.RootElement.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();

        JsonElement document = preset.RootElement;

        // `additionalProperties: false`, both ways round.
        document.EnumerateObject().Select(static field => field.Name).Order(StringComparer.Ordinal)
            .ShouldBe(required.Order(StringComparer.Ordinal), $"{name} field set");

        foreach (string field in required)
        {
            JsonElement rule = properties.GetProperty(field);
            JsonElement value = document.GetProperty(field);

            switch (rule.GetProperty("type").GetString())
            {
                case "string":
                    value.ValueKind.ShouldBe(JsonValueKind.String, $"{name}.{field}");
                    Length(value.GetString()!, rule, $"{name}.{field}");
                    break;

                case "integer":
                    value.TryGetInt32(out int number).ShouldBeTrue($"{name}.{field}");
                    number.ShouldBeGreaterThanOrEqualTo(rule.GetProperty("minimum").GetInt32(), $"{name}.{field}");
                    number.ShouldBeLessThanOrEqualTo(rule.GetProperty("maximum").GetInt32(), $"{name}.{field}");
                    break;

                default:
                    throw new InvalidOperationException($"{field}: the schema uses a type this check does not know.");
            }
        }
    }

    /// <summary>
    /// Every preset composes — so a shipped preset can never be the thing that refuses a run.
    /// </summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void Every_preset_composes_the_ten_ids_section_16_4_answers(string name)
    {
        BuiltInFormatCodes.Compose(RegionalProfiles.Presets[name]).Codes.Keys.Order()
            .ShouldBe([5, 6, 7, 8, 14, 20, 21, 22, 42, 44]);
    }

    /// <summary>
    /// The <c>en-US</c> preset reproduces FS-02 §16's own rows for nine of the ten, and differs on
    /// id 22 in exactly the way the probe measured.
    /// </summary>
    /// <remarks>
    /// <para>This is the falsifiable cross-check between the two halves of §16. §16's strings are a
    /// stock-<c>en-US</c> reading (§16.1), so composing from a stock <c>en-US</c> machine must land
    /// back on them — for the currency ids because <c>$</c> is what they carry, and for 14, 20 and
    /// 21 because <c>M/d/yyyy</c>, <c>h:mm tt</c> and <c>h:mm:ss tt</c> are what a stock machine
    /// states. A composition rule that had drifted would show up here without any probe data in
    /// the file at all.</para>
    /// <para>Id <b>22</b> is the exception and §16.4 says why: §16 pins ECMA-376's
    /// <c>m/d/yy h:mm</c>, and the probe read the short date's own year width — four digits on a
    /// machine whose short date carried four. The disagreement is the measurement, so it is
    /// asserted rather than excused.</para>
    /// </remarks>
    [Fact]
    public void The_en_US_preset_lands_back_on_section_16_s_rows_except_where_the_probe_disagrees()
    {
        IReadOnlyDictionary<int, string> composed =
            BuiltInFormatCodes.Compose(RegionalProfiles.Presets["en-US"]).Codes;

        foreach (int id in (int[])[5, 6, 7, 8, 14, 20, 21, 42, 44])
        {
            composed[id].ShouldBe(BuiltInFormatCodes.Pinned[id], $"id {id}");
        }

        composed[22].ShouldBe("m/d/yyyy h:mm");
        BuiltInFormatCodes.Pinned[22].ShouldBe("m/d/yy h:mm");
    }

    private static void Length(string value, JsonElement rule, string what)
    {
        if (rule.TryGetProperty("minLength", out JsonElement min))
        {
            value.Length.ShouldBeGreaterThanOrEqualTo(min.GetInt32(), what);
        }

        if (rule.TryGetProperty("maxLength", out JsonElement max))
        {
            value.Length.ShouldBeLessThanOrEqualTo(max.GetInt32(), what);
        }
    }
}
