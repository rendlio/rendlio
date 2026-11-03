using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// Holds <see cref="LicenseWarnings"/> to FS-15 §14's table — every code, every template and every
/// severity, read out of the document rather than copied into a second constant.
/// </summary>
/// <remarks>
/// <para>
/// FS-09 §6 makes a warning's wording the table's rather than the call site's, which moves the
/// failure mode from "two call sites disagree" to "the table and the specification disagree" — a
/// quieter one, because nothing in a run consults the FS. So the FS is read here, the same way
/// <c>Fs15ClaimContractTests</c> reads §2 and <c>Fs15FilenameContractTests</c> reads §4.
/// </para>
/// <para>
/// The only mechanical change between the two forms is the placeholder spelling: §14 writes named
/// holes and <see cref="WarningMessageTable.Format"/> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so the document's
/// <c>{reason}</c> and <c>{source}</c> become <c>{0}</c> and <c>{1}</c> in the order the row writes
/// them. Everything else — the em dashes, the parenthesis around a reason — is
/// compared exactly.
/// </para>
/// </remarks>
public sealed partial class LicenseWarningsTests
{
    private const string Fs15 = "docs/FS/FS-15-licensing.md";
    private const string WarningsHeading = "## 14. Warning codes";

    /// <summary>Every code FS-15 §14 declares, and the severity its second column gives.</summary>
    private static readonly (string Code, WarningSeverity Severity)[] Declared =
    [
        (LicenseWarnings.NoLicenceFound, WarningSeverity.Warn),
        (LicenseWarnings.ExplicitLicenceInvalid, WarningSeverity.Error),
        (LicenseWarnings.DiscoveredLicenceInvalid, WarningSeverity.Warn),
        (LicenseWarnings.ClaimsInvalid, WarningSeverity.Error),
        (LicenseWarnings.TrialExpired, WarningSeverity.Warn),
        (LicenseWarnings.MaintenanceExpired, WarningSeverity.Warn),
        (LicenseWarnings.CommunitySelfCertified, WarningSeverity.Info),
    ];

    /// <summary>A named hole in an FS-15 §14 template — <c>{reason}</c>, <c>{source}</c>, …</summary>
    [GeneratedRegex(@"\{[a-zA-Z]+\}", RegexOptions.CultureInvariant)]
    private static partial Regex NamedHole();

