using System.Globalization;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10's Open-decision ids, and the row the staging file's fallback resolves to.
/// </summary>
/// <remarks>
/// <para>
/// An <c>OPEN-n</c> id is a cross-reference between a decision the spec declines to make and the
/// code carrying the fallback it records. It is a number two branches assign independently, and
/// nothing about the way they meet says so: both take "the next free one", the tables append in
/// different hunks or in none at all, and the merge is clean. FS-04, FS-12, FS-13 and FS-15 each pin
/// their ids after that happened to them; <see cref="Fs10OpenRowTests"/> is FS-10's, added when the
/// same collision reached this module — two different OPEN-12 rows, one per front, resolved by
/// renumbering the later one to OPEN-13 and sweeping twenty-four citations across nine files.
/// </para>
/// <para>
/// It then happened again, which is what this gate was kept for. The sibling front took
/// <b>OPEN-13</b> for its <c>--log-json</c> schema row and appended <b>OPEN-14</b>, so this
/// module's staging row moved once more, to <b>OPEN-15</b>, and its citations were swept a second
/// time. Both rounds were clean automerges: neither the table nor the citing comments conflicted,
/// and the duplicate id was the only trace.
/// </para>
/// <para>
/// And a third time, differently. The sibling front took <b>OPEN-15</b> for its
/// <c>RENDLIO_FONTS_DIR</c> path-list row and appended <b>OPEN-16</b>, moving this module's staging
/// row to <b>OPEN-17</b>. Unlike the first two rounds this one did <em>not</em> automerge: both
/// fronts had appended to the table in the same hunk, so the collision arrived as a real conflict
/// rather than as a silent duplicate. That makes the table the easy half and this gate's subject the
/// hard one — the citations never conflict, in any round. They sit in comments and constants neither
/// branch touched, so resolving the table by hand and stopping there leaves every citation resolving
/// to the sibling front's row, which is the state
/// <c>The_row_the_staging_file_cites_states_the_decision_the_code_implements</c> below fails on.
/// </para>
/// <para>
/// What this covers that nothing else does: <see cref="CliGrammarContractTests"/> locates FS-10 by
/// <c>## N.</c> headings and never reads this table, so a duplicated id is invisible to it and to
/// every other gate in this repo — the build, both suites, the format gate and <c>gen-features</c>
/// all pass a table with one number on two rows. What it costs is a citation that silently
/// redirects: the reader who follows <c>OPEN-12</c> out of a comment lands on whichever row the
/// document happens to print first.
/// </para>
/// <para>
/// Read as text rather than through a markdown parser, for the reason the FS-10 grammar contract
/// next door gives: what is asserted is what the document says, not what a renderer makes of it.
/// The wrappers a citation wears — backticks in prose, <c>&lt;b&gt;</c> and <c>&lt;c&gt;</c> in an
/// XML doc comment — are stripped, so every spelling of one id is one id.
/// </para>
/// </remarks>
public sealed class Fs10OpenRowTests
{
    /// <summary>The module whose table is normative here.</summary>
    private const string Fs10 = "docs/FS/FS-10-cli.md";

    /// <summary>The heading the Open-decisions table sits under. FS-10's is unnumbered.</summary>
    private const string OpenHeading = "## Open decisions";

    /// <summary>The id prefix, on both sides of every reference.</summary>
    private const string Marker = "OPEN-";

    /// <summary>How many rows the table had when this was written.</summary>
    private const int RowsWhenWritten = 13;

    /// <summary>The row FS-10 §2's <c>-</c> staging file resolves to.</summary>
    private const string StagingRow = "OPEN-17";

    /// <summary>
    /// A phrase out of the decision that row states, backticks already off. It names the subject
    /// rather than the number, so the pairing below is decided by what the row says.
    /// </summary>
    private const string StagingSubject = "names the guarded temp file";

    /// <summary>
    /// The sources that carry the staging fallback and cite the row arguing it. Both halves are
    /// asserted, because either alone is satisfiable by an accident: a row swept out of the FS
    /// leaves the comments pointing nowhere, and comments reverted to arguing the name on their own
    /// leave <c>src/Rendlio.Cli</c> with an inference and no row — which is the state CONTRIBUTING.md's
    /// "never guess" rule exists to prevent.
    /// </summary>
    private static readonly string[] StagingFiles =
    [
        "src/Rendlio.Cli/StdinStaging.cs",
        "src/Rendlio.Cli/CliHost.cs",
    ];

    /// <summary>One row of FS-10's Open-decisions table.</summary>
    /// <param name="Id">The <c>OPEN-n</c> id in its first cell.</param>
    /// <param name="Number">The <c>n</c> of that id.</param>
    /// <param name="Text">The whole row, wrappers stripped, so a phrase matches it as prose.</param>
    private sealed record OpenRow(string Id, int Number, string Text);

