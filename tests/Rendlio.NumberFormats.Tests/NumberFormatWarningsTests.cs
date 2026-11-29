using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The published warning table against the document it transcribes. FS-02's "Warning codes" section
/// is the only normative copy of the wording, so these read it rather than a second hand copy — the
/// same shape as <c>ParseWarningsTests.FsTable</c>, and for the same reason: a transcription that
/// falls behind the FS agrees with a production table that has fallen behind it too.
/// </summary>
public sealed class NumberFormatWarningsTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";
    private const string WarningCodesHeading = "## Warning codes";
    private const string DiagnosticSource = "src/Rendlio.NumberFormats/FormatDiagnostic.cs";

    /// <summary>
    /// A row of FS-02's Warning-codes table. The template cell admits an escaped pipe: W2110's
    /// wording prints <c>[$-{F800\|F400}]</c>, and a cell pattern that stopped at the backslash
    /// would silently truncate the one template whose wording is worth watching.
    /// </summary>
    private static readonly Regex CodeRow = new(
        @"^\|\s*(?<code>W2[0-9]{3})\s*\|\s*(?<severity>[a-z]+)\s*\|(?<template>(?:\\.|[^|\\])*)\|",
        RegexOptions.Multiline);

    private static readonly Regex CodeRowStart = new(
        @"^\|\s*W2[0-9]{3}\s*\|",
        RegexOptions.Multiline);

    private static readonly Regex NamedPlaceholder = new(
        @"\{[A-Za-z][A-Za-z0-9]*(?<spec>:[^}]+)?\}",
        RegexOptions.None);

    /// <summary>
    /// A member line of §1's <c>DiagnosticKind</c> index: member, code, feature id, status, and the
    /// § that pinned it. Mirrors <c>Fs02SeamContractTests.DiagnosticKindMember</c>, with the fourth
    /// cell captured as well — a member pointing at the wrong § is the same drift as a wrong id.
    /// </summary>
    /// <remarks>
    /// This pattern and the three below carry no backslash escape, and that is deliberate rather
    /// than stylistic: <c>[ ]</c> for a space and <c>[|]</c> for a pipe read the same and cannot be
    /// mangled in transit, which is how a raw control character reached an <c>InlineData</c> row on
    /// this work item. The multi-line walk that would need a <c>newline</c> escape is done in C#
    /// over <c>RepoPaths.Lines</c> instead.
    /// </remarks>
    private static readonly Regex FsIndexMember = new(
        "^[ ]{4}(?<member>[A-Za-z][A-Za-z0-9]*)[, }]+//[ ]*(?<code>W2[0-9]{3})[ ]*[|](?<id>[^|]*)[|](?<status>[^|]*)[|](?<anchor>.*)$",
        RegexOptions.Multiline);

    /// <summary>The <c>W21xx | id | status | §</c> tuple inside one member's flattened comment.</summary>
    private static readonly Regex IndexTuple = new(
        "(?<code>W2[0-9]{3})[ ]*[|](?<id>[^|]*)[|](?<status>[^|]*)[|](?<anchor>.*)$",
        RegexOptions.None);

    /// <summary>An enum member line — a bare identifier and its comma.</summary>
    private static readonly Regex MemberLine = new(
        "^(?<member>[A-Za-z][A-Za-z0-9]*),$",
        RegexOptions.None);

    /// <summary>Any XML doc tag, so a <c>&lt;c&gt;</c>-wrapped id compares against a bare one.</summary>
    private static readonly Regex Markup = new(
        "</?[A-Za-z][^>]*>|///",
        RegexOptions.None);

    /// <summary>Every row of FS-02's table: code, severity and template as the FS writes them.</summary>
    public static TheoryData<string, string, string> FsRows
    {
        get
        {
            var data = new TheoryData<string, string, string>();
            foreach ((string code, string severity, string template) in Table())
            {
                data.Add(code, severity, template);
            }

            return data;
        }
    }

    [Fact]
    public void The_FS_document_still_holds_the_table_this_module_transcribes()
    {
        // Read before anything is compared to it: a row parser that matched nothing would make
        // every theory below vacuous and all of them would pass.
        (string Code, string Severity, string Template)[] rows = Table();

        rows.Length.ShouldBe(CodeRowStart.Count(Section()));
        rows.Length.ShouldBe(13);
        rows.Select(static row => row.Code).ShouldBe(
            NumberFormatWarnings.Rows.Select(static row => row.Code),
            customMessage: "The module publishes FS-02's rows in FS order, so a row inserted in the "
                + "middle of the document should be visible as one here.");
    }

    /// <param name="code">The code.</param>
    /// <param name="severity">The severity column.</param>
    /// <param name="template">The template as the FS writes it.</param>
    [Theory]
    [MemberData(nameof(FsRows))]
    public void Every_row_the_FS_writes_is_published_with_the_FS_wording(
        string code,
        string severity,
        string template)
    {
        NumberFormatWarning row = NumberFormatWarnings.Rows
            .Single(candidate => string.Equals(candidate.Code, code, StringComparison.Ordinal));

        // The one rewrite this module is allowed: FS-02 writes named holes and the report's table
        // is string.Format, so they become positional in order of appearance. Specifiers survive.
        row.Template.ShouldBe(Positional(Unescape(template).Trim()), code);
        row.Severity.ShouldBe(Severity(severity), code);
    }

    [Fact]
    public void The_severity_column_uses_only_the_two_names_this_module_can_produce()
    {
        // §1 states DiagnosticSeverity omits Error because no row of this table carries it. That is
        // only defensible while it stays true of the document.
        foreach ((string code, string severity, string _) in Table())
        {
            severity.ShouldBeOneOf(["warn", "info"], code);
        }

        Enum.GetNames<DiagnosticSeverity>().ShouldBe(["Info", "Warn"]);
    }

    [Fact]
    public void Every_published_row_formats_through_the_report_table_the_adapter_will_build()
    {
        // FS-02 §1 consequence 2: a thin adapter in the referencing project builds the report's
        // table from these rows. Doing exactly that here is what proves the rows are usable —
        // Create throws on a duplicate or malformed code, so the sub-range is proved by construction.
        var table = WarningMessageTable.Create(
            NumberFormatWarnings.Rows.Select(
                static row => new WarningMessageDefinition(row.Code, row.Template)));

        foreach (NumberFormatWarning row in NumberFormatWarnings.Rows)
        {
            int number = int.Parse(row.Code[1..], CultureInfo.InvariantCulture);
            (number is >= 2100 and <= 2199).ShouldBeTrue(row.Code);
            table.Contains(row.Code).ShouldBeTrue(row.Code);

            object?[] arguments = [.. Enumerable.Repeat<object?>("x", Holes(row.Template))];
            Should.NotThrow(() => table.Format(row.Code, arguments), row.Code);
        }
    }

    /// <summary>
    /// No published row is an invalid composite format string. W2110 was the one that was: FS-02
    /// printed its human-readable either/or with single braces, which
    /// <see cref="string.Format(IFormatProvider, string, object?[])"/> reads as a malformed hole and
    /// rejects, and it threw the moment §15 rule 2 raised it. FS-02's table now spells the braces
    /// doubled (a maintainer decision). Stated as an empty <em>set</em> rather than a count, so the offending
    /// codes are named when it fails and no row is grandfathered by position.
    /// </summary>
    [Fact]
    public void No_published_row_is_an_invalid_composite_format_string()
    {
        var table = WarningMessageTable.Create(
            NumberFormatWarnings.Rows.Select(
                static row => new WarningMessageDefinition(row.Code, row.Template)));

        List<string> broken =
        [
            .. NumberFormatWarnings.Rows
                .Where(row =>
                {
                    try
                    {
                        table.Format(row.Code, [.. Enumerable.Repeat<object?>("x", Holes(row.Template))]);
                        return false;
                    }
                    catch (FormatException)
                    {
                        return true;
                    }
                })
                .Select(static row => row.Code),
        ];

        broken.ShouldBeEmpty();
    }

    [Fact]
    public void The_module_names_every_code_it_publishes_as_a_constant()
    {
        // A call site emitting a literal "W2103" would not move when the table does.
        string[] constants =
        [
            NumberFormatWarnings.InvalidFormatCode,
            NumberFormatWarnings.UnsupportedModifier,
            NumberFormatWarnings.BuiltInApproximated,
            NumberFormatWarnings.UnknownLocaleId,
            NumberFormatWarnings.NoConditionalSectionMatched,
            NumberFormatWarnings.NegativeDateUnder1900,
            NumberFormatWarnings.SubSecondClamped,
            NumberFormatWarnings.ExtraFillIgnored,
            NumberFormatWarnings.FormatCodeTooLong,
            NumberFormatWarnings.SystemFormatExpanded,
            NumberFormatWarnings.DateSerialOutOfRange,
            NumberFormatWarnings.BuiltInMachineComposed,
            NumberFormatWarnings.BuiltInProfileComposed,
        ];

        constants.Order(StringComparer.Ordinal).ShouldBe(
            NumberFormatWarnings.Rows.Select(static row => row.Code).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// §1's <see cref="DiagnosticKind"/> index and the published table have to cover each other:
    /// a kind whose code is not published is a decision nothing can word, and a published code no
    /// kind carries is wording nothing raises.
    /// </summary>
    [Fact]
    public void Every_diagnostic_kind_names_a_published_code_and_every_code_has_a_kind()
    {
        var published = NumberFormatWarnings.Rows.Select(static row => row.Code).ToHashSet(StringComparer.Ordinal);
        Dictionary<DiagnosticKind, string> index = KindsToCodes();

        Enum.GetValues<DiagnosticKind>().Length.ShouldBe(13);
        index.Count.ShouldBe(Enum.GetValues<DiagnosticKind>().Length);
        foreach ((DiagnosticKind kind, string code) in index)
        {
            published.ShouldContain(code, kind.ToString());
        }

        // Every code has a kind EXCEPT W2112 and W2113, and the exception is §5's carrier table
        // rather than an oversight: §16.3 and §16.4 raise them only at id → code resolution,
        // upstream of Compile, so there is no CompiledFormat for a kind to travel on. W2103 is in
        // the index because its other half — §15 rule 1's LCID high bits — does fire inside
        // Compile. Spelled as an exact list so a third code losing its kind still fails.
        index.Values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ShouldBe(
                published.Except(
                        [
                            NumberFormatWarnings.BuiltInMachineComposed,
                            NumberFormatWarnings.BuiltInProfileComposed,
                        ],
                        StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal));

        // W2102 is the code three kinds share, because §1 splits a kind per feature id the code
        // reports against; every other code belongs to exactly one kind.
        index.Values.Count(static code =>
            string.Equals(code, NumberFormatWarnings.UnsupportedModifier, StringComparison.Ordinal))
            .ShouldBe(3);
    }

    /// <summary>
    /// The kind → code map, hand-written from §1's index so it is double entry against the emitters
    /// rather than a read-back of them.
    /// </summary>
    private static Dictionary<DiagnosticKind, string> KindsToCodes() => new()
    {
        [DiagnosticKind.InvalidFormatCode] = NumberFormatWarnings.InvalidFormatCode,
        [DiagnosticKind.CjkEraModifier] = NumberFormatWarnings.UnsupportedModifier,
        [DiagnosticKind.ThaiCalendarModifier] = NumberFormatWarnings.UnsupportedModifier,
        [DiagnosticKind.UnrecognisedBracketedModifier] = NumberFormatWarnings.UnsupportedModifier,
        [DiagnosticKind.LocaleHighBitsStripped] = NumberFormatWarnings.BuiltInApproximated,
        [DiagnosticKind.UnknownLocaleId] = NumberFormatWarnings.UnknownLocaleId,
        [DiagnosticKind.NoConditionalSectionMatched] = NumberFormatWarnings.NoConditionalSectionMatched,
        [DiagnosticKind.NegativeDateUnder1900] = NumberFormatWarnings.NegativeDateUnder1900,
        [DiagnosticKind.SubSecondPrecisionClamped] = NumberFormatWarnings.SubSecondClamped,
        [DiagnosticKind.ExtraFillTokenIgnored] = NumberFormatWarnings.ExtraFillIgnored,
        [DiagnosticKind.FormatCodeTooLong] = NumberFormatWarnings.FormatCodeTooLong,
        [DiagnosticKind.SystemFormatExpanded] = NumberFormatWarnings.SystemFormatExpanded,
        [DiagnosticKind.DateSerialOutOfRange] = NumberFormatWarnings.DateSerialOutOfRange,
    };

    private static DiagnosticSeverity Severity(string spelling) => spelling switch
    {
        "warn" => DiagnosticSeverity.Warn,
        "info" => DiagnosticSeverity.Info,
        _ => throw new InvalidOperationException(
            $"FS-02 spells this severity '{spelling}', which DiagnosticSeverity has no member for. "
            + "§1 states the omission of WarningSeverity.Error is deliberate because no row carries "
            + "it; picking a branch here would be inventing the rule instead."),
    };

    /// <summary>Markdown cell escaping removed: <c>\|</c> is a literal pipe, not a cell break.</summary>
    private static string Unescape(string cell) => cell.Replace(@"\|", "|", StringComparison.Ordinal);

    private static string Positional(string template)
    {
        int next = 0;
        return NamedPlaceholder.Replace(
            template,
            match => "{" + next++.ToString(CultureInfo.InvariantCulture) + match.Groups["spec"].Value + "}");
    }

    private static int Holes(string template) =>
        Regex.Matches(template, @"\{[0-9]", RegexOptions.None)
            .Select(static match => match.Value[1] - '0')
            .DefaultIfEmpty(-1)
            .Max() + 1;

    private static (string Code, string Severity, string Template)[] Table() =>
    [
        .. CodeRow.Matches(Section()).Select(static row => (
            row.Groups["code"].Value,
            row.Groups["severity"].Value,
            row.Groups["template"].Value)),
    ];

    /// <summary>
    /// The C# <see cref="DiagnosticKind"/> index against §1's, member for member. FS-02 §1
    /// consequence 1 makes those twelve comments <b>normative</b> — "restated exhaustively, one line
    /// per member … the adapter looks it up, it never derives it" — so a wrong id in one is a wrong
    /// <c>Features.*</c> constant at the FS-03 call site.
    /// </summary>
    /// <remarks>
    /// This is the mirror the other guards were missing, and the gap was not hypothetical: the
    /// <see cref="DiagnosticKind.UnrecognisedBracketedModifier"/> row named a work item instead of
    /// <c>F-NUM-lang-modifier</c> for a whole review round after the id was registered, and nothing
    /// caught it. <c>Every_diagnostic_kind_names_a_published_code_and_every_code_has_a_kind</c>
    /// checks kind ↔ <em>code</em>, <c>Fs02SeamContractTests</c> compares FS-02's tables against
    /// each other, and its deferral-marker scan reads <c>docs/FS/*.md</c> only — which is exactly
    /// why a stale marker in <c>src/</c> survived a whole round. This reads both sides.
    /// </remarks>
    [Fact]
    public void The_C_sharp_diagnostic_index_restates_S1s_index_member_for_member()
    {
        string[] published = SourceIndex();
        string[] specified = FsIndex();

        // Asserted before the comparison: a pattern that matched nothing on either side would make
        // the comparison vacuous and pass.
        specified.Length.ShouldBe(Enum.GetValues<DiagnosticKind>().Length);
        published.Length.ShouldBe(Enum.GetValues<DiagnosticKind>().Length);

        published.ShouldBe(
            specified,
            customMessage: "The DiagnosticKind doc comments in "
                + DiagnosticSource
                + " are FS-02 §1's index restated, and the two have drifted. §1 is the requirement: "
                + "fix the C# side, or change §1 first and then the C# side.");
    }

    /// <summary>§1's index rows, as <c>member | code | id | status | §</c>.</summary>
    private static string[] FsIndex() =>
    [
        .. FsIndexMember.Matches(RepoPaths.Text(Fs02)).Select(static row => Row(
            row.Groups["member"].Value,
            row.Groups["code"].Value,
            row.Groups["id"].Value,
            row.Groups["status"].Value,
            row.Groups["anchor"].Value)),
    ];

    /// <summary>The same rows, read out of the enum's own doc comments.</summary>
    private static string[] SourceIndex()
    {
        string[] lines = RepoPaths.Lines(DiagnosticSource);
        int start = Array.FindIndex(
            lines,
            static line => line.StartsWith(
                "public enum " + nameof(DiagnosticKind),
                StringComparison.Ordinal));
        start.ShouldBeGreaterThanOrEqualTo(0, DiagnosticSource);
        int end = Array.FindIndex(
            lines,
            start,
            static line => string.Equals(line, "}", StringComparison.Ordinal));
        end.ShouldBeGreaterThan(start, DiagnosticSource);

        var rows = new List<string>();
        var documentation = new List<string>();
        for (int index = start; index < end; index++)
        {
            string line = lines[index].Trim();
            if (line.StartsWith("///", StringComparison.Ordinal))
            {
                documentation.Add(line);
                continue;
            }

            Match member = MemberLine.Match(line);
            if (member.Success && documentation.Count > 0)
            {
                string comment = Plain(string.Join(" ", documentation));
                Match tuple = IndexTuple.Match(comment);
                tuple.Success.ShouldBeTrue(
                    customMessage: $"{member.Groups["member"].Value}'s doc comment does not restate "
                        + $"§1's 'W21xx | id | status | §' index row. It reads: {comment}");

                rows.Add(Row(
                    member.Groups["member"].Value,
                    tuple.Groups["code"].Value,
                    tuple.Groups["id"].Value,
                    tuple.Groups["status"].Value,
                    tuple.Groups["anchor"].Value));
            }

            documentation.Clear();
        }

        return [.. rows];
    }

    /// <summary>
    /// One index row, normalised so the two spellings of the same fact compare equal: the FS pads
    /// its columns and quotes ids in backticks, while the C# side wraps them in <c>&lt;c&gt;</c> and
    /// continues the § cell into prose after an em dash. Only that cell's <em>head</em> is compared,
    /// because the head is all the FS row carries.
    /// </summary>
    private static string Row(string member, string code, string id, string status, string anchor) =>
        string.Join(
            " | ",
            member.Trim(),
            code.Trim(),
            Plain(id),
            Plain(status),
            Plain(anchor).Split(" — ")[0].Trim());

    /// <summary>Doc markup, backticks and column padding removed; whitespace runs collapsed.</summary>
    /// <remarks>
    /// A tag is deleted rather than replaced with a space, so <c>(&lt;c&gt;s.0&lt;/c&gt; row)</c> and
    /// the FS's backticked <c>(`s.0` row)</c> normalise to the same <c>(s.0 row)</c>. Every tag in
    /// these comments hugs the token it wraps, with the spaces outside it, so deleting cannot glue
    /// two words together — and the line join has already put a space between lines.
    /// </remarks>
    private static string Plain(string text) =>
        string.Join(
            " ",
            Markup.Replace(text, string.Empty)
                .Replace("`", string.Empty, StringComparison.Ordinal)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Section()
    {
        string document = RepoPaths.Text(Fs02);
        int start = document.IndexOf(WarningCodesHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{WarningCodesHeading}' is gone from {Fs02}");
        int end = document.IndexOf("\n## ", start + WarningCodesHeading.Length, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
