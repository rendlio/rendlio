using System.Text.RegularExpressions;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// Holds <see cref="TextWarnings"/> to FS-06's own warning-code table: the same nine codes, the
/// same wording, and the severities the call sites in this project assume.
/// </summary>
/// <remarks>
/// The table is the reason a code always reads the same way (FS-09 §6), so a template edited in one
/// of the two places and not the other is exactly the drift worth a gate. Parsed out of the FS
/// rather than transcribed here for the same reason.
/// </remarks>
public sealed partial class TextWarningsTests
{
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";

    private const string WarningsHeading = "## Warning codes";

    /// <summary>
    /// The severity each code this project emits carries, as FS-06's own table states it. Read back
    /// out of the FS below, so the pairing is checked rather than restated.
    /// </summary>
    private static readonly (string Code, string Severity)[] EmittedSeverities =
    [
        (TextWarnings.NoMetricCompatibleSubstitute, "warn"),
        (TextWarnings.MetricCompatibleSubstitution, "info"),
        (TextWarnings.FontNotAvailable, "warn"),
        (TextWarnings.MissingGlyphs, "warn"),
        (TextWarnings.RightToLeftDetected, "warn"),
        (TextWarnings.CjkTextDetected, "warn"),
        (TextWarnings.FontFileUnreadable, "warn"),
        (TextWarnings.EmbeddingRestricted, "warn"),
        (TextWarnings.StyleFaceMissing, "info"),
        (TextWarnings.CharactersFromAnotherFont, "warn"),
    ];

    /// <summary>A named hole in an FS message template, e.g. <c>{requested}</c> or <c>{bold/italic}</c>.</summary>
    [GeneratedRegex(@"\{[^{}]+\}", RegexOptions.CultureInvariant)]
    private static partial Regex NamedHole();

    [Fact]
    public void The_table_carries_every_FS_06_row_and_no_others()
    {
        List<(string Code, string Severity, string Template)> rows = Rows();

        rows.Count.ShouldBe(10);
        foreach ((string code, _, string template) in rows)
        {
            TextWarnings.Messages.Contains(code).ShouldBeTrue(code);
            TextWarnings.Messages.Format(code, Arguments(template)).ShouldBe(template, code);
        }

        // And nothing beyond them: a code registered here that FS-06 does not publish would be a
        // sentence no document owns.
        foreach (string code in RegisteredCodes())
        {
            rows.Select(static row => row.Code).ShouldContain(code);
        }
    }

    [Fact]
    public void Every_registered_code_is_in_the_FS_06_range()
    {
        // FS-00 §8 gives this module W5001–W5099. A code outside it belongs to another module's
        // table, and Combine would then throw at composition rather than here.
        foreach (string code in RegisteredCodes())
        {
            WarningMessageTable.CodePattern().IsMatch(code).ShouldBeTrue(code);
            int number = int.Parse(code[1..], System.Globalization.CultureInfo.InvariantCulture);
            number.ShouldBeInRange(5001, 5099);
        }
    }

    [Fact]
    public void The_severities_the_call_sites_assume_are_the_ones_FS_06_states()
    {
        List<(string Code, string Severity, string Template)> rows = Rows();

        foreach ((string code, string severity) in EmittedSeverities)
        {
            rows.Single(row => string.Equals(row.Code, code, StringComparison.Ordinal))
                .Severity.ShouldBe(severity, code);
        }
    }

    [Fact]
    public void The_table_composes_with_the_other_modules_that_own_a_range()
    {
        // FS-00 §8 partitions the ranges and Combine throws rather than picking a winner, so this
        // is the cheapest possible check that FS-06's block does not overlap FS-01's.
        WarningMessageTable composed = TextWarnings.Messages.Combine(ParseWarnings.Messages);

        composed.Contains(TextWarnings.StyleFaceMissing).ShouldBeTrue();
        composed.Contains(ParseWarnings.NotAZipArchive).ShouldBeTrue();
    }

    [Fact]
    public void Registering_the_table_twice_is_refused()
    {
        // Later children of this front emit these codes; they never re-publish the rows. This is
        // what makes that a rule rather than a convention.
        Should.Throw<ArgumentException>(() => TextWarnings.Messages.Combine(TextWarnings.Messages));
    }

    [Theory]
    [InlineData(true, true, "bold italic")]
    [InlineData(true, false, "bold")]
    [InlineData(false, true, "italic")]
    [InlineData(false, false, "regular")]
    public void W5009_spells_the_requested_style(bool bold, bool italic, string expected) =>
        TextWarnings.DescribeStyle(bold, italic).ShouldBe(expected);

    /// <summary>Every code <see cref="TextWarnings"/> declares as a constant.</summary>
    private static IReadOnlyList<string> RegisteredCodes() =>
        [.. typeof(TextWarnings)
            .GetFields()
            .Where(static field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(static field => (string)field.GetRawConstantValue()!)
            .Where(static value => WarningMessageTable.CodePattern().IsMatch(value))];

    /// <summary>FS-06's warning-code table, row by row.</summary>
    private static List<(string Code, string Severity, string Template)> Rows()
    {
        string markdown = TextRepoPaths.Doc(Fs06);
        int start = markdown.IndexOf(WarningsHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, WarningsHeading);

        int end = markdown.IndexOf("\n## ", start + WarningsHeading.Length, StringComparison.Ordinal);
        string section = end < 0 ? markdown[start..] : markdown[start..end];

        List<(string Code, string Severity, string Template)> rows = [];
        foreach (string line in section.Split('\n'))
        {
            string[] cells = line.Split('|');
            if (cells.Length < 5)
            {
                continue;
            }

            string code = cells[1].Trim();
            if (!WarningMessageTable.CodePattern().IsMatch(code))
            {
                continue;
            }

            rows.Add((code, cells[2].Trim(), cells[3].Trim()));
        }

        return rows;
    }

    /// <summary>
    /// The arguments that fill one FS template: its named holes, in order, spelled as themselves.
    /// </summary>
    /// <remarks>
    /// Filling each hole with its own name is what makes the comparison a comparison of wording:
    /// the registered template and the FS template render to the same sentence only if the literal
    /// text between the holes, and the order of the holes, both match.
    /// </remarks>
    private static IReadOnlyList<object?> Arguments(string template) =>
        [.. NamedHole().Matches(template).Select(static match => (object?)match.Value)];
}
