using System.Globalization;
using System.Text.Json;

namespace Rendlio.Playground.Samples;

/// <summary>
/// What one report says, and the checks a sample's report has to pass before its assets may be
/// published.
/// </summary>
/// <remarks>
/// <para>The report is served <b>verbatim</b>: <c>schemas/compat-report.v1.schema.json</c> is the
/// engine lane's file, the gallery's <c>reportUrl</c> points at exactly the bytes the CLI wrote,
/// and nothing here rewrites them. This type only reads, and refuses.</para>
/// <para>Four refusals, and each of them would otherwise reach the public site. A report that does
/// not validate is a report a consumer cannot parse. A report whose <c>result</c> disagrees with
/// the process exit code tells the two halves of the pipeline different stories (FS-09 §4 derives
/// both from one ladder). A convert that reported <c>unsupported-content</c> is a curated sample
/// showcasing something the engine cannot do.</para>
/// <para>The parsed document is not kept. Only these few members are ever read, so holding a
/// <see cref="JsonDocument"/> open for the length of a run would be a lifetime to manage for
/// nothing.</para>
/// </remarks>
/// <param name="ExitCode"><c>result.exitCode</c>.</param>
/// <param name="Status"><c>result.status</c>.</param>
/// <param name="WarningCodes"><c>warnings[].code</c>, in document order.</param>
/// <param name="Pages">
/// <c>pages.count</c>. Read for one reason: C3's <c>--pages</c> selection is clamped to it, because
/// FS-10 OPEN-10 refuses a selection naming a page the document has not got — see
/// <see cref="Invocations.ThumbnailPages"/>.
/// </param>
/// <param name="DeclaresStub">
/// Whether the free-form <c>options</c> echo declares the run came from the contract stub.
/// </param>
internal sealed record CompatReport(
    int ExitCode,
    string Status,
    IReadOnlyList<string> WarningCodes,
    int Pages,
    bool DeclaresStub)
{
    /// <summary>FS-15 §9's evaluation-watermark warning.</summary>
    internal const string WatermarkWarningCode = "W9001";

    /// <summary>
    /// The member the contract stub adds to the free-form <c>options</c> echo to declare itself
    /// (<c>apps/stub-cli/Program.cs</c>). FS-10 §7 leaves <c>options</c> free-form, so this is the
    /// stub's own honest self-declaration rather than a field of the contract — which is what makes
    /// it usable as a cross-check on <c>--kind real</c> and useless as anything else.
    /// </summary>
    internal const string StubOptionName = "stub";

    /// <summary>
    /// Reads the report a C1 run was asked to write and refuses it if it is not publishable.
    /// </summary>
    /// <param name="path">The <c>--report</c> path the invocation was given.</param>
    /// <param name="schema">The FS-09 report schema, as committed.</param>
    /// <param name="run">The invocation's outcome.</param>
    /// <returns>What the report says.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="SampleGenerationException">The report is missing, malformed or not publishable.</exception>
    internal static CompatReport ReadAndAssertPublishable(string path, JsonElement schema, CliRunner.Result run)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(run);

        if (!File.Exists(path))
        {
            throw new SampleGenerationException(
                $"'{run.CommandLine}' was given --report and wrote no file.{StdErr(run)}");
        }

        using JsonDocument document = Parse(path);
        JsonElement root = document.RootElement;

        IReadOnlyList<string> errors = JsonSchemaValidator.Validate(schema, root);
        if (errors.Count > 0)
        {
            throw new SampleGenerationException(
                $"'{path}' does not validate against the FS-09 report schema: {string.Join("; ", errors)}");
        }

        // Safe to read positionally now: the schema pass above made every member below required
        // and typed, so a missing one is impossible rather than merely unlikely.
        JsonElement result = root.GetProperty("result");
        var report = new CompatReport(
            result.GetProperty("exitCode").GetInt32(),
            result.GetProperty("status").GetString()!,
            [.. root.GetProperty("warnings").EnumerateArray().Select(static w => w.GetProperty("code").GetString()!)],
            root.GetProperty("pages").GetProperty("count").GetInt32(),
            root.GetProperty("options").TryGetProperty(StubOptionName, out JsonElement stub)
                && stub.ValueKind == JsonValueKind.True);

        if (report.ExitCode != run.ExitCode)
        {
            throw new SampleGenerationException(
                $"'{run.CommandLine}' exited "
                + $"{run.ExitCode.ToString(CultureInfo.InvariantCulture)} and its report says "
                + $"{report.ExitCode.ToString(CultureInfo.InvariantCulture)}. FS-09 §4 derives the "
                + "status and the exit code from one ladder, so the pair is fixed.");
        }

        // Exit 2 is unsupported-content, and a gallery is curated: a sample that showcases
        // something the engine cannot render is a fixture defect, not a conversion outcome to
        // publish. 3, 4 and 5 wrote no document at all.
        if (run.ExitCode > 1)
        {
            throw new SampleGenerationException(
                $"'{run.CommandLine}' exited "
                + $"{run.ExitCode.ToString(CultureInfo.InvariantCulture)} with status "
                + $"'{report.Status}'. A public sample converts cleanly or it is not a sample."
                + StdErr(run));
        }

        if (!report.WarningCodes.Contains(WatermarkWarningCode, StringComparer.Ordinal))
        {
            throw new SampleGenerationException(
                $"'{run.CommandLine}' converted and reported no {WatermarkWarningCode}. The "
                + "playground runs licence-less by design (FS-16 §1), so every sample PDF carries "
                + "the FS-15 §9 evaluation watermark; a missing warning means a licence reached "
                + "this lane." + StdErr(run));
        }

        return report;
    }

    private static JsonDocument Parse(string path)
    {
        try
        {
            return JsonDocument.Parse(File.ReadAllBytes(path));
        }
        catch (JsonException exception)
        {
            throw new SampleGenerationException($"'{path}' is not valid JSON", exception);
        }
    }

    private static string StdErr(CliRunner.Result run) =>
        run.StdErr.Length == 0 ? string.Empty : Environment.NewLine + run.StdErr;
}
