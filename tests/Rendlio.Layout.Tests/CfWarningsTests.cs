using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfWarnings"/> against the document it transcribes.
/// </summary>
/// <remarks>
/// <see cref="CfWarnings.Rows"/> is a hand copy, and a hand copy of a document that keeps moving is
/// exactly as trustworthy as the last time somebody re-read it — which is why these tests read
/// <c>docs/FS/FS-04-conditional-formatting.md</c>, the only copy that is normative, rather than a
/// second transcription of it. Same shape, and for the same reason, as
/// <c>Rendlio.Ooxml.Tests.ParseWarningsTests.FsTable</c>.
/// </remarks>
public sealed partial class CfWarningsTests
{
    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";
    private const string WarningCodesHeading = "## Warning codes";

    /// <summary>Every row of the FS's own table: code, severity and message, as the FS writes them.</summary>
    public static TheoryData<string, string, string> FsRows
    {
        get
        {
            var data = new TheoryData<string, string, string>();
            foreach ((string code, string severity, string message) in WarningTable())
            {
                data.Add(code, severity, message);
            }

            return data;
        }
    }

    [Fact]
    public void The_FS_document_still_holds_the_table_this_type_transcribes()
    {
        // Read before anything is compared to it: a row parser that matched nothing would make
        // every theory below vacuous and all of them would pass. The loose count is every line in
        // the section that opens a code cell at all, so a reformatted table fails here rather than
        // silently shrinking the set under test.
        string section = WarningCodesSection();
        (string Code, string Severity, string Message)[] rows = WarningTable();

        rows.Length.ShouldBe(CodeRowStart().Count(section));

        // In FS order, not as a set: Rows follows the document, so a row inserted in the middle of
        // the FS table is visible as one.
        rows.Select(static row => row.Code).ShouldBe(CfWarnings.Rows.Select(static row => row.Code));
    }

    [Fact]
    public void The_whole_W25xx_range_is_registered_and_nothing_outside_it_is()
    {
        // FS-00 §8 gives FS-04 the W25xx range exclusively, and this module publishes the range
        // whole — all fourteen — rather than only the three codes it raises, so a sibling of the
        // front emits a code and never re-registers one.
        CfWarnings.Rows.Select(static row => row.Code).ShouldBe(
            [.. Enumerable.Range(2501, 14).Select(static code => FormattableString.Invariant($"W{code}"))]);

        CfWarnings.Rows.ShouldAllBe(row => WarningMessageTable.CodePattern().IsMatch(row.Code));
    }

    [Theory]
    [MemberData(nameof(FsRows))]
    public void Every_row_the_FS_writes_is_registered_with_the_FS_wording(
        string code,
        string severity,
        string message)
    {
        CfWarnings.Messages.Contains(code).ShouldBeTrue(code);
        CfWarnings.SeverityOf(code).ShouldBe(Severity(severity), code);

        // The one rewrite this module is allowed to make, applied here rather than assumed: FS-04
        // writes named holes and WarningMessageTable.Format is string.Format, so the holes become
        // positional in order of appearance. Everything else must be the FS text.
        Template(code).ShouldBe(Positional(message), code);
    }

    [Fact]
    public void The_severity_column_uses_only_the_names_FS_09_defines()
    {
        foreach ((string code, string severity, string _) in WarningTable())
        {
            severity.ShouldBeOneOf(["error", "warn", "info"], code);
        }
    }

    [Fact]
    public void Every_registered_template_formats()
    {
        // An unescaped brace is not a valid composite format string and throws the moment the code
        // first fires — which, for a row no path raises yet, could be a milestone away. Every row
        // is formatted here with as many arguments as its holes take, so a new brace fails the
        // build instead of reaching an operator.
        foreach (CfWarning row in CfWarnings.Rows)
        {
            object?[] arguments = [.. Enumerable.Repeat<object?>("x", Holes(row.Template))];
            Should.NotThrow(() => CfWarnings.Messages.Format(row.Code, arguments), row.Code);
        }
    }

    [Fact]
    public void The_severity_lookup_refuses_a_code_the_module_does_not_own()
    {
        // The severity column is FS-04's, so a call site asking for one it does not have is a bug
        // rather than a default to invent — the whole point of the column living in the row.
        Should.Throw<ArgumentException>(static () => CfWarnings.SeverityOf("W1001"));
        Should.Throw<ArgumentException>(static () => CfWarnings.SeverityOf("W2515"));
    }

