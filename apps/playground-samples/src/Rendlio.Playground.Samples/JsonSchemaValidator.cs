using System.Globalization;
using System.Text.Json;

namespace Rendlio.Playground.Samples;

/// <summary>
/// A validator for exactly the JSON Schema vocabulary that
/// <c>schemas/compat-report.v1.schema.json</c> uses: <c>type</c> (including nullable unions),
/// <c>required</c>, <c>properties</c>, <c>additionalProperties: false</c>, <c>items</c>,
/// <c>enum</c>, <c>const</c>, <c>pattern</c>, <c>minimum</c>, <c>maximum</c>,
/// <c>maxItems</c>, <c>minProperties</c>, <c>format: date</c> and <c>$ref</c> into
/// <c>$defs</c>.
/// </summary>
/// <remarks>
/// <para><b>A copy, deliberately, and the third one in the tree.</b> The engine's own
/// <c>tests/Rendlio.Report.Tests/JsonSchemaValidator.cs</c> is the original;
/// <c>apps/cli-conformance/Rendlio.CliConformance.Tests/JsonSchemaValidator.cs</c> copied it for
/// the reason its header gives — a ProjectReference from this lane into the engine test tree would
/// couple the apps solution to the engine solution ([B2-OPEN-6]) — and this file copies THAT one,
/// because a release tool may not reference a test project either.</para>
/// <para><b>Why the tool validates at all, rather than leaving it to a suite.</b> The reports this
/// validates are produced from THIS lane's fixtures, which the conformance suite never converts. A
/// gallery is published to a public-read container; a report that did not conform would be served
/// to every visitor until somebody noticed. So it is a gate on the generator, and a failing
/// document stops the release rather than reaching the artifact.</para>
/// <para>The copy is held to the original by <c>SourceParityTests</c> in this lane's suite, which
/// strips the documentation comments and compares what is left. Keep all three in step when the
/// schema's vocabulary grows.</para>
/// Deliberately in-repo rather than a package: the dependency policy (FS-00 §5) makes every
/// new package an ADR, and a full JSON Schema implementation would be a large dependency for
/// one schema whose vocabulary fits on a screen.
/// </remarks>
internal static class JsonSchemaValidator
{
    /// <summary>Validates a document against a schema.</summary>
    /// <param name="schema">The schema root.</param>
    /// <param name="instance">The document to validate.</param>
    /// <returns>One message per violation; empty when the document conforms.</returns>
    internal static IReadOnlyList<string> Validate(JsonElement schema, JsonElement instance)
    {
        var errors = new List<string>();
        Validate(schema, schema, instance, "$", errors);
        return errors;
    }

    private static void Validate(
        JsonElement root,
        JsonElement schema,
        JsonElement instance,
        string path,
        List<string> errors)
    {
        if (schema.TryGetProperty("$ref", out JsonElement reference))
        {
            Validate(root, Resolve(root, reference.GetString()!), instance, path, errors);
            return;
        }

        CheckType(schema, instance, path, errors);
        CheckEnumAndConst(schema, instance, path, errors);
        CheckString(schema, instance, path, errors);
        CheckNumber(schema, instance, path, errors);

        switch (instance.ValueKind)
        {
            case JsonValueKind.Object:
                CheckObject(root, schema, instance, path, errors);
                break;
            case JsonValueKind.Array:
                CheckArray(root, schema, instance, path, errors);
                break;
            default:
                break;
        }
    }

