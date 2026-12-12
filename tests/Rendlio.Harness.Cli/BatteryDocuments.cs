using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Harness.Cli;

/// <summary>One row of a per-class census: how many files of the population were of one class.</summary>
/// <param name="Class">The <see cref="BatteryFileClass"/> name.</param>
/// <param name="Files">How many files.</param>
internal sealed record BatteryClassCount(string Class, int Files);

/// <summary>One row of a code histogram: how many FILES carried one code.</summary>
/// <param name="Code">The code — an engine <c>W</c> code, an FS-13 §3.1 finding code, a feature id.</param>
/// <param name="Files">
/// How many files. FILES and never occurrences: a workbook that raised one warning nine hundred
/// times would otherwise dominate an aggregate over a population it is one member of.
/// </param>
internal sealed record BatteryCodeCount(string Code, int Files);

/// <summary>FS-13 §1.8's split of <c>C-RENDER-FAIL</c> by the engine exit code behind it.</summary>
/// <param name="Exit">
/// The exit code as a string, or <see cref="BatteryAggregate.UnstatedExit"/> for the step-2 arm,
/// which names a document that would not rasterise and states no exit code because the engine
/// returned.
/// </param>
/// <param name="Files">How many files.</param>
internal sealed record BatteryExitCount(string Exit, int Files);

/// <summary>RUBRIC §6's four bands, counted.</summary>
/// <param name="A">Band A files.</param>
/// <param name="B">Band B files.</param>
/// <param name="C">Band C files.</param>
/// <param name="D">Band D files.</param>
internal sealed record BatteryBands(int A, int B, int C, int D);

/// <summary>FS-13 §1.8's plan document — what one <c>--plan</c> decided, in counts.</summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="Dataset">The <c>--dataset</c> name, which is the only name the population has.</param>
/// <param name="Dir">The <c>--dir</c> root, as the command line gave it.</param>
/// <param name="RunId">FS-13 §1.8's run id — the ledger's population digest.</param>
/// <param name="Enumerated">How many files the walk saw.</param>
/// <param name="Classes">The per-class census, in <see cref="BatteryFileClass"/> declaration order.</param>
/// <param name="InScope">How many were macro-free spreadsheet packages.</param>
/// <param name="MacroExcluded">How many were spreadsheet packages carrying a macro project.</param>
/// <param name="Sample">The <c>--sample</c> value — how many handles the ledger holds.</param>
/// <param name="Seed">The <c>--seed</c> value, verbatim.</param>
/// <param name="ScreenedOut">
/// The sampled files FS-12 §5's screen refused, counted by the engine warning code it raised. The
/// denominator §1.8 reports rather than hides: a battery whose sample was half unreadable has said
/// something different from one whose sample all parsed.
/// </param>
/// <remarks>
/// It carries the <c>--dir</c> root, which no aggregate may — and that is the split §1.8 is built
/// on. A plan lives under the registered store beside the ledger and is part of the local record of
/// what a run was about; an aggregate is the only thing that leaves, and it is counts.
/// </remarks>
internal sealed record BatteryPlanDocument(
    int SchemaVersion,
    string Dataset,
    string Dir,
    string RunId,
    int Enumerated,
    IReadOnlyList<BatteryClassCount> Classes,
    int InScope,
    int MacroExcluded,
    int Sample,
    string Seed,
    IReadOnlyList<BatteryCodeCount> ScreenedOut);

/// <summary>
/// Where everything of one FS-13 §1.8 run lives — <c>&lt;store&gt;/battery/&lt;runId&gt;/</c>.
/// </summary>
/// <remarks>
/// Spelled once and here, because three binaries compose these paths: <c>harness battery</c> in all
/// three of its modes, and <c>oracle-runner battery-export</c>, which writes into the tree the first
/// of them minted. A second spelling is a runner that exports into a directory the scorer does not
/// look in — the failure the runner's own csproj already names for the §2.3 tree.
/// </remarks>
internal static class BatteryRunPaths
{
    /// <summary>The <c>oracle/</c> directory under a run, where the rig's exports land.</summary>
    /// <remarks>
    /// Named apart from the per-profile directories beside it, so an aggregate can tell a profile's
    /// scores from the exports without a list of profile names to check against.
    /// </remarks>
    internal const string OracleDirectory = "oracle";

