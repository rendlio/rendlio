using System.Globalization;
using System.Text.Json;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// A report the binary under test wrote, plus the standing assertions CONFORMANCE.md §1 makes on
/// every one of them.
/// </summary>
/// <remarks>
/// <c>schemas/compat-report.v1.schema.json</c> is consumed verbatim from the engine lane and never
/// mutated (the WI's contract row on FS-09 §2.1). It is read from the repo on every use rather
/// than embedded, so a schema change lands in this suite the moment it lands on main.
/// </remarks>
internal sealed class CompatReport
{
    /// <summary>
    /// FS-15 §9's watermark warning — CONFORMANCE.md §1 standing assertion 5. Named here because
    /// the assertion is standing: no row spells the code itself.
    /// </summary>
    internal const string WatermarkWarningCode = "W9001";

    private static readonly Lazy<JsonDocument> LazySchema = new(static () =>
        JsonDocument.Parse(File.ReadAllText(RepoPaths.ReportSchema)));

    private readonly JsonDocument _document;

    private CompatReport(JsonDocument document, string json, string path)
    {
        _document = document;
        Json = json;
        Path = path;
    }

    /// <summary>The report's root object.</summary>
    internal JsonElement Root => _document.RootElement;

    /// <summary>The raw JSON text, for whole-document assertions such as the T11 leak check.</summary>
    internal string Json { get; }

    /// <summary>Where the report was read from, for failure messages.</summary>
    internal string Path { get; }

    /// <summary>The FS-09 report schema, draft 2020-12, as committed.</summary>
    internal static JsonElement Schema => LazySchema.Value.RootElement;

    /// <summary>
    /// Reads a report the run was asked to write and asserts CONFORMANCE.md §1's standing
    /// assertions 1, 2, 5 and 6 on it: schema-valid, consistent with the process exit code and the
    /// FS-09 §4 ladder, and free of <c>input.fileName</c>.
    /// </summary>
    /// <remarks>
    /// Every row goes through here, which is what makes these <em>standing</em> assertions rather
    /// than a checklist each row is trusted to have kept. Assertions 3 and 4 are about the streams
    /// and the filesystem rather than the report, so they live in the row helper next to the
    /// invocation. Assertion 6 is the one that is per-binary: it holds on the stub on every row and
    /// is declined against the real CLI, rostered under <see cref="RealLegGaps.OpenC"/>.
    /// </remarks>
    /// <param name="path">The <c>--report</c> path the invocation was given.</param>
    /// <param name="run">The invocation's outcome.</param>
    /// <param name="expectedMode">The verb — <c>convert</c> or <c>diagnose</c>.</param>
    /// <param name="licensedRun">
    /// Whether this run had a licence, which suspends assertion 5. Only
    /// <c>PLAY_STUB_EXIT=0</c> ("simulate a licensed clean run", CONFORMANCE.md §3) ever sets it:
    /// the playground is licence-less by design (FS-16 §1), so on every other row a convert that
    /// produced a document owes a <c>W9001</c>.
    /// </param>
    /// <returns>The parsed report.</returns>
    internal static CompatReport ReadAndAssertStandingAssertions(
        string path,
        CliUnderTest.Result run,
        string expectedMode,
        bool licensedRun = false)
    {
        File.Exists(path).ShouldBeTrue(
            $"'{run.CommandLine}' was given --report but wrote no file. CONFORMANCE.md §1 "
            + "assertion 1: every row that reached input processing writes a report.");

        string json = File.ReadAllText(path);
        var report = new CompatReport(JsonDocument.Parse(json), json, path);

        // Assertion 1 — schema.
        IReadOnlyList<string> errors = JsonSchemaValidator.Validate(Schema, report.Root);
        string.Join("; ", errors).ShouldBeEmpty(
            $"'{path}' does not validate against schemas/compat-report.v1.schema.json.");

        // Assertion 2 — consistency, all three clauses of it.
        report.ExitCode.ShouldBe(
            run.ExitCode,
            $"result.exitCode disagrees with the process exit code for '{run.CommandLine}'.");
        report.Mode.ShouldBe(expectedMode);
        report.Status.ShouldBe(
            Fs09Ladder.StatusFor(run.ExitCode),
            $"'{run.CommandLine}' exited "
            + $"{run.ExitCode.ToString(CultureInfo.InvariantCulture)} and reported status "
            + $"'{report.Status}'. FS-09 §4 derives status and exit code from one ladder, so the "
            + "pair is fixed; a report whose halves disagree tells the worker's exit-code mapping "
            + "(FS-16 §5 step 4) one thing and a human another.");

        // Assertion 5 — watermark honesty (FS-15 §9). Scoped to a convert that produced a document:
        // exit >= 3 wrote none, and diagnose never writes one, so neither is a "convert-mode
        // success" the licence question applies to.
        if (!licensedRun
            && string.Equals(expectedMode, "convert", StringComparison.Ordinal)
            && run.ExitCode <= 2)
        {
            report.WarningCodes.ShouldContain(
                WatermarkWarningCode,
                $"'{run.CommandLine}' converted without a licence and reported no "
                + $"{WatermarkWarningCode}. The playground runs licence-less by design (FS-16 §1), "
                + "so a missing watermark warning means a licence reached this lane.");

            report.WarningSeverity(WatermarkWarningCode).ShouldBe(
                "warn",
                $"{WatermarkWarningCode} carries severity 'warn', which is what puts the run at "
                + "exit >= 1 under the FS-09 §4 ladder.");

            run.ExitCode.ShouldBeGreaterThanOrEqualTo(
                1,
                $"{WatermarkWarningCode} is in warnings[], so exit cannot be 0.");
        }

        // Assertion 6 — filename privacy (FS-16 §3.1 step 10). Schema-optional, so only an
        // assertion can hold it, and DECLINED against the real binary: CONFORMANCE.md OPEN-C and
        // RFC-0001 §3 record that FS-09 §2 and src/Rendlio.Report pin the field PRESENT for a file
        // input, so on the real CLI this is a question two documents answer differently rather than
        // a binary failing a settled contract. The decline is the roster's, not this line's —
        // FileNamePrivacyTests carries the assertion as its own subject and skips with the reason
        // below, and RealLegRosterTests pins that entry. Gated through the same
        // SkipWhenTheBinaryIsReal every stub-only attribute uses, so "exactly `real`, and no other
        // value" is defined once: a misspelt kind makes the assertion hold, never retires it.
        if (RealLegGaps.SkipWhenTheBinaryIsReal(RealLegGaps.OpenC) is null)
        {
            report.AssertFileNamePrivacy();
        }

        return report;
    }

