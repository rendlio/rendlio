using System.Globalization;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06's Open-decision ids, and the row §11.1's union carrier resolves to.
/// </summary>
/// <remarks>
/// <para>
/// An <c>OPEN-n</c> id is a cross-reference between a decision the spec declines to make and the
/// code carrying the fallback it records. It is a number two branches assign independently, and
/// nothing about the way they meet says so: both take "the next free one", the tables append in
/// different hunks or in none at all, and the merge is clean. FS-10, FS-13 and FS-15 each pin their
/// ids for distinctness after that happened to them; FS-04 and FS-12 pin what their rows say but
/// not which numbers they wear. This is FS-06's, added when it happened twice to one change —
/// RE-986 filed §11.1's union-carrier row as OPEN-16, found OPEN-16 already taken by §12's wrap
/// question and moved to OPEN-17, then found RE-1003 had taken OPEN-17 for §13's CFF-charstring
/// question and moved to OPEN-18. Both moves were caught by someone reading the table. Nothing in
/// this repo could have caught either.
/// </para>
/// <para>
/// <b>Measured, not assumed.</b> With <c>spec/fixtures/PARSE/cli-exitcodes-ladder/README.md</c>
/// reverted to cite <c>FS-06 OPEN-17</c> — main's CFF row, not the carrier's — the whole solution
/// stays green: 30 assemblies, 20 808 tests, <c>test-gate</c> clean. That is the shape a missed
/// renumber ships in, and <see cref="The_sites_that_cite_the_union_carrier_cite_the_row_that_states_it"/>
/// is what now sees it.
/// </para>
/// <para>
/// <b>Why the citations are read qualified.</b> Every FS module numbers its own rows, so a bare
/// <c>OPEN-18</c> is not an FS-06 citation: <c>src/Rendlio.Layout/LayoutEngine.cs</c> cites
/// <c>FS-06 OPEN-18</c> and <c>FS-10 OPEN-18</c> in one file, and a scan keyed on the number alone
/// would read the second as the first and pass a stale citation vacuously. The scan below keys on
/// the <c>FS-06 </c> prefix, which is how this repo spells a citation of another module's table.
/// </para>
/// <para>
/// Read as text rather than through a markdown parser, for the reason the subsetting contract next
/// door gives: what is asserted is what the document says, not what a renderer makes of it. The
/// wrappers a citation wears — backticks in prose, <c>&lt;b&gt;</c> and <c>&lt;c&gt;</c> in an XML
/// doc comment, <c>~~</c> on a resolved row's id — come off first, so every spelling of one id is
/// one id.
/// </para>
/// </remarks>
public sealed class Fs06OpenRowTests
{
    /// <summary>The module whose table is normative here.</summary>
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";

    /// <summary>The heading the Open-decisions table sits under. FS-06's is unnumbered.</summary>
    private const string OpenHeading = "## Open decisions";

    /// <summary>The id prefix, on both sides of every reference.</summary>
    private const string Marker = "OPEN-";

    /// <summary>How a citation names the module whose table it means.</summary>
    private const string Qualifier = "FS-06 ";

    /// <summary>What a qualified citation of this module's table looks like, wrappers off.</summary>
    private const string QualifiedMarker = Qualifier + Marker;

    /// <summary>How many rows the table had when this was written.</summary>
    private const int RowsWhenWritten = 18;

    /// <summary>
    /// A phrase out of the decision the union-carrier row states, wrappers already off. It names the
    /// subject rather than the number, so every assertion below pairs on what the row says and the
    /// id is discovered from it — which is what makes this gate survive the next renumber instead of
    /// becoming the next thing that has to be swept.
    /// </summary>
    private const string CarrierSubject = "union from the stage that shapes to the stage that subsets";

    /// <summary>
    /// The sentence §11.1 states the resolution in, and the member it names. FS-06 §11.1 is the only
    /// normative statement of who accumulates the union; without it the row records a decision the
    /// spec's own rules do not carry, which is the half a reader arriving at §11 reads first.
    /// </summary>
    private static readonly string[] CarrierSentence =
    [
        "The union is accumulated by the §6 shaper",
        "TextShaper.Usage",
    ];

    /// <summary>
    /// The sites that carry §11.1's union and cite the row arguing it, one per layer a reader
    /// arrives from: the shaper that records, the accumulator that is recorded into, the layout host
    /// that owns the shaper, the suite that pins the invariant, and the fixture README that tells a
    /// reader of the CLI's pending rows what is and is not settled. All five spell the citation
    /// qualified.
    /// </summary>
    private static readonly string[] CarrierSites =
    [
        "src/Rendlio.Text/TextShaper.cs",
        "src/Rendlio.Text/GlyphUsage.cs",
        "src/Rendlio.Layout/LayoutEngine.cs",
        "tests/Rendlio.Layout.Tests/LayoutGlyphUsageTests.cs",
        "spec/fixtures/PARSE/cli-exitcodes-ladder/README.md",
    ];