    /// <summary>One run's directory under the registered store.</summary>
    /// <param name="store">The registered confidential store.</param>
    /// <param name="runId">FS-13 §1.8's run id.</param>
    /// <returns>The absolute path.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static string Root(ConfidentialStore store, string runId)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(runId);

        return Path.Combine(store.Battery, runId);
    }

    /// <summary>The oracle tree of one run.</summary>
    /// <param name="runDirectory">The run's directory.</param>
    /// <returns>The absolute path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="runDirectory"/> is null.</exception>
    internal static string Oracle(string runDirectory)
    {
        ArgumentNullException.ThrowIfNull(runDirectory);

        return Path.Combine(runDirectory, OracleDirectory);
    }
}

/// <summary>
/// The outcomes FS-13 §1.8 records for a handle the rig was asked to export.
/// </summary>
/// <remarks>
/// Here rather than in the runner, although the runner is what produces them: the export document is
/// written by <c>oracle-runner battery-export</c> and read by <c>harness battery --score</c> and
/// <c>--aggregate</c>, so the vocabulary belongs to the side both can see. The runner references this
/// project; this project references nothing of the runner's, which is what keeps Excel out of the
/// <c>harness</c> binary (ADR-013).
/// </remarks>
internal static class BatteryExport
{
    /// <summary>The rig exported this handle: a PDF and a sidecar are under <c>oracle/</c>.</summary>
    internal const string Opened = "opened";

    /// <summary>
    /// Desktop Excel did not open this handle — the HRN021 row. Counted, never scored: §1.8's
    /// population is arbitrary third-party input, and a file Excel declines is one row of the
    /// denominator rather than a defect in anything this repository owns.
    /// </summary>
    internal const string Refused = "refused";

    /// <summary>
    /// The rig never got to this handle: the run stopped before it — see
    /// <c>BatteryExportDocument.Abandoned</c>.
    /// </summary>
    /// <remarks>
    /// A third value rather than folding these into <see cref="Refused"/>, and the distinction is
    /// the whole of RE-1487: a refusal is Excel reading a file and declining it, which §1.8 counts
    /// and publishes, and a handle behind a dead rig is a file nothing ever read. One Excel death
    /// on a 1,997-handle queue wrote 607 of the second kind as the first, in the one artefact of a
    /// battery run that may leave the store. Never scored, like a refusal — <c>--score</c> filters
    /// on <see cref="Opened"/> — and never counted either.
    /// </remarks>
    internal const string NotAttempted = "not-attempted";
}

/// <summary>What the rig did with one handle.</summary>
/// <param name="Handle">The <c>BAT-nnnn</c> position.</param>
/// <param name="Outcome"><see cref="BatteryExport.Opened"/> or <see cref="BatteryExport.Refused"/>.</param>
/// <param name="Detail">
/// What the rig said, for a refusal; null for an export that happened. One line, and about the
/// attempt rather than about the file: a COM error naming the workbook's own path would put a file
/// identity into a document the aggregate is composed from.
/// </param>
internal sealed record BatteryExportRow(string Handle, string Outcome, string? Detail);

/// <summary>FS-13 §1.8's export document — which handles desktop Excel opened.</summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="RunId">The run this export belongs to.</param>
/// <param name="Baseline">The FS-13 §2.3 <c>&lt;build&gt;-&lt;channelCode&gt;</c> it was exported under.</param>
/// <param name="Opened">How many handles produced a PDF and a sidecar.</param>
/// <param name="Refused">How many did not — the HRN021 count.</param>
/// <param name="Hrn001">
/// How many HRN001 occurrences the runner recorded behind those refusals. Equal to
/// <paramref name="Refused"/> by construction today, because <c>ExportRun</c> records exactly one
/// HRN001 per item it could not export; carried separately because the two are different claims —
/// HRN021 counts handles that are not in the scored population, and HRN001 is the rig's record of
/// why. A run where they differ is a run whose runner changed under it.
/// </param>
/// <param name="Abandoned">
/// Null when every handle was handed to Excel; otherwise why the run stopped before the end of the
/// queue, in the runner's own words.
/// <para><strong>A run that carries one is not a measurement of the sample and may not be
/// aggregated.</strong> <c>Opened + Refused</c> then falls short of <paramref name="Handles"/>, the
/// rest being <see cref="BatteryExport.NotAttempted"/>, and an aggregate composed from it would
/// report bands over the handles that got as far as the rig while naming the sample size the run
/// was planned for. That is the shape RE-1278 measured: 1,379 of 1,997 opened, and the remaining
/// 618 published as refusals of which 11 were real.</para>
/// <para>It is a sentence rather than a flag because the operator's next action differs by cause —
/// an Excel that would not restart is a machine to look at, an instance that died twice on one
/// file is a file to look at — and the rig's own words are the only record of which it was.</para>
/// </param>
/// <param name="Handles">One row per handle the export was asked for, in handle order.</param>
internal sealed record BatteryExportDocument(
    int SchemaVersion,
    string RunId,
    string Baseline,
    int Opened,
    int Refused,
    int Hrn001,
    string? Abandoned,
    IReadOnlyList<BatteryExportRow> Handles);

