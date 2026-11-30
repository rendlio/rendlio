using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.Harness.Pipeline;

/// <summary>FS-13 §3.1's <c>EngineInfo</c>.</summary>
/// <param name="Name">The engine, as it names itself in its compat report.</param>
/// <param name="Version">Its version.</param>
internal sealed record EngineInfo(string Name, string Version);

/// <summary>FS-13 §3.1's <c>OracleInfo</c>.</summary>
/// <param name="ExcelBuild">The Excel build the oracle was exported under (FS-13 §2.3).</param>
/// <param name="Channel">Its update channel code.</param>
internal sealed record OracleInfo(string ExcelBuild, string Channel);

/// <summary>
/// FS-13 §3.1's <c>Finding</c>, whole — the shape a <c>score.json</c> carries.
/// </summary>
/// <param name="Severity">RUBRIC §3's band for <paramref name="Code"/>.</param>
/// <param name="Code">A member of FS-13 §3.1's closed set.</param>
/// <param name="Page">The 1-based page, or null for a finding about the whole file.</param>
/// <param name="Detail">What was measured.</param>
/// <param name="Region">Where, in points on a top-left origin, or null.</param>
/// <remarks>
/// <c>Severity</c> is a field here and a derived property on <see cref="PipelineFinding"/>, and the
/// difference is deliberate: inside the pipeline it must be impossible to record a code with the
/// wrong severity, and in the document it must be readable without a copy of RUBRIC §3. The
/// composer is the one place the two meet, and it takes the severity from
/// <see cref="FindingCodes.SeverityOf"/> rather than from anything a caller passes.
/// </remarks>
internal sealed record ScoreFinding(
    FindingSeverity Severity,
    string Code,
    int? Page,
    string Detail,
    RectPt? Region);

/// <summary>
/// FS-13 §3.1's <c>score.json</c>, field for field and in its order.
/// </summary>
/// <param name="SchemaVersion">Schema version of this document. <c>1</c>.</param>
/// <param name="CorpusId">The file, by its FS-13 §1.3 id — or a fixture id for a prepared pair.</param>
/// <param name="Engine">Which engine produced the candidate, and at which version.</param>
/// <param name="Oracle">Which Excel build and channel produced the oracle.</param>
/// <param name="FontProfile">The FS-13 §2.5 profile the candidate was rendered under.</param>
/// <param name="RubricVersion">
/// The version <c>docs/RUBRIC.md</c> states, read from its header at run time
/// (<see cref="RubricDocument"/>) and never hard-coded.
/// </param>
/// <param name="Pages">Step 3's two counts.</param>
/// <param name="SsimPerPage">Step 4's per-page global SSIM, in page order.</param>
/// <param name="TextDiffs">Step 5's token-level differences, page-major.</param>
/// <param name="Findings">Every finding, in the order the steps recorded them.</param>
/// <param name="Verdict">
/// RUBRIC §6's band and §5's acceptance, derived from <paramref name="Findings"/>.
/// </param>
/// <param name="WorstFindings">
/// Up to ten of <paramref name="Findings"/>, ordered CRITICAL &gt; MAJOR &gt; MINOR then by page.
/// </param>
internal sealed record ScoreJson(
    int SchemaVersion,
    string CorpusId,
    EngineInfo Engine,
    OracleInfo Oracle,
    string FontProfile,
    string RubricVersion,
    PageCounts Pages,
    IReadOnlyList<double> SsimPerPage,
    IReadOnlyList<TextDiff> TextDiffs,
    IReadOnlyList<ScoreFinding> Findings,
    RubricVerdict Verdict,
    IReadOnlyList<ScoreFinding> WorstFindings);

/// <summary>
/// Everything a <c>score.json</c> needs that the two documents cannot supply — the run's own
/// identity.
/// </summary>
/// <param name="Engine">FS-13 §3 step 1's record of which engine ran.</param>
/// <param name="Oracle">The baseline the oracle came out of, from its <c>&lt;id&gt;.oracle.json</c>.</param>
/// <param name="FontProfile">The §2.5 profile, by name: <c>ms-fonts</c> or <c>ofl-only</c>.</param>
internal sealed record ScoreRunPins(EngineInfo Engine, OracleInfo Oracle, string FontProfile);

/// <summary>
/// Source-generated serialization for the two artefacts FS-13 §3 step 6 writes.
/// </summary>
/// <remarks>
/// Source generation rather than reflection, for <c>HarnessReports</c>' reason: the emitted property
/// set is fixed at compile time, so a field disappearing from a document its consumers read is a
/// compile-time change rather than a silent one. Enums are written as their names — which are
/// FS-13 §3.1's own identifiers, <c>Critical</c> and <c>NumericMismatch</c> and the rest — so the
/// document spells what the schema sketch spells.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(ScoreJson))]
[JsonSerializable(typeof(AdjudicationReport))]
internal sealed partial class ScoreDocumentJson : JsonSerializerContext
{
    /// <summary>The single configured instance.</summary>
    internal static ScoreDocumentJson Context => Default;
}

