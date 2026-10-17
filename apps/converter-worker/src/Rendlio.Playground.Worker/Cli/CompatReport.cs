using System.Text.Json;

namespace Rendlio.Playground.Worker.Cli;

/// <summary>
/// One <c>features[]</c> entry, reduced to the two fields FS-16 §9 turns into a label pair.
/// </summary>
/// <param name="Id">
/// The entry's <c>id</c> — a <c>spec/features.yaml</c> registry id, and the <c>feature_id</c> label.
/// </param>
/// <param name="Status">
/// The entry's <c>status</c> — <c>rendered</c>, <c>approximated</c>, <c>unsupported</c> or
/// <c>skipped</c>.
/// </param>
/// <remarks>
/// The entry's own <c>count</c> is deliberately not read, and neither are <c>locations</c> or
/// <c>detail</c>: §9's metric takes one increment per entry per conversion (see
/// <c>PlaygroundMetricNames.ReportFeatureStatusTotal</c>), and the other three fields are content —
/// a location names a sheet and a cell.
/// </remarks>
internal sealed record FeatureAggregate(string Id, string Status);

/// <summary>
/// How many <c>features[]</c> entries carried each of the four statuses the compat-report v1 schema
/// enumerates — the <c>featureSummary</c> of the FS-16 §7 e-mail message.
/// </summary>
/// <remarks>
/// <para><b>Counts, never content — and the narrower of the two shapes on purpose.</b>
/// <see cref="CompatReport.Features"/> keeps each entry's registry <c>id</c>, because FS-16 §9 makes
/// <c>(feature_id, status)</c> a metric label pair and a registry id is spec vocabulary rather than
/// user content. The §7 e-mail takes this reduction instead, so <b>no id ever reaches the
/// message</b> — the WI that defined <c>featureSummary</c> says "counts per status only, never
/// content". An entry's <c>detail</c> and <c>locations[]</c> name sheets, cells and chart titles
/// (FS-09), and neither type has anywhere to put them.</para>
/// <para>A closed four-field record and not a dictionary: the schema's <c>status</c> is an enum of
/// exactly these four values, so a map would add a key set that could vary per message and would give
/// the type no value equality. A status outside the four is skipped rather than counted anywhere — the
/// enum is closed, so a fifth value means the document did not validate, and the CLI conformance
/// suite's standing assertion 1 is where that is caught.</para>
/// </remarks>
/// <param name="Rendered">Entries with <c>status: "rendered"</c>.</param>
/// <param name="Approximated">Entries with <c>status: "approximated"</c>.</param>
/// <param name="Unsupported">Entries with <c>status: "unsupported"</c>.</param>
/// <param name="Skipped">Entries with <c>status: "skipped"</c>.</param>
internal sealed record FeatureCounts(int Rendered, int Approximated, int Unsupported, int Skipped)
{
    /// <summary>All four at zero — no report, or a report whose <c>features[]</c> was empty.</summary>
    internal static readonly FeatureCounts None = new(0, 0, 0, 0);

    /// <summary>
    /// Reduces the per-entry aggregates to the four counts, reading no <c>id</c>.
    /// </summary>
    /// <param name="features">What <see cref="CompatReport.Features"/> carries.</param>
    /// <returns>The counts — all four zero, and so equal to <see cref="None"/>, for an empty list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is <see langword="null"/>.</exception>
    internal static FeatureCounts From(IReadOnlyList<FeatureAggregate> features)
    {
        ArgumentNullException.ThrowIfNull(features);

        int rendered = 0;
        int approximated = 0;
        int unsupported = 0;
        int skipped = 0;

        foreach (FeatureAggregate feature in features)
        {
            // The four values are a schema enum, not text in anyone's language — so an ordinal
            // switch. A fifth is counted nowhere rather than folded into one of these; see remarks.
            switch (feature.Status)
            {
                case "rendered":
                    rendered++;
                    break;

                case "approximated":
                    approximated++;
                    break;

                case "unsupported":
                    unsupported++;
                    break;

                case "skipped":
                    skipped++;
                    break;

                default:
                    break;
            }
        }

        return new FeatureCounts(rendered, approximated, unsupported, skipped);
    }
}

