using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Render.Pdf;
using Rendlio.Report;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// Holds <see cref="PngWarnings"/> to FS-07's own warning-code table, and — because this project
/// links both back-ends — holds the <b>partition</b> of that table between the two modules that
/// publish it.
/// </summary>
/// <remarks>
/// <para>
/// FS-00 §8 gives the whole <c>W7xxx</c> block to FS-07, and FS-00 §4 makes the two back-ends
/// siblings that must not reference each other — so the block is published in two tables:
/// <see cref="PdfWarnings"/>' four rows and <see cref="PngWarnings"/>' one. Neither module's own
/// suite can see the other's, and this project already references both for FS-07's
/// <c>PNG/pdf-raster-agreement</c> row, which makes it the one place the partition is checkable:
/// an FS row that <em>neither</em> module registers, or one that both do, reddens here.
/// </para>
/// <para>
/// The rows are parsed out of the FS rather than transcribed — a transcription checked against a
/// transcription agrees with itself whatever either says. Same shape, and same reason, as
/// <c>tests/Rendlio.Render.Pdf.Tests/Fs07WarningTableTests.cs</c>, which keeps the other half's
/// wording and severities and defers the partition to this file.
/// </para>
/// </remarks>
public sealed partial class Fs07PngWarningTableTests
{
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    private const string WarningsHeading = "## Warning codes";

    /// <summary>The severity FS-07's table states for this module's row, checked against the FS.</summary>
    private static readonly (string Code, string Severity)[] Severities =
    [
        (PngWarnings.ImageNotDrawn, "warn"),
    ];

    /// <summary>A named hole in an FS message template, e.g. <c>{reason}</c>.</summary>
    [GeneratedRegex(@"\{[^{}]+\}", RegexOptions.CultureInvariant)]
    private static partial Regex NamedHole();

    [Fact]
    public void This_modules_table_carries_its_FS_07_rows_and_no_others()
    {
        List<(string Code, string Severity, string Template)> rows = Rows();

        foreach (string code in RegisteredCodes(typeof(PngWarnings)))
        {
            (string Code, string Severity, string Template) row = rows.Single(
                candidate => string.Equals(candidate.Code, code, StringComparison.Ordinal));

            Assert.True(PngWarnings.Messages.Contains(code), code);
            Assert.Equal(row.Template, PngWarnings.Messages.Format(code, Arguments(row.Template)));
        }

        // The cardinal is pinned on purpose: derived from Severities.Length it would be satisfied
        // by editing Severities, and this assertion exists to make a row added to the FS an edit
        // here rather than a silent widening. Assert.Single is xUnit2013's spelling of the
        // cardinal, and it reddens on a second row exactly as the literal did.
        Assert.Single(RegisteredCodes(typeof(PngWarnings)));
        Assert.Equal(RegisteredCodes(typeof(PngWarnings)).Count, Severities.Length);
    }

    [Fact]
    public void The_registered_codes_are_the_ones_the_module_declares()
    {
        // The reflection sweep is what makes the census below non-vacuous, so it has to find
        // something. A renamed constant would otherwise empty it.
        Assert.Equal([PngWarnings.ImageNotDrawn], RegisteredCodes(typeof(PngWarnings)));
    }

    [Fact]
    public void Every_FS_07_row_is_registered_by_exactly_one_of_the_two_back_ends()
    {
        // The partition, and the reason this file is in this project. FS-07's table is one census
        // over two tables: a code registered by neither would be a sentence no module can format —
        // a FormatException at the moment a warning is raised, in production — and one registered
        // by both is what WarningMessageTable.Combine throws on when the engine composes them,
        // which is a hard failure with no line number in the FS.
        List<(string Code, string Severity, string Template)> rows = Rows();

        // Six, literally: five PDF rows and one raster row — W7006 joined them when FS-07 §6's
        // image table landed in the PDF back-end (RE-1231), and it is claimed by PdfWarnings, which
        // is what the partition below re-proves. A seventh added to the FS reds here and names the
        // module that has to claim it.
        Assert.Equal(6, rows.Count);

        string[] pdf = [.. RegisteredCodes(typeof(PdfWarnings))];
        string[] png = [.. RegisteredCodes(typeof(PngWarnings))];

        Assert.Empty(pdf.Intersect(png, StringComparer.Ordinal));
        Assert.Equal(
            rows.Select(row => row.Code).Order(StringComparer.Ordinal),
            pdf.Concat(png).Order(StringComparer.Ordinal));

        // And each row's wording comes from whichever of the two tables claims it, so a template
        // moved to the wrong module would still be spelled — by the module that does not own the
        // row — and this is what catches that.
        foreach ((string code, _, string template) in rows)
        {
            WarningMessageTable owner = png.Contains(code, StringComparer.Ordinal)
                ? PngWarnings.Messages
                : PdfWarnings.Messages;

            Assert.True(owner.Contains(code), code);
            Assert.Equal(template, owner.Format(code, Arguments(template)));
        }
    }