/// <summary>
/// FS-13 §3 step 6 — compose the <c>score.json</c> a run's measurements entitle it to, and render
/// it.
/// </summary>
/// <remarks>
/// <para><strong>Composed, never asserted.</strong> Every field below is read off the run state or
/// off the run's pins; nothing here decides anything a step did not measure.
/// <see cref="ScoreJson.Verdict"/> in particular is RUBRIC §6 applied to the finding list in the
/// same document, so a reader can recompute the band from the evidence beside it — which is what
/// RUBRIC §1.3 asks of everything a verdict cites.</para>
/// <para><strong>The authority is a parameter because the gate is structural.</strong> No fidelity
/// result over a corpus file may be produced or circulated while RUBRIC §12 is unsigned (it was
/// signed on 2026-11-27, RE-1144, and the parameter is what makes that a value rather than a
/// memory). A <see cref="ScoringAuthority"/> can only come out
/// of <see cref="RubricSignatureGate.Check"/>, so there is no path from a corpus file to a composed
/// document that does not pass it, and the rubric version the document records is the one the gate
/// read out of <c>docs/RUBRIC.md</c>.</para>
/// <para><strong>Rendering and writing are separate, and the isolation guard sits between
/// them.</strong> This project knows nothing about the confidential tier — <c>ConfidentialIsolation</c>
/// is <c>tests/Rendlio.Harness.Cli</c>'s, because FS-13 §1.6 is about what leaves a run — so this
/// hands back bytes and the verb that writes them checks them first, exactly as it does for the
/// intake and coverage reports.</para>
/// </remarks>
internal static class ScoreDocument
{
    /// <summary>The schema version FS-13 §3.1 fixes.</summary>
    internal const int SchemaVersion = 1;

    /// <summary>FS-13 §3 step 6: "<c>worstFindings</c> = up to 10 findings".</summary>
    internal const int WorstFindingsLimit = 10;

    /// <summary>The file name FS-13 §1.2 gives the document in a run directory.</summary>
    internal const string FileName = "score.json";

    /// <summary>
    /// Composes one file's <c>score.json</c> from its run state.
    /// </summary>
    /// <param name="authority">The permission to score, and the rubric version to record.</param>
    /// <param name="pins">The run's own identity: engine, oracle baseline, font profile.</param>
    /// <param name="state">The run state, after steps 1–5 and, where it ran, step 4.</param>
    /// <param name="ct">Cancellation, observed while classifying.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static ScoreJson Compose(
        ScoringAuthority authority,
        ScoreRunPins pins,
        DiffPipelineState state,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(authority);
        ArgumentNullException.ThrowIfNull(pins);
        ArgumentNullException.ThrowIfNull(state);

        IReadOnlyList<PipelineFinding> classified = RubricClassifier.Classify(state, ct);
        ScoreFinding[] findings = [.. classified.Select(Convert)];

