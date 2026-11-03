using System.Reflection;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15's Open-decision ids, and the citations this module resolves against them.
/// </summary>
/// <remarks>
/// <para>
/// An <c>OPEN-n</c> id is a cross-reference between a decision the spec declines to make and the
/// code carrying the fallback it records. <see cref="Base64UrlText"/> cites §17 OPEN-8 for its
/// canonical-tail rule — the one inference in this module — so the id has to keep resolving to the
/// row that argues it, and the row has to keep naming what a later ruling would cost.
/// </para>
/// <para>
/// <strong>The collision is not hypothetical.</strong> Two branches amending one FS module both take
/// the next free number, and the merge that brings them together is silent about it: both rows are
/// real, and keeping both is the natural resolution. FS-04, FS-12 and FS-13 each pin their ids for
/// that reason. FS-15 did not, and this change is what gave it an eighth row.
/// <see cref="Fs15FilenameContractTests"/> pins OPEN-6 by content, which covers one row of eight and
/// says nothing about the one the signature verifier cites.
/// </para>
/// <para>
/// Read as text rather than through a markdown parser, for the reason the two FS-15 document
/// contracts next door give: what is asserted is what the document says, not what a renderer makes
/// of it. Backticks are stripped so <c>`OPEN-8`</c>, <c>&lt;c&gt;OPEN-8&lt;/c&gt;</c> and the bare id
/// in prose are one citation.
/// </para>
/// </remarks>
public sealed class Fs15OpenRowTests
{
    /// <summary>The module whose table is normative here.</summary>
    private const string Fs15 = "docs/FS/FS-15-licensing.md";

    /// <summary>The heading the Open-decisions table sits under.</summary>
    private const string OpenHeading = "## 17. Open decisions";

    /// <summary>The id prefix, on both sides of every reference.</summary>
    private const string Marker = "OPEN-";

    /// <summary>The row <see cref="Base64UrlText"/> cites.</summary>
    private const string DecoderRow = "OPEN-8";

    /// <summary>A phrase out of the decision that row states, backticks already off.</summary>
    private const string DecoderSubject = "Base64UrlText.TryDecode refuses it";

    /// <summary>The file that cites <see cref="DecoderRow"/>.</summary>
    private const string DecoderFile = "src/Rendlio.Licensing/Base64UrlText.cs";

    /// <summary>The two source trees whose Open citations are this module's own.</summary>
    private static readonly string[] CensusRoots =
    [
        "src/Rendlio.Licensing",
        "tests/Rendlio.Licensing.Tests",
    ];

    /// <summary>One row of FS-15's Open-decisions table.</summary>
    /// <param name="Id">The <c>OPEN-n</c> id in its first cell.</param>
    /// <param name="Text">The whole row, backticks stripped, so a phrase matches it as prose.</param>
    private sealed record OpenRow(string Id, string Text);

    /// <summary>One <c>OPEN-n</c> occurrence.</summary>
    /// <param name="Origin">The repo-relative file it is in.</param>
    /// <param name="Id">The id cited.</param>
    /// <param name="Module">The <c>FS-nn</c> the citation names, or null when it names none.</param>
    private sealed record Citation(string Origin, string Id, string? Module);