/// <summary>
/// The four things this worker reads out of a compat-report v1 document, and nothing else.
/// </summary>
/// <param name="Status">
/// <c>result.status</c> — one of the six values the schema enumerates. Carried for the ops log and
/// for B2-14; the FS-16 §5 step 4 mapping keys off the exit code, not this.
/// </param>
/// <param name="ExitCode">
/// <c>result.exitCode</c>. The conformance suite's standing assertion 2 requires it to equal the
/// process exit code, so this worker does not need it — it is read so a disagreement can be logged
/// rather than silently trusted.
/// </param>
/// <param name="Pages">
/// <c>pages.count</c>. Goes into the FS-16 §5 step 6 <c>done</c> document. Zero for a diagnose job
/// (FS-09 §5).
/// </param>
/// <param name="WarningCodes">
/// The <c>code</c> of each entry in <c>warnings[]</c>, in document order. Codes only — a warning's
/// <c>message</c> names sheets and cells (FS-09), which is content, and content never leaves the
/// worker's process.
/// </param>
/// <param name="Features">
/// The <c>id</c> and <c>status</c> of each entry in <c>features[]</c>, in document order. The FS-16
/// §5 step 7 aggregates, and the URS §9.5 fidelity-dashboard feed. The FS-16 §7 e-mail message's
/// <c>featureSummary</c> takes <see cref="FeatureCounts.From(IReadOnlyList{FeatureAggregate})"/> of
/// this instead — see <see cref="FeatureCounts"/> for why the e-mail is counts and nothing else.
/// </param>
internal sealed record CompatReport(
    string? Status,
    int? ExitCode,
    int Pages,
    IReadOnlyList<string> WarningCodes,
    IReadOnlyList<FeatureAggregate> Features)
{
    /// <summary>Whether the report carries the FS-12 §5 wall-clock timeout warning.</summary>
    /// <remarks>
    /// Ordinal comparison: <c>W8109</c> is a fixed identifier from a schema-pinned
    /// <c>^W[0-9]{4}$</c> vocabulary, not text in anyone's language.
    /// </remarks>
    internal bool SaysTimeout =>
        WarningCodes.Contains(ExitCodes.TimeoutWarningCode, StringComparer.Ordinal);

    /// <summary>
    /// Reads a report from disk, or returns <see langword="null"/> when there is nothing usable to read.
    /// </summary>
    /// <remarks>
    /// <para><b>A missing or malformed report is never an exception.</b> The report is a diagnostic
    /// the worker consults; the exit code is the contract. There are runs where no report exists at
    /// all by design — CONFORMANCE.md §3 records that <c>PLAY_STUB_EXIT=5</c> produces "exit 5, no
    /// report", and a usage error (FS-10 exit 3 on a bad flag) never ran a pipeline to report on. A
    /// reader that threw would turn those into a different failure than the one that happened.</para>
    /// <para>Only the five field paths named on <see cref="CompatReport"/> are read, and each by the
    /// schema's own name (<c>schemas/compat-report.v1.schema.json</c>). Everything else in the
    /// document — including every warning <c>message</c> and every feature <c>detail</c> and
    /// <c>locations</c> — is skipped rather than materialised.</para>
    /// </remarks>
    /// <param name="path">Where the CLI was told to write <c>report.json</c>.</param>
    /// <returns>The report, or <see langword="null"/> if absent or unreadable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    internal static CompatReport? ReadOrNull(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using FileStream stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            return Read(document.RootElement);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Same reasoning as above: an unreadable report must not change which FS-16 §5 step 4
            // branch the run takes. The caller logs the job id and the exit code either way.
            return null;
        }
    }

    /// <summary>Reads the five fields out of a parsed document.</summary>
    /// <param name="root">The report's root object.</param>
    /// <returns>The report, or <see langword="null"/> when the root is not an object.</returns>
    internal static CompatReport? Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? status = null;
        int? exitCode = null;
        if (root.TryGetProperty("result", out JsonElement result) && result.ValueKind == JsonValueKind.Object)
        {
            if (result.TryGetProperty("status", out JsonElement statusElement)
                && statusElement.ValueKind == JsonValueKind.String)
            {
                status = statusElement.GetString();
            }

            if (result.TryGetProperty("exitCode", out JsonElement exitCodeElement)
                && exitCodeElement.ValueKind == JsonValueKind.Number
                && exitCodeElement.TryGetInt32(out int parsedExitCode))
            {
                exitCode = parsedExitCode;
            }
        }

        int pages = 0;
        if (root.TryGetProperty("pages", out JsonElement pagesElement)
            && pagesElement.ValueKind == JsonValueKind.Object
            && pagesElement.TryGetProperty("count", out JsonElement countElement)
            && countElement.ValueKind == JsonValueKind.Number
            && countElement.TryGetInt32(out int parsedPages)
            && parsedPages >= 0)
        {
            pages = parsedPages;
        }

        List<string> warningCodes = [];
        if (root.TryGetProperty("warnings", out JsonElement warnings)
            && warnings.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement warning in warnings.EnumerateArray())
            {
                if (warning.ValueKind == JsonValueKind.Object
                    && warning.TryGetProperty("code", out JsonElement code)
                    && code.ValueKind == JsonValueKind.String
                    && code.GetString() is { Length: > 0 } value)
                {
                    warningCodes.Add(value);
                }
            }
        }

        List<FeatureAggregate> features = [];
        if (root.TryGetProperty("features", out JsonElement featureEntries)
            && featureEntries.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement feature in featureEntries.EnumerateArray())
            {
                // Both fields or neither: the metric is a label PAIR, and an entry missing one of
                // them cannot be counted under a status that was never stated. The schema requires
                // both, so this only fires on a document the schema would already reject.
                if (feature.ValueKind == JsonValueKind.Object
                    && feature.TryGetProperty("id", out JsonElement id)
                    && id.ValueKind == JsonValueKind.String
                    && id.GetString() is { Length: > 0 } featureId
                    && feature.TryGetProperty("status", out JsonElement featureStatus)
                    && featureStatus.ValueKind == JsonValueKind.String
                    && featureStatus.GetString() is { Length: > 0 } statusValue)
                {
                    features.Add(new FeatureAggregate(featureId, statusValue));
                }
            }
        }

        return new CompatReport(status, exitCode, pages, warningCodes, features);
    }
}