        return new ScoreJson(
            SchemaVersion,
            state.CorpusId,
            pins.Engine,
            pins.Oracle,
            pins.FontProfile,
            authority.RubricVersion,
            state.Pages ?? UncountedPages,

            // FS-13 §3.1 types this IReadOnlyList<double>, and an empty list is what a run that
            // stopped before step 4 carries. A run that reached step 4 and met a page admitting no
            // SSIM window has no shape in §3.1 to say so (OPEN-24), so it composes the same empty
            // list — and HRN010 refuses that document, because the only stop that reaches step 6
            // with a page counted is step 3's and it records a C-PAGE-COUNT this one has not got.
            // UnmeasuredPages is the page-by-page half the bytes cannot carry.
            state.Regions?.SsimPerPage ?? [],
            state.TextDiffs,
            findings,
            RubricVerdict.From(classified),
            Worst(findings));
    }

    /// <summary>Renders a document.</summary>
    /// <param name="score">The document.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="score"/> is null.</exception>
    internal static string Render(ScoreJson score)
    {
        ArgumentNullException.ThrowIfNull(score);

        return Normalise(JsonSerializer.Serialize(score, ScoreDocumentJson.Context.ScoreJson));
    }

    /// <summary>Renders a review report.</summary>
    /// <param name="report">The report.</param>
    /// <returns>Indented JSON, LF endings, one trailing newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    internal static string Render(AdjudicationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return Normalise(
            JsonSerializer.Serialize(report, ScoreDocumentJson.Context.AdjudicationReport));
    }

    /// <summary>
    /// FS-13 §3 step 6's <c>worstFindings</c>: up to ten, CRITICAL &gt; MAJOR &gt; MINOR then by page.
    /// </summary>
    /// <param name="findings">Every finding, in the order the steps recorded them.</param>
    /// <returns>The worst ten, or fewer.</returns>
    /// <remarks>
    /// <para>A file-level finding — one with no page — sorts ahead of every paged finding of the same
    /// severity. <c>C-RENDER-FAIL</c> and <c>C-PAGE-COUNT</c> are the two that arrive that way, and
    /// both are the whole story of the file they are on; a list that buried either behind page 1's
    /// findings would put the headline last.</para>
    /// <para>The sort is stable over the input order, so two findings of one severity on one page
    /// keep the order their steps recorded them in. Determinism is a product feature (FS-00 §3 R4)
    /// and this list is what an auto-filed regression issue quotes (FS-13 §4.2), so two runs over
    /// one file must quote the same ten in the same order.</para>
    /// </remarks>
    internal static IReadOnlyList<ScoreFinding> Worst(IReadOnlyList<ScoreFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);

        return
        [
            .. findings
                .OrderBy(static finding => (int)finding.Severity)
                .ThenBy(static finding => finding.Page ?? int.MinValue)
                .Take(WorstFindingsLimit),
        ];
    }

    /// <summary>
    /// The page counts a file that never reached step 3 carries.
    /// </summary>
    /// <remarks>
    /// FS-13 §3 steps 1 and 2 both emit a <c>score.json</c> for a file that stopped before anything
    /// was counted, and §3.1's <c>Pages</c> is not nullable. Zero is not a measurement here and the
    /// FS says so in §3.1; what says which document did not come out is the <c>C-RENDER-FAIL</c>
    /// beside it — from step 1, naming the engine's exit code, and from step 2, naming the side that
    /// did not rasterise and its <c>HRN004</c>.
    /// </remarks>
    private static PageCounts UncountedPages { get; } = new(0, 0);

    /// <summary>
    /// Every page step 4 could not measure, one clause each — the fact FS-13 §3.1 has no field for.
    /// </summary>
    /// <param name="state">The run state, after step 4.</param>
    /// <returns>
    /// One line per unmeasurable page, in page order. Empty when every page was measured, and empty
    /// when step 4 never ran.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    /// <remarks>
    /// <para><strong>Why this is not in the document.</strong> §3.1 types <c>SsimPerPage</c> as
    /// <c>IReadOnlyList&lt;double&gt;</c>, which has no way to say "this page has no measurement":
    /// step 4 hands step 6 a null list when any page admits no window — a page under 11 px in either
    /// axis, about 5.3 pt at 150 dpi — rather than inventing a value for it or shortening the list
    /// and misaligning every page after it. So the composed field is <c>[]</c>, <c>ScoreSchema</c>
    /// refuses that document under HRN010, and this is what the verb prints beside the refusal:
    /// which page it was and how many window positions it admitted. FS-13 OPEN-24 owns the missing
    /// shape.</para>
    /// <para><strong>The refusal is not a coincidence this method relies on.</strong> A line comes
    /// back only for a state step 4 ran over; step 4 runs only when no §3 stop fired; a run with no
    /// stop carries no <c>C-PAGE-COUNT</c>; and that is exactly what <c>ScoreSchema</c>'s
    /// <c>Measured</c> refuses an empty <c>ssimPerPage</c> for. So the two always arrive together
    /// and the fact is never recorded nowhere.</para>
    /// <para>Not a finding, and deliberately: a page nobody could measure is not a visible
    /// difference, and §3.1's code set is closed. Not a zero either — RUBRIC §4's floor is a
    /// comparison and a page with no measurement is on neither side of it.</para>
    /// </remarks>
    internal static IReadOnlyList<string> UnmeasuredPages(DiffPipelineState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (state.Regions is not { } measured)
        {
            return [];
        }

        return
        [
            .. measured.Pages
                .Where(static page => page.Ssim is null)
                .Select(static page => string.Create(
                    CultureInfo.InvariantCulture,
                    $"page {page.Page} admits no SSIM window ({page.Windows} window position(s)), "
                        + $"so FS-13 §3.1's ssimPerPage carries no value for any page (OPEN-24)")),
        ];
    }

    /// <summary>FS-13 §3.1's <c>Finding</c> from the pipeline's.</summary>
    /// <param name="finding">The pipeline's finding.</param>
    /// <returns>The document's.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="finding"/> is null.</exception>
    /// <remarks>
    /// Internal rather than private because <c>harness rebaseline</c> orders its review rows'
    /// findings through <see cref="Worst"/>, which takes this shape: FS-13 §2.4 step 3 runs the same
    /// §3 pipeline, so its report has to order findings by the same rule a <c>score.json</c> does,
    /// and two implementations of "CRITICAL &gt; MAJOR &gt; MINOR then by page" would be one too many.
    /// </remarks>
    internal static ScoreFinding Finding(PipelineFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);

        return Convert(finding);
    }

    private static ScoreFinding Convert(PipelineFinding finding) => new(
        finding.Severity,
        finding.Code,
        finding.Page,
        finding.Detail,
        finding.Region);

    private static string Normalise(string json) =>
        json.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
}

