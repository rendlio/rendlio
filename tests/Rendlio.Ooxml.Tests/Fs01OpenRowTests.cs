using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01's Open-decision ids: that no two rows wear the same one, and that every citation of this
/// module's table resolves to a row that exists.
/// </summary>
/// <remarks>
/// <para>
/// An <c>OPEN-n</c> id is a number two branches assign independently, and nothing about the way
/// they meet says so: both take "the next free one" off the same base, and the tables append in
/// hunks git can merge or resolve apart. FS-06, FS-07, FS-10, FS-13 and FS-15 each pin their ids
/// for distinctness after it happened to them. This is FS-01's, and it is written against a
/// measurement rather than a worry: at the base it was written on, FS-01's table ran to
/// <c>OPEN-40</c>, and <em>two</em> branches then filed a row as <c>OPEN-41</c> — RE-1237's four
/// silences in §6.7's DrawingML transform paragraph, and RE-1233's five around an anchored
/// picture's bytes. Whichever lands second has to renumber, and nothing in this repo could have
/// said so if it did not.
/// </para>
/// <para>
/// <b>Distinctness is only half of it.</b> A renumber is a sweep, and the citations of an
/// <c>OPEN-n</c> live in source comments, fixture READMEs and the Excel-verdict ledger — three
/// trees a diff-shaped review reaches in that order and a hurried one reaches not at all. So the
/// second assertion resolves every citation against the table: a row that moved from 41 to 42 and
/// left a site behind is a citation that points at another decision entirely, which reads exactly
/// like a correct one.
/// </para>
/// <para>
/// <b>Qualified, because a bare id belongs to whichever module the reader is in.</b> Every FS
/// module numbers its own rows: <c>FS-03 OPEN-41</c> is a live row about wrapped displays and has
/// nothing to do with this table, so a scan keyed on the number alone would resolve one against the
/// other and pass vacuously. Outside <c>docs/FS/FS-01-*</c> the scan therefore reads only the
/// <c>FS-01</c>-qualified form. <em>Inside</em> that file a bare <c>OPEN-n</c> is unambiguous — it
/// is the document's own table — so there it is read too, after the foreign qualified citations
/// (FS-02, FS-09 and FS-11 today) have been told apart by the same module group.
/// </para>
/// <para>
/// <b>A citation that wrapped across a line is still a citation.</b> The qualifier and the id are
/// separated by whatever the file's formatter put between them, which in a C# comment is a newline,
/// indentation and a <c>//</c>: <c>src/Rendlio.Ooxml/DrawingReader.cs</c> cites this table that way
/// today. A scan that demanded one space would read that site as absent and stay green through
/// exactly the stale citation it exists to find, so the gap is part of the pattern and
/// <see cref="The_citation_scan_reaches_the_trees_it_claims_to"/> names that file as the control
/// for it.
/// </para>
/// <para>
/// The maintainers' unpublished notes are outside the scan, and outside this repository. Those are
/// dated records of what a change
/// decided, and a record citing the number a row wore at the time is correct history rather than a
/// stale reference.
/// </para>
/// <para>
/// Read as text and not through a markdown parser — what is asserted is what the document says —
/// and the wrappers a citation wears (<c>**</c> in prose, <c>&lt;b&gt;</c> in an XML doc comment,
/// <c>~~</c> on a resolved row) come off first, so every spelling of one id is one id.
/// </para>
/// </remarks>
public sealed class Fs01OpenRowTests
{
    /// <summary>The module whose table is normative here, repo-relative with forward slashes.</summary>
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";

    /// <summary>The two digits that name this module in a qualified citation.</summary>
    private const string ThisModule = "01";

    /// <summary>
    /// A phrase out of a row this suite was written beside, naming its <em>subject</em> and not its
    /// number. That is what keeps this control alive across the renumber it exists to catch: the row
    /// may become <c>OPEN-43</c>, and the sentence it states will not move.
    /// </summary>
    private const string FiledSubject = "silences around an anchored picture's bytes";

    /// <summary>
    /// The trees whose citations are resolved against the table. Three rather than one, because a
    /// citation goes stale wherever it sits and two of the three are trees a review of "the code
    /// that changed" reaches last.
    /// </summary>
    private static readonly string[] CensusRoots = ["src", "tests", "spec"];

    /// <summary>The text formats a citation is written in today.</summary>
    private static readonly string[] CensusExtensions = [".cs", ".md", ".json"];

    /// <summary>
    /// Sites that must each be reached by the scan and carry a citation of this table. The positive
    /// control, and each row is here for a reason the others do not cover: narrowing
    /// <see cref="CensusRoots"/> or <see cref="CensusExtensions"/> to nothing would otherwise leave
    /// the resolution assertion quantifying over an empty set and passing, and tightening
    /// <see cref="Citation"/> back to a single space would silently drop the last row — whose
    /// citation is split over a comment line break.
    /// </summary>
    private static readonly string[] SitesThatCiteThisTable =
    [
        "spec/excel-verdicts.json",
        "spec/fixtures/IMG/dangling-blip/README.md",
        "src/Rendlio.Images/MediaNormalisation.cs",
        "tests/Rendlio.Images.Tests/MediaNormalisationTests.cs",
        "src/Rendlio.Ooxml/DrawingReader.cs",
    ];

    /// <summary>An id in the first cell of a table row.</summary>
    /// <remarks>
    /// No <c>matchTimeout</c> on either pattern here: a wall-clock budget on a linear match over a
    /// committed file is a flake on a loaded machine, and
    /// <c>Rendlio.Cli.Tests.RegexMatchTimeoutPolicyTests</c> is the gate that says so.
    /// </remarks>
    private static readonly Regex RowId = new(@"^\|\s*OPEN-(\d+)", RegexOptions.Multiline);