    /// <summary>
    /// CONFORMANCE.md §1 standing assertion 6 — <c>input.fileName</c> absent. One spelling, called
    /// from the standing block above and from <see cref="FileNamePrivacyTests"/>, so the contract
    /// the roster declines against the real binary and the contract the stub leg keeps on every row
    /// cannot come to differ.
    /// </summary>
    internal void AssertFileNamePrivacy() =>
        Root.GetProperty("input").TryGetProperty("fileName", out _).ShouldBeFalse(
            "input.fileName must stay absent in every worker-shaped invocation (privacy).");

    /// <summary>Parses a report from text, without the standing assertions. For the self-tests.</summary>
    /// <param name="json">The document text.</param>
    /// <returns>The parsed report.</returns>
    internal static CompatReport Parse(string json) =>
        new(JsonDocument.Parse(json), json, "<in-memory>");

    /// <summary><c>result.status</c>.</summary>
    internal string Status => Root.GetProperty("result").GetProperty("status").GetString()!;

    /// <summary><c>result.exitCode</c>.</summary>
    internal int ExitCode => Root.GetProperty("result").GetProperty("exitCode").GetInt32();

    /// <summary><c>mode</c>.</summary>
    internal string Mode => Root.GetProperty("mode").GetString()!;

    /// <summary><c>pages.count</c>.</summary>
    internal int PageCount => Root.GetProperty("pages").GetProperty("count").GetInt32();

    /// <summary><c>input.sha256</c>.</summary>
    internal string InputSha256 => Root.GetProperty("input").GetProperty("sha256").GetString()!;

    /// <summary><c>input.sizeBytes</c>.</summary>
    internal long InputSizeBytes => Root.GetProperty("input").GetProperty("sizeBytes").GetInt64();

    /// <summary><c>sheets[].name</c>, in document order.</summary>
    internal string[] SheetNames =>
        [.. Root.GetProperty("sheets").EnumerateArray().Select(static s => s.GetProperty("name").GetString()!)];

    /// <summary><c>warnings[].code</c>, in document order.</summary>
    internal string[] WarningCodes =>
        [.. Root.GetProperty("warnings").EnumerateArray().Select(static w => w.GetProperty("code").GetString()!)];

    /// <summary>The <c>features[]</c> entries whose status is <paramref name="status"/>.</summary>
    /// <param name="status">One of the FS-09 §3 statuses.</param>
    /// <returns>The matching entries.</returns>
    internal JsonElement[] FeaturesWithStatus(string status) =>
        [.. Root.GetProperty("features").EnumerateArray()
            .Where(f => string.Equals(f.GetProperty("status").GetString(), status, StringComparison.Ordinal))];

    /// <summary>One warning's message.</summary>
    /// <param name="code">The <c>WNNNN</c> code.</param>
    /// <returns>The message text.</returns>
    internal string WarningMessage(string code) => Warning(code).GetProperty("message").GetString()!;

    /// <summary>One warning's severity.</summary>
    /// <param name="code">The <c>WNNNN</c> code.</param>
    /// <returns>The severity — <c>info</c>, <c>warn</c> or <c>error</c>.</returns>
    internal string WarningSeverity(string code) => Warning(code).GetProperty("severity").GetString()!;

    /// <summary>One value from the free-form <c>options</c> echo (FS-10 §7).</summary>
    /// <param name="name">The option key as the report spells it.</param>
    /// <returns>The echoed value.</returns>
    internal JsonElement Option(string name)
    {
        JsonElement options = Root.GetProperty("options");
        options.TryGetProperty(name, out JsonElement value).ShouldBeTrue(
            $"options does not echo '{name}'. FS-10 §7: the effective values are echoed into "
            + "report.options.");
        return value;
    }

    /// <summary>The single <c>warnings[]</c> entry carrying a code.</summary>
    /// <param name="code">The <c>WNNNN</c> code.</param>
    /// <returns>The entry.</returns>
    private JsonElement Warning(string code) =>
        Root.GetProperty("warnings").EnumerateArray()
            .Single(w => string.Equals(w.GetProperty("code").GetString(), code, StringComparison.Ordinal));
}