/// <summary>
/// FS-13 HRN010 — the post-emit self-check every <c>score.json</c> is held to.
/// </summary>
/// <remarks>
/// <para><strong>Why a written document is re-read rather than an object inspected.</strong>
/// HRN010's row is "score.json schema validation failed for {id}: {reason}", and its "When" column
/// is "Post-emit self-check". The document is what a scoreboard, a nightly gate and a reviewer
/// consume, so the thing that has to be valid is the bytes — a check over the record the serializer
/// was handed would pass on a run whose serializer dropped a field.</para>
/// <para><strong>What it checks is the schema and the arithmetic, not the measurements.</strong>
/// Every field of FS-13 §3.1 present, in its order, with nothing extra; every code in the closed
/// set; every severity the one RUBRIC §3 gives its code; the verdict's four counts equal to the
/// finding list's, and its band and acceptance equal to RUBRIC §6 and §5 over those counts;
/// <c>worstFindings</c> the ten worst of <c>findings</c> themselves, in FS-13 §3 step 6's order; and
/// an <c>ssimPerPage</c> that is empty only for a file that stopped before step 4. Those are the
/// properties a reader of the document is entitled to assume without recomputing the run — and each
/// of them is a way a composer could go wrong silently.</para>
/// <para><strong>It cannot check whether the numbers are right.</strong> Nothing here re-measures an
/// SSIM: that is what the fixtures are for.</para>
/// </remarks>
internal static class ScoreSchema
{
    /// <summary>FS-13 §3.1's keys, in the order the record declares them.</summary>
    internal static readonly string[] Fields =
    [
        "schemaVersion",
        "corpusId",
        "engine",
        "oracle",
        "fontProfile",
        "rubricVersion",
        "pages",
        "ssimPerPage",
        "textDiffs",
        "findings",
        "verdict",
        "worstFindings",
    ];

    /// <summary>The keys of <c>engine</c>.</summary>
    internal static readonly string[] EngineFields = ["name", "version"];

    /// <summary>The keys of <c>oracle</c>.</summary>
    internal static readonly string[] OracleFields = ["excelBuild", "channel"];

    /// <summary>The keys of <c>pages</c>.</summary>
    internal static readonly string[] PageFields = ["oracle", "candidate"];

    /// <summary>The keys of a <c>findings</c> entry.</summary>
    internal static readonly string[] FindingFields = ["severity", "code", "page", "detail", "region"];

    /// <summary>The keys of a <c>textDiffs</c> entry.</summary>
    internal static readonly string[] TextDiffFields =
        ["page", "kind", "oracleText", "candidateText", "oracleBox"];

    /// <summary>The keys of <c>verdict</c>.</summary>
    internal static readonly string[] VerdictFields =
        ["band", "criticals", "majors", "minors", "acceptable"];

    /// <summary>The keys of a rectangle.</summary>
    internal static readonly string[] RectFields = ["leftPt", "topPt", "widthPt", "heightPt"];

    /// <summary>
    /// Validates one written document.
    /// </summary>
    /// <param name="json">The document's text, as it was written.</param>
    /// <param name="corpusId">The id HRN010's message names.</param>
    /// <returns>The HRN010 diagnostic, or null when the document is valid.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static HarnessDiagnostic? Validate(string json, string corpusId)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(corpusId);

        string? reason = Read(json);

