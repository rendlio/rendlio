using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The public list of warning codes, <c>docs/public/warning-codes.md</c>: every code of
/// <see cref="EngineWarnings.Messages"/> with its message, and the severity its table in <c>docs/FS</c> gives.
/// </summary>
internal static partial class PublicWarningCodes
{
    /// <summary>The ranges FS-00 §8 divides the codes into, as the list shows them.</summary>
    private static readonly (string Prefix, string Title, string About)[] Ranges =
    [
        ("W1", "W1xxx: reading the file", "The container, its parts, the cells and the sheets."),
        ("W20", "W20xx: styles", "Colours, fills and style records."),
        ("W21", "W21xx: number formats", "Format codes, dates and locales."),
        ("W25", "W25xx: conditional formatting", "The rules, and what of them was not evaluated."),
        ("W3", "W3xxx: layout and print", "Pages, breaks, scaling, headers and footers."),
        ("W40", "W40xx: charts", "Kinds of charts and parts of them."),
        ("W41", "W41xx: pictures", "Picture files in the workbook."),
        ("W42", "W42xx: shapes and text boxes", "Outlines, fills, lines and text in shapes."),
        ("W5", "W5xxx: fonts and text", "Replaced fonts, missing characters and scripts."),
        ("W6", "W6xxx: formulas", "The results the workbook was saved with, new ones, and why there are none."),
        ("W7", "W7xxx: PDF and PNG output", "What the output format changed."),
        ("W8", "W8xxx: limits and security", "A limit that was hit, or a container that was refused."),
    ];

    private static readonly Lazy<Dictionary<string, (string Severity, string Message)>> Papers = new(ReadPapers);

    /// <summary>The file in the repository.</summary>
    internal static string Path { get; } = System.IO.Path.Combine(RepoPaths.Root, "docs", "public", "warning-codes.md");

    /// <summary>The row a code has in its table of <c>docs/FS</c>: its severity, and its message with named holes.</summary>
    internal static (string Severity, string Message) Row(string code) =>
        Papers.Value.TryGetValue(code, out (string Severity, string Message) row)
            ? row
            : throw new InvalidOperationException($"{code} has no row in a table of docs/FS (docs/FS/FS-00 §8).");

    /// <summary>Asserts that each warning of a report stands in the list, at the severity the list gives it.</summary>
    internal static void ShouldHold(CompatibilityReport report)
    {
        foreach (ReportWarning warning in report.Warnings)
        {
            Row(warning.Code).Severity.Split('/').ShouldContain(warning.Severity.ToToken(), warning.Code);
        }
    }

    /// <summary>A message with its named holes counted, which is how the code spells it: <c>'{name}'</c> is <c>'{0}'</c>.</summary>
    internal static string Counted(string message)
    {
        var names = new List<string>();
        return Hole().Replace(
            message,
            hole =>
            {
                if (!names.Contains(hole.Value))
                {
                    names.Add(hole.Value);
                }

                return string.Create(CultureInfo.InvariantCulture, $"{{{names.IndexOf(hole.Value)}}}");
            });
    }

    /// <summary>The whole list, as it stands in the file.</summary>
    internal static string Write()
    {
        IReadOnlyList<WarningMessageDefinition> codes = EngineWarnings.Messages.Definitions;
        var text = new StringBuilder();
        text.Append("# Warning codes\n\n")
            .Append("<!-- Written by PublicWarningCodesTests from the code; do not edit. -->\n\n")
            .Append(CultureInfo.InvariantCulture, $"These are the {codes.Count} codes that the engine has for `warnings[]` of a compatibility report. A few of them\n")
            .Append("are no longer raised, or not yet. `convert` and `diagnose` raise the same ones over the same workbook.\n\n")
            .Append("Words in braces are filled in when the message is written: with a place in the workbook, a part, a font,\n")
            .Append("a format or a limit, never with what stands in a cell.\n\n")
            .Append("A code of severity `info` leaves the exit code as it is; `warn` and `error` make it at least 1.\n");

        int written = 0;
        foreach ((string prefix, string title, string about) in Ranges)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n## {title}\n\n{about}\n\n| Code | Severity | Message |\n|---|---|---|\n");
            foreach (WarningMessageDefinition code in codes.Where(code => code.Code.StartsWith(prefix, StringComparison.Ordinal)))
            {
                (string severity, string message) = Row(code.Code);
                message = message.Replace("{{", "{", StringComparison.Ordinal)
                    .Replace("}}", "}", StringComparison.Ordinal)
                    .Replace("|", @"\|", StringComparison.Ordinal);
                text.Append(CultureInfo.InvariantCulture, $"| {code.Code} | {severity.Replace("/", " or ", StringComparison.Ordinal)} | `{message}` |\n");
                written++;
            }
        }

        written.ShouldBe(codes.Count, "every code stands in one of the ranges");
        return text.ToString();
    }

    private static Dictionary<string, (string Severity, string Message)> ReadPapers()
    {
        var rows = new Dictionary<string, (string Severity, string Message)>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(System.IO.Path.Combine(RepoPaths.Root, "docs", "FS"), "FS-*.md"))
        {
            foreach (Match row in PaperRow().Matches(File.ReadAllText(path)))
            {
                rows.Add(row.Groups["code"].Value, (row.Groups["severity"].Value, row.Groups["message"].Value.Trim().Trim('`', '"').Replace(@"\|", "|", StringComparison.Ordinal)));
            }
        }

        return rows;
    }

    [GeneratedRegex(@"^\| (?<code>W[0-9]{4}) \| (?<severity>info|warn|error|info/warn) \| (?<message>(?:[^|\n\\]|\\\|)+) \|", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex PaperRow();

    [GeneratedRegex(@"(?<!\{)\{[^{}]+\}", RegexOptions.CultureInvariant)]
    private static partial Regex Hole();
}
