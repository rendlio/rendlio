using System.Text.Json;

namespace Rendlio.Playground.Worker.Cli;

/// <summary>
/// How many <c>features[]</c> entries carried each of the four statuses the compat-report v1 schema
/// enumerates — the <c>featureSummary</c> of the FS-16 §7 e-mail message.
/// </summary>
/// <remarks>
/// <para><b>Counts, never content.</b> An entry's <c>id</c>, <c>detail</c> and <c>locations[]</c> name
/// sheets, cells and chart titles (FS-09), and this type has nowhere to put them. FS-16 §7's context is
/// a summary for a template, and the WI that defined it says "counts per status only, never content".
/// </para>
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
/// How many <c>features[]</c> entries carried each status. Goes into the FS-16 §7 e-mail message's
/// <c>featureSummary</c>; see <see cref="FeatureCounts"/> for why it is counts and nothing else.
/// </param>
internal sealed record CompatReport(
    string? Status,
    int? ExitCode,
    int Pages,
    IReadOnlyList<string> WarningCodes,
    FeatureCounts Features)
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
    /// document — including every warning <c>message</c> and every feature <c>detail</c> — is skipped
    /// rather than materialised.</para>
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

    /// <summary>Reads the four fields out of a parsed document.</summary>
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

        return new CompatReport(status, exitCode, pages, warningCodes, ReadFeatures(root));
    }

    /// <summary>Counts <c>features[]</c> by <c>status</c>, reading nothing else out of an entry.</summary>
    private static FeatureCounts ReadFeatures(JsonElement root)
    {
        if (!root.TryGetProperty("features", out JsonElement features)
            || features.ValueKind != JsonValueKind.Array)
        {
            return FeatureCounts.None;
        }

        int rendered = 0;
        int approximated = 0;
        int unsupported = 0;
        int skipped = 0;

        foreach (JsonElement feature in features.EnumerateArray())
        {
            if (feature.ValueKind != JsonValueKind.Object
                || !feature.TryGetProperty("status", out JsonElement status)
                || status.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            // The four values are a schema enum, not text in anyone's language. A fifth is skipped
            // rather than folded into one of these — see FeatureCounts.
            switch (status.GetString())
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
