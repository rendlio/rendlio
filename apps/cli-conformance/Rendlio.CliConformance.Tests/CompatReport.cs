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
    /// Reads a report the run was asked to write and holds it to what CONFORMANCE.md asks of every run: it
    /// validates against the schema, and it agrees with the exit code of the process and with FS-09 §4.
    /// </summary>
    /// <param name="path">The <c>--report</c> path the invocation was given.</param>
    /// <param name="run">The invocation's outcome.</param>
    /// <param name="expectedMode">The verb — <c>convert</c> or <c>diagnose</c>.</param>
    /// <returns>The parsed report.</returns>
    internal static CompatReport ReadAndAssertStandingAssertions(
        string path,
        CliUnderTest.Result run,
        string expectedMode)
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
            + "pair is fixed; a report whose halves disagree tells a program one thing and a person another.");

        return report;
    }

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

    /// <summary>The codes of the entries that move the FS-09 §4 verdict: <c>warn</c> and <c>error</c>.</summary>
    internal string[] WarningCodesAboveInfo =>
        [.. Root.GetProperty("warnings").EnumerateArray()
            .Where(static warning => warning.GetProperty("severity").GetString() != "info")
            .Select(static warning => warning.GetProperty("code").GetString()!)];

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