    [Fact]
    public void The_open_decision_ids_are_distinct()
    {
        OpenRow[] rows = OpenRows();

        // Self-check first. A heading rename or a change to the row grammar would leave the
        // assertion below grouping an empty list, which is the shape a census fails in silently.
        Assert.True(
            rows.Length >= 8,
            $"{Fs15} declared 8 Open rows when this was written and the scan found {rows.Length}, "
            + $"so '{OpenHeading}' or the row grammar moved and this gate is reading nothing.");

        string[] duplicated =
        [
            .. rows
                .GroupBy(row => row.Id, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(
            duplicated.Length == 0,
            "Two decisions wearing one id is a citation that silently redirects, and two branches "
            + "each appending 'the next number' is how it happens. The number alone is not the fix: "
            + "renumber the newer row and sweep every site that cites it. Duplicated: "
            + string.Join(", ", duplicated));
    }

    [Fact]
    public void Every_open_id_this_module_cites_is_a_row_fs15_declares()
    {
        var declared = new HashSet<string>(OpenRows().Select(row => row.Id), StringComparer.Ordinal);
        Citation[] citations = [.. CensusFiles().SelectMany(Scan)];

        // Positive control. A scan that matched nothing would pass everything below, and the
        // wrappers it strips — `OPEN-8` in prose, <c>OPEN-8</c> in an XML doc comment — are the
        // shapes every one of these citations wears.
        Assert.True(citations.Length >= 4, "the citation scan found almost nothing");
        Assert.True(
            citations.Select(citation => citation.Origin).Distinct(StringComparer.Ordinal).Count() >= 2,
            "the citation scan read almost no files");

        // A citation naming another module would be resolved against FS-15's table below and pass
        // while pointing at a row in someone else's. There is no such citation today.
        string[] foreign =
        [
            .. citations
                .Where(citation => citation.Module is not null
                    && !string.Equals(citation.Module, "FS-15", StringComparison.Ordinal))
                .Select(citation => citation.Origin + ": " + citation.Module + " " + citation.Id)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(
            foreign.Length == 0,
            "A cross-module Open citation would be resolved against FS-15's table here. Teach this "
            + "census which table to read before writing one: " + string.Join(" || ", foreign));

        string[] undeclared =
        [
            .. citations
                .Where(citation => !declared.Contains(citation.Id))
                .Select(citation => citation.Origin + ": " + citation.Id)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(
            undeclared.Length == 0,
            $"citations of rows {Fs15} §17 does not declare: " + string.Join(" || ", undeclared));
    }

    [Fact]
    public void The_row_the_decoder_cites_states_the_decision_the_decoder_implements()
    {
        OpenRow[] rows = OpenRows();

        // The subject names exactly one row, so the pairing is decided by what the row says rather
        // than by the number both sides happen to hold. A collision that took this id would leave
        // the subject on the other row and redden here.
        Assert.True(
            rows.Count(row => row.Text.Contains(DecoderSubject, StringComparison.Ordinal)) == 1,
            $"'{DecoderSubject}' should name exactly one row of {Fs15} §17.");

        Assert.True(
            Row(rows, DecoderRow).Text.Contains(DecoderSubject, StringComparison.Ordinal),
            $"{DecoderFile} cites {DecoderRow} for the canonical-tail rule, and that is not what the "
            + "row it resolves to says.");

        // And the file still cites it. Either half alone is satisfiable by an accident: a row swept
        // out of the FS leaves the comment pointing nowhere, and a comment reverted to arguing the
        // rule on its own leaves the module with an inference and no row, which is the state the
        // review asked to be corrected.
        Assert.True(
            Scan(DecoderFile).Any(citation => string.Equals(citation.Id, DecoderRow, StringComparison.Ordinal)),
            $"{DecoderFile} no longer cites {DecoderRow}, so its canonical-tail rule reads as a "
            + "restatement of FS-15 §1 rather than as the decision it is.");
    }

    [Fact]
    public void Every_test_an_open_row_names_is_a_test_this_suite_runs()
    {
        OpenRow[] rows = OpenRows();
        string[] cited = [.. rows.SelectMany(row => TestCitations(row.Text)).Distinct(StringComparer.Ordinal)];

        // Self-check, on the row that started this: the value of an Open row to whoever rules on it
        // later is that it says what the ruling costs, so a reworded row naming no test would be
        // the failure this asserts against, not a reason to pass. The sweep is over every row
        // rather than that one, because a row added tomorrow weighs its own ruling the same way.
        Assert.True(
            TestCitations(Row(rows, DecoderRow).Text).Length >= 2,
            $"{Fs15} §17's {DecoderRow} row names no tests. It named two when this was written, and "
            + "its discovery task weighs a lenient ruling by them.");

        foreach (string citation in cited)
        {
            string[] parts = citation.Split('.');
            Type? type = GetType().Assembly.GetType(GetType().Namespace + "." + parts[0]);

            Assert.True(
                type is not null,
                $"{Fs15} §17 names '{citation}', and this suite has no type '{parts[0]}'. A "
                + "renamed test leaves the row costing a ruling in tests that are gone.");

            MethodInfo? method = type!.GetMethod(
                parts[1],
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);

            Assert.True(
                method is not null,
                $"{Fs15} §17 names '{citation}', and {parts[0]} has no '{parts[1]}'.");

            Assert.True(
                method!.GetCustomAttributes(typeof(FactAttribute), inherit: true).Length > 0,
                $"'{citation}' is named by {Fs15} §17 as a test a ruling would cost, and it is "
                + "not a test — nothing runs it.");
        }
    }

    /// <summary>The single row of <paramref name="rows"/> carrying <paramref name="id"/>.</summary>
    /// <param name="rows">The parsed table.</param>
    /// <param name="id">The wanted <c>OPEN-n</c>.</param>
    /// <returns>That row.</returns>
    /// <exception cref="InvalidOperationException">No row, or more than one, carries the id.</exception>
    private static OpenRow Row(OpenRow[] rows, string id) =>
        rows.SingleOrDefault(row => string.Equals(row.Id, id, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"{Fs15} §17 has no single {id} row.");

    /// <summary>The rows of FS-15's Open-decisions table, in document order.</summary>
    /// <returns>One entry per <c>| OPEN-n |</c> row.</returns>
    private static OpenRow[] OpenRows()
    {
        string[] lines = Read(Fs15).Split('\n');

        int start = Array.FindIndex(lines, line => line.StartsWith(OpenHeading, StringComparison.Ordinal));
        Assert.True(start >= 0, $"{Fs15} has no '{OpenHeading}' heading.");

        var rows = new List<OpenRow>();
        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                break;
            }

            if (!line.StartsWith("| " + Marker, StringComparison.Ordinal))
            {
                continue;
            }

            // "| OPEN-8 | §1 fixes the format …" -> "OPEN-8". Taken off the front rather than by
            // splitting on '|': these rows carry pipes inside their prose the day one of them wants
            // to write `yes|no`, and a cell count would then be a property of the wording.
            string body = line[2..];
            int stop = body.IndexOf(' ', StringComparison.Ordinal);
            rows.Add(new OpenRow(stop < 0 ? body : body[..stop], Plain(line)));
        }

        return [.. rows];
    }

    /// <summary>Every <c>&lt;Type&gt;Tests.&lt;Method&gt;</c> named in some text.</summary>
    /// <param name="text">The text to scan, backticks already off.</param>
    /// <returns>The citations, in order, without duplicates.</returns>
    private static string[] TestCitations(string text)
    {
        const string Suffix = "Tests.";
        var found = new List<string>();

        int index = 0;
        while (true)
        {
            int at = text.IndexOf(Suffix, index, StringComparison.Ordinal);
            if (at < 0)
            {
                return [.. found.Distinct(StringComparer.Ordinal)];
            }

            int typeStart = at;
            while (typeStart > 0 && IsIdentifier(text[typeStart - 1]))
            {
                typeStart--;
            }

            int methodStart = at + Suffix.Length;
            int methodEnd = methodStart;
            while (methodEnd < text.Length && IsIdentifier(text[methodEnd]))
            {
                methodEnd++;
            }

            // A bare "Tests." with nothing either side of it is prose, not a citation.
            if (typeStart < at && methodEnd > methodStart)
            {
                found.Add(text[typeStart..methodEnd]);
            }

            index = at + Suffix.Length;
        }
    }

    private static bool IsIdentifier(char value) => char.IsAsciiLetterOrDigit(value) || value == '_';

    /// <summary>The files whose Open citations belong to FS-15's table.</summary>
    /// <returns>Repo-relative paths, ordered.</returns>
    private static string[] CensusFiles()
    {
        var files = new List<string>();
        foreach (string root in CensusRoots)
        {
            files.AddRange(Directory
                .EnumerateFiles(Absolute(root), "*.cs", SearchOption.AllDirectories)
                .Where(IsSource)
                .Select(Relative));
        }

        Assert.True(files.Count > 0, "the Open-citation census found no source files");
        return [.. files.Order(StringComparer.Ordinal)];
    }

    /// <summary>Build output carries copies of the committed files and would count twice.</summary>
    /// <param name="path">An absolute path.</param>
    /// <returns>Whether it is committed source.</returns>
    private static bool IsSource(string path)
    {
        string separator = Path.DirectorySeparatorChar.ToString();
        return !path.Contains(separator + "bin" + separator, StringComparison.Ordinal)
            && !path.Contains(separator + "obj" + separator, StringComparison.Ordinal);
    }

    /// <summary>Every <c>OPEN-n</c> in a repo-relative file.</summary>
    /// <param name="relativePath">The file, forward-slashed.</param>
    /// <returns>Its citations.</returns>
    private static List<Citation> Scan(string relativePath)
    {
        string text = Plain(Read(relativePath));
        var found = new List<Citation>();

        int index = 0;
        while (true)
        {
            int at = text.IndexOf(Marker, index, StringComparison.Ordinal);
            if (at < 0)
            {
                return found;
            }

            int digits = at + Marker.Length;
            int end = digits;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            // "OPEN-n" in prose about the convention itself carries no digits and is not a citation.
            if (end > digits)
            {
                found.Add(new Citation(relativePath, text[at..end], Module(text, at)));
            }

            index = Math.Max(end, digits);
        }
    }

    /// <summary>The <c>FS-nn</c> in front of a citation, when it carries one.</summary>
    /// <param name="text">The text being scanned.</param>
    /// <param name="at">Where the citation starts.</param>
    /// <returns>The module, or null.</returns>
    private static string? Module(string text, int at)
    {
        const int Width = 6; // "FS-15 "
        if (at < Width)
        {
            return null;
        }

        string prefix = text.Substring(at - Width, Width);
        return prefix.StartsWith("FS-", StringComparison.Ordinal)
            && char.IsAsciiDigit(prefix[3])
            && char.IsAsciiDigit(prefix[4])
            && prefix[5] == ' '
                ? prefix[..5]
                : null;
    }

    /// <summary>Text with the wrappers off, so every spelling of one citation is one citation.</summary>
    /// <param name="text">The raw text.</param>
    /// <returns>The stripped text.</returns>
    private static string Plain(string text) =>
        text.Replace("<c>", string.Empty, StringComparison.Ordinal)
            .Replace("</c>", string.Empty, StringComparison.Ordinal)
            .Replace("`", string.Empty, StringComparison.Ordinal);

    private static string Read(string relativePath) =>
        File.ReadAllText(Absolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Absolute(string relativePath) =>
        Path.Combine(RepoPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    private static string Relative(string absolutePath) =>
        Path.GetRelativePath(RepoPaths.Root, absolutePath).Replace(Path.DirectorySeparatorChar, '/');
}
