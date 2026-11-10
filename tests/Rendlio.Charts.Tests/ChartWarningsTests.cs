using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <see cref="ChartWarnings"/> against FS-05's own Warning-codes table — every code, every
/// severity, every word of every template.
/// </summary>
/// <remarks>
/// <para>
/// FS-09 §6 puts warning wording in a table "beside the code table in the owning FS module", which
/// makes the FS the oracle rather than a comment. So the table is parsed out of the document: a code
/// added to FS-05 without a row here fails, a row here that FS-05 does not publish fails, and a
/// template reworded on one side alone fails. The comparison is character-exact, which is what
/// catches the difference that matters most in this table — W4021 ends in a full stop and the twenty
/// rows above it do not, and either side could be "corrected" by a well-meaning editor.
/// </para>
/// <para>
/// The one mechanical difference is the placeholder spelling: FS-05 writes named holes and
/// <see cref="WarningMessageTable.Format"/> takes positional ones, so the comparison renumbers the
/// FS's holes in FS order before comparing. A template whose holes were REORDERED would then read
/// the same here and format differently at the call site, which is what
/// <see cref="The_two_codes_section_12_raises_format_the_way_their_FS_rows_read"/> covers.
/// </para>
/// </remarks>
public sealed class ChartWarningsTests
{
    /// <summary>
    /// One row of FS-05's Warning-codes table: <c>| code | severity | template | when |</c>.
    /// Unlike FS-03's, FS-05 writes its templates unbackticked, so the cell is taken whole and
    /// trimmed.
    /// </summary>
    private static readonly Regex TableRow = new(
        @"^\|\s*(?<code>W40[0-9]{2})\s*\|\s*(?<severity>warn|info|error)\s*\|(?<template>[^|]*)\|(?<when>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>A named hole in an FS template.</summary>
    private static readonly Regex NamedHole = new(@"\{(?<name>[a-zA-Z][a-zA-Z0-9]*)\}", RegexOptions.None);

    [Fact]
    public void The_module_registers_exactly_the_codes_FS05_publishes()
    {
        // Read before anything is compared to it: a table parser that matched nothing would make
        // every assertion below vacuous.
        List<Match> rows = Rows();

        rows.Count.ShouldBe(21);

        ChartWarnings.Rows.Select(static row => row.Code)
            .ShouldBe(rows.Select(static row => row.Groups["code"].Value));

        // The codes are FS-00 §8's W40xx sub-range and nothing else claims them. FS-01 owns W41xx
        // and publishes it in Rendlio.Ooxml.ParseWarnings, so "starts with W4" is not enough.
        foreach (ChartWarning row in ChartWarnings.Rows)
        {
            row.Code.ShouldStartWith("W40");
            ChartWarnings.Messages.Contains(row.Code).ShouldBeTrue(row.Code);
        }
    }

    [Fact]
    public void Every_template_is_the_FS_wording_with_its_holes_renumbered_in_FS_order()
    {
        List<Match> rows = Rows();

        for (int index = 0; index < rows.Count; index++)
        {
            string code = rows[index].Groups["code"].Value;
            string expected = Positional(rows[index].Groups["template"].Value.Trim());

            ChartWarnings.Rows[index].Template.ShouldBe(expected, customMessage: code);
        }
    }

    [Fact]
    public void Every_severity_is_the_column_FS05_assigns_the_row()
    {
        List<Match> rows = Rows();

        for (int index = 0; index < rows.Count; index++)
        {
            string code = rows[index].Groups["code"].Value;
            WarningSeverity expected = rows[index].Groups["severity"].Value switch
            {
                "info" => WarningSeverity.Info,
                "warn" => WarningSeverity.Warn,
                "error" => WarningSeverity.Error,
                _ => throw new InvalidOperationException(rows[index].Value),
            };

            ChartWarnings.Severity(code).ShouldBe(expected, customMessage: code);
        }
    }

    [Fact]
    public void Every_registered_template_formats_with_the_number_of_arguments_it_declares()
    {
        // A template is only as good as its ability to be formatted: an unescaped brace, or a hole
        // with no argument behind it, throws at the emit site rather than here. FS-02's W2110 is the
        // published row that did exactly that, which is why this sweep exists at all.
        foreach (ChartWarning row in ChartWarnings.Rows)
        {
            int holes = Enumerable.Range(0, 8)
                .Count(index => row.Template.Contains(
                    string.Create(CultureInfo.InvariantCulture, $"{{{index}}}"),
                    StringComparison.Ordinal));

            object?[] arguments = [.. Enumerable.Range(0, holes).Select(static index => (object?)index)];

            Should.NotThrow(() => ChartWarnings.Messages.Format(row.Code, arguments), row.Code);
        }
    }

    [Fact]
    public void The_two_codes_section_12_raises_format_the_way_their_FS_rows_read()
    {
        // The half of the table this stage actually emits, spelled out end to end so a hole that got
        // renumbered on one side is visible as text rather than as a shape. The other nineteen rows
        // belong to the M1S renderers and are registered ahead of them on purpose.
        ChartWarnings.Messages
            .Format(ChartWarnings.ChartNotRendered, ["xl/charts/chart1.xml", "pieChart"])
            .ShouldBe("Chart 'xl/charts/chart1.xml' (pieChart) not rendered.");

        ChartWarnings.Messages
            .Format(ChartWarnings.ChartXmlMalformed, ["not well-formed XML at line 1, column 92"])
            .ShouldBe("Chart XML malformed (not well-formed XML at line 1, column 92); chart skipped");
    }

    [Fact]
    public void The_table_composes_with_the_other_modules_rather_than_colliding_with_them()
    {
        // FS-00 §8 partitions the ranges and WarningMessageTable.Combine throws rather than picking a
        // winner, so this is the assertion that FS-05 claims its own range and no other. A second
        // FS-05 table anywhere would be a hard failure at composition, which is the property that
        // lets the M1S family renderers EMIT these codes without re-registering them.
        var other = WarningMessageTable.Create(
            [new WarningMessageDefinition("W4101", "FS-01's own row, in the same W4xxx range")]);

        WarningMessageTable combined = ChartWarnings.Messages.Combine(other);

        combined.Contains("W4101").ShouldBeTrue();
        combined.Contains(ChartWarnings.ChartNotRendered).ShouldBeTrue();

        Should.Throw<ArgumentException>(() => ChartWarnings.Messages.Combine(ChartWarnings.Messages));
    }

    [Fact]
    public void A_code_outside_the_table_is_refused_rather_than_defaulted()
    {
        Should.Throw<ArgumentException>(() => ChartWarnings.Severity("W9999"))
            .ParamName.ShouldBe("code");
        Should.Throw<ArgumentException>(() => ChartWarnings.Messages.Format("W9999", []));

        // W4101 is FS-01's, in the shared W4xxx range and next door to this table's own numbers.
        // A module that claimed "everything beginning W4" would answer for it, and it must not.
        Should.Throw<ArgumentException>(() => ChartWarnings.Severity("W4101"));
    }

    /// <summary>FS-05's Warning-codes table, parsed out of the section that carries it.</summary>
    /// <returns>The rows, in document order.</returns>
    private static List<Match> Rows()
    {
        string document = RepoPaths.Text(RepoPaths.Fs05);
        int start = document.IndexOf("## Warning codes", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "FS-05's Warning-codes heading is gone");
        int end = document.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, "FS-05's Warning-codes section is unterminated");

        return TableRow.Matches(document[start..end]).ToList();
    }

    /// <summary>An FS template with its named holes renumbered positionally, in FS order.</summary>
    /// <param name="template">The template as FS-05 writes it.</param>
    /// <returns>The composite format string.</returns>
    private static string Positional(string template)
    {
        int next = 0;
        return NamedHole.Replace(
            template,
            match => string.Create(CultureInfo.InvariantCulture, $"{{{next++}}}"));
    }
}