    /// <summary>
    /// The trees whose Open citations are resolved against FS-06's table. Four rather than one,
    /// because a citation that goes stale does so wherever it sits, and the one this gate was
    /// written for was under <c>spec/</c> — the tree a sweep of "the files this change touches"
    /// reaches last.
    /// </summary>
    private static readonly string[] CensusRoots = ["src", "tests", "spec", "docs/FS"];

    /// <summary>
    /// The trees the positive control requires a citation from, written out a second time rather
    /// than read off <see cref="CensusRoots"/>. Measured, not stylistic: a control that iterates the
    /// list the scan iterates is satisfied by narrowing that list — dropping <c>spec</c> from
    /// <see cref="CensusRoots"/> blinds this census to the tree it was written for and every
    /// assertion here still passes. Narrowing the scan has to red somewhere, and this is where.
    /// </summary>
    private static readonly string[] RootsThatCiteThisTable = ["src", "tests", "spec", "docs/FS"];

    /// <summary>The text formats a citation is written in today.</summary>
    private static readonly string[] CensusExtensions =
    [
        ".cs",
        ".md",
        ".json",
        ".csproj",
        ".props",
        ".targets",
        ".yaml",
        ".yml",
        ".txt",
    ];

    /// <summary>One row of FS-06's Open-decisions table.</summary>
    /// <param name="Id">The <c>OPEN-n</c> id in its first cell.</param>
    /// <param name="Number">The <c>n</c> of that id.</param>
    /// <param name="Text">The whole row, wrappers stripped, so a phrase matches it as prose.</param>
    private sealed record OpenRow(string Id, int Number, string Text);

    /// <summary>One qualified citation of FS-06's table.</summary>
    /// <param name="Origin">The repo-relative file it was read from.</param>
    /// <param name="Id">The <c>OPEN-n</c> it names.</param>
    private sealed record Citation(string Origin, string Id);

    [Fact]
    public void The_open_decision_ids_are_distinct()
    {
        OpenRow[] rows = OpenRows();

        // Self-check first. A heading rename or a change to the row grammar would leave the
        // assertion below grouping an empty list, which is the shape a census fails in silently.
        rows.Length.ShouldBeGreaterThanOrEqualTo(
            RowsWhenWritten,
            $"{Fs06} declared {RowsWhenWritten} Open rows when this was written and the scan found "
            + $"{rows.Length}, so '{OpenHeading}' or the row grammar moved and this gate is reading "
            + "nothing.");

        // Resolved rows are in scope, which is what gives this assertion its reach: this module's
        // last two collisions were both between an open row on one side and a resolved one on the
        // other, and a resolved row strikes its id in place rather than leaving the table, so the
        // duplicate is the only surviving tell.
        string[] duplicated =
        [
            .. rows
                .GroupBy(static row => row.Id, StringComparer.Ordinal)
                .Where(static group => group.Count() > 1)
                .Select(static group => group.Key)
                .Order(StringComparer.Ordinal),
        ];

        duplicated.ShouldBeEmpty(
            "Two decisions wearing one id is a citation that silently redirects, and two branches "
            + "each appending 'the next number' to this table is how it happens — it already has, "
            + "twice. The number alone is not the fix: renumber the newer row and sweep every site "
            + "that cites it, in docs/, spec/, src/ and tests/. Duplicated: "
            + string.Join(", ", duplicated));
    }

    [Fact]
    public void The_open_decision_ids_run_from_one_with_no_gap()
    {
        // The other half of a renumber. Distinctness alone is satisfied by jumping the collided row
        // to a number nothing near the table uses, which reads as a resolved conflict and leaves the
        // next front to append a number that is free twice over. A resolved decision keeps its row
        // and its id — OPEN-13 and OPEN-18 are struck through in place — so the sequence stays
        // whole, and a row deleted outright is a deliberate change to that convention rather than a
        // sweep's leftover.
        int[] numbers = [.. OpenRows().Select(static row => row.Number).Order()];

        numbers.ShouldBe(
            [.. Enumerable.Range(1, numbers.Length)],
            $"{Fs06}'s Open ids are {string.Join(", ", numbers)}. A gap is a row removed rather than "
            + "struck through, and a number past the count is a renumber that jumped: both leave the "
            + "next front reading the table for the next free id and getting a wrong answer.");
    }