/// <summary>One font profile's half of FS-13 §1.8's aggregate.</summary>
/// <param name="Profile">The FS-13 §2.5 profile.</param>
/// <param name="Scored">How many handles were scored under it.</param>
/// <param name="Bands">RUBRIC §6's four letters, counted.</param>
/// <param name="AcceptablePct">
/// RUBRIC §5's acceptance over the scored population, or null over an empty one. Null and never 100:
/// a battery that scored nothing has not found everything acceptable.
/// </param>
/// <param name="FindingCodes">FS-13 §3.1 codes by file count, ordinal by code.</param>
/// <param name="RenderFailExitCodes"><c>C-RENDER-FAIL</c> split by engine exit code.</param>
/// <param name="WarningCodes">Compat-report warning codes by file count, ordinal by code.</param>
/// <param name="TopConstructs">
/// FS-13 §1.8's "top failing construct classes": compat-report feature ids reported
/// <c>unsupported</c>, <c>approximated</c> or <c>skipped</c>, by file count, top twenty-five.
/// </param>
internal sealed record BatteryProfileAggregate(
    string Profile,
    int Scored,
    BatteryBands Bands,
    double? AcceptablePct,
    IReadOnlyList<BatteryCodeCount> FindingCodes,
    IReadOnlyList<BatteryExitCount> RenderFailExitCodes,
    IReadOnlyList<BatteryCodeCount> WarningCodes,
    IReadOnlyList<BatteryCodeCount> TopConstructs);

/// <summary>
/// FS-13 §1.8's aggregate — the only thing a battery run produces that may leave the store, and
/// counts all the way down.
/// </summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="Dataset">The <c>--dataset</c> name.</param>
/// <param name="RunId">The run id — a digest of the population, not of any file in it.</param>
/// <param name="Enumerated">How many files the walk saw.</param>
/// <param name="Classes">The per-class census.</param>
/// <param name="InScope">How many were macro-free spreadsheet packages.</param>
/// <param name="MacroExcluded">How many carried a macro project and were excluded.</param>
/// <param name="Sample">The <c>--sample</c> value.</param>
/// <param name="Seed">The <c>--seed</c> value.</param>
/// <param name="ScreenedOut">Sampled files the FS-12 §5 screen refused, by warning code.</param>
/// <param name="Opened">Handles desktop Excel opened.</param>
/// <param name="Refused">Handles it did not — the HRN021 count.</param>
/// <param name="Hrn001">HRN001 occurrences behind those refusals.</param>
/// <param name="Profiles">One entry per profile that was scored, in the order they were scored.</param>
/// <remarks>
/// <strong>There is no per-handle row here and there never may be.</strong> Every field is a count or
/// a histogram over counts, and <see cref="BatteryLeakGuard"/> runs over the rendered bytes before
/// any of them reach disk or stdout. The document carries no <c>--dir</c>, no path, no digest, no
/// handle and no machine or user name, which is what makes it publishable from a store whose other
/// contents are not.
/// </remarks>
internal sealed record BatteryAggregateDocument(
    int SchemaVersion,
    string Dataset,
    string RunId,
    int Enumerated,
    IReadOnlyList<BatteryClassCount> Classes,
    int InScope,
    int MacroExcluded,
    int Sample,
    string Seed,
    IReadOnlyList<BatteryCodeCount> ScreenedOut,
    int Opened,
    int Refused,
    int Hrn001,
    IReadOnlyList<BatteryProfileAggregate> Profiles);

