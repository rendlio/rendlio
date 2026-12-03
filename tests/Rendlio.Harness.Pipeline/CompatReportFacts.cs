using System.Text.Json;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// The four values FS-09 §3 defines for a <c>features[]</c> entry, and the subset RUBRIC §8 accepts.
/// </summary>
/// <remarks>
/// <para><strong>Strings, not an enum, and not <c>Rendlio.Report.FeatureStatus</c>.</strong> This
/// project declares no <c>ProjectReference</c> at all — the rule its csproj states and
/// <c>EngineEdgeContainmentTests</c> asserts — because an edge from here puts an engine project in
/// <c>tests/Rendlio.Harness</c>'s graph one hop out, and that assembly's byte factories may not
/// follow the code under test. So the vocabulary is read off the wire the way every other field of
/// a foreign document is, and <c>CompatReportFactsTests</c> holds these four tokens against FS-09
/// §3's own table rather than against a type this project cannot see.</para>
/// <para><strong>An unrecognised token is mapped to nothing.</strong> A status this table does not
/// know is simply not one of <see cref="HonestlyFlagged"/>, which is the reading RUBRIC §8 asks for:
/// it names the three that pass, so anything else fails — including a spelling nobody
/// anticipated.</para>
/// </remarks>
internal static class FeatureStatuses
{
    /// <summary>Faithful per the FS rule for this feature (FS-09 §3).</summary>
    internal const string Rendered = "rendered";

    /// <summary>Rendered, but a documented deviation applies (FS-09 §3).</summary>
    internal const string Approximated = "approximated";

    /// <summary>Present in the file, not rendered (FS-09 §3).</summary>
    internal const string Unsupported = "unsupported";

    /// <summary>Present but intentionally outside conversion semantics (FS-09 §3).</summary>
    internal const string Skipped = "skipped";

    /// <summary>All four, in FS-09 §3's declaration order.</summary>
    internal static readonly IReadOnlyList<string> All =
        [Rendered, Approximated, Unsupported, Skipped];

    /// <summary>
    /// The three RUBRIC §8 accepts for a feature the release under test cannot render — "status in
    /// {<c>approximated</c>, <c>unsupported</c>, <c>skipped</c>} (never <c>rendered</c>, never
    /// absent)".
    /// </summary>
    internal static readonly IReadOnlyList<string> HonestlyFlagged =
        [Approximated, Unsupported, Skipped];
}

/// <summary>One <c>features[]</c> entry of a compat report, as far as the harness reads it (FS-09 §2).</summary>
/// <param name="Id">The registered feature id the entry is about.</param>
/// <param name="Status">The status token, verbatim — see <see cref="FeatureStatuses"/>.</param>
/// <param name="Count">How many occurrences the entry aggregates.</param>
internal sealed record ReportedFeature(string Id, string Status, int Count);