    [Fact]
    public void Every_qualified_FS06_open_citation_names_a_row_FS06_declares()
    {
        var declared = new HashSet<string>(OpenRows().Select(static row => row.Id), StringComparer.Ordinal);
        Citation[] citations = [.. CensusFiles().SelectMany(Scan)];

        // Positive controls. A scan that matched nothing would pass everything below, and a scan
        // that stopped reaching one tree would pass every citation in it — which is the failure this
        // gate exists for, so it is the one asserted rather than inferred from a total.
        citations.Length.ShouldBeGreaterThanOrEqualTo(
            60,
            "the citation scan found almost nothing, so it is asserting nothing");

        foreach (string root in RootsThatCiteThisTable)
        {
            citations.ShouldContain(
                citation => citation.Origin.StartsWith(root + "/", StringComparison.Ordinal),
                $"the citation scan read no {root}/ file that cites this table, so a stale citation "
                + "in that tree would pass unread. Either the tree stopped citing FS-06 or the scan "
                + "stopped reaching it.");
        }

        string[] undeclared =
        [
            .. citations
                .Where(citation => !declared.Contains(citation.Id))
                .Select(static citation => citation.Origin + ": " + citation.Id)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        undeclared.ShouldBeEmpty(
            $"citations of rows {Fs06}'s Open decisions do not declare — a reader following one "
            + "lands nowhere: " + string.Join(" || ", undeclared));
    }

    [Fact]
    public void The_sites_that_cite_the_union_carrier_cite_the_row_that_states_it()
    {
        OpenRow[] rows = OpenRows();

        // The subject names exactly one row, so the pairing is decided by what the row says rather
        // than by the number both sides happen to hold. Everything after this reads the id off the
        // row instead of restating it, so a renumber that sweeps every site keeps this green and one
        // that misses a site reds naming the file.
        rows.Count(static row => row.Text.Contains(CarrierSubject, StringComparison.Ordinal)).ShouldBe(
            1,
            $"'{CarrierSubject}' should name exactly one row of {Fs06}'s Open decisions.");

        string carrier = rows.Single(static row => row.Text.Contains(CarrierSubject, StringComparison.Ordinal)).Id;

        foreach (string site in CarrierSites)
        {
            Plain(Read(site)).ShouldContain(
                Qualifier + carrier,
                Case.Sensitive,
                $"{site} no longer cites {Qualifier}{carrier}, the row stating what carries §11.1's "
                + "union from the stage that shapes to the stage that subsets. A renumber sweeps the "
                + "table and the sites together or it leaves this file pointing at whichever "
                + "decision now holds the old number.");
        }
    }

    [Fact]
    public void Section_11_1_states_the_resolution_the_carrier_row_records()
    {
        // The row and the rule are two halves of one edit and neither implies the other: a row can
        // be struck RESOLVED while §11 still says nothing about who accumulates, and §11.1 can name
        // the shaper while the row that argues it is swept away. Both are asserted, so neither can
        // outlive the other silently.
        string subsetting = Section(Read(Fs06), "## 11. Subsetting contract");
        int nextRule = subsetting.IndexOf("\n2. ", StringComparison.Ordinal);
        nextRule.ShouldBeGreaterThan(
            0,
            "§11's rule 2 was not found, so the cut below is not §11.1 and this gate reads the "
            + "wrong text.");

        string rule1 = subsetting[..nextRule];
        foreach (string phrase in CarrierSentence)
        {
            rule1.ShouldContain(
                phrase,
                Case.Sensitive,
                $"{Fs06} §11.1 no longer states who accumulates the union it subsets over. The "
                + "resolved Open row records that decision; §11.1 is where it is normative, and a "
                + "reader of §11 arrives here first.");
        }
    }

    /// <summary>The rows of FS-06's Open-decisions table, in document order.</summary>
    /// <returns>One entry per <c>| OPEN-n |</c> row.</returns>
    private static OpenRow[] OpenRows()
    {
        string[] lines = Read(Fs06).Split('\n');

        int start = Array.FindIndex(lines, static line => line.StartsWith(OpenHeading, StringComparison.Ordinal));
        start.ShouldBeGreaterThanOrEqualTo(0, $"{Fs06} has no '{OpenHeading}' heading.");

        var rows = new List<OpenRow>();
        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                break;
            }

            // Wrappers come off before the id is read rather than after. A resolved row strikes its
            // id in place — this module's are `| ~~OPEN-13~~ **RESOLVED** …` — so matching the raw
            // text skips exactly the rows the distinctness and no-gap assertions need to see, and
            // reads a resolution as a deleted row.
            string plain = Plain(line);
            if (!plain.StartsWith("| " + Marker, StringComparison.Ordinal))
            {
                continue;
            }

            // "| OPEN-18 | What carries …" -> "OPEN-18". Taken off the front rather than by
            // splitting on '|': these rows carry pipes inside their prose the day one of them wants
            // to write `yes|no`, and a cell count would then be a property of the wording.
            string body = plain[2..];
            int stop = body.IndexOf(' ', StringComparison.Ordinal);
            string id = stop < 0 ? body : body[..stop];

            rows.Add(new OpenRow(id, Number(id), plain));
        }

