using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="LayoutWarnings"/> against FS-03's own Warning-codes table — every code, every
/// severity, every word of every template.
/// </summary>
/// <remarks>
/// <para>
/// FS-09 §6 puts warning wording in a table "beside the code table in the owning FS module", which
/// makes the FS the oracle rather than a comment. So the table is parsed out of the document: a code
/// added to FS-03 without a row here fails, a row here that FS-03 does not publish fails, and a
/// template reworded on one side alone fails. That last one is the reason the comparison is
/// character-exact — W3002's separator is an en dash and W3008's is a literal ampersand, and either
/// could be "corrected" on one side by a well-meaning editor.
/// </para>
/// <para>
/// The one mechanical difference is the placeholder spelling: FS-03 writes named holes and
/// <see cref="WarningMessageTable.Format"/> takes positional ones, so the comparison renumbers the
/// FS's holes in FS order before comparing. A template whose holes were REORDERED would then read
/// the same here and format differently at the call site, which is what the round-trip below covers.
/// </para>
/// </remarks>
public sealed class LayoutWarningsTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <summary>One row of FS-03's Warning-codes table: <c>| code | severity | template | when |</c>.</summary>
    private static readonly Regex TableRow = new(
        @"^\|\s*(?<code>W3[0-9]{3})\s*\|\s*(?<severity>warn|info|error)\s*\|\s*`(?<template>[^`]*)`\s*\|"
            + @"(?<when>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>A named hole in an FS template.</summary>
    private static readonly Regex NamedHole = new(@"\{(?<name>[a-zA-Z][a-zA-Z0-9]*)\}", RegexOptions.None);

    [Fact]
    public void The_module_registers_exactly_the_codes_FS03_publishes()
    {
        // Read before anything is compared to it: a table parser that matched nothing would make
        // every assertion below vacuous.
        List<Match> rows = Rows();

        rows.Count.ShouldBe(21);

        LayoutWarnings.Rows.Select(static row => row.Code)
            .ShouldBe(rows.Select(static row => row.Groups["code"].Value));

        // The codes are FS-00 §8's W3xxx range and nothing else claims them.
        foreach (LayoutWarning row in LayoutWarnings.Rows)
        {
            row.Code.ShouldStartWith("W3");
            LayoutWarnings.Messages.Contains(row.Code).ShouldBeTrue(row.Code);
        }
    }

    [Fact]
    public void Every_template_is_the_FS_wording_with_its_holes_renumbered_in_FS_order()
    {
        List<Match> rows = Rows();

        for (int index = 0; index < rows.Count; index++)
        {
            string code = rows[index].Groups["code"].Value;
            string expected = Positional(rows[index].Groups["template"].Value);

            LayoutWarnings.Rows[index].Template.ShouldBe(expected, customMessage: code);
        }
    }

    [Fact]
    public void Every_severity_is_the_column_FS03_assigns_the_row()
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

            LayoutWarnings.Severity(code).ShouldBe(expected, customMessage: code);
        }
    }

    [Fact]
    public void Every_registered_template_formats_with_the_number_of_arguments_it_declares()
    {
        // A template is only as good as its ability to be formatted: an unescaped brace, or a hole
        // with no argument behind it, throws at the emit site rather than here. FS-02's W2110 is the
        // published row that did exactly that, which is why this sweep exists at all.
        foreach (LayoutWarning row in LayoutWarnings.Rows)
        {
            int holes = Enumerable.Range(0, 8)
                .Count(index => row.Template.Contains(
                    string.Create(CultureInfo.InvariantCulture, $"{{{index}}}"),
                    StringComparison.Ordinal));

            object?[] arguments = [.. Enumerable.Range(0, holes).Select(static index => (object?)index)];

            Should.NotThrow(() => LayoutWarnings.Messages.Format(row.Code, arguments), row.Code);
        }
    }

    [Fact]
    public void The_five_codes_section_5_raises_format_the_way_their_FS_rows_read()
    {
        // The half of the table this front actually emits, spelled out end to end so a hole that got
        // renumbered on one side is visible as text rather than as a shape.
        LayoutWarnings.Messages.Format(LayoutWarnings.UnknownPaperSize, [99])
            .ShouldBe("Unknown paperSize 99; Letter substituted");
        LayoutWarnings.Messages.Format(LayoutWarnings.ScaleClamped, [500, 400])
            .ShouldBe("scale 500 outside 10–400; clamped to 400");
        LayoutWarnings.Messages.Format(LayoutWarnings.BackgroundImageNotPrinted, [])
            .ShouldBe("Sheet background image not printed (matches Excel)");
        LayoutWarnings.Messages.Format(LayoutWarnings.CellCommentsNotSupported, ["asDisplayed"])
            .ShouldBe("cellComments='asDisplayed': not every note is printed as in Excel");
        LayoutWarnings.Messages.Format(LayoutWarnings.PrintOptionIgnored, ["blackAndWhite"])
            .ShouldBe("The print option blackAndWhite is not supported yet and is ignored");
    }

    [Fact]
    public void The_table_composes_with_the_other_modules_rather_than_colliding_with_them()
    {
        // FS-00 §8 partitions the ranges and WarningMessageTable.Combine throws rather than picking a
        // winner, so this is the assertion that FS-03 claims its own range and no other. A second
        // FS-03 table anywhere would be a hard failure at composition, which is the property that
        // lets sibling children EMIT these codes without re-registering them.
        var other = WarningMessageTable.Create(
            [new WarningMessageDefinition("W1001", "somebody else's row")]);

        WarningMessageTable combined = LayoutWarnings.Messages.Combine(other);

        combined.Contains("W1001").ShouldBeTrue();
        combined.Contains(LayoutWarnings.UnknownPaperSize).ShouldBeTrue();

        Should.Throw<ArgumentException>(() => LayoutWarnings.Messages.Combine(LayoutWarnings.Messages));
    }

    [Fact]
    public void A_code_outside_the_table_is_refused_rather_than_defaulted()
    {
        Should.Throw<ArgumentException>(() => LayoutWarnings.Severity("W9999"))
            .ParamName.ShouldBe("code");
        Should.Throw<ArgumentException>(() => LayoutWarnings.Messages.Format("W9999", []));
    }

    /// <summary>FS-03's Warning-codes table, parsed out of the section that carries it.</summary>
    /// <returns>The rows, in document order.</returns>
    private static List<Match> Rows()
    {
        string document = RepoPaths.Text(Fs03);
        int start = document.IndexOf("## Warning codes", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "FS-03's Warning-codes heading is gone");
        int end = document.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, "FS-03's Warning-codes section is unterminated");

        return TableRow.Matches(document[start..end]).ToList();
    }

    /// <summary>An FS template with its named holes renumbered positionally, in FS order.</summary>
    /// <param name="template">The template as FS-03 writes it.</param>
    /// <returns>The composite format string.</returns>
    private static string Positional(string template)
    {
        int next = 0;
        return NamedHole.Replace(
            template,
            match => string.Create(CultureInfo.InvariantCulture, $"{{{next++}}}"));
    }
}
