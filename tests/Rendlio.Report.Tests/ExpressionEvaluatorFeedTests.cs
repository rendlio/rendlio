using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Report.Tests;

/// <summary>
/// <c>formulas.expressionEvaluator</c> as the serializer writes it — FS-09 §2's five normative
/// consequences of the field being optional, and FS-11 §2.7 (h)'s three rules about what its seven
/// members mean.
/// </summary>
/// <remarks>
/// The committed schema is the oracle for the shape, as it is for every other member; what these
/// add is the half a validator cannot see — that the object is <em>absent</em> when it should be,
/// that its absence leaves the rest of the document untouched, and that the emitted
/// <c>schemaVersion</c> follows the object rather than the build.
/// </remarks>
public sealed class ExpressionEvaluatorFeedTests
{
    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

    /// <summary>An engine that ran: identity plus a run whose counts exercise all four dispositions.</summary>
    private static ExpressionEvaluatorReport Ran { get; } = new("formualizer", "0.9.3", 14, 9, 1, 3, 1);

    /// <summary>FS-11 §2.7 (g) case 1: rules needed an engine and no handle was ever produced.</summary>
    private static ExpressionEvaluatorReport NoHandle { get; } = new(null, null, 0, 0, 0, 9, 0);

    /// <summary>A report carrying the object validates against the committed schema.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_report_carrying_the_member_conforms(bool caseOne)
    {
        CompatibilityReport report = Report(caseOne ? NoHandle : Ran);

        using var document = JsonDocument.Parse(CompatibilityReportSerializer.ToJson(report));
        JsonSchemaValidator.Validate(Schema.RootElement, document.RootElement).ShouldBeEmpty();
    }

    /// <summary>
    /// FS-09 §2 rule 1: "it is absent when the engine was never asked for anything — a workbook
    /// with no expression formatting emits the <c>formulas</c> object it emits today, unchanged
    /// byte for byte". Read as the whole document rather than as the block, because the emitted
    /// <c>schemaVersion</c> is the other thing that would have moved.
    /// </summary>
    [Fact]
    public void A_run_that_never_asked_the_engine_emits_exactly_what_it_did_before()
    {
        string without = CompatibilityReportSerializer.ToJson(Report(null));

        without.ShouldNotContain("expressionEvaluator");
        without.ShouldContain($"\"schemaVersion\": \"{CompatibilityReport.SchemaVersion}\"");
        without.ShouldBe(
            CompatibilityReportSerializer.ToJson(
                ReportFactory.Builder().Build(ReportFactory.Envelope(
                    formulas: new FormulaReport(1420, 12, RecalcMode.Off, null)))),
            "The member defaults to absent, so a caller that never set it writes the document it "
            + "wrote before this member existed.");
    }

    /// <summary>
    /// FS-09 §2 rule 3 and §2's shape block — <c>"schemaVersion": "1.1", // 1.2 in a report
    /// carrying expressionEvaluator</c>. The minor is a property of the report, so one version
    /// string never stands for two shapes and a consumer keying on the minor can tell which it
    /// holds.
    /// </summary>
    [Fact]
    public void The_emitted_minor_follows_the_member_rather_than_the_build()
    {
        CompatibilityReportSerializer.ToJson(Report(Ran))
            .ShouldContain($"\"schemaVersion\": \"{CompatibilityReport.SchemaVersionWithExpressionEvaluator}\"");

        CompatibilityReportSerializer.ToJson(Report(null))
            .ShouldContain($"\"schemaVersion\": \"{CompatibilityReport.SchemaVersion}\"");

        CompatibilityReport.SchemaVersionWithExpressionEvaluator.ShouldBe(
            Fs09StatedMinor(),
            "FS-09 §2 rule 3 owns the number; this constant is a copy of it.");

        string pattern = Schema.RootElement
            .GetProperty("properties").GetProperty("schemaVersion").GetProperty("pattern").GetString()!;
        Regex.IsMatch(
            CompatibilityReport.SchemaVersionWithExpressionEvaluator,
            pattern,
            RegexOptions.None).ShouldBeTrue();
    }