/// <summary>Source-generated serialization for the three documents FS-13 §1.8 writes.</summary>
/// <remarks>
/// Source generation rather than reflection, for <c>HarnessReports</c>' reason: the emitted property
/// set is fixed at compile time, so a field disappearing from a document its consumers read is a
/// compile-time change rather than a silent one.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(BatteryPlanDocument))]
[JsonSerializable(typeof(BatteryExportDocument))]
[JsonSerializable(typeof(BatteryAggregateDocument))]
internal sealed partial class BatteryDocumentJson : JsonSerializerContext
{
    /// <summary>The single configured instance.</summary>
    internal static BatteryDocumentJson Context => Default;
}

/// <summary>Renders FS-13 §1.8's three documents, and the markdown beside the aggregate.</summary>
/// <remarks>
/// LF, no BOM, one trailing newline, invariant numbers — the normalisation
/// <c>HarnessReports</c> applies for the same reason: an artefact whose bytes differ between the
/// registered workstation and a Linux runner is one nobody can diff, and §1.8's whole claim about a
/// second plan is a claim about bytes.
/// </remarks>
internal static class BatteryDocuments
{
    /// <summary>The schema version all three documents carry.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>The plan's file name inside a run directory.</summary>
    internal const string PlanFileName = "plan.json";

    /// <summary>The export document's file name inside a run directory.</summary>
    internal const string ExportFileName = "export.json";

    /// <summary>The aggregate's file name inside a run directory.</summary>
    internal const string AggregateFileName = "aggregate.json";

