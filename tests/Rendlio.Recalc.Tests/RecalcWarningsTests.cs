using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// The FS-11 warning table pinned to the document that owns it. FS-00 §8 partitions the W-code
/// ranges and gives FS-11 the whole W6xxx block, so "the code exists and reads the way FS-11
/// writes it" is a contract two modules depend on: FS-01 §4.5 rule 3 hands its reporting to
/// W6001 by code, and a twin minted in the W1xxx range would be a duplicate the report cannot
/// dedupe.
/// </summary>
/// <remarks>
/// The FS is read rather than transcribed. A hand copy of a document that keeps moving is
/// exactly as trustworthy as the last time somebody re-read it — the same reasoning
/// <c>ParseWarningsTests.FsTable</c> gives for FS-01.
/// </remarks>
public sealed partial class RecalcWarningsTests
{
    /// <summary>
    /// The rows this milestone registers. The rest of FS-11's table is strict-v1's (§3) and
    /// lands with the M4 front — see <see cref="Only_the_M1_codes_are_registered"/>.
    /// </summary>
    public static TheoryData<string> RegisteredCodes => new()
    {
        RecalcWarnings.MissingCachedResult,
        RecalcWarnings.ValuesMayBeStale,
    };

    [Fact]
    public void The_FS_document_still_holds_the_table_these_tests_read()
    {
        // Read before anything is compared against it: a row parser that matched nothing would
        // make every assertion below vacuous and all of them would pass.
        (string Code, string Severity, string Message)[] rows = WarningTable();

        rows.Length.ShouldBe(CodeRowStart().Count(WarningCodesSection()));
        rows.Length.ShouldBeGreaterThan(10);
        rows.Select(static row => row.Code).ShouldBe(rows.Select(static row => row.Code).Order(StringComparer.Ordinal));
        rows.ShouldContain(static row => string.Equals(row.Code, "W6001", StringComparison.Ordinal));
        rows.ShouldContain(static row => string.Equals(row.Code, "W6002", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(RegisteredCodes))]
    public void A_registered_code_carries_the_FS_wording(string code)
    {
        RecalcWarnings.Messages.Contains(code).ShouldBeTrue(code);

        // The one rewrite RecalcWarnings is allowed to make: FS-11 writes named holes and
        // WarningMessageTable.Format is string.Format, so they become positional in order of
        // appearance. Everything else must be the FS text, quotes stripped.
        //
        // Compared by filling both sides with the same distinguishable arguments rather than by
        // comparing template strings: that also catches a template whose holes were renumbered
        // out of the FS's order, which a string comparison of the registered text would not.
        string message = Row(code).Message;
        int holes = Placeholder().Count(message);
        object?[] arguments = [.. Enumerable.Range(0, holes).Select(static index => (object?)Argument(index))];

        RecalcWarnings.Messages.Format(code, arguments).ShouldBe(Fill(Positional(message), holes));
    }

    [Fact]
    public void Only_the_M1_codes_are_registered()
    {
        // W6100–W6109 are strict-v1's (FS-11 §3), and nothing in this build can emit one. A
        // template registered before its emitter exists is a promise the engine cannot keep: the
        // table would accept a call no code makes, and the FS-00 §7 cross-check could not tell an
        // unused row from a missing one.
        foreach ((string code, string _, string _) in WarningTable())
        {
            bool m1 = string.Equals(code, RecalcWarnings.MissingCachedResult, StringComparison.Ordinal)
                || string.Equals(code, RecalcWarnings.ValuesMayBeStale, StringComparison.Ordinal);

            RecalcWarnings.Messages.Contains(code).ShouldBe(m1, code);
        }
    }

    [Fact]
    public void The_codes_are_in_the_range_FS_00_gives_FS_11()
    {
        // FS-00 §8 partitions the ranges, and FS-01's table says so explicitly: "The W6xxx range
        // is owned by FS-11". A code outside it here would be a twin of somebody else's.
        foreach (string code in new[] { RecalcWarnings.MissingCachedResult, RecalcWarnings.ValuesMayBeStale })
        {
            WarningMessageTable.CodePattern().IsMatch(code).ShouldBeTrue(code);
            code.ShouldStartWith("W6");
        }
    }

    [Fact]
    public void The_table_composes_with_FS_01_s_without_a_collision()
    {
        // WarningMessageTable.Combine throws rather than picking a winner, so composing the two
        // real tables is the assertion that FS-11 minted no W1xxx twin of W6001 — the thing
        // FS-01 §4.5 rule 3 forbids by handing its reporting to FS-11 by code — and that FS-01
        // minted no W6xxx of its own.
        WarningMessageTable combined = ParseWarnings.Messages.Combine(RecalcWarnings.Messages);

        combined.Contains(RecalcWarnings.MissingCachedResult).ShouldBeTrue();
        combined.Contains(ParseWarnings.UnparseableNumericValue).ShouldBeTrue();
    }

    [Fact]
    public void W6001_names_the_sheet_and_its_count()
    {
        // FS-11 §2.2 step 4: the per-sheet count goes into the message template, and the per-cell
        // locations do not.
        RecalcWarnings.Messages.Format(RecalcWarnings.MissingCachedResult, ["Sheet1", 3])
            .ShouldBe("Sheet 'Sheet1': 3 formula cell(s) have no cached result and were rendered empty");
    }

    [Fact]
    public void W6002_takes_no_arguments()
    {
        // The template names neither a sheet nor a count: §2.3 emits it once per workbook and
        // says nothing about which condition fired.
        RecalcWarnings.Messages.Format(RecalcWarnings.ValuesMayBeStale, [])
            .ShouldBe("Workbook requests full recalculation on load or has an inconsistent calc "
                + "chain; cached values may be stale");
    }

    /// <summary>Rewrites the FS's named holes as positional ones, in order of appearance.</summary>
    private static string Positional(string message)
    {
        int next = 0;
        return Placeholder().Replace(
            message,
            _ => "{" + next++.ToString(CultureInfo.InvariantCulture) + "}");
    }

    /// <summary>One distinguishable argument per hole, so a swapped pair shows as a diff.</summary>
    private static string Argument(int index) =>
        "<" + index.ToString(CultureInfo.InvariantCulture) + ">";

    /// <summary>The same substitution <see cref="string.Format(IFormatProvider, string, object?[])"/>
    /// would make, done by hand over the FS's own text.</summary>
    private static string Fill(string template, int holes)
    {
        string filled = template;
        for (int index = 0; index < holes; index++)
        {
            filled = filled.Replace(
                "{" + index.ToString(CultureInfo.InvariantCulture) + "}",
                Argument(index),
                StringComparison.Ordinal);
        }

        return filled;
    }

    private static (string Code, string Severity, string Message) Row(string code) =>
        WarningTable().Single(row => string.Equals(row.Code, code, StringComparison.Ordinal));

    /// <summary>Every row of FS-11's own warning table, in document order.</summary>
    private static (string Code, string Severity, string Message)[] WarningTable() =>
    [
        .. CodeRow().Matches(WarningCodesSection()).Select(static match => (
            match.Groups["code"].Value,
            match.Groups["severity"].Value,

            // The FS wraps each template in double quotes; the registered table holds the text.
            match.Groups["message"].Value.Trim('"'))),
    ];

    /// <summary>The "## Warning codes" section of FS-11, up to the next heading.</summary>
    private static string WarningCodesSection()
    {
        string document = File.ReadAllText(RepoPaths.Fs11);
        int start = document.IndexOf("## Warning codes", StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, "FS-11 no longer has a '## Warning codes' heading.");

        int end = document.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>One row of the FS's markdown table: <c>| code | severity | message | when |</c>.</summary>
    [GeneratedRegex(
        @"^\|\s*(?<code>W[0-9]{4})\s*\|\s*(?<severity>[a-z/]+)\s*\|\s*(?<message>[^|]*?)\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRow();

    /// <summary>Anything that opens a code cell, however the rest of the row is shaped.</summary>
    [GeneratedRegex(@"^\|\s*W[0-9]{4}\b", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRowStart();

    /// <summary>A named hole in an FS message template.</summary>
    [GeneratedRegex(@"\{[a-zA-Z][a-zA-Z0-9]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