        return [.. rows];
    }

    /// <summary>Every qualified FS-06 citation in one file.</summary>
    /// <param name="relativePath">The repo-relative file, forward-slashed.</param>
    /// <returns>Its citations, in document order, duplicates kept.</returns>
    private static IEnumerable<Citation> Scan(string relativePath)
    {
        string text = Plain(Read(relativePath));

        int index = 0;
        while (index < text.Length)
        {
            int at = text.IndexOf(QualifiedMarker, index, StringComparison.Ordinal);
            if (at < 0)
            {
                yield break;
            }

            int digits = at + QualifiedMarker.Length;
            int stop = digits;
            while (stop < text.Length && char.IsAsciiDigit(text[stop]))
            {
                stop++;
            }

            // "FS-06 OPEN-" with no number after it is prose about the table, not a citation of a
            // row, and resolving it against the table would be resolving nothing.
            if (stop > digits)
            {
                yield return new Citation(relativePath, Marker + text[digits..stop]);
            }

            index = at + QualifiedMarker.Length;
        }
    }

    /// <summary>The files whose Open citations are resolved against FS-06's table.</summary>
    /// <returns>Repo-relative paths, forward-slashed, ordered.</returns>
    private static string[] CensusFiles()
    {
        var files = new List<string>();
        foreach (string root in CensusRoots)
        {
            files.AddRange(Directory
                .EnumerateFiles(
                    Path.Combine(TextRepoPaths.Root, root.Replace('/', Path.DirectorySeparatorChar)),
                    "*",
                    SearchOption.AllDirectories)
                .Where(IsCensusSource)
                .Select(Relative));
        }

        files.Count.ShouldBeGreaterThan(0, "the Open-citation census found no source files");
        return [.. files.Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Whether a path is committed text this census reads. Build output carries copies of the
    /// committed files and would count them twice — and, worse, would keep answering for a citation
    /// after the source it was generated from had been swept.
    /// </summary>
    /// <param name="path">An absolute path.</param>
    /// <returns>Whether it is in scope.</returns>
    private static bool IsCensusSource(string path)
    {
        string separator = Path.DirectorySeparatorChar.ToString();
        if (path.Contains(separator + "bin" + separator, StringComparison.Ordinal)
            || path.Contains(separator + "obj" + separator, StringComparison.Ordinal))
        {
            return false;
        }

        return CensusExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>An absolute path as this repo spells it in a citation message.</summary>
    /// <param name="absolute">The absolute path.</param>
    /// <returns>The repo-relative, forward-slashed path.</returns>
    private static string Relative(string absolute) => Path
        .GetRelativePath(TextRepoPaths.Root, absolute)
        .Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>The <c>n</c> of an <c>OPEN-n</c>.</summary>
    /// <param name="id">The id as the table spells it.</param>
    /// <returns>The number.</returns>
    private static int Number(string id)
    {
        bool parsed = int.TryParse(
            id[Marker.Length..],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int number);

        parsed.ShouldBeTrue($"'{id}' is a row of {Fs06}'s Open decisions and its id is not OPEN-<n>.");
        return number;
    }

    /// <summary>One <c>## </c> section of a Markdown document, matched on a heading prefix.</summary>
    /// <param name="markdown">The document text.</param>
    /// <param name="heading">The heading prefix to cut from.</param>
    /// <returns>The section text.</returns>
    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);

        int end = markdown.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }

    /// <summary>
    /// Text with the wrappers off, so every spelling of one citation is one citation. Strike-through
    /// is one of them: a resolved row keeps its id and strikes it in place, so <c>~~OPEN-18~~</c>
    /// and a bare <c>OPEN-18</c> are the same id and this is where they become the same string.
    /// </summary>
    /// <param name="text">The raw text.</param>
    /// <returns>The stripped text.</returns>
    private static string Plain(string text) =>
        text.Replace("<c>", string.Empty, StringComparison.Ordinal)
            .Replace("</c>", string.Empty, StringComparison.Ordinal)
            .Replace("<b>", string.Empty, StringComparison.Ordinal)
            .Replace("</b>", string.Empty, StringComparison.Ordinal)
            .Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace("~~", string.Empty, StringComparison.Ordinal)
            .Replace("`", string.Empty, StringComparison.Ordinal);

    /// <summary>A repo-relative file, LF-normalised.</summary>
    /// <param name="relativePath">The path, forward-slashed.</param>
    /// <returns>Its text.</returns>
    private static string Read(string relativePath) =>
        TextRepoPaths.Doc(relativePath).Replace("\r\n", "\n", StringComparison.Ordinal);
}