    [Fact]
    public void Every_registered_code_is_in_the_FS_07_range()
    {
        // FS-00 §8 gives W7xxx — PDF and PNG output — to FS-07. A code outside it belongs to
        // another module's table, and Combine would then throw at composition rather than here.
        foreach (string code in RegisteredCodes(typeof(PngWarnings)))
        {
            Assert.True(WarningMessageTable.CodePattern().IsMatch(code), code);
            Assert.InRange(int.Parse(code[1..], CultureInfo.InvariantCulture), 7000, 7999);
        }
    }

    [Fact]
    public void The_severity_FS_07_states_is_the_one_this_module_assumes()
    {
        List<(string Code, string Severity, string Template)> rows = Rows();

        foreach ((string code, string severity) in Severities)
        {
            Assert.Equal(
                severity,
                rows.Single(row => string.Equals(row.Code, code, StringComparison.Ordinal)).Severity);
        }
    }

    [Fact]
    public void The_template_formats_with_the_arguments_its_holes_imply()
    {
        // WarningMessageTable.Format runs every template through string.Format, so an unescaped
        // brace is a FormatException at the moment a warning is raised — in production, at the
        // least convenient time. Rendering it here is what moves that to now. Both holes are
        // filled the way PngImageReport fills them: the id as a number, the reason as one of the
        // published phrases (FS-09 §6 does not let a call site word it).
        Assert.Equal(
            "Image '2' not drawn: its bytes could not be decoded.",
            PngWarnings.Messages.Format(
                PngWarnings.ImageNotDrawn,
                [2, PngWarnings.ImageNotDrawnReasons(PngImageFallback.Undecodable)]));
    }

    [Fact]
    public void Registering_the_table_twice_is_refused() =>
        // Later children of this front emit this code; they never re-publish the row. This is what
        // makes that a rule rather than a convention.
        Assert.Throws<ArgumentException>(() => PngWarnings.Messages.Combine(PngWarnings.Messages));

    [Fact]
    public void The_two_FS_07_tables_compose()
    {
        // What EngineWarnings does with them, at the one line where a double-claimed row would
        // fail. It is asserted here as well as there because the failure has no FS line number:
        // Combine throws on the code and the reader has to find which module claimed it twice.
        WarningMessageTable composed = PdfWarnings.Messages.Combine(PngWarnings.Messages);

        foreach ((string code, _, _) in Rows())
        {
            Assert.True(composed.Contains(code), code);
        }
    }

    /// <summary>Every code a module declares as a <c>public const string</c> shaped like one.</summary>
    /// <param name="table">The module's warning-table type.</param>
    /// <returns>The codes, ordinal-ordered.</returns>
    /// <remarks>
    /// Keyed on the constants rather than on the table, because <see cref="WarningMessageTable"/>
    /// publishes <c>Contains</c>, <c>Format</c> and <c>Combine</c> and no key enumeration — so a
    /// definition handed to <c>Create</c> without a constant beside it is invisible to this sweep.
    /// Closing that would mean widening either the table's surface or a module's for a test, which
    /// is the trade FS-09 §6 does not ask for; the ceiling is recorded rather than papered over,
    /// and it is the same one <c>Fs07WarningTableTests</c> records for the other half.
    /// </remarks>
    private static IReadOnlyList<string> RegisteredCodes(Type table) =>
        [.. table
            .GetFields()
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Where(value => WarningMessageTable.CodePattern().IsMatch(value))
            .Order(StringComparer.Ordinal)];

    /// <summary>FS-07's warning-code table, row by row.</summary>
    /// <returns>Code, severity and template per row, in FS order.</returns>
    private static List<(string Code, string Severity, string Template)> Rows()
    {
        string markdown = SpecFixtures.ReadRepositoryText(Fs07).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = markdown.IndexOf(WarningsHeading, StringComparison.Ordinal);
        Assert.True(start >= 0, WarningsHeading + " is missing from " + Fs07);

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
    /// <param name="template">The FS template.</param>
    /// <returns>One argument per hole.</returns>
    /// <remarks>
    /// Filling each hole with its own name is what makes the comparison a comparison of wording:
    /// the registered template and the FS template render to the same sentence only if the literal
    /// text between the holes, and the order of the holes, both match.
    /// </remarks>
    private static IReadOnlyList<object?> Arguments(string template) =>
        [.. NamedHole().Matches(template).Select(match => (object?)match.Value)];
}