    /// <summary>
    /// A citation: an optional <c>FS-nn</c> qualifier, whatever a formatter put between it and the
    /// id, and the id. The qualifier's digits are group 1 and are empty for a bare citation.
    /// </summary>
    private static readonly Regex Citation = new(@"(?:FS-(\d\d)\s*(?://+\s*)?)?OPEN-(\d+)");

    /// <summary>
    /// No two rows wear one id. The whole of what a second branch filing "the next free one" off the
    /// same base produces, and the reason this class exists.
    /// </summary>
    [Fact]
    public void The_open_decision_ids_are_distinct()
    {
        RowIds().ShouldBeUnique();

        // And the scan really reached the table, keyed on what a row SAYS rather than on how many
        // there are or what number one wears — both of which move under this suite by design.
        RowIds().ShouldNotBeEmpty();
        Fs01Text().ShouldContain(FiledSubject);
    }

    /// <summary>
    /// Every citation of this table names a row the table holds: the half of a renumber that
    /// distinctness cannot see.
    /// </summary>
    [Fact]
    public void Every_citation_of_this_table_resolves_to_a_row_that_exists()
    {
        IReadOnlyList<int> ids = RowIds();
        List<string> dangling = [];

        foreach ((string path, string text) in ScannedFiles())
        {
            foreach (int cited in CitationsIn(text, bareBelongsHere: false))
            {
                if (!ids.Contains(cited))
                {
                    dangling.Add($"{path} cites FS-01 OPEN-{cited}, which the table does not hold");
                }
            }
        }

        // The document's own prose, where a bare id means this table and nothing else.
        foreach (int cited in CitationsIn(Fs01Text(), bareBelongsHere: true))
        {
            if (!ids.Contains(cited))
            {
                dangling.Add($"{Fs01} cites OPEN-{cited}, which its own table does not hold");
            }
        }

        dangling.ShouldBeEmpty();
    }

    /// <summary>
    /// The control for the scan above: each named site is reached, and each carries a citation. A
    /// census that resolves nothing resolves everything.
    /// </summary>
    [Fact]
    public void The_citation_scan_reaches_the_trees_it_claims_to()
    {
        var scanned = ScannedFiles().ToDictionary(
            static file => file.Path,
            static file => file.Text,
            StringComparer.OrdinalIgnoreCase);

        foreach (string site in SitesThatCiteThisTable)
        {
            scanned.ShouldContainKey(site);
            CitationsIn(scanned[site], bareBelongsHere: false).ShouldNotBeEmpty(
                $"'{site}' is named as a site that cites FS-01's Open-decisions table and does not.");
        }
    }

    /// <summary>The ids cited by one file's text.</summary>
    /// <param name="text">The text, wrappers already off.</param>
    /// <param name="bareBelongsHere">
    /// Whether an unqualified <c>OPEN-n</c> in this text means <em>this</em> module's table. True
    /// only for FS-01's own document.
    /// </param>
    /// <returns>The ids, one per citation.</returns>
    private static IReadOnlyList<int> CitationsIn(string text, bool bareBelongsHere) =>
        [.. Citation.Matches(text)
            .Where(match => string.Equals(match.Groups[1].Value, ThisModule, StringComparison.Ordinal)
                || (bareBelongsHere && match.Groups[1].Value.Length == 0))
            .Select(static match => int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))];

    /// <summary>The ids the table's rows wear, in the order they are written.</summary>
    private static IReadOnlyList<int> RowIds() =>
        [.. RowId.Matches(Fs01Text())
            .Select(static match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))];

    /// <summary>FS-01, wrappers off.</summary>
    private static string Fs01Text() =>
        Strip(File.ReadAllText(Path.Combine(RepoPaths.Root, Fs01.Replace('/', Path.DirectorySeparatorChar))));

    /// <summary>
    /// Every file in the scanned trees, with its wrappers stripped, keyed by its repo-relative path
    /// written with forward slashes — the spelling this repo cites a path in.
    /// </summary>
    private static List<(string Path, string Text)> ScannedFiles()
    {
        List<(string Path, string Text)> files = [];

        foreach (string root in CensusRoots)
        {
            string absolute = Path.Combine(RepoPaths.Root, root);
            if (!Directory.Exists(absolute))
            {
                continue;
            }

            foreach (string path in Directory.EnumerateFiles(absolute, "*", SearchOption.AllDirectories))
            {
                if (!CensusExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
                    || IsBuildOutput(path))
                {
                    continue;
                }

                string relative = Path.GetRelativePath(RepoPaths.Root, path)
                    .Replace(Path.DirectorySeparatorChar, '/');

                files.Add((relative, Strip(File.ReadAllText(path))));
            }
        }

        return files;
    }

    /// <summary>Whether a path runs through a build-output directory this census may not read.</summary>
    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(static segment =>
                string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase));

    /// <summary>Takes the emphasis wrappers off, so every spelling of one citation is one citation.</summary>
    private static string Strip(string text) => text
        .Replace("**", string.Empty, StringComparison.Ordinal)
        .Replace("~~", string.Empty, StringComparison.Ordinal)
        .Replace("`", string.Empty, StringComparison.Ordinal)
        .Replace("<b>", string.Empty, StringComparison.Ordinal)
        .Replace("</b>", string.Empty, StringComparison.Ordinal)
        .Replace("<c>", string.Empty, StringComparison.Ordinal)
        .Replace("</c>", string.Empty, StringComparison.Ordinal);
}