    [Fact]
    public void A_warning_recorded_through_this_module_carries_the_FS_severity()
    {
        // The path every emit site takes: CfWarnings.Warn reads the severity out of the row, so no
        // call site can spell one — which is what stops the column becoming a second, unversioned
        // copy of itself.
        var report = new ReportBuilder(CfWarnings.Messages);
        var location = ReportLocation.ForSheet("Sheet1");

        CfWarnings.Warn(report, CfWarnings.MissingDxfId, [7], location);
        CfWarnings.Warn(report, CfWarnings.ExpressionNeedsRecalc, ["engine unavailable: none"], location);
        CfWarnings.Warn(report, CfWarnings.PivotUnsupported, [], location);

        Seal(report).Select(static warning => (warning.Code, warning.Severity, warning.Message)).ShouldBe(
        [
            (CfWarnings.MissingDxfId, WarningSeverity.Error, "CF rule references missing dxfId 7; formatting skipped"),
            (
                CfWarnings.ExpressionNeedsRecalc,
                WarningSeverity.Warn,
                "CF expression not evaluated (engine unavailable: none); rule not applied"),
            (CfWarnings.PivotUnsupported, WarningSeverity.Warn, "Pivot-table CF not supported; rule skipped"),
        ]);
    }

    [Fact]
    public void The_table_composes_with_the_other_modules_rather_than_colliding()
    {
        // FS-00 §8 partitions the ranges, and WarningMessageTable.Combine throws on a collision
        // rather than picking — so this is the assertion that FS-04 has not reached into another
        // module's range. CfRun composes the same four tables an engine run will.
        Should.NotThrow(static () => CfRun.Messages.Contains(CfWarnings.MissingDxfId).ShouldBeTrue());
        CfRun.Messages.Contains("W1001").ShouldBeTrue();
    }

    /// <summary>
    /// The FS-04 "Warning codes" section, sliced out by heading so no other table in the module
    /// can contribute rows.
    /// </summary>
    private static string WarningCodesSection()
    {
        string document = LayoutRepoPaths.Doc(Fs04);

        int start = document.IndexOf(WarningCodesHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{WarningCodesHeading}' is gone from {Fs04}");

        int end = document.IndexOf("\n## ", start + WarningCodesHeading.Length, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    private static (string Code, string Severity, string Message)[] WarningTable() =>
    [
        .. CodeRow().Matches(WarningCodesSection()).Select(static row => (
            row.Groups["code"].Value,
            row.Groups["severity"].Value,
            row.Groups["message"].Value)),
    ];

    private static string Template(string code) =>
        CfWarnings.Rows.Single(row => string.Equals(row.Code, code, StringComparison.Ordinal)).Template;

    private static WarningSeverity Severity(string spelling) => spelling switch
    {
        "error" => WarningSeverity.Error,
        "warn" => WarningSeverity.Warn,
        "info" => WarningSeverity.Info,
        _ => throw new InvalidOperationException($"FS-04 spells a severity '{spelling}', which FS-09 §2 does not."),
    };

    /// <summary>Rewrites the FS's named holes as positional ones, in order of appearance.</summary>
    private static string Positional(string message)
    {
        int next = 0;
        return Placeholder().Replace(
            message,
            _ => "{" + next++.ToString(CultureInfo.InvariantCulture) + "}");
    }

    /// <summary>
    /// How many arguments a registered template takes: one past the highest positional index it
    /// names. Counted off the index rather than off the number of holes, because a template may
    /// name the same argument twice and none of them has to be used.
    /// </summary>
    private static int Holes(string template)
    {
        int highest = -1;
        foreach (Match hole in PositionalHole().Matches(template))
        {
            highest = Math.Max(highest, int.Parse(hole.Groups["index"].Value, CultureInfo.InvariantCulture));
        }

        return highest + 1;
    }

    private static IReadOnlyList<ReportWarning> Seal(ReportBuilder report) => report.Build(
        new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), 0, "input.xlsx"),
            new System.Text.Json.Nodes.JsonObject(),
            ReportMode.Diagnose,
            PageCount: 0,
            new FormulaReport(0, 0, RecalcMode.Off, null),
            Timings.Zero,
            TerminalCondition.None)).Warnings;

    /// <summary>One row of the FS's markdown table: <c>| code | severity | message | when |</c>.</summary>
    [GeneratedRegex(
        @"^\|\s*(?<code>W[0-9]{4})\s*\|\s*(?<severity>[a-z/]+)\s*\|\s*(?<message>[^|]*?)\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRow();

    /// <summary>Anything that opens a code cell, however the rest of the row is shaped.</summary>
    [GeneratedRegex(@"^\|\s*W[0-9]{4}\b", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRowStart();

    /// <summary>A positional hole, as a registered template carries one.</summary>
    [GeneratedRegex(@"\{(?<index>[0-9]+)(?::[^}]*)?\}", RegexOptions.CultureInvariant)]
    private static partial Regex PositionalHole();

    /// <summary>A named hole, as the FS writes one.</summary>
    [GeneratedRegex(@"\{[a-zA-Z][a-zA-Z0-9_]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