    /// <summary>
    /// FS-09 §2 rule 4: both identity fields are <b>required</b> and typed
    /// <c>["string", "null"]</c>, "so the key is always present and its value carries the state".
    /// Null is never a stand-in for "the engine is unnamed" and no placeholder string is emitted in
    /// its place.
    /// </summary>
    [Fact]
    public void The_identity_fields_are_written_as_null_rather_than_dropped()
    {
        JsonElement member = Member(NoHandle);

        member.GetProperty("name").ValueKind.ShouldBe(JsonValueKind.Null);
        member.GetProperty("version").ValueKind.ShouldBe(JsonValueKind.Null);
        member.GetProperty("refused").GetInt32().ShouldBe(9);

        JsonElement named = Member(Ran);
        named.GetProperty("name").GetString().ShouldBe("formualizer");
        named.GetProperty("version").GetString().ShouldBe("0.9.3");
    }

    /// <summary>
    /// FS-09 §2 rule 2: "<c>recalcMode</c> stays <c>"off"</c> while it is present". Nothing was
    /// recalculated, and a third enum token would tell every existing consumer that a mode it does
    /// not know about ran.
    /// </summary>
    [Fact]
    public void The_recalc_mode_stays_off_beside_the_member()
    {
        using var document = JsonDocument.Parse(CompatibilityReportSerializer.ToJson(Report(Ran)));

        document.RootElement.GetProperty("formulas").GetProperty("recalcMode").GetString().ShouldBe("off");
    }

    /// <summary>
    /// Every member the schema declares is written, in the schema's own order. The serializer is
    /// canonical (FS-09 §6), so the key order is part of what a byte-comparing consumer holds.
    /// </summary>
    [Fact]
    public void Every_declared_member_is_written_in_the_schemas_order()
    {
        string[] declared = [.. Schema.RootElement
            .GetProperty("properties").GetProperty("formulas")
            .GetProperty("properties").GetProperty("expressionEvaluator")
            .GetProperty("properties").EnumerateObject().Select(static property => property.Name)];

        string[] written = [.. Member(Ran).EnumerateObject().Select(static property => property.Name)];

        written.ShouldBe(declared);
    }

    /// <summary>
    /// The counts are carried one for one, with no arithmetic of the serializer's own: FS-09 §2
    /// rule 5 makes <c>refused</c> a count in its own right and not <c>prepared − evaluated</c>,
    /// and (g) case 1 above is the run where the subtraction fails.
    /// </summary>
    [Fact]
    public void The_five_counts_are_carried_verbatim()
    {
        JsonElement member = Member(Ran);

        member.GetProperty("prepared").GetInt32().ShouldBe(14);
        member.GetProperty("evaluated").GetInt32().ShouldBe(9);
        member.GetProperty("partial").GetInt32().ShouldBe(1);
        member.GetProperty("refused").GetInt32().ShouldBe(3);
        member.GetProperty("skipped").GetInt32().ShouldBe(1);
    }

    private static JsonElement Member(ExpressionEvaluatorReport evaluator)
    {
        using var document = JsonDocument.Parse(CompatibilityReportSerializer.ToJson(Report(evaluator)));

        return document.RootElement.GetProperty("formulas").GetProperty("expressionEvaluator").Clone();
    }

    private static CompatibilityReport Report(ExpressionEvaluatorReport? evaluator) =>
        ReportFactory.Builder().Build(ReportFactory.Envelope(
            formulas: new FormulaReport(1420, 12, RecalcMode.Off, null, evaluator)));

    /// <summary>The minor FS-09 §2 rule 3 reserves, read out of the document rather than copied.</summary>
    private static string Fs09StatedMinor()
    {
        string fs09 = File.ReadAllText(
            Path.Combine(RepoPaths.Root, "docs", "FS", "FS-09-compat-report.md"));

        Match stated = Regex.Match(
            fs09,
            @"emitted `schemaVersion` moves to `(?<v>1\.[0-9]+)`",
            RegexOptions.CultureInvariant);

        stated.Success.ShouldBeTrue(
            "FS-09 §2 no longer states the minor the emitted schemaVersion moves to when "
            + "expressionEvaluator is first written.");

        return stated.Groups["v"].Value;
    }
}
