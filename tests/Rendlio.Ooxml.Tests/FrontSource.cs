using System.Globalization;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The authored sources the FS-01 §7 audits scan, for the questions whose subject is "which files
/// reach this API" rather than "what does this input produce".
/// </summary>
/// <remarks>
/// Shared by <see cref="Fs01SourcePurityTests"/> (§7's purity clause), <see cref="Fs01ExitMappingTests"/>
/// (§7's "all via the status ladder") and <see cref="Fs01StatusPolicyTests"/> (§7's status policy,
/// which has to know every <c>ReportBuilder.Add</c> call site there is). One walk, so the three
/// cannot disagree about what "the front" means.
/// </remarks>
internal static class FrontSource
{
    /// <summary>
    /// The projects scanned: the two FS-01 owns, plus <c>Rendlio.Report</c>, which is FS-09's.
    /// </summary>
    /// <remarks>
    /// Wider than the front on purpose, and only in the safe direction. §7's purity clause and its
    /// "all via the status ladder" are both claims about an <em>absence</em> — a scan that reached
    /// fewer files could pass by not looking, and one that reaches more cannot. The ladder, the
    /// builder and the report record live in <c>Rendlio.Report</c>, so a mapping that grew there
    /// is a mapping this front's verdicts would come out of.
    /// </remarks>
    internal static IReadOnlyList<string> Projects { get; } = ["Rendlio.Ooxml", "Rendlio.Model", "Rendlio.Report"];

    /// <summary>
    /// Every authored file, as a <c>Project/File.cs</c> id and its code with comment-only lines
    /// dropped.
    /// </summary>
    /// <remarks>
    /// <para>Comment-only lines go because an API a doc comment <em>names in order to disclaim
    /// it</em> is not a call site: two files in <c>Rendlio.Model</c> spell
    /// <c>CultureInfo.CurrentCulture</c> in a <c>see cref</c> saying they never read it, and a raw
    /// fragment scan would have to be weakened to tolerate them.</para>
    /// <para>Whole lines only, and never the tail of a line that starts with code: cutting at the
    /// first <c>//</c> would also cut the middle of every OOXML namespace literal, and a trailing
    /// comment naming a banned API is a thing to notice rather than to hide. Block comments are not
    /// handled because the front contains none — <see cref="Fs01SourcePurityTests"/> asserts that,
    /// so it stays true.</para>
    /// </remarks>
    internal static IReadOnlyList<(string Id, string Code)> Files { get; } = Load();

    /// <summary>Each file that mentions one of <paramref name="fragments"/>, ordered.</summary>
    /// <param name="fragments">The fragments to look for.</param>
    /// <returns>The matching file ids.</returns>
    internal static IReadOnlyList<string> Mentioning(IReadOnlyList<string> fragments) =>
    [
        .. (from file in Files
            where fragments.Any(fragment => file.Code.Contains(fragment, StringComparison.Ordinal))
            select file.Id).Distinct(StringComparer.Ordinal).OrderBy(static id => id, StringComparer.Ordinal),
    ];

    /// <summary>Every <c>(file, fragment)</c> pair found, for an assertion that expects none.</summary>
    /// <param name="fragments">The fragments to look for.</param>
    /// <returns>One entry per hit, readable in a failure message.</returns>
    internal static IReadOnlyList<string> Hits(IReadOnlyList<string> fragments) =>
    [
        .. from file in Files
           from fragment in fragments
           where file.Code.Contains(fragment, StringComparison.Ordinal)
           select string.Create(CultureInfo.InvariantCulture, $"{file.Id} uses {fragment}"),
    ];

    private static List<(string Id, string Code)> Load()
    {
        List<(string Id, string Code)> files = [];

        foreach (string project in Projects)
        {
            string root = Path.Combine(RepoPaths.Root, "src", project);
            foreach (string path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                // Authored sources only: bin/ and obj/ hold SDK-generated files whose content is
                // not this repo's to keep clean.
                if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    continue;
                }

                files.Add((
                    $"{project}/{Path.GetRelativePath(root, path).Replace('\\', '/')}",
                    Code(path)));
            }
        }

        files.Sort(static (left, right) => string.CompareOrdinal(left.Id, right.Id));
        return files;
    }

    private static string Code(string path)
    {
        var code = new System.Text.StringBuilder();
        foreach (string line in File.ReadLines(path))
        {
            if (!line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                code.AppendLine(line);
            }
        }

        return code.ToString();
    }
}
