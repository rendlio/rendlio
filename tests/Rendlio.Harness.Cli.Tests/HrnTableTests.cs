using System.Text.RegularExpressions;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// Holds <see cref="Hrn"/> against FS-13's own Warning-codes table.
/// </summary>
/// <remarks>
/// <para>The table IS the contract, and a contract only one side of which is checked has a side that
/// drifts. Without this, the code becomes the source of truth by default: a template reworded in a
/// commit that touched no documentation would leave FS-13 describing messages nobody emits, and a
/// twenty-fourth code could appear in a diagnostic with the FS never mentioning it.</para>
/// <para>Read as text rather than through a markdown parser, which would be a new package reference
/// under FS-00 §5 for a four-column table. <c>tests/Rendlio.Cli.Tests</c> hand-parses
/// <c>rendlio.sln</c> and <c>tools/licence-gate.Tests</c> hand-parses the workflows for the same
/// reason.</para>
/// </remarks>
public sealed class HrnTableTests
{
    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";

    /// <summary>One row of the FS's table.</summary>
    private sealed record Row(string Code, string Severity, string Template);

    [Fact]
    public void The_code_table_is_exactly_the_twenty_three_rows_fs13_declares()
    {
        List<Row> rows = TableRows();

        // Self-check first: a heading rename would make every assertion below pass over nothing.
        rows.Count.ShouldBe(
            23,
            $"{Fs13} §Warning codes should hold HRN001-HRN023. Found: "
                + string.Join(", ", rows.Select(row => row.Code)));

        Hrn.All.Select(code => code.Id).ShouldBe(
            rows.Select(row => row.Code),
            ignoreOrder: false,
            customMessage: "Hrn.All must be FS-13's Warning-codes table, in the FS's order. A new "
                + "code is an edit to that table in the same change — never a string that appears "
                + "in the code first.");
    }

    [Fact]
    public void Every_severity_matches_the_fs()
    {
        foreach ((HrnCode code, Row row) in Pairs())
        {
            string declared = code.Severity == HrnSeverity.Error ? "error" : "warn";

            declared.ShouldBe(
                row.Severity,
                $"{code.Id}: FS-13 says '{row.Severity}'. Severity is what decides exit code 1 "
                    + "(FS-13 §4.2), so a disagreement here is a run whose verdict the FS does not "
                    + "predict.");
        }
    }

    [Fact]
    public void Every_message_template_matches_the_fs_word_for_word()
    {
        foreach ((HrnCode code, Row row) in Pairs())
        {
            code.Template.ShouldBe(
                row.Template,
                $"{code.Id}: the template in {Fs13} is the wording a reader of a CI log is promised.");
        }
    }

    [Fact]
    public void No_code_reuses_an_engine_warning_range()
    {
        // FS-00 §8 gives W1xxx-W9xxx to the engine and a compat report carries those. HRN diagnostics
        // are about the measuring apparatus and must never reach a user's report, so the
        // separation is asserted rather than left to the naming convention holding.
        foreach (HrnCode code in Hrn.All)
        {
            code.Id.ShouldStartWith("HRN");
            code.Id.Length.ShouldBe(6);
            code.Id[3..].All(char.IsAsciiDigit).ShouldBeTrue(code.Id);
        }
    }

    [Fact]
    public void The_codes_are_unique()
    {
        Hrn.All.Select(code => code.Id).Distinct(StringComparer.Ordinal).Count().ShouldBe(Hrn.All.Count);
    }