    /// <summary>Renders a plan.</summary>
    /// <param name="document">The plan.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    internal static string Render(BatteryPlanDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Normalise(
            JsonSerializer.Serialize(document, BatteryDocumentJson.Context.BatteryPlanDocument));
    }

    /// <summary>Renders an export document.</summary>
    /// <param name="document">The document.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    internal static string Render(BatteryExportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Normalise(
            JsonSerializer.Serialize(document, BatteryDocumentJson.Context.BatteryExportDocument));
    }

    /// <summary>Renders an aggregate.</summary>
    /// <param name="document">The aggregate.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    internal static string Render(BatteryAggregateDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Normalise(
            JsonSerializer.Serialize(document, BatteryDocumentJson.Context.BatteryAggregateDocument));
    }

    /// <summary>Reads a plan back.</summary>
    /// <param name="json">The document's text.</param>
    /// <returns>The plan, or null when the document is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    /// <remarks>
    /// <para><strong>"Will not parse" is not the whole of "is not a plan", and the difference is a
    /// <see cref="NullReferenceException"/> two callers away.</strong> <c>{}</c> is well-formed
    /// JSON, so the deserialiser returns a record whose non-nullable members are all null; the
    /// caller's own "is not a plan document" diagnostic never fires, and
    /// <c>BatteryLeakGuard</c> dereferences <c>DirectoryRoot</c> and throws — a stack trace exactly
    /// where a reason belonged. So the declared members are checked here, which is what every other
    /// reader in this section already does: <c>BatteryLedger.TryRead</c> refuses a short row, a bad
    /// handle and an undeclared class, and <c>ScoreSummary.TryRead</c> catches
    /// <see cref="KeyNotFoundException"/> for the same reason.</para>
    /// <para>The counts are not checked. A missing number deserialises to <c>0</c>, which is a
    /// value a real plan can carry, so there is nothing here to tell the two apart — and a plan
    /// whose strings are present is a document this tool wrote.</para>
    /// </remarks>
    internal static BatteryPlanDocument? ReadPlan(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            BatteryPlanDocument? plan = JsonSerializer.Deserialize(
                json,
                BatteryDocumentJson.Context.BatteryPlanDocument);

            return plan is null
                || plan.Dataset is null
                || plan.Dir is null
                || plan.RunId is null
                || plan.Seed is null
                || plan.Classes is null
                || plan.ScreenedOut is null
                    ? null
                    : plan;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads an export document back.</summary>
    /// <param name="json">The document's text.</param>
    /// <returns>The document, or null when it is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    /// <remarks>Strict for the reason <see cref="ReadPlan"/> gives, and in the same shape.</remarks>
    internal static BatteryExportDocument? ReadExport(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            BatteryExportDocument? export = JsonSerializer.Deserialize(
                json,
                BatteryDocumentJson.Context.BatteryExportDocument);

            return export is null
                || export.RunId is null
                || export.Baseline is null
                || export.Handles is null
                    ? null
                    : export;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The markdown rendering that goes beside a <c>--report</c> aggregate.
    /// </summary>
    /// <param name="document">The aggregate.</param>
    /// <returns>The document as tables, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <remarks>
    /// <para>A second rendering of the same numbers and nothing else — no value appears here that is
    /// not in the JSON, which is what lets <see cref="BatteryLeakGuard"/> be run over both with one
    /// rule. The pair is kept among the maintainers' unpublished fidelity-battery records, where a
    /// reader opens the markdown and a later run diffs the JSON.</para>
    /// <para>The counts are formatted invariantly. A German runner writing <c>1.234</c> where an
    /// invariant one writes <c>1234</c> would make two runs of one population differ in their bytes,
    /// which is the property this whole front is built on.</para>
    /// </remarks>
    internal static string RenderMarkdown(BatteryAggregateDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var text = new StringBuilder();
        text.Append("# Local fidelity battery — ").Append(document.Dataset).Append(" — run ")
            .Append(document.RunId).Append("\n\n");
        text.Append("FS-13 §1.8. Counts only: this population has no ids, and no file of it is named")
            .Append(" anywhere in this document.\n\n");

        text.Append("## Population\n\n| measure | files |\n|---|---|\n");
        Row(text, "enumerated", document.Enumerated);
        Row(text, "in scope", document.InScope);
        Row(text, "macro-excluded", document.MacroExcluded);
        Row(text, "sampled", document.Sample);
        text.Append("| seed | `").Append(document.Seed).Append("` |\n");
        Row(text, "opened by Excel", document.Opened);
        Row(text, "not opened (HRN021)", document.Refused);
        Row(text, "export failures (HRN001)", document.Hrn001);
        text.Append('\n');

        Histogram(text, "## Population by class", "class", document.Classes);
        Codes(text, "## Sampled files the FS-12 §5 screen refused", "code", document.ScreenedOut);

        foreach (BatteryProfileAggregate profile in document.Profiles)
        {
            text.Append("## Profile `").Append(profile.Profile).Append("`\n\n");
            text.Append("| measure | value |\n|---|---|\n");
            Row(text, "scored", profile.Scored);
            Row(text, "band A", profile.Bands.A);
            Row(text, "band B", profile.Bands.B);
            Row(text, "band C", profile.Bands.C);
            Row(text, "band D", profile.Bands.D);
            text.Append("| acceptable | ")
                .Append(profile.AcceptablePct is { } pct
                    ? pct.ToString("0.0", CultureInfo.InvariantCulture) + " %"
                    : "— (nothing scored)")
                .Append(" |\n\n");

            Codes(text, "### Finding codes", "code", profile.FindingCodes);
            Exits(text, profile.RenderFailExitCodes);
            Codes(text, "### Warning codes", "code", profile.WarningCodes);
            Codes(text, "### Top failing construct classes", "feature id", profile.TopConstructs);
        }

        return Normalise(text.ToString());
    }

    private static void Row(StringBuilder text, string label, int value) =>
        text.Append("| ").Append(label).Append(" | ")
            .Append(value.ToString(CultureInfo.InvariantCulture)).Append(" |\n");

    private static void Histogram(
        StringBuilder text,
        string heading,
        string keyColumn,
        IReadOnlyList<BatteryClassCount> rows)
    {
        text.Append(heading).Append("\n\n| ").Append(keyColumn).Append(" | files |\n|---|---|\n");
        foreach (BatteryClassCount row in rows)
        {
            Row(text, row.Class, row.Files);
        }

        text.Append('\n');
    }

    private static void Codes(
        StringBuilder text,
        string heading,
        string keyColumn,
        IReadOnlyList<BatteryCodeCount> rows)
    {
        text.Append(heading).Append("\n\n| ").Append(keyColumn).Append(" | files |\n|---|---|\n");
        if (rows.Count == 0)
        {
            // An explicit row rather than an empty table: "none" is a measurement here, and a table
            // with no body reads as a section somebody forgot to fill in.
            text.Append("| (none) | 0 |\n");
        }

        foreach (BatteryCodeCount row in rows)
        {
            Row(text, row.Code, row.Files);
        }

        text.Append('\n');
    }

    private static void Exits(StringBuilder text, IReadOnlyList<BatteryExitCount> rows)
    {
        text.Append("### `C-RENDER-FAIL` by engine exit code\n\n| exit | files |\n|---|---|\n");
        if (rows.Count == 0)
        {
            text.Append("| (none) | 0 |\n");
        }

        foreach (BatteryExitCount row in rows)
        {
            Row(text, row.Exit, row.Files);
        }

        text.Append('\n');
    }

    private static string Normalise(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n') + "\n";
}
