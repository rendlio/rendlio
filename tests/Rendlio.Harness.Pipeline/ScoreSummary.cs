using System.Globalization;
using System.Text.Json;

namespace Rendlio.Harness.Pipeline;

/// <summary>One <c>findings[]</c> entry of a written <c>score.json</c>, as far as an aggregate reads it.</summary>
/// <param name="Code">FS-13 §3.1's finding code, verbatim.</param>
/// <param name="Detail">The free-text detail the step that recorded it wrote.</param>
internal sealed record ScoredFinding(string Code, string Detail);

/// <summary>
/// What FS-13 §5's aggregation reads back out of one written <c>score.json</c>: the run's identity
/// and its RUBRIC §6 verdict, and nothing else.
/// </summary>
/// <param name="CorpusId">FS-13 §3.1's <c>corpusId</c> — which file the document is about.</param>
/// <param name="Engine">Which engine produced the candidate, and at which version.</param>
/// <param name="Oracle">Which Excel build and channel produced the oracle.</param>
/// <param name="FontProfile">The FS-13 §2.5 profile the candidate was rendered under.</param>
/// <param name="RubricVersion">The version the verdict was computed under.</param>
/// <param name="Verdict">RUBRIC §6's band and §5's acceptance, as the document records them.</param>
/// <remarks>
/// <para><strong>A reader beside the writer and the validator, rather than a second parser.</strong>
/// <see cref="ScoreDocument"/> composes the document, <see cref="ScoreSchema"/> refuses one that does
/// not describe its own run, and this reads the six values §5.2's aggregate is built from. All three
/// spell the field names once, in <see cref="ScoreSchema.Fields"/> and its neighbours — a second
/// spelling in the aggregating project would be a document read by two parsers that could disagree,
/// which is the failure <c>FeatureRegistry</c> and <c>CompatReportFacts</c> both avoid the same way.
/// </para>
/// <para><strong>It reads a document the schema check has already accepted.</strong> The order is
/// not an optimisation: <see cref="ScoreSchema.Validate"/> proves every field present, in FS-13
/// §3.1's order, with the types the record gives them, so the reads below are typed and unguarded
/// past the parse. A caller that skipped the check would get <see langword="false"/> and a reason
/// here rather than a wrong number, which is why the reason exists at all.</para>
/// <para><strong>The verdict is read and not recomputed.</strong> <see cref="ScoreSchema"/> already
/// holds the document's band and acceptance to RUBRIC §6 and §5 over its own finding list, so a
/// second derivation here would be a second implementation of the rubric competing with the one the
/// document was written under. FS-13 §5 aggregates measurements; it does not re-judge files.</para>
/// </remarks>
internal sealed record ScoreSummary(
    string CorpusId,
    EngineInfo Engine,
    OracleInfo Oracle,
    string FontProfile,
    string RubricVersion,
    RubricVerdict Verdict)
{
    /// <summary>
    /// FS-13 §3.1's <c>findings[]</c>, as code and detail, in the document's own order.
    /// </summary>
    /// <value>One entry per finding; empty for a document that recorded none.</value>
    /// <remarks>
    /// <para>Read for FS-13 §1.8's aggregate, which reports a histogram of §3.1 codes by file count
    /// and splits <c>C-RENDER-FAIL</c> by the engine exit code its detail states. §5's export needs
    /// none of it — a scoreboard aggregates bands — which is why this is init-only rather than a
    /// seventh positional: the six above are the aggregate's inputs and are constructed together,
    /// and a reader that is not counting codes has nothing to say about a finding list.</para>
    /// <para>The detail travels with the code because the exit code has nowhere else to be: §3.1's
    /// <c>Finding</c> record carries severity, code, page, detail and region, and step 1 writes the
    /// exit code into the detail. Nothing else is read out of it, and §1.8's leak guard is what
    /// stops a detail reaching an aggregate whole.</para>
    /// </remarks>
    internal IReadOnlyList<ScoredFinding> Findings { get; init; } = [];

    /// <summary>
    /// Reads one written <c>score.json</c>.
    /// </summary>
    /// <param name="json">The document's text, as it was written.</param>
    /// <param name="summary">The values read, or null.</param>
    /// <param name="reason">Why it could not be read, or null on success.</param>
    /// <returns><see langword="true"/> when the document was read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    internal static bool TryRead(string json, out ScoreSummary? summary, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(json);

        summary = null;
        reason = null;

        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            reason = "it is not JSON — " + ex.Message;
            return false;
        }

        using (parsed)
        {
            try
            {
                summary = Read(parsed.RootElement);
                return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException
                or KeyNotFoundException
                or FormatException
                or OverflowException)
            {
                // The same wide-but-bounded catch ScoreSchema.Read takes, for the same reason: the
                // typed reads below are entitled to their types only because the schema check ran
                // first, and a caller that skipped it must get a reason rather than a stack trace.
                reason = "it does not have the shape FS-13 §3.1 gives a score.json — " + ex.Message;
                return false;
            }
        }
    }

    private static ScoreSummary Read(JsonElement root)
    {
        JsonElement engine = root.GetProperty("engine");
        JsonElement oracle = root.GetProperty("oracle");
        JsonElement verdict = root.GetProperty("verdict");

        string band = verdict.GetProperty(ScoreSchema.VerdictFields[0]).GetString()
            ?? throw new InvalidOperationException("verdict.band is null");

        if (band.Length != 1)
        {
            throw new FormatException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"verdict.band is '{band}', and RUBRIC §6's bands are one letter"));
        }

        return new ScoreSummary(
            root.GetProperty("corpusId").GetString()!,
            new EngineInfo(
                engine.GetProperty(ScoreSchema.EngineFields[0]).GetString()!,
                engine.GetProperty(ScoreSchema.EngineFields[1]).GetString()!),
            new OracleInfo(
                oracle.GetProperty(ScoreSchema.OracleFields[0]).GetString()!,
                oracle.GetProperty(ScoreSchema.OracleFields[1]).GetString()!),
            root.GetProperty("fontProfile").GetString()!,
            root.GetProperty("rubricVersion").GetString()!,
            new RubricVerdict(
                band[0],
                verdict.GetProperty(ScoreSchema.VerdictFields[1]).GetInt32(),
                verdict.GetProperty(ScoreSchema.VerdictFields[2]).GetInt32(),
                verdict.GetProperty(ScoreSchema.VerdictFields[3]).GetInt32(),
                verdict.GetProperty(ScoreSchema.VerdictFields[4]).GetBoolean()))
        {
            Findings = ReadFindings(root),
        };
    }

    /// <summary>The document's <c>findings[]</c>, as code and detail.</summary>
    /// <param name="root">The document's root object, already accepted by <see cref="ScoreSchema"/>.</param>
    /// <returns>One entry per finding, in the document's own order.</returns>
    /// <remarks>
    /// Typed and unguarded past the array itself, for the reason the class remarks give: the schema
    /// check has already proved each entry an object declaring <see cref="ScoreSchema.FindingFields"/>
    /// with the types §3.1 gives them, and a caller that skipped it gets this reader's reason rather
    /// than a wrong number.
    /// </remarks>
    private static List<ScoredFinding> ReadFindings(JsonElement root)
    {
        List<ScoredFinding> findings = [];
        foreach (JsonElement entry in root.GetProperty("findings").EnumerateArray())
        {
            findings.Add(new ScoredFinding(
                entry.GetProperty(ScoreSchema.FindingFields[1]).GetString()!,
                entry.GetProperty(ScoreSchema.FindingFields[3]).GetString()!));
        }

        return findings;
    }
}