    [Fact]
    public void Every_code_section_14_declares_has_a_template()
    {
        Row[] rows = Rows();

        // Self-check first: a heading rename would leave every assertion below sweeping an empty
        // table, which is the shape a document contract fails in silently.
        Assert.True(
            rows.Length == Declared.Length,
            $"{Fs15} §14 declared {Declared.Length} codes when this was written and the scan found "
            + $"{rows.Length}. Either the table moved or a code was added without a constant.");

        foreach (Row row in rows)
        {
            Assert.True(
                LicenseWarnings.Messages.Contains(row.Code),
                $"{Fs15} §14 declares {row.Code} and LicenseWarnings has no template for it.");
        }
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Each_template_is_the_one_section_14_publishes(string code)
    {
        Row row = Rows().Single(candidate => string.Equals(candidate.Code, code, StringComparison.Ordinal));

        // The document's named holes become positional in the order the row writes them — the
        // Rendlio.NumberFormats precedent. Everything else is compared character for character.
        string expected = row.Template;
        int index = 0;
        expected = NamedHole().Replace(
            expected,
            _ => "{" + (index++).ToString(CultureInfo.InvariantCulture) + "}");

        object?[] arguments = [.. Enumerable.Range(0, index).Select(static hole => (object?)("{" + hole + "}"))];

        Assert.Equal(
            string.Format(CultureInfo.InvariantCulture, expected, arguments),
            LicenseWarnings.Messages.Format(code, arguments));
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Each_severity_is_the_one_section_14_publishes(string code)
    {
        Row row = Rows().Single(candidate => string.Equals(candidate.Code, code, StringComparison.Ordinal));

        Assert.Equal(row.Severity, LicenseWarnings.Severity(code));
    }

    [Fact]
    public void The_severity_table_and_the_constants_agree_with_each_other()
    {
        // The second half of the same fact, from the code's side: the tuple list above is what this
        // suite asserts against the document, and Severity is what the resolver reads. A code whose
        // severity was changed in one and not the other would otherwise pass the document contract
        // by changing what the document is compared to.
        foreach ((string code, WarningSeverity severity) in Declared)
        {
            Assert.Equal(severity, LicenseWarnings.Severity(code));
        }
    }

    [Fact]
    public void A_code_this_module_does_not_own_has_no_severity()
    {
        // §14 gives a severity to seven codes and to nothing else. Answering for a code from another
        // module's range would make the sweeps above vacuous.
        Assert.Throws<ArgumentOutOfRangeException>(static () => LicenseWarnings.Severity("W9008"));
        Assert.Throws<ArgumentOutOfRangeException>(static () => LicenseWarnings.Severity("W5001"));
    }

    [Fact]
    public void The_table_carries_the_whole_of_the_modules_range_and_nothing_else()
    {
        // FS-00 §8 partitions the ranges and FS-15 owns W9001–W9099. A code outside it here would
        // collide with another module at composition, which WarningMessageTable.Combine throws on
        // rather than resolving.
        foreach ((string code, _) in Declared)
        {
            Assert.Matches("^W90[0-9]{2}$", code);
        }

        Assert.Equal(Declared.Length, Declared.Select(static entry => entry.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.False(LicenseWarnings.Messages.Contains("W9000"));
        Assert.False(LicenseWarnings.Messages.Contains("W9008"));
    }

    /// <summary>Every FS-15 §14 code, as xUnit theory data.</summary>
    /// <returns>One row per code.</returns>
    public static TheoryData<string> Codes()
    {
        TheoryData<string> data = [];
        foreach ((string code, _) in Declared)
        {
            data.Add(code);
        }

        return data;
    }

    /// <summary>One row of FS-15 §14's table.</summary>
    /// <param name="Code">The warning code.</param>
    /// <param name="Severity">The severity its second column names.</param>
    /// <param name="Template">The message template, with the document's named holes.</param>
    private sealed record Row(string Code, WarningSeverity Severity, string Template);

    /// <summary>FS-15 §14's table, parsed.</summary>
    /// <returns>One entry per <c>| W9nnn |</c> row.</returns>
    private static Row[] Rows()
    {
        string section = Section(Doc(), WarningsHeading);
        var rows = new List<Row>();

        foreach (string line in section.Split('\n'))
        {
            if (!line.StartsWith("| W9", StringComparison.Ordinal))
            {
                continue;
            }

            string[] cells = line.Split('|');
            Assert.True(cells.Length >= 5, $"FS-15 §14 row has too few cells: {line}");

            rows.Add(new Row(cells[1].Trim(), Severity(cells[2].Trim()), cells[3].Trim()));
        }

        return [.. rows];
    }

    /// <summary>The severity FS-15 §14's second column spells.</summary>
    /// <param name="cell">The cell's text.</param>
    /// <returns>The severity.</returns>
    private static WarningSeverity Severity(string cell) => cell switch
    {
        "info" => WarningSeverity.Info,
        "warn" => WarningSeverity.Warn,
        "error" => WarningSeverity.Error,
        _ => throw new InvalidOperationException(
            $"FS-15 §14 spells a severity '{cell}', which is not one FS-09 §2 declares."),
    };

    /// <summary>The text of one <c>##</c> section, up to the next one.</summary>
    /// <param name="markdown">The full document.</param>
    /// <param name="heading">The section's exact heading line.</param>
    /// <returns>The section text, heading included.</returns>
    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{Fs15} has no section '{heading}'.");

        int end = markdown.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }

    /// <summary>FS-15, with line endings normalised.</summary>
    /// <returns>The document text.</returns>
    private static string Doc() =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, Fs15.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
}