/// <summary>
/// What FS-13 §3 reads out of one FS-09 compat report: the <c>features[]</c> entries RUBRIC §8
/// tests, and the two <c>fonts</c> lists its <c>ofl-only</c> clause tests.
/// </summary>
/// <remarks>
/// <para><strong>Facts, not the document.</strong> This is deliberately not a deserialisation of
/// FS-09 §2's whole shape: the compat report is the engine's public contract and
/// <c>schemas/compat-report.v1.schema.json</c> is its single source of truth, so a second full model
/// here would be a second declaration of a schema this project does not own. What it holds is the
/// three lists a measurement reads — which is the discipline <see cref="RendlioSheetsCliAdapter"/>
/// already applied to <c>fonts.substitutions</c> before this type existed, and that parser is now
/// this one, so there is one reader and not two.</para>
/// <para><strong>Every field is read defensively and a malformed entry is skipped rather than
/// defaulted.</strong> A run's verdict turns on these values: a feature id invented out of a
/// half-written entry would raise an <c>HRN012</c> against a file over a document this harness
/// misread, and a substitution invented the same way would put a MAJOR on it (FS-13 §3 step 5e).
/// The engine's own contract tests hold the shape from the other side.</para>
/// </remarks>
/// <param name="Features">The <c>features[]</c> entries, in the report's own order.</param>
/// <param name="Substitutions">
/// <c>fonts.substitutions</c> — FS-09 §2's <c>{requested, used, reason}</c>, in the report's order.
/// </param>
/// <param name="MissingFonts">
/// <c>fonts.missing</c> — "font families that were not available at all" (FS-09 §2), in the report's
/// order.
/// </param>
internal sealed record CompatReportFacts(
    IReadOnlyList<ReportedFeature> Features,
    IReadOnlyList<FontSubstitution> Substitutions,
    IReadOnlyList<string> MissingFonts)
{
    /// <summary>
    /// FS-09 §2's <c>sheets[]</c>, in the report's own order — FS-13 §3 step 3's per-sheet
    /// comparison reads it.
    /// </summary>
    /// <value>One entry per well-formed row; empty where the report declares none.</value>
    /// <remarks>
    /// An init-only property rather than a fourth positional, for the reason
    /// <c>DiffPipelineState.Pairs</c> and <c>PipelineFinding.Region</c> are: the three above are what
    /// RUBRIC §8 reads and are constructed together at every call site that stands in for a report,
    /// and a run that is not about sheets has nothing to say about them. Empty is the honest default
    /// here and not a defaulted measurement — a report carrying no <c>sheets[]</c> and one whose
    /// rows all lack <c>pages</c> both compare nothing (FS-13 §3 step 3), so the two need no
    /// distinction this type could keep.
    /// </remarks>
    internal IReadOnlyList<ReportedSheet> Sheets { get; init; } = [];

    /// <summary>
    /// FS-09 §2's <c>warnings[].code</c>, in the report's own order — FS-13 §1.8's aggregate counts
    /// files per code.
    /// </summary>
    /// <value>One entry per well-formed row; empty where the report declares none.</value>
    /// <remarks>
    /// <para>The code alone, and deliberately not the message or the location. §1.8's warning-code
    /// histogram is a count of FILES per code over a population whose files have no id, so a message
    /// — which quotes a sheet name, a cell reference or a font family out of the workbook — is
    /// exactly the per-file identity that section keeps out of an aggregate. Reading only the code
    /// is what makes the histogram safe to compute at all.</para>
    /// <para>An init-only property for <see cref="Sheets"/>' reason: the three positional lists are
    /// what RUBRIC §8 reads and are constructed together at every call site that stands in for a
    /// report, and a run that is not aggregating has nothing to say about warning codes.</para>
    /// </remarks>
    internal IReadOnlyList<string> WarningCodes { get; init; } = [];

    /// <summary>A report that declared nothing in any of the three lists.</summary>
    /// <remarks>
    /// Distinct from <see langword="null"/> at every call site that holds one: a report saying the
    /// run substituted no font is a measurement, and no report at all is the absence of one.
    /// </remarks>
    internal static CompatReportFacts Empty { get; } = new([], [], []);

    /// <summary>
    /// Reads one compat report's text.
    /// </summary>
    /// <param name="json">The document, as the engine wrote it.</param>
    /// <returns>The facts, or <see langword="null"/> when the document will not parse.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    /// <remarks>
    /// Null for a document that will not parse rather than <see cref="Empty"/>, for the reason
    /// <see cref="Empty"/> gives: the two mean opposite things to RUBRIC §8, where an absent
    /// <c>features[]</c> entry is a failure and an unreadable report is the harness having nothing
    /// to test.
    /// </remarks>
    internal static CompatReportFacts? Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            JsonElement root = document.RootElement;

            return root.ValueKind == JsonValueKind.Object
                ? new CompatReportFacts(
                    ReadFeatures(root),
                    ReadSubstitutions(root),
                    ReadMissingFonts(root))
                {
                    Sheets = ReadSheets(root),
                    WarningCodes = ReadWarningCodes(root),
                }
                : null;
        }
    }

    /// <summary>FS-09 §2's <c>features[]</c>, or empty where the report carries none.</summary>
    /// <param name="root">The report's root object.</param>
    /// <returns>One entry per well-formed member of the array.</returns>
    private static List<ReportedFeature> ReadFeatures(JsonElement root)
    {
        List<ReportedFeature> features = [];
        if (!root.TryGetProperty("features", out JsonElement entries)
            || entries.ValueKind != JsonValueKind.Array)
        {
            return features;
        }

        foreach (JsonElement entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string? id = Text(entry, "id");
            string? status = Text(entry, "status");
            if (id is null || status is null)
            {
                continue;
            }

            // A count that is absent, not a number, or not an int is read as zero rather than as
            // one: RUBRIC §8 requires "count >= 1", so the reading that cannot invent a pass is the
            // honest one.
            int count = entry.TryGetProperty("count", out JsonElement value)
                && value.ValueKind == JsonValueKind.Number
                && value.TryGetInt32(out int parsed)
                    ? parsed
                    : 0;

            features.Add(new ReportedFeature(id, status, count));
        }

        return features;
    }

    /// <summary>FS-09 §2's <c>sheets[]</c>, or empty where the report carries none.</summary>
    /// <param name="root">The report's root object.</param>
    /// <returns>One entry per well-formed member of the array, in the report's own order.</returns>
    /// <remarks>
    /// <c>pages</c> is FS-09 §2's optional member and is read as null when it is absent, not as
    /// zero: absent says this run did not paginate (a <c>diagnose</c>, or an engine older than the
    /// field), and zero says the sheet printed nothing. FS-13 §3 step 3 compares only the sheets
    /// that carry a number, so the two states have to survive the read.
    /// </remarks>
    private static List<ReportedSheet> ReadSheets(JsonElement root)
    {
        List<ReportedSheet> sheets = [];
        if (!root.TryGetProperty("sheets", out JsonElement entries)
            || entries.ValueKind != JsonValueKind.Array)
        {
            return sheets;
        }

        foreach (JsonElement entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (Text(entry, "name") is not { } name
                || !entry.TryGetProperty("index", out JsonElement index)
                || index.ValueKind != JsonValueKind.Number
                || !index.TryGetInt32(out int ordinal)
                || !entry.TryGetProperty("printed", out JsonElement printed)
                || printed.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                continue;
            }

            int? pages = entry.TryGetProperty("pages", out JsonElement count)
                && count.ValueKind == JsonValueKind.Number
                && count.TryGetInt32(out int parsed)
                && parsed >= 0
                    ? parsed
                    : null;

            sheets.Add(new ReportedSheet(name, ordinal, printed.GetBoolean(), pages));
        }

        return sheets;
    }

    /// <summary>FS-09 §2's <c>fonts.substitutions</c>, or empty where the report carries none.</summary>
    /// <param name="root">The report's root object.</param>
    /// <returns>One entry per substitution, in the report's own order.</returns>
    private static List<FontSubstitution> ReadSubstitutions(JsonElement root)
    {
        List<FontSubstitution> substitutions = [];
        if (Fonts(root, "substitutions") is not { ValueKind: JsonValueKind.Array } entries)
        {
            return substitutions;
        }

        foreach (JsonElement entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string? requested = Text(entry, "requested");
            string? used = Text(entry, "used");
            if (requested is null || used is null)
            {
                continue;
            }

            substitutions.Add(new FontSubstitution(requested, used, Text(entry, "reason") ?? string.Empty));
        }

        return substitutions;
    }

    /// <summary>FS-09 §2's <c>fonts.missing</c>, or empty where the report carries none.</summary>
    /// <param name="root">The report's root object.</param>
    /// <returns>The families, in the report's own order.</returns>
    private static List<string> ReadMissingFonts(JsonElement root)
    {
        List<string> missing = [];
        if (Fonts(root, "missing") is not { ValueKind: JsonValueKind.Array } entries)
        {
            return missing;
        }

        foreach (JsonElement entry in entries.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.String && entry.GetString() is { Length: > 0 } family)
            {
                missing.Add(family);
            }
        }

        return missing;
    }

    /// <summary>One member of the report's <c>fonts</c> object, or null when it is not there.</summary>
    /// <param name="root">The report's root object.</param>
    /// <param name="property">The member's name.</param>
    /// <returns>The member, or null.</returns>
    private static JsonElement? Fonts(JsonElement root, string property) =>
        root.TryGetProperty("fonts", out JsonElement fonts)
        && fonts.ValueKind == JsonValueKind.Object
        && fonts.TryGetProperty(property, out JsonElement member)
            ? member
            : null;

    /// <summary>One string property of a JSON object, or null when it is absent or not a string.</summary>
    /// <param name="element">The object.</param>
    /// <param name="property">The property's name.</param>
    /// <returns>The value, or null.</returns>
    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>FS-09 §2's <c>warnings[].code</c>, or empty where the report carries none.</summary>
    /// <param name="root">The report's root object.</param>
    /// <returns>One code per well-formed entry, in the report's own order.</returns>
    /// <remarks>
    /// A row with no <c>code</c>, or one whose <c>code</c> is not a string, is skipped rather than
    /// counted under an invented name — the discipline every other reader here applies, and the one
    /// that keeps a malformed document from becoming a histogram row nobody can trace.
    /// </remarks>
    private static List<string> ReadWarningCodes(JsonElement root)
    {
        List<string> codes = [];
        if (!root.TryGetProperty("warnings", out JsonElement entries)
            || entries.ValueKind != JsonValueKind.Array)
        {
            return codes;
        }

        foreach (JsonElement entry in entries.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.Object && Text(entry, "code") is { } code)
            {
                codes.Add(code);
            }
        }

        return codes;
    }
}