        return reason is null
            ? null
            : new HarnessDiagnostic(Hrn.ScoreSchemaInvalid, Hrn.ScoreSchemaInvalid.Format(corpusId, reason));
    }

    /// <summary>
    /// The first thing wrong with a document, or null — with every way of reading it wrongly caught.
    /// </summary>
    /// <param name="json">The document's text.</param>
    /// <returns>The reason, in one clause.</returns>
    /// <remarks>
    /// The reads below are typed — <c>GetInt32</c> on a field the shape check only proved present —
    /// and a document whose <c>schemaVersion</c> is a string would throw out of a self-check whose
    /// whole job is to turn a bad document into a diagnostic. So a throw is a reason like any other.
    /// The wide catch is deliberate and bounded to this one function.
    /// </remarks>
    private static string? Read(string json)
    {
        try
        {
            return Check(json);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or OverflowException)
        {
            return "a field does not hold the type FS-13 §3.1 gives it — " + ex.Message;
        }
    }

    /// <summary>The first thing wrong with a document, or null.</summary>
    /// <param name="json">The document's text.</param>
    /// <returns>The reason, in one clause.</returns>
    private static string? Check(string json)
    {
        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return "it is not JSON — " + ex.Message;
        }

        using (parsed)
        {
            JsonElement root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return "the document is not an object";
            }

            if (Shape(root, Fields, "the document") is { } shape)
            {
                return shape;
            }

            if (root.GetProperty("schemaVersion").GetInt32() != ScoreDocument.SchemaVersion)
            {
                return "schemaVersion is not "
                    + ScoreDocument.SchemaVersion.ToString(CultureInfo.InvariantCulture);
            }

            foreach ((string field, string[] keys) in new[]
            {
                ("engine", EngineFields),
                ("oracle", OracleFields),
                ("pages", PageFields),
                ("verdict", VerdictFields),
            })
            {
                if (Shape(root.GetProperty(field), keys, field) is { } nested)
                {
                    return nested;
                }
            }

            foreach (string field in new[] { "corpusId", "fontProfile", "rubricVersion" })
            {
                if (string.IsNullOrWhiteSpace(root.GetProperty(field).GetString()))
                {
                    return field + " is empty";
                }
            }

            // Findings ahead of Measured: the last of these reads the entries' severities, and
            // it may only do that once they have been proved to be findings at all.
            return Pages(root) ?? Ssim(root) ?? Diffs(root) ?? Findings(root) ?? Measured(root);
        }
    }

    /// <summary>Whether an object declares exactly the keys it must, in order.</summary>
    /// <param name="element">The object.</param>
    /// <param name="fields">The keys it must declare.</param>
    /// <param name="what">What to call it in the reason.</param>
    /// <returns>The reason, or null.</returns>
    private static string? Shape(JsonElement element, string[] fields, string what)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return what + " is not an object";
        }

        string[] present = [.. element.EnumerateObject().Select(static property => property.Name)];

        return present.SequenceEqual(fields, StringComparer.Ordinal)
            ? null
            : what + " declares [" + string.Join(", ", present) + "] and FS-13 §3.1 declares ["
                + string.Join(", ", fields) + "]";
    }

    private static string? Pages(JsonElement root)
    {
        JsonElement pages = root.GetProperty("pages");

        return pages.GetProperty("oracle").GetInt32() < 0 || pages.GetProperty("candidate").GetInt32() < 0
            ? "pages carries a negative count"
            : null;
    }

    private static string? Ssim(JsonElement root)
    {
        JsonElement ssim = root.GetProperty("ssimPerPage");
        if (ssim.ValueKind != JsonValueKind.Array)
        {
            return "ssimPerPage is not an array";
        }

        int candidatePages = root.GetProperty("pages").GetProperty("candidate").GetInt32();
        int length = ssim.GetArrayLength();

        // Empty is the shape of a run that never reached step 4 — FS-13 §3 steps 1-3 all stop that
        // way, and spec/fixtures/HARNESS/harness-pagecount-mismatch commits it; `Measured` is what
        // holds it to that. A non-empty list has to be one value per page, or every reader that
        // indexes it by page is reading the wrong one.
        if (length != 0 && length != candidatePages)
        {
            return "ssimPerPage has " + length.ToString(CultureInfo.InvariantCulture)
                + " entr(y/ies) for " + candidatePages.ToString(CultureInfo.InvariantCulture)
                + " candidate page(s)";
        }

        foreach (JsonElement page in ssim.EnumerateArray())
        {
            if (page.ValueKind != JsonValueKind.Number)
            {
                return "ssimPerPage carries a non-numeric entry";
            }

            double value = page.GetDouble();
            if (double.IsNaN(value) || value < -1.0 || value > 1.0)
            {
                return "ssimPerPage carries " + value.ToString("0.#####", CultureInfo.InvariantCulture)
                    + ", which is outside SSIM's [-1, 1]";
            }
        }

        return null;
    }

    private static string? Diffs(JsonElement root)
    {
        JsonElement diffs = root.GetProperty("textDiffs");
        if (diffs.ValueKind != JsonValueKind.Array)
        {
            return "textDiffs is not an array";
        }

        string[] kinds = [.. Enum.GetNames<TextDiffKind>()];

        foreach (JsonElement diff in diffs.EnumerateArray())
        {
            if (Shape(diff, TextDiffFields, "a textDiffs entry") is { } shape)
            {
                return shape;
            }

            string? kind = diff.GetProperty("kind").GetString();
            if (kind is null || !kinds.Contains(kind, StringComparer.Ordinal))
            {
                return "textDiffs carries kind '" + (kind ?? "null")
                    + "', which is not one of FS-13 §3.1's TextDiffKind";
            }

            if (Rect(diff.GetProperty("oracleBox"), "a textDiffs entry's oracleBox") is { } box)
            {
                return box;
            }
        }

        return null;
    }

    private static string? Findings(JsonElement root)
    {
        JsonElement findings = root.GetProperty("findings");
        JsonElement worst = root.GetProperty("worstFindings");

        if (findings.ValueKind != JsonValueKind.Array || worst.ValueKind != JsonValueKind.Array)
        {
            return "findings and worstFindings are not both arrays";
        }

        var counts = new Dictionary<FindingSeverity, int>
        {
            [FindingSeverity.Critical] = 0,
            [FindingSeverity.Major] = 0,
            [FindingSeverity.Minor] = 0,
        };

        foreach (JsonElement finding in findings.EnumerateArray())
        {
            (FindingSeverity severity, string? failure) = Entry(finding);
            if (failure is not null)
            {
                return failure;
            }

            counts[severity]++;
        }

        foreach (JsonElement finding in worst.EnumerateArray())
        {
            (_, string? failure) = Entry(finding);
            if (failure is not null)
            {
                return "worstFindings: " + failure;
            }
        }

        return Verdict(root, counts) ?? Order(findings, worst);
    }

    /// <summary>One findings entry's shape and severity.</summary>
    /// <param name="finding">The entry.</param>
    /// <returns>Its severity, or the reason it is not one.</returns>
    private static (FindingSeverity Severity, string? Failure) Entry(JsonElement finding)
    {
        if (Shape(finding, FindingFields, "a findings entry") is { } shape)
        {
            return (FindingSeverity.Minor, shape);
        }

        string? code = finding.GetProperty("code").GetString();
        if (code is null || !FindingCodes.All.Contains(code, StringComparer.Ordinal))
        {
            return (
                FindingSeverity.Minor,
                "findings carries code '" + (code ?? "null")
                    + "', which is not in FS-13 §3.1's closed set");
        }

        string? severity = finding.GetProperty("severity").GetString();
        FindingSeverity expected = FindingCodes.SeverityOf(code);
        if (!string.Equals(severity, expected.ToString(), StringComparison.Ordinal))
        {
            return (
                expected,
                code + " is recorded as " + (severity ?? "null") + " and RUBRIC §3 gives it "
                    + expected.ToString());
        }

        if (string.IsNullOrWhiteSpace(finding.GetProperty("detail").GetString()))
        {
            return (expected, code + " carries no detail");
        }

        return (expected, Rect(finding.GetProperty("region"), code + "'s region"));
    }

    private static string? Verdict(JsonElement root, Dictionary<FindingSeverity, int> counts)
    {
        JsonElement verdict = root.GetProperty("verdict");

        int criticals = verdict.GetProperty("criticals").GetInt32();
        int majors = verdict.GetProperty("majors").GetInt32();
        int minors = verdict.GetProperty("minors").GetInt32();

        if (criticals != counts[FindingSeverity.Critical]
            || majors != counts[FindingSeverity.Major]
            || minors != counts[FindingSeverity.Minor])
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"verdict counts {criticals}/{majors}/{minors} and the findings are "
                    + $"{counts[FindingSeverity.Critical]}/{counts[FindingSeverity.Major]}/"
                    + $"{counts[FindingSeverity.Minor]} (CRITICAL/MAJOR/MINOR)");
        }

        // Recomputed from the counts the document itself carries, through the same function the
        // composer used. Not a second copy of RUBRIC §6: a second copy could agree with a wrong
        // composer, and this catches a document whose band was edited after it was written.
        string? band = verdict.GetProperty("band").GetString();
        bool acceptable = verdict.GetProperty("acceptable").GetBoolean();
        var recomputed = RubricVerdict.From(Stand(counts));

        if (!string.Equals(band, recomputed.Band.ToString(), StringComparison.Ordinal))
        {
            return "verdict.band is '" + (band ?? "null") + "' and RUBRIC §6 gives '"
                + recomputed.Band + "'";
        }

        return acceptable == recomputed.Acceptable
            ? null
            : "verdict.acceptable is " + (acceptable ? "true" : "false") + " and RUBRIC §5 gives "
                + (recomputed.Acceptable ? "true" : "false");
    }

    /// <summary>
    /// One stand-in finding per counted finding, so RUBRIC §6 can be recomputed from counts alone.
    /// </summary>
    /// <param name="counts">The three severities' counts.</param>
    /// <returns>A finding list with the same shape.</returns>
    private static List<PipelineFinding> Stand(Dictionary<FindingSeverity, int> counts)
    {
        List<PipelineFinding> stand = [];

        foreach ((FindingSeverity severity, string code) in new[]
        {
            (FindingSeverity.Critical, FindingCodes.PageCount),
            (FindingSeverity.Major, FindingCodes.SsimFloor),
            (FindingSeverity.Minor, FindingCodes.Drift),
        })
        {
            for (int index = 0; index < counts[severity]; index++)
            {
                stand.Add(new PipelineFinding(code, null, "counted"));
            }
        }

        return stand;
    }

    private static string? Order(JsonElement findings, JsonElement worst)
    {
        int length = worst.GetArrayLength();
        int total = findings.GetArrayLength();

        if (length > ScoreDocument.WorstFindingsLimit)
        {
            return "worstFindings carries " + length.ToString(CultureInfo.InvariantCulture)
                + " entries and FS-13 §3 step 6 allows "
                + ScoreDocument.WorstFindingsLimit.ToString(CultureInfo.InvariantCulture);
        }

        if (length != Math.Min(total, ScoreDocument.WorstFindingsLimit))
        {
            return "worstFindings is short: " + length.ToString(CultureInfo.InvariantCulture)
                + " of " + total.ToString(CultureInfo.InvariantCulture) + " finding(s)";
        }

        (int Severity, int Page) previous = (int.MinValue, int.MinValue);

        foreach (JsonElement finding in worst.EnumerateArray())
        {
            int severity = (int)FindingCodes.SeverityOf(finding.GetProperty("code").GetString()!);
            int page = finding.GetProperty("page").ValueKind == JsonValueKind.Number
                ? finding.GetProperty("page").GetInt32()
                : int.MinValue;

            if (severity < previous.Severity || (severity == previous.Severity && page < previous.Page))
            {
                return "worstFindings is not ordered CRITICAL > MAJOR > MINOR then by page";
            }

            previous = (severity, page);
        }

        return Members(findings, worst);
    }

    /// <summary>
    /// Whether <c>worstFindings</c> holds the findings FS-13 §3 step 6's order picks, and not merely
    /// some findings in an order that happens to be monotone.
    /// </summary>
    /// <param name="findings">The document's <c>findings</c>.</param>
    /// <param name="worst">Its <c>worstFindings</c>.</param>
    /// <returns>The reason, or null.</returns>
    /// <remarks>
    /// The check above is monotonicity, which ten correctly ordered MINORs satisfy while a CRITICAL
    /// sits unquoted in <c>findings</c> — and <c>worstFindings</c> is the list an auto-filed
    /// regression issue quotes (FS-13 §4.2), so a document that buried the headline would read as a
    /// clean one. This applies <see cref="ScoreDocument.Worst"/>'s own ordering to the document's own
    /// findings, so membership and precedence are checked together rather than the sort restated.
    /// </remarks>
    private static string? Members(JsonElement findings, JsonElement worst)
    {
        string[] expected =
        [
            .. findings.EnumerateArray()
                .Select(static finding => (
                    Severity: (int)FindingCodes.SeverityOf(finding.GetProperty("code").GetString()!),
                    Page: Paged(finding),
                    Key: Identity(finding)))
                .OrderBy(static entry => entry.Severity)
                .ThenBy(static entry => entry.Page)
                .Take(ScoreDocument.WorstFindingsLimit)
                .Select(static entry => entry.Key),
        ];

        string[] present = [.. worst.EnumerateArray().Select(Identity)];

        for (int index = 0; index < present.Length; index++)
        {
            if (!string.Equals(present[index], expected[index], StringComparison.Ordinal))
            {
                return "worstFindings[" + index.ToString(CultureInfo.InvariantCulture) + "] is "
                    + present[index] + " and FS-13 §3 step 6's ten worst put " + expected[index]
                    + " there";
            }
        }

        return null;
    }

    /// <summary>One findings entry, as identity for the comparison above.</summary>
    /// <param name="finding">The entry.</param>
    /// <returns>Its code, page and detail in one string.</returns>
    private static string Identity(JsonElement finding) =>
        "'" + finding.GetProperty("code").GetString() + "' on page " + Named(finding) + " ("
            + finding.GetProperty("detail").GetString() + ")";

    /// <summary>One findings entry's page, sorting a file-level finding first.</summary>
    /// <param name="finding">The entry.</param>
    /// <returns>The page, or <see cref="int.MinValue"/>.</returns>
    /// <remarks><see cref="ScoreDocument.Worst"/>'s own <c>Page ?? int.MinValue</c>.</remarks>
    private static int Paged(JsonElement finding) =>
        finding.GetProperty("page").ValueKind == JsonValueKind.Number
            ? finding.GetProperty("page").GetInt32()
            : int.MinValue;

    /// <summary>One findings entry's page, as a message names it.</summary>
    /// <param name="finding">The entry.</param>
    /// <returns>The page number, or a dash.</returns>
    private static string Named(JsonElement finding) =>
        finding.GetProperty("page").ValueKind == JsonValueKind.Number
            ? finding.GetProperty("page").GetInt32().ToString(CultureInfo.InvariantCulture)
            : "-";

    /// <summary>
    /// FS-13 §3.1's <c>ssimPerPage</c> is empty only for a file that stopped before step 4.
    /// </summary>
    /// <param name="root">The document.</param>
    /// <returns>The reason, or null.</returns>
    /// <remarks>
    /// <para><strong>What this catches.</strong> Step 4 hands step 6 no per-page list at all when any
    /// one page admits no SSIM window, and §3.1's field type has no way to say which page that was
    /// (FS-13 OPEN-24). Composed as <c>[]</c> that document is byte-identical to one from a file that
    /// never reached step 4 — same empty list, no finding, nothing naming the page — so a page nobody
    /// could measure would score its file band A in a document a scoreboard and a nightly gate
    /// read.</para>
    /// <para><strong>Why it is decidable from the bytes.</strong> Exactly one FS-13 §3 stop reaches
    /// step 6 having counted a page: step 3's, which compares the two page counts and records
    /// <c>C-PAGE-COUNT</c>. Steps 1 and 2 stop before anything is counted and carry <c>pages</c>
    /// <c>{0, 0}</c>, which the count guard below lets through without reading a finding at all. So
    /// an empty list beside a counted candidate page and no <c>C-PAGE-COUNT</c> describes a run that
    /// cannot exist, and HRN010 — a post-emit self-check — is where a document that cannot describe
    /// its own run is refused.</para>
    /// <para><strong>Why not "carries no CRITICAL".</strong> That was this rule's first form, and it
    /// reads a severity as a proxy for a step — which the pipeline's own order breaks.
    /// <see cref="DiffPipeline.RunAsync"/> performs steps 1–3 <em>and step 5</em>, and
    /// <see cref="RegionAnalysis.Run"/> runs after it, so a step-5 <c>C-TEXT-NUM</c> sits in the
    /// findings while step 4 measures. A file with a numeric typo and one page too small to measure
    /// would then carry a CRITICAL, an empty list and a lost measurement at once, and the document
    /// would assert a stop while exhibiting the step that stop precludes. The code names the step;
    /// the severity does not.</para>
    /// <para><strong>And so the page is always named.</strong>
    /// <see cref="ScoreDocument.UnmeasuredPages"/> yields a line only for a state
    /// <c>RegionAnalysis</c> ran over, step 4 runs only when no §3 stop fired (each stop puts
    /// <c>DiffStep.RegionAnalysis</c> in <c>StepsSkipped</c>), and a run with no stop carries no
    /// <c>C-PAGE-COUNT</c> — so every document that has an unmeasurable page to name is refused
    /// here. The stderr half of the record and the refusal are one event rather than two that
    /// coincide.</para>
    /// </remarks>
    private static string? Measured(JsonElement root)
    {
        if (root.GetProperty("ssimPerPage").GetArrayLength() != 0)
        {
            return null;
        }

        int candidatePages = root.GetProperty("pages").GetProperty("candidate").GetInt32();
        if (candidatePages == 0)
        {
            return null;
        }

        // Either of step 3's two codes. The per-sheet one (FS-13 §3 step 3, amended 2026-11-27) is
        // the stop a run takes when the totals agree and a sheet's counts do not — so a document
        // carrying it and an empty ssimPerPage is a stopped run, not a lost measurement, and a
        // predicate reading only C-PAGE-COUNT would refuse exactly the file the amendment exists to
        // report.
        bool stopped = root.GetProperty("findings").EnumerateArray().Any(static finding =>
            finding.GetProperty("code").GetString() is { } code
            && (string.Equals(code, FindingCodes.PageCount, StringComparison.Ordinal)
                || string.Equals(code, FindingCodes.SheetPageCount, StringComparison.Ordinal)));

        return stopped
            ? null
            : "ssimPerPage is empty for a file that counted "
                + candidatePages.ToString(CultureInfo.InvariantCulture)
                + " candidate page(s) and carries neither a " + FindingCodes.PageCount
                + " nor a " + FindingCodes.SheetPageCount
                + " finding: FS-13 §3.1's empty list is the shape of a run that stopped before"
                + " step 4, the only such stop that counts pages is step 3's, and it records one of"
                + " those two codes (OPEN-24)";
    }

    /// <summary>A rectangle's shape, or null when it is absent or well formed.</summary>
    /// <param name="element">The value.</param>
    /// <param name="what">What to call it in the reason.</param>
    /// <returns>The reason, or null.</returns>
    private static string? Rect(JsonElement element, string what) =>
        element.ValueKind == JsonValueKind.Null ? null : Shape(element, RectFields, what);
}
