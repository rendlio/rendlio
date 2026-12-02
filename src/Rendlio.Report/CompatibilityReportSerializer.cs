using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rendlio.Report;

/// <summary>
/// Writes a <see cref="CompatibilityReport"/> as the JSON of
/// <c>schemas/compat-report.v1.schema.json</c>. Hand-rolled rather than attribute-driven for
/// the same reason the IR has a canonical serializer (FS-08 §6): key order, indentation,
/// newlines and enum spellings are all part of the contract, and none of them may drift when
/// a framework default changes.
/// </summary>
/// <remarks>
/// Canonical form: UTF-8 without BOM, LF newlines, two-space indent, one trailing newline,
/// keys in the FS-09 §2 declared order, absent optional fields omitted rather than written
/// null. Identical input therefore gives identical bytes — with the single exception of
/// <see cref="Timings"/>, which the caller supplies (see that type's remarks).
/// </remarks>
public static class CompatibilityReportSerializer
{
    // The default encoder escapes <, > and & . Reports are rendered by the playground
    // (FS-16), so leaving those characters raw would hand a workbook author an injection
    // surface. Escaping is deterministic, so goldens are unaffected.
    //
    // Indentation is pinned rather than inherited wherever the framework lets it be: the
    // canonical form is two spaces, and a changed framework default must not be able to move
    // it. IndentCharacter/IndentSize arrived in .NET 9, so on net8.0 the two-space default is
    // relied on and guarded by test instead (SerializerTests asserts the byte-level shape on
    // every target framework).
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
#if NET9_0_OR_GREATER
        IndentCharacter = ' ',
        IndentSize = 2,
#endif
    };

    /// <summary>Serializes a report to its canonical JSON text.</summary>
    /// <param name="report">The report.</param>
    /// <returns>Canonical JSON, LF-terminated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    public static string ToJson(CompatibilityReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            WriteReport(writer, report);
        }

        // Utf8JsonWriter's newline is a framework-version-dependent default; the canonical
        // form is LF. Escaped control characters mean a raw CR can only come from the writer.
        string json = Encoding.UTF8.GetString(buffer.ToArray())
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        return json + "\n";
    }

    /// <summary>Writes a report's canonical JSON to a stream as UTF-8 without a BOM.</summary>
    /// <param name="destination">The stream to write to. Left open.</param>
    /// <param name="report">The report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> or <paramref name="report"/> is null.</exception>
    public static void Write(Stream destination, CompatibilityReport report)
    {
        ArgumentNullException.ThrowIfNull(destination);
        byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(ToJson(report));
        destination.Write(bytes, 0, bytes.Length);
    }

    private static void WriteReport(Utf8JsonWriter writer, CompatibilityReport report)
    {
        writer.WriteStartObject();

        // FS-09 §2 rule 3 and §2's shape block: the minor is a property of the REPORT, not of the
        // build — 1.2 for one carrying the optional expressionEvaluator member, 1.1 for one that
        // does not, so a run with no expression formatting is still byte for byte what it was
        // (rule 1) and one version string never stands for two shapes.
        writer.WriteString(
            "schemaVersion",
            report.Formulas.ExpressionEvaluator is null
                ? CompatibilityReport.SchemaVersion
                : CompatibilityReport.SchemaVersionWithExpressionEvaluator);

        writer.WriteStartObject("engine");
        writer.WriteString("name", EngineInfo.Name);
        writer.WriteString("version", report.Engine.Version);
        writer.WriteString("releaseDate", report.Engine.ReleaseDate);
        writer.WriteEndObject();

        writer.WriteStartObject("input");
        writer.WriteString("sha256", report.Input.Sha256);
        writer.WriteNumber("sizeBytes", report.Input.SizeBytes);
        if (report.Input.FileName is not null)
        {
            writer.WriteString("fileName", report.Input.FileName);
        }

        writer.WriteEndObject();

        writer.WritePropertyName("options");
        WriteCanonicalNode(writer, report.Options);

        writer.WriteString("mode", report.Mode.ToToken());

        writer.WriteStartObject("result");
        writer.WriteString("status", report.Result.Status.ToToken());
        writer.WriteNumber("exitCode", report.Result.ExitCode);
        writer.WriteEndObject();

        writer.WriteStartObject("pages");
        writer.WriteNumber("count", report.PageCount);
        writer.WriteEndObject();

        writer.WriteStartArray("sheets");
        foreach (SheetEntry sheet in report.Sheets)
        {
            writer.WriteStartObject();
            writer.WriteString("name", sheet.Name);
            writer.WriteNumber("index", sheet.Index);
            writer.WriteBoolean("printed", sheet.Printed);

            // FS-09 §2's two additive rows, written for every sheet and never omitted. `hidden` is
            // stated even when false because the field exists to make FS-10 §2's ruling readable —
            // a `hidden: true, printed: true` row is a run that named a hidden sheet and got it —
            // and a field present only when true would read as a missing one. `output` is written
            // as an explicit null for the runs that have none, which is the same discipline FS-10
            // §7.1 rule 4 applies to the options block: a key is never dropped.
            writer.WriteBoolean("hidden", sheet.Hidden);
            if (sheet.Output is { } output)
            {
                writer.WriteString("output", output);
            }
            else
            {
                writer.WriteNull("output");
            }

            // Omitted rather than written as null when the run did not paginate: FS-09 §2 makes
            // `pages` an OPTIONAL additive field, and a `null` is a declared member whose value is
            // absent, which a reader cannot tell from a sheet that paginated to nothing.
            if (sheet.Pages is { } pages)
            {
                writer.WriteNumber("pages", pages);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("features");
        foreach (FeatureEntry feature in report.Features)
        {
            WriteFeature(writer, feature);
        }

        writer.WriteEndArray();

        WriteFonts(writer, report.Fonts);
        WriteFormulas(writer, report.Formulas);
        WriteWarnings(writer, report.Warnings);

        writer.WriteStartObject("timings");
        writer.WriteNumber("parseMs", report.Timings.ParseMs);
        writer.WriteNumber("layoutMs", report.Timings.LayoutMs);
        writer.WriteNumber("renderMs", report.Timings.RenderMs);
        writer.WriteNumber("totalMs", report.Timings.TotalMs);
        writer.WriteEndObject();

        writer.WriteEndObject();
    }

    private static void WriteFeature(Utf8JsonWriter writer, FeatureEntry feature)
    {
        writer.WriteStartObject();
        writer.WriteString("id", feature.Id);
        writer.WriteString("status", feature.Status.ToToken());
        writer.WriteNumber("count", feature.Count);

        writer.WriteStartArray("locations");
        foreach (ReportLocation location in feature.Locations)
        {
            WriteLocation(writer, location);
        }

        writer.WriteEndArray();
        writer.WriteBoolean("locationsTruncated", feature.LocationsTruncated);
        if (feature.Detail is not null)
        {
            writer.WriteString("detail", feature.Detail);
        }

        writer.WriteEndObject();
    }

    private static void WriteFonts(Utf8JsonWriter writer, FontReport fonts)
    {
        writer.WriteStartObject("fonts");
        writer.WriteStartArray("substitutions");
        foreach (FontSubstitution substitution in fonts.Substitutions)
        {
            writer.WriteStartObject();
            writer.WriteString("requested", substitution.Requested);
            writer.WriteString("used", substitution.Used);
            writer.WriteString("reason", substitution.Reason.ToToken());
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("missing");
        foreach (string missing in fonts.Missing)
        {
            writer.WriteStringValue(missing);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteFormulas(Utf8JsonWriter writer, FormulaReport formulas)
    {
        writer.WriteStartObject("formulas");
        writer.WriteNumber("cellsTotal", formulas.CellsTotal);
        writer.WriteNumber("cachedMissing", formulas.CachedMissing);
        writer.WriteString("recalcMode", formulas.RecalcMode.ToToken());
        if (formulas.ClosureSize is int closureSize)
        {
            writer.WriteNumber("closureSize", closureSize);
        }
        else
        {
            writer.WriteNull("closureSize");
        }

        // FS-09 §2 rule 1: written only when FS-11 §2.7 asked the engine for something. Absence
        // means "no rule needed the engine" and never "no engine" — (g) case 1 is this object with
        // both identity fields null, which is why they are written rather than skipped.
        if (formulas.ExpressionEvaluator is { } evaluator)
        {
            writer.WriteStartObject("expressionEvaluator");
            WriteStringOrNull(writer, "name", evaluator.Name);
            WriteStringOrNull(writer, "version", evaluator.Version);
            writer.WriteNumber("prepared", evaluator.Prepared);
            writer.WriteNumber("evaluated", evaluator.Evaluated);
            writer.WriteNumber("partial", evaluator.Partial);
            writer.WriteNumber("refused", evaluator.Refused);
            writer.WriteNumber("skipped", evaluator.Skipped);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// A key whose value carries its own state: the string when there is one, <c>null</c> when
    /// there is not, and never an absent key or a placeholder (FS-09 §2 rule 4).
    /// </summary>
    private static void WriteStringOrNull(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteWarnings(Utf8JsonWriter writer, IReadOnlyList<ReportWarning> warnings)
    {
        writer.WriteStartArray("warnings");
        foreach (ReportWarning warning in warnings)
        {
            writer.WriteStartObject();
            writer.WriteString("code", warning.Code);
            writer.WriteString("severity", warning.Severity.ToToken());
            writer.WriteString("message", warning.Message);
            if (warning.Location is not null)
            {
                writer.WritePropertyName("location");
                WriteLocation(writer, warning.Location);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteLocation(Utf8JsonWriter writer, ReportLocation location)
    {
        // Null components are omitted, not written null: the schema allows any subset, and a
        // location that says nothing is impossible by construction.
        writer.WriteStartObject();
        if (location.Sheet is not null)
        {
            writer.WriteString("sheet", location.Sheet);
        }

        if (location.Ref is not null)
        {
            writer.WriteString("ref", location.Ref);
        }

        if (location.ObjectId is not null)
        {
            writer.WriteString("objectId", location.ObjectId);
        }

        writer.WriteEndObject();
    }

    // The options echo is caller-supplied JSON, so it gets the same canonicalisation the rest
    // of the document has: object keys ordinal-sorted, arrays left in their given order.
    private static void WriteCanonicalNode(Utf8JsonWriter writer, JsonNode? node)
    {
        switch (node)
        {
            case null:
                writer.WriteNullValue();
                break;

            case JsonObject jsonObject:
                writer.WriteStartObject();
                foreach (KeyValuePair<string, JsonNode?> property in
                    jsonObject.OrderBy(static p => p.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Key);
                    WriteCanonicalNode(writer, property.Value);
                }

                writer.WriteEndObject();
                break;

            case JsonArray jsonArray:
                writer.WriteStartArray();
                foreach (JsonNode? element in jsonArray)
                {
                    WriteCanonicalNode(writer, element);
                }

                writer.WriteEndArray();
                break;

            default:
                node.WriteTo(writer);
                break;
        }
    }
}