    private static JsonElement Resolve(JsonElement root, string reference)
    {
        JsonElement current = root;
        foreach (string segment in reference.Split('/', StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            current = current.GetProperty(segment);
        }

        return current;
    }

    private static void CheckType(JsonElement schema, JsonElement instance, string path, List<string> errors)
    {
        if (!schema.TryGetProperty("type", out JsonElement type))
        {
            return;
        }

        string[] allowed = type.ValueKind == JsonValueKind.Array
            ? [.. type.EnumerateArray().Select(static t => t.GetString()!)]
            : [type.GetString()!];

        if (!allowed.Any(name => Matches(name, instance)))
        {
            errors.Add($"{path}: expected type {string.Join("|", allowed)} but found {instance.ValueKind}");
        }
    }

    private static bool Matches(string typeName, JsonElement instance) => typeName switch
    {
        "object" => instance.ValueKind == JsonValueKind.Object,
        "array" => instance.ValueKind == JsonValueKind.Array,
        "string" => instance.ValueKind == JsonValueKind.String,
        "boolean" => instance.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => instance.ValueKind == JsonValueKind.Null,
        "integer" => instance.ValueKind == JsonValueKind.Number && instance.TryGetInt64(out _),
        "number" => instance.ValueKind == JsonValueKind.Number,
        _ => throw new InvalidOperationException($"Unsupported schema type '{typeName}'."),
    };

    private static void CheckEnumAndConst(JsonElement schema, JsonElement instance, string path, List<string> errors)
    {
        if (schema.TryGetProperty("enum", out JsonElement allowed)
            && !allowed.EnumerateArray().Any(candidate => SameValue(candidate, instance)))
        {
            errors.Add($"{path}: value {Raw(instance)} is not one of the enum values");
        }

        if (schema.TryGetProperty("const", out JsonElement constant) && !SameValue(constant, instance))
        {
            errors.Add($"{path}: value {Raw(instance)} is not the const {Raw(constant)}");
        }
    }

    private static void CheckString(JsonElement schema, JsonElement instance, string path, List<string> errors)
    {
        if (instance.ValueKind != JsonValueKind.String)
        {
            return;
        }

        string value = instance.GetString()!;
        if (schema.TryGetProperty("pattern", out JsonElement pattern)
            && !System.Text.RegularExpressions.Regex.IsMatch(
                value,
                pattern.GetString()!,
                System.Text.RegularExpressions.RegexOptions.None,
                TimeSpan.FromSeconds(2)))
        {
            errors.Add($"{path}: '{value}' does not match pattern {pattern.GetString()}");
        }

        // "format" is an annotation in JSON Schema 2020-12, but FS-09 §2 means it: a report
        // whose releaseDate is not a date is a defect, so it is checked here.
        if (schema.TryGetProperty("format", out JsonElement format)
            && string.Equals(format.GetString(), "date", StringComparison.Ordinal)
            && !DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            errors.Add($"{path}: '{value}' is not a yyyy-MM-dd date");
        }
    }

    private static void CheckNumber(JsonElement schema, JsonElement instance, string path, List<string> errors)
    {
        if (instance.ValueKind != JsonValueKind.Number)
        {
            return;
        }

        double value = instance.GetDouble();
        if (schema.TryGetProperty("minimum", out JsonElement minimum) && value < minimum.GetDouble())
        {
            errors.Add($"{path}: {value} is below the minimum {minimum.GetDouble()}");
        }

        if (schema.TryGetProperty("maximum", out JsonElement maximum) && value > maximum.GetDouble())
        {
            errors.Add($"{path}: {value} is above the maximum {maximum.GetDouble()}");
        }
    }

    private static void CheckObject(
        JsonElement root,
        JsonElement schema,
        JsonElement instance,
        string path,
        List<string> errors)
    {
        var present = instance.EnumerateObject().Select(static p => p.Name).ToHashSet(StringComparer.Ordinal);

        if (schema.TryGetProperty("required", out JsonElement required))
        {
            foreach (string name in required.EnumerateArray().Select(static r => r.GetString()!))
            {
                if (!present.Contains(name))
                {
                    errors.Add($"{path}: missing required property '{name}'");
                }
            }
        }

        if (schema.TryGetProperty("minProperties", out JsonElement minProperties)
            && present.Count < minProperties.GetInt32())
        {
            errors.Add($"{path}: has {present.Count} properties, fewer than the required {minProperties.GetInt32()}");
        }

        bool additionalAllowed = !schema.TryGetProperty("additionalProperties", out JsonElement additional)
            || additional.ValueKind != JsonValueKind.False;
        schema.TryGetProperty("properties", out JsonElement properties);

        foreach (JsonProperty property in instance.EnumerateObject())
        {
            if (properties.ValueKind == JsonValueKind.Object
                && properties.TryGetProperty(property.Name, out JsonElement propertySchema))
            {
                Validate(root, propertySchema, property.Value, $"{path}.{property.Name}", errors);
            }
            else if (!additionalAllowed)
            {
                errors.Add($"{path}: property '{property.Name}' is not allowed");
            }
        }
    }

    private static void CheckArray(
        JsonElement root,
        JsonElement schema,
        JsonElement instance,
        string path,
        List<string> errors)
    {
        int length = instance.GetArrayLength();
        if (schema.TryGetProperty("maxItems", out JsonElement maxItems) && length > maxItems.GetInt32())
        {
            errors.Add($"{path}: has {length} items, more than the allowed {maxItems.GetInt32()}");
        }

        if (!schema.TryGetProperty("items", out JsonElement items))
        {
            return;
        }

        int index = 0;
        foreach (JsonElement element in instance.EnumerateArray())
        {
            Validate(root, items, element, $"{path}[{index++}]", errors);
        }
    }

    private static bool SameValue(JsonElement left, JsonElement right) =>
        left.ValueKind == right.ValueKind
        && string.Equals(Raw(left), Raw(right), StringComparison.Ordinal);

    private static string Raw(JsonElement element) => element.GetRawText();
}