    [Fact]
    public void The_open_decision_ids_are_distinct()
    {
        OpenRow[] rows = OpenRows();

        // Resolved rows are in scope, which is what gives this assertion its reach. Two fronts
        // resolving one decision is the same collision as two fronts appending one id, and it
        // arrived here: RE-762 struck OPEN-8 on `main` while this front was resolving it too, on the
        // same candidate. Merging both rows is a clean automerge that no other gate can see — the
        // cross-front guard reads the struck spelling with `Single`, and only one of the two rows
        // wears it — so the duplicate id is the only surviving tell, and `OpenRows` has to parse
        // through the strike for it to be one.
        //
        // Self-check first. A heading rename or a change to the row grammar would leave the
        // assertion below grouping an empty list, which is the shape a census fails in silently.
        rows.Length.ShouldBeGreaterThanOrEqualTo(
            RowsWhenWritten,
            $"{Fs10} declared {RowsWhenWritten} Open rows when this was written and the scan found "
            + $"{rows.Length}, so '{OpenHeading}' or the row grammar moved and this gate is reading "
            + "nothing.");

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
            + "each appending 'the next number' to this table is how it happens — it already has "
            + "once. The number alone is not the fix: renumber the newer row and sweep every site "
            + "that cites it, in docs/, spec/, src/ and tests/. Duplicated: "
            + string.Join(", ", duplicated));
    }

    [Fact]
    public void The_open_decision_ids_run_from_one_with_no_gap()
    {
        // The other half of a renumber. Distinctness alone is satisfied by jumping the collided row
        // to a number nothing near the table uses, which reads as a resolved conflict and leaves the
        // next front to append a number that is free twice over. A resolved decision keeps its row
        // and its id — OPEN-8 is struck through in place — so the sequence stays whole, and a row
        // deleted outright is a deliberate change to that convention rather than a sweep's leftover.
        int[] numbers = [.. OpenRows().Select(static row => row.Number).Order()];

        numbers.ShouldBe(
            [.. Enumerable.Range(1, numbers.Length)],
            $"{Fs10}'s Open ids are {string.Join(", ", numbers)}. A gap is a row removed rather than "
            + "struck through, and a number past the count is a renumber that jumped: both leave the "
            + "next front reading the table for the next free id and getting a wrong answer.");
    }

    [Fact]
    public void The_row_the_staging_file_cites_states_the_decision_the_code_implements()
    {
        OpenRow[] rows = OpenRows();

        // The subject names exactly one row, so the pairing is decided by what the row says rather
        // than by the number both sides happen to hold. This is the assertion a collision fails:
        // renumber the staging row and leave the comments at the old id, and the id they cite
        // resolves to a live row about something else — which is exactly what a stale citation of
        // FS-10 OPEN-12 does today, that id now being a withdrawn row of the sibling front.
        rows.Count(static row => row.Text.Contains(StagingSubject, StringComparison.Ordinal)).ShouldBe(
            1,
            $"'{StagingSubject}' should name exactly one row of {Fs10}'s Open decisions.");

        Row(rows, StagingRow).Text.ShouldContain(
            StagingSubject,
            Case.Sensitive,
            $"{string.Join(" and ", StagingFiles)} cite {StagingRow} for the staging file's fixed "
            + "name, and that is not what the row it resolves to says.");

        foreach (string file in StagingFiles)
        {
            Plain(Read(file)).ShouldContain(
                StagingRow,
                Case.Sensitive,
                $"{file} no longer cites {StagingRow}, so the name it gives FS-10 §2's staging file "
                + "reads as a choice this repo made rather than as the documented fallback for a "
                + "decision the FS declines to take.");
        }
    }

    /// <summary>The single row of <paramref name="rows"/> carrying <paramref name="id"/>.</summary>
    /// <param name="rows">The parsed table.</param>
    /// <param name="id">The wanted <c>OPEN-n</c>.</param>
    /// <returns>That row.</returns>
    /// <exception cref="InvalidOperationException">No row, or more than one, carries the id.</exception>
    private static OpenRow Row(OpenRow[] rows, string id) =>
        rows.SingleOrDefault(row => string.Equals(row.Id, id, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"{Fs10} has no single {id} row.");

    /// <summary>The rows of FS-10's Open-decisions table, in document order.</summary>
    /// <returns>One entry per <c>| OPEN-n |</c> row.</returns>
    private static OpenRow[] OpenRows()
    {
        string[] lines = Read(Fs10).Split('\n');

        int start = Array.FindIndex(lines, static line => line.StartsWith(OpenHeading, StringComparison.Ordinal));
        Assert.True(start >= 0, $"{Fs10} has no '{OpenHeading}' heading.");

        var rows = new List<OpenRow>();
        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                break;
            }

            // Wrappers come off before the id is read rather than after. A resolved row strikes its
            // id in place — FS-10's is `| ~~OPEN-8~~ **RESOLVED** (RE-762) |` — so matching the raw
            // text skips exactly the rows the no-gap assertion needs to see, and reads a resolution
            // as a deleted row. That spelling is not ours to change either: `Rendlio.Ir.Tests`'
            // Fs07CrossFrontTests matches `| ~~OPEN-8~~` on this file by path, so the front that
            // resolved the row pins how it is written and the parser is what has to learn it.
            string plain = Plain(line);
            if (!plain.StartsWith("| " + Marker, StringComparison.Ordinal))
            {
                continue;
            }

            // "| OPEN-17 | Neither §2 nor …" -> "OPEN-17". Taken off the front rather than by
            // splitting on '|': these rows carry pipes inside their prose the day one of them wants
            // to write `yes|no`, and a cell count would then be a property of the wording.
            string body = plain[2..];
            int stop = body.IndexOf(' ', StringComparison.Ordinal);
            string id = stop < 0 ? body : body[..stop];

            rows.Add(new OpenRow(id, Number(id), plain));
        }

        return [.. rows];
    }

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

        Assert.True(parsed, $"'{id}' is a row of {Fs10}'s Open decisions and its id is not OPEN-<n>.");
        return number;
    }

    /// <summary>
    /// Text with the wrappers off, so every spelling of one citation is one citation. Strike-through
    /// is one of them: a resolved row keeps its id and strikes it in place, so <c>~~OPEN-8~~</c> and
    /// a bare <c>OPEN-8</c> are the same id and this is where they become the same string.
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
    private static string Read(string relativePath) => File
        .ReadAllText(Path.Combine(CliTestPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)))
        .Replace("\r\n", "\n", StringComparison.Ordinal);
}