    /// <summary>
    /// FS-13 §7's <c>pagecount</c> amendment closes a set of Warning-codes rows with a cardinal in
    /// front of it. This holds the cardinal against the list and the list against <see cref="Hrn"/>.
    /// </summary>
    /// <remarks>
    /// <para><strong>What this catches:</strong> the sentence saying one number and naming another
    /// count of codes, and a code named there that no longer exists under that id. The sentence went
    /// in saying "Four" over four codes while a fifth was reachable, so the cardinal and the list
    /// agreed with each other and with nothing else (RE-1145).</para>
    /// <para><strong>What it does not catch, stated rather than implied:</strong> whether the list is
    /// what the verb can actually <em>reach</em>. Two of the five are raised inside readers
    /// <c>PageCountRun</c> shares with <c>score</c> rather than at a call in the verb, so nothing
    /// short of following every callee proves the set closed — and a static scan that stopped at the
    /// verb's own file is what would have missed `HRN003`. The closure is an argument in the FS text
    /// and in `ScoreRun.Oracle`'s summary; this row keeps the written form honest.</para>
    /// </remarks>
    [Fact]
    public void The_pagecount_reachable_set_is_a_cardinal_over_codes_that_exist()
    {
        string amendment = PageCountAmendment();

        string[] named =
        [
            .. Regex.Matches(amendment, @"HRN[0-9]{3}")
                .Select(match => match.Value)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        // Self-check: a reworded heading or a moved amendment would make the assertions below pass
        // over an empty string.
        named.ShouldNotBeEmpty($"{Fs13} §7's pagecount amendment names no HRN code at all.");

        Match cardinal = Regex.Match(
            amendment,
            @"\*\*(?<word>[A-Z][a-z]+) Warning-codes rows are reachable\s+from it, and no others\*\*");

        cardinal.Success.ShouldBeTrue(
            $"{Fs13} §7's pagecount amendment must close its set with '<Cardinal> Warning-codes rows "
                + "are reachable from it, and no others'. Found: " + amendment);

        Cardinals.Length.ShouldBeGreaterThan(named.Length, "the cardinal table is shorter than the set");
        cardinal.Groups["word"].Value.ShouldBe(
            Cardinals[named.Length],
            "the cardinal must count the codes the sentence goes on to name: " + string.Join(", ", named));

        foreach (string id in named)
        {
            Hrn.All.Select(code => code.Id).ShouldContain(
                id,
                $"{Fs13} §7's pagecount amendment names {id}, which is not a row of the "
                    + "Warning-codes table.");
        }
    }

    /// <summary>Number words as FS-13 §7's amendment spells them, indexed by the count they name.</summary>
    private static readonly string[] Cardinals =
        ["Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten"];

    /// <summary>FS-13 §7's <c>pagecount</c> amendment paragraph.</summary>
    /// <returns>The paragraph, newlines preserved.</returns>
    private static string PageCountAmendment()
    {
        string[] lines = File.ReadAllText(Path.Combine(TestCorpus.RepoRoot, Fs13.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        int start = Array.FindIndex(
            lines,
            line => line.StartsWith("**Amended 2026-11-27 (RE-1145): `pagecount` is the tenth verb", StringComparison.Ordinal));

        start.ShouldBeGreaterThan(-1, $"{Fs13} has no pagecount amendment paragraph.");

        int end = Array.FindIndex(lines, start + 1, string.IsNullOrWhiteSpace);
        end.ShouldBeGreaterThan(start, "the amendment paragraph does not end.");

        return string.Join('\n', lines[start..end]);
    }

    [Fact]
    public void The_tool_cannot_reach_a_compat_report()
    {
        // The structural half of "an HRN code never reaches a user's compat report". Until the
        // FS-13 §1.5 step 2 screen landed, the tool referenced no engine assembly at all and this was
        // a property of the reference graph; it reaches Rendlio.Report transitively today, through
        // Rendlio.Ooxml. So it is asserted over what the compiler actually emitted: binding a
        // Rendlio.Report type — a ReportBuilder, a WarningSeverity, a ReportStatus — puts an assembly
        // reference in this list, and reddens here rather than passing unnoticed.
        string[] referenced =
        [
            .. typeof(Program).Assembly
                .GetReferencedAssemblies()
                .Select(assembly => assembly.Name ?? string.Empty)
                .Order(StringComparer.Ordinal),
        ];

        // Self-check: an empty list, or one that had lost the engine reference entirely, would make
        // the assertion below pass over nothing.
        referenced.ShouldContain("Rendlio.Ooxml");
        referenced.ShouldNotContain(
            "Rendlio.Report",
            "Nothing in tests/Rendlio.Harness.Cli may bind a compat-report type. The HRN namespace "
                + "sits outside the engine's W-ranges precisely so these diagnostics cannot reach a "
                + "user's report, and the reference graph no longer makes that impossible on its "
                + "own.");
    }

    [Fact]
    public void A_rendered_diagnostic_carries_its_code_then_the_template_with_values_substituted()
    {
        // Both lines below name an id that is deliberately absent from the registry — that is what
        // HRN006 is for. The trailing token is gen-features' documented per-line escape hatch.
        HarnessDiagnostic diagnostic = Hrn.UnknownTag("F-LAY-invented", "PUB-0113"); // registry:ignore

        diagnostic.Line.ShouldBe(
            "HRN006: Feature tag F-LAY-invented in PUB-0113 not present in spec/features.yaml"); // registry:ignore
        diagnostic.IsError.ShouldBeTrue();
    }

    [Fact]
    public void A_warn_severity_diagnostic_does_not_report_itself_as_an_error()
    {
        HarnessDiagnostic diagnostic = Hrn.Coverage("F-CHT-bar-clustered", 2);

        diagnostic.Line.ShouldBe("HRN007: Coverage gap: F-CHT-bar-clustered tagged in 2 corpus files (<3)");
        diagnostic.IsError.ShouldBeFalse();
    }

    [Fact]
    public void Formatting_with_the_wrong_number_of_values_throws_rather_than_writing_a_placeholder()
    {
        // A message that shipped with a literal "{reason}" in it would be a diagnostic nobody could
        // act on, and it would read as a corpus problem rather than a harness bug.
        Should.Throw<ArgumentException>(() => Hrn.SidecarInvalid.Format("public/PUB-0001"));
    }

    [Fact]
    public void Every_placeholder_the_fs_writes_is_a_placeholder_the_code_substitutes()
    {
        foreach ((HrnCode code, Row row) in Pairs())
        {
            IReadOnlyList<string> placeholders = code.Placeholders;

            placeholders.ShouldBe(
                Placeholders(row.Template),
                ignoreOrder: false,
                customMessage: code.Id + ": " + row.Template);

            // And every one is actually replaced, so no rendered message can carry a brace.
            string rendered = code.Format([.. placeholders.Select(name => "<" + name + ">")]);
            rendered.ShouldNotContain("{");
            rendered.ShouldNotContain("}");
        }
    }

    [Fact]
    public void An_argument_carrying_a_later_placeholder_is_not_substituted_a_second_time()
    {
        // The one way a rendered message could carry a brace, and the reason Format makes a single
        // pass: an entry directory literally named "{reason}". Substituted by repeated Replace, the
        // pass for {reason} rewrites the path this one just wrote, and the diagnostic ends up naming
        // a directory nobody has — while the assertion above, that no message carries a brace, still
        // holds. A harness bug that reads as a corpus problem is the worst shape a diagnostic has.
        HarnessDiagnostic diagnostic = Hrn.Sidecar("public/{reason}", "meta.yaml is missing");

        diagnostic.Line.ShouldBe(
            "HRN005: meta.yaml missing or invalid for public/{reason}: meta.yaml is missing");
    }

    private static List<(HrnCode Code, Row Row)> Pairs()
    {
        List<Row> rows = TableRows();
        var pairs = new List<(HrnCode, Row)>();

        foreach (HrnCode code in Hrn.All)
        {
            Row row = rows.SingleOrDefault(candidate =>
                string.Equals(candidate.Code, code.Id, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"{Fs13} has no row for {code.Id}.");

            pairs.Add((code, row));
        }

        // Self-check: an empty pairing would make the loops above assert nothing.
        pairs.Count.ShouldBe(Hrn.All.Count);
        return pairs;
    }

    /// <summary>The rows of FS-13's <c>## Warning codes</c> table, in document order.</summary>
    private static List<Row> TableRows()
    {
        string[] lines = File.ReadAllText(Path.Combine(TestCorpus.RepoRoot, Fs13.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        int start = Array.FindIndex(lines, line => line.StartsWith("## Warning codes", StringComparison.Ordinal));
        start.ShouldBeGreaterThan(-1, $"{Fs13} has no '## Warning codes' heading.");

        var rows = new List<Row>();
        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                break;
            }

            if (!line.StartsWith("| HRN", StringComparison.Ordinal))
            {
                continue;
            }

            string[] cells = [.. line.Split('|').Select(cell => cell.Trim())];

            // | code | severity | template | when |  -> a leading and a trailing empty cell.
            cells.Length.ShouldBe(6, line);
            rows.Add(new Row(cells[1], cells[2], cells[3].Trim('"')));
        }

        return rows;
    }

    private static string[] Placeholders(string template) =>
        [.. template.Split('{').Skip(1).Select(part => part.Split('}')[0])];
}
